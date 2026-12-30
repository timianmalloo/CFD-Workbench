---
id: design-cfd-run-start-record
title: "Design: the start record of a CFD run (FR-197)"
type: design
status: proposed
owner: "@timianmalloo"
phase: "design, revision 2 — waits for the read of the Data and Persistence lens (Astra); nothing is built"
tags: [cfd, run-loop, persistence, data-model, recovery, retention]
links:
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: adr-0011-analysis-run-storage, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  One append-only file in the case folder says that a CFD run started and how it ended. A run is in flight while its
  process holds a lock on the file, and interrupted when it has a start line, no later line and no holder. A file that
  cannot be judged protects its folder. Start-up, retention and the refusal of a second solve read that one file. The
  project file does not change.
---

# Design: the start record of a CFD run (FR-197)

Authority: Ruling 377 (D1 to D5), amended by Ruling 414 (D1 to D4). Revision 2 answers both reads of the Data and Persistence lens on `54f302d6`.
**Verified** means that the code was opened at `d65e1759`; line numbers are from there. **Inferred** means that no run has shown it yet.

## 1. The problem
A run is recorded once, at its end, in memory (`CfdCasePipelineService.PersistTerminal`, 711-742). A crash leaves a folder
that nothing reads. `RecoverInterruptedRunsAsync` (424) has no caller and no test, and reads a ledger that died with the process.

## 2. The file
**Name and place:** `cfdw-run-log.jsonl` in the case folder, `<runs root>/<run folder>/runs/<run key>/` (`cfd-run run`: `<--runs>/runs/<run key>/`).
UTF-8, one JSON object for each line, `schemaVersion` first, `\n` at the end.
**Grain: one line is exactly one lifecycle event of one run in one case folder.** A resume adds a second run to the same file.

| `event` | Members, all required | Written |
|---|---|---|
| `started` | `schemaVersion` 1, `runId`, `atUtc`, `runKey`, `caseModelHash`, `meshHash` (of the mesh settings, not of `polyMesh`), `acceptedId`, `surfaceHash`, `designName` (may be null) | after staging, before the first step of the run |
| `ended` | `schemaVersion`, `runId`, `atUtc`, `state`, `code` (may be null) | when the record is sealed, before it goes into the ledger |
| `closed` | `schemaVersion`, `runId`, `atUtc` | only by an act of the person, after a clean scan |

- **For one `runId`:** exactly one `started`, then at most one `ended` and at most one `closed`. An `ended` line is written only after that run's `started` line.
  A run refused before staging has no file.
- **Copies, not second definitions.** The ids come from `model.Inputs`. `designName` is the authored name of that accepted revision, copied when the run starts; it is shown as
  "named … when the run started" and never matched. With no name the text is "a foil with no name". `state` and `code` are copied from the sealed record for the
  report only; the ledger stays the authority. No copy is changed later.
- Nothing derived is stored: no *interrupted*, no duration, no process id, nothing about saving. No line is changed or removed.

**Durability.** A line is one write of the complete bytes with its `\n`, then a flush to disk (`Flush(flushToDisk: true)`, as staging does). **The first step starts only after
that flush has returned with success.** A resume keeps the same order: take the file, pass every resume check, append `started`, flush, start. If the write or the flush
fails, the run ends as `Failed` with `CFD-START-RECORD` and starts no step. **Survival of a power cut is by this design and is not proved:** no check cuts the power.
If the `ended` line fails, the result stands in the ledger, an event names the failure, and the folder later reads as interrupted: it is kept, not lost.

**Before the start line** only `nproc` runs (Ruling 414 D1): it reads, ends by its own limit, and runs before the case folder exists. A second name returns to the Owner.

## 3. Who holds the file, and what a reader may conclude
**The owner is the holder of one byte-range lock** on the file, at a fixed offset far past its end. The writer opens the file for write, sharing read only, takes the lock before its first
line, and keeps it to the end of the run, the velocity sample included. The handle is not inherited by a child. Windows releases the lock when the process ends, also in a
crash. A probe with two processes on this machine showed it: the second got lock error 33 while the first lived, and the lock at once after the first was killed
(2026-12-30, one run; Windows promises no time). Sleep keeps it (**Inferred**).
A share mode alone is not used as the sign: a virus scanner or a viewer can cause the same sharing failure. A foreign reader never takes this lock, and the lock lies outside the text, so our readers do not block the
writer and the writer does not block them. A reader opens for read and shares read, write and delete. A foreign program that does not share write can stop a writer from opening the file: that start is refused as "cannot tell".

A reader tests by trying the lock itself, three times, 100 ms apart. It judges the lines only while it has the lock. The first row that fits is the answer:

| State | Condition | What it does |
|---|---|---|
| **Cannot tell** | the file cannot be opened or read, or the lock fails for any reason but a holder (a drive that is away, no access, a foreign handle) | protects the folder; refuses a second start; reported |
| **In flight** | the lock is held | protects; refuses a second start |
| **Newer** | any line, whole or torn, shows a `schemaVersion` above 1 | protects; never written; reported |
| **Damaged** | no whole `started` line; or a whole line that does not parse, lacks a member, has an unknown `event`, breaks the order of section 2, or has a `runKey` unlike its folder; or a torn line that does not begin with `{"schemaVersion":1,`; or an empty file | protects; never written; reported |
| **Interrupted** | a `started` line whose run has no `ended` and no `closed` line | protects; reported with the design |
| **Closed after an interruption** | `started` and `closed`, no `ended` | released; never shown as finished |
| **Ended** | `started` and `ended` | released |

No file means a folder from before this change: not reported, and retention treats it as today. A folder is released only when **every** run in its file is ended or closed.
**In flight is about the app, not the solver.** A solver can outlive its app, so an interrupted run is always scanned in the distro before anything acts on it.

**A torn line (no `\n` at the end). Chosen: nothing is ever appended to such a file.** The two reads differ here. With a newline added before the next append, a cut line becomes a
line like any other in the middle of the file, and each later reader must tell it from damage. Without an append the file stays as the crash left it and there is one rule. The price is small: a line has a few hundred
bytes, so a tear needs a crash or a full disk inside that one write. A torn line never starts, ends or closes a run:

| Torn | Read as | Then |
|---|---|---|
| the first `started` | Damaged. No step had started | the person deletes the folder |
| a resumed `started` | the earlier run keeps its state. The resume had started no step | no more resumes here; run again |
| `ended` | Interrupted. The ledger has the result if the app lived on | the person deletes the folder; `closed` is refused |
| `closed` | the run keeps its state | as above |
| any line that shows a higher version | Newer, never read as nothing | the person deletes the folder, or opens it with the newer build |

## 4. Who reads it: one reader, `CfdRunLog`
1. **Start-up** (one call, off the window's thread) surveys the runs root. For each interrupted run it says the design, the start time and the folder, whether or not its project is open.
   Only when there is one does it scan the distro for that run key (60 s limit, cold start). It stops nothing; a solver that is still alive is said. It claims nothing about saving.
   `RecoverInterruptedRunsAsync` becomes this reader.
2. **When a project opens** that holds the `acceptedId` of an ended run and not its `runId`, the report says **"finished, absent from this project"** (Ruling 414 D2). It is derived at each open and never
   stored; a `closed` line ends it. It never says lost or unsaved, and claims nothing of another project: a copy can share the id.
3. **The old loop over the ledger goes.** No sealed row can be non-terminal: the one product writer is line 733, and each caller of `PersistTerminal` appends a terminal state first
   (Verified by reading all of them). `CheckStore` admits such a row, so a hand-edited project can hold one; it is then shown by its state, as today.
4. **Retention** takes the lock of each case file, judges it again, deletes, and only then releases, so the state at the survey never decides. A folder that is not released stays, in both passes.
   The recency window stays for folders with no record.
5. **`closed`** is written under the same lock: judge again, scan the distro for the run key, append, flush. A live process or a failed scan writes nothing and says so. It is for an interrupted run, and for an ended run
   that point 2 reports. The form is `cfd-run interrupted --runs <dir> [--close <run-id>]`, which also lists the newer, damaged and unreadable files with their folders. A button in the app is a seam for ST.
   Until a run is closed its folder is outside the 20 GB cap, and the retention statement says so.
6. **Two starts in one folder:** the lock decides. A new run also needs a new folder (staging refuses one that exists); a resume that does not get the lock is refused and appends nothing. No time stamp is compared.
7. **FR-212, a second solve under one runs root** (step 6). A start holds a short lock on `cfdw-start.lock` in the root while it looks and until its own start line is on disk and its run lock is taken; then it lets go.
   The file is a gate and records nothing, so it is no second marker. Under it: a run in flight or a file that cannot be judged refuses the solve and is named; each interrupted run is scanned, and a live solver
   or a failed scan refuses, with the run or the reason (Ruling 414 D4). With no interrupted run nothing is scanned. Two different runs roots do not see each other (G-07).

## 5. The log arrives as it is written
FR-197 also asks for a log that is not empty before the solver exits. Today `SystemProcessRunner` holds the output in memory until the end. The runner copies standard output to `log.<app>` as it
arrives; at the end the whole file is written as today, so its bytes do not change.

## 6. Older builds, and going back
The project format does not change, so there is no migration. The base build does not know the file: its retention reads it only for its age and deletes only mesh and field folders
(Verified, `CfdRunRetention.cs` 96-97, 141-142), so it can trim an interrupted folder after 3 hours, and it reports nothing. A rollback loses the protection and no record. Check 8 shows this.

## 7. Surfaces and checks
Store `cfdw-run-log.jsonl` → `CfdRunLog` → pipeline, retention, recovery → `cfd-run interrupted` → the status line at start-up and at the open of a project → event `cfd.recover`
(folders read, runs found by state, milliseconds). Each check is red first:
1. At the fake runner's first step the start line is on disk, whole, with every member and its `\n`, and the flush came before the step; the same on a resume. `log.simpleFoam` is not empty before the fake exits.
2. A write that fails and a flush that fails each start no step.
3. The processes started before the start line are `nproc` and nothing else.
4. A child process that holds the lock reads as in flight; killed, as interrupted. A foreign handle that shares nothing reads as cannot tell; a foreign reader changes no answer.
5. Torn `started`, resumed `started`, `ended`, `closed` and a torn line of version 2: each gives its row of section 3, no append is made, and the file is the same byte for byte.
6. An interrupted run of a design in no open project is reported at start-up by name; one with no name gets its text.
7. An interrupted folder older than the window, with the cap passed, is not trimmed, also when it became interrupted after the survey; after `closed` it is. One closed and one interrupted run in a file: kept.
8. The **base build** on a root with a held, an interrupted and a version-2 file does what section 6 says; the receipt cites its code.
9. `closed` with a planted live process, and with a scan that fails: refused, same bytes. A closed interrupted run is not shown as finished.
10. A project with the accepted id and without the run id shows the line of point 2; after `closed` it does not; a project without that id shows nothing.
11. Two resumes of one folder at once: one starts, one is refused. In step 6: two starts under one root, whatever their time stamps; an interrupted run with a planted live solver refuses a solve by name.
12. An `ended` write that fails leaves the result in the ledger.

## 8. Settled by Ruling 414
`nproc` is exempt by name (D1). A finished run is reported against the project that opens, never as unsaved (D2). `closed` exists from version 1 and is not the end of the solver (D3). A second solve scans the interrupted
runs first (D4); if step 6 leaves the round, that goes with FR-212 as P1. The two calls in the app, at start-up and at the open of a project, are the last code commit.
