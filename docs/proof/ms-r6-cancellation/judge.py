"""The rule of README, section 2 (stdlib only).

    py -3.15 judge.py selftest                       planted results: each outcome must come out where it is planted
    py -3.15 judge.py add <wing> <level> <case dir>  puts one finished solve of run.sh into results.csv
    py -3.15 judge.py <second wing>                  the verdict against the example, for the levels that are there
"""

from csv import DictReader, DictWriter
import json
from pathlib import Path
import subprocess
import sys

HERE = Path(__file__).resolve().parent
TABLE = HERE / "results.csv"
FIELDS = ("wing", "level", "run", "cells", "cl", "cd", "cl_creep", "cd_creep", "state")
SHARE, SAFETY, BAR = 0.5, 3.0, 4.0  # half of the mean step of the two wings; the factor of FR-086; today's bar in per cent


def read():
    with open(TABLE, newline="") as stream:
        return list(DictReader(stream))


def levels(rows, wing):
    out = {}
    for r in rows:
        if r["wing"] == wing:
            assert r["level"] not in out, f"{wing} {r['level']} stands twice"
            assert r["state"] == "Converged", f"{wing} {r['level']}: {r['state']}; the study stops here (README, section 2)"
            out[r["level"]] = {k: float(r[k]) for k in ("cells", "cl", "cd", "cl_creep", "cd_creep")}
    return out


def pair(one, two, low, high):
    """The step of each wing, the step of their difference, and the iterative noise, between two levels."""
    e1, e2 = one[low]["cd"] - one[high]["cd"], two[low]["cd"] - two[high]["cd"]
    noise = sum(w[level]["cd_creep"] for w in (one, two) for level in (low, high))
    ratio = sum((w[high]["cells"] / w[low]["cells"]) ** (1 / 3) for w in (one, two)) / 2
    mean = (one[high]["cd"] + two[high]["cd"]) / 2
    bars = [100 * SAFETY * (abs(e1 - e2) + noise) / (ratio ** p - 1) / mean for p in (1, 2)]
    return e1, e2, e1 - e2, noise, ratio, bars


def judge(one, two, say=print):
    def show(name, values):
        e1, e2, s, noise, ratio, bars = values
        say(f"{name}: steps {e1:+.3e} and {e2:+.3e}, their difference {s:+.3e}, noise {noise:.2e}, ratio {ratio:.3f}; bar on the difference {bars[0]:.1f} % at order 1, {bars[1]:.1f} % at order 2")

    if "medium" not in two:
        say("the medium level of the second wing is missing: no verdict")
        return None
    first = pair(one, two, "coarse", "medium")
    show("coarse to medium", first)
    usual = (abs(first[0]) + abs(first[1])) / 2
    if abs(first[2]) - first[3] > SHARE * usual:
        return "DOES NOT CANCEL"
    if "fine" not in two:
        say("not refused at the medium level: the fine solve may run")
        return "GO ON"
    whole, last = pair(one, two, "coarse", "fine"), pair(one, two, "medium", "fine")
    show("medium to fine", last)
    show("coarse to fine", whole)
    usual = (abs(whole[0]) + abs(whole[1])) / 2
    if abs(whole[2]) - whole[3] > SHARE * usual:
        return "DOES NOT CANCEL"
    if abs(last[2]) > abs(first[2]) + first[3] + last[3]:
        say("the difference moves more on the finer step than on the coarser one")
        return "CANNOT TELL"
    return "CANCELS" if abs(whole[2]) + whole[3] <= SHARE * usual and whole[5][0] < BAR else "CANNOT TELL"


def add(wing, level, case):
    done = subprocess.run([sys.executable, str(HERE.parent / "fr084-angles" / "summary.py"), case], capture_output=True, text=True, encoding="utf-8", check=True)
    s = json.loads(done.stdout)
    fine = s["gatePassed"] and not s["ranToLimit"] and (s["label"] or "").startswith("Converged") and s["yPlusP95"] <= 1 and s["yPlusMax"] <= 2
    rows = read()
    rows.append({"wing": wing, "level": level, "run": s["runId"], "cells": s["cells"], "cl": s["cl"], "cd": s["cd"], "cl_creep": s["clDriftToCome"], "cd_creep": s["cdDriftToCome"], "state": "Converged" if fine else "not usable"})
    with open(TABLE, "w", newline="") as stream:
        out = DictWriter(stream, FIELDS, lineterminator="\n")
        out.writeheader()
        out.writerows(rows)
    print(done.stdout)


def selftest():
    one = levels(read(), "example")
    quiet = lambda text: None

    def second(offset, steps, creep=1.0):
        """A second wing whose drag is `offset` higher and whose steps are `steps` times those of the example."""
        top = one["fine"]["cd"]
        return {k: {**v, "cd": top + offset + steps[k == "coarse"] * (v["cd"] - top), "cd_creep": creep * v["cd_creep"]} for k, v in one.items()}

    cases = (("the same error on both wings", second(5e-4, (1, 1)), "CANCELS"), ("an error 10 % larger", second(5e-4, (1.1, 1.1)), "CANCELS"),
             ("no error at all on the second wing", second(5e-4, (0, 0)), "DOES NOT CANCEL"), ("twice the error", second(5e-4, (2.2, 2.2)), "DOES NOT CANCEL"),
             ("an error 60 % larger", second(5e-4, (1.6, 1.6)), "CANNOT TELL"), ("the same error, four times the creep", second(5e-4, (1, 1), 4), "CANNOT TELL"),
             ("the opposite error", second(5e-4, (-1, -1)), "DOES NOT CANCEL"))
    ok = True
    for name, two, wanted in cases:
        got = judge(one, two, quiet)
        ok &= got == wanted
        print(f"{'PASS' if got == wanted else 'FAIL'} planted: {name}: {got}")
    early = {k: v for k, v in second(5e-4, (0, 0)).items() if k != "fine"}
    got = judge(one, early, quiet)
    ok &= got == "DOES NOT CANCEL"
    print(f"{'PASS' if got == 'DOES NOT CANCEL' else 'FAIL'} planted: no error on the second wing, seen at the medium level already: {got}")
    try:
        levels([{**read()[0], "state": "not usable"}], "example")
        ok = False
        print("FAIL planted: a level that is not usable was taken")
    except AssertionError:
        print("PASS planted: a level that is not usable stops the study")
    return ok


if __name__ == "__main__":
    if sys.argv[1] == "selftest":
        sys.exit(0 if selftest() else 1)
    if sys.argv[1] == "add":
        add(*sys.argv[2:5])
    else:
        table = read()
        print("VERDICT:", judge(levels(table, "example"), levels(table, sys.argv[1])))
