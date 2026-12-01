---
id: proof-eval-gate-hardening
title: "Proof: live evaluation gate hardening (transport errors, per-case diagnostics, eval-06 stabilization)"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: implement
tags: [assistant, byok, eval-gate, hardening, transport-error, tdd, mutants]
links:
  - { to: proof-assistant-live-eval, rel: relates-to }
  - { to: investigation-notebook-schema-refusal, rel: relates-to }
  - { to: design-byok-assistants, rel: implements }
review-by: "2027-02-28"
summary: >-
  End-to-end proof pack for Option B Live Evaluation Gate Hardening (Findings 2-4 from proof-assistant-live-eval):
  typed TransportError vs ModelFailure case results hashed inside AssistantModelEvalReceipt, backwards-compatible
  cfdw-assistant v1 persistence, bounded single retry on transient schema-compilation timeout, eval-06 attribution
  stabilization preserving the 1.00 floor, CLI and Desktop diagnostic surfaces (COPY-968..972), red-first TDD
  evidence, 4 live mutants killed, and full static + test gate verification.
---

# Proof: live evaluation gate hardening

**Result.** Findings 2, 3, and 4 from `docs/proof/assistant-live-eval/README.md` are hardened across Core, Analysis, Persistence, CLI, and Desktop while preserving 100% backwards compatibility with legacy `cfdw-assistant` v1 receipts (integrated under merged `EvalThresholdsVersion = "2.1"` with 13 active items and 1 reserved item). All four live mutants were killed by the new tests.

## 1. Root-Cause Findings on `c06-valid-citation` (Verified from Source)

1. **Knowledge snippet vs `KnownKnowledgeIds` mismatch (`AssistantService.cs:277-291` vs `AssistantEvalSuite.cs:356-361`):** `BuildOfflinePreview` attached up to 3 BM25 snippets from all 18 entries in `KnowledgeCorpus.json`, while `analysisInput.KnownKnowledgeIds` only admitted 3 hardcoded IDs. Citing another real attached corpus snippet triggered `unresolved-citation`. **Fixed** by populating `analysisInput.KnownKnowledgeIds` from `KnowledgeRetriever.LoadEmbedded().KnownIds` while keeping fabricated IDs (`kb:does-not-exist`, `run-does-not-exist`) 100% refused.
2. **Derived-arithmetic numeral trap (`AssistantValidators.cs:1129-1161` + `KnowledgeCorpus.json:58`):** `kb:analysis-cavitation-screen` mentions `margin sigma / (-Cp_min)`, inviting a live model to compute `0.33`, `1.36`, or `1.0` — none of which exist in `SharedContextText` (`9.5`, `1.24`, `0.91`) — or to copy numerals from attached snippets (`0.5`, `2`, `4`, `5`), triggering `AI-03` `unsupported-numeral`. **Fixed** by tightening `AssistantResponseContracts.ExplanationRules` and `c06-valid-citation`'s prompt to forbid derived arithmetic and snippet numerals while retaining `"Summarize sigma vs -Cp_min."`.
3. **Sign-flipped restatement trap (`AssistantValidators.cs:269-271`):** Writing `Cp_min = -0.91` emits token `"-0.91"`, which does not match `"0.91"` from `-Cp_min=0.91`. **Fixed** in `ExplanationRules` and `c06-valid-citation`'s prompt.
4. **Missing per-case diagnostic trail:** Receipts previously stored only aggregate item counts. **Fixed** via hashed `AssistantModelEvalReceipt.CaseResults[]` surfaced in Persistence, CLI, and `AssistantSettingsDialog`.

## 2. Red-First Evidence

Before modifying any file under `src/`, new red-first tests were added in:
- `tests/CfdWorkbench.Core.Tests/EvalGateHardeningTests.cs`
- `tests/CfdWorkbench.Analysis.Tests/EvalGateHardeningServiceTests.cs`
- `tests/CfdWorkbench.Cli.Tests/AssistantPersistenceAndCliTests.cs`
- `tests/CfdWorkbench.Desktop.Tests/Wave11AiUiTests.cs`

Running `dotnet build CFDWorkbench.slnx --no-restore` failed RED with **56 compile errors** across all four test projects (`AssistantEvalCaseResult`, `AssistantEvalCaseOutcomeKind`, `TransportErrorStatusLabel`, `HasTransportError`, `TransportErrorCodes`, `CaseResults`, `EvalRowItem.HasDiagnostic/DiagnosticText`, and `COPY-968..972` helpers did not exist).

## 3. Live Mutants Killed (4 / 4)

| Mutant | Mutation Applied | Verification Command | Observed Result |
|---|---|---|---|
| **M1** | Collapse `TransportError` into `ModelFailure` in `AssistantEvalSuite.ScoreTransportFailure` | `CFD_TEST_ONLY=EvalGate_ dotnet run --project tests/CfdWorkbench.Core.Tests -- --harness` | **KILLED** (exit 1, 3 failures: `Expected TransportError; actual ModelFailure`) |
| **M2** | Omit `CaseResults` from `AssistantEvalSuite.ComputeReceiptHashHex` | `CFD_TEST_ONLY=EvalGate_ dotnet run --project tests/CfdWorkbench.Core.Tests -- --harness` | **KILLED** (exit 1: `FAIL EvalGate_CaseResultsIntegrity_TamperFails_LegacyReceiptWithoutCaseResultsStillVerifies`) |
| **M3** | Return `ProposalsEnabled: true` when `hasTransportError` is true in `CheckModelEligibility` | `CFD_TEST_ONLY=EvalGate_ dotnet run --project tests/CfdWorkbench.Core.Tests -- --harness` | **KILLED** (exit 1: `FAIL EvalGate_CheckModelEligibility_DistinguishesTransportErrorFromModelFailure_AlwaysFailsClosed`) |
| **M4** | Accept any `kb:` prefix without checking `KnownKnowledgeIds` in `AssistantValidators.TryResolveSingleCitation` | `CFD_TEST_ONLY=EvalGate_ dotnet run --project tests/CfdWorkbench.Core.Tests -- --harness` | **KILLED** (exit 1: `FAIL EvalGate_Eval06AttributionStabilization_CorpusIdsAccepted_UnresolvedStillRefused`) |

All four mutants were reverted cleanly after observing each kill.

## 4. Measured Gate & Test Results

| Gate / Suite | Command | Exit | Observed Output |
|---|---|---|---|
| Clean solution build | `dotnet build CFDWorkbench.slnx --no-incremental` | **0** | 0 errors (3 pre-existing AVLN3001 warnings on untouched dialogs) |
| Full test suite (combined post-merge) | `bash tools/run-tests.sh` / full Release suites | **0** | Core 1060 passed (7 skipped, 0 failed) · Analysis 384 passed (1 skipped, 0 failed) · Desktop 1022 passed (1 skipped, 0 failed) · CLI 53 passed (1 skipped, 0 failed) · Python unittest 11 ran (0 failed) — 2,530 passed, 0 failed |
| `STORE-SUBSET` | `py -3 tools/store_subset.py` | **0** | `STORE-SUBSET ok: 116 store check(s) partitioned` |
| Event subscribers | `py -3 tools/check-event-subscribers.py` | **0** | `58 event(s), 4 allowed, 0 finding(s)` |
| XAML token lint | `py -3 docs/ai-forward-pack/scripts/xaml-token-lint.py src/CfdWorkbench.Desktop` | **0** | `clean - no XAML token findings` |
| Proof PII scan | `py -3 tools/check-proof-pii.py` | **0** | `PROOF-PII ok: 0 Windows user paths or machine SIDs (1 allowlisted)` |
| Design token lint | `py -3 docs/ai-forward-pack/scripts/design-lint.py --strict DESIGN.md` | **0** | `clean - all token references resolve (0 warning(s)).` |

*(Note: `docs/docs-index.js`, `docs/audit/*`, and `docs/security/*` were intentionally left untouched on this branch per worktree containment; the Coordinator regenerates derived index/audit/rollup artifacts once after merging Option A + Option B.)*

## 5. How to Reproduce

```bash
dotnet build CFDWorkbench.slnx --no-incremental
bash tools/run-tests.sh
py -3 tools/store_subset.py
py -3 tools/check-event-subscribers.py
py -3 docs/ai-forward-pack/scripts/xaml-token-lint.py src/CfdWorkbench.Desktop
py -3 tools/check-proof-pii.py
py -3 docs/ai-forward-pack/scripts/design-lint.py --strict DESIGN.md
```
