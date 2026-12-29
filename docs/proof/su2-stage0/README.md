---
id: proof-su2-stage0
title: "SU2 stage 0: do the adjoint tools exist and run? (off-product spike)"
type: proof-pack
summary: "Bounded spike for FR-228 (Ruling 374 option A, Ruling 382 D3): OpenFOAM's adjoint tutorial, one SU2 v8.5.0 AD build on aarch64, one SU2 adjoint regression case, and questions to the x64 machine. Run on 2026-12-29: both adjoints ran here and SU2 v8.5.0 with AD built on the first attempt."
status: active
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
| Does the OpenFOAM adjoint run here? | yes | `openfoam-adjoint.log`, exit 0 |
| Does SU2 with AD build here? | yes | `su2-configure-1.log`, exit 0; `su2-build-1.log`, exit 0 |
| Does the SU2 adjoint run here? | yes | `su2-adjoint.log`, exit 0 |
| What is the memory per node? | yes | `su2-adjoint.log`, exit 0: 30.73 KiB, a lower bound (447,972 KiB / 14,576 nodes, 4 ranks) |

A `yes` or `no` names its log and exit code (for example: `su2-adjoint.log`, exit 0). For the memory question,
`yes` means measured; the number is in the SU2 adjoint facts below. `check` enforces this table: each log that
a `yes` or `no` names carries its own exit code.

## Method

`su2-stage0.sh` in this folder, inside the WSL distro `cfdw-openfoam2512-arm64`, from the repository root:

```
wsl -d cfdw-openfoam2512-arm64 --cd <repo> --exec bash docs/proof/su2-stage0/su2-stage0.sh <fetch|a|b|c|check|selftest>
```

Sources, binaries and full logs stay in a scratch folder inside the distro (`/var/tmp/cfdw-xs-r1`), outside git.
Every timed step draws on one ledger there; a step's limit is the smaller of its own and what is left, and at zero it
prints `Not run: time box`. `fetch` does not count.

A second run needs a fresh scratch folder, because the build attempt and the seconds used are kept there. `fetch`
fails if the two commits or the package sha256 differ from the values below. Give the folder with `W`:

```
wsl -d cfdw-openfoam2512-arm64 --cd <repo> --exec env W=/var/tmp/<new folder> bash docs/proof/su2-stage0/su2-stage0.sh fetch
```

- **fetch**. **The product's distro ships no tutorials.** The script downloads the package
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
| Ranks | 4 (the reference comparison: 2) |
| Iterations reached | history `Inner_Iter` 9831, the last row (counted from 0); limit in the cfg 99999 |
| Adjoint residual, first and last | `rms[A_P]` (log10): -3.268919838, then -14.00048233. The other adjoint residual, `rms[A_nu]`, ended at -9.216444939 (log10) |
| Terminal state | converged by the case's own criterion (`rms[A_P]` < -14). That criterion is on `rms[A_P]` only |
| Memory per node | 447,972 KiB peak summed resident set / 14,576 NPOIN = 30.73 KiB (shared pages count once per rank). This is a lower bound: the resident set was sampled once a second, and the peak came 0.105 s before the end, in the last sample, so a higher one may have been missed. Upper bound (**derived**): 4 ranks × 115,320 KiB (the largest single process) = 461,280 KiB, or 31.65 KiB per node |
| Upstream reference match | match at iteration 10 (tolerance 1e-5): got 10, -3.846020, -1.023517, 0; upstream 10.000000, -3.846020, -1.023517, 0.000000. The fourth value is 0 against 0, so it is weak evidence |

`run-extract.txt` holds the source of the iteration count, the residuals and the time of the peak sample: the header, the
first row and the last row of the run's history, and two file times. `check` fails if a figure here differs from it; a
figure with no source reads `not checked`. `selftest` runs the guards of `check` and of the missing-history case on stub
input, with no solver.

**What this is not:** no wing, no 3D case, no product mesh, no gradient checked against finite differences, and no
timing for a product case.

Extrapolation to 5.8 million nodes: about 170 GiB (**Inferred**). Model: 30.73 KiB per node times 5.8e6, linear. The
measured case is 2D with 14,576 nodes and 4 ranks; a 3D stencil and a fixed per-rank overhead push the figure in
opposite directions, so neither its size nor the sign of its error is known. It is arithmetic and not a sizing figure;
no decision uses it; it leaves out the tape per 3D edge, preaccumulation, halo growth with the number of ranks, and
the linear solver settings.

## Results, arm64, 2026-12-29

| Step | Exit | Wall time | Peak summed resident set | Largest single process |
|---|---|---|---|---|
| a: OpenFOAM tutorial, 4 ranks | 0 | 52.57 s | 421,332 KiB | 142,528 KiB |
| b: SU2 configure | 0 | 73.41 s | 2,028,260 KiB (`cc1plus` only) | 266,172 KiB |
| b: SU2 build, 8 jobs | 0 | 285.39 s | 6,332,320 KiB (`cc1plus` only) | 1,519,712 KiB |
| c: SU2 adjoint, 4 ranks | 0 | 110.27 s | 447,972 KiB | 115,320 KiB |
| c: reference run, 2 ranks | 0 | 0.84 s | Not recorded (ended before a sample) | 193,600 KiB |

Box used: 530 of 14,400 s. AD executables installed: `SU2_CFD_AD`, `SU2_DOT_AD`. The SU2 tree was unpatched, no
option beyond `-Denable-autodiff=true` and the prefix was added, and no tool was put in scratch.

Time-box refusal, checked with no solver: the ledger was set to 2 s by hand to stand for a first step, then
`W=<scratch> SU2_STAGE0_BOX=2 bash docs/proof/su2-stage0/su2-stage0.sh stub 5` printed
`stub: Not run: time box (used 2 of 2 s)` and exited 3.

After **a**: `package state of openfoam2512-tutorials: not-installed`. Log excerpts:

```
p1 solution converged in 1213 iterations
as1 solution converged in 2699 iterations
***Reached adjoint eikonal convergence limit, iteration 50***
End
```

The eikonal line is part of the stock tutorial's run; the primal and adjoint solutions converged.

```
|                    rms[A_P]|      -14.0005|         < -14|         Yes|
All convergence criteria satisfied.
```

The reference comparison was first printed as `Not recorded` because the script expected five screen columns and this
case prints four. The parser was fixed and re-read the same log (`match` verb); nothing was run again.
The parser was corrected after the run; a separate read-only Claude Opus 5.6 session, not the author, derived the
match again from the same log before the join, and the comparison is the one that upstream makes
(`parallel_regression_AD.py:128-132` at `v8.5.0`).

## Prerequisites seen in the distro (before the attempt)

Present: git 2.43.0, gcc and g++ 13.3.0, GNU Make 4.3, Python 3.12.3, Open MPI 4.1.6, pkg-config 1.8.1,
`/usr/bin/time`. Not present: cmake, system meson and ninja, swig. SU2 builds its own meson and ninja from submodules,
and the build with these options needed neither cmake nor swig.

## x64 machine

Message `20261229T123003Z-arm64-4d89e4b1` in `docs/coordination/xmsg.jsonl` asks: do the installed 8.6.0 binaries
include the AD executables, does the `INC_RANS` SA adjoint run on a shipped case, and what is the memory per node.
Expected back here: `x64-answers.md`.
