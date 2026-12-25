---
id: coordination-wave5-seamless-ux-explain-and-vignettes
title: "Coordination plan - Wave 5 Seamless Workflow, 100% Tooltips, Ubiquitous Explain, Infeasible Recovery & Automated Teaser Vignettes"
type: plan
status: implemented
owner: "@neon-wave5-ux-vignettes-20261225"
tags: [coordination, worktrees, parallelism, ux, explain, tooltips, vignettes, infeasible-recovery]
links:
  - { to: ui-review-seamless-workflow-explain, rel: implements }
  - { to: mockup-seamless-workflow-explain, rel: relates-to }
  - { to: proposal-automated-teaser-vignette-recorder, rel: implements }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: spec-cfd-workbench-v1, rel: relates-to }
review-by: "2027-03-25"
summary: >-
  Divides the Wave-5 /ui-design elevation punchlist (bi-directional Studio-CAD-Simulation handoffs,
  100% shortcut-bearing tooltip coverage across 473+ controls, ubiquitous offline ExplainFlyoutButton,
  3-way Revision-vs-Prompt-Goal Scorecard, council infeasible auto-recovery, and universal AI terminal
  Best Next Actions) plus the off-screen 1080p@30fps narrated teaser-video vignette director into 1 serial
  foundation seam (F0) followed by 6 zero-overlap parallel worktree tracks (T1..T6) across Antigravity,
  Claude Code CLI, and Codex CLI while preserving the live primary checkout undisturbed during smoke testing.
---

# Coordination plan — Wave 5 Seamless Workflow, Discoverability, Ubiquitous Explain, Infeasible Recovery & Automated Vignettes

## Layer state

*Measured directly on the primary checkout via `coord-core.py` and `pack-doctor.py --json` (`22 PASS, 2 WARN, 0 FAIL`); installed **once, in the primary checkout**, and inherited by every linked worktree via shared `.git/config` and `.git/hooks` (`WT2`).*

| check | result | meaning |
|---|---|---|
| `registry` | `ok - 8 pattern(s)` | `.agents/artifacts.yml` classifies `derived` and `register` paths so tracks never coordinate over generated indexes or append-only JSONL logs |
| `merge driver` | `effective - coord-regen, coord-register` | Both drivers resolve to the primary checkout's `coord-core.py` (`verdict: ok`, outlives linked worktree cleanup) |
| `regeneration` | `0 artifact(s) OWED` | All derived views (`audit-data.js`, `audit/index.html`, `docs-index.js`) are clean at plan start |
| `leader` | `released (epoch 107) -> pinned epoch 108` | Coordinator pins `neon-wave5-ux-vignettes-20261225` (`CO-L`); Owner rulings write to `docs/notes/rulings.md` |
| `doorbells` | `not recorded (observed-only on agy/cli)` | `pack-doctor.py` reports `not recorded`; Coordinator collects receipts directly on worker completion without relying on push doorbells |
| `requests` | `ok - 102 request(s), 0 open, 102 terminal` | Zero unresolved seam requests carried over from Waves 1–4 |
| `lease overlap` | `none (0 live lease(s))` | Clean lease table; active user smoke-test process (`CfdWorkbench.Desktop.exe`) runs from primary `bin/Release`, so all builds stay strictly in linked worktrees |

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html` | `derived` | `coord-regen` (`audit-log.py render`) | **No coordination needed** — regenerated deterministically at integration join |
| `docs/docs-index.js` | `derived` | `coord-regen` (`docs-graph.py derive`) | **No coordination needed** — regenerated deterministically at integration join |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl`, `docs/coordination/xmsg.jsonl`, `docs/notes/rulings.md` | `register` | `coord-register` (JSONL union merge; `rulings.md` owner-allocated at join) | **No coordination needed** — never claim a `register` path (`DC-163`) |
| `docs/lessons/defect-classes.md`, `DESIGN.md` | `authored` (serial spine only) | Single-owner serial spine (`Coordinator` at join) | **Serial on integration spine** — worker tracks `T1..T6` do **not** edit `DESIGN.md` or `defect-classes.md` |
| `src/CfdWorkbench.Core/Explain/*`, `src/CfdWorkbench.Desktop/Common/{ExplainFlyoutButton.cs,AiNextActionsBar.cs}`, `src/CfdWorkbench.Desktop/ActivityRail.axaml(.cs)`, `src/CfdWorkbench.Desktop/Shell/{ShellHost.cs,StatusStrip.axaml(.cs)}`, `src/CfdWorkbench.Desktop/MainWindow.axaml.cs`, `tests/CfdWorkbench.Core.Tests/{IdentityTests.cs,ExplainAndScorecardTests.cs}`, `tests/CfdWorkbench.Desktop.Tests/{WorkbenchTests.cs,ShellWave5FoundationTests.cs}` | `authored` | Exclusive owner: `F0` (Serial Foundation) | **Serial prerequisite** — lands before `T1..T6` branch so shared contracts and test discovery hooks are frozen |
| `src/CfdWorkbench.Core/Studio/*`, `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs`, `src/CfdWorkbench.Desktop/Studio/*`, `tests/CfdWorkbench.Core.Tests/StudioCoreTests.cs`, `tests/CfdWorkbench.Desktop.Tests/{StudioDesktopTests.cs,StudioWave5SeamlessUxTests.cs}` | `authored` | Exclusive owner: `T1` | **Disjoint (`T1 ∩ T_j = ∅`)** |
| `src/CfdWorkbench.Desktop/{ModelArea.axaml,ModelArea.axaml.cs,PlanCanvas.cs,View3d.cs,SectionEditorView.axaml,SectionEditorView.axaml.cs,CombPlate.axaml,CombPlate.axaml.cs,RebuildPopover.axaml,RebuildPopover.axaml.cs,PointContextMenu.cs,PropertiesView.cs,Panes/*}`, `tests/CfdWorkbench.Desktop.Tests/CadWave5DiscoverabilityTests.cs` | `authored` | Exclusive owner: `T2` | **Disjoint (`T2 ∩ T_j = ∅`)** |
| `src/CfdWorkbench.Desktop/Setup/*`, `src/CfdWorkbench.Desktop/Notebook/*`, `tests/CfdWorkbench.Desktop.Tests/SetupNotebookWave5ExplainTests.cs` | `authored` | Exclusive owner: `T3` | **Disjoint (`T3 ∩ T_j = ∅`)** |
| `src/CfdWorkbench.Desktop/Analysis/*`, `src/CfdWorkbench.Desktop/Sweeps/*`, `tests/CfdWorkbench.Desktop.Tests/AnalysisSweepsWave5ExplainTests.cs` | `authored` | Exclusive owner: `T4` | **Disjoint (`T4 ∩ T_j = ∅`)** |
| `src/CfdWorkbench.Desktop/{Run/*,Results/*,SolverSetup/*,Assistant/*,ExportDialog.axaml,ExportDialog.axaml.cs,CatalogDialog.axaml,CatalogDialog.axaml.cs,SaveSectionDialog.axaml,SaveSectionDialog.axaml.cs}`, `tests/CfdWorkbench.Desktop.Tests/RunResultsDialogsWave5ExplainTests.cs` | `authored` | Exclusive owner: `T5` | **Disjoint (`T5 ∩ T_j = ∅`)** |
| `tests/CfdWorkbench.Desktop.Tests/Vignettes/*`, `tests/CfdWorkbench.Desktop.Tests/VignetteDirectorTests.cs` | `authored` | Exclusive owner: `T6` | **Disjoint (`T6 ∩ T_j = ∅`)** — zero `.csproj`/`packages.lock.json` edits; binary `.mp4`/`.wav` outputs stay outside git |

### Shared Scan-Shaped Guards, Verbatim Quotes & Joint Satisfiability (`GO14a`, `DC-189`)
Every track's authored code is scanned at integration by nine repository-wide guards; each track's brief enforces them locally so the union is jointly satisfiable without cross-track edits:

1. **`tools/check-copy-ids.py` (`FR-020`):**
   - *Root & recursion:* `src/CfdWorkbench.Desktop` recursive (`**/*Copy.cs` string literals and `**/*.axaml` `Text|Content|Watermark|ToolTip.Tip|Header|Title` attributes) + `DESIGN.md` `| COPY-<n> |` rows.
   - *Token set & allowlist:* Rejects `\b[A-Z]{2,}-\d[A-Za-z0-9-]*` (allowlist: `UTF-8`, `SHA-256`), `"Grill-Me"`, `"Accepted source bytes"`, and duplicate `COPY-<n>` IDs.
2. **`Lab01CopyLint` (`LAB-01`, `src/CfdWorkbench.Core/Assistant/AssistantValidators.cs:23-68`):**
   - *Root & recursion:* All user-facing strings, tooltips, and `EngineeringExplainCatalog` entries across `src/CfdWorkbench.Core/Explain/**/*.cs`, `src/CfdWorkbench.Core/Studio/**/*.cs`, and `src/CfdWorkbench.Desktop/**/*.{cs,axaml}`.
   - *Verbatim trigger quote (`StudioDesktopTests.cs:34-35`):* `@"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])"` plus `AssistantValidators.cs:49-65` (`"validated"` allowed only with `"validated at the U_V level"` or `"ITTC"` + `"U_V"`; `"converged"` allowed only with `"residuals"` + `"outputs complete"` + `"grid uncertainty"`).
3. **`docs/ai-forward-pack/scripts/xaml-token-lint.py` & `TokenDisciplineTests.cs` (`UI-CS-TOKEN`):**
   - *Root & recursion:* `src/CfdWorkbench.Desktop` recursive (`*.axaml`, `*.cs`).
   - *Token set & allowlist:* Rejects `Color.Parse`, raw `#hex` / named brushes (allowlist: `Transparent`), hardcoded `FontSize = <num>`, Skia/Avalonia canvas font size `< 11.0`, raw numeric `Margin`/`Padding`/`CornerRadius`, and any resource key absent from `Styles.axaml` / `App.axaml`.
4. **`tools/check-live-regions.py` (`LIVE-SETTING-UNHEARD`, Ruling 318 / Ruling 319):**
   - *Root & recursion:* `src/CfdWorkbench.Desktop` recursive (`*.axaml`, `*.cs`) matched against `tests/CfdWorkbench.Desktop.Tests/LiveRegionUiaTests.cs`.
   - *Verbatim trigger quote (`LiveRegionUiaTests.cs:19-20`):* `"tools/check-live-regions.py fails a LiveSetting use whose element has no UiaOutOfProcess_LiveRegion_<name> check here."` **Joint satisfiability:** `F0` and `T1..T6` add **`0`** new `LiveSetting` attributes.
5. **`tools/check-event-subscribers.py` (`TEST-UNWIRED-EVENT`):**
   - *Root & recursion:* `src` recursive (`**/*.cs`).
   - *Token set & allowlist:* Every `event` declaration (and string literal matching `event <words> <ident> {`) outside the 4 allowlisted shell events must have a `+=` subscriber inside `src/`. **Joint satisfiability:** `ExplainFlyoutButton` and `AiNextActionsBar` use `Action` delegates, zero `event` keywords.
6. **`Core.Tests` Source Scans (`StudioCoreTests.cs:1550` & `PlacementTests.cs:85-86`):**
   - *Root & recursion:* `src` recursive (`**/*.cs`).
   - *Verbatim trigger quotes:* `StudioCoreTests.cs:1556`: `$"CSHARP-CUSTOM-FORMAT-NONZERO-DECIMAL-DIGIT found ':0.<1-9>}}' in: {string.Join(", ", offenders)}"`; `PlacementTests.cs:85-86`: `var toRadians = new Regex(@"(Math\.PI|double\.Pi)\s*/\s*180(\.0*)?(?![\d.])|DegreesToRadians"); var toDegrees = new Regex(@"(?<![\d.])180(\.0*)?\s*/\s*(Math\.PI|double\.Pi)|RadiansToDegrees");` (allowlist: `CfdWorkbench.Core/Placement.cs` and the 4 frozen `180 / Math.PI` rows).
7. **`tools/store_subset.py` (`STORE-SUBSET`):**
   - *Root & recursion:* `src/CfdWorkbench.Core` recursive (`**/*.cs`) and non-exempt `tests/CfdWorkbench.Core.Tests` (`**/*.cs`).
   - *Token set & allowlist:* Forbids `File.`, `Directory.`, `FileStream`, `FileInfo`, `GetTempPath`, `GetEnvironmentVariable`, `DllImport`, `LibraryImport`, `ProjectStore`, `CfdWorkbench.Persistence` (pure zero-I/O Core).
8. **`tools/check-windows-only.py` (`Ruling 310 D1`):**
   - *Root & recursion:* `src`, `tests`, `tools`, `.github/workflows` recursive.
   - *Verbatim trigger quote (`AGENTS.md:3-4`):* `"CFD-Workbench is a client application for hydrofoil design and simulation, targeting Windows x64 and Windows ARM64 only (macOS was removed as a target by Ruling 310 D1)."` Rejects `IsMacOS`, `OSPlatform.OSX`, `osx-`, `macos`, `darwin`, `\bMac\b`, `\bCmd\b`, `⌘` outside `tools/windows-only-allowlist.txt` — every tooltip shortcut MUST use Windows `Ctrl` / `Alt` / `Shift` notation only.
9. **`SettleWait_SourceScan` (`GroupDragTests.cs:93`), `tools/check-proof-pii.py`, & `ArchitectureTests.cs:13`:**
   - *Root & recursion:* `tests/CfdWorkbench.Desktop.Tests/*.cs` (pins `ReviewedSettleOnlyNotes == 188`, so `F0` and `T1..T6` add **`0`** `// settle-only:` comments); full worktree recursive for `PROOF-PII` (`0` usernames/hostnames/local drive paths in committed files); `src/CfdWorkbench.Analysis` recursive (`0` references to `Core` `Begin*`/`Update*`/`Apply*`/`Cancel`/`Undo`/`Redo`/`ProfileAt`).

## Tracks

*Parallelism carries a ~15× orchestrator-worker token multiplier (`GO6`). Six parallel tracks are justified by (a) **live-process isolation** from the user's active `CfdWorkbench.Desktop.exe` smoke test, (b) **context hygiene** across 473+ controls in 11 large Avalonia workspaces (`CTX-A`), and (c) **subscription quota distribution** across Antigravity, Claude Code CLI, and Codex CLI. Leader epoch: `108` (`neon-wave5-ux-vignettes-20261225`, who also rules on decision requests into `docs/notes/rulings.md`). Per-track deadline: `35 min` wall; fallback: Coordinator finishes remaining file slice in the track's worktree; termination condition: exit evidence verified green by Coordinator.*

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---:|---|---|---|
| **F0** (`wave5-f0-foundation`, epoch `108`) | `src/CfdWorkbench.Core/Explain/{EngineeringExplainCatalog.cs,RevisionGoalScorecard.cs}`, `src/CfdWorkbench.Desktop/Common/{ExplainFlyoutButton.cs,AiNextActionsBar.cs}`, `src/CfdWorkbench.Desktop/ActivityRail.axaml(.cs)`, `src/CfdWorkbench.Desktop/Shell/{ShellHost.cs,StatusStrip.axaml(.cs)}`, `src/CfdWorkbench.Desktop/MainWindow.axaml.cs`, `tests/CfdWorkbench.Core.Tests/{IdentityTests.cs,ExplainAndScorecardTests.cs}`, `tests/CfdWorkbench.Desktop.Tests/{WorkbenchTests.cs,ShellWave5FoundationTests.cs}` | none | T2 | 0 | 45 calls · 260k tok · 20 min | `ExplainAndScorecardTests` + `ShellWave5FoundationTests` + `StatusStripTests` PASS (~60 topics `IsCopyClean` + 3-rev goal scorecard + `AiNextActionsBar` + `RailStudioButton` + `StatusStrip` tooltips) + `store_subset.py`, `xaml-token-lint.py`, `check-copy-ids.py` clean | `agy` (`enforced` git worktree; `observed-only` hooks/doorbells) |
| **T1** (`wave5-t1-studio`, epoch `108`) | `src/CfdWorkbench.Core/Studio/*`, `src/CfdWorkbench.Analysis/WingDesign/MultiModelRigorCouncil.cs`, `src/CfdWorkbench.Desktop/Studio/*`, `tests/CfdWorkbench.Core.Tests/StudioCoreTests.cs`, `tests/CfdWorkbench.Desktop.Tests/{StudioDesktopTests.cs,StudioWave5SeamlessUxTests.cs}` | `F0` | T2 | 0 | 90 calls · 380k tok · 35 min | `StudioCoreTests` + `StudioWave5SeamlessUxTests` + `--studio-desktop` subset PASS: physical trim-speed bracketing for Maui `8..25 kn` brief, `MultiModelRigorCouncil` `RefusalReason` propagation + Stage-2 feasibility recovery + Closest-Feasible disclosed fallback, universal `AiNextActionsBar` at every Studio AI endpoint, `/wing` `activeFoilReq` sync, 3-rev Goal Scorecard UI pickers, `Edit 2D Section at η →` & `Fine-tune in CAD →` handoffs, `/edit dihedral moustache` (reusing `StudioSlashCommand.Edit` properties or updating both AST reflection tables), `WingCandidatePane` `FR-020` fix, `ExplainFlyoutButton` mounted, 100% Studio tooltips | `claude-cli` (`claude-opus-5-5`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T2** (`wave5-t2-cad-section`, epoch `108`) | `src/CfdWorkbench.Desktop/{ModelArea.axaml,ModelArea.axaml.cs,PlanCanvas.cs,View3d.cs,SectionEditorView.axaml,SectionEditorView.axaml.cs,CombPlate.axaml,CombPlate.axaml.cs,RebuildPopover.axaml,RebuildPopover.axaml.cs,PointContextMenu.cs,PropertiesView.cs,Panes/*}`, `tests/CfdWorkbench.Desktop.Tests/CadWave5DiscoverabilityTests.cs` | `F0` | T2 | 0 | 80 calls · 350k tok · 30 min | `CadWave5DiscoverabilityTests` PASS: `ModelArea.Navbar` `⇄ Studio` & `Quick Analysis` handoffs, `SectionEditorView` `Evaluate Section →`, `RefreshNavbar`/`CombPlate` enabled tooltip preservation, channel & 2D-section `ExplainFlyoutButton`s, 100% CAD/Pane/`View3d`/`PlanCanvas`/`PointContextMenu` tooltips | `codex-cli` (`gpt-6.3-astra`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T3** (`wave5-t3-setup-notebook`, epoch `108`) | `src/CfdWorkbench.Desktop/Setup/*`, `src/CfdWorkbench.Desktop/Notebook/*`, `tests/CfdWorkbench.Desktop.Tests/SetupNotebookWave5ExplainTests.cs` | `F0` | T1 | 0 | 60 calls · 300k tok · 25 min | `SetupNotebookWave5ExplainTests` + `--notebook` & `--setup` subsets PASS: Setup `Evaluate in Analysis →` & `Open in Studio →`, Notebook 3-way Revision-vs-Goal pickers + `AiNextActionsBar` on all AI endpoints, `ExplainFlyoutButton`s across physics & 5 tabs, 100% Setup/Notebook tooltips | `agy` subagent (`Gemini Neon (High)`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T4** (`wave5-t4-analysis-sweeps`, epoch `108`) | `src/CfdWorkbench.Desktop/Analysis/*`, `src/CfdWorkbench.Desktop/Sweeps/*`, `tests/CfdWorkbench.Desktop.Tests/AnalysisSweepsWave5ExplainTests.cs` | `F0` | T2 | 0 | 75 calls · 350k tok · 30 min | `AnalysisSweepsWave5ExplainTests` PASS: `ComparePane` 3-way Revision-vs-Goal mode, `Sweep Polar →` & `Verify in 3D Run →` & `View in CAD →` handoffs, 100% offline `ExplainFlyoutButton`s across `Cp`/`CDi`/polars/optimizer, 100% Analysis & Sweeps tooltips | `codex-cli` (`gpt-6.3-astra`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T5** (`wave5-t5-run-results-dialogs`, epoch `108`) | `src/CfdWorkbench.Desktop/{Run/*,Results/*,SolverSetup/*,Assistant/*,ExportDialog.axaml,ExportDialog.axaml.cs,CatalogDialog.axaml,CatalogDialog.axaml.cs,SaveSectionDialog.axaml,SaveSectionDialog.axaml.cs}`, `tests/CfdWorkbench.Desktop.Tests/RunResultsDialogsWave5ExplainTests.cs` | `F0` | T1 | 0 | 75 calls · 350k tok · 30 min | `RunResultsDialogsWave5ExplainTests` PASS: `Run` `Inspect Field Results →` + `AiNextActionsBar`, `Results` `Review Draft in CAD →` & `Compare in Studio →` + `AiNextActionsBar`, `GuidedAssistantSidebar` `AiNextActionsBar`, `SolverSetupView` `"Suggested"` `LAB-01` fix, offline `ExplainFlyoutButton`s on `MeshGate`/`y+`/field layers, 100% tooltips across all 177 controls | `claude-cli` (`claude-sonnet-5-5`; `enforced` git worktree; `observed-only` hooks/doorbells) |
| **T6** (`wave5-t6-vignette-director`, epoch `108`) | `tests/CfdWorkbench.Desktop.Tests/Vignettes/*`, `tests/CfdWorkbench.Desktop.Tests/VignetteDirectorTests.cs` | `F0` | T2 | 0 | 70 calls · 350k tok · 30 min | `VignetteDirectorTests` PASS over `F0` APIs (zero `.csproj`/NuGet edits: off-screen `1536×864@120DPI` -> `1920×1080` `RenderTargetBitmap` + Skia cursor/spotlight/caption HUD + zero-NuGet COM `SAPI.SpVoice` `.wav` + native `mfreadwrite.dll` `IMFSinkWriter` H.264/AAC `.mp4` + `.srt` verified non-empty with valid MP4 `ftyp`/`moov` boxes and zero OS focus touches) | `agy` subagent (`Gemini Neon (High)`; `enforced` git worktree; `observed-only` hooks/doorbells) |

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| **Leader Pin (`CO-L`), Stage B/C Artifacts & `Track F0` Foundation Seam** | Fails `GO5(a,b)` if parallelized: `T1..T5` consume `EngineeringExplainCatalog`, `RevisionGoalScorecard`, `ExplainFlyoutButton`, `AiNextActionsBar`, and `ShellHost` deep-link navigation methods, while `F0` pre-wires `IdentityTests.cs` and `WorkbenchTests.cs` reflection hooks (`--wave5-ux` and `--record-vignettes`) so `T1..T6` share zero test-runner files. | Coordinator (`neon-wave5-ux-vignettes-20261225`, epoch `108`) on `wave5/seamless-ux-explain-vignettes` |
| **Integration Joins, Full 5-Clip Maui Wave MP4 Render & Full Test Ring** | Full 5-vignette Maui Wave `--record-vignettes` showcase exercises `T1`'s trim-speed bracketing / moustache arch / scorecard + `T2`'s CAD handoffs + `T6`'s director together (`GO5(a)` post-merge gate), followed by the full 4-project test ring and 4-lens adversary audit. | Coordinator on `wave5/seamless-ux-explain-vignettes`, then fast-forward onto `main` when primary `CfdWorkbench.Desktop.exe` is unlocked |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| `T1..T5` -> `F0` | Shared `EngineeringExplainCatalog.Get(topicId)`, `ExplainFlyoutButton`, `AiNextActionsBar`, `RevisionGoalScorecard`, and `ShellHost` navigation methods (`SwitchToStudio`, `SwitchToManualArea`, `OpenCadAtStationAsync`, `OpenResultsForRun`, `OpenRunForSample`) | Pre-built and committed in `F0` before `T1..T6` worktrees branch |
| `T1..T6` -> `F0` | Zero-touch test suite & `--record-vignettes` CLI registration so tracks only create their own `*Wave5*.cs` / `VignetteDirectorTests.cs` files | `F0` wires reflection discovery hooks in `WorkbenchTests.cs` (`--wave5-ux` + suite integrations + `--record-vignettes`) and `IdentityTests.cs` |
| `Integration` -> `T1 + T2 + T6` | Render all 5 sub-1-minute `1920×1080 @ 30fps` narrated Maui Wave `.mp4` clips end to end over the merged `T1..T6` UI | Executed at `Order of operations` step 4 on `wave5/seamless-ux-explain-vignettes` immediately after `T1..T6` merge |

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| *Separate `ActivityRail` vs `StatusStrip` track* | Tightly coupled inside `ShellHost.cs` (`< 180` LOC total); folded into `F0` to eliminate a 15× context load (`Simplifier`). |
| *Separate `Analysis` vs `Sweeps/Optimize` tracks* | Both share Area 3/4 operating-point vocabulary and handoffs (`ConditionsBand` -> `Sweep` -> `Run`); merged into `T4` (`Simplifier`). |
| *Separate `SolverSetup` / `Modal Dialogs` tooltip track* | Pure XAML `ToolTip.Tip` + 2-word `LAB-01` `"Suggested"` fix does not justify a 7th worker tree; folded cleanly into `T5` (`Simplifier`). |

## Order of operations

| # | action | cost | why now |
|---:|---|---|---|
| 1 | Pin leader `coord-core.py leader pin neon-wave5-ux-vignettes-20261225` (`epoch 108`), finalize `/ui-design` (`ui-seamless-workflow-explain.md`, `seamless-workflow-explain.html`), `/create-proposal` (`automated-teaser-vignette-recorder.md`), and this coordination plan on `wave5/seamless-ux-explain-vignettes`, and clear the independent `UX & Accessibility` + `Simplifier/Test Architect` gate | ~12 min *(Verified)* | Satisfies `CO-L`, `U16`, and `GO14a` before any worker tree branches |
| 2 | Implement, test, and commit **`Track F0`** (`EngineeringExplainCatalog`, `RevisionGoalScorecard`, `ExplainFlyoutButton`, `AiNextActionsBar`, `RailStudioButton`, `StatusStrip` lineage/Studio pill, `ShellHost` deep-links, `IdentityTests.cs` & `WorkbenchTests.cs` hooks) on `wave5/seamless-ux-explain-vignettes` | ~15 min *(Inferred)* | Freezes all shared interfaces and eliminates 100% of cross-track file contention |
| 3 | Branch 6 isolated worktrees off `wave5/seamless-ux-explain-vignettes`, verify `coord doctor` inheritance in each, and dispatch **`T1` (`claude-opus-5-5`), `T2` (`gpt-6.3-astra`), `T3` (`AGY Neon`), `T4` (`gpt-6.3-astra`), `T5` (`claude-sonnet-5-5`), `T6` (`AGY Neon`)** (`DOTNET_PROCESSOR_COUNT=2`, max 4 concurrent builds) | ~25–35 min wall *(Inferred)* | Maximizes multi-harness parallelism across subscriptions while keeping the user's primary `CfdWorkbench.Desktop.exe` untouched |
| 4 | Verify each track's exit evidence and all 9 scan guards, merge `T1..T6` onto `wave5/seamless-ux-explain-vignettes`, and execute `--record-vignettes` to render all **5 sub-1-minute `1920×1080 @ 30fps` narrated `.mp4` teaser clips** (+ `.srt` captions) from the Maui Wave prompt | ~12 min *(Inferred)* | Produces real broadcast-ready `.mp4` teaser videos over the fully integrated UI without touching OS focus |
| 5 | Run full repository join gates (`xaml-token-lint.py`, `check-copy-ids.py`, `check-live-regions.py`, `check-event-subscribers.py`, `store_subset.py`, `check-windows-only.py`, `run-verify-gates.py`, `check-docs.py`, `tools/run-tests.sh`, `readiness-ring.sh --self-test`) + independent **4-Lens Pre-Merge Adversary Council** (`4/4 PASS`), record planned-vs-actual, and fast-forward onto `main` when `CfdWorkbench.Desktop.exe` is unlocked | ~18 min *(Verified ring baseline: 13m49s)* | Guarantees zero regressions across all 3,457+ repository checks |

## Status

| | |
|---|---|
| **Completed** | All tracks (`F0` + `T1..T6`) implemented, verified, and merged onto `wave5/seamless-ux-explain-vignettes`: `F0` (`fde54998`, `45d5f6c9`), `T1` (`7ff9cc07`, re-dispatched onto `codex-cli / gpt-6.3-astra` after `claude-cli` OAuth expiry), `T2` (`38984280`, `codex-cli / gpt-6.3-astra`), `T3` (`baf39597`, AGY `Gemini Neon (High)`), `T4` (`3c2e3ff0`, `codex-cli / gpt-6.3-astra`), `T5` (`0e74248a`, re-dispatched onto AGY `Gemini Neon (High)` after `claude-cli` OAuth expiry), `T6` (`ed0d1a80`, AGY `Gemini Neon (High)`), plus post-join hardening (`1af2fbf3`, `23d69118`, `bcfeed5c`, `4d4e4381`). Rendered & visually inspected all **5 sub-60s `1920×1080 @ 30fps` narrated H.264/AAC `.mp4` Maui Wave teaser videos** (+ `.srt` + `manifest.json`). Cleared **4-Lens Pre-Merge Adversary Council (`4 / 4 PASS`)**, `tools/check-docs.py` (`rc = 0`), `tools/readiness-ring.sh --self-test` (`32 / 32 PASS`), and full `tools/run-tests.sh` ring (**`TESTS-GREEN` in `828 s`**: `1,287` Core + `1,373` Desktop + `616` Analysis + `123` Cli + `88` Python checks, `0` failed). |
| **Remaining** | Fast-forward `wave5/seamless-ux-explain-vignettes` onto `main`, preserve uncommitted `/dream` `drm-0001` review artifacts, rebuild `Release` + `Debug` binaries, and release leader epoch `108`. |
| **Best next action** | Smoke-test the updated Maui Wave prompt flow (`r1 -> r2 -> r3` + `?` Explain flyouts + 3-Revision Goal Scorecard) and review the 5 rendered `.mp4` teaser clips and `/dream` `drm-0001` proposals. |
