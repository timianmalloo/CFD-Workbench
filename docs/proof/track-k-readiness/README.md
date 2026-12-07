---
id: proof-track-k-readiness
title: "Proof - track K: trustworthy readiness ring, release read-out, Ruling 293 pin"
type: proof-pack
status: draft
owner: "@claude-followups-owner"
tags: [proof, testing, desktop, readiness]
links:
  - { to: coordination-held-drag-followups, rel: implements }
review-by: "2026-12-21"
summary: >-
  Track K's evidence: the Ruling 293 pin and its two mutants, the off-thread-commit wait (red that fails every time, the
  source scan, 7+7 alternating runs), the triage of main's readiness failures, the release read-out red and green, and
  the ring counts; track K2's classification of the four checks that failed every run, the Ruling 294 detectors, the
  alone-run READINESS-MISS table and two rings. Scripts here reproduce each run; logs are kept outside git (see Logs).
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
| `k2-run.sh <label> <suite flag> [only]` | track K2: one harness run of `$K2_TREE`, logged to `$K2_OUT` (outside `.tmp-tests`) with a count line |
| `k2-bisect-check.sh <check> <bad pattern> <tag>` | track K2: a `git bisect run` step: pass is good, a failure matching the pattern is bad, anything else skips |
| `k2-bisect-step.sh` | track K2: the four-view bisect step (good when the conditions band is 1234 px wide at a 1500 window) |
| `k2-miss-alone.sh` | track K2: each READINESS-MISS-capable check alone, 3 runs (§7) |

Logs: track K wrote them to `.tmp-tests/track-k/` in the branch checkout (`base-main-*`, `red-*`, `alt-*`, `tri-*`,
`end-*`, `run-tests.log`, `summary.txt`, `cluster.txt`). They are gone: the full gate's `rm -rf .tmp-tests`
(`tools/run-tests.sh:27`) removed them (register: PROOF-LOG-UNDER-CLEARED-DIR). The numbers in §1–§5 are the copies quoted
here. Track K2's logs are kept outside git and outside `.tmp-tests`, in the session scratch folder
`%USERPROFILE%/AppData/Local/Temp/claude/fa0ac1bb28ff4c7e/f7092c5a-c57c-4f94-a170-df91283fda6d/scratchpad/track-k2/`
(`run.sh`, `summary.txt`, `bisect-*.txt`, `miss.txt`, one `.log` per run). A reboot or cleanup can clear that folder too.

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
| `SectionCommands_EveryRow_RunsOrNamesReason` | stale check, ruled | toggle-right's layout effect and the Expander template header are outside the check's effect and dead-control detectors | main 3/3, branch 3/3 | Ruling 294; detectors widened (track K2, 015110f8), see §6 |
| `PlanCanvas_CrossingMarker_OnlyWhileReleaseWouldBeRefused` | stale check | see §6 | 10/10 targeted, 3/3 main rings | fixed by quoting `docs/design/rounded-wing-tips.md` §3.3 (track K2, cacf796c) |
| `ContextMenu_MakeAnchor_SameEffectAsProperties` | stale check, no ruling | see §6; K's suspicion confirmed by a probe | 10/10 targeted | decision request req-01M98ZG588W0EGQ0QCVH8VN4V4 (open); left failing, listed |
| `Analysis_FourViews_At1280x800_AndGeometryUnchangedAt1500x870` | stale check | see §6 | 10/10 targeted | fixed by quoting DESIGN.md §5 item 2 (track K2, b657380e) |
| `SectionStep_Refused_RestoresCertificate` | stale check | see §6 | 10/10 targeted | fixed by quoting Ruling 269 (track K2, ec5f70bc) |

None of these four is a flake or a timing-under-load row: each failed every run with nothing else on the machine. None is a product defect (track K2, §6).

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

## 6. Track K2: the four checks that failed every run, and Ruling 294
Base `5d31d04c` (K's branch plus main `4b134fbb`). Each mechanism was found by a scratch probe (printed state, reverted) and,
where the change was not visible in the code, by `git bisect run` in a scratch worktree (`bisect-check.sh`, `bisect-step.sh`).
All four are stale checks: in each, the product behaviour the check asserts holds, and an input or expectation the check
fixed was changed by a ruled or specified change.

| check | failing line (before) | mechanism (evidence) | authority | change |
|---|---|---|---|---|
| `Analysis_FourViews_*` | `1500x870 geometry is unchanged: a view is 571 x 279 at 1500x870 (client 1500x870)` | the conditions band at a 1500 window is 1150 px wide, was 1234 (`docs/proof/dx/red-first.md:133`); 1280: 930, was 1014. Bisect on that width: first bad `14af0062` W10-RAIL-UI, the 84 px `ActivityRail` (`ActivityRailWidth` 84) | DESIGN.md §5 item 2: "7-Area Left Activity Rail (`ActivityRail`, Ruling 277): single canonical area switcher spanning the dock and bottom Analysis panel" | expected width `613 - rail/2`, tolerance unchanged (1 px); the floor and 1280x800 clauses unchanged |
| `SectionStep_Refused_*` | `TimeoutException: Section controller state did not settle` (line 83) | probe: `SetType(upper, cv-12, anchor)` is no longer refused: `step LANDED gen 1 -> 2 ... status 'Surfaces no longer cross. Finish is available.'`, so the step awaits the held re-check. Bisect: first bad `b078b56c` (`cf:`, adds `Core/Compatible.cs`) | Ruling 269 (Compatible Fit CF-0): mixed abscissae are prepared compatibly, which retires Ruling 71's early refusal for this step | the refused step is the nose `SetType`, which Core still refuses (its sibling `SectionStep_LandedOrExit_*` relies on it) |
| `PlanCanvas_CrossingMarker_*` | `the bracket does not straddle the refusal` | probe: `dy=-60 shown=False refused=False ordinate 0.09182 -> -0.02734 ... leadingAft 0.01211` — a TE control point 4 cm past the leading *curve* is accepted, and the marker agrees. Bisect: `c2a8787f` (Core) made the marker and release disagree (`dy=-60: marker during the drag=True, release refused=False`); `03ba39bf` aligned the marker; both Wave 13A | `docs/design/rounded-wing-tips.md` §3.3: `Bernstein.CertifyPositiveChord` "(replaces `Geometry.cs:371-375`)", the spanwise-local positive-chord rule in place of the global hull test | the refused end starts at the old point and doubles until Core refuses (cap 1000 px); every probe still asserts marker == refusal and no marker after release or Escape |
| `ContextMenu_MakeAnchor_*` | `context menu: sampling did not settle; provenance accepted` | probe: `K2PROBE menu item enabled=False items=3 sameItem=True cmd=False`, and no `Changed` event at all (`seen=[]`). The row was built while the Browser tab was not in the shell, so its eager items are the three inert placeholders (`BrowserPane.PopulatePointMenu` fallback). Opening the menu rebuilds them with the host (`CreateRailItem`, W7-CAD `71eae2c8`, review F-27) and the check never opens it | none found (F-27 is a review row, not a ruling or spec line) | decision request `req-01M98ZG588W0EGQ0QCVH8VN4V4`; the tested patch (show Browser, `menu.Open(row)`, assert Make anchor enabled) is kept in the scratch folder as `contextmenu-open-first.patch`; the check stays failing, listed |

Green after the changes (with the context-menu patch applied for that run only): `five-green-1..3`, the five checks
together in `--readiness`, PASS 5 / FAIL 0 on each of 3 runs.

**Ruling 294** (015110f8). `SectionCommands_EveryRow_RunsOrNamesReason` counts `RightSidebarShown` flipping as a row's
visible effect, and toggles an Expander's template header through its automation peer, requiring `IsExpanded` to change (then
toggles it back). Negative controls, scratch edits run once and reverted (`r294-mutants`):
- `ToggleRightSidebar` that flips nothing: `view.toggle-right: ran with no visible effect`.
- an Expander pinned against `IsExpanded` changes: `dead Expander header Group_pos`.

## 7. READINESS-MISS, each check alone (track K2)
The owner's substitute for "one quiet ring" (Windows records no load, so a ring's MISS lines cannot be read as load): every
check that can print READINESS-MISS, run alone (`CFD_TEST_ONLY=<name> ... --harness --readiness`) 3 times with nothing else
running (`miss-alone.sh`, `miss.txt`, HEAD 015110f8). Budgets are as written; none is loosened.

| check | budget | run 1 | run 2 | run 3 | verdicts | finding |
|---|---|---|---|---|---|---|
| `Readiness_OrbitFrameP95Under33Ms` | p95 < 33 ms | 35.98 | 42.36 | 36.33 | MISS ×3 (median 19.1, 19.6, 18.7 ms) | **missed alone, 3/3**: p95 over budget with nothing else running |
| `Readiness_SectionReleaseFreeze_Under50Ms` (`SectionReleaseFreeze` line) | worst UI block < 50 ms | 90.47 | 118.91 | 106.20 | MISS line ×3, check PASS ×3 (the line is informational) | **missed alone, 3/3**: release block median 83–88 ms, nudge block 78–81 ms |
| `Readiness_CameraStep_NoPaneRefresh_Under8Ms` | worst step p95 < 8 ms | 0.73 (`side_arrow_pan`) | 14.35 (`side_arrow_pan`) | 17.44 (`side_arrow_pan`) | PASS, MISS, MISS | **missed alone, 2/3**, one step only (`side_arrow_pan`); the other three steps ≤ 0.56 ms |
| `Readiness_SectionDragMove_Under16Ms` | p95 < 16 ms | 13.29 | 11.62 | 13.48 | PASS ×3 | none |
| `Readiness_WindowRenderPlan3d_Under33Ms` | median < 33 ms | 26.96 | 27.62 | 27.98 | PASS ×3 | none |
| `AnalysisLayers_WindowRendersAndPeersFollowVisibility` (camera event < 3 ms) | p95 < 3 ms | PASS | PASS | PASS | PASS ×3 | none |

Every MISS reads `load=not-recorded`. The three misses are measured values over their budgets on a machine running nothing
else, so they are findings, not load. They are reported to the owner; the budgets are unchanged.

## 8. Two readiness rings after K2 (HEAD 015110f8, alone on the machine; `ring-1.log`, `ring-2.log`)
| ring | secs | PASS | FAIL | SKIP | READINESS-MISS |
|---|---|---|---|---|---|
| 1 | 141 | 102 | 1: `ContextMenu_MakeAnchor_SameEffectAsProperties` | 0 | 2: `Readiness_OrbitFrameP95Under33Ms` (42.46 ms), `SectionReleaseFreeze` |
| 2 | 142 | 102 | 1: `ContextMenu_MakeAnchor_SameEffectAsProperties` | 0 | 2: `Readiness_OrbitFrameP95Under33Ms` (40.80 ms), `SectionReleaseFreeze` |

K's end-state rings had 5 FAIL each; the 4 K2 changes account for the difference. The one FAIL left waits on the decision
request; both MISS names are the budgets missed alone in §7.

## Remaining
- `ContextMenu_MakeAnchor_*`: waits on req-01M98ZG588W0EGQ0QCVH8VN4V4.
- The three budgets missed alone (§7): orbit frame p95, section release freeze, side-view arrow pan.
- The sweep's other 29 files: each flagged site fixed or given a `settle-only:` reason, then widen the source scan to every Desktop test file.
- A Windows load source for Ruling 81, or a ruling on what a MISS means when load is not recorded.
