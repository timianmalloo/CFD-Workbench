"""Cell count by block for plan.md, and the depth of the crease between wing and cap. Paper only: no mesh is built.

Run: py -3.15 docs/proof/closing-tip-mesh/count.py
Lengths in mm. The measured inputs come from probe/ (geometry.txt).
"""
from __future__ import annotations

import math

HALF_SPAN = 441.7
ROOT_CHORD = 115.5
TIP_ARC = 7.88 + 5.05 + 3.39      # rail between its two 45 degree points, round the tip
LAYER_STACK = 0.5
LAYER_GROWTH = 1.18
MAX_ASPECT = 0.85 * 1000          # checkMesh fails above 1000; 0.85 is the present mesher's margin
EDGE_RADIUS = 0.03                # rounding of the sharp trailing edge (a proposal, see plan.md)
RIM_CELLS = 24                    # n: across the rim, upper to lower
CORE_CHORD = 50                   # c: chordwise cells of the core patch, and cells round the tip end
REACH = 24 * ROOT_CHORD           # farthest far field (downstream)
HEIGHT = 12 * ROOT_CHORD


def graded(first: float, largest: float, length: float, growth: float) -> int:
    """Cells to cover length, growing from first by growth and then held at largest."""
    size, at, cells = first, 0.0, 0
    while at < length:
        at += size
        cells += 1
        size = min(size * growth, largest)
    return cells


def count(first_centre_um: float, corridor_step: float | None) -> dict[str, int]:
    h1 = 2 * first_centre_um * 1e-3
    step = MAX_ASPECT * h1
    layers = math.ceil(math.log(1 + LAYER_STACK * (LAYER_GROWTH - 1) / h1) / math.log(LAYER_GROWTH))
    last = h1 * LAYER_GROWTH ** (layers - 1)
    s = graded(TIP_ARC / CORE_CHORD, step, HALF_SPAN, LAYER_GROWTH)
    rim = 2 * s + CORE_CHORD
    m = graded(math.pi * EDGE_RADIUS / RIM_CELLS, min(step, 2.0), 0.5 * (ROOT_CHORD - 2.0 * CORE_CHORD) + 6, 1.2)
    j = graded(last, 300, HEIGHT, 1.2)
    if corridor_step is None:
        k = graded(last, 300, REACH, 1.18)
    else:
        k = graded(last, corridor_step, 120, 1.18) + graded(corridor_step, 300, REACH - 120, 1.18)
    faces = RIM_CELLS * rim + 2 * (m * rim + CORE_CHORD * s)
    blocks = {
        "S  shell of wall layers": faces * layers,
        "T  above and below (2)": 2 * (m * rim + CORE_CHORD * s) * j,
        "B  rim slab": RIM_CELLS * k * rim,
        "V  corner blocks (2)": 2 * j * k * rim,
    }
    print(f"\nfirst cell centre {first_centre_um} um, corridor step {corridor_step or 'none'}: "
          f"layers {layers} (last {last:.3f}), s {s}, c {CORE_CHORD}, rim {rim}, n {RIM_CELLS}, m {m}, j {j}, k {k}, wall faces {faces}")
    for name, cells in blocks.items():
        print(f"  {name:26s} {cells / 1e6:6.2f} M")
    print(f"  {'total':26s} {sum(blocks.values()) / 1e6:6.2f} M")
    return blocks


def crease_depth(half_thickness: float, rises: list[tuple[float, float]]) -> float:
    """Depth of the crease at the tip plane below the line that spans it (a cut at fixed x, upper side).

    rises: (distance inboard, rise of the wing surface over the face edge). The cap is the product's half ellipse at ratio 1.
    """
    cap = [(half_thickness * math.sin(a), half_thickness * (math.cos(a) - 1))
           for a in (math.radians(v) for v in range(1, 90))]
    depth = 0.0
    for d, z in rises:
        for y, zc in cap:
            run, fall = y + d, z - zc
            depth = max(depth, (z * y + zc * d) / math.hypot(run, fall))
    return depth


if __name__ == "__main__":
    for centre in (1.40, 1.15):
        for corridor in (None, 3.0, 0.5):
            count(centre, corridor)
    print("\ncrease between wing and cap, depth in mm at a fraction of the 5.05 mm tip face:")
    measured = {
        0.1: (0.1543, [(0.005, 0.0842), (0.02, 0.1436), (0.05, 0.2057), (0.1, 0.2714), (0.2, 0.3611), (0.5, 0.5408), (1.0, 0.7576)]),
        0.3: (0.2122, [(0.005, 0.0444), (0.02, 0.0799), (0.05, 0.1209), (0.1, 0.1683), (0.2, 0.2389), (0.5, 0.3942), (1.0, 0.5947)]),
        0.5: (0.1721, [(0.005, 0.0326), (0.02, 0.0606), (0.05, 0.0948), (0.1, 0.1364), (0.2, 0.2009), (0.5, 0.3482), (1.0, 0.5430)]),
        0.9: (0.0237, [(0.005, 0.0273), (0.02, 0.0523), (0.05, 0.0841), (0.1, 0.1237), (0.2, 0.1863), (0.5, 0.3314), (1.0, 0.5248)]),
    }
    for fraction, (half, rises) in measured.items():
        print(f"  {fraction}: {crease_depth(half, rises):.3f}")
