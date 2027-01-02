---
id: design-m3-one-mesh-slices
title: "M3 implementation plan for guarded SU2 wing runs"
type: design
status: proposed
owner: "M3"
phase: "Wave 9 · round 1d"
tags: [mesh, openfoam, su2, security, fr-377]
links:
  - { to: design-m3-one-mesh, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: proof-su2-wing-mesh, rel: depends-on }
  - { to: proof-su2-wing-run, rel: depends-on }
  - { to: proof-su2-stage0, rel: relates-to }
  - { to: design-setup-resilience, rel: relates-to }
review-by: "2027-02-01"
summary: "Security cleared Amendment 2 and slices 2–6 for coding with conditions. Both SU2 refusals stay through slice 4. Only its fixed smoke test may start SU2 then. Slice 6 offers SU2 only where slice 5 passed."
---

# M3 implementation plan

**Proposed.** Ruling 456 ends the band-first order. The Coordinator logs both directions before code relies on them. The Owner decides [Amendment 2](../adr/0014-openfoam-wsl2-windows-nvidia.md#L192) after its final text reaches main. Under Ruling 387 D1, prepare a separate docs-only status, view and index change then. Check the ruling text with the ADR status gate. Check the combined result with check-docs before the ruling and change reach main together.

**Security verdict** at `f6036a2a8` — **PASS WITH CONDITIONS**. Security cleared its design veto for Amendment 2 and slices 2–6. This authorises coding only. Keep both the pipeline and local substrate refusals through slices 2–4. During those slices the product may start SU2 only for slice 4's fixed smoke test.

## What the code does today

**Verified at 53944df01.** The [SU2 pin](../../src/CfdWorkbench.Analysis/CfdRun/CfdCaseModels.cs#L15) says win-native with a zero hash. The [catalogue](../../src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs#L392-L395) pins a Windows OpenMP zip. [Setup](../../src/CfdWorkbench.Analysis/SolverSetup/SetupExecutor.cs#L292-L303) runs only the OpenFOAM route. The [ARM64 proof](../proof/su2-stage0/README.md#L79-L89) used a scratch build. [Upstream 8.5.0](https://github.com/su2code/SU2/releases/expanded_assets/v8.5.0) lists no dedicated Linux ARM64 archive.

An edited wing.cfg cannot start today. The [emitter](../../src/CfdWorkbench.Core/CfdRun/Su2CaseEmitter.cs#L65-L69) lists only case.cfg. [Resume](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L593-L613) compares model and mesh identities. [Checkpoint validation](../../src/CfdWorkbench.Analysis/CfdRun/CfdOutputHarvester.cs#L287-L301) hashes the manifest and requires a nonempty restart_flow.dat. Neither checks the configuration or restart bytes against a trusted digest. The [disk mesh check](../../src/CfdWorkbench.Analysis/CfdRun/CfdResumeGate.cs#L143-L151) is OpenFOAM-only. The [substrate](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L193-L209) still refuses SU2. Enabling it alone would expose this gap.

| Route | Current evidence | Recommendation |
|---|---|---|
| SU2 | [Proof runner](../proof/su2-wing-run/run.py#L313-L338) uses a scratch build | Explicit unprivileged cfdw-su2 for smoke, solve, signals and scans from day one. No root fallback. |
| OpenFOAM | [Solve](../../src/CfdWorkbench.Core/SolverSetup/SolverLauncherPolicy.cs#L300-L331) sets USER but omits --user. [MPI permits root](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L351-L352). [Signals](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L394) and [scans](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L613) explicitly [select root](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L640-L646). | [Setup hardening](setup-resilience.md#L397-L406) owns migration. Repeat section, parallel wing and stop tests as non-root. Retain dictionary and banner checks. |
| Both | [ARM64 handoff](../proof/w6a-valid-case/HANDOFF.md#L381-L386) records root as default. [Setup review](setup-resilience.md#L417-L418) records Windows file access. [Staging](../../src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs#L228-L234) and [resume](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L659) put HOME inside the run. | Verify effective UID per machine. Mounted Windows files remain exposed even without Linux root. Give both routes fresh external homes. |

[Live setup](../../src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs#L139-L147) checks the WSL2 survey. A [successful OpenFOAM smoke](../../src/CfdWorkbench.Core/SolverSetup/StepSelector.cs#L199-L212) binds the registration, but a missing smoke can pass. Require positive live SU2 qualification even for cfd-run. Reuse [MeshGate](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L489-L545), [disk pauses](../../src/CfdWorkbench.Analysis/Studio/StudioSweepQueue.cs#L177-L187), [stop](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L904-L915) and [record sealing](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L955-L961).

## Six slices

### 1. Choose the mesh without running it

**Red** in `CfdRunCliTests.cs` and `StudioSolvePlanTests.cs`. Request Gmsh for a wing without --experiment. Separately pass an unsupported --mesher to SU2 emit. Expect a typed refusal before any write in each case. Today the CLI accepts the first and drops the second. Test the opposite branch too. OpenFOAM defaults to structured in CLI and Studio. Keep Gmsh selectable as an explicit experiment with the warning that it is unsuitable for a wing. Apply the same experiment guard to cfMesh and snappy. Refuse unsupported SU2 meshers explicitly in emit, run and harvest. Pin the honoured route in cfdw-case.json. Keep the SU2 start refusal.

**Files** — `CfdRunVerb.cs` (141, 287–305, 481, 608–610), `StudioSolvePlan.cs` (78–81), `CfdCaseModels.cs`. **Blocks** FR-246 and FR-290 closure and slice 6's defaults. No converter, force rule, volume, rank choice or SU2 run enters this test.

### 2. Bind two records to one mesh

**Red** in `CfdRunPipelineTests.cs` and `CfdRunEnvelopeTests.cs`. With checkpoints absent, require equal foil and mesher revisions, route, gate version and verdict, MeshHash and PolyMeshHash across two runs of one wing. Require separate backend pins and run keys. Swap each file set independently and require rejection. Old records still open. Missing or stale proof requires fresh mesh and gate.

**Offline only pending all three checks** in the [wing proof](../proof/su2-wing-run/README.md#L136-L148). For orthogonality -nan, compare one iteration on a box, the 75,716-node section and a small converted wing. Trace the first bad edge to cosine, normal length, marker and split. Reject nonfinite data unless this diagnostic alone is proved harmless. Explain the 38.318 and 38.316 m³ totals against 38.186 by summing signed and absolute sub-volumes by element and parent, split or native. Compare 1, 2, 6 and 8 ranks with the offline absolute sum on the small wing. Require one rank to match printed precision and explain each difference. A conversion fault stops dependent work.

**Files** — `TypedCaseModel.cs`, `CfdRunRecords.cs`, `CfdCasePipelineService.cs` (489–545, 797–802, 955–961), `CfdResumeGate.cs`, new `Su2WingConverter.cs`. Freeze the undecomposed polyMesh. Preserve the 57 faithful wings node for node and keep 0.04 mm rounding local to a run. The two representations share nodes. Element splits and numerical schemes differ. Neither has quantified grid uncertainty. Reopen the conversion. Check exact nodes, conforming faces, outward markers, orientation, positive signed volumes and relative volume and wetted-area errors ≤ 1e−6. Publish atomically with converter revision, split parent count including neighbours and SHA-256. **Blocks** slices 5–6 and M5's common-mesh comparison.

### 3. Give SU2 a valid case and honest result labels

**Red** in `CfdRunModelTests.cs` and `CfdHarvesterTests.cs`. Four separate FR-304 checks against [wing.cfg.in](../proof/su2-wing-run/wing.cfg.in) cover x–z inflow, halving full planform area once, SA FREESTREAM_NU_FACTOR and omission of YPLUS. Require wing.su2, the tested numerical schemes and CMy for wing pitch. Refuse SU2 sections. Feed a history that passes today's product test and fails the [offline rule](../proof/su2-wing-run/stop.py). Even a passing history cannot confer convergence.

**Red for size.** Accept valid history.csv at 16 MiB. Refuse the next byte even on a growing file or one long line. Count bytes before decoding or splitting on every harvest path. The proposed cap replaces an [unbounded read](../../src/CfdWorkbench.Analysis/CfdRun/CfdOutputHarvester.cs#L694-L699).

**Files** — `Su2CaseEmitter.cs` (35–63), `CfdOutputHarvester.cs` (170–259), `CfdRunStateMachine.cs`, `CfdRunProjection.cs`, `ResultsService.cs`. Disable early Cauchy termination. The offline diagnostic alone checks contiguous history and four adjacent 200-row lift and drag windows for bands and drift at both 3,999 and 4,000. Keep “not judged” until the CFD lens approves a convergence rule. Until M5 compares forces, say “forces compared with nothing” on every SU2 result. No difference establishes agreement or validation. **Blocks** FR-304, slice 5 and M5's force reader.

### 4. Install and qualify Linux SU2

**Red** in `SetupExecutorTests.cs` and `SetupExecutorLiveProof.cs`. Require install, smoke and undo on both architectures. Change one archive byte, replace the executable, make its parent writable, switch architecture or distro registration, or supply eight serial successes. Each must leave SU2 unavailable. Undo must leave OpenFOAM working.

**Proposed recipe.** Build Linux x86_64 and aarch64 separately on native builders from [8.5.0 commit 12eb826f049ef7f67df974dfcb44cf36ee07c0f8](../proof/su2-stage0/README.md#L84). Lock source, dependencies, compiler and Open MPI versions. Run `./meson.py setup build -Dwith-mpi=enabled --prefix=/opt/cfdw/su2-8.5.0` then `DESTDIR=/stage ./ninja -C build install` in the isolated build environment. Require [MPI explicitly](https://github.com/su2code/SU2/blob/v8.5.0/meson_options.txt#L1). Package one archive per architecture. Pin its SHA-256 and the SU2_CFD SHA-256 in the reviewed catalogue.

**One experiment on two machines.** The release hashes, runtime compatibility and reference result are unknown. On clean x64 and ARM64 distros build, record both digests, install, run the same fixed small unconverted case and undo. Before qualifying either architecture, require reviewed nonzero pins, a check of the locked dependencies for known vulnerabilities, and live smoke and undo receipts from that architecture. Require the scalar to match an independent reference within a declared tolerance. Missing pins or a failed smoke block that architecture. Never learn pins from the user's installation.

- Verify the archive before extraction. Reject links and escaping paths. Setup alone promotes verified files under /opt/cfdw/su2-8.5.0. Only root may write the tree or its ancestors. Recheck the executable hash at every start.
- Smoke under the launch contract below. Require one [SU2 performance summary](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/drivers/CDriver.cpp#L448-L456) with WRT_PERFORMANCE enabled and Cores equal to 8, one success, one complete history and the expected scalar. Eight PIDs alone prove nothing.
- Bind qualification to registration, architecture, MPI and both hashes. Undo or failure revokes it and removes only owned additions after ranks exit. Never unregister the shared distro.
- Add SU2 to `THIRD-PARTY-NOTICES.md`. Before qualification, include the [LGPL 2.1 or later](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/SU2_CFD.cpp#L13-L16) text and corresponding source with build scripts. Fail packaging if missing.

**Files** — `RouteCatalogue.cs`, `SetupExecutor.cs`, `StepSelector.cs`, `CfdCaseModels.cs`, `SolverLauncherPolicy.cs`, `SolverLauncher.cs`. Implement shared identity and HOME controls here for smoke, with their negative tests below. **Blocks** launches in 5 and offers in 6.

### 5. Control each start and record the evidence

**Red** in `SolverLauncherSecurityTests.cs`, `CfdSubstrateFactoryTests.cs`, `CfdRunPipelineTests.cs` and `CfdHarvesterTests.cs`. Test each fault separately. Require zero spawns on preflight refusal.

| Red test first | Required result |
|---|---|
| As cfdw-su2, try to write in place and separately to replace each of wing.cfg, wing.su2 and the input restart. | Deny both operations on every file, including replacement by renaming over it. |
| Edit wing.cfg without changing the manifest, then retry and resume. Swap wing.su2 or one restart byte separately. | Only configuration regenerated from the record reaches the solver. Either hash mismatch refuses launch. |
| Supply the trusted record only in the project file, import a genuine receipt or supply a copied case with a matching key. | Refuse without a trusted record in app data. Never trust imported receipts or start a foreign folder. |
| Swap the mesh at exit, then in a separate trial restore it before exit. Replay another attempt’s receipt. | Reject mismatches and replay. Equal snapshots after restoration still show **mesh not proven**. |
| Omit --user, resolve to UID 0, add a root override or inject an argument. | Refuse. Capture exact argv and actual nonzero UID for smoke, solve, stop and scan. |
| Plant .home/.openmpi/mca-params.conf in the previous case. Resume twice. | Different clean HOME paths outside the case. No planted [MPI setting](https://github.com/open-mpi/ompi/blob/v4.1.6/opal/mca/base/mca_base_var.c#L385-L392) affects any rank, even on builds that read user settings. |
| Supply absolute config paths of 399 and 400 UTF-8 bytes, including multibyte names. | Accept 399 if otherwise valid. Refuse ≥400 bytes, reserving NUL for the [unchecked copy](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/SU2_CFD.cpp#L38-L78) into [400 bytes](https://github.com/su2code/SU2/blob/v8.5.0/Common/include/option_structure.hpp#L73). |
| Change registration or binary, fail MeshGate, remove consent or exhaust memory. Stop a live run. | Refuse unsafe starts. On stop, reap every rank and require a clean orphan scan. |

**Launch contract.** Before lifting either SU2 refusal, require slices 2–4, Owner acceptance and a pass on every red test in the table. Security must review the code and live receipts from each architecture. Retain OpenFOAM build, dictionary and Disallowing checks for meshing. Add one typed target Su2Cfd. Use separate argv elements, the qualified distro and an app-owned Linux attempt directory.

`wsl.exe -d <distro> --user cfdw-su2 --cd <case> -e /usr/bin/env -i <fixed environment> /usr/bin/time -v /usr/bin/mpirun -n 8 /opt/cfdw/su2-8.5.0/bin/SU2_CFD <case>/wing.cfg`

Use the [allow-list](../../src/CfdWorkbench.Core/SolverSetup/SolverLauncherPolicy.cs#L302-L311) with USER and LOGNAME set to cfdw-su2. Create an empty mode 0700 HOME under a protected Linux parent outside the case per start. Remove it after ranks exit, including on failure. For OpenFOAM retain only the generated controlDict in its new HOME. Never pass --allow-run-as-root or its environment equivalents to SU2. No shell, PATH lookup, arbitrary MPI options, proof paths, openfoam2512 wrapper or [appended -case](../../src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs#L524-L530). Refuse insufficient cores. Revisit eight ranks if the conversion checks challenge them.

**Cost of least privilege.** Setup provisions an account without sudo. Stage inputs and collect outputs across the Windows/Linux boundary, grant only required access and retest MPI, stop and cleanup on both architectures. Keep the run key in the absolute path. Scope signals and scans to that user and run. Only SU2 setup needs root.

**Inputs.** Under the run lock use a trusted record in app data outside the case, never in the project file. Prevent cfdw-su2 from writing or replacing wing.cfg, wing.su2 or the input restart. Create a new attempt directory even on resume. Convert in process. Regenerate and lint wing.cfg from typed values every start, allowing only fixed keys and local names. Reject traversal, links and extra inputs. Match staged wing.su2 against the conversion SHA-256 in that record. Seal the restart digest at validated checkpoint creation. For resume also require a complete, format-validated restart matching the sealed local checkpoint SHA-256, solver, case, mesh and parent attempt. Refuse missing evidence. Never use hashes supplied by the case itself.

**Evidence.** The launcher records the attempt ID and hashes wing.su2 immediately before spawn and after all ranks exit. Match both to the conversion and recheck on harvest. Fail mismatches. This proves equality only at observation times. It cannot detect a swap reversed between reads or attest bytes consumed by stock SU2_CFD. Keep **mesh not proven** on every stock result, including manual harvest and reopen. A launcher receipt cannot authorize proven-mesh reuse or comparison.

**Files** — `SolverSetupRecords.cs`, `CfdRunSubstrateFactory.cs` (139–147), `SolverLauncherPolicy.cs`, `SolverLauncher.cs`, `ICfdRunSubstrate.cs` (195–209, 351–352, 560–646), `CfdCasePipelineService.cs` (323, 489–545, 659, 695, 904–915, 955–961), `CfdResumeGate.cs`, `CfdOutputHarvester.cs`, `CfdRunRecords.cs`. Keep the start log. Apply the [resource checks](m3-one-mesh.md) twice. Record stage times, memory peaks, ranks, stop outcome and restart lineage per attempt. **Blocks** slice 6 and M5 product runs pending Security review on both architectures.

### 6. Offer the same guarded choice at each entry

**Red** in `StudioSolveTests.cs`, `CfdRunPathTests.cs`, `StudioSolveCliTests.cs`, `StudioSweepCliTests.cs` and `CfdRunCliTests.cs`. After slice 1, offer SU2 only on architectures that passed slice 5. On an architecture that failed or lacks evidence, require no offer and a coded refusal with zero starts. On each passing architecture, drive every [entry](m3-one-mesh.md) with no selection, then SU2. Remove one applicable guard at a time. Require no offer, a coded refusal on explicit request and zero starts. Test the tip button, flag, result warning, speed overrides, unknown disk, cancellation, interrupted sweep and retry in both directions between console and window where available. Verify all three labels after reopening.

**Files** — `CfdCaseRun.cs` (24–35, 59–66), `WorkbenchController.cs`, `RunWorkspaceView.axaml.cs`, `StudioWorkspaceView.axaml.cs` (967, 3108, 3510, 5290, 5332), `StudioWorkspaceView.Sweep.cs`, `StudioSlashCommandParser.cs` (544–546), `StudioSolveConsole.cs`, `CfdRunVerb.cs`, `StudioSolvePlan.cs`, `StudioPlanRunner.cs` (74–85), `StudioStudy.cs` (55, 612–616), `StudioSweepQueue.cs` (59, 84–86, 127–165, 177–225). The window consumes consent at confirm. The console consumes it on confirm or directly on sweep. Keep the [result flag](../../src/CfdWorkbench.Analysis/CfdRun/CfdRunProjection.cs#L120) separate from the [command flag](../../src/CfdWorkbench.Cli/CfdRunVerb.cs#L113) and the recorded consent. Pin the solver in each study and attempt. Recheck saved speeds and consent on resume. Budget remaining disk including conversion. Prevent reuse across solvers or without proof, including before the pipeline. **Blocks** FR-377 delivery and downstream Studio and CLI use. M2 tip work can proceed independently. M5 owns comparison.
