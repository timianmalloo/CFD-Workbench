---
id: proof-w9-m4-result
title: "M4 trial result — T1, the corrected limits"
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
  S1–S3 failed. The half-thickness cap was a mistake shared by the protocol and
  its first reader. T1, from S2, is the one row of the last trial. Before the
  run the expected word is failed.
---

# M4 trial result

S1, S2 and S3 are **failed** (run `53246507941`). S2 and S3 are one mesh. The gate refuses S1 for face weight, coverage, area and the box, and S2 and S3 for coverage only. y+ was not required. **Verified,** `rows.json`.

The protocol treated half the solid base, 0.20 mm, as a medial cap (`protocol.md` line 58).
Its first reader carried that mistake: the log reduces 0 nodes in 50, 20 and 20 passes, and the mesh seed is in the water (`OpenFoamCaseEmitter.cs` lines 578–607).

## Figures kept

**Computed,** `limits.py`. Stack 0.733 mm, last layer 0.116 mm. Nose radius from `example.foil`: tip 0.852 mm, normal to the leading edge 0.848 mm, root 1.419 mm. v2512 was not opened. The corner uses the angle between owner-to-neighbour and the face area, skewness `|sv|/|d|`, and pyramid `(1/3) S·(fc−cc)`. A 0.1° turn returns 0.025° and skewness 4.4×10⁻⁴.

| | Level 7 | Level 8 | Level 10 |
|---|---:|---:|---:|
| Corner non-ortho | 22.5° | 22.4° | 22.1° |
| Corner skew proxy | 0.500 | 0.499 | 0.496 |
| Corner pyramid | 1.4×10⁻¹² | 3.6×10⁻¹³ | 2.3×10⁻¹⁴ |
| Flat first pyramid | 2.0×10⁻¹² | 5.1×10⁻¹³ | 3.2×10⁻¹⁴ |
| Nose turn | 134° | 55° | 13° |
| Nose non-ortho | 33.4° | 13.7° | 3.3° |
| Nose skew proxy | 1.18 | 0.26 | 0.06 |

**Inferred.** CheckMesh's skew normalisation was not opened. The proxies sit under dictionary 4 / 15 and the gate's 4 / 20.

## T1, from S2

One row. `featureAngle` 130, medial ratio 0.3, and every other line stay.

| Line | T1 | Ground (**computed**) | Gate asks (**verified**) |
|---|---|---|---|
| Surface level | (7 8), was (5 6) | Level 6 weight 0.036 fails 0.05. Level 7 weight is 0.069. The nose turns 134° at level 7 (non-ortho 33.4°) and 55° at level 8 (13.7°). | Weight ≥ 0.05, non-ortho ≤ 70°. No level. |
| eMesh | level 10, unchanged | 0.195 mm is 2.05 cells across the 0.40 mm base. | Nothing. |
| minDeterminant | 0, was 0.001 | Level-7 wall determinant 1.4×10⁻⁷. | Report only (`MeshGateEvaluator.cs` lines 284–286). |
| minVol | 1×10⁻¹⁶, was 1×10⁻¹³ | Level-10 flat pyramid 3.2×10⁻¹⁴, corner pyramid 2.3×10⁻¹⁴. | Volume > 0 (line 104). |
| Relaxed maxNonOrtho | 70, was 75 | A cell kept at 75° fails the gate. Strict maxNonOrtho stays 65. | 70° (line 60). |

Smooth face is level 7. The base and the tip edge are level 10 with the eMesh. The nose figure used below is level 8. **Inferred:** `(7 8)` puts that max on the arc where a level-7 cell turns more than 55° (`resolveFeatureAngle` 30, emitter line 603). The curvature rule was not opened. At level 7 that nose is still under 70°.

| Limit | Dictionary | Gate | Smooth | Base | Corner | Nose | Tip edge |
|---|---|---|---:|---:|---:|---:|---:|
| minDeterminant | 0 | report | 1.4×10⁻⁷ | 4.3×10⁻⁴ | fan | 2.2×10⁻⁶ | corner |
| minVol, pyramid | 1×10⁻¹⁶ | > 0 | 2.0×10⁻¹² | 3.2×10⁻¹⁴ | 2.3×10⁻¹⁴ | 4.5×10⁻¹³ | 2.3×10⁻¹⁴ |
| Non-ortho | 65, relaxed 70 | 70 | 0 | 0 | 22.1° | 13.7° | 22.1° |
| Skew proxy | 4 / 15 | 4 / 20 | 0 | 0 | 0.50 | 0.26 | 0.50 |
| Face weight | 0.05 | 0.05 | 0.069 | 0.373 | 0.459 | 0.459 | 0.459 |
| minVolRatio | 0.01 | — | 0.074 | 0.59 | 0.847 | 0.847 | 0.847 |
| minTetQuality | 1×10⁻¹⁵ | checkMesh | met | 5.4×10⁻⁷ | 5.4×10⁻⁷ | 5.4×10⁻⁹ | 5.4×10⁻⁷ |
| Expansion | 1.18 | ≤ 1.2 | 1.18 | 1.18 | 1.18 | 1.18 | 1.18 |
| minThickness | 0.5 µm | — | 5 µm | 5 µm | 5 µm | 5 µm | 5 µm |
| featureAngle | 130 | — | extrudes | a face | 90 < 130 | smooth | 90 < 130 |
| Medial ratio | 0.3 | — | 0 nodes on the run | same | not a solid half-height | same | same |
| maxFaceThicknessRatio | 0.5 | — | warpage 0 | 0 | 0 on the ideal fan | 0 | 0 |
| minMedialAxisAngle | 90 | — | plane | plane | bisector 45°, unopened | not a corner | as the corner |
| Layers | 20 | 95% at 20, every face and four regions at 10 | 0.733 mm into the water | same | same | same | same |

`nCellsBetweenLevels` stays 3. Three level-7 cells are 4.69 mm, past the 0.733 mm stack, so the 2× neighbour (weight 0.036) does not meet it. Twist is 1 against `minTwist` 0.02. Concavity is 0, and concave cells are report-only. `minArea` and `minTriangleTwist` stay off. The box is unchanged: S2 failed coverage only, so 12 and 24 chords already cleared 10 and 20.

**Computed.** 2,178,522 cells, 8.32 GB, 6,168 s, on the protocol scale (3.82 kB a cell; 238 s at 374,422 cells, power 1.848). Under 8×10⁶ cells, 14 GB and 8,000 s. The reader has 2.40 million cells and 9.18 GB, also under those caps.

`minMedialAxisAngle` and the real skew normalisation were not opened. They are not a computed exclusion. **Inferred:** a distorted junction can still drop layers.

## Expected end

The reader expects **failed**, by a local loss of coverage at corners or junctions.

I expect failed the same way: the ideal fan clears the angles and the new volume floor, and a junction under 10 layers is the result the run can still give.

`layers.regions[].fractionAtLeast10` for `trailing-edge` and `tip` in `rows.json` decides it. The gate needs 1.

**Failed** is then the last trial of this engine (Ruling 460). The next engine is cfMesh.
