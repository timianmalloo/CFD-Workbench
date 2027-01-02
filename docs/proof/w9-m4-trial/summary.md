---
id: proof-w9-m4-summary
title: "W9 M4 summary — three unstructured engines on the 0.40 mm blunt edge"
type: proof-pack
status: in-review
owner: "@m4-gmsh"
phase: spike
tags: [w9, m4, fr-378, mesh-gate, snappyhexmesh, cfmesh, gmsh, ruling-470, ruling-478]
links:
  - { to: proof-w9-m4-result, rel: depends-on }
  - { to: proof-w9-m4-cfmesh-result, rel: depends-on }
  - { to: proof-w9-m4-gmsh-result, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-01"
summary: "Side-by-side record of snappyHexMesh (failed), cfMesh (failed), and Gmsh (incomplete) on the 0.40 mm blunt edge, Owner Ruling 478 closing M4 under choice (a), and the card wording."
---

# W9 M4 summary — three unstructured engines on the 0.40 mm blunt edge

Same piece (family wing `base`, 0.40 mm blunt trailing edge, 90° flat tip), same 20-layer stack (5.0 µm first cell, ratio 1.18, total 0.733 mm), same unchanged `MeshGateEvaluator` v5 (R1–R5; **Verified,** `result.md`, `cfmesh-result.md`, `gmsh-result.md`). Formal protocol words: **snappyHexMesh failed**, **cfMesh failed**, **Gmsh incomplete**. Under Ruling 478, M4 closes here under choice (a).

## Three engines side by side (best row of each)

| Engine (rows) | Best row / word | Cells | 10+ layers | Invalid faces | Largest angle | Verified observations from the rows |
|---|---|---:|---:|---:|---:|---|
| snappyHexMesh (S1–S3, T1) | T1 / `failed` | 1,200,139 | 23.7% | 0 | 70.0° | Whole wing short on layers (LE 0%, tip 0%, TE 1.2%, root 7.9%, interior 53.2% at 10+); at layer-addition iteration 0, `Checking mesh with layer` logged 20,943 faces with face-decomposition tet quality < 1e-15 and 5,455 faces > 65° non-orthogonality (`result.md`). |
| cfMesh (C1, C2) | C2 / `failed` | 7,874,177 | 99.99% | 193 pyr / 229 set | 170.7° | Tip-TE corner holds all 193 pyramid errors (on 175 `wrongOrientedFaces`), 229 `invalidFaces`, 59 `skewFaces`, and 30 faces under 10 layers (the 0.5 mm box leaves out some of the 68 `lowWeightFaces`); 2,630 `nonOrthoFaces` (2,266 at the tip-TE corner, 362 mid-span TE, 2 elsewhere on the tip); expansion ratio p95 6.051 (> 1.2) (`cfmesh-result.md`). |
| Gmsh (G1, G2) | none (`crashed`; trial `incomplete`) | — | — | — | — | Stopped during HXT facet recovery near mid-span (`y = 232.117 mm` in G1, `230.125 mm` in G2): `Segment #33` intersected `Facet #53`, `HXT 3D mesh failed`, `Volume 114` empty, exit 1; both rows wrote a partial `.msh` file without a complete volume mesh (`gmsh-result.md`). |

## Shared geometry and inferred mechanisms

- **Shared shape (Verified):** Every engine was asked to put **20 layers, 0.733 mm tall (1.83× the base height), onto the same 0.40 mm blunt trailing edge bounded by two sharp corners, with a 90° flat tip cap**, under unchanged `MeshGateEvaluator` v5. The trials therefore speak of this piece with these layers, and of no engine on another piece.
- **Common cause and per-engine mechanisms (Inferred):** Whether a single geometric cause accounts for all three outcomes is **Inferred**. Specifically, snappyHexMesh's layer-loss mechanism (discarding layers because of the tet-quality and non-orthogonality checks) is **Inferred**, cfMesh's wing-wide layer and buffer squeeze is **Inferred**, and the cause of Gmsh's HXT segment-facet intersection is **Inferred** (the input STL was not archived and the dry replay does not establish why G1 and G2 stopped).

## Owner ruling (Ruling 478)

Owner ruling (Findings batch 79, BQ-03; **Verified,** `ruling-478.txt`):

- **Choice (a) is ruled.** M4 closes as done once the reader of record confirms each word from its rows. No unstructured engine is qualified for foils that are not lofts. The words remain those of the protocol: **snappyHexMesh failed**, **cfMesh failed**, **Gmsh incomplete** (it crashed and gave no complete mesh).
- **Choices (b) and (c) are closed.** Changing layer counts or stack thickness (b) or enabling wall functions (c) would alter the gate or a product refusal; both stay closed.
- **Choice (d) is separate Owner-triggered work (P2).** A rounded trailing edge (0.20 mm radius — five times the 0.04 mm rounding in Decision 2 — with a tip fillet) is new work of its own outside M4. It starts when an import of foils that are not lofts is planned, or at once by a word of the human.

## The card

No mesher is qualified for this route. Three were tried on a 0.40 mm blunt trailing edge with the required wall layers. Two failed the checks. One stopped without a complete mesh.
