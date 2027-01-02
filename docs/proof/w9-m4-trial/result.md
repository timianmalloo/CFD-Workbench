---
id: proof-w9-m4-result
title: "M4 trial result — three failed rows, and the dictionary a smooth face needs"
type: proof-pack
status: in-review
owner: "@m4-trial"
phase: spike
tags: [w9, m4, fr-378, snappyhexmesh, mesh-gate]
links:
  - { to: proof-w9-m4-trial, rel: depends-on }
  - { to: proof-structured-determinant, rel: relates-to }
review-by: "2027-04-01"
summary: >-
  The three M4 rows are failed. The layer check removed the 5 µm stack. On a smooth face the
  dictionary needs minDeterminant 0 and a 1.5625 mm surface cell; that mesh is about 3.4 GB.
---

# M4 trial result

Formal word: **failed**. Every row is failed and none is passed (`protocol.md`, the rule at the gate table). Run `53246507941`. S2 and S3 have the same mesh hash.

| Row | Cells | Non-ortho ° | Skew | Face weight | 20+ / 10+ | Expansion p95 | Area | Dist / base mm | Wall s | Peak GB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| S1 | 59621 | 42.11 | 3.12 | 0.0204 | 0 / 0 | 1.180 | −2.49% | 3.474 / 3.445 | 30 | 0.32 |
| S2 | 426385 | 65.00 | 1.97 | 0.0501 | 0 / 0 | 1.180 | −0.36% | 1.897 / 0.166 | 242 | 1.61 |
| S3 | 426385 | 65.00 | 1.97 | 0.0501 | 0 / 0 | 1.180 | −0.36% | 1.897 / 0.166 | 236 | 1.61 |

Numbers are `rows.json`. The gate refuses S1 for face weight, layer coverage, area and the box. It refuses S2 and S3 for layer coverage only. Determinant and concave cells are report-only (`MeshGateEvaluator.cs` lines 284–286). y+ was not required.

This shows that these three dictionaries do not produce a mesh the gate accepts, and that S3's medial ratio of 1.0 did not change S2's mesh. It does not show that snappy cannot grow the stack once the dictionary allows the cells. It does not show a medial-ratio effect. It does not show the edge or the base, and it does not show y+.

The drawn surface passed. Ten gaps are 0.400 mm (`prepare.log` lines 6–16).

## Where the layers went

They were unmarked in layer addition, at `Checking mesh with layer`, starting at iteration 0. That iteration tries all 20 layers (S1: 183,040 cells = 20 × 9,152). The reader's illegal-face table matches the logs on every entry, including both middle sums. S1 is iterations 0–49. S2 and S3 are iterations 0–19 and the same counts.

What remained is not the 5 µm layer. S1 kept 151 layer cells (151/9,152 = 0.0165 in snappy; the gate's mean is 0.0097; median first height 0.167 mm) and finished with 11 faces under weight 0.05. S2 and S3 kept 79,727 (79,727/61,658 = 1.29 in snappy; the gate's mean is 0.584; median first height 0.121 mm) and snappy's own last check was clean. The word uses the gate. No face reached 10 layers. The statement that no face has a layer is not what the logs say.

## Cause

**Verified.** The first check is dominated by determinant: 125,131 faces on S1 and 159,862 on S2/S3. Face weight is also illegal there (3,408 and 4,175). S2's first check has 303,059 pyramid faces; S1 has 79. The medial mover reduced 0 nodes on every iteration of all three rows (S2/S3 lines 1755–4096, as the reader said).

**Inferred, from `limits.py`, not from a place label in the log.** A square 3.125 mm face (S1's 9,152 faces match area / (3.125 mm)² = 9,107) with a 5 µm layer has determinant about 10⁻⁸. The check has to drop that column. The 303,059 pyramids fit a 0.195 mm edge cell, whose pyramid volume is 3.2×10⁻¹⁴, under 10⁻¹³. A 3.125 mm face does not fail that test.

## Where the reader is wrong

His illegal-face sums, the 151 and 79,727 kept cells, the iteration counts, and the medial zeros are right. So is the arithmetic at r = 1/600: internal determinant 5.514×10⁻⁹ and wall determinant 5.793×10⁻⁸. Layer-to-layer weight is 0.4587, which he rounded to 0.459.

The closed form is not in `structured-determinant/README.md` lines 65–68. Those lines give the words of `cellDeterminant` and "under 0.001 at about 27 to 1". The form 729 r⁴ / (1+2r)⁶ is ADR-0012's r⁴·6⁶ / (2+4r)⁶. A cube returns 1. The wall figure is that sum on the five internal faces.

3 mm is not a cell in this mesh. The wall is about 3.125 mm. At that width the worst layer is 9.1×10⁻⁹, still under 0.001, so the direction of his determinant claim holds.

0.00166 is a single 5 µm slab against a 3 mm cell. The stack's outer face is the last layer, 0.116 mm. Against 3.125 mm its weight is 0.0358. That is still under 0.05, and it is not 0.00166.

Changing only `minDeterminant` does not clear a smooth face. Weight 0.05 is in the dictionary and in the gate, and the relaxed block does not relax it. `rows.json` does not place the 1.897 mm at the leading edge. The distance and the 0.166 mm base match the file. The place was not re-measured here.

## Smooth-face limits

`limits.py` evaluates one square column: 20 layers, 5 µm, growth 1.18, stack 0.733 mm, last layer 0.116 mm. The outer cell is one surface cell thick. The next coarser cell starts three cells out, and 3a is 1.17 mm or more, so it does not meet the stack. Sizes 0.78 mm and 0.39 mm are 0.78125 mm and 0.390625 mm.

| Limit | 6.25 | 3.125 | 1.5625 | 0.78125 | 0.390625 |
|---|---:|---:|---:|---:|---:|
| Worst layer determinant | 5.7e-10 | 9.1e-9 | 1.4e-7 | 2.2e-6 | 3.2e-5 |
| minDeterminant 0.001 | no | no | no | no | no |
| Weight, last layer to the outer cell | 0.0182 | 0.0358 | 0.0691 | 0.129 | 0.229 |
| Dictionary and gate weight 0.05 | no | no | met | met | met |
| Volume ratio to the outer cell | 0.0186 | 0.0371 | 0.0743 | 0.149 | 0.297 |
| minVolRatio 0.01 | met | met | met | met | met |
| First-layer pyramid / minVol 1e-13 | met | met | met | met | met |
| First-layer tet quality vs 1e-15 | met | met | met | met | met |
| If the 2× cell met the stack, weight | no | no | no | met | met |

Met at every listed size, on this flat column: non-orthogonality 0 against 65, relaxed 75 and the gate's 70; skewness 0 against 4 / 15 and the gate's 4 / 20; the 2:1 face, which is not on the stack, skewness 0.333 and 25.2°; layer-to-layer weight 0.4587 and volume ratio 0.847; expansion 1.18 against 1.2; minThickness 0.5 µm; maxFaceThicknessRatio 0.5, whose annotated meaning is warped cells (a plane is 0). Read instead as stack over face size, the 1.5625 mm column is 0.47 and still under 0.5. Medial ratio 0.3 times a 4.32 mm half-thickness (tip, 12% of 72 mm, inferred, not measured on this STL) allows 1.30 mm; the stack is 0.733 mm. Twist and concavity pass. Upstream 12 chords and downstream 24 chords meet 10 and 20. y+ is not applied.

The two dictionary lines that then exclude nothing on a smooth face are `minDeterminant 0` and surface level `(7 7)` (1.5625 mm). Leave `nCellsBetweenLevels` at 3. At 1.5625 mm a 2× neighbour has weight 0.036 and would exclude the column.

From the measured S1 snap (59,470 cells, 9,152 faces), a 3-cell level-7 shell and 20 layers is **901,454 cells, 3.44 GB** at the protocol's 3.82 kB/cell. Splitting every level-6 cell now in that mesh gives 1,043,245 cells, 3.98 GB. Both fit in 16 GB on one process. This scale is the protocol's, applied to a mesh that has not been run.

## Proposal

A second trial needs the Owner's word. This page does not start one.

The smallest dictionary set is the two lines above. Two rows, each adding one thing:

1. Set `minDeterminant` to 0 and leave level `(5 6)`. The table says weight 0.036 still excludes the smooth face.
2. Also set the surface level to `(7 7)`. The table says no limit then excludes a smooth face. About 0.9 million cells and 3.4 GB.

No third row. The table does not cover the trailing edge, the tip or the area check. S1 missed area and the box; S2 met them by the feature edges, which this set does not add.
