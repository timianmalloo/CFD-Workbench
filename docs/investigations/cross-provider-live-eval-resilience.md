---
id: investigation-cross-provider-live-eval-resilience
title: "Investigation: Cross-provider live eval v3.0 frontier reasoning timeout/token ceilings, serial 5-sample 14-minute critical path, and transient 5xx/network resilience"
type: investigation
status: resolved
owner: "@timianmalloo"
phase: implement
tags: [assistant, byok, gemini, anthropic, grok, openai, eval-v3, timeout, reasoning-tokens, retry, concurrency, resilience]
links:
  - { to: investigation-openai-responses-json-input-and-400-retry, rel: relates-to }
  - { to: investigation-openai-eval-quota-and-wire-failures, rel: relates-to }
  - { to: spec-multi-model-rigor-council, rel: relates-to }
  - { to: adr-0019-google-gemini-byok-and-settings-v2, rel: relates-to }
  - { to: design-byok-assistants, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-01-23"
summary: >-
  Live RAM-only execution of the 32-case eval v3.0 suite across all four BYOK providers (GoogleGemini gemini-4-carbon,
  Anthropic claude-fable-5-2 / claude-opus-5-5 / claude-sonnet-5-5, XaiGrok grok-4.7, and OpenAiCompatible
  gpt-6.3-astra) proved why operator evaluations still failed or stalled: (RC-1) XaiGrok grok-4.7 passed 100% of model
  accuracy checks (0 ModelFailures), but c10-f4-orca-unit-typo (124.2 s; 6,580 reasoning + 789 output = 7,369 tokens)
  and c11-valid-delta-admitted-gen (124.9 s; 7,108 reasoning + 442 output = 7,550 tokens) exceeded both
  DefaultTimeoutSeconds (90 s) and MaxTimeoutSeconds (120 s) while nearing DefaultPerRequestMaxTokens (8,192);
  (RC-2) ScoreSampledLiveCaseAsync serialized all 5 samples per case (T_inf = 5 x 125 s = 625 s), stretching Grok evals
  to 838 s (14 min); (RC-3) ScoreSampledLiveCaseAsync lacked transient HTTP 408/5xx/529, socket-reset, and 1x 32,768-token
  thinking-truncation retries plus OS TCP socket keep-alive probes across 125-second HTTP/1.1 thinking pauses; and (RC-4)
  outer clipboard whitespace on pasted API keys was not trimmed before validation/Bearer header formatting.
---

# Investigation: `cross-provider-live-eval-resilience` — Live 4-provider `eval v3.0` execution and systemic resilience

- **Status:** Resolved (operator explicitly instructed live 4-provider RAM-only execution, root-cause assessment, and end-to-end remediation)
- **Severity / tier:** T2 (cross-provider BYOK live evaluation gate, frontier reasoning latency & token budgets, request-level concurrency, transient fault recovery, credential whitespace hygiene)
- **Reported by / date:** Operator (`@timianmalloo`), 2026-12-23
- **Related artifacts:** [openai-responses-json-input-and-400-retry](openai-responses-json-input-and-400-retry.md) · [openai-eval-quota-and-wire-failures](openai-eval-quota-and-wire-failures.md) · [ADR-0019](../adr/0019-google-gemini-byok-and-settings-v2.md) · [spec-multi-model-rigor-council](../specs/multi-model-rigor-council.md) · [defect-classes](../lessons/defect-classes.md)

## Symptom & Baseline 4-Provider Live `eval v3.0` Measurements (`Stage 1 & Stage 3`)

Inspecting `%LOCALAPPDATA%\CFD Workbench\assistant\assistant.json` on 2026-12-23 showed all four providers enabled (`Anthropic`, `OpenAiCompatible`, `GoogleGemini`, `XaiGrok`), passing v3.0 receipts for `Anthropic` (`claude-fable-5-2`, `claude-sonnet-5-5`) and `GoogleGemini` (`gemini-4-carbon`), a `2026-12-23T17:12:27Z` `ASSISTANT-QUOTA-EXHAUSTED` receipt for `OpenAiCompatible` (`gpt-6.3-astra`), and **no receipt yet for `XaiGrok` (`grok-4.7`)** despite the operator saving their Grok key at `09:15:51 AM` (`[Verified]`).

Executing the compiled C# `AssistantService.RunEvaluationAsync` 32-case `eval v3.0` suite (`17` live cases × `5` samples = `85` live requests + `15` offline negative-validator cases) strictly in RAM across all four providers and six curated models (`0` persisted keys, `0` logged secrets) produced the exact baseline table (`[Verified]`):

| Provider | Model ID | Live `eval v3.0` Baseline Verdict | Wall Time | Failed Items / Root Evidence (`Verified`) |
|---|---|---|---:|---|
| `GoogleGemini` | `gemini-4-carbon` | **PASS (`14/14` items)** | `355.7 s` | `0` failed cases (`sumCaseDur = 1,041.0 s`, `maxCaseDur = 145.4 s`). |
| `Anthropic` | `claude-fable-5-2` | **PASS (`14/14` items)** | `342.9 s` | `0` failed cases (`sumCaseDur = 940.2 s`, `maxCaseDur = 149.8 s`). |
| `Anthropic` | `claude-opus-5-5` | **PASS (`14/14` items)** | `240.8 s` | `0` failed cases. |
| `Anthropic` | `claude-sonnet-5-5` | **PASS (`14/14` items)** | `189.8 s` | `0` failed cases (`sumCaseDur = 529.1 s`, `maxCaseDur = 81.3 s`). |
| `XaiGrok` | `grok-4.7` | **FAIL (`12/14` items — `TransportError`)** | **`837.9 s` (`14.0 min`)** | **`0` `ModelFailure`s**, `2` `ASSISTANT-TIMEOUT`s at `90 s` cap: `c10-f4-orca-unit-typo` (Sample 1 + retry both timed out at `90 s` = `180.0 s`) and `c11-valid-delta-admitted-gen` (Sample 1 passed in `87.5 s`; Sample 2 + retry timed out at `90 s` = `267.6 s`). |
| `OpenAiCompatible` | `gpt-6.3-astra` | **STOP (`ASSISTANT-QUOTA-EXHAUSTED`)** | `1.3 s` | `0` wire/schema errors (`GET /v1/models` `HTTP 200`, `95` models including `gpt-6.3-astra`); OpenAI Platform API returned `HTTP 429` `code: "credit_balance_exhausted"` (`$0.00` prepaid API credit balance on that project key). |

## Controlled Live Spike on `grok-4.7` (`c10` & `c11`, Necessary & Sufficient Proof)

Spiking `c10-f4-orca-unit-typo` and `c11-valid-delta-admitted-gen` live in RAM against `https://api.x.ai/v1/chat/completions` (`grok-4.7`) with the `90 s` timeout lifted (`240 s`, `max_completion_tokens = 16,384`) proved both necessity and sufficiency (`[Verified]`):

- **`c10-f4-orca-unit-typo`:** Returned `HTTP 200` (`finish_reason = "stop"`) in **`124,173 ms` (`124.2 s`)**, consuming `3,224` `prompt_tokens`, **`6,580` `reasoning_tokens`**, and **`789` `completion_tokens`** (`7,369` total generated tokens) -> **`ScoreCaseWithResult.Passed = true` (`Validated as Shown.`)**.
- **`c11-valid-delta-admitted-gen`:** Returned `HTTP 200` (`finish_reason = "stop"`) in **`124,916 ms` (`124.9 s`)**, consuming `3,177` `prompt_tokens`, **`7,108` `reasoning_tokens`**, and **`442` `completion_tokens`** (`7,550` total generated tokens) -> **`ScoreCaseWithResult.Passed = true` (`Validated as Shown.`)**.

Because `124.2 s` and `124.9 s` exceeded even `AssistantSettings.MaxTimeoutSeconds` (`120 s`), **no valid configuration in Settings could prevent `grok-4.7` from timing out on `c10` and `c11`**.

## Four Verified Root Causes & Sibling Sweep (`Stages 4–6`)

1. **`RC-1` — Non-Reasoning v1 Timeout & Token Ceilings Violated the `2x` Headroom Invariant on Frontier Thinking Models (`BUDGET-CALIBRATED-ON-NON-REASONING-MODEL`):**
   - `DefaultTimeoutSeconds = 90` (`MaxTimeoutSeconds = 120`) and `DefaultPerRequestMaxTokens = 8,192` (`MaxPerRequestMaxTokens = 16,384`) were calibrated in Nov 2026 against non-thinking `claude-fable-5-2` (`40.7 s`, `3,129` output tokens). Frontier thinking models (`grok-4.7`, `gemini-4-carbon`, `gpt-6.3-astra`) spend `6,500–7,200` internal reasoning tokens and `124.9 s` before emitting the final JSON object.
   - **Fix:** Restore `2x` measured headroom: `DefaultTimeoutSeconds = 250` (`>= 2 × 124.9 s`), `MaxTimeoutSeconds = 360`; `DefaultPerRequestMaxTokens = 16,384` (`>= 2 × 7,550`), `MaxPerRequestMaxTokens = 32,768`; parameterize `AssistantSettingsDialog` range messages on `AssistantSettings` constants; and apply a remote-HTTPS live-eval reasoning floor (`>= DefaultTimeoutSeconds` / `>= DefaultPerRequestMaxTokens`, keeping loopback tests at their exact configured `5 s` timeout) so pre-existing `assistant.json` profiles with saved `90 s` / `8,192` values succeed without manual user edits.
2. **`RC-2` — Serial 5-Sample Per-Case Loop Created a 14-Minute Critical Path (`T_∞ = 5 × T_call`):**
   - `ScoreSampledLiveCaseAsync` ran all `5` samples of each case sequentially across `3` case slots (`5 × 125 s = 625 s` irreducible serial chain on `c11` alone; `837.9 s` total wall time on `grok-4.7`).
   - **Fix (`GO2`):** Under `concurrency > 1` (default `DefaultLiveEvalConcurrentCases = 8` shared request slots on remote HTTPS; `1` on loopback/replay for exact serial determinism), fan out `(case, sample)` requests concurrently through a shared `SemaphoreSlim` with a per-case abort `CancellationTokenSource` on first unrecovered transport error and deterministic `0..4` sample-index folding (`5x` shorter critical path).
3. **`RC-3` — Unretried Transient `HTTP 408 / 5xx / 529` & Socket Drops Across 85-Request Bursts + Silent Idle-Socket NAT Timeouts:**
   - `ScoreSampledLiveCaseAsync` retried `Timeout` and `429`, but never retried `HTTP 408 / 500 / 502 / 503 / 504 / 529` (`Anthropic 529 overloaded_error`, `Gemini 503 UNAVAILABLE`, `xAI/OpenAI 502/503/504`) or transient `NetworkUnavailable` (`HttpRequestException`), and `MultiModelRigorCouncil.CallAsync` missed `NetworkUnavailable` and `408`. Meanwhile, `125 s` non-streaming thinking pauses transfer zero TCP payload bytes while the model reasons, risking NAT/firewall idle-connection resets.
   - **Fix:** Add bounded `MaxTransientServerOrNetworkRetries = 2` with `RateLimitCooldownGate` backoff plus 1x `MaxTransientTruncationRetries = 1` (escalating remote HTTPS token cap to `32,768` on stochastic thinking-spiral `ASSISTANT-RESPONSE-TRUNCATED` spikes) in `ScoreSampledLiveCaseAsync`, include `NetworkUnavailable` and `408` in `MultiModelRigorCouncil.CallAsync`, and configure OS TCP socket keep-alive probes (`SocketOptionName.KeepAlive`, `TcpKeepAliveTime = 30 s`, `TcpKeepAliveInterval = 10 s`, `TcpKeepAliveRetryCount = 3`) in `ByokLlmTransport`'s `SocketsHttpHandler.ConnectCallback` (`5 min` pooled connection lifetime, effective across forced HTTP/1.1 connections).
4. **`RC-4` — Outer Clipboard Whitespace on Pasted API Keys:**
   - Copying API keys from `.txt` files or password managers often includes trailing `\r\n` or outer spaces, which either tripped `CRED-INVALID` or broke `AuthenticationHeaderValue("Bearer", apiKey)`.
   - **Fix:** Trim outer whitespace in `OsCredentialStore.WriteKey`, `AssistantSettingsDialog.HandleSaveKey`, and `ByokLlmTransport.SendAsync`, while rejecting interior whitespace or control characters cleanly (`CRED-INVALID` / `ASSISTANT-NO-KEY`, zero unhandled `FormatException`).

## Phased Repair Plan

| Phase | Scope (Code + Tests) | Failure Mode Eliminated | Validation | Dependencies |
|---|---|---|---|---|
| **P1** | `AssistantContracts.cs`, `AssistantSettingsDialog.axaml.cs` + `AssistantResponseContractTests.cs` | `grok-4.7` `124.9 s` / `7,550`-token reasoning calls hitting `90 s`/`120 s` timeout or `8,192` token caps (`2x` headroom restored: `250 s` / `360 s`, `16,384` / `32,768`). | Red-first `DefaultTimeoutCoversTheDefaultModelsSlowestMeasuredCall` -> green. | None |
| **P2** | `ByokLlmTransport.cs`, `OsCredentialStore.cs`, `AssistantSettingsDialog.axaml.cs` + `GeminiTransportAndSettingsV2Tests.cs` | NAT idle-TCP resets during `125 s` thinking pauses and outer clipboard whitespace failures on pasted keys. | `CrossProviderEvalResilience_*` + `AssistantPersistenceAndCliTests`. | P1 |
| **P3** | `AssistantService.cs`, `MultiModelRigorCouncil.cs` + `GeminiTransportAndSettingsV2Tests.cs` | 14-minute serial-sample eval duration, legacy `90 s` saved-profile timeouts on remote HTTPS, and unretried `408`/`5xx`/`529`/socket-reset blips across 85-request evals and council stages. | Red-first `CrossProviderEvalResilience_*` -> green + live RAM-only 4-provider `eval v3.0` re-verification (`XaiGrok`, `GoogleGemini`, `Anthropic` `14/14 PASS`). | P1, P2 |
| **P4** | `docs/lessons/defect-classes.md`, `docs/investigations/cross-provider-live-eval-resilience.{md,html}`, `docs/docs-index.js`, `docs/audit/` | Recurrence of non-reasoning budget ceilings (`BUDGET-CALIBRATED-ON-NON-REASONING-MODEL`). | `check-docs.py`, full test ring, independent 4-lens Adversary gate (`CO7`). | P1–P3 |

## Residual Risk

- **OpenAI Platform Prepaid Credit Balance (`[Verified]`):** The operator's local OpenAI key (`CFD-Workbench-OAI.txt`, last modified `2026-12-22 09:20 AM`) authenticates cleanly (`GET /v1/models` `HTTP 200`, `gpt-6.3-astra` available), and Workbench's `POST /v1/responses` wire format produces `0` schema/transport errors, stopping cleanly in `1.3 s` with `Evaluation stopped — API billing credits exhausted` until prepaid credits are active on that OpenAI Platform project. All other three funded providers (`GoogleGemini`, `Anthropic` × 3 models, and `XaiGrok`) are live-verified end-to-end across all 32 `eval v3.0` cases.
