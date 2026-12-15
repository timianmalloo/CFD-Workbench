---
id: proof-fr084-angles
title: "FR-084: the 3D wing case away from 3 degrees"
type: proof-pack
status: active
owner: "@t5-cfd-validation"
phase: CLI and solver end-to-end wave 1 (Ruling 333), item 20
tags: [openfoam, 3d-wing, y-plus, mesh-gate, angle]
links:
  - { to: proof-fr077-speed-range, rel: depends-on }
  - { to: proof-fr086-grid-study, rel: relates-to }
review-by: "2027-03-15"
summary: >-
  The example wing at 8 degrees and 10 knots, and at 6 degrees and 25 knots, salt water at 15 C, through the product pipeline on
  mesh revision 4 with the full non-orthogonal correction. Each run's gate result, y+, Cl, Cd and label are measured.
---

# The 3D wing away from 3 degrees (FR-084)

**Result first.** At 8 degrees and 10 knots the example wing passes the mesh gate with y+ (p95 0.399, max 1.005) and is
Converged. The 6-degree, 25-knot run is in the queue; its column is filled when it ends.

| | Example, 8 deg, 10 kn | Example, 6 deg, 25 kn | Limit |
|---|---|---|---|
| Run | afe30d36 | pending | |
| Speed, m/s | 5.14444 | 12.861111 | |
| First layer | standard | standard | |
| Mesh gate | passed | | |
| y+ p95, by wall area | 0.399 | | 1 |
| y+ max | 1.005 (on the wing; tip corner 0.974) | | 2 |
| Non-orthogonality, degrees | 64.9 | | 70 |
| Skewness | 3.44 | | 4 |
| Cells | 4 826 688 | | |
| Stop iteration | 1138 | | 2000 |
| Cl, window mean | 0.578807 | | |
| Cd, window mean | 0.0294770 | | |
| Creep still to come, the run's own estimate: Cl, Cd | 1.7e-4, 5.2e-6 | | |
| Label | Converged: residuals <= 1.7e-06 · outputs complete · grid uncertainty not quantified (single mesh) | | |
| Time | 2 h 59 min (upper value: other tracks built and tested beside it) | | |

All values are read from the run records by `summary.py` and `y-plus.py` (`docs/proof/fr077-speed-range`); none is estimated.

## Why these two points

The backlog row asked for 8 knots at 8 degrees. The first run is **8 degrees at 10 knots** instead: the sweeps proposal
(`docs/proposals/solve-sweeps-and-optimization.md`) names it as the angle that holds about 90 kg on the example wing at 10 knots,
so it is a point a rider flies, and it is the proposal's first 3D check before any study leaves 3 degrees. 8 degrees at 8 knots
would lift about two thirds of that (Inferred: lift as speed squared) and is not a held point. At 10 knots y+ is lower than at 25 knots, so this run tests the
angle, not the wall layer. The second, **6 degrees at 25 knots**, is where the CFD lens expected y+ near 2 at the tip's corner.

At 8 degrees the whole wing lifts about 87 kg (Cl on the half-model reference area 0.054 m2, density 1026 kg/m3 for salt water at
15 C; Inferred from the run's Cl), as the proposal's fast estimate (87 kg) said.

## How to repeat it

`bash docs/proof/fr084-angles/run-cases.sh <out-dir> a8k10 a6k25` (about 2 h each on 16 ranks; run nothing heavy beside it), then
`py -3.15 docs/proof/fr084-angles/summary.py <out-dir>/a8k10 <out-dir>/a6k25`. A case that already has a result is not solved again.

## What this does not show

- **Other angles, speeds and wings.** Two points on one wing. The grid error at these angles is not measured (FR-086 studies 3 degrees).
- **Stall.** A steady run at one angle does not locate stall. The fully turbulent model (Spalart-Allmaras) does not predict
  laminar separation, which at 10 knots (Reynolds number about 5e5 on the 0.12 m reference chord) may matter.
- **Accuracy.** No experiment or other solver is compared.
