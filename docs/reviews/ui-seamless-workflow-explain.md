---
id: ui-review-seamless-workflow-explain
title: "UI review & elevation — Seamless Prompt-to-CAD-to-Simulation Workflow, Tooltips & Ubiquitous Explain"
type: doc
status: in-review
owner: "@neon-wave5-ux-vignettes-20261225"
phase: ui-design
tags: [ui-review, ux, accessibility, studio, cad, explain, tooltips, discoverability, native-avalonia]
links:
  - { to: design-language, rel: depends-on }
  - { to: spec-cfd-workbench-v1, rel: documents }
  - { to: spec-cli-centric-cfd-studio, rel: documents }
  - { to: mockup-seamless-workflow-explain, rel: relates-to }
review-by: "2027-03-25"
summary: >-
  Full-application /ui-design review and elevation across CFD Studio, AI Notebook, Setup,
  precision 4-view CAD & 2D Section, Analysis, Sweeps, 3D Run, and Results. Measured 2.96%
  permanent tooltip coverage (14 of 473 XAML controls), a one-way Studio-to-Manual navigation
  trap, an unsynced /wing activeFoilReq goal bug, and 5 BYOK-gated or isolated Explain islands;
  delivers a disjoint 6-track repair plan led by ubiquitous offline ExplainFlyoutButton,
  bi-directional mode handoffs, 100% shortcut-bearing tooltips, and a 3-way Revision-vs-Goal Scorecard.
---

# UI review & elevation — Seamless Prompt ↔ CAD ↔ Simulation Workflow, Tooltips & Ubiquitous Explain

*Produced by `/ui-design` (mode: **elevate** — full empirical review first, followed by system/mockup convergence and coordinated implementation plan). Governed by `ui-design-craft.md` (DX1–DX25), `ui-interaction-design.md` (U1–U20), `technical-ui-design.md` (TQ1–TQ12), and native Avalonia client controls.*

**Surface(s) reviewed:** All 11 Desktop workspace & dialog surfaces (`Shell/ActivityRail/StatusStrip`, `CFD Studio`, `AI Notebook`, `Area 1 Setup`, `Area 2 CAD / 2D Section / Properties`, `Area 3 Analysis & Compare`, `Area 4 Sweeps & Optimize`, `Solver Setup`, `Area 5 3D/2D Run`, `Area 6 Results`, `Assistant & Export/Catalog Dialogs`) across `default`, `loading`, `empty`, `error`, `partial/offline`, `overflow`, and `success` states.
**Reviewed against:** `docs/specs/` Part B/C · `DESIGN.md` · Archetype `ParametricWorkbench` (`§G1 Parametric Modeling Workbench` + `§G2 Scientific Visualization Pipeline` + `§G3 Reactive Computational Stream`)
**Reviewers:** UX & Accessibility (a11y hard veto, cleared independently) · UX Researcher/IA (flow & findability veto) · The Simplifier · Test Architect · Native Desktop & AI Systems lenses
**Date:** 2026-12-25 · **Mode:** `elevate`

---

## Stage 1 — Direction Brief & Triggered Standards Union (DX5, DX6)

### Direction Brief
- **Who & arrival state:** A hydrofoil shaper, naval architect, or performance rider arriving with a concrete riding goal (e.g., a 90 kg advanced Maui wave-foiling brief) who wants AI speed for synthesis, B-spline CAD precision for section/planform sculpting, and honest hydrodynamics/stiffness physics to verify trade-offs — without ever hitting a dead-end mode switch, mystery icon, or opaque metric.
- **Job-to-be-done:** Move fluidly in either direction between conversational prompt design (`CFD Studio` / `AI Notebook`), direct geometric manipulation (`4-View CAD` & `2D Section`), multi-fidelity simulation (`Panel/VLM/Beam` & `3D OpenFOAM RANS`), and multi-revision goal comparison — understanding *what* every parameter is, *why* it matters physically, and *how* to tune it.
- **Archetype Signature (`§G1 + §G2`):** `ParametricWorkbench { Type:Configurator; Arch:SpatialBounded; Layout:ViewportWorkbench; Density:Compact; Nav:TaskTabs+CommandPalette; Viewport:DesktopBound; Input:PrecisionPointer+SpatialGestures+KeyboardFirst; Color:DarkAdaptive; Type:Utilitarian; Depth:Diegetic3D; Sync:LocalFirst; Persistence:LocalDevice; Feedback:Optimistic+Confirmed; Motion:Micro; Pacing:Freeform; Transition:HardCut; A11y:WCAG_2.2_AA; }` — verified against task shape (reading metrics/3D fields is parallel; editing a prompt or spline handle is focused and serial).
- **Three defining adjectives & opposites:**
  1. **Instrument-grade** *(not consumer-flashy or chat-toy)*
  2. **Self-teaching** *(not tribal-knowledge or acronym-opaque)*
  3. **Continuous** *(not siloed into disconnected wizards)*
- **Named references & what is adapted (DX4):**
  - *Onshape / Fusion 360:* Persistent mode-return breadcrumb, hover tooltips carrying exact keyboard shortcuts, and 1-click contextual jump from 3D inspection plane to 2D sketch/section.
  - *ParaView / Crameri Scientific Visualization:* Perceptually uniform `vik` (diverging zero-pinned) and `batlow` (sequential) colormaps with explicit units and uncertainty/discrepancy disclosure.
  - *Cursor / Claude Code CLI:* Append-only streaming engineering transcript with zero-friction jump between conversational edits and direct artifact inspection.
- **Anti-goals:** Never gate physical engineering definitions behind a paid API key; never average 2D/VLM estimates with 3D RANS outputs; never introduce floating wizard modals that obscure the live 3D/2D foil geometry; never claim unverified `"cavitation-free"`, `"optimized"`, or `"best"` superlatives (`LAB-01`).
- **Personality in three moves (DX6):**
  - **Type:** System utilitarian sans (`11–18 px`, scaling `1.0–2.0×`) paired with tabular lining monospace (`tnum lnum`) for every physical quantity, shortcut badge, and delta column.
  - **Color:** Calm slate-teal instrument chrome (`#172326` / `#fbfcfb`) reserving saturated chromatic signal strictly for active selection (`#88d8c6` / `#006c67`), semantic status, and Crameri physical field ramps.
  - **Space:** Compact `4/8/12/16 px` grid rhythm with hairline rules (`1 px`) grouping related physics channels tighter within a card than between panes.

### Triggered Standards Mapped at Stage 1
| Trigger | Fires? | Reason & Applied Obligation |
|---|---|---|
| **UI-T1** (`technical-ui-design.md` TQ1–TQ12) | **YES** | Parametric CAD + VLM/Panel/RANS CFD workbench: tabular right-aligned unit-bearing numerics (`TQ2/TQ7`), Crameri `vik`/`batlow` ramps (`TQ3`), direct manipulation + precision typed inputs (`TQ6`), revision provenance (`TQ8`), reactive staleness (`TQ9`). |
| **UI-T2** (`ui-visual-assets.md` VA1–VA22) | **NO** | Zero generative AI raster/persona/hero art in the product UI; teaser videos render real Skia application frames (`RenderTargetBitmap`). |
| **UI-T3** (`ui-interaction-design.md` U13–U15a) | **YES** | Fronts 4 BYOK providers + Multi-Model Rigor Council: explicit consent preview, byte/call quota meter, offline deterministic fallback, wrong-answer/veto/refusal states, and session-only auto-approve boundary. |
| **UI-T4** (`native-client-ui-design` + `xaml-token-lint.py`) | **YES** | Ships as a native Windows x64 & ARM64 `.NET 10` + `Avalonia` desktop client (`UIA` accessibility tree, `Light`/`Dark`/`HighContrast` variants, `100–200%` DPI & `PropTextScale`, keyboard-first `CommandTable`). |

---

## 1. Verdict

> **PASS-WITH-CONDITIONS (Elevating via Wave-5 Repair Plan)** — Token discipline (`0` findings), contrast, and single-live-artifact geometry sync are strong, but discoverability (`2.96%` tooltip coverage), bi-directional Studio ↔ Manual navigation, `/wing` brief-goal synchronization, and offline `Explain (What · Why · How)` parity have concrete structural gaps that Wave-5 closes across 6 disjoint tracks.
> **Highest-leverage change:** Add the shared offline-first `EngineeringExplainCatalog` + `ExplainFlyoutButton` (`?`) paired with `RevisionGoalScorecard` and a permanent `Studio (Ctrl+\)` return button on `ActivityRail` / `StatusStrip` (`Track F0`), unlocking self-teaching engineering literacy and friction-free return across all 11 surfaces (`DX25`).

| Severity | Count | Summary |
|---|---:|---|
| **Blockers (sev 4, or a11y ≥ 3)** | **4** | F-1 Studio→Manual one-way navigation trap; F-2 `/wing` brief goals not synced to `activeFoilReq`; F-3 `97.0%` missing tooltips + 2 tooltip-wiping bugs hiding keyboard shortcuts; F-11 Council `Infeasible` dead-end omits quantitative diagnosis, closest-feasible fallback, and next actions |
| **Majors (sev 3)** | **4** | F-4 Explain locked behind BYOK or missing across 9 workspaces; F-5 No 3-way Revision-vs-Prompt-Goal UI scorecard; F-6 Missing contextual forward/back handoffs (`Edit 2D Section at η`, `Inspect Field Results`, `Review Draft in CAD`); F-7 `FR-020` `RuleId` leak in `WingCandidatePane` tooltips & `LAB-01` `"Recommended"` in `SolverSetupView` |
| **Minors (sev 2)** | **2** | F-8 `StatusStrip` lacks active revision-lineage pill (`r{ord}`); F-9 Natural-language brief edge cases (`"22 degree Celsius"`, `"above 8.5 but no more than 11"`, `/edit dihedral moustache`) |
| **Nits (sev 1)** | **1** | F-10 `LeftSidebarToggle` tooltip omits `(Ctrl+B)` shortcut suffix |

**Accessibility veto:** Cleared only by the independent **UX & Accessibility Adversary Subagent** (`U16`, `author != reviewer`) over `docs/mockups/seamless-workflow-explain.html` and the Wave-5 native verification predicates (`F-1`, `F-3`, `F-7`, `F-11` verified under `Desktop.Tests` + `check-copy-ids.py` + `check-live-regions.py` + `xaml-token-lint.py`).

---

## 2. Measurements (DX23 — Measured Before Diagnosing)

| Metric | Measured Value | Note & Source |
|---|---|---|
| Total XAML interactive controls across all 11 Desktop workspaces | **473** *(Verified)* | `14` Shell, `58` Studio, `33` Notebook, `27` Setup, `81` CAD/Section/Panes, `18` Analysis, `63` Sweeps/Optimize, `27` SolverSetup, `13` Run, `25` Results, `114` Assistant/Dialogs |
| XAML controls with permanent `ToolTip.Tip` / `ToolTip.SetTip` | **14 / 473 (`2.96%`)** *(Verified)* | **459 controls (`97.04%`)** lack permanent tooltips; 7 of 11 workspaces sit at `0.0%` |
| Dynamic C# interactive controls (`ToolTip.SetTip` calls) | **96 (`25` `SetTip`)** *(Verified)* | Includes `View3d` 10 camera buttons (`0` tips) and `PointContextMenu` 9 items (`0` tips) |
| Active tooltip-wiping bugs on enabled controls | **2 sites** *(Verified)* | `ModelArea.axaml.cs:868` and `CombPlate.axaml.cs:140` overwrite tooltips with `null` when enabled |
| Buttons in Manual Workbench returning to `CFD Studio` | **0** *(Verified)* | `ActivityRail.axaml` and all 7 Manual workspace headers lack a `Studio (Ctrl+\)` button |
| Workspaces with 1-click offline `Explain (What · Why · How)` | **1 partial of 11** *(Verified)* | `PropertiesPane` has 1 static `Estimates` block; Studio `/explain` is CLI-only; Analysis/Guided/Verdict gate on BYOK |
| `design-lint.py DESIGN.md --strict` | **PASS (`0` warnings)** *(Verified)* | `52` frontmatter colors, `297` `Styles.axaml` tokens, `1,287` unique `COPY-*` rows |
| `xaml-token-lint.py --root . src/CfdWorkbench.Desktop` | **PASS (`0` findings)** *(Verified)* | Closed 30-brush semantic palette + 10 Crameri ramp brushes enforced |
| `ui-craft-gate.py` over HTML mockup | **Not Checked on `windows-arm64`** | Upstream `impeccable` `0.1.56` publishes no `windows-arm64` binary (`exit 127`); verified instead via in-artifact `audit()` JS (`0` contrast fails, `0` `<44px` targets across all 3 themes) + native `xaml-token-lint.py` |
| Worst text/surface contrast pairing in mockup & `DESIGN.md` | **`5.34:1` (`--ink-mute` on `--surface-soft` in Light)** *(Verified)* | Exceeds WCAG 2.2 AA `4.5:1` body text floor (`5.63:1` `--ink-mute` on `--canvas`; `9.35:1` `--focus-ring-viewport` on `--viewport`) across Light, Dark, and High-Contrast |

---

## 3. Findings (Ordered Structure Before Surface — DX24)

| # | Location | Dimension | Sev | Evidence (Observed / Measured) | Recommended Fix | Confidence |
|---|---|---|---:|---|---|---|
| **F-1** | `ActivityRail.axaml:13-109`, `ShellHost.cs:1049`, `ModelArea.axaml:245` | Flow & IA / findability | **4 (Blocker)** | Live app starts in `CFD Studio`; clicking `Studio ⇄ Manual Workbench` hides Studio, and Manual Workbench renders **0** button in `ActivityRail`, `StatusStrip`, or workspace navbars to return to Studio (`Ctrl+\` is hidden in `View` menu). | Add `RailStudioButton` (`Studio`, `Ctrl+\`) at top of `ActivityRail`, `"⇄ Studio"` pill on `StatusStrip`, and `"⇄ Studio"` button on `ModelArea.Navbar`. | `Verified` |
| **F-11** | `StudioWorkspaceView.Wing.cs:1004,1646`, `MultiModelRigorCouncil.cs:1013`, `CouncilConvergenceCard.cs:354`, `Notebook/*`, `Assistant/*` | AI-surface honesty & Error recovery (`U9`, `U13–U15`) | **4 (Blocker)** | Live smoke test on Maui wave brief (`90 kg`, `700 cm²`, `8–25 kn`): `DeriveDefaultWingSpeeds` treated `[8.0, 16.5, 25.0] kn` as steady VLM cruise points (`8 kn` needs `CL = 1.45` > attached stall limit; `25 kn` hits `Re_root = 1.30e6 > 1.0e6`), `MultiModelRigorCouncil` omitted `RefusalReason` from `"receipts"` facts so `CouncilConvergenceCard` printed generic `"Blocking issue found during cross-check."`, left 3D viewport empty (`"stalled"`), and emitted **zero** explanation or **Best next actions**. Across Studio/Notebook/Guided/Run/Results, AI terminal states lack a consistent `Best next actions` footer. | (1) Bracket steady Tier-2 trim speeds inside the physically trimmable attached-flow & admitted-`Re` window while scoring low-end stall & `V_crit` at full envelope bounds; (2) when genuinely over-constrained, propagate quantitative physics bottleneck into Stage-2 council recovery + compute a **Closest-Feasible (disclosed relaxation)** candidate with 1-click load/re-run so the app never stalls; (3) mount universal `AiNextActionsBar` (`Best next actions`) at every AI endpoint. | `Verified` |
| **F-2** | `StudioWorkspaceView.Wing.cs:912-914`, `StudioWorkspaceView.axaml.cs:226` | State completeness & AI-surface honesty (`U9`, `TQ8`) | **4 (Blocker)** | `/wing` and `/wing council` compile a `WingDesignBrief` / `FoilReq2Document` from user prose, **never updating `activeFoilReq`** (which stays on the 85 kg default race brief), so `Verdict`, `Table`, and `/explain` score the wing against the wrong goals. | Sync compiled `FoilReq2Document` / `WingDesignBrief` into `activeFoilReq` on brief compilation and council promotion. | `Verified` |
| **F-3** | All `.axaml` views (`459/473` controls), `ModelArea.axaml.cs:868`, `CombPlate.axaml.cs:140`, `View3d.cs:115` | Accessibility & Recognition over recall (`U16`, `U6`) | **4 (Blocker)** | `97.04%` of XAML interactive controls lack `ToolTip.Tip`; `RefreshNavbar` and `CombPlate` wipe tooltips to `null` when enabled; 13 keyboard shortcuts (`Ctrl+\`, `Ctrl+K`, `Ctrl+0`, `F`, `C`, `[` / `]`, `Ctrl+Shift+A/E`) are undiscoverable on hover. | Add concise, shortcut-bearing `ToolTip.Tip` / `SetTip` across all interactive controls and preserve base tooltips when enabled (appending disabled reason when disabled). | `Verified` |
| **F-4** | `AnalysisPanel.axaml:113`, `GuidedAssistantSidebar.axaml:135`, `StudioWorkspaceView.axaml:961`, `Setup/*`, `Notebook/*`, `Sweeps/*`, `Run/*`, `Results/*` | Help, Engineering Literacy & Offline Parity (`TQ1`, `U13`) | **3 (Major)** | Engineering explanations are either CLI-only (`/explain`), locked behind BYOK API keys (`Ask about this calculation`, `VerdictAssistantRewriteButton`), or completely absent across Setup, Notebook, CAD channels/section aero, Sweeps/Optimize, Run `MeshGate`/`y+`, and Results field layers. | Build pure-Core `EngineeringExplainCatalog` (~60 topics with `What · Why · How`) + `ExplainFlyoutButton` (`?`) mounted across every workspace, working 100% offline with optional `"Ask AI deeper…"` when BYOK is active. | `Verified` |
| **F-5** | `StudioWorkspaceView.axaml:598`, `Analysis/ComparePane.axaml.cs:19`, `NotebookWorkspaceView.axaml.cs:717` | Quantitative Comparison (`TQ2`, `TQ8`) | **3 (Major)** | Studio `/compare r1 r2` is CLI-only, 2-revision-only, and compares 4 geometric numbers without brief targets; `ComparePane` and `Notebook` lack 3-way `Seed vs Prompt vs CAD` comparison against prompt quantitative goals. | Build `RevisionGoalScorecard` and mount UI revision pickers (`Rev A · Rev B · Rev C`) in Studio `Table`/`Verdict`, `Notebook`, and Area 3 `ComparePane`. | `Verified` |
| **F-6** | `StudioWorkspaceView.axaml:812`, `SetupWorkspaceView.axaml:29`, `AnalysisPanel.axaml:113`, `OptimizeWorkspaceView.axaml:184`, `RunWorkspaceView.axaml:16`, `ResultsWorkspaceView.axaml:225` | Cross-Workspace Flow Continuity | **3 (Major)** | Missing 1-click contextual next-step handoffs: Studio Slice card lacks `Edit 2D Section at η →` / `Fine-tune in CAD →`; Setup lacks `Evaluate in Analysis →`; Analysis lacks `Sweep Polar →` / `Verify in 3D Run →`; Run lacks `Inspect Field Results →`; Results `Accept as draft` lacks `Review Draft in CAD →`. | Add contextual 1-click handoff buttons wired through `ShellHost` deep-link helpers. | `Verified` |
| **F-7** | `Studio/WingCandidatePane.cs:132,179`, `SolverSetup/SolverSetupView.axaml:91,179` | Content & Copy Hygiene (`FR-020`, `LAB-01`) | **3 (Major)** | `WingCandidatePane` `ToolTip.SetTip` leaks internal rule IDs (`K3D-SEC-08`); `SolverSetupView.axaml` uses `LAB-01`-banned `"Recommended"`. | Strip `r.RuleId` from `WingCandidatePane` tooltips (show `r.Title` + prose) and replace `"Recommended"` with `"Suggested"` in `SolverSetupView.axaml`. | `Verified` |
| **F-8** | `Shell/StatusStrip.axaml:14-43` | Visibility of System Status (`TQ9`) | **2 (Minor)** | `StatusStrip` shows solver readiness and units, but omits active revision ordinal (`r{ord}`) and quick Studio toggle in Manual mode. | Add live `r{ord}` revision badge + `"⇄ Studio"` button to `StatusStrip`. | `Verified` |
| **F-9** | `StudioBriefExtractor.cs:109,148`, `StudioWorkspaceView.Wing.cs:915,1004`, `StudioSlashCommandParser.cs` | Domain Input Expressiveness | **2 (Minor)** | `"22 degree Celsius"`, `"weight less than 8kg"`, and `"AR above 8.5 but no more than 11"` miss narrow regex patterns; wide `8..25 kn` velocity ranges need physically trimmable Tier-2 cruise brackets; `/edit` lacks `dihedral moustache`. | Broaden unit/range regexes, clamp multi-point Tier-2 trim bracket while screening `V_min` stall & `V_max` cavitation, and add `/edit dihedral moustache`. | `Verified` |
| **F-10** | `Shell/ShellHost.cs:356` | Discoverability | **1 (Nit)** | `LeftSidebarToggle` tooltip says `"Toggle left side bar"` without `(Ctrl+B)`. | Append `(Ctrl+B)` to `LeftSidebarToggle` tooltip. | `Verified` |

---

## 4. Scorecard by Dimension

| # | Dimension | Verdict | Worst Finding |
|---|---|---|---|
| 1 | Visibility of system status | **Pass-with-fix** | F-8 (`StatusStrip` revision pill) |
| 2 | Match to the real world | **Pass** | Hydrofoil & naval-architecture vocabulary grounded in SI/knots units |
| 3 | User control & freedom | **Block → Fixed in F0** | F-1 (Studio → Manual one-way trap) |
| 4 | Consistency & standards | **Pass-with-fix** | F-2 (`/wing` `activeFoilReq` sync) |
| 5 | Error prevention | **Pass** | Fail-closed geometry certification & `ExploitationGuard` |
| 6 | Recognition over recall | **Block → Fixed in F0/T1–T5** | F-3 (`2.96%` permanent tooltip coverage) |
| 7 | Flexibility & efficiency | **Pass-with-fix** | F-6 (1-click contextual workspace handoffs) |
| 8 | Aesthetic & minimalist design | **Pass** | Compact instrument-panel hierarchy (`TQ1`, `TQ4`) |
| 9 | Error recovery | **Pass** | Single-step `Ctrl+Z` Undo across Studio, CAD, and Council promotions |
| 10 | Help & documentation | **Major → Fixed in F0/T1–T5** | F-4 (Ubiquitous offline `Explain What · Why · How`) |
| 11 | **Archetype fit** | **Pass** | `ParametricWorkbench` (`§G1 + §G2`) fits CAD + CFD inspection |
| 12 | **State completeness** | **Pass-with-fix** | F-2, F-5 (3-way revision scorecard states) |
| 13 | **Token discipline** | **Pass** | `0` findings in `design-lint.py` and `xaml-token-lint.py` |
| 14 | **Accessibility (WCAG 2.2 AA)** | **Pass-with-fix** | F-3 (hover/focus tooltip & shortcut parity; `0` live-region regressions) |
| 15 | **Performance & stability** | **Pass** | `< 50 ms` Studio ⇄ Manual swap; `< 25 ms` 41×101 surface evaluation |
| 16 | **Content & copy** | **Major → Fixed in T1/T5** | F-7 (`WingCandidatePane` `RuleId` tooltip leak & `SolverSetupView` `"Recommended"`) |
| 17 | **Craft** | **Pass** | Crameri scientific colormaps, tabular numerals, defended viewport focal point |
| 18 | **AI-surface honesty** | **Pass** | Explicit consent preview, offline deterministic parity, unverified-3D disclosures |

---

## 5. Generic-Tells Self-Check (DX3) & Motion Inventory (DX19)

| Tell | Present? | Verification / Deliberate Choice |
|---|---|---|
| Default violet/indigo gradient or lone saturated blue | **No** | Instrument slate-teal (`#006c67` / `#88d8c6`) + Crameri `vik`/`batlow` ramps |
| Everything in same-radius, same-shadow cards | **No** | Zero drop shadows; flat hairline-bordered panes around one dominant viewport |
| Three equal stat tiles | **No** | Dense tabular right-aligned property/scorecard rows |
| Uniform spacing (no grouping rhythm) | **No** | `4 px` intra-group vs `12–16 px` inter-pane spacing tokens |
| One or two type sizes, weight doing all the work | **No** | 5-step utilitarian scale + monospace `tnum` numeric channel |
| Lorem / placeholder names / placeholder numbers | **No** | Real Maui wave-foil geometry, Reynolds, `Cp`, and spar deflection metrics |
| Emoji as iconography | **No** | Clean geometric glyphs (`⇄`, `?`, `→`) and vector paths |
| Happy-path-only screens | **No** | All 7 hard states (`default`, `loading`, `empty`, `error`, `partial`, `overflow`, `success`) rendered in `docs/mockups/seamless-workflow-explain.html` |
| Symmetry everywhere with no earned asymmetry | **No** | Asymmetric `Rail + Dominant Viewport + Precision Inspector/Scorecard` split |
| Motion on everything, or none at all | **No** | Micro-transitions only (`120 ms` hover/focus border, `0 ms` deferred dock reveal, deterministic 3D streamline phase); `[data-motion="reduced"]` collapses all transitions |

---

## 6. The Simplifier's Delete-List (L9)

```
delete:  BYOK-only gate on Studio Verdict explain, Analysis "Ask", and Guided Spotlight "Why" (replace gate with instant offline ExplainFlyoutButton + optional "Ask AI deeper…")
yagni:   Separate modal Explain windows or duplicated per-workspace tooltip managers (use one 32px CompactTargetSize ExplainFlyoutButton with Space1 spacing — or 24px inside dense property rows per DESIGN.md:180 — plus native Avalonia ToolTip.Tip)
shrink:  CLI-only `/compare r1 r2` ceremony (expose 3 compact Revision combos directly on the existing Scorecard/Compare header)
native:  Native Avalonia Flyout and ToolTip.Tip (zero custom popup positioning or custom timer code, zero LiveSetting spam)
net: -3 dead-end BYOK lockout barriers removed; +1 shared ExplainFlyoutButton & +1 RevisionGoalScorecard reused across 11 workspaces.
```

---

## 7. Ranked Repair Plan (Mapped to Disjoint Coordination Tracks)

**Must fix first (Foundation & Blockers)**
1. **`Track F0`** — `EngineeringExplainCatalog` (~60 `What · Why · How` topics), `RevisionGoalScorecard`, `ExplainFlyoutButton`, `ActivityRail` `RailStudioButton` (`Ctrl+\`), `StatusStrip` `r{ord}` + `"⇄ Studio"` pill, `ShellHost` deep-link helpers, and all 14 Shell/Rail tooltips (`F-1`, `F-3`, `F-4`, `F-5`, `F-8`, `F-10`).
2. **`Track T1`** — Sync `/wing` & `/wing council` brief goals to `activeFoilReq`, add 3-way Revision-vs-Goal UI pickers in Studio `Table`/`Verdict`, add `Fine-tune in CAD →` & `Edit 2D Section at η →` slice handoffs, fix `WingCandidatePane` `FR-020` tooltip leak, add `/edit dihedral moustache` & brief-extractor regex polish, mount `ExplainFlyoutButton`, and add all 49+ Studio tooltips (`F-2`, `F-3`, `F-4`, `F-5`, `F-6`, `F-7`, `F-9`).
3. **`Track T2`** — Add `"⇄ Studio (Ctrl+\)"` & `"Quick Analysis (Ctrl+Shift+A)"` on `ModelArea.Navbar` + `"Evaluate Section →"` on `SectionEditorView`, fix `ModelArea` & `CombPlate` tooltip-wiping bugs, mount planform/comb/2D-section `ExplainFlyoutButton`, and add all 79+ XAML + `View3d` + `PointContextMenu` tooltips (`F-1`, `F-3`, `F-4`, `F-6`).

**Should fix in parallel wave (Majors)**
4. **`Track T3`** — Setup & AI Notebook handoffs (`Evaluate in Analysis →`, `Open in Studio →`), 3-way Revision-vs-Goal pickers, physics/tab `ExplainFlyoutButton`, and all 60 tooltips (`F-3`, `F-4`, `F-5`, `F-6`).
5. **`Track T4`** — Area 3 `ComparePane` 3-way Revision-vs-Brief-Goal upgrade, `Sweep Polar →` & `Verify in 3D Run →` handoffs across Analysis & Sweeps/Optimize, offline `ExplainFlyoutButton`, and all 87 tooltips (`F-3`, `F-4`, `F-5`, `F-6`).
6. **`Track T5`** — Area 5 `Run` (`Inspect Field Results →`), Area 6 `Results` (`Review Draft in CAD →`, `Compare in Studio →`), `SolverSetupView` `"Suggested"` `LAB-01` fix, offline `ExplainFlyoutButton` on `MeshGate`/`y+`/field layers, and all 177 tooltips (`F-3`, `F-4`, `F-6`, `F-7`).

**Worth doing in parallel showcase track**
7. **`Track T6`** — Automated off-screen `1920×1080 @ 30fps` narrated teaser-video vignette director (`--record-vignettes`) capturing all 5 sub-1-minute Maui wave-foil clips end to end.

> **Do this one first:** Execute **`Track F0`** on the integration spine so `RailStudioButton`, `ShellHost` deep-link navigation, `EngineeringExplainCatalog`, `RevisionGoalScorecard`, and `ExplainFlyoutButton` are compiled and tested once before fanning out `T1..T6` with zero file overlap.

---

## 8. Native Client UI Proof Pack Summary (`UI-T4`) & Residual Risk

- **Medium Declaration:** `native-desktop` · Platform: `Windows x64 & Windows ARM64` · Framework: `.NET 10 + Avalonia` · Accessibility API: `Windows UI Automation (UIA)` · HIG Source: `DESIGN.md` + Windows Desktop / VS Code / Onshape workbench conventions.
- **Native Verification Matrix:**
  - *Token & Theme Floor:* `xaml-token-lint.py` + `TokenDisciplineTests.cs` across `Light`, `Dark`, and `HighContrast`.
  - *Out-of-Process Screen-Reader Tree:* `LiveRegionUiaTests.cs` + `UiaCurrentStateTests.cs` (`tools/check-live-regions.py` enforces `0` unverified `LiveSetting` uses).
  - *DPI & Scaling:* `150%` primary Windows scaling + `PropTextScale` `1.0×..2.0×` verified in `Desktop.Tests`.
  - *Residual Risk:* `ui-craft-gate.py` (`impeccable`) lacks an upstream `windows-arm64` binary (`Flagged`), mitigated by `xaml-token-lint.py`, `TokenDisciplineTests.cs`, `check-copy-ids.py`, and in-artifact WCAG contrast checks; code-signing / SmartScreen remains an open release-packaging gate outside offline milestone v1.

---

## 9. Defect Classes Identified for Prevention (CI1)

| Class ID | Shape | Control Added | Status |
|---|---|---|---|
| `ENABLED-STATE-WIPES-BASE-TOOLTIP` | Calling `ToolTip.SetTip(btn, isDisabled ? reason : null)` erases base shortcut/purpose tooltips whenever the control is enabled (`ModelArea.axaml.cs:868`, `CombPlate.axaml.cs:140`). | Preserve base purpose + shortcut tooltip when enabled and append disabled reason when disabled; assert non-empty `ToolTip.GetTip` on enabled navbar/comb controls in `Desktop.Tests`. | Planned in `T2` → Controlled at join |
| `SUBWORKFLOW-BRIEF-OMITS-ACTIVE-GOAL-STATE` | A sub-command (`/wing` / `/wing council`) compiles a domain brief locally without updating the workspace's active requirement state (`activeFoilReq`), causing downstream Verdict/Explain views to score against stale defaults. | Sync compiled `WingDesignBrief` / `FoilReq2Document` into `activeFoilReq` and assert prompt-specific targets appear in Studio `Verdict`/`Scorecard` tests. | Planned in `T1` → Controlled at join |
