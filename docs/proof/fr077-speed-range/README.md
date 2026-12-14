---
id: proof-fr077-speed-range
title: "FR-077: the 3D wing case from 8 to 25 knots"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6, OpenFOAM work before the Studio v2 merge
tags: [w6, openfoam, 3d-wing, y-plus, mesh-gate, speed-range]
links:
  - { to: proof-fr057-structured-wing, rel: depends-on }
  - { to: proof-w6f-wing-from-product, rel: relates-to }
review-by: "2027-03-14"
summary: >-
  The example wing at 8 knots, 7 m/s and 25 knots, and a tapered swept wing at 25 knots, each pass the mesh gate with y+ and
  are Converged on mesh revision 4 with the full non-orthogonal correction. The old, capped correction stalled the tapered wing's
  pressure and read Cd 0.8 to 1.1 % higher, so FR-074's grid uncertainty for Cd does not carry over. 3 degrees, salt water at 15 C, no
  grid error, no independent reference.
---

# The 3D wing from 8 to 25 knots

**Result first.** On 2026-12-14 four wing cases ran through the product pipeline at 3 degrees in salt water at 15 C. All four
passed the mesh gate with y+ and are Converged. One mesh serves the whole speed range.

| | Example, 8 kn | Example, 7 m/s | Example, 25 kn | Tapered, 25 kn | Limit |
|---|---|---|---|---|---|
| Run | 3e03fdde | 5de4c923 | e79d04ea | 44bd2d67 | |
| Speed, m/s | 4.116 | 7.0 | 12.861 | 12.861 | |
| y+ p95, by wall area | 0.319 | 0.513 | 0.903 | 0.884 | 1 |
| y+ max | 0.788 | 1.130 | 1.675 | 1.831 | 2 |
| Non-orthogonality, degrees | 64.9 | 64.9 | 64.9 | 64.8 | 70 |
| Skewness | 3.44 | 3.44 | 3.44 | 3.68 | 4 |
| Cells | 4 826 688 | 4 826 688 | 4 826 688 | 5 251 568 | |
| Stop iteration | 931 | 901 | 905 | 937 | 2000 |
| Cl, window mean | 0.189497 | 0.191044 | 0.192583 | 0.185443 | |
| Cd, window mean | 0.0143293 | 0.0133458 | 0.0123689 | 0.0122735 | |
| Creep still to come, the run's own estimate: Cl, Cd | 4.3e-4, 2.3e-5 | 7.4e-4, 1.8e-5 | 7.3e-4, 1.7e-5 | 5.2e-4, 1.2e-5 | |
| Time | 1 h 41 min | 1 h 39 min | 1 h 36 min | 1 h 55 min | |

The tapered wing is `tapered.foil`: chord 200 mm at the root and 100 mm at the tip, 60 mm of sweep, 12 % thick, flat tip.

## What changed

- **The mesh (revision 4).** The first cell thins further at the tip's leading-edge corner, where y+ peaks. At 7 m/s the max fell from
  1.479 to 1.130. The lengths now follow the wing's chords: they were fixed for the example's 120 mm chord, and a tapered wing failed the gate.
- **The non-orthogonal correction (emitter revision 3).** On the structured wing `limited corrected 0.5` became `corrected`.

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

`bash docs/proof/fr077-speed-range/run-speeds.sh`, about seven hours; name one case (`sp25 tap25 sp08 sp07`) to run it alone. Run nothing
heavy beside it. `y-plus.py <run folder>` reads y+ by wall area and by region.

## What this does not show

- **Angle and water.** 3 degrees and 15 C only. Warmer water raises y+ p95 past 1 near 25 knots (FR-082), and higher angles are not tried (FR-084).
- **Other wings.** One other wing was solved. In a mesh-only survey 28 of 32 random flat-tip wings pass the mesh limits, and wings outside the surveyed
  range can fail (FR-083).
- **The Run button.** These runs used the command line, which shares the pipeline. The button was proven at 7 m/s on the older mesh and the capped
  correction (`docs/proof/w6f-wing-from-product`).
- **Steeper cells.** The full correction was tried to 64.9 degrees. The gate allows 70.
- **Accuracy.** No experiment or other solver is compared, and full correction being the consistent scheme does not prove its Cd is closer.
