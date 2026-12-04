---
id: coordination-held-drag-frame-fixes
title: "Coordination plan - held-drag frame cost, repair phases P0-P6"
type: plan
status: active
owner: "@claude-tip-corner-owner"
tags: [coordination, worktrees, parallelism, performance, desktop]
links:
  - { to: investigation-held-drag-frame-cost, rel: implements }
  - { to: coordination-tip-corner-followups, rel: depends-on }
review-by: "2026-12-17"
summary: >-
  Three tracks carry the seven repair phases of the held-drag investigation: one Desktop session for the gesture
  fan-out (P0-P4b, P6), a parallel Core session for the stable hold (P4a), and a serial budget session (P5) on a quiet
  machine after both join.
---

# Coordination plan: held-drag frame fixes (P0-P6)

**Source:** `docs/investigations/held-drag-frame-cost.md`. It is on branch `investigate/held-drag-frame-cost` (report commit
45aaf0d6). The probe commit 88cd0b27 must never merge; the coordinator joins the report alone first (order of operations,
row 2).

**Operator's instruction (2026-12-03):** "use /prepare-for-coordination to build a plan to do ALL of the drag fixes then
/execute-with-coordination the plan".

**The budget (quoted).** `docs/specs/rounded-wing-tips.md:257`: "Dragging a corner or radius handle keeps the plan view
≥ 60 fps (blend rebuild < 2 ms per edge). The geometry check stays within `ProofBudget`." That is a 16.7 ms frame.

**Today (quiet machine, Release, 2026-12-03):** held frame median 199–204 ms, free 357–475 ms
(`T_TC_Perf_PlanHeldDragFrameMeasured`).

## Layer state
Taken by `coord doctor` in the primary checkout on 2026-12-03, before dispatch. The layer is installed once, in the
primary checkout. Every worktree this plan creates inherits that registration, and `coord doctor` runs inside each tree
to read it back. No tree needs an install of its own.

| check | result | meaning |
|---|---|---|
| registry | ok - 7 patterns | derived and register artifacts carry their drivers |
| merge driver | effective: coord-regen, coord-register, defect-register declared and registered | derived and register files merge without a human |
| leader | expired (epoch 9, claude-tip-corner-owner); reclaimable | row 1 reclaims it before dispatch |
| heartbeat | 4 stalled, 0 live | no live session holds a tree; the stalled ones are finished tracks |
| requests | 58 requests, 0 open | no inherited seam or decision is pending |
| lease overlap | none (0 live leases) | nothing is claimed |
| harness (claude) | edit boundary "enforcing" per spike S5 (2026-08-24), **not re-measured here** | recorded as observed-only per track: the commit floor holds, but this run did not exercise the hook |

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html`, `docs/docs-index.js` | derived | `coord-regen` merge driver; the join regenerates them | **none** |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | union merge (`coord-register`) | **none** |
| `docs/lessons/defect-classes.md` | register | `defect-register` merge driver; append only, never claimed | **none** |
| `docs/notes/rulings.md` | register | written only by `coord-decide.py` in the primary checkout | none for tracks; the coordinator commits rulings (serial spine) |
| `src/CfdWorkbench.Desktop/WorkbenchController.cs` | authored | one owner: track G | the only real contention. P0, P1, P3, P4b and P6 all edit it (`Notify` :5074, `Reconcile` :2128-2136, `CompleteSurface` :2048, `FlushGestureFrame` :3266). That is why they are one track. |
| `src/CfdWorkbench.Desktop/Shell/ShellHost.cs` | authored | track G (P2 `ShowFoilOpen`) | one owner |
| `src/CfdWorkbench.Desktop/PlanCanvas.cs`, `ElevationView.cs`, `ModelArea*` | authored | track G, if a phase needs them; track I after G joins | one owner at a time; G and I never run together |
| `tests/CfdWorkbench.Desktop.Tests/TipCornerDesktopTests.cs` and new `GestureFanoutTests.cs` | authored | track G; track I for the P5 ceiling, after G joins | one owner at a time |
| `src/CfdWorkbench.Core/AuthoringSession.cs` (`HoldAtCorner` :992-1006 and its callers) | authored | track H | one owner |
| `tests/CfdWorkbench.Core.Tests/` tip-corner hold tests | authored | track H | one owner |
| `docs/specs/rounded-wing-tips.md` | authored | track I only, for the met or unmet budget note | one owner |

**Shared surface and joint satisfiability.**
- Track G's P4b guard ("skip view work when the draft bytes are unchanged") reads what track H's stable hold writes: the
  same bytes for a held frame. Both can hold at once: H makes the bytes stable, and G skips on equal bytes. Until H
  joins, G's P4b check cannot go green on the real drag, which is a data edge (H → G P4b).
- No scan-shaped guard crosses tracks.

## Tracks
| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **G. Gesture fan-out (Desktop): P0, P1, P2, P3, P4b, P6** | `WorkbenchController.cs`, `Shell/ShellHost.cs`, `PlanCanvas.cs`, `ElevationView.cs`, `ModelArea*` when needed; `TipCornerDesktopTests.cs`; new `GestureFanoutTests.cs` | H joined, before P4b only; P0-P3 start at once | T2 | 0 | ≤180 tool calls, ≤500k tokens, ≤5 h; context ceiling 400k, then commit the finished phases and hand off | Each phase is its own commit, red first. The check fails on the code before the phase, and that failure is observed and quoted; then it goes green. <br>**P0:** on the real 80-frame drag, `gesture.end` reports per-held-frame counts and the `Notify` fan-out time on the normal path. The counts are asserted equal to the probe's: exactly 2 `Notify`, 2 `SelectionChanged`, 4 pane refreshes, 6 model-area refreshes and 1 surface request per held frame. That is red today because the fields are absent; "fields present" alone is not the check. Later phases update these expected numbers. <br>**P1:** an 80-frame drag raises 0 `SelectionChanged` (today 160), because the shared `Reconcile` returns `current` when every item is kept. Re-selecting the same points, and undoing the deletion of a selected point, still raise `SelectionChanged`. <br>**P2:** model-area refreshes ≤ 1 per `Notify` (today 3). <br>**P3:** a surface completion causes 0 pane refreshes (today 2), through a narrow surface event. Surface requests coalesce during a gesture. After a completion: `ElevationView` draws the new surface; the `view.fit`, 3D and elevation commands enable (`CommandTable`); `ThreeDNote` and the `ModelArea` 3D drawing update; and the surface-settled wait resolves. <br>**P4b (after H joins, rebased on main):** first run the P4b check on main with H and without the guard, and quote the result. If H alone already turns it green, the guard is not written (no dead code) and that is reported. Otherwise, red, then the guard. Held frames after the first emit 0 `view.surface` and 0 pane refreshes, and `GestureLimit` stays non-null. The hold copy is announced once; it clears when the pointer comes back inside the limit; and the release commits the held position (Ruling 290). <br>**P6:** a count-based fan-out test over every gesture in the report's §6 sibling table: plan point, group, elevation lane, keyboard nudge, and plan drag in section mode. Per frame: ≤ 1 `Notify`, ≤ 1 pane refresh, 0 `SelectionChanged` on an unchanged selection, ≤ 1 model-area refresh. A section-mode move with no state change gives 0 pane refreshes and 0 model-area refreshes. The red is quoted per sibling (today 2/4/2/6). <br>Then: `T_TC_Perf_PlanHeldDragFrameMeasured` values before and after, reported as provisional; the full Desktop harness green in Release; one full `run-tests.sh` green. | claude sub-agent (csharp-developer), own worktree; observed-only |
| **H. Stable hold (Core): P4a** | `AuthoringSession.cs` (`HoldAtCorner` and its callers); Core tip-corner hold tests | - | T1 | 0 | ≤90 tool calls, ≤250k tokens, ≤2 h | Implements **Ruling 290** (stick at the limit). <br>1. A Core check drives the report's §4.3 drag: the pointer target keeps moving past the blend-start limit for 80 frames. On **each** frame after the first hold: `Limit` is not null; the point has moved off the press position; its position is at the limit within 1 µm (against the limit the refusal path computes); and the bytes are identical to the first held frame. Identical bytes alone could pass if every frame were refused (`AuthoringSession.cs:966` returns the previous draft), so all four are asserted. Then the pointer moves back inside the limit and the point follows it freely; a release while held commits the held position. Red today (it creeps about 7 µm span and 36 µm ordinate per frame), then green. <br>2. Same for the flat-minimum hold (Ruling 285), and for a TE point. <br>3. Whether a held frame still mints a new draft generation is reported, because G's P4b depends on it. <br>4. Rulings 285 and 288 checks and the `TipCorner_*` checks stay green; the full Core harness is green; and the `--rounded-tips` Desktop suite is green in Release on H's tree. <br>5. **Decision request** to `claude-tip-corner-owner` if sticking cannot sit at the limit without a lag. | claude sub-agent (csharp-developer), own worktree; observed-only |
| **I. Frame budget: P5** | `WorkbenchController.cs`, `PlanCanvas.cs`, layout or pane files the attribution names; `TipCornerDesktopTests.cs` (the ceiling); `docs/specs/rounded-wing-tips.md` (one budget note) | G and H joined; quiet machine | T2 | 0 | ≤150 tool calls, ≤450k tokens, ≤4 h | 1. The ~41 ms floor after P4 is attributed, each part named and summing to the update phase within 10 %. That includes the about 11 ms of Avalonia arrange, attributed by element (a profiler or `Measure`/`Arrange` timing on the normal path). <br>2. Estimates are coalesced off the per-frame path, and the hold search's about 6.6 ms is cut or justified. <br>3. The check measures the frame the user sees: <br>- a warm-up drag before sampling (frames 1–8 are cold, report §4.4); <br>- the plan bitmap at the window's `RenderScaling`, not DIP pixels (today `PixelSize(Bounds)` renders a quarter of the pixels at 200 %); <br>- the real shell's `MainWindow` handlers included, i.e. the `OnWorkbenchChanged` menu refresh, or their per-frame cost measured and added; <br>- canvas size and scale recorded. <br>A frame time measured before this change is not compared with one measured after it as like for like. <br>4. `T_TC_Perf_PlanHeldDragFrameMeasured` gets a ceiling on warm frames only, with n held ≥ 40 and n free ≥ 20. In each of 3 quiet-machine runs, the held p95 and the free p95 are each ≤ 16.7 ms; the median and max are reported. **If that is not reached:** report the measured floor in the same statistics and what holds it, and send a decision request (operator, through the owner) on the ceiling or the next step. A ceiling is never set above the measurement silently. <br>5. Full `run-tests.sh` green. | claude sub-agent (sre-diagnostician), own worktree; observed-only |

**Track added by Ruling 291 (2026-12-03, operator):**

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **J. Moving drag frame (Ruling 291)** | `WorkbenchController.cs`, `Shell/ShellHost.cs`, `ModelArea*`, `PlanCanvas.cs`, `ElevationView.cs`; `TipCornerDesktopTests.cs`, `GestureFanoutTests.cs`; the test that pins per-frame estimates (`Controller_DuringDrag_EstimatesFromDraftGeneration`), changed only to Ruling 291's lag-by-one-frame contract; the A7 note in `docs/specs/rounded-wing-tips.md` | I joined; quiet machine | T2 | 0 | ≤150 tool calls, ≤450k tokens, ≤4 h | Each change is its own commit, red first, with before and after numbers from 3 quiet runs of `T_TC_Perf_PlanHeldDragFrameMeasured` (warm, MainWindow, RenderScaling). <br>1. **Panes and estimates coalesced during a drag.** At most one pane refresh and one estimate per dispatcher idle, and the read-out lags at most one frame (Ruling 291). At release, the read-out and panes show the committed geometry exactly; that is asserted. <br>2. **The plan drawn once per move:** a count check, red at 2 today. <br>3. **No hover read-out mid-drag.** It returns on release and is asserted. <br>4. `GestureFanoutTests` stays green; its counts are updated only where a change lowers them. <br>5. The ceilings are lowered to the new measured p95 + 20 % (never raised), and the A7 note is updated; if free p95 ≤ 16.7 ms, A7 is marked met. <br>6. Full `run-tests.sh` green. | claude sub-agent (csharp-developer), own worktree; observed-only |

**Who rules.** Tracks send decision requests with `coord-decide.py request --to claude-tip-corner-owner`. The owner
forwards a product or budget decision (for example the P5 ceiling if 16.7 ms is not reached) to the operator. Rulings
land in `docs/notes/rulings.md`. A session never rules on its own request. Leader designation: `claude-tip-corner-owner`,
the epoch read at dispatch.

**Termination condition per track.** One of three:
- the exit evidence is met;
- the budget is spent, and the track commits its finished phases and returns with the gap named;
- a decision request is unanswered, and the track stops with `decision request unanswered: DR-n`.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| Phases inside track G (P0 → P1 → P2 → P3 → P4b → P6) | All edit `WorkbenchController.cs`, and each phase's check counts what the earlier phases changed (GO5a, data edge; coupling test). | track G |
| G's P4b after H joins | P4b's guard fires only on byte-identical held frames, which H produces (data edge). G rebases on main after H's join. | coordinator joins H, then tells G |
| Track I after G and H join | I's floor is what remains after P4. I also edits G's files (GO5a), and it measures frame times, which need the quiet machine (GO5c). | coordinator |
| Every timing number (G's provisional before/after, I's ceiling runs) re-taken on a quiet machine before its join | The machine is a shared exclusive resource (GO5c). While G and H both build, no time is evidence. G's and H's exit evidence is counts and bytes on purpose, so they are load-proof. | coordinator |
| Joins: H, then G, then I | Each join runs the full Release gate (about 7.5 min) in the primary checkout. | coordinator |
| Rulings and their commits | `rulings.md` is written by one tool in the primary checkout. | coordinator and operator |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| G -> H | P4b needs byte-identical held frames | H's exit evidence 1; the coordinator tells G when H has joined |
| H -> owner | the hold cannot sit at the limit and stay responsive | decision request; the operator rules if it changes Ruling 285/288 behaviour |
| I -> owner -> operator | 16.7 ms not reached after P5 | decision request with the measured floor and options |
| any -> owner | a fix needs a file outside the track's owned paths | seam request; the owner grants or moves the boundary |
| G -> owner (`req-01M8Z3310EYEPKGWAQV69EX8AP`, 2026-12-03) | `Shell/ShellEvents.cs` (P0 field), `Shell/NativeMenuBuilder.cs` (P3 resync), the suite registration in `WorkbenchTests.cs` | **Boundary correction, granted.** The request expired while the owner ran H's join, and the track took its fallback (stopped, nothing committed). Granted on resume: G owns those three edits. The Spawn list and slot logic in `WorkbenchTests.cs` are unchanged. |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| One track per phase (P0, P1, P2, P3, P4b, P6) | Five of the six edit `WorkbenchController.cs`, and each check counts the previous phase's effect. Six sessions would share one authored file and would be a chain, not parallel. Folded into G. |
| P6 as its own track after G | It is the class control for the same pipeline, written by whoever has the counters in hand (P0). Folded into G. |
| P5 inside G | G's context would pass its ceiling. P5 also needs the quiet machine after H, so it is serial anyway. A fresh session (I) is context hygiene. |
| P4a inside G | It is Core, a different aggregate (the authoring session's hold), with its own tests and no shared file. Running it beside G's P0-P3 costs nothing on the critical path. |

**Cost.** Three tracks cost about 3× one session's tokens, against the about 15× worst case of the orchestrator-worker
shape (GO6). Each track pays for itself as follows:
- G and H run in parallel, which is **genuine independence**: different files, different aggregate, and one one-way data
  edge into P4b only.
- I is **context hygiene and machine time**. It needs the quiet machine and a fresh context after G's long run.

The honest critical path is H ∥ G(P0-P3) → join H → G(P4b, P6) → join G → I → join I. Parallelism saves only H's
wall time.

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | `coord leader reclaim/renew claude-tip-corner-owner`; commit this plan | seconds | CO-L; the plan is the contract |
| 2 | Bring the report onto main without the probe: check out `docs/investigations/held-drag-frame-cost.md` and its proof folder from 45aaf0d6 into main, and commit. The branch and its worktree stay until track I joins: the probe (88cd0b27) is I's reference for attribution, and it is never merged. | one commit | the tracks implement a report that must be on their base |
| 3 | Create worktrees G and H from main; spawn G and H | 2 sub-agents | independent; no shared file |
| 4 | When H reports: verify, then join H (full gate) | about 8 min | P4b needs it |
| 5 | Tell G to rebase on main and do P4b, then P6 | message | data edge |
| 6 | When G reports: verify, quiet-machine re-measure of the held and free frames, then join G | about 15 min | serial spine |
| 7 | Create worktree I from main; spawn I alone (quiet machine) | 1 sub-agent | needs G and H; machine time |
| 8 | Verify I's runs (re-take the ceiling runs), resolve any decision request, then join I | about 15 min | last change to the pipeline |
| 9 | Planned vs actual; audit entry; memory; **ask before pushing main** | - | the push is outward-facing |

## Gate record
| reviewer | mode | verdict | what changed |
|---|---|---|---|
| Test Architect (independent sub-agent, read-only, 2026-12-03) | Adversary | **BLOCK**, then conditions applied | The vacuous and missing checks it found, each verified against the cited code: <br>- H's byte identity passes on refusal (`AuthoringSession.cs:966`), so the position and limit are now asserted on each frame. <br>- Sticky versus sliding was undecided, so it went to the operator: **Ruling 290, stick**. It is a precondition for H, not a fallback. <br>- P0 "fields present" proves nothing, so the counts are pinned. <br>- H alone may turn P4b green, so P4b's red is taken on main after H; if H suffices, there is no guard. <br>- P6 accepted the section-mode no-op Notify, so that case is now 0. <br>- P3 missed Surface readers (`ElevationView`, `CommandTable`, `ModelArea`). <br>- P4b could swallow the hold copy, so the announcement is asserted. <br>- P5's median, DIP bitmap and plain-`Window` fixture hid the user's frame, so it is now p95, `RenderScaling` and the `MainWindow` handlers. |
| Coordinator (re-read after the conditions) | Adversary | proceed | Every condition is in the track cells verbatim, or tighter. The residual risk is stated below. |

**Residual risk:** macOS frame times; compositor and native-menu cost; and canvas sizes other than 615 × 645 DIP. The
ceiling is measured on this Windows ARM64 laptop only.

## Status
| Completed | Remaining | Best next action |
|---|---|---|
| Plan, doctor, Test Architect review (BLOCK, conditions applied), Ruling 290 (stick), report on main | dispatch G and H | order of operations, row 3 |
