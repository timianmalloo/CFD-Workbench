---
id: design-language
title: "CFD-Workbench — design language"
type: design-language
status: in-review
owner: Product and UX
phase: specify
tags: [ui, hydrofoil, tokens]
links:
  - { to: mockup-workbench-v6, rel: relates-to }
  - { to: design-foildsl-authoring, rel: relates-to }
  - { to: spec-cfd-workbench-v1, rel: implements }
  - { to: spec-cfd-workbench, rel: relates-to }
  - { to: workbench-direction, rel: refines }
  - { to: mockup-workbench-v1, rel: relates-to }
  - { to: mockup-workbench-v2, rel: relates-to }
  - { to: mockup-workbench-v3, rel: relates-to }
  - { to: mockup-workbench-v4, rel: relates-to }
  - { to: cad-editing-views, rel: relates-to }
  - { to: thick-client-shell, rel: relates-to }
  - { to: mockup-property-grid, rel: relates-to }
  - { to: mockup-status-bar, rel: relates-to }
review-by: 2027-03-19
summary: >-
  The instrument-panel vocabulary for a cross-platform hydrofoil workbench.
  Light or dark technical panes surround one geometric canvas; a single teal
  selection joins curves, stations, and the precision inspector.
designmd_version: alpha
archetype: "ParametricWorkbench { Type:Configurator; Arch:SpatialBounded; Layout:ViewportWorkbench; Density:Compact; Nav:TaskTabs+CommandPalette; Viewport:DesktopBound; Input:PrecisionPointer+SpatialGestures+KeyboardFirst; Color:DarkAdaptive; Type:Utilitarian; Depth:Diegetic3D; Sync:LocalFirst; Persistence:LocalDevice; Feedback:Optimistic+Confirmed; Motion:Micro; Pacing:Freeform; Transition:HardCut; A11y:WCAG_2.2_AA; }"
modes: [light, dark, contrast, compact, comfortable]
colors:
  primary: "#006c67"
  on-primary: "#ffffff"
  canvas: "#f0f2f1"
  surface: "#fbfcfb"
  surface-soft: "#e8edeb"
  ink: "#1b2929"
  ink-mute: "#526362"
  hairline: "#c9d3cf"
  control-line: "#788d87"
  selection: "#d8eeea"
  success: "#24653f"
  warning: "#895900"
  danger: "#a92e37"
  focus-ring: "#006c67"
  viewport: "#17272c"
  viewport-soft: "#243a40"
  viewport-ink: "#edf4f2"
  viewport-mute: "#afc6c7"
  viewport-grid: "#344b50"
  foil: "#85c9c4"
  foil-edge: "#c4e7df"
  station: "#66ddc8"
  guided-preview: "#d9a6ff"
  focus-ring-viewport: "#66ddc8"
  danger-viewport: "#ffaeb5"
  warning-viewport: "#efc576"
  foil-shade-lit: "#3f6a6c"
  cividis-0: "#00224e"
  cividis-1: "#434e6c"
  cividis-2: "#7d7c78"
  cividis-3: "#bcae6c"
  cividis-4: "#fee838"
  batlow-0: "#011959"
  batlow-1: "#215f61"
  batlow-2: "#818232"
  batlow-3: "#f19d6b"
  batlow-4: "#faccfa"
  vik-neg2: "#001261"
  vik-neg1: "#2d7ba5"
  vik-zero: "#ebe6e2"
  vik-pos1: "#c37243"
  vik-pos2: "#590008"
  dark-canvas: "#172326"
  dark-surface: "#1e2d31"
  dark-soft: "#2a3d40"
  dark-ink: "#ebf3f0"
  dark-mute: "#b2c4bf"
  dark-line: "#49605b"
  dark-control: "#79928c"
  dark-primary: "#88d8c6"
  dark-on-primary: "#172326"
  dark-selection: "#274c47"
  dark-success: "#92d1a5"
  dark-warning: "#efc576"
  dark-danger: "#ffaeb5"
  contrast-bg: "#000000"
  contrast-ink: "#ffffff"
  contrast-primary: "#ffee58"
typography:
  welcome: { fontFamily: "system-ui, sans-serif", fontSize: 32px, fontWeight: 600, lineHeight: 1.2 }
  title: { fontFamily: "system-ui, sans-serif", fontSize: 24px, fontWeight: 600, lineHeight: 1.2 }
  heading: { fontFamily: "system-ui, sans-serif", fontSize: 18px, fontWeight: 600, lineHeight: 1.3 }
  body: { fontFamily: "system-ui, sans-serif", fontSize: 14px, fontWeight: 400, lineHeight: 1.5 }
  label: { fontFamily: "system-ui, sans-serif", fontSize: 13px, fontWeight: 500, lineHeight: 1.4 }
  caption: { fontFamily: "system-ui, sans-serif", fontSize: 12px, fontWeight: 400, lineHeight: 1.4 }
  numeric: { fontFamily: "ui-monospace, monospace", fontSize: 13px, fontWeight: 400, lineHeight: 1.4 }
  prop: { fontFamily: "system-ui, sans-serif", fontSize: 11px, fontWeight: 400, lineHeight: 14px, fontFeature: "tnum lnum" }
  prop-title: { fontFamily: "system-ui, sans-serif", fontSize: 13px, fontWeight: 600, lineHeight: 18px }
  prop-note: { fontFamily: "system-ui, sans-serif", fontSize: 11px, fontWeight: 400, lineHeight: 14px }
  prop-text-scale: { values: "1, 1.25, 1.5, 2", stackedFrom: 1.5 }
rounded: { none: 0px, sm: 4px, md: 8px, pill: 9999px }
spacing:
  scale: [2, 4, 8, 12, 16, 24, 32, 48, 64]
  target: 44px
  target-dense: 32px
  dense-gap: 8px
  sidebar: 216px
  inspector: 286px
  titlebar: 64px
  taskbar: 52px
  statusbar: 36px
  rail: 68px
  menubar: 32px
  toolbar: 44px
  paramrow: 40px
  dock-left: 260px
  dock-right: 300px
  bottom: "clamp(200px, 30%, 360px)"
  bottom-tabs: 32px
  palette: 56px
  viewport-title: 32px
  shell-statusbar: 24px
  w-num-sm: 64px
  w-num-md: 80px
  w-num-lg: 160px
  prop-head: 24px
  prop-row-ro: 20px
  prop-row-input: 24px
  prop-edit-box: 20px
  prop-value: 62px
  prop-unit: 24px
  prop-indent: 22px
  prop-indent-sub: 32px
  prop-inset: 8px
  toast-w: 420px
  toast-inset: 12px
  view-gutter: 4px
  mode-bar: 32px
  mode-bar-inset: 8px
  mode-bar-gap: 4px
  mode-bar-button-pad: "0 8px"
  scope-chip-pad: "0 8px"
  mode-plate-pad: "5px 8px"
  mode-reason-pad: "6px 8px"
  mode-reason-w: 360px
  station-strip: 84px
  station-strip-inset: 4px
  station-thumb-w: 170px
  studio-side-pane: 300px
  conditions-band-speed-w: 48px
  conditions-band-water-temp-w: 40px
  conditions-band-depth-w: 54px
  conditions-band-alpha-w: 48px
  conditions-band-input-min-w: 0px
  conditions-band-input-pad: "4px 4px"
  conditions-band-water-picker-pad: "4px 2px 4px 6px"
elevation: { flat: "none", popover: "0 8px 24px rgba(0,0,0,0.16)" }
motion: { fast: 120ms, base: 200ms, toast-hold: 8000ms, easing: "cubic-bezier(0.2,0,0,1)" }
review-suggested:
  - { by: design-m12b2-3d-elevations, on: 2026-09-30, reason: "M1.2b2 adds token foil-shade-lit (#3f6a6c), the Shaded surface and Elevation lane rows (silhouette stroke carries the shape; ramp capped for 3:1 overlays) and updates the View cube row (24 px targets, focus-ring gap, focus relocation)." }
---

# CFD-Workbench design language

This is the proposed visual vocabulary for iteration. The spec owns behavior; this
file owns the tokens and copy. The [direction brief](docs/design/workbench-direction.md)
records the words-first rationale and evidence. The paired archetype is G1 with
local-device persistence, with G2 inside Results. The separate
[architecture decision](docs/adr/0003-application-stack.md) selects C#/.NET and
Avalonia for the first offline milestone; this file remains the token authority.

## 1. Atmosphere and hierarchy

Precise, composed, tactile. One large modeling view receives the strongest contrast.
The project tree establishes context at left; the selected object has one inspector
at right. A single lower work area exposes the active curve or section. Switch tasks
in place. No dashboard of independent cards, repeated box hierarchy, or hero copy.

## 2. Color and contrast

**Viewport-only state tokens (v4).** Focus and refusal on the graphite viewport use {colors.focus-ring-viewport}
(9.3:1 on {colors.viewport}) and {colors.danger-viewport} (8.78:1, re-measured at M1.2b), never {colors.focus-ring} or {colors.danger},
whose 2.45:1 and 2.30:1 on graphite fail SC 1.4.11; the in-artifact audit lists both pairs and the v4 oracle
measures the focused handle's stroke against the viewport background in all three themes.

**Viewport warning (M1.2b).** A lock or coupling ring on the viewport uses {colors.warning-viewport} (9.48:1 on
{colors.viewport}); {colors.warning} measures 2.56:1 on graphite and fails SC 1.4.11 there, so the v5 row's
"{colors.warning} lock ring" is corrected by the Point row below (`docs/design/m12b-points.md` §11.2).

**Shaded surface (M1.2b2).** The 3D view and the elevation bands shade the foil with one single-hue ramp from
{colors.viewport-soft} (grazing) to {colors.foil-shade-lit} (facing the headlight) — never a rainbow. The ramp stops at
{colors.foil-shade-lit} so every overlay keeps 3:1 on the brightest face: {colors.foil} 3.20:1, {colors.foil-edge}
4.54:1, {colors.station} 3.65:1, {colors.warning-viewport} 3.70:1. The fill is decorative (1.29–2.56:1 on
{colors.viewport}); the shape is carried by the edge strokes (`docs/design/m12b2-3d-elevations.md` §11.2).

The frontmatter is the palette record. The default chrome uses {colors.surface};
the modeling view uses {colors.viewport}. Selection uses {colors.primary} on light
chrome and {colors.station} on the canvas. **Colormap policy (spec v1 C2, KB-20):**
sequential magnitude uses **batlow** — {colors.batlow-0} through {colors.batlow-4},
five stops sampled at rows 1/64/128/192/256 of Fabio Crameri's 256-entry map (MIT,
© 2020 Fabio Crameri, via cmcrameri) — with cividis {colors.cividis-0} through
{colors.cividis-4} (CC0) as the documented alternative; signed fields (Cp, C𝒻,
vorticity, signed components) use the diverging **vik** map {colors.vik-neg2},
{colors.vik-neg1}, {colors.vik-zero}, {colors.vik-pos1}, {colors.vik-pos2} (same
licence) **pinned at the physical zero** on {colors.vik-zero}; jet and turbo are
rejected. Every flood or coloured series carries a legend with variable, unit, range
and its basis, map name and version, and a table twin. These are data colors, never
success or validity indicators.

The preview and mockup compute contrast from the rendered token values. Required
pairs are body and muted text on canvas/surface/soft/selection, labels on primary,
semantic text on surface, focus and control boundaries, and viewport text. A token
pair is accepted only at ≥4.5:1 for text and ≥3:1 for control/focus boundaries.
Decorative separators are measured separately and do not claim control contrast.
The measured table is recorded in the review evidence after rendering all themes.

## 3. Typography and numbers

{typography.title} names the current high-level task; {typography.heading} identifies
the selected section or tool; {typography.body} carries explanatory text;
{typography.label} is the normal instrument label; {typography.caption} carries
provenance; {typography.numeric} carries tabular, right-aligned numeric data. System
fonts use the platform face. DejaVu Sans and DejaVu Sans Mono are open substitutes.
Every physical value has a visible unit. Dimensionless values are labeled as such.
Coordinates, scales, and chart axes never rely on a tooltip for their unit.

## 4. Components and state contract

| Component | Default / hover / focus / active | Disabled / loading | Empty / error / success | Overflow |
|---|---|---|---|---|
| Task tab | Label; soft hover; visible focus ring; active label and underline | Disabled reason remains visible; workspace skeleton preserves shell | First run has an entry path; errors retain navigation | Scroll task strip without clipping focus |
| Action | Plain or primary by importance; hover surface; focus ring; pressed fill | Native disabled semantics with explanation; progress in reserved space | Recovery verb states the action; success in live status | Label wraps, never ellipsis on action |
| Quantity input | Label, value, unit; border hover; focus ring; exact text entry | Derived values say “From curve”; recomputation carries status | Missing value is “Not set”; invalid input has field text; valid commit announces | Horizontal precision text scroll; no truncation in value |
| Station row | Name + span + anchor role; linked canvas hover/selection; focus ring | Read-only selection still works; rows reserve loading space | Empty list teaches adding first station; duplicate span error links field | Full name via wrap/details; numeric columns retain width |
| Curve | Labeled axes, active handle, numeric equivalent; visible selected handle | Read-only plot retains data table; skeleton occupies same plot box | Root/tip starter points; invalid draft retains last valid surface; committed status | Panning preserves units and selected point |
| Geometry canvas | One foil, selected station plane, camera controls and summary | Recomputing overlay is labeled; last valid model explicitly marked | First-run example; invalid geometry points to field; updated revision in status | Fit-view and inspector collapse at narrow width |
| Scientific plot | Unit-bearing axes, line names, fixture and uncertainty labels | Stale stamp after input changes; no new result implied | No run → setup action; partial run identifies missing values; completed ≠ validated | Table alternate scrolls by region |
| Run lifecycle | Explicit prerequisites, geometry revision, method and conditions | Ready / queued / running / unavailable / cancelled | Setup guidance, log/error code, retry from retained inputs | Long paths wrap; large cell counts group digits |
| Result field | Named scalar, its colormap named in the provenance strip (batlow for speed, forces and inception speed; vik for Cp, separation and tip circulation), provenance and table alternative | Stale field stays labeled; missing field is not interpolated | Empty → run; partial field mask; success means artifact saved only | Legend never clips or disappears |

| Conditions band (A3a, as built; `docs/mockups/area3-analysis.html`; `src/CfdWorkbench.Desktop/Analysis/ConditionsBand.axaml`) | one row at the top of the model area in {colors.surface} with a {colors.hairline} rule below, only in Analysis: Speed (m/s) · Water ▾ (Salt/Fresh · 15 °C) · Depth h_ref (m, "Not set" watermark) · α (°) · **Evaluate** as a primary action ({colors.primary} fill, {colors.on-primary} label, the `modebar primary` look), then a {colors.hairline} divider and the derived q (Pa), Re_ref (`0.###E+0`, the Properties format), h/c, Fr_h, σ in {colors.ink} with tabular figures; every input carries its unit in its accessible name | hover and focus as the toolbar buttons; while a run is Running the one control reads **Cancel** (outline, not primary) and its accessible name changes; derived cells recompute as the inputs change | depth unset → h/c, Fr_h, σ read "Unavailable — depth not set"; speed ≤ 0 → "Undefined — speed ≤ 0"; a refused input shows its stable code beside the control (assertive live region) | at or under the compact width the derived group keeps q and σ and moves Re_ref, h/c and Fr_h into `More ▾`; no cell ever clips |
| Layer legend (A3a; Plan, 3D, Side/Front; `PlanLoadLayer`, `View3dLoadLayer`, `ElevationDepthLayer`) | one plate line per layer on the view, in {colors.viewport-ink} on {colors.viewport-soft}: variable, colormap, range and run ("Γ per strip · batlow 1.0 · 0–<max> m²/s · run <key>"); Γ strips use {colors.batlow-0} to {colors.batlow-4} left to right of the ramp, and the Plan's plate carries that same ramp as a bar under its text with its 0 and maximum ends (bottom right of the view, the outside-strip count stacked above it); the loading curve and the lift arrows are {colors.foil}-family strokes; the depth band and free-surface line draw in the Side and Front views | a hidden layer disappears from the canvas and from the view's accessible name (its numbers stay in the bottom panel's table twin); Historical draws the run's own revision with the Historical banner above the views | no result → no layer and no plate; outside the method envelope → a dashed outline per strip and a count plate in {colors.warning-viewport} ("dashed outline: <n> strips outside the method envelope"), never colour alone; Unavailable layer → its reason in the Layers pane | the plate wraps inside the view and never exceeds it; in 3D the lift legend starts in the caption's column, right of the axes plate, and the root-moment label slides left and wraps instead of clipping (AUX-F3, closed by POL in `docs/reviews/a3a-native.md`) |
| Analysis bottom panel (A3a; `AnalysisPanel`) | a shell slot under the dock host, Analysis only, in {colors.surface} with a {colors.hairline} rule above: a Historical banner line and an error card ({colors.danger} 1 px edge, assertive live region) when needed, then tabs **Spanwise loading · Section · Loads · Provenance** (Checks omitted: no data source, OD-4 a) in {typography.prop}, at least {spacing.prop-row-input} high, the selected tab on {colors.surface} with a {colors.primary} underline; Loads carries COPY-60 and the row "Structural: Not assessed" with COPY-227; Spanwise loading is a chart with a **Show table** twin; its axes carry five x ticks (0.00 to 1.00, root to tip) and three y ticks with faint rules, the symbols η and Cl·c/c̄ as titles (COPY-238) and the solid series named "VLM + strip" (the tier name of COPY-213); the dashed reference is named by the caption | tabs read the selected run (never the latest attempt); Running shows a static skeleton and keeps the prior run Historical | no result → COPY-206; failed → COPY-208 in the card and the prior run's tabs kept; Section → Unavailable with its reason (COPY-212) | long cells wrap; the tab content scrolls, the tab strip never does |
| Layers pane (A3a; `LayersPane`, the left side bar tab beside Properties and Browser) | one check row per layer of the selected run, at least {spacing.prop-row-input} high, in {typography.prop}, with the layer's legend beneath in {typography.prop-note} and {colors.ink-mute}; the visible flag is the controller's, the pane keeps no state | hover and focus as a check box; toggling raises one `LayersChanged` | no run → COPY-206 ("No analysis yet. Set the conditions, then Evaluate.") | the legend wraps; the pane scrolls |
| Analysis result groups (A3a; `PropertiesPane` in Analysis) | the identity, then the tier as a pill chip ({rounded.pill}, the `modebar-chip` look, text in {colors.ink-mute}; COPY-213), then the projection's groups (Wing result, Conditions, Labels, Section (2D)) and the read-only Wing last, all in one scrolling column whose bar stays visible; the Wing is not pinned in Analysis and has no scroll of its own | Conditions is collapsed at first (its numbers are in the band and the Provenance tab); a group twirls as in CAD | the Tier is a chip, never a row; Historical and Failed keep the chip and add the banner and card above the groups | at 1500 x 870 the Wing result and Labels headers and the first Labels rows are in view; the rest is one visible scroll away |
| Feasibility matrix | Constraint × operating point; satisfied / violated / Unavailable with reason; tier chip and both Ncrit per cell | Cells reserve space while recomputing; read-only for a Historical run | Empty until a goal state exists (teaches "New brief"); Unavailable cells name the reason | Seven columns scroll horizontally with a sticky first column |
| Checks drawer | Rule id · version · severity · located violation · Jump · Exclude with reason | Evaluating shows a skeleton row set; excluded rows stay listed struck | Zero findings is a stated state; a failed evaluation names the rule family | Long rule messages wrap; count in status strip |
| Assistant | Collapsed affordance with the destination's named entry point or COPY-56 | COPY-53 (no key) · COPY-54 (unevaluated) · COPY-58 (cap) | Rejected field COPY-55; withheld numeral COPY-57; explanation cites run or knowledge id | Long proposal diff scrolls inside the panel |
| Area strip | Seven areas in flow order, each with a readiness chip (text + shape) and the selected token on the current one | A gated area reads "gated (SPIKE-03/04)" and stays reachable; loading shows the chip's skeleton | Empty project: Setup is the only lit chip; an area's error is its chip text | Chips truncate their number, never their word |
| Prompt entry | Panel with the area's fixed entry name, capability disclosure, text box, Propose | COPY-53 / COPY-54 / COPY-58; "No assistant action here" in Export and Settings | Rejected field COPY-55; refused step COPY-78; withheld numeral COPY-57; proposal preview with per-field provenance and Accept · Discard | Payload preview scrolls; diff scrolls |
| Case preview | Table of cases with derived quantities and estimate; invalid rows flagged with the input named | Estimate "Not recorded" until measured | Empty grid teaches the first row; conflicting definition names both fields | 24+ cases scroll with a sticky header |
| Run console | As built (`src/CfdWorkbench.Desktop/Run/RunWorkspaceView.axaml`): a header with the solver's readiness, the case, Run and Cancel; **Run queue & history** at the left; at the right the cards **Pipeline status** (seven steps in order, and a badge for how the run ended), **Mesh quality gate** (each measure as text with its limit), **Residuals & force coefficients** (the drop and the window values as text, no chart) and **Failure diagnostics & case diff** (offline); measured time and cells as one line of text | Run is off until a foil is open and while a run is active; a value not measured reads "Not recorded" | No solver: Run answers with the refusal in a banner. Unsupported, mesh-gate failed, failed, cancelled each with COPY-77/80/81/82 | Text wraps in its card; the cards scroll as one column |
| Results layer list | Layers from the evidence manifest with present/absent state and reason | Reduction in progress shows the layer's skeleton | Absent layer COPY-84; no supported criterion COPY-85 | Many samples scroll; the selected sample is sticky |
| Replay timeline | Held variable named, sample ticks, Play · step back · step forward · scrub | Paused on a failed sample with its reason | Empty when no compatible series | Long series compress ticks, never labels |
| Candidate card | Status, tier, evaluations, objective and constraint values per point, Accept opens an edit draft | — | No candidates: the experiment's terminal reason | Many candidates paginate |
| Point (v10, M1.2b — supersedes the v5 control-vertex row on the Plan view) | a point of a rail drawn on the Plan view: Anchor = 12 px hollow square on the curve, Control = 11 px filled circle off the curve, root/tip end = 14 px hollow diamond, handle = 9 px hollow circle joined to its point by a 1 px line, strokes {colors.foil} (handles {colors.focus-ring-viewport}); a 28 px hit circle; the dashed control polygon behind; a named button peer with bounds, focus, selection and Invoke whose name carries curve, index, type and span/aft in mm (handles: direction, angle, length) | default · hover (ring r 10, 1.5 px {colors.viewport-mute}) · selected (anchor, end, handle filled {colors.station}; a control point turns hollow with a 2 px {colors.station} stroke and centre dot — fill and shape, never colour alone) · focus (ring r 13, 3 px {colors.focus-ring-viewport}, 1 px viewport gap) · locked/coupled (dashed ring r 11 {colors.warning-viewport}) · draft (curve follows, crossing marker {colors.danger-viewport}) · read-only (dimmed, no hover); high contrast: {colors.contrast-ink} strokes, {colors.contrast-primary} selection and ring | drag or ←→/↑↓ nudge 0.01 · 0.1 · 1 mm (⌘ · plain · Shift) commits one undo step at release; Shift-drag locks to one axis; Escape cancels; Return types a value; Tab leaves after the last target |
| View cube | viewport corner, 3 depth-sorted faces of 6, lettered T·F·S·B·K·P | default · face hover · current view filled with {colors.station} · keyboard focus ring | face = named view; label names the camera or "Free · az · el" · M1.2b2: a face is a target only while a 24 px circle fits inside it (else View ▸ Camera is its equivalent); chevrons ≥ 24 px; the current face's letter is {colors.viewport}; the focus ring keeps a 1 px {colors.viewport} gap (it is {colors.station}-coloured on a {colors.station} face); when a focused face loses its area or the cube hides, focus moves to the current face or the view; the faces and four orbit chevrons (90°) are Buttons in Tab order ("Front view", "Orbit left 90°"); Home = Iso; no transition animation |
| Shaded surface (M1.2b2) | the placed foil (both halves) as painter-sorted triangles on the {colors.viewport-soft} → {colors.foil-shade-lit} ramp with one headlight; the silhouette (edges between front- and back-facing triangles, and boundary edges) and the LE, TE and tip outline 1.5 px {colors.foil} in every view and band — the fill is decorative, so these strokes carry the shape (SC 1.4.11); overlay text sits on a {colors.viewport-soft} plate; authored sections 1 px {colors.foil-edge}; the selected station 3 px {colors.station} with a name chip | default shaded · wireframe (no fill; ten intermediate sections 1 px {colors.viewport-mute}) · not checked (dimmed, title "· not checked") · error (last mesh kept with a note) | display only — never an edit surface; caption "Display · x aft, y starboard, z up · twist about the leading edge" |
| Elevation lane (M1.2b2) | a captioned strip under an elevation band: one channel against span (t/c under Front on the band's span axis; twist under Side, root left, zero line {colors.viewport-mute}, positive up); curve 2 px {colors.foil}, dashed polygon and Point-row glyphs | as the Point row; a clamped drag shows its reason in the probe | caption names channel, unit and span direction ("Thickness t/c (%) · tip ← root" under the Front band, "Twist (°) · root → tip"); tick labels thin when they collide |
| Control vertex (v5; superseded on the Plan view by the Point row below — its `role=slider` and {colors.warning} lock ring do not apply there) | `role=slider` vertex of a curve's control frame — every curve's frame is drawn in the elevation that shapes it, the active one at full opacity, the others at 0.62 but operable: 13 px square (interior), circle r 6.5 (lever), diamond (end vertex, on the curve), a 20 px transparent hit circle, the dashed polygon behind; η and value in the accessible value | default · selected · coupled (dashed ring on both root vertices under the root-mirror lock) · locked (a {colors.warning} lock ring, `aria-readonly`, the lock named in the accessible value) · draft open (curve solid, frame dashed) · focus ring {colors.focus-ring-viewport} ≥ 3 px | drag, ↑↓ value, ←→ η, Shift ×10 = draft; Return applies and keeps focus; Escape cancels and returns to Select; Delete removes (focus to the previous vertex); the curve is pulled, never passed through |
| Tool palette (v5) | vertical strip {spacing.palette} wide beside the workspace; nine verbs, each an icon with its visible name and its key in the accessible name; separators group edit · construct · display; at the 640 × 400 reflow preset a horizontal row above the viewports (names visually hidden, 44 px targets) | `aria-pressed` on the toggle tools only; disabled with the reason while a station document owns the verb; single keys act only with the workspace focused; Enter on a tool keeps focus on it | Escape cancels the draft and returns to Select; the options strip shows the tool's parameters and every pointer verb's keyboard equivalent (Insert at η · Add station at η · Measure between two η); a construction (Fair · Rebuild · Fit points · Insert · Delete) opens the one draft |
| Viewport title bar (v5) | {spacing.viewport-title} row: the view name as a button (double-click or Return maximises), a `details` menu (`summary` with `aria-haspopup=menu`; View · Display · Body · Maximise) whose closed items are not rendered | current view checked in the menu; opening focuses the first item; arrows and Home/End move, Escape closes and returns focus to the button, choosing an item returns focus before the items leave; maximised state restores with the same gesture | one viewport below 480 × 240 px; every viewport renders at its own pixel size (a scaled drawing is a defect, class UI-L) |
| Station document | editor-group tab with a full 2D section view; palette on the toolbar; section Properties | catalog original · draft open (tab dot) · modified · infeasible | Return applies as a Modified Profile revision; Escape or × closes and returns focus to Edit section |
| Selection identity (property grid, 2026-10-01; F-1, O-6) | the first block of Properties: the Plan view's glyph for the selection (square anchor, filled circle control, diamond end, small circle handle, three dots for several, dashed line for a station) at 12 px in {colors.ink}, the object's name in {typography.prop-title} ("Trailing edge · point 7 of 14", "Handle toward the tip", "3 points"), and a crumb in {typography.caption} {colors.ink-mute} only when it adds something the rows do not say (a handle's parent anchor as a link; never the Type value again) | one per selection, never two; a handle never reuses its anchor's name or helper | empty: COPY-136 + COPY-137, no identity · opening: the file name and skeleton rows · pane error: COPY-138 + Try again | the name wraps; it is never truncated |
| Property group (property grid; structure B, DR-CELL-1) | a twirl row {spacing.prop-head} high with no band: a 10 px chevron in {colors.ink-mute} at the left, the group name in {typography.prop} 600; a {colors.hairline} rule under the group | collapsed state remembered per group; the header is a Button with `aria-expanded`; on a point, position and tangent rows share one "Point" group; the Wing group is never collapsible (UI-36) and carries a state chip ("≈ preview", "Checking…", "Unavailable") | no rows → the group is not drawn | the summary truncates with an ellipsis; the name never does |
| Property row (property grid; structure B, DR-CELL-1 — the look is fixed by the operator) | one line per property, indented {spacing.prop-indent} ({spacing.prop-indent-sub} under a handle subhead): the label left in {typography.prop} {colors.ink-mute}; the value right-aligned, at least {spacing.prop-value} wide, in {typography.prop} with tabular lining figures; the unit after it in a {spacing.prop-unit} column in {colors.ink-mute}; a half-strength {colors.hairline} rule between rows; read-only rows {spacing.prop-row-ro}, editable rows {spacing.prop-row-input} | **editable value:** {colors.primary} text with a 1 px dotted underline offset 2 px (the non-colour cue, SC 1.4.1), no box; **enum** (Type, Tangent kind): {colors.primary} text + ▾ in {colors.ink-mute}, one commit rule — arrows stage, Return or a pick applies, Esc keeps, leaving drops and is announced (DR-CELL-2); **read-only:** {colors.ink} text, no underline, no ▾ (a lock glyph and reason when locked); **estimate:** "≈ " prefix, read-only; **focused** (Tab or click): an {spacing.prop-edit-box} box with a 1 px {colors.primary} boundary inside the 24 px band and the text turns {colors.ink} (SC 2.4.7); **error:** unfocused, a 1 px {colors.danger} box; focused, the 1 px {colors.primary} focus box with the 1 px {colors.danger} box just outside it (DR-CELL-3); always rail + icon + text; **warning / unavailable:** rail + icon + text | Return or leaving commits (one undo step); Escape restores; once the text differs from the committed value the field widens across the row so an expression shows whole (DC-1); the whole row is the target (clicking the label focuses the value); help text (descriptions, the angle reference) shows under the row while it has focus and is always its accessible description; a fact speaks "<label>, <value> <unit>[, locked]" | labels wrap, values never clip; at ≥ 150 % text the value drops under its label |
| Status strip (DR-STATUS-1, 2026-10-02; reconciled W7-SHELL; `docs/mockups/status-bar.html` V2) | one row {spacing.shell-statusbar} along the bottom of the window, under the dock host and every pane, full window width; {colors.surface} with a 1 px {colors.hairline} top rule; {typography.prop} (11 px, DR-DEN-3; scales with Text size). Left: the **last report**, one line, a 12 px icon by kind (info = check in {colors.ink}; warning = triangle in {colors.warning}; error = circled cross in {colors.danger}) and the text in the same colour; a warning or error also draws a 3 px inset rail of its colour at the strip's left edge. Right, items each 24 px tall split by a {colors.hairline} rule: Setup recipe status (when linked), local sweep progress + Cancel button (while running), Analysis run state (`Analysis: Current | Historical | Unavailable | no result`), selection (`TE · pt 7 of 14`), **Display units** toggle button (`Metric` / `Imperial`, Ruling 115), the estimate note (`≈ estimates`), and Text size (`Text 100 %`) | No foil: the strip shows the shell's own messages ("Opening cancelled. Nothing changed."), and the selection item is absent. Busy: "Checking the last change…" until its report replaces it. An optional action (**Try again**, **Show**, or **Show in Explorer/Finder**) sits right after the message as a 24 px button | Every report replaces the last one: **one slot, no history, no scrolling, no list** (DR-STATUS-1). A background completion never replaces a newer report (STATUS-CLOBBER). The strip is the **one polite status live region**; a field error is not repeated there (it speaks assertively at its field) | One line; the message ellipsizes at the right and its full text is the tooltip and the accessible name. At 200 % Text size the strip grows to fit one line of the larger text; when crowding the message, the right items drop in the order Text size, ≈ estimates, units, Analysis state (selection stays) |
| Toast (DR-STATUS-1; warnings only) | one card at the **bottom-right of the model area**, {spacing.toast-inset} in from its right edge and {spacing.toast-inset} above the strip; width {spacing.toast-w} or the model area less 2 × {spacing.toast-inset}, whichever is smaller; {colors.surface}, 1 px {colors.control-line} border, 3 px {colors.warning} left rail, {rounded.sm}, {elevation.popover}; a 14 px warning icon, the full report text in {typography.prop} wrapped, and a 24 × 24 px **×** ("Dismiss") | Never covers the Properties dock or the strip. It takes no focus when it opens: focus stays in the field or the view that made the change | Opens for a **warning that results from a commit** (today: the typed-chord fit above the limit). The strip shows the same report, so nothing is lost when the toast closes. A warning during a gesture (the angle run stops) goes to the strip only. **Errors never toast:** a field error stays under its field; a refused gesture shows in the strip with its marker on the Plan | Stays {motion.toast-hold}, paused while the pointer is over it or focus is inside it; closes on ×, on Esc while focus is inside it, or when the next commit starts. **One at a time:** a newer warning replaces its text and restarts the hold; an info report does not close it. Keyboard: while open the toast joins the F6 ring after the model area; Esc returns focus where it came from |
| Section mode bar (M1.2c §11.1; `docs/mockups/m12c-section-editor.html` .modebar) | one row {spacing.mode-bar} at the top of the model area in {colors.surface} with a {colors.hairline} rule below, inset {spacing.mode-bar-inset}, gap {spacing.mode-bar-gap}: the title COPY-173 (12 px 600, the station in {colors.primary}), the scope chip (a {rounded.pill} hairline pill, {spacing.scope-chip-pad}, {colors.ink-mute} text, "Shared with <stations> · " then the {colors.primary} underlined link "Make unique to <station>"; "Only <station> uses this section" when no other station shares it), Section ▾, the Curvature and Thickness ×2 toggles, a spacer, Cancel (a {colors.control-line} outline) and **Finish section** (the one {colors.primary} primary). Buttons are 24 px with {spacing.mode-bar-button-pad} and {rounded.sm}; a pressed toggle is {colors.surface-soft} with a {colors.hairline} border, never the platform accent | hover {colors.surface-soft}; focus ring on each control; Finish disabled is {colors.surface-soft} with {colors.ink-mute} text and its reason in its help text | "Checking…" in the reason box while a step is assessed; the error is the Finish reason (COPY-123 / COPY-182); success is COPY-179 in the strip | the chip truncates with its full text as a tooltip; buttons never truncate |
| Section canvas plates (M1.2c §11.1; mockup .plate, .why, .lb) | one plate line along the canvas top, 6 px in: the view plate "Section · <station> · <d> mm from root · display" ({colors.viewport-soft}, {colors.viewport-ink}, {spacing.mode-plate-pad}, 600, the station underline) at the left, and at the right the reason box over the Tracing probe plate. The reason box is {colors.surface} with a 1 px {colors.danger} border and a 3 px left rail, {spacing.mode-reason-pad}, at most {spacing.mode-reason-w}, text in {colors.danger}. The comb plate "Comb · auto scale · <n> teeth clipped (×)" sits at the bottom left while Curvature is on. The chord axis is a {colors.viewport-grid} line every 10 % (5 % past 60 % zoom) labelled "<n> %" in {colors.viewport-mute} | the probe follows the pointer (focused point when outside; Δx/Δy during a drag) | the reason box shows a state reason only while its state holds; a gesture refusal stays until the draft changes | the crossing is a 4 px dashed {colors.danger-viewport} line along both curves; a refused refit is a dashed {colors.danger-viewport} mark labelled with the measured move | the probe trims with an ellipsis; the reason wraps within {spacing.mode-reason-w} |
| Station strip (M1.2c §11.1; mockup .strip, .thumb) | a row {spacing.station-strip} high in {colors.surface}, inset {spacing.station-strip-inset}: one thumbnail per station, {spacing.station-thumb-w} wide, the station's section outline drawn on {colors.viewport} (thickness ×2), then "<name> · <d> mm" and "c <chord> mm · t/c <t/c> %" in tabular figures; the current one has a {colors.station} border and 2 px underline (`aria-current`) | hover a {colors.primary} border; roving focus; arrows move along the strip | a switch with edits is refused with "Finish or cancel <station> before editing <other>." in the reason box | — | scrolls horizontally |

All controls use {rounded.sm}; panels are square joins; floating dialogs use
{rounded.md}. Primary actions are at least {spacing.target}; dense scientific
controls (nudge steps, table row actions, chart toggles) are at least
{spacing.target-dense} with {spacing.dense-gap} separation (WCAG 2.2 SC 2.5.8 with
the spacing exception); compact density reduces padding around controls, not their
target size. The property grid is the one exception: its field, header and Kind targets are {spacing.prop-row-input}
(24 px, SC 2.5.8 met by size) — density pass 2026-10-01, ruled DR-DEN-1 (accepted). Keyboard focus uses an outside ring
with a gap so both adjacent surface and the control remain identifiable.

## 5. Layout and modes

Use {spacing.scale} for spacing. Default pane widths are {spacing.sidebar} and
{spacing.inspector}; the center absorbs available space. Light and dark retarget
semantic chrome; the viewport remains graphite. High contrast replaces backgrounds
with {colors.contrast-bg}, text/boundaries with {colors.contrast-ink}, selection with
{colors.contrast-primary}; model contours and section labels remain redundant cues.

**As-built Desktop Dock shell (reconciled Wave 12, Rulings 124/125/271/272/276/277).** The shipped Avalonia Desktop window is a fixed, non-scrolling frame composed of:
1. **Menu bar** ({spacing.menubar}): system-owned on macOS (`Application` menu with `About CFD Workbench`, plus `File · Edit · View · Section · Window`); in-window `NativeMenuBar` on Windows with `_File · _Edit · _View · _Section · _Window` mnemonics, `Ctrl` command bindings, `Ctrl+Y` alongside `Ctrl+Shift+Z` for Redo, and `F11` (never `Ctrl+F`) for Zoom/Fullscreen. `File` distinguishes **Close foil** (`⌘W`/`Ctrl+W`, returns to Start, prompting if dirty) from **Close window** (`⇧⌘W`/`Ctrl+Shift+W`).
2. **7-Area Left Activity Rail (`ActivityRail`, Ruling 277)**: single canonical area switcher spanning the dock and bottom Analysis panel (`RowSpan=2`, first stop in the `F6` focus ring) with live derived readiness badges for **Setup · CAD · Analysis · Experiment · Run · Results · Export** (`"Open foil"` / `".dat · STL · 3MF"` / `"+ STEP/3DM"`) plus **Solver** and **Settings** footer buttons. Global `DN-5` text scaling (`View ▸ Text size`, 100–200%) is hoisted to `ShellHost.Resources`, and global teal/HC styles cover `ToggleButton`, `Slider`, `ProgressBar`, and `Expander`.
3. **Dock workspace (`DockControl`)**:
   - **Left tool dock** ({spacing.dock-left}, 260 DIP default on CAD/Analysis; toggled via `⌘B`/`Ctrl+B` or the `◧` sidebar toggle; tab context menu `Size ▸ Narrow / Default / Wide` updates local `ProportionalStackPanel` proportions): **Properties** (Structure B inspector), **Browser** (stations and 5-curve point tree), and **Layers** (Analysis overlays). Automatically collapses when entering **Setup**, **Experiment**, **Run**, **Results**, or **Solver setup**, and restores prior CAD visibility on return to **CAD** or **Analysis** (Ruling 277).
   - **Center document dock** (`MainDocumentDock`): shows **Plan** alone while on Start (no foil loaded), and shows **Plan** (title `<fileName>[ •]` when open), **Section** (verbatim `COPY-404` title, disambiguated via `"Section analysis"` tooltip and accessible name — hosts the full-size Analysis Section view per Ruling 124), **Foil source** (read-only accepted FoilDSL), and non-blocking **Set up a solver** when opened. Inside `ModelArea`, the bottom-centered floating **viewport navbar** is shown **only** when CAD/Analysis viewports (`ViewArrangementGrid`) are visible: view arrangement (`Plan + 3D`, `Four views`, `One view`), display (`Shaded`/`Wireframe`), `Fit`, `Fit Selection`, and the **CAD Assistant** trigger (`assistant.cad`), with zero duplicate area toggles and zero dead bottom margin on Setup, Experiment, Run, and Results (Ruling 277). Area 4 **Experiment** disambiguates local sub-tabs (`1. Sweep setup · 2. Local queue · 3. Polars`) from Area 5 **CFD Run** and Area 6 **Field Results**. In CAD, **Edit section** enters in-place **Section mode**; in Analysis, the **Conditions band** docks at the top of the active document (`Plan` or `Section`).
   - **Right tool dock** ({spacing.dock-right}, hidden in Planform, shown in Precision workspace or via `⌥⌘B`/`Alt+Ctrl+B`): **Points** (tabular coordinate editor); auto-collapses alongside Left tool dock outside CAD/Analysis and restores on return.
   - **Workspaces, Navigation & Palette**: `⌘1`/`Ctrl+1` Planform, `⌘2`/`Ctrl+2` Precision, `⌘3`/`Ctrl+3` Review, `⌥⌘R`/`Alt+Ctrl+R` Reset layout; `View` menu & `⌘K`/`Ctrl+K` Command Palette route `view.setup`, `view.cad`, `view.analysis`, `view.sweeps` (`"Experiment"`), `view.run`, `view.results`, `assistant.cad`, `solver.setup`, and `view.settings`.
4. **Bottom Analysis panel** ({spacing.bottom}, Analysis mode only; folded with `⌘J`/`Ctrl+J`): non-overlapping single-band header hosting tabs **Spanwise loading · Section · Loads · Provenance · Compare** beside **Ask about this calculation** (collapsed-by-default prompt + inline answer card) and **Set up a solver** (`Section` shows a one-line summary with **Open in main area**).
5. **Status strip** ({spacing.shell-statusbar}): full-width single-line status bar beneath the rail, dock, and bottom panel (see §4 Status strip), with responsive narrow-width drop priority (`SetupItem` and idle `SweepItem` drop before `SolverItem`; running `SweepItem` with Cancel is protected) and a persistent OneDrive read-only notice row directly above it when applicable.
6. **Modal dialogs** (`Export`, `Assistant settings (BYOK)`, `Assistant consent & proposal preview`, `Catalog`, `Save section`, `Find alpha`, `Unsaved changes`, `Folder refusal`, `Save is blocked`, `About`): `WindowStartupLocation.CenterOwner`, bounded `MaxHeight` (capped to viewport), scrollable body (`ScrollViewer`), sticky footer row (with `ExportDialog`'s `COPY-913` notice in footer-left Column 0 beside per-OS ordered `FooterButtons` Column 1), and inherited `ActualThemeVariant`.

*Earlier mockup reference (v3–v5, 2026-09-21, retained for token cross-reference):* the exploratory browser mockups modeled an activity rail {spacing.rail}, a 44 px toolbar {spacing.toolbar} with `More ▾`, a parameter row {spacing.paramrow}, a vertical tool palette {spacing.palette}, a Checks drawer, a collapsible bottom tab strip {spacing.bottom-tabs}, viewport title bars {spacing.viewport-title}, and fixed numeric input widths ({spacing.w-num-sm} / {spacing.w-num-md} / {spacing.w-num-lg}). In the shipped native Avalonia client, the 7-Area `ActivityRail` (Ruling 277) pairs with the Dock shell, viewport-only `ModelArea.Navbar`, `ConditionsBand`, `Section` mode bar, `AssistantPromptBar`, and Structure B `Properties` dock; the exploratory v1–v2 scrolling page layout remains retired (`UI-H2`).

Native window chrome, per-monitor DPI change mid-drag (Windows PerMonitorV2), Retina ↔ non-Retina moves, and 125 %/150 % fractional scaling of 1-px borders remain unproved until verified on target hardware. Comfortable density adds grouping space.

macOS uses Command shortcuts and system menus; Windows uses Control shortcuts and
Windows menus. The HTML shortcut hint detects platform for the review only. Native
window chrome, assistive technology, DPI, signing, and distribution remain unproved.

## 6. Motion inventory

| Moment | Purpose | Timing | Reduced motion |
|---|---|---|---|
| Hover/focus color | Confirm interaction | {motion.fast}, {motion.easing} | Instant |
| Property group chevron | Show a group opening or closing | {motion.fast}, {motion.easing} (mockup); none natively (HardCut, PG-16) | Instant |
| Status appearance | Explain completed local change | Instant, reserved status area | Instant |
| Warning toast | Draw attention to a commit's warning without moving focus | Fade in {motion.fast}; hold {motion.toast-hold} (paused on hover or focus); fade out {motion.fast} | Appears and disappears instantly; the hold is unchanged |
| Camera manipulation | Maintain spatial orientation | Direct response, no inertia | Direct response |
| Task/state switch | Change work context | Hard cut | Hard cut |
| Loading skeleton | Reserve shape during wait | Static, no shimmer | Static |
| Operating-point replay *(reserved with S6)* | Inspect a sweep at held speed or held angle | Explicit Play; 900 ms per discrete sample; hard cut | Same explicit controls; no tween or automatic startup |
| Preview regeneration | Show the candidate curve replacing the accepted one | Hard cut, status text "Preview open" | Hard cut |

No decorative motion, automatic rotating model or animated layout dimensions is
included. Sweep replay changes operating points, never physical transient time.
Camera, rake, slice and scalar range remain fixed during playback; missing samples
pause and clear absent quantities. The mockup has no transient physics data.

## 7. Copy record

The following are the oracle strings for review; quote them exactly in checks.

| ID | Copy added by this section |
|---|---|
| COPY-01 | Five curves. One parametric shape. |
| COPY-02 | Stations anchor section identity. Curves control how the shape changes between them. |
| COPY-03 | Illustrative data · uncertainty not quantified |
| COPY-04 | Geometry changed. Results belong to revision 12. |
| COPY-05 | This edit detaches the starter recipe. The explicit model stays parametric. |
| COPY-06 | Chord must be greater than 0 mm. Your last valid shape is still visible. |
| COPY-07 | Backend unavailable. Save the setup or select another configured backend. |
| COPY-08 | Start with a foil, then make it yours. |
| COPY-09 | Create foil |
| COPY-10 | Open project |
| COPY-11 | Open example |
| COPY-12 | Restore last valid value |
| COPY-13 | Rebuilding preview… |
| COPY-14 | No solver ran. This is an interaction prototype. |
| COPY-15 | Missing pressure values are masked, not filled. |
| COPY-16 | Data retained. Review the failed step before retrying. |
| COPY-17 | No estimate is available for discretization or model-form uncertainty. |
| COPY-18 | Read-only review. Select any item to inspect its definition. |
| COPY-19 | Through points |
| COPY-20 | Smooth · weighted controls |
| COPY-21 | Edit section |
| COPY-22 | Operating-point replay · not physical transient time. Camera, slice, rake and scalar range stay fixed. Missing samples pause playback. |
| COPY-23 | Preview sweep results |
| COPY-24 | Sample unavailable |
| COPY-25 | Modeled turbulent kinetic energy k · m²/s² |
| COPY-26 | Signed wall-shear coefficient C𝒻 · dimensionless |
| COPY-27 | Field unavailable |
| COPY-28 | Example · race light — Illustrative, not computed for this design |
| COPY-29 | Example fixture missing or corrupt: <file> — nothing was overwritten · New · Open — superseded by COPY-143 in the M1 start card (1.6) |
| COPY-30 | This file was saved by a newer version (<n>) — not opened; your active document is unchanged · <path> |
| COPY-31 | Save failed: <cause> — the previous file is intact and your changes are kept. Retry or Save As. — approved — Ruling 134 (the status-strip sentence for a foil save that failed; the text differs from the unapproved draft "· Retry · Save as", so this row replaces it; <cause> is the error code until a per-cause wording is ruled; a save with an unconfirmed outcome keeps its own retained-image sentence) |
| COPY-31W | Saving isn't available on this system yet — your changes are kept in this session. — approved — Ruling 134 (the strip sentence, warning kind, when the store returns or throws DOC-UNSUPPORTED-PERSISTENCE, i.e. Windows before the Windows store ships) |
| COPY-32 | A recovery revision from <time> exists beside the saved one · Compare · Keep saved · Use recovery |
| COPY-33 | Influence control (weight w) |
| COPY-34 | Evaluated station value |
| COPY-35 | Locked by <source> |
| COPY-36 | Preview open — deviation <d> · <n> locks |
| COPY-37 | Weight must be a positive finite number |
| COPY-38 | Cannot satisfy <n> locks with <k> degrees of freedom · Release: <list> |
| COPY-39 | Flagged — <reason> · Acknowledge to continue |
| COPY-40 | Pending admission — <reason> |
| COPY-41 | Conversion residual <d> (acceptance <a>) |
| COPY-42 | Structural: Not assessed |
| COPY-43 | geometry only (Structural: Not assessed) |
| COPY-44 | practitioner range; no measured water N-factor; Day 2019 used 4 |
| COPY-45 | Unavailable — depth not set |
| COPY-46 | Deep-water result; free surface not modelled (h/c = x, Fr_h = y; effects measured below h/c 5) |
| COPY-47 | Static geometry; steady analysis cannot predict ventilation onset; onset is dynamic and hysteretic |
| COPY-48 | Cavitation screening (sheet, by −Cp_min): inception is possible above V_crit; not a prediction of inception, extent, tip-vortex or cloud cavitation; Cp_min resolution: N stations |
| COPY-49 | Out-of-envelope observation — <bound, source, date> |
| COPY-50 | Tiers disagree: δ = <v> — Discrepancy record stored · value preferred by reported uncertainty: <tier> |
| COPY-51 | Model uncertainty not quantified |
| COPY-52 | Unavailable — outside the ITTC table (0–50 °C) |
| COPY-53 | No API key configured — every design and analysis tool works without it · Configure key |
| COPY-54 | Unevaluated on this model — proposals disabled until the eval suite passes |
| COPY-55 | <field>: <value> outside <bound> — not applied |
| COPY-56 | No assistant action here |
| COPY-57 | Response withheld: it contains a number not in the shared context |
| COPY-58 | Assistant cap reached (<per-request/daily>) — raise it in Settings or wait |
| COPY-59 | STEP export unavailable until the open-and-measure fixture exists |
| COPY-60 | Loads are hydrodynamic estimates. Not a structural assessment. Strength, stiffness and fatigue are not evaluated. |
| COPY-61 | This geometry has not been checked for strength, manufacturability or ride safety. No standard for hydrofoil-wing strength applies (RCD 2013/53/EU excludes hydrofoils and surfboards; ISO 25649 excludes rigid surf-sport devices). Test before use. |
| COPY-62 | Trailing edge <t> mm below the floor <f> mm (practitioner value, unverified) |
| COPY-63 | Computed estimate · Model uncertainty not quantified |
| COPY-64 | Historical — <what changed> |
| COPY-65 | single-point comparison — not a recommendation |
| COPY-66 | XFOIL-class surrogate; accuracy relative to XFOIL, not experiment |
| COPY-67 | Pending admission — terms requested from <source> · GEN sections remain |
| COPY-68 | Illustrative — not computed for this design |
| COPY-69 | Undefined — <cause> |
| COPY-70 | Unavailable — <reason> |
| COPY-71 | AR (projected, b²/S) |
| COPY-72 | Section-based inference |
| COPY-73 | Targets conflict: <a> and <b> — seeded the nearest feasible design; targets stay as preferences |
| COPY-74 | Single-point optimization fills the design to one condition and degrades the others (Drela 1998; Garg 2017) — add at least a second operating point or accept the multipoint default |
| COPY-75 | Backend not ready — <substrate> <version>: <what is missing> · Check · Prepare my environment |
| COPY-76 | Step <n> of <m>: <action> — runs `<command>` · consequence: <text> · terms: <link, verbatim> |
| COPY-77 | Unsupported on <backend>: <capability missing> — case stays Pending |
| COPY-78 | Step refused: outside the allow-list — <reason> |
| COPY-79 | Describe a starting design |
| COPY-80 | Mesh gate failed: <measure> <value> vs threshold <t> — stopped before solving |
| COPY-81 | Solving · iteration <i> · residuals <r> · elapsed <t> · remaining Not recorded |
| COPY-82 | Cancelled — process tree terminated at the substrate; partial outputs retained |
| COPY-83 | Failed — no outputs (exit 0 but the final time directory is missing) |
| COPY-84 | Unavailable — <field missing in run · not computed · failed> |
| COPY-85 | No supported criterion in this sample — τ_w absent; vortex-core candidates are not separation |
| COPY-86 | Parametric sweep — sequence over admitted samples · held <speed or angle> |
| COPY-87 | Moving dashes are an affordance, not fluid motion |
| COPY-88 | <status> · tier <t> · <n> evaluations · Accept opens an edit draft |
| COPY-89 | Fusion-ready STEP (closed shell) — Fusion has no public native format |
| COPY-90 | Converged: residuals <r> · outputs complete · grid uncertainty <U or not quantified (single mesh)> |
| COPY-91 | Describe a change to the shape |
| COPY-92 | Ask about this calculation |
| COPY-93 | Describe the experiment |
| COPY-94 | Prepare my environment |
| COPY-95 | Explain this failure |
| COPY-96 | Ask about this result |
| COPY-97 | gated (SPIKE-03/04) |
| COPY-98 | <curve> control vertex <i> of <n> (tangent lever · end, on the curve · interior) |
| COPY-99 | Locked by station value (tip) — release the lock in Properties to move this vertex |
| COPY-100 | Apply or cancel the open <curve> draft first (one draft at a time) |
| COPY-101 | Fair · deviation <d> mm above the <t> mm tolerance — Apply disabled |
| COPY-102 | Conversion residual <r> µm (acceptance 10 µm at local chord · measured at the catalog points) |
| COPY-103 | “<file>” didn't open. It was saved by a newer version of CFD Workbench. The file hasn't been changed. |
| COPY-104 | Opening <file>… |
| COPY-105 | Opening cancelled. Nothing changed. |
| COPY-106 | Enter a length greater than 0 mm. <Dimension> is unchanged. |
| COPY-107 | That would make the leading and trailing edges cross. Enter a different value. |
| COPY-108 | Tip closes — edit the tip station |
| COPY-109 | Pending admission — terms requested from UIUC · GEN sections remain |
| COPY-110 | Cite only (LINK) — its coordinates may not be copied, so it cannot be edited here |
| COPY-111 | Catalog original · <source> |
| COPY-112 | Modified from <source> |
| COPY-113 | Name the section to save it. |
| COPY-114 | “<name>” is already in My sections. Choose another name. |
| COPY-115 | No sections match “<query>”. Try NACA, Eppler or a name. |
| COPY-116 | <Pane> moved so it doesn't cover <target> |
| COPY-117 | A control point pulls the curve toward it. The curve does not pass through it. |
| COPY-118 | Enter a number. <Field> is unchanged. |
| COPY-119 | This section has unsaved changes. Cancel discards them; Finish keeps them. |
| COPY-120 | <Pane> docked so it doesn't cover <target> |
| COPY-121 | <n> sections match |
| COPY-122 | Set these in the workspace. |
| COPY-123 | ⚠ Upper and lower surfaces cross. Move the point back to finish. |
| COPY-124 | Surfaces no longer cross. Finish is available. |
| COPY-125 | “<file>” didn't open. It isn't where it was — it may have been moved, renamed or deleted. The file hasn't been changed. · Locate… · Open another file… · Remove from Recent |
| COPY-126 | “<file>” didn't open. CFD Workbench isn't allowed to read it. The file hasn't been changed. In File Explorer, right-click the file, choose Properties, then Security to check its permissions, or open another file. · Open another file… |
| COPY-127 | “<file>” didn't open. It couldn't be read from the disk. The file hasn't been changed. · Try again · Open another file… |
| COPY-128 | “<file>” didn't open. It isn't a foil or project file that CFD Workbench can read, or it is damaged. The file hasn't been changed. · Open another file… |
| COPY-129 | “<file>” didn't open. It is larger than CFD Workbench can open (<limit>). The file hasn't been changed. · Open another file… |
| COPY-130 | “<file>” didn't open. It contains parts this version doesn't understand. The file hasn't been changed. A newer version of CFD Workbench may open it. · Open another file… |
| COPY-131 | “<file>” was saved by an earlier version. CFD Workbench can open a converted copy; the original stays as it is. · Open a copy · Cancel |
| COPY-132 | No saved sections yet. To keep one here, choose Save to My sections… from the Section menu in the section editor. |
| COPY-133 | The catalog didn't load: <cause>. Your section hasn't changed. Choose Cancel to go back. |
| COPY-134 | a catalog file is missing from this installation |
| COPY-135 | a catalog file failed its check |
| COPY-136 | No foil open |
| COPY-137 | Open or start a foil. Whatever you select in it shows its properties here. |
| COPY-138 | <Pane> couldn't be shown. Your foil hasn't changed. · Try again |
| COPY-139 | <Pane> couldn't be shown. · Try again |
| COPY-140 | “<file>” has no control-point IDs. CFD Workbench can add them. The file hasn't been changed. · Accept candidate IDs |
| COPY-141 | “<file>” couldn't be checked, so it wasn't opened for editing. The file hasn't been changed. |
| COPY-142 | The candidate IDs couldn't be accepted. The file hasn't been changed. |
| COPY-143 | “<file>” didn't open. The built-in example is missing or damaged. Nothing was overwritten. · New foil · Open another file… |
| COPY-144 | Dismiss |
| COPY-145 | The new span couldn't be checked. Span is unchanged. Try again or enter a different value. |
| COPY-146 | The recent-files list wasn't cleared: <reason>. The list is unchanged. · Try again |
| COPY-147 | it was saved by a newer version of CFD Workbench |
| COPY-148 | it couldn't be saved |
| COPY-149 | An anchor point is on the curve. Its handles set the curve's direction on each side. |
| COPY-150 | Handles stay in line. Their lengths can differ. |
| COPY-151 | Handles stay in line and equal in length. |
| COPY-152 | Each handle moves on its own. The curve can turn a corner here. |
| COPY-153 | Anchor point — adds handles (rail gains up to 3 points) |
| COPY-154 | <Curve> point <i> is now an anchor point with 2 handles. The rail gained <k> points (<m> → <n>). Largest change <d> mm. |
| COPY-155 | Unavailable — <reason>. Undo, or edit again, to recompute. |
| COPY-156 | Square to the centre line (root mirror). Only its length can change. |
| COPY-157 | <typed> = <value> <unit>. |
| COPY-158 | Enter an angle between −90° and 90°, from the span axis, + aft. <Field> is unchanged. |
| COPY-159 | This is the root chord. Typing here moves only this point; Root chord under Wing rescales the planform. |
| COPY-160 | <What> unavailable — <reason>. |
| COPY-161 | <typed> = <value> <unit> (set once; doesn’t follow <reference>) |
| COPY-162 | Keeps this handle; the other one moves. |
| COPY-163 | Up and Down arrows step 0.1 <unit>; with Command (Ctrl on Windows) 0.01; with Shift 1. Release to apply; Esc cancels. |
| COPY-164 | Angles are measured from the span axis, + aft. |
| COPY-165 | <Curve> point <i> is now a control point. Its handles are removed; the rail has <n> points (was <m>). Largest change <d> mm. |
| COPY-166 | Press Return to change the type, or Esc to keep it. |
| COPY-167 | Press Return or Space to make it <kind>, or Esc to keep <kind>. |
| COPY-168 | <typed> typed; set to <value>, the <largest or smallest> that can be checked. |
| COPY-169 | <value> % — for 12 %, type 12 or 0.12 × 100. |
| COPY-170 | Stops here: the angle stays between −90° and 90° from the span axis. |
| COPY-171 | Changing one handle's twist moves the other onto the line. |
| COPY-172 | Edit section… |
| COPY-173 | Editing <station> section |
| COPY-174 | Upper point <n> is now an anchor (now point <m> of <N>). Upper surface <a> → <b> points; lower unchanged. Largest change <d> % chord. Curvature now breaks at <x> % chord. (and the mirror for lower; superseded for paired types by COPY-185) |
| COPY-175 | Upper point <n> is now a control point. Upper surface <a> → <b> points. Largest change <d> % chord. |
| COPY-176 | Moved upper point <n> by <d> % chord. Own t/c <t> %; <station> stays <s> % t/c. |
| COPY-177 | The nose is always an anchor. It stays at the leading edge with a vertical tangent. |
| COPY-178 | The trailing-edge point is always an anchor. It moves up and down only. / closed: … It stays on the chord line: the trailing edge is closed. |
| COPY-179 | Finished <station> section: <n> changes in one undo step. |
| COPY-180 | Cancelled. <station> section is as it was. |
| COPY-181 | Nothing to undo in this section. |
| COPY-182 | This section couldn't be checked, so Finish is off. <reason> Undo the last change or try another. |
| COPY-183 | Angles are in the section's own chord coordinates. A flat crest stays flat at a station only if the section is symmetric or uses its own thickness. |
| COPY-184 | A vertical tangent inside a surface makes a step. The nose already has one. |
| COPY-185 | Point <n> is now an anchor on both surfaces (point <m> of <N>; <a> → <b> points each). Largest change <d> % chord, <surface>; <other> shape unchanged. Curvature now breaks at <x> % chord. |
| COPY-186 | Moved point <n> on both surfaces: x <x0> → <x1> % chord. Own t/c <t> %; <station> stays <s> % t/c. |
| COPY-187 | Point <n> stays an anchor. As a control point the <other> surface would move <d> mm, over the <limit> mm limit at <c> mm chord. Nothing changed. (<d> to 0.0001 mm, so a move just over the limit never reads as equal to it) |
| COPY-188 | Type and Kind apply to both surfaces. x is shared. |
| COPY-189 | Paired with <other> point <n>. Type, kind and x are shared. |
| COPY-206 | No analysis yet. Set the conditions, then Evaluate. — approved — Ruling 82 |
| COPY-207 | Evaluating — VLM + strip · <n> panels… — approved — Ruling 82 |
| COPY-208 | Analysis failed — <reason> (<code>). The previous result is kept as Historical. — approved — Ruling 82 |
| COPY-209 | Analysis complete — VLM + strip · <t> s — approved — Ruling 82 |
| COPY-210 | Unavailable — no polar method installed — approved — Ruling 82 |
| COPY-211 | Unavailable — run payload failed its check — approved — Ruling 82 |
| COPY-212 | Unavailable — no section Cp method (DR-ANA-2) — approved — Ruling 82 |
| COPY-213 | VLM + strip · local calculation — approved — Ruling 82 |
| COPY-214 | Estimator · local calculation — approved — Ruling 82 |
| COPY-215 | Polar · local calculation — approved — Ruling 82 |
| COPY-216 | outside the verified lattice family — approved — Ruling 82 |
| COPY-217 | Verified fixture family: rectangular and elliptic planforms; ±20° dihedral at 32 × 4 cosine span, uniform chord (F-8); 45° sweep, AR 5, at 4 × 1 uniform (F-16); 4% camber at 32/64/128 × 4 cosine/cosine (F-18); 1° washin at 32/64/128 × 4 cosine/cosine (F-19); F-6 order at 32/64/128 × 4 cosine span, uniform chord; F-21 at 16 × 4 cosine/cosine per half — approved — Ruling 82 |
| COPY-218 | provisional — tip law cannot judge this strip (ANA-TIP-PROVISIONAL) — retired — Ruling 92 |
| COPY-219 | at the bound (+-U) — retired — Ruling 92 |
| COPY-220 | Not judged — tip strip — approved — Ruling 92 |
| COPY-221 | inside the method envelope — approved — Ruling 82 |
| COPY-222 | outside the method envelope — approved — Ruling 82 |
| COPY-223 | attached flow; no stall; no ventilation; deep water — approved — Ruling 82 |
| COPY-224 | attached flow; no stall; no ventilation; free surface not modelled — approved — Ruling 82 |
| COPY-225 | Not modelled: ventilation, junctions, unsteady, tip-vortex cavitation, surface state; separation only as “Section-based inference”. — approved — Ruling 82 |
| COPY-226 | Not modelled: free surface, ventilation, junctions, unsteady, tip-vortex cavitation, surface state; separation only as “Section-based inference”. — approved — Ruling 82 |
| COPY-227 | Not assessed: take-off, pumping, breach and slam, ventilation shock, impact, fatigue. — approved — Ruling 82 |
| COPY-228 | Unavailable — station depth not recorded — approved — Ruling 82 |
| COPY-229 | Unavailable — root thickness not recorded — approved — Ruling 82 |
| COPY-230 | Undefined — CD ≤ 0 — approved — Ruling 82 |
| COPY-231 | Near-field diagnostics flagged outside the verified lattice family — approved — Ruling 82 |
| COPY-232 | e below 0.85; result remains available — approved — Ruling 82 |
| COPY-233 | 1 < e ≤ 1.02 at 64 × 4 — small lattice bias (~+0.01); result remains available — approved — Ruling 82 |
| COPY-234 | Unavailable — needs −Cp_min — approved — Ruling 82 |
| COPY-235 | Unavailable — strip width not recorded; vector omitted — approved — Ruling 82 |
| COPY-236 | Body axes: +x aft, +y starboard, +z up; lift and drag in wind axes — approved — Ruling 82 |
| COPY-237 | Root bending moment about the root plane; positive sense about +x — approved — Ruling 82 |
| COPY-238 | Spanwise loading Cl·c/c̄ vs η; dashed elliptic reference at the same CL — approved — Ruling 82 |
| COPY-239 | Strip of wing run (α_eff) · η <η> — approved — Ruling 82 |
| COPY-240 | e above 1 — check the lattice — approved — Ruling 82 |
| COPY-241 | Unavailable — tip chord under the minimum (<min>). The tip is not certified for analysis. — approved — Ruling 94 |
| COPY-242 | Tip chord can't go below <min> (the larger of 5 mm and 2 % of the root chord). — approved — Ruling 94 |
| COPY-243 | Tip chord can't go below <min> (the larger of 5 mm and 2 % of the root chord). Enter <min> or more. — approved — Ruling 96 (typed entry; Ruling 94's text plus the way out; COPY-A) |
| COPY-244 | Tip chord is at its minimum, <min>. — approved — Ruling 96 (drag and nudge hold, tip; COPY-B) |
| COPY-245 | Root chord is at its maximum, <max>, for a <tip> tip. Widen the tip first. — approved — Ruling 96 (drag and nudge hold, root; COPY-C) |
| COPY-246 | Root chord can't go above <max> while the tip chord is <tip> (the tip must stay at least 2 % of the root). Widen the tip first. — approved — Ruling 96 (typed Root chord refused; COPY-D) |
| COPY-247 | This tip is already under the minimum. It can't go lower. — approved — Ruling 96 (legacy file; COPY-E) |
| COPY-248 | <value> mm · minimum — approved — Ruling 96 (held tip chord in the Wing block; COPY-F) |
| COPY-249 | Use <value> — approved — Ruling 96 (action on a refused typed chord, never applied by itself; the Ruling's "Use <min>") |
| COPY-250 | Unavailable — <reason> — approved — Ruling 101 (the COPY-70 form wherever a value cell read a bare "Unavailable": AnalysisProjection.cs VerdictUnavailable and Val, the Wing loading cell, the failed-run Result row; the reason is the code's own) |
| COPY-251 | ; <n> strips: Unavailable — <reason> — approved — Ruling 101 (run-sentence suffix for strips with no verdict (AnalysisProjection.cs RunVerdict)) |
| COPY-252 | ; <n> Not judged — tip strip — approved — Ruling 101 (run-sentence suffix for the provisional tip strips (COPY-220 text)) |
| COPY-253 | Unavailable — this run's geometry revision is not held by this session; verdicts, stations and normals omitted — approved — Ruling 101 (unheld-revision note (Labels.FeedRevisionNotHeld)) |
| COPY-254 | Inside the method envelope at this strip (<parts>) — approved — Ruling 101 (per-strip verdict; <parts> reads as in the next row; extends COPY-221) |
| COPY-255 | Outside the method envelope at this strip — exceeded: <names> (<parts>) — approved — Ruling 101 (per-strip verdict; extends COPY-222) |
| COPY-256 | <name> <value><unit> ≤ <bound><unit> — approved — Ruling 101 (one part of a verdict; reads > when that quantity is the one exceeded; names are |α_eff − α_L0|, Cl_local, sweep) |
| COPY-257 | Inside the method envelope (\|α_eff − α_L0\| ≤ <a>°, Cl_local ≤ <c>, quarter-chord sweep ≤ <s>°) at all <n> strips — approved — Ruling 101 (run sentence, all strips inside) |
| COPY-258 | Outside the method envelope (\|α_eff − α_L0\| ≤ <a>°, Cl_local ≤ <c>, quarter-chord sweep ≤ <s>°) — <k> of <n> strips; exceeded: <names> — approved — Ruling 101 (run sentence, some strips outside) |
| COPY-259 | Unavailable — no attachment point named (DR-ANA-5) — approved — Ruling 101 (Moment about attachment point (Loads.AttachmentReason)) |
| COPY-260 | Analysis: no result — approved — Ruling 101 (status-strip item (AnalysisProjection.cs StatusText)) |
| COPY-261 | Analysis: Unavailable — approved — Ruling 101 (status-strip item (AnalysisProjection.cs StatusText)) |
| COPY-262 | Analysis: Failed — approved — Ruling 101 (status-strip item (AnalysisProjection.cs StatusText)) |
| COPY-263 | Analysis: Current — approved — Ruling 101 (status-strip item (AnalysisProjection.cs StatusText)) |
| COPY-264 | Analysis: Historical — approved — Ruling 101 (status-strip item (AnalysisProjection.cs StatusText)) |
| COPY-265 | Unavailable — surface piercing — approved — Ruling 101 (Tip depth cell when the tip is at or above the surface (COPY-45 covers "depth not set" only)) |
| COPY-266 | Undefined — speed ≤ 0 — approved — Ruling 101 (derived condition cells (Conditions group and the band) when the speed is not above zero) |
| COPY-267 | tip depth <value> m — approved — Ruling 101 (3D and side-view depth annotation) |
| COPY-268 | free surface and tip depth, values in the conditions table — approved — Ruling 101 (alt-text clause after "; " when the depth layer is visible (View3d.LoadLayer.cs)) |
| COPY-269 | dashed outline: <n> strip outside the method envelope — approved — Ruling 101 (plan-view legend, <n> = 1 (singular)) |
| COPY-270 | dashed outline: <n> strips outside the method envelope — approved — Ruling 101 (plan-view legend, <n> other than 1) |
| COPY-271 | Historical — previous result — approved — Ruling 101 (banner while a failed run shows the previous result (an instance of COPY-64)) |
| COPY-272 | Preview hidden — Apply or Cancel in CAD — approved — Ruling 101 (model-area notice while a CAD preview is pending) |
| COPY-273 | Outside strips have dashed outlines and a text count. — approved — Ruling 101 (note on the Γ-per-strip layer) |
| COPY-274 | The stored run no longer matches its content hash. It is kept in the file and not shown. Evaluate to compute a new run. — approved — Ruling 101 (tampered-run note under COPY-211, mockup screen 8) |
| COPY-275 | η (root → tip) — approved — Ruling 101 (Spanwise loading chart, x-axis title) |
| COPY-276 | Cl·c/c̄ (–) — approved — Ruling 101 (Spanwise loading chart, y-axis title) |
| COPY-277 | dashed: elliptic, same CL — approved — Ruling 101 (Spanwise loading chart, legend) |
| COPY-278 | VLM + strip — approved — Ruling 101 (Spanwise loading chart, series label (its own row; also a fragment of COPY-213)) |
| COPY-279 | Historical · VLM + strip — approved — Ruling 101 (tier chip while the run is Historical or Failed) |
| COPY-280 | 10 kn · salt 15 °C · as the band — approved — Ruling 101 (Conditions group summary line (mockup values; the units follow the Units setting)) |
| COPY-281 | Moving <n> <curve> points. — approved — Ruling 107 (DR-GM-7, COPY-G1) (docs/design/group-move-node-m.md section 5, row COPY-G1) |
| COPY-282 | Moved <n> <curve> points. Tip chord <value> mm. — approved — Ruling 107 (DR-GM-7, COPY-G2) (docs/design/group-move-node-m.md section 5, row COPY-G2; the tip clause shows only when an end vertex moved)— superseded by COPY-385 — Ruling 116 |
| COPY-283 | <Point name> is locked. Deselect it to move the others. — approved — Ruling 107 (DR-GM-7, COPY-G3) (docs/design/group-move-node-m.md section 5, row COPY-G3) |
| COPY-284 | The <point> can't move along the span, so the selection moves aft only. — approved — Ruling 107 (DR-GM-7, COPY-G4) (docs/design/group-move-node-m.md section 5, row COPY-G4)— superseded by COPY-387 — Ruling 116 |
| COPY-285 | Handles move on their own, or with their anchor. Deselect the handle or select its anchor. — approved — Ruling 107 (DR-GM-7, COPY-G5) (docs/design/group-move-node-m.md section 5, row COPY-G5) |
| COPY-286 | The selection is held by point <n>. Points can't close up on a neighbour. — approved — Ruling 107 (DR-GM-7, COPY-G6) (docs/design/group-move-node-m.md section 5, row COPY-G6) |
| COPY-287 | Select points on one curve to move them together. — approved — Ruling 107 (DR-GM-7, COPY-G7) (docs/design/group-move-node-m.md section 5, row COPY-G7) |
| COPY-288 | Moving these points by <typed> would take the tip chord below <min>. The most they can move that way is <amount>. — approved — Ruling 107 (DR-GM-7, COPY-G8) (docs/design/group-move-node-m.md section 5, row COPY-G8)— superseded by COPY-389 — Ruling 116 |
| COPY-289 | Points can't share a position along the span. Move them by an amount instead. — approved — Ruling 107 (DR-GM-7, COPY-G9) (docs/design/group-move-node-m.md section 5, row COPY-G9) |
| COPY-290 | Moving these points by <typed> would pass point <n>. The most they can move that way is <amount>. — approved — Ruling 107 (DR-GM-7, COPY-G10) (docs/design/group-move-node-m.md section 5, row COPY-G10)— superseded by COPY-390 — Ruling 116 |
| COPY-291 | Set <row> of <n> points to <value>. — approved — Ruling 107 (DR-GM-7, COPY-G11) (docs/design/group-move-node-m.md section 5, row COPY-G11)— superseded by COPY-391 — Ruling 116 |
| COPY-292 | Moved <n> points by <signed value>. — approved — Ruling 107 (DR-GM-7, COPY-G12) (docs/design/group-move-node-m.md section 5, row COPY-G12)— superseded by COPY-392 — Ruling 116 |
| COPY-293 | inviscid + turbulent-friction bound; deep water; steady · inviscid; no boundary layer — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 3: Cp and estimator fixed label; depth unset: "free surface not modelled" replaces "deep water") |
| COPY-294 | Cp · vik pinned at 0 · −a to +b — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 5: Section view legend) |
| COPY-295 | cl (panel) — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 6: Section result row label) |
| COPY-296 | Cm c/4 — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 6: Section result row label) |
| COPY-297 | α_L0 (panel) — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 6: Section result row label) |
| COPY-298 | Fully turbulent friction bound (ITTC-1957) at this Re; a bound, not a polar value — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 7: estimator cd note; also the estimator-sourced profile drag, row 47) |
| COPY-299 | at x/c <x> on the <side> surface · 200 stations · three trailing-edge panels per side excluded — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 8: −Cp_min note) |
| COPY-300 | 15 % margin — practitioner assumption, not sourced — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 13: cavitation margin label) |
| COPY-301 | Clear — σ is above −Cp_min plus the margin — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 14: margin state) |
| COPY-302 | Inside the margin — σ is above −Cp_min but within the margin — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 15: margin state) |
| COPY-303 | Possible — σ is at or below −Cp_min; speed is above V_crit — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 16: margin state) |
| COPY-304 | Governing station: η <η> · depth <h> m · smallest σ / (−Cp_min) of <n> stations — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 17: governing station line) |
| COPY-305 | Unavailable — vapour pressure missing — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 19: cavitation; reason code ANA-CAV-PV-MISSING) |
| COPY-306 | Unavailable — local station is surface piercing — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 20: cavitation; reason code ANA-CAV-SURFACE-PIERCING) |
| COPY-307 | Unavailable — water is invalid — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 21: cavitation; reason code ANA-CAV-WATER-INVALID) |
| COPY-308 | Unavailable — local depth is invalid — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 21: cavitation; reason code ANA-CAV-DEPTH-INVALID) |
| COPY-309 | Undefined — −Cp_min ≤ 0 — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 22: cavitation; COPY-69 with this cause; reason code ANA-CAV-NO-SUCTION) |
| COPY-310 | Undefined — static pressure does not exceed vapour pressure — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 23: cavitation; reason code ANA-CAV-PRESSURE-NONPOSITIVE) |
| COPY-311 | Cp_min under-read, 200 vs 400 panels — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 24: per-run measured under-read) |
| COPY-312 | Provisional — Cp_min under-read at this station is above 10 % (200 vs 400 panels) — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 25: provisional row (DR-DXM-7)) |
| COPY-313 | surrogate, relative to XFOIL, checked at NACA 0012 pre-stall only — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 29: surrogate label beside COPY-66 (DR-DXM-3)); "checked range" by Ruling 409 D4 (D-5): agreement with XFOIL is not validation |
| COPY-314 | NeuralFoil-0.3.2/xxxlarge/94638c04 — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 30: Provenance Method value) |
| COPY-315 | analysis_confidence 0.97 · advisory, not an error bar — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 31: example value 0.97 is a fixture) |
| COPY-316 | Low confidence — analysis_confidence 0.31 is below 0.5. Computed and flagged, never refused; not an error bar. — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 33: advisory; example value 0.31 is a fixture; reason code ANA-POLAR-LOW-CONFIDENCE) |
| COPY-317 | CST fit residual: max 1.09 × 10⁻⁴ c · RMS 2.93 × 10⁻⁵ c (shape residual, not an aerodynamic error) — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 34: example values are fixtures) |
| COPY-318 | Inside the range checked against XFOIL (α −6° to 6°, Re 5 × 10⁴ to 10⁶, Ncrit 2, 4, 9, NACA 0012) — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 35: bracket flag); Re range from 2 × 10⁵ to 5 × 10⁴ by Ruling 334 (21 XFOIL polars, `docs/proof/fr091-section-range/README.md` R6); the words by Ruling 427: agreement with XFOIL is not validation, and the reader sees what it was checked against |
| COPY-319 | Outside the checked range — α 7.50° is beyond ±6°. Computed, not validated. — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 36: bracket flag; one row per axis (α, Re, Ncrit, section family), only the α sentence is drafted); "checked range" by Ruling 409 D4 (D-5): agreement with XFOIL is not validation |
| COPY-320 | Unavailable — α 31.00° is outside the surrogate’s training range (−27.9° to 28.6°) — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 37: non-computable; example values are fixtures; reason code ANA-POLAR-ALPHA-OUTSIDE) |
| COPY-321 | Unavailable — section fit residual 4.2 × 10⁻⁴ c exceeds the limit 3.6 × 10⁻⁴ c — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 37: non-computable; example values are fixtures; reason code ANA-POLAR-NONCOMPUTABLE) |
| COPY-322 | Re_local <Re> inside <Re_min> to <Re_max> — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 38: strip row) |
| COPY-323 | Re_local <Re> outside the polar’s Re range <Re_min> to <Re_max> — cd not extrapolated — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 39: strip row) |
| COPY-324 | Δ vs lattice Cl_local — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 41: strip row label) |
| COPY-325 | polar cl at α_eff against the lattice, a per-strip consistency check — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 41: note of the Δ vs lattice Cl_local row) |
| COPY-326 | Polar bracket: — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 42: strip row label (DR-DXM-2)) |
| COPY-327 | Overlay a section ▾ — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 44: transition overlay control) |
| COPY-328 | Profile drag from the polar at α_eff, both Ncrit; band, not a prediction — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 46: polar-sourced profile drag note) |
| COPY-329 | Unavailable — cd missing at <n> strips; the estimator bound is not substituted — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 48: profile drag with strips missing cd; reason code ANA-PROFILE-DRAG-MISSING-CD) |
| COPY-330 | Wing only: induced (VLM + strip) plus profile (polar). Not a total. — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 49: wing drag note (DR-DXM-5)) |
| COPY-331 | Unavailable — missing: junction, mast, wave, spray — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 50: craft Total drag when the profile part is present; reason code ANA-TOTAL-DRAG-MISSING-JUNCTION-MAST-WAVE-SPRAY) |
| COPY-332 | α <a>° meets CL <t> within 1 % — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 53: Find α, a found α) |
| COPY-333 | Find α found no α — <reason>. Nothing was extrapolated. — approved — Ruling 108 (DR-DXM-1) (dx-screen-states row 54: Find α with no root; the five <reason> sentences are not drafted) |
| COPY-334 | Unavailable — drag could not be computed. Evaluate again. — approved — Ruling 116 (reason code ANA-DRAG-UNAVAILABLE; shows at AnalysisProjection.cs:232 (drag row value, fallback)) |
| COPY-335 | Unavailable — wing drag is missing or zero, so CL/CD can't be formed. — approved — Ruling 116 (reason code ANA-WING-RATIO-UNAVAILABLE; shows at AnalysisProjection.cs:245 (Wing-only CL/CD value)) |
| COPY-336 | Wing only: lift over wing drag. Not a craft CL/CD. — approved — Ruling 116 (reason code ANA-WING-ONLY-RATIO; shows at AnalysisProjection.cs:248 (Wing-only CL/CD note)) |
| COPY-337 | Cd (turbulent bound) — approved — Ruling 116 (reason code ANA-SECTION-ITTC1957-BOUND; shows at AnalysisProjection.cs:192 (Section row label; the DX row 7 sentence is its note)) |
| COPY-338 | Unavailable — induced drag is missing. — approved — Ruling 116 (reason code ANA-TOTAL-DRAG-MISSING-INDUCED; shows at Loads.cs:51 via AnalysisProjection.cs:232 (Total drag value)) |
| COPY-339 | Unavailable — missing: profile, junction, mast, wave, spray — approved — Ruling 116 (reason code ANA-TOTAL-DRAG-MISSING-PROFILE; shows at Loads.cs:53 via AnalysisProjection.cs:232 (Total drag value when a polar is installed but the profile part is missing)) |
| COPY-340 | Unavailable — the run has no strips. — approved — Ruling 116 (reason codes ANA-PROFILE-DRAG-MISSING-STRIPS, ANA-INDUCED-DRAG-MISSING-STRIPS; shows at Loads.cs:68, :88 via AnalysisProjection.cs:232 (Profile and Induced drag value)) |
| COPY-341 | Unavailable — a strip width is not recorded. — approved — Ruling 116 (reason codes ANA-PROFILE-DRAG-MISSING-WIDTH, ANA-INDUCED-DRAG-MISSING-WIDTH; shows at Loads.cs:77, :93 via AnalysisProjection.cs:232) |
| COPY-342 | Unavailable — a drag sum is not a finite number. Evaluate again. — approved — Ruling 116 (reason codes ANA-PROFILE-DRAG-NONFINITE, ANA-INDUCED-DRAG-NONFINITE; shows at Loads.cs:83, :97 via AnalysisProjection.cs:232) |
| COPY-343 | Unavailable — no section profile for this strip. — approved — Ruling 116 (reason code ANA-POLAR-PROFILE-MISSING; shows at StripCoupler.cs:33 and NeuralFoilPolarSource.cs:100 via AnalysisProjection.cs:232 and :213 (PolarText)) |
| COPY-344 | Unavailable — the polar gave no result for this strip. — approved — Ruling 116 (reason code ANA-POLAR-UNAVAILABLE; shows at StripCoupler.cs:67 via AnalysisProjection.cs:232) |
| COPY-345 | Unavailable — the polar gave no drag value at this strip. — approved — Ruling 116 (reason code ANA-POLAR-CD-UNAVAILABLE; shows at StripCoupler.cs:72 via AnalysisProjection.cs:232) |
| COPY-346 | Unavailable — the stored polar was made with another method or profile. Evaluate to compute a new run. — approved — Ruling 116 (reason code ANA-POLAR-METHOD-MISMATCH; shows at SectionTier.cs:42 and NeuralFoilPolarSource.cs:126 via AnalysisProjection.cs:213 (Ncrit rows)) |
| COPY-347 | Unavailable — the section revision for this polar is not held by this session. — approved — Ruling 116 (reason codes ANA-POLAR-REVISION-MISSING, ANA-POLAR-REVISION-MISMATCH, ANA-POLAR-PROFILE-HASH; shows at RunPolarResolver.cs:15, :19 and NeuralFoilPolarSource.cs:102 via StripCoupler.cs:74 / SectionTier.cs:59) |
| COPY-348 | Unavailable — Re <Re> is outside the surrogate’s training range (<min> to <max>) — approved — Ruling 116 (reason code ANA-POLAR-RE-OUTSIDE; shows at IPolarSource.cs:28 via SectionTier.cs:57 (Ncrit rows); the α sentence is DX row 37) |
| COPY-349 | Unavailable — Ncrit <n> is outside the surrogate’s training range (<min> to <max>) — approved — Ruling 116 (reason code ANA-POLAR-NCRIT-OUTSIDE; shows at IPolarSource.cs:31 via SectionTier.cs:57) |
| COPY-350 | Unavailable — this section family is not covered by the surrogate. — approved — Ruling 116 (reason code ANA-POLAR-SECTION-UNVALIDATED; shows at IPolarSource.cs:29 via SectionTier.cs:57) |
| COPY-351 | Unavailable — the polar did not converge at this strip. — approved — Ruling 116 (reason code ANA-POLAR-NOT-CONVERGED; shows at IPolarSource.cs:32 via SectionTier.cs:57) |
| COPY-352 | Unavailable — the polar could not be computed for this section. This is a program fault; the run is kept. — approved — Ruling 116 (reason codes ANA-POLAR-NONFINITE, ANA-POLAR-INPUT, ANA-POLAR-CST-INPUT, ANA-POLAR-CST-FIT, ANA-POLAR-WEIGHTS-MISSING, ANA-POLAR-WEIGHTS-HASH, ANA-POLAR-WEIGHTS-FORMAT; shows at NeuralFoilNetwork.cs, CstFit.cs, Naca0012Reference.cs via StripCoupler.cs:74 / SectionTier.cs:59 (any ANA-POLAR- code becomes the reason)) |
| COPY-353 | Unavailable — missing: profile (no polar method installed), junction, mast, wave, spray — approved — Ruling 101 (one string for Total drag and the craft CL/CD (Loads.TotalDragReason replaces "Unavailable — total drag missing"); the craft Total drag and craft CL/CD stay Unavailable (hydrodynamicist condition)) |
| COPY-354 | Drag (Wing only) — approved — Ruling 109 (row label; one row replaces the "Wing-only drag" row (AnalysisProjection.cs:81 and :134); Ruling 108 text was "Total drag" marked "Wing only") |
| COPY-355 | <min>–<max> <force unit> — approved — Ruling 109 (value: the Ncrit 2–4 band; keeps the surrogate label and the low-confidence flag; the unit follows the Units setting (N in Metric, lbf in Imperial)) |
| COPY-356 | Not included: junction, mast, wave, spray — approved — Ruling 109 (new reason line under the Drag (Wing only) row; tip-vortex cavitation stays under Not modelled) |
| COPY-357 | Unavailable — no accepted section profile at this station — approved — Ruling 116 (Cp unavailable, no accepted profile) |
| COPY-358 | Unavailable — the panel solve failed at this station. Evaluate again. — approved — Ruling 116 (Cp unavailable, panel solve failed) |
| COPY-359 | σ (cavitation number) — approved — Ruling 116 (cavitation row label) |
| COPY-360 | −Cp_min — approved — Ruling 116 (cavitation row label) |
| COPY-361 | V_crit (inception speed) — approved — Ruling 116 (cavitation row label) |
| COPY-362 | Outside the checked range — Re <Re> is beyond <min> to <max>. Computed, not validated. — approved — Ruling 116 (bracket flag, Re axis; prefix as in dx-screen-states row 36); min 5 × 10⁴ and max 10⁶ since Ruling 334; "checked range" by Ruling 409 D4 (D-5): agreement with XFOIL is not validation |
| COPY-363 | Outside the checked range — Ncrit <n> is beyond <min> to <max>. Computed, not validated. — approved — Ruling 116 (bracket flag, Ncrit axis); "checked range" by Ruling 409 D4 (D-5): agreement with XFOIL is not validation |
| COPY-364 | Outside the checked range — the surrogate is checked on NACA 0012 only. Computed, not validated. — approved — Ruling 119 (bracket flag, section family axis; shortened from Ruling 116); "checked range" by Ruling 409 D4 (D-5): agreement with XFOIL is not validation |
| COPY-365 | Transition x_tr/c, upper and lower · Ncrit 2 and 4 · r<rev> · Re <Re> — approved — Ruling 116 (transition overlay legend (the menu "Overlay a section ▾" is COPY-327, no new row)) |
| COPY-366 | σ required and V_crit against Cl · dot: this operating point — approved — Ruling 116 (cavitation bucket legend) |
| COPY-367 | Target CL — approved — Ruling 116 (Find α result row label) |
| COPY-368 | Bracket — approved — Ruling 116 (Find α result row label) |
| COPY-369 | Iterations — approved — Ruling 116 (Find α result row label) |
| COPY-370 | Stopped because — approved — Ruling 116 (Find α result row label) |
| COPY-371 | Basis — approved — Ruling 116 (Find α result row label) |
| COPY-372 | Polar limit — approved — Ruling 116 (Find α result row label) |
| COPY-373 | CL never reaches the target in the bracket — approved — Ruling 116 (Find α no-root reason, the <reason> of the Find α no-root row) |
| COPY-374 | the polar did not converge — approved — Ruling 116 (Find α no-root reason, the <reason> of the Find α no-root row) |
| COPY-375 | polar confidence is below the floor — approved — Ruling 116 (Find α no-root reason, the <reason> of the Find α no-root row) |
| COPY-376 | Re is outside the polar's range — approved — Ruling 116 (Find α no-root reason, the <reason> of the Find α no-root row) |
| COPY-377 | the foil is too shallow (h/c below <floor>) — approved — Ruling 116 (Find α no-root reason, the <reason> of the Find α no-root row) |
| COPY-378 | Unavailable — e is undefined when CL or induced drag is zero. — approved — Ruling 116 (reason code ANA-OSWALD-UNDEFINED) |
| COPY-379 | Unavailable — no centre of lift when total lift is zero. — approved — Ruling 116 (reason code ANA-CENTRE-OF-LIFT-UNDEFINED) |
| COPY-380 | Unavailable — reference area is zero or missing. — approved — Ruling 116 (reason code ANA-REFERENCE-AREA-MISSING) |
| COPY-381 | Unavailable — a force is not a finite number. Evaluate again. — approved — Ruling 116 (reason code ANA-FORCE-NOT-FINITE) |
| COPY-382 | Unavailable — the polar gave no value for this row. — approved — Ruling 116 (reason code ANA-POLAR-VALUE-MISSING) |
| COPY-383 | Unavailable — no verdict was stored for this run. Evaluate again. — approved — Ruling 116 (reason code ANA-VERDICT-MISSING) |
| COPY-384 | Cp_min under-read not measured at this station (200 panels only) — approved — Ruling 113 (shows in the Section tab for any station not solved at 400; parallels COPY-312) |
| COPY-385 | Moved <n> <curve> points. <end-chord> <value> mm. — approved — Ruling 116 (COPY-G2 tokenised; clause only on the leading or trailing rail and only when an end vertex moved; <end-chord> is Tip chord or Root chord; supersedes COPY-282) |
| COPY-386 | Root chord <value> mm — approved — Ruling 116 (new <end-chord> clause for the root (design 5a, Ruling 116 part 3)) |
| COPY-387 | The <point> can't move along the span, so the selection moves in <axis> only. — approved — Ruling 116 (COPY-G4 tokenised; supersedes COPY-284) |
| COPY-388 | The <point> can't change, so the selection holds. — approved — Ruling 116 (COPY-G4 on a channel with no span freedom) |
| COPY-389 | Moving these points by <typed> <unit> would take the tip chord below <min>. The most they can move that way is <amount> <unit>. — approved — Ruling 116 (COPY-G8 tokenised, Plan only; supersedes COPY-288) |
| COPY-390 | Moving these points by <typed> <unit> would pass point <n>. The most they can move that way is <amount> <unit>. — approved — Ruling 116 (COPY-G10 tokenised; supersedes COPY-290) |
| COPY-391 | Set <axis> of <n> points to <value> <unit>. — approved — Ruling 116 (COPY-G11 tokenised; supersedes COPY-291) |
| COPY-392 | Moved <n> points by <signed value> <unit> in <axis>. — approved — Ruling 116 (COPY-G12 with the axis; supersedes COPY-292) |
| COPY-393 | A range shows 2 decimals like a value; a shared value is equal at the displayed precision; thickness % is the percentage of each point's local chord. — approved — Ruling 116 (finding 11, three rules (Ruling 116 part 3)) |
| COPY-394 | Selected strip · η <η> — approved — Ruling 118 (Section tab station name when a strip is selected; replaces the DXM-9 words) |
| COPY-395 | Governing cavitation station · η <η> (no strip selected) — approved — Ruling 118 (Section tab station name when no strip is selected) |
| COPY-396 | Enter a target CL and an ordered α bracket. — approved — Ruling 118 (Find α validation sentence) |
| COPY-397 | Finding… — approved — Ruling 118 (Find α while it runs) |
| COPY-398 | the search stopped after <n> iterations without converging — approved — Ruling 118 (sixth Find α no-root reason, code ANA-FIND-MAX-ITERATIONS; the <reason> of the Find α no-root row) |
| COPY-399 | Low confidence — analysis_confidence below 0.5 at <k> strips — approved — Ruling 118 (drag band note, the Drag (Wing only) and Profile drag rows and the wing-only CL/CD row) |
| COPY-400 | Point <n> would leave its allowed range (<min> to <max>). Each bound carries its unit: "(−57.30° to 57.30°)", "(0.00 mm to 450.00 mm)". — approved — Ruling 120 (amends Ruling 119 (4); typed group range refusal; GroupCopy G13) |
| COPY-401 | Units — approved — Ruling 115 (View submenu; the status-bar item is the same switch) |
| COPY-402 | Metric — approved — Ruling 115 (View ▸ Units item and the status-bar item's text in Metric) |
| COPY-403 | Imperial — approved — Ruling 115 (View ▸ Units item and the status-bar item's text in Imperial) |
| COPY-404 | Section — approved — Ruling 125 (the title of the Section document tab in the model area, beside Plan and Foil source) |
| COPY-405 | Open in main area — approved — Ruling 125 (the action on the bottom panel's Section summary line; opens or focuses the Section document) |
| COPY-406 | Section · η <η> — approved — Ruling 126 (caption plate of the Section view's profile) |
| COPY-407 | Cp_min <v> · x/c <x> · <side> — approved — Ruling 126 (the Cp_min marker plate on the profile) |
| COPY-408 | σ <v> · −Cp_min <v> · clear of the 15 % margin · V_crit <v> — approved — Ruling 126 (the cavitation line on the profile; "clear of" reads "inside" or "at or past" by state; V_crit in kn under Imperial and m/s under Metric) |
| COPY-409 | x/c 0 → 1 — approved — Ruling 126 (the axis plate under the profile) |
| COPY-410 | ; <n> station(s) Not judged — tip strip — singular for 1, Ruling 144 — approved — Ruling 144 (the wing cavitation line suffix when tip stations are left out of the verdict; <n> counts stations; the run verdict line keeps COPY-252 with its strip count) |
| COPY-411 | <shown> of <judged> stations shown — solved, governing and selected — approved — Ruling 147 (the caption above the Section tab's Stations table; <shown> is the table's row count, <judged> is the count COPY-304 prints) |
| COPY-412 | Save failed: the disk couldn't be written (DOC-IO) — the previous file is intact and your changes are kept. Retry or Save As. — approved — Ruling 155 (save strip; codes: DOC-IO) |
| COPY-413 | Save failed: the disk is full (DOC-DISK-FULL) — the previous file is intact and your changes are kept. Free some space, then Retry or Save As. — approved — Ruling 155 (save strip; codes: DOC-DISK-FULL) |
| COPY-414 | Save failed: the file is in use by another program, or it changed since you opened it (DOC-CONFLICT) — the previous file is intact and your changes are kept. Close the other program and Retry, or Save As. — approved — Ruling 155 (save strip; section save; preference saves; codes: DOC-CONFLICT) |
| COPY-415 | Save failed: the save was cancelled (DOC-CANCELLED) — the previous file is intact and your changes are kept. Retry or Save As. — approved — Ruling 155 (save strip; codes: DOC-CANCELLED) |
| COPY-416 | Save failed: another save is still running (DOC-SAVE-PENDING) — the previous file is intact and your changes are kept. Wait for it to finish, then Retry. — approved — Ruling 155 (save strip; codes: DOC-SAVE-PENDING) |
| COPY-417 | Save failed: this project was closed (DOC-CLOSED) — the previous file is intact and your changes are kept. Open the project again. — approved — Ruling 155 (save strip; codes: DOC-CLOSED) |
| COPY-418 | Save failed: the project is larger than CFD Workbench can save (DOC-SIZE) — the previous file is intact and your changes are kept. Save As won't help; remove content first. — approved — Ruling 155 (save strip; codes: DOC-SIZE) |
| COPY-419 | Save failed: the file name must end in .cfdw (DOC-TYPE) — the previous file is intact and your changes are kept. Choose another name. — approved — Ruling 155 (save strip; codes: DOC-TYPE) |
| COPY-420 | Save failed: a change is still in progress (DSL-DRAFT-OWNED, DSL-INVALID-NUMERIC) — the previous file is intact and your changes are kept. Finish or cancel the change, then Save. — approved — Ruling 155 (save strip; codes: DSL-DRAFT-OWNED, DSL-INVALID-NUMERIC) |
| COPY-421 | Save not confirmed: CFD Workbench couldn't tell whether the file was fully written (DOC-SAVE-UNCERTAIN). Your changes are kept and still marked unsaved. Retry to check the file, or Save As. — approved — Ruling 155 (save strip (error kind); codes: DOC-SAVE-UNCERTAIN) |
| COPY-422 | Save failed: CFD Workbench's own check of the project data failed (<code>) — the previous file is intact and your changes are kept. Retry; if it happens again, Save As and report it. — approved — Ruling 155 (save strip when hit; codes: DOC-HASH, DOC-OPERATION, DOC-SAVE-CAPTURE, DOC-INTEGRITY, DOC-ID, DOC-EMPTY) |
| COPY-423 | Save failed: something unexpected stopped the save (<code>). Your changes are kept in this session. Check the file before relying on it, then Retry or Save As. — approved — Ruling 155 (save strip (generic); codes: any other code from `Labels.SaveRefusal`) |
| COPY-424 | Code: <code> — a second line under the approved open sentence of COPY-103 and COPY-125 to 130, which are unchanged (for example "Code: DOC-IO") — approved — Ruling 155 (StartView alert; codes: every `OpenFailure` code, including unknown ones) |
| COPY-425 | This change wasn't applied: the shape can't take it as entered (<code>). Nothing changed. Adjust it and try again. — approved — Ruling 155 (gesture, Properties, Section editor fallback; codes: DSL-LOCK, DSL-CURVE, DSL-GROUP-HANDLE, DSL-GROUP-NEIGHBOUR, DSL-GROUP-RANGE, DSL-GROUP-SPAN-SET, DSL-PROFILE-ORDER, DSL-PROFILE-CROSS, DSL-EDGES-CROSS, DSL-UNIT, DSL-GEOMETRY, DSL-TOLERANCE, DSL-TIP-CHORD-MIN) |
| COPY-426 | This change wasn't applied: what it pointed at has changed or is busy (<code>). Nothing changed. Try again. — approved — Ruling 155 (same; codes: DSL-TARGET, DSL-PROFILE-TARGET, DSL-ID, DSL-CONFLICT, DSL-STALE, DSL-VALIDATION-BUSY, DSL-DRAFT-REUSED, DSL-CANCELLED, DOC-OPERATION-CONFLICT) |
| COPY-427 | This source can't be accepted: it isn't valid foil source (<code>). The original is kept, read-only, and nothing was changed. — approved — Ruling 155 (Foil source editor / refusal strip, shown with the diagnostic's own reason and recovery when present; codes: DSL-SYNTAX, DSL-LEX, DSL-LEGACY, DSL-REFERENCE, DSL-INVALID, DSL-UNSUPPORTED) |
| COPY-428 | This source can't be accepted: it was written for a version of the foil format this build doesn't read (DSL-VERSION). The original is kept, read-only, and nothing was changed. — approved — Ruling 155 (same; codes: DSL-VERSION) |
| COPY-429 | This source can't be accepted: it is larger than CFD Workbench can read (DSL-LIMIT). The original is kept, read-only, and nothing was changed. — approved — Ruling 155 (same; codes: DSL-LIMIT) |
| COPY-430 | This file can't be imported as a section (DSL-IMPORT) — <reason, with the line number>. Nothing was changed. — approved — Ruling 155 (.dat import report; codes: DSL-IMPORT) |
| COPY-431 | Something unexpected stopped this (<code>). Nothing changed. — approved — Ruling 155 (generic fallback; codes: any other DOC-/DSL- code on a non-save, non-open surface (`Guarded` stderr line, status lines)) |
| COPY-432 | Couldn't check the saved file (<code>). Your changes are kept and still marked unsaved. Retry, or use Save As. — approved — Ruling 158 (status line after an uncertain save whose read-back failed; codes: any read error) |
| COPY-433 | Save still not confirmed (<code>). Your changes are kept and still marked unsaved. Retry, or use Save As. — approved — Ruling 158 (status line when the retried save is not confirmed; any code but OK) |
| COPY-434 | Save still not confirmed: the disk didn't confirm the file was stored. Your changes are kept and still marked unsaved. Retry, or use Save As. — approved — Ruling 158 (same, when the code is OK; "(OK)" is never shown) |
| COPY-435 | The file on disk changed after this save was attempted. Your changes are kept and still marked unsaved. Use Save As to keep them without overwriting the other version. — approved — Ruling 158 (status line when the disk file no longer matches the captured save) |
| COPY-436 | Station <n>: this shape isn't valid yet — <reasons> (<code>). The last valid shape is still shown. — approved — Ruling 158, 159 (no-station form, a draft that is not a section: the same sentence without the "Station <n>: " lead, first word capitalised, e.g. "This shape isn't valid yet — <reasons> (<code>). The last valid shape is still shown."; <n> is the display name as is, "Root", "Station 2" or "Tip"; status line for a section draft that cannot be certified, Invalid; <n> is the station's display name; the " — <reasons>" clause is left out with no reasons; the internal draft id is dropped) |
| COPY-437 | Station <n>: this shape uses something CFD Workbench can't check yet — <reasons> (<code>). The last valid shape is still shown. — approved — Ruling 158, 159 (no-station form, a draft that is not a section: the same sentence without the "Station <n>: " lead, first word capitalised, e.g. "This shape isn't valid yet — <reasons> (<code>). The last valid shape is still shown."; <n> is the display name as is, "Root", "Station 2" or "Tip"; same, Unsupported) |
| COPY-438 | Station <n>: this shape couldn't be checked in time (<code>). The last valid shape is still shown; keep editing or try again. — approved — Ruling 158, 159 (no-station form, a draft that is not a section: the same sentence without the "Station <n>: " lead, first word capitalised, e.g. "This shape isn't valid yet — <reasons> (<code>). The last valid shape is still shown."; <n> is the display name as is, "Root", "Station 2" or "Tip"; same, NotAssessed: time budget, cancelled, resource) |
| COPY-439 | <station>: couldn't draw this shape (<code>). The shape itself is unchanged. — approved — Ruling 159 (status line when drawing the accepted slice failed; <station> is the display name as is; with no station: "Couldn't draw this shape (<code>). The shape itself is unchanged."; GEOMETRY-CANCELLED stays silent) |
| COPY-SF1 | L′ <v> <unit> (lattice) ⏎ 1 c = <s> <unit>, fixed per run — approved — Ruling 130 (the lift label and its scale line on the Section profile; ⏎ is the line break; <unit> reads N/m or lbf/ft by the Units switch; <v> has three significant figures) |
| COPY-SF2 | V∞ at α_geo <a>° — approved — Ruling 130 (the free-stream label; <a> in degrees, two decimals) |
| COPY-SF3 | local inflow α_eff <a>° ⏎ tilts the flow by α_i — approved — Ruling 130 (the faint local-inflow line label) |
| COPY-SF4 | CP (lattice) · x/c <x> — approved — Ruling 130 (the anchor label when the centre of pressure is on the section and \|Cl_local (lattice)\| is at least 0.05) |
| COPY-SF5 | c/4 · arrows start here · x_cp Undefined — approved — Ruling 130 (the anchor label otherwise) |
| COPY-SF6 | M′ c/4 (lattice) <v> <unit> — approved — Ruling 130 (the couple label; <unit> reads N·m/m or lbf·ft/ft) |
| COPY-SF7 | D′ profile (polar, Ncrit 2–4) <min>–<max> <unit> · ×<k> — approved — Ruling 130 (the profile-drag label; the cap on the arrow is the band; <k> is the run's drag multiple) |
| COPY-SF8 | D′ induced, lifting-line share (lattice) <v> <unit> · ×<k> — approved — Ruling 130 (the induced-drag label) |
| COPY-SF9 | D′ profile + induced (band centre), free-stream axes <v> <unit> · ×<k> — approved — Ruling 131 (the total-drag label, reworded from Ruling 130 by adding only "(band centre)": the number is the centre of the Ncrit 2–4 profile band plus the induced share) |
| COPY-SF10 | <SF7 text> · low confidence (profile label suffix) ⏎ <min>–<max> · flagged (table suffix) — approved — Ruling 130 (state C; COPY-316 and COPY-364 stay verbatim under the table) |
| COPY-SF11 | Wing strip, per span; not the wing total — approved — Ruling 130 (the strip table heading) |
| COPY-SF12 | cl (panel, 2D inviscid at α_eff) · Cm c/4 (panel, 2D inviscid) · Cl_local (lattice) · α_geo · α_eff (lattice) · α_i (lattice) · x_cp/c (lattice, <n> chordwise panels; biased forward at low lift) · L′ (lattice) · M′ c/4 (lattice, <n> chordwise panels; biased forward at low lift) · D′ profile (polar, Ncrit 2–4) · D′ induced (lattice) · D′ profile + induced (band centre), free-stream axes — approved — Ruling 131 (the strip table row labels, in table order; <n> is the run's chordwise panel count; Ruling 130 wording with "(panel, 2D inviscid)", "(band centre)" and the SF17 bias added) |
| COPY-SF13 | Undefined · near zero lift: \|cl\| is below 0.05 — approved — Ruling 130 (the x_cp/c value when \|Cl_local (lattice)\| is below 0.05) |
| COPY-SF14 | Undefined · the centre of pressure is off the section — approved — Ruling 130 (the x_cp/c value when x_cp is outside 0 to 1) |
| COPY-SF15 | The centre of pressure is undefined here, so the arrows start at the quarter chord and the pitching-moment couple is drawn. — approved — Ruling 130 (the note under the table in the c/4 case) |
| COPY-SF16 | V∞ · Local inflow · Lift · Drag, profile (cap: Ncrit 2–4 band) · Drag, induced · Pitching-moment couple — approved — Ruling 130 (the vector key, in key order) |
| COPY-SF17 | lattice, <n> chordwise panels; biased forward at low lift — singular for 1 — approved — Ruling 131 (the x_cp and M′ c/4 labels: in the strip table the row labels read x_cp/c (SF17) and M′ c/4 (SF17); on the profile it is the second line of the CP or anchor plate and of the couple plate; <n> is the run's chordwise panel count, 4 at the default lattice) |
| COPY-SF18 | Not resolved · 1 chordwise panel — approved — Ruling 161 (the x_cp/c and M′ c/4 values in the strip table when the run has fewer than 2 chordwise panels; replaces the bare "Undefined" and "0.00"; carries no unit) |
| COPY-SF19 | M′ c/4 (lattice) Not resolved · 1 chordwise panel — approved — Ruling 161 (the profile couple label at 1 chordwise panel; one line, no SF17 second line, and no couple glyph is drawn) |
| COPY-SF20 | With one chordwise panel the lattice can't resolve the centre of pressure or the pitching moment, so the arrows start at the quarter chord and no couple is drawn. — approved — Ruling 161 (the note under the table at 1 chordwise panel, in place of SF15) |
| COPY-SF21 | x_cp/c (lattice, 1 chordwise panel) · M′ c/4 (lattice, 1 chordwise panel) — approved — Ruling 161 (the two row labels at 1 chordwise panel: SF17's bias suffix is dropped; at 2 or more panels SF12 and SF17 are unchanged) |
| COPY-SF22 | c/4 · arrows start here · x_cp not resolved — approved — Ruling 162 (the quarter-chord plate on the profile, and the profile's accessible name, at 1 chordwise panel, in place of SF5; at 2 or more panels SF5 is unchanged) |
| COPY-458 | Comb — approved — Ruling 196 (COPY-RC-1; the comb plate title in the Plan viewport, a level-3 heading; docs/design/rail-comb.md §7) |
| COPY-459 | Scale · Auto · Auto · 30 px = 1 per m (R 978 mm) ⏎ Shared by both rails. Teeth point away from the centre of curvature. — approved — Ruling 196 (COPY-RC-2; the scale label, value and notes: "Auto · " leads the legend while Auto is on; the legend reads "30 px = <n> per m (R <radius>)"; the radius uses the Quantity rule, mm up to 9 999 mm then metres to 2 decimals) |
| COPY-460 | Smaller teeth · Larger teeth · Auto scale — approved — Ruling 196 (COPY-RC-3; the scale stepper names; the "✓" before Auto scale is aria-hidden, aria-pressed carries the state) |
| COPY-461 | Density · 32 per rail · Sparser · Denser — approved — Ruling 196 (COPY-RC-4; the density label and value (16, 32, 64 or 128) and the stepper names) |
| COPY-462 | 3 teeth clipped (×). Smaller teeth shows them. — approved — Ruling 196 (COPY-RC-5; the plate note when <n> teeth pass 60 px; a tooth over 60 px is clipped and marked ×) |
| COPY-463 | Leading edge · 2 pieces · LE1 at η 0.69 ⏎ Trailing edge · 1 piece — approved — Ruling 196 (COPY-RC-6; the pieces line names every boundary; "1 piece" is singular; η is the span fraction of the boundary) |
| COPY-464 | At pointer: … LE R 312 mm · κ +3.2 per m convex ⏎ TE R straight · κ 0 ⏎ LE inflection: R infinite here · κ 0 ⏎ LE corner: root side R 1910 mm, κ +0.52 per m · tip side R 284 mm, κ −3.53 per m · curvature changes sign at this anchor ⏎ LE curvature jumps at this anchor: root side R 1910 mm, κ +0.52 per m · tip side R 623 mm, κ +1.61 per m — approved — Ruling 196 (COPY-RC-7; the radius and signed curvature of each rail in the Tracing strip; "convex" or "concave" follows the sign; κ is per metre, 2 decimals under 10, 1 decimal from 10) |
| COPY-465 | Point 4: LE R 312 mm · κ +3.2 per m convex at point 4's station on the curve — approved — Ruling 196 (COPY-RC-8; the selected or focused point's reading, at its Greville station; the "at point <n>'s station on the curve" tail is added only for a point that is not on the curve) |
| COPY-466 | Ignores reversals under 0.02 ÷ rail length: 0.021 per m (LE), 0.022 per m (TE). — approved — Ruling 196 (COPY-RC-9; the resolved reversal threshold, a plate line and not a tooltip) |
| COPY-467 | Curvature is shown in CAD. — approved — Ruling 196 (COPY-RC-10; the reason the Curvature toggle does nothing in Analysis; reported in the status strip and by View ▸ Curvature comb) |
| COPY-468 | No tooth over 3 px. Larger teeth shows more. — approved — Ruling 196 (COPY-RC-11; the plate note when the longest tooth is under 3 px) |
| COPY-469 | Comb: larger teeth · Comb: smaller teeth · Comb: auto scale · Comb: denser · Comb: sparser — approved — Ruling 196 (COPY-RC-12; the palette and View menu verbs; no key) |
| COPY-470 | Comb scale 30 px = 2 per m. · Comb density 64 per rail. — approved — Ruling 196 (COPY-RC-13; the status sentences, once per change, in the plate's live region or, with the comb off, the status strip; a scale sentence is also spoken after an Auto refit that moves the gain by more than 2×) |
| COPY-471 | Largest teeth reached. · Smallest teeth reached. · Sparsest density reached. · Densest density reached. — approved — Ruling 196 (COPY-RC-14; spoken when a stepper at its limit is pressed; focus does not move) |
| COPY-472 | Plan view of the half-wing with the curvature comb. Press [ and ] to walk the points; the Tracing strip reads the radius at the selected point. — approved — Ruling 196 (COPY-RC-15; the Plan canvas's accessible name while the comb is on) |
| COPY-473 | Comb · Auto · 32 per rail — approved — Ruling 196 (COPY-RC-16; the narrow summary button, the unit added: "Comb · 30 px = 2 per m · 64 per rail" for a fixed step) |
| COPY-474 | Export… — approved — Ruling 196 (Export, section .dat slice; design `docs/design/export.md` §14 EX01: File menu row, palette entry, default button) |
| COPY-475 | Export .dat… — approved — Ruling 196 (EX02: Section menu row) |
| COPY-476 | Export needs an open foil. — approved — Ruling 196 (EX03: the reason the Export rows give with no foil open) |
| COPY-477 | Export — approved — Ruling 196 (EX04: dialog title) |
| COPY-478 | Section (.dat) — approved — Ruling 196 (EX05: the format row) |
| COPY-479 | Wing (STL) — approved — Ruling 196 (EX06: the STL format row) |
| COPY-480 | Wing (3MF) — approved — Ruling 196 (EX07: the 3MF format row; the 3MF slice, trk-tmf) |
| COPY-481 | STEP export unavailable until the open-and-measure fixture exists — approved — Ruling 196 (EX08: the disabled STEP row; the spec string) |
| COPY-482 | Section shape · At station · Own — approved — Ruling 196 (EX09, EX09a, EX09b: the .dat shape option) |
| COPY-483 | Station · At station: the section as the wing builds it here; its peak thickness is the station t/c, <tc> %. Own: the profile as authored, unscaled. Both are in chord units, with no twist. — approved — Ruling 196 (EX10a station label; EX10 help, <tc> in percent, one decimal) |
| COPY-484 | File order · Selig · Lednicer — approved — Ruling 196 (EX11, EX11a, EX11b) |
| COPY-485 | Points per surface — approved — Ruling 196 (EX12; the choices 61, 101, 201 are numbers) |
| COPY-486 | Scope · Whole wing · Starboard half · Starboard half: one half wing with a flat root face, for bonding and as a datum. Cut it further, and add connectors, in your slicer. — approved — Ruling 196 (EX13, EX13a, EX13b; EX13c, the help line under the tolerance, shown only with Starboard half) |
| COPY-487 | Tolerance · Draft 0.05 mm · Print 0.02 mm · Fine 0.005 mm — approved — Ruling 196 (EX14, EX14a, EX14b, EX14c: the wing STL presets; Print is the default) |
| COPY-488 | Unit · Millimetres, unscaled. Fixed for print. — approved — Ruling 196 (EX15, EX15a: the locked unit row of the wing STL) |
| COPY-489 | What will be written — approved — Ruling 196 (EX16: the summary heading) |
| COPY-490 | Revision r<n>, accepted. · Exporting revision r<n>. Your open draft is not included. — approved — Ruling 196 (EX17, EX17a: the summary's revision line, with an open draft) |
| COPY-491 | Analysis layers and results are not exported. — approved — Ruling 196 (EX18: the line in Analysis mode) |
| COPY-492 | Preparing the mesh… — approved — Ruling 196 (EX19: the summary's loading line and the Export button while the mesh is built) |
| COPY-493 | Exported <file> · <tris> triangles · <size> MB · mm · largest measured deviation <dev> mm — approved — Ruling 196 (EX20: the status strip after a wing STL is written; carries Show in Finder) |
| COPY-494 | Exported <file> · <pts> points · x/c, y/c · chord <chord> mm · largest deviation <dev> mm — approved — Ruling 196 (EX21: the status strip after a .dat is written; carries Show in Finder) |
| COPY-495 | Trailing edge <t> mm, below the floor of <f> mm (app default, no source) — approved — Ruling 196 (EX22: the advisory band, only below the floor; never blocks) |
| COPY-496 | Show at <where> · Show the trailing-edge gap — approved — Ruling 196 (EX23: the band's jump for a located value; EX23a, the jump for a value that holds along the whole span, is "Show the trailing-edge gap") |
| COPY-497 | This geometry has not been checked for strength, manufacturability or ride safety. No standard for hydrofoil-wing strength applies (RCD 2013/53/EU excludes hydrofoils and surfboards; ISO 25649 excludes rigid surf-sport devices). Test before use. — approved — Ruling 196 (EX24: the fixed safety line, every geometric format) |
| COPY-498 | Largest deviation between the curve and the lines joining the points: <dev> mm at this chord, sampled at segment midpoints. · Largest deviation from the computed surface: <dev> mm, sampled at cell midpoints. Not a bound. — approved — Ruling 196 (EX25a: the .dat fidelity line; EX25: the wing STL fidelity line) |
| COPY-499 | Closed: every edge joins two triangles (checked). — approved — Ruling 196 (EX26: the wing STL's closure line, in the summary's limit lines) |
| COPY-500 | Coordinates are rounded to 0.00003 mm. — approved — Ruling 196 (EX27: the wing STL's binary32 rounding line) |
| COPY-501 | Computed by this app. No other CAD program has opened this file. — approved — Ruling 196 (EX28: the summary's limit line) |
| COPY-502 | This mesh has <tris> triangles (<size> MB). Some slicers and CAD programs open it slowly. Choose Print for <tris2> triangles, or write it anyway. — approved — Ruling 196 (EX29: the large-mesh band, above 500,000 triangles) |
| COPY-503 | Export anyway… — approved — Ruling 196 (EX30: the Export button in the large-mesh state) |
| COPY-504 | The tolerance was not reached. The finest mesh has a largest measured deviation of <dev> mm, over the <tol> mm you chose. — approved — Ruling 196 (EX31: the band when even the finest mesh misses the preset) |
| COPY-505 | Can't export yet — approved — Ruling 196 (EX32: the dialog title when the geometry check has not passed) |
| COPY-506 | The shape is drawn, but its geometry check has not passed, so there is no accepted geometry to export. Open the Checks drawer, fix the finding, then export. — approved — Ruling 196 (EX33) |
| COPY-507 | Can't write the file. <cause> Nothing was changed. The earlier file is still there. · Can't write the file. <cause> Nothing was changed. — approved — Ruling 196, amended by Ruling 204 (EX34: the in-dialog write failure; the first form only when a file existed at the target name when the write began, the second otherwise; the cause is omitted when none of COPY-508 fits) |
| COPY-508 | The disk is full. · You don't have permission to write to that folder. · The folder no longer exists. — approved — Ruling 196 (EX35a, EX35b, EX35c: the three causes) |
| COPY-509 | Choose another place… · Try again — approved — Ruling 196 (EX36a, EX36b: the write-failure buttons) |
| COPY-510 | The mesh did not close, so nothing was written. — approved — Ruling 196 (EX37: the in-dialog refusal when the edge check fails on the bytes as written) |
| COPY-511 | Export cancelled. Nothing was written. — approved — Ruling 196 (EX38: the status strip after the save panel is cancelled) |
| COPY-512 | Show in Finder (Windows: Show in Explorer) — approved — Ruling 196 (EX39: the status strip's action after a write) |
| COPY-513 | Cancel — approved — Ruling 196 (EX40: the dialog's Cancel button) |
| COPY-514 | Writing <tris> triangles (<size> MB)… — approved — Ruling 196 (EX41: the line while a mesh over 100,000 triangles is written) |
| COPY-515 | Writing… — approved — Ruling 196 (EX42: the dialog title while it is written) |
| COPY-516 | Technical details: the edge check found edges that are not shared by exactly two triangles. — approved — Ruling 196 (EX43: under the closure refusal) |
| COPY-517 | Trailing edge — approved — Ruling 196 (EX44: the summary row label) |
| COPY-518 | Least thickness <t> mm at <where>. Floor <f> mm (app default, no source). · <t> mm along the whole span. Floor <f> mm (app default, no source). — approved — Ruling 196 (EX45: the trailing-edge row, located value; EX45a: the whole-span value) |
| COPY-519 | Manufacturing: not assessed (no process chosen) — approved — Ruling 196 (EX46: the second line of the trailing-edge row) |
| COPY-520 | mm, unscaled (in the file name) — approved — Ruling 204 (the STL Unit row) |
| COPY-521 | mm, unscaled (the unit is set in the file) — approved — Ruling 204 (the 3MF Unit row) |
| COPY-522 | Compare — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-1: the Analysis panel tab header; design a3d-compare.md section 6) |
| COPY-523 | Compare runs… — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-2: the command analysis.compare; design a3d-compare.md section 6) |
| COPY-524 | Compare with estimator — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-3: the command analysis.compare-tiers and the empty-state button; design a3d-compare.md section 6) |
| COPY-525 | Base run — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-4: the first picker label; design a3d-compare.md section 6) |
| COPY-526 | Compared run — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-4: the second picker label; design a3d-compare.md section 6) |
| COPY-527 | r<n> · <tier> · α <a>° · V <v> <unit> · <Current | Historical> — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-5: a picker option; design a3d-compare.md section 6) |
| COPY-528 | Compare needs two Completed runs. Evaluate another revision, or compare with the estimator. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-6: the no-second-run state; design a3d-compare.md section 6) |
| COPY-529 | Δ blocked — reference quantities differ: <fields>. Inputs are shown side by side; no difference is computed. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-7: the reference block; design a3d-compare.md section 6) |
| COPY-530 | Δ blocked — the runs are at different operating points: <fields>. Inputs are shown side by side; no difference is computed. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-8: the operating-point block; design a3d-compare.md section 6) |
| COPY-531 | Tiers disagree: δ = <v> — Discrepancy record stored · value preferred by reported uncertainty: <tier> — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-9: the tier headline, spec line 2306 verbatim; design a3d-compare.md section 6) |
| COPY-532 | Revisions compared: δ CL = <v> — Discrepancy record stored — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-10: the revision headline; design a3d-compare.md section 6) |
| COPY-533 | none — no tier reports its uncertainty — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-11: the <tier> slot of the tier headline in A3; design a3d-compare.md section 6) |
| COPY-534 | Not compared — the estimator assumes elliptic loading (e = 1) — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-11b: the e delta cell; design a3d-compare.md section 6) |
| COPY-535 | Each value is its own run's result. Nothing is averaged or ranked. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-12: the footnote; design a3d-compare.md section 6) |
| COPY-536 | Comparison recorded — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-13: the status of a new record; design a3d-compare.md section 6) |
| COPY-537 | Comparison read — recorded earlier — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-14: the status of a key hit, either order; design a3d-compare.md section 6) |
| COPY-538 | Historical runs compare as recorded: δ is between the two stored results. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-15: the Historical note; design a3d-compare.md section 6) |
| COPY-539 | Same q · S_ref: L and D_i differ by the same fraction as CL and CDi. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-16: under L and D_i; design a3d-compare.md section 6) |
| COPY-540 | A failed run has no values to compare. Choose a Completed run. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-17: a Failed run selected; design a3d-compare.md section 6) |
| COPY-541 | Unavailable — a compared run failed its check — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-18: integrity, run; design a3d-compare.md section 6) |
| COPY-542 | Unavailable — Discrepancy record no longer reproduces from its runs — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-19: integrity, record; design a3d-compare.md section 6) |
| COPY-543 | Evaluating the estimator… — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-20: loading; design a3d-compare.md section 6) |
| COPY-544 | Undefined — base value is 0 — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-21: a delta cell; design a3d-compare.md section 6) |
| COPY-545 | Undefined — base value below the comparison floor (<floor>) — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-22: a delta cell; design a3d-compare.md section 6) |
| COPY-546 | Comparison not recorded — <reason> (<code>). No difference is shown. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-23: the error card; design a3d-compare.md section 6) |
| COPY-547 | Unavailable — <quantity> not computed in <run label> — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-24: a value cell; design a3d-compare.md section 6) |
| COPY-548 | Δ blocked — the runs use different water: <fields>. Inputs are shown side by side; no difference is computed. — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-25: the water block; design a3d-compare.md section 6) |
| COPY-549 | includes the estimator's elliptic loading assumption (e = 1) — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-26: the CDi delta cell when either run is the estimator; design a3d-compare.md section 6) |
| COPY-550 | estimator, not validated — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-27: the estimator method label; design a3d-compare.md section 6) |
| COPY-551 | Undefined — e is ill-conditioned here (CL or CDi undefined or below its floor) — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-28: the e delta cell; design a3d-compare.md section 6) |
| COPY-552 | Unavailable — Discrepancy record uses a compare rule this version does not know (<rule id> <version>) — approved — operator 2026-10-22 — A3d Compare (A3D-COPY-29: the record, ANA-CMP-RULE-UNKNOWN; design a3d-compare.md section 6) |
| COPY-553 | Inspection slice at η <η> · <d> mm. Not saved. Promote makes it a station. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-1: the status line when a slice is placed; design add-station.md section 6) |
| COPY-554 | Slice · η <η> · <d> mm — approved — operator 2026-10-22 — S1 Add station (S1-COPY-2: the slice chip label in the Plan strip) |
| COPY-555 | Added <name> at η <η>. Shape unchanged: deviation 0. Thickness: keep current. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-3: the receipt of a regime R0 promotion) |
| COPY-556 | Added <name> at η <η>. Largest change <rel> of chord (<µm> µm) at η <at>, sampled; limit 10⁻¹². Thickness: keep current. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-4: the receipt of a regime R1 promotion) |
| COPY-557 | Stations after it are renumbered: <old> is now <new>. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-5: appended to the promotion receipts) |
| COPY-558 | <name> is already at <d> mm (within the 10 µm join tolerance). Selected it. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-6: a coincident position selects the existing station) |
| COPY-559 | A station must lie strictly between root and tip (0 % < η < 100 %). — approved — operator 2026-10-22 — S1 Add station (S1-COPY-7: DSL-RANGE) |
| COPY-560 | Promote refused: <count> stations would have different sections, more than the blend certificate can carry. Make one of them match a neighbour first. Nothing changed. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-8: STATION-BUDGET) |
| COPY-561 | Promote is not available: <left> and <right> have different point spacing, so this loft is not assessed. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-9: STATION-SPACING) |
| COPY-562 | Promote is not available: the loft is not assessed (<reason>). — approved — operator 2026-10-22 — S1 Add station (S1-COPY-10: STATION-NOT-ASSESSED) |
| COPY-563 | Promote refused: the new station would change the loft by <µm> µm (<rel> of chord) at η <at>, above the 10 µm limit. Nothing changed. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-11: STATION-INEXACT) |
| COPY-564 | Root and tip stations cannot be removed. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-12: STATION-ENDPOINT) |
| COPY-565 | Apply or cancel the open draft on <target> first. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-13: DSL-DRAFT-OWNED) |
| COPY-566 | The shape between <left> and <right> is re-blended. Largest change <µm> µm (<rel> of chord) at η <at>, sampled. Limit 10 µm. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-14: the Remove flyout line) |
| COPY-567 | Apply is disabled: the change is above the 10 µm limit. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-15: the Remove flyout's disabled Apply reason; STATION-REMOVE-ACCEPTANCE) |
| COPY-568 | Removed <name>. Largest change <µm> µm at η <at>. Thickness: keep current. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-16: the Remove receipt) |
| COPY-569 | Add station… — approved — operator 2026-10-22 — S1 Add station (S1-COPY-17: the station.add command) |
| COPY-570 | Remove station — approved — operator 2026-10-22 — S1 Add station (S1-COPY-18: the station.remove command and the station panel's button) |
| COPY-571 | Derived view — not saved — approved — operator 2026-10-22 — S1 Add station (S1-COPY-19: the slice panel's note) |
| COPY-572 | Checking… — approved — operator 2026-10-22 — S1 Add station (S1-COPY-20: the state while the preview is measured off the UI thread) |
| COPY-573 | Approximate promotion at η <η> · <d> mm — approved — operator 2026-10-22 — S1 Add station (S1-COPY-21: the approximate-promotion flyout title) |
| COPY-574 | A station here changes the loft. Largest change <µm> µm (<rel> of chord) at η <at>, sampled on <n> η × <m> x, not a bound. Limit 10 µm at the local chord. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-22: the flyout line; the grid is the one the preview names, 129 × 2001 in production) |
| COPY-575 | Apply is disabled: the change is above the 10 µm limit. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-23: the approximate flyout's disabled Apply reason; the same words as COPY-567) |
| COPY-576 | Added <name> at η <η> as an approximate promotion. Largest change <µm> µm (<rel> of chord) at η <at>. Thickness: keep current. — approved — operator 2026-10-22 — S1 Add station (S1-COPY-24: the receipt of an approximate promotion) |
| COPY-577 | Add station · from root — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the heading of the η entry panel; `WorkbenchController.AddStationHeading`) |
| COPY-578 | Add station · from root. Return promotes, Escape clears. — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the entry's accessible name; it starts with the visible heading, WCAG 2.5.3; `AddStationEntryName`) |
| COPY-579 | Clear slice — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the accessible name of the slice chip's × action; `ClearSliceLabel`) |
| COPY-580 | Inspection slice, η <η> percent, <d> millimetres — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the slice chip's accessible name, design 5.6; `SliceChipName`) |
| COPY-581 | Check — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the label of the flyout's result row; `CheckLabel`) |
| COPY-582 | Within the limit — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the flyout's result row when Apply is allowed; `WithinLimit`) |
| COPY-583 | Above the limit — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the flyout's result row when Apply is disabled; `AboveLimit`) |
| COPY-584 | Open a checked foil in the views to add a station. — approved — operator 2026-10-22; LAB-01 sanitized W12-D (R2-15: replaced residual word; `AddNeedsFoil`) |
| COPY-585 | Open a checked foil in the views to remove a station. — approved — operator 2026-10-22; LAB-01 sanitized W12-D (R2-15: replaced residual word; `RemoveNeedsFoil`) |
| COPY-586 | Select a station first. — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the status when Remove station runs with no station selected; `SelectStationFirst`) |
| COPY-587 | Finish the current change first. — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: the station commands' reason while a gesture or draft is open; the same words as the point commands' reason; `FinishChangeFirst`) |
| COPY-588 | Station <n> is now Station <n+1> — approved — operator 2026-10-22 — S1 Add station (added at build, no design row; leader 2026-10-22: one line of the add receipt per renumbered station; `ShiftedCopy`) |
| COPY-589 | CFD Workbench can't save to this location or over this file. Your changes are kept in this session. Use Save As to choose a local folder. — approved — Ruling 253 (W2-Q2 a) (the strip sentence, warning kind, when the store refuses a save with DOC-UNSUPPORTED-PERSISTENCE on Windows; `Labels.SaveUnavailableWindows`; COPY-31W stays for the other systems) |
| COPY-590 | CFD Workbench can't open a project from this location (a OneDrive, network or removable folder, or a linked folder). The file hasn't been changed. Copy the project to a local folder and open it from there. — retired — Ruling 265 (false for OneDrive since Rulings 259, 260; replaced by COPY-641) (was: approved — Ruling 257; the Open failure message on Windows, first line, when the store refuses an Open with DOC-UNSUPPORTED-PERSISTENCE; the second line "Code: DOC-UNSUPPORTED-PERSISTENCE" stays; `Labels.OpenUnavailableWindows`; the other systems keep the not-recognised sentence) |
| COPY-611 | Coefficient Δ blocked — reference quantities differ: <fields>. L and D_i are compared: same operating point and water. — approved — Ruling 274; AF (wave 2) (AF-COPY-1: the notice of a reference-only block; `Labels.DeltaBlockedReferenceDimensional`; design a3d-compare.md section 12.4) |
| COPY-612 | Blocked — reference differs — approved — Ruling 274; AF (wave 2) (AF-COPY-2: the CL and CDi delta cells of a reference-only pair; `Labels.ReferenceDiffersCell`) |
| COPY-613 | Not compared — e depends on each wing's own span (b_ref) — approved — Ruling 274; AF (wave 2) (AF-COPY-3: the e delta cell of a reference-only pair; `Labels.ENotComparedSpan`) |
| COPY-614 | Each run's own q · S_ref. Derived, not stored. — approved — Ruling 274; AF (wave 2) (AF-COPY-4: the note under L and D_i of a reference-only pair; `Labels.DimensionalNote`) |
| COPY-615 | Revisions compared: δ L = <v> at the same operating point — reference quantities differ — approved — Ruling 274; AF (wave 2) (AF-COPY-5: the headline of a reference-only pair; `Labels.DimensionalHeadline`) |
| COPY-616 | <n> N (CL floor 1E-4 × q × S_ref of the base) · <n> N (CDi floor 1E-6 × q × S_ref of the base) — approved — Ruling 274; AF (wave 2) (AF-COPY-6: the <floor> slot of COPY-545 on an L or D_i cell, units follow the panel; the L cell carries the first clause and the D_i cell the second; `Labels.DimensionalFloorLift`, `Labels.DimensionalFloorDrag`) |
| COPY-617 | Comparison shown — not recorded: reference quantities differ — approved — Ruling 274; AF (wave 2) (AF-COPY-7: the status line of a reference-only pair; `Labels.DimensionalNotRecorded`) |
| COPY-621 | Match the blend… — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-1: the command `station.match-blend`, the Properties button and the Remove flyout's secondary action; `WorkbenchController.MatchLabel`) |
| COPY-622 | Replace <name>'s profile with the blend of <left> and <right> at η <η> %. Largest change <µm> µm (<rel> of chord) at η <at> %, sampled on <n> η × <m> x, not a bound. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-2: the Match preview, the change) |
| COPY-623 | Then Remove <name> is exact. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-3: the Match preview, residual in R0 or R1) |
| COPY-624 | Then Remove <name> still changes the loft by <µm> µm (<rel> of chord) at η <at> %: <left> and <right> have their thickest point at different chord positions. Remove's limit is 10 µm. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-4: the Match preview, residual R2 at or below 10 µm) |
| COPY-625 | Then Remove <name> still changes the loft by <µm> µm (<rel> of chord) at η <at> %, above the 10 µm limit: Remove stays unavailable after this match. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-4b: the Match preview, residual R2 above 10 µm; Remove keeps its gate, Ruling 262 DF-Q2) |
| COPY-626 | <profile> is shared with <stations>. Only <name> gets the new profile. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-5: the Match preview, shared profile) |
| COPY-627 | <n> tangent constraints on <name> are removed. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-6: the Match preview, tangent rows dropped) |
| COPY-628 | Matched <name> to the blend of <left> and <right>. Largest change <µm> µm at η <at> %. Thickness: keep current. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-7: the status receipt) |
| COPY-629 | <name> already matches the blend of its neighbours. Remove is exact. — approved — Ruling 274; SF2 (wave 2) (SF2-COPY-8: the disabled reason, `STATION-MATCHED`; the Core refusal reason; shown only when the measured Remove residual is at or below 1e-12 of chord, otherwise COPY-633) |
| COPY-633 | <name> already matches the blend of its neighbours. Removing it would still change the loft by <µm> µm at η <at> % (sampled). — approved — Ruling 274; SF2 (wave 2) (SF2 repair, SF2-2 review B1: the `STATION-MATCHED` reason when the matched station's Remove residual is above 1e-12; the leader's wording; the µm and η are the sampled measure and grid of Remove) |
| COPY-630 | Open a checked foil in the views to match a station. — approved — Ruling 274; SF2 (wave 2); LAB-01 sanitized W12-D (R2-15: replaced residual word; `MatchNeedsFoil`) |
| COPY-631 | Match <name> to the blend — approved — Ruling 274; SF2 (wave 2) (added at build: the Match flyout's title, design §13.5 prose) |
| COPY-632 | Measured — approved — Ruling 274; SF2 (wave 2) (added at build, no design row: the Match flyout's result row, which has no limit to be within or above; `MeasuredLabel`) |
| COPY-641 | CFD Workbench can't open this file from here. It may be in a folder or on a drive that CFD Workbench can't use safely, such as a network, removable, linked or cloud-synced folder, or its name or path may be one CFD Workbench can't use. The file hasn't been changed. Copy the project to a local folder, give it a short plain name, and open it from there. — approved — Rulings 265, 266 (the Open failure sentence on Windows for DOC-UNSUPPORTED-PERSISTENCE, second line "Code: DOC-UNSUPPORTED-PERSISTENCE" stays; supersedes COPY-590 in the code, COPY-590 is left unchanged; carries DR-DS-5 ("cloud-synced") and DS-COPY-4; the store reports a location, a name or path, a linked file and an unsupported system under that one code, so the sentence names them all; text per Ruling 266; `Labels.OpenUnavailableWindows`) |
| COPY-642 | CFD Workbench can't open this file safely from this location. The file hasn't been changed. Copy the project to a local folder and open it from there. — approved — operator 2026-10-22 (WF, wave 2) (the same code off Windows, which fell through to the "or it is damaged" sentence of COPY-128; `Labels.OpenUnavailableOther`) |
| COPY-677 | CFD Workbench can't open projects on this system. The file hasn't been changed. — approved — Ruling 268; ST wave 3, DOC-UNSUPPORTED-PLATFORM; `Labels.OpenUnsupportedPlatform`. Save keeps approved COPY-31W. |
| COPY-678 | This path is a folder. Choose a project file inside it. The folder hasn't been changed. — approved — Ruling 268; ST wave 3, DOC-NOT-A-FILE on Open; `Labels.OpenNotAFile`. |
| COPY-679 | This path is a folder (DOC-NOT-A-FILE). Your changes are kept in this session. Use Save As to choose a project file name. — approved — Ruling 268; ST wave 3, DOC-NOT-A-FILE on Save; `Labels.SaveNotAFile`. |
| COPY-680 | The refused path is on drive {drive}. Choose a folder on a local NTFS drive. — approved — Ruling 268; ST wave 3, drive-specific remedy appended to approved COPY-641 / COPY-589 without changing their text; `Labels.DriveRemedy`. |
| COPY-643 | The file changed, or another program was using it, while CFD Workbench was reading it. CFD Workbench didn't change it. Try opening it again. — approved — operator 2026-10-22 (WF, wave 2) (DOC-CONFLICT on Open with the file still present, Ruling 261; Try again · Open another file…; `Labels.OpenChanged`, `OpenFailure.Changed`) |
| COPY-644 | The file isn't there any more. It may have been moved, renamed or deleted. The file hasn't been changed. — approved — operator 2026-10-22 (WF, wave 2) (DOC-CONFLICT on Open when the file system says the file is absent: the store reports a missing file as DOC-CONFLICT; Locate… · Open another file… as COPY-125; COPY-125 is unchanged; `Labels.OpenGone`) — superseded by COPY-125 — wave 3 plan, ST item 6 (WF review N4) |
| COPY-645 | CFD Workbench isn't allowed to read it. The file hasn't been changed. In File Explorer, right-click the file, choose Properties, then Security to check its permissions, or open another file. — approved — operator 2026-10-22 (WF, wave 2) (the access-denied Open sentence on Windows; macOS keeps COPY-126 ("in Finder"); `Labels.OpenAccessDeniedWindows`) |
| COPY-646 | CFD Workbench can't save to the My sections folder safely (it may be in a network, removable, linked or cloud-synced folder). Nothing was saved. — approved — operator 2026-10-22 (WF, wave 2) (the Save section dialog's DOC-UNSUPPORTED-PERSISTENCE error on Windows, where the section library saves; other systems keep "This system can't save to My sections safely. Nothing was saved."; `Labels.SectionSaveUnavailableWindows`) |
| COPY-440 | Can't save to OneDrive — the dialog title. Body (Ruling 146 (1), verbatim): "This folder is synced by OneDrive. CFD Workbench saves only to local folders, so a sync can't damage a save. Choose a folder outside OneDrive." — approved — Rulings 146 (1), 160 (1) (the Windows Save dialog after a pick in a OneDrive folder; `FolderRefusalDialog`, W-2 B2) |
| COPY-441 | Save is blocked — the dialog title. Body: "An earlier save of this project didn't finish (the app may have closed unexpectedly). Your saved file is unchanged." then the steps as an ordered list: "1. Close any other CFD Workbench window using this project." "2. Check the project shows your last saved work." "3. Use Save As to keep your current work in a different folder, or choose Clear unfinished save, then Save." then the stays-blocked sentence of COPY-591 — approved — Rulings 146 (2), 160, 253 (W2-Q3 c: step 3 reworded because the claim blocks every save in the folder, including a Save As there; shown when a save is refused because a claim file is in the folder), 259 (Q2: step 3 now names Clear unfinished save and the dialog has the Clear action; the stays-blocked sentence is COPY-591, not restated here) |
| COPY-442 | Choose another folder… — approved — Ruling 160 (1) (the primary button of the OneDrive and the check-failed dialogs; it reopens the picker at the default folder) |
| COPY-443 | Save As… — approved — Ruling 160 (the primary button of the "Save is blocked" dialog; it opens the picker) |
| COPY-444 | Clear unfinished save… — approved — Rulings 160, 259 (the third button of the "Save is blocked" dialog; it opens the confirm; built by wave 2 BS node A) |
| COPY-445 | Cancel — approved — Ruling 160 (the Cancel button of the same dialogs) |
| COPY-446 | Clear the unfinished save? — approved — Rulings 160, 259 (the confirm's title; built by wave 2 BS node A) |
| COPY-448 | Clear unfinished save — approved — Rulings 160, 259 (the confirm button; built by wave 2 BS node A) |
| COPY-449 | Can't clear it yet: another CFD Workbench window is still using this project. Close that window, then try again. Your saved file and your current work are unchanged. — approved — Rulings 160, 259 (Clear refused because a writer holds a leftover; built by wave 2 BS node A) |
| COPY-450 | Try again — approved — Rulings 160, 259 (the retry button after COPY-449 or COPY-455; built by wave 2 BS node A) |
| COPY-452 | Saving… — approved — Ruling 160 (the status shown while the blocked save is retried once after Clear; built by wave 2 BS node A) |
| COPY-455 | Couldn't clear the unfinished save (<code>). Your saved file and your current work are unchanged. — approved — Rulings 160, 259 (`<code>` is the store's code: DOC-CONFLICT for a foreign entry or a claim still present, DOC-IO for a delete that did not finish, or the code an open error maps to; built by wave 2 BS node A) |
| COPY-591 | This folder stays blocked until the unfinished save is cleared. — approved — Ruling 274; Ruling 259 (DS-COPY-5 of the design; replaces the stays-blocked sentence of COPY-441 in the "Save is blocked" dialog; step 3 reads "Use Save As to keep your current work in a different folder, or choose Clear unfinished save, then Save."; docs/design/windows-store-recovery.md section 5) |
| COPY-592 | (read-only: opened from OneDrive) — approved — Ruling 274; Ruling 259 (DS-COPY-1: the window title suffix after the title while a project opened from OneDrive is read-only; `Labels.ReadOnlyTitleSuffix`; wave 2 BS node B; docs/design/windows-store-recovery.md section 5) |
| COPY-593 | This project was opened from OneDrive, so it can't be saved there. Use Save As to save it in a local folder. — approved — Ruling 274; Ruling 259 (DS-COPY-2: the persistent notice row directly above the status strip, info kind, its own element, announced once, shown until a Save As makes the document local; `Labels.ReadOnlyNotice`; wave 2 BS node B) |
| COPY-594 | This file is in OneDrive but isn't on this PC yet. The file hasn't been changed and wasn't downloaded. In OneDrive, choose "Always keep on this device" for it, or copy it to a local folder, then open it again. — approved — Ruling 274; Rulings 259, 260, 261 (DS-COPY-3: the Open failure sentence for DOC-CLOUD-ONLY, only the refusal before any data handle exists, so "wasn't downloaded" is true; `Labels.OpenCloudOnly`, `OpenFailure.CloudOnly`; wave 2 BS node B; track WF owns the other open-refusal rows) |
| COPY-447 | This removes the files the unfinished save left in this folder (`.cfd-writer.claim` and any `.cfd-….tmp`). Your saved file and your current work are not touched. It works only if no other CFD Workbench window is using this project. — approved — Ruling 274 (wording refined from the measured inventory and confirmed by operator; Ruling 190: `WindowsStore_CrashInjection_LeftoverInventoryMeasured`: an unfinished save leaves `.cfd-writer.claim`, 0 bytes, and, when it stopped before the rename, one `.cfd-<operation>.tmp` holding the unwritten or full image; the project file keeps its last saved image; built as the Clear unfinished save confirm body, Ruling 160 (4), Ruling 259; wave 2 BS node A, `SaveBlockedDialog.ConfirmBody`) |
| COPY-454 | Couldn't check whether this folder is synced by OneDrive (<code>). Nothing was saved. Choose another folder. — approved — Ruling 160 (5) (`<code>` is `DOC-IO`) |
| COPY-457 | Can't check this folder — approved — Ruling 160 (5) (the check-failed dialog title) |
| COPY-647 | not in this build — approved — Ruling 268; investigation section-catalog-apply F1, DR-INV-2 a (the catalog row's state tag after the name, "<name> · <tag>", on a row with a reason; the row is muted (`ListBoxItem.disabled`, MutedBrush) and stays reachable; the detail line keeps the full reason; choosable rows keep their class tag; `Labels.CatalogTagNotInBuild`) — a GEN entry with a reason (COPY-190) |
| COPY-648 | pending — approved — Ruling 268; investigation section-catalog-apply F1, DR-INV-2 a (the catalog row's state tag after the name, "<name> · <tag>", on a row with a reason; the row is muted (`ListBoxItem.disabled`, MutedBrush) and stays reachable; the detail line keeps the full reason; choosable rows keep their class tag; `Labels.CatalogTagPending`) — a VEND entry pending admission (COPY-109) |
| COPY-649 | cite only — approved — Ruling 268; investigation section-catalog-apply F1, DR-INV-2 a (the catalog row's state tag after the name, "<name> · <tag>", on a row with a reason; the row is muted (`ListBoxItem.disabled`, MutedBrush) and stays reachable; the detail line keeps the full reason; choosable rows keep their class tag; `Labels.CatalogTagCiteOnly`) — a LINK entry (COPY-110) |
| COPY-650 | The preview couldn't be computed. Nothing changed. — approved — Ruling 268; investigation section-catalog-apply F2 (the catalog sheet's detail line and the status strip when the fit fails with a non-contract fault, code CAT-PREVIEW-FAULT; the sheet leaves “Fitting…” and Replace stays disabled; telemetry keeps catalog.preview INTERNAL-ERROR; `Labels.CatalogPreviewFault`) — a draft change during the fit uses COPY-426 (DSL-STALE) |
| COPY-651 | Fitting… Replace will follow. — approved — Ruling 268; investigation section-catalog-apply F2 (the catalog sheet's detail line after Enter on a choosable row while its fit runs; the apply runs when that row's preview lands, and is cleared, recorded catalog.apply dropped-fitting, when the fit is refused or the selection moves; Replace stays disabled; `Labels.CatalogFittingThenReplace`) |
| COPY-686 | Only `<station>` uses this section · the wing blends on `<basis>`'s spacing — approved — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C1 of `docs/design/cross-profile-abscissa.md` §8; persistent scope chip replacing the make-unique wording; appends ` + <other>'s anchors` when S\* carries another station's interior anchors per UX-3; `Labels.CompatibleScopeUnique`, `SectionStrip.UniqueScopeChip`) |
| COPY-687 | Blend: deviation `<mm>` mm, sampled (limit 0.010 mm), on `<basis>`'s spacing — approved — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C2 of `docs/design/cross-profile-abscissa.md` §8; Properties Section block row `sec:blend`, mm to 0.0001; reads `Blend: identical spacing` when the copy is the identity; `Labels.CompatibleBlendDeviationValue`, `Labels.CompatibleBlendIdenticalValue`) |
| COPY-688 | `<station>` deviates `<mm>` mm on the blend (sampled). — approved — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C3 of `docs/design/cross-profile-abscissa.md` §8; appended to the section-step strip report COPY-185/186/187 only when a copy's blend match changed; mm to 0.0001; `Labels.CompatibleStripClause`) |
| COPY-689 | Can't keep this change: the blend can be checked for `<limit>` spans and this needs `<needed>`. Delete a point first, or use the same section at both stations. Nothing changed. — approved — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C4 of `docs/design/cross-profile-abscissa.md` §8; CF span capacity refusal on the candidate check; emitted by `SectionEdits.CapacitySpanReason`) |
| COPY-690 | Can't keep this change: `<station>` would be `<mm>` mm from its drawn shape on the blend (limit 0.010 mm). Nothing changed. — approved — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C5 of `docs/design/cross-profile-abscissa.md` §8; CF over-limit surface residual refusal on the candidate check, with Show selecting the edited point; emitted by `SectionEdits.MatchOverLimitReason`) |
| COPY-691 | Can't keep this change: this makes `<leader>` the leading section; `<station>` would be `<mm>` mm from its drawn shape on the blend (limit 0.010 mm). Nothing changed. — approved — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C5 basis-change variant per UX-2 when the step promoted a new leading basis section; emitted by `SectionEdits.MatchOverLimitReason`) |
| COPY-692 | `<station>`: `<mm>` mm (limit 0.010 mm) — approved (reserved) — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C6 of `docs/design/cross-profile-abscissa.md` §8; reserved proposed copy for a future section-rebuild match popover, showing `<station>: over limit (<mm> mm, limit 0.010 mm)` when over limit; not emitted yet) |
| COPY-693 | Match checked on release. — approved (reserved) — Ruling 273; CF (wave 5, Rulings 73, 269; COPY-C7 of `docs/design/cross-profile-abscissa.md` §8 & UX-5; reserved proposed copy for live drag-release check cue; not emitted yet) |
| COPY-706 | No sweep defined yet. Choose Angles × speeds or Goal-state points to preview cases. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-1 of `docs/design/local-sweeps.md` §5.3; Experiment setup empty state; `Labels.SweepEmpty`) |
| COPY-707 | Experiment setup defines and previews cases only. Queue hands an immutable version to Run. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-2; Experiment setup footer note, XS-03; `Labels.SweepSetupFooterNote`) |
| COPY-708 | Duplicate value in `<field>`: `<value>`. Remove duplicates to enable Queue. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-3; Invalid input block, XS-01; `Labels.SweepDuplicateValue`) |
| COPY-709 | Invalid value in `<field>`: `<value>`. Enter finite numbers with valid units. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-4; Invalid input block, XS-01; `Labels.SweepInvalidValue`) |
| COPY-710 | Speed must be greater than 0. Invalid entry: `<value>`. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-5; Invalid speed block, ANA-INPUT-SPEED; `Labels.SweepSpeedNonPositive`) |
| COPY-711 | Case count `<n>` exceeds the local sweep limit (`<cap>`). Narrow the grid or split into two sweeps. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-6; Case-cap block, DR-SWP-3; `Labels.SweepCaseCapExceeded`) |
| COPY-712 | Preview out of date — `<what changed>`. Refresh preview before queueing. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-7; Post-preview Draft invalidation, XS-01; `Labels.SweepPreviewOutOfDate`) |
| COPY-713 | Estimated wall time: Not recorded — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-8; Preview before session timing exists, IO8; `Labels.SweepEstimatedWallNotRecorded`) |
| COPY-714 | Estimated storage: ≈ `<size>` (Inferred) · Document headroom: `<used>` / 32.0 MB — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-9; Preview storage budget, DR-SWP-2; `Labels.SweepEstimatedStorage`) |
| COPY-715 | Pinned to local · in-process (`<tier>`). Queued version v`<n>` is immutable. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-10; Queued banner, XS-03; `Labels.SweepQueuedBanner`) |
| COPY-716 | Running `<k>` of `<m>` · local · in-process — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-11; Run console & status strip, UX-21; `Labels.SweepRunningProgress`) |
| COPY-717 | Cancelled — `<k>` of `<m>` completed cases preserved; remaining cases stopped. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-12; Local Cancel banner, RUN-06; `Labels.SweepCancelledBanner`) |
| COPY-718 | Completed (`<k>` of `<m>`) — `<f>` failed case(s) shown as gaps. Select a gap to inspect or retry. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-13; Partial completion banner, ANA-08 / RUN-05; `Labels.SweepPartialCompletedBanner`) |
| COPY-719 | Failed (0 of `<m>`) — no case completed. Inspect case reasons below before retrying. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-14; All-failed banner, RUN-05; `Labels.SweepAllFailedBanner`) |
| COPY-720 | Gap — case failed (`<code>`): `<reason>`. No line is drawn across a gap. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-15; Chart gap annotation & table row, ANA-08 / RES-04; `Labels.SweepGapAnnotation`) |
| COPY-721 | Stopped before case `<k>`: document reached the 32.0 MB size limit (DOC-SIZE). Archive an older sweep or switch to Estimator. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-16; Size-cap stop, RUN-04 / Ruling 263; `Labels.SweepDocSizeStopped`) |
| COPY-722 | Cm about frame origin (root LE, c_ref = S/b, positive nose-up) — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-17; Cm chart subtitle, ANA-16 / DR-SWP-5; `Labels.SweepCmSubtitle`) |
| COPY-723 | Unavailable — estimator does not compute pitching moment — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-18; Cm chart on Estimator tier; `Labels.SweepCmUnavailableEstimator`) |
| COPY-724 | Unavailable — estimator computes induced drag only (no viscous profile drag) — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-19; Wing-only CD / L/D on Estimator tier; `Labels.SweepDragUnavailableEstimator`) |
| COPY-725 | No Goal state in this project yet — define one in Setup, or use Angles × speeds. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-20; Disabled Goal-state radio; `Labels.SweepNoGoalState`) |
| COPY-726 | Archived — definition and attempt history kept; unreachable strip data released for pruning at save. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-21; Archived sweep banner, DR-SWP-2; `Labels.SweepArchivedBanner`) |
| COPY-727 | Unavailable — pruned at save (archived sweep). Re-run in a new version to recompute. — approved — Ruling 273; SWP-BUILD (wave 6, Ruling 271; SWP-COPY-22; Tombstoned case cell, ADR-0011 §7; `Labels.SweepPrunedCaseCell`) |
| COPY-728 | Seed design — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-1 of `docs/design/setup-seeding.md` §5.3; Primary action on new project; `Labels.SetupSeedDesign`) |
| COPY-729 | Re-seed as r`<n>` — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-2; Primary action on edited project, SET-03; `Labels.SetupReseedAs`) |
| COPY-730 | Linked · `<preset>` — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-3; Status strip & Setup header while linked, GEO-04; `Labels.SetupLinkedStatus`) |
| COPY-731 | Direct parametric — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-4; Status strip & Setup header after first manual edit, GEO-04; `Labels.SetupDirectParametric`) |
| COPY-732 | Stated · Inferred · Defaulted — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-5; Per-field provenance legend; `Labels.SetupProvenanceLegend`) |
| COPY-733 | target `<name>` `<target>` · seeded `<value>` · `<delta>` % — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-6; Soft-target deviation badge, SET-01; `Labels.SetupTargetDeviation`) |
| COPY-734 | Preferred section `<pref>` (`<reason>`) · Using GEN fallback: `<gen>` — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-7; Preset section fallback disclosure, CAT-03 / DR-SET-4; `Labels.SetupSectionFallback`) |
| COPY-735 | Acknowledge `<n>` flagged assumption(s) to enable Seed — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-8; Flagged-field gate checkbox label, CAT-03 / SET-04; `Labels.SetupAcknowledgeFlagged`) |
| COPY-736 | Wakefoil uses the Surf preset with Flagged boat-wake speeds (no public wakefoil dataset). — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-9; Wakefoil to surf mapping disclosure, SET-04; `Labels.SetupWakefoilMappingNote`) |
| COPY-737 | Re-seeding appends Setup brief v`<k>` and Design revision r`<n>`. Earlier revisions r1–r`<n-1>` stay in history; existing runs become Historical. — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-10; Re-seed preview notice, SET-03; `Labels.SetupReseedNotice`) |
| COPY-738 | Seeded r`<n>` from `<preset>` (brief v`<k>`, goal v`<g>`). — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-11; Status strip receipt after Seed; `Labels.SetupSeedReceipt`) |
| COPY-739 | Goal state saved as v`<g>`. Geometry is unchanged. — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-12; Status strip receipt after Goal state edit, GOAL-03; `Labels.SetupGoalSavedReceipt`) |
| COPY-740 | edited by user — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-13; Constraint row provenance tag after edit, GOAL-01; `Labels.SetupEditedByUser`) |
| COPY-741 | Unavailable — polar data not computed for this section — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-14; Feasibility matrix cell needing section polar, CAT-03 / GOAL-02 / DR-SET-4; `Labels.SetupPolarUnavailable`) |
| COPY-742 | Front wing area `<S>` cm² is below GWA Race minimum 700 cm² (GWA Race Box v2022-02-01, 2022-02-01). — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-15; Class-rule DRC finding, CAT-04; `Labels.SetupGwaFrontAreaWarning`) |
| COPY-743 | Mast length `<m>` cm exceeds GWA Race maximum 115 cm (GWA Race Box v2022-02-01, 2022-02-01). — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-16; Class-rule DRC finding, CAT-04; `Labels.SetupGwaMastLengthWarning`) |
| COPY-744 | iQFOiL one-design benchmark: 900 cm² front · 255 cm² tail · shim −2°…+1° (iQFOiL 2025). — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-17; Class-rule benchmark card, CAT-04; `Labels.SetupIqfoilCard`) |
| COPY-745 | IKA Formula Kite tolerances: span ±2 mm · chord −1 mm · general ±0.4 mm · mass ±4 % (dimensional maxima Flagged). — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-18; Class-rule tolerance card, CAT-04; `Labels.SetupFormulaKiteCard`) |
| COPY-746 | Open class — no equipment box rules apply. — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-19; Open-class preset card, CAT-04; `Labels.SetupOpenClassCard`) |
| COPY-747 | Exclude finding… / Exclusion reason is required. — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-20; DRC exclusion dialog, A5.8; `Labels.SetupExcludeFinding`, `Labels.SetupExclusionReasonRequired`) |
| COPY-748 | Tip chord is held at the minimum `<min>` (max of 5 mm and 2 % of root chord). — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-21; Solver clamp notice, Ruling 93; `Labels.SetupTipClampNotice`) |
| COPY-749 | Weights must be finite and non-negative, with at least one weight above 0. — approved — Ruling 273; SET-BUILD (wave 6, Ruling 272; COPY-SET-22; Inline validation error on soft-target weights; `Labels.SetupWeightsInvalid`) |
| COPY-750 | Wing (STEP) — approved — Ruling 275; W8-EXP (Export Slice B format row when unlocked by `cad-open-measure.json`; `ExportCopy.FormatStep`; `COPY-481` stays active when gated) |
| COPY-751 | Wing (3DM) — approved — Ruling 275; W8-EXP (Export Slice B format row when unlocked by Rhino 8 `cad-open-measure.json`; `ExportCopy.FormatThreeDm`) |
| COPY-752 | STEP geometry / Closed shell / Untrimmed surfaces — approved — Ruling 275; W8-EXP (Export Slice B STEP variant legend and options; `ExportCopy.StepVariantLabel`, `ExportCopy.StepVariantClosed`, `ExportCopy.StepVariantUntrimmed`) |
| COPY-753 | Preparing the CAD surface… — approved — Ruling 275; W8-EXP (Export Slice B async build progress line and disabled button label; `ExportCopy.PreparingCad`) |
| COPY-754 | STEP verified by open-and-measure receipts (Fusion, FreeCAD CAM, Vectric). — approved — Ruling 275; W8-EXP (Gate status detail when all 3 STEP CAM receipts pass; `ExportCopy.CadGateVerifiedStep`) |
| COPY-755 | 3DM verified by Rhino 8 open-and-measure receipt. — approved — Ruling 275; W8-EXP (Gate status detail when Rhino 8 receipt passes; `ExportCopy.CadGateVerifiedThreeDm`) |
| COPY-756 | The CAD export failed self-verification, so nothing was written. — approved — Ruling 275; W8-EXP (In-dialog refusal when STEP/3DM self-verification fails; `ExportCopy.CadValidationFailed`) |
| COPY-757 | Largest A-vs-B skin deviation: `<dev>` mm (`<um>` µm), sampled against Placement.Surface. / Exported `<file>` · `<formatDetail>` · `<size>` MB · mm · largest measured deviation `<dev>` mm — approved — Ruling 275; W8-EXP (`ExportCopy.FidelityCad`, `ExportCopy.ExportedCad`) |
| COPY-766 | Set up a solver — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SETUP-4; View menu, AnalysisPanel link, and SolverSetupView header; `SolverSetupCopy.VerbTitle`) |
| COPY-767 | Solver setup — approved — Ruling 275; W8-SLV-UI (Ruling 69; Dock document tab title; `SolverSetupCopy.TabTitle`) |
| COPY-768 | Solver: not set up — approved — Ruling 275; W8-SLV-UI (Ruling 69; StatusStrip Solver item when not set up; `SolverSetupCopy.StripNotSetUp`) |
| COPY-769 | Solver: Ready — approved — Ruling 275; W8-SLV-UI (Ruling 69; StatusStrip Solver item when Ready; `SolverSetupCopy.StripReady`) |
| COPY-770 | Solver: not ready — approved — Ruling 275; W8-SLV-UI (Ruling 69; StatusStrip Solver item when a step or smoke check failed; `SolverSetupCopy.StripNotReady`) |
| COPY-771 | Solver: restart needed — approved — Ruling 275; W8-SLV-UI (Ruling 69; StatusStrip Solver item when Windows restart is pending; `SolverSetupCopy.StripRestartNeeded`) |
| COPY-772 | Solver: decide — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SEC-1 A; StatusStrip Solver item when an existing unverified install awaits choice; `SolverSetupCopy.StripDecide`) |
| COPY-773 | Solver: blocked — approved — Ruling 275; W8-SLV-UI (Ruling 69; StatusStrip Solver item when no supported route is available; `SolverSetupCopy.StripBlocked`) |
| COPY-774 | No solver is set up on this computer yet — approved — Ruling 275; W8-SLV-UI (Ruling 69; Survey route-selection heading; `SolverSetupCopy.RouteHeading`) |
| COPY-775 | Your designs and the quick analyses work without one. A solver is needed for full CFD runs. — approved — Ruling 275; W8-SLV-UI (Ruling 69; Survey route-selection lead; `SolverSetupCopy.RouteLead`) |
| COPY-776 | Recommended — approved — Ruling 275; W8-SLV-UI (Ruling 69; Recommended route badge; `SolverSetupCopy.RecommendedBadge`) |
| COPY-777 | Other options — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SETUP-1; Collapsed alternate routes disclosure header; `SolverSetupCopy.OtherOptionsHeading`) |
| COPY-778 | Use this route instead — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SETUP-1; Alternate route switch button; `SolverSetupCopy.SwitchRouteButton`) |
| COPY-779 | Start setup — approved — Ruling 275; W8-SLV-UI (Ruling 69; Route-selection primary button; `SolverSetupCopy.StartSetupButton`) |
| COPY-780 | Not now — approved — Ruling 275; W8-SLV-UI (Ruling 69; Defer/close setup secondary button; `SolverSetupCopy.NotNowButton`) |
| COPY-781 | Start this step — approved — Ruling 275; W8-SLV-UI (Ruling 69; Default step consent primary button; `SolverSetupCopy.StartStepButton`) |
| COPY-782 | I accept — start this step — approved — Ruling 275; W8-SLV-UI (Ruling 69; Terms-consent primary button; `SolverSetupCopy.AcceptAndStartButton`) |
| COPY-783 | Technical details — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SETUP-5; Collapsed exact command and pin disclosure header; `SolverSetupCopy.TechnicalDetailsHeading`) |
| COPY-784 | Copy details — approved — Ruling 275; W8-SLV-UI (Ruling 69; Copy technical details button; `SolverSetupCopy.CopyDetailsButton`) |
| COPY-785 | Copy a report — approved — Ruling 275; W8-SLV-UI (Ruling 69, A8.5; Zero-PII support report copy button; `SolverSetupCopy.CopyReportButton`) |
| COPY-786 | Report copied to clipboard without user names, paths, or keys. — approved — Ruling 275; W8-SLV-UI (Ruling 69, A8.5; Copy a report inline receipt; `SolverSetupCopy.ReportCopiedStatus`) |
| COPY-787 | Administrator approval required — approved — Ruling 275; W8-SLV-UI (Ruling 69; Step elevation badge; `SolverSetupCopy.NeedsAdminBadge`) |
| COPY-788 | No administrator approval — approved — Ruling 275; W8-SLV-UI (Ruling 69; Step non-elevated badge; `SolverSetupCopy.NoAdminBadge`) |
| COPY-789 | Restart required afterwards — approved — Ruling 275; W8-SLV-UI (Ruling 69; Step restart badge; `SolverSetupCopy.NeedsRestartBadge`) |
| COPY-790 | No restart — approved — Ruling 275; W8-SLV-UI (Ruling 69; Step no-restart badge; `SolverSetupCopy.NoRestartBadge`) |
| COPY-791 | Existing solver found, but it is not the tested build — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SEC-1 A; Existing unverified install heading; `SolverSetupCopy.ExistingUnverifiedHeading`) |
| COPY-792 | Install the tested build — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SEC-1 A; Recommended action on unverified install; `SolverSetupCopy.InstallTestedButton`) |
| COPY-793 | Use mine anyway — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SEC-1 A; User acceptance action on unverified install; `SolverSetupCopy.UseMineAnywayButton`) |
| COPY-794 | Your own copy stays where it is. The tested copy is checked file by file. — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SEC-1 A; Reassurance note on Install the tested build; `SolverSetupCopy.InstallTestedNote`) |
| COPY-795 | Restart needed — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SETUP-6; Needs-restart heading; `SolverSetupCopy.NeedsRestartHeading`) |
| COPY-796 | Save your work first. After the restart, CFD Workbench opens again and continues from the next step. Nothing is lost if you restart later. — retired — Ruling 346 (no RunOnce; the restart line is COPY-1222); was approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SETUP-6; Needs-restart body; `SolverSetupCopy.NeedsRestartBody`) |
| COPY-797 | I'll restart later — approved — Ruling 275, trimmed by Ruling 346 (no Restart now); W8-SLV-UI (Ruling 69, DR-SETUP-6; Needs-restart action buttons; `SolverSetupCopy.RestartLaterButton`) |
| COPY-798 | Check again / Try this step again — approved — Ruling 275; W8-SLV-UI (Ruling 69; Failure recovery buttons; `SolverSetupCopy.CheckAgainButton`, `SolverSetupCopy.TryStepAgainButton`) |
| COPY-799 | What happened / Next step / Last lines of output — approved — Ruling 275; W8-SLV-UI (Ruling 69; Failure card section labels; `SolverSetupCopy.CauseHeading`, `SolverSetupCopy.NextStepHeading`, `SolverSetupCopy.OutputExcerptHeading`) |
| COPY-800 | Ready / Back to my analysis / Done / Remove what setup installed… — approved — Ruling 275; W8-SLV-UI (Ruling 69, SETUP-08; Ready state heading and actions; `SolverSetupCopy.ReadyHeading`, `SolverSetupCopy.BackToAnalysisButton`, `SolverSetupCopy.DoneButton`, `SolverSetupCopy.RemoveInstalledButton`) |
| COPY-801 | Ask about this step / Explain this failure — approved — Ruling 275; W8-SLV-UI (Ruling 69, DR-SETUP-4; Optional assistant panel headings; `SolverSetupCopy.AssistantAskHeading`, `SolverSetupCopy.AssistantExplainHeading`) |
| COPY-802 | Explains steps and errors in plain words. It can be wrong. It cannot run anything or change your computer. — approved — Ruling 275; W8-SLV-UI (Ruling 69, AI-11; Assistant capability disclosure; `SolverSetupCopy.AssistantDisclosure`) |
| COPY-803 | No API key configured — every setup step, known error, and Copy a report work without it. — approved — Ruling 275; W8-SLV-UI (Ruling 69, AI-01; Offline no-key notice; `SolverSetupCopy.AssistantNoKeyNotice`) |
| COPY-804 | Setup works the same without the assistant: every step, every known error, and Copy a report. — approved — Ruling 275; W8-SLV-UI (Ruling 69, AI-01; Offline assistant reassurance; `SolverSetupCopy.AssistantOfflineNote`) |
| COPY-805 | Run read-only check / Status: Not set up / Status: Setting up / Status: Ready — approved — Ruling 275; W8-SLV-UI (Ruling 69; Header read-only survey button and derived status labels; `SolverSetupCopy.RefreshSurveyButton`, `SolverSetupCopy.HeaderNotSetUp`, `SolverSetupCopy.HeaderSettingUp`, `SolverSetupCopy.HeaderReady`) |
| COPY-806 | Setup — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail slot 1 label; `ActivityRail.axaml`) |
| COPY-807 | CAD — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail slot 2 label; `ActivityRail.axaml`) |
| COPY-808 | Analysis — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail slot 3 label; `ActivityRail.axaml`) |
| COPY-809 | Experiment — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail slot 4 label; `ActivityRail.axaml`) |
| COPY-810 | Run — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail slot 5 label and View menu command; `ActivityRail.axaml`, `CommandTable.cs`) |
| COPY-811 | Results — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail slot 6 label and View menu command; `ActivityRail.axaml`, `CommandTable.cs`) |
| COPY-812 | Export — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail slot 7 action label; `ActivityRail.axaml`) |
| COPY-813 | Solver / Not set up / Ready — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail footer Solver setup button and derived status badge; `ActivityRail.axaml`, `ShellHost.cs`) |
| COPY-814 | Seeded / No brief / Start / r`<n>` / None / Historical / Current — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail live derived readiness badges for Setup, CAD, Analysis, and Experiment; `ShellHost.cs`) |
| COPY-815 | `<admitted>` of `<total>` / `<n>` runs / Ready / Not ready — approved — Ruling 276; W10-RAIL-UI (7-Area Left Activity Rail live derived readiness badges for Run and Results; `ShellHost.cs`) |
| COPY-816 | CFD Run Pipeline — approved — Ruling 276; W10-RAIL-UI (Area 5 RunWorkspaceView heading; `RunCopy.WorkspaceTitle`) |
| COPY-817 | Run queue & history — approved — Ruling 276; W10-RAIL-UI (Area 5 RunWorkspaceView queue heading; `RunCopy.QueueHeading`) |
| COPY-818 | No CFD runs recorded yet. Queue a case from Experiment or run a sample when a solver is ready. — approved — Ruling 276; W10-RAIL-UI (Area 5 RunWorkspaceView empty-queue notice; `RunCopy.EmptyQueueNote`) |
| COPY-819 | Pipeline status — approved — Ruling 276; W10-RAIL-UI; updated W12-C (R2-26: split 7-step happy-path stepper + semantic terminal badge; `RunCopy.PipelineHeading`) |
| COPY-820 | Mesh quality gate — approved — Ruling 276; W10-RAIL-UI; sanitized W12-D (R2-15: stripped internal DR IDs; `RunCopy.MeshGateHeading`) |
| COPY-821 | Residuals & force coefficients — approved — Ruling 276; W10-RAIL-UI; sanitized W12-D (R2-15: stripped internal DR ID; `RunCopy.ResidualsHeading`) |
| COPY-822 | Failure diagnostics & case diff (offline) — approved — Ruling 276; W10-RAIL-UI (Area 5 RunWorkspaceView offline AI-01/AI-11 card heading; `RunCopy.OfflineAssistantHeading`) |
| COPY-823 | No API key configured — deterministic offline diagnostics and typed case-diff validation work without network calls. — approved — Ruling 276; W10-RAIL-UI (Area 5 offline no-key reassurance; `RunCopy.OfflineNoKeyNotice`) |
| COPY-824 | Run — approved — Ruling 276; W10-RAIL-UI (Area 5 Run action button; `RunCopy.RunButton`) |
| COPY-825 | Cancel — approved — Ruling 276; W10-RAIL-UI (Area 5 Cancel action button; `RunCopy.CancelButton`) |
| COPY-826 | Retry sample — approved — Ruling 276; W10-RAIL-UI (Area 5 Retry sample action button; `RunCopy.RetrySampleButton`) |
| COPY-827 | Set up a solver — approved — Ruling 276; W10-RAIL-UI (Area 5 jump to Guided Solver Setup; `RunCopy.SetUpSolverButton`) |
| COPY-828 | Explain this failure — approved — Ruling 276; W10-RAIL-UI (Area 5 offline deterministic failure explainer action; `RunCopy.ExplainFailureButton`) |
| COPY-829 | Preview case diff — approved — Ruling 276; W10-RAIL-UI (Area 5 offline typed case-diff validator action; `RunCopy.PreviewCaseDiffButton`) |
| COPY-830 | Solver: Ready / Solver: Not ready — approved — Ruling 276; W10-RAIL-UI (Area 5 header solver readiness badge; `RunCopy.SolverReadyBadge`, `RunCopy.SolverNotReadyBadge`) |
| COPY-831 | Mesh screen only — not the y+ gate (awaiting stationary field). — approved — Ruling 276; W10-RAIL-UI (Area 5 DR-F2-3 pre-stationary screen-only notice; `RunCopy.ScreenOnlyNotice`) |
| COPY-832 | Select a CFD run from the queue to inspect its state, mesh gate, and residuals. — approved — Ruling 276; W10-RAIL-UI (Area 5 unselected-run prompt; `RunCopy.NoRunSelectedNote`) |
| COPY-833 | Field Results & Candidate Ladder — approved — Ruling 276; W10-RAIL-UI; disambiguated W12-D (R2-12; `ResultsCopy.WorkspaceTitle`) |
| COPY-834 | Sample — approved — Ruling 276; W10-RAIL-UI (Area 6 sample picker label; `ResultsCopy.SamplePickerLabel`) |
| COPY-835 | No completed or harvested samples yet. Evaluate in Analysis, Sweeps, or Run to inspect fields. — approved — Ruling 276; W10-RAIL-UI (Area 6 empty-samples notice; `ResultsCopy.EmptySamplesNote`) |
| COPY-836 | Surface Cp — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle; `ResultsCopy.LayerSurfaceCp`) |
| COPY-837 | Surface Cf — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle; `ResultsCopy.LayerSurfaceCf`) |
| COPY-838 | Velocity slice — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle; `ResultsCopy.LayerSliceVelocity`) |
| COPY-839 | 3D streamlines — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle; `ResultsCopy.LayerStreamlines`) |
| COPY-840 | Turbulent kinetic energy — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle; `ResultsCopy.LayerTke`) |
| COPY-841 | Force vectors — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle; `ResultsCopy.LayerForceVectors`) |
| COPY-842 | Spanwise loading — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle; `ResultsCopy.LayerSpanwiseLoading`) |
| COPY-843 | Vortex-core candidates — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle for Q/lambda2, never separation; `ResultsCopy.LayerVortexCore`) |
| COPY-844 | Separation — approved — Ruling 276; W10-RAIL-UI (Area 6 manifest layer toggle strictly gated on wall tau_w; `ResultsCopy.LayerSeparation`) |
| COPY-845 | Pathlines — approved — Ruling 276; W10-RAIL-UI (Area 6 transient-only manifest layer toggle; `ResultsCopy.LayerPathlines`) |
| COPY-846 | Provenance — approved — Ruling 276; W10-RAIL-UI; sanitized W12-D (R2-15: stripped internal field count; `ResultsCopy.ProvenanceHeading`) |
| COPY-847 | Linked table twin — approved — Ruling 276; W10-RAIL-UI (Area 6 linked table twin toggle and heading; `ResultsCopy.TableTwinToggle`) |
| COPY-848 | instantaneous integral curves of the mean field (steady RANS) · affordance, not fluid motion — approved — Ruling 276; W10-RAIL-UI (Area 6 VIZ steady-RANS streamline basis disclosure; `FieldEvidenceManifest.StreamlinesSteadyRansLabel`) |
| COPY-849 | modeled turbulent kinetic energy, m²/s², model, mean-flow basis — approved — Ruling 276; W10-RAIL-UI (Area 6 VIZ turbulent kinetic energy basis disclosure; `FieldEvidenceManifest.TurbulentKineticEnergyLabel`) |
| COPY-850 | vortex-core candidates at threshold `<t>` — approved — Ruling 276; W10-RAIL-UI (Area 6 VIZ Q/lambda2 vortex-core candidate label, never separation; `FieldEvidenceManifest.FormatVortexCoreLabel`) |
| COPY-851 | No supported criterion in this sample — approved — Ruling 276; W10-RAIL-UI (Area 6 VIZ wall tau_w separation refusal string and offline AI-10 answer; `FieldEvidenceManifest.SeparationUnavailableReason`) |
| COPY-852 | Unavailable — steady RANS has no physical-time pathlines — approved — Ruling 276; W10-RAIL-UI (Area 6 VIZ steady-RANS pathlines unavailable string; `FieldEvidenceManifest.PathlinesSteadyUnavailable`) |
| COPY-853 | Parametric sweep — sequence over admitted samples — approved — Ruling 276; W10-RAIL-UI (Area 6 Replay fixed series banner; `ReplaySequence.SeriesBanner`, `ResultsCopy.ReplayHeading`) |
| COPY-854 | Play / Hold / Step back / Step forward / Hold speed / Hold angle — approved — Ruling 276; W10-RAIL-UI (Area 6 Replay discrete frame controls; `ResultsCopy.PlayButton`, `ResultsCopy.HoldButton`, `ResultsCopy.StepBackButton`, `ResultsCopy.StepForwardButton`) |
| COPY-855 | Lock range / Range locked — series scale / Range unlocked — per-sample scale — approved — Ruling 276; W10-RAIL-UI (Area 6 Replay range lock toggle and explicit unlock label; `ResultsCopy.LockRangeToggle`, `ReplaySequence.RangeLockedLabel`, `ReplaySequence.RangeUnlockedLabel`) |
| COPY-856 | Difference flood (zero-pinned vik) — approved — Ruling 276; W10-RAIL-UI (Area 6 DifferenceFlood panel heading; `ResultsCopy.DifferenceHeading`) |
| COPY-857 | Compute difference / Unavailable — mesh differs — approved — Ruling 276; W10-RAIL-UI (Area 6 DifferenceFlood action and mesh-hash mismatch guard; `ResultsCopy.ComputeDifferenceButton`, `DifferenceFlood.MeshDiffersReason`) |
| COPY-858 | Candidate ladder — approved — Ruling 276; W10-RAIL-UI; sanitized W12-D (R2-15: stripped internal COMMIT-01 ID; `ResultsCopy.CandidateLadderHeading`) |
| COPY-859 | Accept as draft — approved — Ruling 276; W10-RAIL-UI (Area 6 COMMIT-01 candidate handoff opening typed CAD draft without mutating accepted geometry; `ResultsCopy.AcceptAsDraftButton`) |
| COPY-860 | Rebase — approved — Ruling 276; W10-RAIL-UI (Area 6 base-revision-moved rebase action; `ResultsCopy.RebaseDraftButton`) |
| COPY-861 | Open in ParaView — approved — Ruling 276; W10-RAIL-UI (Area 6 process-only ParaView handoff action; `ResultsCopy.OpenParaViewButton`) |
| COPY-862 | Ask about this result (offline) — approved — Ruling 276; W10-RAIL-UI (Area 6 offline AI-10 result query heading; `ResultsCopy.AskResultHeading`) |
| COPY-863 | Ask — approved — Ruling 276; W10-RAIL-UI (Area 6 offline AI-10 submit action; `ResultsCopy.AskResultButton`) |
| COPY-864 | ParaView 5.12+ not found — surface floods and forces remain; slices, streamlines and isosurfaces need ParaView (BSD-3) · Open in ParaView disabled — approved — Ruling 276; W10-RAIL-UI (Area 6 UX-06 honest ParaView absence string; `Labels.ParaViewNotFound`) |
| COPY-865 | Accept disabled — base revision moved (`<hash12>`). Use Rebase to preview over the current revision. — approved — Ruling 276; W10-RAIL-UI (Area 6 RES-05 base-revision drift refusal copy; `CandidateLadder.FormatBaseMovedReason`) |
| COPY-866 | Settings / Settings… — approved — Ruling 278; W11-DESKTOP-AI (ActivityRail footer button & CommandTable `view.settings`; `AssistantCopy.SettingsTitle`, `AssistantCopy.SettingsCommandTitle`) |
| COPY-867 | Key set / No key / Eval needed — approved — Ruling 278; W11-DESKTOP-AI (ActivityRail Settings footer derived status badges; `AssistantCopy.BadgeKeySet`, `AssistantCopy.BadgeNoKey`, `AssistantCopy.BadgeEvalNeeded`) |
| COPY-868 | Assistant settings (BYOK) — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` window title & heading; `AssistantCopy.SettingsDialogTitle`) |
| COPY-869 | API key (OS credential store) — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` credential section heading; `AssistantCopy.CredentialSectionHeading`) |
| COPY-870 | Key saved in OS credential store (Windows Credential Manager DPAPI / macOS Keychain). Never written to files, logs, exports, or environment variables. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` saved-key reassurance; `AssistantCopy.KeySavedNotice`) |
| COPY-871 | No API key configured — every design, analysis, solver setup, run, results, and export tool works without it. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` & `AssistantPromptBar` no-key notice; `AssistantCopy.NoKeyNotice`) |
| COPY-872 | Configure key — approved — Ruling 278; W11-DESKTOP-AI (Cross-area no-key wayfinder action button; `AssistantCopy.ConfigureKeyButton`) |
| COPY-873 | Save key / Remove key — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` credential write/delete buttons; `AssistantCopy.SaveKeyButton`, `AssistantCopy.RemoveKeyButton`) |
| COPY-874 | Key removed. New assistant calls are stopped immediately without restarting. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` immediate key-removal receipt; `AssistantCopy.KeyRemovedReceipt`) |
| COPY-875 | Enter an API key before saving. / API key exceeds the 2560-byte OS credential store limit. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` credential input checks; `AssistantCopy.KeyEmptyError`, `AssistantCopy.KeyTooLargeError`) |
| COPY-876 | OS credential store is unavailable on this platform. Keys are never stored in files or environment variables. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` fail-closed OS error; `AssistantCopy.CredentialStoreUnsupported`) |
| COPY-877 | Provider & endpoint — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` endpoint section heading; `AssistantCopy.ProviderSectionHeading`) |
| COPY-878 | Anthropic (/v1/messages) / OpenAI-compatible (/v1/chat/completions) — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` provider presets; `AssistantCopy.ProviderAnthropic`, `AssistantCopy.ProviderOpenAiCompatible`) |
| COPY-879 | Endpoint URL (single HTTPS endpoint; HTTP allowed for exact localhost / 127.0.0.1 / ::1 only) — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` endpoint field label; `AssistantCopy.EndpointUrlLabel`) |
| COPY-880 | Endpoint refused: use HTTPS (or exact localhost / 127.0.0.1 / ::1) with no userinfo or lookalike host. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` endpoint check error; `AssistantCopy.EndpointInvalidError`) |
| COPY-881 | Model identifier — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` model id field label; `AssistantCopy.ModelIdLabel`) |
| COPY-882 | Caps & timeout — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` caps section heading; `AssistantCopy.CapsSectionHeading`) |
| COPY-883 | Max output tokens per request (128–32768) / Daily UTC request cap (1–500) / Request timeout in seconds (5–360) — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` cap field labels; `AssistantCopy.PerRequestCapLabel`, `AssistantCopy.DailyCapLabel`, `AssistantCopy.TimeoutLabel`) |
| COPY-884 | Used today (UTC): `<used>` of `<cap>` requests — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` daily cap status; `AssistantCopy.DailyUsageSummary`) |
| COPY-885 | Daily UTC request cap reached (`<used>` of `<cap>`). Raise the cap in Settings or wait for the next UTC day. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantService` & UI daily cap refusal; `AssistantCopy.DailyCapReached`) |
| COPY-886 | Model evaluation (9 active items; physical-fidelity reserved in v1) — approved — Ruling 278; W11-DESKTOP-AI; sanitized W12-D (R2-15: stripped internal spec ID; `AssistantSettingsDialog` eval section heading; `AssistantCopy.EvalSectionHeading`) |
| COPY-887 | Unevaluated on this model — approved — Ruling 278; W11-DESKTOP-AI (Exact AI-06 lockout banner & badge; `AssistantCopy.UnevaluatedOnThisModel`) |
| COPY-888 | Proposals are disabled until the 9-item evaluation suite passes on this provider, endpoint, model, and threshold version (`<ver>`). Saved geometry identities are unchanged. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` AI-06 explanation; `AssistantCopy.UnevaluatedDetail`) |
| COPY-889 | Evaluation passed on `<model>` (`<date>`, thresholds v`<ver>`). Proposals enabled. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` passed eval status; `AssistantCopy.EvalPassedStatus`) |
| COPY-890 | Evaluation failed — below threshold on: `<items>`. Proposals remain disabled. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` failed eval status; `AssistantCopy.EvalFailedStatus`) |
| COPY-891 | Run 9-item evaluation / Open Settings — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` eval trigger & `AssistantPromptBar` jump; `AssistantCopy.RunEvalButton`, `AssistantCopy.OpenSettingsButton`) |
| COPY-892 | Reserved (v1) — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` item 10 physical-fidelity status; `AssistantCopy.EvalItemReserved`) |
| COPY-893 | Local assistant audit log — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` audit ledger heading; `AssistantCopy.AuditSectionHeading`) |
| COPY-894 | No assistant requests recorded yet. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantSettingsDialog` empty audit notice; `AssistantCopy.AuditEmptyNotice`) |
| COPY-895 | Not recorded — approved — Ruling 278; W11-DESKTOP-AI (Explicit fallback for missing token usage or duration; `AssistantCopy.NotRecorded`) |
| COPY-896 | Review redacted payload before sending — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` step 1 heading; `AssistantCopy.ConsentStepHeading`) |
| COPY-897 | Endpoint: `<origin>` · Model: `<model>` · Payload: `<bytes>` UTF-8 B · SHA-256: `<hash12>` — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` wire identity summary; `AssistantCopy.ConsentWireSummary`) |
| COPY-898 | Redacted: `<paths>` paths · `<users>` user names · `<hosts>` hostnames · `<drc>` DRC attributions · `<secrets>` secrets — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` redaction summary; `AssistantCopy.RedactionSummaryLine`) |
| COPY-899 | One or more excerpts exceeded the 4,096-byte cap and were truncated with a visible marker. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` truncation warning; `AssistantCopy.TruncationNotice`) |
| COPY-900 | Send to model / Cancel — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` step 1 consent actions; `AssistantCopy.SendToModelButton`, `AssistantCopy.CancelConsentButton`) |
| COPY-901 | Review checked proposal — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` step 2 heading; `AssistantCopy.ProposalStepHeading`) |
| COPY-902 | Stated / Inferred / Defaulted — approved — Ruling 278; W11-DESKTOP-AI (Per-field provenance tags in proposal diff table; `AssistantCopy.ProvenanceStated`, `AssistantCopy.ProvenanceInferred`, `AssistantCopy.ProvenanceDefaulted`) |
| COPY-903 | Accept / Discard / Refresh over current revision — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` step 2 actions; `AssistantCopy.AcceptProposalButton`, `AssistantCopy.DiscardProposalButton`, `AssistantCopy.RefreshBaseButton`) |
| COPY-904 | Accept disabled — base design revision moved since preview. Refresh over the current revision before accepting. — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` base-drift guard; `AssistantCopy.BaseRevisionDriftNotice`) |
| COPY-905 | Proposal refused by deterministic validator: `<reason>` — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` refusal banner; `AssistantCopy.ProposalRefusedBanner`) |
| COPY-906 | Response withheld: `<reason>` — approved — Ruling 278; W11-DESKTOP-AI (`AssistantConsentPreviewDialog` withhold banner; `AssistantCopy.ResponseWithheldBanner`) |
| COPY-907 | Describe a change to the shape — approved — Ruling 278; W11-DESKTOP-AI (Area 2 CAD `AssistantPromptBar` fixed entry title, A5.12, AI-07; `AssistantCopy.CadEntryTitle`) |
| COPY-908 | Ask about this calculation — approved — Ruling 278; W11-DESKTOP-AI (Area 3 Analysis trigger & dialog heading, A5.12, AI-08; `AssistantCopy.AnalysisEntryTitle`) |
| COPY-909 | Run deterministic recomputation — approved — Ruling 278; W11-DESKTOP-AI (Area 3 Analysis what-if action button, AI-03/AI-08; `AssistantCopy.WhatIfRecomputeButton`) |
| COPY-910 | Describe the experiment — approved — Ruling 278; W11-DESKTOP-AI (Area 4 Experiment `AssistantPromptBar` fixed entry title, A5.12, AI-09; `AssistantCopy.ExperimentEntryTitle`) |
| COPY-911 | Open repaired draft — approved — Ruling 278; W11-DESKTOP-AI (Area 5 Run jump chip to Experiment setup for accepted `case-diff` draft, AI-05; `AssistantCopy.OpenRepairedDraftChip`) |
| COPY-912 | Explain with assistant (BYOK) — approved — Ruling 278; W11-DESKTOP-AI (Area 5 Run live BYOK failure-explain action beside offline diagnostics, AI-05; `AssistantCopy.RunExplainLiveButton`) |
| COPY-913 | No assistant action here. — approved — Ruling 278; W11-DESKTOP-AI (Area 7 `ExportDialog` explicit read-only notice below `SafetyLine`, A5.12; `AssistantCopy.ExportNoAssistantNote`) |
| COPY-914 | Assistant request failed (`<errorKind>`): `<detail>`. Manual workflow is unaffected. — approved — Ruling 278; W11-DESKTOP-AI (Cross-area transport error notice, AI-01; `AssistantCopy.TransportErrorNotice`) |
| COPY-915 | Bundled knowledge corpus unavailable (integrity check failed). — approved — Ruling 278; W11-DESKTOP-AI (`KnowledgeRetriever` fail-closed status, A8.5; `AssistantCopy.KnowledgeUnavailableNotice`) |
| COPY-916 | CFDW Hydrofoil — approved — operator 2026-11-27; section catalog family group heading for project-owned `cfdw-cst/1` sections (`Labels.CatalogFamilyHydrofoil`, `docs/design/section-catalog-expansion.md`) |
| COPY-917 | Import .dat to My sections… — approved — operator 2026-11-27; `CatalogDialog` footer button shown when a disabled `VEND` or `LINK` row is selected (`Labels.CatalogImportDatButton`, `docs/design/section-catalog-expansion.md`) |
| COPY-918 | Imported “`<name>`” to My sections. Select Replace to apply it. — approved — operator 2026-11-27; `CatalogDialog` detail line confirmation after user `.dat` import succeeds (`Labels.CatalogImportSuccess`, `docs/design/section-catalog-expansion.md`) |
| COPY-919 | The .dat file couldn't be read. Nothing was saved. — approved — operator 2026-11-27; `CatalogDialog` detail line on unreadable user `.dat` (`Labels.CatalogImportReadError`, `docs/design/section-catalog-expansion.md`) |
| COPY-920 | Import cancelled. Nothing was saved. — approved — operator 2026-11-27; `CatalogDialog` detail line when user cancels `.dat` file picker (`Labels.CatalogImportCancelled`, `docs/design/section-catalog-expansion.md`) |
| COPY-921 | Unavailable — section fit residual `<value>` c exceeds the limit 6.5 × 10⁻⁴ c — approved — operator 2026-11-27; supersedes `COPY-321` limit (`3.6 × 10⁻⁴ c` → `6.5 × 10⁻⁴ c`) to match `NeuralFoilPolarSource.MaxCstResidual = 0.00065` across all 77 catalog sections (`Labels.CstOverLimit`, `Labels.ReasonTexts["ANA-POLAR-NONCOMPUTABLE"]`, `docs/design/section-catalog-expansion.md`) |
| COPY-922 | The file isn't a supported Selig or Lednicer .dat section (max 1 MiB). Nothing was saved. — approved — operator 2026-11-27; `CatalogDialog` detail line on invalid or oversized user `.dat` (`Labels.CatalogImportInvalidDat`, `docs/design/section-catalog-expansion.md`) |
| COPY-923 | Couldn't save the imported section to My sections. Nothing was saved. — approved — operator 2026-11-27; `CatalogDialog` detail line fallback when library persistence refuses an imported `.dat` (`Labels.CatalogImportSaveError`, `docs/design/section-catalog-expansion.md`) |
| COPY-924 | New AI-guided design — approved — operator 2026-11-27 (`NB-COPY-01`; Start card, `File` menu, Command Palette entry; `NotebookCopy.EntryTitle`, `docs/specs/ai-guided-design-notebook.md`) |
| COPY-925 | Describe the foil you want to design, how you ride it, and any reference foil concepts to reason over. — approved — operator 2026-11-27 (`NB-COPY-02`; Empty notebook composer prompt & teaching copy; `NotebookCopy.EmptyPromptGuide`) |
| COPY-926 | Unit check: "`<raw>`" (`<converted>`) is outside hydrofoil wing spans (350–2,200 mm). Did you mean `<suggested>`? — approved — operator 2026-11-27 (`NB-COPY-03`; Deterministic `FoilReqValidator` anomaly alert; `NotebookCopy.UnitSanityAlert`) |
| COPY-927 | Reference traits are conceptual only (Inferred / Flagged from public specs) — no proprietary geometry is copied. — approved — operator 2026-11-27 (`NB-COPY-04`; Reference-foil disclosure chip, `COMMIT-02`; `NotebookCopy.ReferenceDisclosure`) |
| COPY-928 | Suggested default — approved — operator 2026-11-27 (`NB-COPY-05`; Grill-me default option pill, `LAB-01` compliant; `NotebookCopy.SuggestedDefaultPill`) |
| COPY-929 | Local calculation (VLM + strip · NeuralFoil 0.3.2 XFOIL-class surrogate · PanelMethod 200p) — computed, not tank-measured. Ventilation not modelled. — approved — operator 2026-11-27 (`NB-COPY-06`; Artifacts pane honesty & provenance strip, `A5.3`/`A5.4`; `NotebookCopy.ArtifactsProvenanceStrip`) |
| COPY-930 | Open in CAD Mode → — approved — operator 2026-11-27 (`NB-COPY-07`; Sticky candidate handoff button; `NotebookCopy.OpenInCadButton`) |
| COPY-931 | Generate a geometry-checked 3D candidate first to open in CAD Mode. — approved — operator 2026-11-27 (`NB-COPY-08`; Accessible inline disabled explanation when no checked candidate exists; `NotebookCopy.OpenInCadDisabledReason`) |
| COPY-932 | Opens candidate `<vN>` as Design revision r`<M>` in Area 2 CAD. Your notebook transcript and FoilReq stay saved in project history. — approved — operator 2026-11-27 (`NB-COPY-09`; CAD handoff confirmation dialog body; `NotebookCopy.CadHandoffConfirmBody`) |
| COPY-933 | No API key configured — AI-guided design needs a BYOK key. Manual Setup, CAD, and local Analysis work offline without one. — approved — operator 2026-11-27 (`NB-COPY-10`; No-key state banner, `AI-01`; `NotebookCopy.NoKeyBanner`) |
| COPY-934 | Response withheld — cited a number that is not in the local solver output, or made a claim the app cannot support. — proposed — reworded for FR-020 by W4 track E, 2026-12-09, from the text the operator approved 2026-11-27 (`NB-COPY-11`; `AI-03`/`LAB-01` refusal banner; `NotebookCopy.ResponseWithheldBanner`) |
| COPY-935 | Tip — approved — operator 2026-11-27 (`RTIP-COPY-01`; Area 2 CAD Structure B Property Grid group heading; `TipCopy.GroupHeading`, `docs/specs/rounded-wing-tips.md`) |
| COPY-936 | Free / Vertical (G1) — approved — operator 2026-11-27 (`RTIP-COPY-02`; Rail tip tangent inline picker options; `TipCopy.TangentFree`, `TipCopy.TangentVertical`) |
| COPY-937 | LE tip radius / TE tip radius — approved — operator 2026-11-27 (`RTIP-COPY-03`; Planform tip radius Property Grid row labels (`mm`); `TipCopy.LeRadiusLabel`, `TipCopy.TeRadiusLabel`) |
| COPY-938 | Tip radius `<req>` mm exceeds feasible envelope (max `<max>` mm at current tip chord and span). Use `<max>` mm — approved — operator 2026-11-27 (`RTIP-COPY-04`; `DSL-TIP-RADIUS-BOUNDS` DR-CELL-3 refusal + click-to-repair link; `TipCopy.RadiusOutOfBounds`) |
| COPY-939 | Vertical tip tangent requires a nonzero handle length along the tip edge. — approved — operator 2026-11-27 (`RTIP-COPY-05`; `DSL-LOCK` cusp/inverted handle refusal; `TipCopy.VerticalHandleRequired`) |
| COPY-940 | 3D tip cap / Flat (open) / Rounded / Cap ratio — approved — operator 2026-11-27 (`RTIP-COPY-06`; 3D tip cap inline picker & ratio row (`1.00 = semicircular`); `TipCopy.CapLabel`, `TipCopy.CapFlat`, `TipCopy.CapRounded`, `TipCopy.CapRatioLabel`) |
| COPY-941 | 3D rounded tip cap is geometric fairing only; tip-vortex roll-up and cap drag are not modelled in VLM/strip. — approved — operator 2026-11-27 (`RTIP-COPY-07`; Area 3 Analysis provenance disclosure for `tip rounded`; `TipCopy.AnalysisCapNotModelled`) |
| COPY-942 | Projected loft span: `<proj>` mm · Overall span (with cap): `<overall>` mm — approved — operator 2026-11-27 (`RTIP-COPY-08`; Dual span disclosure when `tip rounded` is active; `TipCopy.DualSpanDisclosure`) |
| COPY-943 | Offline self-test only: the validators passed their own fixtures. Run the live evaluation to enable proposals. — proposed — investigation notebook-schema-refusal P3, 2026-11-30 (`AssistantSettingsDialog` feedback after an offline eval run; `AssistantCopy.OfflineSelfTestNotice`) |
| COPY-944 | Save an API key before running the live evaluation. — proposed — investigation notebook-schema-refusal P3, 2026-11-30 (`AssistantSettingsDialog` live eval with no key; `AssistantCopy.LiveEvaluationNeedsKeyNotice`) |
| COPY-945 | The evaluation sends `<n>` requests to your model, billed to your API key. Only a passing live evaluation enables proposals. — proposed — investigation notebook-schema-refusal P3, 2026-11-30 (`AssistantSettingsDialog` eval section, shown before the run; `<n>` = `AssistantEvalSuite.LiveRequestCount`; `AssistantCopy.LiveEvaluationCostNote`) |
| COPY-946 | Corner shape · Sharp · Rounded corners · Round tip — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-01; Tip group picker label and options; `TipCopy.CornerShapeLabel`, `TipCopy.ShapeSharp`, `TipCopy.ShapeRounded`, `TipCopy.ShapeRound`) |
| COPY-947 | LE corner radius · TE corner radius · Corner chord · Flat tip edge — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-02; Tip group row labels (`mm`, 0.01 mm); `TipCopy.LeCornerLabel`, `TipCopy.TeCornerLabel`, `TipCopy.CornerChordLabel`, `TipCopy.FlatLabel`) |
| COPY-948 | Tightest radius in the smooth (G2) blend. A circular fillet of the same radius would be slightly shorter. 0 = sharp. — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-03; corner radius row help; `TipCopy.CornerRadiusHelp`) |
| COPY-949 | A `<r>` mm radius leaves less than `<min>` mm of flat tip edge (the minimum tip chord). Largest that fits: `<max>` mm. + link Use `<max>` mm — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-04; `DSL-TIP-CORNER-BOUNDS` row error rail and DR-CELL-3 repair link; Core's refusal reason) |
| COPY-950 | A `<r>` mm radius needs more of the edge than its last control point allows. Largest that fits: `<max>` mm. + link Use `<max>` mm — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-05; `DSL-TIP-CORNER-BOUNDS` when the blend leaves the edge; Core's refusal reason) |
| COPY-951 | Set by Round tip — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-06; corner radius rows under Round tip; `TipCopy.SetByRoundTip`) |
| COPY-952 | Minimum `<min>` mm (the larger of 5 mm and 2 % of the root chord). — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-07; Flat tip edge note; `TipCopy.FlatMinimum`) |
| COPY-953 | This edge uses the earlier tip tangent. Set its tip tangent to Free first. — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-08; `DSL-LOCK` on a 4.2 vertical-tangent edge; `TipCopy.LegacyTangent`) |
| COPY-954 | Tip corners: LE `<r>` mm · TE `<r>` mm / Tip corners: round — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-09; Export summary, second line of the Tip closure row; `ExportCopy.TipCorners`) |
| COPY-955 | Rounded tip corners change the planform outline only. VLM follows the rounded outline with a flat wake that does not roll up. Strips inside the corner blends are not judged: the flow there is three-dimensional and strip theory does not hold. Section Re in the blends can fall below the polar's 5 × 10⁴ bracket. — approved — Ruling 283; bracket edge 2 × 10⁵ to 5 × 10⁴ by Ruling 334; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-10; Area 3 Analysis disclosure; `Labels.TipCornersDisclosure`) |
| COPY-956 | Flat tip edge is at its minimum, `<min>`. Reduce a corner radius to move the corner further. — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-11; plan view drag stop; `TipChord.HoldText`) |
| COPY-957 | LE blend on tip edge / TE blend on tip edge — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-12; Tip group read-only rows; `TipCopy.LeBlendLabel`, `TipCopy.TeBlendLabel`) |
| COPY-958 | Not judged — tip blend — approved — Ruling 283; docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-13; Analysis strip state; `Labels.TipBlendNotJudged`) |
| COPY-959 | The `<LE\|TE>` blend reaches its last control point. Reduce a corner radius to move further. — approved — Ruling 289 (Ruling 288); docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-14; interior LE/TE drag, nudge or typed single value held at the blend-start limit; `TipChord.HoldBlendTemplate` via `TipChord.HoldText`) |
| COPY-960 | Moving these points by `<amount>` would take the `<LE\|TE>` blend past its last control point. The most they can move that way is `<most>`. — approved — Ruling 289 (Ruling 288); docs/specs/rounded-wing-tips.md C2 (RTIP2-COPY-15; typed group "move by" refusal, `DSL-TIP-CHORD-MIN`; Core's refusal reason) |
| COPY-961 | Evaluation incomplete — transport error — approved — Ruling 311 Q1 (Ruling 309 D3), 2026-12-09; eval-gate-hardening, 2026-11-30 (`AssistantSettingsDialog` eval status badge when any live evaluation case fails with a transport error such as HTTP 404, timeout, auth, or truncation; never misclassified as below threshold; `AssistantCopy.EvalTransportErrorHeading`, `AssistantEvalSuite.TransportErrorStatusLabel`) |
| COPY-962 | Evaluation did not finish due to a transport error (`<codes>`). Check your model identifier, endpoint, API key, token limit, or timeout, then retry. Proposals remain disabled. — approved — Ruling 311 Q1 (Ruling 309 D3), 2026-12-09; eval-gate-hardening, 2026-11-30 (`AssistantSettingsDialog` eval status detail on transport error; `AssistantCopy.EvalTransportErrorDetail`) |
| COPY-963 | First-use structured-output schema compilation can exceed short timeouts. Retry or raise the request timeout in Caps & timeout above. — approved — Ruling 311 Q1 (Ruling 309 D3), 2026-12-09; eval-gate-hardening, 2026-11-30 (`AssistantSettingsDialog` actionable timeout hint appended when `ASSISTANT-TIMEOUT` occurs; `AssistantCopy.EvalTimeoutRetryHint`) |
| COPY-964 | Failed cases — approved — Ruling 311 Q1 (Ruling 309 D3), 2026-12-09; eval-gate-hardening, 2026-11-30 (`AssistantSettingsDialog` per-case diagnostic prefix for model or transport failure reasons; `AssistantCopy.EvalCaseFailureHeading`) |
| COPY-965 | Transport error — approved — Ruling 311 Q1 (Ruling 309 D3), 2026-12-09; eval-gate-hardening, 2026-11-30 (`AssistantSettingsDialog` `EvalRowItem` status label when an evaluation item hit a transport error rather than a model failure; `AssistantCopy.EvalItemTransportErrorStatus`) |
| COPY-988 | What Accept will do — proposed — W4 track E, 2026-12-09 (`AssistantConsentPreviewDialog` heading of the per-edit card; `AssistantCopy.ConsentOpsHeading`; provisional id after track D's COPY-966..987) |
| COPY-989 | Will apply — proposed — W4 track E, 2026-12-09 (consent preview mark: the planner admits this edit on the proposal's base; `AssistantCopy.ConsentOpWillApply`) |
| COPY-990 | Will be refused — proposed — W4 track E, 2026-12-09 (consent preview mark, followed by the refusal detail and its typed code; `AssistantCopy.ConsentOpWillBeRefused`) |
| COPY-991 | Not checked — proposed — W4 track E, 2026-12-09 (consent preview mark for an edit after the first refused one; the planner stops there; `AssistantCopy.ConsentOpNotChecked`) |
| COPY-992 | Edit `<n>` of `<count>` will be refused, so Accept would change nothing. Edit the prompt or discard it. — proposed — W4 track E, 2026-12-09 (consent preview summary when the apply would refuse; Accept is disabled; `AssistantCopy.ConsentOpsRefusedSummary`) |
| COPY-993 | Preparing preview… — proposed — W4 track E, 2026-12-09 (the CAD sidebar's busy line in its polite live region while the redacted request is prepared; ux-accessibility review, U9; `AssistantCopy.CadPreparingPreviewStatus`) |
| COPY-994 | Edit · Guide · Ask — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (guided sidebar tab names; `GuidedCopy.EditTab`, `GuideTab`, `AskTab`) |
| COPY-995 | Guided help needs a current evaluation of this model. Proposals still work. Run the evaluation in Assistant settings. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (guided lockout with a v2 receipt; `GuidedCopy.GuidedLocked`) |
| COPY-996 | Priority next steps · No next steps for this wing. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (Guide tab heading and empty state; `GuidedCopy.NextStepsHeading`, `NoNextSteps`) |
| COPY-997 | Open manually · Spotlight control · Do with AI · Ask AI why · Open control · Dismiss — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (next-step and tip-card actions; each automation name is `<action>: <step title>`; `GuidedCopy.OpenManually`, `Spotlight`, `DoWithAi`, `AskWhy`, `OpenControl`, `Dismiss`) |
| COPY-998 | Tooltips · Show tip cards on the controls the next steps name. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (persisted tooltip toggle and its help text; `GuidedCopy.TooltipsToggle`, `TooltipsToggleHelp`) |
| COPY-999 | Live readouts the answer may quote · Ask about this wing · Ask — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (Ask tab heading, prompt watermark and button; `GuidedCopy.LiveReadoutsHeading`, `AskWatermark`, `AskButton`) |
| COPY-1000 | Answer withheld: it quoted a number or made a claim that your live readouts do not support. Your readouts are unchanged. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (Ask withheld notice, takes focus when shown; `GuidedCopy.AskWithheld`) |
| COPY-1001 | Review what will be sent · Inspect redacted payload · Hide payload · Send · Cancel — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (inline consent step; `GuidedCopy.ConsentHeading`, `InspectPayload`, `HidePayload`, `Send`, `Cancel`) |
| COPY-1002 | `<n>` B (UTF-8) · SHA-256 `<hash>` — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (consent payload size and hash; `GuidedCopy.PayloadSize`, `PayloadHash`) |
| COPY-1003 | Preparing the request… · Waiting for the model… · Retry — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (guided busy lines and the retry action; `GuidedCopy.Preparing`, `Waiting`, `Retry`) |
| COPY-1004 | Proposed change · Apply Change · Discard · Undo Last AI Edit · Refresh over current revision — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (CAD preview card; `GuidedCopy.PreviewHeading`, `ApplyChange`, `Discard`, `UndoLastAiEdit`, `RefreshOverCurrent`) |
| COPY-1005 | `<field>`: `<before>` → `<after>` `<unit>` (`<badge>`) — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (one Before→After diff row; `GuidedCopy.DiffRow`) |
| COPY-1006 | Hold policy · Hold span / Hold area / Hold root chord: span `<mm>` mm, area `<cm²>` cm², root chord `<mm>` mm · `<option>`: not possible for this wing — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (AR hold-policy radios; `GuidedCopy.HoldPolicyHeading`, `HoldOption`, `HoldRefused`) |
| COPY-1007 | This change cannot be applied. Nothing changed. · `<message>` (`<code>`) — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (refused preview line beside a disabled Apply; `GuidedCopy.GuidedPreviewNotAdmitted`, `Refusal`) |
| COPY-1008 | The AI edit was undone. · Another change came after the AI edit. Use Undo in the toolbar. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (Undo Last AI Edit outcomes; `GuidedCopy.Undone`, `UndoNotLast`) |
| COPY-1009 | Open or seed a foil first. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (guided call with no open wing; `GuidedCopy.NoOpenWing`) |
| COPY-1010 | Trend across applied edits · Edit `<n>`: span `<mm>` mm, area `<cm²>` cm², AR `<ar>`, takeoff `<kn>` kn / not evaluated — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (FR-038 trend; `GuidedCopy.TrendHeading`, `TrendRow`) |
| COPY-1011 | Proposed change ready: `<n>` row(s) to review. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (Apply Change help text when the preview takes focus; `GuidedCopy.PreviewReady`) |
| COPY-1012 | This step's control is in another area. Use Open manually to go there. · The step's control is focused. Tip cards need a key and Tooltips on. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (Spotlight feedback; `GuidedCopy.SpotlightElsewhere`, `SpotlightNoCard`) |
| COPY-1013 | The reply could not be used. Nothing changed. Retry, or rephrase. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (unusable reply state; `GuidedCopy.NotUsable`) |
| COPY-1014 | Optimization seeded in Area 4. Nothing is queued or run. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (FR-038 optimize seed confirmation; `GuidedCopy.OptimizeSeeded`) |
| COPY-1015 | Design goal · Describe the rider, the discipline and the limits · Set goal · Propose a candidate · Seed an optimization · Continue in Notebook · Goal: `<summary>` — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (FR-038 loop panel; `GuidedCopy.LoopHeading`, `GoalWatermark`, `SetGoal`, `ProposeCandidate`, `SeedOptimize`, `ContinueInNotebook`, `Goal`) |
| COPY-1016 | Propose a first candidate wing for this brief: `<goal>` · Seed an optimization of this wing for takeoff and cruise. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (loop-step prompts, shown in the consent payload; `GuidedCopy.CandidatePrompt`, `OptimizePrompt`) |
| COPY-1017 | Candidate: span `<mm>` mm, area `<cm²>` cm², taper `<t>`, quarter-chord sweep `<deg>`°, root thickness `<t/c>` — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (FR-038 candidate summary; `GuidedCopy.Candidate`) |
| COPY-1018 | Use `<max>` mm — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (repair action on a refused radius; `GuidedCopy.UseMax`) |
| COPY-1019 | Applied `<n>` edit(s) as one undo step. · Next: `<title>`. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (apply outcome and the next step; `GuidedCopy.Applied`, `NextAfterApply`) |
| COPY-1020 | Sources: `<citations>` — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (Ask answer citations; `GuidedCopy.Citations`) |
| COPY-1021 | Ready · `<model>` — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (guided status badge; was an inline string in the sidebar, an E3 ux-accessibility Minor; `GuidedCopy.Ready`) |
| COPY-1022 | Section preview: proposed solid, current dashed, thickness shown twice its scale. The values are in the rows above. — approved — Ruling 311 Q1, W4 track E4 2026-12-09 (accessible name of the guided preview card's read-only section overlay; E4 ux-accessibility Major; `GuidedCopy.SectionOverlayName`) |
| COPY-1023 | Solver: found by Solver setup · its build is checked when a run starts — proposed — W6 track R, 2026-12-09 (Run area solver badge when Solver setup's survey lists the qualified WSL distro and setup is not Ready; owner request req-01M9DYG47VC1VSVH5P00RXZ8GW (a); `RunCopy.SolverFoundBadge`) |
| COPY-1024 | 2D section case - `<station>` station, one cell deep, one mesh. Not the wing. — proposed — W6 track R, 2026-12-09 (lens label on every 2D-section run, Ruling 317; CFD lens review pending; `RunCopy.SectionCaseLabel`) |
| COPY-1025 | `<Cl or Cd>` `<value>` · reference `<value>` (`<source>`) · `<signed deviation>` % · inside/outside the ±`<band>` % band — proposed — W6 track R, 2026-12-09 (a 2D-section run's window-mean coefficient against its matching independent reference; the band is the one the CFD lens fixed before the run; `RunCopy.ReferenceLine`) |
| COPY-1026 | No independent reference for this case, so no deviation is shown. — proposed — W6 track R, 2026-12-09 (a 2D-section run with no reference for its section bytes, angle and Reynolds number; `RunCopy.NoSectionReference`) |
| COPY-1027 | CFD runs need Windows: the solver runs in WSL, which only Windows has. — proposed — W6 track R, 2026-12-09 (Run refused off Windows; `RunCopy.Refusal`) |
| COPY-1028 | This computer has not been checked for a solver yet. Open Solver setup to check it, then press Run again. — proposed — W6 track R, 2026-12-09 (Run refused, no Solver setup survey; `RunCopy.Refusal`) |
| COPY-1029 | WSL is not working on this computer, so the solver cannot start. Open Solver setup to turn it on. — proposed — W6 track R, 2026-12-09 (Run refused, the survey found no working WSL; `RunCopy.Refusal`) |
| COPY-1030 | The OpenFOAM solver for WSL is not on this computer. Open Solver setup to set it up, then press Run again. — proposed — W6 track R, 2026-12-09 (Run refused, the qualified distro is missing; `RunCopy.Refusal`) |
| COPY-1031 | The OpenFOAM solver is in WSL 1, and it needs WSL 2. Open Solver setup to move it to WSL 2. — proposed — W6 track R, 2026-12-09 (Run refused, the distro runs under WSL 1; `RunCopy.Refusal`) |
| COPY-1032 | Not compared with the reference: the run did not converge or did not pass the mesh gate. — proposed — W6 track R, 2026-12-09 (a 2D-section run that is not Completed with its criterion met before the limit and a passed mesh gate; CFD lens C1; `RunCopy.NotComparedWithReference`) |
| COPY-1033 | Flow angle is the case alpha; the station's `<twist>`° twist is not applied. — proposed — W6 track R, 2026-12-09 (appended to the 2D-section lens label when the station is twisted; CFD lens F5; `RunCopy.SectionCaseLabel`) |
| COPY-1050 | Run a CFD check — proposed — W6 track R2, 2026-12-09 (FR-038's CFD step in the guided sidebar's Guide tab; `GuidedCopy.CfdCheckButton`) |
| COPY-1051 | Runs the 2D section case of the root station at the Analysis conditions, with the solver the Run area uses. Sends nothing to the model. Needs an open foil. — proposed — W6 track R2, 2026-12-09 (the CFD check button's tooltip and help text; `GuidedCopy.CfdCheckHelp`) |
| COPY-1052 | Running the CFD check: the 2D section case of the root station. It can take several minutes. Cancel stops it. — proposed — W6 track R2, 2026-12-09 (the CFD check's running state; `GuidedCopy.CfdCheckRunning`) |
| COPY-1053 | Cancel the CFD check — proposed — W6 track R2, 2026-12-09 (the accessible name of the check's Cancel button, whose label is COPY-825; `GuidedCopy.CfdCheckCancelName`) |
| COPY-1054 | CFD check cancelled. — proposed — W6 track R2, 2026-12-09 (the CFD check stopped by Cancel; `GuidedCopy.CfdCheckCancelled`) |
| COPY-1055 | CFD check `<run key, 12 characters>` finished: `<run state>` — proposed — W6 track R2, 2026-12-09 (the CFD check's done state, as the Run area reports a finished run; the lens label COPY-1024, the converged label and the reference lines COPY-1025, COPY-1026 or COPY-1032 follow; `GuidedCopy.CfdCheckFinished`) |
| COPY-1056 | CFD check failed: `<reason>` — proposed — W6 track R2, 2026-12-09 (the CFD check stopped before it recorded a run; `GuidedCopy.CfdCheckFailed`) |
| COPY-1057 | This CFD check was of an earlier version of the foil. Run it again to check this version; the Run area keeps the earlier run. — proposed — W6 track R2, 2026-12-09 (the CFD check's result withdrawn when another revision is open; CFD lens M3, ux-accessibility F4; `GuidedCopy.CfdCheckStale`) |
| COPY-1058 | 2D section (root station) — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; the case box's first choice; `RunCopy.SectionCaseChoice`) |
| COPY-1059 | 3D wing (half model) — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; the case box's second choice; `RunCopy.WingCaseChoice`) |
| COPY-1060 | One cell deep, at the Analysis conditions. Takes about 5 minutes. — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; the note under the case box; `RunCopy.SectionCaseNote`) |
| COPY-1061 | The half wing at the Analysis speed, angle and water; the depth is not used. Estimated wall time: about 2 hours on 16 processor cores. The screen stays on while it runs. Checked on the example wing from 6 to 30 knots, at 3° in salt water at 15 °C. It leaves out cavitation, which can start near the upper speeds. Other wings, angles or warmer water can fail the mesh check in the first minutes or the near-wall check at the end. — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; the note under the case box; CFD lens; `RunCopy.WingCaseNote`) |
| COPY-1062 | `<run state>` · iteration `<n>` of at most `<limit>` · lift coefficient `<Cl>`, drag coefficient `<Cd>` at this iteration, not a result · `<time>` — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; a running solve; CFD lens; `RunCopy.Progress`) |
| COPY-1063 | `<run state>` · `<time>` — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; a running case before its first iteration; `RunCopy.Progress`) |
| COPY-1064 | A CFD run is in progress — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; title of the question on leaving the foil during a run; `RunCopy.StopRunTitle`) |
| COPY-1065 | The run saves its result in this foil. If you close the foil now, the run stops and there is no result. — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; that question's body; `RunCopy.StopRunBody`) |
| COPY-1066 | Stop the run — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; its first button; `RunCopy.StopRunButton`) |
| COPY-1067 | Keep running — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; its second button, the default and the Escape answer; `RunCopy.KeepRunningButton`) |
| COPY-1068 | 3D wing case - the wing alone, half of it with a mirror plane; no water surface, no cavitation, fully turbulent, one mesh. Coefficients are the whole wing's, on its planform area. No independent reference. — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; every wing run's case label; CFD lens; `RunCopy.WingCaseLabel`) |
| COPY-1069 | Stopping the CFD run… — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; the status line after Stop the run; `RunCopy.StoppingRun`) |
| COPY-1070 | This run cannot be retried as it was: the foil, the mesh or the stop limits have changed since. Press Run to start a new one. — proposed — W6, 2026-12-13 (the Run area runs the 3D wing; a refused Retry, in the refusal banner; CFD lens; `CfdCaseRun.Model`) |
| COPY-1071 | The graphics-card solver is not connected to Studio yet. Type /solve --arm cpu to set the run up for the processor. — proposed — W6, 2026-12-14 (Studio runs the solver; a confirm refused; `StudioSolvePlan.From`) |
| COPY-1072 | This setup asks for solver or mesh settings the wing run does not have. Type /solve to make a new one. — proposed — W6, 2026-12-14 (Studio runs the solver; a confirm refused; `StudioSolvePlan.From`) |
| COPY-1073 | This is outside the speeds the wing run was checked at: 6 to 30 knots in salt water at 15 °C. It can fail its wall check or not converge, and that shows only at the end. — retired — T8, 2026-12-16 (Ruling 342 refuses every point over the speed-over-viscosity limit at setup, so the note can no longer show; Ruling 343 item 4's case has COPY-1203) (was: proposed — W6, 2026-12-14 (Studio runs the solver; after the started line, for a speed outside or warmer or fresher water near the top; CFD lens; `StudioSolvePlan.CheckedOn`)) |
| COPY-1074 | The wing run was checked on the example wing at 3° in salt water at 15 °C. Another wing, angle or water can fail its checks or not converge. — retired — t2b-fr160-envelope-unlock, 2026-12-21 (Ruling 372: superseded by COPY-1557 after `CheckedWingEnvelope.WarmWaterBase` unlocked on live surfaces) (was: proposed — W6, 2026-12-14 (Studio runs the solver; after the started line, always when COPY-1203 does not apply; CFD lens; `StudioSolvePlan.CheckedOn`)) |
| COPY-1075 | Holding `<load>` kg at `<speed>` knots needs an angle of about `<angle>`° on this wing, outside the -4° to 10° Studio runs. Choose another speed, a lighter load or a fixed angle. — proposed — W6, 2026-12-14 (Studio runs the solver; a confirm refused; `StudioSolvePlan.From`) |
| COPY-1076 | Solver: 16 processor cores, about 2 hours for each point, one point after another; a flow picture every 500 iterations (default). — proposed — W6, 2026-12-14 (Studio runs the solver; the setup's settings the rider was not asked about; `StudioOrchestrator`) |
| COPY-1077 | The foil has changed since the setup was confirmed. Type /solve to set up a run of this version. — proposed — W6, 2026-12-14 (Studio runs the solver; a later point of a run after an edit; `StudioSolvePlan.Model`) |
| COPY-1079 | A stall margin cannot be applied. Nothing here models stall: the section data stops at attached flow. Remove the stall margin to continue. — proposed — FR-088, 2026-12-14 (optimization preview refusal `OPT-STALL-UNMODELLED`; `OptimizationCopy.StallUnmodelledRefusal`) |
| COPY-1080 | Stopped: the starting wing fails a point or a limit, so no design can be compared with it — proposed — FR-088, 2026-12-14 (optimization termination `starting-wing-fails`; `OptimizationCopy.TerminationLabel`) |
| COPY-1078 | A simulation is already running. Stop it, or wait for it to end, before you start another. — proposed — W6, 2026-12-14 (Studio runs the solver; the Run area's refusal banner and status line while any run goes on; `RunCopy.AlreadyRunning`) |
| COPY-1100 | Studio does not run `<knots>` knots: the wing run is checked from 6 to 30 knots. Choose a speed in that range. — proposed — Ruling 333 D1, 2026-12-15 (a setup speed below 6 or above 30 knots as shown, asked again before the confirm and refused at it; `StudioSolvePlan.SpeedRefusal`, code `STU-SOLVE-SPEED`) |
| COPY-1101 | Studio does not run `<knots>` knots as a result: above 25 knots a run is an experiment. Type /solve --experiment to set it up as one. — proposed — Ruling 333 D1, 2026-12-15 (a setup speed above 25 and up to 30 knots without the typed flag; Studio stages `/solve --experiment` in the command line and never sets it; `StudioSolvePlan.SpeedRefusal`) |
| COPY-1102 | Experiment: above 25 knots the wall layer is thinner and the mesh changes near 25.5 knots. It was checked on two wings only, at 3° in water at 15 °C. — proposed — Ruling 333 D1, 2026-12-15 (the call-out of a flagged setup above 25 knots, on the setup card and in the ready line before the confirm, and again after the started line; `StudioSolvePlan.SpeedNotes`) |
| COPY-1103 | Accuracy below 8 knots is not a product target: read this run as a guide. — proposed — Ruling 333 D1, 2026-12-15 (a setup point from 6 to 8 knots, before the confirm and after the started line; `StudioSolvePlan.SpeedNotes`) |
| COPY-1104 | --points takes a count (1 to 3) or up to 3 points such as 15kn@3deg,20kn@90kg. — proposed — inventory item 6, 2026-12-15 (a malformed `/solve --points`; `StudioSlashCommandParser`) |
| COPY-1105 | Takes about 2 hours a point on this computer's solver, after you confirm the setup. — proposed — inventory item 11, 2026-12-15 (the trade-off of the verdict's solve action; `StudioNarrativeBuilder` proposed actions) |
| COPY-1106 | Insert — proposed — inventory item 11, 2026-12-15; Ruling 336 (1): not "Use", which the repair chips use to apply at once (the button of a verdict next action: it puts the command in the command line and runs nothing; `StudioCopy.VerdictActionStage`) |
| COPY-1107 | Puts the command in the command line. Press Enter to run it. — proposed — inventory item 11, 2026-12-15 (the tooltip of a verdict next action's button; `StudioCopy.VerdictActionStageTip`) |
| COPY-1108 | Put `<command>` in the command line — proposed — inventory item 11, 2026-12-15 (the accessible name of a verdict next action's button; `StudioCopy.VerdictActionStageName`) |
| COPY-1109 | Another foil was opened while the setup was being confirmed. Nothing was started. — proposed — FR-089, 2026-12-15 (a confirm whose plan, made off the window's thread, ends after another foil opened; `StudioCopy.SolveFoilChanged`) |
| COPY-1110 | What `<n>` speeds should the simulation check? For example: 15, 20 and 25 kn. — proposed — inventory item 6, 2026-12-15 (the setup question when no speed is stated; "What speed" for one point; `StudioOrchestrator.Step`) |
| COPY-1111 | Studio solves up to 3 points in one setup. Which 3 speeds should it check? — proposed — inventory item 6, 2026-12-15 (more than three speeds stated or asked for; `StudioOrchestrator.Step`) |
| COPY-1112 | Which `<n>` more speed(s) should it check, beside `<speeds>`? — proposed — inventory item 6, 2026-12-15 (fewer speeds stated than points asked for; nothing is invented; `StudioOrchestrator.Step`) |
| COPY-1113 | Give one angle or load for all `<n>` points, or one for each, in the same order. For example: at 3 degrees. — proposed — inventory item 6, 2026-12-15 (the trims stated do not match the points; `StudioOrchestrator.Step`) |
| COPY-1114 | Point `<n>` — proposed — inventory item 7, 2026-12-15 (a point-picker chip over the flow view, one per solved point; its accessible name and tip are the point's label; `StudioCopy.SolvedPointChip`) |
| COPY-1115 | `<point label>`: no flow to show. — proposed — inventory item 7, 2026-12-15 (the tip of a point-picker chip whose run gave no flow; `StudioCopy.SolvedPointNoFlow`) |
| COPY-1116 | Station in the foil file: `<at root \| at tip \| at n %>` — proposed — inventory item 10, 2026-12-15 (a clicked flow hotspot's tip: the pin's station as the foil file writes one; `StudioCopy.HotspotStation`) |
| COPY-1117 | In the command line: `<command>`. Press Enter to run it. — proposed — inventory item 10, 2026-12-15 (a clicked flow hotspot's tip: its suggested command is put in the command line, not run; `StudioCopy.HotspotStaged`) |
| COPY-1118 | Shown: `<n>` knots at `<a>`°, run `<8-char run id>`. — proposed — Ruling 336 (7), 2026-12-15 (a reopened foil's flow view names the point shown; `StudioCopy.ShownPoint`) |
| COPY-1119 | `<n>` other point(s) of this setup has a result / have results not shown. — proposed — Ruling 336 (7), 2026-12-15 (after COPY-1118 when other points of the shown run's setup have results; the chips return with the study record in Wave 2; `StudioCopy.ShownPoint`) |
| COPY-1120 | This point is an experiment above 25 knots. — proposed — Ruling 336 (2), 2026-12-15 (after COPY-1118 when the shown run was solved under `/solve --experiment`; `StudioCopy.ShownPoint`) |
| COPY-1121 | No run yet. The residuals, lift and drag show here while a solve runs. — proposed — T1b, 2026-12-15 (plan item 15: the side pane's run curves before any run of this Studio; `StudioWorkspaceView.LiveCurvesNoRun`) |
| COPY-1122 | No flow result yet. The pressure at the slice shows here when a solve has a result. — proposed — T1b, 2026-12-15 (plan item 14: the side pane's section pressure with no flow result; `StudioWorkspaceView.SectionCpNoFlow`) |
| COPY-1123 | The pressure at the slice shows when the run has a result. — proposed — T1b, 2026-12-15 (plan item 14: while a solve runs; `StudioWorkspaceView.SectionCpWhileSolving`) |
| COPY-1124 | The flow result is of an earlier version of this wing, so the pressure at the slice is not shown. — proposed — T1b, 2026-12-15 (plan item 14: the flow shown is out of date after an edit; `StudioWorkspaceView.SectionCpStale`) |
| COPY-1125 | This flow result has no section at this span. — proposed — T1b, 2026-12-15 (plan item 14: a fresh flow result with no slice at the shown span; `StudioWorkspaceView.SectionCpNoSection`) |
| COPY-1126 | The local curve is still being worked out. — proposed — T1b, 2026-12-15 (plan item 14: appended to COPY-1190 while the local section solver is built off the window's thread; `StudioWorkspaceView.SectionCpLocalWorking`) |
| COPY-1127 | p95 area-weighted over the wall — proposed — T1b, 2026-12-15 (FR-072, plan item 24: in brackets after the Run area's `y+ (p95 / max)` values when the basis is `area-weighted`; `RunWorkspaceView.YPlusP95BasisWords`) |
| COPY-1128 | p95 is the maximum: no wall sample was written — proposed — T1b, 2026-12-15 (FR-072: the same place, basis `max`; `RunWorkspaceView.YPlusP95BasisWords`) |
| COPY-1129 | p95 from the solver's y+ table — proposed — T1b, 2026-12-15 (FR-072: the same place, basis `yplus-dat`; `RunWorkspaceView.YPlusP95BasisWords`) |
| COPY-1130 | how p95 was measured was not recorded — proposed — T1b, 2026-12-15 (FR-072: the same place, a record saved before the basis field; `RunWorkspaceView.YPlusP95BasisWords`) |
| COPY-1140 | The wing solve needs 16 processor cores and this computer's solver has `<n>`. Nothing was meshed. Give the solver more processors, or run on a computer with 16 cores. — proposed — T2a, 2026-12-15 (FR-079; the refusal that stops a wing run on a distro with fewer cores than the case's ranks, before anything is staged; `StructuredCase.CoreRefusal`, shown as the failed run's reason) |
| COPY-1141 | Freed `<size>` GB by removing the mesh and flow fields of `<n>` earlier runs. Their records, logs and results stay. Run folders now hold `<size>` GB (limit `<size>` GB). — proposed — T2a, 2026-12-15 (Ruling 333 D6, FR-080; the line a run's stream shows when starting it trimmed earlier runs; `CfdRunRetention.Statement`, carried as `CfdSubstrateChoice.RetentionNote`; the sizes are provisional with the 3 and 20 GB rule) |
| COPY-1142 | Still above the limit: the 3 newest runs, and any run in progress, are kept whole. — proposed — T2a, 2026-12-15 (Ruling 333 D6, Ruling 335; appended to COPY-1141 when both trimming passes were not enough; `CfdRunRetention.Statement`; the 3 is provisional) |
| COPY-1143 | Runs that were the newest of their wing were trimmed too, because the limit was still passed. — proposed — T2a, 2026-12-15 (Ruling 335; appended to COPY-1141 when the second pass took runs kept as their wing's newest; `CfdRunRetention.Statement`) |
| COPY-1144 | This computer's processor count could not be read, so the wing solve starts without checking that it has 16 cores. — proposed — T2a, 2026-12-15 (Ruling 335, FR-079; the note a wing run's progress carries when `nproc` gave no number; `StructuredCase.CoreCountUnreadNote`, `CfdRunProgress.Note`) |
| COPY-1150 | --water must be salt or fresh. — proposed — T2b, 2026-12-15 (the command line's `/solve --water` refusal; `StudioSolveConsole.Parse`, never Studio's parser) |
| COPY-1151 | --water-temp takes a temperature in degrees Celsius, for example 15. — proposed — T2b, 2026-12-15 (`/solve --water-temp` given no number; the range is the setup validator's to refuse) |
| COPY-1152 | --depth takes a depth below the surface, for example 45cm. — proposed — T2b, 2026-12-15 (`/solve --depth` given no length) |
| COPY-1153 | Nothing to stop: the command line solves in the foreground, and Ctrl+C stops it. — proposed — T2b, 2026-12-15 (`studio cmd "/solve stop"`; `StudioSolveConsole`) |
| COPY-1154 | Simulation setup ready: `<n>` point(s). Type /solve confirm to run it. — proposed — T2b, 2026-12-15 (`studio cmd "/solve ..."` without `confirm`; the speed notes follow it) |
| COPY-1155 | `<the setup's next question>` For example: /solve confirm --points 15kn@3deg — proposed — T2b, 2026-12-15 (a console `/solve confirm` that has no points to run; refused as STU-SIMREQ-INCOMPLETE) |
| COPY-1156 | This computer's solver is not ready (`<reason>`). Run solver-setup first. — proposed — T2b, 2026-12-15 (a console confirm on a computer whose solver does not qualify; refused as STU-SOLVER-UNAVAILABLE) |
| COPY-1157 | --water-temp works in the console. In the window, say the water in words, e.g. 'in fresh water at 20 C'. (also --water; --depth: "say the depth in words, e.g. '45 cm deep'") — proposed — T2b, 2026-12-15 (Ruling 338 item 7; the window's refusal of the command line's flags until Wave 2; `StudioSlashCommandParser.ParseSolve`) |
| COPY-1158 | Assumed because it was not stated: salt water at 15 C; depth unknown. — proposed — T2b, 2026-12-15 (Ruling 338 item 5; a console `/solve` that was given no --water, --water-temp or --depth says what it took; only the unstated parts are named) |
| COPY-1159 | Solve ended: `<n>` of `<m>` point(s) passed the convergence check; each point's line says what was checked. — proposed — T2b, 2026-12-15; reworded FR-129, 2026-12-20 (the console receipt after a confirmed plan has ended; LAB-01 clean: the claim word "converged" appears only in a point's own three-part Converged label, as in COPY-1280's "passed the convergence check") |
| COPY-1160 | A stall margin is checked on each strip of the wing, and the Estimator has none. Choose VLM + strip or remove the stall margin. — proposed — FR-092, 2026-12-15 (optimization preview refusal `OPT-STALL-UNMODELLED` in the Estimator tier; replaces COPY-1079, now that the VLM + strip tier judges a stall margin; `OptimizationCopy.StallNeedsStripsRefusal`) |
| COPY-1161 | A stall margin needs a measured maximum lift for every section of the wing. Only NACA 0012 has one here (NACA Report 586). Remove the stall margin to continue. — proposed — FR-092, 2026-12-15 (optimization preview refusal `OPT-STALL-UNSOURCED`; source in `docs/proof/fr091-section-range/README.md` section 5; `OptimizationCopy.StallUnsourcedRefusal`) |
| COPY-1162 | The stall margin is a fraction of the maximum lift: from 0 to less than 1. — proposed — FR-092, 2026-12-15 (optimization preview refusal `OPT-STALL-MARGIN-RANGE`; `OptimizationCopy.StallMarginRangeRefusal`) |
| COPY-1163 | A bending limit you set is checked on the wing's strips, and the Estimator has none. Choose VLM + strip or remove the bending limit. — proposed — Ruling 334 T3-4, 2026-12-15 (optimization preview refusal `OPT-STRUCTURAL-UNMODELLED` in the Estimator tier when the designer stated the limit; `OptimizationCopy.BendingNeedsStripsRefusal`) |
| COPY-1164 | The bending limit is not judged in the Estimator tier, which has no strips: a design it keeps may bend the root more than the starting wing. — proposed — Ruling 334 T3-4, 2026-12-15 (appended to the Estimator setup's tier note, every progress line, the run's final line and banner, the console result's `notJudged`, and each candidate's provenance while the default bending limit is on; `OptimizationCopy.BendingNotJudgedStatement`) |
| COPY-1165 | Thickness is free. A design that bends more at the tip than the starting wing under the same load is not returned (beam estimate, solid section). Thickness at one station may still fall to its floor. Root bending and strength are not judged here. — proposed — Ruling 338 (b), 2026-12-15; reworded Ruling 405 D3, 2026-12-29 (follows COPY-1164 when an Estimator run frees thickness on the default bending limit and the relative floor applies, by the stored rule or, in an older record, by a stiffness code; with a stated stiffness limit COPY-2166 stands in its place, in a candidate's stored text COPY-2178, and in a record that shows no rule COPY-2164; a stated bending limit is refused by COPY-1163; `OptimizationCopy.ThicknessNotHeldStatement`) |
| COPY-2150 | vlm-strip-searched (by the search itself; not re-checked) — proposed — FR-224, 2026-12-29 (the rung label of a VLM + strip search candidate, also for one stored as `vlm-checked`; no COMMIT-01 rung number, since no higher tier ran; `OptimizationCopy.LadderRungLabel`) |
| COPY-2160 | Structure: not assessed. — proposed — Ruling 408 (T-14), 2026-12-29 (the last sentence of the basis note under the Pareto plot in both tiers, VLM + strip and Estimator, and of the console result's `notJudged`; `OptimizationCopy.StructureNotAssessed`) |
| COPY-2161 | Stiffness screen: a design that bends more at the tip than the starting wing under the same fixed load is not returned (beam estimate, solid section). The starting wing itself is not judged. — proposed — Ruling 405 D4, structures lens, 2026-12-29 (before COPY-2160 in the basis note and in the console result's `notJudged`, when a free control of any channel but twist and dihedral is free; `OptimizationCopy.StiffnessScreenStatement`) |
| COPY-2162 | Tier: VLM + strip (local · in-process, gradient-free pattern search). Omissions: free-surface waves, ventilation, tip-vortex roll-up, junction/mast drag, and the wing's deflection under load (the flow sees a rigid wing). — proposed — structures lens, 2026-12-29 (the tier note of the optimizer's setup and basis; `OptimizationCopy.VlmEnvelopeNote`) |
| COPY-2163 | Tier: Estimator (local · in-process, e = 1 induced-drag screening). Omissions: profile drag, transition, strip Cp / cavitation area, pitching moment, and the wing's deflection under load (the flow sees a rigid wing). — proposed — structures lens, 2026-12-29 (the same, Estimator tier; `OptimizationCopy.EstimatorEnvelopeNote`) |
| COPY-2164 | Stiffness screen: not recorded for this run. This record does not show whether its designs were compared with the starting wing for bending at the tip. — proposed — Ruling 411 D3, structures lens, 2026-12-30 (in place of COPY-2161 in the basis note and in `inspect`, and of COPY-1165 in the run line, for a stored record that shows no stiffness rule: a screened channel is free, no rule is stored and no evaluation has a stiffness code, also when it was never run; and for a record whose definition fails its hash; `OptimizationCopy.StiffnessScreenNotRecorded`) |
| COPY-2165 | Stiffness limit: a design that bends more than {L} % of the semispan at the tip is not returned (beam estimate: solid section, standard unidirectional carbon, a fixed load of {N} N spread as an ellipse). The starting wing bends {S} % in the same estimate. A person gave this limit for the run; the tool did not choose it and does not judge it. It replaces the comparison with the starting wing, so a design may bend more than the starting wing. A high limit may exclude no design. Individual sections may become thinner even when tip deflection stays unchanged. — proposed — OP r2b, 2026-12-30 (in place of COPY-2161 for a run with a stated limit; {S} is the starting wing's value, rounded up at the second decimal, or later when that would put a passing wing over its limit; where it cannot be derived the sentence reads "The starting wing's value in this estimate is not recorded."; `OptimizationCopy.StatedLimitStatement`) |
| COPY-2166 | Thickness is free. A design that bends more at the tip than the stated limit of {L} % of the semispan is not returned (beam estimate, solid section, standard unidirectional carbon). It may bend more than the starting wing. Thickness at one station may still fall to its floor. Root bending and strength are not judged here. — proposed — OP r2b, 2026-12-30 (in place of COPY-1165 for a run with a stated limit; `OptimizationCopy.NotJudgedStatement`) |
| COPY-2167 | The starting wing bends {S} % of the semispan at the tip, more than the limit you set, {L} % (beam estimate: solid section, standard unidirectional carbon, a fixed load of {N} N spread as an ellipse). The run did not start. Change or clear the limit, or start from a wing that bends less. — proposed — OP r2b, 2026-12-30 (the refusal `OPT-STIFFNESS-LIMIT-START`, before anything is queued or evaluated; `OptimizationCopy.StartingWingOverLimitRefusal`) |
| COPY-2168 | The starting wing cannot be sized for stiffness ({code}), so no design can be compared with it. Free only twist and dihedral, or start from a wing that can be sized. — proposed — Ruling 411 D3, structures lens, 2026-12-30 (the optimizer's setup and `optimize preview` refuse the run before it is queued, when a control of any channel but twist and dihedral is free; {code} is the sizing code; `OptimizationCopy.StartingWingNotSizedRefusal`) |
| COPY-2169 | The starting wing cannot be sized for stiffness ({code}), so your limit cannot be checked. Clear the limit and free only twist and dihedral, or start from a wing that can be sized. — proposed — OP r2b, 2026-12-30 (COPY-2168 when a limit is stated; `OptimizationCopy.StartingWingNotSizedRefusal`) |
| COPY-2170 | The stiffness limit is a tip deflection in percent of the semispan. Enter a number above 0, or leave it empty. — proposed — OP r2b, 2026-12-30 (the refusal `OPT-STIFFNESS-LIMIT-RANGE`; `OptimizationCopy.StiffnessLimitRangeRefusal`) |
| COPY-2171 | Refused for stiffness: {a} bent more at the tip than the starting wing; {b} could not be sized. — proposed — OP r2b, 2026-12-30 (under the basis note of an optimization result; hidden when the record does not show that a screen ran; `OptimizationCopy.StiffnessRefusalStatement`) |
| COPY-2172 | Refused for stiffness: {a} bent more at the tip than the stated limit; {b} could not be sized. — proposed — OP r2b, 2026-12-30 (COPY-2171 for a run with a stated limit) |
| COPY-2173 | Tip deflection limit, % of semispan (leave empty to compare with the starting wing) — proposed — OP r2b, 2026-12-30 (the label of the field in Optimize setup) |
| COPY-2174 | This is a beam estimate for comparing designs, not the deflection of a built wing. It takes the wing as a solid section of standard unidirectional carbon (135 GPa along the span), held at the root, under the largest target load of the run's points, spread as an ellipse over the span. It covers bending at the tip only: twist under load and strength are not in it. The tool does not suggest a limit and does not judge the one you give. — proposed — OP r2b, 2026-12-30 (fixed help under the field) |
| COPY-2175 | The starting wing bends {S} % in this estimate; your limit is {L} %. A design may bend up to the limit. — proposed — OP r2b, 2026-12-30 (the setup note, only after a valid limit that the starting wing passes; `OptimizationCopy.LimitPreviewStatement`) |
| COPY-2176 | Thickness is free. Under this limit it may fall to its floor. — proposed — OP r2b, 2026-12-30 (after COPY-2175 when thickness is free) |
| COPY-2177 | Individual sections may become thinner even when tip deflection stays unchanged. — proposed — OP r2b, 2026-12-30 (after COPY-2176) |
| COPY-2178 | Thickness is free. A design that bends more at the tip than the stated limit is not returned (beam estimate, solid section, standard unidirectional carbon). It may bend more than the starting wing. Thickness at one station may still fall to its floor. Root bending and strength are not judged here. — proposed — OP r2b, 2026-12-30 (COPY-2166 without the value, for the stored text of a candidate: the value has one home, the stored rule; `OptimizationCopy.StoredNotJudgedStatement`) |
| COPY-2179 | This optimization was queued by an older version and does not record its stiffness rule. Queue it again as a new optimization to run it. — proposed — OP r2b, 2026-12-30 (the refusal `OPT-STIFFNESS-RULE-MISSING` at run; `OptimizationCopy.StiffnessRuleMissingRefusal`) |
| COPY-2180 | This optimization states its stiffness limit for {construction} in {laminate}. This version sizes only monolithic_spar in ud-sm-carbon-135, so it does not run it. — proposed — OP r2b, 2026-12-30 (the refusal `OPT-STIFFNESS-BASIS` at run; `OptimizationCopy.StiffnessBasisRefusal`) |
| COPY-1180 | More washout may lower the load on the outer wing. At the same lift, the inner wing carries more. — proposed — T4, 2026-12-15; reworded T4b, 2026-12-15 (hydrofoil lens: suggests, never promises) (a flow hotspot pin outboard of span 0.6; the reason after its detail, beside the staged `/edit washout -0.6deg`; `FlowArtifactExtractor.SuggestedEdit`) |
| COPY-1181 | A thinner section eases the pressure rise toward the trailing edge. — proposed — T4, 2026-12-15 (an inboard wall-shear reversal behind mid-chord; staged `/edit tc -0.5%`; `FlowArtifactExtractor.SuggestedEdit`) |
| COPY-1182 | A thicker root section has a rounder nose, which can ease the suction peak there. — proposed — T4, 2026-12-15; reworded T4b, 2026-12-15 (hydrofoil lens: suggests, never promises) (an inboard suction peak at or ahead of 10 % chord; staged `/edit tc +0.5%`; a reversal ahead of mid-chord has COPY-1198; `FlowArtifactExtractor.SuggestedEdit`) |
| COPY-1183 | Live, in progress — proposed — T4, 2026-12-15 (the live run curves' status while a solve runs, until the run's converged label exists, which needs the mesh gate and the convergence check; `StudioFlowCharts.LiveLabel`, `StudioLiveCurvesView`) |
| COPY-1184 | The run ended without meeting its convergence check, so these curves are its last values, not a result. — proposed — T4, 2026-12-15 (the live curves' status after an unconverged run; `StudioFlowCharts.EndedLabel`) |
| COPY-1185 | Waiting for the solver's first iteration. — proposed — T4, 2026-12-15 (under the live curves' status before the residual or force files exist; `StudioFlowCharts.LiveCurves`) |
| COPY-1186 | CFD, suction side — proposed — T4, 2026-12-15 (series name in the section pressure plot at the slice; `StudioFlowCharts.CfdUpper`) |
| COPY-1187 | CFD, pressure side — proposed — T4, 2026-12-15 (series name; `StudioFlowCharts.CfdLower`) |
| COPY-1188 | Local, suction side — proposed — T4, 2026-12-15 (series name; `StudioFlowCharts.LocalUpper`) |
| COPY-1189 | Local, pressure side — proposed — T4, 2026-12-15 (series name; `StudioFlowCharts.LocalLower`) |
| COPY-1190 | CFD is the solved wall pressure at the slice. Local is the panel method at the same station: no boundary layer, at the angle the lattice gives that station. — proposed — T4, 2026-12-15 (legend under the section pressure plot; `StudioFlowCharts.SectionCp`, `StudioSectionCpPlotView`) |
| COPY-1191 | The local curve could not be computed for this wing. — proposed — T4, 2026-12-15 (appended to COPY-1190 when the local section solve refuses and gives no reason; `StudioFlowCharts.SectionCp`) |
| COPY-1192 | Pressure at span `<η>` — proposed — T4, 2026-12-15 (title of the section pressure plot, η to two decimals; `StudioFlowCharts.SectionCp`) |
| COPY-1193 | This run did not sample the water velocity around the wing, so no streamlines or tip vortex are drawn. — proposed — T4, 2026-12-15 (Ruling 333 D5; the flow viewport's caption when a run has no velocity sample; `FlowArtifactExtractor.NoVelocitySampleNote`) |
| COPY-1194 | No tip-vortex core was found in the sampled velocity near the tip, so none is drawn. — proposed — T4, 2026-12-15 (the flow viewport's caption when streamlines are drawn but no Q core is found; `FlowArtifactExtractor.NoCoreNote`) |
| COPY-1195 | This flow result was saved before streamlines were read from the solved flow, so none are drawn. Solve again to see them. — proposed — T4, 2026-12-15; second sentence restored T4b, 2026-12-15 (Ruling 334 T4-4: runs now sample the velocity after a converged solve) (Ruling 333 D5; a reopened bundle that names no velocity sample; `StudioFlowViewportControl.OlderFlowResultNote`) |
| COPY-1196 | This is the mesh's, not a fault in the foil: the near-wall mesh needs refining there. — proposed — T4, 2026-12-15 (Ruling 334 T4-1; ends the y+ pin's detail, which keeps `/slice`; `FlowArtifactExtractor.MeshNotFoil`) |
| COPY-1197 | A suction peak this far back comes mostly from thickness, so a thinner root section may ease it. The peak at the nose can rise. — proposed — T4, 2026-12-15; reworded T4b, 2026-12-15 (hydrofoil lens: suggests, never promises) (Ruling 334 T4-2; reason line of an inboard suction peak behind 10 % chord, which stages `/edit tc -0.5%`; the split is provisional; `FlowArtifactExtractor.SuggestedEdit`) |
| COPY-1198 | A reversal this far forward follows a sharp suction peak. A thicker root section has a rounder nose, which may soften that peak and ease the pressure rise behind it. — proposed — T4b, 2026-12-15 (the hydrofoil lens's review of Ruling 334 T4-2: COPY-1182 described a suction peak; reason line of an inboard wall-shear reversal ahead of mid-chord, which keeps the staged `/edit tc +0.5%`; `FlowArtifactExtractor.ForwardReversalReason`) |
| COPY-1199 | Suction above the cavitation number (screen) — proposed — T4b, 2026-12-15 (the hydrofoil lens: -Cp_min at or above the cavitation number on a steady solve is a screen, not a predicted onset; the cavitation pin's title when its margin is zero or negative, replacing "Cavitation onset"; `FlowArtifactExtractor.CavitationTitle`) |
| COPY-1200 | The water is too warm for the mesh at `<speed>` `<unit>`: in `<salt or fresh>` water at `<T>` °C the fastest speed that runs is `<fastest>` `<unit>`. Choose that speed or slower. — proposed — T8, 2026-12-16 (Ruling 342 item 2, Ruling 343 item 5: a 3D wing point over the speed-over-viscosity limit, refused before anything is staged, with or without `--experiment`; the fastest is rounded down to two decimals so it runs; knots in Studio, the person's units in the Run area, m/s for `cfd-run run --speed`; `RunSetupRefusals.SpeedRefusal`) |
| COPY-1370 | The water is too warm for the mesh at `<speed>` `<unit>` and `<angle>`°: in `<salt or fresh>` water at `<T>` °C the fastest speed that runs at `<angle>`° is `<fastest>` `<unit>`. Choose that speed or slower. — proposed — FR-135, 2026-12-16 (Ruling 351: a 3D wing point above 3° and up to 6° over the speed-over-viscosity limit divided by 1.06, refused before anything is staged; the fastest at this angle is rounded down to two decimals so it runs; COPY-1200 stays the text at 3° or less; `RunSetupRefusals.SpeedRefusal`) |
| COPY-1371 | At 3° or less, `<speed>` `<unit>` runs. — proposed — FR-135, 2026-12-16 (Ruling 351 condition "where true, that 3° or less runs at this speed": added after COPY-1370 only when the asked speed is within the limit at 3° or less; `RunSetupRefusals.SpeedRefusal`) |
| COPY-1201 | The solver cannot keep runs in `<folder>`: OpenFOAM cannot read a path with `<an apostrophe (')>` in it. Name another folder with --runs. — proposed — T8, 2026-12-16 (Ruling 344 items 2 and 4: `cfd-run run --runs` names a folder holding a character OpenFOAM's `fileName::valid` refuses; `RunSetupRefusals.RunsFolderRefusal`) |
| COPY-1202 | The solver cannot keep runs in `<folder>`: OpenFOAM cannot read a path with `<an apostrophe (')>` in it. Choose a folder whose path has no such character: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>. — proposed — T8, 2026-12-16; W2-R2, 2026-12-16 (FR-117, Ruling 344 items 4 and 5: the app now has a runs-folder choice, so the refusal says where it is made; it retires Ruling 345 item 5's interim text, which said the app keeps runs inside the Windows user folder and that Studio and the Run area cannot change the runs folder yet. The console flag stays for `cfd-workbench studio` on the command line. The product runs root: Studio `/solve confirm` in the window and console, the Run area's banner and its runs-folder panel, Studio's setup card and the guided check; `RunSetupRefusals.RunsFolderRefusal`) |
| COPY-1203 | This is outside what the wing run was checked at: at speeds that take the thinner wall layer it was checked at 3° in salt water at 15 °C, and never above 6°. It can fail its wall check or not converge, and that shows only at the end. — retired — t2b-fr160-envelope-unlock, 2026-12-21 (Ruling 372: stale "never above 6°" claim retired once `CheckedWingEnvelope.WarmWaterBase` -4°..+10° unlocked; replaced by COPY-1557 / COPY-1558) (was: proposed — T8, 2026-12-16 (Ruling 343 item 4: a point above 6° whose speed over viscosity takes the thin first cell; a note, not a refusal; replaces COPY-1073; after the started line; CFD lens; `StudioSolvePlan.CheckedOn`)) |
| COPY-1204 | Run beyond the checked limit: no run this fast for the mesh in this water has passed its wall check. Read the result as a test of the limit, not as a checked result. — proposed — T8, 2026-12-16 (Ruling 345 item 2: `cfd-run run --beyond-checked-limit`, console only; the run record's first event (code CFD-SETUP-BEYOND-LIMIT) and the result's `beyondCheckedLimit`; `RunSetupRefusals.BeyondLimitLabel`) |
| COPY-1220 | Already done; setup checked it on this computer. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: a step whose own check finds its work done is skipped; `SetupRunCopy.AlreadyDone`) |
| COPY-1221 | Windows turned on WSL. It needs a restart to finish. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: the one elevated step's outcome; `SetupRunCopy.WslTurnedOn`) |
| COPY-1222 | Restart Windows, then open CFD Workbench and continue setup. Setup continues where it stopped; it never restarts Windows itself. — proposed — T9, 2026-12-16 (Ruling 340, FR-113, Ruling 346: the restart step's stop line and the Needs-restart body; `SetupRunCopy.RestartNeeded`) |
| COPY-1223 | The solver set up by hand ({0}) is used as it is. Setup does not change it. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: a hand-installed distro is used read-only; `SetupRunCopy.HandInstalledFormat`) |
| COPY-1224 | A Linux named {0} is already on this computer, and setup did not make it. Setup leaves it as it is and stops here. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: the target name is taken; cause wsl.name-taken; `SetupRunCopy.NameTakenFormat`) |
| COPY-1225 | Setup needs {0} GB free on this drive and finds {1} GB. Nothing was downloaded. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: free disk checked before the download; `SetupRunCopy.DiskLowFormat`) |
| COPY-1226 | Setup could not read the free space on this drive, so it did not start the download. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: free disk could not be read, so nothing is downloaded; `SetupRunCopy.DiskUnknown`) |
| COPY-1227 | The package source's signing key did not match the tested key, so setup did not use it. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: the package signing key's fingerprint differs from the pin; `SetupRunCopy.KeyMismatch`) |
| COPY-1228 | Stopped by you. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: Stop or Ctrl+C ends the step; `SetupRunCopy.StoppedByYou`) |
| COPY-1229 | Removed {0}, which this run made. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: a failed or stopped run removes only what it made; `SetupRunCopy.RemovedByRunFormat`) |
| COPY-1230 | Done in {0} s. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: each step's time on the normal path; `SetupRunCopy.DoneInFormat`) |
| COPY-1231 | {0} MB downloaded. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: each step's bytes on the normal path; `SetupRunCopy.DownloadedFormat`) |
| COPY-1232 | Setup is already running in another window. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: another setup run holds the lock; `SetupRunCopy.BusyElsewhere`) |
| COPY-1233 | Setup made nothing here to remove. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: Remove finds nothing setup made; `SetupRunCopy.NothingToRemove`) |
| COPY-1234 | Removed {0}. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: Remove's outcome; `SetupRunCopy.RemovedFormat`) |
| COPY-1235 | Setup did not make {0}, so it leaves it as it is. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: Remove refuses a distro setup did not make; `SetupRunCopy.NotMadeBySetupFormat`) |
| COPY-1236 | Stop — proposed — T9, 2026-12-16 (Ruling 340, FR-113: the window's Stop button while a step runs; `SolverSetupCopy.StopRunButton`) |
| COPY-1237 | Step {0} of {1}: {2}… — proposed — T9, 2026-12-16 (Ruling 340, FR-113: the running step in the window; `SolverSetupCopy.RunProgressFormat`) |
| COPY-1238 | {0} of {1} MB — proposed — T9, 2026-12-16 (Ruling 340, FR-113: the running download's bytes in the window; `SolverSetupCopy.RunBytesFormat`) |
| COPY-1239 | This app does not run this route's steps yet. Choose the WSL route under Other options. — proposed — T9, 2026-12-16 (Ruling 340, FR-113: the SU2 route, which the app does not run yet; `SolverSetupCopy.RouteNotRunHere`) |
| COPY-1240 | Setup keeps the downloaded Ubuntu image ({0} MB) to continue from it. It is deleted when the solver passes its check. — proposed — T9, 2026-12-16 (Ruling 346 D3: the cache's size, shown while the image exists; `SolverSetupCopy.CacheSizeFormat`) |
| COPY-1250 | The record of sweep {0} cannot be read as it was written, so it is not run or changed. Start a new sweep with /solve sweep. — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: a study whose ledger or definition fails its check, STU-STUDY-DAMAGED; `StudioStudyCopy.Damaged`) |
| COPY-1251 | did not converge — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: a speed's gap on the curve and in the table; `StudioStudyCopy.GapNotConverged`) |
| COPY-1252 | still solving — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: a speed's gap while its point solves; `StudioStudyCopy.GapRunning`) |
| COPY-1253 | not run yet — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: a speed's gap before its point runs; `StudioStudyCopy.GapNotRun`) |
| COPY-1254 | Disk: {0} run(s) need about {1} GB; {2} GB is free. — proposed — W2-S, 2026-12-16 (Ruling 347 condition 2: the disk check said before the first point, 3.8 GB a point, 4.8 GB on the thin first cell; `StudioStudyCopy.DiskEnough`) |
| COPY-1255 | Not started: {0} run(s) need about {1} GB of disk and only {2} GB is free. Free some space, then type /solve resume. — proposed — W2-S, 2026-12-16 (Ruling 347 condition 2: refused before the first point, a pause before a later one, STU-STUDY-DISK; `StudioStudyCopy.DiskShort`) |
| COPY-1256 | Not started: {0} run(s) need about {1} GB of disk, and the free space could not be read. — proposed — W2-S, 2026-12-16 (Ruling 347 condition 2: a disk that cannot be read refuses too; `StudioStudyCopy.DiskUnknown`) |
| COPY-1257 | A sweep runs 2 to {0} speeds; this one has {1}. For example: /solve sweep --speeds 10..30/5 --hold 90kg — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: STU-STUDY-COUNT; `StudioSweepCopy.Count`) |
| COPY-1258 | There is no unfinished sweep to go on with. Start one with /solve sweep. — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: /solve resume or /solve pause with no sweep, STU-STUDY-NONE; `StudioSweepCopy.NoStudy`) |
| COPY-1259 | This sweep was set up for another version of the foil. Open that version to go on with it, or start a new sweep with /solve sweep. — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: resume on a different surface, STU-STUDY-CHANGED; `StudioSweepCopy.FoilChanged`) |
| COPY-1260 | This point can no longer be built as it was set up: the mesh or the stop limits have changed since. Start a new sweep with /solve sweep. — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: a case whose run key no longer matches; `StudioSweepCopy.CaseChanged`) |
| COPY-1261 | This computer's solver is not ready ({0}). Run solver-setup first. — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: the queue's substrate refusal, STU-SOLVER-UNAVAILABLE; `StudioSweepCopy.SolverNotReady`) |
| COPY-1262 | {0} kn at {1}° already has a result that passed the convergence check, from sweep {2}: it is used, not run again. — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: skip-done across sweeps by run key; `StudioSweepCopy.Reused`) |
| COPY-1263 | A point stopped before it ended: it starts again from the beginning. / {0} points stopped before they ended: they start again from the beginning. — proposed — W2-S, 2026-12-16 (Ruling 347 condition 3, Ruling 348 (b): resume restarts an unfinished case, no checkpoint resume until FR-071; `StudioSweepCopy.Restarting`) |
| COPY-1264 | its record does not match what was written — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: a speed's gap when its run copy fails its content hash; `StudioStudyCopy.GapDamaged`) |
| COPY-1265 | This sweep is already running in another window or console. Type /solve pause there, or wait for it to end. — proposed — W2-S, 2026-12-16 (Ruling 347, item 25: one runner per study, STU-STUDY-BUSY; `StudioStudyCopy.Busy`) |
| COPY-1266 | interrupted with no result; replaced by attempt {0} — proposed — W2-S, 2026-12-16 (Ruling 348 (b): the reason on an attempt a restart ended, STU-STUDY-RESTART; `StudioSweepCopy.Interrupted`) |
| COPY-1267 | Not resumed: it could not be checked whether a solver is still running {0} kn. Check that no solve is running, then type /solve resume. — proposed — W2-S, 2026-12-16 (Ruling 348 (b): the orphan scan failed, STU-STUDY-SOLVER-LIVE; `StudioSweepCopy.SolverLive`) |
| COPY-1268 | Not resumed: a solver is still running {0} kn (process {1} in the solver's Linux). Wait for it to end, or stop it with /solve stop where it was started. — proposed — W2-S, 2026-12-16 (Ruling 348 (b): the orphan scan found a process, STU-STUDY-SOLVER-LIVE; the scan returns ids only; `StudioSweepCopy.SolverLive`) |
| COPY-1269 | {0} goes with /solve sweep, for example /solve sweep --speeds 10..30/5 --hold 90kg. — proposed — W2-S, 2026-12-16 (item 25: a sweep flag after another action; `StudioSlashCommandParser`) |
| COPY-1270 | --speeds takes 2 to {0} speeds in knots, as a list (10,15,25) or a range with a step (10..30/5). — proposed — W2-S, 2026-12-16 (item 25: `StudioSlashCommandParser.ParseSweepSpeeds`) |
| COPY-1271 | --hold takes a load, for example 90kg or 880N. / --angle takes an angle, for example 3deg. — proposed — W2-S, 2026-12-16 (item 25: `StudioSlashCommandParser`) |
| COPY-1272 | A sweep holds a load or keeps an angle, not both. — proposed — W2-S, 2026-12-16 (item 25: `StudioSlashCommandParser`) |
| COPY-1273 | --on-fail must be next or stop. — proposed — W2-S, 2026-12-16 (item 25: `StudioSlashCommandParser`) |
| COPY-1274 | A sweep takes its speeds from --speeds, for example /solve sweep --speeds 10..30/5 --hold 90kg. — proposed — W2-S, 2026-12-16 (item 25: --points after sweep; `StudioSlashCommandParser`) |
| COPY-1275 | A sweep needs its speeds and an angle or a load, for example /solve sweep --speeds 10..30/5 --hold 90kg. — proposed — W2-S, 2026-12-16 (item 25: `StudioSlashCommandParser`) |
| COPY-1276 | Sweep {0}: {1} speeds ({2} kn) {holding N kg / at A°}, one after another, about {3} hours. A point that does not converge is shown as a gap, and the sweep goes on. / A point that does not converge ends the sweep. Type /solve pause to stop after a point, /solve resume to go on later. — proposed — W2-S, 2026-12-16 (item 25: the confirm's receipt; `StudioSweepCopy.Started`) |
| COPY-1277 | Sweep {0} goes on: {1} of {2} points have a result. A point that had started begins again from its start. — proposed — W2-S, 2026-12-16 (Ruling 347 condition 3: /solve resume; `StudioSweepCopy.Resuming`) |
| COPY-1278 | Pause asked: sweep {0} stops after the point it is solving. Type /solve resume to go on. — proposed — W2-S, 2026-12-16 (item 25: /solve pause; `StudioSweepCopy.PauseAsked`) |
| COPY-1279 | Sweep {0}: {1} of {2} points have a result{. / , paused. / , stopped.} — proposed — W2-S, 2026-12-16 (item 25: /solve status; `StudioSweepCopy.Status`) |
| COPY-1280 | Sweep {0}: {1} of {2} points passed the convergence check. — proposed — W2-S, 2026-12-16 (item 25: the queue finished; `StudioSweepCopy.Ended`) |
| COPY-1281 | Sweep {0}: {1} of {2} points passed the convergence check. Paused: {COPY-1255} — proposed — W2-S, 2026-12-16 (Ruling 347 condition 2: paused for disk before a later point; `StudioSweepCopy.Ended`) |
| COPY-1282 | Sweep {0}: {1} of {2} points passed the convergence check. Paused; type /solve resume to go on. — proposed — W2-S, 2026-12-16 (item 25: `StudioSweepCopy.Ended`) |
| COPY-1283 | Sweep {0}: {1} of {2} points passed the convergence check. Stopped; the point that was solving has no result. Type /solve resume to go on. — proposed — W2-S, 2026-12-16 (item 25: /solve stop; `StudioSweepCopy.Ended`) |
| COPY-1284 | Sweep {0}: {1} of {2} points passed the convergence check. Ended at a point that did not converge, as set up (--on-fail stop). — proposed — W2-S, 2026-12-16 (item 25: `StudioSweepCopy.Ended`) |
| COPY-1285 | Sweep {0}: {1} of {2} points passed the convergence check. Ended: a point could not start. {3} — proposed — W2-S, 2026-12-16 (item 25: `StudioSweepCopy.Ended`) |
| COPY-1286 | {speed} kn  {angle}°  Cl {0.0000}  Cd {0.00000}  L/D {0.0} — proposed — W2-S, 2026-12-16 (item 25: one table row per speed; L/D is the point's mean Cl over its mean Cd; `StudioSweepCopy.Table`) |
| COPY-1287 | {speed} kn  {angle}°  no point: {COPY-1251/1252/1253/1264} — proposed — W2-S, 2026-12-16 (item 25: a gap row; `StudioSweepCopy.Table`) |
| COPY-1288 | No point of this sweep has passed the convergence check yet, so there is no curve. — proposed — W2-S, 2026-12-16 (item 25: the speed curve's empty state in the side pane; `StudioSweepCopy.CurveNote`) |
| COPY-1289 | L/D by speed: {0} of {1} speeds have a point that passed the convergence check. A gap marks a speed with no point; the run stream says why. — proposed — W2-S, 2026-12-16 (item 25: the speed curve's note; `StudioSweepCopy.CurveNote`) |
| COPY-1290 | Runs are kept in {0}. — proposed — W2-R2, 2026-12-16 (FR-117: the runs folder where a run is set up, a chosen one; `RunCopy.RunsFolderShown`) |
| COPY-1291 | Runs are kept in {0} (the default folder). — proposed — W2-R2, 2026-12-16 (FR-117: the same, with no choice made; `RunCopy.RunsFolderShown`) |
| COPY-1292 | Change runs folder… — proposed — W2-R2, 2026-12-16 (FR-117: opens the folder picker, in the Run area and Studio's setup card; `RunCopy.ChangeRunsFolderButton`) |
| COPY-1293 | Use the default folder — proposed — W2-R2, 2026-12-16 (FR-117: forgets the choice; shown only when a folder is chosen; `RunCopy.UseDefaultRunsFolderButton`) |
| COPY-1294 | New runs are kept in {0}. Earlier runs stay where they are. The newest 3 runs per wing are kept whole; above 20 GB, older runs lose their heavy mesh, processor, and time files oldest-first, while run records, logs, and flow bundles stay. — proposed — W2-R2, 2026-12-16; t6-refusals-fr136-t2b, 2026-12-19 (FR-117, FR-125, Ruling 333 D6, Ruling 362: after a folder is chosen, states that earlier runs stay where they are and states the retention rule in plain words; `RunCopy.RunsFolderChanged`) |
| COPY-1295 | The solver cannot keep runs in `<folder>`: OpenFOAM cannot read a path with `<an apostrophe (')>` in it. Choose a folder whose path has no such character. — proposed — W2-R2, 2026-12-16 (FR-117, Ruling 344: a folder being chosen is checked when chosen and not remembered when refused; `RunSetupRefusals.RunsFolderRefusal` with `RunsFolderChoice.Chosen`) |
| COPY-1296 | Choose a folder with its full path, starting with a drive letter. — proposed — W2-R2, 2026-12-16 (FR-117: a chosen folder that is not a full path; `RunsFolderSetting.RunsFolderNotFull`) |
| COPY-1297 | The runs folder you chose could not be read back, so runs are kept in the default folder. Choose the folder again. — proposed — W2-R2, 2026-12-16 (FR-117: the remembered choice cannot be read; runs fall back to the default; `RunCopy.RunsFolderUnreadable`) |
| COPY-1298 | Choose the folder to keep CFD runs in — proposed — W2-R2, 2026-12-16 (FR-117: the folder picker's title; `RunCopy.RunsFolderPickerTitle`) |
| COPY-1299 | New runs are kept in the default folder again. Earlier runs stay where they are. — proposed — W2-R2, 2026-12-16 (FR-117: after Use the default folder; `RunCopy.RunsFolderBackToDefault`) |
| COPY-1300 | The runs folder was not changed: {0} — proposed — W2-R2, 2026-12-16 (FR-117: the choice could not be written; `RunCopy.RunsFolderNotSaved`) |
| COPY-1301 | What setup does — proposed — W2-R2, 2026-12-16 (FR-119, Ruling 346 item 2: the heading of the whole list, shown before any step runs; `SolverSetupCopy.PlanHeading`) |
| COPY-1302 | Run all remaining steps runs these steps in order. Each step first checks whether it is already done. Setup stops only for a licence for you to accept, for the Windows administrator prompt, for a restart, or when a step fails. You can also start one step at a time. — proposed — W2-R2, 2026-12-16 (FR-119, Ruling 346 item 2: what one action does and where it stops; `SolverSetupCopy.PlanLead`) |
| COPY-1303 | Run all remaining steps — proposed — W2-R2, 2026-12-16 (FR-119, Ruling 346 item 2: the one action; `SolverSetupCopy.RunAllButton`) |
| COPY-1304 | I accept — run all remaining steps — proposed — W2-R2, 2026-12-16 (FR-119, Ruling 346 item 2: the same action on the card that shows a licence; the click accepts that licence only, recorded as the consent's terms copy; `SolverSetupCopy.AcceptAndRunAllButton`) |
| COPY-1305 | Setup stopped at step {0}, {1}: read its licence, then choose I accept — run all remaining steps. — proposed — W2-R2, 2026-12-16 (FR-119: the run stopped for a licence; `SolverSetupCopy.StoppedForLicenceFormat`) |
| COPY-1306 | Licence: {0}, shown at this step for you to accept — proposed — W2-R2, 2026-12-16 (FR-119: a step's licence in the list; `SolverSetupCopy.PlanLicenceFormat`) |
| COPY-1307 | Done — proposed — W2-R2, 2026-12-16 (FR-119: a step in the list whose work is done; `SolverSetupCopy.PlanDone`) |
| COPY-1308 | {0} download — proposed — W2-R2, 2026-12-16 (FR-119: a step's download size in the list, for this computer's processor; `SolverSetupCopy.PlanDownloadFormat`) |
| COPY-1309 | The solver cannot keep runs in `<folder>`: runs are kept on a drive of this computer, in a folder whose path starts with a drive letter, such as C:\CFD runs, and has no ".." in it. Then, by surface: Name another folder with --runs. (`cfd-run run`) · Choose another folder. (when chosen) · Choose another folder: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>. (the product root) — proposed — W2-R2, 2026-12-16 (Security lens C1 on FR-117: a network share, a device path, a WSL path, a path with ".." or a network drive, refused when chosen, when read and at the run's start before retention, as the WSL path rule refuses it only at staging; `RunSetupRefusals.RunsFolderRefusal`, `RunSetupRefusals.IsOnALocalDrive`) |
| COPY-1310 | The solver finished, but rebuilding its result (reconstructPar) failed with code `<code>`. — proposed — W2-R1, 2026-12-16 (FR-114: the record of a 3D wing run whose solver ended cleanly but whose rebuild step failed names that step, not the solver; `CfdWorkbench.Analysis/CfdRun/ICfdRunSubstrate.cs` `ReconstructFailedFormat`) |
| COPY-1330 | ended without a result — proposed — W2-S S-b, 2026-12-16 (item 28: a revision's gap in the CFD compare when its run failed, was stopped or was refused; `StudioCompareCopy.GapEnded`) |
| COPY-1331 | Lift over drag by speed, {0} and {1} — proposed — W2-S S-b, 2026-12-16 (item 28: the CFD compare's chart title; `StudioCompareCopy.ChartTitle`) |
| COPY-1332 | Only 3D CFD results that passed their checks, {0} and {1} on the same axes. A speed without one is a gap with its reason. — proposed — W2-S S-b, 2026-12-16 (item 28: the CFD compare's note; `StudioCompareCopy.ChartNote`) |
| COPY-1333 | Neither {0} nor {1} has a 3D CFD result that passed its checks yet. Solve each revision, then compare. — proposed — W2-S S-b, 2026-12-16 (item 28: the compare when nothing converged; `StudioCompareCopy.NoConverged`) |
| COPY-1334 | No result: {0} — proposed — W2-S S-b, 2026-12-16 (items 16 and 28: a gap's value in the table, before its reason; `StudioTableTwin.NoResult`) |
| COPY-1335 | The brief has a value to fix before its requirements are met. — proposed — W2-S S-b, 2026-12-16 (item 29: P1 while the brief does not validate; `StudioGateCopy.P1BriefError`) |
| COPY-1336 | The brief's {0} tension is open: answer its question, skip it to keep it flagged, or change a target. · The brief's {0} tensions are open: answer their questions, skip them to keep them flagged, or change a target. — proposed — W2-S S-b, 2026-12-16 (item 29: P1 while a tension is neither resolved nor flagged; {0} is "takeoff lift", "stiffness" or both; `StudioGateCopy.P1TensionOpen`) |
| COPY-1337 | Design brief recorded; no tension is open. — proposed — W2-S S-b, 2026-12-16 (item 29: P1 met; `StudioGateCopy.P1Met`) |
| COPY-1338 | Design brief recorded; 1 tension is kept as flagged. · Design brief recorded; {0} tensions are kept as flagged. — proposed — W2-S S-b, 2026-12-16 (item 29: P1 met with flagged tensions; `StudioGateCopy.P1MetFlagged`) |
| COPY-1339 | Geometry passed its shape checks and sizing ran for this revision. — proposed — W2-S S-b, 2026-12-16 (item 29: P2 met; `StudioGateCopy.P2Met`) |
| COPY-1340 | Geometry passed its shape checks; sizing has not run for this revision yet. — proposed — W2-S S-b, 2026-12-16 (item 29: P2 before sizing, in the ledger's own fallback and the console; `StudioProofLedger.P2SizingNotRun`) |
| COPY-1341 | Geometry has not passed its shape checks. — proposed — W2-S S-b, 2026-12-16 (item 29: P2 refused; `StudioGateCopy.P2NotCertified`) |
| COPY-1342 | The table does not show the plotted values exactly; the verdict waits until they agree. — proposed — W2-S S-b, 2026-12-16 (item 16: P5 held by the parity check; `StudioGateCopy.P5TableDiffers`) |
| COPY-1343 | The verdict quotes {0}, which the table and the results do not show. — proposed — W2-S S-b, 2026-12-16 (item 16: P5 held by the numeral check; `StudioGateCopy.P5Ungrounded`) |
| COPY-1344 | Run {0} · Revision {0} · Surface {0} · Mesh {0} · Written at time {0} (a checkpoint while solving, not the end of the run) · Solver {0} · Turbulence model {0} · Speed {0} kn at {1}° · Water {0} kg/m³, vapour pressure {1} Pa, depth {2} m / not set — proposed — W2-S S-b, 2026-12-16 (item 30, UX-STU-4: a run's nine-field lineage, one line each, in the proof indicator's and the point chips' tooltips; `StudioProvenanceText.Lines`) |
| COPY-1345 | Revise — proposed — W2-S S-b, 2026-12-16 (item 30, UX-STU-3: the action on an answered brief question's row; `StudioCopy.ReviseAction`) |
| COPY-1346 | The question is open again: answer it to revise the brief. Results from before read out of date. — proposed — W2-S S-b, 2026-12-16 (item 30: the receipt of a revise; `StudioCopy.ReviseReceipt`) |
| COPY-1347 | Out of date: a brief answer was revised after this result. — proposed — W2-S S-b, 2026-12-16 (item 30: P3 to P5 after a revised answer, derived from the revise turn; `StudioGateCopy.OutOfDateAfterRevision`) |
| COPY-1348 | {0} Press Enter to show it whole. — proposed — W2-S S-b, 2026-12-16 (item 30, UX-STU-1: a one-line receipt's accessible name; `StudioCopy.ReceiptName`) |
| COPY-1349 | Plotted values — proposed — W2-S S-b, 2026-12-16 (item 16: the Table view's section of every shown plot's values; `StudioWorkspaceView.axaml`) |
| COPY-1350 | {0}: {1} and {2} — proposed — W2-S S-b, 2026-12-16 (item 16: a plot's heading in Plotted values: its title and its axes; `StudioCopy.PlottedHead`) |
| COPY-1351 | No plot is shown, so there are no plotted values. — proposed — W2-S S-b, 2026-12-16 (item 16: Plotted values when no plot is shown; `StudioCopy.NoPlotShown`) |
| COPY-1352 | Revise: {0} — proposed — W2-S S-b, 2026-12-16 (item 30: the stream line of a revise, naming the answer revised; `StudioCopy.ReviseCommand`) |
| COPY-1353 | different angle — proposed — W2-S S-b, 2026-12-16 (Ruling 350 A a: a compare gap where the other revision ran that speed and water only at another fixed angle; `StudioCompareCopy.GapDifferentAngle`) |
| COPY-1354 | not compared: {label} lift is {±0.0} % off the load[ and …], more than {0.5} % — proposed — W2-S S-b, 2026-12-16 (Ruling 350 A a: a held-load pair flagged when a run's 3D lift misses its load by more than the provisional 0.5 %; `StudioCompareCopy.LoadMissed`) |
| COPY-1355 | at {0.00}° — proposed — W2-S S-b, 2026-12-16 (Ruling 350 A a: a compared point's fixed-angle trim; `StudioCompareCopy.TrimAngle`) |
| COPY-1356 | holding {0.#} kg — proposed — W2-S S-b, 2026-12-16 (Ruling 350 A a: a compared point's held-load trim; `StudioCompareCopy.TrimHeld`) |
| COPY-1357 | The live run curves (residuals, lift and drag by iteration) are not in this table. — proposed — W2-S S-b, 2026-12-16 (Ruling 350 A c: what Plotted values leaves out; docs/notes/decision-studio-plotted-values-scope.md; `StudioCopy.PlottedScope`) |
| COPY-1358 | Run curves — proposed — W2-S S-b, 2026-12-16 (Ruling 350 B: the side pane's selector, first option; `StudioCopy.SidePaneRunCurves`) |
| COPY-1359 | Speed curve — proposed — W2-S S-b, 2026-12-16 (Ruling 350 B: the side pane's selector, second option; `StudioCopy.SidePaneSpeedCurve`) |
| COPY-1360 | Pressure at the slice — proposed — W2-S S-b, 2026-12-16 (Ruling 350 B: the side pane's selector, third option; `StudioCopy.SidePanePressure`) |
| COPY-1361 | No speed curve yet. A sweep draws lift over drag by speed here: /solve sweep. — proposed — W2-S S-b, 2026-12-16 (Ruling 350 B: the speed curve's empty note; `StudioCopy.SpeedCurveNone`) |
| COPY-1500 | Eval required — proposed — t1-studio-ui, 2026-12-19 (Ruling 356 STU-EVAL: the top status while a key is set and the guided evaluation has not passed; `StudioCopy.EvalRequiredStatus`) |
| COPY-1501 | EVALUATION REQUIRED BEFORE PLAIN-ENGLISH DESIGN — proposed — t1-studio-ui, 2026-12-19 (the eval card's header; `StudioCopy.EvalRequiredHeader`) |
| COPY-1502 | The assistant model \<model\> has not been evaluated yet. Run the evaluation once here to unlock plain-English design turns. Slash commands work now. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalRequiredUnevaluated`) |
| COPY-1503 | The assistant model \<model\> passed only the older proposal evaluation. Run the current evaluation here to unlock plain-English design turns. Slash commands work now. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalRequiredOlderSuite`) |
| COPY-1504 | The assistant model \<model\> did not pass its last evaluation run. Run it again here, or change the model in settings. Slash commands work now. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalRequiredFailed`) |
| COPY-1505 | Run evals now — proposed — t1-studio-ui, 2026-12-19 (the eval card's primary action; `StudioCopy.EvalRunNow`) |
| COPY-1506 | Open settings — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalOpenSettings`) |
| COPY-1507 | Continue offline (slash commands) — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalContinueOffline`) |
| COPY-1508 | RUNNING EVALUATION — proposed — t1-studio-ui, 2026-12-19 (the card's header while the evaluation runs; `StudioCopy.EvalRunningHeader`) |
| COPY-1509 | Evaluating \<model\>: case \<n\> of \<total\>. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalCaseProgress`) |
| COPY-1510 | Evaluation passed for \<model\>. Plain-English design turns are unlocked. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalPassedReceipt`) |
| COPY-1511 | Evaluation finished for \<model\> without a pass. Slash commands still work; settings list the cases that did not pass. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalNotPassedReceipt`) |
| COPY-1512 | Evaluation cancelled. Slash commands still work. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalCancelledReceipt`) |
| COPY-1513 | Add an assistant key in settings before running the evaluation. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalNeedsKey`) |
| COPY-1514 | Cancel evaluation — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalCancel`) |
| COPY-1515 | Continuing offline. Slash commands work; plain-English turns stay locked until the evaluation passes. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.EvalContinueOfflineReceipt`) |
| COPY-1516 | Run the assistant evaluation here to unlock plain-English design turns — proposed — t1-studio-ui, 2026-12-19 (the `/eval` palette line; `StudioCopy.EvalSlashSummary`) |
| COPY-1517 | Resize the prompt and viewer panes. Double-click to reset. — proposed — t1-studio-ui, 2026-12-19 (Ruling 356 STU-SPLIT: the splitter's name and tip; `StudioCopy.SplitterName`) |
| COPY-1518 | Wide prompt — proposed — t1-studio-ui, 2026-12-19 (the 38% and 60% toggle; `StudioCopy.WidePrompt`) |
| COPY-1519 | Hide side pane — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.SidePaneHide`) |
| COPY-1520 | Show side pane — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.SidePaneShow`) |
| COPY-1521 | Inline — proposed — t1-studio-ui, 2026-12-19 (Ruling 356 STU-STREAM: the layout button in Inline; `StudioCopy.PromptLayoutInlineLabel`) |
| COPY-1522 | Docked — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.PromptLayoutDockedLabel`) |
| COPY-1523 | Switch the prompt between inline and docked — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.PromptLayoutToggleName`) |
| COPY-1524 | Prompt layout: \<inline or docked\>. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.LayoutReceipt`) |
| COPY-1525 | Use /layout inline or /layout docked. — proposed — t1-studio-ui, 2026-12-19 (`StudioCopy.LayoutUsage`) |
| COPY-1526 | Show the prompt inline at the end of the stream, or docked at the bottom — proposed — t1-studio-ui, 2026-12-19 (the `/layout` palette line; `StudioCopy.LayoutSlashSummary`) |
| COPY-1527 | Resize the docked prompt. Double-click to fit it to its text. — proposed — t1-studio-ui, 2026-12-19 (Ruling 359: the docked composer's row splitter; `StudioCopy.DockedSplitterName`) |
| COPY-1550 | The solver cannot keep runs in `<folder>`: OpenFOAM can expand `<a dollar sign ($) or a tilde (~)>` in a case path. Name another folder with --runs. — proposed — t6-refusals-fr136-t2b, 2026-12-19 (FR-126, Ruling 362: `cfd-run run --runs` names a folder containing `$` or `~`; code `CFD-SETUP-RUNS-FOLDER-EXPANSION`; `RunSetupRefusals.CheckRunsFolder`) |
| COPY-1551 | The solver cannot keep runs in `<folder>`: OpenFOAM can expand `<a dollar sign ($) or a tilde (~)>` in a case path. Choose a folder whose path has no dollar sign or tilde. — proposed — t6-refusals-fr136-t2b, 2026-12-19 (FR-126, Ruling 362: a folder being chosen in the app contains `$` or `~`; not remembered; code `CFD-SETUP-RUNS-FOLDER-EXPANSION`; `RunSetupRefusals.CheckRunsFolder`) |
| COPY-1552 | The solver cannot keep runs in `<folder>`: OpenFOAM can expand `<a dollar sign ($) or a tilde (~)>` in a case path. Choose a folder whose path has no dollar sign or tilde: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>. — proposed — t6-refusals-fr136-t2b, 2026-12-19 (FR-126, Ruling 362: the product runs root contains `$` or `~`; code `CFD-SETUP-RUNS-FOLDER-EXPANSION`; `RunSetupRefusals.CheckRunsFolder`) |
| COPY-1553 | The chosen runs folder `<folder>` is no longer on this computer. Restore the folder, choose another runs folder with Change runs folder, or switch back to the default folder. — proposed — t6-refusals-fr136-t2b, 2026-12-19 (FR-128, Ruling 362: a user-chosen runs folder disappeared from disk before run start; refused before retention or staging; code `CFD-SETUP-RUNS-FOLDER-MISSING`; `RunSetupRefusals.MissingChosenRunsFolderRefusal`) |
| COPY-1554 | The water is too warm for the checked mesh at `<speed>` `<unit>`: in `<salt or fresh>` water at `<T>` °C the fastest speed in the checked envelope is `<fastest>` `<unit>`. Choose that speed or slower. — live — t2b-fr160-envelope-unlock, 2026-12-21 (Ruling 372: active live on every 3D wing surface under `CheckedWingEnvelope.WarmWaterBase`; `RunSetupRefusals.SpeedRefusal`, code `CFD-SETUP-SPEED` / `STU-SOLVE-SPEED`; was pre-staged in t6-refusals-fr136-t2b, Ruling 358, Ruling 362) |
| COPY-1555 | Angle `<angle>`° is outside the checked 3D wing range (-4° to 10°). Choose an angle from -4° to 10°. — live — t2b-fr160-envelope-unlock, 2026-12-21 (Ruling 372: active live on every 3D wing surface under `CheckedWingEnvelope.WarmWaterBase`; `RunSetupRefusals.SpeedRefusal`, code `CFD-SETUP-SPEED` / `STU-SOLVE-SPEED`; was pre-staged in t6-refusals-fr136-t2b, Ruling 358, Ruling 362) |
| COPY-1556 | Between -3° and 3°, `<speed>` `<unit>` runs. — proposed — t6-refusals-fr136-t2b, 2026-12-19 (FR-136, Ruling 362: symmetric companion to COPY-1371 appended after COPY-1370 when a negative angle in [-6°, -3°) is refused but the asked speed runs within [-3°, +3°]; `RunSetupRefusals.SpeedRefusal`) |
| COPY-1557 | The wing run was checked on the example and tapered wings up to 25 knots, from -4° to 10°, in salt and fresh water up to 24.5 °C. Another wing shape or condition can still fail its mesh or wall checks, or not reach the convergence target. — live — t2b-fr160-envelope-unlock, 2026-12-21 (Ruling 372: replaces COPY-1074 / COPY-1203 in `StudioSolvePlan.CheckedOn` for points inside `CheckedWingEnvelope.WarmWaterBase` and above-25 kn experiments at \|α\| ≤ 3°; notes non-reference wing risk from FR-083; LAB-01 & FR-020 clean) |
| COPY-1558 | Above 25 knots, the wing run was checked on two reference wings at 3° in salt water at 15 °C only. Another angle, water, or wing shape above 25 knots can fail its mesh or wall checks, or not reach the convergence target, and that shows only at the end. — live — t2b-fr160-envelope-unlock, 2026-12-21 (Ruling 372: replaces COPY-1203 in `StudioSolvePlan.CheckedOn` for `--experiment` speeds > 25..30 kn at \|α\| > 3° within `WarmWaterBase.MaxSpeedOverViscosity` in cool water; LAB-01 & FR-020 clean) |
| COPY-1570 | Compile a multi-section wing brief, strategize archetypes, run goal-seek, or promote a candidate — proposed — t3b-wing-studio-seam, 2026-12-19 (Rulings 356 & 357 SEAM-WING-01: `/wing` palette line; `StudioCopy.WingSlashSummary`) |
| COPY-1571 | Compile an operating-envelope brief for multi-section wing design — proposed — t3b-wing-studio-seam, 2026-12-19 (`/wing brief` palette line; `StudioCopy.WingBriefSlashSummary`) |
| COPY-1572 | Synthesize distinct multi-section wing archetypes from the active brief — proposed — t3b-wing-studio-seam, 2026-12-19 (`/wing strategize` palette line; `StudioCopy.WingStrategizeSlashSummary`) |
| COPY-1573 | Run multi-fidelity Tier-2 Pareto screening across strategy archetypes — proposed — t3b-wing-studio-seam, 2026-12-19 (`/wing goal-seek` palette line; `StudioCopy.WingGoalSeekSlashSummary`) |
| COPY-1574 | Verify and load a wing candidate into the active design as one undo step — proposed — t3b-wing-studio-seam, 2026-12-19 (`/wing promote` palette line; `StudioCopy.WingPromoteSlashSummary`) |
| COPY-1575 | Show /wing subcommands and workflow steps — proposed — t3b-wing-studio-seam, 2026-12-19 (`/wing help` palette line; `StudioCopy.WingHelpSlashSummary`) |
| COPY-1576 | Wing workflow commands: `/wing brief`, `/wing strategize`, `/wing goal-seek`, `/wing promote <slug>`. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingHelpText`) |
| COPY-1577 | Compile a wing brief first with /wing brief before running /wing strategize. (When newer words ended a brief: Your words changed since the last brief. Run /wing brief, then `<command>`.) — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingNoBriefYet`; the second text CN r4, 2026-12-30, `StudioCopy.WingBriefIsOlder`) |
| COPY-1578 | Run /wing brief and /wing strategize before running /wing goal-seek. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingNoStrategyYet`) |
| COPY-1579 | Run /wing goal-seek before promoting a candidate with /wing promote \<slug\>. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingNoCandidatesYet`) |
| COPY-1580 | Candidate '\<slug\>' was not found in the active goal-seek results. Available slugs: \<list\>. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingCandidateNotFound`) |
| COPY-1581 | SYNTHESIZING MULTI-SECTION WING STRATEGY — proposed — t3b-wing-studio-seam, 2026-12-19 (busy card header; `StudioCopy.WingBusyStrategizeHeader`) |
| COPY-1582 | Evaluating local section envelopes and synthesizing wing archetypes… — proposed — t3b-wing-studio-seam, 2026-12-19 (busy card phase; `StudioCopy.WingBusyStrategizePhase`) |
| COPY-1583 | RUNNING MULTI-FIDELITY WING GOAL-SEEK — proposed — t3b-wing-studio-seam, 2026-12-19 (busy card header; `StudioCopy.WingBusyGoalSeekHeader`) |
| COPY-1584 | Measuring `<count>` recipe(s) at the speeds of your brief… — proposed — t3b-wing-studio-seam, 2026-12-19 (busy card phase; `StudioCopy.WingBusyGoalSeekPhase`) |
| COPY-1585 | Cancelled /wing \<step\>. Active wing geometry is unchanged. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingCancelledReceipt`) |
| COPY-1586 | Disclosure: Tier-2 local lattice, strip, panel, and screening proxy estimates only — not a 3D CFD solution and never a structural sign-off. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingTier2Disclosure`) |
| COPY-1587 | Offline deterministic Tier-1 archetype synthesis over local section envelopes; run /wing goal-seek for Tier-2 screening. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingStrategyDisclosure`) |
| COPY-1588 | Promotion refused: candidate source chunks could not be decoded. Active wing is unchanged. — proposed — t3b-wing-studio-seam, 2026-12-19 (ADR-0018 §2 promotion integrity gate; `StudioCopy.WingPromoteChunkRefused`) |
| COPY-1589 | Promotion refused: candidate source digest mismatch detected. Active wing is unchanged. — proposed — t3b-wing-studio-seam, 2026-12-19 (ADR-0018 §2 promotion integrity gate; `StudioCopy.WingPromoteDigestRefused`) |
| COPY-1590 | Promotion refused: candidate source failed geometry checks. Active wing is unchanged. — proposed — t3b-wing-studio-seam, 2026-12-19 (ADR-0018 §2 promotion integrity gate; `StudioCopy.WingPromoteGeometryRefused`) |
| COPY-1591 | Promotion refused: candidate surface digest mismatch detected. Active wing is unchanged. — proposed — t3b-wing-studio-seam, 2026-12-19 (ADR-0018 §2 promotion integrity gate; `StudioCopy.WingPromoteSurfaceHashRefused`) |
| COPY-1592 | No active workbench session is available for promotion. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingPromoteNoController`) |
| COPY-1593 | Candidate '\<slug\>' matches the active wing geometry; no new revision was needed. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingPromoteAlreadyActive`) |
| COPY-1594 | Promoted '\<slug\>' as revision r\<n\> (\<short-hash\>). Use /undo or Ctrl+Z to restore the prior wing in one step. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingPromoteSucceeded`) |
| COPY-1595 | Could not compile wing brief: \<reason\> — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingBriefRefused`) |
| COPY-1596 | Could not complete /wing \<step\>: \<reason\> — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingExecutionRefused`) |
| COPY-1597 | No candidate passed all Tier-2 screening guards within this budget; adjust brief targets or increase --budget. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingGoalSeekNoFeasible`) |
| COPY-1598 | Promotion refused: candidate could not be applied. Active wing is unchanged. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingPromoteGenericRefused`) |
| COPY-1599 | Next step: run /wing promote \<slug\> to load this candidate into the active design. — proposed — t3b-wing-studio-seam, 2026-12-19 (`StudioCopy.WingPromoteNextHint`) |
| COPY-1600 | Out of date: a simulation setup answer was revised after this result. — proposed — t8-studio-grill-p1, 2026-12-19 (FR-132, Ruling 350 A(d): P3 to P5 after a revised sim-setup answer, derived from the sim-revise turn; `StudioGateCopy.OutOfDateAfterSimRevision`) |
| COPY-1601 | The simulation setup question is open again: answer it to revise the setup. Results from before read out of date. — proposed — t8-studio-grill-p1, 2026-12-19 (FR-132, Ruling 350 A(d): receipt of a sim-setup Revise; `StudioCopy.ReviseSimReceipt`) |
| COPY-1602 | Stiffness Sizing / Resolve the bending stiffness tension (sizing estimate only, not a structural sign-off), or keep it flagged. — proposed — t8-studio-grill-p1, 2026-12-19 (FR-131, Ruling 350 A(b): stiffness-tension grill category and fallback prompt; `GrillTreeEngine.EvaluateState`) |
| COPY-1603 | Switch to high-modulus carbon (175 GPa) and 12.0% root thickness — proposed — t8-studio-grill-p1, 2026-12-19 (FR-131, Ruling 350 A(b): stiffness-tension grill resolve option 1; `GrillTreeEngine.StiffnessUpgradeLayupOptionId`) |
| COPY-1604 | Relax tip deflection target to \<= {0}% semispan — proposed — t8-studio-grill-p1, 2026-12-19 (FR-131, Ruling 350 A(b): stiffness-tension grill resolve option 2; `GrillTreeEngine.StiffnessRelaxTargetOptionId`) |
| COPY-1605 | Keep current layup and deflection target (keep tension flagged) — proposed — t8-studio-grill-p1, 2026-12-19 (FR-131, Ruling 350 A(b): stiffness-tension grill explicit flag option; `GrillTreeEngine.StiffnessKeepFlaggedOptionId`) |
| COPY-1630 | Show licence text — proposed — t9-resume-setup-sec, 2026-12-19 (FR-124, Security lens finding 3; `SolverSetupCopy.ShowLicenceHeader`) |
| COPY-1631 | Show licence text ({0}) — proposed — t9-resume-setup-sec, 2026-12-19 (FR-124, Security lens finding 3; `SolverSetupCopy.ShowLicenceHeaderFormat`) |
| COPY-1632 | Open and read each licence above before accepting. — proposed — t9-resume-setup-sec, 2026-12-19 (FR-124, Security lens finding 3; `SolverSetupCopy.ReadLicenceBeforeAcceptHint`) |
| COPY-1660 | Did not pass the convergence check: `<state>` (`<code>`) `<reason>` — proposed — FR-129, 2026-12-20 (the console line for a point whose run did not end Converged, indented under the point's name; replaces "Not converged: ...", which used the claim word without the three-part Converged label; `StudioSolveConsole.Printer.EndedAsync`) |
| COPY-1633 | Licence text is unavailable, so this step cannot be accepted. — proposed — t9-resume-setup-sec, 2026-12-19 (FR-124, Security lens finding 3; `SolverSetupCopy.LicenceTextUnavailableHint`) |
| COPY-1700 | CONFIRM LIVE EVALUATION · BILLED TO YOUR KEY — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-164 pre-eval billable consent header; `StudioCopy.EvalConsentHeader`) |
| COPY-1701 | Model \<model\>. The live evaluation sends \<requests\> requests (\<cases\> cases × \<samples\> samples), billed to your API key. A request that times out is retried up to \<t\> time; a rate-limited request up to \<r\> times, so the total can be higher. Today (UTC): \<used\> / \<cap\> design requests used; the count resets at 00:00 UTC. The daily cap does not stop the evaluation. Nothing is sent until you choose Run live evals. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-164 BYOK meter & request disclosure; `StudioCopy.EvalConsentDetail`) |
| COPY-1702 | Run live evals — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-164 explicit billable eval confirm button; `StudioCopy.EvalRunLive`) |
| COPY-1703 | Review the cost of the live evaluation of \<model\>, then choose Run live evals. Nothing was sent. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-164 typed `/eval` pre-consent receipt; `StudioCopy.EvalConsentReceipt`) |
| COPY-1704 | Preparing the evaluation of \<model\>… — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-163 pre-case-1 eval phase replacing `case 0 of 0`; `StudioCopy.EvalPreparing`) |
| COPY-1705 | The evaluation of \<evaluated\> finished, but the active model is now \<active\>. \<active\> needs its own evaluation. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-163 model-switch eval outcome guard; `StudioCopy.EvalModelChangedReceipt`) |
| COPY-1706 | The evaluation of \<model\> could not reach the model (timeout or connection). No case was judged a failure. Retry, or continue offline. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-163 transport/timeout failure separation; `StudioCopy.EvalTransportFailedReceipt`) |
| COPY-1707 | Retry evaluation — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-163 failed/timed-out eval retry button; `StudioCopy.EvalRetry`) |
| COPY-1708 | ASSISTANT PROPOSAL · GENERATED · NOT APPLIED — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 held CAD edit review card header; `StudioCopy.CadProposalHeader`) |
| COPY-1709 | The assistant proposes \<n\> change(s) to revision r\<r\>: \<ops\>. Generated content can be wrong. Check the before and after values, then apply, correct or reject. Nothing has changed yet. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 held CAD edit summary; `StudioCopy.CadProposalSummary`) |
| COPY-1710 | No measured before/after rows were returned for this proposal. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 empty diff fallback; `StudioCopy.CadProposalNoRows`) |
| COPY-1711 | Apply proposal — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 held CAD edit commit button; `StudioCopy.CadProposalApply`) |
| COPY-1712 | Correct prompt — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 held CAD edit draft-restore button; `StudioCopy.CadProposalCorrect`) |
| COPY-1713 | Reject — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 held CAD edit reject button; `StudioCopy.CadProposalReject`) |
| COPY-1714 | Assistant proposal ready to review. Nothing changed yet. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 held CAD edit receipt; `StudioCopy.CadProposalReadyReceipt`) |
| COPY-1715 | Rejected the assistant proposal. Nothing changed; your prompt is back in the editor. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 reject receipt; `StudioCopy.CadProposalRejectedReceipt`) |
| COPY-1716 | Proposal set aside. Edit your prompt and send it again. Nothing changed. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 correct receipt; `StudioCopy.CadProposalCorrectReceipt`) |
| COPY-1717 | The wing changed after this proposal was made, so it was not applied. Send the prompt again to get a proposal for the current revision. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-165 base-drift refusal; `StudioCopy.CadProposalStaleBase`) |
| COPY-1718 | Sweep of \<n\> points, solved in this order: \<speeds\> kn. \<stop-rule\> Every point uses the other answers of this setup. Yes runs all of them; No discards the sweep. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-162 full multi-speed sweep consent; `StudioCopy.SweepConsentSummary`) |
| COPY-1719 | Earlier setup · P3–P5 out of date — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-161 persistent revised-setup staleness cue; `StudioCopy.SetupStaleTitle`) |
| COPY-1720 | Earlier setup · P3–P5 out of date. \<revised-source\> \<geometry-status\> Confirm the setup and run /solve; only a new matching run brings them up to date. — proposed — t16-studio-p1-intent-eval, 2026-12-20 (FR-161 revised-setup staleness notice; `StudioCopy.SetupStaleNotice`) |
| COPY-1721 | Arrow keys resize. Home resets. — proposed — t16c-studio-p2-polish, 2026-12-20 (FR-166 shared splitter keyboard help text; `StudioCopy.SplitterKeysHelp`) |
| COPY-1722 | Point \<k\> · no flow — proposed — t16c-studio-p2-polish, 2026-12-20 (FR-170 reopened sweep missing/damaged flow bundle gap chip; `StudioCopy.SolvedPointGapChip`) |
| COPY-1723 | Forces kept; the velocity sample failed: \<reason\> The force result above stands. To get the flow pictures, solve this point again. — proposed — t16b-sampling-water-parity, 2026-12-20 (FR-171 Studio window velocity-sample failure repair preserving valid forces; `StudioCopy.FlowSampleFailedReceipt`) |
| COPY-1724 | Forces kept; the velocity sample failed: \<reason\> The force result above stands. To get the flow pictures, solve this point again. — proposed — t16b-sampling-water-parity, 2026-12-20 (FR-171 CLI console velocity-sample failure repair preserving valid forces; `StudioSolveConsole`) |
| COPY-1780 | Council pick — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council convergence pick label; `StudioCopy.CouncilPickLabel`) |
| COPY-1781 | Runner-up — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council convergence runner-up label; `StudioCopy.CouncilRunnerUpLabel`) |
| COPY-1782 | Geometry checked — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 candidate status chip: compiled and assessed, not a 3D CFD result; `StudioCopy.CouncilGeometryCheckedChip`) |
| COPY-1783 | Ruled out — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council convergence ruled-out label; `StudioCopy.CouncilRuledOutLabel`) |
| COPY-1784 | DESIGN COUNCIL · BILLED TO YOUR KEYS — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council batch consent card header; `StudioCopy.CouncilConsentHeader`) |
| COPY-1785 | Sends one shared design packet of \<bytes\> bytes to \<n\> providers. Later stages also send the designs, findings and results of earlier stages, so their requests are larger. The app sets no size limit. Up to \<calls\> model calls; up to \<requests\> requests if each call is retried once. Each request allows up to \<tokens\> output tokens. Nothing is sent until you choose Send council run. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council consent body disclosure; `StudioCopy.CouncilConsentBody`) |
| COPY-1786 | Send council run — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council consent primary action; `StudioCopy.CouncilConsentSendButton`) |
| COPY-1787 | Not now — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council consent secondary action; `StudioCopy.CouncilConsentCancelButton`) |
| COPY-1788 | Stage \<k\> of 4 · \<stage\> · \<provider\> \<done\|running\|unavailable\> … — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council stage progress line; `StudioCopy.CouncilStageProgressLine`) |
| COPY-1789 | RUNNING DESIGN COUNCIL — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council busy card header; `StudioCopy.CouncilBusyHeader`) |
| COPY-1790 | 2-model council (1 seat unavailable) — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 degraded quorum badge; `StudioCopy.CouncilDegradedBadge`) |
| COPY-1791 | Only one evaluated model was available, so \<provider\> \<model\> designed alone. There is no council result. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 fallback to single model; `StudioCopy.CouncilFallbackSingleModel`) |
| COPY-1792 | No evaluated model was available, so the offline design rules made these candidates. Nothing more was sent. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 fallback to offline rules; `StudioCopy.CouncilFallbackOffline`) |
| COPY-1793 | Unevaluated on this model — run its evaluation to add it to the council — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 excluded seat reason; `AssistantCopy.UnevaluatedCouncilReason`) |
| COPY-1794 | \<model\> is set as a fast model, so it cannot design a foil. Choose the provider's frontier model. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 non-frontier model refusal; `AssistantCopy.NonFrontierModelRefusal`) |
| COPY-1795 | Every candidate has a blocking issue, so there is no council pick. The offline baseline is shown for comparison. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 all-vetoed council outcome; `StudioCopy.CouncilAllVetoedNotice`) |
| COPY-1796 | Council run stopped at stage \<k\>. Completed results are kept and nothing more was sent. A request that was already sent may still be billed. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council cancellation notice; `StudioCopy.CouncilCancelledNotice`) |
| COPY-1797 | Blocking issue — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 finding severity label for blocking veto; `StudioCopy.CouncilBlockingIssueLabel`) |
| COPY-1798 | Uncited — no result row backs this finding — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 uncited finding label; `StudioCopy.CouncilUncitedFindingLabel`) |
| COPY-1799 | The coordinator's dismissal of a blocking issue on its own design was not accepted: no recomputed result clears it. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 conflict-of-interest adjudication refusal; `StudioCopy.CouncilCoiDismissalRefused`) |
| COPY-1800 | Council debate provenance — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 expandable debate provenance heading; `StudioCopy.CouncilDebateProvenanceHeading`) |
| COPY-1801 | Designed by \<provider\> \<model\> · reviewed by \<provider\> \<model\> — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 post-Stage-4 attribution line; `StudioCopy.CouncilAttributionLine`) |
| COPY-1802 | Low-order screening only — run /solve to check this wing in 3D — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 candidate tier-honesty caveat; `StudioCopy.CouncilLowOrderCaveat`) |
| COPY-1803 | \<provider\> has used \<used\> of \<cap\> requests today (UTC); a council seat needs up to \<need\>. The count resets at 00:00 UTC. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 per-provider UTC daily cap reached; `StudioCopy.CouncilDailyCapReached`) |
| COPY-1804 | Council — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 settings council section header; `AssistantCopy.CouncilSectionHeading`) |
| COPY-1805 | Choose 2 or 3 evaluated providers. Each designs, then reviews the others' designs. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 settings council roster help; `AssistantCopy.CouncilRosterHelp`) |
| COPY-1806 | Coordinator model — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 settings coordinator label; `AssistantCopy.CoordinatorModelLabel`) |
| COPY-1807 | Decides between findings. It cannot clear a blocking issue on its own design without a recomputed result. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 settings coordinator help; `AssistantCopy.CoordinatorModelHelp`) |
| COPY-1808 | Full run: up to \<calls\> model calls · \<pct\> % of \<provider\>'s daily cap — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 settings council call and cap bound line; `AssistantCopy.CouncilBoundLine`) |
| COPY-1809 | The key was not stored: \<reason\>. Nothing else changed. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 credential store failure notice; `AssistantCopy.KeyStoreFailure`) |
| COPY-1810 | Google Gemini — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 Google Gemini provider card title; `AssistantCopy.ProviderGoogleGeminiShort`) |
| COPY-1811 | Custom frontier model… — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 custom frontier model picker item; `AssistantCopy.CustomFrontierModelItem`) |
| COPY-1812 | This model has no passing evaluation yet. Run its evaluation before the council can use it. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 custom model without passing receipt; `AssistantCopy.CustomModelUnevaluatedNotice`) |
| COPY-1813 | \<provider\>'s reply at stage \<k\> did not pass the checks: \<reason\>. Its design was set aside. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 stage envelope refusal; `StudioCopy.CouncilStageRefused`) |
| COPY-1814 | \<provider\> stopped answering, so the coordinator role moved to \<provider\>. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 stand-in coordinator notice; `StudioCopy.CouncilStandInCoordinator`) |
| COPY-1815 | Stage \<k\> was not sent because its prompt would have been cut short. Completed results are kept. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 stage prompt oversize refusal; `StudioCopy.CouncilPromptOversize`) |
| COPY-1816 | The design packet changed after you approved it, so nothing more was sent. Start the council again. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 stale packet echo refusal; `StudioCopy.CouncilStalePacket`) |
| COPY-1817 | This candidate's stored shape does not match its record, so it was not promoted. Nothing changed. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 council candidate tamper refusal on promote; `StudioCopy.CouncilPromoteTamperRefused`) |
| COPY-1818 | One design was ahead on every screened result, so the combining stage was skipped. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 lean Stage-2 skip note; `StudioCopy.CouncilLeanRunNote`) |
| COPY-1819 | Show packet — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 consent card packet preview toggle; `StudioCopy.CouncilShowPacketButton`) |
| COPY-1820 | The design council needs keys for two providers. Configure keys, or run /wing strategize to design offline. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 zero-key council guidance; `StudioCopy.CouncilNoKeysNotice`) |
| COPY-1821 | One provider is set up. /wing strategize uses it alone; the council needs a second provider. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 single-key council guidance; `StudioCopy.CouncilOneKeyNotice`) |
| COPY-1822 | Offline baseline — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 offline baseline label; `StudioCopy.CouncilOfflineBaselineLabel`) |
| COPY-1823 | A request did not match what you approved, so it was not sent. Start the council again. — proposed — w4-4-desktop-ui, 2026-12-21 (FR-195 consent mismatch refusal; `StudioCopy.CouncilConsentMismatch`) |
| COPY-1900 | · below your `<n>` kn minimum — proposed — st-r1, 2026-12-29 (FR-196: the end of the setup's quick answer when the Live GPU speed is under the brief's lowest speed; `StudioCopy.BelowBriefSpeed`) |
| COPY-1901 | · above your `<n>` kn maximum — proposed — st-r1, 2026-12-29 (FR-196: the same, over the brief's highest speed; `StudioCopy.AboveBriefSpeed`) |
| COPY-1902 | No checked candidate to show. A local seed can be put in the command line instead. — proposed — st-r1, 2026-12-29 (FR-205: the gap review when no candidate's geometry passes its integrity check; `StudioCopy.WingNoCandidateToShow`) |
| COPY-1903 | Put a local seed in the command line — proposed — st-r1, 2026-12-29 (FR-205: its action; `StudioCopy.WingStageSeedLabel`) |
| COPY-1904 | Shown for review only: `<slug>`. `<failed checks>` Your wing is unchanged; the next command shows it again. — proposed — st-r1, 2026-12-29 (FR-205: the receipt of "Load closest candidate into 3D view"; `StudioCopy.WingShownForReview`) |
| COPY-1905 | Open Solver setup — proposed — st-r1, 2026-12-29 (FR-213: the button beside the solver's refusal, above the setup's first question; `StudioCopy.OpenSolverSetupLabel`) |
| COPY-1906 | Cl `<cl>`, steady estimate, deep water, no stall — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the one lift number of the Live GPU tier, in its status, strip and /analyze line, from -4 to +6 degrees without yaw; `LiveGpuEstimate.Headline`) |
| COPY-1907 | steady estimate not recorded — proposed — st-r1, 2026-12-29 (FR-206: the same without an estimate) |
| COPY-1908 | Live GPU LBM Explorer (qualitative transient preview) — proposed — st-r1, 2026-12-29 (FR-206: the tier's compact label; `LiveGpuProvenance.CompactBadgeLabel`) |
| COPY-1909 | Live GPU LBM Explorer (qualitative transient voxel preview — not 3D OpenFOAM RANS) — proposed — st-r1, 2026-12-29 (FR-206: the tier's full label; `LiveGpuProvenance.TierBadgeLabel`) |
| COPY-1910 | Solve in 3D (OpenFOAM) — proposed — st-r1, 2026-12-29 (punchlist 5: the viewer toolbar's 3D solve, there with Live GPU off; `StudioCopy.SolveIn3DLabel`) |
| COPY-1911 | Set up a 3D simulation of this wing (/solve). Nothing runs until you confirm it. — proposed — st-r1, 2026-12-29 (punchlist 5: its tooltip; `StudioCopy.SolveIn3DTip`) |
| COPY-1912 | not recorded — proposed — st-r1, 2026-12-29 (P5: the confidence of a council candidate whose run recorded none, in the wing table; `StudioCopy.NotRecorded`) |
| COPY-1913 | y+ max pending — proposed — st-r1, 2026-12-29 (punchlist 27: the live run strip before the solver writes its first wall distance; the same label as with a value; `StudioCopy.YPlusPending`) |
| COPY-1918 | Check this computer for a solver, or set one up — proposed — st-r1, 2026-12-29 (FR-213: the tooltip of COPY-1905; `StudioCopy.OpenSolverSetupTip`) |
| COPY-1914 | wall treatment not recorded — proposed — st-r1, 2026-12-29 (P12: beside every y+ value in Studio and the Run view; `WallTreatmentText.NotRecorded`) |
| COPY-1915 | wall-resolved — proposed — st-r1, 2026-12-29 (P12: beside every y+ value in Studio and the Run view; `WallTreatmentText.Of`) |
| COPY-1916 | Spalding wall law — proposed — st-r1, 2026-12-29 (P12: beside every y+ value in Studio and the Run view; `WallTreatmentText.Of`) |
| COPY-1917 | wall function — proposed — st-r1, 2026-12-29 (P12: beside every y+ value in Studio and the Run view; `WallTreatmentText.Of`) |
| COPY-1919 | Run local polar sweep → — proposed — st-r1, 2026-12-29 (punchlist 18: the viewer toolbar's sweep runs on this computer's low-order methods, beside "Solve in 3D (OpenFOAM)"; `StudioCopy.LocalSweepLabel`) |
| COPY-1920 | Not decided — proposed — st-r1b, 2026-12-29 (Ruling 388 D2: a ledger wing that the council engine neither offered nor ruled out, in the wing table; `StudioCopy.CouncilNotDecidedLabel`) |
| COPY-1921 | The council did not decide on this wing, so it cannot be promoted. — proposed — st-r1b, 2026-12-29 (Ruling 388 D2: its reason, after its measured gaps, and the refusal of a typed promote; `StudioCopy.CouncilNotDecidedReason`) |
| COPY-1922 | No wing was promoted: the council named no pick. — proposed — st-r1b, 2026-12-29 (Ruling 388 D2: the last line of the council receipt of `/wing run` when the engine names no pick; `StudioCopy.CouncilNoWingPromoted`) |
| COPY-1923 | The council offered no wing to promote. Review the measured gaps, or run it again. — proposed — st-r1b, 2026-12-29 (Ruling 388 D2: the wing table's state line when no council wing is offered; `StudioCopy.CouncilNothingOffered`) |
| COPY-1924 | steady estimate not shown: it covers -4 to +6 degrees without yaw — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier, in place of COPY-1906 outside that range; `LiveGpuEstimate.NotShown`) |
| COPY-1925 | screen only, not a prediction; may read too safe — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier, in the same string as every minimum Cp and critical speed; `LiveGpuEstimate.ScreenWords`) |
| COPY-1926 | minimum Cp, critical speed and pressure recovery screen not shown: the screen covers -4 to +6 degrees without yaw — proposed — st-r1b, 2026-12-29, changed 2026-12-30 (Ruling 385 D3, Ruling 409 D1: the Live GPU tier, outside that range; `LiveGpuEstimate.ScreenNotShown`) |
| COPY-1927 | The picture is computed on a grid that is not to scale along the span. — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier's status line; `LiveGpuEstimate.GridLimit`) |
| COPY-1928 | density change between frames — proposed — st-r1b, 2026-12-29, changed 2026-12-30 (Ruling 385 D3, Ruling 409 D1: the Live GPU tier's one chart, on its title and axis; `LiveGpuEstimate.DensityChange`) |
| COPY-1929 | colours only, no scale — proposed — st-r1b, 2026-12-29, changed 2026-12-30 (Ruling 385 D3, Ruling 409 D1: the Live GPU tier's colour legends, also "Local speed, " before it on the 2D slice's speed bar, from slow to fast; the slice's shear bar goes from calm to core with no number; `LiveGpuEstimate.ColoursOnly`) |
| COPY-1930 | screen: steep pressure recovery, flow may separate; not a prediction — proposed — st-r1b, 2026-12-29, changed 2026-12-30 (Ruling 385 D3, Ruling 409 D1: the Live GPU tier's pressure recovery test flagged the section; `LiveGpuEstimate.Reversal`) |
| COPY-1931 | screen: no steep pressure recovery flagged; not a check for separation — proposed — st-r1b, 2026-12-29, changed 2026-12-30 (Ruling 385 D3, Ruling 409 D1: the Live GPU tier's pressure recovery test flagged nothing; `LiveGpuEstimate.Reversal`) |
| COPY-1932 | Screen: peak suction — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier's pin at the lowest Cp; `LiveGpuEstimate.SuctionPinTitle`) |
| COPY-1933 | Screen: steep pressure recovery — proposed — st-r1b, 2026-12-29, changed 2026-12-30 (Ruling 385 D3, Ruling 409 D1: the Live GPU tier's pin where the recovery test is at or under zero, the same title as COPY-1934; `LiveGpuEstimate.RecoveryPinTitle`) |
| COPY-1934 | Screen: steep pressure recovery — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier's same pin above zero; `LiveGpuEstimate.RecoveryPinTitle`) |
| COPY-1935 | critical speed `<n>` kn at `<d>` cm depth, COPY-1925 — or: no critical speed found at `<d>` cm depth, COPY-1925 — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier, whole knots; `LiveGpuEstimate.CriticalSpeed`) |
| COPY-1936 | min Cp `<cp>`, COPY-1925 — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier; with COPY-1935 in one string where both stand; `LiveGpuEstimate.MinCp`, `LiveGpuEstimate.Screen`) |
| COPY-1937 | Live GPU preview is this tier's steady panel pressure at the slice: a screen only, not a prediction, and not 3D OpenFOAM RANS. Local is the panel method at the same station: no boundary layer, at the angle the lattice gives that station. — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier's section pressure chart; `StudioFlowCharts`) |
| COPY-1938 | L' & D' vectors, qualitative preview — proposed — st-r1b, 2026-12-29 (Ruling 385 D3: the Live GPU tier's snapshot in Results, in place of CL and CD) |
| COPY-1939 | Tip vortex ribbons, qualitative preview — proposed — st-r1b, 2026-12-30 (Ruling 409 D1: the Live GPU tier's tip vortex view in the viewer, on the canvas and in its header, and in Results, in place of a core circulation; `LiveGpuEstimate.Ribbons`) |
| COPY-1940 | `<Salt or Fresh>` water (`<stated or default>`), `<t>` °C (`<stated or default>`) — proposed — st-r2f, 2026-12-30 (FR-199, Ruling 409 D4. The first line of the receipt names the water used to compute the brief. The receipt, Use brief label and submitted answer keep the decimal precision of the brief. See `StudioCopy.WingBriefWater`) |
| COPY-1941 | Water at `<t>` °C is outside the ITTC table (0 to 50 °C). State a temperature in that range. — proposed — st-r2f, 2026-12-30 (FR-199: the reason in COPY-1595 when a brief states a temperature that the table does not hold; `StudioCopy.WingWaterOutsideTable`) |
| COPY-1942 | This study is in `<salt or fresh>` water at `<t>` °C. The Studio screen uses the water of the Studio brief. — proposed — st-r2f, 2026-12-30 (FR-199: the tradeoff walkthrough of an optimization study, whose Studio command carries no water; `StudioCopy.TradeoffWater`) |
| COPY-1943 | The water of this study is not recorded. The Studio screen uses the water of the Studio brief. — proposed — st-r2f, 2026-12-30 (FR-199: the same, when the study has no definition yet; `StudioCopy.TradeoffWater`) |
| COPY-1944 | Which water temperature? "`<words as written>`" is not one value that Workbench understands. Type one number with its unit, for example "22 °C", or take the default of `<number>` °C. — changed by Ruling 426 D2, CN r4, 2026-12-30: a question and no refusal (`StudioCopy.WingWaterQuestion`; the Notebook shows it as a refusal) |
| COPY-1945 | eff α `<n>`° — proposed — st-r1c, 2026-12-30 (Ruling 409 D5 a: the 2D slice's inflow label, the effective angle of the station at that span; `StudioSlice2DViewportControl.InflowLabel`) |
| COPY-1946 | α `<n>`°, angle at the section not recorded — proposed — st-r1c, 2026-12-30 (Ruling 409 D5 a: the same label where the result holds no angle of the station; the angle is the result's own; `StudioSlice2DViewportControl.InflowLabel`) |
| COPY-1947 | yaw is not in the pressure — proposed — st-r1c, 2026-12-30 (Ruling 414, 4b: the Live GPU strip and the 2D slice while the yaw is not zero; `LiveGpuEstimate.YawNotInPressure`) |
| COPY-1948 | L' vectors, qualitative preview — proposed — st-r1c, 2026-12-30 (Ruling 409 D5 d: the Live GPU tier's snapshot in Results, in place of COPY-1938: the tier has no drag arrow; `LiveGpuEstimate.LiftVectors`) |
| COPY-1949 | Section lift `<force>` (Cl `<n>`) — proposed — st-r1c, 2026-12-30 (Ruling 409 D5 d, Ruling 414: the forces line of a 2D slice that is not live, without drag, Cd, L/D and crossflow; `StudioSlice2DViewportControl`) |
| COPY-1950 | Inflow `<n>` kn · α `<n>`°, of this run — or: of this preview — proposed — st-r1c, 2026-12-30 (Ruling 414, item 5: the inflow label of a 2D slice that is not live: a solved run or the local preview, at its own point; `StudioSlice2DViewportControl.InflowLabel`) |
| COPY-1951 | Speed `<n>` kn and AoA `<n>`° of this run — or: of this preview — proposed — st-r1c, 2026-12-30 (Ruling 414, item 5: the line under the headline of the same slice; no pitch and no yaw, which the result does not record; `StudioSlice2DViewportControl`) |
| COPY-1952 | the wall shear turns against the flow here — or: the wall shear stays with the flow here — proposed — st-r1c, 2026-12-30 (Ruling 414, item 6: the 2D slice of a solved run, from that run's wall shear, in place of COPY-1930 and COPY-1931; `StudioSlice2DViewportControl`) |
| COPY-1953 | Pressure, Shear & crossflow swirl, Cavitation screen or Local speed, then COPY-1929 — proposed — st-r1c, 2026-12-30 (Ruling 414, item 6: the colour bar of every 2D slice, live or not: the field around the section is made; `StudioSlice2DViewportControl`) |
| COPY-1954 | CL `<n>` · CD `<n>` · L' vectors — proposed — st-r1c, 2026-12-30 (Ruling 414, item 6: the forces view of a solved run in Results: no drag arrow, because no section drag is computed; `ResultsFieldCanvas`) |
| COPY-1955 | Not assessed: a part of the wing has no section drag, because `<reason>` — proposed — st-r1c, 2026-12-30 (the coordinator's P1 of 2026-12-30: the drag and the lift-to-drag ratio of the local estimate when a strip has no section drag; the reason is COPY-376 or its like; `StudioLocalEvaluation.DragNotAssessed`) |
| COPY-1956 | `<n>` kn, `<n>`°, `<n>` °C water — proposed — st-r1c, 2026-12-30 (the same: the point and the water of the local estimate, in brackets beside its value; `StudioOrchestrator.LocalPoint`) |
| COPY-1957 | Awaiting a drag for the whole wing. — proposed — st-r1c, 2026-12-30 (the same: the glide row of the verdict while no drag is assessed; `StudioNarrativeBuilder`) |
| COPY-1958 | Quarter-chord L' vectors (`<tier>`) — or, where the result has a drag at its strips: Quarter-chord L' & D' vectors (`<tier>`) — proposed — st-r1c, 2026-12-30 (Ruling 409 D5 d: the forces view of the viewer without a wing CL and CD; `StudioFlowViewportControl`) |
| COPY-1959 | CL `<cl>`, steady CPU vortex-lattice estimate, deep water, no stall (not from the GPU flow) — proposed — st-r1c, 2026-12-30 (FR-329 and FR-326, decided by the CFD lens: the one lift number of the Live GPU tier, in its status, strip and /analyze line, in place of COPY-1906; the preview fallback shows COPY-1907; `LiveGpuEstimate.Headline`) |
| COPY-2290 | Pressure recovery — proposed — st-r1b, 2026-12-30 (Ruling 409 D1: the Live GPU tier's row in the Table view, before COPY-1930, COPY-1931 or COPY-1926) |
| COPY-2291 | Show 2D pressure coefficient field, normal wall Cp curtain, and the pressure recovery screen — proposed — st-r1b, 2026-12-30 (Ruling 409 D1: the tooltip of the 2D slice's Pressure & Sep chip) |
| COPY-2292 | not recorded — proposed — st-r1b, 2026-12-30 (Ruling 409 D1: the Live GPU tier's density chart when the simulator measured no density change; `LiveGpuEstimate.NotRecorded`) |
| COPY-2360 | At `<speed>` kn: front wing drag `<n2>` N or `<n4>` N, computed, not validated. The two numbers assume a more and a less disturbed inflow (Ncrit 2 and 4); they are not an error band. The widest chords are at Reynolds number `<Re>`, above `<limit>`, where the checked data ends. The verdict and targets do not use it. — proposed — cn-r3e, 2026-12-30 (Ruling 425: the command line's line for a wing drag above the checked range; the pair never stands without its flag) |
| COPY-2361 | No drag at `<speed>` kn: Reynolds number `<Re>` is above `<bound>`, where the calculation stops. — proposed — cn-r3e, 2026-12-30 (Ruling 425: above Re 1,500,000) |
| COPY-2362 | Above Reynolds number `<limit>` the section drag was compared with XFOIL on one section only, NACA 0012. At `<bound>`, 37 of 39 points agree, the worst within 1.2 % in drag; XFOIL gave no value at the other two. The network was trained on XFOIL, so this is agreement with its own reference, not with a measurement. The points are at angles from −6° to 6°. No error is known for another section, and none for the wing drag. — proposed — cn-r3e, 2026-12-30 (Ruling 425: the basis of COPY-2360) |
| COPY-2363 | Unavailable — Re is outside the checked range of the section drag (5 × 10⁴ to 10⁶) — proposed — cn-r3e, 2026-12-30 (Ruling 425: the text of ANA-POLAR-RE-OUTSIDE, which named the training range of COPY-348; the two limits come from the one constant) |
| COPY-2364 | Drag at `<speeds or angles>` `<unit>`: `<reason>` — proposed — cn-r3e, 2026-12-30 (under the lift and drag chart of Results: the points with a lift and no section drag; the reason is COPY-1955 or its like; the induced part alone is never drawn as a drag) |
| COPY-2365 | Not assessed: a part of the wing has no section drag at this speed — proposed — cn-r3e, 2026-12-30 (the glide row of the notebook's scorecard, for a point with a lift and no drag; the stored record holds no cause) |
| COPY-2380 | Not assessed: a local run stores lift, not surface pressure — proposed — tv-r1, 2026-12-30 (Results: the Cp layer and the picture of a local run, which showed minus the strip lift coefficient as Cp; the table holds the strip loading under its own name; `FieldEvidenceManifest.LocalSurfaceCpNotAssessed`) |
| COPY-2381 | Range only: the position of each value on the wing is not known, so the wing has no colours — proposed — tv-r1, 2026-12-30 (Results: a solved run whose record holds a range of Cp or Cf, or values without a place; they were spread over the wing by list order; `ResultsProjection.RangeOnlyNote`) |
| COPY-2382 | separation not assessed: the local preview computes no wall shear — proposed — tv-r1, 2026-12-30 (Results and Studio, after `Cp flood ·` or `min Cp <n> ·`, and in the 2D slice; in place of `Cf,x > 0 attached` and `Cf,x <= 0 present`, which came from a formula without a source; `LocalFlowBundleSynthesizer.SeparationNotAssessed`) |
| COPY-2383 | Wall shear not assessed: the local preview computes none — proposed — tv-r1, 2026-12-30 (Studio: the legend of the Wall Shear view of a local preview, without a colour bar; `LocalFlowBundleSynthesizer.WallShearNotAssessed`) |
| COPY-2384 | Ncrit 4 — proposed — tv-r1, 2026-12-30 (Results and Studio: beside the CD of the local preview, `(local preview, Ncrit 4)`; a strip without a drag at Ncrit 4 gives no CD; `LocalFlowBundleSynthesizer.DragNcrit`) |
| COPY-2385 | Not trimmed to the load: the wing lifts `<n>` N at `<speed>` kn and `<angle>`°, the load is `<n>` N — proposed — tv-r1, 2026-12-30 (Studio: under the local preview when no angle in its range carries the load of the wing brief; `LocalFlowBundleSynthesizer.Synthesize`) |
| COPY-2386 | Not comparable: in `<n>` of these designs the drag at one point is known at one Ncrit only, so the order of the designs is not reliable. Run the optimization again. — proposed — tv-r1, 2026-12-30 (before the basis note of a stored optimization of an older version; a new run refuses such a point; `OptimizationCopy.OneNcritStatement`) |
| COPY-2387 | Some strips show a forward force: the wake's upwash tilts their lift forward. Only the sum over the wing is a drag. — proposed — tv-r1, 2026-12-31 (Results and Studio, beside the force arrows of the local preview when one points against the flow; the hydrodynamics lens's words; `LocalFlowBundleSynthesizer.ForwardForceNote`) |
| COPY-2388 | Not drawn here: the run records no position for the separation line or the vortex cores — proposed — tv-r1, 2026-12-31 (Results: the picture with the Separation or the Vortex core layer on; in place of marks on the lowest fifth of the colours and rings from 85 % span; `ResultsProjection.LayerNotDrawnNote`) |
| COPY-2389 | critical speed not assessed: no depth is set — proposed — tv-r1, 2026-12-31 (Results and Studio, the cavitation view without a depth, which used 0.45 m; `LocalFlowBundleSynthesizer.CriticalSpeedNotAssessed`) |
| COPY-2391 | critical speed not assessed: depth `<depth>` m is outside the range, above 0 m — proposed — tv-r1, 2026-12-31 (Results and Studio, the cavitation view at a depth that the screen cannot take; every depth above 0 m is used as it is stated; `LocalFlowBundleSynthesizer.CriticalSpeedNotAssessed`) |
| COPY-2390 | pressure recovery screen: colours only, no scale — proposed — tv-r1, 2026-12-31 (Studio: the legend of the Live GPU tier's recovery field, which read `Cf,x`; the hydrodynamics lens's words; `LiveGpuEstimate.RecoveryColours`) |
| COPY-2400 | No target stated — proposed — tv-r2, 2026-12-30 (Target column of the goal scorecards and of the glide row of the notebook's scorecard; the row then has no verdict and does not rank) |
| COPY-2401 | Lowest speed (load `<load>` N) — or, without a load: Lowest speed — while it is worked out: Working out the lowest speed… — while the geometry of a revision is worked out: Working out the revisions… — without a value: Not computed: the lift method gives no value for this wing. / Not computed: the calculation stopped with an error. / Not computed in the notebook — note under the table: The lowest speed is computed: from there the wing carries the load inside every limit of the lift method. Stall is not modelled; the real lowest speed may be higher. — proposed — st-r6, 2026-12-31 (Ruling 438, AW-04; takes the place of tv-r2's row label with an assumed lift coefficient; row of the goal scorecards in Studio, Compare and the notebook, from `WingLowestSpeed`) |
| COPY-2402 | <= `<speed>` kn — proposed — tv-r2, 2026-12-30 (Target of the takeoff row; without "(with pump)", because pumping is not modelled) |
| COPY-2403 | No revision is ranked, because no row has a stated target. — proposed — tv-r2, 2026-12-30 (goal scorecard summary) |
| COPY-2404 | CL `<cl>` needed to carry `<load>` N at `<speed>` kn (assumed: `<the rider mass, 15 kg of gear, the speed>`) — proposed — tv-r2, 2026-12-30 (Takeoff lift row of the notebook's scorecard, Target "CL needed <= 0.95"; the bracket names only what the brief does not state) |
| COPY-2405 | Not assessed: the brief states no rider mass — proposed — tv-r2, 2026-12-30 (the same row, and the reason of a point that was not solved) |
| COPY-2406 | …; not trimmed, the lift is `<ratio>` times the load — proposed — tv-r2, 2026-12-30 (after the glide and the pressure reading of a point whose lift is more than 1 % off the load, in the scorecard, the goal row, the section tab, the table twin and what a model reads; the metric strip shows "Not assessed" with it as the tip; such a value meets no goal and does not rank) |
| COPY-2407 | ~ `<taper>` (+/-6%) — proposed — tv-r2, 2026-12-30 (Target of the taper row when the brief states a taper; `<=` or `>=` when it states a limit) |
| COPY-2408 | `<target>` (default) — proposed — tv-r2, 2026-12-30 (a target that nobody stated: the row shows it by name and has no verdict) |
| COPY-2409 | Takeoff point — proposed — tv-r2, 2026-12-30 (label in the notebook's metric strip, was "Takeoff": the cell shows the speed of the takeoff point, not an estimate) |
| COPY-2480 | Not assessed: it left out the induced drag — proposed — tv-r2, 2026-12-30 (in place of a stored L/D or drag of the notebook from before this round: scorecard, comparison, goal row, chart) |
| COPY-2481 | Not shown: this answer used a lift-to-drag ratio that left out the induced drag — proposed — tv-r2, 2026-12-30 (in place of a stored model answer about such a candidate, on the screen and in what a later request sends) |
| COPY-2482 | Not assessed at `<speed>` kn: no angle from −4° to 10° carries `<load>` N. At 10° the wing lifts `<lift>` N. — proposed — tv-r2, 2026-12-30 (text H of ST r6, for a point of the notebook; "At −4°" when the wing lifts too much) |
| COPY-2483 | Not assessed at `<speed>` kn: carrying `<load>` N takes part of the wing beyond what the lift method covers. Stall is not modelled, so the wing may not carry this load. — proposed — tv-r2, 2026-12-30 (text I of ST r6, for a point of the notebook) |
| COPY-2484 | …, beyond the lift method, which ends at 1.0 — proposed — tv-r2, 2026-12-30 (in COPY-2404 when the needed lift coefficient is over 1.0) |
| COPY-2485 | the brief states no rider mass to carry — proposed — tv-r2, 2026-12-31 (in place of COPY-2406 after a glide or pressure reading, when there is no load to compare the lift with; neither decides anything) |
| COPY-2760 | Waiting for {0}: {1} seconds so far. It goes on by itself; Stop ends it. — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: a wait a person can see; `SetupRunCopy.WaitingFormat`) |
| COPY-2761 | No data for {0} seconds. {1} of {2} MB are here. The download goes on by itself when data comes. — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: a silent download; `SetupRunCopy.NoDataFormat`) |
| COPY-2762 | On, but Windows' virtual machine part is missing. The step that turns on WSL adds it. — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: the WSL line of what setup found; `SetupRunCopy.WslPartMissing`) |
| COPY-2763 | WSL to answer / Windows to turn on WSL / Windows to create the private Linux / the private Linux to answer / the private Linux to finish its own updates / OpenFOAM's package list / OpenFOAM's packages to be fetched and installed / an earlier install to be repaired / the package source's signing key / OpenFOAM to start / the test run to finish / Windows to remove the private Linux — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: what COPY-2760 waits for; `SetupRunCopy.For*`) |
| COPY-2764 | Try again and go on with the remaining steps — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: the retry button after Run all remaining steps; `SolverSetupCopy.TryAgainAndGoOnButton`) |
| COPY-2765 | Try again — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: the silent download's button; `SolverSetupCopy.WaitTryAgainButton`) |
| COPY-2766 | Setup cannot prove that it made {0}, so it leaves it as it is. If you do not need it, Technical details shows how to remove it yourself. — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: a Linux without setup's mark; `SetupRunCopy.NotProvenFormat`) |
| COPY-2767 | Waiting for {0}: {1} seconds so far. This cannot be stopped half-way. — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: a wait without Stop; `SetupRunCopy.HeldFormat`) |
| COPY-2768 | Setup cannot write its notes: drive {0} is full. Setup needs {1} GB free there. Free some space, then try again. — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: a full disk; `SetupRunCopy.NotesDiskFullFormat`) |
| COPY-2769 | Setup cannot write its notes in its folder on drive {0}. Check that the folder may be written to, then try again. — proposed — SETUP r1, 2026-12-31 (Ruling 441 D4: a folder that may not be written; `SetupRunCopy.NotesDeniedFormat`) |
| COPY-2770 | Setup cannot tell whether {0} is still the Linux that an earlier version of it made, so it changes nothing in it and does not remove it; if you do not need it, Technical details shows how to remove it yourself, and setup can then make a new one. — proposed — SETUP r1, 2027-01-01 (Ruling 441 D4: a Linux of an older app; `SetupRunCopy.OlderLinuxFormat`) |
| COPY-2771 | Setup could not read its own mark in the Linux {0}, so it leaves it as it is. Try again; if this repeats, copy a report. — proposed — SETUP r1, 2027-01-01 (Ruling 441 D4: an unreadable mark; `SetupRunCopy.MarkUnreadableFormat`) |
| COPY-2772 | This removes the Linux {0} in {1}, with everything in it. Setup looks once more whether it is the one it made, then asks Windows to remove it by its name. Do not replace it in that moment: Windows would remove the new one. — proposed — SETUP r1, 2027-01-01 (Ruling 441 D4: the removal's confirmation; `SetupRunCopy.RemoveNoticeFormat`) |
| COPY-2773 | Remove it — proposed — SETUP r1, 2027-01-01 (Ruling 441 D4: the confirmation's button; `SolverSetupCopy.RemoveConfirmButton`) |
| COPY-2774 | Keep it — proposed — SETUP r1, 2027-01-01 (Ruling 441 D4: the confirmation's other button; `SolverSetupCopy.RemoveKeepButton`) |
| COPY-2775 | The solver has to be tested again: its last test was not in the Linux that is there now, or does not say which it ran in. Run: cfd-workbench solver-setup survey — proposed — SETUP r1, 2027-01-01 (Ruling 450: command line status; `SetupRunCopy.TestAgain`) |
| COPY-2776 | Cannot tell whether the Linux the solver was tested in is still there: Windows' list of Linuxes cannot be read. Try again. — proposed — SETUP r1, 2027-01-01 (Ruling 450: command line status; `SetupRunCopy.CannotTell`) |
| COPY-2777 | This store can only be read, so the solver cannot be tested again in it. To test on this computer, run without --store: cfd-workbench solver-setup survey — proposed — SETUP r1, 2027-01-01 (Ruling 450: command line status; `SetupRunCopy.StoreReadOnly`) |
| COPY-2778 | The Linux the solver was tested in is no longer there. To install it again run: cfd-workbench solver-setup run — proposed — SETUP r1, 2027-01-01 (Ruling 450: command line status, no Linux there; `SetupRunCopy.Gone`) |
| COPY-2779 | This store can only be read, and the Linux the solver was tested in is no longer there. To install on this computer, run without --store: cfd-workbench solver-setup run — proposed — SETUP r1, 2027-01-01 (Ruling 450: command line status, no Linux there; `SetupRunCopy.StoreReadOnlyGone`) |
| COPY-2780 | The Linux the solver was tested in has changed or cannot be checked. Open Solver setup to test it, then press Run again. — proposed — SETUP r1, 2027-01-01 (Ruling 450: a Run refused for a Linux that is not the tested one; `RunCopy.Refusal`) |
| COPY-2800 | What ran — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2801 | What happened — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2802 | Best next step — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2803 | Also possible — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2804 | Change to the foil — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2805 | Not proven — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2806 | Foil class not recorded. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2807 | not proven for this class — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2808 | (not used: the sentence of COPY-2837 stands in its place) — m1, 2027-01-02 (FR-374) |
| COPY-2809 | The lean of the cells was not measured. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2810 | No winglet has been solved yet: forces not verified. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2811 | The mesh passed its checks, but it is a winglet whose cells lean past the warning, or whose lean was not measured. No winglet has been solved yet, so it was not solved. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2812 | Place not recorded. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2813 | Not a loft — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2814 | Corner in the front view — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2815 | Closing tip — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2816 | Cornered tip — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2817 | Rounded cap — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2818 | Steep winglet — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2819 | Thin section — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2820 | Thick section — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2821 | Winglet — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2822 | Plain open tip — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2823 | The app's wing mesher — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2824 | The closing-tip mesher — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2825 | (by today's rules, version {…}; computed after the run) — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2826 | Also: {the other rules that held}. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2827 | a corner of {0} degrees, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2828 | slope {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2829 | ; tip face {0} % of the chord, closing up to {1} % — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2830 | ; tightest turn {0} mm, closing from {1} mm — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2831 | front angle {0} degrees, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2832 | {0} % at the thinnest, limit {1} % — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2833 | the tip is {0} mm thick, limit {1} mm for a tip this narrow — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2834 | {0} % at the thickest, limit {1} % — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2835 | by {0} degrees near the tip (warning {1}) — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2836 | by {0} degrees at the tip's front corner (warning {1}) — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2837 | The cells lean {…}. A run whose cells leaned by 58 degrees once stalled. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2838 | {The mesher} is not proven for this class: {the class}. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2839 | No wall was found at the {…}, so its layers were not counted — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2840 | Too few thin layers at the {…}: {0} % has 10 — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2841 | The layers at the {…} were not counted — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2842 | A cell is turned inside out: smallest volume {…} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2843 | The volume of the cells — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2844 | {0} cell faces are bent too far for OpenFOAM — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2845 | {0} cell faces have no area — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2846 | {0} cells are not closed — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2847 | {0} of OpenFOAM's mesh checks failed: — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2848 | {0} of OpenFOAM's mesh checks failed; their names were not recorded — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2849 | A cell sits beside one that is far larger: weight {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2850 | The size step between cells — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2851 | The cells lean too much: {0} degrees, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2852 | The lean of the cells — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2853 | The cells are too skewed: {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2854 | The skewness — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2855 | The cells at the edge of the mesh are too skewed: {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2856 | The skewness at the edge — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2857 | The worst cell is too flat: {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2858 | The flatness of the cells — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2859 | The cells are too flat on the whole: {0}, limit {1} / The flatness of the cells — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2860 | Too little water ahead of the wing: {0} chords, needs {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2861 | The water ahead of the wing — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2862 | Too little water behind the wing: {0} chords, needs {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2863 | The water behind the wing — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2864 | The layers on the wall grow too fast: {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2865 | The growth of the layers — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2866 | Only {0} % of the wall has 20 thin layers, needs {1} % — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2867 | The layers on the wall were not counted — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2868 | Only {0} % of the wall has 10 thin layers, needs {1} % / The layers on the wall were not counted — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2869 | The layers were not counted by region — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2870 | The meshed wing was not compared with the drawn one — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2871 | The area of the meshed wing differs by {0} %, limit {1} % — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2872 | The area was not compared — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2873 | The size of the meshed wing differs by {0} mm, limit {1} mm — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2874 | The size was not compared — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2875 | The first cell is too tall for this speed: y+ {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2876 | y+ was not measured — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2877 | This speed and chord are too small for a wall function — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2878 | The first cell is too thin for a wall function: y+ {0}, needs {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2879 | Too few points in the layer for a wall function: {0}, needs {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2880 | The points in the layer were not counted — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2881 | , straight out from its nose / , straight out from its trailing edge — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2882 | In the water {…} mm beyond the tip{…}. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2883 | In the water {…} mm behind the wing. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2884 | In the water {…} mm off the wing. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2885 | At the {…}, {…} mm in from the tip. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2886 | Check one section instead: choose 2D section (root station). — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2887 | Change the foil as below, then choose Run. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2888 | Open Solver setup and check the solver, then choose Run again. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2889 | Choose Retry sample. If it happens again, keep the case folder: the fault is in the app and not in the foil. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2890 | Read the result as one for a wing {…} mm from your design. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2891 | . The result is then for that other shape, and the mesh checks still decide. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2892 | , first cell {…} um — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2893 | , at the nose / , at the trailing edge / , at the rounded tip — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2894 | The meshed wing is {…} mm from the drawing{…}. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2895 | Stopped before the mesh checks. The mesh would be {…} mm from the drawing{…}. No mesh was made. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2896 | No mesh was made. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2897 | The mesh could not be judged.  / The mesh checks gave no result. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2898 | Replace the corner of the height curve by a smooth crest. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2899 | The class of this foil could not be worked out. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2900 | Foil class — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2901 | slope {0}, limit {1} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2902 | was not measured — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2903 | The mesh was refused. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2904 | Stopped before the solve. The mesh passed its checks.  /  No winglet has been solved yet. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2905 | The mesh passed its checks. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2906 | The mesh step failed in the app. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2907 | Set the tip to open. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2908 | Bring the front angle to 19.2 degrees or less. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2909 | Raise the thickness to 9 % or more, all along the span. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2910 | Make the tip 5.28 mm thick. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2911 | Lower the thickness to 15 % or less. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2912 | Not known: the foil's class was not recorded. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2913 | None is needed: this tip waits for a mesher that is not in the app yet. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2914 | None is known. Why a few plain wings fail is not tied to one measure. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2915 | No single change is known that gives this foil a mesher. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2916 | Whether any mesher fits this foil: its class was not recorded. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2917 | The route for a shape that is no set of sections is not qualified: with the settings of the product snappyHexMesh grew no layers in one trial. (Ruling 460) — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2918 | No wing with a corner in the front view was tried. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2919 | No mesher in the app keeps a closing tip, and no solve on a mesh that keeps one is known. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2920 | No mesher has kept a tip of this kind as drawn. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2921 | No mesher has kept a rounded tip: the app's mesher leaves it out. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2922 | No winglet this steep has passed the mesh checks. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2923 | No section thinner than the limit has passed the mesh checks. Between 7 and 9 % nothing was tried. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2924 | No section thicker than the limit has passed the mesh checks. Between 15 and 18 % nothing was tried. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2925 | Whether a winglet can be solved. One watched solve decides it. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2926 | Passing the mesh checks says nothing of the forces. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2927 | Nobody tried it together with: — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2928 | The distance of the first cell from the wall failed its check after the solve. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2929 | Stopped before a mesh was made. {the reason} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2930 | The mesh passed its checks before the solve. After the solve the distance of the first cell from the wall failed its check. {the reasons} — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2931 | Nothing is offered for a shape that is no set of sections. (Ruling 460) — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `MeshCard.cs`) |
| COPY-2932 | The foil could not be classified, so nobody knows which mesher fits it. — proposed — m1, 2027-01-02 (FR-374, FR-375: the class of a foil and the card of its mesh; `CfdCasePipelineService.cs`) |
| COPY-2933 | Notes — proposed — m1, 2027-01-02 (FR-374, FR-375: the qualification column of Plotted values; `StudioCopy.cs`) |
| COPY-2934 | The mesh is not proven. — proposed — j26-merge, 2027-01-02 (the card of an SU2 run whose meshed wing is not the drawing; `MeshCard.cs`) |
| COPY-2990 | Heights not used: `<why>` — proposed — fr369, 2027-01-02 (FR-369: behind a wing whose words state heights that are not clear; `WingHeightRequest.Reading`) |
| COPY-2991 | Heights read: root 0, `<heights and places>`. A smooth curve, level at the root. (or: Straight panels with a corner at each place.) They are heights of the leading edge over the root, and % is of the half span. Each wing names your mm as % of its own half span. (for lengths in mm) `<what was chosen for the person>` — proposed — fr369, 2027-01-02 (FR-369: the answer to a brief, before a wing is built, and the answer to `/edit height`; `WingHeightRequest.Reading`) |
| COPY-2992 | The place `<length>` is not on this wing: one half is `<length>` long. State a place between the root and the tip. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightRequest.At`) |
| COPY-2993 | The place `<share>` % is not between the root (0 %) and the tip (100 %). State it in % of the half span. — proposed — fr369, 2027-01-02 (FR-369: a refusal; the same place) |
| COPY-2994 | Two heights stand at one place: `<height>` and `<height>` at `<place>`. State one of them. — proposed — fr369, 2027-01-02 (FR-369: a refusal; the same place) |
| COPY-2995 | You state `<n>` places between root and tip. Workbench draws at most 6 places (or: 4 corners) on one half. — proposed — fr369, 2027-01-02 (FR-369: a refusal; the same place) |
| COPY-2996 | You call `<place>` a crest (or: trough) of `<height>`, but a stated height beside it is not lower (or: higher). Change one of the heights. — proposed — fr369, 2027-01-02 (FR-369: a refusal; the same place) |
| COPY-2997 | From `<place>` to `<place>` the wing would stand at `<angle>` degrees. Workbench draws at most 45, which is our limit. Move the places apart or state smaller heights. — proposed — fr369, 2027-01-02 (FR-369: a refusal; the same place; 45 degrees is the limit of the foil classes) |
| COPY-2998 | Your heights are met (or: missed): asked `<height in %>` (`<mm>`) at `<place in %>` (`<mm>`), got `<height in %>` (`<mm>`) at `<place in %>` (`<mm>`): missed; asked `<height>` at the tip, got `<height>`. It also turns at `<place>` (`<height in %, in mm>`), which you did not ask for. A miss is more than 0.2 % in height or 2 % in place, which is our limit. — proposed — fr369, 2027-01-02 (FR-369: each card and each wing of the command line, whatever made the wing; `WingHeightCheck.Words`) |
| COPY-2999 | Your heights cannot stand on this wing. `<why>` — proposed — fr369, 2027-01-02 (FR-369: the same place, for a wing that is too short for a stated length; `WingHeightCheck.Line`) |
| COPY-3000 | You gave no height for the trough at `<place>`. State it, for example -1 %. (or: You gave no place for the trough of `<height>`. State it in % of the half span.) — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3001 | Every height is measured from the root, so the root itself is 0. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3002 | You state two heights for the tip. State one. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3003 | The trough is read as `<height>` below the root. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991, for a trough without a sign; `WingHeightWords`) |
| COPY-3004 | You gave no height for the crest, so it takes the 5 % of the built-in gull. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3005 | You gave no place for the crest, so it stands at the 30 % of the built-in gull. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3006 | You ask for a smooth curve and for straight panels with corners. State one of them. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3007 | You gave no height for the corner at `<place>`. State it, for example +2 %. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3008 | You gave no height for the tip (or, beside COPY-3018: No height was read for the tip), so it stands `<height>` below the root, in the proportion of the built-in gull (crest 5 %, tip 8 % below). — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3009 | You gave no height for the tip (or: No height was read for the tip), so it is level with the root. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3010 | You gave no crest, so it is that of the built-in gull: 5 % at 30 %. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3011 | `<share>` % of the whole span is read as `<share>` % of the half span. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3012 | You wrote % of the span. It is read as % of the half span, from the root to one tip. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3013 | `<a>` to `<b>` % is a range. State one height for each place. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3014 | `<height>` is stated against another place. State every height against the root. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3015 | "`<words>`" can be above or below the root. Write + or - before the number. — proposed — fr369, 2027-01-02 (FR-369: a refusal, for "drops to 4 %"; `WingHeightWords`) |
| COPY-3016 | The tip of `<height>` can be above or below the root. Write + or - before the number. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3017 | Mid-span is read as 50 % of the half span, the middle of one half. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991; `WingHeightWords`) |
| COPY-3018 | Not read as a height: "`<words>`". State it as a number, for example: tip 0, or crest +3 % at 40 %. — proposed — fr369, 2027-01-02 (FR-369: behind COPY-2991, and alone for a gull without stated heights; `WingHeightRequest.Reading`) |
| COPY-3019 | "Flat tips" can mean tips at the height of the root, or something else. Write: tips level with the root. Or give the tip a height. — proposed — fr369, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3020 | State each place and its height, for example: /edit height 50% +2%, 75% -1%, tip 0. — proposed — fr369, 2027-01-02 (FR-369: `/edit height` without a height; `StudioHeightEdit`) |
| COPY-3021 | The heights were not set. Nothing changed. — proposed — fr369, 2027-01-02 (FR-369: `/edit height`, where the cause has no words of its own; `StudioHeightEdit`) |
| COPY-3022 | Set the heights along the half span: crests, troughs and the tip — proposed — fr369, 2027-01-02 (FR-369: the list of commands, beside `/edit height`; `StudioWorkspaceView`) |
| COPY-3050 | "- `<height>`" can be a minus or a dash. Write -`<height>` or +`<height>`. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3051 | "`<words>`" says two things: `<signed height>`, and below (or: above). Write -`<height>` or +`<height>`. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3052 | You do not want a smooth curve. Write straight panels if you want corners at your places. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3053 | "`<words>`": which number is the height? Write the height first and "at" before the place, for example +2 % at 50 %. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3054 | You state two gulls, `<height>` and `<height>`. Workbench builds the wings of one. State one of them. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3055 | Two places stand side by side: `<place>` and `<place>`. Write the height without "at", for example crest +3 % at 40 %. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3056 | Straight panels leave the root at an angle, and the lock root_mirror dihedral keeps your wing level there. Nothing changed. To take this lock away, send the command again and add: free the root. — proposed — fr369b, 2027-01-02 (FR-369: `/edit height`; `StudioHeightEdit`) |
| COPY-3057 | The lock root_mirror dihedral is gone, as you asked. Every other lock stays. — proposed — fr369b, 2027-01-02 (FR-369: behind COPY-2998 after `/edit height` with "free the root"; `StudioHeightEdit`) |
| COPY-3058 | The file is now FoilDSL 4.1: a curve of 4.0 holds 6 to 10 points, and this one has `<n>`. — proposed — fr369b, 2027-01-02 (FR-369: behind COPY-2998 after `/edit height` on an older file; `StudioHeightEdit`) |
| COPY-3059 | The crest (or: trough) of `<height>` at `<place>` stands only `<share>` % out of the heights beside it. Workbench cannot check less than 0.2 %, which is our limit. State a larger one, or write the height without the word crest (or: trough). — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightRequest.At`) |
| COPY-3060 | It is no straight panel from `<place>` % to `<place>` %. — proposed — fr369b, 2027-01-02 (FR-369: inside COPY-2998, for a wing that was to have straight panels; `WingHeightCheck`) |
| COPY-3061 | It has a corner at `<place>` %, and a smooth curve was read. — proposed — fr369b, 2027-01-02 (FR-369: inside COPY-2998; `WingHeightCheck`) |
| COPY-3062 | Workbench does not understand "`<words>`". Write each height with its place, for example crest +3 % at 40 %, tip -4 %. — proposed — fr369b, 2027-01-02 (FR-369: a refusal, where a number was not read and the built-in gull would stand in its place; `WingHeightWords`) |
| COPY-3063 | An inverted gull has its trough inside the half span. State its height and place, for example: trough -3 % at 40 %, tip +2 %. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3064 | "`<height>`" is stated of the chord. State the height in % of the half span or in mm. — proposed — fr369b, 2027-01-02 (FR-369: a refusal; `WingHeightWords`) |
| COPY-3065 | You write "`<words>`", and a gull has one. Write the heights without the word gull, for example: heights: tip -4 %. — proposed — fr369b, 2027-01-02 (FR-369: a refusal, for "no crest"; `WingHeightWords`) |
| COPY-3066 | You gave no height for the tip. State it, for example tip +5 % or tip 0. — proposed — fr369b, 2027-01-02 (FR-369: a refusal, for heights of a wing that is no gull; `WingHeightWords`) |
| COPY-3067 | The repair moves a height that the person stated: `<COPY-2998, the missed ones>` — proposed — fr369b, 2027-01-02 (FR-369: the reason of a refused repair of a council; `CouncilComputeBarrier.ApplyRepair`) |
| COPY-3068 | Nothing is promoted for you: `<wing>` misses heights that you state: `<the missed ones>`. The button on its card takes it as it is. — proposed — fr369b, 2027-01-02 (FR-369: after a council whose pick was to be applied; `StudioCopy.CouncilPickMissesHeights`) |
| COPY-2110 | Review the shared design packet. Each request also includes instructions. Later stages add review material. Ctrl+C copies the packet. — approved — Council source review, Ruling 412, 2026-12-30 |
| COPY-2111 | Your words to each model — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2112 | Privacy edits applied. Review your outgoing words. — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2113 | Model answer — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2114 | Workbench assessment — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2115 | Inspect FoilDSL draft — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2116 | No reviewer recorded — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2117 | Design review complete. Drafts received: `<n>`. Drafts that passed the geometry check: `<m>`. Inspect the model answers and Workbench assessments. No design was applied. — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2118 | Design review incomplete. Missing: `<model> (<stages>); …`. Draft not shown to the other models: `<model> (<stages>); …`. No design was applied. — proposed — Council source review, Ruling 412 and Ruling 413 D7, 2026-12-30 |
| COPY-2119 | No valid opening answers. No design was applied. — proposed — Council source review, Ruling 412, 2026-12-30 |
| COPY-2120 | Draft failed the local geometry check (`<code>`). No performance assessment. — proposed — Council source review, Ruling 412, 2026-12-30 (`CouncilDesignReview.AssessmentText`; the earlier word is a LAB-01 forbidden claim) |
| COPY-2121 | Geometry passed the local check. Root `<mm>`. Corner chord `<mm and % of root>`. Flat tip edge `<mm and % of root>`. Leading radius `<mm>`. Trailing radius `<mm>`. Rounded outline sampled on both surfaces. Performance unassessed. No independent clearance. — proposed — Council source review, Ruling 412, 2026-12-30 (`CouncilDesignReview.AssessmentText`; without a sampled outline the sixth sentence reads: Rounded outline projection unverified.) |
| COPY-2122 | council · incomplete — proposed — Council source review, Ruling 412, 2026-12-30 (the tag of a receipt whose design review is partial; a failed review keeps the tag council · stopped) |
| COPY-2123 | This is not a council: only `<provider>` was left. What it wrote is one model's opinion. Nobody challenged it, and there was no vote and no agreement. No design was applied. / This is not a council: no model was left. No design was applied. — proposed — Council source review, Ruling 413 D7, 2026-12-30 |
| COPY-2124 | Mode: your written request, with full FoilDSL answers — proposed — Council source review, Ruling 413 D7, 2026-12-30 (`CouncilDesignReview.ModeText`: consent card, result card, CLI) |
| COPY-2125 | Mode: structured numbers only — proposed — Council source review, Ruling 413 D7, 2026-12-30 (`CouncilDesignReview.ModeText`; the consent card of a brief with text adds: Your written request is not sent.) |
| COPY-2126 | Mode: not recorded — proposed — Council source review, Ruling 413 D7, 2026-12-30 (a report stored before the mode was, whose template does not prove one) |
| COPY-2127 | Your written request needs a design review by two ready models. Nothing was sent and nothing was applied. To screen the numbers of this brief without your words, choose structured numbers only. — proposed — Council source review, Ruling 413 D7, 2026-12-30 (`StudioCopy.DesignerTextNeedsCouncil`) |
| COPY-2128 | Use structured numbers only — proposed — Council source review, Ruling 413 D7, 2026-12-30 (`StudioCopy.StructuredOnlyLabel`, the action of COPY-2127) |
| COPY-2129 | Also sent: how many turns, blocking issues and repairs this session had, and how its last step ended. No earlier message is sent. — proposed — Council source review, lens reads of 38e90d6a, 2026-12-30 (`CouncilDesignReview.Disclosures`: consent card and CLI) |
| COPY-2130 | Workbench sends your words separately from the shared packet and instructions. Later rounds share blind answers, drafts and local checks. Each model can explain its reasoning and propose a complete FoilDSL design. This review checks geometry only. It cannot apply a design or start a solve. — proposed — Council source review, lens reads of 38e90d6a, 2026-12-30 (`CouncilDesignReview.Disclosures`: consent card and CLI) |
| COPY-2131 | The answer and the draft of each model go to the other providers in this council. The terms of each provider govern what it keeps. — proposed — Council source review, lens reads of 38e90d6a, 2026-12-30 (`CouncilDesignReview.Disclosures`: consent card and CLI) |
| COPY-2132 | Names of people, e-mail addresses and phone numbers that you type are not removed. — proposed — Council source review, lens reads of 38e90d6a, 2026-12-30 (`CouncilDesignReview.Disclosures`: consent card and CLI) |
| COPY-2133 | The evaluation of a model does not cover full FoilDSL answers. — proposed — Council source review, lens reads of 38e90d6a, 2026-12-30 (`CouncilDesignReview.Disclosures`: consent card and CLI) |
| COPY-2134 | Stated "`<words as typed>`": `<what was read>` — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefStated`) |
| COPY-2135 | read as `<quantity, relation, value and unit>`. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefRead`) |
| COPY-2136 |  The recipe plans `<value>`. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefPlanned`) |
| COPY-2137 |  The recipe does not use it. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefNotPartOfRecipe`) |
| COPY-2138 |  Replaced by your `<flag>`. (Of two texts that stand together: not used. Replaced by your later words. And for a value that stays: Kept from your earlier words.) — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefReplacedBy`) |
| COPY-2139 |  The recipe counts it in full. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefUpperLoad`) |
| COPY-2140 | added by Workbench — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefSpeedAdded`) |
| COPY-2141 | drag not assessed above `<speed>` in this water: the root passes Reynolds 1,000,000, where the checked section data ends. A limit of the data, not of the wing — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefDragNotAssessedRoot`) |
| COPY-2142 | drag not assessed: the Reynolds number of the tip is under the checked range (50,000 to 1,000,000) — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefDragNotAssessedTip`) |
| COPY-2143 | inside the checked range — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefPointInside`) |
| COPY-2144 | The lowest speed needs a lift coefficient above 0.82. A larger area or a higher first speed lowers it. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefHighLift`) |
| COPY-2145 | not used: `<cause>`. Type for example "`<example>`". — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefNotUsed`) |
| COPY-2146 | Workbench does not know what "`<word>`" does to the value (with no word: Workbench cannot tell what the words do to the value) — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefUnknownWord`) |
| COPY-2147 | it is a wind or a current, no speed of the foil — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefIsWind`) |
| COPY-2148 | the words do not say what it measures — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefNoQuantity`) |
| COPY-2149 | it has no unit — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefNoUnit`) |
| COPY-2151 | there is more than one value for it, and Workbench does not choose — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefTwoValues`) |
| COPY-2152 | the words beside it can be read in more than one way — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefConflict`) |
| COPY-2153 | only a least radius is measured — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefUpperRadius`) |
| COPY-2154 | only the lower end is measured — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefRangeEnd`) |
| COPY-2155 | Workbench does not measure it — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefOtherThing`) |
| COPY-2156 |  You typed no unit. No other unit gives a possible size. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`, behind COPY-2135; `StudioCopy.WingBriefUnitFilled`) |
| COPY-2157 | your word "`<word>`" turns it away (with no word: your words turn it away) — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`, a cause in COPY-2145; `StudioCopy.WingBriefTurnedAway`) |
| COPY-2158 | Your earlier brief was refused and none was accepted since: `<reason>` Type a new brief, or state load, speeds, span and area as flags. — proposed — CN r4 step 0, 2026-12-30 (the reason in COPY-1595; `StudioCopy.WingBriefEarlierRefused`) |
| COPY-2159 | Design council closed, because your words changed. Nothing was sent. Run /wing brief, then /wing council. — proposed — CN r4 step 0, 2026-12-30 (an open consent card when new words come; `StudioCopy.CouncilConsentClosedReceipt`) |
| COPY-2320 | Kept from your earlier words or answers: `<name value, ...>`. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`, for values of the stored document that the words that stand do not name; `StudioCopy.WingBriefKeptValues`) |
| COPY-2321 | No `<weight or foil speed>` in your words: `<value>` assumed. — proposed — CN r4 step 0, 2026-12-30 (the stream after new words, and the receipt of `/wing run`; the offered answer of a solve then reads "`<mass>` kg (assumed)"; `StudioCopy.WingBriefAssumed`) |
| COPY-2322 | it is read as a value of the `<thing>` — proposed — CN r4 step 0, 2026-12-30 (a cause in COPY-2145, with the example "front wing area `<value>` cm2"; `StudioCopy.WingBriefOfThing`) |
| COPY-2323 | What Workbench read: — proposed — CN r4 step 0, 2026-12-30 (the stream after new words on a path without `/wing brief`; the lines of its receipt follow; `StudioCopy.WingBriefReadBack`) |
| COPY-2324 | In words, for the council. The recipe does not use them: `<words>; ...`. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief` and the stream, for lines without a number; `StudioCopy.WingBriefWishes`) |
| COPY-2325 |  A goal, not a limit. (When the planned value misses it, also: The recipe does not meet it.) — proposed — CN r4 step 0, 2026-12-30 (behind COPY-2135, for a size under a heading "goals"; `StudioCopy.WingBriefGoal`) |
| COPY-2326 | Workbench checks your sizes against each other when this one is clear. — proposed — CN r4 step 0, 2026-12-30 (behind a span, an area or an aspect ratio that is asked about, when another of them stands; `StudioCopy.WingBriefSizesWait`) |
| COPY-2327 | its comma, its blank or its fraction can be read in two ways — proposed — CN r4 step 0, 2026-12-30 (a cause in COPY-2145; `StudioCopy.WingBriefNotation`) |
| COPY-2328 | no foil has this value — proposed — CN r4 step 0, 2026-12-30 (a cause in COPY-2145, in the reading below a refused brief; `StudioCopy.WingBriefOutOfRange`) |
| COPY-2329 | Your words name no discipline that Workbench knows: `<discipline>` assumed. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefNoDiscipline`) |
| COPY-2330 | Wing foiling without a style: `<discipline>` assumed. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief`; `StudioCopy.WingBriefNoStyle`) |
| COPY-2331 | Use `<number>` °C — proposed — CN r4 step 0, 2026-12-30 (the chip beside COPY-1944; `StudioCopy.WingWaterDefault`) |
| COPY-2332 | it is not one value that Workbench understands — proposed — CN r4 step 0, 2026-12-30 (a cause in COPY-2145, for a water temperature; `StudioCopy.WingWaterNotUsed`) |
| COPY-2333 |  Each recipe wing shows its own. — proposed — CN r4 step 0, 2026-12-30 (behind COPY-2135 for a root or tip chord; `StudioCopy.WingBriefEachWing`) |
| COPY-2334 | Your `<speed>` is not met: it needs a lift coefficient of `<number>`, and this wing gives `<number>` at 10 degrees. — proposed — CN r4 step 0, 2026-12-30 (a wing of `/wing goal-seek`, Ruling 426 D1; the hydrodynamics lens reads the words; `StudioCopy.WingSpeedNotMet`) |
| COPY-2335 | The lift method trims this wing from `<speed>`, at 10 degrees. Stall is not modelled; the real lowest speed may be higher. — proposed — CN r4 step 0, 2026-12-30 (the same; `StudioCopy.WingSteadyFrom`) |
| COPY-2336 | No drag at `<speed>`: the wing passes Reynolds 1,000,000 there, where the checked section data ends. — proposed — CN r4 step 0, 2026-12-30 (the same; `StudioCopy.WingNoDragAt`) |
| COPY-2337 | Gave way: `<size>` is `<value>`, not `<stated>`. No size of this outline holds every value that you state. — proposed — CN r4 step 0, 2026-12-30 (a wing of `/wing strategize` and `/wing goal-seek`; `StudioCopy.WingGaveWay`) |
| COPY-2338 | This wing does not fly at `<speeds>`, which you state. It is offered for review and is not promoted by this command. — proposed — CN r4 step 0, 2026-12-30 (`/wing promote`, until the button that names the speed is there; `StudioCopy.WingPromoteUnmet`) |
| COPY-2339 | Next step: no wing flies at every speed that you state. Read the lines above, then change a speed, the area or the load. — proposed — CN r4 step 0, 2026-12-30 (the last line of `/wing goal-seek`; `StudioCopy.WingAllUnmet`) |
| COPY-2344 | Gave way: the rounded tip. The edges of this outline leave no room for it. — proposed — CN r4 step 0, 2026-12-30 (a wing of `/wing strategize` and `/wing goal-seek`; `StudioCopy.WingTipStaysSharp`) |
| COPY-2345 | Mean drag `<low>` or `<high>` over `<speeds>`. `<speed>` is (are) not in it. Compare wings over the same speeds only. — proposed — CN r4 step 0, 2026-12-30 (a wing of `/wing goal-seek` when a measured speed has no drag; the hydrodynamics lens reads it; `StudioCopy.WingDragOver`) |
| COPY-2720 | A station needs % or a length: write `at 55 %`. — proposed — CN r7, 2026-12-31 (`FoilSource`: the parser's words for a station without a unit; the number is the one that was typed) |
| COPY-2721 | `<word>` is expected here. / A number is expected here. / A name in quotation marks is expected here. / The document is complete here; nothing may follow it. — proposed — CN r7, 2026-12-31 (`FoilSource`: the parser's words for a syntax fault) |
| COPY-2722 | Likely cost: `<dollars>` to `<dollars>` for `<n>` calls. Basis: the shortest and the longest reply of each model in the first live run, and list prices read on `<date>`. `<model>` was cut off there at `<n>` tokens, so `<n>` is assumed for its longest reply. Price not known for `<models>`; its cost comes on top. — proposed — CN r7, 2026-12-31 (`CouncilModelTable.CostLines`: first line of the council preview, card and command line) |
| COPY-2723 | At most `<dollars>` for `<n>` calls (`<m>` requests): every model fills its longest possible reply each time, and every request is sent twice. — proposed — CN r7, 2026-12-31 (`CouncilModelTable.CostLines`: small, below the likely figure) |
| COPY-2724 | No money stop is set. — proposed — CN r7, 2026-12-31 (`CouncilModelTable.CostLines`) |
| COPY-2725 | Never more than `<dollars>`, by the list prices: before a request goes out, the most that it can cost is set aside. A request without a final cost counts in full. When the rest cannot carry a round, the council closes with what it has. — proposed — CN r7, 2026-12-31 (`CouncilModelTable.CostLines`: the person's own limit) |
| COPY-2726 | `<dollars>` cannot carry the first round, which can cost up to `<dollars>`. Set at least `<dollars>`, or leave a model out. / A money stop needs the price of every model. Price not known: `<models>`. Leave it out, or run without a stop. — proposed — CN r7, 2026-12-31 (`CouncilModelTable.StopProblem`: nothing is sent) |
| COPY-2727 | likely `<dollars>` to `<dollars>`, at most `<dollars>` / price not known — proposed — CN r7, 2026-12-31 (`CouncilModelTable.Text`: the cost of one model) |
| COPY-2728 | No time limit is set. You see how long each model takes, and you can skip one while the others go on. — proposed — CN r7, 2026-12-31 (`CouncilDesignReview.Disclosures`) |
| COPY-2729 | A draft that fails the local check goes back to its own model, at most 2 times in a round. If the coordinator gives no closing answer, the next model that answered closes. — proposed — CN r7, 2026-12-31 (`CouncilDesignReview.Disclosures`) |
| COPY-2730 | Draft failed the local geometry check (`<code>`) at line `<n>`, column `<m>`: `<words>` No performance assessment. — proposed — CN r7, 2026-12-31 (`CouncilDesignReview.AssessmentText`) |
| COPY-2731 | `<provider>` closed the review in place of `<provider>` (`<reason>`). — proposed — CN r7, 2026-12-31 (`CouncilDesignReview.Closing`: end of the status line) |
| COPY-2732 | Stopped at your limit of `<dollars>`: the rest could not carry another round. The finished calls cost `<dollars>`, and `<n>` requests without a final cost come on top. What they gave is kept. — proposed — CN r7, 2026-12-31 (`CouncilDesignReview.Stopped`: end of the status line) |
| COPY-2733 | `<model>` · `<stage>`: the reply was cut off at `<n>` output tokens, thinking included (for a model whose limit leaves the thinking out: thinking not counted), the most that this model can write. / Workbench could not write the cost of this request to the disk, so all that was set aside for it counts. / stopped by you. The request may still be billed. / draft returned, mend `<k>` of 2 (`<code>`, line `<n>`): `<words>` / no further mend was sent. Your limit is near, and the closing answer goes first. / the failed request was not repeated. Your limit is reached. — proposed — CN r7, 2026-12-31 (`CouncilDesignReview.Events`: what happened to a reply that did not simply arrive) |
| COPY-2734 | Measured cost: `<dollars>` at list prices. Not in it: requests, `<n>` without a final cost. Their cost is not known, so the reserved amount is counted: up to `<dollars>`. — proposed — CN r7, 2027-01-01 (`CouncilModelTable.MeasuredText`) |
| COPY-2735 | To set a money stop, preview again with --stop-at-dollars `<n>`. — proposed — CN r7, 2026-12-31 (`WingGoalSeekVerb.WriteConsentAsync`: command line, below COPY-2724) |
| COPY-2736 | Stop at this many US dollars (empty: no stop) — proposed — CN r7, 2026-12-31 (`CouncilConsentCard.StopLabel`) |
| COPY-2737 | Type an amount above 0, such as 25, or leave the field empty. — proposed — CN r7, 2026-12-31 (`CouncilConsentCard.StopInvalid`; the run cannot be sent while it shows) |
| COPY-2738 | Your own limit for this run. It is never passed. — proposed — CN r7, 2026-12-31 (`CouncilConsentCard`: tooltip of the field) |
| COPY-2739 | Waiting for `<number>` `<model>`: `<state>`, `<m:ss>` · … (needed) — proposed — CN r7, 2026-12-31 (`CouncilConsole.Tick`: command line, every 15 seconds) |
| COPY-2740 | No time limit is set. To drop one model, type skip and its number, then Enter: `<list>`. Ctrl+C stops the whole council. — proposed — CN r7, 2026-12-31 (`CouncilConsole`) |
| COPY-2741 | `<model>` is skipped. The others go on. / `<model>` was not skipped: it is not working now, or it is one of the last two models. / No model `<name>` in this council. / Type skip and the number of a model. — proposed — CN r7, 2026-12-31 (`CouncilConsole.Command`) |
| COPY-2742 | Stage `<stage>` ended. Its answers and facts are in `<path>` / The facts of stage `<stage>` could not be written to `<path>`. The council goes on. — proposed — CN r7, 2026-12-31 (`CouncilConsole.Save`) |
| COPY-2743 | `<provider>` · `<model>` / connecting, thinking or writing / `<m:ss>` — proposed — CN r7, 2026-12-31 (`CouncilWaitList`: one row for each model that the council waits for; the time goes on every second) |
| COPY-2744 | Drop — proposed — CN r7, 2026-12-31 (`CouncilWaitList`: the button of a row; accessible name "Drop `<provider>` · `<model>`") |
| COPY-2745 | Go on without `<provider>` · `<model>`. Its request may still be billed. — proposed — CN r7, 2026-12-31 (`CouncilWaitList`: tooltip of the button) |
| COPY-2746 | A council was cut off, or still runs, since `<time>`: `<n>` requests have no outcome. At most `<dollars>` may have been billed. It counts below. — proposed — CN r7, 2026-12-31 (`CouncilLedger.Lines`: before the next council, card and command line) |
| COPY-2747 | Earlier wing requests on this computer: `<dollars>` by reported usage, and at most `<dollars>` more without a final cost. `<n>` older requests have no cost on record. — proposed — CN r7, 2026-12-31 (`CouncilLedger.Lines`) |
| COPY-2748 | Earlier runs used `<dollars>` of `<dollars>`. Nothing is left for another. — proposed — CN r7, 2026-12-31 (`WingGoalSeekVerb`, `--stop-at-total-dollars`) |
| COPY-2749 | list prices read on `<date>`, `<n>` days ago: check them before you rely on these figures — proposed — CN r7, 2026-12-31 (`CouncilModelTable.PriceDate`: from 31 days on) |
| COPY-2750 | reply broke off before the provider closed it — proposed — CN r7, 2026-12-31 (`MultiModelRigorCouncil.PlainReasonForCode`) |
| COPY-2751 | Not a council: fewer than two models answered — proposed — CN r7, 2026-12-31 (badge of a failed review) |
| COPY-2752 | Earlier and running councils use all of the total. Nothing is left for another. — proposed — CN r7, 2026-12-31 (`WING-COUNCIL-STOP-TOO-LOW`) |
| COPY-2753 | Another council runs without an amount, so a total for all runs cannot be kept. Wait until it ends, or stop it. — proposed — CN r7, 2026-12-31 (`WING-COUNCIL-RUNNING`) |
| COPY-2754 | The amount of this council could not be reserved. Nothing was sent. — proposed — CN r7, 2026-12-31 (`ASSISTANT-IO`) |
| COPY-2755 | A total of `<amount>` is set for all councils while another one runs, so this one needs an amount. — proposed — CN r7, 2026-12-31 (`WING-COUNCIL-AMOUNT-NEEDED`) |
| COPY-2756 | An API key has at least `<n>` characters. — proposed — CN r7, 2026-12-31 (`CRED-TOO-SHORT`) |
| COPY-2757 | Measured cost: at most `<dollars>` at list prices. A provider left out the size of the input, so the highest possible input is counted. — proposed — CN r7, 2026-12-31 (`CouncilModelTable.MeasuredText`; "at most" also stands in COPY-2747 and in the stop sentence) |
| COPY-2759 | The record of earlier wing requests could not be read, so what they cost and how many went out today is not known. Nothing was sent. Close other programs that use `<path>`, then try again. — proposed — CN r7, 2027-01-01 (`WING-COUNCIL-LEDGER-UNREADABLE`) |
| COPY-2790 | If the connection breaks before a reply is whole, or a provider is busy or reports a fault of its own, the request is sent once more. It may be billed twice. A reply that was cut for length is asked for once more when the model can write more. Nothing else is tried again: a refusal, a key that does not work, or an account without credit ends that request. A repeat that your money stop cannot carry is not sent. — proposed — CN r7, 2027-01-01 (`CouncilDesignReview.Disclosures`) |
| COPY-2791 | Line `<n>` of the record of earlier wing requests is damaged, so what they cost is not known. Nothing was sent. The file is `<path>`. Repair that line. Or rename the file and keep it: Workbench then starts a new record, and earlier costs and the requests of today no longer count. — proposed — CN r7, 2027-01-01 (`WING-COUNCIL-LEDGER-UNREADABLE`, `CouncilLedger.Damaged`) |
| COPY-2792 | The last line of the record of earlier wing requests was written only in part, as after a crash. It is kept in `<path>`. What its request had set aside counts in full below. — proposed — CN r7, 2027-01-01 (`CouncilLedger.Lines`: once, before the next council) |
| COPY-2793 | How many requests went out today could not be read. Nothing was sent. — proposed — CN r7, 2027-01-01 (`ASSISTANT-QUOTA-UNAVAILABLE`, `AssistantRequestCount`) |
| COPY-2346 | Outside your constraints: `<size and value>`, you asked for `<stated>`. No size of this outline holds every value that you state. — proposed — CN r4 step 0, 2026-12-30 (a wing of `/wing strategize` and `/wing goal-seek`; COPY-2337 is for a wish; `StudioCopy.WingOutside`) |
| COPY-2347 | Pressure screen at `<speed>`: margin `<number>` at `<station>`, with the wing at 10 degrees, beyond the lift method. A screen, not a prediction. — proposed — CN r4 step 0, 2026-12-30 (words of the hydrodynamics lens; shown when the screen at the added lowest speed is not passed; `StudioCopy.WingPressureScreen`) |
| COPY-2348 | It is shown for review and is not promoted. — proposed — CN r4 step 0, 2026-12-30 (behind COPY-2346, `/wing promote` of a wing outside a constraint, Ruling 428 D2; `StudioCopy.WingPromoteOutside`) |
| COPY-2349 | Drag at `<speed>` is not assessed: part of the wing is beyond the lift method at this speed. — proposed — CN r4 step 0, 2026-12-30 (a wing card, at a speed where a strip is outside the method record; `StudioCopy.WingDragNotAssessed`) |
| COPY-2450 | Smallest pressure margin `<margin>`, at `<speed>`, at `<station>`, with the section at `<angle>` degrees. A screen, not a prediction. — proposed — CN r4 step 0, 2026-12-30 (a wing card and `/wing goal-seek`, in the place of the critical speed, which mixed two speeds; the hydrodynamics lens reads it; `StudioCopy.WingSmallestMargin`) |
| COPY-2451 | Promote, although `<speed>` is not met — proposed — CN r4 step 0, 2026-12-30 (the button of a wing that misses a stated speed, Ruling 426 D1; `StudioCopy.WingPromoteAlthough`) |
| COPY-2452 | Tip corners rounded by `<radius>` mm. / Tip corners rounded by `<radius>` mm at the leading edge and `<radius>` mm at the trailing edge. — proposed — CN r4 step 0, 2026-12-30 (a wing card and the receipts of a recipe; `StudioCopy.WingCorners`) |
| COPY-2453 | "`<words>`" is not used by the recipe yet. — proposed — CN r4 step 0, 2026-12-30 (behind a stated size with a direction, such as "the smaller the better"; `StudioCopy.WingWishNotUsed`) |
| COPY-2455 | The order of these wings takes their drag and a pressure screen. — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing goal-seek` with more than one offered wing; `StudioCopy.WingOrder`) |
| COPY-2456 | Pressure screens on this card: smooth wing, steady straight flight, deep-water pressures at `<depth>` m; no roughness, gust, turn or tip vortex. — proposed — CN r4 step 0, 2026-12-30 (once on a wing card and once in the receipt of `/wing goal-seek`, in the words of the hydrodynamics lens; `StudioCopy.WingScreenScope`) |
| COPY-2457 | Left out of this request, because it is a quotation: `<words>`. Type it without quotation marks to send it. — proposed — CN r4 step 0, 2026-12-30 (the consent of a request to an assistant; `AssistantCopy.ConsentLeftOut`) |
| COPY-2458 | Span `<span>` and area `<area>` give an aspect ratio of `<value>`, not `<asked>`. Which of the three may give way? — proposed — CN r4 step 0, 2026-12-30 (the reading of a brief, and its refusal, when the three sizes contradict each other; `StudioCopy.WingSizesConflict`) |
| COPY-2459 | A quotation mark is never closed, so the rest of its line is left out. Close it, or take it out. — proposed — CN r4c, 2026-12-31 (the reading of a brief, behind COPY-2340; `StudioCopy.WingBriefQuoteOpen`) |
| COPY-2460 | Drag not valid: this wing has a step that the lattice cannot see. — proposed — CN r4c, 2026-12-31 (a stored wing whose arch, twist or edge jumps between two control points, Ruling 434 D1; `WingShapeSteps.StoredReason`) |
| COPY-2464 |  That is outside what you state. — proposed — CN r4c, 2026-12-31 (the receipt of `/wing brief`, behind COPY-2136 where the plan misses a stated limit; `StudioCopy.WingBriefPlanOutside`) |
| COPY-2461 | Used, in the arch of the wings with drooped tips: `<words>`. The leading edge rises to `<share>` % of the half span above the root, and the tips stand `<share>` % below it. These heights are Workbench's own choice and can change. Ventilation is not computed. — proposed — CN r4c, 2026-12-31 (the reading of a brief that asks for a gull, a moustache or a polyhedral wing, Ruling 435 D1; `StudioCopy.WingBriefGullUsed`) |
| COPY-2474 | Gull: the leading edge stands highest `<share>` % of the half span (`<height>` mm) above the root, at `<place>` % of the half span. The tips stand `<share>` % (`<height>` mm) [below, above] the root. Workbench chose to measure it so, and that can change. — proposed — CN r4c, 2027-01-01 (a wing card, the receipts of a recipe and the command line, Ruling 444 D4; `WingArch.Words`) |
| COPY-2475 | The area of `<area>` cm² is the projected one, as you state it. The surface along the arch is `<area>` cm². — proposed — CN r4c, 2026-12-31 (the same places, where the two differ by more than 1 %; `StudioCopy.WingTwoAreas`) |
| COPY-2476 | Straight-beam estimate: the curve of the arch is not in it; this wing bends more. — proposed — CN r4c, 2026-12-31 (the stiffness rows of the Studio for an arch that is not flat, the structures lens; `StudioCopy.StiffnessArch`) |
| COPY-2477 | Not assessed: the arch is steeper than 25 degrees, where Workbench stops its straight-beam estimate. The limit is its own and no standard. — proposed — CN r4c, 2026-12-31 (the same rows; `StudioCopy.StiffnessNotAssessed`) |
| COPY-2462 | Trailing edge: at least `<thickness>` mm is asked for; the drawing is sharp. — proposed — CN r4c, 2026-12-31 (the receipt of `/wing brief`, Ruling 433 D4; `StudioCopy.WingTrailingEdgeAsked`) |
| COPY-2463 | Tip end `<thickness>` mm thick, under 0.8 mm (practitioner assumption, not sourced). Finish by hand. The trailing edge is drawn sharp. — proposed — CN r4c, 2026-12-31 (a wing card and the receipts of a recipe with a thin tip end, the manufacturing lens; `StudioCopy.WingThinTip`) |
| COPY-2465 | Each wing is a recipe for your brief, measured. Workbench did not search for a better one. — proposed — CN r4c, 2026-12-31 (once on a wing card, once in the receipt of `/wing goal-seek` and in the command line, Ruling 440; `StudioCopy.WingRecipesMeasured`) |
| COPY-2466 | On fifteen recipes the drag moved by up to 3 % when the lattice had twice the strips. That is what was seen, and no ceiling. — proposed — CN r4c, 2026-12-31 (the same places; `StudioCopy.WingGridUncertainty`) |
| COPY-2478 | Ordered by the earlier rule — proposed — CN r4c, 2026-12-31 (in the place of the rank of a stored wing whose neighbour in the order is not offered any more; `StudioCopy.WingEarlierOrder`) |
| COPY-2467 | your words take it back, or give another value for the same quantity — proposed — CN r4c, 2026-12-31 (the cause in COPY-2145 for a value that a later statement opens; `StudioCopy.WingBriefOtherValue`) |
| COPY-2468 | The lattice cannot resolve the `<curve>` at `<distance>` mm from the root, read on 24 and 48 strips a half. The drag is not valid. — proposed — CN r4c, 2026-12-31 (row Shape in the labels of an analysis, for a wing that a person drew with a sharp bend, the geometry lens; `Labels.LatticeStep`) |
| COPY-2469 | Used, in the outline of the wing Sheared Ellipse Carve: `<words>`. It is a sheared ellipse: the trailing edge is near straight, and the leading edge sweeps back in a curve. Among three wings it takes the place of the recipe `<name>`. — proposed — CN r4c, 2026-12-31 (the reading of a brief, Ruling 435 D1; `StudioCopy.WingBriefOutlineUsed`) |
| COPY-2470 | Drag computed, tip strips not judged: `<count>` strips, `<share>` % of the span and `<share>` % of the area, are swept past 30 degrees. They hold up to `<share>` % of the profile drag. Their lift and drag are in the totals as computed. A difference smaller than their drag decides nothing. — proposed — CN r4c, 2026-12-31 (a wing card, the receipt of `/wing goal-seek`, the promotion and `wing explain`, Rulings 435 D2 and 438 D3; the hydrodynamics and CFD lenses read the words; `StudioCopy.WingTipLine`) |
| COPY-2471 | Not ranked — proposed — CN r4c, 2026-12-31 (in the place of the rank of such a wing; `StudioCopy.WingNotOrdered`) |
| COPY-2472 | Promote, although its tip strips are not judged — proposed — CN r4c, 2026-12-31 (the button of such a wing, alone or behind COPY-2451; `StudioCopy.WingPromoteTip`, `StudioCopy.WingTipNotJudged`) |
| COPY-2473 | The drag of this wing is computed, and its tip strips are not judged. The button of its card promotes it; this command does not. — proposed — CN r4c, 2026-12-31 (the typed promotion of such a wing; `StudioCopy.WingPromoteTipTyped`) |
| COPY-2640 |  before its corners are rounded, which leave a flat end of `<length>` mm — proposed — CN r4c, 2026-12-31 (behind the tip chord in the line of sizes of a wing with rounded corners; a taper means the chord before the rounding, the human's ruling of 2026-12-31; `StudioCopy.WingFlatEnd`) |
| COPY-2641 | No drag at `<speed>`: the outer `<share>` % of the half span is below Reynolds 50,000 there, where the checked section data begins. — proposed — CN r4c, 2026-12-31 (a wing card, the receipt of `/wing goal-seek` and `wing explain`; the words of the hydrodynamics lens; `StudioCopy.WingNoDragBelow`) |
| COPY-2642 | At `<speed>` the lift method counts the tip's lift in full. Below Reynolds 50,000 a real tip may lift less and stall early. — proposed — CN r4c, 2026-12-31 (behind COPY-2641; `StudioCopy.WingSlowTipLift`) |
| COPY-2643 | Not ranked: no drag at `<speed>`, the lowest speed you state. — proposed — CN r4c, 2026-12-31 (the same places; `StudioCopy.WingNoPlace`) |
| COPY-2644 | The lowest speed is not assessed: [more than 3 % of the area is below Reynolds 50,000 there, the part below Reynolds 50,000 there carries more than 3 % of the lift, the strips that are not judged there, below Reynolds 50,000 or for another reason, hold together more than 3 % of the area or of the lift]. — proposed — CN r4c, 2026-12-31, the reason that applied since 2027-01-01 (in the place of COPY-2335; 3 % is a judgement of the lens; `StudioCopy.WingLowestNotAssessed`, `WingSlowTip.WhyNotAssessed`) |
| COPY-2645 | Used, in the corners of the tip: `<words>`. Each wing names its radii. — proposed — CN r4c, 2026-12-31 (the reading of a brief that asks for a rounded tip; `StudioCopy.WingBriefRoundedUsed`) |
| COPY-2646 | The roll damping below is a strip estimate from the plan alone; it is the same for a flat wing. — proposed — CN r4c, 2026-12-31 (the receipt of `/wing goal-seek`, above the screening numbers; the words of the hydrodynamics lens; `StudioCopy.WingRollDamping`) |
| COPY-2647 | Drooped tips act in sideslip: the wing levels itself less, which riders feel as looser roll. Workbench does not size that effect. — proposed — CN r4c, 2026-12-31 (behind COPY-2646 and on the card, for a wing whose tips stand below its root; the same lens; `StudioCopy.WingDroopRoll`) |
| COPY-2648 | used: each wing has three sections. The first wing has `<name>` (`<thickness>` %) at the root, `<name>` (`<thickness>` %) at 55 % of the half span and `<name>` (`<thickness>` %) at the tip. They are not optimized for your goals. — proposed — CN r4c, 2026-12-31 (the reading of a brief that asks for three sections; `StudioCopy.WingBriefThreeSections`) |
| COPY-2649 | The sections of the recipes are Workbench's own. None is an Eppler section or made from one. — proposed — CN r4c, 2026-12-31 (the reading of a brief that names Eppler; `StudioCopy.WingBriefNoEppler`) |
| COPY-2650 | Your words chose this shape. — proposed — CN r4c, 2026-12-31 (the first line of the wing that the words of a brief bring; `StudioCopy.WingYourWords`) |
| COPY-2651 | Not ranked: the drag of its very tip cannot be judged. — proposed — CN r4c, 2026-12-31 (behind COPY-2650 where the tip strips are not judged; `StudioCopy.WingWhyNotRanked`) |
| COPY-2652 | Your words chose `<name>`, and it is not the first of the order, so nothing is promoted for you. The button on its card takes it; /wing promote `<name>` takes the first. — proposed — CN r4c, 2026-12-31 (the end of `/wing run`; `StudioCopy.WingRunBeside`) |
| COPY-2653 | Your `<speed>` kn is tight: this wing trims there with less than the 15 % allowance. About `<area>` cm² would meet the allowance in the lift method[, and that is outside the area that you state]. — proposed — CN r4c, 2026-12-31 (behind COPY-2449 on the card of a wing and in the command line; `WingLowestSpeed.TightWords`) |
| COPY-2654 | The tips, `<share>` % of the area and `<share>` % of the lift, are swept past 30 degrees and are not judged; their drag counts as computed. — proposed — CN r4c, 2026-12-31 (before COPY-2445 in the local verdict of such a wing, and behind the drag of `/analyze`; `StudioVerdictWords.TipStrips`) |
| COPY-2655 | Between `<speed>` and `<speed>` kn it trims too, but part of the wing is past another limit of the lift method. — proposed — CN r4c, 2026-12-31 (behind COPY-2449 where COPY-2335 stands too; `WingLowestSpeed.BetweenWords`) |
| COPY-2656 | This council answers in a fixed format that cannot hold `<shape>` yet. Its wings will have another shape. /wing strategize --structured-only and then /wing goal-seek give you your shape, without a model. — proposed — CN r4c, 2026-12-31 (in the consent of a council before anything is sent, also where the session has a consent; `StudioCopy.CouncilLacksShape`) |
| COPY-2657 | Nothing is promoted for you: your words ask for `<shape>`, and this council cannot draw it yet. The button on its card takes the council's pick, which has another shape. /wing strategize --structured-only and then /wing goal-seek give you your shape, without a model. — proposed — CN r4c, 2026-12-31 (the end of such a `/wing run`; `StudioCopy.CouncilPickHasAnotherShape`) |
| COPY-2658 | used: the gull rises to this share of the half span, measured at the leading edge. Each wing names its height in millimetres. — proposed — CN r4c, 2027-01-01 (behind COPY-2134 for "a 5 percent gull"; `StudioCopy.WingBriefGullHeight`) |
| COPY-2659 | not used: Workbench draws one gull, which rises to `<share>` % of the half span at the leading edge. Another height cannot be set yet. — retired 2027-01-02 by FR-369: another height is drawn (COPY-2991) — CN r4c, 2027-01-01 (behind COPY-2134 for a gull of another height, FR-369; `StudioCopy.WingBriefOtherGullHeight`) |
| COPY-2660 | Drooped tips: the leading edge of the tip stands `<share>` % of the half span (`<height>` mm) below the root. — approved — operator 2027-01-01 — CN r4c (the drooped tips of 8 % are the default of the ellipse; in the place of COPY-2474 for a wing that is no gull; `WingArch.Words`) |
| COPY-2661 | `<name>` is your open wing now. Rerun screening before you promote another. — proposed — CN r4c, 2027-01-01 (the state line of the wing table after one of its wings was promoted, in place of "Out of date"; `StudioCopy.WingTableTaken`) |
| COPY-2454 | `<speed>` is not met. — proposed — CN r4 step 0, 2026-12-30 (the receipt of COPY-2451; `StudioCopy.WingPromotedAlthough`) |
| COPY-2340 | Quoted, not used as a wish, and not sent to any model: "`<words>`"; ... . — proposed — CN r4 step 0, 2026-12-30 (the receipt of `/wing brief` and the stream, for a quotation of more than four words or one that tells a system what to do; the AI Systems lens reads it; `StudioCopy.WingBriefQuoted`) |
| COPY-2341 |  Workbench took "`<typed>`" for "`<read>`". — proposed — CN r4 step 0, 2026-12-30 (behind COPY-2135, for two letters that changed places in the name of a quantity; `StudioCopy.WingBriefSlip`) |
| COPY-2342 | it is the same value in another unit — proposed — CN r4 step 0, 2026-12-30 (a cause in COPY-2145; `StudioCopy.WingBriefSameValue`) |
| COPY-2343 | it is a tolerance; only the value before it is read — proposed — CN r4 step 0, 2026-12-30 (a cause in COPY-2145; `StudioCopy.WingBriefTolerance`) |
| COPY-2300 | `<speed>`, stated in the brief · `<angle>`°, the angle at which the front wing alone carries `<load>` · `<salt or fresh>` water, `<t>` °C — or, without an answer at the point: `<load>` on the front wing alone — proposed — st-r6, 2026-12-31 (Ruling 424: once, above the rows of the verdict; the load is in the unit of the units setting, in kilograms the figures that the person typed: `98 kg (90 kg rider and up to 8 kg gear)`; `StudioVerdictWords`) |
| COPY-2301 | `<speed>`: middle of the `<discipline>` cruise band (`<low>` to `<high>`) — proposed — st-r6, 2026-12-31 (Ruling 424: the same line, no stated speed; `StudioVerdictWords`) |
| COPY-2302 | `<speed>`: middle of the `<discipline>` cruise band, inside your `<a>` to `<b>` — or: the end of your `<a>` to `<b>` that is nearest to the `<discipline>` cruise band — or: inside your `<a>` to `<b>`, the speed nearest to the middle of the `<discipline>` cruise band that can be assessed — proposed — st-r6, 2026-12-31 (Ruling 424: the same line, a stated range; `StudioVerdictWords`) |
| COPY-2303 | `<speed>`: middle of your cruise range, `<a>` to `<b>` — or: the speed nearest to your cruise speed of `<v>` that can be assessed — or: the speed nearest to the middle of your cruise range, `<a>` to `<b>`, that can be assessed — proposed — st-r6, 2026-12-31 (Ruling 424: the same line, a stated cruise; `StudioVerdictWords`) |
| COPY-2304 | an assumed `<load>` — proposed — st-r6, 2026-12-31 (Ruling 424: in COPY-2300, when nobody typed the mass; `StudioVerdictWords`) |
| COPY-2305 | 2.5° fixed angle, no load given — proposed — st-r6, 2026-12-31 (Ruling 424: in COPY-2300, without any load; `StudioVerdictWords`) |
| COPY-2306 | The brief also states `<speed>`, but the drag data does not cover part of the wing there, so this verdict is at `<speed>`. — proposed — st-r6, 2026-12-31 (Ruling 424: under the glide row; UX read; `StudioVerdictWords`) |
| COPY-2307 | The brief also states `<speed>`, but no angle from −4° to 10° carries `<load>` there, so this verdict is at `<speed>`. — proposed — st-r6, 2026-12-31 (Ruling 424: the same; `StudioVerdictWords`) |
| COPY-2308 | The brief also states `<speed>`, but carrying `<load>` there takes part of the wing beyond what the lift method covers, so this verdict is at `<speed>`. — proposed — st-r6, 2026-12-31 (Ruling 424: the same; `StudioVerdictWords`) |
| COPY-2309 | , outside the `<discipline>` cruise band (`<low>` to `<high>`) — or: , outside your cruise range (`<a>` to `<b>`) — proposed — st-r6, 2026-12-31 (Ruling 424: the end of COPY-2306 to 2308; `StudioVerdictWords`) |
| COPY-2310 | Not assessed at `<speed>`: the drag data does not cover part of the wing at this speed, because `<reason>`. — or, when the cause is not the range of the data: Not assessed at `<speed>`: `<reason>`. — proposed — st-r6, 2026-12-31 (Ruling 424: in place of a drag; UX read; `StudioVerdictWords`) |
| COPY-2311 | its widest chords are too wide for this speed (Reynolds number above 1,000,000, where the data ends) / its narrowest chords are too narrow for this speed (Reynolds number below 50,000, where the data starts) / the water meets it at an angle that the data does not hold / the drag calculation did not settle for part of the wing / the section shape of part of the wing is outside what the drag calculation can describe / part of the wing has no section shape on record / the drag calculation gave no value for part of the wing / the program could not compute the drag. This is a fault of the program, not of the wing — proposed — st-r6, 2026-12-31 (Ruling 424: the reasons of COPY-2310; no reason prints a code; `StudioVerdictWords`) |
| COPY-2312 | The method can assess this wing from `<low>` to `<high>` with this load, in this water. That is the reach of the method, not the wing's speed range. — proposed — st-r6, 2026-12-31 (Ruling 424: after COPY-2310, 2316 and 2317; both ends are confirmed by an estimate; `StudioVerdictWords`) |
| COPY-2313 | No speed with an answer was found for this load in this water. — proposed — st-r6, 2026-12-31 (Ruling 424: in place of COPY-2312; `StudioVerdictWords`) |
| COPY-2314 | Lift-to-drag ratio of the front wing alone at this speed and angle; mast, fuselage and tail are not in it. The brief sets no target for it. — beside a 3D result: Lift-to-drag ratio of the wing at this speed and angle. The brief sets no target for it. — proposed — st-r6, 2026-12-31 (Ruling 424: the glide row, status Computed; `StudioVerdictWords`, `StudioNarrativeBuilder`) |
| COPY-2315 | Lift `<lift>`, speed not recorded. Drag not shown: older drags could leave out a part of the wing. — proposed — st-r6, 2026-12-31 (Ruling 424: a decision stored before its point was; `StudioExplainBuilder.DecisionLines`) |
| COPY-2316 | Not assessed at `<speed>`: no angle from −4° to 10° carries `<load>`. At `<10 or −4>`° the wing lifts `<lift>`. — proposed — st-r6, 2026-12-31 (Ruling 424: hydrodynamics lens; `StudioVerdictWords`) |
| COPY-2317 | Not assessed at `<speed>`: carrying `<load>` takes part of the wing beyond what the lift method covers. Stall is not modelled, so the wing may not carry this load. — proposed — st-r6, 2026-12-31 (Ruling 424: hydrodynamics lens; `StudioVerdictWords`) |
| COPY-2318 | Working out the local verdict… — or, after 3 s, only while another speed is tried: Still working: trying another speed… — gate P5 in that time: The verdict does not stand yet, so its numbers are not checked against the results. — proposed — st-r6, 2026-12-31 (Ruling 424: beside a moving mark while no verdict stands; `StudioVerdictWords`) |
| COPY-2319 | Not compared: this wing is at `<speed>`, the last decision at `<speed>`. — or, at one speed: Not compared: `<load, water temperature or water density>` `<value>` here, `<value>` at the last decision. — a value that an older decision does not hold: not recorded — then: To compare two revisions, run both in 3D at the same speed, load and water, then type /compare r1 r2. — proposed — st-r6, 2026-12-31 (Ruling 424: `/analyze`; `StudioExplainBuilder.DecisionLines`) |
| COPY-2350 | At `<speed>`, the top of your range: front wing drag `<n2>` or `<n4>`, computed, not validated. The two numbers assume a more and a less disturbed inflow; they are not an error band. The verdict and targets do not use it. — with a stated cruise speed: At `<speed>`, your cruise speed: front wing drag `<n2>` or `<n4>`, computed, not validated; at `<speed>`, the top of your range: `<n2>` or `<n4>`, computed, not validated. … — behind Details: Drag at `<speed>` kn, computed, not validated: The two numbers assume a more and a less disturbed inflow (Ncrit 2 and 4); they are not an error band. The widest chords are at Reynolds number `<Re>`, above `<limit>`, where the checked data ends. — proposed — st-r6, 2026-12-31 (Ruling 424: Ruling 425; the terms of the method moved behind Details with the Coordinator's word of 2026-12-31; `StudioScreenWords`) |
| COPY-2351 | No drag at `<speed>`: Reynolds number `<Re>` is above `<bound>`, where the calculation stops. — or: No drag at `<speed>`: `<reason of COPY-2311>`. — proposed — st-r6, 2026-12-31 (Ruling 424: the flagged line above the bound; `StudioScreenWords`) |
| COPY-2352 | No drag at `<speed>`: no angle from −4° to 10° carries `<load>`. — or: No drag at `<speed>`: carrying `<load>` takes part of the wing beyond what the lift method covers. — proposed — st-r6, 2026-12-31 (Ruling 424: the flagged line; `StudioScreenWords`) |
| COPY-2353 | `<target>` (inferred) — proposed — st-r6, 2026-12-31 (Ruling 438, AW-05: a target of the goal scorecards that Workbench inferred; it is shown and judges nothing, as COPY-2408 does for a default) |
| COPY-2354 | Pressure screen at `<speed>`, `<angle>`°, `<depth>` m: the lowest pressure stays above vapour pressure and uses `<n>` % of the pressure available. A screen, not a prediction: smooth wing, steady straight flight, deep-water pressures; no roughness, gust, turn or tip vortex. — in the row: uses `<n>` % of the pressure available at `<speed>` — proposed — st-r6, 2026-12-31 (Ruling 424: the stated speed with the largest part used governs, each at its own angle; hydrodynamics lens; `StudioScreenWords`) |
| COPY-2355 | No verdict: no wing is open. Open or seed a hydrofoil first. — proposed — st-r6, 2027-01-01 (/verdict without a wing; `StudioVerdictWords`) |
| COPY-2356 | No verdict for this command: the wing or its brief changed, or the wing was closed, before it was worked out. Type /verdict for the one that stands now. — proposed — st-r6, 2027-01-01 (/verdict and /analyze whose run was replaced; `StudioVerdictWords`) |
| COPY-2357 | The local verdict could not be worked out: `<reason>`. — or, without a reason of the program's own: the calculation stopped with an error. — then: Type /verdict to try again. — or, when the lift and the drag stand and only the screen failed: The pressure screen could not be worked out: `<the same two endings>` — proposed — st-r6, 2027-01-01 (the verdict surface, /verdict and /analyze; `StudioVerdictWords`) |
| COPY-2358 | Nothing was sent: the wing, its brief or the shown 3D result changed after this request was prepared. Ask again. — or, after the send: The answer of the assistant is not shown: the wing, its brief or the shown 3D result changed after it was asked. Ask again. — proposed — st-r6, 2027-01-01 (a request to the assistant that holds the figures of an older question; `StudioVerdictWords`) |
| COPY-2359 | Lift and drag of this decision: not computed. — proposed — st-r6, 2027-01-01 (a decision whose own run was replaced or failed; `StudioExplainBuilder`) |
| COPY-2440 | Pressure screen at `<speed>`, `<angle>`°, `<depth>` m: the lowest pressure falls below vapour pressure at `<place>`; cavitation can start there. A screen, not a prediction: … — proposed — st-r6, 2026-12-31 (Ruling 424: at or below zero; the place in words, `35 % of the half span, 4 % of the chord, upper side`; `StudioScreenWords`) |
| COPY-2441 | `<depth>` m, the preset for `<discipline>` — proposed — st-r6, 2026-12-31 (Ruling 424: a brief without a depth; the cards of the brief show the same depth; `StudioScreenWords`) |
| COPY-2442 | Not screened at `<speed>`: `<cause as in COPY-2352>` — or: Not screened at `<speed>`: the pressure could not be computed there. — proposed — st-r6, 2026-12-31 (Ruling 424: `StudioScreenWords`) |
| COPY-2443 | , middle of the cruise band — proposed — st-r6, 2026-12-31 (Ruling 424: behind the speed of COPY-2354 when none is stated; the row then only informs; `StudioScreenWords`) |
| COPY-2444 | The section drag was compared with XFOIL, a calculation, and not with a measurement. — proposed — st-r6, 2026-12-31 (Ruling 424: Ruling 431 D1; one row, so that the state of each section can take its place; `StudioVerdictWords`) |
| COPY-2445 | Computed for a sharp trailing edge; a built edge is not included. — proposed — st-r6, 2026-12-31 (Ruling 424: Ruling 431 D2; `StudioVerdictWords`) |
| COPY-2446 | Lift is computed without viscosity. Sections measured in air near Reynolds 1 million carried up to 15 % less lift per degree; the angle and the lowest speed may be higher. — proposed — st-r6, 2026-12-31 (Ruling 424: Ruling 433 D6, behind Details; `StudioVerdictWords`) |
| COPY-2447 | Working out the pressure screen… — proposed — st-r6, 2026-12-31 (Ruling 424: while the verdict stands and its screens do not yet; `StudioVerdictWords`) |
| COPY-2448 | The critical speed of the pressure screen lies above the target speed. / … lies less than 1.5 kn above the target speed. / … lies below the target speed; cavitation can start before it. / The critical speed of the pressure screen at this angle. — each with: A screen, not a prediction. — stiffness without a stated limit: Bending and twist under the load (sizing estimate only). The brief states no limit for it. — its target: `<n> % of the half span, Workbench's own value for your wish` — or: `<n> % of the half span, a default` — proposed — st-r6, 2026-12-31 (Ruling 424: beside a 3D result, and the stiffness row; `StudioNarrativeBuilder`) |
| COPY-2449 | Heading of the row in the verdict: Lowest speed — The front wing alone carries `<load>` from `<speed>`, inside every limit of the lift method. Stall is not modelled; the real lowest speed may be higher. — or: Not computed: the brief gives no load. — behind Details: Lowest speed: the wing stands at the first limit it meets, 10 degrees of wing angle, 10 degrees from zero lift on a strip, or a strip lift coefficient of 1.0. Half a percent is added, and the speed is rounded up to the next 0.1 kn. — proposed — st-r6, 2026-12-31 (Ruling 438, AW-04: the one lowest speed of every surface, `WingLowestSpeed`; `StudioVerdictWords.LowestSpeed`) |
| COPY-2370 |  (Workbench default) — proposed — st-r6, 2027-01-01 (behind each value of the parameter walkthrough and of the brief line of /analyze that the person did not state; `InfeasibleParameterGriller`) |
| COPY-2371 | Leave it to Workbench: `<value>` (Workbench default) — with: You did not state it, and the brief will not say that you did. — proposed — st-r6, 2027-01-01 (in place of "Keep `<value>`" in the parameter walkthrough, for such a value; `InfeasibleParameterGriller`) |
| COPY-2373 | Takeoff `<speed>`, by an earlier method; not comparable with a lowest speed — proposed — st-r6, 2027-01-01 (a decision of an older project, whose takeoff speed was estimated at 8° of wing angle; `StudioExplainBuilder`) |
| COPY-2000 | The solver's output was not captured, so its build and its turbulence limits could not be checked. There is no result; the case files are kept. — proposed — rl-r1, 2026-12-29 (FR-210: a solve that ended with code 0 and no captured output; `CfdCasePipelineService.SolverOutputLost`) |
| COPY-2001 | The mesh could not be built (mesher code `<code>`), so nothing was solved. Open the Run area and choose Explain this failure. — proposed — rl-r1, 2026-12-29 (punchlist 15: a mesh step with no reason of its own; `CfdCasePipelineService.MeshExitFormat`) |
| COPY-2002 | The solver stopped before it finished (solver code `<code>`), so there is no result. Open the Run area and choose Explain this failure. — proposed — rl-r1, 2026-12-29 (punchlist 15: a solve step with no reason of its own; `CfdCasePipelineService.SolveExitFormat`) |
| COPY-2003 | The test run stopped before it finished (solver code `<code>`), so the solver is not verified. — proposed — rl-r1, 2026-12-29 (punchlist 15: the setup's test run; `SolverLauncher.ExecuteInPreparedDirectoryAsync`) |
| COPY-2004 | The kill inside the solver's Linux system was not confirmed, so the solver may still be running. — proposed — rl-r1b, 2026-12-29 (G-06: added to the reason of a stopped run without a clean scan; `CfdCasePipelineService.KillNotConfirmed`) |
| COPY-2005 | The mesh was stopped at its time limit after `<minutes>` min, so nothing was solved; the case files are kept. — proposed — rl-r1b, 2026-12-29 (G-05; `CfdCasePipelineService.MeshTimeLimitFormat`) |
| COPY-2006 | the solver log was not read past iteration `<n>` — proposed — rl-r1b, 2026-12-29 (G-02: the shortfall of a run whose log stops before its files; `CfdRunStateMachine.CriterionShortfall`) |
| COPY-2007 | Turbulence bounding: Not recorded — proposed — rl-r1b, 2026-12-29 (G-02: the Run area's line when the count is unknown; `RunWorkspaceView`) |
| COPY-2008 | the solver log was not read to its end — proposed — rl-r2, 2026-12-30 (F7, G-03: the shortfall of a run with no solver log, or with one that lacks the solver's End line; `CfdRunStateMachine.CriterionShortfall`, also printed by `cfd-run harvest`) |
| COPY-2009 | SU2 has no 2D section case here. Emit the section with --backend openfoam, or the wing with --backend su2. — proposed — rl-r2, 2026-12-30 (S-03a: `cfd-run emit --backend su2 --section`; `CfdRunVerb.Su2SectionRefused`) |
| COPY-2010 | The newest written time is `<time>`, but the `<forces, residuals, y+ values, wall shear stresses or surface samples>` end at `<time>`, so the files are not one result. Run the case again. — proposed — rl-r2, 2026-12-30 (T-03c; `CFD-HARVEST-STALE-TIME`; `CfdOutputHarvester.StaleTimeFormat`) |
| COPY-2011 | The solver would go on from a write that is not whole: `<what, by its path in the case>`. Nothing was started and nothing was removed. Run the case again. — proposed — rl-r2, 2026-12-30 (F6; `CFD-RESUME-RANKS`; `CfdResumeGate.RanksFormat`) |
| COPY-2012 | The solver's output did not reach the app. Choose Retry sample. If it happens again, open Solver setup and check the solver. — proposed — rl-r2, 2026-12-30 (G-04: the advice for `CFD-OUTPUT-LOST`; `CfdRunProjection.ExplainFailure`) |
| COPY-2013 | The output of cartesianMesh was not captured, so nothing says that its mesh is whole. — proposed — rl-r2, 2026-12-30 (a mesh step with code 0 and a lost output; `LocalCfdRunSubstrate.CfMeshOutputLost`) |
| COPY-2014 | The run was not started, because its start record could not be written in the case folder (`<cause>`). Nothing was solved. Check the disk, then choose Run again. — proposed — rl-r2, 2026-12-30 (FR-197; `CFD-START-RECORD`; `CfdCasePipelineService.StartRecordFailedFormat`) |
| COPY-2015 | Kept whole because nothing says that their work is over: `<n>`. — proposed — rl-r2, 2026-12-30 (FR-197: added to the trim statement, COPY-1141; `CfdRunRetention.Statement`) |
| COPY-2016 | a foil named "`<name>`" when the run started / a foil with no name — proposed — rl-r2, 2026-12-30 (FR-197: a run's design in the lines below; `CfdRunRecovery`, as are 2017 to 2030) |
| COPY-2017 | A CFD run of `<design>`, started `<time>`, was interrupted. Its files are in `<folder>`. — proposed — rl-r2, 2026-12-30 |
| COPY-2018 | The end of a CFD run of `<design>`, started `<time>`, was not confirmed (step: `<step>`). Its files are in `<folder>`. — proposed — rl-r2, 2026-12-30 |
| COPY-2019 | A process of this run is still alive in the solver's Linux system. / Whether a process of this run is still alive could not be checked. — proposed — rl-r2, 2026-12-30 (added to 2017 and 2018) |
| COPY-2020 | The run log in `<folder>` cannot be used: `<why>`. The folder is kept. — proposed — rl-r2, 2026-12-30 |
| COPY-2021 | A CFD run of `<design>`, started `<time>`: finished, absent from this project. Its files are in `<folder>`. — proposed — rl-r2, 2026-12-30 (Ruling 414 D2) |
| COPY-2022 | No run log under this runs folder has that run or folder. / More than one folder has that name. Give the run id. — proposed — rl-r2, 2026-12-30 (2022 to 2030: why `cfd-run interrupted --close` or `--delete` did nothing) |
| COPY-2023 | The folder is in use by a run or another program. Nothing was changed. / The run is closed already. — proposed — rl-r2, 2026-12-30 |
| COPY-2024 | The run log cannot take another line, so the run cannot be closed. Try --delete. — proposed — rl-r2, 2026-12-30 |
| COPY-2025 | The solver's Linux system could not be checked for a process of this run. Nothing was changed. If that system is gone for good, remove the folder by hand. — proposed — rl-r2, 2026-12-30 |
| COPY-2026 | A process of this run is still alive in the solver's Linux system. Nothing was changed. — proposed — rl-r2, 2026-12-30 |
| COPY-2027 | A later version of the program wrote this run log. Use that version. Nothing was changed. — proposed — rl-r2, 2026-12-30 |
| COPY-2028 | The run log is damaged, so it does not say where every run of this folder was started. Nothing was changed. When you are sure that no solver runs for the folder, remove it by hand. — proposed — rl-r2, 2026-12-30 |
| COPY-2029 | The run has finished. Its folder is under the normal size rule and is not deleted here. — proposed — rl-r2, 2026-12-30 |
| COPY-2030 | Not every file could be deleted. The run log is kept until they are; try again. / The run log could not be written. Nothing was closed. — proposed — rl-r2, 2026-12-30 |
| COPY-2031 | This removes the case folder and the results in it. — proposed — rl-r2, 2026-12-30 (`cfd-run interrupted --delete`, before it acts; `CfdRunVerb.InterruptedAsync`) |
| COPY-2032 | Another CFD run goes on: `<design>`, started `<time>`, in `<folder>`. Nothing was started. Wait until it has ended, or stop it. — proposed — rl-r2, 2026-12-30 (FR-212; `CFD-SOLVE-BUSY`; `CfdStartGate`, as are 2033 to 2035) |
| COPY-2033 | The run log in `<folder>` is in use or cannot be read, so a run may go on there. Nothing was started. Close the program that uses it and start again. If it still cannot be read and you are sure that no solver runs there, remove the folder by hand. — proposed — rl-r2, 2026-12-30 |
| COPY-2034 | Nothing was started. Start again when that process has ended: each start looks for it first. On the command line, cfd-run interrupted --runs "`<runs folder>`" lists the run and can close or delete it. — proposed — rl-r2, 2026-12-30 (after COPY-2017 or 2018 with 2019: a process of an interrupted run lives) |
| COPY-2035 | Another start is being checked in this runs folder. Nothing was started. Try again in a minute. — proposed — rl-r2, 2026-12-30 |
| COPY-2036 | Stored result of the run of `<time>`: this point was solved before, so nothing was solved. — proposed — rl-r2, 2026-12-30 (FR-226; `StudioSolveConsole.Printer`) |
| COPY-2037 | Nothing was started. Open Solver setup and check the solver, then start again: each start looks for the process first. On the command line, cfd-run interrupted --runs "`<runs folder>`" lists the run and can close or delete it. If that system is gone for good, remove the folder by hand. — proposed — rl-r2, 2026-12-30 (as 2034, when the look for the process failed) |
| COPY-2038 | And `<n>` more under `<runs folder>`. — proposed — rl-r2, 2026-12-30 (FR-197: the status line at start-up and at the open of a project, after COPY-2017 to 2021; `CfdRunRecovery.Line`) |
| COPY-2039 | The run log in `<folder>` cannot be used: `<why>`. A solver may still run there, so nothing was started. When you are sure that none does, remove the folder by hand and start again. — proposed — rl-r2-fix, 2026-12-30 (FR-212; `CFD-SOLVE-BUSY`; `CfdStartGate`, a log of a later version, or a damaged one that may hide a start) |
| COPY-2040 | The solver's last written field `<time/field>` is missing or cut short, so there is no whole result. Run the case again. — proposed — rl-r2-fix, 2026-12-30 (`CFD-NO-OUTPUTS`; `CfdOutputHarvester.FinalFieldFormat`) |
| COPY-2041 | The folder `<folder>` holds the results of a run (`<name>`), and a new case beside them would take them for its own. Nothing was written. Name a new folder with --out. — proposed — rl-r2-fix, 2026-12-30 (`cfd-run emit`, `CFD-EMIT-RESULTS`; `CfdRunVerb.EmitOverResults`) |
| COPY-2042 | Another run's folder is inside this one. Nothing was changed. Delete that one first. — proposed — rl-r2-fix, 2026-12-30 (`cfd-run interrupted --delete`; `CfdRunRecovery`) |
| COPY-2043 | The solver cannot keep runs in `<folder>`: it is inside the case folder `<case>`, which holds `<cfdw-run-log.jsonl or system/controlDict>`, and when that case is trimmed the runs in it could go too. `<the way on of COPY-1309>` — proposed — rl-r2-fix, 2026-12-30 (`CFD-SETUP-RUNS-FOLDER`; `RunSetupRefusals.CheckRunsFolder`) |
| COPY-2044 | Look at that file: if no run belongs to it, move or remove it and try again. — proposed — rl-r2-fix, 2026-12-30 (inside COPY-2043, before its way on, when only a run log that cannot be read makes the folder a case; `RunSetupRefusals.StrayLog`) |
| COPY-2050 | The mesh has no quality controls: it follows the shape. Change the wing's shape, starting at the tip, then choose Run. — proposed — ms-r1, ms-r2, 2026-12-29 (FR-216: the next step after a wing's mesh is refused for its shape, shown by Explain this failure; `CfdRunProjection.MeshGateNextStep`) |
| COPY-2051 | The case folder is not the case these options describe: {file} is missing or different. Use the design, --mesher, --speed and water that the case was emitted with. If they still do not match, emit the case again and solve it. — proposed — ms-r1, 2026-12-29 (FR-231: `cfd-run harvest` refuses another case's folder, `CFD-HARVEST-CASE`; `CfdRunVerb.HarvestCaseMismatch`) |
| COPY-2052 | The case folder holds another case than these options describe. Different: {differences}. Use the design and the options that the case was emitted with, or emit the case again and solve it. — proposed — ms-r2, 2026-12-29 (FR-231: `cfd-run harvest` names what differs from the folder's own record; `CfdRunVerb.HarvestCaseDiffers`) |
| COPY-2053 | The case folder does not exist. Check the --case path, or emit the case first. — proposed — ms-r2, 2026-12-29 (FR-231: `cfd-run harvest`, `CFD-HARVEST-CASE`; `CfdRunVerb.HarvestCaseFolderMissing`) |
| COPY-2054 | The mesh check gave no result, so nothing is known about the mesh. Open Solver setup and check the solver, then choose Run again. — proposed — ms-r2, 2026-12-29 (FR-216: the mesh metrics, or only y+, were not observed; `CfdRunProjection.MeshGateNextStep`) |
| COPY-2055 | The mesh has no quality controls: it follows the section. Change the section's profile or chord, then choose Run. — proposed — ms-r2, 2026-12-29 (FR-216: a 2D section's mesh is refused; `CfdRunProjection.MeshGateNextStep`) |
| COPY-2056 | The first cell on the wall is too tall for this speed. Lower the speed, then choose Run. — proposed — ms-r2, 2026-12-29 (FR-216: only the y+ rows failed, and y+ was measured; `CfdRunProjection.MeshGateNextStep`) |
| COPY-2057 | To check one section instead, choose 2D section (root station). — proposed — ms-r2, 2026-12-29 (FR-216: follows COPY-2050, COPY-2054 and COPY-2056 on a 3D wing; `CfdRunProjection.MeshGateNextStep`) |
| COPY-2058 | Solved on a squared tip, {0} mm from the design. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: a run whose meshed tip is more than 0.3 mm from the drawing) |
| COPY-2059 | (computed after the run) — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: added inside COPY-2058, 2064 and 2067 when an old run's deviation is computed on reading) |
| COPY-2060 | Deviation from the design not recorded. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: a 3D run whose deviation is neither recorded nor computable) |
| COPY-2061 | Not compared: {0} was solved on a squared tip, {1} mm from the design. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: in place of a comparison of two wings, over 1 mm; the words after was are those of COPY-2058, 2064 or 2067) |
| COPY-2062 | Not solved: the mesh would square off this tip, {0} mm from the design. The result would be for another shape. Choose a wider tip, or choose Solve with a squared tip. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: over 3 mm no solve starts unless a person asks) |
| COPY-2063 | Converged on the meshed shape, not the design: {0} — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: in place of Converged: for a run over 0.3 mm; the rest is today's label) |
| COPY-2064 | Solved on a shape {0} mm from the design. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: the largest distance is not at the tip) |
| COPY-2065 | Not compared: deviation from the design not recorded. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: a comparison with a run of COPY-2060) |
| COPY-2066 | Not compared: the two runs were meshed by different meshers. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: until one control wing is solved by both) |
| COPY-2067 | Solved with an open tip, {0} mm from the design. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: the largest distance is the rounded cap, which the mesh leaves out) |
| COPY-2069 | Solve with a squared tip, {0} mm from your design — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: the name of the Run button and of the Studio's confirm while the open wing's tip is squared off by over 3 mm; the plain start is not offered beside it) |
| COPY-2070 | Simulation setup is complete. The mesh would square off this tip, {0} mm from your design, so the result is for another shape. Click the button below to solve it, or click any slot chip to adjust. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: the Studio's setup card with COPY-2069) |
| COPY-2071 | Not solved: you agreed to a squared tip {0} mm from your design, and {1} Look at the wing again before you start. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: {1} is: the wing has changed since. Or: this mesh is {2} mm from it. Or: no squared tip was found on it) |
| COPY-2072 | Converged; the tip was not compared with the design: {0} — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: in place of Converged: for a wing's run whose deviation is not recorded and cannot be worked out) |
| COPY-2073 | --squared-tip takes the distance that the refusal named, for example 4.6mm. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: `/solve confirm` and `/solve sweep`) |
| COPY-2074 | Every point converged on the meshed shape, not the design. The mesh passed its checks. — proposed — ms-r3, 2026-12-31 (FR-200, Ruling 436: the Studio's solve gate over 0.3 mm) |
| COPY-2075 | Comparing the meshed tip with your design… — proposed — ms-r3, 2026-12-31 (FR-200: the Run area's progress line and the Studio's setup card for the few seconds of the measure) |
| COPY-2076 | The project no longer holds the wing this case was made for, so it was not solved. Choose Run again. — proposed — ms-r3, 2026-12-31 (FR-200: a run solves the revision its case was made of, and that revision is gone) |
| COPY-2080 | convergence not judged · forces compared with nothing · mesh not proven — proposed — m3-slice3, 2027-01-01 (SU2 harvest, Run and Results) |
| COPY-2081 | SU2 has no 2D section case here. Use OpenFOAM for a section. — proposed — m3-slice3, 2027-01-01 (SU2 emit and harvest) |
| COPY-2082 | SU2 history.csv exceeds 16 MiB. — proposed — m3-slice3, 2027-01-01 (history size) |
| COPY-2083 | SU2 history.csv repeats a column. — proposed — m3-slice3, 2027-01-01 (ambiguous history) |
| COPY-2084 | Force statistics are not finite. — proposed — m3-slice3, 2027-01-01 (force window overflow) |
| COPY-2085 | The change in residuals is not finite. — proposed — m3-slice3, 2027-01-01 (residual overflow) |
| COPY-2086 | SST has not been tested here with SU2. Use Spalart-Allmaras. — proposed — m3-slice3, 2027-01-01 (SU2 emit and harvest) |
| COPY-2087 | Convergence not judged — proposed — m3-slice3, 2027-01-01 (Run badge) |
| COPY-2088 | Mesh not proven — proposed — m3-slice3, 2027-01-01 (Run and guided check) |
| COPY-2089 | SU2 excluded — proposed — m3-slice3, 2027-01-01 (OpenFOAM chart badge) |
| COPY-2090 | SU2 excluded from the OpenFOAM curve. — proposed — m3-slice3, 2027-01-01 (empty chart, with COPY-2080) |
| COPY-2077 | {0} is not the mesh route for a 3D wing; the wing uses the structured mesh. Nothing was written. Remove --mesher to use the structured mesh, or add --experiment to try {0} as an experiment. — proposed — w9-m3-slice1, 2027-01-01 (FR-246, FR-377: `cfd-run emit` and `cfd-run run` refuse Gmsh, cfMesh and snappyHexMesh on a 3D wing without `--experiment`, `CFD-MESHER-EXPERIMENT`; `CfdRunVerb.WingMesherRequiresExperiment`) |
| COPY-2078 | Experiment: {0} is not the route for a 3D wing. This mesher has not passed the mesh checks on a wing; the wing route is the structured mesh. — proposed — w9-m3-slice1, 2027-01-01 (FR-246, FR-377: warning emitted when a 3D wing uses Gmsh, cfMesh or snappyHexMesh under `--experiment` on the command line; `CfdCaseModels.WingMesherExperimentWarning`) |
| COPY-2079 | Studio and sweeps solve a 3D wing on the structured mesh only, so {0} is not run here. Nothing was written. Use cfd-run run --experiment --mesher {1} on the command line, or /solve for the structured mesh. — proposed — w9-m3-slice1, 2027-01-01 (FR-246, FR-377: Studio, `studio compile-simreq`, and sweeps refuse non-structured wing meshers before any write, `STU-SOLVE-SETTING`; `StudioSolvePlan.From`, `StudioSlashCommandParser.ParseSolve`) |
| COPY-2091 | SU2 does not support --mesher {0}; an SU2 wing uses the structured mesh only. Nothing was written. Omit --mesher or use --mesher structured. — proposed — w9-m3-slice1, 2027-01-01 (FR-290, FR-377: `cfd-run emit` and `cfd-run run` refuse unsupported meshers with `--backend su2` before any write, `CFD-MESHER-UNSUPPORTED`; `CfdRunVerb.Su2MesherRefused`) |
| COPY-2092 | --mesher {0} is not a known mesher; the meshers are structured, gmsh, cfmesh, snappy. — proposed — w9-m3-slice1, 2027-01-01 (FR-246: unknown `--mesher` option names the valid meshers, `CFD-MESHER-UNKNOWN`; `CfdRunVerb.UnknownMesherRefused`, `StudioSlashCommandParser.ParseSolve`) |
| COPY-2093 | This run was meshed with {0}, and the Run area solves a 3D wing on the structured mesh only. Press Run to solve on the structured mesh, or run cfd-run run --experiment --mesher {1} on the command line. — proposed — w9-m3-slice1, 2027-01-01 (FR-246: Retry of an old unstructured wing run in the Run area explains why and what to do, `CFD-RETRY-CHANGED`; `CfdCaseRun.Model`) |
| COPY-2094 | This run does not record which mesher it used, so its mesher is not known and it cannot be retried as it was. Press Run to solve on the structured mesh, or run cfd-run run --experiment --mesher gmsh (or cfmesh or snappy) on the command line. — proposed — w9-m3-slice1, 2027-01-01 (FR-246: Retry of an old 3D wing run whose record predates `CfdRunRecord.Mesher` states that the mesher is not known and what to do, `CFD-RETRY-CHANGED`; `CfdCaseRun.Model`) |
| COPY-1980 | Thickness at `<station>` — proposed — st-r2b, 2026-12-30 (Ruling 390: the edited station's thickness field; `SectionThickness.Label`) |
| COPY-1981 | % chord · mm; All stations · This station (All stations at the start) — proposed — st-r2b, 2026-12-30 (the field's unit switch, and the choice of Ruling 420; `SectionThickness.Unit`, `SectionThickness.Scope`) |
| COPY-1982 | Thicken 0.5 (button) · Thicken by 0.5 % chord · Thicken by 0.5 mm · Thicken all stations by 0.5 % chord · Thicken all stations by 0.5 mm at `<station>` (its tooltip, Section ▾, the Section menu, the palette) — proposed — st-r2b, 2026-12-30 (`SectionThickness.StepTitle`) |
| COPY-1983 | Thin 0.5 (button) · Thin by 0.5 % chord · Thin by 0.5 mm · Thin all stations by 0.5 % chord · Thin all stations by 0.5 mm at `<station>` (its tooltip, Section ▾, the Section menu, the palette) — proposed — st-r2b, 2026-12-30 (`SectionThickness.StepTitle`) |
| COPY-1984 | Thickness at `<station>`: `<a>` % → `<b>` % of chord (`<m0>` → `<m1>` mm). Max t/c `<m>` %. Between stations the thickness changed by `<low>` to `<high>` %. The Thickness curve changed between `<s0>` and `<s1>` mm from the root; the other stations keep their t/c. — with All stations, after Max t/c: The t/c of all `<n>` stations changed by `<change>` % of chord. — proposed — st-r2b, 2026-12-30 (strip; for one station the sentence after Max t/c also stands under the field; `SectionThickness.Receipt`) |
| COPY-1985 | COPY-1984, then: Station t/c now comes from the Thickness curve, no longer from this section. Moving this section's points no longer changes it. — proposed — st-r2b, 2026-12-30 (strip; `SectionThickness.Receipt`) |
| COPY-1986 | Station t/c now comes from the Thickness curve. The curve is as it was when this edit began, so the `<t>` % set at `<station>` is dropped. Undo steps back to it. — with nothing dropped it ends at "began." — proposed — st-r2b, 2026-12-30 (Ruling 394 D2 item 5; strip; `SectionThickness.BackToCurve`) |
| COPY-1987 | `<station>` can't be set to `<value>`: `<stations>` could not keep their (one station: its) t/c. Nothing changed. Choose All stations in Properties to change every station by the same amount. — proposed — st-r2b, 2026-12-30 (field, strip; Core's `StationThickness.Refusal`) |
| COPY-1988 | `<station>` can't be set to `<value>`: a lock or a limit on the Thickness curve holds it. Nothing changed. It is written in the .foil file, and this app can't change it. — proposed — st-r2b, 2026-12-30 (Core's `StationThickness.Refusal`; no foil with such a lock opens Section mode today) |
| COPY-1989 | Sets the Thickness curve at `<station>`; "+0.3" changes it by that amount. It is not a lock: a later edit of the Thickness curve can change it. — proposed — st-r2b, 2026-12-30 (the field's help; `SectionThickness.Help`) |
| COPY-1990 | `<station>` can't be set to `<value>`: between the stations the wing's t/c would go below 0 % or above 100 %. Nothing changed. Try a smaller change. — or: `<station>` can't be set to `<value>` alone: with the other stations held, the thickness between the stations would swing by `<low>` to `<high>` % of chord, too far from the change you asked for. Nothing changed. Choose All stations in Properties to change every station by the same amount. — or: `<station>` can't be set to `<value>` with all stations: `<stations>` would go below 0 % or above 100 %. Nothing changed. Choose This station to change `<station>` alone. — proposed — st-r2b, 2026-12-30 (field, strip; Core's `StationThickness.Refusal`) |
| COPY-1991 | At `<station>`: `<t>` % t/c — proposed — st-r2b, 2026-12-30 (Ruling 394 D2 item 2: the label of the station outline in the section view) |
| COPY-1992 | Max camber · `<±c>` % at `<x>` % c — 0.00 % with no sign and no place when it rounds to zero; Unavailable when Core refuses the section; on hover: Measured on the curve this app holds, halfway between the surfaces. An imported section is a fit, so the place can differ from its nominal value. — proposed — st-r2b, 2026-12-30 (Ruling 391: Section group; `PropertiesView.CamberRow`) |
| COPY-1993 | Camber line (mode bar) · Camber line in the section view (View menu, palette) — proposed — st-r2b, 2026-12-30 (Ruling 391) |
| COPY-1994 | Camber line in the side view — proposed — st-r2b, 2026-12-30 (Ruling 395 D2: the selected station; View menu, palette) |
| COPY-1995 | Camber lines of all stations — proposed — st-r2b, 2026-12-30 (Ruling 395 D3: a body plan; the palette also finds it by lines view, ship lines and body plan) |
| COPY-1996 | Select a station to see its camber line. — proposed — st-r2b, 2026-12-30 (side view, with COPY-1994 on and no station selected; `ElevationView.CamberNote`) |
| COPY-1997 | Show the side view first. — proposed — st-r2b, 2026-12-30 (why COPY-1994 and COPY-1995 cannot run) |
| COPY-1998 | Finish or cancel the section first. These lines are in the side view. — proposed — st-r2b, 2026-12-30 (why COPY-1994 and COPY-1995 cannot run in Section mode) |
| COPY-1999 | = `<m>` mm at `<chord>` mm chord — or, at mm: = `<t>` % of `<station>`'s chord (`<chord>` mm) — with All stations each ends: · every station's t/c changes by the same amount — proposed — st-r2b, 2026-12-30 (the fact line of the thickness field; `SectionThickness.Fact`) |

<!-- COPY-440 to COPY-457 are the ids Ruling 160 reserved for the Windows save-picker dialogs (`docs/mockups/w2-save-picker.md`). W-2 B2 built S2 (440, 442, 445), S3 (441, 443, 445; Ruling 253), the fail-closed dialog (454, 457) and the silent default folder `%USERPROFILE%\CFD Workbench`; 444, 446 to 449 and 455 stay reserved for the Clear unfinished save flow (Ruling 253); 450 to 453 and 456 are the picker-status lines, which are not built. Ruling 253 W2-Q2 adds a Windows save-refusal sentence later, on the next free id after the A3 build; COPY-31W is known to be false on Windows until then. -->

<!-- COPY-479 to COPY-519 are Ruling 196's COPY-EX ids; no Export id is reserved any more (COPY-480 EX07, the 3MF format row, landed with the 3MF slice). An id with a suffix (EX10a, EX13a, EX14a, EX23a, EX25a, EX45a) shares its numeric id's row. -->

COPY-172 to COPY-184 are quoted from `docs/design/m12c-section-editor.md` §11.4 and COPY-185 to COPY-189 from
`docs/reviews/ui-m12c-paired.md` (paired point types, Ruling 60), recorded by track UXR (2026-10-04). COPY-187's
precision rule is UXR's: the measured move is printed to 0.0001 mm.

COPY-125 to COPY-139 are quoted verbatim from `docs/design/app-shell.md` §11 (track U1a, 2026-09-30).
COPY-125 to COPY-131 are the open failures other than COPY-103; the built start card renders the
sentence after “<file>” didn't open. as a second text line. COPY-131 has no instance in M1.
COPY-132 to COPY-135 belong to the catalog dialog (M1.2d; COPY-134 and COPY-135 are the two
`<cause>` values of COPY-133) and are not in the M1.2a build. Where the M1.2a build differs from a
row, the difference is a finding in `docs/reviews/app-shell-native.md`, not a second record.
COPY-140 to COPY-148 were added by track COPYFIX (2026-09-30). COPY-145 and COPY-146 quote §11 verbatim;
COPY-147 and COPY-148 are the two `<reason>` values of COPY-146. COPY-140 (ID candidate) and COPY-141 (refused)
are the alert-band strings for states §11 names without a string; COPY-142 is the failed Accept candidate IDs.
COPY-143 is the M1 start-card rendering of COPY-29's state (DOC-01: the fixture is named, nothing is
overwritten, New foil stays available); the spec's COPY-29 row still needs its 1.6 supersession mark.
COPY-144 is the Dismiss button on the start-card alert and the model-area alert band.

COPY-28 to COPY-97 are quoted verbatim from specification v1.1's C2 state table, its
fixed strings (A5.1, A5.3, A5.4, A5.6, A5.9, A7) and the A5.12 entry-point names; the spec is their authority and this
table is the copy record reviews cite. Angle-bracket fields are substituted at render
time and never rendered literally. Errors state the failing condition, retained state,
and recovery. Scientific states never use “validated,” “safe,” or “optimized”
without evidence. UI fixture values are
illustrative and cannot support a design decision.

## 8. Performance budget and evidence limit

Target for the self-contained artifact: under 250 KB uncompressed, zero external
requests, no build step, main view rendered on file open, local edits respond in
under 100 ms on the review machine. These are review targets; per-edit latency has
not been measured. The browser report measures state rendering, errors, external
requests, contrast and target sizes. These observations are not proof
of a geometry kernel, native app, solver, or million-cell renderer. Production target:
input acknowledgment ≤100 ms, cancellable expensive work, preview progress after
250 ms, and 30 fps camera interaction on the reference workload to be selected in
architecture. The spec defines scale and required benchmark environment.

## 9. AI and technical honesty

An optional BYOK assistant proposes starting parameters and answers grounded result
questions. HAX G1/G2 declares capabilities and limitations; G7/G8 offers explicit
invocation and dismissal; G9 supports correcting the request; G10 scopes unsupported
questions; G11 supplies provenance; G16 previews consequences; G17 provides an off
switch. Shape-of-AI: Wayfinders (starter prompts), Tuners (request text), Governors
(review fields before Apply), Trust builders (source-linked answers), Identifiers
(explicit AI label). No key means disabled invocation with a Configure key action.
Unsupported questions show no fabricated conclusion and link available evidence.
All prototype responses are deterministic fixtures, with no key entry or network call.

CFD is numerical modeling; uncertainty, model
assumptions, revision, method, convergence, and unavailable evidence are first-class
technical states. Prototype results are all fixtures. The plot must say
COPY-03 and COPY-17; no confidence interval is fabricated. Pressure and performance
do not become trustworthy because the fixture looks plausible.

## 10. Guardrails and iteration

Use the same selection in tree, plot, canvas, and inspector. Editing a scalar at a
station updates the owning distribution. Explicit stations, handles, and interpolation
rules remain the parametric definition after a starter recipe is detached. A station
profile is section identity in a fixed span-normal plane. Leading and trailing rails are
independently authored absolute aft positions. Chord is derived as TE minus LE; thickness
has one authority. Moving either planform rail leaves the other unchanged, including its
control abscissae. Properties labels the rail coordinate **aft position** and exposes
**Chord (TE − LE)** as a readout. The top-view transform stays fixed during a rail edit.

Keep units and validity beside the number. Keep supporting explanation accessible
through named help, not an always-open second inspector. Iterate the curve–station
handoff first. Add no tool until its task, authority, hard states, and keyboard path
are defined. Run the design token linter and deterministic craft detector after edits.

## 11. Provenance and residual risk

Format follows the pack's extended DESIGN.md template. Direction references and
license posture are in [workbench-direction.md](docs/design/workbench-direction.md).
No generated or copied assets. Native platform proof, real geometry continuity,
solver validity, performance at project scale, and assistive technology testing on
Windows/macOS are **Flagged** future implementation obligations.

### Input: wheel, two-finger scroll and pinch in the 2D views (FR-019, Ruling 312, provisional)

In the plan, elevation and section views a Windows precision touchpad and a mouse both arrive as wheel events, so one rule
(`WheelIntent.IsPan`) reads the event. Ctrl held (a touchpad pinch, or Ctrl + wheel) zooms. A horizontal delta pans. A whole
vertical delta (a wheel notch) zooms. A fractional vertical delta (a two-finger scroll) pans, 20 px per unit of delta.
**Residual risk:** a free-spinning high-resolution mouse wheel also reports fractional steps, so on it a plain vertical scroll
pans and Ctrl + wheel zooms. The 3D view keeps its own rule (only a horizontal delta pans). No manual record on a precision
touchpad exists yet; the three Desktop checks (`Trackpad_*`) raise synthetic events.

## 12. Prototype interaction boundary and verification

### 12.0f Property grid (2026-10-01; repair cycle 1) — `docs/mockups/property-grid.html`

The Properties pane becomes a **property grid** (F-1 of the M1.2b native review). It is one reusable component —
selection identity, property groups, property rows — built by a dedicated track after the M1.2b fix track and before
M1.2b2's PNL track (ruling DR-UID-4, `docs/notes/property-grid-rulings.md`). **Its structure is B, Premiere Pro Effect
Controls (DR-CELL-1); the look is fixed by the operator** (`docs/mockups/property-grid-cells.html` is the record of the
pick). Tokens: {spacing.prop-head}, {spacing.prop-row-ro}, {spacing.prop-row-input}, {spacing.prop-edit-box},
{spacing.prop-value}, {spacing.prop-unit}, {spacing.prop-indent}, {spacing.prop-indent-sub}, {spacing.prop-inset},
{typography.prop}, {typography.prop-title}, {typography.prop-note}. No new colour. Rules added to the language
(where a rule below speaks of a grid column or a boxed field, structure B supersedes it — see "Structure B"):

- **A grid, not a column of text.** Every row in a pane shares one label column and one right value edge; units have
  their own column. The browser check asserts one label x and one value edge per state.
- **Labels wrap, never truncate.** A label or a Kind option is never ellipsized; at the narrow dock a label wraps
  (PG-02, PG-03).
- **Editable looks editable; a fact looks like a fact.** Inputs carry a border. Read-only values are plain text (a lock
  glyph and the reason when locked), never a disabled input. Estimates are plain text with "≈ ".
- **Units everywhere, one spelling, spoken too.** Lengths "mm", angles "°" (never "deg"), t/c "%", area "cm²". AR
  carries its convention "b²/S" in the unit column; η is dimensionless. An input's name carries the unit. A fact or
  estimate row speaks one line, "<label>, <value> <unit>[, locked]" (PG-01).
- **Entry by unit family.** Lengths accept mm · cm · m and `#span`, `#root_chord`, `#tip_chord`. Angles accept ° · deg ·
  rad. t/c accepts %. The echo is in the field's unit (COPY-157). An expression with a reference is set once and says
  so (COPY-161).
- **Precision follows the quantity, not the row (DR-UID-1).**
  - Typed or placed lengths: 0.01 mm. This includes Span ("1000.00") and a station chord at the root or tip, which is
    the typed dimension.
  - Derived lengths: 0.1 mm with "≈" (Mean chord, MAC).
  - Angles: placed or typed 0.01°, derived 0.1°.
  - t/c: placed 0.01 %; Max t/c 0.1 % ("12.0 %", not "0.12").
  - AR: two decimals. Area: 1 cm². Δ and "largest change": 0.01 mm.
  - The status line reads "MAC 101.3 mm".
- **"From root", not "Span", for a point (MC-6).** A point's spanwise coordinate is "From root", with η as a read-only
  fact. "Span" means only the wing span b. The rename is cross-surface (brief §10.9).
- **An estimate is never blank, and availability is per quantity.** An estimate that cannot be computed reads
  "Unavailable", and the group states which one and why (COPY-155). When all of them fail, the Wing header chip says
  "Unavailable". The status line announces the change (COPY-160). "≈ —" is retired; it was defect D-4's only visible
  symptom.
- **One identity per selection.** A handle is named as a handle, with its parent anchor or end as a link. The Type value
  is not repeated in the identity. Helper text lives under the row it explains (COPY-117 and COPY-149 under Type;
  COPY-150 to COPY-152 under Kind).
- **Tangent is a labelled group with a vertical Kind list.**
  - It appears on an anchor and on a handle; on a handle it is the parent anchor's kind, editable, with COPY-162.
  - Arrow keys move the check only and do not wrap. Return or Space, or leaving the group, commits one undo row. This
    is a recorded APG deviation (PG-06 = MC-1).
  - The Type option for an anchor names its consequence (COPY-153), and its report counts the rail from the result
    (COPY-154, COPY-165).
  - Arrows on the closed Type box are pending (COPY-166); Return commits.
- **Field nudge (DR-UID-2).** Point and handle fields only. The field run is the canvas Nudging gesture: the ≈ preview
  chip during the run, one undo row on release, Esc cancels, ignored while the text is dirty, ⌘ on macOS and Ctrl on
  Windows. COPY-163 is its help text.
- **Root-chord authority (MC-2).** The TE root end's Aft and the Wing's Root chord are both editable. COPY-159 under
  Aft says which operation each one is.
- **Wing always visible (DR-UID-5, ruled; amends UI-36).** The Wing block is pinned below the selection and takes at
  most 55 % of the pane.
  - It is fully visible in every state at 1280 × 800 on the 260 and 300 px docks (gated).
  - The selection section may scroll; groups stay collapsible and remember their state.
  - At the 200 px dock the Wing stays pinned but is not fully visible in four recorded states: chord warning,
    unavailable, MAC unavailable, section editor. Its own note lines scroll inside it.
- **Typed values past the certificate domain are clamped, not refused (MC-19).** Twist and t/c go to Core. The field
  shows Core's clamped value on a warning rail with COPY-168. A typed t/c under 1 % commits with COPY-169. A field run
  stops at a bound (COPY-170) and makes no undo row when nothing changed (MC-23).
- **Facts are not Tab stops (D2).** A fact or estimate row is announced through its named container; copying a value
  is a Copy command. Leaving the Type box drops a pending type (D1). An error is announced once per failed commit
  (PG-22). Abbreviations are spoken in full: "aspect ratio", "t over c" (PG-24).
- **Structure B (DR-CELL-1, 2026-10-01; supersedes the density pass's grid columns and drawn field box).** The
  operator saw three cell layouts and chose B, Premiere Pro Effect Controls, "as is". Its look is fixed. Numbers are in
  `docs/reviews/ui-property-grid-cells.md` and pinned by the browser check.
  - **Groups.** One twirl group per object; for a point, position and tangent share the "Point" group. Handle rows sit
    under a muted semibold subhead, indented one more step.
  - **Rows.** Label left in muted ink. Value right-aligned:
    - editable values: {colors.primary} text with a dotted underline;
    - enums: {colors.primary} text + ▾;
    - read-only values: {colors.ink}, with no cue.
    The unit follows in muted ink. A half-strength rule sits between rows. There is no box until a value has focus;
    then a 20 px box appears inside the 24 px row band.
  - **11 px, nothing below 11 (DR-DEN-3).** Every grid text, including messages, notes and the crumb, is
    {typography.prop}. Only the identity title is larger.
  - **Targets (DR-DEN-1).** Editable rows are 24 px, and the whole row is the target (clicking the label focuses the
    value). Read-only rows are 20 px and are not targets; copying uses the group header menu and the keyboard (DN-3,
    PG-25).
  - **Help.** Descriptions and the angle reference show under a row while it has focus, and are always the field's
    accessible description. The TE root's root-chord authority line (COPY-159) always shows.
  - **Links** ("Estimates · definitions", the crumb) take a **solid** underline; the dotted underline is reserved for
    editable values (DR-CELL-5). The angle reference stays focus-only (DR-CELL-4).
  - **Focused value in error** (DR-CELL-3): the accent focus box with the danger box 1 px outside it; unfocused, the
    danger box only.
  - **Editing.** Kind and Type are enums with one commit rule (DR-CELL-2, amending PG-06): arrows on the closed box are pending, Return or a
    pointer pick commits, Esc keeps, leaving drops. The field widens across the row once its text differs, so an
    expression shows whole (DC-1).
- **Text size (DN-5).** The app's setting: View ▸ Text size 100 / 125 / 150 / 200 %, ⌘+ / ⌘− (Ctrl on Windows),
  persisted per user. One multiplier ({typography.prop-text-scale}) scales every Prop type and row token. At ≥ 150 % the
  value drops under its label. ⌘= / ⌘− zoom a focused model view and step the Text size anywhere else (DR-DEN-4, ruled).
- **B never trades a floor.**
  - The underline is the non-colour cue for editability (SC 1.4.1). It is {colors.primary} at ≥ 3:1 in every theme,
    and yellow in high contrast.
  - A focused value always shows its box (SC 2.4.7), and every editable value is a Tab stop.
  - At 200 % text the Wing stays pinned and scrolls inside itself; a focused field is brought into view (DR-DEN-2).
  - Contrast tokens are unchanged.
- **Motion.** One moment: the chevron turns in {motion.fast} with {motion.easing}; under reduced motion it is instant.
  Natively there is no chevron or Expander transition (PG-16).

Copy: COPY-149 to COPY-171, proposed for the spec owner (COPY-168 to COPY-171 added in cycle 2). COPY-149 quotes `PropertiesPane.axaml.cs` and
`docs/design/m12b-points.md` §11.4. Cycle 1 supersedes the cycle-0 text of COPY-152, 153, 154 and 157. Evidence:
`docs/reviews/ui-property-grid.md` and `docs/proof/property-grid-browser-check.json`.

### 12.0e Mockup v10 (2026-09-26) — `docs/mockups/workbench-v10.html`

No token changes: every colour, size and radius in v10 is an existing token (the craft gate reports no findings, and
an injected off-token colour is caught, so the run scanned a live corpus). v10 adds these rules to the language:

- **One precision per quantity.** A length you type or place shows 0.01 mm (the finest nudge); a derived length
  (chord, span estimate, MAC, LE radius) shows 0.1 mm; angles 0.1°; ratios 0.1 %. A value appears at the same
  precision in Properties, the Points grid and the canvas label.
- **Properties at 200 px.** Field labels take 56 px (72 px for the Wing dimensions) so a value such as −175.60 is
  never clipped. Smooth and symmetric anchors show one Angle and two lengths.
- **Wing block.** Properties always ends with the Wing block while a foil is open: typed driving dimensions (Span,
  Root chord, Tip chord) above read-only estimates prefixed "≈", separated by a rule, with an "Estimates ·
  definitions" disclosure. MAC is (2/S)∫₀^{b/2} c(y)² dy and is never labelled as S/b.
- **Point glyphs.** Anchor: square; end point: diamond (dashed when locked); control point: circle joined to its
  neighbours by a dashed control polygon in `model-dim`. The selected point paints over a coincident neighbour.
- **Floats and focus.** A control in the model area that takes focus is never under a float: the float moves to the
  nearest clear corner of the model area and says so (COPY-116); when no corner clears it, the pane docks back (COPY-120). Decorative drawing never takes the pointer.
- **Typed numbers.** Every typed number is checked the same way: a non-number, or a length ≤ 0, is refused with
  COPY-118 or COPY-106, `aria-invalid` and an alert tied by `aria-describedby`; the geometry is unchanged; Escape restores.
- **Escape never discards work.** In the section editor Escape steps back (drag → handle → point → selection); with
  unsaved edits it moves focus to Cancel and says COPY-119. Only Cancel discards.
- **Motion.** None. v10 has no animation; the opening state is a static skeleton, so the reduced-motion path is
  identical by construction.

Copy added: COPY-103 to COPY-124 (§7); COPY-08 is reused on the first-run card. Oracle:
`tools/check-mockup-v10.mjs` (evidence `docs/proof/workbench-v10-browser-check.json`, craft findings
`docs/proof/ui-craft-findings-v10.json`).

### 12.0d Mockup v5 (2026-09-21) — `docs/mockups/workbench-v5.html`

The v4 shell and camera with the CAD experience rebuilt around the **control-vertex record** of specification
1.3: every master curve is a degree-3 clamped B-spline with seven vertices (sections degree 5, the count chosen
by the conversion to meet its 10 µm acceptance) drawn as a **control frame** — dashed polygon, square vertices,
circle **levers**, diamond ends — in the elevation that shapes it, one frame at a time, the other curves pickable
ghosts; a vertex pulls the curve and never lies on it (the oracle measures the gap and the local support). The
workspace is **four viewports** (Top · Perspective / Front · Starboard) with title menus (any view including the
η-plot; Frame · Comb · Ghost; Body Smooth · Box · Cage over smooth) and double-click/Return maximise; a **tool
palette** (Select · Insert CV · Add station · Measure · Fair · Rebuild · Fit points · Edit section · Ghost, icons
with names, single keys on the focused workspace) replaces the toolbar verbs and the curve pane; an **options
strip** replaces the parameter row; the nudge step, locks and station removal moved to Properties; the bottom
panel is the Checks drawer; the 3D body shows the loft or its **display cage** (never a T-spline). Visible chrome
in CAD at 1280 × 800 on entry: **45** (v4: 71). The section document edits section vertices with the residual
**measured** and shown identically in the HUD, strip and Properties. The executable control is
`tools/check-mockup-v5.mjs` (15 groups; group 6 the record — influenced-not-through gap, local support, levers,
locks, Insert/Delete/Fair/Rebuild, palette keys, one draft; group 13 the workspace — maximise, title menus, cage,
camera, chrome count); evidence in `docs/proof/workbench-v5-browser-check.json` and
`docs/proof/ui-craft-findings-v5.json`. Illustrative throughout; the kernel of A4.12 is a dependency, not a
mockup claim.

### 12.0c Mockup v4 (2026-09-21) — `docs/mockups/workbench-v4.html` (superseded as review artifact by v5)

The v3 shell plus the CAD editing views of specification 1.2: an **icon rail** (inline glyphs, names beneath,
readiness in the accessible name); **splines** everywhere (Catmull–Rom through the evaluated samples; the control
polygon on demand); **one camera** over one model — Top · Front · Side · Iso (+ Bottom · Back · Port) as presets in
the document-tab row and on a depth-sorted **view cube**, free orbit/pan/zoom by pointer per navigation preset
(Workbench: Alt+drag · Shift+drag · wheel; Rhino: RMB · MMB · wheel) and by keyboard, sections selectable in 3D,
the analysis layers projected into any camera (the free-surface plane drawn clipped with its true h_ref in the
label); the **lines-plan as editing elevations** — Top over Front sharing the span axis, Side beside — where the
Outline's LE/TE rails (Top), the Dihedral/Anhedral and Thickness curves (Front) and the Twist handles (Starboard,
a body plan with one row per station) are explicit control curves with `role=slider` anchors (drag, arrows, Return, Escape) opening the same draft as the curve pane; and the
**Station document** — Edit section opens a tab in the editor group with a full 2D section editor (grid, chord
dimension, control points, catalog ghost, comb), the section palette on the toolbar and the section's Properties;
Return applies, Escape closes. Direct 3D handle dragging is deferred (no unambiguous drag plane without a gizmo).
The executable control is `tools/check-mockup-v4.mjs` (16 groups; group 13 is the CAD views: icons without
numerals, no polylines, elevation handles for all five channels with keyboard and pointer edits applied as
revisions, keyboard and pointer orbit in both presets, wheel zoom, view-cube and tab views, 3D selection, the
station document's open/apply/escape/focus contract); evidence in `docs/proof/workbench-v4-browser-check.json`
and `docs/proof/ui-craft-findings-v4.json`. Illustrative throughout.

### 12.0b Mockup v3 (2026-09-21) — `docs/mockups/workbench-v3.html` (superseded as review artifact by v4)

The thick-client shell over the v2 content: the same fixtures, evaluator, harness and the seven areas'
strings, re-homed into a fixed window (menu bar · one-row toolbar · parameter row · activity rail · left
dock · editor with document tabs and a tabbed bottom panel · right dock · status bar). Per area: Setup is a
document (language + parameters) with Feasibility and Operating points tabs; CAD is the viewport with the
Curve editor, Catalog and Checks tabs, stations and catalog on the toolbar, the derived strip in the
parameter row; Analysis is the same viewport with the operating point in the parameter row, derived
conditions in Properties, Layers in the left dock and Results/Charts tabs; Experiment is a document with
the Cases tab; Run is the console with the queue in the Navigator and Queue tab, the log in its tab and
the backend environment in Properties; Results is the slice viewport with Timeline, Sweep and Candidates
tabs and Layers in the dock; Export is a dialog from the rail. Window presets: 1024 × 700 · 1280 × 800 ·
1440 × 900 · 1600 × 1000 · 640 × 400 (drawers). The executable control is `tools/check-mockup-v3.mjs`
(14 groups; 30 shell cells: no window scroll, toolbar one row and never overflowing, parameter row one
row, `More ▾` only when a group is hidden and never at ≥ 1,280 px, docks internal); evidence in
`docs/proof/workbench-v3-browser-check.json`, craft gate in `docs/proof/ui-craft-findings-v3.json`.
Every number is Illustrative; no solver, file I/O or model call exists in the artifact.

### 12.0a Mockup v2 (2026-09-21) — `docs/mockups/workbench-v2.html` (superseded as review artifact by v3)

Built against specification v1.1: an area strip in flow order — Setup · CAD · Analysis · Experiment · Run ·
Results · Export — with readiness chips; a prompt entry in every area with the fixed entry name and the proposal
preview; Setup from language (fixture proposal) or parameters with soft targets, weights and deviations; CAD with
Outline · Twist · Dihedral · Thickness curves, add/remove station and the section editor as a panel; Analysis as a
layer set over the same canvas (force vectors, loading strips, Cp on the section, depth and ventilation bands)
with the CAD ↔ Analysis toggle preserving selection and camera; Experiment with sweep preview and the optimize
definition including the single-point refusal; Run as a process console over a deterministic run fixture stepped
explicitly (state machine, residual and force histories, mesh-gate bars, resource meters, Cancel, Retry,
environment steps with consent); Results with layers from a fixture manifest (flood, isolines, probe, streamlines
with the labelled dash affordance, separation only with τ_w, force vectors), replay over admitted samples, small
multiples, metric-vs-α with gaps, difference flood and a candidate card; Export with 3DM and Fusion-ready STEP.
Run and Results carry the "gated (SPIKE-03/04)" chip. The executable control is `tools/check-mockup-v2.mjs`;
evidence in `docs/proof/workbench-v2-browser-check.json`. Every number is Illustrative; no solver, file I/O or
model call exists in the artifact.

### 12.0 Mockup v1 (2026-09-20) — `docs/mockups/workbench-v1.html` (superseded as review artifact by v2)

The v1 mockup is built against specification v1 and supersedes the 2026-09-19
prototype below as the review artifact. Six product destinations — Brief, Shape,
Sections, Analyze, Checks (drawer), Settings — plus Export and the assistant; two
bundled Examples (race light 1000 cm², race strong 750 cm²) whose seven-point
goal-state arithmetic is computed live from the pinned inputs of GOAL-02. The Smooth
mode is a genuine constrained weighted least-squares B-spline (degree 5, clamped, KKT
equality rows for locks) embedded as an illustrative evaluator — it exhibits the
GEO-13 monotone-approach property in the artifact but certifies no production kernel.
The Analyze destination renders every quantity with its basis (tier chip, depth basis,
omissions, Ncrit band, surface-state band), the cavitation and ventilation screens with
their fixed strings, the Not-assessed Loads panel with COPY-60, comparison with
normalised deltas and a Discrepancy record, and a Cp trace coloured by the vik map
pinned at Cp = 0 with a legend carrying map name and version and a table twin. The
harness switches persona (designer · keyboard-only · screen-reader · reviewer),
viewport (1024 · 1280 · 1440 lines-plan · 1600), state, theme, density, capability
(key none · key unevaluated · key evaluated; backend absent), reduced motion,
navigation preset (Workbench · Rhino), modifier scheme and trackpad mode. The
executable control is `tools/check-mockup-v1.mjs`; its evidence lands in
`docs/proof/workbench-v1-browser-check.json`. Native accessibility, scientific
validity, file I/O and any solver remain outside this artifact.

### 12.1 Prototype of 2026-09-19 (superseded as review artifact; kept for its measurements)

The delivered mockup has five task destinations and first-run review, with a shared
station selection, exact scalar edits, degree-five curve segments, a selected tangent
handle and a precision tangent-rise field. Its normalized curvature comb is clipped
for display and explicitly labeled; it is not a continuity certification. The same
illustrative evaluator drives the projected foil and the numerical reference-area
integration. Accepted profile camber edits flow into that foil; Undo restores the
profile and recipe state together. Run results use an immutable fixture snapshot.

Mirror break preserves the port fixture before independent starboard edits. A ghost
second wing is context only. Section `.dat` admission has a Selig/Lednicer preview
contract and error choices; the prototype does not parse an external file. Production
profile fitting, loft validation, mesh generation, solver execution, file I/O and AI
requests are not implemented by this artifact.

Catalog sections now open an editable analytic copy with upper/lower curve control
offsets, Through points and Smooth weighted modes, numeric influence weights and
keyboard/drag alternatives. The original source is dashed. Unaccepted previews
report normalized deviation, preserve effective t/c and can be cancelled; Apply
detaches the recipe as one undoable revision. The bounded rational curve preview
does not certify production spline fitting or continuity. Outline smooth previews
show evaluated station quantities separately from influence-control ordinates.

Analyze displays Cₗ, C𝒹, their ratio and finite-wing lift/drag at a specified speed
and water preset. Newtons are the default; lbf is a display conversion. Section
coefficients alone do not supply wing total forces. Coefficient formula fixtures
hold shape independent of Reynolds number and explicitly disclose that limitation.
Fresh/salt presets display density, viscosity, salinity and fixed 20°C temperature.

Simulation setup builds a velocity × angle sample matrix. Results links the selected
case across field, forces, coefficient plots, row and replay position. The main
render view stays dominant above a bounded, keyboard-scrollable evidence pane.
Pressure, velocity, modeled turbulent kinetic energy and a synthetic signed wall
shear coefficient have fixed unit-bearing legends. The wall-shear example uses
hatched C𝒻 < 0 areas to explain local reversal relative to +x free stream; it is not
physical evidence of real foil separation. A partial state shows absent wall data.
Steady streamlines are not pathlines or resolved turbulent motion.

The executable review control is `tools/check-mockup.mjs`. It accepts an optional
installed Node module directory containing Playwright and launches local Chrome
through its cross-platform channel. It writes measured evidence to
`docs/proof/workbench-browser-check.json` and screenshots to the system temporary
directory. The current measured counts and outcomes live in that JSON, including
snapshot immutability, focus restoration, real partial-field masks, weighted-curve
preview/acceptance, curve→area and profile→loft consistency, water/force dimensional
checks, reversible units, linked sweep replay, unavailable fields and undo. This
remains HTML evidence; native accessibility and scientific validity require their
own proof.


## 13. FoilDSL source authoring (v6)

The [FoilDSL direction and transaction contract](docs/design/foildsl-authoring-direction.md) extends
the existing ParametricWorkbench archetype. All existing colors, fonts, sizes, spacing and focus
tokens apply. Source uses the mono caption token; actions use compact 32px targets; diagnostics
use readable text and a labelled status, not color alone. No new motion or decorative asset.

The FoilDSL tab is a CAD document. At 640×400 it replaces redundant area toolbar/options space
with source editing; secondary file/history actions use a named disclosure. Internal document
scrolling keeps several source lines available. The preview is inert geometry with all readouts
outside the scaled drawing, preventing scaled text and controls from appearing undersized.

### Source state matrix and copy

| State | Surface / exact copy |
|---|---|
| Accepted | FoilDSL tab; editable source with accepted geometry and revision labels |
| Dirty | Source draft. Validate before Apply. Accepted geometry is unchanged. |
| Validating | Validate measures input bytes and elapsed milliseconds; Apply waits for the current generation |
| Valid | Valid prototype subset. Preview is illustrative; full geometry proof is not performed. |
| Error / incomplete | Source rejected. Accepted geometry is unchanged. Diagnostic adds code, line and repair. |
| Applied | Source applied. Geometry and text share one definition. |
| Cancelled | Draft cancelled. Accepted source and geometry restored. |
| Other visual draft | Apply or cancel the visual draft before editing FoilDSL. |
| Other source draft | Apply or cancel the FoilDSL draft before editing geometry. |
| Unsupported v3 | FoilDSL 3 requires migration preview; no automatic conversion is performed. |
| Session tip pin | session-only prototype pin; not saved in .foil |
| Empty | New foil creates an editable candidate; the empty harness retains the existing recovery banner |
| Read-only | Source is read-only; Apply is disabled; inspection and saving accepted source remain available |
| Overflow | Source scrolls internally, names use textContent/escaping, the reflow layout stacks panes |

Production diagnostics additionally expose full source ranges and byte offsets per the language spec.
The prototype reports lines and an explicit support boundary. The mockup is not proof of native
accessibility, stable IDs, immutable archive history or certified geometry. Performance budget remains
A8; the prototype emits measured per-validation duration and source bytes, never an invented percentile.

## 14. CFD Studio continuous multi-line terminal prompt session (v2.2)

The primary CFD Studio left plane embodies an authentic **continuous multi-line terminal session** (`IndustrialCliStudio`, `docs/specs/cli-centric-cfd-studio.md` §B1–B2, `docs/mockups/cli-centric-cfd-studio.html`) rather than a detached single-line chat-widget `TextBox` footer. It adds **zero** new theme brushes (reusing `{colors.dark-canvas}` / `{colors.canvas}`, `{colors.dark-primary}` / `{colors.primary}`, `{colors.control-line}`, and `{typography.numeric}`).

1. **Inline tail prompt inside the single scrollable buffer:** Past user turns (`rN ❯`), 1-line deterministic receipts (`▸`), borderless `2 px` left-rail inline grilling options (`[1]..[3]`), and the live editable prompt (`rN ❯` / `new ❯` / `rN ? ❯`) share **one** continuous `ScrollViewer` buffer with zero 4-sided card boxes around turns, empty welcome headers, inline grill blocks, or the active editor, and zero `<hr>` divider rules between turns (`16 px` typographic inter-turn rhythm). Clicking unallocated buffer whitespace focuses the tail editor.
2. **Chromeless auto-growing multi-line editor + geometric continuation/focus rail:** In Avalonia, `TextBox.cli-prompt` explicitly overrides `Styles.axaml`'s global `TextBox /template/ Border#PART_BorderElement` (`:pointerover`, `:focus`, `:focus:pointerover`) and `TextBox:focus-visible` inside `Styles.axaml` `<Setter>` rules (`Background="Transparent"`, `BorderThickness="{StaticResource NoInset}"`, `FocusAdorner="{x:Null}"`, `CaretBrush="{DynamicResource PrimaryBrush}"`, `MinHeight="{StaticResource CompactTargetSize}"` = `24 px`, no `MaxHeight` cap in Inline layout (v2.2: `double.PositiveInfinity`, so the editor never shows a nested scrollbar; the caret is kept in view in the outer buffer), `AcceptsReturn="True"`, `TextWrapping="Wrap"`). To preserve `>= 3:1` focus distinguishability even when multi-line (`WCAG 2.2 SC 2.4.7`, `SC 1.4.11`, `SC 1.4.1`), unfocused multi-line drafts show a `1 px` `HairlineLeft` continuation rail (`ControlLineBrush`), whereas active focus switches geometrically and chromatically to a `3 px` solid left rail (`PropRailThickness` = `3,0,0,0`, `FocusRingBrush`) plus an underlined bold `rN ❯` prefix.
3. **Terminal keyboard & batch ergonomics:** `Enter` executes (`Shift+Enter`, `Alt+Enter`, or trailing `\` inserts a newline); multi-line paste preserves newlines for inspection; multi-line slash blocks execute sequentially as a deterministic fail-fast batch; `↑`/`↓` navigates command/prompt history on the first/last line (with soft-wrap guard and recoverable `Esc` stash) while navigating lines naturally inside a multi-line draft (`Alt+↑`/`↓` forces history from any line); `Tab` or click completes `/` commands in-place without destroying earlier lines; `Esc` dismisses `/` completion or stashes/clears the active draft.
4. **First-thing inline eval gate (v2.2, Ruling 356 STU-EVAL):** while a key is set and the active model has not passed the guided evaluation, an `EvalRequiredCard` (`cli-inline-gate`) shows at the stream's tail and takes focus when it first appears; the top status reads `Eval required` (COPY-1500) and the card names the model and why (unevaluated, older suite only, or a failed run; COPY-1502..1504). `Run evals now` (primary) and `/eval` run the live evaluation inside Studio with case progress and `Cancel evaluation`; a pass unlocks the guided prompt in place and returns focus to it. `Open settings` and `Continue offline (slash commands)` are secondary. Slash commands are never gated; plain-English turns stay gated.
5. **Resizable panes (v2.2, STU-SPLIT):** the split is `38*,Auto,62*` with a keyboard-focusable `GridSplitter.studio-split` (`StudioSplitterWidth` 6 px, `LineBrush`, `FocusRingBrush` on hover and focus); the prompt pane keeps `StudioPromptPaneMinWidth` (300 px) and the viewer `StudioViewerPaneMinWidth` (380 px). Double-click resets to 38%; `Wide prompt` toggles 38% and 60%. The ratio (clamped 0.25..0.75) and the layout persist in `cfdw-display` as `studioSplitRatio` and `studioPromptLayout`, each omitted when default. The 300 px side pane hides with its `Hide side pane` chip and by itself while the viewer is under 640 px, so the viewport is never crushed.
6. **Inline and Docked prompt (v2.2, STU-STREAM):** one `LiveTailPrompt` moves between the stream's tail (Inline, default) and a docked host pinned above the status strip behind a `StudioDockedPromptRule` hairline (Docked), keeping text, caret, selection, focus and history (`Inline`/`Docked` button in the status strip, or `/layout inline|docked`). Docked, the composer grows to 45% of the pane and the `/` palette opens above it; a `GridSplitter.studio-split-row` above it (Docked only) sets an explicit height, clamped so the transcript keeps `StudioTranscriptMinHeight` (120 px) and the composer 48 px, and a double-click returns it to Auto (Ruling 359). The transcript appends without rebuilding earlier turns, follows new entries only while read at its tail, and turn text and every receipt are a wrapped `SelectableTextBlock` shown whole for drag-select and `Ctrl+C` (Ruling 359 retires the one-line receipt collapse of UX-STU-1 and its COPY-1348 accessible name).

### Copy added by this section

| ID | Exact product string (oracle reference, `DC-196`) |
|---|---|
| `COPY-STU-PROMPT-WATERMARK` | `Write a multi-line brief or /command (Shift+Enter newline, Enter run)…` |
| `COPY-STU-STATUS-IDLE` | `Enter run · Shift+Enter newline · \ continue · ↑↓ history · / commands` |
| `COPY-STU-STATUS-DRAFT-1` | `1 line · <chars> chars · Enter run · Shift+Enter newline · Esc clear` |
| `COPY-STU-STATUS-DRAFT-N` | `<n> lines · <chars> chars · Enter run · Shift+Enter newline · Esc clear` |
| `COPY-STU-SESSION-HEADER` | `Type or paste a multi-line riding brief below, press Shift+Enter for new lines, or run a slash command:` |
| `COPY-STU-JUMP-TAIL` | `↓ Active prompt` |
| `COPY-STU-SOLVE-STARTED` | `Simulation started: <points>. Each point takes about 2 hours on 16 processor cores, so expect it to finish about <yyyy-MM-dd HH:mm>. Keep this foil open: if you close it, open another or close the app, the run stops and the point it is solving has no result. Type /solve stop to cancel.` then, when an angle was found from a load, `The lattice method found the angle that holds the load; the simulation's own lift will differ.`, then COPY-1073 or COPY-1074 |
| `COPY-STU-SOLVE-POINT` | `<speed> knots at <angle>°`, or `Point <n> of <count>, <speed> knots at <angle>°` |
| `COPY-STU-SOLVE-BUSY` | `A simulation is already running. Type /solve stop to cancel it first.` |
| `COPY-STU-SOLVE-ELSEWHERE` | `A simulation started in the Run area is still running. Stop it there, or wait for it to end.` |
| `COPY-STU-SOLVE-GATE-PENDING` | `The confirmed setup has not been solved yet.` (the solve and flow gates, from confirm to the end of the run) |
| `COPY-STU-SLICE-REVERSAL` | `Detected`, or `None behind the nose` (the nose and the tip edge, where attached flow also runs forward, are not judged) |
| `COPY-STU-SOLVE-STOPPING` | `Stopping the simulation…` |
| `COPY-STU-NARRATIVE-POINT` | `Three-dimensional RANS and local panel estimates at <speed> kn and <angle> deg are reported side by side (L/D discrepancy <±n.n>) without averaging.` (the narrative's fit line; both estimates are taken at the solved point, and ` at … deg` is left out when the point is unknown; `StudioNarrativeBuilder`) |
| `COPY-STU-SOLVE-NOTHING` | `No simulation is running.` |
| `COPY-STU-SOLVE-CONVERGED` | `<point>: lift coefficient <Cl>, drag coefficient <Cd>. <the run's converged label>. <COPY-1068>` |
| `COPY-STU-SOLVE-ENDED` | `<point>: <run state>. There is no result to use.` |
| `COPY-STU-SOLVE-CANCELLED` | `<point>: cancelled. There is no result.` |
| `COPY-STU-SOLVE-FAILED` | `<point>: the simulation did not finish. <reason>`, the reason `The Run area shows why.` when it holds an internal id |
| `COPY-STU-SOLVE-NO-FLOW` | `The flow pictures could not be read: <reason>` |
