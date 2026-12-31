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
  none is stated, in the brief's water. Where that speed has no drag it takes another stated one and says so, or names the highest speed that has a drag.
---

# Design: the speed, angle and water of the local verdict

Ruling 424, D1 (2). Code read: main `ea97b7f6`, and `8w/cn-r4-council-loop` ("CN r4") at `d8d4ae75`, not final. **V** = read or run by the author; **I** = inferred. Measured in a Release build on the nine seeds and one made wing (115 mm root, no file of a person), salt water, 15 and 22 °C.

## 1. Speed

**Rule.** Take the stated speed nearest to the middle of the cruise band; at a tie, the lower. With none stated, take the middle. The band is that of the preset that seeded the wing (`RecipeStatus().PresetId`), else of the brief's discipline. The brief alone will not do: it starts as `wingfoil-race`, and `/seed surf` does not change it (V).

**Why.** This choice does not depend on the shape, so an edit does not move it, and on the seeds a fixed 2.5° is closer to flight near cruise than at take-off (section 2). Rejected: the middle of a stated range (15 of 10 to 20; CN r4 marks it as added, nobody stated it); the highest stated speed (at 20 kn and 15 °C, 6 of 9 seeds have no drag, by the survey of ST r1c); the highest stated speed with a drag (moves with the chord).

**The chosen speed has no drag:**
1. Another stated speed has one: take the next nearest that has, and say so (text B). Race seed, 22 °C, 10 and 20 kn: 20 has none, 10 has one (V).
2. Else stay, and name the highest speed with a drag (text C). It comes from the widest strip, as Re is proportional to speed, rounded down to 0.1 kn and confirmed by one estimate. On all nine seeds it had a drag, and 0.1 kn more had none (V). If it is not confirmed: text D.

With none stated, the middle has a drag on all nine seeds at 15 °C, but at 22 °C not on freeride, windfoil and efoil (V).

**Seam request to CN r4.** Its one reader gives `WingRequestSpeed(SpeedKn, Stated, …)`, but only while a command runs. What it keeps, `WingBriefRequest.SpeedsKn`, mixes stated and added speeds (V). Please keep the list as one field, set where words are adopted, by `--speeds-kn` (all stated) and on reopening. This round reads that field and never the text. The document's `@stated` tag is no substitute: the default brief gives a 28 kn cavitation goal that tag, and nobody typed it (V, `StudioWorkspaceView.axaml.cs:154`).

## 2. Angle and water

At 15 °C unless marked, against the preset's default load (V; trim angle by a straight line through 0° and 4°):

| Seed, speed | Lift at 2.5° | Load | Angle for the load | L/D at 2.5° / at the load |
|---|---|---|---|---|
| downwind, 13.5 kn (middle) | 1088 N | 1020 N | 2.2° | 32.7 / 32.1 |
| windfoil, 19.5 kn (middle) | 1661 N | 1090 N | 1.1° | 32.9 / 27.6 |
| downwind, 10 kn | 597 N | 1020 N | 5.6° | 31.2 / 30.1 |
| kitefoil, 10 kn | 286 N | 990 N | 11.9° | 29.3 / 17.0 |
| made wing, 115 mm root, 13.5 kn, 22 °C | 376 N | 1020 N | 6.4° | 22.9 / 26.8 |

**The hydrodynamics lens decides.** **A, recommended for this round:** keep 2.5°, call it fixed, show lift beside load (text E). **B:** the angle that carries the load. It is better physics, most of all at low speed, and the last row shows that 2.5° can be far off at cruise too. But it needs rules for a default mass, the tail's share and stall, so I propose it as the next round.

**Water.** Kind, temperature and density from one row of the water table, as the brief states. Today a fresh-water brief gets fresh viscosity with sea density, and 0.45 m overrides a stated depth (V). With no depth stated, 0.45 m stays and is listed as an assumption.

## 3. Words

Braces are values. The Coordinator gives the COPY numbers.

| | Where | Text |
|---|---|---|
| A | beside a local value | {kn} kn, stated in the brief · {angle}° fixed angle · {salt or fresh} water, {t} °C |
| A2 | same, none stated | {kn} kn, middle of the {discipline} cruise band ({min} to {max} kn) · {angle}° fixed angle · {salt or fresh} water, {t} °C |
| B | under the glide row | The brief also states {first} kn. A part of the wing has no section drag there, so this verdict is at {kn} kn. |
| C | in place of a drag | Not assessed at {kn} kn: a part of the wing has no section drag, because {reason}. At this angle and in this water, {top} kn is the highest speed with a drag. |
| D | same, none found | Not assessed at {kn} kn: a part of the wing has no section drag, because {reason}. No speed with a drag was found at this angle and in this water. |
| E | under the glide row | At this fixed angle the wing lifts {L} N. The load in the brief is {W} N. |
| E2 | same, default mass | At this fixed angle the wing lifts {L} N. The assumed load is {W} N. |
| F | glide row, assessment | Lift-to-drag ratio at this speed and angle. The brief sets no target for it. |
| G | old decision record | Lift {L} N, speed not recorded. Drag not shown: older drags could leave out a part of the wing. |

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
- **Notebook:** it does **not** hold the local verdict. It computes its own take-off, glide and drop points (V, `NotebookCandidateRunner.cs:313-341`), so the contract's check has no object there. Proposed: check the ledger, table, `/analyze` and decision record instead.
- **Compare:** reads 3D run records only (V). No change.
- **Stored records:** the estimate is not stored. A decision stores its lift, drag and take-off without a point (V, `.Session.cs:253-258`); new ones add speed, angle and water. **Older drags do not stay true:** at `d1a93a36` the sum skipped strips without data (V), so it can read low. The bytes stay; text G is shown.
- **Memory:** three setup paths change the brief and keep the old estimate (V, `.axaml.cs:2997`, `:3025`, `:6100`), as the cache key is the shape alone. The key becomes shape, brief and point, also for the assistant's rewritten verdict.
- **Cost** (V, beside other work): one estimate 1.0 to 1.3 s, as today; text C adds about 0.5 s and one estimate.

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
| `LocalPoint_NoDrag_NamesTheHighestThatHasOne` | round up instead of down |
| `LocalPoint_WaterAndDepthAreTheBriefs`: fresh, 22 °C, 0.6 m | density 1026.02, or depth 0.45 m |
| `Verdict_GlideWithoutTargetIsNotMet` | status "Met" |
| `StudioVerdict_EverySurfaceHoldsOnePoint` (Desktop) | one surface keeps 12.86 m/s, or the ledger lacks {top} |
| `StudioVerdict_ANewBriefReplacesTheEstimate` (Desktop), also by a setup answer | cache key without the brief |
| `StudioDecision_OldLocalDragIsNotShown` | the stored drag is printed |

## 8. Questions for the reads

1. Hydrodynamics: angle A or B? Does the rule hold when the person names only take-off and top speed?
2. Hydrodynamics: none stated and no drag at the middle: stay (proposed), or slide down inside the band?
3. UX: the texts. Should A stand once above the rows, not beside each value?
4. Coordinator: the seam to CN r4, the Notebook check, COPY numbers, the two Core files as owned.
