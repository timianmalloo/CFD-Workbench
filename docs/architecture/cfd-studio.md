---
id: architecture-cfd-studio
title: "Architecture — CFD Studio v2 (CLI-Centric Spec-Driven & Proof-Centric Hydrofoil Workbench)"
type: architecture
status: accepted
owner: "@timianmalloo"
phase: "architecture — CFD Studio v2 (studio/v2-cli-centric)"
tags: [architecture, studio, cli-shell, foildsl, foilreq, simreq, openfoam, wsl2, skiasharp, avalonia, loa]
links:
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: architecture-application, rel: refines }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: depends-on }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: depends-on }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-foildsl-authority, rel: depends-on }
  - { to: proof-cfd-studio-spikes, rel: tested-by }
  - { to: ui-review-cli-centric-cfd-studio, rel: relates-to }
  - { to: note-20261212-studio-stack-and-flow-decisions, rel: depends-on }
review-by: "2027-06-12"
summary: >-
  Top-level architecture for CFD Studio v2 on the studio/v2-cli-centric product fork: a single-process
  Windows x64/ARM64 C#/.NET 10 + Avalonia 11.3.14 modular monolith pairing a borderless spec-driven CLI
  stream with a hardware-accelerated Skia 3D multi-view (Iso/Top/Side/Front/Back + free orbit + direct
  3D slice drag) side viewport, Tier-0/1 coupled composite-beam stiffness sizing, live WSL2 OpenFOAM
  v2512 ParaView-free flow extraction, five deterministic proof gates (P1-P5), and a 1-click Manual
  Workbench toggle over one shared FoilDSL 4.3 AuthoringSession, delivered in three vertical waves.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
  - { by: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, on: 2026-12-29, reason: "Amendment 1: the type allowlist and the surface write cadence follow Ruling 363 and cfd-studio section 9." }
  - { by: adr-foildsl-authority, on: 2026-12-29, reason: "Amendment 1 and acceptance (Ruling 385): the envelope extension, the FoilDSL versions and the delivery text follow the code." }
---

# Architecture: CFD Studio v2 (`studio/v2-cli-centric`)

- **Status:** Accepted (Ruling 328, 2026-12-13; confirmed by Ruling 385, 2026-12-29)
- **Tier:** T2
- **Driving spec:** [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) (`STU-01`..`STU-08`, `UX-STU-1`..`UX-STU-6`)
- **Author(s) / date:** Coordinator (`Gemini 4 Neon`) & Peer Council / 2026-12-12

---

## 1. Context, Meadows System Sketch & Constraints

CFD Studio v2 elevates CFD-Workbench into a sparse, industrial-design CLI + single-focus 3D visual side-pane studio (`IndustrialCliStudio`, inspired by Claude Artifacts / Google Antigravity + Apple / Dieter Rams restraint) on our explicit product fork `studio/v2-cli-centric` (branched from `main` `b2cd7a97` to inherit all verified `FoilDSL 4.3`, rounded-tip, BYOK `AI-01..06`, and `FR-057..FR-075` 3D structured-wing OpenFOAM primitives without legacy UI clutter).

### System Dynamics Sketch (Meadows)
- **Stocks (what accumulates):**
  1. `AuthoringSession` (`FoilDSL 4.3` immutable source snapshots & cursor history — **sole geometric authority**, `ADR-0002`).
  2. `Envelope.Studio` (`StudioSessionRecord`: Type-2 versioned `FoilReq 2.0` & `SimReq 1.0` specs, append-only `StudioTurnRecord` transcript/receipts, and `StudioProofGateFact` `P1..P5` ledger).
  3. On-disk WSL2/Windows `VerificationRun` directories & hash-addressed `FlowArtifactBundle` snapshots (`≤ 35 MB`/point).
- **Flows:** User slash commands (`/seed`, `/edit`, `/slice`, `/tweak`, `/solve`, `/flow`, `/compare`, `/undo`) & natural-language briefs → `FoilReq 2.0` / `TypedCadOperation` / `SimReq 1.0` compilers → sub-second local hydro (`ProductWingMethod` / `PanelMethod` / `NeuralFoil`) + 1D coupled beam (`StiffnessSizingEngine`) → M4-linted `OpenFoamCaseEmitter` → WSL2 `cfdw-openfoam2512-arm64` `simpleFoam` live tailing → `FlowArtifactExtractor` → Skia 3D viewport & `AI-03`-grounded 3-part narrative.
- **Feedback Loops & Delays:**
  - *Fast inner loop (`< 100 ms` beam/geometry, `≤ 2.5 s` p95 full local hydro polar):* Bidirectional CLI `/edit` ⇄ inline 3D handles ⇄ `Manual Workbench` (`Ctrl+\`) mutating `AuthoringSession`, immediately invalidating stale `P3–P5` OpenFOAM badges (`Freshness`).
  - *Guarded outer loop (`5–25 min` WSL2 RANS solve):* Human `RunConfirmation` gate (`COMMIT-05`) + live `≥ 1 Hz` `FileShare.Read | FileShare.Delete` residual/force/surface streaming + automatic `runTimeControl` settling gate (`DR-F2-1`, `FR-066`) + clean WSL2 process-tree cancellation (`≤ 5 s`, `OrphanScanResult.Clean`).
- **High-Leverage Structural Point:** Keeping **one in-process `AuthoringSession`** shared between `StudioWorkspaceView` and the 7-area `Manual Workbench`, while compiling all LLM outputs into **closed deterministic grammars (`FoilReq 2.0`, `TypedCadOperation`, `SimReq 1.0`)** before any geometry, file, or WSL2 side effect occurs.

### Hard Constraints
- **Platform:** Windows x64 (`win-x64`) and Windows ARM64 (`win-arm64`) only (`Ruling 310 D1`), `.NET 10.0.402`, `Avalonia.Desktop 11.3.14` (`RestorePackagesWithLockFile=true`), `TreatWarningsAsErrors=true`.
- **Static & Architecture Floors:** `tools/store_subset.py` (`Core` zero-I/O partition), `ArchitectureTests.cs` (`Analysis` never mutates `AuthoringSession`), `tools/check-foildsl-spec-sync.py`, `tools/check-event-subscribers.py`, `xaml-token-lint.py`, `TokenDisciplineTests.cs`, `check-copy-ids.py` (`FR-020`), `LAB-01` copy lint, `READER-SHARE`, and `PROOF-PII`.

---

## 2. Candidate Shapes, LOA Archetype & Capability-Tier Allocation

### Candidate System Shapes Evaluated
1. **Selected — Single-Process Native `.NET 10` / Avalonia Modular Monolith (`StudioWorkspaceView` + `Manual Workbench` Toggle) + WSL2 OpenFOAM v2512 Worker (`ADR-0015`, `ADR-0016`, `ADR-0017`):** Zero IPC serialization lag between CLI commands and 7-area CAD (`≤ 50 ms` workspace toggle (measured for a switch with no new edit; the first one back to Studio after a manual edit took 1.1 to 1.9 s on 2026-12-31, repair open), shared Undo/Redo), zero new NuGet packages (`SkiaSharp 2.88` `DrawVertices`), zero ParaView install, and full reuse of `214,746` verified LOC.
2. **Rejected — Full Rust + `wgpu` / GPUI Rewrite:** Months of re-implementing exact-rational `FoilDSL 4.3`, STEP/3DM CAD kernels, and 7-area `Manual Workbench` for `0%` OpenFOAM solver speedup (`note-20261212-studio-stack-and-flow-decisions` D1).
3. **Rejected — Embedded WebView2 Hosting HTML/Three.js + Local HTTP Daemon:** Splits accessibility (`UIA`), theme tokens, focus restoration, and pointer capture across two UI runtimes and introduces a loopback IPC attack/desync surface (`ADR-0003`).

### LOA Archetype & Rationale
- **Selected Composition:** **Archetype C (Tool-Mediated Constructor)** + **Archetype E (Generate-Verify-Select)** + **Archetype B (Grounded Explainer)** under explicit human gate confirmations.
- **Rejected Archetypes:** **Archetype A (Freeform Chat Wrapper)** — rejected because raw LLM coordinates/dicts violate `FoilDSL` validity and `ADR-0014` M4 safety (~14-point CAE fidelity drop in `KB 10`); **Archetype G/I (Autonomous Multi-Agent Cloud Swarm at Runtime)** — rejected because product runtime must work 100% offline (`AI-01`) with a single audited BYOK endpoint (`AI-04`).

### Capability-Tier Allocation (LOA P1, P2, P3)

| Capability | Tier | Why this tier (not cheaper / not dearer) |
|---|---|---|
| Slash commands (`/seed`, `/edit`, `/slice`, `/tweak`, `/solve`, `/flow`, `/compare`, `/undo`), `FoilReq 2.0` & `SimReq 1.0` EBNF parsing/validation | **T0** (Deterministic C# `Core.Studio`) | Exact grammar & unit math; 0 tokens, `< 2 ms`, 100% offline (`AI-01`). |
| Tension detection (cavitation `σ` vs. `t/c` vs. 1D coupled beam deflection `w_tip` & washout `θ_tip`) and serial clarification selection | **T0** (`Core.Studio`) | Physics equations (`ITTC`, `StiffnessSizingEngine` `0.09 ms`) are deterministic; an LLM must never guess physical feasibility. |
| Local fast hydrodynamics (`ProductWingMethod` VLM, `PanelMethod`, `NeuralFoilPolarSource`) & `FoilDSL 4.3` certification | **T0** (`Core` + `Analysis`) | Existing verified numerical solvers (`≤ 2.5 s` p95); deterministic certificates (`Geometry.Assess`). |
| `SimReq 1.0 → TypedCaseModel[]` compilation, `OpenFoamCaseEmitter`, M4 dict lint, WSL2 `simpleFoam` launch, live tailing, `FlowArtifactExtractor` | **T0** (`Core.CfdRun` + `Analysis.Studio`) | Security-critical (`allowSystemOperations 0`, `TYPES_ALLOWED`) and numerically exact (`DR-F2-1`, `READER-SHARE`). |
| Deterministic 3-part baseline verdict & ranked next-step synthesis (`StudioNarrativeBuilder`) | **T0** (`Core.Studio`) | Guarantees full 3-part narrative (`Design Intent → Qualitative & Quantitative Fit/Gap → Proposed Next Actions`) even in **Offline Mode** (`AI-01`) with `0` ungrounded numerals! |
| Natural-language brief → `FoilReq 2.0` / `SimReq 1.0` / `TypedCadOperation` translation & enriched plain-English riding prose | **T2** (Single-endpoint BYOK LLM via `AssistantService`) | Unstructured human prose requires language reasoning, strictly post-checked by Tier-0 EBNF, `AI-03` numeral grounding, `LAB-01`, and `FR-020` validators (falling back cleanly to T0 on refusal/offline). |

---

## 3. Domain Model & Durable Data Representation (`DM1–DM18`)

| Bounded Context | Aggregate Root & Protected Invariant | Grain & History Rule (`DM3–DM8`) |
|---|---|---|
| **Shape Authoring (`Core`)** | `AuthoringSession` — at most one active draft; only a `Certified` `FoilDSL 4.3` snapshot commits as an `AcceptedRevision`. | **Dimension/Snapshot:** One row = one immutable UTF-8 `FoilDSL 4.3` byte sequence (`SHA-256` + `SurfaceHash`, Type-2). |
| **Studio Workflow (`Core.Studio`)** | `StudioSessionRecord` (`0..1` per `.cfdw.json` in `Envelope.Studio`) — every gate fact `P1..P5` and turn receipt references an existing `ReqVersionId`, `SimReqId`, `AcceptedId`, `SurfaceHash`, or `RunId`; `P3..P5` are valid **iff** bound `SurfaceHash == current SurfaceHash` (`derive, don't store` staleness!). | **Dimensions (Type-2):** `FoilReq2VersionRecord` (one accepted/clarified design spec revision), `SimReqVersionRecord` (one CFD experiment spec revision). **Append-Only Facts:** `StudioTurnRecord` (one user command, receipt, gate prompt, or verdict turn, chunked `<= 1,024 B`/line), `StudioProofGateFact` (one `P1..P5` gate evaluation). |
| **Stiffness Sizing (`Core.Studio`)** | `StiffnessSizingResult` (value object derived from `(SurfaceHash, StiffnessBlock)` — never stored redundantly as mutable state). | **Derived Projection (`DM7`):** Recomputed deterministically in `0.09 ms`; measures (`w_tip %`, `θ_tip deg`, `EI N·m²`) classified **non-additive** across revisions. |
| **CFD Verification & Flow (`Core.CfdRun` + `Analysis.Studio`)** | `FlowArtifactBundle` — immutable derived flow diagnostic bundle hash-bound to `(RunId, SurfaceHash, MeshHash, TimeDirectory)`. | **Immutable Fact Bundle (on-disk cache/run folder, never inlined in `.cfdw.json`):** `Cp`, `V_crit`, `Cf,x` non-additive point fields; solver wall-time & disk bytes additive across distinct points. |

---

## 4. Component Map, Boundaries & Seam Contracts

```mermaid
flowchart TB
    subgraph Desktop["CfdWorkbench.Desktop (Avalonia 11.3.14 + SkiaSharp 2.88)"]
        Toolbar["StudioTopToolbar (44 px)\nProject/Rev · Proof Pill · Studio <-> Manual Toggle (Ctrl+\\)"]
        CliPane["StudioCliStreamView\nBorderless Turns · 1-Line Receipts · Focal Gate · / Palette"]
        SidePane["StudioSidePaneView (#17272c Invariant Viewport)\nLens Tabs: Foil | Polars | Sim | Flow | Verdict"]
        Viewport3D["StudioFlowViewportControl (Skia DrawVertices)\nIso·Top·Side·Front·Back (1-5) · Free Orbit · Direct 3D ⇄ Slice η Drag"]
        ManualWB["Existing 7-Area Manual Workbench (DockHost + ActivityRail)"]
    end

    subgraph Analysis["CfdWorkbench.Analysis (Read-Only Compute & Orchestration)"]
        Orch["Studio/StudioOrchestrator\nBYOK AI-03..06 + Local Hydro + Live Solve Loop"]
        Streamer["Studio/StudioInSituStreamer\n1 Hz FileShare.Read|Delete WSL2 Tailer"]
        Extractor["Studio/FlowArtifactExtractor\nwingSurface .raw -> 3D Cp/Cf,x + RK4 Streamlines + Q Helices + Pins"]
        ExistingAna["ProductWingMethod · PanelMethod · NeuralFoil · CfdCasePipelineService · AssistantService"]
    end

    subgraph Core["CfdWorkbench.Core (Pure Zero-I/O STORE-SUBSET)"]
        AuthSess["AuthoringSession (FoilDSL 4.3 Sole Authority)"]
        Grammars["Studio/FoilReq2Parser + SimReqParser + StudioSlashCommandParser"]
        Beam["Studio/StiffnessSizingEngine (Tier-0 Polygon + Tier-1 20-Elem Coupled Beam)"]
        Ledger["Studio/StudioProofLedger (P1-P5) + StudioNarrativeBuilder (LAB-01/FR-020 Clean)"]
        CaseEmit["CfdRun/OpenFoamCaseEmitter + MeshGateEvaluator + CfdRunStateMachine"]
    end

    subgraph Persistence["CfdWorkbench.Persistence & WSL2"]
        Store["WindowsProjectStore (.cfdw.json Envelope.Studio?) + OsCredentialStore (DPAPI)"]
        Wsl["WSL2 cfdw-openfoam2512-arm64 (env -i, allowSystemOperations 0, simpleFoam)"]
    end

    Toolbar --> ManualWB
    Toolbar --> CliPane
    CliPane --> Orch
    CliPane --> AuthSess
    ManualWB --> AuthSess
    SidePane --> Viewport3D
    Orch --> Grammars
    Orch --> Beam
    Orch --> Ledger
    Orch --> ExistingAna
    Orch --> Streamer
    Streamer --> Extractor
    ExistingAna --> CaseEmit
    ExistingAna --> Wsl
    AuthSess --> Store
```

### Sourced Contracts at Every Seam

| Seam / Dependency | Contract Relied On | Source / Spike | Confidence |
|---|---|---|---|
| `AuthoringSession` & `Envelope.Studio?` | Single `FoilDSL 4.3` authority; optional `Envelope.studio` JSON field (`<= 1,024 B` UTF-8 line chunks, `<= 4,096 B`/line, `<= 8 MB` file). | `AuthoringSession.cs`, `NotebookRecords.cs`, `ADR-0015` | **Verified** |
| `CfdWorkbench.Core` `STORE-SUBSET` | Zero `System.IO.File`/`Directory`/`FileStream`/`Environment` calls in `Core.Studio/**`. | `tools/store_subset.py` | **Verified** |
| `CfdWorkbench.Analysis` Read-Only Rule | `Analysis.Studio/**` never calls `Begin*`/`Update*`/`Apply*`/`Cancel`/`Undo`/`Redo`/`ProfileAt` on `AuthoringSession`; returns `StudioEditPlan` for Desktop/CLI to commit. | `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs` | **Verified** |
| Event Subscriber Rule | Zero unsubscribed C# `event` declarations in `src/` (progress streamed via `IProgress<StudioStreamUpdate>` / callbacks). | `tools/check-event-subscribers.py` | **Verified** |
| WSL2 OpenFOAM v2512 & M4 Lint | `wingSurface` (`p`, `wallShearStress`), `wingYPlus`, `forceCoeffs`, `solverInfo`, `runTimeControl` within `TYPES_ALLOWED` & `LIBS_ALLOWED`; `FileShare.Read \| FileShare.Delete`. | `OpenFoamCaseEmitter.cs`, `CfdOutputHarvester.cs`, `proof-cfd-studio-spikes` S1 | **Verified** |
| Skia 3D Multi-View & Slice Viewport | `Avalonia.Desktop 11.3.14` + `SkiaSharp 2.88.0.0` `ICustomDrawOperation` + `SKCanvas.DrawVertices`; 100% `Styles.axaml` theme resources (`xaml-token-lint.py`, `TokenDisciplineTests`). | `SurfaceRenderer.cs`, `Styles.axaml`, `proof-cfd-studio-spikes` S2A | **Verified** |
| 1D Coupled Composite Beam | 20-element `[EI, -K; -K, GJ]` solver (`det > 0`, `+deg` → washout `< 0`, `0.089 ms`, `0.125%` analytical error, mandatory `sizing-only-not-structural-signoff`). | `KB 12`, `ADR-0017`, `proof-cfd-studio-spikes` S2B | **Verified** |

---

## 5. Cross-Cutting Concerns

- **Identity, Security & Trust Boundaries (Hard Veto):**
  - BYOK API keys reside strictly in Windows `DPAPI` (`OsCredentialStore`); `PromptRedactor` strips OS paths/usernames/DRC metadata; `AssistantConsentPreviewDialog` displays exact UTF-8 byte length & `SHA-256` before any outbound call (`AI-04`); untrusted model responses are fenced (`<<<CFDW_QUOTED_DATA`) and never emit raw geometry coordinates or OpenFOAM dictionaries.
  - WSL2 OpenFOAM launches strictly via `wsl.exe -d cfdw-openfoam2512-arm64 -e /usr/bin/env -i ...` with no shell string (`-c` forbidden), app-owned `HOME` (`allowSystemOperations 0`, `Disallowing` banner checked), symlink refusal, and `OpenFoamCaseEmitter.ValidateNoUnsafeTokens` (`ADR-0014`).
- **Failure, Idempotency & Clean Cancellation (LOA P8):**
  - Refused geometry edits (`/edit tip 95`) leave `AuthoringSession` revision `r_n` byte-identical and return a deterministic feasible-bound repair command (`Use 42.4 mm`).
  - Mid-solve cancellation (`Stop Run`) terminates the WSL2 solver process group within `≤ 5 s`, verifies `OrphanScanResult.Clean == true`, and keeps partial logs + prior settled operating points intact.
- **Observability (`IO1–IO12`, LOA P10):**
  - Default-on zero-PII structured telemetry events (`studio.open`, `studio.workspace_switch`, `studio.command`, `studio.beam_solve`, `studio.cfd_stream_tick`, `studio.flow_bundle_load`, `studio.viewport_frame`) recorded on `AuthoringSession` / `ShellEvents` with measured `DurationMs` (degrading to `null` / `"not recorded"`, never `0`).
- **Accessibility & Copy Hygiene (`U1–U20`, `TQ1–TQ12`, `LAB-01`, `FR-020`):**
  - WCAG 2.2 AA contrast across `Dark`, `Light`, and `HighContrast` (invariant `#17272c` `.side-pane` tokens isolated from outer chrome); full keyboard operation (`Ctrl+\` workspace toggle, `/` command menu arrows, `tablist` arrows, `#side-canvas` `Arrows` orbit + `1–5` camera views + `[`/`]`/`0` slice stepping, `Escape` dismissal); 1-click `Table` view parity for `Flow`, `Polars`, and `Sim`; zero `LAB-01` superlatives or `FR-020` internal IDs in user copy.

---

## 6. Load-Bearing Decisions → ADRs

- **[ADR-0015](../adr/0015-studio-primary-shell-and-durable-envelope.md):** CFD Studio primary workspace shell, complementary `Manual Workbench` toggle (`Ctrl+\`), and `Envelope.Studio` Type-2 append-only durable model.
- **[ADR-0016](../adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md):** ParaView-free WSL2 OpenFOAM `surfaces`/`wallShearStress` flow extraction (`FlowArtifactBundle` `≤ 35 MB`) and zero-new-dependency Skia `DrawVertices` 3D multi-view + direct slice-drag viewport.
- **[ADR-0017](../adr/0017-tier1-coupled-composite-beam-stiffness-sizing.md):** Tier-0 exact polygon cross-section inertia and Tier-1 20-element 1D coupled composite beam stiffness sizing in `Core.Studio` (`0.09 ms`, sizing-only boundary).

---

## 7. Vertical Delivery Phasing (End-to-End Slices — Zero Horizontal Big-Bang)

| Wave | End-to-End Capability Proved | Real in This Wave | Mocked / Stubbed Seam (Contract) | Human Validation (Demo) | Automated E2E Test Validation | Unblocks |
|---|---|---|---|---|---|---|
| **Wave 1 (Walking Skeleton + Core Studio, Beam, Persistence & CLI)** | End-to-end offline Studio CLI loop (`cfd-workbench studio` & programmatic `StudioSession`): brief/`FoilReq 2.0` intake → tension check → `FoilDSL 4.3` synthesis & `/edit`/`/slice` mutations → Tier-0/1 20-elem coupled beam + `SimReq 1.0 → TypedCaseModel[]` M4-linted compilation → `.cfdw.json` `Envelope.Studio` round-trip → 3-part `LAB-01`/`FR-020`-clean narrative (`P1–P3`). | `Core/Studio/**` (`FoilReq2`, `SimReq1`, `StiffnessSizingEngine`, `StudioSlashCommandParser`, `StudioProofLedger`, `StudioNarrativeBuilder`, `StudioRecords`), `AuthoringSession` `Envelope.Studio`, `Cli/StudioVerb.cs`. | OpenFOAM 3D flow bundle represented by deterministic fixture contract `FlowArtifactBundle` in CLI tests before Wave 2 live extractor lands. | Run `dotnet run --project src/CfdWorkbench.Cli -- studio ...` to seed, `/edit`, size stiffness, emit `SimReq`, and save/reopen `.cfdw.json`. | `CfdWorkbench.Core.Tests` (`StudioGrammarTests`, `StiffnessSizingTests`, `StudioPersistenceTests`) + `CfdWorkbench.Cli.Tests` (`StudioVerbTests`) + `store_subset.py`. | Wave 2 (`Analysis.Studio`) & Wave 3 (`Desktop.Studio`) in parallel/staged tracks. |
| **Wave 2 (Analysis Studio Orchestrator, Live In-Situ Streamer & ParaView-Free 3D Flow Engine)** | Full multi-fidelity hydro + beam + BYOK `AI-03..06` orchestration, live `1 Hz` `FileShare.Read\|Delete` OpenFOAM checkpoint streaming, and ParaView-free `FlowArtifactExtractor` producing real 3D `Cp`, `V_crit`, `Cf,x` reversal pins, station `η` cuts, 3D RK4 streamlines, and helical `Q` tip-vortex trajectories (`P1–P5`). | `Analysis/Studio/**` (`StudioOrchestrator`, `StudioInSituStreamer`, `FlowArtifactExtractor`), optional `InSituWriteInterval` on `TypedCaseModel`/`OpenFoamCaseEmitter` (100% inside `TYPES_ALLOWED`). | Loopback `HttpListener` (`127.0.0.1`) for deterministic CI BYOK LLM wire tests + synthetic/captured OpenFOAM `postProcessing/wingSurface` time-series fixtures for sub-second CI streaming tests (paired with real WSL2 `cfdw-openfoam2512-arm64` smoke capability). | Run `StudioOrchestrator` / CLI flow harvest over a real OpenFOAM `postProcessing` directory and inspect extracted 3D `FlowArtifactBundle`, hotspots, and 3-part narrative. | `CfdWorkbench.Analysis.Tests` (`StudioOrchestratorTests`, `FlowArtifactExtractorTests`, `StudioInSituStreamerTests`, `ArchitectureTests`) + `READER-SHARE` & `check-event-subscribers.py`. | Wave 3 live 3D `Flow` & `Sim` viewport binding. |
| **Wave 3 (Native Avalonia CFD Studio Primary Shell & 5-Preset + Orbit + Direct-Slice 3D Skia Viewport)** | Complete desktop product experience on Windows x64/ARM64: CFD Studio launches as primary workspace (`≤ 200 ms`) with `44 px` toolbar, `Studio ⇄ Manual Workbench` toggle (`Ctrl+\`, `≤ 50 ms`) sharing one Undo/Redo stack, continuous CLI stream + `/` palette + 1-line receipts, 5-preset (`Iso·Top·Side·Front·Back`) + free 3D orbit + direct draggable `⇄ Slice η` Skia 3D viewport, `Table` twins, and 3-part `Verdict` across all 9 states × 3 `DESIGN.md` themes. | `Desktop/Studio/**` (`StudioWorkspaceView`, `StudioFlowViewportControl`, `StudioCopy`), `ShellHost` / `MainWindow` / `CommandTable` `Studio ⇄ Manual Workbench` integration. | `INotebookSolverRunner` / `IStudioRunAdapter` seam allows instant deterministic harness verification of all 9 UI states while defaulting to real `StudioOrchestrator` + WSL2 OpenFOAM in production. | Launch `CfdWorkbench.Desktop.exe`, run brief → `/edit` → `Ctrl+\` Manual CAD tweak → `Ctrl+\` receipt → inspect 5 camera views, free 3D orbit, drag `⇄ Slice η`, and inspect 3-part Verdict. | Full `bash tools/run-tests.sh` including Release `CfdWorkbench.Desktop.Tests.exe --harness` (`StudioDesktopTests`, pixel/focus/contrast/theme checks, `xaml-token-lint.py`, `TokenDisciplineTests`, `check-copy-ids.py`). | Complete pushed `studio/v2-cli-centric` product milestone. |

---

## 8. LOA Conformance Check (`C1–C11`)

- **C1 (Cheapest sufficient tier):** PASS — all grammars, slash commands, local hydro, 1D beam, case emission, and baseline 3-part narrative run at Tier 0 (`0` tokens).
- **C2 (Deterministic floor):** PASS — `FoilDSL 4.3` Bernstein certificates, `StiffnessSizingEngine`, `OpenFoamCaseEmitter`, `MeshGateEvaluator`, and `DR-F2-1` convergence are 100% deterministic.
- **C3 (Cognition/execution separation):** PASS — BYOK LLM outputs structured text parsed into `FoilReq 2.0` / `SimReq 1.0` / `TypedCadOperation`; LLM never executes shell commands or writes files.
- **C4 (Explicit schema boundaries):** PASS — closed EBNF grammars + immutable C# `record` contracts at every module boundary.
- **C5 (Verification over plausibility):** PASS — `P1–P5` gates + `AI-03` numeral grounding withhold unverified claims.
- **C6 (Bounded loops & termination variants):** PASS — serial clarification capped with `Skip & mark assumed`; LLM repair bounded to `<= 2` retries; OpenFOAM bounded by `MaxIterations` + `runTimeControl`.
- **C7 (State at edges, append-only facts):** PASS — `Envelope.Studio` stores Type-2 specs and append-only turn/gate facts; `FlowArtifactBundle` is immutable by hash.
- **C8 (Idempotency at side-effect boundaries):** PASS — refused edits preserve byte-identical `r_n`; `WindowsProjectStore` uses claim-guarded atomic temp-flush-rename; WSL2 cancel cleans process tree.
- **C9 (Typed tool interfaces):** PASS — `TypedCadOperation` and `TypedCaseModel` reject out-of-range or unsafe tokens with typed `ContractError` codes.
- **C10 (Default-on observability):** PASS — `studio.*` events record measured `DurationMs` with zero PII.
- **C11 (Least-privilege identity):** PASS — DPAPI key storage, single configured endpoint, byte-exact redacted consent preview, and `env -i` + `allowSystemOperations 0` WSL2 sandbox.

---

## 9. Flagged Risks & Residual Unknowns

1. **In-situ surface write cadence (settled 2026-12-14).** The wing run writes its surface fields every 500 iterations, with its checkpoints. Studio reads those files, so a picture costs no write of its own. `in_situ_interval` stays in `SimReq 1.0` for older files; a value other than 500 is refused at confirm.
2. **Existing Desktop Tests Assuming 7-Area Default View on Launch (`[Verified]`):** Existing `CfdWorkbench.Desktop.Tests` suites exercise the 7-area `ShellHost` directly; `ShellHost` will expose a clean `SetStudioMode(bool active)` (`true` by default on product launch, with deterministic `Manual Workbench` access via `Ctrl+\` / `CommandTable` `view.studio.toggle` so all existing 7-area CAD/Analysis/Sweep/Run/Export harness checks remain 100% green alongside the new `StudioDesktopTests` suite!).

---

## 10. Status & Next Action

**As built on 2026-12-29:** Ruling 328 held the Stage-4 gate and Ruling 330 signed off Waves 1 to 3 (`docs/notes/rulings.md:2380`). The table below is history.

| | |
|---|---|
| **Completed** | Top-level architecture (`docs/architecture/cfd-studio.md`), Stage-3 runtime/numerical spikes (`docs/proof/cfd-studio-spikes.md`), load-bearing ADRs (`ADR-0015`, `ADR-0016`, `ADR-0017`), and 3-wave vertical delivery plan. |
| **Remaining** | Independent Owner (`Gemini 4 Carbon`) Stage-4 gate ruling → `/prepare-for-coordination` (`docs/coordination/cfd-studio-v2.md`) → `/execute-with-coordination` across Waves 1, 2, and 3. |
| **Best next action** | Convene independent Owner (`Gemini 4 Carbon`) adversary review to clear Security, Distributed Systems, and Data & Persistence hard vetoes and accept `ADR-0015..0017`, then emit the coordination plan and dispatch Wave 1. |

## As built

Re-checked against source at commit `1a2cfc28`. The old `Verified` labels in §4 were prior claims, not evidence for this sweep.

| Claim | Citation | Confidence |
|---|---|---|
| `Envelope.Studio` holds optional `StudioSessionRecord` (`FoilReqs`, `SimReqs`) | `src/CfdWorkbench.Core/AuthoringSession.cs:48` (`StudioSessionRecord? Studio`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:509` (`sealed record StudioSessionRecord(`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:513` (`IReadOnlyList<FoilReq2VersionRecord>`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:514` (`IReadOnlyList<SimReqVersionRecord>`) | Verified |
| `Analysis` calls no `Core` edit verb or `ProfileAt` (PE metadata check) | `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:14` (`BannedPrefixes`); `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:13` (`ProfileAt`); `tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:17` (`Architecture_AnalysisAssembly_NoEditVerbsNoProfileAt`) | Verified |
| `OpenFoamCaseEmitter.TypesAllowed` has 25 entries including `nutUSpaldingWallFunction` (ADR-0016 Amendment 1 names the entry; its Context keeps the older 24-type count) | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:9` (`25-entry TYPES_ALLOWED`); `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:33` (`nutUSpaldingWallFunction`) | Verified |
| `StudioSolvePlan.SurfaceInterval` is fixed at `500` iterations (matching §9; ADR-0016 Amendment 1 replaces the `100–250` range of its decision 1) | `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:36` (`SurfaceInterval = 500`); `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:80` (`InSituInterval != SurfaceInterval`) | Verified |
| `StudioInSituStreamer` defaults to a 1-second poll interval over OpenFOAM `postProcessing` files | `src/CfdWorkbench.Analysis/Studio/StudioInSituStreamer.cs:16` (`PollInterval { get; init; } = TimeSpan.FromSeconds(1)`); `src/CfdWorkbench.Analysis/Studio/StudioInSituStreamer.cs:71` (`FlowArtifactExtractor.ReadTelemetry`); `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:48` (`The run-monitor view of an OpenFOAM postProcessing tree`) | Verified |
| `FlowArtifactExtractor` exists in `Analysis/Studio` | `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:92` (`static class FlowArtifactExtractor`) | Verified |
| `StiffnessSizingEngine` uses `ElementCount = 20` in pure `Core/Studio` | `src/CfdWorkbench.Core/Studio/StiffnessSizingEngine.cs:12` (`ElementCount = 20`) | Verified |
| `StudioFlowViewportControl` renders via `SkiaSharp` under `Avalonia.Desktop` `11.3.14` | `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs:3815` (`canvas.DrawVertices`); `src/CfdWorkbench.Desktop/CfdWorkbench.Desktop.csproj:14` (`Avalonia.Desktop`) | Verified |
| `ShellHost` exposes `ToggleStudioMode` and `SwitchToStudio` via `SetStudioMode` | `src/CfdWorkbench.Desktop/Shell/ShellHost.cs:1116` (`ToggleStudioMode`); `src/CfdWorkbench.Desktop/Shell/ShellHost.cs:1119` (`SwitchToStudio`) | Verified |
| `RouteCatalogue.WslDistroName` is neutral `cfdw-openfoam2512`, with `cfdw-openfoam2512-arm64` kept only as legacy fallback (not the sole distro as §1/§4 say) | `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:30` (`WslDistroName`); `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:33` (`LegacyArm64WslDistroName`) | Verified |
| `CfdWorkbench.Core.csproj` pins `Rhino3dm` `8.35.0`, so the "zero new NuGet packages" statement holds only for the SkiaSharp viewport, not the whole repo | `src/CfdWorkbench.Core/CfdWorkbench.Core.csproj:10` (`Rhino3dm`) | Verified |
| `tools/check-event-subscribers.py` checks that every C# `event` declared under `src/` has a `<name> +=` subscriber under `src/` (ignoring test subscriptions) except the four entries in `ALLOWED`, and fails on stale `ALLOWED` entries | `tools/check-event-subscribers.py:2` (`every event declared in src/ has a subscriber in src/`); `tools/check-event-subscribers.py:38` (`ALLOWED`); `tools/check-event-subscribers.py:59` (`subscribed =`) | Verified |
| Runtime latencies (`<= 200 ms` launch, `<= 50 ms` toggle (measured for a switch with no new edit; the first one back to Studio after a manual edit took 1.1 to 1.9 s on 2026-12-31, repair open), `0.09 ms` beam, `< 3%` I/O overhead) were not re-measured in this sweep | — | Flagged |

### The optional records of the envelope

Ruling 387 asked two things of each optional record of `Envelope`: its authority, and whether it holds a copy of the geometry
that can be written apart from the source. ADR-0002 forbids "an independently writable duplicate of the same geometry fields".
Read at commit `a0d4a4be`. A wave is not an authority, and "none found" is a result: `docs/adr` and `docs/notes/rulings.md` were
searched for the record's name and its wave.

| Record | Authority | Geometry that it holds, and its form | Who writes it (`AuthoringSession`) | Can it be written apart from the source? | Citation | Confidence |
|---|---|---|---|---|---|---|
| `Analysis` | ADR-0011 | Ids and hashes of the revision (`RunInputs`), and result numbers of the run: reference area, span and chord, and per strip the station and the chord | `RecordRun`; `RecordDiscrepancy` adds comparisons; `PruneRunsAtSave` replaces the runs that a save does not keep by tombstones (`src/CfdWorkbench.Core/AuthoringSession.cs:3438` (`PruneRunsAtSave`)) | No. A run is refused unless its surface hash is the one of the accepted revision that it names, and its content hash is computed again on read | `docs/adr/0011-analysis-run-storage.md:53` (`Runs are append-only facts in the native project`); `src/CfdWorkbench.Core/RunRecord.cs:63` (`record RunInputs(string AcceptedId, string SurfaceHash`); `src/CfdWorkbench.Core/RunRecord.cs:79` (`record RunReference(double SRef, double BRef, double CRef`); `src/CfdWorkbench.Core/RunRecord.cs:95` (`record StripLoad(int J, double Y, double Eta, double Chord`); `src/CfdWorkbench.Core/AuthoringSession.cs:3184` (`public void RecordRun(AnalysisRun run)`); `src/CfdWorkbench.Core/AuthoringSession.cs:3267` (`Guard.Require(RunRecord.Verify(run) && SurfaceMatches(run), "DOC-INTEGRITY")`) | Verified |
| `Experiments` | Ruling 271 | An accepted id and a surface hash. No geometry field | `RecordExperiment`, `UpdateDraftExperiment` (a draft only), `AppendSweepEvent`, `RecordSweepAttempt` | No. The hash must be the one of the accepted revision | `docs/notes/rulings.md:2025` (`Add optional top-level Experiments (experiments`); `src/CfdWorkbench.Core/SweepRecord.cs:53` (`record SweepDesignRef(string AcceptedId, string SurfaceHash)`); `src/CfdWorkbench.Core/AuthoringSession.cs:3549` (`public void RecordExperiment(SweepExperiment experiment)`); `src/CfdWorkbench.Core/SweepRecord.cs:338` (`surfaceHashOf(def.DesignRef.AcceptedId) == def.DesignRef.SurfaceHash`) | Verified |
| `Setup` | Ruling 272 | Copied numbers. The recipe holds the span, chords, taper, angles and root thickness that the seed solver put out; the soft targets are wishes, not the shape | `Seed` and `HandoffNotebookCandidate`, each in one step with the accepted revision that it seeds; `RecordDrcExclusion` adds no geometry; `UpdateGoalState` appends a version of the goal state and changes no geometry (`src/CfdWorkbench.Core/AuthoringSession.cs:3921` (`UpdateGoalState`)) | No. The recipe is written once, beside the source that it seeded, names that revision and is under the content hash of the brief. A later edit appends a source revision and leaves the recipe as history | `docs/notes/rulings.md:2031` (`Add optional top-level Setup (setup`); `src/CfdWorkbench.Core/SetupRecords.cs:55` (`Never a second writable geometry AST`); `src/CfdWorkbench.Core/SetupRecords.cs:60` (`double SpanMeters`); `src/CfdWorkbench.Core/AuthoringSession.cs:3697` (`public SetupSeedOutcome Seed(SetupSeedRequest request, string operationId)`); `src/CfdWorkbench.Core/AuthoringSession.cs:3841` (`ContentHash = SetupStore.BriefContentHash(briefDraft)`) | Verified |
| `Cfd` | none found. The comment names a wave, and the design of the record is `docs/design/cfd-run-pipeline.md` | Ids and hashes of the revision; result numbers (reference quantities, the area and box deviation of the mesh, the station of a section case); a candidate's parameter offsets against a base revision | `RecordCfdRun`, `RecordFieldEvidence`, `RecordCandidate` | No. A run or a candidate is refused unless its surface hash is the one of the revision that it names, and the content hash is computed again on read. An offset is not a shape without its base | `src/CfdWorkbench.Core/AuthoringSession.cs:37` (`CFD run, field-evidence, and candidate records (Wave 10)`); `src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:38` (`record WingGeometryDeviation(`); `src/CfdWorkbench.Core/CfdRun/CfdRunRecords.cs:182` (`record CandidateParameterDelta(`); `src/CfdWorkbench.Core/AuthoringSession.cs:4081` (`CfdRunRecords.VerifyRun(run) && CfdRunSurfaceMatches(run)`); `src/CfdWorkbench.Core/AuthoringSession.cs:4117` (`CfdRunRecords.VerifyCandidate(candidate) && CandidateBaseSurfaceMatches(candidate)`) | Verified |
| `Notebook` | none found for the record itself. ADR-0015 keeps it readable, and no more | A candidate's planform numbers, profile ids and, for an own section, its coordinates. The FoilDSL text of a candidate is not stored | `RecordNotebookSession` | No. The numbers describe a candidate and not the accepted geometry. Each candidate is under its own content hash, and a certified one is refused unless the surface rebuilt from its numbers has the recorded hash (one saved before the corner radii may match its sharp outline). Only a certified one reaches the source, and only through `HandoffNotebookCandidate`, which compares the hash again and appends a revision | `src/CfdWorkbench.Core/AuthoringSession.cs:40` (`Wave 13B AI-Guided Design Notebook session record`); `docs/adr/0015-studio-primary-shell-and-durable-envelope.md:44` (`retains read compatibility for existing`); `src/CfdWorkbench.Core/Notebook/CandidateIntentValidator.cs:16` (`record CandidateIntentDelta(`); `src/CfdWorkbench.Core/Notebook/NotebookRecords.cs:57` (`bytes are NOT stored`); `src/CfdWorkbench.Core/Notebook/NotebookRecords.cs:460` (`cand.GeometryStatus, nameof(GeometryStatus.Certified)`); `src/CfdWorkbench.Core/AuthoringSession.cs:4403` (`NB-CANDIDATE-NOT-CERTIFIED`); `src/CfdWorkbench.Core/Notebook/NotebookRecords.cs:464` (`RebuiltSurfaceHash(cand.Delta) == cand.SurfaceHash`); `src/CfdWorkbench.Core/AuthoringSession.cs:4339` (`public NotebookSessionRecord RecordNotebookSession(NotebookSessionRecord sessionRecord)`) | Verified |
| `Optimizations` | none found. The comment names a wave and three requirement ids, and the design of the record is `docs/design/local-optimization.md` | The start value and the bounds of each design variable; the vector of each evaluation; for each candidate its whole FoilDSL source as base64 chunks, with a surface hash | `RecordOptimization`, `RecordOptimizationEvaluation`, `RecordOptimizationCandidates`; `AppendOptimizationEvent` appends a lifecycle event (`src/CfdWorkbench.Core/AuthoringSession.cs:4654` (`AppendOptimizationEvent`)) | The text of a candidate is a proposal and not the accepted geometry. It reaches the source only through `HandoffOptimizationCandidate`, which parses it, compares its hash and appends a revision. **But that is the only place where the text is compared with its hash:** the writer and the check of the store test that the chunks decode, and the writer replaces the whole list | `src/CfdWorkbench.Core/AuthoringSession.cs:43` (`Wave 14 Area 4 local multipoint optimization experiments`); `src/CfdWorkbench.Core/OptimizationRecord.cs:42` (`double BaselineValue`); `src/CfdWorkbench.Core/OptimizationRecord.cs:114` (`string[] FoilDslBase64Chunks`); `src/CfdWorkbench.Core/AuthoringSession.cs:4707` (`Candidates = candidates.ToArray()`); `src/CfdWorkbench.Core/OptimizationRecord.cs:489` (`_ = DecodeChunks(cand.FoilDslBase64Chunks)`); `src/CfdWorkbench.Core/AuthoringSession.cs:4742` (`Guard.Require(parsed.SurfaceHash == candidate.SurfaceHash, "DOC-INTEGRITY")`) | Verified |
| `Studio` | ADR-0015 | Ids and hashes; the text of requirement and simulation specs; the text of turns, decisions and audit entries, with metric numbers. A requirement spec can hold limits on size, which are wishes and not the shape. No field for a shape | `RecordStudioSession`, `AppendStudioDecision`, `AppendStudioAuditEntry` | No. ADR-0015 lets the record name geometry by identity only. A turn that names a revision and a surface hash is refused unless the two belong together | `docs/adr/0015-studio-primary-shell-and-durable-envelope.md:47` (`never duplicating geometry coordinates`); `src/CfdWorkbench.Core/Studio/StudioContracts.cs:509` (`public sealed record StudioSessionRecord(`); `src/CfdWorkbench.Core/AuthoringSession.cs:4191` (`public StudioSessionRecord RecordStudioSession(StudioSessionRecord sessionRecord)`); `src/CfdWorkbench.Core/Studio/StudioProofAndNarrative.cs:799` (`acceptedSurfaceHash(turn.AcceptedId) == turn.SurfaceHash`) | Verified |

Every writer appends or replaces a record inside the session, under its lock. No writer of an optional record changes the source
history, except the three that append an accepted revision in the same step: `Seed`, `HandoffNotebookCandidate` and
`HandoffOptimizationCandidate`.
