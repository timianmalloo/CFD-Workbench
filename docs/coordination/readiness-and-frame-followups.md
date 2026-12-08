---
id: coordination-readiness-and-frame-followups
title: "Coordination plan - readiness control, frame stall, held regression, moving frame, readiness budgets"
type: plan
status: complete
owner: "@claude-followups2-owner"
tags: [coordination, worktrees, desktop, performance, testing]
links:
  - { to: coordination-held-drag-followups, rel: depends-on }
  - { to: spec-rounded-wing-tips, rel: implements }
review-by: "2026-12-21"
summary: >-
  The follow-ups left by the held-drag follow-ups plan, as five serial tracks:
  - N: the readiness ring at each join (Ruling 297), a Windows load source for Ruling 81, and the scan's blind spots;
  - P: the 500 ms frame stall and the held-frame rise since track M;
  - Q: the remaining moving-frame costs;
  - R1: the 3D readiness budgets;
  - R2: the section-release budget.
  One item is struck.
---

# Coordination plan - readiness control and frame follow-ups

**Scope:** the follow-ups in `docs/coordination/held-drag-followups.md`, under "Follow-ups (not started)" and "Follow-ups (new)".

**Not in scope:** the cross-OS rebuild-bytes defect (HASHED-BYTES-PLATFORM-LIBM). The operator said "just record it".

**Ruling 297** (operator, 2026-12-07) decides how readiness rot is controlled: the ring runs at each code join and fails the join on a FAIL.

## Layer state
Measured by `coord-core.py doctor`, primary checkout, 2026-12-07:

| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | `.agents/artifacts.yml` covers the audit views, docs index, logs and requests |
| merge driver | effective - coord-regen, coord-register, defect-register | derived files regenerate and registers union-merge at every join |
| leader | reclaimed by `claude-followups2-owner`, epoch 18 | it had expired 2084 s earlier. Renew every 100 s, and loop the renewal during joins |
| requests | ok - 67, 0 open | nothing pending |
| lease overlap | none | |
| harness | claude edit boundary: enforcing (spike S5) | Claude sub-agents are qualified |
| doorbells | not recorded | delegation is by sub-agent with the result returned |

The layer is installed once, in the primary checkout. Each worktree inherits it, and `coord doctor` in the tree reads that back.

**CI on main 08a71f35:** Windows green and docs green. macOS is red only on `TipCorner_Golden_NotebookRebuildBytesUnchanged`, the recorded cross-OS defect.

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html`, `docs/docs-index.js` | derived | coord-regen | none |
| `docs/audit/*.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | coord-register union | none |
| `docs/lessons/defect-classes.md` | register (append-only) | defect-register | none |
| `docs/notes/rulings.md` | authored | owner only, primary checkout (`coord-decide rule`) | owner only |
| `docs/coordination/join.json`, `tools/*readiness*`, the known-failures file | authored | N | one owner |
| Desktop tests and sources, `src/CfdWorkbench.Core/WingEstimates.cs` | authored | passed track to track along the spine | serial handover |
| `docs/specs/rounded-wing-tips.md` (A7 note) | authored | P, then Q | serial handover |
| `tools/run-tests.sh` | authored | nobody | refused (m12b-points §12.3: the ring stays out of it) |

## Tracks
Every track has these in common:
- Logs go to the session scratch folder, never `.tmp-tests/` (`run-tests.sh:27` clears it).
- Budgets are counted **as the harness counts them**. At 80 % of the budget, a track commits what is done and reports.
- Each change is red first, with the red line quoted and its commit SHA.
- There is a `docs/proof/<track>/` note (Markdown and scripts only; `docs/` is near the 100-HTML-page cap).
- The full `run-tests.sh` is green, and the closing audit entry is committed.

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **N. Readiness control, Windows load source, scan blind spots.** It runs as **N1**, then **N2**, each joined:<br>- **N1** (≤90 calls): item 1 with C3's self-test and mutants, C4, and the CI step. Windows frame checks still print MISS until N2, which is no worse than today.<br>- **N2** (≤120 calls): items 2, 3 and 4 with C1, C2 and C5, then item 5. | `.github/workflows/tests.yml` (only to add `tools/readiness-ring.sh --self-test` to the docs job, C3); `docs/coordination/join.json`; a new `tools/readiness-ring.sh` (and its `--self-test`); a committed known-failures file; the load probe (`SectionEditorTests.cs` ~:989) and the readiness MISS gate (`WorkbenchTests.cs` ~:771 helpers); the SETTLE scan in `GroupDragTests.cs`, plus the Desktop test sites it flags | main 08a71f35 + Ruling 297 | T2 | 0 | ≤120 calls, ≤350k tokens, ≤4 h | **1. Join ring (Ruling 297).** `tools/readiness-ring.sh` runs `--readiness` in Release and keeps its log outside `.tmp-tests`. It exits non-zero on any FAIL whose exact name is not in the known-failures file. It skips docs-only joins by Ruling 89's rule (reuse `join_ring_decide`). It is added to `join.json` `checks` after `tools/join-ring.sh`. `--self-test` (planted logs): a new FAIL fails, a listed FAIL passes, a MISS passes, a missing ring log fails. The known-failures file needs a reason and a clearing track per line, and N pins its line count. Each line cites the ruling that admitted it. Measure the ring's wall time and report it.

The self-test must also prove these cases (TA C3, C4):
- a log with no end marker, or zero PASS lines, fails;
- a non-zero harness exit with no FAIL lines fails;
- a FAIL that only shares a prefix with a listed name fails;
- a docs-only merge skips without starting the stubbed harness;
- a test exe older than HEAD's build fails;
- a listed check that passes, or does not appear, prints `LISTED-STALE`;
- each known-failures line's ruling exists in `rulings.md`, and the line-count pin holds.

Two mutants are killed: the known-failures filter removed, and the log check removed. The self-test runs on every push.<br>**2. Windows load source (Ruling 81).** On Windows the probe returns a measured load, not `not-recorded`: for example processor queue length, or CPU busy fraction sampled across the check. Calibrate the threshold from measurements on this machine: 10 idle samples, and 10 under the gate's Desktop+Core load. Send the threshold to the owner as a decision request with both distributions. Red: on main, a planted slow frame at quiet load prints MISS on Windows; with the source it FAILs. Under the gate load it still prints MISS. macOS and Linux keep `getloadavg`.

TA C2 adds four requirements:
- The source excludes the harness process's own CPU.
- The planted slow frame spins the CPU; it does not sleep.
- `ShellModelTests` pins the Windows gate boundaries, as it pins 24 today.
- Calibrate straight after `run-tests.sh` too, where the join runs the ring. If the idle and loaded distributions overlap, report that instead of choosing a threshold.<br>**3. Known failures.** With the load source on, run 3 rings. Every FAIL is either fixed (out of scope beyond 1 and 2, so list it) or entered in the known-failures file with its reason and clearing track. Expected: `Readiness_OrbitFrameP95Under33Ms` → R1, `Readiness_CameraStep_NoPaneRefresh_Under8Ms` → R1. **`SectionReleaseFreeze` (TA C1).** N routes it through `DesktopChecks.FrameBudgetVerdict` and the shared load source, and deletes the second probe. Red: MISS on main at quiet load, FAIL with the fix. N lists it, cleared by R2.

**Flaky joins (TA C5).** Report each check's worst quiet value against its budget. Any check not in the known-failures file that comes within 15 % of its budget goes to the owner as a decision request. A join FAIL is never cleared by re-running.<br>**4. Scan blind spots.** `MenuItem.ClickEvent` and `Command.Execute` are scanned inputs. A proxy wait loop counts as a wait only if its condition names the commit (`Gesture`/`Busy`/`WaitIdle`), or carries a pinned `settle-only` note. Red: a scratch-planted site of each kind fails, with the FAIL quoted, and is reverted. The pinned note count is updated in the same reviewed diff.<br>**5. End state:** 3 rings, FAIL only from known-failures names, MISS and SKIP reported. In at least 2 of the 3 rings, every Ruling 81 frame check gives PASS or FAIL, not MISS; if not, the threshold goes back to the owner (TA C3). `check-docs` and the full gate green; one join (by the owner) exercising the new step | claude sub-agent (`csharp-developer`), own worktree; edit boundary enforcing |
| **P. The 500 ms frame stall and the held-frame rise** | `src/CfdWorkbench.Desktop/**` that the diagnosis names; `TipCornerDesktopTests.cs`; `GestureFanoutTests.cs`; the A7 note | N joined; the machine quiet | T2 | 0 | ≤120 calls, ≤350k, ≤4 h | **1. Held rise.** Attribute the held frame on main 43b446e8 (before M) and on main after M, under the same load, interleaved, n ≥ 5 runs each. Tie the ~2 ms (gate p95 16.0–17.4 before against 16.7–20.7 after) to a part, a named commit and code path (TA C7):
- Write the decision rule before the runs.
- Alternate before and after builds, and record the load for each run.
- A cause counts as shown only when reverting the named commit on main brings back the before distribution. If a cause is found, fix it red first (count or time). Never raise the ceiling.<br>**2. Stall.** Under the gate-shaped reproducer from track M2 (`scratchpad/track-m2/`), record each gesture frame over 250 ms together with GC counts and pause time (`GC.GetTotalPauseDuration`, gen-2 count), thread-pool queue length and dispatcher queue depth around it. Classify the cause as GC, scheduler starvation or our own work (TA C6):
- Record UI-thread CPU time for each frame.
- Write the rule before measuring: GC if the GC pause is ≥ 50 % of the overrun; our own work if UI-thread CPU is ≥ 50 %; otherwise the scheduler.
- Capture at least 5 stalls, else the verdict is "not classified".
- Report the stall rate with and without the instrumentation. If it is our own work, fix it red first. If it is GC or the scheduler, report the measured share and the levers, and send a decision request if a lever changes the product.<br>**3.** Recompute the ceilings from 3 gates (worst + 20 %, lowered only). Update the A7 note | claude sub-agent (`sre-diagnostician`), own worktree; alone on the machine |
| **Q. Moving-frame costs** | `src/CfdWorkbench.Core/WingEstimates.cs` (its Desktop caller and any Core helper it names, by seam if outside); `src/CfdWorkbench.Desktop/**` for the accepted-state reads and the status-strip icon; `TipCornerDesktopTests.cs`, `GestureFanoutTests.cs`, pane count checks; the A7 note | P joined | T2 | 0 | ≤150 calls, ≤450k, ≤4 h | **1. Estimates** (14.8 ms per free frame). Find what each frame recomputes, e.g. a re-parse of the source. Keep the work per frame proportional to the change. Synchronous, with no lag (Ruling 292). The estimate doubles are bit-identical with main over the captured drag, compared bit for bit. Red: a count check (parses or recomputations per frame) fails on main.

**Cache correctness (TA C8).** For every edit kind (drag, release, undo, redo, field entry, add station), the incremental estimates and pane reads equal a from-scratch recompute, bit for bit. A mutant that drops one input from the cache key is killed.<br>**2.** The 11 accepted-state reads per free frame go to at most 1. Count check, red first. Byte-identical pane capture against main.<br>**3.** The status-strip icon is not re-parsed when unchanged. Unchanged writes per frame go from 1 to 0, with a positive control.<br>**4.** Before and after numbers from 3 quiet `--perf-ceilings` runs per change. Ceilings from 3 gates (lowered only). A7 is met only if held and free are ≤ 16.7 ms in all 3. Otherwise report the floor and what holds it.<br>**5.** `GestureFanoutTests` and the readiness join step stay green | claude sub-agent (`sre-diagnostician`), own worktree; alone on the machine |
| **R1. 3D readiness budgets** (orbit 33 ms, camera step 8 ms) | `src/CfdWorkbench.Desktop/` 3D view and camera files the attribution names; `View3dTests.cs`; the known-failures file (removing lines only) | Q joined | T2 | 0 | ≤120 calls, ≤350k, ≤4 h | **For `Readiness_OrbitFrameP95Under33Ms`** (alone: 36.0, 42.4, 36.3 ms) **and `Readiness_CameraStep_NoPaneRefresh_Under8Ms`** (`side_arrow_pan` 14.4, 17.4 ms, 2 of 3 runs):<br>- Attribute the frame, with the parts summing within 10 %.<br>- Fix to within budget at quiet load, in 3 of 3 alone runs and in 3 join-step rings. Red is the current FAIL with N's load source.<br>- Remove each fixed check's line from the known-failures file.<br>- If a budget cannot be met without a product change, report the floor and what holds it, and send a decision request to the owner (the operator rules on budgets, as Ruling 81 did). Never edit a budget silently.<br>- **The measurement is fixed (TA C9).** The timed region, sample count, percentile and warm-up stay unchanged in the diff. Any change to them needs its own ruling. | claude sub-agent (`sre-diagnostician`), own worktree; alone on the machine |
| **R2. Section-release budget** (50 ms) | the section-editor sources the attribution names; `SectionEditorTests.cs`; the known-failures file (removing lines only) | R1 joined | T2 | 0 | ≤100 calls, ≤300k, ≤3 h | **For `SectionReleaseFreeze`** (alone: 90.5, 118.9, 106.2 ms against 50; it prints MISS but passes):<br>- Confirm it FAILs at quiet load, quoting N's red line (TA C1).<br>- Then attribute and fix the release freeze, the same way as R1, or report the floor with a decision request.<br>- **The measurement is fixed (TA C9).** The timed region, sample count, percentile and warm-up stay unchanged in the diff. Any change to them needs its own ruling. | claude sub-agent (`sre-diagnostician`), own worktree; alone on the machine |

**Who rules:**
- Tracks send decision requests to `claude-followups2-owner`, which rules into `docs/notes/rulings.md`.
- Budgets, thresholds that change what a gate enforces, and product behaviour go to the operator through the owner.
- Seam requests carry `--deadline 3600`.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| one track at a time | Every track measures frame time or runs heavy readiness rings on one laptop, an exclusive resource (GO5c). P, Q, R1 and R2 also share Desktop sources (GO5c) | owner |
| N first | P–R2 join through N's readiness step. R1 and R2 are red only with N's Windows load source, and they clear N's known-failures lines (GO5a, data edge) | owner |
| P before Q | P's held-rise and stall findings change the baseline Q measures against, and may touch the same frame path (GO5b) | owner |
| each join | `conductor-join.py` runs the full gate and, after N, the readiness ring | owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| N -> owner -> operator | the Windows load threshold (it changes what Ruling 81 enforces on this machine) | ruling |
| Q -> owner | any Core file beyond `WingEstimates.cs` | owner grants it |
| P, R1, R2 -> owner -> operator | a budget or a product lever (e.g. GC mode) | ruling |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| Surface timer `Notify` outside a gesture → `SurfaceChanged` | No user-visible defect. Outside a drag it costs one full refresh per build slower than 250 ms. Changing it means rewriting the `ControllerViewTests` surface-timer checks for no measured gain. Recorded and dropped. Revisit if attribution ever shows that refresh in a frame that matters |
| N as one session | After the Test Architect's conditions, N's evidence is about 1.5 times what tracks K and M ran out on. Split into N1 (the join step) and N2 (the load source, `SectionReleaseFreeze`, the scan). The ring lands first with `not-recorded` load, so Windows frame checks print MISS (today's behaviour) until N2 |
| R1 + R2 as one track | Different subsystems (3D view against section editor). One long session is the over-budget shape tracks K and M showed. Two short serial tracks cost little more |
| any parallel pair | fails GO5(c) on the machine (serial spine, row 1) |

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | `coord leader reclaim claude-followups2-owner` (epoch 18). Renew every 100 s | done | CO-L |
| 2 | Ruling 297 (operator) | done | it decides N's step 1 |
| 3 | Test Architect review of this plan. Apply its conditions | 1 agent | the floor before dispatch |
| 4 | Commit the plan, Ruling 297 and the audit entry. `check-docs` gates the commit | 1 call | the join needs a clean primary checkout |
| 5 | N: worktree, dispatch, verify, join (the first join that runs the new step) | about 4 h | first on the spine |
| 6 | P: worktree, dispatch alone, verify, join | about 4 h | |
| 7 | Q: worktree, dispatch alone, verify, join | about 4 h | |
| 8 | R1, then R2 | about 4 h + 3 h | |
| 9 | Planned vs actual, audit entry, memory, then ask before pushing main | small | close |

## Gate record
**Test Architect** (Adversary, 2026-12-07): **BLOCK** with conditions C1–C9, all written into the track cells word for word.

| condition | track | what it requires |
|---|---|---|
| C1 | N, R2 | `SectionReleaseFreeze` never FAILs today; N routes it through `FrameBudgetVerdict` |
| C2 | N | the Windows load source excludes the harness's own CPU; the planted frame spins; the boundaries are pinned; overlapping distributions are reported |
| C3 | N | the ring step's self-test cases and mutants; at least 2 of 3 rings without MISS |
| C4 | N | each known-failures line cites its ruling |
| C5 | N | a 15 % near-budget rule; no re-run clears a FAIL |
| C6 | P | the stall rule, written before measuring |
| C7 | P | the held-rise rule, proven by revert |
| C8 | Q | cache correctness for every edit kind, with a key mutant |
| C9 | R1, R2 | the measurement is fixed |

**Residual risk:**
- All thresholds are calibrated on one ARM64 laptop.
- Joins never run the readiness ring on macOS.
- CI never runs the Desktop harness.

## Planned vs actual
Executed 2026-12-07/08 by `claude-followups2-owner`. Every track ran alone on the machine and was joined through `conductor-join.py`. After N1, every code join ran the readiness step. The times below run from the start of the session to the join.

| track | planned | actual | outcome |
|---|---|---|---|
| N1 | ≤90 calls | 23:18–23:46Z | The ring runs at each code join and its self-test runs in CI: 23/23, with 2 mutants killed. **The join that landed it still used the old `join.json`**, because the join script reads its checks before the merge. The first real step ran at N2's join |
| N2 | ≤120 calls | 94 + 23 calls on resume; 23:55–01:24Z | Windows load = CPUs that other processes keep busy. Gate 3.0 (Ruling 298, operator). `SectionReleaseFreeze` goes through the shared verdict. The scan now covers menu clicks, `Command.Execute` and proxy waits: 46 sites, with the pin at 164. Rings: 0 MISS. **`677656ff` was committed past a red check-docs** (GATE-RESULT-NOT-CONSUMED, instance 2) |
| P | ≤120 calls | 97 calls; 01:36–02:52Z | Held rise: the before-M and after-M builds do not separate. Gate load adds about 2.7 ms. Stall: classed "scheduler" in 5 of 5 captures. Ruling 300: no product lever until the wait reason is measured. No code change. The closing gate showed one 3D cube flake |
| Q | ≤150 calls | first dispatch: 13 calls, review only; then 119 + 39 calls; 02:53–03:58Z | `IntegrateSquare` was 90 % of the estimates. Ruling 301 made `SplineBasis.Values` value-only and bit-identical. Estimates p95 went from about 23 ms to about 10. Snapshots went from 111 to 12 across 11 frames. Unchanged icon writes went from 1 to 0. The free ceiling went from 151.1 to 142.8 ms. A7 is still not met. **Over budget: 158 calls against 150 + 60** |
| R1 | ≤120 calls | 111 calls; 04:09–04:45Z | Orbit: the mesh edge list is cached; it had been 8.95 MB a frame. Rings 8–9 ms. CameraStep: the key handler no longer builds the planform; 0.6 ms. Both lines are removed. The cube flake rate is about 1 in 54 |
| R2 | ≤100 calls | 77 calls; 04:56–05:30Z | The budget is **not cleared**. About 94 % of the release block is two broadcasts plus re-renders, plus 33 `Planform` builds in controller code. Ruling 302: the line stays and a controller track clears it |

**What the plan got wrong:**
- **The plan named `sre-diagnostician` for Q, R1 and R2.** That persona is review-only and refused to implement (Q's first dispatch). Implementation tracks name `csharp-developer`.
- **R2's owned paths could not hold its fix.** The plan scoped R2 to the section editor before anything was attributed. Size an attribution-first track's paths after the attribution, or have it end at the attribution.
- **Q's plan row prescribed the lever ("a re-parse") before attribution.** The adversary review caught it: parsing was 3 %.

**What paid:**
- Running one track at a time kept every timing as evidence: P's A/B, Q's and R1's alone runs.
- The readiness step caught nothing new; it held the line at 0 unlisted FAILs across 4 code joins.

**Readiness at close:** 103 PASS, 1 listed FAIL (`SectionReleaseFreeze`), 0 MISS.

## Follow-ups (next plan)
| item | evidence | owner of the call |
|---|---|---|
| Memoise `WorkbenchController.Planform` and raise one broadcast per section landing; this clears `SectionReleaseFreeze` (Ruling 302) | R2: 33 builds and 31 MB per turn; two passes, about 94 % of the block | next plan |
| The free-frame pane redraw, about 40 ms unattributed (A7 floor) | Q: quiet free median 58.8 ms | next plan |
| The stall's wait reason (Ruling 300); lead: `lock(sync)` in `AuthoringSession.Run` | P: 5 of 5 captures classed "scheduler" | next plan |
| The 3D cube-click flake, about 1 in 54; the failing line does not print the actual camera | P, R1 | next plan |
| `ElevationView.OnPointerPressed` and the other `Planform` reads build the whole view | R1 register | with the memo |
| A timeout for the readiness step | N1 residual | next plan |

## Status
| Completed | Remaining | Best next action |
|---|---|---|
| N1, N2, P, Q, R1 and R2 joined, with every code join green. Rulings 297–302 | push main; next plan | push, then `/prepare-for-coordination` on the follow-ups |
