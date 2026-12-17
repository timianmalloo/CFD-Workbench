---
id: proof-fr086-grid-study
title: "FR-086: grid uncertainty of the current 3D wing case"
type: proof-pack
status: active
owner: "@t5-cfd-validation"
phase: CLI and solver end-to-end wave 1 (Ruling 333), item 22
tags: [openfoam, 3d-wing, grid-study, gci, verification]
links:
  - { to: proof-fr057-structured-wing, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: depends-on }
review-by: "2027-03-15"
summary: >-
  A three-level grid study of the wing case the product runs now (mesh revision 4, full non-orthogonal correction, the FR-075 stop
  rule) at one point: the example wing, 7 m/s, 3 degrees, salt water at 15 C, standard first cell. The pass rule, the refinement
  ratio and how the observed order is treated were written and committed before the first run. Results follow below them.
---

# Grid uncertainty of the current wing case (FR-086)

**Status.** Pre-registered on 2026-12-15, before any of its runs. The rules below are not changed after a result is seen.
Done on 2026-12-17: all three levels pass. Cd +/- 6.8 % at assumed order 1 (3.2 % at assumed order 2), and under the run's own creep estimate (`DriftToCome`) Cd would not be quantified either; Cl not quantified (see Result).

FR-074 (`docs/proof/fr057-structured-wing`) gave Cd +/- 3.7 % for the old case, whose non-orthogonal correction was capped. The
full correction lowers Cd by 0.85 % at 7 m/s, twice that study's medium-to-fine step (`docs/proof/fr077-speed-range`), so the
old error bar does not carry over. This study repeats FR-074's method on the current case.

## The point and the case

| | Value |
|---|---|
| Wing | the example wing (`cfd-run run example`) |
| Speed, angle | 7 m/s, 3 degrees (FR-074's point; run 5de4c923 is this case on the coarse mesh at the default bands) |
| Water | salt, 15 C (the command line's fixed water); speed over viscosity 5.9e6 per metre, so the standard first cell (1.4 um centre) |
| Mesh, scheme | structured mesh revision 4; emitter revision 3, `corrected` (full non-orthogonal correction) |
| Stop rule | FR-075's: window mean, half-band and drift still to come, stop tolerance 0.025 of the band cap |
| Code | main 7b8f4d62, built Release in a checkout of its own and run by `run-cases.sh` with `CFDW_CLI_ROOT` set to it. The case code (structured mesher, case emitter, case models, stop rule and criterion, gate thresholds) is unchanged from baedd6b8, by `git diff baedd6b8..7b8f4d62` (re-registered 2026-12-16, before any run; see below). A mesher change during the study voids it. |

## Levels

Three meshes refined as a whole by the command line's `--refine r` (every spacing divided by r, every count multiplied by it):
r = 1, 1.15 and 1.3225, so a nominal ratio of 1.15 per step. The ratios used in the GCI are the measured ones, from the cell
counts: h = (1/N)^(1/3). FR-074's measured ratios on revision 3 were 1.154 and 1.161. Celik et al. recommend above 1.3; r = 1.69
failed the gate in FR-074, so there is no wider step, and this is a stated limit, not a choice made after the fact.

Every level runs with `--cl-band 6e-5 --cd-band 1.2e-5 --max-iterations 4000`. At FR-075's stop tolerance (0.025 of the cap) these
stop at the same half-bands as FR-074's 3e-6 and 6e-7 did under the old tolerance (0.5 of the cap).

Run order: coarse, medium, fine (`bash docs/proof/fr084-angles/run-cases.sh <out> g100 g115 g13225`). After each solve the script
writes the span loads (`strip-loads.sh`) beside it, which `gci.py` reads for its tip diagnostic.

## Pass rule (a level is usable only if)

1. The mesh gate passes, including y+ by wall area: p95 at most 1 and max at most 2. The pipeline refuses a mesh that fails the
   gate's mesh checks; nothing is bypassed.
2. The run is labelled Converged: it did not reach the 4000-iteration limit, and its drift still to come is under the caps.

If a level fails either, the study stops there and this README reports which level failed and why. No level is rerun with
wider bands, a higher iteration limit or a relaxed gate to rescue the study.

## How the GCI is computed and the order treated

`docs/proof/fr057-structured-wing/gci.py <fine> <medium> <coarse>`, unchanged from FR-074. Per quantity (Cl, Cd):

- **Iterative noise.** Each level's noise is the larger of its last 200-iteration half-band and the creep still to come (a
  geometric tail through three window means). If the largest noise exceeds **0.1 x |e21|** (the medium-fine difference), the
  quantity is "not quantified: iterative noise". The 0.1 threshold is not loosened.
- **Convergence type.** R = e21/e32. R >= 1: divergent; R < 0: oscillatory. Either is "not quantified"; the spread of the three
  values is then reported as a spread, never as an uncertainty.
- **Observed order p** (Celik et al. 2008, fixed point) is always reported. It is credited only for **0.5 <= p < 2.1**, with
  Roache's safety factor 1.25.
- **p >= 2.1** (above the formal order): not credited. The GCI uses **p = 2 with a safety factor of 3**, and the band at **p = 1**
  with the same factor is printed beside it and reported as part of the result, since turbulence advection is first-order
  upwind and momentum second order, so the formal order is mixed.
- **p < 0.5:** the uncertainty is 3 times the spread of the three results.
- **Asymptotic check** GCI32 / (r^p GCI21) is reported; a value away from 1 means the grids are not shown to be in the
  asymptotic range, and the README says so.

Reported: Cl and Cd on the fine mesh, each with its status and, where quantified, U at the rule's order and at p = 1, the
extrapolated value, the observed order and the asymptotic check. Beside them: FR-074's capped results, and run 5de4c923 against
the coarse level (same mesh, default bands).

## Budget, stated before the runs

Measured on FR-074's capped case (same machine, 16 ranks, same bands and iteration limit): coarse 2.06 h (1940 iterations,
3.8 s each), medium 4.02 h (2333, 6.2 s), fine 8.41 h (2771, 10.9 s). Expected here about the same, 14.5 h in all (Inferred: the
scheme line does not change the cost of an iteration; the iteration counts may differ). Upper bound per level, at the
4000-iteration limit: 4.2 h, 6.9 h and 12.1 h, 23 h in all. The solve's own time limit is 24 h (`StructuredCase.SolveTimeout`).
The fine level holds the machine for one stretch of 8 to 12 h, far beyond the 2 h of a product run.
The pipeline on 7b8f4d62 adds a flow-field sample after each solve: about 11 min at 4.8 M cells (measured, run 124e7361), and
perhaps 25 to 30 min at 11.6 M (Inferred), so about 1 h more over the three levels.

**Re-registration (2026-12-16, before any FR-086 run).** The study first pinned branch `e2e/t5-cfd-validation` at baedd6b8. With
the coordinator's agreement it runs on main 7b8f4d62 instead, the final pipeline of this wave. Only the Code row above and this
budget note changed; the point, the levels, the bands, the pass rule, the order treatment and the 0.1 noise threshold are word for
word as committed in 5f891b91. The diff from baedd6b8 to 7b8f4d62 leaves the mesher, the emitter, the case models, the stop rule and
the gate thresholds unchanged. It adds a label for the y+ p95 basis, a 16-core refusal, the setup refusals for speed and runs folder
(Rulings 342, 344), a test-only process guard, run-folder retention (not applied to a named `--runs` folder), the flow-field sample,
and the OpenFOAM setting that admits a space in a path (FR-112).

## Results, level by level

Each level is added as it ends, read from its run record by `docs/proof/fr084-angles/summary.py` and
`docs/proof/fr077-speed-range/y-plus.py`. The GCI follows when all three have run.

| | Coarse, r = 1 | Medium, r = 1.15 | Fine, r = 1.3225 | Limit |
|---|---|---|---|---|
| Run | dce87dfa | 50d53208 | 72db79ae | |
| Code | main 7b8f4d62 | main 7b8f4d62 | main 7b8f4d62 | |
| Cells | 4 826 688 | 7 545 598 | 11 586 863 | |
| Mesh gate | passed | passed | passed | |
| y+ p95, max | 0.513, 1.130 | 0.447, 1.055 | 0.388, 0.992 | 1, 2 |
| Non-orthogonality, skewness | 64.9, 3.44 | 64.5, 3.54 | 65.5, 3.43 | 70, 4 |
| Stop iteration | 1951 | 2349 | 2875 | 4000 |
| Label | Converged: residuals <= 4.6e-06 · outputs complete · grid uncertainty not quantified (single mesh) | Converged: residuals <= 4.5e-06 · outputs complete · grid uncertainty not quantified (single mesh) | Converged: residuals <= 3.4e-06 · outputs complete · grid uncertainty not quantified (single mesh) | |
| Cl, window mean | 0.191118 | 0.191110 | 0.191107 | |
| Cd, window mean | 0.0133582 | 0.0132696 | 0.0132233 | |
| Creep still to come (the run's own estimate): Cl, Cd | 2.4e-5, 6.4e-6 | 2.7e-5, 7.6e-6 | 3.6e-5, 1.0e-5 | |
| Pass rule | met (gate passed, Converged) | met (gate passed, Converged) | met (gate passed, Converged) | |
| Time | 2 h 13 min, 16:02 to 18:16 PST on 2026-12-16 (upper value) | 3 h 46 min, 19:17 to 23:03 PST on 2026-12-16 (upper value) | 7 h 8 min, 23:05 on 2026-12-16 to 06:12 PST on 2026-12-17 (upper value) | |

Beside the coarse level: FR-074's capped coarse level (804cfd8e, same cell count) read Cl 0.190967 and Cd 0.0134723, so the full
correction is 0.85 % lower in Cd here, as FR-077 found at default bands. Run 5de4c923, this case at the default bands, stopped at
901 with Cl 0.191044 and Cd 0.0133458: solved on to 1951, Cl rose 7.4e-5 and Cd 1.24e-5 (0.09 %).

Beside the medium level: from coarse to medium, Cd falls 8.86e-5 (0.66 %) and Cl falls 8e-6, which is less than either run's own
creep still to come. FR-074's capped medium level (20faa3ff) read Cl 0.191034 and Cd 0.0133681; Cd is 0.74 % lower here. The medium
level started at 19:17, after the run waited behind another session's lease on the solver computer.

Beside the fine level: FR-074's capped fine level (37750b66, 11.6 M cells, 8.41 h) read Cl 0.191066 and Cd 0.0133140; Cd is 0.68 %
lower here. The three levels took 13 h 7 min of machine time in all, against 14.5 h expected.

## Result: the GCI

All three levels meet the pass rule. `gci.py <fine> <medium> <coarse>`, unchanged from FR-074, on runs 72db79ae, 50d53208 and
dce87dfa (it exits 1 because Cl is not quantified, as its docstring states). Measured ratios from the cell counts: r21 1.154,
r32 1.161.

| | Cl | Cd |
|---|---|---|
| Fine, medium, coarse | 0.191107, 0.191110, 0.191118 | 0.0132233, 0.0132696, 0.0133582 |
| Largest iterative noise (`gci.py`), 0.1 x \|e21\| | 9.17e-6, 3e-7 | 2.65e-6, 4.63e-6 |
| Status | not quantified: iterative noise | quantified, monotone (R = 0.52) |
| Observed order p | not computed | 4.16, so not credited (p >= 2.1) |
| U on the fine mesh, p = 2, Fs 3 | | +/- 3.2 % |
| U on the fine mesh, p = 1, Fs 3 | | +/- 6.8 % |
| Extrapolated value (p = 2) | | 0.0130833 |
| Asymptotic check GCI32 / (r^p GCI21), p = 2 (p = 1) | | 1.37 (1.58) |

**Cd on the fine mesh is 0.0132233, +/- 6.8 % at assumed order 1 (+/- 3.2 % at assumed order 2), safety factor 3; under the run's own creep estimate it would not be quantified (see below).** The observed order 4.16 is above the formal order, so it is not credited, as the rule says. The asymptotic check is 1.37 at order 2 and 1.58 at order 1, where 1 is expected, so the grids are not shown to be in the asymptotic range, and neither band is a bound of known coverage. FR-074 gave 3.7 % and 7.9 % on the capped case, a different case, so the two are not a consistency check.

**Cl is not quantified.** Its three values lie within 1.1e-5 (0.006 %), a spread and not an uncertainty: the medium-to-fine change,
3e-6, is smaller than each level's iterative noise, so the grids cannot be told apart for Cl at these bands.

**The noise measure matters for Cd.** The rule uses `gci.py`'s noise: the larger of the last window's half-band and one geometric
tail through three window means. The run's own creep estimate (the table above; `CfdRunStateMachine.DriftToCome`) is stricter: 3
times the larger of that tail now and one window ago. On that measure the fine level's Cd creep, 1.0e-5, is more than
0.1 x |e21| (4.63e-6), and Cd would be "not quantified: iterative noise" as well. The rule is not changed after the result. The
difference is reported as part of the result, and narrower bands would be needed to quantify Cd under the stricter measure.
That creep is up to 22 % of e21: it moves the order-1 figure between 5.4 and 8.3 % and the observed order between 3.2 and 6.2.

Tip band (outer 5 % of span, a diagnostic and never a label): tip Cl is divergent; tip Cd gives +/- 0.41 % at assumed p = 2 (0.89 % at
p = 1), asymptotic check 1.72, with no iterative-noise test (`gci.py` applies it to Cl and Cd only).

Reproduce: `bash docs/proof/fr084-angles/run-cases.sh <out> g100 g115 g13225` with `CFDW_CLI_ROOT` at a Release build of
7b8f4d62, then `py -3.15 docs/proof/fr057-structured-wing/gci.py <out>/g13225 <out>/g115 <out>/g100` (Windows paths).

## Not covered

- **The thin first cell** (above 25 knots in 15 C water, FR-077). One point only, on the standard cell; the thin-cell case has no
  grid study.
- Other speeds, angles and wings; the turbulence model; the far field. The uncertainty covers the grid at this point only.
- Accuracy: no experiment or other solver is compared.
