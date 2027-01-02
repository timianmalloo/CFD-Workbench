---
id: proof-w9-m4-cfmesh-result
title: "M4 cfMesh trial result — both rows failed"
type: proof-pack
status: in-review
owner: "@m4-cfmesh"
phase: spike
tags: [w9, m4, fr-378, cfmesh, cartesianmesh, mesh-gate]
links:
  - { to: proof-w9-m4-cfmesh-protocol, rel: depends-on }
  - { to: proof-w9-m4-result, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-01"
summary: >-
  Run 2 of the cfMesh trial (run 53306213300) is failed: C1 failed, C2 failed.
  C1 left 11,203 inverted face pyramids and 54.5% of trailing-edge faces under
  10 layers. C2 reached 99.99% at 10+ layers (30 of 238,892 faces short) and
  confined all 193 pyramid errors (on 175 different tip and trailing-edge faces,
  18 counted twice) and 59 skew faces to a 0.5 mm box at the trailing-edge tip
  corner (the 0.5 mm box leaves out some of the 68 low-weight faces, which span
  1.43 × 0.69 × 0.87 mm near that corner), while expansion ratio p95 stayed 6.051
  (excluding columns with fewer than two layers). Gmsh is the next engine.
---

# M4 cfMesh trial result

Formal words: trial **failed**; **C1 failed**, **C2 failed**. Run 2 is GitHub Actions run `53306213300` at commit `b84cdafcc`, hosted x64 `ubuntu-24.04` (C1: AMD EPYC 9V45 96-Core Processor; C2: AMD EPYC 9V74 80-Core Processor), OpenFOAM ESI v2512 (`openfoam2512=2512.0-2`, build `_bd2b6720-20260127`), `MeshGateEvaluator` v5 unchanged. **Verified,** `m4-cfmesh-verdict-53306213300/rows.json`, `table.md`, and per-row `log.checkMesh`.

| Row | Word | Cells | Non-ortho ° | Skewness | Face wt | 20+ | 10+ | Exp p95 | Inverted faces | Area | Distance mm | s | GB |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| C1 | failed | 2,115,087 | 177.2 | 2,490.23 | 0.00010 | 96.33% | 96.44% | 6.400 | 11,203 | −0.20% | 1.390 | 792 | 2.84 |
| C2 | failed | 7,874,177 | 170.7 | 64.08 | 0.00068 | 99.99% | 99.99% | 6.051 | 193 | −0.01% | 0.134 | 509 | 10.61 |

Seconds and GB are the total meshing and check time (`surfaceFeatureEdges` + `cartesianMesh` + `checkMesh`) and the peak RSS across those steps: C1 `cartesianMesh` 769 s / 1.87 GB, `checkMesh` 22 s / 2.84 GB, `surfaceFeatureEdges` 1 s / 0.05 GB (gate step 5 s / 0.80 GB); C2 `cartesianMesh` 387 s / 8.03 GB, `checkMesh` 121 s / 10.61 GB, `surfaceFeatureEdges` 1 s / 0.05 GB (gate step 17 s / 2.80 GB). Both stayed under the 12.0 GiB (12.88 GB) RSS cap and all wall-time caps. Distance is the Hausdorff maximum against the drawn 0.40 mm blunt STL (TE base max: C1 1.346 mm, C2 0.071 mm; wall-to-drawn max: C1 0.575 mm, C2 0.069 mm). Both pass R5: area −0.20% and −0.01% (limit 1%), box axis max deviation 0.025 mm and 0.069 mm (limit 0.3 mm). Median first layer (asked 5.0 µm, not gated): C1 5.00 µm (`4.999 µm`), C2 2.87 µm (`2.874 µm`). y+ was not required.

## What the two show

**C1 (product baseline on 0.40 mm blunt piece).** Fails 8 non-report-only `checkMesh` checks (10 total) and 12 gate measures (**Verified,** `C1/log.checkMesh`, `rows.json`): 1,535 negative-volume cells (min −2.97e-10 m³), 11,203 inverted face pyramids (8,992 faces in `wrongOrientedFaces`), 80,053 non-orthogonal faces (75,181 > 70° and 4,872 errors; max 177.19°), 1,680 skew faces (max 2,490.23), 1,679 low-weight faces (min 0.000104), and expansion ratio p95 6.400 (max 151.53; limit 1.2). Under 10 layers: 1,509 of 42,396 wing faces (3.56%), of which **1,459 of 2,678 trailing-edge faces (54.5%, 96.7% of the entire deficit)** spread across all ten spanwise bins (0.3–450.0 mm). Leading edge holds 100% (3,354 of 3,354 at 20+); tip has 22 of 994 (2.2%) under 10, root 48 of 1,223 (3.9%), interior 47 of 34,441 (0.1%). Putting a 0.40 mm base into 1.5625 mm cells leaves the same trailing-edge failure class measured on the sharp edge in W6a Config 3 (TE 10+ 57.5%, expansion p95 6.32).

**C2 (0.78125 mm wing shell + five 0.1953 mm TE boxes + `allowDiscontinuity 1` + tuned layer optimiser).** Fails 8 non-report-only `checkMesh` checks (10 total) and 11 gate measures (**Verified,** `C2/log.checkMesh`, `rows.json`): 37 negative-volume cells (min −4.63e-14 m³), 193 pyramid errors on 175 different tip and trailing-edge faces in `wrongOrientedFaces` (18 internal faces counted twice for failing both owner and neighbour pyramids), 2,630 non-orthogonal faces (2,505 > 70° and 125 errors; max 170.67°), 59 skew faces (max 64.08), 68 low-weight faces (min 0.000682), expansion ratio p95 6.051 (max 19.76; limit 1.2), and 30 of 238,892 wing faces under 10 layers (99.987% at 10+; 33 under 20, 99.986% at 20+). Leading edge (12,552 faces), root (6,063 faces), and interior (137,600 faces) each reach 100% at 20+ layers; trailing edge reaches 99.963% at 10+ (30 of 81,853 under 10) and tip 99.338% (30 of 4,531 under 10).

**Where C2's 193 pyramid errors (175 different tip and trailing-edge faces, 18 counted twice) and cfMesh's 229 `invalidFaces` lie.** Read directly from `m4-cfmesh-C2-53306213300/meshes/C2-polyMesh.tar.xz` (`polyMesh/sets/{wrongOrientedFaces,invalidFaces,skewFaces,lowWeightFaces,nonOrthoFaces}`, `faces`, `points`, `boundary`; **Verified**):

- **All 175 different faces** in `wrongOrientedFaces` (162 internal, 13 on `wing`, producing all 193 pyramid errors with 18 internal faces counted twice) lie inside one 0.39 × 0.39 × 0.51 mm box at the **trailing-edge tip junction**: `X ∈ [109.77, 110.15] mm`, `Y ∈ [449.62, 450.01] mm`, `Z ∈ [-6.80, -6.30] mm` (span 99.9–100.0%, within 0.39 mm of the flat tip cap at `y = 450.0 mm`). **All 59 of 59** `skewFaces` (`X ∈ [109.77, 110.15] mm`, `Y ∈ [449.62, 450.01] mm`, `Z ∈ [-6.80, -6.32] mm`) lie inside that same 0.5 mm box.
- **All 229 of 229** faces in cfMesh's `invalidFaces` (`X ∈ [109.59, 110.16] mm`, `Y ∈ [449.62, 450.03] mm`, `Z ∈ [-6.84, -6.30] mm`), **all 68 of 68** `lowWeightFaces` (`X ∈ [108.73, 110.16] mm`, `Y ∈ [449.54, 450.23] mm`, `Z ∈ [-7.19, -6.32] mm`, a 1.43 × 0.69 × 0.87 mm region), and **all 30 of 30** wing faces under 10 layers (`table.md`, `Y ∈ [449.41, 450.00] mm`) lie near that trailing-edge tip corner; **the 0.5 mm box leaves out some faces of low weight** (as well as some `invalidFaces` and short-layer faces).
- Of the 2,630 `nonOrthoFaces`, split at `Y = 449 mm`: **2,266 (86.2%)** lie at the trailing-edge tip corner (`Y ≥ 449 mm`, `X ≥ 108 mm`), **362 (13.8%)** along the mid-span trailing edge (`Y ∈ [72.66, 439.85] mm`), and **2 (0.1%)** elsewhere on the tip (`Y ≥ 449 mm`, `X ∈ [97.75, 98.12] mm`).
- **Expansion ratio p95 = 6.051 (against the 1.2 limit) does not establish spatial spread.** In `PolyMeshProbe.cs:134`, `ExpansionRatioP95` leaves out columns with fewer than two layers, and the row does not record the included column count or where the high-ratio columns sit; p95 alone therefore cannot establish how many columns exceed 6.05× or where they sit relative to the tip.

## Run 1 void

Run 1 (`53302876359`, 2 January 2027) is void (`incomplete`, both rows `unmeshed`). Both `cartesianMesh` runs finished at exit 0 with `End` (C1 1,309 s / 1.88 GB; C2 267 s / 8.09 GB), but `run-cfmesh.sh` matched `constant/polyMesh/boundary` with a leading-indent pattern. `cartesianMesh` writes patch names at column 0 without an indent, so the runner rejected both meshes before `checkMesh` and did not archive them. Commit `b84cdafcc` fixed the pattern and printed the boundary entries; no setting, limit, piece, cap, or rule changed before run 2 (`53306213300`).

## Expectation

Before the run (`cfmesh-protocol.md`), C1 was expected to fail on base resolution, `ExpansionRatioP95 > 1.2`, and inverted TE cells; that held. C2 was marked uncertain with main failure risks named as `ExpansionRatioP95 > 1.2`, a compressed first layer (~4.5 µm predicted vs 2.87 µm measured), and non-orthogonality, skewness > 4, or negative volumes at the 90° tip and trailing-edge corners; all three appeared. C2's TE boxes cleared layer loss along the entire mid-span trailing edge and isolated every inverted and skew face to a 0.5 mm box at the tip-TE corner (the 0.5 mm box leaves out some of the 68 low-weight faces, which span 1.43 × 0.69 × 0.87 mm near that corner), but did not fix the expansion ratio p95 jump (6.051 vs 1.2) or the corner inversion. C2 also grew to 7.87 M cells and 10.61 GB (`checkMesh` peak RSS) against the 4.5–5.7 M cell and 6–8 GB estimate (2.27 GB below the 12.0 GiB cap).

## Not shown

Other first-cell heights or layer counts. Other versions of cfMesh. A third cfMesh configuration. A solve, y+, or forces. SU2. Symmetry-plane flatness (not gated by R1–R5). Wall functions. A foil that is not a loft.

## The card

Ruling 460. Run 2 (`53306213300`) ran cfMesh (`cartesianMesh`, OpenFOAM ESI v2512) in two configurations (C1 baseline, C2 refined wing and trailing-edge boxes) on the 0.40 mm blunt piece; both rows failed `MeshGateEvaluator` v5. The card may say, in the words of the protocol: cfMesh did not pass the mesh checks on a 0.40 mm trailing edge (both C1 and C2 failed). The next engine to try is Gmsh. It has not been tried on this edge.
