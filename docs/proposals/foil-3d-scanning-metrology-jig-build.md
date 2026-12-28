---
id: proposal-foil-3d-scanning-metrology-jig-build
title: "Proposal: Reusable $60 20x40 mm Aluminum Extrusion Metrology Jig for Zero-Sticker 3D Laser Scanning of Hydrofoils"
type: doc
kind: proposal
status: proposed
date: "2026-12-28"
owner: "@neon-coordinator"
phase: "proposal — /create-proposal (exploratory, not an accepted specification)"
tags: [proposal, 3d-scanning, metrology, hardware-jig, aluminum-extrusion, reverse-engineering, hydrofoil, foildsl, cad-import]
links:
  - { to: proposal-foil-import-3d-scanning-export-and-rider-verbatims, rel: refines }
  - { to: kb-modern-wingfoil-benchmarks, rel: relates-to }
  - { to: adr-0013-cad-export-kernel, rel: relates-to }
review-by: "2027-06-28"
summary: >-
  Shop-ready fabrication and metrology proposal for a reusable ~$60 rigid 1,200 mm x 20x40 mm
  black-anodized 6063-T5 aluminum extrusion reference frame permanently populated with an aperiodic
  4-face constellation of 160 6 mm retro-reflective markers and a central 50-70 mm fuselage-bolt
  stanchion. Captures 98%+ of any hydrofoil wing (KT, F4, F-One, AXIS, Armstrong, Sabfoil, North,
  Duotone) alongside 7-15 non-collinear frame markers inside a ~250x200 mm blue-laser scanner FOV
  in a single mount with zero stickers on the wing and <= 0.065 mm RSS structural-thermal frame error.
---

# Proposal: Reusable `$60` `20×40 mm` Aluminum Extrusion Metrology Jig for Zero-Sticker 3D Hydrofoil Scanning

> [!IMPORTANT]
> **Exploratory hardware & workflow proposal (`/create-proposal`) — not yet an accepted product specification.** This document refines §4.3 (*"The Parallel Reference Spine Secret"*) of [Multi-CAD Foil Import, 3D Scanning Strategy, Shape3D/Fusion Export & Rider Verbatims](foil-import-3d-scanning-export-and-rider-verbatims.md) into a shop-ready mechanical design, optical envelope proof, aperiodic marker template, bill of materials, and operating procedure ahead of `/specify` for CFD-Workbench's **Scan Import Wizard**.  
> **Confidence labels:** **Verified** = derived from closed-form Euler-Bernoulli mechanics, 6063-T5 material properties, published Creality CR-Scan Raptor / Revopoint MetroX optical specs, or repository code/benchmarks; **Proposed** = jig fabrication geometry and CFD-Workbench calibration/crop workflow; **Inferred** = multi-brand recessed fuselage pocket clearances where manufacturers do not publish engineering drawings.

---

## 1. Problem Framing, Target Users & Rigging Alternatives (`OPEN`)

### 1.1 The Metrology Bottleneck on High-Aspect Carbon Hydrofoils

Modern high-modulus carbon hydrofoil front wings (`span 725–1,100 mm`, `root chord 90–190 mm`, `tip chord 22–45 mm`, `AR 8.0–14.0`, `Verified` in [kb-modern-wingfoil-benchmarks](../knowledge/modern-wingfoil-benchmarks/index.md)) fail standard tabletop 3D scanning for three coupled physical reasons:

1. **Sticker Contamination of Leading-Edge Radius ($R_{\text{LE}} \approx 1.2\text{–}3.5\text{ mm}$):** Applying `60–90` adhesive `6 mm` metrology dots directly onto a wing takes `15+ minutes` to apply and peel, leaves `0.07–0.10 mm` raised adhesive discs across the suction peak (which must be digitally deleted and bridge-filled, corrupting true $R_{\text{LE}}$ and $x_{\text{tr}}/c$), and wastes `$2–$3` of single-use targets per wing.
2. **Spanwise ICP "Banana Bow" & Twist Drift:** Without external reference targets, sliding a `~250 × 200 mm` blue-laser scanner window along a smooth, featureless `950–1,100 mm` span accumulates frame-to-frame Iterative Closest Point (ICP) drift (`0.4°–0.8°` false washout twist and `1.0–2.5 mm` false dihedral bow — larger than the real `-0.3°..-0.8°` washout of an `AR 10–14` wing!).
3. **Two-Pass Clamping Occlusion:** Clamping a wing tip or mid-span chord in a bench vise shadows `10–15%` of the airfoil skin, forcing two separate half-scans (`Flip A` + `Flip B`) whose manual mesh registration introduces seam steps along the `0.35–0.80 mm` razor trailing edge.

**Intended Users:** Foil designers, custom composite builders, CNC moldmakers, team riders benchmarking production quivers (`KT`, `F4`, `F-One`, `AXIS`, `Armstrong`, `Sabfoil`, `North`, `Duotone`), and CFD-Workbench operators feeding physical wings into `FoilDSL` reverse-lofting and `RiderVerbatimLog` feel-vs-physics correlation.

### 1.2 Comparison of Three Distinct Rigging Architectures

| Criterion | Alternative A: Direct-on-Wing Stickers + Bench Vise | Alternative B: Full 4-Bar Perimeter Cage (`1,250 × 400 mm`) | Alternative C (`Recommended`): Single `20×40 mm` Aperiodic Reference Spine + Central Fuselage Stanchion |
|---|---|---|---|
| **Build Cost (`USD`)** | `$15` (consumable stickers + padded clamp) | `$130 – $175` (`4.2 m` extrusion + 16 brackets + fixture clamps) | **`$56.80` amortized** (`$61.88 – $67.58` zero-leftover retail cart) |
| **Stickers Placed on Hydrofoil** | `60 – 95` dots **every wing** (`0.08 mm` surface bumps) | `0` dots on wing | **`0` dots on wing** (`160` permanent dots stay on anodized bar forever) |
| **Wing Mount & Swap Time** | `15 – 20 min` (degrease, stick, two-clamp flip, peel, IPA clean) | `2 – 3 min` | **`< 30 seconds`** (`2× M6` or `M8` screws into existing fuselage holes) |
| **Unobstructed Single-Mount Surface** | `~85%` (requires unclamp + flip + 2-scan alignment) | `~92%` (front/top perimeter rails block `±65°` LE/TE laser wrap) | **`98.3%`** (`suction + pressure + LE + TE + both rounded tips` in **1 mount**) |
| **Spanwise Volumetric Twist Lock** | Good (`±0.05°`), at cost of airfoil surface contamination | Excellent (`±0.04°`), bulky storage | **Excellent (`±0.05°` root/mid, `±0.08°` tip regression)**; knocks down flat in `60 s` |
| **Simplifier Verdict** | **Disconfirmed** — tedious, corrupts airfoil boundary layer smoothness | **Disconfirmed** — over-built; outer bars occlude oblique laser lines | **Selected** — minimum-part-count structure meeting `<= 0.08 mm` metrology budget |

---

## 2. Coordinate Conventions & Shop Architecture (Diagram 1)

### 2.1 Exact Composition with CFD-Workbench Global Foil Axes (`Verified`)

To compose seamlessly with CFD-Workbench's `FoilDSL` importer ([foil-import-3d-scanning-export-and-rider-verbatims.md §3.2](foil-import-3d-scanning-export-and-rider-verbatims.md)):

- **$+X$ (`Chordwise Aft`):** Runs from the wing **Leading Edge (`LE`, $-X$)** $\to$ **Trailing Edge (`TE`)** $\to$ **`50–70 mm` clear air gap** $\to$ **Reference Spine Forward Datum Face (`-X` bar face)**.
- **$\pm Y$ (`Spanwise`):** Runs along the `1,200 mm` `20×40 mm` reference spine ($Y \in [-600\text{ mm}, +600\text{ mm}]$), with $Y = 0.0\text{ mm}$ locked to the central stanchion symmetry plane ($XZ$), $+Y$ = starboard wingtip ($\eta \in [0, +1]$), and $-Y$ = port wingtip ($\eta \in [-1, 0]$).
- **$+Z$ (`Lift / Thickness`):** Orthogonal to the fuselage saddle datum plane; **$+Z$ faces the Suction (upper) skin**, and **$-Z$ faces the Pressure (lower) skin**.

### 2.2 Diagram 1 — Top (`XY`) & Front (`YZ`) Orthographic Shop Schematic

<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 920 560" width="920" height="560" role="img" aria-label="Diagram 1: Top and Front Orthographic Shop Drawing of the 1200 mm 20x40 mm Hydrofoil 3D Scanning Metrology Jig">
  <defs>
    <marker id="arr" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">
      <path d="M 1 1 L 9 5 L 1 9 z" fill="#88d8c6"/>
    </marker>
    <marker id="arrGold" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">
      <path d="M 1 1 L 9 5 L 1 9 z" fill="#efc576"/>
    </marker>
  </defs>
  <rect x="0" y="0" width="920" height="560" rx="10" fill="#132024" stroke="#355057" stroke-width="2"/>
  <text x="24" y="30" fill="#ebf3f0" font-family="system-ui,Segoe UI,sans-serif" font-size="15" font-weight="700">DIAGRAM 1 — ORTHOGRAPHIC SHOP DRAWING (ALL DIMENSIONS IN MM · SCALE ~1:2.2 SPANWISE)</text>
  <text x="24" y="49" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="11.5">CFD-Workbench Global Frame: +X = Chord Aft · +/-Y = Span [-600..+600] · +Z = Suction/Lift · Spine: 20x40 mm 6063-T5 Black T-Slot</text>
  <line x1="20" y1="60" x2="900" y2="60" stroke="#283e44" stroke-width="1"/>
  <text x="24" y="82" fill="#88d8c6" font-family="system-ui,Segoe UI,sans-serif" font-size="13" font-weight="700">A. TOP PLAN VIEW (XY PLANE — LOOKING FROM +Z SUCTION SIDE)</text>
  <line x1="460" y1="78" x2="460" y2="322" stroke="#3d5c63" stroke-width="1" stroke-dasharray="5,4"/>
  <text x="465" y="92" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="10.5">Y = 0 (Symmetry CL)</text>
  <rect x="244" y="182" width="16" height="106" rx="2" fill="#233136" stroke="#79928c" stroke-width="1.4"/>
  <rect x="660" y="182" width="16" height="106" rx="2" fill="#233136" stroke="#79928c" stroke-width="1.4"/>
  <text x="210" y="302" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10.5">Airy Foot Y=-350 (180mm)</text>
  <text x="598" y="302" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10.5">Airy Foot Y=+350 (180mm)</text>
  <rect x="448" y="138" width="24" height="114" rx="2" fill="#28383d" stroke="#efc576" stroke-width="1.5"/>
  <rect x="446" y="134" width="28" height="68" rx="4" fill="#1e2d31" stroke="#efc576" stroke-width="1.6" stroke-dasharray="3,2"/>
  <line x1="460" y1="143" x2="460" y2="195" stroke="#efc576" stroke-width="4" stroke-linecap="round"/>
  <circle cx="460" cy="168" r="3" fill="#132024" stroke="#efc576" stroke-width="1.4"/>
  <path d="M 164 166 C 215 144, 345 126, 460 125 C 575 126, 705 144, 756 166 C 748 173, 610 183, 460 185 C 310 183, 172 173, 164 166 Z" fill="#1f4e4b" fill-opacity="0.72" stroke="#66ddc8" stroke-width="2"/>
  <text x="292" y="159" fill="#ebf3f0" font-family="system-ui,Segoe UI,sans-serif" font-size="11.5" font-weight="600">Hydrofoil Wing (725–1,100 mm span · 98.3% unobstructed)</text>
  <text x="492" y="146" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10.5">Universal M6/M8 Slotted Saddle</text>
  <text x="492" y="159" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10.5">(22-95 mm span · 140 mm stanchion)</text>
  <rect x="90" y="222" width="740" height="26" rx="2" fill="#161b1d" stroke="#9db6b2" stroke-width="1.8"/>
  <line x1="90" y1="230" x2="830" y2="230" stroke="#2c373b" stroke-width="1.5"/>
  <line x1="90" y1="240" x2="830" y2="240" stroke="#2c373b" stroke-width="1.5"/>
  <circle cx="121" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="139" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="158" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="175" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="198" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="216" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="239" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="261" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="283" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="305" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="331" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="352" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="378" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="401" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="424" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="442" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="477" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="498" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="523" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="546" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="571" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="595" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="622" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="643" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="669" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="692" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="718" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="744" cy="226" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="769" cy="244" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="796" cy="235" r="3.2" fill="#ebf3f0" stroke="#000" stroke-width="1.2"/>
  <circle cx="121" cy="235" r="4.5" fill="none" stroke="#ffaeb5" stroke-width="1.6"/>
  <circle cx="460" cy="235" r="4.5" fill="none" stroke="#ffaeb5" stroke-width="1.6"/>
  <circle cx="799" cy="235" r="4.5" fill="none" stroke="#ffaeb5" stroke-width="1.6"/>
  <text x="98" y="263" fill="#ffaeb5" font-family="ui-monospace,Consolas,monospace" font-size="10">Fiducial -550</text>
  <text x="466" y="263" fill="#ffaeb5" font-family="ui-monospace,Consolas,monospace" font-size="10">Fiducial 0</text>
  <text x="760" y="263" fill="#ffaeb5" font-family="ui-monospace,Consolas,monospace" font-size="10">Fiducial +550</text>
  <line x1="90" y1="104" x2="830" y2="104" stroke="#88d8c6" stroke-width="1.4" marker-start="url(#arr)" marker-end="url(#arr)"/>
  <line x1="90" y1="98" x2="90" y2="220" stroke="#49605b" stroke-width="1" stroke-dasharray="3,3"/>
  <line x1="830" y1="98" x2="830" y2="220" stroke="#49605b" stroke-width="1" stroke-dasharray="3,3"/>
  <rect x="355" y="93" width="210" height="20" fill="#132024"/>
  <text x="460" y="108" text-anchor="middle" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="12" font-weight="700">1,200.0 mm Reference Spine</text>
  <line x1="846" y1="185" x2="846" y2="222" stroke="#efc576" stroke-width="1.5" marker-start="url(#arrGold)" marker-end="url(#arrGold)"/>
  <line x1="460" y1="185" x2="852" y2="185" stroke="#5d5238" stroke-width="1" stroke-dasharray="3,3"/>
  <line x1="830" y1="222" x2="852" y2="222" stroke="#5d5238" stroke-width="1" stroke-dasharray="3,3"/>
  <text x="854" y="202" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="11" font-weight="700">50-70 mm</text>
  <text x="854" y="215" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10">Clear Gap</text>
  <line x1="846" y1="222" x2="846" y2="248" stroke="#88d8c6" stroke-width="1.3"/>
  <text x="854" y="241" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="10.5">40 mm Face</text>
  <line x1="252" y1="316" x2="668" y2="316" stroke="#88d8c6" stroke-width="1.3" marker-start="url(#arr)" marker-end="url(#arr)"/>
  <rect x="366" y="306" width="188" height="18" fill="#132024"/>
  <text x="460" y="320" text-anchor="middle" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="11.5">700.0 mm Airy Support Span</text>
  <line x1="20" y1="340" x2="900" y2="340" stroke="#283e44" stroke-width="1"/>
  <text x="24" y="362" fill="#88d8c6" font-family="system-ui,Segoe UI,sans-serif" font-size="13" font-weight="700">B. FRONT ELEVATION VIEW (YZ PLANE — LOOKING AFT ALONG +X · HORIZONTAL BENCH &amp; VERTICAL TURNTABLE MODES)</text>
  <line x1="60" y1="496" x2="860" y2="496" stroke="#5c7570" stroke-width="2"/>
  <text x="64" y="514" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="10.5">Bench / Heavy Lazy-Susan Turntable Datum Plane (3-Point Non-Rocking EPDM Pads at Y=-350, Y=0 Stanchion Heel, Y=+350)</text>
  <rect x="242" y="488" width="20" height="8" rx="2" fill="#efc576"/>
  <rect x="450" y="488" width="20" height="8" rx="2" fill="#efc576"/>
  <rect x="658" y="488" width="20" height="8" rx="2" fill="#efc576"/>
  <rect x="244" y="472" width="16" height="16" fill="#233136" stroke="#79928c" stroke-width="1.3"/>
  <rect x="660" y="472" width="16" height="16" fill="#233136" stroke="#79928c" stroke-width="1.3"/>
  <rect x="90" y="454" width="740" height="18" rx="2" fill="#161b1d" stroke="#9db6b2" stroke-width="1.8"/>
  <circle cx="132" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="164" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="203" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="236" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="278" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="315" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="358" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="395" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="432" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="488" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="526" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="569" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="608" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="647" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="689" cy="459" r="2.6" fill="#ebf3f0"/>
  <circle cx="732" cy="467" r="2.6" fill="#ebf3f0"/>
  <circle cx="778" cy="459" r="2.6" fill="#ebf3f0"/>
  <rect x="448" y="422" width="24" height="66" rx="2" fill="#28383d" stroke="#efc576" stroke-width="1.5"/>
  <rect x="444" y="414" width="32" height="10" rx="2" fill="#3a5259" stroke="#efc576" stroke-width="1.4"/>
  <rect x="451" y="399" width="18" height="15" rx="2" fill="#46636b" stroke="#92d1a5" stroke-width="1.4"/>
  <path d="M 164 416 Q 310 392, 460 395 Q 610 392, 756 416 Q 610 401, 460 404 Q 310 401, 164 416 Z" fill="#66ddc8" fill-opacity="0.82" stroke="#ebf3f0" stroke-width="1.4"/>
  <text x="488" y="408" fill="#92d1a5" font-family="ui-monospace,Consolas,monospace" font-size="10.5">20x20 mm Riser Boss (Clears Anhedral/Gull Tips!)</text>
  <text x="488" y="438" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10.5">Central Load-Bypass Heel Pad (0.000 mm Spine Sag)</text>
  <text x="92" y="446" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="10.5">20 mm Front Face (-X, 2 Staggered Marker Lanes)</text>
  <g transform="translate(42,542)">
    <line x1="0" y1="0" x2="36" y2="0" stroke="#88d8c6" stroke-width="2" marker-end="url(#arr)"/>
    <text x="42" y="4" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="11">+Y (Starboard Span)</text>
    <line x1="0" y1="0" x2="0" y2="-28" stroke="#92d1a5" stroke-width="2" marker-end="url(#arr)"/>
    <text x="6" y="-20" fill="#92d1a5" font-family="ui-monospace,Consolas,monospace" font-size="11">+Z (Lift / Suction)</text>
    <text x="200" y="4" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="11">Vertical Mode: Stand jig upright on 180 mm cross-feet on a 300 mm turntable for hands-free 360 deg eye-level passes.</text>
  </g>
</svg>

### 2.3 Key Mechanical Features of the Frame

1. **Dual-Orientation Base (`Horizontal Bench` OR `Vertical Turntable`):**
   - **Horizontal Mode (shown above):** The jig rests on two `180 mm` cross-feet bolted at the **Airy/Bessel quarter-span support stations ($Y = \pm 350\text{ mm}$)** plus a central M5 EPDM leveling bumper pad directly beneath the $Y = 0$ stanchion. The researcher walks or rotates a lazy-Susan turntable smoothly around the wing (`suction pass -> LE wrap -> pressure pass` by lifting the rigid jig onto its `180 mm` cross-feet vertically in `3 seconds` without touching the wing!).
   - **Vertical Upright Stand Mode:** Tipping the jig `90°` onto the rear ends of the two `180 mm` cross-feet (or clamping the central stanchion tail vertically into a bench/turntable base) stands the wing chord plane **vertically in mid-air**, exposing **both suction (`+Z`) and pressure (`-Z`) faces, the full Leading Edge (`-X`), the full Trailing Edge (`+X`), and both wingtips (`±Y`) simultaneously** at chest height on a `$15` rotating turntable!
2. **Sliding `50–70 mm` T-Slot Gap Adjustment:** Loosening two M5 T-nut screws lets the `140 mm` central stanchion slide fore-and-aft by `45 mm` so any wing from a narrow `68 mm`-mean-chord `KT Solus 650` (`AR 14`) up to a `190 mm`-root-chord light-wind/SUP pump foil maintains the exact **`50–70 mm` clear TE-to-bar gap**.
3. **Matte-Black T-Slot Seal Strips (`Zero Internal Silver Glint`):** Raw machined internal T-slot walls can throw stray specular glints under `405–450 nm` blue lasers. Pressing `6 mm` matte-black PVC slot-cover strip flush into unused slot runs creates four continuous, dust-free matte-black optical planes.

---

## 3. Cross-Sectional FOV & Multi-Angle Optical Envelope Proof (Diagram 2)

### 3.1 Simultaneous Wing + Multi-Face Marker Visibility Across All `65–190 mm` Chords

Let us verify mathematically (`NG1`) that both **Creality CR-Scan Raptor** (`working distance 150–400 mm`, nominal `300 mm` standoff, FOV up to `270 × 170 mm` @ `350–400 mm`, `~230 × 175 mm` @ `300 mm`) and **Revopoint MetroX** (`working distance 200–400 mm`, FOV `~250 × 180 mm` @ `310 mm` up to `320 × 215 mm` @ `400 mm`) capture **both the airfoil chord and `7–15` non-collinear markers** simultaneously:

| Wing Chord Class & Representative Foil | Chord $c$ (`mm`) | Stanchion Clear Gap $g$ (`mm`) | LE-to-Marker-Center Span $c + g + 18$ (`mm`) | Fit Inside `~250 × 200 mm` FOV (`Major Axis Chordwise`)? | Projected Width & Depth at `±35°` Oblique LE Wrap ($\sin 35^\circ / \cos 35^\circ$) |
|---|---:|---:|---:|---|---|
| **Outer-to-Mid Span (`AR 10–14` Wings)** | `45 – 85` | `65` | `128 – 168` | **Yes (`82–122 mm` margin)** | `86 mm` lateral × `123 mm` DOF (`100%` inside `150–400 mm`) |
| **Modern High-AR Root (`KT Solus 650`, `AXIS ART Pro 901`, `F4 Orca 685`)** | `92 – 115` | `60` | `170 – 193` | **Yes (`57–80 mm` margin)** | `106 mm` lateral × `152 mm` DOF (`100%` inside `150–400 mm`) |
| **Mid-AR Surf/Freeride Root (`F-One SK8`, `KT Nomad`, `AXIS Spitfire`)** | `120 – 150` | `60` | `198 – 228` | **Yes (`22–52 mm` margin)** | `126 mm` lateral × `180 mm` DOF (`100%` inside `150–400 mm`) |
| **Deep-Chord SUP / Dock-Pump Root (`1,100–1,400 cm²` Low-AR Wings)** | `160 – 190` | **`50`** *(slid forward)* | `228 – 258` *(Lane F at `214–244 mm`!)* | **Yes (`Lane F & M at 214–248 mm <= 250 mm`)** | `140 mm` lateral × `199 mm` DOF (`fits Raptor 250 mm & MetroX 200 mm DOF`) |

### 3.2 Why Two Orthogonal Faces (`40 mm` + `20 mm`) Guarantee 6-DOF Twist Lock Around `±65°` LE/TE Wraps

A single collinear row of markers along $Y$ leaves **pitch/twist rotation $R_y$ around the bar axis rank-deficient** (`5-DOF lock`). Our `20×40 mm` orientation solves this in full 3D:
- **During Suction (`+Z`) and Pressure (`-Z`) Broadside Passes:** The scanner views the **`40 mm` wide horizontal datum face** directly, seeing **3 staggered chordwise lanes (`x = 3.5, 18/22, 36.5 mm` $\implies$ `33.0 mm` chordwise moment arm!)** containing **`7–9` non-collinear markers** per `200 mm` spanwise window.
- **During Oblique Leading-Edge & Trailing-Edge Wraparound Passes (`±25°` to `±65°` from chord plane):** Because even a thick `180 mm` root section is only `16–20 mm` thick (`±9 mm` in $Z$) — and `85%` of the wing is `< 10 mm` thick — tilting the scanner `±25°..±65°` above or below the chord plane looks cleanly past the airfoil nose onto **BOTH** the `20 mm` vertical face (`-X` forward face at `25°–65°` near-normal incidence!) **AND** the `40 mm` horizontal face (`+Z` or `-Z` at `65°–25°` incidence), capturing **`12–16` non-coplanar 3D markers** forming a rigid `40 × 20 mm` L-constellation while sweeping laser cross-lines `30°` past the LE stagnation line from both sides (`60°` nose overlap!).

### 3.3 Diagram 2 — Cross-Sectional `(X, Z)` FOV Frustum & `±65°` Wraparound Sightlines

<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 920 500" width="920" height="500" role="img" aria-label="Diagram 2: Cross-Sectional Optical Envelope and 250x200 mm Scanner FOV Diagram showing simultaneous wing chord and multi-face marker capture">
  <rect x="0" y="0" width="920" height="500" rx="10" fill="#132024" stroke="#355057" stroke-width="2"/>
  <text x="24" y="30" fill="#ebf3f0" font-family="system-ui,Segoe UI,sans-serif" font-size="15" font-weight="700">DIAGRAM 2 — CROSS-SECTIONAL (X, Z) OPTICAL ENVELOPE &amp; ~250x200 MM FOV PROOF</text>
  <text x="24" y="49" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="11.5">Standoff ~300 mm (Working DOF 150-400 mm) · Captures 65-190 mm Chord + 7-15 Multi-Face 6 mm Markers Simultaneously</text>
  <line x1="20" y1="60" x2="900" y2="60" stroke="#283e44" stroke-width="1"/>
  <polygon points="410,92 225,288 648,288" fill="#88d8c6" fill-opacity="0.09" stroke="#88d8c6" stroke-width="1.6" stroke-dasharray="6,4"/>
  <polygon points="118,162 252,258 632,238" fill="#efc576" fill-opacity="0.08" stroke="#efc576" stroke-width="1.5" stroke-dasharray="4,4"/>
  <polygon points="410,438 225,250 648,250" fill="#d9a6ff" fill-opacity="0.07" stroke="#d9a6ff" stroke-width="1.4" stroke-dasharray="5,4"/>
  <line x1="170" y1="268" x2="730" y2="268" stroke="#39545a" stroke-width="1" stroke-dasharray="4,4"/>
  <text x="736" y="272" fill="#8fa8a4" font-family="ui-monospace,Consolas,monospace" font-size="10.5">+X Chord Plane (Z=0)</text>
  <path d="M 248 268 C 248 250, 315 245, 470 267 C 335 273, 255 277, 248 268 Z" fill="none" stroke="#5f8782" stroke-width="1.4" stroke-dasharray="4,3"/>
  <text x="252" y="242" fill="#89aba6" font-family="ui-monospace,Consolas,monospace" font-size="10">Max 180-190 mm Root Chord Envelope (Gap = 50 mm)</text>
  <path d="M 340 268 C 340 254, 388 250, 470 267 C 398 272, 346 274, 340 268 Z" fill="#235c57" stroke="#66ddc8" stroke-width="2.4"/>
  <text x="345" y="294" fill="#66ddc8" font-family="system-ui,Segoe UI,sans-serif" font-size="11.5" font-weight="700">65–145 mm Modern Foil Chord</text>
  <text x="345" y="308" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">(R_LE 1.2-3.5 mm · t_TE 0.4-0.8 mm)</text>
  <rect x="554" y="253" width="64" height="32" rx="2" fill="#161b1d" stroke="#ebf3f0" stroke-width="2"/>
  <text x="586" y="273" text-anchor="middle" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="10" font-weight="700">20x40</text>
  <circle cx="561" cy="251" r="4" fill="#92d1a5" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="585" cy="251" r="4" fill="#92d1a5" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="610" cy="251" r="4" fill="#92d1a5" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="561" cy="287" r="4" fill="#d9a6ff" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="585" cy="287" r="4" fill="#d9a6ff" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="610" cy="287" r="4" fill="#d9a6ff" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="552" cy="260" r="4" fill="#efc576" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="552" cy="278" r="4" fill="#efc576" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="620" cy="260" r="4" fill="#ffaeb5" stroke="#0b1416" stroke-width="1.2"/>
  <circle cx="620" cy="278" r="4" fill="#ffaeb5" stroke="#0b1416" stroke-width="1.2"/>
  <line x1="470" y1="322" x2="554" y2="322" stroke="#efc576" stroke-width="1.6"/>
  <line x1="470" y1="268" x2="470" y2="327" stroke="#5d5238" stroke-width="1" stroke-dasharray="3,3"/>
  <line x1="554" y1="286" x2="554" y2="327" stroke="#5d5238" stroke-width="1" stroke-dasharray="3,3"/>
  <text x="512" y="337" text-anchor="middle" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="11" font-weight="700">50–70 mm Gap</text>
  <g transform="translate(362,68)">
    <rect x="0" y="0" width="96" height="26" rx="5" fill="#233a40" stroke="#88d8c6" stroke-width="1.8"/>
    <text x="48" y="17" text-anchor="middle" fill="#ebf3f0" font-family="system-ui,Segoe UI,sans-serif" font-size="11" font-weight="700">PASS 1: +Z Suction</text>
  </g>
  <text x="470" y="85" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="10.5">~300 mm Standoff · ~250 mm Chordwise FOV Window</text>
  <g transform="translate(34,135) rotate(-26)">
    <rect x="0" y="0" width="116" height="26" rx="5" fill="#383020" stroke="#efc576" stroke-width="1.8"/>
    <text x="58" y="17" text-anchor="middle" fill="#efc576" font-family="system-ui,Segoe UI,sans-serif" font-size="10.5" font-weight="700">PASS 2: LE Wrap +30°..+65°</text>
  </g>
  <text x="28" y="198" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10">Sees LE Stagnation Nose</text>
  <text x="28" y="211" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10">+ Front 20mm (Gold) Dots</text>
  <text x="28" y="224" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10">+ Top 40mm (Green) Dots!</text>
  <g transform="translate(362,436)">
    <rect x="0" y="0" width="96" height="26" rx="5" fill="#2e243b" stroke="#d9a6ff" stroke-width="1.8"/>
    <text x="48" y="17" text-anchor="middle" fill="#d9a6ff" font-family="system-ui,Segoe UI,sans-serif" font-size="11" font-weight="700">PASS 3: -Z Pressure</text>
  </g>
  <g transform="translate(744,154)">
    <rect x="0" y="0" width="146" height="72" rx="6" fill="#1a2a2f" stroke="#49605b" stroke-width="1.4"/>
    <text x="10" y="19" fill="#ebf3f0" font-family="system-ui,Segoe UI,sans-serif" font-size="11" font-weight="700">4-Face 3D Marker Legend</text>
    <circle cx="16" cy="34" r="3.8" fill="#92d1a5"/><text x="26" y="38" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">+Z Top 40mm (45 dots)</text>
    <circle cx="16" cy="49" r="3.8" fill="#efc576"/><text x="26" y="53" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">-X Front 20mm (35 dots)</text>
    <circle cx="16" cy="64" r="3.8" fill="#d9a6ff"/><text x="26" y="68" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">-Z Bot / +X Aft (80 dots)</text>
  </g>
  <g transform="translate(730,336)">
    <rect x="0" y="0" width="164" height="62" rx="6" fill="#2b2025" stroke="#ffaeb5" stroke-width="1.5"/>
    <text x="10" y="19" fill="#ffaeb5" font-family="system-ui,Segoe UI,sans-serif" font-size="10.5" font-weight="700">PASS 4: TE Wrap (+/-65°)</text>
    <text x="10" y="35" fill="#ebf3f0" font-family="ui-monospace,Consolas,monospace" font-size="9.8">Captures 0.4 mm Razor TE</text>
    <text x="10" y="49" fill="#ebf3f0" font-family="ui-monospace,Consolas,monospace" font-size="9.8">+ Aft 20mm &amp; Top/Bot 40mm</text>
  </g>
  <line x1="225" y1="378" x2="648" y2="378" stroke="#88d8c6" stroke-width="1.6"/>
  <line x1="225" y1="372" x2="225" y2="384" stroke="#88d8c6" stroke-width="1.6"/>
  <line x1="648" y1="372" x2="648" y2="384" stroke="#88d8c6" stroke-width="1.6"/>
  <text x="436" y="396" text-anchor="middle" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="11.5" font-weight="700">~250 mm Major FOV Span x ~200 mm Spanwise Y Window (7-15 Markers Always In-Frame)</text>
</svg>

---

## 4. Aperiodic Golomb-Modulated Marker Constellation Map (Diagram 3)

### 4.1 Why a Uniform Marker Grid Fails: Periodic Translational Slip ("Rail-Sliding Aliasing")

Handheld laser scanners operating in **Marker Tracking Mode** (`CrealityScan` / `Revo Scan 5`) register frame $t$ into the global marker map $\{M_j\}$ by matching **3D pairwise Euclidean distance graphs** $d_{ab} = \|M_a - M_b\|_2$ across marker triangles before SVD rigid-pose (`SE(3)`) refinement (`Verified` photogrammetric marker-correspondence mechanics).

- **Failure Mode of a Uniform Pitch Grid ($P = 30.0\text{ mm}$):** If markers are stuck on a regular `30 mm` lattice along a `1,200 mm` straight bar, the pairwise distance matrix $D = [d_{ab}]$ is **invariant under discrete spanwise translation $Y \mapsto Y + nP$** ($n \in \mathbb{Z}$). Whenever the user pauses, sweeps fast past a wingtip, or re-enters mid-span, the `200 mm` marker subgraph at $Y = +150\text{ mm}$ is **geometrically indistinguishable** from $Y = +120, +90, \text{or } +180\text{ mm}$ — causing catastrophic **`±30 mm` spanwise rail-jump** or sheared mesh double-walls!
- **Mathematical Remedy — Aperiodic Golomb-Modulated Intervals + 3-Lane Non-Collinear Permutation:** An **Optimal Golomb Ruler** places marks such that no two pairs share the same distance. Extending that invariant along `1,200 mm`, we vary longitudinal intervals $\Delta Y_i \in [18\text{ mm}, 45\text{ mm}]$ using an aperiodic Drift-Modulated Prime Cycle while permuting markers across **three chordwise lanes on each `40 mm` face** (`x = 3.5, 18.0/22.0, 36.5 mm`) and **two vertical lanes on each `20 mm` face** (`z = 3.5, 16.5 mm`). Every 4-marker sliding subgraph along the `1,200 mm` spine has a **strictly unique 3D triangle side-length signature** (`>= 3.5 mm` 2D Euclidean separation from every other window on the bar — **`175×` larger** than the scanner's `0.02 mm` single-frame accuracy!).

### 4.2 Diagram 3 — Uniform Aliasing Failure vs. Verified 3-Face Aperiodic Shop Template

<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 920 510" width="920" height="510" role="img" aria-label="Diagram 3: Aperiodic Golomb-Modulated 3-Face Marker Constellation Map versus Uniform Grid Rail-Sliding Aliasing">
  <rect x="0" y="0" width="920" height="510" rx="10" fill="#132024" stroke="#355057" stroke-width="2"/>
  <text x="24" y="30" fill="#ebf3f0" font-family="system-ui,Segoe UI,sans-serif" font-size="15" font-weight="700">DIAGRAM 3 — APERIODIC 4-FACE MARKER CONSTELLATION &amp; HARD FIDUCIAL TEMPLATE</text>
  <text x="24" y="49" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="11.5">160 Total 6 mm Retro-Reflective Dots · 18-45 mm Non-Repeating Steps · Min Center Spacing 19.0 mm · 3 Hard Scale Fiducials</text>
  <line x1="20" y1="60" x2="900" y2="60" stroke="#283e44" stroke-width="1"/>
  <rect x="24" y="72" width="872" height="96" rx="6" fill="#291a1e" stroke="#ffaeb5" stroke-width="1.4"/>
  <text x="38" y="92" fill="#ffaeb5" font-family="system-ui,Segoe UI,sans-serif" font-size="12" font-weight="700">DISCONFIRMED ANTI-PATTERN: UNIFORM 30.0 MM GRID CAUSES ICP "RAIL-SLIDING ALIASING"</text>
  <rect x="40" y="104" width="540" height="36" rx="2" fill="#161b1d" stroke="#6c5156" stroke-width="1.2"/>
  <polygon points="88,112 138,112 113,132" fill="#ffaeb5" fill-opacity="0.28" stroke="#ffaeb5" stroke-width="1.5"/>
  <polygon points="288,112 338,112 313,132" fill="#ffaeb5" fill-opacity="0.28" stroke="#ffaeb5" stroke-width="1.5"/>
  <circle cx="88" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="138" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="188" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="238" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="288" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="338" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="388" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="438" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="488" cy="112" r="3.4" fill="#ebf3f0"/><circle cx="538" cy="112" r="3.4" fill="#ebf3f0"/>
  <circle cx="113" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="163" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="213" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="263" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="313" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="363" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="413" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="463" cy="132" r="3.4" fill="#ebf3f0"/><circle cx="513" cy="132" r="3.4" fill="#ebf3f0"/>
  <text x="596" y="117" fill="#ffaeb5" font-family="ui-monospace,Consolas,monospace" font-size="10.5">Triangle A (Y=-210) === Triangle B (Y=+30)!</text>
  <text x="596" y="133" fill="#ebf3f0" font-family="ui-monospace,Consolas,monospace" font-size="10">Identical (30.0, 25.0, 25.0 mm) edges -> +/-30n mm</text>
  <text x="596" y="147" fill="#ebf3f0" font-family="ui-monospace,Consolas,monospace" font-size="10">discrete spanwise jump when re-acquiring lock!</text>
  <text x="24" y="194" fill="#92d1a5" font-family="system-ui,Segoe UI,sans-serif" font-size="12.5" font-weight="700">SELECTED UNFOLDED 3-FACE SHOP TEMPLATE (EXACT SCALED COORDINATES: Y IN [-600, +600] MM)</text>
  <text x="28" y="226" fill="#92d1a5" font-family="ui-monospace,Consolas,monospace" font-size="10.5" font-weight="700">+Z TOP (40 mm)</text>
  <text x="28" y="240" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="9.5">Lanes F/M/A (45)</text>
  <rect x="140" y="206" width="740" height="56" rx="2" fill="#151b1d" stroke="#92d1a5" stroke-width="1.5"/>
  <line x1="140" y1="220" x2="880" y2="220" stroke="#263336" stroke-width="1" stroke-dasharray="3,3"/>
  <line x1="140" y1="248" x2="880" y2="248" stroke="#263336" stroke-width="1" stroke-dasharray="3,3"/>
  <circle cx="160" cy="212" r="3.2" fill="#92d1a5"/><circle cx="171" cy="255" r="3.2" fill="#92d1a5"/><circle cx="188" cy="232" r="3.2" fill="#92d1a5"/><circle cx="202" cy="212" r="3.2" fill="#92d1a5"/><circle cx="221" cy="237" r="3.2" fill="#92d1a5"/><circle cx="232" cy="255" r="3.2" fill="#92d1a5"/><circle cx="250" cy="232" r="3.2" fill="#92d1a5"/><circle cx="265" cy="212" r="3.2" fill="#92d1a5"/><circle cx="285" cy="255" r="3.2" fill="#92d1a5"/><circle cx="297" cy="237" r="3.2" fill="#92d1a5"/><circle cx="315" cy="212" r="3.2" fill="#92d1a5"/><circle cx="327" cy="232" r="3.2" fill="#92d1a5"/><circle cx="347" cy="255" r="3.2" fill="#92d1a5"/><circle cx="359" cy="212" r="3.2" fill="#92d1a5"/><circle cx="375" cy="255" r="3.2" fill="#92d1a5"/><circle cx="389" cy="232" r="3.2" fill="#92d1a5"/><circle cx="408" cy="212" r="3.2" fill="#92d1a5"/><circle cx="419" cy="237" r="3.2" fill="#92d1a5"/><circle cx="438" cy="255" r="3.2" fill="#92d1a5"/><circle cx="453" cy="232" r="3.2" fill="#92d1a5"/><circle cx="471" cy="212" r="3.2" fill="#92d1a5"/><circle cx="484" cy="255" r="3.2" fill="#92d1a5"/><circle cx="505" cy="212" r="3.2" fill="#92d1a5"/><circle cx="517" cy="212" r="3.2" fill="#92d1a5"/><circle cx="533" cy="232" r="3.2" fill="#92d1a5"/><circle cx="548" cy="255" r="3.2" fill="#92d1a5"/><circle cx="568" cy="212" r="3.2" fill="#92d1a5"/><circle cx="580" cy="255" r="3.2" fill="#92d1a5"/><circle cx="599" cy="232" r="3.2" fill="#92d1a5"/><circle cx="612" cy="212" r="3.2" fill="#92d1a5"/><circle cx="633" cy="237" r="3.2" fill="#92d1a5"/><circle cx="644" cy="255" r="3.2" fill="#92d1a5"/><circle cx="661" cy="232" r="3.2" fill="#92d1a5"/><circle cx="675" cy="212" r="3.2" fill="#92d1a5"/><circle cx="694" cy="255" r="3.2" fill="#92d1a5"/><circle cx="706" cy="237" r="3.2" fill="#92d1a5"/><circle cx="724" cy="212" r="3.2" fill="#92d1a5"/><circle cx="740" cy="232" r="3.2" fill="#92d1a5"/><circle cx="761" cy="255" r="3.2" fill="#92d1a5"/><circle cx="774" cy="212" r="3.2" fill="#92d1a5"/><circle cx="791" cy="255" r="3.2" fill="#92d1a5"/><circle cx="803" cy="232" r="3.2" fill="#92d1a5"/><circle cx="823" cy="212" r="3.2" fill="#92d1a5"/><circle cx="837" cy="237" r="3.2" fill="#92d1a5"/><circle cx="855" cy="255" r="3.2" fill="#92d1a5"/>
  <circle cx="171" cy="234" r="5.2" fill="#ffaeb5" fill-opacity="0.25" stroke="#ffaeb5" stroke-width="1.8"/>
  <circle cx="510" cy="234" r="5.2" fill="#ffaeb5" fill-opacity="0.25" stroke="#ffaeb5" stroke-width="1.8"/>
  <circle cx="849" cy="234" r="5.2" fill="#ffaeb5" fill-opacity="0.25" stroke="#ffaeb5" stroke-width="1.8"/>
  <text x="28" y="290" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="10.5" font-weight="700">-X FRONT (20 mm)</text>
  <text x="28" y="304" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="9.5">Lanes U/L (35)</text>
  <rect x="140" y="274" width="740" height="32" rx="2" fill="#151b1d" stroke="#efc576" stroke-width="1.5"/>
  <line x1="140" y1="290" x2="880" y2="290" stroke="#2c3325" stroke-width="1" stroke-dasharray="3,3"/>
  <circle cx="165" cy="281" r="3.1" fill="#efc576"/><circle cx="183" cy="281" r="3.1" fill="#efc576"/><circle cx="208" cy="281" r="3.1" fill="#efc576"/><circle cx="222" cy="299" r="3.1" fill="#efc576"/><circle cx="245" cy="299" r="3.1" fill="#efc576"/><circle cx="272" cy="299" r="3.1" fill="#efc576"/><circle cx="285" cy="281" r="3.1" fill="#efc576"/><circle cx="306" cy="281" r="3.1" fill="#efc576"/><circle cx="332" cy="281" r="3.1" fill="#efc576"/><circle cx="348" cy="299" r="3.1" fill="#efc576"/><circle cx="372" cy="299" r="3.1" fill="#efc576"/><circle cx="384" cy="299" r="3.1" fill="#efc576"/><circle cx="411" cy="281" r="3.1" fill="#efc576"/><circle cx="429" cy="281" r="3.1" fill="#efc576"/><circle cx="451" cy="281" r="3.1" fill="#efc576"/><circle cx="464" cy="299" r="3.1" fill="#efc576"/><circle cx="491" cy="299" r="3.1" fill="#efc576"/><circle cx="510" cy="299" r="3.1" fill="#efc576"/><circle cx="525" cy="281" r="3.1" fill="#efc576"/><circle cx="549" cy="281" r="3.1" fill="#efc576"/><circle cx="566" cy="281" r="3.1" fill="#efc576"/><circle cx="588" cy="299" r="3.1" fill="#efc576"/><circle cx="600" cy="299" r="3.1" fill="#efc576"/><circle cx="627" cy="299" r="3.1" fill="#efc576"/><circle cx="647" cy="281" r="3.1" fill="#efc576"/><circle cx="662" cy="281" r="3.1" fill="#efc576"/><circle cx="686" cy="281" r="3.1" fill="#efc576"/><circle cx="699" cy="299" r="3.1" fill="#efc576"/><circle cx="724" cy="299" r="3.1" fill="#efc576"/><circle cx="742" cy="299" r="3.1" fill="#efc576"/><circle cx="757" cy="281" r="3.1" fill="#efc576"/><circle cx="779" cy="281" r="3.1" fill="#efc576"/><circle cx="806" cy="281" r="3.1" fill="#efc576"/><circle cx="822" cy="299" r="3.1" fill="#efc576"/><circle cx="842" cy="299" r="3.1" fill="#efc576"/>
  <text x="28" y="344" fill="#d9a6ff" font-family="ui-monospace,Consolas,monospace" font-size="10.5" font-weight="700">-Z BOT (40 mm)</text>
  <text x="28" y="358" fill="#9db6b2" font-family="ui-monospace,Consolas,monospace" font-size="9.5">Mirrored (-Y, 45)</text>
  <rect x="140" y="318" width="740" height="56" rx="2" fill="#151b1d" stroke="#d9a6ff" stroke-width="1.5"/>
  <circle cx="165" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="183" cy="347" r="3.2" fill="#d9a6ff"/><circle cx="197" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="217" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="229" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="246" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="259" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="280" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="296" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="314" cy="347" r="3.2" fill="#d9a6ff"/><circle cx="326" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="345" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="359" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="376" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="387" cy="347" r="3.2" fill="#d9a6ff"/><circle cx="408" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="421" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="440" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="452" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="472" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="487" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="503" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="515" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="536" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="549" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="567" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="582" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="601" cy="347" r="3.2" fill="#d9a6ff"/><circle cx="612" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="631" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="645" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="661" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="673" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="693" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="705" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="723" cy="347" r="3.2" fill="#d9a6ff"/><circle cx="735" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="755" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="770" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="788" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="799" cy="347" r="3.2" fill="#d9a6ff"/><circle cx="818" cy="325" r="3.2" fill="#d9a6ff"/><circle cx="832" cy="343" r="3.2" fill="#d9a6ff"/><circle cx="849" cy="367" r="3.2" fill="#d9a6ff"/><circle cx="860" cy="325" r="3.2" fill="#d9a6ff"/>
  <rect x="302" y="200" width="124" height="180" rx="4" fill="#88d8c6" fill-opacity="0.10" stroke="#88d8c6" stroke-width="2" stroke-dasharray="5,3"/>
  <text x="364" y="396" text-anchor="middle" fill="#88d8c6" font-family="ui-monospace,Consolas,monospace" font-size="10.5" font-weight="700">200 mm Sliding FOV Window</text>
  <text x="364" y="409" text-anchor="middle" fill="#ebf3f0" font-family="ui-monospace,Consolas,monospace" font-size="9.8">(8 Top + 5 Front = 13 Unique Dots)</text>
  <line x1="140" y1="430" x2="880" y2="430" stroke="#79928c" stroke-width="1.4"/>
  <line x1="140" y1="424" x2="140" y2="436" stroke="#79928c" stroke-width="1.4"/><text x="140" y="448" text-anchor="middle" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">-600</text>
  <line x1="171" y1="422" x2="171" y2="438" stroke="#ffaeb5" stroke-width="2"/><text x="171" y="462" text-anchor="middle" fill="#ffaeb5" font-family="ui-monospace,Consolas,monospace" font-size="10" font-weight="700">-550.0 Fiducial</text>
  <line x1="294" y1="424" x2="294" y2="436" stroke="#79928c" stroke-width="1.4"/><text x="294" y="448" text-anchor="middle" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">-350</text>
  <line x1="510" y1="422" x2="510" y2="438" stroke="#ffaeb5" stroke-width="2"/><text x="510" y="462" text-anchor="middle" fill="#ffaeb5" font-family="ui-monospace,Consolas,monospace" font-size="10" font-weight="700">0.0 Center Datum</text>
  <line x1="726" y1="424" x2="726" y2="436" stroke="#79928c" stroke-width="1.4"/><text x="726" y="448" text-anchor="middle" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">+350</text>
  <line x1="849" y1="422" x2="849" y2="438" stroke="#ffaeb5" stroke-width="2"/><text x="849" y="462" text-anchor="middle" fill="#ffaeb5" font-family="ui-monospace,Consolas,monospace" font-size="10" font-weight="700">+550.0 Fiducial</text>
  <line x1="880" y1="424" x2="880" y2="436" stroke="#79928c" stroke-width="1.4"/><text x="880" y="448" text-anchor="middle" fill="#b2c4bf" font-family="ui-monospace,Consolas,monospace" font-size="10">+600</text>
  <text x="510" y="490" text-anchor="middle" fill="#efc576" font-family="ui-monospace,Consolas,monospace" font-size="11">3x Center-Punched Ø2.5 mm Dimples (or Ø10.00 mm Ceramic Spheres) @ -550.0 / 0.0 / +550.0 mm -> Instant 1,100.0 mm Scale Check!</text>
</svg>

### 4.3 Exact Printable Shop Coordinate Schedule (`160` Markers + `3` Hard Fiducials)

Tape a standard `1,200 mm` metric steel rule along the bar (`0 mm` mark aligned to the port end `-600 mm`, so `600 mm` on the rule = `Y = 0.0 mm` center stanchion) and stick `6 mm` targets at the following verified coordinates (`±1.5 mm` hand placement tolerance is **completely harmless** because the **Master Empty-Frame Calibration Scan** in §7.2 records the true as-applied centroids to `0.02 mm`!):

1. **Three Physical Hard-Datum Fiducials (`+Z` Top `40 mm` Face, Centerline $x_{\text{bar}} = 20.0\text{ mm}$):**
   - Center-punch and drill shallow **`Ø2.5 mm × 1.2 mm` conical dimples** (or bond **`Ø10.00 mm` matte-ceramic datum spheres** in the `+$11.50` upgrade tier) at **`Y = -550.0 mm`** (`rule 50.0 mm`), **`Y = 0.0 mm`** (`rule 600.0 mm`), and **`Y = +550.0 mm`** (`rule 1,150.0 mm`), laid out in one clamping against a Class-I metric steel rule (`±0.10 mm` over `1,100 mm`). CFD-Workbench verifies $\|F_{+550} - F_{-550}\|_2 = 1,100.0\text{ mm}$ on import to catch unit errors or thermal scale drift automatically.
2. **`+Z` Top `40 mm` Face (`45` Markers across Lanes `F = 3.5 mm`, `M- = 18.0 mm`, `M+ = 22.0 mm`, `A = 36.5 mm`):**
   - `(Y_mm, x_mm)`: `(-568, 3.5)`, `(-549, 36.5)`, `(-522, 18.0)`, `(-500, 3.5)`, `(-469, 22.0)`, `(-451, 36.5)`, `(-422, 18.0)`, `(-398, 3.5)`, `(-365, 36.5)`, `(-345, 22.0)`, `(-317, 3.5)`, `(-296, 18.0)`, `(-264, 36.5)`, `(-245, 3.5)`, `(-219, 36.5)`, `(-196, 18.0)`, `(-166, 3.5)`, `(-148, 22.0)`, `(-117, 36.5)`, `(-92, 18.0)`, `(-63, 3.5)`, `(-42, 36.5)`, `(-8, 3.5)`, `(+11, 3.5)`, `(+38, 18.0)`, `(+62, 36.5)`, `(+94, 3.5)`, `(+114, 36.5)`, `(+144, 18.0)`, `(+166, 3.5)`, `(+199, 22.0)`, `(+217, 36.5)`, `(+245, 18.0)`, `(+268, 3.5)`, `(+299, 36.5)`, `(+318, 22.0)`, `(+347, 3.5)`, `(+373, 18.0)`, `(+407, 36.5)`, `(+428, 3.5)`, `(+455, 36.5)`, `(+475, 18.0)`, `(+507, 3.5)`, `(+531, 22.0)`, `(+559, 36.5)`.
3. **`-Z` Bottom `40 mm` Face (`45` Markers):** Apply the same list with $Y \mapsto -Y$ (`(+568, 3.5)`, `(+549, 36.5)`, …) so port/starboard bottom triangles never mirror top triangles.
4. **`-X` Forward `20 mm` Face (`35` Markers across Upper `z = 16.5 mm` & Lower `z = 3.5 mm` Lanes):**
   - `(Y_mm, z_mm)`: `(-560, 16.5)`, `(-531, 16.5)`, `(-490, 16.5)`, `(-467, 3.5)`, `(-430, 3.5)`, `(-386, 3.5)`, `(-365, 16.5)`, `(-331, 16.5)`, `(-289, 16.5)`, `(-263, 3.5)`, `(-224, 3.5)`, `(-205, 3.5)`, `(-160, 16.5)`, `(-132, 16.5)`, `(-96, 16.5)`, `(-74, 3.5)`, `(-31, 3.5)`, `(0, 3.5)`, `(+24, 16.5)`, `(+64, 16.5)`, `(+91, 16.5)`, `(+126, 3.5)`, `(+146, 3.5)`, `(+190, 3.5)`, `(+222, 16.5)`, `(+247, 16.5)`, `(+285, 16.5)`, `(+306, 3.5)`, `(+347, 3.5)`, `(+377, 3.5)`, `(+400, 16.5)`, `(+437, 16.5)`, `(+480, 16.5)`, `(+506, 3.5)`, `(+539, 3.5)`.
5. **`+X` Aft `20 mm` Face (`35` Markers):** Apply the `-X` list inverted ($Y \mapsto -Y$, $z \mapsto 20 - z$) for full `360°` TE wraparound lock.

---

## 5. Complete `~$60` Bill of Materials (BOM)

Both **amortized per-jig material cost** and **zero-leftover out-of-pocket retail cart cost** are listed side by side (`Simplifier` transparency check — no hidden bulk-pack exclusions):

| # | Component | Exact Off-the-Shelf Spec & Supplier Equivalents | Qty Used | Amortized Jig Cost (`USD`) | Full Retail Pack Cost (`USD`) |
|---|---|---|---:|---:|---:|
| **1** | **Main Reference Spine** | `20×40 mm` Black-Anodized 6063-T5 20-Series Flat-Faced T-Slot Extrusion, **`1,200 mm` pre-cut** *(Misumi `HFSB5-2040-1200` / Zyltech / 80/20 `20-2040`)* | `1 pc` | `$18.50` | `$18.50` |
| **2** | **Central Stanchion & Airy Cross-Feet** | `20×40 mm` Black-Anodized T-Slot Extrusion, **`500 mm` cut** into `1× 140 mm` central stanchion + `2× 180 mm` Airy base feet *(or order pre-cut `140 + 180 + 180 mm`, `0` sawing)* | `1 set` | `$9.50` | `$9.50` |
| **3** | **90° Gusset Brackets & M5 T-Nuts** | Black Cast-Aluminum `2020/2040` 90° Gusset Kit (`6×` gussets + `16×` M5 roll-in T-nuts + `16×` M5×8 mm black-oxide low-profile SHCS, Amazon / OpenBuilds 10-pack) | `6 sets` | `$8.90` | `$8.90` |
| **4** | **Matte-Black T-Slot Cover Strip** | `6 mm` Flexible Matte-Black PVC Slot-Seal Cover (`2.0 m` pressed into unused slots to block internal silver glints; sold in `5 m` roll) | `2.0 m` | `$2.80` | `$6.99` |
| **5** | **6 mm Retro-Reflective Metrology Markers** | Adhesive 3D Scanner Positioning Targets: **`3 mm` high-gain glass-bead inner dot / `6 mm` matte-black surround** (`160` dots used from `500-dot` sheet pack) | `160 dots` | `$3.40` | `$9.99` |
| **6** | **Universal Slotted Fuselage Adapter + Riser** | `115 × 34 × 6 mm` Black-Anodized 6061-T6 Slotted Plate + `20 × 20 × 70 mm` Black Acetal/Delrin Pocket Riser *(or `100%-infill PETG-CF` 3D print = `$1.80` filament)* | `1 set` | `$7.50` *(or `$1.80` printed)* | `$7.50` *(or `$1.80` printed)* |
| **7** | **Non-Marring M6/M8 Foil Hardware & Pads** | Stainless `3× M6×25/35/45` + `3× M8×30/40/55` screws & T/flange nuts, `12×` `1.5 mm` **Nylon/TPU stepped non-marring washers**, `5×` EPDM adhesive leveling pads (incl. $Y=0$ load-bypass pad) | `1 kit` | `$6.20` | `$6.20` |
| | **BASE METROLOGY JIG TOTAL** | **Zero stickers on foil · Fits all M6/M8 2- & 3-bolt wings · Hex-key assembly** | | **`$56.80`** | **`$67.58`** *(or **`$61.88`** w/ printed saddle)* |
| *Opt.* | **Optional `~$12` Precision Upgrade Tier** | `4×` 3D-printed `30°` matte-black ASA/PETG snap-in outrigger marker wedges (`$2.00`) + `3× Ø10.00 mm ± 0.005 mm` matte-ceramic / satin steel fiducial spheres (`$9.50`) | `1 kit` | `+$11.50` | `+$11.50` |

*(Note: Consumable **AESUB Blue** vanishing scanning spray — `~$32 / 400 mL can`, `~25–30` glossy carbon wings per can = `~$1.15/scan` — is only needed on mirror-gloss epoxy clear-coats; factory-sanded satin/matte race finishes scan bare under `405–450 nm` blue laser lines.)*

---

## 6. Universal Hydrofoil Fuselage Interface & Single-Mount `98%+` Coverage

### 6.1 Universal Slotted Adapter + `20 × 20 × 70 mm` Deep-Pocket Riser Compatibility

Across modern hydrofoil ecosystems, front-wing fuselage joints split into **flat/contoured through-bolt saddles** and **deep recessed fuselage-nose sockets** (`Verified` public fastener specs; recessed pocket depth margins `Inferred`):

| Foil Brand & System | Fastener Thread & Count | Typical Inline Bolt Span | Root Saddle Topology | How It Mounts on the Universal Jig Stanchion |
|---|---|---|---|---|
| **KT Foiling** (`Solus`, `Atlas`, `Nomad`) | `2×` or `3×` `M6` / `M8` inline | `30 – 64 mm` | Contoured fuselage pocket *(or aft joint on monobloc stems)* | Mounts via **`20×20×70 mm` Delrin/PETG riser boss** + Nylon washers so contoured root lips float clear of metal |
| **F4 Foils** (`GP Orca`, Freeride/Race) | `3× M6` or `2× M8` inline | `30 + 30 = 60 mm` (`up to 75 mm`) | Radiused top/bottom fuselage saddle | Direct to slotted plate + `1.5 mm` `95A TPU` conformable saddle pad |
| **F-One** (`SK8 HM`, `Eagle HM`, `Seven Seas`) | `2× M6` (`Titan` mast-foot socket, `~40 mm`) or `2× M8` | `40 mm` | Monobloc carbon fuselage stem ending at `Titan` foot | Bolts at **`Titan` aft socket** — **100.0% of wing root & fuselage fillet exposed** (`0%` wing shadow!) |
| **AXIS Foils** (`ART v2`, `ART Pro`, `Fireball`, `Spitfire`, `Surge`) | `2× M8` (+ `1× M6` nose screw on Black/Advance) | `40 – 78 mm` | Deep rectangular fuselage pocket (`~24 × 75 × 16 mm`) | **`20×20×70 mm` riser boss** drops straight inside the fuselage pocket without touching outer carbon fillets |
| **Armstrong** (`A+ System`) | `2× M6` + barrel nut | `35 – 50 mm` | Tapered hex fuselage nose socket | **`20×20×70 mm` riser boss** (with `45°` chamfered upper edges) engages flat hex floor cleanly |
| **Sabfoil** (`Kraken T8` & `T6`) | `T8`: `3× M8` (`or 2×M8+M6`); `T6`: `2–3× M6` | `26 – 62 mm` | Flat/shallow top-down countersunk saddle | Direct through `Ø6.2` anchor + `8.2 mm` stepped slots (`22–95 mm` range) with Nylon countersunk cones |
| **North** (`Sonar`) & **Duotone** (`Aero SLS / D/LAB`) | `2× M8` (North `~40 mm`) / `2× M8 + 1× M6` (Duotone `30–65 mm`) | `30 – 65 mm` | Shallow tapered top-down countersunk saddle | Direct through `8.2 mm` stepped longitudinal slots with Nylon shoulder washers |

### 6.2 Single-Mount Surface Exposure & Automatic `FoilDSL` Root-Boss Healing

- **Why `98.3%` of the Wing Scans in One Unbroken Coordinate System:** On an `850–1,000 mm` wing (`650–750 cm²` projected area $\approx 1,350–1,550\text{ cm}^2$ total wetted skin), the `20 × 70 mm` riser boss contacts only `14 cm²` strictly inside the existing non-lifting fuselage pocket (`-Z`) while two button-head screws + Nylon washers cover `< 3 cm²` on `+Z` (`<= 1.7%` total area, localized strictly within span station $\eta \in [-0.04, +0.04]$). Both rounded wingtips, `100%` of the leading edge outside the `20 mm` center socket, `100%` of the trailing edge, and `98.3%` of suction and pressure skins are captured in **one continuous global coordinate lock** without ever unclamping or flipping the wing.
- **Automatic `FoilDSL` Root-Saddle Masking (`Proposed` for Scan Import Wizard):** During `FoilDSL` reverse-lofting ([foil-import-3d-scanning-export-and-rider-verbatims.md §3.2](foil-import-3d-scanning-export-and-rider-verbatims.md)), CFD-Workbench crops disconnected frame components, masks triangles inside the known stanchion bounding box (`|Y| <= 22 mm` around the bolt axis), and reconstructs the clean centerline airfoil section ($\eta = 0$) via $G^2$-continuous symmetric Hermite lofting across adjacent measured stations $\eta = \pm 0.05, \pm 0.08, \pm 0.12$ enforcing $\partial z/\partial y|_{y=0} = 0$.

---

## 7. Structural Deflection & Metrology Error Budget (`Verified` Mechanics)

### 7.1 Why Airy/Bessel Quarter-Span Supports + Central Load-Bypass Pad Are Mandatory

For a `1,200 mm` 6063-T5 `20×40 mm` extrusion ($E = 68.9\text{ GPa}$, weak-axis $I_{20} \approx 0.70\text{ cm}^4$, strong-axis $I_{40} \approx 2.60\text{ cm}^4$, linear weight $q = 5.30\text{ N/m}$) carrying a heavy `1.20 kg` wing + `0.18 kg` stanchion ($P = 13.53\text{ N}$ at $Y = 0$):

1. **Failure of Naive End-Supports ($Y = \pm 600\text{ mm}$, no center pad, `20 mm` axis vertical):**
   $$\delta_{\text{naive}} = \frac{5 q L^4}{384 E I_{20}} + \frac{P L^3}{48 E I_{20}} = 0.297\text{ mm} + 1.010\text{ mm} = \mathbf{1.307\text{ mm}} \quad (\text{26}\times \text{ over budget!})$$
2. **Airy/Bessel Quarter-Span Cross-Feet ($Y = \pm 350\text{ mm}$, inner span $b = 700\text{ mm}$, overhangs $a = 250\text{ mm}$, within `3.6 mm` of exact Airy zero-slope point $\pm 346.4\text{ mm}$) + Flush Central Stanchion Heel Pad at $Y = 0$:**
   - **Spine self-weight sag (`20 mm` weak axis):** Mid-bay sag $\delta_{\text{mid}} = \frac{q b^2}{384 E I_{20}}(5b^2 - 24a^2) = \mathbf{0.0133\text{ mm}}$; overhang tip sag at $Y = \pm 600\text{ mm}$ is **$-0.0039\text{ mm}$** (`peak-to-valley = 0.0172 mm`; only **`0.0047 mm`** in Vertical Mode on $I_{40}$!).
   - **Live `1.2 kg` wing load transfer:** Because the central stanchion's bottom EPDM bumper pad rests directly on the bench at $Y = 0$, the `1.2 kg` wing weight passes straight into the table (**`< 0.002 mm` bending/torsion transferred into the `1,200 mm` marker bar** between empty-frame calibration and wing scanning!). Meanwhile, the `110 mm` stanchion cantilever deflects by only $\delta_c = \frac{P_{\text{wing}} L_c^3}{3 E I_{40}} = \mathbf{0.0029\text{ mm}}$ (a rigid translation of the wing with zero twist distortion).
   - **Simplifier Note on Raw Mill Straightness (`~0.3–0.5 mm/m`):** Extruded aluminum is *not* assumed straight off the saw. The one-time **Empty-Frame Master Calibration Scan** records the true 3D centroids $\{M_j\}$ of the as-built bar; only *differential deformation between calibration and scan* enters the error budget!

### 7.2 Thermal Drift & Combined RSS Volumetric Error Budget (`1,100 mm` Wing Span)

With 6063-T5 thermal expansion $\alpha = 23.4 \times 10^{-6}\text{ K}^{-1}$, a $\Delta T = \pm 2.0\text{ }^\circ\text{C}$ shop temperature swing over a `15-minute` session produces $\Delta L = 23.4\times 10^{-6} \times 1,200 \times 2.0 = \mathbf{0.0562\text{ mm}}$ full-bar expansion (**`±0.0257 mm` from center $Y = 0$ out to a `±550 mm` wingtip**):

| Error Source (`1,100 mm` Wing Span, Half-Span `550 mm` from Center Datum) | Magnitude (`mm`) | Mitigation / Physical Basis (`Confidence`) |
|---|---:|---|
| Differential elastic spine sag (empty calibration vs. `1.2 kg` wing on Airy + heel pads) | `±0.017` | Euler-Bernoulli overhang balance + central stanchion load-bypass pad (`Verified`) |
| Thermal expansion over `15 min` indoor scan (`assume: ΔT <= ±2.0 °C` away from direct sun) | `±0.028` | `α = 23.4 ppm/K` from center $Y=0$ (`Verified`); larger shifts caught by `1,100.0 mm` fiducials |
| AESUB Blue sublimating spray film thickness (glossy wings only; `0.000 mm` on bare matte carbon) | `±0.010` | Published AESUB Blue micro-porous layer `8–15 μm` (`Verified` manufacturer spec) |
| Blue-laser scanner single-frame + calibrated marker-constellation residual (`Raptor` / `MetroX`) | `±0.048` | `0.02 mm` single-frame + `0.05 mm/m × 0.55 m` from center datum (`Verified` spec) |
| **Combined Root-Sum-Square (RSS) Semispan / Volumetric 3D Uncertainty** | **`±0.059 mm`** | **Well inside our `±0.05–0.08 mm` hydrofoil metrology target (`±0.04°` mid-chord twist)** |

> [!NOTE]
> **Explicit Marked Assumption (`NG2`):** `assume:` ambient room temperature remains within `±2.0 °C` between the master frame calibration and wing scans (standard indoor workshop/garage out of direct sunlight). *Confirmation:* CFD-Workbench checks scanned distance $\|F_{+550} - F_{-550}\|_2$ against `1,100.00 mm × (1 + α·ΔT)`. *If violated* (e.g., `+15 °C` outdoor sun heating black anodizing): `0.38 mm` isotropic thermal stretch occurs, which CFD-Workbench's 3-fiducial scale check flags and linearly temperature-compensates automatically.

---

## 8. Step-by-Step `30-Minute` Assembly (4 mm Hex Key Only) & Scanning SOP

### 8.1 One-Time Frame Assembly & Master Calibration (`~30 Minutes`)

1. **Bolt Airy Cross-Feet (`8 min`):** Slide M5 T-nuts into the bottom slot of the `1,200 mm` spine at **`Y = -350 mm`** and **`Y = +350 mm`** (`250 mm` inward from each end). Square two `180 mm` cross-feet perpendicular to the spine with `90°` cast gussets and tighten with a `4 mm` hex key. Stick EPDM pads under the `4` foot tips.
2. **Mount Central Stanchion & Load-Bypass Heel Pad (`7 min`):** Bolt the `140 mm` central stanchion perpendicular to the spine at **`Y = 0.0 mm`** using dual `90°` gussets so it slides smoothly along $+X$ (`50–70 mm` clear gap range). Stick the `5th` EPDM pad under the stanchion heel at $Y = 0$ so it kisses a flat table simultaneously with the `±350 mm` feet (`0` rocking). Bolt the universal slotted M6/M8 adapter plate on top.
3. **Snap Slot Seals, Punch `3` Fiducials & Stick `160` Markers (`10 min`):** Press matte-black `6 mm` PVC cover strip into unused slots. Clamp a `1,200 mm` steel rule once, center-punch the `3` reference dimples at `-550.0`, `0.0`, and `+550.0 mm`, wipe with `99%` IPA, and stick the `160` `6 mm` markers per the §4.3 coordinate schedule (zero tweezers or caliper obsession required).
4. **Record Master Empty-Frame Calibration (`5 min`, Done Once Per Year):** Place the bare jig (no wing mounted) on a turntable, run `CrealityScan` / `Revo Scan 5` in **Global Marker Calibration Mode** around all `4` faces (`2` passes), and save **`master-frame-markers.ply` / `.marker`**. Because the markers sit on fixed orthogonal planes correlated with the `3` fiducials and stanchion saddle, locking future scans onto `master-frame-markers` automatically delivers every wing pre-aligned to CFD-Workbench's **`(X = chord aft, Y = span, Z = lift)`** axes!

### 8.2 Repeatable `< 6-Minute` Hydrofoil Wing Scan Operating Sequence

1. **Bolt Wing (`25 s`):** Fasten the wing's fuselage holes onto the universal saddle (`+ 20×20 mm` riser block for recessed `AXIS/KT/Armstrong` pockets) using two M6 or M8 screws + Nylon washers; slide stanchion to **`60 mm` TE gap** (`50 mm` if root chord `> 160 mm`) and snug the two M5 gusset bolts.
2. **Optional Gloss Mist (`15 s`):** If clear-coated mirror gloss, mist a light satin veil of **AESUB Blue** from `250 mm` away (skip on sanded matte finishes).
3. **Load `master-frame-markers` & Run 4 Continuous Blue-Laser Passes (`3.5 min` @ `0.10–0.15 mm` point pitch):**
   - **Pass 1 — Suction Broadside (`+Z`, `45 s`):** Sweep tip-to-tip (`Y = -500 -> +500 mm`) at `~300 mm` standoff looking down onto suction skin + Top `40 mm` marker face.
   - **Pass 2 — Leading-Edge Nose Wrap (`±25°..±65°` around `-X`, `60 s`):** Tilt `~35°` above chord plane sweeping port-to-starboard, then stand jig upright (or tilt `-35°` below chord plane) sweeping starboard-to-port so crossed blue laser lines overlap `60°` across $R_{\text{LE}}$ while locking simultaneously onto Front `20 mm` + Top/Bottom `40 mm` markers.
   - **Pass 3 — Pressure Broadside (`-Z`, `45 s`):** Sweep tip-to-tip across pressure skin + Bottom `40 mm` marker face.
   - **Pass 4 — Razor Trailing-Edge & Rounded-Tip Closure (`+X` & `±Y`, `45 s`):** Sweep along the `0.4–0.8 mm` trailing edge at `±45°` locking onto Aft `20 mm` markers, pausing `3 seconds` around each rounded wingtip.
4. **1-Click Import into CFD-Workbench (`< 30 s`):** Export fused `.ply` / `.stl` (`0.12 mm` mesh pitch, zero hole-filling on LE/TE in scanner app) and drop into CFD-Workbench $\to$ auto-strips disconnected spine triangles, checks `1,100.0 mm` fiducials, masks the `|Y| <= 22 mm` bolt saddle, fits certified `FoilDSL` with interactive **3D Deviation Heatmap (`green < 0.05 mm`)**, and unlocks `4-View CAD`, `/analyze`, `Live Flow (GPU)`, `OpenFOAM v2512`, and `RiderVerbatimLog` immediately!

---

## 9. Open Questions & Handoff to `/specify`

1. **Bundled Printable `1:1` Marker Stencil & Master Frame Preset in CFD-Workbench:** Should CFD-Workbench's `Scan Import Wizard` ship a 1-click **"Export Printable 1:1 A4/Letter Tiled Marker Stencil PDF"** (matching the §4.3 `160`-dot Golomb constellation) plus built-in auto-recognition of the `3` fiducials (`-550 / 0 / +550 mm`) for automatic thermal scale compensation and `(X, Y, Z)` datum alignment? *(Recommendation: Yes — zero-dependency pure-C# SVG/PDF stencil export + automatic 3-fiducial scale & pose lock.)*
2. ** Companion `.STL` Printable Parts Bundle (`docs/hardware/` or `Export -> Calibration Jig Parts`):** Should we commit the two tiny printable helper STLs (**Universal `M6/M8` Slotted Adapter + `20×20×70 mm` Deep-Pocket Riser** and **`30°` Snap-In T-Slot Marker Outrigger Wedge**) so users with a desktop FDM printer save `$7.50` and cut zero metal? *(Recommendation: Yes — generate clean-room parametric STLs via existing `StlExport.cs` conventions during `/implement`.)*
3. **Provenance Binding in `.cfdw` & `FoilIdentityDim`:** When a scanned foil is committed via this jig, should `FoilIdentityDim` (`OriginKind = scanned_3d`) record `JigFiducialScaleResidualMm` and `RmsReverseLoftDeviationMm` alongside `FoilSurfaceHash` so downstream CFD runs and `RiderVerbatimFact` comparisons know the physical scan's certified metrological grade? *(Recommendation: Yes — append non-PII metrological quality metrics to the scan import receipt.)*
