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
