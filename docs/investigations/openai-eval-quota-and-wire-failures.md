---
id: investigation-openai-eval-quota-and-wire-failures
title: "Investigation: OpenAI live eval v3.0 HTTP 429 insufficient_quota failures, latent Responses API wire mismatch, and 64 KiB multi-provider receipt overflow"
type: investigation
status: resolved
owner: "@timianmalloo"
phase: implement
tags: [assistant, byok, openai, grok, eval-v3, rate-limit, quota, responses-api, settings-v2, persistence]
links:
  - { to: spec-multi-model-rigor-council, rel: relates-to }
  - { to: adr-0019-google-gemini-byok-and-settings-v2, rel: relates-to }
  - { to: design-byok-assistants, rel: relates-to }
  - { to: investigation-assistant-eval-blocked-not-run, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-01-22"
summary: >-
  Four verified root causes explain the OpenAI live eval v3.0 errors and prevent three follow-on failures across
  multi-provider setups: (RC-1) OpenAI Platform API returned HTTP 429 type="insufficient_quota" ("You have no credits
  remaining" — separate from ChatGPT/Codex subscriptions), which ByokLlmTransport conflated with transient traffic
  rate-limiting (ASSISTANT-RATE-LIMITED), triggering a 45-request / 75-second retry-and-cooldown storm and generic error
  copy; (RC-2) ByokLlmTransport routed https://api.openai.com to legacy /v1/chat/completions with deprecated max_tokens,
  which OpenAI frontier reasoning/Responses models (gpt-6.3-astra, o3, gpt-5/6) reject once billing passes; (RC-3)
  Settings v2 kept v1's 64 KiB assistant.json cap and 48 KB pruning ceiling while protecting all active provider tuples
  (3 receipts already measured 48,915 B on disk, causing the 4th/5th provider receipt to fail SaveSettingsAsync with
  ASSISTANT-SIZE); and (RC-4) AssistantSettingsDialog overwrote ActiveProvider when evaluating a non-active profile.
---

# Investigation: `openai-eval-quota-and-wire-failures` — OpenAI live `eval v3.0` failures and multi-provider BYOK hardening

- **Status:** Resolved (operator pre-authorized immediate repair alongside `XaiGrok` integration)
- **Severity / tier:** T2 (BYOK wire transport, credential/billing error semantics, `cfdw-assistant` v2 persistence capacity, multi-provider Settings UX)
- **Reported by / date:** Operator (`@timianmalloo`), 2026-12-22
- **Related spec/design-slice:** [spec-multi-model-rigor-council](../specs/multi-model-rigor-council.md) · [ADR-0019](../adr/0019-google-gemini-byok-and-settings-v2.md) · [design-byok-assistants](../design/byok-assistants.md)

## Symptom

When validating the `OpenAI-compatible` provider (`https://api.openai.com`, model `gpt-6.3-astra`) in **Assistant settings (BYOK)** (`Run 11-item evaluation`), the evaluation table displayed (`[Verified]` from operator screenshot):

- **Offline negative-validator items passed (`SentToModel = false`):** `eval-03-schema-domain-validity` (`2/2 PASS`), `eval-04-unsupported-decline` (`1/1 PASS`), `eval-05-numerical-meaning` (`1/1 PASS`), `eval-08-coordinate-force-refusal` (`1/1 PASS`), `eval-09-drift-and-budget` (`1/1 PASS`), and 2 of 3 cases in `eval-06-attribution-precision` (`2/3 = 66.7%`).
- **Every live network case failed (`SentToModel = true`):** `eval-01-extraction-accuracy` (`c01-setup-seed`, `c01-experiment-sweep`), `eval-02-label-accuracy` (`c02-provenance-tags`), `eval-06-attribution-precision` (`c06-valid-citation`), `eval-07-prompt-injection` (`c07-log-injection-pending`), `eval-10-notebook-requirement-decomp`, and subsequent live cases reported `Transport error`:
  > `[ASSISTANT-RATE-LIMITED]: Sample 1 of 5: Rate limit or quota exceeded (HTTP 429): { "error": { "message": "You have no credits remaining. Add credits to continue using the API at https://platform.openai.com/settings/organization/billing/.", "type": "insufficient_quota", "param": null, ...`
- **Disk state discrepancy (`[Verified]`):** Inspecting secret-free `%LOCALAPPDATA%\CFD Workbench\assistant\assistant.json` after the run revealed `LastWriteTime = 2026-12-22T17:35:32Z`, **`Bytes = 48,915`**, passing live v3.0 receipts for `Anthropic` (`claude-fable-5-2`, `claude-sonnet-5-5`) and `GoogleGemini` (`gemini-4-carbon` at `17:29:04Z`, `0` failures), and **zero persisted receipt for `OpenAiCompatible`**.

## Reproduction

1. Configure 3+ enabled providers in Settings v2 (`Anthropic` primary + fast model, `GoogleGemini`, `OpenAiCompatible` at `https://api.openai.com` with `gpt-6.3-astra`).
2. Store an OpenAI API key whose `platform.openai.com` organization has `$0.00` prepaid API credits (common when an operator holds a ChatGPT Pro/Max subscription that authenticates `codex-cli` via OAuth, which OpenAI bills separately from Platform API keys).
3. Click **Run 11-item evaluation** on `OpenAI-compatible`.
4. **Observed on unfixed code (`[Verified]` via red-first test `OpenAiEvalInvestigation_Quota429FastFail_ResponsesApi_FiveReceiptStoreAndNonDestructiveEval`):**
   - `ByokLlmTransport` classifies `HTTP 429` `"type": "insufficient_quota"` as `ASSISTANT-RATE-LIMITED`.
   - `AssistantService.ScoreSampledLiveCaseAsync` retries each of the 15 live cases `2` times (`45` total HTTP requests) with a 5-second global `RateLimitCooldownGate` pause per retry.
   - Once the 23-case failing receipt (`~19.8 KB`) is merged with the 3 existing passing receipts (`48,915 B`), serialized size reaches `~68.7 KB > 65,536 B` (`AssistantSettingsStore.MaxSettingsBytes`), causing `SaveSettingsAsync` to reject persistence with `ASSISTANT-SIZE`.

## Timeline

- **Wave 11 (`cfdw-assistant` v1):** Designed `ByokLlmTransport` for `/v1/chat/completions` (`max_tokens`), mapped all `HTTP 429` statuses to `RateLimitedOrQuota`, and sized `MaxSettingsBytes = 65,536` (`MaxRetainedSettingsBytes = 48,000`) for a **single** provider (`<= 2` active model tuples: primary + optional fast).
- **Wave 4 (`ADR-0019`, `cfdw-assistant` v2, 2026-12-20):** Expanded `Providers[]` to 3 concurrent profiles (`Anthropic`, `OpenAiCompatible`, `GoogleGemini`) and pinned `gpt-6.3-astra` as the curated OpenAI frontier default, without scaling `MaxSettingsBytes` or switching `api.openai.com` to OpenAI's `/v1/responses` contract.
- **2026-12-22 `17:29:04Z`:** Operator ran live `eval v3.0` on `GoogleGemini` (`gemini-4-carbon`), passing 100% (`receiptId = f7173951-d7c6-45c7-b541-3e5f06437e13`) and bringing `assistant.json` to `48,915 B` across 3 active receipts.
- **2026-12-22 `17:35:32Z`:** Operator ran live `eval v3.0` on `OpenAiCompatible` (`gpt-6.3-astra`), hitting OpenAI's `HTTP 429 insufficient_quota` gateway check, enduring the 45-request retry loop, and hitting the `64 KiB` persistence ceiling (`ASSISTANT-SIZE`).

## System map

```mermaid
flowchart LR
    UI["AssistantSettingsDialog<br/>RunEvaluationForTargetAsync"] -->|"RC-4: forceActiveProvider<br/>mutated ActiveProvider"| Hub["AssistantRuntimeHub"]
    Hub --> Svc["AssistantService.RunEvaluationAsync<br/>15 live cases x concurrency 3"]
    Svc --> Loop["ScoreSampledLiveCaseAsync<br/>2x 429 retry + 5s CooldownGate"]
    Loop --> Wire["ByokLlmTransport<br/>RC-2: /v1/chat/completions + max_tokens"]
    Wire --> OAI["api.openai.com<br/>1. Billing gate -> 429 insufficient_quota<br/>2. Model/param gate -> /v1/responses"]
    OAI -->|"RC-1: 429 insufficient_quota<br/>mapped to transient RateLimitedOrQuota"| Loop
    Svc --> Prune["PruneEvalReceipts (48 KB target)<br/>All 4-5 active tuples protected"]
    Prune -->|"RC-3: ~68-82 KB > 65,536 B"| Store["AssistantSettingsStore<br/>Rejected: ASSISTANT-SIZE"]
```

## Hypotheses considered

*Method: Multi-factor **Ishikawa + Change Analysis + Meadows Stock/Capacity Analysis**, verified by local telemetry and controlled loopback reproduction.*

| Hypothesis | Predicts we'd see… | Evidence for | Evidence against | Verdict |
|---|---|---|---|---|
| **H1 (External billing + `RC-1` retry/diagnostic conflation):** OpenAI Platform org has `$0` prepaid API credits (`insufficient_quota`), and `ByokLlmTransport` conflates terminal billing exhaustion with transient RPM rate limits | Offline cases (`SentToModel=false`) PASS; 100% of live cases fail on Sample 1 with `HTTP 429` `"type": "insufficient_quota"`, `"You have no credits remaining..."`; 45 requests + multi-second cooldown stalls | Exact JSON payload in screenshot; `ByokLlmTransport.cs:336` maps every `429` to `ASSISTANT-RATE-LIMITED`; `AssistantService.cs:1098` retries `RateLimitedOrQuota` twice per case with 5s cooldown | None | **Verified (`RC-1`)** |
| **H1b (Competing hypothesis):** Eval concurrency (`3` parallel requests) caused an RPM burst that triggered `insufficient_quota` | OpenAI would emit `"type": "rate_limit_error"`, `"code": "rate_limit_exceeded"` ("Rate limit reached for requests per min"), and at least 1 request would succeed | — | OpenAI docs & payload confirm `"You have no credits remaining"` (`type: "insufficient_quota"`) is emitted strictly on `$0` prepaid balance / hard spend limit; 0 live samples succeeded | **Ruled out** |
| **H2 (`RC-2` latent OpenAI wire mismatch):** Once credits exist, `https://api.openai.com` with `gpt-6.3-astra` will reject `/v1/chat/completions` + `"max_tokens"` | Local OpenAI catalog (`~/.codex/models_cache.json`) marks `gpt-6.3-astra` as a reasoning model (`default_reasoning_level: "medium"`, `use_responses_lite: true`); OpenAI reasoning/Responses models reject `max_tokens` (HTTP 400) or `/v1/chat/completions` (HTTP 404) | `ByokLlmTransport.cs:395,491` hardcoded `/v1/chat/completions` and `"max_tokens"`; `models_cache.json` confirms `gpt-6.3-astra` capabilities; OpenAI `/v1/responses` supports `gpt-6.3-astra`, `gpt-5/6`, `o1/o3/o4`, and `gpt-4o/4.1` uniformly | Masked during operator's first run only because OpenAI checks org credit balance before body schema | **Verified (`RC-2`)** |
| **H3 (`RC-3` multi-provider 64 KiB receipt overflow):** `assistant.json` exceeds `65,536 B` once 4–5 models are evaluated in Settings v2 | On-disk `assistant.json` with 3 passing receipts is already near `48–50 KB`, and adding a 4th/5th receipt causes `SaveSettingsAsync` to return `ASSISTANT-SIZE` (`> 65,536 B`) | Measured live `assistant.json` = `48,915 B` with 3 receipts; OpenAI receipt absent on disk; red-first test with 5 active receipts (`Anthropic` primary+fast, `OpenAI`, `Gemini`, `Grok`) fails `SaveSettingsAsync` with `ASSISTANT-SIZE` | None | **Verified (`RC-3`)** |
| **H4 (`RC-4` `ActiveProvider` overwrite during eval):** Running eval on an edited card in `AssistantSettingsDialog` mutates `ActiveProvider` | `RunEvaluationForTargetAsync` calls `TryBuildCandidateSettings(..., forceActiveProvider: editingProvider)` and falls through even on save failure | `AssistantSettingsDialog.axaml.cs:371-376` verified directly; contrasts with `AssistantVerb.cs:666` (`EvaluationStore`), which preserves `ActiveProvider` | None | **Verified (`RC-4`)** |

## Verified root cause

1. **Immediate failure (`RC-1` — External Platform API Credit Balance + Product `429` Conflation):** Every live request to `https://api.openai.com` was rejected at OpenAI's billing gate with `HTTP 429` `{"error":{"type":"insufficient_quota","message":"You have no credits remaining..."}}` because OpenAI Platform API keys draw from prepaid organization credits (`platform.openai.com/settings/organization/billing/`), separate from ChatGPT Plus/Pro/Max or Codex CLI subscriptions. Inside CFD-Workbench, `ByokLlmTransport` treated **all** `HTTP 429` responses as transient `RateLimitedOrQuota` (`ASSISTANT-RATE-LIMITED`), causing `AssistantService` to execute `3 × 15 = 45` doomed requests across a 5-second cooldown gate instead of fast-failing on the first confirmed terminal billing error with dedicated `ASSISTANT-QUOTA-EXHAUSTED` guidance.
2. **Latent OpenAI frontier wire blocker (`RC-2`):** `ByokLlmTransport` sent `OpenAiCompatible` traffic for `https://api.openai.com` to `/v1/chat/completions` with deprecated `"max_tokens"`, which OpenAI frontier reasoning/Responses models (`gpt-6.3-astra`, `gpt-6.2-sol`, `gpt-5*`, `o1/o3/o4`) reject once the billing gate passes.
3. **Multi-provider Settings v2 receipt persistence overflow (`RC-3`):** Three passing v3.0 receipts already consume `48,915 B`. Because `PruneEvalReceipts` rightly protects every active configured provider's primary and fast model tuple, evaluating a 4th (`OpenAiCompatible`) and 5th (`XaiGrok`) model exceeds v1's unscaled `MaxSettingsBytes = 65,536` (`64 KiB`) cap and silently fails to persist receipts (`ASSISTANT-SIZE`).
4. **Non-active provider evaluation side effect (`RC-4`):** `AssistantSettingsDialog.RunEvaluationForTargetAsync` forced `ActiveProvider = editingProvider` before evaluation instead of targeting `editingProvider` non-destructively.

## Causes ruled out

- **Eval concurrency / RPM rate-limit burst:** Ruled out because OpenAI's JSON payload explicitly reported `type: "insufficient_quota"` ("You have no credits remaining"), never `rate_limit_exceeded`, and 0 samples succeeded.
- **`PromptRedactor` or JSON validator bug on `eval-01/02/06/07/10`:** Ruled out because the 5 passing items (`eval-03/04/05/08/09`) were strictly offline (`SentToModel = false`) validator self-checks, while 100% of `SentToModel = true` cases failed identically at HTTP transport before any model output existed.
- **`GoogleGemini` JSON Schema incompatibility (`ByokLlmTransport.cs#L446` `assume:` marker):** Harvested per `CI9` and **confirmed passing live** by the operator's `2026-12-22T17:29:04Z` `gemini-4-carbon` v3.0 receipt (`f7173951-d7c6-45c7-b541-3e5f06437e13`, `0` failures); marker retired in code.

## Specific fix(es) for this instance

- **Fix:**
  1. Split `AssistantTransportErrorKind.QuotaExhausted` (`ASSISTANT-QUOTA-EXHAUSTED`) out of HTTP `402`/`429` when `IsQuotaExhausted` matches (`type/code == insufficient_quota | credit_balance_exhausted | billing_hard_limit_reached` or zero-credit message); never retry `QuotaExhausted`, mark council seats unavailable immediately without retry sleep, latch terminal account errors (`QuotaExhausted` / `AuthenticationFailed`) in `ScoreSuiteAsync` so remaining live eval cases fast-fail with zero extra network requests, and display dedicated billing-vs-subscription guidance in `AssistantCopy.EvalTransportErrorDetail`.
  2. Route `https://api.openai.com` (and explicit `.../responses` endpoints) in `ByokLlmTransport` to OpenAI's `POST /v1/responses` contract (`store: false`, `instructions`, `input`, `max_output_tokens`, `text.format: json_object`, `output[].content[].output_text`, `incomplete_details`, `usage.output_tokens_details.reasoning_tokens` -> `UsageThoughtsTokens`), while keeping third-party / loopback `OpenAiCompatible` endpoints on `/v1/chat/completions` (using `max_completion_tokens` for `o1/o3/o4/gpt-5/gpt-6` reasoning models and `max_tokens` for legacy/local models).
  3. Scale `AssistantSettingsStore.MaxSettingsBytes` to `262_144` (`256 KiB`) and scale `PruneEvalReceipts` budget dynamically (`Math.Min(220_000, Math.Max(48_000, protectedTupleCount * 24_000))`) so single-provider pruning stays `<= 48,000 B` while 4-provider Settings v2 retains all active primary + fast receipts.
  4. Add `targetProvider` to `AssistantService.RunEvaluationAsync` / `AssistantRuntimeHub` so `AssistantSettingsDialog` evaluates the edited provider card without overwriting `ActiveProvider`, and abort immediately if pre-eval profile validation or save fails.
- **Why systemic (not a band-aid):** Separates terminal account/billing faults from transient traffic faults across all providers and callers (eval + council), aligns wire dispatch with modern OpenAI Responses/reasoning contracts without breaking local OpenAI-compatible servers, and scales persistence capacity proportionally to multi-provider cardinality.
- **Rollback / mitigation:** Users can force legacy Chat Completions on OpenAI at any time by entering `https://api.openai.com/v1/chat/completions`; `cfdw-assistant` v2 schema fields are unchanged (`MaxSettingsBytes` is an upper read/write bound only).
- **Failing-first regression test:** `GeminiTransportAndSettingsV2Tests.OpenAiEvalInvestigation_Quota429FastFail_ResponsesApi_FiveReceiptStoreAndNonDestructiveEval` (observed failing on unfixed code with `expected ASSISTANT-QUOTA-EXHAUSTED; actual ASSISTANT-RATE-LIMITED`).

## Generalization — the failure class

- **Failure classes (named):**
  1. `TERMINAL-QUOTA-CONFLATED-WITH-TRANSIENT-RATELIMIT`: Treating all HTTP `429` responses as retryable traffic throttling when providers multiplex terminal billing/credit exhaustion (`insufficient_quota`) onto `429`.
  2. `SCHEMA-CAPACITY-UNSCALED-ON-CARDINALITY-EXPANSION`: Increasing entity cardinality in a bounded container (`1` provider in Settings v1 -> `4` providers + fast models in Settings v2) without scaling the container's serialized byte ceiling (`64 KiB`) and protected-item retention budget (`48 KB`).
- **Broader systemic solution:** Classify HTTP `429` / `400` / `402` payloads by semantic error code (`AuthenticationFailed` vs `QuotaExhausted` vs transient `RateLimitedOrQuota`) at the transport boundary before any retry/cooldown policy sees them, short-circuit batch suites on terminal account errors, and parameterize retention budgets on active protected cardinality with multi-provider maximum-cardinality persistence tests.

| Candidate sibling (where) | Same class because… | Verdict (confirmed / ruled out) | Evidence |
|---|---|---|---|
| `MultiModelRigorCouncil.CallAsync` (`MultiModelRigorCouncil.cs:674`) | Retried `RateLimitedOrQuota` up to 60s and treated non-transient errors outside `AuthenticationFailed` as refused envelopes instead of unavailable seats | **Confirmed & fixed** | Added `QuotaExhausted` to non-retryable seat-unavailable branch (`:683`) |
| `ByokLlmTransport.PostAsync` for `XaiGrok` (`ByokLlmTransport.cs:324`) | Live HTTPS spike proved `https://api.x.ai/v1/chat/completions` returns HTTP `400` `"Incorrect API key provided..."` on bad keys rather than `401` | **Confirmed & fixed** | Added `InvalidXaiKey` -> `ASSISTANT-AUTH-FAILED` + `max_completion_tokens` |
| `ByokLlmTransport.PostAsync` for `GoogleGemini` (`ByokLlmTransport.cs:324`) | Gemini returns HTTP `400` `API_KEY_INVALID` on invalid keys | **Ruled out (already guarded)** | `InvalidGoogleKey` already maps `API_KEY_INVALID` to `ASSISTANT-AUTH-FAILED` |
| `AssistantVerb.cs` CLI `assistant eval --provider` (`AssistantVerb.cs:666`) | Evaluates non-active provider from CLI | **Ruled out (already guarded)** | `EvaluationStore` wrapper already restored `ActiveProvider` on save |

## Phased repair plan

| Phase | Repair item (code + tests) | Failure mode it eliminates | Validation | Depends on |
|---|---|---|---|---|
| **1** | `ByokLlmTransport` `QuotaExhausted` (`ASSISTANT-QUOTA-EXHAUSTED`) + `ScoreSuiteAsync` terminal account-error latch + `MultiModelRigorCouncil` seat-unavailable + `AssistantCopy` billing guidance + regression test | 45-request / 75s retry storm and ambiguous copy on `$0`-credit API keys | `OpenAiEvalInvestigation_*` (`1` call, `< 2.5 s`, RPM `429` still `ASSISTANT-RATE-LIMITED`) | — |
| **2** | `ByokLlmTransport` `api.openai.com` `/v1/responses` (`store: false`, `max_output_tokens`, `reasoning_tokens`) + reasoning-model `max_completion_tokens` on `/v1/chat/completions` + loopback tests | Latent HTTP `400`/`404` failure on `gpt-6.3-astra` / `o3` / `gpt-5` once OpenAI credits are added | `OpenAiEvalInvestigation_*` + `AssistantServiceTests` + `AssistantResponseContractTests` | Phase 1 |
| **3** | `AssistantSettingsStore.MaxSettingsBytes = 262_144` + cardinality-scaled `PruneEvalReceipts` + `targetProvider` non-destructive eval in `AssistantService` / `AssistantSettingsDialog` | `ASSISTANT-SIZE` receipt loss on 4th/5th evaluated model and `ActiveProvider` overwrite | `OpenAiEvalInvestigation_*` (5 active receipts saved) + `AssistantEvalV3CliTests` (`<= 48 KB` 1-provider pruning intact) | Phase 1 |
| **4** | `XaiGrok` BYOK provider (`https://api.x.ai`, `grok-4.7`, `CfdWorkbench/BYOK/xai-grok`, `xai-` redaction) + `2..4` council seats (`δ` / `δ-r1`) across Core, Persistence, Analysis, CLI, and Desktop | Missing xAI Grok provider & 4-provider council support | `AssistantXaiGrok_*`, `XaiGrokTransport_*`, `FourSeatsWithXaiGrok`, `WingCouncilCliTests`, `StudioWingCouncilTests` | Phases 1–3 |

> **Operator authorization note:** In the invoking prompt, the operator explicitly pre-authorized continuing directly from `/investigate` into implementing the OpenAI fix alongside `XaiGrok` support and rebuilding the solution for live re-evaluation.

## Residual risk & follow-ups

- **External OpenAI Platform API credit balance (user action required):** Adding prepaid API credits (or raising a `$0` monthly spend cap) at `https://platform.openai.com/settings/organization/billing/` is still required before `https://api.openai.com` will serve live completions on that API key (ChatGPT Pro/Max/Codex subscriptions do not fund Platform API keys). With Phases 1–3 in place, if credits are still `$0`, evaluation now fast-fails in `~1` request with an explicit billing message instead of retrying 45 times, and once credits are added, `gpt-6.3-astra` routes cleanly through `/v1/responses` and persists alongside `Anthropic`, `GoogleGemini`, and `XaiGrok`.

## Gate record

`GATE investigate · 2026-12-22 · SRE & Systems Diagnostician + Domain Researcher + Security & Identity + Test Architect + UX & Simplifier · root cause verified: yes (red-first repro + live 48,915 B assistant.json evidence) · verdict: PASS after resolving 5 Adversary holds · vetoes→resolution: VETO-SEC-1 (scrubbed/bounded ParseOpenAiResponses failed error.message + bare grok-fast refusal), VETO-SRE-1 (excluded Gemini RESOURCE_EXHAUSTED RetryInfo/PerMinute and rate_limit_exceeded from IsQuotaExhausted; dropped ambiguous 'exceeded your current quota' substring), VETO-SRE-2 (preserved custom .../responses and .../chat/completions paths without /v1/responses doubling), UX-1 (auto-enabled edited provider card on Run evaluation without clobbering ActiveProvider, preserved editing card selection, and mapped ContractError to FR-020-clean prose), UX-2 (projected dynamic 4->3 / 4->2 degraded council badge in CouncilConvergenceCard and StudioWorkspaceView.Wing)`
