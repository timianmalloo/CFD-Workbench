---
id: guide-cfd-studio-v2-testing-walkthrough
title: "Testing & Interactive Walkthrough Guide — CFD Studio v2"
type: doc
status: accepted
owner: "@timianmalloo"
tags: [studio, guide, walkthrough, testing, openfoam, skia3d, cli]
links:
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: architecture-cfd-studio, rel: relates-to }
  - { to: coordination-cfd-studio-v2, rel: relates-to }
  - { to: adr-0015-studio-primary-shell-and-durable-envelope, rel: relates-to }
  - { to: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, rel: relates-to }
  - { to: adr-0017-tier1-coupled-composite-beam-stiffness-sizing, rel: relates-to }
review-by: "2027-06-12"
summary: >-
  Step-by-step interactive testing guide and verification walkthrough for CFD Studio v2 on the
  studio/v2-cli-centric branch, covering Release build and launch, Stage 1 FoilReq 2.0 grilling,
  slash-command seeding and edits, 5-preset + free-orbit 3D flow viewport, direct on-plane 3D
  section-slice dragging, sub-5 ms Ctrl+\ Manual Workbench round-trips, Stage 2 SimReq 1.0 CFD
  setup, 3-part Verdict narratives, headless CLI verbs, and automated harness suites.
review-suggested:
  - { by: adr-0016-paraview-free-wsl2-flow-and-skia-3d-viewport, on: 2026-12-29, reason: "Amendment 1: the type allowlist and the surface write cadence follow Ruling 363 and cfd-studio section 9." }
---

# CFD Studio v2 — Testing & Walkthrough Guide

Open the interactive HTML walkthrough surface directly in your browser: [`cfd-studio-v2-testing-walkthrough.html`](cfd-studio-v2-testing-walkthrough.html).

## Quick Start (from the `studio/v2-cli-centric` worktree root)

1. **Build Release:**
   ```bash
   dotnet build CFDWorkbench.slnx -c Release
   ```
2. **Launch CFD Studio Desktop:**
   ```powershell
   .\src\CfdWorkbench.Desktop\bin\Release\net10.0\CfdWorkbench.Desktop.exe
   ```
3. **Run the Fast Studio Automated Suites:**
   ```powershell
   .\tests\CfdWorkbench.Desktop.Tests\bin\Release\net10.0\CfdWorkbench.Desktop.Tests.exe --harness --studio-desktop
   .\tests\CfdWorkbench.Desktop.Tests\bin\Release\net10.0\CfdWorkbench.Desktop.Tests.exe --harness --studio-viewport
   .\tests\CfdWorkbench.Core.Tests\bin\Release\net10.0\CfdWorkbench.Core.Tests.exe -class CfdWorkbench.Core.Tests.StiffnessSizingTests
   .\tests\CfdWorkbench.Cli.Tests\bin\Release\net10.0\CfdWorkbench.Cli.Tests.exe --harness
   ```

## Walkthrough Stages Covered in the Interactive HTML Guide

1. **Build & Launch (`<= 200 ms` Studio mount):** Sparse `44 px` toolbar, `38%` borderless CLI stream, `62%` single-focus visual canvas, and offline deterministic mode notice.
2. **Stage 1 Design Brief Grilling (`/grill` -> `FoilReq 2.0`):** `Stated` vs `Defaulted` provenance, plain-English answers, Ruling 329 D1 preliminary stiffness disclosure, and `Seed wing from brief`.
3. **Continuous Multi-Line Terminal Prompt, Batching & Undo (`/seed`, `/edit`, `/tweak`, `/undo`):** Inline borderless tail prompt (`rN ❯`) inside the continuous scroll buffer (`Shift+Enter`, `Alt+Enter`, trailing `\` line continuation, multi-line paste, `#` comments, fail-fast `/edit` batches), line-aware `↑`/`↓` shell history (`Alt+↑`/`↓` from any line) + recoverable `Esc` draft stash, inline `/` and `/edit ` autocomplete with `Tab`/click in-place completion, numeric `1..N` Stage-1 & `y`/`n` Stage-2 inline replies, 1-line deterministic `▸` receipts (`rN · <hash>`), synchronous Tier-1 `2g Deflection Ghost`, and inline `Undo` / `Ctrl+Z`.
4. **3D Flow Viewport (`Iso`, `Top`, `Side`, `Front`, `Back` + Free Orbit):** Keys `1–5`, pointer orbit, scroll zoom, `Arrow` orbit, `R` reset, `Space` animation pause, and layer chips (`Surface Cp`, `Wall Shear`, `Streamlines`, `Tip Vortex`, `y+ Wall`, `2g Deflection Ghost`).
5. **Direct On-Plane 3D `⇄ Slice η` Dragging:** Grabbing the translucent 3D cutting plane directly in 3D without rotating the camera, synchronized 1:1 with the floating `Section Slice` card (`Root 0.00`, `Peak 0.38`, `Tip 0.85`, slider `[-0.96, +0.96]`, `[` / `]` / `0`, `/slice -0.50`).
6. **`Ctrl+\` Manual Workbench Round-Trip (budget `< 50 ms`):** Toggle into the 7-area CAD/Analysis Manual Workbench, editing a control point on `PlanCanvas`, returning via `Ctrl+\` (1 to 2 s after an edit, over the budget, repair open) to see the automatic 1-line `Manual Workbench update` receipt, and undoing across both views via `Ctrl+Z`.
7. **Stage 2 Plain-English CFD Setup (`/solve` -> `SimReq 1.0` & Proof Gate `P3`):** Answering speed/load/depth/water in plain English (`Use 25 kn · 90 kg · 45 cm · salt 15 C`), running `Confirm setup` (`/solve confirm`) through `OpenFoamCaseEmitter` + `ValidateNoUnsafeTokens`, and live `1 Hz` WSL2 OpenFOAM streaming.
8. **Accessible `Table` Twin & 3-Part `Verdict` (`/compare`, `/verdict`):** Side-by-side local vs 3D CFD `δ = f_CFD − f_local` rows, causality hotspot pins, Original Intent -> Quantitative Assessment -> clickable `Apply` Next Actions.
9. **Headless CLI Walking Skeleton & Automated Test Suites:** `CfdWorkbench.Cli.exe studio cmd|parse-foilreq|compile-simreq|inspect` and full verification gates.
