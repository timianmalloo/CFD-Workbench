---
id: proof-fr114-capped-run
title: "FR-114: a capped 3D wing run keeps a time"
type: proof-pack
status: active
owner: "@w2r1-defects"
phase: CLI and solver end-to-end wave 2, W2-R1 (FR-114)
tags: [openfoam, 3d-wing, write-interval, reconstructpar]
links:
  - { to: proof-fr084-angles, rel: relates-to }
review-by: "2027-03-16"
summary: >-
  A 3D example-wing run capped at 20 iterations writes time 20, reconstructPar exits 0, and the run ends
  CompletedResidualNotMet ("ran to limit") instead of being blamed on the solver.
---

# FR-114 live receipt: a capped 3D wing run keeps a time

Date 2026-12-16. Tree branch `w2/r1-defects`, Release CLI built from it.

Command (from the tree root, runs folder outside the tree):

    src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe cfd-run run example --mesher structured \
        --max-iterations 20 --out .tmp-cfd/fr114-live.cfdw.json --runs <runs folder>

Result:

- Exit code 6, the CLI's code for a run that ended without the Converged label.
- State `CompletedResidualNotMet`, reason `ran to limit`, no `CFD-SOLVE-FAILED`. `convergedLabel` is null and `ranToIterationLimit` is true.
- controlDict of the case: `endTime 20`, `writeInterval 20`. Before FR-114 it was `writeInterval 50`, so no time was written.
- Case folder holds time `20` (reconstructed) and `0`; each `processorN` holds `20`. `log.reconstructPar` ends `Exit status: 0`.
- Wall time 758 s.

Before the fix the same run ended with `CFD-SOLVE-FAILED` "Solver exited with code 1." because reconstructPar found no time.
The case folders stay out of git; this note is the receipt.
