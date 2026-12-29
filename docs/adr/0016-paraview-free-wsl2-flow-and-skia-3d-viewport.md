---
id: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport
title: "ADR-0016: ParaView-free WSL2 OpenFOAM flow extraction and locked Skia 3D multi-view viewport"
type: adr
status: accepted
owner: "@timianmalloo"
phase: "architecture — CFD Studio v2 (studio/v2-cli-centric)"
tags: [adr, studio, openfoam, wsl2, flow-visualization, paraview-free, skiasharp, avalonia, 3d-viewport]
links:
  - { to: architecture-cfd-studio, rel: documents }
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-0010-one-placement-rule, rel: depends-on }
  - { to: proof-cfd-studio-spikes, rel: depends-on }
review-by: "2027-06-12"
summary: >-
  Eliminates any ParaView runtime dependency by harvesting OpenFOAM ESI v2512 native surfaces/wallShearStress
  postProcessing outputs (already allowlisted by foam-dict-lint M4) live via FileShare.Read|Delete into a
  hash-bound FlowArtifactBundle (<= 35 MB), and renders 5-preset (Iso, Top, Side, Front, Back) + free 3D
  perspective orbit + direct draggable 3D section slicing via Avalonia's locked SkiaSharp 2.88 DrawVertices
  pipeline with zero new NuGet packages. Amendment 1 updates the type allowlist and the surface write cadence.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# ADR-0016: ParaView-Free WSL2 OpenFOAM Flow Extraction and Locked Skia 3D Multi-View Viewport

- **Status:** Accepted (Ruling 328, 2026-12-13)
- **Date:** 2026-12-12
- **Deciders:** Owner (`Gemini 4 Carbon`), Coordinator (`Gemini 4 Neon`), Hydrodynamicist & CFD Verification, Security & Identity Architect, UX & Accessibility
- **Context spec/architecture:** [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) (`STU-06`, `STU-07`, `UX-STU-5`, `UX-STU-6`) · [`../architecture/cfd-studio.md`](../architecture/cfd-studio.md)

## Context

`STU-06` and `STU-07` require live in-situ streaming during WSL2 OpenFOAM v2512 execution and interactive ParaView-free 3D flow diagnostics (`Cp` on Crameri `vik` centered at `0`, local cavitation inception `V_crit`, `τ_w` wall-shear reversal `Cf,x < 0` on `batlow`, steady RK4 streamlines, helical `Q` tip-vortex cores, clickable flow-to-`FoilDSL` causality pins, 5 camera presets `Iso · Top · Side · Front · Back`, free 3D perspective orbit, and a directly draggable on-plane `⇄ Slice η` 3D cutting plane synced to a `3D-CFD vs. 2D-Local −Cp(x/c)` plot). At the same time, `CfdWorkbench.Desktop.csproj` enforces `RestorePackagesWithLockFile=true`, `COMMIT-02` forbids linking VTK/GPL libraries in-process, `ADR-0014` + `cases/tools/foam-dict-lint.py` enforce a strict 24-type M4 security allowlist, and `CfdWorkbench.Desktop.Tests --harness` verifies rendered views via in-process Avalonia pixel sampling.

## Decision

1. **M4-Compliant ParaView-Free WSL2 Flow Extraction (`FlowArtifactExtractor`):** We will extract 3D surface flow fields directly from OpenFOAM v2512's native `wingSurface` (`p_wing.raw`, `wallShearStress_wing.raw`), `wingYPlus` (`yPlus_wing.raw`), `forceCoeffs`, and `solverInfo` `functionObjects` (`libs (sampling fieldFunctionObjects forces utilityFunctionObjects)`), optionally written at `in_situ_interval` (`100–250` iterations) during Studio runs:
   - Every file read on the Windows host uses `FileShare.Read | FileShare.Delete` (`READER-SHARE` compliant) so live WSL2 `simpleFoam` writes are never locked.
   - `FlowArtifactExtractor` maps harvested `(x, y, z, p, τ_w)` samples onto the certified `SurfaceView` `(η, x/c)` grid to compute `Cp(η, x/c)`, local `V_crit(η, x/c)` (`ITTC` water properties), streamwise `Cf,x(η, x/c)` reversal pockets (`Cf,x < 0`), spanwise station slices (`η ∈ [−0.96, +0.96]`), deterministic 3D circulation-calibrated RK4 streamlines + counter-rotating helical `Q` tip-vortex core filaments, and ranked flow-to-`FoilDSL` causality hotspots (`FlowHotspotPin`), emitting an immutable hash-bound `FlowArtifactBundle` (`≤ 35 MB`, typically `< 8 MB`).
   - Optional external *"Open in ParaView ↗"* remains a zero-coupling shell handoff (`ParaViewHandoff.cs`) when the user happens to have `paraview.exe` installed.
2. **Zero-New-Dependency Hardware-Accelerated Skia 3D Viewport (`StudioFlowViewportControl`):** We will build the Studio 3D `Flow` and `Foil` viewport on Avalonia `11.3.14`'s locked `SkiaSharp 2.88.0.0` `ICustomDrawOperation` (`ISkiaSharpApiLeaseFeature` + `SKCanvas.DrawVertices` Gouraud per-vertex triangle shading and painter-sorted depth ordering, extending the proven `SurfaceRenderer` architecture):
   - **Camera & Multimodal Input (`TQ6`, `TQ11`):** Right-handed orthonormal spherical camera supporting 5 presets (`Iso` `1`, `Top` `2`, `Side` `3`, `Front` `4`, `Back` `5`) plus free pointer-drag orbit, scroll-wheel / `+`/`-` zoom, and keyboard `Arrow`-key orbit on focus.
   - **Direct Diegetic 3D Slice Dragging:** Renders the translucent `η` cutting plane, highlighted 3D airfoil section loop, and interactive on-plane `⇄ Slice η` pill; pointer hit-testing on the pill/plane edge projects pointer movement onto the 2D screen projection of the 3D span axis (`Y`) for 1:1 spanwise dragging (`η ∈ [−0.96, +0.96]`), synced with `[`/`]`/`0` keys, the floating `Section Slice` card slider, the bottom `Slice η` scrubber, and `/slice <η>`.

## Alternatives Considered

- **Bundling or Requiring ParaView (`pvbatch` / `libvtk`):** Rejected because ParaView adds a `> 1.5 GB` external install, linking VTK C++ violates `COMMIT-02` / `win-arm64` packaging simplicity, and OpenFOAM v2512 natively outputs all required wall/field samples.
- **Adding `Silk.NET` OpenGL/Vulkan + `ScottPlot 5` NuGet Packages for MVP:** Deferred post-MVP (`simplify:` ceiling `<= 150k` visible surface triangles; upgrade trigger: volumetric 3D raymarching or `> 500k`-triangle interactive meshes). Adding raw OpenGL swapchains now would churn `packages.lock.json`, add native driver variance on `win-arm64`, and break Avalonia `RenderTargetBitmap` / harness pixel-sampling determinism, whereas `SKCanvas.DrawVertices` is already GPU-accelerated inside Avalonia's Skia lease and 100% pixel-testable.
- **Widening `foam-dict-lint.py` `TYPES_ALLOWED` for Custom Coded FunctionObjects:** Rejected by Security Hard Veto (`ADR-0014` M4); existing `surfaces` + `wallShearStress` + `yPlus` + `forceCoeffs` + `solverInfo` already satisfy every `STU-06` and `STU-07` diagnostic with zero allowlist expansion.

## Consequences

- **Positive:** 100% ParaView-free out of the box; `0` new NuGet packages (`RestorePackagesWithLockFile=true` untouched); `0` widening of `foam-dict-lint.py` security rules; deterministic pixel-verifiable 3D rendering in `CfdWorkbench.Desktop.Tests --harness` across `Dark`, `Light`, and `HighContrast`.
- **Negative / Accepted Trade-Offs:** Painter-sorted `SKCanvas.DrawVertices` targets surface meshes (`2k–40k` display triangles) + 3D streamline/vortex polylines rather than million-cell volumetric raycasting; dense CFD wall samples are projected onto the certified display grid (`FlowSurfaceGrid`) with exact raw extrema preserved in `FlowHotspotPin` and `TableTwin` rows so no peak `-Cp` or min `Cf,x` is smoothed away.
- **Follow-Ups / New Risks:** Verify `in_situ_interval` (`>= 100` iterations) adds `< 3%` I/O overhead during live WSL2 runs.

## Evidence

- `docs/proof/cfd-studio-spikes.md` Spike S1 (`cfdw-openfoam2512-arm64` `libsampling.so` / `libfieldFunctionObjects.so` + `foam-dict-lint.py` `[Verified]`) & Spike S2A (`SkiaSharp 2.88.0.0` `DrawVertices` `[Verified]`).

## Amendment 1 — type allowlist and surface write cadence (Ruling 381, 2026-12-29)

The decision text above is unchanged. This amendment says which parts of it no longer hold.

**Allowlist. Authority: Ruling 363.** The Context above gives the size of the M4 type allowlist as it was on 2026-12-12.
Ruling 363 activated the Spalding wall law, and with it the allowlist entry `nutUSpaldingWallFunction`. Ruling 362 §1 had
held the same emitter work unmerged. The list is `OpenFoamCaseEmitter.TypesAllowed`; read its content and its size there.
The entry serves the wall law.

**Cadence. Authority: `docs/architecture/cfd-studio.md` §9 item 1 (settled 2026-12-14).** Decision 1 gives a range for
`in_situ_interval`. It no longer holds. The wing run writes its surface fields with its checkpoints, at one fixed interval,
and Studio reads those files, so a picture costs no write of its own. The interval is `StudioSolvePlan.SurfaceInterval`. Any other value is refused at confirm.

| Claim | Citation | Confidence |
|---|---|---|
| Ruling 363 authorised the activation, with its allowlist parity | `docs/notes/rulings.md:3030` (`is authorized for immediate join before Wave-2 solves resume`); `docs/notes/rulings.md:3032` (`nutUSpaldingWallFunction`); `docs/notes/rulings.md:3032` (`TYPES_ALLOWED`) | Verified |
| `TypesAllowed` is the allowlist and holds `nutUSpaldingWallFunction` | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:26` (`TypesAllowed`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:33` (`nutUSpaldingWallFunction`) | Verified |
| The surface fields are written with the checkpoints, and a different interval is refused | `docs/architecture/cfd-studio.md:213` (`The wing run writes its surface fields every 500 iterations, with its checkpoints`); `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:36` (`SurfaceInterval`); `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:80` (`InSituInterval != SurfaceInterval`) | Verified |
