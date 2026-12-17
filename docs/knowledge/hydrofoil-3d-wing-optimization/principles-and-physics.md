---
id: kb-hydrofoil-3d-wing-principles
title: "Core principles and coupled physics for multi-section 3D hydrofoil wings"
type: knowledge
status: draft
owner: "@neon-foil-proposal"
phase: knowledge
tags: [hydrofoil, physics, multi-section, planform, dihedral, anhedral, twist, cavitation, reynolds, stiffness]
links:
  - { to: kb-hydrofoil-3d-wing-optimization, rel: refines }
  - { to: kb-hw-foil-section-catalog, rel: depends-on }
  - { to: kb-hw-optimization-strategies, rel: depends-on }
  - { to: kb-hw-structures-materials-and-manufacturing, rel: depends-on }
review-by: "2027-06-17"
summary: >-
  Codifies actionable, confidence-labeled hydrofoil engineering principles across five coupled design axes:
  multi-section spanwise foil selection and blending, planform/AR/taper/sweep, dihedral/anhedral/gull arch,
  geometric vs aerodynamic twist, and discipline-level design priors for AI goal-seeking.
---

# Core principles & coupled physics for 3D hydrofoil wing design

Each principle carries a stable rule identifier (`K3D-*`) so AI design hypotheses and Studio CLI narratives can cite it explicitly, along with its confidence label (`Verified`, `Inferred`, or `Flagged`).

---

## 1. Multi-section spanwise foil strategy (`K3D-SEC-*`)

A tapered hydrofoil wing spans a factor of **2× to 5× in local Reynolds number** (`Re(η) = V · c(η) / ν`) and **>10× in local bending moment** (`M(η)`) from root (`η = 0`) to tip (`η = 1`). Optimizing one 2D section at mean chord forces every station into a bad compromise.

| Span Zone | Local Physics & Structural Demand | Target Section Characteristics | Rule ID & Confidence |
|---|---|---|---|
| **Root (`η = 0.00–0.25`)** | Peak bending & torsional moment (`I ∝ c · t³`); highest `Re`; fuselage/mast junction interference pressure drop. | Thicker section (`t/c ≈ 11–14%` depending on span/AR & carbon modulus); moderate, well-behaved suction peak (avoiding sharp LE spikes that compound mast-junction interference); controlled `Cm_0` to cap stabilizer trim drag. | `K3D-SEC-01` *(Verified mechanics; `t/c` band Inferred from `kb-hw-foil-section-catalog` & `kb-hw-structures-materials-and-manufacturing`)* |
| **Mid-span (`η = 0.25–0.75`)** | Generates ~55–65% of total lift; dominates cruise `L/D` and top-speed cavitation onset. | Cavitation-bucket tuned section (`t/c ≈ 8.5–11%`); rooftop or convex velocity profile matched to speed/Re band (`NACA 63/64/66(MOD)` or `cfdw-dw/race/surf-*`); evaluated across both `Ncrit = 2` and `Ncrit = 4` (`kb-hw-foil-section-catalog`). | `K3D-SEC-02` *(Verified Eppler/Shen 1981, Day et al. 2019, Garg 2017/2019)* |
| **Tip (`η = 0.75–1.00`)** | Lowest chord & `Re` (often `< 2×10⁵` at takeoff/low speed, risking laminar separation bubbles); highest local tangential velocity in roll/carve; tip-vortex core & surface-breach exposure. | Thinner (`t/c ≈ 7–9.5%`, subject to TE/layup manufacturing floor `t_TE ≥ t_TE,min`), lower camber (`α_L0` closer to zero for aerodynamic washout), gentle pressure recovery (convex velocity distribution resisting LSB burst and abrupt stall), generous enough LE radius to avoid sharp vortex-induced suction spikes during turns. | `K3D-SEC-03` *(Verified LSB/Re mechanics, Drela 1998, Speer H105 critique; hydrofoil tip-breach tuning Inferred/Flagged)* |

### Spanwise blending, modern section physics & manufacturing rules (`K3D-SEC-04`..`09`, `K3D-MFG-01`)
- **`K3D-SEC-04` (Smooth aerodynamic continuity — `Inferred`):** Blend stations with `C²`/cubic B-spline lofting (`FoilDSL 4.3` authored stations), avoiding abrupt jumps in `x(t_max)` or `x(camber_max)` between adjacent stations (e.g., jumping from forward-camber NACA 230xx to far-aft-camber Eppler E817 creates non-physical intermediate surfaces with distorted pressure gradients).
- **`K3D-SEC-05` (Multi-`Ncrit` fragility & multi-`CL` screening — `Verified` + `[K12]`):** Never select a section from a single `CL` or single `Ncrit`. Screen every candidate across `Ncrit ∈ {2, 4}` (water turbulence band, `kb-hw-foil-section-catalog`) and compare `Ncrit = 2` vs `Ncrit = 9` (`[K12]`) to expose fragile aft-laminar buckets whose drag jumps 30–50% when tripped early in coastal chop (`Flagged` exact jump pending local polar verification).
- **`K3D-SEC-06` (Catalogue-first, bounded 18-param Kulfan CST refinement second — `Verified`):** Start from admitted `Gen` catalog sections (verified provenance, zero licence risk under `COMMIT-02`) before applying bounded 18-parameter Kulfan CST shape deltas (Wahba wiggliness penalty + `analysis_confidence ≥ 0.90`, `kb-hw-optimization-strategies`).
- **`K3D-SEC-07` (Gentle bubble ramps for narrow high-AR wingtips — `Verified` Drela/Selig mechanics; `[K12]`):** On AR `9.5–13` wings where tip chords shrink to `~35–45 mm` (`Re_tip ≈ 1.5–3.5×10⁵` at takeoff/cruise, nearly 4× lower than root), avoid sections with long flat rooftops ending in steep recovery cliffs; use gentle **bubble ramps** (e.g., Drela `AG24–26` or de-cambered `MH 30` archetype) that trip transition smoothly and prevent high-drag LSB bursts.
- **`K3D-SEC-08` (Unloading aft camber for `Cm0` system trim — `Verified` mechanics; numbers `Flagged` `[K12]`):** Evaluate **system trim drag**, not isolated 2D `Cl/Cd`. Heavy aft-loading (`E818` max camber at `67% c`, `Cm0 ≈ −0.08 to −0.11`) forces roughly ~2× stabilizer downward lift on compact `560–700 mm` fuselages at `24 kn` compared to forward-balanced/mildly reflexed sections (`Cm0 ≈ −0.04 to −0.05`, max camber at `35–42% c`, unloading the final `15%` of TE), enabling smaller stabilizers (`140–170 cm²`, `-0.5° to -1.2°` decalage) and flatter front-foot pressure across gusts.
- **`K3D-SEC-09` (Surface ventilation "air dam" vs vapor cavitation — `Verified` mechanism; `-1.5` cap `Flagged` `[K12]`):** On 9–11% foils, straight-line vapor cavitation (`σ ≤ -Cp_min`) typically sits near `29–33 kn` (earlier in 3D fillets or 3–4g turns), whereas **surface ventilation** strikes at **`14–22 kn`** when a breached tip draws atmospheric air into an upper-surface suction spike (`Cp < −1.5`, `[K12]`). Maintaining a moderately rounded LE radius and capping `-Cp_min` across `α = 0°–6°` acts as a hydrodynamic air dam so breached tips re-wet cleanly.
- **`K3D-MFG-01` (Finite beveled trailing edge & root spar/bolt volume — `Inferred`/`Flagged` `[K12]`):** Thicken `0.00 mm` theoretical `.dat` TEs to **`0.4–0.6 mm`** (with a `30°–45°` single-side bevel to stagger von Kármán shedding and prevent tonal "foil hum") and keep root `x(t_max)` around **`33–35% c`** so high-modulus UD spar caps and M6/M8 fuselage fasteners fit cleanly without thinning the aft shear web (`AG24` at `26% c` fails as a root section).

### Concrete three-zone spanwise lofting envelope (`[K12]` — `Inferred` prior, verify via solver)

| Zone (`η` semi-span) | Target `t/c` | Target Camber & `x(t_max)` | Reference Archetypes *(license-clean CST / admitted NACA)* | Role |
|---|---:|---|---|---|
| **Inner Root (`0.00–0.25`)** | `11.0–12.0%` | `2.3–2.5%` forward-mid; `x(t_max) ≈ 33–35% c` | `cfdw-dw-105` (scaled 11.5–12%), `naca-63-412`, CST equivalent of thickened H105 / HQ/W-2.5/11.5 | House UD spar caps & M6/M8 bolts; mild mast-junction suction peak |
| **Mid-Span (`0.25–0.75`)** | `9.0–10.0%` | `2.0–2.3%` (centers drag bucket on 15–19 kn cruise `CL ≈ 0.25–0.42`) | `cfdw-dw-092`, `naca-64-210`, CST equivalent of H105 / MH 32 / HQ/W-2.0/9.5 | Primary elliptical/bell lift load at peak `L/D` & wide bucket |
| **Outer Tip (`0.75–0.98`)** | `8.0–8.8%` | `1.2–1.6%` low-`Re` bubble-ramp + `1.0°–2.0°` washout | `cfdw-race-085` (low-Re tuned) or CST equivalent of AG25/AG26 / de-cambered MH 30 | Unload tip vortex suction peak; prevent LSB burst & wave-turn tip ventilation |

### Foil family comparative reference (`[K12]` reconciled with `kb-hw-foil-section-catalog` & `COMMIT-02`)

| Family | Representative Profiles | Strengths & Best Disciplines | Known Trade-offs / Failure Modes | `Cm0` / Bucket Notes *(Flagged `[K12]` unless Verified in KB 06)* | Repo `COMMIT-02` Posture |
|---|---|---|---|---|---|
| **Eppler 800-series** | E817 (`10.98%`), E818 (`9.37%`), E193 (`10.2%`), E836 strut (`12.64%`) | Flat rooftop cavitation bucket; fast straight-line freeride/jumping (16–28 kn) | Aft camber (`67% c`) drives high `|Cm0| ≈ 0.08–0.11`, heavy trim drag & stance shift; LSB drag `< 2.5×10⁵`; razor TE needs `0.4–0.6 mm` thickening | `Re` sweet spot `5×10⁵–2.5×10⁶` | `Vend` / Pending admission (no UIUC licence) |
| **Speer H-series** | H105 *(~9.1% t/c, ~2.0–2.2% camber Flagged `[K12]`)* | Convex recovery resists ventilation & LSB; higher `V_cav` + lower takeoff than E817; slalom/race/powered swell (18–34+ kn) | Thin native root without scaling to `10.5–11%`; bucket centers `CL ≈ 0.3` (fast for slow wave) | `Cm0 ≈ −0.04 to −0.05`, usable `CL 0.1–0.75` | `Link` / Cite-only (no coordinates/licence) |
| **Hepperle MH series** | MH 32 (`8.7%`, `2.3%` @ `45.7% c`), MH 30 (`7.8%`, `1.7%`) | Broad smooth bubble-ramp polar (`CL 0.2–0.85`); open-ocean downwind & high-AR freeride (root-scaled to `10.5–11%`, paired with MH 30 outboard) | Thin native root; sharper LE requires clean AoA in slow stalled carves | `Cm0 ≈ −0.045 to −0.06` | `Link` / Educational-only site — inspire `cfdw-cst/1` |
| **Girsberger RG series** | RG-15 (`8.9%`, `1.8%`), RG-14 (`8.5%`, `1.6%`) | Very low `|Cm0| ≈ 0.03–0.04`, neutral foot-pressure stability & tiny tails; wingfoil racing / Vmax (20–35+ kn) | Modest `CL_max` (~1.0–1.1); poor sub-12 kn takeoff & slow pump hang-time | Flat polar `CL 0.1–0.6`; root-scaled to `10–10.5%` | Unverified licence — inspire `cfdw-cst/1` |
| **Quabeck HQ/W & HQ/DS** | HQ 2.5/10, HQ 2.0/9, HQ/DS-2.25/10 | Max thickness at `35% c` (deep spar/bolt volume); parametric naming eases spanwise lofting; all-round downwind/freeride/surf-glide | Standard HQ retains moderate aft-loading; use HQ/W or HQ/DS variants in choppy water; not 32+ kn race | Bucket aligns with `15–19 kn` cruise | Unverified licence — inspire `cfdw-cst/1` |
| **Drela Low-Re AG & DAE** | AG24 (`8.4%`), AG25/AG26 tips; DAE-11 (`12.8%`, `6.6%`) | AG24→27 coordinated taper family clean down to `Re = 6×10⁴–3×10⁵` with lightly reflexed aft lower surface; DAE-11 for extreme dockstart/pump | AG24 `26% c` max thickness too thin aft for roots; DAE-11 hits drag/cavitation wall `>15 kn` | Low `|Cm0|`, progressive banked tip stall | UIUC unlicenced — inspire `cfdw-cst/1` tips |
| **Selig/Donovan S/SD** | S7055 (`10.5%`, `3.3%` @ `38.6% c`), SD7037 (`9.2%`) | Forward camber + wind-tunnel bubble ramps give docile high-AoA stall recovery & flat bottom for CNC parting; lightwind/wave carve (8–13 kn) | High camber elevates low-`CL` drag & suction peaks `>24 kn` | Reported `L/D > 105` @ `Ncrit=9`, `~99` @ `Ncrit=5` (`Flagged`) | UIUC unlicenced — inspire `cfdw-cst/1` |
| **NACA 6- & 16-Series** | NACA 63-412, 64-210, 66(MOD)-209, 16-309 | 63-412 robust `12%` yaw-forgiving surf/freeride root; 16-309/66(MOD) deep high-speed cavitation bucket (35+ kn) | LSB drag `< 2.5×10⁵`; laminar bucket collapses in turbulent `Ncrit ≤ 2` chop; 16-series thin LE stalls abruptly | 63-412 design `CL = 0.4`; 16-series `x(t_max) = 50% c` | **`Gen` admitted** (NASA TM 4741 / DTMB 1780 in `catalog.tsv`) |
| **Wortmann FX series** | FX 60-126 (`12.6%`, `3.6%`), FX 63-137 (`13.7%`, `~5.9%`) | Very high `CL_max` (`>1.45`) & massive root structural depth for `>1100 mm` dockstart/pump wings | Severe aft S-cusp `Cm0`, fragile thin TE, abrupt drag wall `>16–18 kn` unless reflexed | Specialized pump roots only | UIUC unlicenced — inspire `cfdw-cst/1` |
| **Custom 18-Param CST / Adjoint** | `cfdw-cst/1` (`cfdw-surf/dw/race-*` + multipoint CST/SU2) | Simultaneously optimizes 4–6 operating points (`CL = 1.0, 0.45, 0.15`) under `-Cp_min`, `Cm0`, and spar-thickness bounds | Unconstrained single-point runs create sharp kinks ("point-design trap") | Lofts `11–12%` root → `8.0–8.8%` bubble-ramp tip | **`Gen` admitted** (native `cfdw-cst/1`, zero licence risk) |

---

## 2. Planform outline, aspect ratio, taper, and sweep (`K3D-PLAN-*`)

### Aspect ratio (`AR = b² / S`) & spanload
- **`K3D-PLAN-01` (Induced vs profile drag balance — `Verified`):** Induced drag scales as `CD_i = CL² / (π · e · AR)`. At low speed / high `CL` (pump, dockstart, light-wind takeoff, downwind glide), induced drag dominates and high `AR` (`10–14+`) pays large gains. At high speed / low `CL` (`CL ≈ 0.10–0.18`, race/speed/high-wind surf), profile drag (`CD_0`) and cavitation dominate; excessive `AR` shrinks chords (lowering `Re`, raising `CD_0`, and driving up bending stress and tip twist).
- **`K3D-PLAN-02` (Elliptical vs Prandtl bell vs Jones root-BM spanload — `Verified`):**
  - *Elliptical load* (`Γ ∝ √(1 − η²)`) minimizes induced drag at fixed span.
  - *Prandtl 1933 bell load* (`Γ ∝ (1 − η²)^(3/2)`, Bowers NASA TP-2016-219072) minimizes induced drag at fixed lift and fixed *integrated* bending moment (+22.5% span, −11.1% induced drag, proverse yaw trend, unloaded tips).
  - *Jones 1950* minimizes induced drag at fixed lift and fixed *root* bending moment (~+15% span, ~−15% induced drag — directly relevant to mast–fuselage–wing joints; must enforce non-negative local lift or optimizer blows up span).
  - **Design rule:** Choose spanload target explicitly from the binding constraint (`max-span` / tight carve → elliptical-ish; `root-stiffness` / high-AR glide → tapered/bell-shifted with unloaded tips).
- **`K3D-PLAN-03` (Taper ratio `λ` & tip-Reynolds floor — `Verified` mechanics; threshold `Inferred`):** High taper (`λ < 0.25`) reduces root bending moment and tip vortex roll inertia, but pushes `c_tip` into low-`Re` laminar-separation regimes and triggers `TipChord.MinimumMeters` / manufacturing layup floors. Check `Re_tip(V_takeoff)` explicitly; round tip corners (`FoilDSL` tip-corner radii) to soften tip vortex roll-up and avoid razor-thin composite tips.
- **`K3D-PLAN-04` (Quarter-chord sweep `Λ` coupling — `Verified` aerodynamics; hydrofoil feel `Inferred`):**
  - Backward sweep shifts the aerodynamic center aft (pitch stability / fuselage balance), delays effective normal-flow speed by `cos Λ` (modest cavitation/Mach-analog delay), adds positive effective dihedral (`ΔC_lβ` proportional to `-CL · sin(2Λ)`), and induces **washout under upward bending** on isotropic or standard-layup carbon wings (passive load alleviation — though excessive sweep adds torsional coupling risk).
  - Forward sweep (or straight leading edge with forward-swept trailing edge) keeps the AC forward for tight-radius surf/wing carving and reduces spanwise outward boundary-layer drift, at the cost of wash-in under bending (requires stiff torsion box).

---

## 3. Dihedral, anhedral, and gull-wing (compound arch) strategy (`K3D-ARCH-*`)

In water, vertical elevation `z(η)` shapes **three coupled effects** absent from simple 2D analysis:

1. **`K3D-ARCH-01` — Roll-yaw stability (`C_lβ`) (`Verified`):**
   - *Positive dihedral (`z` rising toward tip):* Restoring roll moment under sideslip (`C_lβ < 0`); self-righting, stable straight-line tracking, smoother entry for surface-piercing foils, but resists quick bank initiation ("stiff/locked-in" feel).
   - *Negative dihedral / anhedral (`z` drooping toward tip):* Reduces restoring roll moment (`C_lβ` less negative or positive); looser, faster rail-to-rail carving; keeps tips lower relative to the waterline during moderate bank angles and helps offset the effective positive dihedral introduced by backward sweep (`K3D-PLAN-04`).
2. **`K3D-ARCH-02` — Compound / gull-wing arch (`M` or inverted-`W` elevation curve) (`Inferred` from hydrofoil design practice; `Flagged` for quantitative CFD validation):**
   - *Flat or mildly dihedral center (`η ∈ [0, 0.35]`) + progressive anhedral outer panels (`η ∈ [0.35, 0.85]`) + optionally flattened or subtly turned-down tips (`η ∈ [0.85, 1.0]`):* Combines neutral center-line stability and clean mast-junction orthogonality with carving agility and deeper outer-panel submergence.
   - *Tip-down winglets / drooped tips:* Increase local pressure-barrier distance from the free surface and can shift the tip vortex core vertically, but add wetted surface area (`CD_0`) and junction interference drag if poorly filleted (`Inferred`).
3. **`K3D-ARCH-03` — Free-surface proximity & breach recovery (`Verified` physics `Day et al. 2019`, `Aguiar Ferreira et al. 2025`; breach-recovery feel `Flagged`):**
   - Lift drops and wave-making drag rises when submergence `h/c < 5` (`FoilReq` `A5.1` notice). When a tip breaches the air–water interface, an air pocket can ventilate inward along the suction surface. Progressive anhedral + unloaded/washed-out tips (`K3D-TWIST-01`) reduce suction peak near the tip so a momentary breach sheds less lift and re-attaches more cleanly once re-submerged.
   - **Honesty boundary (`COMMIT-01`):** VLM + strip theory models steady dihedral/anhedral lift-vector tilt and roll-yaw derivatives (`Inferred` when implemented), **not** air-entrainment ventilation physics. Ventilation and breach claims require targeted two-phase free-surface RANS (`interIsoFoam`) or physical water testing (`proposal-gpu-accelerated-simulation.md`).

---

## 4. Geometric and aerodynamic twist (washout) strategy (`K3D-TWIST-*`)

Total effective twist is the sum of **geometric twist** `θ(η)` (chordline incidence relative to root) and **aerodynamic twist** `−Δα_L0(η)` (change in zero-lift angle from root to tip due to section camber blending):

- **`K3D-TWIST-01` (Stall progression & root-load relief — `Verified`):** Washing out outer stations (`θ_tip < θ_root`, typically `−1°` to `−3.5°` geometric plus any camber reduction) ensures the inboard wing reaches `CL_max` first (predictable, benign stall warning instead of sudden tip drop), shifts lift inboard (reducing root bending moment `M_root`), and lowers outer-span suction peaks during high-`g` banked turns.
- **`K3D-TWIST-02` (High-speed pressure-side cavitation guard — `Verified` physics, `Garg 2017`; `Inferred` for wingfoil washout caps):** At top-end speed (`V_max`, where required wing `CL` drops to `0.10–0.18`), excessive washout drives outer stations to `Cl_local(η) ≤ 0`. A cambered section at negative lift spikes suction on the **lower (pressure) surface**, triggering premature pressure-side cavitation and a steep induced-drag penalty (outer panels pushing down while the center pushes up).
  - **Design rule:** Bound total washout (geometric + aerodynamic) by checking **both** `CL_takeoff` (inboard-first stall margin) **and** `V_max` (`Cl_local(η) ≥ Cl_min_bucket(η)` and pressure-side `−Cp_min ≤ σ(V_max) − Δσ` across all strips!).
- **`K3D-TWIST-03` (Aeroelastic / hydroelastic bend-twist awareness — `Verified` Garg 2017/2019, `kb-hw-structures-materials-and-manufacturing`):** A swept high-AR wing bends upward under load and twists in the water; geometric jig twist differs from loaded flying twist. Until coupled FSI is in the loop, keep swept high-AR tip-deflection proxies explicit (`Tier-0/Tier-1` sizing-only) and flag high-AR swept designs for future FSI verification.

---

## 5. Discipline-level design prior matrix (for AI hypothesis seeding)

Every numerical band below is an **initial search prior** (`Inferred` from `kb-hw-hydrofoil-workbench` files 04, 06, 09, 12 and practitioner ranges; **Flagged** where discipline speed telemetry is unmeasured). The goal-seeker uses these to construct starting archetypes, never as hard uncheckable truth — deterministic physics always validates and refines them.

| Discipline | Primary Goal | Typical `AR` Prior | Planform & Spanload Prior | Multi-Section Prior (Root → Mid → Tip) | Arch (`z(η)`) & Sweep Prior | Twist (Washout) Prior | Binding Constraints |
|---|---|---|---|---|---|---|---|
| **Pump / Dockstart** | Min sink power at low `V` (`5–11 kn`), high `CL` (`0.5–1.0`) | `10.5–14.5` | Tapered / Prandtl bell-shifted (`λ ≈ 0.30–0.45`) to cap root BM at huge span | Thick structural root (`12–14%`, high `Cl_max`) → cambered mid (`10–11.5%`, e.g. `cfdw-dw-105`/`naca-63-412`) → low-Re LSB-tolerant tip (`8.5–10%`) | Flat center to mild anhedral (`−2° to −4°`); low sweep (`0–4°`) to preserve pitch authority & cap tip twist | `−1.5° to −3.0°` geometric + moderate camber washout | Low-speed `CL_max` stall margin, bending stiffness (`EI`), `Re_tip` floor (`> 1.2×10⁵`) |
| **Downwind / Open-Ocean Glide** | Wide speed-band `L/D` (`9–22 kn`), swell-bump pump + breach forgiveness | `9.5–13.0` | Smooth elliptical-to-bell hybrid (`λ ≈ 0.28–0.42`), rounded tips | Stiff root (`11–12.5%`, `cfdw-dw-105`) → wide-bucket mid (`9–10.5%`, `cfdw-dw-092`) → lower-camber tip (`8–9%`, forgiving stall) | Mild gull-wing (flat/slightly flat center, `−3° to −6°` outer anhedral) for swell-tip clearance & carving; mild sweep (`2–6°`) | `−1.0° to −2.5°` (checked at `22 kn` against pressure-side cavitation) | Multi-point `L/D` across 9–22 kn, root stiffness, top-end `σ`, breach-friendly tip loading |
| **Surf / Prone Carving** | Tight roll-to-rail carving, low-end takeoff (`7–18 kn`), forgiving breach recovery | `6.5–9.5` | Fuller mid/tip chord (`λ ≈ 0.35–0.55`), rounded tips to cap span/roll inertia | High-lift root (`11.5–13%`, `cfdw-surf-118`) → balanced surf mid (`10–11%`, `cfdw-surf-105`) → progressive-stall tip (`8.5–10%`) | Pronounced anhedral or gull-wing (`−5° to −10°`) for loose roll agility & submerged tips in deep carves; moderate sweep (`3–8°`) balanced against anhedral | `−1.5° to −3.0°` for benign inboard stall & unloaded breaching tips | Roll agility / span cap, takeoff `CL_max`, gentle stall progression, 2g wave-drop stiffness |
| **Wingfoil Freeride / Wave** | Balanced takeoff (`9–12 kn`), glide, carve, top-end `22–26 kn` | `8.0–10.5` | Elliptical-ish tapered (`λ ≈ 0.32–0.48`) | Stiff root (`11–12%`, `cfdw-surf-105`/`cfdw-dw-105`) → wide-bucket mid (`9–10.5%`, `cfdw-dw-092`/`naca-64-210`) → clean tip (`8–9%`) | Moderate anhedral (`−4° to −7°`) or soft gull-wing; mild sweep (`2–6°`) | `−1.0° to −2.2°` | Multi-point drag, 25 kn `σ` cavitation margin (`h_ref ≈ 0.45 m`), 2g stiffness |
| **Wingfoil / Kitefoil Race** | Min drag at high speed (`18–35+ kn`), high cavitation inception `V_cav`, upwind VMG | `8.5–12.0` | Clean tapered / elliptical (`λ ≈ 0.25–0.40`), class-rule area floor (GWA `≥ 700 cm²`) | Stiff low-drag root (`9.5–11%`) → thin cavitation-bucket mid (`7.5–9%`, `cfdw-race-085`/`075`, `naca-66mod-209`/`64a210`) → low-camber thin tip (`7–8%`) | Mild dihedral to flat/mild anhedral (`+2° to −3°`) for high-speed tracking & yaw/roll damping; moderate sweep (`4–10°`) for pitch stability & `cos Λ` delay | Small washout (`−0.5° to −1.5°`) — strictly bounded so tips stay positively loaded at 32+ kn (`K3D-TWIST-02`) | Top-end suction & pressure-side cavitation (`−Cp_min ≤ σ − Δσ`), `Re > 1.5×10⁶` polar validity, GWA class box, high torsional stiffness |
