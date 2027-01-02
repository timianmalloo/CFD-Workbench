---
id: design-m3-one-mesh
title: "One accepted wing mesh for OpenFOAM and SU2"
type: design
status: proposed
owner: "M3"
phase: "Wave 9 · reader stop"
tags: [mesh, openfoam, su2, fr-377]
links:
  - { to: forensic-review-rev5-backlog, rel: implements }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: depends-on }
  - { to: proof-su2-wing-mesh, rel: depends-on }
  - { to: proof-su2-wing-run, rel: depends-on }
review-by: "2027-02-01"
summary: "FR-377 binds both solver records to the gated polyMesh and checks the SU2 derivative separately. Numerical review pending."
---

# One accepted wing mesh for both solvers

**FR-377 · Proposed for review.** OpenFOAM uses the accepted polyMesh. SU2 takes the same point IDs and coordinates. Report how many parent cells split, including neighbours. Both solvers share grid error. Agreement checks setup and result reading. It validates neither the mesh nor the forces.

## What M3 covers

The [three earlier rows](../backlog/forensic-review-rev3.md) remain unimplemented. These verdicts concern scope.

- **FR-246 — covered by M3.** Before staging a 3D wing, refuse Gmsh, cfMesh or snappy without explicit `--experiment`. Name the structured route. Test both paths. Gmsh remains selectable for experiments and is labelled unsuitable as the wing route.
- **FR-290 — covered by M3.** Honour `--mesher` in [SU2 emit, run and harvest](../../src/CfdWorkbench.Cli/CfdRunVerb.cs). A test must see the selected route in `cfdw-case.json` or a coded refusal before writing, even in experiments.
- **FR-304 — still open.** Retain the SU2 section refusal. The [section faults](../plans/su2-next-sessions.md#L196-L212) in velocity and area do not apply to a half-wing. Pin x–z inflow and half planform once. Set SA inflow via `FREESTREAM_NU_FACTOR` and remove `YPLUS` from history. Require four red-first checks against the [wing configuration](../proof/su2-wing-run/wing.cfg.in).

## What crosses the gate

**Readiness and Meshing.** CLI and Studio default to the class-selected route for either solver, replacing SU2’s Gmsh default. Use one [WingRun snapshot](../../src/CfdWorkbench.Analysis/CfdRun/CfdCaseModels.cs#L72-L86). Preserve all 57 faithful wings node for node. Record any 0.04 mm rounding on the run alone. Emit records intent only.

**MeshGate, before Solving.** Freeze the undecomposed source and require the unchanged MeshGateEvaluator to pass. Both append-only run records carry accepted foil revision, mesher and revision, gate version and result, [MeshHash](../../src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs#L170-L207) for the recipe and [PolyMeshHash](../../src/CfdWorkbench.Analysis/CfdRun/CfdResumeGate.cs#L36-L65) for the files, even without checkpoints. Solver pins and run keys remain distinct.

Convert only for SU2. Reopen temporary output and check exact nodes, matching faces, outward markers, positive signed volumes and orientation, and relative errors ≤ 1e−6 in volume and wetted area. Publish atomically with converter revision, split count and `wing.su2` SHA-256. Cancel or fail without publishing.

**Launch, resume and harvest** recheck files against the gated receipt. Plant another polyMesh under unchanged settings, then independently swap only the SU2 file. Each must fail before use. Keep older records readable. Missing identity or stale foil, mesher or gate blocks reuse. Offer fresh meshing and checks. On failure explain why, recommend an action and let the person choose.

## Before starting

- [Tapered conversion](../proof/su2-wing-mesh/README.md#full-tapered-result) took **444.130 s** once and peaked at **0.91 GB** on Windows ARM64.
- [Example wing](../proof/su2-wing-run/runs/2027-01-01/ranks-8/run.json) used **31.5 GiB** sampled across eight ranks over 50 iterations. Shared pages count repeatedly. Host load invalidates timing.

In CLI and Studio show a computed estimate (about 6.7 KiB per node for comparable runs, unvalidated). Check available host and guest memory before start and again with the exact node count before conversion. Warn and hold on shortage (16 GB here) or unknown fit. Offer a larger machine or cancel. Record stage times and peaks separately.

## Numerical hold

The [first start](../proof/su2-wing-run/README.md) leaves two questions open. Recheck the example independently of Tapered. Trace orthogonality `-nan` to the first edge, marker, split and dual normal. Reconcile signed and absolute subvolumes by parent and rank, counting owned contributions once. Explain 38.318 (six ranks) and 38.316 (eight) versus 38.186 m³ (about +0.35%). Stop and report any conversion fault. Nonfinite numbers fail the record.

Apply [the full stop rule](../proof/su2-wing-run/stop.py) at 3,999 and 4,000. Require contiguous history and four 200-row windows for lift and drag bands and drift. Fifty rows fail. Even a pass means only “forces settled”. Withhold [product convergence](../specs/cfd-workbench-v1.md#L1111-L1118).

**STOP for Claude Opus 5.6, CFD and numerical verification.** No implementation or force assessment here.
