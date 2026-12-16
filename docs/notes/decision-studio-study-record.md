---
id: decision-studio-study-record
title: A 3D sweep is a study ledger beside the run folders, not a new tier of SweepExperiment
type: decision-note
status: in-review
owner: "@timianmalloo"
tags: [studio, cfd, sweep, data-model]
links:
  - {to: spec-cli-centric-cfd-studio, rel: refines}
  - {to: note-sweep-replay-semantics, rel: relates-to}
  - {to: decision-freshness-by-run-key, rel: depends-on}
review-by: 2027-03-16
summary: Item 25's sweep keeps one append-only fact ledger per study under <runs root>/studies/<id>/, beside the run folders it owns; curves, status and labels are derived on read; skip-done matches the run key; resume restarts an unfinished case from its start.
---

# A 3D sweep is a study ledger beside the run folders

**Decision (Ruling 347, model reviewed by the Data & Persistence lens, PASS-WITH-CONDITIONS).** A Studio sweep (item 25,
`/solve sweep`) is a **study**: `study.json` (its definition, written once) and `facts.jsonl` (an append-only ledger) under
`<runs root>/studies/<studyId>/`. The grain is **one case = one wing at one operating point**. A case is a run of the same wing
case every surface solves (`StudioPlanRunner.SolvePointAsync`, `CfdCaseRun.ExecuteAsync`), on its own run folder, and the run
record carries the study id (`ExperimentId`) and the case index (`CaseIndex`). It reuses Area 4's words: `SweepCase`,
`SweepAttempt`, `AttemptStateEvent`, `SweepAttemptState`, `SolvedAlphaRecord`, `SweepPlotPoint`, `SweepGapMarker`.

**Why not a new tier of `SweepExperiment`.** Area 4's sweep is a design record saved in the `.cfdw` project, and its measures
come from the 2D section tiers. A 3D study must survive without a save (it runs for hours, from a console as well as the
window), and its measures are a 3D run's window means. A tier in the project file would need a save to exist and would put
two definitions of a point beside each other. The ledger stays beside the runs it owns; the project keeps its own copy of
each run record, and the two copies have the same content hash (checked).

**What is derived, never stored.** A case's state, the selected attempt (highest attempt index), progress, the converged
label (completed, intact copy, and the run's own converged label), the curve, and L/D (mean Cl over mean Cd per point, never
a mean of ratios) are worked out from the facts on every read (`StudioStudyView.Of`).

**Durability rules.**

| Rule | How |
|---|---|
| One runner per study | `<studies>/<id>.lock`, opened with `FileShare.None` and `DeleteOnClose`; only the holder appends. A second runner is refused, STU-STUDY-BUSY. |
| Commit point | `study.json` is written to a temporary file, flushed and moved into place; the sequence-0 fact with the definition's hash commits it. A folder without sequence 0 is not a study and is removed. |
| Torn lines | Each fact is one line with a sequence number. A torn or unparsable last line counts as not written and is cut before the next append; a bad line before the last refuses the study, STU-STUDY-DAMAGED. |
| Pause | Another window or console writes `<id>.pause-request`; the holder turns it into a fact between cases. Taking the lock drops a stale request. |
| Retention | Each case's run folder has `cfdw-study.json` with `finished`; it is false until the case's terminal fact is on disk (Ruling 348), and marks are reconciled from the ledger on open. |
| Disk | 3.8 GB per case, 4.8 GB on the thin first cell (FR-077 proof); checked before the first case (refuse) and before each later one (pause). |

**Skip-done identity.** A case is done in another study when that study has a completed, converged, intact attempt with the
same **run key** (`TypedCaseModel.ComputeCaseKey`) and its flow bundle still reads. A Studio case carries no load in its operating point (the load only finds the angle), so a held
load and a fixed angle are the same run only when the angles are the same number (a solved angle is rounded to 0.01°, a
typed angle is kept as typed). No rounding was changed, so Wave 1 run keys are unchanged.

**Resume.** An unfinished case restarts from its start: there is no checkpoint resume, because FR-071 has not joined. A case
left `Running` by a restart is ended (`STU-STUDY-RESTART`) only after the orphan scan finds no solver on its run key; otherwise
the resume is refused with the process ids, STU-STUDY-SOLVER-LIVE, and nothing is stopped or adopted (Ruling 348 (b)).

**Residual risk.** The mesher revision is 1 for every generator except Structured (`TypedCaseModel.MesherRevision`). If
snappyHexMesh, cfMesh or Gmsh start writing a different mesh from the same settings without a bump, skip-done would reuse a
result of the old mesh, because the run key would not change. The control is the existing rule to bump the revision when a
generator's output changes (FR-070).
