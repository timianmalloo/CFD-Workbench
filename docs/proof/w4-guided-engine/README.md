---
id: proof-w4-guided-engine
title: "W4 track D2: the next-action engine, the guided service, and the geometry review's open findings"
type: proof-pack
summary: "Red-first ledger for track D2: GuidedNextActions (freshness-aware Tier-0 hints), GuidedAssistantService on the shared loopback (receipt gate, CAD edit preview, Q&A, explanation, FR-038 loop, timeout and rate-limit states), and the M3/M5/m1 fixes."
status: active
owner: "@track-d2-guided-engine"
phase: implementation
tags: [w4, guided-assistant, foildsl-4-3, red-first]
links:
  - { to: proof-w4-guided-core, rel: depends-on }
---

# W4 track D2: the guided engine (Ruling 310 D3, Ruling 311)

Proof note for `feat/w4-guided-engine`, which continues track D (`docs/proof/w4-guided-core/`). The reproducing script is
`bash docs/proof/w4-guided-engine/run-engine-checks.sh <log-dir>`: it builds Release once and prints every `Guided*` line of the
Core and Analysis harnesses.

## Red-first ledger (H10)

Each row is a check, the commit where it was red, the red line, and the commit where it turned green.

| check | red commit | red line | green commit |
|---|---|---|---|
| `GuidedNextActions_StaleAnalysisNearMinTip_RanksCheckTipChordFirst_SameSnapshotSameHints` (Core) | `8b337858` | `FAIL ... NotImplementedException` (stub engine) | `1cbe6a72` |
| `GuidedNextActions_Freshness_StaleRefresh_FreshTakeoff_NoRunFirstAnalysis_SharpTipDoWithAi` (Core) | `8b337858` | `FAIL ... NotImplementedException` | `1cbe6a72` |
| `GuidedNextActions_SnapshotOfBaseline_SpecLiterals_Lab01Clean_OneTooltipPerHint` (Core) | `8b337858` | `FAIL ... NotImplementedException` | `1cbe6a72` |
| `GuidedService_ReceiptGate_V2LockedZeroRequests_V3OneRequest_CadEditPreviewDiffRowsAndPhysics` (Analysis) | `8b337858` | `FAIL ... NotImplementedException` (stub service) | `1cbe6a72` |
| `GuidedService_AskWithLiveContext_ContextInPayload_GroundedShown_UngroundedWithheld` (Analysis) | `8b337858` | `FAIL ... NotImplementedException` | `1cbe6a72` |
| `GuidedService_Fr038Loop_GoalCandidateCadEditReanalysisExplainOptimizeSeed_FiveRequestsInOrder` (Analysis) | `8b337858` | `FAIL ... NotImplementedException` | `1cbe6a72` |
| `GuidedService_TimeoutAndRateLimit_TypedStates_RetryAfter_NoReceiptMinted` (Analysis) | `8b337858` | `FAIL ... NotImplementedException` | `1cbe6a72` |
| `GuidedReview_M3_SecantStepPastBound_Damped_ReachesRoot_InfeasibleTargetOffersRepair` (Core) | `a1e12c05` | `FAIL ContractError: planted bound` (the secant step to 1.70 escapes) | `8ef9c9bc` |
| `GuidedReview_M5_ChordScaleOnSweptFoil_QuarterChordSweepDiffRow_TanScalesWithChord` (Core) | `a1e12c05` | `FAIL ... Sequence contains no matching element` (no sweep row) | `8ef9c9bc` |
| `GuidedReview_m1_RoundTipCornerChordUnderMinimum_TypedReasonNotBareCode` (Core) | mutant at `a1e12c05` | `Expected Tip chord can't go below 5 mm ...; actual DSL-TIP-CHORD-MIN` | green on the real code at `a1e12c05` |

The M3 check found two further gaps while it was being pinned (observed, then fixed in `8ef9c9bc`):

- HoldSpan AR 18 on the tight corner offered "Use 34.7 mm", but that repair did not plan (M4 dropped it while the message still
  named it). The repair became a bounded fixed point (34.6 mm at `8ef9c9bc`), then the bisection of re-review finding 4: 35.0 mm.
- HoldArea AR 3 and 5 refused with the bare text `DSL-TIP-CORNER-BOUNDS` and no repair: the span patch alone broke the corner inside
  the area estimate. The first guess now falls back to S ∝ b·c (k = b0 / b); the refusal offers "Use 34.5 mm" at AR 5.

## Literals (H2)

Committed literals, with an invariant that does not use the code under test beside each:

- Baseline snapshot (GAI-04a, GAI-05a): `r4|4.3|radius|12.0|8.0|900.0|1079.1|7.51|120.0|98.79|5.00`; AR = b²/S; the hash is the
  parser's; the minimum is `TipChord.MinimumMeters`.
- Ranked hints: stale + flat edge 7.1 mm gives `verify-tip-chord`, then `stale-analysis-refresh`; fresh without takeoff gives
  `check-takeoff-speed`; no run gives `run-vlm-sweep`; sharp corners give `tip-round-flat` with "Make the tip rounder".
- GAI-04a through the service: `Area 1079.1->1077.0`, `Aspect ratio 7.51->7.52`, `Tip chord (flat edge) 98.8->83.9`,
  `Leading tip corner 12.0->24.0 Stated`; one request with a v3 receipt, zero with a v2 receipt.
- M3 repairs on the tight corner: `HoldSpan:35.0|HoldArea:34.5|HoldRootChord:28.1`; each repair plans, and 0.1 mm more does not.
- M5: `7.00 -> 5.50 deg` for AR 9 on the GAI-07 swept foil; tan(after) = k·tan(before); 7.00° = atan(55.27 mm / 450 mm) by hand.

## Mutants

Run by `mutant.sh` shape (apply with sed, build, run the filtered checks, restore with a copy).

| mutant | result | killing check |
|---|---|---|
| next actions ignore freshness: always fresh | killed | 3 checks, e.g. `Expected 1:stale-analysis-refresh ...; actual 1:check-takeoff-speed ...` |
| next actions ignore freshness: always stale | killed | 2 checks, e.g. `Expected 1:check-takeoff-speed ...; actual 1:stale-analysis-refresh ...` |
| tip minimum reads `WingEstimates.Chord(definition, 1)` (track D's survivor, m1) | killed | `GuidedReview_m1_*`: `actual DSL-TIP-CHORD-MIN` |

## H6: authored replies never mint a receipt

Every pinned reply in `GuidedServiceTests` is `LoopbackReply.Origin == "authored"` (the field added to the shared loopback). Each
service check ends by reading the settings: exactly the one seeded receipt is there. `GuidedReceiptGate` only reads receipts.

## Geometry re-review (computational-geometry-expert, Adversary)

Re-review of `a1e12c05..8ef9c9bc`: **PASS-WITH-CONDITIONS**. The narrow hard veto was not triggered: the sweep row is derived
from the stored rails and is never stored, no conversion is involved, and no continuity claim is made. M5 and m1 are closed.
`QuarterChordSweepDeg` is verified against clamped knots (FoilSource.cs:1833) and by hand: 0.75·tan 6.5° + 0.25·tan 8.5° gives
7.0017°. The conditions for PASS were finding 1 (an undamped first guess) and finding 2 (a sticky bound flag). Both are fixed red
first, in the rows below. Finding 4 (the offer was safe but not the largest) is also fixed, through the reviewer's oracle.

| finding | red | green |
|---|---|---|
| 1 [Major]: a first guess past the bound refuses a reachable target | `c9657e27` `FAIL ContractError: planted bound` (root 1.4, guess 1.5, bound 1.45, anchor 1.0) | `9b86ae49` (halved toward the anchor) |
| 2 [Minor]: the bound flag never reset | no separate red check; the fix is a per-step flag | `9b86ae49` |
| 4 [Minor]: the offer was not the largest | oracle "0.1 mm more does not plan" failed on HoldSpan (34.7 was offered; 34.8 also plans) | `9b86ae49` (bisect to 0.1 mm) |

The fix for finding 4 also re-pins track D's `GuidedHeld` AR literal from 28.0 to 28.1 mm, and the spec's §A3 refusal text with
it. The span (28.2) and sweep (30.4) offers are unchanged.

The open follow-ups are reviewer findings 3, 5 and the nit:

- Finding 3: an infeasible target whose first guess fits gets no repair offer. The repair would be taken from the last step past
  the bound. Under span-held policies this cannot happen while chords shrink.
- Finding 5: the corner verb's own text, "Largest that fits", is not rewritten when the repair loop tightens its limit.
- Nit: the sweep row is the secant sweep from root to tip.

## Residual risk

- `AssistantEvalSuite.CheckModelEligibility` (track F's file) still matches `EvalThresholdsVersion == "2.0"`, so a v3 receipt does not
  yet unlock the v2 proposal features. The guided gate does not depend on it. Seam request `req-01M9CNMKPKXYJF2375XD1PXFHX` to
  track F.
- The physics preview is the host's probe (`GuidedPhysicsProbe`); the service runs no solver. With no probe the preview says "Not
  evaluated", and a re-analysis without a probe is not fresh.
