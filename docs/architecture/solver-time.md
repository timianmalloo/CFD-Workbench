---
id: architecture-solver-time
title: "Local calibration and solver-time decisions"
type: architecture
status: proposed
owner: "@astra-ttc"
phase: architecture
tags: [performance, solver, qualification, gpu]
links:
  - { to: spec-solver-time, rel: implements }
  - { to: adr-gpu-solver-time, rel: depends-on }
  - { to: architecture-application, rel: refines }
  - { to: proof-gpu-solver-time-decisions, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  A local measurement producer and a deterministic .NET consumer share a versioned evidence contract.
  Each stage is separately reproducible without changing the production CFD pipeline.
---

# Local calibration and solver-time decisions

**Archetype.** A local deterministic pipeline, T0 computation in the layered offline application.
There is no agent, external service or LLM in the run path. T2 is the engineering review tier because
a solver process and an untrusted measurement packet cross boundaries. An autonomous planner would
introduce variability without improving the evidence.

```mermaid
flowchart LR
  P[Local capability probe] --> M[Machine snapshot]
  C[Bounded case generator] --> X[Exclusive local solver]
  M --> X
  X --> V[Observe logs, convergence and coefficients]
  V --> F[Attempt facts]
  F --> S[Core qualification policy]
  M --> S
  T[Workload request] --> S
  S --> U[CLI decision and reasons]
  U -. operator review .-> A[Existing authorized workflow]
```

## Domain and persistence

A campaign fixes the operating conditions and protocol. One attempt is exactly one start of one route
on one workload size in one round. Its identity is campaign, size, route and round. Machine, workload
and implementation dimensions are snapshots. Preserve their original values on change, including build
hashes, regime and numerical recipe. Validation results and time belong to the immutable attempt.
The selection is derived on demand. Replaying a packet does not enqueue work.

**Post-measurement refinement, S6.** A solver requirement is a filter on the admitted set.
Preserve the numerical reference and paired controls before applying it. The request, projection and
CLI expose this constraint. The producer and stored facts are unchanged. A requirement can shrink the
set of possible outputs. It cannot authorize a different launch or turn unrelated physics into a candidate.

## Vertical slices and independent gates

| Wave | Architecture decision and slice | Exit |
|---|---|---|
| 1 | Capture capabilities independently of solver trials. Separate eligible CPU fallback from measured recommendations. | CPU-only snapshot, changed binary, malformed packet and unavailable physics through the real terminal. |
| 2 | Emit matched inputs, execute one solver at a time, recover typed observations. Apply the same decision rule to native, control and accelerated routes. | Read the local solver activity and numerical windows, reject poisoned or failed attempts. |
| 3 | Reconcile exact measurements and route advice. Retain a separate section diagnostic and conditional Surface guided-setup proof. | Replay the actual packet, exercise a foreign machine, confirm protected paths, join and provide the GPU branch receipt. |

The [slice contract](../design/solver-time.md) applies to each wave. Admit a new physics family only with
its own recipe, quantities, acceptance checks and review. Replacing a tool does not replace the contract.

## Operations and trust

Use the current user's local authority. The install step explicitly targets the dedicated WSL2 environment.
No commands come from incoming profiles. Fixed executable paths and a minimal environment separate solver
settings from host startup files. A fresh working directory, disabled system operations, bounded time,
exclusive lease and owned process groups protect the measurement. Failed attempts cannot be overwritten
by a successful retry. Incomplete files never establish a comparison. A host interruption requires an
orphan and lease check before a new campaign. Retain small redacted records in source control and keep
large logs local. Solver licenses and installation remain separate from the app.

**Conformance.** Deterministic policy, typed CLI, explicit trust boundary, read-only selection and a single
producer for raw elapsed time are the composition contract. Versioned inputs, local rollback, test doubles
paired with live observations and inspectable timing and rejection reasons make it reviewable. No identity
service, token spend, training data, telemetry upload, delegation or distributed consistency is required.
The app has no link-time dependency on CUDA, OpenFOAM or SU2. Hardware or driver changes do not rewrite history.

**Residual risks.** A local file can be fabricated. Treat advice as scoped to its supplied evidence,
never as permission or a safety certification. Workstation contention, thermal limits and driver variation
can make a real comparison inconclusive. A threshold does not transform a numerical agreement check into
validation of a hydrofoil.

| Completed | Remaining | Best next action |
|---|---|---|
| Boundary, task model and policy | Execute and verify each slice | Review the shared fixture before parallel implementation |

## As built (2026-12-29)

Read against source at commit `74e20f75`. This document is still `proposed`: this section records what exists, and accepts nothing.

The producer, the evidence contract and the CLI decision exist. The table at the end of the text above, which says that each
slice is still to be executed, is older than they are. Measured times stay in their proof folders; none is repeated here.

| Claim | Citation | Confidence |
|---|---|---|
| The producer has the actions probe, pilot and calibrate | `tools/solver_time/__main__.py:16` (`("probe", "pilot", "calibrate")`) | Verified |
| The producer runs under an exclusive lease, which it takes by creating a file that must not exist | `tools/solver_time/campaign.py:122` (`runner.lease(lock)`); `tools/solver_time/runner.py:23` (`busy.open("x"`) | Verified |
| A receipt never replaces an earlier one | `tools/solver_time/campaign.py:16` (`Never replace a previous receipt`); `tools/solver_time/campaign.py:18` (`temp.open("x"`); `tools/solver_time/campaign.py:23` (`os.link(temp, path)`) | Verified |
| Producer and consumer share the packet version `cfdw.solver-time/1`, and the consumer refuses unknown members | `tools/solver_time/campaign.py:47` (`cfdw.solver-time/1`); `src/CfdWorkbench.Core/SolverTime/TimingEvidence.cs:57` (`cfdw.solver-time/1`); `src/CfdWorkbench.Core/SolverTime/TimingEvidence.cs:40` (`JsonUnmappedMemberHandling.Disallow`) | Verified |
| The decision is a Core function, and the CLI verb `solver-time select` prints it | `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:22` (`Selection Select(`); `src/CfdWorkbench.Cli/SolverTime/SolverTimeVerb.cs:28` (`SolverSelector.Select`); `src/CfdWorkbench.Cli/Program.cs:54` (`SolverTimeVerb.RunAsync`) | Verified |
| A solver requirement filters the set after the full campaign is admitted (S6) | `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:58` (`Only the competition is solver-specific`); `src/CfdWorkbench.Core/SolverTime/SolverSelector.cs:59` (`!r.Matches(requiredSolver)`) | Verified |
| The section diagnostic does not rank routes, and the root-section proof is a separate tool | `tools/solver_time/section.py:1` (`Non-ranking NACA 0012 L6 diagnostic`); `tools/solver_time/root_section.py:1` (`Conditional proof for the one sealed Workbench root section`) | Verified |
| The desktop Run area shows a fixed sentence that points to the CLI report | `src/CfdWorkbench.Desktop/Run/RunCopy.cs:43` (`SolverTimeAdvice`); `src/CfdWorkbench.Desktop/Run/RunWorkspaceView.axaml.cs:74` (`RunCopy.SolverTimeAdvice`) | Verified |
| The product refuses every backend other than OpenFOAM with a typed code | `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:142` (`CfdBackendKind.OpenFoamEsi`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:144` (`CFD-BACKEND-UNSUPPORTED`) | Verified |
| Ruling 309 D2 says that SU2 is not a supported backend, and Ruling 374 leaves it in force | `docs/notes/rulings.md:2253` (`SU2 is not a supported backend`); `docs/notes/rulings.md:3317` (`Ruling 309 D2 is not amended and stays in force for the product`) | Verified |
| The exits of waves 1 to 3 were met; this read opened the code and not the receipts | — | Flagged |
