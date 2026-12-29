---
id: design-spalding-wall-law-fallback
title: "Design: Spalding All-y+ Wall-Law Contingency for Warm-Water 3D Wing Cases (Rulings 358 §5, 361 §2, 362 §1)"
type: design
status: proposed
owner: "@t7-spalding-contingency"
phase: design — Wave 2 contingency (Ruling 362 §1; dormant unless Ruling 358/361 §5(b) triggers and Owner rules)
tags: [area-5, cfd-run, openfoam, spalart-allmaras, wall-function, spalding, y-plus, mesh-gate, fr-160, contingency]
links:
  - { to: proof-fr160-envelope, rel: depends-on }
  - { to: proof-fr086-grid-study, rel: depends-on }
  - { to: proof-fr082-warm-water, rel: depends-on }
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-19"
summary: >-
  Pre-built contingency design for Ruling 358 §5 and Ruling 361 §2: specifies the OpenFOAM ESI v2512
  `nutUSpaldingWallFunction` + `SpalartAllmaras` wall treatment (`WallTreatmentKind.SpaldingAllYPlus`) on `wing`
  (and `tipCap` under split-patch topologies), exact-restart Newton-Raphson parameters (`maxIter 100; tolerance 1e-07`),
  `OpenFoamCaseEmitter` revision and case-hash invariance preserving every `WallResolved` run key, `foam-dict-lint.py`
  25-entry `TYPES_ALLOWED` parity, `MeshGateEvaluator` viscous-sublayer wall-law thresholds (`y+ p95 <= 2.0`,
  `y+ max <= 3.5`, all geometric checks unchanged), `CfdResumeGate` parity, and the pre-registered paired `R1`
  (`8444f0fa`) acceptance protocol requiring `|ΔCd| / Cd_R1 < 6.8%` (`FR-086` order-1 uncertainty band) and explicit
  Owner ruling before any live threshold or refusal limit moves.
---

# Design: Spalding All-$y^+$ Wall-Law Contingency (`FR-160`, Rulings 358 §5, 361 §2, 362 §1)

**Status:** Proposed contingency (`IO1`). Dormant on `main`; **never self-activated**. Prepared off the Wave-2 solver critical path (Ruling 362 §1) so that if a live `1.00 µm` warm-water high-angle solve trips Ruling 358/361 §5(b), the exact OpenFOAM ESI v2512 dictionary contract, case-lint allowlist, mesh-gate branch, and paired `R1` validation protocol are already reviewed by the CFD lens and ready for Owner decision.

---

## 0. Evidence ledger (verified directly from codebase and OpenFOAM v2512 source)

Every claim below was **Verified** by reading the cited repository files or the qualified WSL `cfdw-openfoam2512-arm64` OpenFOAM ESI v2512 source tree (`/usr/lib/openfoam/openfoam2512/src`, read-only inspection, zero solver launches).

| Fact | Verified observation | Source | Confidence |
|---|---|---|---|
| Emitter location & current revision | `OpenFoamCaseEmitter` lives in `CfdWorkbench.Core` (`Revision = 3`), emits 24-entry `TypesAllowed`, refuses `WallTreatmentKind.WallFunction` with `CFD-UNSUPPORTED-BC`, and writes `calculated; value uniform 0;` on `wing` in `0/nut` and `fixedValue; value uniform 0;` on `wing` in `0/nuTilda`. | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:19-30, 48-52, 127, 573-599` | **Verified** |
| Case hash & revision pin | `TypedCaseModel.ComputeCaseModelHash()` hashes `emitterRevision`, `turbulenceModel`, `wallTreatment`, and solve/mesh parameters; `CaseRevisionTests` pins `WallResolved` emitted solve text to `"solve r3 717f751669fc78bf"`. | `src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs:210-258`, `tests/CfdWorkbench.Core.Tests/CaseRevisionTests.cs:37-58` | **Verified** |
| Wing & tip-cap patch topology | `StructuredWingMesh` emits 3 boundary patches (`PatchNames = ["", "wing", "symmetry", "farfield"]`); both wing-skin faces (`c < nCC, side == 0`) and flat tip-cap core wall faces at `y = y_tip` (`c >= nCC, a == start[c] == kTip`) are emitted onto `Patch.Wing` (`type wall`). `GmshCase`, `CfMeshSurface`, and `snappyHexMeshDict` likewise emit one unified `wing` `wall` patch. | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:294-297, 869, 886`, `GmshCase.cs:171`, `OpenFoamCaseEmitter.cs:225-231, 447` | **Verified** |
| OpenFOAM v2512 boundary lookup | `GeometricBoundaryField::readField` matches literal sub-dictionaries via `bmesh_.findPatchID(keyword)` (`patchi != -1` sets the patch and decrements `nUnset`; `patchi == -1` is skipped without warning or error, returning as soon as `nUnset == 0`). | `/usr/lib/openfoam/openfoam2512/src/OpenFOAM/fields/GeometricFields/GeometricField/GeometricBoundaryField.C:199-224` | **Verified** |
| OpenFOAM v2512 `nutUSpaldingWallFunction` defaults & restart trap | Inherits `nutWallFunctionFvPatchScalarField` → `fixedValueFvPatchScalarField` (`checkType()` requires `isA<wallFvPatch>`; `value` entry required). Compiled defaults in `.C` are `maxIter_ = 10` and `tolerance_ = 0.01` (`1%` relative $u_\tau$ tolerance, despite `.H` docstring table claiming `0.0001`). Non-exact restart occurs unless `tolerance != 0.01`, which enables pre-detection (`if (mag(tolerance_ - 0.01) > VSMALL)`). `wallFunctionCoefficients` defaults are `kappa = 0.41`, `E = 9.8`. | `/usr/lib/openfoam/openfoam2512/src/TurbulenceModels/turbulenceModels/derivedFvPatchFields/wallFunctions/nutWallFunctions/nutUSpaldingWallFunction/nutUSpaldingWallFunctionFvPatchScalarField.{H:77-111, C:58-89, 141-190, 255-260}`, `wallFunctionCoefficients.C:52-55` | **Verified** |
| OpenFOAM v2512 `SpalartAllmaras` & `yPlus` coupling | `SpalartAllmarasBase::correctNut()` sets internal `nut_ = nuTilda_ * fv1` and calls `nut_.correctBoundaryConditions()`, invoking `nutUSpaldingWallFunction::calcNut()` on wall patches while `0/nuTilda` remains `fixedValue; value uniform 0;`. `functionObjects::yPlus::execute()` (`useWallFunction_ = true` default) detects `isA<nutWallFunctionFvPatchScalarField>` and evaluates `nutWallPatch->yPlus()` (`y * calcUTau(mag(Uw.snGrad())) / nuw`). | `/usr/lib/openfoam/openfoam2512/src/TurbulenceModels/turbulenceModels/Base/SpalartAllmaras/SpalartAllmarasBase.C:177-189, 365-391`, `src/functionObjects/field/yPlus/yPlus.C:101, 165-171` | **Verified** |
| Case-lint parity check | `foam-dict-lint.py` enforces 24-entry `TYPES_ALLOWED` and 4-entry `LIBS_ALLOWED`; `SolverLauncherSecurityTests.M4_LintTypesAllowedParity` asserts `lintTypes.SetEquals(OpenFoamCaseEmitter.TypesAllowed)` and `Equal(24, lintTypes.Count)`. | `cases/tools/foam-dict-lint.py:32-44`, `tests/CfdWorkbench.Analysis.Tests/SolverLauncherSecurityTests.cs:108-118` | **Verified** |
| Mesh gate & resume gate | `MeshGateEvaluator` checks geometric/layer rules 1–5 independently of `WallTreatment`, then gates stationary $y^+$ (`WallResolved`: `p95 <= 1.0`, `max <= 2.0`; `WallFunction`: `WallFunctionFeasible`, `min >= 30`, `max <= 100`, `pts >= 15`). `CfdResumeGate.Rejudge` currently marks any `WallTreatment != WallResolved` as `IsScreenOnly = true`. | `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs:56-205`, `src/CfdWorkbench.Analysis/CfdRun/CfdResumeGate.cs:22-25` | **Verified** |
| `FR-160` `1.00 µm` survey & tip hold | At `1.00 µm`, `example.foil` (`68.33°`) and `tapered.foil` (`69.92°`) pass `checkMesh` via `HeldH1 = 1.15 µm` within `±8 mm` of `y_tip`, while the `seed 82` 32-wing survey drops from `16 / 32` (`1.15 µm`) to `11 / 32` (`1.00 µm`). Tip-corner `y+ max` on `tapered.foil` at `25 kn`, `24.5 °C` fresh, `+10°` is projected at `2.07 ± 0.10` (**Inferred**). | `docs/proof/fr160-envelope/README.md:36-98`, `docs/notes/rulings.md:2956-2984` (Ruling 361) | **Verified** (survey) / **Inferred** (`+10°` `y+ max`) |
| `R1` baseline & `FR-086` uncertainty band | `R1` (`8444f0fa`: `example.foil`, `25 kn`, `25 °C` salt, `3°`, `1.15 µm`, `6,277,509` cells) passed `Converged` at iter `951` with `Cl = 0.193155`, `Cd = 0.0120105`, `y+ p95 = 0.929`, `y+ max = 1.826`. `FR-086` fine-mesh GCI (`72db79ae / 50d53208 / dce87dfa`) established `U(Cd) = ±6.8%` at assumed order `p = 1, Fs = 3` (`±3.2%` at `p = 2, Fs = 3`). | `docs/proof/fr082-warm-water/README.md:119-137`, `docs/proof/fr086-grid-study/README.md:19, 130-143` | **Verified** |

---

## 1. Activation trigger and governance gate (`IO1`, Rulings 358 §5 & 361 §2)

### 1.1 Exact trigger condition (no speculative activation)

Per Ruling 361 §1–§2 (`IO1`: measure before changing physics), `1.00 µm` wall-resolved (`y+ p95 <= 1.0`, `y+ max <= 2.0`) remains the primary Wave-2 path. This contingency triggers **if and only if**:

1. The Wave-2 fail-fast probe **`t245_a10`** (`tapered.foil`, `25 kn`, `24.5 °C` fresh water, `X = 1.4244 × 10⁷ m⁻¹`, `α = +10°`, `1.00 µm` mesh) — or any subsequent `1.00 µm` run in the 9-run `FR-160` warm-water envelope matrix — **meets iterative convergence** (`CfdRunStateMachine` equation residuals `<= 1e-5` and `Cl`/`Cd` window half-bands + `DriftToCome` within caps before `MaxIterations`), **AND**
2. Fails `MeshGateEvaluator` stationary $y^+$ checks on **either**:
   - **`1.0 < y+ p95 <= 2.0`** (area-weighted over `wing`), **or**
   - **`y+ max > 2.0`** (and `<= 3.5`, e.g., inside the `±8 mm` `HeldH1 = 1.15 µm` tip-corner strip).

### 1.2 Four-step mandatory activation gate

No worker may self-activate `SpaldingAllYPlus` on live product surfaces. Switching the warm-water high-`X` branch requires all four steps in order:

1. **Checkpoint & DR:** `t5-cfd-validation` saves the triggering run record, pauses remaining `1.00 µm` runs, and posts a Decision Request to `owner-carbon` reporting exact measured `y+ p95`, `y+ max`, peak-face `(x, y, z)` coordinates, `Cl`, and `Cd`.
2. **CFD-lens Adversary sign-off:** Independent CFD-lens review of this specification and the isolated opt-in emitter spike (`t7-spalding-contingency` Commit 2).
3. **Paired `R1` (`8444f0fa`) 3D equivalence proof (§5):** Live 16-rank solve of the `R1` point on the identical `1.15 µm` mesh (`6,277,509` cells) under `SpaldingAllYPlus`, proving `|ΔCd| / Cd_R1 < 6.8%` (`FR-086` order-1 uncertainty band) with `ΔCl` recorded and all gate/convergence checks met.
4. **Explicit Owner ruling:** `owner-carbon` rules to admit the code branch, activate `MeshGateEvaluator`'s `SpaldingAllYPlus` thresholds (bumping `MeshGateEvaluator.EvaluatorVersion` under `FR-122`), cap `StructuredWingMesh.FirstLayerHeightFor` at `1.15 µm` (`16 / 32` survey pass rate vs `11 / 32` at `1.00 µm`), and re-run the warm-water matrix points required for `RunSetupRefusals` unlock.

---

## 2. End-to-end surface list (`E7`)

If activated by Owner ruling after §1.2 clears, the change reaches every dependent surface below with zero dual definitions (`DM7`):

```
TypedCaseModel.WallTreatmentKind (Core)
  ├── WallResolved (default, index 0) ──► OpenFoamCaseEmitter (EffectiveRevision = 3; 0/nut calculated; 100% bit-identical hashes)
  ├── SpaldingAllYPlus (opt-in / high-X) ► OpenFoamCaseEmitter (EffectiveRevision = 4; 0/nut nutUSpaldingWallFunction on wing + tipCap)
  └── WallFunction (existing) ──────────► OpenFoamCaseEmitter refuses CFD-UNSUPPORTED-BC (unchanged)
        │
        ├──► cases/tools/foam-dict-lint.py + OpenFoamCaseEmitter.TypesAllowed (25-entry TYPES_ALLOWED parity)
        ├──► Su2CaseEmitter.EmitConfigFiles (refuses SpaldingAllYPlus with CFD-UNSUPPORTED-BC; SU2 uses wall-resolved markers)
        ├──► MeshGateEvaluator.EvaluateMeshGate (branch = "spalding-all-yplus": y+ p95 <= 2.0, y+ max <= 3.5; rules 1–5 unchanged)
        ├──► CfdResumeGate.Rejudge (rejudges SpaldingAllYPlus stationary y+ alongside WallResolved; EvaluatorVersion checked per FR-122)
        ├──► CfdOutputHarvester.HarvestOpenFoam (unchanged: OpenFOAM yPlus.C dispatches nutWallPatch->yPlus() automatically)
        └──► CfdCaseModels.WingRun / RunSetupRefusals (post-ruling only: selects SpaldingAllYPlus + 1.15 µm where wall-resolved 1.00 µm trips §5(b))
```

---

## 3. OpenFOAM ESI v2512 dictionary, revision, and case-lint specification

### 3.1 Exact `0/nut` boundary dictionary with `SpalartAllmaras`

For `TurbulenceModel == TurbulenceModelKind.SpalartAllmaras` and `WallTreatment == WallTreatmentKind.SpaldingAllYPlus`, `OpenFoamCaseEmitter` emits `0/nut` as:

```foam
FoamFile
{
    version     2.0;
    format      ascii;
    class       volScalarField;
    object      nut;
}

dimensions      [0 2 -1 0 0 0 0];
internalField   uniform 0;

boundaryField
{
    farfield
    {
        type            calculated;
        value           uniform 0;
    }
    wing
    {
        type            nutUSpaldingWallFunction;
        maxIter         100;
        tolerance       1e-07;
        value           uniform 0;
    }
    tipCap
    {
        type            nutUSpaldingWallFunction;
        maxIter         100;
        tolerance       1e-07;
        value           uniform 0;
    }
    symmetry
    {
        type            symmetryPlane;
    }
}
```

*(For `MeshGenerator.CfMesh` or `Gmsh`, `symmetry` rewrites `symmetryPlane` to `symmetry` as today at `OpenFoamCaseEmitter.cs:156-162`; for 2D `SectionCase` where `model.Section is not null`, `tipCap` is omitted and `symmetry` rewrites to `frontAndBack { type empty; }` at `OpenFoamCaseEmitter.cs:150-155`.)*

#### Grounded OpenFOAM v2512 rationale for every entry

1. **Why `maxIter 100; tolerance 1e-07;` is mandatory (Verified OpenFOAM v2512 defect trap):**
   - In `nutUSpaldingWallFunctionFvPatchScalarField.C:257-258`, the dictionary constructor compiles with `maxIter_(dict.getOrDefault<label>("maxIter", 10))` and **`tolerance_(dict.getOrDefault<scalar>("tolerance", 0.01))`** (contradicting the `.H:88` comment table that states `0.0001`). A `1%` relative error on friction velocity $u_\tau$ permits up to `2%` Newton truncation jitter on $\tau_w = \rho u_\tau^2$ — over a quarter of `FR-086`'s `6.8%` `Cd` band and larger than `CdHalfBandCap = 2e-4` (`~1.7%` of `Cd`).
   - Furthermore, `calcNut()` (`nutUSpaldingWallFunctionFvPatchScalarField.C:67-88`) seeds Newton-Raphson from the prior face `nutw` (`ut = sqrt((nutw + nuw) * magGradU)`, line `142`), making `startFrom latestTime` restarts non-exact unless `Foam::mag(tolerance_ - 0.01) > VSMALL`, which activates OpenFOAM's pre-detection check. Setting `maxIter 100; tolerance 1e-07;` (matching OpenFOAM's own header recommendation at `.H:108-110`) bounds relative $u_\tau$ Newton error below `10⁻⁷` and guarantees deterministic checkpoint restart (`CfdResumeGate`).
2. **Why `value uniform 0;` is mandatory:**
   - `nutUSpaldingWallFunctionFvPatchScalarField` derives from `nutWallFunctionFvPatchScalarField` → `fixedValueFvPatchScalarField` (`nutWallFunctionFvPatchScalarField.H:89, .C:119`), whose dictionary constructor requires `value`. Initializing `value uniform 0;` seeds iteration-1 `calcUTau` cleanly from pure laminar shear `ut = sqrt(nuw * magGradU)`.
3. **Why both `wing` and `tipCap` are emitted (`StructuredWingMesh` vs split-patch compatibility):**
   - In `StructuredWingMesh.cs:296, 869, 886` (as well as `GmshCase.cs:171`, `CfMeshSurface`, and `snappyHexMeshDict`), `constant/polyMesh/boundary` defines exactly 3 patches (`wing`, `symmetry`, `farfield`), placing **both** the wing skin (`c < nCC, side == 0`) and the flat tip cap (`c >= nCC, a == kTip`) onto `wing` (`type wall; inGroups 1(wall);`). Thus `wing` alone already governs 100% of wing-skin and tip-cap faces — including the `±8 mm` `HeldH1 = 1.15 µm` tip-corner strip where `y+ max` peaks.
   - In OpenFOAM v2512 `GeometricBoundaryField::readField` (`GeometricBoundaryField.C:199-224`), literal patch entries are resolved via `bmesh_.findPatchID(dEntry.keyword())`: when `tipCap` is absent from `polyMesh/boundary` (`patchi == -1`), OpenFOAM skips `tipCap` without instantiating `PatchField::New` (so `nutWallFunction::checkType()` is not invoked on a missing patch) and returns cleanly once `farfield`, `wing`, and `symmetry` decrement `nUnset` to `0`.
   - When a multi-patch mesh (e.g., a rounded-tip or coupon mesher) splits `tipCap` into its own `wall` patch in `constant/polyMesh/boundary`, `0/nut` immediately binds `nutUSpaldingWallFunction` to both `wing` and `tipCap`. *(Invariant: any future mesher that adds a `tipCap` patch to `constant/polyMesh/boundary` must simultaneously emit `tipCap` in `0/U` as `noSlip`, `0/p` as `zeroGradient`, `0/nuTilda` as `fixedValue; value uniform 0;`, and `system/controlDict` `patches (wing tipCap);` so `nUnset == 0` holds across all fields and `forceCoeffs` / `yPlus` / `wingYPlus` integrate both wall patches.)*
4. **Coupled `SpalartAllmaras` fields and `KOmegaSst` fail-closed guard:**
   - **`0/U` (`noSlip`), `0/p` (`zeroGradient`), and `0/nuTilda` (`fixedValue; value uniform 0;`) remain unchanged.** In Spalart-Allmaras (`SpalartAllmarasBase.C:177-189, 365-391`), the exact wall condition for the transported variable is $\tilde{\nu}_w = 0$ across all $y^+$ ($\tilde{\nu} = \kappa u_\tau y$ near the wall). At the end of `SpalartAllmarasBase::correct()`, `correctNut()` sets internal `nut_ = nuTilda_ * fv1(chi)` and invokes `nut_.correctBoundaryConditions()`, replacing wall-face `nut_w` with Spalding's $\max(0, u_\tau^2 / |\nabla_n U|_w - \nu_w)$.
   - **`wallFunctionCoefficients` parity:** OpenFOAM v2512's default `kappa = 0.41` and `E = 9.8` (`wallFunctionCoefficients.C:52-55`) match `SpalartAllmaras`'s $\kappa = 0.41$; no coefficient override is emitted.
   - **Harvester compatibility:** `functionObjects::yPlus::execute()` (`yPlus.C:165-171`) dispatches `nutWallPatch->yPlus()` (`y * calcUTau / nuw`) automatically on `nutUSpaldingWallFunction` patches, and `wallShearStress` / `forceCoeffs` read `devReff()` with the Spalding-updated `nuEff = nu + nut_w`. `CfdOutputHarvester.HarvestOpenFoam` requires **zero** parser changes.
   - **Turbulence-model scope guard:** If `model.WallTreatment == WallTreatmentKind.SpaldingAllYPlus` and `model.TurbulenceModel != TurbulenceModelKind.SpalartAllmaras` (e.g., `KOmegaSst`, which would require `omegaWallFunction`/`kqRWallFunction` not covered by Ruling 358 §5) — or if `Su2CaseEmitter.EmitConfigFiles` is called with `WallTreatment != WallTreatmentKind.WallResolved` — emission refuses fail-closed with `ContractError("CFD-UNSUPPORTED-BC", ...)`.

### 3.2 `OpenFoamCaseEmitter` revision and `WallResolved` hash invariance (`FR-076`, Ruling 347 item 9)

To guarantee that pre-staging (and, if needed, branch-scoped activation) **never moves a single existing `WallResolved` case hash or run key**:

1. **`WallTreatmentKind` enum (`TypedCaseModel.cs:7`):**
   ```csharp
   public enum WallTreatmentKind { WallResolved, WallFunction, SpaldingAllYPlus }
   ```
   `WallResolved` remains index `0` and the default parameter on `TypedCaseModel` and `MeshGateOptions`.
2. **Branch-keyed emitter revision (`OpenFoamCaseEmitter.cs` & `TypedCaseModel.cs:216`):**
   - `OpenFoamCaseEmitter.Revision` stays `3` (the `WallResolved` solve template revision, keeping `CaseRevisionTests` pin `"solve r3 717f751669fc78bf"` untouched).
   - Add `public const int SpaldingRevision = 4;` and:
     ```csharp
     public static int EffectiveRevision(WallTreatmentKind wallTreatment) =>
         wallTreatment == WallTreatmentKind.SpaldingAllYPlus ? SpaldingRevision : Revision;
     ```
   - `TypedCaseModel.ComputeCaseModelHash()` records `["emitterRevision"] = OpenFoamCaseEmitter.EffectiveRevision(WallTreatment)` alongside `["wallTreatment"] = WallTreatment.ToString()`.
   - **Invariance proof:** For every `WallResolved` case, `EffectiveRevision(WallResolved) == 3`, `"wallTreatment" == "WallResolved"`, and every byte of every emitted dictionary (`0/nut` included) is 100% bit-identical to `main` (`d07c881c`). All saved `WallResolved` run keys, `ComputeCaseModelHash()`, and `ComputeMeshHash()` (including all `14 / 14` pinned cases in `MeshHashInvarianceTests`) remain unchanged. Every `SpaldingAllYPlus` case carries `"emitterRevision": 4` and `"wallTreatment": "SpaldingAllYPlus"`, producing a distinct `runKey` that can never collide with a `WallResolved` run and pinning its own template under `CaseRevisionTests` if promoted to `main`.

### 3.3 Case-lint allowlist (`M4`) changes and security check

- **Single token addition (`24 → 25` entries):** Append `"nutUSpaldingWallFunction"` in lockstep to:
  1. `OpenFoamCaseEmitter.TypesAllowed` (`src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:21`);
  2. `TYPES_ALLOWED` in `cases/tools/foam-dict-lint.py:40`;
  3. `SolverLauncherSecurityTests.M4_LintTypesAllowedParity` (`tests/CfdWorkbench.Analysis.Tests/SolverLauncherSecurityTests.cs:117`, updating count assertion `24 → 25` while `lintTypes.SetEquals(emitterTypes)` enforces exact set equality).
- **Zero widening of dynamic-loading or directive controls:**
  - `nutUSpaldingWallFunction` is compiled into core `libturbulenceModels.so`, which `simpleFoam` already links at startup; **`LIBS_ALLOWED` remains strictly `{"forces", "utilityFunctionObjects", "fieldFunctionObjects", "sampling"}`** (4 entries, unchanged).
  - All 7 token-stream security rules in `foam-dict-lint.py` (no `#` directives, no quoted regex keywords, no `coded*` / `*Libs` / `systemCall` / `*Switches`, `runTimeModifiable false` mandatory in `system/controlDict`, no `$`/`~`/`/`/`..` path escapes) and `SolverLauncher` `M1` `HOME` `allowSystemOperations 0` remain completely intact.

---

## 4. `MeshGateEvaluator` and `CfdResumeGate` wall-law branch specification

### 4.1 Stationary $y^+$ thresholds for `WallTreatmentKind.SpaldingAllYPlus`

When activated, `MeshGateEvaluator` (`src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs`) adds two constants and a third stationary $y^+$ branch (`Branch = "spalding-all-yplus"`):

| Constant / Check | `WallResolved` (today) | `SpaldingAllYPlus` (contingency) | `WallFunction` (high-$Re$ log-layer) |
|---|---|---|---|
| `Branch` label | `"wall-resolved"` | `"spalding-all-yplus"` | `"wall-function"` |
| Area-weighted `YPlusP95` | `<= 1.0` (required finite) | **`<= 2.0`** (`SpaldingYPlusP95Limit = 2.0`, required finite) | not gated (`YPlusMin >= 30.0`) |
| Global `YPlusMax` | `<= 2.0` (required finite) | **`<= 3.5`** (`SpaldingYPlusMaxLimit = 3.5`, required finite) | `<= 100.0` (required finite) |
| `WallFunctionFeasible` / `15` log-layer points | not applicable | **not applicable** (`1.15 µm` viscous-sublayer mesh) | required (`y+ >= 30`, `pts >= 15`) |
| Geometric, topological, domain, prism-layer, & STL checks (sections 1–5) | **100% enforced** | **100% enforced, zero relaxation** | **100% enforced** |

#### Fluid-mechanics and SA-blending justification for `y+ p95 <= 2.0` and `y+ max <= 3.5`

In Spalding's law (`kappa = 0.41`, `E = 9.8`, `nutUSpaldingWallFunctionFvPatchScalarField.C:152-160`), the exponential series cancels linear, quadratic, and cubic terms, so departure from the exact linear sublayer $u^+ = y^+$ enters only at **fourth order** $\frac{1}{24 E}(\kappa u^+)^4$, while Spalart-Allmaras internal eddy-viscosity damping $f_{v1}(\chi) = \chi^3 / (\chi^3 + C_{v1}^3)$ ($C_{v1} = 7.1$, $\chi \approx \kappa y^+$) suppresses internal $\nu_t$ cubically (**Verified arithmetic**):

| First-cell $y^+$ | Spalding $u^+$ | Sublayer departure $(y^+ - u^+)/y^+$ | Wall effective viscosity $\nu_{\text{eff},w} / \nu = y^+ / u^+$ | SA $\chi \approx \kappa y^+$ | SA internal damping $f_{v1}(\chi)$ | Physical regime |
|---|---|---|---|---|---|---|
| `0.929` (`R1` p95) | `0.92890` | `0.010%` | `1.00010` | `0.381` | `0.00015` (`0.015%`) | Deep viscous sublayer |
| `1.000` (WR p95 cap) | `0.99987` | `0.013%` | `1.00013` | `0.410` | `0.00019` (`0.019%`) | Deep viscous sublayer |
| **`2.000` (Spalding p95 cap)** | **`1.99772`** | **`0.114%`** | **`1.00114`** | **`0.820`** | **`0.00154` (`0.15%`)** | **Viscous sublayer** |
| **`3.500` (Spalding max cap)** | **`3.47598`** | **`0.686%`** | **`1.00691`** | **`1.435`** | **`0.00819` (`0.82%`)** | **Upper viscous sublayer ($< 1\%$ blend)** |
| `5.000` (rejected) | `4.89097` | `2.181%` | `1.02229` | `2.050` | `0.02350` (`2.35%`) | Buffer-layer onset ($5 < y^+ < 30$) |

- **Why `y+ max <= 3.5` (and never buffer-layer $5 < y^+ < 30$):**
  1. Below $y^+ = 3.5$, every single wall face on the wing and tip cap remains strictly inside the viscous sublayer ($y^+ < 5$): Spalding $\nu_{t,w} / \nu < 0.7\%$ and SA internal $f_{v1} < 0.82\%$, avoiding the $5 < y^+ < 30$ buffer layer where all-purpose wall functions incur `2–10%` skin-friction blending error under 3D pressure gradients.
  2. On the `1.15 µm` structured mesh (`16 / 32` survey coverage) at the worst `FR-160` base-envelope point (`25 kn`, `24.5 °C` fresh, `X = 1.4244 × 10⁷ m⁻¹`, `α = +10°`), scaling from `R1`/`R2` (`8444f0fa` / `fbf7c494`: `y+ p95 = 0.929 / 0.908`, tip-corner `y+ max = 1.826 / 1.885`) yields `y+ p95 ≈ 1.08 <= 2.0` and tip-corner `y+ max ≈ 2.20 <= 3.5` (**Inferred** from `h · X^0.93 · 1.0516^(7/3)`), accommodating localized tip-corner vortex acceleration while refusing any mesh that drifts into the buffer layer.
- **Unchanged geometric checks:** Every check in `MeshGateEvaluator.cs:80-166` (`MinCellVolume > 0`, `InvalidFaces == 0`, `ZeroAreaFaces == 0`, `OpenCells == 0`, non-report-only `FailedCheckMeshCount == 0`, `MinFaceWeight >= 0.05`, `MaxNonOrthogonalityDeg <= 70.0°`, `MaxInternalSkewness <= 4.0`, `MaxBoundarySkewness <= 20.0`, structured local/bulk determinants `>= 0.15` / `> 0.30`, `UpstreamChords >= 10`, `DownstreamChords >= 20`, `LayerExpansionRatio <= 1.2`, `>= 20` prism layers on `>= 95%` and `>= 10` prism layers on `100%` globally and per region, wing STL area `<= 1%` and bounding box `<= 0.3 mm`) is 100% preserved.

### 4.2 `CfdResumeGate` and `FR-122` checkpoint compatibility

- Unlike `WallTreatmentKind.WallFunction` (which requires `WallFunctionLayerPoints`, absent from `CfdRunRecord`), `SpaldingAllYPlus` gates stationary $y^+$ purely on `(YPlusP95, YPlusMax)`.
- On activation, `CfdResumeGate.Rejudge` (`src/CfdWorkbench.Analysis/CfdRun/CfdResumeGate.cs:24`) admits `options.WallTreatment is WallTreatmentKind.WallResolved or WallTreatmentKind.SpaldingAllYPlus`, rejudging `YPlusP95` and `YPlusMax` against the active branch's thresholds while preserving all prior geometric failures, and increments `MeshGateEvaluator.EvaluatorVersion` (`FR-122`) so pre-activation gate records are never silently mixed with post-activation resumes.

---

## 5. Pre-registered paired `R1` (`8444f0fa`) acceptance protocol (`|ΔCd| < 6.8%`)

Before `owner-carbon` unlocks any `SpaldingAllYPlus` gate threshold or warm-water refusal limit (Ruling 358 §5), one paired 3D validation run (`R1_spalding`) must be executed against the committed wall-resolved baseline **`R1` (`8444f0fa`)** under pre-registered pass/fail rules that cannot be loosened after observation.

### 5.1 Experimental control (single independent variable)

| Parameter | Baseline `R1` (`8444f0fa`, committed) | Paired `R1_spalding` (acceptance test) | Control status |
|---|---|---|---|
| Foil geometry | `example.foil` (`cfd-run run example`) | `example.foil` (identical `SurfaceHash`) | **Held identical** |
| Speed & angle | `25 kn` (`12.861111 m/s`), `α = 3.0°`, depth `0.5 m` | `25 kn` (`12.861111 m/s`), `α = 3.0°`, depth `0.5 m` | **Held identical** |
| Water (`IttcWater.csv`) | Salt (`35 g/kg`), `25 °C`, `ν = 9.3713 × 10⁻⁷ m²/s` (`X = 1.37239 × 10⁷ m⁻¹`) | Salt (`35 g/kg`), `25 °C`, `ν = 9.3713 × 10⁻⁷ m²/s` (`X = 1.37239 × 10⁷ m⁻¹`) | **Held identical** |
| Structured mesh | `StructuredWingMesh.Revision = 4`, `FirstLayerHeightMeters = 1.15 µm` (`6,277,509` cells) | Identical `1.15 µm` mesh (**`ComputeMeshHash()` bit-identical to `8444f0fa`**) | **Held bit-identical** |
| Turbulence & schemes | `SpalartAllmaras`, `0/nuTilda = 0`, `fvSchemes` full `corrected`, `16` MPI ranks | `SpalartAllmaras`, `0/nuTilda = 0`, `fvSchemes` full `corrected`, `16` MPI ranks | **Held identical** |
| Convergence stop rule | `StopResidual = 1e-5`, `ClHalfBandCap = 1e-3`, `CdHalfBandCap = 2e-4`, `StopToleranceShare = 0.025`, `window = 200`, `MaxIterations = 2000` | Identical `BuildStopRule` parameters and `DriftToCome` harvester criterion | **Held identical** |
| **Wall treatment (`0/nut`)** | `WallResolved` (`EffectiveRevision = 3`; `wing { type calculated; value uniform 0; }`) | **`SpaldingAllYPlus` (`EffectiveRevision = 4`; `wing` + `tipCap` `nutUSpaldingWallFunction; maxIter 100; tolerance 1e-07; value uniform 0;`)** | **Sole varied input** |

### 5.2 Measured `R1` (`8444f0fa`) reference numbers and pre-registered pass rules

From `docs/proof/fr082-warm-water/README.md:119-137`, baseline `R1` (`8444f0fa`) converged at iteration `951` (`residuals <= 3.4e-06`) with:
- **`Cd_R1 = 0.0120105`** (window half-band `2.2e-6`, `DriftToCome = 1.7e-5` [`0.142%`]);
- **`Cl_R1 = 0.193155`** (window half-band `3.2e-5`, `DriftToCome = 5.0e-4` [`0.259%`]);
- **`y+ p95 = 0.929`**, **`y+ max = 1.826`** (tip corner; rest of cap `1.673`, rest of wing `1.394`).

`R1_spalding` **PASSES** if and only if all five gates below hold simultaneously on the first run (no reruns with wider bands or higher iteration caps):

1. **Exact mesh-hash identity:** `R1_spalding.MeshHash == R1.MeshHash` (`6,277,509` cells; zero node displacement).
2. **Mesh & wall-law gate PASS:** `MeshGateEvaluator` passes on `SpaldingAllYPlus` (`y+ p95 <= 2.0`, `y+ max <= 3.5`, all geometric checks passed), with area-weighted `y+ p95` and region-split `y+ max` (tip corner / cap / wing via `docs/proof/fr077-speed-range/y-plus.py`) recorded beside `0.929` / `1.826`.
3. **Iterative convergence (`Converged` label):** Solve stops strictly below `2000` iterations via `runTimeControl`, meets `CfdRunStateMachine` three-part residual + `DriftToCome` criteria (`TurbulenceBoundingCountInWindow == 0`), and earns the `LAB-01` `Converged` label.
4. **Drag equivalence inside `FR-086` order-1 uncertainty band (Ruling 358 §5, Ruling 353):**
   $$\frac{|C_{d,\text{Spalding}} - 0.0120105|}{0.0120105} < 0.068 \quad (6.8\%, \text{ i.e. } |\Delta C_d| < 8.167 \times 10^{-4})$$
   where `6.8%` is `FR-086`'s fine-grid GCI at assumed order `p = 1, Fs = 3` (`docs/proof/fr086-grid-study/README.md:19, 138`). Diagnostic comparison against `FR-086`'s `p = 2` band (`±3.2%`) and `R1`'s iterative creep (`0.142%`) must be reported alongside the primary `6.8%` gate. *(Physical expectation at `y+ p95 = 0.929`, where $\nu_{\text{eff},w}/\nu = 1.00010$ over 95% of wall area and `<= 1.0009` at `y+ max = 1.826`: `|ΔCd| / Cd_R1` is expected to lie well below `1%`, **Inferred**; a shift approaching several percent at `y+ p95 = 0.929` would signal a solver/BC anomaly and must be investigated by the CFD lens even if `< 6.8%`.)*
5. **Lift and wall-shear ledger:** Record `Cl_Spalding`, `ΔCl = Cl_Spalding - 0.193155`, `|ΔCl| / 0.193155` (`FR-086` did not quantify `Cl` GCI because medium-to-fine `|e21| = 3e-6` lay below iterative noise; report `|ΔCl|` against `R1`'s `DriftToCome = 5.0e-4`), iteration count delta (`iter_Spalding - 951`), and `wallShearStress.dat` min/max vector bounds in `docs/proof/fr160-envelope/README.md` for `owner-carbon`'s activation ruling.

---

## 6. Two-commit repository delivery discipline (Ruling 362 §1)

1. **Commit 1 (`SHA_DOC`, `--docs-only` joinable onto `main`):** Contains **only** `docs/design/spalding-wall-law-fallback.md`, `docs/design/spalding-wall-law-fallback.html`, and derived `docs/` index metadata (`docs-graph.py derive`), verified green by `python tools/check-docs.py` (`tools/join-ring.sh` evaluates `RING-SKIPPED docs-only` so zero C# builds or test suites run alongside active 16-rank WSL `simpleFoam`).
2. **Commit 2 (`SHA_SPIKE`, isolated on `t7-spalding-contingency` branch, NEVER merged unless §1.1 triggers and `owner-carbon` rules):** Pre-builds opt-in `WallTreatmentKind.SpaldingAllYPlus` in `TypedCaseModel.cs` + `OpenFoamCaseEmitter.cs` (+ `Su2CaseEmitter.cs` refusal guard and `foam-dict-lint.py` 25-entry `TYPES_ALLOWED` parity), verified under `-m:2` and `< 5 s` `CFD_TEST_ONLY` unit tests proving:
   - **100% `WallResolved` invariance:** Default `WallResolved` emitted files, `OpenFoamCaseEmitter.Revision` (`3`), `ComputeCaseModelHash()`, `ComputeCaseKey()`, and all `14 / 14` checked `ComputeMeshHash()` values are bit-identical;
   - **`SpaldingAllYPlus` emission & real lint oracle:** Emits `nutUSpaldingWallFunction` (`maxIter 100; tolerance 1e-07; value uniform 0;`) on `wing` and `tipCap` (3D) / `wing` (2D), bumps `EffectiveRevision` to `4` (producing a disjoint `runKey`), refuses `KOmegaSst + SpaldingAllYPlus` with `CFD-UNSUPPORTED-BC`, and exits `0` under real `python cases/tools/foam-dict-lint.py`.

## Correction note, 2026-12-29 (Rulings 388 and 393)

On the coefficients of R1 (`8444f0fa`, first cell 1.15 um) that this design uses as its baseline. The mesh of a first cell under 1.25 um changed under revision 4 in the commits `21b65e32`, `f8f7ac5b`, `d356c714`, `6fc4d70c`, `0689d6e2` (2026-12-16) and `5faec03f` (2026-12-19), so the revision number alone does not name the mesh. Generator state not recorded in this document. The note at the end of `docs/proof/fr082-warm-water/README.md` says what is known of the build. No number is withdrawn, and no line above is changed.
