---
id: proof-stop-run-timing
title: "Stop timing: how long a solver iteration, a write and a Stop take on the qualified WSL2 distro"
type: proof-pack
summary: "Live times of the structured reference wing (4.83 M cells, 16 ranks) and the 2D section case: a wing iteration takes a median of 21 s, so a Stop cannot wait for a write; who holds the run key; and five live Stops, clean in at most 0.85 s."
status: active
owner: "@pc-laptop-leader"
phase: rl-r1b
tags: [wsl, arm64, openfoam, cancel, stop, timing]
links:
  - { to: rulings, rel: depends-on }
  - { to: note-solver-security-right-size, rel: relates-to }
---

# Stop timing

**Question (Ruling 383, G-01).** How long can a Stop take, and can it wait for the solver to write first?

**Answer.** It cannot wait. A wing iteration takes a median of 21 s, and v2512 acts on a write-now signal at the end of an
iteration (**Inferred** from the solver's time loop, not timed here). The acceptance limit of a Stop is 5.0 s (Ruling 383); the code does not enforce it.

**These are times of one machine under its load on one day. They are not a speed claim.** Other test runs shared the 20 cores during the
wing run.

**Method.** `stop_timing.py` takes the solver lease, records the dispatch gate and the distro's package fingerprint, and starts
`stop-timing.cs`. That program runs the example foil (7 m/s, 3°, 15 °C salt water) through the product's own pipeline and times every
process the product starts. Full logs stay in `.tmp-cfd/stop-timing/`, outside git; `wing-solver-log-excerpt.txt` is the head and the
tail of the live wing log without its host, folder and date lines.

```
export CFDW_LOCKS=<the shared lock folder>
py -3.15 docs/proof/stop-run-timing/stop_timing.py build
py -3.15 docs/proof/stop-run-timing/stop_timing.py run wing-times wing 200 none --running 1
py -3.15 docs/proof/stop-run-timing/stop_timing.py run section-times section 600 none --running 1
```

## Times before the change, 2026-12-29, arm64

`ClockTime` in the solver log is in whole seconds, so each wall step below is ±1 s. Steps are over iterations 21 to the last one.

| # | Quantity | Wing | Section |
|---|---|---|---|
| | Case | structured, 4,826,688 cells, 16 ranks, 200 iterations | 2D, 75,078 cells, 1 rank, 600 iterations |
| | Run (UTC) | 15:59:24 to 17:18:08 | 15:57:09 to 15:59:22 |
| 1 | Dispatch gate | `GO load=4.80 load-gate=inactive` | `GO load=3.96 load-gate=inactive` |
| 2, 5 | Iteration, wall | median 21 s, p95 29 s, maximum 40 s (180 steps, ±1 s) | mean 0.198 s (±0.002 s); p95 and maximum: **Not recorded** (under 2 s) |
| 2, 5 | Iteration, processor time | median 21.1 s, p95 28.3 s, maximum 40.5 s | median 0.16 s, p95 0.34 s, maximum 0.59 s |
| 2 | Write iterations inside the span | 50, 100, 150, 200 | 150, 300, 450, 600 |
| 3 | Write, less the median step (±2 s) | table below | **Not recorded** (under the clock's resolution) |
| 6 | Mesh output has the build and the switch line | yes, both | yes, both |
| 7 | Package fingerprint, start and end | same | same |
| 8 | Longest loss of a Stop, **derived**: write interval × iteration | 50 × 21 s = 17.5 min | 150 × 0.198 s = 30 s |

**Row 3, the wing's writes.** The log does not say on which side of a step's `ClockTime` line the fields are written; the function objects run after
it, so both the write step and the next one carry write time.

| Write at iteration | Step | Next step | Both, less two medians |
|---|---|---|---|
| 50 | 29 s | 25 s | 12 s |
| 100 | 29 s | 25 s | 12 s |
| 150 | 34 s | 26 s | 18 s |
| 200 | 19 s | no next step | Not recorded |

The plain steps reach 40 s, so these differences are not separated from the load. They do not show a write that fits in 2 s.

**Row 4, who holds the run key** (iteration 25 of the wing, `pgrep -f` with the pattern that TERM uses). 18 processes, all of them the
run's own: `/usr/bin/time -v /usr/bin/openfoam2512 mpirun … simpleFoam`, `mpirun --allow-run-as-root -np 16 simpleFoam -parallel -case
<run folder>`, and 16 × `simpleFoam -parallel -case <run folder>`. In the section run: `/usr/bin/time … simpleFoam` and one `simpleFoam`.
The pattern matched every one of them. **Nothing foreign matched.**

**Row 6, the mesh output's lines** (structured route and section route):

```
Build  : _bd2b6720-20260127 OPENFOAM=2512 version=2512
allowSystemOperations : Disallowing user-supplied system call operations
```

**Row 7.** 768 packages, sha256 of the sorted `dpkg-query -W` list
`a1e30ed6f285b534836c26ea2c90589d1fe5a9766bb7e22f7024f3969c820436`, the same at both ends of both runs; last apt action 2026-12-29
06:16:02, before them.

## Stops after the change, 2026-12-29, arm64

A Stop now sends TERM in the distro, kills the host tree, waits, and scans (`LocalCfdRunSubstrate`, Rulings 383 and 385 D7). Each row is
a fresh run in a fresh runs root. Times are from the cancel request, on the host's clock (milliseconds).

| Stop | Last iteration seen | TERM sent | TERM returned | Clean scan | KILL needed | Newest write, against the one before |
|---|---|---|---|---|---|---|
| Section, between two writes | 160 | 0.002 s | 0.17 s | **0.39 s** | no | time 150: complete in 1 of 1 folders |
| Wing, 1 s into the solve step (`decomposePar` runs) | 0 | 0.002 s | 0.16 s | **0.31 s** | no | no write yet |
| Wing, 1 s after the solver was started | 0 | 0.002 s | 0.23 s | **0.65 s** | no | no write yet |
| Wing, when the first write's folder appeared | 49 | 0.002 s | 0.25 s | **0.84 s** | no | time 50: complete in 0 of 16 folders |
| Wing, between two writes | 60 | 0.003 s | 0.28 s | **0.85 s** | no | time 50: complete in 16 of 16 folders |

**Measured bound: 0.85 s to a clean scan, the longest of five Stops.** Acceptance limit 5.0 s (Ruling 383). The code does not enforce it. A Stop that needs KILL can exceed it; that path was not measured. One Stop of each kind was measured, so
this is the longest one seen, not a guarantee. A stubborn process adds up to 2 s before KILL; no live Stop needed it.

"Complete" means that the newest time folder of each `processor*` folder has every file of the one before it, and that every file ends
with OpenFOAM's closing line. The solver reads the control dictionary with the empty `OptimisationSwitches` block without a warning, and
no longer prints `sigStopAtWriteNow`.

**A Stop on a write iteration leaves that write cut.** It came as the folder of iteration 50 appeared: each of the 16 folders holds one
unfinished field (`nut`) and lacks `U`, `p` and `nuTilda`. There was no earlier write in that run, so nothing of it is left but the log
and the per-iteration tables. A stopped run gets no checkpoint record, so no resume reads the cut folder.

**What ran beside these runs.** Other tracks' test runs; the figures are not from a quiet machine. Documents-only joins (Python checks and
git; no build, test or solver) ran inside `wing-times` (about 16:35 to 17:06 UTC) and inside `stop-wing-write` (18:52:14 to 18:59:38 UTC,
before the Stop). `lg-r1-live-gpu-adr` (about 18:19 to 18:21 UTC) fell between runs.

| Run | Began (UTC) | Ended (UTC) | Dispatch gate | Fingerprint, start and end |
|---|---|---|---|---|
| `stop-section` | 2026-12-29T18:28:30Z | 2026-12-29T18:29:33Z | `GO load=5.13 load-gate=inactive` | a1e30ed6f285, same |
| `stop-wing-early` | 2026-12-29T18:29:40Z | 2026-12-29T18:31:13Z | `GO load=3.61 load-gate=inactive` | a1e30ed6f285, same |
| `stop-wing-launch` | 2026-12-29T18:31:14Z | 2026-12-29T18:35:50Z | `GO load=6.16 load-gate=inactive` | a1e30ed6f285, same |
| `stop-wing-write` | 2026-12-29T18:35:52Z | 2026-12-29T19:15:08Z | `GO load=5.89 load-gate=inactive` | a1e30ed6f285, same |
| `stop-wing-between` | 2026-12-29T19:17:21Z | 2026-12-29T19:49:06Z | `GO load=7.00 load-gate=inactive` | a1e30ed6f285, same |

```
py -3.15 docs/proof/stop-run-timing/stop_timing.py run stop-wing-between wing 200 between --running 1
```

## The start record against a live solver (RL r2, step 8), 2026-12-30, arm64

**Question (FR-197, FR-212, Rulings 377 and 414).** Does the program find a run whose program was killed, does it refuse a second start beside a solver
that lives, and does it write `ended` only after a clean scan? **Answer:** yes, in this one run. `start_record_live.py` starts both runs through
`cfd-run run`; one runs folder; alone on the machine under the solver lease; code of `33c5bb60`; 21:39 to 21:51 UTC.

| # | Step | Seen |
|---|---|---|
| 1 | The wing (16 ranks, limit 200) starts | the `started` line was on the disk before there was a solver log (first look at 15 s) |
| 2 | `pgrep -c orted` during the solve, three times | 0, 0, 0 |
| 3 | The program is killed by its process id after iteration 5 | `log.mpirun` ends inside iteration 6, as far as the solver had written; 18 processes hold the run key 3 s later |
| 4 | `cfd-run interrupted` | names the run by its foil and start time, and says that a process of it is still alive (0.53 s) |
| 5 | A second start in the same runs folder | refused, `CFD-SOLVE-BUSY`, with the first run's name; nothing started |
| 6 | `--close` | refused: a process is still alive; the log was the same |
| 7 | 45 s after the kill | no process of the run lives, and no signal was sent. The solver finished iteration 6 and ended by itself, probably at its next line of output, which nobody read (**Inferred**) |
| 8 | `cfd-run interrupted` with the distro stopped first, then again | 6.64 s cold, 0.28 s warm; still interrupted, no live process |
| 9 | `--close` | closed; the log is `started`, `closed` |
| 10 | A 2D section (limit 600) in the same runs folder | starts; exit 0 of the solver, `End` in `log.simpleFoam`; the log is `started`, `ended` (133 s) |
| 11 | Its harvest | `CompletedResidualNotMet`, "ran to limit": Cl half-band 0.00184 over its cap of 0.001; no bounding; no Converged label; the saved project opens as Intact |
| 12 | `ps` at the end | no process holds either run key |

**The scan after the last step** took 146 ms on a warm distro (limit 2 s; one section run of `stop_timing.py`, 21:48 to 21:51 UTC).
**The head of a log made after RL r1b** is `wing-solver-log-head-rl-r2.txt`. It has no `sigStopAtWriteNow` line, which the older excerpt has.

**What this does not show.** One run on one machine. The solver lived only some seconds after its program, so a solver that outlives it for hours was not
seen. The app's status line, a sleeping machine, a power cut, x64 and a converged wing were not run. In the run itself the script printed "the solver was ended by its run key" at row 7,
though no signal was needed; the line now says which signals were sent.

```
export CFDW_LOCKS=<the shared lock folder>
dotnet build src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj -c Release
py -3.15 docs/proof/stop-run-timing/start_record_live.py <new work folder>
```
