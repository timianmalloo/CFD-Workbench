"""The list of the filled points (absent-points.md, section 6), and its audit.

    py -3.15 docs/proof/xs-r7-cambered-sections/points.py audit
        needs filled-points.csv alone. From the values of the walks and of the neighbours it makes each filled value again by the
        rule, and from the estimate of the product the state of each point. Exit 0 when all hold and the planted faults are refused.
    python3 docs/proof/xs-r7-cambered-sections/points.py list <folder of shapes> <filled.tsv> <product.tsv> <strips.tsv> <xfoil binary>
        inside WSL Ubuntu-24.04, from the repo root: writes filled-points.csv. It runs the tries of the filled points again and notes
        what fill.py did not keep: which walk gave which value, and the value at each neighbour.

A walk is named by its start and step: "below 0.1" starts one degree below and goes up in steps of 0.1. A value is "Cl Cd".
"""

from concurrent.futures import ThreadPoolExecutor
from csv import DictReader, DictWriter
from collections import Counter
import hashlib
import math
from pathlib import Path
import shutil
import sys
import tempfile

import fill as f
import judge as j
import run_xfoil as x

LIST = Path(__file__).with_name("filled-points.csv")
WALKS = {"below 0.1": (-1, 0.1), "above 0.1": (1, 0.1), "below 0.05": (-1, 0.05), "above 0.05": (1, 0.05)}
FIELDS = ("section", "shape", "re", "ncrit", "alpha", "before", "after", "cl", "cd", "found_by", "panels240", "product_cl", "product_cd", "state_after")
ROUNDING = (1.01e-5, 1.01e-6)  # half a digit of the filled value and half a digit of its XFOIL print


def text(value):
    return f"{value[0]:.4f} {value[1]:.5f}" if value else "not converged"


def tries(row, folder, wing):
    """What the try that filled this point gave, piece by piece."""
    contour = wing / f"strip-{row['section'].split(':')[1]}-{row['shape']}.dat" if row["section"].startswith("wing") else folder / f"{row['section']}-{row['shape']}.dat"
    re, n, a = int(row["re"]), int(row["ncrit"]), round(float(row["alpha"]), 3)
    if row["kind"] == "absent":
        return row["how"], ""
    if row["kind"] == "start":
        found = {name: f.at((contour, re, n, [f"ASEQ {a + side:g} {a:g} {step}"], {}), a) for name, (side, step) in WALKS.items()}
        if not any(found.values()):  # try 2 of the rule
            found = {"fresh, ITER 1000": f.fresh(contour, re, n, a, iterations=1000)}
        return "; ".join(f"{name}: {text(v)}" for name, v in found.items()), ""
    sides = f.neighbours(contour, re, n, a)
    return "; ".join(f"{d:+.2f}: {text(v)}" for side in sides for d, v in side), text(f.fresh(contour, re, n, a, panels=240))


def state(product, value, kind):
    return j.state(product, {"D": {j.BETWEEN if kind == "between" else "fresh": value}}, "D") if value else "absent"


def make(folder, filled, product, strips, binary):
    assert hashlib.sha256(Path(binary).read_bytes()).hexdigest() == x.BINARY_SHA256
    rows, estimate = j.table(filled), j.read_product(j.table(product))
    wing = {(r["knots"], r["strip"]): r for r in j.table(strips)}
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(6) as pool:
        x.BINARY = str(shutil.copy(binary, home))
        found = list(pool.map(lambda r: tries(r, Path(folder).resolve(), Path(strips).resolve().parent), rows))
    with open(LIST, "w", newline="") as stream:
        out = DictWriter(stream, FIELDS, lineterminator="\n")
        out.writeheader()
        for r, (by, fine) in zip(rows, found):
            if r["section"].startswith("wing"):
                strip = wing[tuple(r["section"][5:].split(":"))]
                mine = float(strip[f"cl{r['ncrit']}"]), float(strip[f"cd{r['ncrit']}"])
            else:
                mine = estimate[r["section"], int(r["re"]), int(r["ncrit"]), int(r["alpha"])]
            value = (float(r["cl"]), float(r["cd"])) if r["cl"] else None
            out.writerow({**{k: r[k] for k in ("section", "shape", "re", "ncrit", "alpha", "cl", "cd")}, "before": "absent", "after": r["kind"], "found_by": by, "panels240": fine,
                          "product_cl": f"{mine[0]:.5f}", "product_cd": f"{mine[1]:.6f}", "state_after": state(mine, value, r["kind"])})


def pieces(row):
    """[(name, value)] of the walks or neighbours that converged."""
    out = []
    for part in row["found_by"].split("; "):
        name, _, value = part.partition(": ")
        if value != "not converged":
            out.append((name, tuple(map(float, value.split()))))
    return out


def fault(row):
    """Why the filled value of this row does not follow from its pieces by the rule, or None."""
    if row["after"] == "absent":
        return "a value in an absent row" if row["cl"] or row["cd"] or row["state_after"] != "absent" else None
    got, value = pieces(row), (float(row["cl"]), float(row["cd"]))
    if row["after"] == "start":
        if not got or any(f.apart(v, w) for _, v in got for _, w in got):
            return "no walk, or walks that disagree"
        made = got[0][1]
    else:
        got = [(float(name), v) for name, v in got]
        places = [d for d, _ in got]
        if len(got) != 4 or not places[0] < 0 > places[1] or not places[2] > 0 < places[3]:
            return "not two neighbours on each side"
        made, why = f.between([got[:2], got[2:]])
        if made is None:
            return why
        if row["panels240"] != "not converged" and f.apart(value, tuple(map(float, row["panels240"].split())), f.CONFIRM):
            return "240 panels refuse it"
    if abs(made[0] - value[0]) > ROUNDING[0] or abs(made[1] - value[1]) > ROUNDING[1]:
        return f"the pieces give {made[0]:.5f} {made[1]:.6f}, not {value[0]:.5f} {value[1]:.6f}"
    return None if row["state_after"] == state((float(row["product_cl"]), float(row["product_cd"])), value, row["after"]) else "the state does not follow from the values"


def audit():
    with open(LIST, newline="") as stream:
        rows = list(DictReader(stream))
    grid = [r for r in rows if not r["section"].startswith("wing")]
    count = Counter(r["after"] for r in grid)
    ok = j.check(count == {"start": 93, "between": 15, "absent": 67}, f"the grid: {dict(count)}")
    ok &= j.check(len({(r["section"], r["shape"], r["re"], r["ncrit"], r["alpha"]) for r in rows}) == len(rows), f"no point stands twice in {len(rows)} rows")
    wrong = [(r["section"], r["shape"], r["re"], r["ncrit"], r["alpha"], why) for r in rows if (why := fault(r))]
    ok &= j.check(not wrong, f"each value and each state follows from its row: {len(rows) - len(wrong)} of {len(rows)}")
    for w in wrong:
        print("   ", *w)
    used = [r for r in rows if r["after"] != "absent"]
    apart = {"its drag 0.5 % off": lambda r: {**r, "cd": f"{float(r['cd']) * 1.005:.6f}"},
             "its lift 0.003 off": lambda r: {**r, "cl": f"{float(r['cl']) + 0.003:.5f}"},
             "its state turned": lambda r: {**r, "state_after": "outside" if r["state_after"] == "inside" else "inside"}}
    for name, change in apart.items():
        refused = sum(fault(change(r)) is not None for r in used)
        ok &= j.check(refused == len(used), f"planted: a filled point with {name}: {refused} of {len(used)} refused")
    fresh = [r for r in used if r["found_by"].startswith("fresh")]
    walks = Counter((len(pieces(r)), r["section"].startswith("wing")) for r in used if r["after"] == "start" and r not in fresh)
    print("points filled by walks, by the number of walks that converged: " + ", ".join(f"{n}: {walks[n, False]} of the grid and {walks[n, True]} of the wing" for n in (1, 2, 3, 4)))
    print(f"points filled by a fresh start with 1000 iterations, no walk: {len(fresh)}")
    print("states of the filled grid points, one shape at a time:", dict(Counter(r["state_after"] for r in grid if r["after"] != "absent")))
    return ok


if __name__ == "__main__":
    if sys.argv[1] == "list":
        make(*sys.argv[2:])
    else:
        sys.exit(0 if audit() else 1)
