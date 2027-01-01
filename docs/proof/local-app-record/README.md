---
id: proof-local-app-record
title: "Proof: the local app record, slice 1 (FR-006)"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: implement
tags: [desktop, observability, privacy, crash, proof]
links:
  - { to: design-local-app-record, rel: documents }
review-by: "2027-03-31"
summary: >-
  A planted crash, a crash in the dispatcher, a killed app and two writers at once, each in real child processes; each
  planted fault with the check that finds it; and what the record costs the UI thread.
---

# Proof: the local app record, slice 1 (FR-006)

Observed on 2027-01-01 on the Windows ARM64 laptop.

## Checks

Twenty checks, `AppRecord_*` in `tests/CfdWorkbench.Desktop.Tests/AppRecordTests.cs`, in the suite `--shell-window` (Debug, `CFD_TEST_ONLY=AppRecord_,Unhandled_Exception_`).
With no plant: exit 0, all pass. Each plant below gave exit 1. Each check has a limit of 60 s, so a fault that never returns is a red.

| Plant | Fails | First words of the failure |
|---|---|---|
| the write to the file is taken out | every check that reads a line | `0 lines of app.crash, expected 1` |
| one exception may give two lines | `DispatcherCrash` | `2 lines of app.crash, expected 1` |
| a text value is not checked | `TextValues_AreCodesOnly` | `no text value got through` |
| any text of the code shape is a code | `AFoilNameAsCodeOrLastEvent` | `the foil's name is not in the record` |
| any `DOC-` text is a code | `AFoilNameAsCodeOrLastEvent` | `DOC-ORCA as the code` |
| one code is missing from the list | `ProductCodes_AreThoseOfTheSource` | `codes to add to AppRecordCodes.cs` |
| the last event is not held to its list | `AFoilNameAsCodeOrLastEvent` | `the foil's name is not in the record` |
| a name made at run time is kept | `NamesMadeAtRunTime` | `OrcaMethod` |
| a type of any assembly is kept | `NamesMadeAtRunTime` | `a type of another assembly` |
| a caller's type name is kept | `NamesMadeAtRunTime`, `TextValues` | `a caller's names` |
| two writers may open the file at once | `TwoProcesses_LoseNoLine` | `lines of one writer: expected 300, got 285` |
| a refused rename is passed over | `LockedOlderFile` | `line by line while the older file is held` |
| a batch is not split into parts | `LargeBatch` | `the batch is written, in parts` |
| the same, and the rotation loop has no end | `LargeBatch` | `hung: not done within 60 s` |
| a live session's start is not carried over a rotation | `LiveSessionsStart` | `the live session's start is still in the record` |
| a clean end leaves its marker | `CleanEndThatCannotBeWritten` | `0 lines of session.unknown` |
| a session with no marker is called lost | `SessionThatCannotBeJudged`, `CleanEndThatCannotBeWritten` | `2 lines of session.lost, expected 1` |
| a switch that cannot be read counts as not there | `SwitchThatCannotBeRead` | `files in the folder: expected 0, got 1` |
| a session that cannot be judged is taken as gone | `SessionThatCannotBeJudged` | `3 lines of session.unknown, expected 1` |
| the queue does not contain a failure | `FailingAnywhere` | `queue/throw/task: exit 70, expected 0` |
| the start does not contain a failure | `FailingAnywhere` | `create/throw/end: exit 70, expected 0` |
| the dispatcher subscription does not contain a failure | `FailingAnywhere` | `watch/throw: exit 70, expected 0` |
| the close does not contain a failure | `FailingAnywhere` | `close/throw/end: exit 70, expected 0` |
| the end thread does not contain a failure | `FailingAnywhere` | `thread/throw/crash: exit 70` |
| the writer does not contain a failure | `LockedOlderFile` | `The process cannot access the file` |
| the last event is read before the bounded wait | `FailingAnywhere` | `event/stall/crash: the app's end took 5.0 s` |
| work that can stall is before the bounded wait | `FailingAnywhere` | `thread/stall/crash: the app's end took 5.5 s` |

The second row also shows that Avalonia raises the dispatcher's event and the app-domain's for one exception.

## Cost on the calling thread

`python docs/proof/local-app-record/measure.py lines`, Release, one process, other builds on the machine:

| Call | n | p50 | p95 | max |
|---|---|---|---|---|
| start a record | 30 | 381 µs | 729 µs | 901 µs |
| queue a line | 5,000 | 0.2 µs | 7.4 µs | 1.21 ms |
| end the record (at close) | 30 | 1.9 ms | 2.7 ms | 3.3 ms |

A start now also starts the thread that waits for the end, which is most of its cost.

The end writes to the disk on another thread, and the app waits for it 500 ms at most. A crash waits in the same way.

## Cost of a start

Observed on 2026-12-31 with the first round of the code, and not repeated.

`python docs/proof/local-app-record/measure.py starts 12`, 12 alternating pairs of the product's smoke start:

| | on, median (range) | off, median (range) | on minus off, median (quartiles) |
|---|---|---|---|
| to window opened | 2,053 ms (1,675 to 2,902) | 1,999 ms (1,879 to 2,877) | -109 ms (-207 to 229) |
| to exit | 2,581 ms (2,127 to 3,442) | 2,562 ms (2,372 to 3,784) | -84 ms (-291 to 239) |

**No cost shows, and the pairs cannot show a small one:** their spread is about 200 ms each way. The small figure comes from the first table.

## Not shown

- The first call in a fresh process, with its compile time, is not measured alone; it is inside the start pairs.
- A crash in native code, a power cut and a full disk were not tried. The kill of a process stands for the first two.
- Held-drag time and idle CPU are not measured: slice 1 does nothing during either. Slice 2 measures them.
