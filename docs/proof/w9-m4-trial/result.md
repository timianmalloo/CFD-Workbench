---
id: proof-w9-m4-result
title: "M4 trial result — both trials failed"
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
  Both trials are failed. T1 opened the dictionary floors and the layers still
  cover too little of the smooth wall as well. cfMesh is the next engine, and that trial is not started.
---

# M4 trial result

Formal words: trial 1 **failed**, trial 2 **failed**. Trial 1 is run `53246507941` (S1, S2, S3). Trial 2 is run `53265606510` (T1), hosted x64, AMD EPYC 7763, OpenFOAM ESI v2512. S2 and S3 are one mesh. T1 is that mesh's dictionary with four lines changed: surface level (7 8), `minVol` 1e-16, `minDeterminant` 0, relaxed `maxNonOrtho` 70. **Verified,** each run's `rows.json`. Trial 1 figures are the ones its `rows.json` already published.

| Row | Word | Cells | Non-ortho ° | 20+ | 10+ | First µm | Area | Drawing mm | s | GB |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| S1 | failed | 59,621 | 42.11 | 0 | 0 | 167 | −2.49% | 3.474 | 30 | 0.32 |
| S2 | failed | 426,385 | 65.00 | 0 | 0 | 121 | −0.36% | 1.897 | 242 | 1.61 |
| S3 | failed | 426,385 | 65.00 | 0 | 0 | 121 | −0.36% | 1.897 | 236 | 1.61 |
| T1 | failed | 1,200,139 | 70.0 | 6.1% | 23.7% | 40.8 | −0.08% | 0.302 | 582 | 2.82 |

T1's 582 s and 2.82 GB are `snappyHexMesh`. The row's total is 604 s. The first-layer column is the median. The asked first layer is 5 µm. The gate refuses T1 for layer coverage only: 69.996° is inside 70°, area −0.08% is inside 1%, and the box is 0.020 mm, inside 0.3 mm. The 0.302 mm is the wall-to-drawing distance. No leading-edge face and no tip face has 10 layers. The trailing edge has 1.2% at 10, the root 7.9%. The interior, the faces outside those four regions, has 14.3% at 20 and 53.2% at 10. snappy's last check counts 3,037 faces over 65° non-orthogonality, and the end line calls those 3,037 illegal faces. Every other test on that check is 0. y+ was not required.

## What the second shows

The published record of trial 1 is that its layers were cut from `Checking mesh with layer`, iteration 0, on, where the determinant (159,862 faces on S2) and the pyramid volume (303,059) were the largest counts; the log does not say which test cost which layer. No face reached 10 layers. At T1's same check the determinant line is 0. **Verified,** `T1/log.snappyHexMesh`. The patch asks 20 layers of 5 µm on all 103,501 faces. The feature-edge test sets displacement to zero on 0 edges. Every medial line in the layer loop reduces thickness at 0 nodes. At layer addition iteration 0, `Checking mesh with layer` is led by face-decomposition tet quality under 1e-15, 20,943 faces, with non-orthogonality over 65° at 5,455. It reports 26,876 illegal faces, extrudes 93.7% of the wall, and has added 69.95% of a full stack. At iteration 1 the added cells are 33.85%. The mesh ends at 6.39 layers on average, overall thickness 0.53 mm.

The log names no place. The judge's interior is the smooth wall those four regions leave out, and its coverage is insufficient too: 14.3% at 20, 53.2% at 10 (`table.md`). The 10–20% chord bin, past the leading-edge band, has 5,412 of 5,446 faces under 10 layers.

## Expectation

Before the run, the reader expected failure by a local loss at corners and junctions. I expected the same: the ideal fan clears the new floors, and a junction under 10 layers is what the run can still give. That was too kind. The edges failed, and the smooth interior failed with them.

## Not shown

Other first-cell heights. Other versions of the mesher. `relativeSizes`. Wall functions. A foil that is not a loft. y+. Forces.

## The card

Ruling 460. The first trial's sentence was that the rows do not show whether the stack can grow once the dictionary allows the cells. Both trials replace it. The card may say, in the words of the protocol: snappyHexMesh did not pass the mesh checks on a 0.40 mm trailing edge. The next engine to try is cfMesh. It has not been tried on this edge.

Whether a third trial is run is the human's. It would need one `cartesianMesh` row of this piece on the same gate; cfMesh is present in the PC's OpenFOAM v2512 (Ruling 164), and the cost of that row is not measured.
