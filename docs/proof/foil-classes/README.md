---
id: proof-foil-classes
title: "The class of each of the 88 family wings"
type: proof-pack
status: active
owner: "@m1-classes"
phase: "Wave 9, step M1, round 1"
tags: [openfoam, 3d-wing, mesh-gate, fr-374]
links:
  - { to: design-foil-classes, rel: relates-to }
  - { to: proof-wing-family, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  A small program measures the geometry of the 88 family wings, without a mesh, and a script gives each its class by the rules of
  docs/design/foil-classes.md. Each wing has one class, and the 57 that are kept as drawn today are in the two classes that keep today's mesher.
---

# The class of each of the 88 family wings

**Result:** 88 wings, 88 classes, 57 of 57 kept wings in a class that keeps today's mesher.

| Class | Wings | Pass the gate at 1.40 um | Kept as drawn |
|---|---|---|---|
| Corner in the front view | 0 | 0 | 0 |
| Closing tip | 2 | 0 | 0 |
| Cornered tip | 16 | 10 | 0 |
| Rounded cap | 3 | 3 | 0 |
| Steep winglet | 2 | 0 | 0 |
| Thin section | 3 | 0 | 0 |
| Thick section | 1 | 0 | 0 |
| Winglet | 2 | 2 | 2 |
| Plain open tip | 59 | 55 | 55 |
| **Sum** | 88 | 70 | 57 |

| File | What it is |
|---|---|
| `run.sh` | Does all of it again: about five minutes, no mesh, no WSL. `HEAVY` may hold the command that takes a slot, `PYTHON` the interpreter |
| `measure/` | The measures, from the product's own placement. It reads the wings of `WingFamily.cs`, and not the held-back ones |
| `geometry.tsv` | Its output: the 88 wings, and edited copies and probes that the cards name. `refused` is an edit that the product does not allow |
| `classify.py` | The rules. It takes each limit off the measured wing that sets it, and the results from `../wing-family/table.tsv`. `check` is red when `classes.tsv` is not what the rules give |
| `classes.tsv` | One row for each wing: its class, the other rules that hold, the mesher that may be recommended, the measures |
| `trials/` | The three wings that the closing-tip mesher is tried on (section 13 of the design), and `verdicts.tsv`: what came of each. `classify.py` lets in only a wing that holds |
| `trials.sh` | `mesh`, `check` (OpenFOAM's checkMesh, in WSL) and `judge`. It needs the worktree of the closing-tip mesher with its program built |
| `judge/` | Reads the files of a trial and gives its verdict. The distance goes unrounded to the product's `WingShapeRule` |

**What this does not prove.** Most limits are read off the 57 kept wings, so those limits cannot lose one of them. That the 57 stay is a real finding only for the slope, the cap and the
order of the rules. The other finding is that no wing outside the 57 had to be let in by a wider limit: four plain survey wings fail the gate, and the rules do not see why.

**Seen red:** with the slope limit at 0.54 the script names `slope-le0.545` and `slope-te0.545` as wings that would lose their mesher, and exits 1. With the last rule taken out it stops at
the first wing without a class. With "make it thicker" and "make it thinner" both written as "one section in 2D" it says that thin, thick and cornered are alike, and exits 1. With every other
rule counted as covered, the closing outline with a winglet of 70 degrees gets a mesher: the row `probe closing with winglet 70` of `classes.tsv` changes, and `check` exits 1.

**The three trials (2027-01-02, UTC):** Swept with a tip chord of 10 mm and Round tip holds; FOIL1 (one bad face) and Bell (89 inverted cells) do not. So Swept's own combination is the one row that
was added to the wings that the closing-tip mesher was shown on.

**The judge seen red** on copies of Swept's files with one thing changed: an angle of 0, a last line `RED`, a `checkMesh.log` that cannot be read, a mesher that ended with 3, and the drawing of
another wing (20 mm off, flagged by `WingShapeRule`) each give "does not hold". A mesher that met its time limit gives "not judged", and a mesh without a check "not run".
