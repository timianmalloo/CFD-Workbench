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
  Six slices from the mesher in Core to the choice at every entry. The first rests on nothing that is open. Nothing is picked by class before the
  fifth, and nothing is offered in a window before the sixth.
---

# The closing-tip mesher: six slices

Each slice starts with its red test and leaves the product whole. In every slice the pins and hashes of today's mesher stay as they are, and each planted fault is seen red.

| # | Needs | After it |
|---|---|---|
| 1 | Nothing open | The mesher is in Core. Nothing calls it |
| 2 | 1 | Its distance from the drawing is measured and recorded |
| 3 | 2, M3 slice 1 joined (same files) | `cfd-run run --mesher closing-tip`, by name only |
| 4 | 3 | Pictures, time, disk, retry and resume are right for such a run |
| 5 | 4, M1 joined, the Owner's answer 1 | The class picks it, the card offers it |
| 6 | 5 | Window, Studio, console and sweep offer the same |

## 1. The mesher in Core

- **Red first**, `ClosingTipMeshTests.cs`: `ClosingTip_IsTheMeshThatWasSolved`. The sheared ellipse at 1.40 um and 3 degrees gives 6,692,612 cells, and its five files have the SHA-256 of the
  [solved mesh](../proof/closing-tip-mesh/first-solve/sha256.txt). Red: there is no such class.
- On x64 the last digits may differ, as they do for today's mesher, so there the counts and the coordinates within 1e-12 m are held. `assume:` the five hashes repeat on ARM64 from product code;
  the first run of the test shows it. If they do not, the same tolerance holds there.
- Also red first: the outline of Bell ends in `CFD-MESH-TIP`, never in a mesh with inverted cells; a cancel ends it within seconds.
- Plants: one node moved by 0.01 mm; two layers exchanged.
- Cost: half a minute and 3 to 6 GB. One whole mesh in the suite, in a part of its own; the rest on the surface alone.
- **Files:** new `ClosingTipWing.cs`, `ClosingTipSurface.cs`, `ClosingTipLayers.cs`, `ClosingTipVolume.cs`, `ClosingTipMesh.cs`; `StructuredWingMesh.cs` only where its record requires columns.

## 2. Distance and rounding

- **Red first**, `StructuredWingMeshTests.cs`, where the distance is checked today: the wall of slice 1 measures 0.0386 mm within 0.005 mm, at the trailing edge, both ways. Red: `Between` takes sections only.
- A node moved by 0.3 mm at the tip is found and flagged. An old record without `EdgeRadiusMeters` keeps its content hash; a radius that is no finite positive number is refused by the store.
- **Files:** `WingShapeDeviation.cs`, `CfdRunRecords.cs`, `AppRecordCodes.cs`.

## 3. A case of its own, started by name

- **Red first**, `MeshHashInvarianceTests.cs`: two angles on this mesher give two mesh hashes, and on today's mesher one. Red: both share one.
- `CaseRevisionTests.cs`: wakes at -2, 0 and 3 degrees survive the dictionary; the schemes say `corrected`. Red: 0 and -2 are refused, the schemes are capped.
- `CfdRunPipelineTests.cs` on the fake substrate: foil staged, distance recorded, core count checked, wall law as for today's mesher, `CFD-MESH-TIP` carried to the end.
- One test for "the product's own wing mesher" replaces the six comparisons with `Structured`, in one place.
- **Files:** `TypedCaseModel.cs`, `StructuredCase.cs`, `OpenFoamCaseEmitter.cs`, `CfdCaseModels.cs`, `CfdCasePipelineService.cs`, `ICfdRunSubstrate.cs`, `CfdRunVerb.cs`.
- **Live proof, by the Coordinator:** the mesh step and the gate in WSL, no solve.

## 4. What reads the run

- **Red first**, `TruthfulValuesTests.cs`: samples within 0.4 mm of a rounded edge that run forward give no pin; the same 5 mm ahead of it do. Red: the pin appears along the whole span. The band is
  ten radii of the recorded edge, and without a recorded radius nothing changes.
- Retry and resume of such a run keep its mesher; another wake angle is refused. Red: `CFD-RETRY-CHANGED`.
- Time, disk and the tip question come from the run's mesher. Red: 2 hours, 3.8 GB, 8.8 mm.
- **Files:** `FlowArtifactExtractor.cs`, `StudioOrchestrator.cs`, `LiveSlice2DSynthesizer.cs`, `CfdCaseRun.cs`, `SolveTimeEstimate.cs`, `StudioStudy.cs`, `DifferenceFlood.cs` (words).

## 5. The class picks, the card offers

- **Red first**, `FoilClassTests.cs` and `MeshCardTests.cs`: the ellipse, the gull and the edited Swept take this mesher before anything is meshed, and the edited Swept only at 1.25 um or more; the other 86 family wings keep theirs. Red: no mesher.
- **No silent switch, in the pipeline:** with either mesher failing at each of its stages, exactly one mesher is called and one run is written. Plant: a second call after the failure.
- The card's choice gives a new run with `priorRunId` and `chosenBy: person`. A covered tip after today's failure offers this mesher; a tip with the share of one shown wing and the turn of another does not.
- **Seam with M1:** its list of shown wings gets one more column, the least first cell, and with it a new `RuleVersion`.
- **Files:** `FoilClassRule.cs`, `MeshCard.cs`, `CfdRunClass.cs`, `CfdCasePipelineService.cs`, `DESIGN.md`.

## 6. The same at every entry

- **Red first**, `StudioSolvePlanTests.cs`, `StudioSolveCliTests.cs`, `RunFromProductTests.cs`: Run area, `/solve confirm`, `/solve sweep`, `/solve resume` and `cfd-run` name the same mesher, rounding, time
  and disk for one wing. Red: the Studio setup refuses every mesher but `structured`.
- A sweep writes its mesher once and keeps it over pause and resume, also when the class rules change meanwhile.
- A run of each mesher on one wing refuses the comparison. A result shows the edges and "grid error not quantified" in the window, on the command line and in an export.
- **Files:** `SimReqParser.cs`, `StudioSolvePlan.cs`, `StudioSweepQueue.cs`, `StudioStudy.cs`, `StudioSolveConsole.cs`, `WorkbenchController.cs`, `RunWorkspaceView.axaml.cs`, `StudioWorkspaceView*.cs`, `RunCopy.cs`,
  `StudioCopy.cs`, `DESIGN.md`.

**After it:** the solves of the [proof plan](closing-tip-mesher.md). They wait for no slice: the proof program makes the same mesh.
