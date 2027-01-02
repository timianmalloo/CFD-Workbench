"""The queue of the mesh campaign: one line a case in campaign.jsonl, and the next one of it, one at a time.

    py -3.15 tools/azure/campaign.py list                                                     every case with its state, its highest and its likely cost
    py -3.15 tools/azure/campaign.py next --bundle FOLDER --folder NEW_FOLDER --spent SUM     the next case as a dry run: it shows the cost and sends nothing
    ... the same with --watch FILE --send --approve NAME:CAP                                  starts that one case; NAME must be the next one, so an old word approves nothing else
    py -3.15 tools/azure/campaign.py ended NAME --folder FOLDER                               after a `fetch`: the result in that folder is judged by the rule below
    py -3.15 tools/azure/campaign.py read NAME                                                a person read how it ended; before that no other case starts
    py -3.15 tools/azure/campaign.py set NAME ready|waits|stopped                             what a person found out; nobody sets `home`, `stalled` or `out-of-time`

It starts one case and then ends.

THE RULE OF SUCCESS, written down before the first start (Ruling 469): a case is solved when its run is Converged before its highest count of steps (2000 for a wing with
the product's own settings) AND the last y+ gate passed. Everything else that came home is not solved, and it never becomes `home`. The line keeps it as
one of two: OUT OF TIME when the clock ended the solve, with its last step and its largest residual there, for it was not shown to stall; and a STALL with its reason in every other case.
What holds the next start: a case that is `started` or `look`; any case that ended and that nobody has read; and for a line with `after`, each case that it names, until
that one is `home`. So a stall, and a case out of time in the same way, goes on holding the lines that name it, also when it was read, until a ruling changes those lines.

States: ready; waits (for what `waitsFor` says); started; home (solved, by the rule); stalled, out-of-time (a result is here, and it is not solved); stopped (no case was sent); look (a
result or a machine may stand in Azure). The run itself is burst_run.py with --way machine, and its two private values come from the environment, as there.
"""
from __future__ import annotations

import argparse
import contextlib
import json
import re
import sys
from collections.abc import Callable, Iterator
from decimal import ROUND_CEILING, Decimal
from pathlib import Path
from typing import Any

import burst_run
import machine_run

ROOT = Path(__file__).resolve().parents[2]
QUEUE = Path(__file__).with_name("campaign.jsonl")
STATES = ("ready", "waits", "started", "home", "stalled", "out-of-time", "stopped", "look")
OPEN, ENDED = ("started", "look"), ("home", "stalled", "out-of-time", "stopped")
NEEDS = ("name", "foil", "point", "why", "cells", "maxSteps", "likelySteps", "state")
AFTER = {2: "ready", 4: "ready", 1: "stopped"}   # by the exit of burst_run.py; 2 and 4 made nothing, or had no room. 0 and 3 brought a result, and that is judged. Every other exit is for a person to look at
BESIDE_SOLVE = 5          # minutes that the machine was on beside mesh and solve, in the run of 2027-01-02
STEPS = 2000              # of a wing when its point does not say another count
NAME = re.compile(r"[a-z0-9][a-z0-9.-]{0,60}")
FOIL = re.compile(r"(?:[a-z0-9][\w.-]*/)+[a-z0-9][\w.-]*\.foil")
# The words of a point, and nothing else: each goes onto the command line of a program that costs money.
WORD = re.compile(r"(speed|alpha|water|water-temp|refine|first-cell-um|cl-band|cd-band|max-iterations|watched-winglet)=(-?[0-9][0-9.]{0,11}(?:e-?[0-9]{1,2})?|salt|fresh|yes|no)")


def read(path: Path) -> list[dict[str, Any]]:
    rows = [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines() if line.strip()]
    before: dict[str, dict[str, Any]] = {}
    for row in rows:
        if not isinstance(row, dict) or any(n not in row for n in NEEDS) or not NAME.fullmatch(str(row["name"])) or row["state"] not in STATES or (row["state"] == "waits") != bool(row.get("waitsFor")):
            raise SystemExit("A line of the queue is not whole" + (f": {row['name']}." if isinstance(row, dict) and NAME.fullmatch(str(row.get("name"))) else "."))
        words = [WORD.fullmatch(w) if isinstance(w, str) else None for w in row["point"]] if isinstance(row["point"], list) else [None]
        given = {w[1]: w[2] for w in words if w}
        if len(given) != len(words) or not {"speed", "alpha"} <= given.keys() or not (row["foil"] == "" and row["state"] == "waits" or FOIL.fullmatch(str(row["foil"]))):
            raise SystemExit(f"A line of the queue has a word that no case has, or a drawing that is none: {row['name']}. Nothing was made.")
        if str(row["maxSteps"]) != given.get("max-iterations", str(STEPS)) or any(n not in before for n in row.get("after", ())):
            raise SystemExit(f"A line of the queue does not agree with itself, or comes before a case that it waits for: {row['name']}.")
        if row["name"] in before:
            raise SystemExit("Two lines of the queue have one name.")
        before[row["name"]] = row
    return rows


def write(path: Path, rows: list[dict[str, Any]]) -> None:
    new = path.with_suffix(".new")
    new.write_text("".join(json.dumps(r, ensure_ascii=False) + "\n" for r in rows), encoding="utf-8", newline="\n")
    new.replace(path)


def mark(path: Path, name: str, state: str, **more: Any) -> None:
    rows = read(path)
    for row in rows:
        if row["name"] == name:
            for old in ("waitsFor", "ended", "read"):
                row.pop(old, None)
            row |= {"state": state} | more
    write(path, rows)


def costs(row: dict[str, Any], size: str = "Standard_F16as_v7") -> tuple[int, Decimal, Decimal, int, int] | None:
    """The time limit, the highest cost, the likely cost, and the steps that fit at the average and at the early rate, at the prices of 2027-01-01; the start reads those of the day. None for a case whose cells nobody counted."""
    if not row["cells"]:
        return None
    rate = machine_run.DRY[size]
    minutes, fits, slow = machine_run.time_limit(row["cells"], row["maxSteps"])
    solve = row["cells"] * (machine_run.MESH_S + min(row["likelySteps"], fits) * machine_run.STEP_S) / 60 + BESIDE_SOLVE
    hours = Decimal(solve + machine_run.SETUP + machine_run.WIPE["wing"]) / 60
    return minutes, machine_run.highest("wing", rate, minutes=minutes), (rate * Decimal(solve) / 60 + machine_run.beside() * hours + machine_run.other("wing")).quantize(Decimal("0.01"), ROUND_CEILING), fits, slow


def held(rows: list[dict[str, Any]], row: dict[str, Any]) -> list[str]:
    """The cases that this one comes after and that are not solved."""
    state = {r["name"]: r["state"] for r in rows}
    return [n for n in row.get("after", ()) if state[n] != "home"]


def following(rows: list[dict[str, Any]]) -> dict[str, Any] | None:
    return next((r for r in rows if r["state"] == "ready" and not held(rows, r)), None)


def outcome(folder: Path, row: dict[str, Any]) -> tuple[str, str] | None:
    """`home`, `out-of-time` or `stalled` with its words, from what the product wrote of the run; None when that cannot be read."""
    try:
        said = json.loads((folder / "comparison.json").read_text(encoding="utf-8"))
        if said["azureState"] is None or not isinstance(said["converged"], bool):
            return None
        short = burst_run.falls_short(said, row["maxSteps"])
        if short and (clock := burst_run.out_of_time(folder, row["maxSteps"])):
            return "out-of-time", clock
        return ("stalled", "STALL: " + short) if short else ("home", f"{said['howItEnded']} (step {said['steps']})")
    except (OSError, ValueError, KeyError, TypeError):
        return None


def show(rows: list[dict[str, Any]]) -> None:
    print("Solved means: Converged before its highest count of steps, and the last y+ gate passed. What the clock ended is out of time, with its last step; everything else that came home is a stall. Both hold what stands behind them.")
    for row in rows:
        cost = costs(row)
        print(f"{row['state']:12}{row['name']:24}" + (f"{row['cells']:>11,} cells  limit {cost[0]} min  highest ${cost[1]}  likely ${cost[2]}  holds {cost[4]} to {cost[3]} steps" if cost else "cells not counted")
              + (f"  ONLY {cost[3]} of its {row['likelySteps']} likely steps fit" if cost and cost[3] < row["likelySteps"] else "")
              + (f"  after {', '.join(h)}" if (h := held(rows, row)) else "") + (f"  waits for: {row['waitsFor']}" if row.get("waitsFor") else "")
              + (f"  {row['ended']}" if row.get("ended") else "") + ("  NOT READ YET" if row["state"] in ENDED and not row.get("read") else ""))


@contextlib.contextmanager
def alone(home: Path) -> Iterator[None]:
    """One writer of the queue at a time, and for the whole of a run: a second caller is refused here, before it can touch the line of the first."""
    try:
        lock = burst_run.only_one(home / "campaign.lock")
    except burst_run.Stop:
        raise SystemExit("REFUSED: another command of the campaign is at work on this computer. Nothing was made, and the queue was not changed.") from None
    try:
        yield
    finally:
        lock.close()


def main(argv: list[str], path: Path = QUEUE, start: Callable[[list[str]], int] = burst_run.main, home: Path | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter, allow_abbrev=False)
    does = p.add_subparsers(dest="does", required=True)
    does.add_parser("list")
    change = does.add_parser("set")
    change.add_argument("name")
    change.add_argument("state", choices=["ready", "waits", "stopped"])
    change.add_argument("--waits-for")
    does.add_parser("read").add_argument("name")
    ended = does.add_parser("ended")
    ended.add_argument("name")
    ended.add_argument("--folder", required=True)
    run = does.add_parser("next", allow_abbrev=False)
    for name in ("bundle", "folder", "spent"):
        run.add_argument("--" + name, required=True)
    for name in ("watch", "size", "approve"):
        run.add_argument("--" + name)
    run.add_argument("--cap", type=int, default=int(burst_run.MOST["wing"]))
    run.add_argument("--send", action="store_true")
    a = p.parse_args(argv)
    if a.does == "list":
        show(read(path))
        return 0
    if a.does == "next" and not a.send:
        return following_run(a, path, start)
    with alone(home or burst_run.World().home):
        return following_run(a, path, start) if a.does == "next" else changed(a, path, p.error)


def changed(a: argparse.Namespace, path: Path, error: Callable[[str], None]) -> int:
    row = next((r for r in read(path) if r["name"] == a.name), None)
    if row is None:
        error("the queue has no such case")
        return 2
    if a.does == "read":
        if row["state"] not in ENDED:
            error("this case has not ended")
        mark(path, a.name, row["state"], read=True, **({"ended": row["ended"]} if row.get("ended") else {}))
    elif a.does == "ended":
        if row["state"] not in OPEN:
            error("this case is not one that was started and not ended")
        if (how := outcome(Path(a.folder), row)) is None:
            error("that folder holds no result that the product has read")
            return 2
        mark(path, a.name, how[0], ended=how[1])
        print(f"{a.name}: {how[0]}. {how[1]}")
    else:
        if row["state"] in ("home", "stalled", "out-of-time") or (a.state == "waits") != bool(a.waits_for):
            error("a case with a result keeps its state; and --waits-for goes with the state `waits` alone")
        mark(path, a.name, a.state, **({"waitsFor": a.waits_for} if a.waits_for else {}))
    return 0


def following_run(a: argparse.Namespace, path: Path, start: Callable[[list[str]], int]) -> int:
    rows = read(path)
    if left := [r["name"] for r in rows if r["state"] in OPEN]:
        print(f"REFUSED: {', '.join(left)} is not ended. Look at it first, and then say how it ended: campaign.py ended NAME --folder FOLDER, or campaign.py set NAME stopped. Nothing was made.")
        return 2
    if left := [r["name"] for r in rows if r["state"] in ENDED and not r.get("read")]:
        print(f"REFUSED: nobody has read how {', '.join(left)} ended. Then: campaign.py read NAME. Nothing was made.")
        return 2
    if (row := following(rows)) is None:
        print("No case of the queue is ready. Nothing was made.")
        return 2
    print(f"The next case: {row['name']}. {row['why']}")
    for other in rows[:rows.index(row)]:
        if other["state"] == "waits":
            print(f"   Before it stands {other['name']}, which waits for: {other['waitsFor']}")
    words = ["wing", "--way", "machine", "--foil", str(ROOT / row["foil"]), "--point", *row["point"], "--bundle", a.bundle, "--folder", a.folder, "--cap", str(a.cap), "--spent", a.spent]
    words += [w for n in ("watch", "size") if getattr(a, n) for w in ("--" + n, getattr(a, n))]
    if not a.send:
        return start(words)
    if a.approve != f"{row['name']}:{a.cap}":
        print(f"REFUSED: --approve must name this case and its cap: {row['name']}:{a.cap}. Nothing was made.")
        return 2
    mark(path, row["name"], "started")   # on the disk before the start: when this program is killed, the next start stops here
    try:
        code = start([*words, "--send", "--approve", f"wing:{a.cap}"])
    except SystemExit as e:   # its command line was refused, before anything
        mark(path, row["name"], "ready")
        raise e
    how = outcome(Path(a.folder), row) if code in (0, 3) else None
    if how:
        mark(path, row["name"], how[0], ended=how[1])
        print(f"{row['name']}: {how[0]}. {how[1]}. The next case starts after somebody has read this: campaign.py read {row['name']}")
    else:
        mark(path, row["name"], AFTER.get(code, "look"))
    return code


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")   # type: ignore[union-attr]
    sys.exit(main(sys.argv[1:]))
