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

**Result.** FR-119 arrived at 8b1cb636. The [x64 setup receipt](../gpu-x64-setup/receipt.md)
separates the actual guarded refusal, the successful read-only check and a 37.057 s fresh scratch execution.

## Integration prerequisite on this laptop

The unchanged `4cf6e2bd` upstream harness reproduced
`WindowsStore_ReparseAndHardLink_RefusedNothingWrittenThrough` on this Windows account. It cannot
create a file symlink and uses the existing NTFS junction fixture. The store refused the junction with
`DOC-NOT-A-FILE` where its contract requires `DOC-UNSUPPORTED-PERSISTENCE`. A regular directory
and the junction both returned NTSTATUS `C00000BA` before the normal handle checks. The two unconditional
read and save cases failed first. This is an upstream prerequisite, independent of solver selection.

Astra approved a separate [prerequisite commit](https://github.com/timianmalloo/CFD-Workbench/commit/7dd1808295625131c3325982cc75bedcda65f220).
The authored files are `src/CfdWorkbench.Persistence/WindowsNative.cs`,
`src/CfdWorkbench.Persistence/WindowsProjectStore.cs` and
`tests/CfdWorkbench.Core.Tests/WindowsProjectStoreTests.cs`. The refusal path can probe
metadata relative to the retained parent without following the entry or recalling file contents.
An explicit directory constraint with no recall returned `C000000D`. The final metadata-only probe
checks both directory and reparse flags on its handle and never authorizes a data operation.
An inconclusive check keeps the original refusal. See Microsoft's
[NtCreateFile options](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/nf-ntifs-ntcreatefile).
Two unconditional junction controls run in the fast ring alongside plain directories, the existing
hard-link and ancestor checks, and a successful regular file. All 65 selected Windows store and native
checks passed after the fix. File symlink creation and live OneDrive placeholders remain unassessed on
this account. No Developer Mode, permission or security setting changed.

## Integration display controls

The upstream merge `a1c0b8f5` had no application source diff relative to `4cf6e2bd`. The full local
Release gate at RenderScaling and PrimaryScaling 1.5 failed four desktop assertions. All four failed
again in the clean `4cf6e2bd` tree and passed at a process-local 1.0 reference scale. The Core junction
failure above also reproduced upstream. Two Analysis tests could not start the Python launcher in
the first Git Bash PATH. Exposing the preinstalled launcher on PATH resolved both with Python 3.15.3.

| Display context | Observed failed Desktop checks |
|---|---|
| Windows default, 150%, work area 2560 × 1528 | `SaveDialog_Error_RenderedThenClearedOnRetry`, `View3d_PointerBindings_TrackpadPansPinchAndWheelZoomMiddleAndShiftDragPan`, `PropertiesPane_Density_DecimalsAlignAcrossFactsAndInputs`, `PropertiesPane_Density_UnitOnValueBaseline` |
| Process-only 100%, work area 1707 × 1019 | `Controller_Promote_SelectedEverywhereAndRenumbered`, `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` |

The process-only reference used `__COMPAT_LAYER=DPIUNAWARE` with the in-process scale diagnostic.
The two new checks passed at 150%. The reference run saw two pixels of station color instead of three,
and one drag frame with zero changed values. The original and reference outcomes remain separate.
The clean 8b1cb636 reference reproduced the station-color failure at 1.0. The drag check passed when
run alone on clean 8b1cb636. Its cause in the full ring is unresolved. This does not establish a scale
effect for the drag check. No UI files, thresholds or Windows display settings changed in response.
These results concern integration of the solver work. The historical fractional-scale campaign remains paused.
