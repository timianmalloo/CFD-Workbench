"""FS r2: a shape is two degree-five curves with 11 control points a side (the form of FoilDSL). Standard library only.

    py -3.15 docs/proof/section-family-r2/shapes.py      # checks the curves against today's contours and round one
"""
from itertools import combinations
import json
import math
from pathlib import Path
import shutil
import subprocess
import sys

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
OUT = ROOT / ".tmp-cfd" / "fs-r2"
sys.path.insert(0, str(HERE.parent / "section-family-r1"))
import study  # noqa: E402  (round one: catalog reading, trial shapes and the edge)

EDGE = .40
CHORD = (115., 92.26272294948791, 20.)
NU = 1.0027e-6
TC = (.118, .102, .084)
CL = ({10: .9242283136880037, 15: .42638834721083296, 20: .25358851297775573},
      {10: .913, 15: .40253739845624725, 20: .226}, {10: .847, 15: .325, 20: .144})
BANK20 = (.28791810826672815, .2606872612513281, None)
KNOTS = [0.] * 6 + [k / 6 for k in range(1, 6)] + [1.] * 6
# The stored chord positions make x = u squared (the blossom of u squared), as every catalog section has them.
CVX = [sum(a * b for a, b in combinations(KNOTS[i + 1:i + 6], 2)) / 10 for i in range(11)]
FREE = range(1, 10)
SAMPLES = 101


def loads():
    """Exact loads and chords from round one, run C, when they are here; else the rounded ones of the design."""
    path = OUT / "wing.json"
    if not path.exists():
        return
    plan, *cases = json.loads(path.read_text())
    for c in cases:
        for z, (left, right) in enumerate(((0, .275), (.275, .775), (.775, 1))):
            rows = [s for s in c["strips"] if left < s["eta"] <= right]
            cl = sum(s["clLocal"] * s["area"] for s in rows) / sum(s["area"] for s in rows)
            if c["bank"] == 0:
                CL[z][c["kn"]] = cl
            elif c["kn"] == 20:
                BANKS[z] = cl


BANKS = list(BANK20)


def basis(u, degree=5):
    if u >= 1:
        return [0.] * 10 + [1.]
    n = [1. if KNOTS[i] <= u < KNOTS[i + 1] else 0. for i in range(len(KNOTS) - 1)]
    for d in range(1, degree + 1):
        n = [(0 if KNOTS[i + d] == KNOTS[i] else (u - KNOTS[i]) / (KNOTS[i + d] - KNOTS[i]) * n[i]) +
             (0 if KNOTS[i + d + 1] == KNOTS[i + 1] else (KNOTS[i + d + 1] - u) / (KNOTS[i + d + 1] - KNOTS[i + 1]) * n[i + 1])
             for i in range(len(n) - 1)]
    return n


def rows_at(xs):
    """The basis at given chord positions. The x of the curve is the same for every shape, so heights are linear."""
    return [basis(math.sqrt(x)) for x in xs]


X = [(1 - math.cos(math.pi * i / (SAMPLES - 1))) / 2 for i in range(SAMPLES)]
X[0], X[-1] = 0., 1.
B = rows_at(X)
B90 = rows_at([.90])[0]


def line(cv, rows=B):
    return [sum(b * c for b, c in zip(r, cv)) for r in rows]


def place(upper, lower, tc, chord):
    """Close, scale to the thickness, open the edge as round one does. Returns contour and stored control points."""
    u, l = line([0., *upper, 0.]), line([0., *lower, 0.])
    t = [a - b for a, b in zip(u, l)]
    if min(t[1:-1]) <= 0:
        return None
    gap = EDGE / chord
    scale = min((tc - gap * x) / v for x, v in zip(X, t) if v > 0)
    mean = [(a + b) / 2 for a, b in zip(u, l)]
    up = [m + scale * v / 2 + x * gap / 2 for m, v, x in zip(mean, t, X)]
    lo = [m - scale * v / 2 - x * gap / 2 for m, v, x in zip(mean, t, X)]
    c = [(a + b) / 2 for a, b in zip(upper, lower)]
    h = [scale * (a - b) / 2 for a, b in zip(upper, lower)]
    t90 = sum(b * v for b, v in zip(B90, [0., *(2 * q for q in h), 0.])) + .9 * gap
    return dict(u=up, l=lo, tc=max(a - b for a, b in zip(up, lo)), t90mm=t90 * chord, gap_mm=(up[-1] - lo[-1]) * chord,
                cvUpper=[0., *(a + b for a, b in zip(c, h)), 0.], cvLower=[0., *(a - b for a, b in zip(c, h)), 0.])


def solve(a, b):
    n = len(b)
    m = [[*row, v] for row, v in zip(a, b)]
    for c in range(n):
        p = max(range(c, n), key=lambda i: abs(m[i][c]))
        m[c], m[p] = m[p], m[c]
        for i in range(c + 1, n):
            f = m[i][c] / m[c][c]
            for k in range(c, n + 1):
                m[i][k] -= f * m[c][k]
    x = [0.] * n
    for i in reversed(range(n)):
        x[i] = (m[i][n] - sum(m[i][k] * x[k] for k in range(i + 1, n))) / m[i][i]
    return x


def fit(xs, ys):
    """Least squares of a closed face on the degree-five basis. Returns the nine free heights and the largest error."""
    rows = [r[1:10] for r in rows_at(xs)]
    a = [[sum(r[i] * r[k] for r in rows) for k in range(9)] for i in range(9)]
    cv = solve(a, [sum(r[i] * y for r, y in zip(rows, ys)) for i in range(9)])
    return cv, max(abs(sum(b * c for b, c in zip(r, cv)) - y) for r, y in zip(rows, ys))


def known(zone, fraction):
    """Today's section (0), half-way (.5) or the trial of round one (1), closed, on the curves of this study."""
    tc, grid = study.seed(zone, fraction)
    xs = [g[0] for g in grid]
    up, e1 = fit(xs, [m + tc * t / 2 for _, m, t in grid])
    lo, e2 = fit(xs, [m - tc * t / 2 for _, m, t in grid])
    return up, lo, tc, max(e1, e2)


def reynolds(zone, kn, factor=1.):
    return kn * 1852 / 3600 * CHORD[zone] / 1000 / NU * factor


def probe(mode, jobs):
    exe = shutil.which("dotnet")
    done = subprocess.run([exe, str(HERE / "probe/bin/Release/net10.0/probe.dll"), mode], cwd=ROOT, text=True, check=True,
                          stdout=subprocess.PIPE, input="".join(json.dumps(j) + "\n" for j in jobs))
    return [json.loads(s) for s in done.stdout.splitlines()]


def main():
    bad = 0
    for z in range(3):
        for fraction in (0, .5, 1):
            up, lo, tc, err = known(z, fraction)
            s = place(up, lo, tc, CHORD[z])
            tc0, grid = study.seed(z, fraction)
            ref = study.placed((tc0, grid), (tc0, grid), 0, CHORD[z])
            rows = rows_at([r[0] for r in ref])
            cu, cl = line(s["cvUpper"], rows), line(s["cvLower"], rows)
            gap = EDGE / CHORD[z]
            worst = max(abs((a - b) + x * gap - t) for a, b, (x, _, t) in zip(cu, cl, ref))
            ok = err < FIT_LIMIT and worst < 2 * FIT_LIMIT
            bad += not ok
            print("PASS" if ok else "FAIL", f"zone {z} at {fraction}: curve error {err:.2e} chord, thickness against round one {worst:.2e},"
                  f" t/c {s['tc']:.4f}, at 90 % {s['t90mm']:.2f} mm, edge {s['gap_mm']:.3f} mm")
    raise SystemExit(bool(bad))


FIT_LIMIT = 1e-4
loads()
if __name__ == "__main__":
    main()
