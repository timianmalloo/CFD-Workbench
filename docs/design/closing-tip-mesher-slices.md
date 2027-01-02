---
id: design-closing-tip-mesher-slices
title: "The closing-tip mesher: six slices"
type: design
status: proposed
owner: "@m2-closing"
phase: "Wave 9, step M2, round 1: the slice plan"
tags: [openfoam, 3d-wing, structured-mesh, wing-tip, fr-376]
links:
  - { to: design-closing-tip-mesher, rel: implements }
review-by: "2027-03-31"
summary: >-
  Six slices from the mesher in Core to the choice at every entry. The first rests on nothing that is open. One switch keeps the mesher out of every
  person's reach until the sixth is whole.
---

# The closing-tip mesher: six slices

**Until the end of slice 6 one switch is off** ([design](closing-tip-mesher.md)): slices 3 to 5 join, and no person meets the mesher. Each slice starts with its red test and leaves the product whole. In every slice the pins and hashes of today's mesher stay as they are, and each planted fault is seen red.

| # | Needs | After it |
|---|---|---|
| 1 | Nothing open | The mesher is in Core. Nothing calls it |
| 2 | 1 | Its distance from the drawing is measured and recorded |
| 3 | 2, M3 slice 1 joined (same files) | Such a run can be made, in the tests alone. Every entry asks the switch, and it says no |
| 4 | 3 | Pictures, charts, exports, time, disk, retry and resume are right for such a run |
| 5 | 4, M1 joined | With the switch on in the tests, the class picks it and the card offers it. In the product still off |
| 6 | 5 | Window, Studio, console and sweep offer the same. Its last commit takes the switch out (Ruling 463) |

## 1. The mesher in Core

- **Red first**, `ClosingTipMeshTests.cs`: `ClosingTip_IsTheMeshThatWasSolved`. The sheared ellipse at 1.40 um and 3 degrees gives 6,692,612 cells, and its five files have the SHA-256 of the
  [solved mesh](../proof/closing-tip-mesh/first-solve/sha256.txt). Red: there is no such class.
- **The input:** the solved file and the wing in the repository differ in one line, the wing's name. The test writes the solved name into the tracked wing, holds the SHA-256 of the solved
  input (`6ee42e64...`), and meshes that. So no second wing is needed.
- **x64:** the last digits may differ, as they do for today's mesher. There the connectivity is held exactly (faces, owner, neighbour, boundary: their SHA-256), and the coordinates against a
  reference in the repository: the sums of x, y and z over each 16,384 nodes, made by [sums.py](../proof/closing-tip-mesh/first-solve/sums.py) from the solved file and not by the mesher.
  Each sum stands there twice, plain and with a weight for each node, so that two nodes that move against each other are seen too.
  The first hosted run passed on x64 within 1e-8 m a sum (commit b8024cd8a, plain sums). Whether its points were equal by hash was not recorded; the check now prints it in a line `CLOSING-TIP`.
- Also red first: the outline of Bell ends in `CFD-MESH-TIP`, never in a mesh with inverted cells; a cancel ends every stage.
- Plants: one node moved by 0.01 mm; two layers exchanged; no look for inverted cells; a stage that does not look for a cancel.
- **Built and measured** (ARM64, 20 processors): the five files are the solved ones, hash for hash, in 7 seconds and 1.7 GB with the writing. So are those of the 5 % gull at 1.15 um and
  -4 degrees, and of the edited Swept at 1.25 um and 10 degrees, against the proof program. That program takes 20 s and 3.2 GB for the mesh.
- All 100 family wings and 44 odd sizes, angles and domains of the ellipse end in a mesh or in a typed refusal, none in another error. First cells from 1e-300 m up are among them: counts
  are looked at before they become integers. Of the family only the ellipse and its gull give a mesh. Four wings without a folded cell are refused for 20 to 91 bad tetrahedral splits.
- **A cancel is heard within one part of the work on each processor**, a part being 16,384 nodes or cells. The check counts the looks for a cancel; it uses no clock.
- **The switch is off and nothing in the product calls the mesher.** The check reads the source for it, and the command line refuses the name with and without `--experiment`.
- The proof program stays as it is: the three grids need a ratio that the product has no use for.
- **Two mends may follow as one slice of their own** (the look at the cut tips, M6): shorter cells round the tip where a wall quad is bent, and layers that end earlier over a hollow. Each has
  one place: the two cell lengths are read in `RimSpacing.Of` alone, and the volume takes as many fronts as `ClosingTipLayers.March` gives it.
- **Files:** new `ClosingTipWing.cs`, `ClosingTipSurface.cs`, `ClosingTipLayers.cs`, `ClosingTipVolume.cs`, `ClosingTipFaces.cs`, `ClosingTipWork.cs`, `ClosingTipMesh.cs`. `StructuredWingMesh.cs` is untouched: the columns of its record stay empty.

## 2. Distance and rounding

- **Red first**, `ClosingTipMeshTests.cs`: the wall of slice 1 measures 0.0386 mm within 0.005 mm, at the trailing edge, both ways. Red: `Between` takes sections only.
- A node moved by 0.3 mm at the tip is found and flagged. An old record without `EdgeRadiusMeters` keeps its content hash, taken from the program before the field; a radius that is no
  finite positive number is refused by the store, and so is a closing-tip wall without one.
- **Built:** the wall goes in as three nets, one round the rim and one on each face, and each of their points has its own place on the wing. The measure, its regions and its version are
  the ones of today. `MeasureClosingTip` runs in turn with every other measure through the one gate for memory (`InTurn`, FR-366), on a quarter of the processors. Nothing calls it yet.
- **Joined with the faster comparison of joint 24:** its placer, its caches and its search side by side serve both meshers, and every part, the search too, takes a quarter of the
  processors. On ARM64 the closing tip went from about 17 to 4 seconds, and no digit of any measured wing moved.
- **Files:** `WingShapeDeviation.cs`, `WingShapeDeviation.ClosingTip.cs`, `CfdRunRecords.cs`, `ClosingTipMesh.cs` (the wall by itself), `ClosingTipWork.cs`. No new code for the app's record.

## 3. A case of its own, started by name

- **Red first**, the switch: with it off, every entry is asked for this mesher and none names or takes it, and `--mesher closing-tip` is refused with `--experiment` too.
- Also red first, `MeshHashInvarianceTests.cs`: two angles on this mesher give two mesh hashes, and on today's mesher one. Red: both share one.
- `CaseRevisionTests.cs`: wakes at -2, 0 and 3 degrees survive the dictionary; the schemes say `corrected`. Red: 0 and -2 are refused, the schemes are capped.
- `CfdRunPipelineTests.cs` on the fake substrate: foil staged, distance recorded, core count checked, wall law as for today's mesher, `CFD-MESH-TIP` carried to the end.
- One test for "the product's own wing mesher" replaces the six comparisons with `Structured`, in one place.
- **Built:** the case is today's but for two lines of `system/structuredMeshDict`, `mesher closingTip;` and `wakeAngleDegrees`; today's dictionary says nothing new. The mesh step reads
  the mesher there. The solved mesh is now held hash for hash through that dictionary. `StructuredCase.Meshes` is the one test for the product's own meshers.
- **The mesh is the staged case's or there is none:** the mesh step takes the mesher, the first cell, the domain and the angle from the staged case. A dictionary or a foil in the folder
  that is not what the run wrote is refused in words, for both of our meshers. The step has an app's 30 minutes. A limit on memory cannot be had for a part of one program; a lack of it is told.
- **No entry learned the name.** Command line, Studio's setup, plan, sweep and slash command refuse it like a mesher that does not exist, with `--experiment` too. Only four files below them know
  the mesher, and a check holds that list. So no entry asks the switch yet: the first one that learns the name does (slices 5 and 6).
- **`ProvenMesher` names it since M1**, which was written before this page. Nobody reads the name there: the setup line, the card and the edit ask only whether today's mesher is proven. Slice 5
  puts the switch in front of it.
- **Files:** `TypedCaseModel.cs`, `StructuredCase.cs`, `OpenFoamCaseEmitter.cs`, `CfdRunRecords.cs`, `CfdCaseModels.cs`, `CfdCasePipelineService.cs`, `ICfdRunSubstrate.cs`, `CfdRunVerb.cs`.
- **Live proof, by the Coordinator:** `CfdSubstrate_Live_ClosingTip_MeshStepAndGate_NoSolve` in the Analysis harness, with `CFDW_LIVE_WSL_CLOSING_TIP=1`: the whole pipeline on the solved wing up to
  the gate, and a refusal where the solve would start.

## 4. What reads the run

- **Red first**, `TruthfulValuesTests.cs`: samples within 0.4 mm of a rounded edge that run forward give no pin; the same 5 mm ahead of it do. Red: the pin appears along the whole span. The band is
  ten radii of the recorded edge, and without a recorded radius nothing changes.
- **One mark for all readers:** the extractor marks each sample that lies in the band, and the mark goes with the sample into the bundle, the slice and its glyphs. The pin and the three
  pictures skip a marked sample; none works out the band itself. Red, each on the solved case's samples: `ResultsFieldCanvas`, `StudioFlowViewportControl` and `StudioSlice2DViewportControl` mark the trailing edge.
- **Saved and opened again:** the same four answers from the reopened bundle, and the picture's export shows what the window shows.
- **Charts:** two runs of one wing, angle and speed by two meshers give two lines, each with its mesher's name, or one line and the sentence that says which runs it leaves out. Never one
  line through both. Checked in the chart, after a reopen, and in its export. Red: the later run replaces the earlier one.
- Retry and resume of such a run keep its mesher; another wake angle is refused. Red: `CFD-RETRY-CHANGED`.
- Time, disk and the tip question come from the run's mesher. Red: 2 hours, 3.8 GB, 8.8 mm.
- **Files:** `StudioContracts.cs` (the mark), `FlowArtifactExtractor.cs`, `StudioOrchestrator.cs`, `LiveSlice2DSynthesizer.cs`, `ResultsFieldCanvas.cs`, `StudioFlowViewportControl.cs`,
  `StudioSlice2DViewportControl.cs`, `ResultsPerformanceChartBuilder.cs`, `CfdCaseRun.cs`, `SolveTimeEstimate.cs`, `StudioStudy.cs`, `DifferenceFlood.cs` (words).

## 5. The class picks, the card offers

- **Red first**, `FoilClassTests.cs` and `MeshCardTests.cs`: the ellipse, the gull and the edited Swept take this mesher before anything is meshed, and the edited Swept only at 1.25 um or more; the other 86 family wings keep theirs. Red: no mesher.
- **No silent switch, in the pipeline:** with either mesher failing at each of its stages, exactly one mesher is called and one run is written. Plant: a second call after the failure.
- The card's choice gives a new run with `priorRunId` and `chosenBy: person`. A covered tip after today's failure offers this mesher; a tip with the share of one shown wing and the turn of another does not.
- **Who chose:** each entry hands its word over; the pipeline writes it down and works nothing out. Red: a person names today's mesher on a plain tip and the record says "class". Four
  more: the class picks; nobody does; a retry keeps the first word; the card says "person".
- **The edit for Swept:** a cornered tip gets the edit "tip chord 10 mm and Round tip", and an edit counts when it leads to any mesher that is offered. Red: today it has to lead to the structured one.
- **The gate's limit, unchanged:** growth of 1.1994 and 1.2000 passes, 1.2001 is refused by the same line and words, for both meshers.
- **Seam with M1:** its list of shown wings gets one more column, the least first cell, and with it a new `RuleVersion`.
- **Files:** `FoilClassRule.cs`, `MeshCard.cs`, `CfdRunClass.cs`, `CfdCasePipelineService.cs`, `DESIGN.md`.

## 6. The same at every entry

- **Red first**, `StudioSolvePlanTests.cs`, `StudioSolveCliTests.cs`, `RunFromProductTests.cs`: Run area, `/solve confirm`, `/solve sweep`, `/solve resume` and `cfd-run` name the same mesher, rounding, time
  and disk for one wing. Red: the Studio setup refuses every mesher but `structured`.
- **The first cell before a start**, in all five: asked and least side by side, from speed, viscosity and angle, and the sentence that growth can still fail. A sweep shows it for every
  point. Red: a sweep with one warm-water point at 6 degrees that asks for 1.15 um on the edited Swept starts without a word.
- **Last commit:** the switch goes, and the check of slice 3 turns round: every entry names the mesher.
- A sweep writes its mesher once and keeps it over pause and resume, also when the class rules change meanwhile.
- A run of each mesher on one wing refuses the comparison. A result shows the edges and "grid error not quantified" in the window, on the command line and in an export.
- **Files:** `SimReqParser.cs`, `StudioSolvePlan.cs`, `StudioSweepQueue.cs`, `StudioStudy.cs`, `StudioSolveConsole.cs`, `WorkbenchController.cs`, `RunWorkspaceView.axaml.cs`, `StudioWorkspaceView*.cs`, `RunCopy.cs`,
  `StudioCopy.cs`, `DESIGN.md`.

**After it:** the solves of the [proof plan](closing-tip-mesher.md). They wait for no slice: the proof program makes the same mesh.
