---
id: coordination-held-drag-followups
title: "Coordination plan - held-drag follow-ups (readiness ring, release read-out, hold point, moving-frame panes)"
type: plan
status: complete
owner: "@claude-followups-owner"
tags: [coordination, worktrees, desktop, performance, testing]
links:
  - { to: coordination-held-drag-frame-fixes, rel: depends-on }
  - { to: spec-rounded-wing-tips, rel: implements }
review-by: "2026-12-21"
summary: >-
  The five follow-ups of the held-drag frame fixes, as two serial tracks. K makes the Desktop readiness ring trustworthy
  (the off-thread-commit wait, triage of every failure on main, the release hover read-out) and pins Ruling 293. Then M
  cuts the moving-drag pane refresh toward spec A7. No parallel tracks: the two share Desktop files and one quiet machine.
---

# Coordination plan - held-drag follow-ups

Scope: the five follow-ups listed in `docs/coordination/held-drag-frame-fixes.md` under "Follow-ups (not started)":
1. Partial pane refresh during a moving drag (Ruling 292).
2. `GroupDragTests.TypeInto` and the `Use`-click test sites wait for the off-thread commit (class SETTLE-BEFORE-OFF-THREAD-COMMIT).
3. Triage main's `--readiness` ring failures.
4. The release hover read-out uses the pre-resize pointer.
5. The held point's position depends on the approach path.

**Item 5 is decided:** Ruling 293 (operator, 2026-12-07) makes the current behaviour intended. It needs only a spec sentence and a check that pins it, so it is folded into track K.

**Not in scope:**
- The cross-OS rebuild-bytes defect, HASHED-BYTES-PLATFORM-LIBM. The operator said "just record it".
- Moving the readiness ring into the gate or CI. The ring is outside the gate by design: `docs/design/m12b-points.md` §12.3 says "never spawned by run-tests.sh or DesktopChecks.Spawn", and Ruling 81 says a frame-time readiness budget fails only when the machine is quiet. Any control that would stop the ring rotting again goes to the operator as a proposal, not as a change.

## Layer state
Measured by `coord-core.py doctor` in the primary checkout, 2026-12-07:

| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | `.agents/artifacts.yml` classes the audit views, docs index, audit and change logs, `.agents/log/*.jsonl` and `.agents/requests.jsonl` |
| merge driver | effective - coord-regen, coord-register, defect-register | derived files regenerate and registers union-merge at every join |
| leader | reclaimed by `claude-followups-owner`, epoch 15 | it had expired 2337 s earlier under `claude-tip-corner-owner`. Renew every 100 s, and loop the renewal during joins |
| requests | ok - 63, 0 open | no seam is pending from the last plan |
| lease overlap | none | no live leases |
| harness | claude edit boundary: enforcing (spike S5) | Claude sub-agents are qualified. Copilot is historical only and not used |
| doorbells | not recorded | the mail doorbell is not probed. Delegation is by sub-agent with the result returned, so no doorbell is needed |

The layer is installed once, in the primary checkout. Each worktree inherits it, and `coord doctor` in the new tree reads that back.

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html` | derived | coord-regen (`audit-log.py render`) | none |
| `docs/docs-index.js` | derived | coord-regen (`docs-graph.py derive`) | none |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | coord-register union | none |
| `docs/lessons/defect-classes.md` | register (append-only by rule) | defect-register driver | none |
| `docs/notes/rulings.md` | authored | the owner writes it, in the primary checkout only (`coord-decide rule`) | owner only |
| `docs/specs/rounded-wing-tips.md` (+ `.html`) | authored | K owns it until K joins, then M | serial handover |
| Desktop test files (`tests/CfdWorkbench.Desktop.Tests/*.cs`) | authored | K, then M | serial handover |
| Desktop sources (`src/CfdWorkbench.Desktop/**`) | authored | K for the files its triage names, then M | serial handover |
| `tests/CfdWorkbench.Core.Tests/TipCornerSessionTests.cs` | authored | K | one owner |
| `tools/run-tests.sh`, `.github/workflows/*`, harness Spawn and tail logic in `WorkbenchTests.cs` | authored | nobody (not in scope) | refused |

## Tracks
| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **K. Trustworthy readiness ring + release read-out + Ruling 293 pin** | `tests/CfdWorkbench.Desktop.Tests/*.cs`, except the Spawn and tail logic in `WorkbenchTests.cs`. `src/CfdWorkbench.Desktop/PlanCanvas.cs`. Any other Desktop source a triaged defect names, by seam request to the owner. `tests/CfdWorkbench.Core.Tests/TipCornerSessionTests.cs`. `docs/specs/rounded-wing-tips.md` and its `.html`: the Ruling 293 sentence only | main b1a758b9 + Ruling 293 | T2 | 0 | ≤150 tool calls, ≤450k tokens, ≤4 h | **1. Ruling 293 pin.** A Core check in `TipCornerSessionTests.cs` covering LE and TE. For two drags whose crossing frames point in different directions:
- each hold point is within 1 µm of its crossing frame's press-to-pointer line;
- each is within 1 µm of the `TryEffective` limit;
- the two hold points differ by at least 1 mm.

It must kill two mutants, each FAIL line quoted: (a) hold at the last free position, (b) hold at the limit point nearest the pointer. Add one spec sentence quoting Ruling 293. <br>**2. The off-thread-commit wait.**
- `TypeInto` and every `Use`-click site wait for the controller's off-thread commit to finish.
- `Pump` throws on timeout, naming `Gesture`. A check proves this by holding `Gesture` at Busy and expecting the throw.
- Red that fails every time on main: block the commit's pool thread, and show the `Settle` helper reading the old value; then release it and show the `Pump` helper passing.
- A source-scan check fails when a `ClickEvent` or `Key(…Enter)` in `GroupDragTests` or `PropertiesViewTests` is followed only by `Settle` before an assertion. Sweep the class across every Desktop test file: each site is fixed, or ruled out with a reason.
- Run 7 main runs and 7 branch runs, alternating, with the same command line on the same machine. The N checks named in the brief (every `Check("Properties_MultiplePoints_…")` and `Check("GroupDrag_…")` name; there are 22 today) each show exactly 7 PASS lines on the branch. A missing line or a SKIP counts as a failure. Report main's failure count beside it. <br>**3. Triage.** Run 3 readiness rings on main first, then build a table of every failing check: its class (product defect, stale check, timing under load, or flake), the evidence, and the action.
- Every "flake" or "timing under load" row carries its mechanism, k of n with n ≥ 10 targeted reruns, and the measured load.
- Only stale checks with no ruling and timing budgets may end on a decision request. Product defects and flakes whose mechanism is known are fixed, red first.
- Change a stale check only by quoting the ruling or spec line that changed the behaviour.
- Never loosen a timing budget without a ruling (Ruling 81). <br>**4. Release read-out.** After a drag whose canvas resized mid-gesture, the release hover read-out names the station under the pointer now.
- The check asserts that the canvas bounds changed between press and release.
- It reads the rendered text through `TranslatePoint` (§12.3 tier 3).
- Main's red quotes 0.899. <br>**5. End state.**
- 3 consecutive readiness rings with 0 FAIL, or remaining failures only of the two decision-request kinds, each with an open request.
- The SKIP and READINESS-MISS counts reported for each ring, with at least one ring quiet (no MISS).
- Full `bash tools/run-tests.sh` green.
- A `docs/proof/track-k-readiness/` note and script holding each red line with its commit SHA, each mutant's output and the paths to the ring logs.
- Register instances appended; closing audit entry committed. | claude sub-agent (`test-architect` lens, `csharp-developer` type), own worktree; edit boundary enforcing |
| **M. Moving-drag pane refresh (Ruling 292 follow-up)** | `src/CfdWorkbench.Desktop/WorkbenchController.cs`, `Shell/ShellHost.cs`, `ModelArea.axaml(.cs)`, `Panes/*`, `PropertiesView.cs`, `PlanCanvas.cs`, `ElevationView.cs`, and the estimates path the attribution names. `tests/CfdWorkbench.Desktop.Tests/TipCornerDesktopTests.cs`, `GestureFanoutTests.cs`, and new pane-refresh count checks. The A7 note in `docs/specs/rounded-wing-tips.md` | **K joined**; the machine quiet | T2 | 0 | ≤150 tool calls, ≤450k tokens, ≤4 h | **1.** Re-take the free-frame attribution on main after K, with the parts summing to the update phase within 10 %. Track I's table is the starting point: ShellHost 15.6, ModelArea 11.9, PlanCanvas 4.8, estimates 13.8, render pass 28.4 ms. <br>**2.** During a moving drag, each pane rewrites only what changed.
- Each change gets a count check, red first. Count writes at the Avalonia property-changed level: writes per frame whose value did not change go to 0.
- As a positive control, a frame with a changed value counts at least 1.
- Before and after numbers come from 3 quiet `--perf-ceilings` runs.
- Panes and estimates stay **synchronous**, with no lag (Ruling 292).
- Byte-identical means: the text of every pane after each frame and after release is captured with no extra settle and compared with main, byte for byte. Estimate doubles are compared bit for bit. <br>**3.** `GestureFanoutTests` stays green. Its counts change only downward. <br>**4.** Recompute the ceilings from 3 full gates: the worst tail p95 + 20 %, lowered only, never raised. Update the A7 note, and mark A7 met only if held and free p95 are at or under 16.7 ms in all 3 gates. If free p95 stays above 16.7 ms, report the floor and what holds it; no decision request is needed while behaviour is unchanged. <br>**5.**
- Run 3 readiness rings, no worse than K's end state by name. A new failure is rerun on both trees before it is called a regression.
- Full gate green.
- A `docs/proof/track-m-panes/` note and script holding each red line with its commit SHA and the measurement logs' paths.
- Closing audit entry committed. | claude sub-agent (`sre-diagnostician`), own worktree; edit boundary enforcing; **alone on the machine** |

**Who rules:** both tracks send decision requests to `claude-followups-owner`, which rules into `docs/notes/rulings.md`. A request that changes product behaviour goes to the operator through the owner. A seam request carries `--deadline 3600`.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| K before M | **Shared files.** K's triage and item 4 touch `PlanCanvas.cs` and pane files that M rewrites, which fails GO5(c). **Shared machine.** M's numbers need a quiet machine, while K's readiness rings are heavy timing-sensitive Desktop runs that would load it. **Decision edge.** K's triage may rule a pane behaviour that M's partial refresh must preserve, which fails GO5(b) | owner |
| Ruling 293 before K | K pins it, and the ruling was needed first | done (operator, 2026-12-07) |
| each join | `conductor-join.py` runs the full gate on the shared machine | owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| K -> owner | A Desktop source file a triaged defect names, other than `PlanCanvas.cs` | owner grants it, or sends it to M as a named input |
| K -> owner -> operator | A stale check with no ruling or spec line behind the change, or a timing budget that fails only under load | decision request, ruled into `rulings.md` |
| M -> owner | A pane behaviour that partial refresh cannot keep byte-identical | decision request |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| L. Ruling 293 (hold point) as its own track | After the ruling it is one Core check and one spec sentence, about 15 calls. A separate tree and brief cost more than the work. Folded into K, step 1 |
| Item 4 (release read-out) as its own track | One `PlanCanvas.cs` fix with one red check. It shares that file with K's triage (`PlanCanvas_CrossingMarker_*`). Folded into K |
| Items 2 and 3 as separate tracks | Coupled. Three of main's readiness failures are item 2's class, so triage cannot separate defects from flakes until the wait is fixed. One track |
| K ∥ M in parallel | Fails GO5 on files, the machine and a decision edge (serial spine, row 1) |

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | `coord leader reclaim claude-followups-owner` (epoch 15). Renew every 100 s | 1 call | CO-L: the designation had expired |
| 2 | Ruling 293 recorded (operator) | done | K's step 1 depends on it |
| 3 | Test Architect review of this plan (hard veto on exit evidence). Apply its conditions | 1 agent | the floor before dispatch |
| 4 | Commit this plan, Rulings 293 and the audit entry. Primary checkout clean | 1 call | the join needs a clean primary checkout |
| 5 | `worktree new --branch fix/readiness-ring --session track-k --base main`, then dispatch K | about 4 h machine | first on the spine |
| 6 | Verify K's evidence: re-run one readiness ring and read the triage table back. Join with `conductor-join.py` | about 8 min gate | upstream first |
| 7 | `worktree new --branch perf/moving-drag-panes --session track-m --base main`, then dispatch M alone | about 4 h machine | after K: files, machine, decisions |
| 8 | Verify M's numbers: one quiet `--perf-ceilings` re-take. Join | about 8 min gate | |
| 9 | Planned vs actual, audit entry, memory, then ask before pushing main | small | close |

## Gate record
**Test Architect** (Adversary, 2026-12-07): **BLOCK** with conditions 1–9, all written into the track cells word for word.
1. `Pump` must throw on timeout.
2. The checks are counted by name: 22 today, not 13.
3. Alternating main and branch runs, plus a red that fails every time.
4. A source-scan control.
5. No "flake" escape hatch.
6. SKIP and READINESS-MISS are reported, with one quiet ring.
7. Two mutants for Ruling 293.
8. The resize is asserted, and the text is read through `TranslatePoint`.
9. Property-changed counts with a positive control, a byte-identical capture, A7 in all 3 gates, and readiness reruns on both trees.

It also required a proof folder for each track. **Residual risk:** macOS frame times and readiness rings; the Desktop harness never runs in CI; load thresholds are calibrated on one ARM64 laptop.

## Boundary corrections during execution (owner)
- **K split into K → K2 → K3 (2026-12-07).** K's budget fired: 171 calls against 150. K landed items 1, 2 and 4, part of item 3 (3 of 8 failures fixed), and the proof note. Then its end-state `run-tests.sh` deleted K's ring logs (`tools/run-tests.sh:27` does `rm -rf .tmp-tests`).
  - **Why the estimate was wrong:** five items, each needing slow readiness rings plus alternating 7+7 runs, in one session.
  - **K2** (≤100 calls): the four deterministic failures, the Ruling 294 check update, and the MISS substitute.
  - **K3** (≤100 calls): the 75-site sweep, widening the source scan, the end rings, the full gate and the close.
  - All logs go under the session scratch folder, never `.tmp-tests/`.
- **Ruling 294 (owner):** `SectionCommands_EveryRow` detects the dock toggle and Expander headers. This is test fidelity; the rule it checks is unchanged.
- **The Test Architect's "one quiet ring" condition is replaced (owner).** Windows records no load (`load=not-recorded`), so under Ruling 81 every ring prints READINESS-MISS and no ring can be quiet on this machine. The intent is kept by running each Ruling 81 check that missed alone, 3 times, and reporting its measured value against its budget. Recording load on Windows is a proposed control for the operator.

## Follow-ups (not started)
**Readiness timing budgets missed with nothing else running** (track K2, 2026-12-07). Each check was run alone (`CFD_TEST_ONLY=<name> ... --readiness`, Release), 3 runs, on this ARM64 laptop at 200 %. The budgets are unchanged. Windows records no load, so these print READINESS-MISS under Ruling 81 rather than failing.

| check | measured (3 runs) | budget | note |
|---|---|---|---|
| `Readiness_OrbitFrameP95Under33Ms` | 35.98, 42.36, 36.33 ms | 33 ms | missed 3/3; also missed in both K2 rings (42.46, 40.80 ms) |
| `SectionReleaseFreeze` | 90.5, 118.9, 106.2 ms | 50 ms | missed 3/3; the check prints MISS but passes |
| `Readiness_CameraStep_NoPaneRefresh_Under8Ms` | 0.73, 14.35, 17.44 ms | 8 ms | missed 2/3, `side_arrow_pan` only |

Each needs its own investigation: attribute the frame (as track I did), then fix it or rule its budget. A Windows load source for Ruling 81 is a related proposal, because without one no ring on this machine is "quiet".

## Planned vs actual (2026-12-07)
All five follow-ups were done or decided. Both tracks were joined to local main, and every join gate was green:
- K: 43b446e8, TESTS-GREEN 460 s.
- M: 6ce4ad4d, TESTS-GREEN 467 s.

| track | budget | spent (harness count) | result | deviation |
|---|---|---|---|---|
| K (readiness, read-out, Ruling 293) | ≤150 calls, ≤4 h | 171 calls, 3194 s (no closing entry, so not audited) | Ruling 293 pinned (two mutants killed). Off-thread-commit waits; `Pump` throws. 22 checks: 0 failures in 7 runs, against main's 20. Release read-out fixed. 3 of 8 triaged failures fixed | **Budget fired.** Five items, slow rings and 7+7 runs in one session. Its end-state gate deleted its logs (`run-tests.sh:27`, class PROOF-LOG-UNDER-CLEARED-DIR). Split into K2 and K3 |
| K2 (four every-run failures) | ≤100 | 150 calls (it reported about 98), 1821 s | All 4 were stale checks: three fixed with the authority quoted, one ruled (295). Ruling 294's detectors, with negative controls. MISS table taken alone | **Over by 50 %, and under-reported.** Later briefs said "as the harness counts them" |
| K3 (sweep, close K) | ≤100 + ≤25 | 85 + 13 calls, 1760 + 156 s | Ruling 295 landed. 123 sites classified (5 fixed, 118 allowlisted), and the source scan covers every Desktop test file. Readiness 103 PASS / 0 FAIL ×3. Test Architect join review: pin the allowlist count, fix 2 reasons, both done | within budget |
| M (moving-drag panes) | ≤150 | 160 calls, 2836 s (no closing entry, so not audited) | Attribution re-taken (−4.1 %). ModelArea skips Setup mid-drag (free p95 about −6.6 ms). Properties writes each unchanged value once (77 → 1), with no measurable gain. Byte-identical across 4,015 lines. Free ceiling 161.6 → 151.1 | **Budget fired. 2 of 3 gates red** on the fan-out check, left to M2 |
| M2 (fan-out red, close M) | ≤110 + ≤35 | 96 + 13 calls, 2520 + 1563 s | **Not M's regression.** Main also fails 1/5 under gate load: a 500 ms frame stall lets the surface timer `Notify` a second time (TIMER-BROADCAST-INSIDE-A-GESTURE-FRAME). Ruling 296: `SurfaceChanged` during a gesture, pinned red 3/3 → green. 3 calibration gates green | within budget |

**A7 (≥ 60 fps) is not met.** These are the moving-drag numbers at the 95th percentile, from the gate tail:

| Point | Free p95 |
|---|---|
| Plan start | 132.9 ms |
| M's 3 calibration gates | 115–127 ms |
| M's join | 122.8 ms |

The panes, estimates and render pass account for the rest of the frame (attribution in the A7 note).

**Did the division pay?**
- **The serial K → M order paid.** M's numbers were taken on a quiet machine, and K's readiness state was the baseline M was held to.
- **Splitting K paid.** Three short sessions each converged, where one long session ran out of budget and lost its logs.
- **The owner's misreading cost one probe cycle.** I treated the fan-out red as M's regression because about 12 main gates had been clean. Those clean gates only showed the failure is rare: main failed 1/5 under the same load. A regression call needs both trees under the same load (the reproducer M2 built).

**The plan's misses:**
- (a) Budgets were too low for tracks whose evidence is slow readiness rings.
- (b) Agents under-count their own tool calls (K2: 98 reported against 150).
- (c) The gate clears `.tmp-tests/`, which wiped a proof's logs.
- (d) The owner committed past a red `check-docs` (GATE-RESULT-NOT-CONSUMED).

**Follow-ups (new):**
- **Held frame about 2 ms slower since M.** Gate p95 was 16.0–17.4 ms before (J, K) and 16.7–20.7 ms after (M's gates and join). The join read 20.72 against a 20.9 ms ceiling. This is unmeasured, either noise or cost from 926d877a/46c22290. Attribute the held frame on both trees under the same load. Until then, a held-ceiling red in a gate needs reading as possible load first.
- **Moving frame:** the estimates (14.8 ms, Core, needs a seam), 11 accepted-state reads per free frame, and the status-strip icon re-parse.
- **The 500 ms frame stall:** cause unmeasured (garbage collection or the scheduler).
- **Outside a gesture**, the surface timer still calls `Notify`.
- **Scan blind spots:** `MenuItem.ClickEvent`, `Command.Execute`, and proxy wait loops.
- **Readiness rot:** proposed controls are a weekly report-only ring with a diff by name, and a Windows load source for Ruling 81.

## Status
| Completed | Remaining | Best next action |
|---|---|---|
| K (K, K2, K3) and M (M, M2) joined to local main 6ce4ad4d. Rulings 293–296 | push (ask). Follow-ups above | ask before pushing main |
