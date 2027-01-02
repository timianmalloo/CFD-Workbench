#!/usr/bin/python3
"""What the one machine of a burst run does, as root (docs/notes/azure-one-machine-run.md). machine_text() puts the values of the run in front of it, and the machine gets it at its first start.

With no word it sets up: the clock and the firewall become services that run at every start, and then the work begins. `clock` waits for the end of the machine and asks Azure to deallocate it, each minute
until it is off. `wall` closes the network to everybody but root. Only the standard library: the machine reaches no package source.
"""
from __future__ import annotations

import hashlib
import json
import os
import re
import socket
import stat
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

VALUES: dict[str, Any] = {}   # machine_text() fills it
SHAPES = {"kind": r"solve|trial", "store": r"cfdwstore[0-9a-f]{12}", "address": r"10\.77\.0\.\d{1,3}", "job": r"cfdw-[0-9a-z]{1,40}", "mark": r"[0-9a-f]{32}", "bundle": r"[0-9a-f]{64}", "request": r"[0-9a-f]{64}", "end": r"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ", "caseBy": r"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ"}
METADATA, PLATFORM = "169.254.169.254", "168.63.129.16"
STORAGE = "https://storage.azure.com/"             # what a token for the storage is asked for
HOME, ETC, SELF, NOW = Path("/var/lib/cfdw"), Path("/etc/cfdw"), Path("/usr/local/sbin/cfdw-machine"), Path("/run/cfdw-end-now")
USER = "cfdw"
STOP_WORK, STOP_UPLOAD = 8 * 60, 60             # seconds before the end: the solver and its packing are stopped; no upload goes on
FILE_MOST, ALL_MOST = 512 << 20, 2 << 30        # bytes that are sent of one file, and of the whole result
CLOSED = 7   # the exit of a question that ran, and whose connection did not open
PROBE = f"""import socket, sys
try: socket.create_connection((sys.argv[1], int(sys.argv[2])), 5)
except OSError: sys.exit({CLOSED})"""
OFF = ("ssh.service", "ssh.socket", "serial-getty@ttyS0.service", "systemd-resolved.service", "apt-daily.timer", "apt-daily-upgrade.timer", "unattended-upgrades.service")
# Both are those of the product (BurstJob.cs); tests/test_azure_machine.py compares them with the job that it makes.
COMMAND = (r"""set -eu; cd "$AZ_BATCH_TASK_WORKING_DIR"; want=/etc/cfdw/bundle.sha256; n=0; while [ ! -s "$want" ]; do n=$((n+1)); [ "$n" -le 120 ] || exit 71; sleep 1; done; """
           r"""[ "$(sha256sum bundle/manifest.sha256 | cut -c1-64)" = "$(cat "$want")" ] || exit 72; ( cd bundle && sha256sum --check --strict --quiet manifest.sha256 ) || exit 72; """
           r"""sh bundle/install.sh bundle /etc/cfdw/packages || exit $?; id cfdw >/dev/null 2>&1 || useradd --system --user-group --shell /usr/sbin/nologin cfdw; """
           r"""w=/mnt/cfdw; rm -rf "$w"; install -d -m 755 "$w"; cp -r bundle/node "$w/node"; cp -r "$AZ_BATCH_JOB_ID" "$w/case"; chmod -R a+rX "$w"; chmod a+x "$w/node/cfdw-node"; """
           r"""install -d -o cfdw -g cfdw "$w/work" "$w/out"; cd "$w/work"; rc=0; """
           r"""setpriv --reuid=cfdw --regid=cfdw --clear-groups --no-new-privs --bounding-set=-all /usr/bin/env -i PATH=/usr/bin:/bin "$w/node/cfdw-node" "$w/case/request.json" "$w/work" "$w/out" "$want" /etc/cfdw/packages || rc=$?; """
           r"""cd "$AZ_BATCH_TASK_WORKING_DIR"; install -d out; find "$w/out" -maxdepth 1 -type f -exec cp -t out {} +; exit $rc""")
# The one place where this machine does more than the product's command: what the solver left running is killed, so that nobody changes a file between the look and the copy, and no link is followed.
COPY = r"""find "$w/out" -maxdepth 1 -type f -exec cp -t out {} +"""
TAKE = (r"""command -v pkill >/dev/null || exit 73; command -v pgrep >/dev/null || exit 73; n=0; while pkill -KILL -u cfdw; do n=$((n+1)); [ "$n" -le 20 ] || exit 73; sleep 1; done; """
        r"""! pgrep -u cfdw >/dev/null || exit 73; find "$w/out" -maxdepth 1 -type f -exec cp -P -t out {} +""")
OURS = COMMAND.replace(COPY, TAKE)
RESULTS: tuple[str, ...] = ()   # filled by machine_text() from the job of the product, `result.json` last
UNIT = """[Unit]
Description=cfdw {word}
DefaultDependencies={default}
{order}
[Service]
Type={type}
ExecStart={self} {word}
{more}
[Install]
WantedBy={wanted}
"""


class Bad(Exception):
    """The machine is not as it must be, or a file is not the one that was named. Nothing more is fetched or run."""


def machine_text(values: dict[str, Any], results: list[str]) -> str:
    """This file with the values of one run in it. Each has the one shape that it may have, so none can carry a line of its own."""
    shapes = SHAPES if values.get("kind") == "solve" else {k: v for k, v in SHAPES.items() if k in ("kind", "store", "address", "job", "mark", "end")}
    if values.keys() != shapes.keys() or any(not isinstance(values[k], str) or not re.fullmatch(v, values[k]) for k, v in shapes.items()):
        raise ValueError("a value of the machine has another shape")
    if any(not re.fullmatch(r"[A-Za-z0-9][\w.-]{0,60}", n) for n in results) or (values["kind"] == "solve") != (results[-1:] == ["result.json"]):
        raise ValueError("a name of the result has another shape")
    text = Path(__file__).read_text(encoding="utf-8")
    for old, new in (("VALUES: dict[str, Any] = {}   # machine_text() fills it", f"VALUES: dict[str, Any] = {json.dumps(values, sort_keys=True)}"),
                     ("RESULTS: tuple[str, ...] = ()   # filled by machine_text() from the job of the product, `result.json` last", f"RESULTS: tuple[str, ...] = tuple({json.dumps(results)})")):
        head, mark, tail = text.partition("\n" + old + "\n")
        if not mark:
            raise ValueError("the text of the machine is not as it is known")
        text = head + "\n" + new + "\n" + tail
    return text


class Timed:
    """A file that gives no more bytes once its time is over. The time limit of a connection counts each step alone, so a line that trickles would pass it for hours."""

    def __init__(self, machine: Machine, file: Any, until: float) -> None:
        self.machine, self.file, self.until = machine, file, until

    def read(self, size: int = -1) -> bytes:
        if self.machine.now() > self.until:
            raise TimeoutError
        return self.file.read(size)


class Machine:
    def __init__(self, values: dict[str, Any], results: tuple[str, ...]) -> None:
        self.values, self.results = values, results

    # -- the world: the tests put another one in its place -------------------------------------------------------------------------------------------------

    def now(self) -> float:
        return time.time()

    def sleep(self, seconds: float) -> None:
        time.sleep(seconds)

    def run(self, *words: str, timeout: float = 120, **options: Any) -> int:
        """The exit of a program; 124 when its time was over. A program that is killed takes its children along."""
        with subprocess.Popen(words, stdin=subprocess.DEVNULL, start_new_session=True, **options) as child:
            try:
                return child.wait(timeout)
            except subprocess.TimeoutExpired:
                os.killpg(child.pid, 9)
                return 124

    def ask(self, method: str, url: str, headers: dict[str, str], body: Any = None, timeout: float = 30) -> bytes:
        request = urllib.request.Request(url, data=body, headers=headers, method=method)
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(request, timeout=timeout) as reply:
            return reply.read()

    def put(self, path: Path, text: str, mode: int = 0o600) -> None:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8", newline="\n")
        path.chmod(mode)

    # -- Azure ----------------------------------------------------------------------------------------------------------------------------------------------

    @property
    def end(self) -> float:
        return datetime.fromisoformat(self.values["end"]).timestamp()

    def token(self, resource: str) -> str:
        said = json.loads(self.ask("GET", f"http://{METADATA}/metadata/identity/oauth2/token?api-version=2018-02-01&resource={urllib.parse.quote(resource, safe='')}", {"Metadata": "true"}))
        return str(said["access_token"])

    def deallocate(self) -> None:
        """Asks the Resource Manager to take this machine's hardware back. Which machine this is, Azure says itself."""
        me = json.loads(self.ask("GET", f"http://{METADATA}/metadata/instance/compute?api-version=2021-02-01", {"Metadata": "true"}))["resourceId"]
        self.ask("POST", f"https://management.azure.com{me}/deallocate?api-version=2025-04-01", {"Authorization": "Bearer " + self.token("https://management.azure.com/"), "Content-Length": "0"}, b"")

    def name(self) -> str:
        """The name of this machine, as Azure says it; empty when it does not. Nothing waits for it."""
        for _ in range(3):
            try:
                return str(json.loads(self.ask("GET", f"http://{METADATA}/metadata/instance/compute?api-version=2021-02-01", {"Metadata": "true"}))["name"])
            except (OSError, ValueError, KeyError, TypeError):
                self.sleep(5)
        return ""

    def spoken(self, **facts: Any) -> str:
        """What a word says, with the mark of the run and the name of this machine, so that it counts for no other."""
        return json.dumps({"mark": self.values["mark"], "machine": self.name()} | facts)

    def blob(self, method: str, container: str, name: str, body: Any = None, size: int = 0, timeout: float = 60, token: str = "") -> bytes:
        headers = {"Authorization": "Bearer " + (token or self.token(STORAGE)), "x-ms-version": "2021-08-06"}
        if method == "PUT":
            headers |= {"x-ms-blob-type": "BlockBlob", "Content-Length": str(size), "Content-Type": "application/octet-stream"}
        return self.ask(method, f"https://{self.values['store']}.blob.core.windows.net/{container}/{urllib.parse.quote(name)}", headers, body, timeout)

    def word(self, name: str, text: str = "") -> None:
        """A word for the tool: how far it is. It stands beside the results and is none of them. A word that does not arrive stops nothing."""
        body = text.encode()
        try:
            self.blob("PUT", "out", f"words/{self.values['job']}/{name}", body, len(body))
        except (OSError, ValueError, KeyError):
            print("the word did not arrive:", name, flush=True)

    def fetch(self, container: str, name: str, until: float) -> bytes:
        """One file. Roles can be some minutes late, and the case comes later than the machine, so it is asked again until the time is over."""
        while True:
            try:
                return self.blob("GET", container, name, timeout=300)
            except (OSError, ValueError, KeyError) as e:
                if self.now() >= until:
                    raise Bad(f"a file did not come: {type(e).__name__}") from None
            self.sleep(15)

    # -- the services ----------------------------------------------------------------------------------------------------------------------------------------

    def clock(self) -> None:
        """It ends only when the machine does."""
        while True:
            left = self.end - self.now()
            if left > 0 and not NOW.exists():
                self.sleep(min(left, 5))
                continue
            try:
                self.deallocate()
            except (OSError, ValueError, KeyError) as e:
                print("the deallocation was not taken:", type(e).__name__, flush=True)
            self.sleep(60)

    def wall(self) -> None:
        """Root alone reaches the addresses of the platform, and the solver's user reaches nothing but this machine itself. The user of the network service may still renew the address of the card."""
        rules = [("iptables", "-p", "udp", "-d", PLATFORM, "--dport", "67", "-m", "owner", "--uid-owner", "systemd-network", "-j", "ACCEPT"),
                 *(("iptables", "-d", place, "-m", "owner", "!", "--uid-owner", "0", "-j", "REJECT") for place in (METADATA, PLATFORM)),
                 *((tool, "!", "-o", "lo", "-m", "owner", "--uid-owner", USER, "-j", "REJECT") for tool in ("iptables", "ip6tables"))]
        for tool, *rule in rules:
            if self.run(tool, "-w", "10", "-C", "OUTPUT", *rule, stderr=subprocess.DEVNULL) != 0 and self.run(tool, "-w", "10", "-A", "OUTPUT", *rule) != 0:
                raise Bad("a rule of the firewall was not taken")

    def reaches(self, host: str, port: int, user: str = "") -> bool | None:
        """Whether a connection opens, as root or as another user. None when it cannot be told: the question itself timed out or did not start, and that is no refusal."""
        words = [sys.executable, "-c", PROBE, host, str(port)]
        try:
            code = self.run(*(["setpriv", f"--reuid={user}", f"--regid={user}", "--clear-groups", "--no-new-privs"] if user else []), *words, timeout=20, stderr=subprocess.DEVNULL)
        except OSError:
            return None
        return {0: True, CLOSED: False}.get(code)

    def prove_wall(self) -> None:
        """Root reaches the metadata, and the solver's user reaches a port that is opened for it on this machine, so both questions work. And nothing else answers that user."""
        if not self.reaches(METADATA, 80):
            raise Bad("root does not reach the metadata")
        with socket.create_server(("127.0.0.1", 0)) as own:
            if not self.reaches("127.0.0.1", own.getsockname()[1], USER):
                raise Bad("the user of the solver cannot be asked")
        if open_ones := [f"{host}:{port}" for host, port in ((METADATA, 80), (PLATFORM, 53), (PLATFORM, 80), (self.values["address"], 443)) if self.reaches(host, port, USER) is not False]:
            raise Bad("the user of the solver reaches, or it cannot be told, " + ", ".join(open_ones))

    # -- the first start -------------------------------------------------------------------------------------------------------------------------------------

    def set_up(self) -> None:
        """The clock comes first: whatever fails after it, the machine ends."""
        self.put(SELF, Path(__file__).read_text(encoding="utf-8"), 0o700)
        self.service("clock", "simple", "", "Restart=always\nRestartSec=5", "multi-user.target", "yes")
        if self.run("id", USER, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) != 0 and self.run("useradd", "--system", "--user-group", "--shell", "/usr/sbin/nologin", USER) != 0:
            raise Bad("the user of the solver was not made")
        for name in OFF:
            self.run("systemctl", "mask", "--now", name)
        Path("/etc/resolv.conf").unlink(missing_ok=True)
        self.put(Path("/etc/resolv.conf"), f"nameserver {PLATFORM}\n", 0o644)
        with Path("/etc/hosts").open("a", encoding="utf-8", newline="\n") as hosts:
            hosts.write(f"{self.values['address']} {self.values['store']}.blob.core.windows.net\n")
        self.service("wall", "oneshot", "Before=network-pre.target\nWants=network-pre.target", "RemainAfterExit=yes", "sysinit.target", "no")
        self.prove_wall()

    def service(self, word: str, kind: str, order: str, more: str, wanted: str, default: str) -> None:
        self.put(Path(f"/etc/systemd/system/cfdw-{word}.service"), UNIT.format(word=word, default=default, order=order, type=kind, self=SELF, more=more, wanted=wanted), 0o644)
        if self.run("systemctl", "daemon-reload") != 0 or self.run("systemctl", "enable", "--now", f"cfdw-{word}.service") != 0:
            raise Bad(f"the service {word} did not start")

    # -- the work ----------------------------------------------------------------------------------------------------------------------------------------------

    def work(self) -> None:
        self.word("began")
        if self.values["kind"] == "trial":   # no solve, and nothing but the two clocks ends it
            self.word("checked", self.spoken(tests=self.refusals()))
            return
        self.bring_bundle()
        self.word("installed")
        self.bring_case(datetime.fromisoformat(self.values["caseBy"]).timestamp())
        self.put(ETC / "bundle.sha256", self.values["bundle"] + "\n", 0o644)
        code = self.run("/bin/sh", "-c", OURS, timeout=max(1.0, self.end - STOP_WORK - self.now()), env={"PATH": "/usr/sbin:/usr/bin:/sbin:/bin", "AZ_BATCH_TASK_WORKING_DIR": str(HOME), "AZ_BATCH_JOB_ID": self.values["job"]})
        self.word("solved", self.spoken(exit=code))
        self.publish(HOME / "out")

    def refusals(self) -> dict[str, bool | None]:
        """The negative tests of the trial. True: it was refused, as it must be. None: it cannot be told, and that is no refusal. The public address of our own storage stands for every other account: the rule knows addresses and no names."""
        def refused(container: str) -> bool | None:
            """A 403 counts only for the writing itself, which goes out with a token that was had before."""
            try:
                token = self.token(STORAGE)
            except (OSError, ValueError, KeyError, TypeError):
                return None
            if not token:
                return None
            try:
                self.blob("PUT", container, "words/refused", b"x", 1, token=token)
                return False
            except urllib.error.HTTPError as e:
                return True if e.code == 403 else None
            except OSError:
                return None   # no answer is no refusal

        def closed(*place: Any) -> bool | None:
            opens = self.reaches(*place)
            return None if opens is None else not opens
        return {"public storage": closed(self.public_address(), 443), "internet": closed("1.1.1.1", 443), "metadata as the solver": closed(METADATA, 80, USER),
                "platform as the solver": closed(PLATFORM, 53, USER), "write image": refused("image"), "write case": refused("case")}

    def public_address(self) -> str:
        """What the name service says of our storage, past the host list of this machine: a question for an A record, and its last answer."""
        name = b"".join(bytes([len(p)]) + p.encode() for p in f"{self.values['store']}.blob.core.windows.net".split("."))
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
            s.settimeout(10)
            s.sendto(b"\x12\x34\x01\x00\x00\x01\x00\x00\x00\x00\x00\x00" + name + b"\x00\x00\x01\x00\x01", (PLATFORM, 53))
            said = s.recv(4096)
        if int.from_bytes(said[6:8]) < 1 or said[-6:-4] != b"\x00\x04":
            raise Bad("the name service gave no address")
        return socket.inet_ntoa(said[-4:])

    def keep(self, root: Path, name: str, body: bytes, digest: str) -> None:
        """A file under the name that a checked list gives it, when it is the one of the list, and when that name leads nowhere else."""
        if not re.fullmatch(r"(?:[\w+~:%@-][\w.+~:%@-]*/){0,8}[\w+~:%@-][\w.+~:%@-]*", name) or hashlib.sha256(body).hexdigest() != digest:
            raise Bad("a file is not the one of its list")
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(body)

    def bring_bundle(self) -> None:
        until, root = self.end - STOP_WORK, HOME / "bundle"
        manifest = self.fetch("image", "bundle/manifest.sha256", until)
        self.keep(root, "manifest.sha256", manifest, self.values["bundle"])
        for line in manifest.decode().splitlines():
            self.keep(root, line[66:], self.fetch("image", "bundle/" + line[66:], until), line[:64])

    def bring_case(self, by: float) -> None:
        """Its list comes last from the tool, so when that is there, the case is whole."""
        root = HOME / self.values["job"]
        request = self.fetch("case", self.values["job"] + "/request.json", by)
        self.keep(root, "request.json", request, self.values["request"])
        for file in json.loads(request)["files"]:
            self.keep(root, file["name"], self.fetch("case", f"{self.values['job']}/{file['name']}", self.now() + 300), file["sha256"])

    def publish(self, folder: Path) -> None:
        """The files of the fixed list that are there, each a regular file and no link, the list of the result last. One that does not go up in time leaves a result without its list, and that is none."""
        sent = 0
        for name in self.results:
            try:
                handle = os.open(folder / name, os.O_RDONLY | getattr(os, "O_NOFOLLOW", 0) | getattr(os, "O_BINARY", 0))
            except FileNotFoundError:
                continue
            with os.fdopen(handle, "rb") as file:
                facts = os.fstat(file.fileno())
                sent += facts.st_size
                if not stat.S_ISREG(facts.st_mode) or facts.st_size > FILE_MOST or sent > ALL_MOST:
                    raise Bad("a file of the result is no plain file, or too large")
                self.send(name, file, facts.st_size)

    def send(self, name: str, file: Any, size: int) -> None:
        while True:
            left = self.end - STOP_UPLOAD - self.now()
            if left <= 0:
                raise Bad("the time for the upload is over")
            try:
                file.seek(0)
                self.blob("PUT", "out", f"{self.values['job']}/{name}", Timed(self, file, self.end - STOP_UPLOAD), size, timeout=left)
                return
            except (OSError, ValueError, KeyError):
                self.sleep(5)


def main(argv: list[str]) -> int:
    machine = Machine(VALUES, RESULTS)
    if argv in (["clock"], ["wall"]):
        {"clock": machine.clock, "wall": machine.wall}[argv[0]]()
        return 0
    code = 0
    try:
        machine.set_up()
        machine.work()
    except Exception as e:   # whatever it is: the tool hears of it, and the machine ends
        print("stopped:", type(e).__name__, e if isinstance(e, Bad) else "", flush=True)
        machine.word("stopped", f"{type(e).__name__} {e if isinstance(e, Bad) else ''}".strip())   # the words of Bad are all in this file
        code = 1
    if VALUES["kind"] == "solve":
        machine.word("ended", str(code))
        NOW.touch()   # the clock asks for the deallocation now, and goes on asking
        machine.clock()   # and this one asks too, in case its service never started
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
