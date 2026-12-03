---
id: coordination-tip-corner-followups
title: "Coordination plan - tip-corner close-out follow-ups (2026-12-02)"
type: plan
status: active
owner: "@claude-tip-corner-owner"
tags: [coordination, worktrees, parallelism, performance, tip-corners, desktop-harness]
links:
  - { to: spec-rounded-wing-tips, rel: implements }
review-by: "2026-12-16"
summary: >-
  Ten open items from the tip-corner close-out become four tracks (Notebook rebuild cost, dialogs, performance-budget
  sweep with the held-drag frame rate, Desktop harness margin and start-up); four items are struck or answered without a
  track, and every timing number is re-measured serially on a quiet machine before the joins.
---

# Coordination plan - tip-corner close-out follow-ups

**The input.** These are the ten open items from the close-out table of 2026-12-02. The operator asked for one plan
covering all ten, then for its execution.

**The finding that shapes this plan.** Three of the four tracks measure time, and the machine is one shared exclusive
resource (GO5c). Tracks can build and run their correctness checks in parallel, but no track's timing number counts while
another track is loading the machine. The coordinator therefore re-takes every timing number on a quiet machine before
the joins. That is the serial spine.

## Layer state
| check | result | meaning |
|---|---|---|
| registry | ok - 7 pattern(s) | `.agents/artifacts.yml` classifies the derived and register artifacts listed below |
| merge driver | effective - coord-regen, coord-register, defect-register declared and registered | regenerated and append-only files merge without people; measured by `coord-core.py doctor` on 2026-12-02 |
| leader | released (epoch 5) | the coordinator pins leadership at step 1 of the order of operations |
| heartbeat | 1 session, newest beat 4 430 150 s ago; 0 stalled, 0 live | no other live session in this repo |
| requests | ok - 57 requests, 0 open, 57 terminal | nothing waits on a ruling |
| lease overlap | none (0 live leases) | no path is held |
| harness capability | claude edit boundary "enforcing", from spike S5 (2026-08-24), **not measured here** | recorded below as observed-only; the commit floor enforces regardless |
| worktrees | primary `main` at d9ec74ef; `CFD-Workbench-feat-guided-ai-and-eval-hardening` at 4be0a1d6 (another session's) | item 10, a decision for the operator, not a track |

The layer is installed **once, in the primary checkout**. Each worktree inherits the registration through the shared
`.git/config` and `.git/hooks`. Run `coord doctor` in a tree to read that state back, never `coord install`.

## Artifact classes
| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-data.js`, `docs/audit/index.html` | derived | `merge=coord-regen` re-runs `audit-log.py ... render` | **none** |
| `docs/docs-index.js` | derived | `merge=coord-regen` re-runs `docs-graph.py derive` | **none** |
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl` | register | `merge=coord-register`, union | **none** |
| `.agents/log/*.jsonl`, `.agents/requests.jsonl` | register | `merge=coord-register`, union | **none** |
| `docs/lessons/defect-classes.md` | register | `merge=defect-register` | **none**: tracks append entries |
| `docs/notes/rulings.md` | authored (tool-written) | written only by `coord-decide.py rule` in the primary checkout | serial: coordinator and operator only |
| `src/CfdWorkbench.Core/Notebook/NotebookRecords.cs`, `src/CfdWorkbench.Core/ChordDimension.cs`, `tests/CfdWorkbench.Core.Tests/NotebookTests.cs` | authored | one owner | track A only |
| `src/CfdWorkbench.Desktop/SaveSectionDialog.axaml`, `.axaml.cs`, `tests/CfdWorkbench.Desktop.Tests/UiP0HardeningTests.cs` | authored | one owner | track C only |
| `tests/CfdWorkbench.Desktop.Tests/TipCornerDesktopTests.cs`, `docs/investigations/perf-budget-sweep-2026-12.md` | authored | one owner | track D only |
| `tests/CfdWorkbench.Desktop.Tests/WorkbenchTests.cs`, `tests/CfdWorkbench.Desktop.Tests/StageTimingTests.cs` | authored | one owner | track B only |
| `docs/specs/*.md` and their `.html` views | authored | track D reads them and writes nothing; track A may add one sentence to `rounded-wing-tips.md` | A is the only writer |
| `src/CfdWorkbench.Core/TipCornerMath.cs`, `src/CfdWorkbench.Core/AuthoringSession.cs` | authored | **no track writes them** | a track that needs them raises a seam request |

**Guards over shared surfaces.** Each check below is run by the track named in brackets; it must hold jointly with what every other track writes.
- **[C] dialog guard.** `UiP0_F07_ContentSizedWindows_DeclareBoundedMaxHeight`: reflection over `Window` subtypes in the Desktop assembly, plus a source scan of `src/CfdWorkbench.Desktop/**/*.cs`. Tracks A, B and D add no windows, so the guard holds with their changes.
- **[B] mode-set.** The PARTITION completeness check in `DesktopChecks.SpawnWith`: every split suite's parts k/n are all present and enumerate the same checks. Only track B edits the Spawn list.
- **[A] Notebook checks.** `TipCorner_07/08/12/13` and `TipCorner_Perf_NotebookCandidateBuildMeasured` read only A's files.

## Tracks
| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **A. Notebook first-rebuild cost** (item 1) | `NotebookRecords.cs`, `ChordDimension.cs`, `NotebookTests.cs`; one sentence in `docs/specs/rounded-wing-tips.md` | - | T1 | 0 | ≤120 tool calls, ≤350k tokens, ≤2 h | 1. Golden `MaterializeCandidateDsl` **bytes** captured on d9ec74ef **before any source change**, committed as test literals (or hashes of them), covering: sharp; LE-only; TE-only; both radii; `RecordedBeforeCorners` (the sharp-outline fallback); the bounds refusal that makes `RebuiltSurfaceHash` return null; the area refusal `DSL-NOT-ASSESSED`; a My-sections custom-profile snapshot. The new code matches every one byte for byte. If no byte-identical speedup exists, send a decision request to the owner. <br>2. A deterministic work counter: Build and Parse calls per rounded rebuild. Its ceiling fails on the old count, and that failure is observed. <br>3. `MEASURE notebook candidate` medians taken with the rebuild memo cleared (cold), before and after; reported as provisional, then re-taken by the coordinator. <br>4. The full Core harness green. | claude sub-agent (csharp-developer), own worktree; observed-only |
| **C. Dialogs** (items 5, 6) | `SaveSectionDialog.axaml`, `SaveSectionDialog.axaml.cs`, `UiP0HardeningTests.cs` | - | T1 | 0 | ≤80 tool calls, ≤250k tokens, ≤1.5 h | 1. The guard also finds a window built another way (`new Window()` followed by property sets, or a factory method). It is shown red on a planted fixture, then green; the fixture is removed. <br>2. The Save section error sits at the top of the scrolling area. A Desktop check, at a stated dialog height where the old layout put the error below the visible viewport, shows the error inside the viewport without scrolling. It is red on the old layout at that height. <br>3. The `--ui-p0` and `--catalog-dialog` suites green. | claude sub-agent (csharp-developer); observed-only |
| **D. Performance-budget sweep + held-drag frame rate** (items 2, 4) | `docs/investigations/perf-budget-sweep-2026-12.md`, `TipCornerDesktopTests.cs` | - | T1 | 0 | ≤100 tool calls, ≤300k tokens, ≤2 h | 1. The row set is fixed at the start by a stated search (pattern and paths written in the report), and the count is recorded. For each row: the budget quoted verbatim with its citation, the check that measures it (or "none"), and a value taken only from an existing `MEASURE` line or harness timing line, otherwise "not measured" plus a follow-up. <br>2. A Desktop check drives a held drag through the real plan-canvas gesture and prints `MEASURE` frame times. It fails if the drag did not move the geometry, did not reach the hold, or sampled fewer than 30 frames. <br>3. No source change beyond that test. | claude sub-agent (sre-diagnostician); observed-only |
| **B. Desktop harness margin + start-up** (item 3) | `WorkbenchTests.cs`, `StageTimingTests.cs` | A, C, D joined (B needs the quiet machine) | T1 | 0 | ≤100 tool calls, ≤300k tokens, ≤2 h | 1. The harness prints a `MARGIN` line for every suite at or above 75 % of its child limit. The limit is read through `SpawnWith`'s injected `env`. Cases at 74.9 %, 75.0 % and 90 % of an injected 120 s are checked through the injected runner; red is no `MARGIN` line at 90 % on the old code. <br>2. One part's wall time split into process start, Avalonia start-up, fixture and checks; the four parts sum to the wall time within 5 %. <br>3. A start-up fix only if the split points at one, with before and after Release full-run wall times from 3 quiet-machine runs each, spread stated. <br>4. The full Desktop harness green in Release. | claude sub-agent (sre-diagnostician); observed-only |
| **E. Review the other session's branch** (item 10, operator: "review, then decide") | none: read-only; the report goes back in the message | - | T1 | 0 | ≤60 tool calls, ≤200k tokens, ≤1 h | A report naming each of the 5 commits on `feat/guided-ai-and-eval-hardening`: what it changes (files, surfaces); whether main already has an equivalent (by `git cherry` and content); a trial merge into a scratch worktree from main, with its conflict list, then removed; and a recommendation. Nothing is merged, pushed or removed; the other session's worktree is never written. | claude sub-agent (general-purpose); observed-only |

**Who rules.** Every track sends decision requests with `coord-decide.py request --to claude-tip-corner-owner`. The owner
forwards a product or data decision to the operator. Rulings land in `docs/notes/rulings.md` (register). A session never
rules on its own request.

**Termination condition per track.** The exit evidence is met; or the budget is spent, and the track returns what it has
with the gap named; or a decision request is unanswered, and the track stops with `decision request unanswered: DR-n`.

## Serial spine
| item | why it cannot be parallel | who owns it |
|---|---|---|
| Re-measuring every timing number (A's medians, D's frame time and table values, B's suite times) on a quiet machine before the joins | The machine is a shared exclusive resource (GO5c). A number taken while another track builds or runs a harness is load, not the code. | coordinator |
| Track B after A, C and D | B profiles the full Desktop harness at 12 slots, which saturates the machine and corrupts every other track's timing (GO5c). It is also the heaviest consumer. | coordinator schedules it |
| Rulings and their commits | `rulings.md` is written by one tool in the primary checkout; a join refuses while a ruling sits uncommitted there (COORD-JOIN-DIRTY-PRIMARY) | coordinator and operator |
| Joins: C, then A, then D, then B | each join runs the full Release gate (about 7.5 min) in the primary checkout. One at a time, smallest blast radius first. | coordinator |
| A byte-changing Notebook speedup | it changes the `SurfaceHash` of every rounded candidate certified since Ruling 282, so a project saved today fails its store check (DOC-INTEGRITY). That is a data decision for the operator, never a track's own choice. | operator, through the owner |

## Seams
| from -> to | the request | resolved by |
|---|---|---|
| A -> owner | a speedup that cannot keep the rebuilt bytes identical | decision request to the owner, then the operator; the track keeps the byte-identical speedups meanwhile |
| A -> (no owner) | a need to change `TipCornerMath.cs` (for example, caching blend preparation across solves) | seam request to the owner; no track owns that file, so the owner grants or refuses |
| D -> A | a Notebook-related budget row found unmeasured | reported in D's table as a follow-up; A's exit already covers the Notebook build |
| B -> C | none expected; B adds no window and C does not touch the Spawn list | - |

## Struck tracks
| track | why it was not worth its multiplier |
|---|---|
| Item 7: hold the remaining release refusals (Round tip with no fitting blend, crossing edges) | No user report. Ruling 289 accepted refuse-at-commit for the typed group cases. The close-out table recommended acting only if it comes up in real use. |
| Item 8: S2-R sweep | Deferred by Ruling 286 until blend strips matter for a real design or a higher-fidelity backend is chosen. |
| Item 9: CI for d9ec74ef | Not work: one `gh run view` by the coordinator. Run 46990319959 was in progress at planning time. |
| Item 10 as a merge or removal track | The operator chose "review, then decide" (2026-12-02), so it is track E, read-only. Merging or removing waits for their decision on E's report. |
| Item 2 as its own track | Folded into D: measuring the held-drag frame time is a budget row, and D is the sweep that reads budgets. |
| Item 5 apart from item 6 | Both write `UiP0HardeningTests.cs`, so two tracks would share an authored file; folded into C. |

**Cost.** Five tracks cost roughly 5× one session's tokens, and the orchestrator-worker shape is about 15× a single
pass (GO6). Each track pays for itself as follows:
- A, C and D: **context hygiene and genuine independence.** They share no authored file, decision or exclusive resource except the timing numbers, which the serial spine moves to the coordinator.
- B: **machine time and isolation.** It saturates the machine for minutes at a time.

- E: **context hygiene.** It reads another session's branch and a trial merge without touching any tree that a track writes.

At most four tracks run at once: A, C and D, plus E, which only runs git and reads code.

## Order of operations
| # | action | cost | why now |
|---|---|---|---|
| 1 | `coord leader pin claude-tip-corner-owner`; commit this plan | seconds | CO-L: tracks carry the epoch; the plan is the contract |
| 2 | Check CI run 46990319959 (item 9) | one call | free; a red main would change every track's base |
| 3 | Ask the operator about item 10 (asked: "review, then decide", so track E) | one question | it is their decision and costs nothing to raise early |
| 4 | Create worktrees A, C, D from main; spawn A, C, D and E | 4 sub-agents | independent; A, C and D share no authored file, and E writes no tracked file |
| 5 | When A, C and D report: quiet-machine re-measurement of A's and D's numbers | about 15 min | serial spine: timing needs the quiet machine |
| 6 | Join C, then A, then D | about 8 min each | smallest blast radius first; each join is the full Release gate |
| 7 | Create worktree B from the new main; spawn B | 1 sub-agent | B needs the quiet machine and A/C/D's merged suites |
| 8 | Join B; re-read its numbers | about 8 min | the last change to the harness itself goes in last |
| 9 | Ask before pushing; update memory; audit entry | - | the push is outward-facing |

## Gate record
| reviewer | mode | verdict | what changed |
|---|---|---|---|
| Test Architect (independent sub-agent, read-only, 2026-12-02) | Adversary | PASS-WITH-CONDITIONS on A, B, C, D; all four struck items kept struck | The exit evidence was rewritten to the reviewer's conditions: <br>- A: golden bytes captured on d9ec74ef over eight cases, a deterministic work counter, and cold medians. <br>- B: the limit read through the injected `env`, checked at 74.9, 75.0 and 90 %; the split sums within 5 %; 3 runs with spread. <br>- C: a named height for red. <br>- D: the row set fixed by a stated search; the drag check fails without movement, a hold or 30 frames. |
| Simplifier (same review) | Adversary | keep all four tracks | track E was added afterwards on the operator's answer, and is read-only |
