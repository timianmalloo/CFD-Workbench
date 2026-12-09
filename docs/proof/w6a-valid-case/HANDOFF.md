---
id: proof-w6a-valid-case
title: "W6a track C handoff: OpenFOAM in WSL2 on NVIDIA, substrate honesty, valid case (in progress)"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6a groundwork (Ruling 309 D2, Ruling 310 D1 and D6)
tags: [w6a, openfoam, wsl2, snappyhexmesh, mesh-gate, handoff]
links:
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: implements }
  - { to: proof-wsl-area5-build, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-08"
summary: >-
  Handoff for track C and C2 (session track-c-openfoam). C2 built the branch, made Core, Analysis and Cli green with the
  live WSL checks, and ran the valid case once through the pipeline (run c0e1bcb6): it failed the mesh gate as predicted
  (snappyHexMesh, mean 1.01 of 20 layers). The CFD lens recommends the Gmsh route with gate rules R1-R5; decision
  request req-01M9CDRATACFW5RXE9S364ZAEM waits on the owner.
---

# W6a track C handoff

## Track C2 state (2026-12-09, session track-c-openfoam, resumed)

**Built and green.** main 6c3799f7 merged (119cb158, no conflict). Core, Analysis, Cli and Desktop build in Release.
Harnesses at 8faa09b4 with `CFDW_LIVE_WSL_SMOKE=1`: Core 1103 PASS / 3 SKIP / 0 FAIL; Analysis 388 / 1 / 0; Cli 50 / 1 / 0.
Live lines on the laptop at 8faa09b4 (and first at 8660be69):
`PASS CfdSubstrate_Live_OrphanScanAndTreeKillEscalation`, `PASS CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver`.
Red-then-green fixes: the route manifest re-pin and C-path allowlist removal (8660be69), two Analysis oracles (92dc2885),
the cause count (8faa09b4). `python tools/check-windows-only.py`: 0 unlisted, no C-path allowlist line.

**The valid case ran once through the pipeline and failed the mesh gate, as predicted.** Run id
`c0e1bcb6-0dad-4ba6-96d9-a86334012cc0`: `Failed / MESH-GATE-FAIL`, `convergedLabel null`. It is not a run of record.
- Gate: FailedCheckMeshCount 3; min determinant 0.00028382873; layer coverage 20+ = 0 and 10+ = 0; mean 1.01 of 20
  layers on 26,306 wing faces; 179,610 cells; non-ortho 55.80; skewness 2.66.
- snappy's own `minDeterminant 0.001` removed the layers (lens, log.snappyHexMesh:1272-1274).
- The staged `wing.stl` is byte-identical to `export example --format stl --scope half --tolerance print`.
- Wing patch area 0.10960 m² vs half wetted 0.11103 m² (-1.28 %): the mesh cuts the sharp TE 1.23 mm short.
- Peak RSS in the distro 814,016 KiB; the independent VmHWM sampler read 814,016 KiB.
- The record stays in `.tmp-cfd/valid-case-20261209T031953Z/` (git-ignored; host banner).

**Lens (cfd-numerical-verification-expert, PASS-WITH-CONDITIONS, advisory):** recommends (b) Gmsh prisms on a tet
core plus gate rules R1-R5 (R3 keeps layer coverage gated and adds measured per-region coverage). It ranks (e) cfMesh
second (installed in the distro, Verified; gmsh is not on the distro's PATH), then (a), (c), (d), (f). Corrections to
the fixture description: the tip is a flat cap, not revolved; the root section is 14.4 mm thick.

**Decision request raised:** `req-01M9CDRATACFW5RXE9S364ZAEM` to `claude-nextwaves-owner`. C2 stops until it is
ruled. Next after the ruling: the route through the pipeline (exit item 4), the GPU arms (5), README (6), tests (7).

**State at handoff (2026-12-09).** The branch is `feat/w6a-openfoam-backend` in
`D:\Projects\CFD-Workbench-feat-w6a-openfoam-backend`. The handoff commit holds everything below.

> **Warning.** The commit is **unbuilt work in progress**. The quiet window forbade any build after the code was written.
> The first action of the next agent is to build and fix compile errors. The contract is the C row of
> `docs/coordination/next-waves-windows-guided-openfoam.md`. The pre-ruled "C's fallback" sits under that table.
> Read `### Ruling 310` (D6) as well.

## Exit items: done, left, next

### 1. FR-011: ADR-0014 (written; not yet committed before this handoff)

**Done:**
- `docs/adr/0014-openfoam-wsl2-windows-nvidia.md` has status `accepted`, citing Ruling 309 D2 and Ruling 310 D6.
- It covers SU2 as unsupported, the licence and packaging, the security notes and rollback.
- `docs/adr/0012-*` now has `status: superseded`, a `superseded-by` link and a banner.

**Left:** the ADR says the GPU arm is not wired in W6a. Keep it true to the code. If the GPU arm is wired, add its
`LIBS_ALLOWED petscFoam` security note.

### 2. FR-010 and the pipeline's missing parts (G1, G4)

**Red on main 9f2dfbbe.** The new checks are in
`tests/CfdWorkbench.Analysis.Tests/CfdSubstrateHonestyTests.cs`, registered from `CfdRunPipelineTests.Run()`. They ran
with `CFDW_LIVE_WSL_SMOKE=1 CFD_TEST_ONLY=CfdSubstrate` against main's source, with the source stashed:

```
FAIL CfdSubstrate_Pipeline_StagesWingStlFromProductTessellation ... constant/triSurface/wing.stl staged by the pipeline expected True; actual False
FAIL CfdSubstrate_MeshStep_RunsSnappyAndParsesCheckMeshMetrics ... mesh step apps in order expected blockMesh,snappyHexMesh,checkMesh; actual blockMesh
FAIL CfdSubstrate_PeakRss_ReadInsideDistro_NotRecordedWhenAbsent ... GNU time runs inside the distro expected True; actual False
FAIL CfdSubstrate_RefusesNonOpenFoamBackend_TypedCode ... expected CFD-BACKEND-UNSUPPORTED; actual
FAIL CfdSubstrate_DefaultDistro_IsQualifiedArm64 ... default distro expected cfdw-openfoam2512-arm64; actual cfdw-openfoam2512
FAIL CfdSubstrate_Live_OrphanScanAndTreeKillEscalation ... ScanOrphansAsync finds the planted orphan expected True; actual False
PASS CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver
```

**Honest note on the last line.** The cancel observer check passed on main. Killing `wsl.exe` (the
`SystemProcessRunner` tree kill) also took down the Linux solver. On main the mesh was blockMesh only, so simpleFoam
may also have been about to fail. That check is therefore **not** a red-first proof. The red-first proofs for cancel
are the orphan-scan and tree-kill checks.

**Written, not built:**
- `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs`, rewritten:
  - a binary-staging overload, with a default interface method so the Desktop test substrate still compiles;
  - the `CFD-BACKEND-UNSUPPORTED` refusal;
  - a mesh step of `blockMesh` → `snappyHexMesh -overwrite` → `checkMesh -allGeometry -allTopology`, which parses the
    checkMesh log, `0/nSurfaceLayers` and the polyMesh wing-patch area;
  - `/usr/bin/time -v` peak RSS, as `long?`;
  - cancel as `pkill -TERM -f -- <runKey>`, a bounded wait, then `pkill -KILL` (escalated is true only then);
  - the scan as `ps -eo pid,args`, with `ScanFailed` meaning never Clean;
  - `DefaultDistro`.
- `src/CfdWorkbench.Core/CfdRun/OpenFoamMeshLog.cs` (new): pure parsers for checkMesh, the layer field, GNU-time RSS
  and the patch area.
- `CfdCasePipelineService`:
  - stages `constant/triSurface/wing.stl` from `BuildWingStl(session)`, which is `StlExport.Build(... Half, PrintMm)`
    and the same builder Export uses;
  - refuses a non-OpenFOAM backend as `Unsupported`;
  - exposes `CfdPipelineOutcome.MeshStep`.
- `CfdRunResources.PeakRssBytes` is now `long?`, and the guard accepts null.
- `OpenFoamApp.SnappyHexMesh`, `SolverLauncherPolicy.BuildArgv(..., measurePeakRss)`, and
  `RouteCatalogue.DefaultWslDistroName = "cfdw-openfoam2512-arm64"`.
- Emitter changes:
  - the snappy geometry entry gets `scale 0.001`, because the STL is in mm;
  - `locationInMesh` is upstream of the refinement box (it used to sit on a box corner);
  - the box level is `lvl-3`;
  - `featureAngle 130`, `nRelaxedIter 20`, a `relaxed { maxNonOrtho 75; }` block, and `writeFlags (layerFields)`.
- Fixture: `tests/CfdWorkbench.Analysis.Tests/Fixtures/cfd/checkMesh-wing-snappy-v2512.log`, a real v2512 log with the
  banner and hostname stripped.

**Next:**
1. Build the Core, Analysis, Cli and Desktop projects in Release and fix the compile errors. Likely spots: the
   `CfdRunVerb` usage const (it concatenates `LocalCfdRunSubstrate.DefaultDistro`), `with` on records, and
   `Path.Combine([..])`.
2. Run the Core, Analysis and Cli harnesses with `CFDW_LIVE_WSL_SMOKE=1`. Quote the PASS lines with the SHA.
3. The live check `CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver` now meshes with snappy, so allow
   minutes for it.
4. Check `CfdRunModelTests` and any emitter-text or hash goldens. The emitter text changed, so goldens may move. That is
   expected and must be named.

### 3. macOS removal (written, not built)

**Removed:**
- `SetupOs.MacOs`;
- `MacSetupAdapters.cs` (deleted), `MacHostSurveyProbe`, the mac parsers, the mac route and the `mac.*` causes;
- the StepSelector mac branches, the zsh argv and the ParaView macOS lookup;
- the CLI pins' `macos-app`.

**Tests retargeted** (red on main: `SolverSetup_RouteCatalogue_PinsAndManifestHashVerify ... Expected 2; actual 3`):
- existing-install DR-SEC-1 now runs on the WinSu2 route;
- Ready now runs on the WinWsl route;
- the M8 install identity check now runs on the SU2 pin.

**Not mine:** `Cli/AssistantVerb.cs:376`, the Persistence `IsMacOS` uses, and the Desktop files belong to track A.

### 4. Valid case (not run through the pipeline)

**The CFD lens band, written before any run.** This is the `cfd-numerical-verification-expert` verdict, quoted.

Reference: VLM-strip from `analyse example --op '{"speed":7.0,"alphaDeg":3.0,"water":{"temperatureC":15,"salinityGPerKg":35.16504}}'`.
- CL_ref = 0.19155 (Trefftz).
- CD_ref = CDi 0.00155 + 2·Cf_ITTC57·(1+2t/c+60(t/c)^4) = **0.0142**, fully turbulent.

Bands, both **Flagged** as engineering bands:
- CL_RANS ∈ **[0.172, 0.211]**;
- CD_RANS ∈ **[0.0114, 0.0171]**;
- CD must also be above 0.0097.

Acceptance line: "A CL or CD outside its band is a finding, not a valid case. The bands are fixed before the run and
are never widened after it."

Labels: only "Converged … grid uncertainty not quantified (single mesh)" and "Compared with the VLM-strip reference".
**Not** "verified" or "validated".

The lens's set-up Blockers, and what was done about each:
- y+: the first cell centre must be ≤ 2.5e-6 m. `ValidCaseMesh` in `CfdRunVerb` now uses 2.5e-6.
- Surface resolution: about 100 cells per chord. Now level 6-7, which is 1.6-3.1 mm.
- STL units: now `scale 0.001`.

Its Majors:
- The wall-function fallback is infeasible under the product's own `CheckWallFunctionFeasibility`: h15 is 14 mm
  against δ of 3 mm.
- There are two definitions of "converged". The label must quote both the plan's and the harvester's.
- The root cap on the symmetry plane: the wing-patch-area oracle decides.

**Hand measurements** (scratch, `.tmp-cfd/hand2|hand3`, not the pipeline, so they do not count as a run). The fixture
is the CLI `example`: 120 × 450 × 15.9 mm half wing, 9,296 triangles, sharp trailing edge.

| run | surface level | first layer | cells | layers achieved (target 20) | checkMesh |
|---|---|---|---|---|---|
| hand2 (emitter defaults + scale + locationInMesh) | 5-6 | 5e-6 m | 83,294 | mean 0.286; 70,915 illegal faces at layer iteration 0 | Failed 4; min determinant 4.9e-6, 53 cells < 0.001 |
| hand3 (+ featureAngle 130, relaxed, minDeterminant 1e-5) | 6-7 | 5e-6 m | 268,642 | mean 4.12; 73 % of faces extruded | Failed 3; non-ortho 55.95; skew 2.52; min determinant 4.98e-6, **22,914 cells < 0.001** |

**Reading (Inferred, consistent with SPIKE-03 `verdict-round3.md`).** Thin wall-resolved prisms fail the 0.001
determinant by construction. Twenty layers on 95 % of faces with snappyHexMesh is far from what was achieved.

**Next:**
1. Run `bash docs/proof/w6a-valid-case/run-valid-case.sh` after the build. It runs `cfd-workbench cfd-run run example
   --out … --runs … --json` plus an independent VmHWM sampler.
2. Expect `Failed / MESH-GATE-FAIL` with the gate values in the run record. Quote the run id and the failures.
3. Never label a failed mesh as a run.

### 5. GPU (blocked on item 4)

G10 needs both arms at equal Cl and Cd on the valid case. The GPU arm (petsc4Foam, `solver petsc`, `mat_type
aijcusparse`, `libs (petscFoam)`) is **not wired**. The distro facts needed to wire it:
- `LD_LIBRARY_PATH` must include `/opt/cfdw-f1/petsc-3.26.0/arch-linux-cuda132-opt/lib`,
  `/usr/local/cuda-13.2/lib64` and `/opt/cfdw-f1/openfoam-module/lib`;
- `PETSC_OPTIONS=-use_gpu_aware_mpi 0`;
- the A5-RESUME trial used `cg` + `jacobi`.

### 6. Receipts

`docs/proof/w6a-valid-case/run-valid-case.sh` is written and has not been run. This HANDOFF stands in for the README
until the run exists. Then write `README.md`: run id, the quoted record, gate values, and the BLAKE3 of the staged STL
against `cfd-workbench export example --format stl --scope half --tolerance print`.

### 7. Tests and SKIP counts

Not run after the change.
- New SKIP lines, printed only when `CFDW_LIVE_WSL_SMOKE` is unset:
  - `SKIP CfdSubstrate_Live_OrphanScanAndTreeKillEscalation`;
  - `SKIP CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver`.
- On non-Windows only: `SKIP SolverSetup_LiveWindowsSurvey windows-only`.
- Compare the SKIP counts with main's.
- Desktop must build, and `SolverSetupViewTests` must pass when targeted, but only in a granted window.

## Decision to raise (draft; not yet raised)

Raise it with `AGENT_SESSION=track-c-openfoam python docs/ai-forward-pack/scripts/coord-decide.py request --to
claude-nextwaves-owner ...`, but only after the pipeline run confirms the gate failure with a run id.

**Question:** the snappyHexMesh route cannot meet `MeshGateEvaluator`'s layer rules on the AR 8 wing. The rules are
20 layers on ≥ 95 % of faces, 10 on 100 %, and a layer determinant ≥ 0.001; SPIKE-03 says the determinant fails prisms
by construction. The pre-ruled wall-function fallback fails the product's own feasibility check. Which route applies?

**Options:**
- (a) Amend the gate per DR-F3-1 A: drop the determinant from the validity set (SPIKE-03 recommends this) and report
  layer coverage as measured.
- (b) Use the Gmsh boundary-layer route measured in SPIKE-03.
- (c) A structured or C-grid route.
- (d) Rescope the valid case to a 2D section, with the TMR NACA 0012 qualified in A5-RESUME.

**Evidence:** the hand3 numbers above, plus the pipeline run record.

## Findings

- **STL source.** The product's own `StlExport.Build(source, name, revision, StlScope.Half, StlExport.PrintMm)`. The
  name is `InspectAccepted().Authored.Name ?? "foil"` and the revision is `RevisionOf(AcceptedId).Ordinal`, exactly as
  `ExportVerb.Snapshot` does it. The file is a binary STL in **millimetres** with a root cap at y = 0, so snappy needs
  `scale 0.001`. The CLI `cfd-run emit` bounds (0..c, 0..b/2, ±5 % c) were guesses; `cfd-run run` reads them from
  `StlExport.Check`.
- **checkMesh v2512 has no per-patch area.** Measure the area from the polyMesh. `-allGeometry` prints
  `Cell determinant (wellposedness) : minimum:`. `-writeChecks json` writes `checkMesh.json` at the case root. The
  verdict line is `Failed N mesh checks.` or `Mesh OK.`. Per-face layer counts need `writeFlags (layerFields)`, which
  writes `0/nSurfaceLayers`. The patch-topology table carries the wing bounding box.
- **The stray `log.blockMesh` in the primary was this track's own probe script.** Its `cd` into a missing tutorial
  directory failed, so `blockMesh` ran in the WSL working directory inherited from the shell's default cwd, which was the
  primary. It was not the product substrate. The new mesh check asserts that every child runs with the run directory as
  its working directory and an absolute `-case`. Practice since then: `set -euo pipefail`, an explicit `cd`, and
  `wsl.exe --cd <worktree path>`.

## Commands that worked against the distro

- Git bash: `export WSL_UTF8=1 MSYS_NO_PATHCONV=1`, then
  `wsl.exe -d cfdw-openfoam2512-arm64 -u root --cd <wsl path in worktree> -- /bin/bash <script file>`.
- The bashrc must be sourced under `set +eu` (it fails with `WM_PROJECT_DIR: unbound variable`):
  `set +eu; source /usr/lib/openfoam/openfoam2512/etc/bashrc; set -eu`.
- `/usr/bin/time -v <app>` gives `Maximum resident set size (kbytes)`. snappy at 268k cells took 1:15.87 wall and
  334,792 KiB (hand2).
- The distro has 20 cores, 31 GB RAM, the default user root, and systemd on. The OpenFOAM tutorials are **not**
  installed.

## What NOT to retry

- `cp -r $FOAM_TUTORIALS/...`: there are no tutorials.
- An inline `bash -c` or a heredoc: the hook refuses heredocs. Use a file, then a run.
- Re-running `hand1.sh` on an already-edited case: its sed inserts duplicate `scale` lines. Re-emit instead.
- `featureAngle 60` and the original dict: the layers collapse.
- Wall functions as a way through the gate: infeasible, per the lens finding above.
- Any WSL call without `--cd` into the worktree.
- Leaving solver logs under the worktree's `.tmp-cfd/`: it is untracked but **not** git-ignored, so check-docs
  PROOF-PII fails on the hostname banner in the logs. The hand cases (70 MB) were moved to this session's scratchpad
  at handoff. `.gitignore` is not a track C path, so the next agent should raise a seam request to ignore `.tmp-cfd/`,
  or keep runs outside the worktree. Both the live tests and `run-valid-case.sh` write under `.tmp-cfd/`.
- At handoff, check-docs READER-SHARE caught two plain `File.Read*` calls in the new code. They now use
  `FileShare.Read | FileShare.Delete` (Analysis) and `UserFile.ReadAllBytesAsync` (Cli). Both are unbuilt.
