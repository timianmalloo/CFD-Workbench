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

The rule is [rule.py](rule.py). It gives one word for each shape, with the reason. Its 33 planted cases run with `py -3.15 docs/proof/section-family-r2/rule.py`.

It takes the acceptance rule of the [design](../../design/section-family-three-phase.md) as it is:

- **Drag** at 54 conditions: 10/15/20 kn, Re x 0.8/1/1.2, Ncrit 2 and 4, cl -0.1/0/+0.1. Three values at each: the fast method (NeuralFoil of the product), XFOIL clean, XFOIL tripped at 5 % chord on both faces. *Gain*: every one of the 162 values saves more than 6 %, and the saving is larger than the gap between the methods. *Tie*: every one is within 6 %. *Loss*: every one costs more than 6 %. Else *cannot tell*. The ranking number is the worst ratio at each speed, weighted 0.4/0.4/0.2.
- **Refused** when: fit error over 0.00065 chord; confidence under 0.90; moment over 0.08 or its range over 0.02; suction margin under 1.15 at 20 kn at cl 0, -0.05, -0.10, at the trim angle -2 and +4.4 degrees, or at 30 degrees of bank; reversed flow on a face in the drop; thickness under 11.8/10.2/8.4 %; edge not 0.40 mm; root greatest lift under 1.30, or more than 10 % of it lost one degree later.

The design leaves four things open. They are set here:

- **More greatest lift** is a gain when it is more than 0.10 and more than 6 % at 10 kn, at Ncrit 2 and 4, in all three values.
- **More thickness at equal drag** is a gain when the section is at least 6 % thicker and the ranking number is at most 1.02.
- The outline's bending inertia may not be less than today's. At 90 % chord the root and the mid are at least 0.8 mm thick.
- A gain in one thing with a loss in another is *cannot tell*. It goes to a person.

**Missing points.** One XFOIL process walks up in angle in steps of 0.25 degrees; a value at a wanted cl is taken between two converged angles at most 0.5 degrees apart. If it is missing: a walk down, then a walk in steps of 0.1 degrees. What is still missing is missing, and a missing value can never give a gain. For the last three shapes walk up and walk down must agree within 0.02 in cl and 3 % in Cd, else the point is missing.

**Today's root is refused by this rule too.** Run C of round one has Cp -1.638 at cl -0.10, a margin of 1.11 under the 1.15. It is the measure for the comparison, not a candidate. A shape that only repairs this margin is reported by its number and not as a gain.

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
