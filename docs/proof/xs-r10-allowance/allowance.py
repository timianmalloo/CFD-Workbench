"""The rule of README, section 2 (stdlib only). From the repo root:

    py -3.15 docs/proof/xs-r10-allowance/allowance.py ideal     the design lift, from the measured contours alone
    py -3.15 docs/proof/xs-r10-allowance/allowance.py           the verdict, after the planted faults
"""

from collections import defaultdict
from csv import DictReader
import math
from pathlib import Path
import sys

PROOF = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(PROOF / "xs-r9-lift-slopes"))
import slopes  # noqa: E402

LATTICE, DESIGN, ASPECT, ALLOWANCE = 0.10952, 0.51, 9.76, 1.15
TUNNELS = {"A1": "Illinois", "A2": "Langley"}


def lifts():
    out = defaultdict(list)
    with open(PROOF / "xs-r8-measured-sections" / "measured.csv", newline="") as stream:
        for r in DictReader(stream):
            if r["set"] in ("A1", "A1-lift", "A2"):
                out[r["set"], int(r["re"])].append((float(r["alpha"]), float(r["cl"])))
    return out


def fit(points, design=DESIGN):
    """The slope of `slopes.window` and its standard error, over the same points."""
    caught, line = [], slopes.line
    slopes.line = lambda inside: caught.append(inside) or line(inside)
    try:
        slope, zero = slopes.window(points, design)
    finally:
        slopes.line = line
    p = caught[0]
    mean = sum(x for x, _ in p) / len(p)
    left = sum((y - slope * (x - zero)) ** 2 for x, y in p)
    return slope, math.sqrt(left / (len(p) - 2) / sum((x - mean) ** 2 for x, _ in p)), len(p)


def need(slope):
    def wing(per_degree):
        a = per_degree * 180 / math.pi
        return a / (1 + a / (math.pi * ASPECT))
    return wing(LATTICE) / wing(slope)


def judge(data, re, say=lambda text: None, design=DESIGN):
    repeat = abs(fit(data["A1-lift", re], design)[0] - fit(data["A1", re], design)[0]) / 2 if data.get(("A1-lift", re)) else None
    low, high = [], []
    for tunnel, name in TUNNELS.items():
        if not data.get((tunnel, re)):
            continue
        slope, error, n = fit(data[tunnel, re], design)
        u = error + (repeat or 0)
        low.append(need(slope + u))
        high.append(need(slope - u))
        say(f"  Re {re}, {name}: slope {slope:.4f} per degree from {n} points; error of the fit {error:.4f}, half difference of the runs {'none' if repeat is None else f'{repeat:.6f}'}; lowest lift {min(c for _, c in data[tunnel, re]):+.3f}; lattice {LATTICE / slope - 1:+.1%}; need {need(slope):.3f} ({low[-1]:.3f} to {high[-1]:.3f})")
    return "STANDS" if max(high) <= ALLOWANCE else "REFUSED" if max(low) > ALLOWANCE else "NOT DECIDED"


def ideal():
    contours = defaultdict(list)
    with open(PROOF / "xs-r8-measured-sections" / "contours.csv", newline="") as stream:
        for r in DictReader(stream):
            contours[r["contour"]].append((float(r["x"]), float(r["y"])))
    for name in TUNNELS:
        points = contours[name]
        nose = points.index(min(points))
        n = 20
        x = [(1 - math.cos(math.pi * i / n)) / 2 for i in range(n + 1)]

        def side(run, at):
            for (a, ya), (b, yb) in zip(run, run[1:]):
                if a <= at <= b and b > a:
                    return ya + (yb - ya) * (math.sqrt(at) - math.sqrt(a)) / (math.sqrt(b) - math.sqrt(a))
            return run[-1][1]
        z = [(side(points[:nose + 1][::-1], v) + side(points[nose:], v)) / 2 for v in x]
        total = sum((z[i + 1] - z[i]) / (x[i + 1] - x[i]) * (math.sin(math.pi * (i + 1) / n) - math.sin(math.pi * i / n)) for i in range(n))
        print(f"{TUNNELS[name]}: ideal lift {2 * total:.3f}, largest camber {max(z):.4f}")


def main():
    data = lifts()
    turned = {k: [(a, c * 0.8) for a, c in v] for k, v in data.items()}
    same = {k: [(a, LATTICE * (a + 3.5)) for a, _ in v] for k, v in data.items()}
    ok = judge(turned, 300000) == "REFUSED" and judge(same, 300000) == "STANDS"
    print(("PASS" if ok else "FAIL") + " planted: a slope 20 % lower is refused, the lattice's own slope stands")
    if not ok:
        return False
    first, second = judge(data, 300000, print), judge(data, 200000, print)
    print(f"VERDICT at Re 3e5: {first}; at Re 2e5: {second}" + ("; so it stands at Re 3e5 only" if first == "STANDS" and second != "STANDS" else ""))
    print("shown, the other speeds:")
    for re in sorted({k[1] for k in data} - {200000, 300000}):
        judge(data, re, print)
    print("shown, each model's own ideal lift: " + "; ".join(f"Re {re}: Illinois {need(fit(data['A1', re], 0.518)[0]):.3f}, Langley {need(fit(data['A2', re], 0.504)[0]):.3f}" for re in (300000, 200000)))
    print("shown, other windows, need by tunnel:")
    for design in (0.4, 0.6, 0.8):
        print(f"  zero lift to {design}: " + "; ".join(f"Re {re}: " + ", ".join(f"{name} {need(fit(data[t, re], design)[0]):.3f}" for t, name in TUNNELS.items()) for re in (300000, 200000)))
    return True


if __name__ == "__main__":
    if sys.argv[1:] == ["ideal"]:
        ideal()
    else:
        sys.exit(0 if main() else 1)
