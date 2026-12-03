---
id: proof-held-drag-frame-cost
title: "Held-drag frame cost: the probe runs and removal experiments behind FU-7"
type: proof-pack
summary: "One script rebuilds the Desktop tests in Release on the investigation branch and runs the held-drag frame check once per removal experiment, sequentially, with Avalonia's own layout and render meters on. It reproduces the attribution and the removal numbers in investigation-held-drag-frame-cost."
status: active
owner: "@timianmalloo"
phase: investigate
tags: [performance, drag, plan-canvas, notify, fan-out, removal-experiment]
links:
  - { to: investigation-held-drag-frame-cost, rel: relates-to }
---

# Held-drag frame cost: probe runs

**Question (FU-7).** Where does the ≈ 200 ms held frame of `T_TC_Perf_PlanHeldDragFrameMeasured` go, and which causes are
necessary for it?

**Method.** `run-experiments.sh`, from the repo root of branch `investigate/held-drag-frame-cost`. That branch carries a
branch-only probe (`src/CfdWorkbench.Desktop/FrameProbe.cs`, commit 88cd0b27). It must not merge. The probe does three things:

- It times named scopes on the UI thread per frame.
- It reads Avalonia 11.3.14's `Avalonia.Diagnostic.Meter` histograms through a `MeterListener` (switch
  `Avalonia.Diagnostics.Diagnostic.IsEnabled`, set when `CFD_PROBE_METER=1`).
- It honours removal switches in `CFD_PROBE_SKIP`:
  - `heldskip`: a held frame after a held frame does no view work;
  - `selstable`: a point selection with the same items is the same selection;
  - `showfoil`: the shell skips `ModelView.ShowFoilOpen` when the foil-open state is unchanged;
  - `surface`: no 3D surface request.

The check prints `PROBE <free|held> n=<n> <key> median … mean … max …` and one `PROBEFRAME` line per frame. `summarize.py`
reduces the logs.

**Result.** Recorded in `docs/investigations/held-drag-frame-cost.md` §4 and §5. Taken on 2026-12-03, on the 20-core ARM64
laptop with no other work running, Release, 200 % scale. Logs are not committed; they are about 40 KB each.
