---
id: proof-fr077-speed-range
title: "FR-077: the 3D wing case from 6 to 30 knots"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6, OpenFOAM work before and after the Studio v2 merge
tags: [w6, openfoam, 3d-wing, y-plus, mesh-gate, speed-range]
links:
  - { to: proof-fr057-structured-wing, rel: depends-on }
  - { to: proof-w6f-wing-from-product, rel: relates-to }
review-by: "2027-03-14"
summary: >-
  The example wing at 6, 8 and 25 knots, 7 m/s and 30 knots, and a tapered swept wing at 25 and 30 knots, each pass the mesh gate
  with y+ and are Converged on mesh revision 4 with the full non-orthogonal correction. Above 25 knots the first cell is thinner. The
  old, capped correction stalled the tapered wing's pressure and read Cd 0.8 to 1.1 % higher, so FR-074's grid uncertainty for Cd does
  not carry over. 3 degrees, salt water at 15 C, no grid error, no independent reference.
---

# The 3D wing from 6 to 30 knots

**Result first.** On 2026-12-14 seven wing cases ran through the product pipeline at 3 degrees in salt water at 15 C. All seven
passed the mesh gate with y+ and are Converged. One mesh serves 6 to 25 knots; above 25 knots the first cell is thinner.

| | Example, 6 kn | Example, 8 kn | Example, 7 m/s | Example, 25 kn | Example, 30 kn | Tapered, 25 kn | Tapered, 30 kn | Limit |
|---|---|---|---|---|---|---|---|---|
| Run | 8378bf14 | 3e03fdde | 5de4c923 | e79d04ea | 8c31ebd5 | 44bd2d67 | 5da10f9f | |
| Speed, m/s | 3.087 | 4.116 | 7.0 | 12.861 | 15.433 | 12.861 | 15.433 | |
| First layer | standard | standard | standard | standard | thin | standard | thin | |
| y+ p95, by wall area | 0.250 | 0.319 | 0.513 | 0.903 | 0.954 | 0.884 | 0.934 | 1 |
| y+ max | 0.649 | 0.788 | 1.130 | 1.675 | 1.819 | 1.831 | 1.889 | 2 |
| Non-orthogonality, degrees | 64.9 | 64.9 | 64.9 | 64.9 | 66.3 | 64.8 | 66.7 | 70 |
| Skewness | 3.44 | 3.44 | 3.44 | 3.44 | 3.65 | 3.68 | 3.89 | 4 |
| Cells | 4 826 688 | 4 826 688 | 4 826 688 | 4 826 688 | 5 690 234 | 5 251 568 | 6 085 165 | |
| Stop iteration | 987 | 931 | 901 | 905 | 936 | 937 | 973 | 2000 |
| Cl, window mean | 0.188683 | 0.189497 | 0.191044 | 0.192583 | 0.193015 | 0.185443 | 0.185792 | |
| Cd, window mean | 0.0149338 | 0.0143293 | 0.0133458 | 0.0123689 | 0.0120744 | 0.0122735 | 0.0119863 | |
| Creep still to come, the run's own estimate: Cl, Cd | 1.7e-4, 2.9e-5 | 4.3e-4, 2.3e-5 | 7.4e-4, 1.8e-5 | 7.3e-4, 1.7e-5 | 5.4e-4, 1.7e-5 | 5.2e-4, 1.2e-5 | 3.8e-4, 1.1e-5 | |
| Time | 1 h 40 min | 1 h 41 min | 1 h 39 min | 1 h 36 min | 2 h 6 min | 1 h 55 min | 2 h 31 min | |
| Run folder | 3.8 GB | | | | 4.5 GB | | 4.8 GB | |

The tapered wing is `tapered.foil`: chord 200 mm at the root and 100 mm at the tip, 60 mm of sweep, 12 % thick, flat tip. The two
30-knot runs shared the machine with builds and checks for part of their time, so their times are upper values.

## What changed

- **The mesh (revision 4).** The first cell thins further at the tip's leading-edge corner, where y+ peaks. At 7 m/s the max fell from
  1.479 to 1.130. The lengths now follow the wing's chords: they were fixed for the example's 120 mm chord, and a tapered wing failed the gate.
- **The non-orthogonal correction (emitter revision 3).** On the structured wing `limited corrected 0.5` became `corrected`.
- **A thinner first cell above 25 knots.** The standard first-cell centre is 1.4 um. When speed over viscosity exceeds 1.103e7 per metre
  (25 knots in salt water at 15 C, and 2 % so a rounded 25 stays below), it is 1.25 um, and the wall and far-tip lengths shorten with it
  to stay under the aspect limit (`StructuredWingMesh.FirstLayerHeightFor`). The measured median first-layer height fell by 11 %, from
  2.80 to 2.50 um. On the standard cell the 25-knot p95 of 0.903 would grow to about 1.07 at 30 knots (Inferred: y+ grows as speed over
  viscosity to the power 0.93, fitted to the runs at 7 and 12.86 m/s). The thin cell is not used everywhere because more wings fail the
  mesh limits on it: 23 of 32 random wings pass, against 28 on the standard cell (mesh-only survey of 2026-12-14, recorded in
  `FirstLayerHeightFor`'s comment; FR-083).

A Cd curve across about 25.5 knots therefore crosses a change of mesh. Nothing in the app joins points across it into one curve yet.

## Why the correction changed

With the cap, the tapered wing passed the gate and did not converge. Its pressure residual held near 1.4e-4 from iteration 200 to the
limit of 2000 (run 76b94d00), and the app did not label it Converged. The same mesh without the cap:

| Pressure residual at iteration | 200 | 500 | End |
|---|---|---|---|
| Capped | 1.5e-4 | 1.4e-4 | 1.4e-4 (2000) |
| Full | 5.2e-5 | 1.3e-6 | 4.1e-7 (937) |

The two cases differ only in the two scheme lines. The cap limits the correction by a ratio of gradients, so it depends on the
solution. The residual sat in the large outer cells beside the wing, which lean 15 to 21 degrees on this wing and 5 to 9 on the example. That
last point was read from run 76b94d00's fields and the example's mesh with a scratch script that is not kept here.

The cap did not stall the example wing, but it moved its drag as well:

| Cd, window mean | Capped | Full | Change |
|---|---|---|---|
| Example, 8 kn | 0.0144451 | 0.0143293 | -0.80 % |
| Example, 7 m/s | 0.0134598 | 0.0133458 | -0.85 % |
| Example, 25 kn | 0.0124816 | 0.0123689 | -0.90 % |
| Tapered, 25 kn | 0.0124045 (not converged) | 0.0122735 | -1.06 % (-1.00 % at equal iterations) |

Cl rose by 0.03 to 0.08 %. At 7 m/s mesh revision 3 and 4 agree under the cap to 2e-6 in Cl and 2e-7 in Cd over the same iterations, so
the change in Cd is the correction's and not the mesh's.

**FR-074's grid uncertainty does not carry over.** Its Cd +/- 3.7 % (7.9 % at first order) belongs to the capped correction. The change here,
0.85 %, is twice that study's step from its medium to its fine mesh (0.40 %), so its trend may hold some of the cap's error. The study has not
been repeated (FR-086). The app attaches no grid uncertainty to a wing run, so nothing it shows is affected.

## How to repeat it

`bash docs/proof/fr077-speed-range/run-speeds.sh`, about twelve hours; name the cases to run fewer (`sp25 tap25 sp08 sp07 sp30 tap30 sp06`).
Run nothing heavy beside it. `y-plus.py <run folder>` reads y+ by wall area and by region.

## What this does not show

- **Angle and water.** 3 degrees and 15 C only, and higher angles are not tried (FR-084). Water enters through speed over viscosity, so
  warmer water at a lower speed takes the thin cell. By the same power law (Inferred) p95 reaches 1 near 1.37e7 per metre: about 31.5 knots
  at 15 C, 28 knots at 20 C and 25 knots at 25 C. So salt water at 25 C and 25 knots sits on the limit, and 30 knots passes only in cool
  water (FR-082).
- **Other wings.** Two wings were solved. In the mesh-only surveys 28 of 32 random flat-tip wings pass on the standard cell and 23 on the thin
  one, and wings outside the surveyed range can fail (FR-083).
- **Low speed physics.** At 6 knots the root chord's Reynolds number is about 3.1e5. The case is fully turbulent (Spalart-Allmaras), and at
  that Reynolds number much of a real wing's boundary layer is laminar, so the 6-knot drag carries a model error that is not measured.
- **Cavitation.** The case leaves it out. A shallow wing near 30 knots can cavitate; the app's own note says so (COPY-1061).
- **The Run button.** These runs used the command line, which shares the pipeline. The button was proven at 7 m/s on the older mesh and the capped
  correction (`docs/proof/w6f-wing-from-product`). Studio's `/solve` was proven at 30 knots on the example wing instead: run f1014ab6 stopped one
  run mid-solve and left no solver process, then completed a second, Converged, with y+ p95 0.954 and max 1.819, 1 h 53 min with nothing beside it.
  Its Cl and Cd differ from run 8c31ebd5's by 2.3e-7 and 7.0e-8; its flow was shown while it solved, and the slowest UI turn was 79 ms
  (`StudioSolve_LiveWing_StopThenConverge`, with `CFDW_LIVE_WSL_STUDIO=1`).
- **Steeper cells.** The full correction was tried to 66.7 degrees. The gate allows 70.
- **Accuracy.** No experiment or other solver is compared, and full correction being the consistent scheme does not prove its Cd is closer.
