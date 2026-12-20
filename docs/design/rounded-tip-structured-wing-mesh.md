---
id: design-rounded-tip-structured-wing-mesh
title: "Design: Rounded-Tip Closure for the Structured Wing Mesh (FR-078)"
type: design
status: proposed
owner: "@timianmalloo"
phase: "Wave 3 T11 — structured mesher rounded tip cap (FR-078)"
tags: [openfoam, 3d-wing, structured-mesh, mesh-gate, rounded-tip, fr-078, design-slice]
links:
  - { to: forensic-review-rev2-backlog, rel: implements }
  - { to: spec-rounded-wing-tips, rel: depends-on }
  - { to: adr-0010-one-placement-rule, rel: depends-on }
  - { to: design-adaptive-structured-wing-spacing, rel: relates-to }
  - { to: design-spalding-wall-law-fallback, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-20"
summary: >-
  /design-slice for FR-078. A wing with `tip rounded <k>` is refused by the structured mesher with
  CFD-MESH-TIP because the mesher closes only a flat cap. This slice diagnoses the cap geometry
  (a semi-elliptical surface, tangent to the wing at the tip edge, pinched to a point at the LE and
  the sharp TE), compares a conforming collar-and-lid cap block (Option A) with a stated open-tip
  twin rule (Option B), recommends B first and A behind a mesh-only spike with falsifiable routing
  triggers, and fixes a hash-invariance contract: no flat-tip node or mesh hash moves.
---

# Design: Rounded-Tip Closure for the Structured Wing Mesh (`FR-078`)

- **Status:** Proposed. It needs the geometry lens, the CFD lens and an Owner ruling before `/implement` (decision requests in §8).
- **Backlog:** `FR-078` (`P2`), `docs/backlog/forensic-review-rev2.md:105`: "a tip block that closes a rounded cap, or a stated rule for trimming it", done when "a rounded-tip wing passes the gate".
- **Code basis (read at `a7fd4106`):** `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs` (Revision 4), `src/CfdWorkbench.Core/TipCapMath.cs`, `src/CfdWorkbench.Core/Placement.cs`, `src/CfdWorkbench.Core/FoilSource.cs`, `src/CfdWorkbench.Core/TipCornerMath.cs`, `src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs`, `src/CfdWorkbench.Core/CfdRun/MeshGateEvaluator.cs`, `tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs`, `tests/CfdWorkbench.Analysis.Tests/MeshHashInvarianceTests.cs`.
- **Labels:** **Verified** means read first-hand in this worktree at `a7fd4106`, with a `file:line`. **Inferred** means reasoned or modelled, with the model stated. Nothing in this document was built or run: the machine was running a 16-rank solve (`FR-073` coexistence guard), so this slice is docs-only.

**Result first.** The rounded tip is not a planform shape. It is a semi-elliptical *thickness* cap that sticks out past `y = halfSpan` by `k × local half-thickness`. It meets the wing surface tangentially at the tip edge and pinches to a point at the LE and at the sharp TE (Verified, §1.2). The mesher has only y-plane stations and a flat cap. Its station planes meet the curved cap edge-on near the tip edge. Sliced by those planes, the cap section shrinks toward the LE and TE faster than the station step. The source comments record that this kind of between-station slide tilts cells by 63 to 89° (§1.3). So the cap cannot be added as one more outline. It needs a new block (Option A) or a stated substitution (Option B).

**Recommendation:**
1. **Ship B first.** B is the **open-tip twin**. A rounded wing's 3D run meshes and solves the same accepted wing with `tip open`. The twin comes from the existing `FoilSource.PatchTipCap`. The run names the substitution, and its record carries a bound on the error that the substitution causes.
2. **Then build A behind a spike.** A is a **collar-and-lid cap block** that keeps the flat-tip topology. A0 is a mesh-only spike with falsifiable go/no-go triggers. Any rounded wing that trips a trigger keeps routing to B. It is never refused.
3. **Hashes do not move.** No node of any flat-tip mesh moves. `StructuredWingMesh.Revision` stays at 4. The 10 node pins and the 14 pinned mesh hashes stay bit-identical (§4).

---

## 1. Diagnosis

### 1.1 Where the refusal is, and what it refuses (Verified)

| Fact | Evidence |
|---|---|
| `Build` reads the tip mode and refuses anything but `open`: `throw new ContractError("CFD-MESH-TIP", "The structured wing mesh closes a flat (open) tip; this wing's tip is '{tipMode}'.")` | `StructuredWingMesh.cs:326-328` |
| A second `CFD-MESH-TIP` refuses a zero tip chord | `StructuredWingMesh.cs:338` |
| The tip mode is a string from the accepted definition, `"open"` or `"rounded"`; there is no `TipKind` type | `Placement.cs:375-381`; `FoilSource.cs:341-344` (`Guard.Require(tipMode is "open" or "rounded")`) |
| `tip rounded <k>` carries a cap ratio `k` in `[0.25, 2.0]`, default `1.0`; a rounded tip needs FoilDSL 4.2 | `TipCapMath.cs:13-15`; `FoilSource.cs:345-348, 1943-1947` (`EnsureHeader42`) |
| The Analysis substrate fails the mesh step on `CFD-MESH-TIP` | `src/CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs:273` |

**Drift from the delegation contract, surfaced and not silently followed:**
- **D-1.** The contract says "`TipKind != Flat`". The real guard is `tipMode != "open"` (`StructuredWingMesh.cs:327`).
- **D-2.** The contract's Option B, "`eta_trim` at a finite minimum chord `c_min`", assumes the planform chord runs to zero at the tip. It does not. A planform *Round tip* is a corner blend whose flat tip edge is held at or above `TipChord.MinimumMeters`, and `TipCornerMath.cs:120` throws when it falls below that. The thickness cap protrudes *outboard* of `y = halfSpan` (`Placement.cs:329-333`), so there is no span station inside the wing at which to trim. §3 redefines B as a trim that applies to this geometry.
- **D-3.** The contract names `CfdCaseModels.cs`. That file does not exist. The mesh hash is `TypedCaseModel.ComputeMeshHash` (`src/CfdWorkbench.Core/CfdRun/TypedCaseModel.cs:170-205`).
- **D-4.** `MeshHashInvarianceTests.cs` is in `tests/CfdWorkbench.Analysis.Tests/`, not in the Core tests.

Planform corner rounding (`sharp` / `radius` / `round`) stays an open tip and passes `StructuredWingMesh.cs:327`. Whether such wings pass the gate is **unmeasured** and out of scope here (§9 N-1).

### 1.2 The cap geometry (Verified from code, consequences derived)

`TipCapMath.EvaluateCapPoint` (`TipCapMath.cs:41-55`) puts each chord station's cap point at:

```
P(x, θ) = m(x) + cos θ · h⃗(x)              (x–z; m: mid-point of the upper/lower pair, h⃗: half the pair vector)
y(x, θ) = y_tip + k · |h⃗(x)| · sin θ        θ ∈ [0, π]; θ = 0 upper surface, θ = π lower
```

The same kernel serves Placement, the STL/3MF/STEP/3DM exports and the display (`TipCapMath.cs:3-8`; one authority, ADR-0010). The staged STL includes the cap (`StlExport.cs:171-209`). The consequences:

1. **Tangent to the wing at the tip edge.** `∂P/∂θ` at `θ = 0` is `(0, k|h⃗|, 0)`, which points spanwise. The cap's wall normal there lies in the x–z plane, the same as the wing's. At the apex (`θ = π/2`) the normal is `+y`. Across the cap, the wall normal turns 90°. *(Verified derivation.)* So the sharp tip edge, the cause of `FR-064`/`FR-068`/`FR-077` (singular edge shear, `StructuredWingMesh.cs:215-234`), is not on a rounded wing. **Inferred:** the tip-edge and LE-corner layer thinning may not be needed on the cap. A0 measures this; nothing is removed on belief.
2. **Pinched at the LE and the TE.** `|h⃗| → 0` at both ends of the chord, so every iso-θ curve passes through the LE point and the TE point, and the protrusion there is 0. The structured route needs a sharp TE for its wake cut (`StructuredWingMesh.cs:37-45, 398`), so the cap closes to a point at the TE. *(Verified.)*
3. **Size.** The largest protrusion is `0.5 · k · c_tip · (t/c)_tip` (`TipCapMath.cs:27-34`). The example's tip half-thickness is 7 mm (`StructuredWingMesh.cs:247`), so its cap sticks out 1.75 to 14 mm for `k = 0.25` to `2.0`. Compare: the first wall cell is 1.4 µm, the tip station step 20 µm (`StructuredWingMesh.cs:212`), and the R5 bounding-box limit 0.3 mm (`MeshGateEvaluator.cs:84`).
4. **Bounds.** Placement already widens `maxY` by the protrusion for a rounded wing (`Placement.cs:329-333`). That value feeds the mesh hash `bounds` (`TypedCaseModel.cs:188-193`).

### 1.3 Why the current topology cannot take the cap (Verified mechanics; Inferred failure)

The mesh is built as follows (Verified):
- Every station is a plane `y = const` (`StructuredWingMesh.cs:41-43`).
- The wing has stations `0..kTip` (`:357-362`). Past the tip, `BeyondStations` grows from the quantum `hB` with `CapFineLayers = 14` at `CapFineGrowth = 1.05` (`:240-241, 1551-1569`).
- C-grid columns run from the root symmetry plane to the lateral far field. Their `j = 0` side is the `wing` wall below `kTip` and borders the core from `kTip` out (`:852-854`).
- Core columns start at `kTip` (`:727`). Their bottom polygon at `kTip` *is* the flat cap, written to the `wing` patch (`:889`). Their cap-normal layers are the beyond-tip stations, so the flat cap is orthogonal by construction.
- The TE line and the nose pole are merged by union-find (`:398-408`). The TE fan is written as one polygonal prism (`:757-765`).

Three ways of putting the cap into this structure fail:

| Attempt | What breaks | Evidence |
|---|---|---|
| **Lift the cap face.** Move the core's `kTip` nodes up to the cap as a height field `y = y_tip + k·sqrt(h² − ζ²)` | The height field's slope is infinite at the edge (`ζ → ±h`). The first core cells there have the cap as their bottom and a `+y` step as their height, so they shear flat against the wall: non-orthogonality → 90° and zero wall-normal thickness. | Inferred from the cap formula, §1.2 item 1 |
| **Plane lens stations.** Cap stations past `kTip` whose wall outline is the plane section of the cap, `h'(x) = sqrt(h² − d²)` | The section exists only where `h(x) > d`, so the wall nodes slide chordwise toward mid-chord between stations. Near the TE (wedge half-angle about 6°) a 0.5 mm station step slides a node about 5 mm. The source records slides far smaller than that tilting cells 63 to 89°. | `StructuredWingMesh.cs:519-523, 552-553, 605-607` (measured tilts in comments); slide size Inferred |
| **Mesh the open tip and stage the rounded STL** | R5 compares the meshed wing with the staged STL: bounding box within 0.3 mm and area within 1 %. The cap's 1.75 to 14 mm protrusion fails the box check. | `MeshGateEvaluator.cs:83-84, 177-187`; `StlExport.cs:171-209` |

### 1.4 The gate the cap must pass (Verified)

`MeshGateEvaluator.cs:58-82`:

| Check | Limit |
|---|---|
| Non-orthogonality | ≤ 70° |
| Internal skewness | < 4.0 |
| Boundary skewness | < 20 |
| OpenFOAM determinant | ≥ 0.001 |
| Structured determinant | local ≥ 0.15, bulk ≥ 0.30 |
| Layer expansion | ≤ 1.2 |
| Layer coverage | 10-layer coverage 100 %, 20-layer coverage ≥ 95 % |
| Minimum face weight | ≥ 0.05 |
| R5 | area 1 %, box 0.3 mm |
| y+ wall-resolved | p95 ≤ 1.0, max ≤ 2.0 |
| y+ `SpaldingAllYPlus` | p95 ≤ 2.0, max ≤ 3.5 |

Aspect ratio < 1000 is checkMesh's limit (`StructuredWingMesh.cs:49, 205-209`). The harness reproduces these limits in process (`StructuredWingMeshTests.cs:274-290` `Quality`, which calls `Limits` at `:298`).

---

## 2. Responsibility, surface list (E7), and data shapes

### 2.1 Responsibility

A wing whose accepted source says `tip rounded <k>` gets a 3D run that passes the mesh gate. Either the mesh closes the true cap (A), or the run solves the open-tip twin and says so, with an error bound (B). It is never silently either one. The flat-tip path stays byte-for-byte as it is.

### 2.2 Change-surface list (E7)

| # | Surface | B: open-tip twin | A: collar + lid |
|---|---|---|---|
| S1 | Geometry authority | none: reuse `FoilSource.PatchTipCap(source, "open")` (`FoilSource.cs:341`) | none: reuse `TipCapMath.EvaluateCapPoint` (`TipCapMath.cs:41`) |
| S2 | Mesher `StructuredWingMesh.cs` | none (it receives the twin, an open tip) | `Build`: a `rounded` branch replaces the `:327` throw; a collar station range `kTip..kCap`; `start[c] = kCap` for core columns (`:727`); `Neighbour` `a >= kTip` → `a >= kCap` (`:854`); the core-node test `s >= kTip` → `s >= kCap` (`:699, :834`); `kCap` forced in the nested station sets (`:782`); a lid map on core nodes; new `Options` fields `CollarStations`, `LidMaxSlopeDegrees`. Every change is gated on the rounded branch. |
| S3 | Routing (pure) | `TipClosureRule.For(source, h, options)` → `AsAuthored` or `OpenTwin(reason)`; B ships returning `OpenTwin("cap block not built")` | the same predicate returns `AsAuthored` once A0 passes, and `OpenTwin(trigger)` for a wing that trips a §6 trigger |
| S4 | Case model `TypedCaseModel.cs` | none to the hash: the twin's own `surfaceHash` and `bounds` | `MeshManifest`: an extra key `tipClosure: { kind: "rounded", ratio: k, blockRevision: 1 }` **only** for a rounded mesh, as `mesherRevision` is added only when > 1 (`TypedCaseModel.cs:290`) |
| S5 | Staging (`CfdCasePipelineService`, `StudioSolvePlan`, `cfd-run`) | stage the twin's bytes: the STL, the mesh and R5 all read the **same** twin | none beyond S3 |
| S6 | Run record (append-only) | new fields `meshedTip: "open-twin"`, `requestedSurfaceHash`, `tipCapRatio` | `meshedTip: "as-authored"` |
| S7 | Wire (`cfd-run` JSON, Studio console) | the same three fields | the same |
| S8 | Projection and UI copy | a basis row "Tip cap: not meshed — this run solves the same wing with a flat tip; expected effect on Cl and Cd up to ±X %", with X from §3.2. New COPY id; it sits beside the existing COPY-941 `RoundedTipCapNotice` (`Labels.cs:24`) | a basis row "Tip cap: meshed (rounded, ratio k)" |
| S9 | Compute reader (harvester, Compare) | Compare marks a twin run against an as-authored run as different geometry (no delta without a note) | none |
| S10 | Tests | see §7 | see §7 |

### 2.3 Data shapes (DM1–DM18; pure Core value objects, zero I/O)

- **Aggregate:** none new. The run record stays the aggregate. One row is exactly one solve of one staged geometry.
- **Value objects:**
  - `TipClosure`: `AsAuthored` | `OpenTwin(string Reason)`.
  - `RoundedCapPlan`: `Ratio`, `CollarStations Nc`, `ThetaStar`, `LidMaxSlopeDegrees`, `BlockRevision`. Immutable records in `CfdWorkbench.Core.CfdRun`.
- **History rule:** run records are append-only facts, so `meshedTip` is fixed at write time and never rewritten. A twin run stays a twin run after A ships.
- **Derive, don't store:** the twin's bytes are derived (`PatchTipCap`) and not stored. `requestedSurfaceHash` *is* stored: it is the identity link to the wing the user asked about, and it cannot be recovered from the twin. `ThetaStar` is derived from `k` (§3.1) and not configured.
- **Measures:** the Cl/Cd bound is non-additive and per run.

---

## 3. Candidate topologies

### 3.1 Option A — collar-and-lid cap block (a conforming O-C wrap)

**Idea.** The cap's wall normal turns from in-plane (edge) to `+y` (apex). So the cap is split at a parameter angle `θ*` into two parts:
- a **collar** (`θ ∈ [0, θ*] ∪ [π−θ*, π]`), meshed by the existing C-grid with its wall-normal `j` lines;
- a **lid** (`θ ∈ [θ*, π−θ*]`), meshed by the existing core with its station-normal layers.

Each part's layers stay within a bounded angle of its own wall normal. The topology is the flat-tip topology with the core start moved from `kTip` to `kCap = kTip + Nc`.

1. **Collar stations** `kTip < k ≤ kCap`:
   - Station `k` is the iso-θ surface `θ_k = θ* · g(k / Nc)` near the wall. The wall node of pair `t` is at `P(x_t, θ_k)` (S1 kernel).
   - The station blends to the plane `y = y_tip + δ_k` over the C-grid's layer stack, through the same `SmoothStep` blend family the mesher already uses (`StructuredWingMesh.cs:1683`).
   - The C-grid `j` lines leave along the cap normal. That normal is in-plane at `θ = 0` and tilts by `θ_k` toward `+y`.
   - The C-grid `j = 0` side faces for `a < kCap` are `wing` wall (`Neighbour` returns −1 below `kCap`).
2. **LE and TE pinch.** There every `P(x, θ_k)` is the same point. The collar's TE and LE lines are merged across collar stations with the same union-find. The cells there are written as degenerate-edge prisms through `Dedupe` (`StructuredWingMesh.cs:951`). This follows the TE fan (`:757-765`) and the nose pole (`:402-408`).
3. **Lid** at `kCap`:
   - The existing core construction (`TipSeams`, `CoreLine`, `PoleFanLeArc`) runs on the *thinned* outline, half-thickness `|h⃗| cos θ*` about the mean line. Nothing new is written for it.
   - Each core node is lifted by the cap's height field `y = y_tip + k·sqrt(|h⃗|² − ζ²)`, with `|ζ| ≤ |h⃗| cos θ*`. There the slope is bounded by `k·cot θ*` *(derived)*.
   - `θ* = atan(k / tan(LidMaxSlope))`. With `LidMaxSlope = 35°`: `θ* ≈ 19.7°`, `55°` and `70.7°` for `k = 0.25`, `1`, `2`. So the lid's normal stays within 35° of the station direction.
   - Beyond `kCap` the lift decays with distance (`SmoothStep` over a span of order the protrusion), and the stations return to planes before `MorphRamp` acts.
4. **Unchanged:** the wing region `k < kTip`, the far field, the wake, coarsening (`:729-807`) and the patches (`wing`, `symmetry`, `farfield`).

**Risks (Inferred; A0 measures each one):**
- **A-R1.** Near the LE and TE the collar's span extent `k|h⃗|Δθ` falls toward 0 while the chordwise cells stay at 0.1 to 0.4 mm. That gives high aspect ratio and possibly low determinants next to the pinch. It scales as `1/(t/c)`, so thin 8–9 % tips are the worst case.
- **A-R2.** At the TE, the merged collar prisms sit beside the wake cut. The wake-junction weights already sit near 0.05 (`StructuredWingMesh.cs:443-444`).
- **A-R3.** Between `kCap` and the planes, the lid lift decays across stations, which repeats the "neighbours change by different factors" tilt (`:519-523`).
- **A-R4.** The nose pole sits at the lid's LE, where the outline thins by `cos θ*`. Pole non-orthogonality is already FR-083's family (b).

### 3.2 Option B — the open-tip twin (a stated trim rule)

**Rule.** For a source whose tip is `rounded`, the 3D run stages `PatchTipCap(source, "open")`. That is the same accepted planform, sections, twist and corners, with the cap removed at `y = halfSpan`.
- The mesh, the STL and R5 all read the twin, so the gate is honest about what it judged.
- The twin's `surfaceHash` and `bounds` are its own, so its mesh hash is the open wing's (§4).
- The record names the substitution (S6), and the UI says it (S8).

**Error bound (Inferred, model stated).** The cap adds planform area `A_cap = k · ∫|h⃗| dx = k · A_sec / 2`, which follows exactly from §1.2. It adds span at most `k · h_max`.
- Model: lifting-line scaling at fixed angle, `|ΔCl|/Cl ≤ 2·A_cap/S` and `|ΔCd|/Cd ≤ 3·A_cap/S`. The 3 covers induced drag plus added wetted area. These factors are a conservative modelling choice, not a measurement.
- Illustration: a constant 120 mm chord, `t/c = 0.117`, 450 mm half-span (the survey's half-span; the example's own half-span was not read). `A_sec ≈ 0.685·t·c = 1.15e-3 m²` (NACA-like area factor, Inferred), `S = 0.054 m²`, so `A_cap/S ≈ 1.07 %·k`.
- Bound: **|ΔCl| ≲ 2.1 %·k and |ΔCd| ≲ 3.2 %·k**, which is 6.4 % in Cd at `k = 2`. That is the same order as the FR-074 grid uncertainty (Cd ±3.7 % at assumed order 2, cited from the FR-074 record, not re-read here).
- So **B is not negligible at large `k`**, and the label must carry the number.
- The paired run in §6.3 falsifies or calibrates this bound.

**Where B sits on the ladder:** reuse. It adds no new geometry authority and no mesher change. Its whole cost is staging, the record and copy.

### 3.3 Trade-off (Patterns Expert vs Simplifier, CFD and Geometry lenses)

| Criterion | A: collar + lid | B: open-tip twin |
|---|---|---|
| Fidelity | true cap; cap drag and the vortex position are resolved (Inferred) | cap absent; bounded error ≤ 2–3 %·k (Inferred, §3.2) |
| Gate risk | high: A-R1–R4 sit in the tip zone where FR-083 already fails 12 of 32 flat wings (`docs/backlog/forensic-review-rev2.md:110`) | none new: the twin is a flat-tip wing, so FR-083's pass rate applies unchanged |
| Build cost | large: the collar, the pinch merge, the lid lift, decay, and a new pin set | small: one routing predicate, staging, three record fields, one COPY row |
| Hash invariance | holds if every change is gated on the rounded branch (§4) | holds by construction: the mesher is untouched |
| Pattern | structured multiblock O-C wrap; degenerate-edge (pole) collapse; algebraic blending | proxy geometry with a stated substitution; specification (pure predicate) routing |
| Simplifier verdict | justified only by measured need: someone must need cap-resolved Cl/Cd beyond the B bound | the smallest correct thing that meets FR-078's "or a stated rule" |

**Recommended architecture.**
1. **B ships as Increment 1.** It meets FR-078 through the "stated rule" route: a rounded-tip wing's run passes the gate, and the run says it solved the twin.
2. **A is the target meshing architecture for the true cap.** It is built only through spike A0 (§6.1).
3. **Routing is per wing.** A becomes the default only for the wings where A0's matrix passes. Any wing that trips a §6.2 trigger keeps `OpenTwin(trigger)`. FR-078's "never a refusal" holds either way.
4. **Order.** A follows W2-M2 (`design-adaptive-structured-wing-spacing`). A's collar and lid parameters belong in that slice's per-wing `WingSpacingPlan`, not in new `ForWing` constants. **assume:** W2-M2 lands before A1. Confirmed by: the join order in `docs/coordination/`. If false: A1 adds its fields to `Options` and migrates them into the plan later.

---

## 4. Hash-invariance contract (Ruling 347 item 9)

1. **No flat-tip node moves.** Every A change sits behind `tipMode == "rounded"`. For an open tip, `Build` runs exactly today's statements in today's order. Floating-point evaluation order must be identical, so code is added only in new branches; no shared expression is refactored.
2. **No revision bump.** This follows the stated rule at `StructuredWingMesh.cs:59-66`: a change that moves no node of an existing mesh is not a revision.
3. **Pins stay identical.**
   - The 10 `NodePins` are `example`, `example thin`, `example refined 1.15`, `example refined 1.3225`, `swept tapered dihedral`, `long root`, `thin section`, `long root thin`, `example thinner` and `long root thinner` (`StructuredWingMeshTests.cs:259-272`). Their points, faces, cells and coordinate sums stay within the existing `1e-10 · Squares` tolerance (`:284`).
   - The 14 pinned `MeshHash` cases stay bit-identical (`MeshHashInvarianceTests.cs:87-100`, checked by `CheckedCases`, `:114-123`).
4. **The manifest is extended, not changed.** The `tipClosure` key is added only for a rounded mesh (S4). That is the same pattern as the conditional `mesherRevision` (`TypedCaseModel.cs:290`), so no open-tip manifest gains a key.
5. **B twin hashes.** A twin's mesh hash is computed from the twin's own source and bounds. It is the hash of that open wing, so a twin run and a run of the open wing share a mesh: correct, because they are one mesh. Provenance (`requestedSurfaceHash`) goes in the record, never in the hash.
6. **A's own revisions.** Any later change that moves a rounded-mesh node bumps `tipClosure.blockRevision`, not `StructuredWingMesh.Revision`. Rounded pins get their own entries (`"example rounded k1"`, …) in `NodePins`.

**Compatibility with the wall law and spacing (Verified signatures):**
- `FirstLayerHeightFor(speed, nu, alpha)` and `RequiresSpaldingWallLaw(speed, nu, alpha)` take no geometry (`StructuredWingMesh.cs:89, 110`). A rounded wing therefore gets the same 1.40 / 1.25 / 1.15 µm height and the same `WallResolved` / `SpaldingAllYPlus` treatment as its open twin at the same operating point.
- Sizing is capped at 1.15 µm (`Heights`, `:122-123`; Ruling 363 §2.3). 1.00 µm is not an operating height (`FinestFirstLayerHeightMeters`, `:125`), so A0's matrix stops at 1.15.
- The y+ gates (1.0/2.0 or 2.0/3.5) apply to the whole `wing` patch, cap included.

---

## 5. Patterns, errors, failure modes, security, privacy

**Error model.**
- `CFD-MESH-TIP` stays the code for the zero-chord case (`:338`).
- The rounded branch never throws `CFD-MESH-TIP`. It either meshes (A) or is routed to the twin (B) before `Build`.
- A rounded mesh that fails the gate is `CFD-MESH-FAILED` as for every route. Its record names the region (`collar`, `lid`, `pinch`) (IO1).
- **Concurrency:** none. `Build` stays pure and synchronous with cancellation (`StructuredWingMesh.cs:319-320`).

### Failure-mode analysis

| Mode | Disposition | Test |
|---|---|---|
| B: the twin is staged for the mesh but the rounded STL is staged for R5 | one staged byte array feeds the STL, the mesh and the hash | Analysis check: a twin run's R5 box equals the open wing's |
| B: a twin run is read as the rounded wing's CFD result | `meshedTip` in the record, the basis row (S8), Compare refuses a silent delta (S9) | projection check on the COPY row; Compare check |
| B: a twin label hides a large error at `k = 2` | the label carries the §3.2 number, scaled by `k` | unit check of the bound vs `k` |
| A: a flat-tip node moves | rounded-only branches; 10 pins + 14 hashes | existing pins, unchanged |
| A: collar cells at the pinch fall below the determinant or face-weight limits | pinch merge into prisms; trigger T2 routes the wing to B | A0 matrix |
| A: thin (8–9 %) tips exceed aspect 1000 in the collar | trigger T1 per wing | A0 `thin section rounded` row |
| A: the lid lift decay tilts cells | decay span ≥ protrusion; trigger T1 (non-orthogonality) | A0 matrix |
| Routing predicate disagrees with the mesh (says A, the mesh fails) | the predicate is the A0 matrix's measured envelope; outside it, B | survey over 32 rounded wings (§6.1) |

### Adversarial analysis (STRIDE-lite)

| Boundary | Threat | Disposition |
|---|---|---|
| Accepted source → mesher | Tampering: a crafted `k` out of range | already refused at parse (`FoilSource.cs:1947`, `DSL-UNIT`); no new input surface |
| Twin bytes → staging | Repudiation: a run that does not say which geometry it solved | `requestedSurfaceHash` + `meshedTip` in the append-only record |

No trust boundary, secret or identity is touched.

### Privacy analysis (LINDDUN-lite)

N/A. Geometry and numbers only, and no personal data. The record fields are hashes of the user's own wing, kept locally.

---

## 6. Verification and proof plan (falsifiable)

### 6.1 Spike A0 (mesh only, Core harness, then WSL `checkMesh` on a subset)

The matrix is 6 rounded variants × 3 heights (1.40, 1.25, 1.15 µm) = 18 meshes. Each is checked by `Limits` (`StructuredWingMeshTests.cs`) and by the R5 comparison with its own rounded STL.

| Variant | Source |
|---|---|
| `example` rounded `k = 0.25` | example + `PatchTipCap(…, "rounded", 0.25)` |
| `example` rounded `k = 1.0` | default ratio |
| `example` rounded `k = 2.0` | largest ratio |
| `long root` (tapered) rounded `k = 1` | `Wing(200, 100, 60, 0, 0.12)` (`StructuredWingMeshTests.cs:25`) |
| `swept tapered dihedral` rounded `k = 1` | `Wing(120, 72, 80, -24, 0.12)` (`:24`) |
| `thin section` rounded `k = 1` (9 %) | `Wing(150, 70, 40, -15, 0.09)` (`:26`) |

Then the seed-82 32-wing survey (`MeshSurvey.Wings`), rounded at `k = 1`, at 1.40 µm, for the routing envelope.

**Instrumentation (IO1):** worst value and location per check, split by region (`collar`, `lid`, `pinch`, `wing`, `far`). Plus `ThetaStar`, `Nc`, the smallest collar span extent and the largest lid slope, emitted the way the `PoleFan` survey fields are (`StructuredWingMeshData.PoleFan`, `StructuredWingMesh.cs:29-31`).

### 6.2 Triggers (pre-registered; any one routes the wing to B)

| Id | Trigger (on any face or cell of the rounded mesh at any matrix height) |
|---|---|
| T1 | non-orthogonality > 70°, or aspect ≥ 1000 |
| T2 | internal skewness ≥ 4.0, or min face weight < 0.05, or structured local determinant < 0.15 |
| T3 | any cap face with fewer than 10 prism layers, or layer expansion > 1.2 |
| T4 | R5 area > 1 % or box > 0.3 mm against the rounded STL |
| T5 | a flat-tip pin or hash moves (this one is a defect, not a routing case: it stops A) |

**Go and stop rules:**
- **A1 is go** only if the `example k=1`, `long root` and `swept tapered dihedral` rows pass at all three heights within **two tuning iterations**.
- **Otherwise A stops.** B stays FR-078's resolution, and A returns to the Owner with the measured worst faces.
- **Thin tips.** If only the `thin section` row trips T1 or T2, A ships with `t/c < 0.10` routed to B, and the predicate states that limit.

### 6.3 Paired live validation run (after A1; 16 ranks; one pair)

**Pair:** `example` rounded `k = 1` (as authored) vs its open twin, at 18 kn, 3°, salt water at 15 °C. That point's open mesh hash is pinned (`MeshHashInvarianceTests.cs:100`), so it is 1.40 µm and `WallResolved` (Verified, `StructuredWingMesh.cs:113-116`).
- **Single variable:** the cap.
- **Pass for A:** the rounded run passes the gate with y+ and is Converged.
- **Calibrating B:**
  - The measured `ΔCl`, `ΔCd` must be inside **2×** the §3.2 bound at `k = 1` (|ΔCl| ≤ 4.2 %, |ΔCd| ≤ 6.4 %).
  - Outside that, B's label is falsified and its number is replaced by the measured one scaled by `k`, with a note.
  - Before A1, B's number stays labelled "modelled, not measured".
- The run respects the `FR-073` `SOLVER-BUSY` guard. One solve at a time.

### 6.4 Increment 1 (B) proof (no solve needed)

1. A Core check: `TipClosureRule.For` on a rounded source returns `OpenTwin`, and the twin parses as `tip open` with the same planform hash inputs apart from the tip.
2. An Analysis check: a rounded wing's staged STL, mesh and R5 all read the twin.
3. A projection check: the basis row text and its COPY id.
4. A record round-trip check of `meshedTip`, `requestedSurfaceHash` and `tipCapRatio`.
5. The existing 10 pins and 14 hashes, unchanged.

---

## 7. Test plan (Testing Strategy directives)

| Directive | Test | Where |
|---|---|---|
| Red first (B) | a rounded source through `cfd-run` today fails `CFD-MESH-TIP`; after B it stages the twin and names it | `tests/CfdWorkbench.Analysis.Tests` (new check) |
| Characterization / golden master | 10 `NodePins` + 14 `MeshHash` cases unchanged | `StructuredWingMeshTests.cs:259-286`; `MeshHashInvarianceTests.cs:87-123` |
| Contract | `meshedTip` in the record and the CLI JSON; the `tipClosure` manifest key only for rounded | Analysis + Core checks |
| Property | for every `k` in `[0.25, 2]`, the B bound is monotone in `k` and the twin's `maxY` equals the open wing's | Core check |
| Mesh quality (A) | 18-mesh A0 matrix through `Limits`, with new `NodePins` rows for each passing rounded variant | `StructuredWingMeshTests.cs` (`Quality` with rounded sources) |
| Refusal test change | no test pins `CFD-MESH-TIP` today (Verified: grep of `tests/CfdWorkbench.Core.Tests` and `tests/CfdWorkbench.Analysis.Tests` at `a7fd4106`), so the red test is new: "rounded routes, zero chord still refuses" | `StructuredWingMeshTests.cs` (new check) |
| Validation | one paired 16-rank solve (§6.3) | `docs/proof/fr078-rounded-tip/` (note + script) |

---

## 8. Decision requests (DI6)

| # | Question | Needed for | Recommendation |
|---|---|---|---|
| Q1 | May an open-twin run appear in the rounded wing's run history, with the basis row, rather than being refused? | Increment 1 (S6–S9) | **Yes**: attach it to the requested revision via `requestedSurfaceHash`, labelled and never counted as the rounded wing's verified CFD |
| Q2 | Build A at all, or stop at B? | A0 | **Spike A0 only.** Commit to A1 only on the §6.2 go rule. |
| Q3 | A's `k` coverage | A1 routing | the full `[0.25, 2.0]`; trips route to B per wing |
| Q4 | The B label's number before the paired run | S8 copy | show the modelled bound with "modelled, not measured" |

---

## 9. Adversarial self-review (Patterns Expert vs Simplifier; CFD and Geometry lenses)

| # | Lens | Finding | Disposition |
|---|---|---|---|
| R-1 | Simplifier | A is a large build for a P2 item while 12 of 32 flat wings still fail (FR-083). | **Accepted.** B ships first; A sits behind A0 with a stop rule. |
| R-2 | Patterns Expert | "Trim" as worded (`eta_trim`, `c_min`) does not match the geometry (D-2). Naming the substitution as a proxy geometry made from the existing patcher is the standard idiom. | **Accepted.** B is redefined as the open-tip twin (§3.2). |
| R-3 | Geometry lens | A second cap evaluator in the mesher would be a second geometry authority (ADR-0010). | **Accepted.** A calls `TipCapMath.EvaluateCapPoint` only. The lid height field is that formula solved for `θ`, and a unit check compares it with `EvaluateCapPoint` at sampled points. |
| R-4 | Geometry lens | `h⃗` can have an x-component (`EvaluateCapPoint` uses `hx`), so a chord station's cap ellipse may lean in x–z. | **Open.** **assume:** the lid map uses the node's pair index `t`, not its x, so the lean is carried exactly. Confirmed by: the R-3 unit check. If false: the lid map interpolates the pair vector. |
| R-5 | CFD lens | B's error bound is a model, not a measurement, and it is the same size as the grid uncertainty. | **Accepted.** It is labelled modelled and falsified by §6.3 (2× band). |
| R-6 | CFD lens | Without the sharp edge, the FR-068/FR-077 tip thinning may be needless on the cap, or harmful there. | **Open.** A0 keeps it (no change on belief) and reports y+ on the cap by region. Removing it is a later, measured change. |
| R-7 | Test Architect | "Passes the gate" for B judges the twin, not the rounded wing. | **Accepted.** That is why S6 and S8 exist. FR-078's done-when is met through the "stated rule" route, which the backlog row allows. |
| R-8 | Patterns Expert | A must not repeat the hard switches the mesher's comments warn against (`:575-585`, `:678-680`). | **Accepted.** Every A blend uses `SmoothStep` and is continuous in `k` and in station. |
| R-9 | Simplifier | A strategy interface (`ITipClosure`) for two closures is speculative. | **Accepted.** One pure predicate plus one private branch in `Build`. |
| N-1 | Scope | Do planform-rounded (`radius` / `round`) open-tip wings pass the gate? | **Out of scope; a finding.** They are not refused by `:327`, and the gate has not been measured on them. Proposed as a new backlog row at join. |

### Status table (definition of done)

| Item | State |
|---|---|
| Data model settled first (aggregate, grain, history, derive-don't-store) | met (§2.3) |
| E7 surface list | met (§2.2) |
| Contracts consumed, read first-hand | met: `TipCapMath`, `PatchTipCap`, `MeshGateEvaluator`, `TypedCaseModel` hash |
| Patterns named, past Patterns Expert and Simplifier | met (§3.3, §9) |
| Failure modes, STRIDE-lite, LINDDUN-lite | met (§5) |
| Telemetry | met (§6.1 IO1 fields, S6 record) |
| Test plan with every triggered directive | met (§7) |
| Hard vetoes cleared by someone other than the author | **not met**: CFD and geometry lens review and an Owner ruling on Q1–Q4 are pending |
| Index, audit entry, change-log entry, docs-index sync | **deferred to the join** (delegation contract: owned paths are this file and its HTML only) |
