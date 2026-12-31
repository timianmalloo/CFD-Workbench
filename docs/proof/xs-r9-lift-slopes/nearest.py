"""Which measured sections are nearest to the product's own (README, section 9). Geometry from the catalog files and the typed ordinates; nothing is run.

    py -3.15 docs/proof/xs-r9-lift-slopes/nearest.py        (from the repo root)
"""

from collections import defaultdict
import contextlib
from csv import DictReader
import io
import math
from pathlib import Path

import slopes

HERE = Path(__file__).resolve().parent
LATTICE = 0.1093
# Each cfdw section at the thickness that the recipes give it (XS r7, section 3). The first three make the owner's wing.
OWN = {"cfdw-surf-118": .118, "cfdw-surf-105": .102, "cfdw-tip-ramp-084": .084, "cfdw-glide-root-115": .115, "cfdw-dw-105": .110, "cfdw-dw-092": .092, "cfdw-race-085": .085, "cfdw-race-075": .075, "cfdw-speed-082": .082}
# One unit of distance: about the spread of the twelve measured sections in each measure.
UNIT = {"t": .02, "xt": .06, "f": .01, "xf": .15, "r": .005, "te": 4.0}


def cubic(points):
    """A natural cubic in the root of x, as in the probe."""
    s, y = [math.sqrt(max(p[0], 0)) for p in points], [p[1] for p in points]
    n, m, w = len(s), [0.0] * len(s), [0.0] * len(s)
    for i in range(1, n - 1):
        a = (s[i] - s[i - 1]) / (s[i + 1] - s[i - 1])
        p = a * m[i - 1] + 2
        m[i] = (a - 1) / p
        w[i] = (6 * ((y[i + 1] - y[i]) / (s[i + 1] - s[i]) - (y[i] - y[i - 1]) / (s[i] - s[i - 1])) / (s[i + 1] - s[i - 1]) - a * w[i - 1]) / p
    for i in range(n - 2, -1, -1):
        m[i] = m[i] * m[i + 1] + w[i]

    def at(x):
        q = min(max(math.sqrt(x), s[0]), s[-1])
        i = next(i for i in range(1, n) if s[i] >= q)
        h = s[i] - s[i - 1]
        a, b = (s[i] - q) / h, (q - s[i - 1]) / h
        return a * y[i - 1] + b * y[i] + ((a ** 3 - a) * m[i - 1] + (b ** 3 - b) * m[i]) * h * h / 6
    return at


def measures(upper, lower, thickness=None, radius=None):
    u, l, xs = cubic(upper), cubic(lower), [i / 1000 for i in range(5, 1000)]
    t = max((u(x) - l(x), x) for x in xs)
    f = max((abs(u(x) + l(x)) / 2, x) for x in xs)
    scale = thickness / t[0] if thickness else 1
    gap = u(1) - l(1)
    # Near the nose the half thickness is the root of 2 r x; the straight line through two stations gives r at x = 0.
    near = [((u(x) - l(x)) / 2 * scale) ** 2 / (2 * x) for x in (.005, .010)]
    return {"t": t[0] * scale, "xt": t[1], "f": f[0], "xf": f[1], "r": radius or 2 * near[0] - near[1], "r_by_shape": 2 * near[0] - near[1],
            "te": math.degrees(2 * math.atan((u(.95) - l(.95) - gap) * scale / .1))}


def measured_sections():
    sides, radius = defaultdict(lambda: defaultdict(list)), {}
    with open(HERE / "ordinates-first.csv", newline="") as stream:
        for r in DictReader(stream):
            if r["side"] == "le_radius":
                radius[r["section"]] = float(r["ordinate"]) / 100
            elif r["side"] in ("upper", "lower") and r["ordinate"] and not r["remark"].startswith("second"):
                sides[r["section"]][r["side"]].append((float(r["station"]) / 100, float(r["ordinate"]) / 100))
    out = {}
    for s in slopes.DESIGN:
        upper = sides[s]["upper"]
        out[s] = measures(upper if upper[0][0] == 0 else [(0.0, 0.0), *upper], sides[s]["lower"], radius=radius[s])
    return out


def own_sections():
    out = {}
    for s, thickness in OWN.items():
        points = [tuple(map(float, line.split())) for line in Path(f"src/CfdWorkbench.Core/CatalogData/{s}.dat").read_text().splitlines()[1:] if len(line.split()) == 2]
        nose = points.index(min(points))
        out[s] = measures(points[:nose + 1][::-1], points[nose:], thickness)
    return out


def show(name, m, rest=""):
    print(f"{name} | {m['t']:.1%} | {m['xt']:.0%} | {m['f']:.1%} | {m['xf']:.0%} | {m['r']:.2%} | {m['te']:.1f} | {rest}")


with contextlib.redirect_stdout(io.StringIO()):
    slope, _, _ = slopes.measured(HERE / "figure-second.csv")
tunnel, own = measured_sections(), own_sections()
excess = {re: {s: LATTICE / slope[s, re] - 1 for s in tunnel if (s, re) in slope} for re in (0.7, 1.0, 1.5)}
print("section | thickness | its place | camber | its place | nose radius | trailing edge angle, degrees | lattice above the measured slope at Re 0.7, 1.0, 1.5e6")
for s, m in tunnel.items():
    show(s, m, ", ".join(f"{excess[re][s]:+.0%}" for re in excess))
print("\nsection | ... | the nearest measured sections (distance)")
for s, m in own.items():
    near = sorted((math.sqrt(sum(((m[k] - q[k]) / UNIT[k]) ** 2 for k in UNIT)), name) for name, q in tunnel.items())[:4]
    show(s, m, ", ".join(f"{name} ({d:.1f})" for d, name in near))
print("\ncorrelation of the excess with each measure over the twelve sections (looked at after the result):")
for re in excess:
    cells = []
    for k in UNIT:
        pairs = [(tunnel[s][k], q) for s, q in excess[re].items()]
        mx, my = (sum(p[i] for p in pairs) / len(pairs) for i in (0, 1))
        cells.append(f"{k} {sum((a - mx) * (b - my) for a, b in pairs) / math.sqrt(sum((a - mx) ** 2 for a, _ in pairs) * sum((b - my) ** 2 for _, b in pairs)):+.2f}")
    print(f"  Re {re}e6: " + ", ".join(cells))
worst = max((abs(m["r_by_shape"] / m["r"] - 1), s) for s, m in tunnel.items())
print(f"\nthe nose radius by shape against the printed one, largest error on the twelve: {worst[0]:.0%} ({worst[1]})")
