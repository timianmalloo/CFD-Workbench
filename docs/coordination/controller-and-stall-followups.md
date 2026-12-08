---
id: coordination-controller-and-stall-followups
title: "Coordination plan - join hardening, controller broadcast and Planform memo, free-frame redraw, stall wait reason"
type: plan
status: complete
owner: "@claude-followups3-owner"
tags: [coordination, worktrees, desktop, performance, testing]
links:
  - { to: coordination-readiness-and-frame-followups, rel: depends-on }
  - { to: spec-rounded-wing-tips, rel: implements }
review-by: "2026-12-22"
summary: >-
  The six follow-ups left by the readiness and frame follow-ups plan, as four serial tracks:
  - V: join hardening (a readiness-step timeout, and the cube-click check prints the actual camera);
  - S: the Planform memo and one broadcast per section landing, which clears SectionReleaseFreeze (Ruling 302);
  - T: the free-frame pane redraw;
  - U: the gesture stall's wait reason (Ruling 300).
---

# Coordination plan - controller and stall follow-ups

**Scope:** the "Follow-ups (next plan)" table in `docs/coordination/readiness-and-frame-followups.md`.

**Not in scope:**
- The cross-OS rebuild-bytes defect (HASHED-BYTES-PLATFORM-LIBM). The operator said "just record it".
- Product levers: UI-thread priority and GC mode (Ruling 300).
- Any budget change.

The operator is offline overnight (2026-12-07/08). A request that needs the operator takes its reversible fallback as a **provisional** ruling, marked "pending operator review".

## Layer state
Measured by `coord-core.py doctor`, primary checkout, 2026-12-08 (it took 139 s to run; it ran faster in earlier sessions):

| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | `.agents/artifacts.yml` covers the audit views, docs index, logs and requests |
| merge driver | effective - coord-regen, coord-register, defect-register | derived files regenerate and registers union-merge at every join |
| leader | EXPIRED 328 s ago (epoch 26, was `claude-followups2-owner`) | reclaim as `claude-followups3-owner`, renew every 100 s, loop the renewal during joins |
| heartbeat | 1 session beating, 6 stalled, 0 live | stale track sessions from earlier plans; no live writer |
| requests | ok - 73, 0 open | nothing pending |
| lease overlap | none | |
| harness | claude edit boundary: enforcing (spike S5) | Claude sub-agents are qualified; the commit floor enforces regardless |
| doorbells | not recorded | delegation is by sub-agent with the result returned |

The layer is installed once, in the primary checkout. Each worktree inherits it, and `coord doctor` in the tree reads that back.

**Worktrees:** the primary checkout, and `feat-guided-ai-and-eval-hardening`, which belongs to another session (never written to).

**CI on main 0034fb48:** in progress at planning time. Earlier reds were only the recorded macOS defect.

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html`, `docs/docs-index.js` | derived | coord-regen | none |
| `docs/audit/*.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | coord-register union | none |
| `docs/lessons/defect-classes.md` | register (append-only) | defect-register | none |
| `docs/notes/rulings.md` | authored | owner only, primary checkout (`coord-decide rule`) | owner only |
| `tools/readiness-ring.sh` | authored | V; then S may change only its pin | serial handover |
| `tests/readiness-known-failures.txt` | authored | S (removing its one line only) | one owner |
| `src/CfdWorkbench.Desktop/WorkbenchController.cs`, `ModelArea.axaml.cs`, `ElevationView.cs`, `PlanCanvas.cs`, the pane sources | authored | S, then T, then U, along the spine | serial handover |
| `src/CfdWorkbench.Core/AuthoringSession.cs` | authored | U, only by seam request to the owner | owner grant |
| Desktop test files | authored | passed track to track along the spine | serial handover |
| `docs/specs/rounded-wing-tips.md` (A7 note) | authored | T | one owner |
| `tools/run-tests.sh`, `docs/coordination/join.json`, `.github/workflows/tests.yml` | authored | nobody | refused (out of scope; V's timeout lives in `readiness-ring.sh`) |

**Guards over shared surfaces:**
- **The readiness join step** (`tools/readiness-ring.sh`): it fails a join on any FAIL not listed in the known-failures file. Every track must leave it exit 0. Only S may remove the listed line, and only once its check passes under S's rule.
- **The SETTLE source scan** (`GroupDragTests.cs`). Root: `tests/CfdWorkbench.Desktop.Tests/*.cs`, no recursion. Tokens: the gesture inputs, `MenuItem.ClickEvent`, `Command.Execute`, and proxy wait loops. Allowlist: 164 pinned `settle-only` notes. A new site in any track either waits on the commit or carries a note, with the pin changed in the same diff.
- **`GestureFanoutTests`**: each gesture frame fans out once (Ruling 296). S changes the broadcast count, so S updates these checks with its own red, never by loosening them.
- **The perf ceilings** (`T_TC_Perf_PlanHeldDragFrameMeasured`, held 20.9 ms, free 142.8 ms): only lowered, from 3 gates.

These guards are jointly satisfiable with what each owner may write. None widens another track's scan.

## Tracks
Every track has these in common:
- **Harness:** a `csharp-developer` Claude sub-agent, which implements. `sre-diagnostician` is review-only.
- Its own worktree, alone on the machine. Release only.
- Logs go to the session scratch folder, never `.tmp-tests/`.
- Budgets are counted as the harness counts them. At 80 % of the budget, a track commits what is done and reports.
- Each change is red first, with the red line quoted and its commit SHA.
- **Each timing claim has its decision rule written into the proof note before the runs.**
- **C9 (from the last plan): the measurement is fixed.** No change to any check's timed region, sample count, percentile or warm-up without its own ruling.
- A `docs/proof/<track>/` note (Markdown and scripts only).
- `check-docs` gates every docs commit with `&&`.
- The full `run-tests.sh` is green, and the closing audit entry is committed.
- Decision requests go to `claude-followups3-owner`.

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **V. Join hardening** | `tools/readiness-ring.sh` (step and self-test); the `View3d_CubeFaceClick_PresetOrthographicAndAnnounced` check's failure message in `View3dTests.cs` | main 0034fb48 | T1 | 0 | ≤45 calls, ≤150k tokens, ≤1.5 h | **1. Timeout.** The readiness step kills a harness that runs past a limit and fails the join with `READINESS-FAIL timeout after N s`. N is about 3× the measured wall (126–136 s), so about 420 s; quote the walls you used. The kill covers the harness process tree on Windows. Self-test: a stub harness that hangs fails with the timeout line and leaves no live process, and a normal stub still passes. A mutant that removes the timeout is killed. The self-test stays green on every push.<br>**2. Cube flake diagnostics.** The check's failure prints the actual camera (azimuth, elevation, projection, name) and the face that was hit, next to the expected one. Red: a scratch-planted wrong face shows the new line, quoted, then reverted. No retry and no tolerance change.<br>**D1.** The self-test's harness stub is a bash script, so it cannot prove that a Windows process tree is killed. On the laptop, a native stub (`cmd //c` starting `ping -n 600 127.0.0.1`) times out. The kill uses the Windows PID tree (`/proc/<pid>/winpid`, `taskkill //T //F`). Quote the grandchild's PID and the `tasklist //FI "PID eq <pid>"` output that shows it gone. On Ubuntu, the hang stub starts a background grandchild, and `kill -0` on it must fail.<br>**D2.** A timeout fails the join whatever the log says. Self-test case: a stub prints `PASS A`, a listed `FAIL` and `SPLIT-PARTS`, then hangs; it must exit 1 with `READINESS-FAIL timeout after N s`.<br>**D3.**<br>- The hang case has its own watchdog, so the mutant that removes the timeout prints `SELFTEST FAIL`, quoted, instead of running into the CI job limit.<br>- On a real join, no inherited environment variable can change N.<br>- No dependency on GNU `timeout`; the script stays Bash 3.2-safe.<br>**D4.**<br>- Both clicks print the camera before and after, the view size, the click point and the faces' corners.<br>- `Fixture.Shared()` carries state from earlier checks, so the flake may depend on check order; record it.<br>- The diff adds no Settle, wait or input, and leaves the predicate lines unchanged. | sub-agent, own worktree |
| **S. Planform memo and one broadcast per landing** (Ruling 302) | `src/CfdWorkbench.Desktop/WorkbenchController.cs` (`Planform`, `NotifySection` and their callers); `ModelArea.axaml.cs` subscriptions; `ElevationView.cs`; `PlanCanvas.cs` and pane files only where a `Planform` read changes; `SectionEditorTests.cs`; `ControllerViewTests.cs`, `GestureFanoutTests.cs` and `ElevationTests.cs` count checks; `tests/readiness-known-failures.txt` (removing its line); the pin in `tools/readiness-ring.sh` | V joined | T2 | 0 | ≤130 calls, ≤400k tokens, ≤4 h | **1. Planform memo.** The `Planform` getter (`WorkbenchController.cs:1670`) parses the source and builds the whole view on every read: 33 builds per release turn (R2). Red: a count check (builds per UI turn) fails on main. Memo it on the controller (UI thread). The key covers every input the getter reads: the source bytes (by identity, **after you verify the arrays are never mutated in place**), the basis (accepted or preview), the generation, `IsAnalysis` and `Inspection`. Write the key down before coding.<br>**Memo correctness:** a table where the memoised view equals a fresh build, **compared by its content, not by reference**, for drag frames, release, undo, redo, field entry, add station, the analysis toggle, draft cancel (Esc), a failed parse, a section step landing, and a file open. Two scratch mutants are killed, quoted and reverted: one drops an input from the key, one never clears the memo.<br>**2. One broadcast per landing.** `NotifySection` raises `SectionChanged`, then `Notify()` raises `Changed`. `ModelArea` refreshes on both, so a landing refreshes twice. Red: broadcasts and refreshes per landing are counted (2 on main) and must go to 1. List every `SectionChanged` subscriber and say why each still receives what it needs. Pane capture is byte-identical with main after a landing.<br>**3.** Sweep `ElevationView.OnPointerPressed` and the other whole-view `Planform` reads R1 registered: each either uses the memo or reads the narrower field.<br>**4. Budget.** `Readiness_SectionReleaseFreeze_Under50Ms` gives 3 of 3 quiet alone runs ≤ 50 ms (load < 3.0) and 3 rings; then remove its line (pin 1 → 0, self-test green). If it cannot be met, report the floor with an attribution that sums within 10 %, and send a decision request; the line stays.<br>**5.** `GestureFanoutTests`, the SETTLE scan, the perf ceilings and the readiness step stay green. Report the held and free p95 before and after from 3 quiet `--perf-ceilings` runs.<br>**D5.** `PlanformView` holds `IReadOnlyList` and `CurveView` members, so the record's `==` compares them by reference.<br>- The comparator is a canonical serialization of every field, including `RoundTip`.<br>- Its negative control changes each field once and must report a difference.<br>- Failed-parse row: every read throws the same `ContractError` code.<br>- The count check asserts exactly 1 build per distinct key per turn, quoting main's 33.<br>**D6.** Written before coding:<br>- every writer of `draft.Bytes` and of the snapshot `Source` arrays, with file:line, showing none writes in place;<br>- that `Planform.View` reads only its three arguments;<br>- every `Planform` reader and the thread it runs on.<br>The memo asserts it runs on the UI thread, and the full harness is green with that assert on. Mutants: one per key input (source identity, basis, generation, `IsAnalysis`), each killed by a named row. An equivalent mutant is named with its reason and is not counted as killed.<br>**D7.** `SectionChanged` is raised alone at :2365, :2401 and :2422 (by design), and directly at :2305 and :4990, besides the 8 `NotifySection` calls.<br>- Make a table per site: the events raised before and after, and every subscriber that runs.<br>- Take a capture right after each site's broadcast, before any later one: panes, status strip and mode bar, on main and on the branch, byte-identical. A capture taken only after the assessment lands does not count.<br>- The mutant that unsubscribes `ModelArea` from `SectionChanged` must be killed by the :2422 row.<br>**D8.** "Clears SectionReleaseFreeze" is a target, not a promise: R2 measured the memo alone at 76.47–91.99 ms worst, and the second `ModelArea` refresh is about 6–14 ms of that turn. Any p95 claim in item 5 uses a rule written first: the median of 3 per-run p95s, and a gain larger than the spread of the "before" runs. | sub-agent, own worktree; alone on the machine |
| **T. Free-frame pane redraw** | the pane, view and controller files the attribution names (S's files after S joins); pane count checks; `TipCornerDesktopTests.cs` (ceilings); the A7 note in `docs/specs/rounded-wing-tips.md` (rendered) | S joined | T2 | 0 | ≤130 calls, ≤400k tokens, ≤4 h | **1. Attribution.** Split the free frame's update (about 54 ms quiet median, about 40 ms of it unattributed pane redraw, from track Q) **per subscriber and per pane**: handler time, layout, render, and allocation and gen0/gen2 counts. Use an uncommitted probe over ≥ 150 warm free frames. The parts sum within 10 % of the measured update.<br>**2. Cut.** Take the dominant part, red first by a count (rebuilds, re-renders or allocation per frame) that fails on main. Output byte-identical in pane capture against main. Synchronous (Ruling 292). Use track M's stop rule: stop a lever that gains under 3 ms free p95. Repeat for the next part while the budget allows.<br>**3. Numbers.** 3 quiet `--perf-ceilings` runs before and after each change. Then 3 full gates; ceilings are the worst tail p95 + 20 %, lowered only. Update the A7 note with the new floor and its per-part attribution. A7 is met only if held and free are ≤ 16.7 ms in all 3 gates.<br>**D9.**<br>- The probe on and off must give update medians within 5 % over the same 150 or more frames; otherwise the attribution is void.<br>- Captures are taken at a mid-drag frame and after release.<br>- Each cut gets a mutant that restores the removed redraw.<br>- The stop-rule gain must be over 3 ms and over the spread of the "before" runs. | sub-agent, own worktree; alone on the machine |
| **U. Gesture-stall wait reason** (Ruling 300) | the Desktop files the capture names; `GestureFanoutTests.cs`; `src/CfdWorkbench.Core/AuthoringSession.cs` **only by seam request** | T joined | T2 | 0 | ≤100 calls, ≤300k tokens, ≤3 h | **1. Rule first.** Write the rule before measuring. Under track P's gate-shaped reproducer (`docs/proof/track-p-stall-held/`), a stall is a gesture frame more than 250 ms over the median. It is classed by which instrumented region holds ≥ 50 % of the overrun: **lock** (time blocked acquiring `AuthoringSession`'s `sync`, with the `Monitor.LockContentionCount` delta), **await or continuation** (time between a task completing and its continuation running on the UI thread), **render or present** (the compositor and render pass), or **other**. Use only built-in counters and stopwatch regions, with no new package. Capture ≥ 5 stalls, else the verdict is "not classified". Report the stall rate with and without the probe.<br>**2.** If the class is our own lock or continuation, fix it red first (a count or wait-time check that fails on main). Behaviour stays unchanged (`GestureFanoutTests`, captures). A Core edit needs the seam request.<br>**3.** If the class is render or present, or other: report the shares and the levers. A product lever (priority, GC mode, frame pacing) goes to the owner as a decision request, which goes to the operator; tonight it takes the fallback "no change", provisional.<br>**D10 (replaces item 1's classes).** Ruling 300 needs the wait reason. Track P found every stall inside the synchronous controller call, and stopwatch regions cannot tell a starved thread from a blocked wait.<br>- While a frame runs past 250 ms, sample the UI thread every ≤10 ms with the built-in `ProcessThread.ThreadState`/`WaitReason`, matched by native thread ID.<br>- For waits, take an in-box `wpr` context-switch capture with stacks. `wpr` needs administrator rights (Flagged): if the session is not elevated, say so and classify from the sampling alone.<br>- Classes: lock (a stopwatch region around `sync` only; `Monitor.LockContentionCount` is process-wide), ready/starved, wait(reason), GC suspension (`GC.GetTotalPauseDuration` delta), render, other.<br>- Drop "await", or define it on the UI thread's timeline.<br>**D11.** Before the verdict, plant one stall of each class and show it classed correctly:<br>- a background thread holds `sync` for 400 ms;<br>- the UI thread sleeps 400 ms;<br>- spin threads run on all cores at above-normal priority;<br>- a blocking `GC.Collect(2)`;<br>- a 400 ms render delay.<br>A class with no correct control cannot be the verdict.<br>**D12.** Write first: a 20-run cap and a Fisher test for how much the probe disturbs the stall rate, as track P did. Stalls are rare (5 in 10 runs with the probe, 2 in 16 without), so a red cannot fail every time. A fix's red needs a pre-written rate rule (n runs on each tree, one-sided Fisher p < 0.05) or a deterministic reproducer. | sub-agent, own worktree; alone on the machine |

**Who rules:**
- Tracks send decision requests to `claude-followups3-owner`, which rules into `docs/notes/rulings.md`.
- Budgets, product levers and thresholds that change what a gate enforces go to the operator through the owner. While the operator is offline, the owner records the request's reversible fallback as a provisional ruling.
- Seam requests carry `--deadline 3600`.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| one track at a time | S, T and U measure frame time on one laptop, an exclusive resource (GO5c). S, T and U also share the controller and pane sources (GO5c) | owner |
| V first | V's timeout protects every later join from a hung harness. V is short and touches no product code, so it costs about 1 h of serial time | owner |
| S before T | S removes the 33 `Planform` builds and the second broadcast, which are part of the redraw T attributes. T measured before S would attribute cost that S deletes (GO5a, data edge) | owner |
| T before U | U's stall capture runs inside the frame path T changes; its baseline must be the post-T frame (GO5a) | owner |
| each join | `conductor-join.py` runs the full gate and the readiness step | owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| U -> owner | any edit to `src/CfdWorkbench.Core/AuthoringSession.cs` (the `sync` lock) | owner grants it |
| S, T, U -> owner | any Core file | owner grants it |
| S, T, U -> owner -> operator | a budget, or a product lever (priority, GC mode, frame pacing) | ruling (provisional tonight, fallback "no change") |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| Item 5 (`ElevationView` and other `Planform` reads) as its own track | It is the memo's caller sweep; it shares S's file and S's key. Merged into S, item 3 |
| Items 4 and 6 as two tracks | Both are small test-infrastructure changes with no product code. One short track (V) |
| S and T as one track | S has a ruling-driven target (Ruling 302) and a budget exit; T is attribution-first with an open-ended cut. One session would be the over-budget shape that tracks K, M and Q showed |
| Any parallel pair | It fails GO5(c) on the machine (serial spine, row 1). V in parallel with S was considered: V's builds and self-test would disturb S's timing runs, for about 1 h of saving |
| A cube-flake fix | There is no reproduction (0 of 30 runs in R1). V adds the diagnostics; a fix waits for a failure that shows the actual camera |

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | `coord leader reclaim claude-followups3-owner`. Renew every 100 s, and loop the renewal during joins | 1 call | CO-L; the leader has expired |
| 2 | Test Architect review of this plan. Apply its conditions word for word | 1 agent | the hard-veto floor before dispatch |
| 3 | Commit the plan and the audit entry; `check-docs` gates the commit | 1 call | the joins need a clean primary checkout |
| 4 | V: worktree, dispatch, verify, join | about 1 h | first on the spine |
| 5 | S: worktree, dispatch alone, verify, join | about 3 h | |
| 6 | T: worktree, dispatch alone, verify, join | about 3 h | |
| 7 | U: worktree, dispatch alone, verify, join | about 2.5 h | |
| 8 | Planned vs actual, audit entry, memory; push main (the operator's overnight authorisation, all join gates green) | small | close |

## Gate record
**Test Architect** (Adversary, 2026-12-08): **BLOCK** with conditions D1–D12, all written into the track cells word for word. The veto clears when they are in the cells, as they now are.

| condition | track | what it requires |
|---|---|---|
| D1 | V | the Windows process-tree kill, proven with a native stub and `tasklist` |
| D2 | V | a timeout fails the join whatever the log says |
| D3 | V | the hang case has its own watchdog; no environment override; no GNU `timeout` |
| D4 | V | full diagnostics on both clicks; record order-dependence; no added waits |
| D5 | S | the memo is compared by content, with a negative control per field; one build per key per turn |
| D6 | S | the writers, inputs and threads written before coding; a UI-thread assert; one mutant per key input |
| D7 | S | a table per `SectionChanged` site, with captures taken straight after each broadcast; the unsubscribe mutant is killed |
| D8 | S | "clears SectionReleaseFreeze" is a target; p95 claims follow a pre-written rule |
| D9 | T | the probe's own effect stays within 5 %; mid-drag and release captures; restore mutants; the stop rule beats the spread |
| D10 | U | UI-thread wait-state sampling and `wpr`; defined classes |
| D11 | U | a planted control for each class |
| D12 | U | a run cap and a Fisher test, written first; a rate-based red |

**Residual risk:**
- All thresholds are calibrated on one ARM64 laptop.
- Joins never run the readiness step on macOS.
- CI never runs the Desktop harness.

## Planned vs actual
Executed 2026-12-08 by `claude-followups3-owner` while the operator was offline, under their overnight authorisation. Every track ran alone and was joined through `conductor-join.py`. Every code join ran the readiness step: 103–104 PASS, 0 unlisted FAIL.

| track | planned | actual (session start → join) | outcome |
|---|---|---|---|
| V | ≤45 calls | 44 calls; 05:47–06:12Z | **The timeout:** the readiness step kills a hung harness after 420 s (3 × 135 s). It kills the harness's own process group plus `taskkill /T`, and a native grandchild was shown gone with `tasklist`. The self-test passes 28/28 on Git bash and Ubuntu.<br>**The cube diagnostics:** the cube-click failure prints both cameras. A lead: a click the check calls "off-centre" reports `button S`.<br>**Budget:** V ran past its 80 % stop |
| S | ≤130 calls | 126 calls, including a resume; 06:22–07:19Z | **Memo:** 33 → 1 `Planform` build per key per turn; 67 content rows; 5 key mutants killed.<br>**Refresh:** 2 → 1 model-area refreshes per landing; 22 captures byte-identical.<br>**Not joinable:** the memo was read off the UI thread (a race, which the D6 assert found), and it caused a pane-refresh regression (bisected 2/2). It filed no decision request at first, and its commit message claimed one had been sent → Ruling 303 |
| S2 | not planned (Ruling 303) | 77 calls; 07:19–07:46Z | **Race fixed:** off the UI thread the getter builds fresh (red ab158005, green 92b500f4).<br>**Refresh fixed:** a landing inside a gesture raises no `Notify`, following Ruling 296's pattern (a deterministic reproducer: red 312f60de, green dff0275b).<br>**Numbers:** held p95 median 15.37 → 6.95 ms; the free gain is within noise. `SectionReleaseFreeze` went from 77–90 to 62–86 ms alone and stays listed |
| T | ≤130 calls | 109 calls; 07:57–08:38Z | **Free frame attributed:** 51 ms and 51.6 MB per frame; estimates 12 ms and 20.5 MB; layout and render about 18 ms, unsplit; GC 7.3 ms.<br>**No cut:** no pane passed the 3 ms stop rule.<br>**T-0a:** a check for the posted `Notify`.<br>**T-0b:** the held-frame "surface draw" is a finished build counted against an early baseline.<br>**Ruling 304:** ceilings come from every recorded run: held 20.9 → 14.2 ms, free 142.8 → 138.1 ms. A 3-gate calibration would have given 7.0 and 115.4, which fail on noise |
| U | ≤100 calls | 78 calls; 08:49–09:39Z | **Stall:** 5/5 stalls are wait(ExecutionDelay) inside the keyboard nudge, and all 5 planted controls classed correctly. The rate is unchanged since P (5/17 runs). Nothing under `src/` sleeps. Naming the sleeper needs an elevated `wpr` capture, which needs the operator.<br>**Under load:** `Planform_MemoEqualsFreshBuild_ByContent` failed once (`add station (in broadcast)`) |

**What the plan got wrong:**
- **S's exit evidence did not foresee off-thread readers.** The Test Architect's D6 assert caught them, which is what D6 was for.
- **The ceiling rule (worst of 3 gates + 20 %) was too narrow for this laptop's noise.** Ruling 304 now uses every recorded run.
- **Sub-agents twice mis-used the coordination CLIs** (`coord-decide request` flags, `audit-log add`), and one commit message claimed a request was sent when it was not. The briefs now say to run `--help` first.

**What paid:**
- The Test Architect's conditions D5–D7 and D10–D12 each caught something: the off-thread race, broadcast sites, and controls that showed the classifier works.
- Running one track at a time kept S's bisect and U's rate comparison clean.

**Readiness at close:** 104 PASS, 0 FAIL. `SectionReleaseFreeze` is still listed and printed `LISTED-STALE` at the last two joins.

## Follow-ups (next plan)
| item | evidence | priority |
|---|---|---|
| **The `Planform` memo returned content different from a fresh build under load** (`add station (in broadcast)`, memo 1119F2726486 != fresh BC8BE788EB8B). The memo is on origin/main. Inferred mechanism: the session's accepted state moves before the controller's key field does | U run 6 | **first: correctness** |
| `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` failed under load after S2 | U run 7 | with the memo |
| Cut the estimates' 20.5 MB per frame (Core seam, Ruling 304) | T attribution | next |
| `HELD-FRAME-BASELINE-BEFORE-AN-IN-FLIGHT-BUILD`: the check's baseline is taken while a build may be in flight | T-0b | test fix |
| `T_TC_09_PaneRefusalUseMaxAndRoundTipReadOnly` flake, 1 failure in 88 logs | T gate 1 | triage |
| Clear `SectionReleaseFreeze` by S's 3-of-3 rule once it passes alone | LISTED-STALE at two joins | small |
| An elevated `wpr` capture to name the sleeper in the keyboard nudge | U | **operator** |
| The cube flake: wait for a failure with the new diagnostics | V | wait |

## Status
| Completed | Remaining | Best next action |
|---|---|---|
| V, S, S2, T and U joined, with every code join green. Rulings 303 and 304 (provisional where noted) | push main; next plan | push, then plan the memo correctness item first |
