---
id: adr-0014-openfoam-wsl2-windows-nvidia
title: "ADR-0014: OpenFOAM ESI v2512 in WSL2 on Windows, NVIDIA GPU through petsc4Foam"
type: adr
status: accepted
owner: "@w6-openfoam"
phase: W6 groundwork (Ruling 309 D2, Ruling 310 D1 and D6)
tags: [adr, backend, openfoam, v2512, wsl2, windows, arm64, nvidia, petsc4foam, su2, security]
links:
  - { to: adr-0012-openfoam-backend-macos, rel: supersedes }
  - { to: proof-wsl-area5-build, rel: depends-on }
  - { to: proof-w6a-valid-case, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: spec-cfd-workbench-v1, rel: implements }
review-by: "2027-03-08"
summary: >-
  The CFD backend is OpenFOAM ESI v2512 (signed arm64/x64 .deb from dl.openfoam.com) in a dedicated WSL2 distro
  (named by RouteCatalogue, Amendment 1), launched argv-only through wsl.exe with an app-owned HOME
  controlDict (Disallowing). The pressure solve can run on the NVIDIA GPU through petsc4Foam (PETSc 3.26 + CUDA);
  native CPU GAMG stays selectable and the default is chosen by measurement. SU2 is unsupported and refused with a
  typed code. macOS is removed as a target (Ruling 310 D1), so ADR-0012 is superseded. Amendment 1: the structured C-grid is the 3D wing's mesh route of record.
---

# ADR-0014: OpenFOAM ESI v2512 in WSL2 on Windows, NVIDIA GPU through petsc4Foam

**Status:** accepted under Ruling 309 D2 and Ruling 310 D6 (operator, 2026-12-08; `docs/notes/rulings.md`).
It supersedes ADR-0012 (OpenFOAM on macOS), which Ruling 310 D1 retires with the macOS target.

## Context

- Ruling 310 D1: Windows x64 and Windows ARM64 are the only targets. ADR-0012 described a macOS-only substrate.
- Ruling 310 D6: the backend is the dedicated WSL2 distro `cfdw-openfoam2512-arm64` qualified by A5-RESUME
  (`docs/proof/wsl-area5-build/README.md`). A valid case is emitted by the product pipeline, staged and run in that
  distro, passes checkMesh, meets its stated convergence criterion, and is compared with an independent reference.
- A5-RESUME measured the GPU pressure solve slower than native GAMG at 14,336 cells (27.77 s vs 5.18 s), so the GPU
  default cannot be assumed.

## Decision

1. **Solver.** OpenFOAM ESI v2512, build `_bd2b6720-20260127`, installed from the signed OpenCFD apt repository
   (`openfoam2512=2512.0-2`, key fingerprint `DC93C096174122E256DA24063386DD74948D208F`) into its own WSL2 distro.
   The host's other distros are never touched. Default distro name: `cfdw-openfoam2512-arm64`
   (`LocalCfdRunSubstrate.DefaultDistro`).
2. **Launch.** `wsl.exe -d <distro> -e /usr/bin/env -i <fixed allow-list> [/usr/bin/time -v] /usr/bin/openfoam2512 <app>`.
   No shell string, no `-c`, `SystemRoot` kept for the RPC (defect class WSL-CLEAN-ENV-M1), app-owned HOME whose
   controlDict sets `allowSystemOperations 0`; the `Disallowing` banner is checked on the solve log.
3. **Mesh route.** blockMesh background box, snappyHexMesh with the product's own half-wing STL
   (`StlExport.Build(..., StlScope.Half, PrintMm)`, millimetres, `scale 0.001` in the geometry entry), then
   `checkMesh -allGeometry -allTopology`. Its log is parsed into `MeshMetrics`; the mesh gate runs on what was observed.
4. **GPU.** The pressure equation can be solved by petsc4Foam (`solver petsc`, `mat_type aijcusparse`) from
   `/opt/cfdw-f1/openfoam-module/lib/libpetscFoam.so` built against PETSc 3.26.0 `--with-cuda-arch=121`. Native GAMG
   stays selectable. The default arm is the one the valid-case measurement favours (`docs/proof/w6a-valid-case`), and
   the arm that ran is read from the solver log, never from the configuration. The arm comparison needs a valid case
   first (G10: both arms at equal Cl and Cd), so the default stays native GAMG until that measurement exists.
5. **SU2.** Unsupported. `LocalCfdRunSubstrate` refuses any backend other than OpenFOAM ESI with
   `CFD-BACKEND-UNSUPPORTED`; the SU2 emitter stays for the record only.

## Licence and packaging

- OpenFOAM ESI is GPL-3.0-or-later. The product never links or redistributes it: the user's distro holds the signed
  package and the product starts it as a separate process (argv only). No OpenFOAM source or binary ships with the app.
- PETSc (BSD-2-Clause) and petsc4Foam (GPL-3.0) are built inside the same distro by `tools/wsl-build-openfoam-cuda.sh`
  from pinned, hash-checked sources; CUDA 13.2 comes from NVIDIA's signed apt repository. None of them ship with the app.
- The distro is provisioned by the scripts in `tools/wsl-*.sh` and qualified by the receipts in
  `docs/proof/wsl-area5-build/`.

## Security notes (allow-list changes)

- **Launcher allow-list:** `OpenFoamApp.SnappyHexMesh` joins the typed app list. snappyHexMesh reads only the case's
  own `system/snappyHexMeshDict` and `constant/triSurface/wing.stl`; the dict is emitted from typed values and linted
  (M4) like every other case file, and the STL bytes come from the product's own tessellation, never from user text.
  `/usr/bin/time -v` is inserted as a fixed argv element (no arguments of its own from the case) to read peak RSS.
- **cfMesh (Ruling 315, route e):** `OpenFoamApp.SurfaceFeatureEdges` and `OpenFoamApp.CartesianMesh` join the typed
  app list; both ship in the same signed `openfoam2512` package, so no new package or binary enters the distro.
  `surfaceFeatureEdges` gets fixed argv only (`-angle 30 constant/triSurface/domain.stl constant/triSurface/domain.fms`,
  constants in `OpenFoamCaseEmitter`, relative to the case). `cartesianMesh` gets no case-supplied argument and reads
  the case's own `system/meshDict` (emitted from typed values and linted, M4) and the `.fms` above. `domain.stl` is
  built by `CfMeshSurface.Build` from the product's own tessellation and typed domain extents, never from user text.
  The run key, clean `env -i` list, app-owned HOME and `Disallowing` controlDict are unchanged. `checkMesh` gains the
  fixed `-writeFields (cellDeterminant)` pair; it writes one field file inside the case directory.
- **Gmsh (Ruling 315, route b):** `OpenFoamApp.Gmsh` and `OpenFoamApp.GmshToFoam` join the typed app list. Gmsh is a
  new system package in the distro only: `gmsh 4.12.1+ds1-1.1build2` (arm64) from `ports.ubuntu.com noble/universe`,
  installed with `apt-get` after `gpgv` verified each noble `InRelease` against the Ubuntu archive keyring; the `.deb`'s
  SHA-256 equals the signed `Packages` index (receipt `docs/proof/w6a-valid-case/gmsh-provenance.txt`). The host
  Ubuntu-24.04 distro is untouched. Gmsh (GPL-2.0-or-later) is not an OpenFOAM app: the launcher runs it by the
  absolute path `/usr/bin/gmsh`, without the `openfoam2512` wrapper and without `-case`, under the same `env -i` list,
  app-owned HOME and `/usr/bin/time -v`; its argv is fixed (the case's `.geo`, `-3 -format msh22 -o constant/wing.msh`,
  absolute WSL paths inside the run directory). The `.geo` language can run programs (`SystemCall`, `OnelabRun`) and
  read or write files (`Include`, `Merge`, `Save`), so the emitter writes it only from typed numbers and
  `GmshCase.ValidateGeo` refuses those commands and any quoted string outside the allow-list (`wing-gmsh.stl` and the
  four physical-group names); the OpenFOAM dictionary lint (M4) checks every other case file as before. `gmshToFoam`
  ships in the signed `openfoam2512` package and gets one fixed argument (the `.msh` path); the substrate then sets the
  patch types in `constant/polyMesh/boundary` (`wing` wall, `symmetry` symmetry) from constants. `wing-gmsh.stl` is
  built by `GmshCase.BuildSurface` from the product's own tessellation, never from user text.
- **GPU arm (not wired in W6a):** when the GPU arm is wired it adds fixed constants only to the `env -i` list
  (`LD_LIBRARY_PATH` to the PETSc, CUDA and petscFoam library directories, `PETSC_OPTIONS=-use_gpu_aware_mpi 0`) and
  `petscFoam` to foam-dict-lint `LIBS_ALLOWED`; that change carries its own security note. W6a changes neither list.
- **Cancel:** `wsl.exe -d <distro> -u root -e /usr/bin/pkill -TERM|-KILL -f <runKey>`; the run key is validated by
  `SolverLauncherPolicy.ValidateRunKey` (`^[A-Za-z0-9_-]{1,64}$`), so the pattern cannot carry a regex or a path.

## Consequences

- The Run area (round 3) can wire `LocalCfdRunSubstrate` with the default distro and a pressure-solver arm.
- Cancel, orphan scan, tree-kill escalation and peak RSS are measured inside the distro, not inferred from `wsl.exe`.
- The mesh gate (`MeshGateEvaluator`) carries Ruling 315's R1-R5 for the unstructured mesh: layers, expansion ratio,
  regions and the determinant split are measured from the polyMesh (`PolyMeshProbe`), and the wing patch is compared
  with the staged STL. Whether a mesh of the AR 8 wing passes it is a measurement recorded in
  `docs/proof/w6a-valid-case/README.md`. snappyHexMesh and cfMesh stay selectable (`cfd-run run --mesher`); cfMesh failed the gate in three configurations, so Gmsh is the route of record under Ruling 315.

## Rollback

- The backend is a separate distro: `wsl --unregister cfdw-openfoam2512-arm64` removes it without touching the host
  or any other distro, and the product falls back to the not-ready Run state (no solver route).
- The code change is additive behind `LocalCfdRunSubstrate`; reverting the W6a commits restores the stubbed substrate.
- Re-provisioning is `tools/wsl-build-openfoam-cuda.sh` from the receipts in `docs/proof/wsl-area5-build/`.

## Amendment 1 — mesh route and distro name (Ruling 381, 2026-12-29)

The decision text above is unchanged. This amendment says which parts of it no longer hold.

### Part A — mesh route of a 3D wing

**Authority:** the human's direction recorded in Ruling 378: "the structured mesh route stays, with no unstructured route
for a wing and FR-083 inside the structured route".

- The route of record for a 3D wing is the structured C-grid of `StructuredWingMesh` (FR-057).
- For a wing, decision 3 (blockMesh and snappyHexMesh) and the sentence in Consequences that names Gmsh as the route of
  record no longer hold.
- The unstructured routes failed the gate at the sharp trailing edge and at the tip edges. They are not revived for a wing.
  FR-083 stays inside the structured route.
- The CLI default and the gate's evaluator version are defined in the code lines below. Read them there. At this
  amendment's base commit `74e20f75` the CLI default is still an unstructured route; FR-231 tracks that.

**Limits.** The gate judges one mesh. It is not a grid study. The route does not mesh every wing: at a first cell of
1.40 µm, 20 of the 32 wings in the seed-82 survey passed. A rounded tip is meshed open until FR-200 is done.
**This amendment claims no validation.**

| Claim | Citation | Confidence |
|---|---|---|
| The human directed that the structured mesh route stays and that a wing gets no unstructured route | `docs/notes/rulings.md:3341` (`the structured mesh route stays, with no unstructured route for a wing and FR-083 inside the structured route`) | Verified |
| `StructuredWingMesh` is the 3D wing's C-grid mesher (FR-057) | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:37` (`The structured mesh route for the 3D wing (FR-057)`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:44` (`C-grid`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:56` (`class StructuredWingMesh`) | Verified |
| The unstructured routes (cfMesh, Gmsh, snappyHexMesh) failed the gate at the sharp trailing edge and the tip edges | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:37` (`The unstructured routes (cfMesh, Gmsh, snappyHexMesh) failed R1-R5`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:38` (`the sharp trailing edge and the tip edges`) | Verified |
| The CLI default mesher is defined in `CfdRunVerb` | `src/CfdWorkbench.Cli/CfdRunVerb.cs:57` (`mesherName`) | Verified |
| The gate's evaluator version is defined in `MeshGateEvaluator` | `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs:53` (`CurrentEvaluatorVersion`) | Verified |
| The survey passed 20 of 32 wings at a first cell of 1.40 µm (read at `74e20f75`; not re-run here) | `docs/design/adaptive-structured-wing-spacing.md:19` (`20 / 17 / 16 / 11 of 32 passing`); `docs/design/adaptive-structured-wing-spacing.md:48` (`20 / 32`); `docs/reviews/forensic-review-rev3.md:171` (`20, 17, 16 and 11`) | Verified |
| The mesher turns `tip rounded` into `tip open` before it lofts the tip | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:358` (`FlatTipLoftSource`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:363` (`PatchTipCap`) | Verified |

### Part B — distro name

**Authority:** Ruling 339, OQ-3: "when both distros exist, the neutral name is tried first and the first that qualifies is
used; the name lives in one place in the code".

Decision 1 names one distro and `LocalCfdRunSubstrate.DefaultDistro`. That constant no longer exists in `src/` (a search for
the name finds nothing). The names now come from `RouteCatalogue`: the neutral name first, then the name of the distro that
was installed by hand on the developer laptop.

| Claim | Citation | Confidence |
|---|---|---|
| Ruling 339 sets the order of the names and one place for them | `docs/notes/rulings.md:2483` (`when both distros exist, the neutral name is tried first and the first that qualifies is used; the name lives in one place in the code`) | Verified |
| The neutral name, the legacy name and their order are defined in `RouteCatalogue` | `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:30` (`WslDistroName`); `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:33` (`LegacyArm64WslDistroName`); `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:36` (`WslDistroCandidates`) | Verified |
| `LocalCfdRunSubstrate` takes its default from `RouteCatalogue` | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:134` (`RouteCatalogue.WslDistroName`) | Verified |
