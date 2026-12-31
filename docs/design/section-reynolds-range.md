---
id: design-section-reynolds-range
title: "Design: the range of Reynolds numbers in which a section may be scored"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - documents only (CN r3c); part 1, the ceiling; part 2 is a stub
tags: [section-drag, reynolds-number, neuralfoil, xfoil, openfoam, transition, wing, candidate, ranking, fr091, fr110]
links:
  - { to: rulings, rel: implements }
  - { to: proof-fr091-section-range, rel: depends-on }
  - { to: design-wing-candidate-tip-and-taper, rel: depends-on }
  - { to: proof-spike-ana-1, rel: relates-to }
  - { to: proof-fr086-grid-study, rel: relates-to }
review-by: 2027-06-27
summary: >-
  Part 1 settles what the product does above a chord Reynolds number of one million. The stated top speed is
  computed, flagged and never ranked (B). The 2D runs (A) are not bought, and their plan stays as a record (Ruling 409). The ranked speeds
  are cut from the band of the stated root chord. It names the one home of the limit, every copy, the effect on stored results and the checks. Part 2, the strips at the tip, waits.
---

# Design: the range of Reynolds numbers in which a section may be scored

- **Status:** Proposed. Hydrodynamics, CFD numerical verification and Design optimization hold vetoes. Grok read the formulas and numbers of section 3. The author clears none.
- **Authority:** Rulings 334, 338 (item 8), 408 (part D5, T-19 and T-20) and 409 (part D4, the answers of the Owner). No ruling and no tolerance changes here.
- **Tier:** T2. **Nothing was built, tested or solved for this document.**
- **Code read at:** `7cf51dd8`. A file with a line was read, not run. *Calculated* marks arithmetic on formulas that stand here. *Inferred* marks the rest.
- **Short names:** "the note" is `docs/proof/fr091-section-range/README.md`. `SWV.Wing` is `StudioWorkspaceView.Wing.cs`. *n* is XFOIL's Ncrit. *Re* is speed × chord / viscosity.

## 0. The answers, in short

| Question | Answer | Section |
|---|---|---|
| Which way? | **B. A is not bought** (Ruling 409, D4); its plan stays as a record | 2 |
| What does a person see at 20 kn? | The drag at 20 kn with the words *Computed, not validated*. The ranking stops at the speed where the upper edge of the band of the stated root reaches the limit: 16.0 kn for the fixture in 22 °C water. Five of its eight wings then have a rank. This needs FR-199 first (section 7) | 4 |
| May a flagged point decide which wing is best? | **No.** The order also with 20 kn is shown beside it when it differs | 4.3 |
| Where does the limit live? | One literal in Core, `WingBriefCompiler.AdmittedReMax`. The 950,000 and the 19.5 kn in the Studio go | 5 |
| Do stored results change? | B: no run key, no strip and no pin of the range. A: all wing run keys | 6 |

**Three findings change what way A can do.** They are not in the note.

1. **The 16 runs do not cover the missing points.** At Re 1.5e6 the two absent XFOIL points are at n = 9, α = ±1° (the note, R7b). The 16 runs are at n = 2 and 4, α = 0, 2, 4 and 6° (the note, section 6, item 2). If all 16 pass, those two points are still absent. **Under D-1, A cannot admit Re 1.5e6, even if all S3 runs pass.**
2. **The relation that sets the inlet is a flat-plate fit.** Its source says that its use for other boundary layers is not established (section 3.2).
3. **That relation can use the whole drag tolerance alone.** At Re 1.5e6 and α = 0°, an error of 0.42 in *n* moves the XFOIL drag by 3 % (*calculated*, section 3.3). A failed run could then mean a wrong inlet and not a wrong section estimate.

## 1. The need

Re = V · c / ν, with V = knots × 0.514444 (`DisciplinePresets.cs:61`). ν comes from `src/CfdWorkbench.Analysis/IttcWater.csv`, salt water: 1.1892e-6 m²/s at 15 °C and 1.0027e-6 at 22 °C. *Calculated:*

| Root chord | Re at 20 kn, 15 °C | Re at 20 kn, 22 °C | Speed at Re 1.0e6, 15 / 22 °C | Speed at Re 1.5e6, 22 °C |
|---|---|---|---|---|
| 115 mm (as asked) | 994,972 | 1,180,035 | 20.10 / 16.95 kn | 25.42 kn |
| 120.75 mm (upper edge of the band, 1.05 × 115) | 1,044,721 | 1,239,037 | 19.14 / 16.14 kn | 24.21 kn |
| 123.2 mm (Tapered) | 1,065,918 | 1,264,177 | 18.76 / 15.82 kn | 23.73 kn |
| 130.2 mm (MoustacheSurf) | 1,126,482 | 1,336,005 | 17.75 / 14.97 kn | 22.46 kn |
| 135.8 mm (Bell) | 1,174,933 | 1,393,468 | 17.02 / 14.35 kn | 21.53 kn |

The last three roots are those of `design-wing-candidate-tip-and-taper`, section 7.1. The other five wings of the fixture have the stated root of 115.0 mm there. So **Re 1.5e6 covers 20 kn for every wing of the fixture, and 2e6 is not needed for this prompt.**

**What stops the value today.** The network computes the point. Its own hard limit is Re 1e2 to 1e10 (`NeuralFoilPolarSource.cs:48-49`, `:144`). `BracketFlags` adds a flag above 1,000,000 (`:158`). `PolarResult.AvailabilityCode` turns the flag into `ANA-POLAR-RE-OUTSIDE` (`IPolarSource.cs:32`). `StripCoupler.cs` then returns no drag. One strip without drag refuses the whole wing (`Loads.cs:75`, `MultiFidelityGoalSeeker.cs:514-533`).

**What the evidence says** (the note, R7b). Against XFOIL 6.99 on NACA 0012, the limits are |ΔCl| ≤ 0.02 and |ln Cd ratio| ≤ 0.03:

| Re | Points inside the limits | Worst ln Cd ratio | Absent XFOIL points |
|---|---|---|---|
| 1.5e6 | 37 of 37 that exist, of 39 | +0.0116 | n = 9, α = −1° and +1° |
| 2e6 | 38 of 38 that exist, of 39 | +0.0122 | n = 2, α = 0° |
| 3e6 | 39 of 39 | +0.0118 | none |

This is agreement with XFOIL, which is also the training reference of the network. **It is not validation.** An absent point refuses its Re (Ruling 334, T3-2), so the limit stays at 1e6.

It is also about NACA 0012 only. A strip with another section already carries `ANA-POLAR-SECTION-UNVALIDATED` (`StripCoupler.cs`, Ruling 117). Neither way changes that.

## 2. The two ways

| | A. The 16 OpenFOAM runs, rule as written | B. Computed and flagged |
|---|---|---|
| **At 20 kn a person sees** | Until the runs are judged: a cut, as today (19.0 kn, computed at 15 °C; 16.0 kn after FR-199 at 22 °C). If Re 1.5e6 is admitted, which D-1 does not allow: 20 kn, scored and ranked. If not: the cut stays | The drag at 20 kn, flagged. The ranking uses the speeds up to 16.0 kn (the fixture, 22 °C, after FR-199), and says so |
| **What it costs** | 16 runs, 2 more on the next grid, and a control of 13. Solver wall time: *Not recorded* (section 3.6). A case generator for a model that the product does not emit. A ruling for solver time | One build slice: no solver, no new dependency |
| **What could go wrong** | The runs miss the absent points (finding 1). The inlet relation hides the answer (findings 2 and 3). A failure would read as a fault of the estimate | A person reads the flagged number as checked. A design that is poor at 20 kn ranks first, because 20 kn does not count. A wing with a root over the band can be left without a rank: three of the eight in the fixture |
| **What limits the harm** | The control at Re 1e6 stops the plan before the 16 runs | The flag stands beside the number. The order with 20 kn is shown when it differs. The flagged value has its own type, so no ranking can read it |
| **What it can never say** | "Validated": it compares two models with each other | "Validated" or "checked" |
| **Reversible** | A raised limit changes run keys (section 6) | Yes: remove one display member |

**B is the way. A is not bought** (Ruling 409, D4). B gives the person 20 kn with an honest label. Under D-1, A cannot admit Re 1.5e6, even if all S3 runs pass, and a run that can change no decision is not bought. A reopens only with a way to supply the two absent points under the rule as written.

**Refused here:** to admit Re 1.5e6 for n = 2 and 4 only, because the wing drag samples only those two. All 26 points pass there, but that rule would be made after its result was seen.

## 3. The run plan of way A

**A record: way A is not bought** (Ruling 409, D4), neither the 16 runs nor the control. The plan stays whole for the day when the two absent points can be supplied. It then needs a new ruling, its own contract and `SOLVER-BUSY`. Everything in this section is fixed before a run. A change after the first run voids the plan.

### 3.1 The sequence

| Step | Runs | What it decides |
|---|---|---|
| S0. The judge | none | The judging script must fail on two planted faults (section 3.5) |
| S1. Control, grid | 7: Re 1e6, n = 4, α = 0° and 6°, on grids G1, G2 and G3; then α = 6° again on the chosen grid with the far field at 1,000 chords | The numerical uncertainty, and which grid is used after it |
| S2. Control, reference | 6 more on the chosen grid: Re 1e6, n = 2 at α = 0, 2, 4, 6°; n = 4 at α = 2, 4° | With S1 this gives 8 points where XFOIL is complete and the estimate is already admitted. **If one fails, the plan stops: the runs cannot measure 3 %** |
| S3. Re 1.5e6 | 8 of the 16: n = 2 and 4, α = 0, 2, 4, 6°. Then 2 more on the next grid: n = 2, α = 0° and 6° | Re 1.5e6, as section 3.5 says |
| S4. Re 2e6 | the other 8 | Only if Re 1.5e6 is admitted, because the range must be unbroken. This prompt does not need it |

The control is 13 runs beyond the 16, and S3 adds 2. They relax nothing: they can only stop the plan or show its uncertainty. None of them is bought (D-2).

### 3.2 The inlet relation, confirmed from its source

**Source, opened:** L. M. Mack, *Transition and Laminar Instability*, JPL Publication 77-15 (NASA-CR-153203), 15 May 1977, printed page 48 (PDF page 57), equation 95. `https://ntrs.nasa.gov/citations/19770017114`. Read in the text layer of the PDF:

> n = −8.43 − 2.4 ln T

- T is a **fraction**: the root-mean-square velocity fluctuation over the free-stream speed. With all three components it is √((u′² + v′² + w′²)/3) / U.
- **Range.** Below T = 0.1 % sound controls transition in a tunnel, and the data curve is level. The equation describes the sloping part, T > 0.1 %, which is n < 8.15 (*calculated*).
- **Limit of use.** The page after it says that validity for boundary layers other than on a flat plate "cannot be determined" until such data exist.
- A second document that was opened, TNO 2021 R12123 (its equation 3.1), uses the same constants with XFOIL and gives n of about 4 for 0.55 %.

So the note's quotation was right. *Calculated*, T = exp(−(n + 8.43) / 2.4):

| n | T | In the range of the source? |
|---|---|---|
| 2 | 1.2961 % | yes |
| 4 | 0.5633 % | yes |
| 9 | 0.0701 % | **no**: under 0.1 % |

**So the two absent points at n = 9 have no inlet value that this source supports.**

### 3.3 How much of the tolerance the relation can use

From the committed R7 polars, s = ln(Cd at n = 2 / Cd at n = 4) / 2 is the change of ln Cd for one unit of *n*. Then δn = 0.03 / s uses the whole tolerance. The matching relative error of T is exp(δn / 2.4) − 1. *Calculated* at Re 1.5e6:

| α | Cd, n = 2 | Cd, n = 4 | s | δn | Error of T |
|---|---|---|---|---|---|
| 0° | 0.00789 | 0.00684 | 0.0714 | 0.42 | 19 % |
| 2° | 0.00822 | 0.00715 | 0.0697 | 0.43 | 20 % |
| 4° | 0.00890 | 0.00794 | 0.0571 | 0.53 | 24 % |
| 6° | 0.00977 | 0.00907 | 0.0372 | 0.81 | 40 % |

The slope is a mean over n = 2 to 4. The transition model also has its own correlation of T with transition onset. It was not fitted to this equation (*Inferred*). Therefore a miss in S2 is a likely result, and it says nothing about NeuralFoil.

### 3.4 The case

| Item | Value | Source or formula |
|---|---|---|
| Solver, model | `simpleFoam`, `kOmegaSSTLM`, OpenFOAM v2512 | the note, section 6. The product has only `SpalartAllmaras` and `KOmegaSst` (`TypedCaseModel.cs:5`), so the case comes from a script in the proof folder |
| Section | root section of `FoilSource.NewDefault()`, the product's own `.dat`, chord 0.12 m, sharp trailing edge | the note, section 6. `SectionCase.FromDat` refuses an open edge. `assume:` this section has a sharp one; if not, the case is refused before a run |
| Water | salt, 15 °C, ν = 1.1892e-6 | the table |
| Speed | U = Re ν / c: 9.910, 14.865 and 19.820 m/s for Re 1e6, 1.5e6 and 2e6 | *calculated*. The flow is incompressible, so only Re matters |
| Domain | C-grid, far field at **500 chords. Outlet also at 500 chords** (the product's is at 24, `CfdCaseModels.cs`, `SectionDomain`). One run at 1,000 chords, α = 6°, counts in the third of section 3.5. The `checkMesh` limits are named below | The bias of lift is about c / (2R) (the same place). At the product's 50 chords that is 1 %, or 0.0065 at Cl 0.65: a third of the Cl limit. At 500 chords it is 0.00065 |
| Turbulence at the inlet | k = 1.5 (T U)²; ω = k / ν, so that ν_t / ν = 1. **γ = 1; Re_θt = 410 (n = 2), 842 (n = 4)** | the definition of T, and of ω in SST. Re_θt: the transition model's own correlation with T at zero pressure gradient, *calculated*. The two are fixed before a run |
| **Sustaining terms** | `decayControl yes`, with `kInf` and `omegaInf` equal to the inlet values. **ω at mid-layer, x/c = 0.9, is at least 3 ω_inf, or the plan stops** | see below |
| Schemes | second-order upwind for U, k, ω, γ and Re_θt | set here. The product's 2D case uses first order for its turbulence variable (`docs/proof/w6a-valid-case/README.md:55`) |

Inlet values, *calculated*:

| Re | n | U (m/s) | k (m²/s²) | ω (1/s) |
|---|---|---|---|---|
| 1e6 | 2 / 4 | 9.910 | 0.02475 / 0.00467 | 20,809 / 3,930 |
| 1.5e6 | 2 / 4 | 14.865 | 0.05568 / 0.01052 | 46,819 / 8,843 |
| 2e6 | 2 / 4 | 19.820 | 0.09898 / 0.01870 | 83,234 / 15,721 |

**Why the sustaining terms are needed.** The model destroys free-stream turbulence on its way to the nose. From dk/dt = −β* k ω and dω/dt = −β ω², with x = U t:

T(x) / T(0) = (1 + β ω₀ x / U)^(−β* / 2β), β* = 0.09, β = 0.0828.

*Calculated* at Re 1.5e6 over only 50 chords, with ν_t / ν = 1: 1.8 % of the inlet value arrives for n = 2, and 4.5 % for n = 4. With ν_t / ν = 10 it is 6.4 % and 15.6 %. Over the 500 chords of this plan, with ν_t / ν = 1, it is 0.53 % and 1.30 %. Without the terms, the runs would test another *n*.

The v2512 source of `kOmegaSSTBase.C` has `decayControl`, `kInf` and `omegaInf`, and adds β* ω_inf k_inf and β ω_inf² to the two equations. `kOmegaSSTLM.C` calls the parent for both k terms. Both files were read through a page reader, not byte for byte. That the transition model takes the switch from its parent is **Verified by the CFD lens** in the installed v2512 source: `kOmegaSSTLM.H:110`, `kOmegaSSTLM.C:608`, `kOmegaSSTBase.C:584` and `:609`. **Check in S1: T at one chord upstream of the nose is within 2 % of the table in 3.2, or the run does not count.** The check divides by the free-stream speed U, not by the local speed.

**The terms also act inside the boundary layer.** There they can hold ω up where the flow should set it. In units of U / c, ω_inf = 1.5 T² Re: 378 for n = 2 and 71 for n = 4 at Re 1.5e6, and 252 and 48 at Re 1e6 (*calculated*). The CFD lens puts ω at mid-layer near 31 in the same units, from the log law (*Inferred*). So the check on ω in the table may well stop the plan.

NASA used the same terms with ν_t / ν = 1 for this kind of model on an airfoil: B. S. Venkatachari and others, *Toward Verification of the γ-Reθ Transition Model in OVERFLOW and FUN3D*, 2022, NTRS 20220006712, opened, section III and Table 5. Its far field stood at 1,000 chords.

**The first cell.** The bound: **y+ at the first cell centre at most 1.0 at every wall face.** The target for the plan is 0.5. The product's 2D case measured a maximum of 0.924 at 1.4 µm, U = 7 m/s, c = 0.12 m, Re 706,357, α = 3° (`docs/proof/w6a-valid-case/README.md:101`). With y+ = y u_τ / ν, u_τ ∝ U √C_f and C_f ∝ Re^(−0.2), *calculated*. The power −0.2 is a planning estimate without a source here; the y+ that each run measures decides:

| Re | y+ maximum with the product's 1.4 µm | y for y+ = 0.5 |
|---|---|---|
| 1e6 | 1.26 | 0.55 µm (4.6e-6 c) |
| 1.5e6 | 1.82 | 0.385 µm (3.2e-6 c) |
| 2e6 | 2.36 | 0.30 µm (2.5e-6 c) |

**So the product's 2D mesh cannot be used as it is.** The scaling is for one angle and a fully turbulent layer; S1 measures y+ at 6°.

**The `checkMesh` limits.** They are the product's, from `MeshGateEvaluator.cs:59-61` and `:83`: non-orthogonality at most 70°, internal skewness 4, boundary skewness 20, face weight at least 0.05. Every cell volume is positive. No check fails, other than the two that `IsReportOnlyCheck` (`:283-285`) only reports: small determinant and concave cells. So the aspect ratio stays at most 1,000, where `checkMesh` fails it (`StructuredWingMesh.cs:49`). Along the wake cut, with the outlet at 500 chords and the wake law of the product, it is near 0.095 × 500 / 0.02 = 2,400 (CFD lens, *Inferred*). The script sets the wake cell before S1, or the plan stops.

**The grids.** G1 has the chordwise spacings of `SectionCase` (436 wall faces) and the first cell above, with one cap. The product's largest spacing is 0.008 c (`SectionCase.cs:38`). The first layer is twice the height y of its centre. The aspect ratio is then about 870 at Re 1e6, but 1,250 at 1.5e6 and 1,600 at 2e6 (*calculated*). There the largest spacing is cut to 1,000 first layers: 0.0064 c and 0.005 c. G2 and G3 divide every spacing by 1.5 and 2.25, the first cell too. Each has a wall-normal growth of at most 1.1, 1.066 and 1.043. The cell counts are read from `checkMesh`. NASA's study found that skin friction on the upper surface at 5° needed more than its fifth level, which has 1,409 chordwise points and 193 normal to the wall (its Table 5). G3 has about 981 chordwise (436 × 2.25), and more where the cap acts. **So G3 may not be fine enough, and S1 can say so.**

### 3.5 What stops a run, and what a result means

**A run counts** when all of these hold:

1. It ends before 6,000 iterations (`CfdCaseModels.SectionMaxIterations`).
2. Every initial residual is at most 1e-5.
3. Over the last 500 iterations the half-range of Cl is at most 0.002, and that of ln Cd at most 0.003: a tenth of each limit. **In S1: 0.0002 in Cl and 0.0003 in ln Cd**, because the grid differences are smaller than the limits.
4. y+ is at most 1.0 at every face, the `checkMesh` limits hold, and T upstream of the nose passes its check.

**A run that does not converge** is an absent point. It is reported. It is not run again with other numerics, more iterations or a wider band. Its Re stays refused. A crash of the machine allows one repeat with the same files.

**Numerical uncertainty (S1).** It is computed by the rule of `docs/proof/fr086-grid-study/README.md`, for Cl and for ln Cd: observed order credited only from 0.5 to 2.1, its safety factors, and *not quantified* for a divergent or oscillating series. **Not quantified stops the plan.** The rule gives the uncertainty U of the finest grid only. For the middle grid, **U(G2) = U(G3) + |G2 − G3|**. The change from 500 to 1,000 chords at α = 6° is added. The sum must be at most a **third** of each limit: 0.0067 in Cl and 0.01 in ln Cd. G2 is used for the rest if its sum is under that; else G3; else the plan stops.

**The uncertainty after S1** is carried from Re 1e6, n = 4; it is not quantified at another Re or *n*. S3 adds the next grid at n = 2, α = 0° and 6°: G3 if G2 is in use, else one grid finer by 1.5. That difference is printed beside the comparison.

**The comparison.** The reference is the run. The candidate is NeuralFoil on the fit of **the same `.dat`**. The limits are those of the note, section 4, at every point: |ΔCl| ≤ 0.02 and |ln Cd ratio| ≤ 0.03. The uncertainty is printed beside each difference. It never widens a limit. In S2 the run is compared with the committed XFOIL polar **and** with NeuralFoil, and both must pass. The XFOIL polar is for the built-in NACA 0012, whose trailing edge may differ. So before S1, NeuralFoil on both shapes must agree within 0.01 in ln Cd at the 8 control points. That needs no solver.

| Result | What it means |
|---|---|
| S1 or S2 fails | The method cannot measure the tolerance here. Nothing is said about the estimate. The limit stays, and way B stays |
| A point of S3 fails, or is absent | Re 1.5e6 is refused. S4 does not start |
| All 8 of S3 pass | The estimate agrees with a second model at n = 2 and 4. **The two XFOIL points at n = 9 are still absent.** Re 1.5e6 stays refused (D-1) |

**An absent XFOIL point stays absent.** A run fills it only at the same Re, *n* and α. At n = 9 the source gives no inlet value (section 3.2).

**The tests that the plan can fail** (S0, no solver). (1) In a copy of a passing table, one ln Cd ratio set to 0.031 must be refused, and one ΔCl set to 0.021 must be refused. A ratio of 0.029 must pass. (2) A table for n = 4 judged against the polar for n = 2 must be refused. At Re 1e6 and α = 0° the two differ by 0.154 in ln Cd (*calculated*).

### 3.6 The price

| Item | Value |
|---|---|
| Wall time of one `kOmegaSSTLM` run | **Not recorded.** No such OpenFOAM run was found in this repository |
| Nearest measured run | 260.9 s: the product's 2D case, 1,614 iterations, one rank, another turbulence model, a coarser wall (`docs/proof/w6a-valid-case/README.md:16`, `:107`). It is not an estimate for these runs |
| How the price becomes known | The first run of S1 (G1, α = 0°) is timed. The Owner gets that time, with the counts of cells and iterations, before the next run |
| Number of runs | 13 for the control, 10 for Re 1.5e6, 8 for Re 2e6 |

## 4. Way B: computed, flagged and not ranked

### 4.1 The rule

1. **One set of ranking speeds, cut once.** The top speed is cut so that a chosen root stays at or under the limit (Ruling 409, D4): (i) **The brief states a root chord:** the cut is taken from the upper edge of its band, **1.05 times the stated root** (`docs/design/wing-candidate-tip-and-taper.md:142`: met within 5 %). (ii) **No root is stated, or no candidate is inside the band:** the cut is taken from the largest root among the candidates. (iii) **A wing whose root is over the limit at a ranked speed has no rank**, and its row says why (section 4.3). If no wing has a rank, none is named best, and the row says so. (iv) No outlier is found by a statistic. Such a rule would change with the candidates. The reason: the root of 135.8 mm would cut the fixture to 14.0 kn at 22 °C, and it is 18 % over the stated root. A wing that misses a stated request must not narrow the range for those that meet it. Today the cut comes from the root of the brief and from 950,000 (`SWV.Wing:1363-1372`). An exact tie in drag keeps today's order: the higher critical cavitation speed at the ranked speeds, then the surface hash, then the name (`MultiFidelityGoalSeeker.cs:656-662`). The shown speed never breaks a tie. A ranking needs three distinct speeds after the cut; else no wing is named best. The row gives the range ranked beside the range asked.
2. **A stated top speed that was cut is also computed, as a shown speed.** Its place is a separate optional list, `ShownSpeedsKn`. It is **not** a fourth entry of `OperatingTargets`. Many readers take the middle entry as cruise and the last as the top speed: for example `MultiFidelityGoalSeeker.cs:426` and `:585`, `Tier1StationScreener.cs:64-66`, `CouncilComputeBarrier.cs:158`, `StudioWorkspaceView.axaml.cs:5250`. A fourth entry would change cruise in silence.
3. **Its section drag is a type of its own.** `FlaggedSectionDrag` holds the drag at n = 2 and 4, the highest Re, the number of strips above the limit and the code `ANA-POLAR-RE-ABOVE-CHECKED`. `Loads.WingDrag` does not change and still refuses. So a flagged value cannot enter a mean, a ranking or the optimizer by accident.
4. **It has a bound: Re 1.5e6.** That is the next Re at which reference polars exist. Above it there is no value, as today. At 22 °C a root of 115 mm reaches it at 25.4 kn.
5. **The low side does not change.** Under 50,000 a strip stays refused (part 2).

**What the fixture gets.** *Calculated*: 1.05 × 115 = 120.75 mm, limit 1e6, steps of 0.5 kn, first speed 11 kn:

| Water | Ranked speeds | Re at the first, middle and top speed: 115 mm | 123.2 mm | 130.2 mm | 135.8 mm | Wings under the limit |
|---|---|---|---|---|---|---|
| 22 °C | 11, 13.5, 16.0 kn | 649,019; 796,524; 944,028 | 695,297; 853,319; **1,011,341** | 734,803; 901,803; **1,068,804** | 766,407; 940,591; **1,114,774** | 8, 8 and **5** of 8 |
| 15 °C | 11, 15, 19.0 kn | 547,235; 746,229; 945,224 | 586,255; 799,439; **1,012,622** | 619,565; 844,861; **1,070,158** | 646,213; 881,199; **1,116,186** | 8, 8 and **5** of 8 |

**So five of the eight wings can have a rank:** Elliptical, ReflexHighAspect, LowSweepHighCamber, SweptInflectedSurf and StraightMedian, each with a root of 115.0 mm. Tapered (+7 %), MoustacheSurf (+13 %) and Bell (+18 %) have none. These are the roots that the sizer of CN r3b is expected to give (*Inferred*: that design, section 7.1, by hand). The sizer holds the stated root, and lets it leave the band only when a limit binds. The three stand at the limit of the aspect ratio (10.94) and at the least area (700 cm²), so their root gave way. Whether the five are feasible in lift and trim is not known; the goal seeker decides it.

**When only one wing has a rank**, nothing is compared. It keeps rank 1, and the line under the ranking says that it stands alone (section 4.2).

### 4.2 The words, and where they stand

| Surface | Text |
|---|---|
| Row of the shown speed: candidate pane, CLI | {speed} kn: drag {n2} to {n4} (Ncrit 2, 4). Computed, not validated: Re {re} is above {limit}, the top of the unbroken range in which the section estimate agrees with XFOIL on NACA 0012. Not used to rank. |
| Under the ranking | Ranked at {speeds} kn. {speed} kn is not counted. |
| Under the ranking, when the order differs (display only) | With {speed} kn counted, {wing} would be first. That value is not validated. |
| Row of a wing that is first but barred by D-3 | {wing}: first at the ranked speeds, not named best. {Trim / cavitation} screen at {speed} kn: {value}. Lattice or panel screen, not validated. |
| Row of a wing with no rank because of its root | No rank: with a root chord of {root} mm, Re is {re} at {speed} kn, above {limit}, the top of the checked range of the section estimate. The wing was not judged at that speed. |
| Under the ranking, when one wing has a rank | Only {wing} has a rank at {speeds} kn. It was not compared with another wing. |
| Under the ranking, when no wing has a rank | No wing is named best: none has a rank at {speeds} kn. |
| Request row, top speed | Changed: top speed. Asked {asked} kn, ranked up to {built} kn. {asked} kn is computed and shown. |
| Analysis pane, a strip above the limit | Re_local {re} above the checked range {min} to {max}. Section drag {n2} to {n4} (Ncrit 2, 4): computed, not validated. Not used to rank. |
| Above Re 1.5e6 | No drag at {speed} kn: Re {re} is above {bound}. |

"Would be first" is display only: no rank, no pick and no stored order reads it. The strip text replaces COPY-323 there, because COPY-323 ends "cd not extrapolated" (`Labels.cs:259`). COPY-323 stays for a strip under the range and for one above Re 1.5e6. The strip shows neither COPY-362 nor the training-range sentence of `Labels.cs:343`.

The Coordinator gives the COPY numbers. No text says *validated*, *verified*, *accurate* or *within tolerance* of such a value.

### 4.3 Why it may not decide which wing is best

- The reason is the rule, not the size of the error. At Re 1.5e6 the 37 points that exist agree with XFOIL within 1.2 % in drag, on NACA 0012. But an absent point refuses its Re, and a ranking by such a value would admit the Re by another door. When the first wing is barred, the rule under *What does count at the shown speed* says which wing is named.
- **The set of ranking speeds is the same for every wing.** If a wing could drop a speed at which its root is over the limit, a larger root would remove its own worst point and buy a lower mean drag. The cut from the band of the stated root keeps every wing inside the band under the limit, but not every candidate. A wing whose root is over the limit at a *ranking* speed gets no rank: it does not lose one speed. It is shown with `ANA-POLAR-RE-ABOVE-CHECKED`. Today it is refused. Such a wing is not infeasible. Its state is *not scored*, with the code; it counts neither as feasible nor as infeasible.
- **A ranking needs three distinct speeds after the cut** (section 4.1). Today `MultiFidelityGoalSeeker.cs:95` requires two targets.
- **What does count at the shown speed:** trim and cavitation. They come from the lattice and the panel method, not from the section estimate. A wing that cannot trim, or whose cavitation margin is under zero or missing at the stated top speed, is not named best (D-3). They may bar a wing; they never promote one. The barred wing keeps its rank, and the row says why. **If the first wing is barred, the next wing in rank that passes trim and the cavitation screen at the shown speed is named "best of the wings that pass the screens at {speed} kn". It keeps its rank, and its row names the barred wing. If none passes, none is named.** (Hydrodynamics and design-optimization lenses.)
- **What does not count:** the confidence of the network and the spread between n = 2 and 4 at that speed. They are shown.
- **The cost, stated.** The best wing is best for the ranked speeds, not for 20 kn. The line about the other order tells the person when that matters.

The optimizer (`OptimizationEngine.cs:621-622`) still refuses such a point. It gets no shown speed in this slice.

## 5. One limit, one place

**The home:** `WingBriefCompiler.AdmittedReMax` in Core. `DisciplinePresets` reads it already, and Analysis can read Core but Core cannot read Analysis. `NeuralFoilPolarSource.ReynoldsMin` and `ReynoldsMax` become constants that are equal by definition. The check of the rule stays in Analysis and pins the value.

| Copy found | Value | After |
|---|---|---|
| `NeuralFoilPolarSource.cs:38-39` | 50,000 and 1,000,000 | reads Core |
| `WingBriefCompiler.cs:13-14` | the same | **the one literal** |
| `DisciplinePresets.cs:68-69` | reads Core | unchanged |
| `SWV.Wing:1363`, `:1371`, `:1372`, `:1397` | **950,000** | reads Core |
| `SWV.Wing:1372` | **19.5 kn**, a second cap on the speed | removed |
| `Labels.cs:223` (COPY-318), `:265` (COPY-362) | "5 × 10⁴ to 10⁶" as text | formatted from the constants; also their rows in `DESIGN.md:631`, `:675` |
| `InfeasibleParameterGriller.cs:892` | 50,000 | reads Core; the file is on loan to CN r3b |
| `EngineeringExplainCatalog.cs:317` | "25 kn exceeds 1e6 root Re" | text; corrected with the build |
| `KnowledgeCorpus.json:51` | **"2e5 to 2e6"**, wrong at both ends | corrected in CN r3b, which has the line on loan, with a check against the two constants (Ruling 409, D4) |
| `OptimizationValidator.cs:160-161` | a comment that explains 18 kn by 1e6 | unchanged |
| Tests with the number | `StudioWave5SeamlessUxTests.cs:57`; `CfdRunModelTests.cs:237-246`; `WingGoalSeekerTests.cs:112-115`; `DxSectionTests.cs:553-585`; `PolarNumericsTests.cs:188`; `MultiModelRigorCouncilTests.cs:621`; `SectionRangeTests.cs:73`, `:93` | they stay literal: they are the pins |
| `docs/specs/ai-multi-section-wing-goal-seeking.md:47`, `:384`, `:392` | the range as text | unchanged while the value is |

**Readers of the limit:** `GoalFeasibility.cs:153-154`, `AnalysisProjection.cs:583-585`, `SectionDisplay.cs:243-245`, `Tier1StationScreener.cs:11` and `:88-96`, `CouncilComputeBarrier.cs:121`, `MultiModelRigorCouncil.cs:754`, `WingCandidatePane.cs:309`, `WingCouncilBenchmarkRunner.cs:43` (the low side).

**Why 950,000 goes.** It is the limit with 5 % taken off, and no source was found for the 5 %. It does not protect the larger roots either: at the 19.0 kn that it gives in 15 °C water, a root of 123.2 mm is at Re 1,012,622 (*calculated*). With the cut of section 4.1 the fixture gets 16.0 kn at 22 °C and 19.0 kn at 15 °C, the same top speeds as today's cut gives from 115 mm and 950,000. Both margins together, 1.05 and 950,000, would give 15.0 and 18.0 kn. A brief that states no root can get other speeds than today (D-4).

**Wrong words that were found, for GV:**

- `Labels.cs:343` tells the reader of `ANA-POLAR-RE-OUTSIDE` that Re is outside the *training* range, 1e2 to 1e10. At Re 1.18e6 that is false.
- `CouncilComputeBarrier.cs:136` files every wing without section drag under `tip-re-lsb`. A root over the ceiling is then reported as a tip problem.
- COPY-318 says "Inside the **validated** bracket". The note says that agreement with XFOIL is not validation. The build of way B changes it (D-5).

## 6. Stored results

| Record | Way B | Way A, if the limit rises |
|---|---|---|
| Wing run, its key and strips | **No change.** The strip keeps *no value* and its code. The flagged drag is derived when shown and never stored in a strip | The range is not in the run key (`RunRecord.cs:193-215`), so the version in `MethodRecord.cs:21` **must rise**. All stored wing runs then read *Historical*. If it does not, `AnalysisService.StoredCompleted` returns the old run without drag as current |
| Goal state | No change | New goals store the new bound (`DisciplinePresets.cs:649`, `SetupRecords.cs:402`) and get another hash. Old ones keep theirs. The feasibility cell reads the source, not the stored bound (`GoalFeasibility.cs:151-154`) |
| Brief | `shownSpeedsKn`, written and hashed only when present. A brief without it keeps its bytes and hash | Its hash does not hold the range (`WingBriefCompiler.cs:239-254`). The stored flag `InsideAdmittedReBracket` keeps its old meaning |
| Goal-seek and council report | One optional list of shown points. Absent reads *Not recorded* | Council prompts that name the range change (`MultiModelRigorCouncil.cs:754`), and so do their hashes |
| Pins | none for the range. The Studio pin at `StudioWave5SeamlessUxTests.cs:57`, by D-4 | the tests of section 5; `LatticeFixtureTests.cs:58` (the method version) |

**What an older build does.**

- *Way B.* It opens a project file and shows the refusal, which is still true. This is why the flagged value is not stored in the strip. An older build ignores a flag code that it does not know, and prints "inside" for every strip that has a drag value (`AnalysisProjection.cs:582-583`).
- A wing file with a shown speed is written with `schemaVersion` 3. The builds before CN r3b accept only 1 (`WingGoalSeekVerb.cs:711`) and CN r3b accepts 1 and 2, so both refuse it with `WING-ARTIFACT-INVALID`. They never drop the member in silence.
- *Way A.* It reads the new runs as *Historical* and prints "inside 5 × 10⁴ to 1 × 10⁶" for a strip at 1.18e6. That sentence would be false, and no change can reach an older build.

**Found:** commit `80b588f9` moved the lower limit from 2e5 to 5e4 and did not raise the method version. A run stored before it, with strips from 5e4 to 2e5, can still be returned as current without drag (*Inferred* from the code; not reproduced). A row for GV.

## 7. What CN r3b shows meanwhile

No word of this design is needed for CN r3b. It shows the two rows of Ruling 408 with today's cut. For the fixture, *calculated* with a root of 115 mm:

| Row | 15 °C | 22 °C, after FR-199 | Code (proposed) |
|---|---|---|---|
| First speed | asked 10, built 11 kn: *overridden* | the same | `WING-SPEED-LIFT` |
| Top speed | asked 20, built 19.0 kn: *overridden* | asked 20, built 16.0 kn: *overridden* | `WING-SPEED-RE-CEILING` |

**The 22 °C values hold only when the brief carries the stated water.** The Studio passes none today (`SWV.Wing:1259-1275`, FR-199): it computes at 15 °C and cuts to 19.0 kn, where the root in 22 °C water is at Re 1,121,033, unflagged. **The Studio half of FR-199 is a small ST round of its own** (Ruling 409, D4). It runs before CN r3b when it can, else right after it. Until it has joined, CN r3b says which water it used. **The way B build is a CN round after both.** Without FR-199 the new cut would rank 19.0 kn, computed at 15 °C, at a true Re of 1,121,033 for this root.

The first speed is from Ruling 408. If CN r3b chooses other names, its names stand. **After way B the top-speed row stays *overridden***, with the highest ranked speed as *built*: 16.0 kn for the fixture at 22 °C. A shown speed is not a met request.

## 8. The checks of the later build

None was run. Each is red first, on its own assertion. **A compile failure is not a red** (Ruling 335). So where the table says that a type or a member does not exist, the build first adds it empty. Checks 2 to 6 and 8 also assert that the shown speed has its value or its code, so they are red while the type is empty.

| # | Name, project | What it asserts | Red on `main` because | Planted fault |
|---|---|---|---|---|
| 1 | `SectionRange_OneLiteral`, Core | No file under `src` but `WingBriefCompiler.cs` holds 950,000, or the ceiling as a Reynolds literal. The list of allowed other uses of 1,000,000 is in the test | the Studio holds 950,000; the polar source holds 1,000,000 | put 950,000 back in the Studio |
| 2 | `WingShownSpeed_IsComputedFlaggedAndNotRanked`, Analysis | The fixture at 22 °C has a value at 20 kn with the code. The weighted drag is bit-equal to a run without the shown speed | no shown speed exists | add the shown drag to the mean |
| 3 | `WingShownSpeed_LargerRootDoesNotBuyRank`, Analysis | Two wings; the larger root is over the limit at a ranking speed. It has no rank, and the other keeps its speeds and its rank | today the wing is refused, with another code and no value | drop the speed from that wing's mean |
| 4 | `WingShownSpeed_AboveBoundHasNoValue`, Analysis | Re 1,500,001 gives no value; 1,500,000 gives a flagged one | no such type exists | remove the bound |
| 5 | `WingShownSpeed_CruiseAndTopKeepTheirMeaning`, Core | With a shown speed, the middle and the last target are those of the same brief without it | no such member exists | append the speed to `OperatingTargets` |
| 6 | `WingShownSpeed_StoredFiles`, Core | A brief without the member keeps its bytes and hash. The hash is a literal taken from main. With it, the version is 3 | version 3 does not exist | write the member as null |
| 7 | `WingShownSpeed_WordsNeverClaim`, Desktop | The row holds *not validated* and *Not used to rank*, and none of the refused words of section 4.2 | no such row exists | remove the flag from the row |
| 8 | `WingShownSpeed_OrderIsThatOfTheRankedSpeeds`, Analysis | Two wings whose order differs only at the shown speed keep the order, Pareto rank and pick of the run without it | no shown speed exists | feed the shown speed into the cavitation speed |
| 9 | `WingShownSpeed_BarredWingKeepsRankAndSaysWhy`, Desktop | A wing that is first at the ranked speeds and fails the trim or the cavitation screen at the shown speed, or has no cavitation value there, keeps rank 1, is not named best, and its row holds the text of section 4.2, with "Lattice or panel screen, not validated". No other wing gets a better rank | no such row exists | let the barred wing be named best |
| 10 | `WingShownSpeed_CutComesFromTheStatedRoot`, Analysis | A candidate whose root is over the limit at the top ranked speed does not lower that speed and has no rank. A root outside the band but under the limit keeps its rank. With no stated root, or no candidate inside the band, the largest root cuts | the cut comes from the root of the brief, in the Studio only | take the largest root although a root is stated |

**The test that pins the range.** `NeuralFoil_Fr091_AdmittedRangeIsTheSection4Rule_Ncrit249` (`SectionRangeTests.cs:68-97`) **says the same after way B**: the rule admits 50,000 to 1,000,000, and the constants equal it. It must stay green without an edit; an edit is a reason to refuse the build. Under way A it reads XFOIL polars only, so it would fail on a raised limit. The new reference would need a branch of its own there, written in the same commit as the judged table. Way A is not bought, so none is written.

## 9. The build

**Precondition: the Studio half of FR-199 and CN r3b have both joined**, so that the brief carries the stated water (section 7). Then one CN round, in this order: (1) the empty type and member, and checks 1 to 10, red on their assertions; (2) the one literal and its readers; (3) the flagged type and the shown speed in Core and Analysis; (4) the files; (5) the pane, the CLI and the copy, with the words of D-5 and a sweep of every other "validated bracket" (`Labels.cs:223` and `:264-267` are the floor), and the ST files on loan. Each scoring of a shown speed emits one event with the count of strips above the limit and the highest Re. It holds no prompt text.

## 10. Part 2: strips under the range, at a rounded tip (stub)

**Not started.** It waits on **commit 1 of CN r3b**. That commit gives, from the product code, at 15 °C and 22 °C and at each speed, which wings the scoring refuses and for which strip. Until then Ruling 334 (T3-3) holds: such strips stay refused with their code, and no part of the tip is cut away.

## 11. Answers and limits

### 11.1 The answers of the Owner

**All are answered by Ruling 409, part D4.** The last column holds the positions that the lenses gave before it (H hydrodynamics, C CFD numerical verification, O design optimization).

| # | Question | Answer | Positions |
|---|---|---|---|
| D-1 | If all 8 runs at Re 1.5e6 pass, is that Re admitted while two XFOIL points at n = 9 are absent? The note says that the runs decide (R7, item 5). Ruling 334 says that every point at n = 2, 4 and 9 must pass | **No.** An absent point refuses its Re (Ruling 334). There is no ruling on the 37 points that exist | H: no. C: no; Ruling 334 names n = 9. C asks for no new ruling on the 37 points |
| D-2 | May way A use solver time, and may it add the 13 control runs before the 16, and 2 runs in S3? | **No solver time**, for the 16 or the 13. The plan stays as a record. It reopens only with a way to supply the two absent points under the rule as written | C: no run. Under D-1 the runs cannot admit, and a miss of the control is likely. If it is funded, S0 to S2 only |
| D-3 | May trim and cavitation at the shown speed keep a wing from being named best? | **Yes.** They may bar a wing, never promote one. A missing cavitation value there bars too. The flagged section drag never does | H: yes; a missing cavitation value at the shown speed also bars "best"; it stays a screen. O: yes; trim and cavitation come from the lattice and the panel, not from the flagged estimate; they may bar, never promote; the barred wing keeps its visible rank |
| D-4 | Do the 950,000 and the 19.5 kn go? Ranked speeds can then change (section 5) | **Yes**, in the build of way B, after the water of the brief reaches the Studio. CN r3b keeps today's cut | H: yes, after FR-199 |
| D-5 | COPY-318, 319, 362, 363 and 364 say "validated bracket" for agreement with XFOIL. Do they change to "checked range"? | **They change**, in the build of way B, to *checked range*. The build sweeps every other "validated bracket" | H: they change. "Not validated" beside "validated bracket" tells a person that the ranked values are validated; if the words stay, the veto triggers at the build read. C: change |
| (a) | Is a root that is an outlier among the candidates left unranked, so that the cut is taken from the others? | **Not by a statistic.** The band of the stated root gives the cut, and a wing over the limit has no rank (section 4.1) | O asked |
| (b) | How is a wing named that is first only because the first was barred? | **"Best of the wings that pass the screens at {speed} kn"**, with the barred wing named in its row (section 4.3) | H: this name. O: "best", with the barred wing named in its row |

### 11.2 For the lenses

These points were put to the lenses. Their answers are in the text above and in 11.1.

- **Hydrodynamics:** the bound of 1.5e6; trim and cavitation at the shown speed; the removal of the 5 %.
- **CFD numerical verification:** the control at Re 1e6; a third of each limit for the numerical uncertainty; 500 chords; the sustaining terms; whether G3 is fine enough.
- **Design optimization:** one set of ranking speeds for all wings; the line about the other order.

### 11.3 What was not checked

- Nothing was built or run. The refusals and cuts are read or calculated.
- Mack's equation was read in the text layer of the scan, not on the page image. Two characters around it are damaged there; the constants are clear, and the second document gives the same. **Nobody opened the page image**, neither the author nor a reader.
- The author read the two OpenFOAM files through a page reader. The papers behind the transition model were not opened.
- **What each reader opened.** The CFD lens: P. R. Spalart and C. L. Rumsey, 2007 (`https://ntrs.nasa.gov/citations/20070035069`), the installed OpenFOAM v2512 source, and Mack in the text layer; not Mack's figure 7, the TNO report, the transition papers or the NASA paper. Grok: none of the papers and not the OpenFOAM source. The hydrodynamics lens: the tables of this document and the code; not the sources of Mack and NASA. The design-optimization lens: not section 3.
- The value of ω at mid-layer, about 31 U / c, is the CFD lens's estimate.
- The trailing edges of the default section and of XFOIL's built-in section were not compared.

## 12. Delta of 2026-12-30: one wing's drag first (CN r3e)

**Authority:** Ruling 425, on the words of the human: "yes computed not validated". Sections 0 to 11 stay as they are; where this section differs, it holds. **V** = opened or run by the author. **C** = calculated. **I** = inferred.

**The split.** Section 9 put the whole build behind CN r3b. One wing's drag needs only the water of the brief, which has joined (ST r2f).

| Part | What | Waits for |
|---|---|---|
| 1a | the type, the one limit in the free files, the wing drag that uses it, the words of D-5, the command line | nothing (Ruling 425) |
| 1b | the Studio's local verdict and the Analysis pane; the limit in the files that CN r4 holds | CN r4 step 0, ST r6 |
| 2 | shown speeds of candidates, the ranking and its bars, the brief of version 3 | CN r4, and what is left of CN r3b |

**What later rulings changed here.**

- **Ruling 417, D2, and Ruling 425, D2:** a stated speed is never moved or dropped. "The cut" of section 4.1 therefore only chooses which speeds rank. It never chooses which are evaluated or shown.
- **Rulings 417 and 418:** a promotion needs a drag at two measured speeds. **A flagged drag is no drag for that rule** (Ruling 425, D1).
- **Ruling 420** changes nothing in this design.
- **Ruling 424, D1:** the Studio takes this flagged type and makes no second rule.

**The type.** One function answers "what drag has this wing at this speed", as `WingSpeedDrag`. It has three cases, and a reader must name the case that it wants:

- `Checked`: the two values of `Loads.WingDrag`, which does not change.
- `Flagged`: a `FlaggedSectionDrag`, with the drag at Ncrit 2 and 4, the highest Re, the number of strips above the limit, and the flags of the strips with `ANA-POLAR-RE-ABOVE-CHECKED`. It has no conversion to a number or to a `StripValue`.
- `None`: the reason, and the highest Re.

A strip inside the range keeps its stored value. A strip above it is sampled from the same network at its own Re and angle. One strip above the limit flags the whole wing. The induced part is added as in the checked drag. The other refusals stay: a strip under 50,000, outside −12° to 14.5°, or with a section that cannot be fitted gives `None`. So does a strip above Re 1,500,000. Nothing is stored; the value is derived when it is shown.

**How ST r6 picks its speed when a flagged drag exists.** A checked speed inside the stated range goes first, and the flagged value never moves it. The flagged value stands beside it, for the stated top speed (`local-verdict-speed.md`, section 6). For the human's root of 115 mm at 22 °C, 10 to 20 kn: checked up to 16.9 kn, flagged up to 25.4 kn, nothing above (C, section 1).

**The words.** Where two numbers stand, this stands too: "The two numbers assume a rougher and a smoother flow (Ncrit 2 and 4); they are not an error band." A bare pair would read as a measured band where the method is checked least (hydrodynamics lens). The lens gave as its reason that the two close up above the limit. **The made wing of the checks does not show that** (V, 22 °C, 90 kg): the pair is 10 % apart at 16 kn, 12 % at 20 kn and 14 % at 25 kn, of the lower value. The sentence stands on the first reason alone. "The verdict and targets do not use it." takes the place of "Not used to rank" for one wing; section 4.2 stays for candidates (part 2).

**Its error, honestly.** At Re 1.5e6, 37 of 39 points of NACA 0012 agree with XFOIL, the worst by 1.2 % in drag; XFOIL gave no value at the other two (the note, R7b). XFOIL is what the network was trained on. So this is agreement with its own training reference, on one section. It is not an error of the wing drag and not a comparison with a measurement. No error is known for another section. Every place that explains the value says so.

**The limit.** `WingBriefCompiler.AdmittedReMin` and `AdmittedReMax` are the literals; `NeuralFoilPolarSource` reads them. The bound of 1,500,000 stands once, in `FlaggedSectionDrag`. Four uses of 950,000 stand in `StudioWorkspaceView.Wing.cs` on main; `8w/cn-r4-council-loop` has removed them (V). The check names that file as its one exception until 1b.

**Who reads a wing drag.** Each goes on reading `Loads.WingDrag` or the strips, and so still gets no value: the optimizer, the goal seeker and its ranking, the sweeps and their charts, the results and their charts, the Compare scorecard, the notebook, the Studio's local estimate, the flow bundle and the Analysis pane. One check names the only files that may hold the flagged type; another runs the human's wing at 20 kn through the readers of the Analysis project.

**Checks of 1a:** 1, 4 and 7 of section 8, the last for one wing. And: a flagged drag at 18 and 20 kn; none at 26 kn; at 16 kn the drag of today, bit for bit, with no flag; one strip above the limit flags the wing; the flag stands in the type, the text and the command line.

## Status and next action

Proposed. Grok and the three lenses read the first version, and this version holds their changes. The answers of the Owner are in (Ruling 409, D4). They answer the questions; they do not build the rule. Next: the delta reads of the changed lines by the hydrodynamics and design-optimization lenses, and the join. Then the Coordinator writes the contract of the way B build.
