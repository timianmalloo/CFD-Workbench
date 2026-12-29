---
id: adr-0021-live-gpu-preview-tier
title: "ADR-0021: Live GPU qualitative preview tier"
type: adr
status: proposed
owner: "@timianmalloo"
phase: "review — Ruling 381 D5"
tags: [adr, live-gpu, lbm, d3q19, preview]
links:
  - { to: rulings, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: depends-on }
  - { to: live-gpu-tier-review, rel: relates-to }
review-by: "2027-06-29"
summary: >-
  The Live GPU path at commit 04eeca62 is a qualitative D3Q19 preview, separate from
  the OpenFOAM tier. FR-206 sets that every shown number carries that label. On this
  base the status line still prints the blended coefficients. The output is not a
  stored verdict.
---

# ADR-0021: Live GPU qualitative preview tier

**Proposed · 29 December 2026.** Accepted only by a ruling, after the reads named in Ruling 381 D5 (b).

Base commit `04eeca62bb1ec5e8d98a31202f8d6b56811480ac`. This ADR reads that tree. The evidence is the [Live GPU tier review](../reviews/live-gpu-tier-review.md).

## Context

OpenFOAM ESI is the launched 3D RANS route. Beside it, the analysis assembly registers an in-process D3Q19 lattice when it loads. FR-206 says the lift Studio prints is a blend of a steady estimate and a lattice integral, and that the label does not say qualitative. This ADR records that built path and what FR-206 sets. It does not choose among FR-206's options.

## Decision

The Live GPU path is a qualitative preview tier, separate from the OpenFOAM tier. FR-206 sets that every number it shows carries that qualitative label. Its output is not a result, a design authority, or a stored verdict.

| What | Built on this base | Confidence |
| --- | --- | --- |
| Lattice | D3Q19 with BGK collision. `LatticeU0` is 0.085 and `LatticeOmegaBgk` is 1.93. Neither reads knots or chord `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:18` (`LatticeU0`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:19` (`LatticeOmegaBgk`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:2430` (`collided`) | Verified |
| Reported lift | `0.78` times the steady estimate plus `0.22` times the lattice integral, then scaled `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78`) | Verified |
| Coloured pressure | Half the lattice Cp and half a panel Cp. The force sum uses the lattice Cp `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:814` (`cpUp`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:838` (`fxLbm`) | Verified |
| Fallback | Windows only `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:60` (`OperatingSystem.IsWindows`): hardware, then WARP. A null device allocates the managed arrays `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:79` (`DriverTypeHardware`) `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:99` (`DriverTypeWarp`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:224` (`cpuFA`) | Verified |
| Not the verdict bundle | `ActiveFreshFlowBundle` returns null unless `IsLiveGpuSimulation` is false `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:3344` (`IsLiveGpuSimulation: false`) | Verified |
| Registration on load | `[ModuleInitializer]` calls `RegisterDefault` with `LiveGpuLbmSimulator` `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:12` (`ModuleInitializer`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:15` (`RegisterDefault`) | Verified |

Lifecycle, as far as the review confirmed it. A new start is refused while a solve or a confirm is in progress. The running tier is stopped after the confirm record is written and before the solve task (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5409` (`PersistTurnToEnvelope`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:5413` (`StopLiveGpuFlow`)). Closing the window stops it. The timer discards four exception types and does not set a solve flag. Searches named in the review, of the run record, the optimizer, the council, and the flow extractor, printed no store of this tier as a solved result.

## Rejected options

Only options a repository document already records. Deleting the blend is still an open FR-206 option. It is not rejected here.

| Option | Where a repository document already records it | Confidence |
| --- | --- | --- |
| Use as 3D OpenFOAM RANS | The route table withholds that support. The badge says the same `docs/proposals/solver-resilience-and-council.md:62` (`Live GPU LBM`) `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuContracts.cs:11` (`TierBadgeLabel`) | Verified |
| Design authority | Listed as a non-goal `docs/proposals/solver-resilience-and-council.md:233` (`design authority`) | Verified |
| A Live GPU lock file for the CLI | Listed as a cut `docs/proposals/solver-resilience-and-council.md:246` (`lock file`) | Verified |

## Consequences

On this base the qualitative label is not what the strings do. The status line and the HUD print the blended Cl and Cd. Neither badge contains the word qualitative. That break is FR-new-LG-1 and FR-new-LG-6. The blend line itself is unchanged.

`/solve` stops the tier when the command opens, before a confirm (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:1311` (`StopLiveGpuFlow`)), and that stop disposes the simulator (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:1106` (`liveGpuSimulator = null`)). The proposal's inventory sentence says the tier is stopped before a Studio confirm. On the confirm path the code writes the confirm, then stops the tier only if it is active again, then calls `BeginSidePaneRun`. The solve task is the next line. That second stop matters only if the tier was restarted. That break is FR-new-LG-13.

The turbulence label says regularized Smagorinsky LES and an immersed SDF wall. The opened collision is the BGK line in the table. That break is FR-new-LG-3.

No speed figure is adopted. A grid comment and a proposal state throughput numbers. No separate capture was found. The operating Reynolds number at the default water query is Not recorded.

## Verification controls

Rows marked Verified in this ADR and in the review are checked with `tools/check-architecture-docs.py`: `strip_code_fences`, then `check_table_lines`. A Verified row has to name a symbol on that source line.

FR-206 names a copy check for the label. On this base the status format still contains `f.Telemetry.Cl` (`src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:854` (`f.Telemetry.Cl`)). That check was not executed as a test.

Acceptance waits on the reads named in Ruling 381 D5 (b). This author does not clear those reads.
