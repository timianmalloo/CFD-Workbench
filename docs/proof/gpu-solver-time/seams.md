---
id: proof-gpu-solver-time-seams
title: "x64 solver rendezvous and guided setup constraint"
type: doc
status: proposed
owner: "@astra-ttc"
phase: qualification
tags: [coordination, wsl2, gpu, setup]
links:
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: coordination-gpu-solver-time, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  No Wave 2 code seam is needed for selection. The x64 guided setup check must respect
  the existing solver distribution, which was already present when the setup request arrived.
---

# x64 solver rendezvous

The selection work uses new code paths and a CLI dispatch. It needs no changes to the Wave 2 paths in
[the rendezvous](../../coordination/second-machine-gpu.md). The Surface coordinator owns main and ruling IDs.
Treat every measurement as local to the processor, solver build and operating conditions in its packet.

## Guided setup after FR-119

**Observation for W2-R2.** The GPU run had already imported the exact pinned x64 Ubuntu image into
`cfdw-openfoam2512` and installed the signed packages before the guided proof request arrived at e833e753.
Setup did not create this distro. At that commit, `SetupExecutor.CheckDownloadAsync` refuses a listed target
with no recorded setup origin (`wsl.name-taken`). The product uses a fixed name. The analysis proof's
scratch-name option is distinct from clicking the app's action.

**Request to the Surface coordinator.** Preserve the refusal and all existing distributions. If the guided
app can run with an explicitly designated fresh proof name, send that supported path with the FR-119 signal.
Otherwise the x64 proof records the actual outcome, checks package identity read-only, and distinguishes any
scratch harness run from the production UI. Do not infer ownership by folder or name. This laptop will not
unregister, overwrite, rename, transfer ownership of or repair an in-use distribution to manufacture a clean
installation result.
