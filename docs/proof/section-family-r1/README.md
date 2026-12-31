---
id: proof-section-family-r1
title: "Three sections before the outline"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: FS r1
tags: [section, wave, load, recovery]
links:
  - { to: design-section-family-three-phase, rel: documents }
  - { to: proof-xs-r8-measured-sections, rel: depends-on }
review-by: 2027-06-29
summary: >-
  Verified. The trial balances weight at all speeds. A common trailing-edge ratio misses the tip floor.
  The study reports geometry and a measured air reference. The two-method comparison remains open.
---

# Three sections before the outline

**Verified · OURS.** From the repository root run `python docs/proof/section-family-r1/study.py`. Standard library only. OURS covers all numbers outside the [brief](../../../tests/fixtures/wing-brief/human-prompt-2026-12-30.txt), including calculations and cited data. See the [design and decision rule](../../design/section-family-three-phase.md).

**Inferred · OURS.** The cheapest rejection test is the tip gap. Scale the root opening by chord and reject anything under 0.40 mm. For the next trial add δ·6.75x(1−x)² to camber and multiply thickness by 1+k(0.3−x), where x is chord fraction. Rescale that thickness before adding x times the required edge ratio so the sampled peak meets the target. Positive k fattens the front relative to the rear. This tests shape freedom. Pressure recovery remains unmeasured.

| Trial input or sampled output | Root | Mid | Tip |
|---|---:|---:|---:|
| Inferred target thickness % | 12 | 10.2 | 9 |
| Inferred δ | .003 | −.002 | −.004 |
| Inferred k | .12 | 0 | .18 |
| Verified net depth mm | 12.803 | 9.461 | 1.382 |
| Verified edge % | .348 | .400 | 2.000 |

**Verified · OURS.** A shared ratio leaves 0.070 mm. With independent gaps, 38 interior samples meet the interpolated depth and edge floors. The outer blend reaches 0.754 mm. These are catalog-grid samples using linear spanwise thickness ratios. The seeder uses a separate channel (`MultiSectionRecipeSeeder.cs:411–435`). Repeat on fitted, placed curves before accepting. No stiffness or drag verdict follows.

**Verified · OURS.** A check on real data gives 0.1029 lift coefficient per degree from −1.09° to +0.97°, or 0.2701 per degree relative to 0.381 at −0.05° ([A1 in air at Re 200,000](../xs-r8-measured-sections/measured.csv), lines 24–26). This illustrates the first figure only. Sea cruise and suction figures remain unknown.

## Coordinator

**Verified.** WSL denied access and the pinned executable was absent. **Inferred · OURS.** With the existing [FR-091 build](../fr091-section-range/xfoil/build.sh), run once from the root in the proof distribution.

```sh
python3 docs/proof/section-family-r1/study.py --xfoil .tmp-cfd/xfoil/Xfoil/bin/xfoil
```

**Inferred · OURS.** This first fluid check requests equal lift for the native root, measured A1 contour and trial at 10 and 15 kn, Ncrit 2 and 4. It uses the [XS r8 pin and process](../xs-r8-measured-sections/run_xfoil.py) with viscous CL in place of ALFA. Reject the trial on a drag loss or tie. Block on a missing row, timeout or angle outside ±6°. Even a clean run leaves the product, fitted shapes, other zones, pressure, stall and higher tiers open.
