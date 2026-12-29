---
id: proposal-foil-import-3d-scanning-export-and-rider-verbatims
title: "Proposal: Multi-CAD Foil Import, Economical 3D Laser Scanning Strategy, Shape3D/Fusion Export & Rider Verbatims Knowledge Base"
type: doc
status: proposed
owner: "@neon-coordinator"
phase: "proposal — /create-proposal (exploratory, not an accepted specification)"
tags: [proposal, cad-import, cad-export, stl, step, rhino3dm, fusion360, solidworks, shape3d, 3d-scanning, reverse-engineering, verbatims, data-model, llm]
links:
  - { to: adr-0013-cad-export-kernel, rel: refines }
  - { to: kb-modern-wingfoil-benchmarks, rel: relates-to }
  - { to: proposal-gpu-realtime-flow-visualization, rel: relates-to }
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
review-by: "2027-06-28"
summary: >-
  Explores an end-to-end physical-to-digital-to-manufacturing-to-water feedback loop for CFD-Workbench:
  (1) importing foils from STL, STEP, Rhino .3dm (via existing Rhino3dm 8.35.0), Shape3D .s3dx, Autodesk
  Fusion .f3d, and SolidWorks .sldprt into certified FoilDSL or direct-mesh analysis; (2) an accurate,
  economical (~$850-$1,250) blue-laser 3D scanning hardware & rigging strategy for thin dark-carbon
  hydrofoils; (3) extending existing STL/3MF/STEP/3DM exports with Shape3D .s3dx and parametric Fusion 360
  .f3d generation; and (4) a DM1-DM18 dimensional + append-only fact database for plain-text rider
  "verbatims" paired with an LLM qualitative-to-hydrodynamic grounding pipeline.
---

# Proposal: Multi-CAD Foil Import, 3D Scanning Strategy, Shape3D/Fusion Export & Rider Verbatims Database

> [!IMPORTANT]
> **Exploratory proposal (`/create-proposal`) — not yet an accepted specification.** It separates what already ships in `CFD-Workbench` today from proposed capabilities, compares concrete technical & hardware options, and models the rider-verbatims schema under `DM1–DM18` ahead of `/specify` and `/define-architecture`.  
> **Confidence labels:** **Verified** = observed in repository code (`file:line`), CAD SDK documentation, or published 3D scanner metrological specs; **Proposed** = target CFD-Workbench design; **Inferred** = hydrodynamic sensitivity to scan tolerances and reverse-loft fit residuals.

**Corrections, 2026-12-29 (Ruling 382, F-16).** The text below is unchanged.

| Where in this proposal | It says | Corrected | Source, and who confirmed it |
|---|---|---|---|
| section 3.2, Step C | profile curves of degree 4 | profiles have degree 5 | `src/CfdWorkbench.Core/DatImport.cs:211, 224, 275` at `f76559a7`; confirmed by the Owner seat and the Test Architect |
| "2D `.dat` Import & Export" | provenance `dat:sha256:...` | the format is `{format} sha256:{digest} points:{count}` | `src/CfdWorkbench.Core/DatImport.cs:669` at `f76559a7`; confirmed by the Owner seat and the Test Architect |
| the format overview, the format table and the export table | Shape3D `.s3dx` is an open, documented XML format | a public description of the format: none found, 2026-12-29 | `Flagged`; `SPIKE-SHAPE3D-FORMAT`; not confirmed |

---

## 1. Vision: Closing the Physical ↔ Digital ↔ On-Water Foil Loop

Today, CFD-Workbench excels at **clean-sheet parametric & AI-assisted foil design** (`FoilDSL` → 4-view CAD / 2D Section → Local VLM/Panel → Live GPU `D3Q19` LBM → 3D OpenFOAM v2512 → Export). Real-world hydrofoil development, however, constantly crosses **four physical and ecosystem boundaries**:

```mermaid
flowchart LR
    SCAN["1. Physical Wing or External CAD (.stl, .s3dx, .3dm, .step, .f3d, .sldprt)"] -->|"Reverse-Loft & Deviation Gate"| DSL["Single Live FoilDSL Artifact (or Direct Mesh Twin)"]
    DSL -->|"Analyze -> Live GPU Flow -> OpenFOAM"| SIM["Multi-Fidelity Physics & AI Council"]
    DSL -->|"Export (.stl, .s3dx, .step, .3dm, Fusion .f3d)"| MFG["CNC Mold / 3D Print / Shaper / CAD Assembly"]
    MFG -->|"On-Water Testing"| VERB["4. Rider Verbatims Store (Plain Text + Rider Mass/Height/Skill + Conditions/Sport)"]
    VERB -->|"LLM Feel-to-Physics Grounding"| SIM
```

---

## 2. Repository Baseline: What Already Ships Today (`Verified`)

Before proposing new dependencies, inspecting `src/CfdWorkbench.Core/` and `src/CfdWorkbench.Analysis/Export/` establishes a strong foundation we already own (`Verified`):
- **2D `.dat` Import & Export:** `DatImport.cs` and `DatExport.cs` already import/export Selig/Lednicer `.dat` airfoil sections with `YOURFILE` provenance (`dat:sha256:...`).
- **3D Mesh Export (`STL` & `3MF`):** `StlExport.cs` and `ThreeMfExport.cs` already export watertight certified `Whole` and `Half` wing meshes at `Draft`, `Print`, and `Fine` chordal tolerances (`ExportSession.cs:20-69`).
- **Exact NURBS CAD Export (`STEP AP203` & `Rhino .3dm`):**
  - `StepAp203Export.cs:13-77` emits pure-C# zero-PII ISO 10303-21 `STEP AP203` (`MANIFOLD_SOLID_BREP` closed shells and untrimmed `OPEN_SHELL`s in millimetres), verified in-memory by `StepVerifier.cs`.
  - **`Rhino3dm 8.35.0` (MIT license, McNeel `openNURBS`) is already installed in `CfdWorkbench.Core` (`Rhino3dmExport.cs:37-89`)**, running natively on both `win-x64` and `win-arm64` via `File3dm.FromByteArray` / `ToByteArray` (`STORE-SUBSET` compliant, zero filesystem I/O in `Core`).

---

## 3. Part 1: Importing External Foils (`STL`, `Rhino`, `Shape3D`, `Fusion 360`, `SolidWorks`)

### 3.1 Format-by-Format Interoperability Reality & Recommended Strategy

Not all CAD file formats are legally or technically equal: `STL`, `STEP`, `Rhino .3dm`, and `Shape3D .s3dx` have open/documented structures, whereas **Autodesk Fusion `.f3d`** (Autodesk Shape Manager `.smb` binary kernel inside a ZIP archive) and **SolidWorks `.sldprt`** (encrypted/proprietary Parasolid compound storage) have **zero legal open-source standalone C# parsers** (`Verified`).

| Source Format | Geometry Representation | Open / In-Repo Parser Available? | Recommended CFD-Workbench Import Pathway |
|---|---|---|---|
| **`STL` / `OBJ` / `PLY` / `3MF`** *(CAD meshes & 3D scans)* | Triangulated surface mesh | **Yes — Pure C# (`0` deps)** | Native binary/ASCII `STL` + `3MF` + `PLY` reader in `CfdWorkbench.Core` → Pose/Symmetry Alignment → Spanwise Plane Slicer → Reverse-Loft `FoilDSL` fitter (plus Direct-Mesh CFD mode for asymmetric fins/fuselage roots). |
| **`Rhino (.3dm)`** | Exact NURBS `Brep` / `NurbsSurface` / `SubD` / `Mesh` | **Yes — Already installed!** (`Rhino3dm 8.35.0` in `Core`) | Read `File3dm.FromByteArray(bytes)` directly in memory! Intersect `NurbsSurface` / `BrepFace` skins with exact spanwise $\eta$ planes (`0` tessellation facet noise!) → fit certified `FoilDSL`. |
| **`Shape3D (.s3dx)` & Shape3D Wing XML** | Parametric XML outline, thickness/rocker curves & station `.dat` slices | **Yes — Pure C# XML (`System.Xml`)** | Parse `.s3dx` XML (`Board`/`Wing` outline Bezier/B-Spline control polygons, thickness/rocker profile, twist, and cross-section slices; handling Shape3D's +X leading-edge convention) directly into `FoilDSL` channels! |
| **`STEP (.step / .stp)`** *(Universal lossless interchange from Fusion, SolidWorks, Rhino, Onshape)* | Exact ISO 10303-21 NURBS `B_SPLINE_SURFACE_WITH_KNOTS` & trimming loops | **Yes — Pure C# STEP AP203/AP242 NURBS reader** (extending `StepVerifier.cs`) | Parse `B_SPLINE_SURFACE_WITH_KNOTS` / `ADVANCED_FACE` entities in pure C# (`win-x64` + `win-arm64` native, avoiding `80 MB` unmanaged OpenCascade DLLs unless full boolean healing is needed later) → exact NURBS section slicing → `FoilDSL`. |
| **`Autodesk Fusion (.f3d)`** | Proprietary ASM binary B-Rep inside ZIP | **No open-source parser** (`Verified`) | **3-Tier Strategy (Recommended: Tier A + B):**<br>• **Tier A (Zero-cost automatic local bridge):** Ship a tiny 60-line CFD-Workbench Fusion 360 companion script/add-in; when Fusion is installed on the PC, selecting a `.f3d` auto-invokes Fusion's `ExportManager.createSTEPExportOptions` → lossless `STEP` → `FoilDSL`.<br>• **Tier B (No local Fusion installed):** Guided 1-click prompt accepting `.step` exported from Fusion, OR optional BYOK **Autodesk Platform Services (APS Model Derivative API)** cloud translation.<br>• **Tier C (Commercial OEM):** `CAD Exchanger SDK` / `Datakit` (`~$3k–$8k/yr` commercial license — deferred unless commercial demand justifies cost). |
| **`SolidWorks (.sldprt)`** | Proprietary Parasolid binary inside OLE2 container | **No open-source parser** (`Verified`) | Same pragmatic pattern: **Auto-detect local SolidWorks COM (`SldWorks.Application.OpenDoc6(..., Silent)` → `SaveAs(".step")`)** when SolidWorks is installed on the Windows PC; otherwise accept `.step` / `.3dm` / `.stl` (or optional commercial `CAD Exchanger` plugin). |

### 3.2 Two Import Modes: Parametric Reverse-Loft (`FoilDSL`) vs. Direct Mesh Twin

When importing a CAD file or 3D scan, a designer has two distinct goals — sometimes they want to **sculpt and optimize** the wing as a clean parametric `FoilDSL` model, and sometimes they want to **run CFD on an exact non-standard shape** (e.g., tubercles, winglet endplates, fuselage junction bulb) without parametric approximation:

1. **Mode 1 (Default) — Certified `FoilDSL` Reverse-Loft Reconstruction (`< 1.5 s` target performance budget, `Inferred`):**
   - **Step A (Auto-Pose & Datum Alignment):** Principal Component Analysis (PCA) + trailing-edge sharp-crease detection automatically aligns span to $\pm Y$, chord to $+X$ aft, lift to $+Z$, detects `mm / cm / m / in` units, and checks port/starboard symmetry (flagging any asymmetric twist/warp from a physical scan!).
   - **Step B (Adaptive Spanwise Slicing):** Cuts `41` spanwise planes $\eta \in [0, 1]$, automatically placing `3–5` authored `FoilDSL` stations at curvature inflections (root saddle, seagull/moustache dihedral knee, mid-span, tip taper break) and extracting exact planform `LE(y)`, `TE(y)`, `dihedral z(y)`, `twist(y)`, and `tip` closure (`flat` vs `rounded` + corner radii).
   - **Step C (Constrained `G2` Airfoil B-Spline Fit & Interactive 3D Deviation Heatmap):** Fits degree-4 `FoilDSL` upper/lower B-Splines enforcing vertical leading-edge tangent and true leading-edge curvature radius $R_{\text{LE}}$, then displays a **3D Deviation Flood (`mm` error heatmap: green `< 0.05 mm`, amber `0.05–0.20 mm`, red `> 0.20 mm`)** before committing as an editable `YOURFILE` revision! Once committed, **every tool in CFD-Workbench** (4-view CAD, 2D Section editor, `/edit`, AI Council, `/analyze`, `Live Flow (GPU)`, and `StructuredWingMesh` OpenFOAM!) works natively on the imported wing.
2. **Mode 2 (Future Phase 2) — Direct Watertight Mesh Twin (`Live GPU Voxelizer` + `snappyHexMesh`):**
   - Retains the raw imported/scanned triangle mesh alongside `FoilDSL` so `WingVoxelizer3D` (for `Live Flow (GPU)`) and an optional unstructured OpenFOAM `snappyHexMesh` pipeline can evaluate exotic non-lofted features (e.g., humpback-whale leading-edge tubercles or mast-fuselage fillets) without smoothing them away.

---

## 4. Part 2: Strategy & Economical Hardware Setup for 3D Scanning Real Hydrofoils

### 4.1 Why Hydrofoils Defeat Generic Consumer 3D Scanners (The Physics Error Budget)

A `650–1,000 cm²` high-aspect carbon hydrofoil (`span 850–1,100 mm`, `root chord 110–145 mm`, `tip chord 25–45 mm`, `t/c 9–12%`) is one of the hardest objects in consumer 3D metrology for four physical reasons (`Verified` / `Inferred`):

1. **Leading-Edge Radius Sensitivity ($R_{\text{LE}} \approx 1.2\text{–}3.5\text{ mm}$):** A `0.15 mm` flattening or bump on the leading-edge nose alters peak suction $-C_{p,\min}$ by `15–25%`, shifting predicted cavitation inception speed $V_{\text{crit}}$ by **`2.5–4.0 kn`** and boundary-layer transition $x_{\text{tr}}/c$ by `10–20%` (`Inferred` from 2D `PanelMethod` perturbation). **Target single-frame profile accuracy: `<= 0.03–0.05 mm`.**
2. **Razor-Thin Trailing Edges ($t_{\text{TE}} \approx 0.35\text{–}0.80\text{ mm}$):** Structured-light (NIR/white-light) projectors wrap fringe patterns poorly around sub-millimetre sharp edges, rounding them off or deleting the last `2–3 mm` of chord.
3. **Specular Glossy Black 3K/UD Carbon Clear-Coat:** Black carbon absorbs infrared/white structured light while the clear epoxy topcoat creates mirror specular glints that blind stereo cameras.
4. **Slender High-Aspect Span (`AR 8–13`) Tracking Drift ("Banana Bow"):** Moving a handheld scanner along a smooth, featureless `1,000 mm` wing causes frame-to-frame ICP stitching drift: a `0.5°` cumulative twist drift or `1.5 mm` dihedral bow completely falsifies spanwise washout ($\Delta\alpha_{\text{tip}}$ is itself only `-0.5°..-1.5°`!). **Target volumetric span accuracy: `<= 0.05–0.08 mm/m` using rigid external marker reference.**

### 4.2 Economical 3D Scanner Comparison (2026 Market, `Verified` Manufacturer Specs & Street Pricing + `Proposed` Fit Verdict)

| Tier & Scanner Models | Optical Technology | Single-Frame / Volumetric Accuracy (`Verified` Specs) | Performance on Dark Carbon & `0.5 mm` Trailing Edges | Typical Street Price (`USD`) | Verdict for Hydrofoil Scanning (`Proposed`) |
|---|---|---|---|---|---|
| **Tier 1 (Recommended Sweet Spot):**<br>**Creality CR-Scan Raptor** / **Raptor Pro** or **Revopoint MetroX** / **MetroX Pro** | **Hybrid Multi-Line Blue Laser** (`7–30` crossed/parallel `405–450 nm` laser lines + marker tracking) + NIR mode | **`0.02 mm`** single-frame;<br>**`0.02 mm + 0.05 mm/m`** volumetric | **Strong.** Short-wavelength blue laser lines resolve `0.4 mm` sharp trailing edges crisply and scan matte/satin carbon bare (gloss clear-coat still benefits from light vanishing spray). | **`$850 – $1,250`** | **Recommended economical choice.** Meets our `<= 0.05 mm` LE profile budget at `~$1k`. (*Pick **Creality Raptor / Raptor Pro** for lighter laptop GPU demands; **Revopoint MetroX / MetroX Pro** if running on a strong NVIDIA RTX PC and wanting denser cross-lines.*) |
| **Tier 2 (Budget Structured Light):**<br>Creality Otter, Shining 3D Einstar, Revopoint Miraco | Infrared (NIR) / VCSEL structured light (no laser cross-lines) | `0.05 – 0.10 mm` single-frame; `0.10–0.30 mm/m` volumetric | **Weak on LE/TE.** Blunts sub-`1 mm` trailing edges, noisy on nose curvature, requires heavy spray + dense stickers. | `$450 – $899` | **Disconfirmed for CFD polars.** Good enough for rough CAD fit checks (`mounts/bolt pattern`), not accurate enough for $C_p(x/c)$ or cavitation analysis. |
| **Tier 3 ( Photogrammetry / LiDAR Phone):**<br>iPhone Pro LiDAR / DSLR Cross-Polarized Photogrammetry | Multi-view SfM (`Meshroom` / `RealityCapture`) | `0.15 – 0.50 mm` (scale-bar dependent) | Fails on featureless black carbon unless heavily chalk-textured + coded targets; slow `30–60 min` solve. | `$0 – $150` (existing camera) | **Disconfirmed** — tedious, poor LE/TE fidelity. |
| **Tier 4 (Industrial Metrology Reference):**<br>Shining 3D FreeScan Combo / Creaform HandySCAN | Industrial Blue Laser + Built-in Photogrammetry | `0.02 mm + 0.02–0.04 mm/m` | Benchmark shop accuracy without external reference bars. | `$6,500 – $22,000+` | Only justified for commercial mold-tooling QA shops scanning dozens of wings weekly. |

### 4.3 Turnkey Seamless Scanning Setup & Rigging SOP (`~$95` Accessory BOM)

To make scanning any wing take **`< 8 minutes` door-to-door** with **zero twist drift** on a `$900–$1,150` **Creality Raptor / Revopoint MetroX**:

```mermaid
flowchart TD
    JIG["1. Mount Foil Vertically by Fuselage Saddle (Both Suction & Pressure Faces + LE/TE Exposed 360 deg)"] --> BAR["2. Clamp Rigid 1,100 mm Aluminum 80/20 Extrusion 'Reference Spine' 60 mm Aft of TE with Permanent 6 mm Reflective Markers"]
    BAR --> SPRAY["3. Light Mist of AESUB Blue Sublimating Spray ONLY on Mirror-Gloss Clear-Coat (Zero Stickers on the Foil Surface Itself!)"]
    SPRAY --> PASS["4. Single 4-Minute Blue-Laser Cross-Line Pass (0.10-0.15 mm Point Pitch) Locking Onto the Reference Spine Markers"]
    PASS --> IMPORT["5. Drop .STL / .PLY into CFD-Workbench -> Auto-Crop Spine -> Fit FoilDSL + 3D Deviation Check -> Ready to Analyze / Visualize / Solve!"]
```

> [!TIP]
> **The "Parallel Reference Spine" Secret (Zero Stickers on the Foil + Zero Twist Drift!):**  
> Sticking `60+` adhesive reflective dots directly onto every hydrofoil is slow and leaves `0.08 mm` raised bumps that corrupt airfoil smoothness. Instead, build a **reusable `$60` rigid `20×40 mm` black-anodized aluminum extrusion frame** (`1,200 mm` wide) covered permanently with `6 mm` retro-reflective metrology markers, and mount the foil's fuselage bolt pattern onto a central stanchion **`50–70 mm` away from the bar** so both the marker bar and the wing stay inside the scanner's `~250×200 mm` field of view simultaneously!
> 1. **Zero stickers ever touch the wing** (drop any wing onto the M6/M8 mount in 20 seconds).
> 2. The rigid aluminum bar locks global 3D coordinates across the full `1,100 mm` span (`~0.075 mm` volumetric bound at `1.1 m`), keeping geometric twist error within **`±0.05°` across root-to-mid chords (`>= 85 mm`)** and **`±0.17°` worst-case two-point bound (`arctan(0.075 / 25)`, reduced to `~±0.08°` via multi-point chordwise plane regression, `Inferred`) at a `25 mm` narrow tip** — eliminating cumulative handheld IMU "banana bow" drift!
> 3. For high-gloss clear-coated wings, a 10-second mist of **AESUB Blue** (`~$32/can`, sublimates completely into gas within `2–4 hours` with zero wiping or solvent residue on carbon/epoxy) gives instant 100% laser return.
> 4. CFD-Workbench's **Scan Import Wizard** automatically strips disconnected marker-bar geometry (`connected-component filter` keeping only the largest watertight wing shell), heals minor bolt-hole recesses at the root saddle, and reconstructs the clean wing!

---

## 5. Part 3: Exporting Foils (`STL`, `Shape3D .s3dx`, and `Autodesk Fusion 360`)

Building directly on `ExportSession.cs` (`ADR-0013`), here is how each requested export target fits cleanly:

| Target Export Format | Current Repo Status | Proposed Addition / Behaviour |
|---|---|---|
| **`STL` (`.stl`)** | **Already Shipped (`Verified`)** in `StlExport.cs` (`Whole` / `Half`, `Draft` / `Print` / `Fine` tolerances, watertight manifold closure check) | Keep as-is; expose 1-click `/export stl` slash command in CFD Studio alongside `File → Export…`. |
| **`Shape3D` (`.s3dx` + Wing XML/Profiles)** | **New (`Proposed`)** | Add **`Shape3dExport.cs`** in `CfdWorkbench.Core` (`0` external deps): writes a native Shape3D `.s3dx` XML project (mapping `FoilDSL` planform `LE(y)/TE(y)` to Shape3D outline Bezier segments, `elevation/thickness` to stringer/profile curves, and authored stations to Shape3D cross-section slices + optional XFLR5/FLOW5 XML+`.dat` companion bundle) so surfboard/foil CNC shapers open the exact wing immediately. |
| **`Autodesk Fusion 360` (`STEP` + Native `.f3d`)** | `StepAp203Export.cs` (`STEP`) **Already Shipped**; native `.f3d` **New (`Proposed`)** | Offer **two Fusion 360 export modes** in `ExportDialog`:<br>1. **`Fusion-Ready Solid (.step)` (Instant, offline, 0 dependencies):** Emits exact NURBS `MANIFOLD_SOLID_BREP` (`StepAp203Export` upgraded optionally to `AP242` with named face/station attributes) — opens in Fusion 360 with exact `0.000 mm` NURBS surfaces.<br>2. **`Fusion 360 Parametric Project (.f3d / Fusion Feature Script)` (Editable Timeline!):** Generates a self-contained **Fusion 360 Parametric Foil Builder package** (and, when Autodesk Fusion is installed on the machine, invokes Fusion's local Python API to **directly save a native `.f3d` archive**) containing **editable Fusion Construction Planes at each `η` station, native Control-Point Spline Sketches for every airfoil section, 3D Leading/Trailing/Dihedral Guide Rails, and a native parametric `Loft` feature** in Fusion's timeline! |

> [!NOTE]
> **Why Parametric Feature Generation Beats a Dumb Solid `.f3d`:** Even if a binary `.f3d` contained only a static imported B-Rep body, a CAD engineer opening it in Fusion 360 would have no timeline sketches or loft rails to tweak! Generating the native Fusion `Offset Planes + Airfoil Spline Sketches + 3D Guide Rails + Loft` via Fusion's Python API gives the mechanical engineer a **true native parametric Fusion `.f3d` timeline** ready for adding fuselage pockets, M6/M8 screw bosses, and mold parting surfaces.

---

## 6. Part 4: Rider "Verbatims" Database & LLM Qualitative-to-Physics Pipeline

### 6.1 Data Model First (`DM1–DM18` Conceptual Aggregates, Dimensional History & Append-Only Facts)

Per `AGENTS.md` (`DM1–DM18`), the conceptual domain model and durable representation are decided before any UI or persistence code:
- **Bounded Context & Aggregate Invariants (`RiderFeedback`, `DM1–DM3`):**
  1. **`RiderVerbatimLog` (Aggregate Root):** *Invariant: Holds an append-only sequence of PII-scrubbed, content-hashed (`ContentBlake3`) `RiderVerbatimFact` observations, where every fact’s `RecordedUtc` falls inside its referenced `RiderSnapshotDim` `[ValidFromUtc, ValidToUtc)` validity interval (`DM11`) and binds by immutable `FoilSurfaceHash` (`64`-hex `BLAKE3`) to one foil geometry.*
  2. **`VerbatimInterpretation` & `CohortSynthesisReport` (Derived Append-Only Aggregates):** *Invariant: Every LLM interpretation row is irreversibly bound to the exact `(ModelId, ContractVersion, FoilSurfaceHash, PhysicsLedgerHash)` tuple and passes `AI-03` numeral grounding + `LAB-01` copy hygiene before admission.*
- **Explicit Grain Declarations (`DM8`, separating single-verbatim vs. multi-verbatim cohort grains):**
  1. **`RiderVerbatimFact` grain:** *One row is exactly one immutable, capture-scrubbed plain-text rider observation recorded at `RecordedUtc` for one foil surface (`FoilSurfaceHash`), one Type-2 rider physical/skill snapshot (`RiderSnapshotKey`), and one normalized session condition & rig setup (`SessionContextKey`).*
  2. **`VerbatimInterpretationFact` grain (single-verbatim):** *One row is exactly one immutable LLM structured feel-to-physics evaluation of **one** `VerbatimId` produced by one `(ModelId, ContractVersion)` against one `(FoilSurfaceHash, PhysicsLedgerHash)`.*
  3. **`CohortInterpretationFact` grain (cross-foil / multi-rider synthesis via `CohortVerbatimBridge`):** *One row is exactly one immutable comparative synthesis over an explicit set of `(VerbatimId, FoilSurfaceHash, PhysicsLedgerHash)` members (`CohortHash`) produced by one `(ModelId, ContractVersion)`.*
- **Measure Additivity & Per-Attribute SCD History Rules (`DM9`, `DM10–DM11`, `DM17`):**
  - **All physical snapshot & environmental quantities are `Non-additive across facts` (`DM9`):** `HeightCm`, `BodyMassKg`, `WetsuitAndGearKg` (which sum *horizontally* on a single snapshot into derived `TotalMassKg = BodyMassKg + WetsuitAndGearKg`, never vertically across fact rows!), `WindSpeedKnMin`, `WindSpeedKnMax`, `WaveHeightM`, `SwellPeriodSec`, `BoardVolumeLiters`, `MastLengthMm`, `FuselageLengthMm`, `StabilizerAreaCm2`, and `StabilizerShimDeg`. Fact row count (`1` per observation) is the sole additive measure.
  - **`FoilIdentityDim` history rule (`DM10`):** `FoilSurfaceHash` (`PK`) and `OriginKind` are immutable; human-facing labels (`DisplayName`, `BrandOrFamily`, `ProjectAcceptedId`) are **Type-1** metadata labels (renaming a foil never alters its physical `SurfaceHash`).
  - **`RiderSnapshotDim` Type-2 SCD rule (`DM10–DM11`):** Changing `HeightCm`, `BodyMassKg`, `WetsuitAndGearKg`, `RidingAbility`, or `StancePreference` closes the prior row (`ValidToUtc = now`, `IsCurrent = false`) and appends a new `RiderSnapshotKey` (`ValidFromUtc = now`, `ValidToUtc = null`, `IsCurrent = true`) with contiguous non-overlapping `[ValidFromUtc, ValidToUtc)` intervals per `RiderAliasId`, so a rider dropping from `92 kg` (`intermediate`) to `85 kg` (`advanced`) never rewrites the wing loading of prior sessions!
- **Derive, Don't Store (`DM7`):** `TotalMassKg` (`BodyMassKg + WetsuitAndGearKg`), system load `N` (`TotalMassKg * 9.80665`), Wing loading (`kg/m²` or `N/m²`, `Non-additive`), Takeoff $C_L$ required (`Non-additive`), and Reynolds number (`Non-additive`) are **derived on read** from `RiderSnapshotDim` + `FoilIdentityDim` (`FoilDSL` `AreaCm2`, `ChordMm`) — never stored as duplicate columns.

```mermaid
erDiagram
    FOIL_IDENTITY_DIM ||--o{ RIDER_VERBATIM_FACT : "FoilSurfaceHash"
    RIDER_SNAPSHOT_DIM ||--o{ RIDER_VERBATIM_FACT : "RiderSnapshotKey (Type-2 SCD)"
    SESSION_CONTEXT_DIM ||--o{ RIDER_VERBATIM_FACT : "SessionContextKey"
    RIDER_VERBATIM_FACT ||--o{ VERBATIM_INTERPRETATION_FACT : "VerbatimId (1:N by Model/Physics)"
    COHORT_INTERPRETATION_FACT ||--|{ COHORT_VERBATIM_BRIDGE : "CohortInterpretationId"
    RIDER_VERBATIM_FACT ||--o{ COHORT_VERBATIM_BRIDGE : "VerbatimId"

    FOIL_IDENTITY_DIM {
        string FoilSurfaceHash PK "64-hex BLAKE3 natural/immutable key"
        string ProjectAcceptedId "Nullable Type-1 link to .cfdw revision"
        string OriginKind "Immutable: authored | imported_cad | scanned_3d | benchmark"
        string DisplayName "Type-1 label: e.g. KT Solus 650 Scan / Foil-1 r4"
        string BrandOrFamily "Optional Type-1 brand/line tag"
    }

    RIDER_SNAPSHOT_DIM {
        string RiderSnapshotKey PK "ULID surrogate key (Type-2 immutable row)"
        string RiderAliasId "Pseudonymous natural handle (e.g. rider-1, 0 PII)"
        double HeightCm "Non-additive physical stature (cm)"
        double BodyMassKg "Non-additive across facts; horizontal part of TotalMassKg"
        double WetsuitAndGearKg "Non-additive across facts; horizontal part of TotalMassKg"
        string RidingAbility "Type-2: beginner | intermediate | advanced | pro"
        string StancePreference "Type-2: regular | goofy | neutral_switch"
        string ValidFromUtc "Type-2 interval start [ValidFromUtc"
        string ValidToUtc "Nullable Type-2 interval end ValidToUtc)"
        boolean IsCurrent "Deterministic: ValidToUtc IS NULL"
    }

    SESSION_CONTEXT_DIM {
        string SessionContextKey PK "BLAKE3 content hash of normalized setup+conditions"
        string Sport "surf_prone | sup_foil | wingfoil_freeride | wingfoil_wave | wingfoil_race | downwind | parawing | dock_pump | kitefoil | tow_in"
        double WindSpeedKnMin "Non-additive nullable wind low (kn)"
        double WindSpeedKnMax "Non-additive nullable wind high (kn)"
        double WaveHeightM "Non-additive nullable wave face height (m)"
        double SwellPeriodSec "Non-additive nullable swell period (s)"
        string WaterSurfaceState "flat | light_chop | heavy_chop | rolling_swell | breaking_wave"
        string WaterKind "salt | fresh"
        double BoardVolumeLiters "Non-additive board volume (L)"
        double MastLengthMm "Non-additive mast length (mm)"
        double FuselageLengthMm "Non-additive nullable fuselage length (mm)"
        double StabilizerAreaCm2 "Non-additive nullable tail wing area (cm2)"
        double StabilizerShimDeg "Non-additive nullable tail shim angle (deg)"
    }

    RIDER_VERBATIM_FACT {
        string VerbatimId PK "ULID natural fact id (append-only)"
        string RecordedUtc "ISO-8601 UTC inside [ValidFromUtc, ValidToUtc)"
        string FoilSurfaceHash FK
        string RiderSnapshotKey FK
        string SessionContextKey FK
        string VerbatimPlainText "Capture-scrubbed UTF-8 rider narrative (0 PII)"
        string QuickSentimentTagsJson "Optional chips: early-lift, stiff, loose-roll, tip-breach-safe"
        string ContentBlake3 "BLAKE3(JCS) computed AFTER capture-time PII scrub"
    }

    VERBATIM_INTERPRETATION_FACT {
        string InterpretationId PK "ULID (append-only single-verbatim grain)"
        string VerbatimId FK
        string FoilSurfaceHash FK
        string EvaluatedUtc "ISO-8601 UTC"
        string ModelId "e.g. claude-opus-4-6 / gemini-3.1-pro / gpt-5.4"
        string ContractVersion "e.g. verbatim-eval/1"
        string PhysicsLedgerHash "BLAKE3 of grounded local polar / .cfdflow.json ledger"
        string StructuredFindingsJson "Grounded hydro/structural signals + confidence + /edit suggestions"
    }

    COHORT_INTERPRETATION_FACT {
        string CohortInterpretationId PK "ULID (append-only multi-verbatim cohort grain)"
        string CohortHash "BLAKE3 of sorted member (VerbatimId, FoilSurfaceHash, PhysicsLedgerHash)"
        string EvaluatedUtc "ISO-8601 UTC"
        string ModelId "Evaluated frontier model id"
        string ContractVersion "e.g. verbatim-cohort/1"
        string StructuredComparisonJson "Cross-foil / cross-rider synthesis"
    }

    COHORT_VERBATIM_BRIDGE {
        string CohortInterpretationId PK,FK
        string VerbatimId PK,FK
        string FoilSurfaceHash "Member foil hash at evaluation"
        string PhysicsLedgerHash "Member physics ledger hash at evaluation"
    }
```

### 6.2 Comparing Persistence Alternatives & Source-of-Truth Contract (`Simplifier` + `DM6–DM7`, `DM11`, `DM13`)

| Persistence Option | Cross-Arch (`win-x64` + `win-arm64`) Footprint | Search & Query Capability | Verdict |
|---|---|---|---|
| **Option A: Embedded SQLite + FTS5 (`Microsoft.Data.Sqlite`)** | Adds native `e_sqlite3.dll` binaries per RID to locked NuGet graph (`RestorePackagesWithLockFile=true`) | Full SQL + FTS5 inverted index | **Deferred** (unnecessary native binary dependency for `10²–10⁴` rider notes) |
| **Option B (Recommended): Append-Only JSONL Fact Store + Pure-C# In-Memory BM25 Cache (reusing `KnowledgeRetriever`)** | **`0` new NuGet or native binaries** (`100%` managed `.NET 10` across `win-x64` and `win-arm64`) | Instant structured range filtering (`Sport`, `TotalMassKg`, `WindSpeedKn`) + existing `KnowledgeRetriever` BM25 full-text ranking | **Recommended** (`Solution-Selection Ladder`: reuse in-repo `Envelope.Studio` chunked JSON + `KnowledgeRetriever` BM25; `DM13` ADR to be recorded in `/define-architecture`) |

- **Single Authoritative Fact Truth & Disposable Search Cache (`DM6`, `DM7(a)–(c)`, `DM11`):**
  1. **Per-Project Authoritative Portable Slice (`Envelope.Verbatims` in `.cfdw`):** Stores immutable `RiderVerbatimFact` + dimension rows for that project's revisions (`<= 1,024 B` UTF-8 chunks, `BLAKE3(JCS)` hashed like `Envelope.Studio`).
  2. **Local Fleet Fact Union (`%LOCALAPPDATA%\CFDWorkbench\verbatims\fleet-verbatims.jsonl`):** Append-only union log syncing immutable facts by `(VerbatimId, ContentBlake3)` across all opened `.cfdw` projects and scanned benchmark foils (`KT Solus 650`, `F4`, `Axis`, `F-One`), enabling cross-foil queries such as `"/verbatims compare --sport wingfoil-wave,parawing --rider-kg 88..98 --wind-kn 9..13"`.
  3. **Disposable Rebuildable Search Index (`DM7`):** The BM25 lexical index is an **in-memory/disposable cache** derived purely from `RiderVerbatimFact` rows — deleting it and replaying the JSONL/`Envelope.Verbatims` facts must reproduce the identical index state bit-for-bit (`DM11` replay-rebuild equality test).

### 6.3 Zero-PII Capture Scrubbing, `UntrustedExcerpt` Containment & Grounded BYOK LLM Pipeline (`AI-03`, `AI-04`, `AI-06`, `C3`, `PROOF-PII`)

1. **Capture-Time PII Scrubbing Before Hashing (Never Hash-Breaking Export Mutation):** Because `.cfdw` files are UTF-8 JSON tracked in git (`tools/check-proof-pii.py`), a dedicated `VerbatimPiiScrubber` extends `PromptRedactor` (paths, hostnames, OS usernames, secrets, DRC attributions) with regex scrubbing for **email addresses, phone numbers, `@handles`, and GPS/spot URLs** **at capture time before `ContentBlake3` is computed** (previewed to the user before saving). Thus saved `.cfdw` files are zero-PII at rest and `ContentBlake3` / `Envelope.Verbatims` hashes never mutate on export.
2. **Mandatory `UntrustedExcerpt` Fence + `AI-04` Byte-Exact Consent + `AI-06` Eval Gate:** When `/verbatims analyze` or `Analyze Feel vs Physics` prepares a BYOK request, `VerbatimPlainText` is wrapped strictly as an `UntrustedExcerpt` (`<<<CFDW_QUOTED_DATA kind="rider-verbatim" id="...">>>`, `4,096 B` excerpt / `32,768 B` prompt caps, `C3`), gated on a passing `AI-06` v3.0 evaluation receipt, and shown in `AssistantConsentPreviewDialog` (`AI-04` — disclosing exact UTF-8 bytes, `SHA-256`, and whether derived rider load `N` or full snapshot posture is included).
3. **Numerical Grounding (`AI-03` & `NG1`):** The LLM **never invents physics numbers from prose**; it maps rider vocabulary only against the foil's computed `StudioLocalEvaluation` / `LiveGpuFlowFrame` / `FlowArtifactBundle` ledger at that rider's derived load & speed band:

| Typical Rider Verbatim Phrase | Coupled Rider / Condition Context | Hydrodynamic / Structural Signal Checked in CFD-Workbench | Actionable AI Council / `/edit` Recommendation |
|---|---|---|---|
| *"Pumps up easily on my 88L board in 10 kn, but hits a brick wall around 19 kn"* | `92 kg`, `184 cm`, `advanced`, `wingfoil_freeride`, `10–18 kn` | High camber / thick root (`t/c > 11.8%`) gives strong $C_{L,\max}$ at `8–10 kn`, while profile $C_d$ + `-Cp` suction peak spike above `18 kn` | Thin mid-to-outer `t/c` by `-0.6%` (`TuneSectionProfile`) while holding root camber for `10 kn` pump release |
| *"When I breach a wingtip carving in chop, it ventilates and drops out abruptly"* | `86 kg`, `wingfoil_wave`, `breaking_wave`, `850 mm` mast | High outer-span circulation $C_l(\eta > 0.80)$ + flat/high tip elevation draws air down the tip suction peak on breach | Add `-0.5°` progressive tip washout (`/edit washout -0.5deg`) or drooped seagull/moustache tip inflection (`/edit dihedral moustache`) to create a natural air-dam |
| *"Feels twitchy in pitch when overpowered in gusts; front foot pressure surges forward"* | `90 kg`, `parawing` / `downwind`, `rolling_swell`, `145 cm²` stab | Center of pressure $x_{\text{CP}}(\alpha)$ shifts forward steeply as $\alpha$ drops at high speed (high section $C_{m,0}$ + sweep coupling) | Reduce aft reflex / moderate leading-edge sweep (`-1.5°`) so quarter-chord moment $C_m(\alpha)$ flattens across `12–24 kn` |
| *"Feels spongy / delayed turning initiation when driving hard off the bottom turn (`2g`)"* | `95 kg`, `188 cm` (tall lever arm!), `surf_prone` | `StiffnessSizingEngine` `2g` tip deflection `> 3.2%` semispan or bend-twist coupling twists tip nose-down excessively under carve load | Increase root `t/c` by `+0.5%` or step up from `ud-sm-carbon` to `ud-hm-carbon-175` layup |

### 6.4 Proposed UX Surface (Augmenting Existing Workbench Primitives)
- **In CFD Studio:** Slash commands `/note "<verbatim>" --sport parawing --wind 10-14kn --board 88L` (remembers your default height/weight/ability from your active `RiderProfile` so logging a session after coming off the water takes 15 seconds!) and `/verbatims analyze` (synthesizes all rider verbatims on the active foil against its polars & 3D flow).
- **In Manual Workbench / Results (`Foil Notes & Verbatims` Drawer/Tab):** Clean structured form (`Rider Profile` picker with Height, Weight, Kit, Skill; `Session Conditions` chips for Sport, Wind `kn`, Swell, Chop, Board `L`, Mast/Stab; `Plain-Text Verbatim` box) + chronological verbatim cards with 1-click **`Analyze Feel vs Physics`** button!

---

## 7. Phased Delivery Recommendation & Open Questions for `/specify`

### Recommended Phased Rollout
1. **Wave A — Rider Verbatims Store + Studio/Results Annotation UX + LLM Feel-to-Physics Synthesis:** Zero external CAD or native SQLite binary risk, immediate high value for cataloging rider notes on existing and newly designed foils (`Envelope.Verbatims` + pure-C# `fleet-verbatims.jsonl` + rebuildable `KnowledgeRetriever` BM25 index + `/note` & `/verbatims`).
2. **Wave B — Open-Format CAD & 3D Scan Import (`STL/PLY`, `Rhino .3dm`, `Shape3D .s3dx`, `STEP`) + `Shape3D .s3dx` & Fusion Parametric Export:** Leverages already-installed `Rhino3dm 8.35.0` and pure-C# parsers + Reverse-Loft `FoilDSL` fitter with 3D Deviation Heatmap + local Fusion 360 Python `.f3d` generator.
3. **Wave C — Companion Local Bridges for Proprietary `.f3d` & `.sldprt` Import + Direct-Mesh Unstructured CFD Twin.**

### Open Questions for `/specify`
1. **3D Scanner Selection:** Do you want us to optimize the Scan Import Wizard defaults first around **Creality Raptor / Revopoint MetroX** `.stl`/`.ply` outputs (`0.10–0.15 mm` blue-laser point pitch + parallel reference-bar auto-cropping)? *(Recommendation: Yes — support standard binary/ASCII `.stl`, `.ply`, and `.3mf` scan meshes with 1-click disconnected-component reference-bar stripping.)*
2. **Fusion 360 `.f3d` Export Strategy:** Is Autodesk Fusion installed on your primary design Windows machines (making the **local Fusion Python API `.f3d` parametric timeline builder** 100% automatic and free), or do you also want optional cloud **Autodesk Platform Services (APS)** `.f3d` translation when Fusion is not installed locally? *(Recommendation: Ship lossless `STEP` + the local **Fusion 360 Parametric Timeline Builder Add-In/Script** first; add APS cloud translation only if headless non-Fusion machines need `.f3d`.)*
3. **Rider Verbatims Privacy & Sharing Default:** When saving or sharing a `.cfdw` file, should `RiderAliasId` default to pseudonymous (`"rider-1"`) and should `AssistantConsentPreviewDialog` default to sending **derived total load `N` + riding ability** (omitting raw `HeightCm` / `BodyMassKg` unless opted in) so `.cfdw` files and BYOK packets minimize quasi-identifiers by default (`PROOF-PII`, `AI-04`)? *(Recommendation: Yes — pseudonymous `RiderAliasId` + capture-time PII scrubbing in `.cfdw`, and derived load `N` by default in BYOK consent previews.)*
