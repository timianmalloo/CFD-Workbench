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
  NACA 0012 alone. Sections 1 to 4 are the rule, committed before the first run. Results stand below them.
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
