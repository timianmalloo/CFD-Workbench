---
id: proof-w4-guided-desktop
title: "W4 track E: the guided assistant on the Desktop product path"
type: proof-pack
summary: "Red-first ledger for track E: the AssistantComponent out of the controller, the guided sidebar as the single CAD entry point, the consent preview's refusal marks, the FR-020 copy scan, and the story checks."
status: active
owner: "@track-e-guided-desktop"
phase: implementation
tags: [w4, guided-assistant, desktop, red-first]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-w4-guided-core, rel: depends-on }
---

# W4 track E: the guided assistant on the Desktop product path (Ruling 310 D3, Ruling 311)

Proof note for `feat/w4-guided-desktop`. The reproducing script is `bash docs/proof/w4-guided-desktop/run-guided-desktop-checks.sh`.
It builds the Desktop tests in Release once and runs the `--wave11-ai` suite filtered to this track's checks.

## Red-first ledger (H10)

Each row is a check, the commit where it was red, the red line, and the commit where it turned green.

| check | red commit | red line | green commit |
|---|---|---|---|
| `GuidedE_AssistantComponent_OwnsHubApplyPathAndDisposal_NoPartialController` | `1612f961` | `FAIL ... the controller still owns assistant members: get_LastAssistantGeometryEdit, ..., OnAssistantStateChanged, PreviewAssistantGeometryEdit, ApplyAssistantGeometryEditAsync` | the items 1-2 green commit (see git log) |
| `GuidedE_SingleCadEntryPoint_SidebarNotPromptBar_NoKeyCard` | `1612f961` | `FAIL ... the model area still hosts a CAD prompt bar: CadAssistantBar` | the items 1-2 green commit (see git log) |
| `GuidedE_ConsentPreview_MarksOpsTheApplyWillRefuse_AcceptDisabled_BytesKept` | (red 2 commit) | `FAIL ... the consent preview lists 0 ops (card visible: False), not 3` | pending |
| `GuidedE_SidebarPrompt_ConsentMarksApply_Accept_AppliesOneUndoStep` | (red 2 commit) | `FAIL ... the one admitted op is not marked 'will apply': ` | pending |

## Item 1: the assistant leaves the controller (H7)

Measured with `wc -l` and `git grep -c Assistant` on main `025fbf75` and after the move. There is no `partial class WorkbenchController` (the check scans `src/`).

| file | lines before | lines after | `grep -c Assistant` before | after |
|---|---|---|---|---|
| `src/CfdWorkbench.Desktop/WorkbenchController.cs` | 5507 | 5464 | 22 | 10 |
| `src/CfdWorkbench.Desktop/ModelArea.axaml.cs` | 1121 | 1031 | 44 | 16 |

`Desktop/Assistant/AssistantComponent.cs` now owns the hub, the hub's state wiring, the CAD preview and apply path (FR-002) and disposal. The controller lends it a private `IAssistantHost` adapter (open revision, accepted bytes, the direct-command path, the commit, the change notification). `controller.Assistant` stays as a read-through to the hub, so the other areas' views (Setup, Analysis, Notebook, Results, Run) are unchanged.

## Item 2: one CAD entry point (Ruling 311 Q6) - old check to successor

The CAD prompt bar (`ModelArea.CadAssistantBar`) and its submit handler are gone; `GuidedAssistantSidebar` replaces them. Every old check keeps its name and now drives the sidebar, so the PASS-name diff of `--wave11-ai` against main's ring log has no missing name (main 17, branch 19: the two `GuidedE_` checks are new).

| old check (main) | what it read on the bar | successor |
|---|---|---|
| `AllSevenAreas_LoopbackByokRoundTrip_ConsentPreview_ExportNoAction_ExperimentZeroRun` (Area 2) | collapsed by default, toggle, COPY-907 title | same check, on `ModelView.GuidedSidebar` |
| `ThemeBrushes_LightDarkHighContrast_Wave10AndWave11Surfaces` | brushes resolve on the CAD bar in 3 themes | same check, on the sidebar (no new brush key) |
| `W12B_CadAssistantTrigger_CommandPalette_AndAutoCollapse` (R2-01) | NavCadAssistantButton reveals it; auto-collapse leaving CAD; `assistant.cad` opens and closes it | same check, on the sidebar |
| `W12B_UnifiedAreas_SetupLiveRefresh_ResultsLiveTitle_MeteredCapChip` (R2-08) | `UsageChipText` = 'Used 0/50 today' | same check, on the sidebar's `UsageChipText` |
| `AiApply_*` (5 checks) | `controller.ApplyAssistantGeometryEditAsync`, `ModelArea.AssistantApplyFeedback` | same checks, on `controller.AssistantComponent.ApplyGeometryEditAsync` and `AssistantComponent.ApplyFeedback` |

`AssistantPromptBar` the type stays: the Analysis (AI-08) and Experiment (AI-09) areas still use it. Q6 retires the *CAD* bar; the E row's 'AssistantPromptBar.* is deleted' would also remove those two areas' entries, which is outside Q6. This is raised to the owner as a decision request.
