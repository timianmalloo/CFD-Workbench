---
id: proof-fr057-structured-wing
title: "FR-057: the 3D wing case through local OpenFOAM on the structured mesh"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6 (Ruling 327 D2)
tags: [w6, openfoam, wsl2, 3d-wing, mesh-gate, y-plus, structured-mesh]
links:
  - { to: proof-w6a-valid-case-receipts, rel: depends-on }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: implements }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-11"
summary: >-
  One 3D half-wing case of the example design (4.8 M hexahedral cells) ran through the product pipeline: run 78ea94dc
  passed the unchanged R1-R5 gate and the y+ limits (area-weighted p95 0.513, max 1.478), stopped on the product's own
  rule at iteration 521 and carries the Converged label. Cl 0.1902, Cd 0.01342, single mesh: no grid study, so no
  accuracy claim.
---

# FR-057: the 3D wing case

**Result first.** Run `78ea94dc-bc04-4899-b40b-260523880be8` (2026-12-11) is the 3D half wing of the example design. It ran
through the product pipeline (`cfd-run run example --mesher structured`), passed the mesh gate with y+ judged after the
solve, met the residual criterion, and carries this label:

> Converged: residuals <= 7.8e-06 · outputs complete · grid uncertainty not quantified (single mesh)

Ruling 327 D2 asked for one 3D wing case that passes the unchanged gate and solves to its criterion. This is that case.

## Reproduce

`bash docs/proof/fr057-structured-wing/run-structured-case.sh <output-dir>` (about 80 min on 16 ranks; Release CLI build,
distro `cfdw-openfoam2512-arm64`). The case stays in the output folder and is never committed.

## Measured

| Quantity | Value | Limit |
|---|---|---|
| Cells, wing faces | 4 828 552, 38 899 | |
| Non-orthogonality max | 68.12 deg | 70 |
| Skewness max | 3.77 | 4 |
| Wing faces with 10+, 20+ layers | 100 %, 99.7 % | 100 %, 95 % |
| Layer expansion p95 | 1.1925 | 1.2 |
| y+ p95 (by wall area) | 0.513 | 1 |
| y+ max | 1.478, at the tip edge by the leading edge | 2 |
| Stop | iteration 521 of 2000, by the stop rule | |
| Cl, window mean and half-band | 0.19016, 0.00074 | 0.001 |
| Cd, window mean and half-band | 0.013420, 0.000027 | 0.0002 |
| Solve time | 79 min, 16 ranks | |

checkMesh reports two failed checks, small determinant and concave cells. Ruling 315 makes both report-only.

## How the runs got here

| Run | Mesh | Outcome |
|---|---|---|
| 29e6393f | e0922959 | stopped on residuals at 453 with Cl still rising (FR-066) |
| 4a45403d | e0922959 | criterion met at 521; y+ max 2.064 on the wing's last 20 um strip by the leading edge (FR-068) |
| 47d0be24 (stopped by hand at 660) | first tip-edge layer | y+ max 1.478; the pressure residual stalled at 4e-5, because the ease moved the outer grid |
| 78ea94dc | tip-edge layer, outer grid fixed | passed |

The y+ p95 was read as the max until FR-069. The design defines it by wall area, so the gate is now as written; it was
stricter than its ruling before. On this run the choice decides nothing about the 2.0 limit on the max, which is unchanged.

The 2D section case shares the emitter and the harvester, so it was run again: run cc575a3b reproduces run 8fd96f04 digit for
digit (Cl 0.3208100, Cd 0.01232114, stop at iteration 1614, y+ max 0.924). Only its p95 changed, from the max to 0.500 by area.

## What this does not show

- **No accuracy.** There is no grid study, so Cl and Cd carry no error bar and are not "grid-converged", "verified" or
  "validated". The half-bands are iterative scatter only.
- **Cl has not flattened.** It still rises slowly through the window (0.18917 to 0.19065), and reached 0.19082 at iteration
  660 of run 47d0be24. The run meets the criterion; it
  is not at a fixed point.
- **The tip edge is not resolved.** Shear at a sharp edge is singular, so a finer tip spacing raises y+ there. y+ within its
  limit says nothing about the tip vortex, tip loading or induced drag (FR-064).
- **The far field biases Cl** by an unmeasured amount at 12 chords (FR-063).
- **Agreement with run 4a45403d is not grid convergence.** Cl at iteration 521 is the same to four digits (0.1907); the two
  meshes differ only near the tip.
- **One operating point.** y+ at a higher speed or angle is unknown.
- The 2D case's agreement with XFOIL does not support the 3D result.
- The tip is flat and open, the tip of record (Rulings 93 and 95).
