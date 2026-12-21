---
id: proposal-multi-model-rigor-foil-design
title: "Proposal: Google Gemini BYOK Integration and Multi-Model Rigor Council for Hybrid AI + Compute Foil Design"
type: doc
status: proposed
owner: "@t27-proposal-multi-model-rigor"
phase: "proposal — /create-proposal (exploratory, not an accepted specification)"
tags: [proposal, gemini, multi-model, rigor-protocol, council, hydrofoil, wing-design, studio, byok, hybrid-compute]
links:
  - { to: proposal-ai-multi-section-wing-goal-seeking, rel: refines }
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: relates-to }
  - { to: adr-0018-hybrid-multi-section-wing-strategy-and-goal-seeking, rel: depends-on }
  - { to: spec-guided-ai-assistant, rel: relates-to }
  - { to: design-byok-assistants, rel: depends-on }
  - { to: spec-cfd-workbench-v1, rel: relates-to }
  - { to: design-language, rel: relates-to }
  - { to: proposal-cli-centric-cfd-experience, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: spec-foildsl, rel: relates-to }
  - { to: rulings, rel: relates-to }
review-by: "2027-06-20"
summary: >-
  Exploratory proposal (not an accepted specification) to add Google Gemini as a third BYOK provider and a
  bounded T3 "Multi-Model Rigor Council" in which two or three frontier models from different providers first
  co-author wing candidates through CFD-Workbench's deterministic compute and then review each other's
  candidates as adversaries (author != reviewer), with a user-designated Coordinator model adjudicating
  against compute receipts. It names the two existing requirements the design would have to amend (AI-04
  single endpoint, COMMIT-04 closed proposal kinds) and lists the questions /specify must settle.
---

# Proposal: Google Gemini BYOK and a Multi-Model Rigor Council for Foil Design

> **Exploratory Proposal — Not an Accepted Specification.**
> This document explores an idea before `/specify`. It separates **Verified** facts about the repository (each with a `file:line` citation, read on branch `wave3e/t27-proposal-multi-model-rigor` at `c0a8647c`) from **Proposed** design and **Inferred** estimates. Nothing here is built or binding. Two parts of the design conflict with accepted requirements (`AI-04`, `COMMIT-04`); §2.4 names them, and `/specify` must settle them first.

- **Status:** Proposed (exploratory brainstorm, Ruling 369, track `t27-proposal-multi-model-rigor`)
- **Date:** 2026-12-20
- **Companion views:** [Interactive Multi-Model Council Explorer](multi-model-rigor-foil-design-interactive.html) *(council configurator, 4-stage walkthrough with spanwise plots, option comparison, and `/specify` decision workbench)* · [Static Rendered View](multi-model-rigor-foil-design.html)
- **Builds on:** [AI multi-section wing goal-seeking proposal](ai-multi-section-wing-goal-seeking.md) · ADR-0018 (`docs/adr/0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md`) · BYOK assistants design (`docs/design/byok-assistants.md`)

**Labels used in this document.** **Verified** = observed in the file at the cited line. **Proposed** = new design, not built. **Inferred** = an estimate from a stated model, not measured. **Flagged** = a conflict or risk that `/specify` must resolve. **Operator premise** = a constraint the operator stated and this proposal takes as given.

---

## 1. Problem and Opportunity

### 1.1 Why one model is not enough for coupled 3D foil trade-offs

ADR-0018 gives CFD-Workbench two strategy tiers today. T1 is the offline deterministic `OfflineWingStrategist`. T2 is the single-model `ByokWingStrategist`: one BYOK model proposes **one** archetype, the offline strategist compiles it, and offline candidates fill the rest of the list (`src/CfdWorkbench.Analysis/WingDesign/ByokWingStrategist.cs:133-178`).

A single model brings one set of training priors to a problem whose hard parts are **coupled**:

| Coupled trade-off | Why a single prior misjudges it |
|---|---|
| Root bending vs cruise `t/c` | A thinner root lowers cruise drag but raises bending stress and deflection. Text-trained priors favour the drag story because it is the one most often written about. |
| Washout vs high-speed tip loading | Washout protects the tip at takeoff (inboard-first stall). At 24+ kn the same washout can drive the tip to **negative lift**, which moves the suction peak to the pressure side and erodes cavitation margin there. |
| Tip Reynolds number vs laminar separation bubble (LSB) | High aspect ratio shrinks tip chord. Low tip `Re` at takeoff speed can collapse the LSB margin of a section that looks fine at root `Re`. |
| Gull arch vs roll–yaw coupling | Anhedral and gull arches change roll–yaw coupling and tip submergence in a bank. Model prose tends to treat arch as a feel parameter and not as a load-path and coupling parameter. |

**Inferred:** models from different providers have partly independent priors and failure modes, so a candidate that survives review by a model that did not write it is less likely to carry one model's blind spot. This is a hypothesis, not a measurement. The eval plan in §7 (Q-eval) is how `/specify` would test it.

### 1.2 The opportunity

Models do not need to talk to each other directly. They need to talk **through the deterministic compute engine**. Then every claim one model makes about another's candidate is a claim about a measured number, and the numbers come from `FoilDSL 4.3` compilation, the `K3D` rulebook, Tier-1 section screening, Tier-2 VLM/strip proxies and the `MultiFidelityGoalSeeker`. This proposal calls the bounded version of that idea the **T3 Multi-Model Rigor Council**. It applies the Rigor Protocol's stages (OPEN → collaborate → DISCONFIRM → CONVERGE) across 2–3 frontier models, and a user-chosen **Coordinator model** adjudicates.

**Operator premise (locked).** For hydrofoil design, CFD-Workbench always uses each chosen provider's most capable frontier model. It never routes foil design or adversarial physics review to a fast or lightweight tier.

### 1.3 Audience

- **Primary:** a solo foil designer in Studio who has keys for two or three providers and wants the strongest possible pre-CFD candidate before spending hours of 16-rank WSL OpenFOAM time on `/solve`.
- **Secondary:** the same designer offline or with one key. They must lose nothing: T3 degrades to T2, then T1 (`AI-01`).

---

## 2. Verified Repository Baseline

### 2.1 Readiness table

| Area | Verified state (citation) | What it means for this proposal |
|---|---|---|
| Provider enum | `AssistantProviderKind` has exactly two members, `Anthropic` and `OpenAiCompatible` (`src/CfdWorkbench.Core/Assistant/AssistantContracts.cs:97-101`). | Gemini needs a third member. |
| Credential store | `TargetName` is `"{prefix}/{slug}"` with prefix `CfdWorkbench/BYOK` (`src/CfdWorkbench.Persistence/Assistant/OsCredentialStore.cs:23`, `:103-104`). `ProviderSlug` maps each kind to a slug and **throws** on an unknown kind (`:106-111`). | Credentials are already sharded per provider. Gemini needs one new slug arm (`google-gemini`). Without that arm, `HasKey`/`ReadKey` throw. |
| Settings shape | `AssistantSettings` (`cfdw-assistant` v1, `CurrentVersion = 1`) holds **one** `ProviderKind`, **one** `EndpointUrl`, **one** `ModelId` and an optional `OptionalFastModelId` (`AssistantContracts.cs:126-143`). | Single active provider. This is the main bottleneck for a council. |
| Eval receipts | `EvalReceipts` is already a list, and every `AssistantModelEvalReceipt` carries `ProviderKind`, `EndpointOrigin` and `ModelId` (`AssistantContracts.cs:138`, `:218-229`). | Receipts can already describe several providers' models. The list does not need a new shape. |
| Eval gate | Eval suite v3.0, 15 items (`src/CfdWorkbench.Core/Assistant/AssistantEvalSuite.cs:45-54`; `V3 = "3.0"` at `src/CfdWorkbench.Core/Assistant/GuidedAssistantContracts.cs:186-189`). Eligibility is checked per model id at preview and again at execute (`src/CfdWorkbench.Analysis/Assistant/AssistantService.cs:232`, `:421`). | `AI-06` can gate each council seat and the Coordinator seat separately. |
| Model override | A request can override the model id, but the endpoint always comes from settings (`AssistantService.cs:227-235`). | Today an override can change the model, never the provider. |
| Fast model routing | The notebook swaps in `OptionalFastModelId` when `useFastModel` is set (`src/CfdWorkbench.Analysis/Notebook/NotebookOrchestrator.cs:440-444`). | A live path to a non-frontier model already exists. The frontier-only policy must close it structurally for foil work (Q-fast-pin). |
| Transport: endpoint | `ValidateEndpointUri` refuses any query string or fragment with `ASSISTANT-ENDPOINT-QUERY` (`src/CfdWorkbench.Analysis/Assistant/ByokLlmTransport.cs:137-142`). Redirects are off (`:78-84`). Responses are capped at 1 MiB (`:65`). | Gemini's `?key=` URL form is impossible by construction. The key must go in a header. |
| Transport: provider branches | Header choice (`:236-244`), target path (`:354-377`), body (`:420-458`) and response parsing (`:505`) are all `Anthropic`-else-OpenAI branches. | **Flagged risk.** A new `GoogleGemini` member with no new arms would silently send the Gemini key as `Authorization: Bearer` to `/v1/chat/completions`. Each branch must become an exhaustive `switch` that throws on an unknown kind. |
| Transport: scrubbing | `HeaderSecretRegex` scrubs `x-api-key` and `authorization` only (`ByokLlmTransport.cs:69-71`). `ScrubSecrets` also scrubs the active key plus its URL-encoded and Base64 forms (`:179-200`). | `x-goog-api-key` must be added to the regex. |
| Native JSON schema | A fixed allowlist of Anthropic model ids gets `output_config.format` (`ByokLlmTransport.cs:379-391`). OpenAI-compatible gets `response_format: json_object` (`:441-443`). | Gemini needs its own structured-output arm. |
| Prompt fencing | `PromptRedactor` wraps untrusted text in `<<<CFDW_QUOTED_DATA kind=".." id="..">>>` … `<<<END_CFDW_QUOTED_DATA>>>`, neutralises delimiter look-alikes inside the body, and caps each excerpt at 4,096 UTF-8 bytes and each prompt at 32,768 (`src/CfdWorkbench.Core/Assistant/PromptRedactor.cs:58-65`, `:98-100`, `:196-225`). | The same fence can carry one model's free text to another model (§4.2). |
| Strict JSON | Validators parse with `MaxDepth = 16`, no comments, no trailing commas (`src/CfdWorkbench.Core/Assistant/AssistantValidators.cs:240-245`). `Lab01CopyLint` checks display text (`:22-64`, applied at `:311`). The `WingStrategy` kind has its own validator (`:300`, `:1703`). | Every council envelope can reuse these rules. |
| T2 strategist | `ByokWingStrategist` enforces preview + SHA-256 consent, the eval gate and the fallback to offline (`ByokWingStrategist.cs:20-25`, `:102-128`, `:192-209`). It accepts 2–4 candidates (`:94`). | T3 is a generalisation of this class, not a new subsystem. |
| Archetype compiler | `OfflineWingStrategist.CompileArchetype` grounds each station profile in `CatalogEnvelopeEvaluator` (`src/CfdWorkbench.Analysis/WingDesign/OfflineWingStrategist.cs:150-152`), requires ≥ 3 valid `K3D-*` citations (`:158-160`), emits FoilDSL through `MultiSectionRecipeSeeder` (`:186`) and marks the result `GeometryCertified` (`:213`). | Every council candidate compiles through this one method. No second geometry authority. |
| Rulebook | 20 rules, version `k3d-wing/1` (`src/CfdWorkbench.Core/WingDesign/DesignPrincipleRulebook.cs:27-33`). `ValidateCitations` at `:196`. | The rulebook is a **citation check** on strategy, not a geometry certificate. This proposal does not call it "20-rule certification". |
| Goal seeker | `MultiFidelityGoalSeeker.Run` (`src/CfdWorkbench.Analysis/WingDesign/MultiFidelityGoalSeeker.cs:37`, `:87`) takes a `WingGoalSeekRequest` with `MaxEvalsPerArchetype = 8` and `WallBudgetSeconds = 300` by default (`:14-22`). `ExploitationGuard` fails candidates on low surrogate confidence, `Ncrit` spread and tip loading at `V_max` (`src/CfdWorkbench.Analysis/WingDesign/ExploitationGuard.cs:12-22`). | The "WingGoalSeeker" named in the brief is this class. The exploitation guard already catches the surrogate loopholes that Stage 3 adversaries look for. |
| Studio `/wing` | Subcommands are `help`, `brief`, `strategize`, `goal-seek`, `promote` (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.Wing.cs:102-116`). `/wing strategize` runs **only** the offline T1 strategist with `isNetworkCall: false` (`:173-211`). | **Verified gap:** T2 BYOK strategy is reachable only from the CLI (`src/CfdWorkbench.Cli/WingGoalSeekVerb.cs:264`), not Studio. Studio's council entry point would be its first network strategy path. |
| Settings dialog | The provider list has exactly the two current kinds (`src/CfdWorkbench.Desktop/Assistant/AssistantSettingsDialog.axaml.cs:65-66`). Endpoint defaults swap on provider change (`:425-432`). | The dialog needs a per-provider layout (§6.1). |

### 2.2 What is already ready

Per-provider DPAPI credential targets, list-valued receipts keyed by provider and model, quoted-data fencing, strict JSON options, the copy lint, the single archetype compiler and the exploitation guard all exist. The council is mostly **orchestration and settings** on top of them.

### 2.3 What is missing

1. A third provider in the enum, the credential slug, the transport (four branches), the scrubber and the settings dialog.
2. Settings that can hold more than one enabled provider, plus a council roster and a Coordinator seat.
3. Council envelopes, the orchestrator and the Studio surface.

### 2.4 Flagged conflicts with accepted requirements

| Requirement | Accepted text | Conflict | Proposed resolution for `/specify` |
|---|---|---|---|
| `AI-04` | "exactly one configured endpoint is used" (`docs/specs/cfd-workbench-v1.md:1239`). The notebook spec repeats it as a non-goal: "No multi-endpoint credential sprawl" (`docs/specs/ai-guided-design-notebook.md`, A1 non-goals). | A 2–3 provider council uses 2–3 endpoints by definition. | Amend `AI-04` for T3 only: **one configured endpoint per enabled provider**, each endpoint listed by origin in the batch consent preview, each with its own byte-exact payload and SHA-256, and one audit record per call. Single-provider workflows keep the one-endpoint rule unchanged. |
| `COMMIT-04` | "exactly six kinds" of typed proposal (`docs/specs/cfd-workbench-v1.md:214`). Later specs already extended it (for example `WingStrategy`, `AssistantContracts.cs:30`). | Council envelopes are new typed reply kinds. | Either one new kind, `WingCouncil`, whose sub-envelopes are stage-typed, or reuse `WingStrategy` for Stage 1–2 and add one review kind for Stage 3–4. Q7 asks which. |
| `LAB-01` | Product copy must not say "recommended", "best", "optimized" or "certified" without an A7 grant (`docs/specs/cfd-workbench-v1.md:1231`). | The brief's report field "Recommended Candidate" would fail the lint in the UI. | Keep `RecommendedCandidateId` as an internal field name only. UI copy says **"Council pick"** and **"Runner-up"**. |

---

## 3. Part I — Google Gemini BYOK Provider and Frontier-Only Foil Policy

### 3.1 `AssistantProviderKind.GoogleGemini` (Proposed)

| Concern | Proposed contract |
|---|---|
| Enum | Add `GoogleGemini` to `AssistantProviderKind`. Turn every `Anthropic`-else branch in `ByokLlmTransport` into an exhaustive `switch` with a throwing default, so the next provider cannot inherit the wrong wire format. |
| Credential | DPAPI generic credential target `CfdWorkbench/BYOK/google-gemini` (new arm in `OsCredentialStore.ProviderSlug`). |
| Default endpoint | `https://generativelanguage.googleapis.com` (new `AssistantSettings.DefaultGeminiEndpoint`). |
| Request | `POST /v1beta/models/{modelId}:generateContent`. The model id is a **path segment**, so `BuildTargetUri` must percent-encode it and refuse `/`, `?`, `#` and `:` inside the id. |
| Auth | Header `x-goog-api-key: <key>`. Never `?key=` — `ValidateEndpointUri` already refuses query strings (`ByokLlmTransport.cs:137-142`), and the built target URI must also carry no query. |
| Body | `systemInstruction.parts[].text` = system prompt (including `PromptRedactor.UntrustedDataSystemInstruction`); `contents[0].role = "user"`, `contents[0].parts[].text` = user prompt; `generationConfig.maxOutputTokens` = `PerRequestMaxTokens`; `generationConfig.responseMimeType = "application/json"`; `generationConfig.responseJsonSchema` (or `responseSchema` if the spike shows only that field is accepted) = the kind's schema. |
| Response | Concatenate `candidates[0].content.parts[].text`. Map `candidates[0].finishReason` other than `STOP` (for example `MAX_TOKENS`, `SAFETY`) to the existing truncation/refusal error kinds. Read `usageMetadata.promptTokenCount` / `candidatesTokenCount` into the audit entry, or write "Not recorded". |
| Scrubbing | Extend `HeaderSecretRegex` with `x-goog-api-key\s*[:=]\s*[^\s,;"']+`. |
| Eval | A Gemini model is ineligible until it has a passing **live** eval v3 receipt with `ProviderKind = GoogleGemini` (`AI-06`). |

> **assume:** the Gemini REST shape above (`x-goog-api-key` header, `:generateContent` path, `systemInstruction`, `generationConfig.responseMimeType`, `responseJsonSchema`/`responseSchema`, `finishReason`, `usageMetadata`) matches Google's public Gemini API as of the author's knowledge. **Confirm by:** a Spike Protocol run (`docs/proof/gemini-byok-spike/`, a short note plus the script) that sends one schema-bound request with a test key and records the redacted request and response shape. **If false:** the transport arm and the eval adapter change shape; the settings and council design do not.

### 3.2 Frontier-Only Model Policy for Foil Design (Proposed, from the operator premise)

1. **Scope.** The policy covers every foil-design call: T2 `WingStrategy`, all four T3 council stages, and the Coordinator seat.
2. **Curated frontier defaults per provider** (operator-named):

   | Provider | Frontier default for foil work | Verification state |
   |---|---|---|
   | Anthropic | `claude-fable-5-2` (current product default, `AssistantContracts.cs:158`); `claude-opus-5-5` as alternate | **Verified** in code; both ids are already in the native-JSON allowlist (`ByokLlmTransport.cs:384-391`). |
   | OpenAI | `gpt-6.3-astra` | **Operator premise, unverified.** No code or proof in the repo names it. |
   | Google Gemini | `gemini-4-carbon` | **Operator premise, unverified.** No code or proof in the repo names it. |

   > **assume:** `gpt-6.3-astra` and `gemini-4-carbon` are the exact API model ids of each provider's flagship reasoning tier. **Confirm by:** the live eval v3 run for each id, which fails with a transport `404` if the id is wrong. **If false:** the curated default changes; nothing else does.
3. **Structural exclusion of the fast tier.** Foil-design call sites never read `OptionalFastModelId`. The council builds its requests from `FrontierModelId` only, and a validator refuses a council request whose resolved model equals any profile's fast id (`WING-COUNCIL-NONFRONTIER`). Q-fast-pin asks whether to go further and retire `OptionalFastModelId`.
4. **Eval gate per seat.** Every enabled council seat **and** the Coordinator seat need a passing live eval v3 receipt for their exact provider + endpoint origin + model id. A seat without one is shown "Unevaluated on this model" and is excluded from the roster. It is never silently replaced.

### 3.3 `AssistantSettings` v2 (Proposed, expand–migrate–contract)

```text
cfdw-assistant v2
  Format, Version = 2
  Providers[]                       one profile per provider kind (at most one each)
    ProviderKind                    Anthropic | OpenAiCompatible | GoogleGemini
    Enabled                         bool
    EndpointUrl                     validated by ValidateEndpointUri
    FrontierModelId                 curated default or eval-gated custom id (Q5)
    OptionalFastModelId?            kept only for non-foil features, if Q-fast-pin keeps it
  ActiveProvider                    the single provider used by every non-council feature (unchanged behaviour)
  CouncilRoster[]                   2..3 ProviderKind values, each Enabled with a passing receipt
  CoordinatorProvider               one of the roster (Q2)
  CoordinatorModelId                defaults to that provider's FrontierModelId
  PerRequestMaxTokens, DailyRequestCap, TimeoutSeconds, ShowContextualTooltips   (unchanged)
  CouncilMaxCallsPerRun             default 10 (3N + 1 for N = 3)
  EvalReceipts[]                    unchanged shape, now holding receipts for several providers
```

- **Expand:** the loader reads v1 and builds v2 in memory with one provider profile from `ProviderKind`/`EndpointUrl`/`ModelId`, `ActiveProvider` = that kind, an empty roster and no Coordinator. Council mode stays off until the user enables a second provider.
- **Migrate:** the first save writes v2 and keeps the v1 file as `assistant-settings.v1.bak` (same rule as `COMMIT-03` for native files: never rewrite without an original copy).
- **Contract:** v1 reading is removed only after one release in which no v1 file was loaded (measured by a load-path counter, not assumed).
- **Invariant kept:** the settings file still contains zero secrets (`AssistantContracts.cs:126-128`).

---

## 4. Part II — Context-Building and Structured Communication Protocol (T3 Council)

### 4.1 Core invariant

Models communicate **only** through schema-validated typed JSON envelopes that CFD-Workbench mediates. Between every pair of stages the deterministic compute engine runs, and only its measured results move forward. There are no raw coordinates (`COMMIT-04`), no numbers that do not appear in compute receipts (`AI-03` numeral grounding), no direct model-to-model channel, and no tool calls from models. A candidate's status is set by its compute evidence, never by what a model says about it (`COMMIT-01`). History is append-only (`DM7`): every envelope, receipt and verdict is a fact row in the council ledger, never rewritten.

### 4.2 Cross-model prompt-injection fencing

A peer model's free text is **untrusted data** for every other model. Before any envelope field of type free text (`DesignThesis`, `Summary`, `MarkedAssumptions[]`, `FailureEdgeToWatch`, `AdversaryRationale`, `ProposedRepairOp.Reason`) reaches another peer or the Coordinator:

1. It is validated in the producing step: strict JSON (`MaxDepth = 16`, no comments, no trailing commas, duplicate keys refused — `AssistantValidators.cs:240-245`), the envelope's schema, and `Lab01CopyLint`.
2. It is wrapped with `PromptRedactor.BuildQuotedExcerpt` (`PromptRedactor.cs:196-225`) as `<<<CFDW_QUOTED_DATA kind="peer-thesis" id="cand-β">>>` … `<<<END_CFDW_QUOTED_DATA>>>`, which neutralises any fence look-alike inside the text (`:98-100`) and caps it at 4,096 UTF-8 bytes with a visible marker.
3. The receiving system prompt carries `PromptRedactor.UntrustedDataSystemInstruction` (`:64-65`).
4. Typed fields (ids, enums, numbers) are never fenced prose. They are re-validated against the catalog, the rulebook and the compute ledger, and anything that does not resolve is refused.

So a compromised or adversarial provider reply can at most put inert quoted text in front of another model. It cannot change a system instruction, a proposal field, a disposition or an action.

### 4.3 Shared `CouncilContextPacket` (compiled once per run)

| Field | Source (Verified where cited) |
|---|---|
| `BriefBlake3`, discipline, load, depth, span, area, AR, chords, TE floor, operating targets | `WingDesignBrief` (`src/CfdWorkbench.Core/WingDesign/WingBriefModels.cs:36-58`), the same shared-context fields `ByokWingStrategist.BuildPreviewRequest` sends today (`ByokWingStrategist.cs:211-235`). |
| Admitted section ids with envelope metadata | `CatalogEnvelopeEvaluator.EvaluateAll` (`src/CfdWorkbench.Analysis/WingDesign/CatalogEnvelopeEvaluator.cs:42-70`). LINK entries are excluded. |
| Rulebook ids, titles, confidence | `DesignPrincipleRulebook.GetAll()`, version `k3d-wing/1` (`DesignPrincipleRulebook.cs:33`, `:163`). |
| Knowledge snippets | `KnowledgeRetriever` (BM25 over the embedded, SHA-256-checked corpus, `src/CfdWorkbench.Core/Assistant/KnowledgeRetriever.cs:25-28`, `:91`), fenced as quoted data. |
| T1 baseline | `OfflineWingStrategist.Strategize` result and its Tier-1/Tier-2 numbers, as the deterministic reference every model sees. |
| Packet hash | `PacketBlake3` over the canonical packet bytes. Every envelope echoes it, and a mismatch is refused (`WING-COUNCIL-STALE-PACKET`). |

The packet is redacted once with `PromptRedactor` and shown once in a **single batch consent preview** (§4.6).

### 4.4 The four stages

```mermaid
sequenceDiagram
    autonumber
    participant U as Designer (Studio)
    participant W as CFD-Workbench orchestrator
    participant C as Deterministic compute
    participant M as Council models (2-3, parallel)
    participant K as Coordinator model
    U->>W: /wing council (brief + roster + coordinator)
    W->>W: compile CouncilContextPacket, redact, hash
    W->>U: batch consent preview (calls, origins, byte bounds, SHA-256 list)
    U->>W: consent
    W->>M: Stage 1 OPEN: packet
    M-->>W: CouncilHypothesisEnvelope x N
    W->>C: CompileArchetype + Tier-1 screen + Tier-2 polar matrix + guards
    C-->>W: Round-1 Candidate Ledger (blind ids)
    W->>M: Stage 2 COLLABORATE: packet + ledger
    M-->>W: CouncilCollaborationEnvelope x N
    W->>C: compile hybrids + MultiFidelityGoalSeeker
    C-->>W: Finalist Ledger
    W->>M: Stage 3 DISCONFIRM: each model gets only finalists it did not author
    M-->>W: CouncilAdversaryEnvelope x N
    W->>C: re-check every cited receipt, run deterministic repairs
    C-->>W: Verdict evidence
    W->>K: Stage 4 CONVERGE: ledger + verdicts + evidence
    K-->>W: CouncilConvergenceEnvelope
    W->>C: verify every adjudication against receipts
    W->>U: CouncilConvergenceCard, /wing promote, /solve
```

#### Stage 1 — OPEN: parallel frontier hypotheses and instant local compute

Each of the `N` models receives the packet and returns one `CouncilHypothesisEnvelope`:

```json
{
  "envelope": "cfdw-council-hypothesis/1",
  "packetBlake3": "b3:…",
  "proposal": {
    "archetypeTitle": "string ≤ 80",
    "summary": "string ≤ 600",
    "rootProfileId": "catalog id", "midProfileId": "catalog id", "tipProfileId": "catalog id",
    "planformOutline": "enum PlanformOutline",
    "archFamily": "enum ArchFamily",
    "archAngleDeg": 0.0, "sweepQuarterChordDeg": 0.0, "washoutDeg": 0.0,
    "citedRuleIds": ["K3D-…", "K3D-…", "K3D-…"],
    "provenance": [{ "fieldName": "…", "tag": "Stated|Inferred|Defaulted", "valueDisplay": "…", "reason": "…" }]
  },
  "designThesis": "string ≤ 800 (fenced when forwarded)",
  "markedAssumptions": [{ "belief": "…", "confirmBy": "…", "ifFalse": "…" }],
  "failureEdgeToWatch": { "channel": "cavitation|tip-re|root-bending|roll-yaw|stall", "operatingPoint": "takeoff|cruise|top-speed", "why": "…" }
}
```

`proposal` is exactly today's `WingStrategyProposal` (`AssistantValidators.cs:165-177`), so the existing validator applies. CFD-Workbench then runs, per candidate:

1. `OfflineWingStrategist.CompileArchetype` → FoilDSL 4.3, `GeometryCertified` or a refusal.
2. `ValidateCitations` (≥ 3 known `K3D-*`).
3. Tier-1 station screening at the operating points `takeoff`, `cruise`, `top-speed`.
4. Tier-2 VLM/strip proxy matrix, cavitation margin `σ − |Cp_min|` per station, root-bending proxy, and `ExploitationGuard`.

The result is the **Round-1 Candidate Ledger**. Candidate ids are blind (`α`, `β`, `γ`) and assigned by a seeded shuffle, so position does not reveal the author.

#### Stage 2 — COLLABORATE: compute-grounded co-synthesis

Each model receives the packet plus the ledger (blind ids, every metric, every guard verdict, and peers' theses fenced as quoted data). It returns one `CouncilCollaborationEnvelope`:

```json
{
  "envelope": "cfdw-council-collaboration/1",
  "packetBlake3": "b3:…",
  "ledgerBlake3": "b3:…",
  "hybrid": { "…": "same shape as Stage 1 proposal" },
  "inheritsFrom": [{ "candidateId": "α|β|γ", "trait": "root-section|mid-section|tip-section|arch|sweep|washout|planform", "ledgerMetricCited": "metric key" }],
  "goalSeekTargets": { "vary": ["chord", "twist", "arch", "root-tc"], "maxEvalsPerArchetype": 8, "objectiveNote": "string ≤ 300" }
}
```

- `inheritsFrom[].ledgerMetricCited` must name a metric key that exists in the ledger. A cited trait with no metric is refused.
- `goalSeekTargets` is bounded by `WingGoalSeekRequest` (`MultiFidelityGoalSeeker.cs:14-22`, at most 500 evaluations per archetype at `:106`). The orchestrator clamps it to the council's budget and shows the clamp.
- CFD-Workbench compiles each hybrid, then runs `MultiFidelityGoalSeeker` on the hybrids. Identical hybrids (same section triple, outline and arch, by the signature `ByokWingStrategist` already uses at `:240-241`) are merged, and every author is recorded. The output is the **Finalist Ledger**.
- **Lean path (Proposed):** if one Round-1 candidate Pareto-dominates every other candidate on every ledger metric, Stage 2 is skipped. This is a deterministic rule, not a model judgement. It brings the total to `2N + 1` calls.

#### Stage 3 — DISCONFIRM: cross-model adversarial review (`author ≠ reviewer`)

Each model receives only the finalists it did **not** author (authorship is known to the orchestrator, never to the reviewer), with the full ledger. It returns one `CouncilAdversaryEnvelope` with a list of findings:

```json
{
  "envelope": "cfdw-council-adversary/1",
  "packetBlake3": "b3:…",
  "ledgerBlake3": "b3:…",
  "findings": [{
    "targetCandidateId": "β",
    "stationOrChannel": "eta=0.92 | channel:twist",
    "dimension": "cavitation|tip-re-lsb|root-bending|stall-margin|roll-yaw|exploitation|manufacturing",
    "severity": "HardVeto|Major|Advisory",
    "computeReceiptCitation": { "ledgerRowId": "…", "metric": "…", "operatingPoint": "top-speed" },
    "proposedRepairOp": { "op": "ChannelDelta|AssignProfile|SetArchAngle|SetWashout", "target": "…", "delta": 0.0, "reason": "string ≤ 300 (fenced when forwarded)" },
    "adversaryRationale": "string ≤ 600 (fenced when forwarded)",
    "confidence": "Verified|Inferred|Flagged"
  }]
}
```

- A finding with no resolvable `computeReceiptCitation` is downgraded to `Advisory` and labelled "uncited".
- `proposedRepairOp` uses only typed edit verbs from the closed edit union. The repair is applied by deterministic code, recompiled and re-measured. A model never edits geometry.
- **Worked example (illustrative):** reviewer `Astra` flags finalist `β` (authored by `Fable`): "at top speed the tip section's measured lift coefficient is negative at `η = 0.98` and pressure-side `σ − |Cp_min|` margin is below zero" — `HardVeto`, citing the Tier-2 row, repair `SetWashout +0.6°`. The orchestrator applies the repair, re-runs Tier-2 and records both rows.

#### Stage 4 — CONVERGE: Coordinator adjudication and 3D RANS handoff

The Coordinator receives the Finalist Ledger, every finding (rationales fenced), and the orchestrator's **verdict evidence** for each finding (did the cited metric exist, does it show what the finding claims, did the repair change it). It returns one `CouncilConvergenceEnvelope`:

```json
{
  "envelope": "cfdw-council-convergence/1",
  "packetBlake3": "b3:…",
  "ledgerBlake3": "b3:…",
  "adjudications": [{ "findingId": "…", "ruling": "Upheld|Dismissed|UpheldRepaired", "evidenceRowId": "…", "note": "string ≤ 300" }],
  "recommendedCandidateId": "β-r1",
  "paretoRunnerUpId": "γ",
  "disconfirmedAlternatives": [{ "candidateId": "α", "reasonFindingIds": ["…"] }],
  "residualRisks": [{ "dimension": "…", "statement": "…", "verifyAt": "3D RANS /solve" }]
}
```

The orchestrator then **verifies the Coordinator deterministically**:

- `Dismissed` on a `HardVeto` stands only if the verdict evidence shows the cited metric does not support the veto. Otherwise the dismissal is refused and the veto stays.
- `UpheldRepaired` stands only if the post-repair row clears the vetoed metric.
- The Coordinator cannot clear a `HardVeto` on a candidate it authored without that re-compute proof (Q2).
- `recommendedCandidateId` must have no standing `HardVeto`.

Studio shows the result as a `CouncilConvergenceCard` (§6.2): **Council pick**, **Runner-up**, **Disconfirmed alternatives**, and an expandable **Council debate provenance**. The path onward is unchanged: `/wing promote <slug>` → `/solve` (16-rank WSL OpenFOAM, with its own consent, `COMMIT-05`). Every council candidate stays at its tier on the `COMMIT-01` ladder (Tier-2 proxy evidence is not CFD evidence).

### 4.5 Call budget (derived from constants, not measured)

| Quantity | Bound | Source |
|---|---|---|
| Calls per full run | `3N + 1` = 7 (N = 2) or 10 (N = 3) | Stage 1–3 one call per model each, plus one Coordinator call. |
| Calls per lean run | `2N + 1` = 5 or 7 | Stage 2 skipped by the dominance rule. |
| Prompt bytes per call | ≤ 32,768 UTF-8 bytes | `PromptRedactor.MaxPromptUtf8Bytes` (`PromptRedactor.cs:59`). |
| Output tokens per call | ≤ `PerRequestMaxTokens`, default 8,192 | `AssistantContracts.cs:145-147`. |
| Share of the default daily cap | 10 of 50 calls (20 %) for a full 3-model run | `DefaultDailyRequestCap = 50` (`AssistantContracts.cs:150`). |
| Wall-clock, model part | ≤ 4 × `TimeoutSeconds` (90 s default) = 360 s upper bound, because calls inside a stage run in parallel | `AssistantContracts.cs:154`. |

**Inferred:** the one measured reference is the slowest `claude-fable-5-2` call, 40.7 s (`AssistantContracts.cs:153`). Gemini and OpenAI frontier latencies on this workload are **Not recorded**. The council must emit per-stage, per-seat duration, token and failure counters on the normal path (`wing.council.*` beside the existing `wing.strategize.*` meters, `OfflineWingStrategist.cs:15-22`) so the first real runs replace this estimate.

### 4.6 Consent, quorum and degradation

- **One batch consent.** Before any call, the preview lists: every endpoint origin, every seat's model id and receipt date, the maximum call count, the byte and token bounds above, and the SHA-256 of the packet. Each actual call still has its own byte-exact payload and hash in the audit log. A call whose payload is not covered by the consented packet hash plus a stage template is refused (Q3).
- **Quorum ≥ 2.** If one of three seats fails after the existing retry (timeout, `429`, transport error), the council continues with two and shows a "2-model council" provenance badge. Below two, it falls back to T2 with the remaining seat, then T1, and says so (Q4).
- **Offline.** No keys or no network → T1 `OfflineWingStrategist`, exactly as `ByokWingStrategist.FallbackReport` does today (`ByokWingStrategist.cs:192-209`).

---

## 5. Part III — Three Distinct Alternatives (Simplifier disconfirmation)

### Option A — One-shot parallel blind ensemble ("best-of-N" surrogate pick)

Send the packet to N models once, compile everything, rank by Tier-2 proxy, show the top one.

- **For:** N calls; fastest; no new envelope kinds beyond `WingStrategy`; easiest consent story.
- **Against:** no cross-pollination of traits; no model ever checks another's candidate; the ranking trusts the surrogate, so a candidate that exploits a proxy loophole the `ExploitationGuard` does not cover wins.

### Option B — Bounded 4-stage compute-mediated council with a designated Coordinator (**proposed direction**)

As specified in Part II.

- **For:** deterministic compute between every stage; author ≠ reviewer; hard bound on calls and bytes, so a batch consent is possible; full T3 → T2 → T1 degradation; reuses the archetype compiler, goal seeker, guard, redactor and validators.
- **Against:** 2–3× the calls of Option A; four new envelope schemas and their eval cases; needs the `AI-04` and `COMMIT-04` amendments.

### Option C — Free-form multi-agent chat bus with direct tool calling

Models talk in a shared thread and call compute tools themselves.

- **For:** maximum flexibility; models can ask each other questions.
- **Against:** unbounded turns and cost; payloads are not known in advance, so `AI-04` byte-exact consent is impossible; persuasive prose can carry a decision past the numbers; tool calls from model output are an untrusted-content-to-action path.

### Comparison

| Criterion | A · Blind ensemble | **B · Bounded council** | C · Chat bus |
|---|---|---|---|
| Calls (N = 3) | 3 | 7–10 | Unbounded |
| Wall-clock, model part (upper bound) | 1 × timeout | 3–4 × timeout | Unbounded |
| Cost predictability | Exact | Exact upper bound | None |
| Cross-model synergy | None | Stage 2 trait inheritance, metric-cited | High but unverified |
| Surrogate-exploitation defence | `ExploitationGuard` only | Guard + cross-model adversaries citing receipts | Depends on prose |
| `AI-04` batch consent | Yes (with amendment) | Yes (with amendment) | No |
| `AI-06` per-seat gate | Yes | Yes, plus Coordinator seat | Hard to define |
| New typed kinds | 0 | 1–2 (Q7) | Tool schemas |

**Simplifier note.** Option A is a strict subset of Option B (Stage 1 plus a deterministic pick). A `/specify` run could ship A first behind the same settings v2 and envelopes, then add Stages 2–4. That keeps the first slice small without picking a different architecture.

---

## 6. Part IV — Studio and Settings UX Surface

### 6.1 `AssistantSettingsDialog`

- One card per provider (**Anthropic**, **OpenAI-compatible**, **Google Gemini**), each with: Enabled, endpoint, frontier model (curated default, "Custom…" behind Q5), key status (stored / not stored, never the key), and an eval badge: **Evaluated v3 · date**, **Unevaluated on this model**, or **Evaluation failed — below threshold** (existing labels, `AssistantEvalSuite.cs:55-57`).
- A **Council** group, shown only when two or more provider cards are Enabled and evaluated: roster checkboxes (2–3), **Coordinator model** dropdown limited to roster members with a passing receipt, and the derived call bound ("Full run: up to 10 calls · 20 % of daily cap").
- Single-provider users see today's dialog plus one extra provider option. The council group stays hidden.

### 6.2 Studio

- **Entry:** `/wing council` (new subcommand beside `strategize` and `goal-seek`), or a natural-language foil brief when Council Mode is on.
- **Progress:** the existing busy card streams one line per stage and per seat ("Stage 2 · COLLABORATE · Astra done · Carbon running · Fable done"), with Cancel. Cancelling keeps every completed ledger row.
- **Result:** a `CouncilConvergenceCard` in the transcript, docked or inline like other cards, and the existing `WingCandidatePane` (`StudioWorkspaceView.Wing.cs:73`) for the candidates. Model attribution appears here for the first time (Q1). "Council debate provenance" expands to show, per finding: reviewer, target, cited row, ruling, and the evidence row.
- **Hard states:** no keys (offer T1 and "Configure keys"); one key (offer T2); seat unevaluated (seat greyed with reason); quorum lost (2-model badge or fallback notice); a stage refused by validation (the refused envelope's reason, never the raw reply); all candidates vetoed (no Council pick; show the vetoes and the T1 baseline).
- **Copy:** `LAB-01` applies. "Council pick", never "Recommended". "Geometry checked", never "Certified".

---

## 7. Part V — Open Questions for `/specify`

Each question uses the Decision Interrogation shape: **Question · Needed for · Options · Recommended default.**

**Q1 — Attribution.** Should models see who authored each candidate?
- *Needed for:* Stage 2 and Stage 3 prompt templates; sycophancy and brand-bias defence.
- *Options:* (a) blind `α/β/γ` throughout, attribution in Stage 4 report and UI; (b) attributed throughout; (c) blind also to the Coordinator.
- *Recommended default:* (a) Blind candidate ids during collaboration and adversarial critique; full model attribution revealed in the Stage 4 Coordinator report and the UI.

**Q2 — Coordinator participation.** Is the Coordinator also an author?
- *Needed for:* call count (`3N + 1` vs `3N + 2`) and the conflict-of-interest rule.
- *Options:* (a) participates in Stages 1–3 and adjudicates Stage 4; (b) adjudicates only (an extra seat); (c) rotates.
- *Recommended default:* (a) The Coordinator participates as a Stage 1/2 author and adjudicates Stage 4, but cannot clear a `HardVeto` on a candidate it authored without deterministic re-compute proof.

**Q3 — `AI-04` consent granularity.** One consent or one per call?
- *Needed for:* the `AI-04` amendment text and the consent UI.
- *Options:* (a) one batch consent covering the bounded maximum; (b) per stage; (c) per call.
- *Recommended default:* (a) A single upfront Council Batch Consent preview covering the bounded maximum call and byte/token budget over the shared redacted packet, with per-call hashes still audited.

**Q4 — Quorum and partial failure.**
- *Needed for:* the orchestrator's error paths and provenance badges.
- *Options:* (a) quorum ≥ 2, degrade; (b) all-or-nothing; (c) retry indefinitely.
- *Recommended default:* (a) Quorum ≥ 2 frontier models. If one of three times out or returns `429` after the existing retry, continue as a 2-model council with an explicit badge; below two, fall back to T2, then T1.

**Q5 — Frontier id pinning vs override.**
- *Needed for:* settings validation and the eval matrix.
- *Options:* (a) curated defaults only; (b) curated defaults plus an advanced custom id behind gates; (c) free text.
- *Recommended default:* (b) Curated frontier defaults per provider (Claude Fable/Opus, GPT-6.3-Astra, Gemini 4 Carbon), with an advanced custom frontier id that requires a passing live eval v3 receipt and a frontier-capability gate (`/specify` defines the gate; one candidate is "passes the council envelope eval cases").

**Q6 — When to run the goal seeker.**
- *Needed for:* wall-clock budget and Stage 3 input.
- *Options:* (a) a quick single-evaluation compile + VLM check after Stage 1, full search on Stage 2 finalists; (b) full search after Stage 1; (c) only after Stage 4.
- *Recommended default:* (a) Fast compile + Tier-2 check after Stage 1; full multi-point `MultiFidelityGoalSeeker` search on the Stage 2 finalists before Stage 3 review.

**Q-fast-pin — Scope or retire `OptionalFastModelId`.**
- *Needed for:* the frontier-only policy to be structural, not a convention. Today the notebook routes to the fast id (`NotebookOrchestrator.cs:440-444`).
- *Options:* (a) keep the field but move it into each provider profile and make foil-design call sites unable to read it (type-level: council and `WingStrategy` requests take a `FrontierModelId` value type); (b) retire the field entirely; (c) keep today's behaviour and rely on a validator.
- *Recommended default:* (a) Scope it. Non-foil features may keep a fast model. Foil-design requests are built from a `FrontierModelId` type that has no conversion from the fast id, plus the `WING-COUNCIL-NONFRONTIER` validator as a second line.

**Q7 — Proposal kinds (`COMMIT-04`).**
- *Needed for:* the spec amendment and `AssistantContractInventory`.
- *Options:* (a) one new kind `WingCouncil` with stage-typed envelopes; (b) reuse `WingStrategy` for Stages 1–2 and add `WingCouncilReview` for Stages 3–4.
- *Recommended default:* (b), because Stages 1–2 are already `WingStrategyProposal`-shaped and reuse its validator and eval cases.

**Q-eval — How to prove the council beats one model.**
- *Needed for:* the claim in §1.1, which is Inferred.
- *Options:* (a) a fixed brief set where T2 (each provider alone) and T3 run on the same packets, scored only by deterministic metrics and guard outcomes; (b) human judgement.
- *Recommended default:* (a) with the brief set and scoring fixed at design time, as `AI-06` requires for thresholds.

---

## 8. Handoff

If the operator chooses this direction, `/specify` should settle Q1–Q7, Q-fast-pin and Q-eval, write the `AI-04` and `COMMIT-04` amendments first, and split delivery into:

1. **Gemini provider** (enum, slug, four transport arms behind exhaustive switches, scrubber, dialog, eval v3) after the Spike Protocol run in §3.1.
2. **Settings v2** (expand–migrate–contract) with per-seat eval gating and the fast-pin rule.
3. **Option A slice** (Stage 1 + deterministic pick) on the new settings.
4. **Stages 2–4**, the `CouncilConvergenceCard` and `/wing council`.

Then `/design-slice` per slice. Nothing here is accepted until that `/specify` run closes.
