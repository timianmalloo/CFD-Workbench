---
id: proof-track-s-planform-broadcast
title: "Proof - track S: Planform memo and one model-area refresh per section landing"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, performance, desktop, readiness, section-editor, controller]
links:
  - { to: coordination-controller-and-stall-followups, rel: implements }
  - { to: proof-track-r2-section-release, rel: relates-to }
  - { to: proof-track-r1-view3d, rel: relates-to }
review-by: "2026-12-21"
summary: >-
  Track S's evidence: the D6 inventory and the memo key written before coding, the D8 timing rule written before any
  timing run, the red counts, the memo correctness table and mutants, the per-site broadcast table, and the budget runs.
---

# Proof - track S

Branch `perf/planform-memo-one-broadcast`, base main `9a845b69`. One ARM64 Windows laptop at 200 %, Release builds, one
agent alone on the machine. Logs live in the session scratchpad, folder `track-s/`, outside git.

## 1. D6 inventory (written before any code)

### 1.1 The getter's inputs (`WorkbenchController.cs:1670`, main)
`Planform => Inspection is null ? null : Planform.View(!IsAnalysis ? draft?.Bytes ?? ReadView().Source : ReadView().Source,
draft is null || IsAnalysis ? "accepted" : "preview", IsAnalysis ? 0 : draft?.Generation ?? 0)`.
It reads `Inspection` (null test), `IsAnalysis`, the `draft` field (`Bytes`, `Generation`), and the session's accepted
source through `ReadView()` (`frameReads.Read("snapshot", session.Snapshot)`, `:365`).

### 1.2 `Planform.View` reads only its three arguments (Verified, `src/CfdWorkbench.Core/PointModel.cs:49-58`)
It calls `FoilSource.Parse(source)`, `Project(definition, ...)` and `parsed.Authored()`: functions of the parsed bytes.
`basis` and `generation` are copied into the record. No static or instance state is read (no static cache in
`PointModel.cs`; grep for `static .*Dictionary|Cache|ThreadStatic` in the parser and model files is empty).

### 1.3 Writers of the arrays (none writes in place)
- **`draft.Bytes`** (`SessionDraft.Bytes`, `AuthoringSession.cs:46`). The controller's `draft` field is assigned whole
  records only: `:2288`, `:2296`, `:2356`, `:2389`, `:3064`, `:3084`, `:3294`, `:3377`, `:3755`, `:3803`, `:4705`,
  `:4724`, `:4889`, `:4974`, `:5122` (null or a session record). Every record the session hands out is
  `Copy(d) => d with { Bytes = d.Bytes.ToArray() }` (`AuthoringSession.cs:1301`), a fresh array per snapshot.
- **Snapshot `Source`** (`SessionView.Source`): `SnapshotCore` builds it from `CurrentBytes`
  (`AuthoringSession.cs:704`), which decodes the stored base64 chunks into a **new array on every call**.
- **In-place write sweep** over `src/**/*.cs`: element assignment or `++/--/+=` on `Bytes[...]`/`Source[...]`,
  `AsSpan().Fill/Clear/Reverse/Sort`, `Array.Fill/Clear/Reverse/Sort/Copy` into them, `CopyTo(... .Bytes|.Source)`,
  `MemoryMarshal`: **no match**. Readers that cache by reference already exist (`SectionCanvas.cs:556`, `:566`,
  `SectionEditorView.axaml.cs:203`).
- **Consequence for the key.** `draft.Bytes` is stable per draft record, so the preview source is keyed by
  **reference**. The accepted source is **not**: `ReadView().Source` is a new array on each read outside a frame scope,
  so a reference key would never hit. The accepted source is keyed by its content hash,
  `Inspection.Authored.Binding.SourceHash`, which every accepted-state change re-reads (`Inspection = session.InspectAccepted()`
  at `:3065`, `:3123`, `:3737`, `:4119`, `:4174`, `:4709`, `:4742`, `:4759`, `:4999`, `:5103`, `:5290`, `:5307`; null at
  `:4946`).
- `assume:` the session's accepted source changes only through controller calls that re-read `Inspection` before the next
  broadcast. Confirmed by: the memo table rows below (undo, redo, release, file open, section finish) and a stored view
  is only kept when its `SourceHash` equals the key's hash. Breaks if: a background writer moves the session and a UI read
  comes before `Inspection` follows; the memo then shows the revision `Inspection` describes (one revision behind the
  session) until the landing re-reads it, where main would show the session's newer bytes beside the older `Inspection`.

### 1.4 Readers and threads
Every reader is an Avalonia control, pane or controller method (pointer, key, layout or `Render` overrides, and the
broadcast handlers), so it runs on the UI thread. Counts on main: `PlanCanvas.cs` 50, `ElevationView.cs` 10,
`PropertiesPane.axaml.cs` 4, `PropertiesView.cs` 3, `WorkbenchController.cs` 3, `ModelArea.axaml.cs` 2,
`RebuildPopover.axaml.cs` 1, `View3d.cs` 1 (`ShellHost.cs`'s 3 matches are `WorkspaceId.Planform`, not the getter).
None of these files reads it from `Task.Run` or a thread-pool callback. The memo asserts it runs on the UI thread, and the
full harness runs with the assert on (section 6).

### 1.5 The memo key (written before coding)
- **Inputs:** `Inspection` (null gives null), `IsAnalysis`, the draft (`Bytes` by reference, `Generation`), and the
  accepted source (by `Inspection.Authored.Binding.SourceHash`).
- **Key:** `(object Source, string Basis, long Generation, bool IsAnalysis)`, where `Source` is `draft.Bytes` (reference
  equality) in the preview case and the accepted hash string (ordinal equality) otherwise; `Basis` and `Generation` are
  computed exactly as main's getter computes them.
- **One entry.** The memo holds the last key and view; a new key replaces it.
- **A failed parse is not stored.** Every read rebuilds and throws the same `ContractError` code, as on main
  (`simplify:` failures are rare; ceiling: one parse per read of an unparseable draft; upgrade when a count check shows it).
- **A view whose `SourceHash` differs from the accepted key's hash is returned and not stored** (1.3's assumption).

### 1.6 `SectionChanged` sites (D7; line numbers on main)
`NotifySection()` (`:3031`) raises `SectionChanged` then `Notify()` (`Changed`). It is called 7 times (`:2351`, `:2400`,
`:2517`, `:3054`, `:3070`, `:3087`, `:4902`), not 8 as the plan states (grep of `NotifySection();`, Verified).
`SectionChanged` alone: `:2365` (step landed, before the assessment), `:2401` (cursor moved), `:2422` (Finish greys at
once), directly at `:2305` (section entered), and `:4990` (foil closed, then `Notify()` after a selection check).
Subscribers: `ModelArea.OnControllerChanged` (`ModelArea.axaml.cs:474`, the same handler as `Changed`),
`ShellHost.OnSectionChanged` (`Shell/ShellHost.cs:481`, the strip's step report and section chrome). Tests subscribe
probes only.

## 2. D8 timing rule (written before any timing run)
- **Load.** A run counts as quiet when its load (the `READINESS-LOAD` line, the FAIL line's load, or the orbit's line in
  the same process when the check prints none) is below 3.0 (Ruling 298). A run at or above 3.0 is recorded and does not
  count, for or against.
- **SectionReleaseFreeze alone** (`alone.sh`): **cleared** when 3 of 3 consecutive quiet alone runs print
  `PASS Readiness_SectionReleaseFreeze_Under50Ms`, and 3 rings of `bash tools/readiness-ring.sh` exit 0 with the line
  removed. Any quiet FAIL means not cleared; no re-run clears a FAIL. Not cleared means the line stays, the floor is
  reported with an attribution whose parts sum within 10 % of the timed block, and a decision request goes to the owner.
- **p95 claims (item 5).** Three quiet `--perf-ceilings` runs before (main's code) and three after. The statistic is the
  **median of the 3 per-run p95s**, for held and for free. A gain is claimed only when the before-median minus the
  after-median is **larger than the spread (max - min) of the 3 before runs**; otherwise the result is "no change shown".
- **The measurement is fixed (C9).** No check's timed region, sample count, percentile or warm-up changes in the diff.

## 3. Item 1: the memo (red `ee4cd211`, green `e59034e9`)
- **Red:** `FAIL Planform_SectionReleaseTurns_OneBuildPerKey Exception: one Planform build per key per turn (main: 33 in the
  release turn, track R2); turn 0 built key 373a939f5893/17e9997/0/cad 19 times; turn 1659994 built key 373a939f5893/2911cc5/1/cad 33 times`.
  **Green:** 1 build in the only turn that built.
- **Key change found by the table.** The first green run failed the "file open (reopen)" row inside a broadcast:
  `Adopt` swaps the session before it re-reads `Inspection` (`WorkbenchController.cs` `Adopt`), so the key also holds
  the session reference. This was a gap in 1.3.
- **Memo table** (`Planform_MemoEqualsFreshBuild_ByContent`, content comparator, 67 comparisons, 0 mismatches, also run
  inside every `Changed`/`SectionChanged`): file open, field entry (span 1400), add station, drag frames 1-3, draft
  cancel (Esc), release, undo, redo, analysis toggle on/off (workspace and section), section entry, section step landing,
  failed parse (`throws DSL-VERSION` on 3 memo reads and the fresh build), reopen. Comparator negative control: 10 of 10
  field changes reported; two builds are not record-`==`.
- **Mutants** (scratch, reverted): ignore session - killed by "file open (reopen)"; ignore accepted hash - killed by
  "field entry"; ignore draft bytes - killed by "section entry" (the entry draft has generation 0); ignore IsAnalysis -
  killed by "analysis toggle on (section)"; never clears - killed by "field entry". Ignore generation - **equivalent**:
  every generation step is a new array (`Copy`), so the bytes reference already differs. Basis has no field: it is a
  function of draft null and IsAnalysis.
- **D6 UI-thread assert: not met.** `Dispatcher.UIThread.VerifyAccess()` in the getter made
  `Readiness_SectionReleaseFreeze_Under50Ms` throw `InvalidOperationException: Cannot perform this operation while
  dispatcher processing is suspended` at fixture open in 3 of 3 `--readiness` runs; without it the check ran (60.37 ms).
  The tripping reader is not identified. `87fe7ca2` replaces the assert with an `assume:` marker. Open for the owner.

## 4. Item 2: one model-area refresh per landing (red `ee4cd211`, green `1f75fa35`)
- **Red:** `FAIL Section_EachLanding_RefreshesModelAreaOnce Exception: one model-area refresh per section broadcast:
  NotifySection:AssessCurrentSectionAsync refreshed the model area 2 times; ...`. **Green:** every site 1.
- **Shape.** The two events stay: `ShellHost.OnSectionChanged` (strip) needs `SectionChanged` and the panes need
  `Changed`. `NotifySection` sets `ChangedFollows` while it raises `SectionChanged`; `ModelArea` skips that one and
  refreshes on `Changed`. `SectionChanged` raised alone still refreshes `ModelArea`.
- **Site table** (22 broadcasts, captured inside the last handler of each broadcast; `MEASURE section-site` lines):
  SectionChanged alone - EnterSectionAsync (x3), QueueSectionStep (x4, Finish greys), ApplySectionStepAsync (x2, step
  landed), MoveSectionCursorAsync (x2), CloseFoil: 1 refresh on main and branch. NotifySection - AssessCurrentSectionAsync
  (x5), MoveSectionCursorAsync no-op, CancelSection, FinishSectionAsync refused and done: 2 on main, 1 on the branch.
  Not exercised: the refused step (`ApplySectionStepAsync` catch) and recovery resume.
- **Captures** (text dump of every named or text-bearing control: panes, status strip, mode bar): 22 of 22 hashes
  identical, main vs branch; main's own two runs identical. Each capture also equals the dump after one more forced
  `ModelArea` refresh.
- **Unsubscribe mutant** (ModelArea not on `SectionChanged`): killed - `SectionChanged:QueueSectionStep: 'Button#ModeFinishButton visible enabled' then 'visible disabled'`.

## 5. Item 3: reads swept
Every whole-view `Planform` read, R1's `ElevationView.OnPointerPressed` included, now reads the memo; the count check's
last turn (a Side elevation key and `SliceChipName`) builds 0 views. No reader changed.

## 6. Item 4: budget (D8 rule) - not cleared
| run | before (main code) worst ms (load) | after `1f75fa35`/`87fe7ca2` worst ms (load) |
|---|---|---|
| 1 | 90.49 (0.34) | 69.16 (1.29) |
| 2 | 87.71 (1.52) | 86.36 (0.51) |
| 3 | 77.20 (0.39) | 61.92 (0.33) |
Plus 60.37 (0.56) in the probe run. All quiet, all FAIL: **not cleared**. The line stays and the pin stays 1. No new
attribution was taken (budget stop); R2's parts put the remaining turn in two layout+render passes and the step
broadcast's pane refresh. Decision request below.

## 7. Item 5: keep-green and p95 (D8 rule)
| | before p95 (3 runs) | median | spread | after p95 | median | gain | claimed |
|---|---|---|---|---|---|---|---|
| held | 15.37, 14.89, 16.48 | 15.37 | 1.59 | 5.68, 6.46, 5.45 | 5.68 | 9.69 | yes |
| free | 109.97, 108.90, 98.74 | 108.90 | 11.23 | 100.22, 95.19, 85.09 | 95.19 | 13.71 | yes (by 2.5 ms) |
- `bash tools/readiness-ring.sh`: exit 0 (1 ring). `--self-test`: exit 0, PASS.
- `bash tools/run-tests.sh` at `87fe7ca2`: **not green.** Core 1090, Analysis 383, Cli 51 pass; Desktop 1053 pass,
  1 fail: `FAIL T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged InvalidOperationException: 6 accepted-state reads
  repeated within a free frame ... frame 9: document.snapshot x8`. Alone it passes 3 of 3, so the failure is intermittent.
  Whether it also happens on main is not measured.

## 8. Correction and resume (2026-12-08, coordinator's resume)
- **Correction.** Commit `d495b2b1`'s message says a decision request was sent. It was not: `coord-decide.py` refused
  it for missing flags. The real request is **`req-01M9A73AW8P0E1BKZRPB83CEQM`** (options A/B/C, recommendation and
  fallback A, deadline 3600 s).
- **Pane-refresh failure is an S regression (Verified by bisect).** Full Release Desktop harness, 2 runs each:
  `ee4cd211` (main's behaviour + test seam) PASS 2/2; `e59034e9` (memo) FAIL 2/2; head `d495b2b1` FAIL 2/2 (and once
  `T_TC_10_PlanDragFrameDrawsThePlanOnce`, `F1 F2 ...`). It passes alone 3/3.
- **Cause (partly measured).** The memo adds no session read per access: the key reads only controller fields. A
  scratch probe printing every `Notify()` during a drag names the extra broadcast: `Notify() <- RefreshAcceptedAsync`
  (the accepted-sampling continuation) running inside `CheckMovingDragWrites`'s free frames, outside the frame's read
  scope. Its whole pane refresh is the repeated `document.snapshot x8, read-runs x7, ...`. Free-frame session events:
  116 before the memo, 135 after. Why the landing now falls in a free frame is **not shown** (Inferred: the memo
  shortens UI-thread work, so the drag starts before the sampling lands). No fix is committed and no red is written.
- **D6 assert: not met, and the assumption in 1.3/1.4 is false.** A thread-id assert (`Environment.CurrentManagedThreadId`
  against the id captured at construction; no dispatcher call) fails 39 checks in the full harness (64 lines), and the
  readiness ring exits 1 (`the harness exited 70`). Off-thread readers: `WorkbenchController.CurveFor`
  (`WorkbenchController.cs:2083`, 28 failures) and `ApplyPointCommandAsync` (`:3968`, 4), reached from thread-pool
  callers. The memo fields are therefore read and written off the UI thread at head: a race. The assert is not
  committed. Recommended next change: off the UI thread, bypass the memo (build fresh), with a check that reads
  `Planform` from `Task.Run`.
- **p95 medians** come from `p95.py` beside this note (output below), not from hand arithmetic.

```
held: before [15.37, 14.89, 16.48] median 15.37 spread 1.59; after [5.68, 6.46, 5.45] median 5.68; gain 9.69 -> claimed
free: before [109.97, 108.9, 98.74] median 108.90 spread 11.23; after [100.22, 95.19, 85.09] median 95.19; gain 13.71 -> claimed
```

## 9. Track S2 (Ruling 303): the memo race and the landing inside a drag frame

### 9.1 The memo race (red `ab158005`, green `92b500f4`)
- **Red:** `FAIL Planform_ReadOffTheUiThread_BuildsFreshNotTheMemo Exception: an off-thread Planform read: frame 1 (racing):
  the Planform memo was touched on thread 15, not the UI thread 2`. The check reads `Planform` from `Task.Run` while the
  UI thread runs drag frames, then compares a pool read and the memo with a fresh build by content (section 3's comparator).
  The red commit adds the memo path's thread-id check (the id captured at construction; no dispatcher call).
- **Green:** off that thread the getter calls `BuildPlanform` and never reads or writes the memo; the memo path
  (`MemoisedPlanform`) keeps the check and throws. The full Release Desktop harness with the check on: 1055 pass, 0 fail,
  1 skip. S's 39 failures are gone because the pool readers (`CurveFor`, `ApplyPointCommandAsync`) no longer reach the memo
  path; the check was not loosened. The section 8 `assume:` marker is removed.
- **Residual (Inferred):** `BuildPlanform` off the UI thread still reads controller fields (`Inspection`, `draft`,
  `IsAnalysis`) that the UI thread replaces by reference, as main's getter did before the memo. Not in S2's scope.

### 9.2 The landing inside a drag frame (red `312f60de`, green `dff0275b`)
- **Reproducer:** `Fanout_AnAcceptedSamplingLandingInsideADragFrameFansOutOnce` (`GestureFanoutTests.cs`, `--rounded-tips`).
  The `AcceptedSamplingHold` seam holds `RefreshAcceptedAsync` after its sampling and before it lands. A twist-lane drag
  commits, an undo starts the sampling (held), a second drag opens its draft, and the hold is released inside the next
  frame. No timer and no load decide where the landing falls.
- **Red on main's behaviour (seam only), 2 of 2:** `an accepted sampling landing inside a drag frame: 2 Notify, 2 pane
  refreshes (limit 1/1)`.
- **Fix (Ruling 296's pattern):** the landing's post-await `Notify` calls (success and `ContractError`) go through
  `NotifyLanding`. Outside a gesture it is `Notify`. During one it sets a flag; the next frame's `Notify` clears it, and a
  gesture end that raises no `Notify` of its own (a section gesture's Escape returns without one) gets one posted.
- **Captures** (SHA-256 of the shell's control-text dump, `\d+ ms` normalised): after the next frame `5B5524E7CF1A`, after
  release `E2204FEC18B9`, after the surface settles `E2204FEC18B9` - identical on main's behaviour (2 runs) and with the fix.
- **Mutant:** the landing's `Notify` restored - killed: `2 Notify, 2 pane refreshes (limit 1/1)`. Reverted.
- **Subscribers of `Changed`** (grep `Changed +=` over `src/`): `ShellHost.OnControllerChanged` (panes, status strip, mode
  bar), `ModelArea.OnControllerChanged`, `MainWindow.OnWorkbenchChanged`, `NativeMenuBuilder.Sync`,
  `SetupWorkspaceView.OnControllerChanged`, `SweepsWorkspaceView.OnControllerChanged`. None reads the landing's state
  (`Frame`, `Provenance`, the status text) between frames: each gets it at the next point-drag frame (each frame calls
  `Notify`) or at the gesture's end (`Notify` on release, cancel and refusal; the posted `Notify` otherwise). The landing
  raises no narrower event, so no subscriber had a second path to lose.
- **Not covered by a check:** the posted `Notify` for a gesture end that raises none (a section drag ended by Escape
  after a deferred landing). No mutant was run against it.

### 9.3 Close
- **3 full Release Desktop harness runs at `dff0275b`:** 1056/0/1, 1055/2/1, 1056/0/1 (pass/fail/skip).
  `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` and `T_TC_10_PlanDragFrameDrawsThePlanOnce` passed 3 of 3. Run 2
  failed `T_TC_10_PlanHeldFramesDoNoViewWorkAndReleaseAtTheLimit` (`27 held frames after the first refreshed the panes 0
  times and drew 1 surfaces, expected 0 and 0`), so `--rounded-tips` exited 1. It is a surface draw, not a `Notify`, and is
  not one of Ruling 303's checks. Whether it is S2's is **not measured** (1 of 3 here, 0 in the run-tests and the race-fix
  runs); open for the owner.
- **p95 (D8 rule, `p95.py`, S's before logs, 3 quiet `--perf-ceilings` runs at `dff0275b`):**

```
held: before [15.37, 14.89, 16.48] median 15.37 spread 1.59; after [5.67, 6.95, 8.14] median 6.95; gain 8.42 -> claimed
free: before [109.97, 108.9, 98.74] median 108.90 spread 11.23; after [99.19, 102.75, 113.34] median 102.75; gain 6.15 -> no change shown
```
  S's held claim still holds. S's free claim **no longer holds** under the rule: the gain (6.15 ms) is below the before
  spread (11.23 ms).
- **Readiness ring:** `bash tools/readiness-ring.sh` exit 0, `READINESS-COUNTS pass=104 fail=0 miss=0 skip=0`, wall 116 s.
  It printed `LISTED-STALE Readiness_SectionReleaseFreeze_Under50Ms passed`; the line stays listed (Ruling 303; clearing it
  is not S2's scope and one pass is not S's 3-of-3 rule).
- **`bash tools/run-tests.sh`:** TESTS-GREEN 419 s - Core 1090, Desktop 1057, Analysis 383, Cli 51 passed, 0 failed;
  Python 16 ran.
