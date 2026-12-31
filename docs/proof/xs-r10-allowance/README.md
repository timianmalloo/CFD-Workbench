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
  The recipes ask for 1.15 times the load at the lowest speed, because the lattice has no viscosity. This tests that allowance at Re 2e5 and 3e5 on one slim-edged section in two tunnels. The rule is committed before any slope is computed.
---

# XS r10: the allowance of 1.15 at low Reynolds numbers

The lift of a wing in the product has no viscosity. No repair is proposed; the search asks for 1.15 times the load at the lowest stated speed (hydrodynamics lens; for sections whose rear closes at up to 10 degrees). XS r9 supports it at Re 0.7e6 and more. Most of the owner's wing flies below that. This rule is written before any slope of the Eppler 387 is computed.

## 1. The data and the measure

- **Measured lift:** `docs/proof/xs-r8-measured-sections/measured.csv`, the Eppler 387 in air. Illinois (drag run, `A1`, and its repeat, the lift run, `A1-lift`) and Langley (`A2`). **Re 3e5 decides, 2e5 is judged beside it** (section 2). Shown: every other speed that is in the file.
- **Slope:** the least-squares line between zero lift and the design lift, with the ends of the window put in by straight lines: the function `window` of XS r9, unchanged.
- **Design lift: 0.51.** The sources that were opened name none. It is the ideal lift of thin-wing theory for the mean line of the measured contours, 0.51 for both models (`allowance.py ideal`; geometry alone). NACA design lifts have the same origin. Shown: windows to 0.4, 0.6 and 0.8.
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
