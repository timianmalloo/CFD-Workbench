---
id: proof-track-aa-section-release
title: "Proof - track AA: section release under 50 ms"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, performance, desktop, readiness, section-editor]
links:
  - { to: coordination-section-release-and-values-followups, rel: implements }
  - { to: proof-track-y-fidelity, rel: relates-to }
  - { to: proof-track-r2-section-release, rel: relates-to }
  - { to: proof-track-s-planform-broadcast, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track AA's evidence: the rules written before the runs (Y's clearance rule, the drain rule, the subscriber table), the
  re-attribution of the section-release turn on main, the cut by input key, and the clearance runs.
---
# Track AA - section release under 50 ms

Plan: `docs/coordination/section-release-and-values-followups.md`, track AA, conditions G1-G5. Branch
`perf/section-release`, base main `b5cd8cdf` (its `src/`, `tests/` and `tools/` are identical to `55c49e83`:
`git diff --stat 55c49e83 b5cd8cdf -- src tests tools` is empty). Release builds only; alone on the machine; logs and
probes in the session scratchpad, folder `track-aa/`, never under `.tmp-tests/` and never committed.

## 1. Rules (written before any run)

### 1.1 Clearance: track Y's rule 1.1, quoted in full (G1)
> - **Run.** Rebuild Release, then `bash docs/proof/track-s-planform-broadcast/alone.sh freeze 3
>   Readiness_SectionReleaseFreeze_Under50Ms --readiness` (track S's script, unchanged; `S_OUT` set to the scratchpad).
> - **Load.** A run is quiet when its load (the check's `READINESS-LOAD` line, or the load in its FAIL line) is below 3.0
>   (Ruling 298). A run at or above 3.0 is recorded and counts neither for nor against.
> - **Each alone run quotes its ms value and its load** (E11).
> - **Cleared** only when 3 of 3 consecutive quiet alone runs print `PASS Readiness_SectionReleaseFreeze_Under50Ms` with
>   the worst release block at or under 50 ms, **and** 3 rings of `bash tools/readiness-ring.sh` with the line removed each
>   exit 0 **and** each quote `PASS Readiness_SectionReleaseFreeze_Under50Ms` (exit 0 alone does not show the check ran).
> - **Any quiet FAIL means not cleared.** No re-run clears a FAIL. Not cleared: the line stays in
>   `tests/readiness-known-failures.txt`, the pin in `tools/readiness-ring.sh` stays 1, and the runs are quoted here.
> - **Cleared:** remove the line, set the pin 1 -> 0, and `bash tools/readiness-ring.sh --self-test` must be green.
> - **The measurement is fixed (C9).** No timed region, sample count, budget or load gate changes in this track.

Added by G1 for this track:
- **Every alone run is quoted**, MISS runs included.
- **Unchanged against `55c49e83`:** `git diff 55c49e83` is empty over `SectionEditorTests.cs:1953-2029` (the check),
  `MarkLoad`, `LoadSince`, `FrameBudgetVerdict` and `ReadinessGate*`.
- **No runtime config change:** no GC or tiering setting in a csproj, no `LatencyMode`, no thread priority. The work stays
  synchronous (Ruling 292): nothing is moved to a later post or timer.

### 1.2 The drain rule (G2)
`Settle` (`SectionEditorTests.cs:1963`) returns on the turn in which the assessment lands, so work moved to a later post or
timer would never be timed. A scratch drain probe closes that gap:
- **Probe.** `Probe_SectionReleaseDrain`, scratch only: the freeze check's scenario (3 releases, then the nudge run), each
  followed by dispatcher turns from the release (or the key-up) until idle, plus 1 s. Idle means the assessment has landed,
  the cursor is at the target, and `WhenSurfaceSettledAsync()` is complete. The extra 1 s spans the 250 ms surface-behind
  timer. The release handler (or key-up) counts as one turn. The probe prints its load (`LoadSince`, quiet below 3.0).
- **Runs.** 3 quiet runs before the cut (main's code) and 3 after.
- **Statistics per run.** The longest drain turn (the max over the 4 drains), and the total UI-thread ms (the sum of every
  timed turn over the 4 drains).
- **Pass.** In every "after" run the longest drain turn is ≤ 50 ms, **and** the median total falls by more than the
  spread (max - min) of the 3 "before" totals.
- **The count check counts from release to idle**, not per turn.

### 1.3 The subscribers at `b5cd8cdf` (G3)
`Changed` is raised only by `Notify()` (`WorkbenchController.cs:5408`), which first runs `RequestSurfaceIfChanged()`
(`:5407`). `SectionChanged` is raised by `RaiseSectionChanged()` (`:3148`) and directly in `EnterSectionAsync` (`:2405`).
`NotifySection()` (`:3138`) raises `SectionChanged`, then `Notify()`. Its call sites: `:2451`, `:2500`, `:2617`,
`:3163`, `:3179`, `:3196`, `:5051` - **7, not the 8 that G3 states** (grep of `NotifySection();`, Verified; track S
counted 7 too). Subscriber sweep: `grep -rn "Changed += \|SectionChanged +=" src/`.

| type | event | handler | what it reads | section-dependent |
|---|---|---|---|---|
| `ElevationView` | `Changed` (`ElevationView.cs:181`) | `Update` (`:1139`) | peer names; `RefreshChipPeer` (chips from `SideSections`, which reads `Surface`); `CurrentTargets` (channel points); `Redraw`, whose render reads `Planform`, the channels and `SideSections`/`SliceSection` (`Surface`) | yes: `Surface` and the preview source follow the draft bytes |
| `MainWindow` | `Changed` (`MainWindow.axaml.cs:165`) | `OnWorkbenchChanged` (`:249`), which **posts** | `RefreshShellEditMenu` (every command's enablement: Undo, Redo, Finish) and `RefreshReadOnlyChrome` (title, read-only state) | yes: the Undo item follows the section cursor (M6) |
| `ModelArea` | `Changed` (`ModelArea.axaml.cs:473`) | `OnControllerChanged` (`:580`) -> `RefreshViews` | `Section` (mode), `SectionModeEditor.Bind` (draft, assessment, finish reason: the mode bar), `Setup.RefreshFromSession`, analysis and sweep state | yes: the mode bar shows the assessment (M5) |
| `ModelArea` | `SectionChanged` (`:474`) | `OnSectionChanged` (`:494`) | as above; skipped while `ChangedFollows` (track S) | yes |
| `PlanCanvas` | `Changed` (`PlanCanvas.cs:82`) | `UpdatePlan` (`:1028`) | `Planform` (built from the draft bytes; `Stations[i].ProfileName` changes on a Replace step), `SliceChipName`, `RefreshComb`, `Gesture` | yes: the preview `Planform` is the section draft's bytes |
| `NativeMenuBuilder` | `Changed`, `SurfaceChanged` (`Shell/NativeMenuBuilder.cs:299`) | `Sync` -> `SyncViewItems` | view items' enablement (Fit, 3D, elevations) | Inferred no: mesh and view state |
| `ShellHost` | `Changed` (`Shell/ShellHost.cs:478`) | `OnControllerChanged` (`:911`) -> `RefreshPanes(full: false)` | in the section mode, Properties rebinds only when `SectionPaneInputs` changes (Selection, Inspection, Draft, `Section.Draft`, Estimates, Busy, Analysis); Browser, Points and the editor always rebind | yes |
| `ShellHost` | `SectionChanged` (`:481`) | `OnSectionChanged` (`:2468`) | `Section` (generation, crossing, bytes): the strip's step report | yes |
| `SetupWorkspaceView` | `SetupController.Changed` (`Setup/SetupWorkspaceView.axaml.cs:129`) | `OnControllerChanged` (`:200`) | the Setup controller | not a `WorkbenchController.Changed` subscriber (Verified: `bound` is a `SetupController`, `:48`) |
| `SweepsWorkspaceView` | `SweepController.Changed` (`Sweeps/SweepsWorkspaceView.axaml.cs:37`) | `OnControllerChanged` (`:51`) | the sweep controller | not a `WorkbenchController.Changed` subscriber (Verified: `controller` is a `SweepController`, `:9`) |

So 6 types subscribe to the workbench controller's `Changed` and 2 to `SectionChanged`; G3's 8 counts the Setup and
Sweeps views, which listen to their own controllers. The runtime invocation lists are quoted in section 2.

**The cut rule (G3).** A surface is skipped only when its input key is unchanged, never because of which event raised the
change. Every surface the cut skips has a fidelity check (G4): after the turn, once the surface has landed, it shows the
same content as a fresh build; plus a non-vacuity assert per surface (its fresh build differs before and after the step, or
its input key is equal and the surface is declared section-independent). Mutants M1-M6 are each run red, quoted, killed
and reverted. A changed expected count in `GestureFanoutTests` or `T_TC_PaneRefresh_*` is quoted with its old value, new
value and the probe that measured it; no `==` becomes `>=` (G5).
