---
id: proof-track-r2-section-release
title: "Proof - track R2: section-release budget (SectionReleaseFreeze, 50 ms)"
type: proof-pack
status: draft
owner: "@claude-followups2-owner"
tags: [proof, performance, desktop, readiness, section-editor]
links:
  - { to: coordination-readiness-and-frame-followups, rel: implements }
  - { to: proof-track-n2-load-source, rel: relates-to }
  - { to: proof-track-r1-view3d, rel: relates-to }
review-by: "2026-12-21"
summary: >-
  Track R2's evidence: the decision rule written before any run, the quiet red, the attribution of the worst release
  block, the fix or the floor, alone runs, rings and gates.
---

# Proof - track R2

Branch `perf/section-release-budget`, base main `c95f6b16`. One ARM64 Windows laptop at 200 %, Release builds, one
agent alone on the machine. Logs and uncommitted probes live in the session scratchpad, folder `track-r2/`, outside git.

## 1. Decision rule (written before any run)
- **Load.** A run counts as quiet when its `READINESS-LOAD` line (or the load in its FAIL line) reads below 3.0
  (Ruling 298, Windows other-busy-CPUs). A run at or above 3.0 is recorded and does not count, for or against.
- **Alone run.** `CFD_TEST_ONLY=Readiness_SectionReleaseFreeze_Under50Ms <Release exe> --harness --readiness`
  (`alone.sh` beside this note).
- **Red confirmed** when a quiet alone run on main's code prints `FAIL Readiness_SectionReleaseFreeze_Under50Ms`.
- **Fixed** when (a) 3 of 3 consecutive quiet alone runs print `PASS Readiness_SectionReleaseFreeze_Under50Ms`
  (worst release block < 50 ms), and (b) 3 rings of `bash tools/readiness-ring.sh` exit 0 with the line removed.
  Any quiet FAIL in the alone runs means not fixed; no re-run clears a FAIL (C5).
- **Attribution** is accepted when the parts of the worst release block (release handler, session commit,
  re-solve/fit, pane notify, layout, render, GC) sum to within 10 % of the timed block, over 3 quiet alone runs.
- **The measurement is fixed (TA C9).** The timed region, the 3 release samples plus the nudge run, the max as the
  statistic and the absence of warm-up stay unchanged in the diff; probes that add timers are scratch only and never
  committed.
- **Output unchanged.** A fix keeps the section result bit-identical (or the pane capture byte-identical) against main,
  and stays synchronous (Ruling 292).

## 2. The red (main `c95f6b16`, 3 quiet alone runs)
| run | worst ms | release handler median | block median (= landing) | load |
|---|---|---|---|---|
| 1 | 94.72 | 4.60 | 66.33 | 0.56 |
| 2 | 92.56 | 4.77 | 84.94 | 0.36 |
| 3 | 96.64 | 4.45 | 73.09 | 0.38 |

Quoted: `FAIL Readiness_SectionReleaseFreeze_Under50Ms Exception: Readiness_SectionReleaseFreeze_Under50Ms 94.72 ms is
over 50 ms at load 0.56 (gate 3)`. The release handler is not the block (4-7 ms). The worst block is always one
dispatcher turn: the one in which the assessment lands.

## 3. Attribution (uncommitted probe; 3 quiet alone runs at loads 0.39, 0.37, 0.32, plus one run splitting render)
The worst turn holds **two full broadcasts and two layout+render passes**. The step's continuation lands (session commit
is off the UI thread: the Core call and the facts memo run in `ApplyOffUiThread`, ~0 ms on the UI thread), raises
`SectionChanged`, then the assessment's "Checking..." write raises `Changed`; the UI thread lays out and renders; the
assessment (fast, off-thread) completes inside the same `RunJobs`, and its landing raises `SectionChanged` + `Changed`
again; a second layout and render follow. Each part is timed contiguously, so the parts sum to the turn.

| part (worst turn of each run) | run 1 (93.10) | run 2 (121.25) | run 3 (114.33) | mean share |
|---|---|---|---|---|
| step landing before the broadcast (section set, session commit) | 0.4 | 0.5 | 0.4 | 0.4 % |
| broadcast 1 (step): pane notify, all handlers | 36.8 | 47.7 | 46.5 | 39.8 % |
| layout 1 | 4.2 | 6.6 | 4.8 | 4.9 % |
| render 1 (+ assessment continuation, ~0.3) | 20.0 | 23.1 | 23.6 | 20.1 % |
| broadcast 2 (assessment landing) | 14.1 | 25.7 | 22.1 | 18.8 % |
| layout 2 | 0.9 | 1.0 | 1.0 | 0.9 % |
| render 2 | 16.7 | 16.6 | 15.9 | 15.1 % |
| **sum** | **93.1** | **121.2** | **114.3** | 100 % (timer 93.10, 121.25, 114.33) |

Inside the parts (same runs; named handlers sum to 96 % of their broadcast span):
- **Broadcast 1:** `ShellHost.OnSectionChanged` (strip step report) 4.7-5.8; `ModelArea` refresh on `SectionChanged`
  12.0-14.4 (of which the section editor bind 7.4); `ShellHost` pane refresh on `Changed` 12.3-15.5 (Properties 3.8,
  Browser 4.1, Points 1.9); `ModelArea` refresh **again** on `Changed` 3.3-6.1; `PlanCanvas.UpdatePlan` 2.3-3.8;
  `ElevationView.Update` 0.8-1.1.
- **Broadcast 2:** the same `ModelArea` refresh twice (3-8 each, 7.26 MB each, of which `Setup.RefreshFromSession`
  3.66 MB), panes 3.6-5.1, plan 1.8-3.8, elevation 0.7-1.0. The assessment changes no pane input except the mode bar.
- **Render** (split run): `SectionCanvas` 9.0 then 3.3, `PlanCanvas` 2.9 then 4.2, the two `ElevationView` overlays
  5.0 then 5.4. The plan and elevation views re-render for a section step.
- **`WorkbenchController.Planform`:** 33 reads in the turn (24 in a nudge landing), each parses the source and builds a
  `PlanformView`: 14-24 ms and 31 MB of the turn. 18 of the 33 are in render (`PlanCanvas.RenderScene`,
  `ElevationView.RenderOverlay`/`LayerFor`/`SideSections`), the rest in `PlanCanvas.UpdatePlan`, `BrowserPane.BindRails`
  (via `CurveFor`), `ElevationView.Update` and `PropertiesPane.BindNow`.
- **GC:** 91 MB allocated on the UI thread per turn; 11-12 gen0 and 0-2 gen1 collections, 0 gen2; paused 9-12 ms
  (inside the parts above). **JIT:** 6.1-6.3 ms (110 methods) in the first release only; 0 after.

## 4. The floor
- **In the section editor's own sources** the turn holds ~24 ms: the editor bind 7.4, `SectionCanvas` render 9.0 + 3.3,
  the strip's step report 4.3-5.8. Removing all of it leaves ~53 ms median and ~90 ms worst: **50 ms cannot be met in R2's
  scope.**
- **With `Planform` memoized** (out of scope, a registered follow-up; an uncommitted probe keyed by the source bytes'
  reference, mode and generation; 3 quiet runs at 0.28, 0.44, 0.25): worst 76.47, 77.11, 91.99 ms; median turn 58-66 ms;
  allocation 91 -> 60 MB, gen0 12 -> 8. Still over 50 ms.
- **What holds the rest:** two broadcasts and two layout+render passes in one turn; `ModelArea` refreshing twice per
  broadcast (it subscribes `Changed` and `SectionChanged` to one handler and `NotifySection` raises both); the plan and
  elevation views rebuilt and re-rendered for a section-only change; and the first-release JIT (6 ms). The levers sit in
  `WorkbenchController.cs` (broadcast shape, `Planform`), `ModelArea`, `ShellHost`, `PlanCanvas` and `ElevationView`,
  outside R2's ownership. The decision request in section 5 carries them.
- The "~53 ms median, ~90 ms worst" without the editor's 24 ms is arithmetic over the measured parts (Inferred: it
  assumes the other parts do not change when the editor's work goes). The memo numbers are measured.

## 5. Decision request
`req-01M9A0VJM7CXW76HJ1CAMPK18T` to `claude-followups2-owner` (deadline 3600 s). Options: **A** keep the known-failures
line, commit the attribution, and register follow-ups for one broadcast per section landing with a single `ModelArea`
refresh, and for plan/elevation not rebuilt on a section-only change, beside the registered `Planform` memo; **B** a seam
on `WorkbenchController.cs`, `ModelArea`, `ShellHost`, `PlanCanvas` and `ElevationView` for R2 to do the memo and the
single broadcast now; **C** an operator ruling on the budget (C9: a budget change needs its own ruling). Recommendation
A. Fallback at the deadline: A, provisionally.

## 6. Rings (e8d1b40f, main's code; `rings.sh` beside this note)
| ring | exit | SectionReleaseFreeze worst ms (load) | counts |
|---|---|---|---|
| 1 | 0 | 56.74 (0.69) LISTED-FAIL | pass 103, fail 1, miss 0 |
| 2 | 0 | 57.82 (1.12) LISTED-FAIL | pass 103, fail 1, miss 0 |
| 3 | 0 | 50.30 (0.32) LISTED-FAIL | pass 103, fail 1, miss 0 |

In a ring the process is warm (other checks ran first), so the worst block is 35-45 ms lower than alone (88-98 ms,
cold: first-release JIT and first render). The ring value is near the budget; the alone value is not. An owner choosing
a lever should read both: a memo might clear the ring (Inferred) and would not clear the alone rule (measured, section 4).
`bash tools/readiness-ring.sh --self-test`: 23/23 cases PASS.

## 7. Known failures, gates
- `tests/readiness-known-failures.txt` is unchanged: the line stays (not cleared), so the pin in
  `tools/readiness-ring.sh` stays 1.
- No product or test source changed on this branch; every probe was reverted before the commit (`git status` shows only
  this folder and the register).
- `bash tools/run-tests.sh` on e8d1b40f: `TESTS-GREEN 427 s` (Core 1090 passed, 7 skipped; Desktop 1052 passed,
  1 skipped; Analysis 383 passed, 1 skipped; Cli 51 passed, 1 skipped; Python 16 ran; 0 failed).
- `python tools/check-docs.py`: passed.
