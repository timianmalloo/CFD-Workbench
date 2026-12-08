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

### C7 - the held rise: nothing separates the trees
B and A alternated run by run, 6 runs each per condition, 2026-12-07. Load is the machine's busy CPU share over the run.

| condition | tree | held p95 per run (ms) | median | free p95 median | load per run (%) |
|---|---|---|---|---|---|
| Q | B `43b446e8` | 14.48, 14.75, 14.80, 15.65, 14.65, 15.83 | 14.78 | 126.99 | 10.1, 10.7, 12.0, 11.7, 11.4, 11.1 |
| Q | A `3e4c21e7` | 15.19, 14.47, 16.32, 17.46, 14.80, 15.14 | 15.16 | 114.26 | 10.8, 11.7, 10.9, 11.1, 11.1, 11.1 |
| G | B `43b446e8` | 17.71, 18.45, 16.68, 16.34, 17.51, 17.34 | 17.43 | 131.02 | 75.3, 76.2, 74.8, 75.1, 75.7, 74.6 |
| G | A `3e4c21e7` | 17.86, 17.68, 16.41, 18.10, 18.77, 18.82 | 17.98 | 129.26 | 76.4, 75.1, 75.4, 75.5, 76.1, 75.6 |

- **Q:** U = 23.5, exact one-sided p = 0.208, median difference +0.39 ms. Does not separate.
- **G:** U = 27, exact one-sided p = 0.090, median difference +0.55 ms, load difference +0.4 points. Does not separate.
- **Verdict.** Track M does not raise the held frame by the rule. Neither condition passes either test: p > 0.025, and the
  median gap is under 1.0 ms. No commit was reverted, and nothing was fixed.
- **The held-frame split is unchanged.** A held frame's median update is 7.4–8.6 ms and its median render 5.3–6.2 ms, on
  both trees and in both conditions.
- **The free frame is faster after M.** In Q the free p95 median is −12.7 ms, as track M measured.
- **Gate load explains most of the "rise".** The same tree moves +2.7 ms (B) and +2.8 ms (A) at the median between Q and
  G. Across the 12 G runs, held p95 spans 16.34–18.82 ms. M's join reading of 20.72 ms is above every G run here, so it
  is a tail of the gate's load, not of M's code (Inferred: one reading, and its load was not recorded).
- **The ceiling stays at 20.9 ms.** G's worst run is 18.82 ms, 2.1 ms of headroom. A gate red on the held ceiling still
  needs its load read first.

### C6 - the stall: the scheduler class, 5 of 5
The probed build ran 10 G runs, stopping at the fifth stall. The load was 75.2–76.1 % in every run.

| run | gesture, frame | wall (ms) | entry call (ms) | overrun (ms) | GC pause (share) | gen 0/1/2 | excess UI CPU (share) | class |
|---|---|---|---|---|---|---|---|---|
| 1 | twist lane, 6 | 501.1 | 490.6 | 467.3 | 43.2 (9 %) | +7/+1/+0 | 15.7 (3 %) | scheduler |
| 2 | keyboard nudge, 6 | 521.4 | 509.7 | 475.3 | 47.4 (10 %) | +9/+1/+0 | 31.3 (7 %) | scheduler |
| 4 | twist lane, 6 | 522.7 | 353.0 | 488.6 | 48.7 (10 %) | +8/+2/+1 | 15.7 (3 %) | scheduler |
| 8 | twist lane, 5 | 552.9 | 468.1 | 513.8 | 49.6 (10 %) | +6/+1/+0 | −15.7 (−3 %) | scheduler |
| 10 | twist lane, 4 | 531.9 | 469.6 | 497.7 | 48.7 (10 %) | +6/+1/+0 | 31.3 (6 %) | scheduler |

- **Verdict by the rule: the scheduler, 5/5 (100 %).** GC: 0/5. Our own work: 0/5.
  - The GC pause is 9–10 % of the overrun.
  - The UI thread's excess CPU is −3 to 7 %.
  - The thread-pool queue was 0 at the start and end of every stalled frame. The dispatcher queue depth was 2 at both
    ends.
  - For about 450 ms the UI thread was not running our code, while the wall clock ran.
- **Where it sits.** All five stalls are inside the controller entry call: `UpdateGesture` with `FlushGestureFrame`, or
  `Nudge`. None is in `Settle`. Over the 40 gesture probes, the median of each gesture's frames averaged 38.6 ms.
- **What the class cannot tell (Flagged).** "Scheduler" here means *not running our code*. The probe cannot separate a
  runnable thread starved of a core from a thread blocked in a wait, such as a GPU or driver sync, I/O or a lock.
  - The overrun is nearly constant at 467–514 ms, with no shorter or longer stalls. That fits a fixed wait better than
    random starvation on 20 processors at 75 % load (Inferred).
  - The next measurement is a wait-reason capture at the stall: ETW context switches (ready time and wait reason), or a
    stack sample of the UI thread when a frame passes 250 ms.
- **CPU resolution.** `GetThreadTimes` counts in 15.6 ms ticks, so each CPU figure is ±15.6 ms. That is ±3 % of a
  480 ms overrun, which cannot move a stall across the 50 % line.
- **Stall rate.**
  - With the probe: 5 stalled frames in 10 runs. Five runs had one stall each.
  - Without the probe: B's fan-out check failed 0 of 6 times in its G runs. Track M2's 10 G runs failed 2 times. Pooled,
    that is 2 stalls in 16 runs.
  - Fisher's exact test on runs with a stall (5/10 against 2/16) gives two-sided p ≈ 0.07, so the two rates are not
    shown to differ.
  - The proxy can also undercount: a frame over 250 ms fails the check only if the surface timer is armed in it.
- **Levers.**
  - A GC lever (server or non-concurrent GC) is not indicated, because GC is 10 % of the overrun.
  - No defect in our own work is shown, so there is no fix.
  - Raising the UI thread's priority would change the product, and would not help a blocked wait. It went to the owner as
    decision request `req-01M99RH3GYJZZNBCCF4GC3QVVS`, recommending option A: no product lever until the wait reason
    is measured. Ruling 296 already keeps a stalled frame to one broadcast.
- **Probe overhead.** The probed build's held p95 in G was 14.66–18.50 ms (median 16.83), within the range of B and A
  above. The probe sits only in the fan-out check.

### Scripts
| script | what it reproduces |
|---|---|
| `setup.sh <logdir> <name=commit>...` | detached worktrees `/d/Projects/CFD-P-<name>`, built Release, plus the Core harness co-load |
| `heldab.sh <logdir> <label> <Q\|G> <n> <name=tree>...` | alternating runs. Each row records held and free p95, update and render medians, load, wall time, fan-out verdict and probe stalls |
| `load.py` | the machine's busy CPU share between two `GetSystemTimes` snapshots |
| `mw.py <tsv> --cond --hi --lo` | the C7 rule: exact one-sided Mann-Whitney, median gap, load guard |
| `probe.py <tree>` | plants the C6 probe in a scratch tree's `GestureFanoutTests.cs`. It is never committed. `CFD_PROBE_MS` lowers the 250 ms print threshold, for a smoke check only |
| `stallrun.sh <logdir> <label> <tree>` | probed G runs until 5 stalls or 20 runs |
| `stall.py <log>...` | the C6 rule over the `PROBE stall` lines |

### Gates and ceilings
No product change landed, so the ceilings (held 20.9 ms, free 151.1 ms) and the A7 note stay as they are (step 3).
