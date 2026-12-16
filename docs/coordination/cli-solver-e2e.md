---
id: coordination-cli-solver-e2e
title: "Coordination plan - Studio CLI and 3D solver, end to end"
type: plan
status: accepted
owner: "@claude-e2e-coordinator"
tags: [coordination, worktrees, parallelism, studio, cfd]
links:
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: proposal-solve-sweeps-and-optimization, rel: implements }
review-by: "2027-01-15"
summary: >-
  Inventory of every open step to make the Studio command line and the OpenFOAM 3D wing solve feature complete, and the division of
  that work into five tracks under a Fable Owner and an Opus coordinator, with the one solver computer as the serial resource.
---

# Coordination plan: Studio CLI and 3D solver, end to end

**Goal (user, 2026-12-15).** The whole Studio command line and the solver work end to end: describe a foil, edit it, `/solve` it, see
the flow, read the verdict, take a next action, from the Desktop and from the console CLI.

**Seats.**
- **Owner:** Fable, session `fable-e2e-owner`. Rules decision requests into `docs/notes/rulings.md` (Ruling 333 onwards).
- **Coordinator:** Opus, session `claude-e2e-coordinator`. Holds the leader ref, joins the tracks and owns the solver computer's queue.
- **Executors:** Opus or Sonnet, one per track, each in its own worktree.

**User decisions this plan carries (2026-12-15):**
- The optimizer's default cruise point is 18 kn.
- The 10 stray run folders are deleted, and the tooling cleans up after itself from now on.
- The base speed range is 8 to 25 kn. A designer can ask for a run above 25 kn, but only as a stated experiment.
- Accuracy below 8 kn is not a target.
- Work runs with as few human stops as possible.

**Not in scope:**
- Accessibility (Ruling 327 D1).
- Accuracy below 8 kn.
- The coordination-process rows FR-050 to FR-059.
- The SU2 path (FR-067: no live path).
- The adjoint optimizer (proposal step 3).

## Inventory

Every open step found on 2026-12-15. The inventory comes from:
- the spec-against-code survey of `docs/specs/cli-centric-cfd-studio.md` (35 items, 32 opened in the code);
- the open rows of `docs/backlog/forensic-review-rev2.md`;
- `docs/proposals/solve-sweeps-and-optimization.md`.

**Status values:**
- **done**: on main now.
- **W1** or **W2**: scheduled in the wave named.
- **deferred**: needs a ruling, with the reason given.

| # | step | source | where | track | status |
|---|---|---|---|---|---|
| 1 | Default cruise point 18 kn (9.26 m/s) | user | `OptimizationValidator.cs:130` | spine | done (this commit) |
| 2 | Delete the 10 stray run folders (9.9 GB) | user | `%LOCALAPPDATA%\CFD Workbench\cfd-runs` | spine | done 2026-12-15 |
| 3 | Base range 8-25 kn; above 25 kn only as a stated experiment, with its call-out | user | `StudioSolvePlan.cs:24,77-82` (warns outside 6-30 today), `StudioOrchestrator` | T1 | W1 |
| 4 | Tests leave no run folder behind, and the suite fails if one appears | user, FR-080 | `tools/run-tests.sh`, live checks | T2a | W1 |
| 5 | Run-folder retention in the product, by Ruling 333 D6: heavy files only, the record, logs and bundle kept | FR-080 | `CfdRunSubstrateFactory.cs:92-107` (`simplify:` marker) | T2a | W1 |
| 6 | Multi-point `/solve` is real: up to 3 stated speeds and trims, not 0.72x and 1.15x of one | US-5, P3 | `StudioOrchestrator.cs:430-482` | T1 | W1 |
| 7 | A solved study shows each point, picks a point, and keeps each point's RunId and bundle in P4 | US-5, P4 | `StudioWorkspaceView.axaml.cs:3962, 4065-4074` | T1 | W1 |
| 8 | The flow is written with its run and brought back when the foil reopens | FR-090, P5 | `FlowArtifactExtractor.WriteBundle` (never called), project open | T1 | W1 |
| 9 | No wing solve on the window's thread | FR-089 | `NotebookWorkspaceView.GetOrSolveSpanwiseLoading`, `StudioSolvePlan.From` | T1 | W1 |
| 10 | Clicking a flow hotspot opens a tooltip with its FoilDSL station and stages (does not run) an `/edit` | US-7c, UX-STU-5 | `StudioWorkspaceView.axaml.cs:3232-3238`, pins `FlowArtifactExtractor.cs:477-514` | T1 + T4 seam | W1 |
| 11 | Verdict next actions stage the command instead of running it; `/solve` copy says about two hours a point | US-8a | `StudioWorkspaceView.axaml.cs:4540`, `StudioProofAndNarrative.cs:426` | T1 | W1 |
| 12 | The console CLI solves: `studio cmd "/solve ..."` runs the plan (it prints "queued" today) and writes the flow bundle, through T1's plan runner and bundle writer | spec A6, US-1b | `StudioSlashCommandParser.cs:629-634`, `StudioVerb.cs` | T2b | W1, after T1 joins |
| 13 | Streamlines and the tip-vortex core come from the OpenFOAM velocity field (a horseshoe-vortex model today) | US-7a | `FlowArtifactExtractor.cs:142-144` | T4 | W1 |
| 14 | 2D CFD against local -Cp(x/c) plot at the slice | US-7a | none (searched) | T4 | W1 |
| 15 | Live residual and Cl/Cd curves, and the "Live, in progress" label, while solving | US-6a | `StudioInSituStreamer.cs`, side pane | T4 + T1 seam | W1 |
| 16 | Table view shows the plotted values with exact parity; P5 checks parity and the summary's numerals | US-8b, P5 | `StudioWorkspaceView.axaml.cs:4370-4453`, `:4073` | T4 (data), T1 (gate) | W2 |
| 17 | Section drag over the whole speed range and the tip's chords, checked against 2D | FR-091 | `NeuralFoilPolarSource` (Re 2e5-1e6) | T3 | W1 |
| 18 | Bending limit on by default; one angle limit shared by optimizer and `/solve` (14 vs 10 deg) | proposal step 0 | `Optimization/*` | T3 | W1 |
| 19 | Stall model: a sourced maximum lift per section, so a stall margin binds | FR-092 | `Labels.ClMaxLimit`, optimizer | T3 | W1 |
| 20 | 3D runs at 8 deg / 10 kn and 6 deg / 25 kn, judged by the gate (the backlog row says "8 knots and 8 degrees"; T5 runs 8 deg at 10 kn, the load-holding angle the proposal names, and says why in the row) | FR-084 | proof runs | T5 | W1 |
| 21 | 25 kn at 25 C on the thin cell: does p95 stay under 1? | FR-082 | proof run | T5 | W1 |
| 22 | Grid uncertainty of the current wing case (three meshes, the standard first cell; the thin first cell used above 25 kn has no grid study, Ruling 338) | FR-086 | proof runs (about 14.5 h, estimated) | T5 | W1 |
| 23 | Wing case asks for 16 ranks on any machine | FR-079 | `StructuredCase.Ranks` | T2a | W1 |
| 24 | A run records how its y+ p95 was measured | FR-072 | gate record, CLI output | T2a | W1 |
| 25 | Sweep: study record, queue (pause, resume, skip done), `/solve sweep`, speed curves | proposal step 1 | new; Studio | T1 (W2) | W2 |
| 26 | Does the fast method rank wings as 3D does? 12 runs, about 20 h | proposal step 2a | solver queue | T5 (W2) | W2 |
| 27 | `/solve optimize` with the 3D check | proposal step 2b | new | decided after 26 | deferred (needs 26's number) |
| 28 | CFD-backed `r_a` vs `r_b` compare at locked scale | US-8b | `/compare` geometry only | T1 (W2) | W2 |
| 29 | P1 met only with tensions resolved or flagged; P2 only after sizing ran | P1, P2 | `StudioWorkspaceView.axaml.cs:2913, 2966` | T1 (W2) | W2 |
| 30 | Collapsible receipts under 36 px, revisable answered questions, provenance tooltip | UX-STU-1/3/4 | Studio surface | T1 (W2) | W2 |
| 31 | Closed (capped) tip in the structured mesher | FR-078 | `StructuredWingMesh.cs:236` | W2 track | W2 |
| 32 | Wings that fail the mesh gate on non-orthogonality (23/32 thin, 28/32 standard) | FR-083 | `StructuredWingMesh.cs` | W2, after 22 | W2 |
| 33 | Section cases and the other meshers cap the non-orthogonal correction | FR-085 | `BuildFvSchemes` | T5 (W2) | W2 |
| 34 | Resumed run gets no post-solve y+ gate | FR-071 | `ResumeFromCheckpointAsync` | T2 (W2) | W2 (no surface offers Resume) |
| 35 | Analysis record beside a recovery draft is not unsaved work | FR-081 | `WorkbenchController.IsDirty` | T1 (W2) | W2 |
| 36 | Desktop drag check can fail by chance; pane-refresh check beside other work | FR-087, FR-073 | Desktop tests | T2a | W1 |
| 37 | GPU pressure arm ("not connected to Studio yet") | US-5 | `StudioSolvePlan.cs:42-43` | none | deferred, Owner to rule |
| 38 | Ng et al. 2024 beam fixture (needs digitized external data) | US-3 | `StiffnessSizingTests` | none | deferred, Owner to rule (Ruling 330 lists it post-MVP) |
| 39 | TE chordwise spacing study (2D pair) | FR-065 | 2D runs | T5 (W2) | W2 |

## Layer state

Measured 2026-12-15, `coord-core.py doctor`:

| check | result | meaning |
|---|---|---|
| registry | ok, 7 patterns | `.agents/artifacts.yml` is read |
| merge driver | effective: coord-regen, coord-register and defect-register are declared and registered | `derived` and `register` files merge without a human |
| regeneration | 2 artifacts owed (`docs/audit/audit-data.js`, `docs/docs-index.js`) | regenerated in the spine commit, before any track starts |
| leader | EXPIRED (epoch 49, was claude-nextwaves-owner) | the coordinator pins itself first |
| heartbeat | 1 stale session, 0 live | no other agent is writing |
| requests | 102, 0 open | nothing pending |
| lease overlap | none | — |
| doorbells (pack-doctor) | not recorded | tracks are reached through the Agent tool's own messages, not mail doorbells |

The layer is installed **once, in the primary checkout**. Each track's worktree **inherits** it; a track runs `coord doctor` in its tree to read it, and never runs `coord install`.

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/docs-index.js` | derived | `docs-graph.py derive` (run 2026-12-15) | none |
| `docs/audit/audit-data.js`, `docs/audit/index.html` | derived | `audit-log.py render` | none |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | union merge | none |
| `docs/*/*.html` renders of a Markdown node | derived (by convention) | `render-markdown.py <md>` | none: re-render at join |
| `docs/backlog/forensic-review-rev2.md` | authored, shared | coordinator only | **tracks do not edit it**; each reports its row text in its exit message and the coordinator writes it at join |
| `docs/lessons/defect-classes.md` | authored, shared | coordinator only | same rule as the backlog |
| `docs/notes/rulings.md` | authored, Owner | coordinator writes the Owner's ruling | the Owner's text only |
| `DESIGN.md` | authored, shared by copy rows | each track adds rows **only in its copy-id range**, and only after the row its range starts at | joint guard below |
| `tests/CfdWorkbench.Desktop.Tests/GroupDragTests.cs` (`ReviewedSettleOnlyNotes`) | authored constant that counts a scan | coordinator recounts at join | joint guard below |
| everything else | authored | one owner per file (Tracks) | — |

**Shared guards (GO14a):**
- **`check-copy-ids.py` (in `tools/check-docs.py`).**
  - Scope: `DESIGN.md` and every `// COPY-nnnn` in `src/**/*.cs`, recursive. A copy id must be unique and must have its DESIGN.md row.
  - Ranges: T1 COPY-1100 to 1139, T2 1140 to 1159, T3 1160 to 1179, T4 1180 to 1199. T5 adds no copy.
  - The ranges do not overlap, so every track can satisfy the guard on its own, and the joined tree satisfies it too.
- **`SettleWait_SourceScan` (`--controller-shell`).**
  - Root: `tests/CfdWorkbench.Desktop.Tests/*.cs`, not recursive into `bin`/`obj`.
  - Token: `// settle-only:`. The count must equal `ReviewedSettleOnlyNotes`, which is 177 at 770fded3.
  - A track that adds notes raises the constant by its own count and says so in its exit message. At each join the coordinator sets it to the recount, so a sum, not a conflict.
- **`HarnessTests` "a check name printed more than once".** Root: every harness's output.
  - A SKIP line outside `Check` must be guarded with `DesktopChecks.FirstPartOrWhole` (DC lesson 2026-12-14).
  - Every track follows this, and nothing loosens the guard.
- **Real-solver guard (`NoRealSolverFactory`, CFD-TEST-REAL-SOLVER).**
  - Desktop tests run with a factory that refuses to start a real solve unless `CFDW_LIVE_WSL_*`=1.
  - T2 widens the cleanup but does not weaken this guard. T1 and T4 tests that confirm a solve use a stub factory.

## Tracks

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **T1 studio-loop** (Opus) | `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs`, `StudioOrchestrator.cs`; `src/CfdWorkbench.Core/Studio/StudioSlashCommandParser.cs` (except the console `/solve` branch, T2's seam), `StudioProofAndNarrative.cs`; `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml(.cs)`, `StudioCopy.cs`; `src/CfdWorkbench.Desktop/WorkbenchController.cs`; `NotebookWorkspaceView*`; project open/save for the flow (`ProjectStore`-side files it names in its first message); Studio tests (`StudioSolveTests.cs`, `StudioDesktopTests.cs`, `StudioSolvePlanTests.cs`, `StudioCoreTests.cs`); DESIGN.md COPY-1100..1139 | spine commit | T2 | 1 | 400 tool calls, 8 h | Items 3, 6-11 each with a named check that failed first. Core, Analysis and Cli harnesses and the Studio Desktop suite flags (`--studio-desktop`, `CFD_TEST_ONLY=...`) green in its tree; never the full suite there. A stubbed 3-point `/solve` shows 3 points and keeps 3 RunIds. Reopening a solved foil shows its flow. `/solve` at 28 kn without `--experiment` is refused by name, and with it shows the call-out before confirmation (D1). If it reaches 300 tool calls with items open, it joins what is proven and hands the rest back. | Claude Code Agent, `isolation: worktree`, model opus |
| **T2a run-infra** (Sonnet) | `src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs` and a new retention file beside it; `StructuredCase` rank count (FR-079); y+ p95 basis (FR-072) in the gate record and `CfdWorkbench.Cli` output; `tools/run-tests.sh`; `tests/CfdWorkbench.Desktop.Tests/RunFromProductTests.cs`; the FR-087 drag check and FR-073 check files; DESIGN.md COPY-1140..1149 | spine commit | T2 | 1 | 250 tool calls, 5 h | Retention and cleanup checks run on an **injected temporary runs root**; no test deletes under the real `%LOCALAPPDATA%` root. `run-tests.sh` compares the real root before and after and fails when a test left a folder, shown red, then green. Retention removes the mesh and field directories only, keeps the record, logs and flow bundle, keeps the newest 3 per wing, any running case and any unfinished study, and trims above 20 GB oldest first at the start of a run, stating the size freed (D6). Rank count read from the distro, refused in plain words when short. p95 basis visible in `cfd-run` JSON. FR-087/FR-073: the cause named and removed (a longer wait or a retry alone is not a fix), and the check's margin recorded at three join runs. Core, Analysis, Cli and the touched Desktop suite flags green; never the full suite in the tree. | Agent, worktree, model sonnet |
| **T2b console-solve** (Sonnet) | `src/CfdWorkbench.Cli/StudioVerb.cs`; the console `/solve` branch of `StudioSlashCommandParser.cs` (lines 629-634 at 770fded3); Cli tests; DESIGN.md COPY-1150..1159 | **T1 joined** (it calls T1's plan runner and T1's single bundle writer; no second copy) | T2 | 1 | 150 tool calls, 3 h | `studio cmd "/solve confirm"` runs a stubbed plan end to end through T1's runner and writes a bundle through T1's writer; a check proves no second runner exists. Cli and Core harnesses green. The live CLI point is order step 6, not this track's evidence. | Agent, worktree, model sonnet |
| **T3 fast-optimizer** (Opus) | `src/CfdWorkbench.Analysis/Optimization/*` (not `OptimizationValidator.cs:125-132`, which the spine sets), `NeuralFoilPolarSource*`, section-polar data files, stall source data; Analysis optimization tests; DESIGN.md COPY-1160..1179 | spine commit | T2 | 1 | 300 tool calls, 6 h | Default new wing ranks with section drag on every strip at 6.5 and 9.26 m/s. Its **first message** names the source and uncertainty of the maximum lift, the 2D reference and the tolerance, before any comparison; if no sourced maximum lift exists for these sections at these Reynolds numbers it says so and the stall margin stays refused. Section drag beyond Re 1e6 checked against that reference within that tolerance; any new 2D CFD run is queued through T5. Bending limit on by default. A stall margin binds on a sourced CLmax. One angle limit in both paths: T3 reads `StudioSolvePlan.MaxHoldAlphaDeg` (10 deg) and T1 does not move it. Each check failed first. | Agent, worktree, model opus |
| **T4 flow-fidelity** (Opus) | Input: the kept converged 30 kn run 8c31ebd5, reconstructed time `936` with `U`, `p`, `wallShearStress`, `yPlus`, at `D:\Projects\CFD-Workbench\.tmp-cfd\range30\sp30\runs\runs\1cab21094deda66d41c439af12b181b8eb6c31f366d8211193dbab4913bb4ece` (read-only; outside git, so give the absolute path). Owns `src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs`, `StudioInSituStreamer.cs`; WSL-side reduction scripts under `cases/` that the extractor runs (not `cases/tools/foam-dict-lint.py`); `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs`; new controls for the -Cp(x/c) plot and live curves (new files); extractor and viewport tests; DESIGN.md COPY-1180..1199 | spine commit | T2 | 1 | 400 tool calls, 8 h | A fixture with a known analytic field: the traced streamline matches within a tolerance stated first. On run 8c31ebd5: streamlines traced through the OpenFOAM U field, and the Q core from the field. The horseshoe model is deleted (D5); where U is missing no streamline or core is drawn and the pane says why, shown by a check. A stubbed log tail drives the live-curve control, and its label reads "Live, in progress" until the gate passes (item 15). The -Cp(x/c) plot shows CFD and local at the slice. The bundle stays at or under 35 MB. New controls are mounted through T1's seam. | Agent, worktree, model opus |
| **T5 cfd-validation** (Opus) | `docs/proof/fr084-*`, `docs/proof/fr082-*`, `docs/proof/fr086-*` (new folders); scripts in them; **the solver computer's run queue**, by lease from the coordinator | spine commit; each run takes the machine lease from the coordinator and yields at every run boundary when a join waits | T2 | 1 run at a time | 15 solves, 72 h wall (run times beside builds are upper values and never feed product copy), 200 tool calls | Each run's id, gate result, y+ p95/max, Cl, Cd and label in a proof README, all measured. FR-084: two runs judged by the gate. FR-082: one run at 25 C. Its scripts skip a case that already has a result, so a dead session loses no solve. FR-086: the pass rule and the order treatment are written in the README **before** the runs; three meshes and a GCI with its stated order. Backlog row text for each, sent to the coordinator. | Agent, worktree, model opus (CFD judgement), background |

**Harness capability (what was checked here):**
- The Claude Code Agent tool with `isolation: worktree` and per-agent models is **observed**: used for waves in this repo (memory, 2026-10-22 onwards).
- Its edit boundary is **enforcing** only from spike S5. That spike pinned no version, so it is **not re-qualified** for this version.
- The commit floor enforces in every case.
- Copilot, AGY swarm and mail doorbells are **unsupported** here, since none was exercised this session.

**Who rules:** every track sends decision requests to the coordinator. The coordinator relays them to the Owner session `fable-e2e-owner`, which rules into `docs/notes/rulings.md`. Leader epoch: the one `coord leader pin claude-e2e-coordinator` returns (order step 2).

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| Spine commit: cruise 18 kn, this plan, regenerated owed files, Ruling 333 | every track branches from it (GO5(a) data edge) | coordinator |
| The solver computer (16 ranks, one 3D solve at a time, about 2 h each) | an exclusive resource (GO5(c)). Two solves, or a solve beside the full suite, starve each other (FR-073). | coordinator's lease; T5 runs; other tracks queue a run through T5 |
| The full suite (`run-tests.sh`) at each join | it must run alone (FR-073); it clears `.tmp-tests` | coordinator, between T5's runs |
| Backlog, lessons and rulings text | one shared authored file each | coordinator, at join |
| The 8-25 kn rule's wording (item 3) | a vocabulary change that T1's copy and T5's proof READMEs both quote | Owner rules (D1) before T1 writes copy |
| Wave 2 (items 25-35) | T1's multi-point record and T4's bundle fix the shapes sweeps and compare build on (GO5(b)) | after the W1 joins |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| T2b -> T1 | T2b edits the console `/solve` branch of `StudioSlashCommandParser.cs` (629-634) only, after T1 joined | pre-granted: the branch is T2b's, the rest of the file is T1's |
| T4 -> T1 | mount the -Cp(x/c) plot and the live-curve control in the Studio side pane (a few lines in `StudioWorkspaceView.axaml`) | T4 delivers the controls with a public API. T1 mounts them, or the coordinator does at join. |
| T4 -> T1 | hotspot pins carry a FoilDSL station (eta) and a suggested `/edit`, not `/slice` | T4 changes the pin record in `FlowArtifactExtractor`; T1 renders the tooltip and stages |
| T1 -> T2a | the bundle survives trimming | D6: trimming removes the mesh and field directories only; T1 writes the bundle inside the run folder, outside them |
| T3 -> T5 | any new 2D CFD reference run | queued with T5 through the coordinator |
| T1, T2b -> T5 | a live proof run (T1: a 3-point Studio solve; T2b: one CLI point) | queued with T5 after their code joins; coordinator orders the queue |
| any -> Owner | decision requests | through the coordinator |

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| Separate Studio Desktop surface track (split from T1) | it would share `StudioWorkspaceView.axaml.cs` (about 4 500 lines) with T1. That fails the coupling test, and each change to the plan would ask for a seam. |
| A CLI track in parallel with T1 | the console `/solve` must call T1's runner and writer (Ruling 333 change 2), a data edge. It survives as T2b, which starts after T1 joins, so it costs no parallel context. |
| FR-078 closed-tip mesher in W1 | it changes `StructuredWingMesh.cs` while T5 measures that mesh. A mesh change mid-study voids FR-086 (decision edge). Moved to W2, after item 22. |
| Sweep (item 25) in W1 | needs T1's multi-point record (data edge) |
| Process rows FR-050 to FR-059 | not CLI or solver |

**Cost.** Five parallel tracks (T2b runs later, alone) cost roughly 15x the tokens of one session (GO6). What each track buys:
- **T5:** machine time. Days of solves run while the code tracks work.
- **T1, T2a, T3, T4:** genuine independence (separate files, no decision edge after D1) and context hygiene. T1's surface alone fills one context.
- **One session** would serialize about 30 hours of agent work behind 72 hours of solves.

## Decision requests for the Owner (before dispatch)

Ruled 2026-12-15 as **Ruling 333** (`docs/notes/rulings.md`): the plan accepted with seven changes, all applied above. D1 adopted with `--experiment` as the only switch (words may stage it, never set it); the call-out shown before confirmation; below 6 or above 30 kn refused, 30 provisional. D2 adopted, the 30/50/20 weights provisional and shown. D3, D4 adopted. D5 widened: the horseshoe model is deleted. D6 changed: retention removes heavy files only and keeps the record, logs and bundle; 3 cases and 20 GB provisional.

| id | question | coordinator's recommendation |
|---|---|---|
| D1 | Speed policy in `/solve` | 8 to 25 kn plain. 25 to 30 kn only when the designer says `experiment`, in the command (`/solve prepare 28kn --experiment`) or in words; the plan names the thinner wall layer and the mesh change at about 25.5 kn. Above 30 or below 6: refused, because no mesh was checked there. 6 to 8 kn: accepted with a note that accuracy below 8 kn is not a product target. |
| D2 | The sweep proposal's five questions | Take the proposal's recommendations: curve first; least relative drag at the held load with weights 30/50/20; area and twist first; at most 12 runs without a second confirmation; decide on 3D searches after step 2a. |
| D3 | GPU pressure arm | Keep the refusal, worded plainly; not in this goal (see `docs/coordination/openfoam-gpu-status-r220.md`). |
| D4 | Ng 2024 beam fixture | Deferred, as Ruling 330 says. The beam stays labelled a sizing estimate. |
| D5 | Streamlines where the U field is missing | Show none and say why; never a modelled field drawn as if computed. |
| D6 | Run-folder retention rule | Keep the newest 3 cases per wing and every case a saved record points to; show the total size; delete on the user's word or above 20 GB, oldest first, never a running case. |

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | Spine commit: cruise 18 kn, this plan (md and html), `coord regen`, push | minutes | every track branches from it |
| 2 | `coord leader pin claude-e2e-coordinator` | seconds | CO-L: one leader before any spawn |
| 3 | Owner (Fable) reviews this plan and rules D1-D6 as Ruling 333; coordinator records it and commits | one Owner turn | D1 fixes T1's copy; D6 fixes T2's rule |
| 4 | Dispatch T1, T2a, T3, T4 (worktrees from the ruling commit) and T5 (first run: FR-084 8 deg / 10 kn) | 5 agents | independent after the ruling |
| 4b | Dispatch T2b from main after T1 joins | 1 agent | data edge on T1's runner and writer |
| 5 | Join each track as it ends: diff its changed file names against its owned list (the edit boundary is not enforced; a file outside it is a seam request or is rejected), rebase on main, recount the settle-only constant, full Release suite alone between T5's runs (a chance Desktop failure is rerun alone before any test is edited), `check-docs.py`, push, CI | per join | downstream rebases |
| 6 | Queue T1's and T2's live proofs with T5 | about 8 h of solver time | needs their code on main |
| 7 | Wave 2 plan (items 25-35, 39) as an addendum to this plan; Owner rules; dispatch | — | needs W1's shapes |
| 8 | Close: planned against actual, memory, audit | — | — |

## Wave 2 addendum (2026-12-16)

W1 and its follow-ups are on main and CI-green: T1-T4, T1b-T4b, T2b, T5's proofs (FR-084, FR-082), T6 (distro name), T7 (runs path), T8 (setup refusals, Rulings 342-345), T9 (setup executor, Rulings 340, 346). Main for this addendum: 7b8f4d62. T5's live queue runs from it: the 3-point console solve, the Ruling 343 run at the limit, then FR-086 overnight (about 16 h with the flow samples).

**The serial edge that shapes Wave 2:** FR-086's README voids the study on any mesher change, so items 31 and 32 (FR-078, FR-083) and FR-082's thinner cell wait until FR-086 has read. Everything that does not touch `StructuredWingMesh.cs`, the case emitter or the gate thresholds can run beside the solves.

### Tracks

| track | items | owns (authored) | depends on | seat | tier | fan-out | budget | exit evidence |
|---|---|---|---|---|---|---|---|---|
| W2-S studio (two joins: S-a item 25 and its console path; S-b items 28, 16, 29, 30 and the 300 px pane check, from main after S-a) | 25 sweep (study record, queue with pause/resume/skip-done, `/solve sweep`, speed curves; Ruling 333 D2), 28 CFD-backed compare at locked scale, 29 P1/P2 gates, 30 collapsible receipts, revisable answers, provenance tooltip, 16 table parity | `src/CfdWorkbench.Analysis/Studio/**` (not `StudioSolvePlan.cs`'s speed rule), `src/CfdWorkbench.Desktop/Studio/**`, `StudioWorkspaceView*`, `src/CfdWorkbench.Cli/StudioVerb.cs`, `StudioSolveConsole.cs`; DESIGN.md COPY-1250 to 1289 | main 7b8f4d62 | Opus | T2 | 1 | 500 calls, 10 h | each item's checks red first; a 2-point sweep over a stub substrate end to end; live sweep queued with T5 after FR-086 |
| W2-R1 defects | FR-071 resumed-run y+ gate (CFD lens at its join), FR-081 IsDirty with a recovery draft, FR-114 write at the cap and name reconstructPar, FR-118 guided-check telemetry, FR-121 event gate reads comments | `src/CfdWorkbench.Analysis/CfdRun/**` (not the mesher or emitter numerics), `WorkbenchController.cs` IsDirty, `AssistantComponent.cs` RunCfdCheckAsync, `tools/check-event-subscribers.py`; DESIGN.md COPY-1310 to 1319 | main 7b8f4d62 | Sonnet | T1 | 0 | 250 calls, 5 h | checks red first per row; FR-114 a short live capped run in a lease window |
| W2-R2 setup and folder | FR-119 the setup window runs all remaining steps (Ruling 346 item 2), FR-117 a runs-folder choice in the app (Ruling 345 item 5) | `src/CfdWorkbench.Desktop/SolverSetup/**`, `src/CfdWorkbench.Desktop/Run/**`, the app settings store, the factory's root resolution; DESIGN.md COPY-1290 to 1309 | main 7b8f4d62 | Opus | T2 | 0 | 300 calls, 6 h | checks red first; the Security lens on combined consent (FR-119); a run staged in a chosen folder (FR-117) |
| W2-M mesher (after FR-086) | 31 FR-078 closed tip, 32 FR-083 non-orthogonality failures, FR-082 thinner first cell for warm water, 33 FR-085 capped correction elsewhere, 39 FR-065 TE spacing pair | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs`, the emitter's `BuildFvSchemes` | FR-086 read | Opus | T2 | 0 | set at dispatch | the mesh gate at the speed range's ends, live runs; a new FR-086-style grid note if the first cell changes |
| T5 queue (W2) | 26 does the fast method rank wings as 3D does (12 runs, about 20 h), W2-S's live sweep, W2-M's live runs | proof notes | FR-086 read; W2-S, W2-M joins | Opus | T1 | 0 | machine time | per-run gate, y+, label, Cl, Cd |

| W2-F FR-110 | section drag above Re 1e6 (authorised; Ruling 338 item 8): the deck change and its reason go to the CFD lens before any run | the polar source and its deck, the copy that states the validated range; DESIGN.md COPY-1320 to 1329 | main 7b8f4d62 | Opus | T2 | 0 | 150 calls, 4 h | the CFD lens's reading; checks red first; no fit beyond the evidence |

**Ruling 347 conditions:** S-a's first message states the study record's model (grain: one case is one wing at one operating point; identity; curves and rankings derived, never stored; the mark file `cfdw-study.json` with `studyId` and `finished`), and the Data & Persistence lens reviews it before any surface. Ruling 333 D6 is amended (provisional): a finished case of an unfinished study loses whole-folder protection once its result and bundle are recorded; the sweep checks disk needed against disk free before the hours and refuses when short. Sweep resume restarts an unfinished case from its start unless FR-071 has joined. Item 26's pass rule (six wings, two speeds inside the fast method's range and the Ruling 342 limit, every wing meshed first) goes to the Owner before its runs. The step 1 live proof is a five-speed sweep of the example wing with a restart partway, and item 26 reuses its matching points through skip-done. W2-M returns to the Owner at dispatch; a mesher change keeps every checked case's mesh hash or names and reruns the runs it voids.

**Seams expected:** W2-S and W2-R2 both show runs-folder copy (COPY-1202 says the window cannot change the folder yet); W2-R2 owns the change to that copy and W2-S does not edit it. W2-R1's FR-114 and W2-S's sweep queue both touch the pipeline's end-of-run step; W2-R1 owns `CfdCasePipelineService`, and W2-S asks by seam.

**Struck:** item 27 (`/solve optimize`) waits for item 26's number (Ruling 333 D2). Items 37 and 38 stay deferred (Ruling 333 D3, D4).

**Rules carried from W1:** red first never reaches a real solver (RealSolverGuard, NoRealSetupActions); live work only in a lease window the coordinator gives; joins run the full suite alone and wait for green CI.

## Status

| Completed | Remaining | Best next action |
|---|---|---|
| W1, W1-b, T5 W1 proofs, T6-T9 joined (main 7b8f4d62); Rulings 333-346 | T5 queue (3-point, Ruling 343 run, FR-086); Wave 2 (addendum) | Owner rules the addendum; dispatch W2-S, W2-R1, W2-R2 |
