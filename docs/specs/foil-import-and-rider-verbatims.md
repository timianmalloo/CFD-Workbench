---
id: spec-foil-import-and-rider-verbatims
title: "Spec: Foil import and export, 3D scan alignment with the metrology jig, and rider notes"
type: spec
status: draft
owner: "@opus-coord-8w"
phase: "specification: deltas of XS r4b and r4c (Rulings 392, 398, 400, 406, 408) written; r4c read, its fix round written"
tags: [spec, cad-import, cad-export, 3d-scanning, metrology-jig, foildsl, verbatims, privacy, data-model]
links:
  - { to: proposal-foil-import-3d-scanning-export-and-rider-verbatims, rel: refines }
  - { to: proposal-foil-3d-scanning-metrology-jig-build, rel: refines }
  - { to: adr-0013-cad-export-kernel, rel: relates-to }
  - { to: architecture-cad-export-kernel, rel: depends-on }
  - { to: kb-modern-wingfoil-benchmarks, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: design-language, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-29"
summary: >-
  Three-layer specification of (1) import of a foil from STL, PLY, 3MF, 3DM and STEP into FoilDSL and two new exports,
  (2) alignment and fitting of a 3D scan taken on the metrology jig, and (3) rider notes tied to a foil. FoilDSL stays
  the only geometry authority. An import within 10 micrometres is a conversion; above that it is a draft or is not
  held, names its limit, and the person may take the fit up as a new shape. Rider notes have one authority on this computer, erasure that wins everywhere,
  and leave for a language model only per rider and per send.
---

# Spec: Foil import and export, 3D scan alignment with the metrology jig, and rider notes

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

- **Status:** Draft. The first non-author read (2026-12-29) blocked it. Two fix rounds followed: Ruling 382 D4, and Ruling 386, the last. It is not accepted while a criterion rests on a spike that has not run. The rider notes part is also not accepted until the human supplies real rider notes.
- **Tier (cost of error):** T1. Untrusted files, geometry of record, personal data of riders, text sent to a model provider.
- **Author / date:** first draft: track XS r2 (`xs-r2`), 2026-12-29. Both fix rounds: track `xs-r2-fix` (Claude Opus 5.6), 2026-12-29.
- **Related:** [Import and verbatims proposal](../proposals/foil-import-3d-scanning-export-and-rider-verbatims.md) · [Jig proposal](../proposals/foil-3d-scanning-metrology-jig-build.md) · [ADR-0013](../adr/0013-cad-export-kernel.md) · [CAD export architecture](../architecture/cad-export-kernel.md) · [Benchmarks](../knowledge/modern-wingfoil-benchmarks/index.md) · [Studio spec](cli-centric-cfd-studio.md) · [Design language](../../DESIGN.md) · [Architecture](../architecture/foil-import-and-rider-verbatims.md).

**Confidence labels.** `Verified`: the author opened the cited line at commit `74e20f75` (from FI-E37 on: `223d8797`), or the cited page on the date given. `Inferred`: reasoned, not run. `Flagged`: unknown, unmeasured or with no source; where the design rests on it, a spike is named. Every Verified claim is one row of the evidence register at the end of Part A (`FI-E1`).

---

## Part A — Functional specification

*What the product must do and why. Owner: Product Strategist.*

### Problem

1. **A foil that exists as a file cannot come in.** The app imports 2D sections from `.dat` (FI-E1). It exports five formats (FI-E2), and imports no 3D foil.
2. **A foil that exists as an object cannot come in.** A scan has a wrong or unknown unit, a pose, the jig in the picture, a covered root and small errors along a span of 725 to 955 mm (FI-E3).
3. **What a rider felt is not tied to the foil.** Nothing in the app holds it.

**The need, free of any solution:** bring a foil in with an honest number for how far it moved; send a foil out with the same honesty; and keep what riders say next to the foil that they rode, with their consent and with a real erase.

**Strength of the evidence:** `[Flagged]`. The three increments are one request, recorded in the continuation plan (FI-E4). For rider notes nobody has observed when, where or on what device notes are made. The first draft carried invented rider quotes; they are removed. **Real rider notes are the missing input, and only the human can supply them** (Ruling 382 D4). They are the fixtures for US-5 to US-7. No criterion below uses an invented quote as its proof.

### Target users

- **Primary: a foil designer** who owns files or physical wings, and who keeps their own notes.
- **Secondary: another person who rode the foil** and whose words the designer writes down. That person may refuse, and may ask for erasure.

### Core scenario

1. **Import (Increment 1).** The designer imports a file. The app checks size, unit and shape, fits FoilDSL and shows the largest distance between file and result. At 10 micrometres or less it is a conversion. Above that it is a draft or is not held, and names its limit; the designer may take the fit up as a new shape.
2. **Scan (Increment 2).** The designer drops a scan taken on the jig. The app checks the length against the jig, removes the jig, aligns the wing, shows the difference between the two halves, and fits. The result is a draft.
3. **Rider notes (Increment 3).** The designer adds a note with the date of the session and the rider, or pastes notes from a chat. The app removes the private items that it can find, says what it cannot find, and saves. Later the designer searches, asks a model with consent, or erases.

### Decided scope (Ruling 382 D4)

| Id | Decision |
|---|---|
| FI-D1 | A local script and STEP first. No commercial translation kit and no cloud translation in v1: nothing leaves the machine (Ruling 382 D4). |
| FI-D2 | The two measured jig fields stay in Increment 2, in the import record. Stencil and adapter generation wait until alignment is shown on a synthetic scan and twist is measurable (Ruling 382 D4). |
| FI-D3 | A rider's notes may go to a model only if that rider's permission is on. It is off by default for everyone but the user. The load goes as a band (Ruling 382 D4). |
| FI-D4 | Append-only with compaction on erase, in this form: one authority; the tombstone written first and honoured by every reader and by sync; compaction as an idempotent redo; tombstones applied on open; no claim of atomicity across two files (Ruling 382 D4). |

### In scope / Out of scope

**In scope**

- **Increment 1:** import of `STL`, `PLY`, `3MF`, `3DM` and `STEP`; a Fusion script export; a station bundle export; the Studio command for the exports that exist.
- **Increment 2:** alignment and fitting of a scan from the jig, or of a scan without the jig.
- **Increment 3:** rider notes, search, a question to a model, erasure.

**Out of scope**

- **A second geometry.** A raw mesh is never stored or solved. FoilDSL through `Placement.cs` is the only authority (FI-E5). The request also named "direct analysis" of an imported file (FI-E6). The raw file is never analysed: the human answered on 2026-12-29, and the Owner read the answer so (**FI-Q1**, Ruling 392 D1). Every import is expressed in FoilDSL, and analysis runs on the fitted shape. A foil that is not held says so with its `d`, and is kept as an expressiveness record; A1 says when the person may take its fit up as a new shape, and nothing is analysed before that.
- **Reading `.f3d` and `.sldprt`,** and driving Fusion or SolidWorks from this app. The person exports STEP from their own program. For Fusion the app saves a small script that does it.
- **A promise of an `.f3d` file.** The product spec forbids it (FI-E7).
- **`.s3dx` of Shape3D.** No public description of the format was found on 2026-12-29 (`[Flagged]`). `SPIKE-SHAPE3D-FORMAT` starts with a read of the format owner's terms. There is no reverse engineering before a ruling. Until then Shape3D is served by `STL`, which its 3D export option writes (FI-E35).
- **An XFLR5 project file.** No evidence of need and no opened format description. The station bundle covers the exchange.
- **Stencil and adapter files for the jig** (FI-D2).
- **A new tolerance class for scans** (Ruling 382 D4).
- An accessibility work programme, by the human's direction (FI-E8). No existing property is removed.

### A1. Geometry contract

**One authority.** Every accepted foil is FoilDSL, evaluated by `Placement.cs`. After an import the source is discarded. Its digest and the measured distances stay.

**What the fit may use.** *Language*: FoilDSL sets it. *Fit*: a rule of this import, which the language does not ask for. Whether 16 channel points or 32 section points are enough for a **real** file is not measured.

| Item | Rule | Set by |
|---|---|---|
| Axes | +x aft, +y starboard, +z up, root leading edge at the origin (FI-E9). The step from file to axes is a rotation and a move. A mirrored file is refused, never flipped in silence | the frame: language. The step and the refusal: fit |
| Cutting planes | normal to +y, never tilted. Section planes do not bank in FoilDSL (FI-E10) | language |
| Twist | about the leading edge of each station; sign as in FoilDSL | language |
| Pitch datum | a CAD file: its own axes. A scan on the jig: the jig's top face. A scan without the jig: the root chord is zero, and the result says *pitch not known* | fit |
| Channels | degree 3, 4 to 16 control points (FI-E11) | language |
| Sections | degree 5, 6 to 32 control points for each side (FI-E11) | language |
| Knots | all stations share one knot vector. The language asks for no shared knots, neither between the two sides of a profile nor between profiles (FI-E37). Sections with other knots may be evaluated on fitted copies that may move by up to 10 micrometres (FI-E38), the whole budget of a conversion | fit |
| Between stations | the linear blend of Rule A (FI-E12). A shape between stations that differs from it shows up as distance | language |

**Continuity is measured, not assumed** (FI-E13). No tangent or curvature continuity is claimed for an imported foil. For each result the app measures, on `Placement`, the one-sided tangent and curvature on both sides of the mirror plane (eta = 0) and of each fitted station. A tangent jump above 0.1° is reported as a corner (FI-E14), and the report says whether it is in the file or made by the blend (*Jumps of the straight blend*, below). A curvature jump is shown as a number, with no tolerance; at the mirror plane it is always zero, because FoilDSL mirrors y exactly (FI-E36). Neither blocks a draft; both are shown.

**The distance between file and result**

- **From the file to the foil:** *every* vertex of a mesh, or for CAD surfaces a grid on each face with at most 1 mm between points (provisional), plus its knot lines and edges. Nothing is thinned out.
- **From the foil to the file:** a grid of 129 spanwise by 2,001 chordwise points for each station interval, plus knot lines, leading edge, trailing edge and tips. This is the repository's own fine grid (FI-E15).
- **No match through the trailing edge:** a point of the upper side is only matched to the upper side of the other surface. A match whose normals point more than 90° apart is rejected and the next nearest is taken. A point with no valid match is counted and shown.
- **Reported:** maximum, RMS and p95 in millimetres; the maximum divided by the local chord; the place of the maximum; the difference in span, chord, largest thickness and trailing-edge thickness; the number of points in each direction; and the words *sampled, not a bound*.
- **Against the whole file, per half.** The distance is always measured against the whole source, for the starboard half and the port half, whatever symmetry choice was made. The worse half counts. This holds for CAD files as for scans. The one exception is an area that the person left out (*A foil drawn with its mount*, below).
- **Covered areas:** a band that the scanner could not see is *interpolated, not measured*. Its width and area are shown. It is not part of maximum or RMS.

**The one table of outcomes.** `d` is the largest of: the maximum distance, the largest-thickness difference and the trailing-edge difference, each at its station.

| d in mm | Outcome | Words shown |
|---|---|---|
| d ≤ 0.010 | **conversion, accepted** (A4.6, FI-E16) | Converted. Largest distance {d} mm, {n} of the local chord |
| 0.010 < d ≤ 0.050 | **draft** | Draft, very near its source |
| 0.050 < d ≤ 0.200 | **draft** | Draft, near its source |
| 0.200 < d ≤ 1.000 | **draft** | Draft, some way from its source |
| d > 1.000 | **draft** | Draft, far from its source |

- The first line is the only acceptance. The other lines describe, they accept nothing (Ruling 382 D4).
- **A conversion needs zero unmatched points, no interpolated area and no area left out; otherwise the outcome is a draft.**
- Every result of a held foil says: *Analysis runs on the fitted shape, {d} mm from the file.*
- Both numbers are always shown: millimetres, and the same distance divided by the local chord. At a 30 mm tip chord, 0.050 mm is 0.0017 of the chord.
- **A scan that is held is always a draft,** also at 0.010 mm or less, because the distance is against a measured source, and the scanner has its own error. The text says so.
- **A fit that is not a conversion becomes a foil only by the person's act** *Take up as a new shape*. The result is a new design. Its source line names the kind of file, `d`, and the limit that stopped the fit, or says that no limit stopped it. The source line stands on the design and on every analysis result of it. It is never called a conversion of the file (FI-E17).

**What the person reads.** The word follows the measured `d` and the limit that stopped the fit, never the name of the shape. A twist about the quarter chord came within 0.0013 mm (FI-E39) and an ellipse within 0.0054 mm (FI-E40), each with 8 control points: both are within a conversion, although FoilDSL has no twist axis and no rational weight. (That ellipse was measured to its closing point; what the product does with such a tip is *A tip that closes*, below.)

| Words | Said when |
|---|---|
| *Converted*, or a *Draft* line | the fit gives an outcome of the table above |
| **Not held yet, product limit** | `d` is above 0.010 mm, and the limit that stopped the fit is on the list *Admitted and not built* |
| **Does not fit**, with its `d` | `d`, measured at the limit of the language, is above 0.010 mm because a ruling refused what the shape needs: more than 16 channel points or 32 section points (refused until measured), a twist-axis number, rational weights, a side that folds back (Rulings 400 D2 and 406 D1) |

- **The limit that stopped the fit.** The fit adds control points and sections while `d` still falls. If the next step is refused while `d` is above 0.010 mm and still falling, that refusal is the limit, and `d` is the one of the last fit before it. A side that folds back is refused when the fit first asks for it. If `d` has stopped falling, no refusal stopped it, and the *Draft* line applies: more of the same would not help. If the fit stops at its own cap while `d` still falls, the *Draft* line names that cap.
- **When a limit of the product and a limit of the language stop the fit together,** the result names both, and the words wait for a measurement (Ruling 408 D2). The fit goes on past the limit of the product, *for the measure only*, up to the limit of the language: there the language refuses each further step, or a further step no longer lowers `d`. *Does not fit* is said only if `d` is still above 0.010 mm there. Otherwise the words are *Not held yet*, also when the fit stops at its own cap before it gets there. A verdict on the language that was not measured is never shown.
- **What "past the limit of the product" means for the person.** The shape of that fit is not certified. It is not offered as certified, and it is not offered to be taken up. It is used for one number alone, shown as *{d} mm at the limit of the language*. The `d` of the result stays the one of the last fit before the refusal.
- *Provisional, no ruling settles it:* if two limits stop the fit together and the code of the product limit is not on the list *Admitted and not built*, the words *Not held yet* are not used, because that list is closed. The *Draft* line applies in place of *Not held yet*, and names both limits; *Does not fit* still stands above 0.010 mm at the limit of the language.
- **Not held: nothing is analysed before the person takes the fit up** (Ruling 408 D2). A foil that is *not held yet* or *does not fit* may be taken up as a new shape when its `d` was measured, by the same act and with the same source line as a draft. Until that act there is no analysis, the file stays as it was, and the project is unchanged.
- **No measured `d`, no take-up.** A result that is not measured shows no distance and cannot be taken up.
- **What is taken up must itself certify.** It is the last fit that the parser and the assessment both accept, with the `d` that was measured on that same fit. *Provisional, no ruling settles it:* if no fit was accepted, the result says *Nothing to take up yet*, and the act is not offered, also when a `d` was measured past the limit of the product.

**Admitted and not built.** One row for each class that a ruling admitted and that no build has yet. *Not held yet* is said for these rows only. When a row's round joins, the row goes, and nothing else in this spec changes. With no row, the words are never used. A limit of the product whose code is not on this list gives the *Draft* line, labelled *product limit*, unless *Does not fit* stands (above).

| Class | Code of the refusal | What will hold it | Fixture |
|---|---|---|---|
| a foil that needs seven or more different sections; with more than 10 points a side the same code comes at five or six (FI-E52) (**remove this row when GE r1 joins**) | `GEOMETRY-QUERY-OPERATIONS` (FI-E41) | GE r1: the proof counts the two sections that one query reads, not all (Ruling 406 D1). FoilDSL does not change | the smooth loft of the study: 0.0351 mm at six sections (FI-E42) |

**The expressiveness record.** It is kept when a foil is not held. It names the file kind, `d` with its place, and the limit that stopped the fit, labelled **limit of the language** or **limit of the product**. The label comes from the stable code of the refusal, by one rule in the architecture. The record holds no path and no name of a person. It stays on this computer.

**Refusals with no code of their own.** No code is invented here, and without a code there is no record.

| Gap | Code place | Until it has a code |
|---|---|---|
| A free tip cap: the fit has no way to ask for it, so nothing refuses | the parser takes three tip modes (FI-E43) | the *Draft* line, with `d` and its place at the tip; the words *Does not fit* cannot be shown for it |
| `DSL-CURVE` is one code for the point count, the degree, the knots and a side that folds back (FI-E44, FI-E45) | the checks of one curve in the parser | the label is right, *limit of the language*; the record adds what the fit had asked for |

A twist axis and rational weights have no code either. A shape that needs one meets the point limit first, so it carries that code.

**A tip that closes: a product limit.** The chord at the tip is at least max(5 mm, 2 % of the root chord) (FI-E46), by the human's rule (Ruling 93, confirmed by Ruling 406 D2). So an import whose tip closes ends at that chord, a little short of its file. More points do not help, so the outcome is a *Draft* line, and never *Converted* above 0.010 mm. The result labels the limit **product limit** and shows `d` in millimetres, `d` over the chord of the fitted foil there (the chord of the file is zero at such a tip), and the place of the maximum. An example, measured on **one** made ellipse and no promise for another foil (FI-E47, FI-E48, FI-E49):

| Tip | `d` | Words |
|---|---|---|
| rounded, no camber | 0.034 mm | Draft, very near its source |
| rounded, 2 % camber | 0.100 mm | Draft, near its source |
| open, no camber | 0.222 mm | Draft, some way from its source |

**Jumps of the straight blend.** FoilDSL blends in a straight line between two sections, so a smooth foil gets a small tangent jump at each station and at the mirror plane. With closer sections `d` falls with the square of the spacing, and the jump only in proportion.

- **The fit adds sections until `d` is at or under 0.010 mm, and not for the jump.** On the loft of the study 8 shifted sections give 0.0090 mm with a jump of 0.1452° (FI-E50).
- A jump above 0.1° is shown with its place. Where the file has no such jump at that place, the text says *made by the straight blend between sections, not a corner in the file*. Where the file's own jump cannot be measured, it says *not compared with the file*.
- *The other choice:* add sections until the jump is under 0.1° too. On that loft, without the shift, this takes 12 sections (0.0924°) in place of 11 (0.1016°) (FI-E51); it costs proof room, and a foil within 0.010 mm could then be stopped by a limit.

**A foil drawn with its mount.** A mast pad, a fuselage or bolt holes are not a matter of the language: they are not the wing. The import leaves them out of the comparison.

- The app proposes the area and the person confirms it. Nothing is left out in silence.
- The result shows the place and the size of the area as *left out, not compared*, and claims no distance there. `d` is that of the rest, and the text says so.
- **An area left out makes the outcome a draft,** as an interpolated area does: the wing surface there comes from the sections beside it and not from the file, so nothing shows that it is within 0.010 mm.

### A2. Files that are refused

| Check | Refused when | Code |
|---|---|---|
| Link | the path is a symbolic link or a reparse point | `IMP-SYMLINK` |
| Empty | 0 bytes, or no surface inside | `IMP-EMPTY` |
| Size | more than 256 MB | `IMP-OVERSIZED` |
| Count | more than 10,000,000 triangles or 5,000,000 vertices | `IMP-COMPLEXITY-CAP` |
| Packed size | a 3MF that grows more than 200 times | `IMP-BOMB-REFUSED` |
| Form | cut off, wrong syntax, NaN or infinite numbers, no thickness | `IMP-MALFORMED` |
| Span or chord | span outside 200 to 2,500 mm, or root chord outside 30 to 400 mm, in the unit chosen | `IMP-UNIT-OUT-OF-RANGE` |
| Unit | **ambiguous:** two or more of mm, cm, m, in give a span from 200 to 2,500 mm, and the file names no unit | `IMP-UNIT-AMBIGUOUS` |
| Mirror | the file is left-handed | `IMP-MIRRORED` |
| Format | not one of the five | `IMP-FORMAT-UNSUPPORTED` |

- Sizes are provisional.
- With exactly one fitting unit the app proposes it and the person confirms it. With two or more the person chooses among those that fit. With none, nothing can be imported. **No choice can take in a foil outside the span and chord limits.**
- A unit that the file names can be changed only to one that puts the span inside the limits.

### A3. Rider notes: what one row is, and the rules

**Names.** The interface says *rider note*. The word *verbatim* stays in the title and the ids of these documents only.

| Row | One row is exactly one… | Rule |
|---|---|---|
| Rider | person, known by a random id (`RiderId`) | the label is made by the app: *Rider 1*, *Rider 2*. There is no name field. One rider can be marked *This is me*. For any other rider the person must confirm that this rider agreed to be recorded; the day is stored. Two riders with the same label from two files stay two riders |
| Rider weight and skill | state of one rider from a day on (`EffectiveFrom`): body weight, gear weight, ability | a change adds a row. `EffectiveFrom` may be in the past. A typing error is corrected by a row that names the wrong one. Height and stance are not asked, because nothing uses them; the human confirmed it for height on 2026-12-29 (**FI-Q2**). A weight belongs to one rider and one context: the wind, water and discipline of a session stand on the note. What context adds to a weight: by default, nothing |
| Physical foil | object that was ridden (`FoilId`) | a new scan or an edited design adds a link to a geometry. Notes stay with the object |
| Note | statement of one rider about one session | holds the **session date**, the time of writing, the rider, the weight row valid **on the session date**, the foil and its geometry at that time, conditions (wind range, water state, discipline), the source (*mine*, *told to me*, *pasted*), and the text. It never changes. A correction is a new note that names the old one |
| Answer | answer of one model to one request, over a named set of notes and one set of computed numbers | a new run adds a row; nothing is overwritten |
| Tombstone | erasure of one note or one rider | an id, the kind and the time. No text, no weight, no label |

**The load of a past note never changes in silence.** The note keeps the weight row that it was tied to. If a corrected or earlier weight row appears later, the note says so and offers the new one; taking it is a correction note.

**A note and its corrections are one chain.** Erasing any note of a chain erases the whole chain, so an older text never comes back.

**Purpose.** To help the designer of a foil to design the next one. Not for judging people, not for health conclusions, not for training a model. That the provider does not train on what it receives depends on its terms, and the consent window says so. **Basis:** the designer's own words, or the rider's agreement to be recorded; for a model, that rider's permission also.

**What is found and removed before saving.** Eight kinds, each with one fixture: e-mail address; telephone number; `@handle`; web address; coordinates (latitude and longitude); Windows user path; a secret (the patterns of today's prompt cleaner); the sign-in name of this Windows account. The cleaner of today finds secrets, paths and default computer names, and knows only the operating-system name (FI-E18). The other kinds are new.

**What is not found:** names of people, names of places, remarks on injuries or health. The preview says so each time, in these words: *Names, places and health remarks are not found automatically. Read the text before you save.* So a saved note may hold personal data. No sentence of this spec claims otherwise.

**A second, independent check.** After cleaning, a guard with its own patterns reads the text again, in a normalised form without invisible characters. If it finds one of the eight kinds, the save is refused with `VERB-PII-BLOCKED`.

**Where notes live, and who reads them**

- **One authority:** the notes file on this computer.
- A **copy** in the project file exists only if the person turns on *Keep rider notes in this project*. It is off by default. So a shared project has no notes unless somebody chose it.
- **The readers are these four and no other:** the Rider notes view, its search, *Ask about notes*, and the project copy when it is on. The council, briefs, the notebook, exports, local events, Azure runs, Studio's saved session and the assistant's history never hold a note.
- **A copy without notes:** *Save a copy without rider notes* is in the File menu and beside the switch. It leaves the open project as it is.

**What may go to a model provider**

- Only by *Ask about notes*, after the existing consent window that shows the exact bytes.
- Only notes of riders whose permission is on. **Off by default; on for the rider marked *This is me*.** The person who turns it on for somebody else confirms that this rider agreed; the day is stored.
- Sent: the text, ability, conditions, and the load as a band of 100 N (for example *800 to 900 N*). The exact load in newtons is the weight, so it is not sent. In one request riders are A, B, C.
- Sent as computed numbers, from the saved runs of the foil: span, area, aspect ratio, thickness, and for each speed and angle of attack the lift coefficient, drag coefficient, their ratio and the lowest pressure coefficient. **None of them is calculated from a rider's weight.** Numbers that depend on the load, such as takeoff speed or wing loading, are not sent.
- Not sent: weights, session date, label or id of the rider, foil name.
- The consent window repeats: *Names, places and health remarks are not found automatically. Read the text before you send.*
- At most 50 notes and 64 KB of text in one request (provisional).

**Retention.** Notes stay until erased. An optional limit in months can be set. It counts from the time of writing, and a note that passes it is erased with a tombstone like any other. Search is an index in memory and is made again from the notes.

**Erase.** From the moment of the tombstone no reader shows the note. The rest is cleaning, and cleaning can be repeated. Before and after, the app names what it cannot reach: closed projects until they are opened here; an unfinished file of a stopped save; backups of this computer and synced cloud folders; other computers; files already given away; git history; and what a model provider received.

### User stories and acceptance criteria

#### Increment 1, import and export

**US-1. As a designer, I want to bring in a foil file with an honest distance, so that FoilDSL stays my only geometry.**

- **AC-1.1 (evaluator is right)** **Given** a wing written by the app's own STL export with every vertex moved along z by 0.008, 0.012 or 0.30 mm **When** the distance from the file to the unmoved foil is measured **Then** the maximum is 0.008 ± 0.001, 0.012 ± 0.001 and 0.30 ± 0.001 mm, and in the other direction it is at most the move plus the exporter's own reported deviation. With no move, the first is at most 0.001 mm. An evaluator that returns zero, or that reads 0.009 mm low, fails this test.
- **AC-1.2 (edges)** **Given** fixtures whose measured `d` is 0.010, 0.011, 0.050, 0.051, 0.200, 0.201, 1.000 and 1.001 mm **When** the fit ends **Then** the outcomes are: conversion; draft very near, twice; draft near, twice; draft some way, twice; draft far.
- **AC-1.3** **Given** a draft **When** the person does nothing more **Then** the accepted foil and its history are unchanged. **When** they choose *Take up as a new shape* **Then** a new design exists, its source reads *New shape from {file kind}, {d} mm from its source, stopped by {limit}*, or *no limit stopped the fit* in place of the last part, and the word *converted* is not used.
- **AC-1.4 (halves)** **Given** a CAD wing whose port tip is 0.40 mm lower than its starboard tip **When** it is imported with any symmetry choice **Then** the two halves have their own numbers, and the worse one decides the outcome.
- **AC-1.5 (no match through the edge)** **Given** a wing with a trailing edge 0.5 mm thick and an upper side moved by 0.30 mm toward the lower side **When** the distance is measured **Then** the maximum near the trailing edge is 0.30 ± 0.01 mm and not smaller.
- **AC-1.6 (record)** **Given** an accepted import, or a fit that was taken up as a new shape, **When** the project is saved and opened **Then** exactly one import record names that accepted revision, with the fields of the architecture. **When** the foil is edited **Then** the record still names the imported revision.
- **AC-1.7 (refusal)** **Given** a `.s3dx` file **When** it is chosen **Then** it is refused with `IMP-FORMAT-UNSUPPORTED` and the text says to export `STL` from Shape3D.
- **AC-1.8 (spike: `SPIKE-STEP-IMPORT-NURBS`)** **Given** one STEP file each from Fusion, Rhino and SolidWorks **When** it is imported **Then** it gives an outcome of the table, or a refusal that names the part of the file that is not supported.
- **AC-1.9 (spike: `SPIKE-3DM-IMPORT`)** **Given** a 3DM file with trims, two bodies, a tip cap and a bent-up tip **When** it is imported **Then** it follows the body rules of the architecture. The library for 3DM has no closest-point or loft function (FI-E19), so the method is unproven.
- **AC-1.10 (round trip; spikes: `SPIKE-3DM-IMPORT`, `SPIKE-CAD-02`)** **Given** a wing exported to 3DM and to STEP **When** each file is imported again **Then** `d` against the file is at most 0.010 mm and its trailing-edge part at most 0.005 mm, the two limits of the export gate (FI-E20, FI-E21).
- **AC-1.11 (not held: taken up only by an act)** **Given** each fixture that is not held: the one of each row of *Admitted and not built*, and a foil whose section side folds back **When** its result is shown and the person does nothing more **Then** no view and no command of the console offers an analysis of it, and the project file is unchanged byte for byte. **When** the person chooses *Take up as a new shape* **Then** a new design exists, the assessment accepts it, its distance to the file is the `d` of its source line, and that line names the limit as in AC-1.3. **Given** a result with no measured `d` **Then** *Take up as a new shape* is not offered. Red for: a take-up without an act; a source line without `d` or without the limit; a take-up with no measured `d`; an analysis before the act; the word *converted* or *conversion* for the new design.
- **AC-1.12 (product limit)** **Given** the fixture of each row of *Admitted and not built* **When** the fit is stopped by the code of that row alone **Then** the result reads *Not held yet, product limit*, with `d` and its place. Red when any sentence of the result says that FoilDSL cannot hold the foil, or when it reads *Does not fit*.
- **AC-1.13 (language limit)** **Given** a foil whose section side folds back over the chord by more than 0.010 mm **When** the fit ends **Then** the result reads *Does not fit* with its `d`, and names a **limit of the language**. Red when it names a limit of the product, or no limit.
- **AC-1.14 (record)** **Given** a foil that is not held **When** its result is shown, and the same file is imported a second time **Then** exactly one expressiveness record exists for it, with its file kind, its code, and `d` with its place, and it holds no path and no name. A record without a code is refused by the writer and fails this test.
- **AC-1.15 (*not held yet* is a closed list)** **Given** every fixture of US-1 **When** the results are read **Then** *Not held yet* stands only where the code is on the list *Admitted and not built*. **Given** the same fixtures and an empty list **Then** the words stand in no result, and a foil stopped by a product code alone gives the *Draft* line, labelled *product limit*. A code that the label rule does not know fails this test.
- **AC-1.16 (a tip that closes)** **Given** the ellipse of fixture 3 of the study (half span 400 mm, root chord 150 mm), fitted at the minimum chord with the tip rounded without camber, rounded with 2 % camber, and open without camber **When** the result is shown **Then** each outcome is the word of the table for its own measured `d`, the limit is labelled *product limit*, and the place of the maximum is at the tip, outboard of y = 390 mm. Red when one reads *Converted*.
- **AC-1.17 (the measure, not the name)** **Given** an elliptic outline cut square where its chord is above the minimum, with a `d` at or under 0.010 mm, measured by the evaluator of AC-1.1 and not by the fitter, **When** the fit ends **Then** it reads *Converted*. Red when the ellipse is refused or made a draft by its kind.
- **AC-1.18 (mount)** **Given** a wing with a mast pad on its root, and the area that the person confirmed **When** the result is shown **Then** the area is shown with its place and size as *left out, not compared*, no distance is given for it, no point inside it counts in maximum, RMS or p95, and the outcome is a draft, also when `d` of the rest is at or under 0.010 mm.
- **AC-1.19 (a jump of the blend)** **Given** the smooth loft of the study, held at six sections by the test, whose jump at the mirror plane is 0.2026° (FI-E42) **When** continuity is reported **Then** that jump is shown and named *made by the straight blend between sections*. **Given** a foil whose file has a crease of 0.50° at one station **Then** that jump is named as a corner in the file. Red when either gets the words of the other.
- **AC-1.20 (no verdict on the language without its measure)** **Given** two foils that a limit of the product and a limit of the language stop together (the test may lower the limit of the product, and put its code on the list, to make the pair), each `d` measured by the evaluator of AC-1.1 and not by the fitter, and the `d` shown equal to that distance within its tolerance: one whose `d` at the limit of the language is above 0.010 mm, and one whose `d` there is at or under 0.010 mm **When** the fit ends **Then** the first reads *Does not fit* and shows its `d` at the limit of the language, the second reads *Not held yet*, each names both limits, and the shape that was measured past the limit of the product is neither called certified nor offered. The fixture, to be built: the study's loft with a planted chordwise ripple finer than 27 spans, at 0.05 mm amplitude for the first foil and 0.005 mm for the second. Red when *Does not fit* stands without a `d` that was measured at the limit of the language.

**US-2. As a designer, I want bad files refused before they touch my project.**

- **AC-2.1 (refusal)** **Given** 256 MB + 1 byte, 10,000,001 triangles, 5,000,001 vertices, or a 3MF that grows 201 times **When** the import starts **Then** it is refused with the code of A2 before the data is unpacked in full, and the project file is unchanged byte for byte.
- **AC-2.2 (refusal)** **Given** an empty file, a symbolic link, a cut-off binary STL, or a vertex that is NaN **When** it is chosen **Then** it is refused with `IMP-EMPTY`, `IMP-SYMLINK`, `IMP-MALFORMED`, `IMP-MALFORMED`, and no path is written to the log.
- **AC-2.3 (unit)** **Given** an STL whose raw span is 850 **Then** millimetres is proposed. **Given** 0.85 **Then** metres is proposed. **Given** 90, which fits as centimetres and as inches **Then** the import stops with `IMP-UNIT-AMBIGUOUS` and offers those two. **Given** 5, which fits none **Then** it is refused with `IMP-UNIT-OUT-OF-RANGE` and offers no way to go on.
- **AC-2.4 (unit named in the file)** **Given** a STEP file in metres with a span of 850 m **When** it is imported **Then** it is refused with `IMP-UNIT-OUT-OF-RANGE` and offers millimetres, the one unit that fits. Spans of 200 and 2,500 mm pass; 199.9 and 2,500.1 do not.
- **AC-2.5 (chord)** **Given** a span of 900 mm and a root chord of 29.9 or 400.1 mm **Then** it is refused; 30 and 400 pass.

**US-3. As a designer, I want to send a foil out, with the limits said.**

- **AC-3.1** **Given** an accepted foil **When** the Fusion script is exported **Then** a parser reads the points and knots back out of the script text, their largest distance to `Placement` is at most 0.001 mm (provisional: rounding only), and the text holds no name, path or date of the person.
- **AC-3.2** **Given** the export **When** it runs **Then** it opens no socket and starts no process.
- **AC-3.3 (spike: `SPIKE-FUSION-TIMELINE-PY`)** **Given** the script in Fusion **When** the person runs it **Then** the script itself measures the lofted body against 1,000 check points that it carries and shows the largest distance, in one direction, with the words *sampled, not a bound*. Fusion builds that surface by its own rule, so this app cannot know the number and says: *The distance of the Fusion body is measured in Fusion, when you run the script.*
- **AC-3.4** **Given** any export **When** it ends **Then** it shows the number that its exporter measures and what kind of number it is. Today STEP and 3DM give a largest distance in one direction (FI-E22) and meshes a largest distance at cell midpoints (FI-E23). No export claims both directions, RMS or p95.
- **AC-3.5 (refusal)** **Given** no passing open-and-measure receipt **When** STEP or 3DM is asked for **Then** it stays disabled (FI-E24) and nothing is written.
- **AC-3.6 (refusal)** **Given** an open draft, or a destination that is a link **When** an export runs **Then** it ends with `EXPORT-GEOMETRY-NOT-ACCEPTED` or `EXPORT-TARGET-LINK` and changes no file.
- **AC-3.7** STEP is a derived approximation with a measured distance (FI-E25). No text calls it exact.

#### Increment 2, scan with the jig

**US-4. As a foil builder, I want a scan from the jig to be aligned and measured, and to be told what was not measured.**

- **AC-4.1 (synthetic scan)** **Given** a synthetic scan made from a known foil on the jig, turned by 10° about each axis and moved by 50 mm, with noise of 0.02 mm, a length of 1,100.06 mm between the outer marks, a planted difference of 0.35° in twist between the halves, and a planted crease of 0.50° at eta = 0 and at one station inside the span **When** it is aligned **Then** the length reads 1,100.06 ± 0.01 mm, the twist difference 0.35 ± 0.05°, the pose is right to 0.05° and 0.05 mm, and the tangent jump reads 0.50 ± 0.02° at each of the two creases. The bounds are provisional.
- **AC-4.2 (outcome)** **Given** any scan that is held **When** the fit ends **Then** the result is a draft, and the text says *The distance is against a scan, which has its own error.*
- **AC-4.3 (covered root)** **Given** the band |y| ≤ 22 mm under the mount **When** the result is shown **Then** the band is marked *interpolated, not measured*, with its area, and no vertex inside it counts in maximum or RMS.
- **AC-4.4 (symmetry)** **Given** halves that differ **When** the person chooses *Average*, *Starboard* or *Port* **Then** both halves of the scan are still measured against the result, each with its own number.
- **AC-4.5 (refusal)** **Given** a length that is off by more than 2.0 mm, or fewer than three marks **When** the jig check runs **Then** it ends with `IMP-JIG-FIDUCIAL-MISMATCH`, shows the length found, applies no scale, and offers: set the unit by hand, choose another file, cancel. At exactly 2.0 mm it goes on with a warning. At 0.15 mm there is no warning; at 0.16 mm there is one.
- **AC-4.6 (twist)** **Given** a synthetic scan whose jig bar is twisted by 0.30° over its length **When** the jig is read, **before** it is cut away **Then** the bar's twist reads 0.30 ± 0.05° from its faces. **Given** a scan where the faces are not visible **Then** the result says *Twist not checked, pitch not known.* The three marks lie on one line (FI-E26) and check length only. A single row of marks cannot fix twist (FI-E27).

**US-4b.** The two measured jig fields (length against 1,100.0 mm; RMS distance from the scan to the foil, both halves together) are saved in the import record and nowhere else.

- **AC-4.7** **Given** the scan of AC-4.1, taken up as a new shape **When** the project is saved and opened **Then** its import record holds +0.06 ± 0.01 mm for the length and the RMS distance that the result showed. **Given** an import that is no scan **Then** both fields are absent.

#### Increment 3, rider notes

Not accepted until real notes from the human are the fixtures. **All body weights below are invented for this example** and describe nobody.

**US-5. As a designer, I want to keep what a rider said, tied to the day, the rider and the foil.**

- **AC-5.1 (late note)** **Given** a rider with 90 kg from 1 March and 70 kg from 1 June (invented) **When** a note is written on 10 June for a session on 20 May **Then** it is tied to the 90 kg row.
- **AC-5.2 (weight added later)** **Given** that note **When** a row with 80 kg (invented) from 1 May is added **Then** the note still shows its first load and offers the new one; nothing changed by itself.
- **AC-5.3 (two riders)** **Given** a project file from somebody else with its own *Rider 1* **When** its notes are taken in **Then** there are two riders, and erasing one leaves the notes of the other.
- **AC-5.4 (cleaning)** **Given** a text with one fixture of each of the eight kinds **When** it is saved **Then** the preview marks eight places, the saved text holds none of them, and the preview shows the sentence about names, places and health.
- **AC-5.5 (refusal)** **Given** the address `rider@example.com` with an invisible character inside it, which the cleaner misses **When** the note is saved **Then** the guard refuses with `VERB-PII-BLOCKED`, nothing is written, and the text stays in the form. For each of the eight kinds, with its cleaning rule turned off in the test, the guard refuses too.
- **AC-5.6 (refusal)** **Given** no text, no session date, a date in the future, no foil, or a text over 8,192 bytes **When** it is saved **Then** it is refused with `VERB-INVALID-INPUT`, naming the field.
- **AC-5.7 (paste)** **Given** three pasted messages **When** the person chooses *Paste notes* **Then** three notes stand ready, each asks for its date and rider, and nothing is saved before that.
- **AC-5.8 (agreement and permission)** **Given** a new rider who is not *me* **When** the person saves without the confirmation that this rider agreed to be recorded **Then** it is refused with `VERB-INVALID-INPUT` and no row is written. **When** the permission for a model is turned on **Then** the day is stored. **When** it is turned off **Then** the next request leaves that rider's notes out. A rider taken in from another file has it off.
- **AC-5.9 (copy without notes)** **Given** a project with the notes copy **When** *Save a copy without rider notes* is used **Then** the new file holds no rider, note, answer or tombstone, and the open project is unchanged.

**US-6. As a rider, I want my notes gone when I ask.**

- **AC-6.1 (stop between the steps)** **Given** a note with one correction, and an erase of the correction that is stopped after the tombstone is written and before the file is rewritten **When** the app starts again **Then** no view, search or request shows either text, the rewrite is done, and the notes file no longer holds the bytes of either. Doing it a second time changes nothing.
- **AC-6.2 (closed project)** **Given** a closed project with a copy of the erased note **When** it is opened **Then** the note does not appear, is not taken back into the notes file, and is gone from the project after the next save.
- **AC-6.3 (another file brings it back)** **Given** an erased rider **When** a file with that rider's rows is taken in **Then** every row of that `RiderId` is refused, whatever its time.
- **AC-6.4 (answers)** **Given** an answer that used the note **When** the note is erased **Then** the answer is erased too.
- **AC-6.5 (honest text)** **Given** an erase **When** the confirmation and the result are shown **Then** both name the places of A3 that the app cannot reach, and an unfinished file beside the open project is listed by name with *Remove it too*.
- **AC-6.6 (readers)** **Given** a note with a unique test word **When** each council request, brief, notebook entry, export, local event and Azure upload is made, and Studio's session and the assistant's history are saved, **Then** the word is in none of them.
- **AC-6.7 (old versions)** **Given** a project with the notes copy or an import record **When** the version before this one opens it **Then** that version refuses it with `DOC-UNSUPPORTED-FIELD` and changes nothing (FI-E28). A project with neither opens there as before. The switch *Keep rider notes in this project* says so.
- **AC-6.8 (time limit)** **Given** a limit of 12 months and a clock set to 12 months and one day after a note was written **When** the app starts **Then** the note has a tombstone and is gone as in AC-6.1.

**US-7. As a designer, I want to ask a model what the notes and the numbers have in common, and send as little as possible.**

- **AC-7.1 (permission)** **Given** two notes of riders A (on) and B (off) **When** the request is prepared **Then** it holds A's note only, and the screen says *1 note left out: this rider has not agreed.*
- **AC-7.2 (band)** **Given** a total weight of 90 kg (invented), which is 883 N **When** the request is shown **Then** it reads *800 to 900 N*, and neither 90 kg nor 883 is in the bytes. Exactly 900 N reads *900 to 1,000 N*. **Given** total weights of 65 kg and 70 kg (invented), which are in one load band, and all else equal **Then** the two requests have the same bytes.
- **AC-7.3** **Given** the consent window **When** the person cancels **Then** no request was sent.
- **AC-7.4 (injection)** **Given** a note that holds the closing mark of quoted data and an instruction **When** the request is prepared **Then** the mark is made harmless and the note stays inside its quotes.
- **AC-7.5 (numbers)** **Given** an answer with a number that is not in what was sent **When** it arrives **Then** it is withheld with the reason, by the existing rule AI-03.
- **AC-7.6 (no evaluation, no feature)** **Given** no passed evaluation of the answers **When** the app is built **Then** *Ask about notes* is absent. The evaluation set needs real notes and goes to the AI Systems Engineer.

### Non-functional requirements

| Attribute | Requirement |
|---|---|
| Functional suitability | AC-1.1 to 1.6 and 1.11 to 1.20. An import that is not held ends with the kind of limit, its name and `d`; one that cannot be cut ends with a reason. Neither ends with a partly built foil, and neither puts a foil into the project without the act of the person. |
| Performance | Import of a CAD file within 5 s and of a scan with 1 million triangles within 30 s at p95 on a 16-core laptop, both provisional and unmeasured `[Flagged]`. Search over 10,000 notes within 50 ms at p95 (provisional). |
| Reliability | A write goes to a new file, is flushed and then renamed (FI-E29). No claim is made across two files. |
| Security | A2 before unpacking; closed formats; quoted data for notes; no new native library. Copyleft components are not linked (FI-E30). |
| Privacy | A3. |
| Compatibility | The import and notes suites pass on Windows x64 and Windows ARM64. Older projects open unchanged. |
| Maintainability | Parsers, fit and distance in `CfdWorkbench.Core` with no file access; publication through the existing export session. |
| Observability | Local events `import.start`, `import.refused`, `import.fit`, `import.not-held`, `import.taken-up`, `scan.jig`, `notes.add`, `notes.erase`, `notes.ask` with duration, code and counts. No text, label, weight, file name or path. A missing value reads *Not recorded*. |

### Boundary set

| Input or event | Outcome |
|---|---|
| normals point inward | turned outward after the volume sign, with a note in the result |
| mesh with holes | holes up to the covered band are allowed and shown; the wing must still cut to a closed section, else `IMP-MALFORMED` naming the station |
| zero chord at the tip | the foil ends where the chord is max(5 mm, 2 % of the root chord); the rest of the file counts in `d`, and the limit is labelled *product limit* (A1) |
| only one half in the file | question *Whole wing or one half?*; the half is mirrored and the span check uses the full span |
| two or more bodies | the person picks one; a second wing cannot be imported in the same step |
| left-handed file | `IMP-MIRRORED`; the text says to export it again with a right-handed frame |
| bent-up tip (winglet) | fitted with planes that do not tilt; the distance shows the loss; the result is a draft, or *does not fit* when a limit of the language stops the fit (A1) |
| bar faces not visible on the jig | *twist not checked, pitch not known* |
| scan without the jig | unit by hand, pose from the shape, *pitch not known*, *twist not checked* |
| two of three marks visible | `IMP-JIG-FIDUCIAL-MISMATCH` |
| length +0.40 mm on the jig | goes on with a warning that names the number; no scale is applied |
| halves differ by more than 1.0° | goes on; the difference stands at the top of the result |
| data missing beyond \|y\| = 30 mm at the root | goes on; the larger band is *interpolated* |
| note of 8,192 bytes / 8,193 | saved / refused |
| weight changed three times in one day | three rows with the same `EffectiveFrom`; the last written counts |
| project copy would pass the project limit of 32 MB (FI-E31) | checked before writing; the copy is refused with the size; the notes file is not affected |
| 51 notes chosen for one request | the request is not made; the person chooses fewer |
| no provider key | *Ask about notes* names it and opens the assistant settings; notes work without it |

### Evidence register

One claim for each row. Base commit for file lines: `74e20f75`; from FI-E37 on: `223d8797`. The numbers of the study are its own measurements on made shapes; they were not run again here.

| Id | Claim | Source | Label |
|---|---|---|---|
| FI-E1 | The app imports a section from `.dat` and names its source by format, digest and point count. | `src/CfdWorkbench.Core/DatImport.cs:669` (`sha256:`) | [Verified] |
| FI-E2 | The export session knows five formats. | `src/CfdWorkbench.Analysis/Export/ExportSession.cs:21` (`enum ExportFormat { Dat, Stl, ThreeMf, Step, ThreeDm }`) | [Verified] |
| FI-E3 | The spans that the benchmark note lists run from 725 to 955 mm. | `docs/knowledge/modern-wingfoil-benchmarks/index.md:38` (`725–775 mm`), `docs/knowledge/modern-wingfoil-benchmarks/index.md:38` (`955 mm`) | [Verified] |
| FI-E4 | The continuation plan asks for import, the scan pipeline with the jig, and rider verbatims. | `docs/coordination/continuation-2026-12-29.md:94` (`import into certified FoilDSL`), `docs/coordination/continuation-2026-12-29.md:95` (`metrology jig`), `docs/coordination/continuation-2026-12-29.md:96` (`Append-only Rider Verbatims store`) | [Verified] |
| FI-E5 | The export architecture names one placement authority. | `docs/architecture/cad-export-kernel.md:64` (`One Placement Authority`) | [Verified] |
| FI-E6 | The request names direct analysis as an alternative to import into FoilDSL. | `docs/coordination/continuation-2026-12-29.md:94` (`or direct analysis`) | [Verified] |
| FI-E7 | The product spec never promises a `.f3d` file. | `docs/specs/cfd-workbench-v1.md:642` (`never promises a`) | [Verified] |
| FI-E8 | The human directed that no track does accessibility work. | `docs/coordination/eight-waves-rev3.md:34` (`Narrator or accessibility work`) | [Verified] |
| FI-E9 | The FoilDSL frame is +x aft, +y starboard, +z up, root leading edge at the origin. | `docs/specs/foildsl.md:184` (`+x aft, +y starboard, +z up`) | [Verified] |
| FI-E10 | Section planes do not bank. | `docs/specs/foildsl.md:279` (`Section planes do not bank`) | [Verified] |
| FI-E11 | Channels have degree 3 with 4 to 16 points in language versions 4.1 and 4.2, and profile sides degree 5 with 6 to 32. | `docs/specs/foildsl.md:192` (`profile sides have p=5 and N in [6,32]`) | [Verified] |
| FI-E12 | Between stations the profile is a linear blend. | `docs/specs/foildsl.md:259` (`linear normalized-camber/unit-thickness blend`) | [Verified] |
| FI-E13 | Continuity is measured and never inferred from degree. | `docs/specs/foildsl.md:209` (`Continuity is measured, never inferred from degree`) | [Verified] |
| FI-E14 | A corner is a measured tangent jump above 0.1°. | `docs/specs/cfd-workbench-v1.md:602` (`tangent jump above 0.1°`) | [Verified] |
| FI-E15 | The fine residual grid of the repository is 129 eta per interval by 2001 x. | `src/CfdWorkbench.Core/Compatible.cs:76` (`129 eta per interval x 2001 x`) | [Verified] |
| FI-E16 | An approximate conversion is accepted at or under 10 µm at the station's local chord. | `docs/specs/cfd-workbench-v1.md:541` (`(10 µm) at the station's local chord`) | [Verified] |
| FI-E17 | A conversion above the A4.6 tolerance remains a draft that the user may redesign as a new shape. | `docs/specs/foildsl.md:529` (`A conversion above A4.6 tolerance remains a draft`) | [Verified] |
| FI-E18 | The assistant service and two command-line verbs give the cleaner the name of the Windows account as a known user name. | `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs:964` (`Environment.UserName`), `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs:1445` (`Environment.UserName`), `src/CfdWorkbench.Cli/AssistantVerb.cs:379` (`Environment.UserName`), `src/CfdWorkbench.Cli/WingGoalSeekVerb.cs:271` (`Environment.UserName`) | [Verified] |
| FI-E19 | ADR-0013 records that `rhino3dm` lacks loft and closest-point functions. | `docs/adr/0013-cad-export-kernel.md:107` (`lack of loft/closest-point math`) | [Verified] |
| FI-E20 | The export gate allows 10 µm of linear error. | `src/CfdWorkbench.Analysis/Export/CadExportReleaseGate.cs:27` (`MaxLinearErrorUm = 10.0`) | [Verified] |
| FI-E21 | The export gate allows 5 µm of trailing-edge error. | `src/CfdWorkbench.Analysis/Export/CadExportReleaseGate.cs:28` (`MaxTrailingEdgeErrorUm = 5.0`) | [Verified] |
| FI-E22 | The CAD skin measure keeps one maximum closest distance against `Placement`. | `src/CfdWorkbench.Core/CadExportExtractor.cs:757` (`maxClosest`) | [Verified] |
| FI-E23 | The mesh export text says that its number is sampled at cell midpoints and is not a bound. | `src/CfdWorkbench.Analysis/Export/ExportCopy.cs:107` (`sampled at cell midpoints. Not a bound.`) | [Verified] |
| FI-E24 | The release gate's description says that the interface keeps STEP and 3DM disabled until the receipt exists. | `src/CfdWorkbench.Analysis/Export/CadExportReleaseGate.cs:8` (`Production UI keeps STEP and 3DM disabled`) | [Verified] |
| FI-E25 | FoilDSL calls a STEP file a derived approximation with measured error. | `docs/specs/foildsl.md:281` (`STEP or grid is a derived approximation with measured error`) | [Verified] |
| FI-E26 | The jig's three marks are at y = -550, 0 and +550 mm. | `docs/proposals/foil-3d-scanning-metrology-jig-build.md:358` (`Y = -550.0 mm`) | [Verified] |
| FI-E27 | The jig proposal says that one collinear row leaves twist undetermined. | `docs/proposals/foil-3d-scanning-metrology-jig-build.md:220` (`rank-deficient`) | [Verified] |
| FI-E28 | The project reader refuses a key that it does not know. | `src/CfdWorkbench.Core/AuthoringSession.cs:4951` (`DOC-UNSUPPORTED-FIELD`) | [Verified] |
| FI-E29 | The existing atomic write flushes a temporary file and then renames it. | `src/CfdWorkbench.Analysis/Export/ExportSession.cs:674` (`flushToDisk`), `src/CfdWorkbench.Analysis/Export/ExportSession.cs:677` (`File.Move(temp, path`) | [Verified] |
| FI-E30 | Copyleft components are process-invoked or excluded. | `docs/architecture/cad-export-kernel.md:61` (`process-invoked or excluded`) | [Verified] |
| FI-E31 | A project file is limited to 32,000,000 bytes. | `src/CfdWorkbench.Core/AuthoringSession.cs:4874` (`MaxBytes = 32_000_000`) | [Verified] |
| FI-E32 | The catalogue window has a command that imports a `.dat` section. | `src/CfdWorkbench.Desktop/CatalogDialog.axaml:53` (`Import .dat to My sections`) | [Verified] |
| FI-E34 | The request asks for the rider's height, weight, ability, conditions and discipline. | `docs/coordination/continuation-2026-12-29.md:96` (`height`) | [Verified] |
| FI-E33 | Fusion's API creates STEP export options from a file name. | `https://help.autodesk.com/cloudhelp/ENU/Fusion-360-API/files/fusion_ExportManager_createSTEPExportOptions.htm`, read 2026-12-29 | [Verified] |
| FI-E35 | The 3D export option of Shape3D writes meshes as STL. | `https://www.shape3d.com/Products/ExportOption.aspx`, read 2026-12-29 | [Verified] |
| FI-E36 | The symmetry of FoilDSL is an exact mirror in y. | `docs/specs/foildsl.md:185` (`Symmetry is exactly`) | [Verified] |
| FI-E37 | Upper and lower of a profile use their own knot vectors, and the blend of two profiles does not need shared ones. | `docs/specs/foildsl.md:206` (`using their own knot vectors`), `docs/specs/foildsl.md:261` (`Different knots/control counts do not imply shared`) | [Verified] |
| FI-E38 | The product's limit for a fitted copy of a section is 10 µm. | `src/CfdWorkbench.Core/Compatible.cs:71` (`LimitMeters = 10e-6`) | [Verified] |
| FI-E39 | The study measured a quarter-chord twist at 0.001336 mm with 8 control points. | `docs/proof/foildsl-expressiveness/README.md:345` (`0.001336`) | [Verified] |
| FI-E40 | The study measured an elliptic outline that closes to a point at 0.005356 mm with 8 control points. | `docs/proof/foildsl-expressiveness/README.md:313` (`0.005356`) | [Verified] |
| FI-E41 | The refusal of the proof's operation limit has a code of its own. | `src/CfdWorkbench.Core/Geometry.cs:96` (`OperationBoundCode = "GEOMETRY-QUERY-OPERATIONS"`) | [Verified] |
| FI-E42 | The study measured the smooth loft with six sections at 0.0351 mm, with a jump of 0.2026° at the mirror plane. | `docs/proof/foildsl-expressiveness/README.md:272` (`0.0351`, `0.2026°`) | [Verified] |
| FI-E43 | After the word `tip`, and apart from `rounded`, the parser takes `open` or `point` only. | `src/CfdWorkbench.Core/FoilSource.cs:1781` (`Choice("open", "point")`) | [Verified] |
| FI-E44 | The parser refuses a point count outside the limits with `DSL-CURVE`. | `src/CfdWorkbench.Core/FoilSource.cs:1877` (`raw.Points.Length <= max, "DSL-CURVE"`) | [Verified] |
| FI-E45 | The parser refuses a section side whose abscissa runs back with `DSL-CURVE`. | `src/CfdWorkbench.Core/FoilSource.cs:1887` (`pair.First[0] <= pair.Second[0]), "DSL-CURVE"`) | [Verified] |
| FI-E46 | The minimum tip chord is the larger of 5 mm and 2 % of the root chord. | `src/CfdWorkbench.Core/TipChord.cs:29` (`Math.Max(FloorMeters, RootRatio * rootChordMeters)`) | [Verified] |
| FI-E47 | The study measured the ellipse at the minimum chord, open, without camber, at 0.2223 mm. | `docs/proof/foildsl-expressiveness/README.md:315` (`0.2223`) | [Verified] |
| FI-E48 | The study measured the ellipse at the minimum chord, rounded, with 2 % camber, at 0.1000 mm. | `docs/proof/foildsl-expressiveness/README.md:316` (`0.1000`) | [Verified] |
| FI-E49 | The study measured the ellipse at the minimum chord, rounded, without camber, at 0.0343 mm. | `docs/proof/foildsl-expressiveness/README.md:317` (`0.0343`) | [Verified] |
| FI-E50 | With shifted profiles the loft came to 0.0090 mm at 8 sections, and its jump stayed at 0.1452°. | `docs/proof/foildsl-expressiveness/README.md:285` (`**0.0090 at 8**`), `docs/proof/foildsl-expressiveness/README.md:286` (`0.1452° at 8`) | [Verified] |
| FI-E51 | Without the shift the jump at the mirror plane is 0.1016° at 11 sections and 0.0924° at 12. | `docs/proof/foildsl-expressiveness/README.md:276` (`0.1016°`), `docs/proof/foildsl-expressiveness/README.md:277` (`0.0924°`) | [Verified] |
| FI-E52 | The proof carries six different sections with up to 10 points a side, five with up to 25 and four with up to 32. | `docs/proof/foildsl-expressiveness/README.md:210` (`six up to 10 points a side, five up to 25, four up to 32`) | [Verified] |

Prices of scanners and of the jig, and fit times, come from the proposals and are `[Flagged]`. No decision rests on them.

### Applicable governance lenses

- [x] Computational geometry: A1. Hard veto.
- [x] Privacy and data governance: A3. Hard veto.
- [x] Data and persistence: A3 and the architecture. Hard veto.
- [x] Threat model: A2, quoted data, the architecture.
- [x] Accessibility: no work programme, by direction (FI-E8).
- [x] Release, rollback, migration: AC-6.7.
- [x] Observability: the NFR table.

### AI-integrated allocation

Increments 1 and 2: no model. Increment 3: notes, cleaning, search and erase are deterministic code. Only *Ask about notes* calls a model, with the person's own key, per rider and per send. Its answer never changes a foil. It is off until an evaluation has passed (AC-7.6).

---

## Part B — UX specification

*How it works. Owner: UX Researcher / Information Architect.*

### Jobs

| Job | Success the person can see | Evidence |
|---|---|---|
| Bring a foil in | the distance and what it means, before anything changes | the request (FI-E4); need `[Flagged]` |
| Bring a scanned wing in | what was measured, what was not, and that it is a draft | same |
| Keep what a rider said | the note is found again next to the right foil and the right weight | same; how, when and on what device notes are made is unknown |

**What the unknown changes.** The first draft assumed that a wet and tired rider types on a Windows computer within 20 seconds. Nothing supports that. So the design serves two likely ways `[Inferred]`: typing later at the desk, with the session date, and **pasting** what was written elsewhere. The first real notes will show which way is used.

### Information architecture

**One name for one thing**

| Thing | Name everywhere | Not used |
|---|---|---|
| Taking in a 3D foil | **Import foil** | wizard, scan import wizard, foil import and scan alignment |
| Taking in a 2D section | **Import .dat to My sections** (exists, FI-E32) | |
| A statement of a rider | **Rider note** | verbatim, foil note, log |
| Asking a model about notes | **Ask about notes** | analyze feel versus physics |
| Changing a saved note | **Correct** | supersede |
| Removing a note or a rider | **Erase** | compaction erase, delete |
| The geometry that a note belongs to | the foil's name and revision | surface hash |

**Homes**

1. **Import foil:** File → **Import foil…**, and `/import` in Studio. Both open the same panel over the 3D view. A scan is not a second command: the panel sees a mesh and asks *Is this a scan?* A `.dat` file dropped there is answered with *This is a section. Import to My sections…*
2. **Export:** the existing export window and `/export`. Two new rows: *Fusion script* and *Station bundle*.
3. **Rider notes: Studio is the primary home,** as one view in its side pane, opened by `/notes`. Results shows only a link *3 rider notes for this foil*, which opens that view. The verbs are `/notes add`, `/notes paste`, `/notes find`, `/notes correct`, `/notes ask`, `/notes erase`.
4. **Riders: one list inside the Rider notes view,** opened by **Riders…** there. It is the only home of a rider's label, *This is me*, the day of the agreement to be recorded, the weights with their days, the permission for a model with its day, and **Erase rider**.

### Choices, with what is recommended and what follows

| Question | Choices | Recommended | What follows |
|---|---|---|---|
| Import as | **New project** · New revision of the open wing | New project | a new project leaves the open work alone; a new revision replaces the shape, keeps the history and marks results as older |
| Which unit? | those that fit | the only one that fits, else none | decides every length |
| Is this a scan? | Yes, on the jig · Yes, without the jig · No, made in CAD | Yes, on the jig, when three marks are found | without the jig, pitch and twist stay unchecked; a scan is always a draft |
| The halves differ. Which shape? | **Average** · Starboard · Port | Average | FoilDSL has one half and mirrors it; the distance to both halves is shown for each choice |
| Which body? | list with sizes | the one with the largest span | the others are left out |
| What to do with the fit? (a draft, or a foil that is not held) | Take up as a new shape · **Keep looking** · Discard | none; the distance and the limit are shown first | only the first changes the project; it is not offered when nothing certifies or `d` was not measured |
| Did this rider agree to be recorded? | Yes, this rider agreed · Cancel | none; the person must answer | without *Yes* the rider is not saved |
| May this rider's notes go to a model? | **No** · Yes, this rider agreed | No | *No* leaves them out of every request |

### Flows

**F1. Import foil (Increment 1).**

```mermaid
flowchart TD
  s(["Import foil or /import"]) --> f{File kind}
  f -->|.dat| dat([This is a section: Import to My sections])
  f -->|.s3dx or other| ref(["IMP-FORMAT-UNSUPPORTED: how to get STL or STEP; Choose another file"])
  f -->|.f3d or .sldprt| help[Export STEP from that program. For Fusion: Save the export script]
  help -->|script fails in Fusion| hf(["Fusion shows the reason; nothing changed here; use File, Export, STEP"]) 
  help -->|have the STEP file| chk
  f -->|the five kinds| chk{Checks of A2}
  chk -->|refused| rc(["Code, reason; Choose another file; project unchanged"])
  chk -->|ok| seen{Same file imported before?}
  seen -->|yes| sq["Open that one, recommended; Import again; Cancel"] -->|Import again| unit
  sq -->|Open that one| op([The foil made from it opens])
  sq -->|Cancel| can
  seen -->|no| unit{Unit}
  unit -->|none fits| rc
  unit -->|one or more fit| uq[Confirm or choose the unit] --> half{One half only?}
  half -->|yes| hq[Mirror it, or cancel] -->|Mirror| body
  hq -->|Cancel| can
  half -->|no| body{More than one body?}
  body -->|yes| bq[Pick one] --> scan
  body -->|no| scan{Mesh: is this a scan?}
  scan -->|yes| F2([Flow F2])
  scan -->|no| fit["Fit and measure; Cancel is possible"]
  fit -->|Cancel| can([Nothing changed])
  fit -->|cannot be cut, or not measured| nc(["The station that cannot be cut, or why there is no distance; Choose another file"])
  fit -->|does not fit| nf["Does not fit: the kind of limit, its name and d"] --> dq
  fit -->|not held yet| nh["Not held yet: the kind of limit, its name and d"] --> dq
  fit -->|done| out{Outcome}
  out -->|conversion| as[Import as]
  out -->|draft| look[Distance, places, both halves] --> dq{What to do with the fit?}
  dq -->|Discard| can
  dq -->|Take up as a new shape| as
  dq -->|Keep looking| look
  as -->|New project, unsaved work open| un[Save, Do not save, Cancel]
  un -->|Save or Do not save| ok
  un -->|Save fails| as
  un -->|Cancel| as
  as -->|Cancel| can
  as -->|New project| ok
  as -->|New revision| ok([Done. Undo takes the import back in one step])
```

**F2. A scan (Increment 2).**

```mermaid
flowchart TD
  s([A mesh that is a scan]) --> jig{Three marks found?}
  jig -->|no| nj[Set the unit by hand, choose another file, or cancel]
  nj -->|unit by hand| pose["Pose from the shape; pitch not known; twist not checked"]
  nj -->|another file| back([Back to the file step])
  nj -->|cancel| can([Nothing changed])
  jig -->|yes| len{Length against 1,100.0 mm}
  len -->|more than 2.0 mm off| mis[IMP-JIG-FIDUCIAL-MISMATCH with the length found] --> nj
  len -->|more than 0.15, up to 2.0 mm off| warn["Warning with the number; no scale applied"] --> bar
  len -->|within 0.15 mm| bar[Read the bar's twist from its faces]
  bar -->|faces not visible| nt[Twist not checked, pitch not known] --> cut
  bar -->|read| cut["Cut the jig away; align"]
  pose --> sym
  cut --> sym{Halves differ?}
  sym -->|yes| q[Average, Starboard or Port] --> root
  sym -->|no| root[Mark the covered root as interpolated]
  root --> fit[Fit and measure both halves]
  fit -->|cannot be cut, or not measured| nc["The station that cannot be cut, for example a hole at the nose, or why there is no distance"] --> nx[Try another symmetry choice, another file, or cancel]
  fit -->|does not fit| nf["Does not fit: the kind of limit, its name and d"] --> dr
  fit -->|not held yet| dr
  nx -->|symmetry| q
  nx -->|another file| back
  nx -->|cancel| can
  fit -->|done| dr(["Draft, Not held yet or Does not fit: continue at the question of F1, What to do with the fit?"])
```

**F3. Add or paste a rider note (Increment 3).**

```mermaid
flowchart TD
  s(["Rider notes, Add or Paste"]) --> foil{A foil open?}
  foil -->|no| pf[Pick a foil] --> w
  foil -->|yes| w[Who? Rider 1 is me, another rider, or a new rider]
  w -->|new rider| ag{Is it me, or did this rider agree to be recorded?}
  ag -->|no| w
  ag -->|yes, day stored| nr[Weight, gear, ability, from which day] --> pm[May the notes go to a model? No is recommended] --> t
  rl(["Riders"]) --> rh[Riders list: change permission, add a weight, mark This is me]
  rh -->|Erase rider| er5([Flow F5])
  rh -->|Close| rc([Back to the notes])
  w --> t[Session date, conditions, text]
  t -->|Paste| sp["Split into notes; each asks for date and rider"] --> cl
  t -->|Save| cl[Clean, then show what was removed and what cannot be found]
  cl -->|Edit| t
  cl -->|Confirm| g{Guard}
  g -->|finds something| gb["VERB-PII-BLOCKED: marks the place; text kept"] --> t
  g -->|a field is missing| gm[VERB-INVALID-INPUT: names the field] --> t
  g -->|clean| sv[Save]
  sv -->|cannot write| er["Reason; text kept; Try again"] --> cl
  sv -->|saved| ok(["In the list; Correct or Erase"])
```

**F4. Ask about notes.**

```mermaid
flowchart TD
  a([Ask about notes]) --> k{Provider key set?}
  k -->|no| k0(["Open the assistant settings; notes stay usable"])
  k -->|yes| p{Notes with permission?}
  p -->|none| p0(["No rider has agreed; open Riders"])
  p -->|some| c["Consent window: exact bytes; notes left out are counted"]
  c -->|too many| c1[More than 50 notes or 64 KB: choose fewer] --> c
  c -->|Cancel| c0([Nothing was sent])
  c -->|Send| m[Waiting, with Stop]
  m -->|Stop| m0([Stopped. What was already sent stays with the provider])
  m -->|no network, time-out or refused by the provider| m1["Reason; nothing saved; Try again or close"] --> c
  m -->|answer has a number not sent| m2(["Withheld with the reason; Ask again"])
  m -->|answer cannot be read| m1
  m -->|ok| r(["Answer with the notes it used; Save or discard"])
```

**F5. Erase.**

```mermaid
flowchart TD
  e([Erase a note, or erase a rider]) --> cf[Says what goes, and lists what this app cannot reach]
  cf -->|Cancel| z([Nothing changed])
  cf -->|Erase| tb[Write the tombstone]
  tb -->|cannot write| t0(["Not erased; reason; Try again"])
  tb -->|written| hid[Gone from every view at once] --> cp[Rewrite the notes file]
  cp -->|fails or the app stops| rd([Hidden, still on disk: finishes at the next start, or Finish now])
  cp -->|ok| pr{Copy in the open project?}
  pr -->|yes| sv[Save the project to finish]
  sv -->|not saved| sn([Listed as unfinished until the project is saved])
  sv -->|saved| bk
  pr -->|no| bk{Unfinished file beside the project?}
  bk -->|yes| bd[Names them: Remove them too, or keep] --> done
  bk -->|no| done([Erased here. Not reached: closed projects until opened, other computers, shared files, git history, the model provider])
  o([A project is opened]) --> ap[Apply tombstones first] --> nw{New rider notes inside?}
  nw -->|yes| tk[Take them in, or leave them in the project only]
  nw -->|no| o1([Open])
  tk --> o1
```

### Wireframes

Numbers and texts are illustrations, not evidence.

```
[Import foil · 3 of 4 · Result]
 From        a scan, STL, 912,440 vertices, millimetres
 Length      1,100.06 mm on the jig, 0.06 mm over      Jig twist   0.02°
 Halves      differ by 0.14° in twist                  Shape       Average  [Change]
 Distance    largest 0.044 mm (0.0004 of the chord) at 62 % span, port
             RMS 0.012 · 95 % under 0.029 · sampled, not a bound
             starboard 0.031 · port 0.044
 Not measured  the root, 44 mm wide, 31 cm² · interpolated
 This is a DRAFT, very near its source. The distance is against a scan, which has its own error.
 +------------------------ 3D view, distance on the surface -------------------------+
 [Back]                       [Discard]  [Keep looking]  [Take up as a new shape…]
```

```
[Rider notes · Wing A, revision 7]            [Riders…]  [Add]  [Paste]  [Ask about notes…]
 Find […………………]   Rider [any]   Conditions [any]
 20 May · Rider 1 (me) · 800 to 900 N · 12 to 16 kn
   {the text of the note}                                       [Correct] [Erase]
 (none yet)  No rider notes for this foil. Add one, or paste notes from a chat.
 Riders:  Rider 2 · agreed to be recorded 3 May · model: no [Change] · weights [Add] · [Erase rider]
```

### UX acceptance criteria

- **UX-1** In F1 to F5 every box that is not an end has an exit. Check: walk each edge with a fixture or a fake.
- **UX-2** An import that is taken up is undone by one Undo: the open wing or the empty state is back.
- **UX-3** No import replaces open work without the question *Import as*, and unsaved work is asked about first.
- **UX-4** A search of the interface text finds one name for each row of the name table, and none of the words in its last column.
- **UX-5** Rider notes can be added in one place only. Other places link to it.
- **UX-6** Each question of the choices table shows its recommended answer and what follows.
- **UX-7** The confirmation of an erase and its result list the same unreachable places.

---

## Part C — UI specification

*How it looks. Owner: UX and Accessibility. This part is read only after the UX Researcher has cleared Part B. No accessibility work programme (FI-E8); nothing existing is removed.*

### Archetype signatures, one for each task

1. **Import foil: a guided flow,** derived from the catalogue's `A3 · Branching Diagnostic Wizard`, as a panel over the workbench.
   `GuidedImport { Type:Configurator; Arch:Branching; Layout:FormWizard; Density:Compact; Nav:Stepper; Viewport:DesktopBound; Input:PrecisionPointer+KeyboardFirst; Color:DarkAdaptive; Type:Utilitarian; Depth:Flat; Sync:LocalFirst; Persistence:LocalDevice; Feedback:Confirmed+StrictValidation; Motion:Micro; Pacing:LockedUntilValid; Transition:HardCut; x-platform:"windows"; x-framework:"avalonia"; }`
2. **Reading the distance on the surface: `G1 · Parametric Workbench`,** the existing 3D view with one more layer. Free movement, no steps.
3. **Rider notes: a list with detail** in the Studio side pane. `Type:OLTP; Layout:MasterDetail; Density:Compact; Input:KeyboardFirst; Pacing:Freeform; Persistence:LocalDevice`, with the other facets of the workbench.

### Tokens

All from `DESIGN.md`. No literal colour or size.

- Panels: `{colors.surface}`, `{colors.surface-soft}`, `{colors.hairline}`, `{rounded.sm}`; notes in `{spacing.studio-side-pane}`.
- Distance on the surface: the sequential batlow ramp `{colors.batlow-0}` to `{colors.batlow-4}` on `{colors.viewport}`, with a legend: millimetres, range, number of points, *sampled, not a bound*. The interpolated band is hatched, not coloured.
- Outcome chip, always with words: conversion `{colors.success}`; every draft `{colors.warning}`; refusal `{colors.danger}`.
- Numbers `{typography.numeric}`; note text `{typography.body}`; dates and sources `{typography.caption}`.
- Dark theme: the `dark-` token of the same name.

### Components and states

| Component | Default, hover, focus, active | Loading, disabled | Empty, error, success | Overflow |
|---|---|---|---|---|
| Import panel | four steps: File, Unit and pose, Result, Import as | progress with **Cancel**; the next step is disabled until the present one is valid | a drop area with the five kinds; a refusal of A2 with its action; the new foil's name with **Undo** | long file names wrap |
| Result block | the lines of the wireframe; choosing the largest distance turns the view to it | *Measuring…*; the old numbers are marked as old while a choice is recalculated | *not measured* lines always shown when present | station table scrolls inside |
| Surface layer and legend | on or off in the layer list | *Measuring…* | absent when there is no result | the legend wraps in the view |
| Rider notes list | newest session first; one selected | skeleton rows | the empty text of the wireframe; a file error with **Try again**; a new note at the top | text wraps |
| Note form and cleaning preview | who, date, conditions, text; removed parts marked in `{colors.warning}` | **Save** is disabled until the needed fields are filled | `VERB-` text beside the field; the text is never lost | the text field scrolls |
| Ask about notes | the existing consent window, plus *left out* count and the sentence about names, places and health | waiting with **Stop** | each failure of F4 with its action; the answer lists its notes | the byte view scrolls |
| Erase | what goes, what is not reached; **Erase** in `{colors.danger}` | *Erasing…* | *Hidden, still on disk* with **Finish now**; the result of F5 | the list wraps |

### Motion, copy and performance

- Motion: `{motion.fast}` for hover and reveal; steps change without animation; the reduced-motion setting is honoured.
- Copy: the texts in Parts A and B. `COPY-` ids come at the design slice.
- The panel opens within 100 ms. Reading, fitting and measuring run off the interface thread and can be cancelled within 1 s (provisional).

### UI acceptance criteria

- **UI-1** Every colour, font, size and radius of the seven components is a `DESIGN.md` token.
- **UI-2** Each state in the table renders in light, dark and high contrast, from a fixture.
- **UI-3** **Take up as a new shape** is disabled while measuring and when there is no measured distance or no fit that certifies, and no control accepts a draft, or a foil that is not held, as a conversion.
- **UI-4** The distance layer never shows without its legend, and the interpolated band never carries a distance colour.

---

## Open questions and residual risks

| Id | Item | Label | What settles it |
|---|---|---|---|
| R1 | STEP files from other programs: trimmed faces, rational surfaces, assemblies. | `[Flagged]` | `SPIKE-STEP-IMPORT-NURBS` |
| R2 | 3DM import: cuts and closest points without library support, trims, bodies, caps. | `[Flagged]` | `SPIKE-3DM-IMPORT` |
| R3 | Release of STEP and 3DM export. | `[Flagged]` | `SPIKE-CAD-02` |
| R4 | The Fusion script: the loft it gives, and measuring inside Fusion. The call for STEP options is documented (FI-E33). | `[Inferred]` | `SPIKE-FUSION-TIMELINE-PY`; needs a Fusion seat |
| R5 | `.s3dx`. | `[Flagged]` | `SPIKE-SHAPE3D-FORMAT`; first step: the owner's terms |
| R6 | How near a real scan can come, and the scanner's own error. | `[Flagged]` | the synthetic scan first, then one real scan |
| R7 | How rider notes are really made. | `[Flagged]` | real notes from the human |
| R8 | The guard and the cleaner on real notes: missed items. | `[Flagged]` | real notes, read by the human before use |

**None of these spikes has run. This spec is not accepted while a criterion rests on one.**

**Decided for v1 (Ruling 386), and closed by Ruling 392 after the answers of the human of 2026-12-29.**

- **FI-Q1. Direct analysis of an imported file, without FoilDSL.** The request names it (FI-E6). It is not in v1: it would be a second geometry beside FoilDSL, and it would need its own ADR and mesh route. The import is fitted and analysis runs on the fitted shape. A foil that is not held says so with its `d`, and is kept as an expressiveness record (A1). **Closed:** the human asked to analyse imported foils and to express them in FoilDSL; that the raw file is never analysed is how the Owner read the answer (Ruling 392 D1).
- **FI-Q2. The rider's height.** The request asks for it (FI-E34). It is not collected: no calculation and no view uses it, and it is personal data, often of another person. Adding it later costs one value for each rider. **Closed:** the human confirmed on 2026-12-29 that height is not of interest now (Ruling 392 D3).

---

## Gate record

Every non-author veto is **pending**. The author clears none.

| Layer or scope | Reviewer | Veto | Status |
|---|---|---|---|
| Part A, functional | `test-architect` | a criterion that cannot fail | `pending` |
| Part B, UX | `ux-researcher-ia` | the UX specification veto | `pending` |
| Part C, UI | `ux-accessibility` | the UI veto | `pending` |
| Import geometry | `computational-geometry-expert` | a second authority, an unreported distance, assumed continuity | `pending` |
| Rider notes, privacy | `privacy-data-governance` | purpose, detection claims, erasure, egress | `pending` |
| Rider notes, storage | `data-persistence-architect` | grain, history, erasure, old readers | `pending` |

First read 2026-12-29: blocked. The fix round is Ruling 382 D4. Second read 2026-12-29: open items, fixed in the last round by Ruling 386. Delta of XS r4b (Claude Opus 5.6), 2026-12-29: imported foils and the reach of FoilDSL (Rulings 392, 398, 400 and 406); the reads of the geometry lens, the Test Architect and the citation reader are pending. Delta of XS r4c (Claude Opus 5.6), 2026-12-29: two limits that stop a fit together, and what a person may take up (Ruling 408 D2). The geometry lens read the delta of XS r4c: veto not triggered. The reader of record passed it with conditions. Their texts are in the fix round.

`GATE specify · 2026-12-29 · test-architect, ux-researcher-ia, ux-accessibility, computational-geometry-expert, privacy-data-governance, data-persistence-architect · criteria met: pending · verdict: pending · vetoes→resolution: delta read pending`

---
**Handoff:** → [Architecture](../architecture/foil-import-and-rider-verbatims.md).
