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

## 2. Attribution (track T's frame and wing, X's method)
`measure.sh` (scratch) applies track T's frame probe and track X's Core probe unchanged (`probe-apply.py`), runs 30 warm
free frames of `T_TC_Perf_PlanHeldDragFrameMeasured`, and pairs each frame's `ctl.estimates` region with its preview
estimate (X's `est-attrib.py`). Before, on `c366d054` (main `3b9fbb94` plus section 1):

| part of `From` | MB | share | of which |
|---|---|---|---|
| `IntegrateSquare` | 6.939 | 75.6 % | `Values` result array 6.897, `Evaluate` 0.031, Gauss and Adaptive 0.010 |
| `MaxOrdinate` | 1.199 | 13.1 % | `Evaluate` jet arrays 1.199 |
| parse | 0.722 | 7.9 % | parser objects |
| `TipCornerMath.Effective` | 0.277 | 3.0 % | planform objects |
| `IntegrateOrdinate` | 0.041 | 0.4 % | `Evaluate` |

The frame's estimate is 9.178 MB, and the parts sum to it within +0.00 %. 44,213 `Values` calls a frame at 156 B each
are the channel inversion's 60-step bisection (`ChannelEvaluator.Dot`). After the cut the same run gives 2.281 MB:
`IntegrateSquare` 0.042 MB, 0 `Values` calls. What is left is `Evaluate`'s jet arrays (1.270 MB, 55.7 %), parse and the
effective planform.

## 3. The cut (G6)
`SplineBasis.Combine(knots, degree, points, t, coordinate)` builds the ndu triangle on the stack (X's `StackDoubles`
rule) and adds the span's degree + 1 terms `ndu[column, degree] * points[span - degree + column][coordinate]` in index
order from +0. `ChannelEvaluator.Value` and `Parameter` call it; their private `Dot` is deleted. Nothing else calls
`Combine`. `Values`, `Evaluate`, `At` and `ChannelEvaluations` are unchanged.

Bit identity holds by construction for finite points. Main's `Dot` adds all `count` terms from +0. The terms outside
the span are 0 × p = ±0. A sum that starts at +0 is never -0, and x + (±0) = x for any x that is not -0. G6's check
proves it, not this argument.

| commit | red (quoted) | green |
|---|---|---|
| `058c9465` test, `3baf2ade` fix | `FAIL ChannelEvaluator_ValueAndParameter_AllocateNothing InvalidOperationException: 126 channel calls allocated 635008 bytes, limit 0` | `126 calls on 63 channels allocated 0 bytes`; full Core harness 1097 PASS, 0 FAIL, 7 SKIP |

| bytes | before | after |
|---|---|---|
| one `Value` + `Parameter` pair (Core check, mean over 63 channels) | 10,079 B (635,008 / 63) | 0 B |
| one estimate of `foil-basic.foil` (`WingEstimates_SquaredChord_AllocatesNoBasisJets`) | 2,340,240 B | 1,871,760 B |
| the estimate on T's free frame (probe) | 9.178 MB | 2.281 MB |

## 4. Proofs (G6, G7)
- **G6, value and parameter against main.** `ChannelEvaluator_ValueAndParameter_SameBitsAsMainDot` holds a copy of
  main's `Value`, `Parameter` and `Dot` (`Placement.cs` at `3b9fbb94`). It compares both by `DoubleToInt64Bits` over
  all 63 channels of every example foil (degrees 3 and 5). The etas are a 401-point grid over each channel's range, both
  ends, every knot value and the eta at every knot, each with its neighbours one ulp away. That is 80,697 etas, all
  bit-identical.
- **Per-row basis bits.** `SplineBasis_Values_SameBitsAsEvaluate`: 128,328 rows, unchanged (`Values` is untouched).
- **Poison at the real buffer source (G7).** The scratch is a `stackalloc`. `ChannelEvaluator_PoisonedStack_SameBits`
  fills 32 KB of the stack with NaN directly under the caller's frame (`PoisonStack`, not inlined) before each call.
  1,323 values match main's bits.
- **Barrier (G7).** `ChannelEvaluator_ConcurrentThreads_SameBitsAsSerial`: 8 threads at a `Barrier`, 50 iterations,
  first on one channel and then on mixed channels of degrees 3 and 5. 800 runs, each of 9 values and 9 parameters, equal
  the serial bits. X's `WingEstimates_ConcurrentThreads_SameBitsAsSerial` and `PoisonedPool` still pass.
- **Mutants** (`mutant.py`, applied, built, run, reverted; never committed):

| mutant | result | killing line (quoted) |
|---|---|---|
| shared static: `Combine`'s triangle from one `static readonly double[]` | killed | `FAIL ChannelEvaluator_ConcurrentThreads_SameBitsAsSerial InvalidOperationException: same channels, thread 6, iteration 0, channel 0 (degree 3): result 7: 0.3749999999997726 vs serial 0.375`, plus X's barrier check (`field 4: NaN vs serial 0.11038811028541452`). The serial checks passed under it. |
| loop bounded by the buffer's length, on the real exact-size `stackalloc` (`column < ndu.Length / width`) | survives: **equivalent** | the buffer holds exactly (degree + 1)², so the bound is degree + 1. The bug cannot exist with this buffer source. |
| loop bounded by the buffer's length, on a thread-static buffer kept at the largest size seen (G7's case) | killed | `FAIL ChannelEvaluator_ValueAndParameter_SameBitsAsMainDot InvalidOperationException: degree 3 eta 0.0024999999999999996: Parameter 4.336808689942018E-19 vs main 0.002499999999999999` (mixed degrees on one thread), plus the poison and barrier checks |

- **Captured drag.** `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` with `CFD_PANE_CAPTURE` on `c366d054` and
  `3baf2ade`, compared by track M's `compare.py`: `lines 4015 vs 4015; frames 18; estimate-bit lines 162; masked timing
  lines 6; differing lines 0`.
- **Core goldens.** The full Core harness on the cut: 1097 PASS, 0 FAIL, 7 SKIP (X's 1093 plus AB's 4).

## 5. Numbers (rule of section 1)
| quantity | before (3 runs) | median, spread | after (3 runs) | median | verdict |
|---|---|---|---|---|---|
| free p95 ms | 88.06 / 87.94 / 92.96 | 88.06, 5.02 | 84.34 / 100.26 / 87.88 | 87.88 | no gain claimed (0.18) |
| held p95 ms | 8.09 / 6.75 / 8.11 | 8.09, 1.36 | 5.54 / 6.15 / 7.47 | 6.15 | **gain 1.94 ms claimed** by the rule |
| estimates p95 ms | 14.00 / 16.67 / 33.95 | 16.67, 19.95 | 35.98 / 19.14 / 29.80 | 29.80 | no gain claimed (-13.13, inside the spread) |
| GC pause ms per free frame | 7.02 / 6.81 / 6.50 | 6.81, 0.52 | 6.10 / 5.99 / 6.42 | 6.10 | **gain 0.71 ms claimed** |
| MB allocated per free frame | 39.85 / 38.78 / 37.66 | 38.78, 2.19 | 31.55 / 31.49 / 32.22 | 31.55 | **gain 7.23 MB claimed** |
| estimate MB per free frame | 9.18 x 3 | 9.18, 0.00 | 2.28 x 3 | 2.28 | **gain 6.90 MB claimed** |

`p95.py` computes the first two rows and X's `estimates_numbers.py` the rest. The held gain passes the rule, but its
mechanism is Inferred: held frames do not run the estimate, so the likely cause is fewer gen-0 collections landing in
held frames. That was not measured. Ceilings are unchanged (14.2 / 138.1).

## 6. Close
- Readiness ring, Release rebuilt first: exit 0, `READINESS-COUNTS pass=104 fail=0 miss=0 skip=0 exit=0`. It also
  prints `LISTED-STALE Readiness_SectionReleaseFreeze_Under50Ms passed`, which is AA's line and outside this track.
- `bash tools/run-tests.sh`: exit 0, `TESTS-GREEN 423 s` (Core 1097 passed, 7 skipped, 0 failed; Desktop 1071 / 1 / 0; Analysis 383 / 1 / 0; Cli 51 / 1 / 0; Python 16 ran).

## 7. Residual risk
- Timings come from one ARM64 laptop. The free and estimates p95 spreads hide any timing gain from this cut.
- On this runtime a `stackalloc` is zero-initialised (Core sets no `SkipLocalsInit`), so the poison check holds by
  construction. It becomes live only if `[SkipLocalsInit]` is ever added; no mutant showed it going red.
- Combine equals main's `Dot` only for finite control points. A NaN or infinite point would differ outside the span.
  Parsed foils carry finite points (Inferred; not checked here).
- A triangle above 256 doubles (degree 16 and up) takes the heap path, which no example channel reaches (as in X).
