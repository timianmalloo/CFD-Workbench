---
id: design-m3-one-mesh
title: "One accepted wing mesh for OpenFOAM and SU2"
type: design
status: proposed
owner: "M3"
phase: "Wave 9 · round 1d"
tags: [mesh, openfoam, su2, fr-377]
links:
  - { to: forensic-review-rev5-backlog, rel: implements }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: relates-to }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: depends-on }
  - { to: proof-su2-wing-mesh, rel: depends-on }
  - { to: proof-su2-wing-run, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-02-01"
summary: "OpenFOAM stays the default. SU2 requires a qualified Linux build, an unprivileged launch and regenerated inputs. Stock SU2 results keep the mesh warning."
---

# One wing mesh for both solvers

**FR-377.** OpenFOAM stays the default. Ruling 456 requires the same wing entries and guards. Hide SU2 and refuse requests wherever one is missing. [Amendment 2](../adr/0014-openfoam-wsl2-windows-nvidia.md#L192) was accepted by Ruling 461. [Amendment 3](../adr/0014-openfoam-wsl2-windows-nvidia.md#L242) proposes our published Linux builds and one process with eight OpenMP threads. The plan below depends on its acceptance. Ruling 468 permits setup code now and withholds release downloads until acceptance.

**Verified at 53944df01.** [SU2 is blocked](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L321-L328). Fresh wing solves share MeshGate, stop and sealed records. None checks RAM. Only sweeps check disk.

| Start and source line | Setup, speed and tip consent today | Stop, restart and record |
|---|---|---|
| Run window [Run / Retry 715–806](../../src/CfdWorkbench.Desktop/Run/RunWorkspaceView.axaml.cs#L715-L806) | Live, water and angle limit, button or intact prior consent | Cancel. Retry rebuilds the same key and links a new run. |
| Studio /solve confirm [window 5220–5264](../../src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs#L5220-L5264), [console 147–169](../../src/CfdWorkbench.Cli/StudioSolveConsole.cs#L147-L169) | Live per plan, Studio limits, button or flag in window, flag in console | Stop or Ctrl+C. Record per new point. |
| /solve sweep [window 86–109](../../src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.Sweep.cs#L86-L109), [console 218–239](../../src/CfdWorkbench.Cli/StudioSolveConsole.cs#L218-L239) | Live per case, Studio limits per speed, confirmed consent stored with study | Stop now or pause after point. Log attempts. |
| /solve resume [window 47–59](../../src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.Sweep.cs#L47-L59), [console 244–252](../../src/CfdWorkbench.Cli/StudioSolveConsole.cs#L244-L252) | Same live and disk checks. Reuse saved speeds and consent | Lock, check foil and key, scan orphans, restart points. |
| [cfd-run run 206–220](../../src/CfdWorkbench.Cli/CfdRunVerb.cs#L206-L220), [677–689](../../src/CfdWorkbench.Cli/CfdRunVerb.cs#L677-L689) | Folder check, no live test. Tip flag. Speed override [--beyond-checked-limit](../../src/CfdWorkbench.Cli/CfdRunVerb.cs#L218) | Ctrl+C. Save run and override to --out. |
| [Guided check 207–214](../../src/CfdWorkbench.Desktop/Assistant/AssistantComponent.cs#L207-L214) | Live. Section only, like section Run and CLI | Cancel, run record. No SU2. |
| [Checkpoint API 585–664](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L585-L664) | No product caller. Recheck case, gate, files and consent | Cancel, child run. No live or speed check. |
| [Setup smoke 326–346](../../src/CfdWorkbench.Analysis/SolverSetup/SolverLauncher.cs#L326-L346) | Cavity, checkMesh then icoFoam | Cancellable setup test only. |

**Keep the limits.** [Studio](../../src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs#L160-L168) checks water, angle and every speed (6–30 kn, --experiment above 25). [Remeasure](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L396-L404) structured wings with [sampling margin](../../src/CfdWorkbench.Core/CfdRun/WingShapeRule.cs#L36-L75). Flag deviations above 0.3 mm. Above 3 mm require matching surface and distance by button or --squared-tip in mm.

**Mesh.** Before any converted solve, explain orthogonality -nan and reconcile the single process's volume with independent signed and absolute sums. Check whether the earlier 0.35% excess recurs. No partition halos enter this check. Freeze the gated polyMesh. Verify conversion before atomic publication. Share MeshHash and PolyMeshHash across distinct solver keys. Remesh stale inputs.

**Budget.** Show “Solve time unknown”. [Conversion](../proof/su2-wing-mesh/README.md#L277) took 444 s and 0.91 GB. The [earlier MPI sample](../proof/su2-wing-run/README.md#L150) counted shared pages repeatedly. Retire its 6.7 KiB/node estimate for SU2. Real-wing speed and peak memory for one process on 6.7 million cells remain unmeasured. Check host and guest RAM and disk before start and again at exact node count before conversion. Pause if short or unknown.

**Security verdict** at `f6036a2a8` — **PASS WITH CONDITIONS**. Security cleared the design of Amendment 2 and [slices 2–6](m3-one-mesh-slices.md) for coding. The new publication and threaded launch still need review. Both SU2 refusals stay through slice 4. Only its fixed smoke test may start SU2 through the product during those slices. Slice 5 requires Security review of the code and live receipts from each architecture before either refusal can be lifted. Slice 6 offers SU2 only on architectures that passed slice 5 and still match the live qualification.

- **Install.** The app ships no SU2. Only setup, with the person's consent, fetches our separate release. Pin archive and executable SHA-256 per architecture. Only root writes `/opt/cfdw/su2-8.5.0` and its ancestors. Require one NACA0012 smoke per live registration with eight threads observed in one process, plus undo evidence per architecture.
- **Each start.** Recheck live registration, architecture, pins, executable bytes, permissions, UID and the fixed [launch settings](m3-one-mesh-slices.md). Require matching smoke evidence for wings. Reject foreign folders and imported receipts. Rebuild wing.cfg from the trusted record in app data, never from the project file. Match wing.su2 and any restart to recorded hashes. Prevent the SU2 user from writing or replacing any of these inputs.
- **Evidence.** Record requested and observed thread counts for each attempt. Launcher hashes before and after cannot prove what stock SU2 read. Keep **mesh not proven**.
- **Identity.** Provision an unprivileged SU2 user and retest staging and stop. OpenFOAM still risks root access. Mounted Windows files remain exposed.
- **HOME.** Create a fresh private directory outside the case every time.

Every SU2 result says **forces compared with nothing** until M5 and **convergence not judged** until the CFD lens approves a rule. Never call a difference agreement. M5 measures wing time and peak memory on both architectures and compares forces at the fixed thread count. The short smoke cannot establish wing performance or convergence.
