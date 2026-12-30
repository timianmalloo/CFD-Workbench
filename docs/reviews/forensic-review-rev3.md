---
id: forensic-review-rev3
title: "Forensic review rev3 - the solver side, the council and the /solve setup (main 0eb9f4ef)"
type: doc
status: superseded
owner: "@timianmalloo"
phase: review
tags: [forensic-review, openfoam, meshing, council, optimization, su2, solve-setup, governance]
links:
  - { to: forensic-review-rev2, rel: supersedes }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: plan-forensic-review-rev3-and-ui-critique, rel: relates-to }
  - { to: coordination-continuation-2026-12-29, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-01-28"
summary: >-
  A forensic review of CFD-Workbench at main 0eb9f4ef, 812 commits after rev2, weighted to the solver side. The
  baseline is green, but the product does not yet meet the owner's bar of a snap-of-the-finger OpenFOAM run: the
  /solve setup skips questions after a Live GPU hand-off, a crash mid-solve leaves no log and no resume, and the
  mesher passes about half of ordinary wings. It records 33 new items in FR-196..FR-234, nine of them P1, ranks
  options for the AI council and for cutting RANS runs, and gives a staged SU2 plan that starts with a spike.
review-suggested: []
---

# Forensic review rev3: the solver side, the council and the `/solve` setup (2026-12-29)

**Historical review.** [Rev4](forensic-review-rev4.html) follows the December 30 council and solver work. The rev3 backlog remains the record of its assigned work.

**Verdict: NOT READY for the stated bar. No P0. Nine new P1, and FR-083 raised to P1.** The build and the three
CI-run test projects are green and the solver is installed and verified. The `Converged` label needs its evidence
on every path but one (FR-210). The gap is in everything around the solve: how it is set up, what happens when it
fails, and which wings the mesher accepts.

The canonical backlog is [`docs/backlog/forensic-review-rev3.md`](../backlog/forensic-review-rev3.md). The UI
critique that follows this review is [`ui-studio-solve-and-shell.md`](ui-studio-solve-and-shell.md).

**Confidence labels.** *Verified* means the lead opened the cited line or ran the cited command in this review.
*Reviewer-verified* means a reviewer agent reports that it opened the line and the lead did not re-open it.
*Inferred* means reasoned from code or arithmetic, not observed. *Flagged* means unresolved.

## 1. Scope and baseline

| field | value |
|---|---|
| Commit | `0eb9f4ef` on `main`, equal to `origin/main` |
| Dirty state | Clean at the start. One worktree. No unread cross-machine messages |
| Distance from rev2 | 812 commits since `ebc1d036` (2026-12-09) |
| Size | 191,739 source lines under `src/`, about 138,000 under `tests/` |
| Method | Six read-only reviewers in parallel (run loop, meshing, council, optimization, SU2, project delta). The lead traced `/solve` and re-opened the P1 evidence. Two adversaries then attacked the draft; section 7 records what they changed |
| Changes made | Documentation only. No production code, dependency, schema, CI or runtime config changed |

**Baseline commands (Verified).**

| command | result |
|---|---|
| `bash tools/run-tests.sh Release --no-desktop` | exit 0. Build 19 s. Core 1,303 passed, 4 skipped. Analysis 634 passed, 9 skipped. Cli 127 passed, 2 skipped. Python 88 ran |
| Desktop harness | **Not run** (it needs a display). Every statement about Desktop behaviour in this review is read from source |
| `CfdWorkbench.Cli.exe solver-setup status --json` | `readiness: Ready`, OpenFOAM `v2512`, `verifiedInstall: true` |
| `design-lint.py DESIGN.md --strict`; `xaml-token-lint.py src/CfdWorkbench.Desktop` | both clean |
| `ui-craft-gate.py src/CfdWorkbench.Desktop` | exit 2, "nothing scanned": it reads no `.axaml` |
| `tools/check-proof-pii.py` | exit 0, "0 Windows user paths", while six tracked files hold one (FR-218) |
| `gh run list` (reviewer) | `main` is green at head; 3 of the last 20 runs were red |

**One measured session.** The saved project at `%USERPROFILE%\CFD Workbench\foil.cfdw` holds the owner's last
Studio session (2026-12-28, 13 turns). It is the only run-time evidence of the experience in this review. It is
one sample.

| time (UTC) | turn | what the app answered |
|---|---|---|
| 17:49 | plain-English brief: a wave-riding wing, 22 °C salt water, 10 to 25 kn | "Brief water temperature 22 C. Screening uses the fixed seawater model above" (15 °C) |
| 18:00 | council run 1, **610 s** | "Every candidate has a blocking issue, so there is no council pick." |
| 18:10 | council run 2, **525 s** | the same |
| 18:16 | council run 3, **218 s** | the same |
| 18:16 | "Review constraint gap · g1-alpha" | "critical speed 13.8069 kn below the limit of 17.5 kn. cavitation margin -1.0028 1 below the limit of 0 1 … Infeasible · Promoted 'g1-alpha' as revision r1" |
| 18:23 | manual edit back to the owner's own foil, r37 | |
| 18:23 to 18:25 | `/visualize 2d`, `/visualize reset` | Live GPU preview at 15.0 kn, then 8.1 kn |
| 18:27 | `/solve --points 6.0kn@2.8deg` | "How deep does the wing ride below the surface?" |

The session holds no confirmed simulation setup (`simReqs` is empty). No OpenFOAM run was started from it.

## 2. Recovered system map

Recovered from the project files and source tree (Verified for the five projects and their folders; edges are
Reviewer-verified against the `.csproj` references).

```mermaid
flowchart LR
  user([Foil designer]) --> desktop[Desktop: Avalonia shell, Studio, CAD, Run, Results]
  user --> cli[Cli: studio cmd, cfd-run, optimize, solver-setup]
  desktop --> analysis[Analysis: CfdRun, Studio, WingDesign, Optimization, NeuralFoil, LiveGpu, SolverSetup, Assistant]
  cli --> analysis
  analysis --> core[Core: FoilDSL, geometry, CfdRun case model, mesher, gates, Assistant contracts]
  desktop --> persistence[Persistence: project store, credential store]
  analysis --> persistence
  analysis -->|wsl.exe, argv only| wsl[(WSL2 distro: OpenFOAM ESI v2512, 16 MPI ranks)]
  analysis -->|HTTPS, BYOK| llm[(Anthropic, OpenAI, Google, xAI)]
  persistence --> cred[(Windows Credential Manager)]
```

| container | what it holds now | confidence |
|---|---|---|
| Desktop (81,597 lines) | Studio (chat plus 3D viewport, 11,646 lines over 9 partial files), the manual workbench areas, the Run and Results areas, solver setup | Verified (sizes) |
| Analysis (39,736) | The run pipeline, the Studio orchestrator, the council and goal seeker, the optimizer, NeuralFoil, the Live GPU lattice-Boltzmann view, the BYOK transport | Verified (folders) |
| Core (59,113) | FoilDSL, the geometry of record, the typed case model, `StructuredWingMesh`, the mesh gate, the run state machine | Verified |
| Cli (6,001) | The same plan and runner as Studio, from a console | Reviewer-verified |
| Persistence (5,292) | The project store and the OS credential store | Reviewer-verified |

**Docs against code.** `docs/architecture/application.md` is `accepted` and describes a macOS product with no
solver, assistant or export adapters. `docs/architecture.md` does not exist. The Live GPU tier has no decision
record. These are FR-229 and part of FR-206. This review did **not** regenerate the documentation bundle: that was
outside the turn's budget (see the plan), and it is raised as FR-229 for `/document`.

## 3. Answers to the six questions

### 3.1 Was there a `/solve` regression? Yes

**Finding (Verified from source and the recorded turn).** The owner's last `/solve` did not ask for speed or
angle. It came from the Live GPU "verify" button, which builds `/solve --points {speed}kn@{angle}deg` from the
slider values (`StudioWorkspaceView.LiveGpu.cs:149-152, 1158-1163`). The setup treats those as answered and asks
only what is still missing (`StudioOrchestrator.cs:485-486, 613-627`). The first question was depth.

- The same pre-fill happens when `/solve` is typed while Live GPU is on
  (`StudioWorkspaceView.axaml.cs:1307-1322`). Verified. A second reader found no path at HEAD that asks speed or
  trim with Live GPU on.
- The values were 6.0 kn at 2.8°. The brief's range is 10 to 25 kn. The lines read hold no comparison of the two
  (absence, Inferred).
- Commit `17b098c9` (2026-12-27, Wave 7B) introduced the hand-off. A Desktop check asserts the pre-seeded speed
  (`LiveGpuStudioDesktopTests.cs:200-211`, `Draft.Speeds == [18.0]`), so a fix must change that check. The Desktop
  harness was not run in this review.
- Commit `6d6d9267` (2026-12-28 12:00 PST) added clickable slot chips and option buttons. It landed 93 minutes
  after the recorded turn. It makes slots easy to reopen. It does not remove the pre-fill.

**Disconfirming check.** I looked for a path where `/solve` with no arguments and Live GPU off skips a question.
There is none: `StartSimReqGrill` starts an empty draft and `Step()` asks speed first.

**The deeper gap (FR-207, Verified).** Even without the pre-fill, the setup is a four-slot form: speed, trim,
depth, water. It never asks what the run is for. Mesh density, the y+ target, the convergence limits, 16 cores and
"about two hours for each point" are defaulted and listed after the last answer (`StudioOrchestrator.cs:662-673`).
The card is titled "INTERACTIVE GRILLING". The spec's own second question, the compute budget
(`cli-centric-cfd-studio.md:91`), is never asked. A proposed question tree is in the UI critique.

### 3.2 The OpenFOAM loop: honest about results, fragile around them

**What is solid (Reviewer-verified).** The launch is argv-only with `env -i` and a validated run key, and the
reviewer found no injection route (`SolverLauncherPolicy.cs:23, 245-271, 301-332`). The mesh gate fails closed
before solving. Exit code 0 never promotes a run; the harvest decides. The `Converged` label needs a passed
post-solve gate, complete outputs, the residual ratio, settled Cl and Cd, zero turbulence-bounding events and a
run that did not hit its iteration limit (`CfdRunStateMachine.cs:198-218, 273-283`). The CFD lens's label veto is
PASS with one named exception: FR-210.

**What is not.**

| id | finding | confidence |
|---|---|---|
| FR-197 | After an app crash, a kill or a power loss mid-solve there is no solver log, no run record, no orphan check and no resume. Solver output is held in memory and written to the case folder only after the process returns (`SolverLauncher.cs:60-61`; `ICfdRunSubstrate.cs:475-478`). A run is recorded only at a terminal state. `ResumeFromCheckpointAsync` and `RecoverInterruptedRunsAsync` have no callers in `src/` or `tools/`. OpenFOAM's own `postProcessing` files are written during the solve, so some evidence survives. Closing the window is a different case: it asks, then cancels, and a Cancelled record and log are written, but the work is lost | Verified |
| FR-210 | A lost stdout passes two checks open: the build-banner check is skipped and the bounding count is 0 (`CfdCasePipelineService.cs:444`; `CfdOutputHarvester.cs:538-542`). Forces and residuals come from files, so the harvest still succeeds. The trigger was not observed | Verified path |
| FR-211 | The timeout branch goes to `Failed` without the in-distro kill that the cancel branch runs (`CfdCasePipelineService.cs:436-463`). Whether the 16 ranks survive the death of `wsl.exe` is not shown either way. A cancel never asks the solver to write first | Verified (code); Inferred (survival) |
| FR-212 | The busy check is in-process only, so the CLI beside the app can start a second 16-rank solve. Ranks are a constant (`StructuredCase.cs:22`) | Verified (ranks); Reviewer-verified (rest) |
| FR-213 | Solver readiness is checked after the setup is confirmed, and the OpenFOAM build banner is checked after the solve | Reviewer-verified |
| FR-215 | The time estimate has two definitions: 90 minutes in `StudioSolvePlan.cs:36`, "about two hours" in five strings. No remaining-time display. Whether a diverged solve stops on its own was not established | Verified (strings) |

**Steps today (Inferred from source).** After the one-time solver setup: type `/solve`, answer up to four
questions, confirm, then wait through a retention pass, an in-process mesh build, `checkMesh` and the solve. From a
console it is one line. The step count is already small. What is missing is confidence that the run will start,
finish, and be findable afterwards.

### 3.3 Meshing: not yet rock solid

The CFD lens's verdict is PASS-WITH-CONDITIONS on the label and "does not meet the bar" on robustness.

| id | finding | confidence |
|---|---|---|
| FR-083 (existing, raise to P1) | A survey of 32 plain flat-tip wings passes 20, 17, 16 and 11 at first cells of 1.40, 1.25, 1.15 and 1.00 µm (the design note's own table, Verified). The fix, per-wing adaptive spacing, is `status: proposed`. Both real user foils needed their own commit (`c996191d`, `b821a87d`). The survey is opt-in and asserts no count (`StructuredWingMeshTests.cs:595`). Passing meshes sit at the gate edge: non-orthogonality 66 to 69.4° of 70° (Reviewer-verified) | Mixed |
| FR-083, step 0 | The accurate `checkMesh` replica and the tilt tripwire exist only in the test project: `src/` holds no `tripwire` or `OuterTipTilt` (Verified by search). So the product pays about 100 s before a verdict, and ten of the 32 survey wings fail a tripwire that the product never applies. The design note's line that a failed wing stops "with a named gate line … or `tripwire`" is not true of the product | Verified (absence) |
| FR-200 | On an adapted tip the solved shape is not the designed shape. A rounded tip is meshed as an open one (`StructuredWingMesh.cs:358-365`, Verified). The tip chord, planform rails and thickness floor are changed (Reviewer-verified). The geometry check compares only total area (1 %) and bounding box (0.3 mm). No record field says so. **The size of the change is not measured** | Mixed |
| FR-201 | `Revision = 4` was last set in `bd04071a`. `b821a87d` later moved nodes on the adapted-tip path (confirmed by a second reader from the diff). The mesh hash is settings plus revision, with no content term (`TypedCaseModel.cs:268-298`), so the identity rule in the file's own comment is broken. The node pins allow `1e-10 × Squares` on a coordinate sum. No recorded run on the older mesh was found, so no stored comparison is known to be affected | Verified (rule, hash); consequence unobserved |
| FR-202 | The far field is a circle of 12.25 root chords; the gate divides the same distances by the wing's X extent (`StructuredWingMesh.cs:455-461`; `ICfdRunSubstrate.cs:427-433`). A wing whose X extent exceeds 1.2 root chords gives under 10 chords upstream and fails the gate. The repo's own swept fixture has 152 mm on a 120 mm root: 9.47 and 18.95 against 10 and 20. It fails closed. Not observed in a run | Verified arithmetic; outcome Inferred |
| FR-216 | The advice after a mesh failure names settings this mesher does not have (`CfdRunProjection.cs:146`). The check-name pattern cannot match `***Error in face tets` (`OpenFoamMeshLog.cs:41`), so that failure reads "checkMesh reported 1 failed check(s)" | Verified |

**Numerical setup (Reviewer-verified, not re-opened).** Defensible as read: Spalart-Allmaras, fully turbulent and
labelled so, wall-resolved under a y+ gate of p95 ≤ 1, `linearUpwind` momentum, two non-orthogonal correctors, a
half model. There is no converged run above 69° non-orthogonality, while the gate allows 70°. The grid study covers
one wing at one point and does not quantify Cl.

### 3.4 The AI council

**As built (Reviewer-verified).** Four stages: OPEN, COLLABORATE, DISCONFIRM, CONVERGE. Two to four seats, one per
provider, blind ids, a deterministic Pareto order for the pick. 3N+1 calls. Models read a static packet and never
call the physics. Replies are typed, bounded and compiled locally. Keys are in Windows Credential Manager.

**Measured.** Three runs, 22.5 minutes, no pick (section 1). The stored reply names a failed feasibility check,
not a malformed reply.

| id | finding | confidence |
|---|---|---|
| FR-198 | A cavitation crossing that the local code already computes blocks a pick only when a model cites it. The guard only warns when the suction peak exceeds σ at top speed (`ExploitationGuard.cs:51-55`). `Eligible` reads model findings, never the crossed receipts (`MultiModelRigorCouncil.cs:1376-1386`). A reviewer that returns no findings still marks its targets reviewed (`:1206-1207`). The benchmark's B1 case shows the local tier alone picking a wing with critical speed 17.8 kn against a 19.5 kn top speed. A second reader found no other place where a crossed receipt blocks a pick. The AI lens's veto: **BLOCK** until the rule is local | Verified |
| FR-199 | Screening always uses salt water at 15 °C (`WingBriefCompiler.cs:108`); no screening path reads the brief's temperature. The owner's brief said 22 °C. The effect on the cavitation number is small: about 0.01 at 25 kn, under 1 % (Inferred, lead's and gate's arithmetic from standard vapour pressures). The larger cost is trust: the app tells the owner it ignored the brief | Verified (fact); Inferred (size) |
| FR-205 | On no pick, the primary action "Load closest candidate into 3D view — Load geometry for review only" promotes the candidate as a new revision (`StudioWorkspaceView.Wing.cs:206-219`). Other actions exist (`:230-236`), including a re-run with 12 % more area whatever limit binds | Verified |
| FR-208 | Nothing measures whether the council helps. The eval that gates a seat has no council case. The benchmark replays fixtures: "A model reply never reaches a score." No council prediction is scored against OpenFOAM | Reviewer-verified |
| FR-221 | Strict structured output goes to two of four providers. The Anthropic allowlist lacks `claude-opus-5-6` and `claude-sonnet-5-6` (`ByokLlmTransport.cs:522-529`). No reasoning-effort setting is sent. A truncated reply is set aside, not retried. No set-aside rate has been measured | Verified (allowlist); Reviewer-verified (rest) |
| FR-222 | Stage 4 cannot change the pick, but a missing stage-4 reply seals the run as `StoppedByRefusal` (`MultiModelRigorCouncil.cs:576-580`) | Verified |

**What current frontier models allow.** Ordered by evidence, not by ambition. Each line names the proof that it
helped. Only the first two rest on a measured problem.

1. **A feasibility pre-check before any model call.** The one measured failure is 22.5 minutes that ended with
   every candidate blocked. A local sweep answers in seconds whether the brief has a feasible region at all and
   which target binds. It needs no model and no consent change. *Proof:* on the owner's 2026-12-28 brief, the
   pre-check names the binding limit before a request is sent.
2. **A bounded tool loop for one seat, behind three gates.** Today each seat gets one blind shot at a ten-parameter
   choice and one typed repair pass, while the local evaluator answers in milliseconds. Let one seat propose, read
   the receipts, repair and repeat within a fixed evaluation budget. Build it only after (a) FR-198 makes the rules
   local, (b) FR-223 gives the local seeker a real budget, and (c) the FR-208 comparison shows a model still finds
   something the local seeker does not. *Proof:* best feasible drag per request against the local baseline on the
   benchmark briefs. *Risk:* consent is bound to an exact payload hash today.
3. **Strict schema on all four providers, a per-stage effort setting, truncation escalation (FR-221).** Unproven
   need: measure the set-aside rate first. Spike each provider's parameters; do not depend on a remembered API.
4. **A prediction ledger.** Each seat forecasts drag and margin with an interval; score it against the local
   receipt and later against OpenFOAM. Unproven: a handful of RANS runs cannot calibrate four seats.
5. **Distinct reviewer roles.** No evidence yet that roles find what thresholds miss.
6. **The full prior-run ledger in context.** No measured rate of re-proposed designs.

**Rejected.** Image input: the design vector is ten typed values and a picture adds nothing a receipt can check.
A model judge or seat votes for the pick: that undoes the deterministic arbiter. More debate rounds: prose has no
causal path to the pick.

### 3.5 Fewer simulations through better candidates

**Cost today (Inferred model).** One point is budgeted at 90 minutes; the constant is not a measurement, and stored
run times should replace it. A decision between a pick, a runner-up and a baseline at three speeds and one or two
angles is 9 to 18 points, or 13 to 27 hours.

| id | finding | confidence |
|---|---|---|
| FR-209 | No cheap tier learns from a finished RANS run. The promotion ladder has no production caller: `EvaluatePromotion` and `RecordCandidate` are reached only from tests. A held-load run uses the lattice method's angle with no re-trim, so wings are compared at unequal lift | Verified |
| FR-204 | The optimizer accepts a free thickness control when any "structural proxy" row exists, and the proxy is a bending moment with no section term (`OptimizationValidator.cs:270-273`; `OptimizationEngine.cs:633`). Only the variable bound (±0.015 t/c, floor 0.04) holds thickness. The optimization lens's veto: **BLOCK** on that path | Verified |
| FR-206 | The Live GPU lift number is a blend of tiers: `cl = 0.78 × steady + 0.22 × lattice` (`LiveGpuLbmSimulator.cs:874`). The status line prints Cl and Cd to three and four decimals, and the label never says qualitative. The lattice Reynolds number is about 10³ against a real 10⁶ (Inferred) | Verified (blend) |
| FR-223 | The goal seeker's default is 8 evaluations for 8 variables. Stall is judged only for NACA 0012. Confidence fails only below 0.50 | Reviewer-verified |
| FR-226 | A single `/solve` never consults earlier runs | Reviewer-verified |

**Ranked reductions.** Savings are Inferred from the cost model above.

1. **Deterministic gates before any RANS run** (FR-198, FR-204, FR-223): cavitation margin at top speed, stiffness,
   a higher confidence floor. Three existing items and no new machinery. Saves 3 points for each rejected wing.
   *Proof:* replay the gate on stored council reports and count wasted runs and false refusals.
2. **A ledger lookup before every solve** (FR-226). A lookup on a key that already exists. Saves the baseline's 3
   of 9 points.
3. **Record predicted against RANS now; correct later** (FR-209). One row per converged run. When enough rows
   exist, a lift slope and offset correction lets a held load land on target and removes the second angle: 18
   points become 9. The corrected number carries its own label and is never shown as RANS.
4. **Later, each needing its own measurement first:** a coarse-mesh screening rung (needs FR-083 and six extra
   solves before it saves one); warm start across angles; a value-of-next-run rule; sourced maximum lift for the
   catalogue sections.

**Rejected.** Lattice-Boltzmann as a screening tier (FR-206). Gaussian-process expected improvement over RANS:
about ten runs per decision cannot support 8 to 32 variables.

### 3.6 SU2: a staged plan

**Where it stands (Reviewer-verified).** SU2 is a *refused* backend by ruling, not a missing one. Ruling 309 D2:
"SU2 is not a supported backend." The run pipeline refuses any non-OpenFOAM backend
(`CfdCasePipelineService.cs:142-148`). `Su2CaseEmitter.cs` writes a config and a manifest, with no mesh and no
numerics, and pins v8.5.0 with a placeholder hash. The x64 machine has SU2 8.6.0 installed and has run it: on a
32,768-cell cylinder, one thread, SU2 CPU took 295.6 s against 53.8 s for OpenFOAM, and the two codes agreed
within 1.058 % on Cd. An earlier SU2 qualification failed its oracle (Ruling 151).

**What SU2 could add, weighed.**

| role | weight of evidence |
|---|---|
| A faster primary path | Against. 5.5 times slower on the one comparison in the repo; no ARM64 binary; CUDA is experimental |
| A cross-check of OpenFOAM | For, with a limit. Two codes on the same mesh share its grid error, so agreement tests the solver setup and the harvest, not the mesh. No free surface and no cavitation model |
| Adjoint gradients | The one new capability, for fully turbulent cases only. **Check the cheaper route first:** the installed OpenFOAM v2512 ships `adjointOptimisationFoam` and `adjointShapeOptimizationFoam` (Verified by listing the install's binaries; neither was run) |

**External facts (read by the reviewer on 2026-12-29 through a summarising fetch; sources in the backlog).**
Latest stable is v8.6.0 (2026-10-30), LGPL-2.1. Binaries exist for Linux x64, macOS and Windows x64, none for
Linux aarch64. `INC_RANS` runs with SA or SST. The discrete adjoint has regression tests for `INC_RANS` with SA and
SST; treat transition with the adjoint as unsupported. The native `.su2` mesh is ASCII with hexahedra and named
markers. **Unknown, each needing a spike:** whether the installed binaries include the AD executables; adjoint
memory at 5.8M nodes; whether SU2 builds on Linux aarch64.

**The plan.** Each stage is a gate: a failed stage ends the work.

| stage | goal | acceptance that can fail | veto |
|---|---|---|---|
| 0 | **One decision and a one-day spike on x64, off-product.** Does the installed 8.6.0 include the AD executables? Does the `INC_RANS` SA adjoint run on a shipped tutorial case? What is memory per node, extrapolated to 5.8M? In the same day, run `adjointOptimisationFoam` on a shipped tutorial in the existing OpenFOAM install | three yes/no answers and one number, written to a proof folder | CFD lens |
| 1 | Write `.su2` from the structured mesher | node, hex and per-marker counts equal the mesher's; a 10-iteration dry run exits 0 | Test Architect |
| 2 | 2D root-section cross-check on the same mesh | bands frozen before the run; proposed Cl within 2 %, Cd within 5 % of OpenFOAM | CFD lens |
| 3 | 3D wing cross-check on x64, same mesh and operating point | the same bands; wall time, memory and rank count recorded | CFD lens |
| later | A product seam as an opt-in referee; adjoint gradient qualification against central differences | planned only after stage 3 passes. The twelve OpenFOAM coupling points are listed in FR-228 | Security; Data; Optimization lens |

**Decisions for the owner.** One now: allow the stage 0 spike, which needs a ruling because Ruling 309 D2 stands.
After stage 0: version (8.6.0 or the pinned 8.5.0), host (WSL on x64 or native Windows), and who sets the bands.

## 4. Lenses

| lens | state | note |
|---|---|---|
| Architecture | reviewed | The five-project split holds. The run path is OpenFOAM-shaped end to end (FR-228). A solver tier landed with no decision record (FR-206) |
| Design | reviewed | Failure-mode dispositions are missing around the solve (FR-197, FR-211 to FR-216) |
| Implementation | reviewed for the solver side | Desktop internals outside Studio's solve path were not read |
| Traceability | reviewed | Waves 5 to 8 have no ruling, backlog row or change-log entry (FR-219) |
| Testing | reviewed | The Desktop harness, 43 % of source, never runs in CI (FR-007, still open). A check pins the `/solve` pre-fill (FR-196). Mesh quality oracles live only in tests (FR-083) |
| Security | reviewed | No injection route found in the launcher. Keys in the OS credential store. No committed secret found |
| Privacy | reviewed | Six tracked files in a public repository hold a Windows home path while the gate reports zero (FR-218) |
| Data | reviewed | The mesh identity rule is broken for adapted-tip wings (FR-201). Runs are recorded only at a terminal state (FR-197) |
| Operations | reviewed | No instrument has a listener (FR-006, still open). No log during a solve |
| Release | not re-reviewed | rev1's FR-008 (no publish step) stands as written |
| Performance | partly | No timing was measured in this review |
| Accessibility and UX | reviewed in the UI critique | Two accessibility blockers are Inferred from source and need a Narrator pass (FR-230) |
| Supply chain | reviewed | All NuGet versions are exact. No central package file, one lock file not in locked mode (FR-029, FR-030, still open) |
| AI systems | reviewed | Veto BLOCK on FR-198 |

## 5. Findings

Thirty-three items are in the backlog with remediation and acceptance. Six draft items were merged at the gate
(section 7); their ids are not reused.

| id | kind | P | title | confidence |
|---|---|---|---|---|
| FR-196 | issue | P1 | A Live GPU hand-off pre-fills `/solve` and skips the speed and angle questions | Verified |
| FR-197 | issue | P1 | A crash or kill mid-solve leaves no log, no record and no resume | Verified |
| FR-198 | issue | P1 | A locally computed cavitation crossing blocks a council pick only if a model cites it | Verified |
| FR-204 | issue | P1 | The optimizer frees thickness under a structural proxy that ignores thickness | Verified |
| FR-207 | todo | P1 | The `/solve` setup is a four-slot form, not an interrogation | Verified |
| FR-208 | issue | P1 | Nothing measures whether the council helps; three measured runs gave no pick | Reviewer-verified; session Verified |
| FR-210 | risk | P1 | A lost solver stdout lets two `Converged` criteria pass unevaluated | Verified path |
| FR-211 | issue | P1 | The timeout branch skips the in-distro kill; cancel never asks for a write | Verified (code) |
| FR-218 | issue | P1 | The PII gate is green while a public repository holds six Windows home paths | Verified |
| FR-083 | existing | P1 (raised) | Mesher generality, with the in-product quality probe as its first step | Mixed |
| FR-199 to FR-202, FR-205, FR-206, FR-209, FR-212, FR-213, FR-215, FR-216, FR-219, FR-221 to FR-223, FR-226, FR-228 to FR-230 | mixed | P2 | Listed in the backlog | Mixed |
| FR-220, FR-224, FR-231, FR-232, FR-234 | mixed | P3 | Listed in the backlog | Mixed |

## 6. Status of earlier items

Rev2's backlog is no longer a reliable status record (FR-219). What this review established:

| item | state now | evidence |
|---|---|---|
| **FR-160** (P0, warm-water envelope) | **Closed 2026-12-21** | `4cc57c55` is on `main`; `RunSetupRefusals.cs:138` sets `ActiveEnvelope = WarmWaterBase` (Verified). `continuation-2026-12-17.md` still says "first on resume" |
| FR-082, FR-086 | closed | Ruling 372; Ruling 353 (Reviewer-verified) |
| FR-083 | partial; **raise to P1** | design `proposed`, not built |
| FR-007 (Desktop not in CI) | open, with new evidence | one 44-commit push got no ARM64 harness run and was not re-run |
| FR-014 (large classes) | open, grown | `WorkbenchController.cs` 5,769 lines; `StudioWorkspaceView` 11,646 over 9 files |
| FR-006 (telemetry) | open | no `MeterListener` or `ActivityListener` in `src/` |
| FR-029, FR-030 (supply chain) | open | no central package file; action tags not pinned by hash |
| FR-113 | partial | not verified on x64 |
| FR-001 to FR-048 | not refreshed since rev2 | 0 rows changed in that section since `cbfb83d4` |
| FR-140 to FR-159 | unused or spec stories, not backlog rows | `second-machine-gpu.md:37` |

## 7. The adversarial gate

Two adversaries read the first draft and both returned BLOCK. The draft was revised once. The authors of the
findings do not clear these vetoes; the table records what changed and what stays open.

| lens | first verdict | what it struck or changed | state after revision |
|---|---|---|---|
| **Test Architect** (hard veto on unsupported findings) | BLOCK | FR-197 claimed a closed window leaves no log; the cited code cancels and records. FR-205 claimed a dead end with one action; four more actions exist. FR-202's title said "swept wings"; the arithmetic supports "X extent above 1.2 root chords". FR-199's consequence is under 1 % of the cavitation number. FR-201 and FR-211 carried "Verified" over an unobserved consequence. Ten acceptance criteria could not fail or named no oracle | All four overstatements struck. FR-199, FR-202 and FR-205 moved to P2; FR-218 raised to P1. Labels corrected in section 3. Each P1 row now names a check that is red at HEAD. **Not re-submitted**: the veto is recorded as open until a second reader confirms |
| **Simplifier** (soft veto) | BLOCK | Six merges by root cause. Remediations that built a subsystem where a line would do (a proposal-tag concept for FR-196, a machine-wide lease, a recovery ladder, a capture harness, a prediction ledger). Council and reduction options that rest on no measurement. A six-phase SU2 plan before a one-day spike | Merged: FR-203 and FR-217 into FR-083; FR-214 and FR-227 into FR-197; FR-225 into FR-209; FR-233 into FR-229. Remediations shrunk. Options re-ranked by evidence. The SU2 plan now starts with the spike |
| AI Systems Engineer | BLOCK on FR-198 | | open until the eligibility rule is local |
| Design Optimization | BLOCK on FR-204 | | open until thickness is gated on stiffness |
| CFD numerical verification | PASS on the label, with FR-210 as the named exception | | open on FR-210 |
| UX Researcher; UX and Accessibility | BLOCK | see the UI critique | open |

**Kept against advice, with reasons.** FR-210 stays separate from FR-197: it is the one fail-open path on the
`Converged` label and its fix is two lines that do not wait for a streamed log. FR-219 and FR-229 stay P2: a
closed P0 was still listed as "first on resume", and the forensic skill's own documentation step was not done.
FR-200 moved to P2 only because its size is unmeasured; measuring it is the first step.

## 8. Readiness, confidence and residual risk

**Readiness.** The product is usable by a careful expert who watches the run. It is not yet a tool where an
OpenFOAM run is one confident action. Three things stand between the two: the setup (FR-196, FR-207), survival of
a failed or interrupted run (FR-197, FR-210, FR-211), and the mesher's acceptance rate (FR-083, FR-202, FR-216).

**Confidence ledger.**

| claim | confidence | how it could be wrong |
|---|---|---|
| The `/solve` regression and its cause | Verified | The owner may mean a later, unrecorded attempt. The code path is the same at HEAD |
| No resume and no log after a crash | Verified | A caller outside `src/` and `tools/` (none found) |
| Mesher pass rates | Verified from the design note's table | The survey was not re-run in this review |
| Wide-extent wings fail the domain gate | Inferred | Not observed; one mesh of the repo's own swept fixture would settle it |
| Adapted-tip shape change | Mixed | The size is unmeasured; it may be small against the grid uncertainty |
| Council eligibility rule | Verified | None found by two readers; the benchmark README states the same case |
| Water temperature effect is small | Inferred | Vapour pressures from memory, not from the code's water model |
| Solver ranks outlive a timeout | Inferred | Closed pipes may end them; ADR-0014 says not to assume either way |
| SU2 external facts | Reviewer-verified | Read through a summarising fetch, not raw pages |
| Desktop behaviour | **Unverified at run time** | The Desktop harness was not run and no screen was rendered |

**Residual risk.** FR-208, most of FR-200 and the P2 rows marked Reviewer-verified were not re-opened by the lead
or the gate. The owner's session is one sample. The Test Architect's veto was answered by revision and not
re-submitted.

## 9. Not reviewed

`Loads.cs`, the panel and vortex-lattice internals; `TipCapMath` and `StlExport` internals; the 2D section case;
`SetupExecutor` and `HostSurvey` internals; the Notebook, Results and Sweeps views; the Windows-native packaging
path; git history beyond the head tree; the 366 binary proof files.
