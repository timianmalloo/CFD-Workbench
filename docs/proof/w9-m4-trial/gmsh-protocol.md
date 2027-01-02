---
id: proof-w9-m4-gmsh-protocol
title: "M4 trial protocol — Gmsh on a blunt trailing edge (FR-378, Ruling 470)"
type: proof-pack
status: in-review
owner: "@m4-gmsh"
phase: spike
tags: [w9, m4, fr-378, gmsh, mesh-gate, blunt-trailing-edge, ruling-470]
links:
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: depends-on }
  - { to: proof-w9-m4-trial, rel: depends-on }
  - { to: proof-w9-m4-result, rel: depends-on }
  - { to: proof-w9-m4-cfmesh-protocol, rel: depends-on }
  - { to: proof-w9-m4-cfmesh-result, rel: depends-on }
  - { to: proof-spike-03-tip-coupon, rel: relates-to }
  - { to: proof-spike-03-tip-bl-route, rel: relates-to }
  - { to: proof-w6a-valid-case, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-01"
summary: >-
  Before any Gmsh run (Ruling 470): the same 0.40 mm blunt piece, the same unchanged gate and judge,
  pinned Gmsh 4.12.1+ds1-1.1build2 (GPL-2+ with Gmsh exception, executed as an external program, nothing shipped),
  every .geo keyword and option verified against the shipped 4.12.1 manual and binary, two settings (G1, G2),
  split CI jobs with 12.0 GiB RSS watch on every step, tokenized OpenFOAM boundary parser (never an indent regex),
  boundary/checkMesh/worst-places kept in every case, and a miniature dry replay on the same writer before the real run.
---

# M4 trial protocol — Gmsh on a blunt trailing edge

Branch `w9/m4-cfmesh`, authority **Ruling 470** (one trial of the same kind, two settings at most; after this trial the matter goes to the Owner). No trial mesh is run from this page. Both `snappyHexMesh` trials (`docs/proof/w9-m4-trial/result.md`) and the `cfMesh` trial (`docs/proof/w9-m4-trial/cfmesh-result.md`, run `53306213300`: C1 failed, C2 failed) did not pass `MeshGateEvaluator` v5 on the 0.40 mm blunt piece. **Gmsh** is the third and last unstructured engine.

The question is whether Gmsh can mesh the exact same 0.40 mm blunt piece so that the unchanged `MeshGateEvaluator` v5 (R1–R5) passes. Whatever the two settings show, no third Gmsh setting is run and the record goes to the Owner. There is no solve and no second solver.

## Pinned Gmsh version, provenance, and licence

- **Archived provenance vs x64 runner packages:** `docs/proof/w6a-valid-case/gmsh-provenance.txt` covers **ARM64 (`arm64`, `ports.ubuntu.com`) only**. This trial runs on **x64 (`amd64`, `ubuntu-24.04` GitHub-hosted runners)**, where `.github/workflows/m4-gmsh-trial.yml` installs these pinned packages:
  - `gmsh=4.12.1+ds1-1.1build2` (`amd64`, Ubuntu 24.04 LTS `noble/universe`, Ubuntu Archive Automatic Signing Key 2018 `F6ECB3762474EDA9D21B7022871920D1991BC93C`)
  - `libgmsh4.12t64=4.12.1+ds1-1.1build2` (`amd64`, Ubuntu 24.04 LTS `noble/universe`)
  - `openfoam2512=2512.0-2` (`amd64`, `https://dl.openfoam.com/repos/deb noble main`, keyring SHA-256 `6d17d37b82fc840b8a5c767545703df7264cfa3e30f9cf74556ebb124bda1a93`, key fingerprint `DC93C096174122E256DA24063386DD74948D208F`)
  - `openfoam2512-common=2512.0-2` (`all`, same OpenFOAM repository)
  - `time` (`amd64`, Ubuntu 24.04 LTS `noble/main`, GNU `/usr/bin/time` for peak RSS)
  No x64 Gmsh provenance receipt is archived prior to the run; each row job records `dpkg-query` package versions, binary SHA-256 hashes, and dual-stream `/usr/bin/gmsh -info` output into `gmsh-availability.txt` and stops in words if any pinned version (`4.12.1` / `4.12.1+ds1-1.1build2` / `2512.0-2`) or `Hxt` build option does not match.
- **Licence:** GNU General Public License version 2 or later with the Gmsh exception (`/usr/share/doc/gmsh/copyright`, **Verified** on ARM64 Ubuntu 24.04 `4.12.1+ds1-1.1build2`). We run `/usr/bin/gmsh` as a separate external program (`exec`, outside the OpenFOAM wrapper) and **ship no Gmsh source or binaries** in the repository or application.
- **Verified build options (inspected on ARM64 `4.12.1+ds1-1.1build2` via `gmsh -info` and `/usr/share/doc/gmsh/copyright`; re-checked on x64 before meshing):** `Hxt` (`Mesh.Algorithm3D = 10`), `TetGen/BR` (`Mesh.Algorithm3D = 1`), `OpenCASCADE 7.6.3`, `OptHom`, `Blossom`, `OpenMP`, `Metis`, `Eigen`, `Voro++`, and `WinslowUntangler` are compiled in. **`contrib/Netgen` is excluded** in Debian/Ubuntu's `+ds1` source repack (`Files-Excluded: contrib/Netgen`), so `Mesh.Algorithm3D = 4` (Frontal/Netgen) and `Mesh.OptimizeNetgen = 1` are **absent** and refused by the preparer guard.

## Why Gmsh failed before

1. **SPIKE-03 round 3 (`docs/proof/spike-03/verdict-round3.md`) and tip coupon S4 (`docs/proof/spike-03/tip-coupon/verdict.md`):** On the revolved tip (V0, R3-M1b), Gmsh left 246 faces > 70° (176 tip-pole, 34 tip, 4 low-weight faces) at pole degeneracies. On the **planar flat cut tip (S4 V1)** — the exact tip class of this piece — Gmsh's built-in `extrudeBoundaryLayer` failed with **3,813 faces > 70°** (max 174.5°), **99% (3,778) at the 90° convex cap edge**, **263 negative-volume cells**, 4,959 open cells, skewness 2,834, 250 low-weight faces (min 3.7e-5), and 180 wing faces without a layer column.
2. **SPIKE-03 S6 (`docs/proof/spike-03/tip-bl-route/verdict.md`):** Variant W1 proved `Mesh.BoundaryLayerFanElements = 8` has **no 3D effect** (`.msh` byte-identical to S4 V1), and the `BoundaryLayer` field refuses `SurfacesList`.
3. **W6a track C4 (`docs/proof/w6a-valid-case/HANDOFF.md`, `docs/reviews/forensic-review-rev2.md:99-101`, ADR-0014 Amendment 1):** On the sharp trailing edge with flat tip using `GmshCase.BuildGeo` (`src/CfdWorkbench.Core/CfdRun/GmshCase.cs`), all three configurations failed R1 / non-orthogonality / skewness / face weight while passing R3 (layers), R4 (expansion ratio p95 = 1.180), and R5 (area/box):
   - Config 1 (Delaunay 3D, curve cell `wing/3`): 6.87 M cells, 85.14° non-ortho, 22.21 skewness, 0.0052 face weight, 7 invalid faces, open cells (Delaunay inserted Steiner points on the prism top → non-conforming interface and `defaultFaces`).
   - Config 2 (HXT 3D, curve cell `wing/3`): 6.31 M cells, min volume −1.40e-12, 34 invalid faces, 135.22° non-ortho, 22.21 skewness, 0.0025 face weight.
   - Config 3 (HXT 3D, `EdgeCellFraction = 1.0`, `wing = 1.5625 mm`): 3.46 M cells (303 s, 3.20 GB), **100% at 20+ layers, 1.180 expansion p95**, failing on min volume −6.99e-12, 20 invalid faces, 104.47° non-ortho, 22.85 skewness, 0.044 face weight at the sharp trailing edge and 90° tip edges.

## Gmsh 4.12.1 layer mechanisms on THIS piece (0.40 mm blunt TE, flat tip cap)

Checked directly against the shipped Gmsh 4.12.1 manual (`/usr/share/doc/gmsh-doc/gmsh.html`), official examples (`naca_boundary_layer_3d.py`), and `gmsh -help_options` (**Verified**):

- **2D `BoundaryLayer` field with fans (`FanPointsList`, `Mesh.BoundaryLayerFanElements`):** **Ruled out in 3D.** `gmsh.html` states explicitly: *"Insert a 2D boundary layer mesh next to some curves in the model ... It only works in 2D however"*. It has no `SurfacesList` and produces zero change in 3D (S6 W1).
- **CAD (OpenCASCADE) boundary-layer extrusion:** `gmsh.html` states explicitly: *"Topological boundary layers are only available with the built-in kernel."* In addition, our test piece is the closed blunt STL (`BluntSurface.Build`), representing the non-loft surface route.
- **Built-in topological extrusion of a discrete STL (`CreateTopology; CreateGeometry;` + `Extrude { Surface { wing[] }; Layers { ... }; Recombine; }`):** **The only native 3D prism-layer path in Gmsh 4.12.1.** It extrudes 20 recombined prism layers of exact cumulative heights (`5.0 µm` first layer, ratio `1.18`, total `0.7330 mm`) along Gouraud-shaded (averaged) nodal normals, with no 3D fans and no corner-splitting treatment (`gmsh.html`).
  - **Required adaptation for the 0.40 mm blunt piece:** The product's `GmshCase.BuildSurface` splits non-tip skin only by `NormalZ > 0` / `<= 0` (`upper`, `lower`, `tip`), which mixes the vertical 0.40 mm aft-facing TE base (`NormalX > 0.85`, `NormalZ ≈ 0`) into `lower`/`upper`, and `GmshCase.BuildGeo` hard-codes two root curves `{Abs(hole[0]), -Abs(hole[1])}`. Our preparer (`BluntSurface.cs`, `GmshPreparer.cs`) exports **four** exact named solids (`upper`, `lower`, `tebase`, `tip`; root cap omitted, from the exact same welded float32 vertices as `wing.stl`, verified for manifoldness, consistent outward winding, open edges strictly on `y = 0`, and area parity `< 1e-5`), and chains `hole[] = CombinedBoundary{ Surface{tops[]}; }` head-to-tail into `hLoop[]` via `Boundary{ Curve{...}; }` for any number of root curves (3 on the 4-solid blunt wing).
  - **`ScaleLastLayer` rejected:** `gmsh.html` confirms it rescales the 20th layer height by the source average edge length (`1.5625` or `1.10 mm`), which would push the 19→20 expansion ratio above R4's `1.2` limit.
  - **`Using View[...]` (K2 custom normal field) excluded:** requires a custom external 3D normal-field solver (SPIKE-03 K2), not a native Gmsh option.
- **3D algorithm:** **`Mesh.Algorithm3D = 10` (HXT)** in both rows. Proven in W6a Config 2/3 and Gmsh's own `naca_boundary_layer_3d.py` to recover the prism-stack top conformally without inserting Steiner points (unlike Delaunay `1`, which created non-conforming `defaultFaces` in W6a Config 1; Frontal `4` / Netgen is absent in Debian `+ds1`).
- **2D algorithm, smoothing, and 3D optimiser:** `Mesh.Algorithm = 6` (Frontal-Delaunay 2D) and `Mesh.Optimize = 1` (built-in tetrahedral optimiser) are supported by prior W6a runs. `Mesh.Smoothing` (`1` in G1, `5` in G2) and `Mesh.OptimizeThreshold` (`0.3` default in G1, `0.5` in G2) are documented Gmsh 4.12.1 options, **but their effects on this piece are unverified before the run**, and **HXT (`Mesh.Algorithm3D = 10`) may ignore `Mesh.OptimizeThreshold`** (which controls Gmsh's built-in tet optimiser threshold rather than HXT's internal pass). `Mesh.OptimizeNetgen` is excluded (Netgen stripped).
- **Conversion to OpenFOAM (`gmshToFoam`, MSH 2.2) and patches:** Gmsh writes MSH 2.2 in metres (`-3 -format msh22`, `Mesh.MshFileVersion = 2.2; Mesh.ScalingFactor = 0.001;`) with physical groups `wing`, `symmetry`, `farfield`, and volume `fluid`. `gmshToFoam` converts `.msh` to `constant/polyMesh` and types all boundary patches as `patch`. `prepare fix-gmsh-patches` then parses `constant/polyMesh/boundary` with a real tokenized OpenFOAM dictionary parser (never an indent regex), verifies exact patches `wing`, `symmetry`, `farfield` with `nFaces > 0` and zero `defaultFaces`, rewrites types to `wing` (`wall`), `symmetry` (`symmetry`), `farfield` (`patch`), re-parses to confirm, and saves `meta/boundary.txt`.

## Verification of every G1 and G2 `.geo` keyword and option (Gmsh 4.12.1+ds1-1.1build2)

Verified against `/usr/share/doc/gmsh-doc/gmsh.html` and `/usr/bin/gmsh -help_options` on `4.12.1+ds1-1.1build2`:

| Keyword / Option | Verified source (`gmsh 4.12.1`) | Value in G1 / G2 | Role & constraint |
|---|---|---|---|
| `Merge "wing-gmsh.stl";` | `gmsh.html`, `GmshCase.cs:62` | same | Loads the 4-solid ASCII STL (`upper`, `lower`, `tebase`, `tip`, mm). |
| `CreateTopology; CreateGeometry;` | `gmsh.html` (Discrete entities) | same | Builds discrete curves/surfaces and parametrizations for remeshing (`tebase` and `tip` simplify as planar). |
| `CombinedBoundary{ Surface{...}; }` | `gmsh.html`, `GmshCase.cs:66,80` | same | Extracts free root curves of `wing[]` and extruded `tops[]`. |
| `Geometry.ExtrudeReturnLateralEntities` | `gmsh -help_options` (default `1`) | `0` | Returns only `{top, bl}` pairs from `Extrude`, simplifying `tops[]` and `bl[]` indexing. |
| `Extrude{Surface{wing[]}; Layers{{1,...},{h1,...}}; Recombine;};` | `gmsh.html` (`Extrude { Surface ... }`) | 20 layers, 5 µm, 1.18 (`0.7330 mm`) | Built-in topological prism extrusion; no `ScaleLastLayer`, no `Using View`/`Index`. |
| `Boundary{ Curve{...}; }` | `gmsh.html` | same | Chains `hole[]` head-to-tail into closed `hLoop[]` for 3+ root curves. |
| `Field[1]` / `Field[3]` = `Distance` | `gmsh.html` (`Distance`) | `CurvesList` (`Sampling 400`), `SurfacesList` (`Sampling 60`) | Distance from feature curves and wing surfaces. |
| `Field[2]` / `Field[4]` = `Threshold` | `gmsh.html` (`Threshold`) | G1: `1.5625` mm; G2: `1.10` mm; `Field[2].StopAtDistMax = 1` | `StopAtDistMax = 1` prevents symmetry-plane over-refinement (W6a hand3). |
| `Field[5]` = `Min`; `Background Field = 5;` | `gmsh.html` (`Min`) | `{2, 4}` | Combines edge and surface thresholds. |
| `Mesh.MeshSizeExtendFromBoundary`, `MeshSizeFromPoints`, `MeshSizeFromCurvature` | `gmsh -help_options` (defaults `1, 1, 0`) | `0, 0, 0` | Size controlled solely by `Background Field = 5`. |
| `Mesh.Algorithm` | `gmsh -help_options` (default `6`) | `6` | Frontal-Delaunay 2D surface triangulator. |
| `Mesh.Algorithm3D` | `gmsh -help_options` (default `1`) | `10` | HXT 3D (Steiner-free recovery of prism stack top; Frontal `4`/Netgen excluded in `+ds1`). |
| `Mesh.Smoothing` | `gmsh -help_options` (default `1`) | G1: `1`; G2: `5` | Documented 2D surface smoothing passes; effect on this piece is unverified. |
| `Mesh.Optimize`, `Mesh.OptimizeThreshold` | `gmsh -help_options` (defaults `1`, `0.3`) | G1: `1`, `0.3`; G2: `1`, `0.5` | Built-in tetrahedral optimiser (no Netgen in `+ds1`); effect of `0.5` is unverified here and **HXT (`Algorithm3D = 10`) may ignore `OptimizeThreshold`**. |
| `Mesh.MshFileVersion`, `Mesh.ScalingFactor` | `gmsh -help_options` (defaults `4.1`, `1`) | `2.2`, `0.001` | MSH 2.2 required by `gmshToFoam`; converts mm to m. |
| `Physical Surface` / `Physical Volume` | `gmsh.html`, `GmshCase.cs:103-106` | `wing`, `symmetry`, `farfield`, `fluid` | Maps directly to OpenFOAM boundary patches and cellZone. |

`GmshPreparer.ValidateGmshGeoKeywords` (tested red-first in `GmshSelfTests`) runs `GmshCase.ValidateGeo` plus a strict allow-list over every `Geometry.*`, `Mesh.*`, and `Field[...]` assignment, refusing 2D-only `BoundaryLayer` / `BoundaryLayerFanElements`, stripped `OptimizeNetgen` / `Algorithm3D = 4`, `ScaleLastLayer`, unknown options, `StopAtDistMax != 1`, and non-`2.2` MSH versions. **What the allow-list proves and does not prove:** it proves **option spelling**, fixed invariant values, and exclusion of forbidden/stripped tokens only. It does **not** prove runtime semantics, that `Mesh.Smoothing` or `Mesh.OptimizeThreshold` improves this geometry, that HXT (`Mesh.Algorithm3D = 10`) honours `Mesh.OptimizeThreshold`, or that the generated mesh will pass any gate check.

## The two settings rows (Ruling 470)

Same 0.40 mm blunt piece, same root-chord-overridden domain box (`CRef = 0.120 m`), same 20 layers from 5.0 µm (first-cell centre 2.5 µm) at ratio 1.18 (`H = 0.7330 mm`), same unchanged `MeshGateEvaluator` v5. At most two rows (`G1`, `G2`); no third setting is added.

| Id | Settings (changes from G1) | Reason from Gmsh 4.12.1 + geometry | Expectation before the run |
|---|---|---|---|
| **G1** | Product baseline (`GmshCase` Config 3) adapted to 4-solid blunt STL: `wing = 1.5625 mm`, `edge = 1.5625 mm` (`s / H = 2.13`), `far = 200 mm`, `Mesh.Algorithm = 6`, `Mesh.Algorithm3D = 10` (HXT), `Mesh.Smoothing = 1`, `Mesh.Optimize = 1`, `Mesh.OptimizeThreshold = 0.3`. | Direct control against W6a Config 3 (`70a6b913`, 3.46 M cells, 303 s, 3.20 GB, 100% 20+ layers, 1.180 expansion p95) to isolate whether replacing the sharp TE with the 0.40 mm `tebase` solid clears W6a's 20 invalid faces, 104.5° non-ortho, and 22.85 skewness. | **Expected to pass R3/R4/R5 and fail R1 / non-ortho / skewness / face weight.** **Neither G1 nor G2 treats the 90° convex flat-tip corner that produced 3,778 of 3,813 (> 70°) failures in tip-coupon S4 V1 (`docs/proof/spike-03/tip-coupon/verdict.md:60-64`).** In addition, ideal prism/tet face weight at `1.5625 mm` is 0.069 (W6a Config 3 measured 0.044 < 0.05), `tebase` triangles are 3.91:1 (`0.40 × 1.56 mm`), tip-nose turn is 134.2°, and Gouraud extrusion has no 3D corner fan at the 90° flat-tip and TE-base convex edges. |
| **G2** | Uniform finer surface `wing = 1.10 mm`, `edge = 1.10 mm` (`s / H = 1.50`), `Mesh.Smoothing = 5`, `Mesh.OptimizeThreshold = 0.5`. | Halving to `0.78125 mm` would exceed the 12.0 GiB RSS cap (~12–13 M cells ≈ 13–14 GB in `checkMesh`/`gmshToFoam`), and refining curves below `H = 0.733 mm` caused W6a Config 1/2's `s / H = 0.71` edge shear. `1.10 mm` stays safely inside 12 GiB (~6.2–6.8 M cells ≈ 6.6–7.9 GB) and keeps `s / H = 1.50 > 1`, raising nominal prism/tet face weight from 0.069 to 0.0955, cutting tip-nose turn from 134.2° to 80.9°, and cutting nominal `tebase` aspect from 3.91:1 to 2.75:1. `Smoothing = 5` and `OptimizeThreshold = 0.5` are added to test whether surface smoothing or a wider optimiser threshold helps; their effects here are unverified and HXT may ignore `OptimizeThreshold`. | **Expected to pass R3 (100% 20+ layers), R4 (expansion p95 = 1.180), R5, and likely clear face weight ≥ 0.05, but tilted toward failing R1 / non-ortho / skewness because neither G1 nor G2 treats the 90° convex flat-tip corner that gave 3,778 of 3,813 (> 70°) failures in tip-coupon S4 V1 (`docs/proof/spike-03/tip-coupon/verdict.md:60-64`).** G2 improves nominal aspect and interface weight only; Gouraud extrusion still extrudes `H = 0.733 mm` over the 90° flat-tip perimeter and the 0.40 mm tip-TE convex corner without a 3D fan. |

## Cell counts, split CI jobs, caps, dry replay, and cfMesh lessons applied

Computed, not meshed. Wing wetted area is 0.088935 m² (`88,935 mm²`); equilateral triangle area is `0.4330 a²`. Memory scale from SPIKE-03 R3-M1a (8.68 GB / 8.08 M cells = 1.07 kB/cell in `checkMesh`) and W6a Config 1–3 (0.90–0.92 kB/cell).

- **G1 estimate:** ~84,100 wing triangles → ~1.68 M prisms + ~1.8 M tets ≈ **3.5 M cells**, ~300–450 s, ~3.5–4.5 GB peak RSS.
- **G2 estimate:** ~169,800 wing triangles → ~3.40 M prisms + ~2.8–3.4 M tets ≈ **6.2–6.8 M cells**, ~600–900 s, ~6.6–7.9 GB peak RSS (4.9–6.2 GB below the 12.0 GiB cap).
- **Split jobs and caps (`.github/workflows/m4-gmsh-trial.yml`, `run-gmsh.sh`):**
  - Two separate row jobs (`gmsh-G1`, `gmsh-G2`, `fail-fast: false`, `ubuntu-24.04`, `timeout-minutes: 240`) at `${{ github.sha }}` + one joint `verdict` job (`needs: [row]`, `if: always()`, `timeout-minutes: 30`) verifying identical `commit.txt` and `preparer-hashes.sha256`.
  - **12.0 GiB (`12,582,912 KiB`) RSS watch (0.5 s poll) on EVERY step:** `gmsh` (7,200 s cap, `-nt 1`), `gmshToFoam` (1,800 s cap), `fixPatches` (300 s cap), `checkMesh` (1,800 s cap), and `judge` (`--watch-gate`, 600 s cap) = 195.0 min caps + 30 min setup/dry-replay/upload = 225 min < 240 min job timeout.
- **Dry replay BEFORE the real run (lesson from cfMesh run 1):** Before G1 or G2 starts, each row job verifies `/usr/bin/gmsh -info` from both stdout and stderr against pinned version `4.12.1` and `Hxt`, then runs `prepare dry-replay --trial gmsh "$DRY"` and `run-gmsh.sh --dry-replay "$DRY" "$PREP_BIN"` on a miniature 4-solid blunt wing (20 mm chord × 30 mm span, 1.07 mm TE base, 3 layers) written by the **exact same `BuildGmshGeo` writer**. It runs real `gmsh`, `gmshToFoam`, `prepare fix-gmsh-patches`, `checkMesh -allGeometry -allTopology -writeFields "(cellDeterminant)"`, and `prepare verify-boundary` in < 5 s; every step's exit status is propagated explicitly so an unrecognised boundary or any failing step ends both the replay and the job red before meshing.
- **Tokenized `boundary` parser (lesson from cfMesh run 1):** The runner never greps `constant/polyMesh/boundary` by indentation; `prepare fix-gmsh-patches` and `verify-boundary` parse the OpenFOAM dictionary token stream independent of whitespace or quoting, verifying exact patches `wing`, `symmetry`, `farfield` (`nFaces > 0`, zero `defaultFaces`).
- **Kept in every row artifact (lesson from cfMesh run 2):** `constant/polyMesh/boundary` (plus `meta/boundary.txt`), `log.gmsh`, `log.gmshToFoam`, `log.checkMesh`, `constant/triSurface/wing.geo`, `dry-replay.log`, `gmsh-availability.txt`, `row-eval.json`, `rows.json`, `table.md`, and `meta/worst-places.{json,txt}` (locations by patch, region, and mm bounds of every face in `wrongOrientedFaces`, `skewFaces`, `lowWeightFaces`, `nonOrthoFaces`, and `invalidFaces`, extracted before any 250 MB mesh-tarball omission).

## Gate, words, stop rule, and card text

Unchanged `MeshGateEvaluator` v5 (`WallTreatmentKind.WallResolved`, `MeshKind.UnstructuredOpenFoam`, `FieldIsStationary = false`), `PolyMeshProbe`, surface Hausdorff / base distance, and layer-deficit diagnostics — zero limit changes. Row words (`unmeshed`, `unchecked`, `ungated`, `crashed`, `unreadable`, `unmeasured`, `failed`, `passed`) and trial words (`passed`, `failed`, `incomplete`, plus mixed-crash `trialNote`) match `cfmesh-protocol.md`, with any non-zero `gmsh` or `gmshToFoam` or `fixPatches` exit (or empty `log.gmsh`) mapped to `crashed`.

**Stop rule (Ruling 470):** Run `G1` and `G2`, then the joint `verdict` job. Never add a third Gmsh setting. After this trial — pass, fail, or incomplete — the matter goes to the Owner.

Before the run exists, the card stays as `cfmesh-result.md` left it: Gmsh has not been tried on the 0.40 mm edge. After the run, the card text is decided with the Owner from the measured verdict (Passed: candidate for a foil that is not a loft, not validated, y+ not measured; Failed: all three unstructured engines — snappyHexMesh, cfMesh, Gmsh — failed the unchanged gate on a 0.40 mm trailing edge; Incomplete: no result to recommend).

## What is not shown

A volume solve, y+, forces, SU2, a sharp trailing edge, other first-layer heights or layer counts, wall functions, Netgen (`Algorithm3D = 4` / `OptimizeNetgen`), custom external normal fields (`Using View` / K2), a third Gmsh configuration, a foil that is not a loft, or any change to gate limits or product code.

STOP. No trial mesh until the reader and the Coordinator answer this page.
