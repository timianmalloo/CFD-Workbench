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

**Proposed, second text.** Under Ruling 412 D3 and D4, Ruling 413 D7 and Ruling 417. This part connects things that exist: the lattice, drag and cavitation functions, the report facts, the project file and `AuthoringSession.CommitAssistantEdit`. It adds one optional list to the project.

### Grain and identity

| Fact | One row is exactly one | Bound to | Stale when |
|---|---|---|---|
| Setup | council run | the exact approved UTF-8 text, the measured conditions, the typed and added speeds, the limit rows as read, and the versions of the brief compiler and of the limits reader. `setupBlake3` covers them all | never. It is the question that was asked |
| Draft (`model-answer`) | accepted answer of one seat in one stage | the BLAKE3 of the exact source, its draft id, and the ids of all drafts that were sent to its writer | never. A changed byte is another draft |
| Assessment | draft and evaluator version, for one setup | source digest, surface hash, `setupBlake3`, evaluator version | another source, setup or version |
| Review | reviewer seat and draft | the digest of the source bytes in the decoded payload that this reviewer received, and `setupBlake3` | never carried to another draft |
| Stored review | sealed council run | its own row digest | never. It is history |
| Promotion (existing decision row) | promotion by the person | accepted id, surface hash, run id, draft id, digest of the report | not applicable |

`BriefBlake3` leaves out the approved text (`WingBriefCompiler.cs:225-262`), so it cannot bind a limit. `setupBlake3` does. It enters the consent terms, each assessment, each review, the preview and the commit.

The evaluator version names the lattice method and its settings hash, the panel and drag methods, `TipCornerMath.RuleId`, and a constant for the rules around them. A golden check fails when a number moves and the version does not.

Eligibility and the state of a limit are derived at each read and never stored. Ratios, margins and radii are non-additive. No total or score over drafts exists.

### Who decides what

1. **Measurement** — The lattice, `Loads`, `MethodRecord.JudgeStrip` and `SectionTier.Evaluate`. The goal seeker keeps its own path. No formula is copied.
2. **Speeds and limits** — One reader in Core takes both from the approved text. The compiled brief of the recipe path is not a source: it holds derived and default values, and the Studio replaces speeds in it.
3. **Who may review** — Workbench, from its own log of what it sent. A model is never asked who its parents are.
4. **Eligibility** — One pure function over one setup, one assessment and the counted reviews. A model can add an objection. It cannot add or remove a reason.
5. **Promotion** — The person. `AuthoringSession` alone commits, over the revision that the preview named.
6. **History** — The project file. It is unsigned. A stored assessment gives no authority. A stored review gives it only against the digest that this computer noted at the seal, outside the project.

### Authorship from what was sent

The authors of a draft are its own seat and the seat of every draft that was in any request to the call that wrote it, and the authors of those drafts. The same source or surface counts as the same author. The log holds, for each call, the ids and digests that went out.

This rule needs no trust in a model. It has a price: when all seats see all drafts and then write, nobody is left to review the result. So the sharing changes, and the stages stay. With two seats no draft of a peer is sent before the review. With three or four, each seat gets one. The design holds the table.

Each request stands alone. No adapter sends the id of an earlier response (searched in `ByokLlmTransport.cs`). A seat that is not sent a peer's draft is not sent the peer's answer either, because an answer can describe the draft.

### A place for sourced facts

The packet may later hold a list `references`: a statement, its values and unit, how many products it counts, its date and its source. A model may cite one. No limit, assessment or eligibility reads the list. Without a row the member is absent and the packet keeps its bytes. **Nothing is built for it in this round.**

### Storage

The project gets a new optional top-level member `councils`: a list of rows with `runId`, `sessionId`, `turnId`, `savedUtc`, `reportBlake3`, the report bytes in base64 chunks, and `rowBlake3` over all of them.

- **Outside the Studio record.** Several writers rebuild that record (`StudioWorkspaceView.axaml.cs`, `StudioVerb.cs`, session reset). A list beside it cannot be dropped by one of them. `AuthoringSession` owns it, as it owns the CFD runs. The session hash does not cover it.
- **Append-only.** The same run and the same bytes again: no change. The same run with other bytes: refused. A new Studio session keeps the rows. Row order carries no meaning. Resolve each review by run id and verify its report digest against the decision record. `ProjectReviews_AppendOnly` rejects replacement and proves that reordering never changes which review a turn opens.
- **Isolation.** The reader takes the list as raw JSON and parses each row alone, with its own bounds and decoder. A row with a wrong shape, digest or chunk is "damaged", keeps its bytes at the next save, and never refuses the project. All other checks of the file stay as they are.
- **Missing row.** The decision row of a council run names the run id and the report digest. If the row is gone, the turn says "This review is no longer in this file."
- **What is stored.** Only the redacted, approved text, by a list of allowed fields. The brief request is never serialized, because it holds `RawUserPrompt` (`WingBriefModels.cs:19`).
- **Size.** A report has at most 4,194,304 bytes. All reports of a project have at most 8,000,000 bytes, counted before base64. The complete encoded project is checked before the row is added. A review that does not fit stays open in the session and says so.
- **Earlier build.** It refuses a project with this member (`DOC-UNSUPPORTED-FIELD`), shows its words for newer content and changes nothing. A project without a review keeps its bytes.
- **Way back.** The first save that adds a review first writes the bytes on disk to `<name>.pre-review.bak` and reads them back. If that name holds other bytes, the next free number is used. No kept file is replaced. If the copy fails, the save fails. **Save a copy without reviews** writes the present project for an earlier build. **Remove review** deletes one row.

### Why the report keeps no candidate rows

`VerifySourceReview` requires that a source report has no candidate rows and no pick. This stays. The promotion reads the draft from its answer fact. The source bytes have one place, and an earlier build cannot promote a draft through its recipe path.

### Failure analysis

| Failure | Answer |
|---|---|
| A source makes a function slow or makes it throw | Parser limits first. A failure is "not assessed" for that draft, with its cause. The run goes on. Stop is checked between speeds and stations. |
| Redaction, a delimiter or a line-end rule changes the source on its way to a reviewer | The decoded payload is compared with the draft. If they differ, the review is shown and does not count. |
| A peer writes instructions into a draft or an objection | It stays quoted data. At most it brings a "no objection". Every local reason stands. A fixed set of hostile drafts is replayed offline. |
| The instruction text of a stage changes under the same version | The consent holds the digest of the text. A difference stops the send. |
| A request is too large for a later round | The review reads incomplete, never "consent mismatch". The largest review request is measured in the build. |
| Two windows, or an edit during the preview | The commit compares the accepted id under the session lock and refuses. |
| A file from another person or computer | Its numbers and reviews are history. This computer holds no note of the seal. |
| The limits reader or the compiler changes later | The stored rows are shown as they were read, with "Measured by an earlier version". They are not recomputed and not called damaged. |
