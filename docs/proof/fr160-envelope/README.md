---
id: proof-fr160-envelope
title: "FR-160: the warm-water envelope - what speed over viscosity and first cell the 18-24.5 C base range needs"
type: proof-pack
summary: "Arithmetic for FR-160 (P0): speed over viscosity at 25 kn over 18-24.5 C salt and fresh water from IttcWater.csv, against the Ruling 342 and 351 limits, and the first cell the worst point needs at 3, 6 and 10 deg by the p95 ~ h x X^0.93 model anchored on R1. The first-cell figures are Inferred."
status: active
owner: "@timianmalloo"
phase: plan
tags: [cfd, proof, envelope, y-plus]
links:
  - { to: coordination-continuation-2026-12-17, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# FR-160: the warm-water envelope

**Question.** Which part of the base range (8-25 kn, 18-24.5 C, salt or fresh, -4 to 10 deg) do the Ruling 342 and 351 refusals
cut off? What first cell would its worst point need?

**Method.** Run `py -3.15 docs/proof/fr160-envelope/envelope.py`. It reads `src/CfdWorkbench.Analysis/IttcWater.csv`, with nothing else
and nothing run.

**Result (2026-12-17).**
- The worst point is 25 kn in fresh water at 24.5 C: 1.4244e7 per metre. That is 1.096 of the limit and 1.162 of the 3-6 deg limit
  (Verified arithmetic).
- The first cell that point needs is at most 1.20 um at 3 deg, 1.14 um at 6 deg and 1.06 um at 10 deg. With p95 0.95 as the target,
  the figures are 1.14, 1.08 and 1.01 um. These are Inferred:
  - the model is y+ p95 ∝ h × X^0.93 × an angle factor;
  - it is anchored on R1 (8444f0fa: 1.15 um, X 1.37239e7, 3 deg, p95 0.929);
  - the angle factor is 1.0516 per 3 deg, measured from 3 to 6 deg (ee4eb867) and extrapolated to 10 deg.

**Not claimed.** No run has measured any point above 6 deg on the thin cells, or any negative angle. The plan that turns this into
measurements is the "P0: FR-160" section of `docs/coordination/continuation-2026-12-17.md`.
