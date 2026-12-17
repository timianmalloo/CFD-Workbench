---
id: brief-fr082-t5-runs
title: "FR-082: brief for T5 to run R1-R4 on the 1.15 um cell (fallback target)"
type: design
status: in-review
owner: "@w2m1-fr082"
phase: implement
tags: [openfoam, 3d-wing, y-plus, mesh-gate, water-temperature, structured-mesh]
links:
  - { to: design-fr082-thinner-cell, rel: depends-on }
  - { to: proof-fr082-warm-water, rel: refines }
review-by: "2027-03-15"
summary: >-
  One page for T5: the four FR-082 runs at the fallback target (25 kn, salt water at 25 C) on the 1.15 um first cell, run from the
  w2/m1-fr082 tree after FR-086 in T5's queue (Ruling 350 C). The commands, the pass rule they are judged by, the wall time
  per run, and where the receipt goes.
---

# FR-082: R1-R4 for T5 (Ruling 350 C)

**What.** Four runs at 25 knots in **salt water at 25 C**, X = 1.37239e7 per metre. This is the fallback target, because the decision
rule set the thinner cell to 1.15 um (design, "Option B probe result"). `FirstLayerHeightFor` gives 1.15 um at this point, which is
above the 1.25 um cell's switch at 1.29909e7. Each run is above Ruling 342's limit, so it needs `--beyond-checked-limit`, and its
record says so.

| Case | Wing | Angle | Pass rule name |
|---|---|---|---|
| f1 | example | 3 deg | R1 |
| f2 | `docs/proof/fr077-speed-range/tapered.foil` | 3 deg | R2 |
| f3 | example | 6 deg | R3 |
| f4 | tapered.foil | 6 deg | R4 |

## Commands (Git bash, from `D:/Projects/CFD-Workbench-w2-m1-fr082`, branch `w2/m1-fr082` at or after this commit)

1. Build the CLI once, before the first solve, with nothing solving:
   `dotnet build src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj -c Release`
   The script copies the build into the out folder, so a later build cannot touch a running solve.
2. Check the angle threshold before R3 and R4. Let f be the Ruling 343 run's p95 divided by 0.954. If f > 1.059, run f1 and f2
   only; R3 and R4 are not run, and the limit goes to the Owner at 3 deg only. If the Ruling 343 run is not read, or fails its own
   gate, f1 and f2 run and f3 and f4 wait.
3. Run the cases one at a time. The script takes and releases `SOLVER-BUSY` per solve and waits while `JOIN-HOLD` or `SOLVER-BUSY`
   exists:
   `CFDW_LEASE_DIR=D:/Projects/CFD-Workbench/.tmp-cfd CFDW_LEASE_OWNER=t5-fr082 bash docs/proof/fr082-warm-water/run-thinner.sh D:/Projects/CFD-Workbench-w2-m1-fr082/.tmp-cfd/fr082-runs f1 f2 f3 f4`
   Each case runs `cfd-run run <foil> --mesher structured --speed 12.861111 --alpha <3|6> --water salt --water-temp 25
   --beyond-checked-limit --json`, with its own `--runs` folder and the default distro `cfdw-openfoam2512-arm64`. It then prints y+
   by region (`docs/proof/fr077-speed-range/y-plus.py`).
   - A case whose `run.json` holds a run id is not solved again.
   - A case with a partial `run.json` is moved aside and run again, but only after an infrastructure failure. Both records stay.

## The pass rule (design section 4, written before the runs)

- **A run passes** when the mesh gate passes, including y+ (p95 at most 1, max at most 2), AND the run is labelled Converged. No
  run is repeated with a relaxed gate, wider bands or a higher iteration limit (2000 iterations, the default bands).
- **All four pass:** the evidence for the Owner is 1.37376e7 per metre: 25 kn up to about 25.0 C salt and 23.0 C fresh.
- **R1 and R2 pass, R3 or R4 fails:** that limit at 3 deg only, with the measured angle factor, for the Owner to decide.
- **R1 or R2 fails:** the limit's evidence stays as it is today, and the failure is reported with its numbers.
- **Converged is given in three parts**: the residuals, the force-coefficient bands, and the iteration it stopped at.
- **Not claimed:** no grid study for the new cell, and the Cd step from 1.25 to 1.15 um is not measured. Any move of the Ruling 342
  limit goes back to the Owner with these results (Ruling 350 C (i)).

## Wall time

About **2.2 h per run, about 9 h for all four** (Inferred). The measured anchor is def899b6 (25 kn, 25 C salt, 1.25 um, example,
3 deg): its run folder's files span 20:30:25 to 22:32:54 on 2026-12-15, about 2 h 02 min. The 1.15 um meshes carry 10 % more cells
(6.28 M against 5.69 M on the example, 6.75 M against 6.09 M on the tapered wing). Nothing heavy runs beside a solve (FR-073).

## The receipt

- **Where.** A "Runs on the 1.15 um cell" section in `docs/proof/fr082-warm-water/README.md`, committed on `w2/m1-fr082`.
- **For each case:**
  - the run id;
  - the gate result;
  - y+ p95 and max, by region (the `y-plus.py` line);
  - the three Converged parts;
  - the wall time;
  - the out folder.
- **Not committed.** The case folders under `.tmp-cfd/fr082-runs` carry the host name.
- **Ruling 349 / 350 C (i).** The receipt names the one wing of 32 that the survey lost at 1.15 um: w04 (root 124.1, tip 73.2,
  sweep 66.8, dihedral -2.6, t/c 0.094), non-orthogonality 70.56 in the core near the nose pole, 73 mm past the tip. It also says
  what a designer sees when a wing fails the thinner cell: the run stops at the mesh step, and the gate names the failed limit. As
  for every mesh-gate failure (FR-083), no solve is started and no result is shown (Inferred, design section 7; the receipt checks it
  against the run that fails, if any).

## Amendment 2026-12-17 (Ruling 352)

This section amends step 2 above. Step 2 and the pass rule are left as they were written.

- **No R1 to R4 data existed when this amendment was made.** No case of this brief had run.
- **Why step 2's wait ends.** The Ruling 343 run, ee4eb867, failed its own gate (p95 1.0031), so step 2's clause held f3 and f4.
  The angle factor is read all the same: f = 1.0031 / 0.954 = 1.0515, within the 1.059 threshold. Ruling 352 (owner seat) ends the
  wait with option C.
- **Order and stops.**
  1. f1 (R1) and f2 (R2) first. If either fails, f3 and f4 are not run.
  2. Then f3 (R3).
  3. Then f4 (R4), only if R3 passes its written rule.
- **The prediction for R3 (Inferred, the coordinator's estimate):** p95 ≈ 1.0031 x (1.15 / 1.25) x (1.37239 / 1.2978)^0.93 ≈ 0.97.
  That is about 3 % margin. So the run also tests the carried power law and the cell-height scaling.
- **The limit stays with the Owner.** Any move of the Ruling 342 limit or of the Ruling 351 angle term goes to the Owner with the
  results. A pass at 3 % margin does not by itself set a new limit.
- **The pass rule for all four runs is unchanged.**
