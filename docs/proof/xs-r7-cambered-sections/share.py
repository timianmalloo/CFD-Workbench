"""How much of the profile drag of the wing lies on points that passed (README, section 6.7; Ruling 431, part D1). No run: it reads the tables of
the study. From the repo root:

    py -3.15 docs/proof/xs-r7-cambered-sections/share.py <product.tsv> <grid xfoil.tsv> <strips.tsv> <wing xfoil.tsv> [filled.tsv]
"""

from bisect import bisect_right
from collections import defaultdict
import math
import sys

import judge as j

# The judged shapes along the half span of the wing of section 4.
SHAPES = ((0.0, "cfdw-surf-118"), (0.25, "blend-25"), (0.5, "blend-50"), (0.55, "cfdw-surf-105"), (0.75, "blend-75"), (1.0, "cfdw-tip-ramp-084"))
REYNOLDS = (j.BELOW, *j.JUDGED, j.ABOVE)


def around(values, x):
    """The two neighbours of x, or None when x lies outside the values."""
    if not values[0] <= x <= values[-1]:
        return None
    i = min(max(bisect_right(values, x), 1), len(values) - 1)
    return values[i - 1], values[i]


def main(product_path, grid_path, strips_path, wing_path, filled_path=None):
    product, xfoil = j.read_product(j.table(product_path)), j.read_xfoil(j.table(grid_path), "grid")
    own = defaultdict(lambda: defaultdict(dict))
    for r in j.table(wing_path):
        own[r["set"][5:], r["section"], int(r["ncrit"])][r["shape"]][r["start"]] = (float(r["cl"]), float(r["cd"]))

    if filled_path:
        j.add_filled(xfoil, filled_path)
        for r in j.table(filled_path):
            if r["section"].startswith("wing") and r["kind"] != "absent":
                knots, strip = r["section"].removeprefix("wing-").split(":")
                own[knots, strip, int(r["ncrit"])][r["shape"]] = {j.BETWEEN if r["kind"] == j.BETWEEN else "fresh": (float(r["cl"]), float(r["cd"]))}

    def inside(section, re, n, a):
        return j.state(product[section, re, n, a], xfoil[section, re, n, a]) == "inside"

    def held(section, a, ncrits):
        return all(inside(section, re, n, a) for re in j.judged(section) for n in ncrits)

    strips = j.table(strips_path)
    print("knots | Ncrit of the drag | A own point | B angle held, Ncrit 2, 4, 9 | B, of the strips up to Re 1e6 | C angle held, Ncrit 2 and 4 | D grid points around the strip")
    for knots in ("10", "15", "20"):
        for n in (2, 4):
            total, below, share = 0.0, 0.0, defaultdict(float)
            for r in (r for r in strips if r["knots"] == knots):
                drag = float(r["newton_per_cd"]) * float(r[f"cd{n}"])
                eta, re, alpha = float(r["eta"]), float(r["re"]), float(r["alpha"])
                total += drag
                below += drag * (re <= j.JUDGED[-1])
                i = next(i for i in range(len(SHAPES) - 1) if eta <= SHAPES[i + 1][0])
                near = [SHAPES[i][1], SHAPES[i + 1][1]]
                angles = (math.floor(alpha), math.floor(alpha) + 1)
                span = around(REYNOLDS, re)
                share["A"] += drag * (j.state((float(r[f"cl{n}"]), float(r[f"cd{n}"])), own[knots, r["strip"], n]) == "inside")
                # The verdicts of README 6.1 reach from Re 2e5 (1e5 for the tip section) to 1e6. A strip above that is not covered.
                share["B"] += drag * (re <= j.JUDGED[-1] and all(held(s, a, j.NCRITS) for s in near for a in angles))
                share["C"] += drag * (re <= j.JUDGED[-1] and all(held(s, a, (2, 4)) for s in near for a in angles))
                share["D"] += drag * (span is not None and all(inside(s, q, n, a) for s in near for q in span for a in angles))
            print(f"{knots} | {n} | {100 * share['A'] / total:.0f} % | {100 * share['B'] / total:.0f} % | {100 * share['B'] / below:.0f} % | {100 * share['C'] / total:.0f} % | {100 * share['D'] / total:.0f} %")


main(*sys.argv[1:])
