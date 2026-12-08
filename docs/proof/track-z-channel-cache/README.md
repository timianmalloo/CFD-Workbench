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

## Status at the budget stop (64 tool calls)
- **Done:** inventory and sweep table (`71cd42cb`); F1 red (`f8d6242d`).
- **Not done:** F1 green (off-thread branch) and F2; F3/step-3 red and fix (F4, F5); the `sectionViews` red and fix; F6
  mutants (script ready in the scratch folder, `zmutants.py`); F8; close gates (`zclose.sh`); register; closing audit.
- **The tree's head is red on purpose** (the assert is on, the off-thread branch is not): do not join it as it stands.
- **Fixture lesson:** in the section-editor suite the UI thread has a `SynchronizationContext`, so a blocking
  `GetAwaiter().GetResult()` on a controller task deadlocks (two hung runs). Use the pumping `Wait(task)`.

## 6. F7 sweep
Root `src/CfdWorkbench.Desktop/**/*.cs`, token set `Dictionary<`, `Key;`, `memo`, `cache`, `SourceKey(`, `.SourceHash`,
`Inspection` (case-insensitive for `memo` and `cache`). One pass: `python docs/proof/track-z-channel-cache/sweep.py`
prints one row per matching line (348 rows at `6cceb697`) and exits 1 if a store row has no verdict.
- **294 read rows:** the line reads or passes the value and stores nothing keyed on it.
- **54 store rows:** a field that holds a value. Each has a verdict in `VERDICTS` (`--fields` prints them).
- **To fix, red first:** `channelViews`/`channelViewsKey` (the subject) and **`sectionViews`** (`:239`): `SectionViewKey`
  (`:5301`) names Inspection's accepted id and hash, and the value is `session.ProfileAt` (`:4715`), the live session.
- **Ruled out, the three named rows:** `surfaceKey` (`:294`) is a request gate, not a stored value, and the request reads
  the live session; `analysisProjectionKey` (`:329`) is keyed by the live snapshot's freshness key; `sectionViews` is fixed.
- **Outside the root:** none registered yet.
