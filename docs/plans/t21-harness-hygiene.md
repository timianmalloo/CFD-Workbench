---
id: plan-t21-harness-hygiene
title: "Wave 3c harness junction and pointer-rest plan"
type: doc
status: active
owner: "@t21-harness-junction-and-ambient-pointer"
phase: verification
tags: [plan, wave3c, fr-052, fr-101]
links:
  - { to: forensic-review-rev2-backlog, rel: relates-to }
  - { to: proof-t21-harness-hygiene, rel: relates-to }
  - { to: coordination-next-round-2026-12-19, rel: depends-on }
review-by: "2027-06-20"
summary: >-
  Plans scoped fixture cleanup, Desktop pointer isolation, and low-load verification
  while the WSL solver holds the machine.
---

# Wave 3c harness junction and pointer-rest plan

T1, fan-out zero, 75 tool calls and 30 minutes. The assigned branch is the delivery surface. Ruling 367 governs removal and the build budget. The project store, product UI, solver and sibling tracks are outside this change.

| Node | Capability | Depends on | Exit |
| --- | --- | --- | --- |
| Ground | Reasoning | Contract | Identify fixture producers, the Git removal gate and the actual toast hover event. |
| Junctions | Reasoning and deterministic mechanics | Ground | A real temporary worktree exercises report-only, dirty refusal and removal. Directory targets survive the unlink helper. |
| Pointer | Reasoning and deterministic mechanics | Ground | A rendered toast starts hovered, then the shared helper clears its hover and its hold expires. Elevation uses the same helper. |
| Verify | Deterministic mechanics | Junctions, Pointer | Run only constrained C# builds and exact selectors. Read named results, scratch state and prescribed Python gate statuses. |
| Deliver | Deterministic mechanics | Verify | Record evidence, scope limits and the pack deviation, then commit owned files locally. |

```mermaid
flowchart LR
    Ground --> Junctions
    Ground --> Pointer
    Junctions --> Verify
    Pointer --> Verify
    Verify --> Deliver
```

The unbatched alternative builds Desktop separately for each slice. The selected graph shares Desktop builds across the slices and keeps all C# runs serial. With unit-weight nodes, modeled work is five nodes, dependency span four nodes and execution span five at width one. These counts are inferred. The resource limits, named test oracles, path ownership and exit gates are fixed.

The checkpoints are the first real junction walk, the first rendered hover failure and each measured test duration. A rerun must resolve a named failing assertion or compile error. A test that exceeds the coexistence limit is reported and omitted from repeats. File ownership disputes go to the operator. The [proof record](../proof/t21-harness-hygiene.md) records actual results and the disposition of the Core scope.
