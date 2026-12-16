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
