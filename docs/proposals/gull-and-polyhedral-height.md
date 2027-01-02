---
id: proposal-gull-and-polyhedral-height
title: "Gull and polyhedral wings: height by position along the span"
type: doc
status: proposed
owner: "@timianmalloo"
tags: [proposal, foildsl, council, dihedral, gull, polyhedral, intent]
links:
  - { to: proposal-council-designer-intent, rel: relates-to }
  - { to: forensic-review-rev5, rel: relates-to }
review-by: "2027-02-01"
summary: >-
  FoilDSL can already hold a gull or polyhedral wing with several highs and lows at stated positions. What is missing is
  the check: stated heights cannot be required yet, and no brief reader uses them. Gives the representation, a wording for
  council prompts, and a three-step proposal.
review-suggested: []
---

# Gull and polyhedral wings: height by position along the span

1 January 2027. Measured on main `2d4550d20`. **Proposed, nothing is built.**

> **Built on 2 January 2027 (FR-369):** step 2, and the check of step 1 in words. Heights in a prompt are read in the forms below and in plain
> sentences, every recipe draws exactly that curve, and each wing says "asked +2.0 % at 50 %, got +1.4 % at 46 %", whatever made it.
> `/edit height 50% +2%, 75% -1%, tip 0` sets them on the open wing. Your locks stay. Straight panels leave the root at an angle, so they need the word
> `free the root` where your wing has the lock `root_mirror dihedral`. A number that is not understood is named, and it is asked for where the built-in gull
> would stand in its place. **Still open:** the locks and constraints inside a FoilDSL file (rest of
> step 1), and step 3. The tables below describe the day before.
>
> What the lock work found: a `value` lock names no point, so the editor would show every point of its curve as locked
> (`PointModel.cs`, `FoilSource.cs`); a change of the span scales the heights and not the lock; and `max_rise` needs a proof at the limit itself
> (FoilDSL specification, section 6). It is a row of its own and no small addition to the certificate.

## The short answer

| Your question | Answer |
|---|---|
| Does the FoilDSL grammar support it? | **Yes, for the shape.** Your example passed the app's own geometry check and its performance estimate, both as a smooth curve and as straight panels with corners. |
| Several highs and lows? | **Yes.** Up to 7 named positions per side for a smooth wing, tip included. Up to 5 straight panels for a polyhedral one. |
| Can I *require* +2 % at 50 %? | **No, not yet.** The grammar has words for it, but the app refuses a file that uses them. |
| Does the council understand it? | **It can.** Each model sees your full words and answers with a complete FoilDSL file. Workbench does not check the answer against your heights. |
| Is a grammar change needed? | **Not for the shape.** A small one is proposed for the requirement "this is the crest". |

[[figure]]

## The representation

Height is the `dihedral` curve. Despite its name it holds **heights, not angles**: how far the leading edge stands above (+) or below (−) the root, in the file's length unit. Position runs from 0 at the root to 1 at the tip of **one side**. The other side is a mirror image.

Your example on a wing of 900 mm span (half span 450 mm, so 1 % is 4.5 mm):

| Position | Height, % of half span | Height |
|---|---|---|
| Root | 0 | 0 mm |
| 50 % | +2 | +9 mm (crest) |
| 75 % | −1 | −4.5 mm (trough) |
| Tip | 0 | 0 mm |

**Smooth gull.** Level at the root, crest and trough exactly at the stated positions:

```text
dihedral cv { degree 3
  knots  [0, 0, 0, 0, 0.5, 0.5, 0.75, 0.75, 1, 1, 1, 1]
  points [(0, 0), (0.166666667, 0), (0.333333333, 9), (0.583333333, 9),
          (0.666666667, -4.5), (0.833333333, -4.5), (0.916666667, -2.25), (1, 0)]
  ids    ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7"] }
```

**Polyhedral.** Straight panels with a corner at 50 % and at 75 %:

```text
dihedral cv { degree 3
  knots  [0, 0, 0, 0, 0.5, 0.5, 0.5, 0.75, 0.75, 0.75, 1, 1, 1, 1]
  points [(0, 0), (0.166666667, 3), (0.333333333, 6), (0.5, 9), (0.583333333, 4.5),
          (0.666666667, 0), (0.75, -4.5), (0.833333333, -3), (0.916666667, -1.5), (1, 0)]
  ids    ["cv-0", "cv-1", "cv-2", "cv-3", "cv-4", "cv-5", "cv-6", "cv-7", "cv-8", "cv-9"] }
```

Three rules that are easy to get wrong:

1. **A control point is not a point on the wing.** Putting one point at (0.5, 9) does not give a crest of 9 mm there. The smooth form works because the two points on either side of each position have the same height.
2. **A knot written twice** keeps the curve smooth in direction. **Written three times** it makes a corner.
3. **A polyhedral wing that rises from the root needs its root lock off.** By default every curve must start level. Write a `locks` block that leaves `root_mirror dihedral` out.

Measured on these two curves: crest +2.000 % at 50.0 %, trough −1.000 % at 75.0 %, tip 0. The smooth one is steepest between crest and trough, at about 10°. The straight panel there is at about 7°.

## What does not work today

| Gap | Evidence |
|---|---|
| A stated height cannot be required. `value dihedral at 50% 9` is valid grammar, but the file is refused: "Other lock types are not assessed." | Run on this build; `Geometry.cs:354` |
| `max_rise`, `max_drop` and `tip_rise` are valid grammar, but any file with a `constrain` block is refused, whether the statement is true or false: "no assertions are currently certified." | Run on this build; `Geometry.cs:351` |
| `max_rise` says how high, never **where**. There is one highest and one lowest, so a second crest cannot be named. | `docs/specs/foildsl.md` §4 and §6 |
| The brief reader finds your numbers and lists all of them as not used. That is honest, but nothing is compared with the wing that comes back. | `WingRequestReader.Read`, four wordings tried |
| In the app's own recipes, "Gull" means a flat middle with **drooping tips**. It has no crest. | `MultiSectionRecipeSeeder.cs:349` |
| The unfinished ellipse branch adds a real gull, but with **fixed** numbers: crest 5 % at about 30 %, tip −8 %. As written, the word "gull" gives those numbers, whatever you state. | `8w/cn-r4c-ellipse`, `WingArch.cs` |

**Not tested:** the 3D mesher and OpenFOAM on either shape. Corners in the front view are the likelier problem. Treat 3D on a polyhedral wing as unknown until it is tried.

## How to write it in a council prompt

Use this. It is the recommended form from today on:

```text
Height along the span, seen from the front. Height of the leading edge above the root, in % of the half span.
Position in % of the half span, 0 = root, 100 = tip. Both sides are the same.
- root: 0, level
- 50 %: +2, the crest
- 75 %: -1, the trough
- tip: 0
Curve: smooth, with the crest and the trough exactly at those positions and no other bumps.
These heights are requirements: within 0.2 % in height and 2 % in position.
State the heights that your wing really has at 0, 25, 50, 75 and 100 %.
```

For a polyhedral wing replace the curve line with: `Curve: straight panels, with corners at 50 % and 75 %.`

Why this wording:

- **Say "of the half span", both times.** "50 % span" can mean the middle of one side or the whole wing's centre. "2 %" can be of the span, the half span or the chord.
- **Write + and − signs.** "Positive" and "up" get lost in longer sentences.
- **Name crest and trough.** Otherwise a model may pass through +2 % on its way to something higher.
- **Say smooth or straight panels.** The heights alone do not decide it.
- **Do not rely on the word "gull".** It means different shapes to different readers, this app included. Use it as a title and let the table decide.
- **Ask for the heights back.** Until Workbench checks them, that is how you spot a miss.

The short form `gull: 0 root, +2 % at 50 %, -1 % at 75 %, 0 tip (of half span), smooth` holds the same facts and is fine for a quick request.

These wordings have not been run against live models. That costs money and is a good first use of the next live council run.

## Proposal

The height curve stays the only place where the shape is stored. A second list of heights in the file could disagree with it. The steps below only add **requirements** and **ways to write** the curve.

| Step | What you get | Grammar change |
|---|---|---|
| **1. Make stated heights count** | `value … at` locks, `max_rise`, `max_drop` and `tip_rise` are checked, with the measured number in the answer. A wrong one is refused with both numbers. | None |
| **2. Ask for it in words** | The reader understands a height list. The app shows "asked +2.0 % at 50 %, got +1.4 % at 46 %" for every council wing. The recipe and a command such as `/edit height 50% +2%, 75% -1%, tip 0` build exactly that curve. Your numbers always win over the built-in gull. | None |
| **3. Name a crest** | A new lock, `level dihedral at 50%`: the curve is level there. With a `value` lock at the same place it says "this is the crest". It works for any number of crests. | FoilDSL 4.4, one lock word |

**Recommendation:** do step 1 with step 2, and join the ellipse branch first because step 2 edits the same files. Step 3 can wait until a council returns a wing that touches the height without peaking there.

**Done when:** your example, typed as the block above, gives a wing whose measured crest and trough are inside the stated limits; the same brief with a planted wrong wing shows a miss; and both the smooth and the polyhedral form either mesh in 3D or are refused with a clear reason.

## Decisions for you

1. Are heights in **% of half span** right as the default, or do you think in millimetres? Both can be accepted; one has to be shown first.
2. Should the height be that of the **leading edge** (as stored today) or of the **quarter chord**? They differ where the wing is twisted.
3. Is the built-in gull (5 % crest, −8 % tip) still what you want when you give **no** numbers?
