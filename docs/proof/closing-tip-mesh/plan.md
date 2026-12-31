---
id: proof-closing-tip-mesh-plan
title: "A mesher for wings with a closing tip: the block plan"
type: proof-pack
status: draft
owner: "@ms-r4"
phase: Eight waves rev3, MS r4 (Ruling 436, D1 b), step 1 of 5
tags: [3d-wing, mesh-gate, structured-mesh, wing-tip, spike]
links:
  - { to: proof-fr057-structured-wing, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-31"
summary: >-
  Paper only: no mesh exists yet. A whole-wing block diagram for the drawn wing whose leading edge closes into the tip, its cell count, and its
  hardest join. The count fits 8 million only without a fine vortex corridor, and the plan needs the sharp trailing edge rounded by 0.03 mm.
---

# A mesher for wings with a closing tip: the block plan

Step 1, for a specialist to read before any mesher is written. Shape numbers are measured by `probe/` (`geometry.txt`); counts come from
`count.py`. Every statement about mesh quality is **Inferred**: nothing has been meshed.

## 1. The drawn wing (measured, `sheared-ellipse-C3.foil`)

- Half span 441.7 mm, root chord 115.5 mm, tip face 5.05 mm long and 0.42 mm thick. Both rails reach the tip plane at 90 degrees of sweep.
- **The nose is blunter than supposed.** Cut along the chord, its radius falls to 0.025 mm. Cut square to the leading edge it is 1.49 mm at the
  root and never under **0.112 mm** (3 mm inboard).
- **The trailing edge is a wedge** of 6.3 degrees at the root and 4.4 at the tip, and it turns through 90 degrees round the tip corner.
- **The rounded cap leaves an inward crease.** At the tip plane the surface falls almost straight down, and the cap then starts straight
  outward. Layers 0.5 mm high would cross there. A line spanning the crease is 0.01 to 0.07 mm above its floor (four cuts at fixed X), so it can be filled.
- The file says `tip open` (flat). The spike applies the product's rounded cap at ratio 1, which adds 0.21 mm of span.

## 2. The blocks

The grid treats the wing as a flat disc. Directions: **i** along the rim (root leading edge, tip, trailing edge, root), **n** over the rim from
upper to lower, **m** from the rim onto a face, **c, s** along chord and span in the core patch, **w** through the wall layers, **j** away from
the faces, **k** outward in the wing's plane.

```
 plan, one face                              cut square to the rim (nose, tip or trailing edge)
 root LE ----------- i -----------.                 T_up (j)       |  V_up (j x k)
   | rim band (n) + m band         \             __________________|______________
   |   .-------------------------Y  \            shell S (w)       C  B (n x k)  --> far field
   |   |  core patch  c x s      |c  | tip       wing (((          |
   |   '-------------------------Y  /            __________________C______________
   | m band + rim band (n)         /                T_low          |  V_low
 root TE ----------- i -----------'
```

| Block | Directions | Neighbours |
|---|---|---|
| **S** layers, 0.5 mm, whole wing | surface x w | the wall; T over the faces; B over the rim band |
| **T** upper, lower | (m x i and c x s) x j | S below, V along the rim, far field above |
| **B** slab in the wing's plane | n x k x i | S inside, V above and below, far field outside |
| **V** upper, lower | j x k x i | T inside, B on its plane side, far field on two sides |

- **Root:** every block ends on the symmetry plane. **Far field:** 12 chords ahead, above and below, 24 behind, 6 half spans beside.
- **Leading edge at the tip:** grid lines follow the rail, so its slope no longer enters the grid angle. That slope is what fails today.
- **Trailing edge:** the rim band wraps it, and B leaves it as the wake block. There is no wake cut.
- **Irregular lines:** two points **Y** on each face, where three cells meet, rise to the far field. Two corner lines **C** on the outside of S, where
  five cells meet, run from root to root. None ends inside the volume: no pole, no collapsed cell.

**The price is a rounded trailing edge.** A sharp edge needs a wake cut, and the cut must end where the edge meets the cap. There it leaves a
collapsed line, or an irregular line that starts on the wall. I found no layout that avoids both. So the edge gets a radius of 0.03 mm by adding
thickness that fades out over a few mm; the surface moves by about 0.03 mm. Cutting back to that radius instead would take 0.75 mm off the chord.

## 3. Cells

n 24, c 50, growth 1.18 in S and along k, 1.2 elsewhere. The longest wall cell is 850 first-cell heights (`checkMesh` fails an aspect ratio over 1000).

| Block | 1.40 um | 1.15 um |
|---|---|---|
| S (22 / 23 layers) | 1.36 M | 1.70 M |
| T, both | 2.32 M | 2.77 M |
| B | 0.55 M | 0.66 M |
| V, both | 2.08 M | 2.46 M |
| **Total** | **6.3 M** | **7.6 M** |
| Total with k at most 3 mm / 0.5 mm for 120 mm | 8.1 / 18.0 M | 9.6 / 21.4 M |

- **The nose does not explode the count.** Twenty-four cells over the rim are R/7.6 at every station, whatever R is (R/8 would take 26).
- **The vortex corridor does.** Every k line runs round the whole rim, so 0.5 mm steps add 12 to 14 million cells, before the proposed 0.20 mm
  cross spacing. The count stays under 8 million only without a corridor. One would need split cells (hanging nodes). Feasibility does not need it; any claim about the tip vortex does.
- At 1.15 um only 0.4 M is left for smoothing.

## 4. The hardest join

**The corner lines C along the trailing edge and round the tip.** On the wall, 24 cells wrap a 0.03 mm radius at 0.004 mm each. At the top of the
layers they wrap about 0.53 mm at 0.07 mm each, while the m cells beside them still start at 0.004 mm. That is a jump of 18 to 1 and a face weight near
0.05, the gate's limit. The m lines must therefore lean toward the rim through the outer layers, and lean costs angle.

Next hardest: the filled crease, which lies under the same lines, and the Y points 4 to 6 mm inboard of the tip.

**Proposed early stop:** in step 3, mesh the trailing edge at mid span first. If the weight falls under 0.05 or the angle passes 65 degrees there, stop.

## 5. Against the design of Astra (version 2)

- **Wrong:** the nose radii it was given (0.04 to 0.3 mm) are too small near the tip; see section 1.
- **Wrong:** both sides of a sharp edge carried into the wake, together with no collapsed line; see section 2.
- **Missing:** the crease under the cap, the end of the sharp edge at the tip, the spread of the corridor's spacing, and a cell count.
- **Changed:** no C-grid to 90 % of the span. One layout covers the whole wing, so nothing changes layout on the way.

## 6. Questions

1. May the meshed trailing edge be rounded by 0.03 mm and named so in the result? *Recommended: yes for the spike.* Without it this plan falls.
2. May the crease be filled by up to about 0.1 mm? *Recommended: yes.* The alternative is the flat tip that the file holds.
3. Is a mesh without a vortex corridor enough for this test? *Recommended: yes.*
