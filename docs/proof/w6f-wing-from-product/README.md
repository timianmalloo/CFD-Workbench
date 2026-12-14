---
id: proof-w6f-wing-from-product
title: "The Run area runs the 3D wing: live cancel and live run to Converged"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6, OpenFOAM work before the Studio v2 merge
tags: [w6, openfoam, 3d-wing, desktop, cancel]
links:
  - { to: proof-w6d-run-from-product, rel: depends-on }
  - { to: proof-fr057-structured-wing, rel: depends-on }
review-by: "2027-03-13"
summary: >-
  The Run area's real Run button ran the 3D half wing on the structured mesh. Cancel during the 16-process solve left no solver
  process after 2.8 s. A second run passed the mesh gate with y+ and is Converged: window mean Cl 0.190895 and Cd 0.01346005,
  within 7.2e-5 and 1.2e-5 of the same mesh solved much further. One mesh, one speed, no independent reference.
---

# The 3D wing from the Run area

**Result first.** On 2026-12-13 the Run area's real **Run** button, with the product's own factory, ran the example wing's 3D case at
7 m/s and 3 degrees in salt water at 15 C, in the distro `cfdw-openfoam2512-arm64`. Both parts passed.

1. **Cancel.** With 16 solver processes running, Cancel left none. The app recorded a Cancelled run after 2.6 s, and a count taken
   outside the app's own scan found 0 processes at 2.8 s (limit 5 s).
2. **A full run.** Run `2c242f1a` completed, passed the mesh gate with y+, and stopped on the product's own rule at iteration 903 of at
   most 2000.

| | Run 2c242f1a | Limit, fixed before the run ended |
|---|---|---|
| Cl, window mean | 0.190895 | within 2e-4 of 0.190967: off by 7.2e-5 |
| Cd, window mean | 0.01346005 | within 3e-5 of 0.0134723: off by 1.2e-5 |
| The run's own estimate of the drift left, Cl and Cd | 7.05e-4 and 1.84e-5 | at least the distance above: yes |
| y+ max | 1.479 | 2 |
| Cells | 4,826,688 | |
| Time from click to record | 1 h 40 min | |
| Longest pause of the window's thread | 60 ms | |
| Label | Converged, grid uncertainty not quantified (single mesh) | |

The reference values are run `804cfd8e`'s: the same mesh, solved much further for the grid study
(`docs/proof/fr057-structured-wing`). The limits come from the CFD lens's review. They say that the app stops a run where the
longer run says it should. They do not say the numbers match a real wing.

## How to repeat it

`bash docs/proof/w6f-wing-from-product/run-live.sh`. It copies the built tests first, so building during the run is safe, and takes
about 1 h 45 min. Run nothing heavy beside it.

## What this does not show

- **The checks inside the test ran with older, wider limits.** The program was copied before the review set the limits in the table, and
  it accepted 1 %. The table compares the printed values with the new limits by hand. The committed check held the new limits until FR-077
  changed the case. It now compares with the command line's run of the current case at the same limits, and has not been run live since.
- **The case has changed since.** FR-077 changed the mesh (revision 4) and the non-orthogonal correction (emitter revision 3), which lowers
  this case's Cd by 0.85 %. The numbers above belong to the older case.
- **One speed and angle.** This run's mesh was good to about 9 m/s. The current case is checked from 8 to 25 knots
  (`docs/proof/fr077-speed-range`), by the command line and not from the Run button.
- **One tip shape.** The mesher takes only a flat tip; any other is refused by name (FR-078).
- **Disk.** This run's folder holds 3.8 GB, and nothing cleans old ones yet (FR-080).
- **No independent reference** for the 3D wing exists, and no grid uncertainty is attached to a single run.
