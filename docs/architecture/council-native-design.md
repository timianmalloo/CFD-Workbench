---
id: architecture-council-native-design
title: "Architecture amendment to ADR-0020 for designer-led councils"
type: architecture
status: proposed
owner: "@timianmalloo"
tags: [council, privacy, evidence, foildsl]
links:
  - { to: spec-council-native-design, rel: implements }
  - { to: adr-0020-compute-mediated-multi-model-rigor-council, rel: refines }
  - { to: architecture-multi-model-rigor-council, rel: refines }
  - { to: adr-foildsl-authority, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-29"
summary: >-
  Separate native turns and untrusted drafts from Workbench evidence, eligibility and application. Independent technical review remains required.
review-suggested: []
---

# Who controls a design

**Proposed amendment to ADR-0020 under Ruling 412.** Permit implementation and offline verification. Preserve the accepted contract for historical recipe runs. The new mode may receive source at the proposal boundary. Only the human may transfer a locally eligible revision to authoring. A model cannot publish a measurement or grant a permission. No recipe expansion is needed.

| Bounded context | Authority and invariant | Outgoing reference |
|---|---|---|
| Authoring | The designer owns intent, base revision, inspection, apply and undo. Never mutate on receipt. | Approved turn and explicitly included context |
| Consent | Workbench owns recipients, budget, packet and template identity. One accepted batch is spent once. | Immutable dispatch scope |
| Council | The AI experience coordinates stages, blind attribution, attempts, availability and responses. Delegates cannot broaden scope. | Immutable answer and optional source for a seat and stage |
| Evaluation | Workbench alone assesses exact source. New geometry or conditions require new receipts. A measurement only answers the question tested. | Source digest, geometry identity, setup, method and findings |
| Decision | Workbench enforces independence, thresholds, conflict rules and outstanding vetoes. The human chooses among eligible actions. | Reviewed revision or an explicit reason to withhold |

## Record before projection

One run is one consent-bound aggregate. Freeze seat, endpoint, model, evaluator and template versions as historical dimensions. Each attempt is one request fact. Requests and tokens add across disjoint attempts. Wall times overlap and never sum to elapsed time. A response fact represents one accepted envelope per stage and seat. A local assessment belongs to one immutable source revision. A review concerns one reviewer and the exact submitted evidence, never a different revision. Digest, status, ratios, radii and findings are non-additive. Compute ratios and eligibility from their inputs. Never count a model's prose as an observation. Missing cost is unrecorded.

Extend the existing versioned fact stream with a separate identity for source mode. Store attributable plain text and exact source as inert data. Never populate a legacy promotion row with guessed recipe fields. Old records have no source-mode facts. No backfill. Check UTF-8 identity on reload and recompute any trusted geometry from the verified source before use. An unsigned report is a history view, never fresh authority. Reject incompatible, oversized or malformed archives without dropping a prior good record. Preserve original and successor as separate facts.

## Authority at each boundary

1. Freeze the sanitized turn in the existing consent packet. Extract it losslessly into its own user part. Send the rest as isolated untrusted data. Version all four templates and bind the exact stage, packet and scoped challenge. Retain request credits, audit hashes and cancellation checks at dispatch.
2. Use a small closed envelope around open content. The response can include any proposal the local language understands. A provider schema is a formatting aid. Local validation is mandatory. Never parse actions from narrative. Do not feed peer material into the system role.
3. Assess the exact bytes with the existing parser and geometry evaluator. Never run recipe fitting, goal-seeking or automatic repair on submitted bytes. Preserve failed or unsupported drafts without granting execution. A capability gap is a visible finding.
4. Route blind peer review separately from local evidence. Exclude the author and equivalent sources from independent review. A coordinator summary cannot invent a vote. Until measurement coverage and independent review are sufficient, return an inspectable report with no pick. Recheck identity at every transition to authoring.

## Choices and consequences

Adding fields for every corner would still exclude the next grammar feature. Accepting opaque prose as commands would cede the authority to act. Reusing existing transport, safety, parser and history boundaries keeps the variation inside the model's answer and the artifact it proposes. New model features may improve answers without extending the request schema.

**Failure analysis** — Treat every source, model string and stored report as hostile input. Isolate peer prompt injection, withhold ambiguous envelopes, reject stale authority, scrub sensitive data, and escape output per surface. If a source cannot be shared losslessly, withhold that transfer and mark review incomplete. Check parser limits before expensive work. Cancellation prevents admission to later stages. Never hide a disagreement with local results. No stored key, private transcript, solver access or additional external service is needed.

**Acceptance** — Ruling 412 D2 requires a fresh model to reproduce decisive failures and planted faults. Record challenged criterion, revision, evidence and independent disposition. A missing or disputed result blocks activation. Leave ADR-0020's accepted text in place until that review and the existing decision procedure complete.

## Round r4: authority from a draft to a wing

**Proposed under Ruling 412 D3 and D4 and Ruling 413 D7.** This part adds no service, no store outside the project and no new kind of commit. It connects four things that exist: the goal-seek evaluator, the report facts, the project file and `AuthoringSession.CommitAssistantEdit`.

### Grain and identity

| Fact | One row is exactly one | Bound to | Stale when |
|---|---|---|---|
| Setup | council run | the approved text and the brief request, whose compiled digest must equal `BriefBlake3` of the report | never. It is the question that was asked |
| Draft (`model-answer`) | accepted answer of one seat in one stage | the BLAKE3 of the exact UTF-8 source, its draft id, the draft ids it builds on | never. A changed byte is another draft |
| Evaluation | draft and evaluator version, for one setup | source digest, surface hash, setup, evaluator version | another source, setup or evaluator version |
| Review | reviewer seat and draft | the digest of the bytes that this reviewer received | never carried to a successor |
| Stored report | sealed council run | the BLAKE3 of the report bytes | never. It is history |
| Promotion (existing decision row) | promotion by the person | accepted id, surface hash, run id and draft id | not applicable |

The evaluator version names the method, its settings hash and a constant for the rules around it. A golden check fails when a number moves and the constant does not.

Eligibility and the state of a limit are derived at each read and never stored. Ratios, margins and radii are non-additive. No total or score over drafts exists.

### Who decides what

1. **Measurement** — `MultiFidelityGoalSeeker` alone trims, computes drag and screens cavitation. It gets one new entry that evaluates one source with no search variables. `CouncilComputeBarrier` alone turns values into rows and says which row blocks.
2. **Limits** — One reader in Core takes the stated limits from the approved text. It does not use `WingDesignBrief.MaxSpanM` or `EstimatedTaper`: the compiled brief holds derived and default values there, and a derived value is not a wish of the person.
3. **Independence** — Workbench decides who may review, from recorded authorship. The authors of a draft are its seat and all seats up its declared chain. A review by an author, by a seat that submitted the same source or surface, or by a seat that did not receive the source is not counted.
4. **Eligibility** — One pure function over the stored facts and one evaluation. A model can add an objection. It cannot add or remove a reason.
5. **Promotion** — The person. `AuthoringSession` alone commits, over the revision that the preview named.
6. **History** — The project file. A stored evaluation is shown and is never used as authority.

### Why the report keeps no candidate rows

`VerifySourceReview` requires that a source report has no candidate rows and no pick (`WingCouncilModels.cs`). This stays. The promotion reads the draft from its answer fact. So the source bytes have one place, an earlier build cannot promote a draft through its recipe path, and the reader of an earlier build still opens the exported report and ignores the new fact kinds.

### Storage and the earlier build

A sealed report becomes one row of a new optional member `studio.councils` in the project: run id, turn id, digest, and the report bytes in base64 chunks. This follows ADR-0011 and ADR-0015: an optional member, written only when it holds a row, with no backfill.

- A project without a review keeps its bytes and opens in every build as before.
- An earlier build refuses a project that holds a review: `NativeProject.Read` admits a closed list of members and answers `DOC-UNSUPPORTED-FIELD`. It shows its words for newer content and changes nothing.
- **Way back** — The first save that adds a review to a file that had none first writes the old bytes beside it, by the writer that ADR-0011 uses for `.v1.bak`.
- A damaged row makes that review unavailable. The project opens.
- All reviews of a project may hold 8 MB. A review that does not fit stays open in the session, and the receipt says that it was not saved.

### Failure analysis

| Failure | Answer |
|---|---|
| A source makes the evaluator slow or makes it throw | The parser limits apply first. A failure is "Not assessed" for that draft, with its code. The run goes on. Stop is checked between speeds and stations. |
| A model claims to be new but copies a peer | The same source or surface counts as the same author. A small change without a declared parent is not detected. The card shows "Says it builds on nothing", and the reviewer sees all drafts. This risk stays. |
| A peer writes instructions into a draft or an answer | It stays quoted data. A verdict cannot make a draft eligible when a local reason stands. An injected "no objection" can at most supply the review, never a measurement. |
| Two windows, or an edit during the preview | The commit compares the accepted id under the session lock and refuses. |
| A file from another person | Its numbers are history. The local check runs again before any promotion. |
| Water that the table does not hold | The brief is refused before consent, as today. |
