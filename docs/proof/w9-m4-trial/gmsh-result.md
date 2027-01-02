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
  PLC Error segment-facet intersection (#33 vs #53) near mid-span and "No elements
  in volume 114". Both rows wrote a partial .msh file with volume 114 empty. Dry
  replay passed on both runners, checking the miniature pipeline only; it does not
  show why G1 and G2 stopped.
---

# M4 Gmsh trial result

Formal words: trial **incomplete**; **G1 crashed**, **G2 crashed**. GitHub Actions run `53316092333` at commit `383dac8ea` (`383dac8ea2db041c88f87f760223697bcbe737aa`, `preparer-hashes.sha256` `77aa124bd81ae16d309acd8aed583f9fa163d4bbe5436d5a5d40e3fb2d5b06b2`), hosted x64 `ubuntu-24.04` (G1: Intel Xeon 6975P-C; G2: AMD EPYC 7763 64-Core Processor), pinned `gmsh=4.12.1+ds1-1.1build2` (binary SHA-256 `08d91cc9...`, `Hxt` enabled) and `openfoam2512=2512.0-2`, `MeshGateEvaluator` v5 unchanged. **Verified,** `m4-gmsh-verdict-53316092333/{rows.json,table.md}`, `m4-gmsh-G1-53316092333/{dry-replay.log,gmsh-availability.txt,G1/log.gmsh}`, and `m4-gmsh-G2-53316092333/{dry-replay.log,gmsh-availability.txt,G2/log.gmsh}`.

| Row | Word | Cells | Non-ortho ° | Skewness | Face wt | 20+ | 10+ | Exp p95 | Area | Distance mm | s | GB | Exit |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| G1 | crashed | — | — | — | — | — | — | — | — | — | 18 | 0.63 | 1 |
| G2 | crashed | — | — | — | — | — | — | — | — | — | 60 | 1.11 | 1 |

Both rows stopped inside `gmsh` (`exit.gmsh = 1`, `capKilled = null`, far below the 12.0 GiB / 12.88 GB RSS cap and 7,200 s wall cap; G1 peak RSS `625,283,072` bytes, Gmsh internal wall 17.70 s; G2 peak RSS `1,112,109,056` bytes, Gmsh internal wall 59.39 s). Both rows wrote a partial `constant/wing.msh` file (`G1/log.gmsh:159–167`, `G2/log.gmsh:159–167`) leaving `Volume 114` empty. Neither row reached `gmshToFoam`, `fixPatches`, `checkMesh`, or `MeshGateEvaluator` (`meshPresent: false`, 0-byte OpenFOAM mesh archive omitted).

## What the logs say

Both `G1/log.gmsh` and `G2/log.gmsh` follow the exact same sequence (**Verified**):

1. Gmsh reads the 4-solid blunt STL (`32000 facets in solid 0 upper`, `32000 facets in solid 1 lower`, `160 facets in solid 2 tebase`, `399 facets in solid 3 tip`), runs `CreateTopology` and `CreateGeometry` (simplifying planar `tip`, surface 4), meshes all 1D curves (G1: 0.06 s; G2: 0.08 s) and all 2D wing, extruded, and farfield surfaces (G1: 6.37 s; G2: 27.36 s), and builds all four extruded boundary-layer prism volumes (`Meshing volume 1..4 (Extruded)`).
2. When HXT (`Mesh.Algorithm3D = 10`) attempts to tetrahedrally mesh the outer core (`Volume 114`, bounded by `tops[]`, `sym`, and `f1..f5`), facet recovery stops near the middle of the span with the same entity pair (`Segment ... #33` intersecting `Facet ... #53`), leaving `Volume 114` empty; Gmsh then writes a partial `constant/wing.msh` and exits 1:
   - **G1 (18 s, 50,211 core boundary vertices, recovering 113 missing facets):**
     `PLC Error:  A segment and a facet intersect at point (114.53,232.117,-4.00066).` (`Segment: [1212,5] #33 (0)`, `Facet: [1064,41617,29428] #53`) → `Error : HXT 3D mesh failed`, `Error : No elements in volume 114` → `902191 nodes 1911219 elements`, wrote partial `constant/wing.msh`, exit 1 (`G1/log.gmsh:150–167`).
   - **G2 (60 s, 93,590 core boundary vertices, recovering 88 missing facets):**
     `PLC Error:  A segment and a facet intersect at point (114.562,230.125,-3.97525).` (`Segment: [1627,5] #33 (0)`, `Facet: [1419,82058,1418] #53`) → `Error : HXT 3D mesh failed`, `Error : No elements in volume 114` → `1786350 nodes 3772503 elements`, wrote partial `constant/wing.msh`, exit 1 (`G2/log.gmsh:150–167`).

## What `incomplete` / `crashed` means — and what it does not

- **Partial `.msh` file, no complete mesh to judge.** Both rows wrote a partial `.msh` file (`G1/log.gmsh:159–167`, `G2/log.gmsh:159–167`) while leaving `Volume 114` empty, and neither row produced a complete volume mesh or reached `gmshToFoam`, `checkMesh`, or `MeshGateEvaluator` v5. Calling Gmsh `failed` on the mesh checks would be false; the protocol word is `crashed` for both rows and `incomplete` for the trial.
- **The dry replay does not show why.** On both runners, the pre-run miniature dry replay (`run-gmsh.sh --dry-replay`, written by `BuildGmshGeo`) passed every step with exit 0 (`gmsh` → `gmshToFoam` → `fixPatches` → `checkMesh` → `verifyBoundary`, 888 wing faces, `dry-replay.log`; **Verified**). That checks the runner pipeline on the miniature case only; the dry replay does not show why G1 and G2 stopped during HXT recovery.

## Where the logs locate the intersection

From `G1/log.gmsh:150–154` and `G2/log.gmsh:150–154` (**Verified**):

- **G1:** `(114.53, 232.117, -4.00066)` mm — `y = 232.117 mm`, near the middle of the 450 mm half-span, while HXT was recovering 113 missing facets of `Volume 114`.
- **G2:** `(114.562, 230.125, -3.97525)` mm — `y = 230.125 mm`, near the middle of the 450 mm half-span, while HXT was recovering 88 missing facets of `Volume 114`.
- **What cannot be checked from the archive:** `wing-gmsh.stl` (recorded hash `81f659f26c9b6626291bf2e399aa1c0535d5ac43b39ddfd378b661eb8a3c3f9b` in `rows.json`) was not kept in the run archive, so the exact seam, local chord offsets, distances to the trailing-edge corners, and surface normal turn cannot be checked from the archived files.

## Expectation

Before the run (`gmsh-protocol.md`), both G1 and G2 were expected to finish meshing and reach `checkMesh`, passing R3 (100% 20+ layers), R4 (expansion p95 = 1.180), and R5 while failing R1 / non-orthogonality / skewness (and face weight on G1) at the 90° flat tip and tip-TE convex edges. Instead, both rows stopped inside HXT during facet recovery near mid-span, wrote a partial `.msh` file with `Volume 114` empty, and exited 1 before `gmshToFoam` or `checkMesh`.

## Not shown

3D boundary-layer fans at convex edges (absent in Gmsh 4.12.1's native 3D extrusion). Other ways to grow layers (custom external normal fields / `Using View` / K2, CAD/OpenCASCADE extrusion, Netgen 3D). Other layer counts, first-cell heights, or stack heights. A third Gmsh configuration. A solve, y+, forces, or SU2. Wall functions. A rounded trailing edge. A foil that is not a loft.

## The card

Ruling 470 and Ruling 478. Run `53316092333` ran Gmsh 4.12.1+ds1-1.1build2 in two configurations (G1, G2) on the 0.40 mm blunt piece; both rows crashed inside HXT, writing a partial `.msh` file with `Volume 114` empty and no complete volume mesh (`incomplete`). No third Gmsh setting is run; the closing record and card wording are in `docs/proof/w9-m4-trial/summary.md`.
