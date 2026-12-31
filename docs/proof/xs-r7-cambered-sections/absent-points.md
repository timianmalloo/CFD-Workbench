---
id: proof-xs-r7-absent-points
title: "XS r7, second part (rule): how an XFOIL point that is absent may be filled"
type: proof-pack
status: draft
owner: "@timianmalloo"
phase: eight waves, XS r7 (Rulings 430 and 431)
tags: [xfoil, convergence, section-drag, cambered-section]
links:
  - { to: proof-xs-r7-cambered-sections, rel: depends-on }
  - { to: proof-fr091-section-range, rel: depends-on }
  - { to: rulings, rel: implements }
review-by: "2027-06-30"
summary: >-
  The rule for filling XFOIL points that did not converge in XS r7: the same problem from other starts first, then interpolation between converged neighbours under two tests, with 240 panels as a check that can only refuse. Nothing was run.
---

# XS r7, second part: how an absent XFOIL point may be filled

**The rule, written before any run.** The CFD lens cleared it with two changes, which it holds: the lines of the two sides must meet, and the planted jump. The result of XS r7 stays as it is. This adds a second verdict beside it, "with filled points", and never replaces the first.

## 1. What is absent

Counted in the stored tables, one point being one section, shape, Re, Ncrit and angle (8,100 in all). Of the points that count for a verdict, **114 are absent because no start converged** (44 of them up to 6 degrees, 70 above) and 8 because two starts gave two answers. Of the points that are only shown, 61 and 28.
FR-091 (R7b) read such stalls: the residual is frozen, and the likely cause is transition that falls on a boundary-layer station, a matter of the discrete problem at that very angle and not of the flow (Inferred there). If so, a point a few hundredths of a degree away converges.

**What the author knows.** The neighbours of most absent points passed, so most filled points can be expected to pass. The number that passes is therefore no success of this part. The script that fills points does not read the estimate of the product; the judge does, afterwards.

## 2. The rule

The tries are made in this order, on every absent point, and the first that succeeds gives the value. Section, shape, Re, Ncrit, Mach 0 and natural transition never change.

| Try | How | Filled when |
|---|---|---|
| **1. Other starts** (160 panels, the exact angle) | A walk from 1 degree below in steps of 0.1, a walk from 1 degree above in steps of -0.1, and the same two in steps of 0.05 | One walk or more converges at the exact angle, and all that do agree within 0.002 in Cl and 0.003 in ln Cd. It is an XFOIL value like any other: *filled by start* |
| **2. More iterations** (160 panels, the exact angle) | A fresh start with `ITER 1000` | It converges. *Filled by start*. FR-091 found the residual frozen from iteration 20, so little is expected |
| **3. Between neighbours** (160 panels) | Fresh starts at 0.05, 0.10, 0.15, 0.20, 0.25 and 0.30 degrees to each side. The two nearest that converge on each side are taken | Two exist on **each** side, and the straight line through the inner pair and the cubic through all four agree within 0.002 in Cl and 0.003 in ln Cd, **and the lines through the two left and the two right neighbours agree at the exact angle within 0.002 and 0.003**. The value of the cubic is taken: *filled between neighbours* |
| **4. The check with 240 panels** | Fresh start, the exact angle, 240 panels | **It fills nothing.** It can only refuse a point of try 3: if it converges and differs from it by more than 0.005 in Cl or 0.01 in ln Cd, the point stays absent. If it does not converge, the point is filled and marked "not confirmed" |

**A point stays absent** when no try fills it, when starts disagree, or when try 4 refuses it. **A point with two answers is not tried**: XFOIL has two solutions there, and to choose one would be to choose the verdict.

**Stricter for a value that is not computed at its angle.** A point filled between neighbours is inside only at |ΔCl| ≤ 0.018 and |ln Cd ratio| ≤ 0.027: the limits of XS r7 less the 0.002 and 0.003 that the filling may be off. It is outside when it is over 0.022 or 0.033. Between the two it stays absent.

Everything else is the rule of XS r7, unchanged: both shapes, the Reynolds numbers and Ncrit, held angles, runs of three, and the words.

## 3. The tests of the method, before any absent point is filled

1. **It gives back known points.** 300 converged points of XS r7, drawn with a fixed seed (7) among the sections, are treated as absent. Try 1 must give the stored value within 0.002 and 0.003 at every point that it fills. Try 3 must do so at 99 % of the points that it fills. If not, that try is not used.
2. **It refuses what it should.** In try 3, one neighbour with a drag 2 % off must make the lines disagree at 95 % of the test points or more; **both neighbours of one side 2 % off must be refused** at 95 % or more, since that is what a jump looks like; the 8 points with two answers must stay out.
3. The share of the 300 that each try fills is printed. It says how much the method can do at all.

If test 1 or 2 fails, the try is dropped, not repaired.

## 4. What is reported

For each section: the verdict of XS r7, the verdict with filled points, and the list of the filled points with the try, the neighbours used and the check of 240 panels. For the human's wing: the share of its drag on held points before and after (section 6.7 of the note), and its 21 absent strip points by the same rule, shown only.

**Words:** "with N points filled (n by another start, m between neighbours)" stands beside every verdict that rests on them. Agreement with XFOIL is still not validation. The study admits no Reynolds number (Ruling 334, T3-2: an absent point admits nothing; a filled one admits none here either) and changes nothing in the product.

**Cost** (Inferred from XS r7, about 13,000 processes in 9 minutes on 6 threads): 175 points and 300 test points, under 60 short processes each at most, so some 20 to 30 minutes in one slot.
