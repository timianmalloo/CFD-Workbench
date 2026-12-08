---
id: coordination-memo-estimates-flake-followups
title: "Coordination plan - Planform memo consistency under load, estimates allocation, test-fidelity flakes"
type: plan
status: complete
owner: "@claude-followups3-owner"
tags: [coordination, worktrees, desktop, performance, testing]
links:
  - { to: coordination-controller-and-stall-followups, rel: depends-on }
  - { to: spec-rounded-wing-tips, rel: implements }
review-by: "2026-12-22"
summary: >-
  The schedulable follow-ups of the controller and stall plan, as three serial tracks:
  - W: the Planform memo's divergence from a fresh build under load (correctness, first);
  - X: the estimates' 20.5 MB allocation per free frame (Core seam, Ruling 304);
  - Y: test fidelity: the held-frame baseline, the T_TC_09 flake, and clearing SectionReleaseFreeze.
---

# Coordination plan - memo consistency, estimates allocation, flakes

**Scope:** the "Follow-ups (next plan)" table in `docs/coordination/controller-and-stall-followups.md`.

**Not in scope:**
- **The elevated `wpr` capture** of the keyboard-nudge sleeper. It needs the operator (track U).
- **The cube flake.** It waits for a failure with V's diagnostics.
- **The cross-OS rebuild-bytes defect.** The operator said "just record it".
- **Product levers and budget changes.**

The operator is offline. A request that needs the operator takes its reversible fallback as a provisional ruling, marked "pending operator review".

## Layer state
Measured by `coord-core.py doctor` at plan 3's grounding (2026-12-08 05:40Z, 139 s); nothing in the layer changed since except joins, which were read back at each one:

| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | derived and register files are covered |
| merge driver | effective - coord-regen, coord-register, defect-register | derived files regenerate and registers union-merge at every join |
| leader | `claude-followups3-owner`, epoch 27+, reclaimed at each join | renew every 100 s; loop the renewal during joins |
| requests | 0 open after Rulings 303–304 | nothing pending |
| harness | claude edit boundary: enforcing (spike S5) | Claude sub-agents are qualified |
| doorbells | not recorded | delegation is by sub-agent with the result returned |

The layer is installed once, in the primary checkout, and each worktree inherits it. Every track runs `coord doctor` in its tree (about 140 s, in the background).

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html`, `docs/docs-index.js` | derived | coord-regen | none |
| `docs/audit/*.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | coord-register union | none |
| `docs/lessons/defect-classes.md` | register (append-only) | defect-register | none |
| `docs/notes/rulings.md` | authored | owner only | owner only |
| `src/CfdWorkbench.Desktop/WorkbenchController.cs` | authored | W, then Y | serial handover |
| `src/CfdWorkbench.Core/WingEstimates.cs`, `ConstrainedFit.cs` (`SplineBasis`) | authored | X (Core seam granted by Ruling 304) | one owner |
| `tests/readiness-known-failures.txt` and the pin in `tools/readiness-ring.sh` | authored | Y | one owner |
| Desktop and Core test files | authored | passed along the spine | serial handover |
| `tools/run-tests.sh`, `join.json`, CI | authored | nobody | refused |

**Guards over shared surfaces:**
- the readiness step: exit 0, with only the listed line allowed to fail;
- the SETTLE scan: 164 notes;
- `GestureFanoutTests`;
- the perf ceilings: held 14.2 ms, free 138.1 ms, lowered only, by Ruling 304's rule;
- `Planform_SectionReleaseTurns_OneBuildPerKey`;
- `Planform_ReadOffTheUiThread_BuildsFreshNotTheMemo`.

They are jointly satisfiable. No track widens a scan.

## Tracks
Every track has these in common:
- **Agent:** a `csharp-developer` Claude sub-agent, alone on the machine, in its own worktree. Release only.
- **Logs** go to scratch, never under `.tmp-tests/`.
- **Budgets** are counted as the harness counts them. At 80 %, stop, commit and report.
- **Each change is red first,** with the red line and SHA quoted.
- **Timing rules are written before the runs.**
- **C9:** the measurement itself is fixed.
- **Every CLI is run with `--help` first.** Plan 3's agents mis-used `coord-decide request` and `audit-log`.
- **Commit messages say only what happened.**
- **Docs** go in a `docs/proof/<track>/` note (Markdown and scripts). `check-docs` gates each commit with `&&`.
- **Close:** the full `run-tests.sh` green, and the closing audit entry with `audit-log.py append`.
- **Decision requests** go to `claude-followups3-owner`.

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **W. Planform memo consistency under load** | `src/CfdWorkbench.Desktop/WorkbenchController.cs` (the memo, its key, `Inspection` updates, `Notify` sites); `SectionEditorTests.cs` (the memo checks); `TipCornerDesktopTests.cs` (the pane-refresh check) | main 8508d850 | T2 | 0 | ≤110 calls, ≤350k tokens, ≤3.5 h | **1. Reproduce deterministically.** U saw `Planform_MemoEqualsFreshBuild_ByContent` fail once under load: `add station (in broadcast): memo 1119F2726486 != fresh BC8BE788EB8B`. A stored accepted view keeps its key while the session's accepted source moves before `Inspection.Authored.Binding.SourceHash` follows (Inferred). Build a test seam that holds that window open, for example by delaying the `Inspection` update after the session commits, and make the divergence fail every time on main. Quote it.<br>**2. Decide which view is correct, in writing, before fixing.** List every reader of `Planform` during that window and what each shows on main before the memo (the getter read the live session) and with the memo (it shows the bytes `Inspection` names). State whether a mixed state is possible. Is the window always closed by an `Inspection` update followed by a `Notify`? Prove it with file:line for every path, including a refused and a failed commit.<br>**3. Fix.**<br>- (a) If a stale view can persist past the window, or be shown with a mismatched `Inspection`: the key must capture the session's current accepted identity, so a moved session misses. Show that this does not reintroduce a session read per access (`T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged`, Q's reads budget).<br>- (b) If the memo is consistent with `Inspection` and the window always closes: the check compares against a build from the bytes `Inspection` names. Add a check that the window closes with a `Notify`. A mutant that drops that `Notify` is killed.<br>Either way the deterministic reproducer is green, and a mutant restoring the faulty shape is killed.<br>**4. Under load.** Run U's gate-shaped reproducer (`docs/proof/track-u-stall-wait/urun.sh`) for 10 runs, quoting any memo or pane-refresh FAIL. Rule written first: 0 memo FAILs in 10. Run `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` in each. If it fails, find its mechanism (its frame-9 session reads) with file:line, and fix it red first if it is S2's code.<br>**E1 (W.1).** The reproducer drives the production broadcast that fired inside the window in U's run 6, named with file:line. A `Notify`, `Changed` or `SectionChanged` raised by the test does not count. Quote the red line and the SHA.<br>**E2 (W.2).** The path list includes:<br>- the stale-version return at :4242 with the `finally` Notify at :4264;<br>- the pool `Apply` at :3806;<br>- `RefreshAcceptedAsync` at :5068;<br>- `Inspection = null` at :5015;<br>- the unguarded `(CommitOutcome.Committed)` cast at :4245 when the action returns `Refused`.<br>For each path, a deterministic check asserts that after quiescence `Inspection.Authored.Binding.SourceHash` equals the session's accepted hash. The :4242 path gets its own reproducer: bump `stateVersion` during the await and let the action commit.<br>**E3 (W.3).** Choose (b) only if E2 passes on main for every path and every subscriber of the E1 broadcast reads through `Inspection`. Otherwise choose (a). In both cases the settled-row `Compare("")` keeps the live-session oracle; the `Inspection`-bytes oracle applies only to in-broadcast compares. The killed mutants are "delete `Inspection =` at :3806" and "delete it at :4243". A Notify-drop mutant masked by a `finally` Notify does not count.<br>**E4 (W, guards).** The guard is named `Planform_SectionReleaseTurns_OneBuildPerKey`.<br>**E5 (W.4).** The 10 load runs are a smoke check (the base rate was 1/17). The proof is E1–E3. The note claims no fix "under load". | sub-agent, own worktree; alone on the machine |
| **X. Estimates allocation** (Ruling 304) | `src/CfdWorkbench.Core/WingEstimates.cs`; `src/CfdWorkbench.Core/ConstrainedFit.cs` (`SplineBasis` only); `tests/CfdWorkbench.Core.Tests/WingEstimatesTests.cs` | W joined | T2 | 0 | ≤90 calls, ≤300k tokens, ≤3 h | **1.** Attribute the 20.5 MB per free frame inside `WingEstimates.From`: arrays per evaluator call, the `ndu` triangle, quadrature buffers and closures. Parts sum within 10 %.<br>**2.** Cut the dominant allocation, red first by Q's allocation check (`one estimate allocated N bytes`, lower its limit to the new value + 25 %). Use a stack or a pooled buffer, owned and never shared across threads (Analysis and Cli call `From` concurrently).<br>**3.** Bit-identical: Q's and Ruling 301's proofs re-run, `Values == Evaluate(...).N` over the example wings, captured-drag estimates against main with 0 lines differing, and Core goldens unchanged. Add a concurrency check: N threads calling `From` on different wings give the same bits as serial calls.<br>**4.** 3 quiet `--perf-ceilings` runs before and after, with `p95.py`. Report estimates p95, GC pause per frame and free p95; claim only a gain larger than the "before" spread.<br>**E6 (X.2).** The return contracts of `SplineBasis.Values` and `Evaluate` do not change. Any buffer reuse goes through a new entry point that only `WingEstimates` calls. The tests of the existing callers stay unchanged and green.<br>**E7 (X.3).** Compare bits with `BitConverter.DoubleToInt64Bits` and write captures with `"R"`. A poison check rents oversized buffers, fills them with NaN and returns them, then calls `From`. The result must be bit-identical, and every loop is bounded by the logical length.<br>**E8 (X.3).** The concurrency check starts ≥8 threads at a barrier and runs ≥50 iterations, on the same wing and on mixed wings. A mutant that makes the buffer a shared static is killed, with the red quoted. If any work leaves the calling thread, allocation is measured with `GC.GetTotalAllocatedBytes(true)`. Attribution uses the same frame and wing as the 20.5 MB figure. | sub-agent, own worktree; alone on the machine |
| **Y. Test fidelity** | `TipCornerDesktopTests.cs` (the held-frame baseline); the `T_TC_09_PaneRefusalUseMaxAndRoundTipReadOnly` check and the source it names; `SectionEditorTests.cs` (run only); `tests/readiness-known-failures.txt`; the pin in `tools/readiness-ring.sh` | X joined | T1 | 0 | ≤70 calls, ≤250k tokens, ≤2.5 h | **1. Held-frame baseline** (`HELD-FRAME-BASELINE-BEFORE-AN-IN-FLIGHT-BUILD`). A test seam holds a surface build in flight across the baseline, and the check fails every time on main (quote it). Then the check waits for the in-flight build to finish before taking its baseline, or counts surface requests instead of finished builds. The reproducer is green, and held frames still do no view work.<br>**2. `T_TC_09` flake** (`tip:le-corner must be read-only 'Set by Round tip' under Round tip`, 1 in 88 logs). Read the check and the code it drives, and write down a mechanism with file:line. If a deterministic reproducer is cheap, fix it red first. Otherwise register the instance with the mechanism marked Inferred. Do not spend more than 20 calls.<br>**3. Clear `SectionReleaseFreeze`.** Use track S's rule: 3 of 3 quiet alone runs ≤ 50 ms (load < 3.0) plus 3 rings. If met, remove the line (pin 1 → 0, self-test green). If not, quote the runs; the line stays.<br>**E9 (Y.1).** The wait covers only the builds requested before held frame 1. A mutant in which held frame 2 requests a surface build is killed.<br>**E10 (Y.2).** With no red reproducer, change neither `T_TC_09` nor its source. Register the instance only.<br>**E11 (Y.3).** Each alone run quotes its ms value and its load. Each ring quotes `PASS Readiness_SectionReleaseFreeze_Under50Ms`, because exit 0 alone does not show the check ran. | sub-agent, own worktree; alone on the machine |

**Who rules:** `claude-followups3-owner` rules into `docs/notes/rulings.md`. Budgets and product levers go to the operator. Tonight they take the reversible fallback, provisionally.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| one track at a time | W, X and Y measure on one laptop (GO5c); W and Y share `WorkbenchController.cs` and the Desktop test files | owner |
| W first | a correctness defect in pushed code outranks performance and test hygiene | owner |
| X before Y | Y's freeze clearance and baselines measure frames whose cost X changes (GO5a) | owner |
| each join | `conductor-join.py` runs the full gate and the readiness step | owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| X -> owner | Core edits beyond `WingEstimates.cs` and `SplineBasis` | owner grants it |
| W -> owner | any Core edit (for example a session event that names the accepted identity) | owner grants it |
| any -> owner -> operator | a budget or a product lever | provisional ruling tonight |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| The `wpr` capture | it needs administrator rights; the operator must run it |
| A cube-flake fix | there is no failure yet with V's diagnostics |
| X and Y as one track | X is Core and allocation work; Y is Desktop test fidelity. One session would mix subsystems and overrun |
| Any parallel pair | fails GO5(c): one laptop, and timing evidence |

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | Test Architect review; apply its conditions word for word | 1 agent | the hard-veto floor |
| 2 | Commit the plan, with `check-docs` gating | 1 call | clean checkout for joins |
| 3 | W: worktree, dispatch, verify, join | about 3 h | correctness first |
| 4 | X | about 2.5 h | |
| 5 | Y | about 2 h | |
| 6 | Planned vs actual, audit, memory; push main | small | close |

## Gate record
**Test Architect** (Adversary, 2026-12-08): **BLOCK** with conditions E1–E11, all written into the track cells word for word.

| condition | track | what it requires |
|---|---|---|
| E1 | W | the reproducer drives the production broadcast, not one raised by the test |
| E2 | W | every path where `Inspection` and the session can diverge, including the :4242 stale-version return; a check after quiescence on each |
| E3 | W | (b) only if E2 holds everywhere; the settled rows keep the live-session oracle; non-equivalent mutants |
| E4 | W | the guard's real name |
| E5 | W | the load runs are a smoke check, not proof |
| E6 | X | no change to `SplineBasis`'s return contract; reuse only through a new entry point |
| E7 | X | bit comparison by `DoubleToInt64Bits`; a poison check with oversized NaN buffers |
| E8 | X | a barrier concurrency check (≥8 threads, ≥50 iterations); the shared-static mutant is killed |
| E9 | Y | the baseline wait covers only builds requested before held frame 1 |
| E10 | Y | no change to `T_TC_09` without a red reproducer |
| E11 | Y | alone runs quote ms and load; rings quote the check's PASS line |

**Residual risk:**
- Timings come from one ARM64 laptop.
- The readiness step never runs on macOS.
- CI never runs the Desktop harness.

## Planned vs actual
Executed 2026-12-08 by `claude-followups3-owner` under the operator's overnight authorisation. Every track ran alone and was joined through `conductor-join.py`. At each join the readiness step gave 104 PASS and 0 FAIL, and the full gate was green.

| track | planned | actual (session start → join) | outcome |
|---|---|---|---|
| W | ≤110 calls | 142 calls, including a resume; 09:47–10:51Z | **The memo divergence is real.** A deterministic reproducer showed it 3/3, with U's exact digests. A background landing inside the add-station commit window saw the memo serve the old accepted view.<br>**A second defect:** the superseded return at :4242 left `Inspection` stale after quiescence; fixed red first.<br>**The fix:** `AuthoringSession.CurrentAcceptedId` is now in the memo key (Ruling 305).<br>**Load smoke:** 10 runs with 0 memo and 0 pane-refresh FAILs.<br>**Pushed straight after the join**, because it corrected code already on origin |
| X | ≤90 calls | 72 calls; 11:01–11:30Z | **Allocation:** the spline basis triangle moved to the stack. One estimate went from 3.67 to 2.34 MB, and a free frame from 51.0 to 39.1 MB. GC pause went from 7.44 to 6.70 ms per frame.<br>**Bit-identical:** 128,328 rows, the captured drag, the NaN-poison check, and the barrier check at 8 threads × 50; the shared-static mutant was killed.<br>**Frame p95:** the gains are within the spread, so none is claimed |
| Y | ≤70 calls | 57 calls; 11:40–11:59Z | **Held-frame baseline:** fixed. Red was 3/3 and green 3/3, and the frame-2 mutant was killed.<br>**`T_TC_09`:** registered with an Inferred mechanism (a fixed pump against a pool hop); not changed.<br>**`SectionReleaseFreeze`:** 59.8, 59.5 and 83.4 ms alone, so not cleared; the line stays |

**What the plan got wrong:**
- **W's budget** (110 calls) did not allow for a Core seam round trip; it took a resume.
- **X's readiness run** refused a stale exe because a reverted probe build was the newest. The join ran it correctly.

**What paid:**
- **The Test Architect's E2** found the :4242 defect.
- **E3's rule** chose fix (a) on evidence, rather than turning the check into a tautology.
- **E8's barrier check** killed the one dangerous mutant.

## Follow-ups (next plan)
| item | evidence | priority |
|---|---|---|
| `channelViews` is keyed on `SourceKey()` from `Inspection`'s hash (`WorkbenchController.cs:2097-2101`): the same lagging-mirror shape as the memo | W sweep (MEMO-KEYED-ON-A-LAGGING-MIRROR) | **first: correctness** |
| `T_TC_09`: pump until the landing is posted, not a fixed 10 passes, once a reproducer exists | Y | test fix |
| The `Values` result arrays, 6.9 MB a frame (a `Placement.cs` `ChannelEvaluator.Dot` seam) | X | perf |
| `SectionReleaseFreeze` at 59–83 ms alone: the remaining layout and render pass | Y, S | perf |
| The elevated `wpr` capture of the keyboard-nudge sleeper | U | **operator** |
| The cube flake: wait for a failure with V's diagnostics | V | wait |

## Status
| Completed | Remaining | Best next action |
|---|---|---|
| W, X and Y joined, with every gate green. Ruling 305 | push main | push, then the `channelViews` key sweep |
