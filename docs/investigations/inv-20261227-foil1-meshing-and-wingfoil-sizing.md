---
id: investigation-foil1-meshing-and-wingfoil-sizing
title: "Investigation: OpenFOAM StructuredWingMesh failure on foil-1.cfdw (11 mm swept tip) and false Infeasible / oversized recommendations on 650 cm² wingfoils"
type: investigation
status: active
owner: "@neon-wave7-coordinator"
phase: investigate
tags: [openfoam, meshing, structured-mesh, checkmesh, non-orthogonality, aspect-ratio, wingfoil, feasibility, neuralfoil, washout, rca]
links:
  - { to: kb-modern-wingfoil-benchmarks, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: relates-to }
  - { to: spec-ai-multi-section-wing-goal-seeking, rel: relates-to }
review-by: "2027-03-27"
summary: >-
  Verified root causes and sibling sweep for two operator-reported Wave-7 defects: (1) StructuredWingMesh
  failing OpenFOAM checkMesh and MeshGateEvaluator on D:\test foils\foil-1.cfdw (11.01 mm swept rounded-corner
  tip chord -> MaxAspectRatio 1535.86 > 1000, MaxNonOrthogonality 89.42 deg > 70 deg, tip layer coverage 0.66 < 0.95);
  and (2) 650-700 cm² modern wingfoils for a 90+ kg rider in 10-12 kn wind being marked Infeasible and oversized
  to 850-1,050 cm² due to IPolarSource treating the advisory 6 deg alpha flag as a hard refusal, -1.5 deg default
  washout unloading tips negative at 22-25 kn, and un-pumped 1g steady lift equations applied to pump-release speeds.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Investigation: `foil-1.cfdw` OpenFOAM meshing failure & `650 cm²` wingfoil false infeasibility

- **Status:** Root causes verified from live run logs and `.cfdw` audit ledger (`2026-12-27`) · repairs scheduled across Wave-7 tracks `T1` and `T2`
- **Severity / tier:** T1/T2 (blocks 3D OpenFOAM RANS execution on high-taper/corner-rounded wings and blocks realistic `600–750 cm²` wingfoil synthesis).

---

## Defect A — OpenFOAM `StructuredWingMesh` failure on `"D:\test foils\foil-1.cfdw"`

### 1. Evidence & reproduction (`Verified`)
Inspected `"D:\test foils\foil-1.cfdw"` (`r33`, `"Elliptical Anhedral Wave Carver"`, `900 mm` span, `864 cm²`, `AR 9.37`, `tip open`) and live WSL2 run directory `%LOCALAPPDATA%\CFD Workbench\cfd-runs\20261227T141616Z-49a84332\runs\34138da767687f0039407f95c16be78a6a00e178bc9b34219b82a235fb4b8851`:
- `constant\cfdw\wing.foil` geometry: `half_span = 0.45 m`, `rootChord = 0.150 m`, **`tipChord = 0.01101 m` (`11.01 mm`, `7.34%` taper)**, `tipThickness = 8.51%` (`0.937 mm` physical tip thickness), tip anhedral `-33.2 mm`.
- Over the outermost `1.0–2.84 mm` of span (`y = 447.16 -> 450.00 mm`), CAD-rounded planform tip corners drive local leading-edge slope `dX/dY = +3.17` (**`72.5°` local sweep**) and trailing-edge slope `dX/dY = -3.50` (**`-74.0°` forward rake**).
- `log.checkMesh` + `MeshGateEvaluator` failures on the `7,510,146`-cell mesh:
  1. **`MaxAspectRatio = 1535.862` (`52` cells `> 1000` OpenFOAM `checkMesh` hard limit)** -> `FailedCheckMeshCount = 1`.
  2. **`MaxNonOrthogonalityDeg = 89.424614°` (`230,509` faces `> 70.0°` limit)**.
  3. **`Region 'tip'` prism layer coverage:** `minLayers = 0`, `fractionAtLeast20 = 0.6617` (`< 0.95` gate), `fractionAtLeast10 = 0.9948` (`< 1.0` gate).

### 2. Verified root causes in `StructuredWingMesh.cs`
1. **Unbounded `1 / tip` trailing-edge amplification (`StructuredWingMesh.cs:295–303`):** `Options.ForWing` calibrated `tip = tipChord / 0.12` for `50–120 mm` tips (`FR-083`). At `tipChord = 0.01101 m`, `1 / tip = 10.90` and `te = 9.18`, inflating `TrailingEdgeSpacingChords` (`0.0275`) above `MaxSpacingChords` (`0.015`) and distorting the TE wake fan.
2. **Uncapped core cell count & coarsening at sub-millimeter tip thickness (`StructuredWingMesh.cs:402, 540`):** Packing `M >= 16` core cells across a `0.468 mm` half-thickness (`29 μm` cell thickness) beside `dy` steps caused cap columns to exceed `CoarsenAbove = 960` immediately at `kTip`, dropping `tip` boundary layers to `0` on `33.8%` of cap faces and spiking cell aspect ratio to `1535.9`.
3. **`74°` local planform rail slope across `y = const` station planes (`StructuredWingMesh.cs:394–398, 535`):** Un-relaxed in-plane C-grid/core coordinates across the final `3 mm` of corner-rounded span sheared cell centers `89.4°` relative to `y = const` spanwise face normals, while `MorphSpanMeters = 0.5` / `MorphEaseInMeters = 0.015` remained sized for a `120 mm` tip rather than an `11 mm` tip.

### 3. Node-pin preservation & phased repair (`Track T1`)
- All 10 existing pinned meshes in `StructuredWingMeshTests.cs` (`NodePins`) have `tipChord >= 0.070 m` and linear rail slope `|dX/dY| < 0.35`.
- Activate narrow/high-rake tip adaptation strictly when `tipChord < 0.048` or local outer-span rail slope `|dX/dY| > 0.55`: cap `te` spacing ratio below `MaxSpacingChords`, scale `CoreCells` / `MorphSpanMeters` / `MorphEaseInMeters` / `TipStationSpacingMeters` with narrow tip chord & thickness so zero cap faces trip `CoarsenAbove` at the tip wall, and apply smooth spanwise rail-slope relaxation on interior/outer C-grid lines while preserving wall geometry fidelity (`R5` bbox within `0.3 mm`, area within `1%`).
- Verify via `OpenFoamQuality.Measure` on `foil-1.cfdw` AND full WSL2 `openfoam2512` `structuredMesh -> checkMesh -> MeshGateEvaluator -> simpleFoam` execution.

---

## Defect B — False `"Infeasible"` & `850–1,050 cm²` over-sizing on `650–700 cm²` modern wingfoils

### 1. Evidence from `foil-1.cfdw` embedded audit ledger (`entries #1–#9`, `Verified`)
- Candidate `700 cm²` (`90 kg` rider + `8 kg` kit, `12–25 kn` wind / `8–25 kn` brief) failed with:
  - `ANA-PROFILE-DRAG-MISSING-CD:ANA-POLAR-ALPHA-OUTSIDE` at `trim angle 8.91 deg, local angles [4.50..7.41 deg]`.
  - High-speed tip unloading / cavitation margin `-1.3662 < 0` at `19.5–25 kn` on `-1.5°` washed-out cambered sections.
  - `InfeasibleParameterGriller` recommended `850–1,050 cm²` and `960–1,020 mm` span.

### 2. Verified root causes (`Track T2`)
1. **`IPolarSource.AvailabilityCode` (`src/CfdWorkbench.Analysis/IPolarSource.cs:33`) vs `NeuralFoilPolarSource.BracketFlags` (`NeuralFoilPolarSource.cs:151`):** `BracketFlags` explicitly documents `AlphaMinDeg..AlphaMaxDeg = -6..+6°` as *"Flags, never refusals: the point is computed"*, while `TrainingAlphaMaxDeg = 28.6°` is the actual network training limit (`Labels.cs:342`). Mapping `"alpha outside the validated -6..+6 degrees"` to `AvailabilityCode = "ANA-POLAR-ALPHA-OUTSIDE"` caused `StripCoupler` to null out `Cd` whenever `|alphaEff| > 6.0°`, prematurely killing valid unstalled takeoff trim (`6.1°–11.5°`).
2. **Excessive default washout (`-1.4°..-1.6°`) in `OfflineWingStrategist.cs` & `InfeasibleParameterGriller.cs`:** Drove `outerPanelClAtVMax < 0` (`WING-GUARD-TIP-LIFT`) and lower-surface leading-edge suction spikes at `20–25 kn`.
3. **Un-pumped `1g` steady equilibrium applied to true wind speed / pump-release water speed:** Ignored hand-wing vertical unweighting (`~18%`) + dynamic pump release (`CL_pump_eff <= 1.28`) and apparent-wind cruise multiplication (`1.35–1.85×` wind speed).

### 3. Sibling sweep & repair plan (`Track T2`)
- Keep `OutsideBracketReasons` (`"alpha outside the validated -6..+6 degrees"`) 100% intact for provenance honesty (`PolarSeamTests.DerivedFlags`), while keeping `PolarResult.AvailabilityCode` `null` for computed pre-stall angles inside the safe attached aerodynamic envelope (`[-12°, +14°]`) when `Sample.Converged` is true (still refusing `Re` outside `[50,000, 1,000,000]` as pinned by `PolarSeamTests.ReOutside`).
- Calibrate `StudioBriefExtractor`, `InfeasibleParameterGriller`, `OfflineWingStrategist`, `ByokWingStrategist`, and `CouncilContextPacketBuilder` with modern `KT / F4 / F-One / AXIS` benchmarks, pump-release vs apparent-wind cruise speed mapping, `-0.3°..-0.8°` washout defaults, and the 9-preset `WingfoilOutlineCatalog`.
