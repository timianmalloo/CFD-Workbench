---
id: coordination-eight-waves-rev3
title: "Coordination plan - the eight waves after forensic review rev3"
type: plan
status: proposed
owner: "@timianmalloo"
tags: [coordination, worktrees, parallelism, forensic-review, openfoam, meshing, council, su2]
links:
  - { to: forensic-review-rev3-backlog, rel: implements }
  - { to: forensic-review-rev3, rel: relates-to }
  - { to: ui-review-studio-solve-and-shell, rel: relates-to }
  - { to: coordination-continuation-2026-12-29, rel: relates-to }
review-by: "2027-01-28"
summary: >-
  The division of work for the eight waves that follow forensic review rev3: eight path-owning tracks in three
  rounds, at most four writers of which two may build, with one join, one solver and one Desktop focus at a time.
  A Fable 5.2 Owner at xhigh rules every decision, an Opus 5.6 Coordinator verifies and orders joins, and tracks
  run on Claude Code, with Grok for physics and solver reads, Codex for bounded authoring and two measured reads
  (Ruling 384), and no new Antigravity work (Ruling 382). Twelve items
  need the human and are handed back.
---

# Coordination plan: the eight waves after forensic review rev3

**Result first.** Eight tracks (LG added by Ruling 381), three rounds (four for Studio). At most four writers, of which at most two build
or test. The honest shape is *not* eight parallel waves: the waves in the review are a priority order, and most of
them share files. The tracks are cut on file ownership. Joins, the 16-rank solver and the Desktop focus are each
one-at-a-time, so they are the critical path whatever the width: about 13 code joins at 17 to 19 minutes each is
some four hours of serial spine before CI waits (Inferred from recorded join durations).

**Goal state.** *Goal:* every backlog row in FR-196..FR-234, FR-083, the UI punchlist and the carried-over queue
is either joined to `main` with its named check or handed back under an Owner ruling. *Done when:* the assignment
tables below show a join commit or a ruling on every row; the final status table is emitted. *Not in scope:* a
rewrite of public git history, spending money in Azure, live model calls on the human's API keys, hands on the
x64 machine, and Narrator or accessibility work (the human's direction of 2026-12-29: "dont focus on narrator or
accessibility"; tracks add no accessibility check and remove no existing accessibility property). *Tier:* T2. *Fan-out cap:* 4 writers, 2 building.

**Inputs.** The rev3 backlog and UI critique. Also `docs/proposals/solver-resilience-and-council.md` on the branch
`proposal/solver-ai-resilience` (`e1455c46`), written by another session of the human on the same day: the Owner
and the RL, CN and XS tracks read it as a statement of intent. Ruling 378 D2 joins that commit docs-only and
unaltered; its frontmatter stays `proposed`, and XS adds one status line.

## Seats

| seat | who | session id | what it does | what it never does |
|---|---|---|---|---|
| Owner | Claude Fable 5.2, effort xhigh (a sub-agent of the runner) | `fable-owner-8w` | Rules every decision request into `docs/notes/rulings.md`, from Ruling 373. Sets acceptance bands. Decides scope cuts and hand-backs | Author track work; clear its own veto |
| Coordinator | Claude Opus 5.6 (a sub-agent of the runner, one per round) | `opus-coord-8w` | Writes each track's delegation contract from this plan. Verifies returned exit evidence by reading the diff and the state. Orders joins. Arbitrates seams. Raises decision requests | Author track work; rule on its own request |
| Runner | the invoking Claude Code session | acts as `opus-coord-8w` | Mechanics only: opens worktrees, spawns the agents the Coordinator orders, launches Grok and Codex CLI processes and records their sandbox and measures (Ruling 384; no new Antigravity work, Ruling 382), runs `conductor-join.py`, relays messages | Decide anything. A choice goes to the Coordinator; a decision goes to the Owner |
| Track agents | see **Tracks** | `<track>-r<round>` | Author inside their owned paths, in their own worktree | Edit outside owned paths; call `EnterWorktree`; rule |

The human asked for no human in the loop. The rule is: **the Owner decides everything a ruling can decide.** The
items in **Handed back to the human** are the ones a ruling cannot decide.

## Layer state

Measured on 2026-12-29 with `coord-core.py doctor`, `pack-doctor.py --json`, `git worktree list` and
`coord-core.py session list`.

| check | result | meaning |
|---|---|---|
| registry | ok - 8 pattern(s) | `.agents/artifacts.yml` exists and loads |
| merge driver | effective - `coord-regen`, `coord-register`, `defect-register` declared and registered | derived and register files merge without a human |
| leader | released (epoch 111) | no live coordinator; this plan pins one. The pin lapses after 300 s: the Runner reclaims before each join and passes the epoch that `coord leader who` returns then, never a copied one |
| heartbeat | 16 sessions on record, 0 live | no other coordinated session is running |
| requests | ok - 102 request(s), 0 open | nothing is waiting |
| lease overlap | none (0 live leases) | |
| doorbells | PASS, "not recorded" | no harness doorbell has been probed; mail is read at each brief's start, not pushed |
| worktrees | the primary only. A second tree existed from 03:41 to about 03:56 PST and is gone; its branch `proposal/solver-ai-resilience` is on `origin` at `e1455c46` | another session of the human is active on this repo today. If `main` moves, downstream tracks rebase |
| build load gate | `tools/dispatch-gate.py` prints `WAIT load=not-recorded` on this machine: it cannot read a load on Windows | the gate's count half applies (at most 2 build tracks); the load half is **not recorded**. Fixing the reader is a GV r1 row |
| harness: Claude Code | edit boundary `enforcing` (spike S5; not re-measured). Nested `Agent` spawn exercised today: works, result arrives as a later notification | qualified for `--agents` |
| harness: Antigravity | `agy` 1.6.5. A headless prompt on `gemini-4-neon-high` answered in 6.5 s today. Models listed: Neon high/xhigh, Helium high/xhigh. Hooks `observed-only`. Edit boundary not measured | **observed-only**: an Antigravity track is contained by its worktree and by the diff check at the join, not by a hook. **No new work, reads included (Ruling 382 D1).** Its cost is Not recorded |
| harness: Grok | CLI 1.0.122, model `grok-4.7` at effort xhigh. Headless run with JSON output that carries token and cost figures. Probe passed on 2026-12-29 (one turn, 4.2 s, 18,498 tokens, $0.012). Measured since, by the CLI's own cost figure: two reads, 48 claims, 43 confirmed, 0.94 USD; as author of LG r1, 140 turns and 3.57 USD, and its fix round, 86 turns and 2.42 USD; 6.93 USD in all. Edit boundary not measured | a specialist for scientific and physics work, never the gate (Ruling 382 D1). Its role does not widen: physics reads and the two LG documents, no code (Ruling 385, H-31). Read-only on `src` and `tests`, contained by its worktree and by the diff check at the join |
| harness: Codex | codex-cli 0.180.0, models `gpt-6.3-astra` and `gpt-6.2-sol` at effort high. Each answered one headless probe on 2026-12-29: exit 0, in 7 s and 5 s. The stream reports input, cached input, output and reasoning tokens and no cost. Edit boundary not measured | a delegate and never a gate (Ruling 384). `gpt-6.3-astra` authors bounded tracks, one at a time until it is qualified; `gpt-6.2-sol` gives two measured reads. The narrowest sandbox in which the named checks run; the Runner records it for each dispatch. Cost reads Not recorded |

The layer is installed **once, in the primary checkout**. Every worktree this plan opens **inherits** it;
`coord doctor` is run in each new tree to read the inherited state back, and `coord install` is never run there.

## Artifact classes

| path / pattern | class | mechanism | coordination needed |
|---|---|---|---|
| `docs/audit/audit-log.jsonl`, `docs/audit/change-log.jsonl`, `.agents/log/*.jsonl`, `.agents/requests.jsonl`, `docs/coordination/xmsg.jsonl` | register | union merge driver | **none**: append and commit; never claim |
| `docs/audit/audit-data.js`, `docs/audit/index.html`, `docs/docs-index.js` | derived | regenerated by the registered command at the join | **none** |
| `docs/lessons/defect-classes.md` | register (own driver `defect-register`) | driver | **none** |
| `docs/notes/rulings.md` | authored, single writer | only the Owner appends, through `coord decide rule`. The Runner commits each ruling to `main` before the next join | one writer |
| `docs/backlog/forensic-review-rev3.md` | authored, single writer | only GV edits it; other tracks report status in their receipt | one writer |
| `DESIGN.md` section 7 (copy record) | authored, shared by intent | each track adds rows only in its own `COPY-` range, above the current maximum of 1823 | a range, not a lease |
| `DESIGN.md` outside section 7 | authored | ST | one writer |
| test registration lists: Core `IdentityTests.cs` (about 159-182) and `CfdRunModelTests.cs:47`; Analysis `AnalysisChecks.cs` (one `groups` list); Cli `CliTests.cs:402-466`; Desktop `WorkbenchTests.cs` and `StudioDesktopTests.cs:92` | authored, append-shaped | **default: a new check goes inside an existing suite and touches no list.** Where a new suite is needed, the track appends one line; the Coordinator resolves an append/append conflict at the join by keeping both. `AnalysisChecks.cs` is the hot spot (RL, CN, OP, ST) | resolved at the join |
| everything else under `src/` and `tests/` | authored | **one owning track per file per round**, by **Tracks** and **Files lent by seam** | the ownership tables |
| `*.html` beside a changed `.md` | derived by `render-markdown.py` | re-rendered by the track that changed the `.md` | none |

Most of the contention in this repo is in the first three rows, and it needs no coordination. The real contention
is `src/CfdWorkbench.Desktop/Studio/**` (11,646 lines in one partial class) and the run pipeline. Each has one
owner for the whole plan.

## Tracks

Budgets are per round: tool calls, context ceiling, wall clock. At the context ceiling a track splits its slice or
compacts; it does not push on. A budget that fires is a defect signal to the Coordinator, not a reason to stop.
"Red then green" means the named check was observed failing before the change and passing after.

| track | owns (authored) | depends on | tier | fan-out cap | budget | exit evidence | harness |
|---|---|---|---|---|---|---|---|
| **ST** Studio, setup and shell | `src/CfdWorkbench.Desktop/**` except `SolverSetup/**`, `Results/**`, `Notebook/**` and `Sweeps/**` (no track edits those four); this includes `Studio/**`, `Run/**`, `Styles.axaml`, `ActivityRail.axaml*`, `Panes/**`, `WorkbenchController.cs`, `MainWindow.axaml.cs`. `src/CfdWorkbench.Analysis/Studio/**` except `StudioPlanRunner.cs` and `StudioSweepQueue.cs`. `src/CfdWorkbench.Analysis/LiveGpu/**`, `src/CfdWorkbench.Core/Studio/**`. Tests: `tests/CfdWorkbench.Desktop.Tests/**` except `StudioWingCouncilTests.cs`; `tests/CfdWorkbench.Analysis.Tests/Studio*` and `LiveGpu*`. `docs/specs/cli-centric-cfd-studio.md`, `DESIGN.md` outside section 7, `COPY-1900..1999` | r1: none. r1b (Ruling 385 D3): ST r1 joined; a builder, after RL r1b and MS r1 have their slots; `DESKTOP-BUSY`, no solver; it may run beside r2. r2: ST r1 joined. r3: a ruling on the FR-207 spec; CN r2 joined (row 9). r4: ST r3 joined | T1 (r1, r1b), T2 (r2 to r4) | 2 reviewers | 300 calls, 400k, 6 h | the checks named per row in **Punchlist assignment** and **Backlog assignment**, each red then green, each Desktop check run alone under the Desktop lock. Per Ruling 376 D3: each receipt records the line counts of `WorkbenchController.cs` and the `StudioWorkspaceView` files before and after; a new component (the pinned setup card, the run-status component, the first-run strip) is a new type in its own file | Claude Code, Opus 5.6 |
| **RL** Run loop | `src/CfdWorkbench.Analysis/CfdRun/**` except `CfdRunProjection.cs`; `src/CfdWorkbench.Analysis/SolverSetup/**`, `src/CfdWorkbench.Core/SolverSetup/**`, `src/CfdWorkbench.Analysis/RunSetupRefusals.cs`, `src/CfdWorkbench.Core/CfdRun/CfdRunStateMachine.cs`, `CfdRunRecords.cs`, `src/CfdWorkbench.Analysis/Studio/StudioPlanRunner.cs`, `src/CfdWorkbench.Cli/StudioSolveConsole.cs`, `tests/Shared/FakeCfdRunSubstrate.cs`, matching tests in `tests/CfdWorkbench.Analysis.Tests` and `tests/CfdWorkbench.Core.Tests`, `docs/proof/stop-run-timing/**` (r1b), `COPY-2000..2049` | r1: Ruling 375 (the chord). r1b (Rulings 383 and 385 D7): RL r1 joined; a builder, `SOLVER-BUSY` for the measurement, and `DESKTOP-BUSY` for its one Desktop check. r2: RL r1b **and MS r1** joined; Ruling 377 (the start record's home). r3: RL r2 joined | T1 (r1, r1b), T2 (r2) | 2 reviewers | 300 calls, 400k, 6 h, in r1b plus solver time | see **Backlog assignment** | Claude Code, Opus 5.6 |
| **MS** Mesher | `src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs`, `StructuredCase.cs`, `TypedCaseModel.cs`, `OpenFoamMeshLog.cs`, `MeshGateEvaluator.cs`, `src/CfdWorkbench.Analysis/CfdRun/CfdRunProjection.cs`, `src/CfdWorkbench.Cli/CfdRunVerb.cs` (round 1 only), `tests/CfdWorkbench.Core.Tests/StructuredWingMesh*`, `tests/CfdWorkbench.Analysis.Tests/MeshHashInvarianceTests.cs`, `tests/CfdWorkbench.Cli.Tests/CfdRunCliTests.cs` (round 1 only), `docs/design/adaptive-structured-wing-spacing.md`, `COPY-2050..2099` | r1: none. r2: MS r1 joined (FR-201 before any node moves) **and RL r2 joined** (the pre-check call). r3: MS r2 joined | T1 (r1), T2 (r2, r3) | 2 reviewers | 350 calls, 400k, 8 h plus solver time | see **Backlog assignment** | Claude Code, Opus 5.6 |
| **CN** Council | `src/CfdWorkbench.Analysis/WingDesign/**`, `src/CfdWorkbench.Core/WingDesign/**`, `src/CfdWorkbench.Analysis/Assistant/**`, `src/CfdWorkbench.Core/Assistant/**`, matching tests, `tests/CfdWorkbench.Desktop.Tests/StudioWingCouncilTests.cs`, `docs/proof/wing-council-benchmark/**`, `COPY-2100..2149` | r1: none. r2: CN r1 joined | T1 | 2 reviewers | 250 calls, 400k, 5 h | see **Backlog assignment** | Claude Code, Opus 5.6 |
| **OP** Candidates | `src/CfdWorkbench.Analysis/Optimization/**`, `src/CfdWorkbench.Core/Results/**`, `src/CfdWorkbench.Core/OptimizationRecord.cs`, `src/CfdWorkbench.Core/DiscrepancyRecord.cs` (new), `src/CfdWorkbench.Analysis/Compare.cs`, matching tests, `COPY-2150..2179` | r1: XS r1b joined clean (the Codex qualification, Ruling 384), and RL r1b and MS r1 have their builder slots (Ruling 383). r2: RL r2 joined (FR-209 hooks the terminal record) | T1 | 1 reviewer | 200 calls, 300k, 4 h | see **Backlog assignment** | r1: Codex, `gpt-6.3-astra` at effort high, after XS r1b has joined clean; Claude Code, Sonnet 5.6, if the qualification fails. r2: Codex after OP r1 has joined clean, else Sonnet 5.6 (Ruling 384) |
| **GV** Governance and documents | `tools/check-proof-pii.py`, `tools/check-docs.py`, `tools/dispatch-gate.py`, `tools/check-architecture-docs.py` and `tools/check-proof-size.py` with its list (Ruling 382), `docs/lessons/defect-classes.md` (r3), `docs/proof/win-smoke-reverify/*.json` (scrub), `docs/backlog/**`, `docs/coordination/continuation-*.md`, `docs/architecture/**` except `azure-*.md` and `foil-import-*.md`, `docs/architecture.md`, `src/CfdWorkbench.Analysis/Studio/StudioSweepQueue.cs` (one line), in r2 one line of `docs/plans/test-cost.md` and the `review-by` line of accepted ADRs past review (Ruling 380), in r2b (Ruling 381) `docs/adr/` 0012 (frontmatter), 0014, 0015, 0016, 0017 and `gpu-solver-time.md`, with 0002 read only, and 0003 and 0004 only to restore a removed line (Ruling 382 D6), in r3a (Ruling 385, H-01 to H-03) `docs/adr/0002-*.md` and `docs/architecture/cfd-studio.md`, in r3 the clauses of ADR-0014 that Ruling 385 names (H-10, H-12), `docs/specs/cfd-workbench-v1.md:1135` and the FR-206 note's status, and in r3 only: `Directory.Packages.props` (new), every `.csproj`, lock files, `THIRD-PARTY-NOTICES.md`, `.github/workflows/tests.yml` | r1: none. r2: GV r1 joined **and reviewed clean** (the Antigravity qualification gate). r2b: GV r2 joined (Ruling 381). r3a: none; it runs first, because it holds the next joins, and it takes no builder slot. r3: GV r3a joined; **no code track open**; CN r2 and OP r2 joined, for the two council and wing architecture documents (Ruling 381 D4). Open with the Owner: r3 in two rounds, the rows that wait on nobody now and the rest last and alone | T1 | 1 reviewer | 250 calls, 400k, 5 h | see **Backlog assignment** | r1, r2: Antigravity, Gemini Neon high and Helium xhigh (both joined). r2b (joined, `55dfb2c0`), r3a, r3: Claude Code, Opus 5.6 (Ruling 382). The Coordinator may cut the tool code of r3 (the listing and tolerant modes of the citation tool, the close-out check) as a branch of its own on Codex, after OP r1 has joined clean; the documents stay with Opus (Ruling 384) |
| **XS** Specs and spikes | `docs/proof/su2-stage0/**`, `docs/plans/su2-*.md` (r1c, Ruling 383), `docs/proof/polar-smoke-2026-12/**`, `docs/specs/azure-*.md`, `docs/specs/foil-import-*.md`, `docs/architecture/azure-*.md`, `docs/architecture/foil-import-*.md` (Ruling 380 D3), `docs/proposals/**` status lines and, in the r2 fix round, one dated correction note under each status (Ruling 382, F-16) | r1 (SU2): Ruling 374; no part runs before the script carries Ruling 382 D3. r1b (follow-ups) and r1c (the plan document): XS r1 joined (Ruling 383); neither takes a builder slot. r2 (specs): GV r1 clean. r2 fix round: the six reports and Ruling 382 D4. r2 fix 2, the last (Ruling 386 D1): the seven re-read reports; no builder slot. r3 (polar): ST r1, RL r2 and MS r1 joined | T1 | 2 reviewers | 200 calls, 400k, 6 h plus solver time | see **Backlog assignment** | r1, r3: Claude Code, Sonnet 5.6. r1b: Codex, `gpt-6.3-astra` at effort high, its qualifying task (Ruling 384). r1c: Claude Code, Opus 5.6 (Ruling 383). r2: Antigravity, Gemini Neon xhigh (blocked at its gate). r2 fix round: Claude Code, Opus 5.6 (Ruling 382). r2 fix 2: Claude Code, Opus 5.6, on the same branch in new commits (Ruling 386). XS r2 yields its slot first when slots are short. Per Ruling 374 D4 the SU2 compile takes a builder slot and the tutorial runs take `SOLVER-BUSY` |
| **LG** Live GPU decision record (Ruling 381 D5) | `docs/adr/0021-live-gpu-preview-tier.md`, `docs/reviews/live-gpu-tier-review.md` and their views. Read-only on all of `src/**` and `tests/**`; no build, no lock, no solver | r1: none. The closing edit (Ruling 385 D6): the named lines only, then a docs-only join with the ADR proposed. r2: ST r1b joined; the as-built lines brought to that commit. The request to accept the ADR: LG r2 done, the controls of Ruling 385 D4 named in the ADR by test name, and the three reads done | T2 | 3 readers | 150 calls, 3 h, one headless run; closing edit 25 calls, 30 min | see **Backlog assignment** | Grok CLI, `grok-4.7` at xhigh |

### Files lent by seam

| file | lent to | for | when |
|---|---|---|---|
| `Desktop/WorkbenchController.cs`, `MainWindow.axaml.cs` (ST) | RL | FR-197's start-up recovery call | round 2, while ST only writes a spec |
| `ICfdRunSubstrate.cs:417-433` (RL) | nobody: RL authors the gate-side chord edit itself | FR-202, gate side by Ruling 375 | round 1 |
| `MeshGateEvaluator.cs:50-56` (MS) | RL | the evaluator version constant 3 to 4 and its comment (Ruling 375 D5) | round 1 |
| `StructuredWingMesh.cs` (MS) | RL | only to expose the root chord, if needed; no node moves, shown by the mesh hash invariance tests (Ruling 379 D2) | round 1 |
| `Results/ResultsWorkspaceView.axaml.cs` 854-858, 960, 998 and 1010; `Results/ResultsFieldCanvas.cs:817`; any other line of the two that prints a number of a Live GPU bundle, 976 and 1021 among them (no track) | ST | the Live GPU case and the null case only (Ruling 385 D3) | ST r1b |
| `tools/solver_time/RootSection/Program.cs:15` and `:46-52` (no track) | RL | the distro comes from `RouteCatalogue`, not a literal (Ruling 385 D7); the mesh step gets the section's chord (Ruling 383, G-12). The expected hashes at 16-18 are not edited | RL r1b |
| `docs/design/cfd-run-pipeline.md` lines 67, 433, 630-636 and 700 | RL | the cancel sequence as the code does it, with the measured bound; what the structured route guarantees (Ruling 383, G-15); the two lines that describe the write-now switch and the cancel event (Ruling 385 D7) | RL r1b |
| `docs/notes/solver-security-right-size.md`, one dated amendment section at its end; rows M1 and M7 are not edited | RL | a Stop sends no write-now signal (Ruling 385 D7) | RL r1b |
| `Run/RunWorkspaceView.axaml.cs:647-648`, the statement that sets `TurbulenceBoundingText`, with its one Desktop pin (ST) | RL | a null count reads Not recorded, never blank and never 0 (Ruling 385 D7) | RL r1b |
| `CfdRunProjection.cs:108` and one arm at 144-152 (MS) | RL | `CanResume` follows the resume gate; an advice line for lost output (Ruling 383, G-13 and G-04) | RL r2 |
| `StructuredWingMesh.cs` (MS) | RL | only to expose the largest section chord; no node moves, shown by the mesh hash invariance tests (Ruling 383, G-09) | RL r2 |
| `MeshGateEvaluator.cs:50-56` (MS) | RL | the evaluator version 4 to 5, with one comment line (Ruling 383, G-09) | RL r2 |
| `StructuredWingMeshTests.cs:289-308` (MS) | nobody: a file lent for a named edit carries the tests that pin that edit (Ruling 383, G-16) | MS owns these lines as pins | from MS r1 |
| `CfdCasePipelineService.cs` (RL) | nobody: RL adds the one call | FR-083 step 0 pre-check supplied by MS in Core; FR-200's record field | RL r2 exposes the call site; MS r2 fills it |
| `CfdRunRecords.cs` (RL) | MS | FR-200's deviation field | round 3 |
| `Cli/CfdRunVerb.cs` and `CfdRunCliTests.cs` (MS in round 1) | RL | FR-212, FR-226, and the harvest with no solver log (Ruling 383, G-03) | round 2 on |
| `StudioWorkspaceView.Wing.cs:1373` (ST) | nobody: ST deletes the seawater sentence, in the commit that passes the brief's water and not before (Ruling 382, F-21) | FR-199 | ST r3, after CN r1 joined |
| the FR-206 decision note under `docs/notes/`; the `DESIGN.md` section 7 rows of strings ST changes | ST | FR-206; changed strings keep their existing row | round 1 |
| the FR-206 decision note (ST) | GV | marked promoted, so the limits have one home (Ruling 381 D5) | GV r3, after ADR-0021 is accepted |
| `CaseRevisionTests.cs:55` | MS | FR-201's revision pin | round 1 |
| `WingGoalSeekVerb.cs:335`; the council spec rows that P1, P3 and P4 change | CN | the shared evaluation default; the spec follows the code | round 1 |
| `StudioWorkspaceView.Wing.cs:1236` and `:626` (ST) | nobody: ST passes the brief's water and uses the shared evaluation default | FR-199, FR-223 (a CN to ST seam) | ST r3, after CN r1 joined |
| `CouncilComputeBarrier.cs` (CN) | nobody: CN keeps `"1"` as receipt data | FR-220 is fixed where it is printed, `CouncilConvergenceCard.cs:202` (ST) | round 1 |

### Model and harness choice

| principle | weight | applied as |
|---|---|---|
| A wrong answer here is silent (numerics, concurrency, eligibility rules) | highest | Claude Opus 5.6 authors ST, RL, MS, CN. Evidence: the 2026-12-15 wave ran Opus executors on these same areas to green joins |
| The author and its reviewer should not share a blind spot | high | every branch is read before its join by a fresh, read-only Claude session on a model other than the author's, by the table **Who writes and who reads** (Ruling 382 D1). Findings go to the Coordinator, not into the author's context |
| Small, red-first, well-bounded changes do not need the largest model | medium | Codex `gpt-6.3-astra` for XS r1b, then OP (Ruling 384); Sonnet 5.6 for the XS machine work, and for OP if the qualification fails |
| Long reading over many documents | medium | Claude Opus 5.6 for GV r2b, GV r3 and the XS r2 fix round (Ruling 382). The first drafts ran on Gemini: GV r2 joined after one block; the two specs were blocked by all six lenses that read them |
| An unmeasured harness earns trust one join at a time | gate | Antigravity started with GV r1 and gets no new work (Ruling 382). Grok authors only LG's two documents, through LG r2, and adds physics reads; it authors no code and no other document, because both of its claims of a complete sweep were false (Ruling 385, H-31). Codex qualifies on XS r1b, then OP r1, then OP r2 and the tool code of GV r3 (Ruling 384) |
| What Codex does not author without a new ruling (Ruling 384) | gate | ST, RL, MS and CN code; any spec, ADR or ruling text; XS r1c. A failed qualification stops Codex authoring, and the task returns to its planned Claude author |
| Owner and Coordinator are different models from most authors | fixed by the human | Fable 5.2 xhigh rules; Opus 5.6 coordinates |

### Who writes and who reads

Ruling 382 D1. It amends the cross-vendor read of Ruling 373 D1 and Ruling 381 D5 (e) and D7. The reader gets the
diff, the contract and the named checks, and not the author's transcript.

| author | tracks | the read before a join | physics read by Grok, beside it and never in its place |
|---|---|---|---|
| Opus 5.6 | ST (r1b included), RL (r1b included), MS, CN, GV r2b, GV r3a, GV r3, XS r1c, the XS r2 fix round and fix 2 | Fable 5.2, from ST r1 and RL r1 on; the CFD lens on Fable for RL r1b, the CFD and design-optimization lenses on Fable for XS r1c (Ruling 383); the hydrodynamics and CFD lenses on Fable for ST r1b, each with its veto (Ruling 385 D3); for XS r2 fix 2 the delta only, by the five lenses that hold items, the UX Researcher and the citation reader (Ruling 386 D1) | MS branches; RL branches that touch the gate, the solver launch, resume or mesh reuse, RL r1b among them; ST r1b (Ruling 385); XS r1c; FR-199 in CN r1; the ADR-0014 amendment in GV r2b; the `polyMesh` reuse slice (P9) |
| Sonnet 5.6 | XS r1, XS r3; OP if the Codex qualification fails | Opus 5.6 | XS r3's polar note |
| Codex (`gpt-6.3-astra`) | XS r1b, OP r1, OP r2, the tool code of GV r3 (Ruling 384) | Opus 5.6, a fresh read-only session. For XS r1b and OP r1 it reads every changed line, and the Runner checks the changed paths against the contract and runs every check that the receipt claims | none |
| Grok (`grok-4.7`) | LG | Opus 5.6 opens every citation; `cfd-numerical-verification-expert` and `hydrofoil-hydrodynamicist` run on Claude, each with its own veto. The closing edit: the Opus citation reader reads the diff; only the named lines changed, zero wrong. If it fails, Opus applies the same edits and Fable reads the diff (Ruling 385 D6) | none |

- A persona that holds a hard veto runs on the reader's model. An advisory persona runs on Sonnet 5.6, or on Opus 5.6 when
  the author is Sonnet.
- Where a CFD read is a condition, the `cfd-numerical-verification-expert` lens run on Claude is the condition of record.
- A Claude session opens the code and confirms each Grok finding before it reaches an author. The Coordinator records the
  findings confirmed and not confirmed for each read: that count is the measure of the harness.
- A join waits for a dispatched Grok read through one retry. After that the read is recorded as not delivered, and late
  findings enter the next batch.
- Two Codex reads on `gpt-6.2-sol` at effort high, read-only, beside the Claude read of record and never in its place:
  ST r1 and CN r1 (Ruling 384). A Claude session confirms each finding first. Codex reads go on, for code branches that
  Grok does not read, only if the two together gave at least one confirmed finding that the Claude read did not have and
  that became a must-fix or changed a line of a ruling. Otherwise they stop with no new ruling. A join waits for a
  dispatched read through one retry.
- Residual risk (Flagged): readers of one vendor share more blind spots than two vendors did.

## Backlog assignment

Every row has one track and one round, or a hand-back. The check is the exit evidence.

| row | track · round | named check (red at HEAD unless marked) |
|---|---|---|
| FR-196 | ST r1 | Desktop: Live GPU at 6.0 kn, brief 10 to 25 kn, `/solve`: the speed slot is empty, the first question is speed, the quick answer names the conflict |
| FR-205 | ST r1 | Desktop: after "Load closest candidate" the revision count is unchanged |
| FR-206 | ST r1 (label and status); ST r1b (the blend and the surfaces, Ruling 385 D3); GV r3 (the note) | copy check: the status format holds no blended coefficient; the tier label contains "qualitative". A decision note records the tier's limits. r1b, each red first: (a) the steady Cl is the same number at step 1 and step 400, and a Live GPU bundle has null Cl and Cd; (b) the critical speed and the minimum Cp equal the values from the panel Cp alone at both steps; (c) at 8 degrees, and at 5 degrees of yaw, no lift number and no critical speed is printed; (d) no format string of the tier prints a coefficient, a force, L/D, a critical speed or a separation location without the steady-estimate or screen words in the same string, and none holds attached, clear or Residuals; (e) Results shows no CL and CD line for a Live GPU bundle, and a null reads not recorded; (f) the stored session record holds no Cd and no unlabelled Cl. The guard of Ruling 385 D4 (H-30) has no round in the ruling: asked of the Owner, r1b proposed. GV r3 marks the note promoted after ADR-0021 is accepted (Ruling 381 D5) |
| Live GPU tier: ADR-0021 and the tier review | LG r1 (Ruling 381 D5), its closing edit, LG r2 (Ruling 385 D6) | the citation self-check exits 0 on both documents and was seen red on a planted wrong line; the ADR claims no accuracy, validation or speed; nothing under `src` or `tests` changed. The Opus reader opens every citation and the two domain lenses clear their own vetoes. Findings become proposed rows that GV numbers. The closing edit changes only the lines that Ruling 385 D6 names, and the ADR takes the usage rules, the position on what a number of the tier may do, and the open controls of D4. Acceptance only by a ruling, after LG r2, with checks (a) to (f) and the guard named in the ADR by test name |
| FR-213 (UI half) | ST r1 | Desktop: with a not-ready probe, `/solve` reports it before the first question, with an action button |
| FR-215 | ST r1 | copy check: no literal "two hours" outside one constant, which lives in Core and feeds `StudioCopy.cs`, `StudioProofAndNarrative.cs:437` and `RunCopy.cs:47`; the start receipt holds a finish time |
| FR-220 | ST r1 | copy check: no receipt matches a number followed by " 1 " |
| FR-207 | ST r2 (spec), r3 (build) | r2: spec Part B with the question tree and its unhappy paths; the UX veto cleared by `ux-researcher-ia`, named. r3: a bare `/solve` asks purpose first; every point option holds an hours figure; the first water option equals the brief's water. Also in r3 (Ruling 385, H-16): the estimate reads about 2 h with its recorded range and a finish time is rounded to the half hour, by a copy check on the format string |
| FR-230 | not in this plan | deferred by the human's direction of 2026-12-29; nothing is built and nothing is handed back |
| FR-210 | RL r1 (total loss), RL r1b (partial loss, Ruling 383, G-02) | test: empty captured stdout with complete `postProcessing` files does not carry `Converged`. r1b: a log with the banner and no iteration line, beside 500 iterations of files, reads neither Converged nor criterion met; a log cut at 300 of 500 reads neither; a complete log reads Converged; the patterns run against a live v2512 excerpt. Closes when the CFD lens clears it |
| FR-211 | RL r1 (the timeout kill), RL r1b (Stop) | test with a fake runner that reports a timeout: the in-distro kill command was issued. The write-now signal on a user cancel is withdrawn until a reader exists (Ruling 383). r1b, in order: the timing is measured first, in `docs/proof/stop-run-timing`; then a cancel issues no signal 30 and TERM follows with no wait between; the order is the kill in the distro, the host tree kill, the bounded wait of 2 s, the scan (Ruling 385 D7); live, three Stops on the wing and one on the section, each clean scan at most 5.0 s, and a longer one is a decision request |
| FR-213 (banner half) | RL r1 | test: a changed build fails before the solve step |
| FR-202 | RL r1 (gate side, Ruling 375; the divisor is the root chord, from one definition shared with the mesher, Ruling 379) | (iv) a tapered fixture with at least 10 mean chords but under 10 root chords upstream fails; (v) a section case's two rows are reported before and after; (i) the swept fixture `Wing(120, 72, 80, -24, 0.12)` gives domain rows that pass, within a stated tolerance of 12 and 24; (ii) 9.9 chords upstream and 19.9 downstream still fail with the observed value and the limit (pinned); (iii) an unswept reference wing's two rows are reported before and after. Evaluator version 3 to 4. `CfdResumeGate` is not changed: a version 3 run gets the existing typed refusal when resume goes live (Ruling 379 D5). `docs/design/cfd-run-pipeline.md` lines 433 and 478 say root chord |
| punchlist 15 | RL r1 | copy check: no "exited with code" message without what did not happen |
| G-04: a code for lost output (Ruling 383) | RL r1b; RL r2 (one advice line) | the empty-output run ends with a code and an event outcome of its own, and its explanation no longer advises solver setup |
| G-05: mesh and sampling timeouts | RL r1b | fake runner: the kill in the distro was issued for each; a mesh timeout names its time limit, not a code of -1 |
| G-06: a fault in a cancel or kill call | RL r1b | a runner whose distro calls throw outside the caught types: the step ends, a Cancelled record says that the kill was not confirmed, and no exception leaves the pipeline |
| G-12: the solver-time tool's mesh step | RL r1b | the tool's `prepare` step prints Passed true, run once in the distro that `RouteCatalogue` resolves, with no hand edit (Ruling 385 D7) |
| G-14: checks that cannot fail | RL r1b | the solve-exit assertion uses the product's constant and is seen red once by hand; the new Stop test asserts the order of commands and no clock |
| G-15: the cancel sequence in the design document | RL r1b | the Fable reader compares each step with the code; the order is that of the v1 spec, with the timeout kill and the measured bound |
| G-03: the harvest verb with no solver log | RL r2 | the CLI harvest of a complete case with no log prints criterionMet false and that the solver log was not read; with its log it prints as before |
| G-09: the gate's chord is the largest section chord (amends Ruling 379 in that one point) | RL r2 | largest chord 1.25 times the root on the default domain fails the upstream row at about 9.6; 1.1 times passes at about 10.9; the reference wings' rows are unchanged; a stored version 4 record gets the typed refusal on resume. If FoilDSL admits no such wing, the row closes on the rule that forbids it |
| G-13: `CanResume` ignores the evaluator version | RL r2, with P7 | a stored record with a valid checkpoint and an older evaluator version projects false; a current one projects true |
| FR-197 | RL r2 | two fault-injection tests (log non-empty before exit with a start record; a seeded interrupted run is reported at start-up); one live kill on a short solve, with the log's last line and the restart listing recorded. By Ruling 377: the start record is an append-only file in the run folder; the start line is on disk before the fake runner's first output line; start-up names the design of an interrupted run also when that design is not in the open project; retention never removes a folder with a start line and no terminal line without the user's act. By Ruling 379: resuming a version 3 run on the product path shows the existing refusal and starts no process |
| FR-212 | RL r2 | test: a second solve from another process is refused and names the first run |
| FR-226 | RL r2 | test: a repeated point returns the stored result and starts no process |
| FR-006 | RL r3 (kept, Ruling 376 D1) | test: with one listener, a run writes its metrics file to the run folder at every terminal state, failed and cancelled included; a measure not taken reads "Not recorded", never zero |
| FR-216 | MS r1 | test: `***Error in face tets` parses to its check name; the structured route's advice names only actions that exist |
| FR-201 | MS r1 | mutation oracle: reverting one adapted-tip clamp from `b821a87d` fails a pin; a node change with `Revision` unchanged fails |
| FR-231 | MS r1 | test: `cfd-run` with no mesher flag uses the structured route |
| FR-083 step 0 and gate | MS r2 | a tripwire-failing wing is refused before staging in under 10 s; the 32-wing survey asserts its pass count as a number: its first run is at the head of MS r2 with the build recorded, and the count lives in the asserting test (Ruling 385, H-12) |
| FR-083 adaptive spacing | MS r3 | the survey count is above the number MS r2 recorded; both reference wings pass `checkMesh` live |
| FR-200 | MS r3 | the run record of an adapted-tip wing carries the flag and a measured deviation in millimetres. It is measured against the designed surface, not the meshed loft: on a rounded-tip fixture it is above zero and equals the largest measured distance within a stated tolerance; on an open tip it reads zero (Ruling 385, H-11) |
| FR-198 | CN r1 | replay test: brief B1 with an empty DISCONFIRM reply does not pick the washout wing |
| FR-199 | CN r1 (engine and CLI), ST r3 (Studio) | test: a 22 °C brief gives a receipt whose vapour pressure is the 22 °C value. ST r3: the same through the Studio call site, and the seawater sentence goes in that commit. Between the two joins the row reads engine and CLI done, Studio open, and no receipt or note says that the Studio council screens at the brief's water (Ruling 382, F-21) |
| FR-222 | CN r1 | test: a run whose stage-4 reply is missing still returns the deterministic pick |
| FR-223 | CN r1 | on the benchmark briefs the default run finds a feasible candidate wherever a 200-evaluation run finds one |
| FR-208 | CN r2 | the replay report asserts both picks, their drag and the wall time for each brief; the live mode is built behind an explicit flag. The live run is handed back |
| FR-221 | CN r2 | tests: the two ids are on the allowlist only after a documentation check confirms them; a truncated reply is retried; a recorder writes the set-aside rate, proven on replay. The live rate is handed back |
| council pre-check (review 3.4, option 1) | CN r2 | on a fixture copy of the 2026-12-28 brief, the pre-check names the binding limit before any request is built |
| FR-204 | OP r1 | test: with thickness free and tip deflection above the baseline's, that candidate is not returned |
| FR-224 | OP r1 | the rung name matches the check that ran; **the reader still accepts the stored value `vlm-checked`**, shown by a test that opens an old file |
| FR-209 | OP r2 | pipeline test: after a `Converged` run, one predicted-against-solved row exists with the run key |
| FR-218 | GV r1; GV r2b (three missed shapes, Ruling 382, F-02); GV r3 (Ruling 385, H-06 and H-07) | the PII gate is red on the unscrubbed tree and green after the scrub. History is handed back. r2b: the glued lower-case drive, the Git bash form and the cygdrive form of a Windows home are self-test offenders, seen missed first and caught after; a Git bash path with no Users directory and a POSIX home stay clean; the live gate stays at 0 hits; the pass time is reported. r3: a Git bash home glued to a flag letter is a self-test offender, seen missed first; a line of 200 backslashes is scanned in under 1 s, seen red first under a watchdog |
| FR-219 | GV r1; GV r3 (the rev2 status cells, Ruling 382, F-03) | `check-docs.py` is red on a row whose kind and status disagree; the 12-17 continuation is superseded. r3: each repaired rev2 row ends in one status; the close-out check fails on a status cell that holds done beside a second status word, seen red on these rows first |
| FR-232 | GV r1 | the stale `assume:` line is gone |
| dispatch gate on Windows | GV r1 (the reader), GV r2 (the rule, Ruling 380 D1) | r1: `dispatch-gate.py --running 0` prints `GO` or `WAIT` with a number on this machine; its self-test covers the new reader. r2: on Windows, with no build track running, `WAIT` above half the logical processors busy; with one running the load half is inactive and the line says so; self-test cases seen red first: 12 of 20 none running `WAIT`, 9 of 20 none running `GO`, 12 of 20 one running `GO` with the marker, unreadable `WAIT load=not-recorded` |
| FR-229 | GV r2, GV r2b, GV r3a, GV r3 | the architecture names OpenFOAM, WSL, Studio, the council and the Live GPU tier, every claim labelled; no load-bearing document (type architecture, adr or spec with status accepted) is past review. An accepted ADR carries `none while accepted`; open `review-suggested` flags are reported, not cleared; a stale ADR decision is a decision request, never a date change (Ruling 380 D2). **r2b (Rulings 381 and 382 D6):** a dated amendment on ADR-0014 (mesh route, distro name) and ADR-0016 (allowlist, write cadence), each naming its authority, with no line of decision text changed; body status lines match the frontmatter; as-built sections on `cad-export-kernel.md`, `solver-time.md` and `gpu-solver-time.md`; ADR-0012's review date emptied; a request on ADR-0002; every `Verified` claim of the architecture sweep read as supports, imprecise or wrong, and the wrong ones fixed; every line that GV r1 and r2 removed from an accepted document restored or tied to a ruling. **r3a (Ruling 385 D1):** ADR-0002 takes a dated Amendment 1 and is then accepted, once the citation read finds zero wrong; `cfd-studio.md` reads accepted in its body and its frontmatter, with one dated as-built line in section 10. **r3 (Ruling 385):** the sensitivity sentence of ADR-0014 says on an earlier mesh revision if the commits show it (H-10); that ADR names the survey's test in place of the copied counts (H-12, after MS r2); `docs/architecture.md:92` drops the write-now switch (after RL r1b). **r3:** the two council and wing architecture documents brought to as built; the citation tool's listing mode, and its tolerant mode run by `check-docs.py` on every push, self-tests seen red first; the strict check exits 0 at the exit (Ruling 382, F-06 and F-08) |
| FR-234 | GV r2 | a size check fails on a new tracked file above 1 MiB under `docs/proof` (provisional limit, Ruling 376 D7); files already above it are on a generated list that may only shrink; the receipt reports the counts above 1 MiB and above 256 KiB. Moving existing files is handed back |
| FR-029, FR-030 | GV r3 | a locked restore passes; the notices check fails on a missing package; actions are pinned by hash |
| backlog close-out | GV r3 | a check fails when a row's status has no join commit or ruling |
| the Gemini-written tool changes that no Owner read covered | GV r3, its first item (Ruling 385, H-05) | `tools/dispatch-gate.py`, and `tools/check-docs.py` outside lines 59-63, are read in full and each defect is recorded |
| the checks of FR-238 and FR-239 | GV r3 (Ruling 385, H-09) | neither check has an or-clause that a hand-back satisfies; a handed-back row reads handed back, its check not run |
| defect classes of findings batches 01 and 03 | GV r3 (Ruling 382 D6; Ruling 385, H-05) | `docs/lessons/defect-classes.md` holds four classes, each with its control: a sampled review that passed a text in which two thirds of the citations were imprecise (control: the full read and the listing mode); a citation that proves presence and not support; invented evidence in a spec; step limits that sum above a ruled box |
| new rows for F-07, F-18 and F-20 | GV, its next round (Ruling 382) | GV numbers one row for F-07 (a ratchet for proof folders with no script, P3) and one row per spike of F-18, each checked by a proof folder with note and script; F-20 gets a row only if ST r1 shows that the council report reaches no writer. None is built in this plan |
| new rows of Ruling 383, none built in this plan | GV r3 numbers them; until then a contract cites the finding id | P2: Stop and keep, a slower Stop that saves and can resume (from G-01); a far-field sensitivity run on a high-aspect and a swept wing (G-10); the solver distro's unattended package upgrades (X-9); the scope of the PII gate for a home path with no drive prefix (G-24). P3: the mesher sizes the domain by the largest chord (from G-09); the CLI refuses an unstructured mesher for a 3D wing unless the experiment flag is set (from G-11); a recorded margin for wall budgets in tests (G-17) |
| new rows of Ruling 385, none built in this plan | GV r3 numbers them from FR-241, with those of Ruling 383 | P1, the first Live GPU row of the next plan: the lattice grid (H-22). P2: the FoilDSL spec brought to the language the parser accepts (H-02); the reversal screen (H-25); the steady drag (H-27); the CPU vortex clouds (H-28); device loss and the speed figure (H-29). P3: the copy sweep of H-18; the pocket fallback; the depth; the side force; the preconditions of a lattice force; the slice velocity mix; the stop lock; the yaw default; the proposal note. The far-field row of Ruling 383 also re-runs both sensitivities on the reference wing at the current mesh revision (H-10) |
| new rows of Ruling 386, none built in this plan | GV r3 numbers them | P3: the mesh points compared across the three platform builds (J-03); Part C of the two specs cleared before any UI build (J-09). P2: one row for each item left open under exit (ii) of the last fix round |
| the measured Stop bound in the v1 spec | GV r3 (a seam from RL r1b, Ruling 383) | `docs/specs/cfd-workbench-v1.md:1135` gives the measured bound and names the proof folder, in place of "Not recorded until measured" |
| SU2 stage 0 follow-ups X-1, X-2, X-3, X-5 to X-8, and the sentences of G-26 and G-27 | XS r1b (Rulings 383 and 384) | each script check seen red first on a stub or a copy: no history file gives the failed state and a non-zero exit; `check` fails on a yes with an exit code that is not 0; `fetch` stops on a hash that differs. The note records the box refusal, the fresh scratch folder and the memory bound |
| the SU2 plan for the next sessions | XS r1c (Ruling 383) | `docs/plans/su2-next-sessions.md`, proposed: stage 1a, stage 1b, what ends the line, the x64 questions and the decision request; every claim labelled; no stage 0 number used as a requirement. No SU2 run beyond stage 0 is in this plan |
| FR-228 | XS r1; closes on X-1 in XS r1b (Ruling 383) | the stage 0 proof folder, bounded by Ruling 374: (i) the stock `adjointOptimisationFoam` tutorial run, with terminal state, wall time and peak memory; (ii) one SU2 aarch64 build attempt at the emitter's pin v8.5.0, no source patched; (iii) only if (ii) builds, one stock SU2 incompressible RANS SA adjoint tutorial; (iv) an `xmsg` to `x64-gpu`. Four hours of compile and solver time. No number is used as a wing result. **Ruling 382 D3, before any part runs:** (iii) may be an upstream regression case, and stops unless its cfg shows incompressible RANS, SA and the discrete adjoint; a build stopped by a missing tool is an environment result, not a no; one ledger holds all timed steps inside the four hours, and a second step is seen refused; part a fails if the tutorials package is installed; a check verb fails unless each of the four answers is yes, no or Not recorded with its log and exit code, seen red once |
| Azure and foil-import specs | XS r2, then one fix round (Ruling 382 D4), then a second and last one (Ruling 386 D1) | two specs with Parts A to C and one architecture each; each veto cleared by a named non-author. **Fix round:** all 44 must-fix items of the six reports, F-14 to F-17, and the dated correction notes on the proposals. The same six lenses read again, on Fable 5.2, and a reader opens every `Verified` claim, external pages included. **Exit, each pair judged alone:** no open must-fix, and the pair joins as draft; a must-fix that paper can settle, and that pair stays while the clear pair joins and a request goes to the Owner; Azure only, an item open solely because it needs an account or spend, as the Security lens judges, and the pair may join as draft with the veto recorded open. **Fix 2 (Ruling 386):** the items of D1 and the decisions of D2 to D4, nothing else. The delta is read by the five lenses that hold items, the UX Researcher and the citation reader; Part C is read once by `ux-accessibility`, for state completeness and tokens only. **Exits, each pair alone, no third round:** (i) no open must-fix, and the pair joins as draft; (ii) an open must-fix that its lens confines to named lines, and the pair joins as draft under a block that lists the item and forbids a design slice, a build and a status change, with a P2 row for each; (iii) otherwise the pair does not join, is handed back as not delivered, and the branch is kept |
| 3-point polar on `foil.cfdw` | XS r3 | a held-load polar at 12, 16 and 20 kn on a **copy** of the project; each point's terminal state and receipt recorded |
| FR-007 | handed back (Ruling 376 D2) | the readiness ring at every join is the control inside this plan; a push made outside a join is not closed here |
| FR-014 | deferred to the next plan (Ruling 376 D3) | reopens when ST r4 has joined; ST receipts carry the line counts meanwhile |

## Punchlist assignment

Rows are those of the UI critique's section 10.

| row | track · round | named check, or disposition |
|---|---|---|
| 1, 2, 3, 4, 6, 12 | ST r1 | the FR-196, FR-205, FR-220, FR-213, FR-215 and FR-206 checks above |
| 5 | ST r1 | Desktop: a visible "Solve in 3D (OpenFOAM)" action exists in the viewer toolbar with Live GPU off and sends a bare `/solve` |
| 18 | ST r1 | copy check: the local sweep button's label contains "local" |
| 27 | ST r1 | copy check: one label for y+; "°C" in every temperature string |
| 31 | ST r1 | `DESIGN.md` names the colormaps the build uses and the Run view as built |
| 7 | CN r1 then ST r3 | FR-199's test; then the seawater sentence is gone, in the commit that passes the brief's water (Ruling 382, F-21), and the water question leads with the brief's value |
| 8, 10, 14, 20 | ST r3 | FR-207's checks; the setup card is a pinned panel outside the stream. The accessibility halves are not in this plan |
| 9 | ST r3 | Desktop: on a no-pick report, the card names the binding limit that CN r2's pre-check returns |
| 11 | ST r3 | one run-status component is used by the Studio strip and the Run view: iteration of maximum, elapsed, remaining as "Not recorded". While a run is active the button is disabled or shows the run state, by a Desktop check that drives the click in both states (Ruling 385, H-17) |
| 13 | ST r3 | copy check: every Cl and Cd receipt holds its iteration band |
| 16 | ST r3 | check: the close guard is true while a council run is in flight |
| 17 | ST r3 | check: "Confirm & start solve" has the control height. The focus adorner half is not in this plan |
| 19 | ST r4 | Desktop: a "Design council" action on the brief card stages `/wing council` |
| 21, 22 | ST r4 | Desktop: the rail has three groups; a first-run strip shows three steps with their readiness |
| 23 | ST r4 | copy check on the five named strings |
| 24 | ST r4 | check: the Live GPU slider and the setup options read the one envelope in `RunSetupRefusals` |
| 28 | ST r4 | check on the Run header groups |
| 30 | not in this plan | an accessibility row; deferred by the human's direction |
| 29 | ST r4 (badge wrap, Ruling 376 D5) | check: a rail badge label wraps and is not clipped. The window minimum is handed back |
| 25, 26 | ST r2 (Ruling 376 D4) | a note inside the FR-207 spec: one home for the brief; Studio owns the solve, Run is history; no second stored copy of the brief and no new solve entry in the Run view. No build |
| 32 | struck (Ruling 376 D6) | a headless capture would prove a second render path, not the product |

## Proposal intake

On 2026-12-29 the human directed the proposal `docs/proposals/solver-resilience-and-council.md` (branch
`proposal/solver-ai-resilience`, `e1455c46`) into the waves, naming its council, recovery and mesh recommendations.
These rows are scope by that direction. The strict veto stays: a model cannot clear a crossed receipt, and a
ruled-out wing is never called a pick. The Coordinator placed each row by file ownership.

| id | what | track · round | named check |
|---|---|---|---|
| P1 | An inadmissible Stage-4 reply is not a stop: the same disposition runs with no review; survivors get the Pareto pick; the record says the coordinator did not adjudicate | CN r1, with FR-222 | a prose converge reply with one feasible, reviewed, unvetoed candidate gives `Converged` and a refusal fact |
| P2 | Conflicting repairs are tried one at a time; still one child, today's clearance check | CN r2 | `SetWashout` plus `AssignProfile` on one parent gives one child and a `repair-check` receipt |
| P3 | An endorsement is not authorship, so another seat can review. An endorser may review a wing but may not dismiss a veto on it as coordinator | CN r1 | two seats, one shared signature, guard pass, no findings: a review happened and `Converged` is possible |
| P4 | Lint the sentence that is shown; compile the geometry | CN r1 | a thesis that fails the lint, with valid ids, gives a measured candidate and a redacted sentence |
| P5 | A missing confidence reads "not recorded", never 0.90 (`StudioWorkspaceView.Wing.cs:2095`) | ST r1 | a feasible projection with null confidence renders the words. Before ST r1 joins (Ruling 382, F-20): a projection with no confidence goes through every use Studio makes of the report; nothing throws and no number stands in; a cited search shows that the report reaches no JSON writer, or a test shows that the value is written as absent |
| P6 | The closest ruled-out wing is shown with its uncleared receipt | CN r2 (data), ST r3 (card, with punchlist 9) | the near-miss row exists on a no-pick run and no string calls it a pick. ST r3, red first (Ruling 385, H-15): a feasible projection with no drag renders not recorded, ranks last, and puts no Drag metric in the decision record |
| P7 | FR-197 calls the existing resume on the product path when `CfdResumeGate` passes; the typed refusal otherwise | RL r2 | a changed first-cell height and a changed `polyMesh` digest still refuse |
| P8 | Retention never deletes a mesh that belongs to an unfinished study | RL r2 | a finished point of a running study keeps its mesh |
| P9 | `polyMesh` is reused only when two cases agree bit for bit on surface hash, resolved first-cell height, domain extents, mesher revision and every other resolved input the mesher reads, the earlier mesh passed the gate under the current evaluator version, and the digest on disk equals the recorded one (Ruling 378 D3) | RL r2: a design slice, with the Data and Persistence and CFD lenses, both on Claude, and a Grok physics read beside them (Ruling 382 D1). RL r3: the build, if the slice clears. A change in `TypedCaseModel.cs` or `StructuredWingMesh.cs` is a seam to MS after FR-201 | two refusal tests (changed first-cell height; changed `polyMesh` digest); two equal cases give byte-identical mesher output; a different angle at equal identity reuses the mesh and rewrites only the inflow |
| P10 | The mesh route is left alone: the structured C-grid is the wing route. FR-083 stays inside it | MS r1 to r3 (a not-in-scope clause) | FR-231's check; no unstructured wing route appears in a diff, and no diff tunes one (Ruling 383, G-11) |
| P11 | Every Cl or Cd receipt keeps the published label: half wing, no water surface, fully turbulent, one mesh, no independent reference | ST r3, with punchlist 13; seams to `StudioSweepQueue.cs:314` (GV) and `StudioSolveConsole.cs` (RL) | a copy check fails on a coefficient receipt without the label |
| P12 | The wall treatment is named beside y+ | ST r1, with punchlist 27 (the value is already on the run record) | copy check: "wall-resolved" or "Spalding" beside every y+ value |
| P13 | The millimetre deviation covers a flat tip cap as well as the adapted tip. No copy claims the sculpted-gull fix beyond `foil.cfdw` r37 at 1.40 and 1.15 µm | MS r3, with FR-200 | both records carry a deviation in mm; a copy check on the claim |

Ruling 378 records the direction and rules the three choices it left open. "Stage 1 chooses inside the measured
set" is a spec section in CN r2, in the council spec, with no build: the measured set is two to four offline rows, so
selection would change what a council pick means, and a build needs a ruling on that spec. The branch is joined
docs-only. P9 is a design slice first. Ruling 374 (SU2 stage 0) does not change: the proposal's matched section case
stays unfunded and outside this plan.

## Rounds

| round | running (cap 4 writers, 2 building) | waves of the review it covers |
|---|---|---|
| 1 | builders, two at a time: ST r1 and RL r1; then RL r1b beside MS r1 in the first two free slots (Ruling 383), and CN r1; then OP r1 and ST r1b as slots free. XS r1's SU2 compile took a slot and is done. Beside them, with no builder slot: GV r1, XS r1's non-build steps, XS r1b and XS r1c | wave 1 whole; the cheap, independent rows of waves 3, 5, 6 and 8 |
| 2 | builders: ST r1b (Ruling 385), RL r2 and CN r2; then MS r2. Beside them: ST r2 (spec), GV r2, GV r2b, GV r3a (first of what is left: it holds the next joins), LG r1 (Ruling 381), its closing edit, LG r2 after ST r1b (Ruling 385), XS r2, its fix round (Ruling 382) and fix 2 (Ruling 386) | wave 2; wave 3's probe and gate; wave 4's spec; wave 5's harness and pre-check; wave 7's specs; wave 8's documents |
| 3 | builders: ST r3 and MS r3; then OP r2 and RL r3; then ST r4. Then XS r3 (solver), GV r3 alone | wave 3's adaptive spacing; wave 4's build; wave 5's feedback row; wave 7's polar; wave 8's close-out |

## Serial spine

| item | why it cannot be parallel | who owns it |
|---|---|---|
| Joins | `conductor-join.py` runs the join ring (build, four test projects) and the readiness ring (the Release Desktop harness). Two joins cannot both hold `main`. Plan 17 to 19 minutes for a code join | Coordinator orders, Runner executes |
| The join protocol, one of them | Before a join the Runner writes `D:/Projects/CFD-Workbench/.tmp-cfd/JOIN-HOLD`; the join script does not read it: this is Runner discipline, written into every contract (Ruling 383, G-18). **(1)** The hold forbids the start of a step: a build, a test or harness run, a third-party compile, a mesher or a solver command. A script checks for it immediately before each such step, and waits; it does not fail. **(2)** A step that is running when the hold appears finishes and is not killed; the receipt records its start, the hold and its end. **(3)** A track that takes `DESKTOP-BUSY` or `SOLVER-BUSY` takes the lock first, then checks the hold, and releases the lock and waits if the hold is there. **(4)** The Runner writes the hold, waits 60 s (provisional), and starts the ring only when both locks are absent and `tools/dispatch-gate.py --running 0` prints `GO`; that line is recorded with the join, and a ring started on `WAIT` is a finding. `join-when-quiet.sh` is not used | Runner |
| Codex qualification before a second Codex task (Ruling 384) | one Codex task at a time. XS r1b joins clean before OP r1 starts on Codex; OP r1 joins clean before OP r2 or a tools branch of GV r3 does. Clean: joined, no must-fix that a named check should have caught, no path outside the contract, no claim that the Runner's run does not reproduce | Coordinator |
| The package fingerprint (Ruling 383, X-9) | the solver's distro can update its own packages. Every solver measurement records the package state at its start and its end, and an upgrade in between is written in the note | the track that measures |
| Push and CI | `check-main-ci.py` blocks a join while the newest `main` CI run is pending or red. So joins in a batch run with `--no-push`; the batch's last join pushes; the next batch waits for green CI. GV r2b has joined (`55dfb2c0`), so the PII gate covers the Git bash form of a Windows home (Ruling 382, F-02), but not one glued to a flag letter. Until GV r3 joins, the Runner's search before each push looks for that shape after any character (Ruling 385, H-06) | Runner |
| Citation read before a document join (Ruling 382, F-06) | for a branch that adds or changes a claim labelled Verified in a document of type architecture, adr or spec, the reader opens every such citation, not a sample, and records supports, imprecise or wrong. The join needs zero wrong; an imprecise one is fixed or relabelled in the same round. The tool proves only that the symbol is on the line. A sample never passes this read, and the rule covers every document that later sessions ground in (Ruling 385, H-05). The listing of removed lines takes every diff line that starts with one hyphen and drops only the file headers (H-08) | the reader; the Runner compares the count with the added Verified lines in the diff |
| The live architecture check (Ruling 382, F-08) | `tools/check-architecture-docs.py` with no flag runs at each round close and before each join of a branch that touches `docs/architecture.md`, `docs/architecture` or `docs/adr`, and its exit status is recorded. A failure is a seam request to GV for its next round and does not hold a code join | Runner |
| The Azure and foil-import branch (Ruling 386, J-08 and J-10) | it is local only and is never pushed. It takes `main` before the join; the Runner records `check-docs.py` and the architecture check. Until the human has said that both example weights were invented, each pair that joins goes in as one commit made from its final tree, on a branch cut from `main` | Runner |
| The 16-rank solver | one machine. A track takes `D:/Projects/CFD-Workbench/.tmp-cfd/SOLVER-BUSY` with noclobber before any `mpirun` and removes it after | the track that holds the lock |
| Desktop focus | a Desktop check samples pixels and focus. A track takes `D:/Projects/CFD-Workbench/.tmp-cfd/DESKTOP-BUSY` with noclobber for one check. Nothing else reads this file: it holds only because every contract states it | the track that holds the lock |
| Builders | at most two tracks build or test at once (`docs/plans/test-cost.md`, the PARALLEL-BUILD-LOAD control) | Runner counts |
| FR-201 before any mesher node change | the pins and the revision rule make later mesh changes visible. Decision edge | MS |
| FR-197 before FR-209, FR-226 after FR-201 | FR-209 writes at the terminal record that FR-197 reshapes; FR-226 keys on the mesh identity that FR-201 repairs | RL, OP, MS |
| RL r1b and MS r1 before RL r2; RL r2 before MS r2 | RL r2 borrows three MS files and builds on the nullable bounding count (Ruling 383); the pre-check's call site is in RL's pipeline file | RL, MS |
| FR-207: spec, ruling, then build | the build's shape is the spec's decision. A UX veto sits between | ST, Owner |
| ST r1, ST r1b, LG r2, then the acceptance of ADR-0021 | r1b deletes the blend that r1 labels; LG r2 describes the tier as r1b leaves it (Ruling 385 D4 and D6) | ST, LG, Owner |
| GV r1 before any wider Antigravity round | the qualification gate. Closed: GV r1 passed, and no new Antigravity work follows (Ruling 382) | Coordinator |
| GV r3 alone | it edits every `.csproj`. It also needs CN r2 and OP r2 joined, for the two architecture documents (Ruling 381 D4) | Runner |
| The first join of the plan | it proves the merge drivers and both rings on this plan's shape before more tracks rely on them. Done: GV r1, `1a2cfc28`. Its lesson: a branch that changes a document's frontmatter leaves `docs/docs-index.js` stale and the join's docs check fails, so a docs track regenerates and commits the index as its last step | Runner |

## Seams

| from -> to | the request | resolved by |
|---|---|---|
| MS -> RL | FR-202: resolved gate side. RL authors the edit in round 1; the mesh does not move | Ruling 375 |
| MS -> RL | FR-083 step 0 must refuse before staging, which happens in `CfdCasePipelineService.cs`. MS supplies a Core pre-check; RL adds the one call | RL r2 joins before MS r2 |
| ST -> RL | FR-213: ST calls `CfdSubstrateFactory.Create()` as the confirm path does today. A new method, if needed, is a seam request | RL, round 1 |
| RL -> ST | FR-197's start-up call sits in ST's `WorkbenchController.cs` and `MainWindow.axaml.cs` | lent for round 2 |
| OP -> RL | FR-209: the row is written where RL records a terminal state | RL exposes one hook in round 2; OP uses it in round 3 |
| LG -> ST, GV | the tier review's findings: a needed code change is a seam request to ST; the rest are proposed backlog rows. LG edits neither (Ruling 381 D5) | the Coordinator routes them; GV numbers the rows |
| RL -> GV | the measured Stop bound for `cfd-workbench-v1.md:1135` (Ruling 383); `docs/architecture.md:92`, which names the write-now switch that RL r1b removes (Ruling 385 D7) | GV r3, after RL r1b |
| MS -> GV | ADR-0014's Amendment 1 names the survey's asserting test in place of the copied counts (Ruling 385, H-12) | GV r3, after MS r2 |
| any track -> GV | a backlog status change | the track writes it in its receipt; GV applies it in round 3 |
| any track -> Owner | a decision: an acceptance band, a scope cut, a boundary correction that outlives the round | `coord decide request --to fable-owner-8w`; the Owner rules into `docs/notes/rulings.md` |

**Joint satisfiability on the shared surfaces.** `DESIGN.md` section 7: each track may add rows only in its own
`COPY-` range, and the copy lint scans the whole file for duplicate ids and for user-facing strings under
`src/CfdWorkbench.Desktop` with no row (root `src/CfdWorkbench.Desktop`, recursive, tokens: quoted user-facing
strings, allowlist inside the lint). Disjoint ranges satisfy every track's guard together. Test registration
lists: each track's guard is "my suite is listed"; appends satisfy all of them together.

## Struck tracks

| track | why it was not worth its multiplier |
|---|---|
| One track per wave (eight) | waves 1, 2, 4 and the punchlist all edit `Desktop/**` or the run pipeline. Eight tracks would put three writers in one partial class |
| A separate UI punchlist track | most rows are ST's files; the punchlist table names the owner of each other file |
| A separate SU2 track and a separate Azure track | each is a few documents and one or two commands. Folded into XS |
| A tool-loop council seat (review 3.4, option 2) | gated on FR-198, FR-223 and the FR-208 result by the review itself. Not built in this plan |
| A coarse-mesh screening rung, warm start, a value-of-next-run rule | each needs its own measurement first. Not built in this plan |
| A third concurrent builder | the repo's own control caps builders at two; a third starves the timing checks |
| A fifth concurrent writer | the join, the solver and the Desktop focus are serial; a fifth writer would wait on them and pay its context for nothing |

## Handed back to the human

A ruling cannot decide these. Each is built up to the point where the human's act is the only step left.

| item | why | what is delivered instead |
|---|---|---|
| Rewriting public git history for the six leaked home paths (FR-218) | destructive on a public repository | the gate fix and the scrub of the head tree. One more number for the decision (Ruling 383, G-24): an account name (Inferred to be real) stands in 147 tracked files, 122 of them under `docs/proof`, 636 times as a home path with no drive prefix. The gate passes that shape by design; its scope is a backlog row |
| The live council comparison (FR-208) and the live set-aside rate (FR-221) | they spend the human's money and use their stored keys | the harness and the recorder, proven on replay fixtures, with a live flag and the exact command |
| Azure provisioning and cloud burst runs; the five Azure spikes: the roles, nested virtualization with Trusted Launch, Batch Spot (`SPIKE-AZ-BATCH-SPOT`), the Batch network, and Bastion without the CLI (Ruling 386); the Windows 11 client licence for a cloud workstation (Ruling 382) | credentials, spend and a licence | the spec and the architecture, with each spike named and the licence as an open precondition of Increment 2. The cloud equivalence bands are ruled with the first cloud run. For the human to know: the draft has an internal Linux part in Increment 3, inside the app release and never a product target (Ruling 386, J-03) |
| Real rider notes (Ruling 382 D4) | only the human can supply them; an invented quote is not evidence | the rider notes part of the foil-import spec as a draft, with the need Flagged. It is not accepted until the notes exist |
| Direct analysis of an imported foil (Ruling 386, J-04) | the human asked for it and v1 leaves it out; only the human can confirm that or ask for it back, which needs an ADR on a second geometry and a mesh route | the import is fitted and analysis runs on the fitted shape, with its distance from the file in millimetres |
| Rider height (Ruling 386, J-05) | the human asked for it and v1 does not collect it: nothing uses it, and it is personal data. The question back is what height would change | a rider row that can take it later at one value for each rider |
| The legal regime for holding another person's notes (Ruling 386, J-11) | the Privacy lens flagged it; only the human can settle it | the spec as a draft, with the question open |
| Whether an example weight in the foil-import draft was real (Ruling 386, J-08) | only the human knows | round values marked as invented, and a branch that is never pushed |
| The x64 half of the SU2 spike | the machine is not this one | an `xmsg` to `x64-gpu` with the questions and the proof-folder shape. No answer yet; the next-sessions plan carries the questions as Not recorded (Ruling 383) |
| FR-007 (Desktop harness in CI) | hosted runners have no display; a self-hosted runner is the human's machine and account | unchanged; the readiness ring runs it at every join. A push made outside a join is not covered |
| Moving existing large proof captures out of the tree (FR-234) | the storage destination is the human's; a clone only shrinks with the history rewrite | the size check and the list with sizes, and for each proof folder whether a reproducing script exists |
| The window minimum on the human's panel (punchlist 29) | the panel is the measurement | badge wrap only |

## Order of operations

| # | action | cost | why now |
|---|---|---|---|
| 1 | Commit the review, the backlog, the UI critique and this plan to `main` | one docs commit | a join refuses a dirty primary |
| 1b | Join `proposal/solver-ai-resilience` (`e1455c46`) docs-only, unaltered (Ruling 378 D2) | one docs join | a directed input must be readable in the tree every reader works in |
| 2 | Spawn the Owner. First rulings: 373 (this plan, the seats, the hand-backs), 374 (FR-228: allow stage 0), 375 (FR-202: which chord), 376 (FR-006, FR-007, FR-014, punchlist 25, 26, 29, 32, FR-234's files), 377 (FR-197: the start record's home). Commit them | one Owner turn | five rows wait on a ruling |
| 3 | `coord leader pin opus-coord-8w`; reclaim before each join | seconds | CO-L |
| 4 | Spawn the round 1 Coordinator; it writes the contracts for ST r1, RL r1, GV r1, XS r1 | one Coordinator turn | dispatch needs contracts, not topics |
| 5 | Open worktrees with `coord worktree new`; `coord doctor` in each | minutes | one tree per session |
| 6 | Dispatch ST r1 and RL r1 (Claude, builders), GV r1 (Antigravity), XS r1 (Claude) | the fan-out | independent by path; two builders |
| 7 | As each returns: Coordinator verifies, the read of **Who writes and who reads** (Ruling 382), then `conductor-join.py --no-push`. The first join is watched end to end | one ring per join | serial spine |
| 8 | As builder slots free: MS r1 and CN r1, then OP r1. Push at the end of the batch; wait for green CI | | cap 2 builders |
| 9 | Round 2, then round 3, by the same loop. A new Coordinator agent per round | | context hygiene |
| 10 | Close: `coord worktree cleanup`, planned against actual, the status table | | the report is the input to the next plan |

**Termination.** The variant is the number of assignment rows with no join commit and no ruling. It must fall. If
it does not fall across two Coordinator passes, the Coordinator kicks the track; a second failure is a decision
request; the Owner may cut the row and hand it back.

**Cost, stated.** Parallel agents multiply token cost by roughly the number of tracks plus the two seats and the
cross-reviews. It is paid here for three reasons that are not speed: the codebase does not fit one context, the
tracks are independent by path, and a different model reads every branch before it joins.

## The plan's own gate

The Coordinator attacked the first draft as Test Architect, ownership checker and Simplifier and returned BLOCK on
all three lenses with 19 corrections. All 19 are applied above: the two assignment tables, the lent files, the
two-builder cap, the absolute lock paths, the push rule, the epoch rule, the two added rulings and the hardened
exit evidence. Ruling 373 accepted the revised plan with named corrections; Rulings 374 to 377 fixed the five rows it
left open, and those rows are edited above. Ruling 373 D3(b): a track that compiles third-party code or runs a solver
counts as a builder for that step. Rulings 378 to 386 changed later rows; each changed cell names its ruling.

## Status

| Completed | Remaining | Best next action |
|---|---|---|
| Layer measured; classes and ownership set; tracks, rounds, seams, assignments and the serial spine written; the gate's 19 corrections applied. Joined and pushed: GV r1, GV r2, GV r2b (`55dfb2c0`), RL r1, XS r1; origin `main` was `5f267477` after them. The ring was green on each: Core 1303, Desktop 1403, Analysis 640 (after RL r1), Cli 127, 0 failed | The other rounds of the tables above | GV r3a first; RL r1b and MS r1 in the first two builder slots; XS r1b (Codex), XS r1c, XS r2 fix 2 and the LG closing edit beside them; ST r1b after ST r1 has joined |
