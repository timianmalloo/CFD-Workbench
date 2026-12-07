---
id: proof-track-n1-readiness-ring
title: "Track N1: the readiness ring runs at each code join (Ruling 297)"
type: proof-pack
summary: "tools/readiness-ring.sh runs the Desktop readiness tier in Release as a join.json check, fails on an unlisted FAIL, reports MISS and SKIP; 23/23 self-test cases, two mutants killed, three real rings 103 PASS / 0 FAIL at about 134 s."
status: active
owner: "@pc-laptop-leader"
phase: readiness
tags: [readiness, join, ring, ruling-297, bash]
links:
  - { to: rulings, rel: depends-on }
---

# Track N1: the readiness ring at each join

**Question (Ruling 297, plan track N item 1, conditions C3 and C4).** Does the join run the Desktop readiness tier on
every code join, and fail only on a readiness FAIL that the known-failures file does not list?

**Answer.** Yes. `tools/readiness-ring.sh` is a `docs/coordination/join.json` check, directly after `tools/join-ring.sh`
(which builds the exe). Its `--self-test` is a join check too, and a step in CI's docs job.

## What the step does

- A docs-only merge (Ruling 89, `join_ring_decide` from `tools/join-ring.sh`) prints `READINESS-SKIPPED docs-only: ...`
  and never starts the harness.
- Otherwise it runs `tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests[.exe] --harness
  --readiness` from the repo root.
- **Log:** `.tmp-readiness/readiness.log` (git-ignored, overwritten per run). Set `READINESS_LOG_DIR` to move it. It
  is outside `.tmp-tests`, which `tools/run-tests.sh` deletes.
- **Fails on:**
  - a FAIL whose exact name (the line's second field) is not in `tests/readiness-known-failures.txt`;
  - a missing or empty log;
  - a log with no `SPLIT-PARTS` line, which `DesktopChecks.ExitCode` prints as the harness's last act;
  - zero PASS lines;
  - a non-zero exit with no FAIL line;
  - a malformed known-failures line, a cited ruling that is not a `### Ruling NN ` heading, or an entry count off the
    pin (`READINESS_KNOWN_PIN`, 0 today);
  - an exe older than HEAD's build inputs.
- **Reports, never failing:** `READINESS-MISS` and `SKIP` lines (Ruling 81), `LISTED-STALE <name>` for a listed check
  that passed or did not appear, and `READINESS-WALL` (whole seconds).

**Staleness rule.** The step does not compare the exe with HEAD's commit time. An incremental build of a tools-only
merge rewrites no output, so that rule would fail a current exe. Instead the build is stale when any file under `src/`,
`tests/CfdWorkbench.Desktop.Tests/`, `tests/HarnessTests.cs`, `tests/Directory.Build.props`, `global.json` or
`Directory.*.props` (except `*.md`, `bin/`, `obj/`) is newer than the newest `*.dll` or exe beside the exe. Every
project under `src/` is in the Desktop test's reference graph. An unknown input type can only fail the step, never let
a stale exe run.

## Evidence (2026-12-07, Windows ARM64 laptop, branch `tools/readiness-join-ring`)

**Self-test, 23/23 cases** (`bash tools/readiness-ring.sh --self-test`, 17 s on Windows):

- C3 verdict cases:
  - a new FAIL fails; a listed FAIL passes;
  - a MISS passes and is reported; a SKIP is reported;
  - a missing ring log fails;
  - a log with no end marker fails; a log with zero PASS lines fails;
  - a non-zero exit with no FAIL line fails;
  - a FAIL sharing only a prefix with a listed name fails;
  - a listed check that passed, or did not appear, prints LISTED-STALE.
- C4 cases:
  - a well-formed line holds;
  - a line citing a ruling not in `rulings.md` fails;
  - a line without a clearing track fails;
  - a count off the pin fails;
  - the committed file's rulings exist and its count is the pin.
- Whole-step cases, with a stubbed harness in scratch repos:
  - a current exe runs and passes;
  - the stub gets `--harness --readiness`;
  - the log is under `.tmp-readiness`;
  - a stale exe fails and is never started;
  - a docs-only merge skips and never starts the harness.

**Mutants** (`bash docs/proof/track-n1-readiness-ring/mutants.sh`; each copy is deleted, nothing committed):

- The known-failures filter removed: 20/23.
  `SELFTEST FAIL a listed FAIL passes: exit 1, expected 0: READINESS-NEW-FAIL FAIL Readiness_Listed Exception: slow`
- The log check removed: 21/23.
  `SELFTEST FAIL a missing ring log fails: exit 0, expected 1` and
  `SELFTEST FAIL a log with no end marker fails: exit 0, expected 1`. Without the check a missing log passed.

**Three real rings** (`bash docs/proof/track-n1-readiness-ring/run-three.sh <out-dir>`). They ran after a green
`bash tools/run-tests.sh` (Core 1087, Desktop 1047, Analysis 383, Cli 51 passed, 0 failed; 452 s). The branch HEAD is
not a merge, so `join_ring_decide` runs the ring.

| run | exit | wall | PASS | FAIL | MISS lines | SKIP |
|---|---|---|---|---|---|---|
| 1 | 0 | 134 s | 103 | 0 | 2 | 0 |
| 2 | 0 | 134 s | 103 | 0 | 2 | 0 |
| 3 | 0 | 133 s | 103 | 0 | 2 | 0 |

The two MISS lines in each run:

- `READINESS-MISS Readiness_OrbitFrameP95Under33Ms value_ms=42.56 target_ms=33 load=not-recorded gate=24` (run 1). This
  is Windows: no load source until track N2.
- `READINESS-MISS SectionReleaseFreeze UI thread blocked past 50 ms`. This is an information line, not a check (N2, C1).

So `miss=` counts `READINESS-MISS` lines, not checks. The ring adds about 134 s to each code join on this machine.

## Not covered (N2 and later)

- The Windows load source. Ruling 81 frame checks print MISS on Windows, as before. The plan's "2 of 3 rings without
  MISS" end state belongs to N2.
- `SectionReleaseFreeze`.
- The scan blind spots.
- A hung harness has no timeout in this step.
- CI runs the self-test only. The real ring needs a display and runs at the join on the developer machines.
