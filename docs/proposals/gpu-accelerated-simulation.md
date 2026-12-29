---
id: proposal-gpu-accelerated-simulation
title: "When to use SU2 or OpenFOAM, and whether GPU offload saves time"
type: doc
status: proposed
owner: "@timianmalloo"
phase: proposal — /create-proposal (exploratory, not an accepted specification)
tags: [proposal, gpu, cuda, nvidia, openfoam, petsc4foam, amgx, wsl2, arm64, performance, offload, sweep, verification]
links:
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: relates-to }
  - { to: proof-wsl-area5-build, rel: depends-on }
  - { to: proof-fr057-structured-wing, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: depends-on }
  - { to: proof-desktop-native-crash, rel: relates-to }
  - { to: proposal-solve-sweeps-and-optimization, rel: relates-to }
  - { to: coordination-cli-solver-e2e, rel: relates-to }
  - { to: kb-hw-simulation-openfoam-su2-interop, rel: relates-to }
review-by: "2027-06-15"
summary: >-
  Choose the physics and acceptance test first. Compare full elapsed time for interchangeable routes on the
  current device. Use separate budgets for isolated wing optimization, assembly checks and free-surface validation.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
  - { by: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, on: 2026-12-29, reason: "Amendment 1: the type allowlist and the surface write cadence follow Ruling 363 and cfd-studio section 9." }
---

# When to use SU2 or OpenFOAM, and whether GPU offload saves time

> **Proposal, revised 16 December 2026.** See the [selection specification](../specs/solver-time.md)
> for the separate qualification workflow. ADR-0014 still governs Studio. The original exploration below
> records hypotheses from before the x64 campaign. The current machine must be probed even on ARM64.

## Measured answer on the x64 laptop

**Verified, 16 December 2026.** Intel Core Ultra 9 275HX, RTX 5090 Laptop GPU, driver 591.91,
WSL2, OpenFOAM ESI v2512 build _bd2b6720-20260127, PETSc 3.26.0 and SU2 8.6.0.
One host compute thread, steady incompressible laminar cylinder at Re ≈10.007. Seconds below are
medians of five interleaved runs, each with fresh inputs, after a separate warm-up. They include
staging, mesh, solver startup, solve, output and acceptance. Installation and the GPU traces are separate.

| Cells | SU2 CPU | SU2 CUDA | OpenFOAM native CPU | OpenFOAM PETSc CPU | OpenFOAM PETSc CUDA | Fastest accepted |
|---:|---:|---:|---:|---:|---:|---|
| 2,048 | **0.407** | 1.412 | 0.587 | 1.204 | 5.404 | SU2 CPU |
| 8,192 | 7.816 | 8.090 | **4.141** | 6.746 | 25.341 | OpenFOAM native CPU |
| 32,768 | 295.625 | 107.416 | **53.784** | 108.940 | 177.159 | OpenFOAM native CPU |

At 32,768 cells CUDA made this SU2 calculation 2.75× faster than SU2 CPU. OpenFOAM's native CPU
route still finished in about half the SU2 CUDA time. At 8,192 the SU2 CPU and GPU ranges overlap.
There is no defensible within-SU2 win there. For the PETSc pressure comparison, GPU offload lost at
all three sizes. Counts of cells and solver iterations alone could not have made these decisions.

**When to use these results.** If a task requires SU2 direct physics, compare the compatible SU2 routes.
If either solver can meet the same acceptance contract, compare the full eligible set. Only apply the
numbers above to the tested family and configuration. The solver changed between 2,048 and 8,192 cells,
but the exact crossover is unknown. A 16-rank turbulent wing needs a separate comparison.
See [the measurements and limitations](../proof/gpu-solver-time/receipt.md) and
[local replay instructions](../proof/gpu-solver-time/setup.md).

### Workbench root-section result

**Verified with product acceptance checks.** On the same Intel Core Ultra 9 275HX and RTX 5090 Laptop
GPU (driver 591.91), the 75,078-cell, one-rank root section at 3° and 7 m/s in 15 °C salt water produced
the following medians across five fresh runs per route. The section uses OpenFOAM v2512
_bd2b6720-20260127. Here the two PETSc arms use smoothed aggregation multigrid, unlike the cylinder.

| Native CPU GAMG | PETSc CG + GAMG CPU | PETSc CG + GAMG CUDA |
|---:|---:|---:|
| **346.114 s** | 636.800 s | 531.646 s |

For this task, **retain native OpenFOAM**. CUDA improved the PETSc median by 16.5% but took 53.6%
longer than native. Both alternatives agreed with the native lift and drag within the declared numerical
bands. This is a single section and one mesh. There is no comparable SU2 timing for this production
section, and the full 3D wing remains unmeasured here. [Section evidence](../proof/gpu-solver-time/receipt.md)

To require SU2 output on a qualified direct case, pass `--solver su2`. For a required OpenFOAM
result pass `--solver openfoam`. Omitting the flag keeps both in the comparison. The requirement
never turns an incompatible solver into a valid one.

## Which job needs doing?

The shortest route is the one that delivers an **accepted answer** soonest. Equivalent solvers can compete
within a row. A fast isolated wing result cannot answer a question about a mast junction or ventilation.

| Job | Candidate and required evidence | What counts toward elapsed time |
|---|---|---|
| Steady submerged section or calibration case | Compare SU2 incompressible and OpenFOAM only at matched geometry, boundary data, Reynolds number, turbulence, transition, force reference and numerical gates. | Deck, mesh, checks, process startup, iterations to convergence, output, parsing and acceptance. |
| Many design variables on an isolated wing | Consider SU2 with FFD and discrete adjoints after validating derivatives for every active objective and constraint. Keep the existing primal sweep as a comparator where it answers the same question. | Include all operating points, lift trim, restarts, linearizations, adjoints, mesh deformation, failed steps and CAD reconstruction. |
| Peak carving load with deformation | A separate coupled static fluid–structure study needs structural properties, load transfer, consistent supports and converged interface residuals. | Count both solvers at each coupling step and the deformed-geometry recheck. |
| Submerged assembly, interference and trim | OpenFOAM is the candidate for a remeshed assembly. Verify wall resolution, junctions and moments with the same origin, axes and reference area as the isolated wing. | Count CAD assembly, mesh retries, the full sweep, extraction and uncertainty checks. |
| Mast ventilation near the surface | A separate transient air/water calculation with OpenFOAM interIsoFoam needs a validated free-surface setup. | Count the physical time to develop the flow and a converged observation window, including interface output. |

**Break-even for a campaign (inferred model).** For a fixed acceptance target, let F be one-time setup and
qualification seconds and t the measured seconds per *accepted* design, including work on rejected proposals.
For sequential designs the time is F + N × t. If SU2 costs more to prepare but saves time per design, it
wins when N exceeds (F_SU2 − F_Foam) / (t_Foam − t_SU2). A zero or negative saving cannot repay extra setup.
With parallel points, measure the actual batch wall and contention. For a two-stage campaign add CAD transfer
and the final assembly and surface checks to both alternatives that require them. Compare at the same target
quality and count the number of iterations each optimizer actually needed. An adjoint pays per independent
response and operating point. Its cost advantage over perturbing many variables can vanish with many constraints.

**Device rule for the new qualification path.** Keep the full-time distributions. Identify the fastest observed
median separately from the recommendation. Require stable separated measurements, numerical agreement and
observed hardware execution. The GPU must clear 1.20× against native CPU and the fastest applicable CPU.
That is a 16⅔% time saving. The original 20% saving below would require 1.25×. The new policy follows
[Rulings 218 and 219](../notes/rulings.md) on timing, without claiming the historical F1 case has passed.
The old ARM receipt describes an earlier setup. [The current Surface handoff](../coordination/second-machine-gpu.md)
requires a CPU path even when no NVIDIA device exists. A CPU preference is not evidence of a measured crossover.

### A two-stage hydrofoil workflow

1. **Design the clean wing.** Use half-span symmetry only for symmetric geometry, forcing and deformation.
   Derive the NURBS approximation from `Placement.Surface`. Compare pyHyp or a transfinite Gmsh O-grid on
   repeatability, wake resolution and positive cells. Target wall y+ near 0.5 and measure the distribution after
   each change. Record the water properties, chord, reference area, lift targets and weights. For the proposed
   cruising and pumping envelope, trim incidence to each specified CL within 0.25–0.65 before maximizing the
   weighted sum of CL/CD. A fixed incidence sweep does not enforce a lift target.
2. **Constrain the design.** Use an FFD box that preserves the mount and geometric continuity. Check root and
   mid-span spar clearance after skin and manufacturing allowances. Thickness alone cannot establish stiffness.
   At 22 kn (11.318 m/s), set q = ½ρU² and σ = (p_ref,abs − p_vap(T))/q. Use the same local hydrostatic reference
   in Cp and σ, with a common elevation convention. Check −Cp_min < 0.85σ at the specified load and depth,
   record the worst location and uncertainty, and recheck the true minimum after any smooth optimization surrogate.
   This pressure screen cannot certify absence of cavitation. Check tip washout under carving loads separately,
   using the full span when loads break symmetry.
3. **Verify what the optimizer differentiates.** The [SU2 v8.6.0 solver factory](https://github.com/su2code/SU2/blob/7048fd35f56d4bf52e586429d6746a36a10255f8/SU2_CFD/src/solvers/CSolverFactory.cpp#L102-L176)
   creates a transition solver for direct INC_RANS. Its discrete-adjoint INC_RANS branch omits it.
   The [configuration checks](https://github.com/su2code/SU2/blob/7048fd35f56d4bf52e586429d6746a36a10255f8/Common/src/CConfig.cpp#L3712-L3734)
   also exclude CUDA in AD. **Do not advertise SST + LM discrete gradients.** FADO can coordinate tools but cannot
   restore missing derivatives. With transition required, use direct [LM](https://su2code.github.io/docs_v7/Setup-Guide-Transition/)
   evaluations and verified finite differences or a derivative-free search. A cheaper fully turbulent SST adjoint
   is a separate, explicitly approved screening model. Compare objective and constraint directional derivatives
   against central differences over decreasing steps, including trim and mesh effects, before using gradients.
4. **Return a candidate to CAD.** Transfer a versioned geometry hash, dimensions, axes, mount interfaces,
   operating points, deformation state and constraints. Map FFD changes back to editable parameters, regenerate
   the model and check closest-point deviation including tip and root (≤10 µm under
   [ADR-0013](../adr/0013-cad-export-kernel.md)). Reject gaps or failed thickness checks. Re-evaluate the
   regenerated surface before attaching the saddle, mast foot and stabilizer.
5. **Validate the assembly.** Test cfMesh or snappyHexMesh with independent mesh gates. Earlier failures are
   documented in [ADR-0014](../adr/0014-openfoam-wsl2-windows-nvidia.md). Compare assembled and component drag at
   matched lift, and moments about a fixed reference. Follow submerged simpleFoam sweeps with selected full-span
   [interIsoFoam](https://www.openfoam.com/documentation/user-guide/a-reference/a.1-standard-solvers) runs at
   h/c = 1 and 2, documenting the depth datum and chord. Use a zero-yaw control and 3° and 5° sideslip, both signs
   where symmetry cannot be shown. Record Froude number, hydrostatics, wave reflection, interface Courant number,
   time-step and grid refinement, connected air paths from surface to wing and duration of lift loss. Ventilation
   involves entrained air. Vapor formation requires a different physical model. These studies need independent
   validation before any mold decision.

**Scope.** These are proposed engineering stages and suggested operating points. The installed binaries,
an optimizer wrapper, or a cylinder benchmark alone establish none of the wing, structural or two-phase results.

## Original GPU exploration (historical hypotheses)

- **The question.** The target laptops have high-end NVIDIA GPUs. A 3D wing run uses 16 CPU cores for 1.5 to 2.5 hours
  and the GPU does nothing. Can the GPU make runs faster, free the CPU, or run more cases at once?
- **What the repo knows.** The GPU pressure solve works and gives the same answer as the CPU path to 2e-14 in Cd. At
  14,336 cells it was 5.4 times slower than CPU GAMG. That test was small, single-rank, and used a weak preconditioner
  (CG with Jacobi). It does not tell us what happens at 4.8 M cells. **No one has measured where a wing run spends its
  time.**
- **The main finding.** The benefit depends on the device. CFD solvers are limited by memory bandwidth more than by
  arithmetic. On the ARM64 laptop (RTX Spark N1X) the CPU and the GPU share one memory system, so the GPU has little
  extra bandwidth to offer. On an x64 laptop with a discrete GPU, the GPU has its own, much faster memory. So the same
  feature may help a lot on one target and not at all on the other. (Inferred; see section 3.)
- **Recommendation.** Measure before building. First profile one wing run on the CPU (Phase 0). Then re-run the GPU
  pressure arm at the real 4.8 M-cell size with a multigrid preconditioner, on each target device (Phase 1). Wire the
  GPU arm into Studio only on a device where it saves at least 20 % of a whole run and earns the same Converged label.
  Keep a fully GPU-resident solver as a later option, opened only if the measurement shows the ceiling of option (a).
- **Not recommended now:** a lattice-Boltzmann tier, GPU for the fast tier (lattice, NeuralFoil, optimizer), and GPU
  meshing or post-processing. Each lacks evidence that the GPU would remove a real bottleneck.

## Confidence labels used here

- **Verified** — observed in a committed file, receipt or measurement; the `file:line` is given.
- **Inferred** — reasoned from verified facts or from cited literature; the model is stated.
- **Assumption** — believed but not checked; says what would confirm it and what breaks if it is false.

Literature figures are vendor or paper claims on data-centre hardware. They are **Inferred** for our laptops, never
Verified.

## 1. Problem and audience

**Who:** the designer who runs 3D wing cases, sweeps and optimizations from Studio or the CLI on a Windows laptop.

**What hurts today (Verified):**

| Fact | Value | Source |
|---|---|---|
| Ranks per wing solve | 16, fixed; a machine with fewer cores is refused | `src/CfdWorkbench.Core/CfdRun/StructuredCase.cs:19-22`, `:31-34` |
| Cells, example wing | 4,826,688 to 6,085,165 | `docs/proof/fr077-speed-range/README.md:34` |
| Time for one run | 1 h 36 min to 2 h 31 min, 901 to 987 iterations | `docs/proof/fr077-speed-range/README.md:35`, `:39` |
| Time per iteration, 11.6 M cells | 10.3 s | `src/CfdWorkbench.Core/CfdRun/StructuredCase.cs:37-38` |
| A five-speed sweep | about 8.5 hours | `docs/proposals/solve-sweeps-and-optimization.md:42` |
| An optimization's 3D check | 9 runs, about 15 hours | `docs/proposals/solve-sweeps-and-optimization.md:43` |
| Runs at once | 1; two would share the same cores | `docs/proposals/solve-sweeps-and-optimization.md:61` |
| Tighter grid-study caps | "very roughly 18 hours", not spent | `docs/proof/fr057-structured-wing/README.md:124-125` |
| GPU arm in Studio | refused: "not connected to Studio yet" | `src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:42-43` |
| Decision for this goal | keep the refusal (Ruling 333, D3) | `docs/coordination/cli-solver-e2e.md:202`, `:208` |

The hours pile up in sweeps and optimizations, not in single runs. So "maximally utilize the GPU" can mean three
different things, and they lead to different designs:

1. **Speed** — one run finishes sooner.
2. **Offload** — the run moves off the CPU, so the CPU stays free for the app, the fast tier, or a second run.
3. **Throughput** — more runs finish per night (a sweep or an optimization check).

## 2. Where the time goes today

**The measurement does not exist.** No committed proof splits a 3D wing iteration into its parts. What is known:

| Fact | Label | Source |
|---|---|---|
| The solver is `simpleFoam`, steady, double precision (`linuxARM64GccDPInt32Opt`) | Verified | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:322`; `docs/proof/wsl-area5-build/README.md:141` |
| Pressure: GAMG with Gauss-Seidel smoothing, `relTol 0.01` | Verified | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:504` |
| Velocity and turbulence: `smoothSolver` with Gauss-Seidel | Verified | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:494-496`, `:505` |
| Two non-orthogonal correctors, so the pressure equation is solved more than once per iteration | Verified | `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs:509` |
| An earlier AR 8 wing log: GAMG took 7 then 3 iterations for p; U and nuTilda took 3 each | Verified for that run only | `docs/proof/spike-03/receipts/20261003T224952Z-spike03r2-m2c-ar8/simpleFoam.head-tail.txt:76-82` |
| In that log `ExecutionTime` (800 s) trails `ClockTime` (928 s) by about 14 % | Verified for that run only | same file, `:83` |
| Time per iteration at 4.8 M cells: about 6.1 to 6.6 s (FR-077), 9.1 s (FR-057, older mesh and emitter) | Inferred (time divided by iterations; whether "Time" includes meshing is not stated) | `docs/proof/fr077-speed-range/README.md:35`, `:39`; `docs/proof/fr057-structured-wing/README.md:50`, `:53` |
| Time per iteration grows about in proportion to cells: 10.3 s at 11.6 M against about 6.4 s at 4.8 M | Inferred | as above |

**What the gap means.** Whether a run is bound by the pressure solve, by matrix assembly and the other equations, by
memory bandwidth, or by MPI between 16 ranks is **not known**. The ClockTime-ExecutionTime gap hints at waiting (I/O
or MPI) but one older log cannot settle it. Every speed-up figure below is therefore a model, not a forecast.

**What to measure (Phase 0, no product code):**

1. OpenFOAM's built-in profiling on one FR-077 example case (`profiling { active true; }` in `controlDict`): time per
   equation (p, U, nuTilda), assembly versus linear solve, and write time. Assumption: v2512 supports this block as
   earlier OpenFOAM.com releases do; confirm by reading the v2512 `controlDict` documentation before the run.
2. The share of `ClockTime` that is not `ExecutionTime` (waiting), on the same run.
3. Memory bandwidth of the machine, CPU side (a STREAM-style triad inside the distro), and the bandwidth the 16 ranks
   actually use. This tells us whether the CPU path is already memory-bound.
4. The same run at 8 and 12 ranks, to see whether 16 ranks still scale or are already limited by memory or MPI.

## 3. Constraints

### 3.1 Targets and hardware

| Constraint | Label | Evidence |
|---|---|---|
| Targets are Windows x64 and Windows ARM64 only | Verified | `AGENTS.md` (Ruling 310 D1); `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:31` |
| CUDA reaches the solver through WSL2; only the Windows driver is installed, no Linux driver in the distro | Verified | `docs/proof/wsl-area5-build/README.md:44`; [NVIDIA CUDA on WSL guide](https://docs.nvidia.com/cuda/wsl-user-guide/index.html) |
| ARM64 CUDA works: CUDA 13.2 from NVIDIA's `sbsa` repository, PETSc 3.26 built for `sm_121`, `make check` passed with a CUDA test | Verified | `docs/proof/wsl-area5-build/README.md:45`; `docs/proof/wsl-area5-build/preflight-receipt.json:28` |
| The ARM64 laptop GPU: RTX Spark N1X, 6144-core Blackwell, compute capability 12.1, driver 617.42, 64,000 MiB | Verified | `docs/proof/wsl-area5-build/README.md:63` |
| On the N1X the 64,000 MiB is memory shared with the CPU, not separate VRAM | Inferred (the size equals system memory; GB10-class parts use one LPDDR5X pool) | [DGX Spark hardware](https://docs.nvidia.com/dgx/dgx-spark/hardware.html) |
| That pool's bandwidth is about 273 GB/s on DGX Spark (GB10), measured by users at about 205 GB/s; RTX Spark laptops are reported to use faster LPDDR5X | Inferred for N1X | [DGX Spark hardware](https://docs.nvidia.com/dgx/dgx-spark/hardware.html); [forum measurement](https://forums.developer.nvidia.com/t/the-ddr-bandwidth-is-significantly-lower-than-the-claimed-273gb-s/363238); [forum: RTX Spark memory](https://forums.developer.nvidia.com/t/dgx-spark-vs-rtx-spark/372316/12.md) |
| An x64 laptop with a discrete NVIDIA GPU has its own GDDR memory, several times faster than the CPU's DDR5 | Assumption: true of current discrete laptop GPUs; confirm per target model. If false, the x64 case looks like the N1X case. | — |
| The earlier x64 machine had an RTX 3080 Ti Laptop GPU | Verified (historical) | `docs/coordination/openfoam-gpu-status-r220.md:30` |

**Why bandwidth decides it (Inferred).** A sparse solve reads each matrix entry once per multiply and does about two
floating-point operations with it. Speed is set by bytes per second, not by FLOPs. A GPU wins when it can read memory
much faster than the CPU cores together. On the N1X both read the same pool. The 12.5x speed-up the repo measured
(`docs/proof/wsl-area5-build/README.md:46`) compares the GPU with **one** CPU core running one thread
(`docs/proof/wsl-area5-build/README.md:120`), not with 16 ranks. Sixteen ranks can draw much more of the shared bus than
one core, so the gap shrinks. How much it shrinks is the Phase 0 bandwidth measurement.

### 3.2 Precision

| Constraint | Label | Evidence |
|---|---|---|
| Consumer NVIDIA GPUs run FP64 at 1/64 of FP32 (RTX 5090: about 1.6 TFLOPS FP64) | Verified from spec sources, not on our hardware | [TechPowerUp RTX 5090](https://www.techpowerup.com/gpu-specs/geforce-rtx-5090.c4216) |
| N1X FP64 rate | Not recorded. Assumption: same 1/64 class as other consumer Blackwell parts. | — |
| OpenFOAM here is a double-precision build | Verified | `docs/proof/wsl-area5-build/README.md:141` |
| OpenFOAM's mixed mode (SPDP) keeps only the linear solvers in double; single precision alone "generally only works for simple cases" | Verified from vendor notes | [OpenFOAM v1906 numerics](https://www.openfoam.com/releases/openfoam-v1906/numerics.php); [Brogi et al. 2022](https://arxiv.org/abs/2209.06105) |

**Reading (Inferred).** Because the sparse solve is bandwidth-bound, the 1/64 FP64 rate is not the first limit for a
pressure solve. It matters for compute-heavy kernels (flux and gradient evaluation) in a fully GPU-resident solver.
Dropping to single precision to win speed would change the numbers and would need its own verification; this proposal
does not recommend it.

### 3.3 Memory per case

| Item | Estimate | Label |
|---|---|---|
| Pressure matrix only, 4.83 M cells, hex mesh (about 7 entries a row, 12 bytes an entry) | about 0.4 GB, about 1 GB with the multigrid levels and vectors | Inferred |
| Fully GPU-resident RANS, double precision | 1.5 to 2 GB per million cells (Ansys guidance for its own solver) | Inferred for us; [Ansys Fluent GPU](https://ansys.com/blog/unleashing-the-full-power-of-gpus-for-ansys-fluent) |
| So: example wing (4.8 M) and grid-study fine level (11.6 M) | about 7 to 10 GB and 17 to 23 GB | Inferred |
| Measured peak memory of the 14,336-cell GPU arm | 548,524 KiB, against 102,760 KiB for CPU GAMG | Verified, `docs/proof/wsl-area5-build/README.md:154` |

A pressure-only offload fits any current laptop GPU. A fully resident solve of the fine grid may not fit a discrete
laptop GPU, but would fit the N1X's shared 64 GB (at the cost of the memory the rest of the machine uses).

### 3.4 Toolchain and pinning

| Constraint | Label | Evidence |
|---|---|---|
| Pinned: CUDA 13.2, PETSc 3.26.0 `--with-cuda-arch=121`, petsc4Foam `cb1badc4`, driver 617.42 | Verified | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:50-51`, `:62-63`; `docs/proof/wsl-area5-build/README.md:63`, `:143` |
| The PETSc build targets `sm_121` only, so an x64 laptop with another GPU needs its own build (and its own amd64 distro) | Inferred from the build flag | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:51` |
| Wiring the GPU arm changes the launch environment and the dictionary lint allow-list, and needs its own security note | Verified | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:95-97` |
| The arm that ran is read from the solver log, never from the configuration | Verified (rule) | `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:52-53` |
| The Windows driver is shared with the desktop; a driver update can change the GPU path under a pinned toolchain | Assumption: true for any WSL2 CUDA setup. Confirm with a driver-version check in the run record. | — |
| WSL2 does not support every `nvidia-smi` query (GPU utilization, active process) | Verified from vendor guide | [NVIDIA CUDA on WSL guide](https://docs.nvidia.com/cuda/wsl-user-guide/index.html) |

### 3.5 Verification standard

A GPU result earns its labels the same way a CPU result does. It is never assumed equal to the CPU result.

- **Converged** is judged by the run's own stop rule and window, as today (`docs/proof/fr057-structured-wing/README.md:50-52`).
- **Grid uncertainty** comes from a grid study on the same arm. The FR-074 study ran on CPU GAMG
  (`docs/proof/fr057-structured-wing/README.md:96-125`), so a GPU run cannot borrow its +/- 3.7 %.
- **Arms drift apart before convergence.** At 200 iterations on 14,336 cells, CPU GAMG gave Cd 0.0186461 and the PETSc
  arms 0.0184532, a 1.0 % gap (`docs/proof/wsl-area5-build/README.md:152-154`). The PETSc CPU and GPU arms agreed to
  2e-14. So the solver choice, not the device, moved the number; equivalence must be judged at convergence.
- **Bitwise repeatability is not expected** on a GPU (parallel reductions change summation order). Equivalence needs a
  tolerance, not a hash. (Inferred.)
- The earlier F1 benchmark contract already demanded at least 1.20x over native GAMG plus convergence, field, force,
  determinism, power and y+ checks (`docs/coordination/openfoam-gpu-status-r220.md:45`). This proposal reuses it.

### 3.6 In-process GPU risk

The Desktop app's only GPU crash (0xC0000374) happened with the NVIDIA ARM64 driver and ANGLE loaded
(`docs/proof/desktop-native-crash/README.md:64`). Its root cause was a SkiaSharp wrapper freed during a native call,
not the driver (`docs/lessons/defect-classes.md:2999`). The lesson that carries over: native GPU code inside the app
process widens the crash surface and the crash is hard to see (`docs/lessons/defect-classes.md:2995`). Keeping GPU
compute in the WSL2 solver process, as ADR-0014 does, keeps that risk out of the app. (Inferred.)

## 4. The options

### (a) GPU for the pressure equation only — the existing petsc4Foam arm

**What exists (Verified).** petsc4Foam is built and loads; `solver petsc` with `mat_type aijcusparse` runs 100 % of the
linear-solve FLOPs on the GPU (`docs/adr/0014-openfoam-wsl2-windows-nvidia.md:50-51`;
`docs/proof/wsl-area5-build/README.md:50`). The CLI parses `--arm gpu`
(`src/CfdWorkbench.Core/Studio/StudioSlashCommandParser.cs:436-438`) and SimReq accepts `gpu_petsc4foam`
(`src/CfdWorkbench.Core/Studio/SimReqParser.cs:76`), but Studio refuses it
(`src/CfdWorkbench.Analysis/Studio/StudioSolvePlan.cs:42-43`).

**Why it lost at 14,336 cells (Verified figures, Inferred reasons):**

| Arm | Pressure solver | Wall, 200 iterations |
|---|---|---|
| Native CPU | GAMG | 5.18 s |
| PETSc CPU | CG + Jacobi | 17.22 s |
| PETSc GPU | CG + Jacobi on `aijcusparse` | 27.77 s |

Source: `docs/proof/wsl-area5-build/README.md:152-154`.

1. **The preconditioner, not the GPU, cost the most.** On the same CPU, swapping GAMG for CG + Jacobi made the run 3.3
   times slower (17.22 s against 5.18 s). The GPU arm inherited that handicap.
2. **The case was too small.** At 14,336 cells each kernel does little work; the receipt blames about 416 small
   `MatMult` launches per iteration plus host-device copies (`docs/proof/wsl-area5-build/README.md:156`).
3. **Every iteration copies the matrix to the GPU and the answer back**, because OpenFOAM assembles on the CPU. The
   literature names this the main limit of pressure-only offload ([arXiv 2403.07882](https://arxiv.org/abs/2403.07882)).
4. **It was one rank.** The production case runs 16 ranks; how 16 ranks share one GPU was never tested.

**Does it plausibly win at 4.8 M cells? (Inferred.)**

- *For:* kernels are 300 times larger, so launch overhead shrinks. NVIDIA reports AmgX solving the pressure equation
  about 7x faster on a V100 than GAMG-PCG on 40 CPU cores at 8 M cells
  ([NVIDIA, OpenFOAM Conference](https://www.esi-group.com/sites/default/files/resource/other/1672/8th_OpenFOAM_Conference_NVIDIA_Posey.pdf)),
  and up to 9x on an A100
  ([NVIDIA 2021 abstract](https://www.esi-group.com/sites/default/files/resource/other/2611/OpenFOAM_Conference_2021_Abstract_Martineau_NVIDIA.pdf)).
  These are vendor figures on data-centre GPUs with fast memory.
- *Against:* whole-run gains are much smaller than pressure-solve gains. An industrial study found hybrid offload has
  "no or only limited advantages" except in cases dominated by pressure solving
  ([Performance evaluation of GPU-accelerated OpenFOAM for industrial CFD](https://oa.tib.eu/renate/handle/123456789/32594)).
  An older AmgX study reports 2x on the linear solve but about 10 % on total time (same NVIDIA search set). On the N1X
  the bandwidth argument (3.1) caps the pressure-solve gain against 16 ranks.
- *The ceiling is Amdahl's law.* If the pressure solve is a fraction `p` of a run and the GPU makes it `s` times faster,
  the run speeds up by `1 / ((1 - p) + p / s)`. With `p = 0.5` the run can never be more than 2x faster; with `p = 0.5`
  and `s = 5` it is 1.67x; with `p = 0.3` and `s = 5` it is 1.32x. Phase 0 measures `p`.
- **Fair next test:** a multigrid preconditioner on the GPU (PETSc GAMG on `aijcusparse`, or AmgX through PETSc),
  not Jacobi. Assumption: PETSc 3.26 offers both on CUDA; confirm from the PETSc 3.26 manual before the run.

**Offload value:** low. The 16 CPU ranks still assemble every equation and solve U and nuTilda, so the CPU stays busy.

### (b) A fully GPU-resident solver

The whole SIMPLE loop runs on the GPU; the CPU only launches it.

| Candidate | State | Label |
|---|---|---|
| OpenFOAM v2512 as installed | CPU-linked; source shows only a partial, conditional expression offload | Verified, `docs/coordination/openfoam-gpu-status-r220.md:33-35` |
| RapidCFD, amgx4Foam | rejected for F1 scope | Verified, `docs/coordination/openfoam-gpu-status-r220.md:35` |
| SPUMA (full GPU port of OpenFOAM, NVIDIA and AMD) | one A100 equivalent to 200-300 Sapphire Rapids cores above 10 M cells a GPU; up to 82 % less energy; code licence and availability not stated on the abstract page | Inferred, [arXiv 2512.22215](https://arxiv.org/abs/2512.22215) |
| OpenFOAM Ginkgo Layer (OGL) | pressure offload with matrix repartitioning, so many CPU ranks feed fewer GPUs | Inferred, [arXiv 2510.08536](https://arxiv.org/abs/2510.08536) |
| SU2 | CUDA only for the FGMRES linear solver (v8.3.0), described by a maintainer as experimental; users report it slower than CPU. SU2 is also refused as a backend here. | Inferred, [SU2 v8.3.0 notes](https://newreleases.io/project/github/su2code/SU2/release/v8.3.0), [CFD Online thread](https://www.cfd-online.com/Forums/su2/263161-gpu-acceleration.html); Verified refusal `docs/adr/0014-openfoam-wsl2-windows-nvidia.md:55-56` |
| Commercial GPU-native codes (Ansys Fluent native GPU, and others) | Fluent reports 8.3x on one A100 against 32 Xeon cores for 0.5-7 M cells | Inferred, [Ansys blog](https://ansys.com/blog/unleashing-the-full-power-of-gpus-for-ansys-fluent) |

**Benefit (Inferred).** This is the only option that delivers real **offload**: the CPU becomes free while the GPU
solves. On a discrete x64 GPU a gain of several times over 16 ranks is plausible from the vendor figures, scaled down
for laptop GPUs. On the N1X the shared bus again caps the gain; 1 to 2x is a reasonable guess until measured.

**Cost (Inferred).** A new solver is a new backend. It needs its own case emitter, licence review, security note,
packaging into the distro, and a full verification campaign: the FR-057 checks, a new grid study, and cross-arm
equivalence. Commercial codes cannot be shipped or started on the user's behalf without a licence (Assumption: true for
any per-seat commercial solver; confirm per vendor). This is a large step, worth it only if Phase 1 shows option (a)
is capped by Amdahl.

### (c) Lattice-Boltzmann or another GPU-native method as a fast, lower-fidelity tier

- **For:** LBM codes are built for GPUs. FluidX3D needs about 55 bytes per cell with FP16 storage, so tens of millions
  of cells fit on one laptop GPU ([FluidX3D README](https://github.com/ProjectPhysX/FluidX3D/blob/master/README.md);
  [Lehmann et al.](https://arxiv.org/abs/2112.08926)).
- **Against (Inferred):** the wing's wall layer needs y+ below 1 (`docs/proof/fr077-speed-range/README.md:30`). A
  uniform or octree LBM grid would need far more cells to reach that, or a wall model that the current gates do not
  cover. The result would be a different method with a different error, so it cannot carry the Converged and
  grid-uncertainty labels of the RANS tier. FluidX3D is described as free for non-commercial use only (Assumption from
  mirror pages; confirm in the upstream licence). The product already has a fast tier (the lattice method and
  NeuralFoil), so a third method adds a tier to keep consistent without a clear gap to fill.
- **Verdict:** not recommended.

### (d) GPU for the fast tier

| Part | Size today | Label |
|---|---|---|
| Vortex lattice | default 64 strips a half-span by 4 chord panels (`src/CfdWorkbench.Analysis/Settings.cs:33-34`); one dense LU solve with partial pivoting (`src/CfdWorkbench.Analysis/VortexLattice.cs:440-445`) | Verified |
| That dense solve | about 512 unknowns, so about 10^8 operations: milliseconds on one CPU core | Inferred |
| NeuralFoil | NeuralFoil 0.3.2 xxxlarge, 7 layers, in-process, 5,717,832 bytes of weights (`src/CfdWorkbench.Analysis/NeuralFoil/NeuralFoilNetwork.cs:10`, `:55`) | Verified |
| One NeuralFoil evaluation | a few million operations; the paper reports 100-1000x speed-ups from batching on a laptop **CPU** | Inferred, [Sharpe, arXiv 2503.16323](https://arxiv.org/abs/2503.16323) |
| One lattice-method point | about 2 s | Verified as reported, `docs/proposals/solve-sweeps-and-optimization.md:70` |
| One fast optimization, 12 designs at two speeds | 174 s, beside a running 3D solve | Verified as reported, `docs/proposals/solve-sweeps-and-optimization.md:93` |

**Reading (Inferred).** A 2 s point is far slower than its dense solve or its network evaluation. So the time goes
somewhere else (the angle search, strip coupling, repeated set-up, or contention with the 3D solve), and a GPU would not
touch it. The cheap win is a CPU profile, then batching NeuralFoil calls across stations and points, then running
points in parallel on free cores. A GPU in the app process would add a native dependency and the crash class in 3.6.
**Not recommended now.** Revisit only if a profile shows a large batched dense workload.

### (e) GPU for parallelism: many cases at once

- **Many small cases on one GPU** needs a batched solver. OpenFOAM solves one case per process, and the small-case GPU
  measurement (option a) was slower than CPU. (Inferred: no batched OpenFOAM path exists in the pinned stack.)
- **One GPU case beside one CPU case** is the realistic form. It needs option (b): only a GPU-resident solve leaves the
  CPU free for a second run. A sweep of five speeds could then run as two streams, close to halving the night if the
  two do not fight for memory. On the N1X they share the bus, so the gain is smaller. (Inferred.)
- With option (a), a second run is not possible: both runs would need the same 16 cores
  (`src/CfdWorkbench.Core/CfdRun/StructuredCase.cs:19-22`).
- **Across laptops** is the parallel proposal's job (section 6).

### (f) GPU for meshing and post-processing

- The structured wing mesh is built by the product's own C# mesher before `checkMesh`
  (`src/CfdWorkbench.Core/CfdRun/StructuredCase.cs:6-9`). Its run time is not recorded in the proofs read here.
- Streamlines (RK4) and Q-criterion vortex cores are computed in C# from harvested samples
  (`src/CfdWorkbench.Analysis/Studio/FlowArtifactExtractor.cs:66`), and the flow bundle is capped at 35 MB
  (`docs/adr/0016-paraview-free-wsl2-flow-and-skia-3d-viewport.md:16-20`). That data size is small for a CPU.
- Display already uses the GPU through Skia (ADR-0016).
- **Verdict (Inferred):** no evidence of a bottleneck. Record mesh and harvest times in Phase 0; act only if one is
  more than a few percent of a run.

## 5. The benefit model

All figures are **Inferred** unless marked. "Whole run" means wall time of one 4.8 M-cell wing case against today's 16
CPU ranks.

| Option | Speed (whole run) | Offload (CPU freed) | Throughput (sweeps) | Confidence and basis |
|---|---|---|---|---|
| (a) pressure-only, discrete x64 GPU | 1.0 to 2x | none | 1.0 to 2x | Low. Amdahl with unmeasured `p`; vendor 7-9x on pressure only |
| (a) pressure-only, N1X | 0.8 to 1.3x | none | same | Low. Shared memory bus; 14 k-cell loss Verified |
| (b) GPU-resident, discrete x64 GPU | 2 to 8x | most of the CPU | 2x or more (GPU run beside CPU run) | Low. Vendor data-centre figures scaled down; VRAM may cap the fine grid |
| (b) GPU-resident, N1X | 1 to 2x | most of the CPU | up to about 2x, less under bus contention | Low. Shared bus |
| (c) LBM tier | not comparable | n/a | n/a | Different method; cannot earn RANS labels |
| (d) fast tier on GPU | under 1.1x on the end-to-end optimization | none | none | Medium. The hot spot is not the dense solve or the network |
| (e) many small cases | below 1x per case | n/a | n/a | Medium. Small-case GPU loss Verified at 14 k cells |
| (f) meshing and post | unknown, probably small | small | small | Low. Not measured |

**What "maximally utilize" can honestly mean here:**

- **Throughput for sweeps** is where the hours are (8.5 h and 15 h studies). It is the most valuable target.
- **Offload** only comes with a GPU-resident solver (b).
- **Raw speed** of one run is capped by the pressure fraction for (a), and by memory bandwidth on the N1X for any option.

## 6. Interaction with the LAN offload proposal

A separate proposal, `docs/proposals/p2p-solver-offload.md`, is being written in parallel for sending solver runs
between laptops (x64 and ARM64). It is not designed here. GPU capability would show up there as **worker
capabilities**, for example:

- GPU present, model, compute capability, memory size, and whether that memory is shared with the CPU;
- driver version, CUDA toolkit and PETSc build target (`sm_121` today);
- the arms that worker has **qualified** by its own receipt (`cpu_gamg`, `gpu_petsc4foam`, a future GPU-resident arm);
- a measured cost figure per arm (seconds per iteration per million cells), so a scheduler can compare workers.

Two rules from this proposal carry over. The arm that ran is read from the solver log and recorded with the result
(`docs/adr/0014-openfoam-wsl2-windows-nvidia.md:52-53`). Results from different arms or devices are not pooled into one
grid study or one sweep curve until their equivalence is shown (3.5).

## 7. Alternatives and recommendation

| | A. Measure, then pressure offload per device (recommended) | B. Go straight to a GPU-resident solver | C. Stay on the CPU |
|---|---|---|---|
| What | Phase 0 profile; Phase 1 fair GPU pressure arm at 4.8 M cells on each target device; wire it only where it wins | Choose SPUMA-class or a commercial code now; build a second backend | Leave the GPU idle for the solver; spend the effort on queueing and the fast tier |
| Speed | 1 to 2x where it wins (Inferred) | 2 to 8x on discrete GPUs (Inferred) | 1x |
| Offload | none | most of the CPU | none |
| Cost | low: proof scripts, then a small wiring change ADR-0014 already anticipates | high: new backend, licence, full verification | none |
| Risk | the measurement may say "no gain", which is still an answer | large effort on unmeasured gains; licence and availability unknown | leaves a possible 2x+ on discrete GPUs unused |
| Learns | `p`, bandwidth, the real 4.8 M-cell GPU number | little before the money is spent | nothing |

**Recommendation: A**, because every other choice depends on numbers nobody has: the pressure fraction `p`, the
bandwidth the 16 ranks use, and the GPU arm's time at real size with a fair preconditioner. A is cheap and reversible,
and its result tells us whether B is worth opening. **Trade-off:** A alone does not free the CPU. If offload or a
second parallel run is what the user wants most, A is only the gate to B.

### Smallest first experiment (Phase 1, a measurement plan, not run)

Shape: a proof folder with a short note plus the script that reproduces it, like `docs/proof/wsl-preflight`.
Suggested folder: `docs/proof/gpu-pressure-4m8/`.

1. **Case.** The FR-077 example wing at 7 m/s, 4,826,688 cells (`docs/proof/fr077-speed-range/README.md:28-34`), the
   current mesh and emitter revision. Mesh once; every arm starts from the same mesh and the same initial fields.
2. **Arms.**
   - A0: native GAMG, 16 ranks (today's baseline).
   - A1: PETSc on GPU with a multigrid preconditioner (PETSc GAMG on `aijcusparse`), 1 rank.
   - A2: as A1 with 16 ranks sharing the one GPU.
   - A3 (if available in PETSc 3.26): AmgX through PETSc, 1 rank.
3. **Timing runs.** 200 iterations each, from the same start, nothing else running (the full test suite and other CFD
   runs paused). Record wall, `ExecutionTime`, `ClockTime`, peak memory, GPU memory, and the arm read from the log.
   Three repeats of A0 and the best GPU arm, to see the spread.
4. **Equivalence run.** The best GPU arm to its stop rule. It must be Converged by the same rule as A0, with Cl and Cd
   within the larger of the two runs' window half-bands (FR-057's Cd half-band was 0.000027,
   `docs/proof/fr057-structured-wing/README.md:52`).
5. **Pass rule, written before any run.** A GPU arm passes on a device if its whole-run wall time is at most 1 / 1.20
   of A0's (the F1 contract's 1.20x, `docs/coordination/openfoam-gpu-status-r220.md:45`) **and** step 4 passes.
6. **Devices.** The ARM64 N1X laptop first (the only one with a qualified distro). An x64 laptop with a discrete NVIDIA
   GPU second, which needs an amd64 distro and a PETSc build for its GPU.
7. **Cost.** About 4 x 200 iterations at 6 to 10 s is roughly 1.5 to 2.5 hours of timing, plus one 2-hour
   equivalence run, per device. (Inferred from the FR-077 times.)

Phase 0 (the profile in section 2) runs first, on one A0 case, and costs one wing run.

### Phasing

| Phase | Work | Gate to the next phase |
|---|---|---|
| 0 | Profile one CPU wing run: time per equation, waiting, bandwidth, 8/12/16-rank scaling; record mesh and harvest time | `p` and bandwidth recorded |
| 1 | The experiment above, on the N1X, then on an x64 discrete-GPU laptop | Pass rule met on at least one device |
| 2 | Wire the GPU arm per device: ADR-0014's security note (environment list, `LIBS_ALLOWED`), lift the Studio refusal on qualified devices, record the arm and device in every run, default chosen by measurement | Cross-device equivalence shown; Owner ruling replaces Ruling 333 D3 |
| 3 | Only if Phase 1 shows the Amdahl ceiling is the limit and offload is wanted: a spike on a GPU-resident solver (SPUMA availability and licence first) | Separate proposal and ruling |

## 8. Open questions for /specify

1. **Which meaning of "maximally utilize" comes first:** shorter single runs, a free CPU while solving, or more runs per
   night? This picks between options A and B.
2. **Which x64 device is the reference** for the discrete-GPU measurement, and is one available? The x64 RTX 3080 Ti
   machine is historical (`docs/coordination/openfoam-gpu-status-r220.md:30`).
3. **Minimum GPU** the product supports: compute capability, memory size, driver version. Is a device without a
   qualified GPU arm simply CPU-only?
4. **Default arm:** chosen per device by its own measurement (ADR-0014 rule), or set by the user?
5. **Is a GPU result shown with the device and arm** next to its numbers in Studio and the bundle?
6. **Power:** may a GPU run start on battery? Laptop power and thermal limits during a 2-hour run are not measured.
7. **How much machine time** may Phase 0 and Phase 1 take (about one run, then 4 to 5 hours per device)?
8. **Is a commercial or non-OSI GPU solver acceptable at all** (licence, shipping, starting it for the user)? This
   bounds option B.

### CFD verification questions (cross-device equivalence)

1. What tolerance makes a GPU run "the same" as a CPU run: the window half-band, the grid uncertainty, or a fixed
   fraction of Cd and Cl?
2. Does each arm need its own grid study before its runs carry a grid-uncertainty label, or can one study on one arm
   plus an equivalence check transfer the label?
3. Is equivalence proven per device, per GPU model, or per arm build (`sm_121` against another target)?
4. How is non-bitwise repeatability on the GPU recorded so a repeated run is not read as a changed result?
5. Do the x64 and ARM64 CPU baselines themselves agree on the wing case? Only the 400-cell cavity has been compared
   across platforms (`docs/proof/wsl-area5-build/README.md:142`).
6. Must a sweep or an optimization check use one arm for all of its points, so the curve is not mixed?

## Sources

**Repository (Verified where cited with a line).** ADR-0014, ADR-0016, `docs/proof/wsl-area5-build/README.md`,
`docs/proof/fr057-structured-wing/README.md`, `docs/proof/fr077-speed-range/README.md`,
`docs/proof/desktop-native-crash/README.md`, `docs/coordination/openfoam-gpu-status-r220.md`,
`docs/coordination/cli-solver-e2e.md`, `docs/lessons/defect-classes.md`, and the source files named in each table.

**Literature and vendors (Inferred for our hardware).**

- NVIDIA, AmgX GPU solver developments for OpenFOAM: [8th OpenFOAM Conference](https://www.esi-group.com/sites/default/files/resource/other/1672/8th_OpenFOAM_Conference_NVIDIA_Posey.pdf); [OpenFOAM Conference 2021 abstract](https://www.esi-group.com/sites/default/files/resource/other/2611/OpenFOAM_Conference_2021_Abstract_Martineau_NVIDIA.pdf)
- GPU-accelerated linear algebra for coupled solvers in OpenFOAM: [arXiv 2403.07882](https://arxiv.org/abs/2403.07882)
- Performance evaluation of GPU-accelerated OpenFOAM simulations for industrial CFD: [TIB](https://oa.tib.eu/renate/handle/123456789/32594)
- SPUMA, a GPU port of OpenFOAM: [arXiv 2512.22215](https://arxiv.org/abs/2512.22215)
- OGL matrix repartitioning: [arXiv 2510.08536](https://arxiv.org/abs/2510.08536)
- SU2 v8.3.0 release notes: [newreleases.io](https://newreleases.io/project/github/su2code/SU2/release/v8.3.0); [CFD Online thread](https://www.cfd-online.com/Forums/su2/263161-gpu-acceleration.html)
- Ansys Fluent native GPU solver: [Ansys blog](https://ansys.com/blog/unleashing-the-full-power-of-gpus-for-ansys-fluent)
- RTX 5090 FP64 rate: [TechPowerUp](https://www.techpowerup.com/gpu-specs/geforce-rtx-5090.c4216)
- DGX Spark (GB10) memory: [NVIDIA hardware overview](https://docs.nvidia.com/dgx/dgx-spark/hardware.html); [forum bandwidth measurement](https://forums.developer.nvidia.com/t/the-ddr-bandwidth-is-significantly-lower-than-the-claimed-273gb-s/363238); [forum: RTX Spark memory](https://forums.developer.nvidia.com/t/dgx-spark-vs-rtx-spark/372316/12.md)
- CUDA on WSL: [NVIDIA user guide](https://docs.nvidia.com/cuda/wsl-user-guide/index.html)
- OpenFOAM mixed precision: [v1906 numerics](https://www.openfoam.com/releases/openfoam-v1906/numerics.php); [Brogi et al.](https://arxiv.org/abs/2209.06105)
- FluidX3D and FP16 LBM: [FluidX3D README](https://github.com/ProjectPhysX/FluidX3D/blob/master/README.md); [Lehmann et al.](https://arxiv.org/abs/2112.08926)
- NeuralFoil: [Sharpe, arXiv 2503.16323](https://arxiv.org/abs/2503.16323)

## Handoff

The [qualification specification](../specs/solver-time.md) separates local route selection from production admission.
Repeat qualification after changing platform, solver build, numerical recipe or workload. Treat a 3D crossover as
unknown until a matched 3D campaign measures it.
