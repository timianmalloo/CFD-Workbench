---
id: architecture-foil-import-and-rider-verbatims
title: "Architecture: Foil import, 3D scan alignment, two new exports, and the rider notes store"
type: architecture
status: draft
owner: "@opus-coord-8w"
phase: "architecture: deltas of XS r4b and r4c (Rulings 392, 398, 400, 406, 408) written; r4c read, its fix round written"
tags: [architecture, cad-import, cad-export, 3d-scanning, foildsl, verbatims, data-model, privacy, bm25]
links:
  - { to: spec-foil-import-and-rider-verbatims, rel: implements }
  - { to: proposal-foil-import-3d-scanning-export-and-rider-verbatims, rel: refines }
  - { to: proposal-foil-3d-scanning-metrology-jig-build, rel: refines }
  - { to: architecture-cad-export-kernel, rel: depends-on }
  - { to: adr-0013-cad-export-kernel, rel: relates-to }
  - { to: kb-modern-wingfoil-benchmarks, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-29"
summary: >-
  Architecture of spec-foil-import-and-rider-verbatims. Files become FoilDSL once, through a stated fit and a distance
  measured in both directions on the repository's fine grid; only 10 micrometres or less is a conversion. One import
  record for each accepted import. Rider notes have one authority on this computer; a tombstone comes first and every
  reader honours it; the project copy is optional; a model sees a note only with that rider's permission.
---

# Architecture: Foil import, 3D scan alignment, two new exports, and the rider notes store

## Open items - this document is a draft

**No design slice, no build and no change of status happens while this block stands.**

Rows are in the words of the lens that raised them (Ruling 387). Line numbers are those of the two documents of this pair after the delta of XS r4c, which re-anchored each one that moved and changed no other word of a row, except that its fix round corrected one citation (P-2) and marked geometry row b closed; the reads were made at `a9f8b246`. `spec` is `docs/specs/foil-import-and-rider-verbatims.md` and `architecture` is `docs/architecture/foil-import-and-rider-verbatims.md`.

### Open must-fix items (the veto of each lens is stated in its row)

| Lens | Lines | Item | Fix, in the words of the lens | Confinement, as the lens states it |
|---|---|---|---|---|
| Test Architect, F-R1 (Blocker); veto open | spec:297; architecture:191 (with 228) | The new clause bounds the foil-to-file direction from above only, so an evaluator that returns zero in that direction satisfies AC-1.1; no criterion AC-1.1 to AC-1.10 bounds that direction from below, yet d takes both directions. Such an evaluator would accept the app STL written at the 0.05 mm tolerance as a conversion. The sentence "An evaluator that returns zero ... fails this test" is false for that direction. | "in the other direction it is within the exporter reported deviation of the move", on a fixture exported at 0.005 mm. Minor: `DeviationMm` is "neither a bound" (`StlExport.cs:8`), so use a flat-tip fixture. | F-R1 is confined to foil spec:297 and architecture:191, and the rest of the pair may be relied on as a draft: **YES**. |
| Computational Geometry, a (verified by probe); veto open | spec:301; architecture:191 | AC-1.5 still passes a cross-matching evaluator. It tests "the maximum near the trailing edge". On a 12 % section (150 mm chord, 0.5 mm edge) a cross-match reads 0.20 mm only at the edge point; over the last 0.5 mm or more its maximum is 0.297 mm, which passes. So "reads 0.20 mm and fails" is not what the criterion tests. | "the distance at the upper trailing-edge points is 0.30 +/- 0.01 mm". | Confined to foil spec:301 and architecture:191: **YES**. |
| Computational Geometry, b (veto ground); **closed** | spec:168; architecture:185 | A "not measured" result has no {d}. The spec gives every result {d}; the architecture makes a result with more than 0.1 % unmatched points not measured. No text stops that draft from being taken up with a number that omits the unmatched points. | At spec:168: "A result that is not measured shows no distance and cannot be taken up." | Confined to foil spec:168 and architecture:185: **YES**. **Closed by the lens** at its read of XS r4c: spec:186, AC-1.11 and UI-3 say it. |
| Data and Persistence, N1 (Blocker, Inferred; open in part); veto open | spec:256, 260, 370; architecture:284, 315, 323-330 (with 313) | The chain rule holds inside the notes file. The tombstone still holds one target id, and the chain is found only through rows that step 3 deletes. A project copy saved before the correction holds only the older note. After the rewrite nothing joins it to the tombstone, so architecture:315 offers it for take-in. Such a copy can exist: a foil in two projects (architecture:313), or a project closed unsaved (architecture:326). Then spec:260 is false. | Smallest change: step 1 appends a tombstone for every note of the chain; AC-6.2 adds a copy that holds only the older note. | Confined to foil architecture:284, 315, 323-330 and spec:256, 260, 370: **YES**. |
| UX Researcher / IA (Major, Part B); veto clear on condition of this entry | spec:273-275, 375, 419, 528-533, 709-716 (with 537-546, 678-681, 685-688) | The notes-copy switch: Part B gives neither a home nor a flow. Home: absent from Homes, the choices table and the notes wireframe. Flow: F1 to F5 have no turn-on or turn-off path; F5 only reads its state. Part A names the switch but not its place. Unstated anywhere: what turning it off does to a copy already in the project. | The placement and the turn-off rule are decided by Ruling 388; the rule is in row FR-273. Add Home 5: "*Keep rider notes in this project* is a switch in the Rider notes view's header, per project, off by default; *Save a copy without rider notes* is beside it." Add flow F6: Turn on: the app says older versions will refuse the file and that whoever gets the file gets the notes. Cancel: nothing changed. Confirm: the copy is written at the next save; over 32 MB it is refused with the size and the switch stays off. Turn off: the copy leaves the project at the next save; the notes file is unchanged. | This item is confined to `foil-import-and-rider-verbatims.md:273-275, 375, 419, 528-533, 709-716`, and the rest of the pair may be relied on as a draft: **YES**. |

### Must be cleared before any UI build

| Lens | Lines | Item and fix |
|---|---|---|
| UX and Accessibility (Part C: states and tokens) | spec:531, 684, 685-688, 749, 751-761 (with 289, 746) | **Part C is cleared before any UI build.** (1) spec:751-761: Riders home has no component row (list, empty, agreement question, weight add, permission change, cannot write; F3 rh has no failure exit). (2) spec:756: the Result block omits the fitted-shape sentence, unmatched points, thickness and trailing-edge differences, corners, and lists no five outcomes and no failed recalculation. (3) spec:755: Import panel lacks states for same file, mirror, body, scan question, jig mismatch and warning, cannot be fitted, Save fails, cancelled. (4) spec:759: Note form lacks cannot-write, paste queue partly saved, saving. (5) spec:761: Erase lacks Not erased and unfinished-until-saved. (6) spec:684 against :289: the Erase result copy omits backups and synced cloud folders and fails AC-6.5 (Ruling 387, part D5: it is brought to the rule at spec:289 and to AC-6.5). (7) spec:685-688: Take-in has no row. (8) spec:531 with AC-3.4 to 3.6: the Export rows have a home and need no new flow; missing is only the Part C row for the result number, the disabled state and the refusal. The notes-copy switch (AC-6.7) has no Part C row either; its home and flow are the open must-fix item above. (9) spec:749: the same unresolved dark- rule ("dark- token of the same name" does not resolve in DESIGN.md). **Follow-ups,** named by the read by line only: spec:758, 760, 746, 755. |

### Conditions on the design slice

| Lens | Lines | Item and fix |
|---|---|---|
| Privacy and Data Governance, P-1 (**Major, Verified; the Privacy veto is clear**) | spec:251, 364, 685-687; architecture:278, 315 (with spec:280) | Take-in saves another person riders on one answer, with no agreement confirm. `IsMe` is not cleared, so a sharer "me" rider skips the confirms of spec:251 and spec:280. AC-5.8 covers "a new rider" only. Fix, at architecture:315 and AC-5.8: a rider taken in is never "This is me" and is saved only after the same confirm, with its day. Confined to the lines named first: **YES**. |
| Privacy and Data Governance, P-2 (**Major, Inferred; the Privacy veto is clear**) | spec:282, 381; architecture:344 | Spec:282 "None of them is calculated from a rider's weight" has no citation. The project setup holds a rider mass that makes the load (`SetupController.cs:53`, `DisciplinePresets.cs:696`). If a saved run speed or angle was solved for that load, area, speed and lift coefficient give it back exactly. AC-7.2 holds setup equal, so it cannot catch this. Fix: spec:282 names the setup mass, leaves out runs solved for a load, and reads Inferred until the run records are opened. Confined to the lines named: **YES**. |

### Open questions for the Owner (from the read of XS r4c)

- May a person take up the fit that was measured past the limit of the product? A1 keeps it from a take-up; Ruling 408 D2 says "every fit" with a measured `d`.
- Does the Data and Persistence condition on slice 1 also cover `LimitCodes`, the new field of the project's import record? The condition names the expressiveness record only.
- Does each of the two provisional fallbacks of A1 (*Nothing to take up yet*; the *Draft* line off the closed list) need a criterion? Neither has one.

---

- **Status:** Draft. Blocked at the first non-author read (2026-12-29). Two fix rounds followed: Ruling 382 D4, and Ruling 386, the last.
- **Tier:** T1. Untrusted files, geometry of record, personal data, text to a model provider.
- **Driving spec:** [Spec: Foil import and rider notes](../specs/foil-import-and-rider-verbatims.md) (`spec-foil-import-and-rider-verbatims`).
- **Author / date:** first draft: track XS r2 (`xs-r2`), 2026-12-29. Both fix rounds: track `xs-r2-fix` (Claude Opus 5.6), 2026-12-29.

**Confidence labels.** `Verified`: the author opened the cited line at commit `74e20f75` (from FIA-E25 on: `223d8797`). `Inferred`: reasoned, not run. `Flagged`: unknown; where the design rests on it, a spike is named. Ids `FI-E…` point to the spec's register, `FIA-E…` to the one at the end of this document. Names marked *new* are in no source file today.

---

## Context and constraints

- **One geometry authority:** FoilDSL through `Placement.cs` (FI-E5). A file is fitted once; the source is then discarded.
- **Core has no file access.** Parsers, fit, distance, cleaning and search work on bytes in memory, as the 3DM exporter does (FIA-E1).
- **No new native library.** 3DM uses the package that the project has (FIA-E2). Copyleft parts are not linked (FI-E30).
- **The export gate stays** (FI-E20, FI-E21).
- **What exists for sections is not enough for a surface.** `DatImport` accepts a fit on the vertical gap at the source points (FIA-E3) under its own limit (FIA-E4). The two-way Euclidean measure is a separate function, which only the section replacement calls (FIA-E5). The surface measure below is new.

## Archetype and rationale

**A deterministic core for geometry and storage, with one read-only model call at the edge.**

- **Rejected: a stored mesh as a second geometry.** It would give one foil two shapes. See FI-Q1.
- **Rejected: SQLite.** A native library for each processor, for some thousands of short texts.
- **Rejected: reading `.s3dx`.** No public description found on 2026-12-29 (`[Flagged]`, `SPIKE-SHAPE3D-FORMAT`).
- **Rejected: driving Fusion or SolidWorks.** A script that the person runs, and STEP, need no bridge that can fail (FI-D1, Ruling 382 D4).

## Capability tiers

| Part | Tier |
|---|---|
| parse, align, fit, distance, records, notes, cleaning, guard, search, erase | T0, deterministic |
| *Ask about notes* | T3, the person's own provider key; consent (AI-04) and number check (AI-03) as today |

---

## Components

```mermaid
flowchart TB
  subgraph UI["Desktop and Studio"]
    IP["Import foil panel (new)"]
    EX["Export window, two new rows"]
    RN["Rider notes view (new)"]
  end
  subgraph AN["Analysis"]
    IS["ImportSession (new)"]
    ES["ExportSession"]
    NS["RiderNotesService (new)"]
    NQ["NotesQuestionService (new)"]
  end
  subgraph CO["Core, no file access"]
    PA["parsers: STL, PLY, 3MF, 3DM, STEP (new)"]
    JA["ScanAligner (new)"]
    FT["SurfaceFit (new)"]
    SD["SurfaceDistance (new)"]
    PL["Placement: the one authority"]
    IR["ImportRecord (new)"]
    CL["NoteCleaner (new) and NoteGuard (new)"]
    IX["note index in memory (new)"]
  end
  subgraph PE["Persistence"]
    RD["bounded reader, refuses links"]
    PJ["project file"]
    NF["rider-notes.jsonl: the authority for notes"]
  end
  LLM["model provider"]
  IP --> IS --> RD
  IS --> PA --> JA --> FT --> PL
  IS --> SD --> PL
  IS --> IR --> PJ
  EX --> ES --> PL
  RN --> NS --> CL
  NS --> IX
  NS --> NF
  NF -.->|copy, only if switched on| PJ
  RN --> NQ -->|consent, permission| LLM
  NQ --> NS
```

---

## Import: from file to FoilDSL

1. **Read** with the limits of the spec's A2. A link is refused before it is opened. The packed size of a 3MF is counted while it unpacks, so the limit stops it early.
2. **Unit.** Candidates are mm, cm, m, in. A candidate fits when the full span is from 200 to 2,500 mm. Exactly one: propose. More: ask among them. None: refuse. The root chord check follows with the unit chosen.
3. **Frame.** The step from file to FoilDSL axes is a rotation matrix with determinant +1 and a translation. Determinant −1 is `IMP-MIRRORED`.
4. **Cut** with planes normal to +y, never tilted, at 41 or more positions (provisional) for the fit. The cuts serve the fit only; the distance does not use them.
5. **Fit.** Leading edge, trailing edge, elevation, twist and thickness as degree-3 channels with 4 to 16 points; sections as degree-5 curves with 6 to 32 points a side (FI-E11), on **one shared knot vector** for all stations; that is a rule of the fit, not of the language. Twist turns about the leading edge. Stations are added where the linear blend (FI-E12) is worst, until the distance is at or under 0.010 mm, no longer falls, or 16 stations are used (provisional). They are not added for the tangent jump (spec, A1). The tip ends at `TipChord.MinimumMeters` (FI-E46). *How the fit stops* is below.
6. **Measure** (next section), then one row of the spec's outcome table, or the words for a foil that is not held.
7. **Record.** An import record when, and only when, a foil is accepted: a conversion, or a fit that the person took up. An expressiveness record when the foil is not held, also if the person takes its fit up later.
8. **Take up.** Offered for a draft, and for a foil that is not held, whether *not held yet* or *does not fit* (spec, A1). The FoilDSL text is that of the last fit that the parser and the assessment accept, and the distance is the one measured on that text. Without such a text, or without a distance, the act is not offered. `ImportSession` gives no unaccepted fit to an analysis.

**Bodies and trims (3DM, STEP).** One body is imported; with more, the person picks. A face trimmed exactly at its natural edges is accepted; another trim is refused with the face named, until the spike shows a safe way. A flat tip cap is recognised and left out of the fit, and its area is measured as part of the tip. A bent-up tip is cut with planes that do not tilt, so its loss shows as distance. A mount that is joined to the wing (mast pad, fuselage, bolt holes) is an area that the person confirms; its points go to neither the fit nor the distance, and its size goes into the record.

- `SPIKE-STEP-IMPORT-NURBS`: real files from three programs; which entities appear; what is refused.
- `SPIKE-3DM-IMPORT`: plane cuts and closest points on NURBS surfaces without library support (FI-E19); trims, bodies, caps, winglets; time and accuracy on both processors.

**How the fit stops, and where the code becomes the label.**

- After each step the fit asks for the next one: more channel points, more section points, or one more section. It asks the parser and the assessment, not a copy of their limits. A refusal gives a stable code. If `d` is above 0.010 mm and was still falling, that code is the limit that stopped the fit. How small a fall counts as *no longer falls* is set in the design slice. At 16 stations the fit stops by its own provisional rule; that is no refusal and has no code, so the *Draft* line applies, and names that cap if `d` still falls. When a further section and a further point are both refused, both codes are kept and named.
- **Two codes of different kinds** (Ruling 408 D2): the fit goes on past the limit of the product, for the measure only, up to the limit of the language. This is possible because `Placement` evaluates any foil that parses, and the assessment is a separate step (the study, `docs/proof/foildsl-expressiveness/README.md`). The result of that run is one distance. Its FoilDSL text is dropped: it is not certified, not offered and not stored. *Does not fit* needs that distance above 0.010 mm; otherwise *Not held yet*, or the *Draft* line when the code of the product limit is off the spec's list (spec, A1; AC-1.20).
- **`LimitOf(code)` (new) is the one place where a code becomes a label.** Each code has one kind, so the kind is never stored:

| Code | Raised at | Kind | Words |
|---|---|---|---|
| `DSL-CURVE` | the parser (FI-E44, FI-E45) | language | *Does not fit*; beside a limit of the product, only with a distance measured at the limit of the language |
| `GEOMETRY-QUERY-OPERATIONS` | the assessment (FI-E41) | product | *Not held yet*, while it is on the spec's list *Admitted and not built*; off the list, the *Draft* line, with the label, unless *Does not fit* stands |
| `DSL-TIP-CHORD-MIN` | the minimum tip chord (FIA-E25) | product | the *Draft* line, with the label |

- The prefix of a code is no guide: `DSL-TIP-CHORD-MIN` is a limit of the product. A code that `LimitOf` does not know gives no label and no record; the outcome is the *Draft* line, and AC-1.15 fails on it.
- **Two more refusals have only the general code `DSL-GEOMETRY`:** a pointed tip, and a profile whose two sides differ in knots (FIA-E26). The fit writes neither, so an import does not meet them.

## Distance between file and result

`SurfaceDistance` is one function for every import route, with two one-way runs. It must stay independent of the fit: it takes the source and the finished FoilDSL text, and no value from the fitter.

| | From file to foil | From foil to file |
|---|---|---|
| Points | every vertex; for NURBS each face on its own grid, at most 1 mm between points (provisional), plus knot lines and edges | 129 × 2,001 for each station interval (FI-E15), plus knot lines, edges, tips |
| Nearest place on | the FoilDSL surface | the source triangles or faces |
| A match counts if | same side (upper or lower) and normals within 90° | same |
| No valid match | counted as *unmatched* and shown; one or more makes the outcome a draft; more than 0.1 % makes the result *not measured* (provisional) | same |

- **Not the defaults of `Placement.Surface`:** they are 41 by 101 points (FIA-E6), too coarse for a nose radius near 1 mm.
- The largest value is searched further: the best cell is refined until the change is under 0.0001 mm. It stays a sampled number.
- **Both halves, always,** against the whole source. A foil has one half and a mirror (FIA-E7), so an uneven source gives two different numbers. The larger decides.
- Also measured: largest thickness and trailing-edge thickness at each station. Both are part of `d` in the outcome table.
- **Proof of the measure:** the planted 0.30 mm fixture of AC-1.1 and the edge fixture of AC-1.5. The first uses the app's STL export with moves of 0.008, 0.012 and 0.30 mm, so it can tell a conversion from a draft and rests on no spike. The second moves the upper side toward the lower side, so a match through the trailing edge reads 0.20 mm and fails.

**Continuity.** `Placement` is evaluated from both sides at eta = 0 and at each fitted station. Tangent jump in degrees and curvature jump (a number with no tolerance) are reported for the leading edge, the quarter chord and the trailing edge. At the mirror plane a crease is expected unless the two inner stations share one section, because the blend is linear.

## Scan on the jig

1. Split into connected parts; find the bar and the wing.
2. Find the three marks. Distance of the outer two against 1,100.0 mm. It checks **length only**.
3. **Before the bar is removed,** fit planes to its top and front faces near both ends. The angle between the ends is the bar's twist. If the faces are not there: *Twist not checked*. The marks alone leave twist open (FI-E27).
4. Pose from the bar's top face and axis; without a jig, from the shape, and then pitch is not known.
5. Remove the bar. Mark the band |y| ≤ 22 mm that the mount covers.
6. **In the band** the section is that of the nearest measured station, carried on by the normal blend. It is invented, so it is hatched, listed with its area as *interpolated, not measured*, and left out of the numbers. No continuity is claimed for it.
7. Fit and measure as above. The outcome is a draft in every case where the foil is held.

No scale is applied to a scan. A wrong length is shown, not corrected.

## Exports

Two exporters are new; both go through the existing session, with its refusals and its atomic write (FI-E29).

- **Fusion script:** text with points, knots, planes and 1,000 check points. Our number is the distance of the points in the script to `Placement`. The body's number is measured by the script inside Fusion, because Fusion builds the surface. No socket, no process, no `.f3d`. `SPIKE-FUSION-TIMELINE-PY`.
- **Station bundle:** one `.dat` for each station and one table with position, chord, twist and thickness.
- **The existing exporters keep the number that they have:** one maximum closest distance (FI-E22), or a maximum at cell midpoints (FI-E23). Asking for more from them is a new task, not a part of this one.
- Headers without names stay as they are (FIA-E8, FIA-E9).

## The import record

**Grain: one row is exactly one accepted import.** It is written in the same save as the accepted revision, and never changes. An edit makes a new revision; the record keeps naming the imported one, and the later one is found through its parent.

| Field | Meaning |
|---|---|
| `ImportId` | random id |
| `AcceptedId` | the accepted revision that this import made |
| `Outcome` | `converted` or `new-shape` |
| `SourceDigest`, `DigestAlgorithm`, `SourceKind` | digest of the file bytes; `blake3`; `stl`, `ply`, `3mf`, `3dm`, `step`, `scan` |
| `DeclaredUnit`, `ConfirmedUnit`, `ScaleToMetre` | what the file said (or none), what the person confirmed |
| `FitterVersion`, `SymmetryMode` | version text; `average`, `starboard`, `port`, `none` |
| `MaxMm`, `MaxPerChord`, `RmsMm`, `P95Mm` for each half | the measured distances, both directions together |
| `MaxAtEta`, `MaxAtChord`, `MaxHalf` | the place of the maximum, as in the expressiveness record |
| `ThicknessDeltaMm`, `TrailingEdgeDeltaMm` | largest differences |
| `SampleCountToFoil`, `SampleCountToSource`, `UnmatchedCount` | how many points |
| `LimitCodes` | what stopped the fit, for the source line: the stable codes of the refusals, each a code that `LimitOf` knows, with its `LimitAsked`, or `fitter-cap` for the fit's own cap; no code twice; or none. The kind and the words are derived, as below |
| `InterpolatedAreaMm2` | the covered area, or none |
| `LeftOutAreaMm2` | the area of the mount that was left out of the comparison, or none |
| `JigFiducialScaleResidualMm` | jig field (FI-D2), scans only: length found minus 1,100.0 mm |
| `RmsReverseLoftDeviationMm` | jig field (FI-D2), scans only: RMS of the distance from the scan to the foil, that direction only, both halves together, without the covered band |
| `JigTwistDeg` | measured twist of the bar, or *not checked* |

- These are **stored measurements.** They cannot be derived again, because the source is gone. That is why they are stored.
- The old flag `HighImportResidual` is not stored; `MaxMm` and `Outcome` say it.
- No file name, no path, no person.
- **Reference rule:** `AcceptedId` must exist, else `DOC-REFERENCE`, in the way of the CFD run records (FIA-E10).

## The expressiveness record

**Grain: one row is exactly one file that one version of the fitter could not hold.** It is new, append-only and never changed. It is written when the result is shown, before any act of the person, so it is not in the project; a later take-up adds an import record and does not change this row. It is one line in `expressiveness.jsonl` in the app's private folder for this Windows account (FIA-E12), and it is not sent anywhere.

| Field | Meaning |
|---|---|
| `SourceDigest`, `DigestAlgorithm`, `FitterVersion` | the identity: the same file with the same fitter adds no second row |
| `SourceKind` | `stl`, `ply`, `3mf`, `3dm`, `step`, `scan` |
| `LimitCode` | the stable code of the refusal; two when two limits bind. **Required:** the writer refuses a row without it |
| `LimitAsked` | what the fit had asked for: `channel-points`, `section-points`, `sections` or `folded-side`, with the number; one for each code |
| `MaxMm`, `MaxPerChord`, `MaxAtEta`, `MaxAtChord`, `MaxHalf` | `d`, and the place of the maximum |
| `RecordedUtc` | the time |

- **Derived on read, never stored:** the kind of limit, from `LimitCode`; and the words, from `LimitCode` and, when two limits of different kinds bind, the distance at the limit of the language. Where the row holds that distance is set in the design slice.
- `LimitAsked` is needed because `DSL-CURVE` is one code for several limits (spec, *Refusals with no code of their own*).
- No file name, no path, no person.

---

## Rider notes: data model

```mermaid
erDiagram
  RIDER ||--o{ RIDER_STATE : "RiderId"
  RIDER ||--o{ RIDER_NOTE : "RiderId"
  RIDER_STATE ||--o{ RIDER_NOTE : "RiderStateId"
  PHYSICAL_FOIL ||--o{ FOIL_GEOMETRY_LINK : "FoilId"
  PHYSICAL_FOIL ||--o{ RIDER_NOTE : "FoilId"
  RIDER_NOTE ||--o{ ANSWER_MEMBER : "NoteId"
  NOTE_ANSWER ||--|{ ANSWER_MEMBER : "AnswerId"
```

| Record (all new) | One row is exactly one… | Main fields | History |
|---|---|---|---|
| `Rider` | person | `RiderId` (ULID, the identity), `RecordedUtc`, `Label` (made by the app), `IsMe`, the day of the agreement to be recorded, `ModelEgressAllowed` with the day | the row with the latest `RecordedUtc` counts, old rows kept |
| `RiderState` | state of one rider from a day on | `RiderStateId`, `RiderId`, `EffectiveFrom`, `RecordedUtc`, `BodyMassKg`, `GearMassKg`, `Ability`, `CorrectsId` | append-only, Type-2 |
| `PhysicalFoil` | object that is ridden | `FoilId` (ULID), label | append-only |
| `FoilGeometryLink` | geometry given to one object at one time | `FoilId`, `ProjectId`, `SurfaceHash`, `AcceptedId`, reason (`import`, `scan`, `edit`), `RecordedUtc` | append-only |
| `RiderNote` | statement of one rider about one session | `NoteId`, `RiderId`, `RiderStateId`, `FoilId`, `SurfaceHash`, `SessionDate`, `RecordedUtc`, `Source`, conditions, `Text`, `CorrectsId`, `ContentBlake3` | append-only |
| `NoteAnswer` with `AnswerMember` | answer of one model to one run | `AnswerId`, `RunUtc`, model, contract version, `PhysicsHash` (hash of the computed numbers that the spec's A3 lists), the notes used | append-only; a rerun is a new row |
| `Tombstone` | erasure of one note, with every note joined to it by `CorrectsId`, or of one rider | `ErasureId`, kind, target id, `ErasedUtc` | append-only, never removed |

**Rules**

1. **State as of the session date.** When a note is saved, `RiderStateId` is the row of that rider with the latest `EffectiveFrom` that is not after `SessionDate`; for equal days the latest `RecordedUtc`; rows that a `CorrectsId` names are skipped. If there is none, the form asks for the weight at that date.
2. The end of a state is the next row's start. It is **derived**. There is no `IsCurrent` and no stored end.
3. A later row never moves an old note. The view compares the tied row with what rule 1 gives today, and offers a correction when they differ.
4. **Derived on read, never stored:** total weight, load, wing loading.
5. **The identity of a rider is `RiderId`.** Two files with *Rider 1* give two ids and two people. The label from another file is shown as *Rider 1 (from {project})* until this app gives it its own.
6. **The identity of a wing is `FoilId`.** A second scan of the same object adds a link, so the notes stay together. An edited design is another object until somebody builds and rides it; the person says so by linking it.
7. Counts are the only additive measure.
8. `SurfaceHash` is the existing hash of a foil's surface (FIA-E11). The first draft's `FoilSurfaceHash` was a second name for it and is dropped.

## Rider notes: storage

**One authority: `rider-notes.jsonl`** in the app's private folder for this Windows account (FIA-E12). One line, one record. Appends are flushed.

- **Format line:** the first line names the format, `cfdw-rider-notes-1`. A file with another format, or with a record kind that is not known, is not read in part and not rewritten: the view says that a newer version made it.
- **One writer:** every append and every rewrite holds a claim file beside the notes file, in the way of the project store (FIA-E22). A second instance waits or says that the notes are in use. So a tombstone cannot be lost under a rewrite.
 The search index is in memory only, with the scoring that the knowledge search has (FIA-E13), and is made new from the file.

**The project copy** is optional and off by default.

- It is a copy, not a second authority. A change is written to the notes file first; the project gets it at its next save.
- Two new optional keys: `imports` for the import records and `riderNotes` for the copy. Each is **left out when empty,** as the other optional parts are (FIA-E14).
- **Either key makes the file `cfdw-project-2`.** A project without optional parts is `cfdw-project-1` today, the rule is one function (FIA-E23), and the reader compares the file's format with it (FIA-E24); that function gets both keys. **An older version refuses a file with a new key** (FI-E28, list at FIA-E15); it does not ignore it. The app says so when the switch is turned on, and *Save a copy without rider notes* is always offered.
- A line of a project file holds at most 4,096 bytes (FIA-E16), so text is stored as a list of parts of at most 600 bytes, which stay under that limit when JSON escapes every character. A note has at most 8,192 bytes.
- **Size check first:** the size with the copy is calculated before writing. Above the project limit (FI-E31) the copy is refused and the project is saved without it.
- **What the copy holds:** the links of this project (`ProjectId`); the foils they name; the notes of those foils; the riders and states those notes name; the answers whose notes are all in the copy; and every tombstone.
- **Reference rule:** each note's rider, state and foil must be in the same copy; each `AcceptedId` of a link must be in this project; else `DOC-REFERENCE`. A foil that is linked in two projects has one link in each copy.

**Opening a project with a copy.** First collect the tombstones of both sides into the notes file. Then drop every row that a tombstone names. Then offer the remaining unknown rows to the person. Nothing is taken in without the answer. A rider taken in has `ModelEgressAllowed = false`.

**Tests:** a project of today reads unchanged; a project with each new key is refused by the reader of the base version; a broken reference is refused.

## Rider notes: erase

The order matters. Nothing here is atomic across two files, and nothing needs to be.

1. **Append the tombstone** to the notes file and flush. This is the moment of erasure. If it fails, nothing is erased and the app says so.
2. **Every reader filters by the tombstones:** view, index, question, project copy, take-in. There is one read function, `LiveRows` (new), and no other way to read rows. It leaves out every note joined by `CorrectsId`, in either direction, to a note that a tombstone names, and every answer that used one of them. The rewrite and the take-in use the same rule.
3. **Rewrite the notes file** without the erased rows, without states that no live note uses when a rider is erased, and without answers that used an erased note. New file, flush, rename.
4. **The open project's copy:** add the tombstone, drop the rows, at the next save. Until then the screen lists it as unfinished.
5. **Copies beside the project:** files left by a stopped save (FIA-E18) may hold the old bytes. They are listed by name and removed if the person agrees. The backup `.v1.bak` keeps `cfdw-project-1` bytes only (FIA-E17), so it never holds notes.
6. Make the index new.

**Redo.** At each start, and at each open of a project: if a row exists that a tombstone names, do steps 3 to 6 again. The result is the same however often it runs. A stop after step 1 therefore costs only time.

**Erasing a rider** names the `RiderId`. Every row of that id goes, whatever its time, now or from any later file. A person who comes back gets a new id. Because the id is never used twice, no cut-off time is needed.

**A tombstone holds** ids, the kind and a time. The ids are random and lead nowhere on this computer once the rows are gone.

**Not reached, and said so:** closed projects until they are opened here; backups of this computer and synced cloud folders; other computers; files given away; git history; the provider.

## Rider notes: cleaning, guard, egress

- **`NoteCleaner`** removes the eight kinds of the spec and marks each place. The secret, path and delimiter patterns come from today's cleaner, whose patterns hold no e-mail, telephone, handle, web address or coordinates (FIA-E19).
- **`NoteGuard`** is written apart, with its own patterns. It first normalises the text (Unicode NFKC) and drops invisible characters. It never changes the text; it refuses. The trigger inputs are the fixtures of AC-5.5.
- **Neither finds** names, places or health remarks. The preview says so. A saved note may hold personal data, and a project with a copy may too.
- **`NotesQuestionService`** is the only path from notes to a model. It reads `LiveRows`, drops riders without permission and counts them, turns the load into a 100 N band, gives riders letters, applies the limits of 50 notes and 64 KB, and passes the text inside the existing quoted-data marks (FIA-E20). The limits are needed because the cleaner's own caps are not set (FIA-E21).
- **The numbers sent** are the list in the spec's A3. None is calculated from a rider's weight, so two weights in one load band give the same request (AC-7.2).
- **The reader list is closed:** view, search, question, project copy. Studio's saved session and the assistant's history hold no note. AC-6.6 checks it with a test word.
- **Evaluation:** the feature is not built in until the AI Systems Engineer has an evaluation set of real notes and it passes (AC-7.6).

---

## Contracts at the seams

| Seam | Relied on | Label or spike |
|---|---|---|
| `Placement` | the one evaluator (FI-E5) | see register |
| 3DM package | reads a file from bytes (FIA-E1) | cuts and distances: `[Flagged]`, `SPIKE-3DM-IMPORT` |
| STEP reader | not there yet | `[Flagged]`, `SPIKE-STEP-IMPORT-NURBS` |
| STEP and 3DM release | open-and-measure receipt | `[Flagged]`, `SPIKE-CAD-02` |
| Fusion script | loft, check points, message | `[Inferred]`, `SPIKE-FUSION-TIMELINE-PY` |
| Project reader | refuses unknown keys (FI-E28) | see register |
| Consent window and number check | as today (AI-04, AI-03) | existing |

None of the spikes has run.

## Decisions that need an ADR

- **ADR-F1** import as one fit, the distance function, the import record.
- **ADR-F2** rider notes: one authority, optional copy, tombstone first, keys `imports` and `riderNotes`.
- **ADR-F3** the Fusion script, and no bridge to other programs.

## Delivery phasing

| Slice | Proves | Check | Waits for |
|---|---|---|---|
| 0 Spikes | STEP, 3DM, Fusion | proof folder for each | a Fusion seat for the third |
| 1 Mesh import | read, unit, fit, distance, limits, both records, take up, undo | AC-1.1 to 1.7, AC-1.11 to 1.20, AC-2.x | |
| 2 STEP and 3DM import, round trip | the two CAD routes | AC-1.8 to 1.10 | slice 0 |
| 3 Two exports | script and bundle | AC-3.x | Fusion spike for AC-3.3 |
| 4 Scan | synthetic scan, jig, root band | AC-4.x | slice 1 |
| 5 Notes without a model | add, paste, find, erase, copy | AC-5.x, AC-6.x | real notes from the human |
| 6 Ask about notes | permission, band, limits | AC-7.x | slice 5, a passed evaluation |

**Condition on slice 1 (Ruling 408 D2).** The import build has a design slice first. Before that slice is accepted, the Data and Persistence lens reads it, with its veto, on five points of the expressiveness record: the grain (one row is one fit, of one file digest, by one version of the fitter); who reads the rows; a cap; the rule for erasing; and that no path and no name is stored. This document sets no cap and no rule for erasing.

Stencil and adapter files for the jig are not in this plan (FI-D2, Ruling 382 D4).

## LOA conformance

Deterministic at the floor; the model is read-only and cannot change a foil. Repeats are safe: erase, take-in and index. Interfaces are closed and limited in size. Local events hold no text, label, weight or path.

---

## Evidence register

| Id | Claim | Source | Label |
|---|---|---|---|
| FIA-E1 | The 3DM library reads a file from bytes in memory. | `src/CfdWorkbench.Core/Rhino3dmExport.cs:109` (`File3dm.FromByteArray(bytes)`) | [Verified] |
| FIA-E2 | The project references `Rhino3dm` 8.35.0. | `src/CfdWorkbench.Core/CfdWorkbench.Core.csproj:10` (`Rhino3dm`) | [Verified] |
| FIA-E3 | `DatImport` grades its fit on the vertical gap at a source point. | `src/CfdWorkbench.Core/DatImport.cs:227` (`Math.Abs(yFit - p.Upper[k].Y)`) | [Verified] |
| FIA-E4 | That fit is accepted when the largest gap is at most 1e-5 of the chord. | `src/CfdWorkbench.Core/DatImport.cs:267` (`maxRes <= 1e-5`) | [Verified] |
| FIA-E5 | The section replacement calls the Euclidean measure, which is taken both ways. | `src/CfdWorkbench.Core/SectionReplace.cs:150` (`DatImport.EuclideanResidual`), `src/CfdWorkbench.Core/DatImport.cs:376` (`both ways`) | [Verified] |
| FIA-E6 | `Placement.Surface` samples 41 by 101 points by default. | `src/CfdWorkbench.Core/Placement.cs:306` (`stations = 41, int chordSamples = 101`) | [Verified] |
| FIA-E7 | The port side of a FoilDSL foil mirrors y. | `docs/specs/foildsl.md:280` (`The port side mirrors Y`) | [Verified] |
| FIA-E8 | The STEP export writes a fixed time. | `src/CfdWorkbench.Core/StepAp203Export.cs:14` (`FixedZeroPiiTimestamp`) | [Verified] |
| FIA-E9 | The 3DM check looks for private tokens in the file. | `src/CfdWorkbench.Core/Rhino3dmExport.cs:116` (`CheckZeroPii`) | [Verified] |
| FIA-E10 | A CFD run record must name an accepted revision that exists. | `src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:388` (`DOC-REFERENCE`) | [Verified] |
| FIA-E11 | A design row holds the surface hash. | `src/CfdWorkbench.Core/AuthoringSession.cs:17` (`string SurfaceHash`) | [Verified] |
| FIA-E12 | A helper makes a private folder for the Windows account. | `src/CfdWorkbench.Persistence/WindowsNative.cs:321` (`EnsurePrivateDirectory`) | [Verified] |
| FIA-E13 | The knowledge search uses BM25 with k1 = 1.2 and b = 0.75. | `src/CfdWorkbench.Core/Assistant/KnowledgeRetriever.cs:34` (`Bm25K1 = 1.2`), `src/CfdWorkbench.Core/Assistant/KnowledgeRetriever.cs:35` (`Bm25B = 0.75`) | [Verified] |
| FIA-E14 | An optional part of the project is left out when it is null. | `src/CfdWorkbench.Core/AuthoringSession.cs:47` (`JsonIgnoreCondition.WhenWritingNull`) | [Verified] |
| FIA-E15 | The reader has a fixed list of optional keys. | `src/CfdWorkbench.Core/AuthoringSession.cs:4964` (`"analysis", "setup", "experiments", "cfd", "notebook", "optimizations", "studio"`) | [Verified] |
| FIA-E16 | Each line of a project file has at most 4,096 bytes. | `src/CfdWorkbench.Core/AuthoringSession.cs:4959` (`<= 4096`) | [Verified] |
| FIA-E17 | The store writes the backup `.v1.bak` only when a save turns a `cfdw-project-1` file into `cfdw-project-2`. | `src/CfdWorkbench.Persistence/ProjectStore.cs:125` (`.v1.bak`), `src/CfdWorkbench.Persistence/WindowsProjectStore.cs:247` (`NativeProject.FormatOf(disk) == "cfdw-project-1"`) | [Verified] |
| FIA-E18 | A stopped save can leave a temporary file. | `src/CfdWorkbench.Persistence/UnfinishedSave.cs:13` (`when it stopped before the rename`) | [Verified] |
| FIA-E19 | Today's cleaner has no pattern for e-mail, telephone, handle, web address or coordinates. | the author read the whole pattern list, `PromptRedactor.cs` lines 74 to 104 at `74e20f75`: secrets, file paths, default Windows computer names, delimiters, control bytes | [Inferred] |
| FIA-E20 | The prompt cleaner has an opening mark for quoted data. | `src/CfdWorkbench.Core/Assistant/PromptRedactor.cs:62` (`<<<CFDW_QUOTED_DATA`) | [Verified] |
| FIA-E21 | The cleaner's limit for a whole prompt is not set. | `src/CfdWorkbench.Core/Assistant/PromptRedactor.cs:59` (`MaxPromptUtf8Bytes = int.MaxValue`) | [Verified] |
| FIA-E22 | An overwrite in the project store creates a writer claim file in the folder. | `src/CfdWorkbench.Persistence/ProjectStore.cs:129` (`.cfd-writer.claim`), `src/CfdWorkbench.Persistence/WindowsProjectStore.cs:239` (`Owned.Create(parent, ProjectStore.ClaimName())`) | [Verified] |
| FIA-E23 | A project without any optional record has the format `cfdw-project-1`; otherwise it is `cfdw-project-2`. | `src/CfdWorkbench.Core/RunRecord.cs:230` (`"cfdw-project-1" : "cfdw-project-2"`) | [Verified] |
| FIA-E24 | The project reader requires that the file's format equals the one that this rule gives. | `src/CfdWorkbench.Core/AuthoringSession.cs:5054` (`format == RunRecord.Format(`) | [Verified] |
| FIA-E25 | The minimum tip chord has a refusal code of its own. | `src/CfdWorkbench.Core/TipChord.cs:13` (`RefusalCode = "DSL-TIP-CHORD-MIN"`) | [Verified] |
| FIA-E26 | The assessment refuses a pointed tip and a profile with two knot vectors without naming a code; the default of that call is `DSL-GEOMETRY`. | `src/CfdWorkbench.Core/Geometry.cs:343` (`Only an open or rounded tip`), `src/CfdWorkbench.Core/Geometry.cs:358` (`Independent profile x mappings are not assessed.`), `src/CfdWorkbench.Core/Geometry.cs:570` (`string code = "DSL-GEOMETRY"`) | [Verified] |

## Open items

- FI-Q1 (direct analysis) and FI-Q2 (the rider's height) are closed by Ruling 392. The raw file is never analysed: the Owner read the answer of the human so (part D1). Height is not collected, on the word of the human of 2026-12-29 (part D3).
- A free tip cap has no refusal and no code (spec, *Refusals with no code of their own*).
- Real rider notes are missing; only the human can supply them. Slices 5 and 6 cannot be accepted before.
- All numbers called provisional wait for a measurement or for the owning lens.

---

## Gate record

Every non-author veto is **pending**. The author clears none.

| Scope | Reviewer | Veto | Status |
|---|---|---|---|
| Geometry and distance | `computational-geometry-expert` | a second authority, an unreported distance, assumed continuity | `pending` |
| Privacy and egress | `privacy-data-governance` | detection claims, erasure, permission | `pending` |
| Data model and storage | `data-persistence-architect` | grain, identity, history, erase, old readers | `pending` |
| Untrusted files and injection | `security-identity-architect` | unbounded reads, links, quoted data | `pending` |

First read 2026-12-29: blocked. The fix round is Ruling 382 D4. Second read 2026-12-29: open items, fixed in the last round by Ruling 386. Delta of XS r4b (Claude Opus 5.6), 2026-12-29; its reads are pending. Delta of XS r4c (Claude Opus 5.6), 2026-12-29 (Ruling 408 D2). The geometry lens read the delta of XS r4c: veto not triggered. The reader of record passed it with conditions. Their texts are in the fix round.

`GATE define-architecture · 2026-12-29 · computational-geometry-expert, privacy-data-governance, data-persistence-architect, security-identity-architect · criteria met: pending · verdict: pending · vetoes→resolution: delta read pending`

---
**Handoff:** → `/design-slice` for each slice, after the gate and the spikes.
