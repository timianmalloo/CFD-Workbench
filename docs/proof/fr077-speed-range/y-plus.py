"""y+ of finished structured wing runs, by wall area and by region (FR-077). Usage: y-plus.py <run-dir> ...

Reads the run's last wingYPlus sample (one row a wall face: centre, y+, area vector). p95 is the smallest y+ that 95 % of the
wall's area does not exceed, as the gate defines it. The corner is the tip's leading-edge corner: within 1.5 mm of it.
"""
import glob
import math
import sys


def rows(run):
    files = glob.glob(run + "/runs/runs/*/postProcessing/wingYPlus/*/yPlus_wing.raw")
    last = max(files, key=lambda p: float(p.replace("\\", "/").split("/")[-2]))
    with open(last, encoding="ascii") as f:
        return last.replace("\\", "/").split("/")[-2], [[float(v) for v in x.split()] for x in f if x.strip() and not x.startswith("#")]


for run in sys.argv[1:]:
    time, faces = rows(run)
    by_value = sorted((r[3], math.hypot(*r[4:7])) for r in faces)
    total, covered, p95 = sum(a for _, a in by_value), 0.0, math.nan
    for value, area in by_value:
        covered += area
        if covered >= 0.95 * total:
            p95 = value
            break
    tip = max(r[1] for r in faces)
    le = min((r for r in faces if tip - r[1] < 1e-9), key=lambda r: r[0])
    corner = [r[3] for r in faces if math.dist(r[:3], le[:3]) < 1.5e-3]
    cap = [r[3] for r in faces if tip - r[1] < 1e-9 and math.dist(r[:3], le[:3]) >= 1.5e-3]
    wing = [r[3] for r in faces if tip - r[1] >= 1e-9 and math.dist(r[:3], le[:3]) >= 1.5e-3]
    print(f"{run}: iteration {time}, {len(faces)} faces, y+ p95 {p95:.3f}, max {max(r[3] for r in faces):.3f};"
          f" corner {max(corner):.3f}, rest of the cap {max(cap):.3f}, rest of the wing {max(wing):.3f}")
