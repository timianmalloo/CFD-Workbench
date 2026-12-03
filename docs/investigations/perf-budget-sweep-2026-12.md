---
id: investigation-perf-budget-sweep-2026-12
title: "Investigation: performance-budget sweep of specs and designs, and the held-drag frame time"
type: investigation
status: active
owner: "@timianmalloo"
phase: investigate
tags: [performance, budget, readiness, measurement, tip-corner, drag, plan-canvas, PERF-BUDGET-UNMEASURED]
links:
  - { to: defect-classes, rel: relates-to }
  - { to: spec-rounded-wing-tips, rel: relates-to }
  - { to: spec-cfd-workbench-v1, rel: relates-to }
  - { to: design-m12b-points, rel: relates-to }
  - { to: design-m12b2-3d-elevations, rel: relates-to }
  - { to: design-area3-analysis, rel: relates-to }
review-by: "2026-12-30"
summary: >-
  Track D of the tip-corner follow-ups. A bounded search over docs/specs and docs/design finds 23 budget lines. For each,
  the budget is quoted with file:line, the check that measures it is named, and a value is taken only from an emitted
  MEASURE, READINESS or COST line. A new Desktop check measures the frame a user sees while an interior LE drag is held
  at the blend-start limit on the plan canvas: about 200 ms held and 330-470 ms free (provisional, busy machine), against
  the spec's 60 fps (16.7 ms). The controller's own timers cover under half of that frame.
---

# Investigation: performance-budget sweep (2026-12) and the held-drag frame time

**Result first.**

- **Held drag:** a held interior-point drag on a rounded wing costs about **200 ms per frame** on the plan canvas. A
  free frame in the same drag costs **330-470 ms**. The budget is **≥ 60 fps** (16.7 ms), from
  `docs/specs/rounded-wing-tips.md:257`. The numbers are **provisional**: other tracks were building on this machine.
- **Sweep:** 23 budget lines in the fixed set. **Measured: 7. Partly measured: 9. Not measured: 7.**
- **A second budget over its target in the re-take:** orbit p95 frame **41.16 ms** against **≤ 33 ms** (R02, R06,
  R20, R22). The harness printed `READINESS-MISS` because Windows records no load average. This is provisional.
  - "Measured" means every budget on the line has a value from an emitted line.
  - "Partly measured" means at least one budget on the line has a value, and at least one does not.
- **Defect class:** PERF-BUDGET-UNMEASURED (`docs/lessons/defect-classes.md`). The tip-corner rows were controlled on
  2026-11-30. This sweep covers the rest.

## 1. The row set: search rule and count

The row set was fixed before any row was read. It is the output of this search, run at commit `49a93028`:

- **Paths:** `docs/specs/*.md` (6 files) and `docs/design/*.md` (40 files). Top level only.
- **Condition A (a comparator and a time unit):**

  ```
  (≤|<=|<|≥|>=|\bunder|\bwithin|\bat most|\bno more than|\bbelow)[ ~]*[0-9][0-9.,]*[  ]?(ms|s|fps|seconds?|milliseconds?)\b|[0-9]+ ?fps\b
  ```

- **Condition B (a budget word on the same line):**

  ```
  [Bb]udget|[Pp]erformance|[Ll]atency|fps|frame|p9[059]|[Mm]edian|[Rr]espons|per (edit|drag|frame|keystroke|edge|call|step|read|save|open|tick|move)
  ```

- **Command:** `grep -nE "$A" docs/specs/*.md docs/design/*.md | grep -E "$B"`.
- **Counts:**
  - A loose search (any number followed by `ms` or `fps`) finds 318 lines.
  - Condition A alone finds 239 lines. 173 of them are in `docs/design/area3-analysis.md`. They are test-cost
    estimates such as `est. < 5 ms`, not product budgets.
  - **A and B together find 23 lines. These 23 lines are the fixed set.** On reading, all 23 state a budget. None was
    excluded.

**Rule for the value column.** A value is quoted only from an emitted line: `MEASURE`, `READINESS`,
`READINESS-MEASURE`, `READINESS-MISS` or `COST`. Two sources are used:

- **Re-take 2026-12-03** (UTC 00:55-00:59): the existing checks were run once on this branch's Release build, on
  the Windows ARM64 laptop, while other tracks were building. These values are **provisional**. The coordinator
  re-takes them on a quiet machine. The commands are in §4.
- **Committed captures**, quoted with their file and commit date, where the re-take did not cover a check.

A check that only asserts a bound (it fails above the limit, but prints no value) is recorded as **"assertion only"**.
It is counted as not measured: a pass says the value was under the limit once, not what the value was.

**Limits of the rule.**

- A budget written with no comparator ("target 16 ms") or with the comparator and the budget word on different wrapped
  lines is found only when another clause on the same line matches. Two wrapped design rows (R14, R19) were found that
  way. Their continuation lines are quoted in the row.
- Size and memory budgets on a matched line (the `< 250 KB` HTML mockup, the 1.5 GB working set) are quoted for
  completeness. They are outside the time rule.

## 2. The rows

Values marked **(re-take)** come from the 2026-12-03 run. Others name their source. "FU-n" is a follow-up in §5.

| # | file:line | Budget (verbatim) | Check that measures it | Value | Status |
|---|---|---|---|---|---|
| R01 | `docs/specs/ai-guided-design-notebook.md:229` | "local solvers (`PanelMethod`, `NeuralFoilPolarSource`, `VortexLattice`, `StripCoupler`) execute in-process across the derived operating points (`≤ 5 s` p95 on reference desktop)" | none. `TipCorner_Perf_NotebookCandidateBuildMeasured` times the candidate **geometry** build only, not the solves. | not measured. Nearest line: `MEASURE notebook candidate ms: sharp build 52.2, rounded build 699.0` (re-take). | not measured · FU-1 |
| R02 | `docs/specs/ai-guided-design-notebook.md:245` | "Notebook open ≤ 200 ms; local candidate materialization + 2D/3D local analysis across 3 operating points ≤ 5.0 s p95 on reference desktop; interactive 3D orbit ≥ 30 fps; HTML mockup `< 250 KB` uncompressed" | open: none. 5.0 s: none. Orbit: `Readiness_OrbitFrameP95Under33Ms` (Desktop readiness). Mockup size: none (size, not time). | orbit: `READINESS Readiness_OrbitFrameP95Under33Ms value_ms=41.158 target_ms=33 samples=40 median_ms=8.445` then `READINESS-MISS … load=not-recorded` (re-take): **over 33 ms, provisional**. Open and 5.0 s: not measured. | partly · FU-1, FU-2 |
| R03 | `docs/specs/ai-guided-design-notebook.md:283` | "**Performance budget** — ≤ 200 ms open, ≤ 5 s local synthesis+analysis, ≥ 30 fps 3D orbit, `< 250 KB` HTML mockup." | Restates R02. Same checks. | as R02 | partly · FU-1, FU-2 |
| R04 | `docs/specs/ai-guided-design-notebook.md:514` | "Local solver latency `≤ 5 s` for 3 operating points" (the row says "**Inferred** … Must be benchmarked … during `/implement`") | none | not measured | not measured · FU-1 |
| R05 | `docs/specs/cfd-workbench-v1.md:1246` | "a numeric change is echoed in the inspector, the status strip and the canvas within 100 ms p95 on the reference fixture (A8.1)" | `Readiness_NewFoilDrag_FrameP95Under100Ms` (Desktop readiness). It times `FlushGestureFrame` on a bare controller. It does not time the echo in the inspector, the strip or the canvas. | `READINESS Readiness_NewFoilDrag_FrameP95Under100Ms value_ms=20.719` (re-take) (re-take); `value_ms=17.771` (`docs/proof/msp/subset.stdout.txt`, 2026-10-09). Controller part only. | partly · FU-3 |
| R06 | `docs/specs/cfd-workbench-v1.md:1309` | "edit feedback p95 ≤ 100 ms, preview regeneration p95 ≤ 250 ms, CAD ↔ analysis toggle p95 ≤ 250 ms, orbit p95 frame time ≤ 33 ms over a 10 s recorded interaction, cold launch ≤ 5 s; Results: a reduced surface artifact of 500k triangles loads ≤ 2 s and replays at ≥ 20 samples/s from cache — **proposed targets, measured by `geometry.preview`, `results.load` and per-view events**" | edit feedback: as R05. Preview regeneration: `Readiness_ChannelDragWith3dVisible_GestureEndP95` and `view_surface_41x101` lines. Toggle: `Toggle_LayersFirstFrame_P95WithinPreviewBudget`. Orbit: `Readiness_OrbitFrameP95Under33Ms`. Cold launch: none. Results load and replay: none, and **no `results.load` event exists in `src/`** (grep, 0 files). | edit: as R05. Preview: `MEASURE view_surface_41x101_ms median=3.9 max=4.2` (re-take, sharp example wing). On the rounded wing of §3 the `view.surface` median is 46.82 ms. Toggle: `COST Toggle_LayersFirstFrame_P95WithinPreviewBudget 2.020` (the check's p95, ms; the harness's second `COST` line for the same check, 412.1, is the whole check's run time). Orbit: `READINESS Readiness_OrbitFrameP95Under33Ms value_ms=41.158 target_ms=33 samples=40 median_ms=8.445` then `READINESS-MISS … load=not-recorded` (re-take): **over 33 ms, provisional**. Cold launch, results load, replay: not measured. | partly · FU-3, FU-4, FU-5 |
| R07 | `docs/specs/cfd-workbench.md:277` | "Editing feedback p95 ≤100 ms, preview regeneration p95 ≤250 ms, orbit ≥30 fps, cold launch ≤5 s. Exact machines fixed in architecture spike; no measured claim yet" | The earlier spec. Same budgets as R06, same checks. | as R06 | partly · FU-4 |
| R08 | `docs/specs/guided-ai-assistant.md:203` | "Deterministic `GuideContextSnapshot` + `NextActionHint[]` refresh `≤ 10 ms`; local preview compilation + SVG morph render `≤ 100 ms` (hold-policy toggles `< 50 ms`, 0 LLM tokens); local `PanelMethod` + VLM/strip profile lift preview `≤ 2.5 s` p95 on reference desktop; HTML mockup `< 250 KB` uncompressed" | none. `GuideContextSnapshot` and `NextActionHint` do not exist in `src/` (grep, 0 files): the surface is not built. | not measured | not measured · FU-6 |
| R09 | `docs/specs/rounded-wing-tips.md:257` | "Dragging a corner or radius handle keeps the plan view ≥ 60 fps (blend rebuild < 2 ms per edge). The geometry check stays within `ProofBudget`." | Blend rebuild: `TipCorner_Perf_BlendBuildAndSearchesMeasured` (Core). Interior drag: `TipCorner_Perf_285_InteriorDragFrameMeasured` (Core, session only). Plan-view frame: **`T_TC_Perf_PlanHeldDragFrameMeasured` (new, Desktop, §3)**. ProofBudget: `Readiness_ProofWork_WorstFixtureWithinQuarterOfLimit` (Core readiness). | `MEASURE tip-corner ms: parse 0.22, effective (2 blends) 0.95` (≈ 0.48 ms per edge, under 2 ms). `MEASURE interior-drag frame ms: sharp 0.69, rounded free 2.15, held at flat 11.42, held at blend start 8.01`. **Plan-view frame: held median ≈ 200 ms, free median 330-470 ms (§3): over 16.7 ms by about 12×.** `MEASURE proof_work … fixture_assess_max=10498824 … limit=1000000000` (1.0 % of the limit). All re-take. | measured · **over budget** · FU-7 |
| R10 | `docs/design/ai-guided-design-notebook.md:258` | "mid-run `CancellationToken` cancels `<= 500 ms`" (T-NB-07) | `NotebookOrchestratorTests` (Analysis) asserts `cancelSw.ElapsedMilliseconds <= 500` and prints the value only on failure. | assertion only | not measured · FU-8 |
| R11 | `docs/design/ai-guided-design-notebook.md:270` | "Local 3-OP solver latency `<= 5 s` p95 inside notebook loop" (marked **Inferred**, "Must benchmark … during Wave 13B `/implement`") | none | not measured | not measured · FU-1 |
| R12 | `docs/design/area3-analysis.md:93` | "toggle p95 ≤ 250 ms is a product target, not an M1 gate" | `Toggle_LayersFirstFrame_P95WithinPreviewBudget` (Desktop readiness), `COST` line | `COST Toggle_LayersFirstFrame_P95WithinPreviewBudget 2.020` (the check's p95, ms; the harness's second `COST` line for the same check, 412.1, is the whole check's run time) (re-take) | measured |
| R13 | `docs/design/area3-analysis.md:620` | "Toggle p95 ≤ 250 ms and Evaluate duration are measured by telemetry; neither is an M1 gate" | as R12 | `COST Toggle_LayersFirstFrame_P95WithinPreviewBudget 2.020` (the check's p95, ms; the harness's second `COST` line for the same check, 412.1, is the whole check's run time) (re-take) | measured |
| R14 | `docs/design/area3-analysis.md:732` (wraps to 733-734) | "Budgets: **≤ 5 s Release for the harness, run-tests wall ≤ 50 s** (10 s kept for contention with Desktop), and **≤ 0.5 s per check** except the two named A8.4 exemptions **F-1 and F-6 at ≤ 1.5 s each**" | The Analysis harness prints a `COST <check> <ms>` line per check. The join gate that enforced these limits was retired: AGENTS.md says "There is no local readiness ring and no test budget". | Not re-taken: the fast ring was not run in this sweep. Example of the line: `COST SolverSetup_WindowsLiveSurvey_ReadOnlyUnderFiveSeconds 344.547` (re-take). | not measured · FU-9 |
| R15 | `docs/design/area3-analysis.md:807` | "`Toggle_LayersFirstFrame_P95WithinPreviewBudget` (the measurement: p95 ≤ 250 ms, A8.1; failing input a 300 ms injected delay)" | as R12 | `COST Toggle_LayersFirstFrame_P95WithinPreviewBudget 2.020` (the check's p95, ms; the harness's second `COST` line for the same check, 412.1, is the whole check's run time) (re-take) | measured |
| R16 | `docs/design/guided-solver-setup.md:67` | "elapsed `133 ms` (< 5 s budget)" | `SolverSetup_WindowsLiveSurvey_ReadOnlyUnderFiveSeconds` (Analysis) | `COST … 344.547` ms (re-take). The design's 133 ms is the CLI survey on 2026-11-23. | measured |
| R17 | `docs/design/guided-solver-setup.md:204` | "Read-only, no consent, < 5 s budget (measured, §8)." | as R16 | as R16 | measured |
| R18 | `docs/design/local-sweeps.md:636` | "guarantees deterministic cancel ≤ 250 ms" (and "1.5 GB budget, Ruling 263", memory) | Cancel: `SweepTests` (Analysis) asserts `cancelMs <= 250.0`; it prints the value only on failure. Memory: `Measure_DocumentAtCap_OpenSavePeak` prints `peak_working_set_bytes`, but runs only under `CFD_MEASURE_CAP=1`. | assertion only | not measured · FU-8 |
| R19 | `docs/design/m12b-points.md:847` (wraps from 846) | "drag frame (update + estimates + render) target 16 ms, ceiling 100 ms p95 (CAD-03); commit p95 ≤ 250 ms on New foil, hard ceiling the 1 s proof budget; Plan render ≤ 8 ms at 1440 × 900. All **Inferred** until `gesture.end` measures them" | Drag: `Readiness_NewFoilDrag_FrameP95Under100Ms` (update only; estimates and render are not in its timer). Commit: `Readiness_NewFoilCommit_P95Under250Ms`. Plan render: `Readiness_PlanRender_Under8Ms`. Proof: as R09. | drag `READINESS Readiness_NewFoilDrag_FrameP95Under100Ms value_ms=20.719` (re-take); commit `READINESS Readiness_NewFoilCommit_P95Under250Ms value_ms=75.786`; plan render `READINESS-MEASURE PlanRender median 4.85 ms target 8.00 ms` (re-take) | measured (drag partly: no render in the timer) · FU-3 |
| R20 | `docs/design/m12b2-3d-elevations.md:132` | "orbit p95 frame ≤ 33 ms; edit feedback p95 ≤ 100 ms" | as R06 (orbit, edit) | orbit `READINESS Readiness_OrbitFrameP95Under33Ms value_ms=41.158 target_ms=33 samples=40 median_ms=8.445` then `READINESS-MISS … load=not-recorded` (re-take): **over 33 ms, provisional**; edit as R05 | measured |
| R21 | `docs/design/m12b2-3d-elevations.md:735` | "`Placement.Surface` ≤ 25 ms (measured 13.1–24.0 ms warm with the grid maximum, spike …)" | `Readiness_Surface41x101_Under25Ms` (Core readiness) | `MEASURE surface_41x101_ms=15.302` (re-take) | measured |
| R22 | `docs/design/m12b2-3d-elevations.md:737` | "orbit frame p95 ≤ 33 ms at 1440 × 900 (spec target); a channel drag frame p95 ≤ 100 ms with the 3D view visible (CAD-03)" | Orbit: `Readiness_OrbitFrameP95Under33Ms`. Channel drag: `Readiness_ChannelDragWith3dVisible_GestureEndP95`. | orbit `READINESS Readiness_OrbitFrameP95Under33Ms value_ms=41.158 target_ms=33 samples=40 median_ms=8.445` then `READINESS-MISS … load=not-recorded` (re-take): **over 33 ms, provisional**; channel drag `MEASURE gesture_end_3d_visible update_p95_ms=1.7 estimates_p95_ms=2.9 frames=55` (session and estimates only, sharp wing) (re-take) | measured |
| R23 | `docs/design/visible-presentation.md:41` | "cold launch <=5 s, numeric feedback p95 <=100 ms, Preview p95 <=250 ms and Cancel <=250 ms." | Cold launch: none. Numeric feedback: as R05. Preview: as R06. Cancel: as R18 (assertion only). | cold launch and cancel: not measured; the rest as R05/R06 | partly · FU-5, FU-8 |

**Tally (23 rows):**

- **Measured (7):** R09, R12, R13, R15, R16, R17, R21.
- **Partly measured (9):** R02, R03, R05, R06, R07, R19, R20, R22, R23.
  - R05, R19, R20 and R22 have a check, but its timer covers only the controller's session update. The budget names the
    whole frame (update, estimates and render, or the echo on screen). §3 shows these differ by about 10×.
- **Not measured (7):** R01, R04, R08, R10, R11, R14, R18.

## 3. The held-drag frame on the plan canvas

**Check:** `T_TC_Perf_PlanHeldDragFrameMeasured` in `tests/CfdWorkbench.Desktop.Tests/TipCornerDesktopTests.cs`,
suite `--rounded-tips`.

**What it drives.** It uses Ruling 288's fixture: the example wing with a 40 mm LE corner. It presses the LE's last
interior point on the real `PlanCanvas` and moves the pointer aft in 40 steps to 50 mm, then 40 more steps to 100 mm.

**What one frame is.** One frame is:

1. the pointer-move event on the canvas;
2. `Dispatcher.UIThread.RunJobs()`, which runs the Render-priority gesture flush that the move posts
   (`WorkbenchController.ScheduleGestureFrame`): the session update, the estimates, and `Notify`;
3. one `window.UpdateLayout()`;
4. a render of the plan canvas into a bitmap. This is the same method `Readiness_PlanRender_Under8Ms` uses.

A frame counts as "held" when `controller.GestureLimit` is set after it.

**When it fails.** It fails when the point did not move, when no frame held, or when fewer than 30 frames were sampled.
It has no time ceiling. The values are reported, and the ceiling waits for the quiet-machine re-take (FU-7).
The loop always takes 80 frames, so the 30-frame guard fails only if a later edit shortens the loop or drops frames.
The red run below exercises the hold condition, not that guard.

**Red, then green** (Release, `CFD_TEST_ONLY="T_TC_Perf_PlanHeldDragFrameMeasured" … --harness --rounded-tips`):

- **Red:** the reach was set to 2 mm, a drag that never reaches the blend start. Exit 1:

  ```
  MEASURE plan held-drag frame ms: free n=80 median 44.19 max 241.13 (update median 25.71, render median 16.53); held n=0; canvas 615x645; moved 3.58 mm of 2 mm; limit none
  FAIL T_TC_Perf_PlanHeldDragFrameMeasured InvalidOperationException: The drag never reached the hold: no held frame
  ```

- **Green:** the reach was restored to 50 mm. Exit 0 on all six runs. The last run:

  ```
  MEASURE plan held-drag frame ms: free n=12 median 467.23 max 510.66 (update median 450.64, render median 15.91); held n=68 median 200.63 max 268.92 (update median 193.04, render median 8.19); canvas 615x645; moved 12.85 mm of 50 mm; limit BlendStart; gesture.end update_p95 10.65 estimates_p95 35.90 frames 78 three_d_visible True; events 80 [view.surface=79,gesture.end=1]; view.surface ms median 46.82 max 128.75
  PASS T_TC_Perf_PlanHeldDragFrameMeasured
  ```

**Provisional values (6 green runs, busy machine, 200 % scale, canvas 615 × 645 DIP):**

| Frame | n | Median ms | Max ms | Update-phase median ms | Render median ms |
|---|---|---|---|---|---|
| free | 12 | 328-467 | 401-546 | 319-451 | 14.3-16.8 |
| held | 68 | 201-220 | 269-340 | 193-209 | 8.2-9.2 |

**What the numbers say.**

- **(Verified)** The render of the plan canvas is not the cost: 8-17 ms.
- **(Verified)** Almost the whole frame is the update phase: the pointer event, the dispatcher jobs and one layout pass.
- **(Verified)** The controller's own timers cover only part of that phase:
  - `gesture.end` reports session-update p95 ≈ 9-11 ms. This matches the Core measure of 8-11 ms per held frame.
  - It reports estimates p95 ≈ 34-36 ms.
- **(Verified)** With the 3D view visible (the default layout), the drag emitted 79 `view.surface` events in 80 frames.
  Their median was ≈ 47 ms.
- **(Inferred)** Session, estimates and surface add up to roughly 90 ms of the ≈ 195 ms held update phase. About 100 ms
  per held frame is still **unattributed**. It is spent in `Notify` subscribers, layout or other dispatcher jobs.
  - The model: the posted jobs run one after another on the UI thread, so their times add.
  - The gap that forces the inference: no event times the `Notify` fan-out.
  - The next step is a profile (FU-7), not a guess.
- **(Inferred)** A free frame costs more than a held one. The cause is not measured. A free frame moves the draft, so the
  estimates, the surface and the projections change. A held frame keeps the draft at the limit.
- **(Verified)** The 2 mm red run's free frames cost a median of 44 ms. That is the same wing and the same point, with
  small moves. The per-frame cost therefore depends on the move, not only on the wing.

## 4. How the values were taken

All values come from the Release build of this branch. The coordinator re-takes them on a quiet machine:

```
bin=bin/Release/net10.0
CFD_TEST_ONLY="TipCorner_Perf_BlendBuildAndSearchesMeasured,TipCorner_Perf_285_InteriorDragFrameMeasured,TipCorner_Perf_NotebookCandidateBuildMeasured" tests/CfdWorkbench.Core.Tests/$bin/CfdWorkbench.Core.Tests.exe --harness
CFD_TEST_ONLY="SolverSetup_WindowsLiveSurvey_ReadOnlyUnderFiveSeconds" tests/CfdWorkbench.Analysis.Tests/$bin/CfdWorkbench.Analysis.Tests.exe --harness
tests/CfdWorkbench.Core.Tests/$bin/CfdWorkbench.Core.Tests.exe --harness --readiness
tests/CfdWorkbench.Analysis.Tests/$bin/CfdWorkbench.Analysis.Tests.exe --harness --readiness
tests/CfdWorkbench.Desktop.Tests/$bin/CfdWorkbench.Desktop.Tests.exe --harness --readiness
CFD_TEST_ONLY="T_TC_Perf_PlanHeldDragFrameMeasured" tests/CfdWorkbench.Desktop.Tests/$bin/CfdWorkbench.Desktop.Tests.exe --harness --rounded-tips
```

The re-take also printed lines that no row in the fixed set cites. They are kept here because they are over their own
check's target:

- `READINESS SectionStepApply value_ms=56.6098` then `READINESS-MISS SectionStepApply assume: under 5 ms is false; move steps off-thread` (Core).
- `READINESS SectionReleaseFreeze value_ms=66.090 target_ms=50` then `READINESS-MISS SectionReleaseFreeze UI thread blocked past 50 ms` (Desktop).
**Not timing, handed back to the coordinator.** These correctness checks failed in the readiness tiers during the
re-take. They are outside this track and were not investigated. The machine was busy, so some may be contention
failures. Each needs a re-run on a quiet machine before anyone reads it as a defect.

- Analysis `--readiness` (exit 1): `FAIL Polar_CstResidual_ShownAndLimit … over the limit … expected True; actual False`.
- Desktop `--readiness` (exit 1), 8 checks:
  - `PlanCanvas_CrossingMarker_OnlyWhileReleaseWouldBeRefused` ("the bracket does not straddle the refusal");
  - `Analysis_FourViews_At1280x800_AndGeometryUnchangedAt1500x870`;
  - `SectionMainArea_Tabs_PlanSectionFoilSource_SampleGone`;
  - `SectionCommands_EveryRow_RunsOrNamesReason`;
  - `Properties_SectionPointTypedX_OneStepExact`;
  - `Properties_SectionPointTypedMmX_ConvertedAtStationChord`;
  - `ContextMenu_MakeAnchor_SameEffectAsProperties`;
  - `SectionStep_Refused_RestoresCertificate` (timeout).

## 5. Follow-ups (the unmeasured rows)

Ranked by risk: how likely the budget is missed, times how much a user feels a miss.

| # | Follow-up | Rows | Risk |
|---|---|---|---|
| FU-7 | **Profile the held and free plan-drag frame** (for example `dotnet-trace` on `T_TC_Perf_PlanHeldDragFrameMeasured`) to attribute the ≈ 100 ms the controller's timers do not cover. Measure first, then fix (no Hunch Optimization). Then give the check a ceiling from the quiet-machine re-take. The same profile should answer whether the 3D surface rebuild per drag frame (79 in 80) is intended during a gesture; m12b2 §11 names a 21 × 51 gesture mesh as its upgrade trigger. | R09 | **High.** Measured 12× over its budget on the main editing gesture. |
| FU-1 | Emit a timing line for the Notebook's 3-operating-point local solve (candidate build + `PanelMethod` + `NeuralFoilPolarSource` + `VortexLattice` + `StripCoupler`), against the 5 s p95 budget. Today the rounded candidate **build alone** is 699 ms (re-take) before any solve. | R01, R02, R03, R04, R11 | **High.** A user-facing wait, stated four times, never measured. |
| FU-3 | Widen the edit-feedback measure from `FlushGestureFrame` to the echo the spec names (inspector, status strip, canvas render). The bare-controller p95 (≈ 17 ms in the October captures) is not what the user sees: §3 shows the full frame is about 10× the controller part. | R05, R06, R19, R20, R23 | **High.** The same blind spot as R09, on every point drag. |
| FU-5 | Measure cold launch (≤ 5 s): the harness already prints `STAGE … elapsed_ms`, but no stage spans process start to first interactive frame. | R06, R07, R23 | Medium. Seen once per session, but it is the first impression. |
| FU-8 | Make the two cancel assertions print their value on every run (`MEASURE cancel_ms=…`) so a pass carries a number: notebook ≤ 500 ms, sweeps ≤ 250 ms. | R10, R18, R23 | Medium. The checks exist; only the number is missing. |
| FU-2 | Measure Notebook open (≤ 200 ms). | R02, R03 | Medium-low. |
| FU-4 | `results.load` is named as the measuring event but does not exist in `src/`. When Results lands, add the event, or change the spec text. | R06, R07 | Low now (the feature is not built); high once it is. |
| FU-9 | Decide whether the area3 §13 test-time budgets (≤ 0.5 s per check, F-1/F-6 ≤ 1.5 s, harness ≤ 5 s) still stand after the readiness ring was retired. If they do, read them from the `COST` lines. If not, mark them retired in the design. | R14 | Low. Test time, not product time. |
| FU-6 | The guided assistant's budgets (≤ 10 ms refresh, ≤ 100 ms morph, < 50 ms toggles, ≤ 2.5 s lift preview) need a measurement when the surface is built. | R08 | Low now (not built). |

**Top 5 unmeasured budgets by risk:**

1. R01-R04, R11: Notebook 3-operating-point local solve ≤ 5 s p95.
2. R05/R06/R19/R20/R23: edit feedback ≤ 100 ms p95, measured as the user sees it (inspector, strip, canvas).
3. R06/R07/R23: cold launch ≤ 5 s.
4. R10/R18/R23: cancel ≤ 250 ms (sweeps) and ≤ 500 ms (notebook), assertion only.
5. R02/R03: Notebook open ≤ 200 ms.

R09's plan-view frame is now measured and **over budget**. It is FU-7, ranked above all of these.
