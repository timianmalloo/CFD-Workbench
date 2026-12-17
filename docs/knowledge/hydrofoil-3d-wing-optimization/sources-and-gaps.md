---
id: kb-hydrofoil-3d-wing-sources
title: "Sources, disconfirming evidence, and open gaps for 3D hydrofoil wing optimization"
type: knowledge
status: draft
owner: "@neon-foil-proposal"
phase: knowledge
tags: [hydrofoil, sources, disconfirmation, risk, optimization, multi-section]
links:
  - { to: kb-hydrofoil-3d-wing-optimization, rel: refines }
  - { to: kb-hydrofoil-3d-wing-principles, rel: relates-to }
  - { to: kb-hw-foil-section-catalog, rel: depends-on }
  - { to: kb-hw-optimization-strategies, rel: depends-on }
  - { to: kb-hw-integration-and-ai-workflows, rel: depends-on }
review-by: "2027-06-17"
summary: >-
  Records authoritative primary sources, adversarial disconfirming evidence against naive multi-section
  blending or LLM-driven wing synthesis, and open repository/research gaps (including the inaccessible
  private Gemini reference document).
---

# Sources, disconfirming evidence & open gaps

## 1. Authoritative sources

| ID | Reference | What it establishes here | Confidence & access |
|---|---|---|---|
| `[K1]` | Eppler, R. & Shen, Y. T. (1979/1981/1985), *J. Ship Research* trilogy (via `kb-hw-foil-section-catalog` [S4–S6]) | Rooftop cavitation-bucket hydrofoil section design (E817/E818/E836–838) and trade-off against low-Re recovery. | Verified via repo KB (accessed 2026-09-20) |
| `[K2]` | Drela, M. (1998), "Pros & Cons of Airfoil Optimization", MIT (via `kb-hw-optimization-strategies` [S1]) | Single-point section optimization creates artificial bubble-filling bumps; multipoint sampling `O(design params)` slightly beyond operating band is mandatory; compact design spaces resist exploitation. | Verified via repo KB |
| `[K3]` | Garg, N., Kenway, G. K. W., Martins, J. R. R. A., & Young, Y. L. (2017/2019), *Ocean Engineering* & cavitation-tunnel validation (via `kb-hw-optimization-strategies` [S2–S3], web verified 2026-12-17) | Multipoint coupled hydrostructural 3D hydrofoil optimization (`A_cav` smooth cavitation area constraint, redistributing camber/twist/thickness/LE radius) beats single-point off-design and validates experimentally (+29% L/D, delayed cavitation, thicker load-bearing sections). | Verified |
| `[K4]` | Ng, G., Yildirim, A., Youngren, H., & Lamkin, A. (2025), *J. Sailing Technology* (AC75 sections, via `kb-hw-optimization-strategies` [S4–S5]) | Multipoint RANS section optimization with explicit minimum-pressure cavitation constraint + mandatory independent-method cross-check to detect optimizer exploitation. | Verified via repo KB |
| `[K5]` | Prandtl, L. (1933); Bowers, A. H. et al. (2016), *NASA TP-2016-219072*; Jones, R. T. (1950) (via `kb-hw-optimization-strategies` [S14–S15] & repo lifting-line spike) | Bell-shaped spanload (`(1−η²)^(3/2)`) gives +22.5% span / −11.1% induced drag at fixed integrated BM; Jones root-BM gives ~+15% span / ~−15% drag (requires non-negative lift constraint). | Verified (including executable spike in repo KB) |
| `[K6]` | Day, S., Cocard, M., & Troll, M. (2019), *CSYS* full-scale Moth T-foil tow tests (via `kb-hw-foil-section-catalog` [S12]) | XFOIL 6.99 free-transition `Ncrit = 4` (~0.6% turbulence) vs towing tank; free-surface image adds ~3% drag area at moderate Froude number. | Verified via repo KB |
| `[K7]` | Aguiar Ferreira et al. (2025), TU Delft, arXiv 2503.18015 (CC BY 4.0, via `kb-hw-foil-section-catalog` [S20]) | Surface-piercing nose/tail/base ventilation stability maps; bistable boundary extends to higher α than previously estimated. | Verified via repo KB |
| `[K8]` | Sharpe, P. & Hansman, R. J. (2025), *NeuralFoil*, arXiv 2503.16323 (via `kb-hw-integration-and-ai-workflows` [S1–S2]) | C∞ XFOIL surrogate with `analysis_confidence` OOD detector; fast 2D screening with explicit trust constraint (`≥ 0.90`), never a physical-accuracy substitute. | Verified via repo KB |
| `[K9]` | Martins, J. R. R. A. & Ning, A. (2022), *Engineering Design Optimization* (Cambridge, via `kb-hw-optimization-strategies` [S6]) | Gradient-free evaluation explosion past ~10–15 variables (103 → >32,000 calls from 1 to 30 vars); multipoint as discrete OUU; multistart requirement for multimodal wing design (Bons et al. 2019). | Verified via repo KB |
| `[K10]` | Foam-Agent / ChatCFD / Text2CAD 2024–2026 benchmarks (via `kb-hw-integration-and-ai-workflows` [S26–S33]) | LLM CFD execution success (82%) exceeds physical fidelity (68%); wrong design-intent headers degrade Text2CAD geometry while staying syntactically valid — empirical basis for `COMMIT-04` (AI proposes hypotheses/typed edits; deterministic physics decides). | Verified via repo KB |
| `[K11]` | CFD-Workbench source & proposals (`RecipeSeeder.cs`, `OptimizationEngine.cs`, `CatalogData/catalog.tsv`, `proposal-solve-sweeps-and-optimization.md`, `proposal-cli-centric-cfd-experience.md`) | Verified current gap: single `ProfileId` (`naca-4412`), fixed `cubic-tapered-4cv`, constant scalar anhedral/washout/sweep, `FR-088`/`FR-091`/`FR-092` optimizer limits. | Verified by direct code inspection (2026-12-17) |
| `[K12]` | User-supplied Gemini hydrofoil synthesis (`foil-gemini.pdf`, 9 pp., read locally 2026-12-17) | Post-Eppler shift (bubble ramps, `Cm0` trim unloading on 560–700 mm fuselages, `Ncrit = 2 vs 9` chop fragility, 14–22 kn surface-ventilation suction-peak air dams `Cp < −1.5`, 10-family comparative matrix, 3-zone spanwise lofting bands, `0.4–0.6 mm` beveled anti-hum TE & `33–35% c` spar/bolt volume). **Scholarship correction:** `[K12]` attributes `PROFOIL` to Eppler — `PROFOIL` is Michael Selig's inverse code (`kb-hw-foil-section-catalog` [S31]); Eppler's code is `PROFIL`. | Secondary synthesis (read 2026-12-17); unverified numerical claims tagged `Flagged` until confirmed by local 2D/3D solver |

---

## 2. Disconfirming evidence & adversarial counter-arguments (Stage 4 DISCONFIRM)

To prevent confirmation bias toward "more geometric complexity = better wing":

1. **Multi-section blending can *hurt* if poorly matched or unverified (`Inferred`):** Blending incompatible foil families (e.g., mismatched max-thickness or max-camber locations) produces distorted intermediate sections with local adverse pressure gradients, worse drag than a single well-chosen modern section, and subtle CNC mold-fairing defects. **Control:** Limit initial multi-section triples to compatible families with smooth `x(t_max)` / `x(c_max)` progression and inspect every interpolated strip polar (`η = 0..1`).
2. **Bell-shaped loading is NOT universally superior to elliptical (`Verified`):** If span is tightly capped (e.g., tight-radius surf carving or travel/class box), elliptical loading beats bell-shaped loading on induced drag. Bell loading only wins when **bending moment / structural weight** is the active constraint and extra span is permitted (`[K5]`).
3. **Washout hurts top-end speed and can trigger pressure-side cavitation (`Verified` physics, `[K3]`):** Adding `−3°` washout to a 32-knot race foil forces tips into negative lift at high speed, creating lower-surface suction spikes and induced-drag losses. Washout must be co-optimized across the full speed band (`K3D-TWIST-02`), not applied as a fixed rule of thumb.
4. **Anhedral and gull wings carry wetted-area and junction penalties (`Inferred`):** Non-planar arches increase arc length (wetted surface `CD_0`) for the same projected horizontal lift span, and sharp dihedral/anhedral bends create junction suction peaks. Non-planar arch choices are justified only when roll-agility, bank clearance, or breach recovery outweighs the ~1–4% projected-lift/wetted-area trade-off (`Flagged` exact magnitude pending 3D RANS comparison).
5. **High-dimensional AI/optimizer search without FR-091/FR-092 produces garbage optima (`Verified`, `proposal-solve-sweeps-and-optimization.md`):** Without a stall model (`FR-092`), any drag minimizer shrinks area until the wing stalls at takeoff. Without extended Re polar coverage (`FR-091`: `< 2×10⁵` for narrow tips and `> 1×10⁶` for fast roots), strip evaluation refuses valid high-AR and high-speed wings (`OPT-SECTION-DRAG-MISSING`).
6. **Low-order models cannot certify tip ventilation, mast-junction interference, or fluid–structure twist (`Verified`):** VLM + strip theory is blind to 3D cross-flow separation, vortex-core cavitation, mast-fuselage horseshoe vortices, and air ventilation. Any Tier-2 "winner" must remain labelled an **unverified candidate** until 3D RANS (and ultimately physical testing) confirms the gain survives.

---

## 3. Open questions & unreviewed inputs

1. **License-clean `cfdw-cst/1` archetype expansion (`Flagged` — pending 2D polar calibration):** `[K12]` highlights MH 32/30, RG-15/14, HQ/W, AG24–26, S7055, and FX 60-126 as high-value hydrofoil design archetypes, none of which carry permissive redistribution licences in UIUC/author sites (`COMMIT-02`). Synthesizing and polar-verifying native `cfdw-cst/1` equivalents (bubble-ramp tip, low-`Cm0` speed, `35% c` spar-volume root) is an open catalog task.
2. **Tier-to-tier ranking correlation (`GAP-06`, `Flagged`):** Whether VLM+strip drag rankings preserve 3D OpenFOAM RANS rankings across multi-section and non-planar (anhedral/gull-wing) candidates is unmeasured in this repo.
3. **Quantitative roll-agility & breach-recovery surrogates (`Flagged`):** No validated low-order metric currently maps `anhedral(η)` + `sweep(η)` + `I_roll` to a rider's subjective "loose carve" vs "locked-in" feel or breach re-entry smoothness; VLM stability derivatives (`C_lβ`, `C_lp`, `C_nr`), tip-submergence margins, and `[K12]`'s `α = 0°–6°` `-Cp_min` air-dam cap (`Cp < −1.5` ventilation threshold) are candidate first-order proxies requiring 3D VOF validation.
4. **Hydroelastic bend-twist coupling (`GAP-02`, `Flagged`):** Swept, high-AR carbon foils change effective twist under 1g–3g loads; `Tier-0` cantilever `EI` sizes static deflection only, not torsional washout/wash-in.
