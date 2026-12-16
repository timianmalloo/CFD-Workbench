---
id: proof-r343-thin-cell-angle
title: "Ruling 343: the thin first cell at 30 knots and 6 degrees"
type: proof-pack
status: active
owner: "@t5-cfd-validation"
phase: CLI and solver end-to-end wave 1, Ruling 343 item 2
tags: [openfoam, 3d-wing, y-plus, mesh-gate, angle, water-temperature]
links:
  - { to: proof-fr082-warm-water, rel: depends-on }
  - { to: proof-fr084-angles, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: depends-on }
review-by: "2027-03-15"
summary: >-
  One run at the speed-over-viscosity limit of Ruling 342 with angle: the example wing at 30 knots and 6 degrees in salt water at
  15 C, on the thin first cell. The pass rule below was written and committed before the run started. Results follow it.
---

# The thin first cell at 30 knots and 6 degrees (Ruling 343)

**Status.** Pre-registered on 2026-12-16, before the run. The rule below is not changed after the result is seen.

## Why this run

Ruling 342 sets the warm-water limit at the highest speed over viscosity that has passed: 30 knots in salt water at 15 C,
1.29909e7 per metre, measured at 3 degrees (run 8c31ebd5: y+ p95 0.954, max 1.819). FR-084 then measured that 6 degrees raises
p95 by 4.7 % at 25 knots on the standard cell (0.903 to 0.945). Carried to the limit point, that gives about 0.999 (Inferred, Ruling
343). This run measures it.

Ruling 343, item 2, verbatim:

> The run: 30 kn, 6°, 15 °C salt water, thin cell, through `cfd-run`, queued before FR-086 in a slot that delays no join and no live
> proof. Its pass rule is written into the proof README before the run starts. If it passes its gate and is Converged, the limit of
> 1.29909e7 per metre stands with no angle term up to 6°, and the README records the measured headroom. If it fails its gate, the
> request returns to the Owner with the measured angle factor on the thin cell; no rule is derived from it without a ruling.

## The run

| | Value |
|---|---|
| Wing, point | the example wing, 15.433333 m/s (30 knots), 6 degrees |
| Water | salt, 15 C (`--water salt --water-temp 15`), so 1.298e7 per metre: the thin first cell |
| Route | `cfd-run run example --mesher structured` on main 09dfa318, its own runs folder (`run-r343.sh`) |
| Stop rule, bands | the product defaults (Cl 1e-3, Cd 2e-4, 2000 iterations), as run 8c31ebd5 |

`cfd-run` has no `--experiment` flag: that flag is Studio's (Ruling 333 D1). The command line runs 30 knots without it, as FR-077 did.

## Pass rule

- **Pass:** the mesh gate passes (y+ p95 at most 1, max at most 2, and the mesh checks) **and** the run is labelled Converged. Then
  the limit of 1.29909e7 per metre stands with no angle term up to 6 degrees, and the headroom recorded is 1 minus p95 (and 2 minus max).
- **Fail:** the gate fails. Then the measured angle factor on the thin cell, p95 at 6 degrees over p95 at 3 degrees (0.954, run
  8c31ebd5), and the same for max (1.819), go back to the Owner. No rule is derived here.
- **Neither:** the gate passes but the run is not Converged (for example it reaches the 2000-iteration limit). Then nothing is
  decided; the result goes back to the Owner as it stands. The run is not repeated with wider bands or more iterations to rescue it.

Read from the run record by `docs/proof/fr084-angles/summary.py` and `docs/proof/fr077-speed-range/y-plus.py`.
