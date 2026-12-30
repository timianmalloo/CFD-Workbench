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

**Status** — Proposed, second text, after nine reads of `ca782c13`. Under [Ruling 412 D3 and D4, Ruling 413 D7 and Ruling 417](../notes/rulings.html). The [design](../design/council-native-design.html) holds the surfaces and checks, the [architecture](../architecture/council-native-design.html) the authority of each step.

**Scenario** — A designer asks for a tapered wing with a rounded tip in their own words. The council returns drafts in full FoilDSL. Workbench measures each draft at every speed that the designer typed, with the load, depth and water of the request. Another model reviews the exact draft. The designer sees what would change, promotes one draft, and can take it back with one Undo. The review opens again after a restart.

**Decided by the human** (December 30, on a wing whose drag at 20 kn is not known): "yes allow promoting it if the missing drag is clearly stated". The conditions told with the question were that lift and cavitation pass at every speed.

**Not in this round** — A live model call, a key, a solve, a new recipe, a change of the recipe workflow, a pick by Workbench or by a model, and a score that ranks drafts.

| ID | Required behavior | Falsifier |
|---|---|---|
| L1 | Each draft with certified geometry is measured by the functions that measure wings today, with the load, depth and water of the request. | A second formula for drag, trim or cavitation. A row that stays the same when the water, depth, load or a speed changes. |
| L2 | The measured bytes are the submitted bytes. | The digest of the measured source differs from the digest of the draft. |
| L3 | Workbench reads the stated limits from the approved text, shows them before sending, and judges only those. The numbers of the request that it will not check are listed too. | A limit that Workbench derived itself blocks a draft. A stated number is in neither list. |
| L4 | "Less than", "under", "below" and "above" leave out the limit. "At most", "no more than", "at least" and "between" include it. "Around" is shown and does not block. The comparison uses the value as it is shown. | A corner chord that reads 20.0000 % passes "less than 20 %". |
| L5 | The tip chord before rounding and the straight part of the tip edge are two values, each by its name. Both must meet a tip limit. | Rounding makes the straight part short enough and hides a tip chord that is too long. |
| L6 | "Rounded at the leading edge" needs a leading radius of 0.01 mm or more, or the radius that the person states, a smooth join at both ends, and an upper and a lower surface that follow the outline. The trailing corner is optional when the text says so. The consent card says that any radius from 0.01 mm counts and that a stated radius asks for more. | A cap alone, a trailing corner alone, one surface alone, or a kink at a join passes. |
| L7 | A value that was not computed reads "not assessed", with its cause. It never reads zero, blank or a dash, and never passes. | A refused trim shows a drag. A missing cavitation margin passes. |
| L8 | A review counts only for the exact bytes that the reviewer received, and only from a model that is not an author. Every model whose draft was sent to the writer of a draft counts as its author. | A self-review counts. A review counts for changed bytes. A model reviews a draft that was written with its own draft in view. |
| L9 | One function says whether a draft can be promoted, and why not. Every surface shows its reasons. | Two surfaces give different reasons. A number in a model's answer changes the result. |
| L10 | The preview shows the change from the open wing. The promotion is a separate act of the person. It commits the previewed bytes as one revision. | A run, a consent or a preview changes the wing. Undo does not restore the earlier bytes. |
| L11 | If the open wing changed after the preview, the promotion refuses and offers a new preview. | The edits made meanwhile are replaced without a new preview. |
| L12 | A finished review is stored in the project and opens after a restart. Its numbers are shown as saved. It counts for a promotion only on the computer that received it, after a new measurement. A damaged review never stops the project from opening. | A changed number in the file makes a draft promotable. A damaged row locks the project. |
| L13 | The consent card shows the original text beside the redacted text when they differ. The CLI preview prints the approved text. A restored session keeps the text as it was written. | A person approves text that they could not compare. |
| L14 | The run measures every speed that the person typed, as typed. Workbench does not move, drop or replace one. A speed that Workbench adds reads "added by Workbench". | The run holds 16 kn where 20 kn was typed. A typed speed has no row. An added speed reads "stated". |
| L15 | A missing drag is excused only when every strip without drag is above the upper Reynolds limit of the drag data, and at least two measured speeds have a drag, one of them stated. It is then stated in one sentence at each place of the list below. | A strip under the range or outside its angles passes. A place shows "can be promoted" with no word on the drag. |
| L16 | At every speed the wing stays inside the limits of the method: 10° from zero lift, a local lift coefficient of 1.0, a sweep of 30°. | A strip outside a limit, or a limit that could not be read, passes. |
| L17 | When no draft can be promoted, the top line says so, names the reason that most drafts share, and gives one next act. | The person must open each draft to learn why nothing can be promoted. |
| L18 | A person can save a copy of the project without its reviews and can remove one review. | The only way to be rid of a review is an edit of the file. |

### The flow

1. **Compose** — the request in the person's own words.
2. **Consent** — original and redacted text; "Workbench will check"; "Workbench will not check"; each speed; the load; who receives what; "This review is saved in the project file, with your text, the answers and the names of the services."
3. **Round 1, drafts** — each model answers alone. Workbench checks each draft.
4. **Round 2, improve** — each model improves its own draft with the measured values before it. With three or four models it also gets one draft of a peer. Workbench checks again.
5. **Round 3, review** — each model reviews every draft that it did not write and that was not written with its own draft in view.
6. **Round 4, summary** — the coordinating model sums up. It picks nothing.
7. **Result** — top line, comparison table, one card for each draft.
8. **Preview change**, then **Promote**, then the receipt with **Undo**.

Stop works in steps 3 to 6 and keeps what is finished.

```mermaid
flowchart TD
  A[Compose] --> B[Consent]
  B -->|Not now| A
  B -->|text, seat or model changed| B
  B -->|Send| C[Round 1: drafts, then local check]
  C -->|no valid answer, or fewer than two models left| X[Failed: read what came, promote nothing]
  C --> E[Round 2: improve, then local check]
  E --> F[Round 3: review]
  F --> G[Round 4: summary]
  C & E & F & G -->|Stop| Y[Stopped: read what came, promote nothing]
  E & F & G -->|a model is lost, two or more left| H
  G --> H[Result]
  H -->|no draft can be promoted| N[Reason that most share, one next act] --> A
  H -->|a draft can be promoted| P[Preview change]
  P -->|the open wing was edited| P
  P -->|the request changed, or a second run started| H
  P -->|Close| H
  P -->|Promote| R[Receipt]
  R -->|Undo| H
```

After the loss of a model the result says "incomplete" and names it. Drafts with their own counted review go on.

### A second run

- **Active review.** The one review whose card the person opened last in this session. The end of a run opens its card. At most one is active, and the others stay readable. After a restart none is active until the person opens one.
- **Start with a preview open.** The preview closes and changes nothing: "A new review has started. Open the review of 14:05 to preview its draft again." While a run is under way, no draft can be promoted. A run that is only waiting for consent closes nothing.
- **Names.** Each draft is shown with its review: "Review of 14:05, draft 3". Two reviews of the same minute show seconds. An older day shows its date. The numbers are never joined into one list.
- **An earlier review.** Its draft can still be promoted when the request is the same. If not, it reads "This review answers an earlier request."
- **After a restart** a turn opens the review of its own run, never the latest one.

### What each speed shows, before sending and on every card and preview

| Speed | Words for the test prompt, on the consent card. A card and a preview say "checked" |
|---|---|
| 10 kn | From your words "10kts to 20kts". Lift: will be checked. Cavitation: will be checked. Drag: will be checked. |
| 15 kn | Added by Workbench, the middle of your range. Lift: will be checked. Cavitation: will be checked. Drag: will be checked. |
| 20 kn | From your words "10kts to 20kts". Lift: will be checked. Cavitation: will be checked. Drag: will not be checked above 16.9 kn for a 115 mm root in 22 °C water. |
| wind | "15kts to 25kts": wind. Not used as a foil speed. |

The load line reads "90 kg rider + 8 kg gear, all carried by the front wing". A typed speed that cannot be measured reads "Not checked at all", with its cause. One typed speed is not enough: the card asks for a second one before anything is sent.

### The missing drag

One sentence, one copy id:

> Drag at 20 kn: not assessed. For this root in this water our drag data is checked up to 16.9 kn. Lift and the cavitation screen were computed.

Under it, once on each card and preview:

> You do not know from this whether you have the power to reach 20 kn, or how efficient the wing is there.

The detail line keeps the words of the hydrodynamics lens: "Re 1.18 million is above 1.0 million, the top of the checked range."

It stands on the consent card, in the top line, in the 20 kn row of each card, in the preview for both wings, on the button, in the receipt, in the decision history, in a reopened review and in `wing explain`. It is never a tooltip or a closed row. No text says that a wing "passes at 20 kn". In the preview the change reads "Drag cannot be compared at 20 kn. Lift and cavitation were checked for both wings." The consent card uses the future tense: "will be checked".

After the promotion, the wing's own readout shows a drag at another speed and angle. It names both, and shows no total when a strip has no drag (row AB-08, another round). Until that has joined, this readout does not stand beside a card or a preview.

### States and their words

| State | Top line or row |
|---|---|
| can be promoted, all drag known | Can be promoted. |
| can be promoted, drag missing | Can be promoted without drag at 20 kn. Drag was checked at 10 and 15 kn only. |
| no draft can be promoted | None of the 5 drafts can be promoted. 4 of them: tip chord is not under 20 % of the root. Next: **Ask again with this result**. |
| no draft can be promoted, and no draft can change the reason | None of the 5 drafts can be promoted. Every speed that you typed is above the speeds our drag data covers (16.9 kn for a 115 mm root in 22 °C water). Another draft of this size does not change that. Next: **Add a speed below 16.9 kn**. |
| the same, for a cause in Workbench | None of the 5 drafts can be promoted. Workbench cannot measure `<cause>`. This is a limit of Workbench, not a fault of the drafts. Next: **Read the drafts**. |
| a new run started | A new review has started. Open the review of 14:05 to preview its draft again. |
| reviewed with an objection | Reviewed by `<model>`, which wrote no draft that this author received. 1 objection: `<reason in full>` |
| reviewed, no objection | Reviewed by `<model>`, … It raised no objection. This is an opinion, not a check. |
| incomplete review, this draft was reviewed | Can be promoted. The review is incomplete: `<model>` did not answer in the last round. |
| no counted review | No other model was left to review this draft. / The reviewer did not receive the exact text. |
| geometry refused | Workbench could not build this wing: `<cause>`. |
| rounding not measured | Rounding not assessed. Only a corner radius is measured. |
| checking | Checking 3 drafts at 10, 15 and 20 kn. |
| preview | Measuring both wings. |
| open wing changed | Your wing changed after this preview. Preview again. |
| request changed | This review answers an earlier request. |
| reopened | Saved review from `<date>`. Its values are shown as saved. |
| saved by another version | Measured by an earlier version of Workbench. |
| review from another computer | Saved in this file, not received here. |
| damaged review | This review cannot be read. The project is not affected. |
| not saved | This review was too large to save. It stays open until you close the project. |
| stopped, incomplete, failed | the words of the present review states |
| promoted | Now revision 4, without drag at 20 kn. **Undo** restores revision 3. |
| promoted, no wing was open | Opened as a new wing. There is no earlier revision to undo to. |

"Corner chord", "certified", "checked range" and "recorded" are not used alone on screen. They read "tip chord before rounding", "Workbench could build this wing", "speeds our drag data covers" and "saved". A detail line may hold the exact term.

**Comparison** — One table, one row for each draft, in the order in which the drafts arrived: can it be promoted, span, area, aspect ratio, both tip values, radius, drag at each speed, least cavitation margin, review. No score, no order by quality, no marked winner. An improved draft names the draft it improves.

**Button** — "Promote", "Promote without drag at 20 kn", "Promote with 1 objection", or "Promote without drag at 20 kn, with 1 objection". From an incomplete review it adds "from an incomplete review", and the missing models and rounds stand above it. The accessible name is the same. The reasons of the objections stand in full above it.

**What the check does not cover**, on each card and preview:

> Wing only, deep water, not corrected for the free surface. Cavitation: a sheet screen at sampled sections, not a prediction of inception. Tip-vortex cavitation, the effect of the rounding on the flow, stall and take-off, ventilation, strength and stiffness, and the stability of the whole foil are not assessed. The trailing edge of this draft measures `<value>` at its thinnest sampled place, `<station>`. The drag of a thick edge is not modelled.
