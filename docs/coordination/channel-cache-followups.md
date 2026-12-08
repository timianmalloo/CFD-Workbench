---
id: coordination-channel-cache-followups
title: "Coordination plan - channelViews cache: lagging key and off-thread mutation"
type: plan
status: proposed
owner: "@claude-followups3-owner"
tags: [coordination, worktrees, desktop, correctness]
links:
  - { to: coordination-memo-estimates-flake-followups, rel: depends-on }
  - { to: spec-rounded-wing-tips, rel: implements }
review-by: "2026-12-22"
summary: >-
  One track (Z). The channelViews cache in WorkbenchController has the memo's lagging-mirror key
  (Inspection's hash), and it is mutated from pool threads through CurveFor. Fix both with the memo's
  proven pattern (Rulings 303, 305), and sweep the controller for other caches keyed on a lagging mirror.
---

# Coordination plan - channelViews cache

**Scope:** the first row of "Follow-ups (next plan)" in `docs/coordination/memo-estimates-flake-followups.md`: `channelViews` is keyed on `SourceKey()`, which is built from `Inspection`'s hash (`WorkbenchController.cs:2097-2101`). Class: MEMO-KEYED-ON-A-LAGGING-MIRROR.

**Not in scope:**
- **`T_TC_09`:** there is no reproducer yet.
- **The `Values` result arrays.**
- **`SectionReleaseFreeze`.**
- **The `wpr` capture:** it needs the operator.
- **The cube flake.**
- **The cross-OS defect.**

## Layer state
This is the same layer as plan 4 (`docs/coordination/memo-estimates-flake-followups.md` § Layer state), read back at each of its three joins:

| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | derived and register files are covered |
| merge driver | effective - coord-regen, coord-register, defect-register | derived files regenerate and registers union-merge at every join |
| leader | `claude-followups3-owner`, reclaimed at each join | renew every 100 s; loop the renewal during joins |
| requests | 0 open after Ruling 305 | nothing pending |
| harness | claude edit boundary: enforcing (spike S5) | Claude sub-agents are qualified |

The layer is installed once, in the primary checkout. The worktree inherits it, and `coord doctor` in the tree reads that back.

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/*`, `docs/docs-index.js` | derived | coord-regen | none |
| `docs/audit/*.jsonl`, `.agents/log/*.jsonl`, `docs/lessons/defect-classes.md` | register | union | none |
| `docs/notes/rulings.md` | authored | owner only | owner only |
| `src/CfdWorkbench.Desktop/WorkbenchController.cs`, Desktop test files | authored | Z | one owner |

**Guards:**
- the readiness step (104/0, one listed line);
- the SETTLE scan (164 notes);
- `GestureFanoutTests`;
- the perf ceilings (14.2 / 138.1);
- the memo checks (`Planform_*`, `Inspection_FollowsTheSession_OnEveryCommitPath`).

These guards are jointly satisfiable.

## Tracks
The common rules of plan 4 apply:
- one `csharp-developer` sub-agent, alone on the machine, Release only;
- red first, with the line and SHA quoted;
- timing and decision rules written first;
- `--help` before each CLI;
- `check-docs` gates every commit with `&&`;
- the full gate is green before close.

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **Z. `channelViews` cache** | `src/CfdWorkbench.Desktop/WorkbenchController.cs` (`channelViews`, `SourceKey`, `CurveFor`, and any cache the sweep names); Desktop test files for the new checks | main e3b25813 | T2 | 0 | ≤80 calls, ≤250k tokens, ≤2.5 h | **1. Inventory first** (in the proof note, before code):<br>- every reader of `CurveFor` and the thread it runs on, with file:line;<br>- every input `Channels.View` reads.<br>**2. Off-thread mutation.** Red: a barrier check with ≥8 threads, plus the UI thread, calling `CurveFor` for each editable curve while the UI thread changes the draft. Compare by content against a fresh `Channels.View`. It fails or throws on main; quote it. Fix with the memo's pattern (Ruling 303): off the UI thread, build fresh and never touch the cache. A thread-id assert on the cache path stays on with the full harness green.<br>**3. Lagging key.** Red: W's `CommitLandingHold` seam holds the commit window open while `CurveFor` is read inside the production broadcast (E1's rule: no test-raised broadcast). The cache returns the old channel; quote the digests. Fix: the key includes `AuthoringSession.CurrentAcceptedId` (Ruling 305). The settled rows keep the live-session oracle.<br>**4. Mutants killed:** the key without the accepted id; the off-thread branch removed. Then revert them.<br>**5. Sweep.** List every cache or memo field in `WorkbenchController.cs` and the panes whose key is derived from `Inspection` or another mirror. Each is fixed red first, or ruled out with file:line and a reason.<br>**6.** Perf ceilings unchanged and green. Readiness ring exit 0. TESTS-GREEN. Register entries. Closing audit entry.<br>**Test Architect conditions (verbatim; they override 2–5 where they differ):**<br>**F1** The deterministic red is the thread-id assert alone on main, plus one inventoried reader that runs on the pool. Quote it. The barrier check (≥8 threads, ≥50 iterations) is a stress guard, not the red. If the inventory finds no pool reader, record that and drop step 2.<br>**F2** The barrier check is phase-locked. The UI thread changes the draft only between barriers. Each result is compared with a fresh build of that phase's snapshot, and the generation is recorded.<br>**F3** Step 3 first proves the content of the curve read moves: a fresh build before the commit differs from one after it. Quote both digests.<br>**F4** The key and the bytes come from one snapshot, or the id is re-read after the build and the view is not stored on a mismatch. Kill this with a mutant that uses a seam to commit between the key read and `ReadView()`.<br>**F5** State whether the fix changes the shared `SourceKey` or only the channel key. `GestureFanoutTests` and the surface build count stay green.<br>**F6** Kill the mutants in steps 3–4 and these: the cache disabled (killed by a one-build-per-key check), `draft.Generation` dropped from the key, and a view stored when its id does not match.<br>**F7** Sweep root: `src/CfdWorkbench.Desktop/**/*.cs`. Token set: `Dictionary<`, `Key;`, `memo`, `cache`, `SourceKey(`, `.SourceHash`, `Inspection`. One pass, one row per match, and each row is fixed red first or ruled out with file:line. Start with `sectionViews` :239, `surfaceKey` :294 and `analysisProjectionKey` :329. A match outside the root is registered, not fixed.<br>**F8** Add a settled by-content check over every editable curve on every commit path. It is `Channels_CacheEqualsFreshBuild_ByContent`, the counterpart of the Planform check. | sub-agent, own worktree; alone on the machine |

**Who rules:** `claude-followups3-owner` rules into `docs/notes/rulings.md`. A Core seam needs a request.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| one track | one file, one defect class; nothing to divide | owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| Z -> owner | any Core edit | owner grants it |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| a second track for the sweep | the sweep is the same file and class; splitting it would contend on `WorkbenchController.cs` |
| `T_TC_09`, the `Values` arrays, the section release | each lacks a reproducer, or is a perf item that waits on the correctness item; all are listed for later |

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | Test Architect review; apply its conditions word for word | 1 agent | the floor |
| 2 | Commit the plan | 1 call | |
| 3 | Z: worktree, dispatch, verify, join | about 2.5 h | correctness |
| 4 | Planned vs actual, audit, memory; push | small | close |

## Gate record
**Test Architect** (Adversary), 2026-12-08: **BLOCK** until F1–F8 are in the Z cell word for word (done). After that it is pending the Proof Pack.

**Findings:**
- **Blocker (Verified):** the step-2 red cannot be made to fail deterministically, because a torn `Dictionary` is a matter of chance. Fixed by F1.
- **Blocker (Inferred):** a fresh build made while the draft is changing is a moving oracle. Fixed by F2.
- **Major (Verified):** `SourceKey()` also feeds `surfaceKey` (:2122). Covered by F5.
- **Major (Inferred):** step 3 can pass on main without testing anything if the commit does not change the curve being read; the key and the bytes are also read separately (:2097 vs :2107), a TOCTOU gap. Fixed by F3 and F4.
- **Major (Verified):** the sweep had no stated root, no token set and no end. Fixed by F7.

**Residual risk:**
- The draft branch's key (`d:id:gen`) has not been checked against a draft whose accepted base has moved.
- The `IsAnalysis` branch is untested.
- Timings come from one ARM64 laptop.
- The barrier check samples races; it does not prove there are none.

## Status
| Completed | Remaining | Best next action |
|---|---|---|
| `channelViews` and `CurveFor` read (`WorkbenchController.cs:2092-2125`); plan drafted; Test Architect conditions F1–F8 applied | commit; Z | row 2 |
