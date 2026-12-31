---
id: proof-su2-wing-mesh
title: "SU2 half-wing mesh census and conversion"
type: proof-pack
status: active
owner: "SU2 r2"
phase: spike
tags: [su2, openfoam, mesh, 3d-wing]
links:
  - { to: proof-su2-section-mesh, rel: relates-to }
  - { to: proof-fr086-grid-study, rel: depends-on }
  - { to: proof-structured-determinant, rel: depends-on }
review-by: "2027-02-01"
summary: "Solver-free census of the structured half wing and checked conversion to linear SU2 elements. Product measurements pending."
---

# SU2 half-wing mesh

## Acceptance rules fixed before measurement

Use the original point IDs and exactly round-trip each binary64 coordinate in metres.
Require finite, strictly positive signed volume in **every** output element and positive
determinants for every ordering probe used by SU2 8.5.0. Reject repeated IDs, open
cells, unmatched subdivisions and reversed orientation. Use no absolute values to
repair a volume. Preserve each patch and its outward winding.

| Integral over the half domain | Maximum absolute difference divided by positive source value |
|---|---:|
| Fluid volume (m³) | 1e-6 |
| Wetted area of `wing` including the tip (m²) | 1e-6 |

These are engineering acceptance limits. Splitting a warped polygon changes its
piecewise planar surface. The allowance is one part per million for that change and
summation error. No rounding allowance applies to face incidence or node identity.
A named refusal with the census is a result. Never publish a partial mesh.

## Prediction before running this census

[FR-086](../fr086-grid-study/README.md) used the example at 7 m/s, 3 degrees,
standard first layer, r = 1. Its 4,826,688 cells were revision 4.
[The revision 5 pins](../../../tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs#L519-L527)
retain 4,921,918 points, 14,575,000 faces and that cell count.
The following is an inference from [StructuredWingMesh.Build](../../../src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs#L820-L1031)
**calibrated by prior measurements** in the [determinant study, rows 114–117](../structured-determinant/README.md#L114-L117).
Those rows use corner paths. This prediction tests whether their whole cells actually
have the corresponding face cycles.

| Class | Predicted cells | Reason |
|---|---:|---|
| Hexahedron | 4,806,160 | Uncut four-sided columns with two quad caps |
| Triangular prism | 1,674 | 18 collapsed columns × 93 beyond-tip steps, two triangles and three quads |
| Pyramid | 0 | Column corners merge along a line at both stations together |
| Tetrahedron | 0 | Same reason |
| Other, cut columns | 18,761 | Two quad caps and at least four side polygons. Extra edge points alone can change a quad into a pentagon |
| Other, trailing-edge fan | 93 | One merged column per step. For M = 16 expect 36 faces, two 34-gons and 34 quads |
| **Other, total** | **18,854** | The fan is a polygonal prism, outside type 13 |

The pole merges lines before extrusion (lines 490–502). `Dedupe` removes the
collapsed edge. `FanPolygon` instead keeps 2M + 2 distinct vertices around a cap
(lines 1041–1069). The fan prediction assumes the default core count survives
`CoreCellsFor` and the fan sides are uncut. The histogram tests both.

**Lower confidence projection** — about **18,000 split sides**, mostly two-way.
For F faces, C cells and B boundary faces, the excess side pieces are
`2F − B − 6C + 1674 − 30×93 = 188756 − B`. This counts k − 1 for a k-way
split. As a sizing model, take 170 wall intervals, 102 wake intervals,
58 radial layers, 213 wing steps and 250 effective outer steps after coarsening.
Then B ≈ 2×(272×58 + 168×16 + 1) + 170×213 + (272 + 116)×250 = 170,140.
That gives about 18,600 extra pieces. Allowing a small share of three-way splits
gives the rounded prediction above. The model uses the defaults in Options,
NormalCells, WingStations and the nested levels in Build (lines 878–918).
The effective outer count and wall count are estimates. Exact level differences
require the in-plane edge lengths at each station (lines 840–866).
Neither the fine histogram nor the number of two-way sides follows from the
prior cell totals alone.

## Why the conversion needs a conformity check

The [native format](https://su2code.github.io/docs_v7/Mesh-File/) gives VTK IDs,
zero-based point labels and the section layout. The pinned
[8.5.0 ASCII finite-volume reader](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/meshreader/CSU2ASCIIMeshReaderFVM.cpp#L368-L485)
has four volume cases in 3D, tetrahedron 10, hex 12, triangular prism 13 and
pyramid 14. [Boundary faces](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/meshreader/CSU2ASCIIMeshReaderFVM.cpp#L140-L177)
are triangles 5 or quads 9 in 3D.
[SetElement_Connectivity](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/CPhysicalGeometry.cpp#L4242-L4268)
sets one neighbour per face.
[FindFace](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/CPhysicalGeometry.cpp#L6486-L6547)
requires the common node set to match a complete face on **both** elements.
This rules out leaving a coarse face opposite two smaller faces in this path.
An unmatched interface need not produce a helpful reader error.

## Method

### Read the product mesh

[The product](../../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L315-L321)
calls [StructuredWingMesh.Write](../../../src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs#L1074-L1145).
Use the five undecomposed ASCII lists in its layout, one record per line.
[wing.py](wing.py) reads them sequentially. It retains packed coordinates,
face offsets, labels and signed cell-to-face references. Reverse each neighbour
loop so all loops point out of the cell. Check patch types, ranges and coverage.

### Classify the cells

Accept a native element only when all oriented face cycles match its template
and every corner ID is distinct. For every other cell, check edge closure and
Euler's relation. Count the sorted face sizes including repeats. For example,
`sizes={4: 5, 5: 2}` means five quads and two pentagons.

### Count hanging sides

Count a logical hanging side **once on the coarse cell**. Follow the
[determinant reader's cap and edge method](../../../src/CfdWorkbench.Core/CfdRun/StructuredDeterminant.cs#L157-L192)
for the wing's triangular or quadrilateral columns. Try disjoint caps and
follow the straightest edges covering every vertex once, with each turn under
60 degrees. Group the faces between adjacent paths. A k-way side has k pieces
with distinct internal neighbours. `two_way` counts k = 2. A vertex on one
edge alone contributes zero. A whole polygonal extrusion has no such cuts.
Check `unresolved` before interpreting the count. A nonzero value means some
other cells lack a recognized column shape and the count could be low.

### Split cells without adding points

For an exceptional cell choose an existing vertex that sees its faces and
works for the other uncovered exceptional cells sharing it. Use selection
order globally. The earliest chosen vertex on a face fixes its diagonal
or triangle fan in both incident cells. An unselected large face uses the
first visible vertex in canonical ID order. Cone the opposite triangles
and remaining quads into tets and pyramids. This also divides adjacent native
cells incident to a selected vertex. Other native elements keep their type.
Opposite cuts with complete intermediate rings can instead form a stack of
hexes if the strips already match or only boundary polygons need splitting.
If neither works, report `blocked_cells`, the first cell and its face sizes.
No point is inserted, dropped, merged or moved.

### Check the serialized elements

Stream a temporary ASCII file beside the destination, backfill `NELEM` and
reopen it. For each original cell cancel oppositely wound child faces and
require exact equality of the rest with its prescribed surface. Check every
serialized element against [SU2's orientation tests](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/CPhysicalGeometry.cpp#L3720-L3768).
In particular the prism probes are (0,2,1,3) and (3,4,5,2). Require strictly
positive signs even where SU2 only checks for a negative sign. Read back all
coordinates and all marker rows. Rename the file only after all checks pass.

### Compare volume and wetted area

Compute the source volume from the outward **boundary** alone, triangulating
each polygon about its vertex mean and summing signed tetrahedral volumes
about one common origin. Independently sum output **cell** volumes using
local origins and the mean of both diagonals for warped quads. Wetted area
is the sum of magnitudes of the polygon area vectors, once over the original
wing and once over the serialized wing. A split can change this sum.

## Coordinator replay

Use Bash inside `cfdw-openfoam2512-arm64` with Python 3.10 or later.
From the repository root, supply existing product case directories in
`SMALL` and `COARSE` and an existing scratch directory in `OUT`.
Use the smallest available product wing first, then the FR-086 coarse example.
The runner does no case generation, build, decomposition or solve.

```bash
proof=docs/proof/su2-wing-mesh
bash "$proof/run.sh" "$SMALL/constant/polyMesh" "$OUT/small.su2"
bash "$proof/run.sh" "$COARSE/constant/polyMesh" "$OUT/coarse.su2"
```

Each invocation runs the self-tests first. Use fresh output names. Omit the
output argument for census alone, including to record the coarse counts after
a small-case refusal. Keep the receipts and large meshes outside git. Record
the input counts, histogram, split counts, any refusal, measured elapsed seconds
and Linux peak RSS separately for each computer. A conversion needs
`PASS conversion` **after** the product counts and a zero exit. The synthetic
test receipt is separate. A refusal ends conversion for that input.

[run.sh](run.sh) caps virtual address space at 3,800,000 KiB (3,891,200,000 bytes).
The packed input estimate is about 0.66 GB for the pinned counts, assuming
four nodes per face on average. The script prints actual packed bytes. It also
needs one output count per cell, temporary indices for exceptional cells,
interpreter and allocator space. Peak RSS and successful completion under the
cap on the two product inputs remain unmeasured.

## Local evidence and limits

Verified with `py -3.15 -B docs/proof/su2-wing-mesh/selftest.py` on Python
3.15.3. All 13 [solver-free tests](selftest.py) passed. The mixed fixture
retains all four native types. The two-way fixture gave the following receipt.

```text
points=16 faces=16 internal=3 cells=3 packed_bytes=884
hex=2 prism=0 pyramid=0 tet=0 other=1
other faces=7 sizes={4: 5, 5: 2} cells=1
hanging_sides=1 two_way=1 pieces=2 excess=1 by_neighbours={2: 1} unresolved=0
split_vertices=1 stacked_cells=0
marker=wing input=1 output=2
marker=symmetry input=1 output=1
marker=farfield input=11 output=16
volume=2 polyMesh=2 relative_error=0
wing_area=1 polyMesh=1 relative_error=0
checked=8 by_type={10: 3, 14: 3, 12: 2}
PASS conversion
```

The other controls include a missing hanging node, a repeated input ID, a
repeated output ID, a mirror with unchanged winding, two 34-sided fans, a
warped quad, an edge-only cut, three neighbours, opposing cuts and a named
refusal for a concave cell with no visible vertex.

**Open** — No product census or product conversion has run here. This checks
the writer's topology and subdivision rules. A refusal establishes a limit of
these rules, not impossibility for every tetrahedralization. Positive signed
volume and SU2 orientation probes do not establish a positive Jacobian
everywhere or acceptable solver quality. No SU2 import, solution, performance
estimate for a solve or backend comparison is claimed.
