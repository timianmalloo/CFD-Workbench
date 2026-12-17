---
id: proof-gpu-x64-setup
title: "Guided setup on the x64 GPU laptop after FR-119"
type: proof-pack
status: active
owner: "@ttc-setup"
phase: qualification
tags: [x64, gpu, windows, setup, wsl2, openfoam]
links:
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: coordination-gpu-solver-time, rel: relates-to }
  - { to: proof-gpu-solver-time-setup, rel: relates-to }
  - { to: proof-gpu-solver-time-seams, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  The FR-119 app stopped at its protected name because setup did not own the existing GPU environment.
  A separate scratch setup reached Ready in 37.057 seconds. Both sets of package pins matched.
---

# Guided setup on the x64 GPU laptop

**App result — Not ready, existing name protected.** On 16 December 2026 the clean Release build of
`8b1cb636d1b1ac92197bc827ac1d7419a75c5c9d` ran on Windows 11 x64, after
`cd5b063d`. WSL2 and the manually provisioned `cfdw-openfoam2512` already existed. This was not
a clean-computer test. The desktop and analysis builds both exited 0.

## Actual button path

Opened **Solver setup** from the Studio status strip, switched to Manual Workbench to see the active
document, and chose **Run read-only check**. The visible plan showed steps 1–5 done and step 6,
**Add OpenFOAM's package source**, selected. Scrolled through all nine steps and clicked
**Run all remaining steps** once. The executor checked from the beginning.

| Actual step | Observed result | Recorded ms |
|---|---|---:|
| 1. Survey | Succeeded | 101 |
| 2. Enable WSL | Skipped, already enabled | 0 |
| 3. Restart | Skipped | 0 |
| 4. Download Ubuntu | Refused with `wsl.name-taken` | 0 |
| 5–9. Import, package source, install, identify and smoke | Not reached | — |

The first step began at 18:54:55.7016927 UTC and the refusal ended at 18:54:55.8067763 UTC.
Elapsed to refusal was 105.084 ms. **Time to Ready is unavailable for the app run.**
No distro was made, renamed or removed. The app said it would leave the existing Linux as it was.
The Desktop card showed step 4. `solver-setup status --json` returned exit 0, `NotReady`,
`verifiedInstall=false`, `currentStepId=wsl.base.download` but `currentStepNumber=6`.
The number in the status projection disagrees with the actual step. The saved setup facts and card
agree on the refusal. The refusal protects a working distribution from a different owner.

## Separate fresh scratch installation

The existing [SetupExecutorLiveProof](../../../tests/CfdWorkbench.Analysis.Tests/SetupExecutorLiveProof.cs)
ran through the shipped executor against the dedicated scratch name `cfdw-setupproof-x64-20261216-1856`.
This live harness supplies the step consents, including terms, and uses a fresh application root with spaces.
It measures the executor independently of the Desktop button. WSL was already on.

| Step | Outcome | Duration ms |
|---|---|---:|
| Survey | Succeeded | 126 |
| Enable WSL and restart | Both skipped | 0 |
| Download and verify pinned Ubuntu | Succeeded | 7,152 |
| Import the scratch distribution | Succeeded | 5,719 |
| Configure signed repository | Succeeded | 14,363 |
| Install pinned OpenFOAM | Succeeded | 8,346 |
| Identify | Succeeded | 269 |
| Cavity smoke | Succeeded | 1,048 |

**Time to Ready was 37,057 ms**, measured by the executor including bookkeeping. The hardware survey
reported X64. The new guest qualified. The selected run distro stayed `cfdw-openfoam2512`.
The harness removed only the scratch installation (810 ms total removal), and the distro list matched
the precheck. See [redacted setup evidence](results.json).

To reproduce the two executor checks, use the project-root Git Bash procedure in
[the upstream live proof](../setup-executor/live-executor-proof.sh), or run the same test assembly with
the flags below. Set `CFDW_LEASE_DIR` to the actual shared lease folder on this computer. The upstream
script defaults to another machine's drive. For the direct command, reserve that lease first.
Use a fresh name and root. Verify both PASS lines, package match flags and cleanup in the receipt.
This live test downloads software and removes its own scratch installation.

```bash
export CFDW_LIVE_SETUP_EXECUTOR=1
export CFDW_SETUP_EXEC_IDENTIFY=cfdw-openfoam2512
export CFDW_SETUP_EXEC_DISTRO=cfdw-setupproof-x64-20261216-1856
export CFDW_SETUP_EXEC_ROOT="$PWD/.tmp-cfd/guided proof GPU 1856"
export CFDW_SETUP_EXEC_RECEIPT="$PWD/.tmp-cfd/receipt.json"
export CFD_TEST_ONLY=SetupExecutor_Live
tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness
```

Exit 0, both `SetupExecutor_Live_PackageCheck_ReadOnly` and
`SetupExecutor_Live_ScratchName_RunQualifyRemove` reported PASS.

## Read-only package and preservation check

For **both** the original and scratch distros the product verified installed state, amd64,
main and common package pins. The original main and common packages both answered
`2512.0-2` and installed state `ii`. The SHA-256 for the main .deb in the signed package index matched
`c59e65ffd99c9143fd7c2594dc9776e9d7190124965efdb667e28677d93f3fed`.
The original distribution's WSL registration identity, base path and version matched before
and after both checks. SHA-256 of simpleFoam, libpetscFoam, SU2 CPU and SU2 CUDA were unchanged.
No OS restart, developer-mode change, global display change or production ownership transfer occurred.

**Surface seam.** Preserve the name-collision guard. Show the actual refusal step consistently and
consider an explicit read-only verification route for an existing neutral-name solver.
The installed solver's ability to run and the setup executor's claim of ownership are different.
See [the actual local solver results](../gpu-solver-time/receipt.md).

## Default run after the guarded refusal

**Verified at `8cd72f4ef9c52c6be5bd8cf256cc83f8d39384a0`**, with the incoming Studio sweep
and the new output-interval rule. The unmodified product command below deliberately omits the
distro option. It selected `cfdw-openfoam2512`, returned 0 and reported Completed and Converged in
328.455 seconds. The app's original solver installation remained usable after both setup checks.

```bash
src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe cfd-run run example \
  --section root --alpha 3 --speed 7 --water salt --water-temp 15 \
  --out .tmp-cfd/root-qualification-default/example.cfdw.json \
  --runs .tmp-cfd/root-qualification-default/runs --json
```

[The default-run record](default-run.json) shows 2,308 iterations, a passed stationary gate and
area-weighted y+ p95 0.499900 on the Intel Core Ultra 9 275HX and OpenFOAM v2512
_bd2b6720-20260127. The default and explicit-distro checks had identical SHA-256 for both
force history (`96f7c672c03d9155a08627525fae0e68c1c8e7fa2c57e102f2fb510ca3599292`)
and solver history (`e1a89512580e416e3f5aaf9651866f3a695abe0d40b6a69cc2b09f0d1c246b0c`).
The pre-solve fixture, including the mesh, reproduced the original 23-file digest
`016be3d9142cef10383ecf8e1269be0033738f6cc09b363d352843c6062b934f`.
This checks the ordinary run path. It does not relabel the setup result or extend the timing
campaign to another binary.
