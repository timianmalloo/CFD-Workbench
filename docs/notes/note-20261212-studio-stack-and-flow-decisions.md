---
id: note-20261212-studio-stack-and-flow-decisions
title: "Decision Note: Retain C#/.NET 10 + Avalonia + Silk.NET over Full Rust Port, and WSL2-Native ParaView-Free Flow Pipeline"
type: decision-note
status: accepted
owner: "@timianmalloo"
phase: specification — /specify session exhaust (V17)
tags: [decision-note, stack, rust, dotnet, avalonia, silk-net, openfoam, wsl2, paraview, stiffness, studio]
links:
  - { to: proposal-cli-centric-cfd-experience, rel: refines }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: adr-application-stack, rel: depends-on }
  - { to: adr-0009-cad-first-shell, rel: relates-to }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: kb-hw-visualization, rel: depends-on }
  - { to: kb-hw-structures-materials-and-manufacturing, rel: depends-on }
review-by: "2027-06-12"
summary: >-
  Records five load-bearing product and technical decisions delegated by the operator during the
  2026-12-12 CLI-Centric CFD Studio transition: (1) retain C#/.NET 10 + Avalonia + Silk.NET GPU
  over a full Rust port based on 214,746 verified repo LOC and licensing/accessibility constraints;
  (2) retire duplicate AI surfaces while keeping the 7-area Manual Workbench as a complementary
  workspace toggle; (3) run 100% ParaView-free flow reduction inside WSL2 OpenFOAM v2512 while
  delivering six hydrofoil-specific capabilities beyond ParaView; (4) ship Tier-0 polygon inertia
  plus in-process C# Tier-1 1D coupled composite beam sizing; and (5) run 1-3 point serial OpenFOAM
  queues with CPU GAMG default and measured >=250k-cell GPU petsc4Foam unlock.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Decision Note: Studio Stack (C#/.NET 10 vs. Rust) & WSL2 Flow Pipeline

- **Date:** 2026-12-12
- **Authority:** Operator rulings + explicit operator delegation (`human`, session `proposal-cli-cfd-20261212`: *"I am looking to this ai model to make the hard decisions for me"*)
- **Feeds:** [`docs/specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md)

---

## Decision 1 — Retain Native C#/.NET 10 + Avalonia + Silk.NET GPU (Reject Full Rust Rewrite)

**Question (delegated by human, Q1 / Reaction #3):** Should CFD-Workbench port wholesale to Rust now to achieve the cleanest native CLI-centric + 3D flow experience on Windows x64 and ARM64, or build on the existing C#/.NET 10 + Avalonia stack?

**Measured repository & ecosystem evidence:**
1. **Verified asset scale:** Direct line count on `proposal/cli-centric-cfd-experience` (`b2cd7a97`) measures **284 `.cs` source files (`112,245 LOC`)**, **36 `.axaml` views (`5,910 LOC`)**, and **237 `.cs` test files (`96,591 LOC`)** — **214,746 verified lines** covering exact-rational `BigInteger` B-spline/Bernstein geometry certification (`CERT-FEAS`, `IDENT-CV`), `FoilDSL 4.3` lossless parsing/editing, `ProjectStore` atomic persistence (`STORE-ALIAS`, `DATA-E..H`), 77-section catalog, `PanelMethod`/`NeuralFoil`/`VortexLattice`/`StripCoupler`, WSL2 OpenFOAM v2512 orchestration (`ADR-0014`), DPAPI `OsCredentialStore`, `PromptRedactor`, `AssistantEvalSuite`, and the complete 7-area Manual Workbench.
2. **Complementary 7-area workbench requirement (human Q2):** Retaining the 7-area layout as a 1-click complementary manual-tweak workspace toggle comes **for free** on the current stack (zero state serialization, shared `AuthoringSession`). A full Rust port would force either rewriting all 7 manual CAD/Analysis/Sweep/Export areas or maintaining a broken split-process bridge.
3. **Compute & GPU reality:**
   - **Full CFD (99% of compute wall time)** executes inside **OpenFOAM ESI v2512 (C++ / CUDA `petsc4Foam`) in WSL2** (`ADR-0014`). Client language changes OpenFOAM runtime by **0.0%**.
   - **Local fast physics + 1D beam** executes in `< 1.5 s` in `.NET 10` today.
   - **3D Flow Studio rendering** is GPU-bound. Avalonia 11.3.14 natively exposes `OpenGlControlBase` / `Avalonia.Vulkan` and `Silk.NET` (MIT) binds directly to OpenGL/Vulkan/Direct3D on Windows x64 and ARM64 at 60+ fps with zero WebView2 overhead.
4. **Rust GUI trade-offs on Windows x64/ARM64 (`COMMIT-02` & `U16`):**
   - `Slint` non-GPL commercial desktop terms conflict with `COMMIT-02` permissive-only (`MIT / BSD / Apache-2.0`) policy.
   - `egui` (MIT/Apache-2.0) uses immediate-mode debug-style chrome that works against calm Apple/Rams typographic hierarchy, rich selectable streaming text, and multi-window OS floats (`ADR-0009`).
   - `iced` / `gpui` remain less mature than Avalonia on Windows ARM64 UI Automation (`UIA`) trees and native Windows menus/dialogs.

**Decision:** **Stay on C#/.NET 10 + Avalonia 11.3.14 + Silk.NET GPU + ScottPlot 5 (all MIT) for Windows x64 and Windows ARM64.** If an isolated compute kernel ever benefits from Rust SIMD/crates later, expose it strictly as a tiny C-ABI `.dll` behind P/Invoke without discarding 214k LOC of hardened domain and test code.

---

## Decision 2 — Workspace Consolidation & Older UI Retirement

**Source:** `human` (Reactions #1, #2, Q2).
- **CFD Studio** (sparse CLI stream + top precision toolbar + contextual tooltips + adaptive right side pane) becomes the **primary default workspace**.
- **Retire duplicate AI surfaces:** Studio **absorbs and retires** the standalone Wave 13B `AI-Guided Design Notebook` view and the separate Area 2 `Guided AI Sidebar` so the product maintains **one** conversational/CLI metaphor instead of three.
- **Complementary Manual Workbench toggle:** The existing 7-area layout (`Setup · CAD · Analysis · Experiment · Run · Results · Export`) remains accessible via a 1-click **`Studio ⇄ Manual Workbench`** toggle in the top toolbar, operating as a supporting precision-tweak surface over the **exact same in-memory `AuthoringSession`**.

---

## Decision 3 — 100% WSL2-Native ParaView-Free Flow Pipeline & Six Beyond-ParaView Capabilities

**Source:** `human` + delegated synthesis (Q3).
- **Zero ParaView dependency:** All 3D flow reduction runs **inside the existing `cfdw-openfoam2512-arm64` WSL2 distro** using OpenFOAM ESI v2512 native `functionObjects` (`surfaces` VTK binary `.vtp`, `streamLines` RK4, `Q`, `Lambda2`, `wallShearStress`, `yPlus`, `Cp`, `isoSurface`) and `foamToVTK -noInternal`. Each operating point reduces to a `15–35 MB` binary bundle read directly by C# — **no ParaView or `pvbatch` installation required**. (`ParaViewHandoff` remains an optional menu/command export when ParaView is installed.)
- **Six capabilities over and above ParaView:**
  1. **Zero-pipeline 1-click hydrofoil lenses** (`Suction & Cavitation`, `Boundary-Layer Shear τ_w`, `Wake & Tip Vortex`, `Span Load & Flex`) replacing manual 9-filter VTK graphs.
  2. **Live in-situ mid-solve field snapshots** streaming surface `Cp`, `−Cp > σ` pockets, and `τ_w` reversal zones as OpenFOAM iterates.
  3. **Flow-to-`FoilDSL` geometric causality:** hovering or clicking a cavitation peak or separation pocket identifies the governing `FoilDSL 4.3` station (`η`), camber/thickness, or tip corner and offers a 1-click CLI refinement command.
  4. **Multi-fidelity station overlay:** real-time span scrubber (`η ∈ [0, 1]`) overlaying 3D OpenFOAM `−Cp(x/c)` against 2D XFOIL/NeuralFoil/PanelMethod `−Cp(x/c)` and `σ(V, h_ref)` without averaging (`ANA-06`).
  5. **Rider & ITTC seawater physical anchoring:** local cavitation inception speed `V_crit` rendered directly in **knots**, constant-load rider trim (`W`), and automatic `h/c < 5` / `Fr_h` free-surface flags (`A5.1`).
  6. **Locked-scale revision flow diff (`r_a vs r_b`):** synchronized camera wipe and `ΔCp` / `ΔCf,x` comparison across design iterations.

---

## Decision 4 — Stiffness Fidelity: Tier-0 Polygon Inertia + In-Process C# Tier-1 1D Coupled Composite Beam

**Source:** delegated by `human` (Q4).
- Ship **both** Tier-0 exact section-polygon properties (`I_xx`, `I_solid`, `I_skin`, Bredt–Batho `J`) **and** an in-process deterministic C# **Tier-1 1D Coupled Composite Beam** (`K_s u = f_hydro(u + θ)` static hydroelasticity + bend–twist coupling `K`, ~350 LOC, `< 15 ms`, verified against the `Ng et al. 2024` / `DCFoil.jl` Moth T-foil benchmark in `KB 12`).
- Preserves mandatory `Structures & Materials` hard boundary: **sizing and bend–twist coupling estimate only — never structural sign-off** (local buckling, ply drops, fatigue, and impact marked `"Not assessed"`).

---

## Decision 5 — Multi-Point OpenFOAM Queue & GPU `petsc4Foam` Threshold

**Source:** delegated by `human` (Q5); external headless CLI REPL deferred post-MVP per `human` (Q6).
- `SimReq 1.0` supports **1 to 3 operating points per experiment**, executed **serially** on the local Windows host so multi-core WSL2 OpenFOAM never thrashes 16–32 GB RAM; completed points stream immediately into the Flow Studio while remaining points run.
- **CPU GAMG** is the default pressure solver; **NVIDIA GPU `petsc4Foam`** unlocks automatically when `SolverSetup` verifies a CUDA-qualified distro receipt **and** cell count is `≥ 250,000` (above the small-mesh crossover noted in `ADR-0014`), always recording the solver-log-verified arm.
