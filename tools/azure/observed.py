"""What Azure said, as one list, and what it shows (docs/notes/azure-one-machine-run.md). machine_run.py writes each raw answer down at the one place where it calls Azure (`read`), asks the questions, and obeys.

The one rule: something good is concluded only from answers that show it. What is missing, late, old or without the word that is asked for shows nothing; what shows something else is never taken back by a later answer.
Nothing in Azure is deleted on a word of this file (Ruling 459).

- `listing`: all that stands in the group, each thing with the recorded request of ours that made it. It is known by its id together with the time at which Azure made it, as they were read right after our request and written down (`things`); a name or a mark alone says nothing.
- `power`: a machine is off. Only an answer about its power says so, and only for the moment of that answer. Until then its minutes count as billed.
- `half`: a half of the trial passed.

`power` and `half` name the answers that prove them, by their number in the list (`proof`, in words by `told`). No call and no clock in this file.
"""
from __future__ import annotations

import hashlib
import math
import re
from collections.abc import Iterable
from dataclasses import dataclass
from datetime import datetime, timedelta
from typing import Any

GAP = timedelta(minutes=20)     # what was not looked at for longer is not proven
FRESH = timedelta(minutes=10)   # the right to touch a machine rests on answers that are no older
LATE = timedelta(minutes=20)    # so late an entry of the log can be (S16)
APART = timedelta(minutes=2)    # two clocks
THRICE = 3                      # so many answers of the log must agree that no other hand is in it: two of them may leave it out
VMOPS = "microsoft.compute/virtualmachines/"
NOT_FOUND = ("ResourceNotFound", "ResourceGroupNotFound")
CARD = "cfdw-blob-nic"   # of the private endpoint: Azure makes it, and machine_setup.json gives it this name
# What each of our requests makes: kind and name (machine_setup.json, machine_end.json, machine.json; a test compares them), and what Azure shows it to hang on.
MAKES = {"machine_setup": (("microsoft.managedidentity/userassignedidentities/cfdw-node", ""), ("microsoft.network/networksecuritygroups/cfdw-nodes", ""), ("microsoft.network/virtualnetworks/cfdw-net", ""), ("microsoft.storage/storageaccounts/{store}", ""),
                           ("microsoft.network/privateendpoints/cfdw-blob", ""), (f"microsoft.network/networkinterfaces/{CARD}", "microsoft.network/privateendpoints/cfdw-blob")),
         "machine_end": (("microsoft.logic/workflows/cfdw-end", ""),),
         "machine": ((VMOPS + "{machine}", ""), ("microsoft.network/networkinterfaces/{machine}-nic", ""), ("microsoft.network/publicipaddresses/{machine}-ip", ""), ("microsoft.compute/disks/{machine}-os", VMOPS + "{machine}"))}
WHOSE = {"clock": "the clock inside", "app": "the stop of Azure", "person": "this command or the watch"}


@dataclass(frozen=True, slots=True)
class Seen:
    """One thing that one answer showed. `asked` and `at`: when the question went out, and when the answer was here."""

    n: int                  # the number of the answer
    asked: datetime
    at: datetime
    by: str                 # the question
    what: str               # the machine or the deployment; empty: the whole answer
    state: str              # the power in the word of Azure, `gone` when it is not found by its name, `there` from a question that knows no power; of a whole answer `whole`, `part`, `failed`, `none`, or `no group`
    run: str = ""           # the mark that it showed
    own: str = ""           # the id that Azure gives a machine once
    rows: tuple[Any, ...] = ()


@dataclass(frozen=True, slots=True)
class Thing:
    id: str
    kind: str
    run: str
    made: datetime | None   # by the clock of Azure
    holder: str             # what it hangs on: a disk on its machine, the card of the endpoint on the endpoint


@dataclass(frozen=True, slots=True)
class Act:
    act: str
    at: datetime
    status: str
    who: str
    claims: tuple[str, ...]


@dataclass(frozen=True)
class Ours:
    """What this run knows of its own before it asks: nothing in here came from an answer but the ids of the machines, which the first sight of each wrote down, and `things`."""

    place: str                  # /subscriptions/<id>/resourcegroups/<group>/providers/ in small letters
    mark: str
    things: dict[str, datetime]   # each thing that this run made, by its id, with the time at which Azure made it, as it was written down right after our request
    machines: dict[str, str]    # each machine that was asked for, with its id as `own_hash` gives it, or nothing when it was not seen yet
    asked: dict[str, datetime]
    store: str = ""             # the name of the storage account of this run


@dataclass(frozen=True)
class Power:
    """`sure`: proven off at this moment. `since`: from when on, without a gap. `again`: seen on after it was off. `gap`: it was off, and then nobody read its power for longer than GAP.
    `minutes`: from its request until it was proven off, or until now; so long it can have billed."""

    ran: Seen | None = None
    since: datetime | None = None
    sure: bool = False
    gone: datetime | None = None
    again: bool = False
    gap: bool = False
    minutes: float = 0.0
    proof: tuple[int, ...] = ()


@dataclass(frozen=True)
class Half:
    took: int | None                # minutes of the deallocation, and only when it passed
    why: str = ""
    final: bool = False             # no later answer can mend it
    proof: tuple[int, ...] = ()


# -- one raw answer, as what it shows ----------------------------------------------------------------------------------------------------------------------


def text(value: Any) -> str:
    return value if isinstance(value, str) else ""


def moment(value: Any) -> datetime | None:
    try:
        at = datetime.fromisoformat(value)
        return at if at.tzinfo else None
    except (TypeError, ValueError):
        return None


def option(words: tuple[str, ...], name: str) -> str:
    return words[words.index(name) + 1] if name in words else ""


def tags(row: dict[str, Any]) -> dict[str, Any]:
    return found if isinstance(found := row.get("tags"), dict) else {}


def read(n: int, asked: datetime, at: datetime, words: tuple[str, ...], said: Any, code: str) -> dict[str, list[Seen]]:
    """What one raw answer shows, for each group that it speaks of. An answer of another shape shows nothing, and that is written down too: the last answer to a question is the one that counts."""
    found: dict[str, list[Seen]] = {}

    def note(group: str, by: str, what: str, state: str, *more: Any) -> None:
        found.setdefault(group, []).append(Seen(n, asked, at, by, what, state, *more))

    def rows_of(good: Any) -> tuple[list[Any], str]:
        rows = [r for r in said if good(r)] if isinstance(said, list) and not code else []
        return rows, "failed" if code or not isinstance(said, list) else "whole" if len(rows) == len(said) else "part"

    if words[0] == "group":
        if code == "ResourceGroupNotFound" or words[1] == "exists" and said is False:
            note(option(words, "--name"), "group", "", "no group")
        return found
    group = option(words, "--resource-group")
    place = f"/resourcegroups/{group}/providers/".lower()

    def is_row(row: Any) -> bool:
        return isinstance(row, dict) and bool(text(row.get("name"))) and place in text(row.get("id")).lower() and text(row["id"]).lower().endswith("/" + row["name"].lower())
    if code == "ResourceGroupNotFound":
        note(group, " ".join(words[:2]), "", "no group")
    if words[:2] == ("vm", "list"):
        rows, state = rows_of(is_row)
        for row in rows:
            note(group, "vm list", row["name"], "there", text(tags(row).get("run")), text(row.get("vmid")))
        if code != "ResourceGroupNotFound":
            note(group, "vm list", "", state, "", "", tuple(r["name"] for r in rows))
    elif words[:2] in (("vm", "get-instance-view"), ("vm", "show")):
        name, by = option(words, "--name"), "its power" if words[1] != "show" else "vm show"
        if code in NOT_FOUND and words[1] != "show":
            note(group, by, name, "gone")
        elif code or not is_row(said) or said["name"] != name:
            note(group, by, name, "failed")
        else:
            view = said.get("instanceview")
            codes = [text(s.get("code")) for s in (view.get("statuses") if isinstance(view, dict) else None) or [] if isinstance(s, dict)]
            states = [c.split("/")[1] for c in codes if c.startswith("PowerState/")]
            note(group, by, name, states[0] if len(states) == 1 and states[0] else "no power", text(tags(said).get("run")), text(said.get("vmid")))
    elif words[:2] == ("resource", "list"):
        rows, state = rows_of(lambda r: is_row(r) and bool(text(r.get("type"))))
        things = tuple(Thing(r["id"].lower(), r["type"].lower(), text(tags(r).get("run")), moment(r.get("createdtime")), text(r.get("managedby")).lower()) for r in rows)
        note(group, "inventory", "", state, "", "", things)
    elif words[:3] == ("deployment", "group", "create"):
        note(group, "request", option(words, "--name"), "lost" if code else "answered")
    elif words[:2] == ("monitor", "activity-log"):
        of = option(words, "--resource-id").lower()
        acts, bad = [], code != "" or not isinstance(said, list)
        for row in said if isinstance(said, list) else []:
            try:
                claims = row.get("claims") or {}
                who = claims.get("http://schemas.microsoft.com/identity/claims/objectidentifier") or row.get("caller") or ""
                act, when = str(row["operationname"]["value"]).lower(), datetime.fromisoformat(row["eventtimestamp"])
                if str(row["resourceid"]).lower() == of and act.startswith(VMOPS):
                    acts.append(Act(act.removeprefix(VMOPS), when, str(row["status"]["value"]), str(who).lower(), tuple(sorted(str(c).rpartition("/")[2] for c in claims))))
            except (KeyError, TypeError, ValueError, AttributeError):
                bad = True
        if match := re.search(r"/resourcegroups/([^/]+)/", of):
            note(match[1], "log", of.rpartition("/")[2], "failed" if code or not isinstance(said, list) else "part" if bad else "whole", "", "", tuple(acts))
    return found


# -- what is ours -------------------------------------------------------------------------------------------------------------------------------------------


def own_hash(mark: str, own: str) -> str:
    return hashlib.sha256(f"{mark}|{own}".encode()).hexdigest()


def own_ids(seen: Iterable[Seen], g: Ours) -> dict[str, str]:
    """The id of each machine: the one that was written down, else the first one that came with our mark."""
    ids = {n: own for n, own in g.machines.items() if own}
    for s in seen:
        if s.own and s.what and s.what in g.machines and s.what not in ids and s.run == g.mark:
            ids[s.what] = own_hash(g.mark, s.own)
    return ids


def is_mine(s: Seen, g: Ours, ids: dict[str, str]) -> bool:
    return bool(s.own) and s.run == g.mark and ids.get(s.what) == own_hash(g.mark, s.own)


def shows_a_machine(s: Seen) -> bool:
    return bool(s.what) and s.by in ("vm list", "its power", "vm show") and s.state not in ("gone", "failed")


def makes(g: Ours, request: str) -> dict[str, str]:
    """The id of each thing that this request of ours makes, and the id of what it hangs on, or nothing."""
    kinds = MAKES["machine"] if request in g.machines else MAKES.get(request, ()) if request != "machine" else ()
    return {g.place + thing.format(store=g.store, machine=request): g.place + on.format(machine=request) if on else "" for thing, on in kinds}


def things(seen: Iterable[Seen], g: Ours) -> dict[str, datetime]:
    """
    Each thing that this run made, by its id, and when Azure made it. What was written down stands. New ones come only from a list of all things that was asked for right after our request: the thing is one that this request makes, hangs on what it must,
    and was made in the seconds from the request to its answer (and APART, for two clocks). FRESH after the request nothing new becomes ours, whatever an answer says.
    """
    found, requests = dict(g.things), {}
    for s in seen:
        if s.by == "request":
            requests[s.what] = s
        elif s.by == "inventory":
            for r in (r for r in requests.values() if s.asked <= r.at + FRESH):
                its = makes(g, r.what)
                found = {t.id: t.made for t in s.rows if t.id in its and (t.holder == its[t.id] if its[t.id] else t.holder in holders(g)) and t.made and r.asked - APART <= t.made <= r.at + APART} | found
    return found


def holders(g: Ours) -> set[str]:
    """What a thing of ours can hang on: nothing, or a machine or the endpoint of this run."""
    return {"", *(on for request in ("machine_setup", *g.machines) for on in makes(g, request).values())}


def request_of(t: Thing, g: Ours, known: dict[str, datetime]) -> str:
    """The request of ours that made it, by its id and by the very time at which it was made: a name is free again once our thing is gone. Another mark, or another holder, makes it somebody's. Empty when no recorded request made it."""
    if t.made is None or known.get(t.id) != t.made or t.run not in ("", g.mark) or t.holder not in holders(g):
        return ""
    return next((r for r in ("machine_setup", "machine_end", *g.machines) if t.id in makes(g, r)), "")


def listing(seen: list[Seen], g: Ours) -> tuple[Seen, list[tuple[Thing, str]]] | None:
    """The last list of all things in the group when it came whole, and of each thing the request that made it."""
    found, known = last(seen, "inventory"), things(seen, g)
    return (found, [(t, request_of(t, g, known)) for t in found.rows]) if found and found.state == "whole" else None


def is_another(seen: Iterable[Seen], g: Ours, name: str) -> bool:
    """Whether any answer ever showed a machine under this name that is not ours, or that does not show it."""
    ids = own_ids(seen := list(seen), g)
    return any(s.what == name and shows_a_machine(s) and not is_mine(s, g, ids) for s in seen)


def last(seen: list[Seen], by: str, what: str = "") -> Seen | None:
    return next((s for s in reversed(seen) if s.by == by and s.what == what), None)


def may_touch(seen: list[Seen], g: Ours, name: str, now: datetime) -> bool:
    """A machine is asked to go off only when the last list and the last question by its name both show our mark and our id, and no answer ever showed anything else under its name."""
    whole, power = last(seen, "vm list"), last(seen, "its power", name)
    listed = last(seen, "vm list", name)
    return (whole is not None and power is not None and listed is not None and listed.n == whole.n and whole.state == "whole" and min(whole.asked, power.asked) >= now - FRESH
            and not is_another(seen, g, name) and shows_a_machine(power))


# -- off, and what was billed --------------------------------------------------------------------------------------------------------------------------------


def power(seen: list[Seen], name: str, g: Ours, now: datetime) -> Power:
    """
    Off is two answers in a row about the power that say `deallocated`, or that it is not found by its name while the list does not show it. A list, and an answer without a word for the power, prove nothing and move no clock.
    Between two such moments nothing is proven when they are further apart than GAP.
    """
    ids = own_ids(seen, g)
    ran = since = at_last = gone = None
    again = gap = been_off = False
    unlisted: int | None = None
    row: list[Seen] = []    # the moments in a row at which it was off
    proof: list[int] = []
    for s in seen:
        if s.state == "no group" or s.by == "vm list" and not s.what and s.state == "whole" and name not in s.rows:
            unlisted = s.n
        if s.what != name or not shows_a_machine(s) and s.state != "gone" or s.state != "gone" and not is_mine(s, g, ids):
            continue
        if s.state != "gone":
            unlisted = None
            if gone or row and row[-1].state == "gone":     # it was not there yet, or the two differ
                row, since, gone, proof = [], None, None, []
        if s.by != "its power" or s.state == "no power" or s.state == "gone" and unlisted is None:
            continue
        if s.state not in ("deallocated", "gone"):
            if s.state == "deallocating":
                row = row if since else []
            else:
                again, row, since, proof = again or been_off, [], None, []
                ran = ran or (s if s.state == "running" else None)
            continue
        if row and not gone and s.asked - row[-1].at > GAP:
            gap, row, since, proof = gap or since is not None, [], None, []
        row.append(s)
        been_off = been_off or s.state == "deallocated"
        at_last = s.at
        if len(row) > 1:
            if since is None:
                since, proof = s.at, [row[-2].n, s.n]
            if gone is None and s.state == row[-2].state == "gone":
                gone = s.at
                proof += [unlisted or 0, row[-2].n, s.n]
    sure = since is not None and (gone is not None or now - at_last <= GAP)   # type: ignore[operator]
    if sure and not gone:
        proof.append(row[-1].n)
    return Power(ran, since if sure else None, sure, gone, again, gap or since is not None and not sure, max(0.0, ((since if sure else now) - g.asked[name]).total_seconds() / 60), tuple(dict.fromkeys(proof)) if sure else ())   # type: ignore[operator]


# -- a half of the trial -------------------------------------------------------------------------------------------------------------------------------------


def log_of(rows: Iterable[Act], tested: str, who: dict[str, str], ran: datetime, off: datetime, due: datetime) -> tuple[int | None, str, str]:
    """What the log shows: minutes of the deallocation by the tested end; why there is none; and the act of another hand. After that deallocation only requests of our two ends to deallocate once more may stand there, which start nothing."""
    ends, done, began = {v.lower(): "person" if k == "sign-in" else k for k, v in who.items() if v}, [], []   # a person stands in the log by the name of the sign-in, when it holds no object id
    for a in sorted(rows, key=lambda a: a.at):
        by = ends.get(a.who, "")
        if a.act == "write" and by in ("", "person") and a.at <= ran + APART:
            continue   # its creation
        if a.act == "deallocate/action" and (by == tested or by in ("clock", "app") and done):
            if by == tested and ran - APART <= a.at <= off + APART:
                (done if a.status == "Succeeded" else began).append(a.at)
            continue
        whose = f"by {WHOSE[by]}" if by else "by an identity that is none of ours" if a.who else "with no identity; it has these claims: " + (", ".join(a.claims[:30]) or "none")
        return None, "", f"another hand was at the machine, or the log does not say whose it was: {a.act} at {a.at:%H:%M:%S}, {a.status}, {whose}"
    if not done:
        return None, "the log of Azure shows no deallocation that succeeded, by the identity of the tested end, between the two sights. It holds: " + (", ".join(sorted({f"{a.act} {a.status}" for a in rows})) or "nothing of this machine"), ""
    return max(1, math.ceil((done[0] - (min(began) if began else min(due, done[0]))).total_seconds() / 60)), "", ""


def half(seen: list[Seen], name: str, g: Ours, tested: str, who: dict[str, str], off_by: datetime, due: datetime, watched: bool, now: datetime) -> Half:
    """
    Passed only when all of it was shown, in this order: running; off by the time that the page gives; the watch running, and then deallocated; and then three answers of the log, each asked later than the moment
    at which the machine was off by all the time that an entry can be late, each with the act of the tested end, and no act of another hand in any answer of the log. Until then the machine stays off.
    """
    p = power(seen, name, g, now)
    if is_another(seen, g, name):
        return Half(None, "an answer showed another machine under its name", True)
    if p.again or p.gap:
        return Half(None, "the machine came on again after it was off" if p.again else f"nobody read the power of the machine for more than {GAP.seconds // 60} minutes", True)
    if not p.ran:
        return Half(None, "the machine was not seen as running, with an id of its own", p.since is not None)
    if not p.since:
        return Half(None, "the machine was not seen as deallocated", now > off_by)
    if p.since > off_by:
        return Half(None, f"it was off only at {p.since:%H:%M:%S}, and {off_by:%H:%M:%S} was the latest", True)
    first = next((s for s in seen if s.by == "the watch" and s.what == name and s.state == "running"), None)
    then = next((s for s in reversed(seen) if s.by == "the watch" and s.what == name), None)
    if watched and not first:
        return Half(None, "the watch never saw this machine running", True)
    if watched and (not then or not first or then.state != "deallocated" or then.at <= first.at):
        return Half(None, "the watch does not show this machine as deallocated")
    logs = [s for s in seen if s.by == "log" and s.what == name]
    *_, hand = log_of({a for s in logs for a in s.rows}, tested, who, p.ran.at, p.since, due)
    if hand:
        return Half(None, hand, True)
    late = [s for s in logs if s.state == "whole" and s.asked >= p.since + LATE]
    why, good, took = f"the log of Azure was not read {THRICE} times late enough", [], 0
    for s in late:
        found, why_not, _ = log_of(s.rows, tested, who, p.ran.at, p.since, due)
        if found is None:
            why = why_not
        else:
            good.append(s.n)
            took = max(took, found)
    if len(good) < THRICE:
        return Half(None, why)
    return Half(took, proof=(p.ran.n, *p.proof, *([first.n, then.n] if watched and first and then else []), *good[-THRICE:]))


def told(seen: list[Seen], proof: tuple[int, ...]) -> str:
    """The answers of a proof in words, with no name and no id of Azure."""
    found: dict[int, str] = {}
    for s in seen:
        if s.n in proof and s.n not in found:
            found[s.n] = f"{s.at:%H:%M:%S} {s.by}: {s.state}" + (f", {len(s.rows)} entries" if s.by in ("log", "inventory") else "")
    return "; ".join(found[n] for n in sorted(found))
