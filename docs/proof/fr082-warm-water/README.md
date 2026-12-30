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
  Does the example wing at 3 degrees and 25 knots in salt water at 25 C, on the thin first cell, keep y+ p95 under 1? No. Run
  def899b6 (main's command line, 6b815ba6) fails the gate on y+ p95 1.005 against 1, by 0.5 %; max 1.884 passes. The solve
  completed its residual criterion, but the run is not labelled Converged because the gate failed. A first attempt through the
  Studio console failed at checkMesh because the product's runs folder path holds a space.
---

# The 3D wing at 25 knots in 25 C water (FR-082)

**Result first.** At 25 knots and 3 degrees in salt water at 25 C, the example wing **fails the mesh gate on y+**: p95 is
1.005 against a limit of 1 (0.5 % over). y+ max is 1.884, under its limit of 2. The solve met its residual criterion, but
without the gate the run carries no Converged label. So 25 knots in 25 C water is outside what the wing case can certify today.

| | Example, 3 deg, 25 kn, 25 C | Limit |
|---|---|---|
| Run | def899b6 | |
| Water (saved record) | salt, 25 C, nu 9.3713e-7 m2/s | |
| Speed over viscosity | 1.372e7 per metre (thin first cell above 1.103e7) | |
| First layer, median height | 2.50 um (thin) | |
| Mesh gate | **failed**: "Wall-resolved y+ p95 (1.005) exceeds 1." | |
| y+ p95, by wall area | 1.005 | 1 |
| y+ max | 1.884 (at the tip's corner; rest of the cap 1.663, rest of the wing 1.515) | 2 |
| Non-orthogonality, degrees | 66.3 | 70 |
| Skewness | 3.65 | 4 |
| Cells | 5 690 234 | |
| Stop iteration | 937 | 2000 |
| Cl, window mean | 0.193132 | |
| Cd, window mean | 0.0119948 | |
| Creep still to come, the run's own estimate: Cl, Cd | 5.4e-4, 1.7e-5 | |
| State, label | Completed; no label (the gate failed) | |
| Time | 2 h 3 min, 20:30 to 22:33 PST (upper value: other tracks ran beside it) | |

Read from the run record (`run.json` and the saved `case.cfdw.json`) by `docs/proof/fr084-angles/summary.py` and
`docs/proof/fr077-speed-range/y-plus.py`; the water was also checked in the case's `constant/transportProperties`. `cfd-run run`
has no velocity sampling step; the Studio console path has one, and this run did not use it.

**Against the prediction.** FR-077's power law (y+ as speed over viscosity to the 0.93, Inferred) put p95 at 1 near 1.37e7 per
metre. Measured: the 30-knot run at 15 C on the same thin cell (8c31ebd5, 1.298e7 per metre) read p95 0.954 and max 1.819; this
run at 1.372e7 reads 1.005 and 1.884. The exponent between the two is 0.93, as the law said. By it, p95 reaches 1 at about
1.366e7 per metre (Inferred): 25 knots at about 24.8 C, 28 knots at about 20 C, 31.6 knots at 15 C.

Cl and Cd are those of a run whose gate failed, so they are not a product result. Beside the 30-knot run at 15 C (Cl 0.193015,
Cd 0.0120744) they follow the higher Reynolds number as expected (Cd 0.66 % lower).

## How to repeat it

From a checkout of main at 6b815ba6 or later, built Release: `bash <this folder>/run-warm-cli.sh <out-dir>` (about 2 h; it takes the
machine lease when `CFDW_LEASE_DIR` is set, and does not solve again a case that has a result).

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

A first try minutes earlier was refused as `STU-CMD-SYNTAX` before any work, for the reason below.

## Running the Studio console from Git bash

Git bash (MSYS) rewrites any argument that starts with `/` into a Windows path before the program sees it. So
`--exec "/solve confirm ..."` reaches the console without its leading `/` (the console printed only its refusal, not the text it
received), and the console refuses it:
`STU-CMD-SYNTAX`, "Studio slash commands must begin with '/'." Turn the rewrite off for the call:

    MSYS_NO_PATHCONV=1 CfdWorkbench.Cli.exe studio cmd example --exec "/solve confirm ..." --json

Then pass any Windows path the program needs through `cygpath -w`, since it is no longer converted. This was seen on 2026-12-15,
on main 6b815ba6.

## Runs on the 1.15 um cell

FR-082's fallback target (`brief-t5-runs.md`, Ruling 350 C): 25 knots in **salt water at 25 C**, 1.37239e7 per metre, on the thinner
first cell that `FirstLayerHeightFor` gives at this point (1.15 um, `design-thinner-cell.md`). Each run is above Ruling 342's limit,
so it ran with `--beyond-checked-limit`, and its record carries the note "Run beyond the checked limit: no run this fast for the mesh
in this water has passed its wall check. Read the result as a test of the limit, not as a checked result." The pass rule is the
brief's, written before the runs: the mesh gate passes, including y+ p95 at most 1 and max at most 2, and the run is labelled
Converged, at 2000 iterations and the default bands, with no rerun under a relaxed gate.

Run by T5: `f1` and `f2` from branch `w2/m1-fr082` at 86b9d343 (`CFDW_LEASE_OWNER=t5-fr082`), and `f3` and `f4` from `2ac3a41c`
(`CFDW_LEASE_OWNER=t5-cfd-validation`, Ruling 352), the command line built Release once before the first solve with nothing solving:
`CFDW_LEASE_DIR=... CFDW_LEASE_OWNER=<owner> bash docs/proof/fr082-warm-water/run-thinner.sh <out> <cases>`. Values are read from
each run record by `docs/proof/fr084-angles/summary.py`, and y+ by region by `docs/proof/fr077-speed-range/y-plus.py`.

| | f1 (R1): example, 3 deg | f2 (R2): tapered, 3 deg | f3 (R3): example, 6 deg | f4 (R4): tapered, 6 deg | Limit |
|---|---|---|---|---|---|
| Run | 8444f0fa | fbf7c494 | 4d4a65af | a7310bbc | |
| Mesh gate | passed | passed | passed | passed | |
| y+ p95, by wall area | 0.929 | 0.908 | 0.976 | 0.956 | 1 |
| y+ max, by region | 1.826 at the tip's corner; rest of the cap 1.673, rest of the wing 1.394 | 1.885 at the tip's corner; rest of the cap 1.732, rest of the wing 1.277 | 1.873 at the tip's corner; rest of the cap 1.868, rest of the wing 1.749 | 1.966 at the tip's corner; rest of the cap 1.957, rest of the wing 1.556 | 2 |
| Non-orthogonality, skewness | 68.95, 3.66 | 67.63, 3.90 | 68.95, 3.66 | 67.63, 3.90 | 70, 4 |
| Cells | 6 277 509 | 6 745 794 | 6 277 509 | 6 745 794 | |
| First layer, median height | 2.30 um | 2.30 um | 2.30 um | 2.30 um | |
| Converged, residuals | largest initial residual ratio 3.36e-6 ("residuals <= 3.4e-06") | largest initial residual ratio 3.50e-6 ("residuals <= 3.5e-06") | largest initial residual ratio 1.71e-6 ("residuals <= 1.7e-06") | largest initial residual ratio 1.42e-6 ("residuals <= 1.4e-06") | |
| Converged, force bands | half-band Cl 3.2e-5 (cap 1e-3), Cd 2.2e-6 (cap 2e-4); creep still to come Cl 5.0e-4, Cd 1.7e-5, under the caps | half-band Cl 2.8e-5 (cap 1e-3), Cd 1.4e-6 (cap 2e-4); creep still to come Cl 2.7e-4, Cd 1.0e-5, under the caps | half-band Cl 3.0e-5 (cap 1e-3), Cd 4.2e-7 (cap 2e-4); creep still to come Cl 2.0e-4, Cd 4.5e-6, under the caps | half-band Cl 3.0e-5 (cap 1e-3), Cd 3.3e-7 (cap 2e-4); creep still to come Cl 2.1e-4, Cd 4.7e-6, under the caps | |
| Converged, stop | iteration 951, under the limit | iteration 1002, under the limit | iteration 1142, under the limit | iteration 1171, under the limit | 2000 |
| Label | Converged: residuals <= 3.4e-06 · outputs complete · grid uncertainty not quantified (single mesh) | Converged: residuals <= 3.5e-06 · outputs complete · grid uncertainty not quantified (single mesh) | Converged: residuals <= 1.7e-06 · outputs complete · grid uncertainty not quantified (single mesh) | Converged: residuals <= 1.4e-06 · outputs complete · grid uncertainty not quantified (single mesh) | |
| Cl, window mean | 0.193155 | 0.185913 | 0.431392 | 0.412084 | |
| Cd, window mean | 0.0120105 | 0.0119313 | 0.0194199 | 0.0203450 | |
| Pass rule | met | met | met | met | |
| Time | 2 h 34 min, 06:20 to 08:54 PST on 2026-12-17, mesh and flow sample included (record: 2.25 h) | 3 h 14 min, 08:54 to 12:08 PST on 2026-12-17, mesh and flow sample included (record: 2.87 h) | 3 h 04 min, 09:22 to 12:26 PST on 2026-12-19, mesh and flow sample included (record: 2.79 h) | 4 h 46 min, 12:28 to 17:15 PST on 2026-12-19, mesh and flow sample included (record: 4.43 h; co-loaded by parallel -m:2 tracks) | |
| Out folder (not committed) | `.tmp-cfd/fr082-runs/f1` | `.tmp-cfd/fr082-runs/f2` | `.tmp-cfd/fr082-runs/f3` | `.tmp-cfd/fr082-runs/f4` | |

**R1 against the 1.25 um cell.** Run def899b6, the same point on the 1.25 um cell, read p95 1.005 and max 1.884 and failed its gate.
On 1.15 um, p95 falls to 0.929 (-7.6 %) and max to 1.826. Cl moves from 0.193132 to 0.193155 and Cd from 0.0119948 to 0.0120105,
both under the run's own creep still to come; the Cd step between the cells is not measured as a grid effect (below).

**All four runs (R1, R2, R3 and R4) pass the written rule.**
- R2's tightest margins are y+ max 1.885 against 2 (5.7 %) and skewness 3.90 against 4 (2.4 %). No 1.25 um run of the tapered wing
  at this point exists, so R2 has no cell-to-cell comparison.
- R3 (`4d4a65af`) reads y+ p95 0.976 (+0.4 % against Ruling 352's 0.972 prediction, 2.4 % under the 1.0 limit) and y+ max 1.873
  (6.4 % under 2.0; corner on cap 1.873, corner on wing 1.427, rest of cap 1.868, rest of wing 1.749).
- R4 (`a7310bbc`) reads y+ p95 0.956 (4.4 % under 1.0) and y+ max 1.966 (1.7 % under 2.0; corner on cap 1.966, corner on wing 1.399,
  rest of cap 1.957, rest of wing 1.556), with skewness 3.904 against 4.0 (2.4 % margin).
- **Measured 3 deg to 6 deg angle factors on the 1.15 um cell:**
  - `example.foil` (R3 / R1): `1.0506` on y+ p95 (`0.9760 / 0.929`) and `1.0257` on y+ max (`1.8729 / 1.826`), matching the 1.25 um
    factors (`1.0516` and `1.0253` from `ee4eb867`).
  - `tapered.foil` (R4 / R2): `1.0528` on y+ p95 (`0.9559 / 0.908`) and `1.0431` on y+ max (`1.9662 / 1.885`).
- All four runs passing supplies the pre-registered evidence for 1.37376e7 per metre (25 kn up to about 25.0 C salt and 23.0 C fresh,
  3 deg to 6 deg); moving the Ruling 342 / 351 limits stays with the Owner (Ruling 350 C (i), Ruling 352).

**The one wing the survey lost (Ruling 349, 350 C (i)).** Of 32 random wings, one failed the mesh gate at 1.15 um: w04 (root 124.1,
tip 73.2, sweep 66.8, dihedral -2.6, t/c 0.094), on non-orthogonality 70.56 in the core near the nose pole, 73 mm past the tip.
When a wing fails the thinner cell, the run stops at the mesh step and the gate names the failed limit; as for every mesh-gate
failure (FR-083), no solve starts and no result is shown (Inferred, design section 7: no run here failed at the mesh step, so this
is not checked against one).

**Not claimed.** No grid study for the 1.15 um cell, and the Cd step from 1.25 to 1.15 um is not measured as a grid effect. Any move
of the Ruling 342 limit goes back to the Owner with these results (Ruling 350 C (i)).

## What this does not show

- **The console path.** The Studio console's run of this point (T2b's live proof) waits for the runs-folder fix and runs again then.
- **Other temperatures.** The crossing near 24.8 C at 25 knots is Inferred from two runs, not measured.
- **The fix.** A thinner first cell, or a gate change, is not tried here (FR-082's proposed slice).

## Correction note, 2026-12-29 (Rulings 388 and 393)

On the four runs with a 1.15 um first cell, R1 to R4 (`8444f0fa`, `fbf7c494`, `4d4a65af`, `a7310bbc`). The mesh of a first cell under 1.25 um changed under revision 4 in the commits `21b65e32`, `f8f7ac5b`, `d356c714`, `6fc4d70c`, `0689d6e2` (2026-12-16) and `5faec03f` (2026-12-19), so the revision number alone does not name the mesh. The run records that were opened, those of R3 and R4, name no commit of the generator: generator state not recorded. The text above gives the build of the command line: `86b9d343` for R1 and R2, where the last change of the generator is `0689d6e2`, and `2ac3a41c` for R3 and R4, where it is `5faec03f`. No number is withdrawn, and no line above is changed.
