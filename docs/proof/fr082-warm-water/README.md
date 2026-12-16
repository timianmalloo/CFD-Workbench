---
id: proof-fr082-warm-water
title: "FR-082: the 3D wing at 25 knots in 25 C salt water"
type: proof-pack
status: active
owner: "@t5-cfd-validation"
phase: CLI and solver end-to-end wave 1 (Ruling 333, Ruling 338), item 21
tags: [openfoam, 3d-wing, y-plus, mesh-gate, water-temperature]
links:
  - { to: proof-fr077-speed-range, rel: depends-on }
  - { to: proof-fr084-angles, rel: relates-to }
review-by: "2027-03-15"
summary: >-
  Does the example wing at 3 degrees and 25 knots in salt water at 25 C, on the thin first cell, keep y+ p95 under 1? Not yet
  measured. The first attempt, through the Studio console on main 6b815ba6, failed in 15 s before checkMesh could read the mesh,
  because the product's runs folder path holds a space. No solve ran.
---

# The 3D wing at 25 knots in 25 C water (FR-082)

**Result first.** Not measured yet. The first attempt (2026-12-15, 20:26 PST) did not reach the solver. It failed at checkMesh
in 15 seconds, refused by name as `CFD-MESH-FAILED` ("Meshing exited with code 1."), because the case's path contains a space.

## The question

At 25 C salt water has a kinematic viscosity of 9.3713e-7 m2/s (the product's ITTC table). At 12.861111 m/s that is 1.372e7 per
metre, above the 1.103e7 switch, so the case takes the thin first cell (FR-077). FR-077's power law puts y+ p95 near 1.0 here, on
the limit (Inferred). A measured p95 under 1 keeps 25 knots open in warm water; over 1 is a real result, not an error.

## Attempt 1: the Studio console on main (run 233f46f9)

Command, from a checkout of main at 6b815ba6 (Ruling 338: it also counts as T2b's live proof if it converges):

    CfdWorkbench.Cli.exe studio cmd example --exec "/solve confirm --points 25kn@3deg --water-temp 25" --out <dir>/fr082.cfdw.json --json

The console's own output:

| Field | Value |
|---|---|
| Assumed line | "Assumed because it was not stated: salt water; depth unknown." |
| Point | "Point 1 of 1: 25 kn at 3.0 deg", run 233f46f9, state Failed |
| Refusal | `CFD-MESH-FAILED`, "Meshing exited with code 1." |
| Receipt | "Solve ended: 0 of 1 point converged." |
| Retention note | none |
| Bundle | none written |

What failed: the structured mesher finished ("cells 5690234 ... stations 334 (wing 236)", the thin-cell count FR-077 measured
at 30 knots). Then checkMesh stopped in 0.4 s with `fileName::stripInvalid() called for invalid fileName
/mnt/c/Users/<user>/AppData/Local/CFD Workbench/cfd-runs/... For debug level (= 2) > 1 this is considered fatal`. The product's
runs root, `%LOCALAPPDATA%\CFD Workbench\cfd-runs` (`CfdRunSubstrateFactory`), holds a space. The case's own `system` files set
no debug switch, so the strictness comes from the installed OpenFOAM's settings (Inferred). The command-line proof runs in this
wave pass their own `--runs` folders, with no space in the path, and are not affected.

A first try minutes earlier was refused as `STU-CMD-SYNTAX` before any work: Git bash rewrote the leading `/solve` into a Windows
path. Set `MSYS_NO_PATHCONV=1` when running the console from Git bash.

## What this does not show

Everything the question asks. The y+, Cl and Cd at 25 C are not measured until a run gets past the mesh check.
