---
id: proof-track-v-join-hardening
title: "Track V: readiness-step timeout and cube-click diagnostics"
type: proof-pack
summary: "tools/readiness-ring.sh kills a harness past 420 s (process group plus the Windows PID tree) and fails the join with READINESS-FAIL timeout; 28/28 self-test cases on Git bash and Ubuntu, three mutants killed, native ping grandchild gone; the cube-face click check prints full before/after context."
status: active
owner: "@pc-laptop-leader"
phase: readiness
tags: [readiness, join, ring, ruling-297, bash, timeout, diagnostics]
links:
  - { to: proof-track-n1-readiness-ring, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# Track V: join hardening

**Question (plan `docs/coordination/controller-and-stall-followups.md`, track V, items 1-2, D1-D4).** Does a hung
readiness harness fail the join in bounded time and leave no live process? Does the cube-face click flake leave enough
context to diagnose it?

**Answer.** Yes, both. The join's test ring wall is unchanged; only a hung harness is affected.

## 1. Timeout

**Decision rule for N (written before the runs).** N = about 3x the largest measured ring wall, rounded up to a
whole minute. Measured walls (Windows ARM64 laptop, Release, `READINESS-WALL`):

- 133 s, 134 s, 134 s: track N1's three rings (`docs/proof/track-n1-readiness-ring/README.md`).
- 134-135 s: track N2's three rings (`docs/proof/track-n2-load-source/README.md`).
- 130 s: track Q at `944e9ef2` (`docs/proof/track-q-moving-frame/README.md`).

3 x 135 = 405 s, so **N = 420 s**. The plan quotes 126-136 s. I found no recorded wall at 126 or 136 s (Flagged); the
rule gives 420 s for either range.

**What changed in `tools/readiness-ring.sh`.**

- `READINESS_TIMEOUT_S=420` is assigned in the script. It is never read from the environment (D3).
- `readiness_run_bounded` starts the harness with job control on, so it leads its own process group. It polls once a
  second against `$SECONDS`. No GNU `timeout`; Bash 3.2-safe.
- Past the limit, `readiness_kill_tree` runs `taskkill //T //F` on `/proc/<pid>/winpid` (Git bash only), then
  `kill -9 -- -<pgid>`. The Windows tree reaches native children. The group reaches Git bash and POSIX descendants. A
  Git bash `exec` breaks the Windows parent chain, so taskkill alone left a bash grandchild alive (observed on the
  first green attempt).
- A timeout prints `READINESS-FAIL timeout after 420 s: ...` and returns 1, whatever the log says (D2).

**Self-test: 28/28** on Git bash (Windows, 25-26 s) and on Ubuntu 24.04 in WSL (Bash 5.2). New cases:

- an inherited `READINESS_TIMEOUT_S` does not change N (the child sources the running script);
- a hung harness fails the join with the timeout line (stub: `PASS A`, a listed FAIL, `SPLIT-PARTS`, then hangs);
- the hung harness's log alone would pass, so the timeout is the only reason for the failure;
- the hung harness started its grandchild, and the timeout leaves it dead (`kill -0` fails).

The hang stub's own hang is bounded at 30 s. That bound is the case's watchdog: without the timeout the case fails
in about 31 s, not at the CI job limit.

**Red** (the new cases at `28a86a4e`):
`SELFTEST FAIL a hung harness fails the join with the timeout line: exit 0, expected 1: READINESS-WALL 31 s, ...`

**Mutants** (`bash docs/proof/track-v-join-hardening/mutants.sh`; copies deleted, nothing committed):

| mutant | result |
|---|---|
| timeout removed (the kill line replaced by `:`) | 26/28: `SELFTEST FAIL a hung harness fails the join with the timeout line: exit 0, expected 1: READINESS-WALL 31 s` and `SELFTEST FAIL the timeout leaves the grandchild dead` |
| N read from the environment | 27/28: `SELFTEST FAIL an inherited READINESS_TIMEOUT_S does not change N (420 s): no "N=420" in: N=5` |
| process-group kill removed | 27/28: `SELFTEST FAIL the timeout leaves the grandchild dead: exit 0, expected 1` |

The env mutant first **survived** (`7746b3c3`): the case sourced the committed file by name, not the running copy.
Fixed in `60596aeb`.

**D1: native Windows tree** (`bash docs/proof/track-v-join-hardening/native-tree-kill.sh <out-dir>`): `cmd //c` starts
`ping -n 600 127.0.0.1` under a 5 s limit.

```
run returned 1 after 5 s; READINESS_TIMED_OUT=1
grandchild PING.EXE while running: "PING.EXE","29980","Console","1","7,820 K"
tasklist //FI "PID eq 29980" after the timeout:
INFO: No tasks are running which match the specified criteria.
```

**Real ring:** see the table below.

## 2. Cube-click diagnostics

`View3d_CubeFaceClick_PresetOrthographicAndAnnounced` now prints, for both clicks, the context before and after:
camera (azimuth, elevation, projection, name), view size, click point, the face and the face button under the point,
and every face's corners (`*` = target). The predicates (expected and actual of each `Equal`) are unchanged. No
Settle, wait or input was added; the only new work is reading state.

**Red** (scratch plant: expected `NamedCamera.Top`, reverted before the commit):

```
FAIL View3d_CubeFaceClick_PresetOrthographicAndAnnounced Exception: pointer on the S face; before: camera az 45.00 el 30.00 Perspective Iso, view 280.0x625.0, click (219.3,36.1) on face S, button S, faces T[(262.5,27.8) (238.5,15.8) (214.5,27.8) (238.5,39.8)] F*[(262.5,57.2) (238.5,69.2) (238.5,39.8) (262.5,27.8)] S*[(238.5,69.2) (214.5,57.2) (214.5,27.8) (238.5,39.8)]; after: camera az 90.00 el 0.00 Orthographic Side, view 280.0x625.0, click (219.3,36.1) on face none, button none, faces S*[(255.5,59.5) (221.5,59.5) (221.5,25.5) (255.5,25.5)]: expected ViewCamera { ... Name = Top ... }, actual ViewCamera { ... Name = Side ... }
```

**Observation (Inferred, not a fix).** The click point the check calls "off its centre button" reports `button S`:
the S button's bounds contain it. So the click may reach the button, not the face pick. The flake may depend on which
path takes it.

**Check order (D4).** `Fixture.Shared()` is one fixture for `View3dTests.Run`. `RenderedChecks()` and
`NavigationChecks()` run before `CubeChecks()`. `Restore()` resets the view width, display, selection and the Iso
camera. It does not reset the window size, hover state, pointer capture or focus. So the flake may depend on check
order (Inferred). The new line records the view size and camera at the click, which shows whether state leaked.

## Runs

| run | result |
|---|---|
| full `bash tools/run-tests.sh` | TESTS-GREEN, exit 0, 422 s (Release; includes the cube check with the new message) |
| real `bash tools/readiness-ring.sh` | exit 0, READINESS-WALL 127 s (130 s for the script); `pass=103 fail=1 miss=0 skip=0 exit=1`; the one FAIL is the listed `Readiness_SectionReleaseFreeze_Under50Ms` (READINESS-LISTED-FAIL); log in the session scratch folder |
