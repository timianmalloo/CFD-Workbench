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
  OpenFOAM ESI v2512 (signed arm64/x64 .deb from dl.openfoam.com) stays the default in a dedicated WSL2 distro. RouteCatalogue names it. Launch uses wsl.exe, argv only and an app-owned HOME controlDict (Disallowing).
  Measurement decides between native CPU GAMG and NVIDIA pressure solves through petsc4Foam (PETSc 3.26 + CUDA). Ruling 310 D1 retires macOS and supersedes ADR-0012. Amendment 1 selects the structured C-grid for 3D wings.
  Amendment 2, accepted by Ruling 461, adds guarded SU2 wing runs. The app ships no SU2. Ruling 468 records the decision to publish our own builds with LGPL 2.1 or later text and source. Proposed Amendment 3 replaces eight MPI ranks with one process and eight OpenMP threads.
  Only setup may fetch a pinned build, after acceptance and with the person's consent. Both SU2 refusals stay through slice 4. Only its fixed smoke test may start SU2 then. Each architecture needs reviewed nonzero pins, a vulnerability check of locked dependencies and live smoke and undo receipts.
  Slice 5 requires protected inputs, a trusted record in app data, passing tests and Security review of code and live receipts. Slice 6 offers SU2 only where slice 5 passed. Both solvers can reach mounted Windows files without Linux root.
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

**Authority:** the human's direction, relayed by the Coordinator and recorded in Ruling 378 Part A: "the structured mesh route stays, with no unstructured route
for a wing and FR-083 inside the structured route".

- The route of record for a 3D wing is the structured C-grid of `StructuredWingMesh` (FR-057).
- For a wing, decision 3 (blockMesh and snappyHexMesh) and the sentence in Consequences that names Gmsh as the route of
  record no longer hold.
- On the recorded attempts the unstructured routes failed the gate, at the sharp trailing edge and at the tip edges. They
  are not revived for a wing.
  FR-083 stays inside the structured route.
- The CLI default and the gate's evaluator version are defined in the code lines below. Read them there. At this
  amendment's base commit `74e20f75` the CLI default is still an unstructured route; FR-231 tracks that.

**Limits of the route.**

- **What a case is.** Half a wing with a mirror plane, no water surface, fully turbulent, one mesh per case and no
  independent reference (`RunCopy.WingCaseLabel`). The Context above asks for a comparison with an independent reference;
  a 3D wing case has none. That text is accepted decision text and is left as it is. The gate judges one mesh. It is not a
  grid study. The wall treatment is chosen by `StructuredWingMesh.RequiresSpaldingWallLaw`, and the y+ limit follows it
  in `MeshGateEvaluator.YPlusP95LimitFor`.
- **Which wings mesh.** Sizes here are first-cell centres; the cell is twice as thick. In the seed-82 survey 20, 17 and 16
  of 32 wings passed the mesh limits at 1.40, 1.25 and 1.15 µm. The survey was mesh-only, on flat-tip wings, with no solve
  and so no y+. The measuring build is `0689d6e2`; no later run at these heights is recorded. The mesher refuses a tip that is
  neither open nor rounded, and a tip chord under 1 mm. The solved cases are in the proof folders, first
  `docs/proof/fr077-speed-range` (two wings).
- **What the gate does not judge.** The wake cut runs chordwise at every angle of attack; no measurement of its effect is
  recorded. The far field is sized by the root chord and is the same at every station. The tip spacing is set by the aspect
  and y+ limits, not by the tip vortex. The far-field size and the tip spacing were each changed once, on an earlier mesh revision (2; commit `df21d9f1`), on one wing at one
  operating point (FR-063, FR-064). That is a sensitivity, not an uncertainty, and it does not show a resolved tip vortex.
- **The tip.** The mesher caps the tip flat at the half span. The gate's reference surface is flattened the same way, so
  the gate cannot see the difference from a rounded tip, and the move is not reported (FR-200).

**This amendment claims no validation.**

| Claim | Citation | Confidence |
|---|---|---|
| Ruling 378 Part A records, as the human's direction relayed by the Coordinator, that the structured mesh route stays and that a wing gets no unstructured route; the ruling calls the relayed list Inferred | `docs/notes/rulings.md:3341` (`PART A, RECORDED, NOT RULED`); `docs/notes/rulings.md:3341` (`Inferred as to the list`); `docs/notes/rulings.md:3341` (`the structured mesh route stays, with no unstructured route for a wing and FR-083 inside the structured route`) | Verified |
| `StructuredWingMesh` is the 3D wing's C-grid mesher (FR-057) | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:37` (`The structured mesh route for the 3D wing (FR-057)`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:44` (`C-grid`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:56` (`class StructuredWingMesh`) | Verified |
| On the recorded attempts, cfMesh and Gmsh (three configurations each) failed the gate R1-R5 at the sharp trailing edge and the tip edges | `docs/reviews/forensic-review-rev2.md:93` (`Every 3D meshing route tried so far fails the unchanged gate`); `docs/reviews/forensic-review-rev2.md:94` (`trailing edge and the tip edges.`); `docs/reviews/forensic-review-rev2.md:98` (`cfMesh (e), 3 configurations`); `docs/reviews/forensic-review-rev2.md:99` (`Gmsh config 1`); `docs/reviews/forensic-review-rev2.md:100` (`Gmsh config 2`); `docs/reviews/forensic-review-rev2.md:101` (`Gmsh config 3`) | Verified |
| On the recorded attempts, snappyHexMesh failed the earlier layer rules: no layer coverage in the pipeline run, and 0 % full layers at the trailing edge and the tip in SPIKE-03 | `docs/proof/w6a-valid-case/HANDOFF.md:159` (`failed the mesh gate, as predicted`); `docs/proof/w6a-valid-case/HANDOFF.md:161` (`layer coverage 20+ = 0 and 10+ = 0`); `docs/proof/spike-03/verdict.md:121` (`TE 3 %: **0 %** · tip: **0 %**`) | Verified |
| The CLI default mesher is defined in `CfdRunVerb` | `src/CfdWorkbench.Cli/CfdRunVerb.cs:132` (`mesherName ??= backendName == "su2" ? "gmsh" : "structured"`) | Verified |
| The gate's evaluator version is defined in `MeshGateEvaluator` | `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs:54` (`CurrentEvaluatorVersion`) | Verified |
| The seed-82 survey was mesh-only, on flat-tip wings, on build `0689d6e2`: 20, 17 and 16 of 32 wings passed every mesh limit at 1.40, 1.25 and 1.15 µm | `docs/proof/fr082-warm-water/design-thinner-cell.md:184` (`Mesh survey (Ruling 349 b): mesh only, in-process`); `docs/proof/fr082-warm-water/design-thinner-cell.md:187` (`32 random flat-tip wings from seed 82`); `docs/proof/fr082-warm-water/design-thinner-cell.md:517` (`on the build of 0689d6e2`); `docs/proof/fr082-warm-water/design-thinner-cell.md:521` (`20 of 32`); `docs/proof/fr082-warm-water/design-thinner-cell.md:522` (`17 of 32`); `docs/proof/fr082-warm-water/design-thinner-cell.md:523` (`16 of 32`) | Verified |
| The sizes are first-cell centres; the first cell is twice as thick | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:345` (`The first-cell centre`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:1638` (`double h1 = 2.0 * firstLayerHeightMeters`) | Verified |
| The mesher closes the loft with a flat cap at the half span; `FlatTipLoftSource` flattens a rounded tip in the gate's reference surface, not in the mesher | `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:84` (`which closes the wing loft at`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:85` (`with a flat hex cap`); `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:94` (`StructuredWingMesh.FlatTipLoftSource`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:440` (`Placement.PlacedSections`) | Verified |
| The product's label of a 3D wing case names the half wing, the missing water surface, the fully turbulent flow, the one mesh and the missing reference | `src/CfdWorkbench.Desktop/Run/RunCopy.cs:84` (`WingCaseLabel`); `src/CfdWorkbench.Desktop/Run/RunCopy.cs:85` (`no water surface, no cavitation, fully turbulent, one mesh`); `src/CfdWorkbench.Desktop/Run/RunCopy.cs:85` (`No independent reference.`) | Verified |
| The wall treatment and its y+ limit are defined in code | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:89` (`RequiresSpaldingWallLaw`); `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs:75` (`YPlusP95LimitFor`) | Verified |
| The wake cut leaves the trailing edge at constant height and does not follow the angle of attack; the angle turns the inflow and selects the first cell and the wall treatment | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:675` (`iz[i] = zTe`); `src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs:147` (`new Vector3D(Op.Speed * Math.Cos(rad), 0.0, Op.Speed * Math.Sin(rad))`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:110` (`FirstLayerHeightFor(double speed, double nu, double alphaDeg)`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:89` (`RequiresSpaldingWallLaw(double speed, double nu, double alphaDeg)`) | Verified |
| The far field is one shape for every plane, with a radius from the root chord | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:460` (`The far field (x-z), the same in every plane`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:465` (`domain.UpstreamChords * rootChord`) | Verified |
| The station spacing follows the aspect limit, and the tip edge meets the y+ gate without being resolved | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:437` (`checkMesh's aspect ratio of a wall cell`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:218` (`This meets the gate; it does not resolve the edge`) | Verified |
| The far-field size and the tip spacing were each varied in one run at one operating point, and the proof calls this no uncertainty and no resolved tip vortex | `docs/proof/fr057-structured-wing/README.md:66` (`far field 24 chords, 20 outer cells`); `docs/proof/fr057-structured-wing/README.md:67` (`tip station spacing 10 um (was 20)`); `docs/proof/fr057-structured-wing/README.md:176` (`The sensitivity runs refine single regions`); `docs/proof/fr057-structured-wing/README.md:182` (`that is not a resolved tip vortex`); `docs/proof/fr057-structured-wing/README.md:187` (`**One operating point.**`) | Verified |
| No measurement of the wake cut's effect is recorded (a search of the FR proof folders for the wake finds none) | — | Inferred |
| The mesher refuses a tip that is neither open nor rounded, and a tip chord under 1 mm | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:381` (`tipMode is not ("open" or "rounded")`); `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:392` (`a tip chord of at least 1 mm`) | Verified |
| The FR-077 proof solved two wings | `docs/proof/fr077-speed-range/README.md:101` (`Two wings were solved`) | Verified |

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
| `LocalCfdRunSubstrate` takes its default from `RouteCatalogue` | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:145` (`RouteCatalogue.WslDistroName`) | Verified |

## Amendment 2 — starting SU2 wing runs (accepted by Ruling 461, 2027-01-01)

**Status:** accepted by Ruling 461. This amendment replaces point 5.

**Authority:** Ruling 456 D1 records the human's words, “yes the app can start SU2 runs just as it can start openfoam runs”,
and the human's choice of OpenFOAM as the default. D2 sets the conditions.

### Replacement for point 5

**5. SU2.** OpenFOAM ESI v2512 is the default. For a 3D wing the product also lets a person choose SU2 and starts it in the same places and behind the same guards as OpenFOAM. A place missing any applicable guard does not offer SU2. An explicit SU2 request that cannot run gets a typed refusal. Never silently change solvers. Keep sections on OpenFOAM.

**Limits of the decision.**

- Use Amendment 1's structured wing mesh. Gate the undecomposed mesh before conversion. No SU2 solve on a conversion until the orthogonality, volume and rank checks all pass. The launcher hashes wing.su2 before and after the same attempt and checks both against the approved conversion. Reject mismatches. Equal snapshots cannot exclude an intervening swap or establish what the solver read. Stock SU2_CFD provides no such attestation. Label every result **mesh not proven** until the reading process proves the approved mesh hash.
- Apply live setup qualification, memory and disk checks, speed limits, squared-tip consent and reporting, stop, resume and the run record as specified in the [M3 design](../design/m3-one-mesh.md). Keep the solver and mesh identities across retries and resumes.
- Until M5 compares forces, every SU2 result says **forces compared with nothing**. No difference between solvers is called agreement. Convergence reads **not judged** until the CFD lens approves a rule under its veto.

### Security conditions for changing the launch allow-list

**PASS WITH CONDITIONS** at `f6036a2a8`. The Security lens cleared its design veto for this amendment and
[slices 2–6](../design/m3-one-mesh-slices.md). This permits writing code. It grants no permission to start SU2.

- **Slices 2–4.** Keep both SU2 refusals in the pipeline and the local substrate. During these slices the product may start SU2 only for slice 4's fixed setup smoke test.
- **Slice 4.** Before qualifying each architecture, review its nonzero archive and executable pins, check the locked dependencies for known vulnerabilities, provide the licence text and corresponding source, and collect live smoke and undo receipts from that architecture.
- **Slice 5.** Before lifting either refusal, require Owner acceptance and store the trusted record in app data, never in the project file. First write a failing test for each input. The SU2 user must be unable to write or replace `wing.cfg`, `wing.su2` or the input restart. Every red test in the slice 5 table must pass. Security must review the code and the live receipts from each architecture.
- **Slice 6.** Offer SU2 only on architectures that passed slice 5.

Extend point 2 only for the fixed SU2 smoke test and the guarded wing solve. Keep the OpenFOAM wrapper,
dictionary and banner checks for OpenFOAM stages.

- Qualify separate Linux MPI builds of SU2 8.5.0 on x64 and ARM64. Pin archive and executable SHA-256 per architecture. Only root may write the installation. Require a live registration match and one eight-rank smoke solve. Undo revokes qualification without removing OpenFOAM.
- Run the typed SU2 target and its process controls as an explicit unprivileged user from first use. Forbid --allow-run-as-root. Budget account setup, staging and stop tests on both machines. Track OpenFOAM's existing default-user launch and root controls separately.
- Give each start a new private HOME outside the case. Retain the generated OpenFOAM controlDict. Never accept imported receipts as proof or launch a foreign case folder.
- Regenerate wing.cfg from the trusted local record on every start. Require matching recorded mesh and, on resume, restart hashes. Limit the absolute configuration path to 399 UTF-8 bytes and history.csv reads to 16 MiB.

### Licence and packaging

SU2 is licensed under the [LGPL 2.1 or later](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/SU2_CFD.cpp#L13-L16). The app ships no SU2 source or binaries today.

### Consequences

**Residual risk for both solvers.** Even without root privileges, Linux processes running OpenFOAM or SU2
can still reach mounted Windows files.

| Claim | Citation | Confidence |
|---|---|---|
| The human authorised starts and chose the default. The Owner set the guards and vetoes. | Ruling 456 D1 and D2 | Verified |
| Both the pipeline and the local substrate currently refuse SU2. | `src/CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs:323` (`capability.Backend != CfdBackendKind.OpenFoamEsi`), `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:195` (`request.Backend != CfdBackendKind.OpenFoamEsi`) | Verified |
| Acceptance requires final text on main and the status change together with the ruling. | Ruling 387 D1 | Verified |

## Amendment 3 — publishing SU2 and running it with OpenMP (proposed, 2027-01-02)

**Status** — proposed. Ruling 468 records the human's decision on 2 January to publish our own builds.
Acceptance follows under Ruling 387.
Security, 2 January 2027 (read at `da973f73d`): joining main PASS; making the draft and publishing BLOCKED until its list holds:
immutable releases are on; the logs, the binaries and the draft are scanned with the private words; the
[eight checks](../proof/su2-build-omp/before-publishing.md) pass; Security clears the tag and its `SHA256SUMS`.
Ruling 482 puts the private scan on the maintainer's computer first.
With our published builds SU2 runs in one process with threads, since builds with MPI are not passed on.
Setup code may be written now. The app must wait for acceptance before downloading a release.

### Changes to Amendment 2

Ruling 461 accepted Amendment 2 under the conditions of Ruling 458 D2. Keep its text and all other rules.
In SU2 8.5.0 every MPI build links ParMETIS. We lack permission to redistribute it
([licence review](../../tools/su2-release/LICENCE-REVIEW.md)). Use OpenMP in one process.

| Sentence in Amendment 2 | Proposed replacement |
|---|---|
| “No SU2 solve on a conversion until the orthogonality, volume and rank checks all pass.” | Require both orthogonality and volume checks to pass offline for the single-process build before any product solve on a conversion. |
| “Qualify separate Linux MPI builds of SU2 8.5.0 on x64 and ARM64.” | Qualify our separate Linux OpenMP builds of SU2 8.5.0 for x64 and ARM64. |
| “Require a live registration match and one eight-rank smoke solve.” | Match the live distro registration and require one smoke solve with eight observed threads. |
| “Forbid --allow-run-as-root.” | Remove the MPI option with the launcher. Never run SU2 or its controls as root. |

OpenFOAM stays the default. Its MPI launch is unchanged. Both SU2 refusals remain through slice 4.
Only the fixed setup smoke may start SU2 then. Amendment 2's Security verdict covers its original design only.

### Publication and setup

The app ships no SU2 source or binaries. Ruling 468 D1–D2 covers the builds of the proven run. That run is now
[53317068373](https://github.com/timianmalloo/CFD-Workbench/actions/runs/53317068373): the recipe leaves CGNS and
HDF5 out. Since then the recipe also leaves out SU2's Python tools, which the app never starts. The archives hold the five SU2
programs and the licence texts, and no Python file. The programs are the same; their `SU2_CFD` hashes stay pinned in
`tools/su2-release/pins-omp.json`. The archives need a new trial, whose hashes are pinned there before any draft.
Tell the person who authorised publication before each later release.

- Publish one Linux archive per processor matching the proof SHA-256. In the same release include
  the LGPL 2.1 or later text, exact corresponding source with submodules, the build script, notices
  for every linked component and a statement of our changes, even if none.
- The [draft release](../../tools/su2-release/RELEASE-omp.md) lists omissions in `SOURCE-LEFT-OUT.txt`.
  Security must check that the source is complete for these builds without METIS, ParMETIS, TecIO, CGNS (with
  HDF5), SU2's Python tools, its tests and the submodules that are not compiled. Do not distribute ParMETIS.
- Scan every release file for private names. Keep the release in draft until the scan passes and
  Security clears supply and licence under its veto. Publish, then send the link to the person in the same hour.
- Only setup may download the matching archive, only with the installing person's explicit consent.
  Check its full SHA-256 against the reviewed catalogue before extraction. Reject links and escaping paths.
  Check the separate executable pin before promotion. Only root may write `/opt/cfdw/su2-8.5.0` or its ancestors.
  Undo revokes qualification and removes only owned additions after exit. Keep OpenFOAM and the distro.

### One process per attempt

For smoke, solve, retry and resume, use separate arguments as `cfdw-su2` in the qualified distro.
Run `/opt/cfdw/su2-8.5.0/bin/SU2_CFD -t 8 <absolute-config>` directly. No shell, `mpirun` or child processes.
Start with an empty environment. The app sets a fresh private HOME outside the case and the fixed PATH,
user, locale and library settings in [slice 5](../design/m3-one-mesh-slices.md#L84). It sets only these OpenMP variables.
`OMP_NUM_THREADS=8`, `OMP_THREAD_LIMIT=8`, `OMP_DYNAMIC=FALSE` and `OMP_MAX_ACTIVE_LEVELS=1`.
Refuse fewer than eight available CPUs. Never accept thread settings from the case or caller.

At every start match the live distro registration, architecture and both catalogue pins to the trusted
installation record. Rehash the executable and check its pin. Check root ownership and write permissions
throughout the install path, the solver's nonzero UID and the fixed thread settings.
Require a current smoke receipt for that identity before a wing start. Drop MPI from the identity.
Recheck Amendment 2's input and resource guards. Stop and reap the one process and check for orphans.

For the fixed [NACA0012 smoke](../proof/su2-build-omp/smoke.py), observe a peak of exactly eight threads
in `/proc/<solver-pid>/status` for that one process. Reject missing evidence, extra processes or a wrong count.
`Cores` reports MPI size and reads 1. Require exit zero, one success, one finite history covering rows 0–20
and lift at iteration 20 within 0.01 of both 0.307738 (SU2) and 0.299701 (our MPI build).

### Evidence and consequences

**Verified in both job logs of run 53317068373** ([proof page](../proof/su2-build-omp/README.md)). Both
processors passed. No MPI, METIS, ParMETIS, TecIO, CGNS or HDF5 appeared in the five programs. Two builds per
processor, and a build from the source archive with the network cut, produced byte-identical archives (still with the Python tools): x86_64
`f2d23bbae613e14400313a75c2eed2f9eed2b59aef81ba144d39bdcaec2170b5`, aarch64
`d4e223e058b2adac7d737c89bc73b6b66a0750185bb541437c8421683eb97fda`.
At 1, 2, 4 and 8 threads both machines gave lift 0.3065, 0.3068, 0.3074 and 0.3072 respectively.
The smoke case stops at 20 steps, far from converged. These trials do not establish convergence; condition 1 below does, for this case.
Without TecIO the build loses binary Tecplot output.

### Numerics lens: pass with conditions

Enough for building and smoke tests, not for SU2's forces.

1. Converge the smoke case with 1 and with 8 threads, and with the proven MPI build on eight ranks. The lifts must
   be equal within 1e-5 (the lens's limit); else it is a fault. **Shown by run [53340633159](https://github.com/timianmalloo/CFD-Workbench/actions/runs/53340633159):** the same within 1e-5, lift
   0.335769160965 for 1, 2, 4 and 8 threads and eight ranks on both processors. Multigrid was off, as in the product's
   SU2 cases; with it the case stalls at residual -4.95, so nothing is shown for a settled flow with multigrid ([proof page](../proof/su2-build-omp/README.md)).

   **Numerics lens, 2 January 2027:** condition 1 is met, also with multigrid off. The 2.5 % was an unsettled run and no fault of the build. Yes to the amendment for building and publishing only.

   > With multigrid, one thread: not settled, residual stalled at -4.95. Lift was flat from step 300 to 4000, then 1.4e-4 higher at step 4999. Cause and step unknown.
   > This is 14 times our 1e-5 limit. Multigrid stays off in product cases until explained.
   > A flat lift alone never counts as settled; the residual must pass too.

   No new pins: the recipe, the release set and the binaries did not change.
2. Before any solve of the product, SU2 itself must print the mesh volume 38.186 (today it is our own sum outside
   SU2), and the `-nan` must be traced there. A row for the M3 code.
3. Two checks are enough, orthogonality and volume: one process has no copies at rank borders.
4. Until an example wing is solved with both programs on the same mesh and point, 1 against 8 threads on it, and
   grids in each, results of SU2 carry "forces compared with nothing".

**Changes to [M3](../design/m3-one-mesh.md) and M5**

- **Slice 2** drops rank comparisons and the question of double-counting halo cells between partitions.
  Explain the nonfinite angle and reconcile single-process volume with the independent mesh sums.
- **Slice 4** qualifies the published archives with the threaded smoke and live undo on each architecture.
- **Slice 5** protects inputs, tests environment injection and stop, and records requested and observed threads.
  Security reviews code and live receipts. Owner acceptance is still required before lifting either refusal.
- **Slice 6** offers the fixed run only where slice 5 passed and qualification still matches.
- **M5** measures wall time and peak memory on both processors at eight threads before comparing forces.
  Real-wing speed and peak memory for one process on 6.7 million cells are unknown.
  Set a time budget before the trial. Reopen MPI if the wing exceeds it or cannot fit in memory.
  Any return to MPI requires permission to redistribute the build and a fresh launch review.
