---
id: plan-su2-next-sessions
title: "SU2 in the next sessions: one matched section case, then one gradient check"
type: plan
status: proposed
owner: "@xs-r1c"
phase: planning
tags: [su2, openfoam, adjoint, section, verification, plan]
links:
  - { to: proof-su2-stage0, rel: depends-on }
  - { to: proposal-solver-resilience-and-council, rel: refines }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: proof-w6a-valid-case-receipts, rel: depends-on }
  - { to: proof-gpu-solver-time, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-28"
summary: >-
  What SU2 work could run after stage 0, for the next Owner to rule. First a mesh route and a sourced band rule with
  OpenFOAM's half of the band; then stage 1a, SU2 against the existing OpenFOAM section case; then stage 1b, one gradient against central
  differences. Recommended: fund only those first two steps, then rule again. SU2 stays an unsupported backend.
---

# SU2 in the next sessions

**Result first.** Stage 0 showed that the tools build and run on this ARM64 machine, and nothing about a foil. The next
question is a section case that matches the OpenFOAM one. Two things that it needs do not exist: a mesh route to the SU2
format, and an acceptance band with a source. The band needs the grid uncertainty of both codes. This plan
asks the next Owner to fund the mesh route, the band rule and OpenFOAM's half of the band, and to rule again before any
comparison. Ruling 400 answers six questions of this plan for now; part 6 holds the answers.

**Limits.** SU2 is not a supported backend (Rulings 309 D2 and 374). [Verified: `docs/notes/rulings.md:2253`, `:3317`]. This plan argues for no backend and claims no speed.
No number of stage 0 is a requirement, a threshold or a sizing figure here. Nothing in this plan has been run.

**Labels.** *Verified*: the author opened the cited line on 2026-12-29. *Inferred*: follows from a stated model.
*Flagged*: open, or known only from a relay. *Not recorded*: no measurement exists.
**Sources.** `SU2:` is the upstream source at tag v8.5.0, commit `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`. `SU2-8.6.0:` is
the same source at tag v8.6.0, commit `7048fd35f56d4bf52e586429d6746a36a10255f8`. `OF:` is the
source under `src/` of the installed OpenFOAM v2512, build `_bd2b6720-20260127`. Every other path is in this repository.
Three long paths are shortened: `CfdRun/` is `src/CfdWorkbench.Core/CfdRun/`, `Analysis/` is
`src/CfdWorkbench.Analysis/CfdRun/`, and `w6a` is `docs/proof/w6a-valid-case/README.md`.

## 1. What stage 0 showed

**Shown, on ARM64 only:**

- SU2 v8.5.0 with algorithmic differentiation builds. [Verified: `docs/proof/su2-stage0/README.md:27`]
- Its incompressible RANS discrete adjoint with SA runs on an upstream regression case and meets that case's own
  criterion, which is on one residual. [Verified: `docs/proof/su2-stage0/README.md:28`, `:92`]
- A second, 11-iteration run of the case on 2 ranks matches upstream's reference values at iteration 10.
  [Verified: `docs/proof/su2-stage0/README.md:70-71`, `:89`, `:94`]
- OpenFOAM's own adjoint runs its stock tutorial. [Verified: `docs/proof/su2-stage0/README.md:26`]

**Not shown** [the first four: Verified: `docs/proof/su2-stage0/README.md:101-102`]:

1. No wing.
2. No 3D case.
3. No product mesh.
4. No gradient checked against finite differences.
5. No x64 result. The questions went out and no answer came back (part 5).

The adjoint started from a primal solution in the case folder. [Verified: `docs/proof/su2-stage0/README.md:87`]. So
stage 0 gives no evidence that SU2's direct solver converges on this machine. [Inferred: no other SU2 run is in its record]

## 2. Stages 1a and 1b

### Stage 1a: does SU2 match the existing OpenFOAM section case?

The OpenFOAM side is the product's 2D section case: the root station of the example foil at 7 m/s and 3 degrees in sea
water at 15 °C. It has converged on ARM64 [Verified: `docs/proof/w6a-valid-case/README.md:53`, `:75`] and on x64
[Verified: `docs/proof/gpu-solver-time/receipt.md:150-153`, `:170-173`], each on one mesh, with its grid uncertainty not quantified
[Verified: `docs/proof/w6a-valid-case/README.md:80`; `docs/proof/gpu-solver-time/receipt.md:174`]. Stage 1a runs SU2 `INC_RANS` with SA on the same
case. Seven quantities must match before a force is compared:

| Quantity | OpenFOAM side, and the line that defines it | SU2 side: what must be done |
|---|---|---|
| Geometry | The product's `.dat` of the station; the C-grid puts mesh points on that polyline. [Verified: `CfdRun/SectionCase.cs:79-92`, `:143-234`; digest `w6a:49`] | The same points, through the mesh route (part 3) |
| Water | Density and viscosity from the product's table; ν = 1.1892e-6 m²/s here. [Verified: `CfdRun/OpenFoamCaseEmitter.cs:370`, `:660-663`; `w6a:53`] | Same density; dynamic viscosity = density × ν. The emitter does this. [Verified: `CfdRun/Su2CaseEmitter.cs:25`, `:34`, `:37`] |
| Reynolds number | Speed × chord / ν = 706,357. [Verified: `CfdRun/TypedCaseModel.cs:314`; `w6a:53`] | Follows from speed, chord and water. Read it back from SU2's log |
| Turbulence model | Spalart-Allmaras, with an inflow value of 3 ν. [Verified: `CfdRun/TypedCaseModel.cs:84`, `:87`; `CfdRun/OpenFoamCaseEmitter.cs:87`, `:92`, `:142`]. No `ft2` term: it is off by default, and the case does not set it. [Verified: `OF:TurbulenceModels/turbulenceModels/Base/SpalartAllmaras/SpalartAllmarasBase.C:288-296`; `CfdRun/OpenFoamCaseEmitter.cs:665-672`] | `SA_OPTIONS= NONE`, which also has no `ft2` term. [Verified: `SU2:Common/include/option_structure.hpp:1172`, `:1209`]. Write `FREESTREAM_NU_FACTOR= 3` in full |
| Transition state | Fully turbulent. It is the only mode of the case model. [Verified: `CfdRun/TypedCaseModel.cs:9`, `:88`] | No transition model. It is the default. [Verified: `SU2:Common/src/CConfig.cpp:1143`] |
| Reference area | Chord × depth for a section, not halved. [Verified: `CfdRun/TypedCaseModel.cs:105`; `Analysis/CfdCaseModels.cs:99`; `CfdRun/OpenFoamCaseEmitter.cs:377`] | A 2D mesh has unit depth, so the area is the chord. [Inferred: force per unit depth over ½ρU² × chord × 1] |
| y+ band | Wall-resolved: p95 at most 1, maximum at most 2. [Verified: `CfdRun/MeshGateEvaluator.cs:70-71`]. The p95 is weighted by area. [Verified: `docs/proof/gpu-solver-time/root-entry.json:118`]. First-cell centre at 1.4 µm, so a first layer of 2.8 µm. [Verified: `Analysis/CfdCaseModels.cs:28-33`; `CfdRun/SectionCase.cs:20`, `:150`] | Judged on SU2's own first point (below; Ruling 400, answer 2) |

**The y+ trap.** The two codes do not mean the same thing by y+. OpenFOAM uses the distance from the wall to the first
cell centre. [Verified: `OF:functionObjects/field/yPlus/yPlus.C:136-137`, `:161-167`]. SU2 uses the distance to the nearest
node off the wall, which is the full height of the first cell.
[Verified: `SU2:SU2_CFD/include/solvers/CFVMFlowSolverBase.inl:2607-2608`]. On the same mesh SU2's y+ is therefore about
twice OpenFOAM's. [Inferred: same wall friction, and a cell centre at half the cell height]. The x64 run measured p95 0.49990
and maximum 0.92412. [Verified: `docs/proof/gpu-solver-time/root-entry.json:103-104`]. Twice that is 1.000 and 1.85, so
SU2 would sit on the p95 limit. [Inferred: the same model]. The rule for this decides how
fine the meshes are, so it is written before the band study. Ruling 400 answers it for now: each code is judged on its own first
point (3.3).

**What differs even when all seven match.** A result has to be read with these in mind:

- SU2 stores the solution at nodes and OpenFOAM at cell centres. [Verified: this repository's benchmark note says so,
  `docs/proof/gpu-solver-time/receipt.md:53`]. The same mesh is then two discretisations. [Inferred: from that]
- The two SA models limit the modified vorticity in different ways.
  [Verified: `OF:TurbulenceModels/turbulenceModels/Base/SpalartAllmaras/SpalartAllmarasBase.C:151-156`, `:270-276`;
  `SU2:SU2_CFD/include/numerics/turbulent/turb_sources.hpp:446-462`]. The size of the effect here is Not recorded.
- Both convect the turbulence variable at first order: OpenFOAM by its scheme, SU2 by default.
  [Verified: `CfdRun/OpenFoamCaseEmitter.cs:502`; `SU2:Common/src/CConfig.cpp:2069`]. SU2's scheme is still written in full.
- The viscous terms correct for a mesh that is not orthogonal in different ways. The section mesh does not come from the
  structured mesher, so its case uses `limited corrected 0.5`, which caps the correction.
  [Verified: `CfdRun/OpenFoamCaseEmitter.cs:499`; `Analysis/CfdCaseModels.cs:32-33`]. SU2 replaces the part of the mean
  gradient along each edge by the difference between the two nodes, with no cap.
  [Verified: `SU2:SU2_CFD/src/numerics/flow/flow_diffusion.cpp:101-117`; `SU2:SU2_CFD/src/drivers/CDriver.cpp:1827`]
- OpenFOAM limits the velocity gradient itself: `cellLimited`. [Verified: `CfdRun/OpenFoamCaseEmitter.cs:506`]. SU2's
  defaults are a weighted least-squares gradient and a Venkatakrishnan slope limiter for the flow.
  [Verified: `SU2:Common/src/CConfig.cpp:2000`, `:2038`]. Which limiter comes nearest to OpenFOAM's is Flagged.
- The far field differs. OpenFOAM sets `freestreamVelocity` with `freestreamPressure`.
  [Verified: `CfdRun/OpenFoamCaseEmitter.cs:682`, `:694`]. SU2 computes an upwind flux between the boundary node and the
  free-stream velocity and pressure. [Verified: `SU2:SU2_CFD/src/solvers/CIncEulerSolver.cpp:2259-2264`, `:2291-2299`]. The
  effect of these last three differences on Cl and Cd is Not recorded.

**What a match cannot show.** Free surface, cavitation, ventilation and transition stay outside it. So do the 3D wing and
physical accuracy: two codes on one mesh can share an error.

### Stage 1b: does the gradient match? Only if 1a agrees

Stage 1b depends on 1a. If 1a does not agree inside its band, 1b does not run, because it would check the gradient of a
model that does not match the reference.

The question: on that same case, for Cl and for Cd, does the discrete-adjoint derivative with respect to each of
**three variables** match central differences over **five steps** of decreasing size? Ruling 400 (answer 6) fixes these two
counts for now. The proposal asks for decreasing steps and for the effect of
the mesh. [Verified: `docs/proposals/gpu-accelerated-simulation.md:131-132`]

**What a pass allows.** It qualifies the derivatives of one model with respect to three variables at one operating point. It licenses no design step and no
label. Any later step:

- is multipoint over the speeds of the brief. A design for one point was worse than its baseline away from that point in a
  published hydrofoil study; [Verified: this repository's knowledge base reports it,
  `docs/knowledge/hydrofoil-workbench/09-optimization-strategies.md:40`]
- states lift, thickness and cavitation as constraints;
- is scored again by the product's own tiers and by OpenFOAM;
- records its provenance for each evaluation. [Verified: the knowledge base asks for this record and for the re-scoring,
  `docs/knowledge/hydrofoil-workbench/09-optimization-strategies.md:179-180`]

**The variables must be shape variables and not the angle of attack.** At the pin, the discrete adjoint registers the angle
as an input for compressible flow only. For incompressible flow it registers inlet and outlet values, and its own comment
says that external flows with a far field report zero for them.
[Verified: `SU2:SU2_CFD/src/solvers/CDiscAdjSolver.cpp:183-206`, `:242-262`]. SU2 has shape variables for a section, for example
a Hicks-Henne bump. [Verified: `SU2:config_template.cfg:2118`, `:2141`]. The optimization lens chooses the three variables and
their places before the run.

**The tools.** `SU2_DEF` moves the mesh for each step, and `SU2_DOT_AD` turns the adjoint's sensitivities at the nodes into a
derivative for each variable. [Inferred: from the use of `SU2_DEF` and `SU2_DOT` in `SU2:config_template.cfg:2148`, `:2157-2165`;
neither tool has run in this project]

## 3. For each stage: what comes first, the band, the box, the exit and the end

| Item | Mesh route (spike) | Band | Stage 1a | Stage 1b |
|---|---|---|---|---|
| **Must exist first** | One pin | The y+ rule, because it sets the meshes; the band rule, committed; one pin is not needed | The mesh route for all four grids; the band rule and OpenFOAM's half; one pin; a full SU2 configuration; an SU2 stop rule | Stage 1a agrees; the three variables; the five step sizes; the gradient band and its number, in the place that 3.3 names; a stop rule for the adjoint. Before SX-4b: the count n of the design vector, and r (3.7) |
| **Where the band comes from** | No band: counts and coordinates must be equal | This step gives OpenFOAM's half | OpenFOAM's half from the band step, and SU2's half from the same four grids in this stage. None exists today | The plateau of the central differences over five steps, by a rule and a number written first (3.3) |
| **Box, estimate** | 1,800 s | 12,600 s | 14,400 s | 115,200 s: SX-4a 7,200 s, a hold, SX-4b 108,000 s |
| **Exit** | The five checks of 3.1 | OpenFOAM's grid uncertainty of Cl and of Cd with its method, or the words "not quantified"; the difference of the product's mesh from the extrapolated value (3.3) | Cl and Cd inside or outside the band, on runs that met a stop rule written first, each with its iterative half-band | The derivative for each of the three variables inside or outside the band, against the number written first, with the study of five steps, on runs that met their stop rules. SX-4a alone ends with the two adjoint results and the cost ratio r |
| **What ends the line** | SU2 cannot read the mesh, or a check still fails after one repair | Not quantified, or wider than the largest useful band | No match inside the band; a run that does not meet its stop rule; SU2's half not quantified | No value, at the hold after SX-4a: 1 + 2r ≥ n + 1 (3.7); or a gradient mismatch, after SX-4b |

Two more findings end the line at any stage: the product needs a physics that the adjoint lacks (3.4), or a measured 3D
memory point is above this machine. No 3D memory point exists: Not recorded.

### 3.1 The mesh route and the SU2 configuration

- **No route exists for this case.** The product builds the section mesh as a `blockMesh` dictionary.
  [Verified: `CfdRun/SectionCase.cs:143-234`]. SU2 has no mesher in the product's own capability record.
  [Verified: `CfdRun/TypedCaseModel.cs:55-56`]
- **The format is simple and this repository has written it once.** A benchmark tool writes one 2D quad mesh both as a
  `polyMesh` and as an `.su2` file. [Verified: `tools/solver_time/cases.py:47-85`, `:156-170`]
- **Proposed route:** run `blockMesh`, then convert one of the two `empty` planes of the `polyMesh`. The mesh has 75,078
  cells, so the SU2 file has 75,078 elements. [Inferred: the case is one cell deep; count from
  `docs/proof/gpu-solver-time/root-entry.json:18`]
- **The axes change.** The product's section lies in the x-z plane and its depth is y.
  [Verified: `CfdRun/SectionCase.cs:200-203`]. The route maps (x, z) to (x, y). The configuration then puts V cos α in the
  first velocity component and V sin α in the second, which is where SU2 reads the angle in 2D.
  [Verified: `SU2:Common/src/CConfig.cpp:3732-3733`]
- **The two `empty` planes have no marker in the SU2 file.** A 2D mesh has no such planes. `MARKER_SYM` does not replace
  `empty`. [Inferred: a symmetry marker is a boundary of the 2D domain, and this domain has only the wall and the far field]
- **The pitching moment changes sign.** The product takes it about +y, and SU2 in 2D about its own z.
  [Verified: `CfdRun/OpenFoamCaseEmitter.cs:374`; `SU2:SU2_CFD/include/solvers/CFVMFlowSolverBase.inl:1973`; the change of
  sign is Inferred from the two definitions]
- **The exit has five checks.** Counts and an exit code of 0 alone would pass a mirrored mesh:
  1. node, element and per-marker counts equal those of the C-grid;
  2. each SU2 node has x and y equal to the x and z of its own `polyMesh` point, and the same check on a mirrored copy fails. The
     tolerance is written before the first mesh, in `docs/proof/su2-section-mesh/README.md` under the heading "Tolerances, written
     before the first mesh";
  3. the length of the wall marker is 0.24419 m; [Verified: `docs/proof/w6a-valid-case/README.md:52`]
  4. SU2's log gives an angle of attack of 3 degrees; [Verified: SU2 prints it,
     `SU2:SU2_CFD/src/solvers/CIncEulerSolver.cpp:588`]
  5. SU2 ends a 10-iteration run with exit 0.

  Only check 2 can see a mirrored mesh. The wall length does not change under a mirror, and the angle comes from the
  configuration and not from the mesh. The section itself is symmetric, so its shape does not show a mirror either.
  [Verified: `src/CfdWorkbench.Desktop/Assets/example.foil:17-18`; the conclusion is Inferred]
- **The emitter cannot be used as it is for a section.** It is written for the half wing:
  - it writes half of chord × depth as the reference area, and SU2 in 2D needs the chord. With a depth of 0.1 chord the
    coefficients would come out about 167 times too large; [Verified: `CfdRun/Su2CaseEmitter.cs:41`;
    `Analysis/CfdCaseModels.cs:95-99`; `CfdRun/SectionCase.cs:30`; the factor c / (0.5 × c × 0.1 c) at c = 0.12 m is Inferred]
  - it puts the lift direction in the third velocity component, and SU2 in 2D reads the angle from the second; the angle
    would be zero; [Verified: `CfdRun/TypedCaseModel.cs:142-147`; `CfdRun/Su2CaseEmitter.cs:35`;
    `SU2:Common/src/CConfig.cpp:3732-3733`; the result is Inferred]
  - for the same reason the dynamic pressure would use V cos α and not V;
    [Verified: `SU2:SU2_CFD/src/solvers/CIncEulerSolver.cpp:944`; the result is Inferred]
  - it names a symmetry marker that a 2D section mesh does not have; [Verified: `CfdRun/Su2CaseEmitter.cs:48`;
    `CfdRun/SectionCase.cs:228-231`]
  - it asks for `YPLUS` in the history. The incompressible output has y+ as a volume field only, named `Y_PLUS`;
    [Verified: `CfdRun/Su2CaseEmitter.cs:57`; `SU2:SU2_CFD/src/output/CFlowIncOutput.cpp:342`]
  - it names no mesh file and no numerical scheme; [Verified: `CfdRun/Su2CaseEmitter.cs:28-63`]
  - it writes a viscosity ratio, but SA reads its inflow from `FREESTREAM_NU_FACTOR`. The default there is 3, which equals
    the product's default only by chance. [Verified: `CfdRun/Su2CaseEmitter.cs:39`;
    `SU2:SU2_CFD/src/solvers/CTurbSASolver.cpp:114-115`; `SU2:Common/src/CConfig.cpp:1448`]

  So the spike writes its own configuration file, off-product. `src/` does not change.
- **The product refuses to run SU2, but it still writes this file.** A run stops with `CFD-BACKEND-UNSUPPORTED`.
  [Verified: `Analysis/CfdCasePipelineService.cs:154-157`; `Analysis/ICfdRunSubstrate.cs:181-183`]. The command
  `cfd-run emit --backend su2`, with or without `--section`, goes to the emitter with no such refusal.
  [Verified by reading, not run: `src/CfdWorkbench.Cli/CfdRunVerb.cs:189`, `:202-205`, `:263-269`]. Nobody should start SU2
  from that file for a section.
- **SU2 needs a stop rule of its own, written before the first run of stage 1a.** It names the residuals and their limit,
  the window over which Cl and Cd must settle, and the iterative half-band that is reported with each value. The OpenFOAM
  side has such a rule. [Verified: `CfdRun/OpenFoamCaseEmitter.cs:437`, `:446-450`]. SU2 can stop on a residual and on the
  change of a coefficient. [Verified: `SU2:config_template.cfg:104-116`]. This plan sets no number.

### 3.2 One pin for the emitter and the binary

The emitter says v8.5.0. [Verified: `CfdRun/Su2CaseEmitter.cs:7`]. The timing table was measured with 8.6.0.
[Verified: `docs/proposals/gpu-accelerated-simulation.md:37`]. One of them must be chosen. Ruling 400
(answer 3) takes v8.5.0 for now, for the emitter and the binary. The facts behind the choice:

| Fact | v8.5.0 | v8.6.0 |
|---|---|---|
| Built with AD on this ARM64 machine | Yes. [Verified: `docs/proof/su2-stage0/README.md:27`] | Not recorded |
| Named by the product's code | Yes. [Verified: `CfdRun/TypedCaseModel.cs:56`, `Analysis/CfdCaseModels.cs:15`, `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:375`] | No. [Verified: a search of `src/` for `8.6.0` finds nothing] |
| Used for the x64 timings | No. [Verified: `docs/proof/gpu-solver-time/setup.md:144` names 8.6.0 only] | Yes. [Verified: `docs/proof/gpu-solver-time/setup.md:144`] |
| Incompressible solver | One system; the option `KIND_INCOMP_SYSTEM` does not exist. [Verified: a search of `SU2:Common/src/CConfig.cpp` finds nothing] | Adds `KIND_INCOMP_SYSTEM`, with `DENSITY_BASED` as the default. [Verified: `SU2-8.6.0:Common/src/CConfig.cpp:1206`]. The new `PRESSURE_BASED` choice stops with "has no adjoint formulation". [Verified: `SU2-8.6.0:Common/src/CConfig.cpp:4268`, `:4273-4275`]. Stage 1b would have to keep the default |
| Source claims of this plan | Read at this pin | Must be read again |
| Effect on the rulings | None | Reopens Ruling 374, which names a move of the pin as a cause. [Verified: `docs/notes/rulings.md:3317`] |

### 3.3 The acceptance band

**No band with a source exists for this comparison.** What exists, and why it does not serve:

- ±5 % on Cl and ±10 % on Cd were fixed for the comparison with XFOIL, which is another method.
  [Verified: `docs/proof/w6a-valid-case/README.md:86-87`]
- 2 % on Cl and 5 % on Cd are called "proposed" in the forensic review, with no source.
  [Verified: `docs/reviews/forensic-review-rev3.md:286`]
- The iterative half-bands of the x64 run are 1.9e-5 on Cl and 2.9e-7 on Cd.
  [Verified: `docs/proof/gpu-solver-time/root-entry.json:38-39`]. They measure iteration noise and not grid error.
- The section case has one mesh, and its grid uncertainty is not quantified.
  [Verified: `docs/proof/gpu-solver-time/receipt.md:174`]
- The wing's grid study gave ±6.8 % on Cd at order 1 and no figure for Cl.
  [Verified: `docs/proof/fr086-grid-study/README.md:22`]. It is a 3D case on another mesh, so it does not transfer.

**The band has two halves.** Each code brings its own grid uncertainty: U_OF for OpenFOAM and U_SU2 for SU2. The band is
√(U_OF² + U_SU2²). [Inferred: independent errors add as squares; the CFD lens proposed this form]. The usual form does the
same for a simulation against data.
[Verified: `docs/knowledge/hydrofoil-workbench/13-validation-special-physics-and-numerical-testing.md:348-350`]. The two
errors are not fully independent here, because both codes use the same meshes. The size of that effect is Not recorded.

**SX-2 gives U_OF: a grid study of the OpenFOAM section case** on four grids, by the method of the wing's study, with the rule committed before the first run [Verified: that study did so, `docs/proof/fr086-grid-study/README.md:21`].
The refinement ratio is at least 1.3 and the wall spacing is scaled with the grid (Ruling 400, answer 1).
**Stage 1a gives U_SU2** by the same rule on the same four grids, before the two codes are compared. The rule states
four things in advance:

1. The y+ rule. Each code is judged on its own first point, and on the coarsest grid the p95 is at most 0.8 at SU2's first
   node (Ruling 400, answer 2). It sets the first layer, and so the whole family of grids. The first mesh of SX-1 gives
   a first value of that p95 (Ruling 400), but the p95 that counts comes from a run that met a stop rule; the 10-iteration value is a
   screen. That run is the first run of SX-3, on the coarsest grid, before its other three; SX-2 sizes its grids from twice OpenFOAM's stationary p95
   (0.4999 at 2.8 µm, Inferred); if the SX-3 run reads above 0.8, the grids and U_OF are redone. The layer heights that follow from it are Flagged.
2. How each uncertainty is computed, and what happens when one cannot be: the words "not quantified", and no comparison.
3. The largest band that is still useful. Without that cap, a poor grid study gives a wide band that any result passes.
4. That the band is never widened after a run, as in the earlier case.
   [Verified: `docs/proof/w6a-valid-case/README.md:96-97`]

The product cannot refine the section mesh by an option: study settings belong to the 3D structured mesher.
[Verified: `CfdRun/TypedCaseModel.cs:130-131`]. The study therefore scales the emitted dictionary by a script, off-product.
The product's own mesh cannot be one of the four: SU2's p95 on it is about 1.0, and the coarsest grid may have at most 0.8.
[Inferred: part 2, and the rule above]. A grid can still share its spacing along the wall.

**SX-2 therefore gains a fifth OpenFOAM run, on the product's own mesh** (Ruling 406, part D3). It stands outside the fit and does not
enter U_OF. Its Cl and Cd are set against the values that the four grids extrapolate to.

- **What the difference is:** the distance of this one mesh from the extrapolated value, for this section at this operating point.
- **What it is not:** a grid uncertainty of the product's mesh. Only the CFD lens can clear that label, and it holds the veto.
- If the four grids give no extrapolated value, no difference is written: it reads "not quantified".

 The study also gives OpenFOAM
results under today's stop rule; the ARM64 run stopped on an older one. [Verified: `docs/proof/w6a-valid-case/README.md:75` against
`Analysis/CfdCaseModels.cs:20-22`]. A result of "not quantified" is a real possibility, because Cl came out that way on
the wing.

**For 1b** the band is a rule too: the spread of the central differences over the steps where they stop changing. If there
is no such plateau, the check has no reference and reads "not quantified". The number that each derivative is held against
stands, before SX-4a starts, in `docs/proof/su2-section-gradient/README.md` under the heading "Acceptance number,
written before the runs". No number exists today: Not recorded.

**That band has no cap yet.** A wide spread would let any derivative pass. The next Owner sets the cap in the ruling that funds
SX-4a, on the advice of the CFD lens and the design-optimization lens, and it stands under the same heading.

**Five things are written before SX-4a starts:** the acceptance number, its cap, the five step sizes, the rule of the plateau, and the
stop rule of the 30 direct runs (3.5). Otherwise a step could be chosen after the adjoint value is known (Ruling 406, part D3, for the
first four).

### 3.4 Physics that the product may need and the incompressible discrete adjoint lacks

Read from the source at the pin:

- **Transition.** The direct `INC_RANS` branch creates a transition solver.
  [Verified: `SU2:SU2_CFD/src/solvers/CSolverFactory.cpp:99-106`]. The discrete-adjoint branch does not.
  [Verified: `SU2:SU2_CFD/src/solvers/CSolverFactory.cpp:158-169`]. So a Langtry-Menter transition gradient is not available.
  SA also has an algebraic transition option, `BCM`. [Verified: `SU2:Common/include/option_structure.hpp:1163`]. Whether
  its adjoint is right is Flagged.
- **Free surface, cavitation and ventilation.** A search of `SU2_CFD` and `Common` finds "free surface" in three comments
  and in no model. It finds "cavitation", "ventilation" and "volume of fluid" nowhere. [Verified: `SU2:Common/include/CConfig.hpp:2548`, `:2554`; `SU2:Common/src/CConfig.cpp:2837`]. Neither the
  direct solver nor the adjoint has them.
- **A minimum-pressure objective.** The list of objectives has none.
  [Verified: `SU2:Common/include/option_structure.hpp:2127-2168`]. A cavitation margin needs one. Whether the custom
  objective can express it is Flagged.
- **A fixed-lift mode.** It is refused for incompressible flow.
  [Verified: `SU2:Common/src/CConfig.cpp:3744-3746`]. A design at constant lift then needs the angle solved outside SU2.
  [Inferred: the refusal leaves no other place for it]

**Does this end the line today?** Not for the product's present case, which is fully turbulent, with no free surface and no
cavitation. [Verified: `CfdRun/TypedCaseModel.cs:9`, `:52-53`]. It ends the line when the Owner rules that shape search
needs a gradient of transition or of the cavitation margin. That question is in the decision request.

### 3.5 The basis of the boxes

Each box is a cap on solver seconds and an **estimate**. It is not a prediction, and it uses no stage 0 result.

- **Mesh route, 1,800 s.** The mesh step took 9.1 s here. [Verified: `docs/proof/w6a-valid-case/README.md:108`]. The rest
  is room for short SU2 runs, whose time is Not recorded.
- **Band, 12,600 s** (5,400 s before Ruling 400). One solve took 260.9 s here for 1,614 iterations.
  [Verified: `docs/proof/w6a-valid-case/README.md:75`, `:107`]. Today's stop rule took 2,308 iterations on x64.
  [Verified: `docs/proof/gpu-solver-time/receipt.md:157`]. That gives about 373 s, and about 3,160 s for four grids.
  [Inferred: time ∝ iterations × cells, iterations ∝ 1 / spacing, cells ∝ 1 / spacing², spacing ratio 1.3; the product's spacing is the
  second grid from the coarse end, and the extra cells of a thinner first layer are not counted]. The fifth run, on the product's mesh,
  adds about 373 s (Inferred). The sum is about 3,540 s, and the box stays 12,600 s.
- **Stage 1a, 14,400 s** (10,800 s before). Four SU2 runs, one for each grid of the band, with a limit of 3,600 s each. No SU2 time
  exists for this section. [Verified: `docs/proof/gpu-solver-time/receipt.md:166`]. Whether the finest grid ends inside its limit
  is Not recorded.
- **Stage 1b, 115,200 s in two parts** (28,800 s before Ruling 400; split by Ruling 406, part D3). Each run has the limit of 3,600 s.
  - **SX-4a, 7,200 s:** two adjoint runs, for Cl and for Cd. They serve all three variables.
  - **SX-4b, 108,000 s:** 30 direct runs. Each step is a central difference: three variables × five steps × two sides.
    [Inferred: a count of runs]
  - **The direct solution comes from SX-3.** An adjoint run starts from the direct solution of the same case, as the run of stage 0
    did. [Verified: `docs/proof/su2-stage0/README.md:87`]. So SX-4a uses the grid, the configuration and the kept restart file of
    one SX-3 run, and counts no direct run of its own. [Inferred: from that]. The record names that grid before SX-4a starts. If the restart file is missing or the configuration
    differs, one more direct run is needed. The SX-3 run serves only if it met the stop rule of the 30 direct runs, written before
    SX-4a; a looser stop needs the run continued first. Confirmed when the adjoint log repeats SX-3's Cl and Cd. Neither a new run nor
    a continued one is in the box, and SX-4a does not start before it is done.
  - **The count holds no repeat on a second grid.** A pass speaks for one grid only.
- **Option D, the screen (part 6), 10,800 s.** One variable and three steps. Six OpenFOAM direct runs at about 373 s, and two adjoint
  runs with a limit of 3,600 s each, come to about 9,440 s (Inferred). The time of such an adjoint run on this section is Not recorded.
  The screen never says that a gradient is checked. **D at the counts of 1b, about 18,400 s:** three variables and five steps, so
  30 direct runs at about 373 s and two adjoint runs of at most 3,600 s (Inferred). Only this form of D may say *checked*
  (Ruling 406, part D3).

**All these boxes are estimates (Inferred). This plan only records them; the next Owner decides on the funds** (Ruling 402, part D4).
When a box is used up, the step stops and records what it reached.

### 3.6 Is stage 1a a fair match at all?

Yes, with two conditions: the y+ rule is written before the band study, and the band holds the grid uncertainty of both
codes (3.3). Agreement would then say that two codes solve the same model on the same section. The forensic review adds that two codes on one mesh share
its grid error, so agreement tests the setup and not the mesh.
[Verified: `docs/reviews/forensic-review-rev3.md:270`]

### 3.7 When a correct gradient is still not worth having

A gradient that passes 1b can still cost more than plain differences. Two numbers decide it:

- **n**, the count of design variables for a step at this level. The Owner names the design vector at the hold
  between SX-4a and SX-4b, at the latest. The
  product's goal search has at most ten today: twist, trailing edge, leading edge, dihedral and, if unlocked, thickness.
  [Verified: `src/CfdWorkbench.Analysis/WingDesign/MultiFidelityGoalSeeker.cs:751-756`]. None of them changes the shape of
  a section at fixed thickness. [Inferred: from those five channels]
- **r**, the time of one adjoint run over the time of one direct run, both to their stop rules. SX-4a
  measures the adjoint time, and SX-3 has measured the direct time on the same grid. Today r is Not recorded.

For Cl and Cd at one point, the adjoint way costs 1 + 2r direct runs, and one-sided differences cost n + 1. **The line ends
at the hold after SX-4a if 1 + 2r ≥ n + 1,** before the 30 direct runs are paid for. [Inferred: a count of runs; the optimization lens proposed the rule]. With ten variables, r must be
below 5. The rule takes the lift adjoint and the drag adjoint to cost the same. [Inferred: an assumption]. SX-4a records the time
of both.

## 4. Stage 2, a 3D wing adjoint: named, not planned

Stage 2 would compute the gradient of a 3D wing. It is out of reach until all of these are true:

- stage 1a and stage 1b have both passed;
- a direct 3D SU2 run agrees with the OpenFOAM wing inside a band of its own;
- the memory of a 3D adjoint is measured on a small 3D mesh: Not recorded today;
- a ruling says which gradient the product needs (3.4);
- a stated mapping leads from SU2's sensitivities at the mesh nodes to the FoilDSL controls, and differences on one control
  confirm it. This plan knows of none. **If there is no such mapping, the line ends;**
- a result returns only as a FoilDSL edit draft over the base design. A deformed mesh or an SU2 shape variable never becomes
  the design. [Verified: the knowledge base sets this rule, `docs/knowledge/hydrofoil-workbench/09-optimization-strategies.md:181`;
  the product's search already works on the record's controls,
  `src/CfdWorkbench.Analysis/WingDesign/MultiFidelityGoalSeeker.cs:728-730`];
- a ruling amends Ruling 309 D2 if any of it is to reach the product. The twelve coupling points of such a seam are listed
  under FR-228. [Verified: `docs/backlog/forensic-review-rev3.md:88-92`]

## 5. The x64 questions: handed back

The x64 machine is outside this run. [Verified: `docs/coordination/eight-waves-rev3.md:496`]. Stage 0 sent it one message. [Verified: `docs/coordination/xmsg.jsonl:24`]. On
2026-12-29 the file holds no reply, and `docs/proof/su2-stage0/x64-answers.md` does not exist. This half stays handed back.

| Question of the message | Answer |
|---|---|
| Do the installed SU2 8.6.0 binaries include the AD executables? | Not recorded |
| Does the `INC_RANS` SA discrete adjoint run on a shipped case? | Not recorded |
| What is the memory per node? | Not recorded |

One older document bears on the first question. It says that an x64 build of 8.6.0 holds `SU2_CFD_AD` and `SU2_DOT_AD`.
[Verified: `docs/proof/gpu-solver-time/setup.md:184-185`]. Nobody has confirmed it in reply to the message, so the answer
stays as it is. The part 6 tracks need nothing from x64.

## 6. Tracks, budgets, order, and the decision request

### Who does what

The human's direction for these sessions, as the Coordinator relayed it on 2026-12-29. Ruling 400 (answer 4) records it.
[Verified: `docs/notes/rulings.md:3473`]

- **Grok CLI** (`grok-4.7`, effort xhigh) does the physics and solver work. A Claude reader checks its output claim by claim.
- **Claude models** do everything else and are the authority. A different Claude model reads each branch, beside the named
  reviewers.
- **Antigravity** gets no new work.
- **Codex** authors nothing on this machine. It may read, with a brief that uses `cmd.exe` only, because its Windows
  sandbox cannot start Git Bash.

Ruling 400 adds two conditions:

- no track of Grok edits `src` or `tests`;
- no count and no claim of completeness by Grok stands without a recount by Claude.

The present plan lets Grok author no code. [Verified: `docs/coordination/eight-waves-rev3.md:177`]. That row stands for the present
run, where no SX track starts. The next plan writes its own row, as the table below has it, with the two conditions.

### Tracks

Budgets are caps and estimates. A solver box is the one of part 3.

| Track | Work | Author | Readers | Owned path | Budget |
|---|---|---|---|---|---|
| SX-1 | The mesh route with its five checks, and the full SU2 configuration | Claude | Another Claude model; Test Architect; Computational Geometry | `docs/proof/su2-section-mesh/` | 80 calls, 200k tokens, 1,800 s |
| SX-2 | The band: the y+ rule and the band rule first, then U_OF from the OpenFOAM section grid study, and one run on the product's mesh, outside the fit | Grok | Claude, claim by claim; CFD numerical verification | `docs/proof/section-grid-study/` | 100 calls, 250k tokens, 12,600 s |
| SX-3 | Stage 1a: the SU2 stop rule, U_SU2 on the same four grids, then the comparison. It keeps the restart file and the time of each run | Grok | Claude, claim by claim; CFD numerical verification; Hydrodynamicist | `docs/proof/su2-section-match/` | 100 calls, 250k tokens, 14,400 s |
| SX-4a | Stage 1b, first part: the five things of 3.3 in writing, then the two adjoint runs, and the cost ratio r | Grok | Claude, claim by claim; Design Optimization; CFD numerical verification | `docs/proof/su2-section-gradient/` | 40 calls, 100k tokens, 7,200 s |
| SX-4b | Stage 1b, second part: the 30 direct runs, then the comparison of the derivatives | Grok | Claude, claim by claim; Design Optimization; CFD numerical verification | `docs/proof/su2-section-gradient/` | 80 calls, 200k tokens, 108,000 s |

No track changes `src/` or `tests/`. Each solver step takes the `SOLVER-BUSY` lock.

### Order

1. The Owner rules the request below, and keeps or changes the provisional answers.
2. SX-1 and SX-2 run beside each other. Their paths do not meet, and the lock orders their solver steps.
3. **Hold.** The Owner reads both results and rules on SX-3.
4. SX-3.
5. **Hold.** SX-4a runs only if stage 1a agrees and the Owner funds it.
6. SX-4a.
7. **Hold.** The Owner rules with n and r. The line ends here if 1 + 2r ≥ n + 1.
8. SX-4b.

A hold that is not passed ends the line. The proof folders stay as the record.

### Decision request for the next Owner

**Question.** Does SU2 go on after stage 0, and how far?

**Options.**

- **A. Stop here.** Stage 0 stays as the record and FR-228 closes.
- **B. Fund SX-1 and SX-2 only,** then rule again with a mesh, a band rule and U_OF in hand.
- **C. Fund SX-1 to SX-4b** as one line with three holds. The first two are automatic gates; the hold between SX-4a and SX-4b is a
  ruling with n and r.
- **D. Screen OpenFOAM's own adjoint instead,** on the same section. It needs no second mesh format and no
  second solver. The forensic review calls it the cheaper route to check first.
  [Verified: `docs/reviews/forensic-review-rev3.md:271`]. Stage 0 ran only its tutorial, and whether it suits this section
  is Not recorded. **Box, estimate:** 10,800 s (3.5). **Exit of the screen:** for one shape variable and three steps, the
  derivatives of Cl and Cd are inside or outside a band by the plateau rule of 3.3, against a number written before the runs, or the
  record names the setting that this adjoint cannot take. Either of
  the last two ends D. A pass never says that a gradient is checked. **The form at the counts of 1b,** three variables and five
  steps, is the only form of D that may say so: about 18,400 s, an estimate (Inferred; 3.5). D says nothing about SU2.

**Evidence.** Parts 1 to 3. The human's proposal recommends one matched section case with the band written first.
[Verified: `docs/proposals/solver-resilience-and-council.md:97`, `:204`]

**Recommendation: B.** The two steps are small beside stage 1b, and each can end the line before a comparison is paid for. SX-2 is useful
without SU2, because it gives a grid uncertainty for the OpenFOAM section case, which has none: for the study's grids; the product's mesh stays
not quantified, and one run shows its distance from the extrapolated value (3.3). Before C, the Owner should also
say whether D comes first. Answer 6 below lists what stays open before SX-4b.

**The six provisional answers of Ruling 400.** Each one is **provisional, Ruling 400; the Owner of the next plan may change it**.
[Verified: `docs/notes/rulings.md:3473`, part D4]. The choice among options A to D stays open for the next Owner.

| # | Question | Answer (provisional, Ruling 400; the Owner of the next plan may change it) |
|---|---|---|
| 1 | What is the acceptance band? | No band is set by a ruling, and 2 % and 5 % are not adopted. The rule: the SX-2 study on four grids, ratio at least 1.3, wall spacing scaled with the grid; the band is the root of the sum of the squares of the two grid uncertainties (Inferred; the CFD lens holds the veto on the label). The number is **left open**. Measured first: the grid uncertainty of the OpenFOAM section case |
| 2 | Which height does the y+ rule count? | Each code is judged on its own first point. The coarsest mesh is sized for a p95 of at most 0.8 at the first node of SU2. Written before SX-2 starts. Measured first: that p95 on the first mesh of SX-1. The layer heights stay Flagged |
| 3 | Which pin? | v8.5.0, for the emitter and the binary. It is the one pin with a measured adjoint. A needed fix that only a later version has reopens this |
| 4 | What does Grok do? | The human's allocation, recorded and not ruled: Grok does the physics and solver work, and Claude checks it claim by claim. Two conditions: no track of Grok edits `src` or `tests`; no count and no claim of completeness by Grok stands without a recount by Claude |
| 5 | Do the x64 binaries hold the AD tools? | **Left open**, handed back: Not recorded. No SX track needs it |
| 6 | Are gradients of transition or of the cavitation margin needed? | Not for options A and B, and not for stage 1b. **Left open before SX-4b** (Ruling 400 says before SX-4; Ruling 406 splits it): the next Owner rules it with the design vector and its count, the measured cost ratio, and a read of the source at the pin on whether a cavitation objective can be written. Fixed now: stage 1b passes only on a finite-difference check on three variables and five steps, against a number written first; a fully turbulent drag gradient proposes a direction and never ranks a candidate; each step is scored again by the product tiers |

Answer 6 needs the measured cost ratio. Ruling 406 (part D3) settles the order for now: SX-4a measures r, the Owner rules at the
hold, and SX-4b follows. It also names option D a screen and adds the run on the product's mesh to SX-2. These three edits are
provisional, like the answers above. [Verified: `docs/notes/rulings.md:3509`]

**Advice of the lenses that read this plan.** It is advice and decides nothing; the answers above rest on it.
[Flagged: relayed from their reads]

- CFD lens, band: fund the study, with four meshes and a refinement ratio of at least 1.3, and scale the wall spacing too.
- CFD lens, y+: judge each code on its own first point, and size the coarsest mesh for SU2.
- CFD lens, pin: v8.5.0, the only one with a measured adjoint. Rule the physics question before SX-4 (now:
  at the hold before SX-4b).
- Design-optimization lens, physics: neither gradient is needed for B or for 1b. A search of several steps needs a
  cavitation gradient. A fully turbulent drag gradient must not rank candidates. A transition gradient is not required; score each
  step again on the product tiers and record the disagreement.

**Reversibility.** High. All work is in proof folders and `src/` does not change.

**Blast radius.** The solver lock, for at most 14,400 s under B, 144,000 s under C and 10,800 s under D. These are estimates:
sums of the boxes in part 3. No user sees a change.

**Fallback if there is no ruling.** A: no SU2 run starts, SU2 stays unsupported, and this plan stays proposed.
