---
id: proof-track-n2-load-source
title: "Track N2: the Windows load source, SectionReleaseFreeze and the scan blind spots"
type: proof-pack
summary: "Windows readiness checks record a measured load (CPUs other processes kept busy, own CPU excluded); Ruling 298 sets the gate at 3.0, three known failures are listed, and three rings ran with 0 MISS. SectionReleaseFreeze goes through the shared verdict. The settle scan sees menu clicks, Command.Execute and proxy waits."
status: active
owner: "@pc-laptop-leader"
phase: readiness
tags: [readiness, load, ruling-81, ruling-297, scan]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-track-n1-readiness-ring, rel: depends-on }
---

# Track N2: Windows load source, SectionReleaseFreeze, scan blind spots

Windows ARM64 laptop, 2026-12-08, branch `tests/windows-load-source`. Nothing else was running except where noted.

## 1. Windows load source (item 2, C2)

**Measure.** The load is the CPUs other processes kept busy across the check: the change in `GetSystemTimes` busy time
(kernel + user - idle), less the change in this process's own CPU, divided by the wall time (`DesktopChecks.LoadSince`,
`OtherBusyCpus`). It is in a load average's units, but sampled over the timed region. macOS and Linux keep
`getloadavg`. Every Ruling 81 verdict prints a `READINESS-LOAD <check> load=<x> gate=<g> source=<s>` line.

**Own CPU is excluded.** A planted frame spins every core for 60 ms (`ReadinessGate_SpinningFrame_LoadWithoutOwnCpu`).
At idle it showed own_cpus 9.8 to 15.5 and load 0.00 to 1.03 (one sample read 3.30). `ShellModelTests` pins the
arithmetic: 10 CPU-s busy in 2 s, 2 of them ours, is 4 other CPUs.

**Calibration** (`calibrate.sh`, `calibration-summary.py`, raw lines in `calibration-samples.txt`). One sample is one
readiness subset run (Orbit, WindowRenderPlan3d, SectionReleaseFreeze, CameraStep) plus one spinning frame.

| phase | n | min | median | max | frame checks max |
|---|---|---|---|---|---|
| idle | 46 | 0.00 | 0.61 | 3.30 | 2.17 |
| beside `run-tests.sh` | 49 | 1.47 | 14.36 | 19.44 | 18.90 |
| straight after `run-tests.sh` | 46 | 0.00 | 0.50 | 1.55 | 1.28 |

**The distributions overlap.** The quiet maximum (3.30) is above the loaded minimum (1.47).
- Loaded samples 1 to 3 ran beside Desktop and Core and read 13.2 to 19.4.
- The later loaded samples read 1.5 to 5.8. They ran after Desktop's 2 m 23 s had ended (Inferred from timing: the
  process count did not see the Desktop harness).
- The 3.30 is one 60 ms spin sample, taken while a read-only sub-agent was grepping files.

**Decision.** No threshold was picked. Request `req-01M99G66TCH9RGAWGFS6BM4PCV` went to the owner. It offers (a) a
gate of 7.7, (b) re-calibration with Desktop and Core held running, or (c) no Windows gate yet. The fallback is (c),
so the code has `WindowsReadinessLoadGate = null`: the load is recorded, and a Windows frame over budget is
READINESS-MISS. A ruling replaces the null pin in `ShellModelTests` with the gate's boundaries.

**Red and green.**
- Main, quiet, planted spinning frame: `READINESS-MISS PlantedSpin value_ms=63.42 target_ms=33 load=not-recorded gate=24`.
- With the source and a provisional gate of 3, quiet: `outcome=FAIL` at load 0.00 to 1.03 (9 of 10 idle samples).
- Under the gate load: `outcome=READINESS-MISS` at loads of 5.83, 19.15 and 14.54.
- As committed (no gate): `READINESS-MISS` with `load=0.00`.

## 2. SectionReleaseFreeze (C1)

It now calls `RequireFrameBudget("Readiness_SectionReleaseFreeze_Under50Ms", worst, 50, loadMark)`. Its second
`getloadavg` probe is deleted. The timed region is unchanged.
- Main, quiet: `READINESS-MISS SectionReleaseFreeze ... load=not-recorded`, then
  `PASS Readiness_SectionReleaseFreeze_Under50Ms` (89.2 ms).
- With the fix and gate 3, quiet:
  `FAIL Readiness_SectionReleaseFreeze_Under50Ms ... 82.91 ms is over 50 ms at load 0.33 (gate 3)`.

## 3. Known failures (item 3, C5)

Without a Windows gate, no frame check FAILs, so `tests/readiness-known-failures.txt` stays empty (pin 0). The request
above lists the three lines a gate would need: Orbit (R1), CameraStep (R1) and SectionReleaseFreeze (R2).

Near-budget check across the three rings:

| check | worst | budget | share |
|---|---|---|---|
| Orbit | 49.67 | 33 | 151 % |
| SectionReleaseFreeze | 63.21 | 50 | 126 % |
| WindowRenderPlan3d | 31.39 | 33 | 95 % |

WindowRenderPlan3d is unlisted and within 15 % of its budget, so it went to the owner as `req-01M99H4ZNR9EZW0XR01CNDCXSQ`.

## 4. Scan blind spots (item 4)

`MenuItem.ClickEvent` and `Command.Execute` are now inputs. A condition wait counts only when it names
`Gesture`/`Busy`/`WaitIdle`, or carries a note. `WaitGesture` is a wait.

**Real sites.** The widened scan flagged 46 real sites. The calibration's `run-tests.sh` built it before the notes
landed and gave `FAIL SettleWait_SourceScan_... CatalogDialogTests.cs:179 ...`. Of the 46:
- Five got a real wait: PlanCanvasStation :298 and :531 (`Gesture == Idle`), ShellWindow :90 (`U2WaitIdle`),
  PlanCanvas :1382 (`WaitGesture`), and CatalogDialog :199 (also waits for the dialog to close).
- 41 got a reason. A read-only review classified each site from its product handler. Three handlers were Inferred:
  the picker Back, the group copy and Compare.
- The pinned note count went from 123 to 164.

**Planted red** (`scan-red.sh`):

`FAIL SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion ... ZzScratchPlant.cs:5 item.RaiseEvent(new
RoutedEventArgs(MenuItem.ClickEvent)); | ZzScratchPlant.cs:9 saveItem.Command!.Execute(null); | ZzScratchPlant.cs:13
button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));`

The scan passes clean before the plant and after its removal.

## 5. End state

- `bash tools/run-tests.sh`: TESTS-GREEN in 464 s (Core 1087, Desktop 1048, Analysis 383, Cli 51 passed; 0 failed).
- `tools/readiness-ring.sh --self-test`: 23/23. `check-docs`: passed.
- Three rings straight after (`ring-summary.py`): each had 102 PASS, 0 FAIL and 2 MISS (Orbit, SectionReleaseFreeze),
  in 134 to 135 s.
- At that point the "2 of 3 rings without MISS" end state was not met, because it needed the Windows gate. Section 6
  meets it.

## 6. After the rulings (2026-12-08, merged main a4dfd0a9)

This section supersedes the null gate in sections 1 and 3.
- **Ruling 298:** the Windows gate is 3.0. A frame FAILs below 3.0 and is READINESS-MISS at or above it, so the gate is
  exclusive on Windows (`ReadinessGateFailsAtValue`); the Unix gate of 24 still fails at its value. The three lines are
  admitted under Ruling 298.
- **Ruling 299:** WindowRenderPlan3d stays unlisted and enforced.

**Pins.** `ShellModelTests` pins the gate at 3.0, with load 2.99 giving Fail and 3.0 giving Miss.

**Known failures.** `tests/readiness-known-failures.txt` has Orbit (R1), CameraStep (R1) and SectionReleaseFreeze
(R2), and `READINESS_KNOWN_PIN` is 3. The self-test's scratch repos now copy the committed entries, so the pin holds
there too. Self-test 23/23. N1's mutants are still killed (log check removed: 21/23).

**Red/green** (`gate-red-green.sh`, with 8 busy `yes` processes for the loaded run):
- quiet: `MEASURE ReadinessGate_SpinningFrame value_ms=60.92 load=1.02 own_cpus=12.79 gate=3 outcome=FAIL`
- loaded: `MEASURE ReadinessGate_SpinningFrame value_ms=63.03 load=8.85 own_cpus=6.43 gate=3 outcome=READINESS-MISS`

**Three rings** (`tools/readiness-ring.sh` via `run-three.sh`). Each exited 0 in 134 to 135 s with 102 PASS, 2 FAIL and
0 MISS.
- The two FAILs are both listed: `READINESS-LISTED-FAIL` Orbit and SectionReleaseFreeze, in every ring.
- CameraStep passed every time, so it printed `LISTED-STALE`.
- Loads (WindowRender / Orbit / SectionRelease / AnalysisLayers):
  - ring 1: 0.51 / 0.52 / 0.35 / 0.00
  - ring 2: 0.65 / 1.90 / 0.43 / 0.44
  - ring 3: 0.62 / 0.59 / 0.49 / 0.00
- Worst values against budget: Orbit 51.54 ms (156 %), SectionReleaseFreeze 69.98 ms (140 %), WindowRenderPlan3d
  30.61 ms (93 %).

**Full gate after the rings.** `bash tools/run-tests.sh`: TESTS-GREEN in 460 s (Core 1087, Desktop 1048, Analysis 383,
Cli 51 passed; 0 failed).
