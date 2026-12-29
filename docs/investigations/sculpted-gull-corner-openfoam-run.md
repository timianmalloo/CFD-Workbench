---
id: investigation-sculpted-gull-corner-openfoam-run
title: "Investigation: Sculpted Gull Corner-Blend Structured Wing Mesh lowQualityTetFaces & End-to-End OpenFOAM v2512 Verification"
type: doc
status: active
owner: "@neon-coordinator"
phase: "investigation — /investigate + end-to-end WSL2 OpenFOAM v2512 verification"
tags: [investigation, rca, structured-mesh, openfoam, checkmesh, rounded-tips, gull-dihedral, y-plus]
links:
  - { to: defect-classes, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: design-fr082-thinner-cell, rel: relates-to }
review-by: "2027-06-29"
summary: >-
  Evidence-verified root-cause investigation and end-to-end WSL2 OpenFOAM ESI v2512 proof for the
  2026-12-28 3-point polar failure on "Pressure-Recovery Gull Surf Carver" (foil.cfdw r37,
  surfaceHash 71a45bea): decodes all 8 failed lowQualityTetFaces in constant/polyMesh, identifies
  four interacting causes in adapted-tip structured meshing, preserves 100% bit-identity on all 11
  Revision=4 node-pinned meshes, and proves full 16-rank simpleFoam convergence, y+ gate passage,
  and 3D velocity-field sampling.
---

# Investigation: Sculpted Gull Corner-Blend `lowQualityTetFaces` & End-to-End OpenFOAM v2512 Verification

## 1. Symptom & Runtime Log Timeline (`Verified`)

On `2026-12-28T21:49:23Z` – `21:54:58Z`, the operator opened `%USERPROFILE%\CFD Workbench\foil.cfdw` (`"Pressure-Recovery Gull Surf Carver"`, revision `r37`, `surfaceHash = 71a45bead012eb5b8f34f283ca91f86932a8bad58c6f3ac103b1273796dfd2af`), configured a 3-point held-load polar via Studio `/solve` interactive grilling (`12 kn @ 4.49°`, `16 kn @ 1.43°`, `20 kn @ 0.03°`, `15 °C` salt water, `firstLayerHeight = 1.40 µm`), and launched the OpenFOAM ESI v2512 pipeline (`%LOCALAPPDATA%\CFD Workbench\cfd-runs\20261228T214954Z-08e6dbe6`).

| Audit Event | UTC Timestamp | Run Key (`[..8]`) | Operating Point | Wall Time | Observed Failure |
|---|---|---|---|---|---|
| `[75]` | `21:49:23Z` | — | Open `foil.cfdw` (`r37`) | — | `Closed == true` (`EXPORT-NOT-CLOSED` resolved by Wave 8B `binary32` STL fix) |
| `[78]` | `21:51:40Z` | `a1f675b9` | `12 kn @ 4.49°` | `105.9 s` | `checkMesh -allGeometry -allTopology` failed `Face tets` (`8` `lowQualityTetFaces`) |
| `[79]` | `21:53:20Z` | `002d2998` | `16 kn @ 1.43°` | `99.2 s` | `checkMesh -allGeometry -allTopology` failed `Face tets` (`8` `lowQualityTetFaces`) |
| `[80]` | `21:54:58Z` | `8b836fdf` | `20 kn @ 0.03°` | `98.7 s` | `checkMesh -allGeometry -allTopology` failed `Face tets` (`8` `lowQualityTetFaces`) |

All other `checkMesh` and `MeshGateEvaluator` checks on `a1f675b9` passed (`Max aspect ratio = 919.0 < 1000`, `Max non-orthogonality = 69.43° < 70°`, `Max skewness = 3.599 < 4.0`, `Min volume = 3.076e-17 > 0`, `min weight = 0.0581 >= 0.05`, `wing20 = 99.60%`, `tip20 = 96.59%`, `R5 areaDev = +0.174%`, `R5 boxDev = 0.187 mm`).

---

## 2. Verified Root Cause Analysis (`Observed` in `polyMesh/sets/lowQualityTetFaces`)

Decoding all 8 face IDs in `constant/polyMesh/sets/lowQualityTetFaces` (`8970551, 9015192, 9015359, 9015526, 9060154, 9060329, 9060504, 9060679`) against `polyMesh/faces`, `points`, `owner`, and `neighbour` established:

1. **Bilinear quad saddle warp exceeding the thinned first boundary-layer half-cell (`1.11–1.22 µm > 0.92 µm`):**
   Every failed face is an internal `j = 1` C-grid boundary-layer quad (`owner` at `j = 0`, `neighbour = owner + 1` at `j = 1`) around the leading-edge nose (`X = 51.36..53.03 mm`) across the three spanwise strips `Y = 0.44785 → 0.44835 → 0.44877 → 0.44913 m` (`0.87–2.15 mm` inboard of `halfSpan = 0.45000 m`). There, `TipEdgeLayerFraction = 0.7` thins `j = 0`'s centre-to-face half-height to `0.916–0.966 µm`. Because `WingStationsAdaptedTip` grew spanwise strip spacing at `1.38×` up to `ΔY = 358–498 µm` right inside the `corners { leading 0.00259 }` + CAD-sculpted TE Bezier (`0.9978 -> 1.0`) thickness-pinch zone while `ComputeRelaxedTipPlanform` froze `newChord`, those 8 quads acquired `1.114–1.219 µm` of non-planar saddle warp $w = \frac{1}{4}|\mathbf{n}\cdot(P_0 - P_1 + P_2 - P_3)| > \min(h_O, h_N)$, causing `polyMeshTetDecomposition::checkFaceTets` to fail under both diagonals.
2. **Unscaled camber/twist offset across cube-root corner-blend chord collapse (`38.7°` corner tilt at `y = halfSpan`):**
   In `Placement.Place`, placed `Z` offset from the leading edge is `0.5 * (Upper.Z + Lower.Z) - zLe = rawChord(η) * (camber * cos θ - u * sin θ)`. Because `corners { leading 0.00259 }` meets `y = halfSpan` with cube-root contact `(halfSpan - Y)^(1/3)` (`d(rawChord)/dY -> -∞`), leaving `midZ - zLe` unscaled while `halfZ` was leveled by `scaleZ = targetHalfZ / maxHalfZ` jumped `midZ` by `23.4 µm` across the final `27.2 µm` strip (`38.7°` across `y = tip` at `u = 0.40`).
3. **Sharp `20 µm` `softFloor` knee + gull dihedral slope tilting `j = 34` upper-nose C-grid cells (`31.4°` at `y = -0.77 mm`):**
   At `q = 5.8 mm` off the upper-nose wall (`j = 34`), a `20 µm` hyperbola transition in `softFloor` combined with `-0.39` gull anhedral slope rotated upper-nose normals enough to exceed the `30°` corner-tilt tripwire.
4. **Harvested `assume:` marker (`StructuredWingMesh.cs:159`) — unscaled adapted-tip `TipStationSpacingMeters` at `1.15 µm`:**
   Probing `foil.cfdw` `r37` at `ThinnerFirstLayerHeightMeters = 1.15 µm` exposed `minWeight = 0.0482 < 0.05` across `y = halfSpan` (`1.38 µm / (27.2 µm + 1.38 µm)`) and `69.42°` TE cap non-orthogonality when `3.6 * h1` shrank below `10 µm`.

---

## 3. Systemic Repair & Bit-Identity Scope (`MESH-SCULPTED-CORNER-QUAD-WARP`)

All changes in `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs` are strictly gated inside `adaptTip == true` (`rawTipChord < 0.048 m` or `MaxOuterPlanformSlope > 0.55`), leaving `StructuredWingMesh.Revision = 4` and all 11 node-pinned benchmark meshes 100% bit-identical:

- **`WingStationsAdaptedTip`:** Holds `dy <= 175 µm` (scaled by `handoverSpacing / 2.6e-4`) across the outer `min(1.3% halfSpan, 5.8 mm)` corner zone after rapid growth from `27.2 µm`, cutting bilinear quad saddle warp by `2.6×` (`< 0.45 µm << 0.92 µm`, `0` `lowQualityTetFaces`) while raising `tip20` prism-layer coverage from `96.59%` to `98.26%`.
- **`ApplyAdaptedTipSections`:** Scales section camber/twist `Z` offset homologously around `zLe` by `scaleZ = targetHalfZ / maxHalfZ` (cancelling `rawChord(η)` and its singular derivative identically), widens the `softFloor` hyperbola transition to a `150 µm` knee, eases outer-`6.5 mm` dihedral slope within `<= 0.21 mm` (`R5 boxDev = 0.113 mm <= 0.30 mm`, `CornerTilt = 27.6° <= 30°`, `OuterTipTilt = 25.2° <= 35°`), and holds the `10 µm` physical TE cap thickness floor below `1.40 µm`.
- **`TipSeams` & teardrop `leArc` / `Build`:** Lowers `adaptTip` minimum pole reach `a` to `0.0150` (`MaxNonOrthogonality = 66.35°` at `1.40 µm`, `68.96°` at `1.15 µm`), preserves teardrop pole-fan arc when `< 8` lines enter the pole (`MaxSkewness = 3.654`), and scales adapted-tip `TipStationSpacingMeters` by `thin = min(1, h / 1.40 µm)` (`minWeight = 0.0581 >= 0.05` at both `1.40 µm` and `1.15 µm`).

---

## 4. End-to-End Live WSL2 OpenFOAM ESI v2512 Proof (`Observed`)

Executed a full production 3D solve via `CfdWorkbench.Cli.exe cfd-run run --mesher structured --speed 6.173333333333334 --alpha 4.49 --water salt --water-temp 15 --json` on a scratch copy of `foil.cfdw` `r37` (`distro = cfdw-openfoam2512-arm64`, `runKey = 814ce2a0ff1c083bc218ea2c005ef9a66e37f5741657724ee2739054fcc1990f`):

- **`checkMesh -allGeometry -allTopology -writeFields (cellDeterminant)`:** `Exit status: 0` (`5,773,874` cells, `Face tets OK`, `All face flatness OK`, `Max aspect ratio = 903.78`, `Max non-orthogonality = 66.352°`, `Max skewness = 3.654`, `Min face weight = 0.05811`).
- **Pre-solve & Post-solve `MeshGateEvaluator` (`R1–R5`, `wall-resolved`, `FieldIsStationary: true`):** `passed = true`, `isScreenOnly = false`, `failures = []`, `layerCoverage20Plus = 99.63%`, `layerCoverage10Plus = 100%`, `tip.fractionAtLeast20 = 98.26%` (`minLayers = 14`), `expansionRatioP95 = 1.1916`, `R5 areaDev = +0.1654%`, `R5 boxDev = 0.1130 mm`.
- **16-rank MPI `simpleFoam -parallel` & `reconstructPar -latestTime`:** Converged cleanly at `Time = 1306` (`ranToIterationLimit = false`, `turbulenceBoundingCountInWindow = 0`, `maxInitialResidualRatio = 4.20e-6 <= 1.0e-5`, `Cl = 0.622608 ± 2.69e-5` [`90.39 kgf` full-wing lift], `Cd = 0.024436 ± 3.12e-6` [`L/D = 25.48`], `Cm = -0.320657`, stationary `y+` `min = 0.1141 / avg = 0.3860 / max = 1.5393 <= 2.0`).
- **Harvesting & 3D Velocity Sampling (`FlowFieldSampling`):** `state = Completed`, `convergedLabel = "Converged: residuals <= 4.2e-06 · outputs complete · grid uncertainty not quantified (single mesh)"`, reconstructed `1306/` fields + `wingSurface/1306/{p_wing,wallShearStress_wing}.raw` + `wingYPlus/1306/yPlus_wing.raw`, and sampled `postProcessing/flowField/1306/near_U.xy` (`25.41 MB`) + `tip_U.xy` (`21.52 MB`) with `Exit status: 0`.

## Correction note, 2026-12-29 (Rulings 388 and 393)

The mesh of Cl 0.622608 and Cd 0.024436 is revision 4 as built at `b821a87d` by Ruling 388 (L-16); the run record was not opened. Its 5,773,874 cells equal the pin `FOILR37` of revision 5 (`tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs:533`). Earlier meshes of that wing carried the same revision number. No number is withdrawn, and no line above is changed.
