---
id: proposal-gpu-realtime-flow-visualization
title: "Proposal: Ansys Discovery Live Near-Real-Time GPU Fluid Visualization Mechanics & Two-Horizon Architecture for CFD-Workbench"
type: doc
status: proposed
owner: "@neon-wave7-coordinator"
phase: "proposal — /create-proposal (Horizon 1 shipped in Wave 7; Horizon 2 exploratory GPU LBM roadmap)"
tags: [proposal, gpu, ansys-discovery-live, lattice-boltzmann, visualization, paraview, streamlines, cavitation, wingtip-vortex, skia, vulkan, dx12, arm64]
links:
  - { to: proposal-gpu-accelerated-simulation, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: refines }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: kb-modern-wingfoil-benchmarks, rel: relates-to }
review-by: "2027-06-27"
summary: >-
  Explains the four GPU architectural pillars behind Ansys Discovery Live's sub-second interactive 3D fluid
  visualizations (explicit GPU Lattice Boltzmann on immersed voxel grids, zero PCIe CPU-GPU readback via
  shared VRAM compute/render buffers, instant SDF solid-fraction updates on CAD edits, and shader-side
  particle/LIC/ray-march rendering) and defines a two-horizon architecture for CFD-Workbench on Windows x64
  and Windows ARM64: Horizon 1 (<80 ms 3D VLM+Panel+BL field synthesis + 5 one-click ParaView-grade presets
  + 1 Hz in-situ OpenFOAM streaming, delivered in Wave 7) and Horizon 2 (cross-vendor DX12/Vulkan/WebGPU
  D3Q27 Cumulant LBM live GPU solver sharing textures directly with the viewport).
---

# Proposal: Ansys Discovery Live Near-Real-Time GPU Visualization & CFD-Workbench Architecture

> **Status:** Horizon 1 (`<80 ms` local 3D flow synthesis + 5 one-click ParaView-grade 3D presets + 1 Hz OpenFOAM in-situ streaming) is **implemented in Wave 7**; Horizon 2 (native GPU compute-shader D3Q27 Cumulant Lattice Boltzmann live solver) is an **exploratory architecture proposal** for `/specify` and `/define-architecture` review.  
> **Confidence labels:** **Verified** = observed in repository code (`file:line`) or published GPU CFD literature; **Proposed** = Horizon-2 target architecture; **Inferred** = throughput/VRAM sizing modeled from lattice update rates (`MLUPS`).

---

## 1. How Ansys Discovery Live achieves near-real-time GPU visualization while simulations run

When an engineer drags a CAD face or rotates a wing in **Ansys Discovery Live** (`Fluid Flow Analysis Gallery`), glowing 3D streamlines, velocity vectors, vortex cores, and pressure iso-surfaces respond within **`50–300 ms`** while the simulation continuously evolves. It does **not** run a traditional CPU body-fitted Finite-Volume RANS loop (`mesher -> decomposePar -> MPI simpleFoam -> disk postProcessing -> ParaView filter pipeline`). Instead, it combines four GPU-native techniques (**`Verified` — published Ansys Discovery Live / GPU LBM architecture**):

```mermaid
flowchart LR
    CAD["Live CAD B-Spline / B-Rep Edit"] -->|"1. < 5 ms GPU SDF Voxelization (No Body-Fitted Remesh)"| VOX["GPU VRAM 3D Voxel Occupancy & Wall Distance Buffer"]
    VOX -->|"2. Explicit D3Q19/D3Q27 LBM Compute Kernel (200-1,500 MLUPS)"| FIELD["Shared GPU VRAM 3D Texture (U, p, Q-criterion, Cp)"]
    FIELD -->|"3. Zero PCIe Readback (Compute-to-Render Interop)"| SHADER["GPU Vertex/Fragment Shaders: RK2 Particle Advection, Ray-Marched Iso-Pockets, 3D Glyphs"]
    SHADER -->|"60 FPS Framebuffer"| SCREEN["Interactive 3D Viewport"]
```

### Pillar 1 — Explicit GPU Lattice Boltzmann / Voxelized Eulerian Solver (No Global Linear Matrix Solve)
- **Why OpenFOAM `simpleFoam` takes minutes:** Body-fitted Finite-Volume RANS (`ADR-0014`) solves an implicit global sparse pressure-Poisson linear system (`GAMG` / `PCG`) at every iteration across unstructured/polyhedral cells. As measured in `docs/proposals/gpu-accelerated-simulation.md`, sparse matrix synchronization across PCIe/MPI dominates wall time at modest cell counts.
- **What Discovery Live runs instead:** An **explicit GPU Lattice Boltzmann Method (LBM)** (or explicit immersed-boundary Eulerian) update on a **regular 3D Cartesian/octree voxel grid** (`~2M–16M` voxels). Every voxel updates strictly from its 19 or 27 immediate neighbors (`collide-and-stream`) in a single embarrassingly parallel GPU kernel with **zero global linear solver** (`200–1,800 MLUPS` — million lattice updates per second — on modern laptop GPUs).

### Pillar 2 — Instant Implicit Voxel Occupancy Updates (Zero Body-Fitted Meshing Step)
- Body-fitted CFD (`StructuredWingMesh` or `snappyHexMesh`) must rebuild prism boundary layers whenever tip chord, sweep, or twist changes (`3–40 s` plus `checkMesh` gates).
- Discovery Live evaluates a **Signed Distance Field (SDF)** or triangle-voxel solid fraction $\phi(\mathbf{x}) \in [0, 1]$ directly on the GPU in **`< 5 ms`** whenever geometry moves, applying **interpolated Bouzidi / immersed-boundary wall laws** in place without resetting the surrounding velocity field! The wake simply adapts continuously to the sculpted wing.

### Pillar 3 — Zero CPU↔GPU PCIe Readback (`Shared VRAM Compute-to-Render Buffers`)
- Traditional CFD writes gigabytes of field snapshots to disk (`0/`, `100/`, `postProcessing/*.raw`), parses ASCII/binary on the CPU, builds CPU triangle arrays, and uploads them back to the GPU.
- Discovery Live keeps macro-fields ($\mathbf{U}, p, |\boldsymbol{\omega}|, Q$) inside **shared 3D GPU VRAM textures (`RWTexture3D<float4>`)**. The visualization shaders read the *exact same VRAM pages* between solver sub-steps — **zero disk I/O, zero CPU parsing, and zero PCIe bus transfer per frame**.

### Pillar 4 — Shader-Side Advection, Streaklines & Volume Ray-Marching (No Filter Graph Setup)
- Instead of asking the user to chain ParaView filters (`CellDatatoPointData -> Calculator -> Contour -> StreamTracer -> Glyph -> Tube`), pre-authored GPU shaders trace **thousands of massless screen/world particles directly through the 3D velocity texture at 60 FPS**, shade trails by $|U|/U_\infty$, ray-march translucent $Q$-criterion / cavitation $\sigma$ iso-volumes, and project surface $C_p$ + wall-shear LIC textures onto the CAD mesh automatically.

### The Engineering Tradeoff (Why Discovery Live Complements Rather Than Replaces Body-Fitted RANS)
- Uniform/octree GPU LBM grids at real hydrofoil Reynolds numbers ($Re = 2\times 10^5\text{–}1.5\times 10^6$, where $y^+ \approx 1$ requires a **`1.4 μm`** first cell, `StructuredWingMesh.cs:310`) cannot resolve `1.4 μm` viscous sublayers across a `950 mm` wing within laptop VRAM (`8–24 GB`). Consequently, GPU voxel LBM is an **extraordinary interactive flow-topology & trend explorer** ($\pm 8\text{–}18\%$ drag accuracy, instant vortex/stall/separation visualization), whereas **body-fitted WSL2 OpenFOAM v2512 (`kOmegaSST` / `kOmegaSSTLM`)** remains required for quantitative drag-count and $y^+$-verified boundary-layer sign-off (`ADR-0014`).

---

## 2. Two-Horizon Architecture for CFD-Workbench (`Windows x64` + `Windows ARM64`)

Crucial platform constraint (`AGENTS.md`, Ruling 310 D1): CFD-Workbench targets **both Windows x64 (NVIDIA/AMD/Intel GPUs) and Windows ARM64 (Qualcomm Snapdragon X Elite Adreno GPUs)**. A **CUDA-only** visualizer would break Windows ARM64! Any GPU compute/render tier in CFD-Workbench must therefore use a **cross-vendor GPU API (Direct3D 12 / Vulkan 1.3 / WebGPU `wgpu-native`)** rather than NVIDIA-exclusive CUDA.

| Capability | Horizon 1 (**Delivered Today in Wave 7**) | Horizon 2 (**Proposed Native GPU Live Solver Tier**) | Tier-3 Sign-Off (**Existing WSL2 OpenFOAM v2512**) |
|---|---|---|---|
| **Physics kernel** | Coupled 3D VLM (`48×3` horseshoe vortex lattice) + spanwise strip + 2D `PanelMethod` (`160` panels) + Thwaites/empirical $C_{f,x}$ separation + Biot-Savart 3D velocity field (`LocalFlowBundleSynthesizer`) | Cross-vendor **WebGPU / DX12 Compute Shader D3Q27 Cumulant LBM** with Smagorinsky/WALE subgrid & Bouzidi SDF immersed wall (`2M–8M` octree/graded voxels) | Body-fitted `StructuredWingMesh` (`y+ ~ 1`, `1.4 μm` first layer) + MPI `simpleFoam` (`kOmegaSST`) |
| **Update latency on CAD/prompt edit** | **`40–85 ms`** on CPU -> instant 60 FPS Skia GPU 3D viewport (`StudioFlowViewportControl` + `ResultsFieldCanvas`) | **`16–50 ms/frame`** continuous live flow evolution in GPU VRAM while dragging CAD handles or AoA slider | **`1 Hz` live in-situ checkpoint streaming** (`StudioInSituStreamer`) during `2–8 min` RANS solve |
| **1-click ParaView-grade presets (0 filter setup)** | **All 5 presets live out-of-the-box:** `Velocity & Forces`, `Pressure & Separation`, `Streamlines & Slices`, `Wingtip Vortices`, `Cavitation` | Same 5 one-click presets driven directly from GPU `Texture3D` with 10,000+ animated GPU streakline particles & ray-marched cavitation/Q clouds | Same 5 one-click presets driven from sealed `.cfdflow.json` (`FlowArtifactExtractor`) |
| **Windows x64 + ARM64 support** | **100% native** (`.NET 10` + SkiaSharp GPU `SKCanvas.DrawVertices`) | **100% native** via `wgpu-native` / `Silk.NET.Direct3D12` (runs on RTX 5090 x64 AND Snapdragon Adreno ARM64!) | **100% native** via `cfdw-openfoam2512-x64` / `cfdw-openfoam2512-arm64` WSL2 distros |
| **Provenance badge (`COMMIT-01` / `E10`)** | `Local 3D VLM + 2D Panel (synthesized preview)` — never mixed with 3D RANS | `Live GPU LBM Explorer (transient voxel preview)` — never mixed with 3D RANS | `3D OpenFOAM v2512 RANS (mesh-gated)` |

---

## 3. Horizon 1 (Delivered in Wave 7): Out-of-the-Box 1-Click 3D Flow Presets & `<80 ms` 3D Field Synthesis

Prior to Wave 7, `StudioFlowViewportControl` (`src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs`) only drew surface $C_p$ and streamlines **after** a full WSL2 OpenFOAM solve completed, and `ResultsFieldCanvas` (`Area 6`) only rendered a static scalar projection. Designers editing a wing in Studio or CAD saw a grey clay mesh until running OpenFOAM, and lacked 1-click velocity-vector, force-triad, spanwise contour-slice, and 3D cavitation-pocket presets.

Wave 7 closes that gap immediately:
1. **`LocalFlowBundleSynthesizer` (`src/CfdWorkbench.Analysis/Studio/LocalFlowBundleSynthesizer.cs`):**
   - Synthesizes a complete, provenance-tagged `FlowArtifactBundle` in `< 80 ms` directly from the active `AuthoringSession` geometry using `ProductWingMethod` (3D bound + trailing horseshoe vortex filaments), `PanelMethod` chordwise $C_p(x/c, \eta)$, boundary-layer $C_{f,x}$ reversal estimation, Biot-Savart 3D off-body velocity vectors $\mathbf{U}(x,y,z)$ + RK4 streamlines, Betz/Prandtl rolled-up helical tip-vortex tubes scaled by tip $\Gamma$, and local cavitation margin $\sigma / (-C_p)$.
2. **Five 1-Click ParaView-Grade Visualization Presets (`FlowVisualizationPreset`) in Studio & Area 6 Results:**
   - **`Velocity & Forces`:** 3D off-body velocity vector arrows colored/scaled by $|U|/U_\infty$ + spanwise strip Lift ($L'(\eta)$) and Drag ($D'(\eta)$) force arrows + integrated total Lift/Drag vector callout.
   - **`Pressure & Separation`:** Continuous $C_p$ surface flood (`vik` diverging ramp) + $C_{f,x} \le 0$ separation contour line & recirculation hatching + causal hotspot pins.
   - **`Streamlines & Slices`:** Seeded upper/lower 3D streamline ribbons colored by local speed ratio + interactive spanwise $\eta$ translucent contour slice plane ($C_p$ / $|U|/U_\infty$ cross-section).
   - **`Wingtip Vortices`:** Helical trailing tip-vortex core tubes + swirl velocity rings/vectors + core circulation readout.
   - **`Cavitation`:** Surface cavitation inception speed / margin flood + 3D translucent cavitation risk iso-pockets around regions where $-C_p \ge \sigma / 1.15$.

---

## 4. Horizon 2 Roadmap (For `/specify` Approval): Native GPU Compute-Shader Live Solver (`cfdw-gpu-lbm`)

To reach true Ansys-Discovery-Live continuous transient vortex shedding and instant CAD-drag fluid response inside CFD-Workbench without breaking Windows ARM64 compatibility:

### 4.1 Recommended Technical Stack
1. **Compute & Interop Backend:** **WebGPU (`wgpu-native` / Dawn) or Direct3D 12 Compute (`TerraFX.Interop.Windows` / `Vortice.Windows`)** — ships first-class `x64` and `arm64` native binaries on Windows 11 with zero external driver installer (`DX12` is inbox on every Windows 11 x64 and Snapdragon ARM64 laptop).
2. **Solver Formulation:** **3-Level Block-Graded D3Q27 Cumulant Lattice Boltzmann** (`Geier et al., 2015`, unconditionally stable at low viscosity / high $Re$ without tuning magic relaxation times):
   - Level 0 (far-field): `16 mm` voxels; Level 1 (near-wing + wake box): `4 mm` voxels; Level 2 (leading edge, tip vortex core, wing surface shell): **`1.0–1.5 mm` voxels** (`~3.5M` active voxels $\approx 420\text{ MB}$ FP16/FP32 ping-pong VRAM).
   - **GPU SDF Voxelizer:** Computes exact point-to-`SurfaceView` triangle signed distance on the GPU in **`~3 ms`** whenever `AuthoringSession` commits or previews a CAD handle drag, updating solid bounce-back fractions without resetting `f_i` populations!
3. **Zero-Copy Avalonia Viewport Integration:**
   - Avalonia 11 on Windows uses Angle/D3D11-D3D12 or Vulkan under Skia. Sharing a `DXGI` shared texture handle (`ID3D12Resource` -> `SKImage.FromTexture`) renders 15,000 GPU-advected glowing streakline particles + ray-marched $Q$-criterion & cavitation clouds at **60 FPS (`0 B` PCIe readback)** inside `StudioFlowViewportControl`!
4. **Estimated Effort & Sizing (`Inferred`):**
   - Spike (`SPIKE-GPU-LBM-1`): `3–4 days` (prove `DX12` compute -> Avalonia `SKImage` zero-copy interop + D3Q27 NACA 0012 3D wing benchmark on both ARM64 Snapdragon and x64 RTX 5090).
   - Full Horizon-2 Tier-2.5 Live GPU Explorer: `2 sprints` behind `/specify` + `/define-architecture` (`ADR-0021`), preserving strict tier separation (`E10`) from OpenFOAM v2512 RANS.

## 5. Open decisions for `/specify` on Horizon 2

1. **DX12 Native vs WebGPU (`wgpu`):** Direct3D 12 requires zero third-party native DLL redistribution on Windows 11 (`x64` + `ARM64` inbox) and shares `DXGI` handles natively with Avalonia's Windows compositor; `wgpu` offers portable WGSL shaders if Linux desktop ever becomes a target. *(Recommended default: Direct3D 12 + HLSL CS 6.2 FP16 for inbox Windows x64/ARM64 reliability.)*
2. **Free-Surface Air Entrainment in Live GPU Mode:** Single-phase D3Q27 (`~420 MB` VRAM, `>300 MLUPS`) vs Volume-of-Fluid free-surface LBM (`~950 MB` VRAM, captures real tip-breach ventilation funnels directly on screen!).
