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
  rule at iteration 521 and carries the Converged label. Cl 0.1902, Cd 0.01342. Three sensitivity runs (far field, tip-edge
  spacing, the core beyond the tip) each moved Cl, Cd and the outer 5 % span load by under 0.5 % (FR-063, FR-064). A
  three-level grid study (FR-074) gives Cd 0.0133140 on 11.6 M cells with a grid uncertainty of +/- 3.7 % assuming
  second-order convergence, 7.9 % if first order governs; Cl's is not quantified (the three grids lie within 0.052 %, a
  spread, not an uncertainty). That study used the capped correction and mesh revision 3, not the current case (FR-086).
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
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

## Sensitivity runs (FR-063, FR-064)

Each run changes one region of the mesh and keeps the rest; all four passed the gate with y+ and carry the Converged label.

| Run | Change | Cells | Cl (window mean) | Cd (window mean) | Outer 5 % span: lift, drag | y+ max |
|---|---|---|---|---|---|---|
| 78ea94dc | baseline | 4 828 552 | 0.19016 | 0.013420 | 0.003228, 0.000839 | 1.478 |
| d31dd9d8 | far field 24 chords, 20 outer cells | 4 956 588 | 0.19004 (-0.06 %) | 0.013424 (+0.03 %) | -0.06 %, -0.02 % | 1.478 |
| f65e6d70 | tip station spacing 10 um (was 20) | 4 868 892 | 0.19017 (+0.01 %) | 0.013420 (0.00 %) | 0.00 %, -0.04 % | 1.592 |
| be3f381f | 22 core cells, beyond-tip first cell step / 65, steps up to 0.1 m | 5 039 134 | 0.19018 (+0.01 %) | 0.013425 (+0.04 %) | +0.16 %, +0.44 % | 1.565 |

The backlog's criterion, within 1 %, holds for every row. The CFD lens compared the runs at equal iterations (518): far
field Cl -0.059 %, Cd +0.016 %; tip spacing Cl +0.002 %; core Cl +0.005 %, Cd +0.033 %, as the window means show. The
far-field gap was still widening (-0.039 % at 318, -0.052 % at 418), about -0.07 % extrapolated to a fixed point.

- **Far field.** The mesh is a C, so 24 chords moves the boundary upstream as well as above and below. The outer cells went
  from 18 to 20 so their growth stays near 1.36: with 18 the far-field run would also have coarsened the outer grid.
- **Core.** The backlog named 24 core cells; that mesh fails the gate (non-orthogonality 72.1, aspect ratio 2377, beyond
  the tip). 22 cells with a thinner first cell and smaller steps past the tip passes (69.87, weight 0.0506) and grows
  1.22-1.36 per cell against 1.35-1.58. The run changes the region beyond the tip as a whole, not the cell count alone.
- **Span loads** come from face samples of p and the wall shear (`strip-loads.sh`, then `strip-loads.py`), cut at the exact
  span position. Their sums reproduce the solver's Cl and Cd to eight digits on every run. The outer 1 % of the span moved
  up to 1.7 % (core run); it holds 0.4 % of the lift and spans a few strips, so part of that is where the cells sit. FR-064
  is judged on eta >= 0.95.

Reproduce one with `CFDW_STUDY="<options>" bash docs/proof/fr057-structured-wing/run-structured-case.sh <output-dir>`, the
options as `cfd-run run --help` lists them (`--vertical-chords 24 --far-cells 20`, `--tip-spacing 1e-5`, `--core-cells 22
--beyond-tip-aspect 65 --beyond-tip-step 0.1`). Each option is part of the mesh hash.

## Grid study (FR-074)

Three meshes refined as a whole (`--refine r`: nominally every spacing divided by r, every count multiplied by it), each
solved through the product pipeline until the half-bands of Cl and Cd over 200 iterations were within 3e-6 and 6e-7. Every level
passes the gate with y+ and is Converged.

**Cd on the finest mesh is 0.0133140 with a grid uncertainty of +/- 3.7 %, assuming second-order convergence (7.9 % if first
order governs). Cl is 0.191066; its grid uncertainty is not quantified. The three grids' Cl lie within 0.052 %, a spread, not an
uncertainty.** Neither number is a validation against an experiment.

**Scope.** The study used mesh revision 3 and emitter revision 2, whose non-orthogonal correction was capped
(`limited corrected 0.5`), at 7 m/s. The product now solves this case with mesh revision 4 and the full correction, which
lowers its Cd by 0.85 % at equal iterations (`docs/proof/fr077-speed-range`). Do not attach this uncertainty to a current run; the study
has not been repeated (FR-086).

| | Coarse, r = 1 | Medium, r = 1.15 | Fine, r = 1.3225 |
|---|---|---|---|
| Run | 804cfd8e | 20faa3ff | 37750b66 |
| Cells | 4 826 688 | 7 545 598 | 11 586 863 |
| Stop iteration | 1940 | 2333 | 2771 |
| Cl, window mean | 0.190967 | 0.191034 | 0.191066 |
| Cd, window mean | 0.0134723 | 0.0133681 | 0.0133140 |
| Estimated creep still to come: Cl, Cd | 5.9e-6, 1.6e-6 | 6.5e-6, 2.0e-6 | 1.0e-5, 2.5e-6 |
| y+ p95, max | 0.513, 1.479 | 0.447, 1.374 | 0.388, 1.289 |
| Non-orthogonality, skewness | 67.6, 3.76 | 64.8, 3.54 | 66.1, 3.66 |
| Outer 5 % span: lift, drag (diagnostic) | 0.003236, 0.000846 | 0.003239, 0.000844 | 0.003242, 0.000844 |

`gci.py` takes the observed order from Celik et al. (2008), adds a cap and a safety factor of our own, and refuses a
result it cannot support:

- **Cd.** It falls 0.77 % from coarse to medium and 0.40 % from medium to fine. The observed order is 4.2, above
  any formal order here, so the script does not credit it: it uses order 2 and a safety factor of 3 in place of 1.25.
  Momentum is nominally second order; turbulence advection is first order (`div(phi,nuTilda)` is upwind), so the formal order
  is mixed. Order 1 with the same factor gives 7.9 %. The asymptotic check gives 1.38 where 1 is expected, so the grids are
  not shown to be in the asymptotic range. The cap and the factor are ours, wider than Celik's result, which sets no cap.
- **Creep in Cd** is an estimate that read up to 2.5 times low at earlier stops (FR-075). Taken 2.5 times larger, with the
  worst signs on the fine and medium levels, it would move the 3.7 % to between 2.9 and 4.5 %.
- **Cl.** The medium-fine difference is 3.2e-5. The fine run's creep still to come is 1.0e-5, above the tenth of that
  difference the script allows, so part of the difference may be iteration, not grid. Tighter caps on all three levels
  would settle it, at very roughly 18 hours of solving; the user chose on 2026-12-12 not to spend them.

Earlier passes at caps of 1e-4/2e-5 were labelled Converged, and their Cl then moved by as much as or more than the grids
differ: 1.5e-4 on the medium level, 5.4e-5 on the fine one (FR-075). The baseline run
78ea94dc above stopped at looser caps still (1e-3/2e-4): its Cl of 0.19016 is 0.4 % under the coarse level's, on a near-identical
mesh (revision 2 against 3).

The fine level was solved twice from the same mesh and settings (the first run met its stop rule at 2787 and was then cut
off by the solve's time limit, since raised). The window means differ by 1.8e-6 in Cl and 9e-8 in Cd: parallel round-off and the
stop point, small beside the grid differences.

**Limits of the study.**

- The refinement ratios are 1.154 and 1.161 from the cell counts; Celik recommends above 1.3. r = 1.69 fails the gate, so
  there is no wider or fourth level.
- The refinement is not exactly uniform: whole-number counts round (far-field cells 18/21/24, cap fine layers 14/16/19), the
  core cell count and the step past the tip follow the first layer, and the outline of
  the cap mesh's inner block is fixed by the tip chord. This is minor for the whole wing (Inferred) and material for the tip
  band, which is why its rows are a diagnostic only.
- y+ exceeds 1 locally on every level (max 1.479, 1.374 and 1.289, at the tip edge on the coarse one); its p95 does not.
- The uncertainty covers the grid only: not the turbulence model, the far field, or the operating point.

Reproduce a level with `CFDW_STUDY="--refine <r> --cl-band 3e-6 --cd-band 6e-7 --max-iterations 4000" bash
docs/proof/fr057-structured-wing/run-structured-case.sh <dir>` (2 to 9 h), then `strip-loads.sh <dir> > <dir>.strip.txt`, then
`gci.py <fine> <medium> <coarse>`. It exits 1 here, because Cl is not quantified. These runs used the stop rule before
FR-075, a tolerance of half the band; it is now 0.025 of it, so bands twenty times wider (`--cl-band 6e-5 --cd-band 1.2e-5`)
stop at the same tolerance.

## How the runs got here

| Run | Mesh | Outcome |
|---|---|---|
| 29e6393f | e0922959 | stopped on residuals at 453 with Cl still rising (FR-066) |
| 4a45403d | e0922959 | criterion met at 521; y+ max 2.064 on the wing's last 20 um strip by the leading edge (FR-068) |
| 47d0be24 (stopped by hand at 660) | first tip-edge layer | y+ max 1.478; the pressure residual stalled at 4e-5, put down then to the ease moving the outer grid. The capped correction is a rival cause since FR-077; not settled |
| 78ea94dc | tip-edge layer, outer grid fixed | passed |

The y+ p95 was read as the max until FR-069. The design defines it by wall area, so the gate is now as written; it was
stricter than its ruling before. On this run the choice decides nothing about the 2.0 limit on the max, which is unchanged.

The 2D section case shares the emitter and the harvester, so it was run again: run cc575a3b reproduces run 8fd96f04 digit for
digit (Cl 0.3208100, Cd 0.01232114, stop at iteration 1614, y+ max 0.924). Only its p95 changed, from the max to 0.500 by area.

## What this does not show

- **No accuracy for run 78ea94dc itself.** The grid study estimates the grid error of Cd on its own finest mesh, at
  this one operating point; the grids are not shown to be asymptotic, so this is not a guaranteed bound. Nothing here is
  "grid-converged", "verified" or "validated". The half-bands are iterative scatter only, and every run's label keeps
  "grid uncertainty not quantified", because the product judges one mesh at a time.
- **The sensitivity runs refine single regions, one-sidedly; they bound nothing outside those regions.** No sensitivity is
  an uncertainty, and "tip resolved" or "far field converged" is not shown.
- **Cl has not flattened.** It still rises slowly through the window (0.18917 to 0.19065), and reached 0.19082 at iteration
  660 of run 47d0be24. The run meets the criterion; it
  is not at a fixed point. The grid study's coarse level, solved further, reached 0.19097.
- **The tip edge is not resolved.** Shear at a sharp edge is singular, so a finer tip spacing raises y+ there (1.478 to
  1.592 at 10 um). The tip load moved under 0.5 % with the tip spacing and the core; that is not a resolved tip vortex,
  and induced drag is not measured apart from the total.
- **The far field at 12 chords** moved Cl by 0.06 % against 24 chords, at this operating point only.
- **Agreement with run 4a45403d is not grid convergence.** Cl at iteration 521 is the same to four digits (0.1907); the two
  meshes differ only near the tip.
- **One operating point.** y+ at a higher speed or angle is unknown.
- The 2D case's agreement with XFOIL does not support the 3D result.
- The tip is flat and open, the tip of record (Rulings 93 and 95).
