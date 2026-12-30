---
id: proof-fr160-envelope
title: "FR-160: the warm-water envelope - what speed over viscosity and first cell the 18-24.5 C base range needs"
type: proof-pack
summary: "Arithmetic for FR-160 (P0): speed over viscosity at 25 kn over 18-24.5 C salt and fresh water from IttcWater.csv, against the Ruling 342 and 351 limits, and the first cell the worst point needs at 3, 6 and 10 deg by the p95 ~ h x X^0.93 model anchored on R1. The first-cell figures are Inferred. Steps 3 and 4 (Ruling 358): a 1.00 um mesh that passes checkMesh on both proof wings, with no checked mesh hash moved; the 32-wing survey passes 11 of 32 at 1.00 um (under the floor of 14, a decision request); and h(X, alpha) sizing."
status: active
owner: "@timianmalloo"
phase: plan
tags: [cfd, proof, envelope, y-plus]
links:
  - { to: coordination-continuation-2026-12-17, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# FR-160: the warm-water envelope

**Question.** Which part of the base range (8-25 kn, 18-24.5 C, salt or fresh, -4 to 10 deg) do the Ruling 342 and 351 refusals
cut off? What first cell would its worst point need?

**Method.** Run `py -3.15 docs/proof/fr160-envelope/envelope.py`. It reads `src/CfdWorkbench.Analysis/IttcWater.csv`, with nothing else
and nothing run.

**Result (2026-12-17).**
- The worst point is 25 kn in fresh water at 24.5 C: 1.4244e7 per metre. That is 1.096 of the limit and 1.162 of the 3-6 deg limit
  (Verified arithmetic).
- The first cell that point needs is at most 1.20 um at 3 deg, 1.14 um at 6 deg and 1.06 um at 10 deg. With p95 0.95 as the target,
  the figures are 1.14, 1.08 and 1.01 um. These are Inferred:
  - the model is y+ p95 ∝ h × X^0.93 × an angle factor;
  - it is anchored on R1 (8444f0fa: 1.15 um, X 1.37239e7, 3 deg, p95 0.929);
  - the angle factor is 1.0516 per 3 deg, measured from 3 to 6 deg (ee4eb867) and extrapolated to 10 deg.

**Not claimed.** No run has measured any point above 6 deg on the thin cells, or any negative angle. The plan that turns this into
measurements is the "P0: FR-160" section of `docs/coordination/continuation-2026-12-17.md`.

## Steps 3 and 4 (Ruling 358, track t2-fr160-mesher, 2026-12-19): a 1.00 um mesh and h(X, alpha)

**Result first.** Both proof wings pass every mesh limit at 1.00 um, in-process and in OpenFOAM's `checkMesh`. The 32-wing survey
(seed 82) passes **11 of 32** at 1.00 um, against 20 / 17 / 16 at 1.40 / 1.25 / 1.15 um. That is under Ruling 358 §5's floor of
14, so the Spalding fallback trigger is met. It is not self-activated: a decision request goes to the coordinator. Every checked
case keeps its first cell and its mesh hash.

### What changed in the mesher (only below 1.15 um)

All three changes key on the requested height `< ThinnerFirstLayerHeightMeters` (1.15 um) through one derived value,
`DerivedFor(...).HeldH1`: the thinner cell's h1 (2 x 1.15 um / R) below 1.15 um, and h1 itself at 1.15 um and above.
- **The tip region holds the thinner cell's wall height.** `WallBase(k)` is h1 + (HeldH1 - h1) x (1 - SmoothStep(|y - y_tip| /
  8 mm)). So within 8 mm of the tip plane, on both sides, the wall cells are the 1.15 um mesh's cells. They ease back to 1.00 um
  inboard. Its product with the tip-edge ease never goes above h1.
- **The cap's corner compression uses HeldH1** (`CapCornerFraction` = 0.6 x HeldH1 / hB). The corner's first cap cell is the 1.15
  um mesh's cell.
- **Identity at 1.15 um and above.** h1 + 0 x s is h1 exactly, and HeldH1 / hB is the old h1 / hB. The 10 node pins (1.40, 1.25 and
  1.15 um, refined 1.15 and 1.3225) pass, and so do the derived-settings pins, with a new HeldH1 column and a 1.00 um row.
- **Trade, Inferred.** Within 8 mm of the tip, and at the LE corner, the first cell is the 1.15 um mesh's, not 1.00 um. The y+ max
  on those faces is about 1.15 / 1.00 of what a full 1.00 um mesh would give there. p95 is set by the whole wing, so it should not
  move (Inferred: the 8 mm band is a small share of the span; no run measured it). Wave 2's runs measure y+.

### The probe, mesh only: in-process measures (`OpenFoamQuality` with the gate's layer probe)

| Wing, 1.00 um | Gate | Non-orthogonality max | Skewness max | Aspect max | Min weight | Wing faces with 10+ layers | Non-positive volumes |
|---|---|---|---|---|---|---|---|
| example, before the change | FAIL | 70.65 (first cap step at the LE corner) | 3.671 | 911.8 | 0.0474 (TE cap step) | 1.0000 (min 17) | 0 |
| tapered, before the change | FAIL | 69.92 (core by the nose pole) | 3.920 | 917.8 | 0.0490 (TE cap step) | 1.0000 (min 18) | 0 |
| example, as committed | PASS | 68.33 | 3.671 | 908.5 | 0.0533 | 1.0000 | 0 |
| tapered, as committed | PASS | 69.92 (core by the nose pole) | 3.920 | 917.8 | 0.0554 | 1.0000 | 0 |

Before the change the example also tripped the LE-corner tilt tripwire (33.6 degrees, limit 30). The bounded sweep, in order:
1. The cap's corner compression alone fixed nothing at the corner (70.62).
2. A beyond-tip ease over 0.5 mm fixed the weight but tilted the outer cells 28.4 degrees (the tripwire limit is 15).
3. The 8 mm tip region, as committed, passes.
4. Holding the far step and the core's first cell at the 1.15 um values changed no binding value on wings w01 to w09. It was reverted.

### OpenFOAM checkMesh (WSL `cfdw-openfoam2512-arm64`)

Run by `checkmesh.sh` on 2026-12-19, OpenFOAM v2512, on the code as committed. Both meshes report "Mesh OK" (0 failed checks):

| Wing, 1.00 um | Cells | Non-orthogonality max (average) | Max skewness | Max aspect ratio | Min volume | Cell volumes, face pyramids |
|---|---|---|---|---|---|---|
| example | 7 687 622 | 68.3306 (7.495) | 3.67097 | 908.496 | 3.39e-16 m3 | OK, OK |
| tapered | 8 344 445 | 69.9249 (9.219) | 3.92049 | 917.782 | 2.83e-16 m3 | OK, OK |

checkMesh agrees with the in-process measures to the digits shown. The layer coverage is the gate's probe, which checkMesh does
not measure: 1.0000 of the wing faces have 10+ layers on both wings.

The case writer is a probe-only patch (`checkmesh-writer.patch`). The script applies it for one build and then reverts it.
STORE-SUBSET keeps writing files and reading the environment out of `StructuredWingMeshTests.cs`.

### The 32-wing survey at 1.00 um (seed 82, 347 s)

**11 of 32 pass** (w01, w02, w03, w08, w15, w18, w19, w20, w28, w30, w31). At 1.15 um, 16 of 32 passed.
- **Five wings fail at 1.00 um only:** w06 (72.25), w09 (71.09), w17 (70.53), w24 (70.72) and w32 (70.55). Each one is
  non-orthogonality in the core by the nose pole, 84 to 111 mm past the tip. This is w04's failure at 1.15 um: place 2 of the
  FR-082 design, the pole, not the corner.
- **The 16 wings that fail at 1.15 um still fail.** w04 is at the pole (72.56). w05 and w16 fail on the TE cap weight (0.0481 and
  0.0487). The rest fail on the outer-tilt tripwire and the pole or the LE-corner non-orthogonality (w23 and w27 read 74.8 and
  74.7). None of them passes at 1.00 um.

| First cell | Wings that pass every limit |
|---|---|
| 1.40 um | 20 of 32 |
| 1.25 um | 17 of 32 |
| 1.15 um | 16 of 32 |
| 1.00 um | 11 of 32 |

### h(X, alpha): `StructuredWingMesh.FirstLayerHeightFor(speed, nu, alphaDeg)`

- The rule is the largest of 1.40, 1.25, 1.15 and 1.00 um whose modelled p95 is at most 0.95. The model is 0.929 x (h / 1.15 um) x
  (X / 1.37239e7)^0.93 x 1.0516^(max(0, |alpha| - 3) / 3), anchored on R1. Inferred.
- **Inside the checked range** (|alpha| up to 6 deg, and X up to R1's point x 1.001) the rule keeps the old switches. Without that,
  the model would move checked cases: 30 kn at 15 C models 0.959 on 1.25 um (measured 0.954, and it passed), and R3 / R4 model
  0.977 on 1.15 um.
- The two-argument overload forwards to 3 deg. `CfdCaseModels.WingRun` passes `op.AlphaDeg`.
- **The tests pin:**
  - all 14 checked-case hashes (`MeshHash_CheckedWingCases_FirstCellAndHashUnchanged`);
  - 32 envelope corners (`FirstLayerHeight_EnvelopeCorners_SpeedWaterAngle_Pinned`). At 25 kn the 24.5 C fresh corners and the
    10 deg corners at 24.5 C take 1.00 um.
  - The model reads 0.929 at R1, and -alpha thins as +alpha does.

**Reproduce.** `bash docs/proof/fr160-envelope/run-gates.sh` runs the pins and the hashes. `bash docs/proof/fr160-envelope/checkmesh.sh`
runs the probe and checkMesh. `py -3.15 docs/proof/fr160-envelope/derived-pins.py` prints the derived-settings rows. For the survey,
run `CFDW_MESH_SURVEY=1.0 CFDW_MESH_SURVEY_SEED=82 CFD_TEST_ONLY=StructuredWingMesh_Survey` with the Core harness. The cases and
the logs stay in `.tmp-cfd/`, out of git.

## Wave-2 validation matrix (pre-registered, Rulings 351, 358, 361)

**Pre-registered pass rule (written before any Wave-2 FR-160 solve runs).**
- Every case runs through `docs/proof/fr160-envelope/run-matrix.sh` (`cfd-run run --mesher structured --speed 12.861111 --beyond-checked-limit`,
  2000 iterations, default force bands, 16 MPI ranks on WSL `cfdw-openfoam2512-arm64`, single-solve `.tmp-cfd/SOLVER-BUSY` lease).
- A case **passes** only when `MeshGateEvaluator` passes (including area-weighted `y+ p95 <= 1.0`, `y+ max <= 2.0`,
  `maxNonOrthogonality <= 70 deg`, `maxSkewness <= 4.0`) **AND** the run is labelled `Converged` within 2000 iterations on default bands,
  with no relaxed gate or rerun.
- **Ruling 358 / 361 §5(b) halt rule (fail-fast):** `t245_a10` runs **first**. If `t245_a10` (or any subsequent `1.00 um` case) meets
  iterative convergence (`residuals` + `DriftToCome`) but fails `MeshGateEvaluator` on **either** `1.0 < y+ p95 <= 2.0` **or** `y+ max > 2.0`
  in the held `1.15 um` tip strip, remaining `1.00 um` runs pause immediately and escalate to the Owner with exact `y+ p95`, `y+ max`,
  region breakdown, and peak-face coordinates to rule on activating the Spalding `nutUSpaldingWallFunction` fallback path.
- **Phase A anchor (`1.15 um`, `25 kn`, `25 C` salt, `docs/proof/fr082-warm-water/README.md`):** all four FR-082 runs (`R1`–`R4`) passed:
  `R3` (`4d4a65af`, example 6 deg: `y+ p95 0.976`, `y+ max 1.873`, `Cl 0.431392`, `Cd 0.0194199`, iter 1142) and
  `R4` (`a7310bbc`, tapered 6 deg: `y+ p95 0.956`, `y+ max 1.966`, `Cl 0.412084`, `Cd 0.0203450`, iter 1171).

### Pre-registered run order and measured ledger

| Order | Case | Wing | Water | Alpha | Target cell | Run | Gate | y+ p95 (<=1.0) | y+ max (<=2.0) | Cl | Cd | Stop iter / Label | Wall | Status |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `t245_a10` | tapered | fresh 24.5 C | +10 deg | 1.00 um (median 2.00 um) | `74c28e9a` | **FAIL** (`YPlusMax`) | **0.908** (pass) | **2.400** (fail; cap 2.400, corner 2.213, wing 1.785) | 0.711735 | 0.0414255 | iter 1292 (`residuals <= 1.0e-06`, bands met; no `Converged` label — gate failed) | 5 h 45 m (record 5.72 h) | **§5(b) TRIGGERED — paused** |
| 2 | `e245_a10` | example | fresh 24.5 C | +10 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 3 | `t245_am4` | tapered | fresh 24.5 C | -4 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 4 | `e245_am4` | example | fresh 24.5 C | -4 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 5 | `t245_a6` | tapered | fresh 24.5 C | +6 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 6 | `e245_a6` | example | fresh 24.5 C | +6 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 7 | `t245_a3` | tapered | fresh 24.5 C | +3 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 8 | `e245_a3` | example | fresh 24.5 C | +3 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 9 | `e18s_a10` | example | salt 18 C | +10 deg | 1.00 um | — | — | — | — | — | — | — | — | paused (§5(b)) |
| 10 | `a10k25` | example | salt 15 C | +10 deg | Ruling 351 (check hash vs `e272b6f4`) | — | — | — | — | — | — | — | — | paused (§5(b)) |

### Probe #1 (`t245_a10`, run `74c28e9a`) — Ruling 358 / 361 §5(b) diagnostic

**Result first.** Probe #1 (`tapered.foil`, 25 kn = 12.861111 m/s, fresh water 24.5 C, `nu = 9.02905e-7 m2/s`, `X = 1.4244e7 m-1`,
`alpha = +10 deg`, `8 344 445` cells, median first-layer height `2.000 um`) **met iterative convergence** at iteration `1292`
(`maxInitialResidualRatio = 1.01e-6`, `Cl = 0.711735` with half-band `3.35e-5` and `clDriftToCome = 3.32e-4`, `Cd = 0.0414255` with
half-band `1.49e-6` and `cdDriftToCome = 7.20e-6`, `turbulenceBoundingCountInWindow = 0`, `ranToIterationLimit = false`) and passed
every mesh geometry/quality check (`maxNonOrthogonality = 69.92 deg`, `maxSkewness = 3.920`, `minFaceWeight = 0.0554`,
`layerCoverage10Plus = 1.0000`, `y+ p95 = 0.908 <= 1.0`), **but failed `MeshGateEvaluator` solely on `YPlusMax`: `2.400 > 2.0`**
(`"Wall-resolved y+ max (2.4) exceeds 2."`). Because the gate failed, `convergedLabel` is `null` and `Cl`/`Cd` are not a product result.

**Exact region breakdown (`yPlus_wing.raw`, iteration `1292`, `72 689` wall faces, tip plane `y = 450.000 mm`, tip LE `(60.007, 450.000, 0.106) mm`):**
- **Total faces with `y+ > 2.0`:** `123` of `72 689` faces (`0.0002 %` of total wetted wall area). **All `123` faces lie on the tip cap** (`dy = 0.0000 mm`, inside the `1.15 um` held tip strip).
- **Tip cap (`3 809` faces, `y_tip - y < 1e-9`):** `123` faces `> 2.0`, max `y+ = 2.3999` (`corner-y-plus.py`: corner on cap `161` faces, max `2.213`; rest of cap max `2.400`).
- **Wing surface inside the `<= 8 mm` held strip (`6 240` faces):** `0` faces `> 2.0`, max `y+ = 1.7192` (`corner on wing` max `1.599`).
- **Wing surface inboard (`> 8 mm` from tip, `1.00 um` cell, `62 640` faces):** `0` faces `> 2.0`, max `y+ = 1.7850`.
- **Top 5 peak faces (`x`, `y`, `z` in mm, distance from tip LE `dLE`, all `cap = True`, `dy = 0.0000 mm`):**
  1. `(67.142, 450.000, 3.989) mm`, `dLE = 8.123 mm`, `y+ = 2.3999` (tip-cap suction shoulder)
  2. `(68.039, 450.000, 4.214) mm`, `dLE = 9.022 mm`, `y+ = 2.3683`
  3. `(66.249, 450.000, 3.748) mm`, `dLE = 7.227 mm`, `y+ = 2.3571`
  4. `(68.940, 450.000, 4.425) mm`, `dLE = 9.922 mm`, `y+ = 2.3187`
  5. `(75.306, 450.000, 5.603) mm`, `dLE = 16.257 mm`, `y+ = 2.3058`

**Action taken (Ruling 358 / 361 §5(b)).** Remaining `1.00 um` matrix runs (`e245_a10` through `a10k25`) are paused immediately,
`.tmp-cfd/SOLVER-BUSY` is released, and this checkpoint is escalated to the Owner for a ruling on activating the Spalding
`nutUSpaldingWallFunction` fallback path (`docs/design/spalding-wall-law-fallback.md`, paired `R1` `|dCd| < 6.8 %` check).

## Wave-2b `SpaldingAllYPlus` validation matrix (pre-registered, Ruling 363, main `043c3515`)

Following Ruling 363 (`t7b-spalding-activate` joined on `main` at `043c3515`), `FirstLayerHeightFor` is capped at `1.15 um`
(`16/32` random-wing survey coverage, `6.28–6.75 M` cells) and high-`X` / high-`|alpha|` points route to `SpaldingAllYPlus`
(`EffectiveRevision = 4`, `MeshGateEvaluator` `EvaluatorVersion = 3`, branch `"spalding-all-yplus"`, `y+ p95 <= 2.0`, `y+ max <= 3.5`).
`RunSetupRefusals.ActiveEnvelope` remains `InterimR351` until this full 11-run matrix passes and returns to the Owner.

**Pre-registered hard gates (written before Run 1 starts):**
1. **Run 1 (`r1_spalding`) mandatory paired equivalence gate against committed `R1` (`8444f0fa`, `Cd = 0.0120105`, `Cl = 0.193155`, `6 277 509` cells):**
   - (a) bit-identical `MeshHash` to `R1`;
   - (b) `MeshGateEvaluator` PASS on `"spalding-all-yplus"` (`EvaluatorVersion == 3`, `y+ p95 <= 2.0`, `y+ max <= 3.5`);
   - (c) `Converged` (`< 2000` iters, residuals + `DriftToCome` met, `turbulenceBoundingCountInWindow == 0`);
   - (d) **`|Cd_Spalding - 0.0120105| / 0.0120105 < 6.8 %`** (`FR-086` `p = 1` band; report against `3.2 %` `p = 2`) **AND `< 1.5 %`** CFD-lens automatic pass — if `>= 1.5 %` or any gate fails, stop and escalate before Run 2;
   - (e) record `Cl_Spalding`, `dCl`, `Cd_Spalding`, `dCd (%)`, iter delta, `y+ p95/max`, and `wallShearStress` bounds.
2. **Runs 2–11 (`t245_a10_sp` through `a10k25`):** every run must pass `MeshGateEvaluator` (`"spalding-all-yplus"`, `EvaluatorVersion == 3`, `y+ p95 <= 2.0`, `y+ max <= 3.5`) AND earn `Converged` within 2000 iterations on default bands, with no relaxed gate. Any failure halts and escalates immediately.

| Order | Case | Wing | Water | Alpha | Cell / Treatment | Run | Gate | y+ p95 (<=2.0) | y+ max (<=3.5) | Cl | Cd | Stop iter / Label | Wall | Status |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `r1_spalding` | example | salt 25 C | +3 deg | 1.15 um / `--wall-treatment spalding` | `6f6807bb` | **PASS** (`spalding-all-yplus`, v3) | `0.929` | `1.827` (corner 1.827, cap 1.674, wing 1.394) | `0.193154` | `0.0120106` | iter 951 (`Converged: residuals <= 3.4e-06`) | 2 h 31 m (record 2.29 h) | **PASS** (`\|dCd\| = 0.00044%`) |
| 2 | `t245_a10_sp` | tapered | fresh 24.5 C | +10 deg | 1.15 um / auto Spalding | `37ff8c50` | **PASS** (`spalding-all-yplus`, v3) | `1.041` | `2.391` (corner 2.215, cap 2.391, wing 2.051) | `0.711559` | `0.0414982` | iter 1254 (`Converged: residuals <= 9.9e-07`) | 5 h 03 m (record 4.80 h) | **PASS** (`dCd +0.176%` vs `74c28e9a`) |
| 3 | `e245_a10_sp` | example | fresh 24.5 C | +10 deg | 1.15 um / auto Spalding | `2b3c7bdd` | **PASS** (`spalding-all-yplus`, v3) | `1.067` | `2.319` (corner 2.035, cap 2.202, wing 2.319) | `0.745551` | `0.0383699` | iter 1288 (`Converged: residuals <= 1.6e-06`) | 3 h 22 m (record 3.25 h) | **PASS** |
| 4 | `t245_am4_sp` | tapered | fresh 24.5 C | -4 deg | 1.15 um / auto Spalding | `ab31d481` | **PASS** (`spalding-all-yplus`, v3) | `0.977` | `2.071` (corner 2.071, cap 2.068, wing 1.616) | `-0.345095` | `0.0172876` | iter 1125 (`Converged: residuals <= 3.8e-06`) | 3 h 57 m (record 3.64 h) | **PASS** |
| 5 | `e245_am4_sp` | example | fresh 24.5 C | -4 deg | 1.15 um / auto Spalding | `cd20ebcd` | **PASS** (`spalding-all-yplus`, v3) | `1.009` | `1.966` (corner 1.966, cap 1.955, wing 1.624) | `-0.367119` | `0.0174118` | iter 1086 (`Converged: residuals <= 6.6e-06`) | 2 h 53 m (record 2.73 h) | **PASS** |
| 6 | `t245_a6_sp` | tapered | fresh 24.5 C | +6 deg | 1.15 um / auto Spalding | `8e0fabd6` | **PASS** (`spalding-all-yplus`, v3) | `0.990` | `2.016` (corner 2.016, cap 2.012, wing 1.601) | `0.412227` | `0.0202973` | iter 1165 (`Converged: residuals <= 1.4e-06`) | 3 h 54 m (record 3.78 h) | **PASS** |
| 7 | `e245_a6_sp` | example | fresh 24.5 C | +6 deg | 1.15 um / auto Spalding | `1d1d3b26` | **PASS** (`spalding-all-yplus`, v3) | `1.011` | `1.921` (corner 1.919, cap 1.921, wing 1.800) | `0.431572` | `0.0193683` | iter 1144 (`Converged: residuals <= 1.7e-06`) | 2 h 44 m (record 2.59 h) | **PASS** |
| 8 | `t245_a3_sp` | tapered | fresh 24.5 C | +3 deg | 1.15 um / auto Spalding | `8405f019` | **PASS** (`spalding-all-yplus`, v3) | `0.941` | `1.933` (corner 1.933, cap 1.782, wing 1.313) | `0.185974` | `0.0118813` | iter 1002 (`Converged: residuals <= 3.5e-06`) | 3 h 38 m (record 3.34 h) | **PASS** |
| 9 | `e245_a3_sp` | example | fresh 24.5 C | +3 deg | 1.15 um / auto Spalding | `f3458a45` | **PASS** (`spalding-all-yplus`, v3) | `0.962` | `1.871` (corner 1.871, cap 1.722, wing 1.434) | `0.193232` | `0.0119575` | iter 946 (`Converged: residuals <= 3.4e-06`) | 2 h 47 m (record 2.56 h) | **PASS** |
| 10 | `e18s_a10_sp` | example | salt 18 C | +10 deg | 1.15 um / auto Spalding | `9a0358d7` | **PASS** (`spalding-all-yplus`, v3) | `0.884` | `1.979` (corner 1.803, cap 1.906, wing 1.979) | `0.743501` | `0.0386313` | iter 1278 (`Converged: residuals <= 1.6e-06`) | 3 h 16 m (record 3.16 h) | **PASS** |
| 11 | `a10k25` | example | salt 15 C | +10 deg | 1.25 um / auto Spalding (Ruling 351, no override) | `f81c67d8` | **PASS** (`spalding-all-yplus`, v3) | `0.883` | `2.028` (corner 1.779, cap 1.791, wing 2.028) | `0.742773` | `0.0386663` | iter 1258 (`Converged: residuals <= 1.7e-06`) | 2 h 41 m (record 2.55 h) | **PASS** |

### Run 1 (`r1_spalding`, `6f6807bb`) — Paired `R1` (`8444f0fa`) Equivalence Gate (`spalding-wall-law-fallback.md` §5.2)

- **(a) Exact mesh-hash identity:** `meshHash = 4ee3ada29933528f7ce8d93a3157c611c29d7608afc37b208ec5b902ef820345` (`6 277 509` cells,
  median first-layer height `2.300 um`), bit-identical to `R1` (`8444f0fa` / `f3`), with distinct `runKey = 7baaabcb...` (`0/nut` verified
  to emit `nutUSpaldingWallFunction`).
- **(b) Gate PASS:** `meshGate.passed = true`, `branch = "spalding-all-yplus"`, `evaluatorVersion = 3` (verified in `case.cfdw.json`),
  `nonOrtho = 68.95 deg`, `skew = 3.656`, `y+ p95 = 0.9287 <= 2.0` (vs `R1` `0.929`), `y+ max = 1.8270 <= 3.5` (corner `1.827`,
  rest of cap `1.674`, rest of wing `1.394` vs `R1` `1.826 / 1.673 / 1.394`).
- **(c) Convergence:** Stopped at exact iteration `951` (`iter delta = 0` vs `R1`), `maxInitialResidualRatio = 3.36e-6`,
  `turbulenceBoundingCountInWindow = 0`, `clHalfBandUi = 3.23e-5`, `cdHalfBandUi = 2.23e-6`, `clDriftToCome = 5.01e-4`,
  `cdDriftToCome = 1.64e-5`, labelled `Converged: residuals <= 3.4e-06 · outputs complete · grid uncertainty not quantified (single mesh)`.
- **(d) Drag equivalence (PASS):** `Cd_Spalding = 0.01201055` vs `Cd_R1 = 0.0120105`: `dCd = +5.3e-8`, **`|dCd| / Cd_R1 = 0.00044 %`**
  (well below the `6.8 %` `FR-086` `p = 1` gate, the `3.2 %` `p = 2` band, the `1.5 %` automatic-continue bar, and `R1`'s `0.142 %` creep).
- **(e) Lift and wall shear:** `Cl_Spalding = 0.1931544` vs `Cl_R1 = 0.193155`: `dCl = -5.9e-7` (`-0.00030 %`, vs `R1` `DriftToCome = 5.0e-4`).
  Kinematic `wallShearStress.dat` (`wing`, iter 951): `min = (-1.3422, -7.9069, -1.8873)`, `max = (2.1883, 0.3741, 1.8119)` m2/s2.
  All 5 gates cleared; auto-continuing sequentially through Runs 2–11 per Ruling 363 §3.

### Run 2 (`t245_a10_sp`, `37ff8c50`) — Worst-corner `1.15 um + SpaldingAllYPlus` PASS and `+10 deg` cross-check

- `tapered.foil`, 25 kn, fresh 24.5 C (`X = 1.4244e7 m-1`), +10 deg, auto-selected `1.15 um` (`6 745 794` cells, median `2.300 um`,
  `meshHash = 3245ca3f...`, `nonOrtho = 67.63 deg`, `skew = 3.904`) + `SpaldingAllYPlus` (`branch = "spalding-all-yplus"`, `evaluatorVersion = 3`).
- **PASS:** `y+ p95 = 1.041 <= 2.0`, `y+ max = 2.391 <= 3.5` (corner `2.215`, rest of cap `2.391`, rest of wing `2.051`), `Converged` at iter
  `1254` (`residuals <= 9.9e-07`, `clDriftToCome = 3.12e-4`, `cdDriftToCome = 6.95e-6`, `turbulenceBoundingCountInWindow = 0`), wall `5 h 03 m`
  (record `4.80 h`; co-loaded by Wave-3 `-m:2` tracks).
- **Paired `+10 deg` cross-check vs `1.00 um` WallResolved `74c28e9a` (`8 344 445` cells):**
  `Cl = 0.711559` vs `0.711735` (`dCl = -1.76e-4`, `-0.025 %`, inside `clDriftToCome = 3.12e-4`);
  `Cd = 0.0414982` vs `0.0414255` (`dCd = +7.27e-5`, `+0.176 %`, well inside `FR-086` `6.8 %` `p = 1` and `3.2 %` `p = 2` bands).

### Wave-2b summary (11 / 11 PASS — `WarmWaterBase` unlocked live under Ruling 372)

- **All 11 of 11 pre-registered Ruling 363 runs passed on the first run** with zero reruns, zero gate relaxations, and `0` turbulence-bounding
  events in any averaging window:
  - Maximum measured `y+ p95` across the entire 25 kn warm-water matrix: **`1.067`** (`e245_a10_sp`, vs `2.0` limit — `46.6 %` margin).
  - Maximum measured `y+ max` across the entire 25 kn warm-water matrix: **`2.391`** (`t245_a10_sp`, vs `3.5` limit — `31.7 %` margin;
    strictly inside the viscous sublayer `< 5.0`).
  - Both `+3 deg` (`r1_spalding`: `|dCd| = 0.00044 %` vs `R1`) and `+10 deg` (`t245_a10_sp`: `+0.176 %` vs `1.00 um` `74c28e9a`) paired
    cross-checks agree well inside `FR-086` uncertainty and iterative creep.
  - Run 11 (`a10k25`, `f81c67d8`, Ruling 351 re-registered in `docs/proof/fr084-angles/r351-10deg-pass-rule.md`) ran with no
    `--beyond-checked-limit` override, auto-sized to the `1.25 um` thin cell (`5 690 234` cells, first-layer median `2.500 um`,
    `meshHash = 83116554...` vs `e272b6f4`'s `1.40 um` / `2.800 um` standard cell), and passed (`y+ p95 = 0.883`, `y+ max = 2.028`,
    `Converged` iter `1258`).
- **Ruling 372 live activation (`t2b-fr160-envelope-unlock`, 2026-12-21):** `RunSetupRefusals.ActiveEnvelope == CheckedWingEnvelope.WarmWaterBase`
  is now **live on every product surface** (`8–25 kn`, `18–24.5 C` salt/fresh, `-4..+10 deg`, `MaxSpeedOverViscosity = 1.4258e7 m-1`,
  `COPY-1554` / `COPY-1555` refusals, `COPY-1557` / `COPY-1558` `StudioSolvePlan.CheckedOn` copy retiring stale `COPY-1203` `"never above 6°"`,
  retaining `cfd-run run --beyond-checked-limit` console override with `CFD-SETUP-BEYOND-LIMIT`).

Raw solve directories stay outside git in `.tmp-cfd/fr160-runs/<case>`.

## Correction note, 2026-12-29 (Rulings 388 and 393)

On the runs with a first cell of 1.15 um or 1.00 um: probe 1 (`74c28e9a`), runs 1 to 10 of Wave-2b, and the values of R1, R3 and R4 that this note repeats. The mesh of a first cell under 1.25 um changed under revision 4 in the commits `21b65e32`, `f8f7ac5b`, `d356c714`, `6fc4d70c`, `0689d6e2` (2026-12-16) and `5faec03f` (2026-12-19), so the revision number alone does not name the mesh. The run records that were opened name no commit of the generator: generator state not recorded. For R1, R3 and R4 the note of `docs/proof/fr082-warm-water` says what is known. Run 11 (`f81c67d8`) has a first cell of 1.25 um and is not in question. No number is withdrawn, and no line above is changed.
