---
id: proof-foildsl-expressiveness
title: "FoilDSL expressiveness: which features of an imported foil the language holds"
type: proof-pack
status: in-review
owner: "@opus-coord-8w"
phase: "specification: stage 1 of XS r4a (Ruling 392 D1), documents only; the non-author read is pending"
tags: [foildsl, cad-import, geometry, expressiveness, ruling-392]
links:
  - { to: spec-foildsl, rel: depends-on }
  - { to: spec-foil-import-and-rider-verbatims, rel: relates-to }
  - { to: rulings, rel: implements }
review-by: "2027-06-29"
summary: >-
  One row for each limit of FoilDSL and each named feature of a real foil: held, approached with more stations, or not
  held, with the line that decides it. Nothing was measured. The language holds the usual wing. It does not hold two
  different halves, an upright tip, a rational surface or a free tip cap. More stations help only the section shape,
  and the product certifies at most six different sections, far below the 4,096 of the language. A second table gives the
  smallest extension that would hold each open row.
---

# FoilDSL expressiveness

**Question (Ruling 392, D1).** Can FoilDSL express the foils that people import? If not, which limit binds?

**Stage.** Stage 1: documents and source code were read; nothing was built, run or measured. Base: `main` at `8eea29b6`.

## Result

1. **The language holds the usual wing.** Free outline, arch, twist and thickness laws, a different section at each
   station, corners, kinks and a blunt trailing edge are all held, up to the point caps.
2. **Five features are not held at all:** two different halves (1b), a part that stands upright (2b), parts that are
   not the wing (12), a side that folds back over the chord (14), and detail beyond the point caps (5b, 6b).
3. **Two features are not held exactly, and may still come within 0.010 mm:** rational surfaces (9) and a tip cap of
   free form (10e). Only a measurement can say.
4. **"More stations" helps only the section shape.** A station carries a section and nothing else (E18). Outline, arch,
   twist and thickness are refined by control points, at most 16 for each curve. Row 3 depends on this.
5. **The product stops much earlier than the language.** The language allows 4,096 stations. The product certifies at
   most six different sections, and at most four when they use all 32 points (E33, E34). Analysis and export need that
   certificate (E35, E36). See [Limits of the product](#limits-of-the-product).

6. **The simple cases that would fail today fail mostly in the product, not in the language**: an arched foil or a smooth
   loft that needs more than six sections (2a, 8, 11b), and a front wing drawn with its mount (12). The language itself
   stops one simple case, a tip that closes smoothly in both views (10e). See
   [Extensions that would hold it](#extensions-that-would-hold-it).

## How to read the table

- **held**: the language states the feature exactly. No tolerance is used.
- **approached with more stations**: not exact; the distance is expected to fall as stations are added. This is a claim
  about a trend. It is **Inferred** in every row, because nothing was measured.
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
| 2a | Banked section planes, bank well under 90° | Sections drawn square to an arched span line | Every section lies in a plane of constant y | DSL 279 (E5), DSL 275 (E6) | **approached with more stations** (Inferred) | The same surface can be cut again by planes of constant y; the new sections vary along the span, and the blend between them is linear | `d` against the number of stations, for an arched foil drawn with banked planes |
| 2b | An outer part that turns up until it stands upright | Winglets, strongly drooped tips | Y is the half span times eta, so height is a function of y | DSL 275 (E6); arch abscissae strictly increase (E7, E8) | **not held** | An upright part has many heights at one y. Earlier still, a cut through a steep part gets thicker than its chord, and thickness must stay below 1 (E9). Inferred: for a local t/c of 0.10 that is at a bank of about 84° | Nothing at 90°. For steep parts, the bank at which `d` leaves 0.010 mm |
| 3 | Twist about another axis than the leading edge | Many tools twist about the quarter chord | Twist turns about the leading edge | DSL 185 (E10), DSL 273-277 (E6) | **not settled** | At one station the other axis is exact: move the leading edge and the height. Along the span that move is a product of chord and sine of twist, which a cubic spline does not hold exactly (Inferred). **Control points refine it, not stations** (E18), and they end at 16 | `d` at 8, 12 and 16 control points for a quarter-chord twist |
| 4 | Pitch datum | A mounting face or a fuselage line sets zero | The language fixes the frame, not what zero pitch means | DSL 184 (E1) fixes x and z at the root and leaves twist free (E11) | **held** | Any root pitch is a root twist. What it was measured against is not geometry, and the language has no field for it | Nothing |
| 5a | A kink in the outline or the arch | Gull wings, a cranked leading edge | Interior knots may repeat up to three times | DSL 190-191 (E12) | **held** | A triple knot gives a corner. It costs three control points, so a curve has room for four (Inferred: 12 interior knots at 16 points) | Nothing |
| 5b | Channel detail beyond the point cap | Bumps along the leading edge, many separate curves | Degree 3 and at most 16 points | DSL 192 (E13), parser (E14) | **not held** | Detail that needs a 17th point has no place, and stations carry no outline, arch, twist or thickness (E18) | How many points real outlines need for 0.010 mm; needs real files |
| 6a | A corner inside a section | A step, a flap line, a hard chine | Interior knots may repeat up to five times | DSL 190-192 (E12, E13) | **held** | Five equal knots give a corner. A side has room for five corners (Inferred: 26 interior knots at 32 points). A vertical step is not a corner: see row 14 | Nothing |
| 6b | Section detail beyond the point cap | Scanned or hand-made noses, many-point sections | Degree 5 and at most 32 points for each side | DSL 192 (E13), parser (E14) | **not held** | Detail that needs a 33rd point has no place. Another station has its own 32 points, but it does not refine this one | `d` at 16, 24 and 32 points for a hard section shape |
| 7 | One knot vector for all stations | Each section is drawn with its own points | None in the language | DSL 206 (E15), DSL 261-262 (E16) | **held** | Each side of each profile states its own knots. FI 136 is a rule of the fit ([trap 1](#answers-to-the-traps)) | Nothing |
| 8 | A blend between stations that is not linear | A CAD loft that is smooth across its sections | One linear blend, and no other mode | DSL 259-260 (E17) | **approached with more stations** (Inferred) | For a smooth shape the error of a linear blend falls with the square of the spacing. A slope break stays at each station and gets smaller | `d` against the number of stations, with a mark at six |
| 9 | Rational surfaces: circles, conics, weighted patches | Circular noses, elliptic outlines, STEP and 3DM faces | All weights are exactly one | DSL 191 (E19); a point is two numbers (E20) | **not held** | A polynomial spline does not hold a circle or an ellipse exactly. Control points bring it nearer, stations do not | Whether an ellipse comes within 0.010 mm at the caps |
| 10a | Tip: flat end | A tip cut square | The default tip is a flat end at the half span | DSL 220 (E21) | **held** | The end face lies in the plane of the last section. A sloping end face is row 10e | Nothing |
| 10b | Tip: half-elliptic cap | A tip rounded over its thickness | One ratio, 0.25 to 2.0 | DSL 221 (E22) | **held** | Held for this one form only. Any other cap is row 10e | Nothing |
| 10c | Tip: point | A tip that runs to a point | Chord zero at eta = 1 only | DSL 223 (E23) | **held** | The language has it. **The product refuses to certify it** (E37) | Nothing |
| 10d | Tip: rounded corners in the outline | A rounded outline at the tip | One blend rule, `cfdw-corner/1`, with a radius for each corner; version 4.3 | DSL 222 (E24) | **held** | Held for this one form only. Another corner shape must be drawn with the edge curves (rows 5b and 9) | Nothing |
| 10e | Tip: a cap of free form, a sloping end | A tip that closes smoothly in both views | Tip modes are `open`, `point` and `rounded` only | DSL 139 (E25), parser (E26) | **not held** | There is no free cap. A closing tip can be drawn with a very small last chord, which must stay above zero (E23) | Whether a smooth closed tip comes within 0.010 mm at the caps |
| 11a | Thickness that changes along the span by its own law | Thick root, thin tip | A curve of its own | DSL 211 (E27), DSL 258 (E28) | **held** | Thickness is one of the five curves, free of the section and of the camber, up to row 5b | Nothing |
| 11b | Camber that changes along the span by its own law | More camber at mid span | No camber curve; camber comes from the sections | DSL 256-258 (E28); the five curves (E29) | **approached with more stations** (Inferred) | Camber is exact at each station and linear between two | Same series as row 8 |
| 12 | Parts that are not the wing: mast pad, fuselage, bolt holes, a second wing (added by the author) | A front wing is often drawn with its mount | One mirrored lifting surface | DSL 36 (E30), DSL 45 (E3) | **not held** | A hole or a second body has no construct. A smooth swelling of the root is section shape and thickness (rows 8, 11a) | How much of the root must be left out of `d`; needs real files |
| 13 | Blunt trailing edge (added by the author) | Built foils have a finite edge | `closure open` lets the two ends differ | DSL 207 (E31) | **held** | The base is a straight cut, square to the chord, because both sides end at x = 1 (E32). A cut at another angle is not held | Nothing |
| 14 | A side that folds back over the chord: hooks, undercuts, vertical steps (added by the author) | Rare on wings; seen in scans | Each side has one height at each x | DSL 204-205 (E32) | **not held** | The abscissa must strictly increase between the ends | Nothing |

## Extensions that would hold it

The human's direction of 2026-12-29 asks for this: extend FoilDSL "within reason" rather than "failing on simple cases and
claiming it doesnt map". **This section is information for the Owner's ruling. Nothing here is decided, and nothing in the
language was changed.** The rows stand with the simple cases first.

- **Simple case?** means: would a refusal today look to a user like a failure on a simple case? It is `Inferred`, because
  no user and no real file was consulted.
- **Size.** *Small*: one construct, an exact evaluator, no change of the stored format. *Large*: a second representation or
  a change of the continuity guarantees. *Medium*: between the two. Every size is `Inferred` from the code that was read.
- **"Stops at"** is `Verified` by its evidence. Every "smallest extension" and "touches" is `Inferred`.
- **Measure first** means that points or stations may already hold the shape within 0.010 mm. Then no extension is needed.

| Row | Simple case? | Stops at | Smallest extension that holds it | Touches | Size |
|---|---|---|---|---|---|
| 2a banked planes, 8 smooth loft, 11b camber law | **Yes.** An arched wing with a few sections is ordinary | Not the language: the certificate stops after six sections (E33, E34) | **None in FoilDSL. Measure first.** The product limit is the one to lift. The bound adds up every curve (E48), but one query reads two sections at most (E49). Counting only the two largest would make the bound independent of the number of stations | The assessment and its tests. No grammar, evaluator, loft, mesher, export or project | Small, and a change of a proof: it needs the geometry veto |
| 10e closing tip | **Yes.** Rounded tips are ordinary | Thickness and arch may not repeat their last abscissa (E8); only the two edges may (E7) | Allow the vertical tip tangent, which the edges have since 4.2, on `thickness` and `dihedral` too. Then height and thickness can end as roundly as the outline does. The end stays a very small flat face. A sloping end face and any other cap are still not held | Grammar rule and parser (one condition), the tangent check, tip edits. The evaluator inverts edges and the other curves with one routine (E50). Loft, mesher and export read through `Placement`, and need a check at a steep end | Small. Measure first |
| 12 mount, fuselage, holes | **Yes.** Many files are drawn with the mount | One lifting surface in a document (E30) | **None in FoilDSL.** Leaving the mount out of the comparison is a matter of the import. The spec has *interpolated, not measured* for areas a scanner could not see (E51), but such an area makes the result a draft (E52). Holding the parts themselves is a language for assemblies | The import. For real parts: everything | None, or large |
| 3 twist axis | **Yes, if it failed.** Quarter-chord twist is ordinary | The pivot is fixed (E10) | One optional number: the pivot as a fraction of the chord, 0 when absent | Grammar and parser, the placement formula (one definition, two call sites: E53), the geometry identity (written only when not 0, as `corners` is: E54), the twist display and edits. Loft, mesher and export follow `Placement` | Small. Measure first: 16 points may hold it. A mesh or a scan does not state an axis at all |
| 9 rational curves | **Yes, if it failed.** An elliptic outline is ordinary | Weights are one (E19) | An optional weight for each point | Grammar and parser, every evaluator, the certificate (polynomial spans today), and the export, whose curves and surfaces are non-rational (E55) | Medium. Measure first. It would hold circles and ellipses in an outline or a section. It would **not** hold a rational CAD patch, because the blend stays linear |
| 2b upright part | **Partly.** A winglet is easy to name, and rarer on foils (Flagged) | Y is a function of eta alone (E6) | The vertical tip tangent of row 10e holds an arch that *becomes* upright at its very end. A real winglet needs a span coordinate along the arch, with Y a curve of its own | The tangent: as row 10e. The arch coordinate: grammar, evaluator, areas and spans, certificate, mesher (it asks for sections by y: E56), exports, analysis | Small for the end only. Large for a winglet |
| 5b outline detail | **No** for ordinary outlines; yes for a bumped leading edge | 16 points (E13, E14) | Raise the cap | One number in the parser, one in the point model, one in the point edits, and the spec. More points also help rows 3 and 9 | Small. Measure first |
| 6b section detail | **No** for ordinary sections; scans may need it | 32 points (E13, E14) | Raise the cap | The parser, and the certificate: its span limit follows the cap, and more spans leave room for fewer different sections (E34) | Medium |
| 10c pointed tip (held; not certified) | **Yes**, for a file that ends in a point | Not the language (E37) | **None in FoilDSL.** A last chord at the minimum replaces the point; the human accepted finite tips (E57) | The import | None |
| 1b two halves | **No.** A small difference is a draft with a number; a wing made uneven on purpose is rare | One mirrored half (E2, E4) | A second set of curves and stations for port | Everything that mirrors: evaluator, analysis, mesher, exports, edits | Large |
| 14 folded side | **No** | One height at each x (E32) | A side as a free curve in the plane | The blend itself, which compares equal x | Large |

**What an older build does.** A FoilDSL extension lives in the source text, and a project stores that text. So it adds no
key to the project, and the rule that refuses unknown keys (E58) is not met. But an older build parses *every* stored source
when it opens a project (E59), and it refuses a version that it does not know (E42). So one accepted revision in a new
version makes the whole project unreadable for an older build. It is refused, not misread. Read in the code, not run. Two
habits of today limit the effect: a new foil takes the higher version only when it uses the feature (E60), and the feature enters the
geometry identity only when it is used (E54).

**The three smallest extensions with the most reach** (Inferred), after the certificate limit of the first row, which is no
language change and comes before all of them:

1. The vertical tip tangent for `thickness` and `dihedral`: row 10e, and the end of 2b.
2. A higher cap for channel points: row 5b, and help for rows 3 and 9.
3. The twist axis: row 3 exactly. The second may make it needless.

**Not proposed:** a second blend mode for row 8 and a camber curve for row 11b. More stations are expected to hold both. If a
measurement shows that they do not, a smooth blend is large (it changes the continuity between stations) and a camber curve
is medium (a sixth curve beside five that 28 source files name).

## Answers to the traps

**Trap 1: one knot vector.** FI 136 is a rule of the fit, not a limit of the language.

- Upper and lower use their own knot vectors (E15), and the blend compares equal x, not equal spline parameters (E16).
- The parser checks each curve alone. It never compares the knots of two curves (E14).
- The product adds two rules of its own. (a) If stations use different spacings, it evaluates derived copies on one
  shared spacing, under the evaluator name `cfdw-cv/3` (E38). (b) If upper and lower of *one* profile differ in knots
  or abscissae, the parser takes the foil and the assessment answers *Unsupported* (E39).
- So one shared knot vector is a good choice for the fit: it avoids the copies. For XS r4b: FI 136 should move from the
  limits of the language to the rules of the fit.

**Trap 2: version 4.3.** The spec contradicts itself. Its grammar has 4.3 (E40) and its rule 8 describes 4.3 corners
(E24), but rule 3 gives the point range for 4.1 and 4.2 only (E13) and says that any other version is refused (E41).
The parser takes 4.3 (E42) and gives it 4 to 16 points (E14). **Every verdict here uses the parser.** The contract
names this gap as FR-248; it is not fixed here.

**Trap 3: trends.** "Approached with more stations" stands in rows 2a, 8 and 11b. Each is Inferred. An example of the
model, with numbers chosen by the author: the error is at most `h² / 8 · chord · |C''|`, where `h` is the spacing in eta
and `C''` the second derivative of the camber law. For a chord of 150 mm and a camber that changes by `0.02 · eta²`, six
equally spaced stations give 0.030 mm and ten give 0.009 mm. The first is above the limit of 0.010 mm.

**Trap 4: is there a cap on stations?** Yes, in the spec and in the parser: 4,096 assignments and 4,096 profiles
(E43, E44). The source limit of 1 MiB (E45) binds first when sections are full: Inferred, about 200 profiles of 32
points a side at 17 digits. **The certificate of the product binds long before both**, as the next section says.

## Limits of the product

These are not limits of the language. They change no verdict above. An import meets them first.

| Limit | Evidence |
|---|---|
| At most six different sections are certified, and the seventh is refused as *not assessed*. Six fit up to 10 points a side, five up to 25, four up to 32 | E33, E34 |
| Analysis and export refuse a foil without the certificate | E35, E36 |
| A pointed tip is *Unsupported* | E37 |
| Upper and lower of one profile must share knots and abscissae, or the foil is *Unsupported* | E39 |

What it means for rows 2a, 8 and 11b: the language allows the approach, and the product certifies only its first steps.
A fit "at the caps" of 32 points a side can be certified with four different sections. `Placement` itself evaluates
more, because it asks only for a parsed foil (E46), so a measurement can go further than an accepted foil can.

## Notes for the Owner on the section wishes of 2026-12-29

These are observations. They are not rows, and they propose no change of the language.

- **Thicken or thin about an unchanged camber line.** For the whole wing or a stretch of the span the language does this
  already: the thickness curve scales the section about its camber, and the camber term is not scaled (E28).
- **A freely edited camber line with the thickness kept.** The language can hold it. A profile is stored as upper and
  lower, not as camber and thickness, so the edit writes both sides as `camber ± thickness / 2`. It is exact when the
  new camber line is a spline on the same knots and abscissae as the section, with at most 32 points (Inferred, from
  E13 and E28). Another camber line needs a fit with a measured distance.
- **Two limits of that edit.** Both sides start at (0,0), and a closed trailing edge ends at zero (E31, E32). So the
  camber line is zero at the nose and, for a closed edge, at the tail; a raised tail is chord line and twist.
- **What "thickness kept" means.** The language measures thickness vertically, at equal x (E28). Some section families
  set it square to the camber line. The two differ on a cambered section.
- **Camber lines of all stations in one view.** Camber is derived from the profile (E47). The view needs no new data.

## Checks of stage 1

| Check | Observed |
|---|---|
| Every line of FI 130-137 and each of the five features of D1 has a row | FI 130: 1a, 1b · 131: 2a, 2b · 132: 3 · 133: 4 · 134: 5a, 5b · 135: 6a, 6b · 136: 7 · 137: 8, 11a, 11b. D1: banked planes 2a, 2b · blend 8 · rational 9 · tip caps 10a-10e · detail beyond the caps 5b, 6b |
| Each verdict cites a line that decides it | `check_register.py` (`py -3.15 docs/proof/foildsl-expressiveness/check_register.py .`) compared the quoted words of all 60 register rows with the cited lines. The reader still judges whether the words decide the verdict |
| No "held" rests on a tolerance | No row "held" names a distance; every "held" means exactly |

## Evidence register

All lines were opened at `8eea29b6`. All rows are `Verified`: the quoted words stand on the cited line or lines.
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
| E14 | The parser checks each curve alone, with 32, 16 or 10 points at most | `src/CfdWorkbench.Core/FoilSource.cs:1872-1910` | `raw.Profile ? ProfilePointLimit : AtLeast41 ? 16 : 10` |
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
| E34 | The project measured four different stations at 32 points, five at 25, six at 10; seven never (that report labels seven Inferred) | `docs/proof/blend-certificate-heap/verdict.md:207` | `Seven or more: never` |
| E35 | Analysis refuses a foil without the certificate | `src/CfdWorkbench.Analysis/AnalysisService.cs:121-122` | `the accepted geometry is not certified` |
| E36 | Export is blocked without the certificate | `src/CfdWorkbench.Analysis/Export/ExportSession.cs:122` | `Source.Geometry == GeometryStatus.Certified ? null` |
| E37 | A pointed tip is not certified | `src/CfdWorkbench.Core/Geometry.cs:341-343` | `Only an open or rounded tip and no assertions are currently certified.` |
| E38 | Stations with different spacings are evaluated on derived copies | `src/CfdWorkbench.Core/Compatible.cs:8-9` | `sections do not all share one spacing` |
| E39 | Upper and lower of one profile must share knots and abscissae to be certified | `src/CfdWorkbench.Core/Geometry.cs:356-358` | `Independent profile x mappings are not assessed.` |
| E40 | The grammar names version 4.3 | `docs/specs/foildsl.md:132` | `'"4.3"'` |
| E41 | Rule 3 refuses a version other than 4.0, 4.1 or 4.2 | `docs/specs/foildsl.md:195` | `A version other than 4.0, 4.1, or 4.2 is` |
| E42 | The parser takes 4.3 | `src/CfdWorkbench.Core/FoilSource.cs:1736` | `"4.0" or "4.1" or "4.2" or "4.3"` |
| E43 | The spec caps profiles and assignments at 4,096 | `docs/specs/foildsl.md:327` | `4096 profiles, 4096 assignments` |
| E44 | The parser does the same | `src/CfdWorkbench.Core/FoilSource.cs:1946` | `assignments.Count <= 4096` |
| E45 | A source is at most 1 MiB | `src/CfdWorkbench.Core/FoilSource.cs:185` | `source.Length > 1_048_576` |
| E46 | `Placement` asks for a parsed foil, not for a certificate | `src/CfdWorkbench.Core/Placement.cs:956-962` | `if (!parsed.IsParsed` |
| E47 | Camber is the half-sum of upper and lower | `docs/specs/foildsl.md:210` | `Camber is the half-sum` |
| E48 | The operation bound adds a share for each curve, every profile included | `src/CfdWorkbench.Core/Geometry.cs:737-781` | `foreach (var pair in spans)` |
| E49 | One query reads the two sections beside it | `src/CfdWorkbench.Core/Geometry.cs:195-198` | `var b = ProfileComponents(certificate, right, x, watch);` |
| E50 | One routine reads every channel | `src/CfdWorkbench.Core/Placement.cs:543-548` | `ChannelEvaluator.At(definition.Curves["thickness"], eta)` |
| E51 | An area that the scanner could not see stays out of the maximum | `docs/specs/foil-import-and-rider-verbatims.md:148` | `interpolated, not measured` |
| E52 | A conversion has no interpolated area | `docs/specs/foil-import-and-rider-verbatims.md:161` | `no interpolated area` |
| E53 | The placement formula has one definition | `src/CfdWorkbench.Core/Placement.cs:111-118` | `abscissa * angle.Cos + z * angle.Sin` |
| E54 | A feature that is not used adds nothing to the identity | `src/CfdWorkbench.Core/FoilSource.cs:2012-2014` | `Sharp corners add nothing` |
| E55 | Export surfaces are non-rational | `src/CfdWorkbench.Core/CadExportExtractor.cs:42` | `non-rational 3D B-spline surface` |
| E56 | The mesher asks for sections by y | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs:440` | `v / halfSpan` |
| E57 | The human accepted tips of finite chord | `docs/notes/rulings.md:957` | `its ok for us to limit tips to be finite chord` |
| E58 | The project reader refuses unknown keys | `src/CfdWorkbench.Core/AuthoringSession.cs:4951` | `DOC-UNSUPPORTED-FIELD` |
| E59 | Opening a project parses every stored source | `src/CfdWorkbench.Core/AuthoringSession.cs:5160` | `SessionSource.Parse(bytes)` |
| E60 | The seeder writes the lowest version that has the features used | `src/CfdWorkbench.Core/RecipeSeeder.cs:453` | `!corners.IsSharp ? "4.3" : roundedTip ? "4.2" : "4.1"` |

## Not verified

- What real foils do, in every row. Foil files or scans that the human owns would settle it.
- Every trend, and every count marked Inferred. No distance was measured.
- Every extension: its size, its reach and what it touches. None was built or tried.
- That the product behaves as the cited code reads. Nothing was run at this base.
