---
id: proof-su2-stage0
title: "SU2 stage 0: do the adjoint tools exist and run? (off-product spike)"
type: proof-pack
summary: "Bounded spike for FR-228 (Ruling 374 option A): OpenFOAM's adjoint tutorial, one SU2 v8.5.0 AD build on aarch64, one SU2 adjoint case, and questions to the x64 machine. Prepared; nothing run yet."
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
measured reads **Not recorded**. Time box: one working day, four hours of compile and solver time together.

## Answers

| Question | Answer |
|---|---|
| Does the OpenFOAM adjoint run here? | Not recorded |
| Does SU2 with AD build here? | Not recorded |
| Does the SU2 adjoint run here? | Not recorded |
| What is the memory per node? | Not recorded |

## Method

`su2-stage0.sh` in this folder, inside the WSL distro `cfdw-openfoam2512-arm64`, from the repository root:

```
wsl -d cfdw-openfoam2512-arm64 --cd <repo> --exec bash docs/proof/su2-stage0/su2-stage0.sh <fetch|a|b|c>
```

Sources, binaries and full logs stay in a scratch folder inside the distro (`/var/tmp/cfdw-xs-r1`), outside git.

- **fetch** (done). The distro has no tutorial files, so the script downloads `openfoam2512-tutorials` 2512.0-2 from the
  distro's existing OpenFOAM repository and unpacks it into scratch. Nothing is installed and no apt source changes.
  It also fetches SU2 `v8.5.0` (the pin in `Su2CaseEmitter.cs`), commit `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`,
  with its submodules, and one case folder of `su2code/TestCases` at the same tag.
- **a**: stock case `shapeOptimisation/sbend/turbulent/SA/primalAdjoint`, run unchanged with its own `Allrun`
  (4 ranks).
- **b**: one attempt, `./meson.py setup build -Denable-autodiff=true --prefix=<scratch>`, then `ninja install`, at most
  8 jobs. No option is added to get past a failure.
- **c**: stock regression case `disc_adj_incomp_rans/naca0012/turb_naca0012_sa.cfg`, unchanged, 4 ranks, one hour
  limit. The SU2 tutorials repository at `v8.5.0` has no incompressible RANS SA adjoint case that we found, so this is
  the regression case that SU2 itself checks on aarch64 (`TestCases/parallel_regression_AD.py`).

Peak memory is the summed resident set of the solver's processes, sampled once a second; `/usr/bin/time -v` gives the
wall time and the largest single process.

## Prerequisites seen in the distro (before the attempt)

Present: git 2.43.0, gcc and g++ 13.3.0, GNU Make 4.3, Python 3.12.3, Open MPI 4.1.6, pkg-config 1.8.1,
`/usr/bin/time`. Not present: cmake, system meson and ninja, swig. SU2 builds its own meson and ninja from submodules,
and the options used here name no cmake or swig need (Inferred until the build runs).

## x64 machine

Message `20261229T123003Z-arm64-4d89e4b1` in `docs/coordination/xmsg.jsonl` asks: do the installed 8.6.0 binaries
include the AD executables, does the `INC_RANS` SA adjoint run on a shipped case, and what is the memory per node.
Expected back here: `x64-answers.md`.
