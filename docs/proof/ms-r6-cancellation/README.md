---
id: proof-ms-r6-cancellation
title: "MS r6, experiment 1: does the grid error cancel in the difference of two wings?"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, MS r6 (Ruling 439, part D5)
tags: [openfoam, 3d-wing, grid-study, wing-comparison, verification]
links:
  - { to: proof-fr086-grid-study, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: depends-on }
  - { to: rulings, rel: implements }
review-by: "2027-06-30"
summary: >-
  The rule, written before any solve: what counts as cancelling, what as not, what as cannot tell, and what may be said after each. The example wing's three solves of FR-086 are used again, so three solves of a second wing are left, 13 hours. Two meshes alone could never bring the bar of 4 % down.
---

# Does the grid error cancel in the difference of two wings?

Two wings can be told apart today only when their drag differs by 4 to 6 %, because the grid error of one wing is about that. If both carry the same error, their difference holds less of it. This has never been measured. **Nothing has been solved for this study yet.** The CFD lens has cleared the rule with one change, the second wing (section 4), and accepts half of the mean step as the line.

## 1. What the experiment can show at best (calculated from FR-086, before any run)

| | Coarse and medium, as first proposed | Coarse and fine |
|---|---|---|
| Step of the example's drag | 8.9e-5 | 1.35e-4 |
| Iterative creep of all four solves together | 2.8e-5 | 3.3e-5 |
| **Smallest bar on a difference, if the errors cancel perfectly**, at order 1 | **3.9 %** | **2.2 %** |
| The same at order 2 | 1.8 % | 0.9 % |

The bar is 3 × (step of the difference + creep) / (ratio^p - 1), with the safety factor of FR-086. **So coarse and medium alone can say "does not cancel", and can never bring the bar under 4 %:** the meshes are too close (ratio 1.16), and what the solves have still to creep is a third of the step. The fine mesh is needed for that. The CFD lens also refuses a band from two grids (AX-09).

**The example wing need not be solved again.** Its three meshes were solved for FR-086 at exactly this point. So the study is **three solves of one second wing**, not four of two.

## 2. The rule

Both wings at 7 m/s and 3 degrees, salt water of 15 °C, first cell centre 1.40 um, refinement 1, 1.15 and 1.3225, the bands and the limit of 4000 iterations of FR-086, Spalart-Allmaras, fully turbulent. The code is that of FR-086, 7b8f4d62, for the second wing too.

**A solve is usable** when the mesh gate passes, y+ is at most 1 (p95) and 2 (max), and the run is Converged without reaching the limit. If one is not, the study stops and says so. No solve is repeated with wider bands or another limit.

*e* is the step of a wing's drag from one mesh to the finer one, *s* the difference of the two steps, which is what the drag difference moves. *N* is the sum of the creep that the four solves state for themselves (`cdDriftToCome`), the stricter of the two measures of FR-086. *e** is the mean size of the two steps.

**Failure first.**

| Outcome | When | Then |
|---|---|---|
| **Does not cancel** | s, less N, is more than half of e*. Judged after the medium mesh, and again after the fine one | After the medium mesh the study ends there, and the fine solve is saved |
| **Cancels** | From coarse to fine: s plus N is at most half of e*, **and** the bar at order 1 is under 4 % | Section 3 |
| **Cannot tell** | Everything else. Also when the difference moves more on the finer step than on the coarser one, beyond the creep | The bar stays. The creep is the reason if N alone is more than a quarter of e*: then narrower bands are needed, not another wing |

`judge.py selftest` plants nine cases, and each comes out where it belongs: the same error on both wings and one 10 % larger cancel; no error on one wing, twice the error and the opposite error do not; 60 % larger, or four times the creep, cannot be told; an unusable solve stops the study.
Lift is shown and decides nothing: FR-086 could not tell its three meshes apart in lift.

## 3. What may be said afterwards

| Outcome | For a pair like this one | For every other pair |
|---|---|---|
| **Cancels**, with a bar of B % | "On meshes of one family the grid can account for up to B % of the difference in drag. Measured on one pair of wings." B is the figure at order 1, never the one at order 2, and is 2.2 % at best | 4 to 6 %, as today |
| Does not cancel | 4 to 6 %, and the words "the grid error of the two wings does not cancel (measured on one pair)" | the same |
| Cannot tell | 4 to 6 %, as today | the same |

**A pair is "like this one"** only when all of this holds: the same mesh revision, the same first cell, both on the same side of the 25-knot change; the same mode of the tip and the same rows of its core; outer cells whose lean differs by no more than in this pair (section 4); the same speed, angle and water in both runs, near 7 m/s and 3 degrees; drags within 10 % of each other. **One pair does not prove a class.** The words always hold "measured on one pair of wings". Whether B may stand on a surface is for the CFD lens after the second pair.

**The second pair, later:** the example against `tapered.foil`, whose outer cells lean more. Three solves again, about 14 hours, and only if the first pair cancels. If the first does not, unlike cells cannot be expected to.

**It does not show** if the drag is right, what holds at another angle, or anything about the turbulence model.

## 4. The second wing

**`wider-root.foil`:** the example with a chord of 140 mm at the root instead of 120, and the example's own 120 mm at the tip; a straight leading edge, the same half span of 450 mm, the same section, twist and thickness. A person may well compare the two: more area (1,179 against 1,080 cm², calculated) and a lower aspect ratio (6.9 against 7.5).

The first choice was a light taper with a longer span (chord 120 to 100 mm). Its core of cells that closes the tip had 16, 16 and 18 rows where the example has 16, 19 and 23, because the mesher takes that number from the tip chord. The CFD lens asked for a wing with the example's own tip chord, and this one has the example's rows on all three meshes. The mesher was not changed.

Meshes only, no solve (`probe/`, `meshes.tsv`), first cell centre 1.40 um, refinement 1, 1.15 and 1.3225:

| | Example | **Wider root** | Light taper, not used |
|---|---|---|---|
| Cells | 4,826,688, 7,545,598, 11,586,863 | 4,848,749, 7,571,677, 11,679,803 | 5,128,753, 7,884,520, 11,991,799 |
| Rows of the tip core | 16, 19, 23 | 16, 19, 23 | 16, 16, 18 |
| Stations on the wing | 214, 246, 282 | 214, 246, 282 | 231, 265, 305 |
| Wall nodes of a section; layers | 171, 197, 227; 58, 68, 79 | 171, 197, 227; 58, 68, 79 | 169, 195, 223; 58, 68, 79 |
| Largest non-orthogonality (limit 70) | 64.9, 64.5, 65.5 | 64.9, 64.5, 65.5 | 64.5, 64.5, 64.6 |
| Lean of the outer cells, middle | 3.6, 3.2, 2.8 degrees | 4.0, 3.7, 3.4 | 4.1, 3.7, 3.3 |
| The same, 95 % | 17.8, 16.9, 16.4 | 18.2, 17.3, 16.7 | 18.3, 17.3, 16.7 |

- **The measure is right:** for the example it gives the cells and the largest angles that `checkMesh` printed in FR-086 (64.9, 64.5, 65.5).
- **The two wings are alike:** every count is the same, station by station and row by row; the outer cells of the wider root lean 0.4 to 0.6 degrees more in the middle and 0.3 to 0.4 at 95 %. `tapered.foil`, the later pair, leans 1.7 and 5.2 degrees more. So a pair is "like this one" when the lean differs by **no more than 1 degree** in both figures and the rows of the tip core are the same.
- **The mesher of today gives the same meshes** as 7b8f4d62, bit for bit, for the eight meshes that were built with both (the example and the light taper on all three, two more on the first). The wider root was built with 7b8f4d62 alone, which is the code that solves it. So the result holds for the mesh revision of today (5), until a remedy of MS r5 moves a node.
- **On the figure of 0.13 of e\*** that the lens would have added to N for unequal rows: it is not needed now. It rests on 0.89 % for the tip against 6.8 % for the wing. In FR-086 the 0.89 % is a part of the drag of the outer 5 % of the span and not of the wing, so the tip's part of the wing's uncertainty is smaller than 0.13.

Skewness and the other limits of the gate are judged by the pipeline before each solve; the probe does not measure them.

## 5. The solves, one piece each

`run.sh <out> wider-root <level>` runs one. It holds `SOLVER-BUSY` while it runs, starts at once or not at all (exit 75 when a join or another solve stands), and refuses another code than 7b8f4d62. `--dry` checks all of that and starts nothing.

| Piece | Expected | At most, at 4000 iterations | Then |
|---|---|---|---|
| 1. Coarse | 2 h 15 min | 5 h | keep |
| 2. Medium | 3 h 50 min | 7 h | the judge says "does not cancel", or "go on" |
| 3. Fine, only after "go on" | 7 h 15 min | 10 h 30 min | the verdict |

Expected times are those of FR-086; the cells differ by less than 1 % (Inferred). **A finished solve is saved and never run again. A solve that is stopped is lost:** OpenFOAM writes its fields every 1000 iterations, but the command line has no way to go on from them. Each needs the machine for itself, and about 4 to 12 GB of disk.
