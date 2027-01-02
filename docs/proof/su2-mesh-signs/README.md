---
id: proof-su2-mesh-signs
title: "Two signs of SU2 on the converted wing mesh: -nan and too much volume"
type: proof-pack
status: active
owner: "M3 checks"
phase: "Wave 9"
tags: [su2, mesh, 3d-wing, verification]
links:
  - { to: proof-su2-wing-run, rel: depends-on }
  - { to: proof-su2-wing-mesh, rel: depends-on }
review-by: "2027-02-01"
summary: "No conversion fault found. The mesh has no folded sub-volume: the extra 0.35 % is SU2 counting shared elements once for each rank. The -nan fits a cosine 4e-16 above 1. SU2 itself was not run for this; that confirmation is open."
---

# Two signs of SU2 on the converted wing mesh

**No fault of our conversion was found, and both signs look harmless. The pass rule is not fully met: SU2 could not be
run, because another solve held the solver lock.** Everything below is computed offline from the mesh file, read in
SU2's source, or taken from the logs of [the first run](../su2-wing-run/README.md).

The mesh is the product's example wing: 4,921,918 nodes, 5,036,075 elements, SHA-256
`72209c4cd1847f1e6c484f9e12ddb0f513aa62d969df747f8a19a78f155db25e`. SU2 is 8.5.0, source pin
`12eb826f049ef7f67df974dfcb44cf36ee07c0f8`.

**Pass rule, fixed before the work:** the offline absolute sum equals the one-rank value to printed precision, and the
difference between ranks has a named cause.

| Check | Expected | Seen | Verdict |
|---|---|---|---|
| A. `-nan` for the angle | A cosine a hair above 1 (harmless), or a normal of length zero (a fault) | 787 of 14,865,440 edges have a cosine above 1, by at most 4.4e-16. No normal and no edge has length zero | **Harmless, by elimination.** Not seen in SU2 itself |
| B. 0.35 % too much volume | Folded or warped outer cells | **No folded sub-volume in any element.** Absolute sum 38.1860496, the same as the signed sum and the boundary's volume | **Harmless.** The expectation was wrong |
| C. The sum changes with the ranks | Copies at the rank borders | Each rank adds up its copies too: 97,164 copies on 6 ranks, 127,539 on 8 | **Cause named.** The size of the excess was not reproduced |
| Pass rule | Offline sum = one-rank value | No one-rank run exists | **Open** |

## A. The -nan

`ComputeMeshQualityStatistics` (`Common/src/geometry/CPhysicalGeometry.cpp`, line 7382) takes `acos` of the cosine between
an edge and its dual normal, and does not cut the cosine at 1. These are the ways to a nan in that function:

| Way | On this mesh |
|---|---|
| Normal of length zero | None. SU2 also replaces a zero normal and stops with an error on a zero area |
| Edge of length zero | None, the shortest is 3.1e-7 m |
| Cosine below -1 | None, no cosine is 0 or below |
| Cosine above 1 | 787 edges |

The first such edge is 4630873-4640548 at (-0.0862, 1.0716, -0.0320) m, outside the wing tip. Its cosine is 1 + 2.2e-16, its
normal 2.6e-4 m², its length 5.0e-4 m. In exact arithmetic its cosine is 1 - 4.0e-32, so the excess is rounding.

Small cases, offline: an upright box has no such edge, the same box turned has 140 of 862, the 75,716-node section has none.
The box shows that no conversion is needed for the sign.

The value goes to the printed table and, if asked for, to the output file. A search of the source finds no other reader.
The table's least and greatest angle are therefore worth nothing on this mesh.

*Not shown:* which nodes have the nan inside SU2. It adds in another order, so its set of edges can differ from these 787.

## B. The volume

SU2 cuts each element into 12 to 24 pairs of tetrahedra and adds their absolute volumes, so a fold would count twice.
[signs.py](signs.py) does the same and keeps the sign.

| Element | Count | Volume (m³) | Folded |
|---|---:|---:|---:|
| Hexahedron (native) | 4,779,268 | 38.1270949 | 0 |
| Pyramid (piece of a split cell) | 84,870 | 0.0295554 | 0 |
| Tetrahedron (piece of a split cell) | 170,263 | 0.0290680 | 0 |
| Prism (native) | 1,674 | 0.0003314 | 0 |
| **Sum** | **5,036,075** | **38.1860496** | **0** |

The boundary alone encloses 38.1860496 m³. "Native" and "piece" follow from the type: the mesher writes no pyramids or
tetrahedra.

The zero is not blindness: in a box with one node pushed through its neighbour the script finds 4 folded elements and
an excess of 7.0e-5 m³, while the boundary volume stays the same.

This corrects the sentence in the [first run's note](../su2-wing-run/README.md) that folded parts count twice here. It was
marked Inferred there.

## C. The ranks

- `DistributeVolumeConnectivity` (line 702) sends an element to **every** rank that owns one of its nodes.
- `LoadVolumeElements` (line 2102) sets `nElem` to all of them, and prints their sum as "interior elements including halo cells".
- `SetControlVolume` (line 6683) adds the volumes over `nElem` and then over the ranks. A shared element counts once for each holder.

| | 6 ranks | 8 ranks |
|---|---:|---:|
| Elements with copies, from the log | 5,133,239 | 5,163,614 |
| Copies | 97,164 | 127,539 |
| Volume printed (m³) | 38.3183 | 38.3164 |
| Above the offline sum (m³) | 0.1323 | 0.1304 |
| For each copy (m³) | 1.36e-6 | 1.02e-6 |
| The sum if each copy had the mean volume (m³) | 38.923 | 39.153 |

**The counts alone do not predict the excess.** Eight ranks have more copies and less excess, and copies of mean size
would give far more. The volume depends on which elements the borders cut, and the runs did not record that. The
excess lies between what the smallest and the largest elements could give, which is a weak test. What carries the
verdict is the source together with B: without folds, copies are the only term left in that sum.

**No effect on the flow in our set-up, by reading the source:** the sum is used in the compressible solver's vorticity confinement and for
coarse multigrid levels. Our runs are incompressible with `MGLEVEL= 0`. The volume of each owned node is complete and
counts every element once.

## Also found, for M3

- **The converter refused every coarse wing tried**, 22 settings of the same mesher and the example wing, so no small
  converted wing exists. 20 of them gave "no conformal vertex fan: blocked_cells=…", with 28 to 220 cells: refinement 0.25, 0.3, 0.35, 0.4, 0.43,
  0.45 and 0.5 with the product's first layer; eight settings from 0.3 to 0.5 with a first layer of 7 to 50 µm; five with fewer
  coarsened columns (`CoarsenAbove` 1,920, 4,000, 10,000 and 30,000 at 0.4, and 10,000 at 0.45). Two without coarsened columns (0.35 and 0.4) gave "SU2 type 12
  orientation failed". It refuses cleanly and publishes nothing.
- **Some edges near the tip lie almost in their dual face.** The lowest cosine is 0.0017 (89.9° off) at edge 3384297-3395798, at
  the tip plane, (-0.0014, 0.4500, -0.0129) m. That is no error in the file. What it does to SU2's accuracy was not studied.

## What is open

SU2 itself must confirm this once. One command does it, when the Coordinator has freed the solver lock (at most 8 ranks;
about 31 GiB of memory, as in the first run; roughly 10 minutes, estimated from that run's start-up times):

```bash
bash docs/proof/su2-mesh-signs/run.sh /var/tmp/cfdw-xs-r1/wing-pvki6whn /var/tmp/m3-signs wing:1 wing:6 wing:8
```

It passes when one rank prints 38.186, and when
`signs.py measure wing.su2 --points …/ranks-1/points.csv …/ranks-6/points.csv …/ranks-8/points.csv` gives 38.3183 and
38.3164 from the ranks of the nodes and finds an edge of cosine 1 at every node without an angle. The partition must
come out as in the first run for these two numbers; if it does not, compare with what the new run prints.
**run.sh has passed a syntax check only. It has never been run.**

## Repeat it

Python 3.15, standard library only. The large mesh took three steps of 138 to 166 s, one process each.

```bash
s=docs/proof/su2-mesh-signs/signs.py
python -B $s box box.su2; python -B $s box turned.su2 --turn; python -B $s box fold.su2 --fold
python -B $s measure turned.su2
for k in 0 1 2; do python -B $s part example.su2 $k 3 parts; done
python -B $s together parts 6ranks=38.3183,5133239 8ranks=38.3164,5163614
dotnet run -c Release --project docs/proof/su2-mesh-signs/small/Small.csproj -- example.foil structuredMeshDict polyMesh 960
```

`parts` is an existing empty folder. The dictionary is the one of `cfd-run emit example`, with a line `refinement 0.4;` added.
