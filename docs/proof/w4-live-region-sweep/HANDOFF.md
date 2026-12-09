---
id: handoff-w4-live-region-sweep
title: "W4 track E5 handoff: the live-region rows not yet measured"
type: proof-pack
summary: "31 LiveSetting elements are covered by the shell announcer by class but have no out-of-process row yet; each with its shortest known trigger. The lint's PENDING set lists the same names and may only shrink."
status: active
owner: "@track-e5-live-region"
phase: implementation
tags: [w4, accessibility, desktop, handoff]
links:
  - { to: proof-w4-live-region-sweep, rel: depends-on }
---

# Track E5 handoff: rows still to measure

The tool-call budget ran out before these rows. Each needs one `Shell(...)` or `Window(...)` row in
`tests/CfdWorkbench.Desktop.Tests/LiveRegionUiaTests.cs`, red first (disable `LiveRegionAnnouncer.Register()` for the red run),
and its name removed from `PENDING` in `tools/check-live-regions.py` (the lint fails a stale entry). Triggers come from the
existing in-process tests (file:line in `tests/CfdWorkbench.Desktop.Tests/`). Status of every row below: **not measured**.

| element | area | shortest known trigger |
|---|---|---|
| PanelBanner, PanelErrorText, AlertBanner | Analysis panel, Properties | a failing analysis method, then Bind (`AnalysisPanelTests.cs:120`) |
| HeadlineText | Compare pane | Evaluate, Compare tab, `ComparePaneView.Bind` (`ShellWindowTests.cs:638`) |
| InputError | Conditions band | `SpeedInput.Text = "-5"` (`UiW7AnalysisTests.cs:170`) |
| BusyStatusText, VerdictBannerText | Consent preview dialog | delayed loopback send, Cancel (`Wave11AiUiTests.cs:872`) |
| OpOutcomeSummaryText | Consent preview dialog | `GuidedSidebarDesktopTests.cs:101` |
| EvalBusyStatusText | Settings dialog | `Wave11AiUiTests.cs:1003` |
| MatchCount | Catalog dialog | search "E817" (`CatalogDialogTests.cs:56`) |
| LiveText | Comb plate | Larger past the limit (`PlanCombTests.cs:177`) |
| FrontElevation, PlanCanvas | Elevation, plan | locked nudge; the words go to StatusText (`ElevationTests.cs:631`, `PlanCanvasTests.cs:846`) |
| BlockedText, ClosureText, FailureText, WritingText | Export dialog | `ExportTests.cs:234`, `ExportStlTests.cs:307`, `ExportTests.cs:578`; WritingText needs a mesh over 100,000 triangles |
| ReadOnlyNotice | Main window | OneDrive project (`ControllerShellOneDriveTests.cs:257`) |
| SaveBlockedMessage | Save-blocked dialog | `SaveBlockedDialogTests.cs:109` |
| AddPointError | CAD Add point | typed "abc" (no test yet) |
| PlanTracingStrip | Plan view | focus a point, `]` (`PlanCombTests.cs:247`) |
| PointError_ | Points pane | "abc" + Enter in section mode (`PointsPaneTests.cs:250`) |
| RecoveryPanel | Properties | open `m12a-rail-recovery.cfdw` (`ShellWindowTests.cs:3505`) |
| Note_ | Properties | Estimates with MacMeters NaN (`PropertiesViewTests.cs:378`) |
| ErrorText | Rebuild popover | `BeginRebuild("trailing")`, `SetCount(11)` (`PlanCanvasTests.cs:1312`) |
| SaveError, SavedRegion | Save section dialog | `CatalogDialogTests.cs:372`; SavedRegion closes at once |
| ModeReason | Section editor | `SectionEditorTests.cs:594` |
| RunStatusBanner | Sweeps local run | Queue, RunSelectedAsync (`SweepViewTests.cs:112`) |
| OptRefusalText, OptRunStatusText | Sweeps optimize | `OptimizationDesktopTests.cs:34` (a shell row with the default method left the refusal empty; use `ProductWingMethod`) |

Open: `UiaOutOfProcess_LiveRegion_AskAnswerText_FocusMovedAway` failed once in a full live-region run and passed alone and
in the next full run; see the README's gates.
