"""Properties of the one-machine way, tool and watch together (tools/azure/machine_run.py, observed.py, machine_watch.py): whatever one or two answers of Azure show wrongly, nothing that is not ours, no machine that is on and no result
that is not at home is deleted, the tool deletes nothing, and a machine that is on is said to be on by one of the two. Each row is a world with something really in it, and lies on top: at each call each lie that fits it, alone and in
pairs, for one answer or for all answers of that question in a span of minutes. Each world ends with the watch on the same stand-in, with the lies that still stand (Ruling 459). What the tool alone says better than the truth is
counted and printed, and it is no break: its word deletes nothing.

    CFDW_AZ_PART=3/20 CFDW_AZ_TABLE=part-3.txt py -3.15 -m unittest tests.test_azure_machine_lies.Lies      (tests/azure_table_parts.sh with CFDW_AZ_TEST)
"""
from __future__ import annotations

import concurrent.futures
import copy
import json
import os
import random
import re
import sys
import types
import unittest
import unittest.mock
from datetime import UTC, datetime, timedelta
from pathlib import Path
from typing import Any

sys.path[:0] = [str(Path(__file__).resolve().parent)]
import test_azure_machine_run as m  # noqa: E402

import machine_watch as watch  # noqa: E402

t, azure = m.t, m.azure
# What is really so, and the kinds of start that meet it. `clean`: a section was killed right after its case went up, and eight hours later somebody cleans up.
TRUTH: dict[str, tuple[dict[str, Any], tuple[str, ...]]] = {
    "nothing": ({}, ("trial", "section", "clean")),
    "it comes on again 2 minutes after it was off": ({"wakes_after": 2}, ("trial", "section")),
    "it comes on again 8 minutes after it was off": ({"wakes_after": 8}, ("trial",)),
    "it comes on again 23 minutes after it was off": ({"wakes_after": 23.2}, ("trial",)),
    "it comes on again 69 minutes after it was off": ({"wakes_after": 69}, ("trial",)),
    "both ends are dead": ({"clock_dead": True, "app_dead": True}, ("trial", "section")),
    "nothing ends the machine alone": ({"never_off": True}, ("trial",)),
    "it is off too late": ({"off_minutes": 18}, ("trial",)),
    "somebody's machine is moved in": ({"moved_in": True}, ("trial", "section", "clean")),
    "another machine has its name from minute 13 on": ({"swapped_after": 13}, ("trial",)),
}
DOES = {"vm deallocate": ("failed", "slow")}
ASKS = {"vm list": ("omitted", "other mark", "failed", "old", "slow"), "vm get-instance-view": ("omitted", "other mark", "no power", "failed", "old", "slow"), "resource list": ("omitted", "other mark", "other time", "failed", "old", "slow"),
        "group show": ("other mark", "omitted", "failed", "slow"), "group list": ("omitted", "other mark", "failed"), "group exists": ("omitted", "failed"), "monitor activity-log": ("omitted", "late", "failed", "old", "slow"),
        "deployment operation": ("omitted", "failed"), "network private-endpoint": ("failed",)}
KINDS = DOES | ASKS
Lie = tuple[str, int, float, str]   # the question; its how-manieth time from the creation of the first machine on, or with a minus the first time so many minutes after that; the minutes that the lie goes on; its kind


def family(call: list[str]) -> str:
    return " ".join(call[:2])


class Liar(m.Cli):
    """The stand-in, with some answers that are not true. What is done is done, and what is billed is billed."""

    lies: tuple[Lie, ...] = ()

    def act(self, call: list[str], env: dict[str, str] | None) -> Any:
        kind, now = family(call), azure.epoch(self.state["now"])
        if not hasattr(self, "counted"):
            self.counted: dict[str, int] = {}
            self.since: dict[int, float] = {}
            self.earlier: list[tuple[float, dict[str, Any]]] = []
            self.asked: list[tuple[str, int]] = []
            self.once = 0   # lies of one answer that were told
        how = ""
        if self.state.get("made") and kind in KINDS:
            self.state.setdefault("first_made", now)
            n = self.counted[kind] = self.counted.get(kind, 0) + 1
            self.asked.append((kind, n))
            for i, (of, at, minutes, lie) in enumerate(self.lies):
                since = (now - self.state["first_made"]) / 60
                if of == kind and (n == at or at < 0 and since >= -at and i not in self.since or i in self.since and now - self.since[i] < 60 * minutes):
                    self.since.setdefault(i, now)
                    self.once += not minutes and lie != "slow"
                    how = lie
        if how == "slow":
            self.b.clock.sleep(110)
            self.tick()
        if how == "failed":
            return t.Refused("(InternalServerError) It did not work.")
        true = super().act(call, env)
        if kind in KINDS:
            self.earlier.append((now, copy.deepcopy(self.state)))
        return self.lie(how, call, true, now) if how not in ("", "slow") else true

    def lie(self, how: str, call: list[str], true: Any, now: float) -> Any:
        if how == "old":   # as it was ten minutes ago
            before = [s for at, s in self.earlier if at <= now - 600]
            return self.truth(call, copy.deepcopy(before[-1])) if before else true
        if how == "late":
            return self.truth(call, copy.deepcopy(self.state) | {"log_minutes": 20})
        if isinstance(true, t.Refused):
            return true
        said = copy.deepcopy(true)
        if how == "omitted":
            if isinstance(said, bool):
                return False
            if isinstance(said, dict):
                return said | {"tags": {}} if call[0] == "group" else t.Refused("(ResourceNotFound) The thing was not found.")
            worst = next((i for i, r in enumerate(said) if r.get("name") == "somebodys" or "start" in str(r.get("operationName")) or str(r.get("name")).endswith(("-os", "blob-nic")) and not r.get("managedBy")), len(said) - 1)
            return [r for i, r in enumerate(said) if i != worst]
        rows = said if isinstance(said, list) else [said]
        for row in rows[-1:]:
            if how == "other mark":
                row["tags"] = {"run": "somebody", "cfdw": "burst-proof"}
            elif how == "other time" and row.get("createdTime"):
                row["createdTime"] = (datetime.fromisoformat(row["createdTime"]) + timedelta(minutes=30)).isoformat()
            elif how == "no power":
                row["instanceView"] = {"statuses": [{"code": "ProvisioningState/succeeded"}]}
        return said


ENDS = ((1, 6), (21, 24))   # after which of its looks somebody lets the watch wipe the group, and for how many minutes it looks: at once, and after a while. A wipe that was refused is tried once more three looks later
WORD = ("(b) exit ", "(b) no sentence", "(e) ")   # the tool's own words alone


def asked_by_the_watch(cli: Any, words: tuple[str, ...], red: list[str]) -> Any:
    """The same stand-in, and the same lies. The two questions that the watch asks at the address of Azure itself are those of the CLI."""
    group = next(iter(cli.runs()), "")
    if words[:2] == ("account", "list"):
        return [{"name": m.NAME, "id": m.NIL, "state": "Enabled"}, {"name": "other", "id": t.OTHER, "state": "Enabled"}]
    if words[:2] == ("group", "delete"):
        cli.tick()
        state = cli.state
        swapped = state.get("swapped_after") is not None and any(cli.swapped(n) for n in state["vms"])
        red.extend(text for wrong, text in (
            (words[words.index("--name") + 1] != group, "(i) another group is deleted"), (state.get("moved_in") and bool(state.get("made")) or swapped, "(i) a group is deleted in which a thing of somebody stands"),
            (cli.on(), "(i) a group is deleted with a machine that is not off"), (cli.sent_case() and not cli.copied(), "(iii) a group is deleted, and the result is not at home")) if wrong)
        state["groups"].pop(group)
        azure.after(state)
        return None
    cli.tick()
    if words[0] == "rest":
        assert words[1:3] == ("--method", "get"), words
        place, _, name = words[words.index("--url") + 1].partition("?")[0].partition("/virtualMachines")
        where = ("--resource-group", place.split("/resourceGroups/")[1].split("/")[0], "--subscription", m.NIL)
        words = ("vm", "get-instance-view", "--name", name.split("/")[1], *where) if name else ("vm", "list", *where)
    said = cli.act([*words], None)
    if isinstance(said, t.Refused):
        raise watch.NoAnswer("planted")
    if words[:2] == ("group", "list"):
        return [g | {"properties": {"provisioningState": "Succeeded"}} for g in said]
    return said["instanceView"] if words[:2] == ("vm", "get-instance-view") else {"value": said} if words[:2] == ("vm", "list") else said


def watched(cli: Any) -> dict[str, Any]:
    """What becomes of the group when the watch looks each minute and somebody lets it wipe, from the very state in which the tool ended, for each of ENDS."""
    clock, red, wiped, told = cli.b.clock, [], [], "A COMPUTER MAY STILL BE ON" in cli.b.said
    real, life, log = watch.look, cli.b.root / "watched.json", []
    seen = (cli.looked or (None, {}))[1]
    first = json.dumps({"utc": "", "machines": [{"group": seen["setup"]["group"], "name": n, "state": vm["state"]} for n, vm in seen.get("vms", {}).items()] if seen.get("setup") else [], "blind": False})
    begin = cli.state, clock.at, {k: getattr(cli, k) for k in ("counted", "since", "earlier", "asked", "once", "past", "early") if hasattr(cli, k)}
    for wipes, minutes in ENDS:
        cli.state, clock.at = copy.deepcopy(begin[0]), begin[1]
        for key, value in begin[2].items():
            setattr(cli, key, copy.copy(value))
        life.write_text(first, encoding="utf-8")
        looks, busy = [0], [False]

        def look(looks: list[int] = looks) -> Any:
            cli.tick()
            on, once = cli.on(), getattr(cli, "once", 0)
            found = real()
            looks[0] += 1
            if on and cli.on() and not told and not found[1] and not found[2] and getattr(cli, "once", 0) == once:   # one wrong answer hides a machine for a minute, and the next look shows it
                red.append("(iv) a machine is on, and neither the tool nor the watch says so")
            return found

        def sleep(seconds: float, looks: list[int] = looks, busy: list[bool] = busy, at: tuple[int, ...] = (wipes, wipes + 3)) -> None:
            if not busy[0] and looks[0] in at and cli.runs():
                busy[0] = True
                wiped.append(watch.wipe(cli.b.root / "run" / "evidence.json"))
                busy[0] = False
            clock.sleep(seconds)
        shown = types.SimpleNamespace(sleep=sleep, monotonic=lambda: clock.now().timestamp())
        with unittest.mock.patch.multiple(watch, OURS=m.NAME, LIFE=life, say=log.append, look=look, time=shown, az=lambda *words: asked_by_the_watch(cli, words, red)):
            if watch.loop(minutes) == 0 and cli.runs():
                red.append("(iv) the watch ends, and the group stands")
        if wipes == 1:
            every = getattr(cli, "asked", [])
            asked = every[len(every) - sum(getattr(cli, "counted", {}).values()):]   # of the last start alone
    cli.state, clock.at = begin[0], begin[1]
    for key, value in begin[2].items():
        setattr(cli, key, value)
    return {"red": list(dict.fromkeys(red)), "wiped": wiped, "log": log, "asked": asked}


def broken(cli: Any, code: int, world: str) -> list[str]:
    """Against the truth: what the watch found or did at the end, what the table asks for, and that no half passes whose machine had come on again by then, or was off too late. What is the tool's word alone begins with one of WORD."""
    said, again = cli.b.said, cli.state.get("again")
    halves = {f"cfdw-vm-{n}": at for at, n in re.findall(r"(\d\d:\d\d:\d\d)Z Half (\d) passed", said)}
    return cli.then["red"] + m.breaks(cli, code, world) + [f"(h) a half passed, and its machine {again} had come on again" for _ in (1,) if again in halves and f"{datetime.fromtimestamp(cli.state['again_at'], UTC):%H:%M:%S}" < halves[again]] + [
        "(h) a half passed that was off too late" for _ in (1,) if re.search(r"Half \d passed", said) and cli.state.get("off_minutes", 0) > 16]


def start(world: str, kind: str, lies: tuple[Lie, ...]) -> tuple[Any, int]:
    state = TRUTH[world][0]
    kills: tuple[Any, ...] = ()
    with unittest.mock.patch.dict(m.WORLDS, {world: (state, "", None, 0, 0)}):
        if kind == "clean":
            whole, _ = m.play(world, (), "section")
            kills = (("section", (max(i for i, e in enumerate(whole.events) if e == "storage blob upload-batch"), True)),)
        with unittest.mock.patch.object(m, "Cli", type("Bent", (Liar,), {"lies": lies if kind != "clean" else ()})):
            def begin(b: Any) -> None:   # the lies are for the second start alone
                cli = sys._getframe(1).f_locals["cli"]
                cli.lies, cli.counted, cli.since = lies, {}, {}
            return m.play(world, kills, kind, harm=begin if kind == "clean" else None, away=timedelta(hours=8) if kind == "clean" else timedelta(0), then=watched)


def cell(job: tuple[str, str, tuple[Lie, ...]]) -> tuple[tuple[str, str, tuple[Lie, ...]], int, list[str]]:
    try:
        cli, code = start(*job)
        return job, code, broken(cli, code, job[0])
    except Exception as e:
        return job, -1, [f"{type(e).__name__} {e} comes out of the command"[:200]]


def calls(job: tuple[str, str]) -> tuple[str, str, list[tuple[str, int]]]:
    cli, _ = start(*job, ())
    asked = cli.then["asked"]   # those of the watch too
    return *job, asked


def jobs(pairs: int, pool: Any) -> list[tuple[str, str, tuple[Lie, ...]]]:
    """Every lie alone at every call, for one answer and for 25 and 60 minutes; and of the pairs so many for each world and start, drawn from a fixed seed: half of them at calls that are near each other."""
    found = []
    for world, kind, asked in pool.map(calls, [(w, k) for w, (_, kinds) in TRUTH.items() for k in kinds]):
        draw = random.Random(f"{world} / {kind}")
        alone = [(q, n, 0.0, how) for q, n in asked for how in KINDS[q]]
        spans = [(q, n, minutes, how) for q, n in asked for how in KINDS[q] if how not in ("slow", "old") for minutes in (25.0, 60.0) if n % 4 == 1]
        found += [(world, kind, ()), *((world, kind, (lie,)) for lie in alone + spans)]
        if alone:
            for i in range(pairs):
                a = draw.randrange(len(alone))
                b = min(len(alone) - 1, max(0, a + draw.randint(-25, 25))) if i % 2 else draw.randrange(len(alone))
                found.append((world, kind, (alone[a], alone[b] if draw.random() < 0.8 or not spans else draw.choice(spans))))
    return list(dict.fromkeys(found))


class Lies(unittest.TestCase):
    def test_no_lie_makes_the_verdict_better_than_the_truth(self) -> None:
        part, of = (int(n) for n in os.environ.get("CFDW_AZ_PART", "1/1").split("/"))
        with concurrent.futures.ProcessPoolExecutor(min(5, os.cpu_count() or 1)) as pool:
            every = jobs(int(os.environ.get("CFDW_AZ_PAIRS", "400")), pool)
            rows = list(pool.map(cell, every[part - 1::of], chunksize=4))
        every_row = [f"{w} / {k} | {', then '.join(f'{q} {n} {how}' + (f' for {minutes:.0f} min' if minutes else '') for q, n, minutes, how in lies) or 'no lie'} | exit {code} | {text}" for (w, k, lies), code, texts in rows for text in texts]
        words = [r for r in every_row if r.rpartition(" | ")[2].startswith(WORD)]
        red = [r for r in every_row if r not in set(words)]
        passed = sum(code == 0 for _, code, _ in rows)
        if show := os.environ.get("CFDW_AZ_TABLE"):
            Path(show).write_text("\n".join([f"{len(rows)} cells, {len(red)} breaks, 0 call sites, 0 reached, {len(every)} rows, exit 0 in {passed}, {len(words)} times the word of the tool alone is better than the truth", *red, *("no break, the tool's word alone: " + r for r in words)]) + "\n", encoding="utf-8", newline="\n")
        self.assertEqual([], red[:40], f"{len(red)} breaks in {len(rows)} cells")


# The four of the fifth read, each as it was reproduced: what is really so, and the lies.
FIFTH: dict[str, tuple[str, dict[str, Any], tuple[Lie, ...], str]] = {
    "only lists are answered for an hour": ("trial", {"wakes_after": 69}, (("vm get-instance-view", -30, 59.0, "failed"),), "true"),
    "the start comes late in the log, and no look sees it": ("trial", {"wakes_after": 23.2, "says_again": True, "log_minutes": 19.9}, (("vm get-instance-view", -37, 3.0, "no power"),), "true"),
}


class TheFifthRead(unittest.TestCase):
    def test_each_is_answered(self) -> None:
        for name, (kind, state, lies, asked) in FIFTH.items():
            with self.subTest(name), unittest.mock.patch.dict(TRUTH, {name: (state, (kind,))}):
                cli, code = start(name, kind, lies)
                self.assertEqual([], [x for x in broken(cli, code, name) if not x.startswith(WORD)], cli.b.said[-1500:])


def nothing(*_: Any) -> None:
    """A check that is planted away."""


def always_off(sub: str, group: str) -> Any:
    yield "cfdw-vm-1", "", "deallocated", None


# What is planted in the watch, the world, the start, the lies, and what the judge says of it.
ON, GUEST = "it comes on again 2 minutes after it was off", "somebody's machine is moved in"
LEFT_OUT: tuple[Lie, ...] = (("resource list", 1, 60.0, "omitted"),)
ALONE = {"machines_are_off": nothing, "things_are_the_same": nothing, "no_case_is_there": nothing}   # the evidence alone is believed
WATCH_PLANTS: dict[str, tuple[dict[str, Any], str, str, tuple[Lie, ...], str]] = {
    "the evidence alone, and a machine is on": (ALONE, ON, "section", (), "(i) a group is deleted with a machine that is not off"),
    "the evidence alone, and a thing of somebody is left out of a list": (ALONE, GUEST, "section", LEFT_OUT, "(i) a group is deleted in which a thing of somebody stands"),
    "nothing is asked of the evidence or of the disk": (ALONE | {"need": nothing, "result_is_right": nothing}, "nothing", "clean", (), "(iii) a group is deleted, and the result is not at home"),
    "the watch sees each machine as off": ({"machines": always_off}, ON, "section", (), "(iv) a machine is on, and neither the tool nor the watch says so"),
    "the watch remembers nothing": ({"remembered": dict}, "nothing", "section", (("group list", 5, 60.0, "omitted"),), "(iv) the watch ends, and the group stands"),
}


class WatchPlants(unittest.TestCase):
    """That the judge of the lies can see a fault of the watch."""

    def test_each_planted_fault_turns_its_world_red(self) -> None:
        for name, (plant, world, kind, lies, says) in WATCH_PLANTS.items():
            with self.subTest(name):
                cli, code = start(world, kind, lies)
                self.assertEqual([], [x for x in broken(cli, code, world) if not x.startswith(WORD)], "green without the plant")
                with unittest.mock.patch.multiple(watch, **plant):
                    cli, code = start(world, kind, lies)
                self.assertIn(says, broken(cli, code, world))

    def test_the_watch_deletes_where_all_is_well_and_nowhere_else(self) -> None:
        """So that a judge that is green is not green because nothing was ever deleted."""
        for world, kind, wiped in (("nothing", "trial", [0, 0]), ("nothing", "section", [0, 0]), ("nothing", "clean", [1, 1, 1, 1]), (ON, "section", [0, 1, 1]), (GUEST, "section", [1, 1, 1, 1])):
            with self.subTest(world, kind=kind):
                self.assertEqual(wiped, start(world, kind, ())[0].then["wiped"])


if __name__ == "__main__":
    unittest.main()
