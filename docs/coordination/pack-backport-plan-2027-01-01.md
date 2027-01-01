---
id: coordination-pack-backport-2027-01-01
title: "Plan: give our pack fixes back to ai-forward"
type: doc
status: proposed
owner: "@timianmalloo"
tags: [ai-forward-pack, backport, upstream, hooks, rulings, join]
links:
  - { to: coordination-harness-evals-2027-01-01, rel: relates-to }
  - { to: coordination-continuation-2027-01-01, rel: relates-to }
review-by: "2027-02-01"
summary: >-
  The pack here moved from revision 120 to 125 with one conflict, resolved by keeping both sides. Nine fixes of ours are
  ready on a branch as revision 126, one larger one is not upstream yet, and two small ones can be made general.
review-suggested: []
---

# Plan: give our pack fixes back to ai-forward

1 January 2027. Pack source `73d7697` (revision 125). This repository before the update: revision 120.

## Result first

| What | State |
|---|---|
| **Update here** | Revision 120 to 125. 395 files unchanged, 40 updated, 26 with our local changes carried over, 10 new, 1 conflict. The pack's health check shows 0 failures |
| **Ready to give back** | Nine fixes on the branch `cfd-workbench/tool-improvements`, numbered revision 126. Not pushed |
| **Not upstream yet** | The rulings register in volumes, the largest change we made |
| **Should be made general** | Two notes that our join writes into its record |
| **Stays here** | The seven hydrofoil experts and their text |
| **Your part** | Say yes to pushing the branch and opening the pull request |

## What the update changed here

- **New skill:** `/harness-evals`, live checks that each coding tool still obeys the pack's guards.
- **New guard:** `shell-shape-guard.py` refuses heredocs and a pipe in front of a commit, on every tool. It was taken from our own `tools/hooks/no-heredoc.py`.
- **Two sessions can no longer both hold one lease.** Every checkout that shares the coordination record must be on the same version, so old worktrees should go or be refreshed.
- `AGENTS.md` **is a third shorter:** 21,358 bytes. The limit is 22,000, because Antigravity cuts the file at about 23,600. **Only 642 bytes are free** for our own text.
- **Optional:** a join can demand that author and reviewer are different models for named paths (`load_bearing` in `join.json`). Not switched on.

**The conflict.** Both sides had added to `conductor-join.py` at the same two places. Both are kept: our record of the hosted run and the timed checks, and the pack's model check. The script's own self-test passes.

## The fixes, one by one

### A. Ready: revision 126

Local commits on `D:\Projects\ai-forward-tool-improvements`, one commit behind the pack's main.

| Commit | What it gives |
|---|---|
| `bea93dd` | A document of up to 4 MiB is read (was 1 MiB) |
| `a172020` | A warning before a document reaches that limit |
| `831c150` | 250 HTML pages (was 100) |
| `a644623` | A review flag keeps its line and takes any text |
| `deab2f8` | The renderer never overwrites an HTML page that it did not write |
| `c289d70` | The export button of the dream page works |
| `b43bc4b` | The merge driver leaves ledger rows without an id alone |
| `5617e4a` | Worktree cleanup copes with junctions inside the tree |
| `de5f6bb` | Ruling numbers from 1000 are read |

**Proof so far:** 17 test files pass on both sides. **Missing:** 37 test files have not run on the branch as it stands, the browser test of the Docs Explorer has not run, and 11 live-tool receipts are out of date.

### B. Not upstream yet

| Fix | Size | Why it belongs upstream | Needs |
|---|---|---|---|
| **Rulings register in volumes:** `coord_rulings.py` (new), `coord-decide.py`, `verify-ruling-citations.py`, and a sentence each in `agent-coordination.md`, `execute-with-coordination` and its `agy-swarm.md`, `prepare-for-coordination` | 801 new lines, 264 changed | Any project with a long decision log meets the same limit. Without it each pack update must merge these files again | Its tests moved to the pack's test folder; a check that a project with one register file sees no change |
| **Evidence in the join record:** the hosted run's id and the timed figures | 31 lines | Every project has its own evidence. The pack needs one general place for it | A key in `join.json`, for example `audit_notes`, that lists files to quote. Then our copy has no local change |
| **The record of a repeated join** | on `8w/gv-r3k-repeat`, unfinished | A red first attempt must stay in the record | Finish it here first. Three small gaps are open |

### C. Offer as ideas, no code yet

Five lessons are written in the draft pull request: a check that no run reaches; a proof that reads the same short list as the run; a green result of another commit; step limits that add up to more than the job's; a decision that turns a gate red before its change exists.

Three tools of ours may be useful to others: the privacy check of every commit in a push (`check-push-range.py`), the machine slots for heavy steps (`heavy.sh`), and the message log between two computers (`xmsg.py`). Each needs a decision before work starts.

### D. Stays here

The hydrofoil experts in `collaborative-personas.md`, `persona-audit.md` and `persona-cards.md`. They are about this product. The update carries them over without help.

## Steps

| # | Step | Who | Done when |
|---|---|---|---|
| 1 | Push `cfd-workbench/tool-improvements` and open the pull request with the prepared text | **You say yes**, then an agent | The pull request is open |
| 2 | Run the 37 missing test files and the browser test; let the pack's three required checks run | agent, pack CI | All green, or each red has a cause |
| 3 | Run `/harness-evals` in ai-forward on the branch | agent, uses your quotas | Receipts current, no fail |
| 4 | Merge as revision 126 | **you** | `INSTALL.md` on main says 126 |
| 5 | Build B1 and B2 in ai-forward as revision 127, tests first | agent | Both merged; a one-file register behaves as before |
| 6 | `/updatepack` here, then drop the local copies | agent | The plan shows `KEEP` or `MERGE` only for the three persona files |
| 7 | After `8w/gv-r3k-repeat` has joined here: bring the repeat record upstream as revision 128 | agent | Same |

Steps 1 to 4 can run beside the product work. They touch no file of this repository.

## Small follow-ups here

1. **Remove our own hook** `tools/hooks/no-heredoc.py` and its entry in `.claude/settings.json`. The new pack guard does the same on every tool, so Claude Code now runs both. This changes settings, so it needs your word. `tools/check-docs.py` names the file and must change with it.
2. **The write guard is missing** in `.claude/settings.json`: the pack has a hook that refuses a write to a file another session holds. Also your decision.
3. `AGENTS.md` **has 642 bytes left.** The next addition to our own part needs a shorter text first.
4. **One unfinished branch changes a pack file:** `8w/gv-r3k-repeat` changes `conductor-join.py`, which this update changed too. Merge main into it before its next test run.
