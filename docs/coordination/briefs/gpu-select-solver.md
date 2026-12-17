---
id: brief-gpu-select-solver
title: "Selector and CLI delegation"
type: doc
status: accepted
owner: "@sol-ttc"
phase: implementation
tags: [coordination, solver, cli]
links:
  - { to: coordination-gpu-solver-time, rel: implements }
  - { to: design-solver-time, rel: depends-on }
review-by: "2027-01-15"
summary: >-
  Bounded assignment for the standalone C# solver timing selector and command line.
---

# Selector and CLI delegation

```sh
python docs/ai-forward-pack/scripts/audit-log.py start --session ttc-selector --skill implement
```

**Owner:** Astra, session `ttc-owner`. **Coordinator:** Sol, session `sol-ttc`.
**Worker:** `ttc-selector` on `gpu/select-solver`. The assignment supplies your absolute worktree path.
**Tier:** T2. **Fan-out:** 0. **Deadline:** 16 December 2026 21:00 UTC and six hours from dispatch, whichever comes first.
**Budget:** Up to 120 calls and 120k tokens. Hand back a clean checkpoint at the 400k context ceiling.
**Compiled scope:** `al-01M9ZG6FJNWPRAAWPNZ16YZ9NE`, dispatchable with all decisions closed.

## Goal

Implement the standalone deterministic C# decision and the `solver-time select` CLI in the accepted contract.
The selector evaluates local evidence and returns an explanation for the requested task. Calibration and
production launch stay separate. Keep file and console behavior compatible with Windows x64 and ARM64.

## Inputs

- Read `AGENTS.md`, `docs/ai-forward-pack/codex.md` and the relevant implementation, testing, data-model,
  and end-to-end standards. Apply the repository `implement` skill and read the accepted
  `docs/specs/solver-time.md`, `docs/architecture/solver-time.md` and `docs/design/solver-time.md`.
- The shared design at commit `8c91f8188dc060b67d8ab08a579787d81f21fd1d` has SHA-256
  `7f192ecf9a631841bec8c4f6ada8e7879dca0efed0301ae83c9f81a3ff0af9fc`.
  Read the entire contract, especially the amended fallback budget and exact stage identifiers.
- Use the common-base commit containing `docs/coordination/gpu-solver-time.md` and this brief. Confirm
  the brief blob and branch from the dispatch. Apply `coord doctor` inside the assigned worktree, with
  `AGENT_SESSION=ttc-selector`. The primary install is inherited.
- Do not reinterpret a contract ambiguity. Return the exact clause and a minimal counterexample to Sol.
  Write a typed seam if the assumption would change Python producer or C# consumer behavior.

## Owned paths

- New files only under `src/CfdWorkbench.Core/SolverTime/` and `src/CfdWorkbench.Cli/SolverTime/`.
- In `src/CfdWorkbench.Cli/Program.cs` add the dispatch and usage line only.
- New tests only under `tests/CfdWorkbench.Core.Tests/SolverTime/` and
  `tests/CfdWorkbench.Cli.Tests/SolverTime/`. In
  `tests/CfdWorkbench.Core.Tests/IdentityTests.cs` and `tests/CfdWorkbench.Cli.Tests/CliTests.cs` add
  harness registration only.
- Use short `coord claim` holds for authored edits. Release each hold after the edit. Follow the
  pack audit mandate via machine commands. Derived or register paths need no claim. Do not directly
  edit the generated index, audit views, shared design, graph plan, or calibration fixtures.

## Do and prove

1. **Wave 1:** Validate bounded `cfdw.machine/1` input and request facts. Return the capability decision
   from the explicit current snapshot. Exercise CPU-only, missing CUDA/SU2, changed architecture or build,
   stage-specific capability, and the amended resource floor and fallback rules without calibration.
2. **Wave 2:** Read `cfdw.solver-time/1`. Enforce identity, exact workload and parallelism, finite times,
   round and witness rules, native and paired controls, memory boundaries and the ranking policy. Calculate
   the complete timed median, range and spread independently of the recommendation. Verify the shared
   golden fixture's 1.020 s and the noisy, overlap and GPU threshold boundaries. Freshly compiled code
   reads data only; no command flows from a packet to execution.
3. **Wave 3:** Route the real CLI and verify both human and JSON output on the shared example, relevant
   capability/refusal cases, and malformed or oversized input. Cover stable status, reasons, timing
   units, sample counts and the separate fastest/recommended decisions. Run a guard proving the CLI does
   not invoke a solver. Retain the repo's existing `cfd-run`, Studio and setup behavior.
4. Record red-first checks with their failing input, exact reason, and green output. Include the test
   strategy applicable to pure logic, parser, structure, real-file boundary, and the golden JSON seam.
   Reuse existing bounded user-file conventions and project references. New external dependencies are
   outside the contract.

## Run controls and receipt

Use Git Bash and the pinned Windows Python 3.15.3 and .NET 10.0.402 from dispatch. Use absolute working
paths, no `EnterWorktree`, and a standalone status for every gate. Run no live solver, .NET build or
harness during Astra's timing window. Ask Astra for a quiet window before test execution and keep
writing/reviewing while it is unavailable. Do not run the full integrated test ring in this worker
pass. Target the required Core and CLI changes during the approved window; the final combined proof
goes through the conductor. Keep fixtures independent of installed hardware and networking.

Finish on one clean, committed selector branch. Return commit SHA, focused gate outputs and exit
statuses, invocation and emitted CLI decision, observed red-to-green evidence, and the owned-path
diff. Send a typed blocker with the available commit and missing proof if a required oracle cannot
run or a contract change is needed. A transient infrastructure issue permits one retry, and
review repairs stop after two cycles. On expiry Sol keeps the branch isolated while Astra decides
the remaining scope. No pushes, main edits, solver/setup/production changes, pack changes, document
rewrites, or sub-agent dispatch from this track.
