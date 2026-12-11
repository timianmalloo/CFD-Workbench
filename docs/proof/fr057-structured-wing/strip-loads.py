"""Span-band loads of the 3D wing run from face samples (strip-loads.sh), checked against the solver's own Cl and Cd.

Per face: force = p Sf - tau |Sf| (kinematic, OpenFOAM's signs: Sf points out of the fluid, wallShearStress is minus the
traction the forces object sums). Conditions are the example case's: 7 m/s, 3 deg, half-wing area 0.054 m2, semispan 0.45 m.
Bands are cut at the exact span position: the wing's faces lie in strips between station planes, so a face centre is its strip's
mid-span; each strip's load is spread evenly over its width and the cumulative load is read at the band edge. Assigning whole
faces by centre moved a band's load by up to 17 % between two meshes whose strips are placed differently (strips 2.4 mm wide).
The tip cap (centre at the half span) counts at eta 1.
Exits 1 when the totals miss forceCoeffs by more than 0.1 %, or the strips do not tile the span.
"""
import json
import math
import sys
from pathlib import Path

SPEED, ALPHA, AREF, HALF_SPAN = 7.0, math.radians(3.0), 0.054, 0.45
BANDS = [(0.0, 0.5), (0.5, 0.8), (0.8, 0.95), (0.95, 1.0), (0.99, 1.0)]


def rows(path):
    with open(path, encoding="ascii") as f:
        return [[float(v) for v in line.split()] for line in f if line.strip() and not line.startswith("#")]


def main(case):
    root = Path(case) / "postProcessing"
    last = max((root / "faceLoads").iterdir(), key=lambda d: float(d.name))
    p = rows(next(last.glob("p_*.raw")))
    tau = rows(next(last.glob("wallShearStress_*.raw")))
    assert len(p) == len(tau), (len(p), len(tau))
    lift = (-math.sin(ALPHA), 0.0, math.cos(ALPHA))
    drag = (math.cos(ALPHA), 0.0, math.sin(ALPHA))
    scale = 1 / (0.5 * SPEED**2 * AREF)
    strips = {}
    total = [0.0] * 4
    for a, t in zip(p, tau):
        area = a[4:7]
        mag = math.hypot(*area)
        press = [a[3] * s for s in area]
        shear = [-v * mag for v in t[3:6]]
        part = [scale * sum(f * e for f, e in zip(force, axis)) for force in (press, shear) for axis in (lift, drag)]
        key = min(round(a[1], 9), HALF_SPAN)
        strips[key] = [s + v for s, v in zip(strips.get(key, [0.0] * 4), part)]
        total = [s + v for s, v in zip(total, part)]
    centres = sorted(strips)
    cap = strips.pop(HALF_SPAN, [0.0] * 4) if centres[-1] == HALF_SPAN else [0.0] * 4
    centres = sorted(strips)
    edges = [0.0]
    for c in centres:
        edges.append(2 * c - edges[-1])
    # The raw format prints 8 digits, so the rebuilt edges drift (0.17 um over 217 strips at a 10 um tip spacing): the last edge
    # must land within 5 % of the last strip's width of the tip, and is then pinned to it.
    tiled = abs(edges[-1] - HALF_SPAN) < 0.05 * (edges[-1] - edges[-2]) and all(b > a for a, b in zip(edges, edges[1:]))
    edges[-1] = HALF_SPAN

    def below(eta):
        """Load inboard of eta (0..1), the cap at eta 1."""
        y, acc = eta * HALF_SPAN, [0.0] * 4
        for c, lo, hi in zip(centres, edges, edges[1:]):
            share = 1.0 if y >= hi else max(0.0, (y - lo) / (hi - lo))
            acc = [s + share * v for s, v in zip(acc, strips[c])]
        return [s + v for s, v in zip(acc, cap)] if eta >= 1.0 else acc

    out = {(lo, hi): [b - a for a, b in zip(below(lo), below(hi))] for lo, hi in BANDS}
    coeff = [line.split() for line in (root / "forceCoeffs/0/coefficient.dat").read_text().splitlines()]
    names = next(r[1:] for r in coeff if r[:2] == ["#", "Time"])
    end = coeff[-1]
    cl, cd = (float(end[names.index(n)]) for n in ("Cl", "Cd"))
    got = (total[0] + total[2], total[1] + total[3])
    print(json.dumps({
        "time": last.name, "faces": len(p), "strips": len(centres), "spanTiled": tiled, "solver": {"cl": cl, "cd": cd},
        "sum": {"cl": got[0], "cd": got[1], "cdPressure": total[1], "cdShear": total[3]},
        "bands": {f"{lo}-{hi}": {"cl": v[0] + v[2], "cd": v[1] + v[3]} for (lo, hi), v in out.items()},
    }, indent=1))
    return 0 if tiled and abs(got[0] / cl - 1) < 1e-3 and abs(got[1] / cd - 1) < 1e-3 else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
