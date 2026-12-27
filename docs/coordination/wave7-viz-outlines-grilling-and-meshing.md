---
id: coordination-wave7-viz-outlines-grilling-and-meshing
title: "Coordination plan - Wave 7 Always-Present 'Other' Grilling, Resizable Run-Curves Pane, 1-Click ParaView-Grade 3D Flow Presets, Modern Wingfoil Outlines & StructuredWingMesh High-Taper Fix"
type: plan
status: active
owner: "@neon-wave7-coordinator"
tags: [coordination, worktrees, parallelism, visualization, paraview, ansys-discovery, outlines, wingfoil, grilling, structured-mesh, openfoam]
links:
  - { to: coordination-wave6-units-velocity-curves-grilling-and-cfdw, rel: relates-to }
  - { to: kb-modern-wingfoil-benchmarks, rel: depends-on }
  - { to: proposal-gpu-realtime-flow-visualization, rel: depends-on }
  - { to: investigation-foil1-meshing-and-wingfoil-sizing, rel: depends-on }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
review-by: "2027-03-27"
summary: >-
  Coordinates Wave-7 delivery across a serial shared contract seam (W7-F0) and four zero-overlap parallel
  tracks (T1..T4): (T1) StructuredWingMesh narrow/high-rake tip adaptation proven end to end in WSL2 OpenFOAM
  v2512 on foil-1.cfdw; (T2) calibrated 90+ kg @ 10 kn wingfoil feasibility physics, pre-stall polar alpha
  availability fix, 9-preset Planform Outline Inventory in CatalogDialog, and AI Council benchmark seeding;
  (T3) LocalFlowBundleSynthesizer (<80 ms) and 5 one-click ParaView-grade 3D visualization presets across
  Studio and Area 6 Results; and (T4) always-present 'Other...' free-text goal/criterion overrides across all
  grilling surfaces plus a resizable Run curves / Speed curve side-panel in Studio.
---

# Coordination plan — Wave 7 1-Click 3D Flow Presets, Modern Wingfoil Outlines, Always-Present `"Other…"` Grilling, Resizable Side-Panel & `foil-1.cfdw` OpenFOAM Fix

## Seats & governance (`CO-S1`)

- **Owner (`Carbon`):** Approves `W7-F0` shared contract freeze, `COMMIT-02` clean-room parametric outline catalog boundaries, `NodePins` preservation on `StructuredWingMesh`, and Tier-1/Tier-3 provenance badge separation (`E10`).
- **Coordinator (`Neon`):** Owns integration branch `wave7/viz-outlines-grilling-meshing` (`D:\Projects\CFD-Workbench-wave7`), lands `W7-F0`, dispatches `T1..T4` across isolated per-track worktrees (`Antigravity` + `Codex CLI`), runs live WSL2 OpenFOAM v2512 proof on a scratch copy of `"D:\test foils\foil-1.cfdw"`, convenes the 4-lens adversary review, runs full test + readiness rings, and joins cleanly to `main`.

## Execution graph (`/optimize-graph`)

```mermaid
flowchart TD
    DOCS["Docs & Grounding: KB + GPU Proposal + RCA + Coord Plan"] --> F0["Serial Seam W7-F0: WingfoilOutlineCatalog + FlowVisualizationPreset + LocalFlowBundleSynthesizer contracts + Grill 'Other' contracts"]
    F0 --> T1["Track T1 (Mesher): StructuredWingMesh narrow/swept-tip fix + Core.Tests quality"]
    F0 --> T2["Track T2 (Physics & Catalog): Pre-stall polar alpha fix + 90kg/10kn calibration + CatalogDialog Outlines tab + Council benchmark seeding"]
    F0 --> T3["Track T3 (3D Viz): 5 one-click 3D presets in StudioFlowViewportControl & ResultsWorkspaceView + velocity/force/cavitation rendering"]
    F0 --> T4["Track T4 (UX & Grilling): Always-present 'Other...' across InfeasibleGrillCard/Studio/Notebook + Resizable FlowSidePaneSplitter"]
    T1 --> WSL["Live WSL2 OpenFOAM v2512 E2E Proof on scratch copy of foil-1.cfdw"]
    T2 --> JOIN["Integration Join + 4-Lens Adversary Review"]
    T3 --> JOIN
    T4 --> JOIN
    WSL --> JOIN
    JOIN --> GATES["check-docs.py + run-tests.sh + readiness-ring.sh + Clean Worktrees + Release/Debug Build"]
```

## Disjoint file ownership matrix (`0` write conflicts across `T1..T4`)

| Track | Harness / Model | Exclusive write scope | Exit proof |
|---|---|---|---|
| **`W7-F0`** | Coordinator (`Neon`) | `src/CfdWorkbench.Core/WingDesign/WingfoilOutlineCatalog.cs`, `src/CfdWorkbench.Core/WingDesign/MultiSectionWingModels.cs`, `src/CfdWorkbench.Core/WingDesign/MultiSectionRecipeSeeder.cs`, `src/CfdWorkbench.Core/Studio/StudioContracts.cs`, `src/CfdWorkbench.Core/Explain/InfeasibleParameterGriller.cs`, `src/CfdWorkbench.Analysis/Studio/LocalFlowBundleSynthesizer.cs` | `dotnet build CFDWorkbench.slnx` (`0` errors, `0` warnings) |
| **`T1`** | Antigravity (`Neon` mesher specialist) | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs`, `tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs`, `docs/lessons/defect-classes.md` | All 10 existing `NodePins` unchanged + `foil-1.cfdw` passes `OpenFoamQuality.Measure` (`AR < 1000`, `NonOrtho < 70°`, `tip` layers `>= 95%`) + live WSL2 `openfoam2512` solve |
| **`T2`** | Codex CLI (`gpt-6.3-astra`) / Antigravity (`Neon`) | `src/CfdWorkbench.Analysis/IPolarSource.cs`, `src/CfdWorkbench.Analysis/WingDesign/OfflineWingStrategist.cs`, `src/CfdWorkbench.Analysis/WingDesign/ByokWingStrategist.cs`, `src/CfdWorkbench.Analysis/WingDesign/CouncilContextPacketBuilder.cs`, `src/CfdWorkbench.Core/Studio/StudioBriefExtractor.cs`, `src/CfdWorkbench.Desktop/CatalogDialog.axaml`, `src/CfdWorkbench.Desktop/CatalogDialog.axaml.cs`, `tests/CfdWorkbench.Analysis.Tests/*` | `650 cm²` KT Solus @ `90+ kg` / `10 kn` & `wing foil prompt.txt` produce feasible candidates; `CatalogDialog` browses/applies 2D sections & Planform Outlines; `CouncilContextPacket` <= 32 KB |
| **`T3`** | Antigravity (`Neon` 3D graphics specialist) | `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs`, `src/CfdWorkbench.Desktop/Results/ResultsFieldCanvas.cs`, `src/CfdWorkbench.Desktop/Results/ResultsWorkspaceView.axaml`, `src/CfdWorkbench.Desktop/Results/ResultsWorkspaceView.axaml.cs`, `tests/CfdWorkbench.Desktop.Tests/StudioViewportTests.cs` | All 5 one-click ParaView-grade presets render non-empty 3D vectors/forces, $C_p$+separation, streamlines+$\eta$ slice, tip vortices, and cavitation pockets on both local VLM+Panel and OpenFOAM bundles; Ruling 333 D5 tests stay green |
| **`T4`** | Antigravity (`Neon` Studio/UX specialist) | `src/CfdWorkbench.Desktop/Common/InfeasibleGrillCard.cs`, `src/CfdWorkbench.Desktop/PreferenceStore.cs`, `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml`, `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs`, `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.SidePane.cs`, `src/CfdWorkbench.Desktop/Notebook/NotebookWorkspaceView.axaml.cs`, `tests/CfdWorkbench.Desktop.Tests/*` | Every grilling card has `"Other…"` free-text goal/criterion override compiling into brief/council; `FlowSidePaneSplitter` resizes via drag + keyboard + persists width + double-click resets |
