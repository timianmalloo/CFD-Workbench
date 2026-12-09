---
id: handoff-w4-live-region-sweep
title: "W4 handoff after track E6: the live-region rows not yet measured"
type: proof-pack
summary: "Track E6 measured 17 of E5's 31 pending LiveSetting elements out of process. 14 remain, each with its known trigger and what blocked it. The lint's PENDING set lists the same names and may only shrink. W4 stays open."
status: active
owner: "@track-e6-live-region-finish"
phase: implementation
tags: [w4, accessibility, desktop, handoff]
links:
  - { to: proof-w4-live-region-sweep, rel: depends-on }
---

# Handoff after track E6: rows still to measure

E6's tool-call budget ended before these rows. Each needs one row in
`tests/CfdWorkbench.Desktop.Tests/LiveRegionUiaTests.cs`, red first, and its name removed from `PENDING` in
`tools/check-live-regions.py` (the lint fails a stale entry). For the red run, use
E6's scratch `redrun.sh` (not committed) as the model: disable `Register()`,
build, run, then restore. Rigs already in the file: `Shell` (main window, example in CAD), `Analysis` (shell in Analysis
over a method a row can make fail; use it for Sweeps), `Window` (a dialog owned by the guided rig; `InSection` enters
section mode), `Guided`. Status of every row below: **not measured**.

| element | area | known trigger | what blocked E6 |
|---|---|---|---|
| HeadlineText | Compare pane | Evaluate twice, Compare tab, `ComparePaneView.Bind` (`ShellWindowTests.cs:724`) | one evaluation more on the `Analysis` rig left the headline empty; it needs two selected runs |
| BusyStatusText, VerdictBannerText | Consent preview dialog | delayed loopback send, Cancel (`Wave11AiUiTests.cs:872`) | budget |
| OpOutcomeSummaryText | Consent preview dialog | `GuidedSidebarDesktopTests.cs:101` | budget |
| EvalBusyStatusText | Settings dialog | `Wave11AiUiTests.cs:1003` | budget |
| LiveText | Comb plate | Larger past the limit (`PlanCombTests.cs:177`) | needs the comb shown in the shell (`CombFixture(comb: true)`) |
| FrontElevation | Front elevation | press the fixed dihedral root (`ElevationTests.cs:631`); the words go to StatusText, so read them as `PlanCanvas` does (`name: "StatusText"`) | needs a pointer press on the front view in the shell |
| BlockedText, ClosureText, WritingText | Export dialog | `ExportTests.cs:234`, `ExportStlTests.cs:381`; WritingText needs a mesh over 100,000 triangles | budget |
| ReadOnlyNotice | Main window | OneDrive project (`ControllerShellOneDriveTests.cs:257`) | needs the OneDrive path rig |
| SaveBlockedMessage | Save-blocked dialog | `SaveBlockedDialogTests.cs:109` | budget |
| SavedRegion | Save section dialog | a successful Save | **a finding, not only a row:** the dialog sets the text and closes in the same turn (`SaveSectionDialog.axaml.cs:73-75`), so its own announcer never reads it. The words must reach the owner's status line; measure that on the owner window |
| OptRunStatusText | Sweeps optimize | an optimize run (`OptimizationDesktopTests.cs` T_Opt10) | a long end-to-end run |

Also open (see the README's review table): no Narrator or NVDA pass; the announcer keeps its last message; a moved-away
answer is read without its citations; joined messages have no sentence break.

The E6 ux-accessibility review (README, "Track E6 ux-accessibility review") adds four Majors to fix with these rows: own-event words, transient focus credit, stale nodes after a reattach, and texts reattached with no IsVisible change.
