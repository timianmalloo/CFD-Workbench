---
id: design-local-optimization
title: "Design: Area 4 — Local VLM/Strip Multipoint Optimization Loop (XS-02, RES-05, CAND-01, COMMIT-01)"
type: design
status: active
owner: "@timianmalloo"
phase: "design — Area 4 Optimization (Wave 14)"
tags: [optimization, experiment, area-4, vlm-strip, multipoint, pareto, parallel-coordinates, candidates, data-model, telemetry]
links:
  - { to: spec-cfd-workbench-v1, rel: implements }
  - { to: design-local-sweeps, rel: refines }
  - { to: adr-0010-one-placement-rule, rel: depends-on }
  - { to: adr-0011-analysis-run-storage, rel: refines }
  - { to: design-language, rel: depends-on }
  - { to: plan-area4-optimization-and-guided-ai, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-02-28"
summary: >-
  Build-ready design slice for the Area 4 local-tier multipoint Optimization loop (XS-02, XS-03, RES-05,
  CAND-01, COMMIT-01) over VLM + strip and Estimator tiers. Extends cfdw-project-2 additively via optional
  Envelope.Optimizations with BLAKE3 integrity, enforces exact spec A5.9 single-point and frozen-thickness
  refusal rules plus Garg 2017 A_cav <= 5e-4 cavitation-area constraint and Drela optimize.undersampled
  advisory, executes a seeded deterministic gradient-free search strictly over Core FoilDSL/Geometry/Placement
  authority, and surfaces Pareto + Parallel Coordinates + Table Twin + Candidate Provenance with explicit
  Accept-into-CAD handoff.
---

# Design: Area 4 — Local VLM/Strip Multipoint Optimization Loop

**Status:** Active (Wave 14 build basis). Implements `docs/specs/cfd-workbench-v1.md` §A5.9 (`XS-02`, `XS-03`, `RES-05`, `CAND-01`, `COMMIT-01`, `LAB-01`) alongside `docs/design/local-sweeps.md`.

## 0. Grounding & Verified Constraints

| Constraint / Code Fact | Source | Confidence |
|---|---|---|
| `Envelope` optional `cfdw-project-2` members checked by `Exact(root, [...], ["analysis", "setup", "experiments", "cfd", "notebook"])` | `src/CfdWorkbench.Core/AuthoringSession.cs:4060` | **Verified** |
| `RunRecord.Format` returns `cfdw-project-1` iff all optional sections are absent/empty | `src/CfdWorkbench.Core/RunRecord.cs:225-229` | **Verified** |
| `NativeProject.MaxBytes = 32_000_000` bytes and `<= 4,096` UTF-8 bytes per line | `src/CfdWorkbench.Core/AuthoringSession.cs:3993,4023` | **Verified** |
| `FoilSource.Parse` stores exact byte spans `curve.Ordinates[i].Start..End` for all 5 master curves (`leading`, `trailing`, `dihedral`, `twist`, `thickness`); `class Grammar` starts at L1360 | `src/CfdWorkbench.Core/FoilSource.cs:495-520,1360` | **Verified** |
| `ArchitectureTests.cs` bans `CfdWorkbench.Analysis` calling `ProfileAt`, `Cancel`, `Undo`, `Redo`, `Begin*`, `Update*`, `Apply*` on `CfdWorkbench.Core` | `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:14,32` | **Verified** |
| `Cavitation.Screen` / `Cavitation.ScreenWing` computes local `-Cp_min`, `sigma`, and `V_crit` per sampled station | `src/CfdWorkbench.Analysis/Cavitation.cs:31-109` | **Verified** |
| `NotebookCandidateRunner` demonstrates direct in-process `ProductWingMethod` + `PanelMethod` evaluation without polluting `Envelope.Analysis` | `src/CfdWorkbench.Analysis/Notebook/NotebookCandidateRunner.cs:16-160` | **Verified** |
| `SweepViewTests.cs` pins exact labels `"1. Sweep setup"`, `"2. Local queue"`, `"3. Polars"` on `SweepsWorkspaceView` | `tests/CfdWorkbench.Desktop.Tests/SweepViewTests.cs:350-354` | **Verified** |

---

## 1. Data Model (Settled First — DM1–DM18)

### 1.1 Bounded Context & Ubiquitous Language
Context **Experiment (Optimization)** referencing **Design** (`AcceptedId`, `SurfaceHash`) and optionally **Goal state** (`GoalStateId`, `ContentHash`) by identity.

| Term | Kind | Meaning |
|---|---|---|
| **OptimizationExperiment** | aggregate root, versioned | Immutable-once-Queued multipoint optimization definition, `BackendPin`, append-only `OptimizationEvent[]`, append-only `OptimizationEvaluation[]`, and designated Pareto `OptimizationCandidate[]`. |
| **OptimizationDefinition** | value object | `Tier` (`vlm-strip` \| `estimator`), `Algorithm` (`pattern-nelder-mead`), `DesignRef`, `GoalStateRef?`, `Water`, `OperatingPoints[]` (≥ 2, load-solved `ANA-05`), `Objectives[]` (`drag-ratio` \| `lift-to-drag` with positive normalized weights), `Constraints[]` (Goal constraints + `A_cav <= 5e-4, k=10`), `StructuralProxies[]` (`root-bending-moment` \| `integrated-bending-moment` \| `tip-twist`), `Variables[]` (`channel`, `vertexId`, `baselineValue`, `lowerBound`, `upperBound`, `frozen`), `RobustnessRule`, `MaxEvaluations` (≤ 120), `WallBudgetSeconds`, `Seed`. |
| **OptimizationEvaluation** | append-only fact | One deterministic evaluation of one design vector `x`: `EvaluationIndex` (`0` = baseline `x₀`), `Vector[]`, `SurfaceHash?`, `Feasible`, `RefusalCode?`, `ObjectiveScalar?` (`Σ w_k D_k/D_k(x₀)` or `−Σ w_k L/D`), `MinCriticalSpeedMps?` (`V_cav,min`), `MaxCavitationArea?` (`A_cav`), `MaxSuctionNegCp?`, `RootBendingMomentNm?`, `IntegratedBendingMomentNm?`, `PointMetrics[]`, `WallMs`. Non-computable designs carry `Feasible = false` and `ObjectiveScalar = null` (never zero). |
| **OptimizationCandidate** | append-only fact (`COMMIT-01`) | A Pareto-non-dominated feasible evaluation designated at run completion/cancel with `CandidateId`, `EvaluationIndex`, `LadderRung` (`vlm-strip-searched` for `vlm-strip`, which no higher tier has re-checked; `surrogate-candidate` for `estimator`; a stored `vlm-checked` from an earlier build reads as `vlm-strip-searched` and is not rewritten), `TerminationReason`, `EvaluationsUsed`, `SurfaceHash`, `FoilDslBase64Chunks[]` (`<= 1,024 B` chunks honoring `4,096 B/line`), and provenance summary. Never accepted geometry until explicit user handoff. |

### 1.2 Grain, Additivity & History Rules
- **Grain:**
  - `OptimizationExperiment`: one versioned optimization definition (`id` UUID v4; `(seriesId, version)` unique).
  - `OptimizationEvaluation`: one evaluated design vector inside one experiment (`(experimentId, evaluationIndex)` contiguous `0..K-1`).
  - `OptimizationCandidate`: one designated Pareto candidate of one experiment (`candidateId` UUID v4 referencing a feasible `evaluationIndex`).
  - `OptimizationEvent`: one lifecycle transition (`Queued` · `CancelRequested` · `Archived` · `CandidateAccepted`, contiguous `sequence 0..m-1`).
- **Additivity:** `WallMs` additive across evaluations; `ObjectiveScalar`, `V_cav,min`, `A_cav`, `M_root`, `CL`, `CD`, `L/D` non-additive.
- **History & Additive Persistence (`cfdw-project-2`):**
  - Optional trailing property `Envelope.Optimizations` (`IReadOnlyList<OptimizationExperiment>?`, `JsonIgnoreCondition.WhenWritingNull`).
  - `RunRecord.Format` gains defaulted trailing parameter `bool hasOptimizations = false`. Existing `-1` and `-2` files serialize byte-identically when `Optimizations` is null/empty.
  - `NativeProject.Read` widens `Exact` optional members to `["analysis", "setup", "experiments", "cfd", "notebook", "optimizations"]`. Older builds fail closed with `DOC-UNSUPPORTED-FIELD`.
  - Per-experiment integrity recomputes `DefinitionHash = BLAKE3(JCS(definition))` on read (`OptimizationIntegrity.Intact` vs `PayloadFailedCheck`).
  - Candidate FoilDSL bytes are chunked at `<= 1,024` UTF-8 bytes per Base64 chunk (`NativeProject` 4,096 B/line invariant) and verified against `SurfaceHash` before handoff.

---

## 2. Physics, Constraints & Exact Spec A5.9 Rules

1. **Multipoint Default & Single-Point Refusal (`XS-02`, A5.9):**
   - Default operating-point set is the current Area 1 Goal state's operating points (or 2+ seeded takeoff/cruise points if no Goal state is present).
   - `OperatingPoints.Count < 2` is refused before Preview/Queue with the exact fixed spec string:
     `"Single-point optimization fills the design to one condition and degrades the others (Drela 1998; Garg 2017) — add at least a second operating point or accept the multipoint default"`
2. **Per-Point Load Solve (`ANA-05`):**
   - Every operating point carries `RequiredLoadN > 0`; `α_k` is solved per point via `FindAlpha.Run` to match `RequiredLoadN` (never evaluated at fixed `α`).
3. **Dimensionless Objectives:**
   - Baseline evaluation `0` (`x₀`) measures reference drag `D_k(x₀)` (using `Loads.WingDrag(run, 2)` and `Loads.WingDrag(run, 4)`, reporting both `Ncrit = 2` and `Ncrit = 4` and taking the conservative `max(D_2, D_4)` for `D_k` — never averaging Ncrit 2 and 4 silently; `Estimator` uses `CDi`).
   - Supported per-point dimensionless terms:
     - `drag-ratio`: `D_k(x) / D_k(x₀)` (lower is better; baseline = `1.0`).
     - `lift-to-drag`: `L_k(x) / D_k(x)` (maximized by minimizing `−L/D`).
4. **Cavitation Area Constraint `A_cav` (Garg 2017) + `−Cp_min`:**
   - Computed alongside `Cavitation.ScreenWing` (never replacing `−Cp_min`): across sampled stations `s` and upper/lower panel samples `i` with local chord-fraction weight `Δ(x/c)_i` and span weight `Δη_s`, evaluate smooth indicator `σ_k(z) = 1 / (1 + exp(−k · z))` with `k = 10` on `z = (−Cp_i − σ_local)` clamped to `[−40, 40]`, forming `A_cav = Σ_s Δ_s · Σ_i Δ(x/c)_i · max(0, −Cp_i − σ_local) · σ_10(−Cp_i − σ_local)` (normalized area excess, `0` when `-Cp <= σ` everywhere, strictly positive when suction exceeds local cavitation number).
   - Threshold: `A_cav ≤ 5×10⁻⁴` (`0.0005`). Always carries the mandatory A5.9 provenance label:
     `"Inferred on the 2D strip-Cp basis; spike Q-A_cav"`.
   - When `h_ref` is unset, `V_cav,min` and `A_cav` report `Unavailable` (never zero) and the `A_cav` constraint discloses `"depth unset — free surface & cavitation depth not modelled"`.
5. **Frozen Thickness Rule (`XS-02`, A5.9):**
   - All `thickness` channel design variables default to `Frozen = true`.
   - If any `thickness` variable has `Frozen = false` and `StructuralProxies.Count == 0`, definition validation refuses with exact Spec A5.9 string:
     `"Thickness is frozen until a structural proxy row or the Beam tier exists — without one, thickness collapses to the floor (Garg 2017)"`
   - Supported structural proxies computed directly from VLM/strip loads (`StripLoad.Fz`, `StripLoad.Y`, `StripLoad.My`):
     - `root-bending-moment`: `M_root = Σ |y_j| · Fz_j ≤ M_root(x₀)` (plus optional margin).
     - `integrated-bending-moment`: `∫ M(η) dη ≤ baseline`.
     - `tip-twist`: `|twist(1) − twist(0)| ≤ limitDeg`.
6. **Drela Undersampling Advisory (`optimize.undersampled`):**
   - Preview computes `PointsPerFreeVariable = OperatingPoints.Count / (double)freeVarCount`.
   - When `freeVarCount > 0 && OperatingPoints.Count * 8 < freeVarCount` (`< 1/8` points per free variable), raises non-blocking advisory `optimize.undersampled` (`"Advisory (optimize.undersampled): fewer than 1 operating point per 8 free variables (Drela's rule, Inferred)."`).
7. **Deterministic Gradient-Free Optimizer (`OptimizationEngine`):**
   - Pure deterministic seeded (`Seed`) search:
     1. Evaluate baseline `x₀` (`index 0`).
     2. Generate deterministic Latin-Hypercube exploration probes within `[LowerBound, UpperBound]` around `x₀` (capped at `min(max(4, freeVars + 1), maxEvals / 3)`).
     3. Run deterministic coordinate pattern search (Hooke–Jeeves exploratory moves + pattern extrapolation with halving step `0.25 → 0.125 → 0.0625 → ...` down to `1e-4` floor) over penalized objective `J(x) = ObjectiveScalar + Penalty(violations)` while recording exact unpenalized feasibility.
   - Every candidate vector `x` is materialized exclusively through `FoilSource.PatchControlValues` (Core) → `FoilSource.Parse` → `TipChord.Meets` → `Geometry.Assess(Certified)` → `Placement.Sections` → `ProductWingMethod` / `WingEstimator` + `PanelMethod` + `Cavitation.ScreenWing`. **Zero second geometry authority (ADR-0010).**
   - At termination (`converged` | `budget-exhausted` | `cancelled` | `doc-size`), extract the 2-objective Pareto non-dominated set over `(ObjectiveScalar ↓, −V_cav,min ↓)` (i.e. lower drag ratio & higher `V_cav,min`), designating up to 12 `OptimizationCandidate` rows with the rung `vlm-strip-searched` (no `COMMIT-01` rung earned) or `surrogate-candidate`.
   - **Accept into CAD (`CAND-01`, `COMMIT-01`):** Clicking **`Accept into CAD`** calls `AuthoringSession.HandoffOptimizationCandidate(experimentId, candidateId, operationId)` which re-parses the candidate's `FoilDslBase64Chunks`, verifies `SurfaceHash` equality, runs `Geometry.Assess` (`Certified`) + `TipChord.Meets`, appends an `AcceptedRow` + `CursorRow` (single undoable CAD revision), and records `OptimizationEventKind.CandidateAccepted`.

---

## 3. E7 Change-Surface List

| Layer | Files | Responsibility |
|---|---|---|
| **Core (Store & Geometry Patch)** | `src/CfdWorkbench.Core/OptimizationRecord.cs`, `src/CfdWorkbench.Core/FoilSource.cs` (`PatchControlValues`), `src/CfdWorkbench.Core/RunRecord.cs` (`Format`), `src/CfdWorkbench.Core/AuthoringSession.cs` (`Envelope.Optimizations`, `Read/Record/Append/HandoffOptimizationCandidate`, `NativeProject.Read`) | Pure zero-I/O (`STORE-SUBSET`) durable records, BLAKE3 hashes, FoilDSL ordinate patching above `Grammar`, atomic undoable candidate handoff |
| **Analysis (Validation, Engine, Service, Projection)** | `src/CfdWorkbench.Analysis/Optimization/{OptimizationCopy.cs,OptimizationValidator.cs,OptimizationEngine.cs,OptimizationService.cs,OptimizationProjection.cs}` | Spec A5.9 rules, deterministic gradient-free solver, `A_cav` + structural proxies, `IProgress<OptimizationProgress>` (zero new C# events), Pareto & Parallel Coordinates projections |
| **CLI** | `src/CfdWorkbench.Cli/OptimizeVerb.cs`, `src/CfdWorkbench.Cli/Program.cs` | `optimize preview`, `optimize run`, `inspect --optimizations` |
| **Desktop UI (Area 4)** | `src/CfdWorkbench.Desktop/Sweeps/{SweepsWorkspaceView.axaml(.cs),SweepController.cs,OptimizeWorkspaceView.axaml(.cs),ParetoChart.cs,ParallelCoordsChart.cs}`, `src/CfdWorkbench.Desktop/WorkbenchController.cs` | `4. Optimize` sub-tab in Area 4 (zero `Run` button in setup panel per `XS-03`/`UX-17`), Local Run panel, Pareto 2-objective chart, Parallel Coordinates chart, Table Twin, Provenance Card, `Accept into CAD` button |
| **Tests (Red-First + Mutants)** | `tests/CfdWorkbench.Core.Tests/OptimizationStoreTests.cs`, `tests/CfdWorkbench.Analysis.Tests/OptimizationEngineTests.cs`, `tests/CfdWorkbench.Cli.Tests/OptimizeCliTests.cs`, `tests/CfdWorkbench.Desktop.Tests/OptimizationDesktopTests.cs` | `T-OPT-01..10` covering invariants, refusals, convergence, determinism, cancellation, Pareto, CLI, real-display Desktop UI, and killable mutants |

---

## 4. Failure Modes, Security (STRIDE-lite), Privacy (LINDDUN-lite) & Telemetry

### Failure Modes
| Mode | Handling | Red-First Proof |
|---|---|---|
| Single-point objective (`< 2` points) | Refused with exact A5.9 fixed string; Queue disabled | `T-OPT-02` |
| Thickness unfrozen without structural proxy | Refused with exact A5.9 fixed string; Queue disabled | `T-OPT-03` |
| Non-certified / crossing-rail / sub-floor tip perturbation | Marked `Feasible = false` (`DSL-EDGES-CROSS` / `TIP-CHORD-BELOW-FLOOR`), `ObjectiveScalar = null` (never 0) | `T-OPT-05` |
| `FindAlpha` bracket miss / solver failure at a point | Evaluation marked `Feasible = false` with solver code; search continues cleanly | `T-OPT-05` |
| Cancel during optimization | Stops at next check (`<= 250 ms`), preserves completed evaluations, extracts Pareto candidates so far | `T-OPT-06` |
| `DOC-SIZE` cap (32 MB) reached | Halts recording without corrupting document; returns `StoppedAtDocSize = true` | `T-OPT-01` |
| Tampered `DefinitionHash` or candidate `SurfaceHash` | Read marks `PayloadFailedCheck`; `HandoffOptimizationCandidate` refuses with `DOC-INTEGRITY` | `T-OPT-01` |

### Adversarial analysis (STRIDE-lite)
| Boundary | Threat | Disposition & Control |
|---|---|---|
| `.cfdw.json` `optimizations[]` deserialization | Tampering / DoS via oversized lines or unbounded evaluations | Mitigate: `NativeProject.Read` 32 MB / 4,096 B/line cap; `OptimizationRecords.Check` enforces `MaxEvaluations <= 120`, finite bounds, UUID v4, BLAKE3 `DefinitionHash`, `<= 1,024 B` Base64 chunks. |
| Candidate CAD handoff | Forged candidate FoilDSL bypassing `Geometry.Assess` | Mitigate: `HandoffOptimizationCandidate` re-parses bytes, checks `SurfaceHash == candidate.SurfaceHash`, enforces `GeometryStatus.Certified` and `TipChord.Meets`. |
| Copy / provenance outputs | `LAB-01` forbidden claims (`"optimized"`, `"best"`, `"recommended"`, `"certified"`, `"cavitation-free"`) | Mitigate: `OptimizationCopy` & UI labels linted against `LAB-01` word list in `T-OPT-09`. |

### Privacy analysis (LINDDUN-lite)
| Surface | Threat | Disposition & Control |
|---|---|---|
| `OptimizationExperiment` & `OptimizationTelemetry` | PII / hostname / local path leakage into project file or CLI output | Mitigate: purely numeric/geometric identifiers (`UUID`, `SurfaceHash`, `FoilDSL`), zero user/host/path fields, verified by `PROOF-PII`. |

### Normal-Path Telemetry (`IO1–IO12`)
Emitted via `AuthoringSession.RecordOptimizationEvent` (`optimize.queue`, `optimize.run`, `optimize.archive`, `optimize.accept`): `ExperimentId`, `Tier`, `FreeVariables`, `OperatingPoints`, `EvaluationsBudget`, `EvaluationsRun`, `FeasibleCount`, `CandidateCount`, `TerminationReason`, `WallMs`, `CancelLatencyMs`, `DocumentBytes`. Unmeasured values remain `null` (never fabricated `0`).

---

## 5. Red-First Test & Mutant Matrix (`T-OPT-01..10`)

- **`T-OPT-01` (Core Store & Format):** Empty `Optimizations` produces byte-identical `-1`/`-2`; round-trip save/reopen preserves `OptimizationExperiment`, evaluations, candidates (`<= 1,024 B` chunks); tampered `DefinitionHash` yields `PayloadFailedCheck`; `MaxEvaluations > 120` or non-finite values fail closed (`DOC-SCHEMA`). **Mutant M1:** drop `Verify` check → red.
- **`T-OPT-02` (Single-Point Refusal):** 1 operating point refused with exact A5.9 fixed string; 2+ points admitted; `optimize.undersampled` fires iff `8 * points < freeVars`. **Mutant M2:** allow 1 point → red.
- **`T-OPT-03` (Frozen Thickness Rule):** Thickness variable defaults `Frozen = true`; unfreezing without structural proxy refused with exact A5.9 string; adding `M_root` proxy admits it. **Mutant M3:** skip thickness check → red.
- **`T-OPT-04` (Core `FoilSource.PatchControlValues`):** Perturbing LE/TE/twist/dihedral control points updates exact decimal ordinates without altering unrelated channels or `class Grammar`; round-trips bit-identically through `FoilSource.Parse`.
- **`T-OPT-05` (Multipoint Engine Determinism, `A_cav` & Infeasibility):** Seeded run with identical seed produces bit-identical evaluations & Pareto candidates; infeasibility (`TipChord` breach or `A_cav > 5e-4`) is never scored `0`; `A_cav` carries `"Inferred on the 2D strip-Cp basis; spike Q-A_cav"`; VLM + strip run strictly improves or preserves baseline objective on a perturbed twist/chord wing. **Mutant M4:** score infeasible as 0 → red.
- **`T-OPT-06` (Cancel & Quiescence):** Cancelling mid-run halts cleanly, records `CancelRequested`, keeps completed evaluations intact, and extracts partial Pareto candidates.
- **`T-OPT-07` (Accept Candidate → Undoable CAD Revision):** `HandoffOptimizationCandidate` verifies `SurfaceHash` + `GeometryStatus.Certified`, advances `AcceptedId`, records `CandidateAccepted`, and `Undo()` restores the exact pre-handoff revision. **Mutant M5:** mutate candidate chunk byte → `DOC-INTEGRITY` red.
- **`T-OPT-08` (CLI Parity):** `optimize preview`, `optimize run --out`, and `inspect --optimizations` return exit 0 with matching `DefinitionHash` and candidate metrics; single-point CLI JSON fails closed with exit 2 and A5.9 message.
- **`T-OPT-09` (Desktop UI Structure & `XS-03`/`LAB-01`):** Area 4 `4. Optimize` sub-tab mounts cleanly across Light/Dark/HighContrast; Setup view contains ZERO Run buttons (`XS-03`/`UX-17`); all rendered strings pass `LAB-01` forbidden-word check; existing 3 Sweep sub-tab labels stay intact.
- **`T-OPT-10` (Desktop End-to-End Pareto, Parallel Coords, Table Twin & Accept):** Queuing, running, inspecting Pareto + Parallel Coordinates + Table Twin + Candidate Provenance Card, and clicking `Accept into CAD` updates the active CAD revision cleanly in the real-display Avalonia harness.
