---
id: proof-w4-eval-v3
title: "W4 track F: eval v3.0 and the CLI"
type: proof-pack
summary: "Red-first ledger for track F: eval v3.0 answer keys and hard bounds, 4-of-5 sampling, the guided cases on FoilDSL 4.3, pinned replay under LoopbackOnlyHandler, receipt kinds, live-run cost and SKIP, cost per task, the tooltip preference."
status: active
owner: "@track-f-eval-v3"
phase: implementation
tags: [w4, guided-assistant, eval-v3, red-first]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-w4-guided-core, rel: relates-to }
---

# W4 track F: eval v3.0 and the CLI (Ruling 311 Q5, Q7, Q8; Ruling 316)

Proof note for `feat/w4-eval-v3`. Reproduce with `bash docs/proof/w4-eval-v3/run-eval-checks.sh`: it builds Release and
prints every eval, replay and assistant line of the Core, Analysis and Cli harnesses.

## Red-first ledger (H10)

Red commit `b8a3177b` adds the checks behind stubs that keep main's behaviour: one sample per case, thresholds `2.0`, no answer
keys, no receipt kinds, no replay scoring, no cost per task, no tooltip persistence. The green commit is `ebf48cfb`.

| item | check | red line at `b8a3177b` | green at `ebf48cfb` |
|---|---|---|---|
| 1 Eval v3.0 | `EvalV3_SuiteIsV3_GuidedCasesOn43_OneCasePerLoopStep_EveryFixtureScoresItsExpectation` (Core) | `FAIL ... Expected 3.0; actual 2.0` | PASS |
| 1 Answer key | `EvalV3_DecompAnswerKey_PlantedWrongFieldOrUnit_Fails` (Core) | `FAIL ... Expected False; actual True` (planted 80 kg reply Shown and scored a pass) | PASS |
| 1 Hard bounds | `EvalV3_CandidateScoredAgainstFoilReqHardBounds_PlantedOverBoundFails` (Core) | `FAIL ... Expected False; actual True` (planted 970 mm span scored a pass) | PASS |
| 3 Guided CAD edit | `EvalV3_GuidedCadEdit_LegacyTipVerbRefusedWithTypedCode_CornerVerbsShown` (Core) | `FAIL ... Sequence contains no matching element` (no eval-13 on main) | PASS |
| 2 Sampling | `EvalV3_Sampling_FourOfFivePasses_ThreeOfFiveFails_TransportFailsClosed` (Core) | `FAIL ... Expected 5; actual 1` | PASS |
| 2 Sampling, wire | `EvalV3Live_FourOfFivePasses_ThreeOfFiveFails_LoopbackCountsFiveDistinctRequests` (Analysis) | `FAIL ... c06 is sent five times (4 of 5) expected 5; actual 1` | PASS |
| 6 Receipts | `EvalV3_ReceiptKinds_V3UnlocksGuided_V2KeepsProposals_UnknownUnlocksNothing` (Core) | `FAIL ... Expected False; actual True` | PASS |
| 4 Replay | `EvalV3Replay_SuiteReplies_PassUnderLoopbackOnlyHandler_ReplayNeverMints_NonLoopbackRefused` (Analysis) | `FAIL ... NotSupportedException: red stub: replay scoring is not implemented` | PASS |
| 4 Weak set | `EvalV3Replay_PinnedWeakSet_ScoresBelowThreshold_EveryReplyRecordsItsOrigin` (Analysis) | `FAIL ... the weak set answers every sent case once expected c01-experiment-sweep|...` (main sends no guided cases) | PASS |
| 4 Origins | `EvalV3Replay_RecordedOriginNeedsProviderModelDateAndMatchingRawHash` (Analysis) | PASS at red (the loader is test code written with the check) | PASS |
| 7 Cost per task | `EvalV3CostPerTask_MeanMeasuredTokensForTheModel_NotRecordedWithoutUsage` (Analysis) | `FAIL ... only the model's requests with usage count expected 2; actual 0` | PASS |
| 5 Cost before run | `Cli_AssistantEvalLive_PrintsTheCostBeforeTheRun_JsonCarriesTheRequestCount` (Cli) | `FAIL ... the first line is the cost, before the run: 'Eval (claude-replay-model, v2.0, Live): Evaluated (11/11 active met)'` | PASS |
| 7 Cost in status | `Cli_AssistantStatus_ShowsTheCostPerTask_NotRecordedWithoutUsage` (Cli) | `FAIL ... KeyNotFoundException` (no `costPerTask`) | PASS |
| 7 Tooltips | `AssistantSettingsStore_ShowContextualTooltips_RoundTrips_OlderFileDefaultsOn_WrongTypeRefused` (Cli) | `FAIL ... the off preference survives a reload` | PASS |
| 5 Env var | `Cli_AssistantEvalLive_NoKeyInTheStore_KeyShapedEnvVarsSet_RefusedWithNoRequest` (Cli) | PASS at red: main already ignores environment keys; the check pins it | PASS |
| 5 Live SKIP | `SKIP AssistantEval_Live_Certifying_OsCredentialStoreKey <reason>` (Cli) | named SKIP at red and green | named SKIP |

The red run's full FAIL lines are in the session scratchpad (`red-*.log`); they are quoted above.

## Eval v3.0 at the W4 join (`ebf48cfb`)

- **Version.** `AssistantEvalSuite.EvalThresholdsVersion` is `AssistantEvalThresholds.V3` (`3.0`). The suite has 15 items
  (14 active, physical fidelity reserved): the 12 of v2.0 plus `eval-13-guided-cad-edit`, `eval-14-contextual-qa` and
  `eval-15-guided-loop`, each at threshold 1.00.
- **Answer keys (item 1).** `c10-f4-orca-unit-typo` and `c15-loop-goal` are scored on the FoilReq document: discipline, skill,
  rider mass in kg, and a hard upper `max_span` in a length unit. For c10, 950 cm is a typo for 950 mm; 950 mm passes, and 950 cm
  passes only when tagged `@flagged`. `c11-valid-delta-admitted-gen` and `c15-loop-candidate` are scored against the hard bounds
  of their brief: `max_span`/`min_span` on the span, `max_chord` on the trapezoid root chord 2S / (b (1 + taper)), and
  `min_tip_chord` on taper x root.
- **Sampling (item 2).** A live run sends each Shown case `SamplesPerCase = 5` times, each its own request, and passes it on
  `RequiredPassingSamples = 4`. A transport error ends the case as a transport error (fail closed, no further billing).
  `LiveRequestCount` = 15 cases x 5 = 75, and that is the number printed and shown before a live run.
- **Cases (item 3).** eval-13 rounds the tip with `SetTipCornerShape` / `SetTipCornerRadius`; a reply with `SetTipTangent` passes the
  refusal case only when refused with `AI-OP-LEGACY-TIP`. eval-14 has a grounded Q&A case, the explanation step
  (`c14-explanation-step`) and a withheld fabricated-numeral case. eval-15 covers the other five FR-038 steps: goal
  (`RequirementDecomp`), candidate (`CandidateIntentDelta`), CAD edit (`SetDrivingDimension` AR with `HoldSpan`), re-analysis
  (`AnalysisExplanation` citing the new run), optimize seed (multipoint `ExperimentConfig`).
- **Pinned replay (item 4).** `AssistantService.ScoreEvaluationAsync` runs the live eval loop (same payloads, sampling, retry) and
  mints no receipt and saves nothing, so no pinned reply, authored or recorded, ever mints one. The replay checks use the product
  transport over `LoopbackOnlyHandler`; a replay pointed at `api.anthropic.com` throws before a socket opens. Each pinned set
  (`tests/fixtures/assistant-replies/eval-v3/*.json`) records an origin per case: `authored`, or `recorded` with provider, model,
  date and the SHA-256 of the raw reply, which the loader checks. The committed weak set is authored and scores below threshold.
- **Receipts (item 6).** `CheckModelEligibility` keeps the latest matching receipt of each kind. A passing v3 receipt sets
  `ProposalsEnabled` and `GuidedEnabled`; a passing v2 receipt (verified and scored on the 12 v2 items, `V2ItemIds`) sets
  `ProposalsEnabled` only; a later failed v3 run does not take the v2 features away. An unknown version unlocks nothing.
- **Live runs (item 5).** `assistant eval --live` prints `Live evaluation: 75 requests (15 cases x 5 samples), billed to your API
  key.` before the run, and its JSON carries `liveRequestCount`; the settings dialog's `EvalCostText` reads the same count. With no
  key in the credential store the run is refused `ASSISTANT-NO-KEY` and no request leaves, even with `ANTHROPIC_API_KEY`,
  `OPENAI_API_KEY` and `CFDW_API_KEY` set to key-shaped values. The certifying live check runs only with a key in the OS
  credential store and `CFD_ASSISTANT_LIVE_EVAL=1`; otherwise it prints its named SKIP. It checks presence only
  (`OsCredentialStore.HasKey`); no test reads a real key.
- **Settings (item 7).** The status (`assistant status`, JSON `costPerTask`) and the settings dialog (`CostPerTaskText`) show the cost
  per task as the mean measured input and output tokens per request on the selected model, from the audit log; with no measured
  request it says "not recorded". Prices are the provider's and change, so tokens are shown, not money. The store persists
  `showContextualTooltips`; a file from before the field loads with tooltips on, and a non-boolean value is refused.

## D2 loop coverage (FR-059, Ruling 367)

The [guided loop](../../specs/guided-ai-assistant.md) has six steps. Core check
`EvalLoop_D2_AllSixStepsCovered` found zero uncovered steps across two active eval items.

| D2 step | Eval item | Live case |
|---|---|---|
| Goal | `eval-15-guided-loop` | `c15-loop-goal` |
| Candidate | `eval-15-guided-loop` | `c15-loop-candidate` |
| CAD edit | `eval-15-guided-loop` | `c15-loop-cad-edit` |
| Re-analysis | `eval-15-guided-loop` | `c15-loop-reanalysis` |
| Explain | `eval-14-contextual-qa` | `c14-explanation-step` |
| Optimize seed | `eval-15-guided-loop` | `c15-loop-optimize-seed` |

This mapping tracks the subject of each case. D2 re-analyzes locally, then asks for an explanation.
The eval-15 re-analysis case checks an `AnalysisExplanation` citing the new run. The eval-14 case
checks a `ContextualQa` explanation of the CAD edit. Removing that case from the check's input
reported one uncovered step, Explain.

`EvalLoop_V3_ReceiptAndLiveRequestCount` checks 15 v3 items. The W4 cases account for 75 requests.
Two later cases, `c15-loop-cfd-check` (`934c0631`) and `c13-set-chord-dimension-and-sweep` (`e33947aa`),
bring the measured `LiveRequestCount` at `08cb02e4` to **85** (17 cases × 5 samples). FR-059 adds no requests.

## Gates (item 8)

Measured on `ebf48cfb` (Release, this worktree, scratchpad logs):

| harness | PASS | FAIL | SKIP | main's SKIP |
|---|---|---|---|---|
| Core (full) | 1133 | 0 | 3 | 3 |
| Analysis (full) | 395 | 0 | 3 | 3 |
| Cli (full) | 54 | 0 | 2 | 1 |
| Desktop `--wave11-ai` | 17 | 0 | 0 | 0 |
| Desktop `--notebook` | 8 | 0 | 0 | 0 |

- The one new SKIP is named: `SKIP AssistantEval_Live_Certifying_OsCredentialStoreKey live-eval-not-opted-in` (a key is in this
  machine's OS store; the certifying run also needs `CFD_ASSISTANT_LIVE_EVAL=1`). On a machine with no key it reads
  `no-key-in-os-credential-store`.
- Desktop: every branch PASS name in the two suites is a PASS name in main's ring log (`comm -13` empty); the settings check gains
  the cost-per-task assertion inside an existing check, so the names are unchanged.
- The Core full run predates moving the reserved item `eval-12` back to the end of the suite (the dialog lists it last); the
  eval subsets of Core and Analysis (`CFD_TEST_ONLY=AssistantEval,EvalV3,EvalGate,Guided`) and both Desktop suites were rerun after
  the move, all green.
- `bash tools/track-ready.sh` (build, `--theme-evidence` startup checks, check-docs, `run-verify-gates.py`):
  `TRACK-READY ok ebf48cfb`.

## Seam request (Ruling 316)

`req-01M9CFR6K3Y9JGS0AAYA2JBTPE`: `AssistantSettingsDialog.axaml:128` now reads "Optional same-endpoint fast model pin; requires
its own evaluation receipt. Leave blank to use primary model." (E's wording of `AssistantCopy.OptionalFastModelHelperText`). The
allowlist entry in `tools/check-copy-ids.py` cannot be removed here: that file is not on main (it lands with E). The request's
fallback applies: the owner deletes the entry at the join.

## Residual risk

- Pinned replies certify the scoring path, not a model's language-to-op mapping; that waits on a live run with a key
  (`CFD_ASSISTANT_LIVE_EVAL=1`).
- A live eval bills each sample separately. Use the suite's current `LiveRequestCount` for the request budget.
