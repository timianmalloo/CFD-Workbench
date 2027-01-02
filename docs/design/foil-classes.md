---
id: design-foil-classes
title: "The class of a foil, and the card after a failed mesh"
type: design
status: proposed
owner: "@m1-classes"
phase: "Wave 9, step M1, round 1: the specification"
tags: [openfoam, 3d-wing, structured-mesh, mesh-gate, resilience, fr-369, fr-374, fr-375]
links:
  - { to: proposal-mesh-strategy-openfoam-su2, rel: implements }
  - { to: proof-wing-family, rel: depends-on }
  - { to: proof-foil-classes, rel: depends-on }
  - { to: design-cfd-run-pipeline, rel: relates-to }
  - { to: coordination-continuation-2027-01-01, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  Each foil gets exactly one class from its own geometry before anything is meshed. The class names the mesher that is proven for it, or none.
  Every limit is read off a measured wing or is the mesher's own constant. A mesh that fails, or that is not the drawing, shows a card with one
  best next step. All 88 family wings are classified, and the 57 kept as drawn today keep their mesher.
---

# The class of a foil, and the card after a failed mesh

**Status: proposed.** Round 1 of M1 (FR-374, FR-375, and the corner of FR-369), third version after the second read. No product code exists. The Owner has answered (Rulings 457 and 458,
section 10). The three meshes of section 13 are judged: one holds. Round 2 starts when the reader has passed this page.

**Result.** Ten classes cover every foil. The 88 family wings fall into eight of them, each wing into one. The 57 wings that are meshed as drawn today are all in the two
classes that keep today's mesher. The rules and the table are reproduced by `docs/proof/foil-classes/run.sh`, which makes no mesh.

Three words are used strictly here:

| Word | Means |
|---|---|
| **Meshed as drawn** | Passes the unchanged mesh gate at a first cell of 1.40 um, and stays within 0.3 mm of the drawing, as `docs/proof/wing-family` counts it |
| **Proven mesher** | At least one wing of the class was meshed as drawn by it. It says nothing about forces |
| **Solved** | A solve on such a mesh has met its stop. Stated separately, because it is rarer |

## 1. What is measured

All of it comes from the accepted foil definition, through the product's one placement rule. No mesh is needed.

| Measure | How |
|---|---|
| Outline slope | The larger \|dx/dy\| of the two edges over the last 10 % of the half span, at the mesher's own nine stations (`MaxOuterPlanformSlope`) |
| Tip face share | Length of the flat tip face over the largest chord |
| Tightest turn | The shortest length of outline, tip face included, over which its direction turns by 45 degrees. A sharp corner gives 0 mm. 45 degrees is half the turn from a straight edge into the tip face. Read over the last 60 mm, or over the whole half span where that is shorter |
| Cap | `tip rounded` in the definition |
| Front angle | The steepest angle of the height curve (`dihedral`) against the horizontal, over the span |
| Front corner | The jump of that angle at a knot of the height curve, read on both sides of the knot. Curves are read at 2,001 places, so a bend narrower than 1/2000 of the half span can be missed |
| Thickness | The least and the greatest value of the `thickness` curve, over the whole half span |
| Tip thickness in mm | Tip chord times thickness at the tip. Used only for a tip chord under 48 mm |

## 2. The classes

The rules are asked from the top. **The first one that holds is the class.** The last always holds, so no foil is without a class, and no foil has two.

| # | Class | The rule | Mesher | Wings | Evidence |
|---|---|---|---|---|---|
| 1 | **Not a loft** | The shape is no set of placed sections: an import whose distance from the loft fitted to it is flagged by `WingShapeRule` | None | none in the family | None. The app imports sections only, so no foil can get this class today. M4 tries one mesher |
| 2 | **Corner in the front view** (gull with a kink, polyhedral) | Front corner > 0.0261 degrees | None | none in the family | None. The polyhedral curve of the gull proposal measures 9.1 degrees and lands here; its smooth gull measures 0.001 and is a plain tip |
| 3 | **Closing tip** | Slope > 0.55, and for at least **one** wing of the list in section 3: tip face share no larger, and tightest turn no shorter, than that wing's | Closing-tip blocks (M2, not in the product) | 2 / 0 / 0 | Three wings of one outline, and one trial wing of another (section 13), meshed 0.04 mm off, on branch `8w/ms-r4-closing-tip`. No solve is known here |
| 4 | **Cornered tip** | Slope > 0.55, and not closing | None | 16 / 10 / 0 | Today's mesher squares all 16 off by 0.7 to 6.5 mm. The closing-tip blocks fail on Bell, Tapered and Elliptical |
| 5 | **Rounded cap** | The tip is `rounded` | None | 3 / 3 / 0 | Today's mesher leaves the cap out: 1.1, 4.3 and 8.6 mm |
| 6 | **Steep winglet** | Front angle > 45.0000 degrees | None | 2 / 0 / 0 | 70 degrees: over 3,600 faces that cannot be used |
| 7 | **Thin section** | Least thickness < 0.090000; or tip chord < 48 mm and tip thickness < 5.2800 mm | None | 3 / 0 / 0 | 7 % fails; tips of 3.60 and 4.31 mm fail |
| 8 | **Thick section** | Greatest thickness > 0.150000 | None | 1 / 0 / 0 | 18 % fails |
| 9 | **Winglet** | 19.2438 < front angle <= 45.0000 degrees | Today's | 2 / 2 / 2 | Meshed as drawn. Its cells lean by 47 and 63 degrees, warnings at 35 and 30. Not solved |
| 10 | **Plain open tip** | None of the above | Today's | 59 / 55 / 55 | Meshed as drawn: 55 meshes, no solves. Solved is the example wing of the app, which is of this kind (FR-057, FR-077). None of the ten in section 7 that lean is known to be solved |
| | | | **Sum** | **88 / 70 / 57** | |

"Wings" is the count in the family at 1.40 um: all / pass the gate / meshed as drawn.

**Two classes were added to the list of the contract.** *Cornered tip*: without it the eight recipe outlines have no class, for their tips neither stay open nor close. *Steep winglet*:
the winglets of 45 degrees are among the 57 and the ones of 70 degrees fail on over 3,600 faces, so one class could not name one mesher. Thin and thick are two classes for the same
reason: their foil edits are opposite.

**What the person can do**, by class:

| Class | Mesher that may be recommended | Next step when that does not help | Change to the foil |
|---|---|---|---|
| Not a loft | None | Nothing is offered (Ruling 460). The card says that the route is not qualified: with the settings of the product snappyHexMesh grew no layers in one trial | None that keeps the shape |
| Corner in the front view | None | Make the change, then Run | Replace the corner by a smooth crest (a double knot for a triple one) |
| Closing tip | From M2 the closing-tip blocks, if section 4 allows it. Until then none | Check one section in 2D | Not needed |
| Cornered tip | None | Check one section in 2D | For one of the eight recipe outlines there is one (Swept, section 9), once its mesher is in the product. For the others no single change does |
| Rounded cap | None | Make the change, then Run | Set the tip to open |
| Steep winglet | None | Make the change, then Run | Bring the front angle to 19.2 degrees or less. 45 degrees would mesh, but is held (section 7) |
| Thin section | None | Make the change, then Run | Raise the thickness to 9 %, or a narrow tip to 5.28 mm |
| Thick section | None | Make the change, then Run | Lower the thickness to 15 % |
| Winglet | Today's, and held where its mesh leans (section 7) | Check one section in 2D | Bring the front angle to 19.2 degrees or less |
| Plain open tip | Today's | Check one section in 2D | None is known: why four of the 59 fail is not tied to one measure |

**Each class differs from every other in its mesher or in its next step** (Ruling 457, D1); "make the change" counts as the change that it names. `classify.py` compares all pairs and is red
when two are alike. Where the change is not offered, the next step is one section in 2D.

A change is offered only when the changed foil is classified again and lands in a class with a recommended mesher **and with everything in "also" covered** (section 4). The next step depends on how far the
attempt came, too: section 8.

## 3. Where each limit comes from

**The value compared is not the value shown.** The rule uses the first column of numbers and nothing else. The screen shows the second.

| Limit | Compared | Shown | Set by | First failure beyond it |
|---|---|---|---|---|
| Outline slope | 0.55, unrounded | 0.55 | The mesher's own constant, `SteepTipSlopeThreshold` | 0.555 (`slope-le0.555`, `slope-te0.555`) |
| Tip chord that counts as narrow | 48 mm, unrounded | 48 mm | The mesher's own constant, `NarrowTipChordMeters` | It is no limit alone: 43.97 mm passes |
| Closing tip | The list below, wing by wing | The numbers of the one wing | The wings that the closing-tip mesher has meshed as drawn | Tapered, Bell and Elliptical as drawn; FOIL1 with Round tip by one face (tip face 0.057148, turn 6.7911 mm) |
| Front corner | 0.0261 degrees | 0.03 degrees | The largest reading on the 88 wings, which have no corner: the noise of the measure | Not tried |
| Front angle without a winglet | 19.2438 degrees | 19.2 degrees | `crest8` | None failed. Above it nothing was measured up to the 45-degree winglets |
| Front angle of a winglet | 45.0000 degrees | 45 degrees | `winglet-45`, `winglet45` | 70 degrees |
| Least thickness | 0.090000 | 9 % | `thickness9` and survey wings | 7 % |
| Greatest thickness | 0.150000 | 15 % | `thickness15` | 18 % |
| Least tip thickness of a narrow tip | 5.2800 mm | 5.28 mm | `tip44` | 4.3110 mm (`chord47.9-t9`) |
| Fit of an import | `WingShapeRule.Flagged`, called and not copied | 0.3 mm | The one rule of the product. The classifier holds no second number. The product calls that size a default without a source. **How a whole shape is fitted is not specified**; it comes with the import | Not tried |

**The closing-tip mesher has no limits. It has a list of wings that it was shown on:**

| Shown wing | Tip face share, at most | Tightest turn, at least | Slope, at most | Thickness | Tip thickness, at least | Front angle, at most | Cap |
|---|---|---|---|---|---|---|---|
| `closing-sheared-ellipse` | 0.043731 | 3.2014 mm | 5.5461 | 0.084000 to 0.118000 | 0.4244 mm | 12.9246 degrees | None |
| `closing-sheared-ellipse-gull5` | 0.043731 | 3.2014 mm | 5.5461 | 0.084000 to 0.118000 | 0.4244 mm | 14.8922 degrees | None |
| `recipe-SweptInflectedSurf` with a tip chord of 10 mm and Round tip, the one trial wing of section 13 that held | 0.053991 | 5.2661 mm | 5.6948 | 0.084000 to 0.118000 | 0.5357 mm | 12.9246 degrees | None |

- **A foil is compared with one row at a time.** It has the class when its share and its turn are both inside one row. The mesher is recommended only when **all** measures are inside one
  row. The share of one wing never goes with the turn of another. So no new row raises a limit for a mixture that nobody tried.
- **Inside a row means "no harder in any measure", and that is still an assumption**, not a proof: between two outlines something else may matter. The mesh gate judges each such mesh, and the
  run says "not proven" where the card does.
- **A wing that did not hold cuts the list.** When its share and turn lie inside a row, that row is left out: there the measures do not order the foils.

- **Slope and narrow tip follow the mesher's own comparison** (`StructuredWingMesh.cs:435-436`), on unrounded numbers. Round 2 calls that code and does not copy it. 0.54999 is a plain
  tip and 0.55001 a cornered one; the measuring program stops when the mesher would decide otherwise.
- **Every other measure is rounded first and then compared**: share and thickness to 6 places, the rest to 4, half away from zero. So is the slope, where it is compared with the list. So the wing that sets a limit is inside it on both
  processors. A narrow tip of 5.2800 mm is plain and one of 5.2704 mm is thin.
- **When the shown value and the shown limit look equal and the rule still holds**, the screen adds places until they differ.
- **A limit stands at the last wing that was meshed as drawn, never in the middle of a gap.** What lies between it and the first failure was not tried, so it is not called proven.
- **Limits move by evidence only.** A new measured wing moves a limit. That changes the number of the rule set (section 6), and the Owner rules on it when a class gains or loses a mesher.
- **These limits belong to a mesher.** The thickness limits are today's mesher's. They say nothing about another one.

**What the limits do not cover.** All 57 wings have one thickness over the whole span and the example's section shape. Their tip chords are 44 to 120 mm, half spans 300 to 750 mm, sweep
at the tip up to 160 mm, twist +2 to -8 degrees, crest up to 8 %. A plain wing outside one of these ranges keeps its class, because nothing failed there, and the run says
"outside what was measured" with the range. Thickness that varies along the span, and other section shapes, are not measured at all.

## 4. When two rules fit

The order answers three questions, one after the other:

1. **Can any mesher start?** Not a loft, then a corner in the front view. No mesher was tried on either.
2. **Which mesher does the outline ask for?** Closing tip, cornered tip, rounded cap. The outline decides the layout of the blocks.
3. **Is the wing inside what today's mesher was measured on?** Steep winglet, thin, thick, winglet.

So **closing wins over thin.** The thickness limits were measured on today's mesher, which a closing tip does not use. The closing-tip mesher kept two wings of 8.4 % at the tip, which
is thin by today's mesher's limit.

**The other rules that hold are kept beside the class** ("also thin"). They do not change the class. They go on the card, and they can take the recommendation away:

> **A mesher is recommended only when every rule in "also" is covered by a wing that this mesher has meshed as drawn**, and by one and the same wing. Otherwise the card names the trouble
> that nobody tried and recommends no mesher.

| Mesher | What its own wings cover |
|---|---|
| Closing-tip blocks | What is inside one row of the list in section 3, in every measure: so a thin section down to that wing's. No cap, no winglet, no thick section |
| Today's | Nothing. Its two classes are last, so nothing else holds there |

So the sheared ellipse keeps its recommendation (with Round tip it just loses it: 0.4200 mm of tip, not tried). The same outline with a winglet of 70 degrees is still a closing tip, also a steep winglet and thin, and gets **no** recommendation.

In the family two rules met on 13 wings:

| Wings | Class | Also |
|---|---|---|
| The eight recipe outlines, `hard-FOIL1`, `radius20` | Cornered tip | Thin section |
| `hard-r37` | Cornered tip | Thin section, winglet (20.2 degrees at the tip) |
| Both closing tips | Closing tip | Thin section |

## 5. Close to a limit

- A class does not blur. 0.545 is a plain tip and 0.555 is not, since today's mesher itself changes its method at 0.55: 0.02 mm and 5.3 mm off the drawing.
- **The measure is always shown with its limit**: "slope 0.54, limit 0.55". Nobody has to guess how near it was.
- **For the other limits there is a gap** between the last proven and the first failed wing. A wing in the gap gets the class without a mesher, and the card says "not tried", not "fails".
  Example: 8 % thickness lies between 9 % (kept) and 7 % (failed).
- There is no band of "nearly". Its width would be a number without a source.
- **A class is no promise.** Four survey wings are plain and fail the gate at 1.40 um (70.0 to 71.6 degrees). The gate decides every mesh, as today.

## 6. The record

**Grain: one row of `cfd.runs` is one attempt to mesh and solve one accepted revision of a foil at one operating point.** The class is a fact of that attempt: by which rules this
foil was judged, then. Three additive fields on `CfdRunRecord`, omitted when absent, as `ShapeDeviation` is:

| Field | Holds | Why it is stored |
|---|---|---|
| `foilClass` | `class`, `ruleVersion`, `also` (the other rules that held), `measures` (name, value, unit, limit then in force), `shownWing` (the row that covered a closing tip) | It can be derived from the foil, but the rules will change. What was applied is history |
| `meshChoice` | `mesher` (its id), `chosenBy` (`class`; `person`, who named it, as with `--mesher`; `default`, where no mesher is shown on the class and nobody named one), `provenForClass`, `firstCellMeters` | Who chose is not derivable. Today the mesher's id is stored only inside `shapeDeviation`, which a failed step may lack |
| `cellLean` | For the outer cells and for the front corner: degrees, and how many faces were looked at; no number where none was | The mesh is thrown away after the run. It is written after meshing, before the solve, with the verdict of the gate |

- **Facts are versioned and never rewritten.** `ruleVersion` names the whole rule set: order, limits, rounding, and what covers what. The product keeps the words for the class names of
  every version it ever wrote, so an old class can always be shown. It does not need the old limits: they stand in the row.
- **The class and the choice are written once, before meshing, and sealed by the content hash.** Nothing updates them. A new rule set judges new runs. An old run keeps its class.
- **A second attempt is a new run** whose `priorRunId` names the first. So the history of a foil that failed and was meshed another way is two rows, not one changed row.
- **The run key does not change.** The class does not alter the case; the mesher already stands in the case model's hash. No old hash moves.
- **The card is not stored.** It follows from the class, the gate's failures, the distance and the rule version. Only the person's choice is stored.
- **Checks of the store:** the class is a known one of that rule version, `also` does not hold it, every number is finite, and a run of a 2D section has no class.
- **The measures are not additive.** They are attributes, never summed.

**An old run without a class** follows what the distance does today. If the project still holds the revision it was made for, the class is worked out now and shown as
"Plain open tip (by today's rules, version 2; computed after the run)", so nobody takes it for what was known then. Otherwise it shows "Foil class not recorded." Nothing is written back.

**A failure needs more fields, in round 2.** `MeshGateFailure` has the measure, the value, the limit and a message. It has no place, and it writes -1 for a value that is missing. Optional
fields, one set for each failure:

| Field | Holds |
|---|---|
| `state` | `measured` or `missing`. Never read off the number |
| `place` | x, y, z in metres; `frame` `foil`: x aft from the root's leading edge, y along the span, z up; `source` `mesh in memory` |
| | `part`: nose, surface, trailing edge, tip, water beyond the tip, water behind, water round the wing. `awayMeters`: how far beyond, behind or off, or in from the tip. `chordFraction`: along the section there |
| `placeUnavailable` | Why there is no place, where there is none. A place is given only where the mesh in memory has the gate's own value within 1 % |

- The place is known only while the mesh is in memory. `StructuredMeshAsync` (`ICfdRunSubstrate.cs:300-331`) drops it after writing, so it is measured there and carried over that border in the
  step's result. `StructuredMeshQuality` can find it; the product does not call it today.
- The same border flattens a typed error to its text, and the run then says `CFD-MESH-FAILED`. The code (`CFD-MESH-TIP`, `CFD-MESH-DICT`, `CFD-MESH-OPEN`) must cross it, too.
- Without a place the card says "Place not recorded."
- **An old row has no `state`, so its numbers are read with care.** -1 is missing. **0 in `MinStructuredDeterminant`, `MeanStructuredDeterminant`, `YPlusMin` or `WallFunctionLayerPoints` is
  "not known"**: the gate wrote 0 where nothing was measured, and nobody can tell it from a measured 0. The card then says "was not measured", never a value. The product has never
  measured the first two (`ICfdRunSubstrate.cs:503` hands over none), so there a 0 can only be a gap. Every other number in these four is a measured value. The old row is not changed.

## 7. What a run does with the class

1. **Before the run** one line stands in the setup: class, deciding measure, mesher. Nothing is meshed. Working out the measures takes 78 ms (the longest 5778 ms, measured on this page's program beside a solve) on this laptop, so it runs beside the window, and the line says "Looking at the outline…" meanwhile.
2. **A class with a proven mesher in the product** runs as today. For the 57 wings nothing changes, node for node.
3. **A class without one** can still be run with today's mesher (Ruling 457, D2). The person starts it, so nothing is blocked that runs today, but for the hold below. **"Not proven for this
   class" is stored in the run and stands beside every result of it**: in the run's card, in the Results area, on the command line, in an export, and on its side of a comparison. The
   question over 3 mm (`CFD-TIP-SQUARED`) stays as it is, and comes before the mesh is made and checked.
4. **A winglet whose mesh leans past the warning is stopped before the solve** (Ruling 457, D5; the human's decision 3). See below.
5. **The card shows when** the tip question or the hold stops the run, the mesh step fails, the gate refuses the mesh, or the mesh passes and `WingShapeRule` flags it.
6. **The app never changes the mesher by itself.** The card recommends and the person chooses. The choice starts a new run.

### The hold of a leaning winglet

| | |
|---|---|
| For whom | A foil for which the rule "winglet" or "steep winglet" holds, as its class or in "also" |
| When | After the gate has passed the mesh, before the solve |
| What is read | The lean of the outer cells near the tip, and of the cells at the front corner of the tip (`StructuredMeshQuality.OuterTipTilt`, `CornerTilt`) |
| What counts as read | Each of the two looks at chosen faces only. **Round 2 counts those faces.** No face, or a lean that is no number: "lean not measured". Today an empty choice gives 0 degrees, which would pass |
| The warning | The product's own: 35 and 30 degrees. They stand between meshes that were solved and one that stalled at 58 degrees; they have no other source |
| Exactly at the warning | Not past it. Past means over 35 or over 30, unrounded, as the product's check of its meshes reads it today (`<=` passes) |
| Past either one | The run stops with a card, also when the other one was not measured. There is no "solve anyway" |
| Both read, and neither past | It is solved, with the line "No winglet has been solved yet: forces not verified" |
| Either one not measured | It stops, and the card says which lean is missing |
| When it ends | One such wing was solved and did not stall. Then the stop becomes the line. That solve is queued as P1 |

**Both winglets of 45 degrees in the family are held**: 46.9 and 62.8 degrees, 47.4 and 64.2. So today no winglet is known that would be solved. Their class and their mesh stay as they are.
The product does not measure the lean today. Round 2 takes it from the mesh in memory, as the place of a failure.

**Plain wings are not held, and some lean as far (Ruling 458).** Ten of the 55 plain wings that are meshed as drawn pass the 35 degrees at the outer cells. Two of them, `slope-le0.545` (60.8)
and `slope-te0.545` (59.6), pass even the 58 degrees of the run that stalled. **These are measures of meshes. None of the ten is known to have been solved.** They can be solved as today. What
is added for every wing that is no winglet and whose mesh leans past a warning:

- One line stands on the card of the run and beside each result, in the same places as "not proven for this class": "The cells lean by {v} degrees {place}, warning {limit}. A run that
  leaned by 58 degrees once stalled."
- Where the lean was not measured the line is "The lean of the cells was not measured." Nothing stops.
- It is a remark. It changes neither the class nor the best next step.

## 8. The card

The same five parts, and under them the other choices that exist, in the same words, in the window and on the command line. Core builds it once; both only draw it. `cfd-run` prints it as text, and as the object `card` in its
JSON.

| Part | Holds | Filled from |
|---|---|---|
| **What ran** | Class with its deciding measure, mesher, first cell | `foilClass`, `meshChoice` |
| **What happened** | The failure in plain words, with the number, its limit, and the place on the foil. Then the distance from the drawing | `meshGate`, `place`, `shapeDeviation` |
| **Best next step** | Exactly one action, with its control | How far the attempt came, then class and `also` |
| **Change to the foil** | One edit that moves the foil into a class with a recommended mesher, or "No single change does" | The class. The edit is checked by classifying the edited foil before it is shown |
| **Not proven** | What nobody has tried or solved. Always present | The class, and `also` |

- **No model is called.** The card is a table lookup on typed fields. The council may add a remark later, below the card and marked as its own. It cannot change the five parts.
- **The card says only what this attempt found.** An attempt that stopped early has no result of the later steps, and the card does not fill it from another run.

| How far it came | What happened begins with | Best next step |
|---|---|---|
| Stopped by the tip question, before any mesh (`CFD-TIP-SQUARED`) | "Stopped before the mesh checks." Then the distance | The recommended mesher, if there is one. Else the next step of section 2. **Also possible:** solve with the squared tip (or without the cap), by the distance |
| The mesher gave up (`CFD-MESH-TIP`) | "No mesh was made." Then the reason | The same, without the other choice |
| The gate refused it, and at least one failure was measured | "The mesh was refused." Then each failure | The recommended mesher, if it is another one than failed. Else the next step of section 2. **Never Solve**, for a cap as for any other |
| The gate refused it, and nothing was measured bad, only missing | "The mesh could not be judged." Then what is missing | Open Solver setup and check the solver, then Run again |
| A winglet's mesh passed and leans past the warning, or its lean is missing | "Stopped before the solve. The mesh passed its checks." Then the lean, its warning, and why it is held | Check one section in 2D. No other choice |
| The mesh passed and `WingShapeRule` flags its distance | "The mesh passed its checks." Then the distance | Solve; the run names the distance. Above the limit of the tip question only with that consent |
| A fault of the program (`CFD-MESH-OPEN`, `CFD-MESH-DICT`, `CFD-MESH-PATCHES`, `CFD-MESH-DETERMINANT`, and `CFD-MESH-FAILED` without a code) | "The mesh step failed in the app." | Save a report. The foil is not blamed |

**The words of every reason that the gate can give** (`MeshGateEvaluator.EvaluateMeshGate`, evaluator version 5, walked from top to bottom). A missing value is never a diagnosis.

| Measure | When it was measured | When it is missing |
|---|---|---|
| `MinCellVolume` | A cell is turned inside out: smallest volume {v} | The volume of the cells was not measured |
| `InvalidFaces` | {n} cell faces are bent too far for OpenFOAM | A count, always there |
| `ZeroAreaFaces` | {n} cell faces have no area | A count, always there |
| `OpenCells` | {n} cells are not closed | A count, always there |
| `FailedCheckMeshCount` | {n} of OpenFOAM's mesh checks failed: {names} | The names are missing: "{n} checks failed; their names were not recorded" |
| `MinFaceWeight` | A cell sits beside one that is far larger: weight {v}, limit 0.05 | The size step between cells was not measured |
| `MaxNonOrthogonalityDeg` | The cells lean too much: {v} degrees, limit 70 | The lean of the cells was not measured |
| `MaxInternalSkewness` | The cells are too skewed: {v}, limit 4 | The skewness was not measured |
| `MaxBoundarySkewness` | The cells at the edge of the mesh are too skewed: {v}, limit 20 | The skewness at the edge was not measured |
| `MinStructuredDeterminant` | The worst cell is too flat: {v}, limit 0.15 | The flatness of the cells was not measured |
| `MeanStructuredDeterminant` | The cells are too flat on the whole: {v}, limit 0.30 | The flatness of the cells was not measured |
| `UpstreamChords` | Too little water ahead of the wing: {v} chords, needs 10 | The water ahead of the wing was not measured |
| `DownstreamChords` | Too little water behind the wing: {v} chords, needs 20 | The water behind the wing was not measured |
| `LayerExpansionRatio` | The layers on the wall grow too fast: {v}, limit 1.2 | The growth of the layers was not measured |
| `LayerCoverage20PlusFraction` | Only {v} % of the wall has 20 thin layers, needs 95 % | The layers on the wall were not counted |
| `LayerCoverage10PlusFraction` | Only {v} % of the wall has 10 thin layers, needs all | The layers on the wall were not counted |
| `RegionCoverage` | Only ever missing | The layers were not counted by region |
| `Region:{r}:Faces` | Only ever missing | No wall was found at the {region}, so its layers were not counted |
| `Region:{r}:FractionAtLeast10` | Too few thin layers at the {region}: {v} % has 10 | The layers at the {region} were not counted |
| `WingGeometry` | Only ever missing | The meshed wing was not compared with the drawn one |
| `WingAreaDeviationFraction` | The area of the meshed wing differs by {v} %, limit 1 % | The area was not compared |
| `WingBoxAxisDeviationMeters` | The size of the meshed wing differs by {v} mm, limit 0.3 mm | The size was not compared |
| `YPlusP95`, `YPlusMax` | The first cell is too tall for this speed: y+ {v}, limit {limit} | y+ was not measured |
| `WallFunctionFeasible` | This speed and chord are too small for a wall function | No measurement: a setting of the case |
| `YPlusMin` | The first cell is too thin for a wall function: y+ {v}, needs 30 | y+ was not measured |
| `WallFunctionLayerPoints` | Too few points in the layer for a wall function: {v}, needs 15 | The points in the layer were not counted |

- **Four values hide that they are missing.** The gate reads an absent `MinStructuredDeterminant`, `MeanStructuredDeterminant`, `YPlusMin` and `WallFunctionLayerPoints` as 0
  (`MeshGateEvaluator.cs:138-139, 246-248`), which looks like a bad measurement. Round 2 sets `state` where the value is read. No limit and no verdict of the gate changes.
- **A reason without words is a red check**, not a fallback: the check makes the gate give each of them, measured and missing.
- **Strings** need rows in `DESIGN.md` section 7. The Coordinator gives the range before round 2.

## 9. The cards, written out

At a first cell of 1.40 um. **Four recipe outlines and both closing tips are stopped by the tip question, before a mesh exists**, so their cards say nothing of the checks. The other four
get a mesh: three are refused, and Moustache passes.

What the family table knows beyond the cards, by asking the gate all the same: at 1.40 um Elliptical (70.7 degrees), Reflex (71.1) and the closing tips (71.7) would be refused, Low sweep
and Straight median would pass; at 1.15 um all ten fail. That belongs to the evidence here, not on a card.

**One edit moves a recipe outline to a mesher that was shown on it: Swept with a tip chord of 10 mm and Round tip** (section 13). The card offers it only from M2, when that mesher is in the product. None of the others does. All were classified by the same rules: sharp corners; Round tip; a drawn tip
chord of 8 to 18 mm with Round tip; a tip of 50 mm with sharp corners. Six of the eight can be brought near the closing class (tip face 5.4 to 13 %), and the product refuses Round tip
on Elliptical and on Low sweep. So the other cards say "No single change does", and name the nearest try.

### A held winglet: 45 degrees down

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Winglet (front angle 45.0 degrees, limits 19.2 and 45) |
| What happened | Stopped before the solve. The mesh passed its checks. Its cells lean by 47 degrees near the tip (warning 35) and by 63 degrees at the tip's front corner (warning 30). A run that leaned by 58 degrees once stalled, and no winglet has been solved yet. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | Bring the front angle to 19.2 degrees or less. |
| Not proven | Whether a wing that leans so can be solved. One watched solve decides it. |

### Tapered

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.48, limit 0.55; tip face 17.0 % of the chord, closing up to 5.4 %). Also thin: the tip is 2.13 mm thick, limit 5.28 mm for a tip under 48 mm |
| What happened | The mesh was refused. Its cells lean too much: 70.7 degrees, limit 70, in the water 23 mm beyond the tip, straight out from its nose. The meshed tip is 1.0 mm from the drawing, at the trailing edge. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 12 mm with Round tip, leaves a tip face of 6.4 % of the chord, and the closing-tip mesher is shown only up to 5.4 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher fails on this outline too. |

### Elliptical

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 3.11, limit 0.55; tip face 19.5 % of the chord, closing up to 5.4 %). Also thin: 8.5 % at the tip, limit 9.0 % |
| What happened | Stopped before the mesh checks. The mesh would square off this tip, 6.4 mm from the drawing at the trailing edge. No mesh was made. |
| Best next step | Check one section instead: choose 2D section (root station). **Also possible:** Solve with a squared tip, 6.4 mm from your design. The result is then for that other shape, and the mesh checks still decide. |
| Change to the foil | No single change does. The app refuses Round tip on this outline, also with a narrower tip. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher fails on this outline too. |

### Bell

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.39, limit 0.55; tip face 16.0 % of the chord, closing up to 5.4 %). Also thin: 8.5 % at the tip, limit 9.0 % |
| What happened | The mesh was refused. Its cells lean too much: 71.2 degrees, limit 70, in the water 17 mm beyond the tip, straight out from its nose. The meshed tip is 0.7 mm from the drawing, at the nose. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 12 mm with Round tip, leaves a tip face of 6.9 % of the chord, and the closing-tip mesher is shown only up to 5.4 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher fails on this outline too. |

### Reflex high aspect

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.75, limit 0.55; tip face 18.8 % of the chord, closing up to 5.4 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | Stopped before the mesh checks. The mesh would square off this tip, 5.3 mm from the drawing at the trailing edge. No mesh was made. |
| Best next step | Check one section instead: choose 2D section (root station). **Also possible:** Solve with a squared tip, 5.3 mm from your design. The result is then for that other shape, and the mesh checks still decide. |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 18 mm with Round tip, leaves a tip face of 13.0 % of the chord, and the closing-tip mesher is shown only up to 5.4 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. |

### Low sweep, high camber

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 7.51, limit 0.55; tip face 19.9 % of the chord, closing up to 5.4 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | Stopped before the mesh checks. The mesh would square off this tip, 4.6 mm from the drawing at the trailing edge. No mesh was made. |
| Best next step | Check one section instead: choose 2D section (root station). **Also possible:** Solve with a squared tip, 4.6 mm from your design. The result is then for that other shape, and the mesh checks still decide. |
| Change to the foil | No single change does. The app refuses Round tip on this outline, also with a narrower tip. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. |

### Swept, inflected

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.59, limit 0.55; tip face 16.8 % of the chord, closing up to 5.4 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | The mesh was refused. Its cells lean too much: 70.8 degrees, limit 70, in the water 17 mm beyond the tip, straight out from its nose. The meshed tip is 2.6 mm from the drawing, at the trailing edge. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | Until M2: no single change does. From M2: make the tip chord 10 mm and choose Round tip, then mesh it with the closing-tip mesher. That mesher kept this very wing within 0.04 mm. |
| Not proven | No mesher has kept the tip as it is drawn now; the closing-tip mesher failed on another drawing of this outline (`SweptInflectedSurf-today` on its branch). The changed wing was meshed and never solved. |

### Straight median

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 3.30, limit 0.55; tip face 17.5 % of the chord, closing up to 5.4 %). Also thin: 7.5 % at the tip, limit 9.0 % |
| What happened | Stopped before the mesh checks. The mesh would square off this tip, 4.7 mm from the drawing at the trailing edge. No mesh was made. |
| Best next step | Check one section instead: choose 2D section (root station). **Also possible:** Solve with a squared tip, 4.7 mm from your design. The result is then for that other shape, and the mesh checks still decide. |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 18 mm with Round tip, leaves a tip face of 12.1 % of the chord, and the closing-tip mesher is shown only up to 5.4 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. |

### Moustache

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.56, limit 0.55; tip face 16.8 % of the chord, closing up to 5.4 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | The mesh passed its checks. The meshed tip is 0.7 mm from the drawing, at the trailing edge. |
| Best next step | Solve it. The result is then for a wing 0.7 mm from your design, and the run says so. |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 14 mm with Round tip, leaves a tip face of 7.6 % of the chord, and the closing-tip mesher is shown only up to 5.4 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. |

### Closing tip: the sheared ellipse

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Closing tip (slope 5.55, limit 0.55; tip face 4.4 % of the chord, shortest turn 3.2 mm). Also thin: 8.4 % at the tip, limit 9.0 %. |
| What happened | Stopped before the mesh checks. The mesh would square off this tip, 8.8 mm from the drawing at the nose. No mesh was made. |
| Best next step | Until M2: Check one section instead: choose 2D section (root station). From M2: Mesh it with the closing-tip mesher. It rounds the edges by 0.04 mm in the mesh, and the run says so. **Also possible:** Solve with a squared tip, 8.8 mm from your design; the mesh checks still decide. |
| Change to the foil | Not needed. This class has its own mesher. |
| Not proven | No solve on a mesh of the closing-tip mesher is known, so its forces, y+ and time are open. Runs of two meshers are not compared. |

### Closing tip: the sheared ellipse with a gull of 5 %

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Closing tip (slope 5.55, limit 0.55; tip face 4.4 % of the chord, shortest turn 3.2 mm). Also thin: 8.4 % at the tip, limit 9.0 %. The gull is smooth and has no corner. |
| What happened | Stopped before the mesh checks. The mesh would square off this tip, 8.8 mm from the drawing at the nose. No mesh was made. |
| Best next step | Until M2: Check one section instead: choose 2D section (root station). From M2: Mesh it with the closing-tip mesher. It rounds the edges by 0.04 mm in the mesh, and the run says so. **Also possible:** Solve with a squared tip, 8.8 mm from your design; the mesh checks still decide. |
| Change to the foil | Not needed. This class has its own mesher. |
| Not proven | No solve on a mesh of the closing-tip mesher is known, so its forces, y+ and time are open. Runs of two meshers are not compared. |

## 10. What the Owner decided (Rulings 457 and 458)

| # | Question | Answer | Where |
|---|---|---|---|
| 1 | Ten classes? | Yes, if each differs from every other in its mesher or its next step | Section 2 |
| 2 | Today's mesher on a class without a proven one? | Yes. "Not proven for this class" is stored and stands beside every result, in a comparison too. Not where answer 5 holds | Sections 6, 7 |
| 3 | Three meshes with the closing-tip mesher? | Yes, no solve. What counts as holding is written first, and no limit widens further than they show | Section 13 |
| 4 | A card for a mesh that passes and is off the drawing? | Yes, with the bounds of `WingShapeRule` and no second number | Sections 2, 7, 8 |
| 5 | The winglet's hold: a line or a stop? | **A stop where the mesh leans past the warning, against this page's recommendation of a line.** The line only where it does not lean so | Section 7 |
| 6 | Ten plain wings lean past the warning too (Ruling 458, D1) | They stay solvable as today. The lean and the run that stalled stand on the card and beside the result. The human is asked whether to hold them too | Section 7 |

## 11. What round 2 built, and where it differs

- `FoilClassRule` (Core) holds rule version 1 and the list of shown wings; `MeshCards` builds the card, `MeshCardCopy` its words (`DESIGN.md`, COPY-2800 to 2927). `CfdRunClass` (Analysis) is what the window and
  the command line read. The app calls today's mesher "the app's wing mesher".
- **The closing-tip mesher is not in the product**, so no card recommends it. A closing tip gets one section in 2D until M2.
- **A change is made on a copy of the drawing, and the copy is classified whole** (`FoilEdit`), when the foil is classified. The class holds the name of the one change that gave a mesher
  (`edit`), so the window, the command line and an old row say the same. A tip of 30 mm made 5.28 mm thick is 17.6 % thick there, a Thick section, so it is offered nothing. The card of the
  app names no "nearest try" and no edit that needs the closing-tip mesher: those on this page come from `geometry.tsv`.
- A mesh refused by y+ alone keeps the advice of FR-216: lower the speed.
- **One function words what a run's figures are to be read with** (`MeshCardCopy.Notes`, on one line `Clause`): the class that is not proven, the lean in degrees with the run that stalled, a wall
  distance that failed after the solve. It stands in the run's label, the list of a sweep, its curve, the performance chart, a comparison, the Results area and the command line. The check
  `Qualification_StandsBesideEveryFigureOfARun` reads the source for each file that takes a run's figures, so a new one is red until it shows them.
- **A wing that gives no class is not meshed.** The run ends with `CFD-CLASS-MEASURE` and a card, whatever the failure was; a resume is refused in the same way.
- **A y+ that fails after the solve** leaves the run `Completed`, as before this step, without a converged label. The card says which check passed before the solve and which failed after it.
- **The lean is read in blocks of cells**, so the measure holds a few sections of the mesh and not all. If it fails, for want of memory too, the run goes on and the lean is "not measured".
- A value of the gate that was not measured is null in the record and "not measured" on the screen.
- The time of one classification is the event `cfd.foil-class`. It is not in the record.
- A resumed run is a new attempt: it is judged by the rules of now and takes the lean that the earlier run read from the same mesh. A winglet without one is not resumed.

## 11a. Round 2 is done when

| # | Check | Seen red by |
|---|---|---|
| 1 | The Core classifier gives `classes.tsv` for all 88 wings, and the edits in it | One limit moved |
| 2 | Each of the 88 has exactly one class | A rule set with its last rule taken out: a wing with none. Two first rules that both hold, with the order taken out: a wing with two |
| 3 | The 57 keep their mesh: every node pin and mesh hash is unchanged | The existing pins |
| 4 | The gate is made to give each reason of section 8, measured and missing, and each `CFD-MESH-*` code: every one has its words and one next step | A planted bare error string; a missing value worded as a fault |
| 5 | The window and the command line show the same five texts for one run | One text changed on one side |
| 6 | An old project opens, its run's hash still holds, and it shows "computed after the run" or "not recorded" | A class written into an old row |
| 7 | A measure that is no finite number refuses the class with a card, not with a class | A planted NaN |
| 8 | An edit that the card names gives the class that it promises | An edit that does not |
| 9 | A foil with a front corner, and the two height curves of the gull proposal, are classified | The corner rule taken out |
| 10 | No mesher is recommended while a rule in `also` is not covered: the closing outline with a 70-degree winglet | The cover rule taken out |
| 11 | A refused mesh never offers Solve, for each class; a run stopped by the tip question says nothing of the checks | A refused cap that offers it |
| 12 | Values on both sides of each limit: slope 0.54999 and 0.55001, narrow tip 5.2704 and 5.2800 mm, and a half span of 50 mm | A limit rounded to its shown value |
| 13 | No two classes have the same mesher and the same next step | Two made alike |
| 14 | A winglet that leans past either warning stops before the solve, also where no face was looked at or the lean is no number; one at 35 and 30 exactly is solved with the line | The hold taken out; an empty choice of faces read as 0 |
| 15 | "Not proven for this class" stands beside the result in the window, on the command line and in a comparison | The line taken out on one surface |
| 16 | A plain wing that leans past the warning is solved, and its line with the run that stalled stands on the card and beside the result | The line taken out; the hold applied to it |
| 17 | An old row with 0 in each of the four measures says "was not measured" | The 0 shown as a value |
| 18 | A closing tip with the share of one shown wing and the turn of another gets no mesher | The rows mixed |

Cost to watch: the time of one classification is recorded with the run, and the window does not wait for it.

## 12. Not known

- Whether any class gives right forces. Classes speak of meshes.
- A bend in the front view that is smooth and very tight. The family's tightest stands in the winglets, over 4 % of the half span. A tighter one counts as smooth here.
- **Corners of less than about 0.3 mm.** The mesher looks at the slope at nine stations. A radius of 0.3 mm on the plain wing reads 0.53 and stays a plain tip; 0.8 mm reads 1.24. That
  wing was not meshed. On other outlines the spike saw 0.3 mm squared off.
- Combinations: a winglet on a thin wing, a cap on a closing tip. The class is given by the order; nothing was meshed.
- The limits at a first cell of 1.15 um. There 44 wings are kept, not 57, and 15 % thickness fails. The class does not depend on speed; the gate decides.
- The twelve held-back wings were not read.

## 13. Question 3: three meshes, no solve

**Result: Swept holds, FOIL1 and Bell do not.** The rule below was committed first (`17f6f7528`), then the three were meshed once, at 3 degrees, and judged by `judge/`.

| Trial | Verdict | What was seen |
|---|---|---|
| Swept, chord 10 and Round tip | **Holds** | 7,834,296 cells. Largest angle 56.9 degrees, aspect 744, least weight 0.17, skewness 2.9. 0.0386 mm from the drawing. `checkMesh` fails the count of cells with a small determinant alone |
| FOIL1, Round tip | **Does not hold** | One face with a bad tetrahedral split, 0.003 mm inboard of the tip face. Every other line passes. The rule asks for none |
| Bell, chord 14 and Round tip | **Does not hold** | 89 inverted cells, 1,534 faces over 65 degrees, near the tip. Skewness 445 |

So one row is added, Swept's own, and its card gets an edit. FOIL1 has the gentler turn and a tip face that is only 0.3 % of the chord larger, and it failed where Swept did not: the two measures do
not order the tips, which is why a row stands for its own combination alone. The meshes were not run again with another setting. Before the rule was committed the Coordinator had
started the mesher on the same files at 0 degrees; those outputs were not read (an exit status of 1 was seen in a log after the commit) and count for nothing here.

The three files stand in `docs/proof/foil-classes/trials/`; `run.sh` writes them, and the product certifies each.

| File | Tip face share | Tightest turn | What it asks | If it does not hold |
|---|---|---|---|---|
| `recipe-SweptInflectedSurf-tip-chord-10-and-round-tip.foil` | 5.4 % | 5.27 mm | Does the mesher work on another outline than the ellipse, a little beyond it? | 4.4 % may be near the real end, or something else of this outline matters |
| `hard-FOIL1-round-tip.foil` | 5.7 % | 6.79 mm | The same on a wing that is no recipe, with the gentlest turn of the three | As above, with a second outline |
| `recipe-Bell-tip-chord-14-and-round-tip.foil` | 8.3 % | 4.02 mm | Does it reach the tip sizes that Tapered, Bell, Swept and Moustache can be given? Drawn as it is, Bell fails in this mesher | The end lies somewhere before this wing |

### What counts as holding, written before any of them was meshed

**One mesh, made once, is judged.** The mesher writes its files at a wake angle of **3 degrees**, and `checkMesh` reads those same files. Nothing is meshed a second time. 3 degrees is the angle of
the first solve that is prepared for this mesher, so the mesh that is judged is of the kind that will be solved. The angle moves only what lies behind the wing; wall and layers stay as they are.
Meshes of these wings at another angle, or made before this rule, are not the trial. They are reported and change no verdict.

A trial **holds** when all of these are true, at a first cell of 1.40 um, with no setting changed. `judge/` reads them from the files and writes `trials/verdicts.tsv`; nobody types a verdict.

1. `mesher.exit` holds 0, and the last line of `mesher.txt` says `GREEN`. That is no inverted cell, no bad face, largest angle at most 65 degrees (stricter than the gate's 70), skewness at most 4,
   aspect at most 1000, weight at least 0.05, 20 layers on 95 % of the wall and 10 on all of it. `mesher.txt` also names the angle, the first cell and the settings, and they are the ones above.
2. `WingShapeRule.Flagged` says no to the distance between the written wall and the drawing. The judge measures it again from the files, both ways, and hands it over in metres as it is, unrounded.
   The rule's own number and margin decide. The mesher's printed 0.0000 is not read.
3. `checkMesh.exit` holds 0, the product's own reader can read `checkMesh.log`, and no check failed but the count of cells with a small determinant, which the gate only reports.

| What happens | Verdict | Then |
|---|---|---|
| All three are true | Holds | Its row enters the list of section 3, as the next part says |
| A refusal, a crash, one red line, a number that is not finite, a log that cannot be read | Does not hold | It is not run again |
| A time limit is met: 600 s for the mesh, 300 s for the check (exit 124) | Not judged | The same command once more, with nothing changed: time speaks of the computer, not of the mesh. A second time limit is the end of it |
| It never ran | Not run | |

**Only "holds" admits anything. "Not judged" and "not run" count like "does not hold".**

**What a trial that holds admits is its own combination, never a limit.** The wing becomes one more row of the list in section 3, with all its measures:

| Trial wing | Tip face share, at most | Tightest turn, at least | Slope, at most | Thickness | Tip thickness, at least | Front angle, at most |
|---|---|---|---|---|---|---|
| Swept, chord 10 | 0.053991 | 5.2661 mm | 5.6948 | 0.084000 to 0.118000 | 0.5357 mm | 12.9246 degrees |
| FOIL1, Round tip | 0.057148 | 6.7911 mm | 4.4172 | 0.085138 to 0.117986 | 0.7299 mm | 9.5464 degrees |
| Bell, chord 14 | 0.083493 | 4.0172 mm | 4.4297 | 0.085000 to 0.115000 | 0.9402 mm | 6.8093 degrees |

Both of the other trials have a smaller tip face and a longer turn than Bell. So if Bell holds and one of them does not, a wing that looks easier has failed, and **Bell's row is left out**
(the rule of section 3). The eight patterns, as `classify.py` gives them:

| Holds | Rows that are added | What changes for the wings of this page |
|---|---|---|
| None, or Bell alone | None | Nothing |
| Swept, with or without Bell | Swept | The edit "tip chord 10 and Round tip" gives Swept a recommended mesher |
| FOIL1, with or without Bell | FOIL1 | The same for FOIL1 with Round tip |
| Swept and FOIL1 | Both | Both edits |
| All three | All three | Also "tip chord 14 and Round tip" for Bell. Five more edits, and FOIL1 as drawn, get the class without a recommended mesher: they are outside each row in some other measure |

No family wing but FOIL1 changes its class in any pattern, and the 57 keep theirs. Holding proves a mesh, not forces.

**How to run it.** Both steps go through `trials.sh`, which keeps each exit status in a file beside the output:

```bash
bash D:/Projects/CFD-Workbench-handoff/heavy.sh m1-trials bash docs/proof/foil-classes/trials.sh mesh    # no WSL, can run beside a solve
SOLVE_PAUSED=1 bash docs/proof/foil-classes/trials.sh check                                             # all three in WSL, only while the solve is paused
bash D:/Projects/CFD-Workbench-handoff/heavy.sh m1-trials bash docs/proof/foil-classes/trials.sh judge   # writes trials/verdicts.tsv
```

| Cost for each wing | Value | Basis |
|---|---|---|
| Cells | 6.5 to 7.5 million | Inferred from 6.69 M on the ellipse and 7.37 M on a cut tip with this mesher |
| Step 1 | 22 to 42 s on a quiet machine, longer beside a solve | Measured on the ellipse wings |
| Step 2 | about 90 s for each, so five minutes for the three | Measured there, with the meshing in it |
| Memory, step 1 | 2 to 4 GB | Inferred from the size of the arrays. The spike recorded none |
| Memory, step 2 | 5 to 8 GB in WSL | Inferred, about 1 kB a cell. Not recorded, a second reason not to run it beside a solve |
