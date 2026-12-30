---
id: proof-optimizer-frozen-stiffness
title: "A default optimizer run with thickness frozen: how often it returns a softer wing, and what a gate with no slack would refuse"
type: proof-pack
summary: "On five fixtures in two tiers at the default 12 evaluations, one run of nine with a figure returns a softer wing (fr077-tapered, Estimator, tip deflection +4.37 %). A no-slack gate on the leading and trailing edges would refuse 21 of 99 sized evaluations and leaves no run with the starting wing alone."
status: active
owner: "@pc-laptop-leader"
phase: implement
tags: [optimizer, stiffness, fr-204, measurement]
links:
  - { to: rulings, rel: depends-on }
---

# A default optimizer run with thickness frozen

**Question (Ruling 405, part D4).** A default run frees twist and the trailing edge and freezes thickness, so the
FR-204 stiffness gate does not run. How much softer is a wing that such a run returns, than the wing it started from?

**Method.** `py -3.15 docs/proof/optimizer-frozen-stiffness/measure.py` builds `Measure.cs` against a copy of the
product's Core and Analysis, runs the default run of each fixture (12 evaluations, seed 42, default points, variables and
constraints; Estimator as the command line defaults, VLM + strip as the Studio defaults), and sizes the starting wing and
each design as the gate does (1g tip deflection, solid section, the largest point load). It then repeats each run against
a second copy whose gate also triggers on a free leading or trailing edge, with the gate's own slack (floating-point
rounding only). No file of the repository is changed. "Softer" means a tip deflection above the starting wing's.

**Differences from a default run.** The wall budget is 3600 s, not 60 s, so that the clock ends no run. The VLM + strip
runs took 103 to 118 s here, so with 60 s they would have stopped earlier; how many evaluations they would have made is
not recorded. The wall times are one run each on a laptop that had other work, and are not a speed measurement.

## Result, 2026-12-29, Windows ARM64, source at `e41bab46`

| Fixture | Tier | Budget | Candidates softer / returned | Softer by | Evaluations softer / sized | of which feasible | Those feasible ones softer by | Gated: candidates (softer) | Gated: starting wing alone | Best J, as is / gated | Wall s |
|---|---|---|---|---|---|---|---|---|---|---|---|
| example.foil | estimator | 12 | 0 / 1 | none | 2 / 11 | 2 / 11 | +3.32 to +5.24 % | 1 (0) | no | 0.9803 / 0.9803 | 20.9 |
| example.foil | vlm-strip | 12 | 0 / 3 | none | 2 / 11 | 1 / 8 | +5.24 to +5.24 % | 3 (0) | no | 0.9935 / 0.9935 | 102.7 |
| new-default | estimator | 12 | 0 / 1 | none | 1 / 11 | 1 / 11 | +3.41 to +3.41 % | 1 (0) | no | 0.9896 / 0.9896 | 20.7 |
| new-default | vlm-strip | 12 | 0 / 1 | none | 1 / 11 | 1 / 7 | +3.41 to +3.41 % | 1 (0) | no | 0.9974 / 0.9974 | 112.4 |
| foil-basic.foil | estimator | 12 | 0 / 1 | none | 2 / 11 | 2 / 11 | +3.32 to +5.24 % | 1 (0) | no | 0.9803 / 0.9803 | 19.7 |
| foil-basic.foil | vlm-strip | 12 | 0 / 3 | none | 2 / 11 | 1 / 8 | +5.24 to +5.24 % | 3 (0) | no | 0.9935 / 0.9935 | 102.6 |
| naca-0012-seeded | estimator | 12 | 0 / 1 | none | 1 / 11 | 1 / 11 | +2.72 to +2.72 % | 1 (0) | no | 0.9868 / 0.9868 | 19.1 |
| naca-0012-seeded | vlm-strip | 12 | 0 / 2 | none | 1 / 11 | 1 / 7 | +2.72 to +2.72 % | 2 (0) | no | 0.9990 / 0.9990 | 117.8 |
| fr077-tapered.foil | estimator | 12 | 1 / 1 | +4.37 to +4.37 % | 9 / 11 | 9 / 11 | +2.44 to +8.68 % | 1 (0) | no | 0.9798 / 0.9888 | 18.8 |
| fr077-tapered.foil | vlm-strip | 12 | Not recorded (OPT-SECTION-DRAG-MISSING) | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded |

Totals over the 9 runs with a figure:

- 1 of 14 returned candidates is softer than the starting wing, by 4.37 %.
- A gate with no slack refuses 21 of 99 sized evaluations (19 of 85 feasible ones). The softer feasible designs are
  2.44 % to 8.68 % softer.
- No gated run ends with the starting wing alone. One run changes its best objective (fr077-tapered, Estimator:
  0.9798 to 0.9888, so about half of its gain in J is lost). The other eight return the same best objective.
- A design that changes twist only has the starting wing's deflection to the last bit.

The tenth run has no figure: the starting wing itself fails a point, so no design is compared with it.

**Not measured.** Budgets above 12; a free leading edge (frozen by default); wings other than these five.
The deflection is a beam estimate of a solid section, used to compare two wings. It says nothing about strength.
