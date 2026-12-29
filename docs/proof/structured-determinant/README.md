---
id: proof-structured-determinant
title: "The structured mesh's determinant: what it is, and what our meshes have"
type: proof-pack
status: active
owner: "@ms-r2"
phase: Eight waves rev3, MS r2 (Ruling 388, D7)
tags: [openfoam, 3d-wing, mesh-gate, determinant, ittc]
links:
  - { to: proof-fr057-structured-wing, rel: depends-on }
  - { to: proof-spike-03, rel: relates-to }
review-by: "2027-03-29"
summary: >-
  The mesh gate states a determinant of at least 0.15 locally and above 0.30 in bulk for a structured mesh, and nothing computes it.
  This note fixes the formula from the sources, names what the sources leave open, and holds the measurement of the pinned meshes.
---

# The structured mesh's determinant

## 1. The definition

**What the guideline says.** ITTC 7.5-03-02-03, Revision 02 (2024), section 2.3.7 "Grid Quality", page 9 of 16, opened 2026-12-29 at
`https://www.ittc.info/media/11958/75-03-02-03.pdf` (SHA-256 `a145dd655a32a8bc84f3635b7baba0b5581070d3d2cf0d8771eea7d74c77d217`):

> Typically, the 3x3 determinant for structured grids should be greater than 0.3, as a measure of the Jacobian and associated
> skewness. However, it may be necessary to have a few small cells where the 3x3 determinant is no better than 0.15. For these cases
> it may be necessary to use a smaller time step or increased under-relaxation in order to achieve converged results.

**What it leaves open (Verified: these are all its words on the subject).** It gives no formula and names no tool. So the formula below is
**Inferred**: it is the one published quality measure we found with that name.

**The formula: the relative determinant on the 3x3x3 stencil.** Ansys ICEM CFD Help, 2025 R2, "Determinant (3x3x3 stencil)"
(`https://ansyshelp.ansys.com/public/views/secured/corp/v252/en/icm_help/iblock_determinant3.html`, opened 2026-12-29):

> The Jacobian determinants for hexahedras will be calculated at r,s,t = -1,0,1 of the natural coordinate system of the element
> (27 node positions). […] The final result will then be 1 minus the maximum of the absolute distances divided by max0, so that the
> range of this quality criterion value will be between -1 and 1.

With J the determinant of the cell's trilinear map at each of the 27 positions:

    D = min(J) / max(|J|)

- It equals the quoted form wherever the position of the largest size is positive: 1 - (max - min) / max = min / max.
- It differs for a cell whose largest value is negative. The quoted form gives a wholly inverted cell 1; ours gives -1, because the
  sign is taken from the mesh's own face normals (out of the owner). Both forms are negative for a partly inverted cell.
- **The 27 samples are the measure, not a bound.** The determinant is quadratic in each of r, s and t (on a wedge, in t), so its true
  minimum can lie between two samples, below the value given here.
- Range -1 to 1. 1 for every parallelepiped: size, aspect ratio **and shear** do not change it. It measures how the map varies inside one
  cell (taper, twist, a corner pushed in). 0 or less: a corner is flat or inverted.

**The second reading.** The guideline calls its number "a measure of the Jacobian **and associated skewness**". D does not see a uniform
skew. The scaled Jacobian does: at each corner the determinant of the three unit edge vectors, the smallest of the eight. A cell sheared
by 45 degrees has D = 1 and a scaled Jacobian of 0.71. Both are measured for every cell. D is the reading by name, the scaled Jacobian the
reading by purpose; which one the gate means is a decision, not a measurement.

**Local and bulk.** The guideline speaks of **cells**: above 0.3, with "a few small cells" down to 0.15. It names no mean. The gate's row
(`docs/design/cfd-run-pipeline.md` §5, `MeanStructuredDeterminant`) takes bulk as the **mean** above 0.30. A mean can pass with a large
share of cells under 0.3. So the measurement gives the minimum, the mean and the count of cells under 0.15 and under 0.30.

**Why it is not OpenFOAM's cell determinant.** `checkMesh` writes `mag(det(sum over the internal faces of (S / mean S) squared)) / 8`
(`cellDeterminant`, `primitiveMeshTools.C:945` at tag OpenFOAM-v2512, opened 2026-12-29; the cube is scaled to 1), a measure of how well
face areas surround a cell. It falls with the aspect ratio: under 0.001 at about 27 to 1, whatever the shape
(ADR-0012, DR-F3-1; [verdict](../spike-03/verdict.md), "a different measure from the Jacobian determinant"). A flat slab 1000 to 1
has D = 1.

**Cells that are not plain hexahedra.** None is skipped; each kind is counted.

| kind | what it is here | how it is measured |
|---|---|---|
| hexahedron | six quads, eight points | the 27 positions |
| wedge | the core's cells at the trailing edge and in the pole fan, where one edge is merged | the wedge's own map at its corners and edge middles, 18 positions. **Read as a hexahedron with a collapsed edge it is 0 by the source's own words ("degenerate in one or more edges")**, so the reading matters: the wedges are reported apart |
| cut hexahedron, cut wedge | a cell beside a finer column, whose sides carry the finer side's points | on its eight or six corners, found by following the edges between its two caps. **A kink at a hanging node is not seen**, so these cells have their own rows |
| other | no two caps found | counted, no value |

## 2. The code

`StructuredDeterminant.Measure` (`src/CfdWorkbench.Core/CfdRun/StructuredDeterminant.cs`) takes the points and the connectivity of a
polyMesh and returns one kind and two values per cell. Its hand values are in
`tests/CfdWorkbench.Core.Tests/StructuredWingMeshDeterminantTests.cs`; the working is in the comments there.

| mutation | what turns red |
|---|---|
| the smallest determinant alone, times 8 so that it is the cell's volume for a box | the cube of side 2 reads its volume, 8. The plain determinant without the factor reads 1 there (and 1/8 on the unit cube), so it needs both cubes to be caught |
| the absolute value | the cell with one corner pushed through reads 0.125, not -0.5 |
| the eight corners only | a cell with its top turned by 90 degrees reads 1, not 0.5 |

## 3. The measurement

Not made yet: it starts when the formula has been read.
