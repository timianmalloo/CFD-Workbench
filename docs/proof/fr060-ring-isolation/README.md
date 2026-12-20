---
id: proof-fr060-ring-isolation
title: "FR-060 ring isolation: Core takes the processor half Desktop does not use"
type: proof-pack
status: active
owner: "@t26-fr056"
phase: Wave 3d evidence (Ruling 368)
tags: [fr-060, tests, desktop, core, ring, processor-cap]
links:
  - { to: rulings, rel: depends-on }
  - { to: design-process-honesty-ci-cadence, rel: relates-to }
review-by: "2027-06-20"
summary: >-
  run-tests.sh gives the Core harness DOTNET_PROCESSOR_COUNT equal to the processor half
  the Desktop harness is not using (98a566b6). Six full-ring join commits after that cap,
  through the Wave-3 batch join 4ecf4488, are the FR-060 evidence set. Ruling 368 records
  that closing join as Core 1274/0, Desktop 1340/0, Analysis 578/0, Cli 112/0, Python 76/0,
  and Readiness 104/0 (3484 tests, 12/12 gates).
---

# FR-060 ring isolation

**Result.** The join ring's Desktop wall-clock failures had one cause: Core ran uncapped beside Desktop. `98a566b6` gives Core the processor half Desktop is not using. Ruling 368 treats the full-ring joins from that cap through `4ecf4488` as the evidence that the timing failures stopped. This note records that mechanism and those commits. It does not re-run the ring.

## The cap

`tools/run-tests.sh` (lines 60-81), commit `98a566b61bd2d9ec5fcf63aecf8ac76e8df1a544` (2026-12-09, `fix(tests): FR-060 - cap the Core harness at the half Desktop does not use`). **Verified** from the script and `git log -1`.

- Desktop runs first, beside Core only. Analysis and Cli start after Desktop ends.
- `CFD_DESKTOP_SLOTS_BASELINE` is half of `getconf _NPROCESSORS_ONLN`, or 1 when the machine has a single processor.
- When the run includes Desktop, the Core child exports `DOTNET_PROCESSOR_COUNT` as `cpus - CFD_DESKTOP_SLOTS_BASELINE`.
- The commit message records why: .NET reads `DOTNET_PROCESSOR_COUNT` as `Environment.ProcessorCount`, and Core splits work by that count. Uncapped, Core took 13-19 of 20 cores beside Desktop, and the held-drag check read 23-29 ms in the ring against 7.9 ms alone.

`docs/backlog/forensic-review-rev2.md` records the first ring after the cap (`cc0388b4`): Core peaked at 9.5 cores, held p95 7.67 ms, ring 435 s. That sentence is the backlog's measurement, not a new sample from this session.

## Joins after the cap

Each SHA below resolves with `git log -1`. The subject is the join commit's subject. **Verified** this session. This track did not re-execute `conductor-join.py` (the budget is zero dotnet builds).

| SHA | Date | Subject |
|---|---|---|
| `cc0388b405aede047f63da805a1431ae5a96dbe7` | 2026-12-09 | `chore(join): join-track-r-run-from-product` |
| `1d6f7cddff6efa6e91c7bbb3c83e012e7cfce1a5` | 2026-12-09 | `chore(join): join-track-r2-guided-cfd-step` |
| `923f43d5f0457fd25db3a7b8915f7632846d08ba` | 2026-12-09 | `chore(join): join-track-e8-live-region` |
| `8b0f37f921a235ffb02281a28b735c5e0d485461` | 2026-12-19 | `chore(join): join-t1-studio-ui` |
| `043c3515b5c2fe6d710733c3bf49d64a8ab5d23a` | 2026-12-20 | `chore(join): join-t7b-spalding-activate` |
| `4ecf4488faff986b673adb350e2b358c04b6c4fa` | 2026-12-20 | `chore(join): join-wave3-batch-r367` |

The commit under that join is `2f1ea7c8` (`merge: wave3-batch-convergence-r367 - Wave-3a/3b/3c 11-track convergence`). **Verified** from `git log`: `4ecf4488` follows `2f1ea7c8`. That is the 11-track convergence the closing join records.

`FR-060`'s acceptance text asks for five consecutive ring passes at one head with no timing failure, and a sampler showing Core at or under 10 cores while Desktop runs. The backlog row itself says the early passes were five heads, so the letter of "one head" was not met, and it records no timing failure on `cc0388b4`, `1d6f7cdd`, and `923f43d5`.

Ruling 368 §1 names the evidence as at least five consecutive zero-timing-failure full-ring joins through `4ecf4488`. The six joins in the table are that set, counted from the cap through the Wave-3 batch join. Six is the count of rows. **Verified** by enumeration.

## The closing join

Ruling 368, read on `main` at `4ecf4488`, records `join-wave3-batch-r367` as:

| Harness | Passed / failed |
|---|---|
| Core | 1274 / 0 |
| Desktop | 1340 / 0 |
| Analysis | 578 / 0 |
| Cli | 112 / 0 |
| Python | 76 / 0 |
| Readiness | 104 / 0 |
| Gates | 12 / 12 |

The six passed counts sum to 3484 (1274 + 1340 = 2614; 2614 + 578 = 3192; 3192 + 112 = 3304; 3304 + 76 = 3380; 3380 + 104 = 3484). **Verified** arithmetic from the ruling's figures. The ruling is the source of the counts. This session did not re-run the harnesses.

That is the `FR-060` evidence of record under Ruling 368: the half-processor split in `run-tests.sh`, and these joins, closed by an all-zero 3484-test ring at `4ecf4488`.
