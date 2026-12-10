---
id: coordination-next-waves-windows-guided-openfoam
title: "Coordination plan - next waves: Windows only (W0), guided assistant (W4), local OpenFOAM on NVIDIA (W6)"
type: plan
status: active
owner: "@claude-nextwaves-owner"
tags: [coordination, worktrees, windows, guided-ai, openfoam, wsl, gpu]
links:
  - { to: forensic-review-rev1-backlog, rel: implements }
  - { to: forensic-review-rev1, rel: depends-on }
  - { to: spec-guided-ai-assistant, rel: implements }
  - { to: proof-wsl-area5-build, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2026-12-22"
summary: >-
  The autonomous loop Ruling 310 asks for: best next wave(s), join, push, repeat, until the guided AI experience is
  complete and a valid case runs through local OpenFOAM from the product. Round 1 runs three tracks: W0 Windows-only
  removal of macOS plus RIDs and 2D trackpad input (A), W0 honest AI apply and accessibility (B), and W6 backend
  groundwork in the qualified WSL distro (C). Rounds 2 and 3 (W4, W6 product path) are re-planned at their start.
---

# Coordination plan - next waves (W0, W4, W6)

**Scope (Ruling 310):**
- **W0:** remove macOS as a target completely, then make Windows x64 and ARM64 green and honest.
- **W4:** make the guided assistant complete and functional on FoilDSL 4.3.
- **W6:** run a valid case through local OpenFOAM on the NVIDIA GPU. It comes after W4 in priority, but its groundwork shares no authored file with W0.

**Done when (Ruling 310 D7):** both of these hold:
- The guided AI experience is complete: the stories of spec-guided-ai-assistant are certified on the product path.
- A valid case runs through local OpenFOAM from the product.

**Not in scope:**
- W5 (feel; deferred by Ruling 310 D5).
- W1 and W3. They come after the done condition, in a later request; W4 still extracts its own assistant component.
- Paid runners.
- Deleting `feat/guided-ai-and-eval-hardening` or its worktree (an operator step).
- Product levers and budget changes (Ruling 300).
- The wpr capture (Ruling 309 D7).

## Layer state

Measured 2026-12-09 00:02 UTC by `coord doctor` in the primary checkout:

| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | derived and register files are covered |
| merge driver | effective - coord-regen, coord-register, defect-register | derived files regenerate and registers union-merge at every join |
| regeneration | 2 artifact(s) owed, then `coord regen` ok (audit-data.js, docs-index.js) | clean after the regen |
| leader | expired (epoch 44); reclaimed by `claude-nextwaves-owner`, epoch 45 | renew every 100 s; renew during joins |
| requests | 80, 0 open (before Ruling 310) | nothing pending |
| lease overlap | none | no live leases |
| harness | claude edit boundary: enforcing (spike S5, no version pinned) | Claude sub-agents are qualified; copilot is historical only and not used |

The layer is installed **once, in the primary checkout**. Each worktree **inherits** it; `coord doctor` runs in each new tree to read that back. No install ever runs inside a worktree.

**The machine (measured 2026-12-09):**
- A Windows 11 ARM64 laptop with an NVIDIA RTX Spark N1X (Blackwell, sm_121) and 20 cores.
- The WSL2 distro `cfdw-openfoam2512-arm64` exists. It has OpenFOAM v2512 (`simpleFoam`, `snappyHexMesh` and `blockMesh` on PATH after the bashrc) and `/opt/cfdw-f1/{petsc-3.26.0,petsc4foam,openfoam-module}`, and `nvidia-smi -L` sees the GPU.
- Finding for C: `LocalCfdRunSubstrate`'s default distro name is `cfdw-openfoam2512`, but the qualified distro is `cfdw-openfoam2512-arm64` (`ICfdRunSubstrate.cs:89`).

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/docs-index.js`, rendered `*.html` siblings of md | derived | coord-regen / render-markdown | **none** |
| `docs/audit/*.jsonl`, `.agents/log/*.jsonl` | register | union merge | **none** (never claimed) |
| `docs/lessons/defect-classes.md` | register | defect-register driver | **none** (append a placeholder id; the join allocates) |
| `docs/notes/rulings.md` | authored, owner only | `coord decide rule` | owner seat only |
| `.github/workflows/tests.yml`, `AGENTS.md` (project section above the managed block), `docs/adr/0003-*` | authored | A | one owner |
| `src/CfdWorkbench.Desktop/CfdWorkbench.Desktop.csproj`, `src/*/packages.lock.json`, `src/CfdWorkbench.Persistence/**` | authored | A | one owner |
| Desktop files with a macOS branch: `App.axaml.cs`, `MainWindow.axaml.cs`, `Shell/ShellHost.cs`, `Shell/NativeMenuBuilder.cs`, `Shell/StatusStrip.axaml.cs`, `View3d.cs`, `PlanCanvas.cs`, `ElevationView.cs`, `SectionCanvas.cs`, `ExportDialog.axaml.cs`, `Notebook/CadHandoffDialog.axaml.cs`, `Assistant/AssistantConsentPreviewDialog.axaml.cs`, `Assistant/AssistantSettingsDialog.axaml.cs`; `src/CfdWorkbench.Cli/AssistantVerb.cs`; `tools/package-application.py`, `tools/verify-application-adapters.py`, `tools/run-tests.sh` | authored | A | one owner |
| the test files that name macOS, **except** the SolverSetup tests: Core `ProjectStoreTests.cs`, `PreferenceStoreTests.cs`; Cli `AssistantPersistenceAndCliTests.cs`; Desktop `ControllerSectionTests.cs`, `FolderRefusalDialogTests.cs`, `PlanCanvasTests.cs`, `PlanCombViewPrefsTests.cs`, `PropertiesViewTests.cs`, `SaveBlockedDialogTests.cs`, `ShellWindowTests.cs`, `StatusStripTests.cs`, `StoreSupport.cs`, `UiW7ShellTests.cs`, `UnitsSwitchTests.cs`, `View3dTests.cs` | authored | A | one owner |
| `src/CfdWorkbench.Desktop/WorkbenchController.cs`, `ActivityRail.axaml(.cs)`, `Notebook/NotebookWorkspaceView.axaml(.cs)`, `Styles.axaml`, `src/CfdWorkbench.Core/Assistant/**`, `src/CfdWorkbench.Core/AuthoringSession.cs` | authored | B | one owner |
| `tests/readiness-known-failures.txt`; ADRs 0002, 0006, 0007, 0009 status; `docs/architecture/application.md`; `tools/check-docs.py` (an ADR-status rule) | authored | B | one owner |
| `src/CfdWorkbench.Core/CfdRun/**`, `src/CfdWorkbench.Core/SolverSetup/**` (incl. `SetupOs`), `src/CfdWorkbench.Analysis/CfdRun/**`, `src/CfdWorkbench.Analysis/SolverSetup/**`, `src/CfdWorkbench.Analysis/Results/ParaViewHandoff.cs`, `src/CfdWorkbench.Cli/CfdRunVerb.cs` and the Cli verb table | authored | C | one owner |
| `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs` (in `CfdRun/**`), `cases/tools/foam-dict-lint.py`, `tests/CfdWorkbench.Core.Tests/CfdRunModelTests.cs` | authored | C (G3) | one owner |
| the SolverSetup and launcher tests (`SolverLauncherSecurityTests.cs`, `SolverSetupAdapterTests.cs`, `SolverSetupSelectorTests.cs`); new CFD tests; `docs/adr/0012-*` status; a new `docs/adr/0014-*`; `docs/proof/w6a-valid-case/**`; `tools/wsl-*.sh` | authored | C | one owner |
| the WSL distro `cfdw-openfoam2512-arm64` | exclusive resource | C only | one user |

**Guards over shared surfaces (GO14a)** — each other track's guard over a surface, and why it is jointly satisfiable:
- **A's macOS scan:**
  - **Root:** `src`, `tests`, `tools/*.py`, `tools/*.sh` and `.github`.
  - **Recursion:** recursive.
  - **Tokens:** `IsMacOS|OSPlatform.OSX|osx-|macos|MacOs`.
  - **Allowlist:** C's paths until C joins. A records C's macOS lines as C's and does not edit them.
  - **Why it holds:** after C joins, the scan is re-run at C's join with no allowlist for C's paths. C's row requires `SetupOs.MacOs` gone, so the two are satisfiable together.
- **B's ADR-status rule in `check-docs.py`:**
  - **Root:** `docs/adr/*.md`, non-recursive.
  - **Token:** the `status:` frontmatter field, compared with the ruling that accepted the ADR.
  - **Why it holds:** A changes ADR-0003's body, not its status (it stays accepted, amended by Ruling 310). C sets ADR-0012 to `superseded` and adds ADR-0014 `accepted` under Ruling 310 D6. B's rule must accept `superseded` when a later ADR or ruling names the superseding one.
- **The Desktop suite (every check, Release):**
  - **The conflict:** A edits checks that name macOS, and B adds checks. Neither rewrites a check the other owns.
  - **Timing checks:** the perf ceilings 14.2 / 138.1, the 50 ms release and the dispatcher checks are guards for both, and they cannot be made jointly satisfiable under co-load. See the serial spine.
- **Core goldens and the hashed rebuild bytes:**
  - **The guard:** neither A nor B may change a golden.
  - **A's CI matrix:** it adds windows-latest (x64), so a cross-architecture byte difference turns red. That is the honest result Ruling 310 asks for. A red result is reported, not muted, and FR-001's class moves to x64 vs ARM64.

## Tracks
**Common rules** (plans 4-6, unchanged):
- **The agent:** one `csharp-developer` sub-agent per track, in its own worktree, absolute paths only, never `EnterWorktree`.
- **Start:** `audit-log.py start` is the first command.
- **Order of work:**
  - red first, with the line and SHA quoted;
  - rules written before the runs;
  - `--help` before each CLI.
- **Commits:**
  - a multi-line program is a file, then a run;
  - a gate's status is never behind a pipe;
  - `check-docs` gates every commit with `&&`.
- **Desktop runs:** Release only, and targeted (`CFD_TEST_ONLY=…` or a suite flag) while working. The full Desktop run happens at the join.
- **Context:** the ceiling is 400k tokens. At the ceiling, split or `/compact`.
- **Who rules:** `claude-nextwaves-owner` rules into `docs/notes/rulings.md`. A track never rules on its own request.

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **A. W0 Windows only** (branch `chore/w0-windows-only`) | A's rows in the classes table, except `Styles.axaml` (B's, G6) | Ruling 310 committed | T2 | 0 | ≤160 calls, ≤400k tokens, ≤5 h | **1. The macOS scan (G6):**<ul><li>Scan `grep -rEi 'IsMacOS|OSPlatform\.OSX|osx-|macos|darwin|OnPlatform.*macOS'` over `src tests tools .github/workflows`. It returns only C-owned lines and B's `Styles.axaml` lines, plus an allowlist where each line has a reason. Pack files under `.github` outside `workflows` are not A's.</li><li>Windows oracle: record the PASS/SKIP name list of all four harnesses on the main SHA and on A's SHA. Every PASS on main stays PASS unless it is listed as macOS-only, with the line that proves it.</li><li>Each `IsMacOS ? X : Y` keeps Y byte-identical. `KeyModifiers.Meta` is not a macOS token: it is also the Windows key (`SectionCanvas.cs:985`).</li></ul>**2. CI:**<ul><li>`tests.yml` has no macOS job.</li><li>The harness job runs on `windows-latest` **and** `windows-11-arm`, `--no-desktop` (the Desktop suite on hosted runners is W1).</li><li>`check-docs` stays on Ubuntu.</li><li>Each action is pinned as before.</li><li>A CI run URL on which both Windows jobs completed (G8). It is taken at the push after the join, because tests.yml runs on pushes to main.</li></ul>**3. FR-008:**<ul><li>RIDs are `win-x64;win-arm64` and the lock is regenerated.</li><li>`dotnet publish -r win-arm64` and `-r win-x64` both succeed.</li><li>The published win-arm64 exe exits 0 after its first frame, with a pixel sample (G8).</li><li>The win-x64 exe does the same under emulation, or the reason it cannot is recorded.</li></ul>**4. FR-019:**<ul><li>In each 2D view (plan, elevation, section): a two-finger scroll pans, a pinch zooms, and a mouse wheel still zooms. There is one Desktop check per view, each red first.</li><li>The rule that tells trackpad from wheel is written before the checks.</li><li>The checks cover a wheel notch, a fractional delta and a pinch.</li><li>A manual record on the laptop's precision touchpad is attached (G8).</li></ul>**5. Docs:** `AGENTS.md` (project section only) and ADR-0003 say Windows x64 and ARM64. ADR-0003 cites Ruling 310.<br>**6.** `bash tools/run-tests.sh` is green: the full Release Desktop run alone, Core, Analysis and Cli. Also, the SKIP count per project is ≤ main's; each new SKIP is named; each live check's PASS line is quoted from the laptop with its SHA (G5). | claude Agent: enforcing |
| **B. W0 honest and accessible** (branch `fix/w0-honest-accessible`) | B's rows in the classes table, plus `Styles.axaml`'s `OnPlatform macOS=` lines (`:174,184`, G6) | Ruling 310 committed | T2 | 0 | ≤140 calls, ≤400k tokens, ≤5 h | **1. FR-002 (G7):**<ul><li>A pure function computes the preview bytes from the base document and the draft before the commit. The committed `.foil` bytes equal them.</li><li>The 3 ops touch 3 different curves.</li><li>If one op is refused, the bytes equal the base bytes.</li><li>One undo restores the base bytes.</li><li>An op at an eta with no point inserts the point there or is refused. It never snaps to the nearest point (`WorkbenchController.cs:1614`).</li><li>`ModelArea.axaml.cs:1103` shows the refusal code.</li><li>Each op (`AddStation` at its stated position, `RemoveStation`, `AssignProfile`, `LockChange`, a delta) is applied, or refused with a typed code.</li><li>A mutant that restores the loop `break` is killed; quote the observed red.</li></ul>**2. FR-004:**<ul><li>The UIA tree reports selected/current on the active rail item and the notebook phase pill. A Desktop check reads it, red first.</li><li>UIA is read out of process (UIAutomationClient), not from an in-process `AutomationPeer` (G10).</li></ul>**3. FR-005:** every `TextBox` boundary is ≥ 3:1 in both themes (computed from the tokens). A token check fails if `TextBox` returns to `LineBrush`; it is observed red. `Styles.axaml`'s macOS `OnPlatform` lines keep only their Windows value.<br>**4. FR-021:** with no takeoff point, the cell reads "No takeoff point", and the units follow `AnalysisUnits`. A test plants a set with no takeoff point and an SI preference.<br>**5. FR-028:** each ADR's status matches its ruling. The `check-docs` rule is observed red on main. `application.md` gains a C4 container view of the 5 projects.<br>**6. FR-013:** the reason line in `readiness-known-failures.txt` is refreshed with a measured figure and its source.<br>**7.** `bash tools/run-tests.sh` is green, with the full Release Desktop run alone. Also, the SKIP count per project is ≤ main's; each new SKIP is named; each live check's PASS line is quoted from the laptop with its SHA (G5). | claude Agent: enforcing |
| **C. W6 groundwork: OpenFOAM in WSL on NVIDIA** (branch `feat/w6a-openfoam-backend`) | C's rows in the classes table, plus `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs` and `foam-dict-lint` TYPES_ALLOWED (G3) | Ruling 310 committed | T2 | 1 (one `cfd-numerical-verification-expert` review) | ≤220 calls, ≤400k tokens, ≤7 h | **1. FR-011:** ADR-0014 ("OpenFOAM ESI v2512 in WSL2 on Windows, NVIDIA GPU through petsc4Foam") is accepted under Ruling 309 D2 / Ruling 310 D6. It records SU2 as unsupported, the licence and packaging, and rollback. ADR-0012 is superseded.<br>**2. FR-010 and the pipeline's missing parts (G1, G4).** Each is red on main, with the line quoted:<ul><li>The staged case contains `constant/triSurface/wing.stl` emitted by the pipeline.</li><li>`ObservedMeshMetrics` is parsed from the `checkMesh` log.</li><li>snappyHexMesh (and what it needs) is in the launcher allow-list, and the mesh step runs it.</li><li>The cancel test's observer is independent of `ScanOrphansAsync`: `wsl -d <distro> -- ps -eo pid,args` filtered by the run key. Before cancel it sees ≥ 1 `simpleFoam` pid (positive control); after cancel it sees 0.</li><li>`TreeKillEscalated` is false for a process that exits on SIGTERM and true for one that ignores it (`trap '' TERM`).</li><li>Peak RSS is read inside the distro (`/usr/bin/time -v` or `VmHWM`), within ±20 % of an independent reading. The field is nullable, and a failed measurement records "not recorded". The `wsl.exe` working set is forbidden as a source.</li><li>`ScanOrphansAsync` finds a planted orphan.</li><li>A non-OpenFOAM `Backend` is refused with a typed code.</li></ul>**3. macOS:** `SetupOs.MacOs` and `MacSetupAdapters` are gone. The distro default is the qualified `cfdw-openfoam2512-arm64`, or it is discovered and named in the record.<br>**4. A valid case** (Ruling 310 D6; G1, G2):<ul><li>The evidence is the run record persisted by `CfdCasePipelineService` with `LocalCfdRunSubstrate`, quoted by run id. A run launched outside the pipeline does not count. A CLI verb drives it on a committed fixture design in the real distro.</li><li>`MeshGateEvaluator` passes (`MeshGateEvaluator.cs:44-56`) and its values are quoted.</li><li>'Converged' means the log line `SIMPLE solution converged in N iterations` with N < endTime, and Cl and Cd each change by < 0.5 % over the last 10 % of iterations.</li><li>Geometry: the STL's BLAKE3 equals the product's tessellation of the fixture's accepted revision. The `wing` patch area from `checkMesh` is within 1 % of the design's half-model wetted area. `Aref` = SRef/2 and `lRef` = CRef are quoted (`OpenFoamCaseEmitter.cs:236-237`).</li><li>The deviation band against the independent reference is written by the CFD lens before the run. A deviation outside the band is a finding, not a valid case.</li><li>The `cfd-numerical-verification-expert` review returns PASS on the labels.</li></ul>**5. GPU (G10):**<ul><li>The pressure solve is measured CPU-GAMG vs petsc4Foam-GPU on that case, ≥ 3 runs per arm, median wall time.</li><li>Both arms reach the same Cl and Cd within the band before their times are compared.</li><li>The arm that ran is read from the solver log, not from the configuration.</li><li>The default is chosen by the measurement.</li></ul>**6. Receipts:** `docs/proof/w6a-valid-case/README.md` plus the reproducing script.<br>**7.** Core, Analysis and Cli tests are green; the SKIP count per project is ≤ main's; each new SKIP is named; each live check's PASS line is quoted from the laptop with its SHA (G5). The Desktop project builds, and `SolverSetupViewTests` passes when targeted (G5). No Desktop file is edited. | claude Agent: enforcing |

**C's fallback (pre-ruled by the owner seat, corrected by G3):** the AR 8 3D wing mesh may not pass the mesh gate with layers, or may not converge within budget. SPIKE-03 measured a Gmsh mesh, not snappyHexMesh (`verdict-round3.md:190`). If it fails, C:
1. enables wall functions in the emitter (today it refuses them with `CFD-UNSUPPORTED-BC`, `OpenFoamCaseEmitter.cs:40-44`) and in `foam-dict-lint` TYPES_ALLOWED. Each is a red-first test, with a security note on the allow-list change. It gates y+ at 30-100 using `MeshGateEvaluator` (`:57-58`). Any change to that band is a decision request;
2. if that also fails, stops and raises a decision request with the measurements: route options, cell counts, and `checkMesh` lines.

C never labels a failed mesh as a run.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| Ruling 310 and this plan committed first | a decision edge: A's and C's scope (removing macOS, the backend) comes from the ruling (GO5b) | owner |
| the full Release Desktop runs (A's and B's exit item, and every join) | a shared exclusive resource: the timing checks (perf ceilings, 50 ms release, dispatcher) fail under co-load (Ruling 298; track B 2026-12-03). During a quiet window, no other track builds or runs tests, and the distro is stopped (`wsl --terminate`). The grant and release mail timestamps, a co-load sample and the log's `MARGIN` line are recorded (G9) | owner |
| joins: B, then A, then C | B is the smallest and unblocks W4 (FR-002 precedes the guided rebuild, Ruling 309 D4). A is wide, so it rebases over B's few Desktop files once. C touches no Desktop file and joins last | owner |
| round 2 (W4) after round 1's W0 joins | W4 needs FR-002 (B) and edits the Assistant dialogs that A edits | owner |
| round 3 (W6 product path) after W4 | the Run area wiring constructs through the controller, which W4 extracts from | owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| A -> C | a macOS line in a C-owned path (SolverSetup, CfdRun, `SetupOs`) | C removes it; A lists it in its allowlist until C joins |
| B -> owner | a Core edit outside `Core/Assistant/**` and `AuthoringSession.cs` | owner grants or refuses |
| A, B -> owner | a quiet window for a full Desktop run | owner mails C to hold solver runs; it is released when the run ends |
| C -> owner | the 3D mesh fallback is exhausted; a GPU default whose measurement is ambiguous | owner rules with the measurements |
| any -> owner | a golden or hashed-bytes change; a product lever; a budget change | refused (Ruling 300); recorded |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| B split into "AI apply" and "accessibility" | each is small. Splitting doubles the Desktop quiet windows and the join cost for no independence gained |
| FR-019 in B | it shares `PlanCanvas.cs` and `ElevationView.cs` input handling with A's macOS branches, so it went to A |
| W6 product-path wiring in round 1 | it touches the Run area and construction, which W4 changes. Round 3 |
| W4 in round 1 | it needs FR-002 (B) and edits A's Assistant dialogs, so it depends on both. Round 2 |
| W1 and W3 | after the done condition (Ruling 310 D7) |
| a separate GPU spike track | it is one measurement on C's case and C already holds the distro. Folded into C (exit 5) |

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 0 | `coord leader reclaim claude-nextwaves-owner` (epoch 45) | 1 call | done; every track row carries epoch 45 |
| 1 | Ruling 310 (done), this plan; Test Architect review, conditions applied word for word; commit | 1 agent | the floor |
| 2 | Open trees A, B, C (`coord worktree new`), `coord doctor` in each; dispatch all three | 3 agents | independent files; C needs long machine time |
| 3 | Verify B's exit evidence; quiet window; `conductor-join.py` B | about 4-5 h after dispatch | unblocks W4 |
| 4 | Verify A's; quiet window; join A; push (W0 done) | | W0 |
| 5 | Verify C's; join C; push | | W6 groundwork |
| 6 | Round 2: re-plan W4 against the joined main (append it here), dispatch, join, push | | Ruling 310 D3 |
| 7 | Round 3: re-plan the W6 product path, dispatch, join, push; check the done condition | | Ruling 310 D6, D7 |
| 8 | Planned vs actual, audit, memory | small | close |

## Round 2 - W4 guided assistant on FoilDSL 4.3 (planned 2026-12-09, after W0 joined)

**Inputs:**
- Ruling 310 D3 (W4 complete and functional) and Ruling 311 (the eleven decisions).
- The read-only W4 inventory of 2026-12-09:
  - main has no guided code;
  - the branch `feat/guided-ai-and-eval-hardening` is a design source of about 6.5k lines on FoilDSL 4.2;
  - 4.3 rounds tips with corner verbs and reads the tip-chord minimum on the flat edge.
- W0 as joined, including FR-002's `AssistantEditPlanner`.

**The branch is read only** through `git -C D:/Projects/CFD-Workbench show feat/guided-ai-and-eval-hardening:<path>`. No track writes to its worktree, merges it or cherry-picks it whole. The port is new commits against 4.3.

**Done for W4:** every id in the spec's story→check table (D.7: GAI-01a..GAI-08c and F1..Fn) is certified on the product path by a named Desktop check that drives the real sidebar with pinned replies, red first. FR-038 is complete except its CFD step, which is round 3 (Ruling 311 Q10).

### Artifact classes (round 2)
| path / pattern | class | owner |
|---|---|---|
| `src/CfdWorkbench.Core/Assistant/**` except `AssistantEvalSuite.cs`; `src/CfdWorkbench.Core/AuthoringSession.cs`; `src/CfdWorkbench.Analysis/Assistant/GuidedAssistantService.cs` (new); `tests/CfdWorkbench.Core.Tests/Guided*`, `tests/CfdWorkbench.Analysis.Tests/Guided*`; `tests/fixtures/foil/guided-baseline-4.3.foil` (new); `docs/specs/guided-ai-assistant.md` | authored | D |
| `src/CfdWorkbench.Desktop/WorkbenchController.cs`, `ModelArea.axaml(.cs)`, `Desktop/Assistant/**` except `AssistantSettingsDialog.*`, `Desktop/Assistant/AssistantComponent.cs` (new), `PlanCanvas.cs`, `SectionCanvas.cs`, `PropertiesPane.axaml(.cs)`, `Sweeps/ExperimentSetupView.axaml(.cs)`, `Run/RunWorkspaceView.axaml(.cs)`, `DESIGN.md` copy rows, the FR-020 copy scan in `tools/`, Desktop guided tests | authored | E |
| `src/CfdWorkbench.Core/Assistant/AssistantEvalSuite.cs`, `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs`, `ByokLlmTransport*`, `src/CfdWorkbench.Persistence/Assistant/AssistantSettingsStore.cs`, `Desktop/Assistant/AssistantSettingsDialog.*`, `src/CfdWorkbench.Cli/AssistantVerb.cs`, `tests/fixtures/assistant-replies/**`, eval tests | authored | F |
| derived, register, rulings | as round 1 | none / owner |

### Tracks (round 2)
| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **D. Guided core on 4.3** (branch `feat/w4-guided-core`) | D's rows, plus `tests/Shared/LoopbackServer.cs` (new, H9) | W0 joined | T2 | 1 (one `computational-geometry-expert` review of the corner and hold-policy compiler) | ≤170 calls, ≤400k tokens, ≤6 h | **0. Contracts first** (the spine), committed and joined before E and F dispatch; quote the SHA. Step 0 contains (H9):<ul><li>the guided records;</li><li>the op union with the 4.3 corner ops;</li><li>the receipt kinds;</li><li>the v3 thresholds version;</li><li>the `AssistantSettings` tooltip field;</li><li>a shared `tests/Shared/LoopbackServer.cs` (D-owned).</li></ul>**1. The 4 scenarios** (GAI-04..07) run on `guided-baseline-4.3.foil`, made through the product's save path from `Assets/example.foil` (Ruling 311 Q4). The fixture check asserts the `foildsl "4.3"` header. Each scenario is a Core check against committed literal expected values plus invariants (H2):<ul><li>AR = b²/S;</li><li>ΔSpan = 0 and ΔAR = 0 where held;</li><li>c_tip ≥ min.</li></ul>A mutant of the hold policy is killed (observed red). The spec's A3 and A7 numbers are copied from those literals.<br>**2. Corner verbs only** (Ruling 311 Q2): a reply carrying `SetTipTangent` or `SetTipRadius` is refused at validation with a typed code, red first.<br>**3. Held corners** (Q3; H5):<ul><li>An AR or sweep edit that would put a stored corner out of bounds is refused `DSL-TIP-CORNER-BOUNDS` and offers "Use <max> mm". One check per verb, red first.</li><li>An admitted AR, hold or sweep edit leaves the corner radius bytes unchanged (Q3 'held'). A scaling mutant is killed.</li></ul>**4. The tip-chord minimum reads the flat edge** (H3): the check runs on a fixture with a stored corner radius > 0 where the flat edge and `Chord(def,1)` differ by > 1 mm (quote both). A mutant that swaps in `WingEstimates.Chord(def,1)` (`AuthoringSession.cs:815-816`) is killed (observed red).<br>**5. Bytes** (H4): the planner gains the 4.3 corner, driving-dimension, sweep and profile ops. For each, the planner's bytes equal the bytes of the matching manual verb on the same base (ADR-0002). Undo restores the 4.0 and 4.1 bases, header included.<br>**6. FR-003:** a contract-inventory test maps every response field to a consumer or a typed refusal and fails on a planted unread field (observed red). `tier: cfd` is refused with a code naming W6.<br>**7. Spec** (H1):<ul><li>The re-baseline gives each Given clause an id (GAI-01a..GAI-08c) and each B2 path an id (F1..Fn), and adds a story→check table.</li><li>A check-docs rule fails on any id with no named Desktop check.</li><li>A7's numbers (GAI-03 numerals, GAI-04 46.8 mm) and the 'Eval v2.1' text are recomputed.</li><li>macOS and 'Cmd' are gone (Q11).</li><li>The spec's latency figures (≤100 ms, <50 ms) are kept only with a measured check; otherwise they are rewritten as targets (H10).</li><li>The spec's COPY-943..964 are renumbered from COPY-966 (FR-040).</li></ul>**8. Tests:** Core, Analysis and Cli are green; SKIP counts ≤ main's, each new SKIP named; `--theme-evidence` startup checks and `run-verify-gates.py` pass; red-first proof for every check is a commit where the test is red before the implementation commit, logged in the proof folder (H10). | claude Agent: enforcing |
| **E. Guided Desktop product path** (branch `feat/w4-guided-desktop`) | E's rows, plus `tests/fixtures/assistant-replies/desktop/**` (H9) | D step 0 joined | T2 | 1 (one `ux-accessibility` review in Adversary Mode at the end) | ≤240 calls, ≤400k tokens, ≤8 h | **1. AssistantComponent:** it owns the assistant state, the hub wiring, the apply paths and disposal, moved out of `WorkbenchController` and `ModelArea` (the inventory's list). Construction checks pass unchanged. There is no `partial class WorkbenchController`. `git grep -c Assistant` on the controller falls, and its line count falls; quote both before and after (H7).<br>**2. One CAD entry point** (Q6): the guided sidebar. `AssistantPromptBar.*` is deleted. Its checks migrate to the sidebar with no coverage dropped; list each old check against its successor.<br>**3. Stories:** one Desktop check per id in D's story→check table (GAI-01a..GAI-08c, F1..Fn). Each drives the real sidebar through `tests/Shared/LoopbackServer.cs` with pinned replies, red first. Story checks name how they get a receipt: F1 mints its v3 receipt through the settings eval path against the loopback, with no `BuildReceipt` (H6). Also:<ul><li>a lockout check: a v2 receipt leaves guided features locked and v2 features on; a v3 receipt unlocks them (H7);</li><li>a ghost overlay on the plan canvas and a section overlay. The sampled pixel equals the ghost or proposed token colour within tolerance, and differs from it with no preview and after Discard (H7);</li><li>"Open control" focuses the named Properties control (read out of process);</li><li>anchored tooltips with a persisted toggle (Q5);</li><li>analysis freshness passed to the next-action engine;</li><li>live analysis context passed to Q&A.</li></ul>**4. FR-038, complete except the CFD step** (H8):<ul><li>A loopback Desktop check: goal → candidate → CAD edit → re-analysis → optimize seed. The optimize fields seed Area 4 (Q9).</li><li>CAD-to-notebook re-entry.</li><li>A timeout state and a rate-limit state, each with its own copy and retry, and a check each.</li><li>A trend across iterations, shown and checked.</li><li>Each loop step has a Desktop check, and F has an eval case for it.</li></ul>**5. FR-003 consumers:** `ExperimentSetupView` consumes the optimize fields, and the case diff renders as a structured list.<br>**6. FR-020:**<ul><li>a whole-assembly copy scan for `\b[A-Z]{2,}-\d` and a jargon list, observed red on main;</li><li>all hits reworded;</li><li>new copy from COPY-966;</li><li>COPY-961..965 marked approved;</li><li>a duplicate-COPY-id rule in check-docs (Q1).</li></ul>**7. Consent preview:** the consent dialog marks ops the apply will refuse (W0 follow-up).<br>**8. Gates:** Desktop builds, and the targeted suites are green; SKIP counts ≤ main's, each new SKIP named; `--theme-evidence` startup checks and `run-verify-gates.py` pass; red-first proof for every check is a commit where the test is red before the implementation commit, logged in the proof folder (H10). The full run is the coordinator's. | claude Agent: enforcing |
| **F. Eval v3 and CLI** (branch `feat/w4-eval-v3`) | F's rows (`tests/fixtures/assistant-replies/**` except `desktop/**`) | D step 0 joined | T2 | 0 | ≤150 calls, ≤400k tokens, ≤5 h | **1. Eval v3.0** (Q8): answer keys for the decomposition fields and units, and candidates scored against FoilReq hard bounds. Each is red first on a planted wrong reply.<br>**2. Sampling** (H10): ≥ 5 samples per item with a 4-of-5 threshold. 4-of-5 passes and 3-of-5 fails, and the loopback counts 5 distinct requests.<br>**3. Cases** (H8): eval-13 (guided CAD edit) and eval-14 (contextual Q&A) are ported to 4.3. Add an explanation-step case, and one eval case per FR-038 loop step (goal, candidate, CAD edit, re-analysis, optimize seed).<br>**4. Pinned replay** (H6, H10):<ul><li>Each pinned reply records its origin: provider, model, date and raw hash for a recorded reply, or `authored` for a hand-written one.</li><li>Authored replies never mint a receipt.</li><li>The replay set includes one recorded or authored weak set that scores below threshold.</li><li>Replay runs in CI under a handler that throws on any non-loopback host.</li></ul>**5. Live runs** (H10):<ul><li>The cost is shown before a live run (CLI and settings).</li><li>`assistant eval --live` runs only with a key in the OS credential store, else a named SKIP.</li><li>With a key-shaped env var set, the named SKIP still prints.</li></ul>**6. Receipts:** guided features require a v3 receipt, and a v2 receipt keeps v2 features (a check for each).<br>**7. Settings:** cost per task is shown (FR-043 part 1), and the tooltip preference is persisted through the step-0 field (Q5).<br>**8. Gates:** Core, Analysis and Cli green; SKIP counts ≤ main's, each new SKIP named; `--theme-evidence` startup checks and `run-verify-gates.py` pass; red-first proof for every check is a commit where the test is red before the implementation commit, logged in the proof folder (H10). | claude Agent: enforcing |

**Who rules:** `claude-nextwaves-owner`.

**Seams:**
- E → D: a Core contract change after step 0 is a request. D resolves it, and the owner joins it before E rebases.
- F → D: same.
- E ↔ F: the settings store's tooltip preference is F's. E reads it through the store's API, so E has no edit there.

**Serial spine:**
- D step 0 (contracts) before E and F: a decision edge (GO5b).
- Joins in the order D, F, E. E is widest and rebases last.
- The full Desktop runs happen in quiet windows only (the round-1 rule; G9).

**Struck:**
- **Porting the branch with a merge:** 14 hunks, and 4.2 semantics.
- **A separate controller-split track:** W3 comes after the done condition. E extracts only the assistant component.
- **A live-provider eval as the certification:** there may be no key. Pinned replies certify, and live runs are a named SKIP (Q7).

### Track C2 (continues C from `docs/proof/w6a-valid-case/HANDOFF.md`)
C2 runs the C row unchanged, on the same branch, in a fresh context. It also owns the C-path lines of `tools/windows-only-allowlist.txt`, and removes them when `SetupOs.MacOs` is gone. C2 runs beside round 2 (D, then E); the fan-out cap is 3 live tracks. **The meshing route** (the C row's fallback is infeasible by the CFD lens) is a decision request after a pipeline run id exists. The options are in HANDOFF.md, plus any the lens adds.

## Gate record

**Round 2 Test Architect** (Adversary), 2026-12-09: **BLOCK** until H1-H10 were written into the D, E and F cells. This revision does that, and H8's FR-038 items were added to scope, not deferred.

**Blockers:**
- **H1:** the story ids did not exist in the spec.
- **H2:** the expected values were computed by the code under test.
- **H3:** the chord mutant was equivalent on a flat-tip fixture.
- **H8:** FR-038 had been partly dropped with no ruling.

**Majors:**
- **H4:** a bytes tautology.
- **H5:** a silent scaler would pass.
- **H6:** self-written pinned replies.
- **H7:** a partial-class line count, any-colour pixels, a trivial lockout.
- **H9:** a private `LoopbackServer`, and fixture ownership.
- **H10:** 4-of-5, no-network and env-var oracles; the latency figures; the red-first evidence path.

**Round 2 residual risk:**
- CI does not run Desktop, so story certificates are local Release runs.
- Pinned replies certify the Tier-0 path, not the model's language-to-op mapping, which waits on a live key.
- FR-016 branch retirement stays an operator step.
**Test Architect** (Adversary), 2026-12-09: **BLOCK** until G1-G10 were in the cells word for word (done in this revision). After that, the veto waits on each track's Proof Pack.

**Blockers:**
- **G1 (Verified):** no STL is staged and `ObservedMeshMetrics` is never set. Every pipeline run stops at `MESH-GATE-FAIL`.
- **G2 (Verified):** the valid-case oracles could pass on wrong geometry, on an unconverged run, or with any deviation.
- **G3 (Verified):** the fallback contradicted the code: wall functions are refused, the band is 30-100, and SPIKE-03 measured Gmsh.
- **G4 (Verified):** the cancel, orphan, escalation, RSS and Backend fields are stubs.
- **G5 (Verified):** a SKIP reads as green under `dotnet test`.
- **G6 (Verified):** the scan was case-sensitive, `Styles.axaml` had no owner, and `Meta` is also the Windows key.

**Majors:**
- **G7:** a preview is a string, so 'committed = preview' needs a byte oracle.
- **G8:** synthetic input events and launch-only smokes.
- **G9:** the quiet window must cover builds and tests, not only solves.
- **G10:** UIA must be read out of process, and the GPU arms must be compared at equal results.

**Residual risk:**
- Cross-architecture bytes (x64 vs ARM64) stay unproven until the first CI run.
- The snappyHexMesh route has never been measured on the AR 8 wing.
- The Desktop suite does not run on hosted runners.
- Wall-function physics needs the CFD lens's review.
- The `Meta` key semantics apply in more files than `SectionCanvas.cs`.

## Planned vs actual

### Round 1 (W0 joined and pushed 2026-12-09, origin/main 2d79d95d; C handed off)

| track | planned | actual | evidence |
|---|---|---|---|
| A. W0 Windows only | ≤160 calls, ≤5 h | about 160 calls over 3 resumes; joined at df3ff61d | scan 242 unlisted → 0; Core SKIP 7 → 3 (the `MacStore_*` lines); RIDs win-x64/win-arm64, both publishes start; FR-019 rule (Ruling 312), one check per 2D view red first; Rulings 312, 313 |
| B. W0 honest and accessible | ≤140 calls, ≤5 h | 140 + 60 (Ruling 314) + three small fix resumes (7, 6, 19 calls); joined at 7b926c26 and 10d39f24 | FR-002 planner commits the preview bytes (mutant killed); out-of-process UIA rail and pill; FR-005 3.43/4.27; FR-021; FR-013 reason; FR-028 `check-adr-status.py` (ADR-0002 left in-review: no ruling accepts it); 3 defect classes |
| C. W6 groundwork | ≤220 calls, ≤7 h | 160 calls and about 363k tokens, handed off at the ceiling in the quiet window (fc84bedf, unbuilt work in progress) | ADR-0014 accepted, ADR-0012 superseded; six substrate checks red on main; the CFD lens band set before any run; hand meshes predict a layer-gate failure (HANDOFF.md) |

**Integrated at the A join:**

| project | passed | failed | skipped |
|---|---|---|---|
| Desktop | 1,086 | 0 | 1 |
| Core | 1,103 | 0 | 3 |
| Analysis | 383 | 0 | 1 |
| Cli | 51 | 0 | 1 |

Readiness was 104/0, and 10 of 10 verify gates passed.

**What went wrong at the joins, as classes, not instances:**
1. **A guard that only the join runs.** Three times a track's targeted evidence missed one:
   - the harness startup `SelfLaunchTests`;
   - `verify-portable-text-io.py`;
   - an un-run suite flag (`--views`).

   The control: a track's "ready" now requires `--theme-evidence` (the startup self-checks) and `run-verify-gates.py`. A track that removes code also diffs the PASS name list of every suite flag against main's ring log.
2. **A count read after the event.** This was a pre-existing race in track AC's check, and it was fixed (B, 729f98cf).
3. **The leader lapsed between joins.** The join script now renews or reclaims the lease itself.

**Which parallelism justifications paid:**
- **A ∥ B:** independent files, and both finished within about 1 h of each other. It paid.
- **C ∥ (A, B):** C's machine time was cut short by the quiet window, which held for about 2.5 h because three joins went red in turn. C's solves did not overlap any join, so isolation held. The wall-time saving was partial.


### Host reboot and resume (2026-12-09)

- **What stopped.** The host rebooted at about 07:30Z. That killed the owner session, its leader renew loop (the lease lapsed for 6.4 h) and two tracks: C4, whose three Gmsh reruns had all finished and failed R1-R5, and E2, with about 320 lines uncommitted. One decision request (C4's) passed its deadline unruled.
- **The resume** (a new owner session, the same seat):
  - the lease was reclaimed at epoch 47;
  - Ruling 317 was issued with the rerun results;
  - C5 (fallback d, the 2D-section case) and E3 (E2's work, committed first) were dispatched;
  - forensic review rev2 baselined the state.
- **Main was red in CI for three pushes** (a guard that only CI ran, DC-TBD-CI-ONLY-GUARD), fixed at 254ccf75.
- **Join mechanics, added:** the join script refuses to start while the latest main CI run is red or still running (FR-050). The owner reads each push's CI conclusion before the next join.
- **Worktrees:** 8 removed and 20 orphaned skeletons deleted. Left: E3 and C5.

## Round 3 - W6 product path (planned 2026-12-09, after E3 joined at 8f1d4ddd)

**Inputs:**
- Ruling 310 D6 and D7: the valid case must run "from the product", and the product-path wiring follows W4.
- Ruling 317: the valid case is the 2D-section case.
- Track C's branch: the 2D emitter (`cfd-run emit --section`), the v2512 harvester, and run f2ced503 inside the lens band.
- FR-009: `RunWorkspaceView.axaml.cs:454` refuses to run unless a test sets `SubstrateOverride`; no product path builds `LocalCfdRunSubstrate`.

**Serial spine:** C6 joins first, then R dispatches from that main. E4 runs beside R; their files are disjoint except two. `DESIGN.md` copy rows go to separate id ranges: E4 holds COPY-994..1021, and R takes the next free id after the E4 join (`check-copy-ids.py` refuses a duplicate). `Desktop/Assistant` stays E4's until E4 joins, so R does item 3 only after merging main after the E4 join.

| track | owns | depends on | tier | exit evidence |
|---|---|---|---|---|
| **R. Run from the product** (`feat/w6d-run-from-product`) | `Desktop/Run/**`, the substrate factory in Analysis, `Desktop/Assistant` for the FR-038 CFD step only, the Run-area Desktop checks | C joined | T2 | **1. FR-009:**<ul><li>On a host where the solver setup qualifies the distro, Run builds the production `LocalCfdRunSubstrate` (no test hook). Run produces a sealed run record end to end on the product path for the 2D-section case.</li><li>Otherwise the area says, in plain words, why it cannot run. A Desktop check covers each branch, red first, with a stub substrate.</li></ul>**2. A live run from the Desktop:** one run launched through the real Run button in this distro. The record passes R1-R5, converges, and shows Cl and Cd with the deviation from the reference and the lens label ("2D section case ... Not the wing"). The check is a named SKIP without `CFDW_LIVE_WSL_SMOKE=1` (FR-056). The proof quotes the run id.<br>**3. FR-038's CFD step** (Ruling 311 Q10): after re-analysis, the guided loop offers "Run a CFD check" on the current candidate, and its result returns to the loop with its label. A Desktop check plus an eval case, red first.<br>**4. Gates:** `TRACK-READY ok`; a PASS-name diff with nothing lost; the CFD lens reviews the Desktop labels. |

### Round 3 planned vs actual (2026-12-09, owner session after the reboot)

**Joined and pushed, in order:**

| join | main | what it brought |
|---|---|---|
| C3-C6 | e5b77e0b | The 2D-section valid case through local OpenFOAM. Run f2ced503 passes R1-R5, converges, and lands Cl −0.06 % and Cd +1.31 % against XFOIL. |
| E4 | fc5b10d8 | Guided section overlay, focus for the Ask texts, COPY-994..1022 |
| R | cc0388b4 | FR-009 closed: the Run button runs the 2D-section case (live run 694fec06 inside the lens band). Ruling 320. |
| R2 | 1d6f7cdd | The guided loop's "Run a CFD check" uses the Run area's one runner (live run 1fae71cd). Ruling 321. |
| E5-E8 | 923f43d5 | The live-region class: focus moves, native live regions, the lint, an empty PENDING. Rulings 319, 322, 323. |
| E9 | 347f6020 | The announcer raises a UIA Notification from the window root, which a cold reader receives. Ruling 324. |
| E10 | 05f49c1e | Plan tracing strip, one activityId per region, 61 of 61 cold rows heard. Rulings 325-326. |

**Planned against actual:**

- **R and E5 were planned as the last two tracks. It took eight.** Two E joins were backed out after their rings found real defects:
  - E5: a silent Ask answer, 1 run in 3 alone.
  - E6: a source lint hit, a test reader that quit early under load, and a probe suite past its child limit.
- **Before E9, the screen-reader claim rested on the project's own UIA listener.** That listener walks the window first. E8 measured that a real reader never reached the overlay announcer. The ux lens held its veto until a window-root channel was measured cold (E9, E10).
- **The ring's starvation was measured and fixed (FR-060, 98a566b6).** It had cost about 30 minutes of reruns:
  - Core now runs with `DOTNET_PROCESSOR_COUNT` set to the half Desktop does not use.
  - Held p95 in the ring went from 23-29 ms to 6-9 ms over 5 passes.
  - The serial-tail probe parts added about 240 s to the ring.
- **CI went red once:** `Path.read_text(newline=)` is a Python 3.13 API, and CI runs 3.12. Fixed at 81a333b4; FR-061.

**Stop condition (Ruling 310):**

- **W6:** met. Two product paths reach local OpenFOAM: the Run area and the guided loop.
- **W4:** met apart from one person's step. A person must do the five-minute Narrator listen, steps A-C in `docs/proof/w4-reader-notification/HANDOFF.md`, and record what was spoken. Narrator keeps no speech log, so no agent can do it.

**Open for the operator:**

- the Narrator listen;
- FR-057: no 3D meshing route passes at the sharp trailing edge, so the valid case is the 2D section, not the wing (Ruling 317);
- FR-061: a local Python 3.12 gate;
- the review's residual Minors and Nits, listed in `docs/proof/w4-reader-close/README.md`.

