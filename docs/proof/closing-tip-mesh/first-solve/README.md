---
id: proof-closing-tip-first-solve
title: "The first solve on the closing-tip mesh"
type: proof-pack
status: active
owner: "@m2-closing"
phase: "Wave 9, step M2, round 1: the record (M0 row 11)"
tags: [openfoam, 3d-wing, wing-tip, structured-mesh, fr-376]
links:
  - { to: proof-closing-tip-mesh-volume, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  One solve of the drawn sheared ellipse on the closing-tip mesh, 7 m/s and 3 degrees: Cl 0.460, Cd 0.0189, iterations settled. Usable with
  conditions as a first look. Grid error is not quantified, single mesh; the influence of the rounded edges is not measured.
---

# The first solve on the closing-tip mesh

**Result: usable with conditions, as a first look.** The CFD lens (Claude Opus 5.6) gave that word; it holds while the result reads "iterations settled; grid error not quantified,
single mesh". The product's own mesh gate passes the case before and after the solve.

| | |
|---|---|
| Wing | The drawn sheared ellipse. Half span 441.7 mm, root chord 115.5 mm, **tip chord 5.05 mm, not zero**; flat tip |
| Flow | 7 m/s, 3 degrees, salt water at 15 C. Fully turbulent (Spalart-Allmaras), no water surface |
| Mesh | Closing-tip mesher, revision 1: 6,692,612 cells, first cell 1.40 um, wake at 3 degrees |
| Edges | Rounded by 0.04 mm in the mesh (trailing edge and tip face); influence not measured. 0.0386 mm from the drawing |
| **Cl** | **0.460** (0.460030, mean of the last 200 iterations) |
| **Cd** | **0.0189** (0.018928). Pressure 0.0094, friction 0.0095 |
| y+ | p95 by area 0.549 (limit 1), largest 1.81 (limit 2) |
| Iterations | 1057 of at most 4000, in one start |

**On a screen it may read:** "Cl 0.460, Cd 0.0189; fully turbulent, no water surface; edges rounded 0.04 mm, influence not measured; grid error not quantified". It is no basis for a
statement on accuracy, transition or cavitation, for the bare word "Converged", or for a ranking against the other mesher.

## Verified, from the files

| What | Value | Where |
|---|---|---|
| How it stopped | By `runTimeControl`, when all five conditions held. Residuals were under 1e-5 long before; lift was the last: 2.493e-5 against 2.5e-5 | solver log |
| Is it still moving? | **Yes, one way.** Over the last 400 iterations Cl +2.2e-4 (0.05 %), Cd -3.1e-6 (0.02 %). The judge's "spread" is this drift, no scatter. The product's harvester expects 3.2e-4 more in Cl and 2.3e-5 in Cd; its bands are 1e-3 and 2e-4 | `forces.tsv` |
| Pressure residual | Fell to 1.9e-6 (iteration 712), then **rose** to 4.7e-6 | `residuals.tsv` |
| Other residuals | 1e-7 to 4e-7. Part of that is the absolute stop of 1e-7: in the last 200 iterations nuTilda was not solved at all in 110, Ux in 83 | solver log |
| Turbulence limits | No bounding message in the whole log | solver log |
| `checkMesh` | **One check fails: 1,584,084 cells with a small determinant** (24 %). The gate reports that count and does not fail on it. Largest angle 52.8 degrees, weight 0.147, skewness 2.02 | `product-reads-output.txt` |
| Layer growth, as the gate counts it | **1.197 against 1.2**, the thinnest margin of the gate. The mesher's own measure said 1.181 | the same |
| Lean of the cells | **Past both warnings**: 40.1 degrees in the outer cells (35), 52.2 at the tip's front corner (30). This run did not stall. The measure chooses its faces for the other mesher's layout | the same |
| Where y+ is over 1 | 1,148 of 78,812 faces, 0.05 % of the wall. Largest at the lower edge of the tip face, 0.03 mm inboard, x 105.6 mm | the wall sample |
| Least Cp | -1.13, at that same edge. The mesh rounds that edge, so the value belongs to the mesh's shape | the wall sample |
| Water that runs forward at the wall | Only within 0.4 mm of the trailing edge, at the nose and at the tip's edge. Nowhere else between 10 % of the chord and the trailing edge, inboard of 98 % of the span | the wall sample |

## Time

| | |
|---|---|
| Solver, by the clock | **10 h 24 min** (37,446 s by its log; 20:49:38 to 07:13:59 UTC). An earlier note said 9 h 24 min |
| Standing still in that | 5 h 4 min at iteration 35 and 18 min at iteration 445. The numbering, 1 to 1057 without a gap, shows one start. It does not show that the pauses had no effect on the result; that was not tested |
| Solver, process time | 18,052 s, 5.0 h, **beside other work** on the computer. How long it takes alone was not measured |
| Peak memory | Not recorded |
| Case folder after the run | 5.1 GB |

## Reported by the lens, not checked here

- Far-field net flux -1.6e-8 of 65.85; nuTilda positive everywhere.
- Rough estimates beside it: aspect ratio 9.76, Reynolds number 5.3e5, lifting line Cl 0.44 to 0.47. Induced drag 0.0071, so profile drag 0.0119, against 0.0134 from an ITTC friction
  line with a form factor. Estimates only; they compare orders of size.

## Not known

- **The grid error.** There is one mesh. The next solves are [three grids](../three-grids.md), named before they are made.
- **The influence of the rounded edges.** A pair of radii, 0.03 and 0.04 mm, would show it.
- **Any other angle, speed or wing**, the gull among them.
- **How it compares with the present mesher.** No wing was found that both keep as drawn.
- Not examined: the wake, the flow at the trailing edge, and what the first-order convection of nuTilda does.

## Files

| File | Holds |
|---|---|
| `judge-output.txt` | What `judge.py` said, unchanged |
| `product-reads.cs`, `product-reads-output.txt` | The product's own gate, harvester, lean measure and flow picture on this case. The words of its pins are the product's and no finding of this record |
| `thin.py`, `forces.tsv`, `residuals.tsv` | The forces and first residuals, thinned |
| `sha256.txt` | The dictionaries, the mesh, the logs and the wall samples. The captures (5.1 GB) are not in git |

Run again, each with the case folder: `py -3.15 judge.py`, `py -3.15 thin.py`, `dotnet run -c Release product-reads.cs --`.
