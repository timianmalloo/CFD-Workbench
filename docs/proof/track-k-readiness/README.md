---
id: proof-track-k-readiness
title: "Proof - track K: trustworthy readiness ring, release read-out, Ruling 293 pin"
type: proof
status: draft
owner: "@claude-followups-owner"
tags: [proof, testing, desktop, readiness]
links:
  - { to: coordination-held-drag-followups, rel: implements }
review-by: "2026-12-21"
summary: >-
  Track K's evidence: the Ruling 293 pin and its two mutants, the off-thread-commit wait (red that fails every time, the
  source scan, 7+7 alternating runs), the triage of main's readiness failures, the release read-out red and green, and
  the ring counts. Scripts here reproduce each run; logs stay in .tmp-tests/track-k (git-ignored).
---

# Proof - track K

Branch `fix/readiness-ring`, base main `17d7e31e`. One ARM64 Windows laptop, Release builds, one agent on the machine.
The harness records no load on Windows (`load=not-recorded`), so every run below names what else ran beside it instead.

## Scripts
| script | what it reproduces |
|---|---|
| `ring.sh <tree> <label> [only]` | one `--harness --readiness` run, its log and a count line (PASS, FAIL, SKIP, READINESS-MISS) |
| `rings.sh <n> <prefix> <only> <tree=name>...` | n runs, alternating over trees |
| `cluster.sh <tree> <label>` | one run of the 22 named checks: 13 in `--readiness`, 8 in `--controller-shell`, 1 in `--shell-window`; sets `GRP_CAPTURE_DIR` so `GroupDrag_Captures_AgainstTheMockup` registers |
| `alternate.sh <main> <branch> 7` | the 7+7 alternating runs |
| `endstate.sh <branch>` | 10 targeted reruns of the untriaged checks, 3 consecutive rings, the full gate |
| `sweep-scan.py <tests dir>` | the class sweep over every Desktop test file |

Logs: `.tmp-tests/track-k/` in the branch checkout (`base-main-*`, `red-*`, `alt-*`, `tri-*`, `end-*`, `run-tests.log`, `summary.txt`, `cluster.txt`).

## 1. Ruling 293 pin (commit 2a2b30cd)
`TipCorner_293_HoldIsOnTheCrossingFramesPressToPointerLine`, flat minimum, LE and TE. Drag A approaches 1 mm a frame;
drag B jumps once, 13° away. Measured on the real code: LE A held 0.0369 µm off its line, B 0.0363 µm; TE A 0.0666 µm,
B 0.0978 µm; each within 1 µm of the release-path limit along its line; holds 5+ mm apart.

Mutants, made as scratch edits in `HoldAtCorner`, run, then reverted (`git checkout`):
- (a) hold at the last free position:
  `FAIL TipCorner_293_HoldIsOnTheCrossingFramesPressToPointerLine InvalidOperationException: flat LE A gradual: the hold is 75.559 µm off the crossing frame's press-to-pointer line`
- (b) hold at the limit point nearest the pointer (a 121-ray fan, each ray bisected to the limit):
  `FAIL TipCorner_293_HoldIsOnTheCrossingFramesPressToPointerLine InvalidOperationException: flat LE B jump: the hold is 11253.235 µm off the crossing frame's press-to-pointer line`

## 2. The off-thread-commit wait (commit d7b82aef)
Red, 5 runs with the settle helpers (`red-settlewait-*`), every run failed:
- `FAIL SettleWait_HeldCommit_SettleReadsTheOldValue_PumpThrowsNamingGesture ... Pump returned quietly or did not name the Gesture state:` (5/5)
- `FAIL SettleWait_TypeInto_WaitsForTheHeldCommit ... TypeInto returned before the commit: Busy, ...` (5/5)
- `FAIL SettleWait_UseClick_WaitsForTheHeldCommit ... the Use click returned before the commit: Busy, tip 5.00 mm` (3/5; the other 2 failed one step earlier, in the same class: the refusal that offers Use had not landed)

A first red held `AuthoringSession`'s lock; it also blocked the UI thread, so the commit landed and the red passed. The
hold now rides the execution context (`CommitHold`, an `AsyncLocal` change handler on the pool thread). Green: `green-cluster-1`, `green-k-1`.

Source scan `SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion` (fast ring): red before the markers named
`GroupDragTests.cs:499`, `:788`, `PropertiesViewTests.cs:560`, `:742`, `:976`; each now carries a `// settle-only:` reason.
Sweep: `sweep-scan.py` flags 75 sites in 31 files on main. Fixed: every site in `GroupDragTests` and `PropertiesViewTests`,
and the two `PointsPaneTests` section sites (instance 2: the section step is outside the Gesture state, so they pump the
pane's own task). Not yet ruled site by site: the other 29 files (see Remaining).

7+7 alternating (`cluster.txt`), the same three command lines:

| run | main 17d7e31e PASS / FAIL | branch d7b82aef PASS / FAIL |
|---|---|---|
| 1 | 18 / 4 | 22 / 0 |
| 2 | 19 / 3 | 22 / 0 |
| 3 | 18 / 4 | 22 / 0 |
| 4 | 21 / 1 | 22 / 0 |
| 5 | 20 / 2 | 22 / 0 |
| 6 | 20 / 2 | 22 / 0 |
| 7 | 18 / 4 | 22 / 0 |

Branch: each of the 22 names has exactly 7 PASS lines (154/154). Each run also prints `SKIP Measure_DocumentAtCap_OpenSavePeak measurement-only`, which is not one of the 22.
Main's 20 failures by name: RefusalKeepsText 7, TwistMoveBySpan 4, Keyboard_SelectNudgeType 3, TwistRangeRefusal 2, TypedMoveBy 2, TypedSetTo 2.

## 3. Triage of main's readiness ring (base-main-1..3: 10, 11, 11 FAIL)
| check | class | evidence | k/n | action |
|---|---|---|---|---|
| the 6 `Properties_MultiplePoints_*` / `GroupDrag_Keyboard_*` flakes | flake, mechanism known (SETTLE-BEFORE-OFF-THREAD-COMMIT) | `Settle` asserts before the commit's pool thread returns; red holds the thread | main 20 failures in 7 cluster runs; branch 0 in 7 (154/154 PASS) | fixed red first, d7b82aef |
| `Properties_SectionPointTypedX_OneStepExact`, `..._TypedMmX_ConvertedAtStationChord` | same class, instance 2 (section step outside the Gesture state) | `steps 0 → 0; x 0.75` on 3/3 rings; green after `Pump(host.Properties.Pending)` | main 3/3 | fixed, 018b776f |
| `SectionMainArea_Tabs_PlanSectionFoilSource_SampleGone` | stale check | title bytes `example.foil \a` = the dirty dot; DESIGN.md §5 "Plan (title `<fileName>[ •]` when open)" (F-22, a548bbad) | main 3/3 | fixed by quoting that line, 018b776f |
| `SectionCommands_EveryRow_RunsOrNamesReason` | stale check, no ruling | toggle-right's layout effect and the Expander template header are outside the check's effect and dead-control detectors | main 3/3, branch 3/3 | decision request req-01M98WPK28B9P4VHQPX2SEAG0G (open) |
| `PlanCanvas_CrossingMarker_OnlyWhileReleaseWouldBeRefused` | not classified (budget) | deterministic alone on the machine: "the bracket does not straddle the refusal" | 10/10 targeted, 3/3 main rings | open: mechanism not established |
| `ContextMenu_MakeAnchor_SameEffectAsProperties` | not classified (budget); suspected stale input | 10/10 alone. Suspect: the check clicks menu items built before the row was selected and never raises `Opening`, which rebuilds them (`BrowserPane.axaml.cs:294-298`); Inferred, not run | 10/10 targeted | open |
| `Analysis_FourViews_At1280x800_AndGeometryUnchangedAt1500x870` | not classified (budget) | 10/10 alone: "a view is 571 x 279 at 1500x870" | 10/10 targeted | open |
| `SectionStep_Refused_RestoresCertificate` | not classified (budget) | 10/10 alone: "Section controller state did not settle" (TimeoutException) | 10/10 targeted | open |

None of the open four is a flake or a timing-under-load row: each failed every run with nothing else on the machine.

## 4. Release read-out (commit 500a1731)
`PlanCanvas_ReleaseReadout_AfterAResizeMidDrag_NamesTheStationUnderThePointerNow`. Red on the old `PlanCanvas.cs` (`red-readout-1`):
`FAIL ... the release readout names η 0.778; the pointer is at η 0.9638 now (canvas 521, 379.5 -> 457, 379.5)`.
The plan's 0.899 was track J's observation with a smaller resize; this check resizes the window by 160 px. Green: `green-k-1`.

## 5. End state
Branch rings (`end-branch-*`, alone on the machine): ring 1 98 PASS / 5 FAIL / 0 SKIP / 2 READINESS-MISS; ring 2 98 / 5 / 0 / 2;
ring 3 and the full gate: see `summary.txt` and `run-tests.log` (running when this note was committed). Main rings
(`base-main-*`): 10 / 11 / 11 FAIL, 0 SKIP, 2 / 3 / 2 READINESS-MISS.

No ring is quiet. Every MISS line reads `load=not-recorded`: the harness records no load on Windows, so under Ruling 81 the
load-gated checks (`Readiness_OrbitFrameP95Under33Ms`, `SectionReleaseFreeze`) can never pass or fail here. That is a
timing-budget question for the owner, not a load measurement.

## Remaining
- Classify and fix, red first, or rule: `PlanCanvas_CrossingMarker_*`, `ContextMenu_MakeAnchor_*`, `Analysis_FourViews_*`, `SectionStep_Refused_*`.
- `SectionCommands_EveryRow_*`: waits on req-01M98WPK28B9P4VHQPX2SEAG0G.
- The sweep's other 29 files: each flagged site fixed or given a `settle-only:` reason, then widen the source scan to every Desktop test file.
- A Windows load source for Ruling 81, or a ruling on what a MISS means when load is not recorded.
