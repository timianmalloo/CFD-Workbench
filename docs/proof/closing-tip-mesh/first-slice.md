---
id: proof-closing-tip-mesh-first-slice
title: "The closing-tip mesher in the product: the first slice"
type: proof-pack
status: superseded
owner: "@ms-r4"
phase: Eight waves rev3, MS r4, step 6
tags: [3d-wing, mesh-gate, wing-tip, design]
links:
  - { to: proof-closing-tip-mesh-volume, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  One page. A second mesher in Core for wings whose outline closes into the tip, chosen by the measured distance and the gate, recorded by name and
  revision, never compared with the present one, and switched on nowhere until a solve has been judged.
---

# The closing-tip mesher in the product: the first slice

> **Replaced** by [the design of wave 9, M2](../../design/closing-tip-mesher.md). "Which mesher" below changes the mesher by itself, which the human has ruled out.

**Outcome.** The human's wing, plain and with its gull, gets a mesh that keeps the drawn tip. Every other wing keeps the present mesher, node for node.

**Nothing is switched on in this slice.** The mesher is reachable by name only (`cfd-run --mesher closing-tip`), until a first solve has been judged and the
Owner has ruled on the rounded edges.

## Which mesher

1. Ask the present mesher first: its distance from the drawing (`WingShapeDeviation.Measure`) and, after the mesh, the gate.
2. Within 0.3 mm and through the gate: the present mesher, as today.
3. Otherwise build the closing-tip mesh. It is used only if it, too, is within 0.3 mm and passes every check of the gate. If not, the present answer stands, with its words.

The share of the chord at the tip is described and decides nothing. No outline is asked "do you close?": distance and gate answer that. A cut tip falls out at step 3.

## What is recorded

`CfdShapeDeviation` names the mesher and its revision already: `"closing-tip"`, 1. New beside it: the edge radius, with the words "edges rounded by 0.04 mm in the mesh (trailing
edge and tip face); influence not measured". The mesh hash takes the mesher's id, its revision and the radius, so no old hash moves. Runs of two meshers read
"Not compared: the two runs were meshed by different meshers." (COPY-2066, already in MS r3).

## Classes

| From the spike | Becomes, in `Core/CfdRun` | Lines now |
|---|---|---|
| `Wing.cs` | `RoundedWing`: the drawn wing as a function, with the edge rule | 113 |
| `Surface.cs` | `ClosingTipSurface`: rim band, core patches, the search for the corners | 454 |
| `Layers.cs` | `ClosingTipLayers` | 103 |
| `Volume.cs` | `ClosingTipVolume`: the outer blocks and the wake's angle | 414 |
| `Mesh.cs` (faces, order) | `ClosingTipMesh.Build`, which returns `StructuredWingMeshData`; the present `Write` writes it | about 140 of 339 |
| `Mesh.cs` (measures), `Measure.cs`, `Nearest.cs` | tests only; the gate and `WingShapeDeviation` measure in the product | 0 |
| `Draw.cs`, `Compare.cs`, `Program.cs` | stay here | 0 |

About 1,200 lines of Core, all C# today. **No Python becomes C#:** `readers.py`, `judge.py`, `count.py` and `probes.py` are proof tools. `SU2` waits for its own row.

**Changed in place:** one value in `MeshGenerator`; the mesh step in `ICfdRunSubstrate`; the emitter's choice of the uncapped correction, which asks for `Structured` by name;
`TypedCaseModel` (revision, hash).

**`WingShapeDeviation.Between` does not take this wall as it is.** It asks for sections at spanwise stations. This wall is three nets of points whose rows run round the rim. Its inner
`Net` could hold them if a point had its own span and chord share, where now a row has one. That is a change in MS r3's file, about 20 lines, for its owner.

## Judge

- The family of 88 wings (`docs/proof/wing-family`, branch `8w/ms-r5-wing-family`): faithful passes rise from **57 to 59** at 1.40 um and from **44 to 46** at 1.15 um: the two `closing` wings, which pass here.
  No pass is lost, and every hash of the present mesher stays.
- The twelve held-back wings stay closed until the Coordinator opens them.
- Red first: a planted cut tip must fall back to the present mesher, and a run of each must refuse the comparison.
- Before "on by default": the first solve judged usable, y+ at the named edges looked at, three grids.

## A flat, cut tip: what it would take (a question to the Owner, not built)

1. The flat face becomes a surface patch of its own: a lens whose edge lines are grid lines from end to end, with the outline's two corners as its ends.
2. The rim band then ends at the face in place of wrapping it, so the face's edge gets corner lines like the trailing edge's, and four new corners need their own blocks.
3. Layers over two edges of nearly 90 degrees that meet in a point: the hardest place, and nothing in the spike has shown it.
4. Size, Inferred: as much again as `Surface.cs`, and a spike with its own kill rule. It would serve the eight recipe outlines, which both meshers miss today.
5. The other way is a design rule: recipe outlines that turn into the tip over 15 mm or more need none of this.
