---
id: proof-r351-10deg-pass-rule
title: "Ruling 351 proof run (25 kn, 10 deg, salt 15 C, standard cell): pass rule, registered before the run"
type: proof-pack
summary: "Pre-registered pass rule for the Ruling 351 run: gate passed with y+ p95 at most 1 and max at most 2, and Converged; predicted p95 1.01 (0.96 to 1.01). A fail feeds the Owner's decision on the angle term above 6 deg."
status: active
owner: "@timianmalloo"
phase: implement
tags: [cfd, proof, pre-registration]
links:
  - { to: proof-fr084-angles, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# Ruling 351 proof run: 25 kn, 10 deg, salt water at 15 C, standard cell. Pass rule, written before the run

Written 2026-12-17 by T5 (t5-cfd-validation), while FR-082's f1 and f2 solve and before any 10 deg run exists. Committed to main before the run (pre-registration).
The rule below is not changed after a result is seen.

## What Ruling 351 asks (docs/notes/rulings.md on main 9d6147be, "Above 6°: not refused, still noted, and measured next")

> One proof run is added to T5's queue: 25 kn, 10°, salt at 15 °C, standard cell, about 2 h. It runs after R1 to R4 and before
> item 26. Its pass rule is written before it starts. A fail comes back to the Owner.

## The run

| | Value |
|---|---|
| Wing | the example wing (`cfd-run run example`), as FR-084b (e272b6f4, 25 kn, 6 deg) and the 3 deg run 0f74dbe2 |
| Speed | 25 kn = 12.861111 m/s |
| Angle | 10 deg |
| Water | salt (35.16504 g/kg) at 15 C: nu 1.1892e-6 m2/s (IttcWater.csv row `15,35.16504`) |
| Cell | standard first cell. It is not a flag: `StructuredWingMesh.FirstLayerHeightFor` takes the standard cell when speed over viscosity is at most 1.103e7 per metre, and this run's is 1.08149e7 (0.98 of the switch). The run record's first-layer median must read about 2.80 um, as e272b6f4's does (2.800e-6 m); a thin-cell median (about 2.50 um) means the run is not this run |
| Bands, iterations | the defaults (2000 iterations, default bands), as e272b6f4. No study bands |
| Override | none. No `--beyond-checked-limit`: the run is inside the limit (next section), so the flag would be wrong |
| Build | main at 9d6147be (the head when this was written), built Release once with nothing solving, and run by `docs/proof/fr084-angles/run-cases.sh` with `CFDW_CLI_ROOT` set to that checkout. If main has moved at GO, the run uses the head at GO only if `git diff 9d6147be..<head>` leaves the structured mesher, the case emitter, the case models, the stop rule, the gate thresholds and `RunSetupRefusals` unchanged; otherwise this file is re-registered before the run |
| Lease | `CFDW_LEASE_DIR=D:/Projects/CFD-Workbench/.tmp-cfd`, owner line `t5-cfd-validation a10k25 <ISO>` |

The command the runner issues (paths are Windows paths under `.tmp-cfd/t5/a10k25`; the distro is main's default, so no `--distro`):

```
CfdWorkbench.Cli.exe cfd-run run example --out <dir>\case.cfdw.json --runs <dir>\runs --mesher structured
    --speed 12.861111 --alpha 10 --water salt --water-temp 15 --json
```

The runner case `a10k25` (alpha 10, 12.861111 m/s, no study bands) is added to `run-cases.sh` at GO, beside `a6k25`. It is a
one-line case entry; nothing else in the runner changes.

## What the planner must do before the solve (FR-135 code on main 9d6147be, `RunSetupRefusals.SpeedOverViscosityLimitAt`)

- 10 deg is above `StudioSolvePlan.MaxMeasuredThinCellAlphaDeg` (6.0). Above 6 deg the **full limit** applies:
  `SpeedOverViscosityLimit` = 1.29909e7 per metre (Ruling 342). The 1.06 angle term (limit 1.22556e7) applies only above 3 deg and
  up to and including 6 deg.
- This run's speed over viscosity: 12.861111 / 1.1892e-6 = **1.08149e7 per metre**, 0.8325 of 1.29909e7. So `OverLimit` is false and
  **the run is admitted at 10 deg**. It would also be admitted under the 3-to-6 deg term (0.882 of 1.22556e7).
- The run takes the standard cell, so the COPY-1203 "never above 6°" note (thin cell only) does not apply. The record carries the
  general checked-on note (COPY-1074) if the surface writes one.
- A refusal at setup (`CFD-SETUP-SPEED`) is therefore a defect in the refusal, not a result about the wall: see NOT-RUN.

## The pass rule

**PASS** when all three hold, read from the run record (`run.json`, as `docs/proof/fr084-angles/summary.py` reads it):

1. `meshGate.passed` is true. This includes y+ by wall area: **p95 at most 1** and max at most 2, and the mesh checks
   (non-orthogonality at most 70, skewness at most 4).
2. Wall-resolved y+ p95 at most 1, as recorded in the gate (the same number as 1; stated on its own because it is the quantity this
   run measures).
3. `convergedLabel` starts with **"Converged"** (residuals met, outputs complete; the run did not reach its iteration limit).

**FAIL** when the solve ran and produced a run record, and any of the three does not hold:
- the gate fails on y+ (p95 above 1, or max above 2), or on a mesh check; or
- the label is not Converged (ran to the iteration limit, forces not settled, or outputs missing).

A FAIL is not repeated with a relaxed gate, wider bands, a higher iteration limit, a thinner cell or `--beyond-checked-limit`.

**NOT-RUN** when no solve result exists:
- the setup refuses the run (it should not; this is reported as a refusal defect, with its code and words);
- an infrastructure failure (WSL, MPI, the lease, a crash) ends it before a run record with forces is written. Then the partial case
  is moved aside to `.dead-<time>` and run once more, the only rerun allowed; both records stay. A second infrastructure failure is
  reported and the run waits for the coordinator.

The receipt gives, all measured: run id, gate result, y+ p95 and max by region (`docs/proof/fr077-speed-range/y-plus.py`), the
label in its three parts, Cl and Cd, the first-layer median, the stop iteration and the wall time; and p95 against the prediction
below.

## What a FAIL means for the Ruling 351 angle term

- A FAIL is measured evidence that, above 6 deg, the full limit (1.29909e7) admits a run that fails its wall check, inside the
  user's base range (25 kn at 15 C salt is 0.83 of that limit). It feeds the Owner's decision on **extending the angle term above 6
  deg**: Ruling 351's "Above 6°: not refused, still noted, and measured next" becomes a refusal or a lower limit above 6 deg (and
  possibly a mesher change, W2-M1's envelope per Ruling 351's refusal of option C). It comes back to the Owner as a decision request;
  T5 does not set the term.
- A PASS supports keeping the full limit above 6 deg at speeds up to 1.08149e7 per metre on the standard cell only. It says nothing
  about the thin cell above 6 deg, and it does not move the 1.06 term (Ruling 351: it moves only on a new measured run at 3 to 6 deg).

## Prediction (Inferred, written before the run)

**Predicted y+ p95 1.01 (range 0.96 to 1.01); predicted max about 1.9.** So the expected outcome is a FAIL on p95 by about 1 %, with
the range reaching a pass.

assume: p95 grows with angle as a compounding factor per degree, carried from the measured 6-over-3 deg factor on 3 deg steps to the
4 deg step from 6 to 10 deg, anchored on the measured 25 kn, 6 deg, standard-cell run e272b6f4 (p95 0.945, max 1.771).
- With run ee4eb867's thin-cell factor, 1.0516 per 3 deg: 0.945 x 1.0516^(4/3) = **1.011**. This is the headline prediction, the
  basis the coordinator named.
- With the standard cell's own factor at 25 kn, 0.945 / 0.903 = 1.0465 per 3 deg (e272b6f4 over 0f74dbe2): 0.945 x 1.0465^(4/3) =
  1.004. A straight line in angle through 0.903 at 3 deg and 0.945 at 6 deg gives 1.001 at 10 deg.
- The low end: at 10 kn, run afe30d36 (8 deg) reads p95 0.399 against an estimated 0.393 at 3 deg (0.319 at 8 kn, cf4c9761, times
  (10/8)^0.93), a factor of only 1.016 over 5 deg. If the angle factor is that small at 25 kn too, p95 is about 0.96.
- Max: 1.771 x (1.771 / 1.675)^(4/3) = 1.91 on the standard cell's own factor; under 2 on every basis.
- What would confirm it: the run's p95. What breaks if it is false: only the prediction; the pass rule does not use it.

## Re-registration 2026-12-20 (Ruling 363 §3.3, main `043c3515`)

Written before `a10k25` starts, as required by the Build clause above because `main` moved past `9d6147be` to `043c3515`
(`t2-fr160-mesher` angle-aware `FirstLayerHeightFor`, `t7b-spalding-activate` `SpaldingAllYPlus` wall-law branch and `EvaluatorVersion = 3`).
The original 2026-12-17 registration above is preserved verbatim.

- **Build and command:** `main` at `043c3515`, built Release once before solving, run via `docs/proof/fr160-envelope/run-matrix.sh <out> a10k25`
  with **no `--beyond-checked-limit`** (`X = 1.08149e7 <= 1.29909e7` remains admitted live under `CheckedWingEnvelope.InterimR351`).
- **Mesh and wall treatment on `043c3515`:** `StructuredWingMesh.FirstLayerHeightFor(12.861111, 1.1892e-6, 10.0)` now sizes `a10k25` to the
  **`1.25 um` thin cell** (`ModelledP95 = 0.910 <= 0.95`, expected first-layer median ~2.50 um, rather than the original `1.40 um` / 2.80 um
  standard cell of `e272b6f4`), and `RequiresSpaldingWallLaw` auto-routes `|alpha| > 6 deg && h < 1.40 um` to **`SpaldingAllYPlus`**
  (`EffectiveRevision = 4`, `nutUSpaldingWallFunction` on `wing` + `tipCap`). Exact first-layer median and `meshHash` are recorded beside `e272b6f4`.
- **Updated pre-registered PASS rule on `043c3515`:**
  1. `meshGate.passed == true` on branch `"spalding-all-yplus"` (`EvaluatorVersion == 3`, `y+ p95 <= 2.0`, `y+ max <= 3.5`, `nonOrtho <= 70 deg`, `skew <= 4.0`).
  2. `convergedLabel` starts with `"Converged"` (residuals + `DriftToCome` met within 2000 iterations on default bands, `ranToIterationLimit == false`).
  3. Any setup refusal (`CFD-SETUP-SPEED`) or gate/convergence miss halts and escalates to the Owner without relaxing thresholds or rerunning.

## Measured receipt (2026-12-21, run `f81c67d8`, PASS)

Run on `2a7dfe8c` (same mesher, emitter, gate, and refusal code as `043c3515` + Win32 `StayAwake` fix) via
`docs/proof/fr160-envelope/run-matrix.sh <out> a10k25` with **no `--beyond-checked-limit` override** (admitted live under `InterimR351`).

| Field | Measured (`a10k25`, `f81c67d8`) | Limit / Reference |
|---|---|---|
| Run | `f81c67d8` (`state = Completed`) | |
| Mesh | `1.25 um` thin cell, `5 690 234` cells, first-layer median `2.500 um`, `meshHash = 83116554...` (`e272b6f4` used `1.40 um` / `2.800 um` standard cell) | |
| Mesh gate | **PASS** (`branch = "spalding-all-yplus"`, `evaluatorVersion = 3`) | |
| Non-orthogonality, skewness | `66.34 deg`, `3.651` | `<= 70 deg`, `<= 4.0` |
| y+ p95, by wall area | `0.883` (`0.8833`) | `<= 2.0` (`<= 1.0` on WR too) |
| y+ max, by region | `2.028` (`corner 1.779`, `rest of the cap 1.791`, `rest of the wing 2.028`) | `<= 3.5` |
| Converged, residuals | largest initial residual ratio `1.69e-6` (`residuals <= 1.7e-06`) | |
| Converged, force bands | half-band Cl `3.2e-5` (cap `1e-3`), Cd `4.6e-7` (cap `2e-4`); creep still to come Cl `2.54e-4`, Cd `9.30e-7`, `turbulenceBoundingCountInWindow = 0` | |
| Converged, stop | iteration `1258`, under the limit (`ranToIterationLimit = false`) | `2000` |
| Label | `Converged: residuals <= 1.7e-06 · outputs complete · grid uncertainty not quantified (single mesh)` | |
| Cl, Cd (window mean) | `Cl = 0.742773`, `Cd = 0.0386663` | |
| Wall time | `2 h 41 min`, `14:10 to 16:51 PST` on `2026-12-21` (record `2.55 h`) | |
| Out folder (not committed) | `.tmp-cfd/fr160-runs/a10k25` | |

**Verdict:** **PASS** under the Ruling 363 §3.3 re-registered pass rule (and note that on the `1.25 um` cell, `y+ p95 = 0.883` sits well under `1.0` while `y+ max = 2.028` on the wing suction peak just exceeds `2.0`, confirming why `SpaldingAllYPlus` routing for `|alpha| > 6 deg` is needed even at `15 C` salt).
