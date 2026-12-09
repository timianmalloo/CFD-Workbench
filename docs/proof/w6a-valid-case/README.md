---
id: proof-w6a-valid-case-receipts
title: "W6 valid case receipts: the 2D section case (Ruling 317) through local OpenFOAM"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6 (Ruling 310 D6, Ruling 315, Ruling 317)
tags: [w6, openfoam, wsl2, valid-case, 2d-section, mesh-gate, xfoil]
links:
  - { to: proof-w6a-valid-case, rel: depends-on }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: implements }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-08"
summary: >-
  The Ruling 317 2D section case (root station of the example design, one cell deep, C-grid, 40+ wall layers) ran
  through the product pipeline in cfdw-openfoam2512-arm64: run f2ced503 passed R1-R5, SIMPLE converged at iteration 1614
  of 6000, Cl 0.32091 and Cd 0.012319 against XFOIL 6.99 tripped at 1 % c (Cl 0.3211, Cd 0.01216): -0.06 % and +1.31 %,
  inside the band the CFD lens fixed before the run (+-5 %, +-10 %). A 2D section case, single mesh; never the wing.
---

# W6 valid case receipts: the 2D section case

**Result first.** Run `f2ced503-58a0-45d1-a145-c29745a4da8e` is the 2D section case of Ruling 317. It ran through
the product pipeline (`cfd-workbench cfd-run run example --section root`, `LocalCfdRunSubstrate`, distro
`cfdw-openfoam2512-arm64`) from commit `a44d1cfe`. It passed the unchanged R1-R5 gate, converged, and its Cl and Cd sit
inside the band the CFD lens wrote before the run. **It is a 2D section case at the root station, on one mesh. It is not
the wing.** The 3D wing case stays open (W6 follow-up; the Gmsh records are in HANDOFF.md).

## Reproduce

```
dotnet build src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj -c Release
CFDW_SECTION=root bash docs/proof/w6a-valid-case/run-valid-case.sh .tmp-cfd/c5-receipt
```

The record (`run.json`), the case and the solver logs stay under `.tmp-cfd/` (git-ignored; the logs carry the host
name). The run is deterministic here: an earlier run from `8d817761` (`f8d4f98d`) gave the same gate values, the same
iteration count and the same coefficients to the printed digits.

## The case

| Item | Value |
|---|---|
| Design | the CLI `example` (rectangular planform, section-a 12 %, sharp TE) |
| Station | root, eta 0. The profile of record unblended; twist 0, so the section angle is the case alpha; chord = CRef |
| Section source | the product's own .dat export of that station (Selig, 201 points per surface) |
| Section .dat BLAKE3 | `a2dfc739d5da025575fe4e42e1ef881b871f3cfd3b1f44ac57e3a5094cf6a7b3` (record = staged) |
| Same bytes as the export | `cmp` of the staged `constant/section.dat` and `cfd-workbench export example --format dat --station root --points 201`: identical |
| R5 reference surface | the .dat polyline extruded across the depth, BLAKE3 `ffd18cf6...3cf784` (record = staged) |
| Chord, depth, perimeter | 0.12 m, 0.012 m (0.1 c), 0.24419 m |
| Flow | U 7 m/s, alpha 3 deg, sea water from the product table (nu 1.1892e-6), Re_c 706,357 (XFOIL ran at 706,886: 0.075 % higher; lens: Cd effect about 0.015 %) |
| Physics | simpleFoam, Spalart-Allmaras fully turbulent (nuTilda inflow 3 nu), wall-resolved: no wall function |
| Schemes | linearUpwind U, upwind nuTilda (first order), limited corrected 0.5 |
| Pressure solver | GAMG, CPU, one rank |
| Far field | C of 50 c about x = 0.05 c, outlet 24 c behind the TE (lens M1: lift bias about c/2R = 1 %) |
| Mesh | blockMesh C-grid, six blocks, one cell deep, `empty` front and back; first layer 2.8 um, growth 1.1 |

## Gate R1-R5 (run f2ced503, branch wall-resolved)

| Rule | Measured | Result |
|---|---|---|
| R1/R2 checkMesh | 75,078 cells; non-ortho max 53.53 deg; skewness 1.57; min volume 6.76e-12 m3; min face weight 0.114; one failed check = the report-only determinant (layer min 1.1e-4, core 2.2e-5) | pass |
| R3 layer coverage (wall patch) | cov20 = 1, cov10 = 1; leading edge 52 faces min 40 layers; trailing edge 38 faces min 42 layers; mean 48.7 | pass |
| R4 growth | p95 1.0998, max 1.0998 | pass |
| R5 geometry | wall area 0.00293021 vs 0.00293025 m2 (-0.0014 %, the perimeter rule); max box deviation 0.70 um | pass |
| First layer | median 2.75 um, max 2.80 um | |

The 2D probe counts a layer cell while its height is below half its in-plane wall-edge length (face area / depth); the
lens judged it exact for a one-cell-deep extrusion and stricter than the 3D rule.

## Convergence (both definitions, quoted)

- **SIMPLE:** `SIMPLE solution converged in 1614 iterations` (residualControl 1e-5 on p, U, nuTilda; endTime 6000).
- **Plan criterion:** (max - min) / |mean| over the last max(200, ceil(0.1 N)) = 200 iterations: Cl 0.0755 %, Cd 0.0449 %
  (each < 0.5 %).
- **Harvester DR-F2-1 window (200 iterations):** max initial-residual ratio 9.94e-6 (<= 1e-3); Cl half-band 1.21e-4
  (cap 1e-3); Cd half-band 2.77e-6 (cap 2e-4); bounding events 0; `ranToIterationLimit` false.
- The record's label: `Converged: residuals <= 9.9e-06 · outputs complete · grid uncertainty not quantified (single mesh)`.

## Coefficients against the reference

| | This run (final) | Window mean | XFOIL 6.99 tripped 1 % c | Deviation | Band (fixed before the run) |
|---|---|---|---|---|---|
| Cl | 0.32091 | 0.32081 | 0.3211 | -0.06 % | +-5 % (0.3050-0.3372) |
| Cd | 0.012319 | 0.012321 | 0.01216 | +1.31 % | +-10 % (0.01094-0.01338) |

- **Reference.** XFOIL 6.99 on the same .dat, PANE 280 panels, Re 706,886 (the case is 706,357), M 0, XTR 0.01 both sides, viscous solution
  converged. Alpha 0 from the same run: CL 0, CD 0.01169. XTR 0.0 diverged (NaN) and is not used. Context only:
  free transition Ncrit 9 gives CL 0.3139, CD 0.00641 (transition 0.51 c top, 0.88 c bottom), so the fully turbulent
  drag is about twice the free-transition drag at this Re. A code-to-code comparison: U_D is not stated by the source.
- **XFOIL provenance.** Ubuntu noble arm64 `xfoil_6.99.dfsg+1-3_arm64.deb`, SHA-256
  `dfcd6fab0d4f49522c32ffc0c411f77c409a0f40870e5d1c6e3dab055287ae25`, equal to the signed archive index (InRelease: Good
  signature from Ubuntu Archive Automatic Signing Key (2018)). Unpacked into `.tmp-cfd/xfoil`, not installed.
- **The acceptance line (CFD lens, before the run):** a value outside the band is a finding, not a valid case; the band is
  never widened after the run.

## y+ (F3)

Final y+ on the wall: min 0.092, max 0.924, average 0.375. `yPlus.dat` (v2512) has no p95 column, so the harvester's
p95 is the max (0.924): a fail-safe proxy, not a measured p95. The first run (`ee51b577`, first-cell centre 1.75 um)
measured max 1.155, so the centre went to 1.4 um before this run.

## Resources

Solve wall time 260.9 s (one rank); peak RSS (sampler VmHWM): blockMesh 110 MiB, checkMesh 213 MiB, simpleFoam 228 MiB.
Mesh step 9.1 s.

## GPU arms

**Not measured: the GPU arm did not run.** CPU GAMG stays the default (no arm earned otherwise). Three runs each,
300 iterations, one rank, from the receipt case (scratch script `.tmp-cfd/arms/arms.sh`, not committed):

- CPU GAMG: 80.3, 79.3, 79.0 s (median 79.3 s). The solver log reads `GAMG:  Solving for p`. Cl 0.300132 and Cd 0.0122377
  at iteration 300, equal in all three.
- GPU petsc4Foam (cg + jacobi, aijcusparse): all three aborted at the first pressure solve (exit 134) with
  `FOAM FATAL IO ERROR: Attempt to return stream of primitives from a dictionary entry: matrix` in
  `solvers/p/petsc/caching`. PETSc initialised (`Initializing PETSc... success`). The arm script wrote the caching block
  in a form this libpetscFoam build does not read. Next: write the block in the form the module's `Caching::init` reads
  (or drop it), confirm the device path from `-log_view`, then run the three-run comparison.

## Findings from this run (not fixed here)

- `resources.cells` and `resources.cpuSeconds` are 0 in the record (the mesh probe saw 75,078 cells).
- The surface evidence takes the first `*.raw` at the latest time (`p_wing.raw`); v2512 writes the wall shear stress in
  its own file (`wallShearStress_wing.raw`, vector columns), so the evidence says no wall shear stress (fail-safe).
- The converged label does not check `ranToIterationLimit` (lens M3); here N = 1614 < 6000, so it does not bite.
- The harvester's p95 is the max when `yPlus.dat` has no p95 column (lens M2); a true per-face p95 needs the field.
