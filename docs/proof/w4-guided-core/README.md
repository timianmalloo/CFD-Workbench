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
| `GuidedParser_LegacyTipVerbs_RefusedAtValidation_TypedCode` (Core) | `542da35f` | `actual unknown-edit-op:SetTipTangent` | `f652a78a` |
| `GuidedParser_CornerCapDimensionProfileSweep_ParseToTypedFields` (Core) | `542da35f` | `actual Refused` | `f652a78a` |
| `GuidedParser_OutOfRange_ExtraField_UnadmittedProfile_Refused_NeverClamped` (Core) | `542da35f` | `actual unknown-edit-op:SetTipCornerRadius` | `f652a78a` |
| `GuidedScenario_GAI04..GAI07`, `GuidedHeld_*`, `GuidedFlatEdge_*`, `GuidedBytes_*` (Core, 7 checks) | `2558fe30` | `FAIL ... NotImplementedException` (stub `GuidedEditCompiler.Apply`) | `cc7a63ea` |
| `GuidedInventory_EveryResponseFieldHasConsumerOrRefusal_PlantedUnreadFieldFails` (Core) | `f589d0b5` | `NotImplementedException` (stub `Map`); first real run named 4 unread fields, each then mapped | `d2f4457d` |
| `GuidedInventory_TierCfd_RefusedWithCodeNamingW6` (Core) | `f589d0b5` | `Expected Refused; actual Shown` | `d2f4457d` |
| GAI-05, GAI-07, `GuidedHeld_*` with every admitted preview committed (review B1-B3) | `c625eb8a` | `ContractError: DSL-NOT-ASSESSED` | `26e53758` |
| `GUIDED-SPEC-IDS` (`tools/check-guided-spec-ids.py`) | `--self-test` plants 5 shapes | each planted shape caught | `f005d2b3` |

## Mutants (H3, H6)

Run by `run-mutants.sh` shape: apply, build, run `CFD_TEST_ONLY=Guided`, restore. Observed at `cc7a63ea`.

| mutant | result | killing check |
|---|---|---|
| HoldSpan behaves as HoldRootChord | killed | GAI05 `span_mm: expected 900.0; actual 1199.2` |
| corner radii scale with the chords | killed | GAI05 and GuidedHeld (`corners { leading 9.0058...`) |
| tip minimum reads the authored corner chord | killed | 5 checks (`flat_mm: expected 98.79; actual 120.00`) |
| tip minimum reads `WingEstimates.Chord(def, 1)` | **survives, equivalent** | on 4.3 `Chord(def, 1)` reads the effective edge, so it equals the flat edge whenever the corners fit. The geometry review (m1) names the one difference: a Round tip whose corner chord is under the minimum gives a bare code instead of the typed reason. Not yet killed. |

## Geometry review (computational-geometry-expert, Adversary, at `cc7a63ea`)

Verdict BLOCK, narrow hard veto not triggered. B1 (chord scale moved the root leading-edge datum), B2 (sweep broke the
root_mirror lock), B3 (the preview admitted what the commit refused): confirmed red at `c625eb8a`, fixed at `26e53758`.
M1 (sweep detail), M2 (wrong rail blamed / 0 mm), M4 (unchecked repair) fixed at `26e53758`. Open: M3 (secant step damping),
M5 (an x-only chord scale changes the quarter-chord sweep on a swept foil; no diff row shows it), m1, m2, m3, n1.
