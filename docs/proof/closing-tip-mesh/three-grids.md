---
id: proof-closing-tip-three-grids
title: "The grid error of the closing-tip mesh: the three grids, named before the next solve"
type: proof-pack
status: proposed
owner: "@m2b-closing"
phase: "Wave 9, step M2: the plan of the grid study (Ruling 463, D2)"
tags: [openfoam, 3d-wing, wing-tip, structured-mesh, grid-study, fr-376]
links:
  - { to: proof-closing-tip-first-solve, rel: depends-on }
  - { to: design-closing-tip-mesher, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  Three grids of the drawn sheared ellipse at a ratio of 1.5, what is kept the same between them, how the error is computed and when it may not be
  given. Written before the coarse and the fine grid exist. The coarse grid is a proof case outside the mesh gate and never a product run.
---

# The grid error of the closing-tip mesh

**Nothing here is solved but the medium grid.** This page is the rule. The numbers come after it, in a page of their own.
Ruling 463, part D2, allows the coarse grid outside the gate, made by the proof program alone. It stands in no list of runs, and no figure of grid error goes into
a label without the word of the CFD lens.

## The three grids

The same wing, 7 m/s, 3 degrees, salt water at 15 C.

| | Coarse | Medium | Fine |
|---|---|---|---|
| Spacing against the medium grid | 1.5 times | 1 | 1 / 1.5 |
| Cells | about 2.0 M | **6,692,612** | about 22.6 M |
| First cell centre | 2.10 um | 1.40 um | 0.933 um |
| Growth a layer in the stack | 1.282 | 1.18 | 1.117 |
| Growth in the block outside | 1.315 | 1.2 | 1.129 |
| Cells across the rim; of them in the slab of the wake | 68; 12 | 102; 18 | 152; 26 |
| Turn of the wall a cell, at most | 11.25 degrees | 7.5 | 5 |
| y+, p95 by area | about 0.82 | **0.549** | about 0.37 |
| y+, largest | about 2.7 | **1.81** | about 1.2 |
| Memory of the mesher | about 1 to 2 GB | **3.2 GB** | about 11 to 17 GB |
| Memory of the solver | not known | **not recorded** | not known: 3.4 times that of the medium grid |
| State | not made | solved once | not made |

Bold: measured. "About": **Inferred**. Cells go with the third power of 1.5, y+ with the first cell, memory with the cells. The true count, memory and y+ are
read from each grid and replace these.

- **The rule for a grid** is the one of the earlier study ([FR-074](../fr057-structured-wing/README.md)): every spacing and the first cell times the ratio, every count
  divided by it, every growth to its power. Spacings that grow with the distance take the ratio in their slope too. The proof program gets one number for it.
- **It is not exactly 1.5 everywhere.** In the wall layers the cells differ by 1.50 at the wall and by 1.54 to 1.57 at 3 mm. Whole numbers round: 152 cells across the rim
  are 1.49 times, and 26 in the slab are 1.44 times. The formula below takes the ratio from the counts of cells.
- **The solver's memory has to be measured on the coarse grid first.** Times 11.4 it says what the fine one needs, and so which computer.

## Kept the same

- The wing file, by its SHA-256, and the edge radius of 0.04 mm. Each grid's wall is measured against the drawing; the largest distance must stay within
  0.005 mm of the medium grid's 0.0386 mm, or the grids do not show one shape.
- The stack of wall layers, 3 mm. The far field. The wake at 3 degrees. The shape of the blocks: where the lines of the core meet the rim, slopes, lengths of turn.
- Every solver setting, the schemes, the water, the turbulence model and its inlet, and the reference area and chord.
- The stop rule: the half bands over 200 iterations at most 3e-6 in Cl and 6e-7 in Cd, and at most 4000 iterations, as in the earlier study. **The medium solve stopped sooner**, at bands of 2.5e-5 and more.

## How the error is computed

By the three-grid procedure of Celik and others (2008), with the cap and the safety factors of `gci.py` in the [earlier study](../fr057-structured-wing/gci.py), unchanged.
Fine is 1, medium 2, coarse 3; f is Cl or Cd, the mean of the last 200 iterations.

1. h = (1 / cells)^(1/3); r21 = h2 / h1; r32 = h3 / h2; e21 = f2 - f1; e32 = f3 - f2.
2. The observed order p solves p ln(r21) = | ln |e32 / e21| + ln((r21^p - 1) / (r32^p - 1)) |.
3. From 0.5 to 2.1: error of the fine grid = 1.25 |e21 / f1| / (r21^p - 1). Above 2.1: order 2 with a factor of 3, and the value at order 1 beside it.
   Under 0.5: three times the spread of the three values.
4. **The product meshes the medium grid.** Its error is 1.25, or 3, times |e32 / f2| / (r32^p - 1). Only this one may ever be asked for as a label.

**It is not given, and the page says "not quantified"**, when one of these holds:

- e21 / e32 is 1 or more (it does not converge) or negative (it swings).
- The iteration error of any grid is over a tenth of |e21|. It is the larger of the half band and the drift still to come.
- A grid fails a line of the mesh gate other than the three named here.

**The three lines that the coarse grid is known to fail:** layer growth (1.28 against 1.2), 20 layers on 95 % of the wall (it has about 13) and, if it comes so, the largest y+ (2).
Its record shows the gate's refusals beside its numbers. Its p95 of y+ must stay under 1: over it the wall is not resolved, and the grids would not solve one problem.
`gci.py` as it stands takes no grid that the gate refuses. The study's script calls its functions and holds this list of three; the file itself stays.

## The medium solve may have to go on

Checked on its history with the functions of `gci.py`: the half band of Cl is 3.1e-5 and the drift still to come 2.3e-5; for Cd they are 3.1e-7 and less. The product's own
harvester is more careful and expects 3.2e-4 in Cl and 2.3e-5 in Cd. By the rule of a tenth this solve serves only if the fine grid moves Cl by more than 3.2e-3 and Cd by more than 2.3e-4.
**So it is to be solved on from its last iteration to the tighter bands**, before the error is computed.

## Order of the solves

| # | Solve | Cost, Inferred from the medium one |
|---|---|---|
| 1 | Coarse, with its memory measured | about 1.5 to 4 h on 16 cores |
| 2 | Medium, from iteration 1057 to the tighter bands | 5 to 8 h |
| 3 | Fine, on a computer that the measured memory names | 17 h for as many iterations as the medium one, up to 2 days for the tighter bands |

After 1 and 2 the page gives the difference of two grids, called a difference and never an error.

## What it will not show

The error covers the grid alone: not the turbulence model, the rounded edges, the far field, another angle or another wing. It is no comparison with an experiment.
