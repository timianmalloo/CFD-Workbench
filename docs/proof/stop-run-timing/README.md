---
id: proof-stop-run-timing
title: "Stop timing: how long a solver iteration, a write and a Stop take on the qualified WSL2 distro"
type: proof-pack
summary: "Live times of the structured reference wing (4.83 M cells, 16 ranks) and the 2D section case: a wing iteration takes a median of 21 s, so a Stop cannot wait for a write; and who holds the run key."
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
iteration (**Inferred** from the solver's time loop, not timed here). The Stop limit is 5 s.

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
