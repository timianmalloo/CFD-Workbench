---
id: proof-w9-m4-gmsh-result
title: "M4 Gmsh trial result — both rows crashed, trial incomplete"
type: proof-pack
status: in-review
owner: "@m4-gmsh"
phase: spike
tags: [w9, m4, fr-378, gmsh, hxt, mesh-gate, ruling-470]
links:
  - { to: proof-w9-m4-gmsh-protocol, rel: depends-on }
  - { to: proof-w9-m4-cfmesh-result, rel: relates-to }
  - { to: proof-w9-m4-result, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-01"
summary: >-
  The Gmsh trial (run 53316092333) is incomplete: G1 crashed (18 s, 0.63 GB) and
  G2 crashed (60 s, 1.11 GB), both at exit 1 inside Gmsh's HXT core mesher with
  PLC Error segment-facet intersection (#33 vs #53) and "No elements in volume 114".
  Dry replay passed on both runners, proving the stop is Gmsh's own failure on the
  0.733 mm layer stack over the 0.40 mm blunt trailing edge, not our runner.
---

# M4 Gmsh trial result

Formal words: trial **incomplete**; **G1 crashed**, **G2 crashed**. GitHub Actions run `53316092333` at commit `383dac8ea` (`383dac8ea2db041c88f87f760223697bcbe737aa`, `preparer-hashes.sha256` `77aa124bd81ae16d309acd8aed583f9fa163d4bbe5436d5a5d40e3fb2d5b06b2`), hosted x64 `ubuntu-24.04` (G1: Intel Xeon 6975P-C; G2: AMD EPYC 7763 64-Core Processor), pinned `gmsh=4.12.1+ds1-1.1build2` (binary SHA-256 `08d91cc9...`, `Hxt` enabled) and `openfoam2512=2512.0-2`, `MeshGateEvaluator` v5 unchanged. **Verified,** `m4-gmsh-verdict-53316092333/{rows.json,table.md}`, `m4-gmsh-G1-53316092333/{dry-replay.log,gmsh-availability.txt,G1/log.gmsh}`, and `m4-gmsh-G2-53316092333/{dry-replay.log,gmsh-availability.txt,G2/log.gmsh}`.

| Row | Word | Cells | Non-ortho ° | Skewness | Face wt | 20+ | 10+ | Exp p95 | Area | Distance mm | s | GB | Exit |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| G1 | crashed | — | — | — | — | — | — | — | — | — | 18 | 0.63 | 1 |
| G2 | crashed | — | — | — | — | — | — | — | — | — | 60 | 1.11 | 1 |

Both rows stopped inside `gmsh` (`exit.gmsh = 1`, `capKilled = null`, far below the 12.0 GiB / 12.88 GB RSS cap and 7,200 s wall cap; G1 peak RSS `625,283,072` bytes, Gmsh internal wall 17.70 s; G2 peak RSS `1,112,109,056` bytes, Gmsh internal wall 59.39 s). Neither row reached `gmshToFoam`, `fixPatches`, `checkMesh`, or `MeshGateEvaluator` (`meshPresent: false`, 0-byte mesh archive omitted).

## What the logs say

Both `G1/log.gmsh` and `G2/log.gmsh` follow the exact same sequence (**Verified**):

1. Gmsh reads the 4-solid blunt STL (`32000 facets in solid 0 upper`, `32000 facets in solid 1 lower`, `160 facets in solid 2 tebase`, `399 facets in solid 3 tip`), runs `CreateTopology` and `CreateGeometry` (simplifying planar `tip`, surface 4), meshes all 1D curves (G1: 0.06 s; G2: 0.08 s) and all 2D wing, extruded, and farfield surfaces (G1: 6.37 s; G2: 27.36 s), and builds all four extruded boundary-layer prism volumes (`Meshing volume 1..4 (Extruded)`).
2. When HXT (`Mesh.Algorithm3D = 10`) attempts to tetrahedrally mesh the outer core (`Volume 114`, bounded by the four extruded prism tops `tops[]`, `sym`, and `f1..f5`), facet recovery stops with the exact same entity pair (`Segment ... #33` intersecting `Facet ... #53`):
   - **G1 (18 s, 50,211 core boundary vertices, recovering 113 missing facets):**
     `PLC Error:  A segment and a facet intersect at point (114.53,232.117,-4.00066).` (`Segment: [1212,5] #33 (0)`, `Facet: [1064,41617,29428] #53`) → `Error : HXT 3D mesh failed`, `Error : No elements in volume 114`, exit 1.
   - **G2 (60 s, 93,590 core boundary vertices, recovering 88 missing facets):**
     `PLC Error:  A segment and a facet intersect at point (114.562,230.125,-3.97525).` (`Segment: [1627,5] #33 (0)`, `Facet: [1419,82058,1418] #53`) → `Error : HXT 3D mesh failed`, `Error : No elements in volume 114`, exit 1.

## What `incomplete` / `crashed` means — and what it does not

- **No mesh to judge.** Neither row produced a volume mesh (`Volume 114` has zero elements), so neither row passed or failed `MeshGateEvaluator` v5. Calling Gmsh `failed` on the mesh checks would be false; the protocol word is `crashed` for both rows and `incomplete` for the trial.
- **Gmsh's own geometric stop, not our runner.** On both runners, the pre-run miniature dry replay (`run-gmsh.sh --dry-replay`, written by the exact same `BuildGmshGeo` writer) passed every step with exit 0 (`gmsh` → `gmshToFoam` → `fixPatches` → `checkMesh` → `verifyBoundary`, 888 wing faces, `dry-replay.log`; **Verified**). The dry replay succeeded because its 3-layer stack was `0.218 mm` on a `1.07 mm` base (`0.20×` base height); G1 and G2 stopped inside Gmsh itself when the same pipeline asked for a `0.733 mm` stack on a `0.400 mm` base (`1.83×` base height).

## Where the intersection lies on the wing

Computed directly against the exact `wing-gmsh.stl` (SHA-256 `81f659f26c9b6626291bf2e399aa1c0535d5ac43b39ddfd378b661eb8a3c3f9b`, **Verified**):

- **G1 `(114.53, 232.117, -4.00066)` mm:** span `y = 232.117 mm` (`eta = 0.5158`, **51.6%** of the 450 mm half-span, just outboard of mid-span). At this slice, the leading edge sits at `x = 18.481 mm`, the blunt trailing edge at `x = 114.456 mm` (local blunt chord `95.975 mm`), so `x = 114.530 mm` is **`+0.074 mm` aft of the trailing edge** (**100.08%** chord). The `0.400 mm` base spans `z ∈ [-3.400, -3.000] mm` (upper TE corner `z = -3.000 mm`, lower TE corner `(114.458, 232.117, -3.400) mm`). The intersection sits `dx = +0.072 mm, dz = -0.601 mm` (**`0.605 mm` Euclidean**) from the lower `lower`/`tebase` corner (and `1.004 mm` from `upper`).
- **G2 `(114.562, 230.125, -3.97525)` mm:** span `y = 230.125 mm` (`eta = 0.5114`, **51.1%** half-span, `2.0 mm` inboard of G1). Local slice: leading edge `x = 18.284 mm`, trailing edge `x = 114.496 mm` (local blunt chord `96.212 mm`), so `x = 114.562 mm` is **`+0.067 mm` aft of the trailing edge** (**100.07%** chord). The `0.400 mm` base spans `z ∈ [-3.368, -2.968] mm`; the point sits `dx = +0.065 mm, dz = -0.608 mm` (**`0.611 mm` Euclidean**) from the lower `lower`/`tebase` corner (`1.010 mm` from `upper`).
- **Patch and mechanism (Inferred from verified local geometry and `log.gmsh`):** At both slices, the outward unit normals of `lower` `(0.120, -0.014, -0.993)` and `tebase` `(1.000, 0.020, 0.010)` turn **83.7°** across the lower trailing-edge corner. Notice that `0.605 mm × n_lower = (+0.0724, -0.0082, -0.6008) mm`, placing G1 within `0.5 µm` of `lower`'s outward normal ray from the lower TE corner, well inside the **`0.733 mm` (`0.7331 mm`) 20-layer stack height** (`1.83×` the `0.400 mm` base height). Because `Volume 114` is bounded solely by the four extruded prism tops (`tops[]`) plus the outer box planes, surface `#53` is an extruded outer layer top and `#33` is an extruded boundary curve: with surface cells (`1.5625 mm` in G1, `1.10 mm` in G2) much wider than the `0.400 mm` base and no 3D convex-edge fan, the extruded layer shells of `lower` and `tebase` cross at that lower trailing-edge seam before HXT can recover the core boundary. Refining from `1.5625 mm` to `1.10 mm` with `Smoothing = 5` only shifted the crossing `2.0 mm` along the span on the same `#33`/`#53` entity pair.

## Expectation

Before the run (`gmsh-protocol.md`), both G1 and G2 were expected to finish meshing and reach `checkMesh`, passing R3 (100% 20+ layers), R4 (expansion p95 = 1.180), and R5 while failing R1 / non-orthogonality / skewness (and face weight on G1) at the 90° flat tip and tip-TE convex edges. The run stopped earlier and harder: the 0.733 mm stack on the 0.400 mm base self-intersected along the mid-span lower trailing-edge seam before HXT could produce any volume mesh at all, so neither row even reached the tip-quality test.

## Not shown

3D boundary-layer fans at convex edges (absent in Gmsh 4.12.1's native 3D extrusion). Other ways to grow layers (custom external normal fields / `Using View` / K2, CAD/OpenCASCADE extrusion, Netgen 3D). Other layer counts, first-cell heights, or stack heights. A third Gmsh configuration. A solve, y+, forces, or SU2. Wall functions. A rounded trailing edge. A foil that is not a loft.

## The card

Ruling 470. Run `53316092333` ran Gmsh 4.12.1+ds1-1.1build2 in two configurations (G1, G2) on the 0.40 mm blunt piece; both rows crashed inside HXT with no volume mesh written (`incomplete`). Per `gmsh-protocol.md`, the card records that the Gmsh trial did not finish and offers no result to recommend. No third Gmsh setting is run; the record of all three engines goes to the Owner in `docs/proof/w9-m4-trial/summary.md`.
