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
  What SU2 work could run after stage 0, for the next Owner to rule. First a mesh route and an acceptance band with a
  source; then stage 1a, SU2 against the existing OpenFOAM section case; then stage 1b, one gradient against central
  differences. Recommended: fund only the mesh route and the band, then rule again. SU2 stays an unsupported backend.
---

# SU2 in the next sessions

**Result first.** Stage 0 showed that the tools build and run on this ARM64 machine, and nothing about a foil. The next
question is a section case that matches the OpenFOAM one. Two things that it needs do not exist: a mesh route to the SU2
format, and an acceptance band with a source. This plan asks the next Owner to fund those two only, and to rule again
before any comparison.

**Limits.** SU2 is not a supported backend (Rulings 309 D2 and 374). This plan argues for no backend and claims no speed.
No number of stage 0 is a requirement, a threshold or a sizing figure here. Nothing in this plan has been run.

**Labels.** *Verified*: the author opened the cited line on 2026-12-29. *Inferred*: follows from a stated model.
*Flagged*: open, or known only from a relay. *Not recorded*: no measurement exists.
**Sources.** `SU2:` is the upstream source at tag v8.5.0, commit `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`. `OF:` is the
source under `src/` of the installed OpenFOAM v2512, build `_bd2b6720-20260127`. Every other path is in this repository.
Three long paths are shortened: `CfdRun/` is `src/CfdWorkbench.Core/CfdRun/`, `Analysis/` is
`src/CfdWorkbench.Analysis/CfdRun/`, and `w6a` is `docs/proof/w6a-valid-case/README.md`.

## 1. What stage 0 showed

**Shown, on ARM64 only:**

- SU2 v8.5.0 with algorithmic differentiation builds. [Verified: `docs/proof/su2-stage0/README.md:27`]
- Its incompressible RANS discrete adjoint with SA runs on an upstream regression case and meets that case's own
  criterion, which is on one residual. [Verified: `docs/proof/su2-stage0/README.md:28`, `:92`]
- That run matches upstream's reference values at iteration 10. [Verified: `docs/proof/su2-stage0/README.md:94`]
- OpenFOAM's own adjoint runs its stock tutorial. [Verified: `docs/proof/su2-stage0/README.md:26`]

**Not shown** [the first four: Verified: `docs/proof/su2-stage0/README.md:101-102`]:

1. No wing.
2. No 3D case.
3. No product mesh.
4. No gradient checked against finite differences.
5. No x64 result. The questions went out and no answer came back (part 5).

The adjoint started from a primal solution in the case folder. SU2's direct solver has therefore not been run to
convergence on this machine. [Verified: `docs/proof/su2-stage0/README.md:87`]

## 2. Stages 1a and 1b

### Stage 1a: does SU2 match the existing OpenFOAM section case?

The OpenFOAM side is the product's 2D section case: the root station of the example foil at 7 m/s and 3 degrees in sea
water at 15 °C. It has converged on ARM64 [Verified: `docs/proof/w6a-valid-case/README.md:53`, `:75`] and on x64
[Verified: `docs/proof/gpu-solver-time/receipt.md:150-153`, `:170-173`]. Stage 1a runs SU2 `INC_RANS` with SA on the same
case. Seven quantities must match before a force is compared:

| Quantity | OpenFOAM side, and the line that defines it | SU2 side: what must be done |
|---|---|---|
| Geometry | The product's `.dat` of the station; the C-grid puts mesh points on that polyline. [Verified: `CfdRun/SectionCase.cs:79-92`, `:143-234`; digest `w6a:49`] | The same points, through the mesh route (part 3) |
| Water | Density and viscosity from the product's table; ν = 1.1892e-6 m²/s here. [Verified: `CfdRun/OpenFoamCaseEmitter.cs:370`, `:660-663`; `w6a:53`] | Same density; dynamic viscosity = density × ν. The emitter does this. [Verified: `CfdRun/Su2CaseEmitter.cs:25`, `:34`, `:37`] |
| Reynolds number | Speed × chord / ν = 706,357. [Verified: `CfdRun/TypedCaseModel.cs:311`; `w6a:53`] | Follows from speed, chord and water. Read it back from SU2's log |
| Turbulence model | Spalart-Allmaras, with an inflow value of 3 ν. [Verified: `CfdRun/TypedCaseModel.cs:84`, `:87`; `CfdRun/OpenFoamCaseEmitter.cs:87`, `:92`, `:142`]. No `ft2` term: it is off by default, and the case does not set it. [Verified: `OF:TurbulenceModels/turbulenceModels/Base/SpalartAllmaras/SpalartAllmarasBase.C:288-296`; `CfdRun/OpenFoamCaseEmitter.cs:665-672`] | `SA_OPTIONS= NONE`, which also has no `ft2` term. [Verified: `SU2:Common/include/option_structure.hpp:1172`, `:1209`]. Write `FREESTREAM_NU_FACTOR= 3` in full |
| Transition state | Fully turbulent. It is the only mode of the case model. [Verified: `CfdRun/TypedCaseModel.cs:9`, `:88`] | No transition model. It is the default. [Verified: `SU2:Common/src/CConfig.cpp:1143`] |
| Reference area | Chord × depth for a section, not halved. [Verified: `CfdRun/TypedCaseModel.cs:105`; `Analysis/CfdCaseModels.cs:99`; `CfdRun/OpenFoamCaseEmitter.cs:377`] | A 2D mesh has unit depth, so the area is the chord. [Inferred: force per unit depth over ½ρU² × chord × 1] |
| y+ band | Wall-resolved: p95 by area at most 1, maximum at most 2. [Verified: `CfdRun/MeshGateEvaluator.cs:70-71`]. First-cell centre at 1.4 µm. [Verified: `Analysis/CfdCaseModels.cs:32-33`] | Decide first which height counts (below) |

**The y+ trap.** The two codes do not mean the same thing by y+. OpenFOAM uses the distance from the wall to the first
cell centre. [Verified: `OF:functionObjects/field/yPlus/yPlus.C:136-137`, `:161-167`]. SU2 uses the distance to the nearest
node off the wall, which is the full height of the first cell.
[Verified: `SU2:SU2_CFD/include/solvers/CFVMFlowSolverBase.inl:2607-2608`]. On the same mesh SU2's y+ is therefore about
twice OpenFOAM's. [Inferred: same wall friction, and a cell centre at half the cell height]. The x64 run measured p95 0.49990
and maximum 0.92412. [Verified: `docs/proof/gpu-solver-time/root-entry.json:103-104`]. Twice that is 1.000 and 1.85, so
SU2 would sit on the p95 limit. [Inferred: the same model]. The rule for this is written before the run.

**What differs even when all seven match.** A result has to be read with these in mind:

- SU2 stores the solution at nodes and OpenFOAM at cell centres.
  [Verified: `docs/proof/gpu-solver-time/receipt.md:53`]. The same mesh is then two discretisations.
- The two SA models limit the modified vorticity in different ways.
  [Verified: `OF:TurbulenceModels/turbulenceModels/Base/SpalartAllmaras/SpalartAllmarasBase.C:151-156`, `:270-276`;
  `SU2:SU2_CFD/include/numerics/turbulent/turb_sources.hpp:446-462`]. The size of the effect here is Not recorded.
- Both convect the turbulence variable at first order: OpenFOAM by its scheme, SU2 by default.
  [Verified: `CfdRun/OpenFoamCaseEmitter.cs:502`; `SU2:Common/src/CConfig.cpp:2069`]. SU2's scheme is still written in full.

**What a match cannot show.** Free surface, cavitation, ventilation and transition stay outside it. So do the 3D wing and
physical accuracy: two codes on one mesh can share an error.

### Stage 1b: does the gradient match? Only if 1a agrees

Stage 1b depends on 1a. If 1a does not agree inside its band, 1b does not run, because it would check the gradient of a
model that does not match the reference.

The question: on that same case, for Cl and for Cd, does the discrete-adjoint derivative with respect to **one design
variable** match central differences over decreasing steps? The proposal asks for decreasing steps and for the effect of
the mesh. [Verified: `docs/proposals/gpu-accelerated-simulation.md:131-132`]

**The variable must be a shape variable and not the angle of attack.** At the pin, the discrete adjoint registers the angle
as an input for compressible flow only. For incompressible flow it registers inlet and outlet values, and its own comment
says that external flows with a far field report zero for them.
[Verified: `SU2:SU2_CFD/src/solvers/CDiscAdjSolver.cpp:183-206`, `:242-262`]. SU2 has shape variables for a section, for example
a Hicks-Henne bump. [Verified: `SU2:config_template.cfg:2118`, `:2141`]. The optimization lens chooses the variable and its
place before the run.

## 3. For each stage: what comes first, the band, the box, the exit and the end

| Item | Mesh route (spike) | Band | Stage 1a | Stage 1b |
|---|---|---|---|---|
| **Must exist first** | One pin | The rule text, committed; one pin is not needed | The mesh route, the band, one pin, a full SU2 configuration, a rule for y+ | Stage 1a agrees; the design variable; the step sizes; the gradient band |
| **Where the band comes from** | No band: the counts must be equal | It is what this step produces | The band step. None exists today | The plateau of the central differences over at least three steps, by a rule written first |
| **Box, estimate** | 1,800 s | 5,400 s | 10,800 s | 28,800 s |
| **Exit** | Node, element and per-marker counts equal the C-grid's; SU2 reads the mesh and ends a 10-iteration run with exit 0 | A number for Cl and one for Cd with their source, or the words "not quantified" | Cl and Cd inside or outside the band, on converged runs | Each derivative inside or outside the band, with the step study |
| **What ends the line** | SU2 cannot read the mesh, or the counts differ after one repair | Not quantified, or wider than the largest useful band | No match inside the band | A gradient mismatch |

Two more findings end the line at any stage: the product needs a physics that the adjoint lacks (3.4), or a measured 3D
memory point is above this machine. No 3D memory point exists: Not recorded.

### 3.1 The mesh route and the SU2 configuration

- **No route exists for this case.** The product builds the section mesh as a `blockMesh` dictionary.
  [Verified: `CfdRun/SectionCase.cs:143-234`]. SU2 has no mesher in the product's own capability record.
  [Verified: `CfdRun/TypedCaseModel.cs:55-56`]
- **The format is simple and this repository has written it once.** A benchmark tool writes one 2D quad mesh both as a
  `polyMesh` and as an `.su2` file. [Verified: `tools/solver_time/cases.py:47-85`, `:156-170`]
- **Proposed route:** run `blockMesh`, then convert the front plane of the `polyMesh`. That keeps the points equal by
  construction. The mesh has 75,078 cells, so the SU2 file has 75,078 elements. [Inferred: the case is one cell deep;
  count from `docs/proof/gpu-solver-time/root-entry.json:18`]
- **The emitter cannot be used as it is for a section.** It is written for the half wing:
  - it halves the reference area, so both coefficients would come out doubled; [Verified: `CfdRun/Su2CaseEmitter.cs:41`
    against `CfdRun/TypedCaseModel.cs:105`; the doubling is Inferred]
  - it puts the lift direction in the third velocity component, and SU2 in 2D reads the angle from the second; the angle
    would be zero; [Verified: `CfdRun/Su2CaseEmitter.cs:35`; `SU2:Common/src/CConfig.cpp:3732-3733`; the result is Inferred]
  - it names a symmetry marker that a 2D section mesh does not have; [Verified: `CfdRun/Su2CaseEmitter.cs:48`;
    `CfdRun/SectionCase.cs:228-231`]
  - it names no mesh file and no numerical scheme; [Verified: `CfdRun/Su2CaseEmitter.cs:28-63`]
  - it writes a viscosity ratio, but SA reads its inflow from `FREESTREAM_NU_FACTOR`. The default there is 3, which equals
    the product's default only by chance. [Verified: `CfdRun/Su2CaseEmitter.cs:39`;
    `SU2:SU2_CFD/src/solvers/CTurbSASolver.cpp:114-115`; `SU2:Common/src/CConfig.cpp:1448`]

  So the spike writes its own configuration file, off-product. `src/` does not change.

### 3.2 One pin for the emitter and the binary

The emitter says v8.5.0. [Verified: `CfdRun/Su2CaseEmitter.cs:7`]. The timing table was measured with 8.6.0.
[Verified: `docs/proposals/gpu-accelerated-simulation.md:37`]. One of them must be chosen. This plan does not choose. The
facts that choose it:

| Fact | v8.5.0 | v8.6.0 |
|---|---|---|
| Built with AD on this ARM64 machine | Yes. [Verified: `docs/proof/su2-stage0/README.md:27`] | Not recorded |
| Named by the product's code | Yes. [Verified: `CfdRun/TypedCaseModel.cs:56`, `Analysis/CfdCaseModels.cs:15`, `src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs:375`] | No: a search of `src/` finds none |
| Used for the x64 timings | No | Yes. [Verified: `docs/proof/gpu-solver-time/setup.md:144`] |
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

**The step that produces one: a grid study of the OpenFOAM section case** on three meshes, by the method of the wing's
study, with the rule committed before the first run [Verified: that study did so, `docs/proof/fr086-grid-study/README.md:21`].
The rule states four things in advance:

1. How the uncertainty is computed, and what happens when it cannot be: the words "not quantified", and stage 1a does not run.
2. How the uncertainty of SU2 enters. The usual form adds independent uncertainties as squares.
   [Verified: `docs/knowledge/hydrofoil-workbench/13-validation-special-physics-and-numerical-testing.md:348-350`]. That form
   compares a simulation with data. Its use between two codes is Flagged for the CFD lens.
3. The largest band that is still useful. Without that cap, a poor grid study gives a wide band that any result passes.
4. That the band is never widened after a run, as in the earlier case.
   [Verified: `docs/proof/w6a-valid-case/README.md:96-97`]

The product cannot refine the section mesh by an option: study settings belong to the 3D structured mesher.
[Verified: `CfdRun/TypedCaseModel.cs:130-131`]. The study therefore scales the emitted dictionary by a script, off-product.
The middle mesh is the product's own, so the study also gives a fresh OpenFOAM reference under today's stop rule; the
ARM64 run stopped on an older one. [Verified: `docs/proof/w6a-valid-case/README.md:75` against
`Analysis/CfdCaseModels.cs:20-22`]. A result of "not quantified" is a real possibility, because Cl came out that way on
the wing.

**For 1b** the band is a rule too: the spread of the central differences over the steps where they stop changing. If there
is no such plateau, the check has no reference and reads "not quantified". No number exists: Not recorded.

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
- **Band, 5,400 s.** One solve took 260.9 s here for 1,614 iterations.
  [Verified: `docs/proof/w6a-valid-case/README.md:75`, `:107`]. Today's stop rule took 2,308 iterations on x64.
  [Verified: `docs/proof/gpu-solver-time/receipt.md:157`]. That gives about 373 s, and about 1,360 s for three meshes.
  [Inferred: time ∝ iterations × cells, iterations ∝ 1 / spacing, cells ∝ 1 / spacing², spacing ratio 1.3]. The box is about four times that.
- **Stage 1a, 10,800 s.** Three SU2 runs with a limit of 3,600 s each. No SU2 time exists for this section.
  [Verified: `docs/proof/gpu-solver-time/receipt.md:166`]
- **Stage 1b, 28,800 s.** Six direct runs for three central differences and two adjoint runs, each with the same limit.

When a box is used up, the step stops and records what it reached.

### 3.6 Is stage 1a a fair match at all?

Yes, with two conditions: the y+ rule is written first, and the band covers the grid error of both codes. Agreement would
then say that two codes solve the same model on the same section. The forensic review adds that two codes on one mesh share
its grid error, so agreement tests the setup and not the mesh.
[Verified: `docs/reviews/forensic-review-rev3.md:270`]

## 4. Stage 2, a 3D wing adjoint: named, not planned

Stage 2 would compute the gradient of a 3D wing. It is out of reach until all of these are true:

- stage 1a and stage 1b have both passed;
- a direct 3D SU2 run agrees with the OpenFOAM wing inside a band of its own;
- the memory of a 3D adjoint is measured on a small 3D mesh: Not recorded today;
- a ruling says which gradient the product needs (3.4);
- a ruling amends Ruling 309 D2 if any of it is to reach the product. The twelve coupling points of such a seam are listed
  under FR-228. [Verified: `docs/backlog/forensic-review-rev3.md:88-92`]

## 5. The x64 questions: handed back

The x64 machine is outside this run. Stage 0 sent it one message. [Verified: `docs/coordination/xmsg.jsonl:24`]. On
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

The human's direction for these sessions, as the Coordinator relayed it on 2026-12-29 [Flagged: no ruling for the next
sessions records it yet]:

- **Grok CLI** (`grok-4.7`, effort xhigh) does the physics and solver work. A Claude reader checks its output claim by claim.
- **Claude models** do everything else and are the authority. A different Claude model reads each branch, beside the named
  reviewers.
- **Antigravity** gets no new work.
- **Codex** authors nothing on this machine. It may read, with a brief that uses `cmd.exe` only, because its Windows
  sandbox cannot start Git Bash.

The present plan lets Grok author no code. [Verified: `docs/coordination/eight-waves-rev3.md:165`]. The next plan has to
replace that row before SX-2 starts.

### Tracks

Budgets are caps and estimates. A solver box is the one of part 3.

| Track | Work | Author | Readers | Owned path | Budget |
|---|---|---|---|---|---|
| SX-1 | The mesh route and the full SU2 configuration | Claude | Another Claude model; Test Architect; Computational Geometry | `docs/proof/su2-section-mesh/` | 80 calls, 200k tokens, 1,800 s |
| SX-2 | The band: rule first, then the OpenFOAM section grid study | Grok | Claude, claim by claim; CFD numerical verification | `docs/proof/section-grid-study/` | 100 calls, 250k tokens, 5,400 s |
| SX-3 | Stage 1a | Grok | Claude, claim by claim; CFD numerical verification; Hydrodynamicist | `docs/proof/su2-section-match/` | 100 calls, 250k tokens, 10,800 s |
| SX-4 | Stage 1b | Grok | Claude, claim by claim; Design Optimization; CFD numerical verification | `docs/proof/su2-section-gradient/` | 120 calls, 300k tokens, 28,800 s |

No track changes `src/` or `tests/`. Each solver step takes the `SOLVER-BUSY` lock.

### Order

1. The Owner rules the request below, and the pin.
2. SX-1 and SX-2 run beside each other. Their paths do not meet, and the lock orders their solver steps.
3. **Hold.** The Owner reads both results and rules on SX-3.
4. SX-3.
5. **Hold.** SX-4 runs only if stage 1a agrees and the Owner funds it.

A hold that is not passed ends the line. The proof folders stay as the record.

### Decision request for the next Owner

**Question.** Does SU2 go on after stage 0, and how far?

**Options.**

- **A. Stop here.** Stage 0 stays as the record and FR-228 closes.
- **B. Fund SX-1 and SX-2 only,** then rule again with a mesh and a band in hand.
- **C. Fund SX-1 to SX-4** as one line with the two holds as automatic gates.
- **D. Check a gradient with OpenFOAM's own adjoint instead,** on the same section. It needs no second mesh format and no
  second solver. The forensic review calls it the cheaper route to check first.
  [Verified: `docs/reviews/forensic-review-rev3.md:271`]. Stage 0 ran only its tutorial, and whether it suits this section
  is Not recorded.

**Evidence.** Parts 1 to 3. The human's proposal recommends one matched section case with the band written first.
[Verified: `docs/proposals/solver-resilience-and-council.md:97`, `:204`]

**Recommendation: B.** Each of the two steps is small and can end the line before a comparison is paid for. SX-2 is useful
without SU2, because it gives the product's section case the grid uncertainty that it lacks. Before C, the Owner should also
answer two things: does shape search need a gradient of transition or of the cavitation margin (3.4), and should D come
first?

**Reversibility.** High. All work is in proof folders and `src/` does not change.

**Blast radius.** The solver lock, for at most 7,200 s under B and 46,800 s under C. No user sees a change.

**Fallback if there is no ruling.** A: no SU2 run starts, SU2 stays unsupported, and this plan stays proposed.
