---
id: kb-modern-wingfoil-benchmarks
title: "Knowledge base: modern cutting-edge wingfoil front-wing benchmarks (KT, F4, F-One, AXIS), pump-takeoff sizing physics, and planform outline inventory"
type: knowledge
status: active
owner: "@neon-wave7-coordinator"
phase: knowledge
tags: [hydrofoil, wingfoil, benchmarks, kt-foiling, f4-foils, f-one, axis-foils, planform, outlines, aspect-ratio, pump-takeoff, council-seeding]
links:
  - { to: kb-hydrofoil-3d-wing-optimization, rel: refines }
  - { to: kb-hydrofoil-workbench, rel: refines }
  - { to: kb-hw-foil-section-catalog, rel: depends-on }
  - { to: proposal-multi-model-rigor-foil-design, rel: relates-to }
  - { to: investigation-foil1-meshing-and-wingfoil-sizing, rel: relates-to }
review-by: "2027-06-27"
summary: >-
  Sourced, confidence-labeled engineering synthesis of 2025-2026 production high-modulus and ultra-high-modulus
  carbon wingfoil front wings across KT Foiling (Solus, Atlas, Nomad), F4 Foils (GP Orca), F-One (SK8, Eagle,
  Seven Seas), and AXIS Foils (Spitfire, ART v2, ART Pro, Fireball, Surge). Explains why experienced 90+ kg
  riders comfortably ride 600-700 cm² high-efficiency foils in 10-12 kn wind via hand-wing unweighting,
  dynamic pump release, and 1.35-1.85x apparent-wind cruise speed, and defines clean-room parametric planform
  outlines and AI Council sizing priors under COMMIT-02.
---

# Modern cutting-edge wingfoil front-wing benchmarks & sizing physics

**Compiled:** 2026-12-27 · **Lead:** Domain Researcher (Neon Coordinator, reviewed by Carbon Owner)  
**Scope:** Grounds CFD-Workbench's `PlanformOutlineCatalog`, `InfeasibleParameterGriller`, `MultiFidelityGoalSeeker`, `OfflineWingStrategist`, and `CouncilContextPacketBuilder` in verified manufacturer geometry tables (`KT Foiling`, `F4 Foils`, `F-One`, `AXIS Foils`) and coupled wind/pump/apparent-wind wingfoil flight mechanics.

> **Licensing & `COMMIT-02` clean-room guardrail (`Verified`):** Only publicly published macro dimensions (projected area $\text{cm}^2$, wingspan $\text{mm}$, aspect ratio $AR$, max chord $\text{mm}$, thickness bands $t/c$, and qualitative outline/arch topology) are recorded here. Zero proprietary 2D airfoil coordinates or CAD surfaces from commercial manufacturers are copied or bundled; all CFD-Workbench presets emit clean-room parametric `FoilDSL 4.3` B-splines paired exclusively with `Gen`-class catalog profiles (`cfdw-*` and analytical NACA 6/6A/16 series).

## Index of files

1. [Manufacturer specifications, pump-takeoff physics & parametric outline inventory](benchmarks-outlines-and-sizing.md) — Verified dimensions across KT, F4, F-One, and AXIS lineups; derivation of `90+ kg` @ `10 kn` wind takeoff/cruise lift coefficients; and the 9 parametric planform outline presets + AI Council prompt-augmentation priors.
2. [What production front wings measure](front-wing-measurements.md) — sourced root chord and thickness, one row for each size, with the script that prints the statistics.
3. [Front-wing estimates made by an AI assistant](front-wing-ai-estimates.md) — leads only, not measured, kept apart from 2.

## Headline findings (confidence-labeled)

1. **Modern HM/UHM carbon wingfoil front wings for `85–95+ kg` intermediate-to-advanced riders in `10–25 kn` wind cluster at `600–790 cm²` (`AR 8.1–14.0`), NOT `850–1,100 cm²` (`Verified` — manufacturer spec tables + operator ground truth).** Representative production examples actively ridden by `85–95 kg` riders in `10–15 kn` wind include the **KT Solus `650`** (`650 cm²`, `955 mm` span, `AR 14.0`), **KT Atlas `680`** (`680 cm²`, `850 mm` span, `AR 10.6`), **KT Nomad `700`** (`700 cm²`, `780 mm` span, `AR 8.7`), **F4 GP Orca `685`** (`685 cm²`, `920 mm` span, `AR 12.0`), **F-One SK8 `650` / `750`** (`650–750 cm²`, `725–775 mm` span, `AR 8.0–8.1`), **F-One Eagle `690`** (`690 cm²`, `820 mm` span, `AR 9.7`), **AXIS ART v2 `819`** (`674 cm²`, `819 mm` span, `AR 10.0`), **AXIS ART Pro `851` / `901`** (`634 / 686 cm²`, `AR 11.6–12.0`), and **AXIS Fireball `880` / `940`** (`604 / 689 cm²`, `AR 12.8`).
2. **Equating true wind speed (`10 kn`) or displacement pre-planing speed (`8 kn`) with steady un-pumped `1g` hydrofoil flight over-predicts required wing area by `35–65%` (`Verified` — hydrodynamic derivation).** In `10 kn` true wind on an `85–88 L` displacement/semi-sinker board, an experienced `90+ kg` rider (`~98 kg` / `961 N` total system mass) pumps a `5.5–6.5 m²` hand-wing while pumping the board (`2.0–2.5 Hz`): upward hand-wing force unweights `~15–22%` of static weight during release (`F_foil_release ≈ 760–815 N`), hull/foil pumping accelerates board water speed to **`10.2–11.5 kn`** (`q ≈ 14.1–17.9 kPa`, requiring $C_L \approx 0.70\text{–}0.88$ with transient heave peaks $C_{L,\max} \approx 1.18\text{–}1.28$), and once flying on a low-drag `AR 8.5–14` wing ($L/D \approx 15\text{–}22$), apparent wind accelerates steady cruise board speed to **`13.5–19.0 kn` (`1.35–1.9×` true wind speed)** where steady $1\text{g}$ $C_L$ is only **`0.35–0.62`**.
3. **Treating NeuralFoil's `±6.0°` XFOIL validation bracket flag as a hard missing-drag refusal (`ANA-POLAR-ALPHA-OUTSIDE`) artificially capped usable section $C_L$ at `~0.75–0.82` (`Verified` — `IPolarSource.cs:33` vs `NeuralFoilPolarSource.cs:151`).** Cambered low-drag hydrofoil sections reach $C_l \approx 1.05\text{–}1.32$ smoothly between $\alpha = 6.2^\circ$ and $11.5^\circ$ with `analysis_confidence >= 0.88` (well inside NeuralFoil's `[-27.9°, +28.6°]` training envelope). Converting that advisory flag into a hard drag refusal rejected valid `600–750 cm²` wings at low-end trim.
4. **Five distinct planform & arch families dominate 2025–2026 cutting-edge wingfoil design (`Verified` — cross-brand geometry survey):**
   - *Ultra-High-AR Reflex-to-Tip-Camber Glider* (**KT Solus**, `AR 14.0`, reflexed center section transitioning to thin cambered tips, minimal washout `-0.2°..-0.4°`).
   - *High-Camber Low-Sweep Freeride/DW Glider* (**KT Atlas** `AR 10.6`, **F-One Eagle** `AR 9.7`, **F4 GP Orca** `AR 12.0`, `t/c ≈ 8.5–10.2%` `Inferred`, no source, gentle anhedral `-2.5°..-3.5°`, washout `-0.3°..-0.6°`).
   - *Swept Inflected-Tip Surf Carver* (**KT Nomad** `AR 8.7`, **F-One SK8** `AR 8.1`, moderate quarter-chord sweep `4°–6.5°` + inflected/fenced outer tips to arrest breach ventilation during rail-to-rail carving).
   - *Straight-Median Zero-Sweep High-Speed / Surf-Glide* (**AXIS ART Pro** `AR 11.6–12.0`, **AXIS Fireball** `AR 12.8`, **AXIS Spitfire** `AR 6.3–7.8`, straight `0°` quarter/mid-chord median line eliminating pitch-roll coupling in high-G turns, ultra-thin `t/c ≈ 7.8–9.2%` `Inferred`, no source).
   - *Moustache / Compound-Gull Wave Carver* (**AXIS Surge** / compound W-gull surf wings, inboard dihedral rise transitioning to drooped outer anhedral tips for whitewater roll stability + breach air-damming).
