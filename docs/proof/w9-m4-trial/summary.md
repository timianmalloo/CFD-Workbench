---
id: proof-w9-m4-summary
title: "W9 M4 summary — three unstructured engines on the 0.40 mm blunt edge"
type: proof-pack
status: in-review
owner: "@m4-gmsh"
phase: spike
tags: [w9, m4, fr-378, mesh-gate, snappyhexmesh, cfmesh, gmsh, ruling-470]
links:
  - { to: proof-w9-m4-result, rel: depends-on }
  - { to: proof-w9-m4-cfmesh-result, rel: depends-on }
  - { to: proof-w9-m4-gmsh-result, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-04-01"
summary: "Side-by-side record of snappyHexMesh, cfMesh, and Gmsh on the 0.40 mm blunt edge (none passed), common geometric cause, and four Owner choices closing M4."
---

# W9 M4 summary — three unstructured engines on the 0.40 mm blunt edge

Same piece (family wing `base`, 0.40 mm blunt trailing edge, 90° flat tip), same 20-layer stack (5.0 µm first cell, ratio 1.18, total 0.733 mm), same unchanged `MeshGateEvaluator` v5 (R1–R5; **Verified,** `result.md`, `cfmesh-result.md`, `gmsh-result.md`). None passed; under Ruling 470, M4 closes here for an Owner decision.

## Three engines side by side (best row of each)

| Engine (rows) | Best row / word | Cells | 10+ layers | Invalid faces | Largest angle | Where it failed and by which mechanism |
|---|---|---:|---:|---:|---:|---|
| snappyHexMesh (S1–S3, T1) | T1 / `failed` | 1,200,139 | 23.7% | 0 | 70.0° | Whole wing (LE/tip 0%, TE 1.2%, interior 53.2%); discarded layers when first-layer tet quality < 1e-15 (20,943 faces) and > 65° non-ortho blocked extrusion. |
| cfMesh (C1, C2) | C2 / `failed` | 7,874,177 | 99.99% | 193 pyr / 229 set | 170.7° | 0.5 mm tip-TE corner (all 193 inverted pyramids on 175 faces, 229 `invalidFaces`, 59 skew, 68 low-wt, 30 short-layer faces) + wing-wide expansion p95 6.051 (> 1.2); kept layers and failed to untangle corner/buffer squeeze. |
| Gmsh (G1, G2) | none (`crashed`; trial `incomplete`) | — | — | — | — | Mid-span lower TE seam (51.1–51.6% span, 100.07–100.08% chord, 0.605–0.611 mm below lower TE corner); Gouraud-extruded outer shells (`#33` vs `#53`) self-intersected, stopping HXT (`Volume 114` empty, exit 1). |

## What all three have in common

Every engine was asked to put **20 layers, 0.733 mm tall (1.83× the base height), onto a 0.40 mm blunt trailing edge bounded by two ~90° sharp corners** (83.7° normal turn; plus a 90° flat tip cap). When stack height exceeds base width across sharp convex corners, snappy drops layers to stay valid, cfMesh keeps layers at the cost of corner inversions and 6.05× expansion jumps, and Gmsh's extruded outer shells cross before HXT can mesh the core.

## Choices for the Owner

- **(a) Stop here — foils that are not lofts stay without a mesher, and the card says so.** *Shows:* clean close to M4; card states honestly that non-loft foils have no qualified mesher (snappy and cfMesh failed gate v5 on 0.40 mm TE; Gmsh crashed with no mesh). *Price:* 0 days, 0 runs. *Waste if:* non-loft imports (fillets, tubercles, scans, masts) are required before M1–M3 and the Azure solve campaign land.

- **(b) Thinner wall stack or fewer layers as its own question.** *Shows:* whether keeping stack height under the 0.40 mm base (e.g., 12 layers = 0.175 mm or 15 layers = 0.305 mm at 5 µm / 1.18, or 20 layers at r = 1.10 → 0.286 mm) clears Gmsh's PLC crossing and cfMesh's corner/expansion failures. *y+ and gate:* 5 µm (2.5 µm centre) gives flat-plate y+ ≈ 0.65 (inside wall-resolved p95 ≤ 1.0, max ≤ 2.0 and Spalding p95 ≤ 2.0, max ≤ 3.5), so y+ permits fewer layers, **but gate v5 R3 requires ≥ 20 layers on ≥ 95% of faces** (and lowering r to 1.10 shrinks the 20th layer to 30.6 µm, hurting prism-to-core face weight); fewer layers therefore needs a gate amendment plus a solve check. *Price:* 1–2 days, 2–4 CI mesh runs (+ 1 solve if R3 changes). *Waste if:* sharp 90° corners still fail non-ortho/inversion at 0.2–0.3 mm height, or R3 stays fixed at 20 layers.

- **(c) Wall-function mesh for non-loft foils, with an honest label.** *Shows:* whether skipping the 5 µm sublayer (~0.23 mm first cell, y+ ∈ [30, 100]) lets cfMesh or Gmsh mesh non-lofts for coarse screening. *y+ and gate:* at Re ≈ 7.1×10⁵ (δ ≈ 3.0 mm), `CheckWallFunctionFeasibility` (DR-F2-3) **refuses** wall functions (15-layer height 14.0 mm > δ), and `OpenFoamCaseEmitter` blocks wall-function BCs; needs new emitter BCs, a gate exception, and an explicit screening-only label. *Price:* 2–3 days, 2–3 mesh runs + 1–2 calibration solves. *Waste if:* drag/stall error at Re ≈ 7×10⁵ is too coarse for foil design (the reason DR-F2-3 refused it).

- **(d) Rounded trailing edge (0.2 mm radius replacing two sharp corners), as the closing-tip mesher does with 0.04 mm.** *Shows:* whether a smooth 0.20 mm semicircular TE cap removes the TE corner singularity while keeping the 0.40 mm thickness, 20-layer stack, and gate R1–R5 unchanged (needs an Owner rule: 0.20 mm is 5× the 0.04 mm proposal rule). *Price:* 1–2 days, 2–4 CI runs (cfMesh + Gmsh). *Waste if:* the 90° flat tip alone still breaks both engines (cfMesh C2 put all 193 inverted pyramids at the tip-TE corner; Gmsh SPIKE-03 S4 V1 had 3,778 faces > 70° on the flat tip), making TE rounding alone fail unless the tip edge is rounded too.

## Recommendation (Gemini — my view, for Owner decision)

**Choose (a) now.** All three unstructured engines have been fairly tested against unchanged gate v5; stopping preserves the gate, keeps the card honest at zero extra cost, and keeps focus on M1–M3 and Azure solves on the structured routes that already pass. If non-loft imports later become urgent, open a scoped follow-up pairing **(d)** (0.20 mm TE round plus a recorded tip-edge fillet) with **(b)** (testing whether a thinner wall-resolved stack warrants an R3 amendment backed by a solve).
