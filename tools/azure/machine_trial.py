"""Runs machine.py on this Linux computer as far as a hosted runner can: its services, its firewall, its clock and a real upload. It reaches no Azure, and it is no proof of Azure.

    sudo python3 tools/azure/machine_trial.py

For a computer that is thrown away afterwards (.github/workflows/azure-machine-trial.yml). The three addresses of Azure stand in a network of their own, at the other
end of a pair of cards, and a small server answers on them: an address of this computer itself would be reached by its loopback, which the firewall lets pass. In the text of the machine only these addresses and `https` are put in place of the real ones. At the end the name service and the network of this computer are put back.

Exit 0 when each line below says `ok`.
"""
from __future__ import annotations

import contextlib
import http.server
import importlib.util
import json
import os
import shutil
import socket
import subprocess
import sys
import threading
import time
import unittest.mock
from datetime import UTC, datetime, timedelta
from pathlib import Path
from typing import Any

sys.path.insert(0, str(Path(__file__).resolve().parent))
import machine

META, PLATFORM, STORE, HERE = "10.77.0.1", "10.77.0.2", "10.77.0.68", "10.77.0.9"
APART = "cfdw"   # the other network
VALUES = {"kind": "trial", "store": "cfdwstore0123456789ab", "address": STORE, "job": "cfdw-trial1", "mark": "0123456789abcdef0123456789abcdef"}
TEXT = Path("/tmp/cfdw-machine-text.py")
heard: list[tuple[str, str, int]] = []
refuses: list[str] = []   # a request whose path holds one of these gets a 403
red = 0


class Azure(http.server.BaseHTTPRequestHandler):
    def do(self) -> None:
        size = int(self.headers.get("Content-Length") or 0)
        got = len(self.rfile.read(size))
        heard.append((self.command, self.path, got))
        said = {"access_token": "planted", "resourceId": "/subscriptions/x/planted", "name": "cfdw-vm-1"}
        self.send_response(403 if any(word in self.path for word in refuses) else 201 if self.command == "PUT" else 200)
        self.end_headers()
        self.wfile.write(json.dumps(said).encode())

    do_GET = do_PUT = do_POST = do

    def log_message(self, *_: Any) -> None:
        pass


def check(what: str, true: bool) -> None:
    global red
    red += not true
    print("ok " if true else "RED", what, flush=True)


def until(true: Any, seconds: float) -> bool:
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        if true():
            return True
        time.sleep(1)
    return False


def sh(*words: str) -> int:
    return subprocess.run(words, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False).returncode


def serve(address: str, port: int) -> None:
    """A server in the other network. A socket stays in the network in which it was opened, and only this thread goes there."""
    with open(f"/run/netns/{APART}", encoding="utf-8") as net:
        os.setns(net.fileno(), os.CLONE_NEWNET)
    http.server.ThreadingHTTPServer((address, port), Azure).serve_forever()


def taking_back(m: Any) -> None:
    """Root takes the files of the solver only after all that the solver left running is dead, and it takes no link."""
    w = Path("/tmp/cfdw-w")
    shutil.rmtree(w, ignore_errors=True)
    (w / "back" / "out").mkdir(parents=True)
    (w / "out").mkdir()
    (w / "out" / "U.gz").write_text("field", encoding="utf-8")
    (w / "out" / "link").symlink_to("/etc/shadow")
    sh("/bin/sh", "-c", f"setpriv --reuid={m.USER} --regid={m.USER} --clear-groups sleep 900 &")   # its parent is gone at once, as with something that a solver leaves behind
    runs = until(lambda: sh("pgrep", "-u", m.USER) == 0, 10)
    code = subprocess.run(["/bin/sh", "-c", f"set -eu; w={w}; cd {w}/back; {m.TAKE}"], check=False).returncode
    check("what the solver left running is dead before root takes its files", runs and code == 0 and sh("pgrep", "-u", m.USER) != 0)
    check("its files are taken, and no link", [p.name for p in (w / "back" / "out").iterdir()] == ["U.gz"])


def text_of(end: datetime) -> Any:
    """The text that a machine would get, with the addresses of this computer, loaded as a module."""
    text = machine.machine_text(VALUES | {"end": end.strftime("%Y-%m-%dT%H:%M:%SZ")}, [])
    for old, new in ((f'"{machine.METADATA}", "{machine.PLATFORM}"', f'"{META}", "{PLATFORM}"'), ('f"https://{self.values[\'store\']}.blob.core.windows.net/', 'f"http://{self.values[\'store\']}.blob.core.windows.net:443/'), ("https://management.azure.com{me}", f"http://{META}{{me}}")):
        assert text.count(old) == 1, old
        text = text.replace(old, new)
    TEXT.write_text(text, encoding="utf-8")
    spec = importlib.util.spec_from_file_location("planted_machine", TEXT)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def refusing(m: Any) -> None:
    """A refused writing counts when the writing itself went out and got its 403, and a refused token tells nothing."""
    with unittest.mock.patch.object(m.Machine, "public_address", lambda self: "192.0.2.1"):
        for what, words, said, puts in (("taken", [], False, 2), ("refused", ["/image/", "/case/"], True, 2), ("not sent, for its token is refused", ["/identity/oauth2/token"], None, 0)):
            before, refuses[:] = len(heard), words
            tests = m.Machine(m.VALUES, ()).refusals()
            refuses.clear()
            check(f"a writing that is {what} is told as {said}", tests["write image"] is said and tests["write case"] is said and len([h for h in heard[before:] if h[0] == "PUT"]) == puts)


def publishing(m: Any) -> None:
    """The result goes up over a real connection; a link, a folder and a pipe do not."""
    out = Path("/tmp/cfdw-out")
    shutil.rmtree(out, ignore_errors=True)
    out.mkdir()
    (out / "U.gz").write_bytes(os.urandom(70 << 20))
    (out / "result.json").write_text("{}", encoding="utf-8")
    late = (datetime.now(UTC) + timedelta(hours=1)).strftime("%Y-%m-%dT%H:%M:%SZ")
    one = m.Machine(m.VALUES | {"end": late}, ("U.gz", "result.json"))
    one.publish(out)
    puts = [(path.rpartition("/")[2], size) for how, path, size in heard if how == "PUT" and "/cfdw-trial1/" in path and "words" not in path]
    check("the files of the result arrive whole, the list last", puts == [("U.gz", 70 << 20), ("result.json", 2)])
    for what, make in (("a link", lambda p: p.symlink_to("/etc/shadow")), ("a pipe", lambda p: os.mkfifo(p)), ("a folder", lambda p: p.mkdir())):
        path = out / "U.gz"
        shutil.rmtree(path) if path.is_dir() and not path.is_symlink() else path.unlink()
        make(path)
        before, refused = len(heard), False
        if what == "a pipe":   # somebody writes into it, so that it can be opened at all
            threading.Thread(target=lambda p=path: p.open("wb").close(), daemon=True).start()
        try:
            one.publish(out)
        except (OSError, m.Bad):
            refused = True
        check(f"{what} in the place of a result is refused, and nothing is sent", refused and not [h for h in heard[before:] if h[0] == "PUT"])


def main() -> int:
    if os.geteuid() != 0 or "GITHUB_ACTIONS" not in os.environ:
        print("It changes the services and the network of this computer, so it runs as root on a hosted runner only.")
        return 2
    names = Path("/etc/resolv.conf")
    was, hosts = (os.readlink(names) if names.is_symlink() else None, names.read_bytes()), Path("/etc/hosts").read_bytes()
    there = ("ip", "-n", APART)
    for words in (("ip", "netns", "add", APART), ("ip", "link", "add", "cfdw0", "type", "veth", "peer", "name", "cfdw1", "netns", APART), ("ip", "addr", "add", HERE + "/24", "dev", "cfdw0"), ("ip", "link", "set", "cfdw0", "up"),
                  *((*there, "addr", "add", address + "/24", "dev", "cfdw1") for address in (META, PLATFORM, STORE)), (*there, "link", "set", "cfdw1", "up"), (*there, "link", "set", "lo", "up")):
        if sh(*words) != 0:
            print("RED the network of the test was not made:", " ".join(words))
            return 1
    for address, port in ((META, 80), (PLATFORM, 53), (PLATFORM, 80), (STORE, 443)):
        threading.Thread(target=serve, args=(address, port), daemon=True).start()
    try:
        check("the addresses answer from the other network", until(lambda: all(machine.Machine({}, ()).reaches(a, p) for a, p in ((META, 80), (PLATFORM, 53), (PLATFORM, 80), (STORE, 443))), 30))
        sh("useradd", "--system", "--user-group", "--shell", "/usr/sbin/nologin", machine.USER)
        end = datetime.now(UTC) + timedelta(seconds=120)
        m = text_of(end)
        open_wall = m.Machine(m.VALUES, ())
        try:
            open_wall.prove_wall()
            check("before the wall stands, its proof fails", False)
        except m.Bad:
            check("before the wall stands, its proof fails", True)
        m.Machine(m.VALUES, ()).set_up()   # it ends with the proof of the wall
        check("the machine sets itself up, and the wall is proved", True)
        for word in ("clock", "wall"):
            check(f"the service {word} runs, and it will at each start", sh("systemctl", "is-active", f"cfdw-{word}") == 0 and sh("systemctl", "is-enabled", f"cfdw-{word}") == 0)
        check("the rules stand before the network comes up", "network-pre.target" in Path("/etc/systemd/system/cfdw-wall.service").read_text(encoding="utf-8"))
        one = m.Machine(m.VALUES, ())
        with socket.create_server(("127.0.0.1", 0)) as own:   # the question works for that user, and the answer is no
            check("another user does not reach the metadata, and root does", one.reaches("127.0.0.1", own.getsockname()[1], "daemon") and not one.reaches(META, 80, "daemon") and one.reaches(META, 80))
        with unittest.mock.patch.object(m, "USER", "no-such-user"):
            try:
                one.prove_wall()
                check("a user that cannot be asked is no closed wall", False)
            except m.Bad as e:
                check("a user that cannot be asked is no closed wall", "cannot be asked" in str(e))
        check("its words carry the mark of the run and its name from the metadata", json.loads(one.spoken(exit=0)) == {"mark": VALUES["mark"], "machine": "cfdw-vm-1", "exit": 0})
        taking_back(m)
        for tool in ("iptables", "ip6tables"):
            check(f"the solver's user is refused by {tool}", sh(tool, "-C", "OUTPUT", "!", "-o", "lo", "-m", "owner", "--uid-owner", machine.USER, "-j", "REJECT") == 0)
        refusing(m)
        publishing(m)
        asked = [h for h in heard if h[0] == "POST" and "/deallocate" in h[1]]
        check("no end is asked for before its time", not asked or datetime.now(UTC) >= end)
        check("the clock asks for the deallocation at the end", until(lambda: any(h[0] == "POST" and h[1].startswith("/subscriptions/x/planted/deallocate") for h in heard), 120) and datetime.now(UTC) >= end - timedelta(seconds=1))
        count = len([h for h in heard if h[0] == "POST"])
        sh("systemctl", "kill", "--signal=KILL", "cfdw-clock")
        check("the clock comes back when it is killed, and asks again", until(lambda: len([h for h in heard if h[0] == "POST"]) > count, 90))
        with unittest.mock.patch.object(m, "NOW", Path("/run/cfdw-planted-now")):
            slow = m.Machine(m.VALUES, ())
            at = time.monotonic()
            check("a program that is over its time is killed with its children", slow.run("/bin/sh", "-c", "sleep 300 & sleep 300", timeout=3) == 124 and time.monotonic() - at < 20 and sh("pgrep", "-f", "sleep 300") != 0)
    finally:
        for word in ("clock", "wall"):
            sh("systemctl", "disable", "--now", f"cfdw-{word}")
        for tool in ("iptables", "ip6tables"):
            sh(tool, "-F", "OUTPUT")
        for name in machine.OFF:
            sh("systemctl", "unmask", name)
        Path("/etc/hosts").write_bytes(hosts)
        with contextlib.suppress(OSError):
            names.unlink()
        if was[0]:
            names.symlink_to(was[0])
        else:
            names.write_bytes(was[1])
        sh("systemctl", "restart", "systemd-resolved")
        sh("ip", "link", "del", "cfdw0")
        sh("ip", "netns", "del", APART)
    print(f"{red} red")
    return 1 if red else 0


if __name__ == "__main__":
    sys.exit(main())
