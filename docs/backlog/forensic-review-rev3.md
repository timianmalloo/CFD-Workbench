---
id: forensic-review-rev3-backlog
title: "Forensic review rev3 backlog - FR-196..FR-234 (solver side, council, /solve setup)"
type: doc
status: proposed
owner: "@timianmalloo"
phase: review
tags: [forensic-review, backlog, openfoam, meshing, council, optimization, su2]
links:
  - { to: forensic-review-rev3, rel: relates-to }
  - { to: forensic-review-rev2-backlog, rel: relates-to }
review-by: "2027-01-28"
summary: >-
  The proposed backlog from forensic review rev3 at main 0eb9f4ef: 33 new items inside FR-196..FR-234, in four
  phases, nine at P1 and none at P0, after an adversarial gate merged six and demoted four. Each row carries its
  evidence, the smallest remediation, an acceptance check and its oracle, an owner and the next skill. Every row
  is proposed and waits for human triage.
---

# Forensic review rev3: proposed backlog

Source: [`docs/reviews/forensic-review-rev3.md`](../reviews/forensic-review-rev3.md), `main` `0eb9f4ef`,
2026-12-29. **Every row has status `proposed`.** Nothing here is approved or started.

**Kinds.** *issue*: a present defect or governance gap, read in the code or the record. *risk*: a plausible
adverse outcome not yet observed. *todo*: improvement work that is not itself a defect.

**Ids.** These continue from FR-195. FR-140 to FR-159 stay reserved for the second machine. Six ids were merged
at the review's gate and are **not reused**: FR-203 and FR-217 (into FR-083), FR-214 and FR-227 (into FR-197),
FR-225 (into FR-209), FR-233 (into FR-229).

**Acceptance.** "Red at HEAD" means the named check fails on `0eb9f4ef` by the code as read. Where that is
reasoned and not run, the row says Inferred. Desktop checks run only on the developer machines (FR-007).

**Earlier items this review changes.**

- Raise **FR-083** (per-wing adaptive mesh spacing) from P2 to P1. Add two parts to it. *Step 0:* move the
  `checkMesh` replica and the tilt tripwire from the test project into Core and run them before any WSL step;
  `src/` holds neither today. *Its gate:* the 32-wing survey asserts its pass count and gains twist, span and
  sweep in the sampled space. Acceptance: a tripwire-failing wing is refused before staging in under 10 s; the
  survey fails when the count drops.
- Mark **FR-160** closed wherever it still reads "first on resume" (`4cc57c55`, Ruling 372).
- FR-007, FR-014, FR-006, FR-029 and FR-030 stay open with the new evidence in the review's section 6.

## Phase 1: contain the P1 exposure

| id | kind | title, scope and consequence | evidence | smallest remediation | acceptance and its oracle | depends on | owner · next skill |
|---|---|---|---|---|---|---|---|
| FR-196 | issue | **A Live GPU hand-off pre-fills `/solve` and skips the speed and angle questions.** The owner set up a 6.0 kn run for a 10 to 25 kn brief without being asked | `StudioWorkspaceView.axaml.cs:1307-1322`; `.LiveGpu.cs:149-152, 1158-1163`; `StudioOrchestrator.cs:485-486, 613-627`; introduced by `17b098c9`; `LiveGpuStudioDesktopTests.cs:200-211` asserts the pre-seed; saved session turn 11 | Delete the pre-fill block and send a bare `/solve` from the verify button. The Live GPU values stay as the one-click quick answer, which already exists. Add one range comparison against the brief | Desktop check: Live GPU on at 6.0 kn, brief 10 to 25 kn, then `/solve`. The draft's speed slot is empty, the first question is speed, and the quick answer names "below your 10 kn minimum". Red at HEAD: the draft holds the slider speed | none | UX Researcher · `/implement` |
| FR-197 | issue | **A crash or kill mid-solve leaves no log, no record and no resume.** Also absorbs: a non-contract exception leaves no terminal record, the single run has no disk check, and retention judges "active" by a log that is not written during the solve | `SolverLauncher.cs:60-61`; `ICfdRunSubstrate.cs:475-478`; `ResumeFromCheckpointAsync` and `RecoverInterruptedRunsAsync` have no callers in `src/` or `tools/`; runs are recorded only in `PersistTerminal`; `CfdRunRetention.cs:135-142` | Copy solver output to the case log as it arrives. Write one start record before the first step. Call the existing `RecoverInterruptedRunsAsync` at start-up. Reuse the sweep's disk check | Test with a fake process runner that emits lines and never exits: the log file is non-empty before exit, and a non-terminal record exists. Test that seeds a non-terminal record: start-up reports it. Both red at HEAD. One live check: kill the app during a solve; the next start lists the run and the log's last line is within one write interval of the solver's last iteration | none | SRE · `/design-slice` |
| FR-198 | issue | **A locally computed cavitation crossing blocks a council pick only if a model cites it.** A silent reviewer makes a cavitating, lowest-drag wing the pick | `MultiModelRigorCouncil.cs:1206-1207, 1376-1386`; `ExploitationGuard.cs:51-55`; `docs/proof/wing-council-benchmark/README.md:220` | Apply the crossed-receipt rule inside `Eligible`, reusing the one definition at `WingCouncilBenchmarkRunner.cs:165` | Replay test: brief B1 with a DISCONFIRM reply that has no findings must not pick the washout wing. Red at HEAD | none | AI Systems Engineer · `/implement` |
| FR-204 | issue | **The optimizer frees thickness under a structural proxy that ignores thickness.** Only the variable bound (±0.015 t/c, floor 0.04) holds it | `OptimizationValidator.cs:93, 270-285`; `OptimizationEngine.cs:408-440, 628-647` | Gate every run with a free thickness control on the existing stiffness engine, as the goal seeker already does | Test: a search with thickness free, where the stiffness engine reports tip deflection above the baseline's, does not return that candidate. Red at HEAD | none | Design Optimization · `/implement` |
| FR-210 | risk | **A lost solver stdout lets two `Converged` criteria pass unevaluated.** The bounding count is 0 and the build-banner check is skipped. The trigger is unobserved | `SolverLauncher.cs:104-108`; `CfdCasePipelineService.cs:444`; `CfdOutputHarvester.cs:538-542` | Treat an empty solver log as "not evaluated": no `Converged` label, banner check failed | Test: a run whose captured stdout is empty and whose `postProcessing` files are complete does not carry `Converged`. Red at HEAD | none | CFD lens · `/implement` |
| FR-211 | issue | **The timeout branch skips the in-distro kill; cancel never asks the solver to write.** Whether ranks survive is Inferred | `CfdCasePipelineService.cs:436-463`; `ICfdRunSubstrate.cs:499-527`; `stopAtWriteNowSignal` is emitted and never sent | One call to the existing cancel escalation on the timeout branch. Send the write-now signal before TERM on a user cancel | Test with a fake runner that reports a timeout: the substrate's in-distro kill command was issued. Red at HEAD. After a cancel in the opt-in live check, the case holds a time directory newer than the cancel request | none | SRE · `/implement` |
| FR-218 | issue | **The PII gate is green while a public repository holds six Windows home paths.** The pattern needs a word boundary before the drive letter, and `aC:` has none | `tools/check-proof-pii.py:39-42`; `docs/proof/win-smoke-reverify/{32,34,35,36,37,41}-*.json`; `gh repo view` reports PUBLIC | Fix the pattern, add the failing string as a self-test, scrub the six files. Whether to rewrite history is the owner's decision | The gate fails on the current tree before the scrub and passes after. Red at HEAD once the pattern is fixed | owner decision on history | Privacy · `/implement` |

## Phase 2: restore proof and close the setup gap

| id | kind | title, scope and consequence | evidence | smallest remediation | acceptance and its oracle | depends on | owner · next skill |
|---|---|---|---|---|---|---|---|
| FR-207 | todo (P1) | **The `/solve` setup is a four-slot form, not an interrogation.** It never asks what the run is for; cost appears after the last answer; the spec's compute-budget question is never asked | `StudioOrchestrator.cs:613-681`; `StudioWorkspaceView.axaml.cs:6275-6400`; `cli-centric-cfd-studio.md:91` | Specify the question tree in the UI critique's section 7. A question survives only if its answer changes a setting | Studio checks, red at HEAD: a bare `/solve` asks purpose first; every point option's label holds an hours figure; the first water option equals the brief's water | FR-196 | UX Researcher · `/specify` |
| FR-208 | issue (P1) | **Nothing measures whether the council helps.** Measured: three runs, 22.5 minutes, no pick | `AssistantEvalSuite.cs` has no council case; `WingCouncilBenchmarkRunner.cs:47-51`; `docs/proof/wing-council-benchmark/README.md:44-48`; saved session | One comparison on the existing benchmark briefs: the live council's pick against the local tier's pick, on drag and wall time | A committed report gives, for each brief, both picks' drag and the council's wall time. Decision rule stated in it: the council stays the default only where it beats the local pick by more than the tier's stated uncertainty. Red at HEAD: no such report, "Live mode is not built" | FR-198 | AI Systems Engineer · `/design-slice` |
| FR-199 | issue (P2) | **Screening always uses salt water at 15 °C.** The effect on the cavitation number is under 1 % (Inferred); the cost is that the app tells the owner it ignored the brief | `WingBriefCompiler.cs:108`; `MultiFidelityGoalSeeker.cs:550-551`; saved session turn 3 | Pass the brief's water into the compiler; delete the "fixed seawater model" sentence | Test: a 22 °C brief gives a receipt whose vapour pressure is the 22 °C value. Red at HEAD | none | Hydrodynamicist · `/implement` |
| FR-200 | issue (P2) | **On adapted tips the solved shape differs from the designed shape, undisclosed, and by an unmeasured amount.** A rounded tip is meshed open | `StructuredWingMesh.cs:358-365, 397-436`; `MeshGateEvaluator.cs:83-84` | Measure r37 once. Add one "tip adapted" flag and the measured deviation to the run record. Build a surface-distance gate only if the number is material | The run record of an adapted-tip wing carries the flag and a deviation in millimetres. Red at HEAD: no such field. The limit is set from the measurement | none | Computational Geometry · `/investigate` |
| FR-201 | issue (P2) | **The mesh identity rule is broken.** `Revision` did not change when `b821a87d` moved nodes; the hash has no content term; the pins are loose. No affected stored comparison is known | `StructuredWingMesh.cs:59-68`; `TypedCaseModel.cs:268-298`; `StructuredWingMeshTests.cs:508-536` | Bump `Revision`. Add one golden content hash per fixture, one of them adapted-tip, keyed to the revision | Mutation oracle: reverting one adapted-tip clamp from `b821a87d` fails a pin. Changing a node with `Revision` unchanged fails. Red at HEAD: no adapted-tip pin exists | none | Data and Persistence · `/implement` |
| FR-202 | risk (P2) | **A wing whose X extent exceeds 1.2 root chords fails the domain gate by construction.** It fails closed | `StructuredWingMesh.cs:455-461`; `ICfdRunSubstrate.cs:427-433`; `MeshGateEvaluator.cs:64-65`; fixture `Wing(120, 72, 80, -24, 0.12)` gives 9.47 and 18.95 against 10 and 20 | Use one chord definition in both places | Build the swept fixture's mesh and evaluate the gate's domain rows: they pass. Red at HEAD (Inferred, by arithmetic) | none | CFD lens · `/investigate` |
| FR-205 | issue (P2) | **On no pick, the "review only" action promotes a revision.** The other relaxation offered is 12 % more area whatever limit binds | `StudioWorkspaceView.Wing.cs:203-236`; saved session turn 7 | Preview without promoting | Desktop check: after "Load closest candidate", the revision count is unchanged. Red at HEAD | none | UX and Accessibility · `/implement` |
| FR-209 | todo (P2) | **No cheap tier learns from RANS.** The promotion ladder has no production caller. A held-load run is not re-trimmed, so wings are compared at unequal lift | `Compare.cs:182`; `CandidateLadder.cs:216`; `WorkbenchController.cs:1703`; `StudioSolvePlan.cs:232-245` | Write one append-only predicted-against-RANS row for each converged run. The correction waits for data. Wire the ladder only if something reads a rung; otherwise delete it | Test: after a `Converged` run, one row holds the predicted and solved Cl and Cd with the run key. Red at HEAD | none | Design Optimization · `/design-slice` |
| FR-213 | issue (P2) | **Preflight runs late.** Readiness is checked after confirm; the build banner after the solve | `CfdCasePipelineService.cs:427-453`; `StudioWorkspaceView.axaml.cs:5392-5401` | Probe the solver when `/solve` opens. Read the banner from `checkMesh`, which runs first | Desktop check: with a not-ready probe, `/solve` reports it before the first question. Test: a changed build fails before the solve step. Red at HEAD | none | SRE · `/implement` |
| FR-216 | issue (P2) | **A mesh failure gives wrong advice and loses the check's name** | `CfdRunProjection.cs:146`; `OpenFoamMeshLog.cs:41` | Fix the pattern and the advice. A retry ladder is not built here: adaptive spacing is FR-083 | Test: the line `***Error in face tets` parses to its check name; the structured route's advice names only actions that exist. Red at HEAD | none | CFD lens · `/implement` |

## Phase 3: design debt and options

| id | kind | title, scope and consequence | evidence | smallest remediation | acceptance and its oracle | depends on | owner · next skill |
|---|---|---|---|---|---|---|---|
| FR-206 | issue (P2) | **Live GPU prints a blended lift number to four decimals with no qualitative label.** `cl = 0.78 × steady + 0.22 × lattice` | `LiveGpuLbmSimulator.cs:874`; `StudioWorkspaceView.LiveGpu.cs:854`; `LiveGpuContracts.cs:11`; no decision record | Show the steady estimate as the number and the lattice field as the picture: delete the blend. Add "qualitative" to the label. Record the tier's limits in one decision note | Copy check: the status format string holds no blended coefficient and the tier label contains "qualitative". Red at HEAD | none | Hydrodynamicist · `/implement` |
| FR-212 | issue (P2) | **No solve exclusion across processes.** The CLI beside the app can start a second 16-rank solve | `StudioWorkspaceView.axaml.cs:5370`; `StructuredCase.cs:22` | Reuse the lock-file pattern at `StudioStudy.cs:193`. A memory check is P3 until a failure is observed | Test: a second solve from another process is refused and names the first run. Red at HEAD | none | SRE · `/implement` |
| FR-215 | issue (P2) | **The time estimate has two definitions; no remaining time is shown** | `StudioSolvePlan.cs:36` against `StudioCopy.cs:131` and four more strings | One constant feeds every string, then the measured wall time of stored runs. Before any watchdog, check whether the solver already stops on a floating-point error | Copy check: no literal "two hours" outside the one constant. Red at HEAD | none | SRE · `/implement` |
| FR-219 | issue (P2) | **Governance records stopped on 2026-12-21 and no backlog can be trusted.** A closed P0 still read "first on resume" | `docs/notes/rulings.md:3280`; `docs/backlog/forensic-review-rev2.md` lines 99 to 166; `continuation-2026-12-17.md:5, 26` | Supersede the 12-17 continuation. Make this file the one canonical backlog and close rev2's rows into it | `check-docs.py` fails on a row whose kind and status disagree. Red at HEAD: ten such rows pass | none | Orchestrator · `/document` |
| FR-221 | issue (P2) | **Council transport.** The Anthropic allowlist lacks two current ids; a truncated reply is not retried | `ByokLlmTransport.cs:522-529, 583-703`; `MultiModelRigorCouncil.cs:949-978` | Confirm the ids exist, then add them. Reuse the eval path's truncation escalation. Schema and effort settings on four providers wait for a measured set-aside rate | The set-aside rate per stage and provider is recorded on one live run. Red at HEAD: not recorded | FR-208 | AI Systems Engineer · `/implement` |
| FR-222 | issue (P2) | **A missing stage-4 reply stops a run that stage 4 cannot change** | `MultiModelRigorCouncil.cs:576-580, 1394-1400` | Make stage 4 advisory: compute the pick without it | Test: a run whose stage-4 reply is missing still returns the deterministic pick. Red at HEAD | none | AI Systems Engineer · `/implement` |
| FR-223 | issue (P2) | **The goal seeker's default budget is not a search.** Eight evaluations for eight variables; confidence fails only below 0.50 | `MultiFidelityGoalSeeker.cs:17, 241, 566-568`; `ExploitationGuard.cs:14-16` | Raise the budget constant; local evaluations cost milliseconds. Sourced maximum lift for the catalogue is P3 | On the benchmark briefs the default run finds a feasible candidate wherever a 200-evaluation run finds one. Red at HEAD (Inferred) | FR-198 | Design Optimization · `/implement` |
| FR-226 | todo (P2) | **A single `/solve` never consults earlier runs** | `StudioPlanRunner.cs:36-49`; `CfdRunSubstrateFactory.cs:171` | Look up the ledger by run key before solving | Test: a repeated point returns the stored result with its provenance and starts no process. Red at HEAD | FR-201 | Design Optimization · `/implement` |
| FR-228 | todo (P2) | **SU2: one decision and a one-day spike.** SU2 is refused by Ruling 309 D2. The installed OpenFOAM already ships two adjoint solvers | `Su2CaseEmitter.cs:18-69`; `CfdCasePipelineService.cs:142-157`; `docs/notes/rulings.md:2253`; the review's section 3.6 | File the decision request. On a yes, run stage 0 on x64, off-product | A proof folder answers: AD executables present, `INC_RANS` SA adjoint runs on a tutorial, memory per node, and whether `adjointOptimisationFoam` runs its tutorial. A "no" ends the work | owner decision | CFD lens · `/investigate` |
| FR-229 | issue (P2) | **The accepted architecture document describes a product that no longer exists.** `docs/architecture.md` is missing; 487 of 807 dated documents are past review | `docs/architecture/application.md:156, 272-274, 423`; `AGENTS.md:4` | Run the documentation sweep and recover the architecture from code | The architecture names OpenFOAM, WSL, Studio, the council and the Live GPU tier, each claim labelled. No load-bearing document is past its review date | none | Documentation Steward · `/document` |
| FR-230 | todo (P2) | **Two accessibility blockers are Inferred and no native proof exists** | the UI critique, findings UI-05 and UI-06 and its native proof rows | One Narrator and keyboard pass over Studio, Run and Results | A recorded pass confirms or clears each of the two findings, with the announcement text observed | none | UX and Accessibility · `/investigate` |

**The twelve OpenFOAM coupling points that an SU2 product seam would have to close (for FR-228's later stages).**
The backend refusals in the pipeline; the case emit step; the step model; the launcher's app list; the
polyMesh-only writer; the mesh gate's `checkMesh` parse; `decomposePar` and `mpirun`; the banner parse; the
history-only `HarvestSu2`; the checkpoint format; the setup route; and a seam request for `CfdRun/**`.

## Phase 4: hygiene

| id | kind | title | evidence | smallest remediation | acceptance | owner · next skill |
|---|---|---|---|---|---|---|
| FR-220 | issue (P3) | **Receipts print the unit "1"** and four decimals on a screening value: "cavitation margin -1.0028 1 below the limit of 0 1" | `CouncilConvergenceCard.cs:202`; `CouncilComputeBarrier.cs:144, 150-162` | Print no unit for a dimensionless value; three significant figures. Wider wording changes are in the UI punchlist | Copy check: no receipt matches a number followed by " 1 ". Red at HEAD | UX and Accessibility · `/implement` |
| FR-224 | issue (P3) | **The `vlm-checked` rung is stamped by the tier that searched** | `OptimizationEngine.cs:17, 882-884`; `OptimizationRecord.cs:202` | Rename the rung to what it is | The rung name matches the check that ran | Design Optimization · `/implement` |
| FR-231 | issue (P3) | **A mesh route known to fail is still the CLI default** | `CfdRunVerb.cs:57` is `"gmsh"`; `TypedCaseModel.cs:27` | Default to the structured route | `cfd-run` with no mesher flag uses the structured route. Red at HEAD | Tech Lead · `/implement` |
| FR-232 | issue (P3) | **An `assume:` outlived its trigger:** "FR-071 has not joined" | `StudioSweepQueue.cs:143` | Delete the line | The line is gone | Tech Lead · `/implement` |
| FR-234 | risk (P3) | **Proof captures are 61 % of the repository** | `docs/proof` is 125.4 MB; the largest file is 13.0 MB | Move captures above a size limit out of the tree | No tracked file under `docs/proof` exceeds the limit | Release Engineer · `/investigate` |
| FR-235 | risk (P3) | **Nothing keeps a new proof folder from having no script.** The rule says a proof folder holds or names its script; older folders do not | Ruling 382 D2 (F-07); `AGENTS.md`, the proof folder line | A generated list of the folders with none, which may only shrink; the older folders are not repaired | The check fails on a new folder under `docs/proof` that holds and names no script, seen red first, and fails when the list grows | Release Engineer · `/implement` |
| FR-236 | todo (P2) | **`SPIKE-STEP-IMPORT-NURBS`: can a STEP file's NURBS surfaces be read well enough to import a foil?** | Ruling 382 D4 (F-18); the STEP code in `src/` only writes: `StepAp203Export.cs:12` | Run the spike off-product, on files with known surfaces | A folder under `docs/proof` holds a note and the script that reproduces it, and it states the measured deviation | Computational Geometry · `/investigate` |
| FR-237 | todo (P2) | **3DM import spike: can a Rhino 3DM file be read well enough to import a foil?** The foil-import spec names this spike in its fix round | Ruling 382 D4 (F-18); the product uses `Rhino3dm` to write and to read back its own files only: `Rhino3dmExport.cs:48, 109` | Run the spike off-product, on files with known surfaces | A folder under `docs/proof` holds a note and the script that reproduces it, and it states the measured deviation | Computational Geometry · `/investigate` |
| FR-238 | todo (P3) | **`SPIKE-FUSION-TIMELINE-PY`: can a Fusion script rebuild a foil as a timeline of features?** Handed back if this machine has no Fusion seat | Ruling 382 D4 (F-18); `docs/proof/cad-export-measure/README.md` says Fusion is not installed on its build host | Check for a seat first; with none, hand the row back | A folder under `docs/proof` holds a note and the script that reproduces it, or the row is handed back | Computational Geometry · `/investigate` |
| FR-239 | todo (P3) | **`SPIKE-SHAPE3D-FORMAT`: may the Shape3d format be read, and how?** The first step reads the format owner's terms. No reverse engineering before a ruling (Flagged) | Ruling 382 D4 (F-18); no ruling on the format exists | Read the terms and file a decision request | A folder under `docs/proof` holds a note and the script that reproduces it; no format work is done before the ruling | Domain Researcher · `/investigate` |
| FR-240 | todo (with Azure) | **`SPIKE-AZ-BATCH-SPOT`: does a solve survive on Azure Batch spot nodes?** Handed back with Azure: it needs credentials and spend | Ruling 382 D4 (F-18); `docs/coordination/eight-waves-rev3.md`, the Handed back table | None until the human funds Azure | A folder under `docs/proof` holds a note and the script that reproduces it | operator, then SRE · `/investigate` |

## Order

1. **Session 1, small and verified, aimed at the setup and the run:** FR-196, FR-216, FR-211, FR-213, FR-231,
   FR-202, FR-210 and FR-218. FR-198 rides with them because it carries a hard veto and is one rule.
2. **Session 2, run survival:** FR-197.
3. **Mesher:** FR-201, then FR-083 from its step 0, then FR-200.
4. **Setup:** FR-207 through `/specify`, after FR-196.
5. **Council and candidates:** FR-208 first, because its result decides how much of FR-221 to FR-223 and the tool
   loop is worth building. FR-204, FR-209 and FR-226 are independent of it.
6. **SU2:** FR-228 waits for the owner's decision.

## Sources for the SU2 facts

Read by the reviewer on 2026-12-29: the SU2 release pages (`api.github.com/repos/su2code/SU2/releases`), the
v8.6.0 `config_template.cfg`, `meson_options.txt` and `TestCases/parallel_regression_AD.py`, the documentation
pages under `su2code.github.io/docs_v7/` (Download, Build, Mesh File, Solver Setup, Custom Output, Physical
Definition, Software Components), the `Inc_Turbulent_Bend` tutorials, and issues 2606 and 3012 on the SU2
repository.
