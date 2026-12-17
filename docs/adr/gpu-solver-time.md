---
id: adr-gpu-solver-time
title: "Separate solver qualification evidence from production launch authority"
type: adr
status: proposed
owner: "@astra-ttc"
phase: architecture
tags: [gpu, solver, calibration, local, security]
links:
  - { to: spec-solver-time, rel: implements }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: coordination-second-machine-gpu, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Keep local timing records as immutable evidence for one task and machine. A planning decision cannot
  grant a solver access to a design or alter the production backend.
---

# Separate solver qualification evidence from production launch authority

**Proposed by the x64 track.** A descriptive ID avoids colliding with the Surface ADR sequence.
[ADR-0014](0014-openfoam-wsl2-windows-nvidia.md) remains authoritative for production.

## Decision

Measure controlled cases with a local harness in the dedicated solver environment. Retain facts as
versioned, append-only campaign documents. Use a pure C# decision in Core with a read-only CLI adapter.
Take an explicit fresh machine snapshot independent from the recorded one. Use capacities to rule out
infeasible routes and compare exact, validated, local observations. Keep a fast measured median, a defensible
performance claim and a conservative recommendation separate. Algorithms and build hashes travel with the facts.
The user's actual requested stage and physics determine eligibility before any cost comparison.

The decision cannot edit a design, execute the paths in a profile, install software, clear a mesh gate,
or approve a production result. Native CPU and the existing explicit SU2 refusal survive removal of the feature.

## Alternatives

- A universal cells-per-GPU threshold fails on unified memory, transfer cost, different linear systems and
  changed convergence behavior. A small measured case supplies no error bound at a new size.
- A product-wide backend switch changes the physics and crosses the Wave 2 review boundary. Assembly,
  free-surface and gradient evidence require different gates.
- Storing only the winner loses the ability to audit spread, rejected runs, build changes or policy changes.
  A network service or persistent database adds identities and availability concerns to a local problem.
- A model of unmeasured performance could rank unseen sizes. With no held-out prediction error by family,
  refuse that extrapolation and return a supported fallback or a new calibration request.

## Consequences

This change supports planning and local comparison. Broader adoption needs candidate-specific evidence and
a separate authority decision. A changed route build invalidates its own measurements. A changed workload,
CPU allocation or power profile invalidates all relevant timings. Files can be deleted locally or retained for
replay. The selector never trusts a supplied timing document as proof of safety. No SLA, cross-machine
comparison or full-wing speed claim follows from installation.
