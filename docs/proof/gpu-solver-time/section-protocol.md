---
id: proof-gpu-solver-time-section-protocol
title: "Predeclared qualification for the Workbench root section"
type: doc
status: proposed
owner: "@astra-ttc"
phase: qualification
tags: [gpu, gamg, section, timing, activation]
links:
  - { to: design-solver-time, rel: refines }
  - { to: spec-solver-time, rel: implements }
  - { to: proof-w6a-valid-case-receipts, rel: relates-to }
  - { to: adr-gpu-solver-time, rel: depends-on }
  - { to: coordination-gpu-solver-time, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  Gate a separate comparison on the unchanged product run. Use the product's section model,
  mesh gate, field harvester and stopping criteria for each arm, and reject failed controls.
---

# Root-section qualification protocol

**Frozen before running the product case.** Sol assigned this conditional step to the measurement track.
Astra approved native qualification first and a separate matched pressure comparison if the entry gate
passes. Neither the laminar cylinder nor the 200-step archived NACA diagnostic supplies section timings.
No changes to the production launcher, ARM team's files, acceptance criteria or default backend.

## Entry gate

Use the Release application and a new directory, after taking the machine lease. The command is shown in
Git Bash with `cli` set to the Release executable and `fresh` to an unused path under `.tmp-cfd`.

```bash
"$cli" cfd-run run example --section root --alpha 3 --speed 7 --water salt --water-temp 15 \
  --distro cfdw-openfoam2512 --out "$fresh/example.cfdw.json" --runs "$fresh/runs" --json
```

Require exit 0, Completed, a non-null Converged label, a passed non-screen mesh gate including y+,
matching staged .dat and ribbon digests, complete outputs, no cap, and an observed cell count. Inspect the
actual record and mesh checks. The current `CfdCaseModels.Section` uses `section-case/2` and 6000 iterations.
The generic help text's 2000 is the wing default. The product run is a functional check. Never compare
its elapsed time to that of an isolated solver process. If this gate fails, record the failure and stop
the comparative section track.

## Architecture and slice

Use the [isolated qualification boundary](../../adr/gpu-solver-time.md). An attempt begins with the same
embedded example and ends with a checked answer. Local measurement facts → immutable section identity →
matching numerical and resource gates → machine and campaign JSON → existing CLI → advisory result.
A changed section, mesh, model, emission, pressure policy, solve settings, tool build or product revision
invalidates the recipe. Use the same one-attempt grain, series key, dimensional identity and measured
milliseconds as [the shared design](../../design/solver-time.md). Do not synthesize a product record.
Keep each result isolated from user projects. No script, command or arbitrary case is read from a profile.

1. Use `CfdCaseModels.Section`, `CfdCasePipelineService.BuildSection`,
   `SectionCase.BuildRibbonStl` and `OpenFoamCaseEmitter.EmitCaseFiles`. Check the typed inputs and emitted
   bytes before staging. Each fresh attempt gets only initial conditions and geometry. No old mesh, time
   directory, solver or preconditioner state may transfer.
2. Use `LocalCfdRunSubstrate` for ordinary staging and the mesh step on this fully specified model.
   Rebuild blockMesh and checkMesh including the cellDeterminant field. Require the pre-solve
   `MeshGateEvaluator` decision on observed metrics. Reject a change in connectivity, coordinates or patch
   order. Use one rank, one compute thread and double precision for every alternative.
3. Only the isolated experiment may choose a pressure implementation. Lock down the application-generated
   inputs and the allowed difference. Keep U and nuTilda, schemes, relaxation, two nonorthogonal corrections,
   pressure absolute tolerance 1e−7 and relative tolerance 0.01, output controls and runTimeControl unchanged.
   Execute fixed argv inside the dedicated guest with a clean environment, controlled HOME and Disallowing
   banner. Require a private case, no prior solver, owned process group, checked exit and verified cleanup.
4. Use `CfdOutputHarvester.HarvestOpenFoam` with the **section** model and the full solver log. The
   standalone `cfd-run harvest` constructs a wing model and cannot supply the mesh gate. Preserve the residual
   drop, stationary Cl and Cd, four-window drift, no turbulence bounding in the window and no iteration-limit
   stop. Check wall shear, expected current outputs and the post-solve gate at measured y+ p95 ≤1 and maximum
   ≤2. Require agreement of both mean Cl and mean Cd to within the larger of the two actual half-bands
   for that quantity, compared with the native warm-up. This includes native repeats. All histories must
   independently pass the product criteria.
5. If a route fails qualification, keep the actual failed evidence and stop it. No substituting a different
   solver, relaxing convergence, changing pressure settings or ranking a timed-out run. Record the case ID,
   scope, reason, timing boundaries and missing evidence. A lone qualified native path is not a speed win.

## Pressure comparison

- Native GAMG is the existing reference. Compare it to paired PETSc CG with smoothed aggregation GAMG,
  CPU AIJ versus CUDA AIJCuSparse. This is a **different recipe** from the cylinder CG/Jacobi control.
  The [earlier section diagnostic](../w6a-valid-case/README.md) observed 82 pressure-cap hits in 300
  iterations with Jacobi. Its figures do not transfer to this machine.
- Freeze aggregation with one prolongator smoothing step, interpolation reuse, two Chebyshev smoothing
  steps with Jacobi on each level, same smoother in both directions and direct LU on the coarse level.
  Set the matrix update to always and preconditioner to auto. Disable PETSc residual normalization, require
  successful convergence on every correction strictly below the 5000 linear iteration ceiling. Check the
  pressure solver and actual matrix, KSP and preconditioner from a short diagnostic before timed use.
  Require real device matrix work and positive PETSc GPU solve activity. Allow coarse host work and
  report the measured fraction. Do not claim full GPU residency. See [PETSc CG](https://petsc.org/release/manualpages/KSP/KSPCG/)
  and [GAMG](https://petsc.org/release/manualpages/PC/PCGAMG/).
- Keep short activation diagnostics outside timing. The diagnostic may lower its iteration and writing
  cap and enable tracing. It cannot qualify by reaching that cap. Run one fresh full warm-up per admitted
  route, followed by five fresh rounds with rotating starts, requiring the native and matching CPU control.
  Use the same start and stop boundaries for all attempts, including materialization, mesh checks, startup,
  solver output and application acceptance. Compare the distributions using the shared 10% spread,
  non-overlap and ≥1.20× GPU thresholds.
- Reserve at least 4096 MiB free guest RAM and, for CUDA, 4096 MiB free device memory. These are minimum
  planning budgets, subject to measured usage, not peak claims. Require stable AC, full build and hardware
  equality, and unchanged production geometry. Cap one full invocation at two hours. After warm-ups,
  compare five times the sum of elapsed times plus one hour for verification with the remaining A window
  ending 17 December at 09:30 UTC. Stop with unranked evidence if it will not fit. Never count an
  environmental interruption as an accepted sample.

## Negative checks

A stale section identity, altered fixture, unsupported pressure setting, missing fields, false convergence
label, y+ breach, failed linear solve or lost device witness must independently block admission. Red-first
tests and a measured live invocation are required before a new section comparison becomes admissible.
A CPU-only machine can still run the standard product command. SU2 transfer, MPI ranking, a full 3D wing,
assembly interference and free-surface validation need separate equivalence evidence.
