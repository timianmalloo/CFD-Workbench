---
id: proof-gpu-solver-time
title: "x64 receipt for CPU, CUDA, OpenFOAM and SU2"
type: proof-pack
status: active
owner: "@astra-ttc"
phase: qualification
tags: [gpu, cpu, performance, su2, openfoam, x64, wsl2]
links:
  - { to: spec-solver-time, rel: documents }
  - { to: design-solver-time, rel: documents }
  - { to: proof-gpu-solver-time-setup, rel: depends-on }
  - { to: proof-gpu-solver-time-decisions, rel: depends-on }
  - { to: proof-gpu-solver-time-section-protocol, rel: relates-to }
  - { to: coordination-second-machine-gpu, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  All 90 local solves passed. SU2 CPU won at 2048 cells, native OpenFOAM GAMG at 8192 and 32768.
  CUDA helped SU2 at 32768 but did not beat the native OpenFOAM route.
---

# Which solver finished first?

**Verified on one x64 machine.** Intel Core Ultra 9 275HX, 24 guest CPUs, 17,981 MiB guest RAM,
RTX 5090 Laptop GPU (24,463 MiB, SM 120), NVIDIA driver 591.91. WSL2 Ubuntu 24.04.5, OpenFOAM ESI
v2512 build _bd2b6720-20260127 DPInt32, PETSc 3.26.0 and SU2 8.6.0 Harrier. The CPU SU2 executable is
the official OpenMP distribution, used with one thread. The SU2 CUDA executable is a local build from
the same tag. Their comparison is between installed routes, including build differences. The OpenFOAM
PETSc pair uses the same library and CG/Jacobi settings. See [versions and replay](setup.md).

## Matched cylinder

**Median seconds to checked output, with minimum–maximum in parentheses.** Each cell in the table
uses five timed attempts. A separate warm-up was excluded. The elapsed interval includes case generation,
mesh preparation and checks, start, solving, writing and result validation in a running WSL guest.
The probe, installation, WSL startup, separate traces and operator review are outside the interval.

| Route | 2,048 cells | 8,192 cells | 32,768 cells |
|---|---:|---:|---:|
| SU2 CPU | **0.407** (0.404–0.410) | 7.816 (7.756–8.335) | 295.625 (293.803–313.610) |
| SU2 CUDA linear solver | 1.412 (1.401–1.418) | 8.090 (8.040–8.155) | 107.416 (107.370–107.592) |
| OpenFOAM native GAMG | 0.587 (0.584–0.595) | **4.141** (4.094–4.149) | **53.784** (53.229–53.913) |
| OpenFOAM PETSc CPU pressure | 1.204 (1.181–1.246) | 6.746 (6.727–6.767) | 108.940 (108.683–109.759) |
| OpenFOAM PETSc CUDA pressure | 5.404 (5.372–5.436) | 25.341 (25.284–25.406) | 177.159 (173.690–179.335) |

The fastest interval is separated from every competitor in each column. The largest relative spread
was 7.411%. At 8,192 the SU2 CPU and CUDA ranges overlap. At 32,768 SU2 CUDA gave a 2.75× speedup over
SU2 CPU. Native GAMG finished in 50.1% of the SU2 CUDA time there. The paired pressure offload in
OpenFOAM was slower than its PETSc CPU control at all sizes. GPU execution alone is a poor ranking rule.

**Limits.** The comparison measures one steady, incompressible, laminar cylinder at Re ≈10.007,
one host compute thread per route and one rank. The common annular grids have 64 × 32, 128 × 64 and
256 × 128 quads. SU2 uses nodes, OpenFOAM cell centers with a one-cell unit span. Their degrees of
freedom, discretizations and convergence monitors differ. The cross-code check is a bounded agreement
test on this problem. The data cannot locate an exact crossover, establish grid independence, or price
a turbulent 3D wing, assembly, multi-rank solve, optimizer or different machine.

## Provenance and verification

- **Measurement source** `2bcef0f9228f42b4441b6e9c827f0b5ccf2bba69`. Clean input tree checked
  before launch. The first diagnostic started at 14:14 UTC on 16 December 2026. The final full solve
  finished at 15:36 UTC. Campaign time 4,899.817 s including witnesses and checks. The Windows observer
  recorded 2,657 samples with unchanged AC and Balanced power scheme. No build, solver or join ran
  beside the timed workload. The host was not otherwise reserved from normal Windows background tasks.
- **Protocol** [Owner decisions](decisions.md). The three grids × five routes × six rounds yielded
  90 complete fresh solves, 75 timed. Timed starts rotated by route. No replacement trial. Two earlier
  untimed pilot invocations lost a power read and were excluded entirely. One initial profiler reader
  failed to recognize cuSPARSE's actual CSR kernel. Its regression and the host observer were in place
  before the sealed campaign.
- **Observation** [machine](machine.json), [campaign and elapsed times](campaign.json),
  [per-attempt checks](trials.csv) and [six matrix kernel witnesses](kernels.csv). Use the tuple
  (cells, route, round) to join trials. Round zero means warm-up. Hash equality is possible for
  deterministic logs. Unique start/finish times and fresh directories distinguish repetitions.
  The CSV carries elapsed preparation and solver times in ms, process CPU seconds, peak resident KiB,
  final-window coefficients, half-ranges and worst terminal residual. Device memory is a capacity check.
  Peak VRAM and transfer cost were not measured separately.
- **Raw verification** Re-read the 90 local force and residual histories, compared all recorded
  results, solver exits, resource and power values, checked round order and non-overlap, and matched
  the six trace counts and positive durations to their builds. Release checks use exact JSON values,
  not rounded log output. The independent Astra review recomputed the distributions and checked
  the compact evidence. Full solver logs and profiler data stay local. The committed aggregate does
  not reconstruct full histories or authenticate arbitrary files a user supplies.
- **Numerical result** Final-window mean Cd on this x64 build was 2.86417, 2.86301 and 2.86572 for
  native GAMG and 2.88556, 2.84293 and 2.83542 for SU2 CPU in increasing mesh order.
  Maximum cross-code difference was 1.058% or less. OpenFOAM took 313, 966 and 3,110 outer iterations.
  SU2 took 63, 194 and 980. Matrix multiplication and KSP recorded 100% GPU flops on the PETSc CUDA
  arm and 0% on its CPU control. The rest of simpleFoam still runs on the CPU.
- **Selector** `a0db025d0e066a01762af844b2478758acf0acc1`. A new machine probe and the real CLI
  reported all five routes and the winners above. A CPU-only ARM64 fixture with the x64 campaign
  returned an uncalibrated CPU path and no projected time. No Surface performance claim is made.
- **Required solver** `21d4116900cacf27367ce365e28687aabde675a5`. The request-only refinement
  was added after these measurements. I replayed all nine combinations of three sizes and
  `--solver any|su2|openfoam`. Any kept the winners above. OpenFOAM chose native at all three.
  SU2 chose CPU, inconclusive with CPU retained, then GPU. The SU2-only GPU advice makes no
  cross-solver speed claim. It still requires the matching native control for numerical agreement.

## Commands and exits

The x64 build and installation commands in [setup](setup.md) passed. The WSL CUDA and OpenFOAM build
returned 0. The solved comparison below returned 0 from the project root under Windows Python 3.15.3,
with the primary checkout's shared lease directory. For another machine use a fresh name, local
probe and [the Surface instructions](setup.md).

```bash
export MSYS2_ARG_CONV_EXCL='*'
python -m tools.solver_time calibrate --out /root/cfdw-runs/ttc-x64-v1 --cells 2048 8192 32768 --lease-dir /mnt/c/Projects/cfd-workbench/.tmp-cfd
```

To replay only the recorded x64 result, use the following with a Release build of the CLI. All three
selections returned 0. The recorded machine in this example is for replay. Use a new probe for a
current recommendation.

```bash
set -euo pipefail
proof=docs/proof/gpu-solver-time
cli=src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe
for cells in 2048 8192 32768; do
    "$cli" solver-time select --machine "$proof/machine.json" --profile "$proof/campaign.json" \
      --task cylinder --recipe re10-v1 --cells "$cells" --threads 1 --json
done
```

## NACA 0012 diagnostics

The [separate diagnostic](../../../tools/solver_time/section.py) ran on the same x64 machine and builds.
It reused the archived 14,336-cell TMR L6 meshes with unit chord, density, speed and reference area,
Re = 6 million, 10° and steady incompressible flow. The original SU2 reference deck was compressible.
This run explicitly used INC_RANS. The new SU2 SST + LM direct case used turbulence intensity 0.5% and
turbulent-to-laminar viscosity ratio 10. Its output contained k, ω and both LM residuals.

| 200-step observation | Wall seconds | Mean y+ | Maximum y+ | Use |
|---|---:|---:|---:|---|
| [OpenFOAM SA](foam-sa.json) | 2.459 | 0.716 | 2.882 | Activation only |
| [SU2 SA](su2-sa.json) | 4.551 | 1.729 | 4.152 | Activation only |
| [SU2 SST + LM](su2-sst-lm.json) | 5.979 | 1.634 | 3.365 | Direct transition equations active |

OpenFOAM reports its wall statistic, SU2 the nodal surface sample mean. These summaries are not
interchangeable y+ distributions. The SU2 30-iteration windows still moved substantially, the archived
mesh has a failed high-aspect check, and all three maxima exceed 2. The section data therefore contribute
**no speed ranking, derivative proof or product acceptance**. The diagnostic returned 0 with

```bash
wsl.exe -d cfdw-openfoam2512 -u root --exec python3 -m tools.solver_time.section --out /root/cfdw-runs/ttc-section-b --lease-dir /mnt/c/Projects/cfd-workbench/.tmp-cfd
```

[The product root-section test](section-protocol.md) uses a different mesh, workload and acceptance rule.

## Workbench 2D root section

**Verified on the same x64 laptop.** The product case is the embedded example's 0.12 m root chord,
angle 3°, speed 7 m/s, salt water at 15 °C and one rank. It uses OpenFOAM v2512
_bd2b6720-20260127, 75,078 cells and wall-resolved Spalart–Allmaras. The [frozen protocol](section-protocol.md)
defines the run and acceptance checks. The section is a second workload, independent of the cylinder.

| Pressure route | Median wall s | Minimum–maximum s | Spread | Outer iterations | Largest pressure iteration count |
|---|---:|---:|---:|---:|---:|
| Native GAMG | **346.114** | 344.770–347.029 | 0.65% | 2,308 | 91 |
| PETSc CG + GAMG on CPU | 636.800 | 625.885–638.440 | 1.97% | 2,321 | 44 |
| PETSc CG + GAMG with CUDA | 531.646 | 529.704–534.045 | 0.82% | 2,321 | 44 |

**Use native CPU for this section.** CUDA cut 16.5% from the paired PETSc CPU median,
a speed ratio of 1.198×. It took 53.6% longer than native. The ranking uses all five timed
attempts for each route after a fresh warm-up. Maximum observed GPU percentages for PETSc KSP and
matrix operations reached 100%. Those are event maxima. They cannot establish that all multigrid levels,
other equations or the entire run were on the GPU. The diagnostic recorded 20,632 positive-duration
cuSPARSE matrix kernels in eight steps. There is no matching SU2 production-section measurement.

### What was checked

- [Native entry](root-entry.json) at `1d23f2d663a744d44196005b3afab0fbae8c7b34`, unmodified Release CLI,
  exit 0, whole command 320.462 s, 2,308 iterations, Completed and Converged. Geometry hashes matched.
  The small-determinant warning was classified by the product with a measured layer/core split.
  The final mesh gate passed with area-weighted y+ p95 0.499900 and maximum 0.924121.
  The reference is a single mesh. Grid uncertainty is not quantified. This independent launch time
  stays outside the table because the measurement harness does different work.
- The [comparison](root-campaign.json) used Python source `6dc8d6de20fa3913469d17b68f3f6ae4e40bef73`
  with the Release helper built at `586029f2` (unchanged C# source). It ran from 16:02:31 to 18:34:33
  UTC on 16 December, exit 0, 4,582 host power readings, unchanged AC and Balanced scheme. The single
  recipe digest binds the actual assemblies, section, mesh input tree and runner. Rebuilds may produce
  new digests. The historical packet identifies the tested build and remains available for replay.
- [Activation and inputs](root-activation.json) and [18 attempts](root-trials.csv) preserve
  the two instrumented activation checks and the full rounds. Both PETSc arms used five levels,
  one smoothed aggregation prolongation step, two Chebyshev/Jacobi smoothing steps and LU coarse
  solve. Every fresh mesh had the same initial tree digest. Each attempt included staging, mesh, precheck,
  start, solve, harvest, stationary gate and numerical comparison. No timed trial was replaced.
- After execution the local logs were parsed again. For each outer iteration the reader checked Ux,
  Uz, nuTilda and three pressure solves. All outputs aligned, wall shear and the two sampled surface
  fields were present, and the stationary gate passed. The paired terminal write is a second copy
  of the final row in both histories at the explicit stop. Its raw data went to the product harvester
  unchanged. The maximum observed Cl difference from native was 0.000002886 and Cd difference was
  0.000000032 or less, inside the specified numerical agreement bands. Astra independently verified all 41,700 outer iterations and 436-face wall samples.
  The result is a numerical equivalence check for this section, without validating other designs or free-surface behavior.
- **Rejected preflights.** An initial launch at `586029f2` stopped before the first pressure solve when
  the adapter demanded string-valued PETSc option counts. The next attempt at `0895a0bd` stopped at the
  native warm-up when the reader rejected the paired final write. Its two raw history hashes exactly
  matched the accepted native product run. The final reader checks both writes against the end marker
  and original values. Every retained case started fresh, including both activation checks. No solver
  method or threshold changed.

### Replay

From Git Bash with the built CLI and proof path above, this command returned 0 and recommended
`foam-cpu` with all three OpenFOAM arms, excluding the unmeasured SU2 routes.

```bash
recipe=2d2d43b0681d0413c2464fdc9a5aa1de91b3c5a89fe02ddde4677a45358c8319
"$cli" solver-time select --machine "$proof/machine.json" --profile "$proof/root-campaign.json" \
  --task section --recipe "$recipe" --cells 75078 --threads 1 --json
```

To reproduce the experiment on an equivalent x64 setup, build the detached helper, run the
[native entry gate](section-protocol.md) under the shared solver lease and capture its JSON to a
fresh local file. Release the lease before invoking the following runner, which takes its own lease.
Set `entry` to that file and `deadline` to the UTC deadline including the offset. The producer checks
a minimum of 4,096 MiB free for each used memory class. The generic selector checks the declared
budgets of the supplied packet. It cannot certify a fabricated record.

```bash
dotnet build tools/solver_time/RootSection -c Release
python -m tools.solver_time.root_section --entry "$entry" --out .tmp-cfd/new-section-proof \
  --lease-dir "$CFDW_LEASE_DIR" --deadline "$deadline"
```

Keep this experimental path outside Studio. The registered production launcher and its default are unchanged.
The [fresh default-route check after guided setup](../gpu-x64-setup/receipt.md) reproduced both
histories with the current Surface changes and no explicit distro override.

## Mesh evidence rechecked on 16 December

**The measured choices above stand.** Independent review reproduced a wrong-size acceptance
in the old reader. A successful SU2 log reporting 12,048 quadrilaterals passed a request for
2,048 cells. The [contract](../../design/solver-time.md) requires the exact task, recipe, cells
and threads. A measurement at a different resolution cannot qualify the requested size.

At `fa8fa1ff` the single-zone SU2 cases require exactly one volume count and one quadrilateral
count, both equal to the expected size. OpenFOAM requires exactly one matching `cells` field
from checkMesh. The timed solves, warm-ups and device checks use the same readers. The L6
diagnostics check the counts separately from their historical mesh-quality warning. A mismatch
fails the attempt or prevents a GPU witness from being credited. No packet field changed.

| Check | Evidence |
|---|---|
| Wrong mesh | Before the fix, suffixes, absent counts and conflicting counts passed the size check. The tests in `test_solver_time.py` and `test_solver_time_section.py` reproduced those failures and now reject the bad logs. |
| Reader controls | Windows Python 3.15.3 passed 31 tests with two Linux-only skips. WSL Python 3.12.3 passed all 33 including resource accounting and timeout cleanup. Removing the SU2 guard in memory broke 27 cases. Removing the OpenFOAM guard broke 23. These two targeted mutations do not measure a whole-suite mutation score. |
| Original captures | The [read-only replay](replay-grids.py) checked 90 solve hashes and recomputed iterations, mean lift and drag, and worst terminal residual from the histories. It also matched six trace hashes, kernel counts and input meshes plus three L6 counts. Exit 0. |
| Historical limitation | The three original OpenFOAM traces lacked their own checkMesh logs. All five mesh files in each trace matched the corresponding checked warm-up byte for byte. New traces run checkMesh before profiling. |
| Independent review | Astra reproduced the counterexample, checked the correction and replayed the retained captures. The mesh objection is closed. [Desktop integration](seams.md) remains separate. |

Run the fast controls from the repository root. The second command requires the original
local archives in the dedicated WSL guest. The public packet alone cannot recreate raw histories.

```bash
. tools/py-resolve.sh
py -m unittest discover -s tests -p 'test_solver_time*.py'
export MSYS2_ARG_CONV_EXCL='*'
wsl.exe -d cfdw-openfoam2512 -u root --exec /usr/bin/python3 -B \
  docs/proof/gpu-solver-time/replay-grids.py /root/cfdw-runs/ttc-x64-v1 /root/cfdw-runs/ttc-section-b
```

### Fresh small-case verification

From a clean `fa8fa1ff` checkout on this same Intel x64 laptop, both CUDA diagnostics
and all 30 fresh solves passed. The [new packet](grid-recheck.json) stays separate from
the original campaign. Its 2,048-cell median was 0.422 s on SU2 CPU versus 0.605 s on
native OpenFOAM. The other three medians were 1.206 s for PETSc CPU, 1.406 s for SU2
CUDA and 5.502 s for PETSc CUDA. The Release CLI returned `measured` and `su2-cpu` after
a new probe. The two traces recorded 456 OpenFOAM and 228 SU2 matrix kernel calls.
The campaign took 76.177 s, with 112 AC power samples and no remaining solver process.
The shared lease was released. The command below returned 0. Choose an unused output path
and set the shared lease directory to the primary checkout on the current computer.

```bash
. tools/py-resolve.sh
export MSYS2_ARG_CONV_EXCL='*'
py -m tools.solver_time --distro cfdw-openfoam2512 calibrate \
  --out /var/tmp/cfdw-grid-recheck-fa8fa1ff-01 --cells 2048 \
  --routes foam-cpu foam-petsc-cpu foam-gpu su2-cpu su2-gpu \
  --lease-dir /mnt/c/Projects/cfd-workbench/.tmp-cfd
```

The [CPU-only quick start](setup.md) was also exercised separately on x64 with the shared
lease, a fresh directory and the integrated Release CLI. Before calibration the native fallback
had no time. All six OpenFOAM attempts passed. After calibration the single eligible median
was 0.598 s and the CLI reported no comparative speedup. The commands returned 0.
The physical Surface still needs its own probe and calibration.
