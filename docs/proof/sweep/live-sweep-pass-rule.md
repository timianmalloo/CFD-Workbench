---
id: proof-live-sweep-pass-rule
title: "W2-S step 1 live proof (five-speed sweep with a restart): pass rule, registered before the run"
type: proof-pack
summary: "Pre-registered pass rule for the live five-speed sweep of the example wing (8, 12, 15, 18, 25 kn at 3 deg, salt 15 C) with a kill during case 3 and a resume; per-case gate, y+ and label, a derived speed curve, the disk check and retention."
status: active
owner: "@timianmalloo"
phase: implement
tags: [cfd, proof, pre-registration]
links:
  - { to: proof-item25-sweep, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# W2-S step 1 live proof: a five-speed sweep of the example wing with a restart partway. Pass rule, written before the run

Written 2026-12-17 by T5 (t5-cfd-validation), while FR-082's f2 solves, before any live sweep exists. Committed to main before the run (pre-registration). The rule
below is not changed after a result is seen. Sources were read on main 9d6147be; the run itself is on main at W2-M1's join head.

## The sources (quoted as used)

- `docs/coordination/cli-solver-e2e.md`, Ruling 347 conditions: "The step 1 live proof is a five-speed sweep of the example wing
  with a restart partway, and item 26 reuses its matching points through skip-done." And: "Item 26's pass rule (six wings, two
  speeds inside the fast method's range and the Ruling 342 limit, every wing meshed first) goes to the Owner before its runs." And:
  "Sweep resume restarts an unfinished case from its start unless FR-071 has joined."
- `docs/notes/rulings.md`, Ruling 333 D2: "The proposal's recommendations are adopted." The proposal
  (`docs/proposals/solve-sweeps-and-optimization.md`, step 1) sets its done-when: "a five-speed sweep runs overnight, survives a
  restart, and shows its curve".
- Ruling 333 D6: "Retention removes a case's mesh and field directories only, and never the record, the logs or the flow bundle.
  The newest 3 cases per wing, any running case and every case of an unfinished study are kept in full. Above 20 GB, unprotected
  folders are trimmed oldest first at the start of a new run, and the stream states the size freed."
- D6 as amended, Ruling 347 item 5: "a finished case of an unfinished study loses its whole-folder protection once its result and
  bundle are recorded; the sweep's check before the hours states the disk needed against the disk free and refuses when short."
  Ruling 348 item 2: "(a) No live solver: before resume abandons a folder, the product's orphan scan confirms no solver process
  still writes to it ... (b) Ledger first: the abandoned attempt's fact (interrupted, no result, replaced by which run) is appended
  before the mark flips."
- S-a's proof note, `docs/proof/sweep/README.md`: "The first run types `/solve sweep`; any later run types `/solve resume`, which
  skips the speeds that have a result." "Not proved here. A real solve: no check reaches WSL or OpenFOAM; the live five-speed run
  is T5's. Resume continues no checkpoint (FR-071 has not joined): an interrupted point starts again from its beginning."
- S-b has no proof note on main. Its item 16 decision (`docs/notes/decision-studio-plotted-values-scope.md`) puts "the speed curve
  of a sweep" in the Desktop's Plotted values table. This run is console only, so that table is not judged here.
- The console path, `src/CfdWorkbench.Cli/StudioSolveConsole.cs`: `/solve sweep` (`SweepAsync`), `/solve resume` (`ResumeAsync`:
  "the newest unfinished sweep goes on with its first point that has no result, from that point's start"), and the `--json`
  report, whose `curve` is "derived on this read" (`Report`).

## The sweep

| | Value |
|---|---|
| Wing | the example wing (`studio cmd example`) |
| Speeds | **8, 12, 15, 18, 25 kn**, in that order |
| Angle | 3 deg, typed (`--angle 3deg`), so each case's angle is exactly 3 |
| Water | salt (35.16504 g/kg) at 15 C, stated by flag, not assumed |
| Depth | 45 cm (`run-sweep.sh`'s fixed value) |
| On a case that does not converge | the default: shown as a gap and the sweep goes on (`--on-fail` not given) |
| Cell | standard first cell at every speed: the fastest, 25 kn, is 1.08149e7 per metre, under the 1.103e7 switch |
| Speed rule | every speed is inside 8 to 25 kn (Ruling 333 D1), so no `--experiment`; at 3 deg the limit is the full 1.29909e7 per metre (Ruling 351), and 25 kn is 0.83 of it |
| Build | main at W2-M1's join head, Release, built once with nothing solving, in a checkout the coordinator names. T5 does not move e2e-live |
| Runs root | the product's own (`LocalCfdRunSubstrateFactory.DefaultRunsRoot`), as a Studio sweep's; T5 only reads its logs |

Why these speeds:
- 8 and 25 kn are the base range's ends, and 18 kn is the cruise.
- 8, 18 and 25 kn repeat the step 2 console points (cf4c9761, babe565d, 0f74dbe2), which gives a check across surfaces.
- **12 and 15 kn are proposed as item 26's two points.** This is a proposal only (amendment 2, the coordinator, 2026-12-17): it
  goes to the Owner with item 26's pass rule (Ruling 347 item 7), and this sweep does not fix item 26's speeds. Both are inside the
  Ruling 342 limit. The fast method admits a
  strip from Re 5e4 to 1e6 (FR-091's row), and the example wing's root passes 1e6 "between 18 and 20 knots" (FR-088, quoted there).
  18 kn is at that edge, so it is not offered for item 26.
- assume: the example wing's smallest strip is above Re 5e4 at 12 kn. Basis: the default new wing, whose tips are smaller, needs
  only about 7e4 at 6.5 m/s (FR-091 README section 2). Confirmed or refuted by item 26's own pass rule, which meshes every wing
  first; if false, item 26 picks other speeds and reuses fewer points.
- Item 26 reuses a point only when its run key matches (`TypedCaseModel.ComputeCaseKey`: foil, point, water, mesh and stop limits;
  `StudioStudyStore` line 312, which also needs the point Converged and its flow bundle present). So item 26 must ask for the
  example wing at 3 deg typed, salt water at 15 C, the same mesh and the same stop limits. Its skip-done then prints COPY-1262 ("...
  already has a result that passed the convergence check, from sweep <id>: it is used, not run again").

The command (Git bash, from the root of that checkout):

```
SPEEDS=8,12,15,18,25 TRIM="--angle 3deg --water salt --water-temp 15" CFDW_LEASE_DIR=D:/Projects/CFD-Workbench/.tmp-cfd \
  bash docs/proof/sweep/run-sweep.sh D:/Projects/CFD-Workbench-e2e-t5-cfd-validation/.tmp-cfd/t5/live-sweep/run
```

It takes the lease as `t5-cfd-validation item25-sweep <ISO>` and issues:

```
CfdWorkbench.Cli.exe studio cmd example --exec "/solve sweep --speeds 8,12,15,18,25 --angle 3deg --water salt --water-temp 15 --depth 45cm" --json
```

Every later run of the same script issues `/solve resume` (its `started` file exists).

## The disk check, before the hours

The queue checks the disk before anything is written (`StudioSweepQueue.StartAsync`) and again before each case. Five
standard-cell cases at 3.8 GB each (`StudioStudyDisk.StandardCellBytes`, FR-077's measured largest folder) need 19.0 GB. Before
the first case the stream must print COPY-1254:

`Disk: 5 runs need about 19.0 GB; <free> GB is free.`

At the resume it must print the same line for the cases with no result: `Disk: 3 runs need about 11.4 GB; <free> GB is free.`
If free space is short it prints COPY-1255 (`Not started: 5 runs need about 19.0 GB of disk and only <free> GB is free. ...`)
with code `STU-STUDY-DISK`, and nothing is written: that is NOT-RUN. T5 reads the free space with `df` before the start and
records it beside the printed line. The two must agree to 0.1 GB, or the difference is reported.

## The restart

- **When.** During case 3 (15 kn), after cases 1 and 2 have ended with results. The kill comes once case 3's solver log in its run
  folder shows `Time = 300` or later, so it lands inside the solve, past the mesh and the gate's mesh checks.
- **How.** One forced kill of the console's process tree, as a crash would leave it. With exactly one `CfdWorkbench.Cli.exe`
  running (if there are more, the kill is not made and the coordinator is told):
  ```
  MSYS_NO_PATHCONV=1 tasklist /FI "IMAGENAME eq CfdWorkbench.Cli.exe" /FO CSV /NH
  MSYS_NO_PATHCONV=1 taskkill /F /T /PID <that pid>
  ```
  `run-sweep.sh` then ends with a non-zero exit, writes `status.json` and releases its lease line.
- **Right after the kill.** A read-only scan: `wsl -d <the distro> -- pgrep -a -f "simpleFoam|mpirun"`. T5 takes no other action
  in the distro.
  - assume: killing the Windows tree may leave the Linux solver running. Confirmed or refuted by that scan. Both branches are
    written here, so the result decides nothing about the rule.
  - **No solver left:** the resume follows at once.
  - **A solver left:** T5 claims `SOLVER-BUSY` at once as `t5-cfd-validation sweep-orphan <ISO>`, because a solver is running.
    T5 then runs `run-sweep.sh` once. Its resume must refuse with `STU-STUDY-SOLVER-LIVE`, naming the process (COPY-1268), and
    write nothing. T5 does not stop the orphan, because it never touches the distro beyond what a run does. T5 waits until the
    scan is empty, releases that line, and resumes. If the coordinator rules that the orphan may be stopped, T5 does what the
    ruling says.
- **What the resume must show.** It is read from the stream, the `--json` report, the study's ledger and each run folder's
  `cfdw-study.json`.
  1. The stream prints COPY-1277: `Sweep <id> goes on: 2 of 5 points have a result. A point that had started begins again from
     its start.` It also prints COPY-1263: `A point stopped before it ended: it starts again from the beginning.`
  2. **Skip-done.** Cases 1 and 2 (8 and 12 kn) are not solved again. Their run ids and attempt counts (1) are unchanged from
     the killed run's `status.json`, and no new run folder exists for them.
  3. **From its start.** Case 3 gets a new attempt in a new run folder. Its solver log begins at `Time = 1`, and its mesh is made
     again. Attempt 1 ends `interrupted with no result; replaced by attempt 2` (COPY-1266, code `STU-STUDY-RESTART`). FR-071 has
     not joined, so no checkpoint is continued. If FR-071 has joined by the run, this rule is re-registered before the start.
  4. **No case runs twice to completion.** At the end, each of the five cases has exactly one attempt with a result. Case 3 has
     two attempts, and only attempt 2 has a result. The count of finished solves in the runs root for this study is 5.
  5. **The marks.** `finished` in `cfdw-study.json` belongs to a run folder, not to the study (`CfdRunRetention.StudyMarkerFile`:
     "`finished` is per folder, not per study: false while that case's attempt has no terminal fact in the study's ledger, true
     once it has one").
     - Case 3's first folder reads `finished: false` until the ledger holds its interrupted fact, and `true` only after (Ruling
       348 item 2b).
     - A case's folder reads `true` only after its result is in the ledger.
     - **The study is finished only at the end.** The `--json` report's `finished` field is false in the killed run's
       `status.json` and in every status read before case 5 ends. It is true only in the report written after case 5 ends.

## Retention during the sweep

The sweep adds about 19 GB to the product's runs root, which already holds the step 1 and step 2 runs. So D6's 20 GB trim can
start at the start of a case. Each trim must state the size freed in the stream. A trimmed folder must keep its record, logs and
flow bundle. No trim may touch the running case or case 3's first folder before its mark flips. A finished case of this sweep may
lose its mesh and field folders (Ruling 347 item 5). Every trim line is copied into the receipt.

## Pass rule

**Each case is judged on its run record**, read by `docs/proof/fr084-angles/summary.py`, with y+ by region from
`docs/proof/fr077-speed-range/y-plus.py`. A case passes when 1 and 2 hold. Item 3 is judged and reported with it, and a
miss in item 3 is a FINDING for the CFD lens, never a FAIL (amendment 1):
1. `meshGate.passed` is true, including y+ p95 at most 1 and max at most 2;
2. its `convergedLabel` starts with "Converged";
3. Cl and Cd are read, and fit the measured curve:
   - At 8, 18 and 25 kn, each agrees with the step 2 console run at that speed (cf4c9761, babe565d, 0f74dbe2). The tolerance is
     the larger of the two runs' own creep still to come (`DriftToCome`, the Ruling 353 standard). The comparison holds only if
     the record's mesh hash equals the step 2 run's. If the hash differs, the mesher changed at the join; the difference is a
     finding, and the case is judged on 1 and 2 only.
   - At 12 and 15 kn, Cl and Cd lie between their neighbours' values. Measured from 8 to 25 kn at 3 deg, Cl rises and Cd falls
     with speed. **Tolerance (amendment 1, the coordinator, 2026-12-17, before any result):** a value also passes when it lies
     outside its neighbours' range by no more than the larger of its own `DriftToCome` and its neighbours' `DriftToCome` (the
     Ruling 353 standard). A value outside that tolerance is a **FINDING** for the CFD lens, not a FAIL of the case or the sweep.
     Item 3 is judged and reported, but only gate, y+, label, restart, curve and trim failures are FAILs.

**The sweep passes when:**
- all five cases pass;
- the restart shows items 1 to 5 above;
- the disk line was printed before the first case;
- **the speed curve is derived, not stored**:
  - The study's stored files (its ledger and definition) hold no curve. A search for `curve`, `liftOverDrag` and a Cl or Cd list
    finds none.
  - The `--json` report's `curve` equals each selected run record's Cl and Cd exactly, with L/D = Cl / Cd.
  - The console's table (COPY-1286) shows the same numbers at its rounding.
  - The curve note reads `L/D by speed: 5 of 5 speeds have a point that passed the convergence check. ...` (COPY-1289).
- **the receipts are complete**: each case's run record carries the study id and its case index, and has a flow bundle. The final
  report's `done` is 5 of `total` 5, and `end` is `Finished`. `run-sweep.sh` exits 0 on its last run.

**FAIL**, when the sweep ran:
- a case ends with a gate fail (y+ or a mesh check) or without Converged. The sweep goes on and shows a gap; the failed case is
  reported with its numbers and not rerun; or
- the restart is wrong:
  - a finished case is solved again;
  - case 3 continues instead of starting again;
  - any case has two attempts with a result;
  - a mark flips before its ledger fact;
  - the study reads finished before the end;
  - a resume goes on over a live solver; or
- the curve is stored, or the report, the table and the records disagree; or
- a trim touches the running case or loses a record, a log or a bundle.

No case is rerun with a relaxed gate, wider bands or a higher iteration limit.

**NOT-RUN**, when no judged sweep exists:
- the setup refuses a speed (it should not; reported as a refusal defect with its code and words);
- the disk check refuses (`STU-STUDY-DISK`). Reported with the need and the free space; T5 frees nothing under the product root;
- an infrastructure failure other than the planned kill. The script's own resume is run once, the product's path. A second
  failure is reported, and the sweep waits for the coordinator.

The receipt, all measured, gives for each case:
- run id, run key, attempt count;
- gate, y+ p95 and max by region;
- the label in three parts;
- Cl, Cd, the first-layer median, the stop iteration and the wall time.

For the sweep it gives:
- the disk lines with `df`'s reading;
- the kill time, the scan result and the resume lines;
- the marks before and after;
- every trim line;
- the curve as printed.

The receipt also names 12 and 15 kn and their run keys for item 26.

## Wall time (Inferred)

The measured anchors are the step 2 console runs on main 7b8f4d62, with the default bands and the flow sample: 8 kn 2 h 23 min,
18 kn 1 h 42 min, 25 kn 1 h 46 min. Interpolated in speed between 8 and 18 kn: 12 kn about 2 h 06 min, 15 kn about 1 h 53 min.
- Five solves come to about 9 h 50 min.
- The killed attempt of case 3 loses its mesh step plus 300 iterations, about 35 min. That uses FR-086's coarse level at 3.8 s an
  iteration, and the mesh step is Inferred at about 15 min.
- **About 10.5 h in all, in one lease** (the script holds the lease per run of the script, so twice: before and after the kill).
- If a solver survives the kill, add up to the rest of case 3's solve while T5 waits, at most about 1.9 h.
- The sweep's own estimate (COPY-1276, 90 min a point) prints about 7.5 hours. It is the product's planning figure, not a
  measurement, and the receipt sets it beside the measured total.
