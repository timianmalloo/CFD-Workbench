---
id: mockup-seamless-workflow-explain
title: "CFD-Workbench — Seamless Workflow, Discoverable Tooltips & Ubiquitous Explain Mockup"
type: design
status: in-review
owner: "@neon-wave5-ux-vignettes-20261225"
phase: ui-design
tags: [mockup, ux, studio, cad, explain, tooltips, discoverability, scorecard]
links:
  - { to: design-language, rel: depends-on }
  - { to: spec-cfd-workbench-v1, rel: implements }
  - { to: spec-cli-centric-cfd-studio, rel: implements }
  - { to: ui-review-seamless-workflow-explain, rel: tested-by }
review-by: "2027-03-25"
summary: >-
  Self-contained interactive mockup and review harness demonstrating seamless bi-directional
  transitions between CFD Studio, precision 4-view CAD/2D Section, and physics analysis,
  100% shortcut-bearing tooltip coverage, ubiquitous offline-first Explain (What · Why · How)
  popovers, and the 3-way Revision-vs-Prompt-Goal Scorecard across all hard states and themes.
---

# CFD-Workbench — Seamless Workflow, Discoverable Tooltips & Ubiquitous Explain

Open [`seamless-workflow-explain.html`](seamless-workflow-explain.html) over `file://`. The review harness switches persona (`Foil Designer` / `Reviewer`), viewport (`mobile` / `tablet` / `desktop` / `wide`), state (`default` / `loading` / `empty` / `error` / `partial` / `overflow` / `success`), theme (`light` / `dark` / `high-contrast`), density (`comfortable` / `compact`), BYOK AI availability (`configured` / `offline only`), and reduced motion, while computing WCAG 2.2 AA contrast ratios and `44×44` target sizes live.

- **Bi-Directional Workflow Handoffs:** Permanent `Studio (Ctrl+\)` entry at the top of `ActivityRail`, `⇄ CFD Studio` and `Quick Analysis (Ctrl+Shift+A)` buttons on CAD/Manual workspace headers, `Edit 2D Section (η)` deep links from Studio's 3D slice card, and `r{ord}` live revision-lineage pill in `StatusStrip`.
- **Ubiquitous Offline-First `Explain (What · Why · How)`:** Clickable `?` explainers on planform channels (moustache dihedral, sweep, taper, washout, comb `κ`), 2D section aerodynamics (`-Cp_min` vs `σ`, pressure-recovery ramp, `t/c` vs `(t/c)³` carbon spar stiffness), and solver metrics — working 100% offline with an optional `Ask AI deeper…` button when BYOK is active.
- **3-Way Revision-vs-Prompt-Goal Scorecard:** Side-by-side comparison of `r1` (Council Seed), `r2` (Prompt Edit), and `r3` (CAD Edit) evaluated directly against every quantitative goal extracted from the designer's riding prompt.

Review record: [`docs/reviews/ui-seamless-workflow-explain.md`](../reviews/ui-seamless-workflow-explain.md).
