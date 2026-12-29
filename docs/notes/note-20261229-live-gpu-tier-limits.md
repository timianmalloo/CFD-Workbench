---
id: note-20261229-live-gpu-tier-limits
title: "Decision Note: what the Live GPU tier may say, and its limits"
type: decision-note
status: proposed
owner: "@timianmalloo"
phase: implementation — eight-waves round 1, FR-206
tags: [decision-note, live-gpu, lbm, provenance, studio]
links:
  - { to: spec-cli-centric-cfd-studio, rel: refines }
  - { to: note-20261212-studio-stack-and-flow-decisions, rel: relates-to }
review-by: "2027-06-29"
summary: >-
  The Live GPU lattice is a qualitative picture. Studio's words give the steady low-order estimate as the
  lift and drag, to three decimals, and never the lattice's blended value. The tier's labels say "qualitative".
---

# Decision Note: what the Live GPU tier may say, and its limits

## Decision

1. The Live GPU view is a **qualitative** tier. Both labels say so (`LiveGpuProvenance.TierBadgeLabel`, `CompactBadgeLabel`).
2. Where Studio writes lift and drag for this tier (the `/visualize status` receipt, the strip in the viewer and `/analyze`), it writes
   the **steady estimate**, to three decimals, and calls it that. It writes no minimum pressure coefficient.
3. Nothing from this tier is a result. A number to design with comes from `/solve`.

## Limits of the tier

| limit | evidence (`src/CfdWorkbench.Analysis/LiveGpu/`) |
|---|---|
| The lattice's viscosity is one constant. It does not follow the speed, the chord or the water, so its Reynolds number is not the wing's | `LiveGpuLbmSimulator.cs`: `LatticeOmegaBgk = 1.93`, passed as `OmegaBgk` |
| The grid is 128 × 96 × 64 or 64 × 48 × 32 cells round the wing. It cannot resolve a boundary layer, so it says nothing of transition or separation | `LiveGpuContracts.cs`: `LiveGpuGridPreset` |
| The lift it carries is a blend: 78 % steady estimate, 22 % lattice, times a start-up factor. The weights have no recorded source | `LiveGpuLbmSimulator.cs`, `double cl = …` |
| The surface pressure it colours is also a blend: half lattice, half low-order panel value | same file, `cpUp`, `cpLo` |
| The steady estimate is interpolated from three low-order solutions, at −4°, 0° and 6°. It has no stall, and outside those angles it is extrapolated | same file, `EvaluateAeroFromBasis` |
| There is no recorded comparison of this tier with a converged OpenFOAM run | none found under `docs/proof/`, 2026-12-29 |

## What this does not change

The solver still computes the blended lift, drag and pressure. They still feed the live curves, the colours, the force arrows, the
bundle that Results captures, and the hotspot pins. Backlog item FR-206 asks for the blend to be deleted; the round 1 contract keeps the
Live GPU solver's numbers out of scope. That deletion is an open decision, with its effect on the picture to be judged by the
Hydrodynamicist.

## Reversal

The words are two label constants and one formatter (`StudioCopy.LiveGpuSteadyEstimate`). Restoring them needs no data change:
the steady values are additional fields of the telemetry record, which is not stored.
