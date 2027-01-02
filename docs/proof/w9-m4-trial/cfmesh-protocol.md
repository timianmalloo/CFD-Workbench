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
  the same 20 layers from 5.0 um at 1.18, and two settings rows (C1 baseline, C2 blunt-edge
  refinement and layer-optimiser tuning) chosen from cfMesh documentation. No mesh has been run.
---

# M4 trial protocol — cfMesh on a blunt trailing edge

Branch `w9/m4-cfmesh`. No mesh is run from this page. Both `snappyHexMesh` trials on the 0.40 mm blunt piece failed (`docs/proof/w9-m4-trial/result.md`): S1–S3 and T1 did not hold layers even on the smooth interior (T1 ended at 6.1% at 20+ layers and 23.7% at 10+). Step 5 of `docs/proposals/mesh-strategy-openfoam-su2.md` and `result.md` name **cfMesh** (`cartesianMesh`) as the next engine.

The question is whether cfMesh can mesh the exact same 0.40 mm blunt piece so that the unchanged `MeshGateEvaluator` v5 (R1–R5) passes. A pass makes cfMesh the candidate for foils that are not lofts, and nothing more. A shown failure names Gmsh next. There is no solve and no second solver.

## The surface, named patches, and feature edges

The piece is unchanged from Trials 1 and 2 (`BluntSurface.Build` in `docs/proof/w9-m4-trial/prepare/BluntSurface.cs`): family wing `base`, half span 450 mm, root chord 120 mm, tip chord 72 mm, sweep 40 mm, droop 2% of half span, twist −2° at the tip, thickness 12%, flat tip cap, closed genus-0 STL (64,958 triangles, Euler 2, zero unpaired edges, half wetted area 0.088935 m²), cut where upper and lower skins are 0.40 mm apart and closed with a straight base (all ten spanwise stations measured at 0.4000 mm, within ±0.02 mm).

Unlike `snappyHexMesh`, `cartesianMesh` meshes one closed fluid-domain surface with named patches (`CfMeshSurface.Build`, `src/CfdWorkbench.Core/CfdRun/CfMeshSurface.cs`). The preparer builds `constant/triSurface/domain.stl` in metres from the blunt wing STL and the same root-chord-overridden domain box used in Trials 1 and 2 (`Reference.CRef = 0.120 m`, box x ∈ [−1.440, 2.998], y ∈ [0, 3.150], z ∈ [−1.453, 1.447] m; upstream 12c ≥ 10c, downstream 24c ≥ 20c):

- `wing`: the blunt half-wing wetted skin, tip cap, and 0.40 mm trailing-edge base, with root cap omitted and normals flipped out of the fluid.
- `symmetry`: the y = 0 plane rectangle minus the root section loop.
- `farfield`: the five outer box faces.

`constant/triSurface/wing.stl` (the binary millimetre blunt STL) is also staged beside `domain.stl` so `TrialJudge` measures R5 area and bounding-box deviation against the exact same reference STL as Trials 1 and 2.

Feature edges are extracted by the product's own command (`ICfdRunSubstrate.cs:242`, ADR-0014 Security Note):

```text
surfaceFeatureEdges -angle 30 constant/triSurface/domain.stl constant/triSurface/domain.fms
```

Per cfMesh documentation, `surfaceFeatureEdges` preserves patch names (`wing`, `symmetry`, `farfield`), marks every edge whose adjacent face normals differ by more than 30° as a feature edge, and writes the native `.fms` surface. On this blunt geometry, `-angle 30` captures both 90° creases bounding the 0.40 mm trailing-edge base, the ~90° flat tip-cap perimeter, the wing-to-symmetry root junction, and the 90° far-field box edges, while leaving the smooth foil skins unbroken.

One command from the repository prepares both rows (`C1`, `C2`), verifies the 0.40 mm gaps, validates every OpenFOAM dictionary against `OpenFoamCaseEmitter.ValidateNoUnsafeTokens`, checks the C1-vs-C2 diff guard, and writes `hashes.sha256` and `trial-meta.json`:

```text
dotnet run --project docs/proof/w9-m4-trial/prepare -c Release -- prepare --trial cfmesh <work-dir>
```

## How cfMesh differs from snappyHexMesh on THIS geometry

- **Meshing and layer mechanism.** `snappyHexMesh` starts from an external `blockMesh`, casts rays, snaps, and then displaces internal nodes inward while rejecting layers face-by-face whenever an OpenFOAM quality check (`minDeterminant`, `minTetQuality`, `maxNonOrtho`) fails. In Trials 1 and 2 that veto stripped layers across both edges and smooth interior (T1: 6.1% at 20+, 23.7% at 10+, 0% at LE and tip). `cartesianMesh` builds an inside-out octree template inside the closed `.fms` surface, snaps faces and feature edges to the `.fms`, splits the wall-adjacent template cells into `nLayers` layers across the whole patch, and then runs global untangling (`untangleLayers`) and smoothing (`optimiseLayer`).
- **Why cfMesh might do better here.**
  1. *Patch-wide layer insertion.* Even on the **sharp** trailing edge in W6a Configuration 3 (`docs/proof/w6a-valid-case/HANDOFF.md:138`), cfMesh achieved 97.0% at 20+ layers, 97.1% at 10+, 100% on leading edge and root, and a 5.0 µm median first layer — far above snappyHexMesh T1's 6.1% / 23.7%.
  2. *Blunt base removes the zero-thickness pinch.* In W6a Configuration 3 (`docs/adr/0014-openfoam-wsl2-windows-nvidia.md` Amendment 1; `docs/reviews/forensic-review-rev2.md:98`), cfMesh's worst R3 failure sat at the sharp trailing edge (TE 10+ = 0.575) where opposing skins met at zero thickness. The 0.40 mm flat base separates upper and lower skins by 0.40 mm with two clean 90° feature edges preserved in `domain.fms`.
- **Why cfMesh might do worse here.**
  1. *Quality defects kept instead of dropped.* Where `snappyHexMesh` drops layers to stay valid, `cartesianMesh` keeps the layer topology and tries to untangle it. If `untangleLayers`/`optimiseLayer` cannot resolve a tight corner or thin base, cfMesh writes negative-volume cells, inverted face pyramids, extreme non-orthogonality, extreme skewness, or tiny face weights (W6a Config 3: min volume −2.42e-10, 12,779 inverted faces, non-orthogonality 178.2°, skewness 15,819, face weight 5.2e-5).
  2. *Stack thickness vs template cell size and growth ratio.* The asked 20-layer stack (`h0 = 5.0 µm`, `r = 1.18`) is 0.733 mm tall (10 layers = 0.118 mm; 20th layer = 0.116 mm; `docs/proof/w9-m4-trial/limits.py`). When `maxFirstLayerThickness` pins layer 1 at 5 µm while `featureSizeFactor` caps total stack thickness below 0.733 mm — or where refined cells around the 0.40 mm base are smaller than 0.733 mm — the optimiser compresses upper layers and can spike `ExpansionRatioP95` well past the 1.2 gate limit (W6a Config 3 measured 6.32).
  3. *Silent exit-0 early termination.* On v2512, `cartesianMesh` can print `"Meshing process terminated!"`, write an intermediate mesh, and still exit 0 (W6a run `43f3fa05`, `ICfdRunSubstrate.cs:255-258`). Both `run-cfmesh.sh` and `TrialJudge` treat that banner (or an empty `log.cartesianMesh`) as `crashed`, never a judged mesh.
  4. *Symmetry-plane warp.* In W6a run `b3698f67`, cfMesh moved `symmetry` points off y = 0 by up to 0.58 mm; the emitter uses `type symmetry;` (not `symmetryPlane`), and R1–R5 does not gate symmetry-plane flatness.

## What both rows share

The base dictionary comes from `OpenFoamCaseEmitter.BuildCfMeshDict` (`src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:203-239`) with the root-chord override (`CRef = 0.120 m`). The gate is unchanged.

| Setting | Value | Source |
|---|---|---|
| `surfaceFile` | `"constant/triSurface/domain.fms"` | `surfaceFeatureEdges -angle 30` on `domain.stl` |
| `maxCellSize` | `0.05` m (50 mm) | `OpenFoamCaseEmitter.cs:212` |
| Wake box (`objectRefinements.wake`) | `type box`, `cellSize 0.0125` m | `OpenFoamCaseEmitter.cs:217-222` |
| `nLayers` | `20` | Same as Trials 1 & 2 |
| `thicknessRatio` | `1.18` | Same as Trials 1 & 2 |
| `maxFirstLayerThickness` | `5e-6` m (5.0 µm; first-cell centre 2.5 µm) | Same as Trials 1 & 2 |
| `untangleLayers`, `optimiseLayer` | `1`, `1` | `OpenFoamCaseEmitter.cs:234-235` |
| `nSmoothNormals`, `reCalculateNormals` | `5`, `1` | `OpenFoamCaseEmitter.cs:236-239` |
| `renameBoundary` | `wing` (`wall`), `symmetry` (`symmetry`), `farfield` (`patch`) | `OpenFoamCaseEmitter.cs:241-257` |
| Execution mode and caps | Serial (`OMP_NUM_THREADS=1`), 14 GB peak RSS, 8,000 s wall | Same as Trials 1 & 2 |

## The two settings rows

At most two configurations are run (`C1`, then `C2`). No third configuration is added, whatever the rows say.

| Id | Settings (changes from C1) | Reason from cfMesh documentation | Expectation before the run |
|---|---|---|---|
| **C1** | Product baseline (`OpenFoamCaseEmitter.BuildCfMeshDict` verbatim + root-chord override): `wing` `cellSize 0.0015625` (1.5625 mm), wake box only, `allowDiscontinuity 0`, `optimisationParameters { nSmoothNormals 5; maxNumIterations 10; featureSizeFactor 0.3; reCalculateNormals 1; relThicknessTol 0.1; }`. | Direct control against W6a Config 3 (`d20b202a`). Uses cfMesh's `.fms` feature edges (`-angle 30`), patch `localRefinement`, `patchBoundaryLayers`, `untangleLayers 1`, and `optimiseLayer 1` with the product's defaults to isolate whether the 0.40 mm blunt base alone resolves the sharp-TE failure. | **Expected to fail.** The 0.40 mm base is 0.256 of one 1.5625 mm template cell, and the tip nose (radius 0.848 mm) turns 134.2° across one cell (`limits.py`). `featureSizeFactor 0.3` caps layer thickness at 0.3 × 1.5625 = 0.469 mm (< 0.733 mm ideal stack), risking `ExpansionRatioP95 > 1.2` (W6a measured 6.32) or inverted TE cells; `allowDiscontinuity 0` forces wing layers to propagate across the 0-layer `symmetry` junction. |
| **C2** | (1) `localRefinement.wing`: `cellSize 0.00078125` (0.78125 mm) and `refinementThickness 0.002` (2.0 mm). (2) `objectRefinements`: add 5 stepped trailing-edge boxes (`te_0`–`te_4`, `type box`, `cellSize 0.0001953125` = 0.1953 mm) tightly wrapping the blunt TE base (`±0.8 mm` in x/z, `±1.0 mm` span overlap, `y >= 0`). (3) `allowDiscontinuity 1`. (4) `optimisationParameters`: `maxNumIterations 15`, `featureSizeFactor 0.8`, `relThicknessTol 0.25`. | Per cfMesh User Guide: `localRefinement` `cellSize` + `refinementThickness` halves wing cells to 0.78125 mm (matching snappy T1's finest level 8, cutting tip-nose turn from 134.2° to 54.8°, raising ideal last-layer face weight from 0.069 to 0.129) and holds that size 2.0 mm out (> 2.5× the 0.733 mm stack). Five stepped `objectRefinements` boxes at 0.1953 mm put 2.05 cells across the 0.40 mm blunt base without refining the whole wing to 0.195 mm. `allowDiscontinuity 1` stops the 20 wing layers from bleeding across the `wing`–`symmetry` patch boundary. `featureSizeFactor 0.8` raises the thickness ceiling to 0.625 mm on the 0.781 mm skin and 0.156 mm on the 0.195 mm base (above the 0.118 mm 10-layer height); `relThicknessTol 0.25` admits the skin-to-TE thickness taper over the 2 mm transition; `maxNumIterations 15` gives the layer optimiser more smoothing passes at the 90° corners. | **Uncertain; best candidate within 16 GB.** Addresses the four obstacles C1 leaves open (base resolution, tip-nose resolution, root-symmetry discontinuity, and `featureSizeFactor` compression). Main failure risks if it fails: `ExpansionRatioP95 > 1.2` where the 0.733 mm 20-layer stack compresses into 0.195 mm TE cells, or non-orthogonality / negative volumes at the 90° tip and trailing-edge corners after `optimiseLayer`. |

## Cell counts, caps, and OpenFOAM v2512 binary availability

Computed, not meshed. Wing wetted area is 0.088935 m².

- **C1 estimate:** ~36,400 wing faces at 1.5625 mm → ~730,000 layer cells + core/wake cells ≈ **1.5–2.5 M cells**. W6a Config 1 at the same level 5 meshed 2,327,908 cells in 392 s and 2.2–3.1 GB RAM (~1.33 kB/cell).
- **C2 estimate:** ~146,000 wing faces at 0.78125 mm (2.92 M layer cells) + 5 TE boxes (~4.9e-6 m³ at 0.1953 mm: ~660k core cells + ~1.0 M TE layer cells) + 2 mm wing shell and octree transitions (~0.9 M core cells) ≈ **4.5–5.5 M cells** (~6–8 GB at W6a's 1.33 kB/cell, staying below the 14 GB RSS cap even at 2.5 kB/cell).
- **Caps:** 14 GB peak RSS (`14,000,000 KiB`) and 8,000 s wall time on `cartesianMesh` (identical to Trials 1 and 2).
- **x64 OpenFOAM v2512 package check:** `.github/workflows/m4-mesher-trial.yml` installs `openfoam2512=2512.0-2` and `openfoam2512-common=2512.0-2` (`arch=amd64`) from `https://dl.openfoam.com/repos/deb noble main` on `ubuntu-24.04`. Ruling 164 (`docs/proof/win-cfmesh/r153/receipt.md`) verified `cartesianMesh` present on x64 (`openfoam2512 2512.0-2`, build `_bd2b6720-20260127`) and ADR-0014 states both `surfaceFeatureEdges` and `cartesianMesh` ship in `openfoam2512`. However, the minimal two-package install (`openfoam2512` + `openfoam2512-common` without `-dev`/`-tools`) has not been verified live on the GitHub `ubuntu-24.04` x64 runner for both `cartesianMesh` and `surfaceFeatureEdges`. Therefore, the first step of `.github/workflows/m4-cfmesh-trial.yml` after installing OpenFOAM verifies both binaries via `/usr/bin/openfoam2512` and stops in plain words before preparing or meshing if either is absent.

## The gate, stop rule, and one word for each end

`MeshGateEvaluator` v5 (`WallTreatmentKind.WallResolved`, `MeshKind.UnstructuredOpenFoam`, `FieldIsStationary = false`), `PolyMeshProbe` (which already reads cfMesh's `-1`-padded `neighbour` list), surface Hausdorff / base distance, and layer-deficit diagnostics — identical to Trials 1 and 2, with zero limit changes:

- R1: positive cell volumes, zero invalid/zero-area/open faces or cells, face weight ≥ 0.05, no non-report-only failed `checkMesh` check (only "Cells with small determinant" and "Concave cells" are report-only).
- R2: determinant split between layer and core cells reported, not gated.
- R3: ≥ 20 layers on ≥ 95% of wing faces, ≥ 10 layers on 100% of wing faces, and ≥ 10 layers on 100% of each region (`leading-edge`, `trailing-edge`, `tip`, `root`).
- R4: measured layer expansion ratio p95 ≤ 1.2.
- R5: wing-patch area within 1% of staged `wing.stl`, each bounding-box axis within 0.3 mm, domain extents ≥ 10c upstream and ≥ 20c downstream of the 0.120 m root chord.
- Non-orthogonality ≤ 70°, internal skewness ≤ 4, boundary skewness ≤ 20.

Row outcome words (unchanged from `protocol.md`, with cfMesh's early-stop guard mapped to `crashed`):

| End | Word |
|---|---|
| Cap kills `surfaceFeatureEdges` or `cartesianMesh` before a mesh exists, or no completed `polyMesh` is written | `unmeshed` |
| Cap kills `checkMesh`, or `checkMesh` did not run after meshing | `unchecked` |
| Cap kills the run after `checkMesh` and before the gate | `ungated` |
| Any step exits non-zero, or `cartesianMesh` exits 0 with empty `log.cartesianMesh` or `"Meshing process terminated!"` | `crashed` |
| `log.checkMesh` or `constant/polyMesh` cannot be read | `unreadable` |
| Any required gate or surface-distance measure is missing (NaN/null or missing `0/cellDeterminant`) | `unmeasured` |
| Every measure is present and the gate records at least one failure | `failed` |
| Every measure is present and the gate records zero failures | `passed` |

**Stop rule.** Run `C1`, then `C2`, serially in one workflow run. Stop after `C2`; never add a third row. Trial outcome: **passed** if either row is `passed`; **failed** if any row is `failed` and neither is `passed`; **incomplete** if neither row is `passed` or `failed`.

## What each outcome lets the card say

Before the run exists, the card stays as `result.md` left it: cfMesh is not offered and has not been tried on the 0.40 mm edge.

After the run, the card may add only the matching statement:

- **Passed:** cfMesh passed the mesh checks on one blunt edge of 0.40 mm. It is a candidate for a foil that is not a loft, and nothing more. It is not validated, and y+ was not measured.
- **Failed:** cfMesh did not pass the mesh checks on a 0.40 mm trailing edge. The next engine to try is Gmsh. It has not been tried on this edge.
- **Incomplete:** the trial did not finish. There is no result to recommend.

## What is not shown

A volume solve, y+, forces, SU2, a sharp trailing edge, other first-layer heights or layer counts, wall functions, symmetry-plane flatness (not gated by R1–R5), a foil that is not a loft, a third cfMesh configuration, or any change to gate limits or product code.

STOP. No mesh until the reader and the Coordinator answer this page.
