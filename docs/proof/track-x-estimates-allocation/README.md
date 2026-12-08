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

## 1. Timing rule (written before any run, commit `57a44075`)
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

## 2. Attribution (E8: track T's frame and wing)
`measure.sh` applies two uncommitted probes: track T's Desktop frame probe (`probe.patch`, `FrameProbe.cs`) and a Core
probe that takes `GC.GetAllocatedBytesForCurrentThread` deltas around each part of `WingEstimates.From` and around every
allocation in `SplineBasis.Values`, `SplineBasis.Evaluate`, `GaussLegendre` and `Adaptive` (thread-static counters).
`attrib.py` pairs each free frame's `ctl.estimates` region with the preview estimate printed inside it. 30 warm free
frames of `T_TC_Perf_PlanHeldDragFrameMeasured`; one frame carried a second estimate line, so 29 of 30 pair exactly.

The frame's `ctl.estimates` region allocates **20.511 MB** (T: 20.5 MB). The parts sum to the probe-free total
(20.501 MB) within **+0.00 %**; the probe itself allocates 8.4 KB.

| part of `From` | MB | share | of which |
|---|---|---|---|
| `IntegrateSquare` | 17.912 | 87.4 % | `Values` ndu triangle 10.965, `Values` result array 6.897, the rest 0.050 |
| `MaxOrdinate` | 1.539 | 7.5 % | `Evaluate` jet arrays 1.199, `Evaluate` ndu triangle 0.340 |
| parse (`FoilSource.Parse`) | 0.722 | 3.5 % | parser objects |
| `TipCornerMath.Effective` | 0.277 | 1.4 % | planform objects |
| `IntegrateOrdinate` | 0.051 | 0.2 % | `Evaluate` |
| span count, tip, chords, record | 0.000 | 0.0 % | |

| kind | MB | share |
|---|---|---|
| **ndu triangle (`double[,]`, 248 B per `Values` call)** | **11.323** | **55.2 %** |
| `Values` result array (156 B per call) | 6.897 | 33.6 % |
| `Evaluate` jet arrays (derivatives, alternates, four arrays) | 1.270 | 6.2 % |
| parse, effective planform, closures, lists | 1.000 | 4.9 % |
| Gauss tables, Adaptive's orders array | 0.011 | 0.1 % |

44,213 `Values` calls a frame (the channel inversion's 60-step bisection, twice per integrand node) and 2,089 `Evaluate`
calls. The dominant allocation is the ndu triangle.

## 3. The cut (E6)
`SplineBasis.Triangle` writes into a caller's `Span<double>` (row-major, `(degree + 1)²` doubles). `Values` and
`Evaluate` take it from `stackalloc` up to 256 doubles (degree 15), else from the heap. No buffer is reused across
calls or shared across threads, so no new entry point was needed: `Values` and `Evaluate` keep their signatures and
return fresh arrays, and their callers' tests are unchanged.

| commit | red (quoted) | green |
|---|---|---|
| `6f99a734` test, `b08001e4` fix | `FAIL WingEstimates_SquaredChord_AllocatesNoBasisJets InvalidOperationException: one estimate allocated 3669960 bytes, limit 2925300` | 2338504 bytes; full Core harness 1093 PASS, 0 FAIL, 7 SKIP |

The limit is the green value (2340240 bytes, measured before the test commit) + 25 %. Bytes per estimate:

| wing | before | after |
|---|---|---|
| `foil-basic.foil` (Core check) | 3,669,960 B | 2,340,240 B (-36 %) |
| T's free frame (probe) | 20.50 MB | 9.18 MB (-55 %) |

After the cut the frame's estimate is 75 % `Values` result arrays (6.90 MB) and 14 % `Evaluate` jets in `MaxOrdinate`.
The next lever is the result array, which `ChannelEvaluator.Dot` (`Placement.cs`) takes from `Values`. It needs a seam
outside this track's files.

## 4. Proofs (E7, E8)
- **Bits (Ruling 301's shape).** `SplineBasis_Values_SameBitsAsEvaluate`: 128,328 basis rows bit-identical by
  `DoubleToInt64Bits`. Core golden checks unchanged (full Core harness 1093 PASS).
- **Captured drag against main.** `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` with `CFD_PANE_CAPTURE` on
  `56636748` and on `b08001e4`, compared by track M's `compare.py`: `lines 4015 vs 4015; frames 18; estimate-bit lines
  162; masked timing lines 6; differing lines 0`.
- **Poison (E7).** `WingEstimates_PoisonedPool_SameBits`: 40 oversized buffers (16 to 4096 doubles) are rented from
  `ArrayPool<double>.Shared`, filled with NaN and returned; `From` then gives the same bits on 10 wings (the default
  and every example foil). Every loop in `Values`, `Evaluate` and `Triangle` is bounded by `degree` and `count`.
- **Concurrency (E8).** `WingEstimates_ConcurrentThreads_SameBitsAsSerial`: 8 threads start each of 50 iterations at a
  `Barrier`, first all on one wing, then on mixed wings; 800 results equal the serial bits. `From` runs on the calling
  thread only, so `GC.GetAllocatedBytesForCurrentThread` is the right counter.
- **Shared-static mutant, killed.** The triangle taken from one `static readonly double[]` for every thread:
  `FAIL WingEstimates_ConcurrentThreads_SameBitsAsSerial InvalidOperationException: same wings, thread 3, iteration 0,
  wing 0: field 3: 0.18900466867155818 vs serial 0.1 (bits 4595977631133739532 vs 4591870180066957722)`. The serial
  checks (bits, poison) passed under the mutant. Reverted; not committed.

## 5. Numbers (rule of section 1)
| quantity | before (3 runs) | median, spread | after (3 runs) | median | verdict |
|---|---|---|---|---|---|
| free p95 ms | 102.85 / 103.12 / 92.79 | 102.85, 10.33 | 99.04 / 106.10 / 98.50 | 99.04 | no gain claimed |
| held p95 ms | 7.70 / 7.23 / 5.58 | 7.23, 2.12 | 7.16 / 8.99 / 7.51 | 7.51 | no gain claimed |
| estimates p95 ms | 59.42 / 67.78 / 40.32 | 59.42, 27.46 | 48.60 / 37.93 / 14.48 | 37.93 | no gain claimed (21.49 < 27.46) |
| GC pause ms per free frame | 7.94 / 7.34 / 7.44 | 7.44, 0.60 | 6.38 / 6.70 / 6.70 | 6.70 | **gain 0.75 ms claimed** |
| MB allocated per free frame | 51.72 / 51.00 / 49.98 | 51.00, 1.74 | 38.74 / 39.81 / 39.09 | 39.09 | **gain 11.9 MB claimed** |

`estimates_numbers.py` computes the last three rows; `p95.py` the first two. Ceilings are unchanged. Ruling 304's rule
over these three after runs alone would give free 106.10 x 1.2 = 127.3 ms and held 8.99 x 1.2 = 10.8 ms; the ceilings
come from every recorded run at the head, so this is not a proposal.

## 6. Files
- `measure.sh <tag>` (`X_OUT` = the scratch folder holding the uncommitted `probe-apply.py` and `EstProbe.cs`): the
  Core check, the 3 perf runs, the probe build, the 3 GC runs and the attribution run, then the probe is reverted.
- `attrib.py`: the section 2 tables. `estimates_numbers.py`: section 5's estimates, GC and bytes rows.

## 7. Residual risk
- Timings come from one ARM64 laptop; the estimates p95 spread (27 ms) hides any timing gain from this cut.
- A triangle above 256 doubles (degree 16 and up) takes the heap path; no example wing reaches it, so that path is
  covered only by the same arithmetic, not by a check.
