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
  alone-run READINESS-MISS table and two rings; track K3's Ruling 295 red and green, the SETTLE sweep with its allowlist,
  the source scan widened to every Desktop test file, three rings and the full gate. Scripts here reproduce each run; logs
  are kept outside git (see Logs).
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
| `k3-entrypoints.py <src/CfdWorkbench.Desktop>` | track K3: the source files that can start a direct command (§9) |
| `k3-classify.py <tests dir> <table> [--apply]` | track K3: rules every site of the widened scan; `--apply` writes the `settle-only:` notes (§9; per-site line numbers are those at `96949145` with the six fixes, before Ruling 295's patch) |
| `k3-allowlist.py <tests dir>` | track K3: prints the allowlist (every `settle-only:` note) as the §9 table |

Logs: track K wrote them to `.tmp-tests/track-k/` in the branch checkout (`base-main-*`, `red-*`, `alt-*`, `tri-*`,
`end-*`, `run-tests.log`, `summary.txt`, `cluster.txt`). They are gone: the full gate's `rm -rf .tmp-tests`
(`tools/run-tests.sh:27`) removed them (register: PROOF-LOG-UNDER-CLEARED-DIR). The numbers in §1–§5 are the copies quoted
here. Track K2's logs are kept outside git and outside `.tmp-tests`, in the session scratch folder
`%USERPROFILE%/AppData/Local/Temp/claude/fa0ac1bb28ff4c7e/f7092c5a-c57c-4f94-a170-df91283fda6d/scratchpad/track-k2/`
(`run.sh`, `summary.txt`, `bisect-*.txt`, `miss.txt`, one `.log` per run). Track K3's are beside them in `track-k3/`
(`summary.txt`, `scan0.txt`, `scan2.txt`, `table.md`, `allowlist.md`, `ring-*.log`, `run-tests.log`, one `.log` per run), run
through `k2-run.sh` with `K2_OUT` set there. A reboot or cleanup can clear these folders too; the numbers that matter are quoted here.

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
| `ContextMenu_MakeAnchor_SameEffectAsProperties` | stale check, no ruling | see §6; K's suspicion confirmed by a probe | 10/10 targeted | decision request req-01M98ZG588W0EGQ0QCVH8VN4V4, ruled as Ruling 295; landed by track K3 (8767b3d9), see §9 |
| `Analysis_FourViews_At1280x800_AndGeometryUnchangedAt1500x870` | stale check | see §6 | 10/10 targeted | fixed by quoting DESIGN.md §5 item 2 (track K2, b657380e) |
| `SectionStep_Refused_RestoresCertificate` | stale check | see §6 | 10/10 targeted | fixed by quoting Ruling 269 (track K2, ec5f70bc) |

None of these four is a flake or a timing-under-load row: each failed every run with nothing else on the machine. None is a product defect (track K2, §6).

## 4. Release read-out (commit 500a1731)
`PlanCanvas_ReleaseReadout_AfterAResizeMidDrag_NamesTheStationUnderThePointerNow`. Red on the old `PlanCanvas.cs` (`red-readout-1`):
`FAIL ... the release readout names η 0.778; the pointer is at η 0.9638 now (canvas 521, 379.5 -> 457, 379.5)`.
The plan's 0.899 was track J's observation with a smaller resize; this check resizes the window by 160 px.
Gate condition 8 ("the text is read through `TranslatePoint`") was read as: the pointer is mapped through `TranslatePoint`, and the
check reads the model's `ProbeText`, not the rendered text. The Test Architect's join review accepted that reading; its stated
reason is in that review, which is not in this tree, so it is not restated here. Green: `green-k-1`.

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
| `Analysis_FourViews_*` | `1500x870 geometry is unchanged: a view is 571 x 279 at 1500x870 (client 1500x870)` | the conditions band at a 1500 window is 1150 px wide, was 1234 (`docs/proof/dx/red-first.md:133`); 1280: 930, was 1014. Bisect on that width: first bad `14af0062` W10-RAIL-UI, the 84 px `ActivityRail` (`ActivityRailWidth` 84) | DESIGN.md §5 item 2: "7-Area Left Activity Rail (`ActivityRail`, Ruling 277): single canonical area switcher spanning the dock and bottom Analysis panel" | expected width `613 - rail/2`, tolerance unchanged (1 px); the floor and 1280x800 clauses unchanged. The check reads the rail's width; it does not assert 84 itself. The 84 DIP rail is asserted by `NotebookDesktopTests.cs:536` (`ActivityRail.Bounds.Width` within 1 of 84), so a wrong rail width fails there |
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

## 9. Track K3: Ruling 295, the SETTLE sweep and the widened scan
Base `96949145` (K2's branch plus main `5353dafe`, Ruling 295). Logs in the K3 scratch folder (see Logs).

**Ruling 295** (commit 8767b3d9, K2's `contextmenu-open-first.patch`), alone in `--readiness`:
- red before (`r295-red`): `FAIL ContextMenu_MakeAnchor_SameEffectAsProperties InvalidOperationException: context menu: sampling did not settle; provenance accepted`
- green after (`r295-green`): `PASS ContextMenu_MakeAnchor_SameEffectAsProperties`

**The scan rule, widened** (`GroupDragTests.SettleOnlySites`, check `SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion`):
- scope: every `tests/CfdWorkbench.Desktop.Tests/*.cs` file, not two;
- inputs: a button click event, Enter or Return, and now a `Click(` helper call. Only GroupDrag's `Click(rig, …)` pumps; the
  `Click(button)` helpers in eight other files only raise the event, so the old rule counted them as waits and hid their call sites;
- waits: `Pump`, `WaitIdle`, `TypeInto`, the pumping `Click(rig`, and the condition waits the files already use (`U2WaitIdle`,
  `WaitFor`, `WaitUntil`, `PumpUntil`, `PumpToCompletion`, `StationWait`, `Await`, `SpinUntil`), or a `// settle-only: <reason>` note;
- assertions: `Require(`, `Need(`, `Equal(` and `throw new` (the old rule missed `Need` and `Equal`);
- the walk stops without a site at the next member or check, so a click inside a helper body is not a site.

On the branch before the sweep the old rule over every file flagged 94 sites in 26 files (`scan0.txt`); the widened rule flagged
123 sites in 28 files (`scan2.txt`). K's prototype count was 75 on main.

**The sweep.** The deciding rule: an input can start an off-thread direct command only if its target is on a surface that calls a
direct-command entry point. `k3-entrypoints.py` finds the controller members that reach `RunDirectCommandAsync` or
`ApplySectionStepAsync` and the source files that call them: `CatalogDialog`, `ElevationView`, `MainWindow` (save), `ModelArea`,
`PointsPane`, `PropertiesPane`, `PlanCanvas`, `PointsView`, `RebuildPopover`, `SectionCanvas` and `ShellHost`. `k3-classify.py`
then rules each site: a file-wide rule for targets outside those surfaces (view chrome, 3D camera, comb plates, units, rail,
Notebook, Solver setup, AI, dialogs), and a per-site reason for targets on them (read in the handler: `"abc"` refuses before any
work, Return moves focus, a refusal throws before the first await, `EnterSectionAsync` sets `Section` before it returns, the
catalog Enter arms its apply while the fit is pending). It applied the reasons as `// settle-only:` notes on the input lines.
A site with no rule stops the script (exit 1): 0 were unclassified.

Fixed: 5 flagged sites, plus 1 adjacent site the rule cannot see.

| file | line | verdict | reason |
|---|---|---|---|
| `GestureLimitTests.cs` | 47 | fixed (not flagged) | the typed tip is a direct command (`PropertiesPane.CommitWingAsync` → `ApplyChordAsync`); the next Enter could meet `Busy`, so `WaitIdle` |
| `GestureLimitTests.cs` | 52 | fixed | typed root above the maximum: the refusal and its Use offer land after the direct command, so `WaitIdle` |
| `GestureLimitTests.cs` | 59 | fixed | the Use click commits the root maximum, so `WaitIdle` |
| `GestureLimitTests.cs` | 68 | fixed | typed tip below the minimum, so `WaitIdle` |
| `GestureLimitTests.cs` | 78 | fixed | the Use click commits the tip minimum, so `WaitIdle` |
| `StatusStripTests.cs` | 355 | fixed | the root-chord Enter asserted the commit with no wait at all. The helper must not pump (a pump fires the toast hold before the caller hovers, per its summary), so it spins on `AcceptedSource` (which reads the session) for up to 10 s and throws by name |

The fixed checks, alone, 3 runs (`fixed-1..3`): `PropertiesPane_TypedRootAboveMaximum_*`, `PropertiesPane_TypedTipBelowMinimum_*`,
`Toast_Hold_ClosesAfterHold_PausedWhileHovered`, `StatusStrip_CrossingCleared_*`: PASS 4 / FAIL 0 each run.

Ruled out: the allowlist is the `// settle-only:` notes, one per site, each with its reason. `k3-allowlist.py` prints it from
the source. 118 are K3's and 5 are track K's (`GroupDragTests`, `PropertiesViewTests`):

| file | line | verdict | reason |
|---|---|---|---|
| `AnalysisToggleTests.cs` | 274 | ruled out | palette Enter toggles Analysis on the UI thread (no direct command) |
| `CatalogDialogTests.cs` | 128 | ruled out | E817 is a disabled row (Pending admission), so CatalogDialog.ApplyAsync returns at its first guard (DisabledReason not null) before any work |
| `CatalogDialogTests.cs` | 148 | ruled out | Enter while the row's fit is pending arms the apply and returns before any await (CatalogDialog.ApplyAsync) |
| `CatalogDialogTests.cs` | 159 | ruled out | Enter while the row's fit is pending arms the apply and returns before any await (CatalogDialog.ApplyAsync) |
| `ControllerViewTests.cs` | 586 | ruled out | a view-layout control (plate label, picker, Try again) changes layout on the UI thread |
| `ControllerViewTests.cs` | 592 | ruled out | a view-layout control (plate label, picker, Try again) changes layout on the UI thread |
| `ControllerViewTests.cs` | 600 | ruled out | a view-layout control (plate label, picker, Try again) changes layout on the UI thread |
| `ControllerViewTests.cs` | 761 | ruled out | a view-layout control (plate label, picker, Try again) changes layout on the UI thread |
| `ControllerViewTests.cs` | 829 | ruled out | a view-layout control (plate label, picker, Try again) changes layout on the UI thread |
| `ControllerViewTests.cs` | 849 | ruled out | a view-layout control (plate label, picker, Try again) changes layout on the UI thread |
| `ControllerViewTests.cs` | 923 | ruled out | a key table; the press is in the loop body, and it changes view state on the UI thread |
| `DxSectionPanelTests.cs` | 120 | ruled out | the find-alpha dialog's Cancel sets its answer on the UI thread |
| `FolderRefusalDialogTests.cs` | 31 | ruled out | the folder-refusal dialog answers and closes on the UI thread |
| `FolderRefusalDialogTests.cs` | 45 | ruled out | the folder-refusal dialog answers and closes on the UI thread |
| `GroupDragTests.cs` | 508 | ruled out | the check shows a settle reading the old value while the commit is held |
| `GroupDragTests.cs` | 835 | ruled out | Return on the canvas moves focus to the value row; it starts no commit |
| `NotebookDesktopTests.cs` | 184 | ruled out | a Notebook control, outside the direct-command surfaces (entrypoints.py) |
| `NotebookDesktopTests.cs` | 563 | ruled out | a Notebook control, outside the direct-command surfaces (entrypoints.py) |
| `OptimizationDesktopTests.cs` | 153 | ruled out | an Optimization chart toggle, outside the direct-command surfaces (entrypoints.py) |
| `PlanCanvasTests.cs` | 991 | ruled out | Try again re-renders Plan on the UI thread |
| `PlanCanvasTests.cs` | 1226 | ruled out | the Rebuild link opens the popover; it starts no command |
| `PlanCombTests.cs` | 135 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombTests.cs` | 139 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombTests.cs` | 181 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombTests.cs` | 186 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombTests.cs` | 193 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombTests.cs` | 195 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombTests.cs` | 490 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombTests.cs` | 504 | ruled out | a comb plate control (density, scale, summary) is a view preference on the UI thread |
| `PlanCombViewPrefsTests.cs` | 81 | ruled out | a comb plate control (density, scale) is a view preference on the UI thread |
| `PlanCombViewPrefsTests.cs` | 98 | ruled out | a comb plate control (density, scale) is a view preference on the UI thread |
| `PlanCombViewPrefsTests.cs` | 123 | ruled out | a comb plate control (density, scale) is a view preference on the UI thread |
| `PlanCombViewPrefsTests.cs` | 166 | ruled out | a comb plate control (density, scale) is a view preference on the UI thread |
| `PlanCombViewPrefsTests.cs` | 224 | ruled out | a comb plate control (density, scale) is a view preference on the UI thread |
| `PlanCombViewPrefsTests.cs` | 240 | ruled out | a comb plate control (density, scale) is a view preference on the UI thread |
| `PlanCombViewPrefsTests.cs` | 274 | ruled out | a comb plate control (density, scale) is a view preference on the UI thread |
| `PointsPaneTests.cs` | 207 | ruled out | a row click selects the point on the UI thread |
| `PointsPaneTests.cs` | 285 | ruled out | Show selects and frames the point on the UI thread |
| `PointsPaneTests.cs` | 397 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `PropertiesCellsTests.cs` | 438 | ruled out | "abc" does not parse, so Enter refuses on the UI thread and starts no commit |
| `PropertiesCellsTests.cs` | 603 | ruled out | "abc" does not parse, so Enter refuses on the UI thread and starts no commit |
| `PropertiesCellsTests.cs` | 630 | ruled out | "abc" does not parse, so Enter refuses on the UI thread and starts no commit |
| `PropertiesCellsTests.cs` | 815 | ruled out | the definitions link expands a section of the pane |
| `PropertiesCellsTests.cs` | 864 | ruled out | "abc" does not parse, so Enter refuses on the UI thread and starts no commit |
| `PropertiesViewTests.cs` | 561 | ruled out | Enter on an Expander header toggles it; it starts no commit |
| `PropertiesViewTests.cs` | 743 | ruled out | "abc" does not parse, so Enter refuses on the UI thread and starts no commit |
| `PropertiesViewTests.cs` | 977 | ruled out | "abc" does not parse, so Enter refuses on the UI thread and starts no commit |
| `SaveBlockedDialogTests.cs` | 82 | ruled out | the dialog moves to its confirm page on the UI thread |
| `SaveBlockedDialogTests.cs` | 147 | ruled out | the check asserts the in-progress state the click sets before its first await |
| `SaveBlockedDialogTests.cs` | 199 | ruled out | Cancel returns the dialog to its first page on the UI thread |
| `SectionEditorTests.cs` | 78 | ruled out | EnterSectionAsync sets Section on the UI thread before it returns; the check reads Section and Mode |
| `SectionEditorTests.cs` | 447 | ruled out | a dirty station switch is refused before any await (EnterSectionAsync throws DSL-DRAFT-OWNED) |
| `SectionEditorTests.cs` | 595 | ruled out | Finish is blocked, so the shortcut focuses the reason on the UI thread and starts no step |
| `SectionEditorTests.cs` | 626 | ruled out | Return on a section point moves focus to its x field; it starts no commit |
| `SectionMainAreaTests.cs` | 106 | ruled out | the action opens the Section document on the UI thread |
| `SectionMainAreaTests.cs` | 225 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `SetupViewTests.cs` | 346 | ruled out | Apply calls SetupController.UpdateConstraintBound on the UI thread (no direct command) |
| `ShellModelTests.cs` | 527 | ruled out | a native View menu item (layout, display, camera, pan, fit) runs on the UI thread |
| `ShellModelTests.cs` | 564 | ruled out | a native View menu item (layout, display, camera, pan, fit) runs on the UI thread |
| `ShellModelTests.cs` | 606 | ruled out | a native View menu item (layout, display, camera, pan, fit) runs on the UI thread |
| `ShellModelTests.cs` | 632 | ruled out | a native View menu item (layout, display, camera, pan, fit) runs on the UI thread |
| `ShellModelTests.cs` | 666 | ruled out | a native View menu item (layout, display, camera, pan, fit) runs on the UI thread |
| `ShellWindowTests.cs` | 1466 | ruled out | palette Enter runs the check's stub command on the UI thread |
| `ShellWindowTests.cs` | 1829 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `ShellWindowTests.cs` | 2182 | ruled out | Enter on a station row selects the station on the UI thread |
| `ShellWindowTests.cs` | 2594 | ruled out | nothing is pending, so AcceptCandidateAsync throws DSL-IDS-REQUIRED before any await |
| `ShellWindowTests.cs` | 2676 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `ShellWindowTests.cs` | 2739 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `ShellWindowTests.cs` | 3275 | ruled out | Return on the canvas moves focus to the span field; it starts no commit |
| `SolverSetupViewTests.cs` | 137 | ruled out | a Solver setup control, outside the direct-command surfaces (entrypoints.py) |
| `SolverSetupViewTests.cs` | 154 | ruled out | a Solver setup control, outside the direct-command surfaces (entrypoints.py) |
| `SolverSetupViewTests.cs` | 199 | ruled out | a Solver setup control, outside the direct-command surfaces (entrypoints.py) |
| `SolverSetupViewTests.cs` | 269 | ruled out | a Solver setup control, outside the direct-command surfaces (entrypoints.py) |
| `SolverSetupViewTests.cs` | 310 | ruled out | a Solver setup control, outside the direct-command surfaces (entrypoints.py) |
| `SolverSetupViewTests.cs` | 455 | ruled out | a Solver setup control, outside the direct-command surfaces (entrypoints.py) |
| `SolverSetupViewTests.cs` | 468 | ruled out | a Solver setup control, outside the direct-command surfaces (entrypoints.py) |
| `StatusStripTests.cs` | 263 | ruled out | the Solver button activates the Solver document on the UI thread |
| `UiP0HardeningTests.cs` | 320 | ruled out | palette Enter sets the text scale on the UI thread (no direct command) |
| `UiP0HardeningTests.cs` | 331 | ruled out | palette Enter toggles the comb on the UI thread (no direct command) |
| `UiP0HardeningTests.cs` | 343 | ruled out | palette Enter zooms the Plan camera on the UI thread (no direct command) |
| `UiP0HardeningTests.cs` | 1218 | ruled out | the group toggle expands or collapses a Points group on the UI thread |
| `UiW7CadTests.cs` | 127 | ruled out | Return on a single point moves focus to Properties; it starts no commit |
| `UiW7CadTests.cs` | 143 | ruled out | Return on a single point moves focus to Properties; it starts no commit |
| `UiW7CadTests.cs` | 583 | ruled out | the comb summary button opens its disclosure on the UI thread |
| `UiW7ShellTests.cs` | 448 | ruled out | Enter on the Recent list raises RecentRequested to the check's own handler |
| `UnitsSwitchTests.cs` | 198 | ruled out | the units switch is view state on the UI thread |
| `UnitsSwitchTests.cs` | 228 | ruled out | the units switch is view state on the UI thread |
| `UnitsSwitchTests.cs` | 232 | ruled out | the units switch is view state on the UI thread |
| `UnitsSwitchTests.cs` | 244 | ruled out | a key table; the press is in the loop body, and it changes view state on the UI thread |
| `View3dTests.cs` | 375 | ruled out | a 3D camera control sets the camera on the UI thread |
| `View3dTests.cs` | 394 | ruled out | a 3D camera control sets the camera on the UI thread |
| `View3dTests.cs` | 534 | ruled out | a 3D camera control sets the camera on the UI thread |
| `View3dTests.cs` | 688 | ruled out | a 3D camera control sets the camera on the UI thread |
| `Wave10UiTests.cs` | 104 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 112 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 143 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 156 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 169 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 182 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 195 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 205 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 212 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 218 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 534 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 544 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 551 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 715 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 719 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 729 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 755 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 790 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 801 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `Wave10UiTests.cs` | 1028 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave10UiTests.cs` | 1176 | ruled out | a rail, run, results or assist control, outside the direct-command surfaces (entrypoints.py) |
| `Wave11AiUiTests.cs` | 100 | ruled out | an AI settings or assistant control, outside the direct-command surfaces (entrypoints.py) |
| `Wave11AiUiTests.cs` | 125 | ruled out | an AI settings or assistant control, outside the direct-command surfaces (entrypoints.py) |
| `Wave11AiUiTests.cs` | 189 | ruled out | an AI settings or assistant control, outside the direct-command surfaces (entrypoints.py) |
| `Wave11AiUiTests.cs` | 704 | ruled out | the button only toggles CadAssistantBar visibility on the UI thread (ModelArea.ToggleCadAssistantBar); no direct command |
| `Wave11AiUiTests.cs` | 815 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `Wave11AiUiTests.cs` | 940 | ruled out | waits in a bounded loop on the result; the assertion re-reads it |
| `Wave11AiUiTests.cs` | 979 | ruled out | an AI settings or assistant control, outside the direct-command surfaces (entrypoints.py) |
| `Wave11AiUiTests.cs` | 1170 | ruled out | an AI settings or assistant control, outside the direct-command surfaces (entrypoints.py) |
| `Wave11AiUiTests.cs` | 1182 | ruled out | an AI settings or assistant control, outside the direct-command surfaces (entrypoints.py) |

123 ruled-out sites in 29 files.

**The widened scan, red then green** (`--controller-shell`, `CFD_TEST_ONLY=SettleWait_SourceScan`; the scan reads the source,
so no rebuild). A scratch edit put `Settle(window)` back after the Use click at `GestureLimitTests.cs:59` (`scan-red`):
`FAIL SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion InvalidOperationException: an input reaches an assertion through a settle only (SETTLE-BEFORE-OFF-THREAD-COMMIT): GestureLimitTests.cs:59 use.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));`
The file was restored from a copy; then `scan-green-2`: `PASS SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion`.

**Join review corrections (Test Architect, PASS-WITH-CONDITIONS).** Two reasons were false as written and are corrected in
the table above. `CatalogDialogTests.cs:128` is a disabled row, not an armed apply (the armed-apply reason holds at :148 and :159,
where NACA 0012's fit is running). `Wave11AiUiTests.cs:704` clicks `NavCadAssistantButton`, which is on `ModelArea`, a
direct-command surface; its handler is `ModelArea.ToggleCadAssistantBar` (visibility, then `RefreshAssistantStatus`), which reaches
no direct command, so the note stays with that reason. Both checks alone after the change (`reasons-default`):
`PASS CatalogDialog_PendingRowEnter_NothingChanges`, `PASS W12B_CadAssistantTrigger_CommandPalette_AndAutoCollapse`.

**The allowlist size is pinned.** A `// settle-only:` note silences the scan at its site, so the scan check also counts the notes
(`GroupDragTests.SettleOnlyNoteCount`) and fails unless there are exactly `ReviewedSettleOnlyNotes` = 123. The count is raised
only in a reviewed diff. Red, with a scratch 124th note on `View3dTests.cs:1` (`pin-red`):
`FAIL SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion InvalidOperationException: 124 settle-only notes, 123 reviewed: each note silences the scan at its site, so raise the pinned count only in a reviewed diff (docs/proof/track-k-readiness 9)`
(the console dropped the section sign; the message now says "section 9"). The file was restored from a copy; then `pin-green-2`:
`PASS SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion`.

What the scan still cannot see: an arrow-key nudge (inputs are clicks, Enter and Return only), a click raised through a helper
with another name (`U2Click`, a local `Press(button)` lambda), and a commit whose wait is a loop the rule does not name (8 sites
carry "waits in a bounded loop" as their reason).

**End state** (HEAD 1a68b592, Release, alone on the machine; `ring-1..3.log`, `run-tests.log`). Three consecutive readiness rings:

| ring | secs | PASS | FAIL | SKIP | READINESS-MISS |
|---|---|---|---|---|---|
| 1 | 136 | 103 | 0 | 0 | 2: `Readiness_OrbitFrameP95Under33Ms` (49.25 ms), `SectionReleaseFreeze` |
| 2 | 135 | 103 | 0 | 0 | 2: `Readiness_OrbitFrameP95Under33Ms` (50.10 ms), `SectionReleaseFreeze` |
| 3 | 136 | 103 | 0 | 0 | 2: `Readiness_OrbitFrameP95Under33Ms` (46.87 ms), `SectionReleaseFreeze` |

Both MISS names are the budgets K2 measured missing alone (§7); the budgets are unchanged. No new FAIL, so no regression reruns
were needed. Then the full gate, `bash tools/run-tests.sh`, run last:
```
== CfdWorkbench.Core.Tests: 1087 passed, 7 skipped, 0 failed, exit 0
== CfdWorkbench.Desktop.Tests: 1045 passed, 1 skipped, 0 failed, exit 0
== CfdWorkbench.Analysis.Tests: 383 passed, 1 skipped, 0 failed, exit 0
== CfdWorkbench.Cli.Tests: 51 passed, 1 skipped, 0 failed, exit 0
== Python unittest: 16 ran, exit 0
TESTS-GREEN 462 s
```

## Remaining
- The three budgets missed alone (§7): orbit frame p95, section release freeze, side-view arrow pan.
- The scan's blind spots (§9): arrow-key nudges; clicks through differently named helpers (`U2Click`, a local `Press(button)`);
  `MenuItem.ClickEvent` (11 raises in the Desktop tests, none live today); `Command.Execute`; and bounded `while (` loops whose
  condition is a proxy for the commit (e.g. `ShellWindowTests.cs:1829` waits for the alert panel to hide, then asserts the
  inspection). Each would need its own rule and its own red.
- A Windows load source for Ruling 81, or a ruling on what a MISS means when load is not recorded.
