---
id: investigation-held-drag-frame-cost
title: "Investigation: the held-drag frame on the plan canvas costs 200 ms against a 16.7 ms budget"
type: investigation
status: active
owner: "@timianmalloo"
phase: investigate
tags: [performance, budget, drag, plan-canvas, notify, fan-out, selection, surface, tip-corner, GESTURE-FRAME-BROADCAST-FANOUT]
links:
  - { to: investigation-perf-budget-sweep-2026-12, rel: refines }
  - { to: spec-rounded-wing-tips, rel: relates-to }
  - { to: defect-classes, rel: relates-to }
  - { to: proof-held-drag-frame-cost, rel: relates-to }
review-by: "2026-12-31"
summary: >-
  FU-7. The held frame of T_TC_Perf_PlanHeldDragFrameMeasured (≈ 200 ms against spec A7's 16.7 ms) is attributed to within
  0.2 % with a branch-only probe and Avalonia's own meters. Four verified causes, each with a removal experiment. Every held
  frame republishes a new draft (−160 ms when removed). The surface completion re-runs the whole Notify fan-out (−82 ms).
  A plan-mode selection reconcile raises SelectionChanged on every Notify (−40 ms). Every pane refresh re-refreshes the
  model area (−38 ms). The class is the broadcast Notify on a per-frame path. With all four removed, 41 ms is left.
---

# Investigation: the held-drag frame on the plan canvas

**Track FU-7** · branch `investigate/held-drag-frame-cost` · 2026-12-03. The operator chose "investigate first", so this
report ends at the review stop. It implements no fix.

## 1. Root-cause overview

The budget is spec A7 (`docs/specs/rounded-wing-tips.md:257`): "Dragging a corner or radius handle keeps the plan view
≥ 60 fps". That is a 16.7 ms frame. The check `T_TC_Perf_PlanHeldDragFrameMeasured` drags the LE's last interior point
through the real `PlanCanvas` to the blend-start hold. Its held frame costs a median of 197–203 ms: about 193 ms of update
and 8 ms of render.

A held frame does the full work of a free frame, and that work is a broadcast:

1. **(Verified) Every held frame publishes a new draft.** The session mints `Generation + 1` with patched bytes on every
   frame (`AuthoringSession.cs:974`). `FlushGestureFrame` has no unchanged-draft guard (`WorkbenchController.cs:3266-3292`).
   It re-runs the estimates and calls `Notify`, and the new generation changes the surface key (`SourceKey`, `:1991`), so
   the 3D surface is rebuilt.
   - The held point is not even stable. Over the 68 held frames it slid +0.48 mm in span and −2.43 mm in ordinate while
     the pointer moved straight aft, so 0 of 68 held frames had unchanged bytes (§4.3).
   - Removing the held frame's view work cuts the update phase by **160 ms (−84 %)**.
2. **(Verified) The surface completion re-runs the whole `Notify` fan-out.** `CompleteSurface` ends in `Notify()`
   (`WorkbenchController.cs:2048-2072`), so every pane rebinds to show a mesh that only the 3D view reads. That makes two
   fan-outs per frame. Removing the surface cuts **82 ms**.
3. **(Verified) Every plan-mode `Notify` raises `SelectionChanged`, and that runs a second full pane refresh.** The
   plan-mode reconcile always returns `new Selection.Points(kept)` (`WorkbenchController.cs:2159-2170`). `Selection.Points`
   is a record over `IReadOnlyList<PointRef>`, so `Equals` compares list references and is always false (`:5098-5105`).
   `ShellHost.OnSelectionChanged` then refreshes every pane (`ShellHost.cs:912`). The section-mode reconcile already guards
   this exact case (`WorkbenchController.cs:5130`, release-freeze); the plan path does not. Removing it cuts **40 ms**.
4. **(Verified) Every pane refresh re-refreshes the model area.** `RefreshPanes` calls `ModelView.ShowFoilOpen(foilOpen)`
   (`ShellHost.cs:1034`), which runs `ModelArea.Bind()` and `Refresh()` (`ModelArea.axaml.cs:358-364`), although
   `ModelArea` already refreshes on `Changed`. `ModelArea.RefreshViews` runs 6 times per frame. Removing it cuts **38 ms**.

**Arithmetic of one held frame:** 2 `Notify` × (1 `Changed` + 1 `SelectionChanged`) = 4 pane refreshes, and
2 `Notify` × (1 direct + 2 via `ShowFoilOpen`) = 6 model-area refreshes. The 80-frame drag ran 320 pane refreshes,
480 model-area refreshes and 79 surface builds for one point.

**What it is not.** The plan canvas render (8 ms), the session's hold search (6.6 ms) and the layout call itself
(0.02 ms) are not the cause. Track D's "100 ms with no timer" is the second fan-out (62 ms) plus Avalonia's UI-thread
render and arrange passes (52 ms), which the dispatcher runs inside `RunJobs`.

## 2. Reproduction and method

- **Reproduce:** `CFD_TEST_ONLY=T_TC_Perf_PlanHeldDragFrameMeasured tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --rounded-tips`.
  - On the un-probed baseline run: held n=68, median 196.90 ms, max 269.90 (update 188.00, render 7.99).
  - Free n=12, median 451.95 ms.
  - This matches the symptom.
- **Instrument (branch-only, commit 88cd0b27, not for main):** `src/CfdWorkbench.Desktop/FrameProbe.cs` times named
  scopes per frame on the UI thread:
  - the test's frame phases;
  - the gesture flush (session, estimates, crossing);
  - each `Notify`, split by caller (gesture or surface), with each `Changed` subscriber, the reconcile and
    `SelectionChanged`;
  - the shell pane refresh, by pane and by tail step.
- **Avalonia's own meters.** Avalonia 11.3.14 has the meter `Avalonia.Diagnostic.Meter`. `dotnet-trace` is not installed;
  only `dotnet-dump` is. Its UI-thread histograms `avalonia.ui.measure.time`, `avalonia.ui.arrange.time` and
  `avalonia.ui.render.time` are read through a `MeterListener` with the AppContext switch
  `Avalonia.Diagnostics.Diagnostic.IsEnabled`.
  - These meters closed the dispatcher gap that no product timer covered.
  - With the meter on, the held median was 196.8–202.8 ms; without it, 196.9 ms. The probe's cost is inside run-to-run
    noise.
- **Removal switches:** `CFD_PROBE_SKIP`. Each experiment is one run of the same check, Release, one after another, with no
  other work on the machine. The script is `docs/proof/held-drag-frame-cost/run-experiments.sh`.

## 3. System map (one drag frame)

```
pointer move ─► PlanCanvas.OnPointerMoved ─► controller.UpdateGesture ─► Post(FlushGestureFrame, Render)
RunJobs:
  FlushGestureFrame: session.UpdatePointGesture (hold search) ─► new draft generation (always)
                     WingEstimates.From(draft)          ─► Estimates
                     EdgeHullCrossing
                     Notify #1 ─► Reconcile ─► SelectionChanged ─► ShellHost.RefreshPanes ─► … ShowFoilOpen ─► ModelArea.Refresh
                               ─► RequestSurfaceIfChanged (key has the generation) ─► background surface build (≈ 46 ms)
                               ─► Changed: ShellHost.RefreshPanes ─► … ShowFoilOpen ─► ModelArea.Refresh
                                           ModelArea.Refresh · PlanCanvas.UpdatePlan · ElevationView.Update
  CompleteSurface (posted back) ─► Notify #2 ─► the same fan-out again
  Avalonia measure / arrange / UI-thread render pass
window.UpdateLayout (≈ 0: the layout already ran in RunJobs) ─► plan bitmap render
```

The structure is a broadcast with two amplifiers. Every state change goes through one `Notify`, and every subscriber
rebuilds its whole surface. The selection reconcile doubles each `Notify`. The surface completion doubles each frame.

## 4. Evidence

### 4.1 Attribution of the update phase (baseline run `exp-base`, Release, means per frame)

| Component | Held ms (n=68) | Free ms (n=12) |
|---|---|---|
| Pointer move (canvas handler, posting) | 4.50 | 11.28 |
| Gesture flush | 83.29 | 121.35 |
|   · session update (hold search) | 6.64 | 4.02 |
|   · estimates | 13.08 | 18.62 |
|   · crossing | 1.20 | 1.97 |
|   · `Notify` #1 (gesture) | 62.20 | 95.59 |
| `Notify` #2 (surface completion) | 61.88 | 91.38 |
| Avalonia arrange | 12.09 | 17.53 |
| Avalonia measure | 0.65 | 2.19 |
| Avalonia UI-thread render pass | 40.16 | 57.92 |
| Explicit `UpdateLayout` | 0.02 | 0.05 |
| **Sum of parts** | **202.59** | **301.70** |
| **Update phase measured** | **202.91** | **302.44** |
| **Unattributed** | **0.32 (0.2 %)** | **0.74 (0.2 %)** |
| Plan bitmap render (outside the update phase) | 8.53 | 15.89 |

One held `Notify` (#1, 62.20 ms) splits into:

- `SelectionChanged` → pane refresh: 24.49 ms;
- `ShellHost.OnControllerChanged` → pane refresh: 21.76 ms;
- `ModelArea.OnControllerChanged`: 9.55 ms;
- `PlanCanvas.UpdatePlan`: 4.97 ms;
- `ElevationView.Update`: 0.94 ms;
- reconcile: 0.44 ms;
- surface request: 0.03 ms.

The parts sum to 62.18 ms. `Notify` #2 has the same shape (61.88 ms).

The 4 pane refreshes per held frame, about 91 ms in all (runs `tail1` and `tail2`), split into:

- `ShowFoilOpen` → model-area re-refresh: 43.03 ms;
- Properties bind: 20.34 ms;
- Browser: 10.37 ms;
- Points: 9.55 ms;
- strip and units: 4.34 ms;
- layers, analysis panel and status: 2.30 ms;
- activity rail: 2.09 ms;
- tabs and dock: 0.03 ms;
- source text: 0.06 ms.

Counts per frame, on every held frame:

- 1 new generation;
- 2 `Notify`;
- 2 `SelectionChanged`;
- 4 pane refreshes.

The "free" bucket mixes three kinds of frame (§4.4). Its means are reported as measured, not as a steady state.

### 4.2 Removal experiments (one run each; held medians in ms)

| Experiment (`CFD_PROBE_SKIP`) | What is removed | Held update | Held frame | Δ update vs baseline (191.3) |
|---|---|---|---|---|
| baseline (`exp-base`, `exp-base2`) | nothing | 193.29 / 189.29 | 201.36 / 197.21 | — |
| `heldskip` | a held frame after a held frame does no view work (RC1) | 31.10 | 39.40 | **−160** |
| `surface` | no surface request, so no completion `Notify` (RC2) | 109.18 | 117.29 | **−82** |
| `selstable` | a point selection with equal items is the same (RC3) | 151.32 | 162.36 | **−40** |
| `showfoil` | no `ShowFoilOpen` when the foil-open state is unchanged (RC4) | 153.37 | 161.63 | **−38** |
| `selstable,showfoil,surface` | RC2–RC4 | 81.95 | 90.89 | −109 |
| `selstable,surface,heldskip` | RC1–RC3 | 32.09 | 41.05 | −159 |
| `DOTNET_TieredCompilation=0` | JIT tier-0 code (RC5, free frames) | 218.48 | 227.62 | +27 (no tier-1 PGO) |

- **Necessary:** each removal lowers the held frame by the size its attribution predicts:
  - RC2's 82 ms is the completion `Notify` (62) plus 17 ms of UI-thread render (31.6 → 14.7);
  - RC3's 40 ms is about the two `SelectionChanged` refreshes (2 × 23);
  - RC4's 38 ms is the four `ShowFoilOpen` refreshes (43);
  - RC1 removes the rest of the view work.
- **Sufficient:** the baseline code reproduces each one. The counts (2 `SelectionChanged`, 4 refreshes, 1 new generation
  per frame) are the mechanism observed directly, not inferred from time.
- **Not additive past RC1:** RC2–RC4 are what a republished frame pays. Removing RC1 removes them on held frames.

### 4.3 The held point drifts (Flagged: for the Core hold owner, Ruling 288)

`PROBETRACE` lines record the session's frame and the pointer target. The target span is constant at 0.4044190665 m. The
target ordinate goes from 16.09 to 99.21 mm.

The held frame goes from span 0.404448 m, ordinate 15.273 mm (first hold) to 0.404925 m, 12.847 mm (frame 80). That is
about +7 µm span and −36 µm ordinate per frame. Each held frame rewrites about 1,500 bytes of the draft. So the hold
retreats and slides sideways as the pointer moves further past the limit. A guard on unchanged bytes alone would never fire
on this drag.

Whether this drift is intended by `HoldAtCorner` (`AuthoringSession.cs:992-1006`, "the largest step … from the press toward
this frame") is not in this track's lane. It is the reason the held frame is not a no-op.

### 4.4 The free frame

The 12 free frames are three kinds (`PROBEFRAME`):

- Frames 1–2 move under the 3 px drag threshold. They do no flush: 28–42 ms.
- Frames 3–8 cost 427–489 ms.
- Frames 9–12 cost 208–243 ms, the same as a held frame.

With `DOTNET_TieredCompilation=0`, frames 3–8 drop to a median of 212 ms. **(Verified)** The free-frame premium is JIT tier-0
warm-up on the process's first drag, not the size of the move. A warm free frame costs what a held frame costs, because a
held frame already does the free frame's work.

Track D's 2 mm red run (free frames 44 ms) is mostly sub-threshold frames. It does not show that the cost depends on the
move. That Inferred line in D §3 is superseded.

### 4.5 Disconfirmation

- **"A held frame republishes an unchanged draft"** (the operator's example). **Refuted in its literal form:** the draft
  changes each frame (§4.3). **Kept in substance:** the held frame republishes and pays the full pipeline.
- **"The 3D view retessellates synchronously on the UI thread"** (the operator's example). **Refuted:** the surface is built
  on a background task (`RunSurfaceAsync`, 46 ms median, off the UI thread). Its UI-thread cost is the completion `Notify`
  (62 ms) plus about 17 ms of render pass.
- **The hold search** (the `simplify:` marker at `AuthoringSession.cs:984`). Its upgrade trigger, "a held interior drag
  drops the plan view under 60 fps", has fired. But the measured session update is 6.6 ms, 3 % of the frame.
  - Replacing the bisection would save at most 6.6 ms.
  - The marker's trigger names the outcome, not its own cost, so it fires for causes it does not own. That is a finding
    about the marker, recorded with the class.
- **Measurement artifacts** were ruled out:
  - the meter's overhead is within noise (§2);
  - the per-handler stopwatch loop sums to the `Notify` total within 0.02 ms;
  - three baseline runs agree (held medians 196.9, 197.2 and 201.4 ms).

## 5. Proposed fixes for the found instance

These are proposals only; nothing is implemented. Each fix comes with a regression check that fails on today's code.

- **F1, selection identity (RC3).** The plan-mode `Reconcile` returns `current` when every item is kept. This is the guard
  the section path already has at `:5130`, moved into the one shared reconcile so both paths use it.
  - **Check:** an 80-frame drag raises 0 `SelectionChanged`. Today it raises 160.
  - **Blast radius:** selection consumers that relied on a refresh per `Notify`. Run the full Desktop suite.
  - **Rollback:** revert the one method.
- **F2, model area refreshed once (RC4).** `ShellHost` calls `ShowFoilOpen` only when `foilOpen` changes.
  - **Check:** `ModelArea.RefreshViews` runs at most once per `Notify`. Today it runs 3 times.
- **F3, a surface completion is not a broadcast (RC2).** `CompleteSurface` raises a narrow `SurfaceChanged` that the 3D view
  and the surface note read, instead of `Notify()`.
  - **Check:** a surface completion causes 0 pane refreshes. Today it causes 2.
  - **Follow-on:** coalesce surface requests during a gesture (at most one in flight; the newest wins, as `IssueSurface`
    already does).
- **F4, a held frame does no view work (RC1).** Two parts:
  - (a) Core: the hold is stable under a pointer that moves further past the limit (§4.3, for the hold owner).
  - (b) Desktop: `FlushGestureFrame` skips the estimates, crossing, `Notify` and surface when the draft bytes are
    unchanged.
  - **Check:** held frames after the first emit 0 `view.surface` events and 0 pane refreshes. Today: 79 surface events in
    80 frames.

## 6. Generalization

**Class: GESTURE-FRAME-BROADCAST-FANOUT.** A per-frame gesture path publishes through the controller's broadcast `Notify`.
Each subscriber rebuilds its whole surface, and nothing bounds the work per frame. So the frame costs the sum of every
pane's full rebind, times the number of `Notify` paths a frame triggers (gesture, surface completion, `SelectionChanged`).
It does not cost what changed.

**Siblings:**

| Gesture | Path | Verdict | Evidence |
|---|---|---|---|
| Plan interior point drag (this instance) | `PlanCanvas.cs:722` → `FlushGestureFrame` → `Notify` | **Confirmed, measured** | §4 |
| Plan end point / group drag | same `FlushGestureFrame` (group branch, `WorkbenchController.cs:3273-3284`) | **Confirmed by code**; cost Inferred to match | same flush, same `Notify` |
| Elevation lanes (twist, dihedral, t/c) | `ElevationView.cs:1042` → `UpdateGesture` → `FlushGestureFrame` | **Confirmed by code**; a domain-clamped frame republishes too | same flush |
| Keyboard nudge (plan, elevation) | `Nudge` → `FlushGestureFrame` per key (`WorkbenchController.cs:3197-3198`) | **Confirmed by code** | one full fan-out per key |
| Plan or elevation drag while the section mode is open | `UpdateGestureTarget` → `Notify()` per move with no state change (`WorkbenchController.cs:3161-3165`) | **Inferred** (not measured) | a fan-out per pointer move |
| Every plan-mode `Notify` (estimates landing, surface, assessment) | `Reconcile` → `SelectionChanged` | **Confirmed by count** | 1 extra refresh per `Notify` |
| Tip-corner radius handle drag | canvas-local preview; an unchanged clamped value returns early (`PlanCanvas.cs:1840-1850`) | **Ruled out** | no `Notify` per frame; the good pattern |
| Section editor drag | records the target only; the canvas draws the frame (`WorkbenchController.cs:2392-2404`, `SectionCanvas.cs:864-866`) | **Ruled out** per frame | its release is a separate budget (`SectionReleaseFreeze` 66 ms, D §4) |
| 3D camera orbit and pan | `CameraChanged` only (`NotifyCamera`) | **Ruled out** | not the broadcast |

**This class has been fixed twice before, each time locally:**

- the section-mode selection guard (`WorkbenchController.cs:5128-5130`, "a second full shell refresh on every notify …
  (release-freeze)");
- the section nudge ("a shell refresh per key cost ~209 ms under load", `:3180-3181`).

The plan path kept both shapes. A recurrence means the control was an instance fix, not a class control.

**Broader solution (a reusable rule).** A gesture frame updates only what its frame changed:

- the canvas preview, the readout, and at most one coalesced refresh of everything else;
- slow consumers (estimates, panes, 3D surface) run at most once per frame, and at idle priority during a gesture;
- a frame that changes nothing does nothing;
- equality of value objects that hold lists is by items, not by reference.

The radius handle (`PlanCanvas.cs:1840-1850`) is the in-repo model.

## 7. Phased repair plan

Each phase is code plus tests. Each check below fails on today's code. Frame times are held medians. The expected values
come from the removal runs in §4.2; they are Inferred where no run combined exactly those removals.

| Phase | Scope (code + tests) | Failure mode removed | Check that fails today (ceiling) | Expected held frame | Depends on |
|---|---|---|---|---|---|
| P0 | Normal-path instrumentation: `gesture.end` gains per-frame counts (`Notify`, pane refreshes, model-area refreshes, `SelectionChanged`, surface requests) and the `Notify` fan-out time. This is the timer track D lacked. | "about 100 ms has no timer" | Unit check: `gesture.end` carries the counts. It fails today because the fields are absent. | ≈ 200 (no change) | — |
| P1 | F1, selection identity in the shared reconcile | 2 extra pane refreshes per frame | 80-frame drag: `SelectionChanged` = 0 (today 160) | ≈ 160 (measured 162) | P0 |
| P2 | F2, `ShowFoilOpen` only on change | 4 extra model-area refreshes per frame | model-area refreshes per `Notify` ≤ 1 (today 3) | ≈ 125 (Inferred: 162 − 38) | P0 |
| P3 | F3, narrow `SurfaceChanged` and coalesced requests | a second fan-out per frame | pane refreshes from a surface completion = 0 (today 2) | ≈ 91 (measured with P1+P2: 90.9) | P0 |
| P4 | F4, stable hold (Core) plus an unchanged-draft guard (Desktop) | a held frame doing the full pipeline | held frames after the first: 0 `view.surface`, 0 pane refreshes (today 79, 272) | ≈ 41 (measured 41.05) | P1–P3; Core hold owner |
| P5 | Budget: estimates coalesced off the per-frame path; the 11–12 ms arrange per frame attributed by element and cut; the hold search's 6.6 ms; a warm-up drag before sampling in the check (frames 1–8 are cold, §4.4) | the 41 ms floor | `T_TC_Perf_PlanHeldDragFrameMeasured` gets its ceiling: held median ≤ 16.7 ms and warm free median ≤ 16.7 ms (today ≈ 200 / ≈ 230) | ≤ 16.7 (target; not yet shown reachable) | P4 |
| P6 | Class control: a structural fan-out test over every drag gesture in the sibling table (plan point, group, elevation lane, nudge, plan drag in section mode). It asserts counts, not times: ≤ 1 `Notify`, ≤ 1 pane refresh, 0 `SelectionChanged` with an unchanged selection, ≤ 1 model-area refresh per frame. | the class recurring in a new gesture | fails today: 2 / 4 / 2 / 6 per frame | — | P1–P4 |

The 41 ms left after P4 (run `exp-all`) is:

- move: 4.6 ms;
- session: 6.9 ms;
- Avalonia arrange: 11.4 ms, which runs with no pane refresh at all and is not yet attributed by element;
- UI-thread render pass: 7.4 ms;
- plan bitmap render: 8.4 ms.

P5's target therefore needs cuts in at least three of these. That is stated as a target, not a prediction.

## 8. Residual risk and what would change the diagnosis

- **Gap (named, 52 ms of the held frame):** Avalonia's arrange (12.1 ms) and UI-thread render pass (40.2 ms) are
  attributed by pass, not by element. The meter is per pass. Element-level attribution needs a profiler. `dotnet-trace` is
  not installed on this machine.
- **The free bucket** is attributed as measured, but it mixes sub-threshold, cold and warm frames (§4.4). P5 changes the
  check so it samples warm frames.
- **One fixture.** The numbers are for one wing, one canvas size (615 × 645 DIP) at 200 % scale, on one ARM64 machine.
  A Mac run has not been taken.
- **The hold drift** (§4.3) is Flagged. If it is intended, P4 needs a frame-level "same held place" test rather than a
  byte guard.
- **What would change the diagnosis:** a removal run whose drop differs from its attribution by more than 10 %, or a held
  frame whose counts differ from 2 / 2 / 4.

## 9. Gate record

- **Hypotheses tested:**
  - unchanged-draft republish: refuted as stated, kept in substance;
  - synchronous 3D retessellation: refuted;
  - hold search: refuted as a cause;
  - `Notify` fan-out: confirmed;
  - layout: confirmed, 12.7 ms;
  - move-size dependence: refuted (JIT warm-up instead).
- **Markers harvested** in the drag path (`WorkbenchController.cs`, `ShellHost.cs`, `ModelArea.axaml.cs`, `PlanCanvas.cs`,
  `View3d.cs`, `AuthoringSession.cs`): one relevant `simplify:` marker (`AuthoringSession.cs:984`). Its trigger fired but it
  does not own the cost (§4.5). No `assume:` markers are on the path.
- **Adversarial review:** not convened in this track. The investigator does not self-certify. Review the diagnosis at the
  stop.
- **Instrumentation disposition:** the probe (commit 88cd0b27) stays on this branch and must not merge. Only P0's counts
  belong on the normal path.

**STOP.** This is the review stop. Approve the phases to run before any `/implement`.
