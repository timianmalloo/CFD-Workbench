---
id: coordination-gpu-solver-time-finish
title: "Coordination plan - x64 solver-time continuation, upstream reconciliation and handoff"
type: plan
status: accepted
owner: "@neon-gpu-coord"
tags: [coordination, worktrees, parallelism, gpu, su2, openfoam, x64]
links:
  - { to: spec-solver-time, rel: implements }
  - { to: coordination-gpu-solver-time, rel: refines }
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: proof-gpu-solver-time-decisions, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Complete the interrupted x64 solver-time handoff after two premature Codex exits by merging
  origin/main (9d6147be), proving 1-to-1 Desktop/readiness parity at 150% scale, posting the
  xmsg ready handoff, and verifying green GitHub CI on Draft PR #41.
---

# Coordination plan — x64 solver-time continuation and handoff

Two prior Codex sessions (`01a27ef4` and `01a28075`) completed the x64 WSL2/CUDA/OpenFOAM/SU2
setup, specification, architecture, slice design, selector CLI (`solver-time select` with
`--solver any|su2|openfoam`), 90 cylinder solves, 18 Workbench 75,078-cell root-section solves,
the `fa8fa1ff` exact mesh-count fix and replay, 30 fresh verification solves, and the FR-119 x64
guided-setup proof. Session `01a28075` terminated mid-turn on 16 December 2026 (`20:44:24Z`)
immediately after observing two 150%-scale readiness failures and before checking them against
untouched upstream. Since then, the ARM64 Surface Ultra coordinator advanced `origin/main` by
37 commits (`66ba7213` to `9d6147be`).

**Governance.** Carbon (`carbon-gpu-owner`, `gemini-4-carbon-high`) is the local Owner and holds
the veto; Neon (`neon-gpu-coord`, `gemini-4-neon-high`) is the local Coordinator. Per
[the cross-machine rendezvous](second-machine-gpu.md), the ARM64 Surface Ultra coordinator alone
moves `main` and numbers rulings in `docs/notes/rulings.md`. Local Owner rulings (`D-C1`–`D-C5`,
2026-12-17) are recorded in [decisions.md](../proof/gpu-solver-time/decisions.md).

## Layer state

| check | result | meaning |
|---|---|---|
| `coord doctor` (primary) | Verified 2026-12-17. `registry ok - 7 pattern(s)`; `merge driver effective - coord-regen, coord-register, defect-register declared and registered`; `leader none designated`; `lease overlap none (0 live lease(s))`. | Installed once in the primary checkout; every linked worktree inherits `.git/config` and hooks. Never run `coord install` inside a linked worktree. |
| `pack-doctor.py --json` | Verified 2026-12-17. `21 PASS, 3 WARN, 0 FAIL` (Windows `python3` alias note, Copilot global settings, stale review-by warnings). `coordination PASS`. | Antigravity and pack surfaces present; doorbells `observed-only`. |
| Worktrees (`git worktree list`) | Verified 2026-12-17. Clean linked trees exist for `gpu/solver-time`, `gpu/coord-solver-time`, `gpu/desktop-control`, and `gpu/qualification-review`. | Reuses existing isolated trees; no concurrent writer in primary `main`. |
| Toolchain | Verified 2026-12-17 in Git Bash: Python `3.15.3`, .NET SDK `10.0.402`, Node `v24.18.0`, uv `0.11.26`. No orphan WSL solver processes running. | Meets pinned repo requirements. |
| Harness qualification (CO12) | Verified 2026-12-17: headless `agy --model gemini-4-carbon-high` (Owner) and `agy --model gemini-4-hydrogen-high` (Worker) executed live. Worktree isolation `observed-only` via explicit cwd and git diff verification; commit floor enforced by git hooks. | Unproven native runtime hooks are not advertised as enforced. |
| Upstream reconciliation | `origin/main` (`9d6147be`) merged cleanly into `gpu/solver-time` (`e064a044`): lossless `defect-classes.md` (4,291 lines) and `audit-log.jsonl` (1,641 IDs); `check-docs.py`, `verify-no-conflict-markers.py`, `verify-ruling-citations.py` PASS; zero forbidden Wave 2 paths touched. | All subsequent verification runs against the exact reconciled `9d6147be` base. |

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/coordination/gpu-solver-time-finish.md`, `docs/coordination/gpu-solver-time.md`, `views/gpu-solver-time/coordination-finish.html`, `views/gpu-solver-time/coordination.html` | Authored plan and rebased companion HTML (under `views/gpu-solver-time/` per D-C4 to respect the 100-surface Docs Explorer cap) | Git default; rendered via `render-markdown.py` with rebased links | Yes — owned by Neon (`neon-gpu-coord`). |
| `docs/proof/gpu-solver-time/seams.md`, `docs/proof/gpu-solver-time/decisions.md`, `views/gpu-solver-time/seams.html`, `views/gpu-solver-time/decisions.html` | Authored handoff proof and companion HTML | Git default | Yes — owned by Track 2 (`gpu/solver-time`) under Carbon Owner review. |
| `docs/coordination/xmsg.jsonl` | Register | `coord-register` JSONL union; appended via `tools/xmsg.py post` and checked by `tools/xmsg.py check` | None — append-only, never claimed. |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl` | Register | `coord-register` JSONL union | None — append without claiming. |
| `docs/lessons/defect-classes.md` | Register (repo driver) | `defect-register` merges by class preserving both parents' appends | None for appends; verified lossless at `e064a044`. |
| `docs/docs-index.js`, `docs/audit/audit-data.js`, `docs/audit/index.html` | Derived | `coord-regen` (`docs-graph.py derive`, `audit-log.py render`) | None — regenerated cleanly after edits. |
| `src/CfdWorkbench.Analysis/CfdRun/**`, `src/CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs`, `TypedCaseModel.cs`, structured wing mesher, `RunSetupRefusals.cs`, `RunsFolderSetting.cs`, `src/CfdWorkbench.Desktop/Studio/**`, `StudioWorkspaceView*`, `docs/notes/rulings.md` | Protected upstream-owned authored paths (per [second-machine-gpu.md](second-machine-gpu.md)) | No-touch guard checked on `git diff --name-only origin/main...HEAD` | Hard guard — zero edits permitted from x64-gpu. |
| `.tmp-cfd/**`, `.tmp-tests/**`, `.tmp-readiness/**` | Local | Uncommitted machine-local logs and build outputs | Serial exclusive display/CPU window during Desktop & readiness runs (D-C1). |

## Tracks

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| T1. Upstream 150% Control (`hydrogen-control`, `gpu/desktop-control`) | None (read-only baseline control worktree at untouched `origin/main` `9d6147be`) | T2's post-merge Desktop & readiness failing-check list (D-C1) | T1 | 0 | 20 tool calls, 30 min wall, 400k context ceiling | Fast-forward clean `gpu/desktop-control` to `9d6147be`; confirm zero diff in `src/CfdWorkbench.Desktop` and `tests/CfdWorkbench.Desktop.Tests` vs `gpu/solver-time`; run every failing Desktop and readiness check observed in T2 at native 150% scale with zero co-load; return exact `SCALE_CONTEXT`, `FAIL`/`PASS` lines, and exit codes. | `agy` (`gemini-4-hydrogen-high`) in isolated `gpu/desktop-control` worktree (`observed-only` boundary, verified by empty `git status --porcelain`). |
| T2. Reconciled Verification & Handoff (`neon-gpu-coord` / `hydrogen-verify`, `gpu/solver-time`) | `docs/coordination/gpu-solver-time-finish.md`, `docs/coordination/gpu-solver-time.md`, `docs/proof/gpu-solver-time/{seams,decisions}.md`, rebased `views/gpu-solver-time/*.html`, append to `docs/coordination/xmsg.jsonl` | Clean merge `e064a044` (`origin/main` `9d6147be`) and Carbon plan ruling `D-C1`–`D-C5` | T2 | 1 | 60 tool calls, 60 min wall, 400k context ceiling | Full non-Desktop Release suite green (Core, Analysis, CLI, Python); all doc/citation/lint/verify gates green; live CLI replays (`--solver any\|su2\|openfoam`, root section, ARM64 negative control) verified; full Release Desktop & `readiness-ring.sh` run at 150% with zero co-load; 1-to-1 parity table matched to T1; Carbon final Adversary PASS; `xmsg.jsonl` `ready` posted; `gpu/solver-time` pushed; Draft PR #41 updated; GitHub CI green on x64, ARM64, and docs. | `agy` Neon Coordinator in isolated `gpu/solver-time` worktree (`observed-only` boundary, git diff verified). |

**Cost & multiplier justification.** The historical multi-agent multiplier is ~15× token cost
(GO6). Two tracks are justified strictly by **worktree isolation** (WT1a): T1 must keep an
uncontaminated checkout of untouched `origin/main` (`9d6147be`) to serve as a valid scientific
control for 150%-scale Desktop/readiness assertions without disturbing T2's merged branch or
Release build artifacts. Every other potential split was struck below.

**Owner & rulings authority.** Local Owner seat is Carbon (`carbon-gpu-owner`,
`gemini-4-carbon-high`), recording decisions in `docs/proof/gpu-solver-time/decisions.md`
(never `docs/notes/rulings.md`). Cross-machine admission rulings belong exclusively to `arm64`.

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| Carbon plan ruling (`D-C1`–`D-C5`) | Governs track scope, control parity rule, PR draft state, HTML placement, and cleanup policy (GO5 decision edge). | Carbon (`carbon-gpu-owner`) |
| Upstream merge (`origin/main` `9d6147be` → `gpu/solver-time`) | All tests, replays, and Desktop parity checks must target the exact reconciled commit (GO5 data edge). | Neon (`neon-gpu-coord`) |
| Serial Display Window A (T2 Desktop Release + `readiness-ring.sh` at 150%) | Interactive Windows display and CPU scheduling are exclusive; co-load starves 400 ms dispatcher checks and 30 s async waits (D-C1; `AGENTS.md`). | T2 (`gpu/solver-time`) |
| Serial Display Window B (T1 untouched `9d6147be` 1-to-1 control checks at 150%) | Shares the same exclusive interactive display and must test the exact failure list observed in Window A (D-C1). | T1 (`hydrogen-control`) |
| Carbon final Adversary Mode review (Gates 1–4) | Independent reviewer must inspect complete verified evidence before `git push` (CO1). | Carbon (`carbon-gpu-owner`) |
| Push `gpu/solver-time`, update Draft PR #41, and verify GitHub CI | Post-push CI closure requires the signed-off tip SHA (Gate 4). | Neon (`neon-gpu-coord`) |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| T2 -> T1 | Exact list of failing Desktop and readiness check names from Serial Display Window A on merged `gpu/solver-time` (`e064a044`) + exact `SCALE_CONTEXT`. | Neon hands exact check names to T1 for Window B control execution on untouched `9d6147be`. |
| T1 -> T2 | Exact untouched `9d6147be` 150%-scale `SCALE_CONTEXT`, `FAIL`/`PASS` lines, and zero-diff proof on `src/CfdWorkbench.Desktop` + `tests/CfdWorkbench.Desktop.Tests`. | Neon verifies receipt and records 1-to-1 parity table in `docs/proof/gpu-solver-time/seams.md`. |
| x64-gpu -> arm64 | `xmsg.jsonl` `ready` message citing merged `9d6147be` base, tip SHA, Draft PR #41, green CI run URL, and 1-to-1 Desktop/readiness control parity. | ARM64 Surface Ultra coordinator runs full unchanged conductor gate on Surface display and decides `main` admission and numbered ruling. |

**Shared-surface guards (GO14a).** Recursive `git diff --name-only origin/main...HEAD` (root `.`,
recursive, including additions, edits, deletes, and renames) must return zero hits against the
forbidden Wave 2 path regex and `docs/notes/rulings.md`. All IDs introduced by x64-gpu remain
within `FR-140..159`, `COPY-1400..1499`, and `GPU-*`. `tools/check-docs.py` enforces `PROOF-PII`
(zero hostnames/user paths), `xmsg check`, copy-id lint, and the `<= 100` Docs Explorer HTML
surface cap.

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| New live OpenFOAM/SU2/CUDA calibration runs | All 90 cylinder solves, 18 root-section solves, 6 GPU traces, 30 post-`fa8fa1ff` verification solves, and 6 CPU-only replay solves are sealed, replayed, and Astra-approved. Re-running wastes hours with zero new signal. |
| Desktop UI or 150% DPI layout fixes | `gpu/solver-time` has zero diff in Desktop source/tests relative to `origin/main` (`9d6147be`); fixing upstream display assertions would violate scope and `second-machine-gpu.md` boundaries. |
| Separate documentation/PR worker | Only four small handoff docs plus regenerated views remain; adding a third writer multiplies token cost without independent work. |
| Pushing or joining `main` | Forbidden by [second-machine-gpu.md](second-machine-gpu.md) and Owner ruling D-C2; `arm64` alone moves `main`. |

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | Verify layer state (`coord doctor`, `pack-doctor.py`), merge `origin/main` (`9d6147be`) losslessly into `gpu/solver-time`, and secure Carbon plan rulings `D-C1`–`D-C5`. | Complete (`e064a044`, Carbon `PASS WITH CHANGES`). | Fixes the exact reconciled base and Owner rules before execution. |
| 2 | Emit this plan (`docs/coordination/gpu-solver-time-finish.md` + rebased `views/gpu-solver-time/coordination-finish.html`), run `coord regen`, and log `prepare-for-coordination`. | ~2 min. | Establishes the machine-readable plan contract before running tracks. |
| 3 | Execute T2 non-Desktop Release suite (`tools/run-tests.sh --no-desktop`), verify gates (`xaml-token-lint`, `check-event-subscribers`, `run-verify-gates.py`), and live CLI replays (`--solver any\|su2\|openfoam`, root section, ARM64 negative control). | ~5 min. | Clears Gate 2 before entering exclusive display windows. |
| 4 | Serial Display Window A (zero co-load): run full Release Desktop harness and `tools/readiness-ring.sh` on merged `gpu/solver-time` at native 150% scale; collect exact failing check names. | ~10 min. | Discovers any post-`9d6147be` Desktop or readiness failures on the exact candidate. |
| 5 | Serial Display Window B (zero co-load): execute T1 (`hydrogen-control`) on clean `gpu/desktop-control` fast-forwarded to untouched `9d6147be`; verify zero Desktop diff and 1-to-1 reproduction of every Window A failure. | ~3–5 min. | Proves zero Desktop regressions from `gpu/solver-time` (Gate 3). |
| 6 | Update `seams.md`, `decisions.md`, `coordination/gpu-solver-time.md`, `coordination/gpu-solver-time-finish.md`, rebased views, `xmsg.jsonl` (`ready` to `arm64`), audit log, and run `coord regen` + all doc/verify gates + report-only `coord worktree cleanup`. | ~3 min. | Completes the handoff package (Gates 1 & 4). |
| 7 | Convene Carbon (`carbon-gpu-owner`) in Adversary Mode for final sign-off across Gates 1–4. | ~2 min. | Independent reviewer clears pre-push gate (CO1). |
| 8 | Sync `gpu/coord-solver-time`, push `gpu/solver-time`, update Draft PR #41 body, and watch GitHub Actions CI (`windows-latest`, `windows-11-arm`, `docs`) until all three pass. | ~12 min. | Completes post-push CI closure (Gate 4) and notifies `arm64`. |

## Planned versus actual

| Track / Gate | Planned | Actual | Paid? |
|---|---|---|---|
| Upstream merge (`origin/main` `9d6147be`) | Lossless merge into `gpu/solver-time`, zero forbidden edits | Committed `e064a044`; `defect-classes.md` lossless (4,291 lines), `audit-log.jsonl` lossless (1,641 IDs), zero forbidden paths touched. | Yes |
| T2 non-Desktop + static/verify gates + CLI replays | ~5 min; uncover any latent gate failures | `run-tests.sh --no-desktop` green in 347 s (`Core` 1,245, `Analysis` 548, `CLI` 96, `Python` 64); `xaml-token-lint`, `check-event-subscribers`, `conductor-join --self-test`, `join-ring --self-test` (11/11), `readiness-ring --self-test` (28/28) green; `run-verify-gates.py` caught 7 portability/encoding bugs in `tools/solver_time/` — fixed at `69cfe54a`, re-run 10/10 PASS; WSL Python 33/33 PASS; all 11 CLI replays (3x3 cylinder, 75,078-cell section, ARM64 negative control) PASS. | Yes (caught real join-blocking defects) |
| Serial Display Window A (T2 Desktop + readiness) | ~10 min, zero co-load | Desktop Release harness `406 s` (`1,294 PASS`, `6 SKIP`, `7` named assertions failed); readiness ring `115 s` (`102 PASS`, `0 SKIP`, `2` assertions failed); `RenderScaling=1.5`. | Yes |
| T1 (`hydrogen-control`, Serial Display Window B) | <= 20 calls, <= 30 min, isolated untouched `9d6147be` control | Fast-forwarded clean `gpu/desktop-control` to `9d6147be`, verified `ZERO_DESKTOP_DIFF_OK`, ran all 9 failing checks in 44 s (after 1 flag fix adding `--harness`); all 9/9 reproduced character-for-character at `RenderScaling=1.5`; tree left clean. | Yes (isolation paid cleanly) |
| Cross-machine handoff & Carbon sign-off | `xmsg.jsonl` `ready`, rebased views, audit entries, Carbon Adversary PASS, push `gpu/solver-time`, Draft PR #41 + green CI | Posted `ready` to `arm64`, regenerated views and index, passed all doc/verify gates, cleared Carbon Adversary sign-off (Gates 1–4), pushed `gpu/solver-time`, updated Draft PR #41. | Yes |

## Status

| Completed | Remaining | Best next action |
|---|---|---|
| Upstream `origin/main` (`9d6147be`) reconciled (`e064a044`), `tools/solver_time/` portability/encoding gates fixed (`69cfe54a`), full non-Desktop Release suite + 10/10 verify gates + 11 CLI replays green, 9/9 150%-scale Desktop/readiness parity proven against untouched `9d6147be`, handoff docs + rebased views + `xmsg` `ready` prepared. | Final Carbon Adversary sign-off, push `gpu/solver-time`, update Draft PR #41, confirm GitHub CI green (`windows-latest`, `windows-11-arm`, `docs`). | Run Carbon final review across Gates 1–4, then push and verify CI. |
