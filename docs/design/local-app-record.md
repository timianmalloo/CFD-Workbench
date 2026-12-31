---
id: design-local-app-record
title: "Design: the local app record (FR-006)"
type: design
status: proposed
owner: "@timianmalloo"
phase: "design, revision 1 - not read yet; nothing is built"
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
| Why was the 3D run slow or dead? | `mesh.generate` and `cfd.run`: run key (12 characters), state, code, cells, ranks, wall and CPU time, peak memory. Also `cfd.flow-sample`, `cfd.cancel` |
| Is the record whole? | `session.start` (versions, architecture, process id and start time), `session.end` (written, dropped) |

**Known gap:** `gesture.end` carries no render time, so it is not all that the eye sees. Other branches hold `WorkbenchController.cs`; the field follows later.

## 3. Parts, and what each reuses

- **File:** `%LOCALAPPDATA%\CFD Workbench\app-record\app-record.jsonl`. At 1 MiB it replaces `app-record.1.jsonl`: 2 MiB at most. Private folder by the existing `WindowsNative.EnsurePrivateDirectory`.
- **Writer:** a bounded `Channel` (512) and one background task, a batch each second, `System.Text.Json`. A full channel drops and counts. A named `Mutex` guards append and rename, as two windows can be two processes. A failed write never reaches the person's work.
- **Crash:** a callback in `StartupFailure.Install`, before `Environment.Exit`, empties the channel and flushes to disk within 500 ms. `Dispatcher.UnhandledException` (present in the pinned Avalonia 11.3.14) and `TaskScheduler.UnobservedTaskException` only record; behaviour does not change. One exception object gives one line.
- **Pauses:** a background loop posts one probe to the dispatcher each 100 ms, never two at once. After **250 ms** (track U's line, which caught the 275 to 330 ms stalls) it samples `ProcessThread.WaitReason`, which named those stalls as a sleep. Operations come from the two rings. A gap is also written at 5 s while it lasts, so a frozen app that is killed leaves a line. If the loop itself woke late, the line says `machine` (sleep or starvation). At most 20 lines a minute; the rest are counted.
- **Launch:** `Process.StartTime`, `Opened`, `TopLevel.RequestAnimationFrame`.
- **3D runs:** a hook in `AuthoringSession.RecordCfdRun` and `RecordCfdEvent`, before the closed-session guard. `PersistTerminal` calls the first for completed, failed and cancelled runs, so `CfdCasePipelineService` is not touched.
- **No minidump.** A full dump of the Desktop harness was 0.9 to 1.3 GB, and would hold the brief and any key in memory. A small one still carries stacks, and a broken process would write it. For a native crash the record has only `session.lost`; ProcDump stays the tool.
- **No new dependency.** Nothing is exported, so OpenTelemetry has no work here.

## 4. Privacy

- Nothing is sent; no part opens a connection.
- **Codes and numbers only, by construction.** No free-text field: a text value must match a short code pattern, else `not-a-code` is written. Messages, file and foil names, briefs and keys have no field. `CfdTelemetry.Outcome` can hold a sentence (`CfdCasePipelineService.cs:825`) and is not copied.
- No path, user name or computer name is recorded, so no home path needs shortening. The existing `ScrubSensitiveText` runs on each line as a second guard.
- **Switch:** on by default. A file named `off` in the folder stops it; it is read first at start, so damaged preferences do not matter. About gets a tick box, **Open folder** and **Delete the record**.
- The switch does not cover the audit log, which holds prompts and has no cap: a finding for its own row. The threat model's crash rule (type and code only) gains "frames without paths, on local disk".

## 5. Cost on the UI thread

It builds a small record and calls `TryWrite`: no file, JSON or lock on a file, except in a crash. Targets, measured in on/off pairs before a slice is done: enqueue and probe p95 at most 20 µs each; held-drag p95 within the spread of the off runs; launch at most 10 ms longer; idle CPU at most 0.1 % of one core. If idle fails, the probe stops while the window is minimised.

## 6. Slices

| Slice | Content and files | Check, red first |
|---|---|---|
| **1**, small | File, cap, `off`, `session.*`, `app.crash`, `task.unobserved`. New `Persistence/AppRecord.cs`; `Program.cs` | A planted crash in a child leaves one line with type and frames, and its message's marker path is nowhere in the folder; without the sink it fails. A killed child gives `session.lost`. Two processes lose no line. The cap holds. `off` writes nothing |
| 2 | `app.launch`, `ui.gap`, drags. New `Desktop/Shell/DispatcherWatch.cs`; `ShellEvents.cs`, `MainWindow.axaml.cs` | A planted 400 ms sleep gives one gap that names the sleep; a busy loop gives another reason; no plant, no gap |
| 3 | 3D runs, `setup.fault`. `AuthoringSession.cs` (two methods), `ShellHost.cs` | On a fake substrate a completed, a failed and a cancelled run each leave a line; unmeasured memory is absent |
| 4 | About controls. `App.axaml.cs`, `DESIGN.md` | The tick box stops writing at once; Delete leaves no record |

Only `Program.Main` turns the record on, so no harness writes to the real folder; the planted child gets a scratch folder through `CFDW_APP_RECORD_DIR`. No file on the contract's do-not-touch list is used. The open `gv-r3j` branches also change `AuthoringSession.cs`, in another method.

## 7. To decide

1. **Minidump:** the row asks for one; this design leaves it out. Fallback: a later slice, off by default.
2. **Ruling 376 (part D1)** asks for a metrics file in each run folder; it is not built. This design puts the `cfd.run` line in its place. Price: a run from the command line leaves no line.
3. **On by default**, with the switch in About. Slice 4 needs a `COPY-` range.
