---
id: adr-gpu-solver-time
title: "Separate solver qualification evidence from production launch authority"
type: adr
status: proposed
owner: "@astra-ttc"
phase: architecture
tags: [gpu, solver, calibration, local, security]
links:
  - { to: spec-solver-time, rel: implements }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: coordination-second-machine-gpu, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Keep local timing records as immutable evidence for one task and machine. A planning decision cannot
  grant a solver access to a design or alter the production backend.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Separate solver qualification evidence from production launch authority

**Proposed by the x64 track.** A descriptive ID avoids colliding with the Surface ADR sequence.
[ADR-0014](0014-openfoam-wsl2-windows-nvidia.md) remains authoritative for production.

## Decision

Measure controlled cases with a local harness in the dedicated solver environment. Retain facts as
versioned, append-only campaign documents. Use a pure C# decision in Core with a read-only CLI adapter.
Take an explicit fresh machine snapshot independent from the recorded one. Use capacities to rule out
infeasible routes and compare exact, validated, local observations. Keep a fast measured median, a defensible
performance claim and a conservative recommendation separate. Algorithms and build hashes travel with the facts.
The user's actual requested stage and physics determine eligibility before any cost comparison.

The decision cannot edit a design, execute the paths in a profile, install software, clear a mesh gate,
or approve a production result. Native CPU and the existing explicit SU2 refusal survive removal of the feature.

## Alternatives

- A universal cells-per-GPU threshold fails on unified memory, transfer cost, different linear systems and
  changed convergence behavior. A small measured case supplies no error bound at a new size.
- A product-wide backend switch changes the physics and crosses the Wave 2 review boundary. Assembly,
  free-surface and gradient evidence require different gates.
- Storing only the winner loses the ability to audit spread, rejected runs, build changes or policy changes.
  A network service or persistent database adds identities and availability concerns to a local problem.
- A model of unmeasured performance could rank unseen sizes. With no held-out prediction error by family,
  refuse that extrapolation and return a supported fallback or a new calibration request.

## Consequences

This change supports planning and local comparison. Broader adoption needs candidate-specific evidence and
a separate authority decision. A changed route build invalidates its own measurements. A changed workload,
CPU allocation or power profile invalidates all relevant timings. Files can be deleted locally or retained for
replay. The selector never trusts a supplied timing document as proof of safety. No SLA, cross-machine
comparison or full-wing speed claim follows from installation.

## As built (2026-12-29)

Read against source at commit `74e20f75`. This decision is still `proposed`: this section records what exists, and accepts nothing.

The code follows the shape that the decision describes. [solver-time.md](../architecture/solver-time.md#as-built-2026-12-29)
lists the parts. ADR-0014 stays authoritative for production.

| Claim | Citation | Confidence |
|---|---|---|
| The decision is a Core function with a CLI adapter | `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:16` (`static class SolverSelector`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:22` (`Selection Select(`); `src/CfdWorkbench.Cli/SolverTime/SolverTimeVerb.cs:28` (`SolverSelector.Select`) | Verified |
| The current machine snapshot is an input of its own, separate from the recorded campaign | `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:25` (`TimingEvidence.Current(machine)`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:26` (`TimingEvidence.Profile(profile)`) | Verified |
| Evidence from another machine cannot qualify a route | `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:36` (`Foreign evidence can neither qualify a timing nor veto a local fallback`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:114` (`Architecture changed.`) | Verified |
| A changed route build or power profile invalidates the timing | `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:118` (`Power profile changed.`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:119` (`Route build changed or missing.`) | Verified |
| A measurement counts only for the exact workload that was measured. With none, a cylinder task gets a CPU fallback marked `uncalibrated`, and every other task gets `unavailable` | `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:34` (`s.Workload == request`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:51` (`request.Task == "cylinder"`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:52` (`No matching calibration for this case and resource budget.`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:67` (`"unavailable" : "uncalibrated"`) | Verified |
| The product refuses every backend other than OpenFOAM with a typed code | `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:142` (`CfdBackendKind.OpenFoamEsi`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:144` (`CFD-BACKEND-UNSUPPORTED`) | Verified |
| Ruling 309 D2 says that SU2 is not a supported backend, and Ruling 374 leaves it in force | `docs/notes/rulings.md:2253` (`SU2 is not a supported backend`); `docs/notes/rulings.md:3317` (`Ruling 309 D2 is not amended and stays in force for the product`) | Verified |
