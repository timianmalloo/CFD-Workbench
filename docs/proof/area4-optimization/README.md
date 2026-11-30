---
id: proof-area4-optimization
title: "Proof Pack: Area 4 Local Optimization Loop (Wave 14)"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: implementation
tags: [proof, area-4, optimization, vlm, pareto, testing, wave-14]
links:
  - { to: design-local-optimization, rel: implements }
  - { to: spec-cfd-workbench-v1, rel: implements }
  - { to: plan-area4-optimization-and-guided-ai, rel: relates-to }
review-by: "2027-02-28"
summary: >-
  Verification proof pack for the Area 4 local multipoint optimization loop across Core, Analysis,
  CLI, and Desktop: full TESTS-GREEN run (2,485 passed, 0 failed), 5/5 live mutants killed, 6/6
  static gates clean, and formal independent Adversary PASS verdict clearing all vetoes.
---

# Proof Pack: Area 4 Local Optimization Loop (Wave 14)

## 1. Scope & Contract Proven
Implements the local-tier multipoint optimization loop defined in [docs/design/local-optimization.md](../../design/local-optimization.md) and [docs/specs/cfd-workbench-v1.md](../../specs/cfd-workbench-v1.md) §A5.9 (`XS-02`, `XS-03`, `RES-05`, `CAND-01`, `COMMIT-01`, `LAB-01`):

- **Core (`cfdw-project-2`):** `OptimizationRecord.cs` (`OptimizationExperiment`, `OptimizationDefinition`, `OptimizationEvaluation`, `OptimizationCandidate`, BLAKE3 `DefinitionHash`, `FoilDslBase64Chunks`), `FoilSource.PatchControlValues` (unit-scaled for `m`/`cm`/`mm` above `Grammar`), `FoilSource.MasterCurveControls` (exposing `IsLocked` for `root_mirror` & `freeze`), and atomic undoable `AuthoringSession.HandoffOptimizationCandidate`.
- **Analysis:** `OptimizationValidator` (exact Spec A5.9 single-point & frozen-thickness refusals, `optimize.undersampled` advisory, `root_mirror`/`freeze` lock exclusion), `OptimizationEngine` (deterministic seeded LHS + Hooke–Jeeves pattern search, `FindAlpha` per-point load solve with wind-axis lift, `A_cav` with `k=10` and mandatory A5.9 provenance note, structural proxies, infeasible never scored `0`, single `PanelMethod.Solve` reuse per station), `OptimizationService` (`OPT-ALREADY-RUN` guard, cancellation preserving partial evaluations), and `OptimizationProjection` (Pareto + Parallel Coordinates).
- **CLI:** `optimize preview`, `optimize run --out`, `inspect --optimizations` (`OPT-SPEC-JSON` malformed JSON handling, explicit `"hRef": null` preservation).
- **Desktop (Area 4 `4. Optimize` sub-tab):** `OptimizeWorkspaceView`, `ParetoChart`, `ParallelCoordsChart`, `SweepController`, `WorkbenchController` (zero `Run` button in setup, per-instance `RadioButton.GroupName`s + `OnDetachedFromVisualTree`, `Accept into CAD` single undoable revision, Light/Dark/HighContrast tokens, zero `LAB-01` hits).

## 2. Full Integrated Test Suite (`TESTS-GREEN`)
Command: `bash tools/run-tests.sh` (Release, clean build + all 4 C# xUnit v3 harnesses + Python `unittest`):

| Project / Suite | Passed | Skipped | Failed | Exit |
|---|---:|---:|---:|---:|
| `CfdWorkbench.Core.Tests` (incl. `T-OPT-01`, `T-OPT-04`, `HandoffCandidate`) | 1,046 | 7 | 0 | `0` |
| `CfdWorkbench.Analysis.Tests` (incl. `T-OPT-02`, `T-OPT-03`, `T-OPT-05`, `T-OPT-06`, `T-OPT-07`, `Architecture`) | 362 | 1 | 0 | `0` |
| `CfdWorkbench.Desktop.Tests` (incl. `T-OPT-09`, `T-OPT-10` in `--optimize`, `--sweeps`, `--ui-p0`, all real-display partitions) | 1,016 | 1 | 0 | `0` |
| `CfdWorkbench.Cli.Tests` (incl. `T-OPT-08` `Cli_OptimizePreviewRunInspect_EndToEndParity`, `Cli_OptimizeSinglePoint_RefusedWithSpecA59String`) | 50 | 1 | 0 | `0` |
| Python `unittest` (`tests/test_*.py`) | 11 | 0 | 0 | `0` |
| **Total** | **2,485** | **10** | **0** | **`0` (`TESTS-GREEN 452 s`)** |

## 3. Live Mutation Testing (`5/5` Killed)
Each mutant was injected directly into production source, rebuilt, and verified killed by its owning red-first test, then cleanly reverted:

| Mutant | Injected Fault | Owning Test | Result |
|---|---|---|---|
| `M1_VerifyBypass` | `OptimizationRecords.Verify` returns `true` unconditionally | `OptimizationStore_SaveReopen_RoundTripAndTamperDetection` | **KILLED** (exit `1`) |
| `M2_SinglePointBypass` | `OptimizationValidator` permits `opCount == 1` | `OptimizationValidator_SinglePointRefused_ExactSpecA59String` | **KILLED** (exit `1`) |
| `M3_FrozenThicknessBypass` | `OptimizationValidator` skips unfrozen-thickness refusal | `OptimizationValidator_UnfrozenThicknessWithoutProxyRefused_ExactSpecA59String` | **KILLED** (exit `1`) |
| `M4_InfeasibleScoredZero` | `OptimizationEngine.Infeasible` sets `ObjectiveScalar = 0.0` | `OptimizationEngine_InfeasibleTipFloor_NeverScoredZero` | **KILLED** (exit `1`) |
| `M5_UnitScaleBypass` | `FoilSource.PatchControlValues` hardcodes `scale = 0` | `FoilSource_PatchControlValues_UpdatesOrdinatesCleanly` (`example.foil` `units mm`) | **KILLED** (exit `1`) |

## 4. Static & Policy Gates (`6/6` Clean)
- `py -3 docs/ai-forward-pack/scripts/xaml-token-lint.py src/CfdWorkbench.Desktop` → `clean - no XAML token findings` (exit `0`).
- `py -3 tools/check-event-subscribers.py` → `58 event(s), 4 allowed, 0 finding(s)` (exit `0`).
- `py -3 tools/store_subset.py` → `STORE-SUBSET ok: 116 store check(s) partitioned` (exit `0`).
- `py -3 tools/check-foildsl-spec-sync.py` → `foildsl spec sync ok` (exit `0`).
- `py -3 tools/check-proof-pii.py` → `PROOF-PII ok: 0 Windows user paths or machine SIDs` (exit `0`).
- `py -3 docs/ai-forward-pack/scripts/design-lint.py DESIGN.md --strict` → `clean - all token references resolve (0 warning(s))` (exit `0`).

## 5. Independent Adversary Verification
Audited independently by read-only Adversary Verifier (`e0eaffde-b963-44a6-ac4d-442e812b7cb1`):
- **Round 1:** `BLOCK` on Track A (`P0-A1` `UnitScale`, `P0-A2` `root_mirror`, `P1-A3` re-run guard, `P1-A4` wind-axis lift, `P1-A5` dangling KB link).
- **Round 2 (post-remediation + `UI-RADIO-GROUP-PINGPONG` fix):** **`VERDICT: PASS`**, **`CLEARS-THE-VETO: yes`** on all P0, P1, and P2 items verified directly on disk.

## 6. Reproducing This Proof
```bash
bash tools/run-tests.sh
py -3 docs/ai-forward-pack/scripts/xaml-token-lint.py src/CfdWorkbench.Desktop
py -3 tools/check-event-subscribers.py
py -3 tools/store_subset.py
py -3 tools/check-foildsl-spec-sync.py
py -3 tools/check-proof-pii.py
py -3 tools/check-docs.py
```
