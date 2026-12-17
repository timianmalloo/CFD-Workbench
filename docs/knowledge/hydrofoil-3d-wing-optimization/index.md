---
id: kb-hydrofoil-3d-wing-optimization
title: "Knowledge base: multi-section 3D hydrofoil wing synthesis, geometry strategy, and AI goal-seeking"
type: knowledge
status: draft
owner: "@neon-foil-proposal"
phase: knowledge
tags: [hydrofoil, multi-section, planform, dihedral, anhedral, twist, washout, optimization, ai-workflows, cavitation, reynolds]
links:
  - { to: kb-hydrofoil-workbench, rel: refines }
  - { to: kb-hw-foil-section-catalog, rel: depends-on }
  - { to: kb-hw-optimization-strategies, rel: depends-on }
  - { to: kb-hw-integration-and-ai-workflows, rel: depends-on }
  - { to: kb-hw-structures-materials-and-manufacturing, rel: depends-on }
  - { to: proposal-ai-multi-section-wing-goal-seeking, rel: relates-to }
review-by: "2027-06-17"
summary: >-
  Extends CFD-Workbench's hydrofoil knowledge base with coupled 3D multi-section wing synthesis principles:
  spanwise root/mid/tip section blending across Reynolds regimes, planform/AR/taper/sweep trade-offs
  (elliptical vs Prandtl bell spanload), dihedral/anhedral/gull-wing roll-yaw and breach mechanics,
  geometric vs aerodynamic washout, and how an AI-assisted CLI goal-seeker must pair structured domain
  priors with deterministic multi-fidelity physics.
---

# Multi-section 3D hydrofoil wing synthesis & optimization knowledge base

**Compiled:** 2026-12-17 · **Lead:** Domain Researcher (Neon Coordinator, reviewed by Carbon Owner)  
**Scope:** Synthesizes and extends existing repository knowledge (`kb-hw-foil-section-catalog`, `kb-hw-optimization-strategies`, `kb-hw-integration-and-ai-workflows`, `kb-hw-structures-materials-and-manufacturing`) specifically for **3D candidate wing generation and goal-seeking** across section families, planform outline, aspect ratio, taper, sweep, dihedral/anhedral arch, and spanwise twist.

> **Reconciled user reference (`[K12]`, `foil-gemini.pdf`, 2026-12-17):** The user's local Gemini hydrofoil synthesis (`foil-gemini.pdf`, 9 pp.) has been read in full and reconciled into this corpus. Because it is a secondary synthesis rather than a primary wind-tunnel paper or licence grant, its concrete rules (bubble ramps, `Cm0` trim-drag unloading, `Ncrit = 2 vs 9` fragility screening, suction-peak ventilation air dams, 10-family foil comparison, 3-zone lofting bands, and `0.4–0.6 mm` anti-hum TE thickness) are integrated with explicit `Inferred`/`Flagged` labels and strict `COMMIT-02` catalog licensing discipline.

## Index of files

1. [Core principles & coupled 3D wing physics](principles-and-physics.md) — Spanwise multi-section foil strategy, planform/AR/taper/sweep, dihedral/anhedral/gull-wing arch, geometric vs aerodynamic twist, and discipline prior matrices.
2. [Authoritative sources, disconfirming evidence & open gaps](sources-and-gaps.md) — Primary literature citations, adversarial counter-evidence (when multi-section blending, bell loading, washout, or AI synthesis fail), and repository prerequisites.

## Headline findings (confidence-labeled)

1. **CFD-Workbench's current seeder under-uses its own geometry kernel (`Verified` — code inspection).** `RecipeSeeder.cs` emits a single fixed `cubic-tapered-4cv` planform, a single uniform `ProfileId` (`"naca-4412"` default), a single scalar `AnhedralDeg = -5.0`, linear `WashoutDeg = -1.0`, and `SweepQuarterChordDeg = 0.0`, even though `CatalogData/catalog.tsv` already ships 77+ generated sections (including `cfdw-surf/dw/race-*` and NACA 6/6A/66(MOD)/16) and `FoilDSL 4.3` already supports multi-station profile blending and 5 independent B-spline spanwise channels.
2. **A single uniform 2D section is structurally and hydrodynamically suboptimal across a tapered 3D wing (`Verified` — Garg et al. 2017/2019; `Inferred` from Reynolds scaling).** On a tapered wing (`λ ≈ 0.25–0.45`), local chord and Reynolds number drop sharply from root to tip (`Re_tip = λ · Re_root`). The root demands high thickness ratio (`t/c ≈ 11–14%`) for bending stiffness (`I ∝ c · t³`) and mast-junction fillet tolerance, mid-span carries the peak cavitation-bucket and `L/D` duty, and the tip operates at low `Re` where laminar separation bubbles (`LSB`), vortex-core suction, and breach recovery dominate.
3. **Spanload optimality depends on which structural constraint binds (`Verified` — Prandtl 1933 / Bowers NASA TP-2016-219072; Jones 1950; repo spike in `kb-hw-optimization-strategies`).** Unconstrained fixed-span minimum induced drag is elliptical (`Γ ∝ √(1 − η²)`). Under fixed lift and fixed *integrated* bending moment, Prandtl's bell-shaped load (`Γ ∝ (1 − η²)^(3/2)`) permits +22.5% span and −11.1% induced drag (`Verified`). Under fixed *root* bending moment (relevant to mast–fuselage–wing joints), Jones (1950) yields ~15% drag reduction at +15% span (`Verified` citation; non-negative load constraint mandatory to prevent optimizer blow-up).
4. **Anhedral, dihedral, and gull-wing arches govern roll-yaw agility and tip breach — not static induced drag alone (`Verified` — aerodynamics & hydrofoil stability principles; `Flagged` for quantitative breach-recovery thresholds in water sports).** Positive dihedral increases roll self-righting (`C_lβ < 0`) and surface-piercing damping; anhedral reduces roll stiffness for faster rail-to-rail carving and keeps banked tips deeper beneath the free surface; gull-wing / compound arches combine inboard tracking with drooped/arched tips to resist air entrainment along the span, while sweep adds effective dihedral (`C_lβ`) that couples roll and yaw.
5. **Twist must separate geometric washout (`θ(η)`) from aerodynamic twist (`α_L0(η)`) and must be checked at BOTH low-speed takeoff AND top-end speed (`Verified` — Drela 1998, Garg 2017; `Inferred` for high-speed pressure-side cavitation).** Excessive geometric washout protects takeoff tip stall and relieves root bending, but at high speed (low global `CL ≈ 0.10–0.15`) pushes washed-out tips into negative local lift, triggering **pressure-side cavitation** and drag penalties.
6. **Single-point optimization and unconstrained LLM text-to-CAD both fail silently (`Verified` — Drela 1998, Garg 2017, Text2CAD/ChatCFD 2024–2026 in `kb-hw-integration-and-ai-workflows`).** Single-point section optimization grows artificial bumps at transition bubbles (`Drela`); LLM geometry generation frequently produces geometrically valid yet hydrodynamically wrong wings (`KB 10 Finding 8`). Reliable AI goal-seeking must pair **knowledge-grounded archetype hypotheses** with **deterministic multi-point, multi-`Ncrit`, multi-fidelity physics verification** (`COMMIT-01`, `COMMIT-04`, `AI-03`).
7. **Post-Eppler section priorities: bubble ramps, low `|Cm0|` system trim, and surface ventilation air dams (`Verified` mechanics; concrete bands `Inferred`/`Flagged` from `[K12]` + `kb-hw-foil-section-catalog`).** Classical aft-loaded Eppler rooftops (`E817`/`E818`, camber peak `~67% c`, `Cm0 ≈ −0.08 to −0.11`) impose ~2× stabilizer download and front-foot speed sensitivity on compact `560–700 mm` fuselages compared to forward-balanced / mildly reflexed sections (`Cm0 ≈ −0.04 to −0.05`, camber peak `35–42% c`, unloaded final `15%` TE). Modern high-AR designs pair gentle **bubble ramps** at narrow tips (`Re ≈ 1.5–3.5×10⁵`), **`Ncrit = 2 vs 9`** fragility comparisons, **suction-peak caps (`-Cp_min` air dams across `α = 0°–6°`)** to resist **surface ventilation at 14–22 kn** (long before vapor cavitation at ~29–33 kn straight flight), **`33–35% c` max-thickness root volume** for UD spar caps + M6/M8 bosses, and **`0.4–0.6 mm` beveled trailing edges** to prevent brittle resin edges and tonal foil hum.
8. **Licensing separates inspiration from bundled coordinates (`Verified` — `kb-hw-foil-section-catalog`, `COMMIT-02`).** Several widely discussed families (`MH 32/30`, `RG-15/14`, `HQ/W`, `AG24–26`, `S7055`, `FX 60-126`, `E817/E818`, `H105`) lack permissive redistribution licences in UIUC/author sites; CFD-Workbench should encode their **aerodynamic principles** into license-clean **`cfdw-cst/1` 18-parameter Kulfan-CST parametric families** alongside NASA TM 4741 NACA 6/6A/66(MOD)/16 sections rather than bundling unlicenced `.dat` files.

## Design implications for CFD-Workbench

1. **Upgrade seeding from scalar defaults to a Multi-Section Archetype Seeder (`RecipeSeeder v2`):** Admit 3+ authored spanwise stations (`root`, `mid`, `tip` with optional `shoulder`/`arch` stations) paired with catalog metadata (`design_cl`, `re_min`, `re_max`, `tc_pct`, `camber_pct`, `max_camber_xc`, `cm0`, `cavitation_bucket_summary`).
2. **Represent the knowledge corpus as versioned, inspectable Design Principles (`KnowledgeRulebook`):** Every AI hypothesis in Studio CLI must cite explicit rule IDs (e.g., `K3D-SEC-01`, `K3D-PLAN-02`, `K3D-ARCH-01`, `K3D-TWIST-02`) rather than opaque prose.
3. **Close existing fast-optimizer blockers before trusting Tier-2 automated search:** Extending section polar Reynolds coverage (`FR-091`: below 200k for narrow tips and above 1M for 20–30 kn roots), adding a stall limit (`FR-092`), turning bending/stiffness limits on by default (`proposal-solve-sweeps-and-optimization`), and validating off-3° 3D RANS (`FR-084`) are hard prerequisites for automated goal-seeking certification.
4. **Keep high-fidelity CFD as accuracy authority (`COMMIT-01`) behind an unselected 3D backend boundary:** Fast tiers (NeuralFoil/panel + VLM/strip + Tier-0 beam stiffness) run locally offline on both Windows x64 and ARM64 to rank and prune candidates; 3D RANS verification (OpenFOAM or an experimental SU2 CUDA/adjoint path behind an unselected production 3D backend per `AGENTS.md`, respecting `docs/coordination/second-machine-gpu.md` across machines) verifies the baseline and top Pareto leaders.
