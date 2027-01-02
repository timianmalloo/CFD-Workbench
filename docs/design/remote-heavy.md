---
id: design-remote-heavy
title: "Design: builds, single checks and meshes away from the laptop"
type: design
status: in-review
owner: "@timianmalloo"
phase: "design, revision 1, for the Owner and the Security lens; part A (GitHub) is built on the human's word of 2027-01-02 and not yet tried on GitHub, part B (Azure) is not built"
tags: [ci, github-actions, azure, cost, coordination, test-efficiency]
links:
  - { to: rulings, rel: depends-on }
  - { to: defect-classes, rel: relates-to }
review-by: "2027-02-15"
summary: >-
  Single checks of an author's track run on GitHub's free machines: tools/focus.py publishes one commit, a workflow runs what an
  allow-list names, and the PASS and FAIL lines come back. One Azure machine, on only while steps come, is the second place for what
  GitHub cannot do quickly or at all. Timed checks and the real GPU stay on the laptop. No such result counts for a join.
---

# Design: builds, single checks and meshes away from the laptop

Authority: Ruling 477 (D2, D3), which widens Ruling 444 (D2); Rulings 451, 454 and 459; the human's approval of the plan and of one announcement a day, 2 January 2027 (Reported by the Coordinator).
Labels: **Measured** = read from a log or a run on 2 January 2027; **Read** = a public price or page of today; **Inferred** = reckoned from those; **assume** = not shown, with what settles it. "Ours" = a number we chose.

## 1. What waits, and what can leave

Measured, `heavy/log.tsv`, 08:00 to 15:21 UTC (7.4 h), by the words of each command, so the kinds are rough:

| Kind of step | Steps | Waited, min | Ran, min | Longest | Place |
|---|---|---|---|---|---|
| Harness, whole or a mode | 104 | 400 | 208 | 23 | GitHub |
| Scripts of an author (mostly checks and searches) | 106 | 298 | 264 | 38 | GitHub when they are named checks; else Azure |
| Single checks of Core, Analysis, Cli | 88 | 161 | 103 | 10 | GitHub |
| Desktop checks | 62 | 298 | 43 | 9 | GitHub (Windows, its own screen) |
| Python | 26 | 105 | 55 | 6 | GitHub for `tests/test_*.py` |
| Builds alone | 124 | 429 | 16 | 0.5 | the laptop: 8 s each, and the author needs the output here |
| Meshes, WSL | 24 | 32 | 18 | 3 | see 6 |
| **All** | **534** | **1,722** | **707** | 38 | |

- **Few steps wait, and those wait long.** The median wait is 11 s. 47 steps waited over ten minutes and hold 1,448 of the 1,722 minutes.
- **The joins hold, not the load.** 1,131 waited minutes fell in minutes when no step ran at all. With no wait, more than four steps would have been asked for at once in only 3 % of the time.

**Stays on the laptop:** the 13 checks that `tools/laptop-checks.sh` ran at joint 28 (wall-clock budgets and the real GPU, 86 s), the readiness ring (182 s), every solve's own timing, and an author's small steps while nothing holds.

**Of the join itself, about 5 of 27 minutes need this laptop** (Measured, joint 27: 27 minutes from its merge to its end, one stop and a second start in it). The rest are document checks, gates and self-tests. `readiness-ring.sh --self-test` alone took 218 to 270 s in each of three joins, and the job `docs` of the same hosted run has already run it. **A finding, not in this work:** let the join accept what the hosted run of the exact merge has shown. It may free more than any machine; it needs a ruling of its own.

## 2. Two roads, and the choice: both, GitHub first

| | A. GitHub | B. One Azure machine |
|---|---|---|
| For | every named check; x64, ARM64 and Linux | what GitHub cannot: uncommitted trees, answers under 3 minutes, scripts outside the allow-list, more than 16 GB |
| From asking to the first check | about 2 min on the runner (Measured: 15 s setup, 64 to 87 s build), 3 to 4 with push and looks (**assume**; the trial shows it) | under 1 min when on (**assume**), about 3 when off |
| Cost | nothing | at most $7 a day (see 4) |
| Limit | shared with the hosted runs of joins: 28 jobs began within 5 s, a third run beside them waited up to 523 s (Measured) | 8 cores |

**Does the suite pass on Linux?** Not known. The code says that parts cannot: the project store is admitted on Windows only (`ProjectStore.PlatformAdmitted`), and the solver substrate refuses elsewhere. `focus.py --on linux` answers it for nothing (see 7). Rule, written before the run: a check that is red on Linux and green on Windows at the same commit is listed by name, and goes to Windows only. If more than one in ten of Core, Analysis or Cli is red there, that harness does not go to the Azure machine at all.

**A Windows machine in Azure: not now.** F8as_v7 costs $0.914 an hour with its licence against $0.546 (Read, public price list, West US 3); F16as_v7 $1.829 against $1.093. Our machine program, its two ends and its closed network are written for Linux. GitHub's Windows machines do the same for nothing. Reopens: a week in which more than 300 waited minutes remain that only Windows could take.

## 3. What goes there, how, and back

### A. GitHub (`tools/focus.py`, `.github/workflows/focus.yml`; built)

- **Asked:** `focus.py send --on x64,arm64 Core:Name_ Desktop:--studio-desktop:Name_ py:test_x build`. Each item must match one allow-list whole, here and again on the runner. The runner reads the request from a file in the commit; no text of it reaches a shell. The caller brings its own workflow file, so an older branch needs nothing merged.
- **Published:** the last commit's files as **one** commit on top of `origin/main`. So no message and no older version of a file goes public. The session logs stay as `origin/main` has them; `.tmp-cfd` is ignored by git. Open changes are refused, or left out by name.
- **Never:** a branch that holds the first commit of the private Azure history is refused, under any branch name. The pre-push hook then reads the commit for names, keys, homes and new pictures. A file that holds something private which neither knows would be public, and **stays so after the branch is deleted**: GitHub keeps the commit under its id.
- **Rights:** the workflow may only read; the checkout keeps no credential; no secret is named in it.
- **Back:** lines and logs in `.tmp-cfd/focus/<mark>/<machine>/`. Green needs a check that **passed** for each asked name; a skipped or missing one is red. The answer is believed only for this commit and this request. Every branch is deleted at the end, a run still going is cancelled. A branch that could not be deleted is named.
- **A hang:** 38 minutes for all items, 45 for the job. No answer is exit 3, never green.

### B. Azure (not built)

- **No open port, no SSH, no run-command.** The machine pulls, as our solve does: the laptop puts a packed step into the storage with the person's sign-in; the machine sees it by its own identity over the private endpoint, every 3 s, and puts the answer back. It has no other way out.
- **The tree:** tracked and new files under `src`, `tests`, `tools`, `cases` and the root build files, uncommitted ones too (33 MB unpacked for these folders with `docs/examples`, Measured), as a commit without history; later only what changed. The same refusal of the private history and the same reader of `check-push-range.py` come first. Left out always: `.tmp-cfd`, `.agents`, `.claude`, `*.env`, `bin`, `obj`.
- **On the machine:** no key of a model provider, no GitHub sign-in, no repository address. SDK, packages and OpenFOAM come as a bundle with a hash, since the machine reaches no package source. Each author has a folder of their own, so builds stay warm.
- **A step:** run as a user without rights, in a service of its own with a share of cores and a time limit (40 minutes, ours; the longest step took 38). Four at once. The answer holds the step's number, its exit and the hash of its log. `heavy.sh` returns that exit. No answer, a wrong number or a stopped step is exit 75 or 124, never 0.

## 4. Money and ends of the Azure machine

- **Size:** F8as_v7, $0.546 an hour; with disk, address and endpoint $0.586 (Read; the three from our one-machine note).
- **A job is one run of the machine, from its start to its end,** not each step. Highest cost **$0.95**: its clock ends it at 75 minutes, Azure's own stop asks from minute 85 every 5 minutes, and 95 minutes are counted, with 2 cents of transfer.
- **On** with the first step that needs it. **Off** after 15 minutes with no step running or waiting (ours). By the log, 10 minutes would mean 7.4 h a day on and 15 minutes 7.7 h, each in 3 stretches.
- **Idle means deallocated:** no cores are billed. Disk, address and endpoint still cost **$0.04 an hour, $0.95 a day**, until the group is deleted. So the group lives one day at most, and overnight nothing stands. The gain of keeping it for the day is a warm build and a start without setup.
- **Two independent ends, as in `machine.py`:** the clock inside asks Azure to deallocate; a Logic App in Azure asks the same, set before each start. The tool on the laptop is a third.
- **Cap of a day: $7, ours.** Reason: the 7.4 hours of today's log would have been six jobs of 75 minutes ($5.70), and the standing things cost $0.95. A day like today: about $5. Highest for January from the 3rd on: 29 days, $203, inside the 1,000 dollars; the stop at 900 stands.
- **How the tool holds it.** Before a start it takes a lock file, adds the **highest** cost of the job to all that the day has started, and refuses above the cap. Then it writes the line, flushes it to the disk, lets the lock go, and only then asks Azure.
  - A job without an end line counts in full, so a crash frees nothing. A finished job is counted down only to the minutes that the watch saw.
  - The file only grows, and lies outside the repository. A line that cannot be read, a missing file on a day with a group, or a clock behind the last line: refused.
  - Two callers: one holds the lock, the other waits, then reads the new sum. A lock whose process has ended is taken over by rename, as in `heavy.sh`.
- **The group goes at 22:30 laptop time.** The last job starts by 20:30. The tool deletes nothing. The watch wipes the group, started by the Coordinator, who looks. Conditions after Ruling 459: every step has its answer here or is written down as lost; only things of recorded requests stand; the machine is deallocated in two looks.
- **The announcement of the day,** before its first start: "Today one Azure machine helps with checks, at most $7. All is off by 22:30 and its group is deleted. If I do not say so by 23:00: in the portal, Resource groups, the one that begins with `cfdw-steps-`: stop its machine, then delete the group." In the evening one line with the sum, also in the ledger.
- **If all ends fail:** $14 a day, until somebody acts.
- A job above one dollar (a large mesh, a whole wing) is not in this cap. It is announced by itself, as now.

## 5. What changes for an author

- **Now:** nothing must change. While a join holds the laptop, or for a check of some minutes, `py -3.15 tools/focus.py send ...` after a commit.
- **With B:** `heavy.sh` chooses. The laptop when it can start now; else the Azure machine, when the step may go there. Its first line and its log say where. `--here` forces the laptop; a step with `--desktop` or a timed check never leaves it.
- **Every answer says what it does not show.** x64 and ARM64 of GitHub are Windows; timed checks are skipped there. Linux x64 shows neither Windows, nor ARM64, nor the Desktop, nor a pinned hash of another processor.
- **For a join none of it counts** (Ruling 477, D3, part 5). The hosted run of the exact merge decides, until a ruling says otherwise.

## 6. Meshes and checkMesh

- **GitHub first.** OpenFOAM v2512 installs there with its key checked, and two runs of `m4-mesher-trial.yml` were green in 11 and 14 minutes (Measured); that job may last 340. Four cores and 16 GB (**assume**, from memory; the log of each run prints the processors and the free disk). For a mesh, minutes of start do not matter.
- **Azure when it does not fit:** more than about 14 GB, or a result over the artifact limits. F8as_v7 has 32 GB (**assume**; the tool reads it from Azure before the first start). Above that it is a job of its own size, priced and announced singly.
- The allow-list gets `mesh:<case>` with names of cases in the repository, never a command. It is the second slice of A.

## 7. The first slice

**Part A, free, today.** Built: the caller, the workflow, `tests/test_focus.py`. Gain, Inferred from the log with 4 minutes of start and checks at 1.5 times the laptop's time: 30 to 37 of 528 steps are better off there, and their authors get back **700 to 900 minutes of the 1,720**. All of them are steps that met a join or a solve. Steps that wait less gain nothing, and should stay.
Trial, from a clean head, by the Coordinator:

1. `focus.py send --on x64,arm64 Core:Studio_Narrative Desktop:--studio-desktop:StudioDesktop_CommandTable_ py:test_focus`
2. `focus.py send --on linux build Core`, then the same with `Analysis`, then with `Cli`: the answer about Linux.

**Then Part B,** only when `heavy/focus.tsv` and `heavy/log.tsv` of a working day show more than 300 waited minutes that A did not take (ours). By the same reckoning B would take some 600 more, at about $5 a day. Order: read by the Owner and the Security lens; the ends and the cap against the stand-in, each fault red first; one attended trial of one job, $0.95.

## 8. For the Owner and the Security lens

1. **One group for one day** instead of one for each job (4). Ruling 477 says that a machine is made for a job. Recommended: yes, since nothing stands overnight. No means a setup for each job, some minutes each, and no warm build.
2. **The cap of $7 and the stop at 22:30** (4).
3. **A group of steps beside a solve.** Today the tool refuses a start while another group stands. Recommended: a name and mark of its own, `cfdw-steps-`, which the watch learns; 8 and 16 cores fit in the 32.
4. **An author's own push through `focus.py`** (3A). Recommended: yes, since the script sends one checked commit and nothing else. Until then the Coordinator starts it.
5. **The self-tests of a join** that its hosted run has shown already (1): a ruling of its own.
