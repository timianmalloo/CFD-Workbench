---
id: coordination-continuation-2026-12-17
title: "Continuation plan - the CLI and solver end-to-end wave, paused 2026-12-17 for travel"
type: plan
status: active
owner: "@claude-e2e-coordinator"
tags: [coordination, continuation, cfd, studio]
links:
  - { to: coordination-cli-solver-e2e, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: proof-r351-10deg-pass-rule, rel: depends-on }
  - { to: proof-live-sweep-pass-rule, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Where the CLI and solver end-to-end wave stopped on 2026-12-17, when the laptop was shut down for travel. It lists what is on main
  and what is still queued: R3 and R4, the Ruling 351 10 deg run, the live five-speed sweep, item 26 and the close-out. It also gives
  the checks to run before the first solve after the restart.
---

# Continuation plan: the CLI and solver end-to-end wave, paused 2026-12-17

The laptop was shut down on 2026-12-17 at about 15:30 PST for travel. Every finished track is merged into main and pushed. No solve
was left running. This file is the queue to pick up. The wave's plan is `docs/coordination/cli-solver-e2e.md`.

## State at the pause

| Item | State | Where |
|---|---|---|
| FR-082 thinner first cell (W2-M1) | **joined** (568f24d9, de99ecda; CI green). R1 and R2 ran on the 1.15 um cell; R3 and R4 were not run | `docs/proof/fr082-warm-water/README.md`, "Runs on the 1.15 um cell" |
| R1 (f1): example wing, 3 deg, 25 kn, salt water at 25 C | **PASS**: run 8444f0fa, gate passed, y+ p95 0.929, max 1.826, Converged, Cl 0.193155, Cd 0.0120105 | same README |
| R2 (f2): tapered wing, 3 deg, the same point | **PASS**: run fbf7c494, gate passed, y+ p95 0.908, max 1.885 (5.7 % under 2), skewness 3.90 (2.4 % under 4), Converged, Cl 0.185913, Cd 0.0119313 | same README |
| x64 gpu/solver-time (PR #41) | **joined** under Ruling 354 DR-1 (50a7c2d0, ead5b283). The join's ring ran the full suite with Desktop: Core 1249/0, Desktop 1302/0, Analysis 551/0, Cli 96/0. Security lens PASS; Data & Persistence lens PASS with minor follow-ups (FR-139) | `docs/proof/gpu-solver-time/` |
| x64 gpu/foil-design-optimization-proposal | **joined** under Ruling 354 DR-2 as proposed documents only (d4b16c99, a4572710). ADR-0018 stays proposed; nothing in it binds work until ruled. Two malformed xmsg read marks were repaired at the join (FR-139) | `docs/adr/0018-*`, `docs/specs/ai-multi-section-wing-goal-seeking.md` |
| FR-086 grid study | closed (9d6147be). Cd is +/- 6.8 % at assumed order 1 (provisional); Cl is not quantified | `docs/proof/fr086-grid-study/README.md` |
| FR-135 angle term (Ruling 351) | joined (0458dc56). The 25 kn, 10 deg proof run is still to do | `docs/backlog/forensic-review-rev2.md` |
| Ruling 351 10 deg run | pass rule registered (1688c1f5); **not run** | `docs/proof/fr084-angles/r351-10deg-pass-rule.md` |
| W2-S live five-speed sweep | pass rule registered (1688c1f5); **not run** | `docs/proof/sweep/live-sweep-pass-rule.md` |

Main at the pause: the commit that adds this table, after a4572710. Pushed, with CI checked before the shutdown. The
gpu/windows-junction-classification branch is covered: its one commit, 7dd18082, came in with gpu/solver-time. The only other
open branches are older ones that predate this wave and are not part of it.

## Before the first solve after the restart

1. Run `git fetch` and confirm that main equals origin/main. Then run `py -3.15 tools/xmsg.py unread --as arm64 --mark`.
2. Check for a stale lease. `D:/Projects/CFD-Workbench/.tmp-cfd/SOLVER-BUSY` and `JOIN-HOLD` must not exist.
   - If one does, read its owner line. Remove it only after this read-only check finds no solver running:
     `wsl -d cfdw-openfoam2512-arm64 -- pgrep -af "Foam|mpirun"`
3. Do not run `wsl --shutdown` or reboot while a solve is running. A shutdown ends any solve, so it is safe only when nothing is solving.
4. Build the CLI once, in Release, from main, with nothing solving. Then run the queue below in order: one solve at a time, and
   nothing beside a solve or the full suite (FR-073).

## The queue, in order

| # | Item | Rule it runs under | Time (Inferred) | Who decides next |
|---|---|---|---|---|
| 1 | **R3** (f3): the example wing at 6 deg, 25 kn, salt water at 25 C, on the 1.15 um cell. It runs from main after the W2-M1 join, with `run-thinner.sh <out> f3`. Its p95 is compared with the prediction 0.972 | Ruling 352: R3 runs only if R1 and R2 both passed. If R2 failed, R3 and R4 are skipped and the R2 result goes to the Owner | 2.2-2.6 h | the coordinator checks run.json |
| 2 | **R4** (f4): `tapered.foil` at 6 deg, the same point. It runs only if R3 passes its written rule | Ruling 352; `docs/proof/fr082-warm-water/brief-t5-runs.md` | 2.2-2.6 h | the coordinator |
| 3 | Any move of the Ruling 342 limit or the Ruling 351 angle term goes to the Owner with R1-R4 | Rulings 342, 351, 352 | - | Owner |
| 4 | **Ruling 351 10 deg run** (`a10k25`) | `r351-10deg-pass-rule.md`. Main has moved past 9d6147be: the W2-M1 join changed the structured mesher, so the rule's own re-registration clause applies. Before the run, record in the rule file whether the standard-cell path is unchanged (FR-082 keeps every checked case's mesh hash; check the hash of the standard-cell example mesh against e272b6f4's) | about 2.2 h | a FAIL goes to the Owner |
| 5 | **Live five-speed sweep** (8/12/15/18/25 kn at 3 deg, salt 15 C, kill during case 3, resume) | `live-sweep-pass-rule.md`; the join head to run from is named at GO | about 10.5 h | coordinator; Cl and Cd misses go to the CFD lens |
| 6 | **Item 26** (does the fast method rank wings as 3D does): its pass rule goes to the Owner first. Ruling 353 says it must state which uncertainty number it uses; the 12 and 15 kn proposal is in the live-sweep rule | Ruling 347 item 7, Ruling 353 | about 20 h | Owner rules the pass rule |

## After the queue

- The rest of W2-M (FR-078, FR-083 now P2, FR-085, FR-065) goes back to the Owner for dispatch.
- On the backlog:
  - FR-131, FR-132, FR-133, FR-134;
  - FR-136: the signed angle, and the held load checked at 3 deg;
  - FR-137: main's 7 Desktop and 2 readiness failures on x64 at 150 %;
  - FR-138: the rulings HTML view, and the SURFACE_LIMIT deviation to report to the pack;
  - FR-139: the reparse-point precedence and scope are not written down, the probe-fails case has no test, and the xmsg read marks had a stray id.
- The x64 laptop works on `gpu/*` branches from main as before. The wing goal-seeking plan (ADR-0018) needs an Owner ruling before
  any of its code is built for main.
- Close-out of the wave:
  - planned vs actual per track in `cli-solver-e2e.md`;
  - the coordinate audit entry with `--agent-run` per track;
  - `coord worktree cleanup`, fail-safe. It covers the old e2e trees, the w2 trees, and the e2e-t5 tree once the sweep is done. Do not delete the trial worktree or branch without the user's yes;
  - the user summary. It must say that Ruling 351 narrows the base range in warm water: at 25 kn, angles at 3 deg or less are refused from 23 C salt (21 C fresh), and angles above 3 deg from 21 C salt (19 C fresh). It also carries the x64 human step and "not verified on x64 or on a computer without WSL".

## Seats when work resumes

The agents of this session may not survive the restart. A new session takes the coordinator seat with
`coord-core.py leader reclaim <session>` and re-dispatches T5's queue from this file and the two pass rules. The Owner is a Fable
session. Every brief cites this file.
