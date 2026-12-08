---
id: review-ui-as-built-workbench-r3
title: "UI design review (Round 3): as-built CFD-Workbench desktop at 6dbc35bb - UX and ergonomics"
type: doc
status: in-review
owner: "@timianmalloo"
phase: ui-design
tags: [ui-design, review, avalonia, desktop, ergonomics, accessibility, ai-notebook, trackpad]
links:
  - { to: review-ui-as-built-workbench-r2, rel: refines }
  - { to: design-language, rel: relates-to }
  - { to: spec-cfd-workbench-v1, rel: relates-to }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: forensic-review-rev1, rel: relates-to }
review-by: "2027-01-08"
summary: >-
  Round 3 /ui-design review-mode critique of the as-built Avalonia desktop at main 6dbc35bb, run as one lens of
  forensic review rev1. Overall 2.5 of 4, CONDITIONAL BLOCK under U16: the current rail area and notebook phase are
  shown by colour only. It records measurements, 18 rubric findings and a scorecard, and re-checks Round 2 items. The
  highest-leverage change is 2D trackpad parity (FR-019); the largest felt gain is the free-drag frame (FR-012).
---

# UI design review, Round 3: as-built desktop at `6dbc35bb`

**Mode:** review. **Overall: 2.5 of 4, CONDITIONAL BLOCK** (finding 1 under U16).

Backlog ids (FR-###) point to [`docs/backlog/forensic-review-rev1.md`](../backlog/forensic-review-rev1.md).

## 1. Triggered standards

| trigger | fires? | why |
|---|---|---|
| UI-T1 expert/quantitative | yes | CAD, analysis, polars and notebook metrics (TQ1-TQ12, catalog §G) |
| UI-T2 generated assets | no | The client contains no generated imagery or motion (`Assets/` holds the app icon only) |
| UI-T3 fronts a model | yes | BYOK assistants and the AI-guided notebook (HAX, Shape-of-AI, wrong-answer states) |
| UI-T4 native client | yes | Avalonia 11.3 on Windows and macOS. An HTML result cannot clear native PASS. |

The floor applies: U1-U20, DX1-DX25, CD1-CD20. **The WCAG 2.2 AA obligation was adopted in the spec**, so an accessibility finding at severity 3 or above is a Blocker.

## 2. Measurements (before diagnosis)

- **`ui-craft-gate.py`:**
  - Desktop source: exit 2, "nothing scanned". Correct, because the detector cannot read `.axaml`.
  - Mockup: exit 2, no checksum for the Windows ARM64 engine. **Not run (CD9).** A clean report would have been a false pass.
- **`design-lint.py DESIGN.md --strict`:** clean. `xaml-token-lint`: clean, **but** it misses 72 numeric Spacing, Margin and Padding literals (34 in `ExportDialog.axaml`).
- **Surface size:**
  - 35 `.axaml` files.
  - Interactive controls per surface: Notebook 29, ModelArea 29, Setup 27, Results 26, Optimize 26, Export 24, SolverSetup 22.
  - Rail: 10 items, against spec B1's 6 areas plus Export, Checks and Settings.
- **Type:** CaptionSize 137 uses; PropTitleSize 32; base sizes 11, 12, 13 and 14 px.
- **Style literals in C#:** `Brushes.*` 141 (128 at R2), `new Thickness(n)` 41. In AXAML: 0 hex colours, 0 `FontSize` literals.
- **Contrast:**
  - Text passes everywhere (Muted/Surface 6.15, Dark Muted 7.83).
  - Non-text: Line/Surface **1.49:1** light, **2.11:1** dark; ControlLine 3.43; Selection/Surface 1.18.
  - Viewport: Station vs Foil **1.14:1**.
- **Felt performance** (from proofs):
  - Free drag p95 84-100 ms, about 11 fps.
  - Held drag p95 15-20 ms.
  - Section release 56-61 ms; drain 53 ms.

## 3. Rubric findings (structure, then states, then accessibility, then craft)

| # | location | dimension | severity | finding | fix | conf | FR |
|---|---|---|---|---|---|---|---|
| 1 | ActivityRail.axaml:13-98; NotebookWorkspaceView.axaml:38-49 | Accessibility (WCAG 4.1.2, 1.3.1) | **Blocker** | Current area and phase shown only by the `.active` fill; the rail is plain Buttons with no selection pattern or ItemStatus | ListBox/TabStrip with selection, or `ItemStatus="Current"` | Verified (source) | FR-004 |
| 2 | free drag, plan view | Felt performance | Major | p95 about 88 ms; about 40 ms of pane broadcast not measured by part | Per-part probe, then idle off-surface panes during the gesture | Verified (proofs) | FR-012 |
| 3 | PlanCanvas.cs:857-862, ElevationView.cs:1121-1126, SectionCanvas.cs:97-103 | macOS ergonomics | Major | Every wheel event zooms in 2D; no trackpad pan or pinch; horizontal scroll ignored. View3d already handles all three | Reuse `IsTrackpadPan` and the Magnify handler | Verified | FR-019 |
| 4 | NotebookCopy.cs:30,69,74; AssistantCopy.cs:78; StartView.axaml:57; OptimizeWorkspaceView.axaml:178 | Copy (DX21) | Major | Internal ids and jargon shown to users; class R2-15 recurred | Plain words; a whole-assembly lint | Verified | FR-020 |
| 5 | NotebookWorkspaceView.axaml.cs:1370-1379 | Quantities (TQ7), truth | Major | Takeoff and V_crit hard-coded in kn; silent substitute values | `Labels.Speed`; "No takeoff point" | Verified | FR-021 |
| 6 | ShellHost.cs:1513-1533; Styles.axaml:454 | Scaling | Major | Text size misses CaptionSize, BodySize and HeadingSize | Dynamic tokens in `ShellScaledTokens` | Verified (code) | FR-022 |
| 7 | PropertiesPane.axaml.cs:26-31 | Precision input (TQ6) | Major | Field ↑/↓ nudge off everywhere | Screen-reader check, then enable or rule out | Verified | FR-026 |
| 8 | Styles.axaml:432 | Accessibility (1.4.11) | Major → Blocker if confirmed | TextBox border 1.49:1 | ControlLineBrush (3.43:1) | Inferred | FR-005 |
| 9 | App.axaml.cs:44; CommandTable.cs:113 | macOS HIG, learnability | Major | No "Settings… ⌘,", no Help menu, no shortcut sheet | Add them; generate the sheet from CommandTable | Verified | FR-023 |
| 10 | spec B1; SetupWorkspaceView.axaml:16 | IA | Major | Notebook absent from the v1 IA; Checks is a Setup sub-tab | Update B1; Checks on the rail foot | Verified | FR-024 |
| 11 | ExportDialog.axaml (34), ModelArea (9), StartView (6) | Tokens (U3) | Major | Spacing literals the linter cannot see | Space tokens; extend the linter | Verified | FR-025 |
| 12 | section release | Felt performance | Minor | 56-61 ms hitch at mouse-up (about 3 frames) | Continue the deferral work | Verified | FR-013 |
| 13 | spec A8, DESIGN.md §8, A7, 50 ms release | Consistency | Minor | One interaction budget, four definitions | One source of record | Verified | FR-036 |
| 14 | ModelArea.axaml:44-73 | Stability (DX20) | Minor | Bands stack above the viewport and push it down | Overlay or reserved row | Inferred | FR-047 |
| 15 | PlanCanvas / CurvePointLayer | Precision | Minor | No selection cycling for coincident points | Cycle on a repeated click | Verified | FR-026 |
| 16 | native menu | Visibility of status | Minor | "Undo" is never "Undo Move point" | Name the top entry | Inferred | FR-023 |
| 17 | CommandTable.cs:105-111,119,194 | Keyboard | Minor | No area chords; Ctrl+Alt chords on Windows collide with AltGr | Area chords; no Ctrl+Alt | Verified (map); collision Flagged | FR-023 |
| 18 | ModelArea FoilSource; notebook status | Copy | Nit | "Accepted source bytes", "Solver: Local C#", "BYOK: Checking…" | User words | Verified | FR-047 |

**Strengths verified in source:**
- The 3-step canvas nudge (PlanCanvas.cs:897-1008).
- `[ ]` walks points, Space selects, Shift+F10 opens the point menu.
- Esc cancels with no undo step.
- Typed unit expressions (PropertiesView.cs:385-406).
- On macOS, Ctrl-click acts as a right-click.
- The F6 ring includes the rail.
- The title shows a dirty marker.
- The notebook has every hard state: no key, empty with starter briefs, simulating with Cancel, refused, withheld with Repair, stale.
- **None of the generic-AI-look tells appear** (DX3).

## 4. Scorecard (0-4)

| dimension | score | driver |
|---|---|---|
| Archetype fit | 3.5 | G1 shell and G3 notebook fit the task; the notebook is missing from the parent IA |
| IA and navigation | 2.5 | #10, #17 |
| Flows | 3 | Goals reachable; precision gaps #7, #15 |
| State completeness | 3.5 | Notebook and CAD bands complete |
| Accessibility | 2 | #1 Blocker, #8; no live screen-reader trace |
| Token discipline | 2.5 | #11; `Brushes.*` grew |
| Copy | 2 | #4, #18 (a recurring class) |
| Quantitative craft | 2.5 | #5, #7 |
| Felt performance | 1.5 | #2, #12 |
| macOS ergonomics | 2 | #3, #9 |
| **Overall** | **2.5, CONDITIONAL BLOCK** | #1 under U16 |

## 5. Round 2 items re-checked

- **Closed:** R2-04 (navbar), R2-14 (rail in the F6 ring), R2-20 (`view.cad`), F-20 (the ⌃⌘F guard), F-22 (dirty marker), F-25 (SectionCanvas Delete and zoom), F-31 (legacy section XAML gone).
- **Partly closed or regressed:** R2-21 (#6), R2-15 (#4), R2-19 (#5), R2-28 (`Brushes.*` 128 → 141), F-39 (nudge still gated).
- **Not re-checked this run:** R2-01..03, 05..13, 16..18, 22..27, 29..31, and the rest of F-01..F-46. Their closures rest on the R2 ledger.

## 6. Ranked plan

- **Must fix:** #1 (FR-004); #8 after a render confirms it (FR-005).
- **Highest leverage for the effort:** #3, 2D trackpad parity (FR-019). It reuses an existing helper in 3 files and fixes the main input device of every MacBook in the editing views.
- **Largest felt gain:** #2, the free-drag frame (FR-012).
- **Then:**
  1. #4 (FR-020)
  2. #5 (FR-021)
  3. #6 (FR-022)
  4. #9 (FR-023)
  5. #10 (FR-024)
  6. #11 (FR-025)

## 7. Ergonomics opportunities for the next waves

1. A 60 fps drag, gated by a budget for each part of the broadcast, not only by p95.
2. One navigation model across views: pinch and two-finger pan everywhere, plus Rhino, Fusion and Onshape presets, as the spec's Settings promises.
3. A precision ladder: the field nudge, a 10 mm step, and a ruling on which modifier means "fine".
4. Selection cycling for coincident points.
5. Discoverability: a shortcuts sheet, Help and area chords.
6. A named undo and a short visible history.
7. Checks as a rail-foot drawer with its open count.

## 8. Residual risk

- No live screen-reader, macOS display or Narrator pass.
- The craft detector cannot run on Windows ARM64.
- Performance figures come from committed proofs, not a run in this session.
- 24 R2 rows not re-checked.
