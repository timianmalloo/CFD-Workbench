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
  15 C, on the thin first cell. The pass rule was committed before the run (0cb45ae3). Run ee4eb867 fails its gate on y+ p95 1.003
  against 1; max 1.865 passes. Under the rule the request returns to the Owner with the measured angle factor on the thin cell:
  6 degrees over 3 degrees is 1.052 on p95 and 1.025 on max.
---

# The thin first cell at 30 knots and 6 degrees (Ruling 343)

**Result first. Fail, by the pre-registered rule.** At 30 knots and 6 degrees in salt water at 15 C, run ee4eb867 fails the mesh
gate on y+ p95: 1.003 against a limit of 1 (0.3 % over). y+ max is 1.865, under 2. The solve met its residual criterion, but
without the gate it carries no Converged label. The limit point itself was admitted: no speed refusal, as Ruling 342 intends.
By the rule, the request returns to the Owner with the measured angle factor on the thin cell, and no rule is derived here.

**Status.** Pre-registered on 2026-12-16, before the run (commit 0cb45ae3). The rule below was not changed after the result was seen.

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

## The result (run ee4eb867)

The route ran on main 7b8f4d62, not 09dfa318 as the table above first said: the coordinator moved the live checkout to the final
main of the wave before the run. The case code is the same (`docs/proof/fr086-grid-study`, re-registration).

| | 30 kn, 6 deg (this run) | 30 kn, 3 deg (8c31ebd5, FR-077) | Limit |
|---|---|---|---|
| Run | ee4eb867 | 8c31ebd5 | |
| Water (record) | salt, 15 C, nu 1.1892e-6 m2/s | same | |
| Speed over viscosity | 1.2978e7 per metre, at the limit of 1.29909e7 | same | |
| Speed refusal (Ruling 342) | none: the point was admitted | (before the refusal) | |
| Cells, first layer median | 5 690 234, 2.50 um (thin) | 5 690 234, thin | |
| Mesh gate | **failed**: "Wall-resolved y+ p95 (1.003) exceeds 1." | passed | |
| y+ p95, by wall area | 1.0031 | 0.9539 | 1 |
| y+ max | 1.865 (at the tip's corner; rest of the cap 1.779, rest of the wing 1.822) | 1.819 | 2 |
| Non-orthogonality, skewness | 66.3, 3.65 | 66.3, 3.65 | 70, 4 |
| Stop iteration | 1124 (residuals 1.75e-6) | 936 | 2000 |
| Cl, Cd (window means) | 0.431078, 0.0194662 | 0.193015, 0.0120744 | |
| Creep still to come: Cl, Cd | 1.9e-4, 4.4e-6 | | |
| State, label | Completed; no label (the gate failed) | Converged | |
| Flow-field sample | none written | | |
| Time | 2 h 14 min, 12:52 to 15:06 PST (upper value: other tracks ran beside it) | 2 h 6 min | |

Cl and Cd are those of a run whose gate failed, so they are not a product result.

**The angle factor on the thin cell, as the rule asks.** 6 degrees over 3 degrees at the limit point: **1.0516 on p95**
(1.0031 / 0.9539) and **1.0253 on max** (1.865 / 1.819). On the standard cell at 25 knots (FR-084: e272b6f4 over e79d04ea) the
same step was 1.0467 on p95 and 1.0557 on max. Ruling 343's carried estimate, about 0.999 for p95 (Inferred), read 0.4 % low.

**What the rule decides.** The gate fails, so: the request returns to the Owner with the factors above. Nothing here moves the
limit or adds an angle term. The run does show that the limit point is admitted by the speed refusal, and that at 6 degrees it
fails its gate after about 2 hours, as at 25 C and 25 knots in FR-082.
