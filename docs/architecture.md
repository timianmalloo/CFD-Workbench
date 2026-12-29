---
id: architecture-entry
title: "CFD-Workbench architecture (as built at 1a2cfc28)"
type: architecture
status: in-review
owner: "@timianmalloo"
phase: architecture — FR-229 sweep
tags: [architecture, openfoam, wsl2, studio, council, live-gpu, as-built]
links:
  - { to: architecture-application, rel: relates-to }
  - { to: architecture-cfd-studio, rel: relates-to }
  - { to: architecture-ai-multi-section-wing-goal-seeking, rel: relates-to }
  - { to: architecture-cad-export-kernel, rel: relates-to }
  - { to: architecture-multi-model-rigor-council, rel: relates-to }
  - { to: architecture-solver-time, rel: relates-to }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: depends-on }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: depends-on }
  - { to: adr-0018-hybrid-multi-section-wing-strategy-and-goal-seeking, rel: depends-on }
  - { to: adr-0019-google-gemini-byok-and-settings-v2, rel: depends-on }
  - { to: adr-0020-compute-mediated-multi-model-rigor-council, rel: depends-on }
review-by: 2027-06-29
summary: >-
  Entry architecture document recovered from source at commit 1a2cfc28 (Windows x64 and ARM64,
  .NET 10.0.402, Avalonia 11.3.14). Summarizes the five containers, OpenFOAM, WSL2, Studio,
  Multi-Model Rigor Council, Live GPU tier, and known document-vs-code drift.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
  - { by: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, on: 2026-12-29, reason: "Amendment 1: the type allowlist and the surface write cadence follow Ruling 363 and cfd-studio section 9." }
---

# Architecture: CFD-Workbench (as built at `1a2cfc28`)

- **Status:** In review (`FR-229`)
- **Base commit read:** `1a2cfc284631de776d1a6c4a921bbd90ce471355` (`1a2cfc28`)
- **Targets:** Windows x64 and Windows ARM64 only (Ruling 310 D1).
- **Related architecture documents:** [application.md](architecture/application.md), [cfd-studio.md](architecture/cfd-studio.md), [ai-multi-section-wing-goal-seeking.md](architecture/ai-multi-section-wing-goal-seeking.md), [cad-export-kernel.md](architecture/cad-export-kernel.md), [multi-model-rigor-council.md](architecture/multi-model-rigor-council.md), [solver-time.md](architecture/solver-time.md).
- **Related ADRs (0014–0020):** [ADR-0014](adr/0014-openfoam-wsl2-windows-nvidia.md), [ADR-0015](adr/0015-studio-primary-shell-and-durable-envelope.md), [ADR-0016](adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md), [ADR-0017](adr/0017-tier1-coupled-composite-beam-stiffness-sizing.md), [ADR-0018](adr/0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md), [ADR-0019](adr/0019-google-gemini-byok-and-settings-v2.md), [ADR-0020](adr/0020-compute-mediated-multi-model-rigor-council.md).

## Containers

```mermaid
flowchart LR
  user([Foil designer]) --> desktop["Desktop (WinExe, Avalonia 11.3.14)"]
  user --> cli["Cli (Exe)"]
  desktop --> cli
  desktop --> analysis["Analysis (library)"]
  cli --> analysis
  cli --> persistence["Persistence (library)"]
  cli --> core["Core (library)"]
  analysis --> core
  persistence --> core
  analysis --> wsl["WSL2: OpenFOAM ESI v2512"]
  analysis --> byok["HTTPS BYOK providers"]
  analysis --> d3d["D3D11 DirectCompute (Live GPU)"]
  persistence --> cred["Windows Credential Manager"]
```

| Claim | Citation | Confidence |
|---|---|---|
| `CfdWorkbench.Core` references no project (a search of its project file for `ProjectReference` finds none) and pins `Blake3` `2.2.1` and `Rhino3dm` `8.35.0` | `src/CfdWorkbench.Core/CfdWorkbench.Core.csproj:9` (`Blake3`); `src/CfdWorkbench.Core/CfdWorkbench.Core.csproj:10` (`Rhino3dm`) | Verified |
| `CfdWorkbench.Desktop` pins `Avalonia.Desktop` `11.3.14` and `Dock.Avalonia` `11.3.12.1` | `src/CfdWorkbench.Desktop/CfdWorkbench.Desktop.csproj:14` (`Avalonia.Desktop`); `src/CfdWorkbench.Desktop/CfdWorkbench.Desktop.csproj:16` (`Dock.Avalonia`) | Verified |
| `.NET` SDK pin is `10.0.402` with `rollForward: latestPatch` | `global.json:1` (`10.0.402`) | Verified |
| `CfdWorkbench.Analysis` calls no `Core` edit verb or `ProfileAt` (enforced via PE metadata) | `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:14` (`BannedPrefixes`); `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:13` (`ProfileAt`); `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:17` (`Architecture_AnalysisAssembly_NoEditVerbsNoProfileAt`) | Verified |
| `CfdWorkbench.Persistence` uses handle-relative Windows atomic rename without a `System.IO` fallback | `src/CfdWorkbench.Persistence/WindowsProjectStore.cs:14` (`FileRenameInformationEx`); `src/CfdWorkbench.Persistence/WindowsProjectStore.cs:16` (`no System.IO or path-based fallback`); `src/CfdWorkbench.Persistence/WindowsNative.cs:497` (`FileRenameInformationEx`) | Verified |
| `CfdWorkbench.Cli` references `Core`, `Persistence` and `Analysis`; `CfdWorkbench.Desktop` references `Cli` and `Analysis`, and reaches `Core` and `Persistence` through them | `src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj:4` (`CfdWorkbench.Core.csproj`); `src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj:5` (`CfdWorkbench.Persistence.csproj`); `src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj:6` (`CfdWorkbench.Analysis.csproj`); `src/CfdWorkbench.Desktop/CfdWorkbench.Desktop.csproj:20` (`CfdWorkbench.Cli.csproj`); `src/CfdWorkbench.Desktop/CfdWorkbench.Desktop.csproj:21` (`CfdWorkbench.Analysis.csproj`) | Verified |
| Size at `1a2cfc28`, tracked `.cs` and `.axaml` files and lines: Core 117 and 59,113; Desktop 163 and 81,597; Analysis 116 and 39,734; Persistence 14 and 5,292; Cli 14 and 6,001 (counted with `git ls-files` and `wc -l`; the counts age with every commit) | — | Inferred |

## OpenFOAM

| Claim | Citation | Confidence |
|---|---|---|
| `CfdCasePipelineService` refuses any backend other than `OpenFoamEsi` with `CFD-BACKEND-UNSUPPORTED` | `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:142` (`CfdBackendKind.OpenFoamEsi`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:144` (`CFD-BACKEND-UNSUPPORTED`) | Verified |
| `OpenFoamCaseEmitter` pins `Revision = 3`, `SpaldingRevision = 4`, and a 25-entry `TypesAllowed` set including `nutUSpaldingWallFunction` | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:19` (`Revision = 3`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:21` (`SpaldingRevision = 4`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:9` (`25-entry TYPES_ALLOWED`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:26` (`TypesAllowed`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:33` (`nutUSpaldingWallFunction`) | Verified |
| `OpenFoamCaseEmitter` emits `application simpleFoam;` and `TypedCaseModel` defaults to `SpalartAllmaras` turbulence (`OpenFoamCaseEmitter` maps `KOmegaSst` to `kOmegaSST` and `SpalartAllmaras` otherwise) | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:347` (`simpleFoam`); `src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs:84` (`TurbulenceModelKind.SpalartAllmaras`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:92` (`SpalartAllmaras`) | Verified |
| `StructuredWingMesh` is the pure-Core 3D structured C-grid wing mesher at `Revision = 4` | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:44` (`C-grid`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:54` (`Pure; no I/O`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:56` (`class StructuredWingMesh`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:68` (`Revision = 4`) | Verified |
| `StructuredWingMesh.FlatTipLoftSource` normalizes `tip rounded` to `tip open` for the flat loft cap | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:358` (`FlatTipLoftSource`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:363` (`PatchTipCap`) | Verified |
| `StructuredCase` fixes parallel wing solves at `Ranks = 16` | `src/CfdWorkbench.Core/CfdRun/StructuredCase.cs:22` (`Ranks = 16`) | Verified |
| `MeshGateEvaluator` evaluates mesh metrics against gate options before solving | `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs:47` (`class MeshGateEvaluator`); `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs:88` (`EvaluateMeshGate`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:278` (`EvaluateMeshGate`) | Verified |
| `CfdRunStateMachine` requires residual drop, stationarity, zero turbulence bounding, settled drift, and `!RanToIterationLimit` | `src/CfdWorkbench.Core/CfdRun/CfdRunStateMachine.cs:218` (`CriterionMet`) | Verified |
| `Su2CaseEmitter` exists in Core as a config emitter; its one caller in `src/` is `cfd-run emit` for the SU2 backend, and the active OpenFOAM pipeline does not use it | `src/CfdWorkbench.Core/CfdRun/Su2CaseEmitter.cs:11` (`class Su2CaseEmitter`); `src/CfdWorkbench.Cli/CfdRunVerb.cs:269` (`Su2CaseEmitter.EmitConfigFiles`) | Verified |
| `CfdOutputHarvester.CountTurbulenceBounding` parses bounding counts from captured solver stdout; empty stdout skips the banner check in `CfdCasePipelineService` | `src/CfdWorkbench.Analysis/CfdRun/CfdOutputHarvester.cs:538` (`CountTurbulenceBounding`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:444` (`IsNullOrWhiteSpace`) | Verified |
| `ResumeFromCheckpointAsync` and `RecoverInterruptedRunsAsync` have no callers in `src/` (a search of `src/` for both names finds only their definitions) | `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:310` (`ResumeFromCheckpointAsync`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:382` (`RecoverInterruptedRunsAsync`) | Verified |
| `StructuredWingMesh.cs` far-field geometry uses `rootChord` while `LocalCfdRunSubstrate.BuildMetrics` divides by `w.MaxX - w.MinX` | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:459` (`rootChord`); `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:430` (`w.MaxX - w.MinX`) | Verified |

## WSL

| Claim | Citation | Confidence |
|---|---|---|
| `RouteCatalogue` sets neutral distro name `cfdw-openfoam2512` and keeps `cfdw-openfoam2512-arm64` as legacy fallback | `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:30` (`WslDistroName`); `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:33` (`LegacyArm64WslDistroName`) | Verified |
| `SolverLauncherPolicy.EmitUserControlDict` returns the text with `allowSystemOperations 0` and `stopAtWriteNowSignal 30`, and `SolverLauncher.PrepareExclusiveRunDirectory` writes it to the app-owned HOME `controlDict` | `src/CfdWorkbench.Core/SolverSetup/SolverLauncherPolicy.cs:65` (`EmitUserControlDict`); `src/CfdWorkbench.Core/SolverSetup/SolverLauncherPolicy.cs:79` (`allowSystemOperations 0`); `src/CfdWorkbench.Core/SolverSetup/SolverLauncherPolicy.cs:85` (`stopAtWriteNowSignal 30`); `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:178` (`PrepareExclusiveRunDirectory`); `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:206` (`WriteUtf8Exclusive(controlDictPath, SolverLauncherPolicy.EmitUserControlDict())`) | Verified |
| `LocalCfdRunSubstrate` stages cases exclusively under `runs/<runKey>/`, defaults to `RouteCatalogue.WslDistroName`, and writes step logs after the process exits | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:150` (`PrepareExclusiveRunDirectory`); `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:134` (`RouteCatalogue.WslDistroName`); `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:478` (`TryWriteLog`) | Verified |
| `CfdSubstrateQualification` requires Windows plus a WSL 2 distro entry matching the picked candidate | `src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs:70` (`RunDistro(survey)`); `src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs:75` (`NotWindows`); `src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs:80` (`DistroNotWsl2`) | Verified |
| `SystemProcessRunner` launches executables via `ProcessStartInfo` argv without shell execution | `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:34` (`class SystemProcessRunner`); `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:41` (`UseShellExecute = false`); `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:50` (`psi.ArgumentList.Add(arg)`) | Verified |
| `SolverLauncher.PrepareExclusiveRunDirectory` refuses symlinks and creates an owned run directory | `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:178` (`PrepareExclusiveRunDirectory`); `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:196` (`Run directory must not be a symlink`); `src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs:200` (`Directory.CreateDirectory(runDir)`) | Verified |
| `SolverSetupService` manages host surveys and setup execution under `Analysis/SolverSetup` | `src/CfdWorkbench.Analysis/SolverSetup/SolverSetupService.cs:15` (`class SolverSetupService`); `src/CfdWorkbench.Analysis/SolverSetup/SolverSetupService.cs:66` (`RunSurveyAsync`); `src/CfdWorkbench.Analysis/SolverSetup/SolverSetupService.cs:51` (`Executor`) | Verified |

## Studio

| Claim | Citation | Confidence |
|---|---|---|
| `Envelope` carries optional `Analysis` and `Studio` records inside the `.cfdw` project document (`.cfdw.json` is the legacy extension) | `src/CfdWorkbench.Core/AuthoringSession.cs:30` (`AnalysisRecords? Analysis`); `src/CfdWorkbench.Core/AuthoringSession.cs:48` (`StudioSessionRecord? Studio`); `src/CfdWorkbench.Core/AuthoringSession.cs:4875` (`Extension = ".cfdw"`); `src/CfdWorkbench.Core/AuthoringSession.cs:4876` (`LegacyExtension = ".cfdw.json"`) | Verified |
| `StudioSessionRecord` stores Type-2 `FoilReq2VersionRecord` and `SimReqVersionRecord` snapshots | `src/CfdWorkbench.Core/Studio/StudioContracts.cs:498` (`StudioSessionRecord`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:502` (`FoilReq2VersionRecord`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:503` (`SimReqVersionRecord`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:370` (`Type-2 immutable`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:379` (`Type-2 immutable`) | Verified |
| `StiffnessSizingEngine` evaluates a 20-element coupled bend–twist beam in pure Core | `src/CfdWorkbench.Core/Studio/StiffnessSizingEngine.cs:6` (`20-element coupled bend–twist`); `src/CfdWorkbench.Core/Studio/StiffnessSizingEngine.cs:12` (`ElementCount = 20`) | Verified |
| `StudioOrchestrator` drives the Studio workflow and the `/solve` setup draft with its four slots (speed, trim, depth, water) | `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs:171` (`class StudioOrchestrator`); `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs:617` (`"speed"`); `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs:622` (`"trim"`); `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs:625` (`"depth"`); `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs:626` (`"water"`) | Verified |
| `StudioSolvePlan` fixes `SurfaceInterval = 500` and `EstimatedMinutesPerPoint = 90` | `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:36` (`SurfaceInterval = 500`) | Verified |
| `StudioInSituStreamer` defaults to a 1-second poll interval over OpenFOAM `postProcessing` files | `src/CfdWorkbench.Analysis/Studio/StudioInSituStreamer.cs:15` (`TimeSpan.FromSeconds(1)`); `src/CfdWorkbench.Analysis/Studio/StudioInSituStreamer.cs:66` (`FlowArtifactExtractor.ReadTelemetry`); `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:81` (`postProcessing`) | Verified |
| `FlowArtifactExtractor` reads OpenFOAM outputs into `FlowArtifactBundle` | `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:88` (`class FlowArtifactExtractor`); `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:126` (`FlowArtifactBundle Extract`); `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:81` (`postProcessing`) | Verified |
| `StudioWorkspaceView` and `StudioFlowViewportControl` (SkiaSharp) implement the Studio UI under `Desktop/Studio` | `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs:77` (`class StudioWorkspaceView`); `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs:68` (`class StudioFlowViewportControl`); `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs:3815` (`canvas.DrawVertices`) | Verified |
| `ShellHost` toggles between Studio and the 7-area Manual Workbench via `SetStudioMode` | `src/CfdWorkbench.Desktop/Shell/ShellHost.cs:1116` (`ToggleStudioMode`); `src/CfdWorkbench.Desktop/Shell/ShellHost.cs:1192` (`SetStudioMode`); `src/CfdWorkbench.Desktop/ActivityRail.axaml.cs:7` (`enum WorkbenchArea`) | Verified |

## Council

| Claim | Citation | Confidence |
|---|---|---|
| `MultiModelRigorCouncil` runs the four-stage T3 council with one transient retry and `MaxGoalSeekEvals = 8`, `MaxGoalSeekWallSeconds = 300` | `src/CfdWorkbench.Analysis/WingDesign/CouncilContextPacketBuilder.cs:17` (`Stages = [Open, Collaborate, Disconfirm, Converge]`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:951` (`transient && ordinal == 0`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:96` (`MaxGoalSeekEvals = 8`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:97` (`MaxGoalSeekWallSeconds = 300`) | Verified |
| `CouncilComputeBarrier` builds measured receipts and checks thresholds deterministically (LOA-T0) | `src/CfdWorkbench.Analysis/WingDesign/CouncilComputeBarrier.cs:43` (`Deterministic Verifier (LOA-T0)`); `src/CfdWorkbench.Analysis/WingDesign/CouncilComputeBarrier.cs:102` (`Receipts`); `src/CfdWorkbench.Analysis/WingDesign/CouncilComputeBarrier.cs:112` (`crossed = comparator switch`) | Verified |
| Missing Stage-4 convergence reply seals the run as `StoppedByRefusal` | `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:579` (`StoppedByRefusal`) | Verified |
| `Eligible` checks `Feasible`, `Reviewed`, and standing `HardVeto` findings rather than reading crossed receipts directly | `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:1380` (`c.Feasible`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:1381` (`Reviewed`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:1382` (`Evidence.Standing`) | Verified |
| `OsCredentialStore` stores BYOK keys in Windows Credential Manager (DPAPI) with zero plaintext fallback | `src/CfdWorkbench.Persistence/Assistant/OsCredentialStore.cs:13` (`CRED_TYPE_GENERIC`); `src/CfdWorkbench.Persistence/Assistant/OsCredentialStore.cs:17` (`Zero plaintext file fallback`); `src/CfdWorkbench.Persistence/Assistant/OsCredentialStore.cs:21` (`class OsCredentialStore`) | Verified |
| `AssistantService` mediates outbound BYOK calls; council telemetry emits eight `wing.council.*` instruments | `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs:142` (`class AssistantService`); `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs:536` (`transport.SendAsync`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:70` (`eight bounded-tag council instruments`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:73` (`wing.council.runs`) | Verified |
| Live council benefit over the T1 baseline has not been measured in this review | — | Flagged |

## Live GPU tier

The Live GPU tier has **no ADR**. See Drift row 3.

| Claim | Citation | Confidence |
|---|---|---|
| `LiveGpuLbmSimulator` implements a `D3Q19` Regularized Smagorinsky LES fluid explorer with a DirectCompute pipeline and CPU fallback | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:12` (`Regularized Smagorinsky LES fluid explorer`); `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:138` (`TryCreate`); `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:230` (`Managed C# D3Q19 CPU Fallback`) | Verified |
| `D3d11ComputeContext.TryCreate` creates the optional Direct3D 11 compute device | `src/CfdWorkbench.Analysis/LiveGpu/D3d11ComputeContext.cs:55` (`TryCreate`) | Verified |
| `LiveGpuModuleInitializer` registers `LiveGpuLbmSimulator` as the default factory provider on assembly load | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:12` (`ModuleInitializer`); `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuModuleInitializer.cs:15` (`RegisterDefault`) | Verified |
| `LiveGpuLbmSimulator` blends `0.78 * aero.ClSteady + 0.22 * clLbmRaw` for reported `cl` | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78 * aero.ClSteady`) | Verified |
| `StudioWorkspaceView.LiveGpu` prints `Cl` and `Cd` in the `/visualize status` reply and in its HUD line, neither with the word `qualitative` (a search of the file finds none), and its verify command is built by `BuildVerifyInOpenFoamSlashCommand()` | `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:152` (`BuildVerifyInOpenFoamSlashCommand`); `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:854` (`Cl {f.Telemetry.Cl:0.000}`); `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:1239` (`Cl {tel.Cl:`) | Verified |
| Whether the Live GPU tier should get an accepted ADR or be narrowed to visualization-only awaits an Owner decision | — | Flagged |

## Drift

| Area / Document | Claimed vs as built | Citation | Confidence |
|---|---|---|---|
| ADR-0014 mesh route | Resolved 2026-12-29 (ADR-0014, Amendment 1 Part A). Decision 3 names `blockMesh` + `snappyHexMesh`, line 108 names `Gmsh` as route of record, `CfdRunVerb.cs` defaults to `"gmsh"`, and the structured wing route is `StructuredWingMesh` (FR-231; **DECISION NEEDED**) | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:121` (`### Part A — mesh route of a 3D wing`); `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:47` (`blockMesh`); `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:108` (`Gmsh is the route of record`); `src/CfdWorkbench.Cli/CfdRunVerb.cs:57` (`"gmsh"`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:56` (`class StructuredWingMesh`) | Verified |
| ADR-0014 distro name | Resolved 2026-12-29 (ADR-0014, Amendment 1 Part B). Decision 1 names `LocalCfdRunSubstrate.DefaultDistro` (`cfdw-openfoam2512-arm64`), while code uses `RouteCatalogue.WslDistroName` (`"cfdw-openfoam2512"`) with `-arm64` legacy fallback | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:177` (`### Part B — distro name`); `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:42` (`cfdw-openfoam2512-arm64`); `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:43` (`LocalCfdRunSubstrate.DefaultDistro`); `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:30` (`WslDistroName`); `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:33` (`LegacyArm64WslDistroName`) | Verified |
| Live GPU tier | No ADR exists for `Analysis/LiveGpu/**` (a search of `docs/adr/` for the tier's name finds none), and the `/visualize status` reply and the HUD line print blended Cl/Cd without a qualitative label (FR-206; **DECISION NEEDED**) | `src/CfdWorkbench.Analysis/LiveGpu/LiveGpuLbmSimulator.cs:874` (`0.78 * aero.ClSteady`); `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:854` (`Cl {f.Telemetry.Cl:0.000}`); `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.LiveGpu.cs:1239` (`Cl {tel.Cl:`) | Verified |
| ADR-0016 M4 allowlist and write cadence | Resolved 2026-12-29 (ADR-0016, Amendment 1). ADR-0016 cites a 24-type allowlist and `100–250` iteration `in_situ_interval`; code has 25 `TypesAllowed` entries (with `nutUSpaldingWallFunction`) and fixes `SurfaceInterval = 500` (matching `cfd-studio.md` §9) | `docs/adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md:63` (`## Amendment 1`); `docs/adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md:35` (`24-type`); `docs/adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md:39` (`100–250`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:9` (`25-entry TYPES_ALLOWED`); `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:36` (`SurfaceInterval = 500`) | Verified |
| `cfd-studio.md`, ADR-0015, ADR-0016, ADR-0017 status text | Resolved 2026-12-29: Ruling 385 rules `cfd-studio.md` accepted, and the body headers of all four documents now read `Accepted`. History, before that change: Ruling 381 ordered the four body headers corrected to match the frontmatter, and the `cfd-studio.md` header stayed open because the `ACCEPTED` line of Ruling 328 names only the three ADRs | `docs/architecture/cfd-studio.md:36` (`Status:** Accepted (Ruling 328`); `docs/adr/0015-studio-primary-shell-and-durable-envelope.md:29` (`Status:** Accepted (Ruling 328`); `docs/adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md:28` (`Status:** Accepted (Ruling 328`); `docs/adr/0017-tier1-coupled-composite-beam-stiffness-sizing.md:24` (`Status:** Accepted (Ruling 328`); `docs/notes/rulings.md:3383` (`docs/architecture/cfd-studio.md is accepted`); `docs/notes/rulings.md:3359` (`BODY STATUS HEADERS (cfd-studio.md, ADR-0015, 0016, 0017): corrected in place to match the frontmatter`); `docs/notes/rulings.md:3383` (`Line 35 of the body still waits for the gate that Ruling 328 held`); `docs/notes/rulings.md:2368` (`ACCEPTED: ADR-0015, ADR-0016 and ADR-0017`) | Verified |
| `cad-export-kernel.md` (`status: proposed`) | Resolved 2026-12-29 (`cad-export-kernel.md`, As built). Status header says writers exist awaiting `SPIKE-CAD-02`, while §5–§7 and ADR-0013 still read pre-spike; `StepAp203Export` (Option B pure C#) and `Rhino3dmExport` (`Rhino3dm 8.35.0`) exist in Core | `docs/architecture/cad-export-kernel.md:32` (`Export writers implemented`); `docs/architecture/cad-export-kernel.md:212` (`zero product code is written`); `docs/adr/0013-cad-export-kernel.md:30` (`Proposed`); `src/CfdWorkbench.Core/StepAp203Export.cs:12` (`class StepAp203Export`); `src/CfdWorkbench.Core/Rhino3dmExport.cs:48` (`class Rhino3dmExport`); `src/CfdWorkbench.Core/CfdWorkbench.Core.csproj:10` (`Rhino3dm`) | Verified |
| `ai-multi-section-wing-goal-seeking.md` (`draft`) and `multi-model-rigor-council.md` (`draft`) | Architecture docs remain `draft` while ADR-0018, ADR-0019, and ADR-0020 are `accepted` and implemented: ADR-0018 and ADR-0020 in `Analysis/WingDesign`, ADR-0019 under `Analysis/Assistant` and `Persistence/Assistant` | `docs/architecture/ai-multi-section-wing-goal-seeking.md:5` (`status: draft`); `docs/architecture/multi-model-rigor-council.md:5` (`status: draft`); `docs/adr/0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md:5` (`status: accepted`); `docs/adr/0019-google-gemini-byok-and-settings-v2.md:5` (`status: accepted`); `docs/adr/0020-compute-mediated-multi-model-rigor-council.md:5` (`status: accepted`); `src/CfdWorkbench.Analysis/WingDesign/MultiFidelityGoalSeeker.cs:37` (`class MultiFidelityGoalSeeker`); `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs:92` (`class MultiModelRigorCouncil`); `src/CfdWorkbench.Analysis/Assistant/ByokLlmTransport.cs:243` (`AssistantProviderKind.GoogleGemini`); `src/CfdWorkbench.Persistence/Assistant/AssistantSettingsStore.cs:778` (`AssistantProviderKind.GoogleGemini`) | Verified |
| `solver-time.md` (`proposed`) and `adr-gpu-solver-time` (`proposed`) | Resolved 2026-12-29 (`solver-time.md` and `gpu-solver-time.md`, As built). Calibration architecture remains `proposed`; `Su2CaseEmitter` exists while the active pipeline refuses non-OpenFOAM backends | `docs/architecture/solver-time.md:5` (`status: proposed`); `docs/adr/gpu-solver-time.md:5` (`status: proposed`); `src/CfdWorkbench.Core/CfdRun/Su2CaseEmitter.cs:11` (`class Su2CaseEmitter`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:142` (`CfdBackendKind.OpenFoamEsi`) | Verified |
| `application.md` historical text | Older text said Analysis unavailable, adapters absent, and macOS target (reconciled in `application.md` this sweep; §10.6 `⌘Z` and §10.7 `Show in Finder` remain dated historical text) | `docs/architecture/application.md:427` (`⌘Z`); `docs/architecture/application.md:453` (`Show in Finder`) | Verified |
| `StudioOrchestrator` vs `StudioSolvePlan` duration | Copy says `"about two hours"` while `StudioSolvePlan.EstimatedMinutesPerPoint` is `90` (FR-215) | `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs:672` (`about two hours`); `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:36` (`EstimatedMinutesPerPoint = 90`) | Verified |
| `StructuredWingMesh` revision and rounded tip | `Revision = 4` holds while rounded tips are meshed open; `LocalCfdRunSubstrate.BuildMetrics` uses `MaxX - MinX` while far field uses `rootChord` (FR-200/201/202) | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:68` (`Revision = 4`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:358` (`FlatTipLoftSource`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:459` (`rootChord`); `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:430` (`w.MaxX - w.MinX`) | Verified |
| `ADR-0002` and `ADR-0012` past `review-by` | Resolved 2026-12-29: ADR-0002 is `accepted` by Ruling 385 and ADR-0012 is `superseded`, and neither carries a review date. History, before that change: ADR-0002 was `in-review` and dated `2026-12-22`, ADR-0012 was dated `2026-11-03`, and Ruling 380 asked for the same rule only if they were accepted | `docs/adr/0002-foildsl-authority.md:5` (`status: accepted`); `docs/adr/0002-foildsl-authority.md:12` (`none while accepted`); `docs/notes/rulings.md:3383` (`ADR-0002 is amended, then accepted`); `docs/adr/0012-openfoam-backend-macos.md:5` (`status: superseded`); `docs/adr/0012-openfoam-backend-macos.md:18` (`review-by: ""`); `docs/notes/rulings.md:3353` (`ADR-0002 (2026-12-22) and ADR-0012 (2026-11-03) also carry past dates`); `docs/notes/rulings.md:3353` (`applies the same rule if they are accepted`); `docs/notes/rulings.md:3359` (`ADR-0002 (in-review) keeps a real date`) | Verified |
