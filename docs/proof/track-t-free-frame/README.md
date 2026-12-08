---
id: proof-track-t-free-frame
title: "Proof - track T: free-frame pane redraw"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, performance, desktop, controller]
links:
  - { to: coordination-controller-and-stall-followups, rel: implements }
  - { to: proof-track-s-planform-broadcast, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track T's evidence: the D9 attribution and stop rules written before any timing run, the per-subscriber and per-pane
  attribution of the free drag frame, each cut red first with its restore mutant, and the p95 numbers.
---

# Proof - track T: free-frame pane redraw

Track T of `docs/coordination/controller-and-stall-followups.md` (condition D9). Branch `perf/free-frame-pane-redraw`,
from main `875e72d3`. ARM64 laptop, Release, alone on the machine.

## 1. Rules (written before any timing run)

### 1.1 D9 attribution rule
- **Frames.** The free frames of `T_TC_Perf_PlanHeldDragFrameMeasured` (warm drag only; the warm-up drag is not sampled),
  pooled over separate harness processes until there are **at least 150** free frames.
- **Probe.** Uncommitted. Stopwatch regions and `GC.GetAllocatedBytesForCurrentThread` deltas, on only when
  `CFD_FRAME_PROBE=1`. Per frame: the check's own split of the update (pointer move and its jobs, the gesture flush, the
  posted jobs, the layout pass), the render, the allocated bytes, and the gen0 and gen2 collection counts. Inside the flush:
  the session update, the estimates, the crossing, the surface request, and each `Changed` subscriber by name. Inside
  `ShellHost`'s subscriber: each pane.
- **Probe effect.** The same number of processes runs with the probe off. The update medians (on and off) must be within
  5 % of each other, or the attribution is **void** and is not used.
- **Sum rule.** The measured parts inside the flush (session update, estimates, crossing, surface request, subscribers)
  must sum within 10 % of the measured flush, and the panes within 10 % of the `ShellHost` subscriber. A level that misses
  is reported as "not attributed", not rounded.

### 1.2 Stop rule (track M's, with D9)
- **Statistic.** Three quiet `--perf-ceilings` runs before and three after each change; per class (held, free) the median
  of the three per-run p95s, computed by S's `docs/proof/track-s-planform-broadcast/p95.py`.
- **A lever is kept as a gain** only when the before-median minus the after-median is **over 3 ms and over the spread**
  (max - min) of the three before runs. Otherwise it is "no change shown", the lever stops, and the next part is taken
  only if the budget allows.
- **Quiet** follows Ruling 298 (load below 3.0); a loud run is recorded and does not count.
- **C9.** No check's timed region, sample count, percentile or warm-up changes in a committed diff.

### 1.3 Cut rule
Each cut is red first by a count (rebuilds, re-renders or allocations per frame) that fails on main, is synchronous
(Ruling 292), keeps the pane captures byte-identical with main at a mid-drag frame and after release, and has a mutant
that restores the removed redraw, killed.

## 2. T-0a: the posted `Notify` after a section drag's Escape (commit `360663d4`)
- **Check:** `Fanout_ALandingDeferredByASectionDragShowsAfterItsEscape` (`GestureFanoutTests.cs`, `--rounded-tips`). A
  commit, then an undo whose accepted sampling the `AcceptedSamplingHold` seam holds; the section is entered (its η was set
  first by entering and leaving it, because a sampling lands only at the η it started at); a section drag begins; the hold
  is released inside the drag (0 `Notify`: the landing is deferred); Escape ends the drag. The check asserts exactly one
  `Notify` after the Escape.
- **Mutant** (the post in the `Gesture` setter replaced by `{ }`, `WorkbenchController.cs:1740`): killed -
  `FAIL ... a landing deferred by a section drag raised 0 Notify after its Escape, expected 1`. Reverted.
- First attempt (recorded): without the η step, the landing never came (`timed out waiting for the held sampling's
  landing`), because section entry sets `interiorEta` (`:2360`) and the landing returns on an η mismatch.

## 3. T-0b: one surface counted during held frames
Recorded in the register as **HELD-FRAME-BASELINE-BEFORE-AN-IN-FLIGHT-BUILD** (Open, timing-exposed). The counted
`view.surface` event is a build *completion* (`RecordSurface`, `WorkbenchController.cs:2214`, from `CompleteSurface :2201`
or a replaced request `:2136`), not a held frame's draw: held frames after the first return before the broadcast (`:3454`,
Ruling 290). The baseline (`TipCornerDesktopTests.cs:1160`) is read while a build requested at or before the first held
frame can still be running, so its landing under load counts. Not the surface-behind timer: during a gesture it raises
`SurfaceChanged` and records no `view.surface` (`:2147-2151`, Ruling 296). Mechanism **Inferred** from the code; no
deterministic reproducer was built (it needs `GatedSurfaces` in the shared `WithShell` fixture), so no fix.

## 4. Attribution (D9)
**Validity:** 6 interleaved process pairs at `e0b75967`'s code, probe off then on; 180 warm free frames each side.
Update median **on 45.00 / off 44.42 ms (+1.3 %) - valid.** (A later 3-pair run for the pointer and GC-pause split gave
-7.9 % and is **void** for timing; only its pointer and GC-pause columns are quoted, as counts of where time goes, and its
region means agree with the valid run within 0.8 ms.)

Free frame, means per frame over 180 frames (probe on, valid run):

| part | ms | allocated | note |
|---|---|---|---|
| **update** (the check's timed region before render) | **51.00** (median 44.96) | 51.6 MB | 6.3 gen0 and 0.14 gen2 GCs a frame |
| - gesture flush (`frame.flush`, 3-pair run) | 31.95 | 34.8 MB | posted at Normal priority, runs inside the check's first `RunJobs` |
|   - estimates (`WingEstimates.From`, Core) | 12.03 | 20.5 MB | largest part and largest allocator |
|   - `ShellHost.OnControllerChanged` | 7.98 | 5.8 MB | panes below |
|     - Points | 2.36 | 1.3 MB | |
|     - Browser | 2.05 | 2.4 MB | |
|     - Layers | 1.29 | 1.0 MB | |
|     - ActivityRail | 1.12 | 1.0 MB | |
|     - Properties | 1.10 | 0.1 MB | |
|     - status strip, tabs, dock, analysis panel, setup units, status report | 0.03 | - | |
|   - session gesture update (Core) | 6.19 | 3.0 MB | |
|   - `ModelArea.OnControllerChanged` | 3.11 | 3.0 MB | |
|   - crossing (`EdgeHullCrossing`) | 1.61 | 1.3 MB | |
|   - `PlanCanvas.UpdatePlan`, menu sync, `ElevationView`, `MainWindow`, surface request | 0.42 | 0.4 MB | |
| - pointer move (synchronous handler) | 1.13 (median 0.14) | | 3-pair run |
| - rest of the dispatcher jobs (layout and render passes queued by the frame) | about 18 | about 17 MB | **not attributed by part** (Avalonia's own passes; no region inside them) |
| render (the check's `RenderTargetBitmap`) | 1.59 | | |
| GC pause (`GC.GetTotalPauseDuration`) | 7.25 (median 7.30) | | spread across the parts above, not additive |

**Sum rule:** flush parts 31.25 vs the flush 31.95 ms (-2.2 %, within 10 %); panes 7.95 vs the `ShellHost` subscriber
7.98 ms (-0.4 %). The rest of the update (about 18 ms) is measured only as a remainder, so it is reported as not
attributed.

## 5. Cut: none taken (stop rule)
- The dominant attributed part is the estimates (Core, 12.0 ms and 40 % of the frame's bytes); the largest part overall is
  the unattributed layout/render remainder. Neither is in track T's owned files: a Core edit needs a seam.
- The largest Desktop-owned part is the `ShellHost` subscriber (8.0 ms in total). Its largest single pane is 2.4 ms
  (Points), so **every single-pane lever is at or under 3 ms** and cannot clear the stop rule, whose spread floor is S's
  before spread of free p95, 11.23 ms. A combined Browser + Layers + ActivityRail lever (about 4.4 ms) would skip refreshes
  on unchanged accepted inputs during a drag, which moves a background landing's rail update to release; that is a
  refresh-timing decision (Rulings 292, 303), not this track's.
- **Decision request** `req-01M9ABB10BFSN568E2GVH3FV3T` to `claude-followups3-owner`: option A (a Core seam to cut the
  estimate's allocation), B (no change), C (the combined pane lever under a timing ruling); recommendation A; fallback B,
  provisional.
- So no restore mutant and no capture comparison arise: the product code is unchanged from main `875e72d3`.

## 6. Numbers (branch at `e0b75967`'s code = main `875e72d3` product code plus T-0a's check)
- **3 quiet `--perf-ceilings` runs** (S's `alone.sh`): held p95 8.25 / 7.47 / 8.58 (median 8.25, spread 1.11); free p95
  96.07 / 96.83 / 85.16 ms (median 96.07, spread 11.67). Against S2's after-runs (held median 6.95, free 102.75): no cut
  was made, so no gain is claimed; the free spread (11.67 ms) again exceeds any single-pane lever.
- **3 full gates** (`bash tools/run-tests.sh`): gate 1 **TESTS-RED** 424 s - Desktop 1056 PASS, 2 FAIL
  (`T_TC_09_PaneRefusalUseMaxAndRoundTipReadOnly`: `tip:le-corner must be read-only 'Set by Round tip' under Round tip`,
  and its suite line); gates 2 and 3 **TESTS-GREEN** 417 s and 423 s. The T_TC_09 failure ran before T-0a's check in the
  same process (harness log lines 2001 vs 2061) and the product code is main's, so it is a main-side intermittent
  failure, 1 of 3, recorded as open and not acted on (not in scope).
- **Gate p95 (held / free):** 5.36 / 95.40, 5.60 / 96.15, 5.82 / 94.62 ms. **Ceilings, first proposal** (superseded by Ruling 304, below):
  held 5.82 x 1.2 = 6.98, so **7.0 ms** (was 20.9); free 96.15 x 1.2 = 115.38, so **115.4 ms** (was 142.8). The lowered
  constants were not re-run in a gate.
- **A7:** not met. Held p95 is under 16.7 ms in all 3 gates; free is not (94.6-96.2 ms).
- **Readiness ring** (`bash tools/readiness-ring.sh`): exit 0, `READINESS-COUNTS pass=104 fail=0 miss=0 skip=0`;
  `LISTED-STALE Readiness_SectionReleaseFreeze_Under50Ms passed`, and the line stays listed (Ruling 303).
- **Keep-green:** `GestureFanoutTests` passed in gates 2 and 3 (8 checks with T-0a's). The SETTLE scan runs inside
  `check-docs` and is green at the closing commit.

## 7. Scripts
The probe and its aggregator are uncommitted (D9); their shape is section 1.1. `p95.py` and `alone.sh` are track S's,
beside `docs/proof/track-s-planform-broadcast/README.md`.

## 8. Ruling 304 (owner, 2026-12-08): the ceilings and the Core lever
- **Ceilings replaced.** The section 6 proposal (held 7.0, free 115.4 ms, from 3 gates) would fail on noise: tonight's
  recorded runs at the head reached held p95 11.82 ms and free 115.10 ms (main's code, probe off). The ceilings are the
  worst p95 over every recorded run + 20 %: **held 14.2 ms, free 138.1 ms**, set in `T_TC_Perf_PlanHeldDragFrameMeasured`
  and in the A7 note.
- **Decision request `req-01M9ABB10BFSN568E2GVH3FV3T` ruled:** no cut in track T; the estimates' allocation cut goes to
  the next plan.
- **T_TC_09.** `T_TC_09_PaneRefusalUseMaxAndRoundTipReadOnly` failed in gate 1 (`tip:le-corner must be read-only 'Set
  by Round tip' under Round tip`): 1 failure in 88 harness logs tonight, a flake on main's code. It is open and was not
  acted on.
- **One `--perf-ceilings` run with the new constants** (Release, alone on the machine): quoted in the track report. The
  join runs the full gate.
