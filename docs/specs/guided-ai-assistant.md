---
id: spec-guided-ai-assistant
title: "Spec: Integrated Guided AI Assistant & Conversational CAD Edit Experience"
type: spec
status: draft
owner: "@timianmalloo"
phase: specification — /specify (Parts A, B, C) + /ui-design review mockup
tags: [spec, ai, assistant, guided, tooltips, qa, cad-edit, conversational-cad, foildsl, byok, ux, ui]
links:
  - { to: spec-cfd-workbench-v1, rel: refines }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: spec-rounded-wing-tips, rel: relates-to }
  - { to: design-byok-assistants, rel: depends-on }
  - { to: design-language, rel: depends-on }
  - { to: mockup-guided-ai-assistant, rel: tested-by }
  - { to: ui-review-guided-ai-assistant, rel: documents }
review-by: "2027-02-28"
summary: >-
  Three-layer product specification (Functional + Conceptual Domain Model + Typed CAD Command Algebra,
  UX Structure and Flows, and UI Surface) for CFD-Workbench's Integrated Guided AI Assistant &
  Conversational CAD Edit Experience. Hydrates once a BYOK key is configured and evaluated (AI-06),
  pairing a collapsible Area 2 CAD Guided Sidebar (deterministic Next Actions + anchored Contextual
  Tooltips, grounded Q&A Helper, and Conversational CAD & Property-Sheet Edit Dialog) with live
  ghost-vs-proposed canvas previews, Before->After property diffs, AI-04 consent inspection, and
  single-step atomic Undoable Apply — strictly zero LLM-authored coordinates and full LAB-01 honesty.
---

# Spec: Integrated Guided AI Assistant & Conversational CAD Edit Experience

- **Status:** Draft (pending operator review of specification + interactive HTML mockup)
- **Tier (cost-of-error):** T2 (extends `COMMIT-04` `geometry-edit` typed CAD operation union inside Area 2 CAD, adds contextual guidance and grounded Q&A over live geometry/solver state, and executes atomic Undoable CAD edits from natural-language dialog)
- **Author(s) / date:** Product Strategist · Data & Persistence Architect · UX Researcher / IA · UX Craft · Security & Identity · Hydrodynamicist · 2026-11-30
- **Supersedes / amends:** Refines `spec-cfd-workbench-v1` (§A2, §A5.12, `AI-01..AI-07`, `UX-17`) and upgrades the Area 2 CAD `AssistantPromptBar` defined in `docs/design/byok-assistants.md` into a full collapsible **Guided AI Assistant Sidebar + Contextual Tooltips** experience while keeping all Wave 11 BYOK security/eval contracts and Wave 13B AI-Guided Design Notebook responsibilities cleanly separated.
- **Companion artifacts:** [Interactive HTML mockup](../mockups/guided-ai-assistant.html) ([hub node](../mockups/guided-ai-assistant.md)) · [Direction brief & UI review](../reviews/ui-guided-ai-assistant.md) · [Headless browser check](../proof/guided-ai-assistant-browser-check.json)

---

## Reconciliation with existing specifications (Stage 0 Grounding)

This specification extends CFD-Workbench's assistant layer without duplicating Wave 11 or Wave 13B or weakening any existing invariant:

| Existing contract / surface | How this spec reconciles with it |
|---|---|
| **Wave 11 BYOK Assistants (`docs/design/byok-assistants.md`, `AssistantContracts.cs`)** | Reuses `AssistantService`, `OsCredentialStore` (DPAPI / Keychain), `AssistantSettingsStore`, `PromptRedactor` (`4,096 B` excerpt / `32,768 UTF-8 B` prompt caps, `<<<CFDW_QUOTED_DATA` fencing, zero paths/users/hosts/DRC attributions), single-endpoint `AI-04` Consent Preview, `KnowledgeRetriever` (SHA-256 tamper-evident BM25 `KnowledgeCorpus.json`), and `AI-06` `AssistantEvalSuite` lockout. Upgrades the Area 2 CAD inline `AssistantPromptBar` into the collapsible **Guided AI Sidebar** (Guide · Ask · Edit Wing) without touching Areas 1, 3, 4, 5, 6, or Area 7 (`"No assistant action here."`). |
| **Wave 13B AI-Guided Design Notebook (`spec-ai-guided-design-notebook`)** | **Zero duplication — clean lifecycle split:** The *AI-Guided Design Notebook* is the **greenfield concept-to-3D mode** (`New AI-guided design`: prose riding brief → `FoilReq 1.0` → serial `grill-me` Q&A → local physics candidates `v1..vn` → handoff into Area 2 CAD). The *Integrated Guided AI Assistant* (this spec) is the **in-workbench CAD co-pilot** operating directly on an **already-open `FoilDSL 4.1`/`4.2` wing** inside Area 2 CAD — providing contextual next-step guidance, anchored control tooltips, grounded engineering Q&A, and conversational CAD edits with live canvas morph overlays and Before→After property diffs. |
| **Rounded & Radiused Wing Tips (`spec-rounded-wing-tips`, `FoilDSL 4.2`)** | Conversational tip-rounding commands (*"make the tip/top rounder"*) emit typed `FoilDSL 4.2` operations (`SetTipTangent`, `SetTipRadius`, `SetTipCap`) executed strictly by deterministic C# Core commands (`EnsureHeader42`, `Planform.TipRadiusMeters`, `TipChord.MinimumMeters` Ruling 93 floor, `COPY-938` feasible-envelope repair link, `COPY-941` VLM/strip cap disclosure, `COPY-942` dual projected/overall span disclosure). |
| **`COMMIT-04` (typed proposals only; zero LLM coordinates)** | Conversational CAD edits use the existing **`geometry-edit`** proposal kind (`AssistantProposalKind.GeometryEdit`), extending its closed `GeometryEditOpKind` union with deterministic CAD Core command verbs (`SetTipTangent`, `SetTipRadius`, `SetTipCap`, `SetDrivingDimension`, `TuneSectionProfile`, `AdjustRailSweep`) alongside existing `ChannelDelta`, `AddStation`, `RemoveStation`, `AssignProfile`, `LockChange`. The LLM **never** emits raw coordinates, B-spline knot vectors, meshes, forces, or scores (`AssistantValidators.ForbiddenGeometryOrPhysicsFields`). Every proposal is compiled, checked by `Geometry.Assess` + `TipChord` + `Bernstein.CertifyPositiveChord`, previewed live, and committed only on explicit user **Apply** (`Accept = Apply`, 1 Undo step). |
| **`LAB-01` (forbidden superlatives in product copy)** | The user request informally asks for *"best next actions"*. Per `LAB-01` (`src/CfdWorkbench.Core/Assistant/AssistantValidators.cs:23`), product UI copy and accepted assistant text **never** contain `"best"`, `"recommended"`, `"optimized"`, `"certified"`, `"cavitation-free"`, `"ventilation-safe"`, unqualified `"validated"`, or unqualified `"converged"`. The sidebar uses **`Suggested next actions`** / **`Priority next steps`**, geometry readiness displays **`Geometry checked`**, and profile lift/takeoff trade-offs state computed local metrics with method provenance and explicit caveats. |
| **`AI-01` (100% offline capability) & `AI-06` (eval gate)** | When no BYOK key is set, every manual CAD, Property Grid, Analysis, Experiment, Run, Results, and Export workflow remains 100% unchanged; contextual AI tooltips stay off (zero nagging) and opening the AI Sidebar shows the honest `AI-01` disabled state with **Configure key**. Once a key is stored and passes `AI-06` (`EvalThresholdsVersion 2.1`, adding `CadEditIntentPlan` and `ContextualQa` cases), the Guided Sidebar and opt-in/toggleable Contextual Tooltips hydrate immediately without restarting. |
| **`UX-17` (discrete 7 areas, verb ownership)** | The Guided Sidebar lives in Area 2 CAD (and its deterministic `Guide` checklist may deep-link to Area 3 Analysis, Area 4 Experiment, or Area 7 Export), but **never** duplicates Run, Queue, or Export execution verbs inside Area 2 CAD. Clicking a cross-area next-step deep-link switches cleanly to that area via `ActivityRail` / `CommandTable`. |

---

## Part A — Functional specification

*What the product must do and why. Governing model: ISO/IEC/IEEE 29148 + Conceptual Domain Model (DM1–DM18) + falsifiable Gherkin acceptance criteria + ISO 25010 NFR checklist. Owner: Product Strategist + Data & Persistence Architect + Hydrodynamicist.*

### A1. Problem (solution-independent)

Once a designer has an open hydrofoil wing in Area 2 CAD (seeded from Setup, opened from an Example, or handed off from the AI-Guided Design Notebook), three practical friction points slow iteration down:

1. **Unclear next engineering step:** A designer staring at a `FoilDSL 4.1` wing with flat-cut tips, stale analysis, or unverified takeoff speed has to remember which checks, geometry refinements, or local evaluations to run next and which Property Grid row or menu verb controls each parameter.
2. **Context-switching for engineering Q&A:** Asking *"Why is my takeoff speed 10.0 kn?"* or *"What does vertical G1 tip tangent do to my tip chord and VLM analysis?"* forces the user out of CAD into external docs or manual calculations, risking stale numbers or unverified guesses.
3. **Tedious manual CAD and Property Grid manipulation for intent-level shape changes:** Expressing common hydrofoil shaping moves — *"make the tip rounder"*, *"make the AR 10"*, *"I need more lift at lower speeds for earlier takeoff while keeping span and AR"*, or *"make the outline more swept in the leading edge and more straight in the trailing edge"* — currently requires coordinating multiple Property Grid edits, B-spline CV drags, tangent-kind switches, catalog section swaps, and manual re-analysis while manually guarding invariants (`Span`, `AR`, `TipChord.MinimumMeters`, positive chord, cavitation margin).

### A2. Target users & jobs-to-be-done

- **Primary persona — Hydrofoil Designer / Maker in Area 2 CAD (`Inferred` from `spec-cfd-workbench-v1` §A1 and user request):** Works directly on a parametric 3D hydrofoil wing, understands hydrodynamic terms (`AR`, `S`, `b`, `c_tip`, `CL`, `−Cp_min`, `σ`, `V_takeoff`, `h/c`), and wants both direct precision CAD control and a fast, trustworthy conversational co-pilot that guides next actions, answers grounded questions, and executes multi-parameter shape intents safely with visual preview and 1-step Undo.
- **Secondary mode — Returning / Guided Learner:** Knows the riding goal they want (*"earlier takeoff"*, *"rounder tips"*, *"swept LE"*) and benefits from contextual tooltips explaining *what* a CAD control changes and *why* a next step is prioritized, without losing engineering honesty or direct-manipulation transparency.
- **Job-to-be-done:** *"Once my BYOK API key is configured, guide me through priority next actions via a calm sidebar and contextual tooltips, answer questions grounded in my live wing and local physics, and let me reshape the wing through natural-language dialog with live geometric preview, explicit property diffs, and safe single-step Undo instead of tedious manual CAD and Property Grid operations."*

### A3. Worked baseline & four canonical conversational CAD scenarios (verified ITTC 15 °C seawater arithmetic)

All worked quantities below use pinned **ITTC 7.5-02-01-03 Rev 03** 15 °C seawater (`ρ = 1026.02 kg/m³`, `ν = 1.1892 × 10⁻⁶ m²/s`, `p_v = 1.671 kPa`, `p_atm = 101.325 kPa`, `g = 9.80665 m/s²`, `1 kn = 0.514444 m/s`, system load `W = 1,050 N` for a `90 kg` rider + kit, reference depth `h_ref = 0.45 m`, `Δp = p_atm + ρ g h_ref − p_v = 104,182 Pa`).

**Baseline accepted wing (`r4` in Area 2 CAD, `foildsl "4.1"`, `tip open`):**
- Projected span `b = 915.0 mm` (`half_span = 457.5 mm`) · Projected area `S = 905.0 cm²` (`0.0905 m²`) · Aspect ratio `AR = b²/S = 9.25` · Mean chord `c̄ = 98.9 mm`
- Root chord `c_root = 122.0 mm` → Ruling 93 `TipChord.MinimumMeters = max(5.0 mm, 2% · 122.0 mm) = 5.0 mm` · Terminal tip chord `c_tip = 28.0 mm`
- Planform tips: `LE tip tangent = Free` (`R_le = ∞`), `TE tip tangent = Free` (`R_te = ∞`), `3D tip cap = Flat (open)`, `Overall span = 915.0 mm`
- Planform sweep: `Λ_le = +8.0°` · `Λ_te = −11.5°` (curved trailing edge)
- Profiles: root `cfdw-surf-105` (`10.5% t/c`, `2.4%` camber) → tip `cfdw-surf-096` (`9.6% t/c`, `2.0%` camber)
- Local analysis baseline: `V_takeoff ≈ 10.0 kn` (`CL_req = 0.860` at `1,050 N`), `22.0 kn` drop (`σ = 1.585`, `−Cp_min = 0.94`, `σ/(−Cp_min) = 1.69`, `V_crit = 28.6 kn`, `h/c_root = 3.69 < 5` carrying mandatory `A5.1` notice).

#### Scenario 1 — *"Make the tip rounder"* (also accepts *"make the top rounder"*)
- **Typed `CadEditIntentPlan` (zero raw coordinates):**
  1. `SetTipTangent { rail: "leading", kind: "Vertical" }`
  2. `SetTipRadius { rail: "leading", radiusMm: 24.0 }`
  3. `SetTipTangent { rail: "trailing", kind: "Vertical" }`
  4. `SetTipRadius { rail: "trailing", radiusMm: 10.0 }`
  5. `SetTipCap { mode: "Rounded", ratio: 1.00 }`
- **Core compilation & invariants:** Upgrades header `"4.1" → "4.2"` (`EnsureHeader42`), inserts local tip knot if `N = 4`, places `η_{N-2} = η_{N-1} = 1.0` with `"<tip-id>" vertical` handles solving exact `R_le = 24.0 mm` and `R_te = 10.0 mm`. Preserves `c_tip = 26.0 mm ≥ 5.0 mm` (`TipChord.MinimumMeters`), `Projected span = 915.0 mm`, computes `Overall span (with cap) = 917.5 mm` (`COPY-942`), updates `Area: 905.0 → 898.6 cm²`, `AR: 9.25 → 9.32`, passes `Geometry.Assess` (`GeometryStatus.Certified`), and appends `COPY-941` disclosure for Area 3 VLM/strip.
- **Refusal & repair path:** If a user requests an infeasible radius (e.g., *"make the tip radius 95 mm"*), Core refuses atomically with `DSL-TIP-RADIUS-BOUNDS` (`COPY-938`), names the exact max feasible radius (`46.8 mm` at current tip chord and span), keeps `r4` byte-identical, and exposes a 1-click **`Use 46.8 mm`** repair action right inside the dialog preview card.

#### Scenario 2 — *"Make the AR 10"*
- **Typed `CadEditIntentPlan`:**
  1. `SetDrivingDimension { dimension: "AspectRatio", value: 10.00, unit: "dimensionless", holdPolicy: "HoldSpan" }`
- **Explicit Hold-Policy Governance (editable before Apply):** Because `AR = b² / S` has two degrees of freedom, the preview card surfaces the explicit hold policy as a live 3-choice selector before Apply (default **`Hold Span`**, labeled `Inferred` until confirmed):
  - **`Hold Span (915.0 mm)` [default]:** `b = 915.0 mm` (`Δb = 0.0 mm`, `Preserved`), `S = b² / 10.00 = 837.2 cm²` (`−7.5%`), uniform chord scale `0.9251×` → `c_root = 112.9 mm`, `c_tip = 25.9 mm ≥ 5.0 mm`, `c̄ = 91.5 mm`, `V_takeoff: 10.0 → 10.4 kn` (`+0.4 kn`, disclosed honestly).
  - **`Hold Area (905.0 cm²)`:** `S = 905.0 cm²` (`Preserved`), `b = √(10.00 · 0.0905) = 951.3 mm` (`+36.3 mm`), `c_root = 117.3 mm`, `c_tip = 26.9 mm ≥ 5.0 mm`, `V_takeoff` remains `10.0 kn`.
  - **`Hold Root Chord (122.0 mm)`:** `c_root = 122.0 mm` (`Preserved`), `b = 989.1 mm` (`+74.1 mm`), `S = 978.3 cm²`, `c_tip = 28.0 mm`, `V_takeoff: 10.0 → 9.6 kn`.
- **Refusal path:** If the requested AR (e.g., `AR = 22.0` under `HoldSpan`) drives `c_tip < TipChord.MinimumMeters`, Core refuses with `DSL-TIP-CHORD-MIN` and suggests either switching to `HoldArea` or capping `AR` at the feasible ceiling.

#### Scenario 3 — *"I need more lift at lower speeds for earlier takeoff — adjust the profile while keeping the span and AR"*
- **Typed `CadEditIntentPlan`:**
  1. `TuneSectionProfile { stationScope: "root-mid", etaRange: [0.00, 0.70], mode: "CatalogReplace", profileId: "cfdw-surf-118", holdSpanAndAr: true, targetSpeedKn: 9.2 }`
  2. `TuneSectionProfile { stationScope: "tip", etaRange: [1.00, 1.00], mode: "CatalogReplace", profileId: "cfdw-surf-105", holdSpanAndAr: true }`
  *(Alternate path when user specifies a custom camber delta on an existing section: `mode: "ConstrainedCamberFit"` producing a `Modified` Profile revision checked against `MaxCstResidual = 6.5 × 10⁻⁴ c`, `COPY-921`.)*
- **Core compilation, strict invariants & live local physics check:**
  - Enforces exact planform invariance: `ΔSpan = 0.0 mm` (`915.0 mm`), `ΔArea = 0.0 cm²` (`905.0 cm²`), `ΔAR = 0.00` (`9.25`), `c_tip = 28.0 mm` — all tagged **`Preserved`** in the Before→After diff.
  - Verifies both profiles exist in admitted `GEN` / `My sections` (`cfdw-surf-118` root `11.8% t/c`, `3.4%` camber; `cfdw-surf-105` tip `10.5% t/c`, `2.4%` camber) and pass `MaxCstResidual ≤ 6.5 × 10⁻⁴ c`.
  - Runs local `PanelMethod` + `ProductWingMethod` (`VortexLattice` + `StripCoupler`) at takeoff (`9.2 kn`) and high-speed drop (`22.0 kn`) before Apply:
    - Attached-flow `CL_max` limit shifts `0.86 → 1.02` (carrying mandatory `ANA-05`: *"attached-flow polar limit, not measured stall; pumping not modelled"*).
    - Estimated takeoff speed improves `10.0 → 9.2 kn` (`−0.8 kn` at `1,050 N`, 15 °C salt).
    - **Honest trade-off disclosure (`LAB-01` clean):** High-speed `22.0 kn` suction peak increases `−Cp_min: 0.94 → 1.14`, narrowing cavitation screening margin `σ/(−Cp_min): 1.69 → 1.39` (`V_crit: 28.6 → 25.9 kn`, `h_ref = 0.45 m`) and increasing wing-only profile drag by `+4.2%` at `18 kn`.
  - Live **2D Foil Section overlay** shows dashed baseline (`cfdw-surf-105`) vs solid proposed (`cfdw-surf-118`) camber curve.

#### Scenario 4 — *"Make the outline more swept in leading edge and more straight in trailing edge"*
- **Typed `CadEditIntentPlan`:**
  1. `AdjustRailSweep { rail: "leading", sweepDeltaDeg: +6.5, outerCurvatureBias: +0.18, preserveRootTangent: true, preserveMinTipChord: true }`
  2. `AdjustRailSweep { rail: "trailing", sweepDeltaDeg: +8.5, straightenFactor: 0.72, preserveRootTangent: true, preserveMinTipChord: true }`
- **Core compilation & invariants:**
  - Deterministic rail editor shifts outer `leading` CVs aft (`Λ_le: +8.0° → +14.5°`) while keeping root G1 mirror lock (`GEO-11`) intact, and linearly relaxes interior `trailing` CVs toward a straight chord line from root TE to tip TE (`Λ_te: −11.5° → −3.0°`, TE linearity `0.42 → 0.91`).
  - Runs spanwise-local positive-chord certification (`Bernstein.CertifyPositiveChord`, `spec-rounded-wing-tips` §A5) across all `η ∈ [0, 1]` and enforces `c_tip = 24.5 mm ≥ 5.0 mm` (`TipChord.MinimumMeters`).
  - Preserves `Projected span = 915.0 mm`, computes exact `Area: 905.0 → 892.4 cm²`, `AR: 9.25 → 9.38`, and renders the **live Planform ghost-baseline vs proposed morph overlay** on the graphite viewport.
- **Refusal path:** If excessive LE sweep crosses the straightened TE rail (`trailing(η) − leading(η) ≤ 0` or `c_tip < 5.0 mm`), Core refuses atomically with `DSL-EDGES-CROSS` or `DSL-TIP-CHORD-MIN`, displays the crossing marker in `{colors.danger-viewport}`, and offers a bounded feasible-sweep repair without mutating `r4`.

### A4. Explicit non-goals

- **No LLM-authored geometry coordinates, B-spline knots, meshes, forces, or scores (`COMMIT-04`, `ADR-0002`, `ADR-0010`).**
- **No silent auto-apply:** Every conversational CAD edit MUST show a live preview + Before→After property diff and wait for explicit user **Apply** (`Accept = Apply`).
- **No unprompted modal tour or nagging tooltips when no API key is configured (`AI-01`).**
- **No duplication of Wave 13B's greenfield `FoilReq 1.0` / `grill-me` workflow** — users wanting to design a brand-new wing from a blank riding brief are deep-linked to `New AI-guided design` (`Notebook`).
- **No executing Area 4/5 OpenFOAM/SU2 runs, mutating Queued Experiments, or running shell commands from the CAD Assistant (`COMMIT-05`, `UX-17`).**
- **No `LAB-01` forbidden superlatives** (`best`, `recommended`, `optimized`, `certified`, `cavitation-free`, `ventilation-safe`, unqualified `validated`/`converged`) anywhere in sidebar labels, tooltip titles, next-action chips, or assistant prose.
- **No live OS screen-reader validation track** (NVDA / VoiceOver / Narrator excluded per standing operator directive; WCAG 2.2 AA visual contrast, keyboard traversal, focus visibility, and target sizing remain built-in structural floors).

### A5. Conceptual Domain Model & Persistence Grain (DM1–DM18 — decided before UX & UI)

**Bounded context:** `GuidedCadAssistance` (sub-module of `Assistance`, referencing `Design` by `AcceptedId`/`SurfaceHash`, `Analysis` by `RunKey`, and `Profile catalog` by immutable `ProfileId` — zero shadow geometry store).

| Entity / Value | Kind | Grain ("one row is exactly one …") | Primary key / identity | History & persistence rule | Measures & additivity |
|---|---|---|---|---|---|
| **`GuideContextSnapshot`** | Derived read-only value (never stored) | One deterministic inspection of the active project's current `AcceptedId`, `FoilDSL` version, tip mode, tip chord margin, local `AnalysisRun` freshness, `GoalState` coverage, and `Export` readiness | `(acceptedId, surfaceHash, latestRunKey?)` | Recomputed deterministically in Tier-0 C# on revision/analysis/area change; **never persisted** (DM7 — derive, don't store). | Open hint count: additive |
| **`NextActionHint`** | Derived value (never stored) | One prioritized, actionable engineering next step derived from `GuideContextSnapshot` | `hintId` (stable enum key, e.g., `tip-round-flat`, `check-takeoff-speed`, `run-vlm-sweep`, `stale-analysis-refresh`, `verify-tip-chord`) | Computed deterministically in Tier-0 C# (0 LLM tokens); dismissal state ("Hide completed / Dismiss for session") is ephemeral session UI state, never written to `.cfdw.json`. | Priority rank `1..N`: non-additive |
| **`ContextualTooltipCard`** | Derived UI anchor value (never stored) | One contextual coachmark bound to a named CAD control (`targetControlId`, e.g., `prop:tip-radius`, `prop:ar`, `canvas:planform`, `rail:analysis`) carrying `whyText`, `hintId`, and quick actions (`Edit with AI`, `Open control`, `Ask AI why`) | `(targetControlId, hintId)` | Enabled only when `HasApiKey && IsEvaluatedForProposals` and user tooltip toggle is On; persisted preference `showGuidedTooltips` lives in installation-local `AssistantSettings` (never in `.cfdw.json`). | Count of visible pins: additive |
| **`AssistantConversationTurn`** | Session-scoped append-only value | One user utterance + deterministic validation receipt + grounded Q&A answer or `CadEditIntentPlan` preview in the Guided Sidebar | `turnId` (UUID v4) + `baseAcceptedId` + `payloadSha256` | Kept in memory per open project session; outbound wire metadata (`requestId`, `payloadSha256`, `modelId`, `usage`, `durationMs`, `verdict`) appends to installation-local `assistant-audit.jsonl` (`AI-04`). Never silently alters `.cfdw.json`. | `promptUtf8Bytes`, `durationMs`, `usageTokens?`: additive when recorded (`null` → `"Not recorded"`) |
| **`CadEditIntentPlan`** | Transient validated proposal entity (`COMMIT-04` `geometry-edit`) | One ordered list of typed `TypedCadOperation[]` compiled against a pinned `baseAcceptedId` into a transient `GeometryEditDraft`, with computed `BeforeAfterDiffRow[]` and optional local physics delta | `proposalId` (UUID v4) + `baseAcceptedId` + `proposedSurfaceHash` | Strictly transient until explicit user **Apply** (`Accept = Apply`), which commits one standard CAD `DesignRevision` (`r(N+1)`) onto the single `AuthoringSession` undo stack. If `currentAcceptedId != baseAcceptedId`, Apply is disabled (`COPY-904`, `BaseDriftDetected = true`). | `operationCount`: additive; `deltaSpan`, `deltaAr`, `deltaArea`, `deltaVTakeoff`: non-additive (precomputed by Tier-0 C#) |
| **`TypedCadOperation`** | Closed discriminated union inside `CadEditIntentPlan` | One deterministic CAD Core command (`SetTipTangent`, `SetTipRadius`, `SetTipCap`, `SetDrivingDimension`, `TuneSectionProfile`, `AdjustRailSweep`, `ChannelDelta`, `AddStation`, `RemoveStation`, `AssignProfile`, `LockChange`) | Ordinal index inside `CadEditIntentPlan` | Zero raw coordinates, knots, meshes, or forces. Every field carries `ProvenanceTag` (`Stated` · `Inferred` · `Defaulted` · `Preserved`). | Parameter deltas: non-additive |

**Key Domain Invariants:**
1. **Single geometric authority (`ADR-0002`):** `CadEditIntentPlan` compiles into the exact same `FoilDSL` AST / `AuthoringSession` edit path as manual Property Grid and CV edits. Undo (`Ctrl/Cmd+Z`) after Apply restores the byte-identical prior `DesignRevision` (including `"4.2" → "4.1"` header revert when a tip-rounding edit upgraded the file).
2. **Zero invented numbers (`AI-03`):** Every numeric value shown in Q&A prose or Before→After commentary is precomputed by Tier-0 C# (`WingEstimates`, `Planform.TipRadiusMeters`, `PanelMethod`, `VortexLattice`/`StripCoupler`) into `solver_context`; `AssistantValidators.CheckUnsupportedNumeral` withholds any LLM response containing an ungrounded numeral.
3. **Zero silent clamping (`AI-02`):** Out-of-bounds parameters (e.g., `R_le > maxFeasible`, `c_tip < TipChord.MinimumMeters`, crossing rails, unknown section ID) refuse deterministically with exact error codes (`DSL-TIP-RADIUS-BOUNDS`, `DSL-TIP-CHORD-MIN`, `DSL-EDGES-CROSS`, `CAT-SECTION-UNKNOWN`) and offer explicit 1-click user-triggered repair options.

### A6. LOA Archetype & Tier Allocation

- **LOA Archetype:** **Archetype C (Tool-Mediated Constructor)** for Conversational CAD Edits + **Archetype B (Grounded Retrieval Explainer)** for Q&A, fronted by **Tier-0 Deterministic Guidance**.
- **Single-endpoint compliance (`AI-04`):** Reuses the installation's single configured endpoint (`AssistantSettings.EndpointUrl`) and `AI-06` eval-gated model (`EvalThresholdsVersion 2.1`).

| Capability | Tier | Authority & Guardrails |
|---|---|---|
| **Next-Action Ranking (`GuideContextSnapshot` → `NextActionHint[]`) & Tooltip Anchoring** | **Tier 0 (Deterministic C#, 0 tokens)** | Pure deterministic rules over live `DesignRevision`, `TipMode`, `TipChord`, `AnalysisRun` freshness, and `GoalState`. Instant (`< 10 ms`), deterministic, zero token cost. |
| **CAD Command Compilation, Geometry Assessment & Local Physics Preview** | **Tier 0 (Deterministic C#, 0 tokens)** | `FoilSource`, `ChannelEdits`, `ChordDimension`, `Planform.TipRadiusMeters`, `Geometry.Assess`, `Bernstein.CertifyPositiveChord`, `PanelMethod`, `VortexLattice`, `StripCoupler`. Sole geometric and numerical authority. |
| **Natural-Language Intent Parsing (`CadEditIntentPlan`), Contextual Q&A & "Ask AI why"** | **Tier 2 (Single-Endpoint BYOK LLM)** | `AI-06` Eval Suite v2.1 gate, `PromptRedactor` (`4,096 B` / `32,768 UTF-8 B` caps, `<<<CFDW_QUOTED_DATA` fencing), `AI-04` byte-exact Consent Preview, `AI-03` numeral grounding, `Lab01CopyLint`, `ForbiddenGeometryOrPhysicsFields` refusal. |

### A7. Falsifiable user stories & acceptance criteria (Gherkin)

**`GAI-01` — Guided Sidebar & Deterministic Next Actions hydrate cleanly on BYOK key**
- **Given** no BYOK API key is configured (`AI-01`), **when** I open Area 2 CAD or toggle the Guided AI Sidebar, **then** zero contextual AI tooltips appear on the canvas, all manual CAD and Property Grid controls work identically, the sidebar renders the honest no-key card (`COPY-871` / `COPY-947`) with **Configure key**, and zero network requests are made.
- **Given** a configured and `AI-06`-evaluated BYOK key and an open `foildsl "4.1"` wing with flat-cut tips (`tip open`) and stale local analysis, **when** I view the Guided AI Sidebar **`Guide`** tab, **then** within `≤ 100 ms` (0 LLM tokens) it lists deterministic, `LAB-01`-clean **`Priority next steps`** ranked by current wing state (e.g., `1. Check tip chord & round wing tips`, `2. Evaluate takeoff speed at 90 kg`, `3. Tune section or planform sweep`, `4. Queue local VLM sweep`), each offering 1-click **`Open manually`**, **`Spotlight control`**, and **`Do with AI`**.

**`GAI-02` — Contextual Tooltips / Coachmarks explain controls without obstructing CAD work**
- **Given** an active BYOK key and `Tooltips: On` in the CAD viewport navbar/sidebar header, **when** I hover, focus, or pin a guided control anchor (e.g., `Tip` Property Grid group, `Aspect ratio` readout, `Planform` rail, or `Analysis` rail entry), **then** a crisp contextual tooltip card (`ContextualTooltipCard`) renders clear of the focused geometry handle (never occluding active selection per `DESIGN.md` §12 floats-and-focus rule), explains *what* the control changes and *why* it is prioritized for this wing, and offers 1-click **`Do with AI`**, **`Ask AI why`**, **`Open control`**, and **`Dismiss`** (`Escape` closes and restores focus).
- **Given** `Tooltips: Off` (the user toggles tooltips off), **when** I work in CAD, **then** zero tooltip pins render on the viewport or inspector while the Guided Sidebar remains fully usable.

**`GAI-03` — Grounded Q&A Helper over live wing geometry, local physics, and hydrofoil KB**
- **Given** an open wing with local VLM/strip + `PanelMethod` results and an evaluated BYOK key, **when** I ask in the **`Ask`** tab *"Why is takeoff speed 10.0 kn and how much cavitation margin do I have at 22 kn?"* and consent via `AI-04`, **then** the answer cites only numerals present in live `solver_context` (`10.0 kn`, `1,050 N`, `905.0 cm²`, `22.0 kn`, `σ = 1.585`, `−Cp_min = 0.94`, `σ/(−Cp_min) = 1.69`, `V_crit = 28.6 kn`) plus verified `KnowledgeCorpus` IDs (`kb:cavitation-screen`, `kb:takeoff-cl`), includes mandatory `A5.1` (`h/c_root = 3.69 < 5`) and `A5.4` ventilation non-modelling disclosures, and passes `Lab01CopyLint`.
- **Given** an LLM Q&A response that invents an ungrounded numeral (e.g., `"stall angle 19.4°"`) or emits a `LAB-01` forbidden claim (e.g., `"cavitation-free"` or `"recommended"`), **when** `AssistantValidators` checks it, **then** the prose is **Withheld** (`COPY-906` / `COPY-959`) naming the exact violation while the live local readouts remain visible and unaffected.

**`GAI-04` — Conversational CAD Edit: *"Make the tip rounder"* (`FoilDSL 4.2` + Ruling 93)**
- **Given** accepted `foildsl "4.1"` revision `r4` (`tip open`, `c_tip = 28.0 mm`, `c_root = 122.0 mm`), **when** I submit *"Make the tip rounder"* (or *"Make the top rounder"*) in the **`Edit Wing`** tab and approve `AI-04` consent, **then** Core compiles `SetTipTangent(Vertical)` + `SetTipRadius(LE=24.0 mm, TE=10.0 mm)` + `SetTipCap(Rounded, 1.00)` with zero raw LLM coordinates, renders the ghost baseline vs proposed rounded-tip outline live on the SVG Planform canvas, displays Before→After diff rows (`FoilDSL 4.1 → 4.2`, `LE R: ∞ → 24.0 mm`, `TE R: ∞ → 10.0 mm`, `Tip cap: Flat → Rounded 1.00`, `Overall span: 915.0 → 917.5 mm`, `c_tip: 28.0 → 26.0 mm ≥ 5.0 mm`), and clicking **Apply Change** commits `r5` atomically as 1 Undo step (`Undo` restores byte-identical `r4` with header `"4.1"`).
- **Given** a prompt requesting an infeasible tip radius (`95 mm`), **when** Core validates the plan, **then** **Apply Change** stays disabled, the refusal card shows `DSL-TIP-RADIUS-BOUNDS` (`COPY-938`) with exact max feasible radius (`46.8 mm`) and a 1-click **`Use 46.8 mm`** repair button, and `r4` remains untouched.

**`GAI-05` — Conversational CAD Edit: *"Make the AR 10"* (Driving Dimension + Explicit Hold Policy)**
- **Given** accepted `r4` (`b = 915.0 mm`, `S = 905.0 cm²`, `AR = 9.25`), **when** I submit *"Make the AR 10"*, **then** Core emits `SetDrivingDimension(AspectRatio = 10.00)` with a live **Hold policy** toggle in the preview (`Hold Span` [default] / `Hold Area` / `Hold Root Chord`), switching the hold policy recomputes exact `b`, `S`, `c_root`, `c_tip`, `V_takeoff`, and live SVG planform overlay deterministically in `< 50 ms` (0 extra LLM tokens), verifies `c_tip ≥ TipChord.MinimumMeters`, and **Apply Change** commits `r5` as 1 Undo step.

**`GAI-06` — Conversational CAD Edit: *"More lift at lower speeds for earlier takeoff — adjust the profile while keeping the span and AR"***
- **Given** accepted `r4` (`b = 915.0 mm`, `S = 905.0 cm²`, `AR = 9.25`, `cfdw-surf-105` → `cfdw-surf-096`), **when** I submit *"I need more lift at lower speeds for earlier takeoff — adjust the profile while keeping the span and AR"*, **then** Core compiles `TuneSectionProfile` using admitted `GEN` profiles (`cfdw-surf-118` root-mid, `cfdw-surf-105` tip) with `holdSpanAndAr = true`, proves `ΔSpan = 0.0 mm`, `ΔArea = 0.0 cm²`, and `ΔAR = 0.00` (all tagged **`Preserved`**), updates the live **2D Foil Section overlay** (ghost vs proposed camber), runs local `PanelMethod` + VLM/strip preview showing `V_takeoff: 10.0 → 9.2 kn` with mandatory `ANA-05` (*"attached-flow polar limit, not measured stall; pumping not modelled"*) and honest `22.0 kn` cavitation/drag trade-off (`−Cp_min: 0.94 → 1.14`, `V_crit: 28.6 → 25.9 kn`), and **Apply Change** commits `r5` as 1 Undo step.

**`GAI-07` — Conversational CAD Edit: *"Make the outline more swept in leading edge and more straight in trailing edge"***
- **Given** accepted `r4` (`Λ_le = +8.0°`, `Λ_te = −11.5°`), **when** I submit *"Make the outline more swept in leading edge and more straight in trailing edge"*, **then** Core compiles `AdjustRailSweep(leading, +6.5°)` + `AdjustRailSweep(trailing, straighten 0.72)`, proves spanwise-local positive chord (`Bernstein.CertifyPositiveChord`) and `c_tip = 24.5 mm ≥ 5.0 mm`, keeps root G1 mirror continuity (`GEO-11`), renders dashed baseline vs solid swept/straightened outline live on the Planform canvas, and **Apply Change** commits `r5` as 1 Undo step.

**`GAI-08` — Base-Revision Drift Guard, `AI-04` Payload Inspection & Single-Step Undo Atomicity**
- **Given** an open `CadEditIntentPlan` preview pinned to `r4`, **when** the user makes a manual CAD edit creating `r5` before applying the AI preview, **then** `BaseDriftDetected` triggers immediately, **Apply Change** disables with `COPY-904`, and **`Refresh over current revision (r5)`** re-compiles the typed plan over `r5` cleanly.
- **Given** any pending AI request, **when** I click **`Inspect redacted payload (AI-04)`**, **then** I see the byte-exact UTF-8 payload, exact byte count (`/ 32,768 B`), SHA-256 hash, redaction counters (`COPY-898`), and `<<<CFDW_QUOTED_DATA` fencing before anything leaves the machine.
- **Given** an applied conversational CAD edit (`r4 → r5`), **when** I click **`Undo Last AI Edit`** (or press `Ctrl/Cmd+Z`), **then** every mutated parameter (planform rails, tip mode/header, profiles, derived estimates) reverts atomically to byte-identical `r4`.

### A8. Non-functional requirements (ISO/IEC 25010)

| Attribute | Measurable requirement |
|---|---|
| **Functional suitability** | 100% of conversational CAD edits map to closed `TypedCadOperation[]` with 0 raw coordinates/knots/forces; 0 `LAB-01` forbidden claims; 0 ungrounded numerals pass `AI-03`; 100% single-step Undo fidelity. |
| **Performance efficiency** | Deterministic `GuideContextSnapshot` + `NextActionHint[]` refresh `≤ 10 ms`; local preview compilation + SVG morph render `≤ 100 ms` (hold-policy toggles `< 50 ms`, 0 LLM tokens); local `PanelMethod` + VLM/strip profile lift preview `≤ 2.5 s` p95 on reference desktop; HTML mockup `< 250 KB` uncompressed, `0` external network requests. |
| **Security & privacy** | Reuses `OsCredentialStore` (zero secrets in files/logs/env), single configured endpoint (`AI-04`), `PromptRedactor` (`4,096 B` / `32,768 UTF-8 B` caps + `COPY-899` truncation marker + `<<<CFDW_QUOTED_DATA` delimiter neutralization), `AI-06` `EvalThresholdsVersion 2.1` lockout, and append-only local `assistant-audit.jsonl`. |
| **Reliability** | Network/401/429/timeout/cap errors leave accepted revision `rN` and all manual CAD tools 100% intact; mid-preview manual edits trigger `BaseDriftDetected` cleanly without corrupting the revision graph. |
| **Usability** | User reaches any of the 4 canonical conversational CAD edits in `≤ 2` actions (click starter chip or type + Send → review diff → Apply); tooltips toggle off in 1 click and dismiss via `Escape`. |
| **Compatibility & Portability** | Windows (x64/ARM64) and macOS (ARM64/x64) Avalonia; Light, Dark, and High-Contrast themes resolve 100% via `DESIGN.md` tokens (`0` new theme brushes). |

### A9. Applicable governance lenses

- [x] **Quality attributes / NFRs** — walked in §A8.
- [x] **Threat model (STRIDE)** — prompt injection fenced in `<<<CFDW_QUOTED_DATA`, raw coordinate/force injection blocked by `AssistantValidators`, base-revision drift blocked by `baseAcceptedId` hash pin, single-endpoint egress redacted & user-consented (`AI-04`), OS credential store only (`AI-01`).
- [x] **Privacy & data governance** — zero OS paths/usernames/hostnames/DRC attributions in outbound prompts or proof artifacts; no cloud accounts or telemetry.
- [x] **Accessibility** — WCAG 2.2 AA visual contrast (`≥ 4.5:1` text, `≥ 3.0:1` UI controls & graphite viewport focus `{colors.focus-ring-viewport}`), keyboard navigation, modal focus traps, `≥ 32 px` dense targets (`≥ 24 px` floor), non-color-alone diff/status cues, and `prefers-reduced-motion` path (live OS screen-reader runs excluded per standing operator directive).
- [x] **Observability** — every LLM call appends `AssistantAuditEntry` (`requestId`, `payloadSha256`, `modelId`, `usage` or `"Not recorded"`, `durationMs`, `consentAction`, `verdict`); deterministic Tier-0 next-action and CAD compile timings recorded locally without telemetry.

---

## Part B — UX specification

*How it **works** — information architecture, user flows, and wireframe skeleton beneath the visual surface. Owner: UX Researcher / Information Architect (gated behind Part A).*

### B1. Information architecture (fits Area 2 CAD shell — zero duplicate areas)

```text
CFD-Workbench Area 2 CAD Shell (Ruling 277 unified ActivityRail)
├── Left Activity Rail (compact: Setup · CAD [active] · Analysis · Experiment · Run · Results · Export | Solver · Settings)
├── Center CAD Viewport & Compact Property Strip (dominant focal surface, graphite #17272c)
│   ├── Top CAD Sub-bar: Foil file/rev badge (r4 · FoilDSL 4.1/4.2) · View Switcher (Planform + Section · Planform · 3D Loft) ·
│   │   [Tooltips: On/Off] toggle · [AI Assistant] sidebar toggle (shows Key Set / No Key badge)
│   ├── Main Spatial Canvas (graphite #17272c):
│   │   ├── Planform View (live SVG B-spline LE/TE rails, tip tangents, dashed Ghost Baseline vs solid Proposed Preview,
│   │   │   curvature/crossing markers, anchored Contextual Tooltip Coachmark pins when enabled)
│   │   └── Synchronized 2D Foil Section Strip (root & tip CST contours, dashed baseline vs solid proposed camber/t/c)
│   └── Compact Live Wing Summary Bar (Span · Area · AR · Root/Tip Chord · LE/TE Tip R · Takeoff est. · Geometry status)
└── Right Collapsible Guided AI Assistant Sidebar (380 px default, collapses cleanly to 0 px)
    ├── Sidebar Header: Title + Model/Eval status chip + Tooltips toggle + Collapse (×)
    ├── 3-Tab Segmented Role Tablist (`role="tablist"`, arrow-key operable):
    │   ├── Tab 1: Guide (Next Actions) — deterministic Tier-0 ranked checklist + spotlight pin + 1-click "Do with AI" / "Manual"
    │   ├── Tab 2: Ask (Q&A Helper) — grounded chat over live wing + local solvers + KB IDs + AI-03 honesty / withheld banner
    │   └── Tab 3: Edit Wing (Conversational CAD) —
    │       ├── 4 Canonical Example Chips (Rounder tip · AR 10 · Earlier takeoff keep span/AR · Swept LE / straight TE)
    │       ├── Conversational Turn Stream:
    │       │   ├── Typed Operation Plan list (0 raw coordinates, provenance chips)
    │       │   ├── Optional Hold-Policy inline selector (when applicable, e.g. AR 10)
    │       │   ├── Before -> After Property Sheet Diff Table (with Stated / Derived / Preserved badges)
    │       │   ├── Local Physics Trade-Off & Honesty Note (A5.1 / A5.4 / ANA-05 / COPY-941)
    │       │   └── Action Bar: [Apply Change (1 Undo)] · [Inspect Payload (AI-04)] · [Discard] (+ [Undo Last AI Edit])
    │       └── Prompt Composer (free-text CAD edit input + Send / Ctrl+Enter)
    └── Footer Status Strip (shared shell status bar: last report, revision rN, Undo stack indicator)
```

### B2. User flows (happy, alternate, error, and recovery paths)

```mermaid
flowchart TD
    openCad([Area 2 CAD Open<br/>Accepted Revision r4]) --> keyGate{BYOK Key Set &<br/>AI-06 Eval v2.1 Passed?}

    keyGate -->|No Key| noKey[Sidebar: Honest AI-01 Card<br/>Zero Canvas Tooltips<br/>Manual CAD 100% Active]
    noKey -->|Configure key| settings[Assistant Settings + AI-06 Eval] --> keyGate

    keyGate -->|Unevaluated Model| evalLock[AI-06 Lockout Banner<br/>Run Eval Suite v2.1] --> settings

    keyGate -->|Ready| hydrate[Hydrate Tier-0 GuideContextSnapshot<br/>Rank Priority Next Steps 0 tokens<br/>Optional Contextual Tooltips Ready]

    hydrate --> userPath{User Action}

    userPath -->|Click Next Action or<br/>Tooltip Coachmark| tipChoice{Action on Hint}
    tipChoice -->|Open manually| manualFocus[Focus Exact Property Grid Row<br/>or Switch Area via Rail]
    tipChoice -->|Ask AI why| qaConsent
    tipChoice -->|Do with AI| prefillEdit[Prefill Edit Wing Dialog] --> editConsent

    userPath -->|Ask Question in Ask Tab| qaConsent{AI-04 Consent &<br/>PromptRedactor Check}
    qaConsent -->|Declined / Cap / Error| netErr[Inline Actionable Error<br/>Manual CAD Untouched]
    qaConsent -->|Approved| qaEval[BYOK Answer + AI-03 Numeral Check<br/>+ LAB-01 Lint + KB Citations]
    qaEval -->|Ungrounded Numeral or LAB-01 Hit| qaWithheld[Withheld Banner COPY-906<br/>Local Readouts Remain Visible]
    qaEval -->|Passed| qaShown[Render Grounded Answer<br/>with Cited Metric & KB Chips]

    userPath -->|Submit CAD Edit Prompt<br/>e.g. Round tip / AR 10 / Lift / Sweep| editConsent{AI-04 Consent &<br/>PromptRedactor Check}
    editConsent -->|Declined / Cap / Error| netErr
    editConsent -->|Approved| compile[BYOK -> CadEditIntentPlan<br/>Tier-0 Core Compile + Geometry.Assess<br/>+ TipChord + Local Physics Check]

    compile -->|Refused: DSL-TIP-RADIUS-BOUNDS /<br/>DSL-TIP-CHORD-MIN / DSL-EDGES-CROSS| refused[Refusal Banner + Exact Bound<br/>+ 1-Click Feasible Repair Link<br/>r4 Byte-Identical · Apply Disabled]
    refused -->|Click Use Max Feasible| compile
    refused -->|Discard| hydrate

    compile -->|Geometry Checked| preview[Live Canvas Ghost vs Proposed Morph<br/>+ Before->After Property Diff<br/>+ Hold Policy / Trade-off Disclosures]
    preview --> driftCheck{Did Base Revision<br/>Move Manually?}
    driftCheck -->|Yes: Base Drift| driftBanner[Apply Disabled COPY-904<br/>Offer Refresh Over Current rN]
    driftBanner -->|Refresh| compile
    driftCheck -->|No| decision{User Decision}
    decision -->|Discard| discard[Clear Preview Overlay<br/>r4 Unchanged · 0 Undo Added]
    decision -->|Apply Change| commit[Commit r5 Atomically 1 Undo Step<br/>Update Properties & Recompute Guide Hints]
    commit --> undoCheck{User Clicks Undo / Ctrl+Z?}
    undoCheck -->|Yes| revert[Restore Byte-Identical r4<br/>incl. FoilDSL 4.1 Header]
    undoCheck -->|No| hydrate
```

### B3. Falsifiable UX acceptance criteria

- **`UX-GAI-1` (Zero obstruction):** Collapsing the Guided AI Sidebar or toggling `Tooltips: Off` immediately restores full-width CAD viewport area; active tooltips never cover the currently selected control vertex or focused input (`DESIGN.md` §12 floats-and-focus contract).
- **`UX-GAI-2` (Single-glance verification before Apply):** Every conversational CAD edit simultaneously displays (a) the typed operation list, (b) the ghost-vs-proposed geometry overlay on the canvas, and (c) the tabular Before→After property diff with explicit `Stated` / `Derived` / `Preserved` badges before the user commits.
- **`UX-GAI-3` (Zero-token hold-policy exploration):** On under-constrained driving-dimension prompts like *"Make the AR 10"*, toggling `Hold Span` / `Hold Area` / `Hold Root Chord` updates the canvas overlay and diff table deterministically in `< 50 ms` without re-invoking the LLM.
- **`UX-GAI-4` (Honest recovery on every failure):** Every hard state (`no-key`, `base-drift`, `refused-floor`, `withheld-lab01`) renders an in-place explanation and a concrete next action (`Configure key`, `Refresh over r5`, `Use 46.8 mm`, `Inspect local readouts`), never a dead end or silent fallback.
- **`UX-GAI-5` (1-step reversible Apply):** Applying a conversational CAD edit increments the accepted revision (`r4 → r5`) and enables `Undo Last AI Edit`; clicking Undo restores exact `r4` parameters, SVG geometry, and `FoilDSL` version in 1 step.

---

## Part C — UI specification (`U1–U20` + `TQ1–TQ12`)

*How it **looks** — UI Archetype Signature, token bindings, component states, AI-UX patterns, and proposed copy rows. Owner: UX Craft (gated behind Part B).*

### C1. UI Archetype Signature (auto-selected from JTBD)

- **Archetype:** Extends CFD-Workbench's canonical **G1 · `ParametricWorkbench`** (`DESIGN.md:29`) with a collapsible **D-series Persistent Guided Side-Rail** (`Guide · Ask · Edit Wing`) and **A-series Staged Consent/Diff Review** inside the CAD workspace:
  ```
  ParametricWorkbenchWithGuidedCopilot {
    Type:Configurator+Authoring; Arch:SpatialBounded; Layout:ViewportWorkbench+CollapsibleSideRail;
    Density:Compact; Nav:ActivityRail+TaskTabs+CommandPalette; Viewport:DesktopBound;
    Input:PrecisionPointer+SpatialGestures+KeyboardFirst; Color:DarkAdaptive; Type:Utilitarian;
    Depth:Diegetic3D+FlatChrome; Sync:LocalFirst+AsyncAssistant; Persistence:LocalDevice;
    Feedback:OptimisticPreview+ConfirmedCommit; Motion:Micro; Pacing:UserDriven; Transition:HardCut;
    A11y:WCAG_2.2_AA+ReducedMotion;
    x-platform:"cross-platform"; x-framework:"avalonia";
  }
  ```
- **JTBD → Archetype rationale (G9):** Spatial CAD inspection and baseline-vs-proposed outline comparison are **parallel/visual** (dominant center graphite viewport `#17272c`), while next-action guidance, Q&A, and conversational CAD edit confirmation are **serial/structured** (collapsible right-hand Guided AI Sidebar). Keeping both visible side-by-side eliminates modal context switches while allowing the designer to collapse the sidebar at will.
- **Triggered standards union:** **UI-T1** (expert quantitative CAD `TQ1–TQ12`) + **UI-T3** (AI surface HAX `G1/G2/G7/G8/G9/G10/G11/G16/G17` + Shape-of-AI Wayfinders, Tuners, Governors, Trust builders, Identifiers) + **UI-T4** (native Avalonia Windows & macOS desktop target — HTML mockup is direction/ergonomics proof only; native Avalonia proof pack required at build time). **UI-T2** does not fire (zero generated raster assets).

### C2. Token discipline, complete states (`U9`), and motion (`U10`)

- **Token authority:** 100% mapped to existing `DESIGN.md` frontmatter tokens (Light, Dark, High-Contrast; graphite `#17272c` viewport across Light & Dark; single teal accent `#006c67` Light / `#88d8c6` Dark / `#ffee58` High-Contrast; graphite overlays strictly use `--viewport-ink`, `--viewport-mute`, `--foil`, `--foil-edge`, `--station`, `--focus-ring-viewport`, `--warning-viewport`, `--danger-viewport`). Zero off-token colors, zero new Avalonia theme brushes.
- **Complete component states (8 hard states exercised interactively in the mockup):**
  1. `no-key` — `AI-01` offline state (zero tooltips, sidebar disabled with `Configure key`, manual CAD 100% live).
  2. `guided-idle` — Key configured & `AI-06` evaluated; `Guide` tab open with deterministic priority next steps for `r4`.
  3. `tooltip-coach` — Contextual Tooltip Coachmarks active on canvas/controls with pinned card showing *why* + `Do with AI` / `Ask AI why` / `Open control`.
  4. `qa-grounded` — `Ask` tab open with grounded hydrodynamic Q&A citing live wing metrics, `KnowledgeCorpus` IDs, and mandatory `A5.1`/`A5.4` disclosures.
  5. `cad-edit-preview` — `Edit Wing` tab open with live ghost-baseline vs proposed geometry morph overlay, typed operations list, Before→After diff table, `AI-04` payload inspector, and `Apply Change` / `Discard`.
  6. `base-drift` — Base revision moved manually (`r4 → r5`) while preview was open; Apply disabled (`COPY-904`) with `Refresh over r5`.
  7. `refused-floor` — Infeasible CAD edit refused deterministically (`DSL-TIP-RADIUS-BOUNDS` / `COPY-938`) with exact feasible ceiling (`46.8 mm`) and 1-click **`Use 46.8 mm`** repair action.
  8. `withheld-lab01` — Assistant output withheld by `AI-03` numeral check or `LAB-01` claim lint (`COPY-906`/`COPY-959`) while local metrics stay intact.
- **Motion (`U10`):** Micro `120 ms cubic-bezier(0.2, 0, 0, 1)` on hover/focus/tab transitions only; zero decorative motion; instant (`0 ms`) under `prefers-reduced-motion: reduce` and `[data-motion="reduced"]`.
- **Accessibility & quantitative floors:** WCAG 2.2 AA contrast (`≥ 4.5:1` text, `≥ 3.0:1` UI boundaries and viewport focus rings), `≥ 32 px` dense target sizing (`≥ 24 px` floor), tabular monospace numerals (`font-variant-numeric: tabular-nums`) with explicit units on every physical quantity, non-color-alone diff/ghost encodings (dashed baseline vs solid proposed stroke + explicit `Before`/`After` columns and status text).

### C3. Proposed Copy Inventory (`COPY-946`–`COPY-967`, strictly `LAB-01` compliant)

*(Sequenced immediately after `COPY-943`–`COPY-945` from `notebook-schema-refusal` and registered as `proposed` in `DESIGN.md` and `src/CfdWorkbench.Desktop/Assistant/GuidedAssistantCopy.cs`.)*

| Proposed ID | Surface | Exact Copy (0 `LAB-01` violations) |
|---|---|---|
| `COPY-946` | Sidebar toggle & header title | `Guided AI Assistant` |
| `COPY-947` | Sidebar no-key card (`AI-01`) | `Configure a BYOK API key to enable guided next actions, contextual tooltips, grounded Q&A, and conversational CAD edits. Manual CAD and local analysis work offline without one.` |
| `COPY-948` | Sidebar tablist labels | `Guide` · `Ask` · `Edit Wing` |
| `COPY-949` | Guide tab heading | `Priority next steps` |
| `COPY-950` | Guide tab sub-caption (Tier-0 provenance) | `Derived locally from revision <rev> and current analysis state (0 tokens).` |
| `COPY-951` | Viewport tooltip toggle | `Tooltips: On` / `Tooltips: Off` |
| `COPY-952` | Contextual tooltip action links | `Do with AI` · `Ask AI why` · `Open control` · `Dismiss` |
| `COPY-953` | Ask tab prompt placeholder | `Ask about this wing, tip radius, takeoff speed, or cavitation margin…` |
| `COPY-954` | Edit Wing tab prompt placeholder | `Describe a wing change (e.g. rounder tips, AR 10, earlier takeoff keeping span & AR, swept LE / straight TE)…` |
| `COPY-955` | Edit Wing starter prompt chips | `Make the tip rounder` · `Make the AR 10` · `Earlier takeoff (keep span & AR)` · `Swept LE, straighter TE` |
| `COPY-956` | Typed operation plan heading | `Typed CAD operations (zero raw coordinates)` |
| `COPY-957` | Hold policy selector heading (`AR` edits) | `Hold dimension constant` (`Hold Span` · `Hold Area` · `Hold Root Chord`) |
| `COPY-958` | Before→After diff table heading & badges | `Property sheet diff (Before → After)` · `Stated` · `Derived` · `Preserved` |
| `COPY-959` | `AI-03` / `LAB-01` withhold notice | `Response withheld — cited an ungrounded numeral outside local solver context or breached LAB-01 claim policy. Local measurements remain intact.` |
| `COPY-960` | Preview action bar buttons | `Apply Change (1 Undo)` · `Inspect Payload (AI-04)` · `Discard` |
| `COPY-961` | Post-apply undo trigger & status report | `Undo Last AI Edit` · `Applied conversational edit as <rev>. Undo restores <prev> in one step.` |
| `COPY-962` | Canvas overlay legend | `Dashed: accepted <rev> baseline · Solid: proposed preview (uncommitted)` |
| `COPY-963` | Profile-lift trade-off honesty banner | `Local PanelMethod + VLM/strip preview (attached-flow polar limit, not measured stall; pumping not modelled). Check 22 kn cavitation margin shift before Apply.` |
| `COPY-964` | Refusal repair CTA | `Use <max> mm feasible bound` |
| `COPY-965` | Base-drift refresh CTA | `Refresh preview over <rev>` |
| `COPY-966` | Cross-area notebook link in Guide tab | `Starting a blank wing from riding intent? Open AI-Guided Design Notebook.` |
| `COPY-967` | Capability disclosure footer (HAX G1/G2) | `Proposes typed CAD commands and cited Q&A. Geometry checks and physics run locally in C#. Always previewed before Apply.` |

---

## Confidence ledger & residual risk

| Claim / Decision | Confidence | Verification / Residual Risk |
|---|---|---|
| Existing `AssistantContracts.cs`, `AssistantValidators.cs`, `Lab01CopyLint`, and `COPY-942` high-water mark | **Verified** (direct file reads on 2026-11-30) | None for specification; `DESIGN.md` copy registration waits on Coordinator convergence / operator approval. |
| Worked baseline (`r4`) and 4 conversational edit ITTC 15 °C arithmetic (`AR = b²/S`, `CL`, `V_takeoff`, `σ = 1.585`, `V_crit`, `TipChord.MinimumMeters = 5.0 mm`) | **Verified by execution** (computed directly in mockup & checked by Playwright oracle) | Local `L/D` and `−Cp_min` deltas for `cfdw-surf-118` are illustrative CST-representative figures until live `PanelMethod` + `VortexLattice` execute on the exact wing in C#. |
| `CadEditIntentPlan` closed union covers all 4 user examples with 0 LLM-authored coordinates | **Verified** (schema & Core command mapping reconciled against `spec-rounded-wing-tips` and `design-byok-assistants`) | Exact C# DTOs and `AI-06` Eval Suite v2.1 fixtures to be frozen in `/design-slice` before writing `src/`. |
| Interactive HTML mockup ergonomics, contrast, overflow, zero-request isolation, and 4-example morph behavior | **Verified by execution** (`tools/check-mockup-guided-ai.mjs` → `docs/proof/guided-ai-assistant-browser-check.json`) | Native Avalonia DPI scaling, dock-splitter resizing, and `Styles.axaml` 30-brush compliance remain **Flagged** until native build proof pack (`UI-T4` / `DX9a`). |
