"""Compare measured.csv with the second, independent typing (stdlib only): py -3.15 <this file> <second.csv>

A row is one (angle, lift, drag). Exit 0 when each table that both sessions typed holds the same rows."""

from collections import Counter, defaultdict
from csv import DictReader
from pathlib import Path
import sys

NAMES = {"Illinois": "A1", "Langley": "A2", "Kermeen": "B"}


def key(row):
    return tuple("" if v in ("", "****") else f"{float(v):.4f}" for v in (row["alpha"], row["cl"], row["cd"]))


mine, theirs, tags = defaultdict(Counter), defaultdict(Counter), defaultdict(Counter)
with open(Path(__file__).with_name("measured.csv"), newline="") as stream:
    for r in DictReader(stream):
        if r["set"] == "A1-lift":
            continue  # taken from the second typing
        mine[r["set"], int(r["re"])][key(r)] += 1
with open(sys.argv[1], newline="", encoding="utf-8-sig") as stream:
    for r in DictReader(stream):
        table = NAMES[r["source"]], int(float(r["re_nominal"]))
        theirs[table][key(r)] += 1
        tags[table][r["run"], r["remark"]] += 1
different = 0
for table in sorted(set(mine) | set(theirs)):
    a, b = mine[table], theirs[table]
    if not a or not b:
        print(table, "typed by one session alone:", "first" if a else "second")
        continue
    lost, extra = a - b, b - a
    different += sum(lost.values())
    print(table, f"{sum((a & b).values())} rows equal; in the first typing alone: {sorted(lost.elements())}; in the second alone: {sorted(extra.elements())}")
    print("   runs of the second typing:", dict(tags[table]))
sys.exit(1 if different else 0)
