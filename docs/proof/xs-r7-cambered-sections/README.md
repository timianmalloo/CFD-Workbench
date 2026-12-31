---
id: proof-xs-r7-cambered-sections
title: "XS r7: the section estimate against XFOIL on the cambered sections of the product"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r7 (Ruling 430)
tags: [neuralfoil, xfoil, section-drag, cambered-section, reynolds-number]
links:
  - { to: rulings, rel: implements }
  - { to: proof-fr091-section-range, rel: depends-on }
  - { to: proof-spike-ana-1, rel: depends-on }
  - { to: design-section-reynolds-range, rel: relates-to }
review-by: "2027-06-30"
summary: >-
  Ruling 430 asks how well the section estimate of the product agrees with XFOIL 6.99 on cambered sections; before this it was compared on
  NACA 0012 alone. The rule (sections 1 to 4) was committed first. The nine cfdw sections are checked in part, naca-64-210, naca-66-209 and
  naca-63-210 are not checked. The human's wing: compared with XFOIL strip by strip at 10, 15 and 20 kn, the profile drag differs by at most 0.04 N
  of 13 to 33 N, over 92 to 100 % of it; largest strip 1.2 %. Not validated.
---

# XS r7: the section estimate against XFOIL on cambered sections

Sections 1 to 4 were committed before any XFOIL run and before any estimate of a cambered section was looked at. After that
commit they change only to correct a fact, and the correction is named. Results are added below them.

The rule was first committed at 0eeaf63b. The CFD lens and the hydrodynamics lens cleared it with changes; this text holds them, and
was committed before any value of a cambered section existed: angles from -4 instead of -2 degrees, Re 1e5 counted for the tip
section and shown for the others, three blends of the wing, points with one start named, and the words of the verdicts. The two
controls on NACA 0012 had run by then, from -2 to 10 degrees, and had passed; no limit was changed after them.

**Verified** means run or opened in this study. **Inferred** marks the rest.

## 1. The question

Every section drag of the product comes from one network (NeuralFoil 0.3.2, xxxlarge). It was compared with XFOIL here on NACA
0012 alone. How well do the two agree on the cambered sections that the wings use?

**What no result here can say.** XFOIL is the training reference of the network. The two are related models. Agreement is not
validation, and a difference does not say which of them is nearer to water. The study admits no Reynolds number and changes no
label, rank or drag. The result goes to the Owner.

## 2. The rule

**The grid.** Angles -4 to 10 degrees by 1; Ncrit 2, 4 and 9; Re 1e5, 2e5, 5e5, 1e6 and 1.5e6: 225 points for a section.

**The limits, at every point:** |ΔCl| ≤ 0.02 and |ln(Cd product / Cd XFOIL)| ≤ 0.03. They are those of FR-091, kept unchanged.

- *Are they sensible for a cambered section?* Yes. They bound the difference from XFOIL of the number that a person reads: about 3 % of a
  section drag, and about 0.2 degrees of angle at a lift slope of 0.1 per degree. What a person may expect from the word
  "checked" does not depend on camber. The drag of the two flows that the product states (Ncrit 2 and 4) differs by more than
  3 % (FR-091 design, section 3.3: about 7 % for one unit of Ncrit on NACA 0012), so the limit is smaller than that spread.
- *Where they are hard to meet.* At the edge of a low-drag bucket and near stall, drag and lift move fast with the angle, and
  0.2 degrees of phase uses the whole limit. A cambered laminar section has such an edge inside this grid. That is a reason to
  name the angles that fail. It is not a reason for a wider limit: a wing flies at those angles.
- *What 3 % leaves open.* Two wings with different sections can differ by 6 % in section drag and still be undecided, because each
  estimate may be 3 % off to its own side.
- *Not widened.* A wider limit for the sections that matter most would make "checked" mean two things.

**An XFOIL point is absent** when no start converges, or when two starts converge to two answers (more than 0.002 in Cl or 0.003
in ln Cd apart). An absent point is not inside. It admits nothing (Ruling 334, T3-2), and it is no evidence against the estimate.
It is counted apart from the points outside the limits. When one start alone converges, its value is used and the point is named.

**Two shapes, one verdict** (section 3). A point is *inside* when it is inside for the drawn and for the fitted shape. It is
*outside* when it is outside for one of them. Otherwise it is *absent*.

**An angle is held** when it is inside at Re 2e5, 5e5 and 1e6 and at Ncrit 2, 4 and 9: nine points. For cfdw-tip-ramp-084 Re 1e5 counts
too (twelve points), because the tip strips of a wing run from about 7e4.

| Verdict for a section | When | What it means |
|---|---|---|
| **checked** | all 15 angles are held | At Re 2e5 to 1e6 and -4 to 10 degrees the estimate is within 0.02 in lift and 3 % in drag of XFOIL 6.99 for this section, at the thickness of section 3 and with 160 panels; not for a blend or another thickness |
| **checked in part, for these angles** | at least one unbroken run of three angles is held | The same, for the angles of those runs only. The other angles are named, with outside or absent. At the thickness of section 3 and with 160 panels; not for a blend or another thickness |
| **not checked** | neither | Nothing may be said about its agreement with XFOIL. Proposed to the Owner: its drag reads "not checked for this section", by name |

**A section that holds at low angles and fails near its stall is "checked in part".** A consequence for the Owner, with no product change
here: a strip at an angle that is not held makes the drag of the whole wing "computed, not checked", and it decides nothing.

Between two held angles, and between two Reynolds numbers, the estimate is taken as smooth. That is Inferred.

**Counted:** the table above. **Shown, and counts for nothing:** the verdict at Re 1.5e6 alone, since the product already marks
everything above 1e6; the verdict at Ncrit 2 and 4 alone, which are the two that a wing drag uses; the verdict for each shape
alone; Re 1e5 for every other section; XFOIL with 240 panels; XFOIL with an open trailing edge; the wing.

## 3. The shape that goes to XFOIL

The product computes a section drag in four steps: catalog points, a spline in the wing file (the *drawn* shape, D), 101 stations
a side read from the wing at the thickness of the station, and a fit with 18 numbers (the *fitted* shape, F). Only F enters the
network. The person sees D.

- **Both go to XFOIL.** F asks whether the network agrees with XFOIL on the shape that it was given. D asks whether the drag
  belongs to the section that is drawn. Both must hold.
- **How it is made sure.** `probe/Program.cs` calls the product: `MultiSectionRecipeSeeder.EmitFoilDsl` writes a wing with the
  section, `RunPolarResolver.SectionsAt` reads it as a run does, `CstFit.Fit` fits it, and `NeuralFoilPolarSource.Evaluate` gives
  lift and drag. No copy of the network or of the fit is used. D and F are written at the same 101 stations a side, so they
  differ in shape only.
- **Thickness.** The product keeps the camber of a section and scales its thickness (`Placement.cs:97`). Each section is taken at
  the thickness of the recipes, not at that of its name: cfdw-surf-105 is 10.2 % thick in the middle of the wing of section 4.
- **Trailing edge.** Every drawn section closes to zero thickness, and the fit opens it by at most 4.2e-5 c. XFOIL gets that. A
  wing that is built has a blunt edge (the recipes ask for at least 0.4 mm). No drag of the product includes it. XFOIL with an edge 0.5 % c open is
  shown for three sections.
- **Panels.** XFOIL's own `PANE`, 160 nodes, as in FR-091. With 240 nodes it is shown beside it.

Measured before the rule was committed, geometry only (`probe shapes`; largest vertical distance, in chords):

| Section | Thickness | Catalog to drawn | Drawn to fitted |
|---|---|---|---|
| cfdw-surf-118 | 11.8 % | 2.5e-5 | 4.7e-6 |
| cfdw-surf-105 | 10.2 % | 1.8e-5 | 7.0e-6 |
| cfdw-tip-ramp-084 | 8.4 % | 5.4e-6 | 2.9e-6 |
| cfdw-glide-root-115 | 11.5 % | 4.9e-6 | 5.0e-6 |
| cfdw-dw-105 | 11.0 % | 1.6e-5 | 4.7e-6 |
| cfdw-dw-092 | 9.2 % | 7.9e-6 | 3.1e-6 |
| cfdw-race-085 | 8.5 % | 5.2e-6 | 1.8e-6 |
| cfdw-race-075 | 7.5 % | 1.4e-5 | 4.7e-6 |
| cfdw-speed-082 | 8.2 % | 9.8e-6 | 4.0e-6 |
| naca-63-210 | 9.8 % | 1.2e-4 | 2.4e-4 |
| naca-63-412 | 10.8 % | 2.2e-4 | 4.2e-4 |
| naca-64-210 | 9.6 % | 1.3e-4 | 3.0e-4 |
| naca-66-209 | 8.8 % | 1.5e-4 | 3.2e-4 |
| naca-4412 | 12.0 % | 7.2e-5 | 1.1e-4 |
| naca-0012 | 12.0 % | 2.2e-5 | 1.2e-4 |
| blend-25 of the wing | 11.2 % | - | 4.7e-6 |
| blend-50 of the wing | 10.4 % | - | 4.6e-6 |
| blend-75 of the wing | 9.4 % | - | 3.3e-6 |

The first 13 are every section that `OfflineWingStrategist.cs` names.

**Blends.** Most of a wing lies between two sections. The product computes a strip there with its own blended shape, and not with a mean of two
drags (Verified, read): `ProductWingMethod.cs:74-80` reads the section at the position of each strip, and `Placement.cs:576-599` blends
camber and thickness form linearly between the two stations and scales to the thickness of the wing there. So three blends of the wing
of section 4 are judged by the same rule, under their own names: blend-25, blend-50 and blend-75, at a quarter, a half and three
quarters of the half span. A verdict for a blend holds for that shape alone.

## 4. The runs, the controls and the wing

**XFOIL.** 6.99, the pinned build of FR-091 (`docs/proof/fr091-section-range/xfoil/build.sh`); `run_xfoil.py` refuses another
binary. Mach 0, natural transition, `ITER 200`. Two starts for every point: *fresh* (a process of its own for each angle) and
*continued* (from -5 degrees upward by half degrees). FR-091 (R7b) found that a stuck point can depend on the start, and that
converged points agree to one printed digit. The value of the fresh start is used when both agree. There is no third start, and
no other setting is tried for an absent point.

**Controls. If one fails, there is no verdict.**

1. XFOIL on its built-in NACA 0012 gives the six polars of SPIKE-ANA-1 at all 78 points, within one printed digit (1e-4 in Cl,
   1e-5 in Cd).
2. The old result holds on the product's own path: for naca-0012 at Re 2e5 and 1e6, -4 to 6 degrees, no point is outside.

**The judge is tested first.** `judge.py selftest` plants faults in a table with a known answer: an angle 0.5 degrees off and a
drag 5 % off must put every point outside; a missing shape and two answers must make every point absent. On the real values the
same two faults must turn NACA 0012 into "not checked".

**The wing.** The recipe wing "Surf Gull Carve" for the owner's own brief: 800 cm², root 118.1 mm, cfdw-surf-118 at the root,
cfdw-surf-105 at 55 %, cfdw-tip-ramp-084 at the tip. The file stays outside the repository; its SHA-256 is given with the
result. It is trimmed at 10, 15 and 20 knots in salt water of 22 °C, with 98 kg on the front wing alone (90 kg and 8 kg, as in
the brief). `assume:` the tail carries nothing. If that is wrong, the angles and the shares move, not the method. Every strip goes
to XFOIL with its own blended section, Reynolds number and angle, at Ncrit 2 and 4. The difference in newtons is the sum of
(product minus XFOIL) over the strips with an XFOIL value. The share of the profile drag that they cover stands beside it, and
nothing is filled in for the others. The induced drag is that of the product and is not judged here.

## 5. Run it again

From the repository root, `S=.tmp-cfd/xs-r7`, `P=docs/proof/xs-r7-cambered-sections`:

```
wsl -d Ubuntu-24.04 -- sh docs/proof/fr091-section-range/xfoil/build.sh
dotnet build -c Release $P/probe/probe.csproj
dotnet $P/probe/bin/Release/net10.0/probe.dll shapes <wing file> $S/shapes
dotnet $P/probe/bin/Release/net10.0/probe.dll polars <wing file> $S/polars
dotnet $P/probe/bin/Release/net10.0/probe.dll wing <wing file> 98 $S/wing
wsl -d Ubuntu-24.04 -- python3 $P/run_xfoil.py grid $S/shapes $S/grid.tsv
wsl -d Ubuntu-24.04 -- python3 $P/run_xfoil.py wing $S/wing $S/wing.tsv
py -3.15 $P/judge.py grid $S/polars/product.tsv $S/grid.tsv
py -3.15 $P/judge.py wing $S/wing/strips.tsv $S/wing/totals.tsv $S/wing.tsv
```

## 6. Result (one run, 2026-12-30, after 1d62a022)

**Both controls hold and the planted faults are found** (Verified): the built-in NACA 0012 gives the old polars at 78 of 78 points; by the product's
path NACA 0012 is inside at 66 of 66 points; with an angle 0.5 degrees off, or a drag 5 % off, NACA 0012 becomes "not checked".
XFOIL gave 19,734 of the 20,598 points asked for. 16 of 13,038 processes ran into the limit of 120 seconds; they count as not converged.

**In short.**

1. **On the nine cfdw sections the network follows XFOIL closely in the middle of the range.** To 6 degrees the mean difference in drag is under 0.6 % at
   every Reynolds number. No section is "checked" at every angle; all nine are "checked in part".
2. **The human's wing.** Compared with XFOIL strip by strip at 10, 15 and 20 kn: the profile drag differs by at most 0.04 N of 13 to 33 N, over 92 to 100 % of it; largest strip 1.2 %. Not validated.
   No strip is outside the limits.
3. **naca-66-209 and naca-64-210 are "not checked"**, and so is naca-63-210. The product mostly gives them less drag than XFOIL: up to 24 %
   less for naca-66-209 to 6 degrees (Re 1e6, Ncrit 9, -2 degrees; ln ratio -0.27). Part of it is the fit: XFOIL itself gives the fitted and the drawn shape of naca-66-209
   drags that differ by up to 0.25 in ln Cd.
4. **Many holes are absent XFOIL points and not differences.** For cfdw-surf-118 and cfdw-surf-105 no counted point from -4 to 9 degrees is outside.

### 6.1 The verdicts

Counted: the second column. The others are shown.

| Section | **Verdict: angles in degrees**, Re 2e5 to 1e6 (from 1e5 for the tip section) | At Re 1.5e6 | Ncrit 2 and 4 alone |
|---|---|---|---|
| cfdw-surf-118 | **in part**: -4 to 0, 4 to 9 | in part: -4 to 0, 3 to 10 | in part: -4 to 0, 4 to 9 |
| cfdw-surf-105 | **in part**: -1 to 10 | checked | checked |
| cfdw-tip-ramp-084 | **in part**: -2 to 2 | in part: -4 to 2, 4 to 8 | in part: -4 to 2, 5 to 9 |
| cfdw-glide-root-115 | **in part**: -1 to 2, 4 to 6 | in part: -3 to 1, 3 to 10 | in part: -1 to 2, 4 to 8 |
| cfdw-dw-105 | **in part**: -4 to 0, 5 to 9 | checked | in part: -4 to 0, 5 to 9 |
| cfdw-dw-092 | **in part**: -4 to -1, 3 to 8 | checked | in part: -4 to -1, 3 to 10 |
| cfdw-race-085 | **in part**: -2 to 6 | in part: -4 to 8 | in part: -2 to 7 |
| cfdw-race-075 | **in part**: -3 to 0 | in part: -4 to -2 | in part: -4 to 1, 4 to 6 |
| cfdw-speed-082 | **in part**: 0 to 3, 5 to 7 | in part: -4 to 7 | in part: -4 to 3, 5 to 8 |
| naca-63-210 | **not checked** | in part: -1 to 2 | in part: 4 to 7 |
| naca-63-412 | **in part**: -1 to 3 | in part: -4 to 1, 4 to 10 | in part: -1 to 3 |
| naca-64-210 | **not checked** | not checked | not checked |
| naca-66-209 | **not checked** | not checked | not checked |
| naca-4412 | **in part**: 2 to 6 | in part: -4 to -1, 6 to 8 | in part: -4 to -2, 2 to 6 |
| naca-0012 | **in part**: -4 to -2, 0 to 9 | in part: -4 to 0, 2 to 10 | in part: -4 to -2, 0 to 10 |
| blend-25 | **in part**: -4 to 1, 6 to 9 | checked | in part: -4 to 1, 6 to 9 |
| blend-50 | **in part**: 2 to 6, 8 to 10 | in part: -2 to 10 | in part: 2 to 6, 8 to 10 |
| blend-75 | **in part**: -4 to -2, 0 to 3 | in part: -4 to -1, 1 to 10 | in part: -4 to -2, 0 to 3, 5 to 10 |

**The owner's three sections, and why angles are missing:**

- **cfdw-surf-118, root: checked in part, -4 to 0 and 4 to 9.** Absent: 1 degree (Re 5e5, Ncrit 2) and 3 degrees (Re 1e6, Ncrit 4). 2 degrees is held but
  stands alone. Outside: 10 degrees, lift 0.027 too high at Re 2e5.
- **cfdw-surf-105 at 10.2 %, middle: checked in part, -1 to 10.** Absent: -2 degrees (Re 1e6, Ncrit 9). Nothing is outside.
- **cfdw-tip-ramp-084, tip: checked in part, -2 to 2.** Outside at Ncrit 9: -4, -3, 7, 8 and 10 degrees; at Ncrit 4: 4 and 10 degrees (at 4 degrees, Re 5e5, by
  3.3 % against 3 %). Absent: 3 and 9 degrees.

### 6.2 By section and Reynolds number

45 points each. "Worst" is product against XFOIL, with (Ncrit, angle, shape); a negative ln Cd ratio means that the product gives less drag.

| Section | Re (1e6) | Inside | Outside | Absent | Worst ΔCl | Worst ln Cd ratio | Worst ln Cd ratio to 6 degrees |
|---|---|---|---|---|---|---|---|
| cfdw-surf-118 | 0.1 | 41 | 4 | 0 | +0.0250 (2, 10, D) | -0.0319 (9, -4, D) | -0.0319 (9, -4, D) |
| cfdw-surf-118 | 0.2 | 42 | 3 | 0 | +0.0272 (2, 10, D) | +0.0227 (9, 10, D) | +0.0102 (9, -4, D) |
| cfdw-surf-118 | 0.5 | 44 | 0 | 1 | +0.0180 (2, 10, D) | -0.0176 (2, 5, D) | -0.0176 (2, 5, D) |
| cfdw-surf-118 | 1 | 44 | 0 | 1 | +0.0127 (2, 10, D) | +0.0181 (4, 5, D) | +0.0181 (4, 5, D) |
| cfdw-surf-118 | 1.5 | 43 | 0 | 2 | +0.0097 (2, 10, D) | -0.0160 (9, 3, D) | -0.0160 (9, 3, D) |
| cfdw-surf-105 | 0.1 | 42 | 3 | 0 | +0.0240 (9, 10, D) | -0.0317 (9, -3, D) | -0.0317 (9, -3, D) |
| cfdw-surf-105 | 0.2 | 45 | 0 | 0 | +0.0199 (4, 10, D) | +0.0156 (9, 9, F) | +0.0149 (9, -4, D) |
| cfdw-surf-105 | 0.5 | 45 | 0 | 0 | +0.0151 (9, 10, D) | +0.0217 (9, 1, D) | +0.0217 (9, 1, D) |
| cfdw-surf-105 | 1 | 44 | 0 | 1 | +0.0086 (2, 10, D) | +0.0192 (9, 6, F) | +0.0192 (9, 6, F) |
| cfdw-surf-105 | 1.5 | 45 | 0 | 0 | +0.0065 (2, 10, D) | +0.0168 (9, 5, D) | +0.0168 (9, 5, D) |
| cfdw-tip-ramp-084 | 0.1 | 42 | 2 | 1 | +0.1057 (9, 10, D) | -0.0478 (9, -3, D) | -0.0478 (9, -3, D) |
| cfdw-tip-ramp-084 | 0.2 | 40 | 3 | 2 | +0.0198 (4, 10, D) | -0.0796 (9, -4, F) | -0.0796 (9, -4, F) |
| cfdw-tip-ramp-084 | 0.5 | 40 | 3 | 2 | +0.0150 (4, 10, D) | -0.0542 (9, 8, D) | -0.0330 (4, 4, D) |
| cfdw-tip-ramp-084 | 1 | 43 | 2 | 0 | +0.0218 (9, 10, D) | -0.1611 (9, 10, D) | -0.0267 (9, 6, D) |
| cfdw-tip-ramp-084 | 1.5 | 42 | 3 | 0 | +0.0082 (9, 10, D) | -0.0726 (9, 9, D) | -0.0403 (4, 3, D) |
| cfdw-glide-root-115 | 0.1 | 37 | 8 | 0 | +0.0288 (2, 10, D) | -0.0406 (9, 5, F) | -0.0406 (9, 5, F) |
| cfdw-glide-root-115 | 0.2 | 39 | 5 | 1 | +0.0332 (2, 10, D) | -0.0281 (9, 10, F) | -0.0170 (9, 4, D) |
| cfdw-glide-root-115 | 0.5 | 41 | 3 | 1 | +0.0381 (9, 10, D) | -0.0234 (9, 10, D) | -0.0164 (4, 5, D) |
| cfdw-glide-root-115 | 1 | 44 | 0 | 1 | +0.0190 (9, 10, D) | -0.0254 (4, 5, D) | -0.0254 (4, 5, D) |
| cfdw-glide-root-115 | 1.5 | 42 | 0 | 3 | +0.0168 (9, 10, D) | -0.0199 (9, 10, D) | +0.0165 (4, 4, D) |
| cfdw-dw-105 | 0.1 | 42 | 3 | 0 | +0.0232 (2, 10, D) | -0.0212 (9, -3, D) | -0.0212 (9, -3, D) |
| cfdw-dw-105 | 0.2 | 43 | 2 | 0 | +0.0238 (4, 10, D) | -0.0250 (2, 5, D) | -0.0250 (2, 5, D) |
| cfdw-dw-105 | 0.5 | 43 | 1 | 1 | +0.0172 (9, 10, D) | -0.0328 (2, 4, D) | -0.0328 (2, 4, D) |
| cfdw-dw-105 | 1 | 44 | 0 | 1 | +0.0126 (9, 10, D) | +0.0166 (9, 5, D) | +0.0166 (9, 5, D) |
| cfdw-dw-105 | 1.5 | 45 | 0 | 0 | +0.0087 (2, 10, D) | -0.0237 (9, 3, D) | -0.0237 (9, 3, D) |
| cfdw-dw-092 | 0.1 | 45 | 0 | 0 | +0.0180 (4, 10, D) | -0.0290 (9, -1, D) | -0.0290 (9, -1, D) |
| cfdw-dw-092 | 0.2 | 44 | 0 | 1 | +0.0186 (9, 10, F) | -0.0218 (2, 4, F) | -0.0218 (2, 4, F) |
| cfdw-dw-092 | 0.5 | 42 | 1 | 2 | +0.0123 (4, 10, D) | -0.0307 (9, 9, D) | +0.0216 (9, 1, D) |
| cfdw-dw-092 | 1 | 44 | 1 | 0 | +0.0161 (9, 10, D) | -0.0566 (9, 10, D) | +0.0210 (9, 2, D) |
| cfdw-dw-092 | 1.5 | 45 | 0 | 0 | +0.0057 (2, 10, D) | -0.0159 (9, 9, D) | -0.0143 (4, 3, D) |
| cfdw-race-085 | 0.1 | 27 | 6 | 12 | +0.1318 (9, 9, D) | +0.0923 (9, 10, F) | -0.0444 (9, 5, D) |
| cfdw-race-085 | 0.2 | 38 | 3 | 4 | +0.0221 (4, 10, D) | -0.0523 (9, 7, F) | +0.0262 (2, 3, D) |
| cfdw-race-085 | 0.5 | 40 | 3 | 2 | +0.0191 (4, 10, D) | -0.0742 (9, 8, D) | -0.0266 (9, 6, D) |
| cfdw-race-085 | 1 | 42 | 2 | 1 | +0.0377 (9, 10, F) | -0.2164 (9, 10, F) | -0.0285 (4, 3, D) |
| cfdw-race-085 | 1.5 | 43 | 2 | 0 | +0.0157 (9, 10, D) | -0.1068 (9, 10, D) | -0.0131 (9, 4, F) |
| cfdw-race-075 | 0.1 | 39 | 3 | 3 | +0.0821 (9, 10, D) | +0.0682 (4, 10, F) | -0.0284 (9, 3, D) |
| cfdw-race-075 | 0.2 | 35 | 5 | 5 | +0.0207 (2, 10, D) | -0.0733 (9, 5, F) | -0.0733 (9, 5, F) |
| cfdw-race-075 | 0.5 | 32 | 8 | 5 | +0.0887 (2, 10, F) | -0.1886 (4, 9, D) | -0.0473 (4, 3, D) |
| cfdw-race-075 | 1 | 36 | 6 | 3 | +0.0180 (4, 10, D) | -0.1183 (9, 6, D) | -0.1183 (9, 6, D) |
| cfdw-race-075 | 1.5 | 35 | 8 | 2 | +0.1300 (9, 9, F) | -0.5771 (9, 9, F) | -0.0591 (9, 5, D) |
| cfdw-speed-082 | 0.1 | 40 | 3 | 2 | +0.0259 (9, -2, D) | -0.0495 (9, -4, F) | -0.0495 (9, -4, F) |
| cfdw-speed-082 | 0.2 | 40 | 3 | 2 | -0.0155 (9, -1, D) | -0.0682 (9, -4, D) | -0.0682 (9, -4, D) |
| cfdw-speed-082 | 0.5 | 39 | 5 | 1 | +0.0107 (2, 10, D) | -0.0685 (9, -4, F) | -0.0685 (9, -4, F) |
| cfdw-speed-082 | 1 | 40 | 4 | 1 | +0.0109 (9, 9, D) | -0.1420 (9, 9, F) | -0.0488 (9, -4, D) |
| cfdw-speed-082 | 1.5 | 42 | 3 | 0 | +0.0190 (9, 10, F) | -0.1569 (9, 10, F) | -0.0280 (2, 3, D) |
| naca-63-210 | 0.1 | 31 | 10 | 4 | -0.0340 (9, 1, D) | -0.0713 (9, -4, D) | -0.0713 (9, -4, D) |
| naca-63-210 | 0.2 | 36 | 9 | 0 | +0.0729 (9, 10, D) | -0.1281 (9, 9, D) | -0.1054 (9, 5, D) |
| naca-63-210 | 0.5 | 37 | 7 | 1 | +0.0415 (9, 10, D) | -0.1158 (9, 9, D) | -0.0563 (9, -4, D) |
| naca-63-210 | 1 | 35 | 9 | 1 | +0.0208 (9, 10, F) | -0.1120 (9, 8, D) | -0.0584 (9, -3, D) |
| naca-63-210 | 1.5 | 38 | 4 | 3 | +0.0159 (9, 9, D) | -0.0898 (9, 9, D) | -0.0307 (9, 4, D) |
| naca-63-412 | 0.1 | 23 | 12 | 10 | +0.0321 (9, -1, D) | -0.1004 (9, -4, D) | -0.1004 (9, -4, D) |
| naca-63-412 | 0.2 | 35 | 10 | 0 | +0.0296 (9, 10, F) | -0.0690 (9, 10, D) | -0.0607 (9, -4, D) |
| naca-63-412 | 0.5 | 39 | 5 | 1 | +0.0245 (4, 10, D) | -0.0696 (9, 10, F) | -0.0477 (9, -4, D) |
| naca-63-412 | 1 | 41 | 4 | 0 | +0.0231 (9, 10, D) | -0.0498 (9, -3, D) | -0.0498 (9, -3, D) |
| naca-63-412 | 1.5 | 43 | 2 | 0 | +0.0166 (9, 10, D) | -0.0386 (4, 3, D) | -0.0386 (4, 3, D) |
| naca-64-210 | 0.1 | 25 | 19 | 1 | -0.0312 (9, 1, D) | -0.1982 (9, -3, D) | -0.1982 (9, -3, D) |
| naca-64-210 | 0.2 | 28 | 14 | 3 | +0.0346 (4, 10, D) | -0.0891 (9, -4, D) | -0.0891 (9, -4, D) |
| naca-64-210 | 0.5 | 32 | 11 | 2 | +0.0261 (9, 9, D) | -0.1399 (9, -3, D) | -0.1399 (9, -3, D) |
| naca-64-210 | 1 | 34 | 10 | 1 | +0.0198 (9, 10, F) | -0.0838 (9, 9, F) | -0.0487 (4, 2, D) |
| naca-64-210 | 1.5 | 36 | 8 | 1 | +0.0215 (9, 10, F) | -0.0915 (4, 2, D) | -0.0915 (4, 2, D) |
| naca-66-209 | 0.1 | 20 | 20 | 5 | +0.1051 (9, -2, D) | -0.1521 (9, -2, D) | -0.1521 (9, -2, D) |
| naca-66-209 | 0.2 | 17 | 23 | 5 | +0.0443 (9, -1, D) | +0.1854 (2, 9, F) | -0.1547 (9, -2, D) |
| naca-66-209 | 0.5 | 25 | 18 | 2 | +0.0691 (2, 10, D) | -0.3523 (2, 10, D) | -0.1648 (9, 6, D) |
| naca-66-209 | 1 | 27 | 16 | 2 | +0.0684 (9, 10, F) | -0.2731 (9, -2, D) | -0.2731 (9, -2, D) |
| naca-66-209 | 1.5 | 28 | 15 | 2 | +0.0995 (9, 10, D) | -0.3498 (9, 10, D) | -0.1520 (9, -2, D) |
| naca-4412 | 0.1 | 36 | 9 | 0 | +0.0373 (9, -3, D) | -0.0635 (9, -1, F) | -0.0635 (9, -1, F) |
| naca-4412 | 0.2 | 36 | 9 | 0 | +0.0338 (2, 10, D) | +0.0426 (9, 10, D) | -0.0215 (2, 2, F) |
| naca-4412 | 0.5 | 34 | 9 | 2 | +0.0324 (2, 10, D) | +0.0248 (9, 9, D) | -0.0146 (4, 2, D) |
| naca-4412 | 1 | 36 | 9 | 0 | +0.0261 (4, 10, D) | +0.0310 (9, 8, F) | -0.0197 (4, 3, D) |
| naca-4412 | 1.5 | 37 | 6 | 2 | +0.0315 (4, 4, F) | +0.0264 (9, 8, D) | +0.0251 (4, 4, D) |
| naca-0012 | 0.1 | 35 | 9 | 1 | +0.0297 (9, -2, F) | -0.0382 (9, 10, F) | -0.0307 (9, 0, F) |
| naca-0012 | 0.2 | 44 | 1 | 0 | +0.0170 (9, -4, D) | -0.0403 (9, 10, D) | -0.0264 (9, -3, F) |
| naca-0012 | 0.5 | 43 | 1 | 1 | -0.0108 (9, 7, D) | -0.0364 (9, 10, D) | -0.0172 (9, 5, F) |
| naca-0012 | 1 | 45 | 0 | 0 | +0.0119 (2, 7, D) | -0.0128 (9, -4, D) | -0.0128 (9, -4, D) |
| naca-0012 | 1.5 | 44 | 0 | 1 | +0.0157 (2, 8, D) | +0.0131 (4, -4, D) | +0.0131 (4, -4, D) |
| blend-25 | 0.1 | 41 | 4 | 0 | +0.0230 (2, 10, D) | -0.0346 (9, -4, D) | -0.0346 (9, -4, D) |
| blend-25 | 0.2 | 42 | 3 | 0 | +0.0240 (2, 10, D) | +0.0237 (9, 10, D) | -0.0146 (9, 1, D) |
| blend-25 | 0.5 | 44 | 1 | 0 | +0.0158 (2, 10, D) | -0.0377 (2, 5, D) | -0.0377 (2, 5, D) |
| blend-25 | 1 | 42 | 0 | 3 | +0.0109 (2, 10, D) | -0.0211 (2, 4, D) | -0.0211 (2, 4, D) |
| blend-25 | 1.5 | 45 | 0 | 0 | +0.0084 (2, 10, D) | +0.0221 (9, 3, D) | +0.0221 (9, 3, D) |
| blend-50 | 0.1 | 43 | 2 | 0 | +0.0209 (2, 10, D) | -0.0303 (9, -3, D) | -0.0303 (9, -3, D) |
| blend-50 | 0.2 | 44 | 0 | 1 | +0.0192 (2, 10, D) | -0.0136 (9, 7, D) | +0.0127 (9, -4, D) |
| blend-50 | 0.5 | 43 | 1 | 1 | +0.0131 (9, 10, D) | +0.0308 (9, 1, D) | +0.0308 (9, 1, D) |
| blend-50 | 1 | 42 | 0 | 3 | +0.0090 (2, 10, D) | +0.0241 (4, 4, D) | +0.0241 (4, 4, D) |
| blend-50 | 1.5 | 44 | 0 | 1 | +0.0071 (2, 10, D) | +0.0155 (9, 5, D) | +0.0155 (9, 5, D) |
| blend-75 | 0.1 | 44 | 1 | 0 | +0.0178 (2, 10, D) | -0.0597 (9, -4, D) | -0.0597 (9, -4, D) |
| blend-75 | 0.2 | 43 | 1 | 1 | +0.0258 (9, 10, D) | -0.0231 (9, 6, D) | -0.0231 (9, 6, D) |
| blend-75 | 0.5 | 44 | 1 | 0 | +0.0132 (9, 10, D) | -0.0364 (2, 4, D) | -0.0364 (2, 4, D) |
| blend-75 | 1 | 44 | 0 | 1 | +0.0076 (9, 10, D) | -0.0184 (4, 4, D) | -0.0184 (4, 4, D) |
| blend-75 | 1.5 | 44 | 0 | 1 | +0.0083 (9, 10, D) | -0.0268 (2, 3, D) | -0.0268 (2, 3, D) |

### 6.3 The owner's wing, in newtons

**Compared with XFOIL strip by strip at 10, 15 and 20 kn: the profile drag differs by at most 0.04 N of 13 to 33 N, over 92 to 100 % of it; largest strip 1.2 %. Not validated.** These are the words for this wing (the CFD lens); it is never called "checked".

The wing file has SHA-256 `e939f762cbfed2af7b2a5dc8d532415a8c6d8c68737668724fee5dfa3e3a2b54`. 64 strips a side, each with its own shape, Re and angle.

| Speed | Ncrit | Wing drag, product | Profile part | Product minus XFOIL | Share of the profile drag compared (drawn shape) | Strips outside / absent | Re of the strips | Angle of the strips |
|---|---|---|---|---|---|---|---|---|
| 10 kn, wing Cl 0.89 | 2 | 42.26 N | 13.96 N | +0.02 N | 94 % | 0 / 6 of 64 | 1.1e5 to 6.1e5 | 5.9 to 6.6 |
| 10 kn | 4 | 41.22 N | 12.93 N | +0.01 N | 99 % | 0 / 3 | | |
| 15 kn, wing Cl 0.39 | 2 | 32.83 N | 19.82 N | +0.01 N | 97 % | 0 / 3 | 1.6e5 to 9.1e5 | 1.3 to 1.7 |
| 15 kn | 4 | 31.10 N | 18.10 N | -0.01 N | 92 % | 0 / 5 | | |
| 20 kn, wing Cl 0.22 | 2 | 41.03 N, flagged | 33.42 N | +0.01 N | 94 % | 0 / 3 | 2.2e5 to 1.21e6 | -0.4 to -0.1 |
| 20 kn | 4 | 38.45 N, flagged | 30.84 N | +0.04 N | 100 % | 0 / 1 | | |

- Differences of single strips have both signs and mostly cancel. The largest is 1.2 %, on the drawn or the fitted shape.
- **By the rule, no speed of this wing is "checked", because an angle beside its strips is not held.** At 10 knots 7 degrees: absent for blend-50 and blend-75, outside
  for the tip section at Ncrit 9. At 15 knots: 1 degree for the root (absent) and for blend-50 (absent, and outside at Ncrit 9), 2 degrees for blend-25 (absent). At 20 knots:
  0 degrees for blend-50 and -1 degree for blend-75 (absent). A wing drag does not use Ncrit 9. So no hole that counts for these three drags is a
  difference at Ncrit 2 or 4. The rule asks more than this wing needs, and it was not changed for that.
- The limit of 3 % is 0.4 to 1.0 N on this wing. The two flows that the product states (Ncrit 2 and 4) are 1.0 to 2.6 N apart. The measured difference
  from XFOIL is far under both.

### 6.4 Shown only: XFOIL against itself

- **Panels.** For surf-118, surf-105, dw-105, dw-092 and the blends 240 panels change ln Cd by at most 0.008 up to 6 degrees. For others it is more: the
  tip section by up to 0.040 to 6 degrees and 0.17 to 10 degrees, cfdw-race-075 by 0.13 and 0.70. There the reference is itself unsettled by more
  than the limit, so "outside" cannot be charged to the network alone.
- **Trailing edge.** An edge open by 0.5 % of the chord adds 4 to 5 % of drag on the owner's three sections (mean to 6 degrees; at most 8 %), at Re 5e5 and 1e6. The product computes a
  sharp edge. 0.4 mm is 0.34 % of the root chord and 2 % of the tip chord of this wing. So the built edge could add roughly 0.5 to 1.7 N to the 13 to 33 N of
  profile drag (**Inferred**: 4 to 5 % of it; not run for the wing). If so, that is more than every difference between the network and XFOIL found on this wing.
- **Fit.** Drawn against fitted: under 0.7 % in drag for every cfdw section and blend. For the NACA 6-series it is not small, to 6 degrees, in ln Cd: up to 0.05 (63-412), 0.08 (63-210), 0.15
  (64-210) and 0.25 (66-209). So AP-02 is real, in the recipes "Swept Pump Endurance" and "Gull Course Race", and in those with naca-63-210 and naca-63-412 too.
- **One start alone.** 368 points rest on one start. At Ncrit 9 and Re 1e5 or 2e5 whole continued starts gave no point (Inferred: XFOIL ended the walk after its first failures), so for the tip section, race-075,
  speed-082 and naca-66-209 most of these points come from the fresh start alone. A cold start can settle on another flow with a separation bubble (R7a of FR-091 says so).

### 6.5 What this cannot say

- XFOIL is the training reference of the network. **Agreement is not validation**, and none of these numbers says that the drag in water is right.
  `measured-data.md` lists measurements that could begin to.
- It holds for the shapes at the thickness named here, smooth, in steady flow, with a sharp edge and no free surface, junction, roughness or cavitation.
- The study admits no Reynolds number. One run was made; a second run was not.
- The table of residuals in batch 37 was made at one thickness of its wing file (its values for NACA 0006 to 0012 are equal, so this is Inferred). By the path of the recipes the
  cfdw sections fit about five to ten times better: 2e-6 to 7e-6 c.

### 6.6 For the Owner (proposals, nothing changed)

1. naca-64-210, naca-66-209 and naca-63-210: their drag reads "not checked for this section". No recipe with them is ranked on a drag difference before that.
2. The other sections: "compared with XFOIL for this section, angles …; not validated". Where a strip stands at an angle that is not held: "computed, not checked".
3. To fill the absent XFOIL points would close the holes that matter for this wing. A rule for that, for example a third start, must be written before it is run. It would need a ruling.
4. The blunt trailing edge is probably the larger error for this wing (Inferred, 6.4). A study of it is worth more than a finer comparison with XFOIL.
5. The check against measured data in `measured-data.md`, part A.

### 6.7 How much of the wing's profile drag lies on points that passed

For Ruling 431, part D1: the CFD and the hydrodynamics lens set the share that a drag needs before it may decide. Computed by `share.py` from the tables of this
study, after the result; nothing was run, and no share is proposed here.

| Speed | Ncrit of the drag | A. The strip's own point passed | B. Angles held by the rule (Ncrit 2, 4, 9) | C. Angles held at Ncrit 2 and 4 | D. The grid points around the strip passed, at the Ncrit of the drag |
|---|---|---|---|---|---|
| 10 kn | 2 / 4 | 91 % / 99 % | 30 % / 28 % | 65 % / 65 % | 100 % / 98 % |
| 15 kn | 2 / 4 | 97 % / 92 % | 32 % / 32 % | 32 % / 32 % | 39 % / 63 % |
| 20 kn | 2 / 4 | 94 % / 100 % | 0 % / 0 % | 0 % / 0 % | 36 % / 100 % |

- **A** needs XFOIL on every strip of the wing itself, for both shapes. The rest is absent XFOIL points; no strip was outside.
- **B** is what the verdicts of 6.1 give. A strip counts when both whole angles around its own angle are held for both judged shapes beside it (root, blend-25, blend-50, cfdw-surf-105,
  blend-75, tip). A strip above Re 1e6 does not count, because the verdicts end there; at 20 knots that is the inner part of the wing.
- **D** asks only what stands next to the strip: two shapes, two angles, two Reynolds numbers (up to 1.5e6), at one Ncrit.
- **Why B is low and A is high:** a hole is one absent XFOIL point among the nine of an angle, and it takes away the drag of a whole piece of the span. At 20 knots two absent points
  (blend-50 at 0 degrees and blend-75 at -1 degree, both at Re 1e6, Ncrit 2) and the end of the range at Re 1e6 bring it to zero, although every strip that XFOIL solved agrees within 1 %.
- So a share on B measures mostly whether XFOIL converged. A share on A measures agreement, and it costs an XFOIL run for each wing.
