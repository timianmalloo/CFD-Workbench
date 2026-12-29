---
id: plan-forensic-review-rev3-and-ui-critique
title: "Execution graph - forensic review rev3 and the UI critique (2026-12-29)"
type: doc
status: active
owner: "@timianmalloo"
tags: [execution-graph, forensic-review, ui-design, openfoam, council, su2]
links:
  - { to: forensic-review-rev2, rel: relates-to }
  - { to: coordination-continuation-2026-12-29, rel: relates-to }
review-by: "2027-01-31"
summary: >-
  The bounded execution graph for one turn that runs /forensicreview rev3 on main 0eb9f4ef and then a
  /ui-design critique. Six read-only reviewers fan out over loosely coupled subsystems, the /solve grilling
  trace stays with the lead, one adversarial gate attacks the draft, and the UI critique consumes the review.
review-suggested: []
---

# Execution graph: forensic review rev3 and the UI critique

Grounding gap: `kb-graph-and-loop-engineering` is absent from this consuming repository (already recorded in
`docs/plans/foildsl-authoring.md`). The installed standard `.claude/knowledge/execution-graph-optimization.md`
governs. No dangling knowledge id is invented in the typed links.

## Goal state

| field | value |
|---|---|
| Goal | Forensic review rev3 of CFD-Workbench at `main` `0eb9f4ef`, weighted to the solver side, then a UI critique with a punchlist |
| Done when | `docs/reviews/forensic-review-rev3.md` and `docs/backlog/forensic-review-rev3.md` exist with evidence per finding; `docs-graph.py validate` passes; the `/solve` grilling regression is confirmed or refuted; the SU2 plan and UI punchlist are written; audit entries appended |
| Not in scope | Any change to production code, dependencies, schemas, CI or runtime config; fixing findings; remote issues |
| Tier | T2 |
| Fan-out cap | 6 read-only reviewers |

## Triage (Stage 0)

Planning is not skipped. The turn has a fan-out, a triggered gate (the Test Architect's veto on unsupported
findings) and two skills in sequence. Size measured at grounding: 812 commits since rev2, about 192,000 lines
under `src/`, about 138,000 under `tests/` (Verified, `git ls-files` plus `wc -l`).

## Naive graph (Stage 1)

One agent reads each subsystem in turn, writes the review, then starts the UI critique. Twelve serial nodes.
Span equals work.

## Optimized graph

| id | goal | inputs | exit condition | tier | capability | depends on |
|---|---|---|---|---|---|---|
| N0 | Ground: commit, dirty state, messages, prior reviews, highest FR id | repo | `0eb9f4ef`, clean, FR-195 highest | T0 | Deterministic mechanics | - |
| N1 | Baseline: `check-docs.py`, build, Core + Analysis + Cli tests, `solver-setup status` | repo | exit codes and counts read, not assumed | T0 | Deterministic mechanics | N0 |
| N2 | Trace the `/solve` path and the grilling entry conditions | Studio, Cli, Core/Notebook, git history | the path that skips grilling is named with `file:line`, or the regression is refuted | T3 | Reasoning | N0 |
| R1 | OpenFOAM run loop: case emit, launch, lease, monitor, harvest, failure and resume | `Core/CfdRun`, `Analysis/CfdRun`, `Analysis/SolverSetup`, `cases/`, proofs | findings with `file:line` and a disconfirming check each | T3 | Independent review | N0 |
| R2 | Meshing: structured wing mesh, gate, probes, fallbacks, test oracles | `Core/CfdRun/*Mesh*`, tests, investigations | same | T3 | Independent review | N0 |
| R3 | AI council: stages, packet, barrier, providers, evals, drift | `Analysis/WingDesign`, `Core/Assistant`, ADR-0019, ADR-0020 | same, plus ranked improvement options | T3 | Independent review | N0 |
| R4 | Candidate quality and simulation reduction: fidelity ladder, optimizer, surrogate, reuse of run history | `Analysis/Optimization`, `NeuralFoil`, `LiveGpu`, `WingDesign`, run store | same, plus ranked options | T3 | Independent review | N0 |
| R5 | SU2: the existing emitter, the backend seam, SU2 facts from primary sources | `Su2CaseEmitter.cs`, `SolverSelector.cs`, ADR-0014, the web | a phased plan with spikes named and each external fact cited | T3 | Independent review | N0 |
| R6 | Whole-project delta: status of FR-001..FR-195, CI, docs graph, supply chain, hygiene markers | backlogs, `gh run list`, `docs-graph.py inventory` | a status table with evidence per row | T2 | Independent review | N0 |
| J1 | Join: deduplicate by root cause, verify every P0 and P1 at its cited line | N1, N2, R1..R6 | each P0 and P1 opened by the lead, or downgraded to Inferred | T3 | Reasoning | N1, N2, R1..R6 |
| G1 | **Floor, immovable.** Adversarial gate on the draft | draft review and backlog | PASS or BLOCK per lens, recorded | T3 | Independent review | J1 |
| W1 | Write review, backlog, frontmatter; supersede rev2; derive, validate, snapshot; render HTML; audit | J1, G1 | `docs-graph.py validate` exit 0 read on its own line | T0 | Deterministic mechanics | G1 |
| U1 | `/ui-design` critique: measure with `ui-craft-gate.py`, rubric critique, punchlist | W1, Desktop views, `DESIGN.md` | punchlist rows carry location, dimension, severity, evidence, fix, confidence | T3 | Reasoning | W1 |
| A1 | **Floor, immovable.** Audit entries and the cost ledger | all | entries appended | T0 | Deterministic mechanics | U1 |

```mermaid
flowchart LR
  N0 --> N1 & N2 & R1 & R2 & R3 & R4 & R5 & R6
  N1 & N2 & R1 & R2 & R3 & R4 & R5 & R6 --> J1 --> G1 --> W1 --> U1 --> A1
```

## Edges (Stage 3)

- R1..R6 and N2 have no data or decision edge between them. The serial order of the naive graph was incidental
  and is deleted.
- W1 to U1 is a **decision edge**: the `/solve` and run-loop findings change what the UI critique weighs. The
  user also stated the order. It stays serial.
- J1 to G1 to W1 are data edges.

## Measures (Stage 4)

| | naive | optimized |
|---|---|---|
| Nodes | 12 | 14 (the gate and the audit are promoted to their own nodes) |
| Span | 12 | 6 (N0, widest reviewer, J1, G1, W1, U1) |
| Width | 1 | 8 at the fan-out (6 agents, the lead on N2, the baseline in the background) |
| Deterministic share | 2 of 12 | 4 of 14 |
| Loops bounded | none declared | 1 of 1 |
| Floors present | implicit | G1, A1, red-first is N/A (no control is authored this turn) |

All duration figures are **Inferred**: no audit entry for a prior forensic review recorded `duration_seconds`.
Token cost rises against the naive plan (Inferred: several times, one context per reviewer). Completeness and
rigor rise with it, because no single context can hold 192,000 lines, so the ranking holds on the first axis.

## Fan-out contract (Stage 5)

- **Independence:** passes. Reviewers read only. No shared exclusive resource: none of them builds or runs a
  solver. N1 is the only node that builds.
- **Coupling:** loose and breadth-first. This is the case where parallel exploration earns its cost.
- **Width cap:** 6 agents. Justification over the default of 4: six subsystems with no cross edges.
- **Transient failure:** one retry of a failed agent with the same brief; a second failure makes the lead take
  that lens at reduced depth and say so in the review.
- **Per-branch exit:** findings in the `FR` schema, each with `file:line`, evidence, confidence and the
  disconfirming check attempted.
- **Join rule:** all six must report. A partial is accepted only with its lens marked "partially reviewed".
- **Containment:** a reviewer's report is a claim, not a verification. J1 re-opens every P0 and P1.
- **Fallback:** the lead reviews serially if the fan-out cannot run.

## Loop (Stage 7)

G1 may send findings back to J1. Variant: the count of findings that are neither verified nor struck. Floor:
zero. Exit: zero. Cap: two passes; a third is a defect signal and the remaining items ship labelled Flagged.

## Budget and degradation (Stage 9)

The full `/document` bundle regeneration is **not** in this turn's budget. Degradation path: doc-versus-code
contradictions are recorded as findings and a `/document` backlog item is raised. No gate is dropped.

Re-plan checkpoints: after N2 (a confirmed regression becomes the lead finding), after N1 (a red baseline
changes the readiness verdict), after J1 (a P0 reorders the backlog phases).

## Cost versus delivery ledger

Recorded 2026-12-29 after execution. Durations come from the audit markers and agent reports; token figures are
the agents' own reported totals where a report gave one, otherwise **not recorded**.

| measure | planned | actual |
|---|---|---|
| Nodes | 14 | 16: the UI critique ran two reviewers (U1 structure, U2 states and accessibility) and the gate ran two adversaries |
| Fan-out width | 8 | 8 at the first fan-out, then 2 at the gate |
| Gate passes (cap two) | at most 2 | 2. Both adversaries returned BLOCK on pass 1. Pass 2 was a revision by the lead; the revised draft was **not** re-submitted, and the review records the Test Architect's veto as open |
| Rework | none planned | one full rewrite of the review and the backlog after the gate; one context compaction mid-turn |
| Gate agents | not planned | Test Architect: 361 s, 61 tool uses, 216,748 tokens. Simplifier: 208 s, 17 tool uses, 118,968 tokens |
| First-wave reviewers | 6 plus 2 UI | durations and tokens not recorded (lost at the compaction) |
| Baseline | green or red read on its own line | exit 0; Desktop harness not run |
| Floors | G1, A1 | G1 ran and changed the output; A1 appended. `/document` regeneration stayed out of budget and became FR-229 |

**What the gate bought.** Two findings that their own citations refuted (FR-197's closed-window claim, FR-205's
"dead end"), four priority changes, six merges, and an oracle on every P1 row. A draft written without the gate
would have shipped 16 P1 items; nine survived.

**What the next plan should change.** Give the gate the draft's P1 list before the prose is written: both
overstatements came from carrying a reviewer's wording into the review without re-opening the neighbouring lines.
Record each reviewer's duration and tokens to a file as it reports, so a compaction cannot lose them.
