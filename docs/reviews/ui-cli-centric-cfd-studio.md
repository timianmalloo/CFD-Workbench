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
| Self-contained HTML payload size | `102,718 B` | **`170,260 B`** (`166.3 KiB`, `< 250 KB` budget, incl. Rev-2 continuous multi-line terminal buffer, 5-preset 3D camera, direct 3D slice dragging & 3-part narrative) | **Within `< 250 KB` budget** |
| External network requests / CDNs | `0` | **`0`** | **Offline-ready (`DX8`)** |

### 2.2 Linter, Token & WCAG 2.2 AA Contrast Measurements

- **`design-lint.py DESIGN.md --strict` (inward):** `clean - all token references resolve (0 warning(s)).` (**Verified**)
- **`ui-craft-gate.py` (outward Impeccable 0.1.46 binary status):** Fail-closed exit `127` on this `win-arm64` host (`no binary for windows-arm64` in upstream Impeccable `0.1.46` — recorded per `CD9`, never reported as a detector pass). Deterministic Python static & 23-pair token/contrast audit (17 text pairs + 6 UI pairs, including opaque `::placeholder` watermark, `--surface-soft`, `--selection`, and invariant `.side-pane` tokens) executed directly:
  - **CSS custom properties:** `45` declared, `45` actively referenced (`43` via CSS `var(...)` + `2` (`--foil-edge`, `--vp-danger`) via Canvas 2D `getPropertyValue(...)`), **`0` unused**, **`0` off-`DESIGN.md` hex values**.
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

## 6. Revision 2 (2026-12-13) — Left Prompt & Continuous Terminal-Session Re-Assessment

*Triggered by operator smoke-test feedback on the built `StudioWorkspaceView` (`"the text entry on the left side (for the prompts) is awful; to be a proper CLI like experience it cannot be a single text line entry — move from the feeling of text boxes to a more multi-line and continuous experience like in a terminal session"`).*

### 6.1 Stage 1 & Stage 2 — Direction & Interrogation of the Prompt Buffer

- **Root failure of Revision 1 & Wave 3 (`BOXED-SINGLE-LINE-CLI`):** Both the initial HTML mockup (`.input-shell` wrapping `<input type="text" height: 30px>` + solid `Run` button in a detached bottom `.cli-composer` tray) and the Wave 3 Avalonia implementation (`StudioWorkspaceView.axaml:328-347` single-line `<TextBox x:Name="CommandInputBox">` with `AcceptsReturn="False"` and `TextWrapping="NoWrap"`) modeled a **2015 web-chat input footer** rather than a **terminal session**.
- **What makes a CLI session feel like a terminal session (without needing a PTY):**
  1. **One continuous scrollable buffer — active prompt inline at the tail:** Past commands, 1-line deterministic receipts (`▸`), borderless `2 px` left-rail inline clarifications (`[1]`–`[3]`), and **the live editable prompt (`r3 ❯` / `new ❯` / `r3 ? ❯`) share one scrollable buffer plane**. Pressing `Enter` solidifies your typed lines *in place*, prints the receipt immediately underneath, and advances a fresh `r4 ❯` prompt onto the next line. Clicking anywhere in unallocated buffer whitespace focuses the tail cursor.
  2. **Chromeless auto-growing multi-line composition + geometric continuation/focus rail:** The editor has **zero 4-sided rectangle border** and **zero different fill color** (`Background="Transparent"` inside `Styles.axaml` `<Setter>` rules directly over `CanvasBrush`), auto-growing from `1` line (`24 px` `CompactTargetSize`) to `240 px` (`GuidedPayloadMaxHeight`, `~12` lines) as text wraps or as the user presses `Shift+Enter`, `Alt+Enter`, types a trailing `\`, or pastes a multi-line brief / multi-command `/edit` script. Unfocused multi-line drafts display a `1 px` continuation rail (`HairlineLeft` / dashed `--control-line`), whereas active focus switches geometrically and chromatically to a `3 px` solid left rail (`PropRailThickness` = `3,0,0,0`, `FocusRingBrush`) plus an underlined bold `rN ❯` prefix (`WCAG 2.2 SC 2.4.7`, `SC 1.4.11`, `SC 1.4.1`).
  3. **Shell muscle-memory keybindings:**
     - `Enter` executes (`Shift+Enter`, `Alt+Enter`, or trailing `\` inserts a newline; multi-line paste preserves newlines for editing; multi-line `/command` blocks execute sequentially as a deterministic fail-fast batch, halting immediately on any bound/syntax refusal).
     - `↑` / `↓` cycles command & multi-line prompt history when the caret is on line 1 / last line (with a soft-wrap guard on single-paragraph wraps and recoverable `Esc` draft stash), while moving the caret naturally across interior lines of a multi-line draft (`Alt+↑`/`↓` forces history from any line).
     - `/` at line start opens a compact `3 px` left-rail monospace completion menu inline directly beneath the active prompt (`Tab` or pointer click completes the active line in-place without clobbering multi-line drafts or auto-submitting; space preserves `/edit <param>` filtering; `Esc` closes menu or stashes/clears draft).
  4. **Zero boxed cards inside the Row-2 CLI plane + slim `26 px` terminal status strip:** Empty welcome cards (`EmptyWelcomeCard`), Stage 1/2 rounded cards (`Stage1GrillCard`, `Stage2GrillCard`), and per-turn `<Border Classes="prop-rule" />` `<hr>` dividers are replaced by a 2-line monospace session banner, borderless `3 px` left-rail `[1]..[3]` / `[y]/[n]` inline prompts placed *above* the live tail prompt (answerable by typing `1`–`3` or `y`/`n` right at `r3 ? ❯`), `16 px` typographic spacing, and a `26 px` monospace keybinding status hairline at the bottom (carrying only the keybinding/line-count hint on the left and `Inspect` + `↵ Run` on the right so `1024 px` viewports never crowd the hint text). *(Row 1's window-wide non-modal state banners at `StudioWorkspaceView.axaml:85-189` remain separate top-row strips.)*

### 6.2 Stage 3 — Measured Before/After Diagnosis (`DX23` on Shipped Avalonia + HTML Mockup)

| Measured Dimension (Row-2 Left CLI Plane) | Shipped Wave 3 (`StudioWorkspaceView.axaml`) | Rev 1 Mockup (`cli-centric-cfd-studio.html`) | Rev 2 Elevated Terminal Session |
|---|---|---|---|
| Row-2 left-pane 4-sided bordered boxes (`Empty`, `Grill`, `Palette`, `Input`) | **`5`** (`EmptyWelcomeCard`, `Stage1GrillCard`, `Stage2GrillCard`, `SlashPalettePopup`, `CommandInputBox`) | **`2`** (`.focal-gate` card + `.input-shell` box) | **`0`** (`100%` borderless planes + `1 px`/`3 px` left rails) |
| Full-width `<hr>` rules between stream turns | **`N`** (`1` `Border.prop-rule` per turn, line `1486`) | `0` | **`0`** (`16 px` typographic inter-turn rhythm) |
| Visible input lines & target height (`SC 2.5.8`) | **`1` line fixed** (`AcceptsReturn="False"`, `NoWrap`) | **`1` line fixed** (`<input type="text">`, `30 px`) | **`1 → 12` auto-growing lines** (`24–240 px`, wrapped) |
| `Shift+Enter` / `Alt+Enter` / `\` & fail-fast `/cmd` batching | **Broken** (`OnCommandInputKeyDown:1324` gated by `AcceptsReturn=False`) | **Absent** | **Working** (`Shift+Enter`, `Alt+Enter`, `\`, paste & fail-fast batching) |
| `↑` / `↓` shell history with soft-wrap guard & `Esc` stash | **`0`** (absent) | **`0`** (absent) | **Working** (line-aware `↑`/`↓` + `Alt+↑`/`↓` + `Esc` stash restore) |
| Live streaming DOM stability (`160 ms` / `1 Hz` updates) | Targeted `LiveRunStrip` properties | Rebuilt `#cli-scroll` `innerHTML` | **In-place `#stream-iter-label` text update** (`0` history DOM wipes) |
| Prompt placement relative to transcript | Detached bottom `Grid.Row="2"` form tray + solid `Run` button | Detached `.cli-composer` tray + solid `Run` button | **Inline at tail of `#cli-scroll`** + `26 px` hint strip |
| `DESIGN.md` inward lint (`design-lint.py --strict`) | `0` warnings | `0` warnings | **`0` warnings** (`DESIGN.md §14` clean, `[Verified]`) |
| XAML outward lint (`xaml-token-lint.py`) | `0` findings | n/a | **`0` new theme brushes, `0` raw XAML numbers/colors** |

### 6.3 Verbatim `DESIGN.md §14` Oracle Copy (`DC-196`)

All new user-facing terminal prompt strings are quoted verbatim from [`DESIGN.md` §14](../../DESIGN.md):
- `COPY-STU-PROMPT-WATERMARK`: `Write a multi-line brief or /command (Shift+Enter newline, Enter run)…`
- `COPY-STU-STATUS-IDLE`: `Enter run · Shift+Enter newline · \ continue · ↑↓ history · / commands`
- `COPY-STU-STATUS-DRAFT-1`: `1 line · <chars> chars · Enter run · Shift+Enter newline · Esc clear`
- `COPY-STU-STATUS-DRAFT-N`: `<n> lines · <chars> chars · Enter run · Shift+Enter newline · Esc clear`
- `COPY-STU-SESSION-HEADER`: `Type or paste a multi-line riding brief below, press Shift+Enter for new lines, or run a slash command:`
- `COPY-STU-JUMP-TAIL`: `↓ Active prompt`

### 6.4 Stage 4 — Structure-Before-Surface Rubric Critique (`DX22` / `DX24`)

| # | Location | Dimension | Sev | Evidence | Recommended Fix | Confidence |
|---|---|---|---|---|---|---|
| R2-1 | `StudioWorkspaceView.axaml:334-338` & `StudioWorkspaceView.axaml.cs:1324` | Archetype Fit & Multi-Line Entry (`UX-A`, `G3`) | **4 (Blocker)** | `CommandInputBox` defaults to `AcceptsReturn="False"` and `TextWrapping="NoWrap"`. Even though `OnCommandInputKeyDown` ignores `Shift+Enter`, Avalonia drops the keystroke when `AcceptsReturn` is `False`, and `RoutingStrategies.Tunnel` submits on `Alt+Enter`. | Set `AcceptsReturn="True"`, `TextWrapping="Wrap"`, `MinHeight="{StaticResource CompactTargetSize}"` (`24 px`), `MaxHeight="{StaticResource GuidedPayloadMaxHeight}"` (`240 px`), move `CommandInputBox` inside `CliScrollViewer` at the tail of the session stack, handle `Alt+Enter` & trailing `\` in tunnel `OnCommandInputKeyDown`, and split multi-line `/command` batches fail-fast in `ExecuteCommandAsync`. | **Verified** |
| R2-2 | `Styles.axaml:439-445, 455` (`TextBox /template/ Border#PART_BorderElement` & `:focus-visible`) | Visual Craft, Focus & Token Discipline (`DX13`, `SC 2.4.7`, `SC 1.4.11`) | **3 (Major)** | `Styles.axaml` forces `SurfaceBrush`/`SurfaceSoftBrush` background, `ControlLineBrush`/`PrimaryBrush` borders (`:focus-visible` line `455`), and default `FocusAdorner` across all `TextBox` instances; inline raw XAML colors/numbers would trip `xaml-token-lint.py`. | Define `Style Selector="TextBox.cli-prompt"` (and `/template/ Border#PART_BorderElement` + `:focus-visible`) inside `Styles.axaml` `<Setter>` rules: `Background="Transparent"`, `BorderThickness="{StaticResource NoInset}"`, `Padding="{StaticResource NoInset}"`, `FocusAdorner="{x:Null}"`, `CaretBrush="{DynamicResource PrimaryBrush}"`. Provide geometric + non-color focus feedback on the outer tail container (`1 px` `HairlineLeft` `ControlLineBrush` when unfocused multi-line vs `3 px` `PropRailThickness` `FocusRingBrush` + underlined bold `rN ❯` prefix when focused). | **Verified** |
| R2-3 | `StudioWorkspaceView.axaml:206-325` & `StudioWorkspaceView.axaml.cs:1486` | Stream Continuity & Inline Ordering (`DX13`, `DX18`) | **3 (Major)** | `EmptyWelcomeCard`, `Stage1GrillCard`, `Stage2GrillCard`, and `SlashPalettePopup` (`Grid.Row="1"`) render as 4-sided rounded cards (`SolverCardRadius`), and `RebuildStreamLog()` appends `<Border Classes="prop-rule" />` after every turn. | Order `CliScrollViewer`'s stack strictly as `EmptySessionBanner → StreamItemsPanel → Stage1InlineBlock → Stage2InlineBlock → LiveTailPrompt (incl. inline de-boxed SlashPalettePopup + BringIntoView())`; use `PropRailThickness` (`3,0,0,0`) left rails instead of 4-sided cards; delete `Border.prop-rule` between turns; keep `0` new `AutomationProperties.LiveSetting` attributes (`check-live-regions.py` safe). | **Verified** |
| R2-4 | `StudioWorkspaceView.axaml.cs:867-887, 1301-1392` | CLI Shell Ergonomics (`B1` Keyboard-Velocity) | **3 (Major)** | `↑`/`↓` history, `Esc` draft stash, `Tab` completion, space-preserving `/edit ` filtering, click-in-place completion, and numeric `1..N` Stage-1/Stage-2 answers (`y`/`n`) are absent or clobber drafts. | Add `commandHistory` + `draftStash` + recoverable `escStash` with line-aware `↑`/`↓` (`Alt+↑`/`↓` anywhere), in-place line completion on `Tab` and palette click, `/edit ` parameter filtering, numeric `1..N` mapping to `nextQ.Options[n - 1].OptionId` in `HandleStage1CustomAnswer` (plus `y`/`n` in Stage 2), and click-to-focus on `CliScrollViewer` whitespace. | **Verified** |
| R2-5 | `StudioWorkspaceView.axaml:339-345` & `StudioWorkspaceView.axaml.cs:626-648` | Chrome Economy & Copy Gate Coverage (`DX15`, `FR-020`, `LAB-01`) | **2 (Minor)** | The `32 px` solid `Run` button reinforces form chrome, and `CollectRenderedCopy()` inspects only `TextBlock`/`Button`/`ToggleButton` — missing `TextBox.Watermark` and `TextBox.Text` in headless `StudioDesktopTests`. | Replace the bottom form tray with a `26 px` hairline terminal status strip (`COPY-STU-STATUS-IDLE` / `COPY-STU-STATUS-DRAFT-*` on left, quiet `↵ Run` button `MinHeight="{StaticResource CompactTargetSize}"` on right, zero demo paste buttons), and extend `CollectRenderedCopy()` to inspect `TextBox.Watermark` and `TextBox.Text`. | **Verified** |
| R2-6 | Native Windows Avalonia target (`UI-T4`, `Ruling 327 D1`) | Native Proof Pack (`DX9a`) | **2 (Minor, `/implement` gate)** | Elevated `cli-centric-cfd-studio.html` clears independent Stage-4 Adversary review across 17 text pairs (`min 5.59:1` AA, opaque `1.0` watermark `5.63:1` Light) and 6 UI pairs (`min 3.13:1` AA), `24 px` target floor, modal `Tab` wrap, and `0 px` overflow across all 9 states; native Avalonia behavior requires `Desktop.Tests --harness`. | Verify in `/implement` with red-first `StudioDesktopTests` checks covering multi-line `Shift+Enter` / `Alt+Enter` / `\`, fail-fast batch `/edit` execution, `↑`/`↓` + `Esc` stash history, numeric `1..3` / `y`/`n` inline answers, chromeless `PART_BorderElement`, `TextBox.Watermark` copy hygiene, and `< 5 ms` `Ctrl+\` toggle. *(OS Narrator/cold UIA track remains out of scope per `Ruling 327 D1`.)* | **Verified** |

### 6.5 Simplifier Delete-List (Revision 2)

```text
delete:  5 bordered 4-sided containers in Row-2's left CLI plane (EmptyWelcomeCard box, Stage1GrillCard box, Stage2GrillCard box, SlashPalettePopup card box, detached CommandInputBox rectangle + solid primary Run button tile).
delete:  N full-width <Border Classes="prop-rule" /> horizontal divider lines between stream turns.
delete:  1 duplicate status-bar demo paste button (keeping starter/batch staging in contextual suggestions only so 1024 px hints never crowd).
reuse:   0 new theme brushes, 0 raw XAML literals, 0 NuGet packages — 100% built on existing Avalonia TextBox + Styles.axaml tokens.
net:     -5 Row-2 left-pane boxes, -N turn dividers, +multi-line/history/batch CLI parity.
```

### 6.6 Ranked Implementation Plan (`DX25` — Concrete Path to `/implement`)

1. **Highest-leverage change (Must-Fix #1 — `Styles.axaml` + `StudioWorkspaceView.axaml` Token-Clean Inline Multi-Line Tail Prompt):**
   - Add `TextBox.cli-prompt` style selectors in `src/CfdWorkbench.Desktop/Styles.axaml` (`TextBox.cli-prompt`, `/template/ Border#PART_BorderElement` across default/`:pointerover`/`:focus`/`:focus:pointerover`, and `TextBox.cli-prompt:focus-visible`) using `<Setter>` rules exclusively (`Background="Transparent"`, `BorderThickness="{StaticResource NoInset}"`, `Padding="{StaticResource NoInset}"`, `FocusAdorner="{x:Null}"`, `CaretBrush="{DynamicResource PrimaryBrush}"`) — `0` new theme brushes and `0` raw XAML attributes (`xaml-token-lint.py` clean).
   - Inside `CliScrollViewer`, order the single continuous stack strictly as `EmptySessionBanner → StreamItemsPanel → Stage1InlineBlock → Stage2InlineBlock → LiveTailPrompt` (preserving `Stage1ProvenancePanel`, `Stage1OptionsPanel`, `Stage1StiffnessDisclosure`, and `AutomationProperties.Name="Studio command input"`, with `0` new `AutomationProperties.LiveSetting` uses). Configure `CommandInputBox` with `Classes="cli-prompt"`, `AcceptsReturn="True"`, `TextWrapping="Wrap"`, `MinHeight="{StaticResource CompactTargetSize}"` (`24 px`), `MaxHeight="{StaticResource GuidedPayloadMaxHeight}"` (`240 px`), geometric focus/continuation rail (`HairlineLeft` unfocused multi-line vs `PropRailThickness` `3,0,0,0` focused + underlined `rN ❯`), inline de-boxed `SlashPalettePopup` directly below `CommandInputBox` (`BringIntoView()` on open), click-anywhere-in-buffer focus, and `COPY-STU-JUMP-TAIL` (`↓ Active prompt`) when scrolled up.
2. **Must-Fix #2 (`StudioWorkspaceView.axaml.cs` — Tunnel Keybindings, Fail-Fast Multi-Command Batching, History & Inline Numeric Replies):**
   - In `OnCommandInputKeyDown` (`RoutingStrategies.Tunnel`), explicitly insert `"\n"` at `CaretIndex` (replacing any active selection) and set `e.Handled = true` on `Alt+Enter` and trailing `\`, pass `Shift+Enter` through natively (`AcceptsReturn="True"`), complete active line in-place on `Tab` (and palette click) while keeping `/edit ` parameter completions open across spaces, handle `Esc` (close palette first, then stash to recoverable `escStash` and clear), wire line-aware `↑`/`↓` (`Alt+↑`/`↓` anywhere) over `commandHistory` + `draftStash` + `escStash`, and submit on unmodified `Enter`.
   - In `ExecuteCommandAsync`, split multi-line slash blocks (`\r?\n`, skipping blank/`#` comment lines) and execute sequentially with **fail-fast** termination on the first refusal; map `"1"`..`"N"` in `HandleStage1CustomAnswer` to `nextQ.Options[n - 1].OptionId` and `"y"`/`"n"` in Stage-2 `HandleStage2Answer` to confirm or cancel cleanly.
3. **Should-Fix-Next #3 (`StudioWorkspaceView.axaml(.cs)` — De-Box Welcome, Grill Blocks & Turn Dividers, `26 px` Terminal Status Strip & `CollectRenderedCopy()`):**
   - Convert `EmptyWelcomeCard`, `Stage1GrillCard`, `Stage2GrillCard`, and `SlashPalettePopup` from 4-sided `SurfaceBrush`/`SolverCardRadius` boxes into borderless monospace session header + `PropRailThickness` (`3,0,0,0`) left-rail blocks, remove `Border.prop-rule` from `RebuildStreamLog()`, replace the bottom form tray with the `26 px` hairline terminal status strip (`COPY-STU-STATUS-IDLE` / `COPY-STU-STATUS-DRAFT-1` / `COPY-STU-STATUS-DRAFT-N` + quiet `↵ Run`), and extend `CollectRenderedCopy()` to inspect `TextBox.Watermark` and `TextBox.Text` for `FR-020` / `LAB-01` test gates.
