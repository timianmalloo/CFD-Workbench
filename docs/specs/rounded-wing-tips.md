---
id: spec-rounded-wing-tips
title: "Rounded Wing Tips — Corner Points, G2 Corner Radii, Round Tip & Optional 3D Tip Cap"
type: spec
status: proposed
owner: "@timianmalloo"
phase: specification (revision 2 — FoilDSL 4.3 expand-only amendment + CAD / Notebook / Analysis / Export contract)
tags: [foildsl, geometry, wingtip, planform, fillet, blend, g2, radius, cad, notebook, export, analysis, spec]
links:
  - { to: spec-foildsl, rel: refines }
  - { to: spec-cfd-workbench-v1, rel: refines }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: investigation-rounded-tip-not-applied, rel: relates-to }
  - { to: design-language, rel: depends-on }
  - { to: kb-hw-parametric-curves-lofts-and-surfaces, rel: depends-on }
  - { to: kb-hw-marine-and-board-cad-tooling, rel: depends-on }
review-by: "2027-05-30"
summary: >-
  Revision 2 (2026-11-30, operator decisions). The leading and trailing edges end at sharp corner points that the
  designer drags like any control point. A corner radius per edge rounds each corner with a smooth G2 blend
  (no curvature step where it meets the edge or the tip edge); the radius is the tightest radius in the blend and
  0 means sharp. "Round tip" sizes both radii so the blends nearly meet, leaving exactly the minimum tip chord as a
  short flat (Ruling 93 kept). The blend is derived, never stored; the file keeps corner points and radii. The
  Notebook's tip radii now reach the geometry. The optional 3D tip cap (FoilDSL 4.2) is unchanged.
---

# Rounded Wing Tips — Specification (revision 2)

> [!IMPORTANT]
> **What changed from revision 1 (2026-11-27), and why.** Revision 1 rounded the tip by bending the end of each edge
> curve (a "vertical tip tangent", FoilDSL 4.2). In use (investigation `rounded-tip-not-applied`, 2026-11-30):
> - The corner disappeared. The edge curve's end became the tangent point, not a point the designer could grab.
> - The radius was the curve's end curvature. It was set by a handle on the tip line, and the bend spread over the whole last span.
> - The radius row was read-only until a separate "tip tangent: Vertical (G1)" choice was made. The operator could not find how to set it.
> - The Notebook accepted tip radii from the model and dropped them.
>
> On 2026-11-30 the operator chose:
> 1. **The corner-point + radius model**, as in Rhino's fillet.
> 2. **A smooth G2 blend**, not a circular arc.
> 3. **Option A for the round tip:** keep the minimum tip chord (Ruling 93) as a short flat between the two blends.
>
> Revision 1's vertical tip tangent stays readable (4.2 files open unchanged), but new edits never create it. Revision 1's 3D tip cap (`tip rounded [ratio]`) is kept as specified there. Its contract is restated briefly in A5.4 and the full text is in git history (`docs/specs/rounded-wing-tips.md` at `1ad3ed79`).

## Part A — Functional specification

### A1. Problem (solution-independent)

Hydrofoil wings rarely end in a square corner where each edge meets the tip. Designers round the corners: a small radius on the trailing edge for strength and safety, a larger one on the leading edge for a clean tip. Some designs round the whole tip.

The designer thinks in two independent things:
- **Where the tip corner is:** tip chord and sweep, the point the edge would reach if it were sharp.
- **How much the corner is rounded:** a radius.

Changing one must not change the other. That is how CAD tools that boat and board designers know (Rhino's fillet, Shape3d's outline tools) present it.

Today (FoilDSL 4.0–4.2) the designer either has a sharp corner, or reshapes the edge curve itself to bend into the tip (4.2). The 4.2 way loses the corner as a handle and couples the radius to the edge's control points.

### A2. Users & jobs-to-be-done

- **Hydrofoil CAD designer / shaper** (Area 2 CAD, including candidates handed off from Setup or the AI-Guided Design Notebook).
  - *"Put the tip corners where I want them, then round each corner by a radius I can read and type, and see the outline stay smooth."*
- **Notebook user.**
  - *"Ask for a rounded tip with a radius and get exactly that in CAD."*

### A3. Core scenario (worked example)

The wing has span 915 mm (half span 457.5 mm), root chord 112.4 mm, and minimum tip chord `max(5 mm, 2 % × 112.4 mm) = 5.0 mm`. The tip corners are at LE 26.0 mm and TE 86.0 mm aft of the root LE, giving a corner chord of 60.0 mm.

1. **Opening state.** In CAD, plan view. Corner shape: Sharp. The Tip group shows LE corner radius `0 mm`, TE corner radius `0 mm`, corner chord `60.0 mm` and flat tip edge `60.0 mm`.
2. **Round the corners.** The designer types LE corner radius `18` and presses Return.
   - Corner shape becomes "Rounded corners".
   - The plan view shows a smooth blend from the leading edge into the tip edge. The corner point stays as a square handle at the sharp corner position, with the sharp outline dotted.
   - A round handle sits where the blend meets the tip edge.
   - The designer types TE corner radius `10`. The flat tip edge reads `33.44 mm`.
   - Each commit is one undo step.
3. **Move a corner.** The designer drags the LE corner 4 mm aft. The radius stays 18 mm, the blend follows, and the flat tip edge shrinks by about 4 mm.
4. **Too large.** The designer types LE corner radius `60`.
   - Refused, in the row's error rail: "A 60.0 mm radius leaves less than 5.0 mm of flat tip edge (the minimum tip chord). Largest that fits: 48.10 mm. **Use 48.10 mm**".
   - Nothing changed.
5. **Round tip.** The designer picks Corner shape: **Round tip**.
   - Both radii become equal and read-only ("Set by Round tip"), sized so the flat tip edge is exactly 5.0 mm.
   - Dragging a corner keeps the tip round. The radii follow.
6. **3D cap (unchanged from revision 1).** "3D tip cap: Rounded" closes the remaining flat across its thickness.
7. **Analysis and export** use the rounded outline: estimates, geometry check, VLM + strip, STL/3MF/STEP/3DM and the 3D view.

### A4. Scope

**In scope**
1. **FoilDSL 4.3** (expand-only over 4.2): a `corners` clause in the `planform` block (A5.2).
2. **Derived effective outline.** Each edge's authored curve, trimmed at the blend's start, followed by the G2 blend, then the flat tip edge. It is computed from the stored corner radii and used by every compute reader: geometry check, estimates, placement and loft, comb, analysis, exports and the 3D view. Editing and the control points stay on the authored curves.
3. **Area 2 CAD.**
   - Tip group rows: Corner shape, LE/TE corner radius, corner chord, flat tip edge.
   - Plan-view radius handles, a dotted sharp outline, and a comb on the rounded outline.
   - Refusals with "Use <max>".
4. **Notebook.** The candidate's `tipLeRadiusMm`/`tipTeRadiusMm` become corner radii in the generated FoilDSL. A candidate whose radii do not fit is refused with the largest radius that fits, never clamped. The candidate's tip chord (root chord × `taper`) is its **flat tip edge** (Ruling 282, as Ruling 280 in CAD): with radii above 0 the corner chord is solved so the flat edge equals it; fit is judged on the solved planform. The candidate's area (`areaSquareMeters`) is the **rounded outline's area** (Ruling 284): the root chord is solved (secant steps, at most 6, to 1e-9 of the target) so the effective outline's area meets it; a candidate whose area does not settle is refused with `DSL-NOT-ASSESSED`. The store check memoises each candidate's rebuilt hash by its content hash. A first rebuild samples each planform's rails once per flat-edge solve and assesses only the planform it keeps, with the rebuilt bytes held to golden digests.
5. **Control for class ACCEPTED-FIELD-NEVER-CONSUMED on the Notebook candidate:** every candidate field either changes the generated FoilDSL or is listed as display-only with a reason.

**Out of scope**
- A tip chord of zero (Ruling 93 stands: Option A).
- Circular-arc corners (the operator chose G2), and corners anywhere other than the two tip corners (root, mid-span kinks).
- Converting 4.2 vertical-tip-tangent rails to corners on open. They open and display as before. Assumed: no operator projects use them, because the rounding could not be set in the app; see A9.
- Tip-vortex physics of the rounded tip in VLM/strip (disclosed, as in revision 1).
- The other ACCEPTED-FIELD-NEVER-CONSUMED siblings: geometry-edit, case-diff and optimize proposals. Investigation P3 is waiting for operator approval.

### A5. Domain model & FoilDSL 4.3 contract

#### A5.1 Concepts

| Concept | Kind | Meaning & invariant | Stored? |
|---|---|---|---|
| **Corner point** (LE, TE) | The last control point of the authored `leading`/`trailing` curve (already `PointRole.TipEnd`) | Where the edge would meet the tip line if sharp. Moves along the tip line (chordwise) only. | Yes (existing control point) |
| **Corner radius** `r_LE`, `r_TE` | Value object on the planform (length ≥ 0) | The tightest radius of curvature in that corner's G2 blend. `0` = sharp. | Yes (`corners` clause) |
| **Round tip** | Value object on the planform (mode) | Both radii equal, derived so the flat tip edge = minimum tip chord. | Yes (`corners round`); radii derived |
| **Corner blend** | Derived curve (never stored) | Quintic Bézier `Q0..Q5` from a tangent point `T` on the authored edge to a point `E` on the tip line: G2 to the edge at `T`, tangent to the tip line with zero curvature at `E`, tightest radius = `r`. Construction in A5.3. | No |
| **Effective edge** | Derived curve (never stored) | Authored edge on `[0, u_T]`, then the blend. One B-spline per edge on `[0, 1]`. | No |
| **Corner chord** | Derived length | TE corner x − LE corner x (authored). The Tip group's `Corner chord` row edits this (dimension command `corner-chord`, Ruling 280). | No |
| **Flat tip edge** | Derived length | `E_TE.x − E_LE.x` = the effective chord at η = 1. This is the wing's **tip chord** (Ruling 280): the Wing `Tip chord` row, the plan-view tip dimension, `#tip_chord` and every summary read it, and typing a tip chord sets it (the corner chord is solved to match). Ruling 93 applies here (≥ minimum tip chord). With sharp corners it equals the corner chord. | No |

#### A5.2 Grammar delta (FoilDSL 4.3, expand-only)

```ebnf
document     = "foildsl", ('"4.0"' | '"4.1"' | '"4.2"' | '"4.3"'), (foil | standalone-profile), EOF ;
planform     = "planform", "{", leading, trailing, [corners], "}" ;
corners      = "corners", ( "round"
                          | "{", [ "leading", length ], [ "trailing", length ], "}" ) ;
```

Rules:
- `corners` is legal only under `"4.3"`. In 4.0–4.2 it is `DSL-SYNTAX`.
- Lengths are in document units, ≥ 0. A negative length, NaN or overflow follows the existing numeric rules (`DSL-LEX` / `DSL-UNIT`). An omitted edge means 0.
- `corners { }`, `corners { leading 0 trailing 0 }` and no clause all mean sharp. They share one `SurfaceHash`.
- `corners` and a 4.2 `vertical` tip tangent on the same edge is `DSL-LOCK`.
- Canonical JSON adds `"corners": {"rule": "cfdw-corner/1", "leading_m": r, "trailing_m": r}` or `"corners": {"rule": "cfdw-corner/1", "round": true}` only when a radius is non-zero or round is set. Files without corners keep byte-identical canonical JSON and `SurfaceHash`. The rule id is part of the identity: a future blend rule is a new id, so the same bytes can never silently produce a different surface (geometry review P0-1). A new rule also needs a new grammar version, so a file cannot name an unknown rule.
- `FoilSource.Print` writes `corners { leading <r> trailing <r> }` or `corners round`.
- The header upgrades to `"4.3"` only in an edit that introduces corners. One Undo restores the previous bytes, including the old header.

#### A5.3 The corner blend (normative construction: rule `cfdw-corner/1`, frozen)

In the plan plane (`y` = span position in metres = η × half span, `x` = chordwise aft):

1. **Edge side.** The edge's authored curve `C(u)`. The blend starts at `T = C(u_T)` with unit tangent `t̂` and signed curvature `κ_T`. `t̂` must head outboard (`t̂.y > 0`).
2. **Tip side.** `C'` is where the tangent line at `T` meets the tip line `y = half span`. `ŝ` is the tip-line direction toward the other corner (+x for LE, −x for TE). Both legs have length `s = |C' − T|`.
3. **Shape.** `a = 1/6`. `b` is read from the rule-1 table over `c = t̂·ŝ` (the cosine of the turn from the edge to the tip edge) by linear interpolation. The table has nodes `c = 0.95, 0.90, …, −0.80` (step 0.05) and lives in `TipCornerMath.TableC/TableB`. Each node's `b` is the smallest-footprint value whose |κ| has exactly one interior maximum, also at `b − 0.01`. Spike S5 checked one maximum at every quarter point between nodes. A `c` outside the table (a turn under about 18° or over about 143°) does not fit. Interpolating over `c`, not the angle, keeps the rule free of trigonometric calls.
4. **Control points:**
   - `Q0 = T`
   - `Q1 = T + a·s·t̂`
   - `Q2 = T + (a + b(1 − a))·s·t̂ + d·n̂`, with `d = (5/4)·κ_T·(a·s)²` and `n̂` the left normal of `t̂`. This makes the blend's curvature at `Q0` equal `κ_T` (G2).
   - `Q3 = C' + (1 − a − b(1 − a))·s·ŝ`
   - `Q4 = C' + (1 − a)·s·ŝ`
   - `Q5 = E = C' + s·ŝ`

   `Q3, Q4, Q5` lie on the tip line, so the curvature at `E` is 0 and the blend is G2 to the straight tip edge. The η of `Q0 ≤ Q1 ≤ Q2 < 1` must hold; otherwise the radius does not fit.
5. **Sizing.** The blend shrinks as `T` moves toward the corner, so `u_T` comes from 60 bisection steps on `u`, between the parameter of the last interior control point's η and 1, until the blend's tightest radius is `r`. (`T` therefore sits at some arc length `L` from the corner; `L` itself is never computed.) The tightest radius is `1/max|κ|`, found by a 256-sample scan plus a 40-step golden-section refinement of every local maximum. Two checks follow: `|r_found − r| ≤ 1e-6 r`, and `max|κ_edge| · r < 1` on `[u_T, 1]`. If either fails, the radius does not fit. All loop counts are fixed and only `+ − × ÷ √` are used (Ruling 156). Measured 2026-11-30 (Release, ARM64): about 1 ms per blend, 33 ms for the largest-radius search, 63 ms for Round tip.
6. **Effective edge.** `C` on `[0, u_T]` is split into Bézier spans and degree-elevated to 5, then joined to the blend on `[u_T, 1]`. The result is one degree-5 B-spline whose interior knots have multiplicity 5. On `[0, u_T]` it matches the authored edge to ≤ 1e-12 m (measured, T-TC-02; elevation is exact in exact arithmetic).

Footprint per unit radius, as tip edge used (`s/r`): about 1.04 at a square corner (90°), 0.60 at a 60° turn and 1.87 at a 120° turn (spike S4, measured before the 0.01 margin, which adds a little). A circular fillet needs 1.00, 0.58 and 1.73. A cubic G2 blend at 90° would need 3.8 (spike S1).

#### A5.4 Feasibility, minimum tip chord & round tip

- **Feasible** means all of these hold:
  - The blend's start lies on the authored edge, outboard of its last interior control point's η.
  - The flat tip edge is at least the minimum tip chord: `TipChord.MinimumMeters` = max(5 mm, 2 % root chord), Ruling 93.
  - The effective outline passes the geometry check (positive chord everywhere).
- **Largest radius that fits** is found by a deterministic bisection, truncated down to 0.01 mm. It is reported in refusals as "Use <max> mm".
- **Round tip.** `r_LE = r_TE = r`, the largest `r` with flat tip edge = minimum tip chord, recomputed whenever a corner or edge moves. If even `r = 0` violates the minimum (corner chord below the minimum, a legacy wing), round tip is refused with the existing tip-chord copy.
- **Legacy below-floor wings** keep `TipChord.Admits` non-worsening.
- **3D tip cap (unchanged, revision 1).** `tip rounded [ratio]` (4.2) fairs the flat tip edge's section across its thickness, and overall span includes the cap protrusion. With corners, the cap spans the flat tip edge only.

#### A5.5 Downstream contracts

- **One accessor for compute.** Every compute reader takes the effective edges from a single derived accessor, not from `Definition.Curves`, which stays the authored curves that `Print` writes. The investigation's rail map lists about 40 compute sites and 25 authoring sites. The design names each one.
- **Geometry check (`Geometry.Assess`).** Certifies the effective outline: positive chord on `[0, 1]`, including the blends. A blend that crosses the other edge is `DSL-EDGES-CROSS`.
- **Estimates.** Area, MAC and AR come from the effective outline. Quadrature must converge with the blend's cube-root behaviour at η = 1 (`x − x_E ~ (1 − η)^{1/3}`).
- **Placement, loft, 3D view, STL/3MF/STEP/3DM.** Spanwise stations cluster toward the tip whenever a corner radius is non-zero. Export deviation floors are unchanged (≤ 0.010 mm STEP closest-point).
- **Analysis (VLM + strip).**
  - Runs on the effective outline. `TipChord.Meets` reads the flat tip edge, which is the geometry rule of Ruling 93.
  - **Blend strips are not judged (Ruling 279, amends 78/91; hydrodynamics review C1).**
    - Any strip whose midpoint lies outboard of a blend's start η reads "Not judged — tip blend" (RTIP2-COPY-13).
    - Such a strip never governs the run verdict, and never becomes the Ruling 86 cavitation-screen station.
    - Why: Ruling 91's certified scope (S2 sweep) covers finite-chord tips with sharp corners. In a blend the chord changes by up to 18 mm per mm of span, so strip theory's premise fails.
    - Narrowing this rule needs a pre-registered sweep (S2-R: radii × α × lattice), which was deferred by Ruling 286.
  - Ruling 78 "Not judged — tip strip" stays.
  - A run with fewer than 6 strips inside any blend carries the existing non-default-lattice label (`OutsideLattice`).
  - The disclosure is RTIP2-COPY-10.
- **Comb.** Drawn on the effective outline. It must show no step at either end of each blend.

### A6. User stories & acceptance criteria

**US-RT1 — Round a corner by typing a radius**
- **Given** the A3 wing with sharp corners,
- **when** I type LE corner radius `18` and Return, then TE `10`,
- **then:**
  - the file is `foildsl "4.3"` with `corners { leading 0.018 trailing 0.01 }`;
  - the effective outline's tightest radius in each blend is 18.00 ± 0.01 mm and 10.00 ± 0.01 mm;
  - the curvature at each blend start equals the edge's curvature there (relative difference < 1e-9);
  - the curvature at each blend end is 0;
  - the corner points are unchanged;
  - `Geometry.Assess` is Certified;
  - each edit is one Undo step, and Undo restores the 4.1 bytes.

**US-RT2 — Corner and radius are independent**
- **Given** US-RT1's result,
- **when** I drag the LE corner 4 mm aft (or type it),
- **then** the radii stay 18 and 10 mm, the blend is rebuilt, and the flat tip edge changes by the corner's move.

**US-RT3 — Refuse what does not fit, with a repair**
- **Given** US-RT1's result,
- **when** I type LE corner radius `60`,
- **then:**
  - the edit is refused with the A3 copy naming the largest radius that fits;
  - "Use <max> mm" commits exactly that value;
  - before that, the accepted revision is byte-identical.
- A corner drag that would leave less than the minimum flat stops at the limit, as corner drags do today.

**US-RT4 — Round tip**
- **When** I pick Corner shape: Round tip,
- **then:**
  - the file reads `corners round`;
  - the flat tip edge is the minimum tip chord ± 0.01 mm;
  - the radius rows are read-only with "Set by Round tip";
  - moving a corner keeps the flat at the minimum;
  - picking Sharp removes the clause.

**US-RT5 — The Notebook's radii reach CAD**
- **Given** a Notebook candidate with `tipLeRadiusMm: 18, tipTeRadiusMm: 10`,
- **when** it is generated and handed off to CAD,
- **then:**
  - its FoilDSL contains the corners clause;
  - its bytes differ from the same candidate without radii;
  - CAD shows the rounded outline and the radius rows read 18 and 10 mm.
- A candidate whose radii do not fit is refused with the largest radius that fits.

**US-RT6 — No hidden prerequisite (control for PREREQ-MODE-HIDES-EDIT)**
- **On** a freshly opened sharp-cornered wing,
- **typing** a corner radius through the Properties pane, with no other row touched, rounds the corner.
- The Desktop test drives the pane's input, not the controller.

**US-RT7 — Backward compatibility**
- 4.0–4.2 files open with byte-identical `Definition`, `SourceHash` and `SurfaceHash`.
- 4.2 files with a vertical tip tangent display and analyse exactly as before.
- Adding a corner radius on an edge with a vertical tip tangent is refused (`DSL-LOCK`) with the copy "This edge uses the earlier tip tangent. Set its tip tangent to Free first."

**US-RT8 — Downstream uses the rounded outline**
- **Given** US-RT1's wing:
  - area and MAC match a 4096-point reference integral of the effective outline to < 1e-6 relative;
  - STL is closed, with the skin deviation ≤ 0.02 mm at the Print rung;
  - STEP passes `StepVerifier` with closest-point ≤ 0.010 mm;
  - Rhino 3DM surfaces are valid;
  - VLM + strip runs with no `ANA-TIP-BELOW-FLOOR`; strips inside a corner blend read "Not judged — tip blend" and never govern the verdict or the cavitation-screen station;
  - the plan view's outline and the 3D view's tip match within 0.05 mm.

### A7. Non-functional requirements

| Attribute | Requirement |
|---|---|
| Determinism | Blend sizing and max-radius solves use fixed iteration counts. Results are bit-identical on Windows and macOS (Ruling 156; no `Math.Pow`). |
| Performance | Dragging a corner or radius handle keeps the plan view ≥ 60 fps (blend rebuild < 2 ms per edge). The geometry check stays within `ProofBudget`. **Not met as of 2026-12-04:** an interior point drag held at the blend start (`T_TC_Perf_PlanHeldDragFrameMeasured`, warm frames, real `MainWindow`, RenderScaling 2.00), measured in the full gate where it is enforced after track J (the plan drawn once per move, no hover read-out mid-drag): held p95 17.19 / 16.00 / 17.41 ms and free p95 129.42 / 134.61 / 129.35 ms in 3 gates. The ceilings are the worst gate p95 + 20 %: held p95 ≤ 20.9 ms, free p95 ≤ 161.6 ms (Ruling 291, lowered only). 16.7 ms stays the target. **Still not met as of 2026-12-07 (track M):** after a drag frame stopped re-reading the Setup state and the Properties pane stopped rewriting unchanged values (panes stay synchronous, Ruling 292), 3 gates measured held p95 17.80 / 19.11 / 19.03 ms and free p95 122.49 / 125.89 / 122.86 ms. The free ceiling is lowered to 151.1 ms; the held ceiling stays 20.9 ms (its worst + 20 % is higher). The free frame's floor is the estimates (about 15 ms, Core), the remaining pane refresh (about 21 ms, ShellHost and the plan) and the UI-thread render pass (about 16 ms); docs/proof/track-m-panes. **Still not met after track M2 (2026-12-07):** with the surface-behind timer raising SurfaceChanged during a gesture (Ruling 296), 3 green gates measured held p95 18.47 / 19.37 / 16.69 ms and free p95 126.75 / 115.14 / 119.08 ms. Neither ceiling moves: the worst + 20 % is 23.2 ms held and 152.1 ms free, both above the ceilings held at 20.9 and 151.1 ms. Track M's free-frame attribution: estimates 14.8 ms (Core, open), ShellHost 15.3 ms, ModelArea 11.2 ms, UI-thread render pass 16.0 ms. **Still not met after track Q (2026-12-08):** with the estimate's basis evaluated as values only (Ruling 301), one read of each accepted-state kind per drag frame and no unchanged status-icon write, 3 gates measured held p95 20.00 / 17.94 / 19.67 ms and free p95 118.99 / 110.56 / 114.72 ms; the ceilings are held 20.9 ms and free 142.8 ms. The free frame's floor (quiet, median 58.8 ms = update 54.0 + render 4.2): in the update, the gesture's session update (p95 about 3 ms) and the estimates (p95 about 10 ms) are measured; the remaining pane broadcast, about 40 ms, is not split again here (track M measured ShellHost 15.3, ModelArea 11.2, the plan 4.9); docs/proof/track-q-moving-frame. **Held met, free not met after track T (2026-12-08):** after track S (one Planform build per frame, one model-area refresh per landing), 3 gates measured held p95 5.36 / 5.60 / 5.82 ms (under 16.7 ms in all 3) and free p95 95.40 / 94.62 / 96.15 ms; the ceilings are held 14.2 ms and free 138.1 ms, the worst p95 over every recorded run + 20 % (Ruling 304). The free frame (180 warm frames, probe effect +1.3 %): update mean 51.0 ms = the gesture flush 32.0 (estimates 12.0 Core, ShellHost panes 8.0 - Points 2.4, Browser 2.1, Layers 1.3, ActivityRail 1.1, Properties 1.1 -, session update 6.2 Core, ModelArea 3.1, crossing 1.6) and about 18 ms of layout and render passes not split by part; 51.6 MB allocated and 7.3 ms of GC pause a frame. No pane lever clears the 3 ms stop rule alone; the estimates' allocation cut goes to the next plan (Ruling 304); docs/proof/track-t-free-frame. |
| Reliability | Every refusal leaves the accepted revision byte-identical. One Undo per commit. |
| Maintainability | No stored blend geometry. One effective-edge accessor for every compute reader. Authored curves remain the only editable authority. |
| Usability | From a sharp wing, one typed value rounds a corner (no prerequisite rows). |

### A8. Boundary set

1. `corners` under 4.0, 4.1 or 4.2 gives `DSL-SYNTAX`. `corners { leading -1 }` gives `DSL-UNIT`. `corners { leading NaN }` gives `DSL-LEX`.
2. Radius 0 on both edges is the same `SurfaceHash` as no clause.
3. A radius whose blend would start inboard of the edge's last interior control point is refused with the largest that fits.
3a. **Ruling 285.** A drag, nudge or typed single value on any LE or TE point of a rounded wing (not Round tip) that would take the flat tip edge below the minimum holds at the limit while dragging, with the flat hold copy (RTIP2-COPY-11); the release commits the held position as one undo step. A typed group "move by" names the most it can move (the Ruling 96 typed pattern). A typed group "set to" and span moves are still refused at commit. **Ruling 288** extends this to the blend-start limit: a drag, nudge or typed single value that would put a blend's start inboard of its edge's last interior control point (the RTIP2-COPY-05 refusal) holds there with RTIP2-COPY-14, whichever of the two limits binds first, and a typed group "move by" names the most it can move (RTIP2-COPY-15). **Ruling 293** (refining Ruling 290): when an interior LE or TE point drag first crosses either limit, "the held point is the last admitted point on the straight line from the press to the pointer on that crossing frame", and later frames past the limit keep it, so the stop point depends on the pointer's direction on that frame (`TipCorner_293_HoldIsOnTheCrossingFramesPressToPointerLine`).
4. The flat tip edge exactly at the minimum is accepted. 0.01 mm below is refused.
5. Round tip on a legacy wing whose corner chord is already below the minimum is refused (`DSL-TIP-CHORD-MIN`).
6. A swept tip (25° LE) with rounded corners is Certified. An outline whose LE blend crosses the TE is `DSL-EDGES-CROSS`.
7. A straight edge at the blend start (κ_T = 0) and a curved edge (κ_T ≠ 0) are both G2 at the junction.
8. A corners clause plus a 4.2 vertical tip tangent on the same edge gives `DSL-LOCK`.

### A9. Assumptions

- `assume:` no operator project uses 4.2 vertical tip tangents.
  - Confirmed by: the operator's report that the rounding could not be set, and the scan in the design of recent `.cfdw.json` files (none found outside test temp folders, 2026-11-30).
  - If false: those files still open and display unchanged, with no conversion. The cost is only the UX of an old-style tip.
- ~~`assume:` shape fractions `a = 0.15`, `b = 0.55` give a fair blend across corner angles of 60–120°.~~ **Falsified 2026-11-30** (spike S2 and the geometry review): fixed fractions put two curvature peaks in turns over 90° and waste up to 67 % footprint at sharp turns. Rule 1 reads `b` from a table over the turn (A5.3 step 3).

### A10. Comparables

| Comparable | Model | Takeaway |
|---|---|---|
| Rhino `FilletCorners` / `BlendCrv` (G2) | Sharp polyline or curve corners stay the editable input; the fillet or blend is applied with a radius, and the G2 option gives curvature continuity. | Corner point + radius as inputs; the blend derived; G2 by default (operator's choice). |
| Shape3d X | Outline curves with tangent and radius readouts at tips | Live radius readout on the comb |
| OpenVSP | Planform and tip-cap closure as separate controls | Keep the planform corner radius and the 3D cap separate (both kept) |

## Part B — UX specification

### B1. Information architecture

All controls are in Area 2 CAD. There are no new areas or dialogs.

**Tip group** in Properties (Structure B rows, shown when the foil, the tip station or a corner point is selected):

```text
Tip
  Corner shape       Rounded corners ▾        (Sharp · Rounded corners · Round tip)
  LE corner radius   18.00 mm                 (max 48.10 mm here)
  TE corner radius   10.00 mm                 (max <m> mm here)
  LE blend on tip edge  17.01 mm              (read-only: corner to blend end)
  TE blend on tip edge   9.55 mm              (read-only)
  Corner chord       60.00 mm
  Flat tip edge      33.44 mm                 (min 5.00 mm)
  3D tip cap         Flat (open) ▾            (unchanged from revision 1)
```

Row behaviour:
- **Radius rows** are always editable inputs except under Round tip.
  - Typing a value > 0 while the shape is Sharp switches the shape to Rounded corners.
  - Typing 0 on both edges switches it to Sharp.
  - Picking Rounded corners from Sharp seeds the last non-zero radii, or 12 / 8 mm limited to the largest that fits, and focuses the LE radius row. It never leaves Rounded corners with both radii 0.
  - Up/Down on a focused radius row nudges it at the house steps (Ctrl/Cmd 0.01 · plain 0.1 · Shift 1 mm), one undo step per key release.
  - Typed and displayed radii and limits use 0.01 mm everywhere (DESIGN.md typed-length precision). "Use <max> mm" commits exactly the shown value.
- **Blend on tip edge** rows are read-only: the length of tip edge each blend uses, from the corner point to the blend's end.
- **Corner chord** is editable (dimension command `corner-chord`: the rails scale so the corner span is the typed length; the radii are kept). The **Tip chord** (Wing group and plan-view dimension) is the flat tip edge (Ruling 280): typing it sets the flat edge, refused under Round tip with "Set by Round tip" (COPY-06) because the rule sets it.
- **Flat tip edge** is read-only. Under Round tip its note reads "Keeps the <min> mm minimum flat".
- **4.2 legacy tangent rows** (Free / Vertical) appear only on a file whose edge already has a vertical tip tangent.

**Plan view**
- Corner points: the existing square tip-end handles, dragged chordwise along the tip line.
- Radius handles: round handles where each blend meets the tip line, dragged along the tip line. The live pill reads `R = 18.00 mm · flat 33.44 mm`, and the commit is on release.
  - A Sharp corner shows its radius handle on the corner square while that corner is selected; dragging it along the tip edge creates a radius.
  - Hit priority: where a radius handle and a corner square overlap, the radius handle wins on the tip-edge side of the corner. Handles closer than 8 px on screen show only the one last used.
  - Escape during a drag restores the starting value and adds no undo step.
  - A drag that would break the flat minimum stops at the limit with RTIP2-COPY-11.
- A small tick (not draggable) marks where each blend starts on the edge.
- The sharp outline is drawn dotted when any radius is set.
- The comb runs on the rounded outline.
- Keyboard: Up/Down nudges the focused handle at the house steps (Ctrl/Cmd 0.01 · plain 0.1 · Shift 1 mm) through the existing nudge gesture: one undo step per key release.
- The blend's six control points are never drawn as handles. They are derived, not editable.

**3D view, Analysis, Export** show the rounded outline. The Export summary adds `Tip corners: LE 18.0 mm · TE 10.0 mm` (or `Round tip`).

### B2. Flows

```mermaid
flowchart TD
  s["CAD plan view, sharp corners"] --> e{"How?"}
  e -- "Type a radius" --> f{"Fits? (flat ≥ min, blend on edge, Certified)"}
  e -- "Drag a radius handle" --> f
  e -- "Corner shape ▾ Round tip" --> r["Radii derived so flat = min"]
  e -- "Drag a corner" --> c{"Flat ≥ min with current radii?"}
  f -- yes --> ok["Commit (1 undo step); outline, comb, 3D refresh"]
  f -- no --> no["Row error rail: largest that fits + Use max; nothing changed"]
  no -- "Use max" --> ok
  no -- "Escape" --> s
  c -- yes --> ok
  c -- no --> lim["Drag stops at the limit (existing limit-in-gesture behaviour)"]
  r --> ok
```

### B3. UX acceptance criteria

1. **UX-RT-1.** One typed value rounds a corner on a sharp wing (US-RT6).
2. **UX-RT-2.** A radius handle drag updates the pill and outline every frame and commits once on release. Escape restores the starting radius with no undo step.
3. **UX-RT-3.** Every refusal names the limit and offers "Use <max> mm". Escape reverts the row.
4. **UX-RT-4.** Corner and radius stay independent (US-RT2).

## Part C — UI specification

### C1. Archetype

Inherits `DESIGN.md`'s `ParametricWorkbench` signature (no change). Triggered standards: UI-T1 (expert CAD) + UI-T4 (native desktop).

### C2. Tokens, states, copy

- **Tokens.** Existing brushes only:
  - corner handles use the tip-end style;
  - radius handles use `StationBrush` fill on graphite;
  - the dotted sharp outline uses `PlanMuteBrush`;
  - refusals use `DangerBrush` / `PlanDangerBrush`.
  - No new colours.
- **States.**
  1. Sharp: radii `0 mm`, no radius handles, no dotted outline.
  2. Rounded corners: editable radii, radius handles, dotted sharp outline.
  3. Round tip: read-only radii "Set by Round tip"; radius handles hidden; corners draggable.
  4. Refusal: error rail with "Use <max> mm".
  5. Legacy 4.2 tangent: tangent rows shown; radius rows on that edge read-only with the legacy copy.
- **Copy** (proposed; to be numbered `COPY-<N>` in `DESIGN.md` on approval):

| ID | Surface | Copy |
|---|---|---|
| RTIP2-COPY-01 | Picker label + options | `Corner shape` · `Sharp` · `Rounded corners` · `Round tip` |
| RTIP2-COPY-02 | Rows | `LE corner radius` · `TE corner radius` · `Corner chord` · `Flat tip edge` |
| RTIP2-COPY-03 | Radius help | `Tightest radius in the smooth (G2) blend. A circular fillet of the same radius would be slightly shorter. 0 = sharp.` |
| RTIP2-COPY-04 | Refusal | `A <r> mm radius leaves less than <min> mm of flat tip edge (the minimum tip chord). Largest that fits: <max> mm.` + link `Use <max> mm` |
| RTIP2-COPY-05 | Refusal (blend leaves the edge) | `A <r> mm radius needs more of the edge than its last control point allows. Largest that fits: <max> mm.` + link `Use <max> mm` |
| RTIP2-COPY-06 | Round tip note | `Set by Round tip` |
| RTIP2-COPY-07 | Flat note | `Minimum <min> mm (the larger of 5 mm and 2 % of the root chord).` |
| RTIP2-COPY-08 | Legacy refusal | `This edge uses the earlier tip tangent. Set its tip tangent to Free first.` |
| RTIP2-COPY-09 | Export summary | `Tip corners: LE <r> mm · TE <r> mm` / `Tip corners: round` |
| RTIP2-COPY-10 | Analysis disclosure | `Rounded tip corners change the planform outline only. VLM follows the rounded outline with a flat wake that does not roll up. Strips inside the corner blends are not judged: the flow there is three-dimensional and strip theory does not hold. Section Re in the blends can fall below the polar's 5 × 10⁴ bracket.` (bracket edge 2 × 10⁵ to 5 × 10⁴ by Ruling 334; corrected at the T3b join, Ruling 338) |
| RTIP2-COPY-11 | Drag stop | `Flat tip edge is at its minimum, <min>. Reduce a corner radius to move the corner further.` |
| RTIP2-COPY-12 | Blend readout | `LE blend on tip edge` / `TE blend on tip edge` |
| RTIP2-COPY-13 | Strip state | `Not judged — tip blend` |
| RTIP2-COPY-14 | Drag stop (blend start; proposed, Ruling 288) | `The <LE\|TE> blend reaches its last control point. Reduce a corner radius to move further.` |
| RTIP2-COPY-15 | Typed group refusal (blend start; proposed, Ruling 288) | `Moving these points by <amount> would take the <LE\|TE> blend past its last control point. The most they can move that way is <most>.` |

- **Accessibility.**
  - Radius handles are focusable sliders with names ("Leading-edge radius handle") and arrow nudges.
  - The rows follow `DR-DEN-1` (24 px).
  - Contrast follows WCAG 2.2 AA in Light, Dark and High Contrast.
  - Live OS screen-reader runs stay excluded per the standing directive.
- **Mockup.** `docs/mockups/tip-corner-fillet.html` (interactive; checked by a Node smoke run of its geometry, which confirmed G2 at both junctions and the refusal, Use-max and round-tip paths).

## Confidence ledger

| Claim | Confidence | Evidence / residual |
|---|---|---|
| A cubic G2 blend is too pinched; a quintic uses about 1.05 r of tip edge at 90° | Verified by execution (spike S1, session scratchpad `spike/blend_shape.py`) | Fractions `a`, `b` tuned at 90° only (A9) |
| The construction in A5.3 is G2 at the edge and has zero curvature at the tip edge | Verified by execution (mockup smoke run: curvature match 1e-12, end curvature 0) | Checked on the mockup's cubic edges; the design re-proves it on B-spline edges |
| Evaluators and `Bernstein.Spans` accept degree 5 and full-multiplicity knots | Inferred (rail-reader map, `Placement.cs:156-175`, `Geometry.cs:995-1053`) | About 8 compute sites hard-code degree 3. The design lists them and the tests cover each one. |
| VLM/strip resolution is adequate near a blended tip with a 5 mm flat | Inferred | Hydrodynamics review in the design |
