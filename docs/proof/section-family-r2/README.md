---
id: proof-section-family-r2
title: "A search for a pressure-recovery section that beats today's"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: FS r2
tags: [section, wave, recovery, search]
links:
  - { to: design-section-family-three-phase, rel: documents }
  - { to: proof-section-family-r1, rel: depends-on }
  - { to: proof-xs-r7-cambered-sections, rel: depends-on }
review-by: 2027-06-30
summary: >-
  The rule, the shapes and the size of a search for root, mid and tip sections with a designed
  pressure recovery, written and committed before the first shape was tried.
---

# A search for a pressure-recovery section

Sections 1 to 4 were committed before the first search. What changed later stands in section 5 with its reason. Every number here is ours unless it is said to be the rider's. Everything is by calculation, not validated.

## 1. The question

Is there a shape for the root and for the mid of this wing, with a designed pressure recovery, that beats today's section at an equal edge of 0.40 mm by more than the project can tell? "No" is an answer if it is proven. The tip is judged by the order of stall and by thickness only.

Loads, chords and Reynolds numbers are those of the design (lattice B: root cl 0.924/0.426/0.254 and mid 0.913/0.403/0.226 at 10/15/20 kn).

## 2. The rule

The rule is [rule.py](rule.py). It gives one word for each shape, with the reason. Its 35 planted cases run with `py -3.15 docs/proof/section-family-r2/rule.py`.

It takes the acceptance rule of the [design](../../design/section-family-three-phase.md) as it is:

- **Drag** at 54 conditions: 10/15/20 kn, Re x 0.8/1/1.2, Ncrit 2 and 4, cl -0.1/0/+0.1. Three values at each: the fast method (NeuralFoil of the product), XFOIL clean, XFOIL tripped at 5 % chord on both faces. *Gain*: every one of the 162 values saves more than 6 %, and the saving is larger than the gap between the methods. *Tie*: every one is within 6 %. *Loss*: every one costs more than 6 %. Else *cannot tell*. The ranking number is the worst ratio at each speed, weighted 0.4/0.4/0.2.
- **Refused** when: fit error over 0.00065 chord; confidence under 0.90; moment over 0.08 or its range over 0.02; suction margin at 20 kn under 1.15 when steady or under 1.00 in a short excursion (changed, see section 5); reversed flow on a face in the drop; thickness under 11.8/10.2/8.4 %; edge not 0.40 mm; root greatest lift under 1.30, or more than 10 % of it lost one degree later.

The design leaves four things open. They are set here:

- **More greatest lift** is a gain when it is more than 0.10 and more than 6 % at 10 kn, at Ncrit 2 and 4, in all three values.
- **More thickness at equal drag** is a gain when the section is at least 6 % thicker and the ranking number is at most 1.02.
- The outline's bending inertia may not be less than today's. At 90 % chord the root and the mid are at least 0.8 mm thick.
- A gain in one thing with a loss in another is *cannot tell*. It goes to a person.

**Missing points.** One XFOIL process walks up in angle in steps of 0.25 degrees; a value at a wanted cl is taken between two converged angles at most 0.5 degrees apart. If it is missing: a walk down, then a walk in steps of 0.1 degrees. What is still missing is missing, and a missing value can never give a gain. For the last three shapes walk up and walk down must agree within 0.02 in cl and 3 % in Cd, else the point is missing.

**Today's sections** have Cp -1.638 (root) and -1.718 (mid) at cl -0.10 in run C of round one: margins of 1.11 and 1.06 in the drop. The first form of this rule refused them; the changed one does not. A shape with only a better margin is reported by its number and not as a gain. Above 20 kn the margin of today's root in the drop is gone: about 0.92 at 22 kn.

## 3. The shapes

Each shape is two curves of degree five with 11 control points a side, the form that FoilDSL holds, with the knots and chord positions of `cfdw-surf-118`. The 18 free heights are the search. So the shape that is judged is the shape that is stored; the only fit error is that of the fast method, and it is stated.

1. **Prescribed recovery.** 48 seeds a zone. A small inverse on the product's panel method solves for the heights that give a chosen speed on the upper face: level to the onset (30, 40, 50, 60 % chord), then a recovery that is straight, mildly concave or strongly concave (steep early, flat aft), with little or more load aft, at the lift of 10 kn or of 15 kn. This follows the published idea of Eppler. No published coordinates are used.
2. **Free search.** From today's section, the trial shape of round one and the best seeds, an evolution strategy with a full covariance moves the 18 heights. Three aims a zone: least drag (600 shapes), greatest lift (300), thickness at equal drag (300). The aims carry the refusals of the rule as penalties.
3. **Next tier.** The best twenty a zone (ten, five and five, no two closer than 0.05 % chord rms) go to XFOIL, at 18 conditions, clean and tripped, and to the greatest lift. The best three go through the full rule.
4. **A second search inside XFOIL,** 400 shapes for root and for mid, because the fast method knows no trip. Two aims, 200 each: least tripped drag alone, and least worst of clean and tripped. The first is a bound: if the best shape for tripped drag alone does not save 6 %, no shape of this family that this search can find meets the rule.

Every tried shape is kept in a table with its numbers. The report states how many were tried and why the best that failed did.

## 4. The plants

- A hidden shape that gets a bonus of 7 % in the fast method, fading with distance: the free search finds at least 6 %.
- Today's section fitted again: every drag value within 2 % and no gain.
- A shape made to exploit the fast method (thin nose, strong load aft, confidence under 0.90): refused.

## 5. What changed after the rule was committed

**2026-12-31, 21:50 UTC, before any free search: the floor of the suction margin.** The first form (commit `bbda035af`) asked for 1.15 at the surface in every excursion, as the design does. Source of the change: the hydrodynamics lens, passed on by the Coordinator (Inferred, ours). Now:

- *steady* points, 1.15 with the cavitation number at the depth of the brief: trim (new) and the bank of 30 degrees. The brief names no depth. `assume:` 0.40 m, the default of the product's surf preset, so 1.895 at 20 kn. A smaller depth makes the floor stricter.
- *short excursions*, 1.00 with the surface value 1.821: cl 0, -0.05 and -0.10, trim -2 and +4.4 degrees. The lens spoke of the drop; the pitch and the crossing are short too, so they are counted here.

When it changed, 144 prescribed shapes had been scored in the fast method and none in XFOIL. `search.py rejudge` scores them again and names each shape whose margin passes only by the change. The result stands in section 6.

**The same time: a fourth aim for the root,** "calm", 300 shapes: the largest margin in the short excursions at no more than 4 % more drag in the fast method. It shows what a rounder nose gives and costs. It is a trade to show, and no gain by the rule.

## 6. Results

### 6.1 What the search can and cannot say (written before any shape was ranked)

**The free search is not shown able to find a gain of the size asked for. Its "no gain" is "cannot tell", not "no".** The reason is a plant that was badly made, see below.

The plant of section 4 hides a bonus of 7 % in the fast method. It must be found to 6 % (Rulings 446 and 447: the 6 % does not move, and the size is fixed on the plant alone).

| Size for the plant | Reached, of the hidden 7 % |
|---|---|
| 1 start, 600 shapes (as first run) | 2.8 % |
| 5 starts of 2,400 shapes | 3.86 % |
| 10 starts of 4,800 shapes | 3.86 % |

The two larger sizes were committed (`12cd3b245`) before they ran. Neither finds it, so the free search is not repeated.

**Why it stops: the plant could not be reached. This is a fault of the plant, not a measured weakness of the search.** The planted shape can be built, keeps every limit and draws no penalty. But it is a poor shape: without the bonus it has 15.9 % more drag than today in the function that the search makes small, and with the whole 7 % it still has 7.8 % more. So the plant never was a gain, and a search that makes drag small is right to leave it (`plant_wall.py`):

| Shape | Bonus | Value that the search makes small (today without bonus = 1) |
|---|---|---|
| the planted shape | 7.00 % | 1.078 |
| the nearest of the 48,000 tried | 3.86 % | 1.068 |
| today | 2.00 % | 0.980 |
| the best of the 48,000 tried | 0.00 % | 0.933 |

On the straight line from today to the planted shape the value rises all the way. Inferred: no point with 6 % of the bonus lies below the best tried, as it would need a drag without bonus near today where the planted shape has 15.9 % more.

**So the search is neither shown weak nor shown able.** No fair plant of a 7 % gain has been run: one would put the planted shape where, with its bonus, it beats today. Until such a plant is found, "no gain" from the free search stays **cannot tell**. The 6 % and the rule are unchanged.

**Read before the sizes were written:** the log of the first free search, with the best shape of each of its nine runs in the fast method (drag ratio, lift, margins), soon after 15:28:56 UTC on 2027-01-01. The sizes were written after that. No shape had been ranked in XFOIL or judged by the rule.

**The exploiting shape.** As first built its confidence was 0.908: refused for moment and suction, and the floor of 0.90 was not tested. Made harder by a quarter, its confidence is 0.360 and it is refused for that too.

**The XFOIL self-test is red at one point of 50:** root, natural transition, 10 kn, Re x 1.2, Ncrit 4, cl -0.1. The walk in angle gives Cd 0.008418, the direct request of round one 0.008220: 2.4 % against the 1 % of the test. The other points of the four checks are within 1 %.

**The run that crashed.** `rejudge()` stopped at a tip shape without two fast drag values. It now says "cannot tell" for such a shape (mend by Grok 4.7, checked and cut down by Claude Sonnet 5.6; `test_rejudge.py`). On the 153 recorded shapes, 147 have every answer and give the same records and values as the code before.

**The floor of the suction margin (section 5).** Passing by the changed rule only: 26 of 51 shapes for the root, 26 of 51 for the mid, none for the tip (6 cannot tell). No prescribed shape saved 6 % drag or gained 0.10 lift in the fast method.

### 6.2 A limit of the whole study: no drag gain that leans on 20 kn can be more than "cannot tell"

The rule (`rule.py`, lines 171 and 172) calls a drag gain only when the record says that 20 kn lies inside the range that is held. **Nothing in the study sets that, because nobody has the evidence.** So every gain in drag ends as "cannot tell" today. Gains in greatest lift and in thickness are not touched. The rule stays.

| Zone | Chord | Re at 10 kn | at 15 kn | at 20 kn |
|---|---|---|---|---|
| root | 115 mm | 590,000 | 885,000 | 1,180,000 |
| mid | 92.3 mm | 473,000 | 710,000 | 947,000 |
| tip | 20 mm | 103,000 | 154,000 | 205,000 |

The grid takes each Re times 0.8, 1 and 1.2. What "checked" means has two answers, and neither is a check of these shapes:

- **Against XFOIL:** the product calls 50,000 to 1,000,000 checked (`src/CfdWorkbench.Core/WingDesign/WingBriefCompiler.cs` lines 13 and 14), an agreement with XFOIL on NACA 0012 (`docs/design/section-reynolds-range.md` line 247). Root and mid at 10 kn and mid at 15 kn lie inside with their factors; root at 15 kn lies inside except with the factor 1.2 (1,060,000).
- **Against measurements:** drag could be judged only at Re 200,000, one section (Eppler 387) in air, and there the estimate was outside the uncertainty, 8 % under both tunnels, with XFOIL the same (`docs/proof/xs-r8-measured-sections/README.md` lines 15, 91 and 139); no verdict at Re 300,000 (line 139); nothing near 1,000,000 was judged (line 157). XS r9 and r10 are about lift. **So no Reynolds number of the root or the mid lies in a range where our drag is confirmed by measurement.** A person may read the 10 and 15 kn figures as agreement of two computations, no more.

### 6.3 The fair plant, before it runs (Ruling 449)

The first planted shape was never a gain (6.1). One fair plant follows (its result is 6.6): its target must be a gain by the **full** rule with its bonus on it, with `held` set **for the plant alone**, before it is planted. It is run once, 5 starts of 2,400 shapes. Not found to 6 %: the study says that it cannot answer.

**A caution, written before the run:** a target that is no worse than today without the bonus has about 0.930 with it, and the search already finds shapes at 0.933 without any bonus. A miss can then mean that little pulls the search to the target, and not only that the search is weak.

**The three shapes noticed in the plant runs** are judged in their own list (`noticed.py`). They are no result of the search.

### 6.4 Which shapes went to the whole rule (written before any word of the rule was read)

Section 3 sends the best three of each zone to the whole rule. **More were sent, and the choice was made after the table of the top twenty had been seen.** By drag ratio alone no shape for thickness or for lift would have been judged.

| Zone | By drag, as section 3 promised (reported on their own) | Added by route |
|---|---|---|
| root | `drag-20-7`, `drag-21-15`, `drag-16-18` | thickness: `thick-12-14`; lift: `lift-11-9` |
| mid | `drag-24-17`, `drag-15-1`, `drag-22-6` | thickness: `thick-8-10`; lift: `lift-11-5` |
| tip (drag not judged) | none | lift: `lift-8-14`, `lift-9-7`, `lift-12-22`; thickness: `thick-12-23` |

**So a gain by thickness or by lift among the added shapes is a candidate from one look among many.** It was chosen on the same numbers that would judge it, and must be confirmed by a check that it was not chosen on.

### 6.5 What the rule said

**No gain.** Of 14 new shapes judged by the whole rule: 0 gain, 0 tie, 8 cannot tell, 6 loss. By calculation, not validated. The picture is [picture.svg](picture.svg) (`picture.py`).

**The three best by drag of each zone, on their own, as section 3 promised.** Savings are against today, least to most over Re, Ncrit and cl; "natural" is both methods with free transition.

| Shape | Word | Weighted ratio | Natural, 10 kn | Natural, 15 kn | Tripped, 10 and 15 kn |
|---|---|---|---|---|---|
| root `drag-20-7` | cannot tell | 1.005 | +2.2 to +18.4 % | +0.9 to +5.4 % | -0.2 to -0.1 % |
| root `drag-21-15` | cannot tell (2 points missing) | not known | -1.4 to +7.0 % | +4.0 to +9.4 % | -0.5 to +0.1 % |
| root `drag-16-18` | cannot tell | 1.002 | -0.0 to +7.5 % | +3.1 to +5.8 % | -0.3 to +0.0 % |
| mid `drag-24-17` | loss: suction margin in the drop 0.97 | 1.004 | +0.4 to +6.9 % | +4.1 to +6.5 % | -0.1 to +1.4 % |
| mid `drag-15-1` | cannot tell | 1.016 | -3.0 to +2.4 % | +6.3 to +9.0 % | -0.4 to +0.7 % |
| mid `drag-22-6` | cannot tell | 1.014 | -2.2 to +3.8 % | +5.0 to +8.6 % | -0.4 to +1.8 % |

**Material savings need free transition.** With the nose tripped the root and mid shapes of the search save at most 1.8 %. The second search inside XFOIL (216 shapes an aim, root and mid) found at most 0.6 % less tripped drag at its best. So for what this search found, a drag gain by the rule is out of reach.

**Closest to a gain, and why it failed.**

- root `thick-12-14`: 7.3 % thicker, at a drag ratio of 1.027 where the rule allows 1.02. Also cannot tell: one greatest lift is missing.
- mid `thick-8-10`: 9.1 % thicker, at 1.029.
- tip `lift-8-14`: 0.40 to 0.43 more greatest lift, refused for reversed flow in the drop. The other three tip shapes are refused too. **Today's tip itself is refused by the rule** (suction margin 0.72 at trim +4.4 degrees), and 12 of its 36 XFOIL drags of the first grid are missing.

**The null refit does not hold in the root.** One of its points has no walk down and is missing, and among the other 161 the two roads to today's own section differ by up to 2.35 %, over the 2 % of the rule. So no root shape could have been more than cannot tell. In the mid it holds. In the tip it is missing.

**The three shapes noticed in the plant runs** are judged in their own list (`noticed.py`). They are no result of the search.

### 6.4 Which shapes went to the whole rule (written before any word of the rule was read)

Section 3 sends the best three of each zone to the whole rule. **More were sent, and the choice was made after the table of the top twenty had been seen.** By drag ratio alone no shape for thickness or for lift would have been judged.

| Zone | By drag, as section 3 promised (reported on their own) | Added by route |
|---|---|---|
| root | `drag-20-7`, `drag-21-15`, `drag-16-18` | thickness: `thick-12-14`; lift: `lift-11-9` |
| mid | `drag-24-17`, `drag-15-1`, `drag-22-6` | thickness: `thick-8-10`; lift: `lift-11-5` |
| tip (drag not judged) | none | lift: `lift-8-14`, `lift-9-7`, `lift-12-22`; thickness: `thick-12-23` |

**So a gain by thickness or by lift among the added shapes is a candidate from one look among many.** It was chosen on the same numbers that would judge it, and must be confirmed by a check that it was not chosen on.

### 6.5 What the rule said

**No gain.** Of 14 new shapes judged by the whole rule: 0 gain, 0 tie, 8 cannot tell, 6 loss. By calculation, not validated. The picture is [picture.svg](picture.svg) (`picture.py`).

**The three best by drag of each zone, on their own, as section 3 promised.** Savings are against today, least to most over Re, Ncrit and cl; "natural" is both methods with free transition.

| Shape | Word | Weighted ratio | Natural, 10 kn | Natural, 15 kn | Tripped, 10 and 15 kn |
|---|---|---|---|---|---|
| root `drag-20-7` | cannot tell | 1.005 | +2.2 to +18.4 % | +0.9 to +5.4 % | -0.2 to -0.1 % |
| root `drag-21-15` | cannot tell (2 points missing) | not known | -1.4 to +7.0 % | +4.0 to +9.4 % | -0.5 to +0.1 % |
| root `drag-16-18` | cannot tell | 1.002 | -0.0 to +7.5 % | +3.1 to +5.8 % | -0.3 to +0.0 % |
| mid `drag-24-17` | loss: suction margin in the drop 0.97 | 1.004 | +0.4 to +6.9 % | +4.1 to +6.5 % | -0.1 to +1.4 % |
| mid `drag-15-1` | cannot tell | 1.016 | -3.0 to +2.4 % | +6.3 to +9.0 % | -0.4 to +0.7 % |
| mid `drag-22-6` | cannot tell | 1.014 | -2.2 to +3.8 % | +5.0 to +8.6 % | -0.4 to +1.8 % |

**Material savings need free transition.** With the nose tripped the root and mid shapes of the search save at most 1.8 %. The second search inside XFOIL (216 shapes an aim, root and mid) found at most 0.6 % less tripped drag at its best. So for what this search found, a drag gain by the rule is out of reach.

**Closest to a gain, and why it failed.**

- root `thick-12-14`: 7.3 % thicker, at a drag ratio of 1.027 where the rule allows 1.02. Also cannot tell: one greatest lift is missing.
- mid `thick-8-10`: 9.1 % thicker, at 1.029.
- tip `lift-8-14`: 0.40 to 0.43 more greatest lift, refused for reversed flow in the drop. The other three tip shapes are refused too. **Today's tip itself is refused by the rule** (suction margin 0.72 at trim +4.4 degrees), and 12 of its 36 XFOIL drags of the first grid are missing.

**The null refit stops in the root** (2.3 % against 2 %, one clean drag at 10 kn between the two roads to today's own section). So no root shape could have been more than cannot tell (`plant_full_rule.py`). In the mid it holds. In the tip it is missing.

**The three shapes noticed in the plant runs** (own list, no result of the search; `noticed.py`). In the fast method they save 6.7 % by the weighted figure; all sit on the limits (fit 0.00064 to 0.00065 of 0.00065, short margin 1.000 to 1.003 of 1.00, greatest lift 0.05 under today), confidence 0.97. By the whole rule all three are **refused** for the suction margin in the drop (0.979 to 0.990 against 1.00), and with the nose tripped they cost up to 1.8 % more drag.

**Three of the shapes as files:** [shapes-judged](shapes-judged) (root `drag-16-18` and `thick-12-14`, mid `drag-15-1`; chord 1, edge 0.40 mm). None is a gain.

**Shapes tried:** 144 prescribed and 3,384 of the free search in the fast method, 864 of the second search inside XFOIL. Six prescribed tip shapes have no fast drag ratio (cannot tell). The planted runs are not counted.

## 7. What could decide

- **A Spalart-Allmaras RANS without a transition model cannot.** It is turbulent from the nose, so it can check the tripped drag, the pressure and separation in the drop and roughly the greatest lift. The savings found here exist only with laminar flow, which it does not have. Inferred.
- **A RANS with a transition model** (for example k-omega SST with the Langtry-Menter model), on a mesh shown fine enough and with the turbulence of the water stated, would be a third opinion on the natural drag. It would not be a measurement. Inferred.
- **A water tunnel or tow test** of today's root against one of these shapes, at equal finish, is what could decide. A 7 % difference needs an uncertainty under about 3 %; whether a tunnel that can be had reaches that was not looked into.

### 6.6 The fair plant, run once (Ruling 449)

**Found: 6.81 % of the hidden 7 % (needs 6 %).** At 5 starts of 2,400 shapes the search is shown able to find a gain of this size. Every start reached 6.69 % or more.

- **Where:** the mid, not the root, because the root cannot hold a plant (6.5). The target is `fair-1`, the first draw taken up; with 7 % off it is a gain by the full rule (6.6 to 12.7 %), `held` set for the plant alone.
- **What it shows, and no more:** with its bonus the planted place was by far the lowest value met (about 0.91), and every start ran to it. This shows that the search finds a gain that is clearly the best, in the mid, for drag, in the fast method. It says nothing of a gain that has a near rival, of the other zones, or of lift and thickness.
- **The free search of section 6 was smaller than this size** (300 or 600 shapes a run), so its "no gain" stays **cannot tell**. A repeat at 5 x 2,400 would now mean something. It was not started.
- **What a repeat could at most say, by the rule as it stands:** in drag nothing better than cannot tell, in any zone (6.2); in the root nothing better than cannot tell at all (the null refit); in the tip the same (its null refit is missing). Only a gain in greatest lift or in thickness in the mid could be called a gain.

## 8. After the read of another model (GPT-6.2 Sol, 2027-01-01)

**Changed, after the search and its first verdicts:**

- `rule.py`: one gate at the front of `judge()`. A value that the rule reads and that is not a finite number gives cannot tell, with its name. Before, a missing fit gave tie, a baseline thickness that was not a number gave a thickness gain, and None raised. 111 rows (each field; not a number, None, infinite; each side) failed first.
- `xfoil_tier.py`: where both directions are asked, a point without a walk down in angle is missing; the finer walk up no longer stands for it. **This hits 5 of the 3,491 recorded XFOIL drag values of the whole rule**; no other value changed.
- The recorded shapes were judged again. **No word changed:** 14 shapes of the search, 8 cannot tell and 6 loss; the three noticed shapes, loss; `fair-1` with its bonus, gain. The null refit of the root now reads "missing" and `drag-21-15` has no weighted ratio.

**The records behind the verdicts** are in [verdicts.json](verdicts.json): every value that the rule read for each judged shape, for today and the refits, and what the plants reached. `py -3.15 docs/proof/section-family-r2/verdicts.py` prints the counts, the table of 6.5 and the plant figures from it alone.

**Said more exactly:**

- The first tier of the tip was split 10 shapes for lift and 10 for thickness (root and mid: 10 for drag, 5 for lift, 5 for thickness).
- Section 1 speaks of the order of stall in the tip. **The code judges the greatest lift** of the section, not the order in which parts of the wing stall.
- Material savings of drag need free transition; tripped savings go up to 1.8 %.

**The tip and the wave crossing** (the hydrodynamics lens). The rule adds the whole 4.4 degrees of a wave crossing (0.8 m/s at 20 kn; this is not the drop) to the two-dimensional section, without downwash. So today's tip is refused too strictly: its suction margin there is 0.72, while its steady margin is above 4 (4.3 in the bank, 4.5 at trim). The check that would settle it is the lattice and panel screen of the product, at 80 to 98 % of the span. It was not run.
