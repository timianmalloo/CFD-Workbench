---
id: design-third-tip-layout
title: "A third block layout for cut tips and rounded caps"
type: design
status: proposed
owner: "@m6-third"
phase: "Wave 9, M6, mesh strategy step 6"
tags: [3d-wing, structured-mesh, wing-tip, mesh-gate, openfoam, su2]
links:
  - { to: proposal-mesh-strategy-openfoam-su2, rel: implements }
  - { to: proof-wing-family, rel: depends-on }
  - { to: proof-closing-tip-mesh-volume, rel: depends-on }
  - { to: design-m3-one-mesh, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  Try a ring around the cut face inside the closing-tip blocks. Three frozen drawings test
  the corner, the original Bell and the cap. A plain wing must keep every node.
---

# A third block layout for cut tips and rounded caps

**Read by Grok 4.7 on 2 January 2027.** Pass with conditions.<br>
**Revised** the local inset limits, hollow stop, separate fault scores, cap node IDs and scope of each verdict.

**Proposal.** Try ring A inside M2. Recipes now turn into the tip, but a drawn wing or an import that fits
a loft can need the full cut face. Reopen [strategy §2 and step 6](../proposals/mesh-strategy-openfoam-su2.md) after
Rulings 462 D2 and 465 D1 limited work to diagnosis and two mends. No verdict, default or drawing changes.

## Which drawings

**Computed** on `8w/joint-27` from 88 `family` rows in `docs/proof/foil-classes/classes.tsv` by first match in `docs/design/foil-classes.md` §§2–4.

| Class | Frozen family | Pass today's gate / also within 0.3 mm at 1.40 µm |
|---|---:|---:|
| 4, cornered tip, slope over 0.55 outside the closing rows | 8 original recipes + 4 radii + 2 hard + 2 slope probes = 16 | 10 / 0 |
| 5, rounded cap after the earlier rules | 3 cap ratios | 3 / 0 |
| Candidates | **19 of 88** | **13 / 0** |

The count includes sharp corners and combined faults. It measures demand. Each pass covers only the drawing tested.

**Read.** [StructuredWingMesh.cs](../../src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs#L435-L448)
relaxes steep rails. Lines 357–366 flatten the reference cap and 522–553 merge the forward seam into one pole.
Five recipes reach 70.7–71.2° beside it, 17–23 mm outboard ([family](../proof/wing-family/README.md)).
In M2 the rim wraps the face. On original Bell, Tapered and Elliptical the wall or the volume folds at the
front turn ([volume §§4, 12–13](../proof/closing-tip-mesh/volume.md)). Retuning the pole leaves the drawing wrong.

**Read, different drawings.** In `w9/m6-look:docs/proof/closing-tip-mesh/cut-tips-look.md` §§2–4,
FOIL1 with Round tip bent one upper front quad 1.62 µm against a 1.40 µm first centre. Shorter cells cured it.
**Simpler control.** On Bell at 14 mm with Round tip, lower lines crossed at the aft hollow near front 31.
Stopping the march (31 of 32 layers kept) cleared all 89 inversions. The 16° wall corner 9 mm inboard still
gave 73.1° non-orthogonality, 8.1° over the trial limit. Shortening the transition made it worse. This control
leaves the original Bell untested. Keep mend A and only the layer stop from mend B, per Ruling 465.

## Two layouts, looking in from the tip

**Proposed for both.** Use the C-grid's placed sections and writer. Use M2's [blocks](../proof/closing-tip-mesh/plan.md),
[layer march](../proof/closing-tip-mesh/surface-and-layers.md), wake and recorded 0.04 mm edge rounding.
S is the wall stack, B the slab beyond the rim, T above and below, V between T and B. Keep M2's four
three-cell lines Y from the skin core corners through S and T to the far field, and both five-cell lines C
along the outside of S from root to root. No nose pole. Match every common edge by count and node ID.

In plan, end straight rail cuts at the tangencies. Between them fan the cuts around the drawn corner.
**Computed.** Limit every skin and ring inset to half the local radius R. At d = R/2 the inner arc retains
half its length. For front, rear and edge radii of 2, 1 and 0.040 mm, stop at 1, 0.5 and 0.020 mm respectively.
At the [aft minimum](../proof/closing-tip-mesh/volume.md) 0.021/2 = 0.0105 mm. Use 0.009 mm to stay below 0.010 mm.
Turn skin rows into Y and interpolate to the core. Twelve 7.5° cuts over the front quadrant miss by
`2(1 − cos 3.75°) = 0.00428 mm` in plan alone. Check both ends and both skins.

**Outward march.** Nominal depth `0.0028(1.18ⁿ − 1)/0.18` mm gives 2.215, 2.616 and 3.090 mm at fronts 30–32.
If normals meet at 2.6 mm, front 31 would cross in this model. Test each actual front for crossing and mend B’s
lean limit. End S everywhere at the preceding safe front. Reject inherited folds or insufficient layer coverage.

### A. Give the face its own ring

```text
      nose turn                         aft turn       section across upper edge
      5------------------------------------5           skin ----.    S -> T
      |\   .==========================.   /|                    C\
      |  3------------------------------3  |             ring     =  S -> B
      | (|      four-sided centre       |) |             face     |
      |  3------------------------------3  |                      |
      |/   '=========================='   \|
      5------------------------------------5
```

**Supposed.** Replace a rectangle inside the 18-row slab footprint, leaving one regular row beside each C.
Between the two rectangles put four connected strips, eight rows deep. Pin a closed intermediate row (=)
to the flat face boundary, including both ends. The front strip turns around the nose. No row shrinks to a point.
Carry this connectivity through S and the same window of B, interpolating its interior on each outer front.
The four inner corners have three cells each. The four outer ones have five (three outside plus two inside).
All eight lines reach the side boundary. Keep them off the edge bends. T and V retain their joins.

**Computed ideal angles.** Equal sectors give 360°/3 = 120° and 360°/5 = 72°, hence 30° and 18° off square
at the new lines and at Y and C in either layout. Eight equal steps over a 90° bend would turn 11.25° each.
If three fixed neighbours take 270° at a 5, the other two get 45° each. Expect up to 45° there in a locally
uniform parallelogram grid. Warped faces and unequal steps can push the centre-to-centre angle higher.

### B. Run a strip straight across the face

```text
      nose turn        cut face          aft turn      section across upper edge
         /----+-----------------------+----\           skin ----.    S -> T
        /  /  +=======================+  \  \                   C\
       (  (   |   |   |   |   |   |   |   )  )         held row  =  S -> B
        \  \  +=======================+  /  /          face      |
         \----+-----------------------+----/
```

**Supposed.** Split M2's band into an H-shaped middle and two curved end blocks. Hold both long borders (=)
as rows. Bow the transverse lines around the front and rear turns, releasing the borders into the end blocks
one cut before they meet. Keep the rectangular indexing through S and B. Only Y and C remain singular.
This reuses M2's entire volume builder but crosses the border at each end, where FOIL1 bent.

**Computed model.** Straight runs give 90° corners. If a transverse line shifts sideways by twice its normal
step at release, the departure from square is `atan(2) = 63.4°`, at three times it is 71.6°.
Bell's 16° corner implies 74° off square. These are local shear estimates, never a bound on the mesh.

**Cost, computed with assumed counts.** Use [step 6](../proof/closing-tip-mesh/results-step6.txt) depths
S/T/slab = 32/35/39, span count 221 and chord count c. The rim has i = 442 + c intervals.
Layout B costs `32(102i + 442c) + 35(84i + 442c) + 39(18i) + 2×35×39i` hexes, reproducing 6,692,612 at c = 62.
A keeps a c × 16 centre and adds `2(c + 16) × 8 × (32 + 39)`. At c = 80 (about 21 mm) B costs 7.40 M
and A adds 109,056. At c = 240 (about 69 mm) B costs 13.68 M and A adds 290,816. Actual spacing may
change both counts. An extra chord cut propagates to the root and costs B another 39,250 cells.

**Choose A.** It keeps the [whole lens border](../proof/closing-tip-mesh/first-slice.md) for a small local increment.
Map the cap ring to the join and its centre to the [semi-ellipse](../../src/CfdWorkbench.Core/TipCapMath.cs#L36-L55).
Bridge nose and aft ends with quad patches. On each front k reuse the adjoining `ring[i,k]` and `centre[j,k]`
node IDs along patch borders. Share one ID per corner. Each shared face uses the same four distinct IDs in
reverse order through S and B for SU2. Reject a collapsed fan, coincident copies or a ring that cannot fit.

## Trial fixed before meshing
**Stop** at three working days or four attempts, whichever comes first. Build once per row in order. Refusals
count. No tuning, retries, solves or switch to B. Stop on a failed or changed base. Otherwise log failures and
continue within budget. Missing rows admit nothing. Passes cover only the tested drawings and settings.

| [Frozen row](../proof/wing-family/table.tsv) | Question | Read at 1.40 µm, today's angle / surface error |
|---|---|---|
| `base`, class 10 | Does the C-grid match the parent node for node, in cell order and mesh hash? | 64.52° / 0.008 mm, 4,876,838 cells |
| `radius2`, class 4 | Does the face keep the 2 mm front and 1 mm rear corners? | 63.53° / 0.664 mm |
| `recipe-Bell`, class 4, also thin | Does the original 21.14 mm flat face survive both turns? | 71.20° / 0.661 mm |
| `cap1`, class 5 | Is the 4.32 mm bulge present? | 64.52° / 4.320 mm |

**Score four sites separately per target.** Any gate miss fails the row. Blame the ring only if the fault starts there.
- **Aft hollow** — first unsafe front, layers kept, inversions and any folds carried into outer blocks.
- **Nose** — peak non-orthogonality and location. Original Bell reached 71.20° beside the C-grid pole, 17.39 mm outboard.
- **Inboard Y** — least wall angle and peak non-orthogonality. Modified Bell gave 16° and 73.1°.
- **Ring** — fit, shared IDs, first folded face and peak non-orthogonality through S and B.

**Hold rule** from M1 §13 and Rulings 457 D3–4 and 465 D1. Pin inputs, parent control and revision first.
Use a 1.40 µm first centre and 3° wake. Require exit 0 and GREEN for A, no folded cell, bad face tet or open seam, non-orthogonality
≤65°, aspect ≤1000, skew ≤4 and weight ≥0.05. Run the unchanged product mesh gate on the written mesh
(70° ceiling, p95 growth ≤1.2, 20 layers on ≥95%, 10 everywhere, area within 1%, box within 0.3 mm).
Require readable v2512 `checkMesh -allGeometry -allTopology`, exit 0, only the small-determinant count advisory.
Measure wall to original drawing and back, cap included. Require finite unrounded distances and
`WingShapeRule.Flagged` false at 0.3 mm (0.05 mm sampling margin, 0.25 mm already flags).
Log worst face and block, both distances, counts, time, peak memory and hashes. Missing evidence fails.

## If it holds
**M2** (`w9/m2-closing:docs/design/closing-tip-mesher.md`). Add a versioned tip layout behind M2's switch.
Only a passing row can be proposed to the Owner, with all its measures, secondary rules and first cell together.
Class picks before meshing. Record layout, wake, rounding and deviation. No automatic retry or edit.
Keep the 57 faithful wings and the ellipse, gull and Swept hash pins. A moved solved hash needs a new solve.

**[M3](m3-one-mesh.md).** For each A trial freeze one gated polyMesh. Require conformal quads, opposite order on each shared
face, zero hanging sides. Read back SU2 type 12 hexes against the same cells, points, positive volumes and
`wing`, `symmetry`, `farfield` markers before admitting a row. No second mesh. Forces and y+ remain unknown.

**No proven mesher here** for uncovered 4 or 5, classes 1–2 (non-loft, front-view kink), 6–8 (steep winglet,
thin or thick), or untested combinations. Class 3 stays with M2. Classes 9–10 retain their rules and holds.
