---
id: design-local-app-record
title: "Design: the local app record (FR-006)"
type: design
status: active
owner: "@timianmalloo"
phase: "design, revision 3 - slice 1 built and mended after the Privacy lens and GPT-6.3 Astra (on ae4de6e8d); third round after two reads of c37f8c0ad (Astra: block; Privacy lens: pass with conditions); not read again yet"
tags: [desktop, observability, telemetry, privacy, crash]
links:
  - { to: rulings, rel: depends-on }
  - { to: design-cfd-run-start-record, rel: relates-to }
  - { to: design-guided-solver-setup, rel: relates-to }
  - { to: proof-track-u-stall-wait, rel: depends-on }
  - { to: proof-desktop-native-crash, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  One small JSONL file on the person's own computer says how the app started, ended, crashed and paused, how long drags
  took, and what each 3D run cost. It holds codes and numbers only, is written off the UI thread, has a size cap and can
  be turned off. No new dependency and no minidump.
---

# Design: the local app record (FR-006)

Authority: Ruling 441 (part D7), Ruling 376 (part D1). Code was opened at `d69928f8`; paths are under `src/CfdWorkbench.*`. **Inferred** means that no run has shown it yet.

## 1. What the app records today

| Source | Holds | Lost |
|---|---|---|
| `Desktop/Shell/ShellEvents.cs:40-53` | last 256 shell events; drag p95 (`WorkbenchController.cs:4190`) | at exit or crash |
| `Core/AuthoringSession.cs:256-272` | last 256 session events; setup and CFD figures (`:4167`) | when the project closes |
| `Desktop/Program.cs:41-46` | unhandled exception: code and type on stderr, exit 70 | a windowed app shows no stderr |
| `Persistence/WorkbenchAuditLogStore.cs:169` | **on disk:** what the person did, prompts included | has no crash, pause or launch; no size cap |
| `Analysis/SolverSetup/SetupFactStore.cs:38` | **on disk:** each setup step, cause, exit code, redacted output (`SetupExecutor.cs:939-945`) | an exception outside a step |
| `Analysis/CfdRun/CfdRunLog.cs:57`; run ledger (`Core/CfdRun/CfdRunRecords.cs:105`) | **on disk:** start and end; time, CPU, peak memory | the cost, if the project is not saved |

So the row is right for crashes, pauses and launches; a failed setup step is already on disk. Nothing handles an unobserved task or a dispatcher exception, and no listener reads the meters.

## 2. Questions, and the line that answers each

**One line is one thing that happened in one app process.** Each has `v`, `atUtc`, `session` (random for each start), `seq`, `event`. A value not measured is left out, never zero.

| Question | `event` and fields |
|---|---|
| Did it crash, and where? | `app.crash`: exception type, HResult, contract code, up to 20 frames (method, IL offset), last event before |
| Did it vanish? | `session.lost`, written at the next start for a session with no `session.end` whose process is gone and whose marker is still there: native crash, kill or power loss, and it cannot tell which. With no marker the line is `session.unknown`: the app came to its end, and the end line could not be written |
| Did background work fail? | `task.unobserved`: as a crash. It comes after a garbage collection, so its time is late |
| Why did it freeze? | `ui.gap`: length, the UI thread's wait reason, CPU time, GC pause, the three longest operations that ended in it |
| Is dragging slow? | `gesture.end`: frames, update and estimates p95. `view.navigate.end`: render p95 |
| Is starting slow? | `app.launch`: process start to window and to first frame; time since boot |
| What failed in setup? | `setup.fault`: an exception outside a step. Steps stay in `setup-facts.jsonl` and are not copied |
| Why was the 3D run slow or dead? | `cfd.run`: a pointer only (run key, state, code). The figures are in the metrics file of the run folder (Ruling 376, part D1; slice 3) |
| Is the record whole? | `session.start` (versions, architecture, process id and start time), `session.end` (written, dropped, failed, suppressed) |

**Known gap:** `gesture.end` carries no render time, so it is not all that the eye sees. Other branches hold `WorkbenchController.cs`; the field follows later.

## 3. Parts, and what each reuses

- **File:** `%LOCALAPPDATA%\CFD Workbench\app-record\app-record.jsonl`. At 1 MiB it replaces `app-record.1.jsonl`: 2 MiB at most, over both files. When another program holds the older file, new lines are not written, and they are counted. Private folder by the existing `WindowsNative.EnsurePrivateDirectory`.
- **Writer:** a bounded `Channel` (512) and one background task, a batch each second, `System.Text.Json`. A full channel drops and counts. Two windows can be two processes: a writer opens the file so that no other writer can, and holds it over the append and the rename. A failed write never reaches the person's work. At a rotation the start line of each session with no end is written again into the new file, so that a live session does not drop out. Each session has an empty marker file `open-<session id>`, removed first at its end: removing it needs no room on the disk and no hold on the record.
- **The app comes first:** with the record failing at any point, the app's behaviour and exit code are those of an app without one. The exit handler is installed before the record starts, and each way into the record is contained.
- **Crash:** a callback in `StartupFailure.Install`, before `Environment.Exit`, signals a thread that was started with the record; that thread takes the last event, reads the stack, empties the channel and flushes to disk. The app's thread only signals and waits, 500 ms at most. `Dispatcher.UnhandledException` (present in the pinned Avalonia 11.3.14) and `TaskScheduler.UnobservedTaskException` only record; behaviour does not change. One exception object gives one line.
- **Pauses:** a background loop posts one probe to the dispatcher each 100 ms, never two at once. After **250 ms** (track U's line, which caught the 275 to 330 ms stalls) it samples `ProcessThread.WaitReason`, which named those stalls as a sleep. Operations come from the two rings. A gap is also written at 5 s while it lasts, so a frozen app that is killed leaves a line. If the loop itself woke late, the line says `machine` (sleep or starvation). At most 20 lines a minute; the rest are counted.
- **Launch:** `Process.StartTime`, `Opened`, `TopLevel.RequestAnimationFrame`.
- **3D runs:** a metrics file in each run folder, from the app and the command line alike, and one pointer line here. It has its own design, OpenFOAM first and SU2 in mind; `CfdCasePipelineService.cs` is held by another branch until it joins.
- **No minidump.** A full dump of the Desktop harness was 0.9 to 1.3 GB, and would hold the brief and any key in memory. A small one still carries stacks, and a broken process would write it. For a native crash the record has only `session.lost`; ProcDump stays the tool.
- **No new dependency.** Nothing is exported, so OpenTelemetry has no work here.

## 4. Privacy

- Nothing is sent; no part opens a connection.
- **Only what the product knows.** No free-text field. A code is written only when it is in the product's own list (`AppRecordCodes.cs`, held to the source by a check); a type or method name only when it is of a loaded type of the product, .NET or the UI toolkit; the last event only from its list; a session id only as 32 hex digits. Anything else is `unlisted`. The method that queues a line is not public, and it does not keep a caller's text for a type or a frame. `CfdTelemetry.Outcome` can hold a sentence (`CfdCasePipelineService.cs:825`) and is not copied.
- No path, user name or computer name is recorded, so no home path needs shortening. The existing `ScrubSensitiveText` runs on each line as a second guard.
- **Switch:** on by default. A file named `off` in the folder stops it; it is read before each write, so damaged preferences do not matter. When it cannot be read, nothing is written. About gets a tick box, **Open folder** and **Delete the record**.
- **About says** (the Privacy lens, slice 4): what is kept (starts, crashes, error types and codes, times, app and Windows version); "no name, file, design or text of yours; nothing is sent"; where the file is and its size limit; how to turn it off and delete it; that it stays after uninstall; that sending it later is your own act.
- The switch does not cover the audit log, which holds prompts and has no cap: a finding for its own row. The threat model's crash rule (type and code only) gains "frames without paths, on local disk".

- **Known limits of `session.lost`:** on a disk that is read-only from before the end until after the next write, the marker cannot be removed and a clean end is called lost. A process number that is used again within 2 s of the same start time, or a process that may not be read, is not called lost. Sleep and clock changes have no rule of their own.

## Privacy analysis (LINDDUN-lite)

**Flow.** The app writes to a folder in the person's own local app data. Nothing in the app reads the record except the app itself at its
next start, to judge earlier sessions. Nothing sends it. It leaves the computer only if the person copies the file, or if a backup or
sync tool of theirs takes the folder.

**What the times say.** Every line has a UTC time, and a session has a start and an end. A reader of the file can tell on which days and
at what hours the person used the app, for how long, and when it failed. That is a picture of a person's working hours. The 2 MiB cap
bounds how far back it goes; with a few lines a day that can be years, because there is no age limit yet.

| Data flow / category | LINDDUN finding | Disposition | Control / rationale | Retention & rights path |
|---|---|---|---|---|
| Local app record: times of each start, end and crash | L / I: they show when and how long a person works | mitigate | on this computer only; private folder; off switch by a file named `off`; no name of a person, computer or file | 2 MiB over two files, oldest dropped; **residual:** no age limit |
| Local app record: session id, process id, app, Windows and runtime versions | L: lines of one run can be joined; versions are a weak device trait | accept | the id is random at each start and names nobody | as above |
| Local app record: exception type, error code, frames, last event | D: a file, foil or person's name could ride in a text value | mitigate | only names of loaded types of the product, .NET and the UI toolkit, codes from the product's list and events from a list; anything else is `unlisted`; no message, path or file name has a field | as above |
| Markers `open-<session id>` | L: one empty file for each session that has not ended | accept | empty; named by the random id; removed at the end of the session or when the next start judges it | removed with the folder |
| The record as a whole | U: the person does not know that it is kept | mitigate, **open** | the About page is slice 4: it says what is kept, switches it off, opens the folder and deletes the record. It blocks a release | delete the folder by hand until then |
| The record as a whole | N: retention without a limit of age, and a file that stays after uninstall | **open** | rows: a 30 day age limit; uninstall removes the folder or says that it stays | as above |
| A request to send the file | D / N: a new flow with a new purpose | not built | no code sends it. Before anybody is asked to send it: a stated purpose and receiver, a preview of the exact lines, the person's own act each time, and a retention period at the receiver | none |

**The rest that is left.** A product code or type name says which feature the person used. A crash in a library outside the list is
`unlisted`, so its type is lost to us. A backup of the local app data keeps older copies.

**Tests.** `AppRecord_TextValues_AreCodesOnly`, `AppRecord_AFoilNameAsCodeOrLastEvent_IsNotKept`, `AppRecord_NamesMadeAtRunTime_AreNotKept`,
`AppRecord_ProductCodes_AreThoseOfTheSource`, `AppRecord_PlantedCrash_LeavesOneLineWithTypeAndFrames` (no message),
`AppRecord_OffFile_StopsTheWriting`, `AppRecord_SwitchThatCannotBeRead_WritesNothing`, `AppRecord_Cap_KeepsTwoSmallFilesAndTheNewestLine`,
`AppRecord_ReviewAndSmokeStarts_KeepNone`. **Not tested:** that no part of the app opens a connection for the record (by reading the
code only), and the rights of the folder on Windows.

## 5. Cost on the UI thread

It builds a small record and calls `TryWrite`: no file, JSON or lock on a file, except in a crash. Slice 1 is measured in `docs/proof/local-app-record/README.md`. Slice 2 adds the probe, so it measures held-drag p95 and idle CPU in on/off pairs; if idle cost shows, the probe stops while the window is minimised.

## 6. Slices

| Slice | Content and files | Check, red first |
|---|---|---|
| **1**, small | File, cap, `off`, `session.*`, `app.crash`, `task.unobserved`. New `Persistence/AppRecord.cs`; `Program.cs` | A planted crash in a child leaves one line with type and frames, and its message's marker path is nowhere in the folder; without the sink it fails. A killed child gives `session.lost`. Two processes lose no line. The cap holds. `off` writes nothing |
| 2 | `app.launch`, `ui.gap`, drags. New `Desktop/Shell/DispatcherWatch.cs`; `ShellEvents.cs`, `MainWindow.axaml.cs` | A planted 400 ms sleep gives one gap that names the sleep; a busy loop gives another reason; no plant, no gap |
| 3 | The metrics file of a run and its pointer line; `setup.fault`. A design of its own first | On a fake substrate a completed, a failed and a cancelled run each leave the file, from the app and the command line |
| 4 | About controls. `App.axaml.cs`, `DESIGN.md` | The tick box writes `session.end`, then makes the `off` file, so that the session is not called lost when the record is turned on again; no line follows; Delete leaves no record |

Only `Program.Main` turns the record on, so no harness writes to the real folder; the planted child gets a scratch folder through `CFDW_APP_RECORD_DIR`. A review or smoke start keeps no record unless that variable names a folder.

## 7. Decided (2026-12-31, by the coordinator)

1. **No minidump.** A later slice, off by default, only if a crash stays unexplained. The wording of the row is not followed there.
2. **Ruling 376 (part D1) stays:** the figures of a run go into its run folder; this record holds the pointer.
3. **On by default**, local only, with the switch in About. Slice 4 uses COPY-2700 to COPY-2719.
