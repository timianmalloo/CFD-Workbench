---
id: mockup-guided-ai-assistant
title: "Integrated Guided AI Assistant & Conversational CAD — interactive HTML review mockup"
type: doc
status: proposed
owner: "@timianmalloo"
phase: ui-design — interactive HTML review mockup (explore & iterate before native Avalonia build)
tags: [mockup, ai, assistant, guided, tooltips, qa, cad-edit, conversational-cad, ux, ui]
links:
  - { to: spec-guided-ai-assistant, rel: documents }
  - { to: ui-review-guided-ai-assistant, rel: relates-to }
  - { to: design-language, rel: depends-on }
  - { to: design-byok-assistants, rel: relates-to }
  - { to: spec-rounded-wing-tips, rel: relates-to }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
review-by: "2027-02-28"
summary: >-
  Self-contained, dependency-free, theme-aware interactive HTML mockup (docs/mockups/guided-ai-assistant.html)
  for CFD-Workbench's Integrated Guided AI Assistant & Conversational CAD Edit Experience inside Area 2 CAD.
  Exercises all 8 hard states (Guide next actions, Contextual Tooltips, Grounded Q&A, Conversational CAD Edit
  live morph preview, No API Key AI-01 offline, Base Revision Drift COPY-904, Refused Tip Radius COPY-938 with
  1-click feasible repair, and Withheld AI-03/LAB-01) across Light/Dark/High-Contrast themes, 4 viewport presets
  (1440x900, 1280x800, 1024x700, 640x900), Reduced Motion, and all 4 canonical conversational CAD prompts with
  live SVG planform & 2D foil section overlays, Before->After property diffs, AI-04 payload inspection, and 1-step Undo.
---

# Integrated Guided AI Assistant & Conversational CAD — Interactive Review Mockup

Open [`guided-ai-assistant.html`](guided-ai-assistant.html) directly over `file://` in any browser (zero build step, zero external network requests). Deep-link any state, theme, or viewport via query strings such as `?state=tooltip-coach&theme=light`.

## What to explore and verify here

1. **Area 2 CAD + Collapsible Guided AI Sidebar (`Guide · Ask · Edit Wing`):** Unified left `ActivityRail` (Ruling 277), dominant center graphite (`#17272c`) Planform + 2D Foil Section viewport, live Wing Summary bar, and collapsible right Guided AI Assistant Sidebar.
2. **Deterministic Next Actions & Contextual Tooltips (`States 1 & 2`):** Inspect the Tier-0 **`Priority next steps`** checklist (`0 LLM tokens`), click **`Spotlight tooltip`** or any canvas pin (`1 · Tip`, `2 · AR / Sweep`, `3 · Profile`) to open the non-occluding Contextual Tooltip Card with **`Do with AI`**, **`Ask AI why`**, **`Open manually`**, and `Escape` dismissal.
3. **Grounded Q&A Helper (`State 3`):** Ask questions grounded in live revision metrics and `KnowledgeCorpus` citations (`AI-03` numeral verification + `A5.1`/`A5.4` honesty disclosures).
4. **Conversational CAD Edit Dialog (`State 4`):** Click any of the 4 canonical user prompt chips — or type custom prompts like *"make the top rounder"* or *"tip radius 95mm"* — and observe:
   - **Typed CAD operations** (`0` raw LLM coordinates),
   - **Live SVG geometry morph overlay** (dashed accepted baseline vs solid proposed outline + 2D section camber contour),
   - **Inline Hold Policy toggle** on *"Make the AR 10"* (`Hold Span` / `Hold Area` / `Hold Root Chord`) updating geometry & diff at 0 extra tokens,
   - **Before → After Property Sheet Diff** (`Stated` / `Derived` / `Preserved`),
   - **`Inspect Payload (AI-04)`** modal with live UTF-8 byte count and `<<<CFDW_QUOTED_DATA` fencing,
   - **Atomic `Apply Change (1 Undo)`** advancing `r4 → r5` and **`Undo Last AI Edit`** restoring exact `r4`.
5. **Hard States (`States 5–8`):** Verify `No API Key (AI-01)`, `Base Revision Drift (COPY-904)` with `Refresh preview`, `Refused Tip Radius (COPY-938)` with 1-click **`Use 46.8 mm feasible bound`** repair, and `Withheld (AI-03 / LAB-01)`.

## Review harness controls

| Control | Options | Purpose |
|---|---|---|
| **State** | `guided-idle` · `tooltip-coach` · `qa-grounded` · `cad-edit-preview` · `no-key` · `base-drift` · `refused-floor` · `withheld-lab01` | Exercises all 8 happy, alternate, offline, drift, refusal, and withheld states (`DX9`, `U9`) |
| **Viewport** | `Desktop 1440×900` · `Laptop 1280×800` · `Compact 1024×700` · `Reflow 640×900` | Verifies zero horizontal overflow across desktop and stacked narrow reflow |
| **Theme** | `Dark` · `Light` · `High-Contrast` | 100% `DESIGN.md` tokens; invariant graphite `#17272c` viewport across Light & Dark |
| **Persona** | `Hydrofoil CAD Designer` · `Guided Returning Shaper` · `Keyboard-Only Reviewer` | Supports persona-oriented walkthroughs |
| **Motion** | `Motion: Full` / `Motion: Reduced` | Collapses all transitions to `0 ms` (`U10`, `DX19`) |
| **Audit pill** | Click to expand | Live mechanical WCAG 2.2 AA contrast ratios across 16 rendered token pairs (`DX11`) |
