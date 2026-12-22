---
id: investigation-openai-responses-json-input-and-400-retry
title: "Investigation: OpenAI POST /v1/responses HTTP 400 param='input' json_object rejection and pre-billing error pipeline ordering"
type: investigation
status: resolved
owner: "@timianmalloo"
phase: implement
tags: [assistant, byok, openai, grok, eval-v3, responses-api, json-object, http-400, quota]
links:
  - { to: investigation-openai-eval-quota-and-wire-failures, rel: relates-to }
  - { to: spec-multi-model-rigor-council, rel: relates-to }
  - { to: adr-0019-google-gemini-byok-and-settings-v2, rel: relates-to }
  - { to: design-byok-assistants, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-01-22"
summary: >-
  Live wire verification against https://api.openai.com/v1/responses proved why OpenAI eval v3.0 failed with
  ASSISTANT-HTTP-400 across all 17 live cases immediately after commit 9c5e98ba: OpenAI's Responses API validates
  text.format.type="json_object" exclusively against param="input" (ignoring top-level "instructions"), and runs that
  HTTP 400 request-schema validator BEFORE its HTTP 429 credit_balance_exhausted billing gate. Moving developer and
  user prompts into a structured role-message array inside "input", enforcing a transport-level "json" keyword guard
  across all three json_object wire builders (OpenAI /v1/responses, OpenAI-compatible /v1/chat/completions, and xAI Grok
  /v1/chat/completions), latching deterministic config HTTP 400/404 failures, and surfacing dedicated billing/auth
  banner headings with deduplicated case diagnostics eliminates the defect class.
---

# Investigation: `openai-responses-json-input-and-400-retry` — OpenAI `POST /v1/responses` `HTTP 400` `param: "input"` failure

- **Status:** Resolved (operator pre-authorized immediate repair and rebuild)
- **Severity / tier:** T2 (live external HTTP wire contract, cross-provider `json_object` serialization invariant, secret-safe live verification, evaluation banner UX)
- **Reported by / date:** Operator (`@timianmalloo`), 2026-12-22 (`19:00:01Z` receipt `c0e37390-c033-45d7-9644-aedfa610f5b9`)
- **Related artifacts:** [openai-eval-quota-and-wire-failures](openai-eval-quota-and-wire-failures.md) · [ADR-0019](../adr/0019-google-gemini-byok-and-settings-v2.md) · [spec-multi-model-rigor-council](../specs/multi-model-rigor-council.md) · [defect-classes](../lessons/defect-classes.md)

## Symptom

After rebuilding `main` at `9c5e98ba` and running `eval v3.0` on `OpenAiCompatible` (`https://api.openai.com`, model `gpt-6.3-astra`), **Assistant settings (BYOK)** displayed `Evaluation incomplete — transport error` with all **17 live cases** (`c01-setup-seed` through `c15-loop-optimize-seed`, `durationMs` 214–275 ms) failing on Sample 1 of 5 (`[Verified]` from screenshot and `%LOCALAPPDATA%\CFD Workbench\assistant\assistant.json` receipt `c0e37390-c033-45d7-9644-aedfa610f5b9`):

```json
{
  "error": {
    "code": null,
    "message": "Response input messages must contain the word 'json' in some form to use 'text.format' of type 'json_object'.",
    "param": "input",
    "type": "invalid_request_error"
  }
}
```

All 15 offline negative-validator cases (`SentToModel = false`) passed `100%`.

## Timeline & Change Analysis (Events and Causal Factors)

1. **`2026-12-22T17:35Z` (Run 1 — pre-`9c5e98ba`):** `ByokLlmTransport` posted to `/v1/chat/completions` with `messages: [{ role: "system", content: SystemPrompt }, { role: "user", content: UserPrompt }]` and `response_format: { type: "json_object" }`. Because `messages[0]` contained `"JSON"`, the request cleared OpenAI's schema validator, hit OpenAI's billing gate, and returned `HTTP 429` (`type: "insufficient_quota"`, `"You have no credits remaining..."`).
2. **`2026-12-22T18:25Z` (Commit `9c5e98ba`):** Routed `api.openai.com` to `POST /v1/responses` (`ByokLlmTransport.cs` lines 536–547), serializing `SystemPrompt` in top-level `"instructions"` and `UserPrompt` as a bare string in `"input"`, without spiking a live valid key (synthetic keys return `HTTP 401` before OpenAI's `input` validator runs).
3. **`2026-12-22T19:00:01Z` (Run 2 — receipt `c0e37390`):** Using the configured project key (`dpapi_matches_file == true`, `GET /v1/models` `HTTP 200` confirming `gpt-6.3-astra` is listed among 95 models), every live eval case failed in ~230 ms with `HTTP 400 param="input"` before OpenAI's billing gate (`HTTP 429 credit_balance_exhausted`) was reached, and `ScoreSuiteAsync` executed all 17 live cases because deterministic `HTTP 400` config errors were not latched.

## Hypotheses & Necessary + Sufficient Live Verification (`Stage 3 & Stage 4`)

An ephemeral in-memory live wire spike against `https://api.openai.com/v1/responses` (reading the operator's key strictly into RAM with zero persistence and zero secret output) tested three controlled payloads:

| Case | Wire Shape Sent to `POST https://api.openai.com/v1/responses` | Live Result (`Verified`) | Verdict |
|---|---|---|---|
| **A (Baseline unfixed)** | `"instructions": "Reply with exactly one JSON object..."`, `"input": "Check readiness."`, `"text": {"format": {"type": "json_object"}}` | `HTTP 400` (`670 ms`): `"Response input messages must contain the word 'json' in some form to use 'text.format' of type 'json_object'."`, `"param": "input"` | **Sufficient:** Reproduces the exact `19:00:01Z` failure deterministically. |
| **B (Role-message `input` array)** | `"input": [{"role": "developer", "content": "Reply with exactly one JSON object..."}, {"role": "user", "content": "Check readiness."}]`, `"text": {"format": {"type": "json_object"}}` (no `"instructions"`) | Cleared `HTTP 400` completely (`0` schema errors); advanced to OpenAI's billing gate (`HTTP 429` `code: "credit_balance_exhausted"` — identical to `/v1/chat/completions` on `gpt-4o-mini` for this `$0`-balance project key). | **Necessary:** Moving the developer prompt into `"input"` removes the `HTTP 400` failure completely. |
| **C (Bare prompt without `"json"`)** | `"input": [{"role": "developer", "content": "Be concise."}, {"role": "user", "content": "Check readiness."}]`, `"text": {"format": {"type": "json_object"}}` | `HTTP 400` (`425 ms`): `"Response input messages must contain the word 'json'..."` | Confirms callers without `AssistantResponseContract` need a transport-level `"json"` keyword guard whenever `json_object` mode is active. |

**Competing hypotheses ruled out:**
- *"Model `gpt-6.3-astra` is absent from OpenAI Platform API"* — **Ruled out (`[Verified]`):** `GET https://api.openai.com/v1/models` returned `HTTP 200` and explicitly listed `gpt-6.3-astra` (alongside `gpt-6.2-astra`, `gpt-6.2-sol`, `gpt-5.5-pro`, `gpt-4.1`, `gpt-4o`).
- *"Use `text.format.type = json_schema` with `strict: true` instead of `json_object`"* — **Ruled out (`[Verified]`):** `AssistantResponseContract.WriteObjectSchema` omits optional fields from `required` (`ReplyInstruction`: *"Omit an optional field rather than inventing a value"*), which Anthropic `output_config.format` and Gemini `responseJsonSchema` accept, whereas OpenAI `strict: true` rejects any object schema whose `required` array omits optional properties.

## Marker Harvest (`CI9`)

Swept all `simplify:` and `assume:` markers across `src/CfdWorkbench.*/Assistant/*.cs` and `WingDesign/*Council*.cs` (7 markers total). None predicted the `/v1/responses` `"input"` vs `"instructions"` split; the missing marker on `9c5e98ba`'s un-spiked `/v1/responses` serializer is itself the `NG9` governance finding captured below.

## Generalization & Sibling Sweep (`Stage 6`)

- **Failure Class (`UNSPIKED-WIRE-CONTRACT-CROSS-FIELD-INVARIANT`):** Implementing an external HTTP wire serializer behind an authentication gate (where synthetic-key probes stop at `HTTP 401` before server-side cross-field request validators execute) without encoding the provider's cross-field precondition (`json_object` requires `"json"` inside the scanned message array) in transport code and contract tests.
- **Sibling Sweep (`[Verified]`):**
  1. **`ByokLlmTransport` (`OpenAiCompatible` `/v1/chat/completions`, lines 548–569) — Confirmed latent sibling:** Sends `response_format: { "type": "json_object" }`. Production `AssistantResponseContract` prompts include `"JSON"` in `SystemPrompt`, but direct callers with bare prompts fail OpenAI's `'messages' must contain the word 'json'` check. Guarded via `EnsureJsonKeywordForJsonObjectMode`.
  2. **`ByokLlmTransport` (`XaiGrok` `/v1/chat/completions`, lines 570–585) — Confirmed latent sibling:** Sends `response_format: { "type": "json_object" }` (and unit test `XaiGrokWireAndStore` previously passed bare `"system"` + `"design δ"`!). Guarded via `EnsureJsonKeywordForJsonObjectMode`.
  3. **`ByokLlmTransport` (`Anthropic` `/v1/messages` & `GoogleGemini` `:generateContent`) — Ruled out (`[Verified]`):** Anthropic `output_config.format` (`json_schema`) and Gemini `responseMimeType: "application/json"` (`gemini-4-carbon` live receipt `f7173951`, `0` failures) do not require the English word `"json"` in user/system text.
  4. **`AssistantService.ScoreSampledLiveCaseAsync` (`AssistantService.cs` line 1170) — Confirmed UX/resilience sibling:** Only `QuotaExhausted` and `AuthenticationFailed` short-circuited `ScoreSuiteAsync`; deterministic config `HTTP 404` / `HTTP 400` (`model_not_found`, `text.format`, `response_format`, `Unsupported parameter`) fired 17 duplicate requests. Expanded `IsTerminalEvalRunFailure` while excluding prompt-specific `context_length_exceeded`.
  5. **`AssistantCopy` & `AssistantSettingsDialog` (`AssistantCopy.cs` lines 191–277) — Confirmed UX clarity sibling:** `ASSISTANT-QUOTA-EXHAUSTED` and `ASSISTANT-AUTH-FAILED` previously shared the generic headline `"Evaluation incomplete — transport error"` and repeated identical failure text 17 times. Added `EvalQuotaExhaustedHeading` (`"Evaluation stopped — API billing credits exhausted"`), `EvalAuthFailedHeading` (`"Evaluation stopped — API key rejected"`), and `+N other cases` deduplication for `>= 3` identical case diagnostics.

## Phased Repair Plan

| Phase | Scope (Code + Tests) | Failure Mode Eliminated | Validation | Dependencies |
|---|---|---|---|---|
| **P1** | `ByokLlmTransport.cs` + `GeminiTransportAndSettingsV2Tests.cs` | OpenAI `POST /v1/responses` `HTTP 400 param="input"` and bare-prompt `json_object` `HTTP 400` across `OpenAiCompatible` and `XaiGrok`. | Red-first failure observed (`task-4265`), green unit suite + live in-memory `api.openai.com/v1/responses` verification. | None |
| **P2** | `AssistantService.cs` + `GeminiTransportAndSettingsV2Tests.cs` | 17-request duplicate storm on deterministic model/wire `HTTP 400`/`404`, `InvalidEndpoint`, or `RedirectRefused`. | `OpenAiResponses_JsonObjectInputMessages_SiblingGuard_And_TerminalConfigFastFail` (`Calls == 1`). | P1 |
| **P3** | `AssistantCopy.cs`, `AssistantSettingsDialog.axaml.cs` + `StudioWingCouncilTests.cs` | Billing/auth stops misread at a glance as generic transport bugs and 17x duplicate JSON error walls in the Settings banner. | `StudioDesktop_AssistantSettings_EvalQuotaAndAuthBannerHeadings_AndDeduplicatedCaseDiagnostics` + `Wave11AiUiTests`. | P1, P2 |
| **P4** | `docs/lessons/defect-classes.md`, `docs/adr/0019-*.md`, `docs/docs-index.js`, `docs/audit/` | Recurrence of un-spiked cross-field provider wire invariants (`UNSPIKED-WIRE-CONTRACT-CROSS-FIELD-INVARIANT`). | `check-docs.py`, `readiness-ring.sh --self-test`, independent 4-lens Adversary gate (`CO7`). | P1–P3 |

## Residual Risk & Diagnosis Change Triggers

- **Operator OpenAI Project Credit Balance (`[Verified]`):** Both `POST /v1/responses` (`gpt-6.3-astra`) and `POST /v1/chat/completions` (`gpt-4o-mini`) against the operator's `sk-proj-...` key currently return OpenAI `HTTP 429` `code: "credit_balance_exhausted"` (*"You have no credits remaining"*). With P1–P3 deployed, clicking **Run 14-item evaluation** on that key now stops in `< 1 s` (`1` request) with the unmistakable headline **`Evaluation stopped — API billing credits exhausted`** instead of `HTTP 400`. Once prepaid credits are active on that OpenAI organization/project (note: if credits were just purchased for the first time on OpenAI Platform, minting a fresh project key or checking **Settings → Limits / Project budget** resolves stale `$0` project-key quota caching), live `gpt-6.3-astra` evaluation executes over the verified `input` message-array contract.
