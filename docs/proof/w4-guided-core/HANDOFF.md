---
id: proof-w4-guided-core-handoff
title: "W4 track D handoff: what is left after items 1-7"
type: proof-pack
summary: "Track D stopped at its call budget with items 1-7 committed; the next-action engine, the guided service and the open geometry-review findings are left, each with its first red check."
status: active
owner: "@track-d-guided-core"
phase: implementation
tags: [w4, guided-assistant, handoff]
links:
  - { to: proof-w4-guided-core, rel: depends-on }
---

# W4 track D handoff

Track D stopped at its call budget (110 calls after the step-0 join). Items 1-7 of the D row are committed on
`feat/w4-guided-core`; the ledger, the mutants and the geometry review are in `README.md` beside this note.

## Not done

1. **Next-action engine** (Core, Tier 0, 0 tokens): `GuideContextSnapshot` → ranked `NextActionHint[]` (GAI-01b, F3).
   The contracts exist (`GuidedAssistantContracts.cs`, step 0). First red check: a snapshot with stale analysis and a
   flat tip edge near the minimum ranks "Check tip chord" first; the same snapshot twice gives identical hints.
2. **`GuidedAssistantService`** (`src/CfdWorkbench.Analysis/Assistant/GuidedAssistantService.cs`), which track E needs:
   receipt gate (`AssistantEvalThresholds.Unlocks(kind, Guided)`), one request through the configured endpoint, validation
   by `AssistantValidators`, then `GuidedAssistantCompiler.Preview`. First red check: on the shared `LoopbackServer`, a v2
   receipt makes zero requests for a guided edit; a v3 receipt makes exactly one and returns the preview's literals.
3. **Geometry review, open findings** (README "Geometry review"): M3 (damp the secant step instead of falling back to the
   first guess), M5 (show the quarter-chord sweep change of a chord scale as a diff row, or scale about each station's
   quarter chord), m1 (kill the `Chord(def, 1)` mutant with a Round-tip refusal-text check), m2 (`Preview` on a base whose
   stored corners do not fit should refuse, not throw), n1 (record target, achieved value and residual in the op detail).
4. **Desktop checks** named `GuidedDesktop_GAI*` in the spec's story→check table are marked `pending E`. Removing a mark
   makes `tools/check-guided-spec-ids.py` require the check to exist.

## Measured at stop

See the track report: Core, Analysis and Cli counts and SKIPs, with logs kept outside the tree.
