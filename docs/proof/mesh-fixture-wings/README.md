---
id: proof-mesh-fixture-wings
title: "The recipe's eight outlines in the mesh gate's limits"
type: proof-pack
status: active
owner: "@ms-r3"
phase: Eight waves rev3, MS r3
tags: [openfoam, 3d-wing, structured-mesh, mesh-gate, fr-083]
links:
  - { to: design-adaptive-structured-wing-spacing, rel: relates-to }
  - { to: proof-structured-determinant, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  Meshes only, no solve. Of the eight outlines that the recipe builds from the human's brief, three pass the gate's mesh limits at the default
  setup and five are over 70 degrees of non-orthogonality, by 0.7 to 1.2 degrees. All eight have their worst cell at one place: the core
  beside the nose pole, 15 to 23 mm past the tip. The mesher also squares their tips off by 0.7 to 6.4 mm, which the gate does not see.
---

# The recipe's eight outlines in the mesh gate's limits

**Result.** 3 of 8 pass. The five that fail do so on non-orthogonality alone. Measured in process on 2026-12-31, mesh revision 5, on the recipe of
main `b80e9ae1`, with a first cell of 1.40 um (the product's own choice at 10, 15 and 20 knots in salt water at 22 °C) and the default domain.

| Outline | Tip chord, corner radius (mm) | Non-orthogonality (limit 70) | Skewness (limit 4) | Aspect (1000) | Weight (0.05) | R5 box (0.3 mm) | Verdict |
|---|---|---|---|---|---|---|---|
| Tapered | 27.0, 2.1 | **70.69** | 3.625 | 930 | 0.0582 | 0.001 | refused |
| Elliptical | 22.0, sharp | **70.69** | 3.682 | 921 | 0.0581 | 0.044 | refused |
| Bell | 25.3, 2.0 | **71.20** | 3.875 | 917 | 0.0582 | 0.035 | refused |
| ReflexHighAspect | 22.3, 1.8 | **71.05** | 3.628 | 925 | 0.0581 | 0.057 | refused |
| LowSweepHighCamber | 21.4, sharp | 69.02 | 3.739 | 850 | 0.0581 | 0.026 | passes |
| SweptInflectedSurf | 23.5, 2.3 | **70.83** | 3.626 | 926 | 0.0581 | 0.085 | refused |
| StraightMedian | 23.6, 3.6 | 68.24 | 3.652 | 905 | 0.0581 | 0.097 | passes |
| MoustacheSurf | 28.3, 2.2 | 69.68 | 3.874 | 840 | 0.0582 | 0.119 | passes |

No wing trips a tilt tripwire (outer at most 26.7 of 35 degrees, corner at most 28.6 of 30). Every wing face has at least 10 layers, and the area is within 0.22 %.

**The place.** On all eight the worst face is in the core beside the nose pole, 15.1 to 23.1 mm past the tip. The cell there is 0.28 to 0.44 mm
long and 0.18 to 0.26 mm thick, under a station step of 2.2 to 3.3 mm. The first gap of the seam beside the pole is 0.020 to 0.037 mm.
Why the angle passes 70 there is not shown by this note.

**OpenFOAM's own `checkMesh`** (v2512) reads 70.693 degrees on Tapered and 70.834 on SweptInflectedSurf; the copy of its measures that gives the
table reads 70.69 and 70.83. It was not run on the other six.

## The meshed shape is not the drawn one

R5 passes all eight, and it compares extents and area only. The nearest-surface distance between the drawn wing and the meshed wall
(`WingShapeDeviation`, both ways, first cell 1.40 um) says how far the tip is moved inside the wing's box:

| Wing | Largest distance (mm) | Where |
|---|---|---|
| Tapered | 1.0 | trailing edge, at the tip |
| Elliptical | 6.4 | trailing edge, at the tip |
| Bell | 0.7 | nose, at the tip |
| ReflexHighAspect | 5.3 | trailing edge, at the tip |
| LowSweepHighCamber | 4.6 | trailing edge, at the tip |
| SweptInflectedSurf | 2.6 | trailing edge, at the tip |
| StraightMedian | 4.7 | trailing edge, at the tip |
| MoustacheSurf | 0.7 | trailing edge, at the tip |
| closing-tip-C, an outline that closes into a round tip | 10.5 | at the tip |
| `foil.cfdw` r37 (FOILR37) | 4.3 | nose, at the tip |
| `example.foil`, a plain tip | 0.007 | the net's own error |

So two of the three wings that pass the gate, LowSweepHighCamber and StraightMedian, are over the 3 mm above which no solve starts unasked
(Ruling 436; a default without a source). `tip-outline.cs` compares the two outlines in plan.

**What it does not show.** No solve was made, so nothing here says what a squared tip does to lift or drag. The recipe's tips change with the
next recipe round, and then both tables are measured again.

**Again.** `write-wings.cs` writes the eight wings to `tests/fixtures/mesh-wings`. `survey.sh <folder> 1.4 Tapered Elliptical Bell ...` meshes them,
one step a wing (about 17 s and 6 million cells each). `checkmesh.sh <folder> <wing.foil>` runs OpenFOAM's `checkMesh` on the mesh a run would
make. `CFD_TEST_ONLY=WingShape` with the Core harness prints the distances.
