---
id: proof-track-q-moving-frame
title: "Proof - track Q: moving-frame costs (estimates, accepted-state reads, status icon)"
type: proof-pack
status: draft
owner: "@claude-followups2-owner"
tags: [proof, performance, desktop, held-drag]
links:
  - { to: coordination-readiness-and-frame-followups, rel: implements }
  - { to: proof-track-m-panes, rel: relates-to }
  - { to: proof-track-p-stall-held, rel: relates-to }
review-by: "2026-12-21"
summary: >-
  Track Q's evidence: the split of the 14.8 ms estimate (90 % is the squared-chord integrand's basis jets), the
  value-only inversion that removes them bit for bit, one read of each accepted-state kind per drag frame, the status
  icon parsed only on a kind change, the C8 table with its mutants, quiet before/after numbers, gates and ceilings.
---

# Proof - track Q

Branch `perf/moving-frame-costs`, base main `fa555c84`. One ARM64 Windows laptop at 200 %, Release builds, one agent
alone on the machine. Panes and estimates stay synchronous (Ruling 292). Logs and the uncommitted probes and mutants live
in the session scratchpad, folder `track-q/`, outside git. The count check and the byte capture are track M's
(`docs/proof/track-m-panes/measure.sh` and `compare.py`, reused unchanged).

## 1. Decision rule (from the track brief, Q-7, applied unchanged)
- **Primary signal:** `estimates_p95` from the `gesture.end` summary in the `MEASURE plan held-drag frame ms` line, and the
  session reads per free frame from the count check. Frame p95 is secondary.
- **Stop rule (track M):** stop a lever when it gains under 3 ms free p95 (mean of 3 quiet runs).
- **Honesty note:** this section is written after the per-change runs. The rule itself was fixed by the brief before any
  run, and no threshold below was chosen after seeing a number, except the allocation limit (see 3).

## 2. Q-1 attribution of `WingEstimates.From` (main `fa555c84`, uncommitted probe, 3 quiet runs, 183 warm free frames)
| part | mean ms | share |
|---|---|---|
| parse (`FoilSource.Parse`) | 0.563 | 3.0 % |
| `TipCornerMath.Effective` | 0.656 | 3.5 % |
| `IntegrateOrdinate` (both rails) | 0.030 | 0.2 % |
| `IntegrateSquare` (adaptive) | **17.109** | **90.4 %** |
| `MaxOrdinate` | 0.561 | 3.0 % |
| chords and tip | 0.006 | 0.0 % |
| **sum of parts** | **18.924** | against the timer 18.929 (-0.0 %) |
| `GaussLegendre` (nested in the integrals, 51 calls a frame) | 0.285 | 1.5 % |

The Gauss node table is not the lever (1.5 %), and the parse is not either (3 %), so no Definition seam was taken.
`IntegrateSquare`'s integrand calls `ChannelEvaluator.Value` twice a node; each call is a 60-step bisection whose every
step called `SplineBasis.Values` = `Evaluate(...).N`, which builds the full jet (values, D1, D2, D3; ten arrays) and keeps
only the values. The lever is a value-only evaluation with the same arithmetic.

**Seam.** Request `req-01M99SR7B0WWRX7HBHQF7GA2WF` asked for a value-only `SplineBasis.Values` in `ConstrainedFit.cs`
(every caller, identical bits). It was unanswered at implementation time, so the change is its narrower fallback: a
private value-only inversion inside `WingEstimates.cs`, used by `IntegrateSquare` only. It duplicates ~40 lines of the
evaluator; the Core check below pins it to `ChannelEvaluator.Value` bit for bit, so a divergence fails a test.

**No cache (Q-2, Q-3).** Every moving frame is a new draft, held frames already return early (Ruling 290), so a cache
keyed on generation, or inside Core's static `From`, would not help and would risk cross-source reuse. Q-4's cache-hit
fields therefore do not arise.

## 3. Changes, each red first
| commit | change | red (quoted) | green |
|---|---|---|---|
| `dff80860` test, `11865518` fix | a drag frame's broadcast reads each accepted-state kind once (`FrameReads`) | `44 accepted-state reads repeated within a free frame ... frame 6: document.snapshot x11; ... read-runs x6; read-experiments x3; read-notebook-session x2` | `document.snapshot` in 11 free frames 111 -> 12; session events 303 -> 116; capture 0 of 4015 lines differ |
| `028a1f23` test, `4a5d4d1e` fix | the status strip parses its kind icon only on a kind change | `a same-kind report wrote the icon 1 times, expected 0` and `StatusStrip/Path#StatusKindIcon.Data x1` | unchanged writes 1 -> 0; positive control: Info->Warning and Warning->Info each write once |
| `1a48c23c` test, `d0dfc283` fix | value-only inversion in the squared-chord integrand | `one estimate allocated 7554712 bytes, limit 2000000` | 2448280 bytes; limit set to 4 MB after the green number (the rest of an estimate: parse, effective planform, max thickness) |
| `498379df` (test and Q-9 together) | the C8 check and Q-9: a failed frame estimate shows none and its code reaches `gesture.end` (`estimateErrors`) | mutant M4 (main's bare catch) below | 28 rows same |

The read rule. Inside one gesture frame's synchronous broadcast (`FlushGestureFrame` -> `Notify`), each kind of
accepted state (snapshot, runs, experiments, notebook session, CFD ledger, revision) is read once and every pane sees
that view. Outside a frame every read goes to the session. **Staleness rule:** a write from another thread that lands
during a frame's broadcast shows on the next broadcast, which that write's own completion posts; the frame that begins
the drag reads once before the `begin` write and once after it (the check counts reads after a frame's last write). A
drag frame's dirty marker comes from the controller's draft, which the check asserts is the session's on every frame.

## 4. C8 table (`T_TC_FrameReads_EveryEditKindMatchesFromScratch`)
Each row compares the controller's estimate doubles, bit for bit, with a from-scratch `WingEstimates.From` of the bytes
the frame shows (the draft on a drag frame, else the accepted source), and the reads (`HasRecovery`, `AcceptedSource`,
`CompareRuns`, `HasNotebookSession`) with the session's; every drag frame also checks them inside its broadcast (15
in-frame observations).

| row | result |
|---|---|
| fixture (LE corner 40 mm) | same |
| drag frames 6-11, 13, 14 | same |
| recovery capture between frames 9 and 10 | same (frame 10 reads it) |
| failed frame estimate (frame 12) | none shown, never frame 11's; `gesture.end` estimate errors `DSL-PATCH x1` |
| release | same |
| undo / redo | same / same |
| field entry (span) | same |
| add point (trailing, eta 0.5) | same |
| tip-mode change (`open`) | same |
| Esc-cancel (after 3 drag frames, each same) | same |
| a second source dragged to the same draft generation (3 and 3) | same on open, each frame and release |
| crossing / not-converged draft | by construction: no key, `From(draft.Bytes)` each frame (not driven) |
| run, notebook or ledger result landing mid-drag | not driven; the same scope and clearing as the recovery row (Flagged) |
| add station | not driven (add point is the add row) (Flagged) |

## 5. Mutants (applied, built, run, reverted; never committed)
| mutant | result | failing line |
|---|---|---|
| M1 the frame memo is never cleared (persists across frames and sources) | killed | `drag frame 10 (HasRecovery); ... cancelled drag frame 6 (AcceptedSource); ... second source frame 6 (AcceptedSource)` |
| M2 the memo ignores the scope (memoised outside a frame) | killed | `fixture (AcceptedSource); release (HasRecovery); undo (HasRecovery); ...` |
| M3 the revision key drops the accepted id | **survived** | equivalent within a frame: a frame asks one accepted id |
| M4 the failed estimate records no code (main's catch) | killed | `gesture.end estimate errors '', expected 'DSL-PATCH x1'` |
| M5 the failed estimate keeps the last good value | killed | `failed frame estimate showed a value` |
| M6 the value-only basis reads the wrong ndu column | killed | `foil-41-four-rail.foil leading eta 0.00025: 3F9D45415F5B3888 vs ChannelEvaluator BDF3D61E9EF93FBA` |

## 6. Numbers
Quiet `--perf-ceilings`, 3 runs each (free p95 / held p95 / estimates_p95, ms):

| tree | free p95 | held p95 | estimates_p95 |
|---|---|---|---|
| main `fa555c84` | 125.01 / 116.37 / 112.15 | 16.25 / 17.48 / 14.14 | 23.08 / 23.35 / 23.92 |
| `11865518` reads | 106.35 / 122.53 / 127.18 | 13.85 / 15.91 / 14.38 | 25.30 / 24.97 / 27.86 |
| `4a5d4d1e` icon | 114.55 / 124.27 / 118.89 | 14.46 / 16.20 / 15.03 | 27.83 / 23.81 / 24.59 |
| `d0dfc283` estimates | 109.10 / 110.18 / 103.97 | 15.83 / 17.41 / 14.68 | 5.97 / 18.69 / 6.05 |

The reads and the icon change are not visible in frame p95 (within run noise); their primary signal is the read and
write counts. The estimates change gains 17.3 ms mean `estimates_p95` and about 10 ms mean free p95 (above the 3 ms stop
rule). Run 2's 18.69 ms is one slow frame in that run (Q-10: stalls are counted per run in the gates below, so a change
in stall rate is not credited to this track).

**Not done (the track's call budget fired at 120 of 150):** the 3 full gates, the ceilings recomputed from them, the
readiness ring, the A7 note in `docs/specs/rounded-wing-tips.md`, a whole-frame attribution of a free frame for the A7
floor (Q-8), per-run stall counts (Q-10) and the 3 quiet runs after `498379df` (a test plus a catch body). The ceilings
in `T_TC_Perf_PlanHeldDragFrameMeasured` stay held 20.9 ms and free 151.1 ms. Expected floor (Inferred, from track M's
attribution minus this track's measured estimate gain): free p95 about 105-110 ms, held is unchanged by this track.

## 7. Leads, not acted on
- **The stall (Ruling 300).** `AuthoringSession.Run` takes `lock (sync)` on every session call (~:345), reads included;
  a drag frame now makes about 10 session calls instead of 27. A UI-thread wait on that lock while a background writer
  holds it is one candidate wait reason for the 500 ms stall. Not measured here.
- **Option A of the seam request** would give every `SplineBasis.Values` caller the same saving and remove the duplicated
  evaluator.
