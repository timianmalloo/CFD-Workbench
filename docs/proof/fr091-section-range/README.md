---
id: proof-fr091-section-range
title: "FR-091 and FR-092: the section-drag reference, the maximum-lift source and the tolerance, named before any comparison"
type: proof-pack
status: active
owner: "@t3-fast-optimizer"
phase: CLI and solver end-to-end, wave 1 (Ruling 333, track T3)
tags: [fr091, fr092, neuralfoil, xfoil, section-drag, reynolds-number, maximum-lift, stall-margin, optimizer]
links:
  - { to: proof-spike-ana-1, rel: depends-on }
  - { to: coordination-cli-solver-e2e, rel: relates-to }
review-by: "2027-03-15"
summary: >-
  Written before any comparison (Ruling 333 change 5). The Re 2e5 to 1e6 limit on section drag is the product's guard, not the
  surrogate's. Below 2e5 the reference is XFOIL 6.99 polars for NACA 0012 published by airfoiltools.com (Ncrit 5 and 9), first
  checked against this repo's own XFOIL polars. The tolerance is unchanged: |dCl| <= 0.02 and |d ln Cd| <= 0.03 at every point.
  Above 1e6 no 2D reference exists here, so that range stays refused and a run is specified for T5. The maximum lift is NACA
  Report 586, Table I, for NACA 0012 only, with SAND80-2114 as the second tunnel. R6 (Ruling 334): 21 XFOIL 6.99 polars at Ncrit
  2, 4 and 9, run in WSL Ubuntu-24.04, admit Re 5e4 to 2e5 at every point; Re 1.5e6 has absent points, so the upper limit stays 1e6.
  R7 (FR-110): the one changed deck (a fresh boundary layer per alpha) agrees with R6 to one printed digit at 345 points, but
  Re 1.5e6 (Ncrit 9, alpha -1 and +1) is still absent, so the upper limit stays 1e6 and the 2D OpenFOAM runs decide.
---

# FR-091 and FR-092: reference, source and tolerance

**Result first.** This file names the 2D reference, the tolerance and the maximum-lift source **before** any comparison is run.
Its commit is the evidence of that order. The comparisons and their results are added below it in later commits, under
"Results". Nothing above "Results" changes after this commit, except to correct a fact, and any such correction is stated.

## 1. Where the Reynolds-number limit comes from

The limit of Re 2e5 to 1e6 is **the product's guard, not the surrogate's**. Observed in the code at baedd6b8:

- `NeuralFoilPolarSource.cs:36-37` sets `ReynoldsMin = 200000` and `ReynoldsMax = 1000000`. Its comment (line 31) names the
  source: SPIKE-ANA-1, 78 XFOIL points for NACA 0012, alpha -6 to 6 degrees, Re 2e5 and 1e6, Ncrit 2, 4 and 9.
- A point outside that bracket is computed and flagged (`BracketFlags`, line 156). `StripCoupler.cs:69` then turns the flag
  into "no section drag" (`ANA-POLAR-RE-OUTSIDE`), under design rule D14.
- The network's own training range is Re 1e2 to 1e10 (`NeuralFoilPolarSource.cs:46-47`). Only that range is a hard refusal.
- SPIKE-ANA-1 condition 6 (`docs/proof/spike-ana-1/verdict.md`): "Extend XFOIL accuracy to a cambered foil and a Re band above
  1e6 before widening any claim."

So widening the range is a validation question: does the surrogate match a 2D reference there, within the same tolerance?

## 2. The range the default new wing needs

Measured on 2026-12-15 with a scratch probe (`.tmp-cfd/probe`, not committed): the default new wing (`FoilSource.NewDefault()`,
0.1 m², NACA 0012 section, tip chord one tenth of the root chord), product settings (64 strips per half span), 882.9 N, salt
water at 15 °C (nu = 1.1892e-6 m²/s).

| Speed | Angle found | Strip Re, lowest to highest | Local angle | Strips without section drag (of 64) |
|---|---|---|---|---|
| 6.5 m/s | 4.58° | 69,737 to 694,681 | 3.77° to 4.49° | 15, all below Re 2e5 |
| 9.26 m/s | 2.26° | 99,348 to 989,653 | 1.86° to 2.21° | 11, all below Re 2e5 |

At the two default points the default new wing needs section drag **down to about Re 7e4**, not above 1e6. The section of every
strip passes the NACA 0012 match (`Naca0012Reference.Matches`, no section flag on any strip). Above 1e6 is needed by the
example wing above about 19 knots (FR-088) and by larger wings.

## 3. The 2D reference

### Below Re 2e5: published XFOIL polars, checked against this repo's XFOIL first

- **Reference.** XFOIL 6.99 polars for NACA 0012 published by Airfoil Tools, airfoil key `n0012-il` ("NACA 0012 AIRFOILS",
  131 points, trailing-edge thickness 0.00252 c), Mach 0, natural transition:
  - Re 50,000 and 100,000, at Ncrit 9 and Ncrit 5: `http://airfoiltools.com/polar/csv?polar=xf-n0012-il-50000`,
    `...-50000-n5`, `...-100000`, `...-100000-n5`.
  - Re 200,000 and 1,000,000 at Ncrit 9 and 5, used only for the check below: `...-200000`, `...-200000-n5`,
    `...-1000000`, `...-1000000-n5`.
  - Downloaded 2026-12-15. The files are copied, unchanged, into this folder with the comparison.
- **The reference is checked before it is used.** Where both exist (Re 2e5 and 1e6, Ncrit 9), the Airfoil Tools polar is
  compared with this repo's own XFOIL 6.99 polars (`docs/proof/spike-ana-1/data/polar-re*-n9.txt`, built from source by
  SPIKE-ANA-1), alpha -6 to 6 by 1 degree. If any point differs by more than the tolerance below, Airfoil Tools is **not**
  used as a reference and the range below 2e5 stays refused.
- **What is compared.** NeuralFoil, as the product runs it (`NeuralFoilNetwork`, xxxlarge), on SPIKE-ANA-1's NACA 0012 CST fit
  (`tests/CfdWorkbench.Analysis.Tests/Fixtures/neuralfoil/cases.tsv`, the same fit SPIKE-ANA-1 compared), against the reference
  at alpha -6 to 6 by 1 degree, at each Re and Ncrit above. A reference point that is absent (XFOIL did not converge) is listed,
  and the Re it belongs to is not admitted.
- **What it does not cover.** The reference has **Ncrit 5 and 9 only**. The product samples Ncrit 2 and 4 and takes the larger
  drag (Ruling 109). Below Re 2e5, Ncrit 2 and 4 are therefore **not checked by this reference**. SPIKE-ANA-1 checked Ncrit 2
  and 4 at Re 2e5 and 1e6. Admitting Ncrit 2 and 4 below 2e5 rests on that and on this check at Ncrit 5 and 9: it is
  **Inferred**, and it is listed as a decision request with the run that would verify it (section 6).

### Above Re 1e6: none here, so the range stays refused

- No 2D reference above Re 1e6 exists in this repo, and none is reachable from this track. This computer has no XFOIL and no
  Fortran compiler (checked: none on Windows or in WSL Ubuntu-24.04). Airfoil Tools publishes NACA 0012 polars only up to
  Re 1e6. A search found no published XFOIL polar for NACA 0012 above 1e6 with a stated Ncrit.
- So section drag above Re 1e6 **stays refused**. The runs that would provide the reference are specified in section 6 and are
  queued through T5 (Ruling 333).

## 4. The tolerance

The product's existing tolerance, unchanged (DR-ANA-1, `docs/proof/spike-ana-1/verdict.md`), applied at **every** point:

- |Cl(NeuralFoil) - Cl(reference)| <= 0.02, and
- |ln(Cd(NeuralFoil) / Cd(reference))| <= 0.03, that is about 3 % in drag.

**Rule for widening.** A Reynolds number is admitted only when every compared point at it passes both limits, at both Ncrit
values. The new lower limit is the lowest Re of an unbroken run of admitted Re values up to 2e5. Between two admitted Re values
the surrogate is assumed smooth in Re; that is Inferred and stated. No Re is admitted by being near a passing one.

## 5. The maximum lift (FR-092)

### Source

- **Primary: NACA Report 586**, E. N. Jacobs and A. Sherman, "Airfoil Section Characteristics as Affected by Variations of the
  Reynolds Number", 1937. NTRS 19930091662, `https://ntrs.nasa.gov/citations/19930091662`. Opened 2026-12-15: Table I, report
  page 39 (PDF page 44), read from the page image. NACA 0012, section maximum lift against effective Reynolds number:

  | Effective Re (millions) | 0.449 | 0.871 | 1.740 | 3.540 | 6.280 | 8.370 | 8.450 |
  |---|---|---|---|---|---|---|---|
  | c_l,max | 0.89 | 0.91 | 1.18 | 1.49 | 1.62 | 1.66 | 1.65 |

  The same table gives the neighbouring sections of the family, from the same tunnel:

  | Effective Re (millions) | NACA 0009 | NACA 0015 |
  |---|---|---|
  | about 0.11 | 0.78 (0.112) | 0.90 (0.113) |
  | about 0.22 | 0.83 (0.223) | 0.89 (0.222) |
  | about 0.44 | 0.85 (0.446) | 0.98 (0.438) |

  The report's text (page 23): "In this range of R the c_l,max values are of the order of 0.8 and change little with either R or
  the section thickness. (See fig. 28.)" and "c_l,max for the N. A. C. A. 0012 begins to increase rapidly with R at
  approximately R_e = 1,000,000." On accuracy (page 4): results at effective Re above 1,700,000 are of the order of accuracy of
  the highest-Re tests; drag and moment below 800,000 "become relatively inaccurate". Lift below 800,000 is not called
  inaccurate there.
- **Second tunnel: SAND80-2114**, R. E. Sheldahl and P. C. Klimas, "Aerodynamic Characteristics of Seven Symmetrical Airfoil
  Sections Through 180-Degree Angle of Attack ...", Sandia, March 1981. `https://www.osti.gov/biblio/6548367`, full text at
  `https://digital.library.unt.edu/ark:/67531/metadc1191254/m2/1/high_res_d/6548367.pdf`. Opened 2026-12-15, page 10: measured
  in the Wichita State tunnel on smooth 6 in models at nominal Re 0.35e6 to 0.70e6 (turbulence factors 1.38 to 1.13 applied):
  "Data for the NACA-0012 are shown in Figure 4; we see that c_l,max has increased to 1.0 for positive angles and to -1.08 for
  negative angles". Its tables at other Re are computed with the PROFILE code (page 11), so they are not used as a source.

### The value used, and its uncertainty

- **Section: NACA 0012 only**, recognised by the product's existing match (`Naca0012Reference.Matches`, ordinates within
  1.5e-3 c). Any other section has no sourced maximum lift here, and a stall margin on a wing that has one stays refused.
- **Value: a lower bound**, read from Report 586 and interpolated linearly in log Re:
  - from Re 0.449e6 to 8.45e6, the NACA 0012 row above;
  - from Re 0.113e6 to 0.449e6, the lower of NACA 0009 and NACA 0015 at that Re (0.78 at 0.113e6, 0.83 at 0.223e6). NACA 0012
    lies between them in thickness, and the report says thickness changes little there. This bracket is the source for that
    range, not a measured NACA 0012 value.
  - Below Re 1.13e5 or above 8.45e6: **no source**. A strip there has no maximum lift, and the margin is refused by name.
- **Uncertainty.** The two tunnels differ: at Re 0.35e6 to 0.87e6 Wichita State measured 1.0, Report 586 gives 0.89 to 0.91.
  So the value is uncertain by about **+0.1** (the lower bound is used, so the margin errs safe). Below 0.449e6 the bracket of
  the neighbouring sections adds up to 0.12 more (0.78 to 0.90 at 0.11e6). No source here states a downward uncertainty for the
  Report 586 values.
- **Two further limits, stated.**
  - Report 586 gives free-air "effective" Re. A strip's Re here is its physical Re in water. Turbulence in the water raises the
    effective Re, and NACA 0012's c_l,max rises with Re in this range. Looking up the physical Re is therefore **assumed** to
    give a value at or below the true one. That is Inferred, not measured.
  - These are wind-tunnel sections in steady flow. Pumping, unsteady take-off and the free surface are not in them
    (`Labels.ClMaxLimit` already says pumping is not modelled).

### How the margin binds

At every operating point, on every strip of the starboard half: local lift coefficient <= (1 - margin) x c_l,max at that
strip's Re. A strip that breaks it makes the design infeasible, by name. A strip with no sourced c_l,max (another section, or Re
outside 1.13e5 to 8.45e6) makes the margin unavailable for that design, by name: it is refused, never skipped.

**Consequence, stated now.** The default new wing's tip strips are below Re 1.13e5 at 6.5 m/s (section 2: down to 69,737).
So a stall margin on the default new wing at its default take-off point **stays refused**. It can bind on a NACA 0012 wing whose
strips all lie in 1.13e5 to 8.45e6, for example a less tapered wing.

## 6. Runs that would close the gaps (for T5's queue, not run here)

1. **XFOIL, Ncrit 2, 4 and 9** (closes the Ncrit gap below 2e5 and the range above 1e6 at the existing tolerance). On a
   computer with gfortran, with SPIKE-ANA-1's own script (`docs/proof/spike-ana-1/rerun.sh`, `run_xfoil.py`): NACA 0012
   built-in geometry, PANE 160, Mach 0, ITER 200, `ASEQ -6 6 1`, Re 5e4, 7e4, 1e5, 1.5e5, 1.5e6, 2e6, 3e6, Ncrit 2, 4, 9.
   That is 21 polars of 13 points.
2. **2D OpenFOAM, as an independent check above 1e6** (Ruling 333: 2D CFD runs queue through T5). NACA 0012 as the product
   writes it (`FoilSource.NewDefault()` root section), 2D, `kOmegaSSTLM` transition model, inlet turbulence set so that the
   intensity at the leading edge matches Ncrit 2 and 4. Mack's correlation as commonly quoted, Ncrit = -8.43 - 2.4 ln(Tu) with
   Tu a fraction, gives Tu about 1.3 % and 0.56 %. That correlation was **not opened in this track** (XFOIL's own documentation,
   opened, gives only a table of Ncrit by situation); T5 confirms it from its source before the run. Re 1.5e6 and 2e6, alpha 0,
   2, 4 and 6 degrees. That is 16 runs. Judged by the tolerance in section 4.

## Results

The sections above were committed first, in f1bf9bab. Everything below was added after it.

### R1. The reference, checked (2026-12-15)

The Airfoil Tools polars are copied unchanged into `airfoiltools/`. Against this repo's XFOIL 6.99 (SPIKE-ANA-1), Ncrit 9,
alpha -6 to 6:

| Re | Points within tolerance | Worst dCl | Worst d ln Cd |
|---|---|---|---|
| 2e5 | 13 of 13 | -0.0039 | +0.0026 |
| 1e6 | 13 of 13 | +0.0009 | +0.0017 |

So Airfoil Tools is used as the reference.

### R2. NeuralFoil against the reference (2026-12-15)

NeuralFoil xxxlarge on SPIKE-ANA-1's NACA 0012 CST fit, alpha -6 to 6 by 1 degree:

| Re | Ncrit | Points within tolerance | Worst dCl | Worst d ln Cd | Reference point absent |
|---|---|---|---|---|---|
| 5e4 | 9 | 13 of 13 | +0.0109 | -0.0216 | none |
| 5e4 | 5 | 12 of 12 | +0.0087 | -0.0054 | alpha 4 |
| 1e5 | 9 | 13 of 13 | +0.0079 | +0.0239 | none |
| 1e5 | 5 | 13 of 13 | +0.0032 | -0.0077 | none |
| 2e5 | 9 | 13 of 13 | +0.0074 | -0.0132 | none |
| 2e5 | 5 | 13 of 13 | -0.0046 | +0.0115 | none |
| 1e6 | 9 | 13 of 13 | -0.0056 | +0.0089 | none |
| 1e6 | 5 | 13 of 13 | +0.0016 | +0.0068 | none |

By the rule in section 4, **Re 1e5 is admitted at Ncrit 5 and 9** and **Re 5e4 is not**: at Ncrit 5 the reference has no
point at alpha 4 (XFOIL did not converge there), and an absent point does not admit its Re. The upper limit stays at 1e6.

What this leaves for the default new wing (section 2): at 9.26 m/s one strip of 64 is below 1e5 (Re 99,348, the outermost); at
6.5 m/s seven are (Re 69,737 to 94,342, eta above 0.987). So the range alone does not let it rank.

### R3. A rule for the tip strips below the range (stated here before its check)

FR-091 allows "a stated rule for a few tip strips outside it". This rule is a product decision, so it goes to the Owner as a
decision request; until then it is the reversible choice, used by the optimizer only.

- **Where it applies.** A strip whose Re is below the validated lower limit (1e5) and at or above the lowest reference Re
  (5e4), with its local angle inside the validated -6 to 6 degrees. Anything else keeps no section drag, and the point is refused
  as before.
- **The value.** The strip's drag coefficient at Re 1e5 (same section, angle and Ncrit), times (1e5 / Re)^0.5. The exponent is
  that of laminar skin friction (Blasius, Cf proportional to Re^-0.5), the steepest fall of attached-flow drag with Re. It is
  meant as an upper bound, so the rule errs towards more drag at the tip.
- **The check, written before it is run.** At every alpha from -6 to 6 by 1 degree and Ncrit 5 and 9 where the reference has a
  point at Re 5e4: NeuralFoil at 1e5 times 2^0.5 must be at least the reference at 5e4 times exp(-0.03). If any point fails, the
  rule is not used and the default new wing stays refused.
- **What it does not cover.** Between 5e4 and 1e5 the drag is assumed to fall steadily with Re (Inferred). Ncrit 2 and 4 are
  inferred from 5 and 9, as in section 3. The Analysis pane still shows these strips without section drag; only the optimizer
  uses the rule, and its result says so.

### R4. The tip rule fails its check, so it is not used (2026-12-15)

NeuralFoil at Re 1e5 times 2^0.5, against the reference at 5e4, ln(bound / reference), limit -0.03:

| Ncrit | Points that hold | Points that fail (alpha: ln) |
|---|---|---|
| 9 | 7 of 13 | -4: -0.059, -3: -0.131, -2: -0.178, 2: -0.177, 3: -0.131, 4: -0.058 |
| 5 | 9 of 12 | -1: -0.042, 0: -0.082, 1: -0.042 |

Between 5e4 and 1e5 the reference drag rises faster than laminar skin friction (by up to 19 % at Ncrit 9, 2 degrees), so the
rule is not an upper bound. As written before the check, **the rule is not used**.

**Outcome for FR-091: the product's range is not changed.**

- At Re 1e5 to 2e5 the surrogate is checked at Ncrit 5 and 9 only. The product samples Ncrit 2 and 4, and its pane would call
  those points "Inside the validated bracket (... Ncrit 2, 4, 9 ...)" (COPY-318). That would be a validation claim without its
  evidence, so `NeuralFoilPolarSource.ReynoldsMin` stays at 2e5 until Ncrit 2 and 4 are checked there.
- Even with 1e5, the default new wing would still have strips below it at both default points (one at 9.26 m/s, Re 99,348;
  seven at 6.5 m/s, Re 69,737 to 94,342). So its fast optimization **is still refused**, by name (`OPT-SECTION-DRAG-MISSING`).
- What would close it: the XFOIL run in section 6, item 1 (it has Re 5e4, 7e4 and 1e5 at Ncrit 2 and 4), judged by section 4.
  Two decision requests go to the Owner instead of a choice here: admit Re 1e5 to 2e5 at Ncrit 2 and 4 on the Ncrit 5 and 9
  evidence (COPY-318, COPY-362 and COPY-955 then change with it), and admit Re 5e4, where 25 of 25 compared points pass but one
  reference point is absent, which section 4 does not allow.
- A check now pins the rule: every corner of the validated bracket (lowest and highest Re, each Ncrit the product samples) must
  have a committed reference polar. Lowering `ReynoldsMin` to 1e5 without an Ncrit 2 and 4 reference fails it.

Above Re 1e6 nothing changed: no reference, the range stays refused, and section 6 specifies the runs.

### R5. The stall margin binds (FR-092, 2026-12-15)

The optimizer now judges a stall margin on every strip with section 5's lower bound (`SectionMaxLift`, from Report 586 Table
I), in the VLM + strip tier, before drag. Checked on a NACA 0012 wing from the setup seeder (span 0.9 m, 0.10 m², taper 0.6,
12 % thick), 882.9 N at 6.0 and 7.5 m/s: the smallest margin that refuses the starting wing is found by halving, then the
same for the wing with its outer chords cut to 85 %. The cut wing needs more lift from each strip, so it reaches the limit at a
smaller margin; a margin between the two passes the starting wing and refuses the cut one, `OPT-STALL-MARGIN`
(`OptimizationEngine_StallMargin_BindsOnSourcedClMax`).

What stays refused, by name:

- A wing with any section that is not NACA 0012: the setup says so (COPY-1161, `OPT-STALL-UNSOURCED`). The example wing is one.
- A strip outside Re 1.13e5 to 8.45e6: the point is refused with `OPT-STALL-UNSOURCED`
  (`OptimizationEngine_StallMargin_UnsourcedReynolds_RefusedByName`). Such a strip has no section drag either today (the drag
  range is 2e5 to 1e6), so the point could not rank in any case; the stall code is the one named, because stall is judged first.
- The Estimator tier, which has no strips (COPY-1160, `OPT-STALL-UNMODELLED`).
- The default new wing at its take-off point, as section 5 said: its tip strips are below Re 1.13e5 (`OPT-STALL-UNSOURCED`).

**Reproduce.** R1, R2 and R4 were first produced by a scratch .NET console that called `NeuralFoilNetwork` directly. The same
comparisons are now checks in the Analysis harness, which read `airfoiltools/` and the SPIKE-ANA-1 polars:
`NeuralFoil_Fr091_ReferenceAgreesWithRepoXfoil`, `NeuralFoil_Fr091_Admitted1e5Not5e4AtNcrit5And9`,
`NeuralFoil_Fr091_TipRuleIsNotAnUpperBound` and `NeuralFoil_Fr091_BracketCornersHaveAReference`. Run
`tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness` from the repo root.

**Seen red.** With `NeuralFoilPolarSource.ReynoldsMin` set to 100,000, `NeuralFoil_Fr091_BracketCornersHaveAReference`
failed: "no committed 2D reference at Re 100000, Ncrit 2". With the optimizer's angle search at 14 degrees, the bending
limit off by default and the stall margin ignored, `OptimizationEngine_AngleLimit_IsStudioSolvePlanMax` ("solved at
12.03125"), `OptimizationValidator_BendingLimit_OnByDefault`, `OptimizationEngine_StallMargin_BindsOnSourcedClMax`,
`OptimizationEngine_StallMargin_UnsourcedReynolds_RefusedByName` and `OptimizationValidator_StallMargin_RefusedNotIgnored`
failed. The other three FR-091 checks pin measured comparisons of committed data; they were not run against a mutation.

### R6. The 21 XFOIL polars, and the range they admit (Ruling 334, 2026-12-15)

Ruling 334: "the 21 XFOIL polars run in this wave as a T3 follow-on (one core, no machine lease; gfortran and XFOIL in WSL
Ubuntu-24.04, not the solver distro)", and "Admission then follows the README's section 4 rule with no further ruling: each Re
where every point passes at Ncrit 2, 4 and 9, in an unbroken run from 2e5 downward and from 1e6 upward". The rule was applied as
written, after the data, with no change.

**How they were run.** In WSL Ubuntu-24.04 (ARM64), never the solver distro:

- Toolchain from Ubuntu's own archive (`ports.ubuntu.com`, noble): `gfortran` 4:13.2.0-7ubuntu1 (GNU Fortran 13.3.0),
  `make` 4.3-4.1build2, `libx11-dev` 2:1.8.7-1ubuntu0.1, installed with `apt-get install -y gfortran make libx11-dev`.
- XFOIL 6.99 from the MIT tarball SPIKE-ANA-1 pinned, checked by SHA-256 `5c0250643f52ce0e75d7338ae2504ce7907f2d49a30f921826717b8ac12ebe40`
  before it is unpacked: `xfoil/build.sh`. Binary SHA-256 `a8753b948992d46d37cde3afa77a423bf4f7904fe2dea882d522f456e9cf5f7c`.
  Two build changes from SPIKE-ANA-1's macOS script, neither in the solver: plotlib is built without `-m64` (ARM64 gfortran has no
  such flag), and the binary is copied into `bin/` (the NTFS checkout is case-insensitive, so `xfoil` beside `Xfoil/` collides).
- The runs: `xfoil/run_xfoil.py`, SPIKE-ANA-1's command deck unchanged (built-in NACA 0012, `PANE`, Mach 0, `ITER 200`,
  `ASEQ -6 6 1`, `PACC`), at Re 5e4, 7e4, 1e5, 1.5e5, 1.5e6, 2e6 and 3e6, Ncrit 2, 4 and 9, on one core. A second run of all
  27 took 23 s of wall time (beside a dotnet build) and left `git diff` clean. The input decks are `xfoil/run-*.in`; the polars, XFOIL's own `PWRT` files with trailing blanks removed, are
  `xfoil-polars/`. A point that did not converge has no row.
- **The build is checked first.** The same script also ran SPIKE-ANA-1's six polars (Re 2e5 and 1e6, Ncrit 2, 4, 9). All six are
  identical, row for row, to `docs/proof/spike-ana-1/data` (another compiler, on another computer):
  `NeuralFoil_Fr091_XfoilBuildReproducesSpikeAna1`.

**XFOIL converged at Re 5e4** at every point, at Ncrit 2, 4 and 9 (13 of 13 each). The absent points are all above 1e6.

**The admission table.** NeuralFoil xxxlarge on SPIKE-ANA-1's NACA 0012 CST fit against these polars, alpha -6 to 6 by 1, tolerance
of section 4 (|dCl| <= 0.02, |d ln Cd| <= 0.03) at every point. Printed by `NeuralFoil_Fr091_AdmittedRangeIsTheSection4Rule_Ncrit249`
(lines `FR091-ADMISSION`).

| Re | Ncrit 2 | Ncrit 4 | Ncrit 9 | Worst dCl | Worst d ln Cd | Admitted |
|---|---|---|---|---|---|---|
| 1.5e5 | 13 of 13 | 13 of 13 | 13 of 13 | +0.0082 (Ncrit 9) | +0.0144 (Ncrit 9) | yes |
| 1e5 | 13 of 13 | 13 of 13 | 13 of 13 | +0.0078 (Ncrit 9) | +0.0245 (Ncrit 9) | yes |
| 7e4 | 13 of 13 | 13 of 13 | 13 of 13 | -0.0068 (Ncrit 4) | -0.0178 (Ncrit 9) | yes |
| 5e4 | 13 of 13 | 13 of 13 | 13 of 13 | +0.0108 (Ncrit 9) | -0.0211 (Ncrit 9) | yes |
| 1.5e6 | 13 of 13 | 13 of 13 | 11 of 13: no XFOIL point at alpha 0 and 1 | -0.0020 | +0.0116 (Ncrit 4) | **no** |
| 2e6 | 11 of 13: no point at alpha -1 and 0 | 12 of 13: no point at alpha 5 | 13 of 13 | -0.0013 | +0.0122 (Ncrit 4) | no (and after 1.5e6) |
| 3e6 | 13 of 13 | 13 of 13 | 13 of 13 | -0.0014 | +0.0118 (Ncrit 4) | no (after 1.5e6) |

Every compared point that exists passes, at every Re. The only failures are absent reference points.

**The admitted range: Re 5e4 to 1e6** (it was 2e5 to 1e6). Downward from 2e5, 1.5e5, 1e5, 7e4 and 5e4 all pass, so
`NeuralFoilPolarSource.ReynoldsMin` is 50,000. Upward from 1e6, 1.5e6 fails on two absent points at Ncrit 9, so the run stops at
once: `ReynoldsMax` stays 1,000,000, and 2e6 (absent points) and 3e6 (all pass) are not admitted, because the run is broken at 1.5e6.
COPY-318, COPY-362 and COPY-955 now name 5 × 10⁴; `DxSectionTests` and the strip and bracket fixtures moved with it. The check
fails if either constant differs from what the rule gives (seen red: with `ReynoldsMin` at 2e5 it failed "the rule admits Re 50000
to 1000000; NeuralFoilPolarSource has 200000 to 1000000").

**What stays as stated before.** Between two admitted Re values the surrogate is assumed smooth in Re (section 4, Inferred). The
Analysis pane's validated bracket still names NACA 0012 only. The stall margin's source (section 5, Re 1.13e5 to 8.45e6) did not
change.

**Returned to the Owner (Ruling 334: "Any absent or failed point keeps its Re refused and returns to the Owner").** Re 1.5e6 (Ncrit 9,
alpha 0 and 1) and Re 2e6 (Ncrit 2, alpha -1 and 0; Ncrit 4, alpha 5): XFOIL did not converge there with this deck. The deck was not
changed after the result (for example a sequence from 0 outward, or more iterations), because that would be a rule shaped on the
data. Re 3e6 passes all 39 points but lies past the break.

**The default new wing (Ruling 334, open line).** Its lowest strip is Re 69,737 at 6.5 m/s (section 2), inside the new range, so
every strip has section drag at both default points: the starting wing is feasible in the product's VLM + strip settings and the
fast optimizer can rank designs against it (`OptimizationEngine_DefaultNewWing_RanksAtDefaultPoints_SectionDragOnEveryStrip`; with
`ReynoldsMin` at 2e5 it is refused by name, `OPT-SECTION-DRAG-MISSING`). A stall margin on it at 6.5 m/s stays refused: its tip
strips are below the maximum-lift source's Re 1.13e5 (`OPT-STALL-UNSOURCED`, section 5, unchanged).

**Reproduce.** From the repo root: `wsl -d Ubuntu-24.04 -u root -- apt-get install -y gfortran make libx11-dev`, then
`wsl -d Ubuntu-24.04 -- sh docs/proof/fr091-section-range/xfoil/build.sh`, then
`wsl -d Ubuntu-24.04 -- python3 docs/proof/fr091-section-range/xfoil/run_xfoil.py` (it rewrites `xfoil-polars/` and the decks; a
clean `git diff` is the reproduction), then the Analysis harness for the comparison.
R6's script is at ff9aba5b. R7 changes the deck, so the script now writes R7's decks and polars to their own folders
(`xfoil/r7/`, `xfoil-polars-r7/`) and reproduces R7; R6's decks and polars stay as committed.

### R7. FR-110: why five points are absent, and the one changed deck (written and committed before its run)

Ruling 338 item 8 and Ruling 347 item 3 authorise one changed XFOIL deck, committed with its reason before any run, read by the
CFD lens before the run. Its value is discipline about not fitting. So this section is written from R6's own logs and XFOIL's
source only. No XFOIL was run to choose the change. Nothing below "Result" in this section is written before the run.

**The evidence.** R6's raw logs (`.tmp-cfd/xfoil/run-*.log` in T3b's tree, the run behind ff9aba5b), read per point. The five
absent points are 5 of 351. Each one has the same signature:

| Polar | Alpha | Final rms (unchanged from iteration) | Largest change | Its transition (x/c, station) | The mirror point (same section, -alpha) |
|---|---|---|---|---|---|
| Re 1.5e6, Ncrit 9 | 0 | 3.268e-3 (10) | Ctau, side 1, station 57 | side 1 0.6211 (57); side 2 0.6218 (58) | itself: the state is not symmetric |
| Re 1.5e6, Ncrit 9 | +1 | 3.442e-3 (10) | Ctau, side 2, station 62 | side 2 0.7208 (62) | -1 converged: 0.7215 (63); CL 0.1096 and -0.1096, CD 0.00530 both |
| Re 2e6, Ncrit 2 | -1 | 7.473e-4 (9) | Ctau, side 2, station 32 | side 2 0.1966 (32) | +1 converged: 0.1967 (33); CL -0.1114 and 0.1114, CD 0.00776 both |
| Re 2e6, Ncrit 2 | 0 | 1.385e-3 (11) | Ctau, side 1, station 36 | side 1 0.2686 (36); side 2 0.2679 (36) | itself: the state is not symmetric |
| Re 2e6, Ncrit 4 | +5 | 1.513e-3 (11) | Ctau, side 2, station 61 | side 2 0.8046 (61) | -5 converged: 0.8049 (62); CL 0.5514 and -0.5513, CD 0.00814 both |

- **Not the iteration cap (observed).** At each absent point the rms, its largest change, CL, CD and the transition point are
  identical, to the printed digits, from iteration 9 to 11 to the last, 205 (`ASEQ` runs `ITER` + 5, `xoper.f:679`). More
  iterations change nothing. Every converged point of the 27 polars needed at most 19 iterations. XFOIL's convergence test is
  rms < 1e-4 (`xoper.f`, `EPS1`), fixed in the source, not in the deck.
- **Not the forces (observed).** At the three off-zero points the frozen CL and CD equal the converged mirror point's, to the
  printed digits. The section is symmetric, so the mirror is the same problem. The forces are settled; the iteration does not
  meet its test.
- **Transition (observed).** The largest change is always the shear-stress variable (Ctau) at the first turbulent station, on
  the side where the stuck transition is. At the three off-zero points the stuck transition lies 0.0001 c to 0.0007 c from the
  converged mirror's, one boundary-layer station upstream of it. At alpha 0 the stuck state is not symmetric (the two sides
  differ by 0.0007 c), though the problem is.
- **Why the change does not stay (Inferred from the source, not instrumented).** At the start of every Newton iteration
  `SETBL` re-marches the boundary layer with `MRCHDU` (`xbl.f:93`), which stores Ctau again at every station
  (`xbl.f:1157-1158`). A Newton change to Ctau at the transition station that this march does not keep is lost, so the same
  change is asked for every iteration. No MRCHDU or TRCHEK2 failure message is printed at these points.
- **It depends on where the iteration starts (observed).** The mirror points, the same discrete problem on the same panels
  (assume: XFOIL's `PANE` panels the symmetric NACA 0012 symmetrically; the logs agree: transition at x/c 0.5196 is station 52
  on either side; if false, the mirror is a near-twin, not a twin), converged from their own starting state in 3 of 3. Two of
  the five stalls began from the state of a stalled neighbour (Re 1.5e6 Ncrit 9 alpha +1 after alpha 0; Re 2e6 Ncrit 2 alpha 0
  after alpha -1). R6's deck continues every alpha from the previous one (`ASEQ`).
- **A fresh start converges in this range (observed).** Each polar's first alpha (-6, the largest) is solved from a freshly
  initialised boundary layer (one "Initializing BL" per log). It converged in 27 of 27 polars, in 5 to 18 iterations, from Re
  5e4 to 3e6 at Ncrit 2, 4 and 9.
- **Panelling.** The stuck transition sits at a station boundary, so the panels are involved, but refining or moving them moves
  the boundaries; it does not remove them, and it changes the discretisation of every polar. Not chosen.

**The one change.** Each alpha is solved from a freshly initialised boundary layer: `INIT` before every `ALFA` after the first,
instead of `ASEQ -6 6 1`. Everything else is R6's deck: built-in NACA 0012, `PANE` (160 nodes), Mach 0, Ncrit, `ITER 200`, alpha
-6 to 6 by 1, the same Re values, the same binary (`build.sh`, SHA-256 `a8753b94...`). One side effect, stated: `ALFA` runs
`ITER` iterations (200) where `ASEQ` ran 205; immaterial, since converged points need at most 19 and stalls froze by 11. XFOIL's own guide names INIT as the way to
start a point without carrying a solution from another ("force a re-initialization of the boundary layers with the INIT command",
`xfoil_doc.txt`). The script checks that the deck did what it says: 13 initialisations per polar, and no INIT that toggled the
flag the wrong way.

**Why this one.** It removes the one input the evidence ties to the stall: the starting state. No point starts from a stalled
neighbour; alpha 0 starts from a symmetric boundary layer, where the stuck states seen were not symmetric; and every point starts
the way 27 of 27 first points converged.

**Not chosen, and why.**
- More iterations: refuted above (frozen from iteration 9 to 11).
- `VACC 0` (exact Newton matrix): XFOIL's guide says it does not change a converged solution and matters below Re 1e5; the stall
  is a lost update, not a slow one (Inferred).
- A sequence from 0 outward: it keeps continuation, so Re 2e6 Ncrit 4 alpha +5 still starts from the same converged +4 state,
  and its mirror would be reached the same way (expected: the same stall, twice).
- A finer alpha step: it keeps the carried state, and adds rows the comparison does not use.
- More or other panels: see above.

**What is expected, and what is not claimed.** That the five points converge is **Inferred**, not known: the stuck state may be
reachable from a fresh start too. A fresh start may also fail where continuation converged.

**What decides, fixed now.**
1. All 27 polars and SPIKE-ANA-1's six are rerun with this deck, once, one XFOIL process at a time.
2. The six (Re 2e5 and 1e6, Ncrit 2, 4, 9) must have all 13 points and be within the section 4 tolerance of
   `docs/proof/spike-ana-1/data` at every point (Ruling 338 item 8). If not, the changed deck is not used and nothing is admitted.
3. The section 4 rule, unchanged, applied to the 27 rerun polars as in R6: from 1e6 upward, each Re where every point passes at
   Ncrit 2, 4 and 9, in an unbroken run. An absent point refuses its Re.
4. Below 1e6 this change decides nothing: Ruling 338 item 8 says the admission of 5e4 to 1e6 stands. If the changed deck loses a
   point at or below 1e6 that R6 had, it is reported here, and the lower limit is not changed by this track.
5. If 1.5e6 is not admitted, the upper limit stays 1e6 and the 2D OpenFOAM runs decide in Wave 2 (FR-110). No third deck, and
   no further change to this one.

#### R7a. The CFD lens's reading, and its conditions (committed before the run)

The CFD lens read 15921699 through the coordinator: **go, with conditions**. Its reading: it is one deck change, and 200 instead
of 205 iterations follows from dropping `ASEQ`. The cause above is a reasoned hypothesis, rightly labelled Inferred. Three of
the five stuck points started from converged neighbours, so **transition hopping between two stations fits the evidence at
least as well**. The 27 of 27 fresh starts are all at -6 degrees. A cold start converging to a wrong branch is a small risk
above 1e6 and a real one below about 1.5e5 (laminar separation bubbles). The lens did not open the XFOIL source lines or the
raw-log table above; they stay Inferred where cited.

The conditions, which add to "What decides" above and override it where they differ:

1. **Paired check against R6 (the check that detects bias).** At every (Re, Ncrit, alpha) where both decks converge (R6's
   346 points of the 27 polars and the 78 of the six), inclusive: |dCL| <= 1e-4, |dCD| <= 1e-5, |dCM| <= 1e-4, and
   |dXtr| <= 1e-3 c on each side. One exceedance at any Re, below 1e6 included, and the changed deck is not used above 1e6.
   No reinterpretation afterwards.
2. **Symmetry, on every polar of the changed deck.** |CL(a) + CL(-a)| <= 1e-4, |CD(a) - CD(-a)| <= 1e-5, |Top_Xtr(a) -
   Bot_Xtr(-a)| <= 1e-3 c; at alpha 0, |CL| <= 1e-4, |CM| <= 1e-4 and |Top_Xtr - Bot_Xtr| <= 1e-3 c. A failure refuses that
   Re. This is the only check on the five new points that does not lean on the old deck.
3. **Item 2 above stays** (the six within the section 4 tolerance of SPIKE-ANA-1), because Ruling 338 names it. It is too
   loose to detect bias; condition 1 is the check that does.
4. **The test.** `NeuralFoil_Fr091_XfoilBuildReproducesSpikeAna1` moves to condition 1's bounds, not the section 4 tolerance
   (about a thousand times looser). The binary hash stays pinned (`run_xfoil.py` refuses another binary), and the check is
   renamed for what it claims: this build and this deck.
5. **Polar folders.** R7's polars go to `xfoil-polars-r7/` and its decks to `xfoil/r7/`; R6's `xfoil-polars/` and decks are
   not overwritten. The admission check reads R6's polars up to 1e6 and R7's above 1e6, each labelled with its commit. So
   item 4 above holds by construction: a point lost below 1e6 cannot move `ReynoldsMin`.
6. **Iterations.** `xfoil-polars-r7/iterations.tsv` records, per alpha, the iterations, converged or not, the rms at
   iteration 20 and at the last. Each absent point is classed as frozen (rms unchanged from iteration 20 on) or still
   falling at 200. A point still falling stays refused, and `ITER` is not changed.
7. **When the run counts.** If the script's boundary-layer initialisation guard stops the run, or a polar is absent, the
   deck has failed and is not fixed. Only an infrastructure crash allows a repeat, with the decks and the hash unchanged.
8. **Labels.** Agreement is "within DR-ANA-1 of XFOIL 6.99", NeuralFoil's own training reference. It is not validation, and
   no E ± U_V is stated.

Order of judgement, fixed now: condition 7 (the run counts), then item 2 and condition 1 (the deck is usable above 1e6),
then condition 2 per Re, then the section 4 rule from 1e6 upward on R7's polars, then condition 6 for any absent point.

#### R7b. Result (2026-12-16, after 15921699 and 3a71f274)

**Result first: Re 1.5e6 is still not admitted, so the upper limit stays 1e6.** FR-110's other outcome holds: the 2D OpenFOAM
runs decide in Wave 2. There is no third deck. The deck change is right about the forces, but the cause it was chosen for is refuted
for the points that matter.

**The run (condition 7: it counts).** One run, in WSL Ubuntu-24.04, one XFOIL process at a time, with the binary rebuilt by
`build.sh` from the pinned tarball: SHA-256 `a8753b948992d46d37cde3afa77a423bf4f7904fe2dea882d522f456e9cf5f7c`, R6's. The script
refuses any other binary. All 33 polars were written. The initialisation guard passed on all of them (13 initialisations
each). Decks: `xfoil/r7/`. Polars and `iterations.tsv`: `xfoil-polars-r7/` (ccd81c44).

**Item 2 and condition 1 (is the deck biased?).** SPIKE-ANA-1's six have all 78 points. They are within the paired bounds of
SPIKE-ANA-1's data at every point, and so within the section 4 tolerance too (`NeuralFoil_Fr110_XfoilBuildAndR7DeckMatchSpikeAna1`).
Across all 33 polars, R6 and R7 both converged at **345 points** (351 rows, less R6's five absent points and the one R7 lost; the
six are among the 27, so the "346 plus 78" in R7a counts them twice). The largest differences are |dCL| 0.0001, |dCD| 0.00001,
|dCM| 0 and |dXtr| 0.0001 c: one printed digit at most. **Condition 1 passes** (`xfoil/judge_r7.py`, `R7-JUDGE pass 0`).

**Condition 2 (symmetry).** It passes on every pair that has both points. Not judged, because a point is absent: Re 1.5e6
Ncrit 9 at alpha ±1, and Re 2e6 Ncrit 2 at alpha 0.

**The absent points, R6 and R7.**

| Polar | R6 (continued sequence) | R7 (fresh start per alpha) | R7 iterations, rms at 20 and at 200 | Condition 6 |
|---|---|---|---|---|
| Re 1.5e6, Ncrit 9 | alpha 0, +1 | alpha -1, +1 | 200; 3.442e-3 and 3.442e-3, both | frozen |
| Re 2e6, Ncrit 2 | alpha -1, 0 | alpha 0 | 200; 1.624e-3 and 1.624e-3 | frozen |
| Re 2e6, Ncrit 4 | alpha +5 | none | | |

All three R7 stalls are frozen from iteration 20 on, not still falling, so `ITER` stays as it was. The most iterations a
converged R7 point needed was 21.

**What this says about the cause.** At Re 1.5e6 Ncrit 9, alpha -1 and +1 now both stall from a fresh start. They stall in the
same state R6 reached at +1 (rms 3.442e-3, transition at x/c 0.7208, station 62, Ctau the largest change), mirrored on the two
sides. Re 2e6 Ncrit 2 alpha 0 stalls in a symmetric state (transition at x/c 0.2677 on both sides, station 36). So for these three
points the starting state is **not** the cause: R7's hypothesis is refuted there. The lens's reading fits: the stall belongs to
the discrete problem when transition falls near a boundary-layer station. That is still Inferred; it was not instrumented. The
fresh starts did close three of R6's five absent points (1.5e6 Ncrit 9 alpha 0, 2e6 Ncrit 2 alpha -1, 2e6 Ncrit 4 alpha +5), and at
every converged point the forces agree with R6's to one printed digit.

**The section 4 rule, unchanged, from 1e6 upward, on R7's polars** (`NeuralFoil_Fr091_AdmittedRangeIsTheSection4Rule_Ncrit249`,
lines `FR091-ADMISSION`; below 1e6 it reads R6's polars, condition 5).

| Re | Ncrit 2 | Ncrit 4 | Ncrit 9 | Worst dCl | Worst d ln Cd | Admitted |
|---|---|---|---|---|---|---|
| 1.5e6 | 13 of 13 | 13 of 13 | 11 of 13: no XFOIL point at alpha -1 and +1 | -0.0020 (Ncrit 9) | +0.0116 (Ncrit 4) | **no** |
| 2e6 | 12 of 13: no point at alpha 0 | 13 of 13 | 13 of 13 | -0.0013 (Ncrit 9) | +0.0122 (Ncrit 4) | no (and after 1.5e6) |
| 3e6 | 13 of 13 | 13 of 13 | 13 of 13 | -0.0014 (Ncrit 4) | +0.0118 (Ncrit 4) | no (after 1.5e6) |

Every compared point that exists is within DR-ANA-1 of XFOIL 6.99, as in R6. The only failures are absent reference points. The
run breaks at 1.5e6, so `NeuralFoilPolarSource.ReynoldsMax` stays 1,000,000. `ReynoldsMin` stays 50,000, read from R6's polars as
before. No product code or copy changed.

**Labels (condition 8).** "Within DR-ANA-1 of XFOIL 6.99" means within NeuralFoil's own training reference. It is not validation,
and no E ± U_V is stated.

**The checks, and how each was seen red.**
- `NeuralFoil_Fr091_XfoilBuildReproducesSpikeAna1` is now `NeuralFoil_Fr110_XfoilBuildAndR7DeckMatchSpikeAna1` (condition 4). It
  compares R7's six with SPIKE-ANA-1 at the paired bounds. Seen red: with one CL in R7's Re 2e5 Ncrit 2 polar moved by 0.0002, it
  failed "Re 200000, Ncrit 2, alpha 2: dCL +0.00020". The section 4 tolerance would have passed that.
- `NeuralFoil_Fr091_AdmittedRangeIsTheSection4Rule_Ncrit249` reads R6's polars up to 1e6 and R7's above, each labelled with its
  commit. Seen red: with R7's Re 1.5e6 Ncrit 9 polar held back, it failed "the R7 XFOIL polar at Re 1500000, Ncrit 9 is not
  committed".

**Reproduce.** From the repo root: `wsl -d Ubuntu-24.04 -- sh docs/proof/fr091-section-range/xfoil/build.sh`, then
`wsl -d Ubuntu-24.04 -- python3 docs/proof/fr091-section-range/xfoil/run_xfoil.py` (it rewrites `xfoil/r7/` and
`xfoil-polars-r7/`; a clean `git diff` would be the reproduction; R7 was run once, as condition 7 requires, so that second run
has not been made), then `py -3 docs/proof/fr091-section-range/xfoil/judge_r7.py`, then
the Analysis harness.
