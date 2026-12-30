---
id: design-wing-candidate-tip-and-taper
title: "Design: a wing candidate answers the tip and the taper that the brief states"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - documents only (CN r3a); the build is CN r3b
tags: [wing, candidate, taper, tip, corner-radius, brief, council, recipes, report, persistence]
links:
  - { to: rulings, rel: implements }
  - { to: design-tip-corner-fillet, rel: depends-on }
  - { to: spec-rounded-wing-tips, rel: depends-on }
  - { to: architecture-multi-model-rigor-council, rel: depends-on }
  - { to: spec-multi-model-rigor-council, rel: relates-to }
  - { to: design-ai-guided-design-notebook, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
review-by: 2027-06-27
summary: >-
  The build-ready design that carries a stated taper limit, tip rounding, root chord and compact area from the prompt to every wing
  candidate, and gives each request one outcome in the report. It settles the seven rules of Ruling 407, one measuring function, one
  tip Reynolds floor, the order in which requests give way, versions, stored files, seven red-first checks and the build order.
---

# Design: a wing candidate answers the tip and the taper that the brief states

- **Status:** Proposed. Four lenses read it before any build: Computational geometry, Hydrodynamics, AI Systems, Data and Persistence. The author clears none.
- **Authority:** Ruling 407. Also Rulings 93 (minimum tip chord), 280 and 282 (flat tip edge), 284 (area of the rounded outline), 382 D1 (a Grok read of a floor), 405 D2 (what an older build does with a new file). No ruling changes here.
- **Tier:** T2. It changes a model contract and stored records.
- **Code read at:** `b96845ac`. A line with a file and a number was read, not run. *Calculated* marks arithmetic on formulas that were read; no product code ran. *Inferred* marks the rest. CN r2 changes some of these files first, so the build finds the code by name.
- **Short names:** `Strategist` is `OfflineWingStrategist.cs`; `Compiler` is `WingBriefCompiler.cs`; `Seeder` is `MultiSectionRecipeSeeder.cs`; `Extractor` is `StudioBriefExtractor.cs`; `SWV.Wing` is `StudioWorkspaceView.Wing.cs`; `Griller` is `InfeasibleParameterGriller.cs`.

**Why it exists.** The person who owns the product: *"i have continuosly asked in my test prompt for a tapered wing and rounded top (i.e. foil dsl round tip) yet i dont get either"*. Ruling 407 D1 holds the cause. No candidate can carry a rounded tip, "less than 20 %" is built at 19 to 38 %, and nothing says so.

**Not responsible for:** a change of FoilDSL or of Ruling 93; the shape of the leading edge against the trailing edge, the inflection and new outline families (step 2); the 3D solve, which meshes a rounded tip open (FR-200); accessibility.

## 0. The answers, in short

| Rule | Answer | Section |
|---|---|---|
| (a) | *Less than, under, below* give a strict limit; *no more than, at most* give `<=`; both hard. A candidate is sized at 95 % of the limit. A model may choose a taper inside the limit | 2 |
| (b) | One function measures the emitted source: the larger of corner chord and flat edge, over the root chord. The flat edge stands beside it. The Notebook keeps its stored meaning and gains the same check | 3 |
| (c) | One row for each request on each candidate: *met*, *overridden* or *not expressible yet*. The rows are derived from the final bytes | 4 |
| (d) | The request is two corner radii, `tipLeRadiusMm` and `tipTeRadiusMm`. The cap (`tipStyle`) is a different thing and stays open | 5 |
| (e) | One constant, 52,000, in Core, in the water of the brief. The Studio trigger at 55,000 and its jump to 0.28 go | 6 |
| (f) | Both are read. Limits never give way. First the area moves inside its stated range, then the root chord gives way, and a row says so | 7 |
| (g) | A recipe scales the tip and is then cut to 95 % of the limit | 2.3 |

**Two findings change the build.** The ruling does not name them.

1. **A corner radius on today's candidate would be almost invisible.** A blend may not start inboard of the last interior control point (`TipCornerMath.cs`, `MinParameter`). The seven-point rail of the Seeder puts that point 2.2 mm from the tip on a span of 840 mm. *Calculated:* the largest leading radius is 2.3 to 5.7 mm on seven of the eight families, and none fits on LowSweepHighCamber. A check for "radius above zero" would pass, and the wing would still look square. Section 5.3 moves the control points.
2. **The emitted area is not the area of the brief.** The Compiler derives the root chord with the fill factor of the four-point planform (`Compiler:104-107`, `RecipeSeeder.cs:68-72`). The Seeder uses seven points and eight families. *Calculated:* for 770 cm² asked, Tapered emits 641 cm², Bell 589 and LowSweepHighCamber 811. Nothing compares them. Section 7 closes this for a brief with requests.

## 1. Three things are called a round tip

| Words in the code | What it is | Does it answer *"rounded at leading edge, can be rounded at trailing edge as well"*? |
|---|---|---|
| `corners { leading r trailing r }` | A blend that rounds one corner of the outline, in plan view | **Yes.** It is the only one that can treat the two edges differently |
| `corners round` | Both radii derived, so that the flat edge is the minimum tip chord | No. It cannot say *required* for one edge and *optional* for the other |
| `tip rounded <ratio>` (`tipStyle`, `tipCapRatio`) | A cap across the thickness | No. The outline stays square (`AssistantResponseContract.cs:692-695`) |

## 2. The taper limit: rules (a) and (g)

### 2.1 Words and travel

| Words before the number | Stored as | Kind |
|---|---|---|
| less than, under, below, `<` | `taper: <= 0.2 hard @stated("Strict upper limit")` | strict limit |
| no more than, at most, up to, max, `<=` | `taper: <= 0.2 hard @stated` | limit |
| none ("tip chord 25 % of root"), about, around | `taper: ~ 0.25 soft(0.85) @stated` | target, as today |

The comparator `<` is not stored. The FoilReq tokenizer refuses it, so an older build could not read the text. The tag already carries such a nuance for `foil_mass` (`Extractor:193-197`).

**"Of the max chord" equals "of the root chord".** Every outline factor is 1 at the root and is clamped to 1 (`BuildOutlineChords`), so the root is the widest station of all eight families. The pattern accepts *root*, *max* and *maximum* (today: *root* only, `Extractor:312-319`). The measured value uses the root chord, and the row says so.

The value travels as one record, not as a bare number. Today `SWV.Wing:1272` passes the number and loses the comparator.

```text
WingGeometryRequests            one optional member on WingBriefRequest and on WingDesignBrief
  TaperLimit    { Value, Strict }?        TaperTarget   double?
  RootChordM    double?  (soft)           AreaRange     { MinM2, MaxM2, WishM2 }?
  AspectRange   { Min?, Max? }?           SpanLimitM    double?
  TipLeading    { Priority, RadiusMm? }?  TipTrailing   { Priority, RadiusMm? }?
  NotExpressible  list of request ids
```

`Priority` is `required` or `optional`. The compiler refuses a record that contradicts itself (a range with min above max) with `WING-BRIEF-INVALID`. A request that repeats a member of today is the authority: the compiler sets that member from it and refuses a difference, `WING-BRIEF-INVALID`. `TaperLimit` and `TaperTarget` are never both present. The member is absent when the brief states none of these.

### 2.2 The margin

A candidate is built at **95 % of the limit**: 19.0 % for "less than 20 %".

- The sizing is closed form and the goal seeker cannot move the tip corner (section 8), so numerical error does not need the margin.
- The margin makes the answer visible as *less than* at the precision of the report: 21.9 mm against 23.0 mm on a root chord of 115 mm. A margin of 1 % is 0.2 mm, which reads as "on the limit".
- A larger margin costs tip Reynolds number for no request.

### 2.3 Who chooses the taper

1. **A model** may give one optional field, `taper`. A value at or under 95 % of the limit is built as given; a larger one is built at 95 %. The taper row then names both numbers.
2. **Without the field**, the builder takes the smaller of the default taper (0.35, `Compiler:88`) and 95 % of the limit. So a loose limit such as 50 % does not widen the tip.
3. **A recipe** takes that taper times its scale (0.96 to 1.90), then the smaller of the result and 95 % of the limit. Recipes that differ only by the tip scale can now have the same tip; they still differ in outline, sections, arch and sweep.
4. **The floors come last** (section 6). When a floor is above the limit, the floor wins and the row says *overridden*.

## 3. One measuring function: rule (b)

`WingTipMeasure.Of(byte[] source)` in Core returns the root chord, the **corner chord**, the **flat tip edge**, both radii, the area and the aspect ratio. It is a thin reader over `TipCornerState.Of` (`Contracts.cs:88`) and `WingEstimates.From`. It adds no geometry of its own.

- **The limit is judged on the larger of corner chord and flat edge**, over the root chord. In every case calculated the corner chord was the larger; that is not proved. A sharp tip gives equal values.
- **What the limit does not see.** LowSweepHighCamber reads 19.0 % at the corner and 50.5 % at 95 % span (*calculated*). It holds the limit and still looks full. Whether the report also shows the chord at 95 % span goes to the Owner (D-8).
- **`FoilSource.RootAndTipChords` is not used for the limit.** It returns the flat edge when a corner is rounded: it reads `WingEstimates.Chord`, which evaluates the *effective* edges (`WingEstimates.cs:72-73`). `MultiFidelityGoalSeeker.cs:376` keeps it for Ruling 93, where the flat edge is the right value.
- **The area is that of the rounded outline**, as Ruling 284 rules for the Notebook. `WingEstimates.From` already integrates the effective edges.

**The Notebook.** It solves the *flat* edge to root chord × `taper` (`NotebookRecords.cs`, `WithFlatTipChord`). *Calculated* on a root chord of 113 mm:

| `taper` in the delta | LE / TE radius | Corner chord / root chord |
|---|---|---|
| 0.19 | 4 / 0 mm | 0.223 |
| 0.19 | 8 / 0 mm | 0.256 |
| 0.19 | 8 / 4 mm | 0.281 |

So a limit of 20 % that is met on the flat edge is broken on the corner. **The stored meaning of `taper` there does not change**, or every stored delta would rebuild to another hash. Instead `CandidateValidationContext` gains an optional taper limit, by the pattern of `HardMaxSpanMeters`. The materialized source is measured with `WingTipMeasure`. A candidate that breaks the limit is refused with `WING-TAPER-LIMIT` and both numbers, and the refusal reaches the model through the existing repair route. Nothing is clamped.

## 4. The outcome of each request: rule (c)

### 4.1 The record

**One row is one request on one candidate.** The rows are derived: `WingRequestOutcomes.Derive(requests, finalBytes, sizingNotes)` is a pure function. It runs after repair and after goal seeking. No code edits a row.

| Member | Meaning |
|---|---|
| `RequestId` | one of the ids below |
| `Outcome` | `met`, `overridden`, `not-expressible-yet` |
| `Asked`, `Built`, `Unit` | numbers in SI or a ratio; `Built` is null when not expressible |
| `Code` | null when met; else the rule that overrode it |
| `CornerChordM`, `FlatEdgeM` | on the taper rows only: both measured lengths; `Built` is the larger over the root chord |

| `RequestId` | Met when |
|---|---|
| `taper-limit` | the larger of corner chord and flat edge, over the root chord, is under the limit (or equal, for `<=`) |
| `taper-target` | within 5 % of the target |
| `tip-leading-corner` | the leading radius is at least 30 % of the corner chord |
| `tip-trailing-corner` | the trailing radius is above zero; an optional request that did not fit reads *overridden* |
| `root-chord` | within 5 % of the number after "around" |
| `area-range` | the measured area is inside the range, to 0.1 % |
| `area-wish` | the measured area is under the midpoint of the range ("the smaller the better") |
| `aspect-range`, `span-limit` | the measured value is inside the limit |
| `edge-leading-rake`, `edge-trailing-straight`, `edge-trailing-inflection` | never in step 1: *not expressible yet* |
| `tip-cap` | never in step 1: *not expressible yet*. The row exists only when the words name the tip style (D-1); the fixture does not |

| `Code` | Rule |
|---|---|
| `WING-TIP-RE-FLOOR` | the tip Reynolds floor (section 6) |
| `DSL-TIP-CHORD-MIN` | Ruling 93 |
| `DSL-TIP-CORNER-BOUNDS` | the radius does not fit |
| `WING-REQ-GAVE-WAY` | the order of section 7 |
| `WING-REQ-CHANGED-BY-REPAIR` | a council repair moved an edge |

**What is out of the list.** Rider mass, water, speeds, depth and fuselage are conditions of the analysis, not requests on the shape. The brief receipt shows them. The Studio passes no water today, so its receipt reads 15 °C although the prompt says 22 °C (`SWV.Wing:1259-1275`); FR-199 in ST r3 holds that.

**Residual.** The rule covers what the Extractor *reads*. The prompt also asks for a gull wing bend, three section phases and an Eppler derivative. The Extractor reads none of them; the models see them in the raw prompt only. Those requests can still be lost in silence. This goes to the Owner (section 13).

### 4.2 Where the rows stand

- `WingStrategyCandidateRecord.RequestOutcomes` and `WingGoalSeekCandidateResult.RequestOutcomes`: optional lists, not written when null. A candidate stored without rows reads *Not recorded*. Stored rows are never derived again.
- The council report: one new fact, kind `request-outcomes`, for each candidate that is measured. Facts are open JSON, so the typed report does not change. The card of `main` ignores the kind (`CouncilConvergenceCard.cs:84-330`: no branch matches it).
- `ProjectCouncilToGoalSeekReport` (`SWV.Wing:2093-2163`) builds new rows from the council report. It must copy the outcomes, or the Studio loses them after a council run.
- `WingCandidatePane` shows the rows of the selected wing under its detail line. The CLI prints them under each candidate.

### 4.3 Copy

| Number | Text |
|---|---|
| COPY-2100 | Your requests |
| COPY-2101 | Met: {request}. Asked {asked}, built {built}. |
| COPY-2102 | Changed: {request}. Asked {asked}, built {built}. {reason} |
| COPY-2103 | Not possible yet: {request}. |
| COPY-2104 | The tip stays at {floor} or wider, so the tip section stays inside the checked range of the section estimate at {speed} in {water}. Not a tested limit. |
| COPY-2105 | The tip must stay at {minimum} or wider (the larger of 5 mm and 2 % of the root chord). |
| COPY-2106 | This radius does not fit on the tip. |
| COPY-2107 | The limits on span, aspect ratio and area come first. |
| COPY-2108 | A council repair changed this. |
| COPY-2109 | Tip chord at the corners {corner}, flat tip edge {flat}. |

On `main` only the plan names a number of this range. CN r2 has the same range: the build checks which numbers it took and moves these up if needed.

## 5. The tip corners: rule (d)

### 5.1 Which words are read

| Words | Reading |
|---|---|
| "tip must be rounded at (the) leading edge" | leading, required |
| "can (may) be rounded at (the) trailing edge" | trailing, optional |
| "rounded tip(s)", "round tip", "rounded wing tip" | leading required, trailing optional |
| a radius with its edge, "8 mm leading edge tip radius" | that radius |
| `Tip style must be "rounded"` | as "rounded tip", with a `tip-cap` row that reads *not expressible yet*; see D-1 |

A negated form ("no rounded tip", "square tip") gives no request. The Extractor stores them as objectives, `tip_round_leading: hard @stated` and `tip_round_trailing: soft(0.5) @stated`. The objective block accepts any identifier, so an older build parses the text (`FoilReq2Parser.cs:513-553`); a new *envelope* key would be refused. The root chord is stored the same way, `root_chord: ~ 115 mm soft(0.85) @stated`, and so are the three edge lines. The build proves this with a parse test on the text.

### 5.2 Which layer carries what

| Layer | Members |
|---|---|
| Brief | `TipLeading`, `TipTrailing` (priority, optional radius) |
| Proposal `wing-strategy` | three optional numbers: `taper` [0.02, 1], `tipLeRadiusMm` [0, 200], `tipTeRadiusMm` [0, 200]. The two radii have the names and the range of the Notebook. `taper` here is corner chord over root chord, unlike the Notebook's flat edge; the description says so |
| Spec for the Seeder | `CornerLeMeters`, `CornerTeMeters`, as today (`MultiSectionWingModels.cs:44-47`) |
| Record of a candidate | the emitted source is the record. The two radii appear in the outcome rows, measured from it |

`tipStyle`, `tipCapRatio` and the shape word `round` are not in the proposal. No request of step 1 needs them, and a field that no request uses is a field without a consumer.

A model that leaves a radius out gets the default. A model that sends 0 against a *required* corner gets the default too, and the row says so. A radius that does not fit is cut to the largest that fits, with `DSL-TIP-CORNER-BOUNDS` in the row. This differs from the Notebook, which refuses: there the person sees and accepts one candidate; here a refusal would drop a whole wing for one number.

### 5.3 The size of a radius, and the control points

**Default radius:** leading 40 % and trailing 20 % of the corner chord, each limited to 95 % of the largest radius that fits (`TipCornerMath.MaxRadiusMeters`). The leading corner is set first, so the optional corner is the one that shrinks. The 5 % leaves room for the goal seeker, which moves the last interior control point.

**The control points.** With a corner request, the rails use a gentler clustering. The knot law is `1 - (1 - f)^e`; today `e = 3`.

| `e` | Last interior point, span 840 mm | Largest leading radius, eight families | Fill factor of Tapered |
|---|---|---|---|
| 3 (today) | 2.2 mm from the tip | 2.3 to 5.7 mm on seven; 0 on LowSweepHighCamber | 0.664 |
| **2 (every family of the fixture)** | 8.8 mm | 9.4 to 16.6 mm | 0.649 |
| 1 | 35.0 mm | 17.8 to 23.1 mm | 0.627 |

*Calculated*, taper 0.19, sweep 6°. **The builder takes the largest `e` of 3, 2, 1 at which the radii fit.** They fit when 95 % of the largest radius reaches the stated radius or, with none stated, 30 % of the corner chord on the leading corner and 15 % on a requested trailing corner. If none fits, `e = 1` stands and the row says `DSL-TIP-CORNER-BOUNDS`. A taper of 35 % needs 12 mm on the leading corner, so six of the eight families take `e = 1`. Every `e` keeps seven points, so the goal seeker's indices 3 and 5 still mean the same points. **A brief with no corner request keeps `e = 3` and its bytes.** The blend stays the one of `TipCornerMath`; there is no second geometry authority.

The arithmetic repeats the product's blend. It gives 13.34 mm for the flat edge of the A3 wing with radii of 18 and 30 mm, which is the value in `TipCornerSessionTests.cs:321`. For 18 and 10 mm it gives 32.79 mm where the specification prints 33.44 mm. The geometry lens finds the same 32.79 mm: the number of the specification is stale, and no test holds it. The first commit of the build measures the largest radii with the product code before it relies on this table.

## 6. One tip Reynolds floor: rule (e)

| Where today | Value | Water | After |
|---|---|---|---|
| `Strategist:180-184` | 52,000 | of the brief | **kept**; the constant moves to Core as `WingBriefCompiler.MinTipReynolds` |
| `SWV.Wing:477-481` | 55,000, then taper up to 0.28 | of the brief, 15 °C in effect | **removed**, with its receipt line 498-500 |
| `Griller`, `MinSafeTipReynolds` | 58,000 | its own viscosity, 1.05e-6 | reads the Core constant and the water of the brief |

- **Why 52,000.** It is the floor that acts on the geometry. It stands 4% above the polar admission bound `AdmittedReMin` = 50,000, so the tip section can be scored. A separation or stall threshold would need its own cited polar. 55,000 and 58,000 have no better source.
- **The jump to 0.28 goes.** It acts only on a *stated* taper, since the default is 0.35. It takes a limit of 20 % to 28 % where the floor needs 12 mm, about 10.5 %.
- **The clamp is no longer silent.** Its effect is the taper row with `WING-TIP-RE-FLOOR`.
- **The formula is unchanged:** floor = 52,000 × ν / first speed, and never under Ruling 93. The floor acts on the corner chord only, never on the flat tip edge.
- The Studio and the Griller change their constant, so Ruling 382 D1 asks for a Grok read. **It is done: sound with changes, and the changes stand here.** A new way to score a strip (D-9) would need another.

## 7. The root chord, the area and the order: rule (f)

**What is read.** "Root chord around 115mm" gives a soft 115 mm. "The smaller the better" joins the compact pattern, so 700 to 900 cm² gives a wish of 770 (`Extractor:275`). The two ends of an area range are also kept, as two hard constraints after the wish. `FindConstraint` returns the first match, so today's readers still see the wish.

**The pinned asserts.** Two asserts in `StudioCoreTests.cs` hold 700 cm² for "between 600cm2 and 800 cm2 the smaller the better". Both become 670 (600 + 0.35 × 200). That is right: 700 is the midpoint, so the words "the smaller the better" had no effect.

**The order.** One Core function, `WingCandidateSizer`, sizes each candidate for its own outline family. It runs only when the brief has requests.

1. Limits never give way to a wish: span, both aspect limits, the area range, the taper limit. The sizer stays 0.5 % inside span and aspect limits.
2. The root chord is held, and the span is chosen for the wished area.
3. If a limit binds, the **area moves inside its stated range**.
4. If the range ends, the **root chord gives way**. Its row reads *overridden*, `WING-REQ-GAVE-WAY`, when it leaves the 5 % band.
5. If two limits contradict each other, the brief is refused with `WING-BRIEF-INVALID` and the two names. No candidate is built.
6. Only a named floor (section 6 or Ruling 93) overrides a limit, and only the taper limit.

The area is the measured area of the emitted outline. The sizer settles to 1e-9 of the target area in at most six secant steps, as the Notebook does (`AreaTolerance`, `AreaSteps`), and refuses with `DSL-NOT-ASSESSED` if it does not settle.

### 7.1 The fixture, by hand

*Calculated.* Limit 20 %, wish 770 cm², root 115 mm, first speed 10 kn.

| Family | Span | Area | AR | Root | Corner chord | Radii LE / TE | Flat edge |
|---|---|---|---|---|---|---|---|
| Tapered | 875 | 700 | 10.94 | **123.2 (+7 %)** | 23.4 (19.0 %) | 9.4 / 4.7 | 10.6 |
| Elliptical | 815 | 778 | 8.54 | 115.0 | 21.9 (19.0 %) | 8.7 / 4.4 | 15.5 |
| Bell | 875 | 700 | 10.94 | **135.8 (+18 %)** | 25.8 (19.0 %) | 9.5 / 5.2 | 11.1 |
| ReflexHighAspect | 833 | 770 | 9.02 | 115.0 | 21.9 (19.0 %) | 8.7 / 4.4 | 14.5 |
| LowSweepHighCamber | 820 | 788 | 8.54 | 115.0 | 21.9 (19.0 %) | 8.7 / 4.4 | 17.0 |
| SweptInflectedSurf | 878 | 770 | 10.02 | 115.0 | 21.9 (19.0 %) | 8.7 / 4.4 | 11.0 |
| StraightMedian | 888 | 770 | 10.24 | 115.0 | 21.9 (19.0 %) | 8.7 / 4.4 | 13.6 |
| MoustacheSurf | 875 | 700 | 10.94 | **130.2 (+13 %)** | 24.7 (19.0 %) | 9.3 / 4.9 | 10.9 |

Lengths in mm, area in cm². The floor is 12.0 mm at 15 °C and 10.1 mm at 22 °C; Ruling 93 gives 5 mm. **No floor binds on the corner chord; the flat edge is 8.7 to 11.1 mm on four families.** The four are Tapered, Bell, SweptInflectedSurf and MoustacheSurf. The range is for one common size, 840 mm by 115 mm; at the sizes of the table it is 10.6 to 11.1 mm. That is under the 11.6 mm the polar admits at 10 kn and 15 °C. The strip scoring refuses a wing for any strip without drag. Commit 1 measures this; no radius is cut for it. Strips in a corner blend are already not judged (`ProductWingMethod.cs:90-94`), yet a missing drag value there refuses the wing (`Loads.cs:75`): D-9. Every family holds the taper limit and the rounded tip. The fixture is feasible in geometry.

**Not known: feasibility in hydrodynamics.** The Studio raises the first speed to 11 kn (`BracketSteadyTrim`), with the area of the brief. At 11 kn the lift coefficient is 0.76 at 770 cm² and 0.84 at 700 cm². Load 98 kg, 15 °C. At 10 kn: 0.92 and 1.01. The Studio's own trigger is 0.82. So Tapered, Bell and MoustacheSurf may be ruled out at the first speed. The goal seeker decides that in the build. The goal seeker has no stall screen. If no candidate is feasible, the round returns to the Owner with the numbers, and no floor moves.

**The Reynolds ceiling.** At 20 kn a 113–115 mm root in 22 °C seawater is about 1.16–1.18×10^6, above the admitted ceiling of 1×10^6. At 19 kn a root above 121.7 mm crosses it at 15 °C. The three raised roots of the table are above it. A strip above the ceiling has no drag, so the scoring refuses those wings (`StripCoupler.cs:69`). Commit 1 measures this too.

**Loading across the span** (*estimates*, lifting line and Schrenk). Tapered, Bell and MoustacheSurf at taper 0.19 peak near 80% semi-span at 1.1 to 1.3 times the wing lift coefficient and need about 1.5–2.5° washout; the recipes carry about 0.3–0.6°.

## 8. The paths and the clamps

### 8.1 Every path from a brief to a candidate

| # | Path | Where | After |
|---|---|---|---|
| P1 | Recipes (T1) | `Strategist:79` | sizer, limit, radii, outcomes |
| P2 | Own key (T2) | `ByokWingStrategist.cs:135` | same; three optional fields |
| P3 | Own key, recipes that fill or replace | `ByokWingStrategist.cs`, `FallbackReport` | as P1 |
| P4 | Council, a model's wing (T3) | `CouncilComputeBarrier.cs:308-317` | as P2 |
| P5 | Council, offline fallback | `MultiModelRigorCouncil.cs:1496-1510` | as P1 |
| P6 | Council repair that recompiles | `CouncilComputeBarrier.cs:283-306` | as P4; the parent's `taper` and radii are kept |
| P7 | Council repair on a channel | `CouncilComputeBarrier.cs:319-347` | can move the tip control point. Root and tip chord are read again from the bytes (today they stay stale), and the outcomes are derived again. A repair that breaks the taper limit is refused |
| P8 | Goal seeker, rail moves | `MultiFidelityGoalSeeker.cs:752-753` | **justified:** it moves points 3 and 5 of 0 to 6, so the corner chord cannot change. A trial whose blend no longer fits is refused by the geometry check. The outcomes are derived from the final bytes |
| P9 | Notebook delta | `NotebookRecords.cs` | the optional limit of section 3 |
| P10 | Griller, revised request | `Griller:919-930` | carries the requests; today it drops them and the water |
| P11 | Studio, "Re-run with suggested feasible envelope" | `SWV.Wing:205-224` | today a command line that drops the requests; it re-runs the stored request with the larger area |
| P12 | CLI `wing` | `WingGoalSeekVerb.cs` | the prompt text is not extracted. New flags `--taper-max`, `--tip-le-radius-mm`, `--tip-te-radius-mm`, `--root-chord-mm` fill the record. A prompt with no flags prints that it was not read for limits |
| P13 | Optimize workspace | `OptimizeWorkspaceView.axaml.cs:169` | **justified:** it takes the taper of the open wing, not a request |
| P14 | `/seed` and Setup | `BuildSeedCommand` | **justified, not in this round:** one seeded wing and no candidate. *Inferred:* not opened past the command |

The Catalog (`WingfoilOutlineCatalog.cs:450`) starts from a preset. **No brief reaches it.** A brief reaches only its sizing prior and its name match.

### 8.2 Every clamp between the brief and the geometry

| # | Clamp | Where | After |
|---|---|---|---|
| C1 | tip chord to [floor, root] | `Strategist:184` | **reported**, taper row |
| C2 | recipe scale on the tip | `Strategist`, recipes | **reported** when the limit cuts it |
| C3 | root thickness to [6.5, 16] % | `Strategist:159` | **reported** on the brief receipt when it acts |
| C4 | middle thickness to [6, 15] % | `Strategist:164` | **justified:** no request names the middle |
| C5 | washout to [-5, 1]° | `Strategist:168` | **reported** on the brief receipt when it acts |
| C6 | washout to [-6, 2]° | `Compiler:190` | **reported**, as C5 |
| C7 | root thickness to [6, 18] % | `Compiler:193` | **reported**, as C3 |
| C8 | catalogue thickness ranges | `Strategist:154-156` | **justified:** the source is a section, not a request |
| C9 | taper in the fill factor | `RecipeSeeder.cs:68-72` | **justified:** the Compiler refuses the same range first |
| C10 | taper up to 0.28 | `SWV.Wing:477-481` | **removed** |
| C11 | speeds moved for trim | `SWV.Wing:1359-1377` | **justified:** the receipt already says it |
| C12 | taper to [0.14, 0.65] | `Griller:246` | **reported** in the plan text |
| C13 | suggested taper at least 0.28 | `Griller:427-430` | a suggestion stays under a stated limit |
| C14 | taper to [0.16, 0.65] on apply | `Griller:719` | as C13 |
| C15 | taper of a named preset | `Griller:843` | as C13 |
| C16 | outline factor to [0, 1] | `BuildOutlineChords` | **justified:** no family leaves the range |

C3 and C5 to C7 act on requests that already have a field. Their receipt line is one warning in the brief, with both numbers.

## 9. Versions and the eval

| Contract | Today | After | Why |
|---|---|---|---|
| OPEN template | `council-open/2` | `council-open/3` | it names the three fields, the limit and the required corner |
| COLLABORATE template | `council-collaborate/1` | `council-collaborate/2` | it returns the same proposal kind |
| DISCONFIRM, CONVERGE | `/1` | unchanged | their text and fields do not change |
| Packet | `cfdw-council-packet/2` | unchanged | the brief gains one field, `requests`, only when present |
| `wing-strategy` proposal | no version of its own | three optional fields | expand only |

The contract rules say: no `tipStyle` or `tipCapRatio`; a rounded tip is the two radii. The raw prompt reaches the models, so its own words could lead one to send either field.

The template also says that the taper column of the benchmark outlines (0.26 to 0.30) is information and that a stated limit comes first.

- **An own-key reply recorded before** has none of the fields. It still validates, and the builder fills the values. A brief without requests gives it the same bytes as today.
- **A new reply in an older build** is refused with `extra-field:taper`. Nothing is stored.
- **Numbers in a summary.** A numeral that is absent from the shared context withholds the proposal (`ValidateWingStrategy`, AI-03). So the shared context states the limit, the built taper and the radii when requests exist. That does not cover a taper that the model chose itself, and `FindUnsupportedNumeral` allows context numerals only (`AssistantValidators.cs:1148-1170`). A numeral equal to a validated numeric field of the same proposal is grounded.
- **Consumers.** `AssistantContractInventory` names `ByokWingStrategist.StrategizeAsync` for each of the three fields, and `CouncilComputeBarrier` reads them through the same call.
- **Eval cases to add:** (1) a limit of 20 %, a reply with `taper` 0.18 and a leading radius: shown; (2) the same brief, a reply with `taper` 0.30: shown, built under the limit, row names both numbers; (3) a reply with `tipStyle:"rounded"`: refused; (4) a brief with no requests and an old reply: shown; (5) a reply whose summary names its own 0.18: shown; (6) a limit of 20 %, a reply with `taper` 0.195: shown, cut to 0.19, and the row names both numbers.
- **What a replay fixture holds.** Recorded replies, written by hand, and no live call. The own-key fixture is one `wing-strategy` reply with `taper` and a leading radius. The council fixture is the replies of the four stages, with two model wings: one gives the three fields and one leaves them out, so both routes are read. The replay handler fills in the packet hash. The measured rows come from `ReplayMeasurer` and are declared, not physics.
- **Follow-up:** new eval cases break the stored eval receipts under V3 (`AssistantEvalSuite.cs:430-433`). The build says so and does not rewrite a receipt.

## 10. Stored files

| Record | Change | A file stored before | The build of `b96845ac` with a new file |
|---|---|---|---|
| Brief | optional `requests` | opens, equal bytes, equal hash | see below |
| Strategy report | brief as above; optional outcomes | same | see below |
| Goal-seek report | same | same | see below |
| Council report | facts of a new kind; the brief inside gains `requests` | same | refuses with `WING-ARTIFACT-INVALID` when `requests` is present: unknown typed members are disallowed (`WingCouncilReport.Read`) |
| FoilReq text | known keys and free objectives | same | reads it; the new objectives have no effect |
| Project file with a Notebook delta | none | same | reads it |

**The hash.** `requests` enters the payload of `ComputeBriefBlake3` only when present, as the water does (`Compiler:255-261`). The outcomes do not enter a hash: they are derived from the brief and the source, which are already in it.

**A silent loss, and the control.** The CLI reader does not refuse unknown members, so the base build would read a brief with `requests`, drop the limit and build a wing over it. It does refuse any `schemaVersion` other than 1, with `WING-ARTIFACT-INVALID`. So a brief, strategy or goal-seek file **with requests is written with `schemaVersion` 2, and one without stays at 1**. The new build reads 1 and 2. A file is not migrated. `CurrentSchemaVersion` stays 1, also in the hash payload (`Compiler:241`); the version is chosen for each file.

## 11. The checks, each red on `main` first

The fixture is `tests/fixtures/wing-brief/human-prompt-2026-12-30.txt`: one copy, LF, the full prompt, read by the Core, Analysis and Desktop tests. The example weights stay. The two older prompts stay where they are:

- `TestSurfBrief` (25 % of root) now reads a strict limit of 0.25, both corners, the three edge lines and 670 cm²; it builds at 23.75 %. It states no root chord.
- The brief near line 1755 (50 % of the *max* chord) now reads a strict limit of 0.50, two edge lines and 670 cm²; the taper stays at the default, 0.35. It asks for no rounded tip and gets none.

| # | Name | Project | Red on `main` because | Planted fault after the build |
|---|---|---|---|---|
| 1 | `Studio_HumanPrompt20261230_ReadsLimitTipRootAndCompactArea` | Core | taper is soft, no tip, no root chord, 800 cm² | make the taper line soft |
| 2 | `WingRequests_HumanPrompt_EveryCandidateIsRoundedAndUnderTheLimit` | Analysis | no corner on any candidate; 19.2 to 38 % | build at the limit; or hold the knot law at 3 |
| 3 | `WingDesign_WingStrategy_TipFieldPassesChangesBytesAndHasAConsumer` | Analysis | `extra-field:tipLeRadiusMm` refuses the proposal | drop the radius at the call of the builder |
| 4 | `WingRequests_LimitOf8Percent_FloorIsReportedWithBothNumbers` | Analysis | no outcome record exists | remove the row |
| 5 | `WingRequests_HumanPrompt_EveryReadRequestHasOneOutcome` | Analysis | no outcome record exists | leave one request out of the list |
| 6 | `WingDesign_StoredFiles_OpenWithEqualBytesAndHash` | Core | its second half: a brief with requests has no version 2 and no distinct hash | add `requests: null` to the payload |
| 7 | `WingCouncilBenchmark_Replay_ChangesOnlyTheNamedPacketFields` | Analysis | the OPEN version is still `/2` | write an empty `requests` into the packet |

**Counts, so that an empty list cannot pass.**

- Check 2 measures 3 recipes, 3 wings of an own-key replay (one from the reply, two recipes) and 2 model wings of a council replay: **8 sources**. Each has a leading radius of at least 30 % of its corner chord, `LeadingBlendMeters` above zero, and the larger of corner chord and flat edge under 20 % of its root chord. "Above zero" alone would accept a radius of 2 mm.
- Check 5 expects **11 rows on each of the 8**: `taper-limit`, two corners, `root-chord`, `area-range`, `aspect-range`, `span-limit`, three edge lines, and `area-wish`. The three edge lines read *not expressible yet*.
- Check 4 pins the water (15 °C) and the speeds (10, 15, 20 kn), because at 22 °C and 11 kn the floor is only 0.5 mm above the wish. *Calculated:* the wish is 8.7 mm and the floor 12.0 mm, so the tip stands at 12.0 mm, about 10.5 % of a root chord of 115 mm. Each row gives `WING-TIP-RE-FLOOR`, 8 % asked and the built value.
- Check 6 uses files written by `b96845ac`: a brief, a strategy report, a goal-seek report and a council report without requests, a brief with other water, and a project with wing FoilReq text. The build of `b96845ac` is also run on each new file, and on a FoilReq text with three `target_area` lines; the receipt gives what it does with each.
- Check 7 compares each packet of B1 to B5 field by field. The expected differences are the version of the OPEN and the COLLABORATE template, their text, and the prompt hashes that follow from them. Candidate bytes and the brief hash are equal.

**An eighth check, for the seam:** `StudioWing_HumanPrompt_RequestsReachEveryCandidate` (Desktop). It types the prompt and reads the outcome rows of the pane. It is red until the ST lines have changed.

**The sentence for GV:** *a stated request of the brief has no field in what a candidate can say, or a rule overrides it, and nothing says so.* Checks 4 and 5 are its control.

## 12. The build, CN r3b

It starts when this slice has cleared and CN r2 has joined. The red checks of commit 1 turn green in the commit that the table names; a red check does not join.

| # | Commit | Files |
|---|---|---|
| 1 | The fixture and checks 1 to 7, red, with their output in the receipt. A measurement with the product code of the largest radii, and of the strips that the scoring refuses at the flat edge | `tests/fixtures/wing-brief/**`, the Core and Analysis tests |
| 2 | Requests record, brief, hash, version 2, the one floor constant (check 6) | `WingBriefModels.cs`, `WingBriefCompiler.cs`, `WingReportModels.cs` |
| 3 | `WingTipMeasure`, the knot law for corners, `WingCandidateSizer`, `WingRequestOutcomes` | new files in `Core/WingDesign`, `MultiSectionRecipeSeeder.cs` |
| 4 | Limit, radii and outcomes in every builder; repairs read the bytes again (checks 2, 4, 5) | `OfflineWingStrategist.cs`, `ByokWingStrategist.cs`, `CouncilComputeBarrier.cs`, `MultiModelRigorCouncil.cs`, `MultiFidelityGoalSeeker.cs` |
| 5 | Three proposal fields, inventory, templates, packet, eval cases (checks 3, 7) | `AssistantResponseContract.cs`, `AssistantValidators.cs`, `AssistantContractInventory.cs`, `AssistantEvalSuite.cs`, `CouncilContextPacketBuilder.cs` |
| 6 | CLI flags and the printed rows | `WingGoalSeekVerb.cs` and its tests |
| 7 | The Notebook limit and the Griller | `CandidateIntentValidator.cs`, `NotebookRecords.cs`, `InfeasibleParameterGriller.cs` and their tests: **on loan** |
| 8 | The Extractor and the Studio (check 1, the Desktop check, the two asserts at 670) | `StudioBriefExtractor.cs`, `StudioCoreTests.cs`, `StudioWorkspaceView.Wing.cs`, `WingCandidatePane.cs`, `StudioCopy.cs`: **on loan from ST** |

**The seam.** Ruling 407 lends the Extractor and lines 469-500 and 1259-1275 of `SWV.Wing`. Four more places are needed: 205-224 (P11), 1233-1246 (the span passed must be the stated limit, since the sizer now chooses the span), 2093-2163 (the outcomes) and the pane with its copy. If an ST build holds the files, commit 8 becomes a seam row of ST r3. All new members are optional, so commits 2 to 7 are green alone, and check 1 then travels in the receipt with the Desktop check. **Step 1 is reported to the person as done only when the prompt passes through the Studio.**

**Telemetry.** Each compile emits one event with the count of requests by outcome and the codes. It holds no prompt text.

## 13. Open points

### 13.1 Decisions this document does not make

Each row is a **DECISION NEEDED** for the Owner.

| # | Question | Fallback, used above |
|---|---|---|
| D-1 | Does `Tip style must be "rounded"` ask for the outline, the cap, or both? In the contracts that name means the cap | the outline corners; the cap stays open and its row reads *not expressible yet* |
| D-2 | Are both ends of a stated area range limits? The aspect range of the same prompt is hard. If yes, the same words give a new brief, so an old hash is not reproduced | yes |
| D-3 | `Core/Notebook/**` and `Core/Explain/**` have no owner in the plan. Who lends them for commit 7? | CN r3b takes them on loan; else commit 7 is a row of its own |
| D-4 | The extra ST lines of section 12 | on loan with the two regions |
| D-5 | The area error for a brief with **no** requests (589 to 811 cm² for 770) stays, to keep bytes and hashes. This is more than backlog: Bell at 589 cm² needs a lift coefficient of 0.99 at 11 kn, with 0.76 shown | none decided; the error stays until the Owner answers |
| D-6 | Requests that the Extractor does not read (gull bend, section phases, Eppler) stand only in the raw prompt and get no outcome row | a backlog row beside step 2 |
| D-7 | The design drops `tipStyle` and `tipCapRatio`, which Ruling 407 rule (d) names for reuse. And is a bare "round tip" the corner mode `round` (Ruling 407 D1) or the two radii? | the two radii; neither cap field in the proposal |
| D-8 | Does the chord at 95 % span stand beside the taper row? | not shown |
| D-9 | How is a not-judged blend strip under the admitted range scored? It is a formula change, so it needs a Grok read. **Before CN r3b** | scoring stays as today; commit 1 measures how many wings it refuses |
| D-10 | The Reynolds ceiling: at 22 °C a 115 mm root passes it above 16.95 kn, so the Studio would cut 20 kn to 16.0 | the speeds are cut as today |
| D-11 | A root ceiling and a lift floor on area in the sizer. Slender families land at 700 cm², a lift coefficient of 1.01 at 10 kn; 0.82 needs 863 cm² at 10 kn | neither is built |
| D-12 | No cited source exists for a physical limit of the tip. Is one wanted? | 52,000 as the admission bound only |
| D-13 | The stale numbers of `docs/specs/rounded-wing-tips.md`: 33.44 (32.79 calculated) and 48.10 (46.55 calculated). Who corrects them? | the specification is unchanged |

### 13.2 For the lenses

- **Computational geometry:** the knot law of section 5.3; the 30 % threshold of check 2; the largest radii are calculated, not measured.
- **Hydrodynamics:** 95 %; 52,000 against 55,000 and 58,000; the order of section 7 raises the lift coefficient of slender families; the words of COPY-2104. Its veto stands until it has read the texts of this round.
- **AI Systems:** a value over 95 % of the limit is cut and reported, not refused; the six eval cases.
- **Data and Persistence:** version 2 only for a file with requests; outcomes outside the hash.

### 13.3 What was not checked

Nothing was built or run. The hydrodynamic feasibility of the fixture and the full body of `/seed` are not known. `assume:` no reader rejects an unknown objective key. The parser and the validator were read and do not; the parse test of commit 8 confirms it. If it is false, an older build cannot open a session with the new text.

## Status and next action

Proposed. The four lenses and a Grok read are in, and their texts stand here. Next: the hydrodynamics lens reads this round, the Owner answers section 13.1, then the Coordinator writes the contract of CN r3b from section 12.
