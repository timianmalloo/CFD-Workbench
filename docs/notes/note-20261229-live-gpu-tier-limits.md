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
  The Live GPU lattice is a qualitative picture. The tier writes one lift number, the steady low-order estimate, and a
  minimum Cp and critical speed as a screen, each with its words and only from -4 to +6 degrees without yaw. Nothing of the
  lattice is written, stored or compared, and no other part of the product reads a number from this tier.
---

# Decision Note: what the Live GPU tier may say, and its limits

## Decision

1. The Live GPU view is a **qualitative** tier. Both labels say so (`LiveGpuProvenance.TierBadgeLabel`, `CompactBadgeLabel`).
2. No value that is shown, stored or compared mixes a lattice quantity with a low-order one (Ruling 385 D3). The surface
   pressure, the minimum pressure coefficient, the critical speed and the pressure of the 2D slice come from the panel solution
   alone, with no start-up factor. The lattice moves the arrows of the velocity field, the trails and the clouds.
3. The tier writes **one lift number**, from one formatter (`LiveGpuEstimate.Headline`): the steady estimate, to two decimals,
   with the words "steady estimate, deep water, no stall". It is shown only while the angle of attack plus the pitch is from
   -4 to +6 degrees and the yaw is zero.
4. In the same range the tier writes the minimum pressure coefficient and the critical speed as a **screen**: whole knots, the
   depth used, and "screen only, not a prediction; may read too safe". The pressure recovery test is worded as a screen too, and names no reversal.
5. It writes no drag, no lift-to-drag ratio, no force, no margin ratio and no side force. Its bundle holds no lift and no drag
   coefficient. Its one chart is the density change between frames; the fallback simulator measures none, and the chart then reads "not recorded".
6. Nothing from this tier is a result. A number to design with comes from `/solve`.

## Limits of the tier

| limit | evidence (`src/CfdWorkbench.Analysis/LiveGpu/`) |
|---|---|
| The lattice's viscosity is one constant. It does not follow the speed, the chord or the water, so its Reynolds number is not the wing's | `LiveGpuLbmSimulator.cs`: `LatticeOmegaBgk = 1.93`, passed as `OmegaBgk` |
| The grid is 128 × 96 × 64 or 64 × 48 × 32 cells round the wing. It cannot resolve a boundary layer, so it says nothing of transition or separation | `LiveGpuContracts.cs`: `LiveGpuGridPreset` |
| The grid is not to scale along the span, and the status line says so (H-22) | `LiveGpuEstimate.GridLimit` |
| The steady estimate is interpolated from three low-order solutions, at -4, 0 and +6 degrees. It has no stall and no free surface, and outside those angles it is extrapolated, so it is not shown there | `LiveGpuLbmSimulator.cs`, `EvaluateAeroFromBasis` |
| The reversal test has no recorded source | `LiveGpuLbmSimulator.cs`, the wall shear of the surface samples |
| The steady drag formula is still computed and nothing reads it (H-27) | `LiveGpuLbmSimulator.cs`, `cdSteady` |
| The velocity of the 2D slice is still a mix of the lattice and the low-order field. It is a picture; no number is written from it | `LiveSlice2DSynthesizer.cs`, `wGpu` |
| There is no recorded comparison of this tier with a converged OpenFOAM run | none found under `docs/proof/`, 2026-12-29 |

## Where its numbers do not go

| reader | guard |
|---|---|
| the assistant and the verdict | `StudioLiveGpu_Guard_Assistant_GetsNoLiveGpuRow` |
| the council's prior context | `StudioLiveGpu_Guard_CouncilContext_HoldsNoLiveGpuReceipt` |
| run records, optimisation records and input, exports, the command line, Compare, gates, decision records | `StudioLiveGpu_Guard_RecordsExportsCompareAndGates_DoNotNameTheTier` |

The Studio session keeps the receipt text that the person saw. That text can hold the labelled steady lift and nothing of the
lattice (`StudioLiveGpu_StoredSession_HoldsOnlyTheLabelledSteadyLift`). Old sessions keep the receipts they have.

## Reversal

The words and the range are in one class, `LiveGpuEstimate`. No stored data changes: the telemetry record is not stored. A
bundle has always been able to hold no lift and no drag.
