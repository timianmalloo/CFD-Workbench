#!/usr/bin/env python3
"""IEEE reference values for the FR-160 derived-settings pins, in the mesher's operation order (StructuredWingMesh.DerivedFor)."""
import math

THIN, THINNER = 1.25e-6, 1.15e-6
for cell in (1.15e-6, 1.1e-6, 1.0e-6):
    for r in (1.0, 1.15):
        h1 = 2.0 * cell / r
        quantum = max(h1, 2.0 * THIN / r)
        held = 2.0 * THINNER / r if cell < THINNER else h1
        cap = 0.6 * (held / quantum)
        far = min(1, cell / THIN)
        print(f"({cell!r}, {r!r}, {h1!r}, {quantum!r}, {cap!r}, {far!r}, {held!r}),")
print("j1 1.0e-6:", repr(math.log(2.0e-3 / 2.0e-6) / math.log(1.18)))
