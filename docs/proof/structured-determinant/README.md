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
  Section 4 reads OpenFOAM's own measures at the low cells, and their distance to the wing, shows that the mesher still makes the fine mesh of FR-086, and says why no solve was made. The harm of the low cells is not measured.
---

# The structured mesh's determinant

## 1. The definition

**What the guideline says.** ITTC 7.5-03-02-03, Revision 02 (2024), section 2.3.7 "Grid Quality", page 9 of 16, opened 2026-12-29 at
`https://www.ittc.info/media/11958/75-03-02-03.pdf` (SHA-256 `a145dd655a32a8bc84f3635b7baba0b5581070d3d2cf0d8771eea7d74c77d217`):

> Typically, the 3x3 determinant for structured grids should be greater than 0.3, as a measure of the Jacobian and associated
> skewness. However, it may be necessary to have a few small cells where the 3x3 determinant is no better than 0.15. For these cases
> it may be necessary to use a smaller time step or increased under-relaxation in order to achieve converged results.

The sentence before it: "Check the grid quality to guarantee that all volumes are positive (positive Jacobian in structured grids), skewness
and aspect ratio are acceptable, and that orthogonality is nearly satisfied in most places."

**What it leaves open (Verified: with that sentence, these are all its words on the subject).** It gives no formula and names no tool. The
quantity below is the 3x3x3 determinant of ICEM, Verified by algebra; that ITTC means that quantity, Inferred: it is the one published quality
measure we found with that name.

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
face areas surround a cell. It falls with the aspect ratio: under 0.001 at about 27 to 1
for a square slab (ADR-0012 marks it Inferred; DR-F3-1; [verdict](../spike-03/verdict.md), "a different measure from the Jacobian determinant"). A flat slab 1000 to 1
has D = 1.

**Cells that are not plain hexahedra.** None is skipped; each kind is counted.

| kind | what it is here | how it is measured |
|---|---|---|
| hexahedron | six quads, eight points | the 27 positions |
| wedge | the core's cells at the trailing edge and in the pole fan, where one edge is merged | the wedge's own map at its corners and edge middles, 18 positions. **Read as a hexahedron with a collapsed edge it is 0 by the source's own words ("degenerate in one or more edges")**, so the reading matters: the wedges are reported apart |
| cut hexahedron | a cell beside a finer column, whose sides carry the finer side's points | on its eight corners, found by following the edges between its two caps. **A kink at a hanging node is not seen**, so these cells have their own rows |
| cut wedge | the core's first cell in every layer past the tip: a triangle whose far side runs along the blunt trailing edge and is cut there into some 32 pieces | on its six corners. A point where the outline turns less than 45 degrees is on a side. The far side bends by 11 to 32 degrees in its middle (four layers of the example read), **and the value does not see that** |
| other | no two caps found | counted, no value |

## 2. The code

`StructuredDeterminant.Measure` (`src/CfdWorkbench.Core/CfdRun/StructuredDeterminant.cs`) takes the points and the connectivity of a
polyMesh and returns one kind and two values per cell. It refuses a mesh with a cut wedge outside the core's first column, and any cut wedge
where the caller gives no columns: a cut hexahedron with a collapsed corner reads the same. Its hand values are in
`tests/CfdWorkbench.Core.Tests/StructuredWingMeshDeterminantTests.cs`; the working is in the comments there.

| mutation | what turns red |
|---|---|
| the smallest determinant alone, times 8 so that it is the cell's volume for a box | the cube of side 2 reads its volume, 8. The plain determinant without the factor reads 1 there (and 1/8 on the unit cube), so it needs both cubes to be caught |
| the absolute value | the cell with one corner pushed through reads 0.125, not -0.5 |
| the eight corners only | a cell with its top turned by 90 degrees reads 1, not 0.5 |
| the core's first cell taken as four-sided (the first form of the code) | "a wedge beside three finer columns: expected CutWedge, relative 1 … actual CutHexahedron, -5.55E-17" |
| no guard on the column of a cut wedge (the first form of the code) | "a cut wedge measured by a caller that gives no columns: expected refused; actual a determinant of 1" |
| its corners taken at 30 degrees, not 45 | "a wedge whose far side bends: expected CutWedge … actual CutHexahedron, 0.089" |

## 3. The measurement

`bash docs/proof/structured-determinant/measure.sh <out>` makes every mesh again and prints these rows (Release, ARM64, generator
revision 5, 2026-12-30, about 8 minutes). D is the 3x3x3 determinant of ICEM, Verified by algebra; that ITTC means that quantity, Inferred. S is the scaled Jacobian. **No cell was left unmeasured** and none
has a D of 0 or less. The example was also written as a polyMesh, read back and measured: the same kind and the same two values in all 4,826,688 cells.

**Result.**

- **No mesh meets 0.15 in every cell.** Each has 267 to 1,696 cells under it. The smallest D is 0.0027 (FOILR37 refined 1.15).
- **Every mesh has a mean D over 0.30**, 0.87 to 0.96 in every kind.
- 1,173 to 3,666 cells are at or under 0.30: at most 0.049 % of a mesh's cells and 0.0007 % of its volume.
- **Every cell under a floor is a plain hexahedron.** No wedge and no cut cell is.
- **Every wedge reads 0 when it is taken as a collapsed hexahedron**, by the source's own words. The wedge rows below use the wedge's own map.
- S has no floor in any source and is not judged. Its low values in the wedges are the sharp angle at the fan's point.

| mesh | kind | cells | min D | mean D | D < 0.15: cells | by volume | D ≤ 0.30: cells | by volume | min S | mean S |
|---|---|---|---|---|---|---|---|---|---|---|
| example | hexahedron | 4806160 | 0.0561 | 0.9425 | 267 | 1.40e-4 % | 1173 | 5.85e-4 % | 0.4708 | 0.9828 |
| example | wedge | 1674 | 0.7376 | 0.9207 | 0 | 0 | 0 | 0 | 0.0475 | 0.1373 |
| example | cut hexahedron | 18761 | 0.4268 | 0.8959 | 0 | 0 | 0 | 0 | 0.5516 | 0.9722 |
| example | cut wedge | 93 | 0.7541 | 0.9145 | 0 | 0 | 0 | 0 | 0.2437 | 0.6508 |
| example refined 1.15 | hexahedron | 7518916 | 0.0046 | 0.9514 | 402 | 8.80e-5 % | 1619 | 3.16e-4 % | 0.4787 | 0.9834 |
| example refined 1.15 | wedge | 2160 | 0.7593 | 0.9303 | 0 | 0 | 0 | 0 | 0.0409 | 0.1169 |
| example refined 1.15 | cut hexahedron | 24414 | 0.5140 | 0.9149 | 0 | 0 | 0 | 0 | 0.6164 | 0.9765 |
| example refined 1.15 | cut wedge | 108 | 0.7760 | 0.9230 | 0 | 0 | 0 | 0 | 0.2436 | 0.6650 |
| example refined 1.3225 | hexahedron | 11549730 | 0.0287 | 0.9582 | 538 | 2.57e-5 % | 2026 | 1.71e-4 % | 0.4750 | 0.9835 |
| example refined 1.3225 | wedge | 3000 | 0.7838 | 0.9398 | 0 | 0 | 0 | 0 | 0.0353 | 0.1027 |
| example refined 1.3225 | cut hexahedron | 34008 | 0.5993 | 0.9285 | 0 | 0 | 0 | 0 | 0.6164 | 0.9787 |
| example refined 1.3225 | cut wedge | 125 | 0.7992 | 0.9306 | 0 | 0 | 0 | 0 | 0.2436 | 0.6740 |
| swept tapered dihedral | hexahedron | 4856328 | 0.0568 | 0.9414 | 302 | 5.23e-5 % | 1300 | 1.87e-4 % | 0.4461 | 0.9788 |
| swept tapered dihedral | wedge | 1836 | 0.7301 | 0.9234 | 0 | 0 | 0 | 0 | 0.0494 | 0.1317 |
| swept tapered dihedral | cut hexahedron | 18362 | 0.4502 | 0.8903 | 0 | 0 | 0 | 0 | 0.6767 | 0.9767 |
| swept tapered dihedral | cut wedge | 102 | 0.7866 | 0.9301 | 0 | 0 | 0 | 0 | 0.2439 | 0.6744 |
| long root | hexahedron | 5226662 | 0.0495 | 0.9398 | 281 | 3.13e-5 % | 1285 | 1.50e-4 % | 0.4640 | 0.9759 |
| long root | wedge | 1728 | 0.7350 | 0.9222 | 0 | 0 | 0 | 0 | 0.0433 | 0.1325 |
| long root | cut hexahedron | 23082 | 0.3514 | 0.8753 | 0 | 0 | 0 | 0 | 0.5500 | 0.9626 |
| long root | cut wedge | 96 | 0.7685 | 0.9201 | 0 | 0 | 0 | 0 | 0.2437 | 0.6594 |
| thin section | hexahedron | 4907876 | 0.0169 | 0.9382 | 392 | 3.15e-5 % | 1487 | 1.31e-4 % | 0.3640 | 0.9738 |
| thin section | wedge | 1632 | 0.7292 | 0.9205 | 0 | 0 | 0 | 0 | 0.0494 | 0.1336 |
| thin section | cut hexahedron | 21798 | 0.3197 | 0.8759 | 0 | 0 | 0 | 0 | 0.5209 | 0.9649 |
| thin section | cut wedge | 102 | 0.7847 | 0.9255 | 0 | 0 | 0 | 0 | 0.1838 | 0.6593 |
| example thin | hexahedron | 5667505 | 0.0551 | 0.9442 | 321 | 8.47e-5 % | 1399 | 3.16e-4 % | 0.4959 | 0.9834 |
| example thin | wedge | 1764 | 0.7336 | 0.9253 | 0 | 0 | 0 | 0 | 0.0437 | 0.1324 |
| example thin | cut hexahedron | 20867 | 0.4022 | 0.8956 | 0 | 0 | 0 | 0 | 0.5981 | 0.9740 |
| example thin | cut wedge | 98 | 0.7587 | 0.9185 | 0 | 0 | 0 | 0 | 0.2437 | 0.6694 |
| long root thin | hexahedron | 6061557 | 0.0487 | 0.9415 | 293 | 4.28e-5 % | 1315 | 1.52e-4 % | 0.4805 | 0.9766 |
| long root thin | wedge | 1764 | 0.7342 | 0.9233 | 0 | 0 | 0 | 0 | 0.0397 | 0.1306 |
| long root thin | cut hexahedron | 21746 | 0.3389 | 0.8736 | 0 | 0 | 0 | 0 | 0.5459 | 0.9663 |
| long root thin | cut wedge | 98 | 0.7691 | 0.9217 | 0 | 0 | 0 | 0 | 0.2437 | 0.6606 |
| example thinner | hexahedron | 6252874 | 0.0625 | 0.9450 | 289 | 7.93e-5 % | 1404 | 2.96e-4 % | 0.4740 | 0.9840 |
| example thinner | wedge | 1818 | 0.7315 | 0.9254 | 0 | 0 | 0 | 0 | 0.0411 | 0.1314 |
| example thinner | cut hexahedron | 22716 | 0.4230 | 0.8926 | 0 | 0 | 0 | 0 | 0.5499 | 0.9742 |
| example thinner | cut wedge | 101 | 0.7590 | 0.9210 | 0 | 0 | 0 | 0 | 0.2437 | 0.6789 |
| long root thinner | hexahedron | 6717933 | 0.0565 | 0.9424 | 310 | 4.01e-5 % | 1398 | 1.59e-4 % | 0.4758 | 0.9773 |
| long root thinner | wedge | 1818 | 0.7322 | 0.9232 | 0 | 0 | 0 | 0 | 0.0372 | 0.1297 |
| long root thinner | cut hexahedron | 25942 | 0.3507 | 0.8816 | 0 | 0 | 0 | 0 | 0.5458 | 0.9638 |
| long root thinner | cut wedge | 101 | 0.7694 | 0.9241 | 0 | 0 | 0 | 0 | 0.2437 | 0.6703 |
| tapered.foil 1.00 um | hexahedron | 8316057 | 0.0519 | 0.9446 | 423 | 4.70e-5 % | 1660 | 1.53e-4 % | 0.4729 | 0.9780 |
| tapered.foil 1.00 um | wedge | 1962 | 0.7287 | 0.9295 | 0 | 0 | 0 | 0 | 0.0327 | 0.1248 |
| tapered.foil 1.00 um | cut hexahedron | 26317 | 0.3460 | 0.8755 | 0 | 0 | 0 | 0 | 0.5449 | 0.9670 |
| tapered.foil 1.00 um | cut wedge | 109 | 0.7692 | 0.9297 | 0 | 0 | 0 | 0 | 0.2437 | 0.6947 |
| rounded tip wing | hexahedron | 4905811 | 0.0842 | 0.9391 | 310 | 3.17e-5 % | 1347 | 1.14e-4 % | 0.4214 | 0.9753 |
| rounded tip wing | wedge | 1836 | 0.7295 | 0.9228 | 0 | 0 | 0 | 0 | 0.0494 | 0.1342 |
| rounded tip wing | cut hexahedron | 21784 | 0.3373 | 0.8766 | 0 | 0 | 0 | 0 | 0.5346 | 0.9661 |
| rounded tip wing | cut wedge | 102 | 0.7868 | 0.9290 | 0 | 0 | 0 | 0 | 0.2240 | 0.6688 |
| FOIL1 | hexahedron | 5738026 | 0.0298 | 0.9400 | 1114 | 1.13e-4 % | 2343 | 2.85e-4 % | 0.4766 | 0.9780 |
| FOIL1 | wedge | 2198 | 0.6503 | 0.9376 | 0 | 0 | 0 | 0 | 0.0491 | 0.1401 |
| FOIL1 | cut hexahedron | 33682 | 0.3957 | 0.8703 | 0 | 0 | 0 | 0 | 0.6375 | 0.9754 |
| FOIL1 | cut wedge | 157 | 0.7917 | 0.9587 | 0 | 0 | 0 | 0 | 0.2166 | 0.6775 |
| FOILR37 | hexahedron | 5741267 | 0.0205 | 0.9414 | 1092 | 2.11e-4 % | 2324 | 5.34e-4 % | 0.4084 | 0.9743 |
| FOILR37 | wedge | 2170 | 0.6507 | 0.9360 | 0 | 0 | 0 | 0 | 0.0374 | 0.1252 |
| FOILR37 | cut hexahedron | 30282 | 0.3592 | 0.8794 | 0 | 0 | 0 | 0 | 0.5250 | 0.9643 |
| FOILR37 | cut wedge | 155 | 0.7906 | 0.9576 | 0 | 0 | 0 | 0 | 0.2214 | 0.6760 |
| FOILR37-115 | hexahedron | 7550255 | 0.0181 | 0.9432 | 1696 | 2.29e-4 % | 3666 | 5.66e-4 % | 0.4099 | 0.9758 |
| FOILR37-115 | wedge | 2464 | 0.6536 | 0.9408 | 0 | 0 | 0 | 0 | 0.0374 | 0.1190 |
| FOILR37-115 | cut hexahedron | 34340 | 0.3651 | 0.8730 | 0 | 0 | 0 | 0 | 0.5414 | 0.9664 |
| FOILR37-115 | cut wedge | 176 | 0.7906 | 0.9626 | 0 | 0 | 0 | 0 | 0.2218 | 0.7114 |
| example 1.00 um | hexahedron | 7661519 | 0.0555 | 0.9473 | 318 | 7.00e-5 % | 1606 | 3.05e-4 % | 0.4787 | 0.9846 |
| example 1.00 um | wedge | 1944 | 0.7279 | 0.9308 | 0 | 0 | 0 | 0 | 0.0364 | 0.1269 |
| example 1.00 um | cut hexahedron | 24051 | 0.4124 | 0.8939 | 0 | 0 | 0 | 0 | 0.5608 | 0.9750 |
| example 1.00 um | cut wedge | 108 | 0.7587 | 0.9261 | 0 | 0 | 0 | 0 | 0.2437 | 0.6999 |
| example study options | hexahedron | 5184580 | 0.0718 | 0.9459 | 416 | 1.76e-5 % | 1419 | 1.02e-4 % | 0.4661 | 0.9878 |
| example study options | wedge | 1782 | 0.7381 | 0.9308 | 0 | 0 | 0 | 0 | 0.0475 | 0.1337 |
| example study options | cut hexahedron | 22369 | 0.5108 | 0.9042 | 0 | 0 | 0 | 0 | 0.5481 | 0.9839 |
| example study options | cut wedge | 99 | 0.7631 | 0.9192 | 0 | 0 | 0 | 0 | 0.2437 | 0.6824 |
| FOILR37 refined 1.15 | hexahedron | 8665470 | 0.0027 | 0.9501 | 1385 | 2.48e-4 % | 3009 | 6.08e-4 % | 0.4183 | 0.9748 |
| FOILR37 refined 1.15 | wedge | 2688 | 0.6899 | 0.9390 | 0 | 0 | 0 | 0 | 0.0321 | 0.1065 |
| FOILR37 refined 1.15 | cut hexahedron | 41160 | 0.4714 | 0.8995 | 0 | 0 | 0 | 0 | 0.6285 | 0.9678 |
| FOILR37 refined 1.15 | cut wedge | 168 | 0.8108 | 0.9590 | 0 | 0 | 0 | 0 | 0.2206 | 0.6599 |
| FOILR37 thin | hexahedron | 6699539 | 0.0203 | 0.9425 | 1332 | 2.20e-4 % | 2855 | 5.48e-4 % | 0.4094 | 0.9750 |
| FOILR37 thin | wedge | 2282 | 0.6539 | 0.9385 | 0 | 0 | 0 | 0 | 0.0374 | 0.1218 |
| FOILR37 thin | cut hexahedron | 32056 | 0.3531 | 0.8766 | 0 | 0 | 0 | 0 | 0.5419 | 0.9673 |
| FOILR37 thin | cut wedge | 163 | 0.7907 | 0.9597 | 0 | 0 | 0 | 0 | 0.2214 | 0.6882 |

**Where the cells at or under 0.30 are** (all 19 rows of meshes; the counts are the lowest and the highest over the meshes).
The corner bin is the generator box (`TipCornerExtentChords` by `TipCornerSpanMeters`). The last row is every cell over 0.1 m outside the wing
box; the tip morph runs 0.5 m, so it mixes the outer cap, the far wake and the outer stream.

| place | meshes that have them | cells ≤ 0.30 | cells < 0.15 | smallest D | on |
|---|---|---|---|---|---|
| tip leading-edge corner, past the tip | 19 | 60 to 220 | 60 to 110 | 0.0027 | FOILR37 refined 1.15 |
| tip core, front tenth of the chord | 19 | 70 to 166 | 30 to 93 | 0.0029 | FOILR37 refined 1.15 |
| tip core, aft tenth of the chord | 14 | 538 to 1,256 | 0 to 288 | 0.0859 | example refined 1.3225 |
| over 0.1 m from the wing | 19 | 351 to 3,402 | 68 to 1,523 | 0.0203 | FOILR37 refined 1.15 |

Within 0.1 m of the wing box none is on the span, in the wake, or on the wing leading or trailing edge. One cell opened by hand (example, tip
corner, D 0.056) has sides of 36 and 606 um; the script does not print these.

**The published runs.** These runs are matched to the meshes above by wing, first cell and cell count (Inferred).

| mesh | runs |
|---|---|
| example (1.40 um) | 8378bf14, 3e03fdde, 5de4c923, e79d04ea, afe30d36, e272b6f4, 124e7361, cf4c9761, babe565d, 0f74dbe2, FR-086 r = 1 |
| example thin (1.25 um) | 8c31ebd5, f1014ab6, ee4eb867, f81c67d8, def899b6 |
| example thinner (1.15 um) | 8444f0fa, 4d4a65af, 6f6807bb, 2b3c7bdd, cd20ebcd, 1d1d3b26, f3458a45, 9a0358d7 |
| example refined 1.15 and 1.3225 | FR-086 |
| tapered.foil 1.40, 1.25, 1.15 um: every number equals long root, long root thin, long root thinner | 44bd2d67; 5da10f9f; fbf7c494, a7310bbc, 37ff8c50, ab31d481, 8e0fabd6, 8405f019 |
| tapered.foil 1.00 um | 74c28e9a |

The match of run to mesh is by wing, first cell and cell count, from the proof notes; the runs' own polyMesh files were not opened.

**Cannot be made again**, so not measured: 29e6393f, 4a45403d, 47d0be24, 78ea94dc, d31dd9d8, f65e6d70, be3f381f (older generator
revisions, other cell counts) and 804cfd8e, 20faa3ff, 37750b66, 2c242f1a (revision 3; the same cell counts as today, but revision 4 thinned
the tip corner). 233f46f9 and 76b94d00 did not finish as results, and their meshes were not looked up.

**The mesh survey's pass counts** stand in the test (`SurveyPasses`, `tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs`), not here. The
limits column at 1.25 and 1.15 um is counted from the survey log of 2026-12-30; its assertion has not run green. The reader of record observed the
actual counts equal to the table at all three first cells on 2026-12-30; that is an observation, not a run of the assertion.

**What this does not say.** Whether these cells harm a result: not measured on these meshes; no run without them exists to compare (section 4). Which formula the gate means, whether bulk is a mean or a share, and how many cells are "a few" are the Owner's to decide. No limit
and no node was changed.

## 4. The cells under 0.15 by OpenFOAM's measures (MS r2b, Ruling 409 D3 and Ruling 410 D4)

`bash docs/proof/structured-determinant/cells.sh <folder>` makes the 19 meshes of section 3 again, writes them as polyMeshes, and lets `checkMesh`
(OpenFOAM v2512, `-allGeometry -writeFields -writeAllSurfaceFields`) write its own fields. `cells.py` reads the fields at the low cells. No
solve. Run on 2026-12-30, ARM64, generator revision 5, about 25 minutes. Every figure in the tables is Verified (read from that run) unless it is
marked Inferred.

**Count and share of the low cells.** The quantity is the 3x3x3 determinant of ICEM, Verified by algebra; that the guideline means this
quantity, Inferred. A cut wedge is taken on its own map. No limit is set, and no mean is a criterion.

| mesh | cells | under 0.30 | by cells | by volume | under 0.15 | by cells | by volume |
|---|---|---|---|---|---|---|---|
| example | 4826688 | 1173 | 2.43e-2 % | 5.85e-4 % | 267 | 5.53e-3 % | 1.40e-4 % |
| example refined 1.15 | 7545598 | 1619 | 2.15e-2 % | 3.16e-4 % | 402 | 5.33e-3 % | 8.80e-5 % |
| example refined 1.3225 | 11586863 | 2026 | 1.75e-2 % | 1.71e-4 % | 538 | 4.64e-3 % | 2.57e-5 % |
| swept tapered dihedral | 4876628 | 1300 | 2.67e-2 % | 1.87e-4 % | 302 | 6.19e-3 % | 5.23e-5 % |
| long root | 5251568 | 1285 | 2.45e-2 % | 1.50e-4 % | 281 | 5.35e-3 % | 3.13e-5 % |
| thin section | 4931408 | 1487 | 3.02e-2 % | 1.31e-4 % | 392 | 7.95e-3 % | 3.15e-5 % |
| example thin | 5690234 | 1399 | 2.46e-2 % | 3.16e-4 % | 321 | 5.64e-3 % | 8.47e-5 % |
| long root thin | 6085165 | 1315 | 2.16e-2 % | 1.52e-4 % | 293 | 4.81e-3 % | 4.28e-5 % |
| example thinner | 6277509 | 1404 | 2.24e-2 % | 2.96e-4 % | 289 | 4.60e-3 % | 7.93e-5 % |
| long root thinner | 6745794 | 1398 | 2.07e-2 % | 1.59e-4 % | 310 | 4.60e-3 % | 4.01e-5 % |
| tapered.foil 1.00 um | 8344445 | 1660 | 1.99e-2 % | 1.53e-4 % | 423 | 5.07e-3 % | 4.70e-5 % |
| rounded tip wing | 4929533 | 1347 | 2.73e-2 % | 1.14e-4 % | 310 | 6.29e-3 % | 3.17e-5 % |
| FOIL1 | 5774063 | 2343 | 4.06e-2 % | 2.85e-4 % | 1114 | 1.93e-2 % | 1.13e-4 % |
| FOILR37 | 5773874 | 2324 | 4.03e-2 % | 5.34e-4 % | 1092 | 1.89e-2 % | 2.11e-4 % |
| FOILR37-115 | 7587235 | 3666 | 4.83e-2 % | 5.66e-4 % | 1696 | 2.24e-2 % | 2.29e-4 % |
| example 1.00 um | 7687622 | 1606 | 2.09e-2 % | 3.05e-4 % | 318 | 4.14e-3 % | 7.00e-5 % |
| example study options | 5208830 | 1419 | 2.72e-2 % | 1.02e-4 % | 416 | 7.99e-3 % | 1.76e-5 % |
| FOILR37 refined 1.15 | 8709486 | 3009 | 3.45e-2 % | 6.08e-4 % | 1385 | 1.59e-2 % | 2.48e-4 % |
| FOILR37 thin | 6734040 | 2855 | 4.24e-2 % | 5.48e-4 % | 1332 | 1.98e-2 % | 2.20e-4 % |

The table of section 3 counts D ≤ 0.30, this one D < 0.30; the counts are the same.

**OpenFOAM's measures at the cells under 0.15.** Each pair is the median and the worst over those cells; "mesh" is the worst of the whole mesh.
Non-orthogonality and skewness are the largest over a cell's faces, the face weight is the smallest over its internal faces, as min(w, 1 - w).
The worst of every mesh equals the one in the log of `checkMesh` (`cells.py` stops where they differ).

| mesh | cells | with a face on the wing | non-orthogonality (deg) | mesh | skewness | mesh | face weight | mesh |
|---|---|---|---|---|---|---|---|---|
| example | 267 | 4 | 26.8, 61.1 | 64.9 | 0.549, 3.44 | 3.44 | 0.25, 0.226 | 0.0645 |
| example refined 1.15 | 402 | 8 | 32, 63.2 | 64.5 | 0.313, 3.54 | 3.54 | 0.262, 0.228 | 0.0606 |
| example refined 1.3225 | 538 | 12 | 34.1, 65.5 | 65.5 | 0.275, 3.43 | 3.43 | 0.23, 0.21 | 0.0557 |
| swept tapered dihedral | 302 | 4 | 33.3, 62.6 | 64.5 | 0.695, 3.34 | 3.34 | 0.285, 0.218 | 0.0645 |
| long root | 281 | 4 | 27.2, 64.8 | 64.8 | 0.555, 3.68 | 3.68 | 0.252, 0.226 | 0.0647 |
| thin section | 392 | 8 | 42.9, 68.2 | 69.9 | 0.314, 3.66 | 3.66 | 0.316, 0.225 | 0.0776 |
| example thin | 321 | 6 | 29.7, 64.8 | 66.3 | 0.547, 3.65 | 3.65 | 0.244, 0.22 | 0.0569 |
| long root thin | 293 | 4 | 27.5, 66.7 | 66.7 | 2.04, 3.89 | 3.89 | 0.389, 0.227 | 0.0592 |
| example thinner | 289 | 4 | 36.4, 65.8 | 69 | 1.06, 3.66 | 3.66 | 0.261, 0.216 | 0.0531 |
| long root thinner | 310 | 2 | 32.1, 67.6 | 67.6 | 2.18, 3.9 | 3.9 | 0.449, 0.222 | 0.0553 |
| tapered.foil 1.00 um | 423 | 2 | 28, 69.9 | 69.9 | 3.29, 3.92 | 3.92 | 0.448, 0.224 | 0.0554 |
| rounded tip wing | 310 | 8 | 33.3, 63.6 | 66.7 | 0.707, 3.34 | 3.34 | 0.24, 0.207 | 0.0706 |
| FOIL1 | 1114 | 2 | 15.8, 67.7 | 67.7 | 2.58, 3.63 | 3.63 | 0.414, 0.256 | 0.0581 |
| FOILR37 | 1092 | 2 | 15.7, 66.2 | 66.4 | 2.61, 3.65 | 3.65 | 0.414, 0.23 | 0.0581 |
| FOILR37-115 | 1696 | 2 | 15.5, 69 | 69 | 2.69, 3.86 | 3.86 | 0.418, 0.228 | 0.0581 |
| example 1.00 um | 318 | 4 | 38, 68.3 | 68.3 | 1.35, 3.67 | 3.67 | 0.34, 0.219 | 0.0533 |
| example study options | 416 | 12 | 33.5, 62 | 65.2 | 0.276, 3.44 | 3.44 | 0.232, 0.216 | 0.0506 |
| FOILR37 refined 1.15 | 1385 | 2 | 15.1, 67.1 | 67.1 | 2.73, 3.96 | 3.96 | 0.409, 0.261 | 0.0581 |
| FOILR37 thin | 1332 | 2 | 15.4, 67.8 | 67.8 | 2.81, 3.85 | 3.85 | 0.417, 0.229 | 0.0581 |

| mesh | place | cells | with a face on the wing | non-orthogonality | skewness | face weight |
|---|---|---|---|---|---|---|
| all 19 | over 0.1 m from the wing | 7599 | 0 | 15.7, 69.9 | 3.04, 3.96 | 0.42, 0.343 |
| all 19 | tip leading-edge corner, past the tip | 1378 | 38 | 23.8, 34.4 | 0.515, 0.712 | 0.252, 0.223 |
| all 19 | tip core, front tenth of the chord | 1364 | 0 | 27.7, 69 | 0.552, 3.44 | 0.273, 0.207 |
| all 19 | tip core, aft tenth of the chord | 1140 | 54 | 31.7, 51 | 0.258, 0.278 | 0.231, 0.223 |
| example refined 1.3225 | tip core, aft tenth of the chord | 288 | 10 | 34.8, 41.2 | 0.263, 0.278 | 0.231, 0.225 |
| example refined 1.3225 | tip core, front tenth of the chord | 92 | 0 | 23.2, 65.5 | 0.453, 3.04 | 0.223, 0.21 |
| example refined 1.3225 | tip leading-edge corner, past the tip | 80 | 2 | 22, 22.5 | 0.463, 0.464 | 0.225, 0.223 |
| example refined 1.3225 | over 0.1 m from the wing | 78 | 0 | 59.8, 65.5 | 3.42, 3.43 | 0.439, 0.397 |

- **No low cell is over a report threshold of `checkMesh`**, on any mesh: 70 degrees and skewness 4 (`primitiveMeshCheck.C:41-42`), face weight
  0.05 (`checkGeometry.C:957`; all three in the installed v2512, opened 2026-12-30).
- **Three meshes are close to a threshold, and a cell near the threshold is a low cell in two of them.** Non-orthogonality 69.9 of 70: tapered.foil
  1.00 um (a low cell) and thin section (not a low cell; its worst low cell has 68.2). Skewness 3.96 of 4: FOILR37 refined 1.15 (a low cell).
- **In every mesh the most skewed cell of all is a low cell**, over 0.1 m from the wing. In 10 of the 19 the least orthogonal cell is a low cell
  too, there or in the core past the tip.
- 2 to 12 low cells a mesh have a face on the wing. Many more are close to it: the next table.
- OpenFOAM's cell field `faceWeight` was not used. By its source it takes the owner's side of each weight and then the largest with the
  boundary's 1, so a cell on a wall reads 1. The face field was read at the cell's faces instead.
- `checkMesh` ends with "Failed 2 mesh checks" on all of them: its own cell determinant, which falls with the aspect ratio (section 1), and
  concave cells. No other check failed.

**How far from the wing are the low cells?** The distance is the shortest one from the cell's centre to the wing's faces (`cells.py`, lines `WALL`). In
each group: cells, worst non-orthogonality (deg), worst skewness. The last column counts the low cells over 50 degrees and over skewness 1, and gives
the nearest of them. 50 and 1 are marks for reading this table, not thresholds of OpenFOAM or of the gate.

| fine mesh of FR-086 (example refined 1.3225) | cells | on the wing | within 0.2 mm | within 1 mm | within 10 mm | distance (mm) | over 50 deg, over 1, nearest (mm) |
|---|---|---|---|---|---|---|---|
| tip core, aft tenth of the chord | 288 | 10 | 288: 41.2, 0.278 | 288: 41.2, 0.278 | 288: 41.2, 0.278 | 0.00106 to 0.17 | 0, 0 |
| tip leading-edge corner, past the tip | 80 | 2 | 66: 22.4, 0.464 | 80: 22.5, 0.464 | 80: 22.5, 0.464 | 0.00079 to 0.48 | 0, 0 |
| tip core, front tenth of the chord | 92 | 0 | 0 | 12: 23.8, 0.454 | 50: 23.8, 0.454 | 0.54 to 91 | 23, 36, 14.7 |
| over 0.1 m from the wing | 78 | 0 | 0 | 0 | 0 | 101 to 2,662 | 78, 78, 101 |
| **all** | **538** | **12** | **354: 41.2, 0.464** | **380: 41.2, 0.464** | **418: 41.2, 0.464** | 0.00079 to 2,662 | 101, 114, 14.7 |

- **On the fine mesh of FR-086, 380 of the 538 cells below 0.15 (71 %) are within 1 mm of the wing.** Twelve have a face on the wing.
  For those 380 cells the worst non-orthogonality is 41.2 degrees and the worst skewness is 0.464. Both values are below the respective
  reporting thresholds of 70 degrees and 4. The mesh still fails the determinant and concave-cell checks. The effect on drag remains unmeasured.
- **Every low cell on that mesh above either study marker (50 degrees or skewness 1) lies more than 10 mm from the wall.**
  The nearest lies 14.7 mm away. The markers describe this comparison only.
- The CFD lens found the same counts and extremes with a script of its own.
- **The 10 mm of the second point does not hold on every mesh.** On thin section a low cell of 51 degrees is 1.4 um from the wing. On the five meshes of FOIL1
  and FOILR37 the nearest poor low cell is 5.6 to 9.7 mm away. On the other 13 it is 13.6 mm or more.
- Within 1 mm, over all 19 meshes: 70 to 380 low cells, 6 to 71 % of a mesh's low cells; worst non-orthogonality 51 degrees, worst skewness 0.712.

**Does the mesher still make the fine mesh of FR-086?** Yes, bit for bit, on this machine. `bash docs/proof/structured-determinant/nodes.sh <folder>` checks 7b8f4d62 out, and both builds
write the fine level's case (7 m/s, 3 degrees, salt water at 15 C, `--refine 1.3225`, its bands and iteration limit) and that case's mesh.

| | 7b8f4d62 | today (generator as on `main` at 7096bd77) |
|---|---|---|
| mesh revision, emitter revision | 4, 3 | 5, 3 |
| points, faces, cells | 11756252, 34929583, 11586863 | the same |
| nodes, faces, owners, neighbours, patches | | every one the same, bit for bit; 0 differ |
| case text (all files) | | the same |

The other mesh was made today, by a build of 7b8f4d62 on this machine. **That the stored run 72db79ae solved on this same mesh is Inferred**: its polyMesh
was not found on this machine, so it was not opened. Its cell count, worst non-orthogonality (65.5) and worst skewness (3.43) in FR-086's note are those of this mesh. By Ruling
410 D4 the band of FR-086 applies as measured, and the stored run would be the base of one solve. That band, 3.2 % at order 2 and 6.8 % at order 1,
is not a bound of known coverage, and under the run's own creep estimate Cd is not quantified ([FR-086](../fr086-grid-study/README.md)).

**Can one solve tell harm from no harm? No, not at the thresholds of the ruling (3.2 and 6.8 % of Cd).** `box.py <folder of nodes.sh> <folder of cells.sh>` gives
the numbers for the fine mesh.

- **Most low cells are out of reach.** Nodes may move only inside the tip-corner box (0.06 chords round the corner, 0.5 mm either side of the
  tip). 80 of the 538 cells under 0.15 are in it, and 80 of the 2,026 under 0.30. The other 458 stay as they are in the moved mesh, and with
  them the most skewed cells.
- **The wing's faces in the box cannot carry such a change.** They are 1,248 of 68,659 faces and 0.039 % of the wing's area. To change Cd by
  3.2 % through them alone, the pressure coefficient would have to change by 6.6 on all that faces along the drag, or the shear coefficient
  by 0.52 on all of the area. In this flow both are of order 1 and 0.01 (Inferred: no stored field was read). A pressure coefficient change of 1 over
  the whole box is 0.48 % of Cd, against the band of 3.2 % (its caveat is above). That is an estimate of what one solve could show, not of the harm.
- **What is left is an effect at a distance**, through the tip vortex. It would have to be there at every level: from the medium to the fine level
  the low cells went from 402 to 538 and the smallest D from 0.0046 to 0.0287, and Cd changed by 0.35 % with every cell of the mesh changed. A constant
  error of all three levels is not excluded by that (Inferred).
- So "under 3.2 %" is the expected result whether these cells do harm or not (Inferred), and by the ruling's own words that result is not proof
  of no harm. A solve of about 7 hours would answer only "do the 80 cells do gross harm".

By Ruling 409 D3 (condition One, last sentence) that means no solve. The CFD lens read this section and agreed, and the round ended there.
**No solve was made, so the harm of the low cells to the drag is not measured.**
