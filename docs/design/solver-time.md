---
id: design-solver-time
title: "Solver timing slices and portable comparison contract"
type: design
status: proposed
owner: "@astra-ttc"
phase: design
tags: [wsl2, openfoam, su2, qualification, cli, timing]
links:
  - { to: spec-solver-time, rel: implements }
  - { to: architecture-solver-time, rel: refines }
  - { to: adr-gpu-solver-time, rel: depends-on }
  - { to: proof-gpu-solver-time-decisions, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  The local Python probe and measurement harness emit a machine snapshot and campaign.
  A pure .NET policy reads both for a named task and returns advice without launching a solver.
---

# Solver timing slices and portable comparison contract

## Data model and boundaries

One immutable campaign records one machine snapshot at the start of a measurement protocol.
One series fixes one task, recipe, size, concurrency and route. Its invariant is that all rounds share that
context and fresh inputs. **One attempt is one execution of one series in one round.** Round 0 is warm-up.
Rounds 1–5 are timed. Within a packet the series key plus round is unique. Duplicate keys are invalid.
Store machine and build values as captured. Any change creates a new snapshot and campaign. The recipe
identifies geometry, operating point, physics, limits, outputs and numerical acceptance rules. Never
reuse its name after changing those semantics. No overwriting a failed trial or pooling packets.

Elapsed milliseconds add only over serial attempts. Concurrency, resource floors, iterations, coefficients,
residuals, capacities, medians and ratios are non-additive. Derive the winning route, speedup, range, median,
spread and status each time. Missing values stay missing. No migration of old measurements by guessing.

### Wave 1 · machine and route eligibility

Surface list — WSL capabilities → machine JSON → Core immutable model → pure selector → CLI text and JSON.
The probe works with OpenFOAM alone. Never require CUDA, SU2 or a particular Windows architecture to read a
packet. The CLI accepts the current snapshot separately so the operator can inspect another machine.
It uses the supplied snapshot, never silently treating a campaign's recorded machine as the present device.

The following is a **synthetic example**. The same schema is used as the nested machine in a campaign.

```json
{
  "schema": "cfdw.machine/1",
  "arch": "x64",
  "cpu": "fixture",
  "threads": 8,
  "ramMiB": 8192,
  "freeRamMiB": 6000,
  "power": "ac-balanced",
  "gpu": null,
  "builds": {
    "foam-cpu": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
  }
}
```

- `arch` is `x64` or `arm64`. CPU identifies the model, threads the usable logical allocation, RAM the
  available-to-guest total and current free budget. Power includes source and plan. Unknown power cannot win.
- GPU is null or an object with `name`, `driver`, `compute` (all nonblank strings, e.g. "12.0"),
  `vramMiB` and `freeVramMiB` (positive total, nonnegative free). An unavailable probe omits GPU routes.
- Build keys are route IDs, values lowercase 64-hex SHA-256 of the implementation bundle for that route,
  including relevant libraries. Missing means unavailable. The build does not grant production approval.
- Match architecture, CPU, threads, total RAM, power and the requested route's build exactly. Additionally
  match GPU name, driver, compute capability and total VRAM for GPU. Ignore free amounts for identity,
  but require enough free capacity at the recorded and current snapshots. CPU evidence survives GPU loss.
  Require requested threads ≤ machine threads. Invalid sizes, duplicate JSON keys, unknown versions,
  unsafe text, impossible capacities and nonfinite numbers fail closed. No unknown command, script or path
  may be supplied through a packet. Treat all supplied evidence as untrusted advisory input.

### Wave 2 · calibration and selection

Surface list — fixed case templates → exclusive solver process → output checks → immutable JSON →
typed selection → explanation. The golden packet below represents a single valid CPU series. Each
attempt contains `round`, `wallMs`, `status` and `witness`. Store verbose diagnostics and raw logs separately.

```json
{
  "schema": "cfdw.solver-time/1",
  "machine": {
    "schema": "cfdw.machine/1", "arch": "x64", "cpu": "fixture", "threads": 8,
    "ramMiB": 8192, "freeRamMiB": 6000, "power": "ac-balanced", "gpu": null,
    "builds": {"foam-cpu":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}
  },
  "series": [{
    "task":"cylinder", "recipe":"re10-v1", "cells":2048, "threads":1,
    "route":"foam-cpu", "ramMiB":2048, "vramMiB":0,
    "attempts":[
      {"round":0,"wallMs":1210.1,"status":"pass","witness":"native"},
      {"round":1,"wallMs":1000.0,"status":"pass","witness":"native"},
      {"round":2,"wallMs":1010.0,"status":"pass","witness":"native"},
      {"round":3,"wallMs":1020.0,"status":"pass","witness":"native"},
      {"round":4,"wallMs":1030.0,"status":"pass","witness":"native"},
      {"round":5,"wallMs":1040.0,"status":"pass","witness":"native"}
    ]
  }]
}
```

The expected center is 1.020 s. No comparative win exists with only one candidate. The checkable input
oracle is this exact payload and the live machine-local packet. A missing round cannot be supplied by
another mesh or a repeated trial. `wallMs` is a positive real for a pass. A failure permits null.
Status is `pass` only after convergence, successful exit, observed arm and numerical agreement, otherwise
one of `failed`, `diverged`, `timeout`, `unverified`, `disagreed`, `interrupted`. A failure can have
witness `none`. A pass requires the matching witness below. A compact packet is a projection of checked
measurements. It is not a signed attestation. The production launcher does not consume it.

| Route | Device and method | Required witness | Eligible stages |
|---|---|---|---|
| foam-cpu | OpenFOAM native GAMG | native | cylinder, section, wing, assembly |
| foam-petsc-cpu | OpenFOAM PETSc CPU pressure control | petsc-cpu | cylinder, section, wing, assembly |
| foam-gpu | OpenFOAM PETSc CUDA pressure | petsc-cuda | cylinder, section, wing, assembly |
| su2-cpu | SU2 direct CPU | su2-cpu | cylinder, section, wing |
| su2-gpu | SU2 direct CUDA linear work | su2-cuda | cylinder, section, wing |

Here `section` and `wing` mean comparable steady submerged forward calculations only. For other studies,
return **unavailable** with a specific planning explanation for `wing-adjoint`, `wing-transition-adjoint`,
`fsi` and `free-surface`. Mention SU2 CPU adjoint with gradient qualification, missing joint LM derivative,
static coupled validation or transient full-span interIsoFoam as appropriate. Never substitute a single-phase
route. The full [workflow](../proposals/gpu-accelerated-simulation.md) covers all four. A recipe is an explicit
lowercase ASCII identifier of up to 64 letters, digits, hyphens and underscores. Require the exact task, recipe,
cells and threads. The generated cylinder uses `re10-v1` and one host thread per solver. Candidate budgets are
declared minimum free MiB for the approved case, not measured peak allocations. Require positive RAM and
positive VRAM for GPU, zero VRAM for CPU. The bounded cylinder reserves 2048 MiB of each used memory class.
Enforce this floor at both snapshots even if a packet understates it. Only the `cylinder` recipe
`re10-v1` with 2048, 8192 or 32768 cells and one thread has a known fallback budget without measurements.
Enforce the same floor on that path. Other cylinder recipes or sizes are unavailable. For section, wing
and assembly require an exact case-bound campaign and validated budgets to give comparison advice. With
an unknown workload report possible stages and request evidence, with no uncalibrated runnable recommendation.
Reject an understated budget and an unknown recipe in the profile and profile-free tests.

**Timing protocol.** Start a monotonic timer before materializing the case. Stop after final output parsing
and acceptance checks. Include generation, staging, mesh checks, executable startup and output writes.
The probe, initial WSL startup, installation, warm-up and any separate kernel tracing are excluded and
must be stated. Retain every attempted sample. Interleave routes by round, serialize them under the machine
lease and start cold fields in a fresh directory. Match [the Owner's gates](../proof/gpu-solver-time/decisions.md).
A targeted diagnostic with the same implementation and case verifies device activity. Never use the
requested device alone as the witness. On this pinned adapter, `petscSolver.C` lines 229 and 251–256
default to the OpenFOAM residual convergence test. Keep `use_petsc_residual_norm` off.

**Admission and ranking.** Use exactly five timed passes plus a valid warm-up. Exclude an entire series on
failed or missing rounds, wrong witness, stale identity, mismatch, inadequate resources or unacceptable
agreement. Every measured alternative needs a valid native series. GPU also requires the matching CPU
control for its solver. With no evidence show a supported CPU fallback, preferring native, without a time.
Do not fall back to an arm known to have failed the requested case. With no safe option return unavailable.
Report the fastest observed eligible median independently. If a competing eligible series has spread
above 10% or the top time interval overlaps a competitor, prefer native CPU and report inconclusive.
Only a fully separated GPU at ≥1.20× relative to both native and the fastest CPU may displace CPU. Otherwise
prefer the best clearly supported CPU, then native for ambiguity. Never call a lone series a speedup.
Stable route ID breaks equal displayed medians. State the set compared and give exclusion reasons.

### Wave 3 · handoff and integration

```text
cfd-workbench solver-time select --machine machine.json --profile campaign.json --task cylinder --recipe re10-v1 --cells 2048 --threads 1 --solver any --json
```

**Request-only amendment, after measurement.** `--solver any` is equivalent to omission.
Validate all evidence first. Under `--solver su2` retain native agreement as a prerequisite, then rank
only SU2 direct routes. A GPU recommendation requires a qualifying SU2 CPU control, ≥1.20× speedup
over it and stable, strictly separated distributions. Inconclusive results favor SU2 CPU. Under
`--solver openfoam` retain the native and fastest eligible OpenFOAM CPU speed controls. Preserve the
PETSc pairing rule. Report a lone eligible CPU without a speed claim. A fallback must satisfy the requested
family, task, local capacity and all known failure rules. In particular, SU2 cannot match the assembly
task. Reject repeated or unknown flags. Expose constraint and reference-only scope in text and JSON.
Exercise the measured 32,768-cell reversal, the 8,192 overlap, a 1.19× miss and absent or stale controls.

Allow the profile to be omitted for a capability-only check. Emit a human version by default, structured
JSON on request, including `status`, `recommended`, `fastest`, reason and timings. Use explicit seconds
and sample counts. No implicit recomputation, automatic installation or launch. A selected route can be
rerun explicitly by ID in the calibration harness. Do not pass a profile or path to a solver. Read files
with the existing bounded user-file conventions and reject oversize input before parsing. Leave generic
`cfd-run`, Studio, solver setup and the ARM pipeline unchanged. A future production implementation must
bind a fresh case digest and probe in the production launcher and obtain its own acceptance decision.

## Failure modes and verification

Use stdlib JSON, subprocess isolation and .NET records. Fixed schedule, command and pure policy remove
the need for a scheduler, database, scripting language or install service. Refuse timeouts, persistent
descendants, partial writes, unknown tasks and unsupported physics. Preserve failed diagnostics and
release only the owning lease. Never reinterpret a changed schema as current.

## Adversarial analysis (STRIDE-lite)

| Trust boundary | STRIDE threat | Disposition | Control / rationale | Negative test |
|---|---|---|---|---|
| User JSON to CLI | S, T, R | mitigate | Explicit machine and build match, unique attempts and scoped advisory result. No permission travels in a packet. | Changed driver, duplicate round and spoofed arm |
| Local solver launch | T, D, E | mitigate | Fixed path, clean environment, generated input, resource checks, isolated process group and timeout. | Missing binary, hostile filename, child survives parent |
| Proof export | I, R | mitigate | Only machine class, build and costs leave the local logs. | Scan the staged diff for local names and real paths |

## Privacy analysis (LINDDUN-lite)

| Data flow / category | LINDDUN finding | Disposition | Control / rationale | Retention & rights path |
|---|---|---|---|---|
| Device profile and timings | Linkability by hardware combination, disclosure of identity in logs | minimize | Model and version only, no hostname, serial, account, paths or design bytes. No upload by the CLI. | Local files under operator control. Only the redacted proof is published. |

## Tests and cost

D0 deterministic fixtures, D1 policy boundary tests, D2 parser and numeric mutations, D3 dependency
direction (Core has no process access), D4 temporary files and real WSL, D5 provider CLI errors, D6 golden
payload and version rejection, D7 paired stub and actual solver observations. No AI or HTTP consumer.
Fast ring uses Python and .NET fixtures (target under 5 s incremental). Live calibration is an explicit
hardware run with test cost recorded per attempt. Observe the actual JSON and terminal text, force an ARM
mismatch and check both protected paths and the integrated Release suite. Counters, wall duration, route,
mesh, observed coefficients, window and reason come from the runner. Selection is deterministic, no tokens.

| Completed | Remaining | Best next action |
|---|---|---|
| Typed contract and failure cases accepted by Astra with resource floors made explicit | Cross-language and machine proof | Check the first live packet against the CLI |
