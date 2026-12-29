---
id: proposal-cli-centric-cfd-experience
title: "Proposal: Streamlined CLI-Centric, Spec- and Proof-Driven CFD Experience"
type: doc
status: proposed
owner: "@timianmalloo"
phase: proposal — /create-proposal (exploratory, not an accepted specification)
tags: [proposal, cli-shell, spec-driven, proof-centric, grill-me, openfoam, visualization, stiffness, cad, ux]
links:
  - { to: spec-cfd-workbench-v1, rel: relates-to }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: spec-guided-ai-assistant, rel: relates-to }
  - { to: adr-0009-cad-first-shell, rel: relates-to }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: kb-hw-visualization, rel: depends-on }
  - { to: kb-hw-integration-and-ai-workflows, rel: depends-on }
  - { to: kb-hw-structures-materials-and-manufacturing, rel: depends-on }
  - { to: domain-experts, rel: depends-on }
  - { to: design-language, rel: depends-on }
  - { to: mockup-cli-centric-cfd-experience, rel: documents }
review-by: "2027-06-12"
summary: >-
  Exploratory proposal (not an accepted specification) for evolving CFD-Workbench into a streamlined
  CLI-centric, split-pane hydrofoil design and simulation shell. Unifies two-stage Spec-Driven
  grilling (FoilReq 2.0 with Tier-0/Tier-1 stiffness sizing + plain-English SimReq 1.0 for OpenFOAM),
  bidirectional CLI-shell and CAD Precision mutations over one FoilDSL 4.3 authority, live OpenFOAM
  streaming telemetry, superior in-app 3D flow visualization, formal proof gates across all stages,
  and progressive discoverable guidance built atop existing C#/.NET 10 primitives.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Proposal: Streamlined CLI-Centric, Spec- and Proof-Driven CFD Experience

> **Exploratory Proposal — Not an Accepted Specification.**
> This document frames the problem, compares distinct architectural alternatives, and explores an interactive prototype so the team can decide direction before running `/specify` or `/define-architecture`. No requirements, schemas, or UI surfaces here are binding until promoted through `/specify`.

- **Status:** Proposed (exploratory brainstorm)
- **Date:** 2026-12-12
- **Targets:** Windows x64 and Windows ARM64 only (Ruling 310 D1; [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md))
- **Companion artifacts:**
  - [Interactive HTML Experience & Architecture Prototype](../mockups/cli-centric-cfd-experience.html) ([mockup hub](../mockups/cli-centric-cfd-experience.md))
  - [Rendered HTML view of this proposal](cli-centric-cfd-experience.html)

---

## 1. Problem, Opportunity & Grounding

### 1.1 Verified Reality: What CFD-Workbench Already Has Today

Direct inspection of `src/`, `docs/specs/`, and `docs/adr/` confirms that **most of the deterministic engineering engines required for this experience already exist**:

| Layer | Verified Existing Primitives in Repo | Evidence |
|---|---|---|
| **Single geometry authority** | `FoilDSL 4.3`, `AuthoringSession`, `Geometry.Assess` (`GeometryStatus.Certified`), `Planform`, `TipChord`, 77 bundled `GEN` sections, atomic `.cfdw.json` `ProjectStore` | `src/CfdWorkbench.Core/`, `src/CfdWorkbench.Persistence/` |
| **Requirement spec & grilling** | `FoilReq 1.0` (`FoilReqParser`, `FoilReqValidator`, `GrillTreeEngine`, `CandidateIntentValidator`, `RequirementScorecard`, `NotebookOrchestrator`) | `src/CfdWorkbench.Core/Notebook/`, `docs/specs/ai-guided-design-notebook.md` |
| **Typed conversational CAD edits** | `GuidedEditCompiler`, `GuidedNextActions` (0-token deterministic next steps), `TypedCadOperation[]` compiling identically to manual CAD verbs with 1-step Undo | `src/CfdWorkbench.Core/Assistant/`, `docs/specs/guided-ai-assistant.md` |
| **Fast local physics** | `PanelMethod`, `NeuralFoilPolarSource` (XFOIL surrogate with `analysis_confidence`), `VortexLattice`, `StripCoupler`, `Cavitation`, `FreeSurfaceCorrection`, `OptimizationEngine` | `src/CfdWorkbench.Analysis/` |
| **OpenFOAM full-solve pipeline** | OpenFOAM ESI v2512 in WSL2 (`cfdw-openfoam2512-arm64`), argv-only `env -i` launcher, `allowSystemOperations 0`, Gmsh / Structured / cfMesh / snappyHexMesh, `MeshGateEvaluator`, `CfdOutputHarvester` (`forceCoeffs`, `solverInfo`, `yPlus`, `wallShearStress`, `wingSurface/*.raw`), optional GPU `petsc4Foam`, 11-state `CfdCasePipelineService` | `src/CfdWorkbench.Core/CfdRun/`, `src/CfdWorkbench.Analysis/CfdRun/`, [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md) |
| **Headless CLI & safety floor** | 11 CLI verbs (`inspect`, `seed`, `analyse`, `sweep`, `optimize`, `export`, `solver-setup`, `cfd-run`, `results`, `assistant`, `notebook`), `PromptRedactor`, `AI-03` numeral grounding, `AI-04` single-endpoint consent, `AI-06` eval lockout, `LAB-01` copy lint, `ParaViewHandoff` | `src/CfdWorkbench.Cli/Program.cs`, `src/CfdWorkbench.Core/Assistant/` |

### 1.2 The Five Verified Gaps Blocking a Streamlined Designer Experience

1. **Fragmented multi-area navigation:** Today a designer crosses seven Activity Rail areas (`Setup · CAD · Analysis · Experiment · Run · Results · Export`) plus a disconnected `AI Notebook` (one-way handoff to CAD) and a separate Area 2 CAD `Guided AI Sidebar`. There is no single, fluid workspace where intent, foil refinement, CFD setup, live solving, and visual analysis live side by side.
2. **No stiffness / structural sizing primitive in the inner loop:** A designer asking to *"prioritize stiffness while designing a wave-riding foil with glide, low-end lift, and a 25 kn cavitation threshold"* hits a wall — `spec-cfd-workbench-v1` marks structures `"Not assessed"` even though [KB 12](../knowledge/hydrofoil-workbench/12-structures-materials-and-manufacturing.md) already establishes the validated `I_solid`/`I_skin` and 1D composite-beam sizing route (`DCFoil.jl`, `Ng et al. 2024`).
3. **No second spec (`SimReq`) or plain-English CFD grilling:** Moving from fast local physics to OpenFOAM currently exposes CFD-centric options (`--mesher`, `--alpha`, `--speed`, `--cl-band`, `--max-iterations`, turbulence/domain settings). Designers think in riding conditions (*"steep wave drop at 25 knots at 0.45 m depth; check for tip separation in a hard bottom turn"*), not OpenFOAM dictionary keys.
4. **No live streaming updates while OpenFOAM runs:** `CfdCasePipelineService.ExecuteAsync` runs each solver step to exit and only then invokes `CfdOutputHarvester.HarvestOpenFoam`. Designers get no real-time residuals, settling `Cl`/`Cd`, `y+` health, or intermediate surface `Cp` snapshots while a solve is in flight.
5. **In-app flow visualization stops far short of ParaView-grade insight:** Today's `ResultsFieldCanvas` is a basic 2D surface projection. Streamlines, wall-shear `τ_w` separation lines, cavitation pockets (`p ≤ p_v` / `−Cp > σ`), `Q`/`λ₂` tip-vortex cores, and animated playback force the user to drop out into external ParaView (`ParaViewHandoff`) and assemble pipelines manually.

### 1.3 Recorded Decisions (This Session) vs. Explicit Assumptions

| Item | Provenance | Statement |
|---|---|---|
| **Shell posture** | **Decision (`human`, 2026-12-12)** | The new streamlined CLI-centric split shell becomes the **primary default experience** replacing the 7-area Activity Rail as default, with **1-click CAD Precision mode** operating directly on the same live canvas and model (Classic 7-area layout remains an optional escape hatch during migration). |
| **Stiffness scope** | **Decision (`human`, 2026-12-12)** | Include **Tier-0/Tier-1 geometric & beam stiffness sizing** in the inner loop (`I_solid`/`I_skin`, tip deflection & bend-twist index, optional 1D composite beam hook), explicitly labelled **sizing-only — never structural sign-off** (honoring Structures & Materials Expert veto). |
| **Offline & BYOK posture** | **Verified (`AI-01`, `AI-04`, `AI-06`)** | Full offline manual operation remains preserved; AI features require a single configured BYOK endpoint that passes the eval gate (`AI-06`) and never emit raw geometry coordinates or ungrounded numerals (`COMMIT-04`, `AI-03`). |
| **Illustrative worked numbers** | **Mixed (`Verified` arithmetic + `assume:` physics)** | All ITTC 15 °C seawater (`ρ = 1026.02 kg/m³`, `σ(25 kn, 0.45 m) = 1.228`), `CL_req`, `Re`, `h/c`, `Fr_h`, `I_solid`, and cantilever `EI` figures in this proposal and mockup are **Verified by Python execution**. Candidate `−Cp_min`, `L/D`, and OpenFOAM residual traces are `assume:` illustrative figures (would be confirmed by running the actual `PanelMethod`/`NeuralFoil`/OpenFOAM solver; if false, only the example numbers shift, not the architecture). |

---

## 2. The Core Paradigm: Spec-Driven, Proof-Centric, Progressively Guided CFD

The proposal reframes hydrofoil engineering around **one split-pane mental model** inspired by Claude Code / Claude Artifacts, Observable/Marimo reactive provenance, and modern CAE copilots (SimScale / Luminary / Zoo KittyCAD), grounded in CFD-Workbench's strict scientific honesty rules:

- **Left Pane — The Interactive CFD Shell (CLI-like, not raw terminal):** A structured conversational + slash-command stream (`/grill`, `/edit`, `/cad`, `/solve`, `/flow`, `/compare`, `/proof`, `/paraview`) with inline serial `grill-me` decision cards, live proof-gate badges, deterministic 0-token next-action chips, and streaming solver output.
- **Right Pane — The Synchronized Engineering & Flow Studio:** One adaptive visual canvas that morphs smoothly as the project advances through **5 stages**, while allowing **1-click CAD Precision Mode** at any time without leaving the shell or creating a second model.

### 2.1 End-to-End Designer Workflow (Worked Wave-Foil Example)

*Example brief:* *"Prioritize stiffness while designing a wave-riding foil focused on glide, low-end lift, and a 25-knot cavitation threshold."* (90 kg rider + kit `W = 1,050 N`, 15 °C seawater, `h_ref = 0.45 m`, `Δp = 104,182 Pa`.)

```text
[1. INTENT & SPEC 1] ──► [2. FOIL & LOCAL LOOP] ──► [3. SIM SPEC 2] ──► [4. LIVE OPENFOAM] ──► [5. FLOW & VERDICT]
  FoilReq 2.0 +            CLI /edit ⇄ 1-Click        SimReq 1.0 +        Streaming residuals,    3D Flow Studio +
  Serial Grill-Me          CAD Precision Mode         Plain-English       live Cl/Cd, y+,         Synced Polars +
  (Hydro + Stiffness)      (Single FoilDSL 4.3)       CFD Grill-Me        mid-run Cp snapshots    AI Verdict & Next
        │                         │                        │                      │                       │
   Proof Gate P1             Proof Gate P2            Proof Gate P3          Proof Gate P4           Proof Gate P5
   (FoilReq valid,           (GeometryStatus.         (SimReq valid,         (MeshGate R1-R5,        (AI-03 numeral
    unit/tension              Certified, local         TypedCaseModel         DR-F2-1 residual &      grounding, LAB-01
    checked)                  solvers + stiffness      M4 linted,             Cl/Cd band, y+ p95,     clean, delta vs
                              sizing passed)           COMMIT-05 consent)     zero orphans)           FoilReq & SimReq)
```

1. **Stage 1 — Intent Intake & Spec 1 (`FoilReq 2.0` + Serial Grilling):**
   - The designer types their brief in natural language (or starts with `/new` / starter chip).
   - Tier-0 deterministic validators parse `FoilReq 2.0` and immediately surface real physical tensions — e.g., at `b = 920 mm`, `S = 830 cm²` (`AR = 10.20`), `25 kn` gives `σ = 1.228` at `h_ref = 0.45 m`, while a thin `9.0% t/c` woven laminate (`E = 70 GPa`) deflects `~3.8%` semispan at 1g (`>7.6%` under a 2g wave drop).
   - Serial `grill-me` asks **one blocking question at a time** (rider mass/kit, construction/stiffness target `UD carbon spar vs woven`, span cap, takeoff-vs-glide bias, cavitation depth `h_ref`). Each answer mutates `FoilReq 2.0` live with provenance (`@stated`, `@defaulted`, `@flagged`).
2. **Stage 2 — Candidate Foil Synthesis & Bidirectional CLI ⇄ CAD Iteration (`v1..vn`):**
   - The system materializes candidate `v1` via deterministic `RecipeSeeder` + `FoilDSL 4.3` (`GeometryStatus.Certified`) and runs fast local physics (`PanelMethod` + `NeuralFoil` + `VortexLattice` + `StripCoupler` + **Tier-0 Stiffness Sizing**).
   - In the **same split window**, the designer can refine via **either**:
     - **CLI-shell turns / slash commands:** e.g. `/edit root-tc 11.2% --tip-profile cfdw-dw-092 --hold-span` or natural language *"thicken root to 11.2% for stiffness and round the leading tip corner to 22 mm while keeping 25 kn cavitation margin ≥ 1.2"*.
     - **1-Click CAD Precision Mode:** Clicking **`CAD Edit`** (or `/cad`) turns the right canvas into the direct-manipulation B-spline / station / tip-corner / property inspector over the **exact same `AuthoringSession`**. Dragging a control vertex or editing a corner radius emits the exact same revision event, updates the shell transcript (`[CAD edit r5: LE tip corner 12 → 22 mm, SurfaceHash #8f3a1c]`), and triggers instant local re-evaluation + 1-step `Ctrl+Z` Undo.
   - Example verified sizing shift (`v1 → v2`): moving root `t/c` to `11.2%` (`h_root = 12.99 mm` at `c_root = 116 mm`) with UD carbon spar (`E = 135 GPa`, `I_solid = 10,023 mm⁴`, `EI = 1,353 N·m²`) brings 1g cantilever tip deflection down to `4.72 mm` (`1.03%` semispan, sizing-only), while shaping suction-peak camber lowers `−Cp_min` from `1.08 → 0.96` (raising `25 kn` screening margin `σ/(−Cp_min)` from `1.14 → 1.28`, `V_crit = 26.7 → 28.3 kn`, with mandatory `A5.1` notice because `h/c_root = 3.88 < 5`, `Fr_h = 6.12`).
3. **Stage 3 — Spec 2: Plain-English OpenFOAM Experiment (`SimReq 1.0` + Second Grilling):**
   - When satisfied with local estimates, the designer runs `/solve` or clicks **`Prepare Full CFD Solve`**.
   - Instead of demanding OpenFOAM boundary-condition dictionaries, a focused **second `grill-me` loop** translates plain-English validation intent into **`SimReq 1.0`**:
     - *What riding moments must OpenFOAM verify?* (e.g., `25 kn steep wave drop` + `15 kn bottom-turn carve` + `10.5 kn takeoff`).
     - *What physical fidelity & compute budget?* (Steady RANS `k-ω SST` deep-water half-wing `~8–15 min` vs. 2-point sweep `~25 min`; CPU GAMG vs. NVIDIA GPU `petsc4Foam` per ADR-0014; free-surface VOF explicitly flagged as high-cost / future tier).
     - *What convergence & mesh standard?* (`Gmsh` or `Structured` wing mesh, `MeshGate R1–R5`, `y+ p95 ≤ 1.0` wall-resolved, `Cl` half-band `≤ 1e-3`, `Cd` half-band `≤ 2e-4`).
   - Deterministic Core compiles `SimReq 1.0` into `TypedCaseModel[]`, runs M4 dictionary lint, shows exact wall-time/disk estimates, and requires **explicit `COMMIT-05` Run Consent** before launching WSL2 OpenFOAM.
4. **Stage 4 — Live OpenFOAM Streaming Execution:**
   - OpenFOAM launches inside WSL2 (`cfdw-openfoam2512-arm64`) from the same CLI shell.
   - A new **`LiveRunTelemetryStream`** tails `solverInfo.dat`, `forceCoeffs/coefficient.dat`, `yPlus.dat`, and periodic intermediate `wingSurface/*.raw` dumps (read with `FileShare.Read | FileShare.Delete` per `READER-SHARE`).
   - The shell prints concise milestone cards (`Mesh built: 1.84M cells · MeshGate R1–R5 PASS`, `Iter 400/2000: Cl 0.151 ± 0.004, p-res 4.2e-4`), while the right canvas streams **live residual curves, live `Cl`/`Cd` settling band, live `y+` distribution, and progressive `Cp` surface updates**. Cancel/Pause escalates cleanly with orphan verification (`LocalCfdRunSubstrate`).
5. **Stage 5 — Superior Flow Visualization, AI Verdict & Next Actions:**
   - As each operating point completes (and immediately on final harvest), a headless **`FlowReductionSidecar`** (`foamToVTK -noInternal` + scripted `pvbatch` reduction, staying within the 20–40 MB/sample budget of KB 11) extracts pre-reduced artifacts: wall patch (`Cp`, `Cf`, `y+`, `τ_w`), spanwise slices, evenly-spaced RK4 streamlines, `τ_w` skin-friction separation lines, `−Cp > σ` cavitation pockets, and `Q`/`λ₂` vortex cores.
   - The right canvas becomes an **Immersive Flow & Polar Studio** (details in §7), paired with an **AI Verdict Card** in the left shell: every numeral is verified by `AI-03` against harvested OpenFOAM & Tier-0 data, comparing **Measured OpenFOAM vs. Local Estimate vs. Spec 1 (`FoilReq`)**, flagging discrepancy (`δ = f_CFD − f_local` — never averaged per `ANA-06`), and offering **actionable next-step refinement chips** (e.g. `"/edit ease tip camber −0.4% to reduce outer-span suction peak"`, `"/solve add 12° carve point"`, `"/export step --cam"`).

---

## 3. Core Primitives & Unified Mutation Architecture

To avoid a rewrite, the experience composes **eight core primitives** — five evolved directly from existing `CfdWorkbench.Core` / `Analysis` types and three net-new orchestration/streaming primitives:

| Primitive | Status | Bounded Context & Responsibility | Key Invariant |
|---|---|---|---|
| **`ShellSession` + `CommandBus`** | **New** (unifies `NotebookSession` + `CommandTable` + `Cli`) | Single event-sourced session timeline (`turns`, `spec1`, `candidates`, `spec2`, `runs`, `verdicts`) driving both the Avalonia CLI-shell and headless `cfd-workbench` CLI. | Every state change is a typed, replayable event; zero hidden UI-only model state. |
| **`FoilReq 2.0` (`Spec 1`)** | **Evolved** from `FoilReq 1.0` | Adds typed `stiffness { target_deflection_pct, load_factor_g, laminate_preset, bend_twist_bias }` block alongside `brief`, `rider`, `water`, `envelope`, `objectives`, `maneuvers`, `reference`. | 100% EBNF round-trip parseable; every numeric field carries explicit unit + provenance tag. |
| **`UnifiedGeometryMutation`** | **Evolved** from `AuthoringSession` + `GuidedEditCompiler` | Single command union (`TypedCadOperation[]` + manual CV/station/corner verbs) shared by CLI `/edit`, NL assistant edits, and CAD Precision Mode. | **One `FoilDSL 4.3` authority (`ADR-0002`)**; CLI edit and CAD drag produce byte-identical revisions and share one 1-step Undo stack. |
| **`StiffnessSizingEngine`** | **New** (Tier-0/Tier-1, KB 12) | Tier-0 computes exact section polygon inertia (`I_xx`, `I_solid`, `I_skin`, Bredt–Batho `J`) and cantilever deflection/twist index from strip loads; optional Tier-1 1D composite beam hook (`DCFoil.jl`-benchmarked). | Always carries mandatory **sizing-only — not structural sign-off** label (`Structures & Materials` hard veto); never claims fatigue, buckling, or failure-index certification. |
| **`SimReq 1.0` (`Spec 2`)** | **New** (extends `TypedCaseModel`) | Plain-English CFD experiment spec (`riding_scenarios`, `physics_tier`, `mesh_fidelity`, `convergence_policy`, `compute_budget`, `solver_arm`) + second `GrillTreeEngine` frontier compiling deterministically into `TypedCaseModel[]`. | Zero LLM-written OpenFOAM dictionaries; deterministic `OpenFoamCaseEmitter` + M4 lint + explicit `COMMIT-05` Run Consent. |
| **`LiveRunTelemetryStream`** | **New** (extends `CfdCasePipelineService` + `CfdOutputHarvester`) | Asynchronous `IAsyncEnumerable<RunTelemetryEvent>` tailing OpenFOAM `solverInfo.dat`, `forceCoeffs`, `yPlus`, and periodic `wingSurface` snapshots using `READER-SHARE` safe reads. | Never mutates the solver directory; survives mid-run cancel cleanly with `OrphanScanResult.Clean`. |
| **`FlowReductionSidecar` + `FlowSceneManifest`** | **New** (KB 11 data-budget rule) | Headless out-of-process reducer (`foamToVTK` / `pvbatch`) converting GB-scale OpenFOAM volumes into `20–40 MB` `.vtp`/binary reduced bundles (wall scalars, slices, RK4 streamlines, `τ_w` oil-flow lines, `Q` isosurface, `−Cp > σ` pocket) with BLAKE3 hashes and 9-field `ProvenanceStrip`. | UI process **never** opens raw multi-GB OpenFOAM volume files; every visual layer carries its exact honest physics claim. |
| **`ProofLedger` & `GuidanceEngine`** | **Evolved** from `RequirementScorecard` + `GuidedNextActions` | Deterministic Tier-0 gate evaluator across all 5 stages + ranked zero-token next-action hints + staleness propagation (`TQ9`) when an earlier spec or geometry changes. | A higher-tier proof never silently inherits stale lower-tier evidence; `LAB-01` lint enforced on all copy. |

### 3.1 How CLI and CAD Stay 100% Consistent (Zero Dual-Model Drift)

```text
  CLI Natural Language ──► LLM (Tier 2) ──► TypedCadOperation[] ──┐
  CLI /edit command    ───────────────────► TypedCadOperation[] ──┼──► AuthoringSession.Commit()
  CAD Precision Drag   ───────────────────► TypedCadOperation[] ──┘       │
                                                                          ▼
                                                              Single FoilDSL 4.3 Revision (rN)
                                                              + BLAKE3 SurfaceHash
                                                              + Geometry.Assess Certificate
                                                                          │
                                           ┌──────────────────────────────┼──────────────────────────────┐
                                           ▼                              ▼                              ▼
                                  Shell Event Card              Live 2D/3D Canvas              Local Physics + Stiffness
                                  (diff + 1-click Undo)         (morph & overlay)              & Staleness Stamp (TQ9)
```

---

## 4. Proof-Centric Execution & Evaluation Architecture

Inspired by formal verification and AI eval discipline (`AI-06`, `COMMIT-01`, `COMMIT-04`), every stage transition is gated by a **deterministic Proof Gate** — and every AI-assisted step is gated by an **offline Eval Suite**:

| Gate | Stage | Deterministic Proof Checks (Tier 0 — 0 LLM tokens) | AI Eval Suite Checks (`AI-06` offline regression) | Failure Mode Prevented |
|---|---|---|---|---|
| **P1 · Spec 1 Proof** | `FoilReq 2.0` | Closed EBNF parse; unit/magnitude bounds (`[0.35, 2.20] m` span); implied `CL_takeoff` & `EI` stiffness tension detection; `COMMIT-02` zero-proprietary-coordinate firewall | `ReqDecomp` accuracy on messy riding briefs; serial `grill-me` convergence in ≤ 5 turns without sycophantic guessing | Silent unit typos (`950 cm`), unstated physical conflicts, proprietary geometry leakage |
| **P2 · Candidate Proof** | Foil `v1..vn` | `Geometry.Assess == Certified`; `Bernstein.CertifyPositiveChord`; Ruling 93 `TipChord.MinimumMeters`; admitted `GEN`/`My sections` catalog IDs only; `A5.1`/`A5.3`/`A5.4`/`ANA-05` + stiffness sizing-only labels attached | `CadEditIntentPlan` exact verb mapping (`Rounder tip`, `AR 10`, `Stiffer root`); `AI-03` 0% ungrounded numerals; `LAB-01` 0% banned superlatives | Invalid/self-crossing lofts, hallucinated coordinates, silent clamping, false structural sign-off |
| **P3 · Spec 2 Proof** | `SimReq 1.0` | Deterministic `SimReq → TypedCaseModel` compilation; OpenFOAM M4 dictionary lint (`allowSystemOperations 0`, zero shell tokens); backend capability check (ADR-0014); disk/RAM/time budget check; `COMMIT-05` explicit consent receipt | `SimReqDecomp` mapping plain-English riding scenarios to physically valid `(V, α, h_ref, mesher, y+)` without hallucinated turbulence/solver flags | ChatCFD/Foam-Agent pathology: syntactically runnable cases that simulate the wrong physics (~14-pt fidelity gap in KB 10) |
| **P4 · Solve Proof** | OpenFOAM Run | `MeshGateEvaluator` (Ruling 315 R1–R5: layers, expansion ratio, non-orthogonality, determinant, patch area vs STL); `DR-F2-1` 3-part convergence criterion (residual drop, `Cl`/`Cd` half-bands, zero turbulence bounding in window, did not hit `maxIterations`); `y+ p95` window check; `OrphanScan.Clean` | N/A (100% deterministic C# + OpenFOAM verification) | "Converged-but-Unverified" runs, premature stop labelled converged, leaked WSL2 processes |
| **P5 · Visual & Verdict Proof** | Flow + Verdict | `FlowSceneManifest` BLAKE3 binding to `RunId` & `SurfaceHash`; 9-field `ProvenanceStrip`; `TableTwin` exact numeric parity; discrepancy record `δ = f_CFD − f_local` (no cross-tier averaging `ANA-06`); honest physics captions (`Q ≠ separation`, steady streamlines ≠ transient) | `VerdictSynthesis` grounded strictly in harvested `solver_context` (`AI-03`); actionable next-step suggestions valid against `TypedCadOperation[]` | Cherry-picked visuals, averaged tiers, ungrounded AI narrative, dead-end recommendations |

---

## 5. Progressive, Organic "Gamification" & CLI UX Design

"Gamification" in a serious engineering tool fails if it uses badges, XP points, or cartoonish confetti. Instead, we borrow the **psychological clarity of well-crafted game progression** — *clear state, readable affordances, immediate feedback, progressive disclosure, and visible mastery* — expressed in CFD-Workbench's calm instrument-panel design language (`DESIGN.md`):

1. **The 5-Stage Proof Rail (Visible Progression & Staleness):** A slim top horizontal rail (`1. Intent` → `2. Foil` → `3. Sim Spec` → `4. Solve` → `5. Flow & Verdict`) shows each gate's exact state (`Empty · Active · Proof Met · Stale · Blocked`). Editing the foil in CAD immediately ripples a subtle amber **`Stale`** marker onto Stages 3–5 (`TQ9`), making causality obvious at a glance.
2. **Organic Discoverability in the CLI Composer:**
   - Typing `/` opens an inline, keyboard-navigable command palette grouped by current stage (`/grill`, `/edit`, `/cad`, `/compare`, `/solve`, `/flow`, `/proof`, `/export`, `/paraview`) with live argument hints.
   - Typing plain English works seamlessly — the shell displays the **exact deterministic command it compiled** (e.g., `→ compiled to: /edit root-tc 11.2% --hold-span`), organically teaching power-user syntax over time without lecturing.
3. **Contextual Next-Action Chips (Zero-Token Guidance):** Powered by Tier-0 `GuidedNextActions`, 2–3 subtle chips sit right above the composer based on live proof state — e.g., *"Resolve stiffness vs. thickness tension (Q2)"*, *"Round flat tip corners (12 → 22 mm)"*, *"Cavitation margin ≥ 1.25 met — prepare 25 kn OpenFOAM check"*. Never nagging; dismissible in 1 click.
4. **Adaptive Grilling (Only When Needed):** Serial `grill-me` triggers only when deterministic checks find an ambiguity, unit anomaly, physics tension, or unstated CFD condition — never a 20-field wizard. Users can answer, pick the **`Suggested default`**, type custom constraints, or click **`Skip & flag assumption`** (which honestly tags downstream scorecards `Flagged`).
5. **Progressive Immersion:** During Stages 1–2, the right pane stays crisp and light (spec card, planform, CST section, polars, stiffness bar). At Stage 4–5, the right pane expands smoothly into a **full-bleed Flow Visualization Studio** (with the CLI shell collapsible to a slim side rail or command bar) so the designer gets maximum viewport area when inspecting streamlines, pressure fields, and dashboards.

---

## 6. Alternatives Considered (Real Architectural Options)

To avoid premature lock-in, we compare **three genuinely distinct ways** to build this experience on top of CFD-Workbench's existing `.NET 10` / Avalonia / WSL2 OpenFOAM codebase (Windows x64 & ARM64):

| Dimension | **Option A (Recommended): Unified Native Avalonia Shell + Native GPU Flow Viewport (Silk.NET OpenGL/Vulkan) + Headless Reducer** | **Option B: Hybrid Avalonia Shell + Embedded WebView2 / WebGPU Flow & Dashboard Canvas (Three.js / VTK.js)** | **Option C: Decoupled Real Terminal CLI + Local Companion Web App (Trame / Browser Viewer)** |
|---|---|---|---|
| **Mental model** | Single native desktop app: CLI-like shell pane + native CAD & GPU flow canvas sharing one in-memory `AuthoringSession` | Native Avalonia outer shell + CAD canvas, with WebView2 hosting an HTML/WebGPU flow viewer & interactive charts | Real terminal (`cfd-workbench shell`) pushing state over local IPC/WebSocket to a browser/Trame rendering tab |
| **Offline-first (`AI-01`) & packaging** | **Strong:** 100% self-contained native .NET binary; zero browser runtime or local HTTP server attack surface | **Moderate:** Requires WebView2 runtime on Windows x64/ARM64 + local IPC bridge & CSP hardening | **Weak for CAD:** Split across two OS windows; requires local server lifecycle & browser process management |
| **CLI ⇄ CAD bidirectional sync** | **Instant (`< 16 ms`):** Same `AuthoringSession`, same `PlanCanvas`/`ElevationView`, same Undo stack, zero serialization hop | **Good for CLI, split for CAD:** Either CAD stays native (visual seam vs WebView2 flow pane) or CAD must be rewritten in JS | **Clunky:** Terminal cannot natively embed interactive B-spline dragging; loses single-window focus & Undo unity |
| **Flow visualization ceiling ("superior to ParaView" UX)** | **High (engineered):** Custom Silk.NET shaders for illuminated streamlines, surface LIC, `Cp`/`vik` + isolines, `Q` isosurfaces, `−Cp > σ` pocket; ScottPlot 5 for polars; ~3–5k LOC custom renderer | **Very High (fastest time-to-wow):** VTK.js / Three.js WebGPU ecosystem delivers rich volumetric/streamline shaders, smooth dashboards, and rapid UI iteration — at the cost of WebView2 RAM (~250–400 MB) and dual-stack testing | **High for ParaView power (Trame):** Direct VTK/ParaView server power via Python Trame, but requires bundling/managing a Python/ParaView server runtime |
| **16 GB RAM budget (KB 11)** | **Best:** Headless `foamToVTK`/`pvbatch` reducer isolates multi-GB volumes; UI loads only 20–40 MB reduced `.vtp` buffers | **Tight:** Native app + WebView2 Chromium processes + WSL2 OpenFOAM concurrently pressures 16 GB laptops | **Tight:** Browser + Python Trame/VTK server + WSL2 OpenFOAM concurrently pressures 16 GB laptops |
| **Licensing & security (`COMMIT-02`)** | **Clean:** Avalonia, Silk.NET, ScottPlot 5 all MIT; OpenFOAM/pvbatch strictly out-of-process (`argv`-only) | **Clean:** VTK.js (BSD-3), Three.js (MIT); adds WebView2 IPC surface to threat-model | **Clean:** Trame (Apache-2.0), ParaView (BSD-3); adds local loopback auth/CSRF surface |
| **Evolution cost from current repo** | **Lowest structural risk:** Reuses 100% of `Core`, `Analysis`, `Desktop` CAD controls, `Notebook`, `Guided AI`, and `LocalCfdRunSubstrate`; main new build is the native GPU flow viewport | **Moderate:** Reuses `Core`/`Analysis`/CAD, adds WebView2 bridge + JS/TS build pipeline & dual test harness | **High UX rewrite:** Discards most of `CfdWorkbench.Desktop` CAD investment and fragments the desktop UX |

### Recommendation & Honest Trade-off

- **Recommend Option A** as the primary architecture for `/specify` and `/define-architecture`, **with one explicit spike condition before locking the 3D Flow Viewport renderer**: run a time-boxed **2-day GPU Flow Viewport Spike** comparing **Option A (Avalonia `OpenGlControlBase` + Silk.NET)** vs. **Option B (WebView2 + VTK.js/WebGPU for the Flow Studio pane only)** on Windows ARM64 and Windows x64, measuring frame rate (`≥ 30 fps` on 300k-face wing surface + 200 illuminated streamlines + isolines), memory overhead beside WSL2 OpenFOAM, and visual fidelity.
- This keeps **100% of the CLI-shell, CAD Precision Mode, `FoilReq 2.0`, `SimReq 1.0`, `LiveRunTelemetryStream`, and `FlowReductionSidecar`** identical under both A and B — isolating the only high-uncertainty rendering choice behind a clean `IFlowViewportHost` boundary!

---

## 7. Visualization Blueprint: Surpassing ParaView's UX for Hydrofoils

ParaView is unmatched as a general-purpose scientific post-processor, **which is precisely why it feels hostile to a hydrofoil designer**: every new run forces manual filter graphs (`Extract Surface` → `Gradient` → `Q-Criterion` → `Contour` → `Stream Tracer` → `Tube` → `Surface LIC` → `Plot Over Line` → colormap/camera/legend setup).

CFD-Workbench can deliver a **superior day-to-day hydrofoil visualization experience** by baking domain-specific presets, scientific perceptual hygiene (KB 11), and synchronized multi-view dashboards directly into the reduced-artifact studio — while keeping 1-click **`Open in ParaView`** (`ParaViewHandoff`) as the full-volume escape hatch:

| Hydrofoil Question | Built-in Flow Studio View (1-Click Preset) | Data Source (Reduced `20–40 MB`/sample) | Honest Physics Label & Perceptual Standard (KB 11) |
|---|---|---|---|
| **Where does suction peak and will it cavitate at 25 kn?** | **Surface `Cp` + Cavitation Pocket (`−Cp > σ`)** with isolines (`ΔCp = 0.1`) and hover probe | Wing wall patch (`p`, `Cp`) + `σ(V, h_ref)` from ITTC 15 °C seawater | Crameri **`vik`** diverging colormap centred strictly at **`Cp = 0`** (never rainbow/Turbo); suction = cool end; explicit screening caveat (`cell-averaged CFD can under-read sharp peaks; single-phase screen unless multiphase VOF ran`) |
| **Is the boundary layer separating on the foil or near the tip?** | **Wall-Shear `τ_w` Oil-Flow / Surface LIC + `Cf,x < 0` Reversal Contours** | OpenFOAM `wallShearStress` (`τ_w`) patch field | Integrated strictly from **`τ_w`** (never `U = 0` on no-slip wall, never `Q`-criterion); explicitly labelled *"Skin-friction topology (`τ_w`) — reversed-flow region where `Cf,x < 0`"* |
| **How strong is the tip vortex and wake roll-up?** | **Illuminated RK4 Streamlines + `Q`/`λ₂` Vortex Core Isosurface** (coloured by `Cp` or `|V|/V∞`) | Precomputed evenly-spaced RK4 polylines (with `ReasonForTermination`) + `Q` isosurface at visible threshold | Animated flow pulses along steady streamlines explicitly labelled **"Steady-field visualization (mean flow) — not transient physics"** (`VIZ-04`); `Q` labelled *"Vortex core at `Q = <val>`, not wall separation"* |
| **How does a specific span station compare to XFOIL / NeuralFoil?** | **Interactive Span Slice Scrubber (`η = 0.00..1.00`)** synced to 2D `−Cp` (negative upward) overlay & `CL`/`L/D` polar | Precomputed spanwise slices + station intersection probe + local `PanelMethod`/`NeuralFoil` curve | `−Cp` plotted negative-upward; 3D CFD surface cut vs. 2D section curve clearly differentiated by line pattern + direct label (never colour alone; `ANA-06` never averaged) |
| **Is the OpenFOAM run actually converging right now?** | **Live Streaming Convergence & Health Dashboard** | `LiveRunTelemetryStream` (`solverInfo.dat`, `forceCoeffs`, `yPlus.dat`) | Live log-scale residuals, `Cl`/`Cd` rolling band with target threshold lines, 5-class discrete `y+` band bar (`<1`, `1–5`, `5–30`, `30–300`, `>300`), and explicit `DR-F2-1` gate status (never calls an in-progress or max-iter run "Converged") |
| **Is it stiff enough and how does it score vs. my original spec?** | **Unified Spec-vs-Measured Verdict Dashboard + Linked Table Twin** | `RequirementScorecard` + `StiffnessSizingEngine` + `ResultsProjection` | Clause-by-clause status (`FoilReq 2.0` + `SimReq 1.0`), `I_solid`/`EI`/tip deflection labelled **"Sizing-only estimate — not structural sign-off"**, discrepancy `δ = f_CFD − f_local`, full WCAG 2.2 AA linked `TableTwin` |

---

## 8. Evolution Path from Current CFD-Workbench

Because the underlying engines already exist and are tested, evolution can proceed in **five clean, non-breaking vertical waves** without throwing away `CfdWorkbench.Core`, `Analysis`, `Persistence`, or `Desktop` CAD controls:

| Wave | Scope & Deliverable | Reuses Today's Code | New / Evolved Code | Exit Proof |
|---|---|---|---|---|
| **Wave E1 · Unified Shell & `FoilReq 2.0` Stiffness** | Promote split CLI-shell + live visual canvas as default workspace (with Classic 7-area toggle); add `stiffness` block to `FoilReq 2.0` and Tier-0 `StiffnessSizingEngine` (`I_solid`/`I_skin`/deflection index). | `NotebookWorkspaceView`, `FoilReqParser`, `GrillTreeEngine`, `NotebookCandidateRunner`, `WingEstimates` | `ShellSession`, `CommandBus`, `FoilReq 2.0` stiffness AST/validator, `StiffnessSizingEngine`, 5-Stage Proof Rail | Round-trip `FoilReq 2.0` parse; cantilever beam unit verification against KB 12 exact `I_solid = 0.0394·c·h³` fixture; `AI-01` offline pass |
| **Wave E2 · Bidirectional CLI ⇄ CAD Precision Mode** | Wire 1-click **CAD Precision Mode** directly inside the right canvas so CLI `/edit`, NL edits, and direct CV/corner/property manipulation share one `AuthoringSession` and emit live transcript diffs. | `PlanCanvas`, `ElevationView`, `SectionEditorView`, `PropertiesView`, `GuidedEditCompiler`, `GuidedNextActions` | `UnifiedGeometryMutation` router, live shell event feed on manual CAD commit, `TQ9` downstream staleness ribbon | Byte-identical `FoilDSL 4.3` & 1-step Undo parity between CLI `/edit` and manual CAD drag across all canonical scenarios |
| **Wave E3 · `SimReq 1.0` & Plain-English CFD Grilling** | Add Stage 3 second `grill-me` loop compiling plain-English riding validation scenarios into `TypedCaseModel[]` + M4 lint + compute/GPU budget + `COMMIT-05` Run Consent card inside the shell. | `TypedCaseModel`, `OpenFoamCaseEmitter`, `GmshCase`, `StructuredCase`, `SolverSetupService`, `GrillTreeEngine` | `SimReq 1.0` AST/parser/validator, `SimReqCompiler`, `AI-06` `SimReqDecomp` eval cases | Zero invalid/unlinted OpenFOAM dicts across boundary test matrix; consent gate cannot be bypassed |
| **Wave E4 · Live OpenFOAM Streaming Telemetry** | Upgrade `CfdCasePipelineService` + `CfdOutputHarvester` with `LiveRunTelemetryStream` tailing `solverInfo`, `forceCoeffs`, `yPlus`, and periodic `wingSurface` dumps into live shell milestones and real-time charts. | `LocalCfdRunSubstrate`, `CfdOutputHarvester`, `CfdRunStateMachine`, `MeshGateEvaluator` | `LiveRunTelemetryStream`, streaming convergence/y+ charts, mid-run `Cp` preview | Real WSL2 OpenFOAM v2512 run streams live updates with `READER-SHARE` safety and clean cancel / zero orphans |
| **Wave E5 · Flow Visualization Studio & AI Verdict** | Run the 2-day `IFlowViewportHost` GPU spike (Option A vs Option B); build headless `FlowReductionSidecar` (`foamToVTK`/`pvbatch` ≤ 40 MB/sample), Flow Studio presets (`Cp`/`σ`, `τ_w` LIC, RK4 streamlines, `Q`, slice scrubber), and `AI-03`-grounded Verdict + Next Actions. | `ResultsProjection`, `ParaViewHandoff`, `AssistantService`, `AssistantValidators` (`AI-03`, `LAB-01`) | `FlowReductionSidecar`, `FlowSceneManifest`, `IFlowViewportHost`, `VerdictSynthesizer` | Frame rate ≥ 30 fps on Windows x64/ARM64; `TableTwin` numeric parity; 0 ungrounded numerals; 1-click `Open in ParaView` handoff |

---

## 9. Trade-offs, Risks & Adversarial Disconfirmation

Inline Stage-4 adversarial review across the relevant project personas (`docs/domain-experts.md` + pack reviewers):

| Persona Lens | Key Challenge / Risk Surfaced | Mitigation Built into Proposal |
|---|---|---|
| **The Simplifier** | Risk of building a "third UI" that duplicates both `AI Notebook` and the 7-area workbench, or letting this exploratory proposal masquerade as a locked spec. | Proposal explicitly **merges** `AI Notebook` + `Guided AI Sidebar` into one primary default shell (retiring duplicate AI surfaces) and marks all schemas/visuals exploratory pending `/specify`. |
| **Hydrofoil Hydrodynamicist** | Risk of showing deep-water `25 kn` cavitation margins without free-surface disclosure (`h/c < 5`), calling steady streamline animation "transient", or letting `Q`-criterion pose as wall separation. | Mandatory `A5.1`/`A5.4` notices, explicit steady-field animation caption (`VIZ-04`), strict `τ_w` vs `Q` separation rule (KB 11), and `ANA-06` discrepancy record (never averaging local vs CFD). |
| **Structures & Materials Expert** | Risk that *"optimize for stiffness"* misleads a designer into treating a Tier-0 `I_solid`/`EI` estimate as structural safety certification or layup sign-off. | Hard framing throughout: Tier-0/Tier-1 stiffness is **sizing-only** (`EI` / relative deflection index), explicitly displays **"Not structural sign-off; local buckling, ply drops, impact, and fatigue not assessed"**, and exposes load factor `n` as an explicit provenance-tagged input. |
| **CFD & Numerical Verification Expert** | Risk that plain-English `SimReq` grilling hides bad meshes or lets a designer mistake an early live residual drop for converged truth. | `MeshGateEvaluator` (R1–R5) and `DR-F2-1` three-part convergence criteria stay immovable Tier-0 gates; live streaming labels in-flight metrics **"Live — not converged"** until final harvest passes all criteria. |
| **Computational Geometry Expert** | Risk that bidirectional CLI + CAD mutations create a shadow geometry AST or subtle refit drift. | Both CLI `/edit` and CAD Precision Mode dispatch strictly through `AuthoringSession` over one `FoilDSL 4.3` record (`ADR-0002`), sharing one `SurfaceHash` and Undo stack. |
| **UX & Accessibility Lens** | Risk that an interactive flow studio relies on colour alone, breaks keyboard navigation, or overloads narrow desktop viewports (`1024 × 700`). | Perceptual Crameri `vik`/`batlow`/`cividis` palettes paired with isolines, hover probes, and linked `TableTwin`; `DESIGN.md` tokens across Light/Dark/High-Contrast; `prefers-reduced-motion` pauses streamline/live animations cleanly. |

---

## 10. Open Questions for `/specify` (Handoff)

The following consequential questions remain intentionally open for `/specify` and `/define-architecture` to settle:

1. **Flow Viewport rendering stack (Option A vs. Option B hybrid):** Does the 2-day Windows x64/ARM64 GPU spike favor a pure native `OpenGlControlBase` + Silk.NET flow viewport (Option A) or an isolated WebView2/WebGPU Flow Studio pane (Option B) for reaching ParaView-surpassing interactive streamline/LIC quality within the 16 GB RAM budget?
2. **Classic 7-area workbench lifecycle:** Should the Classic 7-area layout remain permanently available via a workspace toggle (`View ▸ Workspace Mode`), or be deprecated once Waves E1–E5 reach feature parity?
3. **Headless reduction dependency (`pvbatch` vs. OpenFOAM-only `foamToVTK` + C#):** Should `FlowReductionSidecar` assume ParaView (`pvbatch`) is installed alongside WSL2 OpenFOAM, or run 100% inside the existing WSL2 `openfoam2512` distro (using OpenFOAM functionObjects + `foamToVTK` + a lightweight C#/Python reducer) so users get full in-app streamlines/slices/`Q`/`τ_w` with **zero separate ParaView install**?
4. **Tier-1 composite beam timing:** Should Wave E1 ship Tier-0 geometric `I_solid`/`I_skin`/deflection-index first and bring coupled 1D composite beam (`DCFoil.jl`-benchmarked bend-twist) in a later wave, or include an in-process C# 1D coupled beam solver from the start?
5. **Multi-point OpenFOAM sweep concurrency & GPU default:** Per ADR-0014, native CPU GAMG stays default until equal-`Cl`/`Cd` measurements favor `petsc4Foam` GPU; `/specify` must set how `SimReq 1.0` exposes single-point vs. 3-point sweep queuing and time-cap policies.
6. **External headless CLI parity:** Should `cfd-workbench shell` also be exposed as an interactive terminal TUI/REPL for power users and scripted CI workflows, sharing the exact same `ShellSession` event stream?

---

**Next step when ready:** Review the [Interactive HTML Prototype](../mockups/cli-centric-cfd-experience.html) alongside this proposal, pick any adjustments to the workflow, primitives, or Option A/B spike scope, and hand off to `/specify`.
