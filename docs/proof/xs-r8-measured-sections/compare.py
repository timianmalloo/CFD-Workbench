"""Compare measured.csv with measured-second.csv, the second, independent typing (stdlib only), from anywhere:

    py -3.15 compare.py             the two files; exit 0 only when every counted table stands in both and holds the same rows
    py -3.15 compare.py selftest    the planted faults: each must be refused

A row is one (angle, lift, drag). The second typing is wider than the first. What it holds more is named here, in left_out and ALONE,
and nothing else is let pass: a missing table, a missing row, a further row and an unknown table are each a difference.
"""

from collections import Counter, defaultdict
from csv import DictReader
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
NAMES = {"Illinois": "A1", "Langley": "A2", "Kermeen": "B"}
# Rows of each counted table (README, section 5.1): 154 in all.
COUNTED = {("A1", 200000): 19, ("A1", 300000): 19, ("A2", 200000): 27, ("A2", 300000): 24, ("B", 800000): 25, ("B", 1090000): 24, ("B", 1310000): 16}
# Typed by one session alone, and never counted.
ALONE = {"first": {("A1", 100000), ("A1", 350000), ("A1", 460000), ("A1", 500000), ("A2", 100000)}, "second": {("B", 550000), ("B", 555000), ("B", 1494000)}}


def left_out(table, row):
    """Why a row of the second typing has no partner in the first, or None. By what the row is, never by its lift or drag."""
    if table[0] == "A1" and "lift table, no cd" in row["remark"]:
        return "of the lift run"
    if table[0] == "A2" and "decreasing angle" in row["remark"]:
        return "with falling angle"
    if table[0] == "A2" and "cd printed ****" in row["remark"]:
        return "without a printed drag"
    if table == ("B", 800000) and float(row["alpha"]) > 10:
        return "above 10 degrees"
    return None


def key(row):
    return tuple("" if v in ("", "****") else f"{float(v):.4f}" for v in (row["alpha"], row["cl"], row["cd"]))


def read():
    with open(HERE / "measured.csv", newline="") as stream:
        first = [r for r in DictReader(stream) if r["set"] != "A1-lift"]  # taken from the second typing, so no comparison
    with open(HERE / "measured-second.csv", newline="", encoding="utf-8-sig") as stream:
        return first, list(DictReader(stream))


def compare(first, second, show=lambda text: None):
    """The list of differences; empty when the typings agree."""
    mine, theirs, aside, faults = defaultdict(Counter), defaultdict(Counter), Counter(), []
    for r in first:
        mine[r["set"], int(r["re"])][key(r)] += 1
    for r in second:
        table = NAMES.get(r["source"], r["source"]), int(float(r["re_nominal"]))
        why = left_out(table, r) if table in COUNTED else None
        if why:
            aside[table, why] += 1
        else:
            theirs[table][key(r)] += 1
    for table, rows in COUNTED.items():
        a, b = mine.pop(table, Counter()), theirs.pop(table, Counter())
        lost, extra = sorted((a - b).elements()), sorted((b - a).elements())
        faults += [f"{table}: only in the first typing: {r}" for r in lost] + [f"{table}: only in the second typing: {r}" for r in extra]
        faults += [f"{table}: {sum(n.values())} rows in the {who} typing, {rows} expected" for who, n in (("first", a), ("second", b)) if sum(n.values()) != rows]
        show(f"{table[0]} at Re {table[1]}: {sum((a & b).values())} of {rows} rows equal; rows of the second typing left out: "
             + (", ".join(f"{n} {why}" for (t, why), n in sorted(aside.items()) if t == table) or "none"))
    for who, rest in (("first", mine), ("second", theirs)):
        faults += [f"{table}: an unknown table in the {who} typing" for table in rest if table not in ALONE[who]]
        faults += [f"{table}: named as typed by the {who} session alone, but it is missing" for table in ALONE[who] if table not in rest]
        show(f"typed by the {who} session alone, not counted: " + ", ".join(f"{t[0]} at Re {t[1]} ({sum(n.values())} rows)" for t, n in sorted(rest.items())))
    return faults


def selftest():
    first, second = read()
    water = {i for i, r in enumerate(second) if r["source"] == "Kermeen" and float(r["re_nominal"]) == 1.09e6}
    mine = {i for i, r in enumerate(first) if (r["set"], r["re"]) == ("B", "1090000")}
    i = sorted(water)[5]
    partner = next(k for k in mine if key(first[k]) == key(second[i]))

    def without(rows, drop):
        return [r for k, r in enumerate(rows) if k not in drop]

    cases = {
        "a counted table missing in the second typing": (first, without(second, water)),
        "a counted table missing in the first typing": (without(first, mine), second),
        "a counted table missing in both": (without(first, mine), without(second, water)),
        "one further row in the second typing": (first, [*second, {**second[i], "alpha": "4.5"}]),
        "one row typed twice": (first, [*second, second[i]]),
        "one row missing in the second typing": (first, without(second, {i})),
        "one row missing in both": (without(first, {partner}), without(second, {i})),
        "0.001 of lift changed in one row": (first, [*without(second, {i}), {**second[i], "cl": f"{float(second[i]['cl']) + 0.001:.3f}"}]),
        "an unknown table": (first, [*second, {**second[i], "re_nominal": "1200000"}]),
    }
    ok = not compare(first, second)
    print(("PASS " if ok else "FAIL ") + "the two typings as they are: no difference")
    for name, rows in cases.items():
        refused = bool(compare(*rows))
        ok &= refused
        print(("PASS " if refused else "FAIL ") + "planted, refused: " + name)
    return ok


if __name__ == "__main__":
    if sys.argv[1:] == ["selftest"]:
        sys.exit(0 if selftest() else 1)
    differences = compare(*read(), print)
    print("\n".join(differences) or f"all {sum(COUNTED.values())} rows equal")
    sys.exit(1 if differences else 0)
