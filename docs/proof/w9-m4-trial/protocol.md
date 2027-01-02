---
id: proof-w9-m4-trial
title: "M4 trial protocol — snappyHexMesh on a blunt trailing edge (FR-378)"
type: proof-pack
status: in-review
owner: "@m4-trial"
phase: spike
tags: [w9, m4, fr-378, snappyhexmesh, mesh-gate, blunt-trailing-edge]
links:
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: depends-on }
  - { to: proof-wing-family, rel: relates-to }
  - { to: proof-spike-03, rel: relates-to }
  - { to: proof-spike-03-tip-bl-route, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-01"
summary: >-
  Before any mesh: one blunt test piece at 0.40 mm, three configurations, the cell count the caps
  come from, and one word for each way a row can end. No mesh has been run.
---

# M4 trial protocol — snappyHexMesh on a blunt trailing edge

Session `m4-trial`, branch `w9/m4-trial`, author Grok 4.7, reader Codex GPT-6.3 Astra. No mesh is run from this page. The question is whether snappyHexMesh can mesh one foil whose trailing edge has a real thickness, so the unchanged gate passes. A pass makes this engine the candidate for foils that are not lofts. A shown failure names cfMesh next. The trial ends there. There is no solve and no second solver.

## The surface

The wing is the family wing `base` (`tests/CfdWorkbench.Core.Tests/WingFamily.cs:19-37`, drawn at `WingFamily.cs:61`). Half span 450 mm of a 900 mm wing, mirrored at the root. Root chord 120 mm, tip chord 72 mm, sweep 40 mm, droop 2% of the half span, twist −2° at the tip, thickness 12%. The section is the example foil (`src/CfdWorkbench.Desktop/Assets/example.foil:2`).

The trailing edge is the aftmost place where the two sides are 0.40 mm apart. The piece behind that place is dropped. A straight base closes the cut. The same 0.40 mm is used at every station, in millimetres, not as a fraction of the chord. The tip is the flat cap, closed, with no corner radius. The half surface has a root cap at y = 0. That cap does not count as wetted area (`CfMeshSurface.cs:20`, `IsRootCap` at `CfMeshSurface.cs:149`).

A small generator beside this page, `blunt_surface.py`, writes the changed surface. It uses the product's loft (`Placement.Surface`) and `StlExport`. Before any mesh, `StlExport.Check` says Closed, and the measured gap is 0.40 mm within ±0.02 mm (`StlExport.PrintMm`, `StlExport.cs:36`) at ten stations: eta 0.05, 0.15, 0.25, 0.35, 0.45, 0.55, 0.65, 0.75, 0.85 and 0.95.

`surfaceFeatureExtract` uses includedAngle 150, fixed. The eMesh is in metres, fixed. The STL is in millimetres, and `scale 0.001` on the geometry entry (`OpenFoamCaseEmitter.cs:588-589`) does not scale an eMesh, so the extract reads a metre copy of the same STL. assume: v2512 keeps an edge whose face normals differ by more than 30°, the same angle as `resolveFeatureAngle` 30 (`OpenFoamCaseEmitter.cs:603`). A 90° base edge present in the eMesh, and a 10° loft crease absent, would confirm it.

0.40 mm is the floor the wing-design path enforces (`MultiSectionRecipeSeeder.cs:11`). The export floor of 0.30 mm is labelled as having no source (`Settings.cs:29-32`). The structured mesher refuses a gap above 1e-9 m, which is 0.000001 mm (`StructuredWingMesh.cs:1526-1528`). The 0.04 mm a mesh may round an edge by is a tenth of this 0.40 mm edge, and it is a mesh measurement, not the foil (`docs/proposals/mesh-strategy-openfoam-su2.md:44`).

## What all three share

The dictionary is the one the product writes for snappy (`ValidCaseMesh`, `CfdRunVerb.cs:618-619`, through `BuildSnappyHexMeshDict`). The gate is not a mesher setting.

| Setting | Value | Where |
|---|---|---|
| First-cell centre, first layer, minimum thickness | 2.5 µm, 5.0 µm, 0.50 µm | emitter lines 622–623 |
| Layers asked, expansion asked | 20, 1.18 | `ValidCaseMesh` |
| featureAngle, resolveFeatureAngle | 130, 30 | emitter lines 626 and 603. Neither is varied |
| maxThicknessToMedialRatio | 0.3 | emitter line 633. S3 changes it |
| features | empty | emitter line 599. S2 and S3 fill it |
| Surface level, background cell | (5 6), 0.20 m | level 5 plus one; divisions use `BaseCellSizeMeters * 4` (lines 83–85) |
| Cell at level 6, cell at level 10 | 3.125 mm, 0.195 mm | 0.20 m / 64 and 0.20 m / 1024 |
| maxGlobalCells; snappy maxNonOrtho; relaxed maxNonOrtho | 8,000,000; 65; 75 | lines 596, 639 and 653 |
| Block divisions | 22 × 16 × 14 = 4,928 | the emitter's rounding on the box below |

The root-chord override. The emitter builds the box on `Reference.CRef`, the mean chord (`OpenFoamCaseEmitter.cs:187-194`, `ReferenceQuantities.cs:14`). The gate divides that box by the largest section chord, passed as `RootChordMeters` (`CfdCasePipelineService.cs:375`, `ICfdRunSubstrate.cs:487-491`). On every row the box uses the 120 mm root instead: x from −1.44 to 3.00, y from 0 to 3.15, z ±1.44. S1 is otherwise what the product writes today.

The relaxed 75° is the emitter's `relaxed { maxNonOrtho 75; }` (`OpenFoamCaseEmitter.cs:653`). The gate fails a mesh above 70° (`MeshGateEvaluator.cs:60`). Snappy may keep a cell the gate rejects. The expansion the gate reads is the measured p95 over the wing's columns (`ICfdRunSubstrate.cs:507`), and the limit is 1.2 (`MeshGateEvaluator.cs:68`, `MeshGateEvaluator.cs:155`). The asked ratio stays 1.18.

The layer stack is `h (r^n − 1) / (r − 1)`, with h = 5.0 µm and r = 1.18. Ten layers are 0.118 mm. Twenty layers are 0.733 mm. The base is 0.20 mm from its middle to the wall. Ratio 0.3 stops the stack at 0.060 mm. Ratio 1.0 stops it at 0.200 mm.

## The three configurations

No fourth configuration is added, whatever the rows say.

| Id | The change | Expected before the run, and the number |
|---|---|---|
| **S1** | None, apart from the root-chord override | A shown failure. The base is 0.128 of the 3.125 mm cell, and 0.060 mm is under the 0.118 mm of ten layers |
| **S2** | Every extracted edge goes in `features` at level 10. The surface level stays (5 6). No edge is drawn or removed | A shown failure. The 0.195 mm cell gives 2.05 cells across the base, and the stack is still stopped at 0.060 mm |
| **S3** | S2, plus `maxThicknessToMedialRatio` 1.0 | The only row that meets both obstacles: 2.05 cells across the base, and 0.118 mm under the 0.200 mm cap. Twenty layers on the base are not expected, because 0.733 mm is over 0.200 mm |

## Cells, caps, and where the rows run

Computed, not meshed. The wetted area is 0.0891 m²: 2.05 times the straight planform 0.0432 m², plus the flat tip and the base, and not the root cap. Each shell is 3 cells thick (`nCellsBetweenLevels`, emitter line 598). Each edge band is a fluid-side tube, 7 cells across by 4 into the fluid, along 1.294 m of extracted edge (both base junctions, the tip outline, the root outline). Overlap is left in, so the count is high. Part counts are rounded to the cell. Totals are the sums before rounding.

| Part | Cells |
|---|---|
| Background, level 0 | 4,928 |
| Refinement box, level 2 | 1,366 |
| Shell, level 1, surface plus the outside of the box | 605 |
| Shell, level 2 | 107 |
| Shell, level 3 | 428 |
| Shell, level 4 | 1,711 |
| Shell, level 5 | 6,844 |
| Shell, level 6 | 27,376 |
| Edge band, level 7, S2 and S3 | 23,184 |
| Edge band, level 8 | 46,368 |
| Edge band, level 9 | 92,735 |
| Edge band, level 10 | 185,471 |
| Castellated, S1 | 43,363 |
| Castellated, S2 and S3 | 391,121 |
| Twenty layers if they all grow, S1 | 182,504, together 225,867 |
| Twenty layers if they all grow, S2 and S3 | 1,237,913, together 1,629,034 |

The memory scale is 3.82 kB a cell, from 1.43 GB on 374,422 cells. The other finished run was 3.10 kB a cell, 3.28 GB on 1,059,695 (`docs/proof/spike-03/tip-bl-route/verdict.md:49`). At 3.82 kB, S1 is 0.86 GB. S2 and S3 are 6.22 GB. Twice that is 12.4 GB. S2 and S3 fit in 16 GB by this count. Eight million cells, the product stop, would be 30.6 GB, and that stop is not raised.

The caps sit above that count, so the cap does not decide the row by itself. The memory cap is **14 GB** peak resident set of the one process. The time cap is **8,000 s** wall time. The time scale is those two serial runs, 238 s and 1,628 s, as cells to the power 1.85, which gives about 3,600 s for the S2 count. Eight thousand seconds is above twice that. The same caps apply to S1.

A 16-core solve has this computer. The scripts run unchanged, as one process, one row after another (S1, then S2, then S3), in either place: the Linux of this computer after that solve, or a GitHub-hosted Linux, x64, 4 cores, 16 GB, with OpenFOAM ESI v2512 from the publisher's packages. The row records the processor model and `uname -m`.

## The gate, and one word for each end

`MeshGateEvaluator` version 5, unstructured, and not stationary, so y+ is not required. R1: any failed `checkMesh` name fails, except a name that starts with "Cells with small determinant" or "Concave cells" (`MeshGateEvaluator.cs:112-117`). R2: the determinant is reported and is not a failure on this mesh. R3: at least 10 layers on every face of the leading edge, the trailing edge, the tip and the root, at least 20 layers on 95% of the wing faces, and at least 10 on every wing face (`MeshGateEvaluator.cs:159-177`). A missing region fails R3. R5: the wing-patch area within 1%, and each side of the box within 0.3 mm. The domain check is at least 10 and 20 chords of the largest section chord, which is what the root-chord override is for. The expansion check is the measured p95, at most 1.2. Also: volume positive; no invalid, zero-area or open faces or cells; face weight at least 0.05; non-orthogonality at most 70°; internal skewness at most 4; boundary skewness at most 20.

The gate refuses a missing measure as NaN or null (`ICfdRunSubstrate.cs:482`). On this page that row is unmeasured. It is not a shown failure.

| End | Word |
|---|---|
| A cap kills the run before a mesh exists | unmeshed |
| A cap kills it after a mesh exists and before checkMesh | unchecked |
| A cap kills it after checkMesh and before the gate | ungated |
| The process crashes | crashed |
| A log cannot be read | unreadable |
| A measure is missing | unmeasured |
| Every measure is present and the gate records a failure | failed |
| Every measure is present and the gate records no failure | passed |

The trial is **passed** if any row is passed. It is **failed** if any row is failed and none is passed. That is a shown failure, and the next engine is cfMesh. It is **incomplete** if no row is passed or failed. Incomplete and failed are two words. cfMesh's recorded failure is the same class, trailing-edge layer coverage 0.575 and expansion p95 6.32 (`docs/reviews/forensic-review-rev2.md:98`). Gmsh grew the layers and failed non-orthogonality, skewness and negative volumes (`forensic-review-rev2.md:99-101`). This trial does not run them.

Every row keeps the mesh, or its hash and the path where it lies; the dictionaries; the exit status; the wall time and the peak memory; the checkMesh log; the gate output; and the processor type. A row with no mesh keeps that absence in the same fields.

## What a card may say

Before the rows exist, a card may say that this route has not passed the mesh checks, that snappyHexMesh, cfMesh and Gmsh are not offered, and that a figure from this page is computed, not validated. It does not switch to this route. The 57 family wings the structured mesher keeps are not remeshed.

After the rows, a card may add one of these, and no other. Passed: snappyHexMesh passed the mesh checks on one blunt edge of 0.40 mm. It is a candidate for a foil that is not a loft. It is not validated, and y+ was not measured. Failed: snappyHexMesh did not pass the mesh checks on a 0.40 mm trailing edge. The next engine to try is cfMesh. It has not been tried on this edge. Incomplete: the trial did not finish. There is no result to recommend.

Out of this trial: a solve, a second engine, product code, a change to any gate limit, a sharp trailing edge, a fourth configuration.

STOP. No mesh until the reader and the Coordinator answer this page.
