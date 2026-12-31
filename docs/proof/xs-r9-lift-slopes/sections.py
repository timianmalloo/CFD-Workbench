"""XS r9, section 3: is the catalog section the one of the tunnel? Ten stations a side of NACA TN 1945, tables II and XII to XV, percent of chord.

    py -3.15 docs/proof/xs-r9-lift-slopes/sections.py        (from the repo root)
"""

import math
from pathlib import Path

STATIONS = (1.25, 5, 10, 20, 30, 40, 50, 60, 80, 90)
UPPER = {"naca-4412": (2.44, 4.73, 6.59, 8.80, 9.76, 9.80, 9.19, 8.14, 4.89, 2.71), "naca-4415": (3.07, 5.74, 7.84, 10.25, 11.25, 11.25, 10.53, 9.30, 5.55, 3.08),
         "naca-23012": (2.67, 4.91, 6.43, 7.50, 7.55, 7.14, 6.41, 5.47, 3.08, 1.68), "naca-23015": (3.34, 5.89, 7.64, 8.92, 9.05, 8.59, 7.74, 6.61, 3.73, 2.04)}
LOWER = {"naca-4412": (-1.43, -2.49, -2.86, -2.74, -2.26, -1.80, -1.40, -1.00, -.39, -.22), "naca-4415": (-1.79, -3.27, -3.98, -4.15, -3.75, -3.25, -2.72, -2.14, -1.03, -.57),
         "naca-23012": (-1.23, -2.26, -2.92, -3.97, -4.46, -4.48, -4.17, -3.67, -2.16, -1.23), "naca-23015": (-1.54, -3.04, -4.09, -5.41, -5.96, -5.92, -5.50, -4.81, -2.83, -1.59)}
TABLES = {name: (tuple(zip(STATIONS, UPPER[name])), tuple(zip(STATIONS, LOWER[name]))) for name in UPPER}
TABLES["naca-64-412"] = (((1.045, 1.690), (4.738, 3.430), (9.730, 4.896), (19.772, 6.760), (29.842, 7.786), (39.923, 8.123), (50.0, 7.686), (60.059, 6.690), (80.089, 3.619), (90.055, 1.818)),
                         ((1.455, -1.262), (5.262, -2.166), (10.270, -2.828), (20.228, -3.576), (30.158, -3.898), (40.077, -3.839), (50.0, -3.274), (59.941, -2.406), (79.911, -.435), (89.945, .250)))

# The catalog keeps every section in the frame of its own chord, from the point farthest from the trailing edge. `catalog.tsv` records the turn and the scale
# against the NACA axis; they are undone here about the trailing edge, so that both stand on the NACA axis.
FRAME = {row[0]: (float(row[8]), float(row[9])) for row in (line.split("\t") for line in Path("src/CfdWorkbench.Core/CatalogData/catalog.tsv").read_text().splitlines()) if row[0] in TABLES}


def back(point, turn, scale):
    x, y, a = (point[0] - 1) / scale, point[1] / scale, math.radians(turn)
    return 1 + x * math.cos(a) - y * math.sin(a), x * math.sin(a) + y * math.cos(a)


for name, sides in TABLES.items():
    turn, scale = FRAME[name]
    points = [back(tuple(map(float, line.split())), turn, scale) for line in Path(f"src/CfdWorkbench.Core/CatalogData/{name}.dat").read_text().splitlines()[1:] if len(line.split()) == 2]
    nose = points.index(min(points))
    worst = (0.0, "")
    for label, table, side in (("upper", sides[0], points[:nose + 1][::-1]), ("lower", sides[1], points[nose:])):
        for x, y in table:
            (x1, y1), (x2, y2) = next((a, b) for a, b in zip(side, side[1:]) if a[0] <= x / 100 <= b[0])
            worst = max(worst, (abs(y1 + (y2 - y1) * (x / 100 - x1) / (x2 - x1) - y / 100), f"{label}, {x} %"))
    print(f"{name}: turned by {-turn:.3f} degrees; then {worst[0]:.1e} chords at {worst[1]}: {'the same section' if worst[0] <= 1e-3 else 'ENDS'}")
