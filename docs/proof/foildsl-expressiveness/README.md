---
id: proof-foildsl-expressiveness
title: "FoilDSL expressiveness: which features of an imported foil the language holds"
type: proof-pack
status: in-review
owner: "@opus-coord-8w"
phase: "specification: stages 1 and 2 of XS r4a (Rulings 392 D1 and 400 D1); the non-author read of stage 2 is pending"
tags: [foildsl, cad-import, geometry, expressiveness, ruling-392, ruling-400]
links:
  - { to: spec-foildsl, rel: depends-on }
  - { to: spec-foil-import-and-rider-verbatims, rel: relates-to }
  - { to: rulings, rel: implements }
review-by: "2027-06-29"
summary: >-
  One row for each limit of FoilDSL and each named feature of a real foil: held, approached with more stations, not
  held or not settled, with the line that decides it. Stage 2 measured three made shapes through Placement: a smooth
  loft needs more than six sections for 0.010 mm, at most 8, where the product proves six; an elliptic tip closed to a point comes within
  0.0002 mm, and one that ends at the minimum chord stays 0.034 to 0.241 mm off; an arch and a quarter-chord twist fit
  with 8 control points. No real foil was measured.
---

# FoilDSL expressiveness

**Question (Ruling 392, D1).** Can FoilDSL express the foils that people import? If not, which limit binds?

**Stage.** Stage 1 read documents and source code (base: `main` at `8eea29b6`). Stage 2 measured three shapes made from
formulas (base: `main` at `98e7f633`); its numbers are in [Stage 2](#stage-2-three-made-shapes-measured). No foil file was measured.

## Result

1. **The language holds the usual wing, within its class of curves.** Outline, arch, twist and thickness are free laws,
   and each station may have its own section, with corners, kinks and a blunt trailing edge. "Held" is exact only when
   the law *is* a cubic spline of at most 16 points, and the section side a degree 5 spline of at most 32 (E13). A law
   of a higher degree, or with more points, is not held exactly: it is fitted, and the fit has a distance.
2. **Five features have no construct:** two different halves (1b), a part that stands upright (2b), parts that are not
   the wing (12), a side that folds back over the chord (14), and a free tip cap or a sloping end face (10f).
3. **Detail beyond the point caps (5b, 6b) and rational curves (9) are not held exactly.** They may still come within
   0.010 mm. An elliptic outline does: 0.0054 mm at 8 points and 0.0002 mm at 16 (measured). The others are not measured.
4. **"More stations" helps only the section shape** (E18): camber, and the unit thickness shape. Outline, arch, twist
   and thickness are refined by control points, and these end at 16. For the arch and the quarter-chord twist of
   stage 2, 8 points were enough (measured). In rows 8 and 11b the *position* is approached: the loft of
   stage 2 comes under 0.010 mm with at most 11 sections, or with 8 when each profile is shifted; six fail both ways. The
   tangent keeps a jump at each station and at the mirror plane. It belongs to the linear blend, not to the fit: 0.1016° at 11.
5. **The product stops earlier than the language.** Its proof carries at most six profile definitions, and four when they
   use all 32 points (recomputed from the code; run in stage 2: six certify and seven are refused at 10 points a side, four
 certify at 32; five certify at 16 and six do not). Analysis refuses a tip chord under
   max(5 mm, 2 % of the root chord). See [Limits of the product](#limits-of-the-product).
6. **Which simple cases would fail today, and where:**
   - in the product: a smooth foil that needs more than six profile definitions (8, 11b; measured on one loft), and a tip
     that closes (10c, 10e; measured on one ellipse). The arch of stage 2 needs at most five, which the product proves;
   - in the language: a front wing drawn with its mount (12), where the import can leave the mount out.

## How to read the table

- **held**: the language states the feature exactly, for shapes that are splines of its own degree and point count. No
  tolerance is used. The table does not judge whether the curves of a real foil are of that class; many files will need a fit (Flagged).
- **approached with more stations**: not exact; the distance is expected to fall as stations are added. This is a claim
  about a trend, and about *position* only. Stage 2 measured it on one made shape for each row; for other shapes it is Inferred.
- **approached with more control points**: the same, for a curve that control points refine and stations do not. A row may say so
  only when a measurement reaches 0.010 mm at or under the cap of 16 points; one that levels off above it may not. Added in
  stage 2; `check_register.py` tests it against [the measured verdicts](#measured-verdicts).
- **not held**: the language has no construct for it, or forbids it.
- **not settled**: the documents cannot decide. The last column names the measurement that would.
- **The verdict is about the language, and it means exactly.** The parser decides where it and the spec differ
  ([trap 2](#answers-to-the-traps)).
- **What real foils do is `Flagged` in every row.** No foil file and no maker's drawing was opened.
- `E` numbers point to the [evidence register](#evidence-register). Each verdict is `Verified` by its evidence, unless
  the row says `Inferred`.

## The table

| # | Feature | What real foils do with it (Flagged) | The limit | Line of the language | Verdict | Why | What a measurement would settle |
|---|---|---|---|---|---|---|---|
| 1a | Axes | A file has its own origin and axes | One fixed frame, origin at the root leading edge | DSL 184 (E1) | **held** | A rotation and a move bring any foil into the frame; the shape does not change | Nothing |
| 1b | Two halves that differ | Scans, damage, a wing built unevenly on purpose | The port side is the exact mirror | DSL 185 (E2), DSL 45 (E3); the parser demands `mirror_y` (E4) | **not held** | There is one half in the source, and no place for a second | How far the worse half of a real foil lies from the mirror; needs a real file |
| 2a | Banked section planes, bank well under 90° | Sections drawn square to an arched span line | Every section lies in a plane of constant y | DSL 279 (E5), DSL 275 (E6), DSL 218 (E18) | **approached with more stations** (measured on one arch, bank up to 23.6°) | The same surface can be cut again by planes of constant y. Two parts must then be fitted. Camber and unit shape follow the stations. But the cut is thicker by 1 / cos(bank), and the edges shift: these belong to the thickness, edge and arch curves, which stations do not refine and which end at 16 points (Inferred). **Measured:** `d` 0.0823 mm at 2 sections, 0.0060 at 5; 8, 12 and 16 points give the same within 0.0002 | A steeper arch |
| 2b | An outer part that turns up until it stands upright | Winglets, strongly drooped tips | Y is the half span times eta, so height is a function of y | DSL 275 (E6); arch abscissae strictly increase (E7, E8) | **not held** | An upright part has many heights at one y. Earlier still, a cut through a steep part gets thicker than its chord, and thickness must stay below 1 (E9). Inferred: for a local t/c of 0.10 that is at a bank of about 84° | Nothing at 90°. For steep parts, the bank at which `d` leaves 0.010 mm |
| 3 | Twist about another axis than the leading edge | Many tools twist about the quarter chord | Twist turns about the leading edge | DSL 185 (E10), DSL 273-277 (E6) | **approached with more control points** (measured on one twist law) | At one station the other axis is exact: move the leading edge and the height. Along the span that move is a product of chord and sine of twist, which a cubic spline does not hold exactly (Inferred). **Control points refine it, not stations** (E18), and they end at 16. **Measured:** `d` 0.0013 mm at 8 points, 0.0001 at 12, 0.00003 at 16, for any number of sections | Nothing for smooth laws |
| 4 | Pitch datum | A mounting face or a fuselage line sets zero | The language fixes the frame, not what zero pitch means | DSL 184 (E1) fixes x and z at the root and leaves twist free (E11) | **held** | Any root pitch is a root twist. What it was measured against is not geometry, and the language has no field for it | Nothing |
| 5a | A kink in the outline or the arch | Gull wings, a cranked leading edge | Interior knots may repeat up to three times | DSL 190-191 (E12) | **held** | A triple knot gives a corner. It costs three control points, so a curve has room for four (Inferred: 12 interior knots at 16 points) | Nothing |
| 5b | Channel detail beyond the point cap, or of a higher degree | Bumps along the leading edge; outlines drawn with degree 5 curves | Degree 3 and at most 16 points | DSL 192 (E13), parser (E14) | **not held** | Detail that needs a 17th point has no place, and stations carry no outline, arch, twist or thickness (E18). A curve of a higher degree is fitted, not copied | How many points real outlines need for 0.010 mm; needs real files |
| 6a | A corner inside a section | A step, a flap line, a hard chine | Interior knots may repeat up to five times | DSL 190-192 (E12, E13) | **held** | Five equal knots give a corner. A side has room for five corners (Inferred: 26 interior knots at 32 points). A vertical step is not a corner: see row 14 | Nothing |
| 6b | Section detail beyond the point cap | Scanned or hand-made noses, many-point sections | Degree 5 and at most 32 points for each side | DSL 192 (E13), parser (E14, E61) | **not held** | Detail that needs a 33rd point has no place. Another station has its own 32 points, but it does not refine this one | `d` at 16, 24 and 32 points for a hard section shape |
| 7 | One knot vector for all stations | Each section is drawn with its own points | None in the language | DSL 206 (E15), DSL 261-262 (E16) | **held** | Each side of each profile states its own knots. FI 136 is a rule of the fit ([trap 1](#answers-to-the-traps)). **The product evaluates such a foil on copies**: exact when the knots nest, otherwise fitted by least squares (E67), with a limit of 10 µm (E68). That is the whole budget of a conversion | The copy residual, in every fit |
| 8 | A blend between stations that is not linear | A CAD loft that is smooth across its sections | One linear blend, and no other mode | DSL 259-260 (E17) | **approached with more stations** (measured; position only) | For a smooth shape the ordinate error falls with the square of the spacing. A tangent jump, in proportion to the spacing, stays at each station. The spanwise curvature of the blend never converges. **Measured:** `d` 0.0351 mm at 6 sections, 0.0088 at 11, 0.0017 at 24; largest jump 0.2026°, 0.1016°, 0.0442°, at the mirror plane. With shifted profiles 8 sections are enough | How fast the sections of real foils change; needs real files |
| 9 | Rational surfaces: circles, conics, weighted patches | Circular noses, elliptic outlines, STEP and 3DM faces | All weights are exactly one | DSL 191 (E19); a point is two numbers (E20) | **approached with more control points** (measured on one elliptic outline only) | A polynomial spline does not hold a circle or an ellipse exactly. Control points bring it nearer, stations do not. **Measured:** a quarter ellipse of 400 mm comes within 0.0054, 0.0007 and 0.0002 mm at 8, 12 and 16 points | Circular noses and weighted patches |
| 10a | Tip: flat end | A tip cut square | The default tip is a flat end at the half span | DSL 220 (E21) | **held** | The end face lies in the plane of the last section. A sloping end face is row 10f | Nothing |
| 10b | Tip: half-elliptic cap | A tip rounded over its thickness | One ratio, 0.25 to 2.0 | DSL 221 (E22) | **held** | Held for this one form only. Any other cap is row 10f | Nothing |
| 10c | Tip: point | A tip that runs to a point | Chord zero at eta = 1 only | DSL 223 (E23) | **held** | The language has it. **The product never admits it** (E37) | Nothing |
| 10d | Tip: rounded corners in the outline | A rounded outline at the tip | One blend rule, `cfdw-corner/1`, with a radius for each corner; version 4.3 | DSL 222 (E24) | **held** | Held for this one form only. Another corner shape must be drawn with the edge curves (rows 5b and 9) | Nothing |
| 10e | Tip that closes smoothly in both views | Rounded tips, elliptic outlines | A tip mode, and the end of each edge curve | `point`: DSL 223 (E23); vertical edges since 4.2: DSL 197-198 (E7), parser (E70) | **held** | `tip point` closes the chord, and a vertical tangent makes each edge end round. Thickness is a fraction of the chord, so it closes with it (E28). The parser takes the two together, and `Placement` evaluates them up to a chord of zero (measured). Exact only for edges that are cubic splines: an ellipse is row 9. **The product stops it** (E37, E65), and the smallest chord leaves 0.034 to 0.241 mm (measured) | Nothing for this outline |
| 10f | Tip: a cap of free form, or a sloping end face (split from 10e) | A shaped cap; a tip cut at an angle | Tip modes are `open`, `point` and `rounded` only | DSL 139 (E25), parser (E26) | **not held** | A cap that is not the half-elliptic form has no construct, and the last section lies in a plane of constant y (E5) | How far a real cap lies from the nearest form; needs real files |
| 11a | Thickness that changes along the span by its own law | Thick root, thin tip | A curve of its own | DSL 211 (E27), DSL 258 (E28) | **held** | Thickness is one of the five curves, free of the section and of the camber. Exact for a cubic spline of at most 16 points; otherwise row 5b | Nothing |
| 11b | Camber that changes along the span by its own law | More camber at mid span | No camber curve; camber comes from the sections | DSL 256-258 (E28); the five curves (E29) | **approached with more stations** (measured; position only) | Camber is exact at each station and linear between two. The tangent jump of row 8 applies. **Measured** in the loft of row 8: `d` 0.0088 mm at 11 sections | Same series as row 8 |
| 12 | Parts that are not the wing: mast pad, fuselage, bolt holes, a second wing (added by the author) | A front wing is often drawn with its mount | One mirrored lifting surface | DSL 36 (E30), DSL 45 (E3) | **not held** | A hole or a second body has no construct. A smooth swelling of the root is section shape and thickness (rows 8, 11a) | How much of the root must be left out of `d`; needs real files |
| 13 | Blunt trailing edge (added by the author) | Built foils have a finite edge | `closure open` lets the two ends differ | DSL 207 (E31) | **held** | The base is a straight cut, square to the chord, because both sides end at x = 1 (E32). A cut at another angle is not held | Nothing |
| 14 | A side that folds back over the chord: hooks, undercuts, vertical steps (added by the author) | Rare on wings; seen in scans | Each side has one height at each x | DSL 204-205 (E32) | **not held** | The abscissa must strictly increase between the ends | Nothing |

## Extensions that would hold it

The human's direction of 2026-12-29 asks for this: extend FoilDSL "within reason" rather than "failing on simple cases and
claiming it doesnt map". Ruling 398 sets the rule: seven conditions, and one ruling for each extension. **This section is
information for that ruling. It admits nothing, and nothing in the language was changed.** It was written before the
measurements; [each candidate after stage 2](#each-candidate-after-stage-2) gives conditions 1 and 7 as measured, and wins where they differ.

- **Order**, as Ruling 398 defines simple cases first: what needs no new construct, then a cap, then a new construct.
- **Simple case?** means: would a refusal today look to a user like a failure on a simple case? It is `Inferred`, because
  no user and no real file was consulted.
- **Size.** *Small*: one construct, an exact evaluator, no change of the stored format. *Large*: a second representation or
  a change of the continuity guarantees. *Medium*: between the two. Every size is `Inferred` from the code that was read.
- **"Stops at"** is `Verified` by its evidence. Every "smallest extension" and "touches" is `Inferred`.
- **The author's class** and **the lens's read** stand side by side. The lens is the computational-geometry reader of
  stage 1. "No class given" means that the lens named none.

| Row | Simple case? | Stops at | Smallest extension that holds it | Touches | Size and class (author) | The lens's read |
|---|---|---|---|---|---|---|
| **Certificate recount**: 2a, 8, 11b | **Yes.** An arched wing with several sections is ordinary | The proof's cost model, not the language: it adds up every profile definition (E48, E62) | **None in FoilDSL.** One query reads five curves and two profiles (E49, E63). Count the two largest profiles instead of all | The assessment, its tests and its recorded values. No grammar, evaluator, loft, mesher, export or project | Small. Admit, after fixture 1 shows how many sections are needed | **Admit with condition**: the witness names the pair; a test measures the real operations on 12 or more profiles; recorded values change by ruling. The next limit is the admission work |
| **Closing tip in the product**: 10c, 10e | **Yes.** Rounded tips are ordinary | The certificate (E37) and the minimum tip chord (E64, E65) | **None in FoilDSL.** Certify `point` | The assessment, normals at zero chord, the mesher (it refuses with a code: E73), analysis, exports, tip edits. **Ruling 93 put a closing tip out of scope for v1** (E66), on the word of the human (E57) | Medium. Admit only if the Owner reopens Ruling 93 | **Admit with condition**, ranked above the author's three: limiting normals without a division; chord proven positive on [0,1) |
| **Mount left out**: 12 | **Yes.** Many files are drawn with the mount | One lifting surface in a document (E30) | **None in FoilDSL.** The import leaves the mount out of the comparison. The spec has *interpolated, not measured* for areas a scanner could not see (E51), but such an area makes the result a draft (E52). Holding the parts themselves is a language for assemblies | The import. For real parts: everything | None, or large | No class given |
| **Channel cap above 16**: 5b; helps 2a, 3, 9 | **No** for ordinary outlines; yes for a bumped leading edge | 16 points (E13, E14) | Raise the cap | One number in the parser, one in the point model, one in the point edits, and the spec | Small. Admit if a need is measured | **Admit with condition**: a measured need; a new version token; a Schoenberg-Whitney test before each fit |
| **Section cap above 32**: 6b | **No** for ordinary sections; scans may need it | 32 points (E13, E61) | Raise the cap | The parser, and the certificate: more spans leave room for fewer profiles (E34) | Medium. Wait until measured | No class given |
| **Vertical tangent on `thickness` and `dihedral`**: end of 2b; a thickness ratio that ends round | **Partly** | Both may not repeat their last abscissa (E8); only the two edges may (E7) | Allow the vertical tip tangent on them too | Grammar rule and parser (one condition), the tangent check, tip edits, and a check of every reader at a steep end. One routine evaluates every such curve (E50) | Small. **The author withdraws it for the closing tip**, which the language holds without it (10e). For the rest: wait until measured | **Refuse until measured**: not what 10e lacks. Sections do not bank, so the thickness square to the surface goes to zero at a vertical end |
| **Twist-axis number**: 3 | **Yes, if it failed.** Quarter-chord twist is ordinary | The pivot is fixed (E10) | One optional number: the pivot as a fraction of the chord, 0 when absent | Grammar and parser, the placement formula (one definition, two call sites: E53), the geometry identity, twist display and edits | Small. Wait until measured, probably needless: 16 points may hold it | **Refuse**: it changes the placement formula, so it is a new evaluator; a surface states no axis |
| **Rational weights**: 9 | **Yes, if it failed.** An elliptic outline is ordinary | Weights are one (E19) | An optional weight for each point | Grammar and parser, every evaluator, the certificate (polynomial spans today), and the export, which is non-rational (E55). It would hold circles and ellipses, **not** a rational CAD patch, because the blend stays linear | Medium. Refuse, unless fixture 3 levels off above 0.010 mm | **Refuse**: fit with a residual. Its estimate for a quarter ellipse of 400 mm: 0.001 to 0.01 mm at 8 points, under 0.001 mm at 12 (Inferred, with the vertical tip tangent) |
| **Free cap**: 10f | **Partly** | Three tip modes (E25, E26) | A cap surface of its own | Everything that closes the tip | Large. Refuse: a second representation | No class given; the lens confirms the row as not held |
| **Arch coordinate**: 2b, a real winglet | **Partly.** A winglet is easy to name, and rarer on foils (Flagged) | Y is a function of eta alone (E6) | A span coordinate along the arch, with Y a curve of its own | Grammar, evaluator, areas and spans, certificate, mesher (it asks for sections by y: E56), exports, analysis | Large. Wait for a real file | No class given |
| **Second half**: 1b | **No.** A small difference is a draft with a number | One mirrored half (E2, E4) | A second set of curves and stations for port | Everything that mirrors | Large. Refuse for now | No class given |
| **Folded side**: 14 | **No** | One height at each x (E32) | A side as a free curve in the plane | The blend itself, which compares equal x | Large. Refuse | No class given |

**The seven conditions of Ruling 398 (D2).** The conditions: (1) a class of real shapes, with a measured distance · (2) one
authority · (3) an exact evaluator of the present class · (4) every reader follows or refuses · (5) stored projects and
their hashes stay · (6) a person can see and edit it · (7) the cost is measured. **meets**: on the evidence read, Inferred ·
**measure**: needs a fixture · **design**: can be met, and a design slice must show it · **fails**: as proposed.

| Extension | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
|---|---|---|---|---|---|---|---|
| Certificate recount (no FoilDSL change) | measure | meets | meets | meets | meets | meets | measure |
| Closing tip in the product (no FoilDSL change) | measure | meets | design: normals at zero chord | design: two readers refuse with a code today | meets | design | measure |
| Channel cap | measure | meets | meets | design | design: version token | design | measure |
| Section cap | measure | meets | meets | design | design: version token | design | measure |
| Vertical tangent on `thickness`, `dihedral` | **fails** for 10e; measure for the rest | meets | meets | design | design | design | measure |
| Twist axis | measure; probably fails | meets | meets, with a design slice (was disputed: see below) | design | design | design | measure |
| Rational weights | measure; probably fails | meets | **fails**: a rational evaluator is another class | design | design | design | measure |
| Free cap | measure | **fails** | design | design | design | design | measure |
| Arch coordinate | measure | meets | design | design | design | design | measure |
| Second half | measure | meets | meets | design | design | design | measure |
| Folded side | measure | meets | **fails**: the blend needs one height at each x | design | design | design | measure |

**Where the author and the lens differ.**

- *Twist axis.* Both end at "not now". The author's reason is condition 1: a surface states no axis, and control points may
  hold the shape. The lens also calls it a new evaluator. The author reads it as the same closed formula with one more
  constant, exact in the same class, which leaves every present source unchanged at zero. **On its second read the lens
  withdrew "new evaluator".** Its refusal stands on condition 1 alone.
- *A closed tip is always a draft.* The lens infers this from the minimum chord. The author agrees for `tip open`: an
  elliptic tip with a root chord of 150 mm and a half span of 400 mm ends 0.22 mm short at 5 mm (Inferred; 0.08 to 0.50 mm
  for root chords of 250 to 100 mm). `tip rounded` adds a cap beyond the last section (E22) and may fill part of
  that. So "always" is not shown. And the minimum gates analysis, not conversion.
- *An older build may crash.* The lens names `AuthoringSession.cs:5160`. The parser wrapper that it calls throws the
  refusal code before that line reads the definition (E71). So it refuses.

**What an older build does.** A FoilDSL extension lives in the source text, and a project stores that text. So it adds no
key to the project, and the rule that refuses unknown keys (E58) is not met. But an older build parses *every* stored source
when it opens a project (E59), and it refuses a version that it does not know (E42). So one accepted revision in a new
version makes the whole project unreadable for an older build. It is refused, not misread. Read in the code, not run. Two
habits of today limit the effect: a new foil takes the higher version only when it uses the feature (E60), and the feature enters the
geometry identity only when it is used: `corners` does that today (E54), and an extension would have to do the same.

**Not proposed:** a second blend mode for row 8 and a camber curve for row 11b. More stations are expected to hold the position. If a
measurement shows that they do not, a smooth blend is large (it changes the continuity between stations) and a camber curve
is medium (a sixth curve beside five that 28 source files name).

## Answers to the traps

**Trap 1: one knot vector.** FI 136 is a rule of the fit, not a limit of the language.

- Upper and lower use their own knot vectors (E15), and the blend compares equal x, not equal spline parameters (E16).
- The parser checks each curve alone. It never compares the knots of two curves (E14).
- The product adds two rules of its own. (a) If stations use different spacings, it evaluates derived copies on one
  shared spacing (E38, E69). Copies are exact only when knots nest; otherwise they are least-squares fits (E67) with a
  limit of 10 µm (E68), as much as a conversion may move in all. Section edits enforce that limit (E78); the assessment
  was not seen to do so. (b) If upper and lower of *one* profile differ in knots
  or abscissae, the parser takes the foil and the assessment answers *Unsupported* (E39).
- So one shared knot vector is a good choice for the fit: it avoids the copies. For XS r4b: FI 136 should move from the
  limits of the language to the rules of the fit.

**Trap 2: version 4.3.** The spec contradicts itself. Its grammar has 4.3 (E40) and its rule 8 describes 4.3 corners
(E24), but rule 3 gives the point range for 4.1 and 4.2 only (E13) and says that any other version is refused (E41).
The parser takes 4.3 (E42) and gives it 4 to 16 points (E14). **Every verdict here uses the parser.** The contract
names this gap as FR-248; it is not fixed here.

**Trap 3: trends.** "Approached with more stations" stood in rows 8 and 11b in stage 1, Inferred; stage 2 measured both. An
example of the model, with numbers chosen by the author: the error is at most `h² / 8 · chord · |C''|`, where `h` is the
spacing in eta and `C''` the second derivative of the camber law. For a chord of 150 mm and a camber that changes by
`0.02 · eta²`, six equally spaced stations give 0.030 mm and ten give 0.009 mm. The first is above 0.010 mm. The tangent
jump at a station is `h · chord · |C''|` over the half span: for 400 mm, 0.17° at six stations and 0.10° at ten. The
import spec reports a jump above 0.1° as a corner (E72).

**Trap 4: is there a cap on stations?** Yes, in the spec and in the parser: 4,096 assignments and 4,096 profiles
(E43, E44). The source limit of 1 MiB (E45) binds first when sections are full: Inferred, about 200 profiles of 32
points a side at 17 digits. **The certificate of the product binds long before both**, as the next section says.

## Limits of the product

These are not limits of the language. They change no verdict above. An import meets them first.

| Limit | Evidence | Label |
|---|---|---|
| The proof carries at most **six profile definitions**; the seventh is *not assessed*. The bound counts definitions, not stations: many stations may share one | The bound is one million operations (E33). It adds 63,488 for each side of each definition (E62). Seven definitions, the five curves and the fixed part give 1,083,152 before any blend work | Verified by the author's arithmetic on the code, and measured in stage 2 on one loft. Two tests state it (E74, E75); they were not run here |
| Fewer with more points: six up to 10 points a side, five up to 25, four up to 32 | The author's recomputation of the whole formula gives the same three edges as the project's measurement on a branch build (E34). That report labels "seven or more: never" as Inferred | Verified by recomputation; not run |
| Analysis and export refuse a foil without the certificate | E35, E36 | Verified by reading |
| A pointed tip is *Unsupported*, and a session never admits one | E37, E76 | Verified by reading |
| Analysis refuses a tip chord under max(5 mm, 2 % of the root chord). Tip edits refuse it too, by Ruling 93. The geometry itself still opens and certifies | E64, E65, E66 | Verified by reading |
| Upper and lower of one profile must share knots and abscissae, or the foil is *Unsupported* | E39 | Verified by reading |
| Stations whose knots do not nest are evaluated on fitted copies, with a limit of 10 µm | E67, E68, E69 | Verified by reading |

**The first limit belongs to the cost model of the proof, not to the representation.** One query reads five curves and two
profiles (E49, E63). Counted that way, the bound is at most 670,898 at 32 points, for any number of sections (recomputed by
the author and by the lens, with 13 spans for each curve).

**What it means for rows 2a, 8 and 11b.** A fit "at the caps" of 32 points a side has room for four profile definitions.
`Placement` itself evaluates more, because it asks only for a parsed foil (E46), so a measurement can go further than an
accepted foil can.

**What it means for rows 10c and 10e.** The language needs only a chord above zero, so an import could be near its source and
still be refused by analysis. A foil that can be analysed ends at the minimum chord, short of a closing tip.

## Stage 2: three made shapes, measured

Ruling 400 (D1) ordered it. `fixtures.cs` makes each shape from a formula, reads it as points, fits a FoilDSL source by least
squares (in fixture 3 the fitter is also told the angle of the ellipse, to space the points of the edges), and measures the source as the product's `Placement` evaluates it. Every number here is **measured** by the command
above its table, unless a label says *recomputed* or *Inferred*. Lengths are in millimetres.

- **`d`** is the largest of the distance, the largest-thickness difference and the trailing-edge difference (E83). Both
  directions are taken: from the file on rows at most 1 mm apart, from the foil on 129 by 2,001 points for each interval (E82).
  Upper is matched to upper only. The numbers are sampled, not a bound. At a sampled point the search can stop short of
  the nearest foot, so a distance can be over-reported there, not under-reported.
- **Tangent jump**: the largest angle between the one-sided surface normals of the fitted foil, at the inner stations and,
  as a number of its own, at the mirror plane.
- **Copy residual**: 0 in every fit, by the product's own measurement (`Compatible.Matches`). All sections of a fit share
  one spacing, so the product makes no copy (E81). If it made one, `d` would include it, because `d` is measured on `Placement`. A fit with a spacing of its own for each section was not measured.
- **The shapes are the author's**, with a half span of 400 and a root chord of 150. That real foils are like them is Flagged.

### The control

`dotnet run -c Release docs/proof/foildsl-expressiveness/fixtures.cs -- control` (14 s; exit 0 only when all of this holds)

Every other case runs the control first, in the same run, and writes no row when it fails.

| Case | `d` | At or under 0.010 |
|---|---|---|
| A FoilDSL foil of 5 different sections, arched and twisted, exported and fitted again with the same sizes (10 and 10 points) | 0.000000 | pass |
| The same, fitted at the caps (16 points a channel, 32 a side) | 0.000175 | pass |
| **Red:** the fit with the inner points of station 3 raised by 0.05 | **0.049085** | **fail, as it must** |

The distance function: two plates 0.300 apart give 0.300000 both ways. A pit of 0.200 between two rows of the file gives
0.000386 from the file and 0.199315 from the foil, so one direction alone would miss it.

### Fixture 1: a smooth loft (rows 8, 11b)

`dotnet run -c Release docs/proof/foildsl-expressiveness/fixtures.cs -- loft 10 2 3 4 5 6 7 8 9 10 11 12 13 16 24` (100 s)

Camber falls from 2.5 % to 1 % of the chord along a cosine, and the place of the largest thickness moves forward. The five
channels and each single section are inside the language, so only the blend can cause a distance. Stations are evenly spaced.

| Sections | `d` | Jump at a station | Jump at the mirror plane | The product's certificate | Bound, all sections (recomputed) | Bound, two sections (recomputed) | Assessment | Proof work | One query |
|---|---|---|---|---|---|---|---|---|---|
| 2 | 0.6856 | none | 0.9314° | certified | 488,210 | 488,210 | 36 ms | 13.2 M | 17 ms |
| 3 | 0.2055 | 0.3699° | 0.4961° | certified | 615,266 | 488,210 | 40 ms | 18.8 M | 17 ms |
| 4 | 0.0952 | 0.2930° | 0.3353° | certified | 742,322 | 488,210 | 51 ms | 24.5 M | 17 ms |
| 5 | 0.0544 | 0.2340° | 0.2527° | certified | 869,378 | 488,210 | 63 ms | 30.0 M | 18 ms |
| 6 | 0.0351 | 0.1928° | 0.2026° | certified | 996,434 | 488,210 | 78 ms | 35.8 M | 19 ms |
| 7 | 0.0244 | 0.1633° | 0.1690° | **refused** | 1,123,490 | 488,210 | 85 ms | 40.6 M | 19 ms |
| 8 | 0.0180 | 0.1414° | 0.1450° | refused | 1,250,546 | 488,210 | 97 ms | 46.0 M | 20 ms |
| 10 | 0.0109 | 0.1112° | 0.1129° | refused | 1,504,658 | 488,210 | 129 ms | 57.1 M | 24 ms |
| **11** | **0.0088** | 0.1004° | 0.1016° | refused | 1,631,714 | 488,210 | 127 ms | 62.5 M | 22 ms |
| 12 | 0.0073 | 0.0914° | 0.0924° | refused | 1,758,770 | 488,210 | 150 ms | 68.2 M | 39 ms |
| 16 | 0.0039 | 0.0674° | 0.0678° | refused | 2,266,994 | 488,210 | 190 ms | 90.4 M | 25 ms |
| 24 | 0.0017 | 0.0441° | 0.0442° | refused | 3,283,442 | 488,210 | 274 ms | 134.1 M | 29 ms |

- **At most 11 sections are needed, and more than six.** 11 is an upper bound: it holds for sections taken from the shape at
  even stations. The product proves six, and at six the loft is 0.035 off. The refusal is `GEOMETRY-QUERY-OPERATIONS`.
- **8 with shifted profiles.** The blend errs to one side. Moving each section by minus a sixteenth of its second difference
  along the span spreads the error to both sides (the lens's idea and its first numbers; repeated here by
  `... -- loft-shifted 10 2 3 4 5 6 7 8 9 11`, 52 s): `d` 0.0177 at 6 sections, 0.0123 at 7, **0.0090 at 8**, 0.0044 at 11.
  Six still fail. The jump does not shrink: 0.2031° at 6 and 0.1452° at 8.
- **The jump belongs to the linear blend between sections, not to the fit.** No fit of the sections removes it; more
  sections make it smaller. It is largest at the mirror plane, where the blend meets its own mirror image. The import spec
  reports a corner above 0.1° (E72): 11 sections are still above it, at 0.1004° inside and 0.1016° at the mirror plane; 12 are
  under it.
- `d` times the square of the number of intervals stays at 0.87 to 0.89 from 5 sections on: the error falls with the square
  of the spacing. So half the change of camber and shape would need about 8 sections (Inferred). Better placed stations were not
  measured.
- **The recomputed bound is the product's number** in every row that the product certifies; the tool
  compares them. It holds the share of the blend too (E80).
- *One query* is the median time of `Placement.PlacedSections` for one eta and three chord points. It parses the source and
  prepares every section each time. All times come from a machine with other work on it: read them to about 50 %.
- **At 32 points a side** (`... -- loft 32 4 10 11`, 36 s) the distances are the same. At 11 sections: bound 1,817,250 for all
  and 670,578 for two (recomputed), assessment 382 ms, one query 37 ms, proof work 205.4 M of the 1,000 M that one
  assessment may spend (E79). That is 18 M for each section, so the work limit would stop at about 54 such sections (Inferred).

### Fixture 3: an elliptic outline that closes to a point (rows 9, 10e)

`dotnet run -c Release docs/proof/foildsl-expressiveness/fixtures.cs -- outline` (about 90 s)

One section throughout, thickness 12 %. **`tip point` with vertical edges parses, and `Placement` evaluates it**: the chord at
the tip is exactly 0 and every point is finite. The assessment answers *Unsupported*. The minimum chord is 5 mm, so that foil
ends at y = 399.778, where the ellipse has this chord. For `rounded`, the cap ratio with the smallest `d` was searched over
its whole range.

| Tip | `d` at 8 points | at 12 | at 16 | Section |
|---|---|---|---|---|
| `point` | 0.005356 | 0.000697 | 0.000181 | camber 2 %, and the same without camber |
| minimum chord, `open` | 0.2415 | 0.2415 | 0.2415 | camber 2 % |
| minimum chord, `open` | 0.2223 | 0.2223 | 0.2223 | no camber |
| minimum chord, `rounded`, ratio 0.72 | 0.1000 | 0.1000 | 0.1000 | camber 2 % |
| minimum chord, `rounded`, ratio 0.65 | 0.0343 | 0.0343 | 0.0343 | no camber |
| the minimum-chord foils, inboard of y = 390 | 0.002982 | 0.000363 | 0.000092 | both |
| the `point` foils, inboard of y = 390 | 0.005356 | 0.000697 | 0.000144 | both |

- **The minimum chord, not the outline, sets the distance.** It levels off above 0.010 with and without the rounded cap (E84).
  Points in the channels do not help.
- With camber, the cap keeps the camber height of the last section, and the ellipse does not (Inferred). 55 points
  found no match with a normal within 90°. The tool counts and drops them; it does not try the next nearest point. By the
  lens's probe all 55 are cap points, the largest valid match among them is 0.066 mm, and `d` is the same without the rule. An
  import with unmatched points is a draft for this reason too.
- Moving the end of the foil outwards does not help: 5 mm of chord is then thicker than the ellipse there, and that
  difference is part of `d` (Inferred, from E83).

### Fixture 2: a circular arch, and a twist about the quarter chord (rows 2a, 3)

`dotnet run -c Release docs/proof/foildsl-expressiveness/fixtures.cs -- arch` (72 s), then `twist`, then `both` (79 s)

Sections stand square to an arch of radius 1,000, so the bank at the tip is 23.6°. The twist reaches -4° at the tip. One
section shape throughout. The chord law and the twist law are cosines, which the channels do not hold exactly. 16 points a side.

| Sections | Channel points | Arch, no twist: `d` | jump (at a station; mirror plane) | Twist alone: `d` | Both: `d` | jump (at a station; mirror plane) |
|---|---|---|---|---|---|---|
| 2 | 16 | 0.0823 | none; 0.112° | 0.000029 | 0.0862 | none; 0.110° |
| 3 | 16 | 0.0231 | 0.044°; 0.056° | 0.000029 | 0.0228 | 0.047°; 0.053° |
| 4 | 16 | 0.0105 | 0.034°; 0.037° | 0.000029 | 0.0101 | 0.034°; 0.035° |
| **5** | 16 | **0.0060** | 0.026°; 0.028° | 0.000029 | **0.0057** | 0.026°; 0.026° |
| 6 | 16 | 0.0039 | 0.022°; 0.022° | 0.000029 | 0.0036 | 0.021°; 0.021° |
| 12 | 16 | 0.0020 | 0.010°; 0.010° | 0.000029 | 0.0015 | 0.009°; 0.009° |
| 6 | 8 | 0.0040 | 0.022°; 0.022° | 0.001336 | 0.0038 | 0.021°; 0.021° |
| 6 | 12 | 0.0038 | 0.022°; 0.022° | 0.000126 | 0.0036 | 0.021°; 0.021° |
| 12 | 8 | 0.0020 | 0.010°; 0.010° | 0.001336 | 0.0016 | 0.009°; 0.009° |
| 12 | 12 | 0.0020 | 0.010°; 0.010° | 0.000126 | 0.0015 | 0.009°; 0.009° |

- **No channel levels off above 0.010 at 16 points.** 8 points are already enough in all three cases.
- The arch needs at most five sections, and the product proves five at 16 points a side: *Certified*, bound 916,492. It refuses
  six there.
- The slices of the banked wing differ from station to station; that is what the sections must follow. At 12 sections the
  rest sits at the nose. More points a side do not change it at 6 sections (32 points: 0.0039).
- The twist needs no station and no pivot.

### Measured verdicts

The proof of each verdict that says *measured*. The checker reads this table: the case must exist, the row must quote the
distance, and the distance must be at or under 0.010 mm.

| Row | Case | Refined by | Size | `d` there |
|---|---|---|---|---|
| 2a | `arch` | sections | 5 | 0.0060 |
| 3 | `twist` | control points | 8 | 0.0013 |
| 8 | `loft` | sections | 11 | 0.0088 |
| 9 | `outline` | control points | 8 | 0.0054 |
| 11b | `loft` | sections | 11 | 0.0088 |

### Each candidate after stage 2

Conditions 1 and 7 of Ruling 398 (D2). Conditions 2 to 6 stand as in the table of stage 1. **Shown** means: on one made shape the
present limit leaves `d` above 0.010 mm. **Not shown**: no made shape did. Neither says anything about a class of real shapes,
which is what condition 1 asks for. Nothing is admitted here.

| Candidate | Condition 1: a class of shapes, with its distance (measured) | Condition 7: the cost | Conditions 2 to 6 | The author's class | The lens's class (after stage 2) |
|---|---|---|---|---|---|
| **Certificate recount** | **Shown** on one smooth loft: 0.0351 at the six sections allowed today (0.0177 with shifted profiles); 0.0088 at 11, or 0.0090 at 8 shifted | Bound at 8 and 11 sections: 1,250,546 and 1,631,714 counting all, 488,210 counting two (recomputed). At 11, one query takes 21 to 22 ms and an assessment 124 to 127 ms. The count of real operations of a query is **not recorded**: it needs a change in the product | meets 2 to 6; Ruling 400 (D2) finds no object for 2 and 5 | admit | admit with condition: the real operations of a query on 12 or more profiles |
| **Closing tip in the product** | **Shown** on one ellipse: 0.034 to 0.241 with the minimum chord, 0.0002 with `point` | `Placement` evaluates it today. The proof cost is **not recorded**: the assessment refuses a point tip before it counts | meets 2, 5; design slice for 3, 4, 6 | admit only if the human reopens Ruling 93 | admit with condition, if the human reopens Ruling 93: limiting normals at zero chord, the proof cost |
| **Channel cap above 16** | **Not shown.** 8 points are enough in fixtures 2 and 3; no channel levels off above 0.010 | not recorded; no need was found | meets 2, 3; design slice for 4 to 6 | refuse until a real file shows a need | refuse until measured, on a shape with detail |
| **Twist-axis number** | **Not shown.** 0.0013 at 8 points without it | not recorded | meets 2; 3 was disputed in stage 1, and the lens has since withdrawn that; design slice for 4 to 6 | refuse | refuse |
| **Rational weights** | **Not shown** for an ellipse: 0.0054 at 8 points without them | not recorded | meets 2; fails 3; design slice for 4 to 6 | refuse | refuse: a circular nose is not measured |

**Ruling 93.** Ruling 400 (D3) returns it to the human when the minimum chord with the tip `rounded` stays above 0.010 mm.
It does in the variant that was measured, 0.034 without camber and 0.100 with 2 % camber, with this limit: the cap ratio was the
only free number searched, and the control never runs the path of the cap. A better fit may exist.

**The lens's evidence for the human, on Ruling 93** (its words shortened; the two marked numbers are not in the tables above).
At the minimum chord the foil ends 0.222 mm short, whatever the number of points. `rounded` leaves 0.034 mm, and 0.100 mm with
camber, because the cap keeps the camber height of the 5 mm section. The gap sits in the last 0.22 mm of span, where the foil
is 0.6 mm thick (marked). Inboard of 390 mm `d` is under 0.003 mm. The lens calls the gap smaller than machining tolerance and than
the cells of a surface mesh (marked; Inferred). Keeping the rule would show *Draft, near its source*, never *Converted*.
Reopening it needs limiting normals, the proof cost, and an answer for every reader.

**No prototype evaluator was built.** Ruling 400 (D1) orders it "by need only, in two cases: the channel cap, when a fixture levels
off above 0.010 mm at 16 points; the point variant of fixture 3, when Placement refuses to evaluate it".

- **A fixture does level off above 0.010 mm at 16 points:** the minimum-chord variants of fixture 3, at 0.2415, 0.2223, 0.1000 and
  0.0343. The author built no prototype for them, because the channel cap is not the cause. The cause is the floor of Ruling
  93: inboard of 390 mm the same foils are within 0.000092 mm at 16 points, and more points would not move the end of the foil.
  Whether that reading of the ruling is right is for the Owner.
- `Placement` does evaluate the point variant, so the second case did not occur.

### Not measured in stage 2

- Real foils, circular noses, weighted CAD patches, bumps, section detail (rows 5b, 6b), a bank above 23.6°.
- Root mean square and 95th percentile of the distances. The tool gives the maximum only.
- A tip section or edges tuned to the rounded cap. The cap ratio was the only free number, so a better fit may exist.
- The copy residual of a fit whose sections have different spacings.

## Notes for the Owner on the section wishes of 2026-12-29

These are observations. They are not rows, and they propose no change of the language.

- **Thicken or thin about an unchanged camber line.** For the whole wing or a stretch of the span the language does this
  already: the thickness curve scales the section about its camber, and the camber term is not scaled (E28). Thickening one
  profile about its camber changes nothing in a wing, because its thickness is normalised (E28).
- **A freely edited camber line with the thickness kept.** The language can hold it. A profile is stored as upper and
  lower, not as camber and thickness, so the edit writes both sides as `camber ± thickness / 2`. It is exact when the
  new camber line is a spline on the same knots and abscissae as the section, with at most 32 points (Inferred, from
  E13 and E28). The exact edit adds the same amount to the upper and the lower control point at each abscissa. Inserting
  knots first gives more freedom and is exact too. Another camber line needs a fit with a measured distance.
- **Two limits of that edit.** Both sides start at (0,0), and a closed trailing edge ends at zero (E31, E32). So the
  camber line is zero at the nose and, for a closed edge, at the tail; a raised tail is chord line and twist.
- **What "thickness kept" means.** The language measures thickness vertically, at equal x (E28). Some section families
  set it square to the camber line. The two differ on a cambered section.
- **Camber lines of all stations in one view.** Camber is derived from the profile (E47), and `Placement` already computes
  the placed camber line (E77). The view needs no new data.

## Checks of stage 1

The second check is for the reader. The checks of stage 2 are the control and its two reds, above.

| Check | Observed |
|---|---|
| Every line of FI 130-137 and each of the five features of D1 has a row | FI 130: 1a, 1b · 131: 2a, 2b · 132: 3 · 133: 4 · 134: 5a, 5b · 135: 6a, 6b · 136: 7 · 137: 8, 11a, 11b. D1: banked planes 2a, 2b · blend 8 · rational 9 · tip caps 10a-10f · detail beyond the caps 5b, 6b |
| Each verdict cites a line that decides it | For the reader. `check_register.py` does not test this |
| The quoted words stand on the cited lines | `py -3.15 docs/proof/foildsl-expressiveness/check_register.py .` exits 0. **It proves only that**: a claim that is wrong, or that the words do not support, stays green |
| The checker can fail | `check_register.py . --self-test` plants six faults: a row removed, a measured row without its number, a verdict without its case, a case that does not exist, a distance that levels off above 0.010 mm, and 0.010 mm reached only above the cap. Each turns it red |
| No "held" rests on a tolerance | No row "held" names a distance |

## Evidence register

E1 to E78 were opened at `8eea29b6`, E79 to E84 at `98e7f633`; the check passes on all of them at `98e7f633`. All rows are `Verified`: the quoted words stand on the cited line or lines.
Verified means that the words are there, not that the product was seen to behave so.

| Id | Claim | Line | Words |
|---|---|---|---|
| E1 | The frame is fixed; leading edge and height are zero at the root | `docs/specs/foildsl.md:184` | `leading(0)=dihedral(0)=0` |
| E2 | The port side is an exact mirror | `docs/specs/foildsl.md:185` | `Symmetry is exactly` |
| E3 | Several surfaces and independent halves are outside the language | `docs/specs/foildsl.md:45` | `independent port/starboard halves remain outside` |
| E4 | The parser demands `mirror_y` | `src/CfdWorkbench.Core/FoilSource.cs:1745` | `Expect("mirror_y")` |
| E5 | Section planes do not bank | `docs/specs/foildsl.md:279` | `Section planes do not bank` |
| E6 | Placement: Y is the half span times eta | `docs/specs/foildsl.md:273-277` | `Y = half_span*eta` |
| E7 | Channel abscissae strictly increase; only an edge may repeat its last one | `docs/specs/foildsl.md:197-198` | `all abscissae strictly` |
| E8 | The parser holds arch, twist and thickness to that | `src/CfdWorkbench.Core/FoilSource.cs:1905` | `pair.First[0] < pair.Second[0]` |
| E9 | Thickness stays between 0 and 1 | `docs/specs/foildsl.md:224` | `Thickness is in (0,1) throughout` |
| E10 | Twist turns about the leading edge | `docs/specs/foildsl.md:185` | `nose-up about the leading edge` |
| E11 | The assessment fixes only the leading edge and the height at the root | `src/CfdWorkbench.Core/Geometry.cs:352-353` | `Root leading edge and elevation must be zero.` |
| E12 | An interior knot may repeat up to the degree | `docs/specs/foildsl.md:190-191` | `with multiplicity at most p` |
| E13 | Channels: degree 3, up to 16 points. Sides: degree 5, 6 to 32 points | `docs/specs/foildsl.md:192` | `profile sides have p=5 and N in [6,32]` |
| E14 | The parser checks each curve alone, with 16 or 10 points at most for a channel and its own limit for a side | `src/CfdWorkbench.Core/FoilSource.cs:1872-1910` | `raw.Profile ? ProfilePointLimit : AtLeast41 ? 16 : 10` |
| E15 | Upper and lower use their own knot vectors | `docs/specs/foildsl.md:206` | `using their own knot vectors and inverse abscissa` |
| E16 | Different knots do not imply a shared parameter; the blend is at equal x | `docs/specs/foildsl.md:261-262` | `Different knots/control counts do not imply shared` |
| E17 | The blend is linear, and there is no other mode | `docs/specs/foildsl.md:259-261` | `linear normalized-camber/unit-thickness blend` |
| E18 | A station holds no channel value | `docs/specs/foildsl.md:218` | `No assignment or inspection slice duplicates a channel value` |
| E19 | All weights are one | `docs/specs/foildsl.md:191` | `All rational weights are exactly one` |
| E20 | A point is two numbers | `docs/specs/foildsl.md:154` | `point = "(", number, ",", number, ")"` |
| E21 | The default tip is open, with a boundary section | `docs/specs/foildsl.md:220` | `nonzero terminal chord and a boundary section` |
| E22 | The rounded tip is one half-elliptic form with one ratio | `docs/specs/foildsl.md:221` | `semi-elliptical 3D tip cap` |
| E23 | Chord is positive, except at the end of a pointed tip | `docs/specs/foildsl.md:223` | `tip has chord zero only at eta=1` |
| E24 | Rounded corners follow one rule | `docs/specs/foildsl.md:222` | `the blends are derived under rule` |
| E25 | The grammar has three tip modes | `docs/specs/foildsl.md:139` | `"open" \| "point" \| "rounded"` |
| E26 | The parser has the same three | `src/CfdWorkbench.Core/FoilSource.cs:1762-1784` | `Choice("open", "point")` |
| E27 | One thickness channel sets the thickness | `docs/specs/foildsl.md:211` | `the single thickness channel sets effective` |
| E28 | Camber is blended linearly and not scaled; thickness is scaled by its channel | `docs/specs/foildsl.md:256-258` | `C ± thickness(eta)*T/2` |
| E29 | The channels are five, and none is camber | `docs/specs/foildsl.md:164` | `"leading" \| "trailing" \| "dihedral" \| "twist" \| "thickness"` |
| E30 | A document is one mirrored lifting surface or one profile | `docs/specs/foildsl.md:36` | `one mirrored 3D lifting surface` |
| E31 | `open` lets the two trailing ends differ; `closed` sets both to zero | `docs/specs/foildsl.md:207` | `permits distinct TE ordinates` |
| E32 | Sides start at (0,0), end at x = 1, and x strictly increases between | `docs/specs/foildsl.md:203-205` | `must be strictly increasing on the open interval` |
| E33 | The assessment refuses above one million counted operations | `src/CfdWorkbench.Core/Geometry.cs:785` | `All-query operation bound exceeds one million.` |
| E34 | Measured by the project on a branch build: four different stations at 32 points, five at 25, six at 10. The report labels seven as Inferred | `docs/proof/blend-certificate-heap/verdict.md:207` | `Seven or more: never (Inferred)` |
| E35 | Analysis refuses a foil without the certificate | `src/CfdWorkbench.Analysis/AnalysisService.cs:121-122` | `the accepted geometry is not certified` |
| E36 | Export is blocked without the certificate | `src/CfdWorkbench.Analysis/Export/ExportSession.cs:122` | `Source.Geometry == GeometryStatus.Certified ? null` |
| E37 | A pointed tip is not certified | `src/CfdWorkbench.Core/Geometry.cs:341-343` | `Only an open or rounded tip and no assertions are currently certified.` |
| E38 | Stations with different spacings are evaluated on derived copies | `src/CfdWorkbench.Core/Compatible.cs:254` | `construct compatible copy for every station profile` |
| E39 | Upper and lower of one profile must share knots and abscissae to be certified | `src/CfdWorkbench.Core/Geometry.cs:356-358` | `Independent profile x mappings are not assessed.` |
| E40 | The grammar names version 4.3 | `docs/specs/foildsl.md:132` | `'"4.3"'` |
| E41 | Rule 3 refuses a version other than 4.0, 4.1 or 4.2 | `docs/specs/foildsl.md:195` | `A version other than 4.0, 4.1, or 4.2 is` |
| E42 | The parser takes 4.3 | `src/CfdWorkbench.Core/FoilSource.cs:1736` | `"4.0" or "4.1" or "4.2" or "4.3"` |
| E43 | The spec caps profiles and assignments at 4,096 | `docs/specs/foildsl.md:327` | `4096 profiles, 4096 assignments` |
| E44 | The parser does the same | `src/CfdWorkbench.Core/FoilSource.cs:1946` | `assignments.Count <= 4096` |
| E45 | A source is at most 1 MiB | `src/CfdWorkbench.Core/FoilSource.cs:185` | `source.Length > 1_048_576` |
| E46 | `Placement` asks for a parsed foil, not for a certificate | `src/CfdWorkbench.Core/Placement.cs:956-962` | `if (!parsed.IsParsed` |
| E47 | Camber is the half-sum of upper and lower | `docs/specs/foildsl.md:210` | `Camber is the half-sum` |
| E48 | The spans that the bound adds up come from every curve of the foil, each profile side included | `src/CfdWorkbench.Core/Geometry.cs:376` | `definition.Curves.ToDictionary(pair => pair.Key, pair => Bernstein.Spans(` |
| E49 | One query reads the two sections beside it | `src/CfdWorkbench.Core/Geometry.cs:195-198` | `var b = ProfileComponents(certificate, right, x, watch);` |
| E50 | One routine reads every channel | `src/CfdWorkbench.Core/Placement.cs:543-548` | `ChannelEvaluator.At(definition.Curves["thickness"], eta)` |
| E51 | An area that the scanner could not see stays out of the maximum | `docs/specs/foil-import-and-rider-verbatims.md:148` | `interpolated, not measured` |
| E52 | A conversion has no interpolated area | `docs/specs/foil-import-and-rider-verbatims.md:161` | `no interpolated area` |
| E53 | The placement formula has one definition | `src/CfdWorkbench.Core/Placement.cs:111-118` | `abscissa * angle.Cos + z * angle.Sin` |
| E54 | Sharp corners add nothing to the geometry identity | `src/CfdWorkbench.Core/FoilSource.cs:2012-2014` | `Sharp corners add nothing` |
| E55 | Export surfaces are non-rational | `src/CfdWorkbench.Core/CadExportExtractor.cs:42` | `non-rational 3D B-spline surface` |
| E56 | The mesher asks for sections by y | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:440` | `v / halfSpan` |
| E57 | The human accepted tips of finite chord | `docs/notes/rulings.md:957` | `its ok for us to limit tips to be finite chord` |
| E58 | The project reader refuses unknown keys | `src/CfdWorkbench.Core/AuthoringSession.cs:4951` | `DOC-UNSUPPORTED-FIELD` |
| E59 | Opening a project parses every stored source | `src/CfdWorkbench.Core/AuthoringSession.cs:5160` | `SessionSource.Parse(bytes)` |
| E60 | The seeder writes the lowest version that has the features used | `src/CfdWorkbench.Core/RecipeSeeder.cs:453` | `!corners.IsSharp ? "4.3" : roundedTip ? "4.2" : "4.1"` |
| E61 | The limit of a side is 32 points | `src/CfdWorkbench.Core/FoilSource.cs:180` | `ProfilePointLimit = 32` |
| E62 | Each curve adds its share to the bound | `src/CfdWorkbench.Core/Geometry.cs:781` | `128L * (8L * p * (p + 1) + 32L * (p + 1) + 64)` |
| E63 | One query reads the edges, arch and twist once each | `src/CfdWorkbench.Core/Geometry.cs:149-152` | `Bernstein.EncloseAt(certificate.Spans["twist"], station, watch)` |
| E64 | The minimum tip chord is max(5 mm, 2 % of the root chord) | `src/CfdWorkbench.Core/TipChord.cs:16-29` | `Math.Max(FloorMeters, RootRatio * rootChordMeters)` |
| E65 | Analysis refuses a tip under it | `src/CfdWorkbench.Analysis/AnalysisService.cs:320-321` | `throw new ContractError(TipBelowFloorCode` |
| E66 | Ruling 93 puts a closing tip out of scope for v1 | `docs/notes/rulings.md:957` | `a tip point / closing tip is out of scope for v1` |
| E67 | Copies are exact when knots nest, otherwise least squares | `src/CfdWorkbench.Core/Compatible.cs:64` | `least-squares on 161 cosine-clustered samples` |
| E68 | The copy limit is 10 µm | `src/CfdWorkbench.Core/Compatible.cs:70-71` | `LimitMeters = 10e-6` |
| E69 | Placement reads the copies | `src/CfdWorkbench.Core/Placement.cs:490` | `Compatible.Of(definition, surfaceHash)` |
| E70 | The parser lets an edge repeat its last abscissa since 4.2 | `src/CfdWorkbench.Core/FoilSource.cs:1896-1897` | `ordered = points[i][0] <= points[i + 1][0];` |
| E71 | A stored source that does not parse is refused with its code | `src/CfdWorkbench.Core/AuthoringSession.cs:5664` | `if (!parsed.IsParsed) throw new ContractError(parsed.Diagnostics[0].Code);` |
| E72 | The import spec reports a tangent jump above 0.1° | `docs/specs/foil-import-and-rider-verbatims.md:139` | `A tangent jump above 0.1° is reported as a corner` |
| E73 | The mesher refuses a pointed tip with a code | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:381-382` | `CFD-MESH-TIP` |
| E74 | A test states that seven differing stations are refused by operations | `tests/CfdWorkbench.Core.Tests/BlendTests.cs:131-133` | `Equal(Geometry.OperationBoundCode, seven.Code);` |
| E75 | A test states that six certify and seven do not | `tests/CfdWorkbench.Core.Tests/StationTests.cs:306-307` | `Geometry.Assess(FoilSource.Parse(Seven())).Code` |
| E76 | A test states that a pointed tip is never admitted | `tests/CfdWorkbench.Core.Tests/GeometryTests.cs:71` | `Geometry_TipPoint_UnsupportedAndNeverAdmitted` |
| E77 | The placed camber line is computed today | `src/CfdWorkbench.Core/Placement.cs:634-642` | `The midline is` |
| E78 | A section edit is refused above the copy limit | `src/CfdWorkbench.Core/SectionEdits.cs:43-55` | `match.SurfaceDeviationMeters > match.LimitMeters` |
| E79 | An assessment may spend one thousand million units of proof work | `src/CfdWorkbench.Core/Geometry.cs:867` | `DefaultWorkLimit = 1_000_000_000` |
| E80 | A blend adds its own share to the bound | `src/CfdWorkbench.Core/Geometry.cs:784` | `operations += 64L * blendNodes` |
| E81 | A foil whose sections share one spacing is evaluated as it is, not on a copy | `src/CfdWorkbench.Core/Compatible.cs:127` | `if (!Evaluator.NeedsCompatibleFit(definition))` |
| E82 | The import spec fixes the grid from the foil to the file | `docs/specs/foil-import-and-rider-verbatims.md:144` | `129 spanwise by 2,001 chordwise points` |
| E83 | `d` is the largest of three differences | `docs/specs/foil-import-and-rider-verbatims.md:150` | ``d` is the largest of` |
| E84 | The product's rounded cap has one point formula | `src/CfdWorkbench.Core/TipCapMath.cs:41` | `EvaluateCapPoint` |

## Not verified

- What real foils do, in every row. Foil files or scans that the human owns would settle it.
- Every trend for a shape other than the three of stage 2, and every count marked Inferred.
- Every extension: its size, its reach and what it touches. None was built or tried.
- That the product behaves as the cited code reads, except for `Placement`, the parser and the assessment on the fixtures.
- What stage 2 left out is listed [there](#not-measured-in-stage-2).
