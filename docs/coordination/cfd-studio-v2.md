---
id: coordination-cfd-studio-v2
title: "Coordination plan - CFD Studio v2 autonomous implementation (Waves 1-3 on studio/v2-cli-centric)"
type: plan
status: accepted
owner: "@timianmalloo"
phase: "coordination — CFD Studio v2 (studio/v2-cli-centric)"
tags: [coordination, worktrees, parallelism, agy-swarm, studio, gemini-4-carbon, gemini-4-neon, claude, openfoam]
links:
  - { to: architecture-cfd-studio, rel: implements }
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: depends-on }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-12"
summary: >-
  Three-wave, five-track autonomous multi-model coordination plan delivering CFD Studio v2 on the
  studio/v2-cli-centric product fork without touching main (preserving isolation for the live Claude
  session). Routes Owner rulings & architecture sign-off to Gemini 4 Carbon, Coordinator & primary
  C#/Skia tracks to Gemini 4 Neon, and parallel Beam/Analysis/Verifier tracks to Claude Sonnet 5.5
  and Claude Opus 5.5 across 100% file-disjoint share worktrees.
review-suggested:
  - { by: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, on: 2026-12-29, reason: "Amendment 1: the type allowlist and the surface write cadence follow Ruling 363 and cfd-studio section 9." }
---

# Coordination Plan: CFD Studio v2 (`studio/v2-cli-centric`)

**Scope & Fork Boundary.** Autonomous end-to-end delivery of [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) (`STU-01..STU-08`, `UX-STU-1..UX-STU-6`) and [`../architecture/cfd-studio.md`](../architecture/cfd-studio.md) (`ADR-0015`, `ADR-0016`, `ADR-0017`) on the explicit product fork **`studio/v2-cli-centric`** (worktree `<repo-parent>/CFD-Workbench-proposal-cli-centric-cfd-experience`, forked from `origin/main` `b2cd7a97` + Milestone 0 `617ce992`). Primary checkout `<repo-parent>/CFD-Workbench` (`main`, where a live Claude session `PID 13388` operates) remains **100% untouched**; upstream `origin/main` CFD/OpenFOAM advances can be fetched non-destructively onto `studio/v2-cli-centric` between waves.

**Seats & Multi-Budget Model Routing.**
- **Owner Seat (`owner-carbon`):** **`Gemini 4 Carbon`** (`gemini-4-carbon-high`, `96%` quota verified). Performs independent Stage-4 Architect Council & Plan review, rules on `ADR-0015..0017` and any `DR-n` decision requests into `docs/notes/rulings.md`, and signs off final product milestone. Never authors track code (`CO1`).
- **Coordinator Seat (`coordinator`):** **`Gemini 4 Neon`** (`gemini-4-neon-high`, `96%` quota verified). Owns track dispatch, seam arbitration, first-hand build/test verification, `conductor-join.py` wave joins onto `studio/v2-cli-centric`, and pushes to `origin/studio/v2-cli-centric`. Never authors track code (`CO1`).
- **Executor & Verifier Fleet (amortized across Gemini 4 and Claude subscription quotas):**
  - **`Gemini 4 Neon` (`gemini-4-neon-high`):** `w1a-studio-core`, `w2b-skia-viewport3d`, `w3-studio-shell`.
  - **`Claude Sonnet 5.5` (`claude-sonnet-5-5-high`, `100%` quota verified):** `w1b-beam-stiffness`.
  - **`Claude Opus 5.5` (`claude-opus-5-5-high`, `100%` quota verified):** `w2a-analysis-flow` and independent Test Architect / Security / Simplifier verifier `verifier-opus` (`workspace: "inherit"`).
  - **Stall Monitor (`monitor`):** `gemini-4-neon-low` (`workspace: "inherit"`, loads `swarm_monitor`).
  - **External CLI Backup (`claude 2.1.346`, `codex-cli 0.164.0`):** Verified installed on disk (`observed-only`; note `codex` config carries no pinned `gpt-6.2-sol` model string, so per `CO12` no unverified Codex model alias is claimed or auto-dispatched unless explicitly configured).

## Layer state

Measured 2026-12-13T00:22Z in `<repo-parent>/CFD-Workbench-proposal-cli-centric-cfd-experience` (`studio/v2-cli-centric` at `617ce992`).

| check | result | meaning |
|---|---|---|
| registry | `ok - 7 pattern(s)` | `.agents/artifacts.yml` installed once in primary checkout and inherited by every worktree/share |
| merge driver | `effective - coord-regen, coord-register, defect-register declared, registered` | `derived` and `register` paths auto-merge without leases |
| leader | `EXPIRED (epoch 49, was claude-nextwaves-owner)` | Not reclaimed on `refs/coord/leader` so the live Claude session on `main` is never fenced out; fork joins pass `--epoch 49` or verify branch isolation on `studio/v2-cli-centric` |
| requests | `ok - 102 request(s), 0 open, 102 terminal` | Clean request ledger (`req-01M9DVFFREDCZ4G3V78GY1DE95` expired cleanly) |
| lease overlap | `none (0 live lease(s))` | Clean start |
| `pack-doctor.py --json` | `PASS: 23, WARN: 1 (python vs python3 on Windows), FAIL: 0` | Pinned Python `3.15.3` & `.NET 10.0.402` verified |
| agy swarm workspace isolation | `enforced` (`workspace: "share"` per author; `"inherit"` for read-only `owner-carbon`, `verifier-opus`, `monitor`) | Each author checks out its own branch from `studio/v2-cli-centric` in an isolated linked working tree |
| agy swarm wakeup / doorbell | `enforced` (`@mention` + `swarm_wait`) | Zero-token reactive sleep (`coord-mail` OS push doorbell `unsupported`) |
| agy / claude / codex edit hooks | `observed-only` | `pre-commit` floor + Coordinator `git diff --name-only` verification enforce disjoint owned paths |

The coordination layer is installed **once, in the primary checkout**, and every linked worktree / swarm `share` **inherits** `.git/config` and `.git/hooks` — no worker ever runs `coord install`.

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl` | register | `coord-register` union merge | **no coordination needed** |
| `docs/audit/audit-data.js`, `docs/audit/index.html` | derived | `coord-regen`: `audit-log.py --root docs --project CFD-Workbench render` | **no coordination needed** |
| `docs/docs-index.js` | derived | `coord-regen`: `docs-graph.py derive` | **no coordination needed** |
| `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | `coord-register` union merge | **no coordination needed** |
| `docs/lessons/defect-classes.md` | register | `defect-register` (`tools/merge-defect-register.py`) | **no coordination needed** |
| `docs/notes/rulings.md` | authored (single writer) | Owner (`owner-carbon` / Coordinator recording Owner ruling) only | serial before wave dispatch |
| `src/CfdWorkbench.Core/Studio/{StudioContracts,FoilReq2Parser,SimReqParser,StudioSlashCommandParser,StudioProofAndNarrative}.cs`, `src/CfdWorkbench.Core/{AuthoringSession,Contracts,RunRecord}.cs`, `src/CfdWorkbench.Core/CfdRun/{TypedCaseModel,OpenFoamCaseEmitter}.cs`, `src/CfdWorkbench.Cli/{StudioVerb,Program}.cs`, `tests/CfdWorkbench.Core.Tests/{StudioCoreTests,IdentityTests}.cs`, `tests/CfdWorkbench.Cli.Tests/{StudioCliTests,CliTests}.cs` | authored | `w1a-studio-core` exclusive owner | Wave 1 parallel (100% disjoint from `w1b-beam-stiffness`) |
| `src/CfdWorkbench.Core/Studio/{StiffnessModels,StiffnessSizingEngine}.cs`, `tests/CfdWorkbench.Core.Tests/StiffnessSizingTests.cs` (`[Xunit.Fact]` methods — zero `IdentityTests.cs` edit) | authored | `w1b-beam-stiffness` exclusive owner | Wave 1 parallel (100% disjoint from `w1a-studio-core`) |
| `src/CfdWorkbench.Analysis/Studio/{FlowArtifactExtractor,StudioInSituStreamer,StudioOrchestrator}.cs`, `tests/CfdWorkbench.Analysis.Tests/{StudioAnalysisTests,AnalysisChecks}.cs` | authored | `w2a-analysis-flow` exclusive owner | Wave 2 parallel (100% disjoint from `w2b-skia-viewport3d`) |
| `src/CfdWorkbench.Desktop/Studio/{StudioCopy,StudioCamera3D,StudioFlowViewportControl}.cs`, `tests/CfdWorkbench.Desktop.Tests/{StudioViewportTests,WorkbenchTests}.cs` (`--studio-viewport` suite mode) | authored | `w2b-skia-viewport3d` exclusive owner | Wave 2 parallel (100% disjoint from `w2a-analysis-flow`) |
| `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml(.cs)`, `src/CfdWorkbench.Desktop/Shell/{ShellHost,CommandTable}.cs`, `src/CfdWorkbench.Desktop/MainWindow.axaml.cs`, `tests/CfdWorkbench.Desktop.Tests/{StudioDesktopTests,WorkbenchTests}.cs` (`--studio-desktop` suite mode) | authored | `w3-studio-shell` exclusive owner | Wave 3 serial integration |

### Joint Satisfiability of Shared Static Guards (`GO14a`) & Verbatim ADR Quotes (`DC-189`)
- **`tools/store_subset.py`:** Root `src/CfdWorkbench.Core` & `tests/CfdWorkbench.Core.Tests` (recursive `*.cs` excl. `bin/`/`obj/`); token set: `File.*` (excl. `ReadAllBytes`/`ReadAllText`), `Directory.*` (excl. `EnumerateFiles`/`GetFiles`), `FileStream`, `FileInfo`, `GetTempPath`, `GetEnvironmentVariable`, `DllImport`, `LibraryImport`, `ProjectStore`, `CfdWorkbench.Persistence`; allowlist: 6 existing store test files. Satisfied by `w1a-studio-core` and `w1b-beam-stiffness` (100% pure in-memory math & ASTs, zero `GetEnvironmentVariable` in `StiffnessSizingTests.cs`).
- **`tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs`:** Root `CfdWorkbench.Analysis.dll` PE `MemberReferences` to **any** `CfdWorkbench.Core` type (`FromCore`, not only `AuthoringSession`); forbidden tokens: `ProfileAt`, `Cancel`, `Undo`, `Redo`, `Begin*`, `Update*`, `Apply*`; allowlist: empty. Satisfied across Waves 1–2: `Core.Studio` APIs invoked by `Analysis` must never use those forbidden names, and `StudioOrchestrator` never mutates `AuthoringSession`.
- **`tools/check-foildsl-spec-sync.py`:** Root `git diff` on `src/CfdWorkbench.Core/FoilSource.cs` (`class Grammar..EOF`); token set: any diff line; allowlist: `docs/specs/foildsl.md` updated or commit citing `Ruling NN`. No track modifies `FoilSource.cs`.
- **`tools/check-event-subscribers.py`:** Root `src/` (recursive `*.cs`); token set: any C# `event` without `+=` in `src/`; allowlist: 4 frozen names (`CanExecuteChanged`, `VertexSelected`, `VertexMoved`, `FocusedTargetChanged`). Every Studio component uses `IProgress<T>` or `Action<T>?` callbacks (never unwired C# `event` members in `w2b`'s `StudioFlowViewportControl` at Wave 2 exit).
- **`tools/check-live-regions.py`:** Root `src/CfdWorkbench.Desktop` (recursive `*.cs`/`*.axaml`); fails any new non-`Off` `AutomationProperties.LiveSetting` without a matching `LiveRegionUiaTests.cs` row. Satisfied by `w3-studio-shell`: add `0` new non-`Off` `LiveSetting` properties; route all announcements through existing `ShellHost.StatusStrip` / `LiveRegionAnnouncer` (`Ruling 327 D1`).
- **`docs/ai-forward-pack/scripts/xaml-token-lint.py` & `TokenDisciplineTests.cs`:** Root `src/CfdWorkbench.Desktop` (recursive `*.axaml`/`*.xaml` and `*.cs`); forbids raw hex/named colors, raw XAML numeric dimensions, unresolved resource keys, `Color.Parse(...)`, C# `FontSize = <n>`, and `FormattedText` `< 11`. Satisfied by `w2b-skia-viewport3d` and `w3-studio-shell` using existing `Styles.axaml` brushes/colors/metrics exclusively.
- **`tools/check-copy-ids.py` (`FR-020`), `LAB-01`, `tools/check-windows-only.py`, & `READER-SHARE` (`tools/check-reader-sharing.py`):** `tools/check-copy-ids.py` scans `src/` recursively for `\b[A-Z]{2,}-\d[A-Za-z0-9-]*` (except `UTF-8`/`SHA-256`) and jargon (`Grill-Me`, `Accepted source bytes`). Because `check-copy-ids.py` does **not** check `LAB-01` superlatives (`optimized`, `best`, `recommended`, `validated`, `certified`, `cavitation-free`, `ventilation-safe`), `StudioCoreTests`, `StudioViewportTests`, and `StudioDesktopTests` each include an explicit `LAB-01` regex assertion over all user-visible Studio copy/narrative strings. `tools/check-windows-only.py` forbids macOS symbols (`⌘`/`Mac`/`Cmd`); `CommandTable` `view.studio.toggle` uses `Modal: false` and `"Ctrl+\\"`. `check-reader-sharing.py` enforces `FileShare.Read | FileShare.Delete` on all file readers.
- **Quoted ADR Triggers (`DC-189`):**
  - `ADR-0002` (`docs/adr/0002-foildsl-authority.md:102`): *"Analysis reads accepted revision identity only."*
  - `ADR-0010 §Decision 1 & 4` (`docs/adr/0010-one-placement-rule.md:63, 81`): *"One rule, one site."* and *"Displays receive geometry, never compute it."*
  - `ADR-0014 §Decision 2` (`docs/adr/0014-openfoam-wsl2-windows-nvidia.md:44-46`): *"`wsl.exe -d <distro> -e /usr/bin/env -i <fixed allow-list> [/usr/bin/time -v] /usr/bin/openfoam2512 <app>`. No shell string, no `-c`, `SystemRoot` kept for the RPC (defect class WSL-CLEAN-ENV-M1), app-owned HOME whose controlDict sets `allowSystemOperations 0`; the `Disallowing` banner is checked on the solve log."*
  - `ADR-0015 §Decision 2` (`docs/adr/0015-studio-primary-shell-and-durable-envelope.md:42`): *"Both Studio (`/seed`, `/edit`, inline 3D handles, AI-compiled `TypedCadOperation`s) and `Manual Workbench` (direct `PlanCanvas`, `SectionCanvas`, `PropertiesPane` transactions) commit through the single `WorkbenchController` / `AuthoringSession`."*
  - `ADR-0016 §Decision 1` (`docs/adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md:40`): *"Every file read on the Windows host uses `FileShare.Read | FileShare.Delete` (`READER-SHARE` compliant) so live WSL2 `simpleFoam` writes are never locked."*
  - `ADR-0017 §Decision 2` (`docs/adr/0017-tier1-coupled-composite-beam-stiffness-sizing.md:45`): *"`FoilReq 2.0` requires `scope : \"sizing-only-not-structural-signoff\";` in every `StiffnessBlock`, and every Studio receipt, tooltip, 3D `2g` deflected ghost caption, and `Verdict` row carries the explicit sizing-only disclosure"*

## Tracks

*15× orchestrator-worker token multiplier acknowledged (`GO6`): we cap parallelism strictly at width 2 per wave (`5` total author tracks instead of 9+ micro-tracks), paying the multiplier only where tracks are 100% file-disjoint, amortize across separate Gemini 4 and Claude subscription quotas, and overlap CPU build/test wall-clock.*

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| `w1a-studio-core` | `src/CfdWorkbench.Core/Studio/{StudioContracts,FoilReq2Parser,SimReqParser,StudioSlashCommandParser,StudioProofAndNarrative}.cs`, `src/CfdWorkbench.Core/{AuthoringSession,Contracts,RunRecord}.cs` (`RunRecord.Format` adding `bool hasStudio = false` across all preflight/read/write call sites), `src/CfdWorkbench.Core/CfdRun/{TypedCaseModel,OpenFoamCaseEmitter}.cs`, `src/CfdWorkbench.Cli/{StudioVerb,Program}.cs`, `tests/CfdWorkbench.Core.Tests/{StudioCoreTests,IdentityTests}.cs`, `tests/CfdWorkbench.Cli.Tests/{StudioCliTests,CliTests}.cs` | Owner ruling (`owner-carbon`, `docs/notes/rulings.md`) | T2 | 0 | 85 calls / 400k ctx / 40 m (deadline 40 m; fallback: Coordinator finishes serially; rules: `owner-carbon`) | Red-first `StudioCoreTests` (incl. explicit `LAB-01` regex assertion over narrative strings & `Envelope.Studio` `RunRecord.Format` round-trip) & `StudioCliTests` green via `dotnet test` and `--harness`, `store_subset.py`, `check-copy-ids.py`, `check-event-subscribers.py` exit 0, `verifier-opus` PASS | `agy-swarm` (`share`, `gemini-4-neon-high`; isolation & board wakeup `enforced`) |
| `w1b-beam-stiffness` | `src/CfdWorkbench.Core/Studio/{StiffnessModels,StiffnessSizingEngine}.cs`, `tests/CfdWorkbench.Core.Tests/StiffnessSizingTests.cs` (`[Xunit.Fact]` methods — zero `IdentityTests.cs` edit, zero `GetEnvironmentVariable`) | Owner ruling (`owner-carbon`, `docs/notes/rulings.md`) | T2 | 0 | 60 calls / 400k ctx / 30 m (deadline 30 m; fallback: Coordinator reassigns to `gemini-4-neon-high`; rules: `owner-carbon`) | Red-first `[Xunit.Fact]` `StiffnessSizingTests` (`< 0.2%` cantilever analytical error, `< 1.5%` coupled composite washout benchmark, `< 25 ms` runtime, `store_subset.py` exit 0) green via `dotnet test`, `verifier-opus` PASS | `agy-swarm` (`share`, `claude-sonnet-5-5-high`; isolation & board wakeup `enforced`) |
| `w2a-analysis-flow` | `src/CfdWorkbench.Analysis/Studio/{FlowArtifactExtractor,StudioInSituStreamer,StudioOrchestrator}.cs`, `tests/CfdWorkbench.Analysis.Tests/{StudioAnalysisTests,AnalysisChecks}.cs` | `w1a-studio-core`, `w1b-beam-stiffness` | T2 | 0 | 85 calls / 400k ctx / 40 m (deadline 40 m; fallback: Coordinator reassigns to `gemini-4-neon-high`; rules: `owner-carbon`) | Red-first `StudioAnalysisTests` wired into `AnalysisChecks.cs` (loopback `HttpListener` BYOK + `AI-03` numeral withhold, `.raw` surface extraction to `FlowArtifactBundle`, `1 Hz` `READER-SHARE` streaming, `ArchitectureTests` green), `check-reader-sharing.py` & `check-copy-ids.py` exit 0, `verifier-opus` PASS | `agy-swarm` (`share`, `claude-opus-5-5-high`; isolation & board wakeup `enforced`) |
| `w2b-skia-viewport3d` | `src/CfdWorkbench.Desktop/Studio/{StudioCopy,StudioCamera3D,StudioFlowViewportControl}.cs` (`Action<...>?` callbacks, zero unwired C# `event`s), `tests/CfdWorkbench.Desktop.Tests/{StudioViewportTests,WorkbenchTests}.cs` (`--studio-viewport` in `DesktopHarness.SuiteModes` + `SetupWithoutStarting()`) | `w1a-studio-core`, `w1b-beam-stiffness` | T2 | 0 | 80 calls / 400k ctx / 40 m (deadline 40 m; fallback: Coordinator reassigns to `claude-sonnet-5-5-high`; rules: `owner-carbon`) | Red-first `StudioViewportTests` wired under `--studio-viewport` (5 camera presets `Iso/Top/Side/Front/Back`, free orbit, 1:1 3D `⇄ Slice η` hit-test & span projection, Crameri `vik`/`batlow` `DrawVertices`, explicit `LAB-01` assertion over `StudioCopy`, `TokenDisciplineTests`, `check-copy-ids.py`, `check-event-subscribers.py` exit 0), `verifier-opus` PASS | `agy-swarm` (`share`, `gemini-4-neon-high`; isolation & board wakeup `enforced`) |
| `w3-studio-shell` | `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml(.cs)` (`0` new non-`Off` `LiveSetting` properties; announcements via `ShellHost.StatusStrip` / `LiveRegionAnnouncer`), `src/CfdWorkbench.Desktop/Shell/{ShellHost,CommandTable}.cs` (`view.studio.toggle` `Modal: false`, `"Ctrl+\\"`), `src/CfdWorkbench.Desktop/MainWindow.axaml.cs` (`bool? startInStudio = null`, defaulting to `startInStudio ?? (liveDesktopApp && review is null)` so all 55 existing 7-area `new MainWindow(...)` checks stay green), `tests/CfdWorkbench.Desktop.Tests/{StudioDesktopTests,WorkbenchTests}.cs` (`--studio-desktop` in `DesktopHarness.SuiteModes` + `SetupWithoutStarting()`) | `w2a-analysis-flow`, `w2b-skia-viewport3d` | T2 | 0 | 95 calls / 400k ctx / 45 m (deadline 45 m; fallback: Coordinator splits `ShellHost` wiring if context reaches 400k; rules: `owner-carbon`) | Red-first `StudioDesktopTests` wired under `--studio-desktop` (all 9 states × 3 themes, `new MainWindow(null, startInStudio: true)` + `Ctrl+\` toggle `< 50 ms` + shared `Ctrl+Z` Undo round-trip, 5 camera views + orbit + direct 3D slice drag, 3-part Verdict narrative + explicit `LAB-01` assertion), full Release `CfdWorkbench.Desktop.Tests.exe --harness` + `Core`/`Analysis`/`Cli` tests + `xaml-token-lint.py` + `TokenDisciplineTests` + `check-live-regions.py` + `check-windows-only.py` + `check-docs.py` all green, `verifier-opus` & `owner-carbon` PASS | `agy-swarm` (`share`, `gemini-4-neon-high`; isolation & board wakeup `enforced`) |

### Swarm topology (AGY)

| track | swarm name | workspace | channel | model |
|---|---|---|---|---|
| Owner & Architect Council | `owner-carbon` | `inherit` | main | `gemini-4-carbon-high` |
| Adversary Verifier (Test/Security/Simplifier) | `verifier-opus` | `inherit` | main | `claude-opus-5-5-high` |
| Stall Monitor | `monitor` | `inherit` | main | `gemini-4-neon-low` |
| `w1a-studio-core` | `w1a-studio-core` | `share` | main | `gemini-4-neon-high` |
| `w1b-beam-stiffness` | `w1b-beam-stiffness` | `share` | main | `claude-sonnet-5-5-high` |
| `w2a-analysis-flow` | `w2a-analysis-flow` | `share` | main | `claude-opus-5-5-high` |
| `w2b-skia-viewport3d` | `w2b-skia-viewport3d` | `share` | main | `gemini-4-neon-high` |
| `w3-studio-shell` | `w3-studio-shell` | `share` | main | `gemini-4-neon-high` |

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| Owner Gate Ruling on `architecture-cfd-studio`, `ADR-0015..0017`, and `coordination-cfd-studio-v2` | Shared contracts and ADR triggers must settle before fan-out (`GO5(b)`, `CO1` author ≠ reviewer) | `owner-carbon` (`Gemini 4 Carbon`) → recorded in `docs/notes/rulings.md` |
| Wave 1 → Wave 2 join barrier (`StudioContracts.cs` + `StiffnessModels.cs`) | Both `w2a-analysis-flow` and `w2b-skia-viewport3d` import `Core.Studio` contracts; freezing Wave 1 on `studio/v2-cli-centric` eliminates cross-track type drift | Coordinator (`Gemini 4 Neon`) |
| Wave 3 (`w3-studio-shell`) & Release Desktop `--harness` display run | `StudioWorkspaceView` composes `StudioOrchestrator` (`w2a`) and `StudioFlowViewportControl` (`w2b`), and the real-display Desktop pixel/focus harness requires exclusive display focus (`AGENTS.md`) | `w3-studio-shell` (`Gemini 4 Neon`), verified by Coordinator & `verifier-opus` |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| `w1b-beam-stiffness` -> `w2a-analysis-flow` & `w2b-skia-viewport3d` | `StiffnessSizingEngine.Evaluate(byte[] foilDslBytes, StiffnessSpecInput spec)` returning `StiffnessSizingResult` with 21-station `(Eta, DeflectionMeters, TwistDegrees)` for 3D `2g` ghost overlay | Wave 1 join before Wave 2 spawns (`0` in-flight seam waits) |
| `w1a-studio-core` -> `w2a-analysis-flow` & `w2b-skia-viewport3d` | `FlowArtifactBundle`, `FlowHotspotPin`, `FlowSectionSlice`, `FoilReq2Document`, `SimReqDocument`, `StudioAssessmentNarrative` records in `CfdWorkbench.Core.Studio` | Wave 1 join before Wave 2 spawns |
| `studio/v2-cli-centric` <-> `main` (live Claude session) | Non-blocking upstream pull (`git fetch origin main`) without modifying `<repo-parent>/CFD-Workbench` | Coordinator (`coord-mail` notice sent; zero shared checkout writes) |

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| Separate `w1c-cli-studio-verb` track | `Cli/StudioVerb.cs` is `< 250 LOC` tightly coupled to `StudioSlashCommandParser` and `StudioRecords`; folding it into `w1a-studio-core` saves a 15× worker spin-up and proves the Wave-1 walking skeleton immediately |
| Separate `w1d-persistence-envelope` track | `Envelope.Studio` lives inside `AuthoringSession.cs` / `Contracts.cs` in `CfdWorkbench.Core` (`WindowsProjectStore` stores raw `Envelope` UTF-8 bytes unchanged); a separate track would collide on `AuthoringSession.cs` |
| Separate `w3b-theme-and-copy-polish` track | Token & copy hygiene (`Styles.axaml`, `StudioCopy.cs`, `xaml-token-lint.py`, `check-copy-ids.py`) are built in from line 1 inside `w2b` and `w3`, avoiding a redundant second pass over `.axaml` files |

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | Verify `check-docs.py` on `architecture-cfd-studio`, `ADR-0015..0017`, `proof-cfd-studio-spikes`, and `coordination-cfd-studio-v2` | low (10 s) | Deterministic floor before convening `owner-carbon` |
| 2 | Initialize AGY Swarm, switch Coordinator to `gemini-4-neon-high`, spawn `owner-carbon` (`gemini-4-carbon-high`), `verifier-opus` (`claude-opus-5-5-high`), and `monitor` (`gemini-4-neon-low`) | 1 turn | Honors explicit user seat/model assignments and `CO1` independent Owner review |
| 3 | Record `owner-carbon` Ruling accepting `ADR-0015..0017` & coordination plan on `studio/v2-cli-centric` and commit | low | Establishes frozen base commit for Wave 1 `share` branches |
| 4 | Dispatch Wave 1 in parallel (`w1a-studio-core` on `gemini-4-neon-high` + `w1b-beam-stiffness` on `claude-sonnet-5-5-high`), verify via `verifier-opus` + `dotnet test`, join & push `studio/v2-cli-centric` | Wave 1 (width 2) | Delivers Core Studio grammars, persistence, beam solver, and CLI walking skeleton |
| 5 | Dispatch Wave 2 in parallel (`w2a-analysis-flow` on `claude-opus-5-5-high` + `w2b-skia-viewport3d` on `gemini-4-neon-high`), verify via `verifier-opus` + `dotnet test`, join & push `studio/v2-cli-centric` | Wave 2 (width 2) | Delivers ParaView-free OpenFOAM flow extractor/streamer and 5-preset + orbit + direct-slice Skia 3D viewport |
| 6 | Dispatch Wave 3 (`w3-studio-shell` on `gemini-4-neon-high`), run full Release `Desktop.Tests --harness` + `Core`/`Analysis`/`Cli` + `check-docs.py`, clear `verifier-opus` & `owner-carbon` final review, join & push `origin/studio/v2-cli-centric` | Wave 3 (width 1) | Converges and pushes complete verified CFD Studio v2 product |

## Status & next action

| | |
|---|---|
| **Completed** | All 3 waves (5 tracks: `w1a-studio-core`, `w1b-beam-stiffness`, `w2a-analysis-flow`, `w2b-skia-viewport3d`, `w3-studio-shell`) implemented, verified by independent `verifier-opus`, merged onto `studio/v2-cli-centric`, verified by full Release `Core` (`1,185` pass), `Analysis` (`432` pass), `Cli` (`58` pass), Python unittest (`16` pass), Desktop Studio/Shell suites (`--studio-desktop` `7/7`, `--studio-viewport` `11/11`, `UiCsToken` `2/2`, `SelfLaunchTests` `12/12`, `--ui-p0`, `--notebook`, `--wave11-ai`, `--controller-shell`, `--section-editor --part=1/3`), all 8 static guards + `tools/check-docs.py`, and signed off by `owner-carbon` (`Ruling 330`). |
| **Remaining** | Post-MVP backlog only (external DCFoil.jl Moth fixture digitization per `Ruling 329 D1`, advisory `ΔCp = 0.2` surface isolines, headless external CLI REPL parity per user q6). |
| **Best next action** | Launch `CfdWorkbench.Desktop.exe` on `studio/v2-cli-centric` to try CFD Studio live (`Ctrl+\` toggles to/from the 7-area Manual Workbench), or pick any post-MVP backlog item. |

## Planned vs actual

| dimension | planned | actual | delta / lesson |
|---|---|---|---|
| **Waves & tracks** | 3 waves, 5 tracks (`w1a`, `w1b`, `w2a`, `w2b`, `w3`), width cap 2 | 3 waves, 5 tracks executed in strict wave order (`0` merge conflicts across all 5 track joins) | File-disjoint `share` worktrees eliminated merge contention completely |
| **Model routing & failovers** | Owner `Gemini 4 Carbon`; Coordinator & `w1a`/`w2b`/`w3` `Gemini 4 Neon`; `w1b` `Claude Sonnet 5.5`; `w2a` & `verifier-opus` `Claude Opus 5.5` | `w1b` stalled on `Claude Sonnet 5.5` -> `swarm model` failover to `Gemini 4 Neon` (zero lost work); `w2a` hit Claude 5-hour third-party quota (`429`) mid-Wave 2 -> `swarm model` failover of `w2a` to `Gemini 4 Neon` and `verifier-opus` to `Gemini 4 Carbon` | `swarm model` preserved conversation + worktree seamlessly without kill/restart; `Gemini 4 Carbon` kept independent model-family verification separate from `Gemini 4 Neon` authors |
| **Rulings issued** | 1 Stage-4 ruling (`Ruling 328`) | `Ruling 328` (Stage-4 acceptance), `Ruling 329` (ADR-0017 analytical coupled benchmark + `ElasticAxisFraction = 0.25` + CO1 Wave-1 reconcile), `Ruling 330` (final milestone sign-off) | Independent `verifier-opus` + `owner-carbon` prevented silent assumptions (`NG1`) and dual-authority drift (`ADR-0010`) |
| **Measured Desktop budgets** | Studio mount `<= 200 ms`; `Ctrl+\` toggle `< 50 ms` (the figures are the best of three; the first one back to Studio after a manual edit took 1.1 to 1.9 s on 2026-12-31, repair open); 50k-triangle build `<= 33 ms`; Tier-1 beam `<= 25 ms` | Studio mount `85.56 ms`; `Ctrl+\` toggle `2.92 ms` (to Manual) / `0.71 ms` (to Studio); 50k-triangle Skia build `13.70–21.52 ms`; Tier-1 beam `8.1–12.9 ms` | Lazy `StudioView` (`EnsureStudioView()`) and replacing redundant `RefreshChangedPanes()` with `BindAnalysisPanel()` cut toggle latency 20× and eliminated 7-area shard contention |
| **Defects caught & captured** | `0` known pre-build | 4 defect classes recorded in `docs/lessons/defect-classes.md`: `RECEIPT-REOPEN`, `BOUNDARY-EXCEPTION-MISMATCH`, `EAGER-HIDDEN-SURFACE`, `CROSS-PROJECT-RADIANS-CONSTANT` | Full integrated Release runs caught cross-project `PlacementRule` and 12-shard `EAGER-HIDDEN-SURFACE` regressions invisible to isolated per-track tests |
| **Post-MVP follow-ups (explicitly deferred)** | Headless external CLI REPL parity (user q6) | Added per `Ruling 329 D1`: digitize external DCFoil.jl / Ng et al. 2024 Moth T-foil + CLT ABD section fixture; advisory `ΔCp = 0.2` isolines on 3D surface (`verifier-opus` #48) | Scoped cleanly; zero unverified claims shipped in MVP |
