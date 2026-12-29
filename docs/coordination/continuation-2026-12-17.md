---
id: coordination-continuation-2026-12-17
title: "Continuation plan - the CLI and solver end-to-end wave, paused 2026-12-17 for travel"
type: plan
status: superseded
owner: "@claude-e2e-coordinator"
tags: [coordination, continuation, cfd, studio]
links:
  - { to: coordination-cli-solver-e2e, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: proof-r351-10deg-pass-rule, rel: depends-on }
  - { to: proof-live-sweep-pass-rule, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Where the CLI and solver end-to-end wave stopped on 2026-12-17, when the laptop was shut down for travel. P0 on resume is FR-160, the
  warm-water envelope (18-24.5 C, -4 to 10 deg, 8-25 kn), by the user's direction. It lists what is on main
  and what is still queued: R3 and R4, the Ruling 351 10 deg run, the live five-speed sweep, item 26 and the close-out. It also gives
  the checks to run before the first solve after the restart.
---

# Continuation plan: the CLI and solver end-to-end wave, paused 2026-12-17

The laptop was shut down on 2026-12-17 at about 15:30 PST for travel. Every finished track is merged into main and pushed. No solve
was left running. This file is the queue to pick up. The wave's plan is `docs/coordination/cli-solver-e2e.md`.

> **FIRST ON RESUME: P0 FR-160, the warm-water envelope.** The user asked for it on 2026-12-17 and will not remember to ask again.
> See the section "P0: FR-160" below, and the FR-160 row in `docs/backlog/forensic-review-rev2.md`.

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

## P0: FR-160, the warm-water envelope (do this first, by the user's direction)

**User direction, 2026-12-17 (verbatim):** "ruling 351 renders the applicability somewhat useless / the temp range is likely from 18c
to 24.5c that a full range sweep of aoa would be needed / what is required to address that / come up with the plan and log as a
backlog item that we must continue ASAP (as P0) when we resume work".

**Target envelope.** Every point in this envelope runs a 3D solve that passes its wall check, with no refusal:
- speed 8 to 25 kn;
- water 18 to 24.5 °C, salt or fresh;
- angle from -4 to 10 deg. These are the product's own angle bounds: `StudioSolvePlan.MinHoldAlphaDeg = -4.0`, `MaxHoldAlphaDeg = 10.0`.

Above 25 kn stays an explicit experiment. Below 8 kn accuracy is not a concern.

**The gap, measured and modelled.**
- Speed over viscosity at 25 kn comes from `docs/proof/fr160-envelope/envelope.py` and `IttcWater.csv` (Verified arithmetic):

| Water at 25 kn | 18 C | 20 C | 22 C | 24 C | 24.5 C |
|---|---|---|---|---|---|
| salt, x 1e7 per m | 1.166 | 1.224 | 1.283 | 1.342 | 1.357 |
| fresh, x 1e7 per m | 1.220 | 1.282 | 1.345 | 1.408 | **1.424** |
| today's limit (1.29909e7) | | | | | 1.096 of it (fresh 24.5 C) |
| today's 3-6 deg limit (1.22556e7) | | | | | 1.162 of it |

- The first cell the worst point needs (fresh water at 24.5 °C, 25 kn) is **Inferred**. The model is y+ p95 ∝ h × X^0.93 × angle factor. It is anchored on R1: 1.15 um, X 1.37239e7, 3 deg, p95 0.929. The angle factor is 1.0516 per 3 deg, measured from 3 to 6 deg and extrapolated beyond 6 deg:

| Angle | p95 ≤ 1 | p95 ≤ 0.95 (margin) |
|---|---|---|
| 3 deg | 1.20 um | 1.14 um |
| 6 deg | 1.14 um | 1.08 um |
| 10 deg | 1.06 um | 1.01 um |

- So the 1.15 um cell, now on main with FR-082, already covers the whole temperature range at 3 deg or less, by this model. The gaps are:
  - above about 5 deg on the warmest water;
  - the negative angles, which were never measured;
  - and the refusals themselves, which are set by older evidence.
- At 1.10 um, the leading-edge corner cap step read 70.15 deg, over the gate's 70.0. A cell near 1.0 um therefore needs mesher work first.

**Plan (each step has its own exit evidence; the Owner rules each limit move):**
1. **Owner ruling on the target.** Adopt the envelope above as the base range. Rulings 342 and 351 become interim refusals until step 6. The user has set the target; the Owner sets the order and the pass rules.
2. **R3 and R4, as queued:** 6 deg at X 1.37239e7 on the 1.15 um cell. They measure the 6 deg factor on the new cell, which this model needs.
3. **The leading-edge corner at about 1.0 um** (mesher, W2-M1's area, FR-083's survey):
   - make the cap step at the leading-edge corner pass non-orthogonality ≤ 70 deg at 1.0 um. Pole skewness stays under 4;
   - re-run the 32-wing mesh survey at the new height;
   - every checked case keeps its mesh hash (Ruling 347 item 9).
   - Exit: both proof wings pass the mesh gate at 1.0 um, and the survey count is recorded.
4. **First cell sized by the operating point.** Replace the three fixed heights with one rule, h(X, angle):
   - the largest of the measured heights that the model says gives p95 ≤ 0.95 at that X and |angle - zero-lift angle|;
   - the checked cases keep their heights.
   - Exit: unit tests pin the height at each matrix point.
5. **Measured envelope matrix:**
   - Points: the worst corner (25 kn, fresh 24.5 C) at -4, 3, 6 and 10 deg, on the example and the tapered wing. That is 8 runs, about 2.5-3 h each, about 22 h of solver time.
   - Add 25 kn salt 18 C at 10 deg, as the cold corner at high angle.
   - Each run is registered before it starts, as the 10 deg and sweep rules were.
   - The queued Ruling 351 10 deg run (15 C salt, standard cell) runs inside this matrix. Its pass rule stays as registered, re-checked for the mesher change.
6. **Refusal becomes an envelope check.** With step 5 measured, the Owner replaces the Ruling 342/351 refusal on Studio `/solve`, the console, the Run area and `cfd-run` (the FR-135 call sites):
   - points inside the measured envelope run;
   - points outside it are refused and name the envelope;
   - `--beyond-checked-limit` keeps the override.
7. **Then the live five-speed sweep** (registered rule), and a full angle sweep (-4..10 deg) at 24.5 C fresh and 25 kn as the user-facing proof.

**Fallback if step 3 cannot reach about 1.0 um:** a y+-insensitive wall treatment for the wall-resolved branch. One example is Spalding's law on nut with the SA model, gated at p95 ≤ 2 instead of 1. It needs:
- a CFD-lens ruling;
- a paired comparison against a passing wall-resolved run, with the Cd difference shown inside the FR-086 band (6.8 %).
The Owner decides between the mesher route and this one after step 3.

**Rough cost (Inferred):** step 3 is one Opus track, about a day. Step 4 is a Sonnet track, about half a day. Step 5 is about 25 h of solver time. Step 6 is a Sonnet track. Cells rise to about 7.7 M at 1.0 um, from 6.3 M at 1.15 um, so each run gets about 20 % longer.

## Admission request after FR-160: x64's wing goal-seeking code (Ruling 355)

- `origin/gpu/wing-goal-seeking-p1-p2` was at dca55c4a on 2026-12-17 13:40 PST. It is 8 commits and 45 files (+6536/-36) ahead of
  main and contains main 7572d7c4. It implements ADR-0018's phases 1 and 2: Core.WingDesign, a clean-room catalog,
  MultiSectionRecipeSeeder, the WingStrategy assistant contract, and the `wing brief|strategize|goal-seek|explain` CLI.
- It was **not admitted** (Ruling 355): ADR-0018 is still "proposed".
- The order on resume:
  1. ADR-0018 goes to the Owner for a ruling. The request states what the user asked the x64 session for, in the user's own words if
     recorded.
  2. Four lens reads: AI-systems (eval harness), Security, Privacy, and Data & Persistence.
  3. The join ring and CI.
- Building it ahead of the ruling is recorded as the process class BUILD-ON-PROPOSED in `docs/lessons/defect-classes.md`. It is not
  a judgement of the work.

## The queue, in order

FR-160 (above) comes first. Items 1, 2 and 4 below are its steps 2 and 5; run them in FR-160's order.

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
- Controls still to build, from the 2026-12-17 defect classes:
  - BUILD-ON-PROPOSED: a gate that refuses code implementing a proposed ADR;
  - REGISTER-SHAPE-AT-PUSH: run `xmsg check` before each push on x64;
  - UNION-DRIVER-TEMPNAME: a self-test of the union merge driver under the interpreter `.git/config` names.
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
