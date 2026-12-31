---
id: design-section-family-three-phase
title: "Three sections for wave riding"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - FS r1b
tags: [section, wing, pressure-recovery, wave, pitch]
links:
  - { to: rulings, rel: implements }
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: depends-on }
  - { to: architecture-ai-multi-section-wing-goal-seeking, rel: depends-on }
  - { to: proof-xs-r8-measured-sections, rel: depends-on }
review-by: 2027-06-29
summary: >-
  Keep the surf sections. The fuller root trades lift for drag in the first test.
  Use local loads, equal edges and a separate test of the drop before changing sections.
---

# Three sections for wave riding

**Recommendation · Keep today’s sections.** The fuller root gave more lift in the first test. It also took more effort to pull through the water at 15 kn. Neither new root nor mid shape cuts drag across the full product screen. Test the drop down a wave before choosing.

| Where and why | Shape to try | What it could give | What it could cost | Still unknown |
|---|---|---|---|---|
| Root · lift in slow turns | Round the nose, thicken the middle and add curve | More lift before the flow breaks away | More drag and a stronger nose-down pull | How gently lift falls away |
| Mid · glide and steady pitch | Flatten the mean curve and ease the pressure rise aft | Less pitch change as speed builds | Less lift in a turn | Whether flow stays attached down a wave |
| Tip · keep control in a carve | Thicken the section, flatten the curve and start recovery earlier | Keep lift after the root starts to lose it | A thicker edge takes up more of the short chord | Which part loses lift first in rough water |

**OURS** covers every number outside the [rider’s words](../../tests/fixtures/wing-brief/human-prompt-2026-12-30.txt), including reported results, limits and proposals. Table benefits are hypotheses. [Study and commands](../proof/section-family-r1/README.md).

## Evidence so far

**Reported · Coordinator, 2026-12-31.** At Re 590,018 and Ncrit 2, peak cl rose from 1.48 at 16° to 1.60 at 15°, about 9% more. All stall results are **by XFOIL, not checked**. It can overstate lift. The old 6° filter hid a solution at 10 kn. At 15 kn and cl 0.461, Cd rose from 0.00816 to 0.00850 at Ncrit 2 and from 0.00757 to 0.00795 at 4. The sharp stock edge and 0.40 mm trial edge confound that 4–5% cost. E387 (A1) gave 0.00769 and 0.00688. Report it separately. Never rank it.

**Verified · product only.** At equal edges the trial root ranges from 3.5% more drag to 9.1% less across the paired grid. A single favorable point would mislead. The native root, mid and tip reach |Cm| 0.064, 0.055 and 0.025 in screen A. The old 0.05 ceiling rejects two current sections. **Reported.** At 6° the Coordinator also found |Cm| 0.059 for stock, 0.068 for the trial and 0.082 for E387.

## First three runs, cheapest first

Run from the repository root. The Coordinator runs A and C in WSL with pinned XFOIL.

1. `python3 docs/proof/section-family-r1/study.py a` screens stock, trials and halfway shapes. Reject a poor fit or excessive moment. Flag angles and Re outside the checked range.
2. `python3 docs/proof/section-family-r1/study.py b` tests the assumed loads against the twisted lattice at all speeds.
3. `python3 docs/proof/section-family-r1/study.py c` tests equal edges in all zones. Reject a false gain, a reversal after tripping or lost lift reserve.

## Find the loads first

**Proposed.** Start with the product’s Surf Gull Carve outline at 900 mm span, 115 mm root and 20 mm tip, with 0.60° washout. The runs so far load the front wing with 98 kg in 22°C seawater. That is a floor: a tail that pushes down adds about 2 to 10 % (**Inferred**, hydrodynamics lens). Test finalists at 1.05 times the weight and at 1.10 as the stress case. Twist changes angle by a fixed amount. A fixed share of wing lift would miss the unloading at speed.

**Verified · lattice B.** At 10, 15 and 20 kn the area-weighted zone cl values are root 0.924/0.426/0.254, mid 0.913/0.403/0.226 and tip 0.847/0.325/0.144. Use these for screening and each strip’s own cl, chord, twist and Re for finalists. Rank sections, adjust twist and chord, solve again. Stop only when every local cl changes by less than 0.03 at every speed. A cycle leaves the design open.

## Shape to search

**Proposed.** Start at stock, halfway and trial. Follow the [Eppler idea](https://ntrs.nasa.gov/citations/19790011865) of designing the pressure rise across several angles. Seek mild concave recovery, steeper early and flatter aft. Compare with today’s pressure curve. A bubble can erase the gain.

Vary thickness, camber, nose fullness, recovery onset and concavity independently. On the two degree-five FoilDSL curves keep common knots and x controls. Move paired heights apart for thickness, together for camber, and the first inner pair apart for nose fullness. Move the shoulder pair along the chord for onset, preserving x order. Raise or lower the next two upper heights relative to the line from shoulder to edge for concavity. Refit and reopen. Check where Cp actually rises and how its slope changes on both sides. A control position alone proves neither.

Blend first. Then set the edge to 0.40 mm at local chord and rescale the closed thickness to retain the peak. Check placed gaps every 5% of each interval. Require thickness at least 11.8/10.2/8.4%. The tip’s 0.8 mm across 30–35% chord is a handling floor only. Show enclosed area and **bending inertia of the outline (relative)** from `StiffnessSizingEngine.ComputeSectionInertia`. Two 0.20 mm skins alone tell us neither load capacity nor twist. **Structure: not assessed.**

## Reject before ranking

**Proposed · apply to every candidate and blend.** Missing evidence leaves that decision open. Reject a blend worse than both neighbors for suction, moment or stall order. Refine near extremes.

- At 20 kn test the drop through cl 0 to −0.10. Require attached flow on both faces and bounded moment throughout. Inspect wall shear and pressure. Convergence alone cannot pass it. Also test the 30° bank, the crossing from trough to face and pitch ±2° about matched lift. A rider who moves with the wave trims to a steady up-flow, so the test is a crossing faster than trim: 0.4 m/s at 10 kn (4.4°, waist high), 0.6 and 0.8 m/s at 15 kn (4.4° and 5.9°, head high to double overhead) and 0.8 m/s at 20 kn (4.4°). Near breaking these are lower bounds (**Inferred**, hydrodynamics lens). Check combined cases on the wing.
- Over those 20 kn excursions require the product’s σ/(−Cp) ≥ 1.15 at worst suction on either face. σ = 1.821 at the surface. Refine the nose. Report each face’s change in peak suction over the first 10% chord per degree at ±0.5°. Gust response belongs to the wing.
- Screen at quarter-chord |Cm| ≤ 0.08 and excursion range ≤ 0.02. This allows the current sections and bounds the section contribution by 0.08 q∫c²dy. Tighten until that contribution plus other trim demands fits 80% of available tail moment. Require restoring pitch response. Unknown tail authority blocks acceptance.
- Require root peak cl ≥ max(1.20, local 30° bank demand at 10 kn) + 0.10. Allow at most 10% loss one degree later. Require tip stall at least 2° later in wing incidence after twist and downwash, clean and tripped. **By XFOIL, not checked.** At Re near 103,000 choose by stall order then thickness. **Tip drag not judged.**

## Decide what a gain means

**Proposed.** First require a stock refit to stay below 2% absolute change and recover a planted 7% saving. Match chord, edge, lift and water. At each speed take the worst trial/stock Cd ratio across product and XFOIL at Ncrit 2 and 4, including XFOIL tripped at 5% chord on both sides. Cross cl offsets −0.1/0/+0.1 with Re factors 0.8/1/1.2. Minimize the sum weighted 0.4/0.4/0.2 at 10/15/20 kn. The rider prefers acceleration over top speed.

Require fit error ≤ 0.00065 chord and confidence ≥ 0.90. Keep outside-range flags. For finalists apply [XS r7 §2](../proof/xs-r7-cambered-sections/README.md) at Re 1.0 and 1.5 million. Require both drawn and fitted shapes inside at both Re for both sections before making a 20 kn claim at that angle.

A paired 2% saving may guide search only. Each estimate can differ by 3%, so through 6% between sections call it a **TIE** ([Ruling 431 D3](../notes/rulings.md)). Among eligible ties choose greatest inertia and show drag alongside it. Mixed results stay undecided.

At every natural-flow point require the smaller Cd saving to exceed the larger gap between methods on stock or trial. This means only “survives the cross-check with XFOIL”. Require that test and over 6% savings throughout, including trips, to say “lower drag by both estimates; not validated”. Both share bias. Our RANS lacks transition and can only test whether the direction persists in fully turbulent flow.

**Open question.** What tail moment is available through the drop? Measure the tail force and lever arm across trim before releasing a section.
