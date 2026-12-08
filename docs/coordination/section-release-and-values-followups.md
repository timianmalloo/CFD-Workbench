---
id: coordination-section-release-and-values-followups
title: "Coordination plan - section release under 50 ms, and the Values result arrays"
type: plan
status: complete
owner: "@claude-followups3-owner"
tags: [coordination, worktrees, desktop, performance]
links:
  - { to: coordination-channel-cache-followups, rel: depends-on }
  - { to: spec-rounded-wing-tips, rel: implements }
review-by: "2026-12-22"
summary: >-
  Two serial tracks. AA re-attributes the section-release turn on current main and cuts it under the 50 ms readiness budget
  without a product lever, clearing the last listed readiness failure. AB removes the 6.9 MB of Values result arrays per
  free frame through a value-only Core entry point.
---

# Coordination plan - section release and the Values arrays

**Scope:** two rows of the "Follow-ups (next plan)" table in `docs/coordination/channel-cache-followups.md`:
- **`SectionReleaseFreeze`:** it runs 59–83 ms alone (track Y) against 50 ms (Ruling 298). This is the one line left in `tests/readiness-known-failures.txt` (Ruling 302).
- **The `Values` result arrays:** 6.9 MB per free frame (track X; a `Placement.cs` `ChannelEvaluator.Dot` seam).

**Not in scope:**
- **Product levers** (UI-thread priority, GC mode) and **budget changes:** these are operator calls (Ruling 300).
- **The draft half of the cache keys:** there is no reproducer yet.
- **`T_TC_09`:** there is no reproducer yet.
- **The `wpr` capture:** operator only.
- **The cube flake.**
- **The cross-OS defect.**

## Layer state
This is the same layer as plans 4 and 5, read back at each of their joins (five joins, 2026-12-08):

| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | derived and register files are covered |
| merge driver | effective - coord-regen, coord-register, defect-register | derived files regenerate and registers union-merge at every join |
| leader | `claude-followups3-owner`, reclaimed at each join | renew every 100 s; loop the renewal during joins |
| requests | 0 open | nothing pending |
| harness | claude edit boundary: enforcing (spike S5) | Claude sub-agents are qualified |

The layer is installed once, in the primary checkout, and each worktree inherits it.

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/*`, `docs/docs-index.js` | derived | coord-regen | none |
| `docs/audit/*.jsonl`, `.agents/log/*.jsonl`, `docs/lessons/defect-classes.md` | register | union | none |
| `docs/notes/rulings.md` | authored | owner only | owner only |
| `tests/readiness-known-failures.txt`, `tools/readiness-ring.sh` pin | authored | AA | one owner |
| `src/CfdWorkbench.Desktop/*` (broadcast shape, `ModelArea`, `ShellHost`, `PlanCanvas`, `ElevationView`, `SectionEditorView`) | authored | AA | one owner |
| `src/CfdWorkbench.Core/Placement.cs` (`ChannelEvaluator`), `ConstrainedFit.cs` `SplineBasis` | authored | AB (Core seam granted here, as for Ruling 304) | one owner |

**Guards** (jointly satisfiable):
- the readiness step (104/0);
- `GestureFanoutTests`;
- the pane-refresh checks (`T_TC_PaneRefresh_*`);
- the perf ceilings (14.2 / 138.1);
- the memo and cache by-content checks (`Planform_*`, `Channels_*`, `Sections_*`);
- the SETTLE scan;
- Core goldens;
- the captured-drag comparison (track Q).

## Tracks
The common rules of plans 4 and 5 apply:
- one `csharp-developer` sub-agent per track, alone on the machine, Release only;
- red first, with the line and SHA quoted;
- rules written before the runs;
- `--help` before each CLI;
- `check-docs` gates every commit with `&&`;
- the full gate is green before close;
- a check this breaks is measured with a probe before anything changes (track Z3).

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **AA. Section release under 50 ms** | the Desktop files in the classes table; `tests/readiness-known-failures.txt`; the ring's pin; Desktop test files | main 55c49e83 | T2 | 0 | ≤100 calls, ≤300k tokens, ≤3 h | **1. Rule first:** clearance is 3 of 3 quiet alone runs ≤ 50 ms at load < 3.0, plus 3 rings each quoting the check's PASS line (Y's rule).<br>**2. Re-attribution on current main** with R2's method (`docs/proof/track-r2-section-release/README.md` §3: parts timed contiguously so they sum to the turn; 3 quiet alone runs). Name what is left after S and S2 and the Z caches.<br>**3. Cut** the largest part that does not need a product lever. Candidates from R2 §4: the second broadcast at the assessment landing, the plan and elevation re-render for a section-only change, and the pane refresh on `Changed` for a section step. **Each cut has a fidelity check, red first, that every surface it skips shows the same content as a fresh build after the turn**, and a count check (refreshes or renders per turn) that is red on main.<br>**4. Clear** per rule 1: remove the line and set the pin 1 → 0, with `--self-test` green. If not cleared, quote the runs; the line stays.<br>**5.** Perf ceilings green. Readiness ring exit 0. TESTS-GREEN. Register entries. Closing audit entry.<br>**Test Architect conditions (verbatim; they override 1–5 where they differ):**<br>**G1** AA owns the Desktop test files, but its cell leaves out Y §1.1's "consecutive", "no re-run clears a FAIL" and the C9 clause. Exit adds: Y §1.1 quoted in full. `git diff 55c49e83` is empty over `SectionEditorTests.cs:1953-2029`, `MarkLoad`, `LoadSince`, `FrameBudgetVerdict` and `ReadinessGate*`. No change to runtime config: GC or tiering settings in the csproj, `LatencyMode`, thread priority. The work stays synchronous (Ruling 292). Every alone run is quoted, including MISS runs.<br>**G2** `Settle` (:1963) returns on the turn the assessment lands. Work moved to a later post or timer is never timed. Exit adds: a scratch drain probe, 3 quiet runs before and after the cut, timing from release to idle plus 1 s, so it spans the 250 ms surface timer. The longest drain turn must be ≤ 50 ms. Total UI-thread ms must fall by more than the "before" spread. The count check counts from release to idle, not per turn.<br>**G3** Eight types subscribe to `Changed` (`ElevationView`, `MainWindow`, `ModelArea`, `PlanCanvas`, `Setup`, `NativeMenuBuilder`, `ShellHost`, `Sweeps`). Two subscribe to `SectionChanged`. `NotifySection` has 8 callers. `Notify()` also runs `RequestSurfaceIfChanged`. `SideSections` and `SliceSection` read `Surface`, so they depend on section content. Exit adds: a table at 55c49e83 listing every subscriber, whether it reads section-dependent state, and the property it reads. A surface is skipped only when its input key is unchanged, never because of which event raised the change.<br>**G4** On main nothing is skipped, so the fidelity check passes there. It can only go red against a mutant. Exit adds: a non-vacuity assert per surface. Either the surface's fresh build differs before and after the step, or its input key is equal and the surface is declared section-independent. The comparison runs after the surface has landed. Each mutant below has its red quoted, is killed, and is reverted: M1 always skip; M2 skip by origin, exercised on a step, an undo, a nudge key-up and a finish; M3 no surface request on the skipped path; M4 work deferred instead of skipped; M5 the mode bar is not updated at the landing; M6 the Undo menu or the title is stale.<br>**G5** Exit adds: every expected count changed in `GestureFanoutTests` or `T_TC_PaneRefresh_*`, with its old value, new value and the probe that measured it. No `==` is loosened to `>=`. | sub-agent, own worktree; alone on the machine |
| **AB. `Values` result arrays** | `src/CfdWorkbench.Core/Placement.cs` (`ChannelEvaluator`), `ConstrainedFit.cs` `SplineBasis` (a new value-only entry point, as in Ruling 301), `tests/CfdWorkbench.Core.Tests/*` for the new checks | AA joined | T2 | 0 | ≤80 calls, ≤250k tokens, ≤2.5 h | **1.** Re-attribute on T's frame and wing (X's method).<br>**2.** The cut, red first with an allocation check. The return contracts are unchanged (X's E6).<br>**3.** X's proofs: `DoubleToInt64Bits` bit identity over every basis row; NaN-poison check; barrier check at ≥8 threads × ≥50 iterations with the shared-static mutant killed; the captured drag with 0 differing lines; Core goldens unchanged.<br>**4.** 3 quiet `--perf-ceilings` runs before and after; claim only a gain larger than the "before" spread; ceilings unchanged.<br>**5.** Readiness ring exit 0. TESTS-GREEN. Register entries. Closing audit entry.<br>**Test Architect conditions (verbatim):**<br>**G6** Bit identity per basis row does not catch a change in summation order if the dot product is fused. Exit adds: `ChannelEvaluator.Value` and `Parameter` compared by `DoubleToInt64Bits` with a copy of main's `Dot` held in the test. Cover every channel of every example foil, on a dense η grid that includes both ends and the knot values. `ChannelEvaluations` stays unchanged.<br>**G7** Exit adds two mutants: a loop bounded by the buffer's length instead of degree + 1, run with wings of mixed degree on one thread; and the poison aimed at AB's real buffer source (stackalloc or thread-static). Exit adds: the main value quoted failing the new allocation limit. | sub-agent, own worktree; alone on the machine |

**Who rules:** `claude-followups3-owner` rules into `docs/notes/rulings.md`. A Core seam outside AB's row needs a request.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| AA, then AB | both are timing tracks: run together, each one's load spoils the other's timings (Ruling 298). AA first because it clears a failing budget | owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| AA -> owner | a product lever or a budget change | refused while the operator is offline (Ruling 300); recorded for the morning |
| AB -> owner | any Core edit outside its row | owner grants it |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| AA and AB in parallel | timing contention (Ruling 298) |
| the draft-key accessor | no reproducer; a Core change without a red |
| `T_TC_09` | no reproducer within Y's 20-call cap |

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | Test Architect review; apply its conditions word for word | 1 agent | the floor |
| 2 | Commit the plan | 1 call | |
| 3 | AA: worktree, dispatch, verify, join | about 3 h | the last listed readiness failure |
| 4 | AB: worktree, dispatch, verify, join | about 2.5 h | perf |
| 5 | Planned vs actual, audit, memory; push | small | close |

## Gate record
**Test Architect** (Adversary), 2026-12-08: **BLOCK** until G1–G7 are in the AA and AB cells word for word (done). After that it waits on the Proof Pack.

**Blockers:**
- **G1 (Verified):** the clearance rule left out Y §1.1's clauses, and nothing stopped the check, the load gate or the runtime config from being changed.
- **G2 (Inferred):** `Settle` stops timing at the assessment landing, so work moved to a later post or timer would go untimed.
- **G3 (Verified):** there are 8 `Changed` subscribers, and `SideSections` and `SliceSection` read section content through `Surface`.
- **G4 (Inferred):** a fidelity check cannot go red on main, where nothing is skipped; it needs non-vacuity asserts and mutants.

**Majors:**
- **G5:** an expected count that changes must show its old and new value and the probe that measured it.
- **G6:** a fused dot product can change the summation order.
- **G7:** mutants for mixed degrees and for the real buffer source.

**Residual risk:**
- `nudge_block_ms` is printed but not gated.
- Whether `RunJobs()` drains Background-priority jobs was not checked (Flagged).
- All timings come from one ARM64 laptop.
- A timing clearance is statistical, not a proof.

## Planned vs actual
Executed 2026-12-08 by `claude-followups3-owner` under the operator's overnight authorisation.

| track | planned | actual | outcome |
|---|---|---|---|
| AA | ≤100 calls; a cut and clearance | 57 calls; 14:08–14:22Z; **no cut** | **Re-attribution on current main:** 3 quiet alone runs, all FAIL (69.39, 118.47 and 93.12 ms). The drain probe's longest turn was 58.9–64.1 ms, and nothing was deferred past idle.<br>**After the memo and the caches,** plan and elevation cost about 0.6 ms to update and 3 ms to render.<br>**The floor:** the keyed sub-cuts sum to 8–14 ms, and the unskippable rest is 48–60 ms (Inferred, arithmetic over measured parts). Clearing 50 ms needs an operator lever or a budget change.<br>**Ruling 306** (provisional): the line stays. Joined as docs only |
| AB | ≤80 calls | 64 calls; 14:24–14:50Z | **The cut:** `SplineBasis.Combine` keeps the basis triangle on the stack. Channel calls now allocate 0 bytes, down from 635,008.<br>**Memory:** the free frame went from 38.78 to 31.55 MB, and GC from 6.81 to 6.10 ms per frame.<br>**Bit-identical:** 80,697 etas over 63 channels against main's `Dot`, plus basis rows, the poison check, the barrier check, the captured drag and the goldens. The owner checked the diff: terms outside the span are ±0, added from +0 in the same order.<br>**Free p95:** no gain claimed |

**What the plan got wrong:**
- **AA assumed a cut existed.** The plan should have asked for the floor first, as R2 §4 did. A floor of 48–60 ms against a 50 ms budget is the finding.
- **G3's counts were wrong:** 7 call sites, not 8; 6 subscriber types, not 8. AA corrected them in the code.

**What paid:**
- **G1** kept AA from passing by changing the gate.
- **G6** proved bit identity across summation order.
- **G7's thread-static variant** gave the bounded-loop mutant a real kill.

## Follow-ups (next plan)
| item | evidence | priority |
|---|---|---|
| **Section release, 50 ms:** choose a lever (async deferral of the "Checking…" refresh, GC config) or a budget change | AA, Ruling 306 | **operator** |
| The keyed sub-cuts in a release (3 model-area refreshes, 2 pane refreshes, 2 plan updates and 4 elevation updates; about 8–14 ms) | AA §3 | perf |
| `Evaluate`'s jet arrays in `MaxOrdinate`, 1.2 MB per frame | AB | perf (small) |
| The draft half of the section and channel keys | Z2 | correctness, once a reproducer exists |
| `T_TC_09`: pump until the landing is posted | Y | test fix |
| The elevated `wpr` capture | U | **operator** |

## Status
| Completed | Remaining | Best next action |
|---|---|---|
| AA joined (docs only; Ruling 306); AB joined with every gate green | push main | push |
