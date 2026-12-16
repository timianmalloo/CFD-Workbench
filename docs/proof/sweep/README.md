---
id: proof-item25-sweep
title: "Item 25: a 3D speed sweep with pause, resume, skip-done and a restart, proved end to end on stub solvers"
type: proof-pack
summary: "The study queue runs a sweep's speeds one after another in the console and the window, pauses after a point, resumes from the first point with no result, reuses another sweep's converged point by run key, and restarts a point a killed process left; 14 checks, each seen red. The live five-speed run is T5's, with run-sweep.sh."
status: active
owner: "@timianmalloo"
phase: implement
tags: [studio, cfd, sweep, proof, bash]
links:
  - { to: decision-studio-study-record, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: proof-fr077-speed-range, rel: depends-on }
---

# Item 25: the sweep, proved on stub solvers

**Question (Ruling 347 condition 5).** Does a sweep run its points one after another, stop after a point when paused, go on
with only the points that have no result, reuse a point another sweep already solved, and restart a point that a killed
process left half done, without a real solver?

**Method.** Three harnesses, stub substrates only (`FakeCfdRunSubstrate`, one run folder per case as the product names them),
each in its own temporary runs root. Nothing starts WSL, a download or a solve.

| Harness | Command |
|---|---|
| Analysis | `CFD_TEST_ONLY=StudioStudy_ tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness` |
| Cli | `tests/CfdWorkbench.Cli.Tests/bin/Release/net10.0/CfdWorkbench.Cli.Tests.exe --harness --sweep` |
| Desktop | `CFD_TEST_ONLY=StudioSweep_ tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --studio-desktop` |

**Result.** 14 checks pass. Each was seen red first by breaking the rule it guards in the committed tree (the mutation
rounds were run with a script kept out of git, then the tree was restored from git):

| Check | Rule broken to see it red | Red message |
|---|---|---|
| `StudioSweepCli_TwoPoints_SecondProcessHoldsTheStudy_KilledPartway_ResumeRestartsOnlyTheLeftPoint` | the lock shared (`FileShare.ReadWrite \| Delete`); the restart left the attempt running | a second runner is refused by name; the interrupted attempt ended as left by a restart |
| `StudioSweepCli_PauseAfterAPoint_ResumeGoesOn_SkipDoneReusesAnotherSweepsConvergedPoint` | skip-done never finds a source | 16 kn is reused, and said |
| `StudioSweepCli_DiskShort_RefusedBeforeAnythingIsWritten_NeedAgainstFreeStated` | the disk check always passes | a short disk refuses the sweep by name |
| `StudioSweepCli_EveryPointHeldToTheSpeedRule_RefusedByNameBeforeAnythingIsWritten` | every plan made as an experiment | 30 kn without the flag is refused by name |
| `StudioSweepCli_RunRecordsCarryTheStudyAndCase_ProjectCopyMatchesTheStudyCopy_PlainSolveUnchanged` | `CfdCaseRun` drops the study id | each run record carries the study and its case |
| `StudioStudy_TornLastLine_NotWritten_CutBeforeTheNextAppend` | no cut before an append | the torn line was cut before the append |
| `StudioStudy_BadLineBeforeTheLast_RefusedByName_NothingGuessed` | a bad middle line ends the read quietly | a bad line before the last was read |
| `StudioStudy_SequenceZeroIsTheCommitPoint_UncommittedRemoved_WrongHashRefused` | an uncommitted folder kept | the uncommitted folder is removed when nobody holds it |
| `StudioStudy_OneHolderAtATime_StalePauseRequestDroppedWhenTheLockIsTaken` | the lock shared; the stale request kept | a second holder is refused; taking the lock dropped the stale request |
| `StudioStudy_MarksReconciledFromTheLedger_Idempotent_RunningFolderKept` | reconcile writes `finished: false` | the running attempt's folder stays kept (combined check) |
| `StudioStudy_ResumeOverALiveSolver_RefusedByNameWithItsProcess_WritesNothing` | the orphan scan ignored | refused by name with the process |
| `StudioStudy_SweepGrammar_SpeedsAndOneTrim_RefusalsByName` | repeated speeds allowed | refused: `/solve sweep --speeds 10,10 --hold 90kg` |
| `StudioStudy_EverySweepLine_PassesTheLab01ClaimLint` | "points converged" put back | LAB-01 (Converged) |
| `StudioSweep_TwoSpeeds_PauseAfterAPoint_ResumeFinishes_SpeedCurveDrawn_RunsCarryTheStudy` | the window's confirm does not route a sweep | the confirm starts the sweep |

The restart check is two processes: the Cli harness starts itself again (`--sweep-child`), that child runs the sweep and its
second point solves until the parent kills it; the parent's resume is refused while the child holds the study, then after the
kill it restarts only the second point (12 kn keeps its result), ends the interrupted attempt with STU-STUDY-RESTART, and flips
that folder's `finished` mark only after the fact is written.

**Disk on a five-point sweep** (`/solve sweep --speeds 10..30/5 --angle 3deg --depth 45cm --experiment`, salt water at 15 °C):
four points on the standard first cell at 3.8 GB and 30 kn on the thin first cell at 4.8 GB (FR-077's measured case sizes):
`5 runs need about 20.0 GB of disk and only 10.0 GB is free` with 10 GB free, refused before anything is written. The
default five speeds of `run-sweep.sh` (10, 14, 18, 22, 25 kn) need 19.0 GB. The figures are binary gigabytes.

**For T5: `run-sweep.sh`.** `bash docs/proof/sweep/run-sweep.sh <out-dir>` from a Release build of main. The first run types
`/solve sweep`; any later run types `/solve resume`, which skips the speeds that have a result. Exit 0 means every speed has a
point that passed the convergence check; 6 means paused, stopped or a gap; 2 a refusal by name. `sweep.json` holds the study id,
each case and the curve; `status.json` the last status. It takes the machine lease like the FR-077 scripts.

**Not proved here.** A real solve: no check reaches WSL or OpenFOAM; the live five-speed run is T5's. Resume continues no
checkpoint (FR-071 has not joined): an interrupted point starts again from its beginning.
