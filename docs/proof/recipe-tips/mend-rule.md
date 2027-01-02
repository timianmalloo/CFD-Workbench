---
id: proof-recipe-tips-mend-rule
title: "Two mends of the closing-tip mesher: the text, and the rule that judges it"
type: proof-pack
status: proposed
owner: "@m6-tips"
phase: "Wave 9, step M6 (Ruling 465, D1)"
tags: [3d-wing, mesh-gate, structured-mesh, wing-tip]
links:
  - { to: proof-closing-tip-mesh-volume, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  The patch for the product's closing-tip mesher (the bent wall quad, and the layers that fold over a hollow), not applied, and the rule written before any mesh is made with it.
---

# Two mends of the closing-tip mesher

**Nothing here is in the product.** `mends.patch` is text against `8w/joint-28` at `b1d1f463d`, where another author writes slices 3 and 4. It was never built. It goes in when the Coordinator says
that the branch stands still. The rule below was written before any mesh was made with this text (Ruling 465, D1; Ruling 457, part D3).

## What the text does

| Mend | Where | What it does | Asleep when |
|---|---|---|---|
| A, the bent wall quad | `ClosingTipSurface.Build` | While a wall quad is bent by more than 1.07 times the height of the first cell's centre, the cells round the tip are made 10 % shorter, at most four times | No quad is bent so far: the first wall is returned |
| B, the folding layers | `ClosingTipLayers.UntilTheyFold` | The layers end before a cell leans under 20 degrees, or under the wall's own least corner less 3 | No cell leans so far: every front is kept |

The corner part of the earlier try B failed on Bell and is not in the text. No limit of the mesher or of the gate is changed.

## The rule

**Judged once, at a first cell of 1.40 um, a wake angle of 3 degrees and the domain of the first solve.** No setting is changed between two wings. A refusal, a crash, one failed line, or a number
that is not finite is "does not hold", and it is not run again. A time limit (600 s a mesh, 300 s a `checkMesh`) is run once more, and a second one is "not judged", which admits nothing.

### 1. What must not move

If one line fails, the whole slice is out, whatever the other wings do.

| Wing | What must be equal |
|---|---|
| `closing-sheared-ellipse` with the name of the solved input | The five files of the solved mesh, as `ClosingTip_IsTheMeshThatWasSolved` holds them. **If one moves, a new solve is due before the class picks** (Ruling 465, D3) |
| `closing-sheared-ellipse` and `closing-sheared-ellipse-gull5` | The hash of points and cells, unmended program against mended program, on one processor type |
| Swept, tip chord 10, Round tip (`foil-classes/trials`) | The same |

### 2. What a wing must show to hold

All of these are true:

1. The product's mesher returns a mesh: no inverted cell, no face with a bad split, no angle over 65 degrees, and every other line that it refuses on.
2. At least 20 layers on 95 % of the wall and 10 on all of it. This line stands here because mend B takes layers away.
3. The meshed wall is not flagged by `WingShapeRule` against the drawing, measured again from the written files, both ways.
4. `checkMesh` exits with 0, the product's reader reads its log, and no check failed but the count of cells with a small determinant, which the gate only reports.

### 3. The wings, in this order

| Group | Wings | What it decides |
|---|---|---|
| Base | FOIL1 with Round tip; the eight recipes as this step draws them for the human's brief | Each admits **its own row** and nothing else, with all nine measures of the foil class |
| Held back | The same eight for a brief that no try has seen: 1,500 cm2 and a span under 1,300 mm | Reported. It tells whether the rows can be expected to reach another size. It admits its own rows too, and it changes no verdict of the base |

If a wing with a smaller tip face and a longer turn than an admitted one does not hold, the admitted row is left out (section 13 of `docs/design/foil-classes.md`).

### 4. Planted faults, each seen red

| Plant | Must fail at |
|---|---|
| The limit of the bend set to 100 | FOIL1: the face with a bad split |
| `UntilTheyFold` returns every front | Bell, tip chord 14: the folded cells |
| The passes of mend A start at 0.9 instead of 1 | The solved mesh, in its faces |

## What the spike says already

From `docs/proof/closing-tip-mesh/cut-tips-look.md`, with the same two functions in the proof mesher: the three hashes stayed, FOIL1 and seven of the eight outlines came out whole at 65 degrees.
That is a reason to expect it, not the judgement: the product's text is new, and no mesh of the look was read by `checkMesh`.
