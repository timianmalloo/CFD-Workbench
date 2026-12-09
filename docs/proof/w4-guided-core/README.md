---
id: proof-w4-guided-core
title: "W4 track D: the guided assistant core on FoilDSL 4.3"
type: proof-pack
summary: "Red-first ledger for track D: the step-0 contracts and shared loopback provider, then the 4.3 compiler, validators, next-action engine and guided service."
status: active
owner: "@track-d-guided-core"
phase: implementation
tags: [w4, guided-assistant, foildsl-4-3, red-first]
links:
  - { to: rulings, rel: depends-on }
---

# W4 track D: the guided assistant core (Ruling 310 D3, Ruling 311)

Proof note for `feat/w4-guided-core`. The reproducing script is `bash docs/proof/w4-guided-core/run-guided-checks.sh`.
It builds Release once and prints every `Guided*` line of the Core and Analysis harnesses.

## Red-first ledger (H10)

Each row is a check, the commit where it was red, the red line, and the commit where it turned green.

| check | red commit | red line | green commit |
|---|---|---|---|
| `Guided_ReceiptKind_MajorVersionDecides_V3UnlocksGuided_V2KeepsProposals` (Core) | `c1660f8b` | `FAIL ... NotImplementedException` (stub `KindOf`) | step-0 green |
| `Guided_ContextualQa_GroundedShown_UngroundedNumeralWithheld_ForbiddenFieldRefused` (Core) | `c1660f8b` | `FAIL ... NotImplementedException` (stub validator) | step-0 green |
| `GuidedLoopback_PinnedRepliesInOrder_CountsAndRecordsRequests_PastEndIs500` (Analysis) | `c1660f8b` | `FAIL ... NotImplementedException` (stub `Pinned`) | step-0 green |
| `GuidedLoopback_DelayedReply_TimesOutClient_ReplayHandlerRefusesNonLoopbackHost` (Analysis) | `c1660f8b` | `FAIL ... NotImplementedException` (stub `Pinned`) | step-0 green |
| `Guided_ContractUnion_HasCornerVerbs_NoLegacyTipVerbs_TooltipDefaultOn` (Core) | main `8f6ec365` | does not compile on main (no corner verbs, no tooltip field) | `c1660f8b` (contract shape only) |
