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
