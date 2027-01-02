"""The look at Azure from outside the proof tool, for runs on one plain machine (Rulings 445, 446, 448 and 459): the one program that deletes, and it believes neither the tool nor its evidence alone.

It is started by a small caller outside the repository, `watch_vm.py`, which gives the name of the subscription, the log and the file with the sign of life: none of the three belongs into a repository.

  watch_vm.py before          exit 0 only when no group of ours is in our subscription and it was read
  watch_vm.py look            one look: groups of ours, each machine with its power state; the sign of life is written
  watch_vm.py loop <minutes>  a look every minute until two looks together show nothing after a group was seen, or the minutes are over
  watch_vm.py off             deallocate every machine in a group of ours by hand, then look
  watch_vm.py wipe <evidence.json>   delete the one group of that evidence, when every condition of Ruling 459 is shown there AND seen now, then look
  watch_vm.py wipe <evidence.json> <ruling> <group>   the same for a result that is given up (Ruling 491): the number of a ruling of the register, and the full name of the group.
                                     They take the place of the result alone: all that the machine wrote must still be on this disk, by the list of Azure now
The tool deletes nothing, so `wipe` is the only deletion there is. It refuses with words and exit 1 unless: the evidence shows the result at home (or that no case was sent), each thing with the
recorded request that made it, and each machine running and then deallocated twice; and its own calls show the same things and nothing else, each machine deallocated in three looks, the list of things twice, the last of both in the minute before the deletion, when no case was sent an empty container `case` and the tag result=none, and the files of the result right on this disk.
Only `off` and `wipe` change anything, and only in the subscription that the caller names, in a group that bears our name AND our mark. Off means deallocated or gone: a machine that is only stopped is still billed.
No name or id of a subscription is printed.
"""
from __future__ import annotations

import base64
import datetime
import hashlib
import json
import os
import re
import subprocess
import time
from collections.abc import Callable, Iterator
from pathlib import Path
from typing import Any

OURS, LOG, LIFE = "", Path("watch.log"), Path("watch-life.json")   # `main` sets them, and with no name nothing is read
PREFIX, MARK = "cfdw-proof-", ("cfdw", "burst-proof")
API = "2024-07-01"
OFF = ("deallocated", "gone")
FRESH = 60   # seconds, ours: the last list of all things and the last look at the power are not older than that when the deletion goes out


class NoAnswer(RuntimeError):
    """What Azure's tool said stays out of the log: it can hold an id or an address (the Security lens, 2027-01-01). Only the kind of call and a code go on."""


def az(*words: str) -> Any:
    what = " ".join(words[:2])
    try:
        done = subprocess.run(["cmd", "/c", "az", *words, "-o", "json", "--only-show-errors"], capture_output=True, encoding="utf-8", errors="replace", timeout=120)
    except subprocess.TimeoutExpired:
        raise NoAnswer(f"az {what}: no answer in 120 s") from None
    if done.returncode:
        code = re.search(r"\(([A-Za-z]{3,60})\)|(?:Code|code)\W{1,4}([A-Za-z]{3,60})", done.stderr)
        raise NoAnswer(f"az {what}: exit {done.returncode}, code {(code[1] or code[2]) if code else 'none'}")
    return json.loads(done.stdout or "null")


def say(text: str) -> None:
    line = datetime.datetime.now().strftime("%H:%M:%S ") + text
    print(line, flush=True)
    with LOG.open("a", encoding="utf-8", newline="\n") as f:
        f.write(line + "\n")


def subscriptions() -> list[tuple[str, str]]:
    # The human, 2027-01-01: only our subscription, no other one is read.
    found = [s for s in az("account", "list", "--all") if s["state"] == "Enabled" and s["name"] == OURS]
    if sum(s["name"] == OURS for s in found) != 1:
        raise RuntimeError("our subscription is not there exactly once")
    return [(chr(65 + i) + ("*" if s["name"] == OURS else ""), s["id"]) for i, s in enumerate(found)]


def ours(group: dict[str, Any]) -> bool:
    return group["name"].startswith(PREFIX) or (group.get("tags") or {}).get(MARK[0]) == MARK[1]


def is_marked(group: dict[str, Any]) -> bool:
    """Our name and our mark, both: else nothing in it is touched."""
    return group["name"].startswith(PREFIX) and (group.get("tags") or {}).get(MARK[0]) == MARK[1]


def machines(sub: str, group: str) -> Iterator[tuple[str, str, str, str | None]]:
    """(name, url, state): the power state, and 'unknown' when Azure does not say one."""
    base = f"https://management.azure.com/subscriptions/{sub}/resourceGroups/{group}/providers/Microsoft.Compute/virtualMachines"
    for vm in az("rest", "--method", "get", "--url", f"{base}?api-version={API}")["value"]:
        url = f"{base}/{vm['name']}"
        codes = [s["code"] for s in az("rest", "--method", "get", "--url", f"{url}/instanceView?api-version={API}").get("statuses", [])]
        power = [c.split("/", 1)[1] for c in codes if c.startswith("PowerState/")]
        yield vm["name"], url, power[0] if len(power) == 1 else "unknown", (vm.get("tags") or {}).get("run")


def remembered() -> dict[str, dict[str, Any]]:
    """Of each group that the looks before this one saw: its machines, and how many looks in a row did not find it."""
    try:
        said = json.loads(LIFE.read_text(encoding="utf-8"))
        known = {g: {"machines": list(k["machines"]), "absent": int(k["absent"])} for g, k in said.get("known", {}).items()}
        for row in said["machines"]:
            known.setdefault(row["group"], {"machines": [], "absent": 0})["machines"].append(row["name"])
        return known
    except (OSError, ValueError, KeyError, TypeError, AttributeError):
        return {}


def look() -> tuple[int, int, bool]:
    """(groups, machines that bill or may bill, blind). No list alone makes a thing go away: a group that was seen before is asked for by its name, and a machine that was seen before and is not in the list may bill, since nothing but the deletion of its group takes it away."""
    seen, rows, on, blind, known = 0, [], 0, False, remembered()
    for label, sub in subscriptions():
        try:
            groups = [g for g in az("group", "list", "--subscription", sub) if ours(g)]
            for name in sorted(known.keys() - {g["name"] for g in groups}):
                if az("group", "exists", "--subscription", sub, "--name", name) is False:
                    known[name]["absent"] += 1
                else:
                    groups.append({"name": name, "properties": {"provisioningState": "NOT IN THE LIST, and there by its name"}})
            for g in groups:
                seen += 1
                before = known.setdefault(g["name"], {"machines": [], "absent": 0})
                before["absent"] = 0
                tags = g.get("tags") or {}
                said = f"group {g['name']} in {label} {g['properties']['provisioningState']} result={tags.get('result', '-')} way={tags.get('way', '-')}"
                found = list(machines(sub, g["name"]))
                for name, _url, state, _run in found:
                    rows.append({"group": g["name"], "name": name, "state": state})
                    on += state not in OFF
                    said += f"; machine {name} {state}"
                for name in sorted(set(before["machines"]) - {f[0] for f in found}) if g["properties"]["provisioningState"] != "Deleting" else ():
                    rows.append({"group": g["name"], "name": name, "state": "unknown"})
                    on += 1
                    said += f"; machine {name} was there and is NOT IN THE LIST"
                before["machines"] = sorted({*before["machines"], *(f[0] for f in found)})
                say(said + ("" if found else "; no machine"))
        except NoAnswer as e:
            blind = True
            say(f"NOT READ: subscription {label}: {e}")
        except (RuntimeError, KeyError, TypeError) as e:
            blind = True
            say(f"NOT READ: subscription {label}: {type(e).__name__}")
    say(f"{seen} group(s), {on} machine(s) that bill or may bill" + (", LOOK INCOMPLETE" if blind else ""))
    part = LIFE.with_suffix(".part")
    part.write_text(json.dumps({"utc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "machines": rows, "blind": blind, "known": {g: k for g, k in known.items() if k["absent"] < 2}}), encoding="utf-8", newline="\n")
    os.replace(part, LIFE)
    return seen, on, blind


def each_group(act: Callable[[str, dict[str, Any]], None]) -> tuple[int, int, bool]:
    for _label, sub in subscriptions():
        for g in az("group", "list", "--subscription", sub):
            if ours(g):
                act(sub, g)
    return look()


def off(sub: str, g: dict[str, Any]) -> None:
    if not is_marked(g):
        say(f"NOT TOUCHED: group {g['name']} does not bear both our name and our mark")
        return
    run = (g.get("tags") or {}).get("run")
    for name, url, state, mark in machines(sub, g["name"]):
        if not run or mark != run:
            say(f"NOT TOUCHED: machine {name} does not bear the mark of this run; it is {state}")
        elif state not in OFF:
            az("rest", "--method", "post", "--url", f"{url}/deallocate?api-version={API}")
            say(f"asked to deallocate {name}, which was {state}")


class Refused(Exception):
    """Why the group stays."""


def need(true: Any, why: str) -> None:
    if not true:
        raise Refused(why)


def last(path: str | None) -> str:
    return (path or "").rpartition("/")[2].lower()


def result_is_right(said: dict[str, Any], folder: Path) -> None:
    """The files of the result on this disk, now: each of the evidence, and each that result.json names."""
    if said["what"] == "no case was sent":
        need(said["files"] == [], "the evidence says that no case was sent, and names files")
        return
    files = {f["name"]: (f["bytes"], f["sha256"]) for f in said["files"]}
    need("result.json" in files, "the evidence names no result.json")
    for name, (size, digest) in files.items():
        path = folder / "back" / Path(name).name
        need(path.is_file(), f"the file {Path(name).name} of the result is not on this disk")
        need((path.stat().st_size, hashlib.sha256(path.read_bytes()).hexdigest()) == (size, digest), f"the file {Path(name).name} of the result is not the one of the evidence")
    listed = {Path(f["name"]).name: (f["bytes"], f["sha256"]) for f in json.loads((folder / "back" / "result.json").read_text(encoding="utf-8"))["files"]}
    need(listed and all(files.get(n) == facts for n, facts in listed.items()), "result.json names a file that is not here as it was written")


def no_case_is_there(sub: str, group: dict[str, Any], said: dict[str, Any]) -> None:
    """The evidence alone is not believed: the tag of the group is still the one of its making, and, but for a trial, Azure shows the container `case` as empty."""
    need(group["tags"].get("result") == "none", "the group does not say that it holds no result")
    if said["kind"] == "trial":
        return
    stores = [r["name"] for r in said["things"]["rows"] if r["kind"] == "microsoft.storage/storageaccounts"]
    need(len(stores) == 1, "the evidence names no storage in which to look for a case")
    need(az("storage", "blob", "list", "--subscription", sub, "--auth-mode", "login", "--account-name", stores[0], "--container-name", "case") == [], "a case stands in the storage, or that was not read")


def register() -> Path:
    """The rulings of the primary checkout: what a worktree holds of them can be older, and can be a draft."""
    done = subprocess.run(["git", "-C", str(Path(__file__).resolve().parent), "rev-parse", "--path-format=absolute", "--git-common-dir"], capture_output=True, encoding="utf-8", timeout=30)
    need(done.returncode == 0 and done.stdout.strip(), "the primary checkout was not found")
    return Path(done.stdout.strip()).parent / "docs" / "notes" / "rulings.md"


def is_given_up(result: dict[str, Any], group: str, ruling: str, name: str) -> None:
    """Ruling 491: a person names the ruling and the one group. A result that is here, and a case that was never sent, have their own way."""
    need(re.fullmatch("[1-9][0-9]{0,4}", ruling) and re.search(rf"(?m)^### Ruling {ruling} ", register().read_text(encoding="utf-8")), "the number that was given is no heading in the register of rulings")
    need(name == group, "what was given is not the full name of the group of this evidence")
    need(result["shown"] is False, "what the evidence shows of the result is not given up by a ruling. Start the wipe without one")


def all_is_home(sub: str, said: dict[str, Any], folder: Path) -> None:
    """Each file that stands in the container `out` is on this disk, by size and by the sum that Azure keeps of it: a result in `back`, a word of the machine in `words`. An empty word says nothing but its name, and the log of the watch keeps that."""
    stores = [r["name"] for r in said["things"]["rows"] if r["kind"] == "microsoft.storage/storageaccounts"]
    need(len(stores) == 1, "the evidence names no storage in which to look for what was written")
    there = az("storage", "blob", "list", "--subscription", sub, "--auth-mode", "login", "--account-name", stores[0], "--container-name", "out", "--num-results", "*")
    need(isinstance(there, list) and there, "the list of what the machine wrote was not read, or it names nothing")
    jobs, names = set(), []
    for blob in there:
        found = re.fullmatch(r"(words/)?(cfdw-[0-9a-f]{32})/([A-Za-z][\w-]*(?:\.[\w-]+)*)", blob["name"])
        need(found, "a file stands in the storage whose name is not known")
        jobs.add(found[2])
        need(len(jobs) == 1, "the storage holds files of more than one run")
        name, size, digest = found[3], blob["properties"]["contentLength"], (blob["properties"].get("contentSettings") or {}).get("contentMd5")
        names.append(f"{name} ({size})")
        if found[1] and size == 0:
            continue
        need(digest, f"Azure gave no sum of {name}, so it cannot be compared")
        path = next((p for p in ((folder / "words" / name, folder / "words" / (name + ".txt")) if found[1] else (folder / "back" / name,)) if p.is_file()), None)
        need(path, f"the file {name} is not on this disk")
        body = path.read_bytes()
        need((len(body), base64.b64encode(hashlib.md5(body, usedforsecurity=False).digest()).decode()) == (size, digest), f"the file {name} is not the one that stands in Azure")   # the sum is Azure's own choice; it finds a wrong file, and is no seal
    say("All that the machine wrote is here: " + ", ".join(sorted(names)))


def things_are_the_same(sub: str, group: str, rows: list[dict[str, Any]]) -> None:
    """What stands there now is what the evidence names: type, name, time of creation and holder of each, and nothing more or less."""
    want = {(r["kind"], r["name"], datetime.datetime.fromisoformat(r["made"]), r["holder"]) for r in rows}
    now = az("resource", "list", "--subscription", sub, "--resource-group", group)
    need(isinstance(now, list), "the list of all things was not read")
    have = {(r["type"].lower(), r["name"].lower(), datetime.datetime.fromisoformat(r["createdTime"]), last(r.get("managedBy"))) for r in now}
    more, less = have - want, want - have
    need(not more, "something stands there that the evidence does not name: " + ", ".join(sorted(t[0] for t in more)))
    need(not less, "something of the evidence does not stand there any more: " + ", ".join(sorted(t[0] for t in less)))


def machines_are_off(sub: str, group: str, rows: list[dict[str, Any]], looks: tuple[int, ...] = (0, 30)) -> None:
    """Twice, half a minute apart, every machine that stands there is one of the evidence, and deallocated. `gone`, `stopped` and no word are not deallocated."""
    names = {r["name"] for r in rows if not r["never made"]}
    for wait in looks:
        time.sleep(wait)
        now = {name.lower(): state for name, _url, state, _run in machines(sub, group)}
        need(set(now) == names, "the machines that stand there are not those of the evidence")
        need(all(state == "deallocated" for state in now.values()), "a machine is not deallocated: " + ", ".join(sorted(set(now.values()) - {"deallocated"})))


def wipe(path: Path, *given: str) -> int:
    """Gives the exit. Everything is asked anew right before the deletion; the evidence alone deletes nothing, and the looks alone neither. `given`: the number of a ruling and the name of the group, for a result that is given up."""
    try:
        said = json.loads(path.read_text(encoding="utf-8"))
        name, parts = said["group"], {k: said[k] for k in ("result", "things", "machines")}
        need(re.fullmatch(PREFIX + "[0-9a-f]{12}", name), "the evidence names no group of ours")
        if given:
            is_given_up(parts["result"], name, *given)
        for key, what in (("result", "that the result is here, or that no case was sent"), ("things", "which request made each thing"), ("machines", "each machine running, and then deallocated twice")):
            need(given and key == "result" or parts[key]["shown"] is True, "the evidence does not show " + what)
        need(all(r["never made"] is True or r["running"]["at"] and r["the watch saw it running"]["at"] and [bool(x["at"]) for x in r["deallocated, twice"]] == [True, True] for r in parts["machines"]["rows"]), "a machine of the evidence was not seen running, and then deallocated twice")
        need(parts["things"]["rows"] and all(r["request"] not in ("", "not shown") and r["name"] for r in parts["things"]["rows"]), "a thing of the evidence has no recorded request")
        (_label, sub), = subscriptions()
        groups = [g for g in az("group", "list", "--subscription", sub) if g["name"] == name]
        need(len(groups) == 1, "the group does not stand in our subscription")
        need(is_marked(groups[0]) and said["mark"] and groups[0]["tags"].get("run") == said["mark"], "the group does not bear our mark and the mark of this run")
        if given:
            all_is_home(sub, said, path.parent)
        else:
            result_is_right(parts["result"], path.parent)
        machines_are_off(sub, name, parts["machines"]["rows"])
        if parts["result"]["what"] == "no case was sent":
            no_case_is_there(sub, groups[0], said)
        things_are_the_same(sub, name, parts["things"]["rows"])
        time.sleep(10)
        began = time.monotonic()   # last, so that the least can change before the deletion: all things once more, and the power of each machine once more
        things_are_the_same(sub, name, parts["things"]["rows"])
        machines_are_off(sub, name, parts["machines"]["rows"], (0,))
        if given:
            say(f"GIVEN UP by Ruling {given[0]}: the result of {name}. It was asked for by its full name")
        need(time.monotonic() - began < FRESH, f"the last answers took more than {FRESH} seconds, and something can have changed since. Start it again")
        az("group", "delete", "--subscription", sub, "--name", name, "--yes", "--no-wait")
    except Refused as e:
        say(f"NOT DELETED: {e}. The group stands; it comes to the Owner the same day.")
        return 1
    except NoAnswer as e:
        say(f"NOT DELETED, or not known: {e}. Look, and start again.")
        return 1
    except RuntimeError as e:   # of `subscriptions`: fixed words of our own
        say(f"NOT DELETED: {e}.")
        return 1
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as e:
        say(f"NOT DELETED: the evidence or an answer is not as it is known ({type(e).__name__}).")
        return 1
    say(f"asked to delete {name}")
    look()
    return 0


def loop(minutes: float) -> int:
    stop, seen, clear, failed = time.monotonic() + 60 * minutes, False, 0, 0
    while time.monotonic() < stop:
        try:
            n, _on, blind = look()
        except (RuntimeError, OSError, subprocess.SubprocessError, KeyError, ValueError) as e:
            n, blind = 1, True
            say(f"LOOK FAILED: {e if isinstance(e, NoAnswer) else type(e).__name__}")
        seen |= n > 0 and not blind
        failed = failed + 1 if blind else 0
        clear = clear + 1 if seen and not n and not blind else 0
        if failed >= 2:
            say(f"BLIND: {failed} looks together failed")
        if clear == 2:
            say("GONE by two looks from outside")
            return 0
        time.sleep(60)
    say("WATCH ENDS: " + ("a group was seen" if seen else "NO GROUP WAS EVER SEEN"))
    return 1


def main(words: list[str], ours: str, log: Path, life: Path) -> int:
    """Gives the exit. `ours` is the name of the one subscription that is read."""
    global OURS, LOG, LIFE
    OURS, LOG, LIFE = ours, log, life
    if not ours or words[:1] not in (["before"], ["look"], ["off"], ["loop"], ["wipe"]) or len(words) not in {"loop": (2,), "wipe": (2, 4)}.get(words[0], (1,)):
        print("before | look | off | loop <minutes> | wipe <evidence.json> [<number of the ruling> <full name of the group>]")
        return 2
    if words[0] == "loop":
        return loop(float(words[1]))
    if words[0] == "wipe":
        return wipe(Path(words[1]), *words[2:])
    n, _on, blind = each_group(off) if words[0] == "off" else look()
    return 1 if blind or words[0] == "before" and n else 0
