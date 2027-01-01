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

Ruling 424, D1 (2). The hydrodynamics lens read `08491357`: clear with changes; they are in this text, with its later decisions on the method envelope and on a stated range. The UX lens read the texts of `99dca5d7`: clear with changes; section 3 holds them. Code read: main `ea97b7f6`, and `8w/cn-r4-council-loop` ("CN r4") at `d8d4ae75`, not final. **V** = read or run by the author; **I** = inferred. Measured in a Release build on the nine seeds and one made wing (115 mm root, no file of a person), salt water, 15 and 22 °C.

## 1. Speed

**Rule for single speeds.** Take the stated speed nearest to the middle of the cruise band; at a tie, the lower. With none stated, take the middle. The band is that of the preset that seeded the wing (`RecipeStatus().PresetId`), else of the brief's discipline. The brief alone will not do: it starts as `wingfoil-race`, and `/seed surf` does not change it (V).

**Rule for a stated range** ("10 to 20 kn"). Take the speed inside it nearest to the middle of the cruise band. If that has no answer, take the nearest whole knot inside the range that has one, or the end of the span when no whole knot lies there. Text A5 names it. Two single speeds stay two points. With a range and a single speed, the range goes first.

**A stated cruise range** ("10 to 20 kn, cruise 14 to 16 kn") takes the place of the discipline's band in every rule here: the person named it cruise, and that is better evidence than a preset. The verdict takes its middle, 15 kn; then the nearest whole knot inside 14 to 16 that has an answer; then the wider range. Text A6 names it. A cruise range alone works the same way, and a single cruise speed is a range with equal ends: "cruise 14 kn" gives 14 kn, with text A. A cruise range outside the wider range is a conflict of the brief: it still goes first, since each value was stated.

**Why.** This choice does not depend on the shape, so an edit does not move it, and near cruise the angle that carries the load is small (section 2). Rejected: a speed between two single stated speeds (nobody stated it); the highest stated speed (at 20 kn and 15 °C, 6 of 9 seeds have no drag, by the survey of ST r1c); the highest stated speed with a drag (moves with the chord).

**A single speed has no drag:**
1. Another stated speed has one: take the next nearest that has, and say so (text B; B2 when no angle carried the load; B4 when the load took the wing outside the lift method). If it lies outside the cruise band, B ends with B3. Race seed, 22 °C, 10 and 20 kn: 20 has none, 10 has one (V).
2. Else stay, and name the span that has an answer (text S). The same holds for a range with no answer inside.

**The span, without a search over speeds.** At a fixed angle the lift coefficient of the lattice does not depend on speed, so each limit gives one speed:
- low end: the speed where the load needs 10°, or the largest angle inside the method envelope if that is less; and the narrowest strip at Re 50,000;
- high end: the widest strip at Re 1,000,000 (Re holds no angle; V, `StripCoupler.cs:47`); and the speed where the load needs −4°.

Both ends are rounded inwards to 0.1 kn and each is **confirmed by one trim and one estimate at its own angle**. Tested on the ten wings at 15 and 22 °C (V): **no gap at any of the 164 whole knots inside**. That nothing between them fails is inferred. All 20 high ends answer, and 0.1 kn more has no drag. Of the 20 low ends 18 answer; the two of the downwind seed (8.5 kn) end in I, because the trim stops within 1 % of the load and so lands just past the limit. So a low end that is not confirmed moves up by 0.1 kn, once. On three wings 0.1 kn below the low end still answers, for the same reason: the low end is on the safe side there. If an end is not confirmed, or the low end is above the high end: text D.

**The bound.** A speed is tried only inside the span, so the first try should answer. At most three speeds are tried; then the verdict stays at the first with its reason and text D. The tries stay inside the span, where the test found an answer each time. The cap is for a wing outside the test.

With none stated, the middle has a drag on all nine seeds at 15 °C, but at 22 °C not on freeride, windfoil and efoil (V). Then the verdict stays at the middle with texts C and S (lens).

**Where the stated speeds come from.** CN r4 gives them: `StudioWorkspaceView.StatedSpeedsKn` and `WingDesignBrief.StatedSpeedsKn` (null when a caller did not say). For a range CN r4 gives `StatedSpeedRangeKn`, a `WingSpeedRange(LowKn, HighKn)` or null, in memory only, with its second commit. "At least 12, at most 18" is a range, "10 and 20 kn" is not, and two unnamed ranges give null. For cruise it gives `StatedCruiseRangeKn` in the same form, with equal ends for a single stated cruise speed. The document's `cruise_speed` will not do: it holds one derived middle. The speeds hold only what the person stated: no added, wind or refused speed. They are not stored; after a restart they come from the stored words through the one reader, or from the typed `--speeds-kn`. This round reads these members of the Studio view and never the text. When this was written they were neither committed nor run; nothing is built on them before the Coordinator gives the hash. The document's `@stated` tag is no substitute: the default brief gives a 28 kn cavitation goal that tag, and nobody typed it (V, `StudioWorkspaceView.axaml.cs:154`).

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

- **Tail's share.** The front wing carries the whole load, and text A says so in every state with a load. The presets use up to 1.1 times the weight, without trim data. Ten percent more load is about 0.45° on the downwind seed at 13.5 kn (calculated).
- **Which load.** The estimate's own: (rider + stated gear) × g. The wing brief computes its load the same way when a mass is stated (V, `WingBriefCompiler.cs:45-49`), so verdict and candidates agree. `--load-n` counts as stated. A rider without gear reads low, as no gear is invented.
- **Default mass.** The default brief holds 85 kg that nobody typed. It is used and called *assumed* (text A3).
- **No angle in the bracket carries the load.** No drag, no L/D, no return to 2.5° (text H). The next stated speed is tried first, as in rule 1.
- **Stall.** Not modelled, and no sourced maximum lift exists for these sections (V, `SectionMaxLift.cs`). The method has an envelope instead: 10° from zero lift, strip lift coefficient 1.0 (V, `MethodRecord.cs:22`). Outside it drag and L/D go (lens; text I): the lattice still adds lift there and the drag holds no separation, so L/D reads high and would favour the wing nearest to stall. The next stated speed is tried first. The strips are judged by `MethodRecord.JudgeStrip`; the strips at the tip that it does not judge do not count.

**What the L/D holds.** Induced drag **and** section drag: `ComputeTotalCd` returns (induced + section) / (q × area) (V, `StudioOrchestrator.cs:404-415`), the induced part from the wake of the lattice (`:303`, `Loads.cs:88-100`), the section part as the mean of Ncrit 2 and 4 (`:310-312`). It is the front wing alone: no mast, fuselage, tail, junction, surface wave or spray.

**Measured with the real trim** (V): L/D at 15 / 22 °C with the preset's load, or the text that stands in its place.

| Wing | 10 kn | 13.5 kn | 16 kn | 20 kn |
|---|---|---|---|---|
| wingfoil-race | 26.8 / 27.3 | 34.1 / 34.8 | 31.3 / 32.4 | 24.5 / C |
| wingfoil-freeride | 25.6 / 25.8 | 27.2 / C | C / C | C / C |
| surf | 23.3 / 23.4 | 26.5 / 27.1 | 24.7 / C | C / C |
| pump | 31.4 / 32.0 | 26.4 / C | C / C | C / C |
| downwind | 30.1 / 30.4 | 32.1 / 32.9 | 28.0 / 28.8 | C / C |
| parawing | 27.0 / 27.2 | 31.7 / 32.4 | 28.8 / 29.6 | C / C |
| windfoil | 22.1 / 22.5 | 31.0 / 31.0 | 32.0 / 32.6 | 26.9 / C |
| kitefoil | H / H | 26.9 / 27.4 | 31.1 / 31.2 | 31.1 / 31.8 |
| efoil | 24.5 / 24.7 | 25.3 / C | C / C | C / C |
| made wing, 115 mm root | H / H | 26.4 / 26.8 | 28.0 / 28.4 | 26.3 / C |

- **The envelope is not the question at cruise.** Text I came up in none of the 80 cases: 51 assessed, 25 C, 4 H. The hardest case kept inside, the windfoil seed at 10 kn, with a strip lift coefficient of 0.94 (limit 1.0) and 8.7° from zero lift (limit 10°). Correction: `4dac4656` said that the bracket of 10° ends first. The span test shows the opposite for all nine seeds: the envelope sets their low end, between 7.0 and 11.1 kn. Only the made wing meets 10° first, at 10.8 kn. So text I does come up, just below cruise (V).
- **What removes a verdict is Re.** At the middle of the band all ten wings are assessed at 15 °C, and seven at 22 °C; freeride, windfoil and efoil read C.
- **The case that gave the rule for a range:** the made wing, 10 to 20 kn, 22 °C. At 10 kn no angle carries the load (H), at 20 kn Re is too high (C). The range gives 13.5 kn, the middle of the downwind band: L/D 26.8 (V).

**Water.** Kind, temperature and density from one row of the water table, as the brief states. Today a fresh-water brief gets fresh viscosity with sea density, and 0.45 m overrides a stated depth (V). With no depth stated, the preset's depth stands and is called assumed.

**The cavitation row** (cleared by the hydrodynamics lens with changes; they are in this text). Today the row takes its critical speed from the same estimate as the drag (V, `StudioOrchestrator.cs:295-321`) and names no point. A critical speed holds for one angle, and at the top speed the wing flies at a smaller angle than at cruise. So the row is screened at up to three speeds, each at the angle that carries the load *there*, in the brief's water and depth:
1. the stated cavitation speed, else the stated top speed: the upper end of a range, or the highest single speed;
2. the lowest stated speed that trims inside the method, since the pressure peak at the nose governs there. In a stated range this is its lower end, or, where that does not trim, the lowest speed of the range inside the span of text S, since a range states every speed in it;
3. the verdict's own speed.

**The worst of them sets the row**, by the margin σ + Cp_min divided by σ. A speed that Workbench added may inform and never sets the row; with no stated speed the row stands at the middle of the band and only informs: its figures and words, no "Met", no "Gap", no target, and it does not enter the count of targets.
- The panel screen uses no section drag, so the Re limit does not stop it: 20 kn is screened for the human's wing though its drag is only flagged. The bracket and the method envelope still hold.
- **Depth.** The stated one. A brief that gives none takes the depth of its compiled wing brief, which is the preset's (0.40 m for surf, 0.45 m for downwind), named as assumed. The cards of the brief show the same one (Coordinator, 2026-12-31; it takes the place of the fixed 0.45 m); between 0.2 and 0.6 m the margin moves about 4 % of σ (the lens). A depth that the brief calls unknown is treated the same way.
- **Status**, with a stated speed only. Not above zero is a gap, inside 15 % of σ is close, by the rule of CN r4. The sentences of today, "Inception speed sits cleanly above the riding ceiling…" and the two beside it, go (V, `StudioProofAndNarrative.cs:182-188`). No text says that no cavitation is expected.
- **Two faults go with it.** The default brief's 28 kn is tagged `@stated` though nobody typed it, and gives "Met" or "Gap" today (V, `.axaml.cs:154`): it stops being a target. A stated top speed is stored as `top_speed`, while the row looks for `max_speed` (V, `StudioProofAndNarrative.cs:450-451`).
- **Cost.** Up to two more trims and estimates, about 2.6 s (calculated); the top speed is shared with the flagged line. They run after the verdict is on the view.

| COPY | Where | Text |
|---|---|---|
| 2354 | margin above zero | Pressure screen at {kn} kn, {angle}°, {depth} m: the lowest pressure stays above vapour pressure, margin {m}. A screen, not a prediction: smooth wing, steady straight flight, deep-water pressures; no roughness, gust, turn or tip vortex. |
| 2440 | at or below zero | Pressure screen at {kn} kn, {angle}°, {depth} m: the lowest pressure falls below vapour pressure at {station}; cavitation can start there. A screen, not a prediction: smooth wing, steady straight flight, deep-water pressures; no roughness, gust, turn or tip vortex. |
| 2441 | {depth} m, none in the brief | {depth} m (assumed) |
| 2442 | a speed that cannot be screened, after the row | Not screened at {kn} kn: no angle from −4° to 10° carries {load}. — or: Not screened at {kn} kn: carrying {load} takes part of the wing beyond what the lift method covers. |
| 2443 | {kn} kn, no stated speed | {kn} kn, middle of the {discipline} cruise band |

{station} is the place in words: "35 % of the half span, 4 % of the chord, upper side".

## 3. Words

Braces are values. One row takes one number of COPY-2300 to 2319, with its variants; 20 rows. At most three texts stand at once: A, then the goal row (its value with F, or C, H or I with S or D), then B.

| | Where | Text |
|---|---|---|
| A | once, above the rows | {kn} kn, stated in the brief · {angle}°, the angle at which the front wing alone carries {load} · {salt or fresh} water, {t} °C |
| | where C, H or I stands | {kn} kn, stated in the brief · {load} on the front wing alone · {salt or fresh} water, {t} °C |
| A2 | same, none stated | {kn} kn: middle of the {discipline} cruise band ({min} to {max} kn) · then as A |
| A5 | same, from a range | {kn} kn: middle of the {discipline} cruise band, inside your {a} to {b} kn · then as A |
| | the middle lies outside the range | {kn} kn: the end of your {a} to {b} kn that is nearest to the {discipline} cruise band · then as A |
| | that speed has no answer | {kn} kn: inside your {a} to {b} kn, the speed nearest to the middle of the {discipline} cruise band that can be assessed · then as A |
| A6 | same, from a stated cruise range | {kn} kn: middle of your cruise range, {a} to {b} kn · then as A |
| | that speed has no answer | {kn} kn: the speed nearest to the middle of your cruise range, {a} to {b} kn, that can be assessed · then as A |
| | a single cruise speed has no answer | {kn} kn: the speed nearest to your cruise speed of {cruise} kn that can be assessed · then as A |
| A3 | the angle in A, assumed load | {angle}°, the angle at which the front wing alone carries an assumed {load} — or, where C, H or I stands: an assumed {load} on the front wing alone |
| A4 | the angle in A, no load | {angle}° fixed angle, no load given |
| B | under the goal row | The brief also states {first} kn, but the drag data does not cover part of the wing there, so this verdict is at {kn} kn. |
| B2 | same, no angle | The brief also states {first} kn, but no angle from −4° to 10° carries {load} there, so this verdict is at {kn} kn. |
| B4 | same, outside the method | The brief also states {first} kn, but carrying {load} there takes part of the wing beyond what the lift method covers, so this verdict is at {kn} kn. |
| B3 | end of B, B2 and B4, outside the band | …at {kn} kn, outside the {discipline} cruise band ({min} to {max} kn). — or: …outside your cruise range ({a} to {b} kn). |
| C | in place of a drag | Not assessed at {kn} kn: the drag data does not cover part of the wing at this speed, because {reason}. |
| | the cause is not the range of the data | Not assessed at {kn} kn: {reason}. |
| R | {reason} | the list below |
| S | after C, H or I | The method can assess this wing from {lo} to {hi} kn with this load, in this water. That is the reach of the method, not the wing's speed range. |
| D | in place of S, none found | No speed with an answer was found for this load in this water. |
| F | glide row, assessment | Lift-to-drag ratio of the front wing alone at this speed and angle; mast, fuselage and tail are not in it. The brief sets no target for it. |
| G | old decision record | Lift {L} N, speed not recorded. Drag not shown: older drags could leave out a part of the wing. |
| H | in place of drag and L/D | Not assessed at {kn} kn: no angle from −4° to 10° carries {load}. At 10° the wing lifts {L} N. |
| I | in place of drag and L/D | Not assessed at {kn} kn: carrying {load} takes part of the wing beyond what the lift method covers. Stall is not modelled, so the wing may not carry this load. |
| J | in place of the rows, with a moving busy mark | Working out the local verdict… |
| | after 3 s, only while a second or third speed is tried | Still working: trying another speed… |
| K | `/analyze`, two different speeds | Not compared: this wing is at {kn1} kn, the last decision at {kn2} kn. To compare two revisions, run both in 3D at the same speed, load and water, then type /compare r1 r2. |

**{load}** is "{W} N ({kg} kg)". The kg are the person's own figure, taken from the stated mass and never divided back from the newtons:

| The brief states | {load} for 90 kg |
|---|---|
| a rider | 883 N (90 kg) |
| a rider and gear | 961 N (90 kg rider and 8 kg gear) |
| gear with an upper limit, "under 8 kg" | 961 N (90 kg rider and up to 8 kg gear) |
| a load in newtons | 900 N, with no kg |
| nothing; the default mass | an assumed 834 N (85 kg) |

**{reason}, in full.** Every cause that the strips can give (V, `StripCoupler.cs:69-80`, `IPolarSource.cs:31-35`), in words for a person who typed "10 to 20 knots, 90 kg". Today some print a code (V, `Labels.FindReason`, last line).

| Cause | After "because", in C | |
|---|---|---|
| Re above the range | its widest chords are too wide for this speed (Reynolds number above 1,000,000, where the data ends) | the common one |
| Re below the range | its narrowest chords are too narrow for this speed (Reynolds number below 50,000, where the data starts) | |
| section angle outside −12° to 14.5° | the water meets it at an angle that the data does not hold | text I comes first in the cases tested |

| Cause | In the second form of C |
|---|---|
| the section calculation did not settle | the drag calculation did not settle for part of the wing |
| the section shape cannot be fitted closely enough | the section shape of part of the wing is outside what the drag calculation can describe |
| no section on record for a strip | part of the wing has no section shape on record |
| no drag value came back | the drag calculation gave no value for part of the wing |
| any other code | the program could not compute the drag. This is a fault of the program, not of the wing |

**Read as that person** (made wing, 22 °C, downwind): "13.5 kn: middle of the Downwind SUP cruise band, inside your 10 to 20 kn · {angle}°, the angle at which the front wing alone carries 883 N (90 kg) · salt water, 22 °C". With 20 kn alone: "Not assessed at 20 kn: the drag data does not cover part of the wing at this speed, because its widest chords are too wide for this speed (Reynolds number above 1,000,000, where the data ends). The method can assess this wing from {lo} to {hi} kn with this load, in this water. That is the reach of the method, not the wing's speed range." What the person can do with it stands in the last two sentences.

**K, checked.** The lens allowed "State {kn2} kn in the brief to compare" only if that works. **It does not do so reliably** (V, read in CN r4 at `4ca139e3`, not run): `/wing brief` writes a decision of its own, which then is the last one. With a wing open, plain words are taken as an edit first, or go to the assistant when one is set up; they reach the brief only when neither applies. Two 3D runs at one speed, trim and water do compare (V, `StudioRevisionCompare`, `PointKey`), so K names that.

If the wing lifts too much even at −4°, text H says "At −4°".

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

The flow preview always takes the speed, angle, water and depth of the verdict, with or without a brief (2027-01-01). Without a brief speed, the Live GPU view starts from the verdict's speed (V), so it follows it.

## 5. What holds the point

- **Assistant's ledger:** speed and angle come from the same estimate (V). Added: load, water temperature, the ends of the span and of a stated range, the speed passed over, the band ends. Without them the number guard would withhold a reply that repeats texts A2 to C (I).
- **Notebook:** it does **not** hold the local verdict. It computes its own take-off, glide and drop points (V, `NotebookCandidateRunner.cs:313-341`), so the contract's check there falls (Coordinator); ledger, table, `/analyze` and decision record take its place.
- **Compare:** reads 3D run records only (V). No change.
- **Stored records:** the estimate is not stored. A decision stores its lift, drag and take-off without a point (V, `.Session.cs:253-258`); new ones add speed, angle, load and water. **Older drags do not stay true:** at `d1a93a36` the sum skipped strips without data (V), so it can read low. The bytes stay; text G is shown. A stored L/D or glide status without a speed is hidden too; no decision written so far holds one (V, `.Session.cs:245-258`).
- **Memory:** three setup paths change the brief and keep the old estimate (V, `.axaml.cs:2997`, `:3025`, `:6100`), as the cache key is the shape alone. The key becomes shape, brief and point, also for the assistant's rewritten verdict.
- **Cost** (V, beside other work): one verdict with the trim took 2.2 s (median of the first probe), of which 0.9 s are the zero-lift angles. They do not depend on speed, load or water, so they are taken once for each shape, and the stations with them. The span takes 0.5 s more (4 to 16 lattice solutions), once for each shape, load and water. So (V for the parts, sums calculated): a first verdict on a new shape about 2.3 s; a new speed on the same shape about 1.3 s; text S adds its two ends, 2.6 s. **Worst case about 9 s:** the shape and the span (1.0 s), three tries (3.9 s), the two ends and one step of the low end (3.9 s). That is why it runs off the UI thread and can be cancelled.

**Two local verdicts side by side.** The lens: two wings are compared at one speed only. Every place found (V, by search for the estimate, the decision metrics and each delta):

| Place | Fate |
|---|---|
| `/analyze`: the open wing's lift and drag above the lift and drag of the last decision (`.Performance.cs:146`, `:171-175`) | both show their speed; at different speeds the decision's lift, drag and take-off give way to text K |
| Assistant's ledger for `/explain` on the last decision: the decision's "Drag" and the open wing's "drag" in one list (`StudioOrchestrator.cs:945-958`) | the decision's facts are named "last decision …" with their speed; at different speeds, or with none stored, its lift, drag and take-off stay out |
| Transcript before and after an edit | two texts, no difference drawn; each names its own speed |
| Assistant's rewritten verdict | one verdict; dropped when shape, brief or speed changes |
| `/analyze`: "Candidate drag" of a recipe wing under the local drag (`.Performance.cs:168`) | another quantity, a mean over the brief's speeds; the line says so |
| Goal row "local, 3D, δ" | the local side is taken at the 3D run's own speed and angle already (`SamePoint`); no change |
| `/compare rA rB`, "Revisions vs brief goals", before and after a promotion | shape data, 3D runs and the scorecard's own estimate; no local verdict (V). No change; a check holds that none enters |

**Off the UI thread.** One function works out the verdict; all callers use it: `/verdict`, `/analyze`, `/seed`, edits, and also `/compare`, `/explain`, promotion, Re-evaluate and Retry (V: ten calls of `EvaluateCurrentWingLocally`).
- **One question (2027-01-01).** `StudioVerdictQuestion` holds the bytes of the wing, the brief as compiled (speeds, load with the kit, water, depth, limits) and the solved point shown beside. Each result carries it. Every reader takes the verdict, its words and its failure through a comparison with the question on the screen, and shows or stores nothing when they differ. The assistant's summary, a prepared request and a decision carry their question too. `StudioVerdict_EachSurfaceAnswersTheQuestionOnTheScreen_1` to `_4` walk a person's acts against every surface. A new input of the verdict goes into this record.
- **The brief as typed.** A flag of `/wing brief` changes no word and no document (Ruling 413 D7), so the document alone holds older values. `TypedBrief.Over` lays the typed flags over it, and the verdict, the targets of the scorecard, the design intent, the table, `/explain` and the question all take that one (`BriefAsTyped`). A reopened project compiles its stored flags again, so the question is the same before and after a save. When the words state other speeds, the ends that Workbench derived from the older range go.
- **The table.** `StudioVerdictCells` changes each field by its own route and reads every consumer at once and when idle. `LocalPoint_ATypedFlagReachesEveryReaderOfTheBrief` does the same for the flags without a window. The fields come from the types and the consumers from the source, so a new one without a row is red.
- The preview shows the speed of the verdict without an own limit. Live GPU starts at the speed and the angle of the verdict, up to its own 45 kn. A pressure screen that fails ends its run with words; the lift and the drag stand, and `/verdict` tries again.
- Its key is that question without the solved point. A new key cancels the older run, and the cancellation reaches the lattice and the section data, which get none today (V, `EvaluateLocal`).
- The old answer goes from the view, the ledger and the table at once, and text J stands there. Only a run whose key is still the current one may write.
- `/verdict`, `/analyze`, `/compare` and `/explain` wait for it without holding the thread. `/seed`, an edit and a promotion return at once.
- An edit writes the proof fact P2 from the stiffness sizing in the same call today (V, `.axaml.cs:3396`). It is written when the run ends, for the revision it belongs to. A cancelled run writes none, and P2 stays open for that revision.

## 6. Seam for the flagged drag (way B)

One function answers "what drag has this wing at this speed": a checked drag, a flagged one, or none with a reason. The flagged one is `FlaggedSectionDrag` of CN r3e. No limit is written here a second time: the checked limit is `NeuralFoilPolarSource.ReynoldsMax`, and the bound of Re 1,500,000 belongs to that type.

**The checked verdict goes first, and nothing in sections 1 to 5 changes.** A flagged drag never answers for a speed: it does not choose the speed, end the search, count as a try or widen the span of text S.

**Beside it** stands one flagged line, for the **stated top speed**: the upper end of a stated range, or else the highest stated speed. It stands only when that speed is above the high end of the span because of Re. The human's wing, 10 to 20 kn, 22 °C: checked at 13.5 kn, flagged at 20 kn. With no stated speed there is no flagged line.

**A stated cruise speed above the span goes first on that line**, since it is the speed the person cares about most: the single cruise speed, or the middle of a cruise range. The top speed follows in short, with one flag for both. If both are the same speed, it stands once, as cruise. The verdict keeps its own rule. The human's wing with "10 to 20 kn, cruise 18 kn", 22 °C, span to 16.9 kn: the verdict is at 16 kn, the nearest whole knot inside the range that can be assessed; 18 and 20 kn are flagged.
- It has its own trim: the angle at which the front wing alone carries the load at that speed. The bracket and the method envelope hold as in section 2. Where one of them fails, no flagged drag stands, and text P3 says why.
- It shows a drag and no lift-to-drag ratio, so nobody sets it against the checked L/D.
- It has no status, no target and no δ. Text K, the last decision and the 3D row never take it. The decision record does not store it. The assistant's ledger holds it only under the name "drag at {top} kn, computed, not validated".
- It is the second line of the goal row, so the limit of three texts holds. Where text B would name the same speed as passed over, the flagged line takes the place of B.
- It costs one more trim and one estimate for each flagged speed, about 1.3 s, or 2.6 s for two (calculated). It comes after the checked verdict is on the view and never delays it.

| | Where | Text |
|---|---|---|
| P1 | second line of the goal row | At {top} kn, the top of your range: front wing drag {a} N or {b} N, computed, not validated. The two numbers assume a more and a less disturbed inflow (Ncrit 2 and 4); they are not an error band. The widest chords are at Reynolds number {re}, above {limit}, where the checked data ends. The verdict and targets do not use it. |
| | single stated speeds | At {top} kn, the highest speed in your brief: front wing drag {a} N or {b} N, computed, not validated. (then as above) |
| | a cruise speed above the span, and the top speed | At {cruise} kn, your cruise speed: front wing drag {a} N or {b} N; at {top} kn, the top of your range: {a} N or {b} N. Both computed, not validated. The two numbers of each pair assume a more and a less disturbed inflow (Ncrit 2 and 4); they are not an error band. The widest chords are at Reynolds number {re} and {re}, above {limit}, where the checked data ends. The verdict and targets do not use them. — for a cruise range: At {cruise} kn, the middle of your cruise range: … |
| | one of the two has no value | the other stands as above; then the sentence of P2 or P3 for this one |
| P2 | above the bound | No drag at {top} kn: Reynolds number {re} is above {bound}, where the calculation stops. |
| P3 | no angle, or outside the method | No drag at {top} kn: no angle from −4° to 10° carries {load}. — or: No drag at {top} kn: carrying {load} takes part of the wing beyond what the lift method covers. |
| P4 | the explanation of P1 | Above Reynolds number {limit} the section drag was compared with XFOIL on one section only, NACA 0012, at 1,500,000. That is agreement with another calculation, not with a measurement. No error is known for another section. |

Here {a} and {b} are the drag at Ncrit 2 and 4, induced drag included. COPY-2350 to 2353. Ruling 425 approves the build. Hydrodynamics and UX have read P1 to P4 and the line for a stated cruise speed: cleared, with the two changes that P1 now holds. CFD reads the words with the build of CN r3e. The hydrodynamics lens changed two phrases of P1 and added the last sentence of P4 at its read of the build. The code at `133a0e61` still holds the older phrases (V, `Labels.cs:273`, COPY-2360); the display takes the words that stand here. The Coordinator decides who builds the display, after CN r4 has joined.

| Check of the display | Fault that makes it red |
|---|---|
| `StudioVerdict_FlaggedStandsBesideTheChecked`: the human's wing is checked at 13.5 kn and flagged at 20 kn | the verdict moves to 20 kn, or the line is missing |
| `StudioVerdict_FlaggedNamesCruiseFirst`: cruise 18 kn in 10 to 20 kn, verdict at 16 kn | 20 kn alone, two lines, or the verdict at 18 kn |
| `StudioVerdict_FlaggedDecidesNothing`: with and without it the speed, span, status, counts and decision record are equal | let it answer for a speed |
| `StudioVerdict_FlaggedSaysNotValidated`: in the view, `/analyze` and the ledger | the flag, or the sentence that the pair is no error band, is lost on one of them |

## 7. Files and checks

New: `Analysis/Studio/StudioLocalPoint.cs`. Changed: `StudioOrchestrator.cs`, `StudioProofAndNarrative.cs`, `StudioExplainBuilder.cs`, `StudioCopy.cs`, `StudioWorkspaceView` (`.axaml.cs`, `.Session.cs`, `.Performance.cs`, `.Workflow.cs`), `DESIGN.md`, the tests of section 4. The files that CN r4 holds wait for its join.

**Two wings for the human's brief.** The made wing (115 mm root), which does not trim at 10 kn, and beside it the wing that CN r4 now gives that brief: 800 cm², 961 N, trimmed at 10 kn inside the method with a largest strip coefficient of 0.89 (reported by the Coordinator, not run here). The checks on ranges, spans and cavitation run on both.

| Check | Fault that makes it red |
|---|---|
| `LocalPoint_TwoSpeeds10And20_HasADragAtOneOfThem`: nine seeds, 15 and 22 °C | 25 kn, or the added 15 kn |
| `LocalPoint_StatedRange_AnswersInside`: 10 to 20 kn, root 115 mm, 22 °C gives a drag at 13.5 kn; **first check of the build** | take the two ends as points |
| `LocalPoint_StatedCruiseRange_GoesBeforeTheBand`: 10 to 20 kn, cruise 14 to 16 kn gives 15 kn | the middle of the discipline's band, 13.5 kn |
| `LocalPoint_StatedRange_FallsToTheNearestThatAnswers`; two single speeds do not | step outside the range, or treat two single speeds as a range |
| `LocalPoint_NoneStated_IsTheMiddleOfTheSeedsBand` | 18 kn, or the race band for a surf seed |
| `LocalPoint_AnEditDoesNotMoveTheSpeed`: two chords, both with a drag | choose the highest speed with a drag |
| `LocalPoint_PassedOverSpeedIsNamed` | text B left out |
| `LocalPoint_Span_BothEndsAnswerAndNoneAboveTheHighEnd`: ten wings, 15 and 22 °C, each whole knot inside | round outwards, or take the low end from Re alone |
| `LocalPoint_TriesAreBounded` | search knot by knot |
| `LocalPoint_AngleCarriesTheLoad`: lift within 1 % of the load | 2.5°, or a straight line through 0° and 4° |
| `LocalPoint_NoAngleCarriesIt_HasNoDragAndNoRatio` | fall back to 2.5°, or stop at 10° and show its L/D |
| `LocalPoint_OutsideTheMethod_HasNoDragAndNoRatio`, after the next stated speed | keep the L/D with a warning, or count the tip strips that are not judged |
| `LocalPoint_AssumedLoadIsCalledAssumed`; no mass gives 2.5° | text A for the default 85 kg |
| `LocalPoint_DragHoldsInducedAndSection` | leave the induced part out |
| `LocalPoint_WaterAndDepthAreTheBriefs`: fresh, 22 °C, 0.6 m | density 1026.02, or depth 0.45 m |
| `Verdict_GlideWithoutTargetIsNotMet` | status "Met", or text F without "front wing alone" |
| `LocalPoint_LoadNamesThePersonsOwnKg`: rider 90 kg and gear 8 kg | the load divided by g, "98 kg"; or kg beside a load typed in newtons |
| `LocalPoint_EveryReasonHasWords`: each code a strip can give | a code in the text |
| `LocalPoint_CavitationStandsAtTheStatedTopSpeed`: 10 to 20 kn is screened at 20 kn at its own angle, in the brief's depth and water | the angle or the critical speed of the verdict's speed |
| `LocalPoint_CavitationTakesTheWorstOfTheStatedSpeeds`: a wing whose nose peak governs at its lowest stated speed | screen the top speed alone |
| `LocalPoint_AnAddedSpeedNeverSetsTheCavitationRow` | let the added middle speed set it |
| `LocalPoint_DepthIsStatedOrCalledAssumed` | 0.45 m without "assumed", or over a stated depth |
| `Verdict_CavitationWithoutAStatedSpeedOnlyInforms` | "Met" or "Gap", or one more counted target |
| `Verdict_CavitationNeverSaysNoneIsExpected`: each state | a sentence of today is kept |
| `Verdict_StatedTopSpeedReachesTheCavitationRow` | look for `max_speed` only |
| `Verdict_NobodysCavitationGoalIsNoTarget`: the default brief | "Met" or "Gap" against 28 kn |
| `StudioVerdict_FrontWingAloneStandsInEveryState` (Desktop): answered, C, H and I | say it in text F only |
| `StudioVerdict_AtMostThreeTexts` (Desktop), in each state | A beside each row, or B3 as its own line |
| `StudioVerdict_StillWorkingOnlyWhenAnotherSpeedIsTried` (Desktop) | show it by the clock alone |
| `StudioVerdict_EverySurfaceHoldsOnePoint` (Desktop) | one surface keeps 12.86 m/s, or the ledger lacks {lo} or {hi} |
| `StudioVerdict_ANewBriefReplacesTheEstimate` (Desktop), also by a setup answer | cache key without the brief |
| `StudioVerdict_TwoSpeedsAreNotCompared` (Desktop): `/analyze`, `/explain` ledger | print both drags |
| `StudioVerdict_WindowAnswersWhileItRuns` (Desktop), for all four calls, in the shape of `Controller_PromoteSlice_PreviewOffUiThread_WindowStaysResponsive`: 20 ticks or more, worst gap under 400 ms | work it out on the calling thread |
| `StudioVerdict_ANewerEditCancelsTheOlderRun` (Desktop): the older run ends cancelled and writes nothing | drop the key check, or the token |
| `StudioDecision_OldLocalDragIsNotShown` | the stored drag, L/D or glide status is printed |

## 8. Open

1. CN r4 has mended, in `4ca139e3`, that an older `/wing brief` hides later words. Its reader of record tries that on the range and the cruise member.
2. The build waits for the join of CN r4.

## 9. As built: where it differs from the text above

- **One lowest speed (Ruling 438, AW-04).** `WingLowestSpeed` gives the lowest speed at which the wing carries the stated load inside every limit of the method. The verdict and the goal scorecards of Studio and Compare take it. The card follows in CN r4c and the notebook in TV r3; until then the notebook's row says "Not computed in the notebook".
- **Targets that nobody stated judge nothing (AW-05).** This holds for the verdict, for its recap of the design target and for the goal scorecards. A default reads "(default)" and an inferred target "(inferred)". The two ends of a stated range are the person's own. A stated range of the area is judged by its two ends, not by the middle that the plan takes.
- **"Maximal stiffness" is a wish.** The 1.5 % is Workbench's own value, is named so, and judges no wing. A limit that was stated before stays.
- **The load of the scorecard is the load of the verdict.** A stated upper limit of the gear counts in full in both.
- **Computed, not Measured.** Rows without a target read "Computed".
- **The terms of the method** (Reynolds number, Ncrit) stand behind Details and not in the row of the flagged drag.
- **Pressure screen:** the row says how much of the available pressure is used, in per cent.
- **The assistant's rewrite** is refused when it holds a drag above the checked range without "computed, not validated" in the same sentence, or with a word beside it that claims a check. The local text then stands. The assistant's own lint refuses "validated" in any sentence, so today a rewrite never names such a drag.
- **The 28 kn of the old built-in brief** judges nothing in a project from before 2027: it is not known who stated it. `StoredBrief` is the one place for this rule; TV r3 adds the words of the person as evidence there.
- **Only a verdict with its screens is kept.** A run that is stopped between the two is worked out again.
