---
id: investigation-notebook-schema-refusal
title: "Investigation: Notebook brief refused — \"unknown field 'schema' is not allowed in requirement-decomp\""
type: investigation
status: active
owner: "@timianmalloo"
phase: investigate
tags: [assistant, notebook, byok, validator, prompt-contract, eval-gate]
links:
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: design-ai-guided-design-notebook, rel: relates-to }
  - { to: design-byok-assistants, rel: relates-to }
  - { to: proof-notebook-schema-refusal, rel: relates-to }
  - { to: proof-assistant-live-eval, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2026-12-30"
summary: >-
  The Notebook's first step refused the model's answer because its JSON had a root key "schema". Verified: the strict
  validator requires exactly kind/foilReq/summary/provenance and an EBNF-valid FoilReq 1.0 string, but the prompt the
  app sends names none of them. It says only "return strict JSON matching the requested schema", and no schema is sent.
  The same gap is at all 14 assistant request sites. It survived because every test and the Settings "evaluate model"
  gate score canned responses, never a live model. Two classes registered. Repairs P1-P4 implemented red-first on
  2026-11-30 (operator-approved, including the P3 token cost). Live-confirmed on claude-sonnet-5-5: the refused decomp brief
  now validates, and the live eval meets 10 of 11 items (docs/proof/assistant-live-eval).
---

# Investigation: notebook-schema-refusal

- **Status:** Root cause verified · P1–P4 implemented 2026-11-30 (branch `fix/assistant-response-contract`) · live-confirmed on `claude-sonnet-5-5` (`docs/proof/assistant-live-eval`)
- **Severity / tier:** T1. The AI-guided design path cannot complete its first step for any model. No data loss. The fail-closed validator did its job.
- **Reported by / date:** the operator, 2026-11-30
- **Related spec/design:** `docs/specs/ai-guided-design-notebook.md` (§106, §513), `docs/design/ai-guided-design-notebook.md` (§150), `docs/design/byok-assistants.md` (§588, §641)
- **Reproduction script and observed lines:** `docs/proof/notebook-schema-refusal/README.md`

Labels: **Verified** = observed in this session (a probe line or a file:line read); **Inferred** = reasoned from code, not run; **Flagged** = cannot be settled here.

## Symptom

The operator started the AI-assisted foil design path (Notebook) with an Anthropic BYOK key. The app showed:
*"Proposal refused by deterministic validator: Proposal refused: unknown field 'schema' is not allowed in requirement-decomp."*
Expected: the brief is decomposed into a FoilReq 1.0 document and shown for review.

## Reproduction

`dotnet run docs/proof/notebook-schema-refusal/probe.cs` (no key, no network).

- **E1 (Verified):** the production validator returns `Shown` for a valid requirement-decomp fixture. It returns `Refused`, `reason=extra-field:schema`, with the operator's exact message, when one root key `"schema"` is added. So that key is necessary and sufficient for this message.
- **E2 (Verified):** the probe builds the exact decomp payload the Notebook sends: the fixed system prompt, the `TrustedDecompDirective` constant (read by reflection), the quoted brief and the 3 embedded knowledge snippets, all through `PromptRedactor.RedactPayload`. That is the same composition as `AssistantService.BuildOfflinePreview`. The payload (2,300 B) contains none of `foilReq`, `provenance`, `fieldName`, `valueDisplay`, `"summary"` or `foilreq "1.0"`. The only shape word in it is "schema".

The operator's raw model response is not persisted (`AssistantService.cs:426` validates `RawText` and keeps only the verdict), so the full shape the model returned is **Flagged**.

## Timeline

- 2026-10 (Wave 11): `byok-assistants.md` designs the strict validators (unknown keys fail closed, §588) and a transport body with no response-shape field (§641).
- Spec `ai-guided-design-notebook.md` §106/§513 promises a canonical JSON Schema `cfdw-foilreq-1`, to be "frozen in `/design-slice`".
- The design-slice (§150) freezes the validator side and specifies a one-line directive (*"Decompose the quoted brief into FoilReq 1.0 JSON."*). `cfdw-foilreq-1` appears nowhere else in the repo (**Verified**, grep).
- 2026-11-27 `204f3c5e` (Wave 13B core): `ValidateRequirementDecomp` and `TrustedDecompDirective` land in the same commit.
- 2026-11-30: first live use; refused.

## System map (the failing path)

`NotebookWorkspaceView.axaml.cs:417` → `NotebookOrchestrator.PrepareDecompPreviewAsync` (`:87`) → `PrepareInternalAsync` (`:464`: system prompt *"…return strict JSON matching the requested schema."*, user prompt = directive `:62`) → `AssistantService.BuildOfflinePreview` (`:258–283`: adds knowledge snippets, redacts) → consent → `ByokLlmTransport.BuildRequestBody` (`:381–393`: Anthropic body is `model`, `max_tokens`, `system`, `messages` only) → `ParseProviderResponse` (`:467–476`: concatenates text blocks, adds nothing) → `AssistantValidators.ValidateRequirementDecomp` (`:1640–1646`: closed root allowlist) → refusal.

The structure has a producer, the model, that must meet a closed contract. The only copy of that contract sits in the consumer, the validator. Nothing carries it from consumer to producer.

## Hypotheses considered (Ishikawa: prompt · transport · validator · model · data)

| # | Hypothesis | Evidence | Verdict |
|---|---|---|---|
| H1 | The prompt never states the response contract, so the model invents a shape | E2; `NotebookOrchestrator.cs:62,467`; `ByokLlmTransport.cs:381–393` | **Verified** (absence observed); that the absence caused this *specific* key is **Inferred** — see Disconfirmation |
| H2 | The model was given the schema and disobeyed | E2: no schema in system or user text; the transport body has no other channel | **Ruled out** |
| H3 | The validator is wrong to refuse `schema` | `byok-assistants.md:588` mandates fail-closed on unknown keys; E1 shows it behaves as designed | **Ruled out**: the validator is correct |
| H4 | The transport wraps or alters the model text | `ByokLlmTransport.cs:467–476` only appends `text` blocks | **Ruled out** |
| H5 | A knowledge snippet injected a schema-like instruction | E2 wire text: the 3 snippets (tip chord, setup soft targets, solver recovery) mention no schema or keys | **Ruled out** |

## Verified root cause

**Proximate (Verified, E1):** the model's JSON had a root key `schema`, and the closed allowlist `["kind","foilReq","summary","provenance"]` (`AssistantValidators.cs:1640`) refused it.

**Root (Verified, E2 + file reads):** the response contract exists only inside the validator and is never sent to the model. That contract is the four root keys, the provenance item shape (`fieldName`, `tag`, `valueDisplay`, `reason`) and the FoilReq 1.0 grammar inside `foilReq`. The system prompt asks for "JSON matching the requested schema", but no schema is requested and the request body carries no structured-output constraint. The model has to guess the field names and a DSL grammar it has never seen. A guess will rarely match a closed allowlist. The word "schema" in the prompt makes a `"schema": …` key a natural guess (**Inferred**; the raw response is not kept).

**Systemic (Verified, doc reads):** the spec deferred the canonical schema (`cfdw-foilreq-1`) to the design-slice. The design-slice froze only the consumer side and left the producer side as a one-line directive. Nothing in the design names a duty to send the contract.

**Why it survived (Verified):**
1. Every automated test feeds the validator a canned response written by the same hand as the validator. Examples are the eval fixtures (`AssistantEvalSuite.cs:571`) and the fake transports. That is a tautology: the shape always matches.
2. Prompt tests assert only what must *not* be in the payload (secrets, paths, users: `AssistantServiceTests.cs:395–399`, `AssistantDomainTests.cs:72–81`). None asserts what *must* be there.
3. The Settings dialog's "Evaluate model" runs the suite with `liveWire: UseLiveWireEval` (`AssistantSettingsDialog.axaml.cs:174`). That property defaults to `false` and nothing in `src/` or `tests/` sets it. Offline mode scores `ExpectedRawResponse` (`AssistantService.cs:532`). Its receipt does not record the mode, and `CheckModelEligibility` (`AssistantEvalSuite.cs:206–247`) accepts it. So any model becomes "Evaluated" and enabled without ever being called. A live eval would have shown the gap first, since its prompt (`AssistantService.cs:537`) carries no contract either (**Inferred**).

## Disconfirmation (Adversary pass)

- *Claim attacked:* "the missing contract caused the refusal". *Competing cause:* the model would have added `schema` even with the contract in hand. The evidence can't fully exclude this without the raw response. It does not change the fix, though: with no contract, no model can reliably produce the closed shape and the FoilReq grammar. That is **Verified** by E2 as a necessary gap, whatever this one response held. If `schema` had been absent, the next refusal would most likely be a FoilReq parse error (`AssistantValidators.cs:1676–1678`), because the grammar is never sent either (**Inferred**).
- *Does it explain all the evidence?* Yes: the exact message (E1), the instant first-use failure (from the timeline), and the green tests and "Evaluated" status (why-it-survived 1–3).
- *Is the 5-Whys stopped too high?* "No contract in the prompt" → why? There was no single declared contract to render, and the validator holds its own literal key sets → why? The spec deferred `cfdw-foilreq-1` and the design-slice didn't produce it → why was that not caught? No gate calls a real model and no test asserts the contract is present. The plan below repairs the bottom two levels, not just the top.
- **Gate verdict:** diagnosis holds; one sub-claim (the exact response shape) stays Flagged.

## Proposed fix (the instance)

1. **One contract, two readers (derive, don't store).** Add a per-kind response contract in Core (`AssistantResponseContract`). It lists the closed root keys and their types, the nested item shapes, and one canonical valid example (today's eval fixture). For `RequirementDecomp` it also carries the FoilReq 1.0 grammar summary and an example DSL. `ValidateRequirementDecomp` reads its allowlist from the contract, replacing the literal at `:1640`. `AssistantService.BuildOfflinePreview` appends the contract text to the **system** prompt as trusted text, not as a quoted excerpt. It is then inside the consent preview and its SHA-256 automatically.
2. **Keep the validator fail-closed.** Do not add `schema` to the allowlist. That would mask the gap, and the next refusal would be the DSL.
3. **Fix the misleading sentence.** The system prompt should say "matching the contract below", followed by the contract.
- **Blast radius:** the prompt text of the Notebook decomp call grows by an estimated 1–2 KB, within the 32,768 B cap (`NotebookOrchestrator.cs:59`); the bytes are to be measured in phase 1. Consent hashes change by design. No stored data changes.
- **Rollback:** revert the commit. The validator behaviour is unchanged, so a rollback restores today's refusal and nothing worse.
- **Regression test (red first):** `NotebookDecompPayload_CarriesRequirementDecompContract` builds the decomp payload through `BuildOfflinePreview`. It asserts the payload contains every key in the contract's root set and the `foilreq "1.0"` header. E2 already shows this assertion fails on current code.

## Generalization

**Class 1: LLM-CONTRACT-ENFORCED-NOT-SENT.** A strict validator enforces a closed response shape, but the request to the model never states that shape. The producer has to guess the consumer's contract.
*Signature:* an `allowedRoot` set or `TryGetRequiredString(root, "<key>")` in a validator, with the matching request's `SystemPrompt`/`UserPrompt` containing none of those key names.

Siblings (each **Verified** by reading the string sent at the site against its validator's key set):

| # | Request site | Kind | What the prompt says | Validator keys (file:line) | Contract sent? |
|---|---|---|---|---|---|
| 1 | `NotebookOrchestrator.cs:62` | RequirementDecomp | "strict requirement-decomp JSON… FoilReq 1.0 DSL…" | `AssistantValidators.cs:1640` | **No (this instance)** |
| 2 | `NotebookOrchestrator.cs:65` | CandidateIntentDelta | "bounded candidate-intent-delta JSON" | `CandidateIntentValidator.cs:101` | No |
| 3 | `NotebookOrchestrator.cs:68` | CandidateIntentDelta (repair) | "Repair the quoted candidate-intent-delta JSON" | `CandidateIntentValidator.cs:101` | No |
| 4 | `NotebookOrchestrator.cs:71` | AnalysisExplanation | "strict AnalysisExplanation JSON" | `AssistantValidators.cs:651` | No |
| 5 | `AnalysisPanel.axaml.cs:127` | AnalysisExplanation | "Return strict JSON." | `AssistantValidators.cs:651` | No |
| 6 | `ModelArea.axaml.cs:1012` | GeometryEdit | names `baseAcceptedId` only | `AssistantValidators.cs:556` | Partly (1 of 4 keys) |
| 7 | `ResultsWorkspaceView.axaml.cs:784` | ResultsExplanation | does not ask for JSON at all | `AssistantValidators.cs:1050` | No |
| 8 | `RunWorkspaceView.axaml.cs:139` | CaseDiff | "typed case-diff JSON" | `AssistantValidators.cs:946` | No |
| 9 | `SetupWorkspaceView.axaml.cs:154` | SetupSeed | "strict setup-seed JSON with … provenance" | `AssistantValidators.cs:357` | No |
| 10 | `SolverSetupView.axaml.cs:725` | EnvironmentStep | "AI-11 explanation or allow-listed environment-step JSON" | `SetupAssistantValidator.cs:99,125` | No |
| 11 | `ExperimentSetupView.axaml.cs:105` | ExperimentConfig | "strict experiment-config JSON" | `AssistantValidators.cs:713,782` | No |
| 12 | `AssistantVerb.cs:232` (CLI, every kind incl. RunFailureExplanation) | any | "matching the area schema" | all of the above + `:894` | No |
| 13 | `AssistantService.cs:537` (live eval) | every eval kind | "matching the CFD-Workbench schema" | all | No |
| 14 | `NotebookWorkspaceView.axaml.cs:731` (payload-preview button) | RequirementDecomp / CandidateIntentDelta | "Decompose or synthesize…" | n/a | No, and it previews a payload that is **never sent**: the real call uses directive #1/#2. That is a separate consent-fidelity finding. |

Ruled out: none. All 14 request sites carry the class. Every live assistant proposal in the app depends on the model guessing the shape.

*Broader rule:* **a validator and the prompt for its kind share one declared contract. The prompt renders it and the validator reads it, so neither copy can drift.**
*Class-prevention control:* a contract-presence test over every `AssistantProposalKind`. For each kind it builds the payload its production call site sends and asserts that every required root key from that kind's contract appears in the payload. Red on current code at all 14 sites.

**Class 2: EVAL-GATE-SCORES-OWN-FIXTURES** (related to `GATE-VACUOUS-FILE-TYPE`). An eligibility gate certifies a model by scoring canned responses written next to the validator. It never calls the model, and its receipt does not say so.
*Signature:* `rawResponse = evalCase.ExpectedRawResponse` feeding a receipt that `CheckModelEligibility` accepts, with the live path off by default and no UI to turn it on.
*Siblings:* the Desktop path (`AssistantSettingsDialog.axaml.cs:174`, live never set) is **confirmed**. The CLI `assistant eval` offers `--live` (`AssistantVerb.cs:147`), but its offline receipt is accepted the same way (**Verified** by reading the shared `CheckModelEligibility`).
*Control:* the receipt records `Mode` (Live/Offline), and eligibility accepts only Live. Test: an offline receipt yields `ProposalsEnabled == false`. Red on current code.

**Marker harvest (CI9):** `simplify:` markers at `NotebookOrchestrator.cs:59` (history window) and `NotebookRecords.cs:87` (one session per project) are within their ceilings and unrelated. No `assume:` markers in `Core/Assistant`, `Analysis/Assistant`, `Analysis/Notebook` or `Core/Notebook`. The root cause *is* an unmarked belief, "the model will produce the validator's shape", so per NG9 the class is "asserted a contract across a trust boundary without checking it".

**Related finding, not this defect:** `ParseProviderResponse` (`ByokLlmTransport.cs:460–491`) ignores `stop_reason`. A `max_tokens` cut or a `refusal` reaches the user as a JSON parse refusal instead of its real reason.

## Phased repair plan

| Phase | Scope (code + tests) | Failure mode eliminated | Validation | Depends on |
|---|---|---|---|---|
| **P1** | `AssistantResponseContract` for `RequirementDecomp` (root keys, provenance shape, FoilReq 1.0 grammar summary, one example); the validator reads its allowlist from it; `BuildOfflinePreview` appends the contract text to the system prompt; fix the "requested schema" sentence. Test `NotebookDecompPayload_CarriesRequirementDecompContract` (red first); byte budget measured against the 32,768 B cap. | The operator's refusal: the Notebook first step can't succeed | New test red → green; existing validator and eval tests stay green; payload bytes recorded; one **live** decomp run by the operator | — |
| **P2** | Extend the contract to the other 9 kinds and route all 14 sites through it (incl. CLI and live eval); make the Notebook payload-preview button show the payload that is really sent. Class control: the contract-presence test over every kind. | Class 1 at sites 2–14 | Class test red at all sites → green | P1 |
| **P3** | The receipt records `Mode`; eligibility requires Live; the Settings dialog offers a live evaluation (with cost shown) and labels an offline run "validator self-test". Test: an offline receipt does not enable proposals. **Needs an operator decision:** live eval spends the user's tokens before the first use. | Class 2: models enabled without ever being called | Test red → green; existing offline receipts show "Unevaluated" | P2 (a live eval only passes once prompts carry contracts) |
| **P4** (optional) | Provider-native shape enforcement derived from the same contract: Anthropic `output_config.format` JSON schema, OpenAI-compatible `response_format: json_schema`, used only where the endpoint supports it. Also handle `stop_reason` (`max_tokens`/`refusal`) in `ParseProviderResponse`. | Residual shape drift; misleading refusals on a cut or refused answer | Transport tests on the loopback `HttpListener` | P1 |

## Outcome (2026-11-30)

The operator approved all four phases, including the P3 token cost. Implemented red-first in a separate worktree.

| Phase | What landed | Red observed (before) | Green observed (after) |
|---|---|---|---|
| P1 | `AssistantResponseContract` (`src/CfdWorkbench.Core/Assistant/AssistantResponseContract.cs`): one contract per kind. The validators read their root and nested allowlists from it. `BuildOfflinePreview` appends `RenderPromptText()` to the system prompt, and the RequirementDecomp contract carries the FoilReq 1.0 grammar, byte-equal to the spec. The validation context (allowed ids, current accepted id, admitted profiles, hard max span) goes into the user prompt as a `validation-context` quoted excerpt. | `AssistantContract_EveryKindPayloadCarriesItsContract`, `..._ValidationContextReachesPayloadAsQuotedData` | Both pass; every kind's payload stays under 32,768 B and is not truncated |
| P2 | All 9 request sites (7 Desktop views, the Notebook builders, the CLI) pass `ValidationContext:`. The Notebook preview button now builds the same request as Execute, through `NotebookOrchestrator.Build*Request`. Every request is built by `BuildOfflinePreview`, the only `RedactPayload` caller. "Return strict JSON" wording removed. | `AssistantContract_EveryPreviewSiteNamesItsValidationContext` (10 sites without it), `..._OnlyBuildOfflinePreviewBuildsAWirePayload` (2 callers) | Both pass; `..._EveryExampleIsShownAndMatchesItsSchema` shows each contract example is accepted and an extra `"schema"` key is refused for every kind |
| P3 | `AssistantEvalMode` on the receipt, inside its hash; eligibility requires `Live`; legacy receipts read as `Offline`. A live run sends only the cases a correct model passes (`AssistantEvalSuite.LiveRequestCount`), each with its contract, validation context and schema. The Settings dialog runs live by default, shows the request count before the run (COPY-945), and labels an offline run a self-test (COPY-943). The CLI reports `mode`. | `AssistantEval_OfflineRunIsASelfTestThatNeverEnablesProposals`, `..._LiveRunSendsContractAndContextForModelCasesOnly` (17 requests sent, not 7) | Both pass; the Core check shows an all-passing Offline receipt is ineligible and flipping its mode breaks integrity |
| P4 | Anthropic `output_config.format` JSON schema for models on the structured-outputs list (`ByokLlmTransport.SupportsNativeJsonSchema`); other models keep the prompt contract. Anthropic `stop_reason` `max_tokens`/`refusal` and OpenAI `finish_reason` `length`/`content_filter` are typed errors. | `AssistantTransport_TruncatedOrRefusedReplyIsATypedError` (`max_tokens` accepted as success) | Both transport checks pass |

**Live confirmation** (`docs/proof/assistant-live-eval`, the operator's key, scratch store):

- On `claude-sonnet-5-5` the RequirementDecomp case validates as Shown. That is the path refused for "schema". The raw-response Flag below is closed for this model: it follows the contract.
- The first live runs exposed two defects that would have made the P3 gate impossible to pass. Both were fixed red-first:
  - the 2,048-token default cut the decomp reply off, which needs 2,543 tokens (default now 8,192);
  - the eval-02 scorer demanded a Defaulted tag that only the canned fixture had.
- The product's live eval then met 10 of 11 items. The miss, `c06-valid-citation`, passed in two earlier calls.

Not done, by decision:

- OpenAI-compatible `response_format: json_schema` was not added. Endpoint support varies, and `json_object` plus the prompt contract still apply.
- The proof's "Findings not fixed here" table lists four follow-ups:
  - the default model id returns 404;
  - the eval scores transport errors as model failures and records no per-case reason;
  - single-case 1.00 items are brittle to model variance;
  - first-use schema latency.

## Residual risk / what would change the diagnosis

- The raw response is not kept, so the exact shape the model returned is Flagged. If a live run with the P1 contract still returns `schema`, the model is ignoring the contract. P4 (structured outputs) would then move from optional to required.
- FoilReq DSL validity under a live model is untested. The P1 grammar summary may not be enough, and the first live run is the measurement.
- The live confirmation spends the operator's API tokens, so it was not run here.
- Settings saved before this change keep their 2,048 cap. A decomp reply there ends as `ASSISTANT-RESPONSE-TRUNCATED` with a "raise the limit" message, never a misleading refusal.
- Existing users' receipts are Offline (legacy) and stop enabling proposals until a live evaluation passes. This is intended (P3), and visible as "Unevaluated on this model".

## Gate record

- SRE / Distributed-systems lens: the diagnosis explains all the evidence. One sub-claim is Flagged (raw response not persisted).
- Security: the fix adds trusted text to the system prompt and changes no trust boundary. The contract is in the consent preview and its hash. Hard veto not triggered.
- Test Architect: each phase has a test seen red on current code (E2 for P1). The P3 test is red by reading `CheckModelEligibility`; it must be run red at implementation.
- The investigator did not self-certify: the diagnosis stops here for operator review.
