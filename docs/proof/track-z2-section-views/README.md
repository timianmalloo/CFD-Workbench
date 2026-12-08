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

## Residual risk
- **The section draft's generation is still a mirror** (section 1.5). Next control: a Core accessor for the session's
  draft id and generation (owner grant), and a check that holds a section step's landing.
