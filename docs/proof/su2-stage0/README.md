---
id: proof-su2-stage0
title: "SU2 stage 0: do the adjoint tools exist and run? (off-product spike)"
type: proof-pack
summary: "Bounded spike for FR-228 (Ruling 374 option A, Ruling 382 D3): OpenFOAM's adjoint tutorial, one SU2 v8.5.0 AD build on aarch64, one SU2 adjoint regression case, and questions to the x64 machine. Prepared; no solver or build run yet."
status: draft
owner: "@xs-r1"
phase: spike
tags: [su2, openfoam, adjoint, arm64, wsl, spike]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-wsl-preflight, rel: relates-to }
---

# SU2 stage 0

**Bounds (Ruling 374 D3).** This is a spike outside the product. No number here is a wing result, a speed claim, a
label or an argument for a backend. No file under `src/` or `tests/` changes, SU2 stays an unsupported backend
(Ruling 309 D2, `CFD-BACKEND-UNSUPPORTED`), and no SU2 source is patched to make a build pass. A value that was not
measured reads **Not recorded**. Time box: one working day, 14,400 s of compile and solver time together.

## Answers

| Question | Answer | Log and exit code |
|---|---|---|
| Does the OpenFOAM adjoint run here? | Not recorded | |
| Does SU2 with AD build here? | Not recorded | |
| Does the SU2 adjoint run here? | Not recorded | |
| What is the memory per node? | Not recorded | |

A `yes` or `no` names its log and exit code, for example `` `su2-adjoint.log`, exit 0 ``. For the memory question,
`yes` means measured; the number is in the SU2 adjoint facts below. `check` enforces this table.

## Method

`su2-stage0.sh` in this folder, inside the WSL distro `cfdw-openfoam2512-arm64`, from the repository root:

```
wsl -d cfdw-openfoam2512-arm64 --cd <repo> --exec bash docs/proof/su2-stage0/su2-stage0.sh <fetch|a|b|c|check>
```

Sources, binaries and full logs stay in a scratch folder inside the distro (`/var/tmp/cfdw-xs-r1`), outside git.
Every timed step draws on one ledger there; a step's limit is the smaller of its own and what is left, and at zero it
prints `Not run: time box`. `fetch` does not count.

- **fetch** (done). **The product's distro ships no tutorials.** The script downloads the package
  `openfoam2512-tutorials` version `2512.0-2`, sha256
  `4c87494c17a1381853af8a828e8df3a741d9cde5e06bb0212f3fc6940d889473`, from the distro's existing OpenFOAM repository
  and unpacks it into scratch. Nothing is installed and no apt source changes; after `a` the script fails if the
  package is installed. It also fetches SU2 `v8.5.0` (the pin in `Su2CaseEmitter.cs`), commit
  `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`, with its submodules, and one case folder of `su2code/TestCases` at the
  same tag, commit `790c80ec5b543487b5f8ecf8bb0f0e4d2cc67f3f`.
- **a**: stock tutorial `shapeOptimisation/sbend/turbulent/SA/primalAdjoint`, run unchanged with its own `Allrun`
  (4 ranks).
- **b**: one attempt, `./meson.py setup build -Denable-autodiff=true --prefix=<scratch>`, then `ninja install`, at
  most 8 jobs. No option is added and no source is patched. If an absent tool stops it, that is an environment result
  with the tool's name; the tool may be put in scratch (`<scratch>/tools/bin`) and the build tried once more. If that
  also fails, the answer is `Not recorded: tool absent`, which is returned as a request and is not a `no`.
- **c**: the upstream **regression case** (not a tutorial; Ruling 374 D2(iii) as amended by Ruling 382)
  `disc_adj_incomp_rans/naca0012/turb_naca0012_sa.cfg`, unchanged, 4 ranks, at most one hour. The script prints its
  `SOLVER=`, `KIND_TURB_MODEL=` and `MATH_PROBLEM=` lines and stops unless they are `INC_RANS`, `SA`,
  `DISCRETE_ADJOINT`. It then runs the case a second time as upstream's harness does (`ITER=11` in a scratch copy,
  2 ranks) to compare iteration 10 with upstream's aarch64 reference values.
- **If `c` stops on the regime check** (by hand): search `TestCases` in the SU2 tree at the pin for a cfg with all
  three settings, preferring one that `parallel_regression_AD.py` lists. If there is none, run the compressible RANS SA
  discrete adjoint regression case and answer question 3 for compressible only, with incompressible `Not recorded`.

Peak memory is the summed resident set of the solver's processes, sampled once a second; `/usr/bin/time -v` gives the
wall time and the largest single process.

## SU2 adjoint facts

| Fact | Value |
|---|---|
| Case | `disc_adj_incomp_rans/naca0012/turb_naca0012_sa.cfg`, an upstream regression case |
| SU2 commit | `12eb826f049ef7f67df974dfcb44cf36ee07c0f8` |
| TestCases commit | `790c80ec5b543487b5f8ecf8bb0f0e4d2cc67f3f` |
| Cfg lines read | `SOLVER= INC_RANS`, `KIND_TURB_MODEL= SA`, `MATH_PROBLEM= DISCRETE_ADJOINT` |
| Primal solution | read from the case folder (`solution_flow_sa.dat`), not computed here |
| Mesh | `n0012_225-65.su2`, NPOIN 14576, NELEM 14336 |
| Ranks | Not recorded |
| Iterations reached | Not recorded |
| Adjoint residual, first and last | Not recorded |
| Terminal state | Not recorded. One of: converged by the case's own criterion; stopped by the time limit at iteration N; failed, with the last log lines |
| Memory per node | Not recorded (peak summed resident set over NPOIN, both numbers) |
| Upstream reference match | Not recorded |

**What this is not:** no wing, no 3D case, no product mesh, no gradient checked against finite differences, and no
timing for a product case.

## Prerequisites seen in the distro (before the attempt)

Present: git 2.43.0, gcc and g++ 13.3.0, GNU Make 4.3, Python 3.12.3, Open MPI 4.1.6, pkg-config 1.8.1,
`/usr/bin/time`. Not present: cmake, system meson and ninja, swig. SU2 builds its own meson and ninja from submodules,
and the options used here name no cmake or swig need (Inferred until the build runs).

## x64 machine

Message `20261229T123003Z-arm64-4d89e4b1` in `docs/coordination/xmsg.jsonl` asks: do the installed 8.6.0 binaries
include the AD executables, does the `INC_RANS` SA adjoint run on a shipped case, and what is the memory per node.
Expected back here: `x64-answers.md`.
