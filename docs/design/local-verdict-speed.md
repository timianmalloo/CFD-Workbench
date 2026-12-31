---
id: design-local-verdict-speed
title: "Design: the speed, angle and water of the Studio's local verdict (ST r6)"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - documents only; no product code before the reads
tags: [studio, verdict, speed, section-drag, brief, water, st-r6]
links:
  - { to: rulings, rel: implements }
  - { to: design-council-native-design, rel: depends-on }
  - { to: design-section-reynolds-range, rel: relates-to }
review-by: 2027-06-27
summary: >-
  The local verdict leaves its fixed 25 knots. It takes the stated speed nearest to the middle of the cruise band, or that middle when
  none is stated, in the brief's water. The angle is the one that carries the brief's load. Where that speed has no drag it takes another stated one and says so, or names the highest speed that has a drag.
---

# Design: the speed, angle and water of the local verdict

Ruling 424, D1 (2). The hydrodynamics lens read `08491357`: clear with changes; they are in this text. Code read: main `ea97b7f6`, and `8w/cn-r4-council-loop` ("CN r4") at `d8d4ae75`, not final. **V** = read or run by the author; **I** = inferred. Measured in a Release build on the nine seeds and one made wing (115 mm root, no file of a person), salt water, 15 and 22 °C.

## 1. Speed

**Rule.** Take the stated speed nearest to the middle of the cruise band; at a tie, the lower. With none stated, take the middle. The band is that of the preset that seeded the wing (`RecipeStatus().PresetId`), else of the brief's discipline. The brief alone will not do: it starts as `wingfoil-race`, and `/seed surf` does not change it (V).

**Why.** This choice does not depend on the shape, so an edit does not move it, and near cruise the angle that carries the load is small (section 2). Rejected: the middle of a stated range (15 of 10 to 20; CN r4 marks it as added, nobody stated it); the highest stated speed (at 20 kn and 15 °C, 6 of 9 seeds have no drag, by the survey of ST r1c); the highest stated speed with a drag (moves with the chord).

**The chosen speed has no drag:**
1. Another stated speed has one: take the next nearest that has, and say so (text B, or B2 when no angle carried the load). If it lies outside the cruise band, text B3 is added. Race seed, 22 °C, 10 and 20 kn: 20 has none, 10 has one (V).
2. Else stay, and name the highest speed with a drag (text C). A strip's Re is speed × chord / viscosity and holds no angle (V, `StripCoupler.cs:47`), so the widest strip gives the limit at any angle. It is rounded down to 0.1 kn. The angle does change with speed, so the speed is **confirmed at its own angle**: one trim and one estimate there. At 2.5° the limit was right for all nine seeds: a drag there, none 0.1 kn above (V). If it is not confirmed: text D.

With none stated, the middle has a drag on all nine seeds at 15 °C, but at 22 °C not on freeride, windfoil and efoil (V). Then the verdict stays at the middle with text C (lens).

**Where the stated speeds come from.** CN r4 gives them: `StudioWorkspaceView.StatedSpeedsKn` and `WingDesignBrief.StatedSpeedsKn` (null when a caller did not say). They hold only what the person stated: no added, wind or refused speed. They are not stored; after a restart they come from the stored words through the one reader, or from the typed `--speeds-kn`. This round reads the first one and never the text. At the time of writing the field is neither committed nor tested; nothing is built on it before the Coordinator gives its hash. The document's `@stated` tag is no substitute: the default brief gives a 28 kn cavitation goal that tag, and nobody typed it (V, `StudioWorkspaceView.axaml.cs:154`).

## 2. Angle and water

**Angle.** The angle that carries the brief's load. 2.5° stays only where there is no load at all. The search is the product's own: `OperatingSearch.FindAlpha`, the lattice solved again at each angle, −4° to 10° (`StudioSolvePlan.MinHoldAlphaDeg`, `MaxHoldAlphaDeg`), within 1 % of the load.

Measured at 15 °C, against the front-wing load of the preset (V; here the angle is from a straight line through 0° and 4°, and L/D is the full estimate at that angle; the build uses the search):

| Wing, speed | Lift at 2.5° | Load | Angle for the load | L/D at 2.5° / at the load |
|---|---|---|---|---|
| downwind seed, 13.5 kn (middle) | 1088 N | 1020 N | 2.2° | 32.7 / 32.1 |
| windfoil seed, 19.5 kn (middle) | 1661 N | 1090 N | 1.1° | 32.9 / 27.6 |
| downwind seed, 10 kn | 597 N | 1020 N | 5.6° | 31.2 / 30.1 |
| made wing, 13.5 kn, 22 °C | 376 N | 1020 N | 6.4° | 22.9 / 26.8 |
| kitefoil seed, 10 kn | 286 N | 990 N | 11.9°, outside the bracket: text H | 29.3 / none |

- **Tail's share.** The front wing carries the whole load, and the view says so. The presets use up to 1.1 times the weight, without trim data. Ten percent more load is about 0.45° on the downwind seed at 13.5 kn (calculated).
- **Which load.** The estimate's own: (rider + stated gear) × g. The wing brief computes its load the same way when a mass is stated (V, `WingBriefCompiler.cs:45-49`), so verdict and candidates agree. `--load-n` counts as stated. A rider without gear reads low, as no gear is invented.
- **Default mass.** The default brief holds 85 kg that nobody typed. It is used and called *assumed*.
- **No angle in the bracket carries the load.** No drag, no L/D, no return to 2.5° (text H). The next stated speed is tried first, as in rule 1.
- **Stall.** Not modelled, and no sourced maximum lift exists for these sections (V, `SectionMaxLift.cs`). The method has an envelope instead: 10° from zero lift, strip lift coefficient 1.0 (V, `MethodRecord.cs:22`). Outside it the L/D stays, with text I. How many wings that touches is not measured yet.

**What the L/D holds.** Induced drag **and** section drag: `ComputeTotalCd` returns (induced + section) / (q × area) (V, `StudioOrchestrator.cs:404-415`), the induced part from the wake of the lattice (`:303`, `Loads.cs:88-100`), the section part as the mean of Ncrit 2 and 4 (`:310-312`). It is the front wing alone: no mast, fuselage, tail, junction, surface wave or spray.

**Water.** Kind, temperature and density from one row of the water table, as the brief states. Today a fresh-water brief gets fresh viscosity with sea density, and 0.45 m overrides a stated depth (V). With no depth stated, 0.45 m stays and is listed as an assumption.

## 3. Words

Braces are values. COPY-2300 to 2319 belong to this round.

| | Where | Text |
|---|---|---|
| A | beside a local value | {kn} kn, stated in the brief · {angle}°, the angle that carries {W} N · {salt or fresh} water, {t} °C |
| A2 | same, none stated | {kn} kn, middle of the {discipline} cruise band ({min} to {max} kn) · {angle}°, the angle that carries {W} N · {salt or fresh} water, {t} °C |
| A3 | the angle in A and A2, assumed load | {angle}°, the angle that carries an assumed {W} N |
| A4 | the same, no load | {angle}° fixed angle, no load given |
| B | under the glide row | The brief also states {first} kn. A part of the wing has no section drag there, so this verdict is at {kn} kn. |
| B2 | same, no angle | The brief also states {first} kn. No angle from −4° to 10° carries {W} N there, so this verdict is at {kn} kn. |
| B3 | after B or B2, outside the band | {kn} kn is outside the {discipline} cruise band ({min} to {max} kn). |
| C | in place of a drag | Not assessed at {kn} kn: a part of the wing has no section drag, because {reason}. In this water, {top} kn is the highest speed with a drag. |
| D | same, none found | Not assessed at {kn} kn: a part of the wing has no section drag, because {reason}. No speed with a drag was found in this water. |
| E | once on the view | The front wing carries the whole load; the tail's share is not modelled. |
| F | glide row, assessment | Lift-to-drag ratio of the front wing alone at this speed and angle; mast, fuselage and tail are not in it. The brief sets no target for it. |
| G | old decision record | Lift {L} N, speed not recorded. Drag not shown: older drags could leave out a part of the wing. |
| H | in place of drag and L/D | Not assessed at {kn} kn: no angle from −4° to 10° carries {W} N. At 10° the wing lifts {L} N. |
| I | under the glide row, outside the envelope | Part of the wing works harder here than the lift method covers. Stall is not modelled. |

Lift beside load is gone: the angle now makes them equal. If the wing lifts too much even at −4°, text H says "At −4°".

**F is needed now.** Any L/D makes that row "Met", with "High cruise lift-to-drag ratio supporting sustained glide between swells" (V, `StudioProofAndNarrative.cs:204-205`). With a drag at last, most wings would show it and count one more met target. The status becomes "Measured".

## 4. Every fixed 25 kn

| Place | Fate |
|---|---|
| `StudioWorkspaceView.axaml.cs:3177`, `:3231`, `:3274` | replaced by one function |
| 3D setup, default answer and examples: `.LiveGpu.cs:16-17`, `.axaml:345`, `:378`, `.axaml.cs:6331`, `StudioOrchestrator.cs:622-623` | stay: another point. Backlog row: the default answer ignores the brief |
| Limits of the 3D run: `StudioSolvePlan.cs`, `RunSetupRefusals.cs`, `StructuredWingMesh.cs`, `CfdCaseModels.cs`, `StudioSlashCommandParser.cs`, `StudioCopy.cs:150` | stay |
| Data and text: `DisciplinePresets.cs:320`, `:325`, `WingCouncilBenchmarkRunner.cs:82`, `EngineeringExplainCatalog.cs`, `OptimizationEngine.cs:667` | stay |
| Tests of the old point: `StudioAnalysisTests.cs:1410`, `StudioDesktopTests.cs:1194`, `:1247`, `StudioWave6GrillingAndChartsTests.cs:176` | the first keeps 12.86 m/s as a typed input; the others get a brief whose speeds have no drag |
| All other tests (3D runs, meshes, setup answers, sample flows) | stay: inputs of their own |

Without a brief speed, the Live GPU and flow previews start from the verdict's speed (V), so they follow it.

## 5. What holds the point

- **Assistant's ledger:** speed and angle come from the same estimate (V). Added: water temperature, highest speed with a drag, the speed passed over, the band ends. Without them the number guard would withhold a reply that repeats texts A2 to C (I).
- **Notebook:** it does **not** hold the local verdict. It computes its own take-off, glide and drop points (V, `NotebookCandidateRunner.cs:313-341`), so the contract's check there falls (Coordinator); ledger, table, `/analyze` and decision record take its place.
- **Compare:** reads 3D run records only (V). No change.
- **Stored records:** the estimate is not stored. A decision stores its lift, drag and take-off without a point (V, `.Session.cs:253-258`); new ones add speed, angle, load and water. **Older drags do not stay true:** at `d1a93a36` the sum skipped strips without data (V), so it can read low. The bytes stay; text G is shown. A stored L/D or glide status without a speed is hidden too; no decision written so far holds one (V, `.Session.cs:245-258`).
- **Memory:** three setup paths change the brief and keep the old estimate (V, `.axaml.cs:2997`, `:3025`, `:6100`), as the cache key is the shape alone. The key becomes shape, brief and point, also for the assistant's rewritten verdict.
- **Cost** (V, beside other work): one estimate takes 1.0 to 1.3 s, as today. The trim is **not measured yet**: about ten lattice solutions, and CN r4 measured 1 ms for one, so a verdict with the trim should stay near 1.0 to 1.3 s (I), if the stations are placed once. Each further stated speed that is tried, and the confirmation of text C, adds one trim and one estimate. A stated speed above the Re limit is skipped without either.

## 6. Seam for the flagged drag (way B)

One function answers "what drag has this wing at this speed": a drag, or none with a reason. Way B adds its `FlaggedSectionDrag` there as a third answer; the chosen speed then stays, and its drag decides nothing. Not built here, and no second limit: the limit is `NeuralFoilPolarSource.ReynoldsMax`.

## 7. Files and checks

New: `Analysis/Studio/StudioLocalPoint.cs`. Changed: `StudioOrchestrator.cs`, `StudioProofAndNarrative.cs`, `StudioExplainBuilder.cs`, `StudioCopy.cs`, `StudioWorkspaceView` (`.axaml.cs`, `.Session.cs`, `.Performance.cs`, `.Workflow.cs`), `DESIGN.md`, the tests of section 4. The files that CN r4 holds wait for its join.

| Check | Fault that makes it red |
|---|---|
| `LocalPoint_BriefOf10To20_HasADragAtAStatedSpeed`: nine seeds, 15 and 22 °C | 25 kn, or the added 15 kn |
| `LocalPoint_NoneStated_IsTheMiddleOfTheSeedsBand` | 18 kn, or the race band for a surf seed |
| `LocalPoint_AnEditDoesNotMoveTheSpeed`: two chords, both with a drag | choose the highest speed with a drag |
| `LocalPoint_PassedOverSpeedIsNamed` | text B left out |
| `LocalPoint_NoDrag_NamesTheHighestThatHasOne`, at its own angle | round up; or confirm at the angle of the first speed |
| `LocalPoint_AngleCarriesTheLoad`: lift within 1 % of the load | 2.5°, or a straight line through 0° and 4° |
| `LocalPoint_NoAngleCarriesIt_HasNoDragAndNoRatio` | fall back to 2.5°, or stop at 10° and show its L/D |
| `LocalPoint_AssumedLoadIsCalledAssumed`; no mass gives 2.5° | text A for the default 85 kg |
| `LocalPoint_DragHoldsInducedAndSection` | leave the induced part out |
| `LocalPoint_WaterAndDepthAreTheBriefs`: fresh, 22 °C, 0.6 m | density 1026.02, or depth 0.45 m |
| `Verdict_GlideWithoutTargetIsNotMet` | status "Met", or text F without "front wing alone" |
| `StudioVerdict_EverySurfaceHoldsOnePoint` (Desktop) | one surface keeps 12.86 m/s, or the ledger lacks {top} |
| `StudioVerdict_ANewBriefReplacesTheEstimate` (Desktop), also by a setup answer | cache key without the brief |
| `StudioDecision_OldLocalDragIsNotShown` | the stored drag, L/D or glide status is printed |

## 8. Open

1. Hydrodynamics, at the read of the build: text I. Is it enough outside the envelope, or must the L/D go?
2. UX: the texts. Should A stand once above the rows, not beside each value?
3. CN r4: `StatedSpeedsKn` asks the compiled wing brief first. Words adopted later without `/wing brief` leave that brief in place, so its older speeds would win (V, read in their open edits). The Studio files are free after their join.
