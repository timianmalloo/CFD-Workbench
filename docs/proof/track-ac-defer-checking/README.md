---
id: proof-track-ac-defer-checking
title: "Proof - track AC: the section step's Checking refresh off the release turn"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, performance, desktop, readiness, section-editor]
links:
  - { to: coordination-section-release-and-values-followups, rel: implements }
  - { to: proof-track-aa-section-release, rel: relates-to }
  - { to: proof-track-y-fidelity, rel: relates-to }
  - { to: proof-track-z-channel-cache, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track AC's evidence for Ruling 307: the rules written before the runs (Y's clearance rule, the G2 drain rule), the
  deferred Checking broadcast, its count, ordering and fidelity checks, the mutants, and the clearance runs.
---
# Track AC - the Checking refresh off the release turn

Ruling 307 (operator, 2026-12-08). Branch `perf/defer-section-checking`, base main `c24c09cc`. Release builds only,
alone on the machine. Logs and probes stay in the session scratchpad; probes and mutants are never committed.

## 1. Rules, written before the runs

### 1.1 Clearance (track Y §1.1, quoted in full)
> - **Run.** Rebuild Release, then `bash docs/proof/track-s-planform-broadcast/alone.sh freeze 3
>   Readiness_SectionReleaseFreeze_Under50Ms --readiness` (track S's script, unchanged; `S_OUT` set to the scratchpad).
> - **Load.** A run is quiet when its load (the check's `READINESS-LOAD` line, or the load in its FAIL line) is below 3.0
>   (Ruling 298). A run at or above 3.0 is recorded and counts neither for nor against.
> - **Each alone run quotes its ms value and its load** (E11).
> - **Cleared** only when 3 of 3 consecutive quiet alone runs print `PASS Readiness_SectionReleaseFreeze_Under50Ms` with
>   the worst release block at or under 50 ms, **and** 3 rings of `bash tools/readiness-ring.sh` with the line removed each
>   exit 0 **and** each quote `PASS Readiness_SectionReleaseFreeze_Under50Ms` (exit 0 alone does not show the check ran).
> - **Any quiet FAIL means not cleared.** No re-run clears a FAIL. Not cleared: the line stays in
>   `tests/readiness-known-failures.txt`, the pin in `tools/readiness-ring.sh` stays 1, and the runs are quoted here.
> - **Cleared:** remove the line, set the pin 1 -> 0, and `bash tools/readiness-ring.sh --self-test` must be green.
> - **The measurement is fixed (C9).** No timed region, sample count, budget or load gate changes in this track.

### 1.2 The drain rule (G2, as Ruling 307 states it)
- AA's scratch drain probe (`Probe_SectionReleaseDrain`) runs 3 quiet times before and 3 after the change. It times every
  `RunJobs` turn from the release to idle plus 1 s, so it spans the 250 ms surface timer and any deferred work.
- **Every drain turn, deferred work included, must be at or under 50 ms.**
- **Total UI-thread ms must not rise by more than the before spread** (AA §2.3: 9.81 ms; this track re-measures its own
  before spread on `c24c09cc` and uses the larger of the two).
- The count check counts from the release to idle, not per turn.

### 1.3 What stays fixed (G1, as Ruling 307 changes it)
`SectionEditorTests.cs` `Readiness_SectionReleaseFreeze_Under50Ms`, `MarkLoad`, `LoadSince`, `FrameBudgetVerdict` and
`ReadinessGate*` are unchanged. No GC, tiering, `LatencyMode` or thread-priority change (Ruling 300). No drag coalescing
(Ruling 292). The only work moved to a later dispatcher turn is the shell broadcast that publishes "Checking…".

### 1.4 A fact measured before the change
`Dispatcher.RunJobs()` with no argument drains a job posted from inside a job **in the same call, at every priority**
from `Normal` down to `SystemIdle` (Avalonia 11.3.14, scratch `runjobs-probe.ps1`; Verified for the dispatcher queue).
The freeze check times one `RunJobs()` call as one turn. So a broadcast posted from the landing job runs inside the same
timed turn of the check, whatever its priority. Prediction, written before the runs: the check's worst block does not
fall by the broadcast's cost; the release turn's own share falls only at the granularity of dispatcher jobs.

## 2. Results (Release, alone, base `c24c09cc` + `5100af24`)

### 2.1 Count check, red on main
`SectionStep_CheckingBroadcast_LeavesTheLandingTurn` on `c24c09cc`: `FAIL ... The landing turn ran 1 pane refreshes; the Checking
broadcast belongs to a later turn (expected 0)`. After the change it PASSes: 0 in the landing turn, 1 after it, and 2 from release to idle (unchanged).

### 2.2 Mutants (each killed and reverted; scratch `mutants.py`)
| mutant | killed by |
|---|---|
| M1 state write deferred too | `LeavesTheLandingTurn`: "did not write and show the Checking state: cursor 0"; the other two time out |
| M2 post never runs | `LeavesTheLandingTurn`: "ran 0 pane refreshes before the assessment (expected 1)"; `(a) posted 1, ran 0, dropped 0` |
| M3 state captured at post time | `DroppedOnceAPublishedState`: "(c) the broadcast showed cursor 2 ... not the latest step" |
| M4 no drop | `DroppedOnceAPublishedState`: "(a) posted 1, ran 1, dropped 0 (expected 1, 0, 1)" |
| M5 deferred for a refused step | `RefusedUndoRedoNoOp`: "(b) after the refusal: posted 1" |

### 2.3 Clearance (Y 1.1): not cleared
| alone run | value_ms | load | verdict |
|---|---|---|---|
| 1 | 56.130 | 0.32 | FAIL |
| 2 | 59.851 | 0.45 | FAIL |
| 3 | 61.412 | 0.28 | FAIL |

Any quiet FAIL means not cleared. The line stays in `tests/readiness-known-failures.txt` and the pin stays 1.

### 2.4 Drain (G2 probe)
| | longest drain turn (3 runs) | total UI-thread ms (3 runs) | panes release0/1/2/nudge |
|---|---|---|---|
| before | 68.76, 63.23, 66.69 | 1188.23, 1184.03, 1177.61 (spread 10.62) | 2/2/2/2 |
| after | 52.75, 53.05, 52.98 | 1144.55, 1153.42, 1191.67 | 1/1/2/2 |

The longest turn fell by 10-16 ms, but every run still has a turn over 50 ms, so the drain rule fails too. Totals did not
rise (largest after 1191.67 is within 3.44 ms of the largest before). In release0 and release1 the assessment published
before the posted job ran, so the job was dropped and the panes refreshed once. Section 1.4 predicted no fall; the
measurement shows a fall, so that prediction was wrong. What still holds the worst turn (from AA 2.2, not re-attributed
here): the step landing (strip report, `ModelArea` refresh with the editor bind), layout, `SectionCanvas` render and GC.
No further cut was made.

### 2.5 Perf ceilings
`T_TC_Perf_PlanHeldDragFrameMeasured` PASS 3 of 3 alone (held p95 8.01, 8.23, 5.32 ms).

### 2.6 Not run in this track (budget stop at 80 calls)
The readiness ring, the full `bash tools/run-tests.sh` and the register entries were not run. No count in
`GestureFanoutTests` or `T_TC_PaneRefresh_*` was changed.
