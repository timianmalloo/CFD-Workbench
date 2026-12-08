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
