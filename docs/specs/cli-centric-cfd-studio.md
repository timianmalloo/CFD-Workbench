---
id: spec-cli-centric-cfd-studio
title: "Spec: CFD Studio — Streamlined CLI-Centric, Spec- and Proof-Driven Hydrofoil Experience"
type: spec
status: draft
owner: "@timianmalloo"
phase: specification — /specify (Parts A, B, C) + /ui-design mockup & rubric review
tags: [spec, studio, cli-shell, foilreq, simreq, stiffness, openfoam, wsl2, visualization, cad, ux, ui]
links:
  - { to: proposal-cli-centric-cfd-experience, rel: refines }
  - { to: note-20261212-studio-stack-and-flow-decisions, rel: depends-on }
  - { to: spec-cfd-workbench-v1, rel: refines }
  - { to: spec-ai-guided-design-notebook, rel: supersedes }
  - { to: spec-guided-ai-assistant, rel: supersedes }
  - { to: adr-application-stack, rel: depends-on }
  - { to: adr-0009-cad-first-shell, rel: relates-to }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: kb-hw-visualization, rel: depends-on }
  - { to: kb-hw-integration-and-ai-workflows, rel: depends-on }
  - { to: kb-hw-structures-materials-and-manufacturing, rel: depends-on }
  - { to: design-language, rel: depends-on }
  - { to: mockup-cli-centric-cfd-studio, rel: tested-by }
  - { to: ui-review-cli-centric-cfd-studio, rel: documents }
review-by: "2027-06-12"
summary: >-
  Three-layer product specification (Functional + Conceptual Domain Model + FoilReq 2.0 & SimReq 1.0
  grammars, UX Structure and Flows, and sparse Industrial UI Surface) for CFD-Workbench's primary
  CFD Studio experience on Windows x64 and ARM64 (C#/.NET 10 + Avalonia + Silk.NET GPU + WSL2 OpenFOAM
  v2512). Unifies conversational/slash-command design & CFD specification, Tier-0/1 hydroelastic
  stiffness sizing, bidirectional CLI and 7-area Manual Workbench mutations over one FoilDSL 4.3
  authority, live in-situ OpenFOAM streaming, and ParaView-free native 3D flow diagnostics inside an
  economical CLI + precision-toolbar + contextual-tooltip + single-focus side-pane workspace.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Spec: CFD Studio — Streamlined CLI-Centric Hydrofoil Design & Simulation

- **Status:** Draft (pending operator review of specification + `/ui-design` interactive HTML mockup)
- **Tier (cost-of-error):** T2 (establishes primary default UX metaphor, extends `FoilReq` to `2.0` with Tier-0/1 stiffness sizing, introduces `SimReq 1.0` plain-English OpenFOAM experiment compilation, adds live WSL2 in-situ streaming and ParaView-free native GPU flow diagnostics, and consolidates prior AI surfaces)
- **Targets:** Windows x64 (`win-x64`) and Windows ARM64 (`win-arm64`) on C#/.NET 10 + Avalonia 11.3.14 + Silk.NET GPU + WSL2 OpenFOAM ESI v2512 ([Decision Note](../notes/note-20261212-studio-stack-and-flow-decisions.md), Ruling 310 D1, [ADR-0003](../adr/0003-application-stack.md), [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md))
- **Author(s) / date:** Product Strategist · Domain Researcher · Data & Persistence Architect · UX Researcher / IA · UX & Accessibility · Security & Identity · Hydrofoil Hydrodynamicist · CFD & Numerical Verification · Computational Geometry · Structures & Materials · Design Optimization · 2026-12-12
- **Revision 2026-12-29 (ST r2, FR-207):** the setup of `/solve` (US-9, B5), one text for the [Setup dialogue rules](#setup-dialogue-rules), and the note on one home for the brief (A10). Source: Rulings 376 D4 and 401 D5, and section 7 of the [UI review](../reviews/ui-studio-solve-and-shell.md). A specification only; no code is changed. Its reader verdicts are pending (Part D). The mockup does not show it.
- **Companion artifacts:** [Interactive HTML Mockup](../mockups/cli-centric-cfd-studio.html) ([hub](../mockups/cli-centric-cfd-studio.md)) · [UI Direction & Rubric Review](../reviews/ui-cli-centric-cfd-studio.md) · [Stack & Flow Decision Note](../notes/note-20261212-studio-stack-and-flow-decisions.md)

---

## Stage 0 Grounding & Reconciliation with Existing Specifications

Graph traversal (1–2 hops from `proposal-cli-centric-cfd-experience` → `spec-cfd-workbench-v1`, `spec-ai-guided-design-notebook`, `spec-guided-ai-assistant`, `adr-application-stack`, `adr-0009-cad-first-shell`, `adr-0014-openfoam-wsl2-windows-nvidia`, `kb-hw-visualization`, `kb-hw-structures-materials-and-manufacturing`, `kb-hw-integration-and-ai-workflows`, `design-language`):

| Prior Artifact / Rule | Reconciliation in `spec-cli-centric-cfd-studio` |
|---|---|
| **`spec-ai-guided-design-notebook` & `spec-guided-ai-assistant`** | **Consolidated & superseded as separate UIs** (human Reaction #2). Their verified Core engines (`FoilReqParser`, `GrillTreeEngine`, `GuidedEditCompiler`, `GuidedNextActions`, `AssistantValidators`) are **reused and unified** into one primary **CFD Studio** experience so the user never bounces between a greenfield Notebook and a separate Area 2 CAD sidebar. |
| **`spec-cfd-workbench-v1` & `ADR-0009` (7-Area Shell)** | Retained as the complementary **`Manual Workbench`** workspace mode (`Studio ⇄ Manual Workbench` toggle in the top toolbar, human Q2). Both workspaces observe and mutate the **exact same `AuthoringSession` and `.cfdw.json` project state** with zero import/export seam. |
| **`ADR-0003` (C#/.NET 10 + Avalonia) vs. Rust Port** | Confirmed and retained after measuring `214,746` verified C#/XAML/test LOC ([Decision Note D1](../notes/note-20261212-studio-stack-and-flow-decisions.md)). Native GPU 3D flow rendering uses Avalonia GPU hosting + `Silk.NET` (MIT), avoiding both a high-risk 214k-LOC Rust rewrite and WebView2 memory overhead. |
| **`ADR-0014` (WSL2 OpenFOAM v2512 + GPU `petsc4Foam`)** | Extended with **100% WSL2-native flow reduction** (OpenFOAM v2512 `functionObjects` + `foamToVTK` emitting `≤ 35 MB` binary `.vtp` bundles, zero ParaView install required — human Q3) and **1–3 point serial queue** (`CPU GAMG` default; `petsc4Foam` GPU unlocked when hardware-qualified and mesh `≥ 250k cells` — delegated Q5). |
| **`COMMIT-01..05`, `AI-01..06`, `LAB-01`, `FR-020`** | Preserved at full force: 100% offline manual capability (`AI-01`); zero silent clamping (`AI-02`); strict numeral grounding (`AI-03`); single BYOK endpoint + byte-exact redacted payload preview (`AI-04`); eval-suite lockout (`AI-06`); zero LLM coordinates/dicts (`COMMIT-04`); explicit compute consent (`COMMIT-05`); zero marketing superlatives (`LAB-01`); **zero internal requirement codes or process jargon (`Grill-Me`, `AI-04`, `DR-F2-1`, `Accepted source bytes`) in user-facing UI copy (`FR-020`)**. |
| **Structures & Materials boundary (`KB 12`)** | Adds deterministic Tier-0 section-polygon inertia (`I_xx`, `I_solid`, `I_skin`, `J`) + in-process C# Tier-1 1D Coupled Composite Beam (`K_s u = f_hydro(u + θ)`, benchmarked to `Ng et al. 2024` / `DCFoil.jl` Moth T-foil — delegated Q4). Strictly bounded as **sizing & bend–twist coupling estimate only — never structural sign-off**. |

---

## Part A — Functional Specification

*What the product must do and why. Owner: Product Strategist + Data & Persistence Architect + Domain Experts.*

### A1. Problem (Solution-Independent)

Hydrofoil designers start from multi-objective physical riding goals — e.g., *"high bending/torsional stiffness for steep wave drops, strong glide and low-end lift, and a 25-knot cavitation ceiling"* — and must converge through fast geometric/physics trade-offs into high-fidelity 3D RANS verification and flow diagnosis.

Existing engineering workflows force three painful breaks:
1. **Translation & hidden-conflict gap:** Designers either fill rigid numeric CAD/CFD forms (hiding conflicts like thin-wing flex vs. suction-peak cavitation until late) or use chat wrappers that guess unstated assumptions and invent physically invalid setups.
2. **Fragmented multi-screen UI bloat:** Moving from requirements → parametric geometry → fast 2D/3D aerodynamics & stiffness → OpenFOAM boundary conditions → live run monitoring → 3D flow post-processing typically scatters controls across dozens of boxed panels and external tools (XFOIL, CAD, terminal, ParaView), breaking flow and making causality between a flow flaw and a geometric parameter opaque.
3. **Post-processing disconnect:** Traditional CFD post-processors (ParaView) require manual filter-pipeline assembly on multi-gigabyte volumes and have zero awareness of the wing's parametric `FoilDSL` definition, ITTC seawater cavitation speeds in knots, or constant-load rider trim.

### A2. Target Users & Jobs-to-be-Done

- **Primary Persona — Hydrofoil Designer / Foiling Engineer (`Verified` repo target, `spec-cfd-workbench-v1` §A1):** Understands foiling trade-offs (takeoff, glide `L/D`, carving roll, breach/cavitation margin, wing flex/washout) and inspects physical quantities (`CL`, `CD`, `−Cp`, `σ`, `V_crit`, `y+`, `τ_w`, `EI`, tip deflection), while expecting calm, economical tooling that handles boilerplate math and OpenFOAM plumbing deterministically.
- **Complementary Mode — Precision Tweaker:** Drops into direct B-spline curve/station/property manipulation (either inline in the Studio side pane or via the 1-click `Manual Workbench` toggle) whenever tactile geometric fairing is faster than typing.
- **Core Job-to-be-Done:** *"From one calm, CLI-like studio workspace, clarify my riding and stiffness targets through focused dialogue, shape and test a single authoritative 3D hydrofoil model across fast local physics and manual CAD tweaks, specify and stream a verified WSL2 OpenFOAM simulation in plain English, and inspect domain-native 3D flow diagnostics that connect flow behavior directly back to my next geometric refinement."*

### A3. Core Worked Scenario (Verified ITTC 15 °C Seawater & KB 12 Beam Arithmetic)

Pinned constants (**ITTC 7.5-02-01-03 Rev 03**, 15 °C seawater): `ρ = 1026.02 kg/m³`, `ν = 1.1892 × 10⁻⁶ m²/s`, `p_v = 1,671 Pa`, `p_atm = 101,325 Pa`, `g = 9.80665 m/s²`, `1 kn = 0.514444 m/s`, reference depth `h_ref = 0.45 m` (`Δp = 104,181.8 Pa`), rider + board + foil load `W = 1,050 N`.

1. **Intent & Focused Clarification (Spec 1 — `FoilReq 2.0`):**
   - Designer enters in the Studio command bar: *"Create a wave-riding foil prioritizing stiffness, glide, low-end lift, and a 25-knot cavitation threshold for a 90 kg rider, span under 950 mm."*
   - Deterministic `FoilReqValidator` + `StiffnessSizingEngine` flag the physical tension immediately: at `b = 920 mm`, `S = 830 cm²` (`AR = 10.20`), `25.0 kn` (`12.86 m/s`) yields `σ = 1.228`, while a `9.0% t/c` woven carbon layup (`E = 70 GPa`, `I_solid = 5,199 mm⁴`) deflects `3.82%` of semispan at 1g (`7.64%` under a 2g wave drop).
   - Studio poses **one concise inline question at a time** (no cluttered multi-card form): Q1 confirms `UD carbon spar (135 GPa, +10° washout bias)` with `11.2%` root `t/c` (`I_solid = 10,023 mm⁴`, `EI = 1,353 N·m²`, cutting 1g deflection to `4.72 mm` = `1.03%` semispan, sizing-only); Q2 confirms `h_ref = 0.45 m` and `≤ 10.8 kn` takeoff target. Proof Gate **P1** turns green.
2. **Candidate Synthesis & Unified CLI ⇄ CAD Refinement (`r1 → r2`):**
   - Studio synthesizes `FoilDSL 4.3` revision `r1`, runs `PanelMethod` + `NeuralFoil` + `VortexLattice` + `Tier-1 Coupled Beam` in `< 2 s`, and renders the clean 3D/2D wing in the right side pane.
   - Designer types `/edit tip-corner 24mm --sweep +1.5deg` (or toggles **`Manual Workbench`** to drag a B-spline CV directly). Both paths commit `r2` onto the **same `AuthoringSession`** (`SurfaceHash` updates atomically; 1-step `Ctrl+Z` reverts either). Proof Gate **P2** holds.
3. **Plain-English CFD Specification (Spec 2 — `SimReq 1.0`):**
   - Designer clicks **`Verify in OpenFOAM`** (or types `/solve`). Studio asks at most five fixed questions, one at a time, and shows hours and a finish time before each choice of points (B5; amended 2026-12-29): *What do you want to learn?*, *Which points?* (`25.0 kn steep drop` + `15.0 kn bottom-turn carve`), *Hold your weight, or a fixed angle?* (constant `1,050 N`), *Which water?* and *How deep does the wing ride?*. The compute settings are not asked, because the wing run has one set: RANS with Spalart-Allmaras, 16 processor cores, about 2 hours for each point. The review states them.
   - Core deterministically compiles `SimReq 1.0 → TypedCaseModel[2]`, passes M4 dictionary lint (`allowSystemOperations 0`), and the setup panel shows the **review** (`2 points · about 4 h · the finish time · 4 to 5 GB disk for each point`). Designer clicks **Start simulation**, a separate act. Proof Gate **P3** clears.
4. **Live In-Situ Streaming OpenFOAM Execution:**
   - WSL2 OpenFOAM v2512 meshes via `Gmsh`/`Structured` (`1.84M` cells, `MeshGate R1–R5` passed) and streams `solverInfo`, `forceCoeffs`, `yPlus`, and periodic surface `Cp`/`τ_w` `.vtp` snapshots directly into the side pane. At iteration `1,240`, all three convergence criteria pass (`Cl` half-band `≤ 1e-3`, `Cd` half-band `≤ 2e-4`, zero turbulence bounding). Proof Gate **P4** clears.
5. **Native Flow Diagnostics & Grounded Next Action:**
   - Without ParaView installed, the side pane switches smoothly to the **Flow View**: `Cp` (`vik` diverging around `Cp = 0` + isolines), `V_crit` in knots (`27.6 kn > 25.0 kn`), `τ_w` skin-friction lines revealing a small `Cf,x < 0` reversal pocket at `η = 0.89..0.95`, and RK4 steady streamlines + `Q` tip-vortex core.
   - Clicking the `η = 0.91` reversal zone pops a quiet precision tooltip naming the governing tip station (`cfdw-dw-092`, `tip corner 24 mm`, local `Cl 0.21`) and a 1-click `/edit washout -0.6deg` refinement action. Proof Gate **P5** clears.

### A4. Explicit Non-Goals

- **No full Rust rewrite in this milestone** ([Decision Note D1](../notes/note-20261212-studio-stack-and-flow-decisions.md)).
- **No external headless terminal TUI/REPL parity in MVP** (`cfd-workbench` one-shot CLI verbs remain supported; interactive terminal REPL is deferred post-MVP per human Q6).
- **No ParaView or `pvbatch` installation required** for any in-app 3D flow diagnostic (`ParaViewHandoff` is optional export only).
- **No LLM-authored coordinates, knots, meshes, OpenFOAM dictionaries, or ungrounded numerals** (`COMMIT-04`, `AI-03`).
- **No structural safety, fatigue, buckling, or manufacturing certification claims** (`KB 12`, `LAB-01`).
- **No cloud accounts, telemetry, or multi-endpoint API sprawl** (`AI-01`, `AI-04`).

### A5. Conceptual Domain Model (DM1 / DM4 — Decided Before UX & UI)

**Bounded Context:** `CfdStudio` — orchestrates intent specification, candidate evolution, experiment specification, live verification streaming, and reduced flow diagnostics over `Design` (`AuthoringSession`), `Analysis`, and `ProfileCatalog` without duplicating geometry ownership.

#### Ubiquitous Language & Aggregate Boundaries

| Domain Concept | Kind | Aggregate Root & Protected Invariant |
|---|---|---|
| **`StudioSession`** | Aggregate Root | **Invariant:** Holds a strictly ordered, append-only timeline of `StudioEvent`s referencing immutable `DesignSpecification`, `AuthoringRevision`, `ExperimentSpecification`, and `VerificationRun` identities; mutating an upstream spec or geometry revision deterministically marks all downstream experiment/run assessments **Out of Date** (`TQ9`). |
| **`DesignSpecification` (`FoilReq 2.0`)** | Aggregate Root (Immutable Versioned) | **Invariant:** Every numeric constraint or objective carries an explicit physical unit (or dimensionless ratio), a provenance tag (`Stated · Inferred · Defaulted · Flagged · Unknown`), passes dimensional and `COMMIT-02` proprietary-geometry firewall validation, and declares stiffness policy as sizing-only before any candidate can be seeded from it. |
| **`ClarificationPrompt`** | Value Object | **Invariant:** At most **one** blocking clarification question is active at a time (in the stream, or in the pinned panel for the setup of `/solve`), bound to the exact unresolved `DesignSpecification` or `ExperimentSpecification` slot(s) it settles. |
| **`AuthoringRevision` (`FoilDSL 4.3`)** | Existing Aggregate Root (`Design` context) | **Invariant:** **Single geometric authority (`ADR-0002`)** — whether mutated by a Studio slash command, a natural-language `TypedCadOperation[]`, an inline Studio canvas handle, or the 7-area `Manual Workbench`, every accepted change produces one `GeometryStatus.Certified` `FoilDSL 4.3` snapshot identified by `BLAKE3` `SurfaceHash` on one shared Undo/Redo timeline. |
| **`StiffnessAssessment`** | Derived Value Object | **Invariant:** Computed deterministically from `AuthoringRevision` section polygons, declared `LaminatePreset`, and spanwise hydrodynamic strip loads (`Tier-0` polygon inertia + `Tier-1` 1D coupled beam); never persisted as authoritative truth and never emitted without its non-certification boundary tag. |
| **`ExperimentSpecification` (`SimReq 1.0`)** | Aggregate Root (Immutable Versioned) | **Invariant:** Binds to one exact `SurfaceHash`, defines `1..3` physically valid riding verification points with explicit water/depth/trim basis, compiles deterministically to M4-linted OpenFOAM case parameters (`allowSystemOperations 0`), and cannot launch execution without an explicit user confirmation event (`COMMIT-05`). |
| **`SetupDraft`** (new, US-9) | Entity inside `StudioSession`, at most one for each project | **Invariant:** Holds only answers that the person gave by an act in the setup dialogue, each with how it was given and where its value came from. It is not an `ExperimentSpecification` until the person starts the run from a current, complete review. It holds no option, recommendation, time or unaccepted value of the brief. |
| **`VerificationRun`** | Existing Aggregate Root (`Analysis/CfdRun` context, extended) | **Invariant:** Transitions monotonically through the 11-state pipeline (`Pending → Readiness → Meshing → MeshGate → Solving → Harvesting → Terminal`), emitting non-mutating `InSituTelemetryFrame`s during `Solving` and earning the solver-gate-met status **only** when `MeshGate` (R1–R5), 3-part residual/force-band convergence (`DR-F2-1`), `y+` check, and clean orphan scan all pass. |
| **`FlowArtifactBundle`** | Immutable Entity | **Invariant:** Content-addressed (`BLAKE3`) reduced visualization package (`≤ 35 MB` per operating point) extracted inside WSL2 OpenFOAM from one `VerificationRun` time snapshot, carrying wall scalars (`Cp`, `Cf`, `y+`, `τ_w`), span slices, RK4 streamlines with termination codes, `Q` vortex-core surface, cavitation iso-contour (`−Cp = σ`), and complete 9-field provenance. |
| **`ProofLedger`** | Derived Read Projection | **Invariant:** Pure deterministic function of `(DesignSpecification, AuthoringRevision, StiffnessAssessment, ExperimentSpecification, VerificationRun, FlowArtifactBundle)` yielding exact gate states `P1..P5` (`Unstarted · Clarifying · Met · OutOfDate · Refused`) and discrepancy `δ = f_CFD − f_local` (never averaging tiers, `ANA-06`). |

#### Formal `FoilReq 2.0` Grammar Extension (Adds `StiffnessBlock` to `FoilReq 1.0`)

`FoilReq 2.0` retains all `FoilReq 1.0` productions (`brief`, `rider`, `water`, `envelope`, `reference`, `objectives`, `maneuvers`, `open_questions`) and adds `StiffnessBlock`:

```ebnf
FoilReqDoc       ::= 'foilreq' ('"1.0"' | '"2.0"') '{' Block+ '}'
Block            ::= BriefBlock | RiderBlock | WaterBlock | EnvelopeBlock
                   | StiffnessBlock | ReferenceBlock | ObjectivesBlock
                   | ManeuversBlock | OpenQuestionsBlock

StiffnessBlock   ::= 'stiffness' '{' StiffnessField+ '}'
StiffnessField   ::= 'construction' ':' ConstructionKind Tag ';'
                   | 'laminate' ':' LaminateId Tag ';'
                   | 'fiber_bias_deg' ':' Qty Tag ';'            (* +deg = toward LE = washout per KB 12 *)
                   | 'skin_thickness' ':' Qty Tag ';'            (* required when construction = skin_over_core *)
                   | 'max_tip_deflection' ':' Comparator Qty Priority? Tag ';'
                   | 'max_tip_twist' ':' Comparator Qty Priority? Tag ';'
                   | 'load_factor' ':' Number Tag ';'            (* provenance-tagged g multiplier, e.g. 1.0 or 2.0 *)
                   | 'scope' ':' '"sizing-only-not-structural-signoff"' ';'
ConstructionKind ::= 'monolithic_spar' | 'skin_over_core'
LaminateId       ::= 'ud-hm-carbon-175' | 'ud-sm-carbon-135' | 'woven-carbon-70' | 'e-glass-40' | 'alu-6061-72'
```

#### Formal `SimReq 1.0` Closed EBNF Grammar (Plain-English CFD Experiment Spec)

```ebnf
SimReqDoc        ::= 'simreq' '"1.0"' '{'
                     TargetBlock ScenariosBlock PhysicsBlock MeshAndGateBlock BudgetBlock '}'

TargetBlock      ::= 'target' '{' 'revision' ':' Ident ';' 'surface_hash' ':' String ';' '}'
ScenariosBlock   ::= 'scenarios' '{' ScenarioPoint ScenarioPoint? ScenarioPoint? '}' (* 1..3 points *)
ScenarioPoint    ::= 'point' Ident '{'
                     'intent' ':' String ';'
                     'speed' ':' Qty Tag ';'
                     'trim' ':' ('hold_load' '(' Qty ')' | 'fixed_alpha' '(' Qty ')') Tag ';'
                     'depth_ref' ':' (Qty | '?') Tag ';' '}'

PhysicsBlock     ::= 'physics' '{'
                     'regime' ':' ('steady_rans_SpalartAllmaras' | 'steady_rans_kOmegaSST') ';'  (* the wing run has the first; the second is read in older files and refused at confirm *)
                     'water' ':' ('ittc_seawater' | 'ittc_freshwater') '(' Qty ')' ';'
                     'cavitation_mode' ':' 'single_phase_cp_screen' ';' '}'

MeshAndGateBlock ::= 'verification' '{'
                     'mesher' ':' ('structured' | 'gmsh' | 'snappy') Tag ';'
                     'density' ':' ('screening' | 'standard' | 'fine') Tag ';'
                     'yplus_p95_max' ':' Number ';'
                     'cl_half_band' ':' Number ';'
                     'cd_half_band' ':' Number ';'
                     'max_iterations' ':' Number ';' '}'

BudgetBlock      ::= 'execution' '{'
                     'pressure_arm' ':' ('cpu_gamg' | 'gpu_petsc4foam') Tag ';'
                     'in_situ_interval' ':' Number ';'
                     'est_wall_minutes' ':' Number ';' '}'
```

#### Five Immovable Proof Gates (`P1–P5`)

1. **`P1` (Design Spec Proof):** `FoilReq 2.0` parses cleanly; units & bounds valid; `CL_takeoff`, cavitation `σ`, and `EI` deflection tensions either resolved or explicitly user-accepted as `Flagged`; zero proprietary geometry tokens.
2. **`P2` (Candidate & Stiffness Proof):** `Geometry.Assess == Certified`; positive Bernstein chord; Ruling 93 tip-chord floor; admitted catalog sections only; local hydro + Tier-0/1 beam stiffness executed with mandatory `A5.1`/`A5.3`/`A5.4`/`ANA-05` + sizing-only provenance metadata.
3. **`P3` (Experiment Spec Proof):** `SimReq 1.0` bound to current `SurfaceHash`; `1..3` points within Reynolds/speed bounds; compiled `TypedCaseModel[]` passes OpenFOAM M4 dictionary lint (`allowSystemOperations 0`, zero shell injection); WSL2 `cfdw-openfoam2512-arm64` readiness verified; explicit user `RunConfirmation` recorded (`COMMIT-05`).
4. **`P4` (Full-Solve Numerical Proof):** `MeshGateEvaluator` R1–R5 passed; `DR-F2-1` 3-part convergence passed (residual drop, `Cl`/`Cd` rolling half-bands, zero turbulence bounding in window, `< max_iterations`); `y+ p95` within target band; `OrphanScanResult.Clean == true`.
5. **`P5` (Flow Artifact & Grounded Verdict Proof):** WSL2-reduced `FlowArtifactBundle` (`≤ 35 MB`/point) hash-bound to `RunId` & `SurfaceHash`; 9-field provenance & exact `TableTwin` numeric parity; discrepancy `δ = f_CFD − f_local` recorded without averaging; AI summary passes `AI-03` numeral check and `LAB-01`/`FR-020` copy checks.

### A6. LOA Archetype & Tier Allocation

- **LOA Archetype:** **Archetype C (Tool-Mediated Constructor)** + **Archetype E (Generate-Verify-Select)** + **Archetype B (Grounded Explainer)** under explicit human gate confirmations.
- **Tier Allocation:**
  - **Tier 0 (Deterministic C# + WSL2 OpenFOAM v2512, 0 LLM tokens):** All EBNF parsing/validation, physics tension math, `FoilDSL 4.3` compilation, `Geometry.Assess`, `PanelMethod`/`NeuralFoil`/`VLM`/`StripCoupler`, Tier-0 polygon inertia + Tier-1 1D coupled composite beam, `SimReq → TypedCaseModel` compilation + M4 dict lint, OpenFOAM execution, in-situ `.vtp` reduction, `ProofLedger` gates `P1–P5`, next-step ranking, slash-command execution, and the whole setup dialogue of `/solve`: its questions, their order, options, reasons, figures and refusals.
  - **Tier 2 (Single-Endpoint BYOK Reasoning Model, `AI-04`/`AI-06` gated):** Natural-language → `FoilReq 2.0` / `SimReq 1.0` decomposition, phrasing of the clarification questions of the riding brief (`FoilReq`), NL → `TypedCadOperation[]` translation, and `AI-03`-checked plain-English synthesis of local/OpenFOAM results into riding trade-offs and suggested CLI refinements. **The setup questions of `/solve` are not in this tier:** they are fixed text, and no number in them comes from a model. For `SimReq 1.0` a model may only stage answers that the person's own words hold, and never an approval (rule 7 of the [Setup dialogue rules](#setup-dialogue-rules)).

### A7. User Stories & Falsifiable Acceptance Criteria (Gherkin)

**US-1 (`STU-01`) — Sparse Studio Launch & Offline Parity (`AI-01`)**
- **Given** CFD-Workbench launches on Windows x64 or ARM64, **when** the main window opens, **then** CFD Studio renders as the primary workspace in `≤ 200 ms` with one top precision toolbar, one clean CLI stream + command bar, and one single-focus side pane (zero nested card grids).
- **Given** no BYOK API key is configured, **when** I use deterministic slash commands (`/seed`, `/edit`, `/solve`, `/flow`, `/undo`) or toggle **`Manual Workbench`**, **then** 100% of geometry, local physics, stiffness sizing, WSL2 OpenFOAM execution, and 3D Flow Studio diagnostics function with zero network calls and an honest inline key-configure prompt only on free-text AI turns.

**US-2 (`STU-02`) — `FoilReq 2.0` Intake, Stiffness Tension Detection & Serial Clarification**
- **Given** an evaluated BYOK key and consented payload (`AI-04`), **when** I submit *"Wave-riding foil prioritizing stiffness, glide, low-end lift, and 25 kn cavitation ceiling for a 90 kg rider, span < 950 mm"*, **then** Studio produces a parse-valid `FoilReq 2.0` spec including a `stiffness` block, deterministically flags any thin-section deflection vs. cavitation conflict, and renders **at most one** active clarification prompt in the stream.
- **Given** an LLM response containing raw coordinates, ungrounded numbers, `LAB-01` banned superlatives, or `FR-020` internal codes, **when** Tier-0 validators inspect it, **then** the invalid payload is withheld with a clear recovery action and zero invalid state mutates `StudioSession`.

**US-3 (`STU-03`) — Tier-0 & Tier-1 Coupled Beam Stiffness Sizing**
- **Given** an `AuthoringRevision` and `FoilReq 2.0` `stiffness` block, **when** local evaluation runs, **then** `StiffnessSizingEngine` computes exact polygon `I_xx`/`J` and 1D coupled composite-beam tip deflection `w_tip` (% semispan) and bend–twist `θ_tip` (deg) in `≤ 25 ms` (matching the `Ng et al. 2024` Moth T-foil benchmark within `1.5%` on the verification fixture), and every UI readout/tooltip labels the result as a sizing estimate and **not** structural sign-off.

**US-4 (`STU-04`) — Bidirectional CLI ⇄ Manual Workbench / Inline CAD Unity**
- **Given** candidate revision `r2` open in Studio, **when** I execute `/edit root-tc 11.4%` in the CLI command bar and then switch to **`Manual Workbench`** (or inline canvas handles) to adjust leading tip corner radius to `24 mm` (`r3 → r4`), **then** both edits mutate the single `AuthoringSession` `FoilDSL 4.3` source, switching workspaces takes `≤ 50 ms` with zero reload, pressing `Ctrl+Z` once in either workspace restores byte-identical `r3`, and downstream `P3–P5` statuses immediately flip to **Out of Date**.
- **Given** an infeasible edit (e.g., tip corner `95 mm` violating `DSL-TIP-CORNER-BOUNDS`), **when** validation runs, **then** `r3` remains byte-identical and Studio offers a 1-click feasible-bound repair chip (`Use 42.4 mm`).

**US-5 (`STU-05`) — Plain-English `SimReq 1.0` Compilation & Consent Gate**
- **Given** a geometry-checked wing (`P2` met), **when** I request a full CFD verification in plain English (*"Check 25 kn steep drop cavitation and 15 kn bottom turn"*), **then** Studio takes the answers that my words hold, asks only for the missing ones among purpose, points, load or angle, water and depth, one question at a time (US-9), compiles `SimReq 1.0` into `1..3` M4-linted `TypedCaseModel`s (`allowSystemOperations 0`), shows the total time, the finish time and the compute settings on the review, and blocks WSL2 process launch until I choose **Start simulation** on that review.

**US-6 (`STU-06`) — Live In-Situ WSL2 OpenFOAM Streaming & Clean Cancel**
- **Given** a confirmed `VerificationRun` running in WSL2 `cfdw-openfoam2512-arm64`, **when** `simpleFoam` iterates, **then** Studio streams residual curves, `Cl`/`Cd` settling bands, discrete `y+` classes, and periodic in-situ surface `Cp` snapshots into the side pane at `≥ 1 Hz` file-tail cadence using `FileShare.Read | FileShare.Delete`, labelling all metrics **Live — in progress** until `MeshGate` + `DR-F2-1` pass.
- **Given** I click **Stop Run** mid-solve, **when** cancellation executes, **then** WSL2 solver processes terminate within `5 s` with `OrphanScanResult.Clean == true`, preserving partial logs and completed earlier points intact.

**US-7 (`STU-07`) — ParaView-Free Native 3D Flow Diagnostics, Multi-View Camera Presets, Perspective Orbit & Flow-to-`FoilDSL` Causality**
- **Given** a completed (or in-situ checkpointed) OpenFOAM point on a Windows machine **with no ParaView installed**, **when** I select the **Flow** lens in the side pane, **then** Studio loads the WSL2-reduced `FlowArtifactBundle` (`≤ 35 MB`) and renders interactive 3D `Cp` (`vik` centered at `0` + isolines), local `V_crit` (kn), `τ_w` skin-friction lines + `Cf,x < 0` reversal contours, steady RK4 streamlines, `Q` tip-vortex core, and a full-span interactive 3D section slice (`η ∈ [−0.96, +0.96]`) that can be dragged directly via its on-plane `⇄ Slice η` 3D handle in any camera view, scrubbed via the inline `Section Slice` card or bottom `Slice η` slider, stepped with `[` / `]` keys, or set via `/slice <η>`, synced live to a 2D `3D-CFD vs. 2D-Local −Cp(x/c)` plot at `≥ 30 fps`.
- **Given** the **Flow** (or **Foil**) 3D viewport is active, **when** I select a camera preset (**`Iso` · `Top` · `Side` · `Front` · `Back`**) or orbit perspective freely via pointer drag, wheel zoom, or keyboard arrow keys (when the canvas has focus), **then** the 3D wing surface, scalar shading/isolines, 3D streamlines, `Q` vortex core, `η` slice plane, 3-axis orientation triad, and projected 3D hotspot pins rotate coherently in real time (`≥ 30 fps`) with a live yaw/pitch readout.
- **Given** I click or hover a suction peak or `τ_w` separation pocket on the 3D wing from any camera orientation, **when** the contextual tooltip opens, **then** it identifies the governing `FoilDSL` station (`η`), local section/corner parameters, and a 1-click CLI command that stages a geometric refinement.

**US-8 (`STU-08`) — Structured Intent-to-Results AI Assessment Narrative, Discrepancy Record & Ranked Next Actions**
- **Given** harvested OpenFOAM results alongside local VLM/PanelMethod and 1D beam estimates, **when** the CLI assessment summary and **Verdict** view render, **then** the assistant emits a 3-part `AI-03`-grounded narrative (`LAB-01` and `FR-020` clean — rendering `"Priority next steps"` rather than the `LAB-01`-forbidden word `"best"` in UI copy):
  1. **Intent Recap:** Concise restatement of the designer's riding discipline, load, stiffness, glide/low-end, and cavitation goals.
  2. **Qualitative & Quantitative Goal Evaluation (Met vs. Gap / Trade-off):** Evaluates each goal both *qualitatively* (physical flow behavior and on-water handling implication) and *quantitatively* (exact local + 3D OpenFOAM values and discrepancy `δ = f_CFD − f_local`, never averaged per `ANA-06`), explicitly distinguishing **goals met** from **gaps or tight margins** (e.g., outer-tip `Cf,x < 0` trailing-edge shear reversal or tight takeoff margin).
  3. **Ranked Proposed Next Actions:** `2–3` concrete, ranked refinement options, each naming its expected physical gain, its trade-off, and a 1-click button that stages the deterministic `/edit` or `/solve` command.
- **Given** any plot or 3D flow view is active, **when** I toggle **Table**, **then** a linked accessible table displays exact numeric parity with the plotted quantities, and when two CFD-verified revisions exist, a locked-scale `r_a vs r_b` visual diff is selectable.

**US-9 (`STU-09`) — The `/solve` setup: purpose first, time and cost before each choice, nothing starts without an act**

*As a designer, I want `/solve` to ask me what the run is for and to show what each choice costs, so that hours of solving answer my question and not a guess.* The person who owns this product, 2026-12-29: *"I feel like there was a regression because "/solve" did not give me a grilling experience in the last session in the tool - which is how i want to setup the openfoam run"*. The flow is in B5. The rules of the dialogue are in [Setup dialogue rules](#setup-dialogue-rules).

Every criterion runs on fakes: a fake solver that counts starts, a fake clock and a fake model provider that keeps each request body. *The brief* in these criteria states 10, 17.5 and 25 kn, salt water at 22 °C, a depth of 45 cm and a rider load of 95 kg, unless the criterion says otherwise.

*The questions*

- **AC-9.1 (purpose first)** **Given** a checked wing and no setup draft **When** I enter `/solve` with nothing after it **Then** the one open question is *What do you want to learn?*, and no question about speed, load, water or depth is open.
- **AC-9.2 (time before the choice)** **Given** the clock reads 13:10 and no run is in progress **When** Q1 or Q2 is open **Then** each option that sets a number of points holds a figure in hours and a finish time on the hour or the half hour: *about 2 h, done about 15:30* for one point, *about 6 h, done about 19:30* for three. The question also shows the recorded range of one point. An option without either figure fails the check.
- **AC-9.3 (the water of the brief)** **Given** the brief **When** Q4 is open **Then** the first option is *Salt, 22 °C, from your brief*. **Given** a brief at 18 °C in fresh water **Then** the first option is *Fresh, 18 °C, from your brief*.
- **AC-9.4 (a value outside the brief)** **Given** the brief **When** I type `6 kn` at Q2 **Then** the answer line reads *6 kn is below your 10 kn minimum*, the 6 kn is kept as my answer, and the 10 kn is not put in its place.
- **AC-9.5 (Live GPU answers nothing)** **Given** Live GPU shows 6 kn at 3.0° **When** I enter `/solve` **Then** all five answers are open, and Q1 has one more option, *Check exactly what I see in Live GPU · 6 kn, 3.0°*. **When** I choose it **Then** only Q1 is answered; 6 kn at Q2 and 3.0° at Q3 are the recommended options, each with the source *Live GPU*.
- **AC-9.6 (the questions asked are the questions required)** **Given** each row of the option table in B5 **When** the setup is walked to the review **Then** the set of questions asked equals the set in the column *Required answers*, less the answers already given. The check is red when a question has no row, and when a row needs an answer that no question asks.
- **AC-9.7 (one line)** **Given** no draft **When** I enter `/solve whole envelope, 10, 17.5 and 25 kn, salt water at 22 °C` **Then** Q1, Q2 and Q4 are answered with those values, and only Q3 and then Q5 are asked.
- **AC-9.8 (no invented value)** **Given** a brief that states no load **When** Q3 is open **Then** no option holds a load in kilograms or newtons, the question says *Your brief has no rider weight*, and a typed `95 kg` answers it. An app default of the brief (tag `@defaulted`) is not shown as *from your brief*.

*The review and the start*

- **AC-9.9 (no start with an open answer)** **Given** a complete setup **When** each required answer is removed in turn **Then** each time *Start simulation* is unavailable, the open question is named, `/solve confirm` starts nothing, and the fake solver counts 0 starts.
- **AC-9.10 (accept is not approve)** **Given** Q1 is answered and the review is open **When** I choose *Accept all suggested* **Then** each open row that has a recommended answer takes it, a row without one stays open, and the fake solver counts 0 starts. **When** I then choose *Start simulation* on a complete review **Then** it counts 1.
- **AC-9.11 (a changed answer voids the review)** **Given** a complete review **When** I change the depth from 45 cm to 60 cm **Then** *Start simulation* is unavailable until a new review shows 60 cm. The same holds when the wing, or a value of the brief that an answer came from, changes. An approval made for the earlier review starts nothing.
- **AC-9.12 (what the review shows)** **Given** three points at 13:10 **When** the review is complete **Then** it shows the wing revision, each point with its speed and its load or angle, the water, the depth, the mesh, the 16 cores, the disk need, *about 6 h*, *keep the app open until about 19:30*, and what happens when a point fails. A held load also shows the angle that the app found for it.

*What is kept*

- **AC-9.13 (*Back*)** **Given** Q1 to Q3 are answered **When** I choose *Back* twice and then go forward without a new answer **Then** the stored draft is equal, field by field, to the draft before the first *Back*.
- **AC-9.14 (leave and return)** **Given** Q1 to Q3 are answered **When** I close the card, edit nothing, and enter `/solve` **Then** the card opens at Q4 with the three answers in place.
- **AC-9.15 (restart)** **Given** Q1 to Q3 are answered and the project is saved **When** the app is closed and the project is opened again **Then** `/solve` opens at Q4 and the draft is equal to the one before. **Given** the project was not saved **When** I close the app **Then** the app asks about unsaved changes, because the draft is one.
- **AC-9.16 (solver not ready)** **Given** a solver probe that refuses **When** I enter `/solve` **Then** the reason and one button, *Set up solver*, stand above Q1, the questions can be answered, and *Start simulation* is unavailable. **When** the probe passes and I return **Then** the answers are unchanged and no question is asked twice.
- **AC-9.17 (the wing changes)** **Given** Q1 to Q4 are answered on revision r37 **When** an edit makes r38 **Then** the four answers stay, the preflight line names r38, and a review made for r37 cannot start a run.
- **AC-9.18 (a run is in progress)** **Given** a run that should end about 17:30 and a clock at 16:00 **When** I enter `/solve` **Then** the questions work, a one-point option reads *done about 19:30*, *Start simulation* is unavailable with the reason, and the running solve is not stopped.
- **AC-9.19 (a point fails)** **Given** three points and a fake solver that fails the second **When** the plan runs **Then** points 1 and 3 have results, point 2 has its reason, and *Set up this point again* opens the setup with the speed, load, water and depth of point 2 as the options on offer and none of them answered.

*Who may answer and who may start (rules 7 and 8)*

- **AC-9.20 (words do not start a run)** **Given** a complete review **When** a scripted assistant reply says `confirm`, or stages `/solve confirm`, `/solve resume` or the text `yes` **Then** the fake solver counts 0 starts, no such command stands in the command line, and the refusal is shown. **When** the same words stand in an imported file or in a solver log **Then** the count is also 0.
- **AC-9.21 (a staged answer needs my words)** **Given** I wrote to the assistant *will it cavitate at top speed?* **When** its scripted reply stages that purpose, 25 kn, a depth of 45 cm and fresh water **Then** Q1 is answered, because my words hold it; Q2, Q4 and Q5 stay open, because my words hold no speed in knots, no water and no depth.
- **AC-9.22 (no model needed)** **Given** no model key **When** the setup is walked from Q1 to *Start simulation* **Then** it completes, every text of a question is byte-equal to the text shown with a key, and the fake model provider receives 0 requests in both cases.
- **AC-9.23 (no answer leaves)** **Given** the answers 13.7 kn, 91.3 kg, 21.4 °C and 0.437 m, given only in the setup and stated nowhere in the brief **When** I close the card, start no run, and ask the assistant a question about the wing **Then** none of the four values is in a request body of the fake provider. **When** I type `13.7 kn` to the assistant as chat **Then** that text is in the body, and the card had said that words typed to the assistant go to the model provider.
- **AC-9.24 (a value is never moved in silence)** **Given** a brief whose top speed is 27 kn **When** I choose *Will it cavitate at top speed?* **Then** Q2 shows 27 kn with the reason that above 25 kn a run is an experiment, and no option holds 25 kn under the name *from your brief*.
- **AC-9.25 (the words of the copy rule)** **Given** every text that the setup can show **When** the copy check of C5 item 4 reads it **Then** it finds no word of that rule's list. The visible word for a recommended answer is *Suggested*.

### A8. Non-Functional Requirements (ISO/IEC 25010)

| Quality Attribute | Measurable Specification |
|---|---|
| **Functional suitability** | 100% EBNF round-trip parse on `FoilReq 2.0` & `SimReq 1.0`; 0 raw LLM coordinates or OpenFOAM dicts; 0 ungrounded numerals (`AI-03`); 0 `LAB-01` or `FR-020` violations; 1.5% max deviation vs. `Ng et al. 2024` 1D beam benchmark fixture. |
| **Performance efficiency** | Studio open `≤ 200 ms`; `Studio ⇄ Manual Workbench` switch `≤ 50 ms`; Tier-0/1 local hydro + coupled beam `≤ 2.5 s` p95 (beam share `≤ 25 ms`); reduced flow bundle `≤ 35 MB`/point (`≤ 2.5 GB` UI+cache ceiling on 16 GB laptop); 3D Flow Studio orbit & `η`-slice scrub `≥ 30 fps` on Windows x64 & ARM64. |
| **Reliability & fault tolerance** | API errors (401/429/timeout), solver divergence, or mid-run cancel never corrupt `.cfdw.json` or prior revisions/runs; WSL2 cancel verifies 0 surviving PIDs (`OrphanScanResult.Clean`). |
| **Security & privacy** | OS credential store only (`DPAPI`); single endpoint + byte-exact redacted preview (`AI-04`); `<<<CFDW_QUOTED_DATA` fencing; WSL2 `env -i` allow-list + `allowSystemOperations 0` + M4 dict lint + symlink refusal (`ADR-0014`); zero PII/paths in logs or prompts. |
| **Usability & ergonomics** | Primary Studio screen mounts `≤ 1` focal visual canvas and `≤ 7` top-level toolbar controls at rest; `0` nested card-in-card containers (`DX13`); secondary provenance/caveats progressively disclosed via hover/focus tooltips + 1-click Table View. |
| **Compatibility & maintainability** | Windows x64 & Windows ARM64 (`win-x64`, `win-arm64`) on pinned `.NET 10` (`10.0.402`), Avalonia `11.3.14`, `Silk.NET`, `ScottPlot 5` (all MIT); zero VTK/GPL libraries linked in-process (`COMMIT-02`); `.cfdw.json` expand-migrate (`Envelope.studio?`). |

### A9. Comparables, Evidence Ledger & Governance Lenses

| Comparable / Source | What It Establishes | Borrow | Avoid | Confidence |
|---|---|---|---|---|
| **Claude Artifacts & Google Antigravity (AGY)** | Calm, borderless conversational CLI stream paired with a spacious single-focus side artifact pane, compact toolbars, and slash commands. | Continuous typographic stream + dedicated side viewport + progressive toolchips. | Opaque unverified geometry/physics edits or chatty prose walls. | **Verified** (product pattern & user brief) |
| **Apple macOS / Dieter Rams Industrial Design** | Economical chrome, spacing-as-grouping (`DX13`), quiet toolbars, rich on-demand tooltips, one defended focal point per surface (`DX18`). | Single hairline dividers, generous whitespace, whisper-quiet floating lens pill, contextual tooltips. | Box-in-box dashboard grids, permanent warning-banner clutter, internal error-code soup. | **Verified** (`DX12–DX18`, user brief) |
| **ParaView 5.13 / OpenFOAM v2512 `functionObjects`** | OpenFOAM natively computes `Q`, `wallShearStress`, `yPlus`, `Cp`, `streamLines`, and VTK `.vtp` surfaces without ParaView installed (`KB 11`). | WSL2-native `.vtp` extraction (`≤ 35 MB`), Crameri `vik`/`batlow`, `τ_w` vs `Q` physics separation. | Forcing users to wire manual VTK filter pipelines or load 1.5 GB volumes into UI RAM. | **Verified** (`KB 11`, `ADR-0014`) |
| **DCFoil.jl / Ng et al. (IMDC 2024, U. Michigan)** | 19-element 1D composite beam + lifting-line static hydroelasticity reproduces 3D FE and tunnel bend–twist physics (`KB 12` [S1][S6][S22]). | Coupled 1D beam `EI`/`GJ`/`K` sizing + positive-toward-LE washout sign convention + Moth benchmark fixture. | Implying ply-drop, buckling, fatigue, or safety certification. | **Verified** (`KB 12`) |
| **SimScale / Luminary / Foam-Agent (`KB 10`)** | Agentic CAE speeds setup, but raw LLM case writing suffers a ~14-point physical-fidelity gap unless compiled and checked deterministically. | Plain-English `SimReq` dialogue + human budget/run gate + deterministic case emitter & M4 lint. | Freeform LLM-authored OpenFOAM dictionaries. | **Verified** (`KB 10` [S26–S30]) |

**Governance Lenses Walked:** Quality attributes (§A8 ✓) · Threat model STRIDE (`PromptRedactor`, `<<<CFDW_QUOTED_DATA`, WSL2 `env -i` + `allowSystemOperations 0` + M4 lint ✓) · Privacy (zero OS paths/usernames/DRC attributions, local `.cfdw.json` ✓) · Accessibility (WCAG 2.2 AA visual contrast, keyboard-first, tooltips on focus+hover, `TableTwin`, reduced motion ✓; live OS screen-reader track excluded per standing operator directive) · Performance (16 GB RAM `≤ 35 MB` bundle & `≥ 30 fps` budgets ✓) · Release/Rollback (expand-migrate `Envelope.studio?`, `Manual Workbench` preserved, WSL2 distro unregistration clean ✓) · Observability (local `assistant-audit.jsonl`, deterministic solver/gate timings, `"Not recorded"` degradation ✓).

### A10. One Home for the Brief, One Home for the Solve (a note; it orders no build)

Source: Ruling 376, part D4; rows 25 and 26 of the punchlist in the [UI review](../reviews/ui-studio-solve-and-shell.md). Both rows are data-model and information-architecture changes that need their own specification.

**The direction.** The brief has one home. Studio owns the solve. The Run area is history and diagnostics.

**Until that specification exists, a build of the `/solve` setup (US-9) must not work against it:**

1. **No second stored copy of the brief.** The setup draft holds the answers of one setup and nothing else (rule 5 of the [Setup dialogue rules](#setup-dialogue-rules)). Options that come from the brief are read from the brief each time they are shown.
2. **No new solve entry in the Run area.** The setup opens from Studio only. What the Run area has today stays as it is.

**Known today (Verified, `98e7f633`):** two records can answer "what does the brief say". `FoilReq` holds the water and its temperature with a tag (`FoilReqAst.cs:118-122`). `WingDesignBrief` holds its own water (`WingBriefModels.cs:41-66`), which the compiler always sets to salt water at 15 °C (`WingBriefCompiler.cs:108`). For the setup, *the brief* is the `FoilReq` document. A value that only `WingDesignBrief` holds (the compiled load and the screened speeds) may be offered from there; its water may not.

---

## Part B — UX Specification

*How it works — information architecture, user flows, and spatial wireframe skeleton. Owner: UX Researcher / Information Architect (settled before Part C).*

### B1. Structural Principle: Economical CLI + Precision Toolbars + Single-Focus Side Pane

To eliminate the *"tight, busy collection of text boxes"* failure mode, Part B enforces four structural laws across every state:
1. **Two continuous planes, never nested card grids:** The window divides cleanly into a **Left CLI Stream (`40%` default, resizable/collapsible `340 px – 55%`)** and a **Right Visual Studio Side Pane (`60%` default)**, separated by a single `1 px` hairline splitter beneath a single `44 px` **Top Precision Toolbar**.
2. **Continuous multi-line terminal buffer, not boxed chat cards or detached form inputs:** User multi-line briefs, slash-command batches, concise assistant turns, borderless left-rail inline clarifications (`[1]`–`[3]`), compact monospace tool receipts (`▸ Local hydro + 1D beam · r3 · L/D 25.4 · V_crit 28.3 kn · 1g flex 1.03%`), and **the live active tail prompt (`r3 ❯`)** all flow down **one continuous buffer plane** (`26 px` horizontal padding, `16 px` inter-turn vertical rhythm) — **zero 4-sided card boxes around turns, clarifications, or the active text prompt**. **One exception:** the setup of `/solve` is a pinned panel outside the stream (B5), because it is serial entry before a costly step and its state must stay in view. Clicking empty buffer space focuses the tail prompt; `Shift+Enter`, trailing `\`, and multi-line paste grow the prompt seamlessly in-place with a `2 px` left continuation rail.
3. **One visual focal point in the Side Pane at a time:** The Side Pane never stacks KPI tiles, DSL code blocks, multiple charts, and warning banners vertically. Instead, a minimal floating **Lens Segmented Bar** (`Foil` · `Polars` · `Sim` · `Flow` · `Verdict`) selects **one spacious primary view**, accompanied by a single slim bottom **Readout & Scrubber Strip** (`36 px`) where hovering or focusing any metric opens a **Contextual Precision Tooltip** carrying full provenance, equations, and disclosures.
4. **Complementary `Manual Workbench` toggle (`Studio ⇄ Manual Workbench`):** A dedicated segmented switch in the Top Precision Toolbar flips instantaneously between **Studio** (primary conversational/flow loop) and **Manual Workbench** (the 7-area precision CAD/Sweep/Export layout) over the live model.

### B2. Information Architecture

```text
CFD-Workbench Window (Windows x64 / ARM64)
├── Top Precision Toolbar (44 px, single hairline bottom, 3 quiet clusters)
│   ├── Project & Revision Pill ("Wave-920 · r3") [Tooltip: SurfaceHash, FoilDSL 4.3, dirty/saved state] + Undo / Redo (Ctrl+Z / Ctrl+Y)
│   ├── Quiet Proof Summary Indicator ("● All 5 proof gates settled" / "● OpenFOAM out of date · r4") [Tooltip: full P1-P5 gate list]
│   └── Workspace Switch: [ Studio (Primary) | Manual Workbench (7-Area) ] (Ctrl+\) + Settings Gear + Side-Pane Maximize Toggle
│
├── Left Plane: Continuous Multi-Line Terminal Session Stream (zero input boxes, zero card borders)
│   ├── Unified Scrollable Session Buffer (click empty buffer space to focus active tail prompt)
│   │   ├── Monospace Session Header (empty/first-run state — zero welcome card box)
│   │   ├── Past User Prompts & Multi-Command Batches (`rN ❯` prefix, `pre-wrap` + `2 px` multi-line continuation rail)
│   │   ├── Collapsible 1-Line Deterministic Receipts ("▸ Local hydro + 1D beam · L/D 25.4 · V_crit 28.3 kn · 1g flex 1.03%")
│   │   ├── Borderless Left-Rail Inline Decision / Grill Block (`[1]..[3]` selectable via prompt or click; collapses on answer)
│   │   ├── 3-Part Grounded Assessment Narrative (Intent Recap · Qualitative + Quantitative Met vs. Gap · Ranked 1-Click Next Steps)
│   │   └── Live Inline Tail Prompt (`rN ❯` + chromeless auto-growing multi-line editor, `Shift+Enter` / `\` newline, smart `↑`/`↓` shell history, `Tab` `/` completion, quiet inline suggestions)
│   ├── Pinned `/solve` Setup Panel (outside the scrolling buffer; only while a setup is open): preflight line · one question or the review · `Back` · `Close`
│   └── Slim Terminal Keybinding & Buffer Status Strip (26 px hairline: line/char readout + `Enter run · Shift+Enter newline · ↑↓ history · / commands` + quiet `Inspect` & `↵ Run` actions)
│
└── Right Plane: Adaptive Side Pane (graphite #17272c scientific canvas — 1 focal view at a time)
    ├── Floating Top-Left Lens Switcher (with integrated proof dots): [ Foil | Polars | Sim | Flow | Verdict ]
    ├── Floating Top-Right Context Tools (view-specific, max 4 quiet controls + tooltips):
    │   ├── In `Foil`: [Inline Handles] · [2g Flex Curve] + Floating Camera Pill [Iso · Top · Side · Front · Back + Orbit]
    │   ├── In `Polars`: [Chart | Table]
    │   ├── In `Sim`: Status Pill + [Chart | Table] (Live Residual & Cl Stream)
    │   ├── In `Flow`: [Field: Suction Cp / Wall Shear / Wake] · [Slice] · [Diff] · [Table] + Camera Pill [Iso · Top · Side · Front · Back + 3D Orbit] + Direct On-Plane `⇄ Slice η` 3D Drag Handle
    │   └── In `Verdict`: Intent & Qualitative/Quantitative Narrative + Spec-vs-Measured Table + Ranked Next Steps
    └── Slim Bottom Telemetry & Scrubber Strip (36 px)
        ├── Full-Span Section Scrubber `Slice η = −0.96..+0.96` (`[` / `]` step buttons + mm offset, synced to 3D slice handle & inset slider) OR Iteration Progress (in Sim)
        └── 4 Tabular Key Readouts with Unit & Provenance Tooltip Dots (Span/AR · L/D · V_crit · 1g Flex)
```

### B3. User Flows (Happy, Alternate, Refusal, Offline, Cancel & Staleness Paths)

```mermaid
flowchart TD
    start([Launch CFD-Workbench<br/>Studio Default Workspace]) --> keyCheck{BYOK Key &<br/>Eval Gate Ready?}

    keyCheck -->|No Key: Offline Mode| offline[Slash Commands + Inline Handles<br/>+ Manual Workbench + WSL2 OpenFOAM<br/>100% Active · Free-Text AI Disabled]
    offline -->|Configure Key| keyCfg[Settings Popover: DPAPI Key + Eval] --> keyCheck

    keyCheck -->|Ready| intake[Submit Riding + Stiffness Brief<br/>or /seed Command]
    intake --> p1Check{FoilReq 2.0 Valid &<br/>Tensions Resolved?}

    p1Check -->|Tension / Unit Flagged| clarify1[Render Single Inline Clarification<br/>1 Question at a Time · Collapses on Answer]
    clarify1 -->|Answer or Skip+Flag| p1Check
    p1Check -->|Invalid / Banned AI Output| withheld[Inline Withheld Notice + Retry/Manual Edit<br/>Zero Session Corruption]

    p1Check -->|P1 Met| synth[Synthesize FoilDSL 4.3 Candidate rN<br/>Run Fast Hydro + Tier-0/1 Coupled Beam<br/>Focus Side Pane on Foil Lens]

    synth --> refineChoice{Designer Action}
    refineChoice -->|CLI /edit or NL Turn| compileEdit[Compile TypedCadOperation<br/>Validate Geometry & Tip Floors]
    refineChoice -->|Inline Handle or<br/>Toggle Manual Workbench| directEdit[Direct B-Spline / Corner / Station Edit<br/>on Shared AuthoringSession]

    compileEdit -->|Refused: Out of Bounds| refuseEdit[Keep rN Byte-Identical<br/>Offer 1-Click Max-Feasible Repair Chip]
    refuseEdit -->|Accept Repair| compileEdit
    compileEdit -->|Geometry Checked| commitRev[Commit rN+1 · 1-Step Undo<br/>Append 1-Line Receipt in CLI<br/>Mark Existing P3-P5 Out of Date]
    directEdit --> commitRev
    commitRev --> synth

    refineChoice -->|Verify in OpenFOAM /solve| simClarify{Setup draft: every<br/>required answer given?}
    simClarify -->|No| clarify2[One fixed question in the pinned panel, flow B5<br/>purpose · points · load or angle · water · depth] --> simClarify
    simClarify -->|Yes: P3 Compiled & M4 Linted| consentGate{Review: time, finish, disk<br/>Start simulation?}
    consentGate -->|Change an answer| simClarify
    consentGate -->|Close, draft kept| synth
    consentGate -->|Confirmed| liveSolve[Launch WSL2 OpenFOAM v2512<br/>Stream Residuals, Cl/Cd, y+ & In-Situ .vtp]

    liveSolve --> runEvent{Run Outcome}
    runEvent -->|User Clicks Stop Run| cleanCancel[Terminate WSL2 Tree <= 5s<br/>Verify 0 Orphans · Keep Partial Logs] --> synth
    runEvent -->|MeshGate or Convergence Failed| failedGate[Label Run Unconverged / Mesh Refused<br/>Offer Mesh/Domain Adjustment Chip] --> simClarify
    runEvent -->|P4 Met: MeshGate + DR-F2-1| flowStudio[WSL2 Emits <=35 MB FlowArtifactBundle<br/>Auto-Reveal Flow Lens + Grounded Verdict]

    flowStudio --> inspectFlow[Click Suction Peak or Shear Pocket<br/>Tooltip Shows Governing FoilDSL Station<br/>1-Click CLI Refinement Command] --> compileEdit
```

### B4. UX Acceptance Criteria

- **`UX-STU-1` (Zero Nested-Box Clutter):** In default Studio states, the viewport displays **1** visual canvas and **0** card-inside-card containers; completed tool runs collapse to single-line expandable receipts (`≤ 36 px` height).
- **`UX-STU-2` (2-Step Workspace Round-Trip):** Toggling `Studio ⇄ Manual Workbench` requires **1 click** (or keyboard shortcut `Ctrl+\`), preserves active selection and `AuthoringSession` revision `rN`, and reflects any manual edit as a 1-line CLI receipt upon return.
- **`UX-STU-3` (1-Question Serial Focus):** Clarification phases render **at most 1** open question at a time: in the stream for the riding brief, in the pinned panel for the setup of `/solve`. Answered questions collapse immediately to single-line summary rows that can be clicked to revise (marking downstream results **Out of date**).
- **`UX-STU-4` (Tooltip Progressive Disclosure):** Provenance (9-field run lineage), physical assumptions (`h/c < 5`, XFOIL surrogate basis, sizing-only beam caveat), and keyboard shortcuts reside in keyboard-focusable and pointer-hoverable **Contextual Tooltips** + a 1-click **Table View**, keeping primary labels concise and free of `FR-020` internal codes.
- **`UX-STU-5` (2-Click Flow-to-Edit Loop):** Clicking a flow diagnostic hotspot in the `Flow` lens surfaces the governing `FoilDSL` station and stages a valid `/edit` refinement in `≤ 2` clicks.
- **`UX-STU-6` (1-Click Multi-View Presets & Multimodal 3D Perspective Orbit):** Switching between `Iso`, `Top`, `Side`, `Front`, and `Back` camera views requires **1 click** (or keys `1–5` on the focused canvas); free 3D perspective rotation operates smoothly via pointer drag **and** keyboard arrow keys on the focused viewport (`TQ6`, `TQ11`), keeping 3D hotspot pins and the orientation triad aligned.

### B5. The Setup of `/solve` (FR-207)

**Where it lives.** The setup is one pinned panel beside the stream, not an entry in it, so its question and its answers stay in view while the stream scrolls. The panel has a new component of its own. The stream gets one line when the setup opens, one when it starts a run and one when it is discarded. Names in this section are proposals; the build records each string in `DESIGN.md` first. **The visible word is *Suggested*, not *Recommended*:** the copy rule of C5 forbids the second word in the user interface, and the product filters it (`StudioProofAndNarrative.cs:150`, Verified). In this text *recommended* names the idea; punchlist row 20 calls the action *Accept all recommended*.

#### The flow

```mermaid
flowchart TD
    open(["/solve"]) --> has{A draft for this project?}
    has -->|No| read
    has -->|Yes| resume[Open the draft at its first open question<br/>show the answers given]
    resume --> read[Read the line I typed<br/>take each answer it holds]
    read --> pre[Preflight line, not a question<br/>solver · wing · brief]
    pre --> next{First open question}

    next --> q1[Q1 What do you want to learn?]
    next --> q2[Q2 Which points?]
    next --> q3[Q3 Hold your weight, or a fixed angle?]
    next --> q4[Q4 Which water?]
    next --> q5[Q5 How deep?]
    q1 & q2 & q3 & q4 & q5 -->|Answer| chk{Can the engine run it?}
    q1 & q2 & q3 & q4 & q5 -->|Back| prev[Previous question, its answer still selected]
    q1 & q2 & q3 & q4 & q5 -->|Review| review
    q1 & q2 & q3 & q4 & q5 -->|Close| kept([Panel closed, draft kept])
    chk -->|No: reason and nearest limit| next
    chk -->|Yes: store it| next
    prev --> next

    next -->|None open| review[Review: every answer with its source,<br/>time, disk, finish, what a failed point does]
    review -->|Change a row| next
    review -->|Accept all suggested| review
    review --> can{All answered · solver ready ·<br/>no run in progress · review current?}
    can -->|No| why[Start unavailable, with the reason] --> review
    can -->|Yes| start[Start simulation]
    start -->|My act| run([Run starts; the draft becomes the confirmed setup])
```

#### Preflight: one line, not a question

*Solver ready · wing r37 · brief: 95 kg, 10–25 kn, salt 22 °C.*

If the solver is not ready, the reason and one button, *Set up solver*, stand in its place. The questions can still be answered, and the draft is kept.

#### The five questions

A question stays only if its answer changes a setting. Each one names that setting.

| | Question | The setting it changes | Options, first one recommended | Reason shown with the recommendation |
|---|---|---|---|---|
| **Q1** | **What do you want to learn?** | The number of points and which speeds Q2 recommends; whether Q3 recommends a load or an angle; the `intent` text of each point in `SimReq` | *Does it carry me at cruise?* · *Will it cavitate at top speed?* · *Is there margin at low speed?* · *The whole envelope* · *Check exactly what I see in Live GPU* (only when Live GPU was on) · *Something else: I will give the speeds* | "One point at cruise is the shortest run that tells you if the wing carries you." |
| **Q2** | **Which points?** | `scenarios`: 1 to 3 speeds. Each point adds its hours | The speeds that Q1 chose, from the brief · the other speeds of the brief · type 1 to 3 speeds | "17.5 kn is the cruise speed of your brief." |
| **Q3** | **Hold your weight, or a fixed angle?** | `trim` of each point: `hold_load` or `fixed_alpha` | Hold the load of the brief · a fixed angle, for a like-for-like comparison. After *Check exactly what I see in Live GPU* the angle of Live GPU comes first | "At a fixed angle the lift will not equal your weight, so the drag and cavitation numbers are not the ones you ride at." |
| **Q4** | **Which water?** | `water`: density, viscosity and vapour pressure of the case | The water of the brief · the other kind, with a temperature to type | "It is the water you ride in. Warmer water cavitates slightly sooner." |
| **Q5** | **How deep does the wing ride?** | `depth_ref`: the pressure that cavitation is judged against | The depth of the brief, else 45 cm · type a depth · *Unknown* | "Depth sets the pressure that cavitation is judged against. It does not change the solved flow." *Unknown* says: "The run gives no cavitation check at your depth." |

Notes to the table:

- **Speeds of the purposes.** Cruise, top and low are the `cruise_speed`, `top_speed` and `takeoff_speed` of the brief. With a low and a top speed and no cruise speed, cruise is the middle of the two, and the option says so. *The whole envelope* is low, cruise and top. If the brief lacks the speed of a purpose, the option stays, says *your brief has no top speed*, and Q2 then has no recommendation.
- **No value is moved in silence.** A speed of the brief, an angle or a temperature that the run cannot take as it stands is shown with the reason. It is never shifted to the nearest limit and then shown as *from your brief*. A brief speed above 25 kn is on offer with the experiment reason and is not the recommendation.
- **After Q3 holds a load,** the panel keeps today's caveat: the app finds the angle with its lattice method, and the simulation's own lift will differ.
- **After *Will it cavitate at top speed?*** the *Unknown* depth says that the run cannot then answer the question.
- **The council's water.** If the wing was screened in other water than Q4 recommends, Q4 adds one sentence: *The design council screened this wing in salt water at 15 °C. This run uses the water you choose here.* The kind and temperature are read from the stored brief of the screening, never written into the text, so the sentence goes away by itself when the screening uses the water of the brief (FR-199).
- **What is not asked.** Mesh density, because the engine has one level (`StudioOrchestrator.cs:667`, Verified). The processor or graphics-card solver, because only the processor is connected (`StudioSolvePlan.cs:58-59`, Verified). *Run on*, while this computer is the only place a run can go. Each becomes a question when a second choice can really be taken, and gets its row in the option table on the same day.

#### The option table of `/solve`

The columns are defined by rule 3 of the [Setup dialogue rules](#setup-dialogue-rules). *Points* means Q2, *load or angle* Q3, *water* Q4, *depth* Q5.

| Option | Required answers | Default | Rule of the recommendation | Source of the fact | Refusal |
|---|---|---|---|---|---|
| **A run whose points are not given** | purpose, points, load or angle, water, depth | none | *Does it carry me at cruise?* | hours: the one time estimate and its recorded range | no wing open: *Open or seed a foil first* |
| **A run whose points are given in the line** | load or angle (unless given with the points), water, depth | none | purpose is not asked: it would change nothing | as above | more than 3 points: names the limit and offers `/solve sweep` |
| **A sweep** (`/solve sweep` with its speeds and its load or angle) | water, depth | none | as Q4 and Q5 | hours × number of speeds | the sweep's own limits |
| **One point** | one speed | none | the speed of the purpose | brief, or Live GPU | below 6 or above 30 kn: names the range |
| **Two or three points** | that number of speeds | none | *The whole envelope* only | brief | as above |
| **A point above 25 kn** | the person's own `/solve --experiment`, which the panel puts in the command line and does not run | off | never recommended | what the wing run was checked on | without it: *above 25 knots a run is an experiment* |
| **Hold a load** | one load, or one for each point | none | always, except after the Live GPU purpose | brief | the angle found is outside −4° to 10°: names the angle, opens Q2 and Q3 |
| **A fixed angle** | one angle, or one for each point | none | only after the Live GPU purpose | Live GPU, or typed | outside the angles the run accepts: names the range |
| **Salt or fresh water** | kind and temperature | salt, 15 °C, shown as *app default, not in your brief* | the water of the brief if it states one | brief | too warm for a chosen speed: names the limit, opens Q2 |
| **A known depth** | one depth | 45 cm, shown as *app default, not in your brief* | the depth of the brief if it states one | brief | not above 0, or over 10 m |
| **Depth unknown** | none | off | never recommended | none | none |
| **Run on: Azure** (not built) | the rows of the Burst table in the [Azure specification](azure-cloud-burst.md) | this computer | never recommended by itself | that table | that table |

#### Time and finish

- One estimate gives every figure: about 2 h for each point (`SolveTimeEstimate.cs:13`). The question shows its recorded range beside it: *Recorded runs took 1 h 42 min to 2 h 23 min for one point.* The range is a value in the product next to the estimate, and today it is only a comment (`SolveTimeEstimate.cs:7-9`).
- If this computer has completed runs of this wing case, the question adds the last one and its date. If it has none, it says *This computer: not recorded*.
- A finish time is the later of now and the expected end of a run in progress, plus the hours of the points, **rounded up** to the half hour. Up, because *keep the app open until* must not name a time that is too early. A finish on another day names the day.
- The figures are calculated when shown and are not stored. A finish time that moves because the clock moves does not void the review.

#### The review

The review lists every row: the purpose, the points, the load or angle, the water and the depth. Each row has its value, its source (*you typed it*, *you chose it, from your brief*, *you chose it, from Live GPU*, *app default you accepted*) and *Change*. A row that is still open shows the recommended value as **not answered yet**.

- **It can be opened at any question.** *Accept all suggested* answers the open rows that have a recommendation, in one act, with their values in view. It never starts a run. It takes the place of the quick-answer button.
- **Below the rows:** the mesh and its one level; 16 processor cores; the disk need; the total time; *keep the app open until about 19:30*; and these two sentences: *If a point fails, its reason is kept and the next point starts.* *Closing this foil stops the run. Editing the wing stops the points that have not started.*
- **Then *Start simulation*.** It is a separate act. The review is void when an answer, the wing, or a brief value behind an answer changes, and the panel says which one.
- **A held load is solved for its angle before *Start* is available,** so an angle that cannot be held is refused on the review and not after the act.

#### When it does not go well

| Case | What the person sees | What is kept | Way on |
|---|---|---|---|
| **Solver not ready** | The reason and *Set up solver*, above the open question. *Start* unavailable | The whole draft | Set up the solver and return, or go on answering |
| **Brief incomplete** | The question names what is missing (*Your brief has no rider weight*) and has no recommendation for it. Water and depth offer the app default under that name | The answers given | Type the value. The brief is not changed by the answer |
| **A value outside the brief** | *6 kn is below your 10 kn minimum* beside the answer, on the question and on the review | The value as typed | Keep it, or change it |
| **A value the engine refuses** | The reason and the limit, on the question it belongs to | All other answers, and the refused text in the box | Another value |
| **Water refuses an earlier speed** | Q2 opens again with the reason: this speed is too fast for the mesh in this water | The water and all other answers | A lower speed, or *Back* to the water |
| **A point fails during the run** | Which point, the reason, and that the next point has started or that the plan has ended | The results of the other points; the confirmed setup | *Set up this point again*: its values are on offer, none is answered |
| ***Back*** | The previous question with its answer selected | Everything. *Back* changes no answer | A new answer, or forward |
| **The purpose is changed** | Q2 and Q3 open again, because their recommendations changed. The earlier answers stand as options | The water and the depth | Answer Q2 and Q3 |
| **Leave and come back** | *Close* says that the draft is kept. `/solve` opens it at the first open question | The whole draft | Go on, or *Discard this setup* |
| **App restart** | The same as above, after the project is opened | The draft in the saved project. An unsaved draft counts as an unsaved change | Go on |
| **A run already in progress** | The run and its expected end, on the preflight line. *Start* unavailable. Finish times count from that end | The draft and the run | Prepare the setup now; start it when the run has ended |
| **The wing is edited while the draft is open** | The preflight line names the new revision. A complete review becomes void: *the wing changed from r37 to r38* | Every answer: they describe the riding, not the shape | Look at the review again |
| **The brief is edited while the draft is open** | Each answer that came from it reads *your brief now says 18 °C* | The answer that was given | Keep it or take the new one; then the review is current again |
| **Another project is opened** | The panel closes with the project | The draft of the first project, in that project | Open it again |

#### Today's code against this section

Read on `98e7f633`. Each row is **Verified** at the lines given. ST r1b is editing the Studio files, so the build finds the code by name.

| Today | Where |
|---|---|
| The setup asks speed, trim, depth and water in that order. It has no purpose | `StudioOrchestrator.cs:616-628` |
| Hours appear only in the defaults that a complete setup lists. No option holds a figure, and a finish time is first said after the start | `StudioOrchestrator.cs:669-675`; `StudioWorkspaceView.axaml.cs:6273-6316`; `StudioCopy.cs:128-135` |
| The first water option is always salt water at 22 °C. No option reads the brief | `StudioWorkspaceView.axaml.cs:6370-6375` |
| The quick answer *Use brief* takes the water of `WingDesignBrief`, which is always 15 °C | `StudioWorkspaceView.axaml.cs:6138-6146`; `WingBriefCompiler.cs:108` |
| Speeds of the brief are moved into 8 to 25 kn in silence, the load into 25 to 220 kg, the temperature into 5 to 24 °C | `StudioWorkspaceView.axaml.cs:6278`, `6290`, `6319`, `6139` |
| The quick answer fills every open slot at once, before a review | `StudioWorkspaceView.axaml:376`; `StudioWorkspaceView.axaml.cs:3605-3609` |
| A Live GPU hand-off answers nothing already (FR-196). Its values are the quick answer | `StudioWorkspaceView.LiveGpu.cs:1156-1175` |
| The card stands inside the stream | `StudioWorkspaceView.axaml:332-391` |
| Closing the setup drops the draft. A new `/solve` starts again from nothing | `StudioWorkspaceView.axaml.cs:3069-3090`, `1327-1329` |
| Only a complete setup is stored. An incomplete one is lost at a restart | `StudioWorkspaceView.axaml.cs:192`, `3101-3102` |
| The word `y` or `yes` starts the run when the setup is complete. A typed `/solve confirm` starts it with no review on the screen | `StudioWorkspaceView.axaml.cs:3066-3067`, `959-965` |
| A command that is staged goes into the command line whatever it says | `StudioWorkspaceView.axaml.cs:3131` |
| The angle of a held load is found after the confirm | `StudioWorkspaceView.axaml.cs:5384-5385` |
| `/solve` is refused while a run of Studio is in progress | `StudioWorkspaceView.axaml.cs:1306-1307` |

**The console is not changed here.** `/solve` in the console has no panel. It states the water and depth that it assumed, and its `/solve confirm` stays the person's typed act (`StudioSolveConsole.cs:86-92`, `107-114`, Verified).

---

## Setup dialogue rules

*One text for every setup dialogue of the product: `/solve`, and the two Azure skills (Burst to Azure, Host in Azure) when they exist. Another specification cites this section by its heading and does not repeat it. Source: Ruling 401, part D5. Owner: UX Researcher.*

The person who owns this product, 2026-12-29: *"in both azure cases there should be - a skill for use in the AI chat - grilling for the setup for what parameters are required for any choces"*.

**Words used here.** The **dialogue** is the fixed set of questions. An **option** is something the person can choose. The **draft** is the stored set of answers. A **consent view** is the screen on which the person approves a step that starts a run, creates something or costs money; the review of `/solve` is one. The **assistant** is the part that talks to a language model. To **stage** is to propose a command or an answer without running it.

**One engine, one text.** The questions, their order, the recommendations and the refusals are fixed text and fixed rules in the product. No model writes, orders or words them. A dialogue differs from another only by its option table.

1. **One question at a time.** One question is open. It has *Back*, a recommended answer and the reason for it. If the product has no ground for a recommendation, it says what is missing and recommends nothing. A question can always be answered with a value that is not listed.

2. **The measured fact stands beside the choice.** Each recommendation shows the fact it rests on, with the source and the time of that fact: a price, a free quota, a finish time from recorded runs, a cost when idle. A fact that was not measured or cannot be read reads *Not recorded*. It is never replaced by a guess. No number in a question, an option, a reason or a consent view comes from a model.

3. **A question is asked only when a chosen option needs its answer.** Each dialogue has one option table, with these columns:

   | Column | What it holds |
   |---|---|
   | **Option** | What the person can choose, in the words of the product |
   | **Required answers** | The answers that must exist before this option can reach a consent view. No other question is asked for it |
   | **Default** | The value the product offers when the person's own data has none, and the name it is shown under. *None* where the product must not offer one |
   | **Rule of the recommendation** | The fixed rule that makes this option, or its value, the recommended one. *Never* is a rule |
   | **Source of the fact** | Where the fact of rule 2 is read |
   | **Refusal** | When the option cannot be taken, and what the person is told |

   A question without a row is a defect, and so is a row that needs an answer no question asks. The table of `/solve` is in B5. The tables of the two Azure dialogues are in the [Azure specification](azure-cloud-burst.md).

4. **Answers given in one line are taken.** The words that the person types to open or continue the dialogue are read first. Each answer that they hold is taken, and only the missing ones are asked. A word that can mean two things is asked about and not guessed.

5. **An answer is stored once.** It is not asked again. The person can open it again by its name, and that opens only the questions whose recommendation or validity depended on it. An answer exists **only by an act of the person in the dialogue**: a choice, a typed value, words in the line of rule 4, or the one act that accepts every recommendation in view. A value that comes from another part of the product (the brief, Live GPU, an earlier run) is an answer *on offer*, with its source, until that act.
   - **For `/solve`** the draft is one record in the Studio part of the project, at most one for each project. It holds, for each answer, the value, how it was given and where the value came from (for the brief: the id of its version), and the revision of the wing. It holds no option, no recommendation, no time and no brief value that the person has not accepted. So it is not a second copy of the brief: the brief says what the person rides, and the draft says what this run was told to solve. When the run starts, the draft becomes the confirmed `SimReq` version, which exists today, and is removed.
   - **An answer that names an account or a place in Azure is not stored in the project,** because a project file can be given to someone else. It stays on this computer. The Azure specification says where.

6. **The questions create nothing.** To answer, go back, close or open again starts no run, creates no resource and costs nothing. The dialogue reads from Azure only after sign-in, and sign-in is a step of the person.

7. **Each step that starts, creates or bills is a consent view.** The product builds it from the stored answers and the facts it has read, and from nothing else. A changed answer or a changed fact behind it makes it void.
   - **The confirming act** is a click or a key press of the person on the consent view, or a command that carries the approval, typed by the person as one line while the current consent view is on the screen. If the view is not there or is void, that command opens it and starts nothing. A bare word such as `yes` is not an approval. A command that both changes an answer and carries the approval changes the answer, shows the new view and starts nothing.
   - **What never performs it:** a reply of a model, a staged command, a command in a pasted list or in a file, a text of a file or a log.
   - **A staged command that carries an approval is refused.** It is not put in the command line. For `/solve` these are `confirm`, `resume`, and any later command that starts a run. (`/solve resume`, typed by the person, goes on with a sweep that was already approved and is unchanged, so it needs no second view. An Azure dialogue does not inherit this exception.)
   - **A staged answer is taken only if the person's own words hold it.** The product checks this without a model: each number with its unit, and each choice by its word, must stand in the words that the person typed in that message. If one does not, its question stays open.

8. **No answer reaches a model provider.** No answer given in the dialogue and no value read from Azure enters a request to a model provider, neither in the draft, nor as earlier turns, nor as context. The assistant is told which questions are open, by name, and nothing more. What the person types to the assistant is sent as any chat text is, and the card says so in one line: *What you type to the assistant goes to your model provider. Answers in this card do not.* Text typed in the card, or in the command line while a question is open, goes to the dialogue and not to a model.
   - **The end of the rule.** A finished run has results, and its speed, angle, water and depth are part of them. The assistant may be asked to explain a result, through the preview and *Send* that every such request has today.

9. **Azure inside `/solve`.** When *Run on* is set to Azure in a `/solve` setup, the Burst dialogue opens at its first open question. When it ends or is left, the person is back in the `/solve` draft, with nothing lost. A question that both dialogues need is asked once.

### What holds before Azure is built

Azure is not built. A build of the `/solve` setup must not wait for it.

| Rule | For `/solve` alone |
|---|---|
| 1, 3, 4 | Whole |
| 2 | Finish time and disk need. Price, free quota and idle cost have no use yet |
| 5 | Whole for `/solve`. The line on Azure answers waits |
| 6 | *Create nothing, start nothing* holds. The part on sign-in waits |
| 7 | Whole. The one consent view is the review |
| 8 | Whole for the answers. The part on values read from Azure waits |
| 9 | Waits. *Run on* is not shown while this computer is the only choice |

---

## Part C — UI Specification

*How it looks and feels — specified to `U1–U20`, `TQ1–TQ12`, `DX1–DX25`, and `DESIGN.md` (gated behind Part B). Owner: UX & Accessibility.*

### C1. Auto-Selected UI Archetype Signature & Triggered Standards

- **Triggered Standards Union (`triggered-standards.md`):**
  - **UI-T1 (`technical-ui-design.md`, TQ1–TQ12):** **FIRES** — expert quantitative CAD, hydroelastic beam sizing, and 3D CFD scalar/vector fields.
  - **UI-T2 (`ui-visual-assets.md`):** **EXCLUDED** — zero AI-generated raster/video marketing imagery.
  - **UI-T3 (`ui-interaction-design.md` U13–U15, HAX + Shape-of-AI):** **FIRES** — fronts a BYOK reasoning model for spec decomposition, edit planning, and grounded verdict synthesis.
  - **UI-T4 (`native-client-ui-design`):** **FIRES** — ships as a native Windows x64 / ARM64 Avalonia desktop client (`win-x64`, `win-arm64`; HTML mockup is direction evidence; native UIA/DPI/windowing proof pack required at `/implement`).
- **Auto-Selected UI Archetype & JTBD Rationale:**
  - *Why chosen from the JTBD:* The designer's workflow alternates between **serial intent/command entry** (best served by a clean streaming CLI/notebook thread, **`G3 · Computational Notebook` / `D1`**) and **parallel spatial/quantitative inspection** of one authoritative 3D wing and its flow fields (best served by a single dominant viewport side pane, **`G1 · Parametric Modeling Workbench` + `G2 · Scientific Visualization Pipeline`**, driven at **`B1 · Keyboard-Velocity`** speed). Combining a borderless `G3` left CLI plane with a single-focus `G1/G2` right viewport plane eliminates multi-panel dashboard clutter while keeping direct manipulation and precision commands unified.
  - **Archetype Signature:**
    `IndustrialCliStudio { Type:Authoring+Configurator+DSS; Arch:ReactiveDAG+SpatialBounded; Layout:CliStreamWithSideViewport; Density:ComfortableStream+CompactInspector; Nav:TopPrecisionToolbar+CommandBar+WorkspaceToggle; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer+SpatialGestures; Color:DarkAdaptive; Type:Utilitarian+MonospaceTechnical; Depth:FlatPlanes+Diegetic3D; Sync:LocalFirst+StreamingTelemetry; Persistence:LocalDevice; Feedback:OptimisticPreview+ConfirmedGate; Motion:Micro; Pacing:UserDriven; Transition:HardCut; A11y:WCAG_2.2_AA+ReducedMotion; x-platform:"windows"; x-framework:"avalonia"; }`

### C2. Token System, Spatial Economy & Typography (`DESIGN.md` Authority)

All colours, type scales, radii, and focus rings resolve strictly from root [`DESIGN.md`](../../DESIGN.md) (`0` new theme brushes, `0` off-token hexes):
- **Three-Plane Palette Restraint (`DX14`):**
  - Chrome & CLI Stream: `{colors.dark-canvas}` (`#172326`) / `{colors.canvas}` (`#f0f2f1` Light) / `{colors.contrast-bg}` (`#000000` HC).
  - Elevated Toolbar / Popover / Tooltip: `{colors.dark-surface}` (`#1e2d31`) / `{colors.surface}` (`#fbfcfb` Light) with `1 px` `{colors.dark-line}` / `{colors.hairline}`.
  - Scientific Side-Pane Viewport: invariant `{colors.viewport}` (`#17272c`, `#000000` in HC) so `Cp` (`vik`), velocity/shear (`batlow`/`cividis`), and foil silhouettes (`#85c9c4` / `#c4e7df`) maintain identical perceptual contrast across Light and Dark modes.
  - Single Functional Accent: `{colors.dark-primary}` (`#88d8c6`) / `{colors.primary}` (`#006c67` Light) / `{colors.contrast-primary}` (`#ffee58` HC) reserved **exclusively** for the primary action, active lens indicator, and focus ring (`{colors.focus-ring-viewport}` `#66ddc8` on graphite).
- **Spacing-as-Grouping Rule (`DX13`):**
  - Within-turn spacing `6 px`; between-turn spacing `20 px`; stream outer horizontal inset `24 px`.
  - Borders are forbidden around ordinary stream turns and bottom readout metrics; separation uses whitespace and at most one `1 px` structural hairline between major panes.
- **Typography (`DX12`, `TQ2`):**
  - Prose & labels: `{typography.body}` (`14 px / 1.5 system-ui`) and `{typography.label}` (`13 px / 500`).
  - Commands, receipts, & quantities: `{typography.numeric}` (`13 px ui-monospace`, `font-variant-numeric: tabular-nums lining-nums`), right-aligned in tables with fixed decimal precision (`mm` `0.1`, `cm²` `0.1`, `AR` `0.01`, `kn` `0.1`, `Cp`/`σ` `0.001` or `0.01` consistent per column, `%` `0.01`).

### C3. Complete Surface & Component State Matrix (`U9`, `DX9`, `UI-T3`)

| State ID | Trigger / Scenario | CLI Stream Plane | Side Viewport Plane | Recovery / Next Action |
|---|---|---|---|---|
| **`empty`** | New project / launch | Quiet welcome prompt + 3 clickable starter briefs + `/seed` hint | Clean wireframe silhouette + single prompt hint | Click starter brief, type prompt, or `/seed` |
| **`clarifying`** | Ambiguity or stiffness/cavitation tension | 1 focused inline question block (`2–3` options, 1 `Suggested default`) | Live spec summary + highlighted tension gauge | Select option, type custom value, or `Skip & mark assumed` |
| **`candidate`** | `P2` geometry & local physics ready | Collapsed 1-line solver receipt + plain-English trade-off note | Interactive 3D/2D `Foil` lens (or `Polars` lens) + bottom 4-metric strip | Type `/edit`, drag inline handle, toggle `Manual Workbench`, or `Verify in OpenFOAM` |
| **`sim-confirm`** | Every required answer given, `SimReq 1.0` compiled (`P3`) | Pinned setup panel on its review: 1–3 points, total time, finish time, disk (B5) | `Sim` lens showing domain box, mesh target, and operating points | `Start simulation`, `Change` on a row, or `Close` (draft kept) |
| **`streaming`** | WSL2 OpenFOAM running | Live 1-line updatable progress ticker + `Stop Run` button | `Sim` lens streaming residual log curves, `Cl` settling band, `y+` bar, & in-situ `Cp` preview (`Live — in progress`) | `Stop Run` (clean cancel `≤ 5 s`) or wait for gate |
| **`flow-ready`** | `P4` & `P5` met | Concise grounded verdict + 2 clickable refinement commands | `Flow` lens (`Suction & Cavitation`, `Shear τ_w`, `Wake & Vortex`, `Compare`) + `η` slice scrubber + clickable flow hotspot tooltip | Click hotspot → stage `/edit`, switch to `Verdict`/`Table View`, or `Open in ParaView` |
| **`offline`** | No BYOK key configured (`AI-01`) | Calm 1-line offline indicator when free-text entered; slash commands work normally | 100% active (`Foil`, `Polars`, `Sim`, `Flow`, `Manual Workbench` unaffected) | `Configure API key` or continue with `/commands` & direct CAD |
| **`refused-or-withheld`** | Infeasible geometry bound OR ungrounded AI output | Specific human-readable reason + 1-click feasible repair (`Use 42.4 mm`) or `Retry` | Prior valid revision `rN` remains untouched and rendered | Click feasible repair, `Retry`, or edit manually |
| **`overflow`** | 65-char project title, 18+ turns, `Re = 1,482,910`, `1024 × 700` window | Internal stream scroll, ellipsis + full-title tooltip, zero horizontal scroll | Responsive viewport scaling, tabular readout stability (`0 px` overflow) | Resize splitter or collapse CLI stream |

### C4. Contextual Tooltip & Toolbar Architecture

- **Precision Toolbars:** Top toolbar (`44 px`) and floating viewport lens/camera bars (`32–40 px`) use concise text/icon controls (`min-height: 26–32 px`, dense floor `24 px` met by size) with **zero permanent sub-banners**.
- **Contextual Tooltips (`role="tooltip"`, triggered on both `:hover` and `:focus-visible`, dismissed on `Escape` without losing focus):**
  - **Metric Readout Tooltips:** Show governing formula/source, uncertainty/model boundary (e.g., *"1D coupled composite beam sizing (`UD 135 GPa`, `+10°` washout); sizing estimate only — not structural sign-off"*, or *"Deep-water panel/VLM estimate; depth-to-chord `3.88 < 5`, free-surface wave effects unmodelled"*).
  - **Stage Dot Tooltips:** Show gate checklist (`Design spec · Geometry · Experiment · Convergence · Verdict`) and exact reason if `Out of date`.
  - **3D Flow Hotspot Tooltips:** On pointer hover/click or keyboard station step (`[` / `]`) over the wing in `Flow` mode, display `(η, x/c)`, `Cp`, local `V_crit (kn)`, `Cf,x`, governing `FoilDSL` section/corner value, and a 1-click **`Stage refinement`** action.

### C5. Technical Visualization & AI-Surface Rules (`TQ1–TQ12`, `U13–U15`, `FR-020`)

1. **Colormaps (`TQ3`, `KB 11`):** `Cp` and `Cf,x` use Crameri **`vik`** diverging centered strictly at **`0`**; speed `|V|/V∞`, `|τ_w|`, and `k` use Crameri **`batlow`** or **`cividis`** sequential; `y+` uses 5 labelled discrete bands (`<1`, `1–5`, `5–30`, `30–300`, `>300`). Rainbow/`jet`/`Turbo` are forbidden. Every scalar view carries a unit-bearing colorbar, isolines (`ΔCp = 0.2`), and a 1-click **Table View** (`TQ11`).
2. **Honest Flow Semantics (`KB 11`):** Wall separation is rendered exclusively from **`τ_w`** skin-friction topology (`Cf,x < 0`), never from `Q`-criterion (`Q` is labelled *"Tip & wake vortex core"*). Steady-RANS streamline motion uses subtle subtle pulses explicitly captioned *"Steady mean flow — not transient motion"*, and freezes instantly under `prefers-reduced-motion` (`U10`, `DX19`).
3. **HAX & Shape-of-AI (`U13–U15`):**
   - *Wayfinders:* 3 starter briefs on empty state + max 3 contextual command suggestions above the input.
   - *Tuners:* Slash-command popover (`/`) + compiled-command echo under natural-language turns so users learn deterministic syntax naturally.
   - *Governors:* Preview outgoing prompt modal (redacted UTF-8 byte count & SHA-256), explicit **Start simulation** gate, 1-click **Stop Run**, and 1-step `Ctrl+Z` Undo across CLI and CAD.
   - *Trust Builders:* Provenance tooltips, side-by-side Local vs. OpenFOAM discrepancy `δ` (never averaged), and withheld-output guardrail when a model invents an ungrounded numeral.
4. **In-Voice Copy Rules (`DX21`, `LAB-01`, `FR-020`):**
   - Zero superlatives (`optimized`, `best`, `recommended`, `validated`, `certified`, `cavitation-free`, `ventilation-safe`, unqualified `converged`).
   - Zero internal requirement IDs (`AI-04`, `COMMIT-05`, `DR-F2-1`, `TQ9`) or internal jargon (`Grill-Me`, `Accepted source bytes`) anywhere in user-visible strings.

---

## Part D — Adversarial Gate Record & Residual Risks

Bottom-up Stage-4 adversarial review across all triggered lenses:

| Lens (Adversary Mode) | Layer Attacked | Challenge & Resolution Applied in Spec | Verdict |
|---|---|---|---|
| **Data & Persistence Architect** | Part A (§A5) | *Challenge:* Consolidating Notebook + Guided Assistant must not introduce a second geometry AST or break `.cfdw.json` compatibility. *Resolution:* `AuthoringRevision` remains sole geometric authority; `StudioSession` references revisions and runs strictly by immutable `SurfaceHash`/`RunId` under optional `Envelope.studio?` expand-migrate. | **PASS** |
| **Test Architect** | Part A (§A7–A8) | *Challenge:* Every user story needs a concrete failing input and measurable threshold. *Resolution:* `STU-01..08` specify exact ms/MB/fps/ tolerance bounds (`≤ 200 ms`, `≤ 35 MB`, `≥ 30 fps`, `1.5%` Moth beam fixture, `0` orphan PIDs) and explicit refusal/withheld error cases. | **PASS** |
| **The Simplifier** | Part A–C | *Challenge:* Prevent three competing AI UIs and delete dashboard card clutter. *Resolution:* Retires standalone Notebook & Area 2 AI Sidebar UIs; collapses completed tool turns to 1-line receipts; enforces 1 focal canvas in the side pane and 0 nested cards (`net: -2 duplicate AI surfaces`). | **PASS** |
| **Hydrodynamicist & CFD Verification** | Part A/C | *Challenge:* Guard against ParaView-free shortcuts mislabeling `Q` as separation, hiding `h/c < 5` free-surface limits, or calling live iterations converged. *Resolution:* OpenFOAM `wallShearStress` drives `τ_w` separation; `Live — in progress` stays locked until `MeshGate` + 3-part convergence pass; `h/c` & `Fr_h` surface automatically. | **PASS** |
| **Structures & Materials & Comp. Geometry** | Part A | *Challenge:* Prevent `stiffness` from reading as safety sign-off or `SimReq`/CLI edits from drifting off `FoilDSL 4.3`. *Resolution:* Mandatory `sizing-only-not-structural-signoff` grammar & tooltip boundary; shared `AuthoringSession` transaction path. | **PASS** |
| **Security & Identity Architect** | Part A (§A8–A9) | *Challenge:* In-situ WSL2 file streaming and `SimReq` compilation must not weaken `ADR-0014` isolation. *Resolution:* Zero LLM-emitted dicts; M4 lint + `env -i` + `allowSystemOperations 0` + symlink checks + `READER-SHARE` read-only tailing preserved. | **PASS** |
| **UX Researcher / IA** | Part B | *Challenge:* Ensure `Manual Workbench` toggle and serial clarification never trap or disorient the user. *Resolution:* 1-click round-trip toggle preserves selection/revision; 1 active question max with collapsible revisitable history; all unhappy paths (offline, refused, withheld, stop-run) mapped in §B3. | **PASS** |
| **UX & Accessibility** | Part C | *Challenge:* Sparse UI must not hide critical accessibility or quantitative cues inside hover-only tooltips. *Resolution:* Every tooltip triggers on keyboard `:focus-visible` as well as `:hover` (`Escape` dismisses), every scalar view pairs `vik`/`batlow` with isolines + 1-click **Table View**, and all tokens meet WCAG 2.2 AA across Dark, Light, and High-Contrast. *(Native Avalonia UIA/DPI runtime proof remains flagged for `/implement` per `DX9a`.)* | **PASS (Spec)** |

**Revision 2026-12-29 (US-9, A10, B5, Setup dialogue rules).** The verdicts above are of 2026-12-12 and do not cover it. The author clears none.

| Lens | Reads | Verdict |
|---|---|---|
| Test Architect | Each criterion AC-9.1 to AC-9.25 can fail; the changed lines agree with the rest | Pending |
| UX Researcher / IA | US-9, B5, A10 and the rules | Pending |
| AI Systems · Privacy · Security & Identity | The Setup dialogue rules: 2, 4, 7, 8 · 5, 8 · 6, 7 | Pending |

### Residual Risks & Flagged Items for `/design-slice` and `/implement`

1. **Native GPU Viewport Spike (`Silk.NET` inside Avalonia on `win-arm64` & `win-x64`, `Inferred`):** Run a bounded 1-day native frame-time & resize/DPI probe rendering 300k wing triangles + 200 illuminated RK4 streamlines + isolines inside Avalonia before freezing the shader buffer layout in `/design-slice`.
2. **OpenFOAM v2512 In-Situ Write Overhead (`Inferred`):** Settled 2026-12-14: the wing run writes its surfaces every 500 iterations, with its own checkpoints, so a flow picture adds no write of its own. Another interval is refused at confirm.
3. **Native UI Proof Pack (`UI-T4` / `DX9a`, `Flagged` until `/implement`):** HTML mockup clears visual direction, contrast tokens, state completeness, and information economy; Windows UI Automation (`UIA`), `PerMonitorV2` mixed-DPI, and `DockControl` workspace-switch focus restoration must be verified in `CfdWorkbench.Desktop.Tests` during `/implement`.
4. **Setup draft in the project (`Inferred`, US-9):** the draft is an added optional part of the Studio record in `.cfdw.json`, so an older file opens unchanged. That the save prompt covers a draft on its own is not observed; AC-9.15 decides it.
5. **Time range (`Flagged`, US-9):** the recorded range of 1 h 42 min to 2 h 23 min comes from the project's proof runs. It is not known for another computer, so the panel says *This computer: not recorded* until a run has completed there.
