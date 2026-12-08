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

### Scripts
| script | what it does |
|---|---|
| `uprobe.py <tree>` | after P's `probe.py`: plants the sampler, the regions and the controls in a scratch tree |
| `urun.sh <logdir> <label> <tree> <runs> [stalls]` | probed G runs until `stalls` stalls (default 5) or `runs` runs |
| `uclass.py <log>...` | the class rule over the `PROBE stall` lines, the rate and the Fisher tests |
