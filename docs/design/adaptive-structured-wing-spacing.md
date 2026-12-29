---
id: design-adaptive-structured-wing-spacing
title: "Design: Per-Wing Adaptive Structured-Mesh Spacing (FR-083)"
type: design
status: proposed
owner: "@timianmalloo"
phase: "Wave 2 M2 — structured mesher wing generality (FR-083)"
tags: [openfoam, 3d-wing, structured-mesh, mesh-gate, fr-083, design-slice]
links:
  - { to: proof-fr160-envelope, rel: refines }
  - { to: design-fr082-thinner-cell, rel: relates-to }
  - { to: proof-fr082-warm-water, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: depends-on }
  - { to: forensic-review-rev2-backlog, rel: implements }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-19"
summary: >-
  W2-M2 /design-slice for FR-083: diagnoses all three seed-82 32-wing structured-mesh failure
  families across 1.40 / 1.25 / 1.15 / 1.00 um (20 / 17 / 16 / 11 of 32 passing) and the named
  out-of-range failures (8 % t/c, 150/200 mm constant chord, 250 mm root), and specifies a per-wing
  adaptive spacing solver driven by (rootChord, tipChord, taper, sweep, dihedral,
  tipThicknessRatio, firstLayerHeight) with a strict checked-wing hash-invariance / Revision-5 bump
  protocol and a 32/32 + out-of-range acceptance matrix.
---

# Design: Per-Wing Adaptive Structured-Mesh Spacing (`FR-083`)

- **Status:** Proposed (for CFD-lens + Owner review before W2-M2 C# implementation)
- **Backlog / Rulings:** `FR-083` (`P2`) in `docs/backlog/forensic-review-rev2.md` · Rulings 347, 349, 350 C(iii), 358, 361, 362
- **Code basis (read at `d07c881c`):** `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs` (Revision 4), `tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs`, `tests/CfdWorkbench.Analysis.Tests/MeshHashInvarianceTests.cs`
- **Delivery phase / slice:** Wave 2 M2 (`t10-fr083-docs-tools` design artifact; C# implementation deferred until post-`FR-160` Revision-4 validation runs clear)

**Result first.** On `main` (`d07c881c`), `StructuredWingMesh.Options.ForWing` scales only five parameters from the `0.12 m` `example.foil` baseline (`BeyondTipLayerStepCapMeters`, `BeyondTipMaxSpacingMeters`, `TrailingEdgeSpacingChords`, `TrailingEdgeFirstSpacingChords`, and `MaxSpacingChords`), while leaving nose spacing, far-field sweep/dihedral continuation, morph span, tip-edge easing span, cap-corner extent/span, and pole grading fixed or clamped to `example.foil` constants. Across the `seed 82` 32-wing certified survey, pass counts drop **`20 → 17 → 16 → 11` of `32`** from `1.40` to `1.00 µm` across three localized tip-geometry failure families, and four named out-of-range wings (`8%` t/c, `150 mm` and `200 mm` constant chord, `250 mm` root) also fail. This slice replaces fixed `0.12 m` constants with an explicit, pure per-wing `WingSpacingPlan` solved from `(rootChord, tipChord, taper, sweep, dihedral, tipThicknessRatio, firstLayerHeight)`, preceded by a one-shot diagnostic probe of the unlocated `OuterTipTilt` / `MinWeight` faces (`IO1`) and gated by Ruling 347 item 9's hash-invariance / `StructuredWingMesh.Revision` bump protocol.

---

## 1. Diagnosis of the Three `seed 82` Failure Families & Out-of-Range Wings

### 1.1 Measured baseline (`seed 82` 32-wing survey & out-of-range wings)

All survey parameters and counts below are **Verified** from `StructuredWingMeshTests.cs:397-436`, `docs/proof/fr082-warm-water/design-thinner-cell.md:519-550`, `docs/proof/fr160-envelope/README.md:87-105`, and `docs/backlog/forensic-review-rev2.md:110`:

- **Sample geometry (`seed 82`, `halfSpan = 450 mm` fixed):** 32 certified flat-tip wings spanning `root = 100.7–193.7 mm`, `tip = 50.3–117.6 mm`, `taper = 0.323–0.947`, `sweep = 0.3–76.7 mm`, `dihedral = -25.0 to -2.6 mm`, `t/c = 0.090–0.148`.
- **Pass ladder (`seed 82`):**

| First-cell centre | Passing wings | Passing IDs (at `1.00 µm`) | Incremental loss vs previous height |
|---|---|---|---|
| `1.40 µm` (standard) | **20 / 32** | includes all `11` below + `9` others | Baseline (`12` fail at all heights) |
| `1.25 µm` (thin) | **17 / 32** | — | `-3`: `w05` (`AR 1115.5`), `w10` (pole `71.1°`), `w16` (`AR 1029.7`) |
| `1.15 µm` (thinner) | **16 / 32** | — | `-1`: `w04` (pole `70.56°`, `+73 mm`); `w05`/`w16` shift to TE cap weight (`0.0480`/`0.0486`) |
| `1.00 µm` (finest) | **11 / 32** | `w01, w02, w03, w08, w15, w18, w19, w20, w28, w30, w31` | `-5`: `w06` (`72.25°`), `w09` (`71.09°`), `w17` (`70.53°`), `w24` (`70.72°`), `w32` (`70.55°`) (all pole `84–111 mm` past tip) |

- **Designer impact (`CFD-MESH-FAILED`):** Every failed wing stops pre-solve at `MeshGateEvaluator` within minutes with a named gate line (`non-orthogonality`, `skewness`, `aspect ratio`, `weight`, or `tripwire`) and never enters OpenFOAM (`FR-083`, Ruling 361).

### 1.2 Family (a): Outer-tilt tripwire near tip (`w07, w11, w12, w13, w14, w21, w22, w25, w26, w29`)

- **Observed failure (`Verified`):** Ten wings (`31%` of the sample) fail `OuterTipTilt <= 35°` at **every** first-cell height (`1.40 / 1.25 / 1.15 / 1.00 µm`): `w07` (`41.9°`), `w11` (`35.8°`), `w12` (`49.3°`), `w13` (`50.0°`), `w14` (`38.5°`), `w21` (`42.7°`), `w22` (`48.2°`), `w25` (`51.6°`), `w26` (`50.9°`), `w29` (`48.0°`). Even on `tapered.foil` (`200/100/60/0/0.12`), `OuterTipTilt` reaches **`30.9°`** against `example.foil`'s **`12.2°`** (`StructuredWingMeshTests.cs:295`). Five of the ten (`w07, w13, w14, w26, w29`) also exceed `70°` non-orthogonality in the core near the nose pole (`55–73 mm` past tip).
- **Exact probe definition (`Verified`, `StructuredWingMeshTests.cs:619-620`):** `OuterTipTilt` measures `angle(cc[nb] - cc[o], fa[f])` on spanwise faces (`|ay| > |ax| + |az|`) within `|y - y_tip| < 0.01 m` (`±10 mm` of tip plane) and `|z| > 0.1 m` (outer C-grid slabs `0.1–0.3 m` wide).
- **Root mechanisms in `StructuredWingMesh.cs` (`Inferred` from lines `306–358`, `463–513`, `563–687`; to be confirmed by Step 0 face locator):**
  1. **Root-frozen far-field + slope discontinuity at `y_tip`:** `far.Target` is built once at `k = 0` (`StructuredWingMesh.cs:563-568`) from the root chord and reused for all `k`. On a swept/dihedral/tapered wing, inner wall points `(ix, iz)` translate with slope `(sweep, dihedral) / (0.9 * halfSpan)` up to `k = kTip` (`y = halfSpan`), then abruptly clamp to `dx/dy = dz/dy = 0` at `k > kTip` while `MorphRamp` begins pulling `wx, wz` toward the `0.6 * tipChord` teardrop (`cx = tx[0] - 2r`) over fixed `MorphSpanMeters = 0.5 m` (`line 513`).
  2. **Abrupt `stepHeight` onset inside the `±10 mm` band:** `stepHeight = beyond ? Math.Min(dyAround[k], BeyondTipLayerStepCapMeters) / BeyondTipLayerAspect : 0` (`line 486`) switches from `0` (`k <= kTip`) to `dy / 40` (`k > kTip`), adding a `Saturate * (hFirst - hLine)` radial displacement (`20 * stepHeight`, `lines 601-605`) to `d[j]` across `y_tip` while `TipEdgeLayerSpanMeters = 0.008 m` (fixed `8 mm`, `line 262`) simultaneously changes `hWall` inside `|y - y_tip| < 10 mm`.
  3. **Forced-station step asymmetry (`stationLevel`, `lines 671-687`):** `kTip` is forced into every coarsened station set `S_L`, allowing adjacent outer-slab steps `[a_in, kTip]` and `[kTip, b_out]` to sit in `[dmin, 2*dmin)` on opposite sides of `y_tip` while the `(x, z)` slope reverses.

### 1.3 Family (b): Core non-orthogonality by the nose pole `73–111 mm` past tip (`w04, w06, w07, w09, w10, w13, w14, w17, w24, w26, w29, w32`)

- **Observed failure (`Verified`):**
  - `w04` (`root 124.1, tip 73.2, sweep 66.8, dihedral -2.6, t/c 0.094`) passes at `1.40` and `1.25 µm`, then fails at `1.15 µm` (`70.56°`, `+73 mm` past tip) and `1.00 µm` (`72.56°`).
  - Five additional wings pass at `1.15 µm` and fail **only at `1.00 µm`**: `w06` (`72.25°`), `w09` (`71.09°`), `w17` (`70.53°`), `w24` (`70.72°`), `w32` (`70.55°`) — every one on core non-orthogonality by the nose pole **`84–111 mm` past the tip** (`docs/proof/fr160-envelope/README.md:90-92`).
  - `w10` fails at `1.25 / 1.15 µm` (`71.1° / 72.6°`, `+63 mm` past tip); `w07, w13, w14, w26, w29` fail there (`55–73 mm` past tip) alongside Family (a).
- **Root mechanisms in `StructuredWingMesh.cs` (`Inferred` from lines `336, 358, 407–462, 513, 1110–1140, 1210–1244`):**
  1. **Unscaled `MorphSpanMeters = 0.5 m` vs `tipChord`:** At `73–111 mm` past tip (`v = 0.146–0.222`), `MorphRamp` has reached `w ≈ 0.18–0.28`, blending the thin tip-section core (`lineA`, pole reach `a = clamp(half_2%, 0.024, 0.03)` of `tipChord`) into the fat teardrop (`lineB`, `r = max(0.6 * tipChord, ...)`). On small/thin tips (`tipChord ~ 50–80 mm`, `t/c ~ 9–10%`), `lineA` is `~2 mm` long while `lineB` is `30–48 mm` long, so fixed `0.5 m` morphing generates high `(x, z)` skew/non-orthogonality across station steps at the pole-adjacent quad column (`t = pole - 1`, which borders the triangular pole fan `t = pole`).
  2. **Quadratic `1.00 µm` far-step shrinkage + seam-gap closure:** Between `1.15 µm` (`16/32`) and `1.00 µm` (`11/32`), `HeldH1`, `BeyondTipQuantum`, and `M` are identical (`DerivedFor`, `lines 1210-1220`), so the `5`-wing drop (`w06, w09, w17, w24, w32`) isolates two `1.00 µm` changes:
     - `Build` (`lines 336, 358`) multiplies `BeyondTipMaxSpacingMeters` by **both** `thin = h / 1.4e-6` and `FarStepFactor = min(1, h / 1.25e-6)`, shrinking the far step quadratically by `(1.00 / 1.15)^2 = 0.756` (`24.4%` shorter) at `84–111 mm` where `dy` has already hit `BeyondTipMaxSpacingMeters`.
     - `MaxSpacingChords` shrinks linearly by `1.00 / 1.15`, adding `~15%` more chordwise pairs `le` in `xs`. `PoleFanLeArc` (`lines 1237-1244`) holds the total fan arc against `xsThin`, **not** the first seam gap `scx[pole - 1] - cx` (measured `-8%` from `1.25` to `1.15 µm` in `design-thinner-cell.md`, closing further at `1.00 µm`) while shifting `amax`-driven `level[c]` on `t = pole - 1`.
  3. **Fixed `0.024` pole-reach floor & `12%`-anchored `CoreCellsFor`:** `TipSeams` (`line 1126`) clamps `a >= 0.024`, while `CoreCellsFor` (`lines 1185-1193`) checks `Last(h1, m, half) / h1` against the `12%`-thick reference `0.06 * 0.12`, under-scaling `M` on thick/large tips and pinching the `pole - 1` quad on `8–9.4%` thin noses.

### 1.4 Family (c): LE-corner & TE cap step (`w23, w27` non-ortho; `w05, w16` TE cap weight)

- **Observed failure (`Verified`):**
  - `w23` and `w27` fail at **all four** first-cell heights on non-orthogonality at the first cap step at the LE corner (`C` grid `j = 0`): `w23` reads `71.64°` (`1.40 µm`), `74.4°` (`1.15 µm`), `74.8°` (`1.00 µm`), and `w27` reads `71.41°`, `74.9°`, `74.7°`, both with minimum weight `0.046` (`< 0.05`).
  - `w05` and `w16` pass at `1.40 µm`, fail aspect at `1.25 µm` (`1115.5` and `1029.7`), and fail TE cap step interpolation weight (`< 0.05`) at `1.15 µm` (`0.0480`, plus `w05` corner tilt `30.6°`) and `1.00 µm` (`0.0481` and `0.0487`).
- **Root mechanisms in `StructuredWingMesh.cs` (`Inferred` from lines `270–279, 306–316, 471–479, 712, 1245–1263`):**
  1. **LE-corner slope mismatch (`w23, w27`):** `TipCornerExtentChords = 0.06` scales physically with `tipChord` (`3.0 mm` at `50 mm` tip vs `7.2 mm` at `120 mm`), whereas `TipCornerSpanMeters = 5.0e-4` (`0.5 mm`), `TipStationSpacingMeters = 20 µm`, and `hB` (`2.5–2.8 µm`) remain constant. Combined with `NoseSpacingChords = 0.002` (unscaled in `ForWing`) and sweep displacement across the final `20 µm` inboard strip (`dx_LE = 20 µm * sweep / (0.9 * halfSpan)`, up to `4 µm` before snapping to `0` across the `~1.5 µm` cap step), the `y`-face tilt of `CapThinning` (`line 479, 712`) pushes the `j = 0` corner cell past `70°`. (`StructuredWingMesh.cs:274` already notes that easing corner thinning over `1.0 mm` span passed `70°` at `1.15` refinement.)
  2. **TE cap handover & clamped `te` factor (`w05, w16`):** At `+0.31–0.33 mm` past tip, `BeyondStations` (`line 1259`) switches from `CapFineLayers = 14` (`1.05` growth, ending near `~49 µm`) to `SpanwiseGrowth = 1.18`, where `stepHeight = dy / 40` overtakes `hWall` and `Saturate = 20` adds `(hFirst - hLine)` to `d[j]`. Simultaneously `ForWing` clamps `te = max(1, 0.12 / tipChord) * sqrt(min(1, t/c / 0.12))`, skewing the TE C-grid centroid across the `+0.31 mm` step until `MinWeight < 0.05`.

### 1.5 Out-of-range named failures (`8%` t/c, `150/200 mm` constant chord, `250 mm` root)

- **`8%` t/c (`tipThicknessRatio = 0.08`):** Trips Family (b) nose-pole skewness/non-orthogonality because `TipSeams` clamps `a >= 0.024` and `SeamGrading = 1.3` / `PoleGradedSpan = 3.0` remain fixed for `12%` sections.
- **`150 mm` and `200 mm` constant chord (`taper = 1.0`, `tipChord > 0.12 m`):** `ForWing` sets `te = max(1, 0.12 / tipChord) = 1.0` (never shrinking TE chord fractions below `1.0`, inflating physical TE spacing `1.25×–1.67×`), while scaling `BeyondTipLayerStepCapMeters` and `BeyondTipMaxSpacingMeters` by `1.25×–1.67×` against fixed `TipEdgeLayerSpanMeters = 8 mm` and fixed `LayerHandoverMeters = 2 mm` (Family (a) + aspect/non-orthogonality).
- **`250 mm` root (`rootChord = 0.25 m`):** `ForWing` shrinks `MaxSpacingChords` by `1.44 * 0.12 / 0.25 = 0.6912`, inflating `ChordFractions` built on `rootChord` (`~1.44×` stations/nodes), enlarging `FarField.Radius = 13 * 0.25 = 3.25 m` frozen at `k = 0`, and steepening taper slope `(root - tip) / (0.9 * halfSpan)` into Family (a)/(c).

---

## 2. Responsibility, Surface List (`E7`), and Data Shapes (`DM1–DM18`)

### 2.1 Responsibility

`AdaptiveWingSpacing` (pure internal helper inside `StructuredWingMesh.cs`) computes all wing-dependent meshing spacings, easing spans, pole-grading parameters, and cap corner parameters deterministically from the certified wing geometry and requested `firstLayerHeightMeters`. It does **not** alter `Placement`, `Geometry`, `RunSetupRefusals`, `FirstLayerHeightFor`, or `OpenFoamCaseEmitter`.

### 2.2 Change-surface list (`E7`)

| Layer | File | Change in W2-M2 |
|---|---|---|
| Core mesher | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs` | Add `WingGeometryMetrics` + `AdaptiveWingSpacingPlan`; wire into `Build`, `ForWing`, `TipSeams`, `PoleFanLeArc`, `BeyondStations`, `CoreCellsFor`, `stationLevel`, and `FarField`; bump `Revision` per §4 if any checked mesh moves |
| Core tests | `tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs` | Extend `OpenFoamQuality.Where` with `OuterTipTilt` + `MinWeight` face locators (Step 0); add `AdaptiveWingSpacing_UnitPins` and `32/32` + out-of-range survey gate |
| Analysis hash tests | `tests/CfdWorkbench.Analysis.Tests/MeshHashInvarianceTests.cs` | Enforce Ruling 347 item 9 checked-wing hash gate (exact preservation or explicit `Revision = 5` transition table) |
| Persisted / UI / CLI | `CfdCaseModels`, `RunSetupRefusals`, `Desktop/**`, `Cli/**` | **Zero changes** (pure mesher geometry parameters only) |

### 2.3 Data shapes (pure Core value records, zero I/O)

```csharp
internal readonly record struct WingGeometryMetrics(
    double RootChordMeters,
    double TipChordMeters,
    double TaperRatio,           // TipChordMeters / RootChordMeters
    double SweepMeters,          // tip LE x - root LE x
    double DihedralMeters,       // tip LE z - root LE z
    double TipThicknessRatio,    // max(upper.Z - lower.Z) / TipChordMeters
    double HalfSpanMeters,       // from Placement.TipOf(source)
    double FirstLayerHeightMeters);

internal readonly record struct AdaptiveWingSpacingPlan(
    // Family (a): outer-tilt easing & far-target continuity
    double TipEdgeSpanMeters,        // >= Options.TipEdgeLayerSpanMeters (8 mm) so FR-160 tip-y+ hold never shrinks
    double FarTargetEaseSpanMeters,  // exponential decay span past y_tip for (sweep, dihedral, taper) tangent
    double StepHeightEaseSpanMeters, // span past y_tip over which BeyondTip stepHeight ramps from 0 -> 1
    double TipSymmetryRatioMax,      // max allowed dy_in / dy_out ratio across kTip in outer stationLevel
    // Family (b): tip-outboard core/pole station spacings & morph/seam grading
    double MorphSpanMeters,          // chord- and thickness-scaled teardrop morph span
    double MorphEaseInMeters,        // 0.03 * MorphSpanMeters
    double PoleReachMin,             // thickness-scaled lower bound for TipSeams pole reach a
    double PoleGradedSpan,           // graded span multiplier beside pole (replaces fixed 3.0)
    double SeamGradingExponent,      // teardrop seam grading power (replaces fixed 1.3)
    double PoleFirstSeamGapMinRatio, // minimum preserved first-seam-gap ratio vs 1.25 um baseline
    double BeyondTipMaxSpacingMeters,// decoupled from quadratic thin*FarStepFactor attenuation
    int CoreCells,                   // tip-thickness-aware core cell count M
    // Family (c): cap corner, TE cap handover & chordwise spacing
    double NoseSpacingChords,
    double TrailingEdgeSpacingChords,
    double TrailingEdgeFirstSpacingChords,
    double MaxSpacingChords,
    double TipCornerExtentChords,
    double TipCornerSpanMeters,
    double CapFineEndGrowth);        // smooth transition from CapFineGrowth (1.05) -> SpanwiseGrowth (1.18)
```

---

## 3. Concrete W2-M2 Adaptive Algorithm (Per-Wing Solved, Self-Contained)

### Step 0 — Mandatory Diagnostic Probe (`IO1`, before parameter fitting)

Before modifying any spacing equation, extend `OpenFoamQuality.Where` in `StructuredWingMeshTests.cs` (read-only diagnostic helper, zero mesh changes) to print the `(x, y - tip, z)`, column `(tau, j)` or `core`, and adjacent station steps `(dy_in, dy_out)` of:
- the binding `OuterTipTilt` face (`w07, w12, w25, w26, w29` and `tapered.foil`), and
- the binding `MinWeight` face (`w05, w16, w23, w27`).

Run once in a single release window with `CFDW_MESH_SURVEY=1.4,1.0 CFDW_MESH_SURVEY_WINGS=32` (and the 4 out-of-range wings) to confirm the exact binding cell coordinates against the `Inferred` diagnoses in §1.2–§1.4.

### Step 1 — Solve `WingGeometryMetrics` & Dimensionless Tip Slopes

Extract directly from `ends = Placement.PlacedSections(source, [0.0, 1.0], Placement.ChordGrid(2001))` and `halfSpan`:
- `rootChord = ends[0].Upper[^1].X - ends[0].Upper[0].X`
- `tipChord = ends[1].Upper[^1].X - ends[1].Upper[0].X`
- `taper = tipChord / rootChord`
- `sweep = ends[1].Upper[0].X - ends[0].Upper[0].X`
- `dihedral = ends[1].Upper[0].Z - ends[0].Upper[0].Z`
- `tipThicknessRatio = max_i(ends[1].Upper[i].Z - ends[1].Lower[i].Z) / tipChord`
- Tip geometric slopes (for the outer `0.9 * halfSpan` outboard segment; clamped safe for small `halfSpan`):
  - `sweepSlope = Math.Abs(sweep) / (0.9 * halfSpan)`
  - `dihedralSlope = Math.Abs(dihedral) / (0.9 * halfSpan)`
  - `teSlope = Math.Abs(sweep + tipChord - rootChord) / (0.9 * halfSpan)`
  - `tipSlope = Math.Sqrt(Math.Max(sweepSlope, teSlope) * Math.Max(sweepSlope, teSlope) + dihedralSlope * dihedralSlope)`

### Step 2 — Family (a): Outer-Tilt Easing & Far-Target Continuity

1. **Remove the `y_tip` slope kink via smooth far-target continuation (`FarTargetEaseSpanMeters`):**
   - Today `far.Target` (`k = 0`) is static while `(ix, iz)` tracks `(sweep, dihedral, taper)` up to `y_tip` and then stops dead.
   - Instead, compute `far.Target` at `k = 0` as the base outer frame, and shift the outer reference frame `(farOriginX(y), farOriginZ(y))` smoothly along the wing (`0` at `k = 0` to `(sweep, dihedral)` at `y_tip` projected onto the far-field center `Xc, Z0` with weight `d[j]/length`? Wait — no: shifting `far` with `(ix, iz)` keeps C-grid lines aligned in `(x, z)` between stations!) OR keep `fX, fZ` fixed at the root while introducing a **smooth tangent-continuation offset** beyond `y_tip` on `wx, wz` / `far` that decays exponentially with `e(-(y - y_tip) / L_ease)`:
     - Let `L_ease = Math.Clamp(Math.Max(2.5 * tipChord, 4.0 * Math.Sqrt(sweep * sweep + dihedral * dihedral)), 0.04, 0.35)`.
     - Even cleaner (`far`-only shift, zero wing surface movement!): on `y <= y_tip`, let `farOffset(y) = (ix_LE(y) - ix_LE(0), iz_LE(y) - iz_LE(0))` blended by `SmoothStep` in `[0, radius]`? Wait — moving `far` on `y <= y_tip` alters `far` on checked wings if `sweep == 0`? Notice when `sweep == 0` and `dihedral == 0`, `ix_LE(y) - ix_LE(0) == 0` identically! And when `sweep != 0` or `dihedral != 0`, translating `fX, fZ` by the local wing LE shift `ΔLE(y) = (x_LE(y) - x_LE(0), z_LE(y) - z_LE(0))` up to `y_tip` (and decaying smoothly past `y_tip` if needed, or holding constant at `y_tip`'s `ΔLE(y_tip)` beyond `y_tip` while `stepHeight` eases in!) keeps the outer C-grid lines perpendicular to the swept/dihedral wing **all the way to `y_tip`** (`0°` far-field sweep tilt on the wing!).
     - Specifically: define `farShift(y) = (x_LE(min(y, y_tip)) - x_LE(0), z_LE(min(y, y_tip)) - z_LE(0))` with smooth `C^1` continuation over `L_ease` past `y_tip` (`farShift(y) = ΔLE_tip + slope_tip * L_ease * (1 - exp(-(y - y_tip)/L_ease))`, capped to `<= 0.1 * radius` so the far-field boundary box stays well within `DomainExtents`). Because `d[j] / length` scales from `0` at wall to `1` at farfield, adding `farShift(y)` moves the outer slabs **together with the wing** instead of shearing them against a root-locked farfield!
2. **Smooth `stepHeight` onset past `y_tip` (`StepHeightEaseSpanMeters`):**
   - Replace the discontinuous `beyond ? Math.Min(dyAround[k], cap) / aspect : 0` (`line 486`) with:
     `stepHeight = beyond ? SmoothStep((y[k] - y[kTip]) / plan.StepHeightEaseSpanMeters) * Math.Min(dyAround[k], cap) / o.BeyondTipLayerAspect : 0`
     where `StepHeightEaseSpanMeters = Math.Clamp(Math.Max(2.0 * TipEdgeSpanMeters, 0.25 * tipChord * (1.0 + 2.0 * tipSlope)), 0.016, 0.080)`.
   - This eliminates the `20 * stepHeight` radial jump across `y_tip` inside `|y - y_tip| < 10 mm`.
3. **Preserve `FR-160` `±8 mm` tip-edge `y+` hold (`TipEdgeSpanMeters`):**
   - Keep `TipEdgeSpanMeters = Math.Clamp(o.TipEdgeLayerSpanMeters * Math.Max(1.0, (tipChord / 0.12) * Math.Sqrt(1.0 + tipSlope * tipSlope)), 0.008, 0.024)`. Note `>= 8 mm` is a hard floor so `HeldH1 = 1.15 µm` (`FR-160`) never shrinks on `example.foil` or `tapered.foil`.
4. **Symmetric outer-station straddling at `kTip` (`TipSymmetryRatioMax = 2.0`):**
   - In `stationLevel` (`lines 671-687`), when `L >= 6` (outer C-grid slabs), enforce that the kept station immediately inboard of `kTip` (`y[kTip] - y[a_in]`) and immediately outboard (`y[b_out] - y[kTip]`) stay within `[0.65 * dmin, 1.5 * dmin]` (dropping the nearer asymmetric pre-tip/post-tip candidate if ratio `> 2.0`), preventing thin outer slivers adjacent to `kTip`.

### Step 3 — Family (b): Tip-Outboard Core/Pole Station Spacings & Morph/Seam Solver

1. **Chord- and thickness-scaled `MorphSpanMeters`:**
   - `MorphSpanMeters = Math.Clamp(0.5 * (tipChord / 0.12) / Math.Sqrt(Math.Clamp(tipThicknessRatio / 0.12, 0.5, 1.5)), 0.22, 0.85)`
   - `MorphEaseInMeters = 0.03 * MorphSpanMeters` (keeping the exact `0.015 / 0.5 = 0.03` ratio of `Options`).
   - Effect: a `50–73 mm` tip finishes morphing smoothly in proportion to its teardrop radius `0.6 * tipChord` instead of leaving the pole-adjacent quad skewed `73–111 mm` past tip.
2. **Per-wing pole reach, grading, and seam-gap preservation (`TipSeams` & `PoleFanLeArc`):**
   - Replace the hard `0.024` clamp in `TipSeams` (`line 1126`) with a thickness-scaled reach:
     `poleReachMin = Math.Clamp(0.024 * (tipThicknessRatio / 0.12), 0.016, 0.026)`, `a = Math.Clamp(half_2pct, poleReachMin, 0.032)`.
   - Scale `PoleGradedSpan = Math.Clamp(3.0 * Math.Sqrt(0.12 / tipThicknessRatio), 2.6, 4.2)` and `SeamGradingExponent = Math.Clamp(1.3 * (0.12 / tipThicknessRatio), 1.15, 1.65)` so thin `8–9.4%` sections keep a wider graded transition into the nose pole.
   - Extend `PoleFanLeArc` (`lines 1237-1244`) so that below `1.25 µm`, bisection solves `leArc` (bounded in `[8°, 22°]`) to preserve **both** the thin-layout fan arc **and** a minimum first seam gap ratio (`scx[pole - 1] - cx >= 0.90 * thinFirstSeamGap`), preventing the `1.00 µm` chord-refinement collapse seen on `w06, w09, w17, w24, w32`.
3. **Eliminate quadratic `1.00 µm` far-step attenuation & stabilize `CoreCellsFor`:**
   - In `Build` (`lines 336, 358`), replace the double attenuation `thin * derived.FarStepFactor` (`(1.00/1.15)^2 = 0.756x` at `1.00 µm`) with single linear attenuation `Math.Min(1.0, firstLayerHeight / ReferenceFirstLayerHeightMeters)` capped by `CoreCells / M` (`o.Refinement * o.CoreCells / M`), because `BeyondTipLayerStepCapMeters` already bounds `stepHeight` and `r = max(0.6 * tipChord, 2.5 * M * BeyondTipMaxSpacingMeters / AspectTarget)` already bounds the teardrop aspect.
   - Update `CoreCellsFor` (`lines 1185-1193`) so `limit` compares against the tip's own half-thickness aspect rather than freezing `0.06 * 0.12` (`12%` of `120 mm`), clamped to `M ∈ [14, 28]`.

### Step 4 — Family (c): Per-Wing Cap Corner, TE Handover, and Chordwise Spacings

1. **Per-wing LE-corner extent & sweep-aware cap span:**
   - `TipCornerExtentChords = Math.Clamp(0.06 * (0.12 / tipChord), 0.045, 0.11)` (preserving a `~7.2 mm` physical corner band on small `50–70 mm` tips instead of shrinking to `3.0 mm`, while keeping `0.06` at `tipChord = 0.12 m`).
   - `TipCornerSpanMeters = Math.Clamp(5.0e-4 * Math.Sqrt(1.0 + 16.0 * sweepSlope * sweepSlope) * (0.12 / Math.Min(tipChord, 0.12)), 5.0e-4, 1.5e-3)` (keeps `0.5 mm` on unswept `0.12 m` wings, eases smoothly up to `1.0–1.5 mm` on swept/small-tip wings like `w23, w27` — directly grounded in `StructuredWingMesh.cs:274`'s measured `1 mm` `70°`-clearing result).
2. **Consistent chordwise & TE spacing across `8%` t/c, `150/200 mm` constant chord, and `250 mm` root:**
   - Scale `NoseSpacingChords = o.NoseSpacingChords * Math.Clamp(0.12 / rootChord, 0.65, 1.25)` and `MaxSpacingChords = o.MaxSpacingChords * thin * Math.Clamp(Math.Min(0.12 / tipChord, 1.44 * 0.12 / rootChord), 0.55, 1.0)` (bounded lower clamp `0.55` prevents `250 mm` roots from blowing up chordwise node counts).
   - Remove the `max(1, ...)` floor in `ForWing`'s TE multiplier for chords `> 0.12 m`:
     `te = Math.Clamp((0.12 / tipChord) * Math.Sqrt(tipThicknessRatio / 0.12), 0.55, 2.0)`
     so `150 mm` and `200 mm` constant-chord wings shrink their TE chord fraction proportionally rather than inflating physical TE cells `1.25×–1.67×`.
3. **Smooth `CapFineLayers -> SpanwiseGrowth` transition (`BeyondStations`, `line 1259`):**
   - Replace the step jump from `CapFineGrowth = 1.05` (at `i = 13`) to `SpanwiseGrowth = 1.18` (at `i = 14`, `~0.31 mm` where `w05` and `w16` hit `MinWeight = 0.048 < 0.05`) with a 6-station `SmoothStep` ramp over `i ∈ [CapFineLayers - 2, CapFineLayers + 4]` from `CapFineGrowth` to `SpanwiseGrowth`, removing the `1.05 → 1.18` growth kink at `+0.31 mm`.

---

## 4. Checked-Wing Hash-Invariance & `StructuredWingMesh.Revision` Protocol (Ruling 347 item 9)

At `example.foil` (`rootChord = 0.12, tipChord = 0.12, taper = 1.0, sweep = 0, dihedral = 0, tipThicknessRatio = 0.12`), every geometry ratio above evaluates to `1.0` and `sweepSlope = dihedralSlope = 0`. However, three changes **intentionally move nodes on `1.00 µm` or swept/tapered checked wings**:
1. Smooth `stepHeight` ramp (`StepHeightEaseSpanMeters`) and `BeyondStations` `1.05 → 1.18` growth ramp (`CapFineEndGrowth`) move outboard stations on **all** wings (including `example.foil` and `tapered.foil`);
2. `farShift(y)` moves outer C-grid nodes on swept `tapered.foil` (`44bd2d67`, `5da10f9f`, and `long root` / `swept tapered dihedral` node pins);
3. Decoupling `BeyondTipMaxSpacingMeters` from quadratic `thin * FarStepFactor` moves `1.15 µm` and `1.00 µm` far stations.

Therefore, per Ruling 347 item 9 (`StructuredWingMesh.cs:56` and `MeshHashInvarianceTests.cs:9`):
- **Protocol A (Recommended — Clean `Revision = 5` Cutover after Wave-2 `FR-160` solves clear):**
  1. Do **not** merge W2-M2 C# changes while active `Revision = 4` `FR-160` runs (`t245_a10`, etc.) are executing in WSL.
  2. Bump `public const int Revision = 5;` in `StructuredWingMesh.cs` (which is embedded directly in `TypedCaseModel.ComputeMeshHash()`).
  3. Preserve every `Revision = 4` hash in `MeshHashInvarianceTests.cs` as historical provenance (`Revision4Cases`), assert `Revision == 5` produces distinct hashes from `Revision = 4` for all `14` checked cases, and record/pin all `14` `Revision = 5` hashes plus all `10` `NodePins` (`example`, `tapered`, `swept tapered dihedral`, `thin section`, `refined 1.15/1.3225`, `thin`, `thinner`, plus `1.00 µm` pins for `example` and `tapered`) in a single Release capture window (`red-first` with old `NodePins` before updating).
  **Status 2026-12-29 (FR-201):** `Revision = 5` is taken. It records that `b821a87d` moved the nodes of an adapted tip under `Revision = 4`; no node moved with the bump, and this slice's spacing is not in it. The first change of this slice that moves a node therefore bumps to `6`, and it renews the content hash of every node pin it moves (`StructuredWingMeshTests.NodePins`, the two adapted-tip foils included).
- **Protocol B (Fallback if Owner requires strict `Revision = 4` bit-identity at `>= 1.15 µm`):**
  Gate the W2-M2 solver behind an explicit `WingGeometryTrigger` or `Options` opt-in (`AdaptiveSpacing = true`) while leaving `Revision = 4` untouched. **Rejected by default** because it violates uniform geometry handling (an arbitrary boundary where `tapered.foil` at `200/100/60` uses old rules while `w04` at `124/73/67` uses new rules).

---

## 5. Patterns, Error & Concurrency Model, Failure Modes, Security & Privacy

- **Patterns (`Patterns Expert` ⇄ `Simplifier`):** Pure-function Parameter Object (`WingGeometryMetrics -> AdaptiveWingSpacingPlan`) inside `StructuredWingMesh`; zero inheritance, zero mutable state, zero allocation in hot loops beyond existing arrays.
- **Error & concurrency model:** Pure synchronous CPU computation honoring `CancellationToken` at station and write loops; invalid inputs (`rootChord <= 0`, `tipChord <= 0`, non-finite geometry, open TE) continue failing closed via `ContractError("CFD-CASE-NONFINITE" | "CFD-MESH-TIP" | "CFD-SECTION-TE")`. If an extreme out-of-range wing still fails `MeshGateEvaluator`, the solve is refused pre-OpenFOAM as `CFD-MESH-FAILED` with the exact metric line.

### Failure-mode analysis

| Failure mode | From which choice | Disposition | How addressed | Detection (telemetry) | Test |
|---|---|---|---|---|---|
| Checked-wing silent mesh drift (`Ruling 347` violation) | Changing station/farfield math | prevent + detect | Bump `Revision = 4 -> 5`; keep `Revision = 4` provenance pin; fail `MeshHashInvarianceTests` if `Revision` not bumped | `ComputeMeshHash()` mismatch | `MeshHash_CheckedWingCases_FirstCellAndHashUnchanged` (red-first before pin update) |
| Tip-corner `y+ max > 2.0` regression at `1.00 µm` | Scaling `TipEdgeSpanMeters` or `TipCornerSpanMeters` | prevent | Hard floor `TipEdgeSpanMeters >= 0.008 m` (`FR-160` `HeldH1 = 1.15 µm` band preserved) + live `y+` spot check | `MeshGateEvaluator` `y+ max` | `example.foil` & `tapered.foil` `1.00 µm` `checkMesh` + `+10°` `y+` check |
| `farShift` over-translating farfield out of upstream/vertical box | `sweep`-tracked farfield shift | prevent | Clamp `|farShift| <= 0.1 * radius` and keep `fZ` symmetry/clearance | `OpenFoamQuality` & `checkMesh` | `StructuredWingMesh_SweptTaperedDihedral` + `w25` |
| `PoleFanLeArc` bisection failing to converge for extreme seam-gap target | Dual arc + seam-gap target | mitigate | Clamp `leArc ∈ [8°, 22°]` and prioritize valid monotonic `ArcPositions` over exact seam target | `SURVEY-DETAIL` `pole fan` readout | `StructuredWingMesh_DerivedSettings_PoleFanArc` + `8%` t/c check |
| `250 mm` root cell count / RAM spike (`> 15 M` cells) | Chordwise scaling with `rootChord` | mitigate | Lower clamp `0.55` on `MaxSpacingChords` multiplier + `CoreCells ∈ [14, 28]` | `SURVEY` `cells` & `build s` | `250 mm` root survey case |

### Adversarial analysis (STRIDE-lite)

| Trust boundary | STRIDE threat | Disposition | Control / rationale | Negative test |
|---|---|---|---|---|
| `.foil` input -> `StructuredWingMesh.Build` | T / D: malformed or extreme geometry causes NaN, negative volume, or unbounded `CoreCells` loop | mitigate | `Guard.Require(finite > 0)`, `CheckSection`, clamped parameter bounds (`CoreCells <= 28`, `TipEdgeSpan <= 24 mm`, `leArc ∈ [8°, 22°]`), and `CancellationToken` | Open-TE / zero-tip-chord `ContractError` + `StructuredWingMesh_Write_StopsInsideAFile_WhenCancelled` |

### Privacy analysis (LINDDUN-lite)

This component touches no personal data (verified: `StructuredWingMesh.cs` operates strictly on numerical airfoil coordinates, chord/span doubles, and polyMesh index arrays with zero user identifiers, paths, or network I/O).

---

## 6. Telemetry (`IO1`) & Acceptance Matrix

### Telemetry

Every mesh build emits deterministic structural metrics via `StructuredWingMeshData` (`Cells`, `WingStations`, `Stations`, `CoreCells`, `RadialCells`, `PoleFan`), and the harness records per-wing `SURVEY` / `SURVEY-DETAIL` lines (`aspect`, `skewness`, `non-orthogonality`, `min weight`, `face tets`, `non-positive volumes`, `tilt outer`, `tilt corner`, `pole fan`, `layers`, `first layer um`, `where` coordinates, `build s`, `measure s`). Pre-solve refusals continue surfacing `CFD-MESH-FAILED` with the exact gate violation string.

### W2-M2 Acceptance Matrix (all gates required green before W2-M2 join)

| Gate | Scope | Pass criterion |
|---|---|---|
| 1. Diagnostic baseline (`IO1`) | `seed 82` (`1.40, 1.00 µm`) + 4 out-of-range wings | Exact `(x, y, z)`, column, and `(dy_in, dy_out)` logged for `OuterTipTilt` (`w07, w25`) and `MinWeight` (`w05, w16, w23, w27`) |
| 2. Red-first node & hash pins | `StructuredWingMeshTests` + `MeshHashInvarianceTests` | Old `Revision = 4` `NodePins` / hashes fail before `Revision = 5` pin renewal (Ruling 347 item 9) |
| 3. `seed 82` 32-wing survey | `CFDW_MESH_SURVEY=1.4,1.25,1.15,1.0` (`128` meshes) | **`32 / 32` pass every limit at all 4 heights** (`nonOrtho <= 70°`, `skew <= 4.0`, `AR <= 1000`, `minWeight >= 0.05`, `OuterTipTilt <= 35°`, `CornerTilt <= 30°`, `100% >= 10` prism layers, `0` tets/neg-vols) |
| 4. Named out-of-range wings | `8%` t/c (`120/120/0/0/0.08`), `150 mm` constant (`150/150/0/0/0.12`), `200 mm` constant (`200/200/0/0/0.12`), `250 mm` root (`250/100/60/0/0.12`), at `1.40, 1.25, 1.15, 1.00 µm` | **`16 / 16` pass every limit** (`OuterTipTilt <= 35°`, all `checkMesh` + layer limits) |
| 5. WSL OpenFOAM `checkMesh` | `example.foil`, `tapered.foil`, `w04`, `w25`, `w23`, `8%` t/c at `1.00 µm` | `Mesh OK` (`0` failed checks) in OpenFOAM v2512 |
| 6. Live solver `y+` spot check | `w04` (`1.15 µm`), `w25` (`1.00 µm`), `example.foil` (`1.00 µm`, `+10°` or `+6°`) | Converged with `y+ p95 <= 1.0`, `y+ max <= 2.0`, confirming `TipEdgeSpanMeters >= 8 mm` preserves `FR-082` / `FR-160` wall resolution |
