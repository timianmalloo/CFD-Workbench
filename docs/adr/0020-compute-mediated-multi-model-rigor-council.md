---
id: adr-0020-compute-mediated-multi-model-rigor-council
title: "ADR-0020: Compute-mediated Multi-Model Rigor Council"
type: adr
status: accepted
owner: "@t28b-arch-multi-model-council"
phase: "architecture — /define-architecture (Wave 4, Ruling 370)"
tags: [adr, hydrofoil, wing-design, rigor-council, loa, persistence, foildsl, byok]
links:
  - { to: architecture-multi-model-rigor-council, rel: documents }
  - { to: spec-multi-model-rigor-council, rel: implements }
  - { to: adr-0019-google-gemini-byok-and-settings-v2, rel: depends-on }
  - { to: adr-0018-hybrid-multi-section-wing-strategy-and-goal-seeking, rel: refines }
  - { to: adr-foildsl-authority, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-20"
summary: >-
  A bounded four-stage council cross-examines wing proposals against local compute receipts.
  One scoped batch consent limits egress, and an immutable report preserves decisions and reconstructible FoilDSL.
review-suggested:
  - { by: adr-foildsl-authority, on: 2026-12-29, reason: "Amendment 1 and acceptance (Ruling 385): the envelope extension, the FoilDSL versions and the delivery text follow the code." }
---

# ADR-0020 · Compute-mediated Multi-Model Rigor Council

**Accepted (Ruling 371) · 20 December 2026.** Pending non-author review and Owner ruling. Applies [Ruling 370](../notes/rulings.md), [specification §A5–A10](../specs/multi-model-rigor-council.md) and the [council architecture](../architecture/multi-model-rigor-council.md). Depends on [ADR-0019](0019-google-gemini-byok-and-settings-v2.md).

## Context

[ADR-0018](0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md) provides deterministic wing search and a single-model proposal path. A legal proposal can still overlook a coupled physical constraint. Before choosing a candidate for a costly solve, a designer needs to see who challenged it, which operating point failed and whether a change actually fixed it. Asking more models raises cost, disclosure and self-review risks. The value of this additional review remains unmeasured.

## Decision

Add `MultiModelRigorCouncil` as an explicit T3 opt-in. Compose LOA E (Generate-Verify-Select) with B (Adversarial Ensemble). Every model role uses LOA-T3 frontier reasoning under Q-fast-pin. LOA-T0 owns policy, computation and all effects. Retain the T1 offline and T2 single-provider paths.

### Scoped AI-04 coverage

The [provider profile set](0019-google-gemini-byok-and-settings-v2.md) resolves 2–3 distinct enabled provider kinds with passing live eval v3.0 receipts. The user designates a coordinator among them. Recheck every model, receipt, origin and daily allowance before transmission. No other feature gains multiple destinations.

`CouncilBatchConsent` protects coverage independently of `CouncilRun`. This third root preserves the separate preview, acceptance, decline and consumption lifecycle in spec §A5. Preview the canonical redacted `CouncilContextPacket` byte-for-byte, its `PacketBlake3`, stage template versions, roster, origins, model ids, receipt dates, coordinator and succession, provider UTC caps used and remaining, and byte, token, call and request bounds. Decline sends nothing.

For N seats allow `3N + 1 ≤ 10` logical calls and `2 × (3N + 1) ≤ 20` physical HTTP requests. Spend at most one retry per logical call on timeout, 429 or 5xx. Clamp Retry-After to 1–60 s. A retry consumes its own provider credit. Key each attempt by local consent instance, stage, seat and ordinal. Persist a reservation before dispatch and link its outcome. Record the exact serialized body `PayloadSha256`, consent id, model id, usage or “Not recorded” for every attempt. Never repeat an uncertain send after restart. Cancellation may leave an already transmitted attempt billable.

Refuse an uncovered request with `WING-COUNCIL-CONSENT-MISMATCH`. Stop before sending a prompt or body above 32,768 UTF-8 bytes with `WING-COUNCIL-PROMPT-OVERSIZE`. Preserve all ledger rows. Reject a mismatched packet echo with `WING-COUNCIL-STALE-PACKET`.

### Compute barriers and scoped COMMIT-04 amendment

1. **OPEN.** Each seat proposes one validated `WingStrategy` in parallel. Compile against the catalog, check at least three known K3D citations, run the single Tier-1/Tier-2 screen and `ExploitationGuard`. Assign blind α/β/γ ids by seeded shuffle. Record refusals without discarding the seat.
2. **COLLABORATE.** Models see the blind Round-1 ledger. Validate each hybrid as `WingStrategy` and resolve all cited metrics. Merge duplicate section triple, outline and arch, retaining co-authors. Skip these model calls only when a guard-passing candidate Pareto-dominates every peer under FR-150. In either case tune the finalists with `MultiFidelityGoalSeeker` before review, at most eight evaluations per archetype and 300 s total search budget.
3. **DISCONFIRM.** Enforce `author != reviewer` including co-authors in both blind target projection and reply validation. Every HardVeto needs a matching compute receipt and a deterministic §A7.1 threshold. Unresolved citations become Advisory, thresholdless vetoes become Major. A single deterministic repair cycle accepts only `ChannelDelta`, `AssignProfile`, `SetArchAngle` or `SetWashout`. Recompile and remeasure once at the same point. Preserve original and successor rows.
4. **CONVERGE.** The designated Coordinator Model participated in stages 1–3. It now proposes rulings against all findings and local Veto Evidence. Verify `Upheld`, `Dismissed` and `UpheldRepaired` individually. Dismissal requires a receipt that fails to support the claim. Clearance after repair requires a new passing measurement. On its own or a co-authored design the coordinator may clear a HardVeto **only** with post-repair compute clearance. Otherwise record `WING-COUNCIL-COI-DISMISSAL` and retain the veto. No unsupported ruling can clear a block. Select only independently reviewed, guard-passing candidates without standing vetoes. If none qualify, show no pick and the offline baseline for comparison.

Stages 3–4 use `AssistantProposalKind.WingCouncilReview`. Register it across contracts, response schema, validators and `AssistantContractInventory` with FR-054 product CIL readers for every root property. Preserve the v3.0 evaluation baseline. Models supply typed proposals only. No raw geometry, calculated scores, tool calls or edits reach authoring from a model.

Keep provider attribution local until the final report and Studio view. Validate and redact peer text, neutralize delimiters and fence each excerpt as `<<<CFDW_QUOTED_DATA kind="peer" id="…">>>` through `<<<END_CFDW_QUOTED_DATA>>>`. Apply the 4,096-byte marked excerpt cap and untrusted-data system instruction. Every model reply remains subject to independent validation.

### Failure and persistence

After exhausted retry, mark the seat unavailable. Continue 3 → 2 visibly. If the coordinator is lost before Stage 4, name the earliest remaining roster seat as stand-in within the same disclosed limits. Never open another final slot. Below quorum, reuse the sole valid remaining OPEN proposal plus T1 fill for T2, otherwise fall back to T1. Send zero additional requests. Cancel immediately closes admission, aborts HTTP, stops compute within 2 s and retains all completed facts without partial geometry.

`CouncilRun` protects **disposition follows evidence**. Seal one immutable `WingCouncilReport` per run with `schemaVersion: 1` and `artifactKind: "wing-council"`. Use consent-time seat and evaluator versions as dimensions. Append one fact per event and one receipt per candidate revision, stage, evaluator, point, station/channel and metric. Link corrections by id. Keep historical versions unchanged. Count bytes, tokens and calls only at their native grain. Never add ratios, drag, speeds or margins across candidates. Derive rankings and active vetoes by folding rows. The [architecture §3](../architecture/multi-model-rigor-council.md) defines keys, history and readers.

This operational dimensional representation (DM13) pays a latest-row lookup and replay cost to preserve evidence. Rebuild memory indexes from the report. DATA-E requires exact `FoilDslBase64Chunks`, `SourceBlake3` and `SurfaceHash` for each candidate. Only `/wing promote` may reconstruct, check both digests, parse and assess certified geometry, preview and commit one undoable revision through `AuthoringSession` under [ADR-0002](0002-foildsl-authority.md). Refuse tampering without mutation. Retain `Tier2UnverifiedFor3dRans` and separate solve consent.

## Rejected options

| Option | Reason |
|---|---|
| Free-form LLM chat bus | Direct peer instructions, unbounded turns and model tool use undermine consent and reproducibility. |
| Uncoordinated voting without cross-examination | Agreement cannot prove a threshold crossing or its repair. |
| Second mutable council database | Introduces competing geometry and verdict authority and requires synchronization with authoring. |

## Consequences

The four barriers trade latency and up to twenty billed requests for traceable challenges. A full ledger can exceed the prompt limit and stop a run. Blind labels cannot guarantee anonymity. Co-authorship can exhaust independent reviewers. No claim of improvement is permitted without a passing Q-eval receipt. Existing single-provider users can keep their workflow.

## Verification controls

- Replay fixed packets, seeds and replies through CLI and Studio. Require equal reports apart from times and durations. Compare full, lean, cancelled, all-vetoed and degraded results. Inspect `wing.council.*` and reconcile all attempts to consent.
- Inject forged citations, self-review, a co-author dismissal, delimiter injection, a changed packet and oversize evidence. Verify one measured repair, no second repair and no unauthorized request.
- Count actual requests under concurrent cap pressure, timeout and coordinator loss. Assert no further send below quorum and no replay after uncertain delivery. Verify tampered chunks leave the authoring revision unchanged.
- Require inventory getter coverage, deterministic Q-eval replay and explicit live benchmark consent. Independent reviewers assess LOA C1–C11 and the residual risks in architecture §7 before acceptance.

## Amendment 1 (2026-12-29): no size limit on a council request

The decision above is unchanged, except for its byte limit. The human ordered that limit removed, commit `6d6d9267` removed
it from the engine, and [Ruling 399](../notes/rulings.md) confirms the removal.

- The sentence under *Scoped AI-04 coverage* that stops a prompt or body above a number of UTF-8 bytes no longer applies.
  The app sets no size limit on a council request.
- One rule of that sentence stays: a stage prompt is sent whole or not at all. If a prompt was cut short, the run stops with
  `WING-COUNCIL-PROMPT-OVERSIZE`, and completed results are kept.
- The consent names no byte bound. It shows the measured UTF-8 bytes of the packet, and it says that later stages send more.
- Under *Consequences*, a full ledger no longer stops a run by its size. A provider can still refuse a request that is above
  the context window of its model.

## Amendment 2 (2026-12-31, proposed): the call bound of a native review is 8n, and the person can set a money stop

The first live run of a native review (2026-12-31, four seats, 13 calls, about 6 dollars at list prices) gave no design. Three
of four drafts failed on one missing `%`, and the coordinator was cut off by our own output limit in all four stages, so
nobody closed. The decision above allowed no call to repair either. For a native review (`native-source`) this changes:

- **Bound.** `3n + 1` stage calls, `4n` mends (at most two for each draft in each of the two draft stages) and `n - 1` further
  closing calls: `8n` logical calls, `16n` HTTP requests. Four seats: 32 and 64. A council from numbers only keeps `3n + 1`.
- **Retry.** Each call may be sent once more after a rate limit, a server fault or a lost connection. A reply that was cut is asked
  for once more only when its model can write more than it was allowed. No answer is continued or joined from parts: an
  answer is one reply, and its digest covers the whole of it.
- **Mend.** Workbench never changes a draft. A draft that fails the local check goes back to its own model with the fault: code, line, token and expected form.
  A mend that fails costs neither the seat nor the draft. After two mends the draft stands as failed and its fault is named.
- **Closing.** The sentence "Never open another final slot" no longer applies. If a seat gives no closing answer, the next one
  that answered takes the role, while at least two seats are left. The result names both.
- **Output allowance.** It is the documented maximum of the model, not the value in the settings. The consent shows it.
- **Time.** A council sets no time limit. The person sees the wait for each model and can drop any of them, the last but one
  too. With one model left there is no council: the result is shown as one model's opinion, without a vote or an agreement.
  The rule holds in every stage and in both formats. A model that never answered counts as absent at the end.
- **Whole replies.** A streamed reply counts only when the provider's own closing event says that it is whole. Every other end is a cut or a
  stated failure, however good its text looks. Each provider has its one word for a whole reply, and the word of another one does not count.
  A reply that is not streamed needs the same word. Once that word is there, with or without the usage, the answer stays: a reset, a connection
  that never ends, a later error event, a cancellation or a dropped model does not take it away, no repeat is paid for, and its row is written.
  Workbench waits two seconds for a connection that stays open behind a finished reply, streamed or as one body. That is no limit on a model.
- **Keys.** The whole record of a run passes one scrub for every saved key before it is stored or shown, whoever wrote the text.
- **Money.** The consent shows a likely cost with its basis, and the highest possible cost, or says that a price is not known. The person can set an amount in dollars;
  it is off by default. Before a request goes out, the most that it can cost is set aside. What is spent and what is set
  aside never pass the amount together. A request without a reported cost counts in full, and a repeat is judged when it
  would go out. A cost is known only when the reply was, from its first event to the end of the connection,
  the one order of events that is written down for its provider (`LlmWire`): which event may follow which, which one holds the end word, and
  which one the closing counts, once and complete. Everything else, known or unknown, keeps the whole reservation: the cost is not known, and
  the reserved amount is counted. So does a count that goes down, comes again, stands in a second place with another value, is no count, or makes a cost above the
  reservation. The format is the one of the request, whatever the reply looks like. A cost counts only after its row is on the disk, with
  the counts that give it by the list price: if the disk refuses that row, the whole reservation stands in the run and in the record, and the
  person is told. What is set aside is the output limit, and the most reasoning on top of it where the provider does not say clearly that
  the limit counts the reasoning. That is so for xAI. A provider whose real order is not in the table costs the person a count that is too high, never one that is too low. The
  closing counts hold the output, and the thinking where it is billed beside the
  output. A missing input count is replaced by the highest input that the reservation assumed, and every sum that holds such a bound is
  shown as "at most". So a settled sum is never below the true cost. An amount that cannot carry the first round is refused before the start. When the rest cannot carry another
  round, the council closes with what it has. The amount of each request is on disk before the request leaves, so a run
  that was cut off is named at the next start and counts toward a total for all runs. A run takes its whole amount in the store,
  under the lock of the store, before its first request, and gives the rest back when it ends. So two runs at once share one total.
  It reads the earlier rows at that moment. A line of the record has every field, each of its type and in its range, and no other field, or it is damaged. Rows that cannot be read, a damaged line, or an amount that is not a number are an unknown cost and not none: no preview is made and no council starts under a total then, and the message names the file and the line. Only a last line without its line end, which a crash leaves, is set aside in a file of its own: its request counts with all that it had set aside, unless the cut came before the amount was whole, when the request had not left. The next preview says so once.
  The total of a running council holds for every council that starts beside it, and one without an amount is refused. The other way
  round, a run with a total does not start beside a run without an amount.

The consent still binds every request: packet, seats, templates and both bounds. [Ruling 442](../notes/rulings.md) (part D3) sets
the bound of 8n and its conditions, in place of the 3n + 1 of Ruling 370. CN r7 builds under that part. This amendment stays
proposed until its own review, by the procedure of Ruling 387.
