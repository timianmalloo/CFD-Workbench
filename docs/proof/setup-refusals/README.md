---
id: proof-setup-refusals
title: "Setup refusals: a speed too fast for the mesh in the stated water, and a runs folder OpenFOAM cannot name"
type: proof-pack
summary: "Rulings 342 and 344: one place (RunSetupRefusals) refuses, before anything is staged, a 3D wing point over 1.29909e7 per metre speed over viscosity and a runs folder holding a character OpenFOAM's fileName::valid refuses; Studio /solve (window and console), the Run area and cfd-run run all read it. The live start under a non-ASCII runs folder decides whether accented letters are refused."
status: active
owner: "@t8-setup-refusals"
phase: implementation
tags: [cfd, mesh, y-plus, runs-folder, openfoam, refusal]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-runs-path-space, rel: depends-on }
---

# Setup refusals (Rulings 342 and 344)

**Question.** Can a person start a run that the mesh cannot pass, or a run under a folder OpenFOAM cannot read? Before this change
they could: run def899b6 (25 kn, salt water at 25 °C) ran for hours and failed its wall check at the end, and a runs folder with a
quote failed at the first OpenFOAM program.

**Answer.** Both are now refused by name before anything is staged, from one place, `src/CfdWorkbench.Analysis/RunSetupRefusals.cs`.

## Refusal 1: speed over viscosity (Ruling 342; Ruling 343 item 3)

- The limit has one definition, `RunSetupRefusals.SpeedOverViscosityLimit`: `StudioSolvePlan.MaxKnots` (30 kn) at
  0.514444 m/s per knot, over the viscosity of salt water at `StudioSolvePlan.CheckedCelsius` (15 °C) from `IttcWater.csv`, times
  1.001. That is 1.29909e7 per metre. It is not stored as a second number. The checked-on note's own copy of the computation is gone.
- Readers: Studio's speed rule (`StudioSolvePlan.SpeedRefusal`, used by the setup step in `StudioOrchestrator`, the console's
  `/solve`, and `StudioSolvePlan.From` at confirm), the Run area's Run and Retry (3D wing only), and `cfd-run run` (3D wing only).
- The experiment flag does not unlock it. Angle is not in it. A 2D section case has its own mesh and is not held to it.
- A point above 6° whose speed takes the thin first cell keeps a "can fail its wall check" note (COPY-1203), not a refusal
  (Ruling 343 item 4).
- One override, console only (Ruling 345 item 2): `cfd-run run --beyond-checked-limit` runs a 3D wing past the limit so the limit
  can be re-measured through the product's own pipeline. The run's record says so in its first event (code
  `CFD-SETUP-BEYOND-LIMIT`), and the result's `beyondCheckedLimit` carries the label (COPY-1204). Studio and the Run area have no
  override.

## Refusal 2: a runs folder OpenFOAM cannot name (Ruling 344)

The set is read from OpenFOAM v2512's own rule in the qualified distro, read-only on 2026-12-16:
`/usr/lib/openfoam/openfoam2512/src/OpenFOAM/primitives/strings/fileName/fileNameI.H` lines 102-110:

```cpp
inline bool Foam::fileName::valid(char c)
{
    return
    (
        c != '"'    // string quote
     && c != '\''   // string quote
     && (!isspace(c) || (allowSpaceInFileName && c == ' '))
    );
}
```

`allowSpaceInFileName` defaults to 0 off Windows (`fileName.C` lines 43-49); the run's own controlDict sets it to 1 (T7,
`SolverLauncherPolicy.EmitUserControlDict`). So a space is admitted, and a quote (`'` or `"`) or any other C-locale white space is
refused. The rule is byte-wise, so it admits each byte of an accented letter; the live start below decides whether such names run.

Where the folder is chosen: `cfd-run run --runs` names it, and its refusal says so (COPY-1201). Studio and the Run area use the
product runs root under the Windows user folder and have no folder choice of their own; their refusal says where it is set, says
plainly that Studio and the Run area cannot change the folder yet, and names the console flag exactly, `cfd-run run --runs <folder>`
(COPY-1202; Ruling 345 item 5). A refused folder leaves nothing that reads as started in the Studio stream or the proof ledger
(Ruling 345 item 4). That gap is a backlog row. Known limit (Ruling 344 item 7): a user folder whose path
holds a refused character cannot use the default runs folder.

## Live start: a non-ASCII runs folder (Ruling 344 item 3)

`run-live.sh` runs the root 2D-section case for 20 iterations through `cfd-run run` under `.tmp-cfd/.../Zoë/cfd-runs`, in a solver
lease window the coordinator grants.

**Pass rule (written before the run).** The case stages under the named folder; blockMesh, checkMesh and simpleFoam each leave a
log in the case folder and none says `fileName::stripInvalid`; checkMesh prints its summary; simpleFoam iterates. Pass: accented
letters stay admitted (`RunSetupRefusals.RefusesNonAscii = false`). Fail: they join the refused set (`true`), with its check.

**Result (2026-12-16 10:00Z, ARM64 laptop, OpenFOAM v2512 in the qualified WSL 2 distro, in the coordinator's lease window).
Pass.** The case staged under `.tmp-cfd/non-ascii proof 20261216T100031Z/Zoë/cfd-runs/runs/<run key>`. OpenFOAM's `Case :`
line names the folder with the `ë` intact. blockMesh, checkMesh and simpleFoam each left a log there, and none says
`stripInvalid`. checkMesh printed its summary, and simpleFoam iterated to `Time = 20` and wrote 20 rows to
`postProcessing/forceCoeffs/0/coefficient.dat` under the folder. The command took 21 s.
So accented letters stay admitted: `RunSetupRefusals.RefusesNonAscii = false`, and the `assume:` on it is confirmed for this
case.

The run ended `Failed` with `CFD-NO-OUTPUTS`, as the proof's own settings make it. The case writes fields every 50 steps
(`writeInterval 50`), and this run stops at 20 (`--max-iterations 20`), so no time folder is written. That outcome is about the
iteration cap, not the folder. checkMesh's "Failed 1 mesh checks" is the cell-determinant check on the section mesh, not a path
error.

Not covered: the 3D wing's mesher, `decomposePar` and `mpirun` under such a folder (only the 2D section case was run).
Also not covered: an x64 machine, and a non-Latin script (only one Latin accented letter was run).

## Reproduce

- Checks (no solver): `SetupRefusal_*` and `Studio_SolvePlan_SpeedOverViscosity_*` in the Analysis harness;
  `SetupRefusalCli_*` in the Cli harness; `StudioSolve_SpeedTooFastForTheWater_*` and `StudioSolve_RunsRootWithAQuote_*`
  (`--studio-desktop`); `RunArea_SpeedTooFastForTheWater_*` and `RunArea_RunsRootWithAQuote_*` (`--wave10-ui`).
- Live: `bash docs/proof/setup-refusals/run-live.sh` in a lease window, never beside a solve.

## The lease guard for tests (Ruling 345 item 6)

The Analysis and Cli harness entry points arm `RealSolverGuard` (`src/CfdWorkbench.Analysis/CfdRun/RealSolverGuard.cs`). While it
is armed, a `LocalCfdRunSubstrate` built with the real process runner gets one that refuses every process with
`CFD-TEST-NO-LEASE`, unless a `CFDW_LIVE_WSL_*` variable is set to 1 (the opt-in the live checks already use). The product never
arms it; Desktop checks keep their own guard. It is the control for class REFUSAL-CHECK-REACHES-REAL-SOLVER: a check that meshes
or solves without the lease now fails at its first process, before any WSL call.
