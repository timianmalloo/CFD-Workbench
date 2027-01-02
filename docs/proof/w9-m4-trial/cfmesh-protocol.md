---
id: proof-w9-m4-cfmesh-protocol
title: "M4 trial protocol — cfMesh on a blunt trailing edge (FR-378)"
type: proof-pack
status: in-review
owner: "@m4-cfmesh"
phase: spike
tags: [w9, m4, fr-378, cfmesh, cartesianmesh, mesh-gate, blunt-trailing-edge]
links:
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: depends-on }
  - { to: proof-w9-m4-trial, rel: depends-on }
  - { to: proof-w9-m4-result, rel: depends-on }
  - { to: proof-w6a-valid-case, rel: relates-to }
  - { to: proof-win-cfmesh-r153, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-01"
summary: >-
  Before any cfMesh run: the same 0.40 mm blunt piece, the same unchanged gate and judge,
  every C1/C2 meshDict keyword verified against the shipped OpenFOAM v2512 cfMesh source
  (with source contradictions corrected pre-run and enforced by a preparer keyword allow-list),
  split per-row CI jobs with 12.0 GiB RSS watch on every step and one joint verdict job.
---

# M4 trial protocol — cfMesh on a blunt trailing edge

Branch `w9/m4-cfmesh`. No mesh is run from this page. Both `snappyHexMesh` trials on the 0.40 mm blunt piece failed (`docs/proof/w9-m4-trial/result.md`): S1–S3 and T1 did not hold layers even on the smooth interior (T1 ended at 6.1% at 20+ layers and 23.7% at 10+). Step 5 of `docs/proposals/mesh-strategy-openfoam-su2.md` and `result.md` name **cfMesh** (`cartesianMesh`) as the next engine.

The question is whether cfMesh can mesh the exact same 0.40 mm blunt piece so that the unchanged `MeshGateEvaluator` v5 (R1–R5) passes. A pass makes cfMesh the candidate for foils that are not lofts, and nothing more. A shown failure names Gmsh next. There is no solve and no second solver.

## The surface, named patches, and feature edges

The piece is unchanged from Trials 1 and 2 (`BluntSurface.Build` in `docs/proof/w9-m4-trial/prepare/BluntSurface.cs`): family wing `base`, half span 450 mm, root chord 120 mm, tip chord 72 mm, sweep 40 mm, droop 2% of half span, twist −2° at the tip, thickness 12%, flat tip cap, closed genus-0 STL (64,958 triangles, Euler 2, zero unpaired edges, half wetted area 0.088935 m², solid volume 353,874.145 mm³), cut where upper and lower skins are 0.40 mm apart and closed with a straight base (all ten spanwise stations measured at 0.4000 mm, within ±0.02 mm).

Unlike `snappyHexMesh`, `cartesianMesh` meshes one closed fluid-domain surface with named patches (`CfMeshSurface.Build`, `src/CfdWorkbench.Core/CfdRun/CfMeshSurface.cs`). The preparer builds `constant/triSurface/domain.stl` in metres from the blunt wing STL and the same root-chord-overridden domain box used in Trials 1 and 2 (`Reference.CRef = 0.120 m`, box x ∈ [−1.440, 2.998], y ∈ [0, 3.150], z ∈ [−1.453, 1.447] m; upstream 12c ≥ 10c, downstream 24c ≥ 20c):

- `wing`: the blunt half-wing wetted skin, tip cap, and 0.40 mm trailing-edge base, with root cap omitted and normals flipped out of the fluid.
- `symmetry`: the y = 0 plane rectangle minus the root section loop.
- `farfield`: the five outer box faces.

Both the preparer (`CasePreparer.VerifyDomainStlClosureAndWinding`) and `CfMeshSelfTests` verify closure and outward-from-fluid winding on the written ASCII `domain.stl`: zero degenerate triangles, zero open edges, zero non-manifold edges, every shared edge traversed once in each direction (consistent manifold orientation), and strictly positive signed volume `V = (1/6) Σ A·(B×C)` matching `V_box − V_wing` to `< 1e-6` relative error (with negative tests rejecting an open-edge surface and an inverted-winding surface).

`constant/triSurface/wing.stl` (the binary millimetre blunt STL) is also staged beside `domain.stl` so `TrialJudge` measures R5 area and bounding-box deviation against the exact same reference STL as Trials 1 and 2.

Feature edges are extracted by the product's own command (`ICfdRunSubstrate.cs:242`, ADR-0014 Security Note):

```text
surfaceFeatureEdges -angle 30 constant/triSurface/domain.stl constant/triSurface/domain.fms
```

Per cfMesh source (`cartesianMeshGenerator.C:361-370`, `triSurfacePatchManipulator.C:118-262`), `surfaceFeatureEdges` preserves patch names (`wing`, `symmetry`, `farfield`), marks every edge whose adjacent face normals differ by more than 30° as a feature edge, and writes `.fms`. When `cartesianMesh` reads an `.fms` with feature edges, `triSurfacePatchManipulator::surfaceWithPatches(&meshDict_)` splits patches along those feature edges into `<patch>_<idx>` sub-patches and rewrites `localRefinement`, `patchBoundaryLayers`, and `renameBoundary` in memory before `renameBoundaryPatches` merges them back to `wing`, `symmetry`, and `farfield`.

One command from the repository prepares both rows (`C1`, `C2`), verifies the 0.40 mm gaps, proves `domain.stl` closure and winding, validates every `system/meshDict` keyword against the v2512 source allow-list and `OpenFoamCaseEmitter.ValidateNoUnsafeTokens`, checks the C1-vs-C2 diff guard, and writes `hashes.sha256` and `trial-meta.json`:

```text
dotnet run --project docs/proof/w9-m4-trial/prepare -c Release -- prepare --trial cfmesh <work-dir>
```

## How cfMesh differs from snappyHexMesh on THIS geometry

- **Meshing and layer mechanism.** `snappyHexMesh` starts from an external `blockMesh`, casts rays, snaps, and then displaces internal nodes inward while rejecting layers face-by-face whenever an OpenFOAM quality check fails (T1: 6.1% at 20+, 23.7% at 10+, 0% at LE and tip). `cartesianMesh` (`cartesianMeshGenerator.C:265-315`) builds an inside-out octree template inside the closed `.fms`, snaps vertices and feature edges, adds one base extruded boundary-layer cell across all patches (`generateBoundaryLayers`), runs `optimiseFinalMesh` (which, when `optimiseLayer 1` and no `anisotropicSources`, calls `refineBoundaryLayers` in `specialMode_` to carve out the 20-layer stack envelope as an inner cell, then runs `boundaryLayerOptimisation` on its hair edges, then locks the layer and untangles the core), and finally calls `refBoundaryLayers` to split that envelope into `nLayers = 20` layers followed by `untangleBoundaryLayer`.
- **Why cfMesh might do better here.**
  1. *Patch-wide layer insertion.* Even on the **sharp** trailing edge in W6a Configuration 3 (`docs/proof/w6a-valid-case/HANDOFF.md:138`), cfMesh achieved 97.0% at 20+ layers, 97.1% at 10+, 100% on leading edge and root, and a 5.0 µm median first layer — far above snappyHexMesh T1's 6.1% / 23.7%.
  2. *Blunt base removes the zero-thickness pinch.* In W6a Configuration 3 (`docs/adr/0014-openfoam-wsl2-windows-nvidia.md` Amendment 1; `docs/reviews/forensic-review-rev2.md:98`), cfMesh's worst R3 failure sat at the sharp trailing edge (TE 10+ = 0.575) where opposing skins met at zero thickness. The 0.40 mm flat base separates upper and lower skins by 0.40 mm with two clean 90° feature edges preserved in `domain.fms`.
- **Why cfMesh might do worse here.**
  1. *Quality defects kept instead of dropped.* Where `snappyHexMesh` drops layers to stay valid, `cartesianMesh` keeps the layer topology and tries to untangle it. If `untangleLayers`/`optimiseLayer` cannot resolve a tight corner or thin base, cfMesh writes negative-volume cells, inverted face pyramids, extreme non-orthogonality, extreme skewness, or tiny face weights (W6a Config 3: min volume −2.42e-10, 12,779 inverted faces, non-orthogonality 178.2°, skewness 15,819, face weight 5.2e-5).
  2. *Stack thickness vs template cell size and growth ratio.* The asked 20-layer stack (`h0 = 5.0 µm`, `r = 1.18`) is 0.733 mm tall (10 layers = 0.118 mm; 20th layer = 0.116 mm; `docs/proof/w9-m4-trial/limits.py`). Because `optimiseLayer 1` activates `specialMode_` (`refineBoundaryLayersFunctions.C:326-329, 688-725`), cfMesh adds one outer buffer layer (`nLayers + 1 = 21`), so reaching the full 0.733 mm stack at `h0 = 5.0 µm` asks for ~0.870 mm of room along the hair edge (`0.733 mm` inner envelope + `0.137 mm` buffer). Wherever the hair edge length `magv` is shorter than ~0.870 mm (including C2's 0.78125 mm wing cells, the 0.195 mm TE cells, or hair edges thinned by `boundaryLayerOptimisation` at concave curvature / cell-face intersections), `firstThickness` scales down proportionally below 5.0 µm while keeping the geometric ratio `r = 1.18`; wherever `boundaryLayerOptimisation` or `untangleBoundaryLayer` moves layer nodes under sharp corners, `ExpansionRatioP95` can spike past 1.2 (W6a Config 3 measured 6.32).
  3. *Silent exit-0 early termination.* On v2512, `cartesianMeshGenerator` catches `...` (`cartesianMeshGenerator.C:397-401`), prints `"Meshing process terminated!"`, writes whatever intermediate mesh exists (`cartesianMesh.C:60`), and still exits 0 (W6a run `43f3fa05`, `ICfdRunSubstrate.cs:255-258`). Both `run-cfmesh.sh` and `TrialJudge` treat that banner (or an empty `log.cartesianMesh`, or missing mesher exit metadata) as `crashed`, never a judged mesh.
  4. *Symmetry-plane warp.* In W6a run `b3698f67`, cfMesh moved `symmetry` points off y = 0 by up to 0.58 mm; the emitter uses `type symmetry;` (not `symmetryPlane`), and R1–R5 does not gate symmetry-plane flatness.

## Source verification of every C1 and C2 keyword (OpenFOAM v2512)

Checked directly against the exact cfMesh source pinned by OpenFOAM v2512 (`OpenFOAM-v2512` `.gitmodules` → `https://gitlab.com/openfoam/community/cfmesh`, submodule `plugins/cfmesh` commit `66409e8686f94643939656fda172f0f35ad5696c`, inspected in `.tmp-cfd/cfmesh-src`, never executed).

### Claims contradicted by the v2512 source and corrected BEFORE any run

1. **`reCalculateNormals` is silently ignored by the layer optimiser (`boundaryLayerOptimisation.C:198`).** Both `OpenFoamCaseEmitter.cs:238` and cfMesh's own validator `checkMeshDict.C:565` spell this `reCalculateNormals` (capital `C`), but `boundaryLayerOptimisation::readSettings` reads `"recalculateNormals"` (lowercase `c`, default `true`). **Corrected now:** the preparer normalizes `reCalculateNormals 1;` → `recalculateNormals 1;` in both C1 and C2 (leaving product code `OpenFoamCaseEmitter.cs` untouched per protocol scope), and the preparer keyword guard refuses `reCalculateNormals`.
2. **`objectRefinements.*.cellSize` over-refines exact powers of 2 by +1 octree level (`objectRefinement.C:111-130`).** Unlike `localRefinement` (`meshOctreeCreatorCreateOctreeBoxes.C:415-433`), `objectRefinement::calculateAdditionalRefLevels(maxCellSize)` increments `additionalRefLevel_` whenever `cellSize_ <= s*(1+SMALL)` starting at `s = maxCellSize`, so `cellSize = maxCellSize / 2^k` receives `additionalRefLevel_ = k + 1` (half the cell size, 8× the volume cells). Consequently: (a) the inherited `wake` box (`cellSize 0.0125 = 0.05/4`) actually refines to level 3 (**6.25 mm**, not 12.5 mm), and (b) our earlier C2 TE boxes (`cellSize 0.0001953125 = 0.05/256`) would have refined to level 9 (**0.0977 mm**, 8× the TE core cells, risking RAM overflow). **Corrected now:** C2's `te_0`–`te_4` boxes use `additionalRefinementLevels 8;` (`objectRefinement.C:79`), which bypasses `calculateAdditionalRefLevels` and gives the exact intended `0.05 / 2^8 = 0.0001953125` m (0.1953 mm = 2.05 cells across the 0.40 mm base).
3. **`featureSizeFactor` does NOT cap flat-wall stack thickness at `featureSizeFactor × cellSize` (`boundaryLayerOptimisationThickness.C:193-214, 249-269`).** It is never multiplied by the template cell size on a flat wall. It caps hair-edge length only (a) where neighbouring hair edges converge (`alpha + beta < pi`, concave curvature) to `featureSizeFactor * magDv * sin(beta) / sin(gamma)` (fraction of distance to the converging-ray intersection), and (b) in `calculateThicknessOverCell` where a hair ray hits another face of its owner cell, to `featureSizeFactor * mag(intersection - sp)`. **Corrected now:** the false `0.469 mm` / `0.625 mm` / `0.156 mm` flat-wall ceiling claims are removed from C1 and C2 below; raising `featureSizeFactor` from `0.3` to `0.8` in C2 is retained solely to relax concave-curvature and corner-ray clipping.
4. **`relThicknessTol` IS read in `optimisationParameters`, with default `0.15` (not `0.1`) on the active code path, and caps spatial slope `Δh / Δs` (`boundaryLayerOptimisation.C:77, 221`, `boundaryLayerOptimisationThickness.C:217-223`).** It limits `(retHeight - suggestedNeiHeight) / magDv <= relThicknessTol` (a dimensionless tangent slope, not a fractional thickness jump).
5. **`refinementThickness` rounds up to integer parent-level neighbour rings (`meshOctreeModifierRefineSelectedBoxes.C:586-722`).** At each parent octree level `cs`, cfMesh marks `max(ceil(refinementThickness / cs), 1)` 26-connected neighbour rings. For `refinementThickness 0.002` m at parent level `cs = 0.0015625` m, `ceil(0.002 / 0.0015625) = 2` parent rings → a **3.125 mm** shell (4 cells of 0.78125 mm) around `wing` (at least 2.0 mm as intended, slightly wider).
6. **`allowDiscontinuity` acts per `detectBoundaryLayers` layer group (`refineBoundaryLayers.C:501-510`, `refineBoundaryLayersFunctions.C:219-252`).** Setting `allowDiscontinuity 1` on `wing` marks `wing` in `protectedValue` without raising `maxNumLayers` for other unprotected patches sharing the same `detectBoundaryLayers` layer group (stopping layer bleed to `symmetry`/`farfield` where they share a group, and acting as a no-op where a 90° feature corner already separates them into distinct groups).

### Keyword table (every C1 and C2 keyword, verified in `plugins/cfmesh` @ `66409e8686`)

| Sub-dictionary | Keyword | Read at (`meshLibrary/...:line`) | Unit / Type | Default | Interaction with other keywords |
|---|---|---|---|---|---|
| *(root)* | `surfaceFile` | `cartesianMesh/cartesianMeshGenerator/cartesianMeshGenerator.C:346` | path string (relative to case) | none (fatal) | Loads `domain.fms`; if feature edges exist, `triSurfacePatchManipulator::surfaceWithPatches(&meshDict_)` (`:365`) splits patches and expands `localRefinement`, `patchBoundaryLayers`, `renameBoundary`. |
| *(root)* | `maxCellSize` | `utilities/octrees/meshOctree/meshOctreeCreator/meshOctreeCreatorCreateOctreeBoxes.C:62`, `AdjustOctreeToSurface.C:264`, `checkMeshDict/checkMeshDict.C:46` | metres (`scalar > 0`) | none (fatal) | Sets root cube and `globalRefLevel_`; reference size for `localRefinement.cellSize`, `objectRefinements.cellSize`, and `additionalRefinementLevels`. |
| `localRefinement.<patch>` | `cellSize` | `meshOctreeCreatorCreateOctreeBoxes.C:410-433` (`checkMeshDict.C:155`) | metres (`scalar >= 0`) | none (`nLevel=0`; ignored if `additionalRefinementLevels` set) | Smallest `nLevel >= 0` with `maxCellSize / 2^nLevel <= cellSize`. For `0.05`: `0.0015625` → `nLevel=5` (1.5625 mm); `0.00078125` → `nLevel=6` (0.78125 mm). |
| `localRefinement.<patch>` | `refinementThickness` | `meshOctreeCreatorCreateOctreeBoxes.C:437`, `AdjustOctreeToSurface.C:149`, `meshOctreeModifierRefineSelectedBoxes.C:586-722` | metres (`scalar >= 0`) | `0.0` m | Expands refinement by `max(ceil(refinementThickness / cs), 1)` 26-connected neighbour rings at each parent level `cs`; `0.002` m at `1.5625` mm gives 2 rings = `3.125` mm of `0.78125` mm cells. |
| `objectRefinements.<obj>` | `type` | `utilities/octrees/meshOctree/refinementControls/objectRefinement/newObjectRefinement.C:50`, `boxRefinement.H:76` | word (`box`) | `"objectRefinement"` (fatal) | Runtime-selects `boxRefinement`. |
| `objectRefinements.<obj>` | `cellSize` | `objectRefinement/objectRefinement.C:68, 111-130` (`AdjustOctreeToSurface.C:270`) | metres (`scalar >= 0`) | `-1.0` (unset) | Converted via `cellSize_ <= s*(1+SMALL)` starting at `s = maxCellSize` → exact `maxCellSize / 2^k` gets `additionalRefLevel_ = k + 1` (`wake` `0.0125` → level 3 = **6.25 mm**). Takes precedence over `additionalRefinementLevels`. |
| `objectRefinements.<obj>` | `additionalRefinementLevels` | `objectRefinement/objectRefinement.C:79` (`AdjustOctreeToSurface.C:272`) | integer levels (`label >= 0`) | `0` | Used when `cellSize` is absent; adds directly to `globalRefLevel_`. C2 `te_0`–`te_4` set `8` → exact `0.05 / 2^8 = 0.1953125` mm. |
| `objectRefinements.<obj>` | `centre` | `objectRefinement/boxRefinement.C:199` (`:101-104`) | metres (`vector (x y z)`) | none (fatal) | Box centre; box AABB is `centre ± 0.5*(lengthX, lengthY, lengthZ)`. |
| `objectRefinements.<obj>` | `lengthX`, `lengthY`, `lengthZ` | `objectRefinement/boxRefinement.C:207, 215, 223` (`:101-104`) | metres (`scalar`) | none (fatal) | Full box side lengths in X, Y, Z; halved around `centre` for `box.overlaps(bb)`. |
| `boundaryLayers.patchBoundaryLayers.<patch>` | `nLayers` | `utilities/boundaryLayers/refineBoundaryLayers/refineBoundaryLayers.C:472`, `Functions.C:193-253, 326-329, 688-725` | integer (`label`; `<2` disables) | `1` (`globalNumLayers_`, `:55`) | Splits base layer hair edges into `nLayers` cells (`nLayers + 1` in `specialMode_` to add a buffer layer); without `allowDiscontinuity 1`, propagates `max` across unprotected patches in the same `detectBoundaryLayers` group. |
| `boundaryLayers.patchBoundaryLayers.<patch>` | `thicknessRatio` | `refineBoundaryLayers.C:478`, `Functions.C:688-725` | dimensionless (`scalar >= 1.0`) | `1.0` (`:56`) | Geometric growth `h_i = firstThickness * r^i`; final node pinned at `e.end()`. |
| `boundaryLayers.patchBoundaryLayers.<patch>` | `maxFirstLayerThickness` | `refineBoundaryLayers.C:488`, `Functions.C:326-329, 688-725` | metres (`scalar > 0`) | `VGREAT` (`:57`) | Caps `firstThickness = min(maxFirstLayerThickness, magv / sum(r^i))`; in `optimiseLayer 1` `specialMode_`, an extra buffer layer is added (`nLayers + 1 = 21`), so the full `0.733` mm 20-layer stack asks for ~`0.870` mm of room (`magv >= 0.870` mm: `0.733` mm inner envelope + `0.137` mm buffer) and scales down proportionally when `magv < 0.870` mm. |
| `boundaryLayers.patchBoundaryLayers.<patch>` | `allowDiscontinuity` | `refineBoundaryLayers.C:504` (`:273-290`), `Functions.C:219-252` | boolean (`0`/`1`) | `false` (`0`) | Marks patch in `protectedValue` without raising `maxNumLayers` for other unprotected patches sharing a `detectBoundaryLayers` layer group. |
| `boundaryLayers` | `untangleLayers` | `utilities/smoothers/geometry/meshOptimizer/optimizeMeshFV.C:429` | boolean (`0`/`1`) | `true` (`1`, `:419`) | After final 20-layer split (`cartesianMeshGenerator.C:169`): `1` runs `optimizeLowQualityFaces()` + `untangleMeshFV(2, 50, 1, true)`; `0` throws `std::logic_error` on any invalid pyramid. |
| `boundaryLayers` | `optimiseLayer` | `optimizeMeshFV.C:327`, `boundaryLayerOptimisation.C:187` | boolean (`0`/`1`) | `false` (`0`, `:321`) | Enables `specialMode_` buffer split + `boundaryLayerOptimisation` + locked-layer core untangle; if `0`, `optimisationParameters` is never read. |
| `boundaryLayers.optimisationParameters` | `nSmoothNormals` | `boundaryLayerOptimisation/boundaryLayerOptimisation.C:204`, `Normals.C:580, 868` | integer iterations (`label >= 0`) | `5` (`:50, 76`) | Normal-averaging passes for boundary and internal hair edges. |
| `boundaryLayers.optimisationParameters` | `maxNumIterations` | `boundaryLayerOptimisation.C:232`, `Functions.C:584` | integer outer passes (`label >= 0`) | `5` (`:49, 75`) | Outer iteration cap repeating normal/thickness passes while exiting-face hair edges thin. |
| `boundaryLayers.optimisationParameters` | `featureSizeFactor` | `boundaryLayerOptimisation.C:210-218`, `Thickness.C:193-214, 249-269` | dimensionless in `[0, 1)` | `0.3` (`:52, 78`) | Scales converging-hair intersection distance (`magDv*sin(beta)/sin(gamma)`) and owner-cell face-ray hit distance (`mag(hit-sp)`); inactive on non-converging flat walls. |
| `boundaryLayers.optimisationParameters` | `recalculateNormals` | `boundaryLayerOptimisation.C:198`, `Normals.C:557, 827` | boolean (`0`/`1`) | `true` (`1`, `:53, 79`) | Lowercase `c` (NOT `reCalculateNormals`). When `1`, recomputes hair directions from surface normals before smoothing; when `0`, keeps existing hair vectors. |
| `boundaryLayers.optimisationParameters` | `relThicknessTol` | `boundaryLayerOptimisation.C:221-229`, `Thickness.C:217-223` | dimensionless slope `Δh/Δs` in `[0, 1)` | `0.15` (`:77`; `0.1` in unused 1-arg ctor `:51`) | Caps `(retHeight - suggestedNeiHeight)/magDv` by thinning the thicker hair edge to `suggestedNeiHeight + relThicknessTol*magDv`. |
| `renameBoundary.newPatchNames.<patch>` | `newName` | `utilities/surfaceTools/renameBoundaryPatches/renameBoundaryPatches.C:121` (`checkMeshDict.C:637`) | word | original patch name (fatal in `checkMeshDict`) | Merges `.fms`-split `<patch>_*` sub-patches back into one patch (`wing`, `symmetry`, `farfield`). |
| `renameBoundary.newPatchNames.<patch>` | `type` | `renameBoundaryPatches.C:135` | OpenFOAM patch type word | `"wall"` (`:133`) | Sets final boundary patch type (`wall`, `symmetry`, `patch`). |

### Preparer keyword allow-list guard

`CasePreparer.ValidateCfMeshDictKeywords` parses the full nested sub-dictionary tree of `system/meshDict` and refuses any keyword not listed in the v2512 table above for that exact sub-dictionary (root, `FoamFile`, `localRefinement.<patch>`, `objectRefinements.<obj>`, `boundaryLayers`, `boundaryLayers.patchBoundaryLayers.<patch>`, `boundaryLayers.optimisationParameters` — excluding unlisted `relFlatnessTol` — `renameBoundary`, `renameBoundary.newPatchNames.<patch>`). It refuses any refinement (`localRefinement.<patch>` including `wing`, or `objectRefinements.<obj>`) that sets **both** `cellSize` and `additionalRefinementLevels` (preventing silent override per `objectRefinement.C:68-80` and `meshOctreeCreatorCreateOctreeBoxes.C:399-413`), and requires `type box`, `centre`, `lengthX`, `lengthY`, `lengthZ`, and exactly one of `cellSize` or `additionalRefinementLevels` on every box. `CfMeshSelfTests` compares every emitted key and value of C1 and C2 `system/meshDict` against a fixed table matching this page, and verifies red-first that `lenghX`, `reCalculateNormals`, unlisted `relFlatnessTol`, dual `cellSize` + `additionalRefinementLevels` (on TE boxes, wake box, wing, and other patches), and unknown keys in every sub-dictionary are refused.

## What both rows share

The base dictionary comes from `OpenFoamCaseEmitter.BuildCfMeshDict` (`src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:203-239`) with the root-chord override (`CRef = 0.120 m`) and the pre-run `reCalculateNormals` → `recalculateNormals` spelling normalization in `CasePreparer.cs` (product code stays untouched). The gate is unchanged.

| Setting | Value | Source |
|---|---|---|
| `surfaceFile` | `"constant/triSurface/domain.fms"` | `surfaceFeatureEdges -angle 30` on `domain.stl` |
| `maxCellSize` | `0.05` m (50 mm) | `OpenFoamCaseEmitter.cs:212` |
| Wake box (`objectRefinements.wake`) | `type box`, `cellSize 0.0125` m (v2512 level 3 = 6.25 mm) | `OpenFoamCaseEmitter.cs:217-222`; `objectRefinement.C:123` |
| `nLayers` | `20` | Same as Trials 1 & 2 |
| `thicknessRatio` | `1.18` | Same as Trials 1 & 2 |
| `maxFirstLayerThickness` | `5e-6` m (5.0 µm; first-cell centre 2.5 µm) | Same as Trials 1 & 2 |
| `untangleLayers`, `optimiseLayer` | `1`, `1` | `OpenFoamCaseEmitter.cs:234-235` |
| `nSmoothNormals`, `recalculateNormals` | `5`, `1` | `OpenFoamCaseEmitter.cs:236-239` (spelling fixed per `boundaryLayerOptimisation.C:198`) |
| `renameBoundary` | `wing` (`wall`), `symmetry` (`symmetry`), `farfield` (`patch`) | `OpenFoamCaseEmitter.cs:241-257` |
| Execution mode and caps | Serial (`OMP_NUM_THREADS=1`), **12.0 GiB** (`12,582,912 KiB`) RSS watch on every step, wall caps 600 / 8,000 / 1,800 / 600 s | `run-cfmesh.sh`, `m4-cfmesh-trial.yml` |

## The two settings rows

At most two configurations are run (`C1` and `C2`, each in its own CI job at the same commit and preparer hashes). No third configuration is added, whatever the rows say.

| Id | Settings (changes from C1) | Reason from v2512 cfMesh source | Expectation before the run |
|---|---|---|---|
| **C1** | Product baseline (`OpenFoamCaseEmitter.BuildCfMeshDict` + root-chord override + `recalculateNormals` spelling fix): `wing` `cellSize 0.0015625` (1.5625 mm, level 5), wake box only (`cellSize 0.0125` → level 3 = 6.25 mm), `allowDiscontinuity 0`, `optimisationParameters { nSmoothNormals 5; maxNumIterations 10; featureSizeFactor 0.3; recalculateNormals 1; relThicknessTol 0.1; }`. | Direct control against W6a Config 3 (`d20b202a`). Uses cfMesh's `.fms` feature edges (`-angle 30`), patch `localRefinement`, `patchBoundaryLayers`, `untangleLayers 1`, and `optimiseLayer 1` with the product's defaults to isolate whether the 0.40 mm blunt base alone resolves the sharp-TE failure. | **Expected to fail.** The 0.40 mm base is 0.256 of one 1.5625 mm template cell, and the tip nose (radius 0.848 mm) turns 134.2° across one cell (`limits.py`). Concave-corner and cell-ray clipping at `featureSizeFactor 0.3` plus `relThicknessTol 0.1` slope thinning (and `allowDiscontinuity 0` if `wing` and `symmetry` share a layer group) risk `ExpansionRatioP95 > 1.2` (W6a measured 6.32) or inverted/skewed TE cells. |
| **C2** | (1) `localRefinement.wing`: `cellSize 0.00078125` (0.78125 mm, level 6) and `refinementThickness 0.002` (2.0 mm → 2 parent rings = 3.125 mm shell). (2) `objectRefinements`: add 5 stepped trailing-edge boxes (`te_0`–`te_4`, `type box`, `additionalRefinementLevels 8` → exact `0.05/2^8 = 0.1953125` mm) tightly wrapping the blunt TE base (`±0.8 mm` in x/z, `±1.0 mm` span overlap, `y >= 0`). (3) `allowDiscontinuity 1`. (4) `optimisationParameters`: `maxNumIterations 15`, `featureSizeFactor 0.8`, `relThicknessTol 0.25`. | Per v2512 source: `localRefinement.wing` `cellSize 0.00078125` + `refinementThickness 0.002` halves wing cells to 0.78125 mm (matching snappy T1's finest level 8, cutting tip-nose turn from 134.2° to 54.8°, raising ideal last-layer face weight from 0.069 to 0.129) across a 3.125 mm shell (> 3.5× the ~0.870 mm stack+buffer height). Five stepped `objectRefinements` boxes with `additionalRefinementLevels 8` put 2.05 cells across the 0.40 mm blunt base without triggering `objectRefinement.C:123`'s +1 level bug and without refining the whole wing to 0.195 mm. `allowDiscontinuity 1` locks `wing` in `protectedValue` so `nLayers = 20` cannot propagate to unprotected patches sharing a layer group. `featureSizeFactor 0.8` relaxes concave-curvature and owner-cell ray clipping at tight corners; `relThicknessTol 0.25` allows a 0.25 thickness slope (`Δh/Δs`, ramping from 0.195 mm to 0.733 mm in ~2.15 mm instead of ~5.4 mm); `maxNumIterations 15` gives more outer optimisation passes at exiting faces. | **Uncertain; best candidate within 12.0 GiB.** Addresses base resolution, tip-nose resolution, layer-group bleed, corner clipping, and thickness-taper slope. Because `specialMode_` asks for ~0.870 mm of room (0.733 mm stack + 0.137 mm buffer) while C2's wing template cell is 0.78125 mm, `firstThickness` is expected to compress slightly below 5.0 µm (~4.5 µm where `magv ≈ 0.781 mm`, preserving `r = 1.18`; first-layer height is not gated by R1–R5). Main failure risks remain `ExpansionRatioP95 > 1.2` where the 0.733 mm stack (asking ~0.870 mm with buffer) meets 0.195 mm TE cells, or non-orthogonality / skewness > 4 / negative volumes at the 90° tip and trailing-edge corners after `optimiseLayer`/`untangleLayers`. |

## Cell counts, split CI jobs, caps, and OpenFOAM v2512 binary availability

Computed, not meshed. Wing wetted area is 0.088935 m².

- **C1 estimate:** ~36,400 wing faces at 1.5625 mm → ~730,000 layer cells + core/wake cells (wake at level 3 = 6.25 mm) ≈ **1.5–2.5 M cells**. W6a Config 1 at the same level 5 meshed 2,327,908 cells in 392 s and 2.2–3.1 GB RAM (~1.33 kB/cell).
- **C2 estimate:** ~146,000 wing faces at 0.78125 mm (2.92 M layer cells) + 5 TE boxes at exact level 8 (`additionalRefinementLevels 8`, 0.1953 mm, ~4.9e-6 m³: ~660k core cells + ~1.0 M TE layer cells) + 3.125 mm wing shell (~580k cells) + wake/octree transitions (~0.5 M cells) ≈ **4.5–5.7 M cells** (~6–8 GB at W6a's 1.33 kB/cell, staying below the 12.0 GiB RSS cap even at 2.1 kB/cell).
- **Split jobs and wall-time budget (`.github/workflows/m4-cfmesh-trial.yml`):**
  - `row` matrix runs **two separate jobs** (`cfmesh-C1`, `cfmesh-C2`, `fail-fast: false`), each on its own `ubuntu-24.04` runner at the exact same `${{ github.sha }}` and verified deterministic `preparer-hashes.sha256` (SHA-256 of `trial-meta.json`, `C1/hashes.sha256`, `C2/hashes.sha256`).
  - Per-row step wall caps: `surfaceFeatureEdges` **600 s** (10.0 min) + `cartesianMesh` **8,000 s** (133.3 min) + `checkMesh` **1,800 s** (30.0 min) + `judge` (`gate`) **600 s** (10.0 min) = **11,000 s (183.3 min)**.
  - Plus setup (**15 min**: checkout, .NET, `openfoam2512=2512.0-2` install, binary verify, build, self-test, prepare) and compress/upload (**15 min**) = **213.3 min** → per-row **`timeout-minutes: 240`** (26.7 min spare, 120 min below GitHub's 360 min hard cap).
  - One joint **`verdict`** job (`needs: [row]`, `if: always()`, **`timeout-minutes: 30`**) downloads both row artifacts, re-runs `prepare --trial cfmesh` at `${{ github.sha }}`, verifies both row artifacts match `${{ github.sha }}` and `preparer-hashes.sha256` byte-for-byte, and runs `prepare verdict --trial cfmesh` to write the single authoritative `rows.json` and `table.md`.
- **Memory watch and runner headroom (`run-cfmesh.sh`):**
  - Standard GitHub-hosted `ubuntu-24.04` has **16 GiB nominal RAM** (~**15.6 GiB** usable Linux `MemTotal`, ~`16,350,000 KiB`).
  - The 0.5 s RSS watchdog (`tree_rss_kb`, summing wrapper + all descendant processes) covers **every step**: `surfaceFeatureEdges`, `cartesianMesh`, `checkMesh`, and `judge` (`--watch-gate`).
  - Memory cap: **`12,582,912 KiB` (12.0 GiB = 12.88 GB)**, leaving **~3.6 GiB (~3.8 GB)** of dedicated headroom for the Linux kernel, page cache, GitHub Actions runner agent, bash, and watchdog polling so the cap trips cleanly before the kernel OOM-killer fires.
- **x64 OpenFOAM v2512 package check:** Each row job installs `openfoam2512=2512.0-2` and `openfoam2512-common=2512.0-2` (`arch=amd64`) from `https://dl.openfoam.com/repos/deb noble main` with pinned GPG key fingerprint and keyring SHA-256, verifies `surfaceFeatureEdges`, `cartesianMesh`, and `checkMesh` via `/usr/bin/openfoam2512`, and stops in plain words before preparing or meshing if any binary is absent.

## Run 1 is void: our runner, not the mesher

Run `53302876359` (2 January 2027) ended `incomplete`, both rows `unmeshed`. Both `cartesianMesh` runs exited 0 and printed `End` (C1 1,309 s and 1.88 GB; C2 267 s and 8.09 GB). Our runner then looked for an indented line `wing` in `constant/polyMesh/boundary`, found none and stopped before `checkMesh`; the meshes were not kept. So neither row was judged, and nothing may be said of cfMesh from it. Seen in the logs, before any second run: the mesher itself warned at its end of 7,646 (C1) and 229 (C2) faces that point the wrong way.

The runner's pattern is corrected and the boundary file is printed. No setting, limit, piece, cap or rule changed. The two rows run once more; that is run 2 of the same protocol and no third row.

## The gate, stop rule, and one word for each end

`MeshGateEvaluator` v5 (`WallTreatmentKind.WallResolved`, `MeshKind.UnstructuredOpenFoam`, `FieldIsStationary = false`), `PolyMeshProbe` (which already reads cfMesh's `-1`-padded `neighbour` list), surface Hausdorff / base distance, and layer-deficit diagnostics — identical to Trials 1 and 2, with zero limit changes (`CfMeshSelfTests.VerifyGateLimitSnapshot` pins every v5 limit constant against future drift):

- R1: positive cell volumes, zero invalid/zero-area/open faces or cells, face weight ≥ 0.05, no non-report-only failed `checkMesh` check (only "Cells with small determinant" and "Concave cells" are report-only).
- R2: determinant split between layer and core cells reported, not gated.
- R3: ≥ 20 layers on ≥ 95% of wing faces, ≥ 10 layers on 100% of wing faces, and ≥ 10 layers on 100% of each region (`leading-edge`, `trailing-edge`, `tip`, `root`).
- R4: measured layer expansion ratio p95 ≤ 1.2.
- R5: wing-patch area within 1% of staged `wing.stl`, each bounding-box axis within 0.3 mm, domain extents ≥ 10c upstream and ≥ 20c downstream of the 0.120 m root chord.
- Non-orthogonality ≤ 70°, internal skewness ≤ 4, boundary skewness ≤ 20. **Note:** `checkMesh` reports one combined `MaxSkewness`, and `TrialJudge` (`TrialJudge.cs:401-427`) supplies that single maximum to both `MaxInternalSkewness` and `MaxBoundarySkewness`, making the effective skewness ceiling **≤ 4** across all faces (verified in `CfMeshSelfTests.VerifyGateLimitSnapshot`).

Row outcome words (unchanged from `protocol.md`, with cfMesh's early-stop and missing-exit guards mapped to `crashed`):

| End | Word |
|---|---|
| Cap kills `surfaceFeatureEdges` or `cartesianMesh` before a mesh exists, or no completed `polyMesh` is written | `unmeshed` |
| Cap kills `checkMesh`, or `checkMesh` did not run after meshing | `unchecked` |
| Cap kills the run after `checkMesh` and before the gate finishes (`cap.gate`) | `ungated` |
| Any step exits non-zero, mesher exit metadata (`exit.surfaceFeatureEdges` or `exit.cartesianMesh`) is missing when not cap-killed, or `cartesianMesh` exits 0 with empty `log.cartesianMesh` or `"Meshing process terminated!"` | `crashed` |
| `log.checkMesh` or `constant/polyMesh` cannot be read | `unreadable` |
| Any required gate or surface-distance measure is missing (NaN/null or missing `0/cellDeterminant`) | `unmeasured` |
| Every measure is present and the gate records at least one failure | `failed` |
| Every measure is present and the gate records zero failures | `passed` |

**Stop rule.** Run `C1` and `C2` in their own CI jobs at the same commit and preparer hashes, then run the single joint `verdict` job. Stop after `C2`; never add a third row. Trial outcome: **passed** if either row is `passed`; **failed** if any row is `failed` and neither is `passed`; **incomplete** if neither row is `passed` or `failed`. **Mixed failure + crash rule:** when one row is `failed` and the other is `crashed` (or any non-judged word), the trial word `failed` says only what the measured failed row shows, and the crash is named explicitly in `rows.json` (`trialNote`), `table.md`, and any card text — it never claims the crashed row failed the mesh checks.

## What each outcome lets the card say

Before the run exists, the card stays as `result.md` left it: cfMesh is not offered and has not been tried on the 0.40 mm edge.

After the run, the card may add only the matching statement:

- **Passed:** cfMesh passed the mesh checks on one blunt edge of 0.40 mm. It is a candidate for a foil that is not a loft, and nothing more. It is not validated, and y+ was not measured.
- **Failed:** cfMesh did not pass the mesh checks on a 0.40 mm trailing edge (naming which row failed the gate and naming any row that crashed or did not finish). The next engine to try is Gmsh. It has not been tried on this edge.
- **Incomplete:** the trial did not finish. There is no result to recommend.

## What is not shown

A volume solve, y+, forces, SU2, a sharp trailing edge, other first-layer heights or layer counts, wall functions, symmetry-plane flatness (not gated by R1–R5), a foil that is not a loft, a third cfMesh configuration, or any change to gate limits or product code.

STOP. No mesh until the reader and the Coordinator answer this page.
