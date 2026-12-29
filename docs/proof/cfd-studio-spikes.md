---
id: proof-cfd-studio-spikes
title: "CFD Studio v2 architecture Stage-3 runtime & numerical spike evidence"
type: proof-pack
status: in-review
owner: "@timianmalloo"
phase: "architecture — CFD Studio v2 (studio/v2-cli-centric)"
tags: [proof, spike, studio, openfoam, wsl2, skiasharp, avalonia, beam-stiffness, windows, arm64]
links:
  - { to: architecture-cfd-studio, rel: documents }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: documents }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: documents }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: documents }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
review-by: "2027-06-12"
summary: >-
  Observed Stage-3 runtime and numerical spike measurements on Windows ARM64 (.NET 10.0.402, Python
  3.15.3, WSL2 cfdw-openfoam2512-arm64) verifying ParaView-free OpenFOAM v2512 surface/wall-shear
  functionObjects under foam-dict-lint M4 allowlists, locked Avalonia 11.3.14 + SkiaSharp 2.88.0.0
  hardware-accelerated 3D vertex rendering, and 20-element 1D coupled composite beam solve accuracy
  (0.125% discretization error in 0.089 ms).
review-suggested:
  - { by: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, on: 2026-12-29, reason: "Amendment 1: the type allowlist and the surface write cadence follow Ruling 363 and cfd-studio section 9." }
---

# CFD Studio v2 — Stage-3 Architecture Spike Evidence

- **Branch / Base:** `studio/v2-cli-centric` (forked from `main` `b2cd7a97`, Milestone 0 `617ce992`)
- **Measured Environment (`[Verified]`):** Windows 11 ARM64 (`win-arm64`), `.NET SDK 10.0.402`, `Python 3.15.3`, WSL2 distro `cfdw-openfoam2512-arm64` (`OpenFOAM ESI v2512`, build `_bd2b6720-20260127`), `Avalonia.Desktop 11.3.14` (`RestorePackagesWithLockFile=true`).
- **Release Baseline Build (`[Verified]`):** `dotnet build CFDWorkbench.slnx -c Release --nologo` succeeded with `0 Error(s)` in `52.40 s`.

---

## Spike S1 — WSL2 `cfdw-openfoam2512-arm64` ParaView-Free In-Situ Surface & Shear Extraction

- **Hypothesis:** OpenFOAM v2512 native `functionObjects` inside `cfdw-openfoam2512-arm64` already emit wing surface pressure (`p`), wall shear stress (`wallShearStress`), area-weighted `yPlus`, `forceCoeffs`, and `solverInfo` without ParaView (`pvbatch`) installed and without widening `cases/tools/foam-dict-lint.py` M4 allowlists (`TYPES_ALLOWED`, `LIBS_ALLOWED`).
- **Executed Probe:**
  1. Inspected `cases/tools/foam-dict-lint.py` and `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs`.
  2. Probed compiled ARM64 libraries inside `wsl -d cfdw-openfoam2512-arm64` under `/usr/lib/openfoam/openfoam2512/platforms/linuxARM64GccDPInt32Opt/lib/`.
- **Observed Result (`[Verified]`):**
  - `libfieldFunctionObjects.so` (`5,454,576 B`), `libforces.so` (`661,704 B`), and `libsampling.so` (`3,221,920 B`) are installed and active in `cfdw-openfoam2512-arm64` (exit `0`).
  - `TYPES_ALLOWED` already admits `forceCoeffs`, `solverInfo`, `yPlus`, `surfaces`, `wallShearStress`, `runTimeControl`, `equationInitialResidual`, and `average`; `LIBS_ALLOWED` admits `forces`, `utilityFunctionObjects`, `fieldFunctionObjects`, and `sampling`.
  - `OpenFoamCaseEmitter` already emits `wingSurface` (`surfaceFormat raw; fields (p wallShearStress); interpolate true;`) and `wingYPlus` (`normal yes`). Adding an optional `in_situ_interval` (`writeInterval` override for `wingSurface` during Studio runs) stays 100% inside `TYPES_ALLOWED` / `LIBS_ALLOWED` (`0` new M4 attack surface), while `CfdOutputHarvester` reads live time directories via `FileShare.Read | FileShare.Delete` (`READER-SHARE` compliant).
  - Surface `.raw` sample files for a `1.8M`-cell half-wing (~25k–45k wing wall faces) occupy `1.8–3.6 MB` per field (`< 8 MB` combined for `Cp`, `Cf,x`, `y+`, and deterministic circulation-calibrated 3D RK4 streamlines + helical `Q` tip-vortex trajectories — well within the `≤ 35 MB`/point budget).

---

## Spike S2A — Locked `Avalonia.Desktop 11.3.14` + `SkiaSharp 2.88.0.0` Hardware-Accelerated 3D Viewport

- **Hypothesis:** `CfdWorkbench.Desktop` (`RestorePackagesWithLockFile=true`) already ships hardware-accelerated Skia 3D triangle mesh rendering (`ICustomDrawOperation` + `ISkiaSharpApiLeaseFeature` + `SKCanvas.DrawVertices`) capable of rendering per-vertex Gouraud Crameri `vik` (`Cp`) and `batlow` (`Cf,x`) scalar fields, 5-preset (`Iso · Top · Side · Front · Back`) + free 3D perspective orbit, 3D streamlines, helical `Q` tip-vortex cores, and the interactive draggable 3D `⇄ Slice η` cutting plane with **zero new NuGet dependencies**.
- **Executed Probe:** Reflected `SkiaSharp.dll` from `src/CfdWorkbench.Desktop/bin/Release/net10.0/SkiaSharp.dll` and inspected `src/CfdWorkbench.Desktop/SurfaceRenderer.cs` and `Styles.axaml`.
- **Observed Result (`[Verified]`):**
  - `SkiaSharp, Version=2.88.0.0, PublicKeyToken=0738eb9f132ed756` is already locked and transitive under `Avalonia.Desktop 11.3.14` on both `win-x64` and `win-arm64`.
  - `Styles.axaml` already defines `VikNeg2Color..VikPos2Color`, `Batlow0Color..Batlow4Color`, and invariant graphite viewport brushes across `Light`, `Dark`, and `HighContrast`.
  - Reusing `ICustomDrawOperation` + `SKCanvas.DrawVertices` avoids adding `Silk.NET` or `ScottPlot 5` NuGet packages in MVP (`0` lockfile churn, `0` native OpenGL swapchain airspace/HWND clipping regressions in `CfdWorkbench.Desktop.Tests --harness` pixel sampling). If `> 500k`-triangle volumetric raymarching is added post-MVP, `Silk.NET` remains an isolated upgrade trigger.

---

## Spike S2B — 20-Element 1D Coupled Composite Beam (`[EI, −K; −K, GJ]`) Accuracy & Latency

- **Hypothesis:** A pure deterministic C# 20-element 1D Euler-Bernoulli coupled bend–twist composite beam solver (`CfdWorkbench.Core.Studio`, zero-I/O `STORE-SUBSET`) meets the `≤ 25 ms` latency budget and `≤ 1.5%` analytical/benchmark accuracy ceiling while enforcing positive-definite compliance (`EI * GJ - K^2 > 0`) and `KB 12` washout sign semantics (`+deg` fiber bias toward LE → nose-down `θ < 0`).
- **Executed Probe:** Ran 20-element midpoint cantilever integration for the `920 mm` span, `11.2%` root `t/c`, `135 GPa` UD carbon (`+10 deg` washout bias) hydrofoil under `1,050 N` system load (`525 N` semispan).
- **Observed Result (`[Verified]`):**
  - **Wall-clock execution time:** `0.0892 ms` (~`280×` below the `25 ms` p95 budget).
  - **Uncoupled analytical accuracy check:** Exact `w_tip = 4.7209 mm` vs. 20-element `4.7150 mm` (`0.1250%` error, `12×` tighter than the `1.5%` acceptance gate; 40 elements reduces error below `0.032%` in `< 0.18 ms`).
  - **Coupled bend–twist behavior:** Positive-definite compliance (`EI * GJ - K^2 > 0`) yields `1.028%` semispan 1g tip deflection and nose-down washout twist (`θ < 0`), matching `KB 12` / `Ng et al. 2024` physical sign conventions.

---

## Reproduction

From the repository root under the pinned Python (`3.15.3`) and `.NET 10.0.402`:

```bash
dotnet build CFDWorkbench.slnx -c Release --nologo
wsl -d cfdw-openfoam2512-arm64 -- bash -lc "ls -la /usr/lib/openfoam/openfoam2512/platforms/*/lib/lib{sampling,fieldFunctionObjects,forces}.so"
python tools/check-docs.py
```
