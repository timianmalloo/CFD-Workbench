---
id: design-remote-heavy
title: "Design: builds, single checks and meshes away from the laptop"
type: design
status: in-review
owner: "@timianmalloo"
phase: "design, revision 2, after Rulings 480 and 481 and the first read of the Security lens; part A (GitHub) is built and tried on GitHub, and the Coordinator alone starts it until its blocks are read as closed; part B (Azure) is not built and is blocked by the Security lens until it says GO"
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

Authority: Rulings 477, 480 and 481, which widen Ruling 444 (D2); Rulings 451, 454 and 459; the human's approval of the plan and of one announcement a day, 2 January 2027 (Reported by the Coordinator); the first read of the Security lens.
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

**Of the join itself, about 5 of 27 minutes need this laptop** (Measured, joint 27, with one stop and a second start in it). `readiness-ring.sh --self-test` alone took 218 to 270 s in each of three joins, and the job `docs` of the same hosted run had already run it. Ruling 480 (D1) lets the join take such things by name; another track builds that.

## 2. Two roads, and the choice: both, GitHub first

| | A. GitHub | B. One Azure machine |
|---|---|---|
| For | every named check; x64, ARM64 and Linux | what GitHub cannot: uncommitted trees, answers under 3 minutes, scripts outside the allow-list, more than 16 GB |
| From asking to the answer | **186 s** for three small items on x64 and ARM64 together (Measured, the trial: start, setup, build and way back about 150 s, the checks 2 to 21 s) | under 1 min when on (**assume**), about 3 when off |
| Cost | nothing | at most $7 a day (see 4) |
| Limit | shared with the hosted runs of joins: 28 jobs began within 5 s, a third run beside them waited up to 523 s (Measured) | 8 cores |

**Does the suite pass on Linux?** Rule, written before the run: a check that is red on Linux and green on Windows is listed by name and goes to Windows only; when more than one in ten of a harness is red, that harness does not go to the Azure machine at all.

Measured at ac0312834 on GitHub (Ubuntu 24.04, x64): the whole solution builds in 56 s. **Core: 1,255 passed, 42 failed (3 %)** in 655 s, mostly because the store is admitted on Windows only (`DOC-UNSUPPORTED-PLATFORM`). So by the rule Core may go there, without those checks. **Analysis: 795 passed, 121 failed (13 % of 916)** before its time of 38 minutes was over, so its end is not known. Most say that the platform is not supported, or want a Windows drive path. By the rule Analysis does not go to the Azure machine. **Cli: not tried**; it matters for part B alone.

**So for an author Linux is the third choice:** ask it for single names, never for a whole harness, and read a red there beside the answer of x64. `--on linux` prints this with its numbers.

**A Windows machine in Azure: not now.** F8as_v7 costs $0.914 an hour with its licence against $0.546 (Read, public price list, West US 3); F16as_v7 $1.829 against $1.093. Our machine program, its two ends and its closed network are written for Linux. GitHub's Windows machines do the same for nothing. Reopens: a week in which more than 300 waited minutes remain that only Windows could take.

## 3. What goes there, how, and back

### A. GitHub (`tools/focus.py`, `.github/workflows/focus.yml`; built)

- **Asked:** `focus.py send --on x64,arm64 Core:Name_ Desktop:--studio-desktop:Name_ py:test_x build`. Each item must match one allow-list whole, here and again on the runner. The runner reads the request from a file in the commit; no text of it reaches a shell. The caller brings its own workflow file, so an older branch needs nothing merged.
- **Published:** the last commit's files as **one** commit on top of the `origin/main` of this moment: the tool fetches it first, and sends nothing when it cannot. So no message and no older version of a file goes public. The session logs are those of that `origin/main`; `.tmp-cfd` is ignored by git. Open changes are refused, or left out by name.
- **A branch that is behind main** is checked as it is: its own files, without what main has since then. The tool says by how many commits. Such an answer does not show that the branch works beside the new main; for that, merge main first. Merge it too when the reader refuses an old picture or an old line that main has changed since.
- **Never, by history:** a branch that holds the first private commit of one of three histories is refused under any name: the Azure tool, the first Azure and foil import specs, the measuring code of FR-037 (`NEVER_COMMITS`).
- **Never, by path:** a squash or a cherry-pick hides the history, and not the path. So files of the Azure tool, its client, its tests and notes, and of `fr037-pause` are refused while `origin/main` does not hold them (`NEVER_PATHS`). Both rules stand in `check-push-range.py`, so the pre-push hook of every worktree has them too. Tried on all local branches: the ten that hold such files or histories are refused, no other one.
- **The release file is logged:** each push that uses a line of `cfd-may-leave` is written to `cfd-may-leave.log` beside it (time, ref, commit). When that cannot be written, nothing goes.
- **Who judges:** only the copy in the primary checkout sends, and the tool and the workflow are published as the commit of the primary holds them; an open change there, or a copy that was only laid there, is refused. A branch is data: its own `focus.py` and its own reader never run here. The tool starts the reader itself and needs its clear yes; without it nothing goes, hook or no hook. A line of `push-range-allow.txt` counts only when `origin/main` holds it.
- **What stays open:** a private text that no rule knows would be public, and **stays so after the branch is deleted**: GitHub keeps the commit under its id. An author reads what the tool says it leaves out, and sends nothing that may not be read by everybody.
- **Rights:** the workflow may only read; the checkout keeps no credential; no secret is named in it.
- **Back:** lines and logs in `.tmp-cfd/focus/<mark>/<machine>/`, and one exit for the call:

| Exit | Means |
|---|---|
| 0 | every asked name has a check that passed, on every machine, and nothing that begins so was skipped |
| 1 | red: a check failed, an asked name has no passed check, a harness did not reach its end, every test of a Python suite was skipped, or the answer is not of this call |
| 2 | refused here, nothing was sent |
| 3 | no answer came: no run, or a run without its result |
| 4 | nothing is red, but the checks told as `skipped here: <name>` did not run there. Live and timed checks are always skipped there, so a whole harness ends with 4 |

- **The end of a harness is proven** by its closing line (`RESULT`, for the Desktop `SPLIT-PARTS`); Core also counts what its filter selected. The Cli harness had no such line and has one now, so a branch without it merges main before it asks for `Cli`.
- **A build and a Python suite are judged by their own closing words:** `0 Error(s)` and `OK`, each as the end of the log and with an exit of 0. A word FAIL before them decides nothing, since self-tests print planted ones; a compiler's `error XX1234` is red whatever follows.
- **The answer is bound:** workflow file, run, attempt, commit, mark of the call, request, branch and machine all have to fit. The laptop judges the logs again itself; when its word, the machine's word and the conclusion of the run differ, the answer is red.
- **Cleaning up:** a call writes down its branches and their commit before it pushes. A branch is deleted only when it has that name **and** stands at that commit; GitHub compares both in the same step. A name that is already there refuses the push. The commit holds the mark of its call, so no two calls share one. After a hard kill the next `send`, or `focus.py tidy`, deletes what the killed call left; a call that still runs holds a lock on its record and is left alone. When the mark, the names and the commit of a record are not of one call, nothing is asked of GitHub: the record is named and left. A commit that git has pruned here is no hindrance: its id in the record is compared with the id on GitHub. Branches of another computer are named and not touched. A run still going is cancelled.
- **A hang:** 38 minutes for all items, 45 for the job. A harness that is stopped is red; a run without its result is exit 3.

### B. Azure (not built)

- **No open port, no SSH, no run-command.** The machine pulls, as our solve does: the laptop puts a packed step into the storage with the person's sign-in; the machine sees it by its own identity over the private endpoint, every 3 s, and puts the answer back. It has no other way out.
- **The tree:** tracked and new files under `src`, `tests`, `tools`, `cases` and the root build files, uncommitted ones too (33 MB unpacked for these folders with `docs/examples`, Measured), as a commit without history; later only what changed. The same refusal of the private history and the same reader of `check-push-range.py` come first. Left out always: `.tmp-cfd`, `.agents`, `.claude`, `*.env`, `bin`, `obj`.
- **On the machine:** no key of a model provider, no GitHub sign-in, no repository address. SDK, packages and OpenFOAM come as a bundle with a hash, since the machine reaches no package source.
- **One user for each author,** with a folder that no other user can open, so builds stay warm and no step reads or changes the tree of another. SDK and packages can be read by all and written by root alone. After a step every process of its user is ended.
- **Only root has the storage's identity.** The firewall closes the address that gives it to every other user, as `machine.py` does today. A step reaches no network.
- **Logs are untrusted.** A step writes what it likes. Its exit comes from root's own wrapper, never from its text. Logs are cut at a size, lose control characters, and are neither run nor obeyed by whoever reads them.
- **A step:** run as a user without rights, in a service of its own with a share of cores and a time limit (40 minutes, ours; the longest step took 38). Four at once. The answer holds the step's number, its exit and the hash of its log. `heavy.sh` returns that exit. No answer, a wrong number or a stopped step is exit 75 or 124, never 0.

## 4. Money and ends of the Azure machine

- **Size:** F8as_v7, $0.546 an hour; with disk, address and endpoint $0.586 (Read; the three from our one-machine note).
- **A job is one run of the machine, from its start to its end,** not each step. Highest cost **$0.95**: its clock ends it at 75 minutes, Azure's own stop asks from minute 85 every 5 minutes, and 95 minutes are counted, with 2 cents of transfer.
- **On** with the first step that needs it. **Off** after 15 minutes with no step running or waiting (ours). By the log, 10 minutes would mean 7.4 h a day on and 15 minutes 7.7 h, each in 3 stretches.
- **Idle means deallocated:** no cores are billed. Disk, address and endpoint still cost **$0.04 an hour, $0.95 a day**, until the group is deleted. So the group lives one day at most, and overnight nothing stands. The gain of keeping it for the day is a warm build and a start without setup.
- **Two independent ends, as in `machine.py`:** the clock inside asks Azure to deallocate; a Logic App in Azure asks the same. The tool on the laptop is a third.
- **A new end at each start.** Today `machine.py` gets its end once, at its first boot, so a machine that is started again would have an old one. Here: (1) The tool sets Azure's stop for the new end and reads it back. (2) It lays down an order with a number, the mark and the end, then starts the machine. (3) At every boot the clock begins with an end of 10 minutes. It takes an order only with our mark, a higher number than the last one and an end within 80 minutes, and writes back what it took. (4) No step is given before both ends are read back as the same. Without an order the machine is off after 10 minutes. Red first: an old order, one of another machine, none, a clock that does not run.
- **Steps and solves are two kinds of group,** by name (`cfdw-steps-`, `cfdw-proof-`) **and** by mark; a group whose name and mark differ is touched by nobody and is reported. Each with a negative test while both stand: the solve's tool neither counts, ends nor fetches a steps group; the steps' tool touches no solve; `off` ends the named kind alone; `wipe` deletes the **one group that is named** to it, and refuses a solve's group when it is asked for steps.
- **Cap of a day: $7, ours.** Reason: the 7.4 hours of today's log would have been six jobs of 75 minutes ($5.70), and the standing things cost $0.95. A day like today: about $5. Highest for January from the 3rd on: 29 days, $203, inside the 1,000 dollars; the stop at 900 stands.
- **How the tool holds it.** Before a start it takes a lock file, adds the **highest** cost of the job to all that the day has started, and refuses above the cap. Then it writes the line, flushes it to the disk, lets the lock go, and only then asks Azure.
  - A job without an end line counts in full, so a crash frees nothing. A finished job is counted down only to the minutes that the watch saw.
  - The file only grows, and lies outside the repository. Refused: a line that cannot be read, a clock behind the last line, and a **missing file while any steps group stands**, of whatever day.
  - Two callers: one holds the lock, the other waits, then reads the new sum. A lock whose process has ended is taken over by rename, as in `heavy.sh`.
- **The group goes at 22:30 laptop time.** The last job starts by 20:30. The tool deletes nothing. The watch wipes, started by the Coordinator, who looks. Conditions after Ruling 459: every step has its answer here or is written down as lost; only things of recorded requests stand; the machine is deallocated in two looks.
- **An evening without a Coordinator.** The machine goes off by its two ends, and nobody needs to act. The group stands at 4 cents an hour: 30 cents by the next morning, $0.95 for a whole day. No new job starts while the group of an earlier day stands. The next Coordinator wipes it first; the human can delete it at any time.
- **Question to the Security lens: may Azure itself delete such a group?** Proposed: yes, for steps groups alone, at 23:00. An identity of its own, with the right to delete on that one group and nowhere else; it asks only while the group's tag says that no answer is waiting. What could be lost is the answer of a step, and a step can be run again. Against it: a second thing that deletes, after Ruling 459 left one. Without a yes, the line above holds.
- **The announcement of the day,** before its first start: "Today one Azure machine helps with checks. I start at most $7 of work; that limit bounds what I start, not a failure. It goes off by itself by 22:00 laptop time, 02:00 yours. If every switch-off failed, it would cost $14 a day until somebody stops it. You need not stay up: in the morning you find one line here."
- **What the human sees in the morning** (22:30 on the laptop is 02:30 for them), one of two lines. "Yesterday's Azure machine: off at 21:40, $4.90, everything is deleted." Or: "It is off since 21:40, $4.90. Its group still stands and costs 4 cents an hour; I delete it when I start. If you want it gone now: portal, Resource groups, the one that begins with `cfdw-steps-`, Delete." When nobody saw it go off, the line begins with that, and with: "first open its machine and press Stop". The line is also in the ledger.
- **If all ends fail:** $14 a day, until somebody acts. The cap does not bound that.
- A job above one dollar (a large mesh, a whole wing) is not in this cap. It is announced by itself, as now.

## 5. What changes for an author

- **Now:** nothing must change. While a join holds the laptop, or for a check of some minutes: commit, then in the worktree `py -3.15 D:/Projects/CFD-Workbench/tools/focus.py send ...`. Until the Security lens has read its blocks as closed, the Coordinator alone starts it.
- **With B:** `heavy.sh` chooses. The laptop when it can start now; else the Azure machine, when the step may go there. Its first line and its log say where. `--here` forces the laptop; a step with `--desktop` or a timed check never leaves it.
- **Every answer says what it does not show.** x64 and ARM64 of GitHub are Windows; timed checks are skipped there. Linux x64 shows neither Windows, nor ARM64, nor the Desktop, nor a pinned hash of another processor.
- **For a join none of it counts** (Ruling 477, D3, part 5). The hosted run of the exact merge decides, until a ruling says otherwise.

## 6. Meshes and checkMesh

- **GitHub first.** OpenFOAM v2512 installs there with its key checked, and two runs of `m4-mesher-trial.yml` were green in 11 and 14 minutes (Measured); that job may last 340. Four cores and 16 GB (**assume**, from memory; the log of each run prints the processors and the free disk). For a mesh, minutes of start do not matter.
- **Azure when it does not fit:** more than about 14 GB, or a result over the artifact limits. F8as_v7 has 32 GB (**assume**; the tool reads it from Azure before the first start). Above that it is a job of its own size, priced and announced singly.
- The allow-list gets `mesh:<case>` with names of cases in the repository, never a command. It is the second slice of A, after the first has joined.

## 7. The first slice

**Part A, free.** Built: the caller, the workflow, `tests/test_focus.py`, and the two refusals in `check-push-range.py`. Gain, Inferred from the log with the measured 150 s around the checks and checks at 1.5 times the laptop's time (**assume**): 35 to 44 of 529 steps are better off there, and their authors get back **750 to 960 minutes of the 1,720**. All of them met a join or a solve. Steps that wait less gain nothing, and should stay.

The trial of 2 January: x64 and ARM64 green in 186 s with Core, Desktop and Python checks; the Linux answer stands in 2.

**Then Part B,** only when `heavy/focus.tsv` and `heavy/log.tsv` of one working day, with part A and the shorter joins at work, show more than 300 waited minutes that remain (ours, agreed in Ruling 481; the human's word builds it at once). By today's log B would take some 600 more, at about $5 a day. Before it is built: the GO of the Security lens on this page; the ends, the two kinds of group and the cap against the stand-in, each fault red first; then one attended trial of one job, $0.95.

## 8. Ruled, and still open

- **Ruled** (480, 481): authors may send after the word of the Security lens; one group for a day; $7 a day; off and wiped by 22:30; a steps group beside a solve; the gate of 300 minutes.
- **Open, Security:** whether the mend of the four points of the second reader (2 January: false greens, the binding, the cleaning, the parent) stands; GO or not on B; whether Azure itself may delete a steps group (4).
- **Open, the Coordinator: the hook now refuses the Azure tool's files on every push.** Three branches on GitHub (`rehearsal/az-machine-*`) hold such files already. A wanted rehearsal of them, or the join of that branch, needs a decision: for one ref a line with its full name in `<git common dir>/cfd-may-leave`; for good the join itself takes the paths out of `NEVER_PATHS`.
