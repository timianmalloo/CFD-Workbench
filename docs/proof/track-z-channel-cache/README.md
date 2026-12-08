---
id: proof-track-z-channel-cache
title: "Proof - track Z: the channelViews cache key and off-thread reads"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, correctness, desktop, controller, channel-cache]
links:
  - { to: coordination-channel-cache-followups, rel: implements }
  - { to: proof-track-w-memo-consistency, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track Z's evidence: the inventory of CurveFor's readers and threads and of Channels.View's inputs (step 1), the
  off-thread read (F1, F2), the lagging key inside a commit window (F3, step 3) and its fix (F4, F5), the mutants (F6),
  the by-content check (F8) and the F7 sweep.
---

# Proof - track Z

Branch `fix/channel-cache-key`, base main `6cceb697`. One ARM64 Windows laptop at 200 %, Release builds, one agent alone
on the machine. Logs live in the session scratchpad, folder `track-z/`, outside git. Line numbers are **main's**
(`6cceb697`) unless a commit is named. The sweep script beside this note reproduces section 6.

## 1. Inventory (step 1)

### 1.1 What `CurveFor` reads
`CurveFor` (`WorkbenchController.cs:2092-2113`) answers `leading` and `trailing` from `Planform` (the track S/W memo) and
every other editable curve from `channelViews`, keyed by `SourceKey()` (`:2115-2117`):
- with a draft and analysis off: `"d:" + draft.Id + ":" + draft.Generation`;
- otherwise: `"a:" + Inspection.Authored.Binding.SourceHash`, the **lagging mirror**: a pool commit moves the session
  before Inspection follows (track W section 1.1).

On a miss it calls `Channels.View(bytes, curve, basis, generation)` (`:2107-2108`). Its inputs:

| input | source | in `SourceKey()`? |
|---|---|---|
| `bytes` (draft) | `draft.Bytes`, when analysis is off and a draft exists | yes, by `draft.Id` and `draft.Generation` |
| `bytes` (accepted) | `ReadView().Source`, the **live session** (`:365`, `frameReads.Read("snapshot", session.Snapshot)`) | **no**: the key names Inspection's hash, not the session's accepted id |
| the session itself | the `session` field (an open swaps it before Inspection follows) | no |
| `curve` | the argument | yes (the dictionary key) |
| `basis` | `"accepted"` or `"preview"`, from `draft` and `IsAnalysis` | yes, by the branch |
| `generation` | `draft.Generation`, or 0 | yes |
| `IsAnalysis` | the toggle; with a draft it picks accepted bytes | partly: the branch changes, the accepted key does not |

`SourceKey()` has a second reader: `RequestSurfaceIfChanged` (`:2122`, `surfaceKey`). See section 6.

### 1.2 Readers of `CurveFor` and their threads
Production readers (grep `CurveFor(` over `src/CfdWorkbench.Desktop`, 36 sites):

| reader | file:line | thread |
|---|---|---|
| controller: candidate draft accept | `WorkbenchController.cs:1505` | UI (called from `ResultsWorkspaceView.axaml.cs:744`, a click handler) |
| controller: assistant edit | `:1607` | the caller's thread, before the method's first await (`ModelArea.axaml.cs:1103`, UI) |
| controller: selection reconcile, gesture, nudge, report, point number | `:2273`, `:3225`, `:3355`, `:3378`, `:3400`, `:3510`, `:3514`, `:3728`, `:3753`, `:3841`, `:3864` | UI (input handlers, and `:3841` the continuation of an `await` without `ConfigureAwait(false)`) |
| controller: `ApplyPointCommandAsync` (remove point number) | `:3980` | the caller's thread, before `RunDirectCommandAsync`; the action lambda on the pool uses `Channels.View` directly (`:3999`), not `CurveFor` |
| `ElevationView.cs` | `:403`, `:613`, `:882`, `:949`, `:1165`, `:1309`, `:1378`, `:1456`, `:1519` | UI (render, input) |
| `ModelArea.axaml.cs` | `:262` | UI |
| `Panes/BrowserPane.axaml.cs` | `:156` | UI (`Changed` subscriber) |
| `Panes/PropertiesPane.axaml.cs` | `:1913`, `:1999`, `:2246`, `:2259`, `:2385` | UI |
| `PointsView.cs` | `:71` | UI |
| `RebuildPopover.axaml.cs` | `:118`, `:162` | UI |
| `Shell/ShellHost.cs` | `:1554`, `:1669` | UI |

The only `ConfigureAwait(false)` in the project that resumes controller code is `AfterPrevious` (`:2592`), which returns a
`SessionAssessment` and reads no curve (grep, Verified). The direct-command actions run on the pool (`:4244`) and none
calls `CurveFor` (read, Verified for the seven `RunDirectCommandAsync` lambdas).

**Measured (a scratch probe, not committed):** the cache path throwing on any thread but the UI thread, in the full Release
Desktop harness (`probe-harness.log`). Two checks fail, each by the same reader, and nothing else touches the cache off the
UI thread:
- `FAIL Strip_VerbReports_FormattedFromOutcomeWithUnit InvalidOperationException: PROBE-Z the channel cache was touched on thread 16, not the UI thread 2`
- `FAIL ComparePane_EstimatorAfterTwistEdit_RunsOnTheBasesRevision InvalidOperationException: PROBE-Z the channel cache was touched on thread 6, not the UI thread 2`

Stack (both): `CurveFor` <- `ChannelPointExists` (`:2273`) <- `Reconcile` <- `Notify` (`:5331`) <- the continuation of
`CompleteDirectCommandAsync` (`:4244`). **The pool reader:** a direct command awaited with no UI
`SynchronizationContext` resumes on the pool, and its `Notify` reconciles the selected channel point through `CurveFor`.
The callers are the harness's (`ControllerShellTests.cs:47`, `ComparePaneTests.cs:68`); every production caller starts the
command on the UI thread, so its continuation returns there (Inferred from the call sites above; not reachable in
production as far as the inventory shows). This is the reader class Ruling 303 named for the Planform memo, so step 2
stays: off the UI thread `CurveFor` builds fresh and never touches the cache, and the thread-id assert on the cache path
stays on.

## 2. F1 and F2: the off-thread read
**F1 red.** The thread-id assert on the cache path, alone, and `Channels_ReadOffTheUiThread_BuildsFreshNotTheCache`, which
runs the inventoried reader (a twist add-point awaited off the UI context, as `Strip_VerbReports_*` does) and a direct
pool read of every channel. **F2** is a stress guard over a phase-locked barrier (8 pool readers and the UI thread, 50
phases); the UI thread moves the draft only between barriers.

**F1 red, `f8d6242d`** (Release, `CFD_TEST_ONLY=Channels_ --harness --section-editor`):
`FAIL Channels_ReadOffTheUiThread_BuildsFreshNotTheCache Exception: an off-thread channel read: twist add-point continuation: the channel cache was touched on thread 11, not the UI thread 2; dihedral: the channel cache was touched on thread 11, not the UI thread 2; twist: the channel cache was touched on thread 11, not the UI thread 2`

The red commit also extracts `BuildChannel` (the miss path, unchanged in behaviour) as the fresh-build oracle.

**F1 green, `6958644d`.** Off the UI thread `CurveFor` calls `BuildChannel`, which reads `session.Snapshot()` directly:
neither the cache nor `ReadView`'s frame scope (`FrameReads`, also UI-thread state) is touched. The cache path
(`CachedChannel`) keeps the thread-id assert. `PASS Channels_ReadOffTheUiThread_BuildsFreshNotTheCache`.

**F2 guard (same commit):** `PASS Channels_BarrierReads_EqualThePhaseSnapshot`;
`MEASURE channels barrier: 8 pool readers and the UI thread, 50 phases, draft generations -1..49 (50 distinct), mismatches 0`.
Generation -1 is phase 0, before the drag's first frame makes a draft.

**Fixture lesson:** in the section-editor suite the UI thread has a `SynchronizationContext`, so a blocking
`GetAwaiter().GetResult()` on a controller task deadlocks (two hung runs before the red). Use the pumping `Wait(task)`.

## 3. Step 3: the lagging key (F3, red `93d9b646`, green `70f1931b`)
`Channels_LandingInsideACommitWindow_CacheEqualsFreshBuild` reuses track W's window: the field entry's accepted sampling is
held, the twist add-point (`ApplyPointCommandAsync`, a pool commit) is held by `CommitLandingHold` after its action, then
the sampling is released and lands through the production `Notify`. The check raises no broadcast.
- **F3:** the content moves. Fresh build before the commit `ACC5FB31065D`, inside the window `F2E2EE4EAD2B`.
- **Red:** `FAIL Channels_LandingInsideACommitWindow_CacheEqualsFreshBuild Exception: the channel cache differs from a fresh build inside a commit window: inside the window: cache ACC5FB31065D != fresh F2E2EE4EAD2B` (one held sampling).
- **Fix:** `ChannelKey(Session, AcceptedId = session.CurrentAcceptedId, DraftId, DraftGeneration, IsAnalysis)`, every
  input `BuildChannel` reads (section 1.1). Inspection's hash is no longer in it.
- **Green:** `inside the window: cache F2E2EE4EAD2B == fresh F2E2EE4EAD2B`.
- **F4:** the key and the bytes are not read from one snapshot, so the id is re-read after the build, and the view is
  stored only if it still equals the key's id. `Channels_CommitBetweenKeyAndBuild_NotStored` commits through the
  `ChannelKeyRead` seam between the key read and the build, then undoes; the undo brings the old id back (`07c009a3...`
  before, `2caf6bf9...` moved, `07c009a3...` after), so a wrongly stored view would answer it. Green:
  `cache 3FC27A3220F7 == fresh 3FC27A3220F7`.
- **F5:** the fix changes **only the channel key**. `SourceKey()` is unchanged and keeps one reader, the surface request
  (`RequestSurfaceIfChanged`; section 6 rules it out). `Planform_SectionReleaseTurns_OneBuildPerKey`, the Planform memo
  checks and `Inspection_FollowsTheSession_OnEveryCommitPath` pass beside the channel checks (11 PASS, 0 FAIL);
  `GestureFanoutTests` run in the full gates (section 5).

## 4. F6 mutants (scratch `zmutants.py`, each applied to `70f1931b`, built Release, run, reverted)
| mutant | result |
|---|---|
| M1 key without the session's accepted id (the mirror's id) | killed: `FAIL Channels_LandingInsideACommitWindow_CacheEqualsFreshBuild ... cache ACC5FB31065D != fresh F2E2EE4EAD2B` |
| M2 the off-thread branch removed | killed: `FAIL Channels_ReadOffTheUiThread_BuildsFreshNotTheCache ... the channel cache was touched on thread 11, not the UI thread 2`; also `FAIL Channels_BarrierReads_EqualThePhaseSnapshot` |
| M3 the cache disabled | killed: `FAIL Channels_OneBuildPerKeyPerTurn ... settled: 3 builds of dihedral@ChannelKey { ... }` |
| M4 `draft.Generation` dropped from the key | survived at `70f1931b` (the dragged twist point was `SpanOnly`, so frames 1 and 2 gave the same content `F2E2EE4EAD2B`). **Killed at `f61788d8`** (track Z3): the drag takes a `ValueOnly`/`Free` point, frames 1 and 2 differ (`52318259E087`, `32D8F9CE6F1C`, draft generation 2): `FAIL Channels_CacheEqualsFreshBuild_ByContent ... twist drag frame 2 (in broadcast) twist: cache 52318259E087 != fresh 32D8F9CE6F1C` |
| M5 a view stored when its id does not match | killed: `FAIL Channels_CommitBetweenKeyAndBuild_NotStored ... cache F5CC73C6C605 != fresh 3FC27A3220F7` |

## 5. F8 and the close
- **F8:** `Channels_CacheEqualsFreshBuild_ByContent`, every channel, settled and inside every `Changed`/`SectionChanged`
  broadcast, over file open, field entry, add station, twist add-point, rail drag frames, Esc, release, a twist drag and
  Esc, undo, redo, the analysis toggle, section entry and landing, the toggle in section, and reopen: 237 comparisons, 0
  mismatches. It was added with the fix (`70f1931b`), not red first: it is the settled guard, as the Planform check is.
- **Close gates (`zclose.sh` at `4bfef12f`, Release rebuilt first):**
  - perf ceilings: exit 0, `PASS T_TC_Perf_PlanHeldDragFrameMeasured`, held p95 8.17 ms (ceiling 14.2), free p95 101.15 ms
    (ceiling 138.1);
  - readiness ring: exit 0, `READINESS-COUNTS pass=104 fail=0 miss=0 skip=0 exit=0` (`LISTED-STALE
    Readiness_SectionReleaseFreeze_Under50Ms passed`, not this track's);
  - `run-tests.sh`: **TESTS-RED** (412 s). Core 1093 pass; Desktop 1064 pass, 1 skip, 4 failed, all from `--views --part=1/2`:
    `FAIL ElevationView_DoubleClickOnTwistCurve_AddsPoint Exception: Twist add did not select the new point` and
    `FAIL Elevation_AutomationPeers_BandGroupChannelNamesCarryValueAndUnit Exception: twist child: expected Twist, point 5 of 7, ... actual Twist, point 5 of 8`
    (the other two are the suite exit and the harness exit).
- **The regression is this track's (Verified).** Both fail 2 of 2 alone at the head. Bisect: the controller of `6958644d`
  (F1 green) passes both, and `70f1931b` (the key fix) fails both. One hypothesis was tested and **falsified**: that
  `ReadView()`'s frame scope hands back a pre-commit snapshot under the new id. Building only from a snapshot whose id
  matches the key left both failures unchanged; the probe was reverted. **The mechanism is not identified.** The twist add
  from the elevation view does not select its new point, which means `ChannelPointExists` (via `CurveFor`) does not see
  the point when the selection is reconciled.
- **Superseded by section 7 (track Z3):** the mechanism is measured, the two checks are fixed and the close gates are green.
  count) across the elevation double-click's `AddAtAsync` (`ElevationView.cs:918`).

## Residual risk
- **M4 is killed** (section 4, `f61788d8`); the key keeps the generation.
  `Channels.View` takes it as an input. Next control: a channel drag that changes the channel's content per frame.
- **The F4 guard compares ids, not bytes:** a commit and an undo both inside one build would pass it (ABA). It is not
  reproduced and needs two pool commits inside one UI-thread build.
- **The pool reader is a harness shape** (a command awaited off the UI context); no production path is shown to reach it.
- **`sectionViews` (`:239`) has the same lagging key; it is track Z2.**

## 6. F7 sweep
Root `src/CfdWorkbench.Desktop/**/*.cs`, token set `Dictionary<`, `Key;`, `memo`, `cache`, `SourceKey(`, `.SourceHash`,
`Inspection` (case-insensitive for `memo` and `cache`). One pass: `python docs/proof/track-z-channel-cache/sweep.py`
prints one row per matching line (348 rows at `6cceb697`) and exits 1 if a store row has no verdict.
- **294 read rows:** the line reads or passes the value and stores nothing keyed on it.
- **54 store rows:** a field that holds a value. Each has a verdict in `VERDICTS` (`--fields` prints them).
- **Fixed, red first:** `channelViews`/`channelViewsKey` (red `93d9b646`, green `70f1931b`).
- **To fix, Z2:** **`sectionViews`** (`:239`): `SectionViewKey` (`:5301`) names Inspection's accepted id and hash, and the
  value is `session.ProfileAt` (`:4715`), the live session. Not in this run.
- **Ruled out, the other two named rows:** `surfaceKey` (`:294`) is a request gate, not a stored value, and the request
  reads the live session; `analysisProjectionKey` (`:329`) is keyed by the live snapshot's freshness key.
- The sweep re-run at the head counts more rows (the track's own lines); every store row still has a verdict.
- **Outside the root:** none registered yet.

## 7. The views regression (track Z3): the mechanism, measured
**Result first: the product is right and the check's wait was wrong.** At `70f1931b` the channel cache answers the live
session inside the commit window, as Ruling 305 chose. `ElevationView_DoubleClickOnTwistCurve_AddsPoint` waited on the
twist point count as its signal that the add had finished. That signal now arrives before the command's completion selects
the new point. Its `finally` then decides whether to undo from `Inspection`, which still lags, so it skips the undo. The
add stays, and `Elevation_AutomationPeers_*` (the next check on the shared window) reads 8 twist points instead of 7: a
cascade, not a second defect.

**Probe** (scratch `track-z3/probe.py`, not committed): one line per twist `CachedChannel` call (key, hit or miss, the
cached point ids, Inspection's id, the session's id, the gesture), per build, per `ChannelPointExists`, per queued
`Reconcile`, and at the direct command's completion. Both checks run together, Release, `--harness --views`.

**Head (`57514b49`, `probe-head2.log`), both FAIL:**
- line 194: `CC curve=twist key=cee18e29/-/0/False prev=c9be003f/-/0/False hit=False insp=c9be003f sess=cee18e29 gesture=Busy`
- line 196: `CC-BUILT ... key=cee18e29 stored=True n=8 ids=cv-0,cv-1,cv-2,cv-7,cv-3,cv-4,cv-5,cv-6`
- line 198: `DIRECT-DONE outcome=Committed sess=cee18e29 insp=c9be003f select=cv-7`
- line 200: `EXISTS curve=twist vertex=cv-7 found=True`; line 201: the queued `Points` selection is kept.

The pool commit moved the session (`sess=cee18e29`) while Inspection still named `c9be003f`. A render read the twist
channel, missed under the new id and built 8 points (lines 194-196). The check's `Pump(() => f.Curve("twist").Points.Count
== before + 1)` became true there, with the gesture still `Busy`, and the check read `Selection` before line 198-201 ran.
The selection itself is correct: the completion selects `cv-7` and `ChannelPointExists` finds it. After the throw, the
`finally` compared Inspection's hash with the original. Inspection had not followed yet, so the hashes were equal, no
undo ran, and the undo's `Pump` was already true. The key never returns to `c9be003f` in the rest of the log.

**Base (`6958644d` controller, the same probe, `probe-base.log`), both PASS:**
- 4 reads before the completion, for example: `CC curve=twist key=a:373a939f... hit=True cached=n=7 ... insp=8f776b88 sess=3a6b9c8b gesture=Busy`
- line 309: `DIRECT-DONE outcome=Committed sess=3a6b9c8b insp=8f776b88 select=cv-7`
- line 310-312: the key moves to `a:bb2eff3e...` only now (Inspection followed), the build has 8 points, and line 313
  `EXISTS ... vertex=cv-7 found=True`.

At the base the cache answered the **old** 7-point channel after the session had moved: the F3 defect itself. The check
passed because of it: the 8th point and the selection became visible in one synchronous continuation.

**One more measurement:** the first probe also called `session.Snapshot()` on every logged read, and with it both checks
passed. The extra lock and work moved the timing, so the count and the selection landed together again. A probe that only
reads fields reproduces the failure. This is a timing race in the check, not a stale cache.

**Decision:** the mechanism does not show that the channel cache must agree with Inspection. It shows that the check used
the lagging mirror as a completion signal. No decision request is needed, and the controller is not changed. **Fix
(test-side, red is the two checks):** the add waits for the command to finish (`Gesture == Idle`) as well as the count. The
`finally` waits for the gesture to end and decides on the undo from the session's accepted id, not Inspection's hash.
Sweep of the class (`Pump` on a channel count, an undo guard read from Inspection) over
`tests/CfdWorkbench.Desktop.Tests/*.cs`: one more guard, `ElevationTests.cs:496` (the dihedral drag's `finally`). Its
`try` already waits for `Gesture == Idle && Draft is null`, so it is not red today. It gets the same session-id guard.

### 7.1 Z3 results (head `f61788d8`, Release rebuilt by each gate)
- **Red:** the two checks, at `57514b49`: `FAIL ElevationView_DoubleClickOnTwistCurve_AddsPoint Exception: Twist add did not
  select the new point`; `FAIL Elevation_AutomationPeers_BandGroupChannelNamesCarryValueAndUnit ... actual Twist, point 5 of 8`.
- **Green (`70342832`):** `PASS ElevationView_DoubleClickOnTwistCurve_AddsPoint`, `PASS Elevation_AutomationPeers_*`,
  `PASS Elevation_DragDihedralPoint_BandAnd3dFollowBeforeRelease` (the swept guard). The controller is unchanged, so F1-F5
  hold: the six `Channels_` checks pass, the thread assert stays on.
- **Mutants M1-M5 (scratch `zmutants.py` has five; there is no M6) on `f61788d8`:** all killed. M1 by
  `Channels_LandingInsideACommitWindow_*` (`cache ACC5FB31065D != fresh F2E2EE4EAD2B`); M2 by
  `Channels_ReadOffTheUiThread_*` and `Channels_BarrierReads_*` (thread 11 and 16, not the UI thread 2); M3 by
  `Channels_OneBuildPerKeyPerTurn` (3 builds of one key); M4 by `Channels_CacheEqualsFreshBuild_ByContent`
  (`cache 52318259E087 != fresh 32D8F9CE6F1C`); M5 by `Channels_CommitBetweenKeyAndBuild_NotStored`
  (`cache F5CC73C6C605 != fresh 3FC27A3220F7`).
- **Close gates (`zclose.sh`):** perf exit 0, `PASS T_TC_Perf_PlanHeldDragFrameMeasured`, held p95 10.11 ms (ceiling 14.2),
  free p95 97.07 ms (ceiling 138.1); readiness ring exit 0, `READINESS-COUNTS pass=104 fail=0 miss=0 skip=0 exit=0`
  (`LISTED-STALE Readiness_SectionReleaseFreeze_Under50Ms passed`, not this track's); `run-tests.sh` exit 0, **TESTS-GREEN 414 s**.
- **Residual:** the cache answers the live session inside the commit window, so a view can show a new point one frame
  before the command's completion selects it. That is Ruling 305's choice; no check relies on the old order now.
