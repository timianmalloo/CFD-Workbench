---
id: proposal-ai-multi-section-wing-goal-seeking
title: "Proposal: Knowledge-Grounded AI Multi-Section 3D Wing Strategy and CLI Goal-Seeking"
type: doc
status: proposed
owner: "@neon-foil-proposal"
phase: proposal — /create-proposal (exploratory, not an accepted specification)
tags: [proposal, hydrofoil, multi-section, optimization, ai-workflows, cli-shell, studio, goal-seeking, knowledge-corpus]
links:
  - { to: kb-hydrofoil-3d-wing-optimization, rel: depends-on }
  - { to: kb-hydrofoil-3d-wing-principles, rel: depends-on }
  - { to: kb-hydrofoil-3d-wing-sources, rel: depends-on }
  - { to: proposal-cli-centric-cfd-experience, rel: relates-to }
  - { to: proposal-solve-sweeps-and-optimization, rel: relates-to }
  - { to: proposal-gpu-accelerated-simulation, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: spec-foildsl, rel: depends-on }
review-by: "2027-06-17"
summary: >-
  Exploratory proposal (not an accepted specification) for how CFD-Workbench's AI and CLI-like Studio
  experience use a structured hydrofoil design knowledge corpus to synthesize and goal-seek optimized
  multi-section 3D wings (spanwise foil triples, planform/AR/taper/sweep, dihedral/anhedral/gull arch,
  and geometric/aerodynamic twist) from designer intent behind deterministic multi-fidelity physics gates.
---

# Proposal: Knowledge-Grounded AI Multi-Section 3D Wing Strategy & CLI Goal-Seeking

> **Exploratory Proposal — Not an Accepted Specification.**  
> This document frames the problem, builds on the sourced [3D hydrofoil optimization knowledge corpus](../knowledge/hydrofoil-3d-wing-optimization/index.md) (including the reconciled user Gemini synthesis `[K12]`, 9 pp.), compares three distinct architectural approaches, and sketches a concrete Studio CLI workflow so the team can decide direction before `/specify`. Nothing here is built or binding until promoted through `/specify`.

- **Status:** Proposed (exploratory brainstorm)
- **Date:** 2026-12-17
- **Companion HTML views:** [Interactive Proposal Explorer](../../views/gpu-foil-proposal/ai-multi-section-wing-goal-seeking-interactive.html) *(live physics lab, foil matrix, CLI simulator, and `Q1`–`Q5` decision workbench)* · [Static Rendered View](../../views/gpu-foil-proposal/ai-multi-section-wing-goal-seeking.html) *(placed under `views/` to preserve the 100-surface Docs Explorer cap)*
- **Knowledge corpus:** [docs/knowledge/hydrofoil-3d-wing-optimization/](../knowledge/hydrofoil-3d-wing-optimization/index.md)

---

## 1. Problem & Opportunity

When a hydrofoil designer states an application brief in CFD-Workbench Studio (*"90 kg rider, open-ocean downwind glide 9–22 kn with strong pump, stiff carbon build, forgiving tip breach"*), the most consequential design choices happen **before** the first 3D CFD solve:

1. **Multi-section spanwise foil strategy:** Which section at the root (structural depth + high `Re` + junction tolerance), mid-span (cruise `L/D` + wide cavitation bucket), and tip (low-`Re` LSB control + benign stall + breach tolerance)?
2. **Planform outline, AR, taper, and sweep:** Elliptical vs Prandtl bell-shifted spanload, aspect ratio vs tip-Reynolds collapse, and sweep's pitch/roll-yaw/bend-twist coupling.
3. **Dihedral, anhedral, and gull-wing arch:** Balancing roll-yaw tracking, rail-to-rail carving agility, bank tip submergence, and breach recovery.
4. **Geometric + aerodynamic twist (washout):** Balancing inboard-first takeoff stall and root-bending relief against high-speed negative tip lift and pressure-side cavitation.

### Verified Gap in Today's Codebase

Direct inspection of `src/` on `origin/main` (`9d6147be`) confirms why the designer's concern is real:

| Component | Verified Current State (`src/`) | Consequence |
|---|---|---|
| `RecipeSeeder.cs` | Fixed `cubic-tapered-4cv` planform, **single uniform `ProfileId`** (defaults to `"naca-4412"`), scalar `AnhedralDeg = -5.0`, linear `WashoutDeg = -1.0`, `SweepQuarterChordDeg = 0.0`, scalar `RootThicknessRatio = 0.10`. | Every seeded wing starts with one uniform foil and generic scalar arch/twist regardless of discipline, speed band, or tip Reynolds number. |
| `CatalogData/catalog.tsv` | Already ships **77+ generated `Gen` sections** (`cfdw-surf-118/105`, `cfdw-dw-105/092`, `cfdw-race-085/075`, NACA 4/5/16/6/6A/66(MOD)), but without structured design-envelope metadata (`design_cl`, `re_band`, `cavitation_bucket`, `cm0`, `role`). | Neither the seeder nor an AI strategist can query sections by hydrodynamic role or local `Re`/`σ` fit. |
| `FoilDSL 4.3` | **Already supports** multi-station authored profile blending + 5 independent B-spline channels (`chord`, `twist`, `sweep`, `elevation`, `t/c`) + rounded tip corners. | The geometry representation is already capable of full multi-section, gull-wing, swept, washed-out wings — the gap is synthesis & optimization, not CAD geometry. |
| `OptimizationEngine.cs` | Deterministic Latin Hypercube + Hooke–Jeeves pattern search over continuous control-value deltas of the starting wing; cannot swap section families or arch topologies; lacks stall limit (`FR-092`) and polar coverage below `Re = 2×10⁵` or above `1×10⁶` (`FR-091`). | Even when run, the optimizer is trapped in the starting wing's single-section topology and refuses high-AR narrow tips or >20 kn roots (`OPT-SECTION-DRAG-MISSING`). |

---

## 2. Audience & Design Guardrails

- **Primary user:** A solo hydrofoil designer working in CFD-Workbench's CLI-like Studio shell (`/grill`, `/edit`, `/solve`, `/compare`) who wants the AI to reason like an experienced hydrodynamicist + composite engineer, propose principled multi-section 3D wing hypotheses, goal-seek toward their stated operating envelope, and show honest solver proof at every step.
- **Non-negotiable engineering guardrails (`Verified` repo contracts):**
  - **Language in, numbers out (`COMMIT-04`, `AI-03`):** The AI never invents performance numbers or emits raw `.dat` coordinates; every candidate compiles into `FoilDSL 4.3` (`GeometryStatus.Certified`) and every claimed metric comes from a pinned deterministic solver with provenance.
  - **High-fidelity authority (`COMMIT-01`):** Surrogates/VLM prune and rank candidates; 3D RANS (OpenFOAM / SU2 via `solver-time select`) verifies leaders before any performance claim is accepted.
  - **Offline & BYOK honesty (`AI-01`, `AI-04`, `AI-06`):** The deterministic knowledge rulebook, multi-section seeder, and physics goal-seeker must remain usable offline via structured CLI flags even when no BYOK LLM is connected.

---

## 3. Alternative Approaches Compared

### Option A — Knowledge-Augmented Prompting Only (LLM + RAG → `/edit` turns)

Load the hydrofoil knowledge corpus into the Studio AI's system context / retrieval store. After `/grill`, the LLM directly emits a sequence of typed `/edit` commands (choosing sections, planform, arch, and twist by reasoning alone) and reads back single-point evaluations.

- **Pros:** Smallest engineering footprint; zero changes to `OptimizationEngine`; immediately conversational.
- **Cons:**
  - Directly hits the verified Text2CAD / ChatCFD failure mode (`KB 10 Finding 8`): LLMs produce geometrically valid wings whose coupled 3D trade-offs (e.g., washout causing high-speed pressure-side cavitation or tip `Re` collapse) are silently suboptimal.
  - Non-reproducible across model turns/versions; no systematic Pareto frontier (`drag` vs `cavitation speed` vs `stiffness`); high token spend per iteration.

### Option B — Pure Black-Box Mixed-Integer Physics Optimization (No AI Strategist)

Skip LLM synthesis entirely. Extend `OptimizationEngine` to search directly over discrete `(root_section, mid_section, tip_section)` triples × arch topology × continuous B-spline control points (`30–50` variables) using mixed-variable NSGA-II or multi-fidelity Bayesian optimization.

- **Pros:** Fully deterministic, reproducible, zero LLM cost, mathematically explores coupled trade-offs inside the solver's model.
- **Cons:**
  - Curse of dimensionality (`Martins & Ning`, `KB 09 Finding 6`): gradient-free search explodes past ~10–15 variables (`103 → >32,000` evaluations at 30 vars), turning interactive Studio iteration into hours before producing a single wing.
  - Poor translation of qualitative designer intent (*"loose surf rail-to-rail carve"*, *"forgiving swell-tip breach"*) into coupled arch/sweep/outline priors without an explicit design-principles layer.
  - High risk of optimizer exploitation (`Drela 1998`, `Garg 2017`): chasing loopholes in VLM/strip physics (e.g., razor-thin tips or unbounded span) unless constrained by rich domain priors.

### Option C — Hybrid "Knowledge-Guided Archetype Hypothesis → Multi-Fidelity Goal-Seeking" (**Recommended**)

Split **strategic synthesis** (low-dimensional, knowledge-grounded, interpretable) from **quantitative tuning & proof** (deterministic, multi-point, multi-fidelity physics):

```text
Designer Input (/grill)
        │
        ▼
[1. FoilReq 2.0 + Deterministic Envelope]
    Computes CL_req(V), Re(V, c), sigma(V, h), stiffness & class bounds
        │
        ▼
[2. Knowledge Corpus + Section Metadata Index]
    Structured K3D-* principles + catalog envelopes (design_cl, Re, t/c, Cm0, bucket)
        │
        ▼
[3. AI Design Strategist (/hypothesize) — or Offline Deterministic Archetype Presets]
    Proposes 2-4 distinct, rule-cited 3D wing archetypes:
      (root/mid/tip section triple + planform/spanload + arch/sweep + twist prior)
    Compiled via Multi-Section RecipeSeeder v2 -> Certified FoilDSL 4.3
        │
        ▼
[4. Multi-Fidelity Goal-Seeker (/goalseek) — Deterministic Physics in the Loop]
    Tier 1 (ms/section): Multi-Ncrit {2,4} 2D section screening across spanwise Re(eta)
    Tier 2 (~1-5 s/eval, ~5-15 min/search, Inferred budget):
                   3D VLM + strip + Tier-0 EI stiffness over catalog triples & B-spline channels
                   (chord, twist, arch, t/c — 8-14 active vars; CST/FFD morphing deferred to P3)
                   -> Pareto front (weighted drag vs V_cav vs deflection/roll proxy)
                   -> Exploitation checks (confidence >= 0.90, no tip neg-lift at V_max)
    Tier 3 (hrs, behind unselected 3D backend adapter):
                   Selective 3D RANS verification (OpenFOAM or sibling gpu/solver-time SU2 path,
                   respecting docs/coordination/second-machine-gpu.md) on baseline + top 1-2 leaders
                   -> discrepancy feedback
        │
        ▼
[5. Studio CLI Review & Lock Loop (/compare, /explain, /lock, /cad, /solve)]
    Every recommendation cites exact K3D-* rule IDs + verified solver numbers (AI-03)
```

- **Pros:**
  - Keeps continuous search inside **8–14 active variables per archetype** where deterministic optimizers converge in minutes instead of days.
  - Every section, outline, arch, and twist choice is **explainable by cited domain principles (`K3D-*`) AND backed by physics numbers**.
  - Works **both** with a BYOK AI strategist (flexible natural-language synthesis & trade-off reasoning) **and** fully offline (deterministic rule-table archetype generator).
  - Reuses verified `origin/main` assets (`FoilDSL 4.3`, `CatalogData/catalog.tsv`, `OptimizationEngine`, and Studio Wave 1–2) without inventing a second geometry truth; integrates cleanly with unmerged sibling proposals/branches (`proposal-cli-centric-cfd-experience`, `proposal-solve-sweeps-and-optimization`, `gpu/solver-time`, and `proposal-gpu-accelerated-simulation`) while keeping P1–P2 100% local/offline on Windows x64 and ARM64 and respecting `second-machine-gpu.md` and the unselected 3D backend boundary (`AGENTS.md`).
- **Cons / Trade-offs:**
  - Requires upfront curation of structured section metadata (`catalog.tsv` / polar envelopes) and the machine-readable `KnowledgeRulebook`.
  - Still depends on closing `FR-091` (Re range), `FR-092` (stall model), and `FR-084` (off-3° 3D validation) before Tier-2 rankings can be trusted across full speed bands.

### Comparison Matrix

| Criterion | Option A (LLM + RAG only) | Option B (Pure Black-Box Opt) | Option C (Hybrid Knowledge + Multi-Fidelity) |
|---|---|---|---|
| Multi-section & arch exploration | Creative, unverified | Combinatorial explosion | Structured 2–4 distinct archetypes, physics-refined |
| Interpretability ("why this tip/arch?") | Plausible prose (risk of hallucination) | Opaque numbers | Rule-ID citations (`K3D-*`) + grounded solver telemetry (`AI-03`) |
| Evaluation speed (Studio interactive loop) | Fast, noisy | Slow (>10k evals) | Tier-1 ms/section; Tier-2 ~5–15 min/search *(Inferred target budget)*; Tier-3 overnight selective |
| Offline operation (`AI-01`) | Unavailable | Full | Full (deterministic archetype fallback) |
| Resistance to physics exploitation | Low | Medium (needs heavy constraints) | High (priors + multi-`Ncrit` + multi-point + Tier-3 check) |

---

## 4. Proposed Architecture of the Knowledge Corpus & CLI Goal-Seeking Experience

### 4.1 Making the Knowledge Corpus Machine-Usable (Not Just Markdown Prose)

The Markdown knowledge base (`docs/knowledge/hydrofoil-3d-wing-optimization/`) stays canonical for human review and governance. Alongside it, `/specify` would define two compact, versioned, read-only tables embedded in Core:

1. **Section Capability Index (`catalog-envelopes.json` — derived from pinned 2D polar runs, never hand-guessed):**
   - Per admitted `Gen` section (including NASA TM 4741 NACA 6/6A/66(MOD)/16 plus license-clean `cfdw-cst/1` parametric archetypes inspired by `MH 32/30`, `HQ/W`, `RG-15`, `AG24–26`, `S7055`, and `H105` per `COMMIT-02`): `t/c`, `x(t_max)` (checking `33–35% c` root spar/M6–M8 boss volume), `camber`, `x(c_max)`, `t_TE` (`0.4–0.6 mm` anti-hum floor), `Cm0` (system trim-drag screening on `560–700 mm` fuselages), valid `[Re_min, Re_max]`, `CL_max(Re)` at `Ncrit ∈ {2, 4}`, `Ncrit = 2 vs 9` chop-fragility delta, suction-peak ventilation air-dam cap (`-Cp_min` across `α = 0°–6°`), cavitation bucket `CL_low(σ)` / `CL_high(σ)`, and compatible span roles (`root`, `mid`, `tip`, `stab`, `mast`).
2. **Design Principle Rulebook (`design-principles.json` — traced 1-to-1 to `K3D-*` IDs in `principles-and-physics.md`):**
   - Discipline priors (AR, taper, spanload target, arch family, sweep band, washout cap, stiffness priority) and the 3-zone spanwise lofting bands (`0–0.25` root `11–12% t/c`, `0.25–0.75` mid `9–10% t/c`, `0.75–0.98` bubble-ramp tip `8–8.8% t/c`).
   - Hard & soft compatibility rules (`K3D-SEC-04` smooth blend, `K3D-SEC-07` tip bubble-ramp LSB guard, `K3D-SEC-08` `Cm0` trim-drag guard, `K3D-SEC-09` 14–22 kn ventilation suction-peak air dam, `K3D-TWIST-02` `Cl_tip(V_max) ≥ Cl_min_bucket`, `K3D-MFG-01` `0.4–0.6 mm` TE & `33–35% c` root spar check).
   - Explicit confidence tags (`Verified`, `Inferred`, `Flagged`) surfaced verbatim to the user whenever a rule influences a candidate.

### 4.2 End-to-End CLI-Like Studio Goal-Seeking Session (Illustrative UX Mockup)

> **[Illustrative CLI mockup — synthetic placeholder numbers, not measured solver output (`AI-03`).]**  
> Every numeric readout below (`q`, `sigma`, `-Cp_min`, `-8.4%`, `25.1 kn`, `1.1%`, `9m 42s`) illustrates the proposed terminal layout and provenance labels only; real sessions would populate every figure strictly from pinned deterministic solver outputs.

Building onto Studio's split-pane CLI direction (`proposal-cli-centric-cfd-experience.md`):

```text
> /grill "90 kg downwind & wave foil, 9-22 kn, strong pump, stiff UD carbon, forgiving tip breach"

[FoilReq 2.0 · P1] Computed operating envelope (15 C seawater, W = 1,050 N, h_ref = 0.45 m):
  Takeoff  9.5 kn -> q = 12.2 kPa, sigma = 8.51  (stall & Re_tip critical)
  Glide   14.0 kn -> q = 26.6 kPa, sigma = 3.91  (primary L/D weight 0.45)
  Fast    22.0 kn -> q = 65.7 kPa, sigma = 1.59  (suction & pressure-side cavitation critical)
  ? Q1/3: Hard span ceiling (e.g. <= 115 cm for wave turning, or open for max glide)?
> 110 cm max, prioritize glide over tight surf turns

> /hypothesize --candidates 3

[AI Strategist · grounded in kb-hydrofoil-3d-wing-optimization v1]
Proposing 3 distinct certified FoilDSL 4.3 archetypes (catalog triples + rule citations):

  A. "Bell-Loaded Gull Glide" (AR 11.2, b = 109 cm, S = 1060 cm2, lambda = 0.32)
     - Sections: cfdw-dw-105 (root 12.0% t/c) -> cfdw-dw-092 (mid 9.6%) -> naca-64-209 (tip 8.5%)
       [K3D-SEC-01, K3D-SEC-02, K3D-SEC-03, K3D-SEC-04, K3D-SEC-08 low-Cm0 trim]
     - Arch & Sweep: flat center 0..30%, -4.5 deg progressive anhedral 30..90%, sweep 4 deg
       [K3D-ARCH-01, K3D-ARCH-02, K3D-ARCH-03, K3D-PLAN-04]
     - Twist: -1.8 deg geometric washout (checked at 22 kn against K3D-TWIST-02)

  B. "Elliptical Mild-Anhedral All-Rounder" (AR 9.8, b = 102 cm, S = 1060 cm2, lambda = 0.40)
     - Sections: cfdw-surf-118 (root) -> cfdw-dw-105 (mid) -> cfdw-dw-092 (tip)
     - Arch & Sweep: uniform -5.0 deg anhedral, sweep 3 deg; Twist: -2.0 deg

  C. "High-Speed Low-Camber Glide" (AR 10.8, b = 104 cm, S = 1000 cm2, lambda = 0.34)
     - Sections: cfdw-dw-105 (root 11.5%) -> naca-64a210 (mid 9.2%) -> cfdw-race-085 (tip 8.0%)
     - Arch & Sweep: mild gull -3.0 deg outer anhedral, sweep 5 deg; Twist: -1.2 deg

> /goalseek --from A,B,C --budget 12m --vary chord,twist,arch,root-tc --hold 90kg

[Goal-Seeker · Tier 1 -> Tier 2 (illustrative placeholder metrics)]
  Tier 1 (2D multi-Ncrit {2,4} spanwise Re screening + ventilation air-dam check):
    A: PASS all 3 stations (Re_tip @ 9.5 kn = 1.68e5; 22 kn -Cp_min = 1.18 <= 1.59)
    B: PASS (higher 22 kn drag due to thicker mid section)
    C: WARN takeoff CL_max margin tight at Ncrit=2 (0.06 < 0.10 target) -> widened root chord
  Tier 2 (VLM + strip + Tier-0 EI stiffness, 96 channel-only evals in 9m 42s [Inferred budget]):
    Pareto leaders (Tier-2 unverified candidates — 3D RANS required for certification):
      #1 A-opt42 : weighted drag -8.4% vs baseline, V_cav_screen = 25.1 kn, 1g tip defl 1.1%
                   (no negative tip lift at 22 kn; min analysis_confidence = 0.94)
      #2 B-opt19 : weighted drag -5.1%, +14% higher takeoff stall margin, -18% roll inertia
    Exploitation checks: PASS (no bound-riding, Ncrit {2,4} spread < 4%)

> /compare A-opt42 B-opt19 --plots spanload,cp-vs-sigma,re-span,ei
> /lock A-opt42 root-profile=cfdw-dw-105
> /solve --candidates baseline,A-opt42 --points 9.5,14,22 --route auto   # optional sibling `solver-time select`
```

### 4.3 Closing the Loop from 3D CFD Back into Knowledge & Optimization

Because the production 3D simulation backend remains unselected (`AGENTS.md`), Tier-3 verification plugs in behind the solver adapter contract (today's WSL2 OpenFOAM ESI v2512 path on Windows x64/ARM64, or optional sibling `gpu/solver-time` / SU2 discrete-adjoint wing morphing per `proposal-gpu-accelerated-simulation.md`, honoring `docs/coordination/second-machine-gpu.md` cross-machine boundaries):
1. Studio computes the exact **Tier-2 vs Tier-3 discrepancy** (`ΔCl`, `ΔCd`, `Δ(-Cp_min)`, `y+ p95`, separation zones) and stores it in the immutable run ledger.
2. If Tier-3 confirms the gain (`A-opt42` beats `baseline` in 3D RANS within convergence bands), the candidate advances to **Verified 3D Candidate** (`P5`).
3. If Tier-3 disconfirms the gain (e.g., 3D mast-junction interference or cross-flow separation wipes out the Tier-2 advantage), the discrepancy is fed back to the AI Strategist as a grounded constraint (`"3D RANS showed suction spike at η = 0.08 junction — increase root t/c or soften inboard camber"`) for the next `/hypothesize` → `/goalseek` round.

---

## 5. Phased Delivery Roadmap (If Promoted via `/specify`)

| Phase | Deliverable | Value Unlocked Alone |
|---|---|---|
| **P0 (Prerequisites — already in backlog)** | Close `FR-091` (section polar Re extension `< 200k` and `> 1M`), `FR-092` (stall margin model), default-on bending limit (`proposal-solve-sweeps-and-optimization`), and `FR-084` (off-3° 3D RANS check). | Makes existing fast optimizer honest across the whole speed & chord range. |
| **P1 (Catalog Envelopes + Multi-Section Seeder v2)** | Generate `catalog-envelopes.json` from pinned 2D polars; upgrade `RecipeSeeder` from single `ProfileId` + scalar anhedral/washout to 3+ stations (`root`/`mid`/`tip`) + arch family (`flat`/`anhedral`/`gull`) + rule-cited `FoilDSL 4.3` emission. | Immediately replaces generic `naca-4412` starting wings with physically matched multi-section baselines — works 100% offline. |
| **P2 (CLI `/hypothesize` + `/goalseek` Tier 1–2)** | Wire `design-principles.json` (`K3D-*`) into Studio AI + offline archetype fallback; run multi-`Ncrit` Tier-1 screening + Tier-2 VLM/strip/stiffness Pareto search + exploitation checks + spanwise plots (`Cl(η)`, `Re(η)`, `-Cp_min(η)` vs `σ`, `EI(η)`). | Interactive goal-seeking from designer brief to ranked multi-section Pareto candidates in minutes. |
| **P3 (Tier-3 3D CFD Verification, CST/Adjoint Morphing & Feedback)** | Unlock per-station 18-param CST / FFD morphing and connect `/goalseek` leaders behind the unselected 3D solver adapter to Studio's 3D sweep queue (`proposal-solve-sweeps-and-optimization`) and optional sibling `solver-time select` (`gpu/solver-time`), feeding 3D RANS deltas back into Studio narratives (respecting `second-machine-gpu.md`). | End-to-end verified 3D hydrofoil synthesis without leaving Studio. |

---

## 6. Open Questions for `/specify`

- **Q1 (Station count & blending freedom):** Should `RecipeSeeder v2` default to 3 authored stations (`root`, `mid`, `tip` at `η = 0, 0.55, 1.0` matching `[K12]`'s 3-zone lofting envelope) or 4 (`root`, `shoulder`, `mid-outer`, `tip`) to decouple mast-junction thickness (`33–35% c` bolt/spar zone) from mid-span cavitation bucket?
- **Q2 (Catalog expansion vs CST morphing in Tier 2):** In P1/P2, should we first add license-clean `cfdw-cst/1` archetypes inspired by `[K12]` (low-`Cm0` speed, `35% c` modular-glide root, low-`Re` bubble-ramp tip) and restrict `/goalseek` to **discrete catalog section triples + `t/c` scaling** before unlocking per-station 18-param CST shape deltas in P3 / SU2 adjoint?
- **Q3 (Roll agility & surface-ventilation proxies):** Which deterministic low-order proxies should represent "carving feel" and 14–22 kn tip-breach tolerance in Tier-2 Pareto scoring (`C_lβ` + roll damping `C_lp` + tip submergence margin at `25°` bank + `[K12]`'s `α = 0°–6°` `-Cp_min` suction-peak air-dam cap)?
- **Q4 (`Cm0` stabilizer trim coupling):** Should P2 evaluate front-wing `Cm0` via a compact-fuselage (`560–700 mm`) stabilizer trim-drag penalty proxy (`K3D-SEC-08`, `Inferred`), or wait until multi-surface assembly (`front + stab + mast`) lands in `FoilDSL`?
- **Q5 (Manufacturing defaults & offline parity):** Confirm `0.4–0.6 mm` finite TE closure (`K3D-MFG-01`) as the default export/assessment floor, and confirm that every `/hypothesize` and `/goalseek` command runs deterministically offline from `design-principles.json` when no BYOK model is configured.

---

## 7. Handoff

Once Q1–Q5 are settled, promote the chosen scope into `/specify` (updating `FoilReq 2.0`, `RecipeSeeder v2`, `catalog-envelopes.json`, and Studio `/hypothesize` + `/goalseek` acceptance criteria) before `/define-architecture` and `/design-slice`.
