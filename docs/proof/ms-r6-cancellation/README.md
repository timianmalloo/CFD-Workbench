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
  The rule, written before any solve: what counts as cancelling, what as not, what as cannot tell, and what may be said after each. The example wing's three solves of FR-086 are used again, so three solves of a second wing are left, 13 hours. Two meshes alone could bring the bar to 3.94 % at best, which is no gain. The rule and its judge were corrected on 2027-01-01, before any solve (section 6).
---

# Does the grid error cancel in the difference of two wings?

Two wings can be told apart today only when their drag differs by 4 to 6 %, because the grid error of one wing is about that. If both carry the same error, their difference holds less of it. This has never been measured. **Nothing has been solved for this study yet** (2027-01-01). The CFD lens has cleared the rule with one change, the second wing (section 4), and accepts half of the mean step as the line.

## 1. What the experiment can show at best (calculated from FR-086, before any run)

| | Coarse and medium, as first proposed | Coarse and fine |
|---|---|---|
| Step of the example's drag | 8.9e-5 | 1.35e-4 |
| Iterative creep of all four solves together | 2.8e-5 | 3.3e-5 |
| **Smallest bar on a difference, if the errors cancel perfectly**, at order 1 | **3.94 %** | **2.20 %** |
| The same at order 2 | 1.8 % | 0.9 % |

The bar is 3 × (step of the difference + creep) / (ratio^p - 1), with the safety factor of FR-086. It is given in per cent of drag (section 2). **So coarse and medium alone can say "does not cancel", and can bring the bar to 3.94 % at the very best,** which is no gain over the 4 to 6 % of today: the meshes are too close (ratio 1.16), and what the solves have still to creep is a third of the step. The fine mesh is needed for that. The CFD lens also refuses a band from two grids (AX-09).

**The example wing need not be solved again.** Its three meshes were solved for FR-086 at exactly this point. So the study is **three solves of one second wing**, not four of two.

## 2. The rule

Both wings at 7 m/s and 3 degrees, salt water of 15 °C, refinement 1, 1.15 and 1.3225, the bands and the limit of 4000 iterations of FR-086, Spalart-Allmaras, fully turbulent. The code is that of FR-086, 7b8f4d62, for the second wing too. The first cell centre is 1.40 um on the coarse mesh only: the mesher divides it by the refinement (`StructuredWingMesh.cs:238` of that code), so it is 1.400, 1.217 and 1.059 um.

**A solve is usable** when the mesh gate passes, y+ is at most 1 (p95) and 2 (max), and the run is Converged without reaching the limit. If one is not, the study stops and says so.
**A verdict exists only for a complete, ordered and unique set of finite figures of usable runs,** the example's three and the second wing's first two or all three, each on the mesh of section 4. Anything else is a refusal with a name (`judge.py`), and never one of the outcomes below. What the record of a run leaves out is refused too. **The case is checked as well as the figures:** the SHA-256 of the wing's file, the speed, the angle, the water, the mesher, the schemes, the first cell and the two bands of each run must be those of this section. For the example they are taken from the note of FR-086 and its code, since its run folders are gone. No solve is repeated with wider bands or another limit.

**The quantities,** between a coarser mesh and a finer one:

| | What it is |
|---|---|
| *e* of a wing | Its drag coefficient on the coarser mesh less that on the finer one, with its sign |
| *s* | The absolute value of the difference of the two *e*. It is what the drag difference of the wings moves |
| *e** | The mean of the absolute values of the two *e* |
| *N* | The sum of the creep that the four solves state for themselves (`cdDriftToCome`), the stricter of the two measures of FR-086 |
| *r* | The refinement ratio: the cube root of the ratio of the cell counts of each wing, and of these two the arithmetic mean. They differ by less than 0.3 % |
| **The bar** | 3 × (s + N) / (r^p - 1), **divided by the mean drag of the two wings on the finer mesh.** So it is a share of drag, as the 4 to 6 % of today are |

**The bar is not a share of the difference.** With equal steps and a difference of 0.0005 the bar is about 2.2 % of drag and over half of the difference itself. A bar of B % says: two wings of this kind whose drags differ by less than B % cannot be told apart. It does not say that their difference is known to B %.

**Failure first,** and in this order: a refusal; does not cancel; the difference grows; cancels; and what is left cannot be told.

| Outcome | When | Then |
|---|---|---|
| **Does not cancel** | s, less N, is more than half of e*. Judged after the medium mesh, and again after the fine one | After the medium mesh the study ends there, and the fine solve is saved |
| **Cancels** | From coarse to fine: s plus N is at most half of e*, **and** the bar at order 1 is under 4 % | Section 3 |
| **Cannot tell** | Everything else. Also when the difference moves more on the finer step than on the coarser one, beyond the creep | The bar stays. The creep is the reason if N alone is more than a quarter of e*: then narrower bands are needed, not another wing |

`test_judge.py` plants the outcomes: the same error on both wings and one 10 % larger cancel; no error on one wing, twice the error and the opposite error do not; 60 % larger, or four times the creep, cannot be told. It plants the refusals too: a figure that is no number, a missing, doubled or misplaced level, one run used twice, a capped run, a refused mesh, another mesh. Each comes out at its name, also under `python -O`.
Lift is shown and decides nothing: FR-086 could not tell its three meshes apart in lift.

## 3. What may be said afterwards

| Outcome | For a pair like this one | For every other pair |
|---|---|---|
| **Cancels**, with a bar of B % | "On meshes of one family the grid can account for a difference in drag of up to B % of the drag. Measured on one pair of wings." B is the figure at order 1, never the one at order 2, and is 2.2 % at best | 4 to 6 %, as today |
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

`run.sh <out> wider-root <level>` runs one. It holds `SOLVER-BUSY` while it runs and starts at once or not at all.

- **It refuses a program that was not built from 7b8f4d62.** A clean tree does not show that, since an older program can lie in it. `program.py` asks each of the four product assemblies: the commit in its build stamp, and the SHA-256 of every source file in its symbol file, against the tree as it stands. It finds a stale build and not a forgery. Not covered: the packages of others, and the OpenFOAM installation.
- **Any bad end is the end of the series.** Each ended solve gets one line in `series.csv`: a refused mesh, a capped run, a solve that left nothing, and each verdict. Only "go on" lets the next level start. The line is opened before the program starts and names the folder. While it is open no start is possible, in this folder or another, and the refusal says how to close it from the finished files. To open an ended series again takes a dated note here. A level that ended badly earns no verdict later, whatever its figures are: the judge reads both tables each time.
- **A write that breaks off counts as not written.** The tables are written beside their place and then renamed. After taking the lock the runner asks again if the level is still to be solved. `test_run.sh` breaks the runner off after the program has ended, and before the judge, and starts it again in the same and in another folder.
- **The series lives in one checkout.** `series.csv` of another worktree knows nothing of it.
- **`--dry` meets every refusal of a real start,** with the same exit, and then prints the command and what it leaves to the program's own defaults.

| Piece | Expected | At most, at 4000 iterations | Then |
|---|---|---|---|
| 1. Coarse | 2 h 15 min | 5 h | keep |
| 2. Medium | 3 h 50 min | 7 h | the judge says "does not cancel", or "go on" |
| 3. Fine, only after "go on" | 7 h 15 min | 10 h 30 min | the verdict |

Expected times are those of FR-086; the cells differ by less than 1 % (Inferred). **A finished solve is saved and never run again. A solve that is stopped is lost,** and is closed with `--stopped` before the next try: OpenFOAM writes its fields every 1000 iterations, but the command line has no way to go on from them. Each needs the machine for itself, and about 4 to 12 GB of disk.

## 6. Corrected before any solve (2027-01-01)

A reader of another model (GPT, "Astra") blocked the judge of 142951510. No solve of this study had run and no figure of the second wing was known, so nothing is bent by the change. **No limit was moved:** the half of e*, the factor of 3, the 4 %, the bands, the meshes and the order of the outcomes are the same.

| What was wrong | Now |
|---|---|
| Drag or creep that is not a number gave **CANCELS**, since every comparison with it is false. So did one run used at two levels. A missing coarse run made the judge fall over | Named refusals, before any comparison |
| Under `python -O` a capped run and a doubled level gave CANCELS too: the checks were assertions | No check is an assertion |
| After a refused mesh, a capped run or "does not cancel" the next solve could start | `series.csv`, and the judge is asked before each start |
| The program was known only by its source tree | `program.py` |
| *Second read, of 6215a7418:* a record of another wing, speed or mesher with the right number of cells was taken; a fine run that had failed could still earn CANCELS when the judge was asked again; a line cut short after "GO ON" let the next solve start; two callers could solve one level twice | The case is compared field by field; both tables are read; renamed files; a second look under the lock |
| *Third read, of f932bcc6e:* a solve that had ended could be run again when the runner was broken off before the judge | The open line of `series.csv` |
| The bar had no stated denominator, and the text said "never under 4 %" where the table gives 3.94 % | Section 2 and section 1. The sentence of section 3 that may be said also spoke of a share of the difference; it now speaks of a share of drag |

The plants were run on the old judge first. Without `-O` three of the six gave CANCELS, one fell over and two were stopped by an assertion. With `-O` five gave CANCELS and one fell over. A stale program passed the old `run.sh --dry`.

## 7. Open, before the three solves: where they run

The plan moves them to Azure (wave 9, M5). **None of them starts until these four conditions are met or ruled:**

1. **Windows.** The program of 7b8f4d62 is used as a Windows build, which starts the solver through WSL2. A Linux node cannot run `run.sh` as it stands.
2. **16 ranks.** The product cuts the mesh into 16 parts and refuses fewer cores (`StructuredCase.cs:22`). The example was solved so.
3. **The two machines must be shown to agree.** The example was solved on this ARM64 laptop. A second wing from an x64 computer puts the difference between the machines into the difference between the wings, and nothing here would show it.
4. **The tolerance for that is too wide for this study.** The spec for cloud runs takes 0.0002 in Cd as agreement, provisional and not ruled ([spec, A6](../../specs/azure-cloud-burst.md)). The whole step of the example's drag from coarse to fine is 0.000135. Two machines could "agree" and differ by more than what is measured here.

One way out is to solve the example's three meshes again on the same Azure computer, which doubles the solves. Another is a tolerance far under the creep of a run (6e-6 to 1e-5). That choice belongs to the CFD lens and the Owner and is not made here.
