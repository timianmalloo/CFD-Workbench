---
id: proof-closing-tip-mesh-volume
title: "A mesher for wings with a closing tip: the volume, the wake and the result of the spike"
type: proof-pack
status: active
owner: "@ms-r4"
phase: Eight waves rev3, MS r4 (Ruling 436, D1 b), steps 4 to 6
tags: [3d-wing, mesh-gate, structured-mesh, wing-tip, wake, spike, openfoam]
links:
  - { to: proof-closing-tip-mesh-plan, rel: depends-on }
  - { to: proof-closing-tip-mesh-surface-and-layers, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  The drawn wing with its closing tip, and two gull wings on the same outline, have a whole mesh of hexahedra at both first cells. It passes what the
  mesh gate reads from checkMesh. Ordinary wings with a cut tip fail. The one solve made since is in first-solve/README.md.
---

# The volume, the wake and the result of the spike

> **The numbers that hold now are in section 13** (step 6: edges rounded by 0.04 mm, sizes mended). Sections 1 to 12 and `results-volume.txt` are of commit `3bbbf15e0`, with
> 0.03 mm at the trailing edge only.

**Result: the spike survives its kill rule for wings whose tip closes.** Largest angle 50 to 62 degrees against 65, distance to the drawn wing 0.03 mm against
0.30, no inverted cell, at 1.40 and 1.15 um. **It does not replace the present mesher:** all four ordinary cut-tip wings that were tried fail. Full outputs:
`results-volume.txt`.

## 1. The four wings

| Wing | First cell | Cells | Largest angle | Aspect ratio | Least weight | Bad face tets | Verdict |
|---|---|---|---|---|---|---|---|
| Limit | | | 65 | 1000 | 0.05 | 0 | |
| `sheared-ellipse-C3` (the drawn one) | 1.40 | 6.55 M | 50.1 | 898 | 0.147 | 0 | pass |
| | 1.15 | 7.80 M | 53.5 | 851 | 0.148 | 0 | pass |
| the same, gull 5 (`crest-5`) | 1.40 | 6.55 M | 61.1 | 695 | 0.147 | 0 | pass |
| | 1.15 | 7.80 M | 61.6 | 686 | 0.147 | 0 | pass |
| the same, gull 3 (`crest-3`) | 1.40 | 6.55 M | 57.1 | 698 | 0.147 | 0 | pass |
| | 1.15 | 7.80 M | 57.7 | 712 | 0.147 | 0 | pass |
| `SweptInflectedSurf-today` (cut tip) | 1.40 | 7.37 M | 57.7 | 748 | 0.184 | **79** | **fail** |
| | 1.15 | 8.72 M | 59.8 | 752 | 0.184 | **134** | **fail** |

At least 96.4 % of the wall faces have 20 layers, and none has under 11.

**Worst angle by block and join** (drawn wing, 1.15 um): S 50, T 54, B 48, V 48; B-S 21, B-V 34, S-T 18, T-V 36. The largest size ratio across a join is 5.8
(T-V, 1.3 m above the wing), and 2.7 near the wing.

## 2. OpenFOAM's `checkMesh` (v2512, `-allGeometry -allTopology`)

Four meshes: the drawn wing at 1.40 um with the wake at 10 degrees and at 1.15 um with 6, gull 5 at 1.15 um with 6, and the cut-tip wing.

- **The first three fail one check only,** the count of cells with a determinant under 0.001 (1.6 to 2.0 million). The gate reports that count and does not
  fail on it. The first mesh, checked without the extra options, read "Mesh OK".
- **Angle, aspect ratio and weight agree with this program.** Skewness reads 1.9 to 2.0 there and 1.1 here, because mine leaves out the boundary faces.
- **It found what I had not measured:** one bad face tet in an earlier mesh at 1.15 um. The check is now in this program.
- On the cut-tip wing it counts 77 bad face tets and this program 79.

The gate's own structured determinant (0.15 local, 0.30 in bulk) is computed by nothing yet, here as in the product. Least corner value here: 0.57 on the drawn wing.

## 3. The wake

- **Every angle tried passes: -2, 0, 6 and 10 degrees,** at both heights on the drawn wing, and -2, 0 and 10 on gull 5 at 1.15 um (62.5 at the most).
- **One mesh for each angle is simplest,** and it is what the product does. The angle is the last displacement, behind the wing only: wall, layers, counts and
  numbering stay the same, so two angles compare cell by cell.
- **Off its angle, a mesh is good for about 2 degrees.** Height of the cells that the wake meets, in mm (drawn wing, 1.40 um, straight wake):

| Behind the wing | on the angle | 2 degrees off | 3 degrees off | 5 degrees off |
|---|---|---|---|---|
| 1 chord | 1.1 | 1.1 | 1.1 | 1.1 |
| 3 chords | 1.5 | 1.0 | 1.9 | 3.7 |
| 10 chords | 2.9 | 4.4 | 7.6 | 13.2 |

- The cells grow by 1.18 along the wake and are about 150 mm long 8 chords behind. There is no vortex corridor.

## 4. Which settings follow the geometry

| Setting | Before | Now |
|---|---|---|
| Corners of the core patch | set by eye on one wing | found by search: the widest of the three angles at each is made small |
| Cells round the tip | 50 or 56 | from the outline: 0.2 mm at the ends of the flat face, growing to 0.3 |
| Lines that front the wake slab | a fixed count from the rim | where the wall has turned 50 degrees, all the way round |
| Starting directions of the outer blocks | each cut its own | eased along the rim |
| Edge radius, stack, growth, lean, far field | fixed | fixed; no wing here asked for another value |

**Why the cut tip fails.** Where the flat face begins to curve, the grid crosses that border at a slant. A wall quad then bends by 1 to 4 um, while the centre of
the first cell is 1.2 um away. Shorter cells round the tip lowered the count (79 to 24) and then broke the angle. Holding a grid line on the border moved the
faults to the front end of the face. A cure needs the border as a grid line from end to end, so a change of the surface blocks at the tip face.
The drawn wing has the same weakness in small: it failed on 6 faces with cells of 0.4 mm round the tip and passed from 0.3 to 0.2.

## 5. The trailing edge's radius

| Radius | Largest angle, 1.40 / 1.15 um | Aspect ratio, 1.40 / 1.15 um |
|---|---|---|
| 0.02 mm | 52.9 / 58.5 | **1045** / 962 |
| 0.03 mm | 50.1 / 53.5 | 898 / 851 |
| 0.04 mm | 49.2 / 54.4 | 833 / 802 |

The angle no longer depends on it. 0.02 fails the aspect ratio at 1.40 um only. **A paired solve at two radii is possible with 0.03 and 0.04**, or at 1.15 um with all three.

## 6. Against the kill rule

| Rule | Drawn wing |
|---|---|
| Any gate failure at either height | none among those a mesh can show; y+ needs a solve, and the structured determinant is not computed |
| Inverted cell, split layer, open join | none |
| Angle over 65 | 53.5 at the most |
| Distance over 0.30 mm | 0.029 |
| The two wings of the present mesher's pole failure | **fail**, section 12 |
| The present mesher's own meshes unchanged | its code is untouched; its pins were not run |

## 7. What a first solve would need (not done)

1. **A ruling on the named rule** "trailing edge rounded by 0.03 mm in the mesh", with the radius and the measured distance in the run record.
2. **The reference shape:** done, see section 10.
3. **Reading the mesh:** done, see section 9.
4. **y+ at the edges of the tip face.** The present mesher thins the first cell at the tip because y+ passed 2 there. This one keeps one height everywhere,
   and the lower edge has a radius of 0.004 to 0.008 mm. Expect y+ over the limit there; Inferred.
5. **The operating point's angle** passed to the mesh, and a decision on trim angles between two solves.
6. **A control:** one wing that both meshers can mesh, solved on both. Until the cut tip passes, no such wing is known.
7. **Then:** three grids for the discretisation error, and the pair of radii. A solve of 6.5 M cells was not timed.
8. **The wake's length step** and a corridor for the vortex, before any claim about the tip vortex or induced drag at the tip.

## 8. Run it

`bash docs/proof/closing-tip-mesh/checkmesh.sh <out folder> <wing.foil> [--cell 1.15] [--angle 6]` writes the mesh and checks it in WSL (about 90 s). The mesher alone
with `--volume` takes about 24 s. Pictures: `volume-wake.svg`, `volume-wake-near.svg` (cut at mid span), `T-mid.svg` (the block above the wing, over the tip).

## 9. The mesh as files

Proved on gull 5 at 1.40 um with the wake at 6 degrees: 6,549,476 cells, 6,677,376 points.

- **OpenFOAM (`--write <case folder>`).** The product's own writer, `StructuredWingMesh.Write`, makes the five files from this mesh, so the text form, the order
  of the faces and the patches `wing` (wall), `symmetry` (symmetryPlane) and `farfield` (patch) are the product's. `checkMesh` reads it: largest angle 61.7,
  aspect ratio 695, and only the small-determinant count fails.
- **SU2 (`--su2 <file>`).** Type 12 hexahedra with the same cell order and point numbers, and the markers `wing`, `symmetry` and `farfield`.
- **Read back by `docs/proof/su2-wing-mesh/wing.py`** of branch `8w/su2-r1-section-mesh`, through `readers.py`, which cuts its loops into steps under a minute and changes
  no check. Census: 6,549,476 hexahedra, no other cell, **hanging sides 0**. The SU2 file: every element has the orientation SU2 asks for, a positive volume and the
  faces of its polyMesh cell. Every coordinate and marker is equal. The volume agrees to 7e-15 and the wing area exactly.
- **Seen red:** with two nodes of one hexahedron exchanged, the read-back refuses the file.

SU2 itself has not opened the file.

## 10. The STL of the drawn tip

`--stl <file>` writes the product's own half-wing STL (`StlExport`, Print tolerance). A `tip open` source gives the drawn flat tip, so a case needs no other file.
Distances both ways, by this program's measure:

| Wing, first cell | Largest distance, mesh to STL | Where | Area | Bounding box |
|---|---|---|---|---|
| Drawn, 1.40 um | 0.029 mm | trailing edge, 4.7 mm inboard | +0.017 % | 0.0001 mm |
| Drawn, 1.15 um | 0.029 mm | trailing edge, 4.7 mm inboard | +0.018 % | 0.0001 mm |
| Gull 5, 1.40 um | 0.035 mm | trailing edge, near the root | +0.017 % | 0.0011 mm |

The gate allows 1 % of area and 0.3 mm of box. In the outer 3 mm of the tip the distance is 0.028 mm.

**The exporter misses its own tolerance on these wings.** It asks for 0.02 mm, ends at its finest step (321 by 801, one million triangles, 51 MB) and
reports 0.41 mm. Measured to the nearest point, the STL lies within 0.013 mm of the drawing. The likely reason, Inferred: the exporter compares points of equal span and
chord fraction, and these run apart where the outline turns along the tip.

## 11. Against today's mesher

`--compare <file.svg>` draws the tip as both mesh it, at one scale, with the drawn outline over both. On gull 5 at 1.40 um, over the outer 40 mm, this mesher is
0.028 mm off the drawing at the most and the present one 8.81 mm (it cuts the tip square). The picture is not in the repository.

## 12. The wings of the present mesher's pole failure

The ends of that failure are 71.20 degrees (Bell) and 70.69 (Tapered and Elliptical alike), so three wings were run, as they come, with no setting changed:

| Wing (tip chord, corner radius) | Present mesher | This mesher, 1.40 / 1.15 um |
|---|---|---|
| Bell (25.3 mm, 2.0 mm) | refused at 71.20 | **fails:** 3,761 / 4,189 inverted cells |
| Tapered (27.0 mm, 2.1 mm) | refused at 70.69 | **fails:** 5,266 / 5,647 inverted cells, and folded quads on the wall |
| Elliptical (22.0 mm, sharp) | refused at 70.69 | **fails:** 8,156 / 8,562 inverted cells, and folded quads on the wall |

The faults lie round the front corner of the tip and above it. These tips turn a nearly right angle within 2 mm or at a point, where the drawn wing turns over 17 mm. The mesher is
for tips that close; a cut tip needs its own surface blocks (section 4).

## 13. Step 6: after the CFD lens

Full outputs: `results-step6.txt`.

### 13.1 The edges, and where the mesh stands now

**One rule, one radius:** "edges rounded by 0.04 mm in the mesh (trailing edge and tip face); influence not measured". At the trailing edge thickness is added, as before. At the flat tip
face a disc of the radius is laid into the corner, so material is cut there, at the most 0.017 mm deep.

| Wing | First cell | Cells | Largest angle (65) | Aspect ratio (1000) | Least weight (0.05) | From the drawing, mm (0.3) | Largest size step on the wall | On the wake's path |
|---|---|---|---|---|---|---|---|---|
| Drawn | 1.40 | 6.69 M | 52.8 | 887 | 0.147 | 0.0386 | 1.96 | 1.90 |
| Drawn | 1.15 | 7.97 M | 52.9 | 844 | 0.148 | 0.0384 | 1.93 | 1.92 |
| Gull 5 | 1.40 | 6.69 M | 61.1 | 695 | 0.147 | 0.0415 | 1.98 | 1.94 |
| Gull 5 | 1.15 | 7.97 M | 61.6 | 686 | 0.147 | 0.0401 | 1.95 | 1.94 |
| Gull 3 | 1.40 | 6.69 M | 57.2 | 706 | 0.147 | 0.0400 | 1.96 | 1.91 |
| Gull 3 | 1.15 | 7.97 M | 57.7 | 720 | 0.147 | 0.0392 | 1.93 | 1.92 |

No inverted cell, no bad face tet, and every wall face has at least 13 layers. Wakes at -2 and 10 degrees pass on the drawn wing at both heights, and 10 on gull 5.

- **The lower edge of the tip face had 0.004 to 0.008 mm; it has 0.040 now** from x 102.8 to 106.3 mm. Just before that stretch the drawn edge itself turns in 0.027 mm.
  At the aft end of the face, where it runs out into the trailing corner, the radius falls to **0.021 mm**, the least of the whole wall. y+ there still wants a look.
- **A fault of my own was mended on the way.** The first arcs met the wall with a sideways jog of 0.002 mm, because the wing's twist was left out. It bent the wall's quads and caused
  bad face tets.

### 13.2 What the lens asked to see

| Question | Answer |
|---|---|
| Where did the size ratio of 2.7 stand? | Between B and V, 3 mm off the wall beside the tip: outside the layers and off the wake. It is 3.0 there now, ahead of the leading edge |
| Was any other over 2 where it matters? | Yes: 4.1 inside the wall layers and in the block above them, at the front corner of the core patch, 4 to 5 mm inboard. **Mended: 2.0** |
| On the wake's path? | 1.90 at the most, beside the trailing corner of the tip |
| Cells with a small determinant | Present mesher on the example: **2,259,114 of 4,826,688 (47 %)**. This one on the drawn wing: 1,584,084 of 6,692,612 (24 %) |
| Wall faces whose first cell leans over 20 degrees | **none** (largest 16.9 degrees); over 30: none. The largest was 50 to 54 degrees before the edges of the tip face were rounded |
| Where are the faces with fewest layers? | 13 layers on 11 faces, all along the tip face, x 106.4 to 107.7 mm. The 11 layers of section 1 were the cut-tip wing's |

**Far field**, the drawn wing (root chord c 115.5 mm, half span 441.7 mm):

| Side | The product's rule | Here |
|---|---|---|
| Ahead of the nose | 12 c = 1.386 m | 1.386 m |
| Behind the wing's last point | 24 c = 2.773 m | 2.773 m |
| Above and below the middle of the wing | 12.25 c = 1.415 m | 1.415 m |
| Beyond the tip | 6 half spans = 2.650 m | 2.650 m |
| Shape | an arc round the quarter chord in front; the same at every station out to the side | a box with its two outer upright edges rounded by 0.9 m |

### 13.3 A control wing for both meshers: none was found

**So wings of the two meshers are not compared.** `probes.py` draws twelve outlines just under the slope of 0.55, with a flat face of 12 to 50 mm, at 1.40 um:

| Outline | Present mesher, distance | This mesher |
|---|---|---|
| Sharp corners, both rails at 0.54, tip 12, 20, 30, 46, 50 mm; or the leading one only | 0.02 to 0.03 mm | fails: folded quads on the wall, over 12,000 inverted cells |
| Corners of 0.3 to 0.8 mm, slopes of 0.30 to 0.50, tip 20 to 50 mm | **1.8 to 4.5 mm: squared off** | fails the same way |

On these outlines the two conditions exclude each other. The present mesher keeps an outline only while no corner is rounded, for even 0.3 mm of radius counts as a slope over 0.55 near the tip. This one needs an outline
that turns over some millimetres. The gate was not asked for the present mesher's six faithful meshes, since the other half of the pair is missing.

The four cut-tip wings were run again with the new edges: `SweptInflectedSurf-today` has 60 bad face tets where it had 79, and Bell, Tapered and Elliptical still have thousands of inverted cells.

### 13.4 The first solve: prepared, not run

> **It has run since** (1 to 2 January 2027): [first-solve/README.md](first-solve/README.md). This section is as it was written before.

The drawn wing without gull, 7 m/s, 3 degrees, salt water at 15 C, first cell 1.40 um, the product's default bands (Cl 1e-3, Cd 2e-4), at most 4000 iterations. Files in `first-solve/`.

| File | What it does |
|---|---|
| `prepare.cs` | The product's emitter writes the case round this polyMesh, its exporter the STL of the drawn flat tip. `mesh-record.json` holds the mesher, the edge rule, the distance, and the SHA-256 of the five mesh files and the STL |
| `start.sh` | The one start. It refuses beside a join or another solve, on another mesh or reference, on a used folder, with fewer than 16 cores, and when a solver program is missing. `--check` tries all that and starts nothing |
| `judge.py` | Says WORTHLESS, with the reasons, for another mesh, a reference that squares the tip, y+ over 2 away from a named edge or p95 over 1, a stalled residual, or a solve that ran to its cap. What it cannot read is a reason too |
| `test_start.sh`, `test_judge.py` | Every refusal of the start against a scratch lock folder; the judge on the files of a real earlier run, whole and with six faults planted one at a time |

**A named edge** is within 0.4 mm of the drawn trailing edge or of an edge of the tip face. y+ over the limit there is reported and does not decide.

The steps have not run on this case. Not known: time, memory, whether the residuals fall.

1. `bash docs/proof/closing-tip-mesh/checkmesh.sh <case> <wing.foil> --cell 1.40 --angle 3`
2. `dotnet run -c Release docs/proof/closing-tip-mesh/first-solve/prepare.cs -- <wing.foil> <case> 0.04`
3. `bash docs/proof/closing-tip-mesh/first-solve/start.sh <case> --check`, then without `--check`
4. `py -3.15 docs/proof/closing-tip-mesh/first-solve/judge.py <case>`

### 13.5 Into the product, and a row for the exporter

The first slice as a design of one page: [first-slice.md](first-slice.md).

**STL export, a finding without a mend.** On these wings the export reports 0.41 mm where 0.02 was asked, and the STL is within 0.013 mm of the drawing. The number comes from
`src/CfdWorkbench.Core/StlExport.cs:74`, through `Deviation` at line 118: it takes the distance between points of equal span and chord share, not to the nearest point of the surface. Two harms: the export
says that it missed a tolerance it met, and it climbs to its finest step, one million triangles, for nothing.
