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

## Item 3: story to check (draft)

D's story table (D item 7) has not landed on main, so this draft follows the spec's Given clauses in A7 order (`docs/specs/guided-ai-assistant.md:169-196`) and names them provisionally. It is re-keyed to D's ids when they land; a missing id becomes a seam request.

| provisional id | Given clause (spec line) | Desktop check | state |
|---|---|---|---|
| GAI-01a | no key: no tooltips, no-key card (:169) | `GuidedE_SingleCadEntryPoint_SidebarNotPromptBar_NoKeyCard` | PASS for the card; the tooltip half waits on D's tooltip engine |
| GAI-01b | evaluated key, stale analysis: Tier-0 steps (:170) | none | blocked: D's next-action engine |
| GAI-02a/b | tooltips On / Off (:173-174) | none | blocked: D's tooltip cards, F's persisted toggle |
| GAI-03a/b | grounded Q&A, ungrounded numeral withheld (:177-178) | none | blocked: D's GuidedAssistantService |
| GAI-04a/b | rounder tip; infeasible radius refused (:181-182) | none | blocked: D's 4.3 compiler and parser ("parser ready") |
| GAI-05 | AR 10 with a hold policy (:185) | none | blocked: D's compiler |
| GAI-06 | profile change (:188) | none | blocked: D's compiler |
| GAI-07 | sweep LE, straighten TE (:191) | none | blocked: D's compiler |
| GAI-08a | base drift (:194) | `W12B_BaseRevisionDriftRefresh_RebasesViaStep1ConsentPreviewNeverForges` (dialog-level, main) | needs a sidebar-driven successor on a guided preview |
| GAI-08b | inspect redacted payload (:195) | `AllSevenAreas_LoopbackByokRoundTrip_ConsentPreview_ExportNoAction_ExperimentZeroRun` (dialog-level, main) | needs a sidebar-driven successor |
| GAI-08c | one-step undo (:196) | `GuidedE_SidebarPrompt_ConsentMarksApply_Accept_AppliesOneUndoStep` | PASS for a FR-002 edit via the sidebar; the guided compiled edit waits on D |
| F1..Fn | B2 flows (:253-296) | none | blocked: D's flow ids; F1's receipt needs F's v3 replay set (H6) |

## Item 8: gates on 7450b1ef

- Every Desktop ring suite, Release, one flag at a time (`run-guided-desktop-checks.sh` shape): 35 of 35 exit 0, FAIL 0; 34 suites SKIP 0, `--controller-shell` SKIP 1 (`Measure_DocumentAtCap_OpenSavePeak`, measurement-only, the same SKIP as main). PASS-name diff against main's ring log: no main PASS name is missing on this branch (`--controller-shell` main 162, branch 162; `--wave11-ai` main 17, branch 23).
- `--theme-evidence`: exit 0, 19 PASS, no FAIL or SKIP.
- `run-verify-gates.py --skip verify-application-core.py verify-application-adapters.py`: OK, 10 gates.
- ux-accessibility (Adversary): first pass BLOCK (toggle state not exposed); Blocker and Majors fixed red-first 08a89c5b to 7450b1ef; re-review PASS-WITH-CONDITIONS. Condition before the join: one out-of-process read of the Assistant toggle state (Inspect, Accessibility Insights, Narrator or the `--uia-read-probe` rail). Re-review Minors: no focus check on close or after submit; auto-collapse drops focus held inside the sidebar; disabled Accept has no HelpText on base drift; the consent dialog sets no focus after the step change; no busy line during apply; sidebar landmark name unchecked. Earlier open Minors: no catch in the sidebar submit, status badge wrap and copy register, case diff shows no old value, no Narrator pass, toggle state read in process (not through `--uia-read-probe`).

## Remaining for track E (blocked on D's join)

- Merge main when the coordinator names the "parser ready" SHA; then item 3 (one sidebar-driven check per story id, red first, receipts through the settings eval path for F1) and item 4 (FR-038 loop, timeout and rate-limit states, trend, CAD-to-notebook re-entry).
- The overlays (plan ghost, section) with token-colour pixel checks (H7), Open control focus read out of process, anchored tooltips, analysis freshness and live analysis context: each needs D's engine or service types.
- Item 5's open half: objective weights and operating point ids (see above).
