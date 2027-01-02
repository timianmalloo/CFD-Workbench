---
id: design-closing-tip-mesher-consumers
title: "The closing-tip mesher: who assumes today's mesh"
type: design
status: proposed
owner: "@m2-closing"
phase: "Wave 9, step M2, round 1: the consumers"
tags: [openfoam, 3d-wing, structured-mesh, wing-tip, fr-376]
links:
  - { to: design-closing-tip-mesher, rel: implements }
review-by: "2027-03-31"
summary: >-
  Each reader of a wing mesh in the product, with file and line, and whether it takes the closing-tip mesh as it is.
---

# Who assumes today's mesh

Lines as of main at `04955e442`. "Ran on the case" means: the product's own code read the [first solve](../proof/closing-tip-mesh/first-solve/README.md) through `product-reads.cs`. The rest was
read in the source. M1 and M3 move some of these lines.

| Consumer | Works / must change |
|---|---|
| Patch names `wing`, `symmetry`, `farfield`; the writer ([StructuredWingMesh.cs:1109](../../src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs#L1109)) | Works. Seen in the solved case |
| Gate regions, layers, area ([PolyMeshProbe.cs:209](../../src/CfdWorkbench.Core/CfdRun/PolyMeshProbe.cs#L209)) | Works. Reads the files, no stations |
| Harvest of forces, residuals, y+ ([CfdOutputHarvester.cs:62](../../src/CfdWorkbench.Analysis/CfdRun/CfdOutputHarvester.cs#L62)) | Works. Ran on the case |
| Velocity boxes for streamlines ([FlowFieldSampling.cs](../../src/CfdWorkbench.Analysis/CfdRun/FlowFieldSampling.cs)) | Boxes are placed well. The sampling itself was not run |
| Studio's surface picture and section view ([FlowArtifactExtractor.cs:892](../../src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs#L892)) | Works by resampling to 25 rows. The tip's last mm is not drawn finely |
| **Studio's pin "Wall-shear reversal"** ([FlowArtifactExtractor.cs:117](../../src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs#L117)) and its readers in the orchestrator (709) and live slice (144) | **Must change.** It reports a separation along the whole span and suggests washout. All of it lies within 0.4 mm of the rounded edge |
| Lean ([StructuredMeshQuality.cs:181](../../src/CfdWorkbench.Core/CfdRun/StructuredMeshQuality.cs#L181)) | Gives numbers. Its faces were chosen for the other layout |
| `CellColumn`, core columns ([StructuredDeterminant.cs:58](../../src/CfdWorkbench.Core/CfdRun/StructuredDeterminant.cs#L58)) | Tests only. Left empty: this mesh has no cut cells |
| **Distance from the drawing** ([WingShapeDeviation.cs:89](../../src/CfdWorkbench.Core/CfdRun/WingShapeDeviation.cs#L89)) | **Must change.** Takes sections at stations; this wall is three nets round the rim |
| **Dictionary reader** ([StructuredCase.cs:73](../../src/CfdWorkbench.Core/CfdRun/StructuredCase.cs#L73)) | **Must change.** Refuses 0 and negative values, so a wake at 0 or -2 degrees |
| **Solver schemes** ([OpenFoamCaseEmitter.cs:499](../../src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs#L499)) | **Must change.** Any mesher but `Structured` gets the capped correction. The first solve used the uncapped one |
| **Five tests for `Structured`** in the pipeline ([370, 382, 396, 407, 417](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L370)) and one in resume (616); `WingRun` ([CfdCaseModels.cs:72](../../src/CfdWorkbench.Analysis/CfdRun/CfdCaseModels.cs#L72)) | **Must change.** Else no staged foil, no distance, no core check, another wall law |
| **Retry and tip question** ([CfdCaseRun.cs:24, 42](../../src/CfdWorkbench.Analysis/CfdRun/CfdCaseRun.cs#L24)) | **Must change.** Both take today's mesher: a retry would be refused, and the question asked about 8.8 mm that this mesh does not have |
| **Studio plan and sweep** ([StudioSolvePlan.cs:79, 193](../../src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs#L79), [StudioStudy.cs:599](../../src/CfdWorkbench.Analysis/Studio/StudioStudy.cs#L599)) | **Must change.** Accept only `structured`. A study must keep one mesher, and its disk need |
| Resume of a checkpoint ([CfdResumeGate.cs:136](../../src/CfdWorkbench.Analysis/CfdRun/CfdResumeGate.cs#L136)) | Works once the hash holds the angle |
| Difference picture ([DifferenceFlood.cs:37](../../src/CfdWorkbench.Core/Results/DifferenceFlood.cs#L37)) | Works, and will refuse two angles: their meshes differ. The refusal must say that |
| **Time told** ([SolveTimeEstimate.cs:12](../../src/CfdWorkbench.Core/Studio/SolveTimeEstimate.cs#L12)) | **Must change.** One number, 2 hours, for every wing |
| SU2's conversion (M3) | Easier: only whole hexahedra, nothing to split; the proof reader took such a mesh. By M3's 6.7 KiB a node it needs about 44 GiB. M3's guard must know this mesher |
