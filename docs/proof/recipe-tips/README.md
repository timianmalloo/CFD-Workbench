---
id: proof-recipe-tips
title: "The eight recipes turn into their tips: what moved, and what it does to the numbers"
type: proof-pack
status: active
owner: "@m6-tips"
phase: "Wave 9, step M6"
tags: [recipes, wing-tip, outline, drag]
links:
  - { to: proof-recipe-tips-mend-rule, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  Each new recipe wing closes to a small tip with Round tip, as the human agreed on 2027-01-02. Area and span stay, all chords grow by 0.02 to 1.02 percent.
  Tables of drag, roll and tip load before and after for three disciplines, and the meshes of the outlines.
---

# The eight recipes turn into their tips

**Result.** A new wing of each recipe is drawn as on the sheet that the human agreed to on 2027-01-02. One function does it, `TipTurn`, for the recipe cards, the council, the command line and the
outlines of the catalogue. A stored wing, project or council keeps its bytes.

![The eight outlines before and after](eight.svg)

## 1. What moved, on the wings of the human's brief

Before is `1bb8f6185`. Area and span are equal before and after to the printed digit. Lengths in mm.

| Recipe | Changed over the outer | Edges moved, at most | Flat end | All chords | Root chord |
|---|---|---|---|---|---|
| Tapered | 5 | 5.4 | 23.1 to 12.5 | +0.05 % | 135.7 to 135.8 |
| Bell | 5 | 6.1 | 21.1 to 9.2 | +0.06 % | 132.5 to 132.6 |
| Swept | 5 | 5.0 | 19.8 to 9.9 | +0.04 % | 118.1 to 118.2 |
| Straight | 5 | 3.3 | 20.7 to 14.3 | +0.02 % | 118.6 to 118.6 |
| Reflex | 4 | 3.5 | 21.0 to 14.5 | +0.02 % | 112.1 to 112.2 |
| Moustache | 41 | 6.5 | 23.9 to 11.2 | +0.43 % | 142.3 to 142.9 |
| Low sweep | 45 | 16.8 | 21.4 to 9.8 | +1.02 % | 107.7 to 108.8 |
| Elliptical | 42 | 9.2 | 22.0 to 5.3 | +0.64 % | 112.9 to 113.6 |

- **Area, span and the chords inboard cannot all stay** when the tip gets smaller. Area and span were asked for, so the chords grow by the share that the turn takes.
- **Elliptical stands 0.5 mm aft of the sheet at the tip** (0.53 mm at the most, and the line of the sheet is 0.68 mm wide). That is what its mesh needs, section 3.
- **The tip chord goes with the root chord.** The sheet shows tips that were drawn at a fifth of the root chord. Where a recipe draws a wider one (downwind, up to two thirds), the edges close no
  steeper than Elliptical on the sheet, so a flat end of up to a fifth of the root chord stays. The first try closed them as far as the others: then no wing of three downwind briefs had a place in the
  order of the cards, and one had a step that the lattice does not resolve.
- **The wide tips have a picture of their own:** [four downwind wings at one scale](wide-downwind.svg). The human said yes to them on
  2027-01-02 too. So the bounds stand: the chord closes by at most 5.3 times, no edge runs in by more than 1.06 for each metre of span, and a flat end of about 2 cm stays.
- **What a person states stays theirs:** a least or an "about" tip chord is held, and one corner that is named alone is rounded alone. A stated least radius that the
  turned tip cannot reach is named as given way, with the radius that is built: a wing that is asked for 9 mm gets 5.3 to 7.5 mm and says so.
- **The ellipse has its own turn** (`ShearedEllipse.CornersOf`): 90 % of the largest corners, with 28 % of the tip chord for the trailing one. The sheet was drawn with Round tip, so the recipes use that.

## 2. Drag, roll and load at the tip

**Computed with the lift method of the cards, not validated.** The human's brief (98 kg, 22 degrees C), both builds, the same three speeds. These speeds are ours, chosen so that most wings have a drag.

Drag in N at Ncrit 2, at the exact load (`measure trim`):

| Discipline | Recipe | 11 kn | 12 kn | 14 kn |
|---|---|---|---|---|
| surf | Swept | 36.78 to 36.78 (+0.00 %) | 33.30 to 33.30 (+0.00 %) | 31.90 to 31.90 (+0.01 %) |
| surf | Moustache | 39.07 to 39.08 (+0.04 %) | 36.22 to 36.24 (+0.06 %) | no drag data |
| surf | Tapered | 37.60 to 37.60 (-0.01 %) | 33.61 to 33.60 (-0.01 %) | 31.24 to 31.24 (-0.01 %) |
| surf | Elliptical | 39.60 to 39.55 (-0.14 %) | 36.37 to 36.32 (-0.14 %) | 30.75 to 30.68 (-0.22 %) |
| freeride | Low sweep | 37.47 to 37.39 (-0.21 %) | 33.10 to 33.06 (-0.13 %) | 30.70 to 30.71 (+0.03 %) |
| freeride | Tapered | 38.50 to 38.50 (-0.00 %) | 35.35 to 35.35 (-0.01 %) | 32.29 to 32.29 (+0.00 %) |
| freeride | Bell | 40.23 to 40.22 (-0.02 %) | 36.39 to 36.39 (-0.01 %) | 31.16 to 31.16 (-0.03 %) |
| freeride | Elliptical | 38.44 to 38.43 (-0.03 %) | 35.81 to 35.82 (+0.04 %) | 31.52 to 31.50 (-0.06 %) |
| downwind | Elliptical | 37.45 to 37.42 (-0.09 %) | 33.11 to 33.11 (-0.02 %) | 30.67 to 30.69 (+0.06 %) |
| downwind | Reflex | 36.51 to 36.51 (-0.00 %) | 33.01 to 33.01 (+0.00 %) | 31.65 to 31.65 (+0.00 %) |
| downwind | Bell | 39.18 to 39.18 (+0.00 %) | 34.92 to 34.92 (-0.01 %) | no drag data |
| downwind | Elliptical | 37.86 to 37.83 (-0.08 %) | 35.21 to 35.19 (-0.07 %) | 30.34 to 30.32 (-0.07 %) |

Roll is the damping coefficient and the coefficient for sideslip. The load is at 12 kn: the share of the lift on the outer tenth, and the highest local lift coefficient outside 70 %.

| Discipline | Recipe | Roll damping | Roll by sideslip | Lift on the outer tenth, % | Highest local lift |
|---|---|---|---|---|---|
| surf | Swept | -0.7705 to -0.7696 (-0.1 %) | 0.115 to 0.115 | 3.31 to 3.30 | 0.600 to 0.599 |
| surf | Moustache | -0.6698 to -0.6600 (-1.5 %) | 0.095 to 0.092 | 3.31 to 3.19 | 0.705 to 0.703 |
| surf | Tapered | -0.6983 to -0.6974 (-0.1 %) | -0.004 to -0.004 | 3.24 to 3.23 | 0.645 to 0.645 |
| surf | Elliptical | -0.8492 to -0.8357 (-1.6 %) | 0.111 to 0.109 | 4.63 to 4.45 | 0.592 to 0.619 |
| freeride | Low sweep | -0.8719 to -0.8506 (-2.4 %) | 0.124 to 0.119 | 4.29 to 4.09 | 0.608 to 0.604 |
| freeride | Tapered | -0.6983 to -0.6974 (-0.1 %) | -0.065 to -0.065 | 3.14 to 3.14 | 0.630 to 0.630 |
| freeride | Bell | -0.6409 to -0.6395 (-0.2 %) | 0.058 to 0.058 | 3.57 to 3.56 | 0.843 to 0.842 |
| freeride | Elliptical | -0.8504 to -0.8366 (-1.6 %) | -0.006 to -0.007 | 4.12 to 3.95 | 0.582 to 0.579 |
| downwind | Elliptical | -0.8504 to -0.8366 (-1.6 %) | 0.115 to 0.112 | 4.18 to 4.01 | 0.610 to 0.608 |
| downwind | Reflex | -0.8231 to -0.8227 (-0.0 %) | 0.094 to 0.094 | 3.69 to 3.69 | 0.580 to 0.579 |
| downwind | Bell | -0.6474 to -0.6462 (-0.2 %) | 0.091 to 0.091 | 3.06 to 3.06 | 0.701 to 0.701 |
| downwind | Elliptical | -0.8504 to -0.8366 (-1.6 %) | 0.084 to 0.081 | 4.41 to 4.21 | 0.615 to 0.612 |

- **No drag changes by more than 0.22 %**, and ten of the twelve wings stay within 0.1 % at every speed. Straight is a race recipe and was not measured here.
- **The first table here had falls of 1.5 to 1.9 % at 11 kn. They were a fault of the estimate, not of the wings.** The search for the angle (`OperatingSearch.FindAlpha`) halves its range and stops
  where the lift is within 1 % of the load. For those three wings it stopped one step of 0.109 degrees lower after the turn: the lift of Elliptical for surf went from 1.0026 to 0.9910 of the load, and so
  its drag from 39.76 to 39.01 N. At the exact load it goes from 39.60 to 39.55 N.
- **Every drag of a card carries this error still:** up to 1.7 % over 261 drags of the six briefs, and over 1 % in 35 of them. At the exact load two first places of 29 change. The rule of 1 % was not changed here.
- **Roll damping falls** by 1.5 % (Moustache), 1.6 % (Elliptical) and 2.4 % (Low sweep), and by 0.2 % or less on the others. What a rider feels of it is not known.
- **The lowest steady speed is the same** to 0.1 kn on all twelve.

**Five of twelve wings leave the order of the cards.** They are still offered with their drag, and say "Not ranked". Three (Tapered and Bell for freeride, Bell for downwind) have two strips at the very
tip that are swept past the limit of the method, 0.17 to 0.18 % of the area. Two (Elliptical for freeride and downwind) have a tip under Reynolds 50,000 at the lowest stated speed of 10 kn, 0.02 % of
the area, so they have no drag there. None of the five had a rank before, and the first place of each discipline is the same recipe.

The same count for six briefs and five disciplines (`measure order`). In each of them the cards still have a first wing, where there was one before.

| Brief | Wings in the order, before and after | Those that left it |
|---|---|---|
| human | 11 to 6 of 11 | freeride: Tapered swept tip; Bell swept tip; downwind: Elliptical slow tip; Bell swept tip; pump: Tapered swept tip |
| 10 to 20 kn, 800 cm2, 22 C | 15 to 14 of 15 | downwind: Bell swept tip |
| 12 to 18 kn, 800 cm2, 15 C | 15 to 14 of 15 | downwind: Bell swept tip |
| 12 to 18 kn, 800 cm2, 5 C | 15 to 10 of 15 | surf: Swept slow tip; freeride: Bell slow tip; downwind: Bell swept tip; race: Bell slow tip; pump: Bell slow tip |
| 14 to 22 kn, 600 cm2, 15 C | 15 to 14 of 15 | downwind: Bell swept tip |
| 8 to 14 kn, 1400 cm2, 15 C | 15 to 11 of 15 | freeride: Bell slow tip; downwind: Bell swept tip; race: Bell slow tip; pump: Bell slow tip |

A wing whose very tip is swept past the limit is promoted only on purpose: the card asks once more, as it does for the sheared ellipse. That rule was not changed here.

The shares of the strips that the method does not judge, and the order with and without them, come from `measure strips` and `order.py`.

## 3. Elliptical, and the meshes of the eight

Made with the proof mesher and both mends, at 1.40 um and 3 degrees. No solve, no `checkMesh`. The limit is 65 degrees and nobody changed it.

| Elliptical on the wing of the sheet | Moved from the sheet | Largest angle |
|---|---|---|
| As agreed | 0 | 65.1, 2 faces over |
| Last but one point 5 % back toward the drawing | 0.44 | 65.0, holds |
| The same 5 % outward | 0.44 | 65.8, 23 faces |
| Tip 0.5 mm forward | 0.53 | 65.7, 17 faces |
| Tip 0.4 mm aft | 0.43 | 64.6, holds |
| **Tip 0.5 mm aft** | **0.53** | **64.4, holds** |
| Tip 0.6 mm aft | 0.64 | 64.4, holds |
| Tip 0.5 mm aft, 3 % back | 0.66 | 64.4, holds |
| Tip 0.6 mm aft, 3 % back | 0.74 | 64.3, holds |

| New wings of the human's brief | Holds? | Largest angle |
|---|---|---|
| Swept (surf) | yes | 64.2 |
| Moustache (surf) | yes | 57.9 |
| Tapered (surf) | yes | 56.5 |
| Elliptical (surf, freeride, downwind) | yes | 64.8, 62.2, 62.7 |
| Bell (freeride) | yes | 63.6 |
| Reflex (downwind) | yes | 64.9 |
| Straight (race) | yes | 53.1 |
| Low sweep (freeride) | **no, by one face** | 65.0 |
| Bell (downwind, 800 cm2) | **no** | 66.8, 142 faces, and 114 faces with a bad split |

Low sweep holds at 64.6 on the wing of the sheet and misses here with chords that are 1 % longer. The outline was agreed, so it was not moved. A wing whose mesh fails is refused with the reason.

## 4. Found on the way

- The catalogue does not hold its stated area: Moustache gives 562 cm2 where it says 690, Bell 579 for 730. The turn leaves the area as it was built. It becomes a row of its own.
- A stated "tip chord under 20 %" is planned as 19.9 %, and the last digit then counts as over it, so the search for a size lets the root chord go. With a tip a little smaller the same brief
  gives 750 cm2 in place of 800 for Tapered. The size is therefore still chosen on the drawn outline, and this fault stays as it was.

## Run it again

```bash
dotnet build docs/proof/recipe-tips/measure/RecipeTips.csproj -c Release
E=docs/proof/recipe-tips/measure/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe
H=tests/fixtures/wing-brief/human-prompt-2026-12-30.txt
$E wings $H <folder>; $E numbers $H <out.tsv>        # on both builds
$E trim $H <out.tsv> <wing.foil ...>                     # the same drags at the exact load
$E strips $H <strips.tsv> stop; py -3.15 docs/proof/recipe-tips/order.py <strips.tsv>
$E points <wings before> <wings after> <points.tsv>; py -3.15 docs/proof/recipe-tips/pictures.py <points.tsv> docs/proof/recipe-tips/eight.svg
```
