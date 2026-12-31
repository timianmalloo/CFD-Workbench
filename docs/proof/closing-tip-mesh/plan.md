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
  A whole-wing block diagram for the drawn wing whose leading edge closes into the tip, its cell count, and its hardest join. The flat tip is
  meshed as drawn, the edges are rounded in the mesh (0.03 mm here, 0.04 mm since step 6), and there is no vortex corridor. Surface and wall layers: surface-and-layers.md.
---

# A mesher for wings with a closing tip: the block plan

Step 1, changed on 2026-12-31 by the decisions after it (contract r21, "Decisions after step 1"). Shape numbers are measured by `probe/`
(`geometry.txt`); counts come from `count.py`. **Everything here is built now:** [surface and layers](surface-and-layers.md), [volume and result](volume.md). Those hold the
measured numbers. Since step 6 every edge, the tip face's too, is rounded by 0.04 mm in place of the 0.03 mm below, and it is built with n 18, c 62 and s 221 / 267:
6.69 M and 7.97 M cells, where section 3 estimates 5.8 M and 6.9 M.

## 1. The drawn wing (measured, `sheared-ellipse-C3.foil`)

- Half span 441.7 mm, root chord 115.5 mm, tip face 5.05 mm long and 0.42 mm thick. Both rails reach the tip plane at 90 degrees of sweep.
- **The nose is blunter than supposed.** Cut along the chord, its radius falls to 0.025 mm. Cut square to the leading edge it is 1.49 mm at the
  root and never under **0.112 mm** (3 mm inboard).
- **The trailing edge is a wedge** of 6.3 degrees at the root and 4.4 at the tip, and it turns through 90 degrees round the tip corner.
- **The tip is flat** (`tip open`) and is meshed so. The upper surface runs into the flat face with a radius of 0.13 mm or more, the lower one with
  0.004 to 0.008 mm at the least, which is an edge for any mesh. The product's rounded cap would leave an inward crease here; it is not used.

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
thickness that fades out over 4 mm; the surface moves by at most 0.03 mm. It is a rule of the mesher, with its radius in the mesh record, and never
in the source: "trailing edge rounded by 0.03 mm in the mesh". Cutting back to that radius instead would take 0.75 mm off the chord.

## 3. Cells

n 24, m 37 on each face, c 50, s 201 / 242 (built), growth 1.18 in S and along k, 1.2 elsewhere. The longest wall cell is 850 first-cell heights, so it
shortens with the cell: the aspect ratio stays under 1000 at both heights.

| Layers S out to | Cell centre | S | T, both | B | V, both | Total |
|---|---|---|---|---|---|---|
| 0.5 mm | 1.40 um | 1.42 M | 2.41 M | 0.57 M | 2.16 M | 6.6 M |
| 0.5 mm | 1.15 um | 1.76 M | 2.87 M | 0.68 M | 2.55 M | 7.9 M |
| **3 mm** | 1.40 um | 2.06 M | 1.87 M | 0.47 M | 1.36 M | **5.8 M** |
| **3 mm** | 1.15 um | 2.60 M | 2.23 M | 0.54 M | 1.57 M | **6.9 M** |

- **The nose does not explode the count.** The cells over the rim follow its turn, whatever its radius.
- **A vortex corridor would.** Every k line runs round the whole rim, so 0.5 mm steps for 120 mm added 12 to 14 million cells. There is none in the
  spike, and no claim about the tip vortex.

## 4. The hardest join, and where it lies

**The corner lines C along the trailing edge and round the tip.** The turned cells of the rim widen with the height and their neighbours do not: 18 to 1
at 0.5 mm if nothing is done. In the layers this is solved by letting the lines lean (see `surface-and-layers.md`).

**C moves out to 3 mm.** At 0.5 mm the five-cell lines would run inside the boundary layer (about 2.7 mm at the root's trailing edge), where the
shear is strong and the cells change direction. At 3 mm they lie outside it, and the mesh gets smaller, because T and V lose ten layers. The wake
of the first 3 mm then forms in the turned cells of S.

**The wake leaves the plane of B.** At 6 degrees it climbs 0.105 chord per chord, so it is out of a flat 6 mm slab within half a root chord. B and V
must follow the free stream's angle from the trailing edge on, and the mesh then depends on the angle. Step 4 does this and it passes from -2 to 10 degrees.

**The far field equals the present mesher's:** 12 root chords ahead, above and below, 24 behind the wing's last point, and 6 half spans beyond the tip
(`DomainExtents`). The present one curves its front round the quarter chord with radius 12.25 chords; this one is a box with a rounded front.

## 5. Against the design of Astra (version 2)

- **Wrong:** the nose radii it was given (0.04 to 0.3 mm) are too small near the tip; see section 1.
- **Wrong:** both sides of a sharp edge carried into the wake, together with no collapsed line; see section 2.
- **Missing:** the end of the sharp edge at the tip, the spread of the corridor's spacing, a cell count, and that the product's cap leaves a crease.
- **Changed:** no C-grid to 90 % of the span. One layout covers the whole wing, so nothing changes layout on the way.
