---
id: proof-su2-build-omp
title: "SU2 8.5.0 without MPI and CGNS: the build recipe, its proof and what the product would have to change"
type: proof-pack
status: draft
owner: "@timianmalloo"
phase: experiment
tags: [su2, linux, x64, arm64, openmp, licence]
links:
  - { to: design-m3-one-mesh-slices, rel: relates-to }
  - { to: proof-su2-build, rel: depends-on }
review-by: "2027-02-01"
summary: "A threads-only SU2 build without MPI, METIS, ParMETIS and TecIO, because ParMETIS may not be redistributed; CGNS, HDF5 and SU2's Python tools are out too. The programs were proven on both processors by run 53317068373; the archives without the Python tools wait for their trial."
---

# SU2 8.5.0 without MPI and CGNS

## The recipe changed on 2 January 2027: SU2's Python tools are out

The archives hold the five programs and the licence texts (`share/licenses`), and no Python file. The source archive holds what the build
reads and the recipe (`CFD-Workbench/build.sh`). `build.sh` takes three lines out of its working copy of SU2's `meson.build`: the Python
tools, the unit tests and their library ([why, and the licence side](../../../tools/su2-release/LICENCE-REVIEW.md)).

So the archives change. Their pins are `null` until the trial of this recipe (`rehearsal/su2-omp-7`) gives them; `release.py make` refuses until then.
The pins of `SU2_CFD` stay those below: no compiled file, option or flag changed, and the trial refuses another program.
The pin of the source archive comes from `release.py` on the laptop; the trial compares it.

## Result of the earlier trial, run 53317068373 (2027-01-02, commit `325c746f7`: head `428b347a2` plus the trial workflow only)

Green on `ubuntu-24.04` (image 20261129.29.1) and `ubuntu-24.04-arm` (image 20261213.212.1). The trial kept no file.

| | x86_64 | aarch64 |
|---|---|---|
| Archive SHA-256 | `f2d23bbae613e14400313a75c2eed2f9eed2b59aef81ba144d39bdcaec2170b5` | `d4e223e058b2adac7d737c89bc73b6b66a0750185bb541437c8421683eb97fda` |
| `SU2_CFD` SHA-256 | `b4f9d5580237a3f7ae584b6dc3f6b2e51967d7a92b8c619b01eacf0266a24e57` | `e29961fa3643838c9e9d8b482d12acc721f311f63e8220ffc44e280fb69ec3dc` |
| Wall seconds, 1 / 2 / 4 / 8 threads | 0.49 / 0.35 / 0.33 / 0.51 | 0.57 / 0.38 / 0.24 / 0.63 |

- Two builds from the SU2 repositories: equal byte for byte.
- The build from the source archive with the network cut: equal archive and `SU2_CFD`.
- No MPI, METIS, ParMETIS, TecIO, CGNS or HDF5 in the five programs.
- Lift 0.3065 to 0.3074 with 1, 2, 4 and 8 threads, all within 0.01 of the proven MPI lift.
- Scan of the files of the set with general patterns: no finding. The private words were not looked for.
- The source archive was `f46a0d12f6daef339432b7b347e177f024b25eaa3e25447fafd63451e55c9b14` (not a pin).

The two `SU2_CFD` hashes are still the pins in `tools/su2-release/pins-omp.json`. The archive hashes were; those archives held SU2's Python tools.

**What this case does not show:** the speed of several threads on a real wing. The case is a small 2D section, 20
iterations, well under one second, on machines with 4 processors; 8 threads are slower than 4 there. It also does not
show that a result is right on a finer mesh or a 3D case.

ParMETIS may not be passed on ([licence review](../../../tools/su2-release/LICENCE-REVIEW.md)). This recipe leaves it out.

- `build.sh`: the [proven recipe](../su2-build/build.sh) with `-Dwith-mpi=disabled -Dwith-omp=true -Denable-tecio=false -Denable-cgns=false`, no Open MPI packages, a verbose log and another archive name. Same SU2 commit, compiler and package pins. Processor levels are those of the proven build, never `native`: `x86-64` (every x64 processor) and `armv8-a`. No product case asks for a Tecplot file: `Su2CaseEmitter.cs:79` asks for `RESTART`, line 74 for CSV tables.
- `check_absent.py` (reads `source_exclude` in `pins-omp.json` for what may not be compiled): `ldd` and the symbol table of all five programs, their link lines, the built libraries, the compiled files and headers.
- `settled.py`: the settled lift of the same case for threads and MPI ranks; result at the end of this page.
- `smoke.py`: the same NACA0012 case with 1, 2, 4 and 8 threads (`-t`), each against the proven MPI lift 0.2997009949 within 0.01, with wall and processor seconds, peak memory and peak thread count.

The workflow `.github/workflows/su2-release.yml` is started by hand. It writes and scans the source archive (general patterns only; the private words are scanned on the laptop, on the draft), builds from the SU2 repositories, checks, builds again from the source archive with the network cut, compares the bytes, and writes a draft release once the hashes are pinned ([checks before publishing](before-publishing.md)).

Run 53314250636 failed to compile without CGNS: SU2 8.5.0 has one include path (`CFlowTractionInterface.cpp:34`) that only resolved through a CGNS include directory. The recipe adds `-I../source/SU2_CFD/src/interfaces`; no other relative include of SU2 has this fault (the four others are guarded by `HAVE_MLPCPP`). No upstream issue was found by a search of `su2code/SU2`.

Run 53298703084 built the recipe **with CGNS** on both processors, twice each with equal bytes (x86_64 archive `211c6f0702eee70766b5793ebee8008f276d52ce58e21be6704e891179ef51bc`, aarch64 `22137d1e66549d0bd34b7d87e6b8088847b64511037ddaa31522b7aa26e9cad2`). The recipe has changed since, so these hashes are history and not pins.

## Input for Amendment 3: what says MPI or ranks

No `osc pt2pt` setting appears in these documents or in `src`.

| Where | What it says now | With threads |
|---|---|---|
| ADR-0014 line 222 (Amendment 2) | separate Linux MPI builds; one eight-rank smoke solve | threaded builds; a smoke with a named thread count |
| ADR-0014 line 223 | forbid `--allow-run-as-root` | an MPI launcher option; the rule "never root" stays, the option goes |
| ADR-0014 line 205 | rank checks before a solve on a conversion | mesh checks, not the build: the CFD lens decides what replaces MPI-rank evidence |
| m3-one-mesh-slices.md 36 | OpenFOAM MPI permissions | OpenFOAM only; stays |
| m3-one-mesh-slices.md 69 | pin Open MPI; `-Dwith-mpi=enabled` | the three options above; no Open MPI |
| lines 72, 99 | no arbitrary MPI options; smoke under the launch contract | thread count is the one typed number; `OMP_*` environment fixed or empty |
| line 74 | one summary with `Cores` equal to 8; eight PIDs prove nothing | `Cores` is the MPI size and reads 1. Evidence must be the thread count of the process |
| line 75 | qualification bound to MPI; remove after ranks exit | drop MPI from the identity; after the process exits |
| line 91 | planted `.openmpi/mca-params.conf` affects no rank | no Open MPI: the red test goes or is replaced by a planted-environment test; the private HOME stays |
| line 93 | reap every rank; orphan scan | one process and its threads |
| line 97 | `/usr/bin/mpirun -n 8 .../SU2_CFD wing.cfg` | `.../SU2_CFD -t <n> wing.cfg` |
| line 101 | retest MPI, stop, cleanup | retest stop and cleanup |
| lines 105, 107 | hashes after all ranks exit; record ranks | after the process exits; record threads |
| m3-one-mesh.md 41, 43 | explain rank differences; eight-rank memory peak | measure again with threads |
| m3-one-mesh.md 47 | pin Linux MPI hashes; eight-rank smoke | threaded pins and smoke |
| `SolverLauncher.cs`, `SolverLauncherPolicy.cs` (46, 369–375), `ICfdRunSubstrate.cs:425` | `mpirun`, master-rank banner, rank count | OpenFOAM only; stays. SU2 needs its own typed target without `mpirun` |
| `Su2CaseEmitter.cs` | no MPI or rank setting | unchanged |

## The settled comparison: the rule, written before any comparison was run

The question of the numerics lens: is the settled lift of the smoke case the same within 1e-5 for 1, 2, 4 and 8 threads and eight MPI ranks?

**Settled** means both, at the end of a fixed number of steps (never a clock):

- the density residual is at or below -8, the value of `CONV_RESIDUAL_MINVAL` in the `config_template.cfg` of SU2 8.5.0;
- over the last 1000 steps the highest and the lowest lift are no more than 1e-7 apart, a hundredth of the limit of the lens. This is stricter than the mean change per step that SU2 itself watches (`CONV_CAUCHY_EPS`), because a slow drift passes that one.

**Settings** are chosen with one thread only. The first of this list that settles is used for every run:

1. the case as SU2 ships it;
2. the same equations, another way to the solution: `MGLEVEL= 0`, then also `CFL_NUMBER= 10`;
3. `VENKAT_LIMITER_COEFF= 0.05`, the default of SU2, in place of 0.01: SU2 writes that too small a value "will slow the convergence and add extra diffusion" ([slope limiters](https://su2code.github.io/docs_v7/Slope-Limiters-and-Shock-Resolution/));
4. `SLOPE_LIMITER_FLOW= NONE`.

Freezing the limiter (`LIMITER_ITER`) is not used: the frozen limiter depends on the way there, so two right runs could differ.

A run that does not settle is no evidence, for or against.

## The settled comparison: the result, run [53340633159](https://github.com/timianmalloo/CFD-Workbench/actions/runs/53340633159) (2027-01-02)

**The same within 1e-5.** With 1, 2, 4 and 8 threads and with eight MPI ranks, on both processors, the settled lift is
0.335769160965: no difference in the 12 decimals printed. The run built the programs again; all four archives equal the pins.

| | Residual after 5000 steps | Lift | Settled |
|---|---|---|---|
| As SU2 ships it, 1 thread | -4.95 | 0.3357255 from step 300 to 4000, 0.3358624 at the last step | no |
| No multigrid, 1, 2, 4, 8 threads, eight ranks | -15.6 to -15.7 | 0.335769160965 in all ten runs | yes, at about step 1000 |

- **Why the third trial did not end:** with multigrid, as SU2 ships the case, the residual stops falling at -4.95
  after about 200 steps. It cannot reach -10. Without multigrid, with the same equations, mesh, limiter and CFL number, it falls to
  rounding level. So multigrid stalls the case, not the limiter. Why multigrid does so was not looked into.
- **Why the lifts at step 20 differ:** they are on the way, not at the end: 0.3065 to 0.3074 there, 0.3358 settled.
  SU2 splits its LU-SGS and ILU preconditioners by thread (`CSysMatrix.cpp`, `omp_partitions`), and its
  `config_template.cfg` says that level scheduling "keeps the effectiveness of the preconditioner independent of the number of
  threads", which the default does not. SU2's own regression list for threads expects 0.306821 at step 20 (`hybrid_regression.py`);
  ours gives 0.30682 with 2 threads.
- **Not covered:** any settled flow with multigrid, since the one run with it did not settle, so nothing says that it would be the same; 3D; a viscous flow; whether 0.33577 is right for
  the flow (one mesh). The product's SU2 cases have multigrid off (`Su2CaseEmitter.cs:68`), as here.

**Numerics lens, 2 January 2027:** condition 1 is met, also with multigrid off. The 2.5 % was an unsettled run and no fault of the build. Yes to the amendment for building and publishing only.

Its row:

> With multigrid, one thread: not settled, residual stalled at -4.95. Lift was flat from step 300 to 4000, then 1.4e-4 higher at step 4999. Cause and step unknown.
> This is 14 times our 1e-5 limit. Multigrid stays off in product cases until explained.
> A flat lift alone never counts as settled; the residual must pass too.

No new pins: the recipe, the release set and the binaries did not change; the run built the pinned archives again.

**That eight ranks ran:** `settled.py` did not prove this when run 53340633159 used it (found by a reader: two folders without MPI would
have passed). That run built the MPI program from the proven recipe with the pinned hash. Eight separate copies would also have
repeated the one-thread history, but at step 10 the lift is 0.1157 with ranks and 0.1164 with one thread. Since then `settled.py` reads the MPI size
that SU2 prints and counts the threads, and refuses a run that is not what its name says. That version has not run on a real SU2 yet.

To repeat: `python3 settled.py WORKDIR MPI_WORKDIR` after both builds (`settled.py`).
