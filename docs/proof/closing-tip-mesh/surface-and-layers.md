---
id: proof-closing-tip-mesh-surface-and-layers
title: "A mesher for wings with a closing tip: the surface and the wall layers"
type: proof-pack
status: active
owner: "@ms-r4"
phase: Eight waves rev3, MS r4 (Ruling 436, D1 b), steps 2 and 3 of 5
tags: [3d-wing, mesh-gate, structured-mesh, wing-tip, spike]
links:
  - { to: proof-closing-tip-mesh-plan, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  The drawn wing with its closing, flat tip has a surface mesh within 0.03 mm and 3 mm of wall layers with no crossing and no inverted cell, at
  both first cells. The largest grid angle is 56 to 59 degrees against the pass line of 65. The outer volume does not exist yet, and there is no solve.
---

# The surface and the wall layers

> **Changed in step 4.** The numbers and `results.txt` below are of commit `38a1a1e2`. Step 4 changed the surface's settings and made the volume; the numbers
> that hold now are in [volume.md](volume.md). The pictures here are the new ones.

**Result.** Steps 2 and 3 are green for `sheared-ellipse-C3.foil` at both first cells, on every measure below. At this commit the
blocks T, B and V of [the plan](plan.md) did not exist and `checkMesh` had not run; the cell measures are this program's own, by the formulas of the Core tests,
and the layer count is the gate's own probe (`PolyMeshProbe`). Full outputs: `results.txt`.

## 1. Numbers

| Measure | Limit | 1.40 um | 1.15 um |
|---|---|---|---|
| Wall quads / cells in 3 mm of layers | | 64,396 / 2.06 M | 76,532 / 2.60 M |
| Largest distance, mesh to drawn / drawn to mesh | 0.3 mm | 0.029 / 0.027 mm | 0.029 / 0.027 mm |
| - tip, outer 3 mm / trailing edge | | 0.028 / 0.029 mm | 0.028 / 0.029 mm |
| - leading edge / rest | | 0.005 / 0.006 mm | 0.004 / 0.006 mm |
| Folded or inward quads, open edges | 0 | 0 | 0 |
| Inverted cells (least corner, 1 is square) | 0 | 0 (0.53) | 0 (0.48) |
| Last front's least distance to the wall, over the stack | 0.8 | 0.98 | 0.98 |
| **Largest non-orthogonality** | **65** | **56.3** | **58.6** |
| Least face weight | 0.05 | 0.28 | 0.28 |
| Largest aspect ratio | 1000 | 986 | 935 |
| Skewness | 4 | 0.97 | 0.97 |
| Faces with 20 layers / least layers | 95 % / 10 | 96.4 % / 13 | 97.9 % / 15 |
| Largest ratio of neighbours across the rim, trailing edge / tip | about 2 | 1.27 / 1.28 | 1.27 / 1.28 |
| Whole line against the wall normal, at most | | 29 deg | 29 deg |
| First cell's centre against the wall normal, at most | | 58 deg | 58 deg |

- The distance is nearly all the rounded trailing edge; elsewhere it is under 0.006 mm. A comparison surface four times as dense changes it by at most 0.002 mm.
- The last row is at the lower edge of the tip face. The cells there are 0.3 mm long and 0.003 mm high, so a slide of 0.005 mm gives that angle.
- Layers of 0.5 mm are green too, 56.1 degrees at both first cells. The 3 mm of the plan are the default here.
- The aspect ratio passes at 1.15 um because the longest cell shortens with the first cell (2.38 to 1.96 mm). At 1.40 um it is 14 under the limit.

**Least radius of the wall:** 0.076 mm on the leading edge, 0.03 mm on the rounded trailing edge (0.026 by the measure over 7.5 degrees), 0.13 mm on the
upper edge of the tip face, and **0.004 to 0.008 mm on its lower edge**. For any mesh that is a sharp edge.

## 2. Pictures

`surface-tip-plan.svg` (upper surface at the tip), `surface-tip-face.svg` (the tip from outboard), `layers-te-midspan.svg` and `layers-te-midspan-near.svg`
(trailing edge at mid span), `layers-tip-face.svg` (middle of the tip face).

## 3. What it took

1. **Spacings eased along the rim.** Each cut across the rim spaced its own nodes; neighbours disagreed, and 37 cells turned over.
2. **Eased in mm from the rim, not as a share of the cut.** Shares let the nodes slide round the 0.03 mm edge: 64 degrees, and 80 at half the radius.
3. **Cuts leave the rim square to it.**
4. **One grid line held on the lower edge of the tip face.** Lines that crossed it at a shallow angle gave 66 degrees and more at 1.15 um.
5. **The rounding starts at the outline, the aft end of the tip face included.** Added in full there, it made a corner sharper than the drawn one.
6. **Lines that lean in the layers.** This grades the jump at the plan's corner lines. Without it: 74.6 degrees, and a ratio of 2.9 at the tip.

## 4. Half the radius (0.015 mm): fails

The deviation halves to 0.015 mm, but the angle is 77.8 degrees (15 faces, at the aft end of the tip face) and the aspect ratio 1286 along the trailing edge,
where cells become 0.002 mm wide. Fewer cells over the edge would mend the aspect ratio; the angle was not worked on. So 0.03 mm is not shown to be free of
influence: a paired solve at two radii needs this repaired first.

## 5. Each measure seen red

| Planted | Found by |
|---|---|
| one quad flipped | SURFACE-EDGES, 4 faults |
| one node pushed over its neighbour | SURFACE-FOLDED 2, SURFACE-INWARD 1 |
| one node moved 0.4 mm | SURFACE-DISTANCE, 0.397 mm |
| two layers swapped at one node | LAYER-INVERTED 4, with angle and skewness |

LAYER-CROSSING, LAYER-WEIGHT and LAYER-ASPECT were red on real faults of early versions (0.62, 0.001 and over 1000), and the two layer-count checks on the
first run. They have no plant of their own. LAYER-GROWTH was red on the first run too.

## 6. Open for step 4

- **The wake's angle.** The slab B is flat; at 6 degrees the wake leaves it within half a root chord. It must follow the free stream.
- **The Y points.** The surface has its worst corner there (58 degrees off square, 4 mm inboard, near the leading edge). It stays inside the line in S, but T starts from it.
- **Fitted to one wing.** The two corners of the core patch, the width over which the held line shifts its neighbours (14 cells) and the easing (24 passes) were chosen on this wing. At 1.15 um the
  easing hardly matters at 14 cells (8 to 60 passes: 58.6 to 60.0 degrees); at 0 or 8 cells the angle ran from 61.8 to 72.6, or a cut folded. No other wing was tried.

## 7. Run it

`dotnet run -c Release --project docs/proof/closing-tip-mesh/mesher -- <wing.foil> [--cell 1.15] [--stack 0.5] [--radius 0.015] [--plant quad|fold|node|layers]`.
It takes about 17 s, and exits 1 when a measure fails.
