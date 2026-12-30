---
id: kb-mwb-benchmarks-outlines-and-sizing
title: "Modern wingfoil front-wing specifications (KT, F4, F-One, AXIS), 90+ kg @ 10 kn sizing mechanics, and clean-room outline inventory"
type: knowledge
status: active
owner: "@neon-wave7-coordinator"
phase: knowledge
tags: [wingfoil, kt-solus, kt-atlas, kt-nomad, f4-orca, f-one-sk8, f-one-eagle, axis-art-pro, axis-fireball, axis-spitfire, axis-surge, outlines, sizing]
links:
  - { to: kb-modern-wingfoil-benchmarks, rel: refines }
  - { to: kb-hydrofoil-3d-wing-optimization, rel: relates-to }
  - { to: kb-hw-foil-section-catalog, rel: depends-on }
  - { to: kb-mwb-front-wing-measurements, rel: relates-to }
review-by: "2027-06-27"
summary: >-
  Detailed public specification tables for KT Foiling, F4 Foils, F-One, and AXIS Foils front wings;
  quantitative takeoff-vs-cruise hydrodynamic balance explaining 650 cm² foils under 90+ kg riders in
  10 kn wind; and 9 clean-room parametric planform outline presets for CFD-Workbench's catalog and AI Council.
---

# Modern wingfoil specifications, `90+ kg` @ `10 kn` sizing physics & outline inventory

## 1. Public manufacturer benchmark tables (2025–2026 generation)

All dimensional rows below are compiled from public manufacturer specification sheets (**`Verified` public macro dimensions**; thickness ratios marked **`Inferred`** where manufacturers publish qualitative profile class rather than exact millimeter thickness).

> **Check of 2026-12-30:** no source was found for any `t/c` value in these tables, so every one keeps its `Inferred` label. They are also low. All 44 production wings with a published thickness are at 9.8 % of the root chord or more, and the nine with `AR` 11 and more are at 10.4 % to 13.4 %. Those 44 are other brands (Sabfoil 35, AK 5, GONG 4), so this does not disprove the values; it says not to lean on them. See [front-wing-measurements.md](front-wing-measurements.md).

### 1.1 KT Foiling (`Solus`, `Atlas`, `Nomad` — Kane de Wilde / Jason Diffin)

| Model | Target discipline | Sizes ($\text{cm}^2$) | Highlighted `85–95 kg` benchmark size | Span ($\text{mm}$) | $AR$ | Planform, camber & section architecture |
|---|---|---|---:|---:|---:|---|
| **KT Solus** (UHM Carbon) | Light-wind efficiency, DW, fast freeride glide | `565, 650, 775, 930, 1110` | **`650 cm²`** *(user reference)* / `775 cm²` | **`955`** (`650`) / `1040` (`775`) | **`14.0`** (constant) | Constant `AR 14`; **reflexed center profile** (low $|C_{m0}|$, low cruise drag) morphing into **thinner high-camber outer panels/tips** so narrow tips keep positive lift and stall forgiveness without heavy washout (`Verified` KT spec; `t/c ≈ 9.2% -> 7.8%` `Inferred`). |
| **KT Atlas** (HM Carbon) | All-round high-glide freeride, swell & upwind/downwind | `570, 680, 790, 960, 1130, 1340` | **`680 cm²`** / `790 cm²` | **`850`** (`680`) / `920` (`790`) | **`10.6–10.7`** | *Advanced High Camber* rear-balanced low-sweep outline; ultra-low stall speed allowing riders to drop **1–2 sizes smaller** (`150–250 cm²` less area) than legacy wings while cruising at `13–24 kn` (`Verified` KT spec; `t/c ≈ 10.0% -> 8.4%` `Inferred`). |
| **KT Nomad** (HM Carbon) | Wave carving, powered swell, breach-tolerant surf | `700, 830, 980, 1160` | **`700 cm²`** (`7.4–29.5 kn` rated water speed) | **`780`** (`700`) / `860` (`830`) | **`8.7–8.9`** | Swept leading edge + **inflected outer wingtips** creating a spanwise ventilation air-dam when tips breach during banked cutbacks (`Verified` KT spec; `t/c ≈ 10.4% -> 8.6%` `Inferred`). |

### 1.2 F4 Foils (`GP Orca` — High-Modulus Pre-Preg Series)

| Model | Target discipline | Sizes ($\text{cm}^2$) | Highlighted `85–95 kg` benchmark size | Span ($\text{mm}$) | $AR$ | Planform, camber & section architecture |
|---|---|---|---:|---:|---:|---|
| **F4 GP Orca** (HM Carbon) | High-speed freeride, downwind swell, light-wind efficiency | `530, 600, 685, 800, 900` | **`685 cm²`** / `800 cm²` | **`920`** (`685`) / `995` (`800`) | **`12.0–12.3`** | Thin high-camber low-drag Eppler-inspired pressure-recovery profile (`t/c ≈ 9.4% -> 8.0%` `Inferred`), smooth elliptical-bell taper (`λ ≈ 0.24–0.28`), subtle gull/anhedral tip drop for high-speed stability up to `26+ kn` (`Verified` F4 spec). |

### 1.3 F-One Foils (`SK8 HM`, `Eagle HM`, `Seven Seas`)

| Model | Target discipline | Sizes ($\text{cm}^2$) | Highlighted `85–95 kg` benchmark size | Span ($\text{mm}$) | $AR$ | Planform, camber & section architecture |
|---|---|---|---:|---:|---:|---|
| **F-One SK8 HM** (100% HM) | Pure surf carving, pocket turns, powered wing-surf | `550, 650, 750, 850, 950, 1050` | **`650 cm²`** / **`750 cm²`** | **`725`** (`650`) / **`775`** (`750`) | **`8.0–8.1`** | Compact swept surf outline + ** subtle W/inflected tip fence** that lets a tip pierce the surface and re-enter without ventilating the mid-span suction peak (`Verified` F-One spec; `t/c ≈ 10.2% -> 8.5%` `Inferred`). |
| **F-One Eagle HM** | High-speed cruise, upwind VMG, open-ocean glide | `590, 690, 790, 890, 990, 1090` | **`690 cm²`** / `790 cm²` | **`820`** (`690`) / `865` (`790`) | **`9.5–9.7`** | Thin low-drag cruise-bucket profile, straight trailing edge with swept elliptical leading edge, upturned/fenced micro-winglets (`Verified` F-One spec; `t/c ≈ 9.0% -> 7.8%` `Inferred`). |
| **F-One Seven Seas** | Accessible light-wind DW & early-planing freeride | `1000, 1100, 1200, 1300` | `1100 cm²` (entry DW only) | `940` (`1100`) | `8.0` | Forgiving moderate-AR entry downwind geometry with trailing-edge fences (`Verified` F-One spec). |

### 1.4 AXIS Foils (`Spitfire`, `ART v2`, `ART Pro`, `Fireball`, `Surge`)

| Model | Target discipline | Sizes ($\text{cm}^2$) | Highlighted `85–95 kg` benchmark size | Span ($\text{mm}$) | $AR$ | Planform, camber & section architecture |
|---|---|---|---:|---:|---:|---|
| **AXIS Spitfire** | Dedicated wave & swell carving | `628 (620)` to `1310 (1180)` | **`721 cm²`** (`Spitfire 670`) / **`815 cm²`** (`720`) | `670` / `720` | **`6.3–6.5`** (up to `9.1` on larger spans) | Elliptical chord distribution on a **straight median line (`0°` quarter-chord sweep)** with progressive anhedral for zero pitch surge during hard rail carves (`Verified` AXIS spec). |
| **AXIS ART v2** | All-round high-aspect freeride & swell | `674 (819), 790 (879), 900 (939), 1009 (999)` | **`674 cm²`** (`ART v2 819`) | **`819`** | **`10.0`** | Constant `AR 10.0`, refined low-bubble tapered tips (`λ ≈ 0.25`), balanced camber (`t/c ≈ 9.5% -> 8.2%` `Inferred`, `Verified` macro spec). |
| **AXIS ART Pro** (HM) | Fast DW race, light-wind glide, high VMG | `582 (801), 634 (851), 686 (901), 768 (951)` | **`634 cm²`** (`851`, `93 mm` root) / **`686 cm²`** (`901`, `95 mm` root) | **`851`** / **`901`** | **`11.6–12.0`** | Ultra-thin (`t/c ≈ 8.2–8.8%` `Inferred`) straight-median planform requiring HM/UHM mast & fuselage stiffness (`Verified` AXIS spec). |
| **AXIS Fireball** (UHM) | High-camber UHM fast DW & light-wind pump/wing | `604 (880), 689 (940), 758 (1000)`+ | **`604 cm²`** (`880`, `93 mm` chord) / **`689 cm²`** (`940`, `100 mm` chord) | **`880`** / **`940`** | **`12.8`** (up to `20.1` on `1750`) | Combines high-lift cambered section with ultra-thin UHM carbon layup so a **`604–689 cm²`** wing lifts as early as legacy `900+ cm²` foils (`Verified` AXIS spec). |
| **AXIS Surge** | Tight-pocket surf & whitewater stability | `620–950 cm²` class | **`~680–760 cm²`** | `740–840` | `8.2–9.4` | **Moustache (compound gull/W) front-view arch** + surf taper: inboard dihedral rise near mast transitioning into drooped outer anhedral tips for whitewater roll recovery and tight radius carving (`Verified` qualitative topology; exact mm `Inferred`). |

---

## 2. Hydrodynamic resolution of the `90+ kg` rider on a `650 cm²` KT Solus in `10 kn` wind

Why did legacy steady-equilibrium formulas claim a `90+ kg` rider (`98 kg` / `961 N` with wet wetsuit, harness, `88 L` board, and foil) could not fly a `650 cm²` wing in `10 kn` of wind and recommend `850–1,050 cm²`?

### 2.1 Four coupled physical mechanisms (`Verified` equations + `Inferred` human-pumping parameters)

1. **True wind speed $\neq$ on-foil board speed (`Apparent-Wind VMG Multiplication`):**
   - A `650 cm²`, `AR 14.0` wing (`KT Solus 650`) has total foil-system $L/D \approx 13\text{–}17$ (front wing $L/D \approx 19\text{–}24$).
   - Once released onto foil in `10.0 kn` (`5.14 m/s`) true wind, total hydrodynamic drag is only `58–74 N` (`6.0–7.5 kgf`). A `5.5–6.0 m²` hand-wing easily balances `65 N` drag while accelerating the rider to **`13.5–18.5 kn` board speed (`1.35–1.85×` true wind speed)** across/up/downwind!
   - At `14.5 kn` (`7.46 m/s`, $q = 28,530\text{ Pa}$), required steady `1g` wing lift coefficient on `650 cm²` ($S = 0.065\text{ m}^2$) is:
     $$C_{L,\text{cruise}}(14.5\text{ kn}) = \frac{961\text{ N}}{28,530\text{ Pa} \times 0.065\text{ m}^2} = \mathbf{0.518}$$
     right in the center of the low-drag laminar bucket!
2. **Pumped Takeoff Unweighting & Dynamic Heave Kinematics (`Release Mechanics on an 88 L Board`):**
   - An `88 L` board floats `~88 kg` statically (`~90%` buoyancy for a `90+ kg` rider), allowing the rider to stand, sheet in a `5.5–6.5 m²` wing during a `10–12 kn` puff, and pump both wing and board at `~2.0–2.4 Hz`.
   - When the hand-wing is canted `20°–30°` overhead during takeoff pumping, its vertical lift component supports **`~15–22%` (`145–210 N`)** of system weight (`F_foil_release ≈ 750–815 N`), while `3–5` board/leg pump strokes accelerate hull+foil relative flow to **`10.2–11.2 kn` effective water speed** (`5.25–5.76 m/s`, $q = 14,125\text{–}17,005\text{ Pa}$), with downward leg extensions adding `+1.2..1.5 m/s` transient plunge velocity (`effective α_plunge` reaching $C_{L,\max} \approx 1.22\text{–}1.35$ on high-camber UHM sections).
   - At `10.8 kn` release speed with `18%` hand-wing vertical unweighting (`788 N` net foil load):
     $$C_{L,\text{release}}(10.8\text{ kn}) = \frac{788\text{ N}}{15,812\text{ Pa} \times 0.065\text{ m}^2} = \mathbf{0.767}$$
   - Even after leveling off into un-assisted `1g` slow-jibe/lull minimum flight at **`10.5–11.0 kn` water speed** (`961 N` full load):
     $$C_{L,1\text{g}}(10.8\text{ kn}) = \frac{961\text{ N}}{15,812\text{ Pa} \times 0.065\text{ m}^2} = \mathbf{0.935}, \qquad C_{L,1\text{g}}(10.2\text{ kn}) = \mathbf{1.048}$$
     Both `0.935` and `1.048` are completely achievable on high-camber / reflex-center hydrofoil profiles (`α_trim ≈ 6.8°–9.2°`) **once the false `6.0°` `ANA-POLAR-ALPHA-OUTSIDE` hard refusal is removed!**
3. **Why `8.0 kn` in `"8 to 25 kn foiling velocity"` Must Be Modeled as Pumped-Release Water Speed (or Adjusted Effective Takeoff Load) Rather Than Un-Pumped `1g` Steady Flight:**
   - Un-pumped `1g` steady flight at `8.0 kn` (`4.115 m/s`, $q = 8,680\text{ Pa}$) with `961 N` on `650 cm²` mathematically demands $C_L = 1.703$, which exceeds physical 3D finite-wing $C_{L,\max}$ (`~1.28–1.35`) of *any* non-flapped hydrofoil.
   - When an advanced rider specifies `600–800 cm²` area alongside `"8–25 kn"` or `"10 kn wind"`, `8–10 kn` represents **pump-assisted board release / displacement-to-foil transition** (where hull buoyancy + hand-wing vertical unweighting + dynamic heave pump factor carry part of static `1g` load, or steady `1g` trim starts at $V_{\text{min},1\text{g}} = \sqrt{2 W / (\rho S C_{L,\max,3\text{D}})} \approx 9.8\text{–}10.6\text{ kn}$).
4. **High-Speed Washout Moderation (`-0.3°..-0.8°` vs `-1.5°..-2.5°`):**
   - At `22–25 kn` (`q = 65.6–84.7 kPa`), a `650–700 cm²` wing operates at $C_L = 0.16\text{–}0.22$. Legacy `-1.5°` geometric washout forced the tips below zero lift ($C_{l,\text{tip}} < 0$), tripping `WING-GUARD-TIP-LIFT` and lower-surface leading-edge cavitation spikes. Modern `AR 8.5–14` carbon wings restrict geometric washout to **`-0.25°` to `-0.85°`** and use tip profile camber/reflex tailoring instead.

---

## 3. Clean-room parametric Planform Outline Inventory (`WingfoilOutlineCatalog`)

To augment both the interactive catalog (`CatalogDialog`) and AI Council / offline strategy synthesis under strict `COMMIT-02` compliance, CFD-Workbench defines **9 clean-room parametric outline presets**:

| Preset ID | Display name | Benchmark inspiration (macro class only) | Default $AR$ band | Taper $\lambda$ | Quarter-chord sweep | Arch family & angle | Default washout | Matched `Gen` catalog station stack (root / mid / tip) |
|---|---|---|---:|---:|---:|---|---:|---|
| `reflex-glider-ar14` | **Ultra-High-AR Reflex Glider** | KT Solus (`AR 14`) class | `12.5–14.2` | `0.26` | `1.5°` | Anhedral `-2.2°` | `-0.30°` | `cfdw-glide-root-115` / `cfdw-speed-082` / `cfdw-dw-092` |
| `high-camber-glider-ar106` | **High-Camber Low-Sweep Glider** | KT Atlas (`AR 10.6`) class | `9.8–11.2` | `0.28` | `2.2°` | Gull `-3.2°` | `-0.50°` | `cfdw-glide-root-115` / `cfdw-dw-105` / `cfdw-tip-ramp-084` |
| `eppler-high-aspect-ar12` | **Pressure-Recovery High-Aspect** | F4 GP Orca (`AR 12`) class | `11.0–12.5` | `0.25` | `2.5°` | Gull `-3.0°` | `-0.45°` | `cfdw-dw-105` / `cfdw-dw-092` / `cfdw-tip-ramp-084` |
| `inflected-surf-carver-ar87` | **Swept Inflected-Tip Surf Carver** | KT Nomad (`AR 8.7`) / F-One SK8 (`AR 8.1`) class | `7.8–9.2` | `0.24` | `5.0°` | Gull `-4.8°` | `-0.75°` | `cfdw-surf-118` / `cfdw-surf-105` / `cfdw-tip-ramp-084` |
| `moustache-wave-carver-ar85` | **Moustache Compound-Arch Carver** | AXIS Surge / W-arch surf class | `8.0–9.6` | `0.23` | `4.2°` | Moustache `-4.5°` | `-0.70°` | `cfdw-surf-118` / `cfdw-surf-105` / `cfdw-tip-ramp-084` |
| `thin-speed-glider-ar97` | **Thin-Bucket Speed & Upwind Glider** | F-One Eagle (`AR 9.7`) class | `9.2–10.4` | `0.27` | `3.2°` | Anhedral `-3.0°` | `-0.45°` | `cfdw-dw-105` / `cfdw-speed-082` / `cfdw-race-085` |
| `straight-median-pro-ar12` | **Straight-Median Zero-Sweep Glider** | AXIS ART Pro (`AR 11.6–12`) / Fireball (`AR 12.8`) class | `11.2–13.0` | `0.27` | `0.0°` | Anhedral `-2.5°` | `-0.35°` | `cfdw-dw-105` / `cfdw-race-085` / `cfdw-tip-ramp-084` |
| `straight-elliptic-surf-ar68` | **Straight-Median Elliptical Surf** | AXIS Spitfire (`AR 6.3–7.8`) class | `6.2–8.0` | `0.28` | `0.0°` | Anhedral `-4.2°` | `-0.80°` | `cfdw-surf-118` / `cfdw-surf-105` / `cfdw-dw-092` |
| `bell-dw-endurance-ar10` | **Prandtl Bell Downwind Endurance** | Root-moment-relieved DW bell class | `9.5–11.5` | `0.24` | `3.5°` | Gull `-3.8°` | `-0.45°` | `cfdw-glide-root-115` / `cfdw-dw-092` / `cfdw-tip-ramp-084` |

## 4. Authoritative public sources

- KT Foiling public product specifications (2025–2026): *Solus Carbon UHM* (`AR 14`, `565–1110 cm²`), *Atlas Carbon HM* (`AR 10.5–11.1`, `570–1340 cm²`), *Nomad Carbon HM* (`AR 8.7–9.5`, `700–1160 cm²`) — `https://ktfoiling.com/`.
- F4 Foils public product specifications (2025–2026): *GP Orca HM Carbon Front Wing* (`AR 12`, `530, 600, 685, 800, 900 cm²`) — `https://www.f4foils.com/`.
- F-One public product specifications (2025–2026): *SK8 HM Carbon* (`AR 8.0–8.2`, `550–1050 cm²`), *Eagle HM Carbon* (`AR 9.5–9.7`, `590–1090 cm²`), *Seven Seas* (`AR 8.0`) — `https://www.f-one.world/`.
- AXIS Foils public dimension & comparison matrix (2025–2026): *Spitfire*, *ART v2*, *ART Pro*, *Fireball*, *Surge* — `https://axisfoils.com/`.
- Sharpe, P. D., & Hansman, R. J. (2025). *NeuralFoil: An Airfoil Aerodynamics Analysis Tool Using Physics-Informed Machine Learning* (`arXiv:2503.16323`) — training envelope $\alpha \in [-27.9^\circ, +28.6^\circ]$ vs CFD-Workbench's `[-6°, +6°]` XFOIL spot-check flag (`SPIKE-ANA-1`).
