---
id: proof-track-y-fidelity
title: "Proof - track Y: held-frame baseline, T_TC_09, SectionReleaseFreeze clearance"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, testing, desktop, readiness, flake]
links:
  - { to: coordination-memo-estimates-flake-followups, rel: implements }
  - { to: proof-track-s-planform-broadcast, rel: relates-to }
  - { to: proof-track-t-free-frame, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track Y's evidence: the rules written before the runs, the held-frame baseline reproducer and its fix, the T_TC_09
  mechanism, and the SectionReleaseFreeze clearance runs.
---
# Track Y - test fidelity

Plan: `docs/coordination/memo-estimates-flake-followups.md`, track Y, conditions E9-E11. Base: main `c94e55ec`.
Release builds only; alone on the machine; logs in the session scratchpad, never under `.tmp-tests/`.

## 1. Rules (written before any run)

### 1.1 SectionReleaseFreeze clearance (item 3, E11)
- **Run.** Rebuild Release, then `bash docs/proof/track-s-planform-broadcast/alone.sh freeze 3
  Readiness_SectionReleaseFreeze_Under50Ms --readiness` (track S's script, unchanged; `S_OUT` set to the scratchpad).
- **Load.** A run is quiet when its load (the check's `READINESS-LOAD` line, or the load in its FAIL line) is below 3.0
  (Ruling 298). A run at or above 3.0 is recorded and counts neither for nor against.
- **Each alone run quotes its ms value and its load** (E11).
- **Cleared** only when 3 of 3 consecutive quiet alone runs print `PASS Readiness_SectionReleaseFreeze_Under50Ms` with
  the worst release block at or under 50 ms, **and** 3 rings of `bash tools/readiness-ring.sh` with the line removed each
  exit 0 **and** each quote `PASS Readiness_SectionReleaseFreeze_Under50Ms` (exit 0 alone does not show the check ran).
- **Any quiet FAIL means not cleared.** No re-run clears a FAIL. Not cleared: the line stays in
  `tests/readiness-known-failures.txt`, the pin in `tools/readiness-ring.sh` stays 1, and the runs are quoted here.
- **Cleared:** remove the line, set the pin 1 -> 0, and `bash tools/readiness-ring.sh --self-test` must be green.
- **The measurement is fixed (C9).** No timed region, sample count, budget or load gate changes in this track.

### 1.2 Held-frame baseline (item 1, E9)
- Red first: a check that holds the drag's surface builds on the pool until the first held frame, then lets them go, fails
  on main every run (3 of 3), its FAIL line quoted with the SHA.
- Green: the baseline waits for the builds requested up to the end of held frame 1 (`WhenSurfaceSettledAsync`) before it
  is read. The baseline cannot be read before held frame 1, because a frame is known to be held only after it runs; the
  check is about the held frames after the first, as before. Nothing requested from held frame 2 on is waited for.
- The closing count waits for every build requested so far to land, so a held frame that requests one is counted.
- Mutant (E9): held frame 2 requests a surface build. It must turn the check red; it is reverted, never committed.

### 1.3 T_TC_09 (item 2, E10)
- At most 20 tool calls. Without a red reproducer neither the check nor its source changes; the instance is registered
  with its mechanism marked Inferred.
