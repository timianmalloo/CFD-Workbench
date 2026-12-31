---
id: proof-xs-r10-allowance
title: "XS r10: does the allowance of 1.15 on the load hold on the Eppler 387 at Re 3e5?"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r10 (Rulings 432 and 433)
tags: [lift-slope, vortex-lattice, allowance, wind-tunnel, eppler-387]
links:
  - { to: proof-xs-r9-lift-slopes, rel: depends-on }
  - { to: proof-xs-r8-measured-sections, rel: depends-on }
  - { to: rulings, rel: relates-to }
review-by: "2027-06-30"
summary: >-
  The recipes ask for 1.15 times the load at the lowest speed, because the lattice has no viscosity. Tested at Re 3e5 and 2e5 on one slim-edged section in two tunnels, by a rule committed first: it stands. The section needs 1.04 to 1.05 at Re 3e5 and 1.05 to 1.10 at 2e5. One section, in air; it says nothing of water. At Re 1e5 it needed up to 1.13.
---

# XS r10: the allowance of 1.15 at low Reynolds numbers

The lift of a wing in the product has no viscosity. No repair is proposed; the search asks for 1.15 times the load at the lowest stated speed (hydrodynamics lens; for sections whose rear closes at up to 10 degrees). XS r9 supports it at Re 0.7e6 and more. Most of the owner's wing flies below that. This rule is written before any slope of the Eppler 387 is computed.

## 1. The data and the measure

- **Measured lift:** `docs/proof/xs-r8-measured-sections/measured.csv`, the Eppler 387 in air. Illinois (drag run, `A1`, and its repeat, the lift run, `A1-lift`) and Langley (`A2`). **Re 3e5 decides, 2e5 is judged beside it** (section 2). Shown: every other speed that is in the file.
- **Slope:** the least-squares line between zero lift and the design lift, with the ends of the window put in by straight lines: the function `window` of XS r9, unchanged.
- **Design lift: 0.51.** The sources that were opened name none. It is the ideal lift of thin-wing theory for the mean line of the measured contours: 0.518 for the Illinois model and 0.504 for the Langley one (`allowance.py ideal`; geometry alone). One value, 0.51, is used for both. (Corrected 2026-12-31: the first text said 0.51 for both models. The value that is used did not change.) NACA design lifts have the same origin. Shown: windows to 0.4, 0.6 and 0.8.
- **Lattice:** 0.10952 per degree, the largest of the 14 sections of XS r9 (0.10921 to 0.10952). The lattice takes the mean line as an angle only, so its slope does not depend on the section. `assume:` the Eppler 387 is no exception.
- **To a wing:** with a the slope per radian, a wing of aspect ratio 9.76 has a / (1 + a / (9.76 π)). The **need** r is that of the lattice divided by that of the measured slope: how much more lift the lattice gives at the same angle from zero lift.

**Uncertainty of a measured slope** (the CFD lens): the standard error of the fit plus half the difference between the slopes of the Illinois lift run and drag run at that Re. `assume:` Langley has no second run and takes the same half difference. It goes into r by the measured slope less, and plus, its uncertainty.

## 2. The rule

| At Re 3e5 | Verdict |
|---|---|
| r with its uncertainty added is at most 1.15 in both tunnels | **The allowance stands** |
| r with its uncertainty taken off is above 1.15 in one tunnel | **Refused**; the hydrodynamics lens sets a larger one for low Re |
| Otherwise | **Not decided**; the word "extrapolation" stays |

At Re 2e5 the laminar bubble shapes the slope in quiet air (hydrodynamics lens). There r is judged in the same way. A miss refuses nothing: "stands" then reads **"stands at Re 3e5 only"**, and the miss is printed.
**The judge is tested first:** the measured lift of both tunnels with its slope 20 % lower must be refused at Re 3e5; the lattice's own slope in the place of the measured one must stand.

**The words of a pass:** "The allowance of 1.15 covers the lift that one section (Eppler 387, slim rear, in air, Re 300,000) lost against the lattice in two tunnels." Not in water, not another section, not a wing.

**What the author knows:** both tables; that the lift of the section estimate, not of the lattice, grew 5 to 6 % faster than the measured at Re 2e5 up to 6 degrees; that the two tunnels differ by a steady 0.02 to 0.05 in lift. So a pass is expected.

## 3. Result (2026-12-31, after c2251e86)

**The allowance stands, at Re 3e5 and also at 2e5.** Both planted cases came out as they must.

| Re | Tunnel | Slope per degree | Error of the fit | Half difference of the runs | Lattice above it | **Need, with its range** (limit 1.15) |
|---|---|---|---|---|---|---|
| **3e5** | Illinois | 0.1030 | 0.0006 | 0.0005 | +6.3 % | **1.052** (1.043 to 1.062) |
| **3e5** | Langley | 0.1048 | 0.0010 | 0.0005 | +4.5 % | **1.037** (1.025 to 1.050) |
| 2e5 | Illinois | 0.0974 | 0.0010 | 0.000045 | +12.4 % | 1.103 (1.093 to 1.113) |
| 2e5 | Langley | 0.1029 | 0.0014 | 0.000045 | +6.5 % | 1.054 (1.042 to 1.066) |
| 1e5, shown | Illinois / Langley | 0.1024 / 0.0950 | 0.0039 / 0.0011 | none | +6.9 / +15.3 % | 1.057 / 1.127 (to 1.138) |
| 3.5e5, 4.6e5, 5e5, shown | Illinois | 0.1032, 0.1058, 0.1070 | 0.0003 to 0.0011 | none | +6.1, +3.5, +2.4 % | 1.051, 1.029, 1.020 |

**The words:** "The allowance of 1.15 covers the lift that one section (Eppler 387, slim rear, in air, Re 300,000) lost against the lattice in two tunnels."

- **The words of the CFD lens for the allowance:** "Held on one section, in air, at Re 2e5 and 3e5; at Re 1e5 it needed up to 1.13, and the tip strips fly there."
- **The need is larger at low speed, but it does not grow at each step.** In Illinois it is 1.020 at Re 5e5, 1.029, 1.051, 1.052 at 3e5, 1.103 at 2e5 and then 1.057 at 1e5, where the fit is poor (error 0.0039). In Langley it grows from 1.037 to 1.054 and 1.127. The direction from 5e5 to 2e5 is that of XS r9.
- **The two tunnels do not agree at 2e5 and 1e5:** the needs are 0.05 and 0.07 apart, more than the uncertainty of the rule says. The lift run and the drag run of Illinois have almost the same slope at 2e5, by chance, so that part of the uncertainty is only 0.000045 there. If half the distance of the tunnels is added, the largest need at 2e5 is still below 1.15.
- **The Langley table has no row below zero lift** at any of these speeds; its lowest lift is 0.05 at 3e5, 0.07 at 2e5 and 0.10 at 1e5. So its line begins at that row and not at zero lift, and the lower end of the window is not put in. The rule did not foresee it.
- **The window does not matter for the verdict:** with each model's own ideal lift, 0.518 and 0.504, it is the same; to a lift of 0.4, 0.6 or 0.8 the needs are 1.01 to 1.05 at 3e5 and 1.03 to 1.12 at 2e5.
- **The slim edge fits:** this section, like the three measured ones that are nearest to ours, needs far less than those with a blunt rear at Re 0.7e6 (up to 1.20). It is one more case and no proof of that rule.

**Not shown:** water, turbulence above that of a quiet tunnel, a cfdw section, a finite wing, a rear that closes at more than 10 degrees, and lift near 1.0, where the lowest speed is set. The window ends at 0.51.

