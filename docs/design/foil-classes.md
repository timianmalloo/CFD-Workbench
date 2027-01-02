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

**Status: proposed.** Round 1 of M1 (FR-374, FR-375, and the corner of FR-369). No product code exists. A reader and the Owner answer first; the questions are in section 10.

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
| Tightest turn | The shortest length of outline, tip face included, over which its direction turns by 45 degrees. A sharp corner gives 0 mm. 45 degrees is half the turn from a straight edge into the tip face |
| Cap | `tip rounded` in the definition |
| Front angle | The steepest angle of the height curve (`dihedral`) against the horizontal, over the span |
| Front corner | The jump of that angle at a knot of the height curve, read on both sides of the knot |
| Thickness | The least and the greatest value of the `thickness` curve, over the whole half span |
| Tip thickness in mm | Tip chord times thickness at the tip. Used only for a tip chord under 48 mm |

## 2. The classes

The rules are asked from the top. **The first one that holds is the class.** The last always holds, so no foil is without a class, and no foil has two.

| # | Class | The rule | Mesher | Wings | Evidence |
|---|---|---|---|---|---|
| 1 | **Not a loft** | The shape is no set of placed sections: an import that lies 0.25 mm or more from the loft fitted to it | None | none in the family | None. The app imports sections only, so no foil can get this class today. M4 tries one mesher |
| 2 | **Corner in the front view** (gull with a kink, polyhedral) | Front corner over 0.026 degrees | None | none in the family | None. The polyhedral curve of the gull proposal measures 9.1 degrees and lands here; its smooth gull measures 0.001 and is a plain tip |
| 3 | **Closing tip** | Slope over 0.55, tip face at most 4.37 % of the largest chord, and no 45-degree turn shorter than 3.20 mm | Closing-tip blocks (M2, not in the product) | 2 / 0 / 0 | Three wings of **one** outline meshed 0.04 mm off, on branch `8w/ms-r4-closing-tip`. No solve is known here |
| 4 | **Cornered tip** | Slope over 0.55, and not closing | None | 16 / 10 / 0 | Today's mesher squares all 16 off by 0.7 to 6.5 mm. The closing-tip blocks fail on Bell, Tapered and Elliptical |
| 5 | **Rounded cap** | The tip is `rounded` | None | 3 / 3 / 0 | Today's mesher leaves the cap out: 1.1, 4.3 and 8.6 mm |
| 6 | **Steep winglet** | Front angle over 45.0 degrees | None | 2 / 0 / 0 | 70 degrees: over 3,600 faces that cannot be used |
| 7 | **Thin section** | Thickness under 9.0 % somewhere; or a tip chord under 48 mm with a tip thinner than 5.28 mm | None | 3 / 0 / 0 | 7 % fails; tips of 3.60 and 4.31 mm fail |
| 8 | **Thick section** | Thickness over 15.0 % somewhere | None | 1 / 0 / 0 | 18 % fails |
| 9 | **Winglet** | Front angle over 19.2 and up to 45.0 degrees | Today's | 2 / 2 / 2 | Meshed as drawn. Its cells lean by 47 and 63 degrees, warnings at 35 and 30. Not solved |
| 10 | **Plain open tip** | None of the above | Today's | 59 / 55 / 55 | Meshed as drawn. The solved wings are of this kind (FR-057, FR-077, FR-086) |
| | | | **Sum** | **88 / 70 / 57** | |

"Wings" is the count in the family at 1.40 um: all / pass the gate / meshed as drawn.

**Two classes were added to the list of the contract.** *Cornered tip*: without it the eight recipe outlines have no class, for their tips neither stay open nor close. *Steep winglet*:
the winglets of 45 degrees are among the 57 and the ones of 70 degrees fail on over 3,600 faces, so one class could not name one mesher. Thin and thick are two classes for the same
reason: their foil edits are opposite.

**What the person can do**, by class:

| Class | Best next step | Change to the foil |
|---|---|---|
| Not a loft | Check one section in 2D | None that keeps the shape |
| Corner in the front view | Check one section in 2D | Replace the corner by a smooth crest (a double knot for a triple one) |
| Closing tip | Until M2: check one section in 2D. From M2: mesh it with the closing-tip blocks | Not needed |
| Cornered tip | Passed the gate: solve it with the squared tip, knowing the distance. Failed: check one section in 2D | No single change does (section 9) |
| Rounded cap | Solve it with the open tip, knowing the distance | Set the tip to open |
| Steep winglet | Check one section in 2D | Bring the winglet to 45 degrees or less |
| Thin section | Check one section in 2D | Raise the thickness to 9 %, or a narrow tip to 5.28 mm |
| Thick section | Check one section in 2D | Lower the thickness to 15 % |
| Winglet | Hold: one watched solve comes first (decision 3 of the proposal) | Not needed for the mesh |
| Plain open tip | Passed: solve. Failed: check one section in 2D | None is known: why four of the 59 fail is not tied to one measure |

## 3. Where each limit comes from

| Limit | Value | Set by | First failure beyond it |
|---|---|---|---|
| Outline slope | 0.55 | The mesher's own constant, `SteepTipSlopeThreshold` | 0.555 (`slope-le0.555`, `slope-te0.555`) |
| Tip chord that counts as narrow | 48 mm | The mesher's own constant, `NarrowTipChordMeters` | It is no limit alone: 43.97 mm passes |
| Tip face share | 4.37 % | `closing-sheared-ellipse`, 5.05 of 115.5 mm | 16.0 % (Bell) in the closing-tip mesher |
| Tightest turn | 3.20 mm | `closing-sheared-ellipse` | 1.68 mm (Tapered) in the closing-tip mesher |
| Front corner | 0.026 degrees | The largest reading on the 88 wings, which have no corner: the noise of the measure | Not tried |
| Front angle without a winglet | 19.2 degrees | `crest8` | None failed. Above it nothing was measured up to the 45-degree winglets |
| Front angle of a winglet | 45.0 degrees | `winglet-45`, `winglet45` | 70 degrees |
| Least thickness | 9.0 % | `thickness9` and survey wings | 7 % |
| Greatest thickness | 15.0 % | `thickness15` | 18 % |
| Least tip thickness of a narrow tip | 5.28 mm | `tip44` | 4.31 mm (`chord47.9-t9`) |
| Fit of an import | 0.25 mm | `WingShapeRule`, from where a distance is flagged. The product calls that size a default without a source | Not tried |

- **Measures are compared as printed**: 4 decimals, thickness 6. So a wing that sets a limit is inside it, and a 9 % section is not thin by rounding.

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

**The other rules that hold are kept beside the class** ("also thin"). They choose nothing. They go on the card, because the evidence of a class may not reach them.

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
foil was judged, then. Two additive fields on `CfdRunRecord`, omitted when absent, as `ShapeDeviation` is:

| Field | Holds | Why it is stored |
|---|---|---|
| `foilClass` | `class`, `ruleVersion`, `also` (the other rules that held), `measures` (name, value, unit, limit then in force) | It can be derived from the foil, but the rules will change. What was applied is history |
| `meshChoice` | `mesher` (its id), `chosenBy` (`class` or `person`) | Who chose is not derivable. Today the mesher's id is stored only inside `shapeDeviation`, which a failed step may lack |

- **Written once, before meshing, and sealed by the content hash.** Nothing updates it. A new rule set judges new runs. An old run keeps its class.
- **A second attempt is a new run** whose `priorRunId` names the first. So the history of a foil that failed and was meshed another way is two rows, not one changed row.
- **The run key does not change.** The class does not alter the case; the mesher already stands in the case model's hash. No old hash moves.
- **The card is not stored.** It follows from the class, the gate's failures, the distance and the rule version. Only the person's choice is stored.
- **Checks of the store:** the class is a known one of that rule version, `also` does not hold it, every number is finite, and a run of a 2D section has no class.
- **The measures are not additive.** They are attributes, never summed.

**An old run without a class** follows what the distance does today. If the project still holds the revision it was made for, the class is worked out now and shown as
"Plain open tip (computed after the run)". Otherwise it shows "Foil class not recorded." Nothing is written back.

**The place of a failure is not in the record today.** `MeshGateFailure` has the measure, the value and the limit. The family runner finds the place through
`StructuredMeshQuality`, which the product does not call. Round 2 adds an optional `place` (part of the foil, mm), taken from the mesh in memory when the gate refuses it. Where it is
missing, the card says "Place not recorded."

## 7. What a run does with the class

1. **Before the run** one line stands in the setup: class, deciding measure, mesher. It is there in a moment; nothing is meshed.
2. **A class with a proven mesher in the product** runs as today. For the 57 wings nothing changes, node for node.
3. **A class without one** can still be run with today's mesher, and the line says "not proven for this class". The person starts it, so nothing is blocked that runs today. The
   question over 3 mm (`CFD-TIP-SQUARED`) stays as it is.
4. **The card shows when** the mesh step fails, the gate refuses the mesh, the tip question stops the run, or the mesh passes and is not the drawing (flagged from 0.25 mm).
5. **The app never changes the mesher by itself.** The card recommends and the person chooses. The choice starts a new run.

## 8. The card

The same five parts, in the same words, in the window and on the command line. Core builds it once; both only draw it. `cfd-run` prints it as text, and as the object `card` in its
JSON.

| Part | Holds | Filled from |
|---|---|---|
| **What ran** | Class with its deciding measure, mesher, first cell | `foilClass`, `meshChoice` |
| **What happened** | The failure in plain words, with the number, its limit, and the place on the foil. Then the distance from the drawing | `meshGate`, `place`, `shapeDeviation` |
| **Best next step** | Exactly one action, with its control. Never a mesher that failed for this class | The class, section 2 |
| **Change to the foil** | One edit that moves the foil into a class with a proven mesher, or "No single change does" | The class. The edit is checked by classifying the edited foil before it is shown |
| **Not proven** | What nobody has tried or solved. Always present | The class, and `also` |

- **No model is called.** The card is a table lookup on typed fields. The council may add a remark later, below the card and marked as its own. It cannot change the five parts.
- **The gate's failures in plain words:**

| Gate measure | Words |
|---|---|
| `MaxNonOrthogonalityDeg` | The cells lean too much: {value} degrees, limit 70 |
| `MaxInternalSkewness`, `MaxBoundarySkewness` | The cells are too skewed: {value}, limit {limit} |
| `MinFaceWeight` | A cell sits beside one that is far larger: weight {value}, limit 0.05 |
| `FailedCheckMeshCount`, `InvalidFaces` | {n} cell faces are bent so far that OpenFOAM cannot use them |
| `LayerCoverage…`, `Region:…` | Too few thin layers on the wall at the {region} |
| `WingAreaDeviationFraction`, `WingBoxAxisDeviationMeters` | The meshed wing is not the drawn one: {value}, limit {limit} |
| `YPlusP95`, `YPlusMax` | The first cell is too tall for this speed: y+ {value}, limit {limit} |
| `MinCellVolume`, `OpenCells`, `ZeroAreaFaces` | The mesh has broken cells |
| Any other | {the gate's own message}, with the measure's name. A check holds this list to the gate, so that it stays empty |

- **Every error code of the mesh step maps to a card**, also those that are faults of the program (`CFD-MESH-OPEN`, `CFD-MESH-DICT`, `CFD-MESH-FAILED`). Their best next step is "Save a
  report", and the card does not blame the foil.
- **Strings** need rows in `DESIGN.md` section 7. The Coordinator gives the range before round 2.

## 9. The cards, written out

At a first cell of 1.40 um. Numbers are from the family table.

**None of the edits tried moves a recipe outline into a proven class.** All were classified by the same rules: sharp corners; Round tip; a drawn tip
chord of 8 to 18 mm with Round tip; a tip of 50 mm with sharp corners. Six of the eight can be brought near the closing class (tip face 5.4 to 13 %), and the product refuses Round tip
on Elliptical and on Low sweep. So the cards say "No single change does", and name the nearest try. Question 3 is about that.

### Tapered

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.48, limit 0.55; tip face 17.0 % of the chord, closing up to 4.37 %). Also thin: the tip is 2.13 mm thick, limit 5.28 mm for a tip under 48 mm |
| What happened | The mesh was refused. Its cells lean too much: 70.7 degrees, limit 70, in the water 23 mm beyond the tip, straight out from its nose. The meshed tip is 1.0 mm from the drawing, at the trailing edge. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 12 mm with Round tip, leaves a tip face of 6.4 % of the chord, and the closing-tip mesher is shown only up to 4.37 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher fails on this outline too. |

### Elliptical

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 3.11, limit 0.55; tip face 19.5 % of the chord, closing up to 4.37 %). Also thin: 8.5 % at the tip, limit 9.0 % |
| What happened | The mesh was refused. Its cells lean too much: 70.7 degrees, limit 70, in the water 17 mm beyond the tip, straight out from its nose. The meshed tip is 6.4 mm from the drawing, at the trailing edge. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | No single change does. The app refuses Round tip on this outline, also with a narrower tip. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher fails on this outline too. |

### Bell

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.39, limit 0.55; tip face 16.0 % of the chord, closing up to 4.37 %). Also thin: 8.5 % at the tip, limit 9.0 % |
| What happened | The mesh was refused. Its cells lean too much: 71.2 degrees, limit 70, in the water 17 mm beyond the tip, straight out from its nose. The meshed tip is 0.7 mm from the drawing, at the nose. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 12 mm with Round tip, leaves a tip face of 6.9 % of the chord, and the closing-tip mesher is shown only up to 4.37 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher fails on this outline too. |

### Reflex high aspect

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.75, limit 0.55; tip face 18.8 % of the chord, closing up to 4.37 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | The mesh was refused. Its cells lean too much: 71.1 degrees, limit 70, in the water 17 mm beyond the tip, straight out from its nose. The meshed tip is 5.3 mm from the drawing, at the trailing edge. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 18 mm with Round tip, leaves a tip face of 13.0 % of the chord, and the closing-tip mesher is shown only up to 4.37 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. |

### Low sweep, high camber

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 7.51, limit 0.55; tip face 19.9 % of the chord, closing up to 4.37 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | The mesh passed its checks. It was not solved, because it squares the tip off. The meshed tip is 4.6 mm from the drawing, at the trailing edge. |
| Best next step | Solve with a squared tip, 4.6 mm from your design. The result is then for that other shape. |
| Change to the foil | No single change does. The app refuses Round tip on this outline, also with a narrower tip. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. With the thinner first cell of a higher speed (1.15 um) the mesh fails. |

### Swept, inflected

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.59, limit 0.55; tip face 16.8 % of the chord, closing up to 4.37 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | The mesh was refused. Its cells lean too much: 70.8 degrees, limit 70, in the water 17 mm beyond the tip, straight out from its nose. The meshed tip is 2.6 mm from the drawing, at the trailing edge. |
| Best next step | Check one section instead: choose 2D section (root station). |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 10 mm with Round tip, leaves a tip face of 5.4 % of the chord, and the closing-tip mesher is shown only up to 4.37 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher failed on another drawing of this outline (`SweptInflectedSurf-today` on its branch). |

### Straight median

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 3.30, limit 0.55; tip face 17.5 % of the chord, closing up to 4.37 %). Also thin: 7.5 % at the tip, limit 9.0 % |
| What happened | The mesh passed its checks. It was not solved, because it squares the tip off. The meshed tip is 4.7 mm from the drawing, at the trailing edge. |
| Best next step | Solve with a squared tip, 4.7 mm from your design. The result is then for that other shape. |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 18 mm with Round tip, leaves a tip face of 12.1 % of the chord, and the closing-tip mesher is shown only up to 4.37 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. With the thinner first cell of a higher speed (1.15 um) the mesh fails. |

### Moustache

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Cornered tip (slope 2.56, limit 0.55; tip face 16.8 % of the chord, closing up to 4.37 %). Also thin: 8.4 % at the tip, limit 9.0 % |
| What happened | The mesh passed its checks. The meshed tip is 0.7 mm from the drawing, at the trailing edge. |
| Best next step | Solve it. The result is then for a wing 0.7 mm from your design, and the run says so. |
| Change to the foil | No single change does. The nearest one tried, a tip chord of 14 mm with Round tip, leaves a tip face of 7.6 % of the chord, and the closing-tip mesher is shown only up to 4.37 %. |
| Not proven | No mesher has kept a tip of this kind as drawn. The closing-tip mesher was not tried on this outline. With the thinner first cell of a higher speed (1.15 um) the mesh fails. |

### Closing tip: the sheared ellipse

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Closing tip (slope 5.55, limit 0.55; tip face 4.37 % of the chord, shortest turn 3.20 mm). Also thin: 8.4 % at the tip, limit 9.0 %. |
| What happened | The mesh was refused. Its cells lean too much: 71.7 degrees, limit 70, at the front corner of the tip. The meshed tip is 8.8 mm from the drawing, at the nose. |
| Best next step | Until M2: Check one section instead: choose 2D section (root station). From M2: Mesh it with the closing-tip mesher. It rounds the edges by 0.04 mm in the mesh, and the run says so. |
| Change to the foil | Not needed. This class has its own mesher. |
| Not proven | No solve on a mesh of the closing-tip mesher is known, so its forces, y+ and time are open. Runs of two meshers are not compared. |

### Closing tip: the sheared ellipse with a gull of 5 %

| | |
|---|---|
| What ran | Today's mesher, first cell 1.40 um. Closing tip (slope 5.55, limit 0.55; tip face 4.37 % of the chord, shortest turn 3.20 mm). Also thin: 8.4 % at the tip, limit 9.0 %. The gull is smooth and has no corner. |
| What happened | The mesh was refused. Its cells lean too much: 71.7 degrees, limit 70, at the front corner of the tip. The meshed tip is 8.8 mm from the drawing, at the nose. |
| Best next step | Until M2: Check one section instead: choose 2D section (root station). From M2: Mesh it with the closing-tip mesher. It rounds the edges by 0.04 mm in the mesh, and the run says so. |
| Change to the foil | Not needed. This class has its own mesher. |
| Not proven | No solve on a mesh of the closing-tip mesher is known, so its forces, y+ and time are open. Runs of two meshers are not compared. |

## 10. Questions to the Owner

1. **Ten classes in place of seven?** Cornered tip and steep winglet are new, and thin and thick are apart (section 2). Recommended: yes.
2. **May a person still run today's mesher on a class without a proven one?** Recommended: yes, with the line "not proven for this class". Refusing would block ten cornered and three
   capped wings that pass the gate today.
3. **May the Coordinator mesh a few wings with the closing-tip mesher, without a solve?** The closing class rests on one outline, so its limits are that wing itself. Three meshes would say
   whether the class can widen: Swept with a tip chord of 10 mm and Round tip (tip face 5.4 %, shortest turn 5.27 mm), `hard-FOIL1` with Round tip (5.7 %, 6.79 mm), and Bell with 14 mm and
   Round tip (8.3 %, 4.02 mm). If they hold, recipes get a real edit on their card: a narrower tip chord, then Round tip. Recommended: yes, before round 2 fixes the numbers.
4. **Does a mesh that passes and is off the drawing by 0.25 to 3 mm show the card, too?** Recommended: yes. Without it Moustache would have none, since its mesh passes.
5. **The winglet's "hold"** (decision 3 of the proposal): a line before the run, or a question that must be answered? The 45-degree winglets run today without one. Recommended: a line.

## 11. Round 2 is done when

| # | Check | Seen red by |
|---|---|---|
| 1 | The Core classifier gives `classes.tsv` for all 88 wings, and the edits in it | One limit moved |
| 2 | Each of the 88 has exactly one class | A rule set with its last rule taken out: a wing with none. Two first rules that both hold, with the order taken out: a wing with two |
| 3 | The 57 keep their mesh: every node pin and mesh hash is unchanged | The existing pins |
| 4 | Every gate measure and every `CFD-MESH-*` code gives a card with one next step | A planted bare error string |
| 5 | The window and the command line show the same five texts for one run | One text changed on one side |
| 6 | An old project opens, its run's hash still holds, and it shows "computed after the run" or "not recorded" | A class written into an old row |
| 7 | A measure that is no finite number refuses the class with a card, not with a class | A planted NaN |
| 8 | An edit that the card names gives the class that it promises | An edit that does not |
| 9 | A foil with a front corner, and the two height curves of the gull proposal, are classified | The corner rule taken out |

Cost to watch: the time of one classification is recorded with the run. Today it is not known in the product.

## 12. Not known

- Whether any class gives right forces. Classes speak of meshes.
- A bend in the front view that is smooth and very tight. The family's tightest stands in the winglets, over 4 % of the half span. A tighter one counts as smooth here.
- **Corners of less than about 0.3 mm.** The mesher looks at the slope at nine stations. A radius of 0.3 mm on the plain wing reads 0.53 and stays a plain tip; 0.8 mm reads 1.24. That
  wing was not meshed. On other outlines the spike saw 0.3 mm squared off.
- Combinations: a winglet on a thin wing, a cap on a closing tip. The class is given by the order; nothing was meshed.
- The limits at a first cell of 1.15 um. There 44 wings are kept, not 57, and 15 % thickness fails. The class does not depend on speed; the gate decides.
- The twelve held-back wings were not read.
