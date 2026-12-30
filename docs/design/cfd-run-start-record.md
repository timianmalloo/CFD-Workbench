---
id: design-cfd-run-start-record
title: "Design: the start record of a CFD run (FR-197)"
type: design
status: proposed
owner: "@timianmalloo"
phase: "design — waits for the read of the Data and Persistence lens; nothing is built"
tags: [cfd, run-loop, persistence, data-model, recovery, retention]
links:
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: adr-0011-analysis-run-storage, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  One append-only file in the case folder says that a CFD run started and how it ended. A run is in flight while its
  process holds the file, and interrupted when it has a start line, no later line and no holder. Start-up, retention
  and the refusal of a second solve read that one file. The project file does not change.
---

# Design: the start record of a CFD run (FR-197)

Authority: Ruling 377 (D1 to D5). **Verified** means that the code was opened at `d65e1759`; line numbers are from there.

## 1. The problem
A run is recorded once, at its end, in memory (`CfdCasePipelineService.PersistTerminal`, 713-746). A crash leaves a folder
that nothing reads. `RecoverInterruptedRunsAsync` (424) has no caller and no test, and reads a ledger that died with the process.

## 2. The file
**Name and place:** `cfdw-run-log.jsonl` in the case folder, `<runs root>/<run folder>/runs/<run key>/`. The pipeline knows
that folder on every route (app, Studio, `cfd-run run`). UTF-8, one JSON object for each line, `\n` at the end.
**Grain: one line is exactly one lifecycle event of one run in one case folder.** A resume adds a second run to the same file.

| `event` | Members, all required unless marked | Written |
|---|---|---|
| `started` | `schemaVersion` 1, `runId`, `atUtc`, `runKey`, `caseModelHash`, `meshHash` (of the mesh settings, not of `polyMesh`), `acceptedId`, `surfaceHash`, `designName` (null when the foil has no name) | after staging, before the first step of the run; flushed to disk |
| `ended` | `schemaVersion`, `runId`, `atUtc`, `state`, `code` (or null), `contentHash` of the sealed record | when the record is sealed, before it goes into the ledger; flushed |
| `closed` | `schemaVersion`, `runId`, `atUtc` | only by an act of the person, on an interrupted run |

- `designName` is the one member beyond the ruling. An id cannot name a design whose project is not open, and a section case stages no foil.
- Nothing derived is stored: no *interrupted*, no duration, no process id. No line is changed or removed.
- **Order at the end:** the `ended` line comes first, then the ledger. If the ledger refuses the record, the folder still says that the run ended.
- **If the start line cannot be written,** the run ends as `Failed` with `CFD-START-RECORD` and starts no step. **If the `ended` line cannot
  be written,** the result stands, an event names the failure, and the folder later reads as interrupted: it is kept, not lost.

## 3. States, all derived
The pipeline holds the file open for write from the start line to the end of the run, the velocity sample included. Others may read it.
Windows drops the hold when the process ends, also in a crash, so there is no stale mark and no reused process id.

| Read | Condition |
|---|---|
| In flight | another handle holds the file |
| Interrupted | not held; a `started` line with no `ended` or `closed` line of the same `runId` |
| Ended, closed | not held; that line exists |
| Newer | a line has a `schemaVersion` above 1. Reported; never written, resumed or trimmed |
| Damaged | a line does not parse, lacks a member or has an unknown `event`, or the last line has no `\n`. Reported and kept; never written |
| No record | no file: a folder from before this change. Not reported; retention treats it as today |

One damaged case is not a fault: a crash during the `ended` write cuts the last line. If the `started` line before it is whole, the run
reads as interrupted and only the cut line is ignored.

## 4. Who reads it: one reader, `CfdRunLog`
1. **Start-up** (one call, off the window's thread): surveys the runs root, and for each interrupted run says the design name, the start time and the folder,
   whether or not its project is open. Only when there is one does it scan the distro for the run key (60 s limit, cold start). It stops nothing;
   a solver that is still alive is said. `RecoverInterruptedRunsAsync` becomes this reader.
2. **Its old loop goes.** No sealed row can be non-terminal: the one product writer is line 733, and each of its callers appends a terminal state first
   (Verified by reading all of them). `CheckStore` does admit such a row, so a hand-edited project can hold one; it is then shown by its state, as today.
3. **Retention** never trims a folder that is in flight, interrupted, newer or damaged, in either pass. The recency window stays for folders with no record.
4. **FR-212, the second solve** (step 6): write the start line, then look. If another file under the root is held, the run with the later (`atUtc`, `runId`) ends with
   a refusal that names the first. Two processes with different runs roots do not see each other (G-07).
5. **Resume** appends its `started` line to the same file, and is refused when the file is held, newer or damaged.

**The act of the person.** `cfd-run interrupted --runs <dir> [--close <run-id>]` lists, and closes one run after a clean scan. The folder then falls under the
normal rule. A button in the app is a seam for ST. Until a run is closed its folder is outside the 20 GB cap, and the retention statement says so.

## 5. The log arrives as it is written
The row FR-197 also asks for a log that is not empty before the solver exits. Today `SystemProcessRunner` holds the output in memory until the end.
The runner copies standard output to `log.<app>` as it arrives; at the end the whole file is written as today, so its bytes do not change.

## 6. Older builds, and going back
The project format does not change, so there is no migration. An older build ignores the file (Inferred from `CfdRunRetention.Describe`; shown in the build):
it does not report the run, and its retention can trim an interrupted folder after 3 hours. A rollback loses the protection and no data.

## 7. Surfaces and checks
Store `cfdw-run-log.jsonl` → `CfdRunLog` → pipeline, retention, recovery → `cfd-run interrupted` → the status line at start-up → event `cfd.recover`
(folders read, runs found, milliseconds). Each check is red first:
1. The start line is on disk, with every member, before the fake runner's first output line; `log.simpleFoam` is not empty before the fake exits.
2. A start line that cannot be written: no step starts.
3. A seeded interrupted run of a design that is in no open project is reported at start-up by name.
4. A child process that holds the file reads as in flight; after it is killed, as interrupted.
5. An interrupted folder, older than the window and with the cap passed, is not trimmed; after `closed` it is.
6. A file with version 2 is reported and is the same byte for byte afterwards. So is a damaged one.
7. An `ended` write that fails leaves the result in the ledger.

## 8. For the lens
1. **`closed`:** the ruling asks for an act of the person and names no form. Recommended: this third event from version 1, because a new event later needs version 2.
   *Fallback:* two events, and the act is that the person deletes the folder.
2. **A run that ended and was not saved (Ruling 377, residual risk).** Only the project's ledger can tell, and at start-up no project is open. Recommended: report it when the
   open project holds the run's `acceptedId` and not its `runId`; for any other project claim nothing. That needs a second call where a project opens. *Fallback:* the
   command line only, with `--project <path>`.
3. **The core count.** `nproc` runs in the distro before the folder exists, so before the start line. It is a read that starts no solver. Recommended: accept it.
