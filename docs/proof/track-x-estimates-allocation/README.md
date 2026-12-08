---
id: proof-track-x-estimates-allocation
title: "Proof - track X: estimates allocation"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, performance, core, estimates]
links:
  - { to: coordination-memo-estimates-flake-followups, rel: implements }
  - { to: proof-track-t-free-frame, rel: relates-to }
  - { to: proof-track-q-moving-frame, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track X's evidence (Ruling 304): the timing rule written before any run, the attribution of the estimate's
  allocation on track T's free frame, the cut red first, the bit-identity, poison and concurrency proofs, and the numbers.
---

# Proof - track X: estimates allocation

Track X of `docs/coordination/memo-estimates-flake-followups.md` (conditions E6-E8, Ruling 304). Branch
`perf/estimates-allocation`, base main `56636748`. One ARM64 Windows laptop at 200 %, Release builds, one agent alone on
the machine. Logs, the uncommitted probes and the mutants live in the session scratchpad, folder `track-x/`, outside git.

## 1. Timing rule (written before any run)
- **Before** is the base `56636748`. **After** is the cut commit. Both are Release builds of the Desktop tests.
- **Runs.** 3 quiet `--perf-ceilings` runs on each side, probe off, with track S's `alone.sh`
  (`alone.sh perf 3 "" --perf-ceilings`). Nothing else runs on the machine.
- **Free and held p95** come from track S's `p95.py` over those logs, unchanged.
- **Estimates p95** is `estimates_p95` from the `gesture.end` summary in the same `MEASURE plan held-drag frame ms` line.
- **GC pause per frame and bytes per frame** come from 3 more runs on each side with track T's uncommitted probe on
  (`CFD_FRAME_PROBE=1`, the check `T_TC_Perf_PlanHeldDragFrameMeasured` alone): the mean over the run's free frames of
  `GC.GetTotalPauseDuration` and the allocated bytes. These runs are not used for any p95.
- **Statistic and claim.** Per quantity: the median of the 3 per-run values, before and after, and the spread
  (max - min) of the before runs. A gain is claimed only when the before median minus the after median is larger than
  the before spread. Otherwise the note says "no gain claimed" and quotes the numbers.
- **Ceilings stay as they are.** Ruling 304 lowers them only from every recorded run at the head. The note may state
  what that rule would give, but it changes no constant.
- **Bytes per estimate** are deterministic. They are measured once on each side, by the Core check on
  `foil-basic.foil` and by the probe on track T's free frame. They need no spread.
- **Missing data** prints "not recorded", never a number.
