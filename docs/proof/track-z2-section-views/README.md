---
id: proof-track-z2-section-views
title: "Proof - track Z2: the sectionViews cache key"
type: proof-pack
status: draft
owner: "@claude-followups3-owner"
tags: [proof, correctness, desktop, controller, section-cache]
links:
  - { to: coordination-channel-cache-followups, rel: implements }
  - { to: proof-track-z-channel-cache, rel: relates-to }
  - { to: proof-track-w-memo-consistency, rel: relates-to }
review-by: "2026-12-22"
summary: >-
  Track Z2's evidence: the sectionViews cache behind WorkbenchController.SectionView was keyed on Inspection's accepted id
  and hash, a lagging mirror of the session. The inventory of its readers, threads, inputs and clears, the off-thread
  probe (F1), the lagging key inside a commit window (F3) and its fix (F4), the mutants and the by-content check (F8).
---

# Proof - track Z2

Branch `fix/section-views-key`, base main `f7bc7ae0`. One ARM64 Windows laptop at 200 %, Release builds, one agent alone
on the machine. Logs live in the session scratchpad, folder `track-z2/`, outside git. Line numbers are **main's**
(`f7bc7ae0`) unless a commit is named. The conditions are track Z's F1-F8 (`docs/coordination/channel-cache-followups.md`,
row Z), applied to `sectionViews`; the pattern is track Z's `CachedChannel`/`ChannelKey` (`WorkbenchController.cs:2102-2131`).

## 1. Inventory (step 1)

### 1.1 The cache and its key
`SectionView(int assignmentIndex)` (`WorkbenchController.cs:4749-4756`) looks up `sectionViews` (`:239`, one entry per
assignment index) and keeps the entry when its string key equals `SectionViewKey(assignmentIndex)` (`:5339-5347`). On a
miss it calls `session.ProfileAt(assignmentIndex)` and stores the view under the key it read **before** the build.

`SectionViewKey` is `Inspection.Authored.Binding.AcceptedId + ":" + SourceHash`, plus `":d:" + draft.Id + ":" +
draft.Generation` when the controller's draft is a section draft (`Profile` not null) of that assignment. Both halves name
mirrors: `Inspection` follows a pool commit only on the UI thread (track W section 1.1), and the controller's `draft`
mirrors the session's draft.

### 1.2 What `session.ProfileAt` reads
`AuthoringSession.ProfileAt` (`AuthoringSession.cs:569`) runs `ProfileAtCore` (`:1307-1322`). Under the session lock it
takes one byte array, then parses it outside the lock:

| input | source | in `SectionViewKey`? |
|---|---|---|
| the session itself | the controller's `session` field (`Adopt` swaps it, `:5226`) | no; the clear at `:5270` stands in |
| draft bytes | the **session's** draft, when its `Profile` is not null and its `Assignment` equals the index | by the controller's `draft.Id` and `draft.Generation`, a mirror |
| accepted bytes | `CurrentBytes`, the session's current accepted revision (`current`) | **no**: the key names Inspection's accepted id and hash |
| `assignmentIndex` | the argument | yes (the dictionary key) |

`IsAnalysis` is not read: `ProfileAt` has no analysis branch, and neither has the key. The parse is deterministic in the
bytes (`ParseOwned`, `Vertices`, `Sample`).

`session.CurrentAcceptedId` (`AuthoringSession.cs:658`, Ruling 305) is `Volatile.Read(ref current)`: it names the
accepted bytes that `ProfileAtCore` reads, with no lock and no counted session read.

### 1.3 Readers of `SectionView` and their threads
Production readers (grep `SectionView(` over `src/CfdWorkbench.Desktop`; the `PropertiesPane` hits are a different
record named `SectionView`):

| reader | file:line | thread |
|---|---|---|
| `SectionEditorView.Bind`, the active station's profile | `SectionEditorView.axaml.cs:132` | UI (`Bind` is called by the model area's refresh, `ModelArea.axaml.cs:672`) |
| `SectionEditorView.RefreshStationStrip`, one thumbnail per station | `SectionEditorView.axaml.cs:294` (from `:167`) | UI (same path) |

One test reader: `CatalogDialogTests.cs:585` (UI thread of the harness). The threads above are read from the call sites
(Inferred); section 2 measures them with the thread assert over the full harness.

### 1.4 The six clears
| clear | where | what it is for | made redundant by a key on `CurrentAcceptedId` and the session? |
|---|---|---|---|
| `:3175` | `FinishSectionAsync`, after `session.FinishSection` and `Inspection = session.InspectAccepted()` | the finished draft's and the old revision's views | yes for correctness: the accepted id moves and the draft is null, so every key changes |
| `:5101` | `CloseFoil` | drop a closed document's views; free them | not for the memory; the reads after a close fail on the session first |
| `:5270` | `Adopt` (open, accept candidate), after `session = next` | the old session's views | yes for correctness once the key carries the session |
| `:5303` | `AssessDraftNow`, after `Remember(assessment)` | a refresh after an assessment; `Validate` does not change the bytes `ProfileAt` reads (Inferred from `:5300`) | not related to the key; neither needed nor harmed by it |
| `:5430` | `OnOptimizationCandidateAccepted` | the session moved its accepted revision | yes for correctness: the accepted id moves |
| `:5447` | `OnSetupSeeded` | the session moved its accepted revision (Ruling 305 names both as session movers) | yes for correctness: the accepted id moves |

**Decision:** all six stay. A clear is a safe over-invalidation that also frees memory; removing them is not this track's
change. The fix makes the key carry every input of section 1.2 that has a lock-free source, so no clear is load-bearing
for the accepted id any more.

### 1.5 A second mirror, recorded and not fixed here
The draft half of the key reads the **controller's** `draft`. A section step applies on the pool (`ApplyOffUiThread`,
`:2549-2562`): the session's draft generation moves there, and the controller's `draft` follows on the UI thread at
`:2456`. In that window a `SectionView` read of the active station answers the previous generation while `ProfileAt`
answers the new one. The session has no lock-free accessor for its draft generation; adding one is a Core edit, which this
track does not own (plan row `Z -> owner`). It is the residual risk below and a candidate for the owner.

## 2. F1: the off-thread probe
**Measured (a scratch probe, not committed):** `SectionView` throwing on any thread but the UI thread, over the full Release
Desktop harness at `d0ac9478` (`probe-harness.log`): exit 1, 1065 PASS, 2 FAIL, 1 SKIP, **0 probe hits**. No reader touches
the section cache off the UI thread, so there is **no pool reader and no off-thread branch** (F1: step 2 dropped). The two
FAIL lines are one check and its suite exit:
`FAIL Controller_PromoteSlice_PreviewOffUiThread_WindowStaysResponsive Exception: The dispatcher was starved during the preview: 230 ticks, worst gap 575 ms`.
Probe before change: the same build, that check alone (`--harness --controller-shell`, `CFD_TEST_ONLY`), passed 2 of 2.
It is a dispatcher-timing check in a direct full run, with no section-cache read in its path; not this probe.
**Kept:** the thread assert on the cache path, in the fix commit; the close gates (section 5) run it over the full harness.

## 3. Step 3: the lagging key (F3, red `294c9c1e`, green `ebee5d63`)
`Sections_LandingInsideACommitWindow_CacheEqualsFreshBuild` reuses track W's add-station window: the field entry's accepted
sampling is held, the add-station commit (`PromoteSliceAsync`, a pool commit) is held by `CommitLandingHold` after its
action, then the sampling is released and lands through the production `Notify`. The check raises no broadcast; the
oracle is `ActiveSession.ProfileAt(i)`.
- **F3:** the content moves. Station 1, fresh before the commit `A98C328E3E91`, inside the window `3CE071557576` (the
  added station takes index 1).
- **Red:** `FAIL Sections_LandingInsideACommitWindow_CacheEqualsFreshBuild Exception: the section cache differs from a fresh build inside a commit window: inside the window: station 0 cache A98C328E3E91 == fresh A98C328E3E91, station 1 cache A98C328E3E91 != fresh 3CE071557576`
  (one held sampling, 2 stations).
- **Fix:** `SectionKey(Session, AcceptedId = session.CurrentAcceptedId, DraftId, DraftGeneration)`, with the draft half
  only for a section draft of that station; Inspection's id and hash are no longer in it. The miss path is `BuildSection`
  (a `SectionBuilt` seam, then `session.ProfileAt`).
- **Green:** `station 1 cache 3CE071557576 == fresh 3CE071557576`.
- **F4:** the id is re-read after the build, and the view is stored only if it still equals the key's id.
  `Sections_CommitBetweenKeyAndBuild_NotStored` adds a station through the `SectionKeyRead` seam between the key read and
  the build, then undoes; the undo brings the old id back (`bce92d4b...` before, `6ca21e6d...` moved, `bce92d4b...`
  after). The view built across the commit was `3CE071557576`; green: `cache A98C328E3E91 == fresh A98C328E3E91`.
- **F5:** no shared key is touched. `SectionViewKey` had one reader and is gone; `SourceKey()` is unchanged.
- **The six clears** stay (section 1.4).

## 4. Mutants (scratch `zmutants.py`, each applied to `ebee5d63`, built Release, run, reverted)
| mutant | result |
|---|---|
| M1 key on Inspection's accepted id, not the session's | killed: `FAIL Sections_LandingInsideACommitWindow_CacheEqualsFreshBuild ... station 1 cache A98C328E3E91 != fresh 3CE071557576` |
| M2 the store guard removed | killed: `FAIL Sections_CommitBetweenKeyAndBuild_NotStored ... cache 3CE071557576 != fresh A98C328E3E91` |
| M3 the cache disabled | killed: `FAIL Sections_OneBuildPerKeyPerTurn ... settled: 3 builds of 0@SectionKey { ... }` |
| M4 the draft generation dropped from the key | killed: `FAIL Sections_CacheEqualsFreshBuild_ByContent ... section step landing (in broadcast) station 0: cache A98C328E3E91 != fresh 4AA3541FDC4C` |

There is no off-thread-branch mutant: step 2 added no branch (section 2).

## 5. F8 and the close
- **F8:** `Sections_CacheEqualsFreshBuild_ByContent`, every station, settled and inside every `Changed`/`SectionChanged`
  broadcast, over file open, field entry, add station, twist add-point, a plan drag frame and release, undo, redo, the
  analysis toggle, section entry, two section step landings, the toggle in section, section leave, and reopen: 195
  comparisons, 0 mismatches. Added with the fix, as the settled guard.
- `Sections_OneBuildPerKeyPerTurn`: `settled 2, add station 3, undo 2` builds, one per station and key.
- **Close gates (adapted `zclose.sh` at `ebee5d63`, Release rebuilt first, build exit 0):**
  - perf ceilings: exit 0, `PASS T_TC_Perf_PlanHeldDragFrameMeasured`, held p95 7.99 ms (ceiling 14.2), free p95 97.61 ms
    (ceiling 138.1);
  - readiness ring: exit 0, `READINESS-COUNTS pass=104 fail=0 miss=0 skip=0 exit=0` (`LISTED-STALE
    Readiness_SectionReleaseFreeze_Under50Ms passed`, not this track's);
  - `run-tests.sh`: exit 0, **TESTS-GREEN 415 s**. Core 1093 pass, 7 skip; Desktop 1071 pass, 1 skip, 0 fail (the four
    `Sections_` checks and the thread assert included); Analysis 383 pass, 1 skip; Cli 51 pass, 1 skip.

## Residual risk
- **The section draft's generation is still a mirror** (section 1.5). A section step that is applying on the pool can be
  read through the cache at the previous generation. No check reproduces it here: F8's broadcasts land after the
  controller's `draft` follows. Next control: a Core accessor for the session's draft id and generation (owner grant), and
  a check that holds a section step inside `ApplyOffUiThread` while a broadcast lands.
- **The F4 guard compares ids, not bytes** (ABA), as in track Z.
- **The thread assert has no pool reader to catch today**; it guards the next one.
