---
id: proof-guided-ai-assistant
title: "Proof: Option A Integrated Guided AI Assistant & Conversational CAD Edit Experience"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: implement
tags: [assistant, guided-ai, cad-edit, byok, tdd, mutants]
links:
  - { to: design-guided-ai-assistant, rel: implements }
  - { to: spec-guided-ai-assistant, rel: relates-to }
  - { to: design-byok-assistants, rel: relates-to }
review-by: "2027-02-28"
summary: >-
  End-to-end proof pack for Option A Integrated Guided AI Assistant across Core, Analysis, CLI, and Desktop
  (4 canonical conversational CAD scenarios, AR hold policies, TipChord refusal + feasible repair, Tier-0 Guide,
  AI-04 read-only payload inspector, loopback free-text Edit Wing, 3-theme brush resolution, red-first TDD,
  4 live mutants killed, and combined integrated verification).
---

# Proof Pack — Option A: Integrated Guided AI Assistant & Conversational CAD Edit Experience

- **Branch:** `feat/guided-ai-assistant`
- **Design basis:** `docs/design/guided-ai-assistant.md` (`design-guided-ai-assistant`)
- **Specification:** `docs/specs/guided-ai-assistant.md` (`spec-guided-ai-assistant`, copy IDs `COPY-946..COPY-967`)
- **Copy registration:** `DESIGN.md` (`COPY-946..COPY-967`, `proposed`; `COPY-943..COPY-945` untouched)

## 1. Red-First TDD Evidence

Before adding any production implementation files, all four test suites (`GuidedAssistantCoreTests.cs`, `GuidedAssistantServiceTests.cs`, `GuidedAssistantCliTests.cs`, `GuidedAssistantDesktopTests.cs`) were written and registered in their respective harnesses, then built with `dotnet build CFDWorkbench.slnx`:

- **Observed RED result:** Build exited `1` with `80 Error(s)` across `Core.Tests`, `Analysis.Tests`, `Cli.Tests`, and `Desktop.Tests` on missing `GuidedAssistantCompiler`, `GuidedNextActionEngine`, `ArHoldPolicy`, `GuidedAssistantService`, `GuidedAssistantSidebar`, `GuidedSidebarState`, `ApplyGuidedEditPreviewAsync`, and `GeometryEditOp` extended parameters.
- **Observed GREEN result:** After implementing pure Core, Analysis, CLI, and Desktop slices, non-incremental Debug and Release builds succeeded with `0 Error(s)`, and all test projects passed with `0 failed`.

## 2. Live Mutant Kills (All 4 Mutants Killed & Reverted)

| Mutant ID | Fault Injected | Killing Test | Observed Failure | Status |
|---|---|---|---|---|
| **M1** | Bypassed `AI-BASE-DRIFT` check in `AuthoringSession.CommitGuidedEdit` | `GuidedAssistant_BaseRevisionDrift_BlocksCommitAndLeavesRevisionIntact` | `InvalidOperationException: Expected refusal AI-BASE-DRIFT` | **KILLED & reverted** |
| **M2** | Bypassed `TipChord.Admits` check in `GuidedAssistantCompiler.CompilePreview` & `SetDrivingDimension` | `GuidedAssistant_Scenario2_Ar10_AllThreeHoldPolicies_AndTipChordFloorRefusal` | `InvalidOperationException: Expected False; actual True` | **KILLED & reverted** |
| **M3** | Bypassed `AI-03` `FindUnsupportedNumeral` check in `AssistantValidators.CheckExplanationTextSafety` | `GuidedAssistant_Validators_RawCoordsForbiddenFieldsAndContextualQaSafety` | `InvalidOperationException: Expected Withheld; actual Shown` | **KILLED & reverted** |
| **M4** | Bypassed `LAB-01` `Lab01CopyLint.CheckText` check in `AssistantValidators.CheckExplanationTextSafety` | `GuidedAssistant_Validators_RawCoordsForbiddenFieldsAndContextualQaSafety` | `InvalidOperationException: Expected Withheld; actual Shown` | **KILLED & reverted** |

## 3. Verification Summary

### Automated Test Runs (Release `-c Release`)

| Test Project / Mode | Total | Passed | Skipped | Failed |
|---|---:|---:|---:|---:|
| `CfdWorkbench.Core.Tests` (full harness, combined post-merge) | 1067 | 1060 | 7 | 0 |
| `CfdWorkbench.Analysis.Tests` (full harness, incl. `ArchitectureTests`) | 385 | 384 | 1 | 0 |
| `CfdWorkbench.Cli.Tests` (full harness) | 54 | 53 | 1 | 0 |
| `CfdWorkbench.Desktop.Tests` (full harness, incl. `--guided-ai` 5/5, `--wave11-ai` 10/10, `--ui-w7-analysis` 8/8) | 1023 | 1022 | 1 | 0 |
| `Python unittest` | 11 | 11 | 0 | 0 |

### Static Gates

| Gate Command | Exit Code | Result |
|---|---:|---|
| `py -3 tools/store_subset.py` | 0 | `STORE-SUBSET ok: 116 store check(s) partitioned` |
| `py -3 tools/check-foildsl-spec-sync.py` | 0 | `foildsl spec sync ok: src/CfdWorkbench.Core/FoilSource.cs unchanged on this branch` |
| `py -3 tools/check-event-subscribers.py` | 0 | `check-event-subscribers: 71 event(s), 4 allowed, 0 finding(s)` |
| `py -3 docs/ai-forward-pack/scripts/xaml-token-lint.py src/CfdWorkbench.Desktop` | 0 | `clean - no XAML token findings` |
| `py -3 tools/check-proof-pii.py` | 0 | `PROOF-PII ok: 0 Windows user paths or machine SIDs` |
| `py -3 docs/ai-forward-pack/scripts/design-lint.py --strict DESIGN.md` | 0 | `clean - all token references resolve (0 warning(s)).` |

## 4. Reproduction Commands

```bash
dotnet build CFDWorkbench.slnx -c Release --no-incremental
dotnet test tests/CfdWorkbench.Core.Tests/CfdWorkbench.Core.Tests.csproj -c Release --no-build
dotnet test tests/CfdWorkbench.Analysis.Tests/CfdWorkbench.Analysis.Tests.csproj -c Release --no-build
dotnet test tests/CfdWorkbench.Cli.Tests/CfdWorkbench.Cli.Tests.csproj -c Release --no-build
dotnet run -c Release --no-build --project tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -- --harness --guided-ai
python3 tools/store_subset.py
python3 tools/check-foildsl-spec-sync.py
python3 tools/check-event-subscribers.py
python3 docs/ai-forward-pack/scripts/xaml-token-lint.py src/CfdWorkbench.Desktop
python3 tools/check-proof-pii.py
python3 docs/ai-forward-pack/scripts/design-lint.py --strict DESIGN.md
```
