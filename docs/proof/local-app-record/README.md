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
  A planted crash, a crash in the dispatcher, a killed app and two writers at once, each in real child processes; four
  planted faults with the check that finds each; and what the record costs the UI thread.
---

# Proof: the local app record, slice 1 (FR-006)

Observed on 2026-12-31 on the Windows ARM64 laptop.

## Checks

Ten checks, `AppRecord_*` in `tests/CfdWorkbench.Desktop.Tests/AppRecordTests.cs`, in the suite `--shell-window` (Debug, `CFD_TEST_ONLY=AppRecord_,Unhandled_Exception_`).
With no plant: exit 0, all pass. Each plant below gave exit 1.

| Plant in `AppRecord.cs` | Fails | First words of the failure |
|---|---|---|
| the write to the file is taken out | nine of ten (the tenth only tests which folder is chosen) | `0 lines of app.crash, expected 1` |
| one exception may give two lines | `AppRecord_DispatcherCrash_LeavesOneLineOnTheUiThread` only | `2 lines of app.crash, expected 1` |
| a text value is not checked | `AppRecord_TextValues_AreCodesOnly` only | `no text value got through` |
| two writers may open the file at once | `AppRecord_TwoProcesses_LoseNoLine` only | `JsonException` on a damaged line |

The second row also shows that Avalonia raises the dispatcher's event and the app-domain's for one exception.

## Cost on the calling thread

`python docs/proof/local-app-record/measure.py lines`, Release, one process, other builds on the machine:

| Call | n | p50 | p95 | max |
|---|---|---|---|---|
| start a record | 30 | 108 µs | 192 µs | 563 µs |
| queue a line | 5,000 | 0.2 µs | 5.3 µs | 1.04 ms |
| end the record (at close) | 30 | 3.0 ms | 12.6 ms | 27.8 ms |

The end writes to the disk on another thread, and the app waits for it 500 ms at most. A crash waits in the same way.

## Cost of a start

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
