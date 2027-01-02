---
id: design-m3-one-mesh
title: "One accepted wing mesh for OpenFOAM and SU2"
type: design
status: proposed
owner: "M3"
phase: "Wave 9 · conditional review"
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
summary: "OpenFOAM stays the default. Offer SU2 wing runs only behind the same guards, after the three conversion checks and Security review."
---

# One wing mesh for both solvers

**FR-377.** The human chose OpenFOAM as default. [Ruling 456](../notes/rulings.md#L3812) directs the product to start SU2 in the same places under the same guards. [Amendment 2](../adr/0014-openfoam-wsl2-windows-nvidia.md#L192) is proposed. **Hide SU2 wherever a guard is missing.** Refuse explicit requests there.

**Verified at bf7b806fb.** Fresh wing solves share MeshGate, stop and a sealed record. None checks free RAM. Only sweeps check free disk. SU2 starts are [blocked](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L321-L328).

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

**Existing rules to reuse.** [Studio limits](../../src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs#L160-L168) are 6–30 kn, above 25 only with --experiment. Check water and angle when planning, including every sweep speed. The [tip rule](../../src/CfdWorkbench.Core/CfdRun/WingShapeRule.cs#L36-L75) includes sampling margin. Flag results beyond 0.3 mm. Beyond 3 mm require matching surface and distance by button or --squared-tip in mm. [Remeasure](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L396-L404) each structured wing.

**SU2 work.** [Live setup](../../src/CfdWorkbench.Analysis/CfdRun/CfdRunSubstrateFactory.cs#L139-L147) checks the WSL2 survey. If the [latest OpenFOAM smoke test](../../src/CfdWorkbench.Core/SolverSetup/StepSelector.cs#L199-L212) passed in WSL, its registration must still match. No stored test also passes. Add live SU2 qualification even for cfd-run. Reuse [MeshGate](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L489-L545), [disk pauses](../../src/CfdWorkbench.Analysis/Studio/StudioSweepQueue.cs#L177-L187), [cancellation](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L904-L915) and [sealed records](../../src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs#L955-L961). Write SU2 memory and disk estimates, rank cleanup, restart validation and mesh receipts.

**New memory guard.** Show “Solve time unknown” before start. [Conversion](../proof/su2-wing-mesh/README.md#L277) took 444 s and 0.91 GB. [Eight ranks](../proof/su2-wing-run/README.md#L150) peaked at 31.5 GiB sampled, shared pages counted repeatedly. Estimate 6.7 KiB/node provisionally. Check host and guest before start and with exact nodes before conversion. Short or unknown means pause, change machine or cancel.

**Three checks pending.** Explain orthogonality `-nan`, +0.35% volume and rank differences before any converted solve. Freeze the gated polyMesh, verify conversion, then publish atomically. Both records pin MeshHash and PolyMeshHash, with distinct solver keys. Reject swaps. Remesh stale or unproven inputs. Without the process reading the approved hash, show **mesh not proven**.

**Security veto before code.** Propose only `/opt/cfdw/su2-8.5.0/bin/SU2_CFD` with wing.cfg via fixed MPI in the qualified distro. See [argv, checks and five slices](m3-one-mesh-slices.md). Every SU2 result says **forces compared with nothing** until M5 and **convergence not judged** until the CFD lens approves a rule. Never call a difference agreement.
