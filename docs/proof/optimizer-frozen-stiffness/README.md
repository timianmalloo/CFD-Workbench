---
id: proof-optimizer-frozen-stiffness
title: "A default optimizer run with thickness frozen: how often it returns a softer wing, and what the stiffness screen changes"
type: proof-pack
summary: "At the 60 s default, two of nine runs with a figure returned a softer wing without the screen (tip deflection, beam estimate). The largest increase was 4.37 %. With 48 Estimator or 24 VLM + strip evaluations, 19 of 25 candidates were softer, by up to 14.2 %. With the screen on a free leading or trailing edge, no measured run returned a softer wing or ended with the starting wing alone."
status: active
owner: "@pc-laptop-leader"
phase: implement
tags: [optimizer, stiffness, fr-204, measurement]
links:
  - { to: rulings, rel: depends-on }
---

# A default optimizer run with thickness frozen

**Question (Ruling 405, part D4).** A default run frees twist and the trailing edge and freezes thickness. Before this
round the FR-204 stiffness gate ran only with thickness free. How much softer is a wing that such a run returns than
the wing it started from, and what does a gate on the plan form change?

**Method.** `py -3.15 docs/proof/optimizer-frozen-stiffness/measure.py` takes Core and Analysis of commit `e41bab46`
(before the screen was widened), builds `Measure.cs` against them ("as is") and against a second copy whose gate also
triggers on a free leading or trailing edge ("gated"), with the gate's own slack (floating-point rounding only). It runs
five fixtures in two tiers (Estimator as the command line defaults, VLM + strip as the Studio defaults; seed 42, default
points, variables and constraints) and sizes the starting wing and each design as the gate does (1g tip deflection,
solid section, the largest point load). The product's screen triggers on every free channel but twist and dihedral; on
the variables of these cases that is the same as the gated copy. "Softer" means a tip deflection above the starting
wing's by more than 1e-9 of it.

**How to read the counts.** *Evaluations softer / sized* counts designs on the **ungated** path. They are not refusals
of a gated run, which searches another path; that they stand for what a gate would refuse is **Inferred**. The column
*Gated: refused as softer* is the count of a gated run.

**Sizing of the starting wing.** All ten runs (five fixtures, two tiers) size their starting wing: no `STIFFNESS-*`
code. The tapered wing's VLM + strip run has no figure for another reason: the starting wing fails a point
(`OPT-SECTION-DRAG-MISSING`), so no design is compared with it.

**Two fixtures give identical rows** in every case: `example.foil` and `foil-basic.foil`. They are not independent
evidence, so read nine runs with figures as seven distinct ones.

**Wall times** depend on the machine and on its other work. In the 60 s case the VLM + strip runs stop on the wall
budget after 7 to 10 evaluations, so those rows do not reproduce exactly.

## Results, 2026-12-30, Windows ARM64

### the defaults as shipped: 12 evaluations, wall budget 60 s

| Fixture | Tier | Budget | Starting wing sizing | Candidates softer / returned | Softer by | Evaluations softer / sized | of which feasible | Those feasible ones softer by | Gated: candidates (softer) | Gated: refused as softer / run | Gated: starting wing alone | Best J, as is / gated | Evaluations, as is / gated | Ended, as is |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| example.foil | estimator | 12 | sized | 0 / 1 | none | 2 / 11 | 2 / 11 | +3.32 to +5.24 % | 1 (0) | 2 / 12 | no | 0.9803 / 0.9803 | 12 / 12 | budget-exhausted |
| example.foil | vlm-strip | 12 | sized | 0 / 2 | none | 2 / 7 | 1 / 5 | +5.24 to +5.24 % | 2 (0) | 2 / 10 | no | 0.9958 / 0.9958 | 8 / 10 | wall-budget-exhausted |
| new-default | estimator | 12 | sized | 0 / 1 | none | 1 / 11 | 1 / 11 | +3.41 to +3.41 % | 1 (0) | 1 / 12 | no | 0.9896 / 0.9896 | 12 / 12 | budget-exhausted |
| new-default | vlm-strip | 12 | sized | 1 / 3 | +3.41 to +3.41 % | 1 / 6 | 1 / 2 | +3.41 to +3.41 % | 2 (0) | 1 / 8 | no | 1.0000 / 0.9996 | 7 / 8 | wall-budget-exhausted |
| foil-basic.foil | estimator | 12 | sized | 0 / 1 | none | 2 / 11 | 2 / 11 | +3.32 to +5.24 % | 1 (0) | 2 / 12 | no | 0.9803 / 0.9803 | 12 / 12 | budget-exhausted |
| foil-basic.foil | vlm-strip | 12 | sized | 0 / 2 | none | 2 / 7 | 1 / 5 | +5.24 to +5.24 % | 2 (0) | 2 / 10 | no | 0.9958 / 0.9958 | 8 / 10 | wall-budget-exhausted |
| naca-0012-seeded | estimator | 12 | sized | 0 / 1 | none | 1 / 11 | 1 / 11 | +2.72 to +2.72 % | 1 (0) | 1 / 12 | no | 0.9868 / 0.9868 | 12 / 12 | budget-exhausted |
| naca-0012-seeded | vlm-strip | 12 | sized | 0 / 1 | none | 1 / 6 | 1 / 2 | +2.72 to +2.72 % | 2 (0) | 1 / 8 | no | 1.0000 / 0.9992 | 7 / 8 | wall-budget-exhausted |
| fr077-tapered.foil | estimator | 12 | sized | 1 / 1 | +4.37 to +4.37 % | 9 / 11 | 9 / 11 | +2.44 to +8.68 % | 1 (0) | 2 / 12 | no | 0.9798 / 0.9888 | 12 / 12 | budget-exhausted |
| fr077-tapered.foil | vlm-strip | 12 | sized | Not recorded (OPT-SECTION-DRAG-MISSING) | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded |

Totals over 9 runs with a figure: 2 of 13 candidates softer, the largest +4.37 %; 21 of 81 sized evaluations of the ungated path are softer (19 of 69 feasible ones); the gated runs refuse 14 of 96 evaluations as softer; 0 gated runs end with the starting wing alone.

### 12 evaluations, wall budget 3600 s

| Fixture | Tier | Budget | Starting wing sizing | Candidates softer / returned | Softer by | Evaluations softer / sized | of which feasible | Those feasible ones softer by | Gated: candidates (softer) | Gated: refused as softer / run | Gated: starting wing alone | Best J, as is / gated | Evaluations, as is / gated | Ended, as is |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| example.foil | estimator | 12 | sized | 0 / 1 | none | 2 / 11 | 2 / 11 | +3.32 to +5.24 % | 1 (0) | 2 / 12 | no | 0.9803 / 0.9803 | 12 / 12 | budget-exhausted |
| example.foil | vlm-strip | 12 | sized | 0 / 3 | none | 2 / 11 | 1 / 8 | +5.24 to +5.24 % | 3 (0) | 2 / 12 | no | 0.9935 / 0.9935 | 12 / 12 | budget-exhausted |
| new-default | estimator | 12 | sized | 0 / 1 | none | 1 / 11 | 1 / 11 | +3.41 to +3.41 % | 1 (0) | 1 / 12 | no | 0.9896 / 0.9896 | 12 / 12 | budget-exhausted |
| new-default | vlm-strip | 12 | sized | 0 / 1 | none | 1 / 11 | 1 / 7 | +3.41 to +3.41 % | 1 (0) | 1 / 12 | no | 0.9974 / 0.9974 | 12 / 12 | budget-exhausted |
| foil-basic.foil | estimator | 12 | sized | 0 / 1 | none | 2 / 11 | 2 / 11 | +3.32 to +5.24 % | 1 (0) | 2 / 12 | no | 0.9803 / 0.9803 | 12 / 12 | budget-exhausted |
| foil-basic.foil | vlm-strip | 12 | sized | 0 / 3 | none | 2 / 11 | 1 / 8 | +5.24 to +5.24 % | 3 (0) | 2 / 12 | no | 0.9935 / 0.9935 | 12 / 12 | budget-exhausted |
| naca-0012-seeded | estimator | 12 | sized | 0 / 1 | none | 1 / 11 | 1 / 11 | +2.72 to +2.72 % | 1 (0) | 1 / 12 | no | 0.9868 / 0.9868 | 12 / 12 | budget-exhausted |
| naca-0012-seeded | vlm-strip | 12 | sized | 0 / 2 | none | 1 / 11 | 1 / 7 | +2.72 to +2.72 % | 2 (0) | 1 / 12 | no | 0.9990 / 0.9990 | 12 / 12 | budget-exhausted |
| fr077-tapered.foil | estimator | 12 | sized | 1 / 1 | +4.37 to +4.37 % | 9 / 11 | 9 / 11 | +2.44 to +8.68 % | 1 (0) | 2 / 12 | no | 0.9798 / 0.9888 | 12 / 12 | budget-exhausted |
| fr077-tapered.foil | vlm-strip | 12 | sized | Not recorded (OPT-SECTION-DRAG-MISSING) | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded |

Totals over 9 runs with a figure: 1 of 14 candidates softer, the largest +4.37 %; 21 of 99 sized evaluations of the ungated path are softer (19 of 85 feasible ones); the gated runs refuse 14 of 108 evaluations as softer; 0 gated runs end with the starting wing alone.

### more evaluations: 48 Estimator, 24 VLM + strip, wall budget 3600 s

| Fixture | Tier | Budget | Starting wing sizing | Candidates softer / returned | Softer by | Evaluations softer / sized | of which feasible | Those feasible ones softer by | Gated: candidates (softer) | Gated: refused as softer / run | Gated: starting wing alone | Best J, as is / gated | Evaluations, as is / gated | Ended, as is |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| example.foil | estimator | 48 | sized | 1 / 1 | +9.96 to +9.96 % | 44 / 47 | 44 / 47 | +2.64 to +15.2 % | 1 (0) | 5 / 48 | no | 0.9782 / 0.9757 | 48 / 48 | budget-exhausted |
| example.foil | vlm-strip | 24 | sized | 3 / 5 | +12.2 to +14.2 % | 21 / 23 | 18 / 19 | +4.88 to +14.8 % | 3 (0) | 7 / 24 | no | 0.9817 / 0.9924 | 24 / 24 | budget-exhausted |
| new-default | estimator | 48 | sized | 1 / 1 | +0.951 to +0.951 % | 41 / 47 | 41 / 47 | +0.0485 to +5.74 % | 1 (0) | 6 / 48 | no | 0.9841 / 0.9912 | 48 / 48 | budget-exhausted |
| new-default | vlm-strip | 24 | sized | 4 / 4 | +0.951 to +4.82 % | 19 / 23 | 14 / 16 | +0.951 to +4.82 % | 5 (0) | 4 / 24 | no | 0.9848 / 0.9945 | 24 / 24 | budget-exhausted |
| foil-basic.foil | estimator | 48 | sized | 1 / 1 | +9.96 to +9.96 % | 44 / 47 | 44 / 47 | +2.64 to +15.2 % | 1 (0) | 5 / 48 | no | 0.9782 / 0.9757 | 48 / 48 | budget-exhausted |
| foil-basic.foil | vlm-strip | 24 | sized | 3 / 5 | +12.2 to +14.2 % | 21 / 23 | 18 / 19 | +4.88 to +14.8 % | 3 (0) | 7 / 24 | no | 0.9817 / 0.9924 | 24 / 24 | budget-exhausted |
| naca-0012-seeded | estimator | 48 | sized | 1 / 1 | +4.54 to +4.54 % | 44 / 47 | 44 / 47 | +0.765 to +6.25 % | 1 (0) | 3 / 48 | no | 0.9849 / 0.9860 | 48 / 48 | budget-exhausted |
| naca-0012-seeded | vlm-strip | 24 | sized | 4 / 6 | +2.99 to +6.25 % | 11 / 23 | 9 / 18 | +0.765 to +6.25 % | 3 (0) | 4 / 24 | no | 0.9872 / 0.9986 | 24 / 24 | budget-exhausted |
| fr077-tapered.foil | estimator | 48 | sized | 1 / 1 | +0.598 to +0.598 % | 41 / 47 | 41 / 47 | +0.0232 to +8.34 % | 1 (0) | 3 / 48 | no | 0.9797 / 0.9787 | 48 / 48 | budget-exhausted |
| fr077-tapered.foil | vlm-strip | 24 | sized | Not recorded (OPT-SECTION-DRAG-MISSING) | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded |

Totals over 9 runs with a figure: 19 of 25 candidates softer, the largest +14.2 %; 286 of 327 sized evaluations of the ungated path are softer (273 of 307 feasible ones); the gated runs refuse 44 of 336 evaluations as softer; 0 gated runs end with the starting wing alone.

### leading edge free too, 12 evaluations, wall budget 3600 s

| Fixture | Tier | Budget | Starting wing sizing | Candidates softer / returned | Softer by | Evaluations softer / sized | of which feasible | Those feasible ones softer by | Gated: candidates (softer) | Gated: refused as softer / run | Gated: starting wing alone | Best J, as is / gated | Evaluations, as is / gated | Ended, as is |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| example.foil | estimator | 12 | sized | 1 / 1 | +8.53e-05 to +8.53e-05 % | 3 / 11 | 3 / 11 | +8.53e-05 to +11.1 % | 1 (0) | 3 / 12 | no | 0.9808 / 0.9821 | 12 / 12 | budget-exhausted |
| example.foil | vlm-strip | 12 | sized | 0 / 2 | none | 1 / 11 | 0 / 6 | none | 2 (0) | 1 / 12 | no | 0.9840 / 0.9840 | 12 / 12 | budget-exhausted |
| new-default | estimator | 12 | sized | 1 / 1 | +3.8 to +3.8 % | 10 / 11 | 10 / 11 | +3.8 to +8.66 % | 1 (0) | 2 / 12 | no | 0.9936 / 0.9955 | 12 / 12 | budget-exhausted |
| new-default | vlm-strip | 12 | sized | 1 / 1 | +3.8 to +3.8 % | 10 / 11 | 9 / 9 | +3.8 to +3.8 % | 1 (0) | 2 / 12 | no | 0.9858 / 0.9974 | 12 / 12 | budget-exhausted |
| foil-basic.foil | estimator | 12 | sized | 1 / 1 | +8.53e-05 to +8.53e-05 % | 3 / 11 | 3 / 11 | +8.53e-05 to +11.1 % | 1 (0) | 3 / 12 | no | 0.9808 / 0.9821 | 12 / 12 | budget-exhausted |
| foil-basic.foil | vlm-strip | 12 | sized | 0 / 2 | none | 1 / 11 | 0 / 6 | none | 2 (0) | 1 / 12 | no | 0.9840 / 0.9840 | 12 / 12 | budget-exhausted |
| naca-0012-seeded | estimator | 12 | sized | 1 / 1 | +3.03 to +3.03 % | 10 / 11 | 10 / 11 | +3.03 to +6.78 % | 1 (0) | 2 / 12 | no | 0.9871 / 0.9886 | 12 / 12 | budget-exhausted |
| naca-0012-seeded | vlm-strip | 12 | sized | 0 / 2 | none | 2 / 11 | 1 / 7 | +3.03 to +3.03 % | 2 (0) | 2 / 12 | no | 0.9990 / 0.9990 | 12 / 12 | budget-exhausted |
| fr077-tapered.foil | estimator | 12 | sized | 0 / 1 | none | 1 / 11 | 1 / 11 | +8.58 to +8.58 % | 1 (0) | 1 / 12 | no | 0.9860 / 0.9860 | 12 / 12 | budget-exhausted |
| fr077-tapered.foil | vlm-strip | 12 | sized | Not recorded (OPT-SECTION-DRAG-MISSING) | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded | Not recorded |

Totals over 9 runs with a figure: 5 of 12 candidates softer, the largest +3.8 %; 41 of 99 sized evaluations of the ungated path are softer (37 of 83 feasible ones); the gated runs refuse 17 of 108 evaluations as softer; 0 gated runs end with the starting wing alone.

## What this says

- At 12 evaluations, the unscreened runs returned 2 softer candidates out of 13 at 60 s and 1 out of 14 at 3600 s. The largest increase in tip deflection was 4.37 % in both cases.
- At 48 Estimator or 24 VLM + strip evaluations, 19 of 25 candidates were softer without the screen.
- At 12 evaluations and 3600 s, the best J changed in one of nine runs, fr077-tapered in the Estimator tier. At 60 s it also changed in two VLM + strip runs, where the searches completed different numbers of evaluations.
- With higher evaluation limits several runs lost more than half their gain. Two Estimator runs ended better because the screened search took another path.
- A rounding-only slack also refuses a difference below what the beam estimate can tell apart. With the leading edge free, one Estimator design of `example.foil` was softer by 0.0000853 %.

**Changed result at 12 evaluations and 3600 s** (no test pins a golden value for this result).

| Fixture | Tier | Seed | Best J, old | Best J, new | Old candidate | Refused evaluations of the gated run |
|---|---|---|---|---|---|---|
| fr077-tapered.foil | estimator | 42 | 0.9798 (evaluation 11, 0.09021 % of semispan) | 0.9888 (evaluation 7, 0.08250 %) | above the starting wing's 0.08643 % | 1 and 3, `OPT-STIFFNESS-DEFLECTION` |

**Not measured.** Wings other than these five; budgets above 48; a free leading edge at more than 12 evaluations; other
seeds. The deflection is a beam estimate of a solid section, used to compare two wings. It says nothing about strength.
