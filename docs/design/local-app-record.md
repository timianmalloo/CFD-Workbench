---
id: design-local-app-record
title: "Design: the local app record (FR-006)"
type: design
status: active
owner: "@timianmalloo"
phase: "design, revision 3 - slice 1 built and mended after the Privacy lens and GPT-6.3 Astra (on ae4de6e8d); the second round is built and run; not read yet"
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
| Did it vanish? | `session.lost`, written at the next start for a session with no `session.end` whose process is gone: native crash, kill or power loss, and it cannot tell which |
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
- **Writer:** a bounded `Channel` (512) and one background task, a batch each second, `System.Text.Json`. A full channel drops and counts. Two windows can be two processes: a writer opens the file so that no other writer can, and holds it over the append and the rename. A failed write never reaches the person's work.
- **The app comes first:** with the record failing at any point, the app's behaviour and exit code are those of an app without one. The exit handler is installed before the record starts, and each way into the record is contained.
- **Crash:** a callback in `StartupFailure.Install`, before `Environment.Exit`, reads the stack, empties the channel and flushes to disk on another thread; the app waits 500 ms at most. `Dispatcher.UnhandledException` (present in the pinned Avalonia 11.3.14) and `TaskScheduler.UnobservedTaskException` only record; behaviour does not change. One exception object gives one line.
- **Pauses:** a background loop posts one probe to the dispatcher each 100 ms, never two at once. After **250 ms** (track U's line, which caught the 275 to 330 ms stalls) it samples `ProcessThread.WaitReason`, which named those stalls as a sleep. Operations come from the two rings. A gap is also written at 5 s while it lasts, so a frozen app that is killed leaves a line. If the loop itself woke late, the line says `machine` (sleep or starvation). At most 20 lines a minute; the rest are counted.
- **Launch:** `Process.StartTime`, `Opened`, `TopLevel.RequestAnimationFrame`.
- **3D runs:** a metrics file in each run folder, from the app and the command line alike, and one pointer line here. It has its own design, OpenFOAM first and SU2 in mind; `CfdCasePipelineService.cs` is held by another branch until it joins.
- **No minidump.** A full dump of the Desktop harness was 0.9 to 1.3 GB, and would hold the brief and any key in memory. A small one still carries stacks, and a broken process would write it. For a native crash the record has only `session.lost`; ProcDump stays the tool.
- **No new dependency.** Nothing is exported, so OpenTelemetry has no work here.

## 4. Privacy

- Nothing is sent; no part opens a connection.
- **Codes and numbers only, by construction.** No free-text field: a text value must match a short code pattern, else `not-a-code` is written. `Code` has a closed shape (upper-case parts joined by hyphens, at most 48 characters) and begins with a first part that the source uses; the last event comes from a fixed list. A `ContractError` takes any string, so neither is trusted. Type and method names are those of compiled code, fixed by the build; code made at run time is written as `dynamic`. Messages, file and foil names, briefs and keys have no field. `CfdTelemetry.Outcome` can hold a sentence (`CfdCasePipelineService.cs:825`) and is not copied.
- No path, user name or computer name is recorded, so no home path needs shortening. The existing `ScrubSensitiveText` runs on each line as a second guard.
- **Switch:** on by default. A file named `off` in the folder stops it; it is read before each write, so damaged preferences do not matter. When it cannot be read, nothing is written. About gets a tick box, **Open folder** and **Delete the record**.
- **Known limit:** a name such as `WING-2` or `LAB-1` has the shape and a real first part. It could get in only if the app's own code passed a name where a code belongs.
- **About says** (the Privacy lens, slice 4): what is kept (starts, crashes, error types and codes, times, app and Windows version); "no name, file, design or text of yours; nothing is sent"; where the file is and its size limit; how to turn it off and delete it; that it stays after uninstall; that sending it later is your own act.
- The switch does not cover the audit log, which holds prompts and has no cap: a finding for its own row. The threat model's crash rule (type and code only) gains "frames without paths, on local disk".

- **Known limits of `session.lost`:** an `off` file that is made by hand while the app runs leaves no end line, so that session is called lost when the record is turned on again (slice 4: the tick box writes the end line first). A process number that is used again within 2 s of the same start time, or a process that may not be read, is not called lost. Sleep and clock changes have no rule of their own.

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
