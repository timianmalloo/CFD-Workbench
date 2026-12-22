---
id: coordination-wave3-cross-harness-2026-12-20
title: "Coordination plan - Wave-3 Cross-Harness Parallel Extension (Claude Code + Codex CLI + Grok Build + AGY Swarm)"
type: plan
status: done
owner: "@carbon-nextround-owner-20261219"
tags: [coordination, worktrees, parallelism, multi-harness, claude, codex, grok, agy-swarm]
links:
  - { to: coordination-next-round-2026-12-19, rel: refines }
  - { to: forensic-review-rev2-backlog, rel: implements }
  - { to: rulings, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-03-20"
summary: >-
  Ruling 364 Wave-3 cross-harness coordination addendum scaling out parallel engineering across
  Claude Code CLI 2.1.353 (Claude Max), OpenAI Codex CLI 0.179.0 (ChatGPT Pro/Max), xAI Grok Build
  1.0.116 (SuperGrok Plus), and AGY Swarm (Google AI Ultra/Max) under CO12 live qualification and
  FR-073 16-rank OpenFOAM solver coexistence controls.
---

# Coordination Plan: Wave-3 Cross-Harness Parallel Extension (`t11..t14` beside `t5-cfd-validation`)

**Authority & Scope (`Ruling 364`, `al-01MA9TNM9JQ03RJCR39JYTX3QN`).** While `t5-cfd-validation` executes Runs 2–11 (`t245_a10_sp`..`a10k25`) sequentially on 16 WSL OpenFOAM MPI ranks under `.tmp-cfd/SOLVER-BUSY`, Wave 3 extends the AGY Swarm Control Plane (`owner-carbon`, `coordinator`, `t3-pr42-lenses`, `monitor`) across three locally installed and authenticated CLI harnesses (**Claude Code CLI**, **OpenAI Codex CLI**, and **xAI Grok Build CLI**) in isolated `coord-core.py worktree new` checkouts (`S1` hybrid topology, `.claude/knowledge/agent-coordination.md §CO2, §CO12`).

## Local Harness & Model Capability Matrix (`CO12` Verified `2026-12-20`)

| Harness & Subscription | Verified Models & Context | Effort Levels | `CO12` Qualification (`2026-12-20`) | Best Applicability (Owner / Coordinator Routing Guide) |
|---|---|---|---|---|
| **Antigravity (`AGY Swarm`)**<br>Google AI Ultra/Max (`99–100%` quota) | • `gemini-4-carbon-{high,medium,low}`<br>• `gemini-pro-orchestrator` / `-neon`<br>• `gemini-4-neon-{xhigh,high,medium,low}`<br>• `gemini-helium-{xhigh,high,medium,low}`<br>• `gemini-4-hydrogen-{xhigh,high,medium,low}` | `low`, `medium`, `high`, `xhigh` | `workspace:"share"`/`"inherit"` `enforced`; board `@mention` + `swarm_wait` `enforced`; `.agents/hooks.json` `observed-only` | **Control Plane & Long-Running Stateful Loops:** `Carbon High` for Owner rulings & multi-lens Adversary verification (`t3-pr42-lenses`); `Neon High` for Coordinator joins & 25 h solver stewardship (`t5-cfd-validation`); `Hydrogen High` for fast Python/docs; `Neon Low` for stall monitor. |
| **Claude Code CLI (`2.1.353`)**<br>Anthropic Claude Max | • `claude-opus-5-5` (`1M` ctx, `128k` out)<br>• `claude-sonnet-5-5` (`1M` ctx, `128k` out)<br>• `claude-fable-5-2` | `low`, `medium`, `high`, `max` | Live headless `-p --output-format json\|stream-json` `Verified` (`exit=0`, `2.95 s`, exact token telemetry); worktree cwd `observed-only` | **Deep 3D Geometry, `/design-slice` & Multi-Surface C#/UI:** `claude-opus-5-5` (`high`) for intricate 3D C-grid geometry specs (`FR-078`, `StructuredWingMesh.cs`) and complex Avalonia XAML/C#; `claude-sonnet-5-5` (`high`) for multi-assembly C# reflection/telemetry/CLI slices (`FR-054`, `FR-123`, `FR-129`); `claude-fable-5-2` for cross-family architecture critique. |
| **OpenAI Codex CLI (`0.179.0`)**<br>ChatGPT Pro / Max | • `gpt-6.3-astra` (`272k` ctx)<br>• `gpt-6.2-sol` (`500k` ctx)<br>• `gpt-6.2-astra` (`272k` ctx)<br>• `gpt-6.1-terra` (`500k` ctx)<br>• `gpt-reserve` / `codex-auto-review` | `low`, `medium`, `high`, `xhigh`, `max`, `ultra`, `persistent` | Live headless `codex exec --json -C <wt>` `Verified` (`exit=0`, `5.69 s`, exact `turn.completed` token telemetry); worktree cwd `observed-only` | **Surgical Systems, Static Analysis, CI & Repo Gates:** `gpt-6.3-astra` (`high`) for deterministic Python verify gates, CI preflight guards, AST/allowlist scanners, and `--self-test` fixtures (`FR-050`, `FR-053`, `FR-055`, `REGISTER-SHAPE-AT-PUSH`); `gpt-6.2-sol` (`500k`) for large-context sweeps; `gpt-6.1-terra` for visual/UI checks. |
| **xAI Grok Build CLI (`1.0.116`)**<br>SuperGrok Plus | • `grok-4.7` (`256k/500k` ctx)<br>• `grok-4.7-build-fast` (`256k/500k` ctx)<br>• `grok-4.6` / `grok-4.5` | `low`, `medium`, `high`, `xhigh` | Live headless `-p --output-format json` & native ACP `grok agent stdio` `Verified` (`exit=0`, `12.79 s`, exact token telemetry); worktree `--cwd` `observed-only` | **Physics, Solver Emitters & Mathematical Invariants:** `grok-4.7` (`high`/`xhigh`) for numerical/CFD emitter rules (`FR-067` `Su2CaseEmitter` Cauchy force stop), aerodynamic sign invariants (`FR-105` `FlowArtifactExtractor`), polar envelope bounds (`FR-109`), and 4th-family adversarial verification. |

## Layer state

| check | result | meaning |
|---|---|---|
| registry & merge drivers | `ok - 8 pattern(s)`; `coord-regen`, `coord-register`, `defect-register` effective | Inherited automatically by all 4 `wave3/*` git worktrees (`WT1–WT3`) |
| primary head & rulings | `main` with **Ruling 364** committed (`364/364` citations green) | Every external worktree forks from Ruling 364 (`CO-DECISION-VIS` prevented) |
| active machine solver lease | `.tmp-cfd/SOLVER-BUSY` held by `t5-cfd-validation` (`t245_a10_sp`, Run 2/11) | `DOTNET_PROCESSOR_COUNT=2`, `DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1`, `-m:2 /nr:false`, `CFD_TEST_ONLY` enforced |

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/docs-index.js`, `docs/audit/audit-data.js`, `docs/audit/index.html` | `derived` | `coord-regen` | **no coordination needed** |
| `docs/audit/*.jsonl`, `docs/coordination/xmsg.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl`, `docs/lessons/defect-classes.md` | `register` | `coord-register` / `defect-register` | **no coordination needed** |
| `docs/design/rounded-tip-structured-wing-mesh.{md,html}` | `authored` | Git default | Exclusive owner: **`t11-fr078-rounded-tip-design`** |
| `tools/check-windows-only.py`, `tools/windows-only-allowlist.txt`, `tools/check-main-ci.py`, `tools/verify-xmsg-register.py`, `tools/check-adr-status.py`, `AGENTS.md` (lines 1–16 only), `docs/adr/0003-application-stack.md`, `docs/specs/guided-ai-assistant.{md,html}`, `docs/architecture/cad-export-kernel.{md,html}`, `tests/test_wave3_repo_gates.py` | `authored` | Git default | Exclusive owner: **`t12-repo-ci-contract-gates`** |
| `src/CfdWorkbench.Core/CfdRun/Su2CaseEmitter.cs`, `src/CfdWorkbench.Core/DisciplinePresets.cs`, `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs`, `tests/CfdWorkbench.Core.Tests/CfdRunModelTests.cs`, `tests/CfdWorkbench.Analysis.Tests/StudioAnalysisTests.cs` | `authored` | Git default | Exclusive owner: **`t13-cfd-physics-contracts`** |
| `src/CfdWorkbench.Core/Assistant/AssistantContractInventory.cs`, `tests/CfdWorkbench.Core.Tests/GuidedInventoryTests.cs`, `src/CfdWorkbench.Desktop/Assistant/AssistantComponent.cs`, `tests/CfdWorkbench.Desktop.Tests/GuidedDesktopStoryTests.cs`, `src/CfdWorkbench.Cli/StudioSolveConsole.cs`, `tests/CfdWorkbench.Cli.Tests/StudioSolveCliTests.cs`, `DESIGN.md` (`COPY-961..965`, `COPY-1159`, `COPY-1660..1679`) | `authored` | Git default | Exclusive owner: **`t14-assistant-cli-telemetry-lint`** |
| `docs/reviews/ui-design-punchlist-2026-12-20.{md,html}` | `authored` | Git default | Exclusive owner: **`t15-ui-design-audit`** (Ruling 365) |

## Tracks

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **`t11-fr078-rounded-tip-design`** | `docs/design/rounded-tip-structured-wing-mesh.{md,html}` | Ruling 364 | T1 | 0 | 50 calls, 400k ctx, 40 m | Implementation-ready `/design-slice` for `FR-078` rounded-tip structured wing meshing (O-C cap vs trim tradeoff, `R1–R5` + `SpaldingAllYPlus` compatibility, flat-tip `14/14` hash invariance, falsifiable proof plan), `render-markdown.py` + `verify-no-machine-paths.py` green, `@t3-pr42-lenses` CFD+Geometry PASS | `claude-cli` (`claude-opus-5-5 --effort high`, Claude Max; worktree `observed-only`) |
| **`t12-repo-ci-contract-gates`** | `tools/{check-windows-only.py,windows-only-allowlist.txt,check-main-ci.py,verify-xmsg-register.py,check-adr-status.py}`, `AGENTS.md` (header), `docs/adr/0003-application-stack.md`, `docs/specs/guided-ai-assistant.{md,html}`, `docs/architecture/cad-export-kernel.{md,html}`, `tests/test_wave3_repo_gates.py` | Ruling 364 | T1 | 0 | 65 calls, 272k ctx, 40 m | `FR-053` 0-hit allowlist fail + prune; `FR-050` offline-safe `check-main-ci.py` (`--self-test` only in `check-docs`); `REGISTER-SHAPE-AT-PUSH` `verify-xmsg-register.py`; `FR-055` status/backend sync; all `--self-test` & portable-I/O gates exit 0 | `codex-cli` (`gpt-6.3-astra` `high`, ChatGPT Pro/Max; worktree `observed-only`) |
| **`t13-cfd-physics-contracts`** | `src/CfdWorkbench.Core/CfdRun/Su2CaseEmitter.cs`, `src/CfdWorkbench.Core/DisciplinePresets.cs`, `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs`, `tests/CfdWorkbench.Core.Tests/CfdRunModelTests.cs`, `tests/CfdWorkbench.Analysis.Tests/StudioAnalysisTests.cs` | Ruling 364 | T1 | 0 | 65 calls, 256k ctx, 40 m | `FR-067` `Su2CaseEmitter` Cauchy `LIFT`/`DRAG` stop rule (preserving `SpaldingAllYPlus -> CFD-UNSUPPORTED-BC`); `FR-105` load-signed suction-peak hotspot pin; `FR-109` `c-re` `50_000..1_000_000` polar bounds; targeted `-m:2 /nr:false` `CFD_TEST_ONLY` checks + `store_subset.py` green | `grok-cli` (`grok-4.7` `high`, SuperGrok Plus; worktree `observed-only`) |
| **`t14-assistant-cli-telemetry-lint`** | `src/CfdWorkbench.Core/Assistant/AssistantContractInventory.cs`, `tests/CfdWorkbench.Core.Tests/GuidedInventoryTests.cs`, `src/CfdWorkbench.Desktop/Assistant/AssistantComponent.cs`, `tests/CfdWorkbench.Desktop.Tests/GuidedDesktopStoryTests.cs`, `src/CfdWorkbench.Cli/StudioSolveConsole.cs`, `tests/CfdWorkbench.Cli.Tests/StudioSolveCliTests.cs`, `DESIGN.md` (`COPY-961..965`, `1159`, `1660..1679`) | Ruling 364 | T1 | 0 | 75 calls, 400k ctx, 45 m | `FR-054` cross-assembly (`Core`/`Analysis`/`Persistence`/`Cli`/`Desktop`) IL/reflection product-reader check rejecting planted unread record properties; `FR-123` `RunCfdCheckAsync` `IOException` telemetry capture (`PROOF-PII` clean); `FR-129` `StudioSolveConsole` `LAB-01` lint + `FR-055` `COPY-961..965` sync; targeted `CFD_TEST_ONLY` + `check-copy-ids.py` green | `claude-cli` (`claude-sonnet-5-5 --effort high`, Claude Max; worktree `observed-only`) |
| **`t15-ui-design-audit`** | `docs/reviews/ui-design-punchlist-2026-12-20.{md,html}` | Ruling 365 | T1 | 0 | 70 calls, 272k ctx, 40 m | `/ui-design` (`review` mode) audit of Studio v2.2 (`STU-EVAL`/`SPLIT`/`STREAM`), `/wing` goal-seeking, grill/`Revise`/sweeps/compare, and unattended `SolverSetup`/`RunsFolderPanel`: Stage-3 `ui-craft-gate.py` + `design-lint.py` + `xaml-token-lint.py` floor measurements, Stage-4 structure-before-surface rubric critique, 22-item DoD checklist, and `FR-161..189` disjoint punchlist table; `@t3-pr42-lenses` 5-lens (`UX & Accessibility`, `UX Researcher/IA`, `AI Systems`, `Test`, `Simplifier`) PASS -> immediate `--docs-only` join + `forensic-review-rev2.md` backlog incorporation & Wave-3b remediation dispatch | `codex-cli` (`gpt-6.3-astra` `xhigh`, ChatGPT Pro/Max; worktree `observed-only`) |
| **`t16-studio-p1-intent-eval`** (Wave 3b Slice A) | `StudioWorkspaceView.{axaml,axaml.cs,Sweep.cs,SidePane.cs}`, `StudioCopy.cs`, `Styles.axaml`, `AssistantCopy.cs`, `AssistantService.cs`, `StudioDesktopTests.cs`, `StudioSolveTests.cs`, `LiveRegionUiaTests.cs`, `AssistantServiceTests.cs` | Ruling 366 | T2 | 0 | 95 calls, 400k ctx, 45 m | Fixes **`FR-161..170`** (5 P1: Revise `P3..P5` stale labels, full sweep consent & `No` clear, model/run-bound `/eval` focus/cancel/timeout, pre-eval BYOK billable disclosure, post-return CAD delta inspect/reject/correct; + P2 splitter hysteresis, scroll anchor, `/` palette, single Undo, study chip restore + `StudioWingReviewTests` reflection hook); targeted `-m:2 /nr:false` `CFD_TEST_ONLY` + `xaml-token-lint` + `check-live-regions` green | `claude-cli` (`claude-opus-5-5 --effort high`, Claude Max) |
| **`t17-wing-decision-p1p2`** (Wave 3b Slice B) | `StudioWorkspaceView.Wing.cs`, new `WingCandidatePane.cs`, `Tier1StationScreener.cs`, `MultiFidelityGoalSeeker.cs`, `WingGoalSeekerTests.cs`, new `StudioWingReviewTests.cs` | Ruling 366 | T2 | 0 | 90 calls, 272k ctx, 45 m | Fixes **`FR-173..177`** (**`FR-173` P1:** gate `/wing promote` & preview on `candidate.Feasible`; **`FR-177` P1:** session/revision/brief lineage, 1-click Preview -> delta -> Promote, stale-base refusal, revision-named Undo; `FR-174` selectable `WingCandidatePane` Pareto table; `FR-175` η-linked station plots; `FR-176` key-free local search progress/stop/partial state) | `codex-cli` (`gpt-6.3-astra` `xhigh`, ChatGPT Pro/Max) |
| **`t18-scientific-compare-fields`** (Wave 3b Slice C) | `StudioRevisionCompare.cs`, `StudioWorkspaceView.Table.cs`, `StudioFlowViewportControl.cs`, `OptimizeWorkspaceView.{axaml,axaml.cs}`, `SweepController.cs`, `StudioCompareGateTests.cs`, `StudioSolveTests.SbStudio.cs`, `StudioViewportTests.cs`, `OptimizationDesktopTests.cs` | Ruling 366 | T2 | 0 | 85 calls, 256k ctx, 45 m | Fixes **`FR-178..182`** (**`FR-179` P1:** water salinity identity in Compare; **`FR-180` P1:** zero-pinned `vik` signed `Cf,x` + discrete 5-band `y+` legend swatches; `FR-178` single-solve held-load pairing; `FR-181` `ShownSidePaneChart` primary table & right-aligned numerics; `FR-182` Area 4 stated root-bending limit) | `grok-cli` (`grok-4.7` `high`, SuperGrok Plus) |
| **`t19-setup-lifecycle-mockups`** (Wave 3b Slice D) | `ShellHost.cs`, `SolverSetupView.{axaml,axaml.cs}`, `SolverSetupCopy.cs`, `RunsFolderPanel.{axaml,axaml.cs}`, `RunWorkspaceView.{axaml,axaml.cs}`, `RunCopy.cs`, `docs/mockups/{solver-setup.html,cli-centric-cfd-studio.html}`, `SolverSetupViewTests.cs`, `RunsFolderChoiceTests.cs`, `RunFromProductTests.cs` | Ruling 366 | T1 | 0 | 85 calls, 500k ctx, 45 m | Fixes **`FR-184..189`** (`FR-184` `TermsExpander` `2->1->0` UIA discovery & focus preservation; `FR-185` once-per-launch interrupted setup resume offer; `FR-186` `3->1` single-read `RunsFolderPanel` & old-root notice; `FR-187` active CPU route vs advisory timing clarity; `FR-188/189` `0`-finding `ui-craft-gate.py` cleanup on both HTML mockups) | `codex-cli` (`gpt-6.2-sol` `high`, 500k ctx, ChatGPT Pro/Max) |

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| Ruling 364 + plan commit on primary `main` before `coord worktree new` | Prevents `CO-DECISION-VIS` and keeps primary clean (`CO-L` step 0b) | Coordinator (`neon-nextround-coord-20261219`) |
| `t5-cfd-validation` 16-rank OpenFOAM solves (`Runs 2–11`) | Exclusive 16-core WSL MPI resource (`GO5(c)`, `FR-073`) | `t5-cfd-validation` under `.tmp-cfd/SOLVER-BUSY` |
| Code/tool track `conductor-join.py` merges (`t12`, `t13`, `t14`) | Full Release `run-tests.sh` + Desktop ring requires `0` MPI ranks (`FR-073`, Ruling 364 §3.3); `t11` (`--docs-only`) may join immediately (`RING-SKIPPED`) | Coordinator inside `.tmp-cfd/JOIN-HOLD` window |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| `t11..t14` -> `@t3-pr42-lenses` | Cross-family Adversary verification (`CFD`, `Security`, `Privacy`, `Test`, `Simplifier`) after Coordinator path-fence check | Coordinator posts branch diff summary to `@t3-pr42-lenses` on AGY Swarm board as each external worker completes |

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| Implementing `FR-083` W2-M2 C# adaptive spacing inside `StructuredWingMesh.cs` while `t5` runs Revision-4 validation | Modifying `StructuredWingMesh.cs` mid-matrix creates branch/hash divergence against `FR-160`'s pre-registered Revision-4 proof (`adaptive-structured-wing-spacing.md` explicitly defers W2-M2 C# cutover until `FR-160` validation closes) |
| Splitting `FR-055` `DESIGN.md` edits into `t12` while `t14` edits `COPY-1159` in `DESIGN.md` | Violates `CO10` one-owner-per-authored-file; assigning `COPY-961..965` to `t14` keeps `DESIGN.md` single-writer |

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | Commit Ruling 364 + `wave3-cross-harness-2026-12-20.{md,html}` + derived views on `main` and push `origin/main` | ~2 min | Clean `CO-L` baseline before worktree creation |
| 2 | Provision 4 worktrees via `coord-core.py worktree new` and launch `t11` (`claude-opus-5-5`), `t12` (`gpt-6.3-astra`), `t13` (`grok-4.7`), and `t14` (`claude-sonnet-5-5`) in parallel background runners | ~15–40 min | Spreads spend across 4 subscriptions while `t5` solves Run 2/11 |
| 3 | Path-fence check + `@t3-pr42-lenses` Adversary review as each worker completes; join `t11` (`--docs-only`) immediately and stage `t12..t14` for post-solve batch join | ~15 min | Zero solver disruption (`FR-073`) |

## Planned vs Actual (`GO17` Closeout — 2026-12-21)

| Dimension | Planned | Actual | Variance & Learning |
|---|---|---|---|
| **Joins & Scope Delivered** | Waves 1–2 (`next-round-2026-12-19`) -> expanded by operator with Wave 3 (`FR-051` 4-harness + 29-item `/ui-design` punchlist `FR-161..189`) and Wave 4 (`FR-190..195` Google Gemini BYOK + Multi-Model Rigor Council) | **24 clean joins (`Joins #1–#24`)** across Waves 1–4 + `FR-160` 11/11 3D RANS matrix + `t2b-fr160-envelope-unlock` (`Rulings 356–372`), `100%` green on `origin/main` | Zero unverified merges; `BUILD-ON-PROPOSED` & `author != reviewer` caught 5 pre-join contract/copy seams before `main`. |
| **Multi-Harness Fleet (`CO1`, `CO10`, `FR-051`)** | Spread parallel synthesis across AGY Swarm (`Carbon`, `Neon`, `Hydrogen`, `Opus`, `Sonnet`), Claude CLI (`Opus 5.5`, `Sonnet 5.5`), Codex CLI (`Astra 6.3`, `Sol 6.2`), and Grok CLI (`Grok 4.7`) | **62 delegated tasks** across all 4 subscriptions under disjoint `CO15` worktrees + `.tmp-cfd/SOLVER-BUSY` / `JOIN-HOLD` 2-core coexistence (`FR-073`) | Grok CLI `45m` wrapper cap observed twice on heavy builds; mitigated via durable worktree resume (`FR-051`) and bounded slice sizing. |
| **P0 `FR-160` + `Ruling 351` 3D RANS Matrix** | 11 sequential 16-rank WSL OpenFOAM v2512 solves (`SpaldingAllYPlus`, `EvaluatorVersion = 3`, `1.15 µm` / `1.25 µm`) followed by `WarmWaterBase` live unlock | **`11 / 11 PASS` on first run (`0` reruns, `0` gate relaxations)**: peak `y+ p95 = 1.067 <= 2.0`, peak `y+ max = 2.391 <= 3.5`, `|dCd| = 0.00044%` vs wall-resolved `R1`; `WarmWaterBase` unlocked live under `Ruling 372` | Uncontended solver lease (`.tmp-cfd/SOLVER-BUSY` + inter-solve `JOIN-HOLD`) eliminated dispatcher/MPI starvation completely. |
