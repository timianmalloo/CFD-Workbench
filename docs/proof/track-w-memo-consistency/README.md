---
id: proof-track-w-memo-consistency
title: "Proof - track W: Planform memo consistency inside a commit window"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, correctness, desktop, controller, planform-memo]
links:
  - { to: coordination-memo-estimates-flake-followups, rel: implements }
  - { to: proof-track-s-planform-broadcast, rel: relates-to }
  - { to: proof-track-u-stall-wait, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track W's evidence: the deterministic reproducer of U's run-6 memo failure (E1), the commit paths where Inspection and
  the session can diverge with a quiescence check on each (E2), the (a)/(b) choice (E3), the fix and its mutants, and the
  10-run load smoke (E5).
---

# Proof - track W

Branch `fix/planform-memo-consistency`, base main `12ee93ca`. One ARM64 Windows laptop at 200 %, Release builds, one
agent alone on the machine. Logs live in the session scratchpad, folder `track-w/`, outside git. Line numbers below are
**main's** (`12ee93ca`) unless a commit is named.

## 1. E1: the reproducer (red `f4860130`)

### 1.1 The window
`CompleteDirectCommandAsync` runs the command's action on the pool: `var outcome = await Task.Run(action)`
(`WorkbenchController.cs:4241`). The action commits, so the session's accepted source moves on the pool thread. Inspection
follows only in the continuation, on the UI thread (`Inspection = session.InspectAccepted()`, `:4243`). Between the two,
the UI thread is free and `Gesture` is `Busy` (`RunDirectCommandAsync`, `:4229`). Any broadcast that the UI thread runs in
that gap sees the moved session beside the old Inspection. The point-gesture commit has the same gap: `session.Apply` on the
pool (`:3805`), Inspection in the continuation (`:3806`).

### 1.2 The production broadcast
The add-station row of `Planform_MemoEqualsFreshBuild_ByContent` runs right after the field-entry row. The row's `Settle`
pumps the dispatcher four times and does not wait for the field entry's accepted sampling. That sampling is started by
`RunDirectCommandImmediate` (`_ = RefreshAcceptedAsync(...)`, `:4196`). It lands through `NotifyLanding()` (`:5099`), and
with `Gesture == Busy` that is `Notify()` (`:5112`), a full `Changed` broadcast. Its landing checks pass inside the window:
`stateVersion` is unchanged (neither `PromoteSliceAsync` nor `RunDirectCommandAsync` bumps it), and `Inspection`'s hash
still equals the sampled frame's hash, because Inspection has not followed the commit.

### 1.3 The check
`Planform_LandingInsideACommitWindow_MemoEqualsFreshBuild` (`SectionEditorTests.cs`) holds that sampling with the existing
`AcceptedSamplingHold` seam, runs the field entry (span 1400), waits until no surface build is outstanding (so the surface
timer cannot broadcast), and runs Add station (`BeginAddStation`, `PromoteSliceAsync`). The new seam `CommitLandingHold`
holds the add-station commit after its action and before Inspection follows. The check then releases the sampling. The
broadcast is the production `Notify()` at `:5112`; the check raises none. Inside it the check compares the memo with a fresh
build (section 3's comparator of track S) and records whether the session has moved.

**Red, 3 of 3 runs (deterministic):**
`MEASURE commit-window landing (1 held samplings): inside the window: memo 1119F2726486 != fresh BC8BE788EB8B`
`FAIL Planform_LandingInsideACommitWindow_MemoEqualsFreshBuild Exception: the memo differs from a fresh build inside a commit window: inside the window: memo 1119F2726486 != fresh BC8BE788EB8B`

The two digests are **exactly** U's run-6 digests (`memo 1119F2726486 != fresh BC8BE788EB8B`). One sampling was held, so
the landing broadcast is the field entry's sampling (Verified by the hold count). Whether U's run 6 had this broadcast or the
surface timer's `Notify()` (`ShowSurfaceBehind`, `:2150`, also `Notify()` while `Busy`) is **not observable** from its log
(Inferred: both fall in the same window and give the same bytes; the fix in section 3 does not depend on which).

## 2. E2: which view is correct, and the quiescence checks

### 2.1 Readers of `Planform` in the window
Every reader runs on the UI thread inside a broadcast or a later input (track S, section 1.4; the subscribers of `Changed`
are listed in track S section 9.2: `ShellHost.OnControllerChanged`, `ModelArea.OnControllerChanged`,
`MainWindow.OnWorkbenchChanged`, `NativeMenuBuilder.Sync`, `SetupWorkspaceView` and `SweepsWorkspaceView`).
- **Before the memo** (main before track S): the getter read the live session (`ReadView().Source`). In the window it
  showed the session's **new** bytes (the added station) beside the **old** Inspection (the assignments and hash before it).
- **With the memo** (main now): the key is Inspection's hash, so the stored view is returned: the **old** bytes, consistent
  with Inspection. But `CurveFor` still reads the live session on a cache miss (`Channels.View(... ReadView().Source ...)`,
  `:2105`), so the panes can show the new curve beside the old plan.
- **A mixed state is possible** both before and with the memo. The memo does not make the window consistent; it moves which
  readers are behind. Not every subscriber of the E1 broadcast reads through Inspection.

### 2.2 Paths, and whether each closes with an Inspection update then a `Notify`
`Inspection_FollowsTheSession_OnEveryCommitPath` drives each path and, after quiescence (no surface build, `Gesture` idle,
no sampling), asserts `Inspection.Authored.Binding.SourceHash` equals the session's accepted hash. For the two pool commits
it also holds the commit (`CommitLandingHold`) and asserts that the **first** broadcast after the release already carries
the moved Inspection.

| path (main line) | closes with Inspection then Notify? | quiescence check on main |
|---|---|---|
| direct command lands (`:4243` then `Notify` `:4250`, `finally` `Notify` `:4264`) | yes | pass: `b0e43787b72b` = session; first broadcast matches |
| direct command superseded: `stateVersion` moved during the await (`:4242` returns, `finally` `Notify` `:4264`) | **no**: the action committed, Inspection is never re-read | **FAIL**: Inspection `b0e43787b72b`, session `4a5137fd6f04`; the first broadcast also mismatches |
| point gesture `Apply` (`:3805`, Inspection `:3806`, `finally` `Notify` `:3833`) | yes | pass: `41e6aaa3b09f` = session; first broadcast matches |
| `RefreshAcceptedAsync` (Inspection `:5068`, `Notify` `:5078`) | yes, synchronously before its first await | pass after an undo: `4a5137fd6f04` = session |
| close (`Inspection = null`, `:5015`) | yes: Inspection and Planform are null | pass: both null |
| a direct action that returns `Refused` (the cast at `:4245`) | unreachable on main | no check: see below |
| a failed commit (the action throws `ContractError`) | the session does not move; `catch` sets the status and `Notify`s (`:4254-4260`) | not separately run |
| a refused point commit (assessment not certified) | no `Apply` runs; the session does not move | not separately run |

- **`:4242` (a defect in its own right).** `stateVersion` moves on the UI thread through `CancelSampling` (`:5135`). Two of
  its callers have no gesture guard and can run while a direct command's action is on the pool:
  `OnOptimizationCandidateAccepted` (`:5367`) and `OnSetupSeeded` (`:5384`). Each re-reads Inspection at once. If it runs
  before the action commits, it reads the pre-commit source; the action then commits and the continuation returns at
  `:4242`. Inspection stays one revision behind the session until some later re-read. The reproducer bumps `stateVersion`
  during the held await after the action committed, as the plan's E2 states; that gives the same end state.
- **`:4245` (latent).** All seven `RunDirectCommandAsync` actions (`:1046`, `:1194`, `:1228`, `:1620`, `:1632`, `:3951`,
  `:3980`) return `Committed` or throw. Every `new CommitOutcome.Refused(` in the file is outside those lambdas (grep,
  Verified); the actions that refuse by value go through `RunDirectCommandImmediate`, which handles `Refused` (`:4182-4187`).
  If one did return `Refused`, Inspection is still re-read first (`:4243`), so Inspection would not be stale; the cast
  would throw `InvalidCastException`, which the `ContractError` catch does not take, so the refusal copy would be lost and
  the `finally` `Notify` would still run. Not changed by this track (no stale state, no reachable path).
- **The window always closes** on every reachable path except `:4242`: an Inspection re-read, then a `Notify`.

### 2.3 E3: the choice
(b) needs E2 to pass on every path **and** every subscriber of the E1 broadcast to read through Inspection. Neither holds:
`:4242` fails, and `CurveFor` reads the live session. **Choice: (a).** The memo key must capture the session's current
accepted identity, so a moved session misses and the read builds fresh, as main did before the memo. The settled rows of
`Planform_MemoEqualsFreshBuild_ByContent` keep the live-session oracle.

## 3. Fixes and mutants

### 3.1 The `:4242` superseded return (red `f4860130`, green `7bd6e00c`)
- **Red:** `FAIL Inspection_FollowsTheSession_OnEveryCommitPath Exception: Inspection does not follow the session: direct
  command superseded during its await (:4242): the first broadcast after the commit landed: Inspection b0e43787b72b !=
  session 4a5137fd6f04; ... after quiescence Inspection names b0e43787b72b, the session 4a5137fd6f04` (3 of 3).
- **Fix:** when the session is the same, the continuation re-reads Inspection and the estimates after the action committed,
  whether or not `stateVersion` moved. A superseded command then restarts the accepted sampling (`preserveStatus: true`) and
  returns; the newer state keeps its status and selection.
- **Green:** every row of the check passes; the `:4242` row reads `4a5137fd6f04` = session.

### 3.2 The named mutants (scratch, reverted; `wmutants.sh`)
| mutant | killed by |
|---|---|
| delete `Inspection =` after the point `Apply` (`:3806`) | `Inspection_FollowsTheSession_OnEveryCommitPath`: `point gesture Apply (:3806): the first broadcast after the commit landed: Inspection 4a5137fd6f04 != session 41e6aaa3b09f`, and stale after quiescence |
| delete `Inspection =` in the direct-command continuation (`:4243`) | the same check: `direct command, add station (:4243): the first broadcast after the commit landed: Inspection 373a939f5893 != session b0e43787b72b`; also `Planform_MemoEqualsFreshBuild_ByContent` (`add station (in broadcast): memo 1119F2726486 != fresh BC8BE788EB8B`) |

Neither is masked by the `finally` `Notify`: the check reads the **first** broadcast after the held commit is released.

### 3.3 The memo key (choice (a)): Ruling 305 grants option A (red `f4860130`, green `04c97d52`)
- **Request:** `req-01M9AHKR3Z7FA88BA6ES3XX2T3` to `claude-followups3-owner` (options A/B/C, recommendation A, fallback B,
  deadline 3600 s). Ruled by the owner as Ruling 305 (option A). The accessor, the key and a Core
  check (`CurrentAcceptedId_ChangesOnEveryAcceptedCommitAndNotOnADraft`) are committed at `04c97d52`.
- **Option A, tried as an uncommitted probe** (the patch is `fix-a.patch` in the scratch folder): `AuthoringSession.CurrentAcceptedId
  => Volatile.Read(ref current)` (no lock, no `Run`, so no session event), and `PlanformKey` gains the session's current
  accepted id. In the window the key misses, the read builds fresh, and the view is not stored (its hash differs from
  Inspection's), as main did before the memo.
- **Probe results (Release):** `MEASURE commit-window landing (1 held samplings): inside the window: memo BC8BE788EB8B ==
  fresh BC8BE788EB8B`, `PASS Planform_LandingInsideACommitWindow_MemoEqualsFreshBuild`; `PASS
  Planform_MemoEqualsFreshBuild_ByContent` (66 comparisons, 0 mismatches; the settled rows keep the live-session oracle);
  `PASS Inspection_FollowsTheSession_OnEveryCommitPath`; guards `PASS Planform_SectionReleaseTurns_OneBuildPerKey`,
  `PASS Planform_ReadOffTheUiThread_BuildsFreshNotTheMemo`; `--rounded-tips`: all 8 `Fanout_*` checks pass;
  `--perf-ceilings`: held p95 8.01 ms (ceiling 14.2), free p95 90.72 ms (ceiling 138.1), `PASS T_TC_Perf_PlanHeldDragFrameMeasured`.
- **Mutant restoring the faulty key** (the id dropped from the key): killed, `memo 1119F2726486 != fresh BC8BE788EB8B`.
- **Session reads.** The key adds one volatile reference read and no `Run` call, so it adds no counted session event.
  `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` failed once in the probe's `--rounded-tips` run with `positive
  control: a free drag frame changed no value` (not the reads limit), and passed 3 of 3 alone. U saw the same message on
  main without this change (run 7). Its mechanism is **not identified** (budget); it is not shown to be W's.

## 4. E5: load smoke
Rule written before the runs: 0 memo FAILs in 10 `urun.sh` runs. The first attempt never ran: its wrapper left out
`urun.sh`'s `<tree>` argument, so every run exited at once (an earlier version of this section wrongly pointed at that
output). The runs below are `urun.sh <logdir> w <tree> 10 100` on the head with the fix (`04c97d52` code, Release), the
full Desktop harness at `CFD_DESKTOP_SLOTS=10` beside the Core harness (`wclose.sh` in the scratch folder).

| runs | load | wall | `Fanout_EveryGestureFrameFansOutOnce` | FAIL lines | memo FAIL runs | pane-refresh FAIL runs |
|---|---|---|---|---|---|---|
| 10 | 79.7-81.9 % | 133-139 s | PASS 10/10 | 0 in every run | 0 | 0 |

The rule is met. This is a smoke check against a base rate of 1 in 17, not proof; the proof is sections 1-3, and this
note claims no fix "under load". `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` passed in all 10 runs; its one
probe-run failure (section 3.3, `positive control: a free drag frame changed no value`) did not recur, and its mechanism
stays unidentified.

## 5. Close
- `bash tools/readiness-ring.sh` and the full `bash tools/run-tests.sh` ran after the smoke, in sequence, with their logs in
  the scratch folder (`ring.log`, `runtests.log`); their results are reported with the track's report, not in this commit.
- Register: `MEMO-KEYED-ON-A-LAGGING-MIRROR` and the `:4242` instance (`docs/lessons/defect-classes.md`).
