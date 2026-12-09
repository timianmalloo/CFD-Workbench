---
id: handoff-w4-live-region-sweep
title: "W4 handoff after track E7: PENDING is empty; the proof runs that remain"
type: proof-pack
summary: "Track E7 fixed the E6 join ring's three failures, added the last 14 out-of-process rows (PENDING is empty) and closed the E6 review's four Majors (three fixed red-first, one measured harmless). The owner held the machine for the R2 join and E7's tool-call budget ended before the final runs. This file lists them in order. W4 stays open until they pass and the ux-accessibility lens clears its BLOCK."
status: active
owner: "@track-e7-live-region-close"
phase: implementation
tags: [w4, accessibility, desktop, handoff]
links:
  - { to: proof-w4-live-region-sweep, rel: depends-on }
---

# Handoff after track E7: the runs that remain

State at E7's last commit, on `feat/w4-live-region-sweep`: e5ee4fbb (ring items a and b), c3f21f81 (red rows), 97c6deff
(green, eight probe parts), then the proof commit. `PENDING` in `tools/check-live-regions.py` is empty and the lint passes.
The README's "Track E7" section has the evidence.

**Not yet run at 97c6deff.** Its last change came after the owner held the machine for the R2 join: one reader process
per row (the listener walks the window and reports focus when it stops) and eight `--uia-probe` parts. The run before it
(four parts, three reader processes per row) passed 64 of 64 checks, but each part took 145-160 s when the four ran at
once.

Do these in order (Release; build once with `dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release`):

1. **The eight parts at once.** Start `CfdWorkbench.Desktop.Tests.exe --harness --uia-probe --part=k/8` for k = 1..8 together.
   Every part passes, and each is well under 120 s. If a part is near the limit, raise the part count in
   `DesktopHarness.SuiteModes` (`WorkbenchTests.cs`). Never raise the limit.
2. **Red without the announcer** for VerdictBannerText, OpOutcomeSummaryText, ClosureText, WritingText and ReadOnlyNotice
   (E6's method): comment out `LiveRegionAnnouncer.Register();` in `App.axaml.cs`, build, run those five rows with
   `CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_<name>,...`, restore the line, rebuild. Each should read `silent`. Fill the five
   "not run yet" cells in the README. The other rows are red at c3f21f81 or are native ("announces" either way).
3. **Narrator (item 4).** NVDA is not installed. Narrator writes no speech log, so what it speaks is a named gap without a
   person listening. What can be measured: with `CFD_LIVE_REGION_COLD=1 CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_Cold_`, run
   `--uia-probe` once without Narrator and once beside it (start `C:\Windows\System32\Narrator.exe`, wait about 8 s, run,
   then stop the Narrator you started). The two rows (`Cold_AlertBand`, `Cold_AskAnswerText_FocusMovedAway`) listen on the
   desktop and walk nothing. Each row prints `announcerNode=`: whether any UIA client reached the window's announcer. If no
   reader reaches it, the announcer's echo raises nothing: that is the open risk under every "announcer" row.
4. **The full ring once:** `bash tools/run-tests.sh`; quote the four `passed` lines. Watch the perf ceilings: the announcer
   now looks at the live descendants of every control that becomes visible.
5. **Ready:** `bash tools/track-ready.sh <scratch>`; the Desktop suite flags that touch the changed files, green in Release
   (`--uia-probe` parts, `--controller-shell`, and the flags that run `ExportTests`, `ExportStlTests`, `SaveBlockedDialogTests`,
   `ControllerShellOneDriveTests` and `GuidedSidebarDesktopTests`: the export dialog now focuses its reason when it opens
   blocked); `--uia-probe` alone five times; then one ux-accessibility review in Adversary Mode.

Open from the E6 review, not addressed by E7: the announcer keeps its last message; a moved-away answer is read without its
citations; joined messages have no sentence break; the lint credits `PlanCanvas`, `FrontElevation` and `SavedRegion` for rows
that read StatusText.

SavedRegion: decision request `req-01M9E8CKJ6TBXFWEQ70P7CYB2A` (owner), fallback (a) taken: its row reads the owner's
status line after a real Save to My sections.
