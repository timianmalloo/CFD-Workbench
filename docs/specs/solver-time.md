---
id: spec-solver-time
title: "Selecting a solver and device by time to an accepted result"
type: spec
status: proposed
owner: "@astra-ttc"
phase: specification
tags: [performance, openfoam, su2, gpu, cpu, qualification, wsl2]
links:
  - { to: proposal-gpu-accelerated-simulation, rel: refines }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: kb-hw-simulation-openfoam-su2-interop, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  Choose a compatible solver, execution device and resource setting for a task from local evidence.
  Show what was measured, what is uncertain and what the user can safely run when no comparison exists.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Selecting a solver and device by time to an accepted result

## Part A — Functional specification

**Problem.** A designer wants to know which available route will finish an acceptable study soonest.
A device name, kernel speed, mesh count or successful exit alone cannot answer that question.
A qualifying result includes the required physics, outputs and uncertainty checks. An operator moving
from a discrete GPU laptop to an ARM laptop needs a local answer even if a solver or GPU is absent.

**Core scenario.** Before scheduling a sweep, the operator identifies the task, case family and complexity,
checks the available machine and compares complete trials. They can retain CPU when the evidence is weak,
see why another route was excluded and reproduce the comparison on another laptop.

### Conceptual model

The **simulation qualification** context advises the operator. The production run context retains its own
launch, safety, convergence and publication gates. The design context owns geometry, assembly and constraints.

| Term | Kind and invariant |
|---|---|
| Workload | Value describing stage, physics, geometry family, boundary and quality contract, outputs, mesh size and concurrency budget. Only resolution varies within a scaling family. |
| Machine snapshot | Value describing the host architecture, processor allocation, available memory, power profile, accelerator, driver and installed route builds at the point of use. No personal or network identity. |
| Route | Value combining solver, numerical method, device, offloaded work and parallelism. A GPU pressure solve still uses the CPU for the rest of the work. |
| Campaign | Aggregate root for a fixed protocol, workload, machine and set of competing routes. A changed recipe or environment starts a new campaign. |
| Attempt | Identified observation belonging to one campaign. One attempt reports a fresh start, wall time, execution witness, numerical checks and outcome. A failure remains visible. |
| Recommendation | Derived value for a request. It can only compare eligible, comparable attempts and cannot confer launch or manufacturing approval. |
| Design handoff | Value binding a candidate to the editable design revision, coordinates, units, mount, constraints and operating points. Changing geometry invalidates downstream evidence. |

**Scope.** Local, deterministic selection and a repeatable matched calibration in a separate workflow.
Support CPU-only operation and explicit uncertainty. Preserve the normal Studio and `cfd-run` route under
[ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md), including the production SU2 refusal. No change to
the ARM team's assembly, resume, setup, study or desktop code. No automatic replacement of a production solver,
remote execution, unattended installation from a profile, or new claim of physical accuracy.

### Stories and acceptance criteria

**S1 · Find candidates for my task.**

```gherkin
Given a machine with a CPU, no usable CUDA route and an installed compatible CPU solver
When I ask for a steady single-phase comparison
Then a CPU path remains visible and every GPU path has a reason for exclusion
When I request a route with too few execution slots or too little free memory
Then that route cannot win even if it has the lowest elapsed time
When no route meets the task's physics and resource constraints
Then the result says unavailable and names the unmet requirement
```

**S2 · Compare completion times, including complexity.**

```gherkin
Given one warm-up and five fresh timed attempts per competing route at the requested size
And all numerical gates, observed-device checks and environment identities match
When I compare routes
Then I see median elapsed seconds and min–max for each admitted route
And a slower setup that outweighs a faster solve loses
And the fastest measured route is reported separately from the recommended route
When (max − min) / median exceeds 0.10 or winning and competing intervals overlap
Then no clear speed win is claimed
When a GPU is only 1.19 times as fast as the fastest comparable CPU
Then it cannot displace CPU under the default policy
When it is at least 1.20 times as fast as both native and the fastest comparable CPU
And the spreads pass and the GPU maximum is below every CPU minimum
And a pressure offload has a qualifying paired PETSc CPU control
Then the GPU can be recommended
When the native reference is absent
Then a sole alternative CPU may only be offered uncalibrated and no speed win is claimed
When only a different mesh size, geometry, physics, quality target or parallelism was measured
Then no measured time is transferred to the new request
```

**S3 · Know whether I can trust the evidence.**

```gherkin
Given local measurements with a changed device, architecture, build, driver or power regime
When I repeat the request
Then incompatible measurements are excluded and the result explains how to recalibrate
When a sample is duplicated, incomplete, nonfinite, divergent, missing a device witness or fails the agreement test
Then that series cannot establish a speed win
When a recipe reaches its iteration cap without satisfying the requested convergence test
Then the attempt is retained as a failure
When a machine can run native CPU but has no matching evidence
Then CPU may be offered as an uncalibrated fallback with no invented elapsed time
```

**S4 · Plan the design sequence.**

```gherkin
Given a clean symmetric front wing and many design variables
When I consider a multipoint shape search
Then the plan distinguishes direct forward evaluations from qualified discrete gradients
And an LM transition request combined with an unavailable transition adjoint is refused
And an optional static fluid–structure solve requires its own coupled evidence
When the candidate returns to CAD
Then downstream validation needs the regenerated geometry, constraints and coordinate frame
When I ask for assembly interference, trim or air ingestion under sideslip
Then isolated half-wing timings are excluded
And the plan distinguishes a single-phase assembly from a transient two-phase full-span study
And a pressure screen cannot count as a ventilation or cavitation validation
```

The [proposal](../proposals/gpu-accelerated-simulation.md) defines the suggested CL envelope, clearance,
pressure margin, geometry fidelity, depth and yaw checks. These are inputs for a future study. This release
classifies the stages and capability gaps. It does not automatically generate a new optimization, FSI or VOF
case. A production study must qualify each of these before execution.

**S5 · Repeat locally.**

```gherkin
Given the same physical calibration family at three increasing mesh sizes
When I run the supported local arms one at a time
Then I get machine and software identities, attempt costs, convergence and agreement evidence
And I can distinguish measured CPU, pressure offload and any separately verified SU2 acceleration
When only OpenFOAM CPU is present on the Surface
Then I can probe, calibrate and select locally without CUDA or SU2
And replaying an x64 profile on ARM cannot import a winner
```

**S6 · Choose a device when the solver is required.** This is a post-measurement refinement.
The ordinary cross-solver result remains the primary comparison. An output restriction is a property
of the request. It cannot change the historical observations or grant access to unqualified physics.

```gherkin
Given a request that must deliver SU2 direct output
When I compare eligible devices
Then I see only SU2 as a recommendation or fallback
And native OpenFOAM remains mandatory numerical evidence, outside the speed comparison
And a stable, separated SU2 CUDA result needs at least 1.20 times the SU2 CPU throughput for one case
When either the reference or the paired CPU proof is invalid
Then the GPU cannot win
When a user requires OpenFOAM
Then native and the fastest eligible OpenFOAM CPU remain the two speed controls
When a solver is incompatible with the task
Then selection reports unavailable without silently switching solvers
When no solver is specified
Then the result matches the full eligible comparison
```

### Quality and governance

| ISO 25010 lens | Acceptance |
|---|---|
| Functional suitability and safety | All S1–S5 negative controls fail closed. Preserve the production allow-list and report qualification scope in the output. |
| Performance efficiency | Selection requires no solve, no network and bounded input. Record observed CLI time and full trial wall. Never project a small-case speedup onto a full wing. |
| Compatibility and portability | Deterministic Windows x64 and ARM64 decision logic, invariant decimals and SI units. The WSL harness tolerates absent GPU tools. Portable evidence contains no user paths. |
| Interaction and accessibility | One text result and equivalent structured output. Readable without color or a GPU. Stable codes, units, recommendation, evidence and recovery. |
| Reliability | Exclusive local timing, fresh directories, timeout and cancellation, owned process teardown and incomplete-evidence refusal. A retry cannot replace a failed trial silently. |
| Security and privacy | Treat supplied data as untrusted. Bound size, reject invalid values, never execute commands from a profile. Fixed local executables and generated case files. Exclude secrets, host names, user names and serials. |
| Maintainability and release | Version evidence and provide synthetic fixtures plus an optional local measurement. Reverting this additive workflow preserves existing studies and settings. |
| Observability | Emit attempted route, work size, elapsed time, status and reason for every attempt. Preserve rejected measurements, report missing data explicitly. No model calls, token cost or remote service. |

### Evidence and confidence

- **Verified need** — the 16 December operator request for elapsed-time selection, a local baseline and a
  portable Surface workflow, followed by the staged optimization and validation proposal.
- **Verified comparables** — [SU2 incompressible setup](https://su2code.github.io/docs_v7/Setup-Guide-Incompressible/)
  and [OpenFOAM's solver catalogue](https://www.openfoam.com/documentation/user-guide/a-reference/a.1-standard-solvers)
  distinguish model choices. [PETSc profiling](https://petsc.org/release/manual/profiling/) distinguishes linear work
  from whole-run cost. None supplies the crossover for this laptop.
- **Verified conflict** — the proposal depends on ADR-0014 and the historical
  [WSL qualification](../proof/wsl-area5-build/README.md). The current [Surface instructions](../coordination/second-machine-gpu.md)
  describe CPU-only hardware. Probe now. The historical arm is never a current capability.
- **Inferred policy** — adopt the timing safeguards from Rulings 218 and 219 for the separate calibration.
  Agreement thresholds are engineering checks on this family, not a validation of absolute drag.
- **Flagged** — real 3D, transition gradients, structural coupling, assembly and transient surface qualification
  require other evidence. Neither mesh size nor an installed executable resolves them.

## Part B — UX specification

The operator checks availability before spending compute. They can require a solver when downstream work
depends on its output (S6). The result names that restriction and identifies any reference-only role.
A designer reviews the recommended route and the
reason alternatives were rejected. Organize the terminal around **task → machine → evidence → decision**.
Keep the study's production command separate. Output order is recommendation and status, scope, elapsed
range and samples, other routes with reasons, then recovery. Preserve the same fields for scripts.

```mermaid
flowchart TD
  A[Describe task and mesh] --> B[Check local capabilities]
  B --> C{Compatible route?}
  C -- no --> D[Name missing physics or resources]
  D --> B
  C -- yes --> E{Comparable campaign?}
  E -- no --> F[Show CPU fallback if supported]
  F --> G[Calibrate locally]
  G --> H{Convergence and execution verified?}
  H -- no --> I[Show failed attempt and remedy]
  I --> G
  H -- yes --> E
  E -- yes --> J{Clear timed winner?}
  J -- no --> K[Show uncertainty and conservative choice]
  J -- yes --> L[Show winner and recommendation]
  K --> M[Review scope before scheduling]
  L --> M
  M --> N[Regenerate and requalify changed design or validation stage]
  N --> A
```

**UX checks.** One selection request with valid inputs returns the decision without an interactive prompt.
Invalid input never launches a solver. An unavailable route, noisy measurement and missing evidence yield
different messages. Both human and machine readers can recover the same route, units, number of valid trials
and the reason for any fallback. S1/S4 govern the capability step, S2/S3 the decision and S5 the retry path.

## Part C — UI specification

N/A — the qualification interface is a terminal command and structured data. No new visual screen,
widget, dashboard or Studio control. Screen composition and visual archetype selection do not apply.

## Gate record

Astra accepted scope, UX, data and security on 16 December. The Test review required residual floors,
native agreement and a paired PETSc CPU control. The amended criteria above and in the decision record
are mandatory before the first measured series. See
[the decision record](../proof/gpu-solver-time/decisions.md) for independent review and open gates.
