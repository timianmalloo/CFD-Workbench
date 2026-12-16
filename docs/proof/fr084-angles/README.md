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
  mesh revision 4 with the full non-orthogonal correction. Both pass the mesh gate with y+ and are Converged; at 6 degrees and
  25 knots y+ p95 is 0.945 of its limit of 1.
---

# The 3D wing away from 3 degrees (FR-084)

**Result first.** Both runs pass the mesh gate with y+ and are Converged. At 8 degrees and 10 knots y+ p95 is 0.399 and max
1.005. At 6 degrees and 25 knots p95 is 0.945 and max 1.771: inside the limits of 1 and 2, but with 5.5 % left on p95.

| | Example, 8 deg, 10 kn | Example, 6 deg, 25 kn | Limit |
|---|---|---|---|
| Run | afe30d36 | e272b6f4 | |
| Speed, m/s | 5.14444 | 12.861111 | |
| First layer | standard | standard | |
| Mesh gate | passed | passed | |
| y+ p95, by wall area | 0.399 | 0.945 | 1 |
| y+ max | 1.005 (on the wing; tip corner 0.974) | 1.771 (on the wing; tip corner 1.717) | 2 |
| Non-orthogonality, degrees | 64.9 | 64.9 | 70 |
| Skewness | 3.44 | 3.44 | 4 |
| Cells | 4 826 688 | 4 826 688 | |
| Stop iteration | 1138 | 1070 | 2000 |
| Cl, window mean | 0.578807 | 0.430010 | |
| Cd, window mean | 0.0294770 | 0.0197827 | |
| Creep still to come, the run's own estimate: Cl, Cd | 1.7e-4, 5.2e-6 | 2.1e-4, 4.2e-6 | |
| Label | Converged: residuals <= 1.7e-06 · outputs complete · grid uncertainty not quantified (single mesh) | Converged: residuals <= 1.7e-06 · outputs complete · grid uncertainty not quantified (single mesh) | |
| Time | 2 h 59 min | 2 h 15 min | |

Both times are upper values: other tracks built and tested beside the solves.

**What the angle does to y+ at 25 knots.** Against the same wing at 3 degrees and 25 knots (run e79d04ea, FR-077: p95 0.903, max
1.675), 6 degrees raises p95 by 4.7 % and max by 5.7 %. The CFD lens expected y+ near 2 at the tip's corner (Inferred); measured, the
corner reads 1.717 and the highest y+ is on the wing, not the corner. So the gate holds at 6 degrees and 25 knots, but the margin on
p95 is thin: a higher angle, a faster speed on the standard cell, or warmer water (FR-082) can take p95 over 1.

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
