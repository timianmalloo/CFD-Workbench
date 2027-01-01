---
id: proof-su2-section-mesh
title: "SU2 section mesh from the example root C-grid"
type: proof-pack
summary: "Off-product conversion and ten-iteration start test for SU2 v8.5.0. All five checks passed on the example's root section on 2026-12-31."
status: active
owner: "SU2 r1"
phase: spike
tags: [su2, openfoam, section, mesh]
links:
  - { to: plan-su2-next-sessions, rel: depends-on }
  - { to: proof-su2-stage0, rel: depends-on }
  - { to: proof-gpu-solver-time, rel: depends-on }
  - { to: proof-w6a-valid-case-receipts, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-28"
---

# SU2 section mesh from the example root C-grid

## Tolerances, written before the first mesh

**Verified** — Recorded on 2026-12-31 before generating even the test fixture for this proof.
These are absolute limits. They apply to the [five checks in §3.1](../../plans/su2-next-sessions.md#31-the-mesh-route-and-the-su2-configuration).

| Check | Pass rule |
|---|---|
| 1 · Counts | Exactly 75,716 nodes, 75,078 counterclockwise quads, 436 wing edges and 840 farfield edges. No other markers. |
| 2 · Coordinates | At most 1e-12 m per component for every node against its own source (x, z). Negating all output y coordinates must fail this same test. Depth planes at 0 and 0.012 m within 1e-12 m, one cap per cell on each. |
| 3 · Wall | Sum of straight wing edges within 0.000010 m of 0.24419 m. |
| 4 · Angle | SU2 must print 3 degrees within 1e-6 degree. |
| 5 · End | Exactly ten history rows numbered 0 through 9 and exit code 0. |

**Verified** — The [committed root receipt](../gpu-solver-time/root-entry.json) gives 75,078 cells,
436 wall faces, wall area 0.0029302097521501707 m² and depth 0.012 m.
[W6a](../w6a-valid-case/README.md) gives the rounded section perimeter of 0.24419 m.

**Inferred** — [SectionCase.cs](../../../src/CfdWorkbench.Core/CfdRun/SectionCase.cs) uses two wake blocks.
At [24 chords downstream](../../../src/CfdWorkbench.Analysis/CfdRun/CfdCaseModels.cs), the first spacing
of 0.0025 chord and growth limit of 1.1 give 73 cells per wake. Thus 436 + 2 × 73 = 582 columns
and 75,078 / 582 = 129 rows. The outer edge includes two outlet sides, giving 582 + 2 × 129 = 840.
An annulus tiled by quads has one vertex per quad plus half the boundary edge count by Euler's formula.
That gives 75,716 vertices. These are predictions to test against the files.

**Inferred** — Dividing the recorded patch area by depth predicts 0.244184146 m for the faceted wall,
5.85 µm below the rounded section perimeter. One unit of its last printed place (10 µm) allows for
both faceting and rounding. Coordinate copying needs no geometric approximation. The 1 pm allowance
covers decimal round trips. The angle tolerance allows for printing a value derived from velocity.

## Method

**Verified** — [section.py](section.py) reads the five ASCII lists under `constant/polyMesh`.
It checks the `frontAndBack` empty patch, pairs caps by cell owner and checks all internal sides
against both cells. It numbers the y = 0 points in source ID order, keeps their IDs in memory
and writes (x, z) as (x, y) in metres. Positive signed area in that plane means counterclockwise
winding. A reversed cap is reordered. Each boundary line follows the adjacent quad with fluid on
the left. Only `wing` (wall) and `farfield` survive. The reader checks the saved connectivity,
compares each saved coordinate with its indexed source point, tests a reflected copy in memory
and sums distances along the saved wall lines. Reflection keeps lengths, so the length test alone
cannot detect it.

**Verified** — [section.cfg](section.cfg) is a separate 2D direct `INC_RANS` case. It uses
`KIND_TURB_MODEL= SA`, `SA_OPTIONS= NONE` and `FREESTREAM_NU_FACTOR= 3`. The
[water and operating point](../gpu-solver-time/root-entry.json) are 15 °C seawater,
ρ = 1026.021 kg/m³, ν = 1.1892e-6 m²/s, 7 m/s and 3°. The configuration test checks
μ = ρν, velocity (7 cos 3°, 7 sin 3°, 0) and the 0.12 m chord used as reference length
and as area for unit depth. The flow uses FDS and the SA equation uses first-order upwinding.
CFL 1 and a convergence check starting after the ten steps are smoke-test choices.
The [v8.5.0 option reader](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/CConfig.cpp)
registers the SA inflow factor. The [incompressible solver](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/solvers/CIncEulerSolver.cpp)
prints the angle from the initial velocity.

**Verified** — From the worktree root, the solver-free command is

```text
py -3.15 -B docs/proof/su2-section-mesh/section.py --self-test
```

**Flagged** — The full replay needs a built Windows Release CLI, Windows Python 3.15 on the
WSL interop path, OpenFOAM v2512 and the [stage 0](../su2-stage0/README.md) installation in
the same distribution. Run from the worktree root in Windows with

```text
wsl.exe -d cfdw-openfoam2512-arm64 --cd . --exec bash docs/proof/su2-section-mesh/run.sh
```

**Verified by inspection** — [run.sh](run.sh) calls the product's [OpenFOAM emit command](../../../src/CfdWorkbench.Cli/CfdRunVerb.cs)
for the example root, then `blockMesh`, then the converter in `root` mode. It checks the shared
`JOIN-HOLD` and `JOIN-PENDING` flags before meshing and again before the single-rank solver.
It requires the [Ruling 400 D4](../../notes/rulings.md) pin v8.5.0, stage 0 source commit
`12eb826f049ef7f67df974dfcb44cf36ee07c0f8` and the binary's release banner.
It reads the angle from solver output and checks `Inner_Iter` in a fresh `history.csv`.
The mesh, output and `SHA256SUMS` stay in a fresh `.tmp-cfd/su2-r1.*` folder.
There is no installation, build or product SU2 invocation.

## Results

**Verified** — Python 3.15.3 ran [five solver-free controls](selftest.py) on 2026-12-31.
They include a reversed cap, a flipped marker, duplicate cap ownership, two depth layers,
an altered angle, a repeated iteration and a nonzero exit. The output included

```text
Fixture only: 6 nodes, 2 quads, wall=0.2 m, max error=0 m, mirror FAIL at node 0, point 0: dx=0 dy=0.04 m
Ran 5 tests in 0.055s
OK
```

**The author's own attempt, before the run below** — WSL returned `Wsl/Service/E_ACCESSDENIED` for Ubuntu-24.04 and for the distribution
named by stage 0. The committed root receipt contains measurements and hashes. A search of the
tracked files found no root `blockMeshDict` or root `polyMesh`. This checkout has no built
`CfdWorkbench.Cli.exe` or `CfdWorkbench.Cli.dll`. A CLI build is needed to emit the case here.
No build or solver ran in that attempt. **The Coordinator then ran all five checks, and they passed:**

| Root check | Status | Evidence |
|---|---|---|
| 1 · Counts and markers | Verified · PASS | nodes 75,716, quads 75,078, wing 436, far field 840 |
| 2 · Node identity and mirrored copy | Verified · PASS | largest component error 0 m; the mirrored copy FAILS at node 0, dy = 0.00767121 m |
| 3 · Wall length | Verified · PASS | 0.244184146 m |
| 4 · Angle of attack | Verified · PASS | SU2's log: 3 degrees |
| 5 · Ten iterations and exit | Verified · PASS | inner iterations 0 to 9, exit 0 |

## What is not shown

The five checks show that SU2 reads the product's root section and starts on it. The synthetic controls give no result about a foil.
There is no convergence, y+, force, accuracy, agreement, timing or backend-support claim here.

## The run of 2026-12-31 on the product's mesh

The author's sandbox could not start WSL, so the Coordinator ran `run.sh` outside of it, in the distribution of the app that
holds OpenFOAM v2512 and the SU2 build of stage 0. The paragraph above about the author's attempt is about the sandbox alone.

- The first runs stopped with exit 53 in `MPI_Win_create` ("invalid window"), before SU2 printed its banner. **Verified** in the
  same folder: with one rank, Open MPI 4.1.6 needs `--mca osc pt2pt`; `osc rdma` and `osc sm` fail; two ranks without the option
  pass. The cause inside of Open MPI is not known.
- With that option all five checks pass from the start. Mesh SHA-256 `b6a24ed2634bcf347383b60cf01fab429ed91cc25ca9e1afd676205f902269d0`,
  configuration `5accf67033287e2ce5c9a5a3f6e8dd94584def6b57ddee05d8fa884d926bd4e0`.

**Not shown:** convergence, lift, drag, y+, any agreement with OpenFOAM, anything in 3D. Ten iterations are a start test.
