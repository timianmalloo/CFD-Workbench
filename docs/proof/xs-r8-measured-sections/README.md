---
id: proof-xs-r8-measured-sections
title: "XS r8 (draft rule): the section estimate against measured lift and drag of two cambered sections"
type: proof-pack
status: draft
owner: "@timianmalloo"
phase: eight waves, XS r8 (proposed; no ruling yet)
tags: [neuralfoil, wind-tunnel, water-tunnel, section-drag, cambered-section, validation]
links:
  - { to: proof-xs-r7-measured-data, rel: depends-on }
  - { to: proof-xs-r7-cambered-sections, rel: depends-on }
review-by: "2027-06-30"
summary: >-
  A draft of the rule for a first comparison of the section estimate with measurements: Eppler 387 in two low-turbulence tunnels for lift and
  drag, and NACA 4412 in water for lift alone. Nothing was run. It binds nothing until it is ruled, read by both lenses and committed.
---

# XS r8, draft rule: the section estimate against measurements

**A draft. Nothing was run, and it needs a ruling and the reads of the CFD and hydrodynamics lenses.** Its author has seen the measured tables, and has seen
no estimate and no XFOIL value for the Eppler 387. The author has seen the estimate for the catalog NACA 4412, but not beside the water data.

## 1. The question

Is the lift and the drag that the product gives for a cambered section inside what two good tunnels measured? XS r7 could not ask this: XFOIL trained the network.

## 2. The data

| Set | Used for | Reynolds numbers | Shape |
|---|---|---|---|
| **A1** Eppler 387, NREL/SR-500-34515, clean, appendix B | lift and drag | 2e5 and 3e5 counted; 1e5, 3.5e5, 4.6e5 and 5e5 shown | the contour as built, "E387 (E)", appendix A |
| **A2** Eppler 387, NASA TM-4062, table B1, rising angle, no tape | lift and drag | 2e5 and 3e5 counted; 1e5 shown | measured contour, table I; its edge is thickened to 0.01 in. on a 6 in. chord |
| **B** NACA 4412 in water, Caltech 47-5, table IA | lift alone | 0.80e6, 1.09e6 and 1.31e6 | the catalog section, 12 % |

Both reports print Re 1e5, but there a separation bubble rules the drag and A1 states 3 % for the spanwise spread alone; it is shown. Only A1 has tables above 3e5.
Each table is typed from the page image by one session and typed again by another. The two must be equal before anything is computed. Points with no printed drag are left out by name.

## 3. The estimate

`CstFit.Fit` and `NeuralFoilPolarSource.Evaluate` of the product, on each model's own contour, at the printed Re and angle. The largest residual of each fit is printed. **Ncrit 9 counts**, named now:
both tunnels stand near 0.1 % turbulence, the edge of Mack's relation. 7 and 11 are shown, and so are 2 and 4, which the product reports. For B the turbulence of the tunnel is called high with no number, so
Ncrit 2, 4 and 9 are all computed, and the lift must hold at all three. XFOIL on the same contours is shown and decides nothing.

## 4. The rule

**First step, tunnels alone, before any estimate is computed.** At each counted Re, both drags are read by straight lines between points at lift 0.2, 0.3 to 1.0. The difference of the tunnels, ln(Cd A1 / Cd A2), is
committed as a table. A lift value where they differ by more than 0.05 is **undecided**, whatever the estimate says. If more than half of the 18 values are undecided, drag has no verdict and the study ends for drag.

**Drag** is compared at equal lift, so that an error of the angle does not enter as drag. The estimate *agrees* at a lift value when |ln(Cd estimate / Cd measured)| ≤ 0.05 against both tunnels, each with its own contour.

**Lift** is compared at equal angle, from -2 to 6 degrees: |ΔCl| ≤ 0.03 against both tunnels; for B, ≤ 0.04.

- *Why 0.05.* A1 states under 1 %, 1.5 % and about 1.5 % for its drag: 2.3 % together (calculated, root of the squares). A2 states about 0.0002, which is 2 % at a drag of 0.01. With 3 % for the estimate itself this gives
  about 0.04; 0.05 leaves a margin. 3 % would ask more of the estimate than the measurements can show.
- *Why 0.03 and 0.04.* A1 states 1.5 % in lift and 0.08 degrees: about 0.017 at lift 1. B corrects its lift by 2 to 3 % for the walls, and it repeats within 0.013.

| Outcome for A drag, at each Re | Words |
|---|---|
| Agrees at every decided lift value | "Agrees with two tunnels within 5 % for the Eppler 387, Re …, lift … to …, at low turbulence" |
| Agrees at some | The same, for the unbroken lift ranges of three values or more; the others are named with sign and size |
| Neither | "Does not agree"; the mean difference and its sign are given |

Lift has its own line for A and for B. **No outcome says "validated"**: two sections at low turbulence are not the sections, the water or the Reynolds numbers of the wing.

## 5. The judge, and what stops the study

Before the first estimate the judge must refuse three planted faults, with a tunnel table standing in for the estimate: a drag 10 % off, an angle 0.5 degrees off in lift, and the table of Re 2e5 judged as 3e5. Afterwards nothing changes: no limit, no Ncrit, no contour, no
dropped point. A fit residual above the product's limit of 6.5e-4 chords ends set A or B, by name.

## 6. What it can and cannot do

It can show a bias that XFOIL and the network share. It cannot judge the drag at Ncrit 2 and 4, above Re 3e5 with two tunnels, or a cfdw section. No label, rank or drag changes; the result goes to the Owner. Cost: two tables typed twice, seconds of computing, no solver, nothing bought.

**Open for the lenses:** the limit of 0.05; Ncrit 9 as the counted value; whether 3.5e5 to 5e5 may count with one tunnel.
