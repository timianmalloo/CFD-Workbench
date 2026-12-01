---
id: design-guided-ai-assistant
title: "Design: Integrated Guided AI Assistant & Conversational CAD Edit Experience"
type: design
status: active
owner: "@timianmalloo"
phase: "design — Option A (Integrated Guided AI Assistant & Conversational CAD Edit)"
tags: [ai, assistant, guided, cad-edit, conversational-cad, foildsl, tooltips, qa, design]
links:
  - { to: spec-guided-ai-assistant, rel: implements }
  - { to: design-byok-assistants, rel: depends-on }
  - { to: design-rounded-wing-tips, rel: depends-on }
  - { to: design-language, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-02-28"
summary: >-
  Build-ready /design-slice for Option A (Integrated Guided AI Assistant & Conversational CAD Edit Experience).
  Extends the pure zero-I/O CfdWorkbench.Core.Assistant layer with AssistantProposalKind.ContextualQa,
  six deterministic typed CAD command operations (SetTipTangent, SetTipRadius, SetTipCap, SetDrivingDimension,
  TuneSectionProfile, AdjustRailSweep), GuidedAssistantCompiler (atomic FoilDSL 4.1->4.2 compilation,
  Geometry.Assess + TipChord + Bernstein.CertifyPositiveChord verification, feasible-bound refusal repair,
  3-policy AR recomputation, span/AR invariance on profile tune, and 1-step Undoable AuthoringSession commit),
  GuidedNextActionEngine (Tier-0 deterministic 0-token checklist), EvalThresholdsVersion 2.1 (eval-13, eval-14),
  Analysis GuidedAssistantService, Desktop collapsible GuidedAssistantSidebar (8 hard states, COPY-946..967),
  and CLI assistant guide command.
---

# Design: Integrated Guided AI Assistant & Conversational CAD Edit Experience

**Status:** Active build blueprint implementing `docs/specs/guided-ai-assistant.md` (`spec-guided-ai-assistant`). Zero new NuGet packages; zero new project references; zero new `Styles.axaml` theme brushes; zero modifications to `FoilSource.Grammar`.

---

## 0. Evidence Ledger (Stage 0 Grounding)

| Verified fact | Source | Confidence |
|---|---|---|
| Project DAG (`Core` 0 refs → `Analysis` refs `Core` → `Cli` refs `Core,Persistence,Analysis` → `Desktop` refs `Cli,Analysis`) | `src/CfdWorkbench.*/*.csproj` | **Verified** |
| `COPY-943..945` are already occupied by `notebook-schema-refusal`; Guided AI Assistant copy rows are assigned `COPY-946..967` (`proposed`) | `DESIGN.md:1197-1199` | **Verified** |
| `AssistantEvalSuite.EvalThresholdsVersion` is `"2.0"` with 11 active items + `eval-12-physical-fidelity` reserved; bumping to `"2.1"` adds `eval-13-guided-cad-edit` and `eval-14-contextual-qa` | `src/CfdWorkbench.Core/Assistant/AssistantEvalSuite.cs:46, 652-659` | **Verified** |
| `AuthoringSession.EditReference` validates every committed `EditReceipt.Rail` on project reopen (`DOC-REFERENCE`); adding `"guided-edit"` enables atomic multi-op single-step Undo commits | `src/CfdWorkbench.Core/AuthoringSession.cs:4387-4427` | **Verified** |
| `ArchitectureTests` forbids `CfdWorkbench.Analysis` from calling Core methods named `ProfileAt`, `Cancel`, `Undo`, `Redo`, or prefixed `Begin*`, `Update*`, `Apply*` | `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:13-35` | **Verified** |
| `Wave11AiUiTests.cs` asserts `ModelArea.CadAssistantBar` defaults collapsed and toggles via `ToggleCadAssistantBar()` / `NavCadAssistantButton` | `tests/CfdWorkbench.Desktop.Tests/Wave11AiUiTests.cs:304-308, 696-724` | **Verified** |

---

## 1. Domain & Data Model (DM1–DM18) and E7 End-to-End Surface List

### 1.1 Bounded Context & Aggregates (`GuidedCadAssistance`)

References `Design` strictly by `(AcceptedId, SurfaceHash)`, `Analysis` by `RunKey`, and `Profile catalog` by immutable `ProfileId`. Zero shadow geometry store; zero unapproved `.cfdw.json` schema changes.

| Entity / Value | Kind | Grain ("one row is exactly one …") | Primary key / identity | History & persistence rule | Measures & additivity |
|---|---|---|---|---|---|
| **`GuideContextSnapshot`** | Derived read-only value (DM7) | One deterministic inspection of an open wing's `AcceptedId`, `FoilDSL` version, tip mode, chord/span/AR, tip chord margin, and latest analysis freshness | `(acceptedId, surfaceHash, latestRunKey?)` | Derived on demand in pure Tier-0 C#; never persisted | `OpenHintCount`: additive |
| **`NextActionHint`** | Derived read-only value (DM7) | One prioritized, `LAB-01`-clean next engineering action with manual target area/control and optional starter AI prompt | `HintId` (stable enum-like string key) | Derived deterministically in Tier-0 C# (0 LLM tokens); session dismissal is ephemeral UI state | `PriorityRank`: non-additive |
| **`ContextualTooltipCard`** | Derived UI anchor value (DM7) | One anchored CAD coachmark binding `TargetControlId` + `HintId` + concise `WhyText` + quick actions (`Do with AI`, `Ask AI why`, `Open control`, `Dismiss`) | `(TargetControlId, HintId)` | Derived when BYOK ready and `Tooltips: On`; toggle state is session/local UI state | `VisibleCardCount`: additive |
| **`CadEditIntentPlan`** | Transient validated proposal entity (`COMMIT-04`) | One ordered list of closed `GeometryEditOp[]` (existing 5 + 6 guided CAD ops) pinned to `BaseAcceptedId` | `(ProposalId, BaseAcceptedId)` | Strictly transient until explicit user **Apply** (`AuthoringSession.CommitGuidedEdit`, `EditReceipt.Rail = "guided-edit"`, 1 Undo step) | `OperationCount`: additive |
| **`CadEditPreview`** | Transient compiled projection (DM7) | One deterministically compiled candidate `FoilDSL` + `Geometry.Assess` verdict + `TipChord` check + `BeforeAfterDiffRow[]` + optional feasible-bound repair plan | `(ProposalId, BaseAcceptedId, CandidateSurfaceHash?)` | Recomputed in `< 50 ms` on Hold-Policy toggle with 0 LLM tokens; discarded cleanly on Discard or Base Drift | `DeltaSpanMeters`, `DeltaAreaSquareMeters`, `DeltaAspectRatio`: non-additive |
| **`ContextualQaProposal`** | Transient grounded Q&A value (`AI-03`) | One validated explanation citing live wing/analysis context numerals and verified `KnowledgeCorpus` IDs | `(RequestId, BaseAcceptedId)` | Outbound wire metadata appends to local `assistant-audit.jsonl`; never mutates `.cfdw.json` | `CitationCount`: additive |

**Migration & Expansion Rule (DM16):**
- Expand-only: `EditReference` adds `"guided-edit"` (`Curve == null && Rule == null && VertexId` non-empty proposal ID) without altering any existing `EditReceipt` arm or `.cfdw.json` format version.
- Existing `foildsl "4.1"` wings remain byte-identical unless an applied edit uses a `4.2` tip feature (`SetTipTangent(Vertical)` / `SetTipRadius` / `SetTipCap(Rounded)`), in which case `EnsureHeader42` upgrades `"4.1" -> "4.2"` and 1-step Undo restores byte-identical `"4.1"`.

### 1.2 E7 End-to-End Surface List

| Layer | Exact Files & Responsibilities |
|---|---|
| **1. Store & Authoring Authority (`Core`)** | `src/CfdWorkbench.Core/AuthoringSession.cs`: `CommitGuidedEdit(operationId, expectedBaseAcceptedId, proposalId, candidateBytes)` atomic single-undo commit with base-drift guard + `"guided-edit"` `EditReference` arm. `FoilSource.Grammar..EOF` remains 100% untouched. |
| **2. Core Assistant Contracts, Validators, Compiler & Guide (`Core`, 0 I/O)** | `src/CfdWorkbench.Core/Assistant/AssistantContracts.cs` (`AssistantProposalKind.ContextualQa`), `AssistantResponseContract.cs` (`ContextualQa` + 6 extended `GeometryEdit` op schemas), `AssistantValidators.cs` (dispatch + delegation), `AssistantEvalSuite.cs` (`EvalThresholdsVersion = "2.1"`, `eval-13-guided-cad-edit`, `eval-14-contextual-qa`), plus new `GuidedAssistantContracts.cs`, `GuidedAssistantValidators.cs`, `GuidedAssistantCompiler.cs`, `GuidedNextActionEngine.cs`. |
| **3. Analysis Orchestration & Local Physics Preview (`Analysis`)** | `src/CfdWorkbench.Analysis/Assistant/GuidedAssistantService.cs`: Tier-0 `BuildNextActions`, grounded `Ask` Q&A via `AssistantService` (`ContextualQa`), conversational `Edit Wing` via `AssistantService` (`GeometryEdit`) → `GuidedAssistantCompiler.CompilePreview` → optional local `PanelMethod` / `ProductWingMethod` preview (`ANA-05`/`A5.1`/`COPY-941` disclosures), and deterministic offline starter preview helper. Zero banned `ArchitectureTests` Core calls. |
| **4. Desktop Surface & Copy (`Desktop`)** | `src/CfdWorkbench.Desktop/Assistant/GuidedAssistantCopy.cs` (`COPY-946..967`), `GuidedAssistantSidebar.axaml` & `.axaml.cs` (collapsible right-hand Area 2 CAD sidebar with `Guide · Ask · Edit Wing` tabs, all 8 hard states, per-instance `RadioButton` `GroupName`, balanced `+=`/`-=` in `OnDetachedFromVisualTree`, 100% `Styles.axaml` tokens), `ModelArea.axaml` & `.axaml.cs` (sidebar + tooltip toggle + ghost-vs-proposed canvas legend `COPY-962` coexisting cleanly with `CadAssistantBar`), `WorkbenchController.cs` (`ApplyGuidedEditPreviewAsync`). |
| **5. CLI (`Cli`)** | `src/CfdWorkbench.Cli/AssistantVerb.cs`: `cfd-workbench assistant guide <project> [--json]` (Tier-0 deterministic next actions) and `preview --area cad --kind contextual-qa` support. |
| **6. Spec & Copy Sync (`Docs`)** | `docs/specs/guided-ai-assistant.md` & `DESIGN.md` (`COPY-946..967` `proposed`), `docs/proof/guided-ai-assistant/README.md`. |

---

## 2. Exact Typed CAD Command Algebra & Compiler Invariants

### 2.1 Six Extended `GeometryEditOpKind` Verbs (`COMMIT-04`)

1. **`SetTipTangent`** (`rail`: `"leading" | "trailing"`, `tangentKind`: `"Free" | "Vertical"`) — delegates to `ChannelEdits.SetTipVertical` + `EnsureHeader42`.
2. **`SetTipRadius`** (`rail`: `"leading" | "trailing"`, `radiusMm`: `(0, 500]`) — ensures vertical tangent if enabled, solves exact handle via `ChannelEdits.WithTipRadius`; on envelope/proof/tip-chord refusal returns atomic `DSL-TIP-RADIUS-BOUNDS`, exact `MaxFeasibleRadiusMm` (`ChannelEdits.MaxFeasibleTipRadiusMeters` truncated down to `0.01 mm`), unchanged base bytes, and typed `RepairPlan` (`Use <max> mm feasible bound`).
3. **`SetTipCap`** (`tipMode`: `"Flat" | "Rounded"`, `capRatio`: `[0.25, 2.00]` optional defaulting to `1.00`) — delegates to `FoilSource.PatchTipCap` + `EnsureHeader42` when `"Rounded"`, computing `OverallSpanMeters` (`COPY-942`) and attaching `COPY-941`.
4. **`SetDrivingDimension`** (`dimension`: `"AspectRatio" | "Span" | "Area"`, `targetValue`, `holdPolicy`: `"HoldSpan" | "HoldArea" | "HoldRootChord"`) — deterministically computes scale factors:
   - `AspectRatio` under `HoldSpan`: `b' = b`, `S' = b² / AR'`, chord scale `k_c = S' / S` (uniformly scales `trailing(η) - leading(η)` around LE/quarter-chord);
   - `AspectRatio` under `HoldArea`: `S' = S`, `b' = √(AR' · S)`, chord scale `k_c = b / b'`;
   - `AspectRatio` under `HoldRootChord`: `c_root' = c_root`, `b' = b · (AR' / AR)`, `S' = S · (AR' / AR)`, `k_c = 1.0`.
   - Enforces `TipChord.Admits` (`DSL-TIP-CHORD-MIN`) and `Geometry.Assess` (`GeometryStatus.Certified`); returns precomputed `HoldPolicyOptionSummary[]` for instant zero-token UI switching.
5. **`TuneSectionProfile`** (`stationScope`: `"root" | "root-mid" | "mid" | "tip" | "all"`, `etaRange`: `[etaMin, etaMax]`, `mode`: `"CatalogReplace" | "ConstrainedCamberFit"`, `profileId` admitted GEN/My section, `holdSpanAndAr`: `bool`, `targetSpeedKn` optional) — replaces section assignments/profiles from admitted `Catalog` (or bounded CST camber delta in `ConstrainedCamberFit` checked against `MaxCstResidual = 6.5e-4 c`), guaranteeing `ΔSpan = 0`, `ΔArea = 0`, `ΔAR = 0` when `holdSpanAndAr: true`, and refusing disabled `VEND`/`LINK` or unknown profile IDs (`unadmitted-profile`).
6. **`AdjustRailSweep`** (`rail`: `"leading" | "trailing"`, `sweepDeltaDeg`: `[-25, +25]`, optional `outerCurvatureBias`: `[-0.5, +0.5]`, optional `straightenFactor`: `[0, 1]`, `preserveRootTangent`: `bool`, `preserveMinTipChord`: `bool`) — shifts outer B-spline CVs smoothly while preserving root G1 mirror lock (`P_1.y == P_0.y`) and optional linear straightening toward the root-to-tip chord line, then verifies `Bernstein.CertifyPositiveChord` (`DSL-EDGES-CROSS`) and `TipChord.MinimumMeters` (`DSL-TIP-CHORD-MIN`).

### 2.2 Named Patterns & Solution-Selection Ladder
- **Command Compiler + Preview Snapshot (`GuidedAssistantCompiler`):** Compiles a validated `GeometryEditDraftSpec` into an immutable `CadEditPreview` without mutating `AuthoringSession`, so preview, hold-policy toggles, and refusal repairs have zero side effects until explicit `CommitGuidedEdit`.
- **Single-Authority Validation (`AssistantResponseContract` + `AssistantValidators` + `GuidedAssistantValidators`):** Reuses strict duplicate-key JSON parsing, `ForbiddenGeometryOrPhysicsFields`, `Lab01CopyLint`, `FindUnsupportedNumeral`, and `IsAdmittedProfileId`.
- **Bounded `simplify:` markers:**
  - `// simplify: GuidedAssistantService offline starter helper maps the 4 canonical starter intents deterministically without invoking the LLM; ceiling: the 4 starter chips + free-text fallback routes to live BYOK AssistantService; upgrade trigger: if starter intents become user-configurable templates.`

---

## 3. Telemetry & Observability

- **LLM turns:** Reuse `AssistantService.TelemetryEmitted` (`assistant.request`: `RequestId`, `Area`, `ProposalKind`, `ProviderKind`, `ModelId`, `UsageInputTokens`, `UsageOutputTokens`, `DurationMs`, `Verdict`, `ErrorCode`) and `assistant-audit.jsonl` (never recording `0` for absent tokens; `"Not recorded"` on null).
- **Tier-0 guided actions:** `GuidedAssistantService` emits structured `GuidedActionTelemetry` (`ActionKind`: `"guide.refresh" | "cad.compile" | "cad.hold-policy" | "cad.apply" | "cad.undo" | "tooltip.toggle"`, `Outcome`, `ErrorCode?`, `DurationMs`, `OperationCount`) with zero foil names, paths, coordinates, or secrets.

---

## Adversarial analysis (STRIDE-lite)

| Trust boundary | STRIDE threat | Disposition | Control / rationale | Negative test |
|---|---|---|---|---|
| BYOK LLM response → `AssistantValidators` / `GuidedAssistantValidators` | **T:** LLM injects raw coordinates, B-spline knots, forces, scores, unknown fields, or duplicate JSON keys into `geometry-edit` | **mitigate** | Strict duplicate-key parser, `ForbiddenGeometryOrPhysicsFields` check, closed 11-op union allowlist, zero silent clamping | `GuidedValidators_RawCoordsAndForbiddenFields_Refused` |
| BYOK LLM response → `GuidedAssistantValidators` (`ContextualQa`) | **T / I:** LLM fabricates hydrodynamic numerals (`AI-03`), cites unknown KB IDs, emits shell commands, or uses `LAB-01` superlatives (`best`, `recommended`, `cavitation-free`) | **mitigate** | `FindUnsupportedNumeral` over live `SharedContextText` + `ExcerptLines`, `TryResolveCitations`, `SetupCopyLint`, and `Lab01CopyLint` withhold prose (`COPY-959`) | `GuidedValidators_ContextualQa_FabricatedNumeralAndLab01_Withheld` |
| User prompt & wing context → `PromptRedactor` → `ByokLlmTransport` | **I / T:** Local OS paths, usernames, hostnames, API keys, or prompt-injection payloads leak or hijack instructions | **mitigate** | `PromptRedactor` (`4,096 B` / `32,768 UTF-8 B` caps, `<<<CFDW_QUOTED_DATA` fencing + delimiter neutralization), `AI-04` byte-exact SHA-256 consent, `OsCredentialStore` live key check | `GuidedService_AskAndEdit_RedactsAndRequiresConsent` |
| Transient `CadEditPreview` → `AuthoringSession.CommitGuidedEdit` | **T:** Manual CAD edit advances accepted revision (`r4 -> r5`) while preview is open, causing stale overwrite | **mitigate** | `BaseAcceptedId` hash pin checked both at preview validation (`BuildGeometryEditDraft`) and inside `AuthoringSession.CommitGuidedEdit` lock (`AI-BASE-DRIFT` / `COPY-904`) | `GuidedCompiler_BaseRevisionDrift_BlocksCommitAndLeavesRevisionIntact` |
| Typed CAD ops → `GuidedAssistantCompiler` | **D / T:** Infeasible tip radius (`95 mm`), crossing rails, extreme AR (`22`), or disabled `VEND` profile (`e817`) corrupts wing geometry | **mitigate** | Atomic compilation on cloned `Definition` + `Geometry.Assess` + `Bernstein.CertifyPositiveChord` + `TipChord.Admits` + `IsAdmittedProfileId`; base revision stays byte-identical | `GuidedCompiler_InfeasibleTipRadius95mm_RefusedWithFeasibleRepair` |
| Desktop UI (`AI-01` & `AI-06`) | **E:** Guided AI sends network requests with no key or an unevaluated / v2.0-only model | **mitigate** | `AssistantService` gates live key + `EvalThresholdsVersion = "2.1"` live receipt before prepare & before transmit; zero tooltips rendered when no key | `GuidedDesktop_NoKeyOfflineState_ZeroTooltipsAndManualCadActive` |
| Local single-user edits | **R:** Local user modifies project file outside app | **accept** | Single-user offline desktop workbench; append-only `AcceptedRow` + `EditReceipt` (`"guided-edit"`) + `assistant-audit.jsonl` provide local audit trail | — |

---

## Privacy analysis (LINDDUN-lite)

| Data flow / category | LINDDUN finding | Disposition | Control / rationale | Retention & rights path |
|---|---|---|---|---|
| Outbound BYOK prompts (`Ask` & `Edit Wing`) | **D / I:** Foil filenames, user home paths, machine hostnames, or DRC attributions could identify the designer | **mitigate** | `PromptRedactor` strips OS paths, usernames, hostnames, secrets, and DRC attributions before `AI-04` consent preview; zero telemetry sent externally | Installation-local `assistant-audit.jsonl` (metadata only, no secrets), user-deletable |
| Tier-0 `GuideContextSnapshot` / `NextActionHint` / `GuidedActionTelemetry` | **L / I:** Local geometry inspection and guidance | **mitigate** | 100% local in-process C# (0 network calls, 0 tokens); telemetry excludes foil names, paths, coordinates, and secrets | Ephemeral in-memory; cleared on exit |
| `ContextualTooltipCard` toggle & `.cfdw.json` | **U / N:** Project files shared with collaborators must not carry personal AI state or keys | **mitigate** | Zero API keys, zero chat transcripts, and zero tooltip preferences are written into `.cfdw.json` | Local settings under OS user profile ACL |

---

## 4. Red-First Test & Live-Mutant Plan

1. **Core tests (`GuidedAssistantCoreTests.cs`):**
   - All 4 canonical CAD scenarios (Scenario 1 tip rounding `4.1 -> 4.2` + `COPY-942` overall span + 1-step Undo byte-identical `4.1` revert; Scenario 2 `AR 10` across `HoldSpan`, `HoldArea`, `HoldRootChord`; Scenario 3 `TuneSectionProfile` with exact `ΔSpan = 0`, `ΔArea = 0`, `ΔAR = 0`; Scenario 4 `AdjustRailSweep` LE sweep + TE straighten with positive-chord proof).
   - Refusals & repairs: `95 mm` tip radius → `DSL-TIP-RADIUS-BOUNDS` + exact feasible bound repair succeeds; `AR 22` under `HoldSpan` → `DSL-TIP-CHORD-MIN`; extreme crossing sweep → `DSL-EDGES-CROSS`; disabled `VEND` profile (`e817`) → `unadmitted-profile`; raw coordinates/forces → refused; base-revision drift → `AI-BASE-DRIFT`; `ContextualQa` `AI-03` ungrounded numeral & `LAB-01` superlative → `Withheld`.
   - `GuidedNextActionEngine`: Tier-0 deterministic 0-token hints for flat-tip `4.1` wing, rounded-tip `4.2` wing, `LAB-01` clean, `UX-17` verb ownership.
   - `AssistantEvalSuite` v2.1: `eval-13-guided-cad-edit`, `eval-14-contextual-qa`, `eval-12-physical-fidelity` reserved, v2.0 receipt triggers `AI-06` lockout.
2. **Analysis tests (`GuidedAssistantServiceTests.cs`):**
   - Tier-0 `BuildNextActions` offline, grounded `Ask` Q&A via real loopback `HttpListener` (`AI-03` pass & withhold, `LAB-01` withhold), conversational `Edit Wing` via loopback `HttpListener` + `GuidedAssistantCompiler` + local `PanelMethod` / `ProductWingMethod` preview (`ANA-05`/`A5.1`/`COPY-941` disclosures), `ArchitectureTests` clean.
3. **CLI tests (`GuidedAssistantCliTests.cs`):**
   - `cfd-workbench assistant guide example --json` (Tier-0 deterministic hints, exit 0, `LAB-01` clean) and `assistant preview --area cad --kind contextual-qa`.
4. **Desktop tests (`GuidedAssistantDesktopTests.cs`):**
   - All 8 hard states on `GuidedAssistantSidebar` (`no-key`, `guided-idle`, `tooltip-coach` + `Tooltips: Off` + `Escape` dismiss, `qa-grounded`, `cad-edit-preview` with 3 hold-policy radio buttons & per-instance `GroupName`, `base-drift`, `refused-floor` with 1-click feasible repair, `withheld-lab01`).
   - Integration in `ModelArea` (canvas overlay legend `COPY-962`, 1-step Undo via `WorkbenchController`, zero `LAB-01` violations across `COPY-946..967`, Light/Dark/HighContrast brush resolution, `TokenDisciplineTests` & `xaml-token-lint.py` clean).
5. **Live Mutants (minimum 4, verified KILLED & reverted):**
   - **M1:** Bypass base-drift check in `AuthoringSession.CommitGuidedEdit` / `BuildGeometryEditDraft`.
   - **M2:** Bypass `TipChord.Admits` / `WithinTipRadiusEnvelope` check in `GuidedAssistantCompiler`.
   - **M3:** Bypass `AI-03` `FindUnsupportedNumeral` check in `GuidedAssistantValidators.ValidateContextualQa`.
   - **M4:** Bypass `LAB-01` `Lab01CopyLint.CheckText` check in `GuidedAssistantValidators.ValidateContextualQa`.
