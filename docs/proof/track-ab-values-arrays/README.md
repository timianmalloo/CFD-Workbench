---
id: proof-track-ab-values-arrays
title: "Proof - track AB: the Values result arrays"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, performance, core, estimates]
links:
  - { to: proof-track-x-estimates-allocation, rel: relates-to }
  - { to: proof-track-q-moving-frame, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track AB's evidence (conditions G6-G7): the timing rule written before any run, the attribution of the estimate's
  allocation on track T's free frame, the value-only channel entry point red first, the bit, poison, barrier and
  mutant proofs, and the numbers.
---

# Proof - track AB: the Values result arrays

Track AB of `docs/coordination/section-release-and-values-followups.md` (conditions G6-G7, after Rulings 301 and 304).
Branch `perf/values-arrays`, base main `3b9fbb94`. One ARM64 Windows laptop at 200 %, Release builds, one agent alone on
the machine. Logs, the uncommitted probes and the mutants live in the session scratchpad, folder `track-ab/`, outside git.

## 1. Timing rule (written before any run)
This is track X's rule (`docs/proof/track-x-estimates-allocation/README.md` section 1), applied unchanged:
- **Before** is the base `3b9fbb94`. **After** is the cut commit. Both are Release builds, rebuilt before each harness run.
- **Runs.** 3 quiet `--perf-ceilings` runs on each side, probe off, with track S's `alone.sh`
  (`alone.sh perf 3 "" --perf-ceilings`). Nothing else runs on the machine.
- **Free and held p95** come from track S's `p95.py` over those logs, unchanged.
- **Estimates p95** is `estimates_p95` from the `gesture.end` summary in the same `MEASURE plan held-drag frame ms` line.
- **GC pause per frame and bytes per frame** come from 3 more runs on each side with track T's uncommitted frame probe
  on (`CFD_FRAME_PROBE=1`, the check `T_TC_Perf_PlanHeldDragFrameMeasured` alone), computed by track X's
  `estimates_numbers.py`. These runs are not used for any p95.
- **Attribution** is one more probe-on run on each side with track X's uncommitted Core probe (`CFD_EST_PROBE=1`),
  paired per free frame by X's `attrib.py` method. The probe hooks `SplineBasis.Values` and `Evaluate`; after the cut the
  channel inversion no longer calls `Values`, so whatever it still allocates falls in its part's "other" column, and the
  parts still sum to the total.
- **Statistic and claim.** Per quantity: the median of the 3 per-run values, before and after, and the spread
  (max - min) of the before runs. A gain is claimed only when the before median minus the after median is larger than
  the before spread. Otherwise the note says "no gain claimed" and quotes the numbers.
- **Ceilings stay as they are** (Ruling 304). No constant changes.
- **Bytes per channel evaluation** are deterministic: they are measured once on each side by the new Core check and need
  no spread.
- **Missing data** prints "not recorded", never a number.
