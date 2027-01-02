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
  Before any mesh: one blunt test piece at 0.40 mm, the product's snappyHexMesh settings, three named
  configurations, and the pass, fail and cannot-tell rule. No mesh has been run.
---

# M4 trial protocol — snappyHexMesh on a blunt trailing edge

Session `m4-trial`, branch `w9/m4-trial`, author Grok 4.7, reader Codex GPT-6.3 Astra. This is the page the step asks for before any mesh. The reader and the Coordinator answer it. No mesh is run from this page.

The question is one question. Can snappyHexMesh mesh one foil whose trailing edge has a real thickness, so that the unchanged gate R1–R5 passes? A pass makes this engine the candidate for foils that are not lofts (fillets, tubercles, scans). A fail is recorded, and the next engine is the one named below. The trial ends there.

A pass is a mesh-screen result. It is not a validation. SU2 and OpenFOAM on one mesh would share that mesh's grid error: agreement would test the setup and the reading of the results. This trial has no solve and no second solver.

## The test piece

The wing is the family wing `base`, the plain control in `WingFamily.Drawing` (`tests/CfdWorkbench.Core.Tests/WingFamily.cs:19-37`, drawn at `WingFamily.cs:61`).

| Length | Value |
|---|---|
| Full span | 900 mm |
| Half span, the case | 450 mm, mirror at the root |
| Root chord | 120 mm |
| Tip chord | 72 mm |
| Sweep | 40 mm, tip leading edge aft of the root |
| Droop | 2% of the half span |
| Twist | −2° at the tip |
| Thickness | 12% |
| Tip | open, flat cap, no corner radius |
| Section | the example foil's manufactured degree-5 section (`src/CfdWorkbench.Desktop/Assets/example.foil:2`, both sides end at one point) |

The case is the product's 3D wing case: half a wing, no water surface, fully turbulent, one mesh, no independent reference. The foil in this trial is still a loft. A fillet, a tubercle or a scan is not in the three meshes. Those shapes are what a pass would later be allowed to serve. Putting one of them in the trial would change two things at once.

**The trailing edge is opened to 0.40 mm.** After the section is placed, in each section plane, the upper and lower surfaces are cut where they are 0.40 mm apart, measured along the thickness direction in that plane. The piece behind the cut is dropped. A straight base closes the cut. The same 0.40 mm is used at every station, including the tip, in millimetres, not as a fraction of the chord. The foil coordinates are this blunt shape. The mesher is not asked to change them.

### Why 0.40 mm

Today's wings that the structured mesher accepts have a sharp trailing edge. `StructuredWingMesh` refuses a section whose trailing-edge gap is above 1e-9 m, which is 0.001 mm (`StructuredWingMesh.cs:1526-1528`). The family of 88 does not yet hold a trailing edge of real thickness (`docs/proof/wing-family/README.md:75`). The screen line for a sharp edge is "Computed for a sharp trailing edge; a built edge is not included." (`StudioVerdictWords.cs:126`). A recipe may store a thickness and still emit a wing whose edge is not measured (`MultiSectionRecipeSeeder.cs:31`, Ruling 417 D9).

What the product calls a built edge:

| Source | Thickness | Confidence |
|---|---|---|
| Export floor, label "app default, no source" | 0.30 mm | The label says there is no source (`Settings.cs:29-32`, Ruling 196) |
| `K3D-MFG-01` in code | at least 0.40 mm, or an explicit flagged override | The code floor (`MultiSectionRecipeSeeder.cs:11`) |
| The same rule in the knowledge text | thicken a 0.00 mm edge to 0.4–0.6 mm, with a 30–45° bevel | Inferred / Flagged, secondary synthesis `[K12]` (`docs/knowledge/hydrofoil-3d-wing-optimization/principles-and-physics.md:44`) |

0.40 mm is the low end of that band and the floor the wing-design path enforces. A 0.60 mm edge would leave more room for layers, so a pass there would not answer the thin end of the band. The 0.04 mm round the mesh is allowed to make is a hundredth of this edge, and it is a mesh measurement, not the foil. The 30–45° bevel is a second shape change, about shedding, and it is Flagged. The base in this trial is square to the thickness direction.

The mesh may still leave an edge by up to 0.04 mm. The run states the measured distance. The foil is not rewritten to match the mesh.

## Settings that all three share

These are the settings the product already writes when the mesher is snappy. The source is `ValidCaseMesh` (`CfdRunVerb.cs:613-619`) passed through `BuildSnappyHexMeshDict` and the block division in `OpenFoamCaseEmitter.cs`. The gate is not a setting of the mesher, and none of its limits move.

| Setting | Value | Where it is written |
|---|---|---|
| First-cell centre | 2.5 µm | `ValidCaseMesh.FirstLayerHeightMeters` |
| First-layer thickness | 5.0 µm | emitter sets `firstLayerThickness` to twice the centre (`OpenFoamCaseEmitter.cs:622`) |
| Layers asked | 20 | `ValidCaseMesh.SurfaceLayers` |
| Expansion asked | 1.18 | `ValidCaseMesh.ExpansionRatio` |
| `relativeSizes` | false | emitter |
| `featureAngle` | 130 | emitter. The comment there says 130 let layers wrap a sharp edge and 60 collapsed them. SPIKE-03 inferred the opposite on a sharp edge (`docs/proof/spike-03/verdict.md:130-132`). This trial does not vary the angle |
| `maxThicknessToMedialRatio` | 0.3 | emitter, line 633. S3 is the one change |
| `minThickness` | 0.50 µm | 0.2 times the first-cell centre (emitter line 623) |
| Surface level | (5 6) | `RefinementLevel` 5, emitter adds one |
| Background cell | 0.20 m | block divisions use `BaseCellSizeMeters * 4` (`OpenFoamCaseEmitter.cs:83-85`), and `BaseCellSizeMeters` is 0.05 m |
| Surface cell at level 5 / 6 | 6.25 mm / 3.125 mm | computed: 0.20 m / 32 and 0.20 m / 64 |
| `features` | empty | emitter line 599. S2 is the one change |
| `maxGlobalCells` | 8,000,000 | emitter. Not raised |
| Quality controls inside snappy | as the emitter writes them, including max non-orthogonality 65 and minimum face weight 0.05 | not loosened toward the gate |
| Domain | 12 chords upstream, 24 downstream, 6 half-spans to the side, 12 chords above and below | `DomainExtents` defaults (`TypedCaseModel.cs:15-19`). The chord in this trial is the 120 mm root |
| Box, in metres | x from −1.44 to 3.00, y from 0 to 3.15, z ±1.44 around the wing | computed on that chord. Same box for S1, S2 and S3 |
| Block divisions | 22 × 16 × 14 = 4,928 cells | computed, the emitter's rounding |

The structured route's first-cell centre is 1.40 µm at the checked speeds (`StructuredWingMesh.Options.ReferenceFirstLayerHeightMeters`). The snappy path does not use it. All three configurations use 2.5 µm. A pass at 2.5 µm does not say what 1.40 µm would do.

The product's reference chord is the mean chord (`ReferenceQuantities.cs:14`), the integral of chord over the span fraction (`WingEstimates.cs:37-44`). This round did not run that integral on the foil. The drawing's control points hold the root chord until eta 0.1 and then taper (`WingFamily.cs:162`). The integral of that control-point chord is 0.0984 m. Twelve of those lengths are 1.1808 m. The gate wants 10 lengths of the largest section chord, the 120 mm root, so 1.20 m (`docs/design/cfd-run-pipeline.md:477`). Twenty-four of those lengths are 2.3616 m against 2.40 m. A straight taper with no root hold is 0.096 m and is shorter. The spline the product integrates is not this control-point chord. Both figures are short of the gate. The design already says a mean-chord box can fail this check on a tapered wing (`cfd-run-pipeline.md:433`). The box above is built on the root. That is the box the design says passes while the largest chord is the root. It is the same box for all three configurations. It is not a change to the gate.

OpenFOAM is ESI v2512, the pin in ADR-0014. One rank or several is a run detail of the later round. Parallel snappy is not repeatable to the cell (`docs/proof/spike-03/verdict.md:113`). Each configuration is run once. The mesh identity is the written mesh.

## Wall distance and the layers

The wall distance wanted is a first-cell centre of 2.5 µm, so the first cell is 5.0 µm thick. Twenty layers are asked, at growth 1.18.

Computed stack, `h (r^n − 1) / (r − 1)`, with `h` = 5.0 µm and `r` = 1.18:

| Layers | Stack |
|---|---|
| 10 | 0.118 mm |
| 20 | 0.733 mm |

The gate wants at least 20 layers on at least 95% of the wing faces, and at least 10 layers on every wing face, including every face of the trailing-edge region (`MeshGateEvaluator.cs:159-177`). The 0.40 mm base is 0.20 mm from its middle to the wall. The 20-layer stack, 0.733 mm, is thicker than that base. The 10-layer stack, 0.118 mm, fits in the 0.20 mm. These lengths are computed. What snappy does with them is what the trial measures.

At the product's medial ratio of 0.3, a stack of 0.3 × 0.20 mm = 0.060 mm is the length that matches that ratio on the middle of the base. The documented control reduces layer growth where the stack is large beside the medial distance (`docs/knowledge/hydrofoil-workbench/08-simulation-openfoam-su2-interop.md:171-174`). 0.060 mm is below the 10-layer stack. That reading of the control is Inferred from the documented meaning. It is not a measurement.

The finest surface cell in the shared settings is 3.125 mm. The base is 0.40 mm, which is 0.128 of that cell. Computed: the shared settings do not put a cell across the base.

A smaller coupon with a 0.5 mm blunt edge, a 25 mm half span and a first cell of 8 µm already failed layer coverage under snappy, and one finer level made the layers worse (`docs/proof/spike-03/tip-bl-route/verdict.md:36-64`). That coupon is not this wing and not these three settings. It is why this trial does not go on to a fourth configuration if the layers fall as the cells get smaller.

## Cells and memory expected

Computed from the areas and the cell sizes above. The wetted area uses a factor 2.05 on the planform for a 12% section, plus a flat elliptical tip and the base. That factor is a model. The planform in the count is the straight trapezoid, 0.0432 m². The control-point planform is 0.04428 m², 2.5% larger, so these face counts sit about that far low. The memory bands do not move. The counts are computed, not validated. The castellated cells between the surface and the far field are not in the face count, so the face count is a floor on the layer cells only.

| | S1 and S3 | S2 |
|---|---|---|
| What was counted | wing surface at level 5, and again at level 6 | edge band only, levels 10 down to 5, three cells between levels |
| Surface faces | 2,284 at level 5; 9,137 at level 6 | 18,059 |
| Layer cells if all 20 grow | 46,000 to 183,000 | 361,000 on the band, plus the rest of the wing at level 5 |
| Memory scale | 3.10 and 3.82 kB per cell, from the two finished snappy runs that recorded RSS (1.43 GB on 374,422 cells, 3.28 GB on 1,059,695) | same scale |
| Memory at that scale | under 2 GB for a mesh of a few hundred thousand cells | about 2 to 4 GB if the mesh stays near the layer count; an 8,000,000-cell mesh is 32 GB at 4 kB a cell |

The 8,000,000-cell stop is the product's. It is not raised. A mesh that snappy writes because it hit that stop is a mesh, and the gate judges it. A process killed by the cap below, before a mesh exists, is "never ran".

## The three configurations

No other configuration is added after these, whatever the rows say.

| Id | The one change from the shared settings | Why it is the change |
|---|---|---|
| **S1** | None. The product dictionary and the blunt wing | Does the blunt edge alone, on the dictionary the product writes today, pass? |
| **S2** | `surfaceFeatureExtract` runs, and every edge it returns is put in `features` at level 10. The surface level stays (5 6). No edge is drawn by hand and none is removed | The shared cell is 3.125 mm and the base is 0.40 mm. Level 10 on a 0.20 m block is a 0.195 mm cell, which is 2.05 cells across the base |
| **S3** | `maxThicknessToMedialRatio` is 1.0 | The shared value is 0.3. This is the control the annotated dictionary names for a thin edge. The gate limits stay |

S2 does not also change the medial ratio. S3 does not also refine the edges. If the trial needs both at once, the trial has failed. There is no S4.

## What the gate is

`MeshGateEvaluator`, version 5 (`MeshGateEvaluator.cs:55`), `MeshKind.UnstructuredOpenFoam`, `FieldIsStationary` false. There is no solve, so y+ is not evaluated. A pass is not a y+ result. The result may be marked screen-only. The words on a screen, when this route is shown, follow DESIGN.md: a computed figure is marked computed, not validated (COPY-319's pair of words).

The code names four of the rules. The others sit in the same function and do not move either.

| | Rule | Limit |
|---|---|---|
| R1 | `checkMesh` failures, by name | any failed check fails, except a name that starts with "Cells with small determinant" or "Concave cells" (`MeshGateEvaluator.cs:112-117`, `284-286`) |
| R2 | cell determinant | reported, and not a failure on an unstructured mesh (`MeshGateEvaluator.cs:133-134`) |
| R3 | layers by region | leading-edge, trailing-edge, tip and root (`PolyMeshProbe.cs:208-238`). The edge regions are the first and last 5% of the local chord. The tip and the root are the outer and inner 2% of the span (`PolyMeshProbe.cs:42-45`). Each region has faces, and every face in it has at least 10 layers. Also at least 20 layers on at least 95% of wing faces, and at least 10 on every wing face |
| R5 | the wing patch against the staged surface | area within 1%, each side of the bounding box within 0.3 mm (`MeshGateEvaluator.cs:179-189`) |
| Domain | upstream and downstream | at least 10 and 20 chords of the largest section chord |
| Expansion | layer growth | at most 1.2 |
| The rest of the same function | volume, faces, cells, weight, angles | volume positive; no invalid, zero-area or open faces or cells; face weight at least 0.05; non-orthogonality at most 70°; internal skewness at most 4; boundary skewness at most 20 |

A missing region is a failure of R3. It is not "cannot tell".

The distance from the drawn surface is the family's `surface_mm`: the meshed wall against the drawn surface, cap included, both ways (`docs/proof/wing-family/README.md:94`). The drawn surface is the blunt wing. A value counts as within 0.3 mm only when it is below 0.25 mm, because the sampled measure can miss 0.050 mm. The distance is reported on every row that ran. It does not loosen R5 and it does not replace R5.

Every number in a row is finite. A number that is not finite makes that row a failure (FR-355).

## Pass, fail, and cannot tell

Each configuration has its own cap: **1,800 s** wall time, and **16 GB** peak resident set of the snappy process. 1,800 s is the cap at which an earlier finer snappy run was killed with no mesh (`docs/proof/spike-03/tip-bl-route/verdict.md:39`). 16 GB sits above the 3.28 GB of the larger of those two finished runs and below the 32 GB an 8,000,000-cell mesh would be at 4 kB a cell. A kill by either cap, before `checkMesh` and the gate have both read a mesh, is **never ran**.

| Word | When it is used |
|---|---|
| **Pass** | snappy wrote a mesh, `checkMesh` was read, and the gate above records no failure. The surface distance was measured and is finite. y+ is absent and is not required |
| **Fail** | a mesh was written and the gate records a failure, or a number the row must carry is not finite |
| **Cannot tell** | the cap killed the run before a mesh existed for `checkMesh` and the gate. The words in the row are "never ran". This is not a failure of the mesher |

The trial:

- **Passes** if one or more rows pass. That row's configuration is the candidate. The other rows stay in the table.
- **Fails** if at least one row ran and no row passed. The next engine is then cfMesh.
- **Cannot tell** if every row is "never ran". The next engine is not named, because snappy was not shown to fail.

cfMesh is next because its recorded failure is the same class: trailing-edge layer coverage 0.575 and expansion ratio p95 6.32 (`docs/reviews/forensic-review-rev2.md:98`). Gmsh grew the layers (coverage 0.9995 and 1.0) and failed non-orthogonality, skewness and negative volumes (`forensic-review-rev2.md:99-101`). A thicker edge was chosen for the layer failure, so Gmsh is not the next engine. Both stay recorded failures until a coupon of their own. This trial does not run them.

The failure mode of snappy does not rename the next engine.

## What a card of M1 may say today

Today, before any mesh of this trial, a card may say:

- "This foil is not a loft. A surface mesh is the route that fits it. That route has not passed the mesh checks."
- "snappyHexMesh, cfMesh and Gmsh are not offered. None of them has a pass on a trailing edge of real thickness."
- A cell count or a memory figure taken from this page is marked "Computed, not validated."

A card does not recommend this route, and it does not switch to it. The 57 of 88 family wings that the structured mesher keeps as drawn keep that mesh, node for node. This trial does not remesh them.

After the three rows exist, a card may add one of these, and no other:

- If the trial passed: "snappyHexMesh passed the mesh checks on one blunt trailing edge of 0.40 mm. It is a candidate for a foil that is not a loft. It is not validated, and y+ was not measured."
- If the trial failed: "snappyHexMesh did not pass the mesh checks on a 0.40 mm trailing edge. The next engine to try is cfMesh. It has not been tried on this edge."
- If the trial cannot tell: "The snappyHexMesh trial did not finish. There is no result to recommend."

If a passing row has `surface_mm` of 0.25 mm or more, the card also says the measured distance and does not call the mesh the drawing.

## What the later round adds, and what it does not

The later round runs S1, S2 and S3, each with its log, `checkMesh`, and this gate. It fills one table of three rows and applies the rule above. It keeps two pictures, chosen now: a cut through the layers at the trailing-edge base, and a cut through the layers at the tip.

Out of this trial: a solve, a second engine, product code, a change to any gate limit, a sharp trailing edge, a fourth configuration, a mesh of the 57 faithful wings.

## Claims

| Claim | Source | Confidence |
|---|---|---|
| The structured mesher refuses a trailing-edge gap above 0.001 mm | `StructuredWingMesh.cs:1526-1528` | Verified |
| The family base is span 900 mm, root 120 mm, tip 72 mm, 12%, open tip, sweep 40 mm, droop 2%, twist −2° | `WingFamily.cs:19-37`, `WingFamily.cs:61` | Verified |
| The snappy path uses a 2.5 µm centre, 20 layers, growth 1.18, level 5 | `CfdRunVerb.cs:613-619`, `CfdRunVerb.cs:634` | Verified |
| The first layer written is 5.0 µm, and the level-6 cell is 3.125 mm | emitter lines 83–85 and 622; the millimetres are computed | Verified for the formula, computed for the millimetres |
| A 20-layer stack at this growth is 0.733 mm, and a 10-layer stack is 0.118 mm | computed in this page | Computed |
| The base drawing's control-point chord integrates to 0.0984 m; 12 and 24 of those lengths are 1.1808 m and 2.3616 m | computed from `WingFamily.Share`. The product's spline integral was not run | Computed |
| The gate limits in the table are the evaluator's constants, version 5 | `MeshGateEvaluator.cs` | Verified |
| cfMesh and Gmsh failed R1–R5 as the forensic table says; snappy had no full layers at the trailing edge and the tip | `forensic-review-rev2.md:93-101`, `docs/proof/spike-03/verdict.md:121`, ADR-0014 Amendment 1 | Verified |
| Peak RSS of about 3 to 4 kB a cell will hold for this wing | two coupon runs only | Inferred. The caps exist because it may not |

STOP. No mesh until the reader and the Coordinator answer this page.
