---
id: adr-0017-tier1-coupled-composite-beam-stiffness-sizing
title: "ADR-0017: Tier-0 polygon inertia and Tier-1 1D coupled composite beam stiffness sizing in Core.Studio"
type: adr
status: accepted
owner: "@timianmalloo"
phase: "architecture — CFD Studio v2 (studio/v2-cli-centric)"
tags: [adr, studio, structures, stiffness, composite-beam, bend-twist, washout, foildsl, sizing]
links:
  - { to: architecture-cfd-studio, rel: documents }
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: kb-hw-structures-materials-and-manufacturing, rel: depends-on }
  - { to: proof-cfd-studio-spikes, rel: depends-on }
review-by: "2027-06-12"
summary: >-
  Implements deterministic Tier-0 exact polygon cross-section inertia (I_xx, I_zz, J) and Tier-1
  20-element 1D Euler-Bernoulli coupled bend-twist composite beam sizing ([EI, -K; -K, GJ]) inside
  pure zero-I/O CfdWorkbench.Core.Studio (0.09 ms measured, <= 25 ms budget), bounded by mandatory
  sizing-only-not-structural-signoff grammar and UI disclosures.
---

# ADR-0017: Tier-0 Polygon Inertia and Tier-1 1D Coupled Composite Beam Stiffness Sizing in `Core.Studio`

- **Status:** Accepted (Ruling 328, 2026-12-13)
- **Date:** 2026-12-12
- **Deciders:** Owner (`Gemini 4 Carbon`), Coordinator (`Gemini 4 Neon`), Structures & Materials Engineer, Hydrodynamicist, Computational Geometry & Numerical Analyst
- **Context spec/architecture:** [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) (`STU-02`, `STU-03`, `FoilReq 2.0 StiffnessBlock`) · [`../architecture/cfd-studio.md`](../architecture/cfd-studio.md)

## Context

Designers specifying high-aspect-ratio hydrofoils face an immediate physical conflict between **hydrodynamic cavitation ceiling** (which favors thinner airfoil sections `t/c`) and **structural bending/torsional stiffness** (where section bending inertia scales cubically with thickness, `I_xx ∝ c · t^3`). Without a fast deterministic stiffness engine during `FoilReq 2.0` intake and `/edit` iteration, an assistant either ignores stiffness or guesses deflection numbers (`AI-03` violation). However, a 1D beam model does not model 3D ply drop-offs, core shear crushing, local skin buckling, fuselage bolt bearing, or fatigue, so presenting its output as structural certification would be physically dishonest (`KB 12`, `LAB-01`).

## Decision

1. **Pure `Core.Studio` Placement (`STORE-SUBSET` Zero-I/O):** We will implement `StiffnessSizingEngine` inside `CfdWorkbench.Core.Studio` with zero filesystem/OS dependencies:
   - **Tier-0 Cross-Section Properties:** Exact Green's-theorem closed-polygon area moments (`A`, `z_neutral`, `I_xx`, `I_zz`, and Saint-Venant / Bredt-Batho torsional constant `J` for `monolithic_spar` and `skin_over_core` constructions) evaluated across `21` span stations (`N = 20` beam elements) directly from the certified `FoilDSL 4.3` loft (`Placement`).
   - **Tier-1 Coupled Bend–Twist 1D Beam (`[EI, −K; −K, GJ]`):** Admits five vetted `KB 12` material presets (`ud-hm-carbon-175`, `ud-sm-carbon-135`, `woven-carbon-70`, `e-glass-40`, `alu-6061-72`), enforces positive-definite compliance (`EI · GJ − K^2 > 0`), and integrates spanwise bending moment `M(y)` and aerodynamic-to-elastic-axis torque `T(y)` under `load_factor · W / 2` (`1g` cruise and `2g` steep wave-drop envelope) with `KB 12` fiber-bias sign convention (`+fiber_bias_deg` toward LE → nose-down washout `θ_tip < 0`).
2. **Mandatory Sizing-Only Scope Boundary:** `FoilReq 2.0` requires `scope : "sizing-only-not-structural-signoff";` in every `StiffnessBlock`, and every Studio receipt, tooltip, 3D `2g` deflected ghost caption, and `Verdict` row carries the explicit sizing-only disclosure and never uses `LAB-01`-banned words (`certified`, `validated`, `safe`).

## Alternatives Considered

- **Full 3D Shell/Solid CalculiX / Code_Aster FEA in MVP:** Rejected for interactive loop (`> 10–60 s` per edit vs. `0.09 ms` for 1D beam, plus uncollected ply-schedule inputs); explicitly listed as a non-goal in `spec-cli-centric-cfd-studio §A4`.
- **Empirical `AR^3 / (t/c)^3` Scalar Heuristic Without Section Polygon Integration:** Rejected because it ignores real airfoil camber/thickness distribution, taper schedule, `skin_over_core` vs. `monolithic_spar` construction, and composite bend–twist washout coupling (`θ_tip`).

## Consequences

- **Positive:** Sub-millisecond (`~0.09 ms`) physics-grounded thickness-vs-cavitation tension detection at `P1` and live `1g`/`2g` deflection + washout readouts & 3D ghost overlay on every `/edit` or manual CAD drag (`P2`).
- **Negative / Accepted Trade-Offs:** Rigid-mesh OpenFOAM RANS runs in MVP do not feed `θ_tip` back into a multi-iteration fluid-structure loop (static `1g`/`2g` beam twist is reported alongside rigid-mesh CFD in `Verdict` per `STU-08`).
- **Follow-Ups / New Risks:** Pin unit tests against both closed-form cantilever analytical solutions (`< 0.2%` error) and a `Ng et al. 2024` composite hydrofoil benchmark fixture (`≤ 1.5%` tolerance).

## Evidence

- `docs/proof/cfd-studio-spikes.md` Spike S2B (`0.0892 ms` execution, `0.1250%` discretization error, positive-definite coupled compliance `[Verified]`).
- `docs/knowledge/hydrofoil-workbench/12-structures-materials-and-manufacturing.md` (`KB 12` material moduli, washout sign convention, and `Ng et al. 2024` benchmark).
