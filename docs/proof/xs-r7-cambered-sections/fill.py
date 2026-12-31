"""Fill absent XFOIL points by the rule of absent-points.md. Inside WSL Ubuntu-24.04, from the repo root:

    python3 docs/proof/xs-r7-cambered-sections/fill.py <test|fill> <contour folder> <grid xfoil.tsv> <output .tsv> <xfoil binary> [strips.tsv wing-xfoil.tsv]

`fill` appends each point as it is done, stops after 150 seconds and goes on from there at the next call, so that it holds a slot for a short time only; exit 3 while points are left.
It never reads the estimate of the product. `test` treats 300 known points as absent; `fill` works on the absent ones.
"""

from concurrent.futures import ThreadPoolExecutor
from csv import DictReader
from collections import defaultdict
import hashlib
import math
from pathlib import Path
import random
import shutil
import sys
import tempfile
import time

import judge as j
import run_xfoil as x

STEPS = (0.05, 0.10, 0.15, 0.20, 0.25, 0.30)
SAME = (j.SAME_CL, j.SAME_LN_CD)
CONFIRM = (0.005, 0.01)
x.TIMEOUT = 30  # a process that has not ended by then counts as not converged


def apart(a, b, limits=SAME):
    return abs(a[0] - b[0]) > limits[0] or abs(math.log(a[1] / b[1])) > limits[1]


def at(job, alpha):
    rows = x.solve(job)
    near = [] if isinstance(rows, str) else [r for r in rows if abs(r[0] - alpha) < 0.0011]
    return (near[-1][1], near[-1][2]) if near else None


def starts(contour, re, n, a):
    """Try 1: (value or None, reason)."""
    found = [v for step in (0.1, 0.05) for begin in (a - 1, a + 1) if (v := at((contour, re, n, [f"ASEQ {begin:g} {a:g} {step}"], {}), a))]
    if not found:
        return None, "no walk converged"
    if any(apart(v, w) for v in found for w in found):
        return None, "walks disagree"
    return found[0], f"{len(found)} walks"


def fresh(contour, re, n, a, **options):
    return at((contour, re, n, [f"ALFA {a:.3f}"], options), a)


def neighbours(contour, re, n, a):
    """The two nearest that converge on each side, or None."""
    out = []
    for side in (-1, 1):
        mine = []
        for step in STEPS:
            v = fresh(contour, re, n, a + side * step)
            if v:
                mine.append((side * step, v))
            if len(mine) == 2:
                break
        if len(mine) < 2:
            return None
        out.append(mine)
    return out


def between(sides):
    """Try 3 on two left and two right neighbours: (value or None, reason)."""
    (l1, l2), (r1, r2) = sides
    logs = [(d, v[0], math.log(v[1])) for d, v in (l2, l1, r1, r2)]

    def straight(p, q, k):
        return p[k] + (q[k] - p[k]) * (0 - p[0]) / (q[0] - p[0])

    def cubic(k):
        return sum(p[k] * math.prod((0 - q[0]) / (p[0] - q[0]) for q in logs if q is not p) for p in logs)

    value = [cubic(1), cubic(2)]
    inner = [straight(logs[1], logs[2], k) for k in (1, 2)]
    left, right = [straight(logs[0], logs[1], k) for k in (1, 2)], [straight(logs[2], logs[3], k) for k in (1, 2)]
    if any(abs(value[i] - inner[i]) > SAME[i] for i in (0, 1)):
        return None, "straight and cubic disagree"
    if any(abs(left[i] - right[i]) > SAME[i] for i in (0, 1)):
        return None, "the two sides do not meet"
    return (value[0], math.exp(value[1])), "neighbours " + " ".join(f"{d:+.2f}" for d, _, _ in logs)


def off(sides, which):
    """A copy with the drag of the chosen neighbours (side, place) 2 % up."""
    return [[(d, (v[0], v[1] * (1.02 if (s, p) in which else 1))) for p, (d, v) in enumerate(side)] for s, side in enumerate(sides)]


def fill(point):
    name, contour, re, n, a, _ = point
    value, why = starts(contour, re, n, a)
    if value:
        return point, "start", value, why, ""
    if why == "walks disagree":
        return point, "absent", None, why, ""
    value = fresh(contour, re, n, a, iterations=1000)
    if value:
        return point, "start", value, "ITER 1000", ""
    sides = neighbours(contour, re, n, a)
    if not sides:
        return point, "absent", None, "fewer than two neighbours on a side", ""
    value, why = between(sides)
    if not value:
        return point, "absent", None, why, ""
    fine = fresh(contour, re, n, a, panels=240)
    if fine and apart(value, fine, CONFIRM):
        return point, "absent", None, "240 panels refuse: " + why, f"{fine[0]:.4f} {fine[1]:.5f}"
    return point, "between", value, why, "confirmed" if fine else "not confirmed"


def test(point):
    _, contour, re, n, a, known = point
    first, _ = starts(contour, re, n, a)
    sides = neighbours(contour, re, n, a)
    third = between(sides)[0] if sides else None
    one = [between(off(sides, {(s, p)}))[0] is None for s in (0, 1) for p in (0, 1)] if sides else []
    jump = [between(off(sides, {(s, 0), (s, 1)}))[0] is None for s in (0, 1)] if sides else []
    return point, first, first and not apart(first, known), third, third and not apart(third, known), one, jump


def main():
    mode, folder, grid, out, binary = sys.argv[1], Path(sys.argv[2]).resolve(), sys.argv[3], Path(sys.argv[4]), Path(sys.argv[5])
    assert hashlib.sha256(binary.read_bytes()).hexdigest() == x.BINARY_SHA256
    stored = j.read_xfoil(j.table(grid), "grid")
    sections = [line.split("\t")[0] for line in (folder / "shapes.tsv").read_text().splitlines()[1:]]
    absent, known = [], []
    for s in sections:
        for re in (j.BELOW, *j.JUDGED, j.ABOVE):
            for n in j.NCRITS:
                for a in j.ALPHAS:
                    for shape in "DF":
                        by = stored[s, re, n, a].get(shape, {})
                        value, why = j.reference(by)
                        point = (f"{s}\t{shape}\t{re}\t{n}\t{a}", folder / f"{s}-{shape}.dat", re, n, a, value)
                        if value is None and why == "absent":
                            absent.append(point)
                        elif len(by) == 2 and value:
                            known.append(point)
    if len(sys.argv) > 6:
        wing = defaultdict(dict)
        for r in j.table(sys.argv[7]):
            wing[r["set"][5:], r["section"], r["shape"], int(r["ncrit"])][r["start"]] = (float(r["cl"]), float(r["cd"]))
        for r in j.table(sys.argv[6]):
            for shape in "DF":
                for n in (2, 4):
                    if j.reference(wing[r["knots"], r["strip"], shape, n]) == (None, "absent"):
                        absent.append((f"wing-{r['knots']}:{r['strip']}\t{shape}\t{r['re']}\t{n}\t{r['alpha']}", Path(sys.argv[6]).resolve().parent / f"strip-{r['strip']}-{shape}.dat", int(r["re"]), n, round(float(r["alpha"]), 3), None))
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(6) as pool:
        x.BINARY = str(shutil.copy(binary, home))
        if mode == "test":
            results = list(pool.map(test, random.Random(7).sample(known, 300)))
            tried = {"try 1": [r[2] for r in results if r[1]], "try 3": [r[4] for r in results if r[3]]}
            for name, right in tried.items():
                need = 1.0 if name == "try 1" else 0.99
                print(f"{'PASS' if right and sum(right) >= need * len(right) else 'FAIL'} {name}: fills {len(right)} of 300 known points, {sum(right)} give the stored value")
            for name, k in (("one neighbour 2 % off", 5), ("both neighbours of one side 2 % off", 6)):
                refused = [v for r in results if r[3] for v in r[k]]
                print(f"{'PASS' if refused and sum(refused) >= 0.95 * len(refused) else 'FAIL'} planted: {name}: {sum(refused)} of {len(refused)} refused")
            for r in results:
                for name, v, ok in (("try 1", r[1], r[2]), ("try 3", r[3], r[4])):
                    if v and not ok:
                        print("   wrong:", name, r[0][0].replace("\t", " "), f"stored {r[0][5]}, filled ({v[0]:.4f}, {v[1]:.5f})")
            return
        if not out.exists():
            out.write_text("section\tshape\tre\tncrit\talpha\tkind\tcl\tcd\thow\tpanels240\n")
        done = {"\t".join(line.split("\t")[:5]) for line in out.read_text().splitlines()[1:]}
        left, end = [point for point in absent if point[0] not in done], time.monotonic() + 150
        for point, kind, value, how, fine in pool.map(lambda point: fill(point) if time.monotonic() < end else (point, None, None, "", ""), left):
            if kind:
                with out.open("a") as stream:
                    stream.write("\t".join([point[0], kind, *(("", "") if value is None else (f"{value[0]:.5f}", f"{value[1]:.6f}")), how, fine]) + "\n")
        rows = [line.split("\t") for line in out.read_text().splitlines()[1:]]
        print(f"{len(rows)} of {len(absent)} absent points tried")
        if len(rows) < len(absent):
            sys.exit(3)
        count = defaultdict(int)
        for r in rows:
            count["wing" if r[0].startswith("wing") else "grid", r[5], r[8].split(":")[0] if r[5] == "absent" else ""] += 1
        for key, number in sorted(count.items()):
            print(number, *key)


if __name__ == "__main__":
    main()
