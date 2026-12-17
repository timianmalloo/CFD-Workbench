---
id: proof-gpu-solver-time-decisions
title: "Solver timing decisions and acceptance limits"
type: doc
status: proposed
owner: "@ttc-owner"
phase: qualification
tags: [gpu, su2, cpu, timing, evidence]
links:
  - { to: spec-solver-time, rel: relates-to }
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Astra's x64 qualification decisions, proposed for review by the Surface coordinator.
  Only that coordinator numbers project rulings.
---

# Solver timing decisions and acceptance limits

**Decision request to the ARM coordinator.** Admit the separate time-to-completion planning workflow
and portable calibration evidence. Leave ADR-0014 production admission unchanged. No shared Wave 2
path is required. Reversal removes only the new command, tooling and tests. There is no change to saved projects.

**Astra, independent Owner review, 16 December 2026.** Accepted the following limits before measurements.

- Rank only routes satisfying the requested physics, output and resource envelope. A fast failure is a failure.
  Do not infer a performance win on a different machine, workload or build. The measured fastest and the
  default recommendation are distinct. Keep CPU on ties and on unsupported accelerator combinations.
- Compare native OpenFOAM GAMG, paired PETSc CPU and CUDA pressure operators, and SU2 CPU. A separately
  witnessed SU2 CUDA forward solve may join. A GPU configuration string is insufficient. Exclude an arm
  lacking actual device execution evidence. Record diagnostic profiling separately from clean timings.
- Use one untimed warm-up and five serial interleaved timed attempts per admitted route and size. Fresh inputs
  every time. Freeze the same power regime and core allowance. Require (maximum − minimum) / median ≤0.10
  and full separation of the winning interval from competitors. GPU needs ≥1.20× median speedup over both
  native GAMG and the fastest comparable CPU. This reuses timing safeguards from Rulings 218 and 219.
  It does not satisfy or replace their separate F1 validation contract.
- Compare a steady laminar incompressible annular cylinder, diameter, density and speed normalized to one.
  The dimensional reference is water at 998.2 kg/m³, speed 8×10⁻⁶ m/s, diameter 1 m, dynamic viscosity
  0.000798 Pa·s. Set ν = 1/Re in both normalized decks. Far radius is 20 diameters. Mesh sizes are
  64 × 32, 128 × 64 and 256 × 128. Count quads and distinguish SU2 nodal unknowns from cell centers.
  Require two consecutive terminal normalized log10 RMS residuals ≤−8 for SU2 pressure and both velocities.
  For OpenFOAM require the last two outer initial normalized residuals for Ux, Uy and p each ≤10⁻⁶.
  Confirm PETSc normalization against the adapter. Reject failed linear solves, missing records, stale forces
  and nonfinite values. Use the last 30 consecutive force records ending at the observed terminal iteration.
  Require positive
  mean Cd, |mean Cl| ≤0.001, Cd half-range ≤0.1% of mean and Cl half-range ≤0.001. Reject divergence.
  Relative to native, require |ΔCl| ≤0.001, |ΔCd|/Cd_native ≤5% between codes and ≤0.1% within OpenFOAM.
  These are chosen engineering checks on agreement, not a physical drag guarantee. A known discrepancy stays visible.
- Without a native reference there is no cross-code qualification. A compatible CPU can be offered without
  a measured time, otherwise return unavailable. A PETSc GPU pressure award also requires its matching CPU
  control. A failed attempted calibration is distinct from a route the machine cannot support.
- The NASA TMR NACA 0012 L6 grid is a separate section diagnostic. See [the historical record](../win-naca/receipt.md).
  Its high aspect ratios and the original compressible SU2 comparison prevent blind reuse. Never transfer
  cylinder or section timing to a full wing. Do not promote a fixed-iteration diagnostic to a converged result.
- Isolated design, optional coupled FSI, submerged assembly and transient free surface are separate tasks.
  Require exact derivative support and directional checks for all objectives and constraints. Keep transition
  when requested. Regenerate CAD and verify closest-point deviation, mount, geometry and pressure constraints.
  Use a full span under asymmetric loading. Neither a pressure screen nor a two-phase solver name certifies a mold.

**Decision on the integration boundary.** The Surface coordinator alone controls main and the global
ruling sequence. If the initial admission is declined, retain the measurements as machine-local proof
and native OpenFOAM as the production default.

**Review and HTML placement.** Astra verified the residual, native agreement and paired-control amendments
and closed the specification gate. The repository at 4eb9b519 already had 100 of 100 HTML surfaces in
Docs Explorer. Adding siblings caused SURFACE_LIMIT_EXCEEDED. For this handoff alone the canonical Markdown
stays indexed, the proposal view stays in place and additional views use the renderer's output option under
`views/gpu-solver-time/`, with relative links rebased. View names are solver-time (specification),
gpu-solver-time (plan), decisions, architecture, decision (ADR), design, coordination, coordination-finish,
seams, setup, section-protocol, guided-setup and receipt.
The pack, its limits and all prior surfaces remain intact.

## Trace and host controls frozen before the timed rounds

The unranked pilots exercised every solver. A full Nsight trace of the largest SU2 run used approximately
9.8 GiB of scratch. The post-run guest power query returned unknown after that trace. Neither pilot
with a lost power read enters a campaign. Astra accepted a separate eight-iteration diagnostic on the
same generated grid per GPU route and size. Require actual matrix kernels of positive duration, the same
implementation hash, a completed trace and closed session, then start the full clean warm-up from fresh
inputs. The timed solves retain the GPU ILU dispatch evidence for SU2 and PETSc's measured KSPSolve and
MatMult GPU flop shares. A requested accelerator alone never establishes activity.

The Windows launcher checks AC and active scheme before and after every attempt and every two seconds
in between. A lost observer or a change invalidates the campaign. The native warm-up is also the reference
for the five native repeats. All other routes have the same reference. Pressure controls use CG/Jacobi,
matrix update always and preconditioner auto, which follows the matrix update in the pinned implementation.
The actual Ux and Uy residual bounds are checked separately because v2512's vector assignment copies
the individual residuals and counts without the convergence flag (`fvMatrixSolve.C` line 234 and
`SolverPerformance.C` lines 131–133). Capture elapsed time through output checks, the solver child's CPU
seconds and peak resident KiB. Traces are outside those timing distributions.

The [separate section diagnostic](../../../tools/solver_time/section.py) compares operation of the pinned
14,336-cell section meshes, a 200-step direct SA calculation and a distinct forward SST + LM activation.
No derivative qualification or speed win is admitted from it.

## Required solver after measurement

Astra accepted a request-only filter after the original campaign. The cross-solver choice is unchanged.
For SU2-specific direct output, native OpenFOAM is still required for numerical agreement and SU2 CPU
for the device comparison. The GPU must beat SU2 CPU by ≥1.20× with the existing stability rules. A
solver requirement never enables transition adjoints, FSI or assembly routes the model cannot support.
Only use this option when the output must come from that solver.

## Integration decision request for the Surface coordinator

The upstream full Release check failed at both tested scales on this x64 desktop. The
[integration seam](seams.md) records the actual assertions and controls. The Owner accepts the
measurement results, the separately reviewed refusal prerequisite and one composite candidate for
CI and review. Keep the integration veto open. A non-desktop CI pass cannot establish desktop
qualification. Please run the full unchanged conductor gate on the Surface's regular interactive
display before deciding main admission. The Surface coordinator is the sole authority for the
numbered ruling and main push. Do not merge on the strength of a single suite or a replayed timing.

## Continuation Owner rulings (Carbon, 17 December 2026)

Following two premature Codex exits (`01a27ef4` and `01a28075`) and 37 new commits on `origin/main` through `9d6147be`,
Carbon (`carbon-gpu-owner`, `gemini-4-carbon-high`) reviewed the continuation plan from Neon (`neon-gpu-coord`) and
issued rulings `D-C1`–`D-C5` (`PASS WITH CHANGES`, local x64 Owner rulings — global ruling numbers remain reserved for
the ARM64 Surface coordinator):

- **D-C1 (Scope, serial display windows, and parity):** Approve the two-track continuation plan (T1 read-only upstream
  control on `gpu/desktop-control` at `9d6147be`; T2 upstream reconciliation, verification, and handoff on `gpu/solver-time`)
  and struck tracks (no new live solver timing runs, no Desktop UI/DPI edits, no `main` push). Enforce zero concurrent
  CPU/build/test co-load during Serial Display Windows A and B. T1 must verify 1-to-1 parity for every failing check
  observed in T2's full post-merge 150% Release Desktop and readiness runs. Preserve all append-only records from both
  parents in `docs/lessons/defect-classes.md` and `docs/audit/audit-log.jsonl` before regenerating derived artifacts.
- **D-C2 (Cross-machine boundary):** Merge `origin/main` (`9d6147be`) into `gpu/solver-time`, push only `gpu/solver-time`,
  never move `main`, never edit `docs/notes/rulings.md` or protected Wave 2 paths, confine IDs to `FR-140..159`,
  `COPY-1400..1499`, and `GPU-*`, emit zero hostnames or secrets, and post a `ready` message to `arm64` in
  `docs/coordination/xmsg.jsonl` citing `9d6147be`, PR #41, and 1-to-1 Desktop/readiness control parity.
- **D-C3 (Draft PR #41):** Keep PR #41 in **Draft** after pushing the verified merge so the open ARM64 Surface Desktop
  gate remains mechanically enforced until the Surface coordinator runs the unchanged full conductor gate and numbers
  the admission ruling.
- **D-C4 (HTML placement):** Index canonical Markdown at `docs/coordination/gpu-solver-time-finish.md` and render its
  companion HTML view to `views/gpu-solver-time/coordination-finish.html` with rebased links to preserve the 100-surface
  Docs Explorer limit.
- **D-C5 (Worktree cleanup):** Run `coord worktree cleanup` in report-only mode (never `--remove`), retaining both
  `gpu/solver-time` and `gpu/desktop-control` intact pending Surface `main` admission.
