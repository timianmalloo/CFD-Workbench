"""Cell count by block for plan.md. The surface counts are those of the built surface (mesher/); the outer blocks are paper.

Run: py -3.15 docs/proof/closing-tip-mesh/count.py
Lengths in mm.
"""
from __future__ import annotations

import math

ROOT_CHORD = 115.5
LAYER_GROWTH = 1.18
RIM_CELLS = 24                    # n: across the rim, the front face of the slab B
FACE_CELLS = 37                   # m: from the rim band onto each face (n + 2 m = 98 cells across the rim)
CORE_CHORD = 50                   # c
SPAN = {1.40: 201, 1.15: 242}     # s: measured on the built surface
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


def count(centre_um: float, stack: float) -> None:
    h1 = 2e-3 * centre_um
    layers = math.ceil(math.log(1 + stack * (LAYER_GROWTH - 1) / h1) / math.log(LAYER_GROWTH))
    last = h1 * LAYER_GROWTH ** (layers - 1)
    s = SPAN[centre_um]
    rim = 2 * s + CORE_CHORD
    j = graded(last, 300, HEIGHT, 1.2)
    k = graded(last, 300, REACH, 1.18)
    sides = 2 * (FACE_CELLS * rim + CORE_CHORD * s)
    faces = RIM_CELLS * rim + sides
    blocks = {"S": faces * layers, "T (2)": sides * j, "B": RIM_CELLS * k * rim, "V (2)": 2 * j * k * rim}
    print(f"cell centre {centre_um} um, layers to {stack} mm: {layers} layers, j {j}, k {k}, wall faces {faces}: "
          + ", ".join(f"{name} {cells / 1e6:.2f} M" for name, cells in blocks.items())
          + f", total {sum(blocks.values()) / 1e6:.2f} M")


if __name__ == "__main__":
    for stack in (0.5, 3.0):
        for centre in (1.40, 1.15):
            count(centre, stack)
