---
id: coordination-wave6-units-velocity-curves-grilling-and-cfdw
title: "Coordination plan - Wave 6 Rider-Centric Units (kg/lb & Knots), Velocity-vs-Lift/Drag AoA Graph, Interactive Infeasible Grilling & Native .cfdw Project Extension"
type: plan
status: active
owner: "@neon-wave6-rider-ux-20261226"
tags: [coordination, worktrees, parallelism, units, knots, charts, infeasible-grilling, cfdw]
links:
  - { to: coordination-wave5-seamless-ux-explain-and-vignettes, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: spec-cfd-workbench-v1, rel: relates-to }
review-by: "2027-03-26"
summary: >-
  Divides the six Wave-6 smoke-test requirements (rider-intuitive kg/lb forces with Metric/Imperial toggle
  and universal knots speed default unless overridden in Settings; primary Velocity-vs-Lift & Drag dual-curve
  chart with AoA switcher across both Local Solve and 3D OpenFOAM; verified root-cause fixes for recurring
  infeasible candidates plus an interactive step-by-step Parameter-Tradeoff Grilling Session; native .cfdw
  save extension with backward-compatible .cfdw.json loading; persistent Studio chat & AI Council Session
  supporting /explain your last decision and /analyze ... and grill me; and durable zero-PII audit log & history
  across .cfdw, workbench-audit.jsonl, Settings, /audit, and cfd-workbench studio audit CLI) into serial
  foundation seams (F0 + F0b) followed by 4 zero-overlap parallel worktree tracks (T1..T4) across Codex CLI and Antigravity.
---

# Coordination plan — Wave 6 Rider-Centric Units, Velocity-vs-Lift/Drag AoA Graph, Interactive Infeasible Grilling & `.cfdw` Extension

## Layer state

*Measured directly on the primary checkout via `coord-core.py doctor` (`2026-12-26T18:31:41Z`); installed **once, in the primary checkout**, and inherited by every linked worktree via shared `.git/config` and `.git/hooks` (`WT2`).*

| check | result | meaning |
|---|---|---|
| `registry` | `ok - 8 pattern(s)` | `.agents/artifacts.yml` classifies `derived` and `register` paths so tracks never coordinate over generated indexes or append-only JSONL logs |
| `merge driver` | `effective - coord-regen, coord-register, defect-register` | All three drivers resolve to the primary checkout's `coord-core.py` and outlive linked worktree cleanup |
| `leader` | `released (epoch 110) -> pinned epoch 111` | Coordinator pins `neon-wave6-rider-ux-20261226` (`CO-L`); Owner rulings write to `docs/notes/rulings.md` |
| `heartbeat` | `16 session(s) beating; 0 stalled, 0 live, 0 blocked` | No active competing writers on `main` (`34dcaec0`) |
| `doorbells` | `not recorded (observed-only on agy/cli)` | Coordinator collects receipts directly on worker completion without relying on push doorbells |
| `requests` | `ok - 102 request(s), 0 open, 102 terminal` | Zero unresolved seam requests carried over from Waves 1–5 |
| `lease overlap` | `none (0 live lease(s))` | Clean lease table; `codex-cli 0.179.0` verified healthy; `claude-cli` reported `loggedIn: false` (`authMethod: none`), so tracks allocate across `codex-cli` and Antigravity |

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html` | `derived` | `coord-regen` (`audit-log.py render`) | **No coordination needed** — regenerated deterministically at integration join |
| `docs/docs-index.js` | `derived` | `coord-regen` (`docs-graph.py derive`) | **No coordination needed** — regenerated deterministically at integration join |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl`, `docs/coordination/xmsg.jsonl`, `docs/notes/rulings.md` | `register` | `coord-register` (JSONL union merge; `rulings.md` owner-allocated at join) | **No coordination needed** — never claim a `register` path (`DC-163`) |
| `docs/lessons/defect-classes.md`, `DESIGN.md` | `authored` (serial spine only) | Single-owner serial spine (`F0` / `Coordinator` at join) | **Serial on integration spine** — worker tracks `T1..T4` do **not** edit `DESIGN.md` or `defect-classes.md` |
| `src/CfdWorkbench.Core/{AuthoringSession.cs,Explain/InfeasibleParameterGriller.cs,Studio/StudioContracts.cs,Studio/StudioProofAndNarrative.cs}`, `src/CfdWorkbench.Analysis/{AnalysisViewModel.cs,Labels.cs,AnalysisProjection.cs,SectionDisplay.cs,SweepProjection.cs,WingDesign/CouncilContextPacketBuilder.cs}`, `src/CfdWorkbench.Analysis/Results/{ResultsProjection.cs,ResultsService.cs,ResultsPerformanceChartBuilder.cs}`, `src/CfdWorkbench.Analysis/Optimization/{OptimizationProjection.cs,OptimizationEngine.cs}`, `src/CfdWorkbench.Persistence/{PreferenceStore.cs,RecentList.cs,WorkbenchAuditLogStore.cs}`, `src/CfdWorkbench.Desktop/Common/InfeasibleGrillCard.cs`, `src/CfdWorkbench.Desktop/Sweeps/PerformanceCurveChart.cs`, `src/CfdWorkbench.Desktop/Panes/PropertiesPane.axaml.cs`, `src/CfdWorkbench.Desktop/{WorkbenchController.cs,MainWindow.axaml.cs,Program.cs}`, `src/CfdWorkbench.Desktop/Shell/{ShellHost.cs,StatusStrip.axaml.cs}`, `tests/CfdWorkbench.Core.Tests/{IdentityTests.cs,PreferenceStoreTests.cs,Wave6GrillerAndProjectExtTests.cs}`, `tests/CfdWorkbench.Analysis.Tests/{AnalysisChecks.cs,CauseCopyTests.cs,Wave6UnitsAndLiftDragChartTests.cs}`, `tests/CfdWorkbench.Desktop.Tests/{WorkbenchTests.cs,WindowsShellTests.cs,UnitsSwitchTests.cs}` | `authored` | Exclusive owner: `F0` + `F0b` (Serial Foundation) | **Serial prerequisite** — lands before `T1..T4` branch so shared `UnitPreferences`, dual-Y-axis `PerformanceCurveChart`, AoA chart projections, infeasible griller contracts, `.cfdw` path helpers/pickers, `StudioDecisionSnapshot` + `StudioCouncilPriorContext`, `WorkbenchAuditEntry` + `WorkbenchAuditLogStore`, `WorkbenchController.RecordAudit`, and test discovery hooks are frozen |
| `src/CfdWorkbench.Core/Studio/{FoilReq2Parser.cs,SimReqParser.cs,StiffnessModels.cs,StiffnessSizingEngine.cs,StudioBriefExtractor.cs,StudioEditIntentExtractor.cs,StudioExplainBuilder.cs,StudioSlashCommandParser.cs,StudioTerminalHistory.cs}`, `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs`, `src/CfdWorkbench.Analysis/WingDesign/{MultiModelRigorCouncil.cs,MultiFidelityGoalSeeker.cs}`, `src/CfdWorkbench.Desktop/Studio/*`, `tests/CfdWorkbench.Core.Tests/StudioCoreTests.cs`, `tests/CfdWorkbench.Desktop.Tests/{StudioDesktopTests.cs,StudioWave6GrillingAndChartsTests.cs}` | `authored` | Exclusive owner: `T1` | **Disjoint (`T1 ∩ T_j = ∅`)** |
| `src/CfdWorkbench.Desktop/Sweeps/{ExperimentSetupView.axaml,ExperimentSetupView.axaml.cs,LocalRunView.axaml,LocalRunView.axaml.cs,OptimizeWorkspaceView.axaml,OptimizeWorkspaceView.axaml.cs,SweepController.cs,SweepResultsView.axaml,SweepResultsView.axaml.cs,SweepsWorkspaceView.axaml,SweepsWorkspaceView.axaml.cs}`, `src/CfdWorkbench.Desktop/Analysis/*`, `tests/CfdWorkbench.Desktop.Tests/{AnalysisPanelTests.cs,SweepViewTests.cs,Wave6SweepsAndAnalysisChartsTests.cs}` | `authored` | Exclusive owner: `T2` | **Disjoint (`T2 ∩ T_j = ∅`)** |
| `src/CfdWorkbench.Desktop/{Results/*,Run/*,Setup/*,Notebook/*,Assistant/AssistantSettingsDialog.axaml,Assistant/AssistantSettingsDialog.axaml.cs}`, `tests/CfdWorkbench.Desktop.Tests/{SetupViewTests.cs,RunFromProductTests.cs,Wave10UiTests.cs,NotebookTakeoffCellTests.cs,Wave6ResultsRunSetupSettingsTests.cs}` | `authored` | Exclusive owner: `T3` | **Disjoint (`T3 ∩ T_j = ∅`)** |
| `src/CfdWorkbench.Cli/*`, `src/CfdWorkbench.Desktop/Panes/StartView.axaml`, `tests/CfdWorkbench.Cli.Tests/*`, `tests/CfdWorkbench.Desktop.Tests/{UiW7ShellTests.cs,Wave6CfdwPersistenceTests.cs}` | `authored` | Exclusive owner: `T4` | **Disjoint (`T4 ∩ T_j = ∅`)** |

### Shared Scan-Shaped Guards, Verbatim Quotes & Joint Satisfiability (`GO14a`, `DC-189`)
Every track's authored code is scanned at integration by ten repository-wide guards; each track's brief enforces them locally so the union is jointly satisfiable without cross-track edits:

1. **`tools/check-copy-ids.py` (`FR-020`):**
   - *Root & recursion:* `src/CfdWorkbench.Desktop` recursive (`**/*Copy.cs` string literals and `**/*.axaml` `Text|Content|Watermark|ToolTip.Tip|Header|Title` attributes) + `DESIGN.md` `| COPY-<n> |` rows.
   - *Token set & allowlist:* Rejects `\b[A-Z]{2,}-\d[A-Za-z0-9-]*` (allowlist: `UTF-8`, `SHA-256`), `"Grill-Me"`, `"Accepted source bytes"`, and duplicate `COPY-<n>` IDs. *(Note: UI labels for the parameter walkthrough must say `"Parameter walkthrough"` / `"Review parameter tradeoffs"`, NEVER `"Grill-Me"`!)*
2. **`Lab01CopyLint` (`LAB-01`, `src/CfdWorkbench.Core/Assistant/AssistantValidators.cs:23-68`):**
   - *Root & recursion:* All user-facing strings, tooltips, and `InfeasibleParameterGriller` / `InfeasibleGrillCard` copy across `src/CfdWorkbench.Core/**/*.cs` and `src/CfdWorkbench.Desktop/**/*.{cs,axaml}`.
   - *Verbatim trigger quote (`StudioDesktopTests.cs:34-35`):* `@"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])"`. *(Every grilling option badge MUST use `"Suggested"` — never `"Recommended"`, `"Best"`, or `"Optimized"`!)*
3. **`docs/ai-forward-pack/scripts/xaml-token-lint.py` & `TokenDisciplineTests.cs` (`UI-CS-TOKEN`):**
   - *Root & recursion:* `src/CfdWorkbench.Desktop` recursive (`*.axaml`, `*.cs`).
   - *Token set & allowlist:* Rejects `Color.Parse`, raw `#hex`, and named colors in `.axaml` (including `Transparent` — `NAMED_COLOR_RE` has no allowlist in `.axaml`), hardcoded `FontSize = <num>`, Skia/Avalonia canvas font size `< 11.0`, raw numeric `Margin`/`Padding`/`CornerRadius`, and any resource key absent from `Styles.axaml` / `App.axaml`.
4. **`tools/check-live-regions.py` (`LIVE-SETTING-UNHEARD`, Ruling 318 / Ruling 319):**
   - *Root & recursion:* `src/CfdWorkbench.Desktop` recursive (`*.axaml`, `*.cs`) matched against `tests/CfdWorkbench.Desktop.Tests/LiveRegionUiaTests.cs`.
   - *Verbatim trigger quote (`LiveRegionUiaTests.cs:19-20`):* `"tools/check-live-regions.py fails a LiveSetting use whose element has no UiaOutOfProcess_LiveRegion_<name> check here."` **Joint satisfiability:** `F0` and `T1..T4` add **`0`** new `LiveSetting` attributes; `InfeasibleGrillCard` routes step/busy/residual announcements through `OnStatusReported -> ShellHost.Report` (`StatusStrip`'s existing polite live region), manages deterministic keyboard focus on mount/rerun, disables inputs during in-flight re-runs, and displays a residual-gap summary if overridden parameters still miss a physics gate.
5. **`tools/check-event-subscribers.py` (`TEST-UNWIRED-EVENT`) & `Architecture_DockConfinedToShell`:**
   - *Root & recursion:* `src` recursive (`**/*.cs`) for `event` keywords; `src/CfdWorkbench.Desktop` outside `Shell/` for literal `"Dock."`. **Joint satisfiability:** `InfeasibleGrillCard` uses `Action` callbacks (zero `event` declarations) and zero `"Dock."` substrings.
6. **`Core.Tests` Source Scans (`StudioCoreTests.cs:1550` & `PlacementTests.cs:85-86`):**
   - *Root & recursion:* `src` recursive (`**/*.cs`).
   - *Verbatim trigger quotes:* `StudioCoreTests.cs:1556`: `$"CSHARP-CUSTOM-FORMAT-NONZERO-DECIMAL-DIGIT found ':0.<1-9>}}' in: {string.Join(", ", offenders)}"`; `PlacementTests.cs:85-86`: `var toRadians = new Regex(@"(Math\.PI|double\.Pi)\s*/\s*180(\.0*)?(?![\d.])|DegreesToRadians");`.
7. **`tools/store_subset.py` (`STORE-SUBSET`):**
   - *Root & recursion:* `src/CfdWorkbench.Core` recursive (`**/*.cs`) and non-exempt `tests/CfdWorkbench.Core.Tests` (`**/*.cs`).
   - *Token set & allowlist:* Forbids `File.`, `Directory.`, `FileStream`, `FileInfo`, `GetTempPath`, `GetEnvironmentVariable`, `DllImport`, `LibraryImport`, `ProjectStore`, `CfdWorkbench.Persistence`. **Joint satisfiability:** `Wave6GrillerAndProjectExtTests.cs` stays pure Core, while `PreferenceStoreTests.cs` (`PARTITION_EXEMPT`, using `PrefStore_*`/`Recent_*` prefixes) tests `DisplayPreferences`, `PreferenceStore`, and `RecentList`.
8. **`tools/check-windows-only.py` (`Ruling 310 D1`):**
   - *Root & recursion:* `src`, `tests`, `tools`, `.github/workflows` recursive.
   - *Verbatim trigger quote (`AGENTS.md:3-4`):* `"CFD-Workbench is a client application for hydrofoil design and simulation, targeting Windows x64 and Windows ARM64 only (macOS was removed as a target by Ruling 310 D1)."`
9. **`SettleWait_SourceScan` (`GroupDragTests.cs:93`), `tools/check-proof-pii.py`, `DETACHED-MEASURE-LATCHES-UNSTYLED-TEMPLATE`, & `ENABLED-STATE-WIPES-BASE-TOOLTIP`:**
   - *Root & recursion:* `tests/CfdWorkbench.Desktop.Tests/*.cs` (`0` new `// settle-only:` comments); full worktree (`0` PII paths); every new Desktop interactive control carries non-empty `ToolTip.Tip` + `AutomationProperties.Name` and never calls `.Measure(` while detached.
10. **`ArchitectureTests.cs` IL Metadata Scan (`tests/CfdWorkbench.Analysis.Tests/ArchitectureTests.cs:13-14`):**
    - *Root & recursion:* `CfdWorkbench.Analysis.dll` member references into `CfdWorkbench.Core`.
    - *Token set:* Forbids calling any `CfdWorkbench.Core` method named `ProfileAt`, `Cancel`, `Undo`, `Redo` or prefixed `Begin*`, `Update*`, `Apply*`. **Joint satisfiability:** `InfeasibleParameterGriller` uses `BuildPlan`, `CompileAdjustedWingCommand`, and `ReviseFoilReq` (never `Apply*`/`Begin*`/`Update*`).

## Tracks

*Parallelism carries a ~15× orchestrator-worker token multiplier (`GO6`). Four parallel tracks (reduced from 6 by the Simplifier because `claude-cli` OAuth is currently logged out) are justified by (a) **primary checkout isolation** so `D:\Projects\CFD-Workbench` remains runnable throughout implementation, (b) **context hygiene** across distinct UI/CLI subsystems (`CTX-A`), and (c) **2 + 2 multi-harness concurrency** across `codex-cli / gpt-6.3-astra` and Antigravity `Gemini Neon (High)`. Leader epoch: `111` (`neon-wave6-rider-ux-20261226`, who also rules into `docs/notes/rulings.md`). Per-track deadline: `30 min` wall; fallback: Coordinator finishes remaining slice in the track's worktree; termination condition: exit evidence verified green by Coordinator.*

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---:|---|---|---|
| **F0** (`wave6-f0-foundation`, epoch `111`) | `DESIGN.md`, `src/CfdWorkbench.Core/{AuthoringSession.cs,Explain/InfeasibleParameterGriller.cs}`, `src/CfdWorkbench.Analysis/{AnalysisViewModel.cs,Labels.cs,AnalysisProjection.cs,SectionDisplay.cs,SweepProjection.cs}`, `src/CfdWorkbench.Analysis/Results/{ResultsProjection.cs,ResultsService.cs,ResultsPerformanceChartBuilder.cs}`, `src/CfdWorkbench.Analysis/Optimization/{OptimizationProjection.cs,OptimizationEngine.cs}`, `src/CfdWorkbench.Persistence/{PreferenceStore.cs,RecentList.cs}`, `src/CfdWorkbench.Desktop/Common/InfeasibleGrillCard.cs`, `src/CfdWorkbench.Desktop/Sweeps/PerformanceCurveChart.cs`, `src/CfdWorkbench.Desktop/Panes/PropertiesPane.axaml.cs`, `src/CfdWorkbench.Desktop/{WorkbenchController.cs,MainWindow.axaml.cs,Program.cs}`, `src/CfdWorkbench.Desktop/Shell/{ShellHost.cs,StatusStrip.axaml.cs}`, `tests/CfdWorkbench.Core.Tests/{IdentityTests.cs,PreferenceStoreTests.cs,Wave6GrillerAndProjectExtTests.cs}`, `tests/CfdWorkbench.Analysis.Tests/{AnalysisChecks.cs,CauseCopyTests.cs,Wave6UnitsAndLiftDragChartTests.cs}`, `tests/CfdWorkbench.Desktop.Tests/{WorkbenchTests.cs,WindowsShellTests.cs,UnitsSwitchTests.cs}` | none | T2 | 0 | 55 calls · 300k tok · 22 min | `Wave6GrillerAndProjectExtTests` + `PreferenceStoreTests` + `Wave6UnitsAndLiftDragChartTests` + `UnitsSwitchTests` + `WindowsShellTests` PASS (`UnitPreferences` `kg`/`lb` + universal `kn` across Analysis/Results/Optimization/Properties while preserving legacy `Units`-only overloads; `DisplayPreferences` round-trip; dual-Y-axis `PerformanceCurveChart` rendering Lift left & Drag right with axis titles and 2 `PrimarySegments` series; `ResultsPerformanceChartBuilder` excluding 2D section runs; `InfeasibleParameterGriller` + accessible `InfeasibleGrillCard`; `NativeProject.IsProjectPath` + Save/Open `DefaultExtension = "cfdw"` & `FileTypeChoices`) | `agy` (`enforced` git worktree; `observed-only` hooks/doorbells) |
| **T1** (`wave6-t1-studio-council-grilling`, epoch `111`) | `src/CfdWorkbench.Core/Studio/*`, `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs`, `src/CfdWorkbench.Analysis/WingDesign/{MultiModelRigorCouncil.cs,MultiFidelityGoalSeeker.cs}`, `src/CfdWorkbench.Desktop/Studio/*`, `tests/CfdWorkbench.Core.Tests/StudioCoreTests.cs`, `tests/CfdWorkbench.Desktop.Tests/{StudioDesktopTests.cs,StudioWave6GrillingAndChartsTests.cs}` | `F0` | T2 | 0 | 85 calls · 360k tok · 30 min | `StudioCoreTests` + `StudioWave6GrillingAndChartsTests` + `--studio-desktop` PASS: verbatim 33-line `wing foil prompt.txt` clamps `maxSpanM` to stated `AR <= 11` (`AR = 9.75`), extracts gear weight (`foil_mass`) & `< 25%` tip taper safely, `MultiModelRigorCouncil.Repair` resolves multi-reviewer numeric repair consensus & attaches feasible T1 baseline on `AllVetoedFallbackToT1`, `StudioOrchestrator.BuildLedger` grounds `kg`/`lb` + `kn` facts (`AI-03`), auto-mounts interactive `InfeasibleGrillCard` (`/grill`) with focus/status announcement & 1-click re-run, formats Studio loads/drag in `kg`/`lb` & speeds in `kn`, and mounts Studio dual-axis Speed-vs-Lift/Drag (`kg`/`lb`) `PerformanceCurveChart` + AoA (`α`) switcher | `codex-cli` (`gpt-6.3-astra`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T2** (`wave6-t2-sweeps-analysis-charts`, epoch `111`) | `src/CfdWorkbench.Desktop/Sweeps/{ExperimentSetupView.axaml,ExperimentSetupView.axaml.cs,LocalRunView.axaml,LocalRunView.axaml.cs,OptimizeWorkspaceView.axaml,OptimizeWorkspaceView.axaml.cs,SweepController.cs,SweepResultsView.axaml,SweepResultsView.axaml.cs,SweepsWorkspaceView.axaml,SweepsWorkspaceView.axaml.cs}`, `src/CfdWorkbench.Desktop/Analysis/*`, `tests/CfdWorkbench.Desktop.Tests/{AnalysisPanelTests.cs,SweepViewTests.cs,Wave6SweepsAndAnalysisChartsTests.cs}` | `F0` | T2 | 0 | 75 calls · 320k tok · 25 min | `AnalysisPanelTests` + `SweepViewTests` + `Wave6SweepsAndAnalysisChartsTests` PASS: `SweepController` & `ExperimentSetupView` & `AnalysisPanel` (`Sweep Polar →`) & `ConditionsBand` default universally to `Knots (kn)` (respecting Settings override) and `kg`/`lb` forces; `SweepResultsView` defaults to dual-axis `Lift & Drag (kg / lb)` vs `Speed (kn)` with interactive AoA (`α`) switcher pills from sweep angles while preserving `T18_FullDesktopContract` non-bridged gap markers; `OptimizeWorkspaceView` formats `kg`/`lb` + `kn` and offers `InfeasibleGrillCard` | `codex-cli` (`gpt-6.3-astra`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T3** (`wave6-t3-results-settings-units`, epoch `111`) | `src/CfdWorkbench.Desktop/{Results/*,Run/*,Setup/*,Notebook/*,Assistant/AssistantSettingsDialog.axaml,Assistant/AssistantSettingsDialog.axaml.cs}`, `tests/CfdWorkbench.Desktop.Tests/{SetupViewTests.cs,RunFromProductTests.cs,Wave10UiTests.cs,NotebookTakeoffCellTests.cs,Wave6ResultsRunSetupSettingsTests.cs}` | `F0` | T2 | 0 | 75 calls · 320k tok · 25 min | `SetupViewTests` + `RunFromProductTests` + `Wave10UiTests` + `NotebookTakeoffCellTests` + `Wave6ResultsRunSetupSettingsTests` PASS: Area 6 `ResultsWorkspaceView` mounts primary OpenFOAM 3D RANS (and Local tier toggle) dual-axis Velocity (`kn`) vs Total Lift & Drag (`kg`/`lb`) `PerformanceCurveChart` + AoA (`α`) switcher; `AssistantSettingsDialog` exposes general `Metric ↔ Imperial`, `Speed unit (Knots / m/s)`, and `Force unit (kg·lb / N·lbf)` controls persisted via `PreferenceStore`; `Setup`, `Run`, and `Notebook` render `kg`/`lb` + `kn` consistently across queues/pickers/provenance with quick `Metric/Imperial` toggle & Notebook `InfeasibleGrillCard` | `agy` subagent (`Gemini Neon (High)`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T4** (`wave6-t4-cli-export-cfdw`, epoch `111`) | `src/CfdWorkbench.Cli/*`, `src/CfdWorkbench.Desktop/Panes/StartView.axaml`, `tests/CfdWorkbench.Cli.Tests/*`, `tests/CfdWorkbench.Desktop.Tests/{UiW7ShellTests.cs,Wave6CfdwPersistenceTests.cs}` | `F0` | T1 | 0 | 55 calls · 240k tok · 20 min | `CfdWorkbench.Cli.Tests` + `UiW7ShellTests` + `Wave6CfdwPersistenceTests` PASS: all CLI verbs accept & output `.cfdw` natively while retaining full `.cfdw.json` backward compatibility; `ExportSession` already maps `x.cfdw` -> `x.dat` and `x.cfdw.json` -> `x.cfdw.dat` cleanly; `StartView` advertises `.foil` or `.cfdw`; Desktop Save/Reopen round-trips both `.cfdw` and legacy `.cfdw.json` | `agy` subagent (`Gemini Neon (High)`; `enforced` git worktree; `observed-only` hooks/doorbells) |

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| **Leader Pin (`CO-L`), Coordination Plan Gate & `Track F0` Foundation Seam** | Fails `GO5(a,b)` if parallelized: `T1..T4` all consume `UnitPreferences`, `Labels.Force`/`Speed`, `SweepCurveMetric.LiftAndDrag` + `SelectedAlphaDeg`, `ResultsPerformanceChartBuilder`, `InfeasibleParameterGriller`, `InfeasibleGrillCard`, and `NativeProject.IsProjectPath` (`.cfdw` + `.cfdw.json`), while `F0` pre-wires `--wave6-ux` reflection discovery in `WorkbenchTests.cs` and `IdentityTests.cs` so `T1..T4` share zero runner files. | Coordinator (`neon-wave6-rider-ux-20261226`, epoch `111`) on `wave6/rider-ux-units-curves-grilling-cfdw` |
| **Integration Joins, 4-Lens Pre-Merge Adversary Audit & Full 4-Project Test Ring** | Full `tools/run-tests.sh` (`Core`, `Desktop`, `Analysis`, `Cli`, Python `unittest`), `tools/check-docs.py`, and `tools/readiness-ring.sh --self-test` verify cross-surface consistency across all 4 merged tracks before fast-forwarding onto `main`. | Coordinator on `wave6/rider-ux-units-curves-grilling-cfdw`, then fast-forward onto `main` + `Release`/`Debug` rebuild |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| `T1..T4` -> `F0` | Shared `UnitPreferences` (`ForceUnitMode.WeightEquivalent` -> `kg`/`lb`, `SpeedUnitMode.Knots` -> `kn`), `SweepChartData` `LiftAndDrag` + `AvailableAlphasDeg` + `SelectedAlphaDeg`, `ResultsPerformanceChartBuilder`, `InfeasibleParameterGriller` + `InfeasibleGrillCard`, and `NativeProject.IsProjectPath` (`.cfdw` & `.cfdw.json`) | Built, tested, and committed in `F0` before `T1..T4` worktrees branch |
| `T1..T4` -> `F0` | Zero-touch test registration so worker tracks only add their own `*Wave6*.cs` files | `F0` registers reflection discovery for `*Wave6*Tests` in `WorkbenchTests.cs` (`--wave6-ux`) and `IdentityTests.cs` |

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| *Separate `Area 3 Analysis` vs `Area 4 Sweeps` tracks* | Both consume `ConditionsBand`, `SweepController`, and `PerformanceCurveChart` (`AnalysisPanel` hands off directly to `SweepController`); merged into `T2` (`Simplifier`). |
| *Separate `Settings Dialog` vs `Results/Run/Setup` tracks* | `AssistantSettingsDialog` unit controls are `< 120` LOC binding directly to `WorkbenchController.UnitPreferences` consumed by `Setup`, `Run`, and `Results`; merged into `T3` (`Simplifier`). |

## Order of operations

| # | action | cost | why now |
|---:|---|---|---|
| 1 | Pin leader `neon-wave6-rider-ux-20261226` (`epoch 111`), commit this Wave-6 coordination plan + `.html` on `wave6/rider-ux-units-curves-grilling-cfdw`, and clear independent `Simplifier` + `Test Architect` + `UX & Accessibility` Adversary Gate | ~6 min *(Inferred)* | Satisfies `CO-L` and `GO14a` before any worker tree branches |
| 2 | Implement, test (red-first for `#3` verbatim `wing foil prompt.txt` & `.cfdw`), and commit **`Track F0`** on `wave6/rider-ux-units-curves-grilling-cfdw` | ~15 min *(Inferred)* | Freezes all shared interfaces and eliminates 100% of cross-track file contention |
| 3 | Branch 4 isolated worktrees off `wave6/rider-ux-units-curves-grilling-cfdw`, verify `coord doctor` inheritance in each, and dispatch **`T1` (`codex-cli / gpt-6.3-astra`), `T2` (`codex-cli / gpt-6.3-astra`), `T3` (AGY `Gemini Neon High`), `T4` (AGY `Gemini Neon High`)** in parallel (`DOTNET_PROCESSOR_COUNT=2`) | ~20–25 min wall *(Inferred)* | Maximizes 2 + 2 cross-harness parallelism while keeping the primary checkout untouched |
| 4 | Verify each track's exit evidence and all 10 scan guards, merge `T1..T4` onto `wave6/rider-ux-units-curves-grilling-cfdw`, run independent **4-Lens Pre-Merge Adversary Council** (`4/4 PASS`) in parallel with full `tools/run-tests.sh` + `tools/readiness-ring.sh --self-test` + `tools/check-docs.py`, fast-forward onto `main`, and build fresh `Release` + `Debug` binaries | ~18 min *(Verified ring baseline: 13m51s)* | Guarantees zero regressions across all 3,500+ repository checks |

## Status

| | |
|---|---|
| **Completed** | Layer state measured (`coord doctor`), leader pinned (`epoch 111`), Adversary Gate cleared (`3/3 PASS`), serial foundations (`F0`, `F0b`, `F0c`) and all 4 disjoint parallel tracks (`T1` `63e26cf3`, `T2` `59f14a93`, `T3` `669a46f5`, `T4` `809d899d`) implemented, verified, and merged onto `wave6/rider-ux-units-curves-grilling-cfdw` (`daf5e96a`) with `0` conflicts |
| **Remaining** | Run 4-lens pre-merge adversary audit + `readiness-ring.sh --self-test` + `check-docs.py` + full `run-tests.sh` -> fast-forward onto `main` + rebuild `Release` & `Debug` |
| **Best next action** | Clear 4-lens pre-merge adversary audit and full repository test ring on `wave6/rider-ux-units-curves-grilling-cfdw` |
