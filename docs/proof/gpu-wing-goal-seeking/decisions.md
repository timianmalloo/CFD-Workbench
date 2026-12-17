---
id: proof-gpu-wing-goal-seeking-decisions
title: "Local x64-gpu Proposal Decisions - Multi-Section 3D Wing Strategy and CLI Goal-Seeking (D-W1..D-W6)"
type: decision-note
status: proposed
owner: "@carbon-foil-owner"
phase: specification — local x64-gpu proposals (pending arm64 main ruling per Ruling 354)
tags: [decisions, proposals, owner, carbon, hydrofoil, multi-section, optimization, coordination]
links:
  - { to: proposal-ai-multi-section-wing-goal-seeking, rel: refines }
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: rulings, rel: relates-to }
review-by: "2027-06-17"
summary: >-
  Local x64-gpu design proposals D-W1 through D-W6 issued by Carbon for Option C (Hybrid
  Knowledge-Grounded AI Strategist + Physics-Gated Multi-Fidelity Optimizer), resolving Q1-Q5
  locally for x64-gpu prototyping while preserving arm64's exclusive authority to number rulings
  for main per Ruling 354 DR-2.
---

# Local `x64-gpu` Proposal Decisions — Multi-Section 3D Wing Strategy & CLI Goal-Seeking (`D-W1`–`D-W6`)

- **Date:** 2026-12-17
- **Local `x64-gpu` Seat:** Carbon (`@carbon-foil-owner`, `gemini-4-carbon-high`)
- **Coordinator (`x64-gpu`):** Neon (`@neon-foil-coord`, `gemini-4-neon-high`)
- **Selected Direction:** **Option C** (*Hybrid Knowledge-Grounded AI Strategist + Physics-Gated Multi-Fidelity Optimizer*) per [`docs/proposals/ai-multi-section-wing-goal-seeking.md`](../../proposals/ai-multi-section-wing-goal-seeking.md).
- **Authority Scope (Ruling 354 `DR-2`):** These entries are **local `x64-gpu` proposals** guiding off-`main` exploration and prototyping under [`docs/coordination/second-machine-gpu.md`](../../coordination/second-machine-gpu.md). Per **Ruling 354**, Carbon is not an Owner of record for `main`; nothing here binds `main` until ruled and numbered by the `arm64` coordinator in `docs/notes/rulings.md`.

---

## D-W1 — Authored Spanwise Station Count & Blending Default (`Q1`)

- **Ruling ID:** `D-W1`
- **Question:** Should `RecipeSeeder` v2 default to 3 authored spanwise stations (`root`, `mid`, `tip` at `η = 0.00, 0.55, 1.00`) or 4 stations (`root`, `shoulder`, `mid-outer`, `tip`)?
- **Decision:** Default `RecipeSeeder` v2 (`MultiSectionRecipeSeeder`) to **3 authored stations** (`root` `0%`, `mid` `55%`, `tip` `100%`), matching `[K12]`'s 3-zone lofting envelope and `FoilDSL 4.3` (`at root` / `at 55%` / `at tip`), while keeping a **4-station override optional** in the schema (`root`, `shoulder`, `mid-outer`, `tip`).
- **Rationale:** Matches existing `FoilDSL 4.3` linear normalized camber/unit-thickness blending (`K3D-SEC-04`) and keeps active continuous variables inside Option C's `8–14` variable convergence band without blocking explicit mast-junction shoulder decoupling when needed.
- **Guardrails:** Never allow removal of `root` (`η = 0`) or `tip` (`η = 1`); preserve `TipChord.MinimumMeters` (`max(5 mm, 2% c_root)`, Ruling 93), non-crossing LE/TE curves, zero `Math.Pow` in `RecipeSeeder` (Ruling 157), and `GeometryStatus.Certified` `FoilDSL 4.3` compilation.

## D-W2 — Catalog Archetype Expansion vs. CST Morphing in Tier 2 (`Q2`)

- **Ruling ID:** `D-W2`
- **Question:** Should P1/P2 expand the admitted section catalog and search over discrete triples + B-spline channels, or unlock per-station 18-parameter CST/FFD morphing inside Tier 2?
- **Decision:** Add **3 license-clean `cfdw-cst/1` (`Gen`) archetypes** inspired by `[K12]` — (1) low-`Cm0` speed section (`cfdw-speed-082`), (2) `35% c` max-thickness modular-glide root section (`cfdw-glide-root-115`), and (3) low-`Re` bubble-ramp tip section (`cfdw-tip-ramp-084`) — with computed `catalog-envelopes` metadata, and restrict **P1/P2 Tier-2 goal-seeking** to **discrete catalog section triples + `FoilDSL` B-spline channels** (`chord` via LE/TE, `twist`, `arch`/elevation, `t/c`). Defer 18-parameter CST/FFD shape morphing (and adjoint morphing) to **P3**.
- **Rationale:** Eliminates the uniform `naca-4412` bottleneck immediately with license-clean parametric `Gen` foils (`COMMIT-02`) while avoiding gradient-free dimensionality blow-up (`>30` variables) and `LINK`/UIUC redistribution blocks.
- **Guardrails:** Populate every catalog envelope entry strictly from pinned deterministic 2D polar/panel runs (zero hand-estimated numbers, `NG1`/`AI-03`); copy zero coordinates from cite-only `LINK` sections (`COMMIT-02`); use pure managed IEEE-754 arithmetic with zero C-runtime trig/log in `CatalogGenerators` (Ruling 156); keep `t/c` frozen unless a structural stiffness/bending proxy (`EI` / root bending / tip deflection) is active (`Garg 2017`).

## D-W3 — Roll Agility & Surface-Ventilation Screening Proxies in Tier 2 (`Q3`)

- **Ruling ID:** `D-W3`
- **Question:** Which deterministic low-order metrics represent carving/roll agility and `14–22 kn` tip-breach / surface-ventilation resistance in Tier-2 Pareto scoring?
- **Decision:** Adopt the deterministic low-order proxy triad in Tier-2 evaluation and Pareto scoring: (1) **roll-damping / dihedral roll-sideslip proxy** (`C_lp`, `C_lβ`), (2) **`25°` bank tip-submergence margin** (`h_tip(25°) / c`), and (3) **`α = 0°–6°` `-Cp_min` suction-peak air-dam cap** against local `σ(y)` (`K3D-SEC-09`), all explicitly labeled as low-order Tier-2 screening proxies (`AI-03`).
- **Rationale:** Gives arch (`flat` / `anhedral` / `gull`, `K3D-ARCH-01..03`) and outer-panel section selection concrete, deterministic hydrodynamic screening pressure in Tier 2 without claiming two-phase free-surface physics from a single-phase lifting-surface model.
- **Guardrails:** Tag all three outputs in CLI, JSON, and Studio readouts as **low-order single-phase Tier-2 screening proxies** (`Verified` deterministic formula, `Inferred` free-surface correlation; never claiming cavitation or ventilation immunity, `COMMIT-01`/`AI-03`/`LAB-01`); enforce multipoint objectives (`≥ 2` speeds), multi-`Ncrit` `{2, 4}` check, and high-speed negative-tip-lift guard (`K3D-TWIST-02`).

## D-W4 — Front-Wing `Cm0` Stabilizer Trim-Drag Coupling (`Q4`)

- **Ruling ID:** `D-W4`
- **Question:** Should P2 account for front-wing pitching moment (`Cm0`) via a compact-fuselage trim-drag proxy or wait for multi-surface (`front + stab + mast`) `FoilDSL` assembly?
- **Decision:** Include an **optional compact-fuselage (`560–700 mm`) stabilizer trim-drag proxy penalty** (`K3D-SEC-08`, explicitly labeled `Inferred`) in Tier-2 scoring rather than blocking P1/P2 on multi-surface `FoilDSL` assembly.
- **Rationale:** Prevents Tier-2 optimization from exploiting aft-loaded high-`-Cm0` sections whose isolated front-wing drag reduction causes net system trim-drag loss on short pump/downwind fuselages, while keeping P1/P2 scope independent of multi-body assembly CAD.
- **Guardrails:** Emit the `Inferred` confidence label, explicit fuselage lever arm (`560–700 mm`), and assumed tail trim model whenever enabled (`NG1`, `IO6`); degrade cleanly to `"not applied"` when disabled (never a silent zero penalty); keep schema extensible to P3 multi-surface assembly.

## D-W5 — Manufacturing Trailing-Edge Floor & 100% Offline CLI Parity (`Q5`)

- **Ruling ID:** `D-W5`
- **Question:** Should the `0.4–0.6 mm` finite TE closure floor be default, and must the wing strategy/goal-seeking CLI work completely offline without a BYOK LLM?
- **Decision:** Make **`0.4–0.6 mm` finite trailing-edge closure (`K3D-MFG-01`)** a default advisory/assessment floor on generated and evaluated wings (alongside the `33–35% c` root spar/bolt-boss thickness check), and require **100% deterministic offline operation** of `wing brief`, `wing strategize`, `wing goal-seek`, and `wing explain` driven by `design-principles.json` + computed catalog envelopes with **no BYOK LLM required** (`AI-01`, `AI-04`).
- **Rationale:** Protects composite manufacturability and anti-singing TE integrity out of the box while ensuring deterministic, zero-network execution and CI testability across `win-x64` and `win-arm64`.
- **Guardrails:** Offline execution is the canonical tested baseline; an optional BYOK LLM (`AI-06`) may only translate prose into typed inputs/archetype picks compiled via `MultiSectionRecipeSeeder` → `FoilDSL 4.3` and may never emit raw coordinates or unverified numbers (`COMMIT-04`, `AI-03`). Every candidate rationale must cite exact `K3D-*` rule IDs and their `Verified`/`Inferred`/`Flagged` confidence tags and pass `Lab01CopyLint`; breaking the `0.4–0.6 mm` TE floor requires an explicit `Flagged` override.

## D-W6 — Cross-Machine `arm64` Boundary, Execution Scope & Collision-Free ID Allocation

- **Ruling ID:** `D-W6`
- **Question:** How are branch scope, protected Wave-2 files, Desktop Studio UI integration, and ID namespaces governed across `x64-gpu` and `arm64` during autonomous execution?
- **Decision:** Enforce [`docs/coordination/second-machine-gpu.md`](../../coordination/second-machine-gpu.md) strictly on branch **`gpu/foil-design-optimization-proposal`**:
  1. Deliver the full **Core + Analysis + CLI walking skeleton and P1/P2 vertical slices** (`win-x64` and `win-arm64` compatible), including `WingBrief` operating-envelope compilation, computed catalog envelopes + 3 new `cfdw-cst/1` archetypes, `DesignPrincipleRulebook`, `MultiSectionRecipeSeeder`, `WingStrategist` (offline + BYOK contract), `MultiFidelityGoalSeeker` (Tier-1 + Tier-2), and CLI `cfd-workbench wing brief|strategize|goal-seek|explain`.
  2. Keep **Desktop Studio visual integration (Part C UI)** gated behind a documented seam in `docs/proof/gpu-wing-goal-seeking/seams.md` and an `xmsg.jsonl` seam/`note` post to `arm64`.
  3. Allocate IDs strictly within **`FR-145..159`** (sub-range of `FR-140..159`), **`COPY-1450..1499`** (sub-range of `COPY-1400..1499`), and defect-class prefix **`GPU-WING-*`** — verified collision-free against `origin/main` and `gpu/solver-time`.
- **Rationale:** Guarantees zero merge contention with `arm64`'s active Wave-2 tracks (`W2-R1`, `W2-R2`, `W2-S`, `FR-082`, `FR-086`) and sibling `gpu/solver-time` artifacts while delivering a complete, verified CLI + physics product slice ready for `conductor-join.py`.
- **Guardrails:**
  - **Hard-veto path fence:** Zero commits/pushes to `main`; zero edits to `docs/notes/rulings.md`; zero edits (without prior `arm64` seam approval) to `src/CfdWorkbench.Desktop/Studio/**`, `StudioWorkspaceView*`, `src/CfdWorkbench.Analysis/CfdRun/**`, `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs`, `TypedCaseModel.cs`, structured wing mesher files, `src/CfdWorkbench.Analysis/RunSetupRefusals.cs`, or `RunsFolderSetting.cs`.
  - **Rendezvous & gates:** Verify `origin/main` ancestry and `tools/xmsg.py unread --as x64-gpu --mark`; push only `gpu/*` branches; keep all proof/receipt files free of hostnames, Windows user paths, and secrets (`PROOF-PII`); pass `bash tools/run-tests.sh --no-desktop`, `run-verify-gates.py`, and `python tools/check-docs.py` (Python `3.15.3`) before posting `ready` to `arm64` in `docs/coordination/xmsg.jsonl`.
