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
summary: "Tapered product census, warped hanging-cell diagnosis and checked conversion to linear SU2 elements without new points."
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

## Tapered census and prediction

The prediction above remains fixed. It covers the **example** wing. The supplied
product mesh is **Tapered**, a different wing with 5,962,980 points and 17,673,377
faces. The comparison shows the difference in workload. It cannot validate or
refute the example prediction.

| Quantity | Example prediction | Tapered census |
|---|---:|---:|
| Cells | 4,826,688 | 5,855,376 |
| Hexahedra | 4,806,160 | 5,819,247 |
| Triangular prisms | 1,674 | 2,254 |
| Pyramids / tetrahedra | 0 / 0 | 0 / 0 |
| Other | 18,854 | 33,875 |
| Hanging sides | about 18,000 | 33,711 |

The supplied `census-1.txt` reported 345.869 s and 839,344 KiB peak RSS.
The Windows conversion reproduced the counts. There were 32,488 two-way,
1,062 three-way and 161 seventeen-way sides, 70,899 pieces and 37,188 excess
pieces. The classifier left zero cells unresolved. Tapered has 161 shells
with two 20-gons and 20 quads. No shell has the predicted pair of 34-gons.

## Why cell 2829761 failed

The old planner checked the **sum** of signed volumes under an opposite
polygon. A later face choice could cut a triangle from three vertices along
a slightly bent edge. The triangle could face away from the apex even with
positive total volume. In 230 cases the global vertex ordering determined
the face fan. The other seven used the canonical fallback. Both paths need
the same guard.

The [sparse trial](trial.py) reproduced the reported nodes in order,
`2910406 2894901 2879154 2879096`. The signed tetrahedron volume was
−2.14884979531e−10 m³ against 7.00425532426e−5 m³ for the original cell,
a fraction of −3.06792042241e−6. The base polygon warped by 2.54769426694e−5 m.
The mean of the parent vertices was (1.014875, 0.430314, −1.386243) m.

| Parent shell | Tapered cells | Parents with inverted children |
|---|---:|---:|
| 5 quads and 2 pentagons | 32,364 | 216 |
| 6 quads and 2 hexagons | 1,054 | 9 |
| 4 quads and 2 pentagons | 224 | 3 |
| 6 quads and 2 pentagons | 62 | 0 |
| 4 quads and 2 hexagons | 6 | 0 |
| 8 quads and 2 hexagons | 4 | 0 |
| 20 quads and 2 twenty-sided faces | 161 | 0 |

**228 parents produced 237 inverted tetrahedra** out of 85,772 parents split
by the old vertex rule. Of the inverted children, 219 had bases cut from
pentagons and 18 from hexagons. Exact rational determinants of the binary64
coordinates confirmed all 237 negative signs.

| Measurement over the inverted children | Minimum | Maximum |
|---|---:|---:|
| Signed volume (m³) | −2.148849795e−10 | −7.072995268e−29 |
| Signed volume / source parent volume | −1.838005972e−4 | −2.837089753e−18 |
| Base polygon warp (m) | 5.281683849e−14 | 3.652638797e−5 |
| Warp / polygon diameter | 1.832476688e−11 | 7.658894255e−5 |
| Signed projected triangle area / mean triangle area | −2.022514163e−8 | 3.790132895e−6 |

Parent volume uses the source face fluxes about the mean vertex position.
Warp is the largest absolute vertex distance from the plane through the
face vertex mean normal to the area vector. Diameter is the largest distance
between any two face vertices. Each range has independent extrema.

The parent vertex means span x = −1.357635 to 3.103960 m, **y = 0.430314
to 0.450677 m** and z = −1.390405 to 1.396590 m. This is a band around the
tip plane at y = 0.441588 m. Of the 228 means, 106 lie outboard of that
plane. Nineteen cells touch `farfield`, 209 have only internal faces and
none touches `wing` or `symmetry`.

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
first visible vertex in canonical ID order. For either selection, reject
a candidate on an n-gon with n > 4 if any fan triangle has signed projected
area at most 1% of the mean, |area vector| / (n − 2). This dimensionless
guard avoids cutting off an almost straight rail. It is a selection heuristic.
The actual signed child volumes and face checks remain mandatory.
Cone the opposite triangles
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

### What a sliver means to SU2

Report V / L³, where V is the signed element volume and L is its longest
topological edge. Exclude face and body diagonals. The 1e−6 threshold counts
small tetrahedra without deleting them or relaxing positivity.

SU2 8.5.0 builds a node's dual volume by [adding incident contributions](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/CPhysicalGeometry.cpp#L6235-L6257)
from [absolute sub-tetrahedron volumes](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/dual_grid/CEdge.cpp#L40-L51).
One small primal tetrahedron alone does not establish a near-zero dual volume.
When [mesh quality statistics](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/geometry/CPhysicalGeometry.cpp#L6879-L6890)
run, a nonpositive volume at either edge endpoint triggers an SU2 error.
Any strictly positive value passes that test.
The [steady local time step](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/include/solvers/CFVMFlowSolverBase.hpp#L451-L474)
tests exact zero. A tiny positive dual volume still enters the inviscid
step linearly and the viscous bound quadratically, each divided by its
spectral radius. There is an upper time-step cap and no small-volume floor
in this branch. If exact zero reaches this step, it sets the local step
to zero. For a zero step the
[implicit update](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/include/solvers/CFVMFlowSolverBase.hpp#L840-L877)
sets a unit diagonal and zeros the residual and truncation error. These are
source observations. This proof runs no solver.

## Windows replay on Tapered

From the repository root, choose a fresh output name. All three scripts
use the Python standard library.

```bash
python -B docs/proof/su2-wing-mesh/selftest.py
python -B docs/proof/su2-wing-mesh/trial.py .tmp-cfd/mesh/tapered
python -B -u docs/proof/su2-wing-mesh/wing.py .tmp-cfd/mesh/tapered .tmp-cfd/mesh/tapered.su2
```

The trial scans the ASCII lists, keeping only shells incident to vertices
of faces larger than quads, plus wing coordinates for the tip reference.
It checks that every chosen apex belongs to the sampled set. On Tapered
the 33,875 polygonal parents account for the whole exceptional census.
The trial decoded 128,026 cell shells and 224,969 points in a run of
24.423 s with a peak working set of 576,356,352 bytes. It compared the
old and current orientation probes. The revised plan selected 33,606
vertices, split 72,683 cells and gave zero failed probes. The full reader
also checks native cells, incidence, markers and integrals.

### Full Tapered result

**PASS conversion** on Windows ARM64 with Python 3.15.3. Reading, census,
planning, writing and verification took **444.130 s**. Peak process working
set was **908,824,576 bytes**. The published ASCII file was **809,211,948
bytes**. No cells needed new nodes (0 cells, 0% of source volume). All
5,962,980 point IDs and coordinates round-tripped. No stacked cells were used.

| Integral | Source | Serialized elements or marker | Relative error |
|---|---:|---:|---:|
| Fluid volume (m³) | 47.92998354131682 | 47.92998354131823 | 2.95009e−14 |
| Wing area (m²) | 0.08141114542582871 | 0.08141114542582874 | 3.40931e−16 |

All **6,202,868** serialized elements passed strict positivity and SU2
orientation checks. No hanging side remained. Each parent shell matched
the common face subdivision exactly after cancellation of internal faces.
Every marker record matched its prescribed winding and point IDs. The
input → output face counts were `wing` 37,587 → 37,606, `symmetry`
15,544 → 15,544 and `farfield` 126,433 → 130,673.

| Element | Count | Minimum V / L³ | Source cell at minimum |
|---|---:|---:|---:|
| Tetrahedron | 292,378 | 1.91640376002e−7 | 4,099,541 |
| Pyramid | 127,797 | 5.98916041377e−7 | 4,099,544 |
| Hexahedron | 5,780,439 | 2.32202458949e−6 | 4,114,971 |
| Triangular prism | 2,254 | 3.54779589014e−4 | 4,312,305 |

**5,523 tetrahedra were below 1e−6.** The minimum ratio over all elements
was 1.91640376002e−7. The pyramid minimum also falls below 1e−6.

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
cap on those two WSL inputs remain unmeasured.

## Local evidence and limits

Verified with `py -3.15 -B docs/proof/su2-wing-mesh/selftest.py` on Python
3.15.3. All 19 [solver-free tests](selftest.py) passed, including both paths to the
warped face. The old converter rejected both fixtures at cell 0 with
type 10 nodes `9 6 2 0`. A separate positive sliver checks the threshold
counter and the longest edge calculation. The mixed fixture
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

**Limits** — This checks
the writer's topology and subdivision rules. A refusal establishes a limit of
these rules, not impossibility for every tetrahedralization. Positive signed
volume and SU2 orientation probes do not establish a positive Jacobian
everywhere or acceptable solver quality. No SU2 import, solution, performance
estimate for a solve or backend comparison is claimed.
