---
id: proof-track-p-stall-held
title: "Proof - track P: the held-frame rise and the 500 ms gesture-frame stall"
type: proof-pack
status: draft
owner: "@claude-followups2-owner"
tags: [proof, performance, desktop, held-drag]
links:
  - { to: coordination-readiness-and-frame-followups, rel: implements }
  - { to: proof-track-m-panes, rel: relates-to }
review-by: "2026-12-21"
summary: >-
  Track P's evidence: whether track M raised the held-drag frame (TA C7), and what the 500 ms gesture-frame stall under
  gate-shaped load is (TA C6). Both decision rules were written here before the first run. Logs stay outside git.
---

# Proof - track P

Branch `perf/frame-stall-held-rise`, base main `6095782e`. One ARM64 Windows laptop (20 logical processors) at 200 %,
Release builds, one agent alone on the machine. Logs live in the session scratchpad, folder `track-p/`, outside git.

## 1. Rules, written before any run

### C7 - the held-frame rise
- **Trees.** B = main `43b446e8` (before track M). A = main `3e4c21e7` (track M's join). Each is a detached worktree,
  built Release. Between them the only `src/` change is track M: `926d877a`, `46c22290`, `2484d9e7`.
- **Unit.** One run gives one held p95 and one free p95, read from its `MEASURE plan held-drag frame ms` line.
- **Conditions.**
  - Q (quiet): `--perf-ceilings` alone, nothing else running.
  - G (gate-shaped): the full Desktop harness with `CFD_DESKTOP_SLOTS=10` (half the processors, as `run-tests.sh`) beside
    the Core harness, the shape of track M2's `full.sh`.
  - The load of each run is recorded as the machine's busy CPU share over the run, from two Windows `GetSystemTimes`
    snapshots (`load.py`), and reported beside its numbers.
- **Order.** B and A alternate, run by run, n = 6 per tree per condition.
- **The trees separate in a condition** only when both hold:
  1. the exact one-sided Mann-Whitney test that A's held p95 values are larger than B's gives p ≤ 0.025;
  2. the median of A's held p95 values exceeds the median of B's by ≥ 1.0 ms.
- **Load guard.** In G, if the mean load of A's runs and B's runs differs by more than 5 percentage points, the condition
  is reported as load-confounded and not judged.
- **If either condition separates,** each track M commit is reverted alone on a scratch copy of main `6095782e`. Copy and
  main alternate, n = 6 each, in the condition that separated. A commit is implicated only when both hold:
  - the copy is below main by the same rule (p ≤ 0.025 and ≥ 1.0 ms);
  - the copy does not separate from B in either direction.

  An implicated commit is fixed red first. The ceiling is never raised.
- **If neither condition separates,** the verdict is "nothing separates the trees", given with the numbers, and nothing
  is reverted.

### C6 - the stall
- **Probe.** A scratch build of main `6095782e`, never committed. The probe sits in the frame helper of
  `Fanout_EveryGestureFrameFansOutOnce`, the check where track M2 saw the stall. A frame there is one controller entry
  call plus `Settle`, all synchronous on the UI thread. For each frame the probe records:
  - wall time;
  - the `GC.GetTotalPauseDuration()` delta, and the gen-0/1/2 count deltas;
  - UI-thread CPU time (`GetThreadTimes`, kernel + user);
  - `ThreadPool.PendingWorkItemCount` and `ThreadPool.ThreadCount`, at the start and the end;
  - the Avalonia dispatcher queue depth, at the start and the end.

  It prints a `PROBE stall` line for each frame over 250 ms.
- **Overrun.** For a stalled frame, overrun = wall − the median wall of the other frames of the same gesture in that run.
  Excess CPU = the frame's UI-thread CPU − the median CPU of those other frames.
- **Classification of a stall,** in this order:
  1. **GC** if the GC pause is ≥ 50 % of the overrun;
  2. **our own work** if the excess UI-thread CPU is ≥ 50 % of the overrun;
  3. **the scheduler** otherwise. The thread was runnable or blocked, but it was not running our code.
- **Capture.** Instrumented G runs are repeated until 5 stalls are captured, up to 20 runs. With fewer than 5 stalls,
  the verdict is "not classified". The cause named is the class with the most stalls, given with each class's share.
- **Stall rate.**
  - With instrumentation: stalled frames per instrumented run, and the share of runs with at least one.
  - Without instrumentation: B's fan-out FAIL rate in its uninstrumented G runs. On B, a fan-out frame over 250 ms lets
    the surface timer post a second `Notify`, which fails the check. Ruling 296 removed that symptom on main, so main has
    no uninstrumented signal. Track M2's 10 runs (2 FAILs) are pooled with mine and labelled separately.
- **Levers.** If the cause is our own work, it is fixed red first. If it is GC or the scheduler, the measured share and
  the levers are reported. A lever that changes the product (GC mode, server GC, priorities) is a decision request to
  `claude-followups2-owner`, not applied.

## 2. Results
