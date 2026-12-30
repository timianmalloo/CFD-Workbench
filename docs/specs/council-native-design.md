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

## Round r4: from a draft to a wing

**Status** — Proposed under [Ruling 412 D3 and D4 and Ruling 413 D7](../notes/rulings.html). This part completes N5 to N8 and N2. The [design](../design/council-native-design.html) holds the surfaces and checks, the [architecture](../architecture/council-native-design.html) the authority of each step.

**Scenario** — A designer asks for a tapered wing with a rounded tip in their own words. The council returns drafts in full FoilDSL. Workbench measures each draft at the speeds, load, depth and water of the request. Another model reviews the exact draft. The designer sees what would change, promotes one draft, and can take it back with one Undo. The review opens again after a restart.

**Not in this round** — A live model call, a key, a solve, a new recipe, a change of the recipe workflow, a repair loop after the review, a pick by Workbench or by a model, and a comparison score between drafts.

| ID | Required behavior | Falsifier |
|---|---|---|
| L1 | Each draft with certified geometry is measured by the function that measures recipe wings, at every speed of the brief, with its load, depth and water. | A second formula for drag, trim or cavitation. A row that stays the same when the water, depth, load or a speed changes. |
| L2 | The measured bytes are the submitted bytes. | The digest of the measured source differs from the digest of the draft. |
| L3 | Workbench reads the stated limits from the approved text, shows them before the request is sent, and judges only those. | A limit that Workbench derived itself blocks a draft. A stated limit that was read is missing from the consent card or the result. |
| L4 | "Less than", "under", "below" and "above" leave out the limit itself. "At most", "no more than", "at least" and "between" include it. "Around" is shown beside the measured value and does not block. | A corner chord of exactly 20 % passes "less than 20 %". |
| L5 | The corner chord and the flat tip edge are two values, each by its own name. Both must meet a tip limit. | Rounding makes the flat edge short enough and hides a corner chord that is too long. |
| L6 | "Rounded at the leading edge" needs a leading radius that is followed by the upper and the lower placed surface. The trailing corner is optional when the text says so. | A cap alone, a trailing corner alone or one surface alone passes. |
| L7 | A value that was not computed reads "Not assessed". It never reads zero and never passes. | A refused trim shows a drag. A missing cavitation margin passes. |
| L8 | A review names one draft and one verdict. Workbench records which exact bytes the reviewer received. The author of a draft, the authors of the drafts it builds on, and a seat with the same surface cannot review it. | A self-review counts. A review of the first draft counts for its successor. A review counts although the source was withheld from the reviewer. |
| L9 | One function says whether a draft can be promoted, and why not. The card, the preview, the promotion, the CLI and a reopened review show its reasons. | Two surfaces give different reasons for the same draft. A number in a model's answer changes the result. |
| L10 | The preview shows the change from the open wing. The promotion is a separate act of the person. It commits the previewed bytes as one revision. | A run, a consent or a preview changes the wing. Undo does not restore the earlier bytes. |
| L11 | If the open wing changed after the preview, the promotion refuses and offers a new preview. | The edits made meanwhile are replaced without a new preview. |
| L12 | A finished review is stored in the project and opens after a restart. Its numbers are shown as recorded. Promotion needs a new local check. | A changed number in the file makes a draft promotable. A damaged review stops the project from opening. |
| L13 | The consent card shows the original text beside the redacted text when they differ. The CLI preview prints the approved text. A restored session keeps the text as it was written. | A person approves text that they could not compare. |

### What the designer sees

1. **Before sending** — Under the approved text: "Workbench will check" with one line for each stated limit, then the speeds, load, depth and water, each marked "stated" or "assumed". Under them: "Everything else in your request is for you and the models to judge." A designer who misses a limit can reword the request before anything is sent.
2. **While it runs** — After each round that brought drafts: "Checking 3 drafts at 10, 15 and 20 kn." Stop works during the check.
3. **At the end** — One card for each draft, newest first within its chain ("Builds on idea-1"). Each card has, in this order: whether it can be promoted, the reasons if not, the limits with asked and measured values, the values at each speed, the reviews with the name of each model, the model's own words, the source. A claim of a model stays in its quotation.
4. **Preview change** — The outline and the front view of both wings to one scale, the table of what changes, the values of both wings at the operating points of the request, and each objection of a reviewer. Then **Promote**.
5. **After** — The receipt names the revision and offers Undo. With no wing open, the promotion opens a new wing. There is then no earlier revision to undo to, and the preview says so.

**States** — No draft, draft refused by geometry, measured but not reviewed, cannot be promoted, can be promoted, recorded (needs a new check), stopped, damaged review, open wing changed. Each has its own words. Colour is never the only sign.

**What the check does not cover** — Workbench says on each card: "Not assessed: strength and stiffness, ventilation and the free surface, stall and take-off, stability of the whole foil, and the detailed flow around the tip corner. This is a low-order screen, not a 3D solve."
