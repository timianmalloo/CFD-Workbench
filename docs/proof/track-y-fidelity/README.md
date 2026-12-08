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

## 2. Item 1: held-frame baseline (red `3f88f603`, green `f556caba`)
- **Seam.** `HeldSurfaces` (test-only, `TipCornerDesktopTests.cs`) is the product's pool build, except that after the press
  every build waits on a gate; the first held frame lets them all go. A build the moving frames requested is therefore in
  flight across the baseline every run. `WithShell` takes an optional `SurfaceCompute`. The fixture fails if no build was held.
- **Red on main's check, 3 of 3:** `FAIL T_TC_10_PlanHeldFramesBaselineOutlastsABuildInFlight InvalidOperationException:
  27 held frames after the first refreshed the panes 0 times and drew 2 surfaces, expected 0 and 0`. The unheld
  `T_TC_10_PlanHeldFramesDoNoViewWorkAndReleaseAtTheLimit` passed in the same runs.
- **Green, 3 of 3** (both checks PASS): at held frame 1 the baseline pumps `controller.WhenSurfaceSettledAsync()` before it
  is read, so it covers only builds requested up to then (E9). The closing count pumps it again, so a later request lands
  before it is counted. No product change.
- **Mutant (E9), killed and reverted:** in `WorkbenchController`'s held-frame return (`if (unchanged) return;`), the first
  unchanged frame (held frame 2) called `IssueSurface(draft.Bytes, "preview", draft.Generation)`. Both checks failed:
  `27 held frames after the first refreshed the panes 0 times and drew 1 surfaces, expected 0 and 0`. Not committed.

## 3. Item 2: T_TC_09 (no reproducer; register only)
- **Mechanism, Inferred from the code:** `Ready` pumps the facts task (`controller.TipCornersReady`), then runs `Settle`'s
  fixed 10 dispatcher passes. The pane learns the facts only through `facts.ContinueWith(... OnUiThread(...
  TipCornersChanged))` (`WorkbenchController.cs:4164-4165`): a second pool work item, then a `Post`. If that item has not
  run when the passes end, `PropertiesPane.RefreshTipCorners` (`PropertiesPane.axaml.cs:311`) has not rebuilt the Tip group,
  and `tip:le-corner` is not yet `Locked` / `Set by Round tip`. A co-loaded pool makes this likely (1 in 88 logs).
- **Action (E10):** no deterministic reproducer within the 20-call cap, so neither the check nor its source changed. The
  instance is registered under `VIEW-READ-AFTER-A-FIXED-PUMP-WHILE-A-LANDING-HOPS-THE-POOL` with the next control.

## 4. Item 3: SectionReleaseFreeze (not cleared)
Release rebuilt at `f556caba`, then `alone.sh freeze 3 Readiness_SectionReleaseFreeze_Under50Ms --readiness`:

| run | worst release block | load | result |
|---|---|---|---|
| 1 | 59.82 ms | 1.66 | FAIL (quiet) |
| 2 | 59.46 ms | 0.26 | FAIL (quiet) |
| 3 | 83.35 ms | 0.26 | FAIL (quiet) |

Three quiet FAILs, so not cleared (rule 1.1): the line stays in `tests/readiness-known-failures.txt`, the pin stays 1, and
no clearance rings were run. Release-block medians 56.41, 53.77, 64.20 ms; release handler medians 4.41, 4.85, 6.90 ms.
