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
