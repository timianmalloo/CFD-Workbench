---
id: design-section-family-three-phase
title: "Three sections for wave riding"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - FS r1
tags: [section, wing, pressure-recovery, wave, pitch]
links:
  - { to: rulings, rel: implements }
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: depends-on }
  - { to: architecture-ai-multi-section-wing-goal-seeking, rel: depends-on }
  - { to: proof-xs-r8-measured-sections, rel: depends-on }
review-by: 2027-06-29
summary: >-
  Inferred. Test a fuller root, steady midspan moment and lightly loaded tip against two references.
---

# Three sections for wave riding

**Inferred · OURS.** Keep today's surf sections for now. Test a fuller root, less midspan camber and a lightly loaded tip before changing the outline. Set each trailing edge in millimetres.

**Verified · OURS.** The [cheapest test](../proof/section-family-r1/README.md) rejects scaling the root edge. It leaves 0.070 mm at the tip. Separate 0.40 mm edges still produce 0.754 mm between stations. No drag gain is established.

**Reported.** FS r1 follows Ruling 443 D6 per assignment. **Verified.** The register ends at 442 (`docs/notes/rulings.md:3726`). **OURS** marks all numbers outside the rider's words (`tests/fixtures/wing-brief/human-prompt-2026-12-30.txt:1–25`), including calculations and cited values. Labels extend through tables and lists.

## What we have

**Verified.** The surf gull recipe assigns `cfdw-surf-118`, `cfdw-surf-105`, `cfdw-tip-ramp-084` at 0/55/100% half-span with 11.8/10.2/8.4% thickness. Recipes vary (`OfflineWingStrategist.cs:301–308,361–375`). The wing linearly blends camber and unit thickness at common chord fractions, renormalizes thickness and applies local thickness ratio (`Placement.cs:91–107,128,578–599`).

**Verified.** FoilDSL stores named upper/lower degree-five curves with 6–32 controls per side, closure and ordered root-to-tip assignments. Geometry needs matching knots and x controls. The seeder takes 2–4 generated catalog stations, fits coordinates, and checks a declared edge (`FoilSource.cs:179–180,1699,1874–1880,1991`, `Geometry.cs:365–371`, `MultiSectionRecipeSeeder.cs:11–32,193–213,254–256,365–369`).

**Verified.** NeuralFoil estimates viscous polars from a CST fit and XFOIL training. Checked bounds are Re 50,000–1,000,000, −6° to +6°, Ncrit 2–9. Wings compare 2 and 4 (`NeuralFoilPolarSource.cs:35–44,71–79`, `WingBriefCompiler.cs:13–14`, `SectionTier.cs:44–45,72`). Inviscid panels give pressure, lift and moment with a separate friction bound (`SectionEstimator.cs:5–18,40–44`). Neither resolves wave transients, ventilation, tip vortices or actual cavitation (`07-low-order-hydrodynamics.md:37–40,290`).

**Verified.** The pinned external XFOIL proof runs one point per process with PANE, VISC, VPAR and ITER 200 (`fr091-section-range/xfoil/build.sh:2–8,23`, `xs-r8-measured-sections/run_xfoil.py:16–35`, `tools/check-notices.py:2–5,28–29`). WSL denied access here. No binary found.

**Reported.** Both methods underestimated Eppler 387 drag in air by about 8% at Re 200,000, Ncrit 9. At 300,000 tunnel disagreement prevents judgment (`xs-r8-measured-sections/README.md:38–43,139–150`).

## Loads before outline

**Inferred · OURS.** Put the upper bound of 98 kg on the front wing alone. Use a temporary 900 mm span. Interpolate chord and loading factor f (1.12/1/0.55) linearly to unload the tip. The last section represents the outer zone before tip relief.

**Verified · OURS.** At 22°C use ρ=1024.2656 kg/m³, ν=1.0027×10⁻⁶ m²/s (`IttcWater.csv:1–4,50`). For half-span fraction η, S=span×∫c dη=775.125 cm², AR=10.45. V=kn×1852/3600 m/s, q=ρV²/2, CL=98×9.80665/(qS)=0.915/0.407/0.229. Local cl=CL×f/0.987286 (denominator is chord-weighted mean f), Re=Vc/ν. Integrated lift equals 961.05 N. Stars exceed checked Re.

| Zone, chord | 10 kn cl / Re thousands | 15 kn | 20 kn | Turn Δα at those speeds | Inferred aim |
|---|---|---|---|---|---|
| Root 115 mm | 1.038 / 590 | .461 / 885 | .259 / 1180* | +1.61/.71/.40° | Early lift, soft stall |
| Mid 100 mm | .927 / 513 | .412 / 770 | .232 / 1026* | +1.43/.64/.36° | Low cruise drag, steady moment |
| Tip 20 mm | .510 / 103 | .227 / 154 | .127 / 205 | +.79/.35/.20° | Stall last, tolerate dirt and low Re |

**Inferred · OURS.** Around each shape's attached angle for target cl, test separately a 30° bank (Δα=cl(sec30°−1)/(0.10/°), provisional lift slope), wave flow ±atan(0.4/V)=±4.45/2.97/2.23°, and gust-induced pitch ±2°. These are stress cases. Measure trim and combined excursions in 3D.

## Shape and limits

**Reported.** [Eppler and Somers](https://ntrs.nasa.gov/citations/19790011865) prescribe surface speed at several angles. Hydrofoils need limited suction across a range of lift (`06-foil-section-catalog.md:59`). Accelerate gently over the upper side, then raise pressure slightly to encourage transition. A steeper rise that flattens aft reduces separation risk and drag. Extreme Stratford recovery leaves little separation margin off design ([design report](https://ntrs.nasa.gov/api/citations/19830022115/downloads/19830022115.pdf#page=10)).

**Inferred.** Test mildly concave recovery against today's convex design intent. At low Re a separation bubble can raise drag or sharpen stall. Wave turbulence can trigger earlier transition and narrow the low-drag range. Ncrit 2 and 4 model this uncertainty. Reserve 9 for tunnels (`07-low-order-hydrodynamics.md:297`).

**Verified.** Start only from the three project-authored CST shapes (`CatalogGenerators.cs:29–34,62–64`). **Reported.** The catalog records MIT terms (`06b-public-domain-and-parametric-hydrofoil-catalog.md:37–38,60`). E387 has no confirmed redistribution grant here. Use the existing measured contour for comparison only (`06-foil-section-catalog.md:269`).

**Inferred · OURS.** Start each zone at stock, trial and midpoint. Vary thickness ±0.5 percentage points, camber ±0.2 points and nose fullness k ±0.05 (`study.py:60–78`). Round and camber the root, reduce aft loading at midspan and recover earlier on a flatter tip. Check that upper pressure rises less steeply downstream after transition.

- Give up drag gains before spar depth or pitch control. Require thickness ≥11.8/10/8.4%, clear depth ≥12/8/0.8 mm across 30–35% chord after two 0.20 mm skins and edge ≥0.40 mm. Maximize depth among drag ties. Verify loaded twist and stiffness (`12-structures-materials-and-manufacturing.md:45–46,102`).
- At 20 kn require peak −Cp plus 0.20 below surface σ=(101325−2591.2)/q=1.821. Refine nose panels. Require quarter-chord |Cm|≤.05, range ≤.02 and integrated trim demand within 80% of available tail moment with restoring pitch slope. Missing tail data blocks release.
- Require root lift loss ≤10% one degree after peak and tip stall ≥2° later in wing incidence, clean and tripped at 5% chord. Shed tip lift first. Check blends every 5% of each interval at matched conditions. Reject drag, suction or moment worse than both parents, or earlier stall than both. Refine near extremes.

## Decision rule fixed before search

**Inferred · OURS.** Match local lift, chord and water. Minimize mean drag per span (q c Cd), equal time per speed, worst of Ncrit 2 and 4. Compare separately with the corresponding surf gull section and A1 Eppler 387. For every zone, its 10 and 15 kn Reynolds numbers and both Ncrit, let P and X denote product and XFOIL Cd. Each reference b and trial t must satisfy

`min(Pb − Pt, Xb − Xt) > max(|Pb − Xb|, |Pt − Xt|)`.

Reject ties against references, missing convergence, extrapolation, fit error over 0.00065 chord, confidence below 0.90 or any failed limit (`09-optimization-strategies.md:268,298`). Require the same at 20 kn for release. An unchecked point blocks the claim. Agreement can share bias. Reserve “optimized” until transition-sensitive 2D RANS and trimmed 3D checks confirm the ranking.

## Compare smoothness

**Inferred · OURS.** At 15 kn, each zone and each Ncrit, show two comparisons at matched lift. Use central differences at ±0.5°.

1. **Gust sensitivity** = (dcl/dα)/cl, fractional lift change per degree.
2. **Nose response** = d(max(−Cp over first 10% chord))/dα per degree, beside the continuous angle width around cruise with Cd ≤1.10×minimum attached Cd. Report zero outside and unknown at unresolved ends.

Compare sections only. Neither measures feel, trailing-edge tone or laminate damping.

## Build and check

**Inferred · OURS.**

1. Save versioned station shapes and assignments. Reopen and measure actual placed gaps, depth and fit.
2. Store one result per shape hash, station, method version, Re, angle and Ncrit. Replay both references. Remove one point and prove ranking stops. Check section stall in 2D, wing stall order and trim in 3D.
3. Project results onto Notebook’s **2D Section & Cp** card (`NotebookWorkspaceView.axaml:637–642`). Choose Root, Mid or Tip and speed. Compare “Current”, “Trial” and “E387”. Show “Outside checked range” or “Missing result” with reason. Test keyboard selection and both Ncrit rows. “Keep current” stays selected until “Use trial” passes checks and the rider chooses it.
