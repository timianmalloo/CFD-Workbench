---
id: spec-council-native-design
title: "Give the council the designer’s words"
type: spec
status: draft
owner: "@timianmalloo"
tags: [council, foildsl, evidence, intent]
links:
  - { to: proposal-council-designer-intent, rel: refines }
  - { to: spec-multi-model-rigor-council, rel: refines }
  - { to: proof-council-intent-rev4, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  The designer controls the brief. Models can propose any supported source. Workbench owns eligibility, evidence and actions.
review-suggested: []
---

# Give the council the designer’s words

**Decision basis** — [Ruling 412 D2–D4](../notes/rulings.html) and [the Maui replay](../proof/council-intent-rev4/README.html). The human approved the direction. Implementation and independent technical acceptance are separate. This delta takes precedence for source-mode councils once accepted. It leaves historical reports readable.

## Functional requirements

**Across every AI interaction**, keep the user's complete approved turn and let the model explain, hypothesize, dissent and propose a better approach. Constrain a response only where the application needs an unambiguous handoff, a safety check or authorization. Apply that rule when evolving existing features. The first delivery is the wing council. A designer should never have to guess an application property name.

| ID | Required behavior | Falsifier |
|---|---|---|
| N1 | Send the same approved text in a native user part to every participating model at each stage. Preserve order, punctuation, spaces, repetitions, Unicode and line endings. Place optional interpretations, precedents and peer material in a separate quoted part. | Decode HTTP bodies from each adapter. A changed character, a second copy in the shared packet, or an extracted substitute fails. |
| N2 | Preview original and redacted text locally, recipients, origin, model, disclosure, stage contracts, budgets and what later requests add. Preserve blinding and credential, path and host scrubbing. Reconfirm a changed batch. If the service cannot carry a turn, identify the refusal. Never silently shorten it. | Change the packet, stage or seat after consent. Expect zero transmissions under the altered authority. |
| N3 | Invite a free answer including novel quantities. A design proposal supplies complete, self-contained, supported FoilDSL. No reduction to catalog triples, enum families or generated stations. Permit discussion without a design. | A supported non-preset or leading-only corner is refused merely for its shape. |
| N4 | Validate the envelope independently of source. Reject duplicates, swaps, stale stage, invalid encoding and authority fields. Keep a safely framed answer when source fails. Preserve the original draft for inspection without execution. | A failed draft becomes a recipe or an accepted revision. |
| N5 | Workbench checks the exact UTF-8 source, identities, grammar and geometry. For Maui report the root, virtual corner and remaining flat tip edge. Both tip ratios must be strictly below 20%. For a named leading corner the trailing corner is optional. Outline rounding must project onto the upper and lower surfaces. | Equality, cap alone, or only one surface passes. When the brief just asks for a rounded tip, check both outline corners. |
| N6 | Keep model claims attributed, even when disputed. Only local evidence for this source, baseline, setup, evaluator and point establishes a result. Keep unsupported checks unassessed. A missing independent review stays missing. | A predicted 8% improvement changes a score, becomes a measurement, or clears a veto. |
| N7 | Retain independent blind challenge, quorum, one consented retry limit, cancellation, per-seat eligibility, daily quotas and audit. Keep the original and each successor. Never inherit checks. A missing required check prevents a pick and promotion. | The coordinator approves its own design or design consent triggers an edit, tool or solve. |
| N8 | Provide inspectable source, shape and change preview before an eligible revision may be applied as one undoable edit. A solve requires separate permission. Preserve evidence and authorship on reload. | A stored value changes a verdict without local revalidation or applies without confirmation. |

### Contract amendment to A9

A9.1 retains existing batch limits and disclosure. The packet is a shared consent view. It contains the approved user text exactly once, extracted for the native request. A9.2 permits a **source proposal** in the T3 handoff. It carries free commentary and optional declarative FoilDSL, with no executable action. Older WingStrategy contracts retain their former meaning. A9.3's numeric grounding rule applies to authoritative evidence. It cannot be used to suppress attributed claims. Privacy, labelling, endpoint and execution gates stand.

## UX and information architecture

**Archetype signature** — Studio workspace, serial drafting and consent, parallel comparison, explicit serial application. A designer writes normally. An expert can inspect exact source and provenance without leaving the report. Use the existing composer and roster. Show the approved turn above the collapsible packet and describe the return contract. Cancel returns to the unmodified design.

1. **Before send** show any redaction, each recipient and the full next action. Keep local mode available. A changed roster needs a fresh preview.
2. **During review** retain seat progress, cancellations, refusals and the call ceiling. Keep the submitted wording visible. A lost seat cannot acquire a review credit.
3. **At completion** show each original answer, its source if supplied, local measurements and remaining unknowns. Distinguish commentary alone, invalid draft, locally checked draft and eligible candidate. Show the designer's request beside the result. Offer further changes as a new turn referencing the draft, with a new preview.
4. **Before application** compare the exact source and geometry to the current revision. Keep earlier revisions available. If a required result is absent, explain the block and withhold the action.

## UI and acceptance

Use Studio typography, selectable wrapping text, existing status and warning brushes, keyboard focus, plain-language labels and units. Never use color alone. Label the two sections **Model answer** and **Workbench assessment** in Studio and CLI. Keep measured values separate from quoted prose. A draft-only run ends with the assessment gap, with no invented recommendation. Test narrow and wide, long unbroken source, both themes, unavailable, partial, cancelled, invalid and loaded states. Keep normal rendering free of network or solver work.

**Release evidence** requires the canonical prompt through Studio on main, a new non-preset design, fake provider bodies, planted faults, tamper, cancellation and history checks, confirmation and undo, rendered Studio evidence and a fresh cross-model review. A passing geometry fixture alone leaves release open.
