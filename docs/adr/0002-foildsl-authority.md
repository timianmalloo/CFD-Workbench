---
id: adr-foildsl-authority
title: FoilDSL is the authored surface definition
type: adr
status: accepted
owner: "@timianmalloo"
tags: [foildsl, geometry, persistence, authority]
links:
  - {to: spec-cfd-workbench-v1, rel: refines}
  - {to: decision-parametric-authority, rel: supersedes}
  - {to: control-vertex-workspace, rel: relates-to}
review-by: "none while accepted"
summary: Accepted by Ruling 385, with Amendment 1 on the carrier, the language versions and the delivery. A versioned FoilDSL control-vertex language is the sole authored shape representation, with concrete source preservation, deterministic semantic identity and append-only project revisions.
review-suggested:
  - { by: spec-cfd-workbench-v1, on: 2026-09-22, reason: "Revision 1.5 adds explicit section scope, draft-safe inspection, design alternatives and geometry intent; reconciles full thickness, equal-x Rule A and native versus shape opening. Review affected neighbors." }
---

# ADR 0002: FoilDSL is the authored surface definition

**Status: accepted (Ruling 385, 2026-12-29), with Amendment 1.** This decision replaces the representation ambiguity in the
earlier parametric-authority note; it preserves control-vertex and section editing while its five channels
are independent leading/trailing rails, elevation, twist and effective thickness. Chord is derived.
It does not select an application language, toolkit, database, geometry kernel or simulation backend.

## Problem and candidates

The user requires the supplied language or its evolution to become the core artifact. A4.1 requires
that a surface payload alone reproduce the shape. GEO-03/05 and CAD-04–08 require direct edits of
control vertices, not a sampled approximation. The supplied JSX interpolates anchors and emits rounded
numbers; direct adoption would alter both geometry semantics and editing behavior.

Considered: (A) make the supplied v3 program authoritative and replace CV editing with its anchor
model; (B) keep the old record and offer DSL as an import/export view with two independently writable
models; (C) evolve the language to carry the existing explicit CV record and let both editors transact
the same parsed definition. Choose C. A loses existing accepted UX commitments; B admits divergence.
The strongest argument for A is its compact, approachable authoring. Retain its named blocks, readable
station schedule, live diagnostics and integrated explanation; future concise constructions must expand
through a reviewable transaction rather than acquire a second hidden geometry authority.

## Model and durable representation

**Review correction, 22 September 2026:** source stores independent leading/trailing absolute x curves in
the unrotated planform. Each owns its own CV abscissae, knot vector and ordinates. `chord(η)=TE(η)−LE(η)` is
a derived quantity read by sections, integration, analysis and export, never a third authored curve.
The earlier unapproved draft used leading+chord; that coupled TE motion to LE edits and is superseded.
Its `planform chord cv` spelling is rejected, never reinterpreted. A migration adds CV ordinates only where
degree, knots and abscissa controls are identical; otherwise explicit exact conversion or measured fitting
with a deviation preview is required. No input is silently converted. A rail edit must preserve the other
rail's record and unrotated evaluated curve across Source/Visual, Apply/Cancel and Undo/Redo.

Design owns the Foil definition, its profile definitions and assignments. The **accepted definition**
is the single semantic record. Its lossless concrete source preserves comments, names and formatting;
the AST, control polygons, station readouts, mesh and derived dimensions are interpretations or caches.
Any cache may be discarded and rebuilt from source and pinned assets. Editing a control issues an AST
edit and source patch as one transaction; a text draft does not mutate accepted geometry.

One **source revision** is one accepted source edit, including trivia-only edits. One **Design revision**
is one accepted design-semantic change. One immutable **Surface revision** identifies one evaluated
surface definition under one language/evaluator version. Profile revisions remain immutable and
referenced; package embedding is transport, not a second independently editable copy. Apply resolves
all references, validates and atomically appends the revision before selecting it. Undo/Redo move the
active history cursor; they never erase historical runs or rewrite past revision payloads.

The native `.cfdw.json` envelope remains the project carrier: versioned FoilDSL source revisions,
profile/source assets by content identity, history, setup/goals and run manifests. It must not contain
an independently writable duplicate of the same geometry fields. The interchange `.foil` program is
shape-only, never a substitute for a project archive containing analysis evidence. Standalone section
documents use the normative language's section form. Unresolved assets stop Apply, without network fetch.

This is a reasoned DM13 alternative to relational dimensions/facts: local document snapshots plus
append-only history fit a portable single-user project and require no database selection. The grain
is one source revision per accepted text/visual edit, one design revision per semantic edit, and one
analysis fact per run key. Geometry parameters and ratios are non-additive; source byte counts and
operation durations may be summed across distinct operations. Geometry, evaluator and asset attributes
are immutable/versioned (Type-2 semantics); viewport layout is replaceable preference state. Current
reads follow the history cursor, with rebuildable parsed/evaluated caches. No analytical shadow store.

## Contracts, failure and trust boundaries

The normative language companion owns normalization and identity. Raw source and semantic hashes have
different purposes. Formatting/comments do not invalidate runs. Exact shortest-round-trip numerics
replace the reference's rounded emitter; a 32-bit UI checksum is not a production identity.
Language version and evaluator version are part of the identity boundary. Unsupported version,
unknown field, unresolved asset, invalid curve or incomplete draft cannot produce a partial acceptance.

The source is data: no eval, file includes, shell calls, network imports or implicit code execution.
Bound input size, token count, nesting, profile/station/CV counts and validation time before evaluation.
Diagnostics carry code, source range, cause and repair. A failed or stale validation result cannot
enable Apply. Save writes a new archive atomically in the product; the mockup's downloadable file
demonstrates serialization, not native filesystem atomicity or crash recovery.

For operators: `language.parse`, `geometry.preview`, `document.apply` and `document.save` record input
bytes, language/evaluator version, base revision, elapsed time, outcome and stable diagnostic code;
no full user source in telemetry by default. Geometry and source changes have distinct events.
Absent measurements read “not recorded”. The mockup displays its measured validation duration and
input bytes; this is not a native product performance claim.

## Architecture boundary and delivery

Logical path: source/document store → deterministic parser and validator → accepted definition →
geometry evaluator → visual/text projections; proposal/draft → validation → explicit Apply feeds back
to the store. Analysis reads accepted revision identity only. LOA allocation at this seam is T0
deterministic mechanics; optional existing assistance proposes typed edits and cannot bypass Apply.
No new model call, distributed service or external SDK is introduced. A fully agentic editor and
independently synchronized stores are rejected because neither buys this requirement.

Future vertical slices (not implemented here):
1. Open → validate → inspect → save/reopen a foil on both OSes, with fake analysis explicitly labelled.
2. Text and CV edits → one draft → Apply/Cancel/Undo/Redo → source and geometry equivalence.
3. Section assets and historical run identity → immutable pinning → analysis freshness comparison.
Each slice must have end-to-end automated fixtures and the same human walkthrough as its product flow.
This task supplies only the specification and bounded browser demonstrator.

## Evidence and remaining obligations

Verified source conflicts and migration decisions are in the reconciliation note. The language grammar,
examples and independent gate define the review contract. Production cross-platform numeric identity,
full constrained geometry validation, archive migration/crash recovery and native accessibility remain
release gates. No solver or fabrication validity follows from accepting a language document.

## Amendment 1 — carrier, language versions and delivery (Ruling 385, 2026-12-29)

The decision text above is unchanged. This amendment says which carrier and delivery statements no longer hold, and
points at the code that defines the present ones.

**Extension. Authority: Ruling 385.** Line 64 names the project envelope by an extension that the code now keeps only as
the legacy one. The present extension is `NativeProject.Extension`, the earlier one is `NativeProject.LegacyExtension`,
and `NativeProject.IsProjectPath` recognises both. Read the values there.

**Language versions. Authority: ADR-0001 Amendments 1 and 2 (Rulings 53 and 62) for 4.1, Ruling 385 for 4.2, Ruling 328
for 4.3.** `FoilSource.ReadDocument` refuses any version outside the accepted set with `DSL-VERSION`,
and `FoilSource.Validate` repeats the set.

**Other records of the envelope. Authority: Ruling 385.** Beside the source history the envelope holds optional records.
ADR-0015 is the authority for the Studio record, and it keeps the Notebook record readable. It does not decide the other
records. For those, read the `Envelope` record and the authorities that its comments name. The envelope has no
record for a profile asset; a profile is carried inline in the source.

**Delivery. Authority: Ruling 385 for "built", Ruling 310 for the platform, Ruling 387 for the two limits (the source is read-only in the Desktop, slice 2; only inline sections are built, slice 3).** The heading "not implemented here" at line
107 and the words "both OSes" at line 108 no longer hold. The slices are built, on Windows only, within these limits:

- **Slice 1.** Open, validate, inspect, save and reopen are built. The labelled fake analysis was a stand-in; nothing is
  claimed for it here.
- **Slice 2.** Control-vertex edits go through one draft with Apply and Cancel, and Undo and Redo move the cursor. A hand
  edit of the source text is not built: the Desktop shows the source read-only.
- **Slice 3.** Built for sections carried inline in the source. The parser reads a section that is referenced by hash and
  then refuses it. A run records the identity of each profile, and freshness compares it.

**What this amendment does not claim.** It claims no human walkthrough and no complete set of end-to-end fixtures for the
slices. It closes none of the release gates in "Evidence and remaining obligations". `docs/specs/foildsl.md` is still
titled 4.0 and in review; bringing it up to date is a backlog item of Ruling 385.

| Claim | Citation | Confidence |
|---|---|---|
| The extension that line 64 names is the legacy one in the code; the present one is defined beside it, and `IsProjectPath` accepts both | `docs/adr/0002-foildsl-authority.md:64` (`.cfdw.json`); `src/CfdWorkbench.Core/AuthoringSession.cs:4875` (`Extension`); `src/CfdWorkbench.Core/AuthoringSession.cs:4876` (`LegacyExtension = ".cfdw.json"`); `src/CfdWorkbench.Core/AuthoringSession.cs:4879` (`IsProjectPath`); `src/CfdWorkbench.Core/AuthoringSession.cs:4881` (`path.EndsWith(Extension`); `src/CfdWorkbench.Core/AuthoringSession.cs:4882` (`path.EndsWith(LegacyExtension`) | Verified |
| `FoilSource.ReadDocument` refuses any version outside the accepted set with `DSL-VERSION`, and `FoilSource.Validate` repeats the set | `src/CfdWorkbench.Core/FoilSource.cs:1736` (`version.String is not`); `src/CfdWorkbench.Core/FoilSource.cs:1736` (`throw Failure("DSL-VERSION"`); `src/CfdWorkbench.Core/FoilSource.cs:1943` (`Need(version.String is "4.0"`) | Verified |
| ADR-0001 amends the channel vertex range for documents that declare 4.1, by Rulings 53 and 62; Ruling 328 names 4.3 as the geometric authority; Ruling 385 records the extension and versions 4.1 and 4.2 as built where no earlier ruling is found | `docs/adr/0001-master-curve-degree.md:77` (`Ruling 53, DR-10`); `docs/adr/0001-master-curve-degree.md:80` (`foildsl "4.1"`); `docs/adr/0001-master-curve-degree.md:115` (`accepted by Ruling 62`); `docs/adr/0001-master-curve-degree.md:122` (`foildsl "4.1"`); `docs/notes/rulings.md:2370` (`FoilDSL 4.3 inside AuthoringSession remains the single geometric authority`); `docs/notes/rulings.md:3383` (`recording the extension and versions 4.1 and 4.2 as built where GV finds no earlier ruling`) | Verified |
| The envelope requires a format, a project id, the source history (sources, designs, accepted rows, cursors) and a recovery row, and holds seven optional records: analysis runs, sweep experiments, setup, CFD, notebook, optimizations and Studio; the reader refuses any other top-level member | `src/CfdWorkbench.Core/AuthoringSession.cs:25` (`record Envelope(`); `src/CfdWorkbench.Core/AuthoringSession.cs:30` (`AnalysisRecords? Analysis`); `src/CfdWorkbench.Core/AuthoringSession.cs:33` (`IReadOnlyList<SweepExperiment>? Experiments`); `src/CfdWorkbench.Core/AuthoringSession.cs:36` (`SetupRecords? Setup`); `src/CfdWorkbench.Core/AuthoringSession.cs:39` (`CfdRecords? Cfd`); `src/CfdWorkbench.Core/AuthoringSession.cs:42` (`NotebookSessionRecord? Notebook`); `src/CfdWorkbench.Core/AuthoringSession.cs:45` (`IReadOnlyList<OptimizationExperiment>? Optimizations`); `src/CfdWorkbench.Core/AuthoringSession.cs:48` (`StudioSessionRecord? Studio`); `src/CfdWorkbench.Core/AuthoringSession.cs:4964` (`["analysis", "setup", "experiments", "cfd", "notebook", "optimizations", "studio"]`); `src/CfdWorkbench.Core/AuthoringSession.cs:4951` (`DOC-UNSUPPORTED-FIELD`) | Verified |
| ADR-0015 decides the optional Studio record (decision 4) and keeps existing Notebook payloads readable (decision 3) | `docs/adr/0015-studio-primary-shell-and-durable-envelope.md:45` (`We will persist Studio history as an optional`); `docs/adr/0015-studio-primary-shell-and-durable-envelope.md:44` (`retains read compatibility for existing`) | Verified |
| Slice 1: the session opens and inspects a foil, validates a draft of it, and saves and reopens it, and a test finds an earlier revision's bytes in the reopened image | `src/CfdWorkbench.Core/AuthoringSession.cs:439` (`Open(byte[] source`); `src/CfdWorkbench.Core/AuthoringSession.cs:234` (`InspectAccepted()`); `src/CfdWorkbench.Core/AuthoringSession.cs:683` (`SessionAssessment Validate(`); `src/CfdWorkbench.Core/AuthoringSession.cs:710` (`SaveImage()`); `src/CfdWorkbench.Core/AuthoringSession.cs:712` (`Reopen(byte[] image)`); `tests/CfdWorkbench.Core.Tests/AcceptedSourceTests.cs:38` (`AcceptedSourceOf_ReopenedImage_HoldsTheSavedHistory`); `tests/CfdWorkbench.Core.Tests/AcceptedSourceTests.cs:46` (`reopened.AcceptedSourceOf(firstId)`) | Verified |
| Slice 2: a control-vertex edit begins a draft that is applied or cancelled; Undo and Redo append a cursor row, and a test finds the undone revision still held | `src/CfdWorkbench.Core/AuthoringSession.cs:440` (`SessionDraft BeginPointGesture(`); `src/CfdWorkbench.Core/AuthoringSession.cs:692` (`Apply(string operationId, SessionAssessment assessment)`); `src/CfdWorkbench.Core/AuthoringSession.cs:697` (`Cancel(string draftId)`); `src/CfdWorkbench.Core/AuthoringSession.cs:3020` (`UndoCore(string operationId) => Move(operationId, false)`); `src/CfdWorkbench.Core/AuthoringSession.cs:3021` (`RedoCore(string operationId) => Move(operationId, true)`); `src/CfdWorkbench.Core/AuthoringSession.cs:3036` (`cursors.Add(cursor)`); `tests/CfdWorkbench.Core.Tests/AcceptedSourceTests.cs:22` (`AcceptedSourceOf_AfterUndo_StillHoldsTheUndoneRevision`) | Verified |
| The Desktop's text box for the foil source is read-only | `src/CfdWorkbench.Desktop/ModelArea.axaml:320` (`x:Name="SourceText"`); `src/CfdWorkbench.Desktop/ModelArea.axaml:321` (`IsReadOnly="True"`) | Verified |
| Slice 3: the parser reads a profile given as `asset sha256` and then refuses every such profile with `DSL-REFERENCE` | `src/CfdWorkbench.Core/FoilSource.cs:1696` (`if (Optional("asset")) { Expect("sha256")`); `src/CfdWorkbench.Core/FoilSource.cs:1981` (`if (profile.Asset is not null) throw Failure("DSL-REFERENCE"`) | Verified |
| Slice 3: a run's inputs hold the identity of each assigned profile, a run is current only when its recomputed key equals the current key, and a test finds a run historical after a surface edit | `src/CfdWorkbench.Core/RunRecord.cs:63` (`IReadOnlyList<string> ProfileHashes`); `src/CfdWorkbench.Analysis/Freshness.cs:27` (`assignment.ProfileIdentity`); `src/CfdWorkbench.Analysis/Freshness.cs:35` (`CurrentKey`); `src/CfdWorkbench.Analysis/Freshness.cs:49` (`RunRecord.RecomputedKey(stored.Run) == CurrentKey(current)`); `tests/CfdWorkbench.Analysis.Tests/FreshnessTests.cs:16` (`Freshness_SurfaceEdit_Historical`); `tests/CfdWorkbench.Analysis.Tests/FreshnessTests.cs:38` (`RunState.Historical`) | Verified |
| Ruling 310 removes macOS as a target and leaves Windows x64 and Windows ARM64 as the only targets | `docs/notes/rulings.md:2259` (`macOS is removed as a target completely`); `docs/notes/rulings.md:2259` (`Windows x64 and Windows ARM64 are the only targets`) | Verified |
| Searches on 2026-12-29 found no ruling before Ruling 385 for the present extension or for version 4.2, and no caller that passes hand-edited source text to a session that already holds a foil; `CommitAssistantEdit` commits whole-source bytes, and all seven call sites in `src/` pass computed bytes | — | Inferred |
