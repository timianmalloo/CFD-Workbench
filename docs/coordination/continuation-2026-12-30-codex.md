---
id: coordination-continuation-2026-12-30-codex
title: "Continuation for Codex - the eight-waves run, handed over on 2026-12-30"
type: plan
status: active
owner: "@owner"
phase: "coordination - handoff from Claude Code to Codex"
tags: [coordination, continuation, codex, handoff, eight-waves]
links:
  - { to: coordination-continuation-2026-12-29, rel: supersedes }
  - { to: coordination-eight-waves-rev3, rel: depends-on }
  - { to: rulings, rel: depends-on }
  - { to: proof-codex-sandbox-shell, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  What a Codex session needs to take over the eight-waves run: the state of main and of the five open branches,
  the order of the work, how a join is made, the directions of the human, what only the human may do, and the
  questions that the change of harness opens.
---

# Continuation for Codex (2026-12-30)

**After the handoff, December 30.** The human chose [read-only evidence for independent reviews](../notes/council-independent-review.html). No Grok installation or login in WSL is needed for this approach. The earlier state and Ruling 410 restriction remain recorded below. [Forensic review rev4](../reviews/forensic-review-rev4.html) uses FR-317 through FR-320. Start the next new row at FR-321 after checking all backlogs.

The human's words: "start winding down this session / create a continuation file i can hand off to codex / since fable
limit has been reached i will use codex and astra for the next few days to drive the work".

Labels: **Verified** was observed by the session that wrote this. **Reported** is an agent's receipt that this session did
not repeat. **Inferred** is reasoning.

## 1. Start here

1. Read `AGENTS.md`, then `docs/ai-forward-pack/codex.md`, then this file. `AGENTS.md` has 30,685 bytes. Codex reads
   32 KiB of project instructions by default, so it fits, with little room.
2. Two places hold the work:
   - **the repository**: the plan `docs/coordination/eight-waves-rev3.md` and the rulings `docs/notes/rulings.md` (the last is 411);
   - **the handoff folder** `D:\Projects\CFD-Workbench-handoff`, called `H` below. It holds the contracts, receipts, reads,
     ruling texts and join scripts. **It is not in git and must not be:** some files name the Windows account, and this
     repository is public.
3. Check the state before you trust section 2:

```
git fetch origin main
git log --oneline -5
py -3.15 tools/check-main-ci.py
git worktree list
py -3.15 docs/ai-forward-pack/scripts/coord-core.py leader who
py -3.15 tools/xmsg.py unread --as arm64 --mark
```

4. Answer the three questions of section 3 with the human before the first join.

## 2. State

**`main`:** see section 9 for the head at the close. Joined and pushed on 2026-12-30: MS r2, GE r1, ST r1b, CN r2 and
GV r3e. The last ring passed on the merged tree: Core 1330, Desktop 1494, Analysis 679, Cli 130, 0 failed (Verified).

**No round is running.** Five branches are open. Each has a worktree `D:/Projects/CFD-Workbench-<branch with / as ->`.

| Branch | Head | What it does | State | Next step |
|---|---|---|---|---|
| `8w/rl-r1c-awake-check` | `33bbe3d9` | The display-request check proves our own release. The old check turned CI red on a correct build | Built, gates green (Reported). The read of record passes it with one small must-fix (section 9) | **Fix that line, then join it first.** Text ready: `H/join-text-rl-r1c.txt` |
| `8w/st-r2f-brief-water` | `936e38a5` | The brief's water reaches the Studio's computation | **Blocked by the reader of record:** "22,5 °C" is computed as 5 °C, and minus 5 °C as 5 °C, and both are shown as stated. The two hydrodynamics lenses clear, with two must-fix | One fix round. The final list is at the end of `H/findings/st-r2f-reads.md`; then the reader and both lenses again |
| `8w/op-r2a-frozen-thickness` | `99dccaa0` | The optimizer returns no wing softer than its start | **Blocked by a veto.** The fix round is not started | The list and the exact words are at the end of `H/findings/op-r2a-reads.md` |
| `8w/ms-r2b-determinant-effect` | `a43eb773` | What the low-quality mesh cells mean for drag. Ends with no solve (Ruling 411 D4) | The must-fix of the CFD lens is in. Core 0 failed, docs and verify gates green at this head (Reported) | Run Analysis and Cli at this head. Then the CFD lens on the change, a reader of record, the join. `H/findings/ms-r2b-reads.md` |
| `8w/gv-r3f-rows-409` | `457596b2` | Join tools, then the backlog rows of Rulings 409 and 410 | Items 2 and 3 of section 1 done. Items 1, 4, 5 and all rows not started | `H/findings/gv-r3f-receipt.md`. Check all backlogs for the next number. Rev4 has used FR-317 through FR-320. The assigned rows still go into `forensic-review-rev3.md` |

**The false sentence that blocks OP r2a:** the result says that a softer design "is not returned". It also says so for a
result saved before the gate, where a wing 4.37 % softer was returned.

`8w/xs-r2-azure-and-foil-import-specs` stays local for ever: its history holds text that must not be published (Ruling 392).
`review/council-intent-1230` in `D:/Projects/CFD-Workbench-codex-intent` is not of this run and was not touched.

## 3. Three questions that this change opens

Nothing below is decided. Each has a fallback that is safe to use until the human answers.

| # | Question | Why it is open | Fallback |
|---|---|---|---|
| 1 | **Who holds the Owner seat, who writes, who reads?** | Rulings 388 and 394 made Codex a reader only, and Ruling 411 names Claude models as readers. The human's new direction puts Codex in the lead. The older rule of the human is "a different claude model plus the named reviewers" | Record the answer as the next ruling before the first join. The author never clears its own work, and the reader is another model. Proposal: `gpt-6.3-astra` leads and writes, `gpt-6.2-sol` reads, and Claude Sonnet or Opus runs the lenses that hold a veto |
| 2 | **Do four rounds still wait for Fable?** CN r3b, CN r2b, RL r2, ST r3 | Ruling 411 holds their joins until Fable has read them, because author, Coordinator and Owner were one model. They change stored records, or what is sent to a provider | They are built and read, and wait at the join. The Fable limit is reported to reset on 2026-12-31 at 14:00 Pacific |
| 3 | **Which sandbox does Codex use to write?** | `~/.codex/config.toml` names `danger-full-access` with approval `never`, and `unelevated` for Windows (Verified). Under the `unelevated` sandbox Git Bash does not start (`docs/proof/codex-sandbox-shell`), and the gates of this repository are Bash scripts | The human's own Codex session runs as the human configured it. A Codex process that an agent starts names its sandbox: `-s read-only` or `-s workspace-write`. Not tested: the `elevated` sandbox, and Codex in WSL |

## 4. The order of the work

Two builders at most, one holder for each file. The full reasons are in `H/contracts/r19/dispatch-order-4.md`.

| # | Round | Contract, in reading order (`H/contracts/`) | Waits on |
|---|---|---|---|
| 1 | One small fix, then join RL r1c | `r18/rl-r1c-awake-check.md` | green CI |
| 2 | Fix and join ST r2f, OP r2a, MS r2b | the lists of section 2 | their reads |
| 3 | **CN r3b: the tapered wing with round tips** | `r16/cn-r3b.md`, `r17/cn-r3b-addendum.md`, `r18/cn-r3b-and-r3e-addenda.md` part A, `r19/cn-r3b-start.md` | ST r2f on `main` before its commit 8 |
| 4 | ST r1c: the Live GPU preview shows only what it computes | `r17/st-r1c.md`, `r18/st-r1c-addendum.md` | nothing |
| 5 | RL r2: start record, honest harvest, resume | `r11/rl-r2.md`, `r12/rl-r2-addendum.md`, `r13/rl-r2-addendum2.md` | RL r1c and MS r2b joined |
| 6 | ST r2b: thicken or thin a section, camber lines | `r8/st-r2b.md`, `r10/st-r2b-addendum2.md`, `r12/st-r2b-addendum3.md` | a UX read of its spec delta |
| 7 | OP r2b; then ST r3, the `/solve` setup | `r18/op-r2b.md`; `r14/st-r3-build.md` | OP r2a; ST r1c, CN r3b commit 8 and ST r2b |
| 8 | CN r2b, CN r3e; ST r2d, ST r2c | `r18/cn-r2b.md`, `r17/cn-r3c-way-b-build.md`, `r10/st-r2d.md`, `r12/st-r2c.md` | CN r3b joined; ST r2b, then ST r2d |
| 9 | Finish GV r3f; then GV r3g | `r17/gv-r3f-rows.md`, `r18/gv-r3f-addendum.md`, `r17/gv-rotation-build.md` | a rehearsal on the CI runners before the join of each |

**Not written yet:** the contracts of MS r3, CN r3d, CN r2c, ST r3c, OP r2, and the eight wings of MS (meshes only, after CN r3b).
**Also left in the plan:** XS r3 (the 3-point polar, after RL r2), RL r3, ST r4, LG r2 (its author is Grok), GV r3c part B.

Every track first reads `H/contracts/track-common.md`. It names Claude as author in places: read those by the answer to question 1.

## 5. How a branch joins `main`

1. The reads have cleared, and the receipt names the model of each reader.
2. No `JOIN-HOLD`, `DESKTOP-BUSY` or `SOLVER-BUSY` in `D:/Projects/CFD-Workbench/.tmp-cfd/`.
3. Write a text file with four lines: subject, what, why, cleared by. `H/join-text-gv-r3e.txt` is a model.
4. In Git Bash:

```
export COORD_SESSION=<your coordinator session id>
export COAUTHOR='<model name and address of the commit trailer>'
bash D:/Projects/CFD-Workbench-handoff/ring-join-chain.sh 23 none 8w/rl-r1c-awake-check rl-r1c-awake-check D:/Projects/CFD-Workbench-handoff/join-text-rl-r1c.txt
```

It fetches, waits until CI is green for the head of `origin/main`, waits for a quiet machine, tries the merge in a spare tree,
joins with the full test ring (about 23 minutes) and pushes. **Read `H/chain23-ended`**, not the exit status of a wrapper.

- Leadership: the old designation (`opus-coord-8w`, epoch 149) has expired. The script pins or reclaims it for `COORD_SESSION`.
- These two scripts were changed for the handover. Their syntax and the self-test pass (9 of 9, Verified). **No real join has run through the changed copies.** Watch the first one.
- A join that stops half way keeps the hold. Use the recovery text that it prints. Never delete the hold by hand first.
- Main red: nothing joins. The one exception is in Ruling 410, part D1.
- CI for one head took 17 to 24 minutes on 2026-12-30, and 66 with one repeated job.
- No one writes to the primary checkout while a join runs.

## 6. Directions of the human that bind

- No focus on Narrator or accessibility.
- **Independent reviews after handoff.** The human chose read-only excerpts and test results. Do not require installing or signing in to Grok in WSL. Keep Ruling 410 D2's restriction on Windows and its fallback for the designated physics reviewer. The handoff originally reported Grok 1.0.122 installed in `Ubuntu-24.04` with sign-in open. The new method leaves it unused.
- No new work to Antigravity.
- A council request has no byte limit.
- **The test prompt** is `H/contracts/cn-r3b/canonical-prompt-2026-12-30.txt`. The human has asked many times for a tapered wing and a rounded tip and got neither. Nobody says that this is done before the prompt has passed through the Studio on `main`. "Rounded" is read as the outline with both corners rounded, until the human says otherwise.
- Thicken or thin is in percent of chord, about an unchanged camber line. Editing the camber line keeps the thickness distribution, and the leading and trailing edge points stay.
- FoilDSL grows, within reason, to hold imported foils.
- Azure: Burst first, then Host. A Host VM is deallocated between uses. A clean-machine check gets a new VM for each session. Both are driven from the tool, each with a chat skill that asks for its parameters.
- Status in tables: the waves and tasks, then the models used with their tokens.

## 7. Only the human may

- rewrite public git history (FR-218), or remove proof files from the repository;
- spend on Azure, or provision anything there;
- make a live model call on the stored API keys. **This run made no live council call;**
- act on the x64 machine: messages go through `tools/xmsg.py`;
- accept an ADR or loosen a gate while the author's own model holds the Owner seat (Ruling 411 D1).

Never commit the machine name, the account name, a SID, a home path or a key. Run `bash H/prepush-check.sh` before each push.

## 8. Traps that cost time

| Trap | What to do |
|---|---|
| `python3` on Windows is a Store alias | `py -3.15` |
| PowerShell | Git Bash or WSL only; the scripts are Bash |
| A heredoc, or a gate behind a pipe | Write a file, then run it. Read the exit status on its own line |
| Git Bash changes `/mnt/...` | `MSYS_NO_PATHCONV=1` before `wsl` |
| The default WSL user is no longer root (since 2026-12-30, 10:26Z) | `wsl -u root` only where root is needed |
| A Desktop run beside another load | Take `DESKTOP-BUSY` and quote its lines. A time taken without it is no evidence |
| A run stopped by its name | Stop it by its process id: other tracks run the same program |
| A brief that says "22C" or "22 C" | It is not read today, and the wing is computed at 15 °C. Write "22 °C" or "degree Celsius". ST r2f fixes it |
| The older scripts in `H` (`join-chain-*.sh`, `file-requests-*.sh`) | They are a record. They name the old session: do not run them |

**Decision requests:** `coord-core.py decide request --to fable-owner-8w`. The seat keeps that id whoever holds it. The brief of the
seat is `H/brief-owner.md`. Never record a ruling under a `JOIN-HOLD`.

**Worktrees:** 36 trees of joined rounds are clean and safe to remove by the report of `coord-core.py worktree cleanup` (Verified).
None was removed. `--remove` also deletes their ignored files, which can hold meshes and logs.

## 9. State at the close

| Item | State |
|---|---|
| Agents, locks | None of this run is running. No hold and no lock stands (Verified, 10:48Z) |
| Open branches | All five trees are clean and committed (Verified). None is pushed: they exist on this laptop only |
| `main` | `831f1cea` was pushed at 10:30Z, and its CI run is 52731226297: read it with `tools/check-main-ci.py`. On top of it stand Ruling 411 (`a12b03c1`), the plan edit (`b3f41186`) and this file, documents only |
| RL r1c, read of record | PASS-WITH-CONDITIONS, by Sonnet 5.6: all four planted faults were red. **One small must-fix before the join:** assert that `PowerClearRequest(handle, 0)` is true before one `Dispose`, and correct one sentence in the register. `H/findings/rl-r1c-reads.md` |
| ST r2f, read of record | BLOCK, by Sonnet 5.6. See section 2 |
| Requests to the Owner | None open. Batch 19 is answered by Ruling 411 |
| Owed to the Owner in the next batch | the deviation of MS r2b from its contract; the finding of GV r3f that nothing runs `join-ring.sh --self-test`; the Blocker of ST r2f |
| CI exception of Ruling 410 | Not used |
| Live council calls, Azure resources, Grok runs since Ruling 410 | None |

## 10. A first prompt for Codex

> Read `AGENTS.md`, `docs/ai-forward-pack/codex.md` and `docs/coordination/continuation-2026-12-30-codex.md`. You take over the
> eight-waves run as coordinator. Check the state with the commands of section 1 and report what differs from sections 2 and 9.
> Ask me the three questions of section 3, one at a time, with your recommendation. Record my answers as the next ruling in `docs/notes/rulings.md`. Then close the
> must-fix of RL r1c, join it, and go on with the order of section 4. Start no live council call, no Azure resource and no Grok run on Windows.
