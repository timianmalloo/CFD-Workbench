---
id: proof-track-u-stall-wait
title: "Proof - track U: the gesture-frame stall's wait reason"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, performance, desktop, held-drag]
links:
  - { to: coordination-controller-and-stall-followups, rel: implements }
  - { to: proof-track-p-stall-held, rel: relates-to }
  - { to: proof-track-t-free-frame, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track U's evidence (conditions D10-D12): what the UI thread is doing during a 500 ms gesture-frame stall under
  gate-shaped load, sampled by wait state, with a planted control per class. The rules were written here before the first
  run. Logs stay outside git.
---

# Proof - track U

Branch `perf/gesture-stall-wait-reason`, base main `1337c0b6`. One ARM64 Windows laptop (20 logical processors) at
200 %, Release builds, one agent alone on the machine. Logs live in the session scratchpad, folder `track-u/`, outside
git. Ruling 300 asks for the UI thread's wait reason at the stall before any product lever.

## 1. Rules, written before any run

### Elevation (D10)
The shell is **not elevated**: `net session` exits 2. So `wpr` (in-box ETW context switches with stacks) cannot run, and
no elevation is attempted. Classes come from UI-thread wait-state sampling and stopwatch regions alone. A wait reason
names the kernel wait class, not the object waited on and not its stack (Flagged).

### Reproducer
Track P's gate-shaped condition G: the full Desktop harness, `CFD_DESKTOP_SLOTS=10`, beside the Core harness of the same
tree. Track P's `heldab.sh` cannot be run as is: its Core co-load path no longer exists. `urun.sh` is its G branch with
the Core path set to this tree, and it reuses P's `load.py` for the machine load.

### The probe (scratch, never committed)
A scratch worktree of main `1337c0b6`. P's `probe.py` is applied first, unchanged; `uprobe.py` adds to it.
- **Frame and stall.** As P: a frame of `Fanout_EveryGestureFrameFansOutOnce` is one controller entry call plus `Settle`.
  A **stall** is a frame whose wall time is over 250 ms (P's line, so the rates compare).
  Overrun = wall - the median wall of the gesture's other frames.
- **Wait-state sampling.** A sampler thread at `Highest` priority. While a frame's wall passes 250 ms, it reads the UI
  thread's `ProcessThread.ThreadState`, and `WaitReason` when the state is `Wait`, every 5 ms. The UI thread is matched
  by its native thread ID (`GetCurrentThreadId`). Outside a stall the sampler only polls a flag. Samples cover the
  frame's tail after 250 ms, not its first 250 ms.
- **Regions.**
  - lock: the UI thread's time blocked acquiring `AuthoringSession`'s `sync`. Each `lock (sync)` in the scratch copy is a
    timed `Monitor.Enter`, summed per thread. `Monitor.LockContentionCount`'s delta is printed beside it (process-wide).
  - render: the UI thread's time inside `Dispatcher.UIThread.RunJobs()` in `Settle`, where the render pass runs. It also
    holds other posted UI work, so it is named "render or posted work".
  - GC suspension: the `GC.GetTotalPauseDuration()` delta, as P.
- **"Await or continuation" is dropped.** A frame is synchronous; a continuation can only run inside `RunJobs`, which is
  the render region.

### Classes, in this order (D10)
1. **GC** if the GC pause is >= 50 % of the overrun.
2. **lock** if the `sync` acquisition time is >= 50 % of the overrun.
3. **render** if the `RunJobs` time is >= 50 % of the overrun.
4. From the samples (at least 3, else **other (unsampled)**):
   - **ready/starved** if `Ready` and `Standby` samples are >= 50 %;
   - **wait(reason)** if `Wait` samples are >= 50 %, named by the most common reason;
   - **other** otherwise (for example, the thread is `Running`).

The cause named is the class with the most stalls, with each class's share.

### Controls (D11)
One planted stall per class, in the scratch build only, selected by `CFD_U_CONTROL` and run alone
(`CFD_TEST_ONLY=Fanout_EveryGestureFrameFansOutOnce`). Each fires in frame 3 of the first gesture.
| control | planted | expected class |
|---|---|---|
| lock | a background thread holds `sync` for 400 ms across the frame's entry call | lock |
| sleep | the UI thread sleeps 400 ms in the entry call | wait(ExecutionDelay) |
| spin | one spinning thread per logical processor at `AboveNormal` for 400 ms | ready/starved |
| gc | blocking `GC.Collect(2)` repeated until 400 ms have passed | GC |
| render | a 400 ms sleep in `PlanCanvas.Render`, armed from frame 3 until it fires once | render |

A class whose control is not classed correctly cannot be the verdict. A control that makes no stall counts as failed.

### Run cap and rate (D12)
- Probed G runs are repeated until 5 stalls are captured, up to **20 runs**. With fewer than 5 stalls, the verdict is
  **"not classified at main 1337c0b6"**.
- **Rate.** Stalled frames per run, and the share of runs with at least one stall.
- **Fisher.** Two-sided Fisher exact on runs with a stall, against P's 5/10 (probe on) and 2/16 (probe off, pooled
  fan-out FAILs). p < 0.05 means the rate differs; otherwise "not shown to differ". Main has no uninstrumented stall
  signal (Ruling 296 removed the FAIL), so the probe's own effect is judged only against P's numbers.
- **A fix's red.** Either a deterministic reproducer that fails on main, or a rate rule: 20 probed G runs on each tree,
  alternating run by run, and a one-sided Fisher exact test that the fix's share of runs with a stall is lower, p < 0.05.

## 2. Results

### Controls (D11): 5 of 5 classed correctly
Run alone on the scratch build of main `1337c0b6`, 2026-12-08. Each planted stall is frame 3 of the plan-point drag.
| control | wall (ms) | overrun (ms) | regions (share of overrun) | samples (UI thread, past 250 ms) | class | correct |
|---|---|---|---|---|---|---|
| lock | 472.7 | 416.0 | lock 99 %, GC 2 %, RunJobs 6 % | 29: Wait.UserRequest 22, Running 7 | lock | yes |
| sleep | 484.0 | 422.7 | lock 0 %, GC 2 %, RunJobs 7 % | 30: Wait.ExecutionDelay 19, Running 11 | wait(ExecutionDelay) | yes |
| spin | 576.2 | 524.6 | lock 0 %, GC 1 %, RunJobs 3 % | 37: Ready 32, Running 5 | ready/starved | yes (second form) |
| gc | 463.9 | 412.3 | GC 100 % | 7: Running 7 | GC | yes |
| render | 468.6 | 413.4 | RunJobs 106 %, entry call 31.4 ms | 28: Wait.ExecutionDelay 26, Running 2 | render | yes |

- **The spin control needed a second form.** As written (one thread per processor at `AboveNormal`, 400 ms) it made no
  stall: the gesture's frame median rose from about 55 to 110.9 ms and its worst frame was 232.7 ms. The UI thread kept
  getting a core, which fits Windows' priority boosts for a GUI thread (Inferred). At `Highest` for 600 ms it stalled
  and was classed ready/starved. `uprobe.py` carries the second form.
- **A lock wait samples as `Wait.UserRequest`.** So a `UserRequest` stall outside the `sync` region is a blocking
  wait on some other object: another lock, an event, or a driver or GPU sync. Sampling cannot say which (Flagged).
- The GC control's thread runs the collection itself, so it samples as `Running`; the GC region classes it first.

### Capture (D10, D12): wait(ExecutionDelay), 5 of 5
The probed build ran 17 G runs and stopped at the fifth stall. Load was 79.0-82.8 % in every run.
| run | gesture, frame | wall (ms) | entry call (ms) | overrun (ms) | GC / lock / RunJobs share | gen 0/1/2 | samples past 250 ms | class |
|---|---|---|---|---|---|---|---|---|
| 2 | keyboard nudge, 3 | 342.0 | 311.2 | 309.1 | 4 / 0 / 10 % | +4/+1/+0 | 10: ExecutionDelay 9, Running 1 | wait(ExecutionDelay) |
| 6 | keyboard nudge, 1 | 310.4 | 280.3 | 275.4 | 3 / 0 / 11 % | +3/+1/+0 | 6: ExecutionDelay 5, Running 1 | wait(ExecutionDelay) |
| 10 | keyboard nudge, 4 | 362.8 | 332.6 | 329.6 | 3 / 0 / 9 % | +4/+1/+0 | 13: ExecutionDelay 10, Running 3 | wait(ExecutionDelay) |
| 11 | keyboard nudge, 1 | 337.3 | 306.4 | 305.3 | 3 / 0 / 10 % | +4/+1/+0 | 10: ExecutionDelay 9, Running 1 | wait(ExecutionDelay) |
| 17 | keyboard nudge, 4 | 345.3 | 314.4 | 313.7 | 3 / 0 / 10 % | +3/+1/+0 | 9: ExecutionDelay 8, Running 1 | wait(ExecutionDelay) |

- **Verdict by the rule: wait(ExecutionDelay), 5/5 (100 %).** GC 0/5, lock 0/5, render 0/5, ready/starved 0/5.
  - `ExecutionDelay` is the kernel's delay-execution wait: the UI thread is inside a `Sleep`/`SleepEx` call. The sleep
    control gives the same class; the lock, spin and render controls do not.
  - `AuthoringSession`'s `sync` was never contended in a stalled frame: 0.0 ms and a contention delta of 0.
  - Every stall is inside the controller entry call (`Nudge`, which ends in `FlushGestureFrame`), as in track P.
- **Not our own lock or continuation, so there is no fix.** Nothing under `src/` sleeps or spins: no `Thread.Sleep`,
  `SpinWait`, `SpinUntil`, `SpinLock`, `Thread.Yield` or `.Wait(` (searched on main `1337c0b6`). The sleeper is in the
  runtime or a dependency on the `Nudge` path (Inferred). Sampling cannot name it.
- **Not a GC suspension (Inferred).** The GC pause is 3-4 % of the overrun. The sampler, itself a managed thread that
  returns from a P/Invoke on every sample, kept sampling every 7-8 ms through each stall. A pending suspension would
  have stopped it.
- **Changes since track P.** P's stalls were 467-514 ms overrun, 4 of 5 in the twist-lane drag. Here they are
  275-330 ms, all in the keyboard nudge. The memo (S) and S2 changed this path; the class is new evidence, not a
  comparison.
- **Levers.** No product lever is indicated: not priority (the thread is not starved), not GC mode (3-4 %). The next
  measurement is the one sampling cannot make: an elevated `wpr` context-switch capture with stacks, to name the code
  that calls `Sleep` on the UI thread during `Nudge`. It needs administrator rights (an operator action).

### Stall rate
- With the probe: 5 stalled frames in 17 runs; 5 runs had one each (29 %).
- Against P's 5/10 with its probe: two-sided Fisher p = 0.415. Against P's 2/16 without: p = 0.398. The rate is
  **not shown to differ** from either; there is no large drop.
- Main has no uninstrumented signal (Ruling 296), so the probe's own effect is not measured here.

### Other failures seen in the 17 G runs (not this track's scope)
- `Planform_MemoEqualsFreshBuild_ByContent` failed once (run 6): "add station (in broadcast): memo 1119F2726486 !=
  fresh BC8BE788EB8B". The scratch probe changes only how `sync` is entered, not what it guards; a memo that differs
  from a fresh build under load is in Ruling 303's area (Flagged).
- `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` failed once (run 7): "positive control: a free drag frame changed
  no value".

### Scripts
| script | what it does |
|---|---|
| `usetup.sh <logdir> <commit>` | the scratch worktree with P's and U's probes planted, built Release, and this tree's Core harness |
| `uprobe.py <tree>` | after P's `probe.py`: plants the sampler, the regions and the controls in a scratch tree |
| `ucontrol.sh <logdir> <tree> <control>...` | each control alone, in the probed fan-out check only |
| `urun.sh <logdir> <label> <tree> <runs> [stalls]` | probed G runs until `stalls` stalls (default 5) or `runs` runs |
| `uclass.py <log>...` | the class rule over the `PROBE stall` lines, the rate and the Fisher tests |
