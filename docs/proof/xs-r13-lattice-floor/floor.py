"""The induced drag of the product's own loads, by the product's sum and with the wash read at the middle angle (stdlib only).

    py -3.15 docs/proof/xs-r13-lattice-floor/floor.py <tables of docs/proof/xs-r11-tip-strips/probe> ...

Each table holds `wing` and `strip` rows; the loads of the strips are taken as they were solved, so only the sum differs.
"""

from collections import defaultdict
from itertools import combinations
import math
import sys

from closed import drag, edges

WING = ("alpha", "span", "area", "lift", "induced", "p2", "p4", "e")


def read(paths):
    wings, strips = {}, defaultdict(list)
    for path in paths:
        with open(path, encoding="utf-8", errors="replace") as stream:
            for line in stream:
                f = line.rstrip("\n\r").split("\t")
                if f[0] == "wing" and not f[1].endswith("-cut"):
                    wings[f[1], int(f[2]), float(f[3])] = dict(zip(WING, map(float, f[4:])))
                elif f[0] == "strip" and not f[1].endswith("-cut"):
                    strips[f[1], int(f[2]), float(f[3])].append((float(f[4]), float(f[8])))
    return wings, strips


def both(w, rows, n):
    """(product's sum as it is made here, the same with the wash at the middle angle), N."""
    half = w["span"] / 2
    e = [half * v for v in edges(n)]
    lift = [v for _, v in sorted(set(rows))]
    lift = lift[::-1] + lift
    assert len(lift) == 2 * n, (len(lift), n)
    g = [v / (b - a) for v, a, b in zip(lift, e, e[1:])]
    q = w["lift"] ** 2 / (w["e"] * w["induced"] * math.pi * w["span"] ** 2)
    middle = [(a + b) / 2 for a, b in zip(e, e[1:])]
    angle = [-half * math.cos(math.pi * (i + 0.5) / (2 * n)) for i in range(2 * n)]
    return tuple(drag(g, e, places) / (2 * q) for places in (middle, angle))


def main(paths):
    wings, strips = read(paths)
    names, knots = list(dict.fromkeys(k[0] for k in wings)), sorted({k[2] for k in wings})
    new, shift = {}, defaultdict(dict)
    for kn in knots:
        print(f"{kn:g} kn: wing | induced drag N at 64 strips, at 128, at 256 | limit by the last two | 64 strips off it | wash at the middle angle: N at 64, 128, 256 | 64 strips off the same limit")
        for name in names:
            old, own = [], []
            for n in (64, 128, 256):
                if not strips[name, n, kn]:
                    continue
                here, angle = both(wings[name, n, kn], strips[name, n, kn], n)
                assert abs(here / wings[name, n, kn]["induced"] - 1) < 2e-5, (name, n, here, wings[name, n, kn]["induced"])
                old.append(here)
                own.append(angle)
            limit = 2 * old[-1] - old[-2]
            new[name, kn] = own[0]
            shift[kn][name] = 100 * (own[0] / old[0] - 1)
            show = lambda v: ", ".join(f"{x:.4f}" for x in v)
            print(f"  {name} | {show(old)} | {limit:.4f} | {100 * (old[0] / limit - 1):+.2f} % | {show(own)} | {100 * (own[0] / limit - 1):+.2f} %")
        v = shift[kn].values()
        print(f"  the change of the sum: {min(v):+.3f} to {max(v):+.3f} % of the induced drag")
        for p in ("p2", "p4"):
            total = {name: wings[name, 64, kn]["induced"] + wings[name, 64, kn][p] for name in names}
            after = {name: new[name, kn] + wings[name, 64, kn][p] for name in names}
            pairs = [(a, b) for a, b in combinations(names, 2) if not math.isnan(total[a] + total[b])]
            turned = [(a, b, total[a] - total[b], after[a] - after[b]) for a, b in pairs if (total[a] - total[b]) * (after[a] - after[b]) < 0]
            moved = max(abs((after[a] - after[b]) - (total[a] - total[b])) / total[b] * 100 for a, b in pairs)
            print(f"  order by total drag, Ncrit {p[1]}: {len(turned)} of {len(pairs)} pairs turn round {[(a, b, round(x, 4), round(y, 4)) for a, b, x, y in turned]}; a difference of two wings moves by at most {moved:.3f} % of the drag")


if __name__ == "__main__":
    main(sys.argv[1:])
