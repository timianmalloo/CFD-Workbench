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
  Handoff for track C and C2 (session track-c-openfoam). Ruling 315's gate rules R1-R5 are in MeshGateEvaluator, red
  first, with the CFD lens's review findings F1, F2 and F4 fixed. Route (e) cfMesh ran three configurations through the
  pipeline; none passes the amended gate (inverted cells, then a stopped mesher, then missing trailing-edge layers).
  Route (b) Gmsh then ran three configurations through the pipeline (track C4); all three fail the unchanged gate
  (negative volumes, non-orthogonality 85-135 deg, skewness 22 at the sharp edges). Ruling 317 sends W6 to the
  2D-section valid case (d). Tracks C5/C6: run f2ced503 passes R1-R5 and sits inside the lens band; lens F1-F4 are
  fixed red first; the GPU arm ran and CPU GAMG stays the default (median 87.8 s against 273.6 s).
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# W6a track C handoff

## Tracks C5/C6: the 2D section valid case, lens F1-F4, the GPU arm (2026-12-09, session track-c4-valid-case)

**Result first.** C5 ran the Ruling 317 2D section case (root station, Re_c 706,357) through the product pipeline. Run
`f2ced503` passed R1-R5 (75,078 cells, non-orthogonality 53.5 deg, skewness 1.57). SIMPLE converged at iteration 1614 of
6000. Cl 0.32091 (-0.06 % against XFOIL 6.99) and Cd 0.012319 (+1.31 %) are inside the lens band. The CFD lens gave
PASS-WITH-CONDITIONS. The allowed label is "2D section case - root station ... Not the wing". The receipts are
[README.md](README.md) (5e6a6500). C6 closed the lens conditions and ran the GPU arm.

| Lens item | What changed | Red | Green |
|---|---|---|---|
| F1 | The receipts quote Re_c 706,357 (XFOIL ran at 706,886) | n/a (docs) | 4a71e3f6 |
| F2 (Major) | A solve that stops at its iteration limit is residual-not-met and never gets "Converged". The harvester compares the last time, not the force row count, with the limit | d20fb27d | 37f243e1 |
| F3 | The record writes the checkMesh cell count; CPU seconds are null ("not recorded"), never 0 | 6046549f | bfedfc13 |
| F4 | The surface evidence reads every v2512 raw file at the latest time (`p_wing.raw` and `wallShearStress_wing.raw`) | 0d9fa46e | 0919a206 |

- **GPU arm (exit item 5): ran; CPU GAMG stays the default.** Three runs each, 300 iterations, one rank. Median wall time:
  CPU GAMG 87.8 s, GPU petsc4Foam (cg + jacobi, `aijcusparse`) 273.6 s. PETSc `-log_view` gives GPU %F 100 for `MatMult`.
  82 of 300 GPU pressure solves stopped at PETSc's 1000-iteration cap. C5's abort was the `caching` block: the module reads
  `caching { matrix always; }` (the form in its tutorials), not a sub-dictionary. Detail in [README.md](README.md#gpu-arms).
- **Open.** Lens M2 (the y+ p95 is the max when `yPlus.dat` has no p95 column). The GPU arm with PETSc GAMG on the device
  is untried. Run f2ced503's sealed record keeps the old zero resources and single surface record; the fixes apply to
  new runs.

## Track C4/C5: the Gmsh reruns, gate records (2026-12-09, session track-c4-valid-case, branch feat/w6c-valid-case)

**Result first.** All three Gmsh configurations ran through the product pipeline (`cfd-workbench cfd-run run example
--mesher gmsh`, `LocalCfdRunSubstrate`, distro `cfdw-openfoam2512-arm64`) against the unchanged R1-R5 gate. **All three
fail.** Route (b) is exhausted under Ruling 315. Ruling 317 (req-01M9CT7PVHH7H7NXYJ1F28M4A4) sends W6 to fallback (d),
the 2D-section valid case. The records are `.tmp-cfd/c4-config1..3/run.json` in the C4/C5 worktree (git-ignored; host
banner). Every value below was read from those records (Verified).

| Config | Run id | Cells | R1 validity | Non-ortho max (deg) | Skewness max | Min face weight | Min cell volume (m³) | R3 cov20 / cov10 | R4 ratio p95 | R5 area / box |
|---|---|---|---|---|---|---|---|---|---|---|
| 1: Delaunay core, curve cells wing/3 | b0663fa1-9f75-4970-beb8-0cba734e0916 | 6,868,216 | 7 invalid faces; 5 failed checks that are not report-only | **85.14** | **22.21** | **0.0052** | 3.5e-14 | 0.9995 / 1.0 | 1.180 | -0.006 % / 0.0004 mm |
| 2: + HXT core | 8c3ac28e-2d34-425a-9b84-2e9988b5f040 | 6,310,972 | **negative volume**; 34 invalid faces; 8 failed checks | **135.22** | **22.21** | **0.0025** | **-1.40e-12** | 0.9995 / 1.0 | 1.180 | -0.006 % / 0.0004 mm |
| 3: + no curve refinement | 70a6b913-e194-47aa-8d98-645b985c27a8 | 3,462,780 | **negative volume**; 20 invalid faces; 8 failed checks | **104.47** | **22.85** | **0.044** | **-6.99e-12** | 1.0 / 1.0 | 1.180 | -0.030 % / 0.0018 mm |

- The failed checks by name in all three include open cells, skewness and small face weight. Configs 2 and 3 add
  zero or negative cell volume and small volume ratio.
- In all three, every region (LE, TE, tip, root) had at least 10 layers on every face. Layer coverage, the growth
  ratio and the geometry check pass. Validity, non-orthogonality, skewness and face weight fail.
- Mesh-step peak RSS in the distro: 6.15 GB, 5.74 GB, 3.20 GB. Mesh wall time: 804 s, 602 s, 303 s.
- The failures sit at the sharp trailing edge and the tip edges, as hand5 predicted: normal extrusion shears the
  prisms there.
- In all three, the staged STL's BLAKE3 equals the pipeline's tessellation. `convergedLabel` is null: no solve ran.

## Track C3: route (b) Gmsh (2026-12-09, session track-c3-gmsh, branch feat/w6b-gmsh-route)

**Result first.** gmsh is installed with provenance, the Gmsh route is in the product (red a43fb415, green 98207e11) and selectable, and configurations 1-3 are committed (98207e11, ee15a511, 7e2aca5b). **No configuration has a gate measurement yet:** the coordinator's quiet window (`wsl --terminate`) killed all three pipeline runs mid-mesh, so each record reads `Failed / CFD-MESH-FAILED` ("Meshing exited with code 1"), gate null. These runs are **void**, not gate failures, and do not spend the three-configuration cap. Exit items 4-7 stay open; no decision request is raised. Next: after "released", rerun C1-C3 with `scratchpad run-config.sh`-style builds (CLI built per commit into its own folder, then `docs/proof/w6a-valid-case/run-valid-case.sh`), one at a time or two at most (gmshToFoam peaked at 5.25 GB VmHWM in C1).

**gmsh provenance (Verified).** `gmsh 4.12.1+ds1-1.1build2` arm64 (with `libgmsh4.12t64`) from
`http://ports.ubuntu.com/ubuntu-ports noble/universe`, installed by `apt-get install gmsh` in `cfdw-openfoam2512-arm64`
only. `gpgv` against `/usr/share/keyrings/ubuntu-archive-keyring.gpg`: "Good signature from Ubuntu Archive Automatic
Signing Key (2018)" on the noble, noble-updates and noble-security `InRelease` files (key F6EC…C93C). The cached `.deb`
SHA-256 `1a58f515…b71a28` equals the `Packages` index entry. Receipt: [gmsh-provenance.txt](gmsh-provenance.txt).

**Product code, red then green.** a43fb415 (red, stubs): `FAIL GmshSurface_UpperLowerTipSolids_RootCapDropped
NotImplementedException`; `FAIL OpenFoamEmitter_Gmsh_... the .geo is emitted: expected True; actual False`; `FAIL
GmshCase_SetPatchTypes_... NotImplementedException`; `FAIL SolverLauncher_GmshByAbsolutePath... ArgumentOutOfRangeException`;
`FAIL CfdSubstrate_MeshStep_Gmsh_... expected /usr/bin/gmsh,gmshToFoam,checkMesh; actual blockMesh,snappyHexMesh,checkMesh`.
98207e11 (green): the same five PASS. `GmshCase` stages the wing as upper/lower/tip solids without the root cap (the
sharp TE and the tip edges are model curves), emits the `.geo` (20 prisms at 1.18 from 5 um, extruded on the wing
normals in one call; root side faces chosen by topology; the stack's root outline cut from the y = 0 plane; tet core;
MSH 2.2 in metres), sets the patch types after gmshToFoam, and lints the `.geo` (`ValidateGeo`). gmsh runs as
`/usr/bin/gmsh` outside the OpenFOAM wrapper; ADR-0014 carries the security note. `cfd-run run --mesher
gmsh|cfmesh|snappy` (gmsh default).

**Hand mechanics checks (scratch, not pipeline runs, not counted).** hand3: an edge threshold without `StopAtDistMax`
held the whole symmetry plane at the wing size (gmsh at 4.5 GB on one plane). hand4: before meshing an extruded face
has no bounding box, so a box query returned all nine lateral faces. Both are pinned in the emitter check. hand5 (the
committed `.geo`, Delaunay core): 4,535,625 cells (2,606,391 prisms, 1,929,225 tets, 9 polyhedra), gmsh 220 s / 1.49 GB,
gmshToFoam 70 s / 3.6 GB; checkMesh Failed 10: 32 open cells, 8 negative-volume cells, non-ortho max 167.5 (463 > 70),
79 bad face pyramids, skewness 22.2, 32 faces with weight < 0.05, and 84 `defaultFaces` (tet faces not matched to the
stack top). Placed by region: non-ortho TE 316, LE 98, tip 68, root 5; skew faces TE 13,226 of 13,262; bad pyramids
LE 27, TE 27, tip 15. The symmetry patch is flat to y ∈ [-0.023, 0.072] mm.

**Pipeline configurations (gate R1-R5 unchanged; records under `.tmp-cfd/`, git-ignored).**

| Config | Commit | Run id | Outcome |
|---|---|---|---|
| 1: Delaunay core, curve cells wing/3 | 98207e11 | 5cdb42f3-a0da-4421-92d9-7e225a57925d | **void**: killed in checkMesh by the quiet window (gmsh VmHWM 2.29 GB, gmshToFoam 5.25 GB) |
| 2: + HXT core | ee15a511 | 9e25a885-b197-4faf-855d-885693b14919 | **void**: killed in gmsh by the quiet window |
| 3: + no curve refinement (s/H 2.1) | 7e2aca5b | edb99898-b320-44cb-b14b-91062f92f58e | **void**: killed in gmsh by the quiet window |

**Reading (Inferred).** hand5 says normal extrusion at the sharp TE and the tip edges is the dominant failure (shear about atan(H/s)); C2 targets the unmatched prism/tet interface, C3 the edge shear. If all three fail the gate when rerun, raise the request Ruling 315 names (fallback (d), the 2D-section valid case) with the hand5 placement and the three records. The symmetry-plane flatness (Flagged in C2) is measured here: within 0.1 mm. The lens review (F3: first-layer height or y+ before any label) is not convened: no mesh has passed.

## Track C2 phase 2: Ruling 315 (2026-12-09, session track-c-openfoam)

**Result first.** The amended gate is in and green. No cfMesh configuration passes it. Route (b) is next; it is not
started because this session's 150-call budget ran out. Exit items 4-7 stay open.

**Gate (R1-R5), red then green.**
- a860fe97 (red): `FAIL MeshGate_R1 ... the failed-check count is recorded, not gated: expected True; actual False`;
  `FAIL MeshGate_R2 ... the determinant is reported, not gated`; `FAIL MeshGate_R3 ... no region measured fails`;
  `FAIL MeshGate_R5 ... unmeasured geometry fails closed`. 212c622e: the same checks PASS.
- Lens review (cfd-numerical-verification-expert, PASS-WITH-CONDITIONS): F1 an unknown checkMesh failure passed;
  F2 R4 used the column's average ratio; F4 NaN broke the record. Red on fbc37b34, green on 9666bdb7: only the
  small-determinant and concave-cell checks are report-only; R4 is each column's largest adjacent ratio; an unmeasured
  value is null in the record, never NaN. F3 (first-layer height or stationary y+ before any label) is enforced at the
  label review, not in the mesh gate. The lens's 1.5 ceiling on the maximum ratio is not adopted: no ruling.
- The record's determinant fields are null and `determinantSplit` reads "not computed" when the field is absent.

**Route (e) cfMesh: three configurations, all fail.** Records under `.tmp-cfd/` (git-ignored; host banner).

| Config | Run id | What happened |
|---|---|---|
| 1 | ba021284-02f1-4ca8-882f-a1fedc3a5f06 | Meshed (392 s, 2.2 GB); checkMesh refused `symmetryPlane` (normal 1e-7 off). Wiring defect, fixed (4c5a5af7 red, 9666bdb7). |
| 1 (rerun) | b3698f67-ecde-4d30-9356-62efd1817fd0 | 2,327,908 cells; 1497 negative-volume cells, 11,414 inverted face pyramids, non-ortho 175.1, skewness 5727. The record said "not observed": parser defect, fixed (c75b37b3 red, e72337b0). |
| 2 | 43f3fa05-9b8f-4531-9eb9-7db53d75219d | `enforceGeometryConstraints 1`: cartesianMesh stopped ("Meshing process terminated!"), exit 0, intermediate mesh. Gate FAIL (min volume -1.05e-10, non-ortho 151.5). Exit-0 stop is now CFD-MESH-FAILED (e90e8abc red, 39c76e28). |
| 3 | (no record) | Layers untangled and optimised. The CLI died in PolyMeshProbe (cfMesh pads `neighbour` with -1) and wrote no record; fixed (f30d9555 red, 0ea9c655). |
| 3 (rerun) | d20b202a-5d6f-4e4e-87bd-b52c0684000d | MESH-GATE-FAIL. R1: min volume -2.42e-10, 12,779 inverted faces, 8 non-report-only failed checks, face weight 5.2e-5, non-ortho 178.2, skewness 15,819. R2: split computed, layer min 2.89e-12, core 3.67e-12. R3: 20+ 0.970 (pass), **10+ 0.971 (needs 1.0)**; regions LE 1.000, **TE 0.575**, **tip 0.977**, root 1.000 (10+). R4: **ratio p95 6.32 (limit 1.2)**. R5: area -0.84 %, box 0.11 mm (pass). First layer median 5.0e-6 m. |

- Every keyword in the meshDict was read from v2512's `libmeshLibrary.so`; `symmetryPlaneLayerTopology` is not in it.
- Finding (Flagged): in run b3698f67 the symmetry patch reaches y = 0.58 mm. The `symmetry` constraint accepts that;
  no R1-R5 rule measures symmetry-plane flatness. Raise with the lens before any label.

**Route (b) Gmsh: next, not started.** `apt-cache policy gmsh` in `cfdw-openfoam2512-arm64`: candidate
`4.12.1+ds1-1.1build2` from `ports.ubuntu.com noble/universe arm64` (not installed). Steps: install from the signed noble
archive and record the version and signature; emit a `.geo` with a boundary-layer field (20 layers at 1.18, first cell
centre 2.5 um) on the wing and a tetrahedral core; add `gmsh` and `gmshToFoam` to the launcher allow-list with a
security note in ADR-0014; up to the gate. If (b) fails: a new decision request with these measurements (fallback (d)).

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
