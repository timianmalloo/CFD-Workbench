---
id: design-m3-one-mesh-slices
title: "M3 implementation plan for guarded SU2 wing runs"
type: design
status: proposed
owner: "M3"
phase: "Wave 9 · round 1c"
tags: [mesh, openfoam, su2, security, fr-377]
links:
  - { to: design-m3-one-mesh, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: proof-su2-wing-mesh, rel: depends-on }
  - { to: proof-su2-wing-run, rel: depends-on }
review-by: "2027-02-01"
summary: "Five red-first slices. Separate mesh-independent routing from conversion proof, solver qualification, process control and the offer at each entry."
---

# M3 implementation plan

**Proposed.** [Ruling 456](../notes/rulings.md#L3812) ends the band-first order. The Coordinator logs both directions before code relies on them. Security has veto before code. The Owner decides [Amendment 2](../adr/0014-openfoam-wsl2-windows-nvidia.md#L192) after its final text reaches main. Under [Ruling 387 D1](../notes/rulings.md#L3395), prepare a separate docs-only status, view and index change then. Check the ruling text with the ADR status gate. Check the combined result with check-docs before the ruling and change reach main together. Until acceptance the product refusal stands.

## What Security would allow

**Verified today.** [The policy](../../src/CfdWorkbench.Core/SolverSetup/SolverLauncherPolicy.cs#L300-L331) wraps MPI in OpenFOAM. [The substrate](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L524-L530) appends -case. [The model](../../src/CfdWorkbench.Analysis/CfdRun/CfdCaseModels.cs#L15) names a Windows-native SU2 pin. [The proof](../proof/su2-wing-run/run.py#L26-L27) uses a temporary Linux build. Neither qualifies an installed solver. [The local substrate](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L195-L209) rejects SU2 even if a request gets past the pipeline.

**Proposed delta.** Add one typed solve target, Su2Cfd, beside the [current apps](../../src/CfdWorkbench.Core/SolverSetup/SolverSetupRecords.cs#L31). Keep wsl.exe, the qualified distro, the [clean environment and private HOME](../../src/CfdWorkbench.Core/SolverSetup/SolverLauncherPolicy.cs#L302-L318) and /usr/bin/time -v. Set the working directory with WSL --cd to the validated, app-owned case directory containing the run key. Replace only the solve tail with

`/usr/bin/mpirun --allow-run-as-root -n 8 /opt/cfdw/su2-8.5.0/bin/SU2_CFD <case>/wing.cfg`

The path and eight ranks are proposals for review. Revisit the rank count if the three checks challenge it. Verify provenance and approved executable hashes per architecture and live distro before launch. Refuse unknown builds or insufficient cores. Use separate argv elements. Omit openfoam2512 and -case here. Allow no shell, search-path lookup, arbitrary MPI options, scripts, proof paths or user configuration. Convert in process. Lint typed wing.cfg against fixed keys and case-local names, including wing.su2 and restart files. Reject traversal, links and extra inputs. Keep the validated run key in the absolute configuration argument so stop and orphan scans can find the ranks. Prove containment and cleanup before enabling this target.

## Five slices, each starting with a failing test

### 1. Choose the mesh without running it

**Red** in `CfdRunCliTests.cs` and `StudioSolvePlanTests.cs`. Request Gmsh for a wing without --experiment. Separately pass an unsupported --mesher to SU2 emit. Expect a typed refusal before any write in each case. Today the CLI accepts the first and drops the second. Test the opposite branch too. OpenFOAM defaults to structured in CLI and Studio. Keep Gmsh selectable as an explicit experiment with the warning that it is unsuitable for a wing. Apply the same experiment guard to cfMesh and snappy. Refuse unsupported SU2 meshers explicitly in emit, run and harvest. Pin the honoured route in cfdw-case.json. Keep the SU2 start refusal.

**Files** — `CfdRunVerb.cs` (141, 287–305, 481, 608–610), `StudioSolvePlan.cs` (78–81), `CfdCaseModels.cs`. **Blocks** FR-246 and FR-290 closure and slice 5's defaults. No converter, force rule, volume, rank choice or SU2 run enters this test.

### 2. Bind two records to one mesh

**Hold for all three checks** in the [wing proof](../proof/su2-wing-run/README.md#L136-L148). For orthogonality -nan, compare one iteration on a box, the 75,716-node section and a small converted wing. Trace the first bad edge to cosine, normal length, marker and split. Reject nonfinite data unless this diagnostic alone is proved harmless. Explain the 38.318 and 38.316 m³ totals against 38.186 by summing signed and absolute sub-volumes by element and parent, split or native. Compare 1, 2, 6 and 8 ranks with the offline absolute sum on the small wing. Require one rank to match printed precision and explain each difference. A conversion fault stops dependent work.

**Red** in `CfdRunPipelineTests.cs` and `CfdRunEnvelopeTests.cs`. With checkpoints absent, require equal foil and mesher revisions, route, gate version and verdict, MeshHash and PolyMeshHash across two runs of one wing. Require separate backend pins and run keys. Swap each file set independently and require rejection. Old records still open. Missing or stale proof requires fresh mesh and gate.

**Files** — `TypedCaseModel.cs`, `CfdRunRecords.cs`, `CfdCasePipelineService.cs` (489–545, 797–802, 955–961), `CfdResumeGate.cs`, new `Su2WingConverter.cs`. Freeze the undecomposed polyMesh. Preserve the 57 faithful wings node for node and keep 0.04 mm rounding local to a run. The two representations share nodes. Element splits and numerical schemes differ. Neither has quantified grid uncertainty. Reopen the conversion. Check exact nodes, conforming faces, outward markers, orientation, positive signed volumes and relative volume and wetted-area errors ≤ 1e−6. Publish atomically with converter revision, split parent count including neighbours and SHA-256. **Blocks** slices 4–5 and M5's common-mesh comparison.

### 3. Give SU2 a valid case and honest result labels

**Red** in `CfdRunModelTests.cs` and `CfdHarvesterTests.cs`. Four separate FR-304 checks against [wing.cfg.in](../proof/su2-wing-run/wing.cfg.in) cover x–z inflow, halving full planform area once, SA FREESTREAM_NU_FACTOR and omission of YPLUS. Require wing.su2, the tested numerical schemes and CMy for wing pitch. Refuse SU2 sections. Feed a history that passes today's product test and fails the [offline rule](../proof/su2-wing-run/stop.py). Even a passing history cannot confer convergence.

**Files** — `Su2CaseEmitter.cs` (35–63), `CfdOutputHarvester.cs` (193–259), `CfdRunStateMachine.cs`, `CfdRunProjection.cs`, `ResultsService.cs`. Disable early Cauchy termination. The offline diagnostic alone checks contiguous history and four adjacent 200-row lift and drag windows for bands and drift at both 3,999 and 4,000. Keep “not judged” until the CFD lens approves a convergence rule. Until M5 compares forces, say “forces compared with nothing” on every SU2 result. No difference establishes agreement or validation. **Blocks** FR-304, slice 4 and M5's force reader.

### 4. Qualify, start, stop and prove use

Wait for slices 2 and 3 and Owner acceptance. Keep the OpenFOAM build and Disallowing banner checks for meshing. Pin SU2 separately and verify its own build.

**Red** in `SolverLauncherSecurityTests.cs`, `CfdSubstrateFactoryTests.cs` and `CfdRunPipelineTests.cs`. Reject a replaced Linux registration, altered executable, injected argument, short or unknown memory, failed mesh gate or wrong consent before spawn. Capture the exact allowed argv. Kill a live test run and require a clean scan, including all ranks. Refuse a changed checkpoint or mesh on resume and harvest. A planted swap during a run must fail even if reversed before exit.

**Files** — `CfdCaseModels.cs` (15, 72–85), `SolverSetupRecords.cs`, `StepSelector.cs` (199–212), `CfdRunSubstrateFactory.cs` (139–147), `SolverLauncherPolicy.cs`, `SolverLauncher.cs`, `ICfdRunSubstrate.cs` (195–209, 351–352, 560–634), `CfdCasePipelineService.cs` (323, 399, 419, 434, 453, 695, 904), `CfdResumeGate.cs` (81, 143), `CfdOutputHarvester.cs` (295–300). Keep the root lock and start log. Check the host and guest twice as in the [design](m3-one-mesh.md). Record stage times, memory peaks, ranks, stop outcome and restart lineage per attempt. Verify restart contents and identity beyond a nonempty file.

Require the started process to read the approved mesh digest and attest the bytes consumed. Match it to the approved conversion and hashes before and after the run. Reject mismatches. A history, manual harvest or missing receipt says “mesh not proven”. No checkpoint or result reuse on that evidence. A nonempty restart file alone proves neither its source nor its completeness. **Blocks** all SU2 offers in slice 5 and M5 product runs. Security must review the process proof on each supported architecture.

### 5. Offer the same guarded choice at each entry

After slices 1 and 4, keep each entry closed until its own tests pass.

**Red** in `StudioSolveTests.cs`, `CfdRunPathTests.cs`, `StudioSolveCliTests.cs`, `StudioSweepCliTests.cs` and `CfdRunCliTests.cs`. Drive every [entry](m3-one-mesh.md) with no selection, then SU2. Remove one applicable guard at a time. Require no offer, a coded refusal on explicit request and zero starts. Test the tip button, flag, result warning, speed overrides, unknown disk, cancellation, interrupted sweep and retry in both directions between console and window where supported. Verify labels after reopening.

**Files** — `CfdCaseRun.cs` (24–35, 59–66), `WorkbenchController.cs`, `RunWorkspaceView.axaml.cs`, `StudioWorkspaceView.axaml.cs` (967, 3108, 3510, 5290, 5332), `StudioWorkspaceView.Sweep.cs`, `StudioSlashCommandParser.cs` (544–546), `StudioSolveConsole.cs`, `CfdRunVerb.cs`, `StudioSolvePlan.cs`, `StudioPlanRunner.cs` (74–85), `StudioStudy.cs` (55, 612–616), `StudioSweepQueue.cs` (59, 84–86, 127–165, 177–225). The window consumes consent at confirm. The console consumes it on confirm or directly on sweep. Keep the [result flag](../../src/CfdWorkbench.Analysis/CfdRun/CfdRunProjection.cs#L120) separate from the [command flag](../../src/CfdWorkbench.Cli/CfdRunVerb.cs#L113) and the recorded consent. Pin the solver in each study and attempt. Recheck saved speeds and consent on resume. Budget remaining disk including conversion. Prevent reuse across solvers or without proof, including before the pipeline. **Blocks** FR-377 delivery and downstream Studio and CLI use. M2 tip work can proceed independently. M5 owns comparison.
