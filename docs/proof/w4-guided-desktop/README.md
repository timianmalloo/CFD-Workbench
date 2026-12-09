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
| `GuidedE_AssistantComponent_OwnsHubApplyPathAndDisposal_NoPartialController` | `1612f961` | `FAIL ... the controller still owns assistant members: get_LastAssistantGeometryEdit, ..., OnAssistantStateChanged, PreviewAssistantGeometryEdit, ApplyAssistantGeometryEditAsync` | `c2c01d2c` |
| `GuidedE_SingleCadEntryPoint_SidebarNotPromptBar_NoKeyCard` | `1612f961` | `FAIL ... the model area still hosts a CAD prompt bar: CadAssistantBar` | `c2c01d2c` |
| `GuidedE_ConsentPreview_MarksOpsTheApplyWillRefuse_AcceptDisabled_BytesKept` | `0063d2ea` | `FAIL ... the consent preview lists 0 ops (card visible: False), not 3` | the item 7 green commit (see git log) |
| `GuidedE_SidebarPrompt_ConsentMarksApply_Accept_AppliesOneUndoStep` | `0063d2ea` | `FAIL ... the one admitted op is not marked 'will apply': ` | the item 7 green commit (see git log) |
| `tools/check-copy-ids.py` (FR-020: internal ids and jargon in user copy; duplicate COPY ids) | `ea71f899` | `copy ids: 12 internal id or jargon hit(s) in user copy, 0 duplicate COPY id(s)` (exit 1; the 12 lines are in the commit message) | the item 6 green commit (see git log): `copy ids: 0 ... hit(s)`, 1 PENDING (F) |
| `GuidedE_Fr003_OptimizeProposal_SeedsArea4Optimize_NoSweepDraft` | `15cdac35` | `FAIL ... max evaluations not seeded: 12` | the item 5 green commit (see git log) |
| `GuidedE_Fr003_CaseDiff_RendersStructuredChangeList` | `15cdac35` | `FAIL ... the run view has no CaseDiffChangesList` | the item 5 green commit (see git log) |
| `GuidedE_SingleCadEntryPoint_SidebarNotPromptBar_NoKeyCard` (ux-accessibility Blocker: toggle state, focus on open) | `08a89c5b` | `FAIL ... the closed sidebar's button reports toggle state none, not Off` | the a11y green commit (see git log) |
| `GuidedE_ConsentPreview_MarksOpsTheApplyWillRefuse_AcceptDisabled_BytesKept` (Majors: Accept reason, Edit prompt shown) | `08a89c5b` | `FAIL ... the disabled Accept has no reason a screen reader can read: ''` | the a11y green commit (see git log) |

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

## Item 7: the consent preview marks the edits the apply will refuse

The sidebar passes `AssistantComponent.PreviewGeometryEdit` to the consent dialog, which runs the planner on the proposal's base exactly as Apply will. Each edit is marked *Will apply*, *Will be refused* (with the detail and typed code) or *Not checked* (after the first refusal, where the planner stops). When the apply would refuse, a summary names the edit and Accept is disabled. On main the same three-edit reply left Accept enabled and the refusal appeared only after Accept. New copy COPY-988..992 (provisional ids, see the seam request on COPY ids).

Both checks drive the real sidebar and the real dialog through `tests/Shared/LoopbackServer.cs` with committed authored replies under `tests/fixtures/assistant-replies/desktop/`. They are not story certificates: their receipt is seeded with main's `SeedPassingLiveReceiptAsync`, which H6 forbids for story checks.

## Item 6: FR-020 copy lint (Ruling 311 Q1)

`tools/check-copy-ids.py` runs in `tools/check-docs.py` (self-test, then the live scan). It reads every string literal in the Desktop copy classes and every user-visible XAML attribute, and fails on `\b[A-Z]{2,}-\d` or the jargon list (Grill-Me, Accepted source bytes); it also fails on a duplicate COPY id in DESIGN.md. Red on `ea71f899` with 12 hits. Reworded:

| hit | before | after |
|---|---|---|
| `AssistantCopy.OptionalFastModelHelperText` | requires its own AI-06 evaluation receipt | requires its own evaluation receipt |
| `NotebookCopy.StartCardSubtitle`, `StartView.axaml:57` | resolve tradeoffs via grill-me | answer a few questions about the tradeoffs |
| `NotebookCopy.ResponseWithheldBanner` (COPY-934), `NotebookOrchestrator.cs:57` | cited a numeral not present in local solver output or breached LAB-01 copy policy. | cited a number that is not in the local solver output, or made a claim the app cannot support. (row back to proposed) |
| `NotebookCopy.PreviewPayloadButton`, `NotebookWorkspaceView.axaml:417` | Preview redacted payload (AI-04) | Preview redacted payload |
| `NotebookWorkspaceView.axaml:42`, `:512` | 2. Grill-Me; resolve the grill-me questions | 2. Questions; answer the questions |
| `OptimizeWorkspaceView.axaml:62`, `:178` | (ANA-05 load-solved); (COMMIT-01) | (load-solved); no id |
| `ModelArea.axaml:289` | Accepted source bytes | Foil source as saved |

One hit stays PENDING by name: `AssistantSettingsDialog.axaml:128` (AI-06) is F's file; seam request `req-01M9CFR6K3Y9JGS0AAYA2JBTPE` asks F to reword it, and the owner deletes the `OWNER_PENDING` entry at F's join. COPY-961..965 are marked approved (Ruling 311 Q1). The COPY id range is the seam request `req-01M9CFR6S2ZNVC7MRV4JVQJESB` to D.

`--notebook` (main 8, branch 8) and `--optimize` (main 2, branch 2): no missing PASS name.

## Item 5: FR-003 consumers (Ruling 311 Q9) - partial

- An accepted optimize proposal seeds Area 4's optimize draft (max evaluations, wall budget, seed, thickness freedom, the structural proxy row, two-point mode) and opens the Optimize tab; it no longer creates a sweep draft.
- The case diff's `changes[]` render as a structured list (`CaseDiffChangesList`, one row per field) instead of being folded into the summary string.
- **Open:** the proposal's operating point ids and objective weights are not consumed. The optimize draft builds its points and objectives from the session, and `SweepController` (not in E's row) has no setter for them. Marked `simplify:` in `ExperimentSetupView.SeedOptimization`; it needs a SweepController objectives API or a typed refusal in D's FR-003 inventory.

## Item 3: story to check (track E3, on the product path)

Every story id has a Desktop check that drives the real sidebar through `GuidedAssistantService` and `tests/Shared/LoopbackServer.cs`,
with authored replies under `tests/fixtures/assistant-replies/desktop/guided/` (origin `authored`). Story checks mint their v3 receipt
through the settings dialog's live eval against the same loopback (`Rig.MintV3ThroughSettings`; never `BuildReceipt` or
`SeedPassingLiveReceiptAsync`, H6). The spec's story→check table holds no `(pending E)` cell; `tools/check-guided-spec-ids.py` passes.
Run: `CFD_TEST_ONLY=GuidedDesktop_ <Desktop.Tests.exe> --harness --wave11-ai` (Release).

| id | Desktop check | red | green | line |
|---|---|---|---|---|
| GAI-01a | `GuidedDesktop_GAI01a_NoKey_NoTooltips_NoRequests` | `267cd69c` | `41633e69` | PASS |
| GAI-01b | `GuidedDesktop_GAI01b_GuideTab_RankedNextSteps` | `267cd69c` | `41633e69` | PASS |
| GAI-02a | `GuidedDesktop_GAI02a_TooltipCard_ClearOfHandle_EscapeRestoresFocus` | `267cd69c` | `41633e69` | PASS |
| GAI-02a | `GuidedDesktop_GAI02a_OpenControl_FocusesNamedPropertiesControl` | none (green at first run: Open control landed in `41633e69`) | `41633e69` | PASS |
| GAI-02b | `GuidedDesktop_GAI02b_TooltipsOff_NoPins` (persisted through `ShowContextualTooltips`) | `267cd69c` | `41633e69` | PASS |
| GAI-03a | `GuidedDesktop_GAI03a_AskTab_GroundedAnswerCited` (live wing and Analysis readouts in the consented payload) | `267cd69c` | `41633e69` | PASS |
| GAI-03b | `GuidedDesktop_GAI03b_AskTab_WithheldNotice` | `267cd69c` | `41633e69` | PASS |
| GAI-04a | `GuidedDesktop_GAI04a_RounderTip_DiffRows_ApplyOneUndo` | `267cd69c` | `41633e69` | PASS |
| GAI-04b | `GuidedDesktop_GAI04b_Refused_UseMaxRepair` | `267cd69c` | `41633e69` | PASS |
| GAI-05a | `GuidedDesktop_GAI05a_HoldPolicyToggle_Replans` | `267cd69c` | `41633e69` | PASS |
| GAI-06a | `GuidedDesktop_GAI06a_ProfilePreview_Preserved` | `267cd69c` | `41633e69` | PASS |
| GAI-07a | `GuidedDesktop_GAI07a_SweepPreview_Overlay` (plan ghost: token pixel with a preview, not after Discard) | `267cd69c` | `41633e69` | PASS |
| GAI-08a | `GuidedDesktop_GAI08a_BaseDrift_RefreshOverCurrent` | `267cd69c` | `41633e69` | PASS |
| GAI-08b | `GuidedDesktop_GAI08b_InspectPayload_ByteCountHash` | `267cd69c` | `41633e69` | PASS |
| GAI-08c | `GuidedDesktop_GAI08c_UndoLastAiEdit_ByteIdentical` | `267cd69c` | `41633e69` | PASS |
| F1 / H6 | `GuidedDesktop_Receipt_V2LocksGuided_KeepsProposals_V3MintedThroughSettingsUnlocks` | `267cd69c` | `41633e69` | PASS |
| freshness | `GuidedDesktop_Freshness_RunAndEdit_ReachGuideTab` | `267cd69c` | `41633e69` | PASS |
| telemetry | `GuidedDesktop_Telemetry_ActionRecorded_ReachesDesktop` (`ActionRecorded` left the subscriber allow-list) | `267cd69c` | `41633e69` | PASS |

Out of process, through the `--uia-read-probe` rail (`CFD_TEST_ONLY=UiaOutOfProcess_Guided --uia-probe`). The reader now also prints
each element's toggle state and `HasKeyboardFocus` as two trailing columns; the rail's own checks read the first four as before.

| check | what the other process reads | line |
|---|---|---|
| `UiaOutOfProcess_GuidedAssistantToggle_ReportsOffThenOn` | `NavCadAssistantButton` ToggleState Off, On after opening, Off after closing (the ux-accessibility condition before the join) | PASS |
| `UiaOutOfProcess_GuidedOpenManually_FocusesNamedPropertiesControl` | keyboard focus on `TipCornerShapeControl` after "Open manually" (the card's "Open control" takes the same path) | PASS |

## Item 4: FR-038 except the CFD step

| check | red | green | line |
|---|---|---|---|
| `GuidedDesktop_Fr038_Loop_GoalCandidateCadEditReanalysisOptimizeSeed_SeedsArea4` (4 requests; Area 4 Optimize tab, 60 evaluations, seed 7) | `38b9a9a1` (`missing GoalBox`) | `6f119644` | PASS |
| `GuidedDesktop_Fr038_CadToNotebookReentry_KeepsAppliedRevision` | `38b9a9a1` (`missing ContinueInNotebookButton`) | `6f119644` | PASS |
| `GuidedDesktop_Fr038_Trend_TwoAppliedEdits_TwoRowsInOrder` | none (green at first run: the trend landed in `41633e69`) | `41633e69` | PASS |
| `GuidedDesktop_Fr038_Timeout_CopyAndRetry` | `267cd69c` | `41633e69` | PASS |
| `GuidedDesktop_Fr038_RateLimit_RetryAfterCopyAndRetry` | `267cd69c` | `41633e69` | PASS |

The spec's FR-038 table has no Desktop column, so these names live here; adding the column is D's table.

`simplify:` re-entry returns to the Notebook with the session and the applied revision intact; the notebook does not adopt the CAD
revision as a new candidate iteration (`ModelArea.axaml.cs`, upgrade trigger: a notebook API to adopt an accepted revision).

## Item 8: gates on 7450b1ef

- Every Desktop ring suite, Release, one flag at a time (`run-guided-desktop-checks.sh` shape): 35 of 35 exit 0, FAIL 0; 34 suites SKIP 0, `--controller-shell` SKIP 1 (`Measure_DocumentAtCap_OpenSavePeak`, measurement-only, the same SKIP as main). PASS-name diff against main's ring log: no main PASS name is missing on this branch (`--controller-shell` main 162, branch 162; `--wave11-ai` main 17, branch 23).
- `--theme-evidence`: exit 0, 19 PASS, no FAIL or SKIP.
- `run-verify-gates.py --skip verify-application-core.py verify-application-adapters.py`: OK, 10 gates.
- ux-accessibility (Adversary): first pass BLOCK (toggle state not exposed); Blocker and Majors fixed red-first 08a89c5b to 7450b1ef; re-review PASS-WITH-CONDITIONS. Condition before the join: one out-of-process read of the Assistant toggle state (Inspect, Accessibility Insights, Narrator or the `--uia-read-probe` rail). Re-review Minors: no focus check on close or after submit; auto-collapse drops focus held inside the sidebar; disabled Accept has no HelpText on base drift; the consent dialog sets no focus after the step change; no busy line during apply; sidebar landmark name unchecked. Earlier open Minors: no catch in the sidebar submit, status badge wrap and copy register, case diff shows no old value, no Narrator pass, toggle state read in process (not through `--uia-read-probe`).

## E3 ux-accessibility review and gates

ux-accessibility (Adversary, T2, one review, fan-out cap 1): **BLOCK**. The Blocker: a preview appeared with focus left on the hidden
Send button and no announcement (WCAG 2.4.3, 4.1.3). Red `6e9b2a3f`, green `d36a3279`:

| finding | severity | fix | check |
|---|---|---|---|
| preview appears silently, focus lost | Blocker | focus to Apply Change (help text "Proposed change ready: N rows to review.") or Discard | `GuidedDesktop_A11y_FocusFollowsTheFlow_PreviewDiscardCancelFailure` |
| focus lost on Cancel, Apply, Discard, Use max, Retry | Major | focus returns to the step's box, Undo, Apply or Retry; consent opens on Send | same check |
| card actions named by verb only | Major | "<action>: <step title>"; Open control carries the why | `GuidedDesktop_A11y_TooltipCardButtonsNameTheStep_SpotlightNeverSilent` |
| pinned card can cover the next focused control | Major | the card closes when focus leaves it | none (focus-leave path not driven) |
| hint rebuild drops focus; Escape target removed | Major | refocus by the stable hint name | none (rebuild under focus not driven) |
| Spotlight silent no-op | Major | Guide tab status line; the CAD control is focused | `..._SpotlightNeverSilent` |
| empty goal, candidate or seed payload shows nothing | Major | a Retry state; the seed confirms in the Guide tab | none |
| baseline dimmed, not dashed (spec floor) | Major | accepted outline dashed under a preview | `GuidedDesktop_A11y_GhostBaselineDashed_AcceptedNotDimmed` |
| dimming takes handles below 3:1 | Major | the accepted wing stays at full strength | same check |
| disabled Apply without a visible reason | Major | the refusal line always shows beside a disabled Apply | none |
| LiveSetting may be silent on Windows (no LiveRegionChanged raised) | Major (Inferred) | **open**: previews and failures now announce by focus; the Ask answer and withheld notice still rely on LiveSetting. Needs a Narrator or Accessibility Insights trace | none |

Minors fixed: Escape cancels the consent card; the consent card is named; Open Settings shows while guided is locked; the preview line draws
under the focus rings. Minors open: per-step fallback copy for a failure without a message; hold-policy radios not labelled by their
heading; "Use <max> mm" does not name the dimension; heading semantics; "Ready · model" is not in a copy class; the Do with AI
disabled reason is help text only; 24 px targets against the spec's 32 px.

The ring also found that `ThemeBrushes_LightDarkHighContrast_Wave10AndWave11Surfaces` fails when a 31st theme brush is added (spec C2:
no new theme brush). `GuidedPreviewBrush` is now one global brush, so the closed set of 30 is unchanged. The settle-wait source scan
flagged the story checks' clicks; they now go through a pumping `Click(rig, ...)`.

Gates, Release, one flag at a time (logs outside the repo):

- Every Desktop ring suite (35 flags plus `--theme-evidence` and `--perf-ceilings`): exit 0, FAIL 0 on the final source (the
  suites touched after the first pass were rerun: `--wave11-ai` 49 PASS, `--controller-shell` 162 PASS, `--uia-probe` 5 PASS,
  `--plan-canvas` 1..3, `--views` 1..2, `--ui-w7-cad`, `--shell-window` 1..2, `--theme-evidence` 19 PASS, `--perf-ceilings`
  `T_TC_Perf_PlanHeldDragFrameMeasured` PASS, held p95 7.51 ms).
- SKIP: 1, `Measure_DocumentAtCap_OpenSavePeak` (measurement-only), the same as main's ring log (1).
- PASS-name diff against main's ring log (`.tmp-tests/Desktop-harness.log`, copied): main 1085, branch 1122, 37 new, 0 missing.
- `bash tools/track-ready.sh <scratch>`: `TRACK-READY ok a7c5c3b8` (build, desktop-startup, check-docs, xaml-token-lint,
  event-subscribers, verify-gates).

## Remaining for track E (after E3)

- **A Narrator or Accessibility Insights trace** of Send → preview → Apply, a timeout → Retry, and an Ask answer. This settles
  whether Avalonia raises LiveRegionChanged on Windows (the open Major above).

- **Section overlay (H7), not done.** The plan ghost is drawn and pixel-checked (GAI-07a). A section overlay for the profile preview
  (GAI-06a) needs a `ProfileView` of the candidate bytes, which only the controller's session builds (`AuthoringSession.ProfileAt`
  through `WorkbenchController.SectionView`); the guided preview card has no section view. Next step: a controller method that builds a
  section view from candidate bytes, a section canvas in the preview card with `PreviewProfile` in `GuidedPreviewBrush`, and a pixel
  check like GAI-07a's.
- The guided copy (`GuidedCopy.cs`) is not yet registered as COPY rows in DESIGN.md; the COPY id range is D's seam request
  `req-01M9CFR6S2ZNVC7MRV4JVQJESB`.
- Item 5's open half: objective weights and operating point ids (see above).
- FR-038 re-entry adopts nothing into the notebook (the `simplify:` above).
