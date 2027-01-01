---
id: proof-wing-family
title: "Which wings mesh today: the wing family and its first table"
type: proof-pack
status: active
owner: "@ms-r5"
phase: Eight waves rev3, MS r5
tags: [openfoam, 3d-wing, structured-mesh, mesh-gate, fr-083, fr-200]
links:
  - { to: design-adaptive-structured-wing-spacing, rel: relates-to }
  - { to: proof-structured-determinant, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  Meshes only, no solve. Of 88 drawable wings, 70 pass the mesh gate at a first cell of 1.40 um and 57 of them keep the drawn shape within
  0.3 mm; at 1.15 um it is 54 and 44. A plain, open tip on a wing of ordinary thickness meshes as drawn. Every wing whose outline turns
  into the tip is squared off, by 0.7 to 8.7 mm, and no recipe outline is among the 57. Twelve more wings are held back.
---

# Which wings mesh today: the wing family and its first table

**The first thing to know: a slope of 0.55 in the outline near the tip is a cliff.** Two wings whose outlines differ by 0.01 in slope are meshed 0.02 mm
and 5.3 mm off the drawing, at the leading and at the trailing edge alike, and the gate passes both. No wing of the table under that slope is off in plan by over 0.02 mm, and none
over it is within 0.3 mm. The other threshold, a tip chord of 48 mm, moves no outline.

**Result.** The number that counts is how many wings pass the gate and stay within 0.3 mm of the drawing: **57 of 88 at a first cell of
1.40 um, and 44 of 88 at 1.15 um.** None of the eight recipe outlines and neither sheared ellipse is among them. Measured in memory on
2026-12-31 at mesh revision 5, on an ARM64 machine. No solve was made, so nothing here says what a wing's lift or drag is.

| Group | Wings | Pass the gate at 1.40 um | Pass within 0.3 mm | Pass the gate at 1.15 um | Pass within 0.3 mm |
|---|---|---|---|---|---|
| recipe | 8 | 3 | 0 | 0 | 0 |
| survey | 32 | 28 | 28 | 20 | 20 |
| hard | 4 | 4 | 2 | 4 | 2 |
| closing | 2 | 0 | 0 | 0 | 0 |
| base | 1 | 1 | 1 | 1 | 1 |
| span | 4 | 4 | 4 | 4 | 4 |
| taper | 4 | 3 | 3 | 3 | 3 |
| sweep | 4 | 4 | 4 | 4 | 4 |
| twist | 3 | 3 | 3 | 3 | 3 |
| thickness | 4 | 2 | 2 | 0 | 0 |
| crest | 3 | 3 | 3 | 3 | 3 |
| tip-radius | 4 | 3 | 0 | 3 | 0 |
| cap | 3 | 3 | 0 | 3 | 0 |
| winglet | 4 | 2 | 2 | 2 | 2 |
| threshold-chord | 4 | 3 | 3 | 0 | 0 |
| threshold-slope | 4 | 4 | 2 | 4 | 2 |
| **all** | 88 | 70 | 57 | 54 | 44 |

## Which wings mesh, and which do not

**They mesh as drawn:** wings with a plain, open tip of 44 to 120 mm and a section 9 to 15 % thick, at 1.40 um (one threshold wing
and four survey wings are exceptions, below). Span from 600 to 1500 mm, sweep up to 160 mm, twist from +2 to -8 degrees and a crest of up to 8 % change
the worst angle by 0.1 degrees or less at 1.40 um: the worst cell sits past the tip, and it sees the tip's section only.

**They do not:**

| Kind of wing | What happens | Where |
|---|---|---|
| The outline turns into the tip: rounded corners, the recipe's outlines, a closing tip (18 wings) | Every one is squared off, by 0.7 to 8.7 mm in plan and up to 8.8 mm on the surface. Ten of the 18 pass the gate at 1.40 um all the same | At the tip. The mesher straightens any outline steeper than 0.55 near the tip |
| A rounded cap (3 wings) | The mesh leaves the cap out: 1.1, 4.3 and 8.6 mm at ratios 0.25, 1 and 2. The gate passes all three | The tip's face |
| Five of the eight recipe outlines, at 1.40 um | 70.7 to 71.2 degrees, limit 70. At 1.15 um all eight fail | The core beside the nose pole, 17 to 23 mm past the tip |
| The sheared ellipse, with and without the gull of 5 % | 71.7 degrees at 1.40 um and 74.2 at 1.15 um, the same for both, and 8.7 mm off in plan, 8.8 mm on the surface | The leading-edge corner of the tip, not the crest |
| Thin sections: 7 % | 73.4 degrees, and faces without ten layers | The trailing edge at the tip |
| Thick sections: 18 % (and 15 % at 1.15 um) | The size jump beside the trailing edge: weight 0.048, limit 0.050 | The trailing edge, up to 0.4 mm past the tip |
| A tip of 30 mm, and one of 47.9 mm at 9 % thickness | 9 to 12 faces that OpenFOAM cannot split; all angles pass | Not located |
| Winglets of 70 degrees, up and down | 78 degrees, aspect 1300, and over 3,600 faces that cannot be split | On the wing itself, in the bend's outer part |
| Survey wings w07, w13, w23, w27 at 1.40 um, and twelve at 1.15 um | As FR-083 has them | Nose pole; leading-edge corner; trailing edge |

**Passing is not the same as good.** Winglets of 45 degrees pass every limit, but their outer cells lean by 47 degrees and the corner cells by
63. The warnings stand at 35 and 30, and a run with 58 degrees once stalled. Such a wing needs a solve before anyone relies on it.
Several passes are also thin: section 9 % passes at 69.87 degrees and MoustacheSurf at 69.68.

## What the family does not hold yet (round 2)

Small and large wing areas by name; a bend together with a narrow tip; the product's first cell of 1.25 um; a trailing edge of real thickness (FoilDSL 4.4). A tip moved up or down is in the table as surface_mm. On the gull that is 8.812 mm against 8.781 mm for the plain closing tip, so the bend is 0.03 mm beside a nose already 8.8 mm off, and a smaller height error there does not move the number.

## The groups, and why each is there

| Group | What it holds |
|---|---|
| recipe | The eight outlines that the recipe drew from the human's brief at main `b80e9ae1`, frozen here so that a later recipe does not move the test |
| survey | The 32 random wings of FR-083, seed 82. Their counts, 28 and 20, equal the ones that its test asserts, so they are the same wings |
| hard | r37 and FOIL1, two wings that once broke the mesher; the example; the tapered wing |
| closing | The human's sheared ellipse, whose outline closes into the tip: plain, and with a gull of 5 % |
| base, span, taper, sweep, twist, thickness, crest, tip-radius, cap | One plain wing (span 900, root 120, tip 72 mm, 12 %), and one length changed at a time, so that a failure names its cause |
| winglet | The last 6 % of the half span bent by 45 and 70 degrees, down and up |
| threshold-chord, threshold-slope | Pairs on both sides of the two places where the mesher changes its method: a tip chord of 48 mm and a slope of 0.55 |
| held back | Twelve wings that mix every length, seed 5077. **Not looked at, not hidden:** their recipe stands in the code, the normal tests check that they are drawable, and anyone can open them. The runner refuses them by name so that nobody meshes them by accident. They judge a remedy only as long as no author has looked |

## How the numbers are taken

- **The verdict** is the product's own gate (`MeshGateEvaluator`) on measures taken in memory. Two of these wings were compared with
  OpenFOAM's `checkMesh` by MS r3: the angles agree within 0.01 degrees.
- **The distance from the drawing** is `surface_mm`: the meshed wall against the drawn surface, cap included, both ways. The plan distance and the cap height stay beside it. A surface distance counts as within 0.3 mm only below 0.25 mm, where the product stops flagging it: the sampled measure can miss 0.050 mm. No wing that passes the gate crosses 0.3 mm between the two, so the count is 57 at 1.40 um and 44 at 1.15 um either way. Plan distance is a lower bound on a winglet: at 1.40 um those are 0.090 to 0.206 mm on the surface and 0.000 mm in plan. On the recipe outlines the two agree within 0.053 mm. A closing tip is 8.7 mm in plan and 8.8 mm on the surface, at the nose.
- **Numbers that no gate has** are in the table too: growth between layers, the size jump at each seam, the first cell's height by region, the
  tilts, the time. The largest jump at 1.40 um is about 16 to 1 on an adapted tip and up to 20 to 1 on a thick section.

## Planted faults

`plant.sh` puts one fault into a copy of the mesher. The copy's wings are compared with the table, and the compact set of the normal tests runs on the copy: its witness must fail there, with
the wing, the measure and the change in the message. The witnesses are radius10 for the tip, base for the nose pole and the trailing edge, hard-r37 for the bend, and winglet-45 for a section shifted inboard on a bent tip.

| Regime | The fault | What the family says |
|---|---|---|
| Tip | A turned outline is held to a slope of 0.02 in place of 0.14 | Found: 8.7 mm off becomes 10.3, 3.3 becomes 4.1 |
| Nose pole | The last lines come into the pole over 11 degrees in place of 16 | Found: skewness 3.34 becomes 3.95 on the plain wing, and 3.63 becomes 4.44 on Tapered |
| Trailing edge | The first piece beside the sharp edge is three times as long | Found: the plain wing no longer passes, weight 0.065 becomes 0.034 |
| Bend | The height of a bent tip may be off by 2.1 mm in place of 0.21 | Found by the box limit alone: r37 no longer passes. The plan distance does not see it and the tilts even get better. The surface distance does not see it either: r37's tip is squared off by 4.3 mm, and that largest value hides the rest. The stored surface even moves from 4.265 mm to 4.243 mm |
| Bend, plain tip | Each section is taken 0.2 % of the half span inboard. On a winglet the height is then wrong, and the tip itself is plain | Found by the surface distance: winglet-45 goes from 0.090 mm to 1.268 mm, and winglet45 from 0.091 mm to 1.276 mm. Both then fail the box limit |

## Again

- `run.sh <out.tsv> [names or groups]` measures the family in steps of about four minutes, and goes on where it stopped. A mesh takes 3 to 18 s, all of them about 20 minutes.
- `table.py compare <before> <after>` names each wing that got better or worse, and by which number; exit 1 when one got worse. `groups` and `why`
  give the tables above.
- `table.py judge <now>` compares with the table of the parent on main, not with the one of the branch, so a table cannot move together with the code that broke it.
- **To replace the table:** `table.py replace <now> <reason file>`. It writes one line into `table-log.txt`: how many wings got better, how many worse, and the reason file, which is
  required. `table.py check` computes that line again and is red when it is missing or untrue. `tests/test_wing_family.py` runs it at every join;
  a shallow clone skips it by name. A Core test holds the last line to the hash of the table in both. A new table may add `surface_mm` to a parent that has none, once: the line then says that the measure was added and names each wing whose verdict it changed (here none). It is never taken out again.
- A measure that is no finite number, an unknown result and an exception in one wing all count as worse, by name. The other wings of the run are still measured.
- `regenerated-ms5.tsv` holds ten rows measured again on Arm64 with the C# of commit `e09a67e9e` (`run.sh` with `recipe-Tapered,closing-sheared-ellipse,winglet-45,cap1`, which takes the gull wing by its beginning too). All ten equal the stored rows in every column but `seconds`.
- Four wings run in the normal tests and must equal the table in every measure. A changed mesher therefore comes with a new table.
- `.github/workflows/wing-family.yml` runs the family on GitHub's free runners when a person starts it. It has not run yet.
