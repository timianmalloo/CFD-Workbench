---
id: proposal-gpu-realtime-flow-visualization
title: "Proposal: Ansys Discovery Live Near-Real-Time GPU Fluid Visualization Mechanics & Two-Horizon Architecture for CFD-Workbench"
type: doc
status: proposed
owner: "@neon-wave7-coordinator"
phase: "proposal — /create-proposal (Horizon 1 shipped in Wave 7; Horizon 2 Live GPU D3Q19 LBM Explorer shipped in Wave 7B)"
tags: [proposal, gpu, ansys-discovery-live, lattice-boltzmann, directcompute, d3d11, visualization, paraview, streamlines, cavitation, wingtip-vortex, skia, arm64]
links:
  - { to: proposal-gpu-accelerated-simulation, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: refines }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: kb-modern-wingfoil-benchmarks, rel: relates-to }
review-by: "2027-06-27"
summary: >-
  Explains the four GPU architectural pillars behind Ansys Discovery Live's sub-second interactive 3D fluid
  visualizations (explicit GPU Lattice Boltzmann on immersed voxel grids, GPU-resident compute-to-visual
  particle advection and iso-cloud harvesting without full-grid PCIe readback, instant SDF solid-mask hot-swaps
  on CAD/AoA edits, and 1-click shader/canvas visualization presets) and documents CFD-Workbench's two-horizon
  delivery on Windows x64 and Windows ARM64: Horizon 1 (<80 ms 3D VLM+Panel+BL field synthesis + 5 one-click
  ParaView-grade presets, Wave 7) and Horizon 2 (inbox Direct3D 11 DirectCompute cs_5_0 D3Q19 Smagorinsky LES
  Live GPU Fluid Explorer verified at 915.3 MLUPS on NVIDIA RTX Spark N1X with automatic WARP fallback, Wave 7B).
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
  - { by: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, on: 2026-12-29, reason: "Amendment 1: the type allowlist and the surface write cadence follow Ruling 363 and cfd-studio section 9." }
---

# Proposal: Ansys Discovery Live Near-Real-Time GPU Visualization & CFD-Workbench Architecture

> **Status:** **Horizon 1** (`<80 ms` local 3D flow synthesis + 5 one-click ParaView-grade 3D presets + 1 Hz OpenFOAM in-situ streaming) shipped in **Wave 7**; **Horizon 2** (native inbox Direct3D 11 DirectCompute `cs_5_0` `D3Q19` Regularized Smagorinsky LES Live GPU Fluid Explorer + `<10 ms` SDF wing voxel hot-swap + GPU-resident RK2 comet advection & 3D vortex/cavitation iso-cloud harvesting) shipped in **Wave 7B**.  
> **Confidence labels:** **Verified** = observed in repository code (`file:line`), measured hardware GPU benchmark (`SPIKE-GPU-D3D11-LBM`), or published GPU CFD literature; **Inferred** = scaling across third-party laptop GPU tiers.

---

## 1. How Ansys Discovery Live achieves near-real-time GPU visualization while simulations run

When an engineer drags a CAD face or rotates a wing in **Ansys Discovery Live** (`Fluid Flow Analysis Gallery`), glowing 3D streakline comets, velocity vectors, vortex cores, and pressure iso-surfaces respond within **`50–300 ms`** while the simulation continuously evolves. It does **not** run a traditional CPU body-fitted Finite-Volume RANS loop (`mesher -> decomposePar -> MPI simpleFoam -> disk postProcessing -> ParaView filter pipeline`). Instead, it combines four GPU-native techniques (**`Verified` — published Ansys Discovery Live / GPU LBM architecture**):

```mermaid
flowchart LR
    CAD["Live CAD / Section / AoA / Speed Edit"] -->|"1. < 10 ms Immersed SDF Voxel Hot-Swap (No Body-Fitted Remesh)"| VOX["GPU VRAM 3D Voxel SolidMask (Current + WasSolid + Wall Normal)"]
    VOX -->|"2. Explicit D3Q19 Smagorinsky LES Compute Kernel (~915 MLUPS)"| FIELD["GPU VRAM Macro Buffer (U, rho, Cp, Q-criterion)"]
    FIELD -->|"3. GPU-Resident RK2 Comet Advection & Surface/Cloud Harvest (Zero Full-Grid Readback)"| HARVEST["Compact Visual Packet: 3D Comet Trails + Iso-Clouds + Surface Cp/Cf + CL(t)/CD(t)"]
    HARVEST -->|"25-30+ FPS Live Skia 3D Viewport"| SCREEN["Interactive Studio & Results 3D Canvas"]
```

### Pillar 1 — Explicit GPU Lattice Boltzmann Solver (No Global Linear Matrix Solve)
- **Why OpenFOAM `simpleFoam` takes minutes:** Body-fitted Finite-Volume RANS (`ADR-0014`) solves an implicit global sparse pressure-Poisson linear system (`GAMG` / `PCG`) at every iteration across unstructured/hexahedral cells. Sparse matrix synchronization across PCIe/MPI dominates wall time.
- **What Discovery Live runs instead:** An **explicit GPU Lattice Boltzmann Method (LBM)** update on a **regular 3D Cartesian voxel grid**. Every voxel updates strictly from its 19 immediate neighbors (`D3Q19` collide-and-stream with Smagorinsky subgrid eddy viscosity) in a single embarrassingly parallel GPU compute kernel with **zero global linear solver** (`200–1,800 MLUPS` — million lattice updates per second — on laptop/workstation GPUs).

### Pillar 2 — Instant Implicit Voxel Occupancy Hot-Swaps (Zero Body-Fitted Meshing Step)
- Body-fitted CFD (`StructuredWingMesh` or `snappyHexMesh`) must rebuild prism boundary layers whenever tip chord, sweep, or twist changes (`3–40 s` plus `checkMesh` gates).
- Discovery Live updates voxel occupancy (`SolidMask`) directly in **`< 10 ms`** whenever geometry moves, initializing newly uncovered fluid voxels (`WasSolid -> Fluid`) from immediate fluid neighbors without resetting the surrounding 3D velocity field, and rotates the freestream boundary vector $\mathbf{U}_\infty = U_0(\cos\alpha, 0, \sin\alpha)$ in **`< 0.1 ms`** when dragging Angle of Attack (`α`). The wake adapts continuously to the sculpted wing.

### Pillar 3 — Zero Full-Grid CPU↔GPU PCIe Readback (`GPU-Resident Visual Harvest`)
- Traditional CFD writes gigabytes of field snapshots to disk (`0/`, `100/`, `postProcessing/*.raw`), parses ASCII/binary on the CPU, and re-uploads triangles.
- By running **GPU compute harvest & particle-advection kernels** directly against `MacroOut` (`float4(u, rho)`) inside GPU VRAM, only the compact visual geometry (~`150–250 KB` of advected 3D comet trails, wing surface $C_p/C_{f,x}$ probes, and active $Q$-criterion / cavitation iso-cloud splats) crosses PCIe per frame — **zero disk I/O and zero `12.5 MB` full-grid readback per frame**.

### Pillar 4 — Automated GPU Streakline Comets, Iso-Clouds & 1-Click Presets (No Filter Graph Setup)
- Instead of chaining manual ParaView filters (`CellDatatoPointData -> Calculator -> Contour -> StreamTracer -> Glyph -> Tube`), GPU `cs_5_0` compute kernels trace massless 3D particles via RK2 midpoint integration through the live 3D velocity grid, shade tapered comet trails by $|U|/U_\infty$, extract translucent $Q$-criterion vortex plumes and cavitation vapor clouds, and drive all 5 one-click ParaView-grade presets out of the box.

### The Engineering Tradeoff (Why Live GPU LBM Complements Body-Fitted OpenFOAM RANS)
- Cartesian GPU LBM grids at hydrofoil Reynolds numbers ($Re = 2\times 10^5\text{–}1.5\times 10^6$, where $y^+ \approx 1$ requires a **`1.4 μm`** first cell, `StructuredWingMesh.cs:310`) cannot resolve `1.4 μm` viscous sublayers across a `950 mm` wing within interactive voxel budgets. GPU voxel LBM is therefore badged explicitly under `E10` (`Live GPU LBM Explorer (transient voxel preview — not 3D OpenFOAM RANS)`) as an **interactive transient flow-topology, separation, vortex, and trend explorer**, while **body-fitted WSL2 OpenFOAM v2512 (`kOmegaSST`)** remains the quantitative drag-count and $y^+$-verified sign-off tier (`ADR-0014`).

---

## 2. Two-Horizon Architecture Shipped in CFD-Workbench (`Windows x64` + `Windows ARM64`)

Crucial platform constraint (`AGENTS.md`, Ruling 310 D1): CFD-Workbench targets **both Windows x64 (NVIDIA/AMD/Intel GPUs) and Windows ARM64 (NVIDIA Grace-Blackwell / Qualcomm Snapdragon X Elite Adreno GPUs)** with **zero third-party native NuGet redistributable bloat**. Inbox **Windows Direct3D 11 DirectCompute (`C:\Windows\System32\d3d11.dll` + `d3dcompiler_47.dll` + `dxgi.dll`, HLSL `cs_5_0`)** ships natively in every Windows 11 `x64` and `ARM64` installation and provides automatic inbox `D3D_DRIVER_TYPE_WARP` software SIMD fallback on headless CI runners.

| Capability | Horizon 1 (**Delivered in Wave 7**) | Horizon 2 (**Delivered in Wave 7B — Live GPU Flow**) | Tier-3 Sign-Off (**Existing WSL2 OpenFOAM v2512**) |
|---|---|---|---|
| **Physics kernel** | Coupled 3D VLM (`48×3` horseshoe lattice) + spanwise strip + 2D `PanelMethod` + adverse-gradient $C_{f,x}$ + Biot-Savart 3D field (`LocalFlowBundleSynthesizer`) | Inbox **Direct3D 11 DirectCompute `cs_5_0` `D3Q19` Regularized Smagorinsky LES** + immersed SDF wing bounce-back + outflow sponge (`LiveGpuLbmSimulator`) | Body-fitted `StructuredWingMesh` (`y+ ~ 1`, `1.4 μm` first layer) + MPI `simpleFoam` (`kOmegaSST`) |
| **Measured throughput & latency** | **`40–85 ms`** per geometry edit on CPU | **`915.3 MLUPS`** measured on `128×96×64` (`786,432` voxels = `0.86 ms/step`, `<10 ms` SDF hot-swap) on `NVIDIA RTX Spark N1X` (`SPIKE-GPU-D3D11-LBM`) | **`1 Hz` live in-situ checkpoint streaming** (`StudioInSituStreamer`) during `2–8 min` RANS solve |
| **1-click ParaView-grade presets (0 filter setup)** | All 5 presets (`Velocity & Forces`, `Pressure & Separation`, `Streamlines & Slices`, `Wingtip Vortices`, `Cavitation`) | All 5 presets **animated live** + glowing GPU-advected 3D comet streaklines + volumetric $Q$-criterion vortex & cavitation iso-cloud splats + live `Cl(t)/Cd(t)` curves | All 5 presets driven from sealed `.cfdflow.json` (`FlowArtifactExtractor`) |
| **Windows x64 + ARM64 support** | **100% native** (`.NET 10` + SkiaSharp) | **100% native** inbox `System32` DirectCompute (`x64` + `ARM64` hardware GPUs + `WARP` fallback, zero NuGet deps) | **100% native** via `cfdw-openfoam2512-x64` / `cfdw-openfoam2512-arm64` WSL2 distros |
| **Provenance badge (`COMMIT-01` / `E10`)** | `Local 3D VLM + 2D Panel preview` | `Live GPU LBM Explorer (transient voxel preview — not 3D OpenFOAM RANS)` | `3D OpenFOAM RANS` |

---

## 3. Horizon 1 (Wave 7): Out-of-the-Box 1-Click 3D Flow Presets & `<80 ms` 3D Field Synthesis

1. **`LocalFlowBundleSynthesizer` (`src/CfdWorkbench.Analysis/Studio/LocalFlowBundleSynthesizer.cs`):** Synthesizes a provenance-tagged `FlowArtifactBundle` in `< 80 ms` from `AuthoringSession` geometry so every wing shows immediate 3D physics before any solver run.
2. **Five 1-Click ParaView-Grade Visualization Presets (`FlowVisualizationPreset`) in Studio & Area 6 Results:** `Velocity & Forces`, `Pressure & Separation`, `Streamlines & Slices`, `Wingtip Vortices`, and `Cavitation`.

---

## 4. Horizon 2 (Wave 7B): Native Direct3D 11 DirectCompute `D3Q19` Live GPU Fluid Explorer

### 4.1 Verified Hardware Spike (`SPIKE-GPU-D3D11-LBM` — `Verified`)
Before committing to the Wave-7B implementation, a standalone DirectCompute `cs_5_0` `D3Q19` Smagorinsky LES spike was executed on this Windows 11 ARM64 machine:
- **Detected GPU:** `NVIDIA RTX Spark N1X`, `32,754 MB` VRAM, Direct3D Feature Level `11_0` (`0xB000`).
- **Inbox System32 DLLs:** `d3d11.dll`, `d3dcompiler_47.dll`, and `dxgi.dll` verified inbox (`[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]`), zero external NuGet packages required.
- **Shader compilation:** `179.1 ms` one-time per process (cached across simulator sessions).
- **Throughput & stability (`128 × 96 × 64` = `786,432` cells, `120` 3D steps including GPU fence & staging sync):** **`103.1 ms` total (`0.86 ms / step` = `915.3 MLUPS`)**, `NaNs = 0`, $\rho \in [0.9889, 1.0109]$, $|U|_{\max}/U_\infty = 1.357$.

### 4.2 Production Wave-7B Architecture (`src/CfdWorkbench.Analysis/LiveGpu/` & `src/CfdWorkbench.Desktop/Studio/`)
1. **`D3d11ComputeContext` (`src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs`):**
   - Thread-safe (`lock`) Direct3D 11 compute device wrapper probing `D3D_DRIVER_TYPE_HARDWARE` first and falling back cleanly to `D3D_DRIVER_TYPE_WARP` (and a managed C# `Parallel.For` fallback if D3D11 is unavailable), reading real GPU adapter telemetry via `IDXGIDevice -> IDXGIAdapter::GetDesc`, caching compiled `cs_5_0` shader blobs once per process, and releasing all COM resources deterministically on `Dispose()`.
2. **`WingVoxelizer3D` (`src/CfdWorkbench.Analysis/LiveGpu/WingVoxelizer3D.cs`):**
   - Maps `AuthoringSession` `foilDslBytes` onto the 3D Cartesian tunnel (`[-0.55c .. +2.25c] × [-1.30 b/2 .. +1.30 b/2] × [-0.80c .. +0.80c]`) in **`< 10 ms`** using parallel spanwise airfoil-section interior & surface-shell SDF tests, packing `IsSolid` (`bit 0`) and `WasSolid` (`bit 1`) so live CAD / Section / `/edit` changes hot-swap the solid wing inside the running fluid without resetting `FIn`/`FOut`!
3. **`LiveGpuLbmSimulator` (`src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs`):**
   - Dispatches four `cs_5_0` GPU kernels: `InitKernel`, `StepKernel` (`D3Q19` Regularized Smagorinsky LES + `WasSolid -> Fluid` neighbor healing + tilted $\mathbf{U}_\infty(\alpha)$ freestream BCs + 6-cell downstream sponge), `AdvectParticlesKernel` (`768–1,536` 3D massless particles with 8-point RK2 comet trails shaded by $|U|/U_\infty$ and $|\boldsymbol{\omega}|$), and `HarvestProbesKernel` (sampling live LBM wall $C_p$, near-wall $C_{f,x}$, integrated $C_L(t)/C_D(t)$, 3D velocity glyphs, $Q$-criterion vortex iso-cloud splats, and low-pressure cavitation pockets).
4. **Composable Multi-Fidelity Progression in Existing Workbench Primitives (`StudioFlowViewportControl`, `StudioWorkspaceView.LiveGpu.cs`, `ResultsFieldCanvas`):**
   - Rather than parroting external Discovery UI chrome, Wave 7B augments CFD-Workbench's existing sparse industrial primitives so **AI Candidate** (`/wing`, `/seed`) → **Analyze** (`/analyze`, `<80 ms` local physics & stiffness) → **Visualize** (`/visualize`, real-time GPU `D3Q19` LBM transient flow) → **Solve** (`/solve`, 3D WSL2 OpenFOAM v2512 RANS) compose naturally inside one shared session context (`AuthoringSession`, active operating speed `kn` & angle `α°`, `StudioSessionRecord`, and `WorkbenchAuditEntry`).
   - Reuses the existing 5 one-click preset chips (`Velocity & Forces`, `Pressure & Separation`, `Streamlines & Slices`, `Wingtip Vortices`, `Cavitation`), `SectionSliceCard`, `LiveRunStrip`, `LiveCurves`, `SectionCpPlot` (plotting live GPU wall `-Cp(x/c)` directly against the local panel curve), and Area 6 `Results`, adding only a native `Live Flow (GPU)` viewport chip + slim operating-point controls when active.

---

## 5. Resolved Architecture Decisions (Wave 7B)

1. **Inbox Windows DirectCompute (`d3d11.dll` + `d3dcompiler_47.dll` + `dxgi.dll`, HLSL `cs_5_0`) Selected Over Third-Party Native Wrappers:**
   - **Decision:** Use inbox Windows System32 Direct3D 11 DirectCompute (`[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]`) with automatic fallback to inbox `D3D_DRIVER_TYPE_WARP` (and managed `Parallel.For` fallback).
   - **Rationale:** Ships natively on 100% of Windows 11 `x64` and `ARM64` machines with zero third-party native DLL redistribution, verified at **`915.3 MLUPS`** on `NVIDIA RTX Spark N1X`, and operates cleanly alongside Avalonia's Windows compositor.
2. **Single-Phase Sub-Surface `D3Q19` Smagorinsky LES + Hydrostatic Cavitation/Ventilation Coupling Selected for v1:**
   - **Decision:** Run single-phase `D3Q19` Regularized Smagorinsky LES (`128×96×64` interactive hardware grid, `64×48×32` compact WARP grid) coupled with depth-aware hydrostatic cavitation number $\sigma(z)$ inception pockets for sub-10 ms interactive responsiveness, deferring two-phase free-surface Volume-of-Fluid LBM to a future opt-in strut-piercing mode.
3. **Seamless Three-Tier Composition (`Analyze → Visualize → Solve`) Over Standalone UI Chrome:**
   - **Decision:** Bind Local VLM/Panel (`/analyze`), Real-Time GPU LBM (`/visualize` / `Live Flow (GPU)`), and 3D OpenFOAM RANS (`/solve`) to one shared operating context and revision history, preserving strict `E10` provenance labels so fast exploration complements quantitative 3D RANS verification without conflating fidelity tiers.
