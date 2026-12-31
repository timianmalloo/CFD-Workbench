---
id: design-cfd-run-start-record
title: "Design: the start record of a CFD run (FR-197)"
type: design
status: active
owner: "@timianmalloo"
phase: "design, revision 6 — revision 5 was cleared with changes by the Data and Persistence lens (Astra, on 99ae21b2) and built in RL r2; revision 6 takes the reads of the build (020d3722) and is not read again yet"
tags: [cfd, run-loop, persistence, data-model, recovery, retention]
links:
  - { to: design-cfd-run-pipeline, rel: refines }
  - { to: adr-0011-analysis-run-storage, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  One append-only file in the case folder says that a CFD run started and that its work has ended. A run is in flight
  while its process holds a lock on the file, and interrupted when it has a start line, no later line and no holder; a
  Stop whose kill was not confirmed stays interrupted. A file that cannot be judged protects its folder. Start-up, retention and the refusal of a second solve read that one file. The
  project file does not change.
---

# Design: the start record of a CFD run (FR-197)

Authority: Ruling 377 (D1 to D5), amended by Ruling 414 (D1 to D4). Revision 4 takes the sentences of the third read of the Data and Persistence lens (Astra, on `dde5b099`).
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
| `started` | `schemaVersion` 1, `runId`, `atUtc`, `runKey`, `caseModelHash`, `meshHash` (of the mesh settings, not of `polyMesh`), `acceptedId`, `surfaceHash`, `distro`, `designName` (may be null) | after staging, before the first step of the run |
| `ended` | `schemaVersion`, `runId`, `atUtc`, `state`, `code` (may be null) | when the end of the run's work is confirmed, the velocity sample included |
| `unconfirmed` | `schemaVersion`, `runId`, `atUtc`, `step` (`mesh`, `solve` or `sample`) | when the app is done with the run and that scan was not clean, or failed |
| `closed` | `schemaVersion`, `runId`, `atUtc` | only by an act of the person, after a clean scan |

**Write `ended` only after a complete, successful scan in the recorded distro confirms no surviving work for the run key, including after exit code 0.** Exit code 0 says that the launcher ended well, not that every
child did. **Without that confirmation no `ended` line is written and the run stays interrupted.** The `unconfirmed` line then stores the warning and the step. It ends nothing: it only lets start-up tell such a run from a crash.
**What a complete scan is.** Its output ends with a mark that the scan itself prints last. An output that is lost, cut or cannot be read is a failed scan, never "no process". Only the scan's own processes are left out, by their
identity and never by a word in the line, because the case path stands in the solver's arguments and may hold any word.
**What it costs.** A Stop makes this scan already. Every other run gains one: after its last step, before `ended`, with the 2 s limit of a Stop's call. Measured on five live Stops, TERM, the host kill and the clean scan took
0.85 s together at most (`docs/proof/stop-run-timing/`), so one scan is under that; alone it took 146 ms on a warm distro in the live run of this round (2026-12-30, one run). A scan that reaches the limit leaves the run `unconfirmed`. No process is killed after exit code 0.
This path is real (Verified, by reading): after a Stop the pipeline seals `Cancelled` with the words that the kill was not confirmed (480-484, 695), records it (733) and returns; at a time limit it seals
`Failed` in the same way; and a stopped sample is scanned for after the record is sealed, and the answer is dropped (`SampleFlowAsync`, 610-639). A distro that does not answer takes this path every time (step 1 of this round).

**What the ledger says then.** The sealed record keeps its state, `Cancelled` or `Failed`, and its reason: "… The kill inside the solver's Linux system was not confirmed, so the solver may still be running."
Both are true and they answer two questions. The ledger says how the app ended the run and what came of it; the folder says whether the work is known to be over. The project schema gains no state.
For a stopped sample the record is sealed before the sample starts, so it cannot hold the words; the `unconfirmed` line with the step `sample` stores them, and the outcome that the person sees says them.
Start-up says of a run with that line that its end was not confirmed, and at which step.

- **For one `runId`:** exactly one `started`, then at most one of `ended` and `unconfirmed`, then at most one `closed`. **`ended` after `closed` is refused by the writer and is Damaged to a reader.** A `closed` that follows `ended` acknowledges only
  that the run is absent from the open project (section 4, point 2). A run refused before staging has no file.
- **Copies, not second definitions.** The ids come from `model.Inputs`. `designName` is the authored name of that accepted revision, copied when the run starts; it is shown as
  "named … when the run started" and never matched. With no name the text is "a foil with no name". `state` and `code` are copied from the sealed record for the
  report only; the ledger stays the authority. No copy is changed later.
- `distro` is the name that the run's steps were started in. It is never null: the writer refuses such a line, and a file that holds one is damaged. Every later scan for the run looks in that distro and in no other.
- Nothing derived is stored: no *interrupted*, no duration, no process id, nothing about saving. No line is changed or removed.

**Durability.** A line is one write of the complete bytes with its `\n`, then a flush to disk (`Flush(flushToDisk: true)`, as staging does). **The first step starts only after
that flush has returned with success.** A resume keeps the same order: take the file, pass every resume check, append `started`, flush, start. If the write or the flush
fails, the run ends as `Failed` with `CFD-START-RECORD` and starts no step. A line whose flush failed can still be whole in the file, so an `ended` line with that state and code is then written: no step was started,
so there is nothing to scan for, and the folder says what the ledger says. When that write fails too, the folder keeps what is in it and stays protected. **Survival of a power cut is by this design and is not proved:** no check cuts the power.
The record goes into the ledger first, as today, and `ended` follows when the work is over, also when the ledger refused the record. If the `ended` line fails, the result stands in the ledger, an event names the failure, and
the folder reads as interrupted: it is kept, not lost.

**Before the start line** only `nproc` runs of the new run's own work (Ruling 414 D1): it reads, ends by its own limit, and runs before the case folder exists. A second name returns to the Owner.
The gate's scan for an earlier run (section 4, point 7; Ruling 414 D4) also comes before it, and only when an earlier run is not known to be over. Its `ps` is exempt by name (Ruling 423 D1); a third name returns to the Owner.

## 3. Who holds the file, and what a reader may conclude
**The owner is the holder of one byte-range lock** on the file, at a fixed offset far past its end. The writer opens the file for write, sharing read only, takes the lock before its first
line, and keeps it until it has written `ended` or `unconfirmed`. The handle is not inherited by a child. Windows releases the lock when the process ends, also in a
crash, but promises no time. Sleep keeps it (**Inferred**). Only NTFS is qualified for this; network drives are refused already (`RunSetupRefusals.cs` 359-369).
A share mode alone is not used as the sign: a virus scanner or a viewer can cause the same sharing failure.

**A reader never takes the lock.** It opens the file for read, shares read, write and delete, and reads the one locked byte past the end. While an owner lives Windows refuses that read with error 33; with no owner it
returns "end of file". The lines themselves can always be read. A probe on this machine (two processes, 2026-12-30, one run) gave exactly these two answers, before, during and after the owner's life, and of 2,000
starts of a writer beside such a reader none was blocked. A foreign program that does not share write can stop a writer from opening the file: that start is refused as "cannot tell".
**A short foreign hold is waited out.** A virus scanner can keep the file for a moment. Every open of the program tries again for one second, 10 times, 100 ms apart, when Windows says that the file is in use: the append (which reads the lines first), the start-up survey,
the start gate, retention, `--close`, `--delete` and the check of a runs folder. Only after that second is the answer "cannot tell", "in use" or a line that was not written.

**Who takes it.** Four acts do: a run, a trim by retention, `--close` and `--delete`. A reader's answer is advice; each act judges the file again after it has the lock. An act tries for the lock 10 times, 100 ms apart, then gives up
and says that the folder is in use: retention skips the folder, the others refuse. So two acts can delay each other by one second, and a reader delays nobody.
**Order of locks:** the root's (`cfdw-start.lock`, section 4) before a case's, never the reverse. Only a start takes both. No act takes two case locks at once.

The first row that fits is the answer:

| State | Condition | What it does |
|---|---|---|
| **Cannot tell** | the file cannot be opened or read, or the read of the locked byte fails in any other way (a drive that is away, no access, a foreign handle) | protects the folder; refuses a second start; reported |
| **In flight** | the read of the locked byte gives error 33 | protects; refuses a second start |
| **Newer** | any line, whole or torn, shows a `schemaVersion` above 1 | protects; refuses a second start; never written; reported |
| **Damaged** | no whole `started` line; or a whole line that does not parse, lacks a member, has an unknown `event`, breaks the order of section 2, or has a `runKey` unlike its folder; or a torn line that does not begin with `{"schemaVersion":1,`; or an empty file | protects; refuses a second start until it is known to be safe (below); never written; reported |
| **Interrupted** | a `started` line whose run has no `ended` and no `closed` line | protects; reported with the design |
| **Closed after an interruption** | `started` and `closed`, no `ended` | never shown as finished |
| **Ended** | `started` and `ended` | |

**When a damaged file is safe.** Its solver can live on like that of an interrupted run, so the file is read again for one thing: where each run in it was started. Each line that can be read and says `started` gives a distro
and a run key, also when it lacks another member or breaks the order. A line that can be read and names another event hides no start, but for one that stands before every start line: the start that it belongs to is gone, so its place is not known. A torn line that begins as one of ours hides none either: a step starts only after its line is whole on the disk.
- **The run key must be the name of the folder.** Where a start line has another one, one of the two was changed. A scan for the wrong key finds nothing beside a solver that lives, so that line is a place that nobody knows.
- With every line accounted for, each distro is scanned for its run key. A live process or a failed scan refuses the start and `--delete`; clean scans let both go on. With no start at all, nothing had started and nothing is scanned.
- A line that cannot be read may hide a start in another distro, and so may a tail that is not ours, such as the zero bytes that a power loss can leave. No scan can settle that, so both are refused, and the words say to remove the folder by hand. The same words stand for a newer file at a start.

**One rule for the 20 GB cap: a folder is free for retention when every run in its file has an `ended` or a `closed` line, and no other act holds the lock.** Retention's own lock does not count when it judges again. Every other folder with a file is outside the cap, and the retention
statement says how many are. No file means a folder from before this change: not reported, and treated as today.
**In flight is about the app, not the solver.** A solver can outlive its app, so an interrupted run is always scanned, in its own distro, before anything acts on it.

**A torn line (no `\n` at the end). Chosen: nothing is ever appended to such a file.** The two reads differ here. With a newline added before the next append, a cut line becomes a
line like any other in the middle of the file, and each later reader must tell it from damage. Without an append the file stays as the crash left it and there is one rule. The price is that such a run cannot be closed, only
deleted. A torn line never starts, ends or closes a run:

| Torn | Read as | Then |
|---|---|---|
| the first `started` | Damaged. No step had started, because the flush comes first | `--delete`, by folder name; no scan is needed |
| a resumed `started` | the earlier run keeps its state. The resume had started no step | no more resumes here; run again, or `--delete` |
| `ended` | Interrupted. The ledger has the result if the app lived on. **A solver may still live**: a cut line confirms nothing | `--delete`, after its scan; `--close` is refused |
| `unconfirmed`, `closed` | the run keeps its state | as for `ended` |
| any line that shows a higher version | Newer, never read as nothing | every act is refused; the newer build judges it |

## 4. Who reads it: one reader, `CfdRunLog`
1. **Start-up** (one call, off the window's thread) surveys the runs root. For each interrupted run it says the design, the start time and the folder, whether or not its project is open.
   Only when there is one does it scan that run's distro for its run key (60 s limit, cold start). It stops nothing; a solver that is still alive is said. It claims nothing about saving.
   `RecoverInterruptedRunsAsync` becomes this reader.
2. **When a project opens** that holds the `acceptedId` of an ended run and not its `runId`, the report says **"finished, absent from this project"** (Ruling 414 D2). It is derived at each open and never
   stored; a `closed` line ends it. It never says lost or unsaved, and claims nothing of another project: a copy can share the id.
3. **The old loop over the ledger goes.** No sealed row can be non-terminal: the one product writer is line 733, and each caller of `PersistTerminal` appends a terminal state first
   (Verified by reading all of them). `CheckStore` admits such a row, so a hand-edited project can hold one; it is then shown by its state, as today.
4. **Retention** takes the lock of a case file, judges it again with its own lock left out, trims, and only then lets go, so the state at the survey never decides. A folder that is not free by the rule of section 3 stays, in both passes.
   The recency window stays for folders with no record.
5. **The acts of the person:** `cfd-run interrupted --runs <dir> [--close <run-id> | --delete <run-id or folder name>]`. Without an act it lists every run that is interrupted and every file that is newer, damaged or unreadable, with its folder.
   - **`--close`** takes the lock, judges again, scans the run's distro for the run key, appends, flushes. It is for an interrupted run, and for an ended run that point 2 reports.
   - **`--delete`** takes the lock and judges again. **Before deleting a folder, scan every distinct recorded distro for its run key and refuse if any required identity or scan is uncertain.** Then it removes the case folder, the log file last, so that a deletion that is cut off still protects and still reads as it did. It removes the results in the folder too, and its first line says so.
     It is for a file that is interrupted, closed or damaged, or that has a torn line. The lock is let go only to remove the log file itself; by then the case is gone, so no start can use the folder.
   - Both refuse, change no byte and say why: a file in flight, one that cannot be judged, a newer version, a live process, and a scan that fails. A damaged file is deleted when every start in it can be read and scanned
     (section 3); else `--delete` refuses and says to remove the folder by hand.
6. **Two starts in one folder:** the lock decides. A new run also needs a new folder (staging refuses one that exists); a resume that does not get the lock is refused and appends nothing. No time stamp is compared.
7. **FR-212, a second solve under one runs root** (step 6). A start takes a lock on `cfdw-start.lock` in the root, then looks, then takes its own case lock and writes its start line, then lets the root go. It tries for the root
   50 times, 100 ms apart, then refuses and says that another start is being checked; a scan in the other start can take 60 s. The file is a gate and records nothing, so it is no second marker. Under it: a run that another process holds, or a file that cannot be judged, refuses the solve and is named; a run of this very process is live and known, and is let be, but an act of this process (a close, a deletion, a trim) that holds a file is not a run and is waited for like any other holder; each interrupted run, and each run of a damaged file, is scanned in its distro, and a live solver
   or a failed scan refuses, with the run or the reason (Ruling 414 D4). With no interrupted run nothing is scanned. Two different runs roots do not see each other (G-07).
   **Where it looks:** at most five folders deep, whatever the folders are called, because the person chooses the root. A case could be chosen as a root before this round, so the search goes on below a case and counts five again from there. Only the rank folders of a case are not entered.
   **A new root inside a case is refused** (`CFD-SETUP-RUNS-FOLDER`), before anything is written: from the root upwards, the first folder with a run log or a `system/controlDict` is named, with that file.
   A log alone that is empty, or holds only the cut beginning of a first start line, makes no case: a stray file in a high folder would else lock a person out of every solve below it. Any other log alone makes a case. One that cannot be opened, is damaged or is of a later version still refuses,
   and the words say to look at it and to move or remove it if no run belongs to it. **Only this refusal is relaxed:** a removal stops at every log, also an empty or unreadable one, because an error there costs a live run. A root that main admitted there stays on the disk. So retention removes no
   folder in which a run log stands, at any depth, and `--delete` refuses a folder that holds another run's folder.
8. **What releases a refused start.** Every state that refuses a start has an act of a person that ends the refusal, and the words of the refusal name it. Removing a folder by hand is always the last way.

| The start is refused because | Released by |
|---|---|
| a run of another program is in flight | the end of that run, or its Stop |
| an act or a foreign program holds the file, or it cannot be read | closing that program; else by hand |
| another start is being checked in this root | the end of that check, in a minute |
| the file is newer | by hand (or the newer build) |
| the file is damaged and a place is not known: a line that cannot be read, no distro, another run key | by hand |
| the file is damaged, every place is known, and a process lives | the end of that process; then the start goes on, or `--delete` |
| the file is damaged, every place is known, and the distro does not answer | the distro answers again; else by hand |
| a run is interrupted and a process of it lives | the end of that process; then the start goes on, or `--close`, or `--delete` |
| a run is interrupted and the distro does not answer | the distro answers again; else by hand |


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
2. A write that fails and a flush that fails each start no step. After the flush the log reads ended, `Failed`, `CFD-START-RECORD`; the next start goes on and looks for no process.
3. The processes started before the start line are `nproc` and, beside an earlier run that nothing says is over, the `ps` of the gate; nothing else. The first process of a mesh sees the whole line.
4. A child process that holds the lock reads as in flight; killed, as interrupted. A foreign handle that shares nothing reads as cannot tell; a foreign reader changes no answer. A writer starts beside a reader in a loop and is never blocked.
5. Torn `started`, resumed `started`, `ended`, `unconfirmed`, `closed` and a torn line of version 2: each gives its row of section 3, no append is made, and the file is the same byte for byte.
6. An interrupted run of a design in no open project is reported at start-up by name; one with no name gets its text.
7. An interrupted folder older than the window, with the cap passed, is not trimmed, also when it became interrupted after the survey; after `closed` it is. One closed and one interrupted run in a file: kept.
8. The **base build** on a root with a held, an interrupted and a version-2 file does what section 6 says; the receipt cites its code.
9. `--close` and `--delete`, each with a planted live process, with a scan that fails and on a version-2 file: refused, same bytes, folder there. A closed interrupted run is not shown as finished. An `ended` after `closed` is refused.
   An `unconfirmed` after `closed`, a repeated `unconfirmed`, and `ended` and `unconfirmed` in either order are refused by the writer and Damaged to the reader.
10. A project with the accepted id and without the run id shows the line of point 2; after `closed` it does not; a project without that id shows nothing.
11. Two resumes of one folder at once: one starts, one is refused. In step 6: two starts under one root, whatever their time stamps; an interrupted run with a planted live solver refuses a solve by name.
12. An `ended` write that fails leaves the result in the ledger. A failed `unconfirmed` write leaves the run interrupted and protected, reports the write failure and preserves the sealed result.
13. A Stop, a time limit and a stopped sample, each on a distro that answers no call: the ledger holds the sealed record, with the words that the end was not confirmed for the first two; the file holds an `unconfirmed` line with
    the step, for the sample too, and no `ended` line; retention with the cap passed keeps the folder, and a second
    solve is refused by name. Start-up names the step. The same three with a clean scan write `ended`.
14. The scan asks the distro of the start line, not the one that the setup names now. A file with runs in two distros: `--delete` scans both, and one that fails refuses.
15. A child that lives on after exit code 0, a solver whose case path holds the word `pkill`, and a scan whose output was lost or cut: no `ended` line in any of them, and `--close` and `--delete` refuse.
16. A solve beside a damaged file: a start line and then a line cut before its version; a start line that lacks a member beside one in another distro. Live and unanswered refuse, clean starts, and every distro is asked. A line that
    cannot be read, a start with no distro and a newer file refuse by hand. `--delete` answers in the same way.
17. A solve while a deletion of this same process holds an interrupted folder and waits for its scan, with the solver alive: refused.
18. A root, a run folder and a `runs` folder that hold a folder named `system` or `constant`: every run below is found. An ended case as the root, and below another root, with a run in each of the two layouts inside it: found from both.
19. The table of section 4, point 8, row by row: refused with the words of the way on; the act; then the start goes on.
21. A root in a case folder and in each of its parts is refused by the name of the case, in all three places where a root is named, and no folder is made. Retention, with the cap passed, keeps a rank and a time in which a run log stands and trims the rest;
    `--delete` of the outer case is refused.
22. An empty log two folders above the root, and a first start line cut off: admitted. A line that is not one, zero bytes, a last line without its start, a later version, and a file that another program keeps closed: refused with the words. An empty and an
    unreadable log below a rank or a time stop retention and `--delete`.
20. A run to exit code 0 on the product's own substrate: a whole list writes `ended`; the key in the list, a cut list, a lost list and no answer write `unconfirmed`; that call has 2 s.

## 8. Settled by Ruling 414
`nproc` is exempt by name (D1). A finished run is reported against the project that opens, never as unsaved (D2). `closed` exists from version 1 and is not the end of the solver (D3). A second solve scans the interrupted
runs first (D4); if step 6 leaves the round, that goes with FR-212 as P1. The two calls in the app, at start-up and at the open of a project, are the last code commit.
