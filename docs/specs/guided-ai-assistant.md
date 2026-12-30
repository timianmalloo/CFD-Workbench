---
id: spec-guided-ai-assistant
title: "Spec: Integrated Guided AI Assistant & Conversational CAD Edit Experience"
type: spec
status: accepted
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

- **Status:** Accepted at the W4 core join under [Ruling 311 Q11](../notes/rulings.md).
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
| **Rounded & Radiused Wing Tips (`spec-rounded-wing-tips`, `FoilDSL 4.3` corners, Ruling 311)** | Conversational tip-rounding commands (*"make the tip/top rounder"*) emit typed `FoilDSL 4.3` operations (`SetTipCornerRadius`, `SetTipCornerShape`, `SetTipCap`; the legacy `SetTipTangent` / `SetTipRadius` are refused `AI-OP-LEGACY-TIP`) executed strictly by deterministic C# Core commands (the manual corner verbs' plan, `AuthoringSession.PlanCornerBytes`, `Planform.TipRadiusMeters`, `TipChord.MinimumMeters` Ruling 93 floor, `COPY-938` feasible-envelope repair link, `COPY-941` VLM/strip cap disclosure, `COPY-942` dual projected/overall span disclosure). |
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

**Baseline accepted wing (`r4` in Area 2 CAD, `foildsl "4.3"`, the fixture `tests/fixtures/foil/guided-baseline-4.3.foil`):** `Assets/example.foil` opened and saved through the product path with rounded tip corners (`corners { leading 12 trailing 8 }`, mm). Every number in this block, in the four scenarios and in A7 is a committed literal of `GuidedScenarioTests` (Core) at the cited check; a value the checks do not produce is not stated.
- Projected span `b = 900.0 mm` · Projected area `S = 1079.1 cm²` · Aspect ratio `AR = b²/S = 7.51` · Root chord `c_root = 120.0 mm`
- Ruling 93 `TipChord.MinimumMeters = max(5.0 mm, 2% · 120.0 mm) = 5.00 mm` · Flat tip edge (the tip-chord minimum reads this, Ruling 311 Q2) `98.79 mm` · Authored corner chord `120.00 mm`
- Tip corners: leading `12 mm`, trailing `8 mm` (FoilDSL 4.3 `corners`, Ruling 311). The legacy 4.2 verbs `SetTipTangent` / `SetTipRadius` are refused at validation with `AI-OP-LEGACY-TIP`.

#### Scenario 1 — *"Make the tip rounder"* (also accepts *"make the top rounder"*)
- **Typed `CadEditIntentPlan` (zero raw coordinates):**
  1. `SetTipCornerRadius { rail: "leading", radiusMm: 24.0 }`
  2. `SetTipCornerRadius { rail: "trailing", radiusMm: 10.0 }`
- **Core compilation & invariants:** each op is the manual corner verb's own plan and patch (`AuthoringSession.PlanCornerBytes`), so the planner's bytes equal the verb's bytes. Header stays `"4.3"`; `Span 900.0 mm` is `Preserved`; `Area 1079.1 → 1077.0 cm²`, `AR 7.51 → 7.52`, flat tip edge `98.79 → 83.94 mm ≥ 5.00 mm`; the result passes `Geometry.Assess` and commits.
- **Refusal & repair path:** a leading corner of `95 mm` is refused atomically with `DSL-TIP-CORNER-BOUNDS`, names the largest radius that fits (`42.4 mm`), keeps `r4` byte-identical, and offers **`Use 42.4 mm`**, a repair draft that is offered only when it plans.

#### Scenario 2 — *"Make the AR 10"*
- **Typed `CadEditIntentPlan`:** `SetDrivingDimension { dimension: "AspectRatio", value: 10, unit: "ratio", holdPolicy: "HoldSpan" }`.
- **Explicit hold policy (editable before Apply, default `Hold Span`):** chords scale uniformly about the root leading edge; the stored corner radii are held in mm (Ruling 311 Q3), so the solve is a secant on the effective outline (AR tolerance `1e-4`).
  - **`Hold Span`:** `b = 900.0 mm` (`Preserved`), `S = 810.0 cm²`, `c_root = 90.1 mm`, flat tip edge `68.89 mm`.
  - **`Hold Area`:** `S = 1079.1 cm²` (`Preserved`), `b = 1038.8 mm`, `c_root = 104.0 mm`, flat tip edge `82.75 mm`.
  - **`Hold Root Chord`:** `c_root = 120.0 mm` (`Preserved`), `b = 1199.2 mm`, `S = 1438.1 cm²`, flat tip edge `98.79 mm`.
- **Refusal path:** an edit that puts a stored corner out of bounds is refused `DSL-TIP-CORNER-BOUNDS` with the largest radius that fits (on a `42.4 mm` leading corner: AR 5 holding the root chord gives `Use 28.1 mm`); a flat tip edge under the minimum is refused `DSL-TIP-CHORD-MIN`.

#### Scenario 3 — *"I need more lift at lower speeds for earlier takeoff — adjust the profile while keeping the span and AR"*
- **Typed `CadEditIntentPlan`:** `TuneSectionProfile { profileId: "cfdw-dw-105", etaStart: 0.0, etaEnd: 1.0, holdSpanAndAr: true }` (an admitted catalog section; an unadmitted id is refused at validation).
- **Core compilation & invariants:** the section is replaced once per profile group at the shared scope; a range that would also change a station outside it is refused `AI-PROFILE-SHARED`. The outline rails are byte-identical, so `ΔSpan = 0`, `ΔArea = 0`, `ΔAR = 0` (all `Preserved`); the max thickness ratio after is `0.1200`; the preview carries one disclosure. Lift, takeoff speed and cavitation trade-offs come from the local analysis tiers at preview time and are not pinned here.

#### Scenario 4 — *"Make the outline more swept in leading edge and more straight in trailing edge"*
- **Typed `CadEditIntentPlan`:**
  1. `AdjustRailSweep { rail: "leading", sweepDeltaDeg: 6.5 }`
  2. `AdjustRailSweep { rail: "trailing", sweepDeltaDeg: 8.5, straightenFactor: 0.72 }`
- **Core compilation & invariants:** a shear proportional to the span station moves each tip by `tan(Δ)` of the half span (it does not add `Δ` to the edge angle); the trailing edge then relaxes toward its root-to-tip line by the factor. A rail with a `root_mirror` lock keeps its second control value equal to the root value. `Span 900.0 mm` is held, `Area 1079.1 → 1149.0 cm²`, `AR 7.51 → 7.05`, flat tip edge `98.79 → 114.63 mm ≥ 5.00 mm`, the stored corners unchanged; the result passes `Geometry.Assess` and commits.
- **Refusal path:** a sweep that puts a stored corner out of bounds is refused `DSL-TIP-CORNER-BOUNDS` (leading `+10°` on a `42.4 mm` leading corner gives `Use 30.4 mm`); crossing edges or a flat tip edge under the minimum are refused by `Geometry.Assess` / `DSL-TIP-CHORD-MIN` without mutating `r4`.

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
| **`TypedCadOperation`** | Closed discriminated union inside `CadEditIntentPlan` | One deterministic CAD Core command (`SetTipCornerRadius`, `SetTipCornerShape`, `SetTipCap`, `SetDrivingDimension`, `TuneSectionProfile`, `AdjustRailSweep`, `ChannelDelta`, `AddStation`, `RemoveStation`, `AssignProfile`, `LockChange`) | Ordinal index inside `CadEditIntentPlan` | Zero raw coordinates, knots, meshes, or forces. Every field carries `ProvenanceTag` (`Stated` · `Inferred` · `Defaulted` · `Preserved`). | Parameter deltas: non-additive |

**Key Domain Invariants:**
1. **Single geometric authority (`ADR-0002`):** `CadEditIntentPlan` compiles into the exact same `FoilDSL` AST / `AuthoringSession` edit path as manual Property Grid and CV edits. Undo (`Ctrl+Z`) after Apply restores the byte-identical prior `DesignRevision` (including the base header when a corner edit upgraded a 4.0 or 4.1 file to 4.3).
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

Each Given clause has an id (`GAI-NNx`); the story→check table below names the Core/Analysis check that proves it today and the Desktop check that proves it on the rendered surface. `tools/check-guided-spec-ids.py` (run by `tools/check-docs.py`) fails when an id has no row, a row names no Desktop check, or a named Core/Analysis check does not exist; a Desktop check marked `pending E` is allowed until track E lands it, and must exist once the mark is removed.

**`GAI-01` — Guided Sidebar & Deterministic Next Actions hydrate cleanly on BYOK key**
- **`GAI-01a` Given** no BYOK API key is configured (`AI-01`), **when** I open Area 2 CAD or toggle the Guided AI Sidebar, **then** zero contextual AI tooltips appear on the canvas, all manual CAD and Property Grid controls work identically, the sidebar renders the honest no-key card (`COPY-871` / `COPY-967`) with **Configure key**, and zero network requests are made.
- **`GAI-01b` Given** a configured key whose eval receipt is v3 (`AI-06`; a v2 receipt unlocks Proposals only) and an open `foildsl "4.3"` wing with stale local analysis, **when** I view the **`Guide`** tab, **then** it lists deterministic, `LAB-01`-clean **`Priority next steps`** ranked by current wing state (0 LLM tokens), each offering **`Open manually`**, **`Spotlight control`**, and **`Do with AI`**. Target: the list refreshes within `100 ms` (a target, not yet measured).

**`GAI-02` — Contextual Tooltips / Coachmarks explain controls without obstructing CAD work**
- **`GAI-02a` Given** an active key and `Tooltips: On` (the default, `AssistantSettings.ShowContextualTooltips`), **when** I hover, focus, or pin a guided control anchor, **then** a `ContextualTooltipCard` renders clear of the focused geometry handle (`DESIGN.md` §12), explains what the control changes and why it is prioritized, and offers **`Do with AI`**, **`Ask AI why`**, **`Open control`**, and **`Dismiss`** (`Escape` closes and restores focus).
- **`GAI-02b` Given** `Tooltips: Off`, **when** I work in CAD, **then** zero tooltip pins render on the viewport or inspector while the Guided Sidebar remains fully usable.

**`GAI-03` — Grounded Q&A Helper over live wing geometry, local physics, and hydrofoil KB**
- **`GAI-03a` Given** an open wing with local analysis results and an evaluated key, **when** I ask in the **`Ask`** tab about takeoff speed and cavitation margin at `22 kn` and consent via `AI-04`, **then** the answer (`contextual-qa`) cites only numerals present in the live `solver_context` (for the baseline: `S = 1079.1 cm²`, `W = 1,050 N`, and `σ = 1.585` at `22.0 kn`, `h_ref = 0.45 m`, which is wing-independent) plus verified `KnowledgeCorpus` ids, includes the mandatory `A5.1` and `A5.4` disclosures, and passes `Lab01CopyLint`. Section-dependent values (`−Cp_min`, takeoff speed) are whatever the live context holds; this spec does not pin them.
- **`GAI-03b` Given** a Q&A response that invents an ungrounded numeral (e.g., `"stall angle 19.4°"`) or emits a `LAB-01` forbidden claim, **when** `AssistantValidators` checks it, **then** the prose is **Withheld** (`COPY-906` / `COPY-979`) naming the violation while the live readouts stay visible.

**`GAI-04` — Conversational CAD Edit: *"Make the tip rounder"* (`FoilDSL 4.3` corners + Ruling 93)**
- **`GAI-04a` Given** the accepted baseline `r4` (`foildsl "4.3"`, corners `12 / 8 mm`, flat tip edge `98.79 mm`, `c_root = 120.0 mm`), **when** I submit *"Make the tip rounder"* and approve `AI-04`, **then** Core compiles `SetTipCornerRadius(leading 24.0 mm)` + `SetTipCornerRadius(trailing 10.0 mm)` with zero raw coordinates, the diff rows show `Leading tip corner 12.0 → 24.0` (`Stated`), `Span 900.0 mm` (`Preserved`), `Area 1079.1 → 1077.0 cm²`, `AR 7.51 → 7.52`, `Tip chord (flat edge) 98.79 → 83.94 mm ≥ 5.00 mm`, and **Apply Change** commits `r5` as one Undo step whose bytes equal the manual corner verb's bytes.
- **`GAI-04b` Given** a prompt for a `95 mm` leading corner, **when** Core validates the plan, **then** **Apply Change** stays disabled, the refusal card shows `DSL-TIP-CORNER-BOUNDS` with the largest radius that fits (`42.4 mm`) and a **`Use 42.4 mm`** repair button, and `r4` is untouched.

**`GAI-05` — Conversational CAD Edit: *"Make the AR 10"* (Driving Dimension + Explicit Hold Policy)**
- **`GAI-05a` Given** the baseline (`b = 900.0 mm`, `S = 1079.1 cm²`, `AR = 7.51`), **when** I submit *"Make the AR 10"*, **then** Core emits `SetDrivingDimension(AspectRatio = 10)` with a **Hold policy** toggle (`Hold Span` [default] `900.0 mm / 810.0 cm² / c_root 90.1 mm / flat 68.89 mm` · `Hold Area` `1038.8 mm / 1079.1 cm² / 104.0 mm / 82.75 mm` · `Hold Root Chord` `1199.2 mm / 1438.1 cm² / 120.0 mm / 98.79 mm`), each with `AR = b²/S = 10` and the stored corners unchanged; switching the policy re-plans locally with 0 extra LLM tokens (target `< 50 ms`, not yet measured), and **Apply Change** commits `r5` as one Undo step.

**`GAI-06` — Conversational CAD Edit: *"More lift at lower speeds for earlier takeoff — adjust the profile while keeping the span and AR"***
- **`GAI-06a` Given** the baseline, **when** I submit the earlier-takeoff prompt, **then** Core compiles `TuneSectionProfile(cfdw-dw-105, η 0 → 1, holdSpanAndAr)` from an admitted catalog section, the outline rails stay byte-identical so `ΔSpan = 0`, `ΔArea = 0`, `ΔAR = 0` (all `Preserved`), the max thickness ratio becomes `0.1200`, the preview carries the local-tier disclosure (`ANA-05`), and **Apply Change** commits `r5` as one Undo step.

**`GAI-07` — Conversational CAD Edit: *"Make the outline more swept in leading edge and more straight in trailing edge"***
- **`GAI-07a` Given** the baseline, **when** I submit the sweep prompt, **then** Core compiles `AdjustRailSweep(leading, +6.5°)` + `AdjustRailSweep(trailing, +8.5°, straighten 0.72)`, holds `Span 900.0 mm` and the root mirror lock, gives `Area 1149.0 cm²`, `AR 7.05` and a flat tip edge `114.63 mm ≥ 5.00 mm` with the stored corners unchanged, renders dashed baseline vs solid proposed outline, and **Apply Change** commits `r5` as one Undo step.

**`GAI-08` — Base-Revision Drift Guard, `AI-04` Payload Inspection & Single-Step Undo Atomicity**
- **`GAI-08a` Given** a preview pinned to `r4`, **when** a manual CAD edit creates `r5` before Apply, **then** the preview reports `AI-BASE-DRIFT`, **Apply Change** disables with `COPY-904`, and **`Refresh over current revision (r5)`** re-compiles the typed plan over `r5`.
- **`GAI-08b` Given** any pending AI request, **when** I click **`Inspect redacted payload (AI-04)`**, **then** I see the byte-exact UTF-8 payload, its byte count (the count alone, in UTF-8 bytes; no limit is shown), SHA-256 hash, redaction counters (`COPY-898`), and `<<<CFDW_QUOTED_DATA` fencing before anything leaves the machine.
- **`GAI-08c` Given** an applied conversational edit (`r4 → r5`), **when** I click **`Undo Last AI Edit`** (or press `Ctrl+Z`), **then** the accepted bytes revert in one step to byte-identical `r4`, header included (proved on 4.0 and 4.1 bases).

#### Story → check table

| Id | Flow | Core / Analysis check | Desktop check |
|---|---|---|---|
| GAI-01a | F1 | GuidedLoopback_PinnedRepliesInOrder_CountsAndRecordsRequests_PastEndIs500 | GuidedDesktop_GAI01a_NoKey_NoTooltips_NoRequests |
| GAI-01b | F2, F3 | Guided_ReceiptKind_MajorVersionDecides_V3UnlocksGuided_V2KeepsProposals, GuidedNextActions_StaleAnalysisNearMinTip_RanksCheckTipChordFirst_SameSnapshotSameHints, GuidedNextActions_Freshness_StaleRefresh_FreshTakeoff_NoRunFirstAnalysis_SharpTipDoWithAi, GuidedService_ReceiptGate_V2LockedZeroRequests_V3OneRequest_CadEditPreviewDiffRowsAndPhysics | GuidedDesktop_GAI01b_GuideTab_RankedNextSteps |
| GAI-02a | F4 | Guided_ContractUnion_HasCornerVerbs_NoLegacyTipVerbs_TooltipDefaultOn, GuidedNextActions_SnapshotOfBaseline_SpecLiterals_Lab01Clean_OneTooltipPerHint | GuidedDesktop_GAI02a_TooltipCard_ClearOfHandle_EscapeRestoresFocus |
| GAI-02b | F4 | Guided_ContractUnion_HasCornerVerbs_NoLegacyTipVerbs_TooltipDefaultOn | GuidedDesktop_GAI02b_TooltipsOff_NoPins |
| GAI-03a | F5 | Guided_ContextualQa_GroundedShown_UngroundedNumeralWithheld_ForbiddenFieldRefused, GuidedService_AskWithLiveContext_ContextInPayload_GroundedShown_UngroundedWithheld | GuidedDesktop_GAI03a_AskTab_GroundedAnswerCited |
| GAI-03b | F5 | Guided_ContextualQa_GroundedShown_UngroundedNumeralWithheld_ForbiddenFieldRefused, GuidedService_AskWithLiveContext_ContextInPayload_GroundedShown_UngroundedWithheld | GuidedDesktop_GAI03b_AskTab_WithheldNotice |
| GAI-04a | F6 | GuidedScenario_GAI04_RounderTip_CornerVerbs_95mmRefusedUseMax, GuidedService_ReceiptGate_V2LockedZeroRequests_V3OneRequest_CadEditPreviewDiffRowsAndPhysics | GuidedDesktop_GAI04a_RounderTip_DiffRows_ApplyOneUndo |
| GAI-04b | F7 | GuidedScenario_GAI04_RounderTip_CornerVerbs_95mmRefusedUseMax, GuidedReview_M3_SecantStepPastBound_Damped_ReachesRoot_InfeasibleTargetOffersRepair | GuidedDesktop_GAI04b_Refused_UseMaxRepair |
| GAI-05a | F6 | GuidedScenario_GAI05_Ar10_EachHoldPolicy_ArIsBSquaredOverS_HeldQuantityExact, GuidedReview_M3_SecantStepPastBound_Damped_ReachesRoot_InfeasibleTargetOffersRepair, GuidedReview_M5_ChordScaleOnSweptFoil_QuarterChordSweepDiffRow_TanScalesWithChord | GuidedDesktop_GAI05a_HoldPolicyToggle_Replans |
| GAI-06a | F6 | GuidedScenario_GAI06_ProfileOverRange_SpanAreaArUnchanged | GuidedDesktop_GAI06a_ProfilePreview_Preserved |
| GAI-07a | F6 | GuidedScenario_GAI07_SweepLeadingStraightenTrailing_SpanHeld_FlatEdgeAboveMin, GuidedReview_M5_ChordScaleOnSweptFoil_QuarterChordSweepDiffRow_TanScalesWithChord, GuidedReview_m1_RoundTipCornerChordUnderMinimum_TypedReasonNotBareCode | GuidedDesktop_GAI07a_SweepPreview_Overlay |
| GAI-08a | F8 | AiPlanner_SessionCommitsPlannedBytes_OneUndoRestoresBase_StaleBaseRefused | GuidedDesktop_GAI08a_BaseDrift_RefreshOverCurrent |
| GAI-08b | F2 | — | GuidedDesktop_GAI08b_InspectPayload_ByteCountHash |
| GAI-08c | F10 | GuidedBytes_PlannerEqualsManualVerb_CornerShapeSpan_UndoRestores40And41Bases | GuidedDesktop_GAI08c_UndoLastAiEdit_ByteIdentical |

**FR-038 loop and failure states** (track D2; the Desktop checks are track E's, the eval cases track F's):

| Step | Core / Analysis check | Desktop check |
|---|---|---|
| Goal → candidate → CAD edit → re-analysis → explanation → optimize seed | GuidedService_Fr038Loop_GoalCandidateCadEditReanalysisExplainOptimizeSeed_FiveRequestsInOrder | GuidedDesktop_Fr038_Loop_GoalCandidateCadEditReanalysisOptimizeSeed_SeedsArea4; GuidedDesktop_Fr038_CadToNotebookReentry_KeepsAppliedRevision; GuidedDesktop_Fr038_Trend_TwoAppliedEdits_TwoRowsInOrder |
| Timeout and rate limit (429 with retry-after), typed states | GuidedService_TimeoutAndRateLimit_TypedStates_RetryAfter_NoReceiptMinted | GuidedDesktop_Fr038_Timeout_CopyAndRetry; GuidedDesktop_Fr038_RateLimit_RetryAfterCopyAndRetry |
| Next steps read analysis freshness | GuidedNextActions_Freshness_StaleRefresh_FreshTakeoff_NoRunFirstAnalysis_SharpTipDoWithAi | GuidedDesktop_Freshness_RunAndEdit_ReachGuideTab |

### A8. Non-functional requirements (ISO/IEC 25010)

| Attribute | Measurable requirement |
|---|---|
| **Functional suitability** | 100% of conversational CAD edits map to closed `TypedCadOperation[]` with 0 raw coordinates/knots/forces; 0 `LAB-01` forbidden claims; 0 ungrounded numerals pass `AI-03`; 100% single-step Undo fidelity. |
| **Performance efficiency** | Deterministic `GuideContextSnapshot` + `NextActionHint[]` refresh, local preview compilation + SVG morph render and hold-policy toggles use 0 LLM tokens; the latency figures `≤ 10 ms`, `≤ 100 ms`, `< 50 ms` and `≤ 2.5 s` p95 are targets with no measured check yet (H10); HTML mockup `< 250 KB` uncompressed, `0` external network requests. |
| **Security & privacy** | Reuses `OsCredentialStore` (zero secrets in files/logs/env), single configured endpoint (`AI-04`), `PromptRedactor` (`4,096 B` / `32,768 UTF-8 B` caps + `COPY-899` truncation marker + `<<<CFDW_QUOTED_DATA` delimiter neutralization), `AI-06` eval receipt lockout (`AssistantEvalThresholds.V3 = "3.0"` unlocks Guided; a `2.x` receipt unlocks Proposals only), and append-only local `assistant-audit.jsonl`. |
| **Reliability** | Network/401/429/timeout/cap errors leave accepted revision `rN` and all manual CAD tools 100% intact; mid-preview manual edits trigger `BaseDriftDetected` cleanly without corrupting the revision graph. |
| **Usability** | User reaches any of the 4 canonical conversational CAD edits in `≤ 2` actions (click starter chip or type + Send → review diff → Apply); tooltips toggle off in 1 click and dismiss via `Escape`. |
| **Compatibility & Portability** | Windows x64 and ARM64 Avalonia (Ruling 310 D1); Light, Dark, and High-Contrast themes resolve 100% via `DESIGN.md` tokens (`0` new theme brushes). |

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
│   ├── Top CAD Sub-bar: Foil file/rev badge (r4 · FoilDSL 4.3) · View Switcher (Planform + Section · Planform · 3D Loft) ·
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
    openCad([Area 2 CAD Open<br/>Accepted Revision r4]) --> keyGate{BYOK Key Set &<br/>AI-06 v3 Eval Receipt?}

    keyGate -->|No Key| noKey[Sidebar: Honest AI-01 Card<br/>Zero Canvas Tooltips<br/>Manual CAD 100% Active]
    noKey -->|Configure key| settings[Assistant Settings + AI-06 Eval] --> keyGate

    keyGate -->|Unevaluated Model| evalLock[AI-06 Lockout Banner<br/>Run Eval Suite v3] --> settings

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

    compile -->|Refused: DSL-TIP-CORNER-BOUNDS /<br/>DSL-TIP-CHORD-MIN / DSL-EDGES-CROSS| refused[Refusal Banner + Exact Bound<br/>+ 1-Click Feasible Repair Link<br/>r4 Byte-Identical · Apply Disabled]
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
    undoCheck -->|Yes| revert[Restore Byte-Identical r4<br/>incl. the Base FoilDSL Header]
    undoCheck -->|No| hydrate
```

**Flow ids** (the story→check table in A7 cites them):

| Id | Flow | Path |
|---|---|---|
| F1 | No key | Open CAD → no-key card → Configure key; zero requests |
| F2 | Key gate | Key set → v3 eval receipt? → Guided unlocked, or lockout banner → Run Eval Suite v3; payload inspection before any send |
| F3 | Guide hydrate | Guide tab → ranked next steps from the snapshot (0 tokens) |
| F4 | Tooltip | Anchor hover/focus/pin → tooltip card → Do with AI / Ask AI why / Open control / Dismiss |
| F5 | Ask | Ask tab → consent → grounded answer, or withheld notice |
| F6 | Edit preview | Edit Wing prompt → typed ops → preview (diff rows, hold options, overlay) → Apply as one Undo step |
| F7 | Refusal & repair | Preview refused with a typed code → Use <max> mm repair → preview again |
| F8 | Base drift | Manual edit after the preview → AI-BASE-DRIFT → Refresh over the current revision |
| F9 | Discard | Discard → overlay cleared, revision unchanged, no Undo step |
| F10 | Undo | Undo Last AI Edit / Ctrl+Z → byte-identical base, header included |

### B3. Falsifiable UX acceptance criteria

- **`UX-GAI-1` (Zero obstruction):** Collapsing the Guided AI Sidebar or toggling `Tooltips: Off` immediately restores full-width CAD viewport area; active tooltips never cover the currently selected control vertex or focused input (`DESIGN.md` §12 floats-and-focus contract).
- **`UX-GAI-2` (Single-glance verification before Apply):** Every conversational CAD edit simultaneously displays (a) the typed operation list, (b) the ghost-vs-proposed geometry overlay on the canvas, and (c) the tabular Before→After property diff with explicit `Stated` / `Derived` / `Preserved` badges before the user commits.
- **`UX-GAI-3` (Zero-token hold-policy exploration):** On under-constrained driving-dimension prompts like *"Make the AR 10"*, toggling `Hold Span` / `Hold Area` / `Hold Root Chord` updates the canvas overlay and diff table deterministically in `< 50 ms` without re-invoking the LLM.
- **`UX-GAI-4` (Honest recovery on every failure):** Every hard state (`no-key`, `base-drift`, `refused-floor`, `withheld-lab01`) renders an in-place explanation and a concrete next action (`Configure key`, `Refresh over r5`, `Use 42.4 mm`, `Inspect local readouts`), never a dead end or silent fallback.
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
- **Triggered standards union:** **UI-T1** (expert quantitative CAD `TQ1–TQ12`) + **UI-T3** (AI surface HAX `G1/G2/G7/G8/G9/G10/G11/G16/G17` + Shape-of-AI Wayfinders, Tuners, Governors, Trust builders, Identifiers) + **UI-T4** (native Avalonia Windows x64 and ARM64 desktop target, Ruling 310 D1 — HTML mockup is direction/ergonomics proof only; native Avalonia proof pack required at build time). **UI-T2** does not fire (zero generated raster assets).

### C2. Token discipline, complete states (`U9`), and motion (`U10`)

- **Token authority:** 100% mapped to existing `DESIGN.md` frontmatter tokens (Light, Dark, High-Contrast; graphite `#17272c` viewport across Light & Dark; single teal accent `#006c67` Light / `#88d8c6` Dark / `#ffee58` High-Contrast; graphite overlays strictly use `--viewport-ink`, `--viewport-mute`, `--foil`, `--foil-edge`, `--station`, `--focus-ring-viewport`, `--warning-viewport`, `--danger-viewport`). Zero off-token colors, zero new Avalonia theme brushes.
- **Complete component states (8 hard states exercised interactively in the mockup):**
  1. `no-key` — `AI-01` offline state (zero tooltips, sidebar disabled with `Configure key`, manual CAD 100% live).
  2. `guided-idle` — Key configured & `AI-06` evaluated; `Guide` tab open with deterministic priority next steps for `r4`.
  3. `tooltip-coach` — Contextual Tooltip Coachmarks active on canvas/controls with pinned card showing *why* + `Do with AI` / `Ask AI why` / `Open control`.
  4. `qa-grounded` — `Ask` tab open with grounded hydrodynamic Q&A citing live wing metrics, `KnowledgeCorpus` IDs, and mandatory `A5.1`/`A5.4` disclosures.
  5. `cad-edit-preview` — `Edit Wing` tab open with live ghost-baseline vs proposed geometry morph overlay, typed operations list, Before→After diff table, `AI-04` payload inspector, and `Apply Change` / `Discard`.
  6. `base-drift` — Base revision moved manually (`r4 → r5`) while preview was open; Apply disabled (`COPY-904`) with `Refresh over r5`.
  7. `refused-floor` — Infeasible CAD edit refused deterministically (`DSL-TIP-CORNER-BOUNDS` / `COPY-938`) with the largest radius that fits (`42.4 mm`) and 1-click **`Use 42.4 mm`** repair action.
  8. `withheld-lab01` — Assistant output withheld by `AI-03` numeral check or `LAB-01` claim lint (`COPY-906`/`COPY-979`) while local metrics stay intact.
- **Motion (`U10`):** Micro `120 ms cubic-bezier(0.2, 0, 0, 1)` on hover/focus/tab transitions only; zero decorative motion; instant (`0 ms`) under `prefers-reduced-motion: reduce` and `[data-motion="reduced"]`.
- **Accessibility & quantitative floors:** WCAG 2.2 AA contrast (`≥ 4.5:1` text, `≥ 3.0:1` UI boundaries and viewport focus rings), `≥ 32 px` dense target sizing (`≥ 24 px` floor), tabular monospace numerals (`font-variant-numeric: tabular-nums`) with explicit units on every physical quantity, non-color-alone diff/ghost encodings (dashed baseline vs solid proposed stroke + explicit `Before`/`After` columns and status text).

### C3. Proposed Copy Inventory (`COPY-966`–`COPY-987`, strictly `LAB-01` compliant)

*(Proposed here only; `DESIGN.md` is not modified in this track. Sequenced from `COPY-966`, after the approved high-water mark `COPY-965`.)*

| Proposed ID | Surface | Exact Copy (0 `LAB-01` violations) |
|---|---|---|
| `COPY-966` | Sidebar toggle & header title | `Guided AI Assistant` |
| `COPY-967` | Sidebar no-key card (`AI-01`) | `Configure a BYOK API key to enable guided next actions, contextual tooltips, grounded Q&A, and conversational CAD edits. Manual CAD and local analysis work offline without one.` |
| `COPY-968` | Sidebar tablist labels | `Guide` · `Ask` · `Edit Wing` |
| `COPY-969` | Guide tab heading | `Priority next steps` |
| `COPY-970` | Guide tab sub-caption (Tier-0 provenance) | `Derived locally from revision <rev> and current analysis state (0 tokens).` |
| `COPY-971` | Viewport tooltip toggle | `Tooltips: On` / `Tooltips: Off` |
| `COPY-972` | Contextual tooltip action links | `Do with AI` · `Ask AI why` · `Open control` · `Dismiss` |
| `COPY-973` | Ask tab prompt placeholder | `Ask about this wing, tip radius, takeoff speed, or cavitation margin…` |
| `COPY-974` | Edit Wing tab prompt placeholder | `Describe a wing change (e.g. rounder tips, AR 10, earlier takeoff keeping span & AR, swept LE / straight TE)…` |
| `COPY-975` | Edit Wing starter prompt chips | `Make the tip rounder` · `Make the AR 10` · `Earlier takeoff (keep span & AR)` · `Swept LE, straighter TE` |
| `COPY-976` | Typed operation plan heading | `Typed CAD operations (zero raw coordinates)` |
| `COPY-977` | Hold policy selector heading (`AR` edits) | `Hold dimension constant` (`Hold Span` · `Hold Area` · `Hold Root Chord`) |
| `COPY-978` | Before→After diff table heading & badges | `Property sheet diff (Before → After)` · `Stated` · `Derived` · `Preserved` |
| `COPY-979` | `AI-03` / `LAB-01` withhold notice | `Response withheld — cited an ungrounded numeral outside local solver context or breached LAB-01 claim policy. Local measurements remain intact.` |
| `COPY-980` | Preview action bar buttons | `Apply Change (1 Undo)` · `Inspect Payload (AI-04)` · `Discard` |
| `COPY-981` | Post-apply undo trigger & status report | `Undo Last AI Edit` · `Applied conversational edit as <rev>. Undo restores <prev> in one step.` |
| `COPY-982` | Canvas overlay legend | `Dashed: accepted <rev> baseline · Solid: proposed preview (uncommitted)` |
| `COPY-983` | Profile-lift trade-off honesty banner | `Local PanelMethod + VLM/strip preview (attached-flow polar limit, not measured stall; pumping not modelled). Check 22 kn cavitation margin shift before Apply.` |
| `COPY-984` | Refusal repair CTA | `Use <max> mm feasible bound` |
| `COPY-985` | Base-drift refresh CTA | `Refresh preview over <rev>` |
| `COPY-986` | Cross-area notebook link in Guide tab | `Starting a blank wing from riding intent? Open AI-Guided Design Notebook.` |
| `COPY-987` | Capability disclosure footer (HAX G1/G2) | `Proposes typed CAD commands and cited Q&A. Geometry checks and physics run locally in C#. Always previewed before Apply.` |

---

## Confidence ledger & residual risk

| Claim / Decision | Confidence | Verification / Residual Risk |
|---|---|---|
| Existing `AssistantContracts.cs`, `AssistantValidators.cs`, `Lab01CopyLint`, and `COPY-942` high-water mark | **Verified** (direct file reads on 2026-11-30) | None for specification; `DESIGN.md` copy registration waits on Coordinator convergence / operator approval. |
| Worked baseline (`r4`) and 4 conversational edit ITTC 15 °C arithmetic (`AR = b²/S`, `CL`, `V_takeoff`, `σ = 1.585`, `V_crit`, `TipChord.MinimumMeters = 5.0 mm`) | **Verified by execution** (computed directly in mockup & checked by Playwright oracle) | Local `L/D` and `−Cp_min` deltas for `cfdw-surf-118` are illustrative CST-representative figures until live `PanelMethod` + `VortexLattice` execute on the exact wing in C#. |
| `CadEditIntentPlan` closed union covers all 4 user examples with 0 LLM-authored coordinates | **Verified** (schema & Core command mapping reconciled against `spec-rounded-wing-tips` and `design-byok-assistants`) | Exact C# DTOs and `AI-06` Eval Suite v2.1 fixtures to be frozen in `/design-slice` before writing `src/`. |
| Interactive HTML mockup ergonomics, contrast, overflow, zero-request isolation, and 4-example morph behavior | **Verified by execution** (`tools/check-mockup-guided-ai.mjs` → `docs/proof/guided-ai-assistant-browser-check.json`) | Native Avalonia DPI scaling, dock-splitter resizing, and `Styles.axaml` 30-brush compliance remain **Flagged** until native build proof pack (`UI-T4` / `DX9a`). |
