---
id: proof-su2-wing-run
title: "SU2 half-wing start, 50-iteration timing and force stop rule"
type: proof-pack
status: active
owner: "SU2 r3"
phase: spike
tags: [su2, 3d-wing, timing, convergence]
links:
  - { to: proof-su2-wing-mesh, rel: depends-on }
  - { to: proof-fr086-grid-study, rel: depends-on }
review-by: "2027-02-01"
summary: "A solver-free rehearsal and a WSL runner for two cold starts on the same converted half wing. On 2027-01-01 both starts of 50 iterations ran to their end on the product's example wing; nothing is settled and the times do not count."
---

# SU2 half-wing start

**SU2 starts on the product's wing and runs 50 iterations to the end**
([the run](#the-first-50-iterations-2027-01-01)). No settled force and no time that counts yet. The target is the product example at 7 m/s and
+3° in 15 °C seawater. Two meshes are converted: the example's own, and **Tapered**, a different
wing. Use Tapered for workload measurements only unless the comparison uses that
same wing and operating point on both sides.

## Stop rule fixed before launch

[FR-075](../../specs/cfd-workbench-v1.md#L1113-L1118) and the
[product calculation](../../../src/CfdWorkbench.Core/CfdRun/CfdRunStateMachine.cs#L223-L251)
define the force statistic. [FR-086 lines 33–36, 46–59 and 65](../fr086-grid-study/README.md#L33-L65)
fix the point, bands, ceiling and window. Apply [stop.py](stop.py) offline.
No wider bands, extra iterations, restart or search for a favorable interval.

- Require finite, contiguous history starting with Inner_Iter 0. Four adjacent windows of 200 iterations are essential. Report the last window mean and half-range (max − min)/2. CMy is diagnostic. Judge CL and CD independently.
- For successive window means a, b, c take s = c − b and r = s/(b − a), using zero for a zero denominator. For |s| ≤ 0.001 times the cap or r ≤ 0, take 3|s|. Otherwise take 3|s|r/(1 − r) for r < 0.9. A larger or equal ratio leaves drift unknown. Estimate drift still to come as the larger of the last two such estimates. Both must exist. See the [margin and window count](../../../src/CfdWorkbench.Core/CfdRun/CfdRunStateMachine.cs#L45-L51) and [window implementation](../../../src/CfdWorkbench.Core/CfdRun/CfdRunStateMachine.cs#L293-L308).
- Both half-range and drift must be ≤ **0.000060 for CL** and **0.000012 for CD**. The 0.025 factor in FR-086 controls OpenFOAM's internal early stop. The offline statistic compares against the caps directly.
- **Hard cap 4,000 iterations.** SU2 runs the requested count with its convergence start beyond the end. This offline adaptation requires a pass at 3,999 as well as 4,000 for a full run. A first pass at the limit fails. Shorter files can be examined separately at their last row. The runner rejects a short solve even if that row passes. Every miss reads **forces not settled**. Both 50-row measurements are necessarily too short.
- A pass reads **forces settled**, beside "residuals: not judged" and "grid uncertainty: not quantified". It is limited to this force statistic and is never called converged. The [product criterion](../../../src/CfdWorkbench.Core/CfdRun/CfdRunStateMachine.cs#L198-L219) also requires equation residual drop, no turbulence bounding and a stop before the limit. This exercise awards no product convergence label or y+ gate.

## Coordinator runbook

Run from the checkout in **cfdw-openfoam2512-arm64** on an idle machine.
Use the existing [stage 0](../su2-stage0/README.md#L79-L88) installation,
Python 3.12 or newer, Git and Open MPI. Keep the working files on the WSL
filesystem. No installation or build step is in the runner.

```bash
p=docs/proof/su2-wing-run
python3 -B "$p/selftest.py"
bash "$p/run.sh" inspect .tmp-cfd/mesh/tapered.su2
bash "$p/run.sh" measure "$example_mesh" --example
bash "$p/run.sh" measure .tmp-cfd/mesh/tapered.su2 --sref "$full_area" --cref "$mean_chord"
bash "$p/run.sh" solve "$example_mesh" --example --ranks 6 --window
python3 -B "$p/stop.py" "$history_csv"
```

Set the shell variables to the chosen mesh, the **matching product** SRef
(m²) and CRef (m), and the resulting history path as applicable. A mesh
argument for measure or solve accepts a published r2 file or a product
polyMesh directory. For the latter, [wing.py](../su2-wing-mesh/wing.py#L621-L640)
converts and checks it once. Inspect accepts only the converted file.
A conversion copies node IDs, coordinates and axes. Splitting polyhedra
changes the element count. The reader checks the r2 format, marker set
and y = 0 root. It relies on r2 for connectivity and orientation proofs.
The span check catches the supplied Tapered file under --example. Span
alone cannot establish identity. Keep the original case and mesh hash together.

**Measure** starts 6 then 8 ranks in fresh directories with 50 iterations each.
A failed trial stops the pair. **Solve** requires the Coordinator's explicit
--window allocation and defaults to 6 ranks. One rank adds
`--mca osc pt2pt` per the [earlier start](../su2-section-mesh/run.sh#L52-L59).
All ranks use one thread. The runner takes exclusive SOLVER-BUSY files in
the primary and current checkout's .tmp-cfd and checks JOIN-HOLD,
JOIN-PENDING, ownership and visible solver or MPI processes again before
each start. An unavailable shared directory fails closed. These checks
cover cooperating jobs and visible WSL processes. Other guests and host
jobs can evade them. The Coordinator still controls the idle window.

The runner cannot see the host. When other work runs there, add
`--host-load "what runs"` to measure or solve: the records then say
`timing_valid: false`.

Read the printed scratch name under `/var/tmp/cfdw-xs-r1`. Each ranks-N
directory contains wing.cfg and run.json plus any SU2 history.csv and restart.
Keep large files there. A nonzero runner exit requires inspection. The JSON
separates completion from the offline decision. Check version, angle, SA mode,
row count and the two timing and memory fields before estimating time.

Every line that the solver and its launcher print is kept in `solver.log` of
that folder, without folders, computer name and user name. A failed start also
puts its last 20 lines into run.json. So the text of an error is not lost.

### Solver-free rehearsal

Python 3.15.3 ran 17 checks in [selftest.py](selftest.py) on 2027-01-01. All passed.
The inspect command above read the actual Tapered file with SHA-256
`cfd47fd0425cab2763650d0872b22b37e715a8e5ff1e1ccec42d87f897186a20`.
It yielded 5,962,980 nodes and 6,202,868 cells, comprising 5,780,439 hexes,
127,797 pyramids, 292,378 tetrahedra and 2,254 prisms. The maximum wall y
was 0.44158804331639234 m. The [r2 census](../su2-wing-mesh/README.md#L274-L299)
provides the independent counts. The simulated timing and process fixtures
produce no saved benchmark records. WSL launch, MPI behavior, solver output
and the memory sampler were first seen in the live run below.

## The first 50 iterations, 2027-01-01

Mesh of the product's run 5de4c923 (the example, 7 m/s, 3 degrees), converted
by [wing.py](../su2-wing-mesh/wing.py): 4,921,918 nodes, 5,036,075 elements,
SHA-256 `72209c4cd1847f1e6c484f9e12ddb0f513aa62d969df747f8a19a78f155db25e`.
SU2 8.5.0 of stage 0. Files: [runs/2027-01-01](runs/2027-01-01/ranks-6/run.json).

**The run was made beside the builds of other work, at nice 19 inside Linux only.
Its times count for nothing and are measured again on a quiet machine.** The
records say `idle: true`, as measured in the Linux system, and
`timing_valid: false` with the reason: the runner sees the Linux system alone
and not Windows. The two timing fields were added to the records by hand after
the run.

| | 6 ranks | 8 ranks |
|---|---|---|
| Ran to its end | yes, exit 0, 50 rows | yes, exit 0, 50 rows |
| Largest memory seen, all ranks | 31.2 GiB | 31.5 GiB |
| Residual of the pressure (log10), first and last row | -7.41, -7.91 | -7.41, -7.91 |
| Residual of the turbulence variable, first and last | -12.70, -14.03 | -12.70, -14.03 |
| CL, first and last row | 0.117, 0.362 | 0.117, 0.362 |
| CD, first and last row | 0.340, 0.423 | 0.340, 0.423 |

**What 50 rows show:** the mesh is read, the start holds, every figure is
finite. Between 6 and 8 ranks, over all 50 rows of the two history.csv, the
largest paired difference is 1.33e-8 in CL (iterations 36 to 39) and 1.62e-8
in CD (iterations 46 to 49). The pressure residual fell by half a decade and stands almost still
from row 40 on; CL still rises. `stop.py` says "forces not settled, too
short", as it must. **These forces say nothing about the wing:** the product's
run on this mesh has Cd 0.0133, and this start is at 0.42.

**Open, for M3, before any force is trusted:**

- SU2's table of mesh quality prints **-nan** for the orthogonality angle, for
  the smallest and the largest. Some control volume or edge gives no number
  there. Which one was not looked for. It did not reach the residuals in 50 rows.
- SU2 adds up 38.318 m³ (6 ranks) and 38.316 (8 ranks) where the mesh has
  38.186, 0.35 % more. It sums absolute part volumes
  ([r2](../su2-wing-mesh/README.md)), so folded parts count twice; that this
  is the whole reason is Inferred. The excess also depends on the number of
  ranks, and why is not explained.
- The published conversion receipt
  ([r2](../su2-wing-mesh/README.md#full-tapered-result)) covers the Tapered wing
  and not this example. The example's volume is not established by it.
- The largest sub-volume ratio is 484,603 and the largest aspect ratio 7,799.
- SU2 turned the boundary faces round itself (about 172,000). Nothing was asked of us.

**Memory for the plan:** the largest sampled sum of memory over the ranks was
31.5 GiB (about 6.7 KiB for each node), so a run of this size on a computer with
16 GB is not expected to fit; it was not tried. Shared pages count once for each
rank in that sum.

## Configuration and axes

[wing.cfg.in](wing.cfg.in) cites these source lines beside its settings.

| Key | Source |
|---|---|
| T | [Checked-in SU2 8.5.0 configuration template](../win-naca/sources/su2-config-template-v8.5.0.cfg) |
| S | [Earlier incompressible section settings](../su2-section-mesh/section.cfg#L24-L46) used as a starting choice for numerics and output |
| O | [OpenFoamCaseEmitter.cs](../../../src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs#L363-L377) |
| M | [TypedCaseModel.cs](../../../src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs#L84-L105) |
| W | [DisciplinePresets.cs](../../../src/CfdWorkbench.Core/DisciplinePresets.cs#L74-L82) |

**Water and SA.** W gives ρ = 1026.021 kg/m³ and ν = 1.1892×10⁻⁶ m²/s.
Use μ = ρν = 0.0012201441732 Pa·s. [O87](../../../src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs#L87)
sets ν̃∞ = ViscosityRatio × ν. M87 sets 3, giving 3.5676×10⁻⁶ m²/s.
O92,142,665–672 select SA and zero wall ν̃. M88 is fully turbulent.
The [OpenFOAM source trace](../../plans/su2-next-sessions.md#L79-L80)
locates the disabled ft2 default in SpalartAllmarasBase.C lines 288–296.

In [SU2 v8.5.0 option_structure.hpp](https://github.com/su2code/SU2/blob/v8.5.0/Common/include/option_structure.hpp#L1155-L1210)
SA_Options_Map distinguishes NONE from WITHFT2. The flag starts false
(line 1172) and ParseSAOptions assigns it by presence of the FT2 option
(line 1209). **SA_OPTIONS= NONE therefore omits ft2.** BCM is also absent.
[CConfig.cpp](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/CConfig.cpp#L1448)
binds FREESTREAM_NU_FACTOR and [CTurbSASolver.cpp](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/solvers/CTurbSASolver.cpp#L110-L120)
multiplies it by μ/ρ. The prescribed ratio refers to the transported variable.
The runner requires the banner `Turbulence model: Spalart-Allmaras-noft2`.
Its wording is read from the pinned source: `Common/src/CConfig.cpp` lines
6400 to 6420 print the name, then `-noft2` whenever FT2 is not asked for, and
further words only for the other options. The section run of 31 December
printed the same line.

**Walls.** Neither side uses a wall function. The product's default case is
wall-resolved and sets the turbulent viscosity at the wing to zero
([BuildNutField](../../../src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs#L705-L719));
the SU2 settings name no MARKER_WALL_FUNCTIONS.

**Area.** [Example geometry](../../../src/CfdWorkbench.Desktop/Assets/example.foil#L4-L12)
has half-span 0.45 m and constant chord 0.12 m. Full planform is 0.108 m².
[ReferenceQuantities.cs lines 11–14](../../../src/CfdWorkbench.Analysis/ReferenceQuantities.cs#L11-L14)
supply full area and mean chord. M105 halves SRef once for O377. Thus
REF_AREA = 0.054 m² and REF_LENGTH = 0.12 m for the example. For another
wing supply its own full SRef and mean chord. Entering OpenFOAM Aref here
would halve twice. The wetted marker area is a different quantity.
For mirrored loading the full wing doubles both lift or drag force and
planform. Their ratios stay unchanged. The same cancellation holds for pitch.

**Signs.** O368–377 and [M145–163](../../../src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs#L145-L163)
give the origin and axes. Write c = cos 3°, s = sin 3°. In 3D
[CConfig.cpp, incompressible angle initialization](https://github.com/su2code/SU2/blob/v8.5.0/Common/src/CConfig.cpp#L3720-L3745)
uses atan(Uz/Ux) and atan(Uy/Ux). U = 7(c,0,s) gives +3° and zero sideslip.
[CIncEulerSolver::SetReferenceValues](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/solvers/CIncEulerSolver.cpp#L930-L965)
uses the initial state for INITIAL_VALUES. In SI let Q = ½ρ7² Aref.
The 3D pressure and viscous projections in
[CFVMFlowSolverBase.inl](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/include/solvers/CFVMFlowSolverBase.inl)
use the same expressions for InvCoeff and ViscCoeff at zero sideslip.

- CD = (Fx c + Fz s)/Q along the incident velocity.
- CL = (−Fx s + Fz c)/Q positive toward +z at zero incidence.
- CMy = (z Fx − x Fz)/(Q CRef) about +y, by the y component of r × F. Apply per load and sum. Positive upward force aft of the origin gives negative pitch. No section-axis remap applies.

The synthetic test places F = (2,5,11) N at (0.3,0.1,0.2) m.
Drag and lift are positive and pitch is −2.9 N·m. It checks the rendered
velocity, origin, area and reference length against independent projections.
[CFlowOutput.cpp](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/output/CFlowOutput.cpp)
maps DRAG, LIFT and MOMENT_Y to CD, CL and CMy in AERO_COEFF.

**Differences.** [O499–510,533](../../../src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs#L499-L533)
use cell-centred bounded linear upwind velocity, cellLimited Gauss gradients,
upwind ν̃ and SIMPLE. SU2 uses nodal FDS with MUSCL and Venkatakrishnan
limiting, first-order scalar upwind SA and implicit artificial compressibility
for the flow. Its MARKER_FAR differs from O682–696 freestreamVelocity and
freestreamPressure. SA vorticity limiting and viscous corrections also differ.
[Wall-distance and scheme evidence](../../plans/su2-next-sessions.md#L84-L109)
places SU2 y+ at the first off-wall node. **About twice** the product's
cell-centre y+ is an inference for the same wall stress and a midpoint centre.
This run makes no wall-resolution measurement.

## What one record means

One JSON object describes one attempted MPI launch. Use processor model,
architecture, WSL memory, solver binary SHA-256 and stage source pin to
group observations. The binary banner supplies the version. Mesh SHA-256
covers the exact input bytes. Cell counts refer to converted elements.
Unknowns stay null. No per-computer estimate is made here.

| Field | Meaning and limits |
|---|---|
| conversion_s | One shared r2 conversion duration for the pair. Count it once. Null for reused input. |
| partition_s, preprocess_s | Partition is internal and unavailable separately. SU2 preprocessing includes other work. |
| solve_s, wall_s | [CDriver.cpp](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/drivers/CDriver.cpp) Compute Time from WRT_PERFORMANCE when present, and elapsed MPI wall time including startup and output. |
| median_iteration_s, iteration_sum_s | Median and sum of positive Time(sec) samples, including the first. [COutput.cpp](https://github.com/su2code/SU2/blob/v8.5.0/SU2_CFD/src/output/COutput.cpp) assigns ITER_TIME from consecutive clock reads after the first. Request the individual field because WALL_TIME also emits a running average under the same heading. |
| peak_rss_kib | Largest sampled sum of VmRSS across all requested SU2_CFD ranks, sampled about every 250 ms. Shared pages count per rank. Short peaks can be missed. |
| idle | At least 95% guest CPU idle ticks over two seconds before launch. An operational screen, with no host-wide guarantee. |
| timing_valid, timing_invalid_reason | False, with the reason, when --host-load was given or the guest was not idle. No time of such a record counts. Null means unknown, never valid. |
| start, status, result | Cold solver state, process and evidence completion, then the force statistic. File cache may be warm for the second launch. |

Fifty iterations characterize startup cost and early iteration rate only.
They cannot establish convergence, final forces, steady-state throughput,
a scaling law or a grid error. For eligible comparisons use only these forms.

- “second opinion on the same nodes, with N cells split; grid uncertainty not quantified”
- “difference between two solvers on the same nodes, with N cells split: x %; not an error of either”

The two solvers do not have the same mesh. The nodes are the same; the
irregular cells and some of their neighbours are split for SU2, and SU2 puts its unknowns at the nodes
where OpenFOAM has them in the cells. N is stated each time. For Tapered,
OpenFOAM has 5,855,376 cells and SU2 6,202,868 elements, with N = 72,683:
33,875 irregular cells and the neighbours that are split with them.


State the coefficient and denominator with x. For a nonzero product reference
use 100 × |SU2 − OpenFOAM| / |OpenFOAM|. Leave a zero-denominator percentage unknown.

## Read by others

The CFD numerical lens (Claude Opus) read the branch at 7800f507c on
2027-01-01: pass with conditions. Changed for it: the wording for two solvers
on the same nodes, "forces settled" in place of "converged", the kept log, the
source of the banner, the sentence on walls, and three plants for a damaged
finished mesh file in [su2-wing-mesh](../su2-wing-mesh/selftest.py).
