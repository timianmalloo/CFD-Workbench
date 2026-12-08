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

## 2. Re-attribution on main `3cfd529a` (main's code; R2's method)
**Probe** (scratch `track-aa/probe.py`, reverted, never committed): every `Changed` and `SectionChanged` handler is timed
one by one from the invocation list, `RequestSurfaceIfChanged` in `Notify` is timed, every `Render` override of the
visible canvases is timed, the step and assessment landings are marked, and each `Settle` turn records its allocation and
GC counts. A second scratch layer (`probe2.py`, one run) splits `RefreshPanes`, `RefreshViews` and the strip's report.
**The runtime invocation lists confirm section 1.3:** `Changed` reaches `ShellHost`, `ModelArea`, `PlanCanvas`,
`ElevationView` (two instances) in the worst turn; `SectionChanged` reaches `ShellHost` and `ModelArea`.

### 2.1 Alone runs with the probe (every run quoted)
| run | value (worst release block) | release-block median | load | result |
|---|---|---|---|---|
| 1 | 69.39 ms | 63.45 ms | 1.82 | FAIL (quiet) |
| 2 | 118.47 ms | 63.87 ms | 0.44 | FAIL (quiet) |
| 3 | 93.12 ms | 62.59 ms | 0.47 | FAIL (quiet) |
| split | 112.99 ms | - | 0.37 | FAIL (quiet; `probe2`) |

Quoted: `FAIL Readiness_SectionReleaseFreeze_Under50Ms Exception: Readiness_SectionReleaseFreeze_Under50Ms 69.39 ms is over
50 ms at load 1.82 (gate 3)`. The worst turn is always the one in which the step lands; when the assessment is fast its
landing joins the same turn.

### 2.2 The worst turn of each run, in time order (parts contiguous; ms)
| part | run 1 (69.39) | run 2 (118.47) | run 3 (93.12) |
|---|---|---|---|
| step landing, `SectionChanged` alone: `ShellHost.OnSectionChanged` (strip step report) | 10.31 | 4.57 | 10.15 |
| same: `ModelArea.OnSectionChanged` (full refresh; editor bind inside) | 11.83 | 58.26 (gen2 GC in this turn) | 15.01 |
| gap before the "Checking..." `Notify` | 0.9 | 11.3 | 1.2 |
| "Checking..." `Notify`: `ShellHost` pane refresh | 12.55 | 12.80 | 14.76 |
| same: `ModelArea` refresh **again** | 3.08 | 2.51 | 5.60 |
| same: `PlanCanvas.UpdatePlan` + 2 x `ElevationView.Update` | 0.60 | 0.60 | 0.67 |
| layout (gap to the first render) | 6.0 | 7.1 | 4.9 |
| render 1: `SectionCanvas` / `PlanCanvas` / elevation overlays / cues | 9.44 / 1.70 / 1.32 / 0.34 | 9.59 / 1.78 / 1.41 / 0.3 | 11.07 / 1.86 / 1.52 / 0.3 |
| assessment landing `NotifySection`: panes / `ModelArea` / plan + elevation | 4.18 / 3.77 / 0.58 | 3.38 / 3.01 / 0.45 | 6.16 / 5.50 / 1.74 |
| render 2 in the same turn: `SectionCanvas` / `PlanCanvas` / overlays | - (next turn) | - (next turn) | 4.84 / 2.38 / 1.53 |
| **named parts, layout included** | **65.7 of 69.39 (95 %)** | **105.8 of 118.47 (89 %; the 11.3 ms gap is not attributed)** | **88.0 of 93.12 (95 %)** |
| allocated on the UI thread; GC gen0/1/2; pause | 47.9 MB; 7/2/0; 12.7 | 47.8 MB; 8/2/1; 12.5 | 49.2 MB; 7/2/0; 10.4 |

Inside the parts (`probe2` run, worst turn 63.48 ms): strip report 5.74; `SectionModeEditor.Bind` 8.04 (step), 1.00
(assessment); `Setup.RefreshFromSession` 0.84 on **each** of the 3 `ModelArea` refreshes (2.4 MB each); Properties 6.49
(rebinds: `Section.Draft` is in its key); Browser 1.49; Points 2.54 then 0.67; Layers 0.87 then 1.82; strip items 0.52;
activity rail 1.79 then 0.52. Run 2 of that layer had Properties 37.58 and Browser 31.08 ms in one turn (gen2 GC):
outliers of the same size as R2's.

**What is left after S, S2 and the Z caches.** `Planform` and the channel/section caches no longer show: plan and
elevation update in 0.6 ms and render in 3 ms. The turn is now the section editor's own work (strip report 5-10,
editor bind 7-8, `SectionCanvas` 8.5-11), the panes (Properties 6.5, the rest 6-8), two to three `ModelArea` refreshes,
one layout, and 10-13 ms of GC pause inside them.

### 2.3 Drain before (G2 probe, 3 quiet runs)
| run | load | longest drain turn | total UI-thread ms (4 drains) |
|---|---|---|---|
| 1 | 0.48 | 64.10 | 1163.90 |
| 2 | 0.45 | 63.51 | 1173.71 |
| 3 | 0.44 | 58.92 | 1165.43 |

Spread of the totals: 9.81 ms. Counts from release to idle, identical in every release of every run: 2 `ShellHost`
pane refreshes, 3 `ModelArea` refreshes (2 on `Changed`, 1 on `SectionChanged`; the assessment's `SectionChanged` is
skipped by `ChangedFollows`), 2 `PlanCanvas.UpdatePlan`, 4 `ElevationView.Update`, 3 `SectionCanvas`, 2 `PlanCanvas` and
4 elevation-overlay renders. Nothing runs after idle: the 1 s tail adds no busy turn, so `Settle` misses no deferred work
on main.

## 3. The cut: not made - the floor needs a forbidden lever
**Skippable by input key** (inputs unchanged within the turn; G3 rule): the second `ModelArea` refresh of the step landing
(2.5-5.6 ms; between `SectionChanged` and the "Checking..." `Notify` only the status slot changed, Inferred from
`ApplySectionStepAsync` and `AssessCurrentSectionAsync`), `Setup.RefreshFromSession` twice of three (1.7 ms, 4.8 MB),
Layers and the activity rail at the assessment landing (0.5-1.8 each), plan and elevation at the assessment landing
(0.6 + about 3.3 of render, mostly in the next turn). Sum: **about 8-14 ms** of a 58-69 ms typical worst turn.
**Not skippable** (their keys change on a step, or G4/M5 needs them at the landing): strip report 5-10, editor bind 7-8,
`SectionCanvas` 8.5-11, Properties 6.5, Browser and Points 2-4, layout 5-7, the mode bar at the landing 3-5.5, and the GC
pause 10-13 ms that runs inside them. That floor is **about 48-60 ms** in one turn.

So the keyed cut leaves about 50-60 ms for the typical first release, over 50 ms, and run 2's 118 ms outlier is far over
(arithmetic over measured parts, Inferred as in R2 section 4: it assumes the other parts do not change). Y's rule needs 3
of 3 consecutive quiet alone runs ≤ 50 ms. Under G1 and Ruling 300 the remaining levers are forbidden to this track: moving
the assessment landing or a pane refresh to a later turn (async deferral, Ruling 292 and G2), a GC or tiering change, or
a budget change. A decision request went to the owner (section 4) and the track stopped there, as the plan requires.

## 4. Decision request and state
- `req-01M9B0FEV345V04R0H192NS636` to `claude-followups3-owner` (deadline 3600 s). Options: **A** keep the line, commit
  this attribution, register the keyed sub-cuts (about 8-14 ms) as a follow-up with the G4 proof shape; **B** an operator
  lever: the assessment landing and its panes in their own turn (async deferral, against Ruling 292); **C** an operator
  ruling on the budget; **D** GC or tiering config (Ruling 300: no until a capture names the cause). Recommendation A.
  Fallback at the deadline: A, provisionally.
- No product or test source changed on this branch; every probe was reverted (`git status` shows only this note).
- `tests/readiness-known-failures.txt` is unchanged: the line stays, the pin in `tools/readiness-ring.sh` stays 1.
- Not run, because no cut was made: the count and fidelity checks, mutants M1-M6, the "after" drain, clearance runs and
  rings, the close gates.
