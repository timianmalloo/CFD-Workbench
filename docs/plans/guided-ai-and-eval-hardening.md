---
id: plan-guided-ai-and-eval-hardening
title: "Execution Graph Plan: Integrated Guided AI Assistant (Option A) + Live Eval Gate Hardening (Option B)"
type: doc
status: active
owner: "@timianmalloo"
phase: planning
tags: [optimize-graph, guided-ai, eval-gate, byok, assistant, design-slice, implement]
links:
  - { to: spec-guided-ai-assistant, rel: relates-to }
  - { to: design-guided-ai-assistant, rel: relates-to }
  - { to: design-byok-assistants, rel: relates-to }
  - { to: proof-assistant-live-eval, rel: relates-to }
  - { to: proof-guided-ai-assistant, rel: relates-to }
  - { to: proof-eval-gate-hardening, rel: relates-to }
review-by: "2027-02-28"
summary: >-
  Two-worktree parallel execution graph for (A) designing and implementing the Integrated Guided AI
  Assistant & Conversational CAD Edit experience in C#/Avalonia on top of AssistantResponseContract,
  and (B) hardening the live BYOK evaluation gate (transport-vs-model separation, per-case receipt
  reasons, and eval-06 citation variance stabilization), converged in an isolated integration worktree
  without touching primary main.
---

# Execution Graph Plan: Guided AI Assistant & Live Eval Gate Hardening

## Goal State
- **Goal:** Execute Option A (C#/Avalonia design slice + TDD implementation of Integrated Guided AI Assistant per `spec-guided-ai-assistant`, renumbering proposed copy to `COPY-946..967`) and Option B (Live Eval Gate hardening: separate transport errors from model failures, persist per-case failure reasons in eval receipts + CLI/Desktop views, stabilize `eval-06` `c06-valid-citation` variance) in parallel across isolated git worktrees off `main` (`1ad3ed79`).
- **Done when:** Both tracks pass red-first TDD + live mutants in their own worktrees, merge cleanly into a single integration worktree branch off `main`, pass full `bash tools/run-tests.sh` + static/doc gates, pass independent read-only Adversary verification (`VERDICT: PASS` / `CLEARS-THE-VETO: yes`), refresh derived HTML views, docs index, security rollups, and audit log, and hand back the verified worktree branch without modifying primary `D:\Projects\CFD-Workbench`.
- **Not in scope:** Modifying or merging into primary `D:\Projects\CFD-Workbench` (concurrent Claude session isolation per WT1); live cloud API calls in CI/tests; OS screen-reader AT; external CAM `SPIKE-CAD-02`.
- **Tier:** T2 · **Fan-out cap:** 2 parallel authoring worktrees (`feat/guided-ai-assistant` || `feat/eval-gate-hardening`) + 1 read-only independent Adversary verifier.

## Stage 0 Triage
T2 multi-workstream build touching durable eval receipt hashing/serialization, typed CAD command compilation, Desktop Avalonia UI craft/accessibility (hard veto), security/redaction boundaries (hard veto), and test verification (hard veto) — execution graph planning is required (GO16).

## Optimized Execution Graph (DAG)

```mermaid
flowchart LR
  N0["N0: Grounding + Seam Freeze + Worktrees (T0)"] --> NA["NA: Option A — Guided AI Design Slice + Core/Analysis/Desktop/CLI TDD (T2, wt-A)"]
  N0 --> NB["NB: Option B — Live Eval Hardening Design + Core/Analysis/Persistence/CLI/Desktop TDD (T2, wt-B)"]
  NA --> N3["N3: Integration Merge into Combined Worktree + Full Test Ring + Static Gates (T0)"]
  NB --> N3
  N3 --> N4["N4: Independent Read-Only Adversary Gate (T2, Subagent)"]
  N4 --> N5["N5: Derived Views, Docs Graph, Security Rollups, Audit Log & Worktree Handoff (T0)"]
```

## Node Table

| Node | Capability | Tier | Goal | Inputs | Exit Condition / Oracle | Depends On |
|---|---|---|---|---|---|---|
| `N0` | Deterministic mechanics | T0 | Ground on `AssistantContracts`/`AssistantEvalSuite`/`AssistantService`/`ModelArea`, freeze seam & copy ID ranges, create two isolated worktrees off `1ad3ed79` | `main` (`1ad3ed79`), `spec-guided-ai-assistant`, `proof-assistant-live-eval` | Both worktrees clean on `1ad3ed79`; primary `D:\Projects\CFD-Workbench` untouched | — |
| `NA` | Reasoning + Deterministic | T2 | `/design-slice` (`docs/design/guided-ai-assistant.md`) + red-first TDD across Core (`GuidedAssistantContracts`, `GuidedAssistantCompiler`, `GuidedNextActionEngine`, `GuidedAssistantValidators`, `AssistantResponseContract` / `AssistantEvalSuite` v2.1), Analysis (`GuidedAssistantService`), Desktop (`GuidedAssistantSidebar`, `GuidedAssistantCopy` `COPY-946..967`, `ModelArea` wiring & viewport overlay + tooltips), CLI, Proof Pack, >=3 live mutants killed | `spec-guided-ai-assistant`, `feat/guided-ai-assistant` worktree | Build 0 errors, Core/Analysis/Desktop/Cli tests green, >=3 mutants killed, static gates green, committed on `feat/guided-ai-assistant` | `N0` |
| `NB` | Reasoning + Deterministic | T2 | Eval hardening design addendum (`docs/design/byok-assistants.md`) + red-first TDD for transport-vs-model separation, per-case receipt reasons & integrity hash, `eval-06` (`c06-valid-citation`) stabilization, `AssistantSettingsStore` round-trip/legacy compat, CLI + `AssistantSettingsDialog` surfacing (`COPY-968..972` if needed), Proof Pack, >=3 live mutants killed | `proof-assistant-live-eval`, `notebook-schema-refusal`, `feat/eval-gate-hardening` worktree | Build 0 errors, Core/Analysis/Desktop/Cli tests green, >=3 mutants killed, static gates green, committed on `feat/eval-gate-hardening` | `N0` |
| `N3` | Deterministic mechanics | T0 | Merge `feat/eval-gate-hardening` into `feat/guided-ai-assistant` (or integration branch off `1ad3ed79`), reconcile shared Assistant seams (`AssistantContracts`, `AssistantEvalSuite`, `AssistantService`, `DESIGN.md`), run full `bash tools/run-tests.sh` + all static/doc gates | `NA`, `NB` | Zero conflict markers; `TESTS-GREEN` across Core/Analysis/Desktop/Cli/Python; all static gates exit 0 | `NA`, `NB` |
| `N4` | Independent review | T2 | Independent read-only Adversary review (Test Architect HARD VETO, Security & Identity HARD VETO, UX & A11y HARD VETO, Hydrodynamicist, Data & Persistence, Simplifier) | Combined integration worktree | `VERDICT: PASS` & `CLEARS-THE-VETO: yes`; any P0/P1 remediated & re-verified | `N3` |
| `N5` | Deterministic mechanics | T0 | Render HTML views (`render-markdown.py`), `docs-graph.py derive`, security rollups, `check-docs.py`, `audit-log.py`, remove temporary second worktree (keeping combined verified worktree clean), record Planned vs Actual | `N4` | `check-docs.py` exit 0, `design-lint --strict` 0 warnings, clean git status on integration worktree, primary `main` untouched | `N4` |

## Concurrency, Shared Surfaces & Loop Contracts
- **Fan-out contract (`NA` || `NB`):** Width cap `2`. Physically isolated into separate git worktrees (`D:\Projects\CFD-Workbench-feat-guided-ai-assistant` and `D:\Projects\CFD-Workbench-feat-eval-gate-hardening`) so MSBuild/dotnet `bin/`/`obj/` and git indexes have zero contention.
  - **Shared-surface seam contract (GO14a):**
    - `DESIGN.md` copy blocks are strictly disjoint: `COPY-943..945` unchanged (existing); Option A owns `COPY-946..967`; Option B owns `COPY-968..972`.
    - Option A puts Guided AI domain/compiler/service/UI logic in dedicated `GuidedAssistant*` files and bumps `EvalThresholdsVersion` to `"2.1"` adding active Guided AI eval items (`eval-13`, `eval-14`).
    - Option B owns eval receipt per-case outcomes/reasons, transport-vs-model distinction, `AssistantService.RunEvaluationAsync` failure classification, `AssistantSettingsDialog` eval failure detail, and `c06-valid-citation` stabilization (keeping `"2.0"` on its branch; Coordinator preserves `"2.1"` + Option B's hardened engine at `N3`).
    - Derived files (`docs/docs-index.js`, `docs/audit/*`, `docs/security/*` rollups) are Coordinator-owned at `N5` only.
  - **Partial-failure containment:** If one track blocks, the other finishes and commits cleanly on its own branch without corrupting the other track or primary `main`.
- **Shared-surface guards (GO14a):** `tools/store_subset.py` (Core zero I/O), `ArchitectureTests.cs` (Analysis zero banned Core calls), `tools/check-foildsl-spec-sync.py` (Grammar..EOF untouched), `tools/check-event-subscribers.py` (zero leaked event handlers), `docs/ai-forward-pack/scripts/xaml-token-lint.py` (zero raw XAML tokens), `TokenDisciplineTests.cs` (zero raw C# sizes/colors), `tools/check-proof-pii.py`, `docs/ai-forward-pack/scripts/design-lint.py --strict`, `tools/check-docs.py`.
- **Loop termination contracts (GO8–GO10):**
  1. **TDD fix loop per track:** Variant = failing test count (floor `0`); cap = 3 targeted fix passes per failure before stopping to report.
  2. **Adversary repair loop (`N4`):** Variant = open P0/P1 finding count (floor `0`); cap = 2 repair cycles (circuit breaker -> stop and report).
- **Metrics (Before vs After, Inferred):** Serial span `T₁ = 6` stages (Design A + Impl A + Design B + Impl B + Gate + Closeout); parallel span `T∞ = 4` stages by overlapping `NA` and `NB` in isolated worktrees (~35–45% wall-clock reduction with zero gate weakening).

## Budget & Degradation Path
- Never drop a hard veto, red-first check, mutant test, or static gate. If context/time tightens on Option A, ship all 4 canonical conversational CAD scenarios + Guide + Ask + Edit Wing + Tooltip coachmarks cleanly with concise, well-factored code rather than expanding speculative extras.

## Planned vs Actual

| Dimension | Planned | Actual | Notes |
|---|---|---|---|
| **Graph topology** | 2 parallel isolated worktrees (`NA` \|\| `NB`) + combined integration worktree (`N3`) + read-only independent Adversary (`N4`) + single-writer closeout (`N5`) | Executed as planned; primary `D:\Projects\CFD-Workbench` remained 100% untouched | Only 2 tiny expected merge conflicts (`DESIGN.md` copy blocks and `AssistantEvalSuite.cs` doc summary); zero build/lock contention. |
| **Adversary repair cycles** | Variant = open P0/P1 count (cap 2 cycles) | **1 cycle** (`BLOCK` on Option A: 3 P0 + 5 P1; Option B cleared all hard vetoes with 0 P0/P1 → all `F-01..F-10` remediated & re-verified) | Independent Adversary caught real UI/wiring/validator bugs (`F-01` unreachable sidebar, `F-02` legacy edit routing, `F-03` stub AI-04 inspector, `F-05` unit allowlist & Area HoldRootChord, `F-06` `ContractError`/unsupported op, `F-07` physics preview & `COPY-952` button, `F-08` proof frontmatter & dangling link). |
| **Integrated verification (`N3` + Repair)** | 0 failures across Core/Analysis/Desktop/Cli/Python + 6 static gates + `check-docs.py` + 8 live mutants killed | **2,530 passed, 0 failed** (Core 1060 / Analysis 384 / Desktop 1022 / CLI 53 / Python 11), **8/8 live mutants killed** (4 Option A + 4 Option B), all 6 static gates + `check-docs.py` exit `0` | All acceptance gates verified directly in `D:\Projects\CFD-Workbench-feat-guided-ai-and-eval-hardening`. |
