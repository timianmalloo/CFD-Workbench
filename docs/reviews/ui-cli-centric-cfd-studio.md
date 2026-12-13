---
id: ui-review-cli-centric-cfd-studio
title: "UI design direction & rubric review — CFD Studio (Sparse Industrial CLI + Side Pane)"
type: doc
status: draft
owner: "@timianmalloo"
phase: ui-design (elevate/create mode — direction brief, measurements, rubric critique, ranked plan)
tags: [ui-review, ui-design, studio, industrial-design, cli-shell, tooltips, toolbars, side-pane, mockup]
links:
  - { to: spec-cli-centric-cfd-studio, rel: documents }
  - { to: mockup-cli-centric-cfd-studio, rel: relates-to }
  - { to: design-language, rel: depends-on }
  - { to: proposal-cli-centric-cfd-experience, rel: refines }
  - { to: note-20261212-studio-stack-and-flow-decisions, rel: depends-on }
review-by: "2027-06-12"
summary: >-
  Creative direction brief (DX5/DX6), triggered-standards union (UI-T1 + UI-T3 + UI-T4), measured
  before/after economy counts (DX23), token & WCAG 2.2 AA contrast audit, structure-before-surface
  rubric critique (DX22/DX24), generic-tells check (DX3), motion inventory (DX19), Simplifier
  delete-list, and ranked plan for CFD-Workbench's primary CFD Studio workspace mockup.
---

# UI Design Direction & Rubric Review — CFD Studio

*Produced by `/ui-design` (mode: **elevate** from the exploratory proposal prototype into a governed, sparse industrial-design primary workspace). Governed by `ui-design-craft.md` (DX1–DX25), `ui-interaction-design.md` (U1–U20), `technical-ui-design.md` (TQ1–TQ12), `ui-craft-detection.md` (CD1–CD20), and root `DESIGN.md`.*

- **Surface:** `docs/mockups/cli-centric-cfd-studio.html` ([hub](../mockups/cli-centric-cfd-studio.md))
- **Specified in:** `docs/specs/cli-centric-cfd-studio.md` (Parts A, B, C)
- **Date:** 2026-12-12

---

## 1. Creative Direction Brief (DX5 / DX6 — Words Before Pixels)

- **User & emotional state:** An experienced hydrofoil designer or foiling engineer arriving in flow who wants to think in physical riding goals and flow diagnostics — not wrestle nested boxes, noisy status badges, or manual 9-filter ParaView pipelines.
- **Job-to-be-done:** Express riding and stiffness targets in a calm CLI-like stream, clarify genuine physical tensions one question at a time, mutate one authoritative `FoilDSL 4.3` model seamlessly across slash commands, inline handles, and the complementary 7-area `Manual Workbench`, stream WSL2 OpenFOAM verification live, and inspect ParaView-free 3D flow diagnostics that connect flow anomalies directly back to the governing geometric parameter.
- **Triggered standards union (mapped at Stage 1):**
  - **UI-T1 (`technical-ui-design.md`, TQ1–TQ12):** **Fires** — expert quantitative CAD, 1D coupled composite-beam sizing, and 3D CFD scalar/vector fields.
  - **UI-T2 (`ui-visual-assets.md`):** **Does not fire** — zero generated raster/video imagery.
  - **UI-T3 (`ui-interaction-design.md` U13–U15):** **Fires** — fronts a BYOK reasoning model (wrong-answer/withheld, redaction preview, explicit compute consent, and offline states required).
  - **UI-T4 (`native-client-ui-design`):** **Fires** — targets native Windows x64 and ARM64 Avalonia (`win-x64`, `win-arm64`; HTML mockup is direction evidence; native UIA/DPI/windowing proof pack required at `/implement`).
- **Archetype Signature (auto-selected from JTBD — serial command entry + parallel spatial inspection):**
  `IndustrialCliStudio { Type:Authoring+Configurator+DSS; Arch:ReactiveDAG+SpatialBounded; Layout:CliStreamWithSideViewport; Density:ComfortableStream+CompactInspector; Nav:TopPrecisionToolbar+CommandBar+WorkspaceToggle; Viewport:DesktopBound; Input:KeyboardFirst+PrecisionPointer+SpatialGestures; Color:DarkAdaptive; Type:Utilitarian+MonospaceTechnical; Depth:FlatPlanes+Diegetic3D; Sync:LocalFirst+StreamingTelemetry; Persistence:LocalDevice; Feedback:OptimisticPreview+ConfirmedGate; Motion:Micro; Pacing:UserDriven; Transition:HardCut; A11y:WCAG_2.2_AA+ReducedMotion; x-platform:"windows"; x-framework:"avalonia"; }`
- **Three defining adjectives — and their opposites:**
  1. **Economical, not boxed-in** — whitespace, typography, and collapsible 1-line receipts group the stream (`DX13`), eliminating box-in-box dashboard soup.
  2. **Tactile, not opaque** — one `44 px` precision toolbar, keyboard+hover contextual tooltips, clickable flow-to-geometry pins, and a 1-click `Manual Workbench` toggle (`Ctrl+\`) keep full engineering authority at the user's fingertips without visual clutter.
  3. **Candid, not promotional** — zero `LAB-01` marketing claims, zero `FR-020` internal requirement codes in UI copy, explicit local-vs-CFD discrepancy `δ`, and honest sizing-only beam boundaries.
- **Named references (adapt, never clone — DX4):**
  - **Claude Artifacts & Google Antigravity (AGY):** Borderless conversational stream on the left paired with a dedicated, spacious single-focus side artifact viewport on the right.
  - **Apple Pro Apps / Dieter Rams (Braun) Industrial Design:** Restrained single-line precision chrome, subtle status dots instead of heavy button tiles, spacing-as-grouping, and rich contextual tooltips that reveal depth on demand.
  - **CFD-Workbench `DESIGN.md`:** Invariant `#17272c` graphite scientific viewport, single earned teal accent (`#88d8c6` Dark / `#006c67` Light / `#ffee58` HC), Crameri `vik` & `batlow` scientific palettes, tabular monospace numerics.
- **Anti-goals:** Never a grid of 4 KPI boxes stacked above 2 small charts and a permanent yellow warning banner; never chat bubbles with avatars; never internal requirement codes (`AI-04`, `COMMIT-05`, `DR-F2-1`) in user-facing copy; never rainbow/jet/Turbo colormaps.
- **Personality in three moves (DX6):**
  - *Type:* System grotesque (`14 px / 1.56`) for calm prose paired with tabular `ui-monospace` (`12–13 px`) strictly for commands, collapsible receipts, and unit-bearing quantities — separating narrative intent from deterministic numbers at a glance.
  - *Color:* Neutral dark/light planes + invariant `#17272c` scientific graphite, reserving the single teal accent (`--primary`) strictly for the active prompt glyph, primary Run trigger, and active focus/selection so scalar flow colormaps (`vik`/`batlow`) own all chromatic attention.
  - *Space:* Generous `28 px` horizontal stream margins and `20 px` inter-turn vertical rhythm (`6 px` intra-turn) replace card borders, while the side pane dedicates `> 85%` of its pixel area to a single visual canvas.

---

## 2. Measurements (DX23 — Before vs. After Elevation & Token/Contrast Audit)

### 2.1 Structural Economy Delta (Exploratory Prototype vs. Elevated CFD Studio)

| Measured Dimension (Default Flow State) | Exploratory Prototype (`cli-centric-cfd-experience.html`) | Elevated Studio (`cli-centric-cfd-studio.html`) | Delta |
|---|---|---|---|
| Simultaneous bordered card/box containers on screen | `14` (5 stage boxes + 5 message boxes + 4 KPI/panel boxes) | **`1`** (optional floating Station Cut inset; `0` in CLI stream) | **`−93%` box clutter** |
| Simultaneous competing visual panels in right pane | `3–4` stacked vertically (KPI row + canvas + chart + banner) | **`1`** full-height focal canvas (+ optional inset toggle) | **Single focal point (`DX18`)** |
| Top-level persistent chrome height | `88 px` (2 stacked header/stage bars) | **`44 px`** (1 precision toolbar; stage dots merged into single side-pane lens bar) | **`−50%` vertical chrome & `−5` duplicate nav buttons** |
| Permanent multi-line warning banners on screen | `1–2` always expanded | **`0`** (moved into focus+hover Precision Tooltips & 1-line receipts) | **Zero banner fatigue** |
| `FR-020` internal IDs / jargon in product UI copy | `11` (`AI-03`, `COMMIT-05`, `DR-F2-1`, `TQ9`, `Grill-Me`, etc.) | **`0`** | **100% `FR-020` clean** |
| `LAB-01` banned superlatives in product UI copy | `0` | **`0`** | **100% `LAB-01` clean** |
| Self-contained HTML payload size | `102,718 B` | **`145,630 B`** (`142.2 KiB`, `< 250 KB` budget, incl. 5-preset 3D camera, direct 3D slice dragging & 3-part narrative) | **Within `< 250 KB` budget** |
| External network requests / CDNs | `0` | **`0`** | **Offline-ready (`DX8`)** |

### 2.2 Linter, Token & WCAG 2.2 AA Contrast Measurements

- **`design-lint.py DESIGN.md --strict` (inward):** `clean - all token references resolve (0 warning(s)).` (**Verified**)
- **`ui-craft-gate.py` (outward Impeccable 0.1.46 binary status):** Fail-closed exit `127` on this `win-arm64` host (`no binary for windows-arm64` in upstream Impeccable `0.1.46` — recorded per `CD9`, never reported as a detector pass). Deterministic Python static & 17-pair token/contrast audit (including invariant `.side-pane` tokens `--vp-selection`, `--on-station`, `--vp-warning`, `--vp-danger`, `--vp-success`) executed directly:
  - **CSS custom properties:** `45` declared, `45` actively used, **`0` unused**, **`0` off-`DESIGN.md` hex values** (all `46` hex literals resolve to root `DESIGN.md`).
  - **WCAG 2.2 AA rendered token contrast across all 3 themes (chrome + invariant side-pane pairs):**
    - **Dark:** worst text pair `--station / --vp-selection` = **`5.76:1`** (`≥ 4.5:1` AA), worst UI pair `--control-line / --surface` = **`4.27:1`** (`≥ 3.0:1` AA).
    - **Light:** worst text pair `--primary / --bg` = **`5.59:1`** (`≥ 4.5:1` AA; side-pane invariant worst text `--station / --vp-selection` = `5.76:1`), worst UI pair `--control-line / --bg` = **`3.13:1`** (`≥ 3.0:1` AA).
    - **High-Contrast:** worst text pair `--station / --vp-selection` = **`5.76:1`**, worst UI pair `--vp-success / --viewport` = **`11.89:1`**.
  - **Multi-View 3D Orbit & Structured Narrative Refinement Verified:** Added orthonormal 3D camera projection with `Iso · Top · Side · Front · Back` presets (`1–5` hotkeys), free pointer-drag + scroll-wheel + keyboard `Arrow`-key perspective rotation (`TQ11` multimodal parity), 3D painter's-algorithm surface mesh shaded with Crameri `vik`/`batlow`, 3D helical `Q` tip-vortex ribbons, 3D `η` cutting plane, 3D `2g` deflected ghost envelope, 3D-projected causality pins, and the 3-part **Design Intent → Qualitative & Quantitative Performance (Met vs. Gap) → Proposed Next Actions (Ranked)** narrative across both the CLI stream and `Verdict` lens (with `.vp-surface` invariant token overrides preserving `≥ 5.76:1` contrast in Light mode).
  - **Independent Stage-4 Adversary Rework Closed:** First independent UX & Accessibility + Simplifier review (`1e63c225-aa90-4d0f-af2f-d4d0bff483be`) caught (1) Light-theme viewport token collisions inside `.side-pane`, (2) global `Escape` / hover-bridge `SC 1.4.13` tooltip persistence / `aria-describedby` / 7 slider labels / arrow-key `tablist` & `menu` / `26 px` segmented target height, (3) `Sim` dash+marker differentiation, dedicated `Polars` & `Sim` tables, unit-bearing axis ticks, and dynamic `batlow` colorbar on `Wall Shear`, (4) true zero-data `empty` side pane + working `Configure API key` modal in `offline`, and (5) Simplifier consolidation of the duplicate 5-stage top nav row and 3 duplicate `Manual Workbench` jump buttons. All five items were fixed in `cli-centric-cfd-studio.html` and re-submitted for independent verification.

---

## 3. Motion Inventory (DX19) & Copy Table (DX21)

| Animated Moment | Purpose | Duration & Easing | Reduced-Motion Fallback |
|---|---|---|---|
| Toolbar / chip / choice hover & active highlight | Tactile micro-feedback | `140 ms cubic-bezier(0.2, 0, 0, 1)` | Collapses to `0.01 ms` instant |
| 1-line receipt chevron rotation (`▸ → ▾`) | State orientation on expand | `140 ms cubic-bezier(0.2, 0, 0, 1)` | Instant |
| Steady RK4 streamline dash phase & live solver stream | Depicts mean-flow direction / live solver heartbeat | `160 ms` discrete canvas tick | Frozen static dashed streamlines & manual step |

**Drafted Product Copy Highlights (`FR-020` & `LAB-01` Verified Clean):**
- Empty state: *"Start a hydrofoil design or simulation — Describe riding goals, rider mass, stiffness targets, and speed floors in plain English, or run `/seed` to open a catalog baseline."*
- Refusal state: *"Leading tip corner radius 95.0 mm exceeds available tip chord — At 920.0 mm span, the largest leading corner radius that preserves the 5.00 mm minimum flat tip edge is 42.4 mm."* + 1-click `Use feasible 34.0 mm`.
- Beam tooltip: *"UD 135 GPa carbon spar (+10 deg washout) · EI = 1353 N*m2 · 1g deflection 1.03% (2g drop 2.06%), tip twist -0.42 deg. Sizing estimate only — not structural sign-off."*

---

## 4. Rubric Critique (DX22 / DX24 — Structure Before Surface)

| # | Location | Dimension | Sev | Evidence | Recommended Fix | Confidence |
|---|---|---|---|---|---|---|
| 1 | Native Windows Avalonia target (`UI-T4`) | Native Desktop Proof (`DX9a`) | 3 (Major, `/implement` gate) | Self-contained HTML mockup proves spatial economy, 9-state coverage, contrast ratios, and `Studio ⇄ Manual Workbench` flow, but cannot prove Windows UI Automation (`UIA`) tooltip announcements, `PerMonitorV2` DPI scaling, or Silk.NET OpenGL/Vulkan swapchain hosting inside Avalonia. | Execute the 1-day Avalonia + Silk.NET `win-arm64`/`win-x64` GPU viewport spike in `/design-slice` and attach the native Desktop harness proof pack in `/implement`. | **Verified** |
| 2 | Flow canvas hotspot pins (`1`, `2`) | Keyboard Spatial Parity (`TQ11`) | 2 (Minor) | Pins `1` and `2` are native `<button>` elements reachable via `Tab`/`Enter` and 3D spanwise section slicing already supports `[` / `]` / `0` keyboard stepping + direct 3D on-plane dragging, while continuous chordwise `x/c` surface probing awaits native shader picking. | Add arrow-key chordwise `x/c` probe shortcuts on the native GPU Flow canvas in `/design-slice`. | **Verified** |
| 3 | Side-pane lens bar & camera pill at `< 880 px` | Narrow-Viewport Reflow (`DX16`) | 1 (Nit) | At `1024 px` all 5 lens tabs and all 5 camera buttons (`Iso · Top · Side · Front · Back`) fit cleanly with `0 px` horizontal overflow; below `640 px` half-split widths the floating camera pill approaches the top-left orientation triad. | Collapse camera labels to compact 1-letter icons (`I · T · S · F · B`) below `680 px` pane width in `/design-slice` layout tokens. | **Verified** |

---

## 5. Generic-Tells Self-Check (DX3) & Simplifier Delete-List

- **Violet/indigo AI gradient:** Absent (`DESIGN.md` teal + graphite `#17272c` only).
- **Card-in-card borders & uniform stat tiles:** Eliminated (`0` cards in CLI stream; `0` stat boxes in bottom readout strip).
- **Placeholder copy / fake numbers:** Absent (all seawater/cavitation/beam quantities computed from verified ITTC 15 °C & KB 12 equations).
- **Emoji iconography:** Absent (typographic symbols `›`, `▸`, `↶`, `↷`, `◫` and vector/canvas geometry only).
- **Happy-path-only mockup:** Absent (all 9 states wired in review harness: `flow-ready`, `clarifying`, `candidate`, `sim-confirm`, `streaming`, `empty`, `offline`, `refused`, `overflow`).

```text
delete:  13 bordered message/KPI/stage boxes removed from the primary workspace in favor of whitespace, 1-line disclosures, and 1 focal side canvas.
delete:  2 redundant AI UI surfaces (standalone AI Notebook + separate Area 2 CAD AI Sidebar) retired in favor of one primary CFD Studio shell.
delete:  11 internal requirement/process jargon strings removed from user-visible UI copy (FR-020).
yagni:   0 ParaView / pvbatch runtime dependencies required — WSL2 OpenFOAM v2512 native functionObjects emit reduced .vtp bundles directly.
net:     -13 screen boxes, -2 duplicate product UIs, -1 external software dependency.
```

---

## 6. Ranked Plan (DX25)

1. **Highest-leverage next step (`/design-slice` — Must-Do First):** Define the component contracts for `StudioShellViewModel`, `FoilReq 2.0` (`StiffnessBlock` + C# 19-element 1D coupled composite beam solver verified against `Ng et al. 2024`), `SimReq 1.0 → TypedCaseModel` compiler, WSL2 in-situ `.vtp` `FlowArtifactBundle` reader, and run the 1-day Avalonia + `Silk.NET` GPU viewport frame-time spike on `win-arm64` / `win-x64`.
2. **Must-fix before merge to `main` (Repository Gate):** Resolve the pre-existing `docs-graph.py` `SURFACE_LIMIT = 100` ceiling (either bump `SURFACE_LIMIT` in the pack or archive superseded `docs/mockups/workbench-v1..v9.html` prototypes) so `check-docs.py` passes with the new `.html` companions indexed.
3. **Worth doing during `/implement` (Polish):** Add keyboard chordwise surface-probe stepping (`←`/`→` along `x/c`, `[`/`]` along `η`) inside the native `Flow` viewport to pair with clickable causality pins.
