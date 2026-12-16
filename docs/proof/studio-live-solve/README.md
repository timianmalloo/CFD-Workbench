---
id: proof-studio-live-solve
title: "Studio console /solve on the product runs root: live proofs"
type: proof-pack
status: active
owner: "@t5-cfd-validation"
phase: CLI and solver end-to-end wave 1 (Rulings 338, 345), the console's live proofs
tags: [openfoam, 3d-wing, studio, console, live-proof, runs-root]
links:
  - { to: proof-fr082-warm-water, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: relates-to }
review-by: "2027-03-15"
summary: >-
  The Studio console's /solve confirm, run live on main 09dfa318 under the product runs root (%LOCALAPPDATA%\CFD Workbench\cfd-runs,
  which holds a space). One point at 18 knots and 3 degrees in salt water at 15 C passes the mesh gate with y+, is Converged, writes
  its flow sample and its result bundle, and the console prints its outcome. FR-112's fix holds on the product route.
---

# Studio console /solve on the product runs root

**Result first.** On main 09dfa318, `studio cmd example --exec "/solve confirm --points 18kn@3deg"` ran the example wing at 18 knots
and 3 degrees under the product runs root, whose path holds a space. The run passes the mesh gate with y+ (p95 0.666, max
1.357), is Converged, and writes its flow sample and its result bundle. The console prints "Solve ended: 1 of 1 point converged."
FR-112 (a run under the product root failed at checkMesh) is fixed on this route: the same command failed in 15 s on 6b815ba6.

## Step 1: one point, 18 knots (run 124e7361)

The console's own output (`--json`):

| Field | Value |
|---|---|
| Assumed line | "Assumed because it was not stated: salt water at 15 C; depth unknown." |
| Point | "Point 1 of 1: 18 kn at 3.0 deg", run 124e7361, state Completed |
| Label | "Converged: residuals <= 3.9e-06 · outputs complete · grid uncertainty not quantified (single mesh)" |
| Receipt | "Solve ended: 1 of 1 point converged." |
| Flow bundle | `%LOCALAPPDATA%\CFD Workbench\cfd-runs\20261216T074824Z-5a3a678e\runs\817525b3...\flow\flow-c864ba8ba052d1ee36a66562.cfdflow.json`, 669 607 bytes |
| Retention note | none (nothing trimmed) |

The run record, from the saved project:

| | Value | Limit |
|---|---|---|
| Speed, angle, water | 9.259992 m/s (18 knots), 3 degrees, salt water at 15 C (nu 1.1892e-6 m2/s) | |
| Mesh gate | passed, no failures | |
| y+ p95, by wall area | 0.666 | 1 |
| y+ max | 1.357 | 2 |
| Non-orthogonality, skewness | 64.9, 3.44 | 70, 4 |
| Cells, ranks | 4 826 688, 16 | |
| Stop iteration | 901 | 2000 |
| Cl, Cd, window means | 0.191803, 0.0128789 | |
| Creep still to come: Cl, Cd | 7.6e-4, 1.7e-5 | |
| Flow sample | `postProcessing/flowField/901`: `near_U.xy` (20.5 MB) and `tip_U.xy` (21.2 MB); the bundle cites "near, tip" | |
| Time | 2 h 11 min in all, 23:48 to 01:59 PST: mesh and checks 4 min, solve to 01:46, reconstruction to 01:48, then the flow sample (about 11 min) and the bundle. The record's own wall time is 1 h 59 min. Upper values (see below). | |
| Run folder | 3.9 GB | |

The bundle's own Cl and Cd (0.191827, 0.0128814) are from the last iteration's fields, not the 200-iteration window means of the
record; they differ by 2.4e-5 and 2.5e-6.

**Co-load and Ruling 345 item 6.** From 00:08:47 to about 00:12:40 PST, another track's check ran a structured mesh, checkMesh
and decomposePar in the same distro by mistake; it stopped only its own processes, and the run kept its 16 ranks (the
coordinator's check). Other tracks ran their harnesses beside the solve throughout. So every time here is an upper value.
By the solver's own clock (`log.mpirun`), the window covers iterations 51 to 61 of 901. Those iterations took 21 to 30 s each;
the 25 before took 16 to 24 s, and the 25 after 20 to 24 s except iterations 75 to 78 (34 to 41 s, other work again). **The convergence record shows no disturbance there**: for Cl, Cd and every initial
residual, the largest second difference inside the window is smaller than in the 25 iterations before it, so there is no spike or
step. The values are still settling from the start, so the second differences shrink through the window. Read by
`record.py` (below). The numbers of a solve do not depend on how fast it runs, so co-load can change only its time (Inferred:
the other track used its own case folder).

## How to repeat it

From a checkout of main built Release (09dfa318 or later), in Git bash at its root:
`CFDW_LEASE_DIR=<lease folder> bash <this folder>/run-console.sh <out-dir> 18kn@3deg` (about 2 h 10 min). Then
`py -3.15 <this folder>/record.py <out-dir>/project.cfdw.json <case folder> <window start> <window end>` reads the record and
checks a co-load window. The case stays under the product runs root, where retention may later trim its fields; its record,
logs and bundle are kept (Ruling 333 D6).

## What this does not show

- **The Studio window.** This is the console path. The window's own live check (`StudioSolve_LiveWing_StopThenConverge`,
  `CFDW_LIVE_WSL_STUDIO=1`) runs one point in a folder of its own, never the user's runs root (Ruling 335).
- **Accuracy.** One point, one mesh; no grid error and no reference.
