---
id: plan-test-cost
title: Test time and cost — measured baseline and ranked levers (Ruling 67)
type: doc
status: proposed
owner: "@track-test-cost-study"
tags: [testing, ci, cost, rings, performance, agents]
links:
  - {to: rulings, rel: implements}
  - {to: review-test-ci-waste, rel: relates-to}
review-by: 2026-11-04
summary: Where the fast ring, the readiness ring and agent repair loops spend their time on 2026-10-04 (measured), and the levers that cut it, each with its saving, coverage risk and cost to build, in a recommended order. §8 records the levers shipped on 2026-10-04 (L1-L6 and the safety fixes) with their measured before/after: readiness 348.6 s to 101.6 s, the PASS multiset unchanged.
---

# Test time and cost: measured baseline and ranked levers

**Shipped 2026-10-04 (§8, measured):** readiness **348.6 s → 101.6 s** green on this branch under
load 16–75, with the fast-ring PASS multiset unchanged (1,162 lines, `d7ba74e68a688d06`). L1–L6 and
the safety fixes landed; the optional COST lines did not (§8.4).

**Result first (the study, before the levers).** The fast ring is near its floor. Ordering and two splits can save about 6 s of
its 53 s (Inferred). The money is in the **readiness ring** (310 s) and in **how often agents run
the rings**. Readiness spends **163 s of its 310 s** running two full suites a second and a third
time in Debug, which nothing else needs. Agents ran readiness 95 times and the fast ring about 359
times in the recorded Claude transcripts. A single Core check runs in 0.6 s and a single Desktop
check in 2.3 s; the full ring takes 53 s. Recommended order: the inner-loop rule (no code), then
remove the Debug re-runs (−81 s and −33 to −76 s per readiness run), then partition and overlap
what is left. Readiness should fall from 310 s to about 125 s serial (Inferred). No check moves
ring and no check is removed.

Two operational defects surfaced while measuring (Verified). They are reliability risks, not time
savings. **The gate scratch directories are never deleted: about 224 GB on this machine.**
**The fast ring has no timeout**, so a hung window check hangs a join forever. See §5.

Machine: macOS, 16 logical CPUs, .NET 10.0.203, worktree `design/test-cost-study` at `b504d85`.
The machine was **not quiet**: load average was 6.6–15 from other agents' worktrees. Every number
says which run it came from. Proposals only (Ruling 67); this track changed no product code and no
test.

## 1. Measured baseline

### 1.1 Fast ring (`tools/run-tests.sh`, every join)

| Run (2026-10-04) | Load avg | Build | Core 1/2 | Core 2/2 | Desktop | Cli | Wall | Exit |
|---|---|---|---|---|---|---|---|---|
| ring 1 | 6.6 → 11.3 | 4 s | 27 s | 34 s | **49 s** | 2 s | **53 s** | 0 |
| ring 2 | 15.2 | 1 s | 48 s | 54 s | **62 s** | 2 s | **63 s** | **3 (TEST-BUDGET)** |

- Both runs printed the same 1,135 `PASS` lines (sorted multiset sha256 prefix `33e5dc16c79f9f38`).
  Ring 2 was red **only on load**. The budget verdict depends on how many other agents are running
  (finding F-3).
- The join's other fast steps cost little: `check-docs.py` 4 s, the fast verify gates 2 s
  (10 gates, each ≤ 0.4 s). **The ring is about 88% of a join.**
- A warm incremental build costs 0–2 s: no-op 1 s, no-op `--no-restore` 0 s, a touched Core file
  1 s, a touched Desktop file 2 s, a touched Desktop test file 1 s. **Build is not a lever in the
  fast ring.**

### 1.2 Desktop harness, the fast ring's critical path

Run alone with a line timestamper (`docs/proof/test-cost/stamp.py`) on the Release build: 45.3 s.

- **Serial in-process prefix: 2.7 s** (self-launch, Example, NATIVE-STARTUP, 42 THEME-RESOURCE
  lines, shadow mutation, SectionCanvas). It is 6% of the harness. It is not a lever.
- **14 child modes on 8 slots** (`ProcessorCount / 2`). The child times summed to 256.7 s (solo
  run) and 271.7 s (ring 1).
- **Schedule replay** (`docs/proof/test-cost/slot-sim.py`): replaying Spawn's start-in-list-order
  rule with the measured child times predicts a 42.7 s makespan. Adding the 2.7 s prefix gives
  45.4 s; the measured harness took 45.3 s. **The model matches to 0.1 s**, so its what-ifs below
  are trustworthy as models (still labelled Inferred).
- Slot utilisation as listed: **75–76%**. The pole is `--properties-cells` (21.8 s, unsplit). It
  is listed *after* the shorter `--views` parts, so it starts at 21–22 s and finishes last.
- The lower bound at 8 slots is max(longest child, sum ÷ 8) = **32.1 s** (solo) or 34.0 s (ring 1).
  Below that you need fewer CPU-seconds, not better scheduling.

Per-check cost, from running two suites alone with the timestamper. Absolute values are inflated
by load (they ran beside a full Core run); the ranking holds.

| Suite | Checks | Shape |
|---|---|---|
| `--status-strip` | 21 | **2 checks hold 38%**: `SectionCommands_EveryRow_RunsOrNamesReason` 8.1 s, `StatusStrip_CrossingCleared_Copy124RenderedOnce` 5.9 s; then 5 checks at 2.4–3.1 s |
| `--properties-view` | 67 | Flat: 58 checks at 0.1–1 s (the per-window cost); 4 typed-section-point checks at 2.0–3.0 s |

### 1.3 Core harness

- Run alone: **586 checks in 45.9 s, one process, one core.** 493 checks take < 0.1 s each
  (8.5 s in total). **10 checks hold 50% of the time.** The largest are
  `Placement_DisplayWithinCertifiedEnclosure_Fixtures` 7.1 s and
  `ProfileEvaluator_BoundToCertificate_Within1e9Chord` 3.9 s.
- One check alone, with `CFD_TEST_ONLY`, finishes in **0.6 s** from launch.
- Part balance model (`docs/proof/test-cost/part-balance.py`): with 2 interleaved parts,
  19.7 / 26.5 s. That matches the 27 / 34 s ring ratio. **With 3 interleaved parts: 16.6 / 14.8 /
  15.1 s.** A cost-weighted split gains only 1 s over that, so the existing `--part` rule is
  enough.

### 1.4 Readiness ring (`tools/run-readiness.py`, before every main move)

From the green receipt for `872bf75` (the parent of this branch). Older receipts give the same
shape, with `run-verify-gates` at 203–261 s.

| Step | Seconds | Inside it (from the gates' own receipts, last 3 runs each) |
|---|---|---|
| `run-verify-gates.py` (all gates, **serial**) | **261.2** | `verify-application-core` 145–147 · `verify-application-adapters` 110–115 · 10 others ≈ 2 |
| `recount-architecture-spike.py` | 7.9 | |
| `recount-application-contracts.py` | 4.4 | |
| Core `--readiness` (`dotnet run`) | 24.4 | |
| Desktop `--readiness` (`dotnet run`) | 12.1 | |
| **Total** | **310.0** | |

**`verify-application-core` (146 s)**, from `receipts/process-*.json`, 3 runs:

| Step | Seconds |
|---|---|
| hermetic `dotnet build` (Debug, build servers off) | 12.5–12.8 |
| **full Core suite, Debug, umask 0022** | **81.9–82.1** |
| store subset at umask 0000 and 0077 | 0.6 + 0.7 |
| `dotnet publish` Core.Tests (Release) | 4.2–4.3 |
| **full Core suite, published Release, umask 0022** | **44.6–45.0** |
| store subset at 0000 / 0077 (published); owner-stripping; missing / unloadable helper | 0.6 + 0.7 + 0.2 + 0.2 + 0.2 |

**The umask re-runs are already cheap: 2.6 s in total.** The cost is the two **unpartitioned full
suites** (127 s, 87% of the gate).

**`verify-application-adapters` (110–115 s)**, derived from the step start stamps in
`receipts/verification.json` (the receipt records no durations; finding F-5):

| Step | Seconds |
|---|---|
| xaml-token-lint | 0.2 |
| hermetic `dotnet build` (Debug) | 11.6–14.6 |
| Cli tests | 1.2–1.4 |
| **full Desktop suite, Debug** | **80.0–81.9** |
| native startup smoke | 1.5–1.7 |
| 4 self-contained publishes (osx-arm64 and win-x64 × Desktop and Cli) + 2 packages | 15.9–16.0 |

The adapters gate reads only two kinds of line from that 81 s Desktop run. `THEME-RESOURCE` comes
from the 2.7 s in-process prefix. `THEME-ROW` comes from `--shell-window`
(`contrast_checks` and `applied_theme_checks` in `tools/verify-application-adapters.py`; the
`THEME-ROW` emitter is in `ShellWindowTests.cs`). The other 12 modes re-run what the fast ring ran
in Release.

### 1.5 Duplicate work before a main move (Verified from source and receipts)

| Suite | Fast ring (join) | Readiness | Times run per main move |
|---|---|---|---|
| Core, full | Release, 2 parts | Debug full (82 s) + published Release full (45 s) | **3** |
| Desktop, full | Release, 14 modes | Debug full (81 s) | **2** |
| xaml-token-lint | join `checks` | adapters gate | 2 (0.2 s; not worth a change) |

`grep` finds **0** lines of `Debug.Assert`, `#if DEBUG` or `[Conditional("DEBUG")]` in `src/` or
`tests/`. So the Debug runs exercise no code that the Release runs skip. What they add is the
Debug JIT. Optimisation differences in floating point are the residual risk (Inferred, small;
.NET does not contract to FMA on its own).

### 1.6 Agent cost: how often the rings run

`docs/proof/test-cost/ring-runs.py` counted Bash tool calls in this repo's Claude transcripts,
subagents included:

| Command | Runs | Transcripts | Median per transcript | p90 | Max |
|---|---|---|---|---|---|
| `tools/run-tests.sh` | 359 | 85 | 3 | 8 | 54 |
| `tools/run-readiness.py` (not `--check`) | 95 | 35 | 2 | 4 | 16 |
| narrowed run (`CFD_TEST_ONLY`, one mode, one project) | 348 | 42 | 5 | 17 | 23 |

Caveats. The count is a pattern match, so a `cat tools/run-tests.sh` also counts (an upper
bound). Copilot, Grok and agy sessions are **not recorded** here (a lower bound). Even so, at the
measured costs, readiness (95 × 310 s ≈ **8.2 h**) has cost agents more wall time than the fast
ring (359 × 53 s ≈ 5.3 h). The tokens an agent spends reading ring output are **not recorded**: the
ring prints about 10 lines when green, so they are probably small. The re-runs are the cost.

## 2. Levers

The saving is per run of the ring it affects. **Measured** means the removed step was timed (§1).
**Inferred** means a model on measured inputs (the slot replay, the part model, or overlap
arithmetic). Every lever is proven the same way: the same sorted `PASS` multiset hash before and
after, exit 0, and the wall time on a quiet machine *and* under load (`review-test-ci-waste` §12).

| # | Lever | Ring | Saving | Coverage risk | Cost to build |
|---|---|---|---|---|---|
| **L0** | **Inner-loop rule for agents** (§4): one check via `CFD_TEST_ONLY`, then one mode, then the full ring once at the end of a repair cycle | agent loop | **≈ 50 s per iteration** (53 s → 0.6 s for Core, 2.3 s for Desktop, measured) | None: the join still runs the full ring. Risk: an agent claims green from a subset. The join catches that | Prose in the delegation template, plus an optional `tools/run-check.sh <prefix>` that finds a check's mode (½ day) |
| **L1** | **`verify-application-core`: drop the Debug full run.** Keep the non-published store subset at 0022, 0000 and 0077 (3 × 0.6 s), and keep the published Release full run | readiness | **−80 s** (Measured: the 82 s step, minus 0.6 s for the added 0022 subset) | The full Core suite stops running under the Debug JIT anywhere. 0 Debug-conditional lines (Verified). The non-published shape still runs in full every join (Release) | Small: about 3 lines in `store_masks`. Test Architect sign-off on the Debug-JIT residual |
| **L2** | **`verify-application-adapters`: run only the theme emitters**, the in-process prefix and `--shell-window`, not all 14 modes. Better: a `--theme-rows` mode that prints the `THEME-ROW` table without the rest of the shell-window checks | readiness | **−33 s** (prefix + both shell-window parts in Debug ≈ 48 s, Inferred from the 1.8× Debug factor) **to −76 s** (with `--theme-rows`, Inferred ≈ 5 s) | The 12 other modes stop running in Debug; they still run in Release every join. Same Debug-JIT residual as L1 | Small for the first form (argv in the gate). Medium for `--theme-rows`: a test-side mode that must emit the same rows (proven by diffing them) |
| **L3** | **Partition the published full Core run** in `verify-application-core` into 3 concurrent `--part=k/3` processes, with the same PARTITION completeness check `run-tests.sh` uses | readiness | **−28 s** (Inferred: 45 s → max part 16.6 s, from the part model) | None, if the PARTITION check is carried over. Without it a check can drop out silently, as `review-test-ci-waste` §12 showed | Small–medium: parallel `run()` in the gate, and per-part receipts |
| **L4** | **Overlap the independent readiness steps**: the core gate, the adapters gate, Core `--readiness`, Desktop `--readiness` and the recounts share no scratch | readiness | **−110 s today** (Inferred: the 113 s adapters chain hides under the 146 s core chain). **About −40 to −60 s after L1–L3** (Inferred) | None in checks. **Load risk**: oversubscribed CPU once turned 7 Core checks red (`GEOMETRY-BUDGET`, `review-test-ci-waste` §12). The proof budget now counts bit-work, not wall time (comment in `DesktopChecks.Spawn`), so this is Inferred to be gone. Prove it under load before shipping | Medium: `run-readiness.py` runs one step at a time, and `run-verify-gates.py` is pack-managed. Prefer listing the two heavy gates as separate readiness steps and running independent steps concurrently in `run-readiness.py` |
| **L5** | **Desktop: start longest first, for real**, and split `--properties-cells` into 2 parts | fast ring | **−5.8 s** solo (42.7 → 36.9 s makespan), −3.9 s from the reorder alone (Inferred, from the replay calibrated to 0.1 s) | None. The PARTITION check already covers splits | Trivial: reorder one `Spawn` string list; add `--part` to one mode |
| **L6** | **Split `--status-strip` into 3 parts** (after L5) | fast ring | **−1.7 s** more (36.9 → 35.2 s, Inferred, optimistic: its 8.1 s and 5.9 s checks bound any part) | None | Trivial |
| **L7** | **Core into 3 parts** in `run-tests.sh` | fast ring | 0 s today. About −10 s on Core 2/2 (34 → about 21 s in the ring, Inferred). It counts **only after L5/L6** make Desktop ≤ 34 s | None (PARTITION check exists) | Trivial: one job entry. +1 core of load |
| **L8** | **Fast-ring receipt per tree** (HEAD, clean tree, configuration, multiset hash). The join skips the ring when the same tree already passed it in the same track | join | **−53 s per join whose tree already has a green receipt** (Measured ring cost; how often that happens is not recorded) | A lucky green on a flaky check is reused instead of re-rolled. The receipt must bind the tree hash and the inherited selectors (`CFD_TEST_ONLY`, `CFD_TEST_CONFIGURATION`) | Medium: mirror `run-readiness.py --check` |
| **L9** | **Machine-wide ring lock** (one fast ring per machine at a time; others queue and print the wait) | fast ring | Wall **53 → 63 s** and a red TEST-BUDGET under load 15 (Measured). The lock trades contention for queueing. Net saving not recorded | None | Small (`flock` on a file under the git common dir). Or record load and CPU-seconds instead (F-3) |

**Considered and not recommended** (each with its measurement):

| Lever | Why not |
|---|---|
| Cut the serial prefix | It is 2.7 s (6%) of Desktop. Overlapping it with the children saves ≤ 2.7 s, for a change to start-up order |
| More Desktop slots | 8 slots × about 1.4 cores + 2 Core parts ≈ 13 of 16 cores already. Under the measured fleet load (avg 15) more slots add contention, not speed. The 8-slot floor is 32 s; see L5/L6 for the reachable part |
| Headless window reuse | The suites deliberately use `UsePlatformDetect()`, which means native AppKit. A headless backend changes what is proven (native layout, input, theme loading). The per-window cost is 0.1–1 s a check. Not measurable without a code change: Inferred saving, high coverage risk. **Do not do this without a spike that shows the same failures are still caught** |
| Move the slow `--status-strip` checks to readiness | They are functional checks with no named reason to wait for readiness. L6 removes their wall cost without moving them |
| Suite-level test-impact selection at the join | Desktop and Cli depend on Core, so only docs- or tools-only diffs could skip anything. Mode-level selection inside Desktop needs a coverage map that does not exist. Use selection in the inner loop (L0) only; the join keeps the full ring |
| Build once and reuse it between the ring and readiness | Warm ring builds take 0–4 s. The gates' 12–15 s hermetic builds from an empty NuGet and artifacts root **are** the coverage (they prove a clean build). Saving ≤ 25 s, at the cost of that proof |

## 3. Recommended order

1. **L0 now.** No code. It has the largest per-iteration saving and needs no Test Architect ruling.
2. **L1, then L2.** −113 to −156 s of the 310 s readiness ring. Both need one Test Architect ruling
   on the same residual: the Debug JIT. Ask it once, for both.
3. **F-1 and F-2 (§5) with them.** The scratch leak grows by about 3.8 GB per readiness run (1.5 GB
   from the core gate, 2.3 GB from adapters). That is about 360 GB at the recorded 95 runs. Fix the
   hang before any change that makes runs cheaper and therefore more frequent.
4. **L3.**
5. **L4 last** among the readiness levers. Its saving shrinks after L1–L3, so re-measure first.
   Prove it at 0 and at 10 background busy loops with the same multiset.
6. **L5 + L6, then L7.** About −8 s on the fast ring's 53 s. The ring then sits about 6 s above its
   8-slot floor.
7. **L8 and L9** only after measuring how often a join re-runs a tree that already passed, and how
   often two rings overlap. Today neither number is recorded.

Expected result, all Inferred until each lever's proof run: readiness **310 → about 125 s
serial**, and about 60–70 s with L4. Fast ring **53 → about 45 s** quiet. A typical repair
iteration: **53 s → 1–3 s**.

## 4. What agents should run in their inner loop

Run the **smallest test set that can fail for your change**. First, the one check you are writing
or fixing:
`CFD_TEST_ONLY=<CheckNamePrefix> dotnet tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.dll`
(0.6 s). For Desktop, the same with
`CfdWorkbench.Desktop.Tests.dll --<mode>` (about 2 s; the mode is the `--…` switch in
`WorkbenchTests.cs` whose suite holds the check). Then the whole mode or Core part it lives in
(15–30 s). Build first with `dotnet build CFDWorkbench.slnx -c Release -v q` (0–2 s warm). A prefix
that matches nothing fails loudly, so a typo cannot pass. Run **`tools/run-tests.sh` once**, at
the end of the repair cycle, before you report. Do not run it after every edit. Run
`tools/run-readiness.py` **only for a main move**, never inside a repair loop. A subset green is
evidence about that subset only: never report it as the ring. A whole mode or Core part is a heavy job: run it as
`tools/run-suite.sh dotnet <dll> --<mode>` (section 9.5), which takes a ring slot; a `CFD_TEST_ONLY` run needs no slot.

## 5. Operational findings (SRE, Adversary Mode)

| ID | Severity · confidence | Finding | Evidence | Smallest fix |
|---|---|---|---|---|
| F-1 | **Major** · Verified | The gate scratch directories are never deleted. That includes a private NuGet cache per run | `/tmp/cfd-application-core-*`: 62 dirs, 86 GB (1.6 GB each). `$TMPDIR/cfd-adapters-verify-*`: 59 dirs, 138 GB. The disk is 32% used now; when it fills, every build on the machine fails | Delete the scratch on green and keep it on red (the receipts are the debug story). Or keep the last N |
| F-2 | **Major** · Verified | The fast ring has **no timeout**. `run-tests.sh` `wait`s on each suite, and `DesktopChecks.Spawn` calls `WaitForExit()` with no limit. A hung native-window check hangs the join until the agent's own tool timeout, with no line that names the mode | Source of `run-tests.sh` and `WorkbenchTests.cs` `RunBuffered`. The gates have limits (core 180 s, adapters 600 s); the ring has none | A per-child limit (for example 120 s, about 4× the slowest measured child) that kills the child's process tree and prints `FAIL TIMEOUT <mode> after N s` |
| F-3 | **Major** · Verified | The TEST-BUDGET verdict measures fleet load, not regression. The same tree and multiset gave 53 s (exit 0) and 63 s (exit 3) | Ring 1 vs ring 2, load average 6.6–11 vs 15 | Print the load average and the child CPU-seconds on the `wall` line, so a budget red can be told from contention. Then decide on L9 |
| F-4 | Minor · Verified | There is no per-check cost on the normal path. This study needed an external timestamper | `check-cost.py` exists only because no `COST` line is emitted | The `Check` helpers print `COST <name> <ms>` on a separate line. A separate line keeps the `PASS` multiset unchanged |
| F-5 | Minor · Verified | The adapters receipt records each step's `startUtc` but no duration | `adapter-receipts.py` has to derive durations from gaps | Add `durationSeconds` to each step |
| F-6 | Minor · Verified | The readiness ring has no stated budget, so its growth from 203 s to 261 s in the gates went unflagged | Receipts across worktrees | State one after L1–L3 (for example 150 s serial) and fail like TEST-BUDGET |
| F-7 | Nit · Verified | `.tmp-tests/` collects thousands of temp dirs and `clr-debug-pipe` FIFOs per worktree | 8,312 dirs, 36 MB in one worktree | `run-tests.sh` clears directories older than the run |

## 6. How to reproduce

The scripts are in `docs/proof/test-cost/` (stdlib only):

- `stamp.py <cmd…>`: run a harness and prefix each line with seconds since launch.
- `check-cost.py <stamped>`: per-check cost, top-N and a histogram.
- `slot-sim.py <Desktop.log|stamped> [slots] [--mode=n …]`: replay Spawn's schedule as listed and
  longest-first, with optional what-if splits.
- `part-balance.py <stamped full Core run> [n…]`: the interleaved `--part` rule against a balanced split.
- `gate-receipts.py <core scratch…>`: `verify-application-core` step times.
- `adapter-receipts.py <adapters scratch…>`: `verify-application-adapters` step times.
- `ring-runs.py <claude projects dir>`: ring and readiness runs per transcript.

## 7. Residual risk

- **One load level per sample.** The machine was shared, with load average 6.6–15. The quiet-machine
  numbers in the brief (49–52 s) were not reproduced here. All savings are relative, from the same
  runs. Re-measure each lever before and after it ships.
- **The Debug-JIT residual** of L1 and L2 is Inferred small. It is not measured. The Test Architect
  rules on it.
- **L4's load risk** is Inferred to be gone (the bit-work proof budget). It is not measured. Prove it
  under load.
- **The agent-run counts** cover Claude transcripts only, and come from a pattern match, so they
  are approximate.

## 8. Shipped levers: measured results (2026-10-04, branch `perf/test-tooling`)

Operator approval 2026-10-04; Test Architect APPROVED-WITH-CONDITIONS on L1/L2 (C1, C2). Every number
below is from a run on this machine, with the load average (`uptime`) at start and end. The machine was
shared with three other tracks, so the load ran from 6 to 79 on 16 CPUs. **No check was deleted,
skipped or moved**: the fast-ring PASS multiset is the same before and after every change (1,162 lines,
1,161 distinct, sha256 prefix `d7ba74e68a688d06`; recomputed on base `5b49683`, since EDT added checks
after the study's 1,135).

### 8.1 Readiness ring

| Step | Before (base `5b49683`, load 19 → 6) | After (`a6dafd8`, load 74 → 24) |
|---|---|---|
| `verify-application-core` | 148.7 s, serial | 41.9 s, concurrent |
| `verify-application-adapters` | 152.6 s, serial | 62.1 s, concurrent |
| other verify gates + 2 recounts | 1.2 + 5.9 + 4.3 s, serial | 1.3 / 8.1 / 5.9 s, concurrent |
| Core `--readiness` | 24.5 s | 25.4 s (serial, alone) |
| Desktop `--readiness` | 11.4 s | 13.5 s (serial, alone) |
| **Total** | **348.6 s** | **101.6 s** (budget 240 s) |

Two earlier runs of the same ring after L4: 124.2 s (load 16 → 23) and 115.2 s (load 25 → 75). All three
were green, including every Core proof-budget and Desktop frame-budget check.

| Lever | Before | After | Proof |
|---|---|---|---|
| **L1** core gate: store subset (not the full suite) at 0022/0000/0077 in Debug | 148.6 s (step sum) | 73.8 s | Commit `f010563`. C1 below |
| **L2** adapters gate: `--theme-evidence` (the in-process prefix + `--shell-window` 2 parts) in Debug | 152.3 s; Desktop step 118.6 s | 60.5 s; Desktop step 24.4 s | Commit `cbedde9`. C2 below. Native startup smoke still runs the Debug Desktop executable |
| **L3** published full Core run as 3 concurrent `--part=k/3` | 73.8 s step sum; full step 45.5 s | gate wall 41 s; parts 16.2 / 17.1 / 17.2 s | Commit `19164fe`. The 3 parts pass the same 586 checks as the old full run (hash `4eb85f786d3c99b1`). PARTITION check shown red once with a duplicated part (586 PASS lines, 391 distinct) |
| **L4** gates + recounts in one concurrent group; `--readiness` runs serial and alone | 348.6 s | 101.6–124.2 s | Commits `4d91906`, `25c5666`. Green 3 of 3 runs at load 16–75. TEST-RING accepts a `--skip` only when each skipped gate is its own readiness step; red when the core gate step is dropped |

L4 first kept the `--readiness` steps out of the group: they hold wall-time frame budgets, and `dotnet run` builds
into `src/`/`tests/` `bin`, which the adapters gate proves it did not change. Update 2026-10-07 (track RDH,
`docs/proof/rdh/readiness.md`): one `dotnet build` step, then the three suites as one group with `--no-build`, cut
readiness from 201-203 s to 137-143 s with equal PASS counts and no new advisory miss. The python gates stay in their
own earlier group: merged with the suites (variant B, 79 s) the Desktop `SectionReleaseFreeze` check printed a
READINESS-MISS in 3 of 3 runs.

### 8.2 Fast ring (L5, L6)

| | Desktop | Wall | Load | Slowest child |
|---|---|---|---|---|
| Before (3 runs) | 52 / 59 / 56 s | 53 / 65 / 58 s | 10–25 | status-strip 1/2, 42.4–49.5 s |
| After L5/L6 (2 runs) | 53 / 48 s | 55 / 49 s | 62–79 | properties-view 1/2, 31.5–34.9 s |

Commit `a6dafd8`: longest first by measured SUITE-TIME, `--status-strip` in 3 parts, `--properties-cells`
in 2. **Not a clean A/B** (the load rose 3–6× between the runs): the pole fell by about 15 s and the
Desktop time held or fell under far more load. Child CPU-seconds were flat (549 → 542 / 525 s). The
quiet-machine saving is still Inferred (§2: −5.8 to −7.5 s).

### 8.3 Safety fixes

| Finding | Fix | Evidence |
|---|---|---|
| F-1 scratch never deleted | Both gates delete the build, package cache and publishes on green and keep `receipts/`; a red run keeps everything and prints `SCRATCH kept: <path>` | Green: −1.79 GB (core) and −2.74 GB (adapters) per run, 144–516 KB left. Red (the PARTITION red run): kept |
| F-2 no timeout | `DesktopChecks.RunBuffered` kills a child's process tree after 120 s (`CFD_TEST_CHILD_TIMEOUT_SECONDS`) and prints `FAIL TIMEOUT <mode> after N s`; readiness kills a step's process group after 1,200 s | Red at a 3 s limit: both `--shell-window` parts `exit 124`, no orphaned children. Readiness self-test kills a hung step |
| F-3 budget vs load | The `wall` line prints child CPU-seconds and load at start and end: `wall 58 s (budget 60 s) cpu 549 s load 16.46 -> 25.32` | Every ring above |
| F-5 no step durations | `durationSeconds` on every adapters receipt step | `receipts/verification.json` |
| F-6 no readiness budget | 240 s (about 2× the measured 102–124 s under load). Over it: `READINESS-BUDGET`, exit 3, and `--check` refuses the receipt; `CFD_READINESS_BUDGET_SECONDS` overrides | Self-test: an over-budget green ring exits 3 and fails `--check` |

**Test Architect conditions.**

- **C1.** `tools/check-debug-parity.py`, run by `tools/check-docs.py`, fails on `#if`/`#elif DEBUG`,
  `Debug.Assert`, `[Conditional("DEBUG")]` in `src/`/`tests/` C#, and a per-configuration `Optimize`,
  `CheckForOverflowUnderflow` or `DefineConstants` in any csproj/props/targets under `src/`, `tests/` or the
  root. It carries the stdio guard and an in-process self-test of each pattern. Red once on planted lines
  (`#if DEBUG` in `Identity.cs`, a Release-only `CheckForOverflowUnderflow` in the Core tests csproj, and a
  `Debug.Assert` through `check-docs.py`, exit 1); green on the tree.
- **C2.** The reduced Debug run emits the same 325 `THEME-*` lines as the full run, byte for byte: 42
  `THEME-RESOURCE`, 1 `THEME-SHADOW-MUTATION`, 1 `THEME-RESOURCE-CHECK`, 6 `THEME-FOCUS-RESOURCE`, 274
  `THEME-ROW`, 1 `THEME-SHELL-CHECK`. Run without the serial prefix (`--shell-window` alone), the gate's
  parser is red: `loaded-XAML theme resource evidence missing, duplicated, or stale`. No `--theme-rows`
  mode was added.

### 8.4 Not done, and why

- **Optional COST lines (F-4).** They belong in the `Check` helpers. This track owned only the Spawn list,
  the part plumbing and the per-child timeout in `DesktopChecks`, and not the Core harness. Open as a
  seam request to whichever track owns the harnesses.
- **The Core fast-ring parts have no timeout.** F-2 was fixed for the Desktop children (the native-window
  risk). A hung Core part still waits in `run-tests.sh` until the agent's tool timeout.
- **L0** needed nothing built (already in the briefs). **L7–L9** were not approved for this track.

## 9. Millisecond clocks and the cost checker (2026-10-05, track B1, branch `feature/ring-b1-rng`)

**Shipped.** `tools/run-tests.sh` writes `<name>.ms` per harness and `wall.ms` from one millisecond wall clock (C-1) and
prints them. `tools/check-test-costs.py` enforces C-2…C-6 (design `area3-analysis.md` §13.4) and has a `--self-test`
that plants each failing input of the table. `run-tests.sh` calls it after the wait loop, and `join.json` runs it again
after `run-tests.sh`. Ring: every join. Cost: under 0.1 s. The fast ring's `PASS` set is unchanged (1,442 lines, before
and after; `docs/proof/ring-b1/pass-before.txt`, `pass-after.txt`).

**OD-2 is not met, and the numbers are load-polluted.** Three runs after the change, with other agents' work on this
laptop (1-minute load 16 → 70, 16 logical CPUs). Desktop is the long pole in all three.

| Run | Desktop | wall | Core 1/2 | Analysis | C-3 (≤ 50 s) | C-4 (≤ 43 s) |
|---|---|---|---|---|---|---|
| 1 | 54.5 s | 56.8 s | 44.8 s | 4.9 s | red | red |
| 2 | 52.1 s | 53.5 s | 39.9 s | 4.0 s | red | red |
| 3 | 53.2 s | 54.4 s | 41.5 s | 4.1 s | red | red |

The idle baseline (`docs/proof/ring-oct05/baseline-2026-10-05.csv`) was wall 50–57 s, Desktop 50–51 s. Total CPU per
run is 560–600 s; over 16 cores that is a floor of 35–37 s for the whole ring, and the Desktop children (8 slots, about
1.4 cores each) plus two Core parts already fill the machine. The Desktop child times sum to about 400 s under load.
Reordering the slots cannot cut CPU-seconds, so **`WorkbenchTests.cs` was not touched** and no check moved or loosened.
Meeting OD-2 needs fewer CPU-seconds (Track B2) or the fallback (b) of OD-2 (restate C-3/C-4 as deltas, which needs a
ruling). Until then every `run-tests.sh` exits 1 with C-3 and C-4 named. Analysis at 4.0–4.9 s sits close to its
5 s limit (C-2); the slowest check is `F6_ObservedOrder` at 478 ms (limit 1,500 ms).

### 9.1 Ruling 84: OD-2 settled as deltas, load-gated (2026-10-05)

Ruling 84 (DR-RING-1, the Ruling 67 fallback (b) in Ruling 81's load-gated shape) replaces the §13.4 absolute C-3 and
C-4 limits with limits on the measured quiet base. C-3 measures `wall.ms - build.ms` (net ring time), base 52 s, limit
54,000 ms. C-4 measures `Desktop.ms`, base 51 s (quiet max), limit 53,000 ms. Both fail only when the 1-minute load at
ring end is at or below 24; above 24, or not recorded, the checker prints `COST-MISS <rule> <ms> load <value>` in the
ring log and does not fail. C-2, C-5 and C-6 stay strict, and the 60 s TEST-BUDGET stays the ceiling. `run-tests.sh`
writes `build.ms` and reads the end load before it calls the checker. The bases and threshold are constants in
`tools/check-test-costs.py` and change only from a new recorded 3-run quiet baseline. The standalone join entry has no
end load, so it reports C-3/C-4 as COST-MISS only; the enforcing call is the one inside `run-tests.sh`.

**When Track B2 lands, re-measure quiet. If Desktop <= 43 s and wall <= 50 s, revert to the §13.4 absolute limits and
remove the deltas.**

*Done in section 9.5 (Track B2): the deltas are removed and the section 13.4 limits are back.*

### 9.2 Ruling 87: C-2 and TEST-BUDGET join the load gate; the ring lock (2026-10-05, track B1b)

Ruling 87 (DR-RING-2) gives C-2 (Analysis <= 5,000 ms) and the 60 s TEST-BUDGET the same load gate as C-3/C-4: at an end
load <= 24 they fail as before (C-2 exit 1, TEST-BUDGET exit 3); above 24, or load not recorded, the ring log gets
`COST-MISS C-2 <ms> load <value>` or `TEST-BUDGET-MISS <wall> s load <value>` and the ring exits 0. The limits are
unchanged. Evidence for the change: join-ruling-86 failed at load 107 with Analysis 5,332 ms. A log that carries a MISS
is a loaded run, not a cost proof; the next quiet run is the proof. The gate and the TEST-BUDGET verdict live in
`tools/check-test-costs.py` (`budget_verdict`, `--budget <wall> <budget> <load>`), so the self-test drives them without a
ring (26 cases). The standalone join entry has no end load, so a C-2 overrun there is a MISS only; the enforcing call is
the one inside `run-tests.sh`.

Condition 3, done early in B1b: `tools/run-tests.sh` sources `tools/ring-lock.sh` and takes one of 2 slots
(`~/.cache/cfd-workbench/ring-slots/slot-<k>/pid`, one directory shared by every worktree) before the build. `mkdir` is
the atomic claim; a slot whose PID is dead, or with no pid file after a minute, is reclaimed by an atomic rename. The wait is bounded at 15 min
(`CFD_RING_LOCK_WAIT_SECONDS`), then the ring runs and prints `RING-LOCK-TIMEOUT`; every run prints
`RING-LOCK waited <s> s`. The wait is taken before the wall clock starts. `tools/ring-lock.sh --self-test` (7 cases,
fake `sleep` holders, no ring) proves two live holders block a third and that crashed slots never deadlock. Both lines
stay in the ring log, so the wait and timeout counts are countable. Open for the operator, not changed here: whether a
docs-only join must run the ring at all (Ruling 87 (4)).

### 9.3 Ruling 89: docs-only joins skip the ring (2026-10-05, track B1b)

`docs/coordination/join.json` runs `tools/join-ring.sh` in place of the two entries `tools/run-tests.sh` and
`tools/check-test-costs.py`. It diffs `HEAD^1..HEAD` (HEAD is the merge commit in the checks step). A merge that changes no
path under `src/`, `tests/`, `tools/`, `cases/` and no `*.csproj`, `*.slnx`, `global.json` or `Directory.*.props` prints
`RING-SKIPPED docs-only: <paths>`; anything else, a non-merge HEAD or an unreadable diff runs the ring (fail safe). check-docs,
the other join checks and the verify gates still run, and the readiness ring before main is unchanged. `tools/join-ring.sh
--self-test` plants merges in a scratch repo (11 cases). check-docs TEST-RING now accepts the wrapper and requires it to name
both `tools/run-tests.sh` and `tools/check-test-costs.py`. A `RING-SKIPPED` line in a join log means no cost reading was taken.

### 9.4 Track B2 item 1: Analysis cheaper, A8.4 checks kept in ring 0 (2026-10-05)

C-2 failed at quiet load: Analysis 5,386 ms at end load 13 (join-tip-salvage-s1). The limit is unchanged. The spec (A8.4,
design 13.4) keeps analytic oracles and observed order in ring 0, so nothing of that kind moved. Instead: `F6_ObservedOrder`
builds its honest and mutant trios together (517 to about 240 ms, assertions untouched); `F18`/`F19` are fast at n32 and n64
(447/384 ms to about 40 ms): tip alpha_i finite, within +-10 deg, within 0.1 deg of n32, kappa1 bound, and the horseshoe mutant outside +-10 deg;
their n64-against-n128 originals are the new readiness checks `Readiness_Camber4_N128Convergence` and `Readiness_Washin1_N128Convergence`;
the long jobs of `run-tests.sh` start 2 s after Analysis and Cli, so the 4 s harness is not queued behind the JIT surge. After:
Analysis 4.33 / 4.41 / 4.40 s at end load 12-18 (before: 5.4 s). The fast plus readiness `PASS` union lost no name and gained
the two readiness names (`docs/proof/ring-b2/union-before.txt`, `union-after.txt`). Details: `docs/proof/ring-b2/moves.md`.

### 9.5 Track B2 item 2: the ring beside a concurrent build; C-3 and C-4 back to section 13.4 (2026-10-05)

Profile, levers and runs: `docs/proof/ring-b2/profile.md`. Ring: every join. Cost: none added (the wrapper below is not in the ring).

- **Shipped.** `tools/run-tests.sh` exports `DOTNET_TieredPGO=0` (CPU 553-568 to 476-487 s, paired runs); Core runs as three parts
  (the old part 2 ran 47 s against part 1's 33 s); the Desktop mode list is in true longest-first order (the greedy fill ends at 40.6 s
  against 44.7 s). `tools/check-test-costs.py` follows the three Core part names. No check dropped: the whole-ring `PASS` set is identical
  before and after this change (1,484 names, `docs/proof/ring-b2/ring-pass-before.txt`, `ring-pass-after.txt`).
- **Result.** Beside one concurrent heavy job (a second solution build in another worktree, repeated for the whole ring; load up to 125),
  three runs: wall 57.2 (5 s of it a cold build) / 53.4 / 52.8 s against 63.2 / 60.9 / 63.0 s before; the target was 60 s. Ring alone, end load 12-18:
  wall 44.4-46.2 s, Desktop 40.3-42.4 s.
- **Ruling 84 condition 3 is met: C-3 and C-4 are the section 13.4 limits again** (net wall <= 50,000 ms, Desktop <= 43,000 ms); the deltas, bases and
  baseline path are removed; the load gate stays. The margin on C-4 is 0.6-2.7 s.
- **The ring lock and single-suite runs.** `tools/ring-lock.sh` covered only `run-tests.sh`. Single-suite runs (`dotnet run` of one harness,
  `--views`, a Core part) carry no lock and several agents ran them at once (load 100-200). New `tools/run-suite.sh <command...>` takes a slot from
  the same 2-slot lock with a bounded wait (`CFD_SUITE_LOCK_WAIT_SECONDS`, default 120 s, then it runs and prints `RING-LOCK-TIMEOUT`) and returns the
  command's status; a run with `CFD_TEST_ONLY` set (one check, under 3 s) bypasses it. `tools/run-suite.sh --self-test` has 6 cases. It is advice, not
  enforcement: nothing stops a raw `dotnet run`. Making it binding needs a hook that refuses a bare harness run, which is a decision for the operator.
- **Open.** Ruling 81 (a planted slow 3D frame fails at low load and prints READINESS-MISS at high load) was not part of this dispatch. C-5 (500 ms per
  check) is not load-gated: one run at load 100 failed it on five 500-1,200 ms checks; that is Ruling 84's choice and was not changed.

### 9.6 Track B3: follow-ups to the B2 join (2026-10-05)

- **Stagger accounting (test-architect condition a).** The 2 s stagger in `tools/run-tests.sh` sits before `suite_start`, so `Desktop.ms` and the
  Core part clocks read about 2 s short of the time from ring start. C-4's 43,000 ms is therefore effectively about 45 s from ring start. C-3
  (`wall.ms - build.ms`) still includes the stagger.
- **TieredPGO is result-neutral (condition b).** One Analysis `--readiness` pass with `DOTNET_TieredPGO=1` and one with `0` print identical
  PASS names (10) and identical MEASURE values (11, to the last digit): `docs/proof/ring-b2/pgo-compare.md`.
- **A gated join that reads red at quiet load is a defect class, not a re-base (condition c).** If C-2, C-3 or C-4 fails at an end load <= 24, record
  it in `docs/lessons/defect-classes.md` as a class with its sweep and control; never re-set the limit or a base without a new recorded 3-run quiet
  baseline (Ruling 84 (2)).
- **Ruling 81 shipped.** `Readiness_WindowRenderPlan3d_Under33Ms` and `Readiness_OrbitFrameP95Under33Ms` call `DesktopChecks.RequireFrameBudget`: over 33 ms they
  FAIL when the larger of the 1-minute load before and after the timed frames is <= 24, and otherwise print
  `READINESS-MISS <name> value_ms=.. target_ms=33 load=.. gate=24` with no PASS and no FAIL (an unrecorded load is a MISS). The gate is Ruling 84/87's 24, kept on
  measured data: quiet rings end at load 12-18, loaded runs at 40-125, and the frame readings at load 13-47 were 22 ms (orbit p95) and 22 ms (window median)
  against 33. Red-first, with a planted 40 ms sleep per orbit frame: load 5 gave `FAIL ... 61.68 ms is over 33 ms at load 5.00`; load 60 gave
  `READINESS-MISS ... load=60.00 gate=24` and no PASS; the unplanted frame passed at load 60 and at the real load 47
  (`docs/proof/ring-b2/ruling81-red-first.md`). A new fast check, `ReadinessGate_PlantedSlowFrame_FailsQuietMissesLoaded` (ring: fast `--shell-model`, under 1 ms),
  drives the pure verdict and the MISS-never-PASS boundary on planted values. Consequence: a loaded readiness run prints no PASS line for these two names.
- **C-4 margin.** After TGL joined, three quiet runs (start load 13-20, end 17-20) read Desktop 46.0 / 46.4 / 43.7 s, over 43 s. Desktop child
  times (`SUITE-TIME`) sum to 308 s; plan-canvas 34.5/29.5 s is the longest. Splitting plan-canvas in 3 does not help in the greedy model (42.7 s against 40.9 s).
  Desktop slots 8 to 10 (`Spawn`, one expression) gives Desktop 40.5 / 40.4 / 40.3 s and wall 44-45 s (net 43.1-43.3 s) in three runs at start load 13-23. No check
  dropped or changed; C-4 stays 43,000 ms. Risk: 10 slots in each of two locked rings is 20 child processes; untested above load 40.

### 9.7 Track B4: the Analysis harness runs as two parts (2026-10-06)

C-2 failed strictly at quiet load again: Analysis 5,314 ms at load 14 (join-tip-mesh-coupon-s4-cont). The cause is growth: every A3 track adds checks (about 4.3 s of
check time in one process, plus start-up), so a trim (section 9.4) buys one track. The harness is now partitioned like Core: ANALYSIS-HARNESS-GROWTH in
`docs/lessons/defect-classes.md`.

- **Partition.** `AnalysisChecks` takes `--part=k/n`. A group is one test class (checks in a class share fixtures: F-6's trio feeds F-15 and F-15b), run whole.
  Groups go longest first onto the lighter part by a measured cost hint, the same arithmetic in every part, so each check runs in exactly one part. Each part prints
  `PARTITION k/n of 13 groups` and `GROUP <name> <ms>`; `tools/run-tests.sh` (`check_parts`, now for Core and Analysis) fails if a part is missing or the parts
  disagree. A new test class is one line in the `groups` array. Ring: every join, A8.4 oracles unchanged (F-6, F-15, F-15b, F-2 stay in the fast ring, in the same group).
- **n = 2, from measurement.** One process: check time 4.33 s. Two parts: 2.29 s and 2.27 s of check time; in the ring 2.9-3.0 s and 3.2-3.3 s wall per part
  (three quiet runs, start load 7-21), against the 5 s limit. n = 3 would add a third start-up (about 0.4 s of CPU) for headroom the next two tracks do not need; raise n when a part nears 4 s.
- **C-2 reading.** Design 13.4's "Analysis <= 5 s" is read **per Analysis part**, as C-4/DR-ANA-10 limits Desktop's split job. `tools/check-test-costs.py` applies the
  5,000 ms limit to each `Analysis.part<k>of<n>` clock (an unsplit `Analysis` still works), keeps the Ruling 87 load gate, reads the COST lines of every Analysis log for C-5
  and C-6 (a missing part log is a C-6 failure), and C-3 applies whenever an Analysis job is present. The self-test has 30 cases (was 26): part 2 over 5 s fails alone;
  two parts of 4.9 s are green.
- **Logs.** The harness logs are `.tmp-tests/Analysis.part1of2.log` and `Analysis.part2of2.log`; `Analysis.log` no longer exists in the split ring. A coordinator grep for
  a name uses `.tmp-tests/Analysis.part*.log` (or `*.log`).
- **PASS union identical.** The 156 PASS names of the single-process run equal the 156 of the two parts, no name twice: `docs/proof/ring-b4/analysis-pass-whole.txt`, `analysis-pass-parts.txt`.
- **Open.** The extra process adds a little CPU (ring CPU 516-543 s). In three quiet runs Desktop read 42.5 / 43.5 / 42.8 s, and the 43.5 s run failed C-4 at end load 20.9 (limit
  43,000 ms, Ruling 84 gate <= 24). That is the C-4 margin B3 recorded (2.5 s then), now 0.2-0.5 s; it needs its own decision (Desktop order or slots), not a re-base.

### 9.8 Track B4 follow-up: splitting Desktop into two concurrent jobs does not buy C-4 margin (2026-10-06, negative result, nothing shipped)

C-4 read 42.5 / 43.5 / 42.8 s at quiet load (one red in three, section 9.7). The ANALYSIS-HARNESS-GROWTH control (partition, limit per part) was built for Desktop as
`Desktop 1/2` and `Desktop 2/2` (`--desktop-part=k/n`, whole mode families, longest first onto the lighter part by measured child seconds, 5 process slots each so the total stays 10;
`DESKTOP-PART k/n of N modes` lines checked in `run-tests.sh`; C-4 per part; self-test 33/33; every mode in exactly one part). It was measured, and not kept:

| Variant | Runs | Desktop part clocks (s) | wall net (s) | CPU-s |
|---|---|---|---|---|
| one job, 10 slots (committed) | 3, start load 7-21 | 42.5 / 43.5 / 42.8 | 45.2-46.3 | 516-543 |
| two parts, 5 + 5 slots | 4, start load 13-14 | 43.9+44.2 / 46.5+46.5 / 43.8+44.3 / 53.8+51.6 (load 48) | 47.0 / 49.3 / 47.1 / 56.6 | 536-588 |
| two parts, 5 + 6 slots | 3, start load 13-34 | 46.8+41.6 / 48.0+42.5 / 44.1+39.7 | 49.6 / 50.8 / 47.0 | 534-573 |

Why: the ring is CPU-bound (500+ CPU-s on 16 cores) and the parts run concurrently, so each part's clock tracks the whole Desktop wall; two jobs of the same work finish at the same
time, and fixing mode families to a part loses the global longest-first fill (net wall is 1-3 s worse). A per-part limit only helps a split whose parts do not compete (sequential or on
separate machines), which would lengthen the ring. Analysis was different: its parts (3 s each) were short and the single process was start-up and JIT bound.
Consequence: the C-4 margin (0.2-0.5 s) is a Desktop CPU problem, not a partition problem. Options, for a ruling or the next track: reduce Desktop CPU (the heaviest children are
plan-canvas 34/29 s, properties-view 26/23 s, shell-window 25/22 s), or move C-4's limit from a measured 3-run quiet baseline (Ruling 84 (2)); not a re-base without one.

### 9.9 Track B5: Desktop CPU cut and the one C-4 re-base (Ruling 99, 2026-10-06)

**Profile (Verified, per-check `COST` lines now printed by `DesktopChecks.Check`, plus phase timers in a temporary build).** Run alone, the 17 Desktop children total 274 s
(690 checks, about 365 ms each). The cost is fixture-shaped, not a few slow checks: the top five checks are 7 % of the total. In the Plan canvas fixture, per window:
open 200 ms (of which `RefreshAcceptedAsync` samples 15 exact-rational points and a section, about 177 ms), settle 105 ms, the glyph-contrast assertion 160 ms, dispose 35 ms.
The glyph assertion was almost all `PlanCanvas.ScreenPoint`, which re-reads `Controller.Planform` (a source re-parse) at about 0.5 ms a call, 13,150 calls in one mode.

**Shipped.** `PlanFixture.RgbNear` now asks for a point's screen position once between two `Settle` calls (cache cleared in `Settle`), so the glyph assertion and the ring probes
make one `ScreenPoint` call instead of hundreds. No assertion, threshold or check changed: PASS names identical (690 PASS lines in the ring, before and after). Run alone, plan-canvas
fell from 31 + 25 s to 24 + 20 s (`prof` logs); in the contended ring its children read 42.0 / 36.2 s before and 30-34 / 27-31 s after. `DesktopChecks.Check` prints `COST <name> <ms>` for every
Desktop check (not read by `check-test-costs.py`) so the next cut starts from a measurement.

**Tried and dropped (measured, nothing shipped).** (1) Adaptive `Settle` (stop after two idle passes instead of a fixed ten) cut passes 1,390 to 335 but saved only 1.1 s of 7.2 s per mode, because the
cost is the first pass's real render, and it made `Shell_F7_ModelTabReentry_RendersAcceptedFoil` fail (it needs the later passes). (2) Memoising `PlanCanvas.Layer` and `WorkbenchController.Planform` in
product code gave no gain: `Planform` reads `session.Snapshot().Source`, so the memo key was never stable and the cost sits in the re-parse. Reverted.

**What would still cut Desktop CPU (not done; each touches product code or fixture semantics).** `RefreshAcceptedAsync` re-samples the same certificate for the same bytes in about 177 ms per window
open (a cache keyed by source hash and eta would need `DisplayFrame.ElapsedMilliseconds` handled); `Geometry.Assess` and `AuthoringSession.Open` certify the same bytes twice per open; Plan tests render the 3D view
that they do not assert on (the `One(Plan)` layout used by the 8 ms readiness check would remove it, but changes the geometry the pixel assertions read).

**Baseline and the re-base (Ruling 99 (1)).** The done condition (three quiet runs at 41 s or less) was not met. The series of eight rings on the final code, start load about 12, gave Desktop
(end load): 44.5 s (24.7), 43.2 (57.4), 42.5 (20.9), 42.9 (17.3), 48.6 (24.2), 48.9 (36.6), 47.4 (21.7), 40.5 (19.0). The runs that ended at load 24 or below are four; all four are recorded in
`docs/proof/ring-b4/baseline-desktop.csv` (42,471 / 42,865 / 47,369 / 40,546 ms; wall 44.2-51.3 s). The spread is wide because other sessions share the machine. `DESKTOP_LIMIT_MS` = max + 2,000 =
**49,369 ms** (constant `DESKTOP_BASE_MAX_MS` = 47,369, citing Ruling 99 and the CSV); the self-test gains a green case at the limit and a red case at 49,400 ms at quiet load; the Ruling 87 load gate is unchanged;
no second re-base. **C-3's 50,000 ms net wall is now the binding ceiling**: the 47.4 s run read net 50,240 ms and failed C-3 as well. Three of the eight runs also read Desktop over 45.5 s, the figure Ruling 99
planned, which is why this re-base is higher than the 45,500 estimate.

### 9.10 Dispatch rule: at most 2 build tracks at once, and wait while the load is over 24 (round-oct06, track CI)

Round-oct06 ran three build tracks at once. Their builds and ad-hoc test runs sit outside the ring lock (`tools/ring-lock.sh` caps
only the full rings), and the 1-minute load reached 47-77. That caused the load-only failures in GRP and PNL and one C-3 join stop.
**Rule:** the Coordinator dispatches at most 2 build tracks at the same time, and dispatches no new one while the 1-minute load is
over 24 (the Ruling 81/84/87 gate). Before each dispatch run `python3 tools/dispatch-gate.py --running <n>`: it prints `GO load=<n>`
(exit 0) or `WAIT load=<n> <reason>` (exit 1); an unreadable load prints `WAIT load=not-recorded`. Its `--self-test` runs in
`tools/check-docs.py`. On Windows (Ruling 380 D1, provisional), the 1-second busy-processor sample waits when `busy > cpu_count / 2` with `--running 0`, and marks `load-gate=inactive` with `--running 1` (count cap 2 unchanged). Review and docs-only tracks are not build tracks. Class: PARALLEL-BUILD-LOAD in `docs/lessons/defect-classes.md`.

### 9.11 Per-host Desktop child slots: how a host calibrates (track DTJ, 2026-10-13)

The Desktop harness runs its child modes through a slot pool. The count was tuned on the Mac (`ProcessorCount * 5 / 8`, 10 of 16) and
applied unchanged on the PC, where the Windows ring read 210.7 s wall with Desktop children hitting the 120 s child TIMEOUT although
each passes alone in seconds (PR #34 evidence): contention, not a slow check. The harness now reads its slot count in this order and
prints `DESKTOP-SLOTS <n> (source: env|baseline|default)` once:

1. `CFD_DESKTOP_SLOTS`, a whole number from 1 to the number of modes; anything else is refused (`FAIL DESKTOP-SLOTS ...`, exit 2), never clamped.
2. The host's `limit.desktop_slots=<n>` line in `docs/proof/ring-<host>/baseline.csv` (read by `check-test-costs.py --resolve-slots`, exported by
   `tools/run-tests.sh` as `CFD_DESKTOP_SLOTS_BASELINE`; applies on a calibrated `proc-gitbash` host like the other limits, capped at the mode count).
3. `ProcessorCount * 5 / 8`. The Mac has no such line, so its count and timing are unchanged.

**Calibrate a host** (the PC, `pc-win`, is the first user): on a quiet machine run `tools/measure-desktop-slots.sh` (Git Bash on Windows; default
N = 2 4 6 8, three reps each). It writes `docs/proof/ring-<host>/desktop-slots.csv` (slots, rep, wall ms, TIMEOUT count, DRAIN count, 1-minute
load, raw exit, verdict) and prints the N with the lowest median wall, a `pass` verdict and zero TIMEOUTs. Expected failures are classified as
in the ring: after each run the script makes the call `tools/run-tests.sh` makes (`check-expected-failures.py --log --status --host windows`, same
host test), so a Windows harness whose only failures are listed in `tests/expected-failures.windows.json` reads `pass` although its raw exit is 1
(DTJ2; before, every Windows sample read as a failure and no N could be chosen). On the Mac the verdict follows the raw exit. The first sample is
also a sanity check: a failure that is not a TIMEOUT or a DRAIN stops the run and names it, so a broken tree never costs the other runs.
A child exit of 126 or more (killed or not launched) reads `interrupted` and stops the run, and so does an interrupt of the script itself (DTJ3).
When the best N is the largest N tested, the picker prints `AT-EDGE <N>` and exits 3, not `BEST`. The wall was still falling, so measure larger N,
up to the Desktop mode count, before committing a count (DTJ3; PR #40 tested 2–8 on a 20-processor PC whose default is 12).
`tools/measure-desktop-slots.sh --self-test` checks the classification without a build. It changes no cap, budget or timeout. Then commit
`limit.desktop_slots=<that N>` in the host's `baseline.csv` together with the three quiet baseline rows, under the existing Ruling 173/176 rule
(three quiet runs, derive every other limit from them, replay through `check-test-costs.py` before the file is committed). If every N timed out,
add smaller counts and re-measure; the child timeout and the 60 s budget stay as they are.
