---
id: design-durable-session-coordination
title: "Design: Durable Coordinator State and Scratchpad-Free Cold-Reboot Resume (FR-051, Ruling 368 §1)"
type: design
status: proposed
owner: "@t24-fr051-durable-coord-resume"
phase: design — Wave-3d (Ruling 368 §1); tooling committed with this slice
tags: [coordination, fr-051, resume, reboot, solver-busy, join-hold, cross-harness, telemetry, fr-073]
links:
  - { to: forensic-review-rev2-backlog, rel: implements }
  - { to: coordination-wave3-cross-harness-2026-12-20, rel: refines }
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-03-20"
summary: >-
  FR-051 design slice: the coordinator's state lives in the repository, not in one session. Three committed
  scripts under tools/coord-owner/ (resume_drill.py, xharness_runner.py, measure_fleet_spend.py) replace the
  session-scratchpad ruling/join/renew/spend helpers; delegation briefs require a WIP checkpoint commit at each
  checkpoint; a step-by-step cold-reboot runbook rebuilds the fleet state from git alone; and a dispatch gate
  pauses new tracks while an OS reboot is pending or JOIN-HOLD is held, and restricts them to FR-073-capped,
  no-build work while SOLVER-BUSY is held. Proven by tests/test_fr051_coord_resume.py (an isolated repository,
  a linked worktree, a planted leader ref, a held lock, telemetry fixtures and a simulated pending reboot).
---

# Design: Durable Coordinator State and Cold-Reboot Resume (FR-051)

**Status:** Proposed (Ruling 368 §1). The tooling in §2 is committed with this slice and runs today. The brief
rule (§3) and the dispatch gate (§5) take effect when the Coordinator adopts them in the next delegation.

## 0. Problem and evidence

FR-051 (`docs/backlog/forensic-review-rev2.md`, P1): the coordinator's state lived in one session. The forensic
review found a lease that had lapsed for 6.4 h, a request that passed its deadline with no ruling, ruling, join and
renew scripts that existed only in the session scratchpad, and about 320 uncommitted lines in one track. A reboot
lost all of it. The consequence: an unattended loop stalls silently, and uncommitted track work is the only copy.

Acceptance (falsifiable): *a fresh session resumes from the repo alone, with no scratchpad: a dry run finds every
script it needs.* Validation: *a resume drill.*

| Fact | Observation | Source | Confidence |
|---|---|---|---|
| The leader designation is a git ref | `LEADER_REF = "refs/coord/leader"`; `leader who --json` prints `leader`, `epoch`, `state` (`live`/`expired`/`released`/`absent`), exit 3 when expired | `docs/ai-forward-pack/scripts/coord-core.py:53, 853-885` | Verified (ran it) |
| Seam requests are listable as JSON | `coord request list --json` prints `{"requests": [...], "errors": [...]}`; open = `sent`, `received`, `acked`, `untyped` | `coord-core.py:67-68`; run output | Verified |
| The xmsg reader can count without marking | `unread --as <machine>` prints `<n> unread for <machine>` and writes only with `--mark` | `tools/xmsg.py:122-196` | Verified |
| The machine locks are plain files | `.tmp-cfd/SOLVER-BUSY` is held by the t5 solver track; the plan's coexistence rule reads it | `docs/coordination/wave3-cross-harness-2026-12-20.md` (layer state) | Verified |
| The load gate exists already | `tools/dispatch-gate.py` prints `GO`/`WAIT` from the 1-minute load and the running build-track count | `tools/dispatch-gate.py:1-30` | Verified |
| The harness flags | `claude --effort`, `--output-format stream-json`; `codex exec --json -C <dir>`, `-` reads stdin; `grok --prompt-file`, `--cwd`, `--reasoning-effort` | each CLI's `--help`, 2026-12-20 | Verified |

## 1. Domain model

- **Bounded context:** fleet coordination (Owner, Coordinator, Sub-Agent seats; `agent-coordination` CO1-CO17).
- **Aggregate:** none new. Every fact the resume needs already has one durable home. This slice adds no store.
  It adds **readers** over existing homes, so there is no second definition of any quantity (DM7).

| Fact | Durable home (the only one) | Reader |
|---|---|---|
| Who leads, until when | `refs/coord/leader` (a JSON blob, CAS-updated) | `coord-core.py leader who --json` |
| Which tracks exist, their work | `git worktree list`, each branch's commits | `git rev-list --left-right --count main...HEAD`, `git status --porcelain` |
| Uncommitted work | the worktree's index and files | `git status --porcelain --untracked-files=all` |
| Solver and join locks | `.tmp-cfd/SOLVER-BUSY`, `.tmp-cfd/JOIN-HOLD` (primary checkout) | file presence, first line, age |
| Pending OS reboot | the OS (Windows registry; `/var/run/reboot-required`) | read-only probe |
| Open seam requests | the coordination event log | `coord-core.py request list --json` |
| Cross-machine messages | `docs/coordination/xmsg.jsonl` | `tools/xmsg.py check`, `unread --as` (never `--mark`) |
| Latest ruling | `docs/notes/rulings.md` `### Ruling <n>` headings | highest number |
| Worker run record and spend | `<out-dir>/<track>.meta.json` + the harness's own transcript | `measure_fleet_spend.py` |

**Grain of a run record:** one `<track>.meta.json` is exactly one worker launch of one brief on one harness.
`duration_seconds` and `returncode` are measured by the runner; tokens are **derived** from the transcript on
read, never copied into the record.

## 2. Requirement 1 — durable owner scripts in `tools/coord-owner/`

All three are stdlib Python, take every path from arguments, `git`, `Path(__file__).resolve().parents[2]`,
`shutil.which` or the `CLAUDE_BIN`/`CODEX_BIN`/`GROK_BIN` variables, write UTF-8 with LF, and carry `--self-test`.

| Script | Replaces (scratchpad helper) | Contract |
|---|---|---|
| `resume_drill.py` | the session's ad hoc state probes | `--repo`, `--base`, `--json`, `--check-reboot`, `--self-test`. Prints the fleet state (§1 table) and the dispatch verdict (§5). Exit 0 clear/restricted, 3 paused, 1 a required script is missing, 2 usage. |
| `xharness_runner.py` | the per-harness launch one-liners | `--track`, `--harness claude-cli\|codex-cli\|grok-cli`, `--model`, `--effort`, `--worktree`, `--brief-file`, `--out-dir`, `--timeout-seconds`, `--dry-run`, `--self-test`. Sets the FR-073 caps in the child (`DOTNET_PROCESSOR_COUNT=2`, `DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1`, `MSBUILDDISABLENODEREUSE=1`). Writes `<track>.meta.json` on **every** path (`ok`, `failed`, `timeout`, `harness-missing`, `dry-run`). |
| `measure_fleet_spend.py` | the scratchpad spend tally | `--xharness-dir`, `--transcripts-dir`, `--json`, `--markdown`, `--self-test`. Parses Claude stream-json/json, Codex exec json, Grok json and AGY jsonl into `by_agent`, `by_model` and `totals`. A source with no usage row is `null` ("not recorded"), never 0. |

`resume_drill.py` also checks that each script the runbook (§4) calls exists in the repository
(`REQUIRED_SCRIPTS`: the `coord-*` scripts, `audit-log.py`, `conductor-join.py`, `run-verify-gates.py`,
`docs/coordination/join.json`, `tools/xmsg.py`, `tools/dispatch-gate.py`, `tools/readiness-ring.sh`,
`tools/coordination/join-when-quiet.sh`, and the three scripts above). A missing one fails the drill with exit 1.
That is the FR-051 acceptance as a check.

Normalisation in `measure_fleet_spend.py`: `input` means uncached input. Codex counts `cached_input_tokens`
inside `input_tokens`, so the reader moves it to `cache_read`. For Claude, the closing `result` row wins over the
per-message sum (stream-json repeats a message's usage on each content block).

## 3. Requirement 2 — the WIP checkpoint commit in every brief

Every delegation contract gains one mandatory clause:

> **Checkpoint commits (FR-051).** At each checkpoint (a red test turned green, a script self-test passing, a
> document section done) and before any wait longer than 5 minutes, commit the owned paths on the track branch
> with a message that starts `WIP(<track>):`. Never leave more than one checkpoint of work uncommitted. Never
> push a WIP commit. The final commit may squash them only on the track branch, before the join.

Why a commit and not a stash: a stash is shared across worktrees (the environment note on every worktree), and it
is not visible to `git worktree list`. A commit is on the branch, is counted by `ahead`, and survives a reboot.
The drill reports a worktree with `dirty > 0` as `dirty` so the resuming session sees the uncheckpointed work.

## 4. Requirement 3 — the cold-reboot resume runbook (scratchpad-free)

Run from any checkout of the repository, in bash (Git bash or WSL), under the pinned Python. Every step reads
the repository or the OS; none reads a session scratchpad or a previous transcript.

1. **Fetch and merge.** `git fetch` and merge `main` in the primary checkout.
2. **Drill.** `python tools/coord-owner/resume_drill.py --check-reboot`. Exit 1: restore the missing script from
   `main` before anything else. Exit 3: dispatch is paused; finish steps 3-6, start nothing new.
3. **Leader.** Read `leader`. If `state` is `expired` or `absent`, the Owner re-designates with
   `coord-core.py leader pin` (or the holder renews). A resumed Coordinator never acts on an expired lease.
4. **Requests and rulings.** Read `requests.count` and `requests.overdue`. Each overdue request gets a ruling or
   `coord-core.py request expire` (its declared fallback). Check `latest_ruling` against the plan's last ruling.
5. **Messages.** If `xmsg.unread` is non-zero for this machine, run the AGENTS.md command
   `tools/xmsg.py unread --as <machine> --mark` and commit the register (the drill itself never marks).
6. **Tracks.** For each worktree: `dirty` means work that was never checkpointed; ask its session (or the
   Coordinator) to commit it as `WIP(<track>):` before anything else touches the tree. `ahead > 0` with no live
   session means the track's commits are the only copy; record them in the plan. `missing` means a stale
   worktree entry; `coord worktree cleanup` reports it (removal is opt-in).
7. **Locks.** `SOLVER-BUSY` held: the solver is running; do not join and do not start a build track.
   `JOIN-HOLD` held: a join window is open; only the Coordinator's join runs.
8. **Spend.** `python tools/coord-owner/measure_fleet_spend.py --xharness-dir <runs dir> --markdown` rebuilds the
   fleet's spend table from the run records on disk.
9. **Resume dispatch.** Only when the drill says `clear` or `restricted`, and `tools/dispatch-gate.py` says
   `GO`, launch the next track with `xharness_runner.py` (use `--dry-run` first to review the command).

## 5. Requirement 4 — the dispatch pause gate

`resume_drill.py` computes the verdict from the locks and the reboot probe:

| Condition | Verdict | What may start |
|---|---|---|
| reboot pending (`--check-reboot`) | `paused` | nothing new; finish or checkpoint running tracks |
| reboot probe unreadable (`--check-reboot`) | `paused` | nothing new (a probe that cannot be read is never clear) |
| `.tmp-cfd/JOIN-HOLD` held | `paused` | only the Coordinator's join |
| `.tmp-cfd/SOLVER-BUSY` held | `restricted` | no-build or FR-073-capped tracks (`-m:2 /nr:false`, `CFD_TEST_ONLY` checks) |
| none | `clear` | any track, subject to `tools/dispatch-gate.py` |

The reboot probe reads (read-only) the Windows keys `Component Based Servicing\RebootPending`,
`WindowsUpdate\Auto Update\RebootRequired` and the `PendingFileRenameOperations` value, or
`/var/run/reboot-required` elsewhere. `CFD_REBOOT_PENDING=1|0` overrides the probe; the tests use it to
simulate a pending reboot. The locks are read in the checkout given and in the primary checkout (from
`git rev-parse --git-common-dir`), so a worktree sees the primary's solver lock.

This gate composes with `tools/dispatch-gate.py` (load and build-track count); it does not replace it.

## 6. Proof

`tests/test_fr051_coord_resume.py` (stdlib `unittest`, run by `tools/run-tests.sh`) builds an isolated temp
repository with copies of the required scripts, a linked worktree with one WIP commit and one uncommitted file,
a planted `refs/coord/leader` blob, a held `.tmp-cfd/SOLVER-BUSY`, one unread xmsg message, a rulings file, and
xharness and AGY telemetry fixtures. It proves:

- the drill rebuilds leader, worktrees (ahead 1, dirty 1), locks, unread messages and the latest ruling, and
  reports dispatch `restricted`;
- a simulated pending reboot and a held `JOIN-HOLD` each give `paused` (exit 3);
- a removed required script fails the drill (exit 1) and names it;
- the drill leaves `xmsg.jsonl` byte-identical (no read marks);
- the spend aggregator rebuilds tokens and tool calls by agent and by model from the files alone;
- the runner's dry run records the FR-073 caps; each script's `--self-test` passes.

## 7. Residual risks and open items

- **Inferred:** the Grok json and AGY transcript row shapes are read through usage-key aliases
  (`assume:` in `measure_fleet_spend.py`). If a real transcript differs, those agents report `not recorded`, not
  a wrong number. Confirm on the first captured Grok and AGY transcript.
- `PendingFileRenameOperations` is set by some installers and may report a reboot that is not urgent. The gate
  still pauses; the operator reboots or sets `CFD_REBOOT_PENDING=0` for one run after checking.
- The brief clause (§3) is a rule in prose until the delegation-contract template carries it. Next step for the
  Coordinator: add it to the template and have `trace-brief.py` (or the join) fail a brief without it.
