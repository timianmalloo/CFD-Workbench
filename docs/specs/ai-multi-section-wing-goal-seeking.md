---
id: spec-ai-multi-section-wing-goal-seeking
title: "Spec: Hybrid Knowledge-Grounded Multi-Section 3D Wing Strategy and CLI Goal-Seeking"
type: spec
status: draft
owner: "@neon-foil-coord"
phase: specification — /specify (Parts A, B, C; Option C Hybrid)
tags: [spec, hydrofoil, multi-section, optimization, ai-workflows, cli, studio, goal-seeking, foildsl, knowledge-corpus]
links:
  - { to: proposal-ai-multi-section-wing-goal-seeking, rel: refines }
  - { to: proof-gpu-wing-goal-seeking-decisions, rel: depends-on }
  - { to: proof-gpu-wing-goal-seeking-seams, rel: documents }
  - { to: kb-hydrofoil-3d-wing-optimization, rel: depends-on }
  - { to: kb-hydrofoil-3d-wing-principles, rel: depends-on }
  - { to: kb-hydrofoil-3d-wing-sources, rel: depends-on }
  - { to: spec-cli-centric-cfd-studio, rel: refines }
  - { to: spec-foildsl, rel: depends-on }
  - { to: spec-cfd-workbench-v1, rel: refines }
  - { to: design-language, rel: depends-on }
  - { to: coordination-second-machine-gpu, rel: depends-on }
review-by: "2027-06-17"
summary: >-
  Three-layer product specification (Part A Functional + Conceptual Domain Model + LOA Archetype,
  Part B Composable CLI/Studio UX Flows and IA, Part C IndustrialCliStudio UI Surface & Technical
  UI Criteria behind the ARM64 Studio seam) for Option C: hybrid knowledge-grounded multi-section
  3D hydrofoil strategy synthesis and deterministic multi-fidelity CLI goal-seeking on Windows x64 and ARM64.
---

# Spec: Hybrid Knowledge-Grounded Multi-Section 3D Wing Strategy & CLI Goal-Seeking

- **Status:** Draft (governed by local `x64-gpu` Owner rulings [`D-W1`–`D-W6`](../proof/gpu-wing-goal-seeking/decisions.md); Option C Hybrid selected by operator)
- **Tier (cost-of-error):** T2 (introduces `WingStrategyAndGoalSeeking` domain context, adds 3 clean-room `cfdw-cst/1` archetypes, deterministic multi-section `FoilDSL 4.3` seeding, multi-`Ncrit` Tier-1 screening + Tier-2 multi-fidelity Pareto goal-seeking, and `cfd-workbench wing` CLI commands)
- **Targets:** Windows x64 (`win-x64`) and Windows ARM64 (`win-arm64`), C#/.NET 10, 100% offline-capable deterministic baseline with optional `AssistantService`-gated BYOK enrichment ([ADR-0003](../adr/0003-application-stack.md))
- **Authors / Review Cast:** Product Strategist · Domain Researcher · Data & Persistence Architect · UX Researcher / IA · UX & Accessibility · Security & Identity Architect · Hydrofoil Hydrodynamicist · Carbon (`@carbon-foil-owner`, Adversary Gate) · 2026-12-17
- **Companion HTML view:** [ai-multi-section-wing-goal-seeking.html](ai-multi-section-wing-goal-seeking.html)
- **Local Owner Rulings & Cross-Machine Seams:** [`D-W1`–`D-W6`](../proof/gpu-wing-goal-seeking/decisions.md) · [`SEAM-WING-01..02`](../proof/gpu-wing-goal-seeking/seams.md)
- **Reserved ID Ranges (`second-machine-gpu.md` + `D-W6`):** `FR-145..159`, `COPY-1450..1499`, defect classes `GPU-WING-*`

---

## Stage 0 Grounding & Reconciliation with Existing Specifications

Graph traversal (1–2 hops from `proposal-ai-multi-section-wing-goal-seeking` → `kb-hydrofoil-3d-wing-optimization`, `kb-hydrofoil-3d-wing-principles`, `kb-hydrofoil-3d-wing-sources`, `spec-cli-centric-cfd-studio`, `spec-foildsl`, `spec-cfd-workbench-v1`, `design-language`, `coordination-second-machine-gpu`) plus direct inspection of `src/` on `origin/main` (`9d6147be`):

| Existing Artifact / Verified Codebase State | Reconciliation in This Specification |
|---|---|
| **`NeuralFoilPolarSource.cs` (Ruling 334, verified `9d6147be`)** | Verified admitted range `ReynoldsMin = 50_000`, `ReynoldsMax = 1_000_000`, `AlphaMinDeg = -6`, `AlphaMaxDeg = +6`, `NcritMin = 2`, `NcritMax = 9`, `MaxCstResidual = 0.00065`, `LowConfidenceBelow = 0.5`. Ruling 334 already lowered the floor to `5×10⁴`; the `1×10⁶` ceiling stays enforced fail-closed (`StripCoupler` → `OPT-SECTION-DRAG-MISSING`). |
| **`SectionMaxLift.cs` (`FR-092`, verified `9d6147be`)** | Only NACA 0012 carries a sourced experimental `c_l,max` table today; other sections emit `OPT-STALL-UNSOURCED`. Tier-1 uses `NeuralFoil` `CL(α = +6°)` / `analysis_confidence` screening while preserving `OPT-STALL-UNSOURCED` honesty when no experimental `c_l,max` table exists (`AI-03`, `IO6`). |
| **`RecipeSeeder.cs` & `FoilSource.cs` (`spec-foildsl`)** | `FoilSource.cs:1699–1756` already parses multi-station `sections { at root profile "..." at 55% profile "..." at tip profile "..." }` and 10-CV degree-3 `dihedral`, `twist`, `thickness` channels (`FoilDSL 4.3`). `MultiSectionRecipeSeeder` extends seeding to 3 authored stations (`root`/`55%`/`tip`, optional 4-station override), arch curves (`flat`/`anhedral`/`dihedral`/`gull`), spanwise `t/c`, and elliptical/bell planforms compiling into **one `FoilDSL 4.3` authority** (`ADR-0002`, `ADR-0010`). |
| **`CatalogGenerators.cs` & `CatalogData/catalog.tsv` (`COMMIT-02`)** | Ships 86 entries (`77+` `Gen` including 9 `cfdw-cst/1`). We add 3 **clean-room synthesized** `cfdw-cst/1` `Gen` entries (`cfdw-speed-082`, `cfdw-glide-root-115`, `cfdw-tip-ramp-084`) using pure managed IEEE-754 arithmetic (zero C-runtime trig/log, Ruling 156; zero `CstFit` on unlicensed `LINK`/UIUC `.dat` files). |
| **`OptimizationEngine.cs` & `StiffnessSizingEngine.cs` (`ADR-0017`)** | `OptimizationEngine` normalizes per-run objective drag to *each starting wing's own baseline* (`D(x)/D(x0) = 1.0`), which cannot rank distinct archetypes against each other. Cross-archetype Pareto dominance therefore compares **absolute physical drag `DragN` (weighted across speeds + optional `ΔD_trim`)**. `StiffnessSizingEngine.Evaluate` (`0.09 ms`, `Core.Studio`) provides the real Tier-0/1 structural bending/deflection constraint when `--unfreeze-thickness` is enabled (`D-W2`). |
| **`AssistantService.cs`, `PromptRedactor.cs`, `Lab01CopyLint`, `UserFile.cs`** | Optional BYOK strategist calls route strictly through `AssistantService` (`PreparePreviewAsync` → explicit `PayloadSha256` consent → `ExecuteAsync`, `PromptRedactor` `<<<CFDW_QUOTED_DATA` fencing, `32 KiB` cap, `AI-06` eval gate, `StrictJsonOptions` `MaxDepth = 16`, `ForbiddenGeometryOrPhysicsFields`, `AI-03` numeral check, `Lab01CopyLint.CheckText`). CLI file reads use `UserFile.OpenRead` (`FileShare.Read \| FileShare.Delete`). |
| **`spec-cli-centric-cfd-studio` & `second-machine-gpu.md` (`D-W6`)** | `src/CfdWorkbench.Desktop/Studio/**` and `StudioWorkspaceView*` remain fenced for `arm64` Wave 2 (`SEAM-WING-01`). Core + Analysis + `cfd-workbench wing` CLI ship now; Part C Studio visual integration binds cleanly once `arm64` opens `SEAM-WING-01`. |

---

## Part A — Functional Specification

*What the product must do and why. Owners: Product Strategist, Data & Persistence Architect, Domain Researcher, Hydrofoil Hydrodynamicist.*

### A1. Problem (Solution-Independent)

When a hydrofoil designer specifies an application brief (rider + kit load, discipline, speed band, operating depth, span/area constraints, structural priority, and handling feel), starting from a single uniform airfoil section and generic scalar arch/twist systematically limits 3D wing performance:
1. **Spanwise hydrodynamic mismatch:** The root operates at high local Reynolds number (`Re_root`) and carries maximum bending moment plus mast-junction interference (`33–35% c` bolt/spar zone), mid-span governs cruise `L/D` and cavitation bucket width, and the narrow tip operates at `2×–4×` lower `Re_tip` where laminar separation bubbles (`LSB`) and abrupt stall dominate.
2. **Coupled 3D outline, arch, sweep, and washout trade-offs:** Adjusting aspect ratio, taper, bell vs. elliptical spanload, anhedral vs. gull arch, or washout simultaneously shifts takeoff stall onset, high-speed negative tip lift / pressure-side cavitation (`K3D-TWIST-02`), `25°`-bank tip submergence, roll damping, and root bending moment.
3. **Ungrounded chat vs. unconstrained search:** Freeform LLM edits hallucinate coupled 3D trade-offs (`KB 10 Finding 8`), while unconstrained black-box search over 30–50 mixed discrete/continuous variables suffers combinatorial blow-up and exploits low-order VLM loopholes (`Martins & Ning`, `Drela 1998`, `Garg 2017`).

### A2. Personas & Jobs-to-be-Done

- **Primary Persona — Solo Hydrofoil Designer / Composite Builder (`Verified` target, `spec-cfd-workbench-v1` §A1):** Understands foiling disciplines (downwind glide, surf/carve, wingfoil freeride, light-wind pump, race/speed), inspects physical quantities (`CL`, `CD`, `DragN`, `Re(η)`, `−Cp_min` vs. `σ`, `Cm0`, `EI`, deflection), and wants fast, rule-cited, multi-section 3D wing candidates grounded in real local physics before committing hours to 3D RANS solves.
- **Secondary Mode — Offline / Air-Gapped Engineer (`AI-01`):** Runs CFD-Workbench with no BYOK API key (or with network disabled by default on the CLI) and expects full deterministic multi-section synthesis, goal-seeking, and rule explanations from composable CLI commands.
- **Core Job-to-be-Done:** *"Given my riding envelope, load, discipline, and handling priorities, synthesize 2–4 distinct, rule-cited multi-section 3D wing hypotheses (root/mid/tip sections, outline, arch, sweep, twist), screen and tune them deterministically through multi-fidelity local physics with exploitation guards, inspect every trade-off with honest provenance, and export/promote the chosen `FoilDSL 4.3` candidate for 3D CFD verification."*

### A3. Core Worked Scenario (Verified ITTC 15 °C Seawater Arithmetic — Inside Admitted `Re` Envelope)

Pinned **ITTC 7.5-02-01-03 Rev 03** 15 °C seawater (`ρ = 1026.0210 kg/m³`, `ν = 1.1892 × 10⁻⁶ m²/s`, `p_v = 1,670.9 Pa`, `p_atm = 101,325 Pa`, `g = 9.80665 m/s²`, `1 kn = 0.514444 m/s`):
- **Primary Worked Brief (`Downwind Glide` — admitted polar envelope):** Total load `W = 1,050 N` (`90 kg` rider + `17.07 kg` board/foil kit via `--load-n 1050` or `--mass-kg 90 --kit-kg 17.07`), reference depth `h_ref = 0.45 m` (`Δp = 104,182 Pa`), speeds `--speeds-kn 9.5,14.0,19.5`:
  - `Takeoff 9.5 kn` (`4.887 m/s`): `q = 12,253 Pa`, `σ = 8.50`, `CL_req = 0.808`
  - `Cruise 14.0 kn` (`7.202 m/s`): `q = 26,611 Pa`, `σ = 3.91`, `CL_req = 0.372`
  - `Fast 19.5 kn` (`10.032 m/s`): `q = 51,625 Pa`, `σ = 2.02`, `CL_req = 0.192`
  - Planform targets: `b_max = 1.10 m`, `S_target = 0.106 m²` (`AR ≈ 11.4`, `c_root ≈ 0.114 m` at `λ = 0.35` → `Re_root(19.5 kn) ≈ 9.62 × 10⁵ <= 1.0 × 10⁶` and `Re_tip(9.5 kn) ≈ 1.64 × 10⁵ >= 5.0 × 10⁴` — **100% inside the admitted `NeuralFoil` `Re` bracket `[5×10⁴, 1×10⁶]`**). Optional compact-fuselage trim proxy: `640 mm` (`Inferred`, `K3D-SEC-08`); TE floor `0.50 mm` (`K3D-MFG-01`).
- **Companion High-Re Refusal Fixture (`22.0 kn` over-ceiling check):** Raising top speed to `22.0 kn` (`11.318 m/s`) on the same `c_root ≈ 0.114 m` yields `Re_root ≈ 1.08 × 10⁶ > 1.0 × 10⁶`. `wing brief` explicitly flags the root `Re` ceiling breach, and `wing goal-seek` refuses that high-speed operating point fail-closed with `OPT-SECTION-DRAG-MISSING` (never extrapolating silently).
- **End-to-End Composable Pipeline:**
  1. `cfd-workbench wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14.0,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060 --fuselage-mm 640 --out brief.json --json`
  2. `cfd-workbench wing strategize --brief brief.json --candidates 3 --out strategy.json --out-dir ./candidates --json`
  3. `cfd-workbench wing goal-seek --strategy strategy.json --max-evals 8 --seed 42 --out report.json --out-dir ./pareto --json`
  4. `cfd-workbench wing explain report.json --json`

### A4. Explicit Non-Goals

1. **No LLM-emitted coordinates, B-spline knots, meshes, or physics numbers (`COMMIT-04`, `AI-03`):** Any optional BYOK enrichment routes through `AssistantService` and selects only admitted `Gen` catalog IDs and typed scalar parameters compiled by deterministic Core code.
2. **No Tier-2 18-parameter CST / FFD shape morphing or 3D RANS adjoint loop (`D-W2`):** Deferred to P3.
3. **No claims of cavitation immunity, ventilation immunity, or structural sign-off (`COMMIT-01`, `LAB-01`):** Tier-2 outputs are explicitly labeled low-order screening candidates requiring 3D RANS verification.
4. **No edits to protected `arm64` Wave-2 files (`D-W6`, `SEAM-WING-01..02`):** Zero edits to `src/CfdWorkbench.Desktop/Studio/**`, `StudioWorkspaceView*`, `src/CfdWorkbench.Analysis/CfdRun/**`, `OpenFoamCaseEmitter.cs`, `TypedCaseModel.cs`, structured wing mesher, `RunSetupRefusals.cs`, `RunsFolderSetting.cs`, or `docs/notes/rulings.md`.
5. **No multi-surface (`front + stab + mast`) `FoilDSL` assembly in P1/P2 (`D-W4`):** Front-wing `Cm0` coupling uses the explicit `Inferred` compact-fuselage trim-drag proxy (`560–700 mm`).
6. **No copying or `CstFit`-cloning of cite-only `LINK` or UIUC coordinate files (`COMMIT-02`):** Only clean-room `Gen` sections participate in seeding and optimization.

### A5. Conceptual Domain Model (`DM1`–`DM4`, `DM7`, `DM14`, `DM18` — Domain Terms Only)

*Settled before UX and UI; durable representations and read-path indexing belong to `/define-architecture`.*

- **Bounded Context:** `Wing Strategy & Multi-Fidelity Goal-Seeking` (upstream of the existing `Authoring Revision` geometry authority and `Local Analysis` physics solvers; zero duplicate geometry or project store).
- **Ubiquitous Language:**
  - *Design Brief* — the designer's riding intent: discipline, total load, water state, ordered multi-speed operating targets, operating depth, planform bounds, optional compact-fuselage lever arm, and manufacturing trailing-edge floor.
  - *Design Principle* — an immutable, versioned hydrofoil design rule (`K3D-*`) with a plain-English title, physical rationale, literature citation, and confidence classification (`Verified`, `Inferred`, or `Flagged`).
  - *Section Capability Envelope* *(Derived Cache, `DM7`)* — the deterministic geometric and 2D aerodynamic capability profile of one admitted parametric section (thickness ratio, max-thickness chord location, camber, pitching moment, multi-turbulence lift/drag spread, suction-peak pressure cap, valid Reynolds band, and eligible span roles). **Rebuild invariant (`DM11`):** strictly derived from pinned parametric section definitions and deterministic 2D physics evaluations — never hand-edited, always rebuild-identical.
  - *Span Station Assignment* — a value pairing a spanwise location (`root`, `mid`, optional `shoulder`, `tip`), an admitted parametric section, and a local thickness ratio.
  - *Wing Archetype Proposal* — an immutable value describing one distinct multi-section 3D wing hypothesis (span station assignments, planform outline family, dihedral/anhedral/gull arch curve, sweep, washout, cited design principles, and plain-English rationale) linked by identity to its geometry-checked `Authoring Revision` source (never duplicating geometry ownership, `ADR-0002`).
  - *Tier-1 Station Screen* — the 2D multi-turbulence (`Ncrit = 2, 4`) and suction-peak ventilation air-dam evaluation of each station at its local spanwise Reynolds number.
  - *Tier-2 Screening Proxy Set* — low-order single-phase screening quantities for roll damping / dihedral roll-sideslip response, `25°`-bank tip submergence margin, suction-peak air-dam margin, optional compact-fuselage stabilizer trim-drag penalty (`Inferred` or `"not applied"`), and high-speed negative tip-lift guard.
  - *Goal-Seek Run* — an immutable, seed-reproducible multi-archetype screening and tuning run that evaluates one or more Wing Archetype Proposals across a multi-speed Design Brief, applies exploitation guards, and ranks non-dominated Pareto candidates by absolute physical drag, cavitation speed margin, and structural/handling proxies.
- **Aggregates & Single Invariant Protected (`DM2`–`DM3`):**
  1. **`Design Brief` (Aggregate Root):** Protects **operating-envelope physical consistency** — finite positive load, water density/viscosity/vapor pressure, operating depth, strictly ascending multi-speed points, and non-negative finite planform/manufacturing bounds.
  2. **`Goal-Seek Run` (Aggregate Root):** Protects **provenance & comparative honesty** — holds its immutable `Design Brief` snapshot, deterministic seed, ordered `Wing Archetype Proposal` values (each referencing its geometry-checked `Authoring Revision` identity), per-archetype `Tier-1 Station Screen` and `Tier-2` physics evaluations, `Exploitation Guard` verdicts, and cross-archetype Pareto ranks computed on comparable absolute physical drag; non-computable or infeasible wings are never ranked feasible or assigned zero drag.
- **Reconciliation with `Authoring Revision` / Project Envelope (`DM14`):** A `Goal-Seek Run` never mutates the active project revision directly. Promoting a chosen candidate hands its geometry-checked `FoilDSL 4.3` bytes through the single `Authoring Revision` commit path (or exports a standalone `.foil` file from CLI `--out-dir`), preserving **one geometric authority** (`ADR-0002`) and zero split-brain stores.

```mermaid
erDiagram
    DESIGN_BRIEF ||--o{ OPERATING_TARGET : specifies
    DESIGN_BRIEF ||--o{ GOAL_SEEK_RUN : drives
    DESIGN_PRINCIPLE }o--o{ WING_ARCHETYPE_PROPOSAL : justifies
    SECTION_CAPABILITY_ENVELOPE }o--o{ SPAN_STATION_ASSIGNMENT : constrains
    GOAL_SEEK_RUN ||--|{ WING_ARCHETYPE_PROPOSAL : evaluates
    WING_ARCHETYPE_PROPOSAL ||--|{ SPAN_STATION_ASSIGNMENT : defines
    WING_ARCHETYPE_PROPOSAL }o--|| AUTHORING_REVISION : references_by_id
    GOAL_SEEK_RUN ||--|{ TIER1_STATION_SCREEN : records
    GOAL_SEEK_RUN ||--|{ TIER2_CANDIDATE_EVAL : ranks
    TIER2_CANDIDATE_EVAL ||--|| TIER2_PROXY_SET : carries
    TIER2_CANDIDATE_EVAL ||--|| EXPLOITATION_GUARD_REPORT : audited_by
```

### A6. LOA Archetype & Capability Tier Allocation

- **Selected LOA Archetype:** **Archetype C — Deterministic Tool-Use & Planner Pipeline with Verification Gates** (`P3` cognition/execution separation, `P5` verification over plausibility).
- **Rejected Archetypes:** Archetype A (Direct LLM Chat — violates `COMMIT-04`/`AI-03`); Archetype H (Unbounded Autonomous Runtime Loop — violates deterministic reproducibility and `AI-01`).
- **Tier Allocation:**
  - **T0 (Pure Deterministic Code — Zero LLM):** `Design Brief` envelope physics, clean-room `cfdw-cst/1` generators, `Section Capability Envelope` derived cache (`NeuralFoil` + `PanelMethod`), `Design Principle` rulebook, `MultiSectionRecipeSeeder` → `FoilDSL 4.3`, `Geometry.Assess`, `StiffnessSizingEngine`, `OptimizationEngine` Tier-2 search, `Tier-2` proxies, `Exploitation Guard`, and `Lab01CopyLint`.
  - **T1 (Offline Deterministic Rule Strategist — Zero LLM, CLI Default):** Synthesizes 2–4 distinct multi-section archetypes strictly from `Design Principle` + `Section Capability Envelope`.
  - **T2 (Optional Explicit Opt-In BYOK Strategist via `AssistantService`):** Invoked **only** when the user explicitly requests `--byok` with `--prompt` and confirms the `AI-04` byte-exact redacted preview hash (`--confirm-payload-sha256`), gated by `AI-06` eval lockout, `PromptRedactor`, `StrictJsonOptions` (`MaxDepth = 16`), `ForbiddenGeometryOrPhysicsFields`, `AI-03` numeral verification, and `Lab01CopyLint`, falling back cleanly to T1 on any refusal (`AI-01`).

### A7. Functional Requirements & Falsifiable User Stories (`FR-145`–`FR-152`)

#### `FR-145` — `US-W1`: Clean-Room Multi-Section Catalog Expansion & Derived Capability Envelopes (`D-W2`, `COMMIT-02`)
- *As a designer, I want 3 new clean-room `cfdw-cst/1` hydrofoil sections (`cfdw-speed-082`, `cfdw-glide-root-115`, `cfdw-tip-ramp-084`) and a deterministically rebuildable Section Capability Envelope cache so strategy selection is grounded in measured 2D physics.*
- **Gherkin (Happy Path):**
  - `Given` the embedded `CatalogData/catalog.tsv` and clean-room Bernstein weight vectors in `CatalogGenerators` (synthesized strictly from parametric target constraints, **never** via `CstFit` on any `LINK`/UIUC `.dat` file)
  - `When` `Catalog.Load()` and `CatalogEnvelopeEvaluator.EvaluateAll` execute
  - `Then` all 3 new `Gen` entries pass `Catalog.Load()` SHA-256 integrity and `CstFit.MaxResidual <= 0.00065` with zero C-runtime trig/log calls (Ruling 156);
    - `cfdw-glide-root-115` has `t/c ∈ [0.110, 0.122]` with `x(t_max) ∈ [0.32, 0.37]` (`33–35% c` spar/bolt zone),
    - `cfdw-speed-082` has `t/c ∈ [0.078, 0.088]` and `|Cm0| <= 0.045` at `(Re = 5×10⁵, α = 0°, Ncrit = 4)`,
    - `cfdw-tip-ramp-084` has `t/c ∈ [0.080, 0.088]`, max camber `∈ [0.012, 0.018]`, and computable `NeuralFoil` polars at `(Re = 2×10⁵, α = 2°, Ncrit ∈ {2, 4})` with `analysis_confidence >= 0.85` and `|CD(Ncrit=2) - CD(Ncrit=4)| / CD(Ncrit=4) <= 0.25`,
    - and rebuilding the derived envelope cache twice yields byte-identical canonical JSON (`DM11` rebuild-equality test).
- **Gherkin (Error Path):**
  - `Given` a strategy request naming a cite-only `LINK` profile ID (e.g., `e817`)
  - `When` section resolution runs
  - `Then` raw coordinate copying is refused (`COMMIT-02`), the refusal/fallback code `WING-CATALOG-LINK-FORBIDDEN` is recorded, and only admitted `Gen` profiles are eligible.

#### `FR-146` — `US-W2`: Machine-Readable `K3D-*` Design Principle Rulebook (`D-W5`)
- *As a designer, I want every `K3D-*` principle in `principles-and-physics.md` encoded in a versioned, queryable rulebook with confidence tags so candidate rationales are traceable.*
- **Gherkin (Happy Path):**
  - `Given` the embedded `DesignPrincipleRulebook`
  - `When` queried by ID or category (`SEC`, `PLAN`, `ARCH`, `TWIST`, `MFG`)
  - `Then` all 20 rules (`K3D-SEC-01..09`, `K3D-PLAN-01..04`, `K3D-ARCH-01..03`, `K3D-TWIST-01..03`, `K3D-MFG-01`) are present with plain-English title, rationale, source reference, and confidence tag (`Verified`, `Inferred`, or `Flagged`).
- **Gherkin (Error Path):**
  - `Given` a proposal citing unknown rule ID `"K3D-FAKE-99"`
  - `When` validated
  - `Then` validation refuses it with `WING-RULE-UNKNOWN`.

#### `FR-147` — `US-W3`: Deterministic Multi-Section 3D `FoilDSL 4.3` Seeding & Manufacturing Checks (`D-W1`, `D-W5`)
- *As a designer, I want `MultiSectionRecipeSeeder` to compile 3-station (`root 0%`, `mid 55%`, `tip 100%`, optional 4-station override), arch-typed (`flat`/`anhedral`/`dihedral`/`gull`), spanwise-`t/c`, elliptical/bell/tapered wings into geometry-checked `FoilDSL 4.3` with manufacturing checks.*
- **Gherkin (Happy Path):**
  - `Given` a valid `MultiSectionWingSpec` with `root = cfdw-glide-root-115` (`11.5% t/c`), `mid = cfdw-dw-092` (`9.4% t/c`), `tip = cfdw-tip-ramp-084` (`8.4% t/c`), `ArchFamily.Gull`, `PlanformOutline.Bell`, `SweepDeg = 4.0`, `WashoutDeg = -1.8`, and `TeThicknessMm = 0.50`
  - `When` `MultiSectionRecipeSeeder.EmitFoilDsl` runs (zero `Math.Pow`, Ruling 157)
  - `Then` the emitted bytes parse under `FoilSource.Parse`, contain `at root`, `at 55%`, and `at tip` assignments, preserve root-mirror `G1` symmetry (`P1.y == P0.y`), pass `Geometry.Assess` (`GeometryStatus.Certified`), satisfy `TipChord.MinimumMeters` (Ruling 93), record `ManufacturingFloorCheck` (`min_η(Δy_TE(η)·c(η)) >= 0.40 mm` and root `x(t_max) ∈ [0.30, 0.38]` advisory check for `33–35% c` spar/bolt volume, `D-W5`), and are byte-identical across repeated runs.
- **Gherkin (Error Path):**
  - `Given` a `MultiSectionWingSpec` missing `root` or `tip`, having explicit `TipChordMeters < TipChord.MinimumMeters`, or requesting `TeThicknessMm = 0.20` without an explicit `Flagged` override acknowledgement (`AllowThinTeOverride = true` + non-empty `ThinTeOverrideReason`)
  - `When` validated/emitted
  - `Then` missing `root`/`tip` refuses with `WING-STATION-INVALID`, sub-minimum explicit tip chord refuses deterministically with `DSL-TIP-CHORD-MIN` (`TipClampActive` applies solely during `RecipeSeeder.Solve` soft-target projection), and unacknowledged thin TE refuses with `WING-MFG-TE-FLOOR` (citing `K3D-MFG-01`); when explicitly acknowledged, emission succeeds with `Flagged` manufacturing provenance recorded.

#### `FR-148` — `US-W4`: Deterministic Operating-Envelope Brief Compiler (`wing brief`)
- *As a designer, I want `cfd-workbench wing brief` to compute exact ITTC 15 °C seawater operating metrics (`q`, `σ`, `CL_req`, `Re_root`, `Re_tip`) and flag any `Re` outside the admitted `[5×10⁴, 1×10⁶]` polar bracket.*
- **Gherkin (Happy Path):**
  - `Given` `--discipline downwind --load-n 1050 --speeds-kn 9.5,14.0,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060`
  - `When` `cfd-workbench wing brief --json` executes
  - `Then` exit code is `0`, `q`, `σ`, `CL_req`, and estimated `Re_root`/`Re_tip` match pinned `DisciplinePresets.DefaultSaltWater15C` within `1e-6` relative tolerance, all stations at `9.5..19.5 kn` report `InsideAdmittedReBracket == true`, and CLI prose uses `"admitted bounds"` (passes `Lab01CopyLint`).
- **Gherkin (Error / Boundary Path):**
  - `Given` non-monotonic speeds (`18,12`), non-positive `depth-m <= 0`, or `--speeds-kn 9.5,14.0,22.0` (root `Re > 1.0×10⁶`)
  - `When` `cfd-workbench wing brief --json` executes
  - `Then` invalid inputs exit `2` with `WING-BRIEF-INVALID` naming the exact field and valid range; `22.0 kn` exits `0` with an explicit `ReAboveAdmittedMax` advisory warning (`Re_root > 1.0e6`) so downstream refusal is never a surprise.

#### `FR-149` — `US-W5`: Hybrid Knowledge-Grounded Archetype Strategist (`wing strategize`) (`D-W5`)
- *As a designer, I want `cfd-workbench wing strategize` to synthesize 2–4 distinct, rule-cited multi-section archetypes 100% offline by default, with optional explicit `AssistantService`-gated BYOK enrichment.*
- **Gherkin (Happy Path — Offline Default):**
  - `Given` a valid `brief.json` (or brief flags) and `--candidates 3` (no `--byok` flag)
  - `When` `cfd-workbench wing strategize --json` executes
  - `Then` zero network calls occur (even if a BYOK key exists in `OsCredentialStore`), 3 distinct `WingArchetypeProposal`s are returned differing in section triple or arch/planform topology, each compiles to geometry-checked `FoilDSL 4.3`, each cites `>= 3` valid `K3D-*` rules with confidence tags, all prose passes `Lab01CopyLint.CheckText`, and `--out-dir` writes sanitized `^[a-z0-9-]{1,48}$` `.foil` filenames with zero OS paths/hostnames inside JSON.
- **Gherkin (Error / Fallback Path — Explicit BYOK Gate):**
  - `Given` `--byok --prompt "..."` invoked without `--confirm-payload-sha256` (preview step), OR a mocked `AssistantService` BYOK reply containing raw `.dat` coordinates, unknown `LINK` IDs, an ungrounded number (`AI-03`), or a `LAB-01` banned term (`"cavitation-free"`, `"best"`, `"certified"`)
  - `When` `wing strategize` executes
  - `Then` missing confirmation returns the `AI-04` redacted payload preview + `PayloadSha256` with zero network send; malformed/forbidden BYOK replies are rejected (`AI-COORDS-FORBIDDEN` / `AI-03` / `LAB-01`), zero unvalidated bytes are written, and deterministic offline fallback (`OfflineWingStrategist`) produces geometry-checked proposals with an explicit fallback disclosure.

#### `FR-150` — `US-W6`: Multi-Fidelity Tier-1 & Tier-2 Goal-Seeking with Proxies & Exploitation Guards (`wing goal-seek`) (`D-W2`, `D-W3`, `D-W4`)
- *As a designer, I want `cfd-workbench wing goal-seek` to run Tier-1 2D station screening and Tier-2 VLM/strip/stiffness tuning across archetypes and rank Pareto leaders by absolute physical drag, cavitation speed, and screening proxies.*
- **Gherkin (Happy Path):**
  - `Given` the `9.5, 14.0, 19.5 kn` `strategy.json` (`>= 2` speeds, `Re_root <= 1.0×10⁶`), `--seed 42`, and `--max-evals 8` per archetype
  - `When` `cfd-workbench wing goal-seek --json` executes
  - `Then`:
    1. **Tier-1** evaluates every archetype's `root`/`mid`/`tip` stations at `Ncrit ∈ {2, 4}` + `α ∈ [0°, 6°]` `-Cp_min` vs local `σ` (zero silent profile substitution per `AI-02`; warnings are recorded explicitly).
    2. **Tier-2** runs `OptimizationEngine` over standard `OptimizationValidator` channels (keeping `t/c` frozen unless `--unfreeze-thickness` is paired with an active `StiffnessSizingEngine` deflection/bending constraint per `D-W2`).
    3. **Cross-archetype ranking** computes Pareto non-dominance over **absolute weighted physical drag `WeightedDragN` (plus optional `ΔD_trim` when `--fuselage-mm` is set, else `"not applied"`)**, cavitation critical speed `V_crit_kn`, and `Tier2ProxyMetrics` (`C_lp`, `C_lβ`, `h_tip(25°)/c`, suction-peak air-dam margin, all tagged `Tier2ScreeningProxy` + `Inferred` where applicable).
    4. **Exploitation guards** enforce exact thresholds:
       - `analysis_confidence`: warn if `< 0.85`, fail guard if `< 0.50` (`NeuralFoilPolarSource.LowConfidenceBelow`),
       - multi-`Ncrit {2, 4}` weighted `CD` spread: fail guard if `> 12%`,
       - high-speed tip lift (`K3D-TWIST-02`): fail guard if outer-panel `Cl_tip(V_max) < 0.0`,
       - suction-peak air dam (`K3D-SEC-09`): warn/flag if `max_{α ∈ [0,6]} (-Cp_min) > σ(V_max)`.
    5. Output carries mandatory `VerificationStatus = "Tier2UnverifiedFor3dRans"`, exact `Blake3` hashes, `Ncrit={2,4}` drag range, zero OS paths/hostnames, and passes `Lab01CopyLint`.
- **Gherkin (Error Paths):**
  - `Given` (a) a single-speed brief (`speeds.Count < 2`), (b) `--unfreeze-thickness` without an active stiffness limit, (c) the `22.0 kn` over-ceiling `Re > 1.0×10⁶` fixture, or (d) an archetype whose baseline fails VLM/strip evaluation
  - `When` `wing goal-seek` executes
  - `Then` (a) refuses with `WING-GOALSEEK-MULTIPOINT-REQUIRED` (exit `2`), (b) refuses with `AI-UNFROZEN-THICKNESS` / `WING-STIFFNESS-REQUIRED` (exit `2`), (c) marks the `22.0 kn` point `OPT-SECTION-DRAG-MISSING` fail-closed (never zero drag), and (d) marks the candidate `Infeasible` with its exact `OptimizationEngine` refusal reason.

#### `FR-151` — `US-W7`: Single-Schema Provenance & Trade-Off Explanation (`wing explain`)
- *As a designer, I want `cfd-workbench wing explain <report.json>` to explain why each candidate's sections, outline, arch, and twist were selected and what 3D RANS verification checks remain.*
- **Gherkin (Happy Path):**
  - `Given` one canonical `WingGoalSeekReport` JSON written by `wing goal-seek` (or `WingStrategyReport` from `wing strategize`)
  - `When` `cfd-workbench wing explain <report.json> [--candidate <slug>] [--json]` executes via `UserFile.OpenRead` (bounded `<= 4 MiB`, `StrictJsonOptions` `MaxDepth = 16`)
  - `Then` it prints station triples, arch/sweep/twist parameters, plain-English design principle titles with `K3D-*` IDs and confidence tags, Tier-1/Tier-2 absolute metrics + `Ncrit={2,4}` spread, explicit proxy disclaimers, and passes `Lab01CopyLint`.
- **Gherkin (Error Path):**
  - `Given` a missing path, a file exceeding `4 MiB`, symlink/reparse path abuse, or malformed JSON exceeding `MaxDepth = 16`
  - `When` `wing explain` executes
  - `Then` it exits `5` (`DOC-IO`) or `2` (`WING-ARTIFACT-INVALID`) with zero partial output.

#### `FR-152` — `US-W8`: Deterministic Cross-Architecture Parity, Budgets & Cancellation
- *As a designer on Windows x64 or ARM64, I want repeatable outputs, bounded runtime, and clean cancellation.*
- **Gherkin (Happy Path):**
  - `Given` identical `brief.json` and `--seed 42` on `win-x64` or `win-arm64` (reference CPU budget: `>= 4` logical cores, Release build)
  - `When` `wing strategize` (`3` candidates) and `wing goal-seek --max-evals 8` (`8` evals per archetype across `2` archetypes = `16` total Tier-2 evals) run twice
  - `Then` `FoilDSL 4.3` `Blake3` hashes and Pareto ordering match identically across runs; `wing strategize` completes in `<= 2.0 s` and `wing goal-seek` (`8` evals/archetype × `2` archetypes) completes in `<= 30 s` on CPU with zero WSL2/GPU dependency.
- **Gherkin (Error / Cancellation Path):**
  - `Given` a `CancellationToken` triggered during Tier-2 evaluation (e.g., `Ctrl+C`) or an exhausted `--wall-budget-s`
  - `When` `wing goal-seek` runs
  - `Then` `CancellationToken` exits cleanly with code `130` (`DOC-CANCELLED`) within `<= 2 s` leaving zero corrupt partial files; wall-budget expiry stops cleanly with `TerminationReason = "wall-budget-exhausted"` and returns any completed evaluations honestly.

### A8. ISO 25010 NFR & Security/Governance Checklist

| Lens | Applicable? | Concrete Requirement & Verification |
|---|---|---|
| **Functional Suitability** | Yes | All `FR-145..152` Gherkin happy + error criteria covered by automated Core, Analysis, and CLI xunit tests. |
| **Performance Efficiency** | Yes | `CatalogEnvelopeEvaluator` `<= 50 ms`/section; `wing brief` `<= 250 ms`; `wing strategize` (3 archetypes) `<= 2.0 s`; `wing goal-seek` (`8` evals/archetype × 2 archetypes, Release, `>= 4` cores) `<= 30 s`. |
| **Portability (`win-x64` + `win-arm64`)** | Yes | Pure managed C#/.NET 10; zero native DLLs, zero C-runtime trig/log in generators (Ruling 156), zero `Math.Pow` in seeders (Ruling 157). |
| **Security, Privacy & Safe I/O** | Yes | BYOK strictly via `AssistantService` (`AI-04` preview + `PayloadSha256` consent, `PromptRedactor` `<<<CFDW_QUOTED_DATA`, `32 KiB` cap, `AI-06` eval lockout, `StrictJsonOptions` `MaxDepth = 16`, `AI-03` numeral check); CLI reads via `UserFile.OpenRead` (`FileShare.Read \| FileShare.Delete`, `<= 4 MiB`); `--out-dir` slug regex `^[a-z0-9-]{1,48}$`, path-traversal & reparse-point refusal; zero OS paths, usernames, or `Environment.MachineName` in serialized JSON (`PROOF-PII`, Ruling 349). |
| **Observability & Provenance** | Yes | Every report emits `WallMs`, `Seed`, `MethodId`/`MethodVersion`, `FoilDslHash`, `RulebookVersion`, `CatalogEnvelopeVersion`, confidence tags, `Ncrit={2,4}` drag range, and explicit `"not applied"` when optional trim proxy is disabled (`IO6`). |
| **Copy & Usability (`LAB-01`, `FR-020`)** | Yes | Every user-facing string in `COPY-1450..1499` and CLI stdout passes `Lab01CopyLint.CheckText` and avoids internal process jargon (`FR-020`). |

---

## Part B — UX Specification

*How the feature works: composable CLI IA, Studio command alignment, user flows (happy + alternate + error + recovery), and wireframe structure. Owner: UX Researcher / IA. Gates Part C.*

### B1. Composable Information Architecture (CLI & Studio 1-to-1 Alignment)

CLI subcommands and future Studio slash commands share **one exact verb set** (`wing brief|strategize|goal-seek|explain` ⇄ `/wing brief|strategize|goal-seek|explain` — zero duplicate aliases):

```text
cfd-workbench wing
├── brief      --discipline <id> (--load-n <N> | --mass-kg <kg> [--kit-kg <kg>]) --speeds-kn <v1,v2[,v3]>
│              [--depth-m <h>] [--max-span-m <b>] [--area-cm2 <s>] [--fuselage-mm <L>]
│              [--te-floor-mm <t>] [--allow-thin-te <reason>] [--out <brief.json>] [--json]
├── strategize (--brief <brief.json> | <brief flags>) [--candidates 2..4] [--stations 3|4]
│              [--byok --prompt "<text>" [--confirm-payload-sha256 <hex>]]
│              [--out <strategy.json>] [--out-dir <dir>] [--json]
├── goal-seek  (--strategy <strategy.json> | --brief <brief.json> | <brief flags>)
│              [--candidates 2..3] [--max-evals <n>] [--wall-budget-s <sec>] [--seed <k>]
│              [--unfreeze-thickness --max-deflection-pct <p> [--laminate <id>]]
│              [--out <report.json>] [--out-dir <dir>] [--json]
└── explain    <report-or-strategy.json> [--candidate <slug>] [--json]
```

**Exit Code Contract (`Program.cs` aligned):** `0` success · `2` invalid input/refusal (`WING-*`, `DSL-*`, `AI-*`) · `4` geometry/limit budget · `5` file I/O (`DOC-IO`) · `130` user cancellation (`DOC-CANCELLED`).

### B2. User Flows (Happy, Offline Default, Explicit BYOK, Refusal & Recovery Paths)

```mermaid
flowchart TD
    Start["Designer enters riding brief (CLI flags or Studio /wing brief)"] --> Brief["wing brief: Compute ITTC 15 C envelope (q, sigma, CL_req, Re)"]
    Brief --> BriefOk{"Valid load, depth > 0, ascending speeds?"}
    BriefOk -- No --> BriefErr["Exit 2: WING-BRIEF-INVALID + failing field & range"]
    BriefErr --> Start
    BriefOk -- Yes --> ReCheck{"Any station Re outside [5e4, 1e6]?"}
    ReCheck -- Yes --> ReWarn["Emit explicit Re-bracket advisory warning"]
    ReCheck -- No --> Mode{"Explicit --byok flag supplied?"}
    ReWarn --> Mode
    Mode -- "No (Default 100% Offline, AI-01)" --> OffStrat["OfflineWingStrategist (DesignPrincipleRulebook + CatalogEnvelopes)"]
    Mode -- "Yes" --> Consent{"--confirm-payload-sha256 matches AI-04 preview?"}
    Consent -- No --> Preview["Print redacted AI-04 preview + PayloadSha256 (0 network calls)"]
    Preview --> Start
    Consent -- Yes --> Byok["AssistantService ExecuteAsync (AI-06, PromptRedactor, StrictJson, Lab01)"]
    Byok --> ByokOk{"Valid Gen-only & LAB-01 clean?"}
    ByokOk -- No --> Fallback["Reject BYOK (typed code) + disclose offline fallback"]
    Fallback --> OffStrat
    ByokOk -- Yes --> Seed["MultiSectionRecipeSeeder -> 2-4 geometry-checked FoilDSL 4.3 wings"]
    OffStrat --> Seed
    Seed --> T1["Tier 1: Multi-Ncrit {2,4} spanwise Re screen + alpha 0..6 deg air-dam (no silent swaps)"]
    T1 --> T2["Tier 2: VLM + strip + optional StiffnessSizing + roll/bank/Cm0 proxies + exploitation guards"]
    T2 --> Cancel{"Ctrl+C / CancellationToken?"}
    Cancel -- Yes --> Exit130["Exit 130: DOC-CANCELLED (zero corrupt files)"]
    Cancel -- No --> AnyFeas{"At least 1 feasible candidate?"}
    AnyFeas -- No --> AllInf["Emit all-infeasible report + exact refusal codes & corrective flags"]
    AnyFeas -- Yes --> Rank["Rank Pareto front by absolute DragN (+ trim), V_crit, proxies -> Tier2UnverifiedFor3dRans"]
    Rank --> IoCheck{"Write --out / --out-dir via sanitized slug?"}
    IoCheck -- "I/O or path error" --> Exit5["Exit 5: DOC-IO / path traversal refused"]
    IoCheck -- OK --> Explain["wing explain report.json -> inspect rules, Ncrit range, 3D RANS next step"]
```

### B3. Wireframe-Level CLI Structure (`LAB-01` & `FR-020` Clean)

```text
+---------------------------------------------------------------------------------+
| WING GOAL-SEEK | Downwind Glide | ITTC 15 C Seawater | Offline | Seed: 42       |
+---------------------------------------------------------------------------------+
| OPERATING ENVELOPE (W = 1,050.0 N, h_ref = 0.45 m, Fuselage trim: 640 mm Inf.)  |
|   Speed (kn) |   q (kPa) |  sigma | CL_req | Re_root (1e5) | Re_tip (1e5) | Re  |
|         9.5  |     12.25 |   8.50 |  0.808 |          4.68 |         1.64 | OK  |
|        14.0  |     26.61 |   3.91 |  0.372 |          6.90 |         2.42 | OK  |
|        19.5  |     51.63 |   2.02 |  0.192 |          9.62 |         3.37 | OK  |
+---------------------------------------------------------------------------------+
| PARETO CANDIDATES (Tier-2 VLM/strip screening — 3D RANS verification required)  |
| Rank | Archetype           | Sections (R/M/T)    | DragN [N2..N4] | V_crit | Gd |
|   #1 | Bell Gull Glide     | glide115/dw092/t084 | 31.4 [30.9-32.1]| 24.1kn| OK |
|   #2 | Ellip Mild Anhedral | surf118/dw105/dw092 | 32.8 [32.3-33.5]| 23.4kn| OK |
+---------------------------------------------------------------------------------+
| PRINCIPLES & TIER-2 SCREENING PROXIES (#1 Bell Gull Glide)                      |
|   Principles: Spanwise Reynolds matching (Verified) · Progressive outer         |
|     anhedral arch (Inferred) · Finite 0.50 mm TE floor (Verified)               |
|   Tier-2 Proxies (low-order screening): bank25 h_tip/c = 2.4 |                  |
|     Cm0 fuselage trim (Inferred, 640 mm): +0.62 N | Tip lift @ 19.5 kn: +0.08   |
|   Next step: cfd-workbench wing explain report.json                             |
+---------------------------------------------------------------------------------+
```

### B4. UX Acceptance Criteria (Falsifiable)

- **UX-W1 (Discoverability):** Running `cfd-workbench wing` with no args or invalid subcommand prints all 4 subcommands, flag syntax, and exit codes in `<= 25` lines and exits `2`.
- **UX-W2 (Zero silent network or silent geometry substitution):** Without `--byok` + confirmed `PayloadSha256`, zero network calls occur (`AI-01`, `AI-04`); Tier-1 never silently swaps a user's section (`AI-02`).
- **UX-W3 (Actionable recovery on every refusal):** Every error (`WING-BRIEF-INVALID`, `WING-MFG-TE-FLOOR`, `WING-GOALSEEK-MULTIPOINT-REQUIRED`, `WING-STIFFNESS-REQUIRED`, `OPT-SECTION-DRAG-MISSING`, `DOC-IO`) names the exact parameter, measured value vs limit, and one corrective CLI flag.
- **UX-W4 (`LAB-01` & `FR-020` copy compliance):** All CLI text and `COPY-1450..1499` strings pass `Lab01CopyLint.CheckText` and render plain-English principle titles (showing `K3D-*` IDs in `--json` / focus tooltips rather than raw jargon in headings).

---

## Part C — UI Specification (Studio Integration Seam — Gated on `SEAM-WING-01`)

*How the feature looks inside CFD Studio once `arm64` opens [`SEAM-WING-01`](../proof/gpu-wing-goal-seeking/seams.md). Owner: UX & Accessibility.*

- **Auto-Selected UI Archetype Signature (Inherited from `spec-cli-centric-cfd-studio` §C1 — Grounded in `ui-archetype-catalog.md` rows `G3 + G1 + G2 + B1`):**
  - *JTBD → Archetype rationale:* Designers alternate between serial command/brief refinement (`G3 · Computational Notebook` / `B1 · Keyboard-Velocity`) and parallel multi-candidate numerical + spatial spanwise inspection (`G1 · Parametric Modeling Workbench` + `G2 · Scientific Visualization Pipeline`). Reusing Studio's exact archetype avoids introducing a competing shell metaphor.
  - **Archetype Signature (`G4`/`G13`):**
    `IndustrialCliStudio { Type:Authoring+Configurator+DSS; Arch:ReactiveDAG+SpatialBounded; Layout:CliStreamWithSideViewport; Density:ComfortableStream+CompactInspector; Nav:TopPrecisionToolbar+CommandBar+WorkspaceToggle; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer+SpatialGestures; Color:DarkAdaptive; Type:Utilitarian+MonospaceTechnical; Depth:FlatPlanes+Diegetic3D; Sync:LocalFirst+StreamingTelemetry; Persistence:LocalDevice; Feedback:OptimisticPreview+ConfirmedGate; Motion:Micro; Pacing:UserDriven; Transition:HardCut; A11y:WCAG_2.2_AA+ReducedMotion; x-platform:"windows"; x-framework:"avalonia"; }`
- **Token System (`DESIGN.md`, `U3a`):** 100% existing `DESIGN.md` tokens (`#172326`/`#1e2d31`/`#88d8c6` Dark, `#f0f2f1`/`#fbfcfb`/`#006c67` Light, `#000000`/`#ffee58` High-Contrast, invariant `#17272c` scientific viewport, `#66ddc8` stations, `#d9a6ff` guided accent) — zero hardcoded hexes in XAML (`xaml-token-lint.py`).
- **Complete Component State Set (`U5`, `U9`, `TQ9`):**
  1. `Empty`: Quiet prompt with 5 discipline starter presets and `/wing brief` hint.
  2. `Running / Streaming`: Live evaluation progress (`eval k / N`), elapsed wall time, active Tier-1/Tier-2 phase badge, and `Stop Run` (`CancellationToken`, `<= 2 s`).
  3. `Populated`: Right-aligned tabular Pareto comparison table (`DragN` shown as `[Ncrit=2 .. Ncrit=4]` range, never a collapsed point estimate `TQ5`) + 1-click accessible **Table View** (`TQ11`) + spanwise plots (`c(η)`, `z(η)`, `Re(η)` vs `[5e4, 1e6]`, `-Cp_min(η)` vs `σ(η)`).
  4. `Partial / Offline`: Calm `COPY-1450` offline notice (*"Running offline with deterministic design rules — no AI key required"*) or mixed feasible/infeasible candidate rows with exact refusal tooltips.
  5. `Stale / Out-of-Date` (`TQ9`): When the active `AuthoringSession` revision hash changes after a goal-seek run, every candidate badge flips to `Out of date — wing changed` with a 1-click `Re-run` action.
  6. `Cancelled`: Displays completed evaluations honestly with `"Run stopped early — partial results only"` and zero geometry mutation.
  7. `Error / Refused`: Actionable refusal banner naming the failing constraint and 1-click recovery flag while keeping the prior accepted wing untouched.
  8. `Overflow / Truncation` (`U9`): Long candidate names, `Re >= 1,000,000`, and `1024 × 700` viewports keep `0 px` horizontal overflow via internal scroll and full-text focus/hover tooltips.
- **Technical UI Criteria (`TQ2`–`TQ12`):**
  - Right-aligned `{typography.numeric}` tabular numerals with fixed column decimals and explicit units (`N`, `kn`, `Pa`, `mm`, `deg`) (`TQ2`, `TQ7`).
  - Perceptually-uniform `DESIGN.md` scientific colormaps (`batlow`/`cividis` sequential, `vik` diverging for `Cp`/`−Cp_min`) with unit-bearing legends (`TQ3`).
  - `Ncrit = {2, 4}` uncertainty range and `Tier-2 Proxy (Inferred)` badges inline beside proxy values (`TQ4`, `TQ5`); hatched amber overlays where `analysis_confidence < 0.85`.
  - Direct pointer inspection + precision typed input overrides (`TQ6`); plain-English principle titles in primary copy with `K3D-*` rule IDs in focus/hover tooltips (`UX-STU-4`, `FR-020`).
- **Accessibility, Motion & AI Oversight (`U10`–`U15a`):** WCAG 2.2 AA contrast (`>= 4.5:1` text, `>= 3:1` UI graphics), full keyboard navigation across candidate rows and plot lenses, `prefers-reduced-motion` hard-cut transitions, zero color-only encoding, `AI-04` byte-exact redacted payload + token/cost estimate preview before any BYOK send (`U15a`), and Before→After diff with 1-step Undo before promoting a candidate into `AuthoringSession`.
- **Delivery Seam (`SEAM-WING-01`):** Part C Studio XAML/ViewModel work is documented in [`docs/proof/gpu-wing-goal-seeking/seams.md`](../proof/gpu-wing-goal-seeking/seams.md) and awaits `arm64` Wave-2 Studio completion; zero files under `src/CfdWorkbench.Desktop/Studio/**` or `StudioWorkspaceView*` are edited on this branch.

---

## Comparables, Confidence Ledger & Residual Risk

| Claim / Comparable | Source | Confidence |
|---|---|---|
| Single uniform section + scalar anhedral/washout in `RecipeSeeder.cs` | Direct inspection of `src/CfdWorkbench.Core/RecipeSeeder.cs` (`9d6147be`) | `Verified` |
| `NeuralFoilPolarSource` admitted range `Re ∈ [5×10⁴, 1×10⁶]`, `α ∈ [-6°, +6°]`, `Ncrit ∈ [2, 9]`, `LowConfidenceBelow = 0.5` | Direct inspection of `src/CfdWorkbench.Analysis/NeuralFoil/NeuralFoilPolarSource.cs` (Ruling 334) | `Verified` |
| `FoilDSL 4.3` parses `at root`, `at 55%`, `at tip` multi-station assignments | Direct inspection of `src/CfdWorkbench.Core/FoilSource.cs:1699–1756` | `Verified` |
| `StiffnessSizingEngine` computes 21-station polygon inertia & 1D coupled beam in `~0.09 ms` | Direct inspection of `src/CfdWorkbench.Core/Studio/StiffnessSizingEngine.cs` (`ADR-0017`) | `Verified` |
| `OptimizationEngine` normalizes per-run drag to starting wing (`D(x)/D(x0) = 1.0`), requiring absolute `DragN` for cross-archetype Pareto ranking | Direct inspection of `src/CfdWorkbench.Analysis/Optimization/OptimizationEngine.cs:98–113` | `Verified` |
| Comparable multi-fidelity hydrofoil optimization (`DCFoil.jl`, `MACH-Aero`, `XFLR5`/`OpenVSP` + `SU2`/`OpenFOAM`) | `docs/knowledge/hydrofoil-3d-wing-optimization/sources-and-gaps.md` (`[K1]`–`[K11]`) + seed `[K12]` | `Verified` (literature) / `Inferred` (transfer) |
| Compact-fuselage (`560–700 mm`) `Cm0` stabilizer trim-drag proxy & `α = 0°–6°` ventilation suction-peak air-dam cap | `principles-and-physics.md` (`K3D-SEC-08`, `K3D-SEC-09`), Owner rulings `D-W3`/`D-W4` | `Inferred` (Tier-2 screening only) |

### Residual Risks
1. **High-Re root ceiling (`Re > 1.0 × 10⁶`):** Fast (`>= 22 kn`) wide-chord roots exceed `NeuralFoilPolarSource.ReynoldsMax`. Mitigation: `wing brief` surfaces the `Re` ceiling warning up front, and Tier-2 fails closed (`OPT-SECTION-DRAG-MISSING`) without extrapolating.
2. **Low-order proxy fidelity (`D-W3`, `D-W4`):** Single-phase VLM + PanelMethod cannot predict two-phase air entrainment or mast-fuselage junction separation. Mitigation: mandatory `Tier2UnverifiedFor3dRans` status and explicit `Inferred` labels.
3. **Studio UI seam timing (`SEAM-WING-01`):** Part C visual panels wait on `arm64` Wave-2 Studio completion; DTOs and CLI verbs align 1-to-1 for zero-rework binding.

---

## Adversarial Gate Record

- **Round 1 (2026-12-17, Carbon `@carbon-foil-owner` Adversary Mode):** `BLOCK` (5 Hard Vetoes across Data & Persistence, Test Architect, Security & Identity, UX Researcher/IA, UX & Accessibility; 1 Soft Veto from Simplifier).
- **Round 1 Resolution (2026-12-17):** All 7 findings addressed: rewritten §A5 conceptual domain model + Mermaid ER diagram + `DM11` rebuild-equality test; adjusted `A3` worked fixture to `V_max = 19.5 kn` (`Re_root = 9.62×10⁵ <= 1.0×10⁶`) with `22.0 kn` refusal test; cross-archetype Pareto ranking over absolute `DragN` + pinned exploitation thresholds; exact `FR-145`/`FR-147`/`FR-152` bounds, clean-room `cfdw-cst/1` mandate, `33–35% c` spar check, and cancellation path; `AssistantService` BYOK route + `UserFile.OpenRead` + `MaxDepth = 16` + slug sanitization + zero PII; unified `/wing` verb tree, composable `--brief`/`--strategy`, offline default unless `--byok` + `--confirm-payload-sha256`, no silent Tier-1 swaps, full unhappy/recovery Mermaid flows; verbatim `IndustrialCliStudio` EBNF signature, `Lab01CopyLint`-clean wording, `Stale`/`Cancelled`/`Overflow` states, `TQ2`–`TQ12`, and committed [`seams.md`](../proof/gpu-wing-goal-seeking/seams.md).
- **Round 2 Re-Check (2026-12-17, Carbon `@carbon-foil-owner` Adversary Mode):** `PASS WITH CHANGES` — all 7 Round-1 vetoes verified cleared; the 3 Stage-5 closeout alignments (`DSL-TIP-CHORD-MIN`, `WingGoalSeekReport`, and committing spec + `seams.md` + `decisions.md` + HTML + `docs-index.js` + audit log) applied cleanly.
