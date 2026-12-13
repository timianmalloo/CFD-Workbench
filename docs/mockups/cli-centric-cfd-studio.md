---
id: mockup-cli-centric-cfd-studio
title: "CFD Studio — sparse industrial CLI + side-pane interactive HTML mockup"
type: doc
status: proposed
owner: "@timianmalloo"
phase: ui-design — create/elevate interactive HTML mockup (economical industrial design)
tags: [mockup, ui-design, studio, cli-shell, tooltips, toolbars, side-pane, openfoam, flow-studio, ux, ui]
links:
  - { to: spec-cli-centric-cfd-studio, rel: documents }
  - { to: ui-review-cli-centric-cfd-studio, rel: relates-to }
  - { to: design-language, rel: depends-on }
  - { to: proposal-cli-centric-cfd-experience, rel: refines }
review-by: "2027-06-12"
summary: >-
  Self-contained, dependency-free interactive HTML mockup (docs/mockups/cli-centric-cfd-studio.html)
  for CFD-Workbench's primary CFD Studio workspace. Embodies sparse, Apple/Rams-inspired industrial
  design: one continuous borderless CLI stream with collapsible 1-line receipts and anchored slash
  command bar, one 44 px precision toolbar with Studio <-> Manual Workbench toggle, keyboard- and
  hover-accessible contextual tooltips, and one spacious single-focus graphite side pane rendering
  3D Foil, Polars, live OpenFOAM streaming, and ParaView-free Flow Diagnostics across 9 states and
  3 DESIGN.md themes.
---

# CFD Studio — Interactive Industrial-Design Mockup

Open [`cli-centric-cfd-studio.html`](cli-centric-cfd-studio.html) directly over `file://` in any browser (zero build step, zero external requests). Governing spec: [`../specs/cli-centric-cfd-studio.md`](../specs/cli-centric-cfd-studio.md) · UI review & direction brief: [`../reviews/ui-cli-centric-cfd-studio.md`](../reviews/ui-cli-centric-cfd-studio.md).

## What changed vs. the exploratory prototype

1. **Continuous planes instead of nested text boxes (`DX13`):** The left CLI thread has **zero bordered chat cards** — user commands, calm typographic responses, and collapsible 1-line monospace receipts (`▸ Local hydro + 1D beam · L/D 25.4 · V_crit 28.3 kn · Flex 1.03%`) breathe on one quiet plane.
2. **One `44 px` Precision Toolbar + `Studio ⇄ Manual Workbench` toggle:** Minimal summary status pill, Undo/Redo, and a 1-click toggle into the complementary 7-area **Manual Workbench** (make a manual B-spline/corner tweak there and switch back to see the 1-line receipt in the Studio CLI stream).
3. **Contextual Tooltips (hover + keyboard `:focus-visible`, `Escape` dismissible):** Provenance, equations, `h/c < 5` free-surface notes, and sizing-only beam boundaries live inside crisp on-demand tooltips instead of cluttering the screen with permanent warning boxes, and all user-facing copy is 100% free of internal requirement IDs (`FR-020`) and marketing superlatives (`LAB-01`).
4. **Spacious Single-Focus 3D Side Pane with Multi-View Presets, Free Perspective Orbit & Direct 3D Slice Dragging:** One full-height `#17272c` scientific canvas with a floating lens pill (`Foil · Polars · Sim · Flow · Verdict`), a compact 5-preset camera bar (`Iso · Top · Side · Front · Back`, keys `1–5`), full 3D perspective orbit (`pointer drag` on empty space/wing, `wheel`/`+`/`-` zoom, and keyboard `Arrow` keys), an interactive on-plane **`⇄ Slice η` 3D drag handle** that slides the 3D cutting plane smoothly from port tip (`−0.96`) to starboard tip (`+0.96`) in any camera view (synced 1:1 with the floating `Section Slice` slider + `Root/Peak/Tip` pills, the bottom `Slice η` `[`/`]` scrubber, and `/slice <η>`), 3D counter-rotating helical `Q` tip-vortex ribbons, 3D `2g` deflected wing envelope (`Foil` lens), and 3D-projected clickable causality pins (`1`, `2`).
5. **Structured 3-Part AI Assessment Narrative (Intent → Qualitative & Quantitative Fit/Gap → Proposed Next Actions):** Both the CLI stream and the `Verdict` lens present a cohesive narrative covering (a) **Design Intent**, (b) **How the Candidate Performs** qualitatively on the water and quantitatively across local and 3D OpenFOAM tiers (explicitly calling out both met goals and unmet/tight gaps such as outer-tip wall-shear reversal `Cf,x = −0.0014` and `+0.1 kn` takeoff gap), and (c) **Proposed Next Actions (Ranked)** with quantified trade-offs and 1-click `/edit` or `/solve` staging.
6. **9-State Review Harness + In-Artifact WCAG AA & Copy Audit (`DC-200`):** Switch all 9 states (including `empty`, `offline`, `refused-or-withheld`, `streaming`, `flow-ready`, and `overflow`), 3 viewports (`1440`, `1280`, `1024`), 3 themes (`Dark`, `Light`, `High-Contrast`), and `Reduced Motion`.
