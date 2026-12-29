---
id: proposal-solver-resilience-and-council
title: "Proposal: Solver posture, OpenFOAM trust, and council convergence"
type: doc
status: proposed
owner: "@malla"
phase: "proposal — /create-proposal (exploratory, not an accepted specification)"
tags: [proposal, openfoam, su2, meshing, council, resilience, ai, hydrofoil]
links:
  - { to: proposal-gpu-accelerated-simulation, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: spec-solver-time, rel: relates-to }
  - { to: proposal-multi-model-rigor-foil-design, rel: relates-to }
  - { to: adr-0020-compute-mediated-multi-model-rigor-council, rel: depends-on }
review-by: "2027-06-29"
summary: >-
  Exploratory proposal (not an accepted specification) on what each solver in CFD-Workbench
  may decide, why SU2 stays off the production claim, and the smallest changes that make
  OpenFOAM runs more reliable and the design council more likely to name one admissible foil.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Proposal: Solver posture, OpenFOAM trust, and council convergence

> **Exploratory proposal. Not an accepted specification.**
> Nothing here is a ruling, a build order, or permission to change ADR-0014.
> Facts below were read at commit `0eb9f4ef` (main, 2026-12-29) unless a row says otherwise.
> **Verified** means this session opened the file and saw the line.
> **Inventory** means a read-only route pass cited the line; the parent did not re-open that line.
> **Inferred** is a model, not a measurement. **Not recorded** means the repo does not store the number.
> A concurrent session has uncommitted review files in the primary checkout. This proposal does not use them and does not commit them.

- **Status:** Proposed
- **Directed parts:** On 2026-12-29 the human directed parts of sections 5 to 8 into the eight-waves plan; the directed list is in Ruling 378; the rest remains a proposal.
- **Date:** 2026-12-29
- **Companion views:** [Interactive review](solver-resilience-and-council-interactive.html) · [Static render](solver-resilience-and-council.html)
- **Reads:** [SU2 and GPU time proposal](gpu-accelerated-simulation.md) · [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md) · [Solver-time spec](../specs/solver-time.md) · [Council proposal](multi-model-rigor-foil-design.md) · [ADR-0020](../adr/0020-compute-mediated-multi-model-rigor-council.md)

## 1. Problem and audience

A designer can screen a wing in process, then launch one 16-rank OpenFOAM case. The council that is supposed to choose that case has terminal outcomes that name no pick. How often those outcomes happen is **Not recorded**. SU2 is present as an emitter, a schema value, and a timing proposal, and absent as a solver the product will launch.

The audience is the person who runs Studio on Windows x64 or Windows ARM64, pays for their own model keys, and wants one foil candidate that is honest about what was computed.

Two jobs are getting mixed:

1. **Which physics is allowed to publish a force.** Today that is one OpenFOAM case, with a fixed label.
2. **Which route finishes an accepted case soonest.** That question has a measurement path. It does not choose the production backend.

## 2. What each solver is allowed to decide

Studio will plan only a steady Spalart–Allmaras wing, a structured mesh, and the CPU GAMG arm. Any other mesher or a graphics-card arm is refused before staging (`StudioSolvePlan.cs:58-81`, **Verified**). The launch path refuses every backend except OpenFOAM ESI (`ICfdRunSubstrate.cs:170-172`, **Verified**).

| Route | What it may support | What it must not support | Status |
|---|---|---|---|
| Panel method | Section pressure and inviscid lift | Viscous drag, 3D RANS, free surface | In product. Identity is 200 panels; the optimizer's cavitation area uses 100 (**Inventory**, `PanelMethod.cs:24-27`, `OptimizationEngine.cs:34`) |
| Vortex lattice + strip + NeuralFoil | Attached-flow strip forces and a section polar inside the NeuralFoil bracket | Stall, ventilation, a 3D RANS coefficient | Product local hydro (**Inventory**) |
| Cavitation screen on panel Cp | A sheet-cavitation screen | Inception, tip-vortex cavitation, or "cavitation-free" | Derived, not stored on the run (**Inventory**, `Cavitation.cs:11-28`) |
| Goal seek and the council | A ranked screening wing. Every council result is sealed `Tier2UnverifiedFor3dRans` | A 3D RANS claim, or a self-started OpenFOAM run | In product (**Verified** seal at `MultiModelRigorCouncil.cs:65`; **Inventory** for the goal seeker) |
| OpenFOAM ESI v2512, structured half wing, `simpleFoam`, GAMG | Steady incompressible RANS on that mesh, after the mesh gate | Free surface, cavitation, transition, a second mesh, an independent experiment | The only launched backend (**Verified** ADR-0014 decisions 1–5) |
| petsc4Foam GPU pressure | Nothing in Studio today | A default, or a time copied from a 14,336-cell test | Accepted as a future arm. Not emitted. Studio says the graphics-card solver is not connected (**Verified** `StudioSolvePlan.cs:58-59`; ADR-0014 lines 50–54) |
| SU2 emitter | A v8.5.0 `INC_RANS` direct config. Refuses free surface, cavitation, and the Spalding wall law | A run. The pipeline records `CFD-BACKEND-UNSUPPORTED` | Record and emit only (**Verified** `Su2CaseEmitter.cs:6-31`, `ICfdRunSubstrate.cs:170-172`) |
| Solver-time selector | Which measured route was faster for the same workload | Launch permission, or a wing choice from a cylinder time | Advisory. Spec status is proposed (**Verified** `SolverSelector.cs:86-104`; `solver-time.md` frontmatter) |
| Live GPU LBM | A transient voxel preview | 3D OpenFOAM RANS | Badge says so (**Verified** `LiveGpuContracts.cs:11`) |
| Notebook candidate runner | An in-process lattice estimate of an unaccepted candidate | OpenFOAM. Its lift sum is body-axis force, not the wind-axis lift Studio uses for a held load | Notebook only (**Inventory**) |

The production wing label is already exact: half wing, mirror plane, no water surface, no cavitation, fully turbulent, one mesh, coefficients on planform area, no independent reference (`RunCopy.cs:83-84`, **Verified**).

## 3. The SU2 proposal, as it actually stands

[gpu-accelerated-simulation.md](gpu-accelerated-simulation.md) does **not** adopt SU2 as the wing solver. The 16 December revision says to choose the physics and the acceptance test first, and to compare full wall time only among routes that can meet the same contract (proposal lines 20–29 and 50–53, **Verified**).

What was measured, on one x64 laptop, and what it does not say:

| Case | Result | What it does not license |
|---|---|---|
| Laminar cylinder, Re ≈ 10, 2,048–32,768 cells | At 32,768 cells SU2 CUDA beat SU2 CPU (107 s vs 296 s). OpenFOAM native CPU was faster at 8,192 and 32,768 cells (54 s vs 107 s at 32,768). PETSc CUDA lost at all three sizes | A turbulent wing. The proposal says so (lines 35–53) |
| Product root section, 75,078 cells, 3°, 7 m/s, 15 °C salt water | Keep native GAMG (346 s median). CUDA PETSc was slower. No SU2 arm. The 3D wing was not timed | An SU2 section agreement, or a 4.8 M-cell GPU decision (lines 57–71) |
| Older 14,336-cell GPU pressure note in ADR-0014 | GPU slower than GAMG (27.77 s vs 5.18 s). Default stays GAMG until a valid-case comparison exists | Wiring the GPU arm (ADR-0014 lines 35–36 and 50–54) |

Section 7 of that proposal recommends measuring pressure offload before building it (lines 475–489, **Verified**). A separate, later section considers SU2 with free-form deformation and discrete adjoints only after every active derivative is checked, and it warns that the discrete-adjoint incompressible branch omits transition and that CUDA is excluded from algorithmic differentiation (lines 122–129). That upstream source was **not** re-opened here, so the factory claim stays **Flagged**. The product case model is fully turbulent. An adjoint of that model is not a free-transition gradient and not a cavitation-margin gradient.

Two pins disagree. The emitter is SU2 v8.5.0 (`Su2CaseEmitter.cs:7`, **Verified**). The timing table says SU2 8.6.0 (proposal line 34, **Verified**). A comparison has to name one pin before anyone treats the numbers as the same solver.

The proposal's suggested cruise band (CL 0.25–0.65) and the factor 0.85 on cavitation number are **not** adopted here. The hydrodynamicist pass flagged both as the wrong operating gate for this product. This proposal does not turn them into requirements.

### Three postures

| | A. Keep SU2 refused | B. Sibling calibration (recommended) | C. Peer production backend |
|---|---|---|---|
| Question it answers | None. It protects the OpenFOAM label | Does SU2 `INC_RANS` match the existing OpenFOAM section at the same geometry, water, Reynolds number, turbulence model, transition state, reference area, and y+ band? After that, do discrete gradients of that same model match central differences on one variable? | The same unbounded, fully turbulent force question as OpenFOAM, on a wing |
| What it must not answer | Speed, shape search, or "SU2 agrees" | Free surface, ventilation, cavitation inception, transition drag, carving loads, or the published CL/CD | Anything the OpenFOAM label already omits. It also must not be chosen from the cylinder table |
| Evidence in hand | The refusal and the missing wing timing | The emitter, the refusal, and solver-time's rule that OpenFOAM stays the numerical evidence | Absent. The proposal says the production section has no SU2 time |
| Cost | None | One matched 2D pair with the band written down first, then one derivative check. No FFD loop until both exist | A wing-family timing, Cl/Cd/y+ agreement, a new ruling, and a second launch path |

**Recommendation: B.** A is the correct production state until that section match exists. C is not justified by the measurements in the SU2 proposal. Do not connect `SolverSelector` to the wing emitter. A cylinder workload cannot select a wing route, because the selector matches the whole workload (`SolverSelector.cs:34`, **Inventory**).

GPU pressure offload stays a different question. The existing proposal's "measure, then maybe wire" recommendation still fits. This proposal does not add a Phase 0 profile or a 4.8 M-cell campaign to the build. It only says: do not skip that measurement.

## 4. Where AI helps, and where it must not

AI may propose catalog profile ids, a planform, an arch, sweep, and washout. Local code compiles that to FoilDSL, measures it, and ranks it. The model does not call the measurer. Guided assistance does not run OpenFOAM or SU2 (`docs/specs/guided-ai-assistant.md` COMMIT-05, **Inventory**). That boundary stays.

The council's useful act is a typed repair against a receipt id. The pick is not the coordinator's prose order. `ParetoOrder` ranks eligible rows by effective drag, then critical cavitation speed (`CouncilComputeBarrier.cs:205-245`, **Verified**). The converge prompt still asks which design "most faithfully executes" the user prompt. That sentence cannot change the pick (`MultiModelRigorCouncil.cs:1396-1400`, **Verified**).

**Not in the sequence.** The assistant contract already has explanation kinds that do not start a solve (**Inventory**, `AssistantContracts.cs`). How often they are used is **Not recorded**. They are not a step in §8.

**Overused.** Stage 1 asks the model to invent a wing. If every hypothesis fails the envelope, the run falls back to offline strategy and names no pick (`MultiModelRigorCouncil.cs:498-514`, **Verified**). A feasible council row with no confidence is shown as 0.90 (`StudioWorkspaceView.Wing.cs:2095`, **Verified**). That default should be the words "not recorded".

Do not add a model that chooses turbulence, wall law, mesh spacing, or a solver route. Do not let a model start `/solve`.

## 5. Why the council fails to name a foil

A promotable pick exists only for outcome `Converged`. The other outcomes (`AllVetoedFallbackToT1`, `NoFeasibleCandidate`, `FellBackToT2`, `FellBackToT1`, `Cancelled`, `StoppedByRefusal`) do not insert a council pick (`MultiModelRigorCouncil.cs:1404-1410` and `:578-580`, **Verified**). The share of live runs in each outcome is **Not recorded**. `wing.council.runs` is tagged by outcome; no distribution was read.

Eligibility is the gate, not the debate. A candidate must be feasible, independently reviewed, and free of a standing hard veto. A repair child must clear every supported veto of its parent at the same metric and point (`MultiModelRigorCouncil.cs:1374-1385`, **Verified**). A hard veto stands only when the cited receipt shows the threshold crossed. An uncited finding becomes advisory. Roll-yaw, stall margin, and root bending have no threshold, so they cannot be a hard veto (`CouncilComputeBarrier.cs:176-202`, **Verified**).

These mechanisms empty the eligible set, or throw the set away:

1. **A bad Stage-4 reply aborts a pool that Pareto could order.** If the coordinator's envelope is not a review, the run seals `StoppedByRefusal` and never calls adjudication (`MultiModelRigorCouncil.cs:574-581`, **Verified**).
2. **Two honest repairs cancel each other.** `MergeRepairs` returns null when the operations differ. The parent stays vetoed. There is one child and no second generation (`MultiModelRigorCouncil.cs:1229-1271`, **Verified**).
3. **Everyone becomes the author.** A merged hybrid records every agreeing seat as an author (`:1180-1191`). Stage 3 only shows a finalist to a seat that did not author it (`:557-564`). Two seats and one shared signature leave nobody who may review the candidate.
4. **Stage 1 can invent zero valid wings.** Lint on the thesis, the failure edge, and the assumptions runs before compile. A lint failure sets the hypothesis aside (`:498-508`, **Verified**). The forbidden-word list was not re-opened here.
5. **One crossed receipt drops the whole candidate.** There is no near-miss row. The offline baseline is shown for comparison and is explicitly not a pick (`:1406-1409`, **Verified**).

These do **not** cause empty picks, and they stay:

- The compute barrier, receipt-backed vetoes, author ≠ reviewer when a real review exists, and the conflict-of-interest refusal of an author dismissing their own veto.
- The lean skip, which fires only when one feasible row dominates every peer and the guard is clean (`CouncilComputeBarrier.cs:214-231`, **Verified**).
- The prompt byte cap. `PromptRedactor.MaxPromptUtf8Bytes` is `int.MaxValue` (`PromptRedactor.cs:59`, **Verified** by search). Oversize remains only if a caller passes an already truncated payload. Older copy and the council spec still describe a 32,768-byte send limit. That is doc drift, not the gate.

### Council alternatives

| | Strict receipts (recommended) | Rank with gaps |
|---|---|---|
| Rule | A standing hard veto still rules the candidate out | Only a failed guard, or an infeasible row, blocks. Other crossed receipts stay on the card as gaps |
| What changes | Stage 4, repair, authorship, and Stage 1 stop discarding a row the current rules already call eligible. No rate is claimed | A row with a crossed receipt can still be the pick. No rate is claimed |
| Guard kept | The model cannot uncross a receipt | The model still cannot uncross it, but the product stops treating the crossing as a block |
| Eval | Scripted fixtures below | A fixture where every finalist has critical speed crossed, the guard passed, and one Pareto row is still a pick |

**Recommendation: keep strict receipts.** Publish a ruled-out near-miss so the designer sees the closest wing and the uncleared receipt. Do not call that near-miss a pick. The rank-with-gaps option is in the interactive review so it can be chosen deliberately. It is not the default.

### Changes that raise the chance of one admissible candidate

Each one keeps the barrier, the Tier-2 label, and the rule that the model does not start OpenFOAM.

1. **Stage 4 schema failure is not a stop.** If the converge reply is inadmissible, run the same disposition with no review. Standing vetoes still rule rows out. Survivors still get the Pareto pick. Record that the coordinator did not adjudicate. There is no dismissal, so the conflict-of-interest rule has nothing to refuse. **Eval:** the converge body is prose; one feasible, reviewed, unvetoed candidate; expect `Converged` and a refusal fact.
2. **Try conflicting repairs one at a time, still one child.** If `MergeRepairs` is null, remeasure each typed operation separately and keep a child only when today's clearance check passes (`after.Crossed == false` and the child is feasible). No second generation. **Eval:** `SetWashout` plus `AssignProfile` on one parent; expect one child and a receipt `repair-check`.
3. **Stage 1 chooses inside the measured set.** The offline rows are already compiled. The model returns a candidate id plus optional typed repairs. A coordinate reply is refused and the measured set remains. **Eval:** a scripted reply selects the baseline; expect that row can be the pick. An invalid invention cannot wipe the pool.
4. **An endorsement is not authorship.** Seats that emitted the same signature are endorsers. One seat remains the author, so another seat can review. Do not waive review. **Eval:** two seats, one shared signature, guard pass, no findings; expect a review happened and `Converged` is possible.
5. **Lint the sentence that is shown. Compile the geometry.** If `LintPeer` rejects the thesis, failure edge, or assumptions, redact that sentence on the card and still compile the catalog ids. **Eval:** a thesis that fails today's lint, with valid ids; expect a measured candidate and a redacted sentence.
6. **Show "not recorded" when confidence is missing.** Stop substituting 0.90 (`StudioWorkspaceView.Wing.cs:2095`). **Eval:** a feasible projection with null confidence renders the words, not 0.90.

Restating the rank key in the prompt does not change the pick. The code already ignores the coordinator's order. That is copy, not one of the changes above.

## 6. OpenFOAM meshing and the trust of a coefficient

The wing that runs is a structured C-grid. The unstructured routes failed the mesh gate at the sharp trailing edge and the tip (`StructuredWingMesh.cs:37-39`, **Verified**). ADR-0014 decision 3 still describes blockMesh plus snappyHexMesh (lines 47–49, **Verified**). That sentence is stale relative to Studio. Do not revive snappyHexMesh or cfMesh as the wing route. Their recorded failure is at the trailing edge and the tip.

The mesh gate checks volume, orthogonality, skewness, determinant, layer coverage, domain size, and y+ (`MeshGateEvaluator.cs:58-78`, **Verified**). It does not check grid convergence. The case label already says "one mesh". A passed gate is not an uncertainty bar. A three-mesh family of the current revision is a real gap. It is not a side effect of another mesher.

Reading order only. This is not a measured ranking of effect on CL or CD:

1. **One mesh.** Leave "one mesh" and "no independent reference" on every coefficient. Do not imply the gate is a grid study.
2. **Fully turbulent closure.** CD is a tripped boundary layer. Do not reconcile it with an e^N polar without saying so. Do not add a transition model in this proposal.
3. **Depth is not in the wing case.** The label says no water surface. Say "unbounded water" when depth was not used. Do not apply a free-surface correction unless submergence and Froude number are stored with the force.
4. **No cavitation content in the RANS case.** The run copy already says cavitation is left out. Do not compute a margin from this mesh and call it inception. A screen, if shown later, needs −Cp min, sigma, the hydrostatic datum, and the words "screen, not inception, not tip vortex".
5. **Wall spacing follows speed, viscosity, and angle.** One first-cell height does not cover warm water and high angle. Past the checked range the case uses the Spalding wall law or is refused (`StructuredWingMesh.cs:71-89`, **Verified**; refusal text is in `RunSetupRefusals`, **Inventory**). Name wall-resolved or Spalding beside y+ so two drags are not compared as one method. y+ is a screen until the field is stationary (`MeshGateEvaluator.cs:86`, **Verified**). The "Converged" label waits for the post-solve gate (**Inventory**, `CfdRunStateMachine.cs:273-276`).
6. **The passing mesh can be a different shape.** Sculpted gull corners are relaxed so boundary-layer quads do not become low-quality tets (`docs/lessons/defect-classes.md`, class MESH-SCULPTED-CORNER-QUAD-WARP, lines 4987–5019, **Verified**). The recorded OpenFOAM run on that foil is 5,773,874 cells, Cl 0.62261, Cd 0.024436, y+ max 1.539. The same class note records max non-orthogonality of 66.35° at 1.40 µm and 68.96° at 1.15 µm, both under the 70° limit. Those are two layer heights, not one mesh. When the adapted-tip path or a flat tip cap moves the solved surface, show the deviation in millimetres. A passed `checkMesh` is not the designed shape. The class is controlled for `foil.cfdw` r37 at those two heights. It does not say what the next planform will do.

## 7. Resilience, reliability, and wasted time

These are failure modes found in the code. The argv-only launcher, the mesh gate in front of "Converged", and retention that deletes fields but keeps the record are already right. This proposal does not weaken them. The first four rows are the §8 sequence. The last three are gaps to record. They are not new protocols in that sequence.

| Waste or failure | Evidence | Direction |
|---|---|---|
| A kill or crash leaves no ledger row, so nothing can be resumed | `RecoverInterruptedRunsAsync` has no caller (**Verified** by search: the definition at `CfdCasePipelineService.cs:382` only). The product entry calls `ExecuteAsync`, not resume (`CfdCaseRun.cs:42-53`, **Verified**) | Persist a non-terminal record before the first `wsl.exe`. Run the existing orphan scan on launch. Question to emit: is a `simpleFoam` whose command line holds this run key still alive? |
| An interrupted point remeshes | `ResumeFromCheckpointAsync` is called from tests, not from product code (**Verified** by search). Resume already refuses a changed foil, mesh hash, gate version, or `polyMesh` digest (`CfdResumeGate.cs:7-18`, **Verified**) | Call that resume only when those checks pass. Otherwise keep the typed refusal |
| A speed or angle sweep remeshes even when the first-cell height did not change | Mesh identity follows speed, viscosity, and angle (`StructuredWingMesh.cs:71-80`, **Verified**). Skip-done reuses only an identical run key (**Inventory**, `StudioStudy.cs:302-316`) | Reuse `polyMesh` only when surface hash, first-cell height, domain, and mesh revision match. Rewrite the inflow. Do not reuse across a height change. Height is not a telemetry field today (**Inventory**) |
| Retention can delete a mesh the live study still needs | Cap and keep rules exist (**Inventory**, `CfdRunRetention.cs:19-24`). A finished sweep point can become eligible while the study continues (**Inventory**) | Probe the distro with the existing argv launcher before any delete. Treat every case of an unfinished study as in progress |
| Gap only: `checkMesh`, `decomposePar`, and `reconstructPar` use a 30-minute default. The solve does not | **Inventory**, `ICfdRunSubstrate.cs:477` and `:328`. No measurement in this session says 30 minutes is too small | Emit per-step duration. Do not invent a replacement for 30 minutes in this proposal |
| Gap only: sleep can stall WSL with nothing recorded | **Inventory**, `StayAwake.cs:21-32` | Not a new power protocol here. The gap is that a stall is not on the event path |
| Gap only: the solver event does not say the Converged label was withheld | y+ is screen-only before the solve (`MeshGateEvaluator.cs:86`, **Verified**). `GateOutcome` is not on the process event (**Inventory**) | Not in §8. The label rule itself stays |

Already solid, and left alone:

- Launch is `wsl.exe` with `env -i` and a fixed allow-list. No shell string (**Inventory**, `SolverLauncherPolicy.cs`).
- No "Converged" label without the post-solve mesh gate. Core-count and warm-water refusals happen before staging.
- Retention removes the mesh and the fields and keeps the logs, the manifest, and the result record.

Live GPU is stopped before a Studio confirm and cannot be stored as the verdict bundle (**Inventory**). A viz failure is not a solve failure. Do not merge the two result types. Whether a hardware LBM adapter was running during a CLI solve is **Not recorded**. A lock file is not recommended here; it is a new protocol for a problem the CLI does not have today.

## 8. Recommendation

Do these as separate steps. They do not depend on each other. The order is how little new machinery each one needs.

1. **Leave production physics where it is.** OpenFOAM, structured half wing, GAMG, the case label in §2. SU2 posture B. No GPU arm, no adjoint, no free-surface solver, no cavitation model.
2. **Fix the false confidence and the false stop.** "Not recorded" instead of 0.90. An inadmissible Stage-4 reply still publishes the deterministic pick among eligible rows.
3. **Use the recovery code that already exists.** Orphan scan on launch. Resume when the resume gate passes. Do not trim meshes of an unfinished study.
4. **Stop remeshing the same surface.** Reuse `polyMesh` only on an equal surface hash, first-cell height, domain, and mesh revision.
5. **Make the council choose among measured wings.** Stage 1 selects or repairs an offline candidate. Endorsement is not authorship. Conflicting repairs are tried one at a time, one child, receipt clearance unchanged. Lint the shown prose.
6. **Show the mesh the solver saw.** Wall-law name beside y+. Millimetres of surface deviation when the adapted tip or a flat cap moved the shape.
7. **When a section run is funded, one SU2 evidence case.** A 2D section, same geometry and water and turbulence and transition state as OpenFOAM, acceptance band written first, emitter pin and binary pin the same. No wing label and no shape search until that case agrees. This does not wait on the council changes.

The rank-with-gaps council rule, a three-mesh uncertainty study, a wing-scale GPU timing, and the three recorded gaps in §7 stay open. They are listed in §10 or marked "gap only". They are not steps above.

## 9. Trade-offs

- Posture B spends a section run and buys the right to talk about SU2 at all. Posture A spends nothing and leaves the emitter as dead weight. Posture C spends a second backend before the first comparison exists.
- Keeping strict vetoes means some councils still return no pick. Those runs will show a near-miss instead of a fake winner. Rank-with-gaps would name more winners and would weaken the screen the council was built to enforce.
- Mesh reuse saves a meshing pass only when the height matches. A wrong reuse, across a height change, would put the wrong y+ on a long solve. The hash check is the whole safety argument.
- Calling resume on the product path can revive a run the designer meant to abandon. The existing refusal codes are what stop a changed foil or a changed mesh. They have to stay on that path.
- Redacting lint instead of dropping the hypothesis shows more candidates. A sentence that fails the lint must not reach the card. The geometry can.

## 10. Open questions for `/specify`

| Id | Question | Needed for | Recommendation |
|---|---|---|---|
| Q1 | Fund one matched SU2 section (posture B), or leave SU2 refused until a later ruling (posture A)? | Whether any SU2 work is scheduled | B, and not before steps 1–4 in §8 if those are the same session's budget. A is acceptable if the section run is not funded |
| Q2 | May an inadmissible Stage-4 reply still publish the Pareto pick? | The council change with the largest effect on empty outcomes | Yes. No review means no dismissal |
| Q3 | May conflicting typed repairs be tried one at a time, still one child? | Whether two findings can cancel a fix | Yes, with today's clearance check |
| Q4 | Is a three-mesh family of the current structured revision in scope? | Whether "one mesh" stays the published uncertainty | Not in this proposal. Keep the label until that family exists |
| Q5 | Replace the strict hard veto with rank-with-gaps? | How easy convergence is allowed to get | No. Keep the veto. Show the near-miss |
| Q6 | Is a wing-scale GPU pressure timing in scope? | Whether Studio's "not connected" refusal is lifted | No. The existing GPU proposal already says measure first. This proposal does not schedule it |

The interactive review stores a local answer for each question. Those answers are notes for a later `/specify`. They do not change this document.

## 11. Non-goals

- Free-surface CFD, an h/c correction presented as a force, cavitation CFD, or the phrases "cavitation-free" and "ventilation-safe".
- An SU2 adjoint optimum, a CUDA speedup, or a cylinder time used as the wing result.
- SU2 as a backend `LocalCfdRunSubstrate` will launch.
- Wiring `SolverSelector` into `OpenFoamCaseEmitter`.
- A new mesher, a new turbulence model, or a second repair generation.
- Treating Live GPU LBM as a design authority.
- A model that starts a solve, edits a mesh spacing, or clears a crossed receipt in prose.
- Editing the primary checkout, the audit log, or the concurrent session's review files.

## 12. Handoff

`/specify` can turn §8 into requirements only after Q1–Q3 are answered. The evals in §5 are the acceptance tests for the council items. The mesh-reuse and resume items need a test that a changed first-cell height and a changed `polyMesh` digest still refuse. No solver behaviour changes in this proposal.

## Cuts already applied

The following were considered and left out, so they do not look like recommendations:

- Adopting the proposal's CL 0.25–0.65 band or a 0.85 sigma factor as a gate.
- A Live GPU lock file for the CLI.
- A new timeout number for `reconstructPar`. The gap is the missing per-step duration, not a guessed replacement for 30 minutes.
- Reviving snappyHexMesh or cfMesh for the wing.
- Quoting the historical "about two hours" and "90 minutes" copy as measurements. They are copy and constants, not timings from this session.

## Correction note, 2026-12-29 (Rulings 388 and 393)

On the coefficients of the sculpted gull foil (part 6, *The passing mesh can be a different shape*). The mesh of Cl 0.622608 and Cd 0.024436 is revision 4 as built at `b821a87d` by Ruling 388 (L-16); the run record was not opened. Its 5,773,874 cells equal the pin `FOILR37` of revision 5 (`tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs:533`). Earlier meshes of that wing carried the same revision number. No number is withdrawn, and no line above is changed.
