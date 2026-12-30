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
