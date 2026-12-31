---
id: proof-xs-r8-measured-sections
title: "XS r8: the section estimate against measured lift and drag of two cambered sections"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r8 (Ruling 431, part D4)
tags: [neuralfoil, wind-tunnel, water-tunnel, section-drag, cambered-section, uncertainty]
links:
  - { to: rulings, rel: implements }
  - { to: proof-xs-r7-measured-data, rel: depends-on }
  - { to: proof-xs-r7-cambered-sections, rel: depends-on }
review-by: "2027-06-30"
summary: >-
  The section estimate against measurements, by a rule committed first. Eppler 387 in air at Re 2e5: the drag is outside the uncertainty, 8 % under two tunnels, and XFOIL misses by the same. NACA 4412 in water: the lift of the section estimate is outside,
  too high by 9 to 18 % at 4 degrees and Re 1.09e6 (Ncrit 2 to 9); the lift of a wing comes from the lattice and not from this estimate. Lift in air and drag at Re 3e5 have no verdict, because the tunnels differ too much.
---

# XS r8: the section estimate against measurements

Ruling 431 (part D4) orders the study. The CFD lens cleared this rule with four changes, and the text holds them: lift points that are too wide to decide, how the tables are interpolated, the words for the water data, and Re 0.80e6 as shown only.
No table was typed and nothing was run before that. From here the rule changes only to correct a fact.

## 1. The question, and how independent the data are

Does the product give the lift and the drag that were measured on a cambered section? XS r7 could not ask this, because XFOIL trained the network. The sources, opened on 2026-12-30:

- **The network saw no measurement in training** (Verified in its paper, arXiv 2503.16323, section III.E): it learned from 7.9 million XFOIL results on random mixtures of a database of 2,174 airfoils. **The Eppler 387 is in that database** as it stands today
  (`e387.dat` in AeroSandbox); that it was there at the time of training is Inferred. So its shape is no new shape for the network.
- **XFOIL was first shown on this section and this tunnel** (Verified: Drela, 1989, section 3.4 and figure 6, XFOIL 5.4, Re 6e4, 1e5 and 2e5, Ncrit 9 and 12, against Langley data that he cites as AIAA-88-6070). Whether its formulas were adjusted to those data is not said on the
  pages that were read. So the Langley set is **not an independent test of XFOIL**, nor of what the network learned from it. A pass there is weaker evidence than it looks; Re 3e5 is not in his figure, and the Illinois set came 15 years later.
- **What the author has seen:** both measured tables, and that figure, where XFOIL at Re 2e5 lies close to the measured drag. No estimate of the product and no XFOIL 6.99 value for the Eppler 387.

## 2. The data and the estimate

| Set | For | Counted | Shape |
|---|---|---|---|
| **A1** Eppler 387, Illinois, NREL/SR-500-34515, clean, appendix B | lift, drag | Re 2e5 and 3e5; 1e5, 3.5e5, 4.6e5 and 5e5 shown | as built, "E387 (E)", appendix A |
| **A2** Eppler 387, Langley, NASA TM-4062, table B1, rising angle, no tape | lift, drag | Re 2e5 and 3e5; 1e5 shown | measured contour, table I |
| **B** NACA 4412 **in water**, Caltech report 47-5, table IA | lift alone | Re 1.09e6 and 1.31e6; 0.80e6 shown, because the author of the report trusts his two lowest speeds less (gaps at the ends of the model) | the catalog section, 12 % |

Re 1e5 is shown only: a separation bubble rules the drag there. Each table is typed from the page image twice, by two sessions, and must be equal. The estimate is the product's own (`CstFit.Fit`, `NeuralFoilPolarSource.Evaluate`) on each model's contour, at the printed Re.
**Ncrit 9 counts for A**, named now, for tunnels near 0.1 % turbulence; 7 and 11 are shown, and 2 and 4, which a wing drag uses. For B the turbulence is called high, with no number: the lift is computed at 2, 4 and 9 and must pass at all three. A fit residual above 6.5e-4 chords ends the set, by name. **The residual is taken at the measured points** (the CFD lens, before any estimate; section 5.2). For the Langley set alone, by name, the probe goes round the limit of the product, which looks between the points too.

## 3. The rule

**A point passes when the difference lies within the combined uncertainty U of the measurement**, both tunnels and the reading of the source included. No allowance is made for the estimate.

- **Drag**, at equal lift, for Cl 0.2, 0.3 to 1.0. Tables are interpolated linearly in Cl between neighbouring rows, never beyond them. For each tunnel e = ln(Cd estimate / Cd measured), on its own contour; E is the mean of the two. **U² = (u₁² + u₂²) / 4 + (Δ / 2)² + r².**
  u₁ = 2.3 % (A1 states under 1 %, 1.5 % and about 1.5 %; root of the squares). u₂ = 0.00026 / Cd at Re 2e5 and 0.00022 / Cd at 3e5 (A2, table A1, given at 4 degrees and used for all angles: `assume:`). Δ = ln(Cd A1 / Cd A2).
  r = 0.00005 / Cd, half of the last printed digit. If the tunnels agree, U is about 1.6 %; at Δ = 5 % it is about 3 % (calculated).
- **Lift**, at equal angle, -2 to 6 degrees by 1. E and U in the same way. u₁ = root of (1.5 % of Cl)² and (0.08 degrees × 0.11 per degree)². u₂ = 0.001 (A2, table A1); it states no uncertainty of its angle, and that is written beside each result. For B: U² = (2.5 % of Cl)² + 0.013². That is its
  wall correction and the spread of its repeats. The source states no uncertainty, and the words of a pass say so.
- **A1 lift.** The lift of the drag run counts, for lift and for drag at equal lift: the report corrects it with the measured drag, while the lift run assumes Cd 0.04 and overcorrects in the low-drag range (page 27). The lift run, rising angle, is a repeat. Its difference d at equal angle enters U as
  (d / 2)². A lift point with |d| over 0.02 is undecided. Chosen on the report's words, before any estimate. (Text of the CFD lens, added after the tables were committed.)
- **Too wide to decide.** A drag point with |Δ| over 0.05 is *undecided*. A lift point with |Δ| over 0.02 is undecided. A wide disagreement of the tunnels may not make a pass easier. If more than half of the points of a Re are undecided, that Re has no verdict.
- **Order.** Δ and U are computed and committed first, from the tables alone. Only then is the estimate computed.

| Outcome, for each set, quantity and Re | Words, and nothing more |
|---|---|
| Every decided point passes | "Within the uncertainty of the measurement, for Eppler 387, in air, at Ncrit 9", with Re and the range of lift, and: "the product itself refuses this contour as drawn (6.7e-4 between measured points)", for the Langley contour. For B: "Lift within 2.5 % and 0.013 of the measurement, for NACA 4412, in water; the source states no uncertainty." |
| Some pass | The same for unbroken ranges of three points or more; every other point with its sign and size |
| None | "Outside the uncertainty of the measurement", with the mean difference and its sign |

**No outcome says "validated" or "checked".** XFOIL 6.99 on the same contours is shown and decides nothing; it tells whether a miss belongs to the network or to XFOIL.

## 4. The judge, and the limits of the study

Before the estimate is computed the judge must refuse three planted faults, with a tunnel table in the place of the estimate: the drag 10 % off, the angle 0.5 degrees off, and the Re 3e5 table judged as 2e5. Afterwards no limit, Ncrit, contour or point changes.

It cannot judge the drag at Ncrit 2 and 4, any drag in water, Re above 3e5 with two tunnels, or a cfdw section. No label, rank or drag of the product changes; the result goes to the Owner. Cost: tables typed twice and seconds of computing, no solver, nothing bought.

**Sources beyond `measured-data.md`:** Drela 1989, `http://web.mit.edu/drela/Public/papers/xfoil_sv.pdf` (pages 7 to 9 and 12, as images); Sharpe and Hansman, `https://arxiv.org/pdf/2503.16323`.

## 5. The tunnels alone (committed before any estimate was computed)

`measured.csv` and `contours.csv` hold the tables, typed from the page images; `check.py tables` gives this. Every typed number of the Illinois set also stands in the text of its PDF. Four readings that the rule leaves open were fixed here, before any estimate:

- The Langley report gives its contour at two places of the span, -0.14 and 0.56 of the half span. It measured pressure and drag at 3 inches from the middle, 0.17. The nearer one, -0.14, is used; the other is shown (`A2-outer`).
- Rows are taken in order of lift up to the angle of the largest lift. Repeats of one lift or one angle are averaged.
- NACA 4412 in water has no row at 6 degrees at Re 1.31e6, so that angle is left out there.
- A planted fault can be tested only where a point is decided. At Re 3e5 no lift point is.

| Re | Quantity | Decided | Tunnel A1 against A2 | U of the decided points | Can it have a verdict? |
|---|---|---|---|---|---|
| 2e5 | drag | 9 of 9 | -3.0 % to +0.5 % | 1.5 to 2.3 % | **Yes** |
| 2e5 | lift | 4 of 9 (3 to 6 degrees) | +0.007 to +0.035 | 0.009 to 0.011 | No |
| 3e5 | drag | 4 of 9 (lift 0.2, 0.3, 0.9, 1.0) | -8.9 % to +2.2 % | 1.9 to 2.4 % | No |
| 3e5 | lift | 0 of 9 | +0.022 to +0.046 | - | No |

**So the two tunnels agree well enough to judge one thing: the drag at Re 2e5.** Their lift differs by an almost steady 0.02 to 0.05, which is what an offset of 0.2 to 0.4 degrees would give (Inferred). The rule is not changed for that.
The planted faults are refused at every decided point: 10 % of drag, 0.5 degrees at Re 2e5, and the drag of 3e5 judged as 2e5.

### 5.1 The second typing

A second session typed the tables without seeing these: `measured-second.csv`, 352 rows. `compare.py` compares them. **All 154 rows of the counted tables and of the water table at 0.80e6 are equal**; no difference had to be settled. Its further rows are the lift runs, the falling angles, the points
without drag, the water table at 0.80e6 above 10 degrees, and the speeds that are not used. The script names and counts each of these kinds, and lets nothing else pass. Typed once only: the Illinois tables at Re 1e5 and above 3e5, the Langley table at 1e5 (all shown only), and both contours. The Illinois numbers also stand in the text of its PDF. The Langley ordinates agree with
the column of differences printed beside them, where the text of the scan could not be read.

**It found what the first typing had missed: the Illinois report has two lift tables for each speed.** The *drag run* gives lift with drag (used in section 5). The *lift run* gives lift alone, in half degrees. They differ by up to 0.04, about as much as Illinois and Langley do. The rule says "appendix B" and
did not choose. The CFD lens chose, before any estimate: the drag run counts, and the lift run is its repeat (section 3, "A1 lift"). `measured.csv` holds the lift runs as `A1-lift`, from the second typing; every number stands in the text of the PDF. The table of section 5 is that of the first commit; with the repeat in it, lift is still without a verdict at both Reynolds numbers. **These data cannot judge 0.02 in lift.** The lift of the estimate is information there, without a verdict.

### 5.2 The Langley contour does not pass the fit limit, and the study has stopped there

The first call of the probe stopped at set A2: the largest residual of its fit is **6.7e-4 chords, over the 6.5e-4 of the rule and of the product**. By the rule the set ends, and with it every verdict for A, since E is the mean of two tunnels. **No estimate was written or printed**, for either tunnel.

*Where it comes from (geometry only).* The residual sits at the nose, on the upper side at x = 0.001 to 0.002, between two measured points (0.00043 and 0.00518). There the contour is not measured: it is the curve that the author's probe draws through the points. At the measured points
themselves the same kind of fit leaves at most 5.2e-4, at x = 0.00043, where the report prints its largest deviation from the design (-0.00037). The Illinois contour leaves 2.7e-4 (3.2e-4 at its measured points). The rule does not say on which points the residual is taken, and
does not say how the contour is drawn between them. To choose now, after the limit was missed, would be the author bending his own rule. The CFD lens decided, before any estimate: at the measured points, and the set goes on (section 3 and the words of a pass hold it).

**A correction, 2026-12-31** (read of record by GPT-6.3 Astra). Until then the second typing was not in git, and `compare.py` passed a copy without the water table at 1.09e6 and a copy with a further row (exit 0 for both). It now refuses both, and seven more planted faults (`compare.py selftest`). The two typings are equal as before.

## 6. Result, lift of NACA 4412 in water (after 345bcd73; one run)

**Outside the uncertainty of the measurement: the section estimate gives more lift than was measured.** Every figure of this section is of the section estimate (NeuralFoil). None is of the lattice, which gives the lift of a wing. No angle from -2 to 6 degrees passes at all three Ncrit, at either counted speed. The limit was "within 2.5 % and 0.013 of the measurement; the source states no uncertainty".

**A correction of fact, 2026-12-31.** The first text of this section compared the two at the same number of degrees. But the catalog keeps each section on its own chord, from the point farthest from the trailing edge, and the tunnel used the NACA axis. For NACA 4412 the two lines are 0.174 degrees apart (`catalog.tsv`; checked against the
ordinates of the tunnel in `docs/proof/xs-r9-lift-slopes/sections.py`). At the angle of the tunnel the estimate must be read 0.174 degrees higher. `assume:` the report counts its angle from the NACA axis, which it does not say. The correction makes the miss larger, by about 0.02. No limit changed. The first values are in git (45d2a92f).

| Re | Ncrit | Angles that pass | Section estimate minus measured, over the angles | At 4 degrees |
|---|---|---|---|---|
| 1.09e6 | 2 | -2 | +0.014 to +0.095 | +0.067 of 0.771 (9 %) |
| 1.09e6 | 4 | none | +0.022 to +0.125 | +0.125 (16 %) |
| 1.09e6 | 9 | none | +0.037 to +0.152 | +0.141 (18 %) |
| 1.31e6 | 2 | none | +0.017 to +0.080 | +0.060 of 0.785 (8 %) |
| 1.31e6 | 4 | none | +0.024 to +0.112 | +0.112 (14 %) |
| 1.31e6 | 9 | none | +0.038 to +0.132 | +0.132 (17 %) |
| 0.80e6, shown | 2 / 4 / 9 | none | +0.018 to +0.177 | +0.118 / +0.154 / +0.169 of 0.736 |

- **The difference grows with the angle**, and it is smallest at Ncrit 2, the most turbulent flow. That fits a tunnel whose turbulence the report calls high (Inferred).
- **The miss is shared by XFOIL, and is not one of the network alone.** In XS r7 the section estimate and XFOIL 6.99 agreed within 0.02 in lift for this section at Re 1e6 from -4 to 6 degrees, and here they stand together above the water data. This is what a comparison with XFOIL cannot show.
- **Which side is wrong is not known.** The author of the report finds his lift "in excellent agreement" with the Langley data of 1949. Against that: one tunnel, a model of 3 inches with 2.9 inches of span, walls corrected by 2 to 3 %, and a turbulence with no number.
- **The offset can be charged to nobody** (the CFD lens): it depends on the axis from which a report counts its angle, and this report does not name one. The slope is what counts, and XS r9 asks for it in air.
- **What it means for a wing** (Inferred, not computed): the lift of a wing in the product comes from its vortex lattice, whose section slope is 0.109 per degree (XS r9, section 5), and not from this estimate. If a real section carries less lift at an angle, the wing must fly at a larger angle for its load, and its drag is read at too small an
  angle. The hydrodynamics lens puts the lowest speed of the human's wing, at 10 degrees, at about 9.7 kn instead of 9.2 with the slope of the lattice, and at 9.6 to 10.2 if the miss of the section estimate in this water test is put on the lattice, which was not tested in water. The CFD lens lets no factor stand after XS r9 (its section 8): only the direction holds, the angle and the lowest speed may be higher. The drag in water was not judged here.

## 7. Result, Eppler 387 in air (after 1524d60c; one run)

**Drag at Re 2e5: outside the uncertainty of the measurement, at all nine lift values. The product gives 8 % less drag than the two tunnels** (mean ln ratio -0.080; from -2.5 to -10.2 %), at an uncertainty of 1.5 to 2.3 %. Re 3e5 has no verdict, because the tunnels disagree there; the four decided points are outside too, and
the product is low by 5 to 13 %.

| Lift | 0.2 | 0.3 | 0.4 | 0.5 | 0.6 | 0.7 | 0.8 | 0.9 | 1.0 |
|---|---|---|---|---|---|---|---|---|---|
| ln ratio at Re 2e5, Illinois | +0.019 | -0.093 | -0.071 | -0.077 | -0.090 | -0.100 | -0.105 | -0.091 | -0.074 |
| ln ratio at Re 2e5, Langley | -0.069 | -0.112 | -0.083 | -0.088 | -0.082 | -0.092 | -0.082 | -0.066 | -0.087 |
| Mean E | -0.025 | -0.102 | -0.077 | -0.082 | -0.086 | -0.096 | -0.094 | -0.078 | -0.080 |
| U | 0.016 | 0.023 | 0.023 | 0.022 | 0.018 | 0.018 | 0.016 | 0.015 | 0.020 |
| Re 3e5, mean E (u: undecided) | -0.049 | -0.129 | -0.072 u | -0.081 u | -0.082 u | -0.083 u | -0.089 u | -0.096 | -0.095 |

- **The miss is that of XFOIL, and the network repeats it** (Verified, shown only): XFOIL 6.99 on the same contours, Ncrit 9, has a mean of -0.080 at Re 2e5 and nearly the same value at each lift. So the network did what it learned. A comparison with XFOIL cannot find this.
- **The transition setting matters as much as the miss** (shown only). At Re 2e5 the product with Ncrit 11 passes at 8 of 9 lift values (mean -0.014), and with Ncrit 7 it is worse (-0.123). At Re 3e5 Ncrit 11 does not repair it (-0.066 at the decided points). Ncrit 9 was named before the run and stays the counted value;
  to change it now would be a fit.
- **The product itself refuses the Langley contour as drawn** (6.7e-4 between measured points; at the measured points the fit that was used leaves 5.3e-4). The Illinois contour, which it accepts, gives the same answer at eight of nine lift values. So the result does not rest on that exception.
- **Lift of the section estimate, as information without a verdict:** at Ncrit 9 it is above both tunnels at nearly every angle, by 0.02 at -2 degrees and by 0.07 (Re 2e5) or 0.06 (Re 3e5) at 6 degrees. The gap grows by about 0.006 for each degree at Re 2e5, some 5 to 6 % of the slope (calculated from the table of the judge). It has the sign of the water
  result of section 6 and is smaller.

**What it does not say.** One section, in air, at Re 2e5, at low turbulence. The flows that a wing drag states (Ncrit 2 and 4), Re near 1e6 and the cfdw sections were not judged. Nothing here is a factor that may be put on a drag of the product.

**The words beside a drag, by the CFD lens, exactly:** "Section drag: within 3 % of XFOIL for this section. On one other section (Eppler 387, in air, Re 200,000) XFOIL and this estimate both gave 8 % less drag than two wind tunnels. Not validated." The two statements belong together: a person who reads the first alone will trust the drag too much. They are true of a section only at the angles that XS r7 holds.

**It is not the laminar bubble alone** (the CFD lens, who opened the source): Timmer, AIAA 2009-268, finds RFOIL, a relative of XFOIL, about 9 % low in drag for many NACA 63 and 64 sections at Re 3e6 to 9e6, where no such bubble rules the drag.
