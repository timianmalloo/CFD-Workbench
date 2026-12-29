---
id: proof-runs-path-space
title: "T7: product runs reach the solver when the runs root or the user profile holds a space"
type: proof-pack
status: active
owner: "@t7-runs-path"
phase: CLI and solver end-to-end wave (Ruling 333)
tags: [openfoam, wsl2, runs-root, fr-009, 2d-section, wing]
links:
  - { to: proof-w6d-run-from-product, rel: depends-on }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: implements }
review-by: "2027-03-15"
summary: >-
  T5 run 233f46f9 failed at checkMesh because the product runs root, %LOCALAPPDATA%\CFD Workbench\cfd-runs, holds a space:
  the distro's controlDict makes an invalid OpenFOAM fileName fatal, and every OpenFOAM app gets the case folder as its
  working directory, HOME and -case. No earlier run used that root (live proofs set CFDW_LIVE_RUNS_ROOT). The app-owned
  HOME controlDict now sets allowSpaceInFileName 1; four checks, red before and green after, judge every path on every route.
  Live, under a runs folder with three spaces: a 2D section ran 100 iterations, and the 3D wing (4.83 M cells) passed the mesh
  gate and ran 20 iterations on 16 ranks.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Runs path with a space: product runs reach the solver

## The defect

T5's run 233f46f9 (`studio cmd example --exec "/solve confirm --points 25kn@3deg --water-temp 25"`) failed in 15 s with
`CFD-MESH-FAILED`. The product's structured mesher built the mesh; then checkMesh exited at start-up:

```
Exec   : checkMesh ... -case /mnt/c/Users/<user>/AppData/Local/CFD Workbench/cfd-runs/20261216T042649Z-7486ecc6/runs/4da6f00c...
fileName::stripInvalid() called for invalid fileName /mnt/c/Users/<user>/AppData/Local/CFDWorkbench/cfd-runs/...
    For debug level (= 2) > 1 this is considered fatal
```

OpenFOAM prints the name after it has removed the invalid character, so the message shows `CFDWorkbench`. The folder on
disk is `CFD Workbench`.

## Root cause (verified)

Read in the distro, read-only (`/usr/lib/openfoam/openfoam2512`):

- `src/OpenFOAM/primitives/strings/fileName/fileNameI.H` `fileName::valid`: a character is invalid if it is a quote, or
  whitespace, unless it is a space and the info switch `allowSpaceInFileName` is on.
- `fileName::stripInvalid`: when the `fileName` debug switch is above 1, an invalid name ends the process (`std::exit(1)`).
- `etc/controlDict`: `DebugSwitches { fileName 2; }` and `InfoSwitches { allowSpaceInFileName 0; }`.
- `src/OSspecific/POSIX/POSIX.C`: `cwd()` and `home()` build a `fileName` from `getcwd`/`PWD` and `HOME`.
  `argList.C` records `cwd()` (line 1376) before it reads `-case` (`setCasePaths`, line 1490).

The product hands every OpenFOAM app three paths under the runs root: the working directory (the case folder), `HOME`
(`<case>/.home`) and `-case` (`LocalCfdRunSubstrate.RunAppAsync`). The product runs root is
`%LOCALAPPDATA%\CFD Workbench\cfd-runs` (`LocalCfdRunSubstrateFactory.DefaultRunsRoot`, added in e1b7cd71, 2026-12-09,
on top of `SetupFactStore`'s `CFD Workbench` folder from 1f0b14fc, 2026-11-23). So every OpenFOAM app of every run under
that root exits at start-up, on every route: the 2D section, the 3D wing, and the other meshers.

## Why no earlier run showed it

No earlier run ran under the product root. Every live proof of a product surface set `CFDW_LIVE_RUNS_ROOT` to a folder
under `.tmp-cfd/` in the repository, which has no space (W6d `run-live.sh`, W6e, W6f, the live Studio check), and
`cfd-run run` needs `--runs <dir>`. On this computer the product root held one run folder only: T5's, from
2026-12-16 04:26Z. T2b (27dfc0d5, joined in dc445f80) made `studio cmd "/solve confirm"` default to the product factory,
and T5's run was the first run of the product root. The retention join (0dbef7ce) changed the folder layout under the root, not the space.

## The fix

`SolverLauncherPolicy.EmitUserControlDict` (the app-owned HOME controlDict, M1) now also sets
`InfoSwitches { allowSpaceInFileName 1; }`. OpenFOAM reads that file while its library loads, before it reads the working
directory or the arguments, and M1 already depends on it being read (`allowSystemOperations 0` and the "Disallowing"
banner the pipeline checks). The switch admits a space only; quotes stay invalid. Every product surface, `cfd-run run`
and the guided setup's smoke run write this file, so all of them get the fix. No run folder moves and no data changes.

Choices not taken: a runs root without a space still breaks under a profile such as `%USERPROFILE%` named "Jane Doe"; staging the case
elsewhere needs a writable folder outside the profile, and a junction is refused by M5 (`SETUP-SYMLINK-REFUSED`);
relative paths do not help, because OpenFOAM reads the working directory as an absolute path.

## No shell splits a path

A space is safe only while no shell line is built from a path. None is:

- Every solver child is one `ProcessStartInfo` with `ArgumentList` (`SolverLauncher.cs`, `SystemProcessRunner`), so .NET
  quotes each element on the Windows command line.
- `SolverLauncherPolicy.BuildArgv` starts `wsl.exe -d <distro> -e /usr/bin/env -i ... /usr/bin/time -v /usr/bin/openfoam2512
  <app> <args>`. `wsl.exe -e` runs the program without a shell; a `-c` argument is refused (M3).
- `/usr/bin/openfoam2512` runs `etc/openfoam`, which ends in `exec "$@"` for an application (read in the distro).
- There is no `cd`: the working directory is `ProcessStartInfo.WorkingDirectory`. The pipeline runs no `foamDictionary`
  and no separate `postProcess`; the flow sample is `simpleFoam -postProcess -dict system/flowFieldSample`, a relative path.
  mpirun gets `simpleFoam -parallel -case <path>` as separate arguments.
- T5's checkMesh log shows the `-case` path with its space arriving as one argument (OpenFOAM printed it whole).

The checks below also hold this: every child starts through `wsl.exe -e`, never with `-c`, and a `/mnt/` path is always a
whole argument, never part of a longer one.

## Checks

`tests/CfdWorkbench.Analysis.Tests/CfdRunPathTests.cs` stages real cases under a test root with spaces in two segments
(`Jane Doe/.../CFD Workbench/cfd-runs/...`), drives each route through a scripted runner, and judges every working
directory, `HOME` and `/mnt/` argument handed to an OpenFOAM app with a copy of `fileName::valid`, under the switch read
back from the HOME controlDict the run staged:

- `CfdRunPath_RunsRootWithSpace_Section2D_EveryOpenFoamPathIsValid`: blockMesh, checkMesh, simpleFoam, the flow sample
- `CfdRunPath_RunsRootWithSpace_Wing3D_EveryOpenFoamPathIsValid`: checkMesh, decomposePar, mpirun simpleFoam, reconstructPar, the parallel sample
- `CfdRunPath_RunsRootWithSpace_EveryMesher_EveryOpenFoamPathIsValid`: Gmsh with gmshToFoam, cfMesh, snappyHexMesh
- `CfdRunPath_ProductRunsRoot_AndProfileWithSpace_AreValidOpenFoamPaths`: the real default root, and a `Jane Doe` profile

All four failed before the fix (the working directory held a space while the switch was 0) and pass after it.

## Live proof

```
bash docs/proof/runs-path-space/run-live.sh
```

Two runs through the product pipeline, each under `.tmp-cfd/runs path proof .../Jane Doe/AppData/Local/CFD Workbench/cfd-runs`:

1. The root 2D section, 100 iterations: blockMesh, checkMesh and serial simpleFoam.
2. The 3D wing on the structured mesh, 20 iterations: the product's mesh, checkMesh, decomposePar, mpirun with 16 ranks
   (`simpleFoam -parallel`) and reconstructPar.

Each OpenFOAM app passes when it starts without `stripInvalid` and prints the M1 "Disallowing" banner; checkMesh must report
its checks, and each solve must iterate (the 3D one on 16 ranks).

### Result (2026-12-16 06:33Z, solver lease held by T7, nothing else running)

Both legs reached the solver under a runs folder whose path holds three spaces
(`.tmp-cfd/runs path proof 20261216T063329Z/<leg>/Jane Doe/AppData/Local/CFD Workbench/cfd-runs/runs/<key>`). checkMesh's
log shows that path in `-case` as one argument. No log holds `stripInvalid`, and every app printed the M1 "Disallowing" banner.

| | 2D section (run 7d1dfbd1) | 3D wing, structured (run fc054340) |
|---|---|---|
| Wall time (CLI) | 46 s | 581 s |
| Mesh | blockMesh, 75,078 cells | product structured mesh, 4,826,688 cells |
| checkMesh | ran its checks; mesh gate passed | ran its checks; mesh gate passed |
| Solve | serial simpleFoam, 100 iterations (`Time = 100`) | decomposePar, then `mpirun -np 16 simpleFoam -parallel` (`nProcs : 16`), 20 iterations (`Time = 20`), `End` |
| After the solve | harvested | reconstructPar started, then "No times selected" (exit 1) |
| Record state | `CompletedResidualNotMet` (iteration cap, as asked) | `Failed`, `CFD-SOLVE-FAILED` "Solver exited with code 1." |

The 3D `Failed` comes from the proof's 20-iteration cap, not the path. The case writes every 50 iterations
(`writeInterval 50`, `endTime 20`), so the solve wrote no time folder (`processor0` holds `0` and `constant` only), and
reconstructPar found nothing to rebuild. This is a separate finding: `--max-iterations` below the write interval writes no
result, and the failure names the solver when reconstructPar exited.

Logs and the run folders stay under `.tmp-cfd/` (git-ignored; they carry the host and user names).

## Not covered

- The flow sample runs only on a converged run, so the live 3D run (20 iterations) does not reach it; it is checked against
  the rule only. reconstructPar started under the path but rebuilt no time (see above); a converged product run rebuilds one.
- The Desktop Run area, the guided CFD check and Studio were not launched live; they build the same `LocalCfdRunSubstrate`
  through `LocalCfdRunSubstrateFactory`, which writes the same HOME controlDict.
- The guided setup's cavity smoke run (`SolverLauncher.RunOpenFoamSmokeAsync`, under `...\CFD Workbench\solver-setup\runs`)
  writes the same controlDict but was not run live or checked here.
- A quote in the path (a profile named "O'Brien") stays invalid for OpenFOAM, so such a run still exits at
  start-up. It is a finding, not fixed here.
