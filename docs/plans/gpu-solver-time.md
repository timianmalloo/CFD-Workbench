---
id: plan-gpu-solver-time
title: "Execution graph for solver and device selection"
type: doc
status: proposed
owner: "@astra-ttc"
phase: planning
tags: [gpu, solver, timing, execution]
links:
  - { to: spec-solver-time, rel: relates-to }
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: proposal-gpu-accelerated-simulation, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  Separate machine preparation from the workflow decision, then split the frozen evidence contract
  between measurement and selection. A single join precedes the Surface handoff.
---

# Execution graph for solver and device selection

The multiple outcomes, new execution boundary, numerical checks and two machines require a T2 plan.
Goal and scope are those of [the specification](../specs/solver-time.md). The local contract ends at an
integrated, tested gpu/* branch. Only the Surface coordinator may advance main.

## Surface list

Local solver installations and measurement files → immutable workload, route and attempts → admission and
selection → versioned local JSON → typed client → CLI explanation → operator selects a permitted run.
Existing Studio and production compute readers retain ADR-0014. No saved design or project schema changes.
A calibration consumer must not interpret parameters as executable text.

| Node | Capability | Tier | Input and exit oracle | Depends on |
|---|---|---|---|---|
| A | Deterministic mechanics | T0 | Fetch, isolate and classify. Refuse dirty or held paths, unregistered drivers and missing handoff. | — |
| B | Deterministic mechanics | T1 | Probe host, verify downloads and builds. Require successful CUDA computation and application logs, never inventory alone. | A |
| C | Reasoning | T2 | Reconcile the proposal, user workflow and ADR. Freeze task and evidence boundaries in the spec. | A |
| D | Independent review | T2 | Owner challenges the numerical and security gates. Reject unsupported derivative or hardware claims. | C |
| E | Reasoning | T2 | Sol records ownership. Architecture and slice designs settle producer/consumer fields and examples before fan-out. | B, D |
| F | Reasoning | T2 | Fresh generated cases and measurement tests. Reject a poisoned witness and failed output before benchmarking. | E |
| G | Reasoning | T2 | Pure selector and CLI. Tests distinguish an ARM mismatch, noisy tie and missing GPU. | E |
| H | Deterministic mechanics | T1 | Exclusive serial campaign, full wall, failures and separate diagnostic evidence. Read back observed fields. | F |
| I | Independent review | T2 | Test real CLI against the receipt and counterexamples. Inspect protected-path diff and numerical evidence. | G, H |
| J | Deterministic mechanics | T1 | Conductor join, Release, readiness, docs and CI checks. Record actual gate outcomes and the tested SHA. | I |
| K | Deterministic mechanics | T0 | Verify remote gpu/* SHA and hand off. No x64 main change. | J |

```mermaid
flowchart LR
 A --> B --> E
 A --> C --> D --> E
 E --> F --> H --> I
 E --> G --> I
 I --> J --> K
```

**Inferred plan costs.** Serial naïve graph 11 units of work and span 11. The two forks keep the same
11 nodes and five deterministic nodes, cut unit span to 9, width 2, ceiling 2 units. Units count nodes,
not seconds. No causal speed claim. Historical joins T8 and T9 cost 877 and 868 seconds in the audit log.
One integrated join and one producer contract avoid paying that cost per arm. The main uncertainty is the
time needed to converge. Measurement holds the solver lease and excludes heavy gates. No parallel timings.
Scope, authorization, red-first, independent review and integrated checks are immovable.

**Contract.** The three-delegate ceiling covers Astra, Sol and a selector author. Independent tasks need
isolated trees and exact receipts. One retry for a transient download, at most two repair cycles per defect,
no silent retry of an invalid numerical result. Each branch returns the named evidence or a typed blocker.
Join only after both pass. Keep incomplete output isolated. Variants are unclassified surfaces, unresolved
review findings, remaining predetermined trials and outstanding gate receipts, each ending at zero. A cap
firing stops that track for an Owner decision. Deadline 17 December 2026 13:14 UTC. Replan after the probe,
first convergence evidence, or a changed Surface handoff. Never replace an expensive proof by a plausible estimate.

**Grounding.** Docs graph traversal from proposal-gpu-accelerated-simulation reached ADR-0014, the ARM
build proof, FR-057 and FR-077. The requested kb-graph-and-loop-engineering node was absent
(ROOT_NOT_FOUND at 4eb9b519). Used the installed execution-graph-optimization standard and measured
join history instead. The defect register calls out JOIN-RESOURCE-RACE, WSL-OWNED-GROUP-A,
WSL-CLEAN-ENV-M1 and MEASURE-CONTINUES-AFTER-INTERRUPT.

## Actual cost and delivery

The two main authoring tracks shared the contract without editing each other's production files.
The five-route hardware campaign took 4,899.817 s. The separately approved Workbench section
comparison ran 16:02–18:34 UTC with 18 completed full attempts. The initial two section preflights
were retained separately. Hardware and code checks were serialized. Actual scope added the
solver restriction, a separate Windows junction prerequisite, and the Surface-requested guided proof.
The new CLI shared a test file with the incoming sweep at different anchors. The unexpected cost was
the upstream full desktop gate, which remains separately recorded. This plan does not count a failed
join as delivery to main. See the [coordination ledger](../coordination/gpu-solver-time.md),
[receipts](../proof/gpu-solver-time/receipt.md) and [integration conditions](../proof/gpu-solver-time/seams.md).
Token costs are not exposed by this harness.
