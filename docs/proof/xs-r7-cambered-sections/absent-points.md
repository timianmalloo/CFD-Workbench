---
id: proof-xs-r7-absent-points
title: "XS r7, second part: the XFOIL points that were absent, and how they were filled"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r7 (Rulings 430 and 431)
tags: [xfoil, convergence, section-drag, cambered-section]
links:
  - { to: proof-xs-r7-cambered-sections, rel: depends-on }
  - { to: proof-fr091-section-range, rel: depends-on }
  - { to: rulings, rel: implements }
review-by: "2027-06-30"
summary: >-
  A rule committed first, then 108 of 175 absent XFOIL points filled, 93 by another start. With them cfdw-surf-105 is checked at every angle, one of them (-2 degrees) resting on one walk of four; cfdw-surf-118 from -4 to 9 degrees, cfdw-tip-ramp-084 from -2 to 3. naca-64-210 and naca-66-209
  stay not checked. Agreement with XFOIL is not validation.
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

## 5. Result (2026-12-31, after b720ddee)

**The tests of section 3 pass.** Try 1 fills 299 of 300 known points and gives the stored value at all of them; try 3 fills 261 and gives it at all. One neighbour with a drag 2 % off is refused at 1,044 of 1,044, a jump of 2 % on one side at 522 of 522.

**108 of the 175 absent points are filled:** 93 by another start at the exact angle, 15 between neighbours (12 confirmed by 240 panels, 3 not, because 240 panels did not converge either). 67 stay absent, all at Ncrit 9 and 64 of them above 6 degrees; for 62 fewer than two neighbours converged on a side. The 36 points with two answers were not tried.
240 panels refused no point.

**What the filled points say.** Of the points of both shapes together, 54 went from absent to inside and **23 from absent to outside**. So the filling did not only find agreement. No verdict became worse.

| Section | Verdict of XS r7 | With filled points | Filled points that count (by a start, between) |
|---|---|---|---|
| **cfdw-surf-118**, root | in part: -4 to 0, 4 to 9 | in part: **-4 to 9** | 2 (1, 1) |
| **cfdw-surf-105**, middle | in part: -1 to 10 | **checked, with 1 point filled by a single walk** (-2 degrees, Re 1e6, Ncrit 9) | 1 (1, 0) |
| **cfdw-tip-ramp-084**, tip | in part: -2 to 2 | in part: **-2 to 3**, 3 degrees by a single walk (Re 5e5, Ncrit 2) | 3 (3, 0) |
| blend-25 | in part: -4 to 1, 6 to 9 | the same | 2 (2, 0) |
| blend-50 | in part: 2 to 6, 8 to 10 | in part: -4 to 0, 2 to 10 | 8 (5, 3) |
| blend-75 | in part: -4 to -2, 0 to 3 | in part: -4 to 3, 5 to 9 | 2 (1, 1) |
| cfdw-glide-root-115 | in part: -1 to 2, 4 to 6 | in part: -4 to 8 | 4 (2, 2) |
| cfdw-dw-105 | in part: -4 to 0, 5 to 9 | in part: -4 to 3, 5 to 9 | 3 (3, 0) |
| cfdw-dw-092 | in part: -4 to -1, 3 to 8 | in part: -4 to 8 | 3 (3, 0) |
| cfdw-race-085 | in part: -2 to 6 | in part: -4 to 6 | 8 (7, 1) |
| cfdw-race-075 | in part: -3 to 0 | the same | 5 (5, 0) |
| cfdw-speed-082 | in part: 0 to 3, 5 to 7 | in part: -2 to 3, 5 to 7 | 4 (4, 0) |
| naca-63-210 | not checked | in part: -1 to 1 | 3 (3, 0) |
| naca-63-412 | in part: -1 to 3 | the same | 2 (1, 1) |
| naca-64-210 | not checked | not checked | 7 (6, 1) |
| naca-66-209 | not checked | not checked | 7 (7, 0) |
| naca-4412 | in part: 2 to 6 | in part: -2 to 6 | 3 (3, 0) |
| naca-0012 | in part: -4 to -2, 0 to 9 | in part: -4 to 9 | 1 (1, 0) |

**How firm a fill is.** At 45 of the filled points (42 of the grid, 3 of the wing) only one of the four walks converged, so no second walk confirms the value. Four more come from a fresh start with 1000 iterations alone. The method gave back all 299 known points that it filled, but that is no proof for a single one.
**The verdict "checked" of cfdw-surf-105 rests on such a point**, for the fitted shape at -2 degrees, Re 1e6 and Ncrit 9; without it the verdict is "in part: -1 to 10". Wherever a text or a surface calls this section "checked", these words stand beside it: **"with 1 point filled, by a single XFOIL walk"**.

The words of XS r7 hold for each: at the thickness named there, with 160 panels, not for another blend or thickness. Beside a verdict that rests on filled points stands "with N points filled".

**Share of the human's wing's profile drag on passed points** (the columns of section 6.7 of the note), Ncrit 2 / 4 of the drag:

| Speed | A. The strip's own point: before, after | B. Angles held by the rule: before, after | C. Held at Ncrit 2 and 4: before, after | D. Grid points beside the strip: before, after |
|---|---|---|---|---|
| 10 kn | 91 / 99 %, **99 / 99 %** | 30 / 28 %, **84 / 83 %** | 65 / 65 %, **100 / 100 %** | 100 / 98 %, 100 / 100 % |
| 15 kn | 97 / 92 %, **100 / 100 %** | 32 / 32 %, 32 / 32 % | 32 / 32 %, **100 / 100 %** | 39 / 63 %, 100 / 100 % |
| 20 kn | 94 / 100 %, **100 / 100 %** | 0 / 0 %, **35 / 35 %** | 0 / 0 %, 35 / 35 % | 36 / 100 %, 100 / 100 % |

- **What still holds B down is known by name:** at 15 knots blend-50 at 1 degree, where the product is outside at Ncrit 9 (Re 5e5), and blend-25 at 2 degrees (Re 1e6, Ncrit 9), absent because the lines of the two sides do not meet, the jump that the CFD lens asked to see. A wing drag does not use Ncrit 9; at Ncrit 2 and 4 alone everything at 10 and 15 knots is held. At 20 knots it is the end of the range at Re 1e6: of the strips below it, 100 % is held.
- **So three things kept the owner's wing from a full check, and still do in part** (Verified for these three speeds): XFOIL that did not converge, now filled in part; one difference, blend-50 at 1 degree, Re 5e5 and Ncrit 9, where the estimate is outside; and the end of the judged range at Re 1e6, which a part of the wing passes at 20 knots. It is still agreement with XFOIL and not with water: see XS r8, where XFOIL and the estimate are both 8 % under two tunnels on another section.

**How it was run.** A first run was stopped after 35 minutes, because it held a slot of the machine too long; it left no result and none is used. The second went in four steps of 2 to 4.5 minutes with the points saved between them. Its limit for one XFOIL process was 30 seconds instead of 120; the tests above were made with it. The wing has 32 absent points when the drawn and
the fitted shape are counted apart; 16 were filled.

## 6. The list of the filled points (2026-12-31, asked by the read of record of GPT-6.3 Astra)

Section 4 promised the list, and the first commit of the result did not hold it. It is `filled-points.csv`: 207 rows, the 175 absent points of the grid (93 filled by a start, 15 between neighbours, 67 still absent) and the 32 of the wing (16 filled). Each row has the state before (absent) and after, the filled value, and in `found_by`:

- **by a start:** the four walks by name, each with its value or "not converged". Four points come from try 2, a fresh start with 1000 iterations, and not from a walk; section 5 counts them with the 93.
- **between neighbours:** the four neighbours with their distance and value, and beside them the value with 240 panels.
- **still absent:** the reason.

The estimate of the product stands beside each value, with the state that follows for that shape alone. `points.py audit` needs this file only: it makes each value again from its pieces by the rule of section 2, and each state from the two values. **All 207 rows hold** (Verified). A value with 0.5 % of drag or 0.003 of lift put on it is refused at all 124 filled points, and so is a turned state.

**What the audit cannot show.** The first run kept the number of walks and not their values, so the tries of the filled points were run a second time for this list, with the same binary and limits; the values are those of the first run. For 45 points only one of the four walks converged, so no second walk confirms them (section 5 names the verdicts that rest on one). The audit counts the four fresh starts of try 2 apart from them.
Another start might find another solution there; the reader says the same.

**Not in git** (local tables; the size in bytes and the SHA-256):

| Table | Bytes | SHA-256 |
|---|---|---|
| `grid.tsv`, all XFOIL points of XS r7 | 1,486,209 | `b6be0e1535036de5dc5f22fef78cdc1bf9c27379e05cc56f8c0fc2c792ec2c1d` |
| `wing.tsv`, XFOIL at the strips of the wing | 106,029 | `767061b161ae4b45cb5bb64cf77f0ca2a70792c13b0171c2aa5224802b4cfbc7` |
| `polars/product.tsv`, the estimate | 278,403 | `a488d1eac4eecd4b49b091f4f5615229d9880e23f8d30b1b2bdf5805ad5e3faa` |
| `wing/strips.tsv`, the strips | 16,334 | `e13d1a577d766ba6b4caca8736c139e0a9cad06ee231426eaa0c3c62ba718675` |
| `filled.tsv`, the fills as they were first written | 14,076 | `04071d19bf2d14568695c6fc8b8e6c39fb3d230ed493ec745e21b400e86d604a` |
