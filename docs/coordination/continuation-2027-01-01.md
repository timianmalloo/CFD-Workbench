---
id: coordination-continuation-2027-01-01
title: "Continuation plan: the eight waves after the usage limit of 31 December"
type: doc
status: proposed
owner: "@timianmalloo"
tags: [continuation, eight-waves, backlog, handover, recovery]
links:
  - { to: coordination-eight-waves-rev3, rel: relates-to }
  - { to: forensic-review-rev5, rel: relates-to }
  - { to: forensic-review-rev5-backlog, rel: relates-to }
  - { to: proposal-gull-and-polyhedral-height, rel: relates-to }
  - { to: proposal-mesh-strategy-openfoam-su2, rel: relates-to }
  - { to: coordination-pack-backport-2027-01-01, rel: relates-to }
  - { to: coordination-harness-evals-2027-01-01, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  Where the run stood when its account hit the weekly limit at 13:56 on 31 December, what was finished, what was in
  flight, every open backlog row, and the order in which to go on. Nothing was lost. Work starts after the restart.
review-suggested: []
---

# Continuation plan, 1 January 2027

**This file:** `D:\Projects\CFD-Workbench\docs\coordination\continuation-2027-01-01.md` (and `.html` beside it)

**Start here after the restart.** Nothing in this plan has been started.

## 1. In one minute

- **Nothing was lost.** The last join finished by itself after the limit. Main is `2d4550d20`, pushed, and green here and on GitHub.
- **The account** that ran the work is blocked until **6 January, 05:00**. Its ten agents stopped in the middle of their work.
- **17 pieces of work are open.** Seven have changes in no commit. For two of them (setup, council) the finished fix lay only in an ignored folder.
- **A rescue copy of all of it** is in `D:\Projects\CFD-Workbench-handoff\rescue-2027-01-01`: a patch per worktree, the authors' scripts, a bundle of every local branch, the old session's outputs.
- **Backlog: 224 open rows**, no P0. Today adds 25: 18 from the [review](../reviews/forensic-review-rev5.html), five of them P1, and seven for wave 9.
- **New wave 9, mesh strategy.** You accepted the [Grok proposal](../proposals/mesh-strategy-openfoam-su2.html) today. It starts as soon as the meshing work in flight has merged (section 5).
- **The main advice:** first bring home what is nearly done, then close the gap between a brief and its wing, and only then pay for another council run.

## 2. Finished, 29 to 31 December

60 joins, 1,111 commits, 71 rulings (373 to 443).

| Area | What you have now |
|---|---|
| **Your words to the council** | The models get your text unchanged and may answer with any FoilDSL wing. What you type is what is used. 49 kinds of brief guard the reader. No size limit |
| **The offered wing** | Local rules name the pick. A wing that cavitates at a flown speed is out. The fake winglets are gone |
| **Sections** | Thicken or thin one section or all stations, in percent or mm. Camber line in section and side view. Lines of all stations |
| **Honest numbers** | Drag above the checked range says "computed, not validated". The stated water counts. The preview shows only what was computed |
| **3D runs** | Stop ends the solver. A crash leaves a record. Lost output never reads as converged. A repeated point gives its stored result |
| **Meshing** | Each result says how far the meshed tip is from the drawing, and asks first above 3 mm. 88 test wings judge each change |
| **Optimizer** | No result is softer than its start. You can state a bending limit |
| **Reference** | A sourced table of production front wings |
| **Tests** | The Desktop tests run on GitHub, on both processors. Each pushed commit is checked for private data |
| **On paper** | The `/solve` dialogue, Azure Burst and Host, foil import, the SU2 plan, a three-phase section family, the rider notes store |

**The waves:** 1 is done apart from the history rewrite. 2 and 8 are mostly done. 3, 5 and 7 are partly done. 4 (the `/solve` dialogue) is designed and not built. 6 (SU2) has its first stage only.

## 3. In flight when the limit hit

"Saved" means that the rescue copy holds it. Folders are `D:\Projects\CFD-Workbench-8w-<name>` unless named. `T` is `.tmp-cfd/track` inside that folder.

| # | Work, and why you care | State | First action |
|---|---|---|---|
| 1 | **Join tool** (`gv-r3k`): may repeat one failed timing step, so a join no longer starts over | 3 files uncommitted, look complete, self-tests green. Codex's three points are answered | Run `tools/join_repeat.py --self-test` and `tools/check-hosted-run.py --self-test`, commit. It changes `conductor-join.py`, which the pack update also changed: merge main |
| 2 | **Merge driver** (`D:\Projects\CFD-Workbench-merge-driver`) | Done, not read | Read `8ebd8790e`, put it in the next join |
| 3 | **Verdict beside the window** (`st-r6-joint-mends`): the app no longer freezes | 19 files uncommitted. Two speed changes have **never met the Analysis tests** | `bash T/go.sh mine slow`, then all of Analysis |
| 4 | **Your ellipse and the 5 % gull** (`cn-r4c-ellipse`) | 19 files uncommitted. One red check: the card says 0.5 %, the check expects 0.6 % | Compare `WingRecipeSizeTests.cs:379-387` with `T/shares.out`. **Needs 3 first** |
| 5 | **Every council model finishes** (`cn-r7`): none is cut, you can drop a slow one, money is never counted too low | Red tests in the tree, **the fix only in** `T`. A crash in one Desktop check on both platforms that nobody has looked at | Put `T/LlmWire.cs` in place, apply `T/p80` to `p83` in that order, then find the crash in `StudioWing_CardPick_IsTheEnginesWing` |
| 6 | **Solver setup heals itself** (`setup-r1`) | Red tests and a temporary stub in the tree, **the fix only in** `T/green6*.py`. Do not commit as it is | `bash T/round.sh red6 Desktop`, then `bash T/chain7.sh` |
| 7 | **Record of starts and crashes** (`fr006`) | 6 files uncommitted, green. Its last test batch hung for 12.6 hours on a planted fault. I ended that one process, the rest finished, and the source is clean | Give `AppRecord_LargeBatch` a time limit, commit, two readers |
| 8 | **The pause when switching views** (`fr037-switch`): 204 to 15 ms | Committed, on an old base. Two checks to mend | After 3, a new base with only the preview file |
| 9 | **Tests that miss "not a number"** (`fr355`) | Done by Codex, conflicts with main in one file | New branch from main, carry the protection into `StructuredMeshQuality.cs` |
| 10 | **No invented values in Studio** (`tv-r3-studio`) | Parts 1 and 2 committed, part 3 not started. Codex blocked part 1 with five points | After 3 and 4, merge main, begin with `StoredBrief.cs` |
| 11 | **The mesh that follows a round tip** (`ms-r4-closing-tip`): 8.8 mm off becomes 0.04 mm. You said "this looks great" | Mesh done. **The first solve is ready and has not run** | `start.sh … --check`, then the solve in a quiet hour |
| 12 | **Mesh judge by surface distance** (`ms-r5-surface`) | 5 files uncommitted. The full table is only in `T/surface.tsv` (saved) | New branch from main with those files and the full table |
| 13 | **A better section after Eppler**, your first wish (`fs-r2`) | 144 shapes tried, no gain. Then the search crashed, so **the wide search has not run** | Mend `rejudge()` in `search.py` (a shape without an answer), start `searches.sh` |
| 14 | **Azure Burst** (`az-r1-burst`) | Ready on a fake, 67 checks green. Nothing sent, $0 spent | Codex reads `9a3766208..d5d0d4333`. Then the $5 section run. **Do not merge main before that run** |
| 15 | **SU2** (`su2-r1`) | Meshes convert, first start written, nothing solved | The 50-iteration start in a quiet hour |
| 16 | **Two accuracy studies** (`xs-r12`, `ms-r6`) | Ready, nothing solved | `xs-r12-next.sh 1b`, later `ms-r6-next.sh` (about 2 h 15) |
| 17 | **History rewrite** | All answers given, the way back rehearsed | `real-run.py preflight`. Needs a freeze of about 75 minutes, **after** the joins |

Also open: the **rider notes proposal** (`rider-store`) is finished and waits for your answers.

**Traps**

- An exit of **75 means "never ran"**, not red and not green. Several steps waited hours for the display and gave up.
- Never copy from `st-r6-plants`. It still holds a planted fault.
- Keep the folder `ms-r6-pin`. Work 16 needs it.
- The two branches `xs-r2-azure-and-foil-import-specs` and `fr037-pause` (second commit) must never be pushed or joined.

### Worktrees after today's cleanup

144 before, **47 now**. 97 were removed: each was clean and its commit is in a branch. No branch was deleted. The small scratch files of the merged tracks are in the rescue copy.

| Kept | Folders (`CFD-Workbench-…`) | When they can go |
|---|---|---|
| Open work of the table above (21) | `8w-az-r1-burst`, `cn-r4c-ellipse`, `cn-r7`, `fr006`, `fr037`, `fr037-switch`, `fr355`, `fs-r2`, `gv-r3k`, `ms-r4-closing-tip`, `ms-r5-surface`, `ms-r6`, `ms-r6-pin`, `rider-store`, `setup-r1`, `st-r6-joint-mends`, `su2-r1`, `tv-r3-studio`, `xs-r12`, `merge-driver`, `grok-mesh-strategy` | After each join. The Grok one when its session is closed |
| Used by a script of open work (4) | `range-gate`, `8w-cn-r4c-tip`, `8w-read-cn-r4c-record`, `8w-ms-r5-wing-family` | With work 17, 4 and 12 |
| Superseded, but with commits that are not on main (7) | `8w-joint-8`, `joint-9`, `joint-xs`, `gv-r3j`, `gv-r3j-repairs`, `st-r6-local-verdict-speed`, `xs-r2-azure-and-foil-import-specs` | Right after the verdict work (3) has its commit |
| Only throw-away test probes, uncommitted (14) | eleven `8w-perf-…`, `read-cn-full-grammar`, `score-brief-styles`, `st-r6-plants` | Any time: patches are in the rescue copy. I left them because the cleanup rule never removes uncommitted files without your word |

## 4. The order

```text
Restart ─► evals ─► A. bring home ─► B. brief to wing ─► C. second live council ─► D. big builds
                        │
                        ├─ M0. finish meshing in flight ─► M1 to M6. wave 9, mesh strategy
                        ├─ Azure: section run, then wing run ─► campaign, when you set the limit
                        ├─ quiet hours: solves, one at a time
                        └─ after A: freeze, history rewrite
```

### A. Bring home what is nearly done

Six tracks side by side. They touch different files. Each one **commits its work first**, then merges main, which now holds the new pack.

| Track | Work | Then |
|---|---|---|
| A1 | 1 and 2: join tool, merge driver | joins first, all others profit |
| A2 | 3: verdict beside the window | 4 ellipse and gull, then 8 the pause, then 10 Studio values |
| A3 | 5: council models finish | waits for C |
| A4 | 6: solver setup | includes the rare Linux deletion (FR-370) |
| A5 | 7: crash record | |
| A6 | 9 and 12: test helpers, mesh judge | |

**A2 is the critical path.** Four pieces wait in one line because they share the Studio files. Give it the strongest author and the first place at the display.

### B. From the brief to the wing (new, from the review)

FR-356 to FR-360 as one round, after work 4 has joined. The part that compares a wing with your numbers **already exists and has no caller**. Done when one test goes from a typed brief to a drawn wing with each stated limit met or named.

FR-359 (a council run is lost on close) is independent and can start with A.

### C. Second live council run

After A3 and B. Within the limits you gave: $30 for a run, $50 in all, about $6 used. Use the height wording from the [gull proposal](../proposals/gull-and-polyhedral-height.html) in one of the briefs.

### D. Big builds, in this order

1. **The setup dialogue** of `/solve`. Your request of 29 December, designed, not built.
2. **Heights along the span** (FR-369), steps 1 and 2.
3. **SU2 as a second solver** with its time estimate beside OpenFOAM's. "YES I REALLY want it".
4. **Edit the camber line. Save outlines.**
5. **Start from a wing behind a link.**

The closing-tip mesh moved from this list to wave 9.

### Quiet hours

One solve at a time, no other heavy work, mains power: work 16 (1b, 2a), then 11, then 15, then the local wing for Azure (about 1 h 40), then `ms-r6`.

### Who does what

Spread over your subscriptions, as you asked. The earlier split still fits: Claude for product code, Codex as reader and writer, Grok for physics and solvers, Muse only after its evals. Each join has a reader from another model than its author.

## 5. Wave 9: mesh strategy

Accepted by you on 1 January. **Classify the foil first, use the mesher that is proven for that kind of foil, and when a mesh fails show a card with the best next step. You choose.** Source: the [Grok proposal](../proposals/mesh-strategy-openfoam-su2.html).

Why it matters: today's mesher keeps 57 of 88 test wings as drawn. **None of our own eight recipe outlines and neither of your two closing tips is among them.**

### M0. First finish what is in flight

Wave 9 starts when each of these has merged. "Merged" means the code or the record is on main. Long solves may still run after it.

| Work | What "finished" means here |
|---|---|
| 9: `fr355` | The mesh checks can no longer pass on "not a number". It guards everything after it, so **it goes first** |
| 12: `ms-r5-surface` | The 88 wings are judged by surface distance. The proposal needs this before it compares two meshers |
| 11: `ms-r4-closing-tip` | The first solve has run and been judged. The record is joined. The product code comes in M2 |
| 15: `su2-r1` | The mesh conversion is joined, and SU2 has run its first 50 iterations |
| 16: `ms-r6` | Its rule is joined. **Its three long solves, about 13 hours, move to M5** |
| 14: `az-r1` | Both proof runs have passed, and it is joined |

If the first solve of work 11 is worthless, M1, M3 and M4 still go ahead. M2 waits for a repair.

### M1 to M6

| Step | What you get | Backlog | Needs |
|---|---|---|---|
| **M1** | **The classifier and the card.** Specified first. Each foil gets a class: plain tip, closing tip, rounded cap, thin or thick, winglet, not a loft. A failed mesh never shows a bare error again | FR-374, FR-375 | M0 |
| **M2** | **The closing-tip mesher in the product.** Your ellipse and gull mesh as drawn. Edges rounded by 0.04 mm, and the run says so | FR-376 | M1, a usable first solve |
| **M3** | **One mesh for both solvers.** SU2 gets the mesh that OpenFOAM solves, and no longer Gmsh | FR-377 | M0 |
| **M4** | **One trial of an unstructured mesher** on a blunt trailing edge. If it passes, it becomes the way for foils that are not lofts: fillets, tubercles, scans | FR-378 | M0 |
| **M5** | **The campaign on Azure**, both solvers, over the classes, with the `ms-r6` solves in it | FR-379 | M0 with both Azure proof runs passed. Limit: $500 (Ruling 444) |
| **M6** | **A third layout for cut tips.** It serves the eight recipe outlines, which both meshers miss | FR-380 | the first solve, a trial with a stop rule |

**Ruling 447, 1 January 2027:** M1, M3 and M4 start when the rows 9, 11, 12, 15 and 16 of M0 are met. Row 14, the Azure proof runs, binds M5 alone, since a new Batch account has no cores yet and the human has to ask Microsoft for them.

M1, M3 and M4 run side by side. Grok is the natural author for M4 and M5, with a reader from another model.

### How it fits with what we had

| Point | Before | Now |
|---|---|---|
| **Who picks the mesher** | The design on `ms-r4` switches to the second mesher by itself when the first one misses | **No silent switch.** The class picks. After a failure the card recommends and you choose. That design page has to change before M2 |
| **Flat tip face** (R-53) | A row of its own | The same work as M6. One row: FR-380 |
| **Finer spacing near the tip** (FR-083, MS r5 round 2) | The next meshing step | Waits for M1. Loosening one spot made three wings pass and lost one, so it is judged by class |
| **The SU2 rows** (FR-246, FR-290, FR-304) | Single repairs | Done inside M3 |
| **Gull and polyhedral** (FR-369) | Not in the proposal | **Added to M1:** a class for a corner in the front view. No mesher has been tried on one |
| **"Azure today"** | The proposal starts its campaign at once | After M0, as you said, and inside a limit that you set |

**One doubt of mine.** The proposal puts the third layout (M6) near the end. It is the only step that helps our own recipe outlines, and those are what most people will draw first. There is a cheaper way: draw the recipes so that they turn into the tip, which the closing-tip mesher already keeps. I would decide between the two right after the first solve.

## 6. Your decisions

**Answered on 1 January 2027, recorded in Ruling 444.** 1 yes. 2 and 5: $1,000 in Azure for January, at most $500 of it for M5, for investigations and not for CI. 3 yes, pushed without pull requests. 4 yes to both. 6 yes to the words and the roughness check; whose data may leave the laptop is not named, so none does. The Owner's own defaults for the gull, until you say otherwise: percent of the half span with mm beside it, measured at the leading edge. Rows 7 and 8 stay as they are. The table is the question as it was asked.

| # | Question | My advice |
|---|---|---|
| 1 | Do FR-356 to FR-360 go in front of the second live council run? | **Yes.** Otherwise a paid run again ends in text |
| 2 | **How much may the mesh campaign (M5) cost?** You allowed $100 in all. I count at least 13 wing solves. At the recorded ceiling of $9.76 each that is up to **$127**, and optimizer loops come on top | Decide after the two proof runs, when the real price of a wing is known. Until then nothing beyond $5 and $10 |
| 3 | Push our pack fixes and open the pull request? | **Yes**, see the [backport plan](pack-backport-plan-2027-01-01.html) |
| 4 | Drop our double heredoc hook? It changes `.claude/settings.json`. **The write guard is wired** for Claude, Codex, Grok, Copilot and Antigravity since 1 January; Codex's hooks are approved since 1 January, and start each agent with `AGENT_SESSION` set | **Yes**, before many agents run again |
| 5 | Three questions on the gull: percent or mm, leading edge or quarter chord, the default gull | In the [proposal](../proposals/gull-and-polyhedral-height.html) |
| 6 | Rider notes: are the words at 1, 5 and 10 right, one real Waterspeed export, the six-step roughness check, Azure now or later, whose data may leave the laptop | Blocks nothing |
| 7 | Is the old search aid for an empty Properties panel still needed? | Remove it if you no longer see the fault |
| 8 | Riding depth of 40 cm for the section search | Blocks nothing |

**Already decided, no need to ask again:** two Azure proof runs ($5 and $10), the council budget, the history rewrite with the four old tags. You were promised a word **before** the rewritten history is pushed.

## 7. What you asked for and do not have yet

| Your words | Where it stands |
|---|---|
| "'/solve' did not give me a grilling experience" | Designed. D1 |
| "a tapered wing and rounded top … I don't get either", "on the gull go with 5%" | Work 4, then B |
| "3 phase foil section … partial to Eppler" | Work 13 |
| "YES I REALLY want the SU2 impl" | Work 15, then D3 |
| "when will we get a real azure burst impl?" | Work 14. Then the button in the app |
| "meshing must be rock solid", faster solves | 31 of 88 test wings do not mesh as drawn. Work 11, 12, 16, then wave 9 |
| "modify the projected camber line", "save outlines" | D4 |
| "a given model backend is slow and have the option to cancel that model" | Work 5 |
| "start with a wing similar to 'x'" | Specified. D5 |
| "setup resilience" | Work 6 |
| "rewrite the public history" | Work 17 |
| The pause | Work 8 |
| Root chord compared with real wings while editing | Specified, not built |
| Newtons or kilos beside coefficients, taper before rounding | No evidence that it was done |
| "You do it" (hand test of the whole app) | After work 4 |
| How smooth a foil feels, turning | In the rider proposal. No figure in the app |
| Analyse imported foils | Specified |
| "Give our tool improvements back" | Ready. Decision 2 |
| A table of models, tasks and tokens | None since 29 December |
| Use Muse | After its evals |

## 8. First message for the new session

```text
Read docs/coordination/continuation-2027-01-01.md and docs/backlog/forensic-review-rev5.md.
You are the Coordinator. My answers to section 6 are: <your answers>.
Before anything else, each open track commits its uncommitted work on its own branch
(unapplied fixes from T are applied first, temporary stubs are not committed).
Then run part A of section 4 and M0 of section 5 side by side. When M0 has merged, start wave 9 at once.
Report after each join, with tool and model per task.
```

## 9. How sure this is

The state of each branch was read from git, the logs and the transcripts. Nothing of the open work was built or tested again today. "Done" in section 2 rests on the joins and the green hosted run. The open rows below come from the register, the collected rows and the plan. Rows that are done but still listed are at the end.

## 10. The full backlog

224 open rows: P1 46, P2 105, P3 72, one without a priority. No P0. Today's 25 new rows (FR-356 to FR-380) are in the [rev5 backlog](../backlog/forensic-review-rev5.html) and come on top.

A row named **R-nn** was collected during the run and has no number in the register yet. File them from FR-381 on. R-53 is now FR-380.

| Area | P1 | P2 | P3 | All |
|---|---|---|---|---|
| Council and wing design | 18 | 17 | 7 | 42 |
| 3D solve and mesh | 9 | 9 | 12 | 30 |
| Studio and /solve | 7 | 16 | 5 | 28 |
| Carried over from rev1 and rev2 | 5 | 11 | 6 | 22 |
| Tools, tests, governance | 3 | 11 | 20 | 35 |
| Azure | 2 | 1 | 2 | 5 |
| Live GPU preview | 1 | 16 | 8 | 25 |
| Accuracy studies and optimizer | 1 | 5 | 0 | 6 |
| Geometry, sections, import | 0 | 18 | 12 | 30 |
| Rider notes | 0 | 1 | 0 | 1 |

### Council and wing design

| Id | Priority | What | State |
|---|---|---|---|
| CN-r4c-ellipse | P1 | Sheared ellipse, straight trailing edge, round tip and a 5 % gull in the app | in work: 8w/cn-r4c-ellipse; waits for ST r6 |
| CN-r6 | P1 | Start from a wing like the one behind a link, inside the same prompt | blocked by the join of CN r4c; specification in the handoff folder (r21/cn-r6-spec.md) |
| FR-208 | P1 | Nothing measures whether the council helps | in work: first live run about $6, no winner; second run waits for 8w/cn-r7-on-joint10 |
| FR-313 | P1 | A brief that states no request about its size gets wings of another area than it shows | blocked by 8w/cn-r4c-ellipse |
| R-02 | P1 | One reader for every typed sentence: solve answers, edits, water temperature | ready after 8w/cn-r4c-ellipse |
| R-03 | P1 | A quoted file or error message in a question to the assistant goes as marked quoted data | ready |
| R-04 | P1 | Goal-seek report fields written before any command saves it | blocked by a command that saves the report |
| R-08 | P1 | Plain words on the wing cards | ready after 8w/cn-r4c-ellipse |
| R-14 | P1 | A real trailing-edge thickness in the wing (Ruling 434, FoilDSL 4.4) | blocked by 8w/cn-r4c-ellipse |
| R-17 | P1 | Order wings over the stated range of speeds (five fixed points, Ruling 433) | ready after 8w/cn-r4c-ellipse |
| R-18 | P1 | 'The allowance is not known' for a rear that closes at over 10 degrees | ready after 8w/cn-r4c-ellipse |
| R-20 | P1 | Loft normals at a closing tip | in work: 8w/cn-r4c-ellipse (Inferred) |
| R-33 | P1 | A link in a brief would reach a model provider today by two routes | ready; no branch found; was meant to come before the first live run |
| R-34 | P1 | No time limits on council models; show who is slow; drop one model | in work: 8w/cn-r7-on-joint10 |
| R-44 | P1 | Tuned sections in three phases after Eppler (the user's first wish) | in work: design FS r1 on main (joint 11); study on 8w/fs-r2-recovery |
| R-46 | P1 | Smoothness figures for comparing wings | ready with the section round (Ruling 443 D7) |
| R-60 | P1 | The fixed council format holds no sheared ellipse and no crested gull | waits for the Owner; second live run does not wait |
| turning-figure | P1 | What can be computed for turning: a design question to the hydrodynamics lens | ready (Ruling 443 D7); until then the app says it is not computed |
| CN-r2b | P2 | Check cavitation more finely when a wing is only just clear | ready after CN r4c |
| FR-209 | P2 | No cheap tier learns from RANS | ready |
| FR-221 | P2 | Council transport | in work: 8w/cn-r7-on-joint10; on main the Claude allowlist stops at the 5-5 ids (ByokLlmTransport.cs:531-535) |
| FR-267 | P2 | Benchmark briefs B2, B3 and B5 have no feasible wing at any budget | ready |
| FR-284 | P2 | The fallback strategy that the council engine seals has no reader | ready |
| FR-300 | P2 | The surface hash of an optimization candidate is not compared with its text, except at the hand-off | ready |
| FR-303 | P2 | Documents still promise a byte limit that `6d6d9267` removed | ready |
| FR-310 | P2 | A wing candidate cannot carry the edge shapes that a prompt asks for | blocked by 8w/cn-r4c-ellipse (gull and edges) and 8w/fs-r2-recovery (sections) |
| FR-318 | P2 | Selection. A designer may read the local pick as endorsement of priorities that never entered the objective | ready after CN r7 |
| FR-320 | P2 | Evaluation. A prompt-preservation test alone can pass even when a more capable model cannot return an original shape | ready after CN r7 |
| FR-332 | P2 | The Reynolds refusal can incorrectly call a value outside the surrogate’s training range | ready |
| FR-333 | P2 | A root Reynolds ceiling failure is labelled as a tip Reynolds shortfall | ready |
| R-09 | P2 | Fewer questions for a paragraph, name=value, tolerances (CN r4e) | ready |
| R-35 | P2 | A command-line council run keeps partial results on disk | in work: 8w/cn-r7-on-joint10 (c06523084) |
| R-64 | P2 | Two floors of the suction margin: 1.15 steady, 1.00 short drop | waits for the Owner; used on 8w/fs-r2-recovery |
| checked-share | P2 | How much of a drag must be checked before it ranks wings | blocked by missing section points |
| cn-r7-fixed-bound | P2 | ADR-0020 Amendment 2 is accepted after its text is on main | blocked by the join of CN r7 |
| FR-264 | P3 | The council record has more than one way to say "missing" | ready |
| FR-287 | P3 | The council card has no reader for some fact kinds that the engine writes | ready |
| FR-319 | P3 | Consent copy. A tooltip promises the exact request when the view holds the shared packet | partly: a14890ac7, f4bd033b1; the tooltip not checked |
| FR-331 | P3 | The infeasible-parameter griller assigns `arConflict` without reading it | ready |
| FR-334 | P3 | An older stored run may be reused as current without drag after the lower Reynolds limit changed | ready |
| FR-339 | P3 | The council benchmark reads required JSON members directly | ready |
| moth-beam | P3 | Check the bending estimate against a published foil | ready |

### 3D solve and mesh

| Id | Priority | What | State |
|---|---|---|---|
| FR-197 | P1 | A crash or kill mid-solve leaves no log, no record and no resume | partly: start record, recovery and history on main (joint 4b, RL r2b); resume still to build |
| FR-283 | P1 | The determinant floors of the structured mesh are stated and never applied | partly: determinant measured (MS r2); no floor applied |
| MS-r4 | P1 | A mesher that follows a round tip as drawn; first 3D solve of the user's wing | in work: 8w/ms-r4-closing-tip; first solve prepared, not run |
| MS-r5 | P1 | Mesher resilience: 57 of 88 family wings mesh as drawn at 1.40 um; local spacing next | in work: 8w/ms-r5-surface; the family judge is on main |
| MS-r6 | P1 | Faster 3D comparison: do the errors of two like meshes cancel? | in work: 8w/ms-r6-cancellation; waits for a free machine |
| R-53 | P1 | A flat tip face for cut tips in the new mesher | blocked by the first solve and the first slice (Ruling 443 D5) |
| R-55 | P1 | Measure the tip deviation at 600 and 2,000 cm2 | ready, meshes only (Ruling 443 D4) |
| SU2-run-path | P1 | SU2 as a second solver in the app: mesh route, band, run path, results side by side, time estimate per solver; then optimization | in work: 8w/su2-r1-section-mesh (mesh route only) |
| setup-r1 | P1 | Setup of WSL and OpenFOAM heals itself and names its causes | in work: 8w/setup-r1-resilience |
| FR-228 | P2 | SU2: one decision and a one-day spike | superseded: stage 0 done (XS r1); continues as the SU2 round on 8w/su2-r1-section-mesh (Ruling 441 D2) |
| FR-240 | P2 | `SPIKE-AZ-BATCH-SPOT`: does a solve survive on Azure Batch spot nodes? | blocked by the first Azure run |
| FR-241 | P2 | Stop and keep | ready |
| FR-242 | P2 | Far-field sensitivity on a high-aspect and a swept wing | blocked by a free machine for the solver |
| FR-243 | P2 | The solver's distro updates its own packages unattended | in work with 8w/setup-r1-resilience (Ruling 441 D4) |
| FR-285 | P2 | The 3D results chart joins runs of different meshes in one series | ready |
| R-51 | P2 | Family wings at 15 to 30 % tip share, meshes only | ready |
| R-58 | P2 | The STL export reports 0.41 mm where 0.013 mm is measured | ready |
| polar-foil | P2 | Solve foil.cfdw at 12, 16 and 20 knots (XS r3) | blocked by a free machine |
| FR-245 | P3 | The mesher sizes the domain by the largest section chord | blocked by its trigger (a refused wing) |
| FR-246 | P3 | The CLI stages an unstructured mesher for a 3D wing | ready |
| FR-289 | P3 | A saved run does not show its mesher and mesh revision | ready |
| FR-290 | P3 | With the SU2 backend the CLI takes the mesher flag and does not honour it | ready |
| FR-295 | P3 | `cfd-run harvest` reads the compared file without a bound | ready |
| FR-304 | P3 | Four faults of the SU2 emitter | ready |
| FR-305 | P3 | The self-test of SU2 stage 0 does not catch four kinds of change | ready |
| FR-354 | P3 | The drag from lift of the lattice is about 1 % low, on every wing | blocked by the next version of the method (Ruling 442) |
| R-05 | P3 | Closing or deleting a run says 'no such run' under a lasting hold | ready |
| R-24 | P3 | A true separation criterion | ready |
| gpu-solver | P3 | 3D runs on the graphics card | blocked by the x64 PC, mid-January |
| live-five-speed-sweep | P3 | The real five-speed sweep that was prepared and not run | blocked by a free machine |

### Studio and /solve

| Id | Priority | What | State |
|---|---|---|---|
| FR-207 | P1 | The `/solve` setup is a four-slot form, not an interrogation | ready, large: specified (ST r2, r2e) and designed (ST r3a); build ST r3 not started; waits for ST r6, which holds the same file |
| R-13 | P1 | Words beside the lowest speed; correct AR-02 of batch 39 | ready |
| R-26 | P1 | The notebook's take-off takes the one function of Ruling 438 | in work: 8w/tv-r3-studio and ST r6 |
| R-28 | P1 | Compare without a brief judges every wing against the surf preset | in work: 8w/tv-r3-studio (Inferred) |
| R-31 | P1 | The Live GPU preview clamps a stated depth in silence | in work: 8w/tv-r3-studio (bd8c384bb); on main still LiveGpuLbmSimulator.cs:720 |
| ST-r6 | P1 | One take-off speed everywhere; a verdict at the speeds of the brief | in work: 8w/st-r6-joint-mends, 8w/joint-8 |
| free-drag | P1 | Free rail drag: 16 % of frames above 100 ms; p95 130 to 132 ms in the last two joins | ready after FR-037 (Ruling 442 D2) |
| FR-205 | P2 | On no pick, the "review only" action promotes a revision | partly: preview no longer promotes (ST r1); not cleared when the foil closes (ST r3) |
| FR-216 | P2 | A mesh failure gives wrong advice and loses the check's name | partly: MS r1 and MS r2 done; the Run area still has to name the failed checks (ST r3) |
| R-01 | P2 | A 3D view opened after the Plan view stays at 'Drawing...' | ready |
| R-06 | P2 | The leading-edge radius readout is 1.9 to 4.5 % off | ready |
| R-21 | P2 | A sample's drag and glide say which water cleanness is assumed | ready |
| R-25 | P2 | Two 'not trimmed' assertions in the section tab | in work: 8w/tv-r3-studio |
| R-27 | P2 | Mark which goals the person set | in work: 8w/tv-r3-studio |
| R-29 | P2 | Limits of Workbench itself are named as such | in work: 8w/tv-r3-studio (260e3d2e4) |
| R-36 | P2 | Compare shows newtons or kilos beside coefficients; Notebook taper on the chord before the rounding | ready; NotebookWorkspaceView.axaml.cs:634 on main still divides by the tip frame chord |
| R-50 | P2 | Five rewrites pass the lint of the unvalidated drag | ready after ST r6 |
| R-56 | P2 | An empty white box over the 3D view; a missing character before 'Slice' | ready: the hand test |
| ST-r3-punchlist | P2 | Punchlist 8 to 11, 13, 14, 16, 17: pinned setup card, binding limit on no pick, run status, close guard | blocked by ST r6; part of the /solve build |
| ST-r4 | P2 | First-run steps, a grouped rail, a council button (punchlist 19, 21 to 24, 28, 29) | blocked by ST r3 |
| hand-test | P2 | Hand test of the whole app with screenshots by the Coordinator | blocked by the join of CN r4c |
| root-chord-line | P2 | One quiet line that compares the root chord with real wings | ready: specified by Ruling 419, never built |
| sweep-left-P2-P3 | P2 | The rest of the list of invented values, rows 15 to 47 | blocked by TV r3 and ST r6 |
| FR-255 | P3 | The degree sign is missing in six named strings | ready |
| R-22 | P3 | BuildFromUnifiedSamples has no caller: delete | ready to check: src now has 7 hits of the name |
| R-32 | P3 | The preview uses the root's depth for the whole wing | ready |
| R-61 | P3 | /edit holds the window about 130 ms, undo about 65 ms; a preview computed on the window's thread | ready after FR-037 |
| diag-panes | P3 | Old search aid for an empty Properties panel | waits for the user: do you still see it? |

### Carried over from rev1 and rev2

| Id | Priority | What | State |
|---|---|---|---|
| FR-006 | P1 | Each run writes its own times and memory figures | in work: 8w/fr006-run-telemetry |
| FR-014 | P1 | Two very large program files slow every change | blocked by the Studio rounds |
| FR-037 | P1 | The freeze at the first switch back to Studio | in work: 8w/fr037-switch (204 to 15 ms reported) |
| FR-083 | P1 | Adaptive mesh spacing, so that fewer wings are refused | partly: eight outlines and 88 family wings measured on main; the remedy is MS r5, 8w/ms-r5-surface |
| FR-091 | P1 | Section drag above Reynolds 1,000,000 is checked against nothing | ready: flagged drag is on main (c79d7254a); the study is open |
| FR-012 | P2 | Dragging a rail point is slower than the agreed target | blocked by a quiet machine; P1 with the free-drag round (Ruling 442 D2) |
| FR-018 | P2 | Export to CAM opened and measured in a CAM program | held by the user until candidate foils have high confidence |
| FR-022 | P2 | Text size, layout jumps, help menu, a place for checks | ready: re-check on today's app |
| FR-026 | P2 | Arrow-key steps in number fields; picking points that overlap | ready |
| FR-027 | P2 | Borders between the parts of the program | blocked by FR-014 |
| FR-029 | P2 | Complete software notices, checked automatically (pulled forward by Ruling 441 D7) | ready, no branch found |
| FR-033 | P2 | Early promises never built: alternatives, compare with an old version, ranking | ready: mark built, wanted or dropped |
| FR-035 | P2 | December test and measuring gaps | ready: check each against today's code |
| FR-039 | P2 | Installer with a signature | held by the user until a good release candidate |
| FR-046 | P2 | A wing view can lag one step behind while a section changes | ready: reproduce once more |
| FR-078 | P2 | Rounded-tip structured mesh, implementation | in work: 8w/ms-r4-closing-tip |
| FR-048 | P3 | What the model companies keep of what you send | ready |
| FR-058 | P3 | Row proposed in rev2, never decided | ready: not examined here |
| FR-065 | P3 | Two solver settings chosen for convenience, never tested | blocked by a free machine |
| FR-085 | P3 | Row proposed in rev2, never decided | ready: not examined here |
| FR-087 | P3 | Tests that can fail by chance under load | ready |
| FR-093 | P3 | Watch row: a timing met alone | watch |

### Tools, tests, governance

| Id | Priority | What | State |
|---|---|---|---|
| FR-218 | P1 | The PII gate is green while a public repository holds six Windows home paths | partly: gate on main (joint 10); the history rewrite is approved and not run |
| FR-355 | P1 | Sixteen comparison helpers of the tests let "not a number" pass | in work: 8w/fr355-on-joint10 (Ruling 442 makes it P1) |
| history-rewrite | P1 | Rewrite the public history; delete 4 tags and 8 merged branches with it | ready: dry run passed, all answers given; needs about 75 minutes with no writer |
| FR-219 | P2 | Governance records stopped on 2026-12-21 and no backlog can be trusted | partly: kind/status check on main; this register itself is stale again (see reconciliation) |
| FR-229 | P2 | The accepted architecture document describes a product that no longer exists | partly: GV r2, r2b, r3a to r3c part A done; GV r3c part B not started; ADR-0021 still proposed |
| FR-244 | P2 | The PII gate passes a home path with no drive prefix that names an account | partly: the range gate judges new commits (joint 10); the old tree needs the rewrite |
| FR-291 | P2 | The rulings register is rotated | partly: volumes can be read and split (GV r3g); the split is due at 2 MiB, the file is 1.43 MB |
| FR-311 | P2 | `coord-core.py regen` is tied to no commit | ready |
| FR-312 | P2 | The readiness ring trusts a built program by its age | ready |
| FR-349 | P2 | The dispatch gate still counts build tracks, and the slot script stands outside the repository | ready |
| GV-r3c-B | P2 | Backlog close-out check, Windows-only scan of documents (assumed FR-309), Azure follow-ups (assumed FR-308) | ready; needs the tree alone |
| R-41 | P2 | The flaky check StudioViewport_CompositionThreadConcurrentRender waits for its reader | ready; not checked on 8w/gv-r3j-* |
| R-62 | P2 | The merge-driver installer takes the Store's fake Python | in work: 8w/merge-driver-python |
| R-63 | P2 | join-ring --self-test inherits the hosted-run variable | in work: 8w/gv-r3k-repeat (Inferred) |
| FR-234 | P3 | Proof captures are 61 % of the repository | partly: size gate on main; the 13 MB grid leaves with the history rewrite |
| FR-235 | P3 | Nothing keeps a new proof folder from having no script | ready |
| FR-247 | P3 | A wall budget asserted in a test has no recorded margin | ready |
| FR-265 | P3 | Mesh points are not compared across the three platform builds | ready |
| FR-279 | P3 | `tools/check-copy-ids.py` does not see a COPY row that differs from the string of the constant it names | ready |
| FR-280 | P3 | Citations from one document into another give a line and no quoted words | ready |
| FR-288 | P3 | The status gate does not read a sentence across a line break inside a paragraph | ready |
| FR-292 | P3 | The raised limit and the headroom check are offered to the pack source | ready |
| FR-301 | P3 | `check-docs.py` does not compare a fresh derive with the committed index | ready |
| FR-302 | P3 | The PII pattern takes one flag letter only | ready |
| FR-314 | P3 | No test notices when the time limit on the process list is removed from `tools/join-ring.sh` | ready |
| FR-315 | P3 | No test notices when `check_join_order` stops reading the live `join.json` | ready |
| FR-316 | P3 | `run-verify-gates.py` runs twice in one join | ready |
| FR-338 | P3 | FI-E41 cites the wrong line for the proof operation-limit code | ready |
| R-40 | P3 | The write-guard hook is missing in .claude/settings.json | waits for the user |
| R-42 | P3 | The app's audit log has no size limit or rotation | ready after FR-006 |
| pack-improvements | P3 | Nine tool improvements for the shared pack | waits for the user: push and merge in ai-forward (branch cfd-workbench/tool-improvements) |
| wave2-store-notes | P3 | Loose ends of file saving from October | ready: check once |
| work-copies | P3 | 142 worktrees on the disk | ready after the rewrite: the safe clean-up |
| x64-proof | P3 | Checks and SU2 questions on the x64 PC | blocked until mid-January |
| three-reviews | none | Three free large reviews | waits for the user, after the waves |

### Azure

| Id | Priority | What | State |
|---|---|---|---|
| AZ-r1 | P1 | Azure Burst on a fake, then two proof runs | in work: 8w/az-r1-burst; nothing sent, $0 spent |
| R-47 | P1 | AZ r2: the Burst button, six slices | blocked by AZ r1's join and the section run (Ruling 443 D8) |
| azure-host | P2 | Host VM for work and for a clean install, with chat skill and setup questions | blocked by Burst first, by the user's order |
| clean-computer | P3 | First setup on a computer that never had the solver | blocked by the Azure host |
| p2p-offload | P3 | Another laptop on the network as the solver | blocked: decide after Azure |

### Live GPU preview

| Id | Priority | What | State |
|---|---|---|---|
| FR-249 | P1 | The Live GPU lattice has one aspect ratio whatever the wing's | ready |
| FR-250 | P2 | The reversal test is a skin-friction expression with no source | ready |
| FR-251 | P2 | The steady drag is fitted on the difference of squares and applied to the square of a difference | ready |
| FR-252 | P2 | The CPU route draws vortex clouds from constants that always pass the threshold | ready |
| FR-253 | P2 | Live GPU has no device-loss query and no dispatch result | ready |
| FR-254 | P2 | The Live GPU speed figure starts at a constant 120 before any measurement | ready |
| FR-324 | P2 | The Live GPU draws a fallback cavitation pocket without a crossing from the screen | ready |
| FR-326 | P2 | The Live GPU limits sentence omits the lattice’s operating limits | partly: 04a5c6277; the receipt of ST r1c lists it as open |
| FR-327 | P2 | The managed fallback draws a vortex ribbon from constants | ready |
| FR-328 | P2 | The Live GPU labels a wing lift coefficient Cl and names a mode for separation it does not compute | partly: the lift label done; the mode title is still 'Pressure & Separation' in src |
| FR-330 | P2 | The managed fallback reports constant throughput and frame time | ready |
| FR-341 | P2 | A Live bundle title still gives a circulation unit to a qualitative ribbon | ready |
| FR-342 | P2 | A Live pressure-recovery pin retains a Cf,x value | ready |
| FR-343 | P2 | The Live pressure tooltip also changed the text for solved slices | ready |
| FR-344 | P2 | The wall-shear tooltip promises signs of flow reversal on the Live tier | ready |
| FR-345 | P2 | The Live GPU reader scan removes its solved-flow exception from every file | ready |
| LG-r2 | P2 | Second review of the preview and acceptance of ADR-0021 (still proposed) | ready: ST r1b and ST r1c are on main |
| FR-256 | P3 | The pocket fallback draws pockets where the screen is not tripped | ready |
| FR-257 | P3 | The Live GPU depth is fixed at 0.45 m and the lift has no depth term | in work: 8w/tv-r3-studio (bd8c384bb takes the depth of the brief) |
| FR-258 | P3 | The side-force formula holds neither term that its comment names | ready |
| FR-259 | P3 | Preconditions before any lattice force is shown as a number | ready |
| FR-260 | P3 | The velocity field of the 2D slice mixes lattice and low-order values | ready |
| FR-261 | P3 | The Live GPU stop after the confirm record has no lock across processes | ready |
| FR-262 | P3 | The simulator interface's default drops the yaw | ready |
| FR-263 | P3 | The domain text of the Live GPU proposal differs from the voxelizer | ready |

### Accuracy studies and optimizer

| Id | Priority | What | State |
|---|---|---|---|
| R-12 | P1 | Lattice repair: what its design tests first | blocked by XS r12, 8w/xs-r12-section-rans |
| R-07 | P2 | One function sums a drag and refuses a missing part (Ruling 427) | ready |
| R-19 | P2 | Our own 2D RANS on TN 1945 sections | blocked by XS r12 or the first burst |
| R-23 | P2 | Accept stays enabled for a result marked 'Not comparable' | ready |
| R-30 | P2 | The beam estimate reads the projected span of a gull | ready |
| R-54 | P2 | Smaller section study or end XS r12 | waits for the Owner after runs 1b and 2a (Ruling 443 D9) |

### Geometry, sections, import

| Id | Priority | What | State |
|---|---|---|---|
| FR-236 | P2 | `SPIKE-STEP-IMPORT-NURBS`: can a STEP file's NURBS surfaces be read well enough to import a foil? | ready |
| FR-237 | P2 | 3DM import spike: can a Rhino 3DM file be read well enough to import a foil? | ready |
| FR-248 | P2 | `docs/specs/foildsl.md` is titled 4.0 and in review | ready |
| FR-268 | P2 | Hand edits of the FoilDSL source as a transacting editor | ready |
| FR-269 | P2 | Foil spec, Test Architect F-R1 (Blocker) | ready |
| FR-270 | P2 | Foil spec, Computational Geometry a | ready |
| FR-271 | P2 | Foil spec, Computational Geometry b | ready |
| FR-272 | P2 | Foil spec, Data and Persistence N1, open in part (Blocker, Inferred) | ready |
| FR-273 | P2 | Foil spec, UX Researcher: the notes-copy switch has no home and no flow in Part B. The rule is decided by Ruling 388 | ready |
| FR-274 | P2 | Foil spec, Privacy P-1 (Major) | ready |
| FR-275 | P2 | Foil spec, Privacy P-2 (Major, Inferred) | ready |
| FR-276 | P2 | Azure spec, Security (Major) | ready: text of the specification |
| FR-277 | P2 | Azure spec, Data and Persistence (Major, Inferred) | ready: text of the specification |
| FR-296 | P2 | Saved outlines for reuse, My outlines | blocked by ST r2d (Studio files); contract written |
| FR-297 | P2 | A shape that FoilDSL cannot hold is named and kept | ready |
| FR-298 | P2 | Editing the camber line in Section mode | ready; contract r10/st-r2d.md written; needs the Studio files free |
| FR-299 | P2 | FoilDSL grows to hold imported foils, one admitted extension at a time | blocked by a real import (Ruling 406) |
| section-workbench-2d | P2 | Tune a foil section on its own, then save it | ready: one specification |
| FR-238 | P3 | `SPIKE-FUSION-TIMELINE-PY`: can a Fusion script rebuild a foil as a timeline of features? | blocked: no Fusion seat |
| FR-239 | P3 | `SPIKE-SHAPE3D-FORMAT`: may the Shape3d format be read, and how? | blocked: terms of the format first |
| FR-266 | P3 | Part C of the Azure and foil-import specs is cleared before any UI build | blocked by the Azure and import screens |
| FR-278 | P3 | Profile assets by content identity | ready |
| FR-281 | P3 | The up, aft and mirror choice of an imported foil is not settled | ready |
| FR-282 | P3 | Part B of the Azure and foil-import specs has no archetype signatures | ready |
| FR-306 | P3 | The second end rule of `SectionEdits.Move` is reached by tests only | ready |
| FR-307 | P3 | The project format token does not step when a stored member takes a value that the build before cannot read | ready |
| FR-335 | P3 | The station-count refusal has no copy check | ready |
| FR-336 | P3 | An older build may call a project needing the geometry recount damaged | ready |
| FR-337 | P3 | Geometry calibration misses made foils and lets the recorded operations member move | ready |
| tip-cap-smooth | P3 | The rounded tip cap can leave a crease | blocked by MS r4 |

### Rider notes

| Id | Priority | What | State |
|---|---|---|---|
| rider-store | P2 | Rider notes store: 1 to 10 ratings, conditions, smoothness, turning | proposal v4 on 8w/rider-store-proposal; waits for five answers |

### Still listed, but done, ruled or double (54)

Close these in the register. "Done" rests on the join text unless the rev5 review names the row.

| Id | Priority | What | Why it can close |
|---|---|---|---|
| FR-007 | P1 | Desktop harness in CI | done: GV r3j c7e66f45e |
| FR-043 | P3 | Default model | answered by the user 2026-12-31; AssistantContracts.cs:195 already has claude-fable-5-2 |
| FR-045 | P3 | December questions to the user | answered by the user 2026-12-31 |
| FR-196 | P1 | A Live GPU hand-off pre-fills `/solve` and skips the speed and angle questions | done: ST r1, 0cd35ca3b |
| FR-198 | P1 | A locally computed cavitation crossing blocks a council pick only if a model cites it | done: CN r1 aa39c80b8 and ST r1b 64de8917b |
| FR-199 | P2 | Screening always uses salt water at 15 °C | done: ST r2f 017116e26, CLI ad10335ef (joint 10) |
| FR-200 | P2 | On adapted tips the solved shape differs from the designed shape, undisclosed, and by an unmeasured amount | done: MS r3 23a0e3a69, 24aad05ad (joint 11) |
| FR-201 | P2 | The mesh identity rule is broken | done: MS r1 db183a4b1, MS r2 b41c10583 |
| FR-202 | P2 | A wing whose X extent exceeds 1.2 root chords fails the domain gate by construction | done: 54f7fd0ec |
| FR-204 | P1 | The optimizer frees thickness under a structural proxy that ignores thickness | done: OP r1 2a2c3abea, r2a acffa03ff, r2b b94cefa2a |
| FR-206 | P2 | Live GPU prints a blended lift number to four decimals with no qualitative label | done: ST r1b 64de8917b |
| FR-210 | P1 | A lost solver stdout lets two `Converged` criteria pass unevaluated | done: 007beeeca, 95bf51236 |
| FR-211 | P1 | The timeout branch skips the in-distro kill; cancel never asks the solver to write | done: a3ab698ae, 1ffcbcdc4, RL r1b 95bf51236 |
| FR-212 | P2 | No solve exclusion across processes | done: 534e084d1 (joint 4b) |
| FR-213 | P2 | Preflight runs late | done: 42b0ce680, 532d19d79 |
| FR-215 | P2 | The time estimate has two definitions; no remaining time is shown | done: e2d1dd51d, 1cdc283af |
| FR-220 | P3 | Receipts print the unit "1" | done: 9e410141a |
| FR-222 | P2 | A missing stage-4 reply stops a run that stage 4 cannot change | done: CN r1 aa39c80b8 |
| FR-223 | P2 | The goal seeker's default budget is not a search | done: closed by Ruling 387 K-15 |
| FR-224 | P3 | The `vlm-checked` rung is stamped by the tier that searched | done: OP r1 2a2c3abea |
| FR-226 | P2 | A single `/solve` never consults earlier runs | done: dafdfc66a (joint 4b) |
| FR-230 | P2 | Two accessibility blockers are Inferred and no native proof exists | set aside by the user, 2026-12-29 (no accessibility focus) |
| FR-231 | P3 | A mesh route known to fail is still the CLI default | done: MS r1 db183a4b1 |
| FR-232 | P3 | An `assume:` outlived its trigger | done: GV r1 b8cb64d3c; no such line in src |
| FR-286 | P3 | Git Bash does not start inside the Codex sandbox on this machine | done: GV r3c part A 92718811c |
| FR-293 | P2 | Thicken or thin a section in "edit a section" | done: ST r2b b94cefa2a |
| FR-294 | P2 | The camber line in the section and side views | done: ST r2b b94cefa2a |
| FR-317 | P1 | Council proposal and compilation. A designer can request a wing the application can certify, yet a seat cannot submit that design through the available fields | done: CN full grammar efd09ece6 |
| FR-321 | P1 | The Live GPU slice uses an estimated angle and pressure in place of the station values | done: 9b3366209 |
| FR-322 | P1 | The Live GPU slice’s 55%/45% pressure mix has no decisive check | done: 9b3366209 |
| FR-323 | P1 | With no strips, the Live GPU screen scales the angle by 0.84 | done: 9b3366209 |
| FR-325 | P2 | The Live GPU draws force arrows beyond the scope of its estimates | done: e1b133616 |
| FR-329 | P2 | The Live GPU headline shows two lift decimals without a hardware and managed comparison | done: 04a5c6277 |
| FR-340 | P1 | A Studio reply can borrow a number from a count of met targets | done: ST r1c 64ec35b41 (Inferred from the join text) |
| FR-346 | P2 | The optimizer’s unsizable-start refusal leaves the designer without the sizing code and the ways on | done: OP r2b 0cfe6e254 (Inferred) |
| FR-347 | P2 | The optimizer cannot take a person-stated deflection limit | done: OP r2b 0cfe6e254 |
| FR-348 | P3 | A wait on a log line can end on a line of an earlier run | done: GV r3f edde793f5 |
| FR-350 | P2 | Nothing runs `tools/join-ring.sh --self-test` | done: GV r3f edde793f5 |
| FR-351 | P3 | Four Python tools build without looking for the hold of a join | done: GV r3f 53b251e42 |
| FR-352 | P3 | Only the two ring scripts print the way back after a red check behind the derive | done: GV r3f 53b251e42 |
| R-10 | P2 | Analysis in two parts in CI | done: GV r3i b636ce840 |
| R-11 | P1 | Spaced and open quotations reach no model | done: 5f947b466 (join 66c7b5d14) |
| R-15 | P2 | STEP of a rounded tip measured in two CAM systems | held by the user (CAM); same as FR-018 |
| R-16 | P1 | 'AR above 8.5 and no more than 11' is read as a tip chord limit | done: 5f947b466, CN r5b a372558df |
| R-37 | P1 | First switch back to Studio freezes the window | in work: 8w/fr037-switch |
| R-38 | none | FR-006 without a minidump | ruled, Ruling 442 D5 |
| R-39 | none | Council bound 8n calls, money stop by the person | ruled, Ruling 442 D3 and 443 D2 |
| R-43 | none | CN r7 repeats after a lost connection and a cut reply | ruled, Ruling 443 D2 |
| R-45 | none | Closing-tip mesher cleared as a spike | ruled, Ruling 443 D5 |
| R-48 | none | A missing council confidence | ruled, Ruling 443 D3: not judged, never 0; build in TV r3 |
| R-49 | none | Which mesher a wing gets | ruled, Ruling 443 D4: not switched on |
| R-52 | P2 | Plants for the two 'not trimmed' assertions | same as the earlier row |
| R-57 | P3 | The arrow in 'Slice' has no glyph; the card covers the colour scale | same place as the row above |
| R-59 | none | Bell, Tapered and Elliptical fail in the new mesher | ruled, Ruling 443 D5; work in the row on the flat tip face |
