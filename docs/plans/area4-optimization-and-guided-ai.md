---
id: plan-area4-optimization-and-guided-ai
title: "Execution Graph Plan: Area 4 Local Optimization Loop + Integrated Guided AI Assistant Spec & Mockup"
type: doc
status: active
owner: "@timianmalloo"
phase: planning
tags: [optimize-graph, area-4, optimization, guided-ai, specify, ui-design, implement]
links:
  - { to: spec-cfd-workbench-v1, rel: implements }
  - { to: design-local-optimization, rel: relates-to }
  - { to: proof-area4-optimization, rel: relates-to }
  - { to: spec-guided-ai-assistant, rel: relates-to }
  - { to: mockup-guided-ai-assistant, rel: relates-to }
review-by: "2027-02-28"
summary: >-
  Two-track parallel execution graph for (1) clean/build verification, (2) designing and implementing
  the Area 4 Local Optimization Loop (XS-02, RES-05, CAND-01, COMMIT-01) across Core, Analysis, CLI,
  and Desktop, and (3) specifying and building a verified self-contained HTML mockup for the Integrated
  Guided AI Assistant & Conversational CAD Edit experience, gated by independent Adversary review.
---

# Execution Graph Plan: Area 4 Optimization Loop & Guided AI Assistant

## Goal State
- **Goal:** (1) Verify clean/pushed git state and run a full `dotnet clean` + `dotnet build`; (2) design and implement the Area 4 Local VLM/Strip Optimization Loop (`XS-02`, `XS-03`, `RES-05`, `CAND-01`, `COMMIT-01`) with red-first tests and live mutants across Core, Analysis, CLI, and Desktop; (3) produce a three-layer spec, UI review, and Playwright-verified interactive HTML mockup for the Integrated Guided AI Assistant (guided sidebar, next-action tooltips, Q&A helper, and conversational CAD/property-sheet edit dialog covering all 4 user examples).
- **Done when:** Clean build is green; Area 4 Optimization design, code, Proof Pack, red-first tests, and mutants pass full `bash tools/run-tests.sh` + static/doc gates; Guided AI spec, UI review, and interactive HTML mockup pass Playwright browser oracle + craft checks; independent Adversary verifier clears all hard vetoes; docs index, HTML views, and audit/change logs are updated and committed on `main`.
- **Not in scope:** Implementing the newly specified Guided AI Assistant in C#/Avalonia (spec + interactive HTML mockup only); CFD-in-the-loop optimization (Appendix R reserved); live cloud LLM API calls in CI; external CAM `SPIKE-CAD-02`; OS screen-reader AT (standing operator directive).
- **Tier:** T2 · **Fan-out cap:** 2 concurrent authoring tracks (100% file-disjoint) + 1 read-only independent Adversary verifier.

## Stage 0 Triage
T2 multi-deliverable turn with durable schema changes (`cfdw-project-2`), numerical optimization loop, UI craft/a11y vetoes, and two independent workstreams — planning is warranted (GO16).

## Optimized Execution Graph (DAG)

```mermaid
flowchart LR
  N0["N0: Git Sync + Clean/Build (T0)"] --> N1["N1: Area 4 Optimize Design Slice (T2)"]
  N0 --> N5["N5: Track B Guided AI Spec + UI Mockup + Browser Oracle (T2, Subagent)"]
  N1 --> N2["N2: Area 4 Optimize Core + Analysis + CLI TDD (T2)"]
  N2 --> N3["N3: Area 4 Optimize Desktop UI + Charts + Tests (T2)"]
  N3 --> N4["N4: Integrated Test Ring + Static Gates (T0)"]
  N4 --> N6["N6: Independent Adversary Gate — Track A + Track B (T2, Read-only Subagent)"]
  N5 --> N6
  N6 --> N7["N7: Derived Views, Docs Graph, Audit & Commit (T0)"]
```

## Node Table

| Node | Capability | Tier | Goal | Inputs | Exit Condition / Oracle | Depends On |
|---|---|---|---|---|---|---|
| `N0` | Deterministic mechanics | T0 | Confirm git sync + full `dotnet clean` + `dotnet build --no-incremental` | Clean `main` (`4ad74f5b`) | `git rev-list` `0 0`; `dotnet build` exit 0, 0 errors | — |
| `N1` | Reasoning | T2 | Author Area 4 Optimization design slice (`docs/design/local-optimization.md`) | Spec A5.9, `SweepRecord.cs`, `AuthoringSession.cs` | DM1–DM18 model, E7 surfaces, physics/constraints, STRIDE/LINDDUN, test/mutant plan complete | `N0` |
| `N2` | Reasoning + Deterministic | T2 | Red-first TDD for Core (`OptimizationRecord.cs`, `FoilSource.PatchControlValues`, `AuthoringSession`), Analysis (`OptimizationEngine`, `OptimizationService`, `OptimizationProjection`), CLI (`OptimizeVerb`) | `N1` | `T-OPT-01..08` seen red → green, mutants killed, `store_subset.py` & `ArchitectureTests` & `check-foildsl-spec-sync.py` green | `N1` |
| `N3` | Reasoning + Deterministic | T2 | Red-first TDD for Desktop Area 4 `Optimize` sub-tab (Setup/Preview zero-Run, Local Run, Pareto + Parallel Coords charts + Table Twin + Provenance + Accept to CAD) | `N2` | `T-OPT-09..10` red → green, `xaml-token-lint.py`, `TokenDisciplineTests`, `check-event-subscribers.py` green | `N2` |
| `N4` | Deterministic mechanics | T0 | Full `bash tools/run-tests.sh` + static gates | `N3` | 0 failures across Core/Analysis/Desktop/Cli/Python + all static gates exit 0 | `N3` |
| `N5` | Reasoning + Deterministic | T2 | Parallel subagent: `/specify` + `/ui-design` + Playwright browser oracle for Guided AI Assistant (100% file-disjoint from Track A) | Spec v1, Notebook spec, `DESIGN.md` | Spec `.md/.html`, self-contained `.html` mockup + `.md` hub, UI review `.md/.html`, Playwright oracle green (0 external loads, 8 states × 3 themes, all 4 examples live) | `N0` |
| `N6` | Independent review | T2 | Independent Adversary verification (Test Architect HARD VETO, Hydrodynamicist, Data & Persistence, Security HARD VETO, UX & A11y HARD VETO, Simplifier) | `N4`, `N5` | `VERDICT: PASS` / `CLEARS-THE-VETO: yes` on both Track A & Track B; any findings remediated & re-verified | `N4`, `N5` |
| `N7` | Deterministic mechanics | T0 | Render HTML views, `docs-graph.py derive`, security rollups, `check-docs.py`, Proof Pack, audit/change logs, Planned vs Actual | `N6` | `check-docs.py` exit 0, `design-lint --strict` 0 warnings, clean commit on `main` | `N6` |

## Concurrency, Shared Surfaces & Loop Contracts
- **Fan-out contract (`N1..N4` || `N5`):** Width cap `2`. 100% file-disjoint (`Track A`: `docs/design/local-optimization.*`, `docs/proof/area4-optimization/**`, `src/**`, `tests/**`; `Track B`: `docs/specs/guided-ai-assistant.*`, `docs/mockups/guided-ai-assistant.*`, `docs/reviews/ui-guided-ai-assistant.*`, `tools/check-mockup-guided-ai.mjs`, `docs/proof/guided-ai-assistant-browser-check.json`). Shared files (`docs/docs-index.js`, `docs/audit/*`, `DESIGN.md`, `docs/security/*`) are single-writer owned by Coordinator at `N7`. Partial failure containment: if either track hits a blocker, the other finishes cleanly and the blocker is reported without corrupting shared files.
- **Shared-surface guards (GO14a):** `store_subset.py` (Core pure zero-I/O), `ArchitectureTests.cs` (zero banned Core prefixes called from Analysis), `check-foildsl-spec-sync.py` (no edits to `FoilSource.Grammar..EOF`), `check-event-subscribers.py` (zero unsubscribed C# events), `xaml-token-lint.py` (zero raw XAML colors/dimensions), `TokenDisciplineTests.cs` (zero raw C# `FontSize`/colors/unresolved resources), `SweepViewTests.cs` (existing 3 sub-tab labels preserved).
- **Loop termination contracts (GO8–GO10):**
  1. **Optimizer search loop (`OptimizationEngine`):** Variant = remaining evaluation budget `evalsRemaining` (strictly decreases by 1 per candidate evaluation, well-founded floor `0`) AND simplex/pattern step radius `stepNorm` (floor `1e-4`); exit on convergence (`stepNorm <= 1e-4`), budget exhausted, `CancellationToken`, or `DOC-SIZE`; cap = `MaxEvaluations = 120` (circuit breaker).
  2. **Adversary repair loop (`N6`):** Variant = open Blocker/Major finding count (floor `0`); cap = 2 repair cycles (circuit breaker → stop and report).
- **Metrics (Before vs After, Inferred):** Naive serial span = 7 stages (`T₁ = T∞ = 7`); optimized span `T∞ = 5` by overlapping `N5` (Guided AI Spec + Mockup + Oracle) across `N1..N4` (Area 4 Optimization), saving ~35–45% wall-clock without weakening a single gate.

## Budget & Degradation Path
- Never drop a hard veto, red-first check, mutant test, or browser oracle. If wall time or context runs tight, keep the optimization engine's deterministic gradient-free solver compact and cleanly scoped before expanding optional chart extras; never skip `N6` independent verification.

## Planned vs Actual
| Dimension | Planned | Actual | Notes |
|---|---|---|---|
| **Graph topology** | 2 parallel authoring tracks (`N1..N4` \|\| `N5`) + 1 read-only independent Adversary (`N6`) + single-writer closeout (`N7`) | Executed as planned (100% file-disjoint during fan-out) | Zero merge conflicts or shared-file races. |
| **Adversary repair cycles** | Variant = open P0/P1 count (cap 2 cycles) | **1 cycle** (`BLOCK` on Track A / `PASS-WITH-CONDITIONS` on Track B → `PASS`, `CLEARS-THE-VETO: yes` on both) | Adversary caught `P0-A1` (`UnitScale`), `P0-A2` (`root_mirror`), `P1-A3` (`OPT-ALREADY-RUN`), `P1-A4` (wind-axis lift), `P1-A5` (dangling KB link), and Track B `P2-B1..B3` + `P3` pin focus restore. |
| **Unplanned root-cause diagnosis** | 0 anticipated Desktop hangs | 1 real bug caught via `dotnet-dump` (`UI-RADIO-GROUP-PINGPONG` in `OptimizeWorkspaceView`) | Fixed per-instance `RadioButton.GroupName` + `OnDetachedFromVisualTree`; `Desktop.Tests` went from 11 timeouts to `1,016 passed, 0 failed`. |
| **Integrated verification (`N4`)** | 0 failures across Core/Analysis/Desktop/Cli/Python + 6 static gates + live mutants | `TESTS-GREEN 452 s` (`2,485 passed, 0 failed`), `5/5` mutants killed (`M1..M5`), `6/6` static gates clean, Playwright oracle `passed: true` (`17/17` interactive, `24/24` WCAG AA, `0` overflow, `0` LAB-01) | All acceptance gates verified directly on disk. |
