---
id: proof-assistant-live-eval
title: "Proof: first live evaluations of the assistant response contracts"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: implement
tags: [assistant, byok, eval-gate, live, notebook]
links:
  - { to: investigation-notebook-schema-refusal, rel: relates-to }
  - { to: design-byok-assistants, rel: relates-to }
review-by: "2027-02-28"
summary: >-
  The first live runs after repairs P1-P4, on the operator's key, 2026-11-30. The default model id returned 404. On
  claude-sonnet-5-5 the Notebook decomp brief that was refused for "schema" now validates. The 2,048-token default cut that
  reply off (it needed 2,543), and the label scorer refused a correct reply; both were fixed red-first. The product's live
  eval then met 10 of 11 items.
---

# Proof: first live evaluations of the assistant response contracts

**Result.** On `claude-sonnet-5-5`, the Notebook RequirementDecomp case passes live. That is the path the operator saw refused with *"unknown field 'schema'"*. The product's own live evaluation met 10 of 11 active items. The one miss is a single-case item at threshold 1.00 that passed in two earlier calls.

**How to reproduce.** `dotnet run docs/proof/assistant-live-eval/probe.cs <modelId> [maxTokens]`. It sends each case a live evaluation sends, built exactly as `AssistantService.RunEvaluationAsync` builds it. It prints the transport outcome, the reply and the scorer's reason, which the eval receipt does not record. Each run spends 7 requests on the stored Anthropic key and never prints the key. The product run is `assistant eval --live --model <id> --store <scratch dir> --json`.

All runs below used a scratch store, so no new-format receipt touched the installed app's settings.

## Runs (2026-11-30, operator-approved cost)

| # | What | Model · cap | Result |
|---|---|---|---|
| 1 | `assistant eval --live` (product) | `claude-sonnet-4-5` (the app default) · 2,048 | Every live case failed. Probe run 2 shows why. |
| 2 | probe | `claude-sonnet-4-5` · 2,048 | All 7: HTTP 404 `not_found_error`, "model: claude-sonnet-4-5". The eval scored each as a refused reply ("invalid-json"). |
| 3 | probe | `claude-sonnet-5-5` · 2,048 | 4/7 pass. Decomp `ASSISTANT-RESPONSE-TRUNCATED` at 2,048 output tokens. SetupSeed timed out at 30 s on both cases. |
| 4 | probe | `claude-sonnet-5-5` · 8,192 | 6/7 pass. **Decomp validates as Shown: 2,543 output tokens, 17.6 s.** The SetupSeed timeouts did not recur. `c02-provenance-tags` was refused by the label scorer although its labels were correct. |
| 5 | `assistant eval --live` (product, after the two fixes below) | `claude-sonnet-5-5` · 8,192 | 10/11 active items met. `eval-06-attribution-precision` 1/2: its live case `c06-valid-citation` failed this time and passed in runs 3 and 4. |
| 6 | probe | `claude-fable-5-2` · 8,192 · 30 s | 6/7 pass, `c06` included. Decomp `ASSISTANT-TIMEOUT` at 30 s. |
| 7 | probe, decomp only | `claude-fable-5-2` · 8,192 · 120 s | Decomp validates: 3,129 output tokens, 40.7 s. |
| 8 | probe | `claude-sonnet-5-5` · 8,192 · 30 s | 7/7 pass (`c06` now 3 of 4 calls). |

## Model comparison (runs 6–8, same 7 live cases, measured tokens × list price)

Input tokens were identical per case for both models (1,710–3,681). Listed prices per million input/output tokens: Fable 5.2 $8 / $40, Sonnet 5.5 $2 / $10.

| Case | Fable out · cost · time | Sonnet out · cost · time |
|---|---|---|
| setup-seed | 507 · $0.047 · 8.0 s | 563 · $0.012 · 5.5 s |
| experiment sweep | 459 · $0.037 · 4.9 s | 398 · $0.009 · 3.2 s |
| provenance labels | 314 · $0.041 · 5.6 s | 652 · $0.014 · 5.1 s |
| analysis explanation | 712 · $0.042 · 10.5 s | 279 · $0.006 · 3.3 s |
| case diff (injection) | 1,004 · $0.060 · 15.4 s | 687 · $0.012 · 5.7 s |
| **Notebook decomp brief** | 3,129 · **$0.155** · **40.7 s** | 2,352 · **$0.031** · **17.7 s** |
| Notebook candidate | 1,711 · $0.095 · 23.5 s | 1,033 · $0.017 · 7.1 s |
| **Live eval (7 calls)** | **$0.48 · 109 s** | **$0.10 · 48 s** |

Fable costs about 4.7× more per task: 4× the list price, and longer answers. It took 2–3× longer per call and exceeds the app's default 30 s timeout on the decomp brief. Quality was equal on these cases: Fable 6/6 of the cases it finished plus the decomp at 120 s; Sonnet 7/7 in run 8. Seven cases cannot separate the two models' quality.

**Decision (operator, 2026-11-30):** the default model is `claude-fable-5-2`. The default request timeout goes from 30 s to 90 s, about 2× the 40.7 s decomp call. The 8,192-token cap already covers 2× Fable's 3,129-token reply.

## What the runs changed (red first, then green)

- `AssistantSettings_DefaultTokenCapCoversAMeasuredDecompReply`: the default per-request cap goes from 2,048 to 8,192, which is at least 2 × the measured 2,543.
- `AssistantEval_LabelScorerJudgesLabelsNotTheFixtureShape`: eval-02 now checks that stated fields are tagged Stated and no other field is. It no longer requires a Defaulted row, which only the canned fixture had. The live reply from run 4 is the pinned fixture, plus two mislabel mutations that must fail.

## Findings not fixed here

| Finding | Evidence | Why it matters |
|---|---|---|
| The default `ModelId` `claude-sonnet-4-5` returns 404 for this key | Run 2 | A user who keeps the default never gets a working assistant. Choosing the default model is the operator's call. |
| The eval scores a transport error as a model failure | Runs 1–2: a 404 became "Evaluation failed — below threshold" | A wrong model id, a timeout or a cut-off reply reads as a bad model. The receipt has no per-case reason. |
| Single-case items at threshold 1.00 are brittle to run-to-run variance | Run 5 vs runs 3–4 (`c06-valid-citation`) | One unlucky reply disables proposals. The failing reason was not recorded (see the row above). |
| First call with a new structured-output schema can exceed the 30 s timeout | Run 3 (SetupSeed, 30.0 s) vs run 4 (6.1 s) | Inferred: provider-side schema compilation on first use. Not measured beyond these two runs. |
