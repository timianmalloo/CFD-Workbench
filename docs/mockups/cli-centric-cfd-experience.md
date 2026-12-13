---
id: mockup-cli-centric-cfd-experience
title: "Streamlined CLI-Centric CFD Experience — interactive HTML prototype & architecture review"
type: doc
status: proposed
owner: "@timianmalloo"
phase: proposal — /create-proposal interactive prototype (exploratory, not an accepted specification)
tags: [mockup, proposal, cli-shell, grill-me, openfoam, visualization, stiffness, cad, ux, ui]
links:
  - { to: proposal-cli-centric-cfd-experience, rel: documents }
  - { to: design-language, rel: depends-on }
  - { to: kb-hw-visualization, rel: relates-to }
  - { to: spec-ai-guided-design-notebook, rel: relates-to }
  - { to: spec-guided-ai-assistant, rel: relates-to }
review-by: "2027-06-12"
summary: >-
  Self-contained, zero-dependency, theme-aware interactive HTML prototype
  (docs/mockups/cli-centric-cfd-experience.html) paired with the exploratory CLI-centric CFD
  experience proposal. Demonstrates all 5 workflow stages (FoilReq 2.0 stiffness+wave grilling,
  bidirectional CLI/CAD Precision foil editing, SimReq 1.0 plain-English OpenFOAM grilling, live
  streaming OpenFOAM convergence, and an interactive Flow Visualization Studio with Cp/cavitation,
  streamlines, wall-shear separation, Q-criterion vortex core, span slice scrubber, synced polars,
  and Table Twin) plus an Architecture, Primitives, Proof Gates, and Evolution Blueprint tab.
---

# Streamlined CLI-Centric CFD Experience — Interactive Prototype

> **Exploratory Prototype — Not an Accepted Specification.**

Open [`cli-centric-cfd-experience.html`](cli-centric-cfd-experience.html) directly over `file://` in any browser (zero build step, zero external CDN or network requests). Companion narrative: [`../proposals/cli-centric-cfd-experience.md`](../proposals/cli-centric-cfd-experience.md) ([HTML view](../proposals/cli-centric-cfd-experience.html)).

## What to review interactively

1. **View 1 — Interactive CFD Shell Prototype (5 Live Stages):**
   - **Stage 1 (`1. Intent`):** See the wave-foil + stiffness brief decomposed into `FoilReq 2.0`, answer the interactive serial `grill-me` card (resolving the `9.0%` woven vs `11.2%` UD carbon stiffness tension), and watch proof gate `P1` clear.
   - **Stage 2 (`2. Foil`):** Toggle **1-Click CAD Precision Mode** right inside the live canvas OR run `/edit` commands / quick chips in the CLI shell — watch **both** mutate the exact same foil model (`SurfaceHash`, span/AR/root `t/c`/tip corner radius), updating the planform, CST section, local polars, `25 kn` cavitation margin, and **Tier-0 Stiffness Sizing** (`EI` & cantilever deflection %, explicitly labelled sizing-only) in real time with 1-step **Undo**.
   - **Stage 3 (`3. Sim Spec`):** Answer plain-English OpenFOAM riding-condition grilling questions and inspect the deterministically compiled `SimReq 1.0` + `TypedCaseModel` (WSL2 OpenFOAM v2512, Gmsh/Structured, `k-ω SST`, `y+ ≤ 1`, M4 lint, `COMMIT-05` Run Consent gate).
   - **Stage 4 (`4. Solve`):** Watch live streaming OpenFOAM execution (play/pause/step) with streaming residual curves, `Cl`/`Cd` settling band, discrete `y+` bands, and progressive surface `Cp` snapshots.
   - **Stage 5 (`5. Flow & Verdict`):** Explore the **Flow Visualization Studio** — toggle **Surface `Cp` (`vik`) + Isolines**, **Steady RK4 Streamlines** (labelled steady-field, not transient), **`τ_w` Oil-Flow Separation Lines**, **`σ(25 kn)` Cavitation Pocket**, and **`Q` Vortex Core**, scrub the **Spanwise Slice (`η = 0.00..1.00`)**, switch to the **Synced Polars & Stiffness Dashboard** or **Linked Table Twin**, and review the `AI-03`-grounded Verdict + next-action chips.
2. **View 2 — Proposal Visual Blueprint (Workflow · Primitives · Proof Gates · Alternatives · Evolution):**
   - Visual executive walkthrough of the designer loop, existing-vs-new core primitives map, 5-gate proof & eval architecture, 3 architectural options comparison (Option A vs B vs C), and phased 5-wave evolution roadmap from today's CFD-Workbench.

## Review harness controls

- **Theme:** `Dark` · `Light` · `High-Contrast` (100% `DESIGN.md` tokens; graphite `#17272c` scientific viewport across Light & Dark).
- **Reduced Motion:** Collapses transitions and pauses streamline/live-solve animations (`U10`, `DX19`).
- **Offline (`AI-01`) Mode Toggle:** Verifies honest offline manual operation with zero network calls and direct CAD/manual slash-command usability.
