---
id: proof-su2-build-omp
title: "SU2 8.5.0 without MPI: trial recipe and what the product would have to change"
type: proof-pack
status: draft
owner: "@timianmalloo"
phase: experiment
tags: [su2, linux, x64, arm64, openmp, licence]
links:
  - { to: design-m3-one-mesh-slices, rel: relates-to }
  - { to: proof-su2-build, rel: depends-on }
review-by: "2027-02-01"
summary: "A threads-only SU2 build without MPI, METIS, ParMETIS and TecIO, because ParMETIS may not be redistributed. Not yet run."
---

# SU2 8.5.0 without MPI (trial, not yet run)

ParMETIS may not be passed on ([licence review](../../../tools/su2-release/LICENCE-REVIEW.md)). This recipe leaves it out.

- `build.sh`: the [proven recipe](../su2-build/build.sh) with `-Dwith-mpi=disabled -Dwith-omp=true -Denable-tecio=false -Denable-cgns=false`, no Open MPI packages, a verbose log and another archive name. Same SU2 commit, compiler and package pins. Processor levels are those of the proven build, never `native`: `x86-64` (every x64 processor) and `armv8-a`. No product case asks for a Tecplot file: `Su2CaseEmitter.cs:79` asks for `RESTART`, line 74 for CSV tables.
- `check_absent.py`: `ldd` and the symbol table of all five programs, their link lines, the built libraries, the compiled files and headers.
- `smoke.py`: the same NACA0012 case with 1, 2, 4 and 8 threads (`-t`), each against the proven MPI lift 0.2997009949 within 0.01, with wall and processor seconds, peak memory and peak thread count.

The workflow `.github/workflows/su2-release.yml` is started by hand. It writes and scans the source archive (general patterns only; the private words are scanned on the laptop, on the draft), builds from the SU2 repositories, checks, builds again from the source archive with the network cut, compares the bytes, and writes a draft release once the hashes are pinned ([checks before publishing](before-publishing.md)).

Run 53314250636 failed to compile without CGNS: SU2 8.5.0 has one include path (`CFlowTractionInterface.cpp:34`) that only resolved through a CGNS include directory. The recipe adds `-I../source/SU2_CFD/src/interfaces`; no other relative include of SU2 has this fault (the four others are guarded by `HAVE_MLPCPP`). No upstream issue was found by a search of `su2code/SU2`.

Run 53298703084 built the recipe **with CGNS** on both processors, twice each with equal bytes (x86_64 archive `211c6f0702eee70766b5793ebee8008f276d52ce58e21be6704e891179ef51bc`, aarch64 `22137d1e66549d0bd34b7d87e6b8088847b64511037ddaa31522b7aa26e9cad2`). The recipe has changed since, so these hashes are history and not pins. The changed recipe has not run.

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
