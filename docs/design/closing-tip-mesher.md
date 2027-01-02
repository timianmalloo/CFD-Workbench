---
id: design-closing-tip-mesher
title: "The closing-tip mesher in the product"
type: design
status: proposed
owner: "@m2-closing"
phase: "Wave 9, step M2, round 1: the design"
tags: [openfoam, 3d-wing, structured-mesh, wing-tip, mesh-gate, fr-376]
links:
  - { to: proof-closing-tip-mesh-volume, rel: depends-on }
  - { to: proof-closing-tip-first-solve, rel: depends-on }
  - { to: design-m3-one-mesh, rel: relates-to }
  - { to: design-cfd-run-pipeline, rel: relates-to }
  - { to: coordination-continuation-2027-01-01, rel: implements }
review-by: "2027-03-31"
summary: >-
  A second mesher in Core for tips that close. The class of the foil picks it before anything is meshed; after a failure a card recommends and the
  person chooses. The mesh gate is unchanged. Names what each consumer of today's mesh assumes, and the solves that must follow.
---

# The closing-tip mesher in the product

**Outcome.** The sheared ellipse, plain and with its gull, is meshed as drawn. Edges are rounded by 0.04 mm in the mesh and the run says so. The foil is never changed.
**This replaces the rule in [first-slice.md](../proof/closing-tip-mesh/first-slice.md)**, which changed the mesher by itself when the first one missed.

## Who picks

- **The class picks, before meshing** (M1, `FoilClassRule.ProvenMesher`): a closing tip that one shown wing covers in every measure takes this mesher. The line before the run names it.
- **No other class takes it by itself, and no failure changes the mesher.** A closing tip that no shown wing covers gets no recommendation.
- **After a failure the card recommends and the person presses.** That starts a new run with `priorRunId` and `chosenBy: person`. If today's mesher failed on a covered tip, the card offers
  this one. If this one failed, the next step is one section in 2D. The squared tip stays "also possible", with its consent in mm.
- **New: a shown wing counts only down to the first cell it was made at.** M1's list has no first cell, and the edited Swept fails at the two thin ones. So the class picks by foil *and*
  first cell. Above those speeds Swept gets no recommendation. The product's gate refuses such a mesh in any case.

| Shown | Tip face, at most | Turn, at least | Made here at 3 degrees |
|---|---|---|---|
| Sheared ellipse | 4.4 % of the chord | 3.20 mm | 1.40, 1.25, 1.15, 1.00 um: all pass |
| The same with a 5 % gull | 4.4 % | 3.20 mm | the same four: all pass |
| Swept, tip chord 10 mm, Round tip | 5.4 % | 5.27 mm | 1.40, 1.25 pass. **1.15 and 1.00 fail** (1 and 6 bad face tets at the tip) |

Those are the product's four first cells; the thin ones belong to the higher speeds. "Pass" is the proof program's checks and the gate's own layer count
([shown-wings.txt](../proof/closing-tip-mesh/shown-wings.txt)); `checkMesh` read the solved one. Wakes tried: -4 and 10 degrees, on the ellipse at 1.40 and the gull at 1.15 um: pass. **One wing was solved, at 7 m/s and 3 degrees.** Elsewhere the run says "no solve on this kind of mesh is known here".

## What becomes product code

| Proof file (lines) | In `Core/CfdRun` |
|---|---|
| `Wing.cs` (113), `Surface.cs` (454), `Layers.cs` (103), `Volume.cs` (414) | `ClosingTip*`, the same arithmetic |
| `Mesh.cs`, faces and order (about 140 of 339) | `ClosingTipMesh.Build`. Returns `StructuredWingMeshData`; `StructuredWingMesh.Write` writes it unchanged |
| `Measure.cs`, `Nearest.cs`, `Compare.cs`, `Draw.cs`, `Program.cs`, the scripts | Stay proof. The gate and `WingShapeDeviation` measure in the product |

Where the spike throws an untyped error, the product says `CFD-MESH-TIP` with a reason.

## What the gate says of this mesh

The unchanged gate (evaluator 5) **passes the solved case, before and after the solve** ([record](../proof/closing-tip-mesh/first-solve/README.md)).

| Measure | Here | Limit |
|---|---|---|
| **Layer growth, p95** | **1.197; 1.181 to 1.199 on the 16 meshes above** | 1.2 |
| Largest angle | 52.8 degrees | 70 |
| 20 layers / 10 layers | 96.9 % / 100 %, least 13 | 95 % / 100 % |
| Face weight, skewness | 0.147, 2.02 | 0.05, 4 |
| Area, box | 0.02 %, 0.001 mm | 1 %, 0.3 mm |
| y+ p95, largest | 0.549, 1.81 | 1, 2 |
| Small determinant | 1,584,084 cells: shown, not judged | none |

**The growth margin is thin.** The stack grows by 1.18; the gate also counts the step into the block above. A wing may fail on that line alone. It is then refused, with a card.
**The cells lean past both warnings** (40 and 52 degrees; 35 and 30). M1's line says so beside each result.

## The record

| Fact | Field |
|---|---|
| Mesher, revision, distance by region | `CfdShapeDeviation`, filled from this wall: `closing-tip`, 1 |
| Rounding | New and optional there: `EdgeRadiusMeters`. Words: "edges rounded 0.04 mm, influence not measured" |
| Class, who chose, lean | M1's fields |
| Wake angle | In the case dictionary **and in the mesh hash, for this mesher only** |

- **The wake angle needs care.** This mesh turns its wake to the flow. Today's does not, and the mesh hash leaves the angle out on purpose
  ([TypedCaseModel.cs:168](../../src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs#L168)). Without the change two different meshes would share one identity.
- **Old runs** keep record, hash and words. No number of today's mesher moves.
- Two runs by different meshers read "Not compared" ([WingShapeRule.cs:85](../../src/CfdWorkbench.Core/CfdRun/WingShapeRule.cs#L85)), which exists.

## Told before the start

| | Closing tip | Source |
|---|---|---|
| Time | "about 5 hours or more on 16 cores; measured once, beside other work" | First solve: 5.0 h of process time, 10 h 24 min by the clock with pauses. Alone: not measured |
| Mesh | half a minute, 3 to 6 GB of memory | The meshes above, this computer |
| Solver memory | "not recorded" | The start did not measure it. The next solve must |
| Disk | 5.1 GB a run | The folder. Today's sweep check allows 3.8 or 4.8 |

## Who assumes today's mesh

Every consumer, with file and line: [the table](closing-tip-mesher-consumers.md). Nine must change:

- **Case:** the dictionary reader (refuses a wake at 0 or below), the solver schemes, the tests for `Structured` in the pipeline, the distance measure.
- **Choice:** retry and the tip question, Studio's plan and sweep, M3's guard.
- **Result:** the time told, and Studio's pin "Wall-shear reversal". On the solved case that pin reports a separation along the whole span and suggests washout. All of it lies within
  0.4 mm of the rounded edge.

Patch names, gate, harvest, section view, resume and SU2's conversion take this mesh as it is.

## Words of a result

"Cl 0.460, Cd 0.0189; fully turbulent, no water surface; edges rounded 0.04 mm, influence not measured; grid error not quantified." Never validated, "accurate to", a bare
"Converged", transition, cavitation, or a ranking against the other mesher. Strings need rows in `DESIGN.md`.

## Proof plan: the solves that must follow

On Azure when it is cleared, each with its price first. From the CFD lens.

| # | Solve | Shows |
|---|---|---|
| 1 | Three grids. First the same point with every spacing 1.5 times larger, about 2 M cells | Grid error |
| 2 | Edge radius 0.03 and 0.04 mm | Influence of the rounding |
| 3 | A second angle; the gull | That it is no single lucky case |
| 4 | SU2 on this very mesh (M3) | The solver's setup. Both share the mesh's error, so agreement validates nothing |
| 5 | Unchanged hashes of today's mesher (no solve) | That nothing else moved |

**Trouble seen ahead:** 1.5 times larger spacings grow by 1.18^1.5 = 1.28 a layer and leave about 13 layers. The gate refuses both (1.2; 20 layers). So this grid is solved as a proof case
outside the product and can never become a product run.

## Questions for the Owner

1. **When may the class start to pick it?** Recommended: after the last slice, with "grid error not quantified" beside each result. The three grids change that sentence, not the choice. The
   other way is to wait for them, and the human's two wings stay without a mesh until then. Reversible: one line in `ProvenMesher`.
2. **May the coarse grid be solved outside the gate?** Recommended: yes, as a proof case only. The other way is two finer grids, about 23 M cells for the first.

The steps: [six slices](closing-tip-mesher-slices.md).
