---
id: proof-track-m-panes
title: "Proof - track M: moving-drag pane refresh"
type: proof-pack
status: draft
owner: "@claude-followups-owner"
tags: [proof, performance, desktop, held-drag]
links:
  - { to: coordination-held-drag-followups, rel: implements }
review-by: "2026-12-21"
summary: >-
  Track M's evidence: the free-frame attribution re-taken on main after track K, the pane-refresh count check (red on
  main, green per change), the byte-identical capture against main, before and after numbers from quiet --perf-ceilings
  runs, three full gates with the recomputed ceilings, and three readiness rings. Logs stay outside git (see Logs).
---

# Proof - track M

Branch `perf/moving-drag-panes`, base main `43b446e8`. One ARM64 Windows laptop at 200 %, Release builds, one agent alone
on the machine. Panes and estimates stay synchronous (Ruling 292): no change defers or coalesces work across frames.

## Scripts
| script | what it reproduces |
|---|---|
| `measure.sh <tree> <out> [n]` | the count check with the byte capture (`CFD_PANE_CAPTURE`), then n quiet `--perf-ceilings` runs |
| `compare.py <capture A> <capture B>` | the byte comparison; masks only the one wall-clock text (`display points in N ms`) and counts it |

The attribution used track I's probe (`FrameProbe`, Avalonia meters, per-handler timing), adapted to main and never
committed. Its PlanCanvas sub-timers no longer applied and were dropped; the pointer move is timed whole.

## 1. Attribution on main (43b446e8 + the test commit), free frames, means of 3 probe runs (ms)
| part | cost |
|---|---|
| Pointer move | 3.4 |
| Hold search (session gesture update) | 3.1 |
| Estimates (`WingEstimates.From`, Core) | 14.8 |
| Crossing | 1.1 |
| Notify: ShellHost / ModelArea / PlanCanvas / Elevation | 15.3 / 11.2 / 4.9 / 0.9 |
| Surface landing | 1.0 |
| UI-thread render pass | 16.0 |
| Layout (Avalonia meters) | 0.7 |
| **Sum of parts** | **72.4** against the update phase **75.5** (-4.1 %) |
| Plan bitmap (outside the update phase) | 8.2 |

Inside ShellHost (one deep run): Properties.Bind 6.4, Browser 3.7, Points 2.9, status strip 1.1, activity rail 0.8,
Layers 0.7. Inside ModelArea: `Setup.RefreshFromSession` **9.3**, the rest under 0.6 each. The probe runs read free p95
123.5 / 127.5 / 124.7 ms. Track I's render pass (28.4 ms) is now 16.0 after track J's draw-once change.

## 2. The count check (commit 3af2a165, red on main)
`T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` drives a free LE point drag in `MainWindow`, frame for frame as the
ceiling check (move, dispatcher jobs, gesture flush, one layout pass), 16 steps over 10 mm, 11 of them free drag frames.
It records every local-value Avalonia property change per frame; a key whose value at the frame's end equals its value
at the start (an equal new geometry or list included) is an unchanged-value write. It also counts the session events
each free frame records. Red on main:

```
FAIL T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged InvalidOperationException: 77 unchanged-value writes in 11 free
frames: PropertiesPane/Path#IdentityGlyphPath.Data x11; PropertiesPane/Path#GroupChevron_hdl.Data x11;
PropertiesPane/TextBlock#Note_hdl_0.IsVisible x11; PropertiesPane/Path#GroupChevron_tip.Data x11;
PropertiesPane/Path#MessageIcon_tip_le_corner.Data x11; PropertiesPane/Path#MessageIcon_tip_te_corner.Data x11;
PropertiesPane/TextBlock#Note_wing_0.IsVisible x9; StatusStrip/Path#StatusKindIcon.Data x1;
PropertiesPane/ScrollViewer#WingScroll.ScrollBarMaximum x1 | 33 Setup session reads in 11 free frames, expected 0
```

Session events per free frame on main: 32 (12 `document.snapshot`, 6 `read-runs`, 3 `read-experiments`, 2
`read-notebook-session`, and one each of `envelope`, `read-setup`, `recipe-status`, `revision-of`, `read-cfd-ledger`,
plus the gesture's own `update`, `inspect-draft`, parse and canonicalize).

## 3. Changes, each with its count, byte comparison and numbers
Quiet `--perf-ceilings` runs, free and held p95 (ms):

| commit | change | count | byte-identical | free p95 (3 runs) | held p95 (3 runs) |
|---|---|---|---|---|---|
| main + test (3af2a165) | - | 77 writes, 33 Setup reads | main vs main: 0 of 4015 lines | 123.86 / 124.12 / 119.43 | 17.32 / 16.08 / 16.11 |
| 926d877a | ModelArea skips `Setup.RefreshFromSession` while `Dragging` | Setup reads 33 -> 0; the release still reads (control) | 0 differing lines | 115.86 / 108.78 / 123.15 | 14.73 / 15.11 / 13.18 |
| 46c22290 | Properties pane: one parsed geometry per path; each note written once | writes 77 -> 1 (status strip); every frame changes >= 3 values (control); PASS | 0 differing lines | 125.08 / 110.75 / 114.78 | 16.59 / 15.42 / 15.75 |

The capture is every text in the window (visible or not, tree order) after each of the 16 frames, right after the
release and at idle, with no extra settle, plus every estimate double as its 64-bit pattern (162 lines). Only the slice
status timing (`display points in N ms`, 11 lines) is masked; it differed between two runs of main.

The first change gained about 6.6 ms free p95 (mean of 3) and 8 ms free median. The second gained nothing measurable,
so optimisation stopped there (rule: stop at a change under 3 ms p95 free).

## 4. Gates, ceilings and A7
Three full gates (`bash tools/run-tests.sh`) on 46c22290, alone on the machine, each `Desktop-harness.log` copied out at once:

| gate | wall | result | free p95 | held p95 |
|---|---|---|---|---|
| 1 | 452 s | TESTS-RED: `Fanout_EveryGestureFrameFansOutOnce` | 122.49 | 17.80 |
| 2 | 457 s | TESTS-RED: `Fanout_EveryGestureFrameFansOutOnce` | 125.89 | 19.11 |
| 3 | 448 s | TESTS-GREEN | 122.86 | 19.03 |

Both reds are the same line: `Per gesture frame: elevation lane (twist) 2/2/0/2 (limit 1/1/0/1)`. Rerun alone, 3 times each, with src at main 43b446e8, at 926d877a and at HEAD: 9 of 9 PASS, every run `1/1/0/1` (`fanout.out`). It fails only inside the loaded gate; the mechanism is not established (assume: the controller's 250 ms surface-behind timer Notify lands inside a slow frame; confirm by rerunning the gate on main 3 times; if main passes all 3, it is this branch's). It was not rerun under gate load on main, so it is **not** called a flake or a regression here.

**Ceilings** (worst gate p95 + 20 %, lowered only): free 125.89 x 1.2 = 151.07, so 161.6 -> **151.1 ms**. Held 19.11 x 1.2 = 22.93 is above 20.9, so the held ceiling stays **20.9 ms**. The lowered constant was not re-run in a gate.

**A7: not met.** Held p95 is above 16.7 ms in all 3 gates (17.80, 19.11, 19.03) and free p95 is 122-126 ms. The free frame's floor is what section 1 names: estimates about 15 ms (Core), ShellHost about 15 ms, the plan about 5 ms, the UI-thread render pass about 16 ms and the plan bitmap about 8 ms.

## 5. Readiness rings
Three `--readiness` rings on 46c22290, alone on the machine, before the gates:

| ring | secs | PASS | FAIL | SKIP | READINESS-MISS |
|---|---|---|---|---|---|
| 1 | 134 | 103 | 0 | 0 | 2: `Readiness_OrbitFrameP95Under33Ms` (35.01 ms), `SectionReleaseFreeze` |
| 2 | 136 | 102 | 0 | 0 | 3: `Readiness_WindowRenderPlan3d_Under33Ms` (34.78 ms), `Readiness_OrbitFrameP95Under33Ms` (50.28 ms), `SectionReleaseFreeze` |
| 3 | 135 | 103 | 0 | 0 | 2: `Readiness_OrbitFrameP95Under33Ms` (50.70 ms), `SectionReleaseFreeze` |

Rings 1 and 3 match K's end state by name. Ring 2 adds one MISS, `Readiness_WindowRenderPlan3d_Under33Ms` at 34.78 against 33 ms (a MISS, not a FAIL; 1 of 3). It was not rerun on both trees within the budget, so it is open, not called a regression.

## 6. Track M2 (2026-12-07): the fan-out red, the geometry cache, a readiness rerun
- **The fan-out red was already on main, at the same rate as on the branch.** `Fanout_EveryGestureFrameFansOutOnce` failed in 2 of the 3 gates in section 4.
  - **Mechanism, found with a probe that was not committed:** one frame stalls for 500–540 ms under load. The 250 ms surface-behind timer (`WorkbenchController.IssueSurface`) then posts `Notify`, so the frame has a second pane broadcast.
  - **Gate-shaped reproducer:** the full Desktop harness on 10 slots beside the Core harness, alternating trees. Main `43b446e8` was red 1/5 and the branch `46c22290` was red 1/5. Both reds were `keyboard nudge 2/2/0/2`.
  - **Loop-only load:** with 10 busy loops instead of the harness, both trees were 0/8, because no frame passed 250 ms.
  - Register: TIMER-BROADCAST-INSIDE-A-GESTURE-FRAME.
- **Deterministic red.** `Fanout_AGestureFrameSlowerThanTheSurfaceTimerFansOutOnce` uses a manual clock and a held build, and advances one twist-lane frame past 250 ms.
  - Red 3/3 on main and 3/3 on the branch: `2 Notify, 2 pane refreshes (limit 1/1)`.
  - With the proposed fix it is green 3/3. During a gesture the timer raises `SurfaceChanged` instead. `--rounded-tips` gave 31 PASS and `--controller-shell` 162 PASS.
  - The fix waits for the owner's ruling (req-01M997J1A427GRAGKN45NKXXTA), so neither the fix nor the check is committed.
- **The parsed-geometry cache (46c22290) stays.** Without it, the count check is red: 55 unchanged writes in 11 free frames. These are five `Path.Data` rewrites a frame, each an equal-bounds geometry parsed again.
- **`Readiness_WindowRenderPlan3d_Under33Ms`, alone, 3 runs a tree, alternating** (budget 33 ms):

| tree | median of each run (ms) |
|---|---|
| branch | 26.94, 27.67, 27.78 |
| main | 27.61, 30.80, 35.68 (one READINESS-MISS) |

  The ring-2 miss (34.78 ms) is not a branch regression.
- **Logs:** the session scratchpad, folder `track-m2/` (`f-*`, `red-*`, `rg-*`, `wrp-*`, `nocache.log`), outside git.

## Logs
Outside git, in the session scratch folder `track-m/`: `probe/main-{1,2,3}.log` and `probe/deep-1.log` (attribution),
`one/red*.log`, `one/c1.log`, `one/c2green.log` (count check), `cap-main-{1,2}.txt`, `cap-c1.txt`, `cap-c2.txt` (captures),
`perf/{before,c1,c2}-{1,2,3}.log`, and `close/ring-{1,2,3}.log`, `close/gate-{1,2,3}.log` with each gate's
`close/gate-{1,2,3}-Desktop-harness.log`.

## Remaining
- **Estimates, 14.8 ms a free frame.** `WingEstimates.From` (Core) parses the draft bytes and builds the effective planform
  on each frame. A cheaper bit-identical path needs a Core seam; not started.
- **Accepted-state reads on each drag frame.** 11 `document.snapshot` and 10 other session reads a free frame remain
  (Analysis view, run state, sweeps freshness, notebook, `AcceptedSource`, `HasRecovery`). Each is small; together they
  are part of ShellHost's 15 ms.
- **The status strip** (`Shell/StatusStrip.axaml.cs`) re-parses its kind icon on a report: 1 unchanged write in 11 frames,
  outside track M's files.
- **The UI-thread render pass, 16 ms**, did not move measurably with 7 fewer path writes a frame.
