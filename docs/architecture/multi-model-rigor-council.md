---
id: architecture-multi-model-rigor-council
title: "Architecture: Google Gemini BYOK and the Multi-Model Rigor Council for Foil Design"
type: architecture
status: draft
owner: "@t28b-arch-multi-model-council"
phase: "architecture — /define-architecture (Wave 4, Ruling 370)"
tags: [architecture, gemini, byok, rigor-council, hydrofoil, wing-design, studio, loa, persistence]
links:
  - { to: spec-multi-model-rigor-council, rel: implements }
  - { to: adr-0019-google-gemini-byok-and-settings-v2, rel: depends-on }
  - { to: adr-0020-compute-mediated-multi-model-rigor-council, rel: depends-on }
  - { to: adr-0018-hybrid-multi-section-wing-strategy-and-goal-seeking, rel: depends-on }
  - { to: architecture-ai-multi-section-wing-goal-seeking, rel: refines }
  - { to: architecture-application, rel: refines }
  - { to: architecture-cfd-studio, rel: relates-to }
  - { to: adr-foildsl-authority, rel: depends-on }
review-by: "2027-06-20"
summary: >-
  Two or three evaluated frontier models propose and challenge wing designs. A local engine verifies
  every finding against measured results and preserves the evidence needed to reproduce a pick.
  Four delivery slices extend the existing assistant, CLI and Studio while keeping offline design available.
review-suggested:
  - { by: adr-foildsl-authority, on: 2026-12-29, reason: "Amendment 1 and acceptance (Ruling 385): the envelope extension, the FoilDSL versions and the delivery text follow the code." }
---

# Multi-Model Rigor Council for foil design

**Draft · 20 December 2026 · Windows x64 and ARM64.** The designer approves a bounded set of requests. Only deterministic code can compile a wing, measure it, sustain a veto or authorize a pick. A pick remains low-order screening evidence.

**Decision trail.** [Specification](../specs/multi-model-rigor-council.md) §A5–A10 → [proposal](../proposals/multi-model-rigor-foil-design.md) §4–5 → [ADR-0018](../adr/0018-hybrid-multi-section-wing-strategy-and-goal-seeking.md) and the [wing architecture](ai-multi-section-wing-goal-seeking.md). [Ruling 370](../notes/rulings.md) settles the nine product choices. [ADR-0019](../adr/0019-google-gemini-byok-and-settings-v2.md) and [ADR-0020](../adr/0020-compute-mediated-multi-model-rigor-council.md) are proposed. Independent review and Owner acceptance precede implementation.

**Evidence key.** Verified observations refer to source at `bf148800` or the probes in §4. Design rules describe proposed behavior. Inferred targets need measurement. Flagged items remain open. The underlying system is the existing .NET 10 modular client with Avalonia and local files.

## 1. System dynamics sketch (Meadows) and boundary

The boundary includes Assistant, Wing Design and the promotion hand-off to Authoring Revision. Remote inference is the only external computation. No conversation server, shared credential service, background model invocation or automatic solve participates.

| Stock | How it changes | Authority |
|---|---|---|
| `ProviderProfileSet`, per-provider DPAPI-backed credential slots, `EvalReceipts` dimension | Settings changes configuration, key operations change one slot, explicit live evaluation appends evidence | Assistant, with secrets held by Windows Credential Manager |
| Embedded `CatalogData`, `DesignPrincipleRulebook` and knowledge | A release changes versioned inputs. Section envelopes derive from them | Core and existing analysis evaluators |
| Accepted consent, requests remaining, daily headroom | Acceptance limits a run. Each physical attempt consumes headroom, UTC rollover changes the day | Consent root and local request audit |
| Immutable `WingCouncilReport` fact ledger including `FoilDslBase64Chunks` | Each completed action appends evidence. Repair creates a successor | Council run, sealed on any terminal outcome |
| Current authoring revision | Only an explicit, verified promotion changes it | `AuthoringSession` under [ADR-0002](../adr/0002-foildsl-authority.md) |

**Flow.** Batch consent → OPEN → compute screen → COLLABORATE → `MultiFidelityGoalSeeker` → DISCONFIRM → receipt checks and repair compute → CONVERGE → deterministic adjudication guard → report. The highest leverage point is the barrier after each model stage. It constrains the next prompt to validated facts and prevents a model from manufacturing its own evidence.

**Feedback and delays.** A guarded Pareto winner removes the second round of model calls. A supported veto admits one deterministic repair pass. A transient failure consumes the only retry. A provider at its UTC limit opens its circuit until capacity returns. Parallel calls join once per stage. With timeout `T`, network wait budget per stage is `2T + 60 s`, or 240 s at the 90 s default and 960 s across four stages, excluding local work. Use a monotonic deadline and linked cancellation. Respect the existing 5–120 s timeout range and 10 s connect timeout. See `AssistantContracts.cs:143–158` and `ByokLlmTransport.cs:75–95`.

**Service objectives.** On the Release reference machine with at least four cores, show consent within 2.5 s including the 2 s T1 baseline. The 60 s compute target for three seats on FR-148 with zero transport latency is **Inferred** from FR-152. Measure it separately from the search wall limit. Provider latency and cost are **not recorded** until observed.

## 2. Alternatives, LOA allocation and composition

| Shape | Strongest case | Decisive constraint |
|---|---|---|
| Free-form multi-agent chat bus, LOA H | Peers can pursue unexpected questions | Continuing turns and direct tools break the fixed consent envelope, reproducible attribution and bounded cost |
| Uncoordinated parallel ensemble with voting | One round costs N calls and has low latency | Shared errors can win by majority. Even a deterministic best-of-N selector lacks independent challenge and repair |
| **Compute-Mediated Deterministic-Arbiter Rigor Council** | Every objection can be joined to a measured row. The designer can inspect why a pick survived | Up to four network waits and a larger disclosure surface. Opt in explicitly, skip collaboration only on measured dominance |

Select LOA **E, Generate-Verify-Select**, with **B, Adversarial Ensemble** for cross-examination. Reject H and B alone. Preserve the existing offline and single-model paths. The deviation from B's cheaper debate seats follows Q-fast-pin. LOA capability tiers describe computational cost, strategy tiers describe the product path, and Tier-1/Tier-2 describe physical fidelity.

| Product layer | Capability | Owner and output |
|---|---|---|
| T0 controls | LOA-T0 | Core `FrontierModelId`, schema and numeral checks, URL/header policy, `<<<CFDW_QUOTED_DATA` fences, Analysis `ExploitationGuard` and DATA-E `SourceBlake3` verification |
| T1 offline | LOA-T0 | `OfflineWingStrategist` produces baseline candidates. `MultiFidelityGoalSeeker` supplies reusable local search |
| T2 single provider | LOA-T3 proposal, LOA-T0 evaluation | `ByokWingStrategist` combines a validated strategy with offline candidates |
| T3 council | LOA-T3 reasoning, LOA-T0 orchestration | `MultiModelRigorCouncil` uses 2–3 distinct frontier seats, one also designated Coordinator Model |

LOA-T1/T2 learned shortcuts and LOA-T4 escalation have no role. **P1–P2** keep the cheapest sufficient path and deterministic floor. **P3–P4** restrict proposals to closed records and typed edits. **P5–P6** require measurement and independent challenge. **P7–P9** keep state local, key side effects and constrain every message. **P10–P11** bind actions to local audit evidence and the approving user's authority.

### Composition contract

CLI and Studio pass a brief, ordered roster, coordinator and seed (default 42) to the same Analysis service. Core owns immutable records, serializers, policy and validators without I/O. Persistence owns settings, request audit and credential access. Analysis injects the existing concrete `AssistantService` and wing engines. Only that service prepares, redacts, authorizes, audits and sends. Never switch a global active provider to simulate a seat. Return a consent preview first, then progress events and one final report. The adapters own presentation and file I/O.

**Packet.** Build `CouncilContextPacket` once from brief identity, discipline, total load in N, depth, planform constraints and operating targets, admitted non-LINK catalog ids and envelopes, rule ids, fenced retrieved evidence and T1 baseline. Remove rider identity and mass, paths, names, hosts, DRC attribution and secrets. Use fixed property order, stable row order, invariant finite numbers and UTF-8 without BOM. `PacketBlake3` hashes these bytes excluding the digest itself. Every stage echoes the hash. Check a stage-specific ledger digest against exactly the blind projection sent. Never send internal authorship, audit records or source chunks.

| Barrier | Typed result and deterministic consumer |
|---|---|
| 1 · OPEN | A parallel `CouncilHypothesisEnvelope` per seat contains a `WingStrategyProposal`, thesis, assumptions and failure edge. Validate `WingStrategy`, compile through `OfflineWingStrategist.CompileArchetype` including `ValidateCitations` for ≥3 known K3D rules (`OfflineWingStrategist.cs:126–160`). Run one Tier-1 screen at takeoff, cruise and top speed, Tier-2 polar/proxy matrix and guard. Record Round-1 receipts and refusals. |
| 2 · COLLABORATE | Give each seat the blind Round-1 ledger and fenced theses. Validate `CouncilCollaborationEnvelope.hybrid` as `WingStrategy`. Resolve each `inheritsFrom[].ledgerMetricCited` to the named candidate and metric. Reject dangling references. Bound `goalSeekTargets`. Merge identical ordered section triple, outline and arch family as in `ByokWingStrategist.cs:240–241`, retain all authors and use stable blind order for the representative. Compile and tune finalists before review. |
| 3 · DISCONFIRM | Project the complete evidence for eligible targets only. Validate `CouncilAdversaryEnvelope` findings against that target set, closed dimensions, severities and row citations. Record evidence, apply eligible repairs once and remeasure before Stage 4. |
| 4 · CONVERGE | Only the coordinator receives the blind finalist ledger, findings with fenced rationales and Veto Evidence. Validate `CouncilConvergenceEnvelope` against every finding and candidate. The deterministic guard derives admissible dispositions and ranking. Reveal attribution in the report and user view only. |

**Lean path.** Require at least two comparable Round-1 candidates, complete metrics and a guard pass for the winner. Apply FR-150 pairwise dominance against every peer. Minimize effective weighted drag including applicable trim, maximize critical speed, no worse on either and strictly better on at least one within the existing `1e-12` tolerance (`MultiFidelityGoalSeeker.cs:620–650`). Ties and missing evidence cannot earn a skip. Record the skip, display `2N + 1` calls (7 for three) and tune the Round-1 set. Both paths use `Run(WingGoalSeekRequest, …)` with the seed and visible clamps `MaxEvalsPerArchetype ≤ 8` and `WallBudgetSeconds ≤ 300` across the search. The generic limits are 500 and 3,600 (lines 14–22, 87–111). Keep FR-152 worker limits and cancellation.

**Findings and proof.** Resolve a citation by candidate revision, evaluator, metric, station or channel and operating point. An unresolved citation becomes uncited Advisory. A cited HardVeto without a deterministic threshold becomes Major. Apply §A7.1 of the spec exactly.

- Cavitation margin below zero, negative outer-panel lift at maximum speed, confidence below 0.50, Ncrit drag spread above 12% or station Re outside [50,000, 1,000,000] can support blocking evidence.
- Deflection requires an active stiffness limit, trailing-edge floor requires an unacknowledged violation and stall requires a sourced lift limit. Roll–yaw proxies remain Major at most. Missing evidence never proves clearance.
- Allow only `ChannelDelta`, `AssignProfile`, `SetArchAngle` or `SetWashout`. Make one deterministic pass over supported vetoes in stable candidate and receipt order. Apply at most one conflict-free typed repair per affected candidate, never iterate on a repaired child. Recompile and rerun the same measurements and guard once. Keep parent, child (e.g. β-r1) and both receipt sets. Conflicts or failed checks leave the affected veto standing.
- `Upheld` keeps a supported veto. `Dismissed` requires evidence that the cited row fails to support it. `UpheldRepaired` requires a clearing successor row at the same measurement coordinates. A coordinator author or co-author can clear a HardVeto only through that post-repair proof. Otherwise record `WING-COUNCIL-COI-DISMISSAL`. Refuse unsupported or missing rulings individually and keep the veto. Never promote the parent's disposition to the child without checking every outstanding issue.
- Filter to guarded, independently reviewed candidates with no standing veto. Apply FR-150 Pareto order and tie-break by effective drag ascending, critical speed descending, ordinal surface hash then slug. A coordinator preference cannot bypass this order. If all are blocked, return no pick, cite each veto and show the offline baseline separately. If a merge leaves no independent reviewer, record insufficient review and withhold that pick. Never fabricate a runner-up.

## 3. Domain model and durable representation (DM1–DM18)

[Spec §A5](../specs/multi-model-rigor-council.md) supplies the vocabulary and conceptual relationships (DM1–DM4, DM14, DM17–DM18). **Assistant & Wing Design Council** consumes Assistant identity, transport and immutable eval evidence, and Wing Strategy & Multi-Fidelity Goal-Seeking measurements. Authoring Revision alone owns accepted shape. Provider kind identifies a profile. Within a run, kind identifies a seat and blind id plus generation identifies a candidate. Model ids, stage versions, terms, receipts, findings, repair operations and rulings are value objects.

| Aggregate root | Single invariant | Boundary |
|---|---|---|
| `ProviderProfileSet` | Seat resolution | At most one profile per kind. Active provider and each roster reference resolve to one enabled profile. A configured roster contains 2–3 distinct kinds and includes its coordinator. With none enabled, clear active selection and roster. |
| `CouncilBatchConsent` | Coverage | Only an accepted, unspent authorization covers a specific packet, template, target, model and bounded attempt. Own the terms and consumption count from preview through closure. |
| `CouncilRun` | Disposition follows evidence | Derive every candidate disposition from the run ledger. A standing HardVeto precludes a pick. Own seats, candidates, ledger and terminal outcome. Reference consent by id. |

The separate consent lifecycle preserves the spec's third root beyond Ruling 370's two named roots. Decline can end a preview without starting compute. Each root alone enforces its invariant. Recheck identity references at the service boundary.

### Grain before fields (DM5–DM12)

Use the existing local file boundary as the operational store. Flat dimensions plus append-only facts answer historical questions without a second database. Settings are a current configuration document. Each consent freezes the versions it used. Rebuild latest state, cap usage, review coverage and report views by folding keyed rows. Pay the scan cost and index by provider/day, run, candidate and receipt in memory. Discard and reconstruct these indexes at will.

| One row is exactly one… | Keys and recorded attributes | History and consuming reader (DM15) |
|---|---|---|
| Current profile of a provider kind | Kind, enabled, endpoint, frontier selection, optional non-foil fast id, limits | Settings writer → seat resolver and single-provider adapter. Type 1 for current preferences including tooltips. Origin, model, role, enabled state and limits used in a decision are Type 2 snapshots per consent. |
| Eval result for one evaluated tuple at one instant | Receipt id, kind, canonical origin, exact model, suite version, mode, date, outcomes | Live eval writer → admission. Immutable dimension, retain later failures as new versions. |
| Consented seat version | Consent id × ordered seat, profile snapshot, receipt id/date, designated role, remaining quota | Preview writer → coverage and provenance. Snapshot applies to this consent only. Role changes append seat events. |
| Consent decision | Consent id, packet hash, stage versions, bounds, local principal reference, action | Consent root → dispatch gate. Decline consumes zero requests. |
| Logical call | Run × stage × seat, template, input projection digest | Planner → call budget and stage join. One logical slot per seat per stage, only one fourth-stage slot overall. |
| Physical attempt | Call × ordinal 0 or 1, target, model, consent id, UTC time, body hash and bytes | Transport admission → daily count and reconciliation. Completion appends result, usage and elapsed time keyed to attempt. Never count both rows as requests. |
| Seat transition or accepted envelope | Run × event id, seat, stage, reason or typed content and input hashes | Orchestrator → quorum, provenance and next stage. Retain safe refusal codes for rejected replies. |
| Candidate revision | Run × generation × blind id, parent, authors, slug, chunks, source and surface digests | Compiler → verifier, comparison and promotion. New revision for every changed shape. |
| Compute observation | Receipt id, candidate revision, stage, evaluator version, operating point, station/channel, metric, Ncrit if applicable, value, unit, threshold and source | Local evaluator → dominance, guard, citation and benchmark. Keep distinct points and both Ncrit rows. |
| Finding, evidence check, repair or adjudication event | Fact id, referenced finding/receipt ids, target, actor, typed result, successor links | Reviewer, verifier and coordinator → disposition fold and debate view. Corrections reference earlier ids. |
| Terminal event | Run id, final stage, outcome and reason | Engine → CLI exit and Studio card. A sealed run accepts no further facts. |

Use immutable effective versions for rulebook, catalog, template, benchmark and evaluator inputs. A version starts at its recorded event and ends before its successor for the same key. Derive the interval end and current flag from ordered events. Reject duplicates, overlapping validity, dangling or forward supersession and inconsistent snapshots. Never reinterpret an old run using today's settings. No separate station, tag or status hierarchy is needed.

**Measures.** Sum logical calls once per call and requests, bytes and observed token counts once per attempt. Missing usage is null, displayed as “Not recorded”. Report known subtotals with coverage. Daily remaining and active seats are semi-additive across disjoint providers at one instant, never across time. Latencies overlap. Percentages, thresholds, ranks, `L/D`, `WeightedDragN`, `V_crit_kn` and `σ − |Cp_min|` are non-additive. Derive the minimum margin, Ncrit range, Pareto order, cap percentage and pick from their native grains. Count distinct supported unresolved findings. Never sum drag across candidates or join tokens through a many-row findings table.

### WingCouncilReport v1 wire schema

The following JSON Schema defines the outer discriminator and required collections. The grain table defines each member. `facts` is the ordered, tagged union of the events above, including the terminal event. Candidate and seat arrays contain immutable versions referenced by id. The strict reader also enforces the cross-row checks below.

```json
{
  "type": "object",
  "additionalProperties": false,
  "required": ["schemaVersion", "artifactKind", "runId", "consentId", "packetBlake3",
               "briefBlake3", "seed", "versions", "seats", "candidates", "facts"],
  "properties": {
    "schemaVersion": {"const": 1},
    "artifactKind": {"const": "wing-council"},
    "runId": {"type": "string"},
    "consentId": {"type": "string"},
    "packetBlake3": {"type": "string"},
    "briefBlake3": {"type": "string"},
    "seed": {"type": "integer"},
    "versions": {"type": "object"},
    "seats": {"type": "array", "maxItems": 3, "items": {"type": "object"}},
    "candidates": {
      "type": "array",
      "items": {
        "type": "object",
        "required": ["candidateId", "authors", "foilDslBase64Chunks", "sourceBlake3", "surfaceHash"],
        "properties": {
          "candidateId": {"type": "string"},
          "authors": {"type": "array", "items": {"type": "string"}},
          "foilDslBase64Chunks": {
            "type": "array", "minItems": 1,
            "items": {"type": "string", "minLength": 1, "maxLength": 1024}
          },
          "sourceBlake3": {"type": "string"},
          "surfaceHash": {"type": "string"}
        }
      }
    },
    "facts": {"type": "array", "minItems": 1,
              "items": {"type": "object", "required": ["factId", "kind"]}}
  }
}
```

**Identity and replay.** Internal dispatch uses a unique local acceptance id so two intentional runs can both be billed. For portable replay use deterministic run and consent references derived from canonical inputs and approved terms, with a local audit mapping to the acceptance instance. Use stable stage, roster, revision and event order independent of task completion. Buffer accepted facts by stable key, retain completed rows even on cancellation and serialize in dependency order. Preserve the authoring base hash when binding a report to a session. Use identical brief, base, versions, terms, seed, replies and replay clock for CLI/Studio comparison. Exclude only timestamps and durations from byte comparison.

**DATA-E.** Every compiled revision carries the exact FoilDSL bytes in `FoilDslBase64Chunks` (≤1,024 Base64 characters each), `SourceBlake3` and `SurfaceHash`. No mutable parallel geometry or hash-only candidate. Strictly read bounded JSON with depth ≤16, unique known fields, supported version/kind, finite typed values and valid links. Rebuild derived dispositions and reject inconsistency. `WingReportModels.VerifyAndDecodeFoilDsl` (`Core/WingDesign/WingReportModels.cs:167–212`) decodes, recomputes BLAKE3, runs `FoilSource.Parse`, requires `Geometry.Assess` status `Certified` and checks the parsed surface hash. Digest mismatch gives `WING-ARTIFACT-TAMPERED`, malformed content gives `WING-ARTIFACT-INVALID`. Neither changes authoring. Hashes detect inconsistency, without authenticating an external author.

Only an explicit `/wing promote <slug>` of a completed, eligible revision may reach preview, base-revision recheck and one undoable `AuthoringSession` commit. Stale or partial runs cannot commit. Every result retains `Tier2UnverifiedFor3dRans` (COMMIT-01). `/solve` requires its own COMMIT-05 consent.

### Settings migration (DM13, DM16)

[ADR-0019](../adr/0019-google-gemini-byok-and-settings-v2.md) owns the v1 reader, byte-for-byte `assistant.v1.bak`, atomic `assistant.json` replacement and future-version never-write rule. [ADR-0020](../adr/0020-compute-mediated-multi-model-rigor-council.md) records the operational dimensional choice. Gate both with write → reload → real consumer tests, including a changed historical profile, a newer failed eval, injected duplicate rows and identical rebuilt projections.

## 4. External contract verification and spike record

### Gemini Developer API · v1beta

**Verified from published contracts.** Compare Google's [generateContent reference](https://ai.google.dev/api/generate-content), [structured output guide for GenerateContent](https://ai.google.dev/gemini-api/docs/generate-content/structured-output), [REST discovery document](https://generativelanguage.googleapis.com/$discovery/rest?version=v1beta) (observed revision `20261220`) and [error guide](https://ai.google.dev/gemini-api/docs/troubleshooting). Target the Developer API. No Vertex credentials or SDK dependency.

**Verified negative wire spike.** Using curl, send the following synthetic request as JSON to `https://generativelanguage.googleapis.com/v1beta/models/gemini-4-carbon:generateContent` with an intentionally invalid `x-goog-api-key` value, no query and no project data. Observed HTTP 400, `error.status = INVALID_ARGUMENT` and `error.details[].reason = API_KEY_INVALID`. This verifies the authentication failure path only. No successful generation, token charge, model availability, concurrent delivery or .NET runtime behavior was established.

```json
{
  "systemInstruction": {"parts": [{"text": "Reply in JSON"}]},
  "contents": [{"role": "user", "parts": [{"text": "Return ok"}]}],
  "generationConfig": {
    "temperature": 0,
    "maxOutputTokens": 32,
    "responseMimeType": "application/json",
    "responseJsonSchema": {
      "type": "object", "additionalProperties": false,
      "properties": {"status": {"type": "string", "enum": ["ok"]}},
      "required": ["status"]
    }
  }
}
```

The 32-token synthetic probe is outside the product's 128–16,384 setting range. Production maps `PerRequestMaxTokens` to `maxOutputTokens`. Use one nonstreaming POST per attempt and a new request message with its own header. Temperature zero does not guarantee reproducible inference.

**Request boundary.** Validate the configured HTTPS origin with `ValidateEndpointUri`, preserve exact loopback only for testing and reject userinfo, path overrides, query and fragment (`ASSISTANT-ENDPOINT-QUERY` at lines 137–141). Full-match the raw id against `^[A-Za-z0-9._-]{1,128}$` with absolute end checking, rejecting whitespace including terminal newline, `/ ? # :` and pre-escaped input before normalization. Percent-encode one path segment using `Uri.EscapeDataString`. Refuse `ASSISTANT-MODEL-ID-INVALID` before I/O. Verify the final origin and literal `POST /v1beta/models/{modelId}:generateContent` target. Header only, never `?key=`. Reject control characters in keys. Keep OS TLS checks, redirects and cookies disabled, bounded decompressed read of 1,048,576 bytes and linked request timeout.

### Schema compatibility

**Verified emitter.** `Core/Assistant/AssistantResponseContract.cs:89–102,151–218` writes a single variant recursively. `AssistantService.cs:456,1011,1075–1076` supplies the schema to proposal and evaluation requests. A multi-variant root returns null. Stage selection must choose its single contract before rendering where possible. For null, use the existing explicit prompt contract, JSON MIME and strict local validation. Do not fabricate a permissive union or retry a rejected schema without authorization.

| Keyword | Current writer | `responseJsonSchema` JSON subset | `responseSchema` OpenAPI subset |
|---|---|---|---|
| `type`, `properties`, `items` | Objects, arrays, string, integer, number, boolean | Documented | Typed Schema equivalents, different representation |
| `required` | Required fields only | Supported | Supported |
| `additionalProperties: false` | Every object | Boolean closure documented | Absent from discovery `Schema.properties`, cannot preserve closure directly |
| `enum` | String literals, including singletons | Strings and numbers documented | String values with enum format |
| `anyOf` | Nested object alternatives and string-or-number | Listed | Listed, branch translation needed |
| `minimum`, `maximum` | Neither emitted. No length bounds emitted either | Numeric bounds documented | Numeric bounds listed |

Select `responseJsonSchema` as an embedded object, with `responseMimeType: "application/json"`. Omit `responseSchema`. Local validation always enforces closure, ranges, sizes, union semantics and business rules. **Flagged lifecycle risk.** Discovery marks `responseSchema` and `_responseJsonSchema` deprecated in favor of response format configuration. Its public `responseJsonSchema` description is internally inconsistent. The guide and discovery subset support this choice on paper.

**assume:** the selected Gemini model accepts this precise field combination and the rendered nested schemas at temperature zero. Confirm with an opted-in authenticated minimal request, then a real single-variant contract with nested `anyOf`, closure and enums, a null-schema eval case, and the live suite. Record sanitized success, block, usage and schema rejection. If false, block activation and revise only the Gemini projection and fixtures, considering `responseFormat` after a fresh spike. Never weaken local validation. **assume:** `gemini-4-carbon` and `gpt-6.3-astra` are available API ids. Confirm with live eval at each configured origin. A missing model leaves that seat unevaluated and requires a corrected selection.

### Parsing and failure mapping

Read `usageMetadata.promptTokenCount` and `candidatesTokenCount` into nullable input and output usage, respectively. Preserve `thoughtsTokenCount` separately through response, audit and report. Do not infer billing totals or expose reasoning text. Missing, invalid or negative counts are unrecorded. Keep known usage even when a reply is incomplete.

| Wire case | Local result |
|---|---|
| `finishReason = STOP` | Require one usable text answer at `candidates[0].content.parts[0].text`. Reject missing or ambiguous content, tool parts and malformed JSON as `MalformedResponse`. Validate the text as the exact requested contract. |
| `MAX_TOKENS` | `IncompleteResponse` with `ASSISTANT-RESPONSE-TRUNCATED`. Never consume partial JSON. |
| Safety, recitation, other non-STOP reasons or blocked prompt with no candidate | `IncompleteResponse` with `ASSISTANT-MODEL-REFUSED`. Missing structure without a block is malformed. |
| 400 | Recognized invalid-key reason → `AuthenticationFailed`. Other invalid argument/schema failures → `ProviderError`, no retry. |
| 401/403, 404 | `AuthenticationFailed` for auth/permission, `ProviderError` for unknown model. No retry. |
| 429, 500/503 and other 5xx | `RateLimitedOrQuota` with parsed Retry-After, or `ProviderError` retaining HTTP status. Apply §5 once. |
| 3xx, oversize, deadline, caller cancellation | `RedirectRefused`, `ResponseTooLarge`, `Timeout` or propagate cancellation distinctly. |

### Exhaustive dispatch audit at bf148800

**Verified.** These four transport branches currently distinguish two providers with conditionals. Convert each to explicit Anthropic, OpenAI-compatible and GoogleGemini arms with a refusing default `ASSISTANT-PROVIDER-UNKNOWN`. Reject unknown values before key access or transmission, including eval and settings entry points.

| Source under `src/CfdWorkbench.*` | Existing seam → required change |
|---|---|
| `Analysis/Assistant/ByokLlmTransport.cs:236` | Anthropic `x-api-key` plus version or bearer auth → add only `x-goog-api-key` on Gemini. Extend `HeaderSecretRegex` at 69–71 case-insensitively, including quoted header echoes. |
| Same file, 354 | `BuildTargetUri(Uri, AssistantProviderKind)` handles messages and chat completions → pass the validated model segment for Gemini. |
| Same file, 420 | Common writer already emits `model` and `max_tokens` at 416–417 → dispatch before those writes. Keep Anthropic's `SupportsNativeJsonSchema` allowlist local to its arm. Give Gemini its own projection. |
| Same file, 505 | Anthropic content or OpenAI choices → parse candidates, finish and usage explicitly, including incomplete responses (642–663). |
| `Persistence/Assistant/OsCredentialStore.cs:23,103–111` | `ProviderSlug` maps two names and throws on unknown → add `google-gemini` and surface a typed refusal at all public operations. |
| `Persistence/Assistant/AssistantSettingsStore.cs:426–517,537–654,768,818,972–985` | Version peek, profile load/save, audit and eval receipt parsers → explicit exact names, version-specific allowlists and pre-write enum checks. Never persist a numeric unknown via `ToString()`. |
| `Desktop/Assistant/AssistantSettingsDialog.axaml.cs:425–430,479,780` | Binary picker/default endpoint assumptions → typed three-way binding. No implicit fallback to Anthropic on unmapped selection. |

## 5. Cross-cutting controls

### Identity, consent and injection containment

- Seat resolution uses the latest integrity-checked passing live v3.0 result for the exact kind, canonical origin and ordinal model. A newer failed v3 blocks admission. `AssistantEvalSuite.cs:505–563` can preserve older v2 proposal access, so `ProposalsEnabled` alone is insufficient. Check again before every attempt. Remove an ineligible seat explicitly, never substitute a model. Resolve keys just in time. An origin change requires fresh authorization for that destination.
- Show exact packet bytes, `PacketBlake3`, named template versions, roster order, origins, frontier ids and receipt dates, coordinator and succession rule, output-token limits, the measured bytes of the packet and the statement that the app sets no size limit, physical and logical ceilings, and used/remaining UTC caps. Decline records the decision with zero sends. On each attempt derive the prompt only from the approved packet, stage template and eligible ledger projection. Recheck terms, origin, role, packet, rendered bytes and remaining credit. Any uncovered send fails with `WING-COUNCIL-CONSENT-MISMATCH`. A mismatched reply echo gives `WING-COUNCIL-STALE-PACKET` and sets that envelope aside.
- `AssistantService.cs:389–393` hashes `CanonicalWirePreview` while `ByokLlmTransport.cs:230–247` later serializes the provider body. For T3 serialize once, hash the exact UTF-8 JSON body into `PayloadSha256` and send those same bytes. Exclude secret headers. The app sets no size limit on either (commit `6d6d9267`, Ruling 399). A prompt is sent whole or not at all: if `PromptRedactor.RedactPayload` cut it, because a caller asked for a bound, stop the run with `WING-COUNCIL-PROMPT-OVERSIZE`. Preflight all stage inputs before fan-out. Never drop ledger rows to save bytes.
- Strictly validate reply JSON, closed ids, forbidden geometry/physics fields, grounded numerals (AI-03) and `Lab01CopyLint`. Redact all peer prose including titles, assumptions, rationale and repair reasons. Neutralize delimiter look-alikes via `BuildQuotedExcerpt` (lines 196–225), apply the visible 4,096-byte excerpt marker before assembly and wrap in `<<<CFDW_QUOTED_DATA kind="peer" id="…">>>` … `<<<END_CFDW_QUOTED_DATA>>>` with `UntrustedDataSystemInstruction`. Fences cannot prove model obedience. Revalidate every output independently. No model tool calls, direct edits, shell commands or solver launches.
- Assign α/β/γ by a seeded shuffle of stable input order. Scope blind ids to a generation. Strip provider/model identifiers from all forwarded text and metadata, including row keys. Keep the author map local. Enforce `author != reviewer` for every co-author both when projecting targets and validating findings. Stages 2–3 and the coordinator prompt contain no identity mapping. Reveal attribution only after adjudication to the user.
- Scrub active, URL-encoded and Base64 key forms plus header patterns before clipping any diagnostic. Use allowlisted codes instead of raw remote errors. Apply to UI, CLI, logs, audit, reports and crash diagnostics. No key enters settings, traces or prompts.

### Budget, idempotency, cancellation and quorum

For N accepted seats, `3N+1 <= 10` logical calls and `2*(3N+1) <= 20` physical HTTP requests. Two seats allow 7/14, three allow 10/20. A single retry is shared across timeout, HTTP 429 and 5xx. Honor Retry-After seconds or date clamped to 1–60 s. No retry for malformed output or cancellation. Do not inherit the live evaluation retry loop (`AssistantService.cs:993–1030`).

1. Exclude any ordinary seat with fewer than six requests left and the coordinator with fewer than eight. Recompute membership and terms before consent. A stand-in inherits the single remaining Stage 4 slot only within its disclosed provider headroom. Show that contingent two-request allowance separately and recheck it before dispatch. No cross-provider transfer of a daily allowance.
2. Serialize admission across CLI and Studio per store. Under a short exclusive lock, re-read limits, UTC day, receipt and key state, check cancellation and append a durable reservation for `(acceptance, stage, seat, attempt)` before sending. Count unresolved reservations conservatively. Append outcome by reference, never debit it twice. Maintain one logical audit record per physical attempt through this join. Refuse dispatch on unreadable budget state, duplicate admission or failed reservation. Recheck at midnight. A crash with unknown delivery never triggers automatic replay.
3. Reuse the attempt body on a permitted retry with a new ordinal. A remote timeout can still be billed twice. No exactly-once provider guarantee. Disable further retry layers. The [.NET 10 connection pool](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/ConnectionPool/HttpConnectionPool.cs#L443-L463) has internal retry paths. For council POSTs use exact HTTP/1.1 with content and no Expect-Continue ([HTTP connection](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnection.cs#L650-L660)). Verify physical requests with a counting loopback server under connection loss on both architectures. A handler invocation count alone cannot prove the bound.
4. On a second transient failure or permanent loss of credentials mark that seat unavailable for the run. Refused envelopes leave a seat seated. **3 → 2 → T2 → T1** means continue with a visible “2-model council (1 seat unavailable)” badge, then reuse the remaining seat's validated OPEN hypothesis with offline fill in the `ByokWingStrategist` report shape, else return `OfflineWingStrategist`. Factor out composition from `ByokWingStrategist.cs:133–184` to avoid another send. Below quorum send zero further requests. Before consent offer the existing separate strategy flow.
5. If the coordinator is lost before CONVERGE, elect the earliest remaining roster seat and record the transition. If the final slot was already spent or the successor lacks headroom, do not add a call. With quorum but no admissible convergence response, seal as stopped by refusal. Keep completed evidence.
6. Cancellation closes admission immediately, interrupts pending waits and HTTP, stops local compute within 2 s and drains completed events with an independent finalization token. Record the stage and possible billing. No partial geometry, implicit restart or automatic fallback on cancel. Export a partial ledger atomically. Duplicate terminal events and repeated promotion of the same report/revision against the same base must be harmless.

### Observability (IO1–IO12)

Use the existing `CfdWorkbench.Analysis.WingDesign` Meter and ActivitySource (`OfflineWingStrategist.cs:16–22`). Trace run → stage → call → attempt and compute. Emit on the normal path, including refusal and cancellation. Correlate audit by opaque local ids. Keep high-cardinality identifiers out of tags.

| Instrument | Kind and bounded tags | Operator question |
|---|---|---|
| `wing.council.runs` | Counter by outcome, seats, lean | How often does quorum degrade or a run stop? |
| `wing.council.duration_ms` | Histogram by outcome | How long did the run take? |
| `wing.council.calls` | Counter by stage, provider, result | Which logical calls failed? |
| `wing.council.requests` | Counter by stage, provider, retry ordinal | How many physical sends and retries? |
| `wing.council.call.duration_ms` | Histogram by stage, provider | Where is the delay? |
| `wing.council.tokens` | Counter by provider, direction in/out, observed only | What usage was reported? |
| `wing.council.findings` | Counter by dimension, severity, cited | What evidence did reviewers supply? |
| `wing.council.adjudications` | Counter by ruling, verified | How often did the guard refuse a ruling? |

Derive failure and retry rates from like-grain counters. Attribute bytes and separately reported thought tokens from attempt audit. Unknown prices and usage stay unrecorded. No prompt, reply, key, user, host or path in telemetry.

## 6. Four vertical delivery slices

**Phasing decision.** The Wave 4 delegation groups FR-190 and FR-191 together and separates the engine from CLI delivery. This combines Ruling 370 §2 phases 1–2 in slice 1, splits its phase 3 across slices 2–3 and keeps phase 4. It supersedes the proposal's intermediate OPEN-only demo for this plan. No incomplete council is exposed to users. Each slice requires red-first fixtures, automated end-to-end evidence and a human demo before the next dependency consumes it.

### Slice 1 · FR-190 + FR-191 · walking skeleton

Extend the existing single-provider settings and eval entry point to select Gemini, plus the real v2 store, `FrontierModelId` factory, DPAPI slot, service and transport. The active-provider projection keeps legacy features working while additional profiles coexist. Use a fixture store for profiles outside the simple selector until the full editors ship.

**Demo and tests.** Load a v1 fixture, save, inspect the byte-identical backup, switch among three profiles, evaluate each and remove one key. A loopback `HttpMessageHandler` captures method, target, headers and bytes and returns provider-specific replies. Exercise all three through eval v3.0. Keep the 15-item / 75-live-request baseline unchanged, with retries accounted separately. Fixture results cannot enable a real seat. Test unknown provider, fast override, newer file, simultaneous save, header leaks, 1 MiB boundary, grant revocation, and real credential isolation with disposable Windows targets. Only explicit billed opt-in tests the real provider. Unlocks isolated evaluated seat selection.

### Slice 2 · FR-192 + FR-193 · complete council service

Provide a callable preview → accept/decline → run → sealed JSON path through the real persistence, validators, four stages, compute and telemetry. Use a harness host in place of the future CLI and Studio adapters. Substitute deterministic provider replies only. The host accepts the same inputs and cancellation token as production.

**COMMIT-04 and FR-054.** Keep `WingStrategy` for stages 1–2. Register `AssistantProposalKind.WingCouncilReview` in `AssistantContracts.cs`, `AssistantResponseContract.cs`, `AssistantValidators.cs` and `AssistantContractInventory.cs`. Use a discriminated review root. The dispatcher reads stage and hash echoes, the evidence builder consumes findings, the guard consumes adjudications and proposed order, and provenance consumes fenced reasons. Require live product CIL getter reads for every root field in the Desktop inventory harness. No unread exemptions. Keep council-envelope tests outside `AssistantEvalSuite`.

**Demo and tests.** Replay the FR-148 brief with a cavitation veto, inspect β and β-r1, replay out of completion order, cancel during review and reload the partial report. Exercise full, lean, all-vetoed, unsupported self-dismissal, merge, injection, cap race, retry, quorum and tamper cases. Check that a large prompt is sent whole and that a cut prompt is not sent. Check 10 calls with one retry yielding 11 audits, and worst-case 20. Measure compute, cancellation and every meter against ledger counts.

**Q-eval.** Before any live comparison, freeze ≥5 briefs covering every discipline preset and pass thresholds in slice design. Version changes as new events. Run T1, each provider alone at T2 and T3 on identical packet inputs. One row per brief, strategy and provider/roster records guard pass, standing HardVeto count (zero required), weighted drag in N with Ncrit {2,4} range, critical speed in kn, minimum cavitation margin and guard-caught exploit count. Retain failures and absent picks. Compare two CI replays against the same recorded replies. Live mode needs separate opt-in consent. No superiority claim before a passing receipt. Unlocks both adapters.

### Slice 3 · FR-194 · CLI

Extend `assistant` profile, key, eval, active provider, roster and coordinator management without keys on command lines. `WingGoalSeekVerb` adds `wing council` with brief file or flags, `--seats`, `--coordinator`, `--seed`, `--store`, `--json`, `--out` and `--out-dir`. `wing explain` reads the new discriminator. Use the existing safe slug, reparse refusal, bounded 4 MiB + 1 read and exclusive temp-flush-rename discipline.

**Demo and tests.** Run `cfd-workbench wing council --brief brief.json --json` to preview with zero sends. Bind the pending preview locally to the complete consent terms and packet. Re-run with `--confirm-packet-blake3 <hex>` and identical terms. Reject stale or ambiguous previews even when the packet hash alone still matches. Export, reopen and explain the report. CLI harness tests use real parsing and files, replay transport, changed-origin refusal, partial export and exits 0 success/preview, 2 refusal, 5 I/O and 130 cancel. Unlocks a byte-level parity oracle for Studio.

### Slice 4 · FR-195 · Desktop

Build `AssistantSettingsDialog` provider cards, active selection, Council Roster and Coordinator picker. Show eligibility and caps, disable changes to busy seats. Route explicit `/wing council` through `CouncilConsentCard`, per-seat `StudioBusyCard`, `CouncilConvergenceCard` and `WingCandidatePane`. Present “Council pick”, “Runner-up”, “Ruled out”, expandable “Council debate provenance”, ranges with units and Table view. Show screening caveats, stale badges and no-pick, refused, empty, degraded and cancelled states. Reserve COPY-1780..1839, use §C5's COPY-1780..1823 and enforce LAB-01 and FR-020. Keep the spec's token and viewport rules.

**Demo and tests.** Set the roster, inspect the packet, decline with Esc, accept explicitly, cancel via `/wing council stop`, rerun, expand findings, preview and undo promotion. Use Release `WaitIdle`-settled Desktop tests with real controls and replay transport. Assert parity with CLI, no Enter-to-send on the heading, keyboard access, polite stage changes, reduced motion, named controls and text badges. Check Light, Dark and High Contrast at 150% and 200%, 1024 × 700 without clipping, WCAG 2.2 AA, input ≤100 ms, preparation notice after 250 ms, progress ≤250 ms and final card ≤200 ms. Unlocks user acceptance on both Windows architectures.

### Requirement and story trace

| Requirement | Story | Contract and failure oracle | Slices |
|---|---|---|---|
| MRC-01 | US-MRC-1 | §4 exhaustive dispatch rejects unknown kind before I/O | 1, 3, 4 |
| MRC-02 | US-MRC-1 | Gemini path, schema, usage and finish fixtures | 1 |
| MRC-03 | US-MRC-1 | Key isolation, scrubbing and hot removal | 1, 3, 4 |
| MRC-04 | US-MRC-2 | ADR-0019 byte backup and never-write tests | 1 |
| MRC-05 | US-MRC-2 | Active profile only, one consent and audit | 1, 3, 4 |
| MRC-06 | US-MRC-3 | Typed foil boundary refuses any fast id | 1, 2 |
| MRC-07 | US-MRC-3 | Live receipt admission and revocation at send | 1, 2, 3, 4 |
| MRC-08 | US-MRC-4 | Batch coverage, stale hash, oversize and per-attempt audit | 2, 3, 4 |
| MRC-09 | US-MRC-5 | OPEN compilation, citations and seeded replay | 2 |
| MRC-10 | US-MRC-5 | Metric links, merge, lean skip and tuned rows | 2 |
| MRC-11 | US-MRC-5 | Blind review, downgrades and measured successor | 2 |
| MRC-12 | US-MRC-5 | Conflict refusal, inventory readers and no-pick | 2, 4 |
| MRC-13 | US-MRC-6 | Request budget, takeover and zero-send fallback | 2, 3, 4 |
| MRC-14 | US-MRC-6 | Cancelled ledger and DATA-E tamper refusal | 2, 3, 4 |
| MRC-15 | US-MRC-7 | Meter coverage, explain and replay parity | 2, 3, 4 |
| MRC-16 | US-MRC-7 | Versioned Q-eval replay and claim gate | 2, 4 |

## 7. LOA conformance, residual risks and status

These are proposed implementation checks against [LOA Part VII](../../.claude/knowledge/layered-optimized-architecture.md). They do not certify an implementation.

| Criterion | Required evidence |
|---|---|
| C1 · Tier annotation | Every call initiator declares LOA-T3 and report metadata distinguishes strategy from fidelity. |
| C2 · Budget propagation | Trace one `BudgetContext` through each child call, retry, compute deadline and cancellation. |
| C3 · Receipt emission | Every call has an Activity and ledger receipt, including failures. |
| C4 · Typed boundaries | Stage-specific records. Fenced explanatory strings remain data inside validated fields. |
| C5 · Side-effect protection | Negative fixtures prevent direct tool, solve or geometry actions. |
| C6 · Idempotency keys | Duplicate admission, export and promotion tests exercise stable operation ids. |
| C7 · Fallback declaration | Each handler declares degradation or explicit refusal, including cancellation. |
| C8 · Pattern naming | Identify Deterministic Verifier, Adversarial Debater and Receipt Ledger on implementing types. |
| C9 · Anti-pattern absence | Review LOA Appendix C, especially model arithmetic, ambient authority, unbounded loops and raw messages. |
| C10 · Audit completeness | Join consent → calls → attempts → evidence → outcome without missing or duplicate debits. |
| C11 · Principal propagation | Boundary checks bind the requesting local principal, seat and model to each effect through opaque audit references. |

**Adversarial review inputs.** Security and Privacy must attack header echoes, identity leakage in peer prose and changes after consent. Distributed Systems and SRE must test a crash between debit and send, simultaneous stores sharing a quota boundary and lost connections. Data and Persistence must reconstruct a decision after profile changes. CFD and Test must challenge threshold polarity, missing evidence and replay ordering. UX and Accessibility must test refusal, attribution and cancellation. Enterprise, Patterns and Simplifier must challenge the extra stages against Q-eval. These checks remain with the non-author gate.

**Flagged risks.** A complete Stage 3 projection plus schema may exceed the context window of a model; its provider then refuses the request, and that seat's reply is lost for the stage. Measure real templates before enabling delivery. Shared priors can survive independent review. Blind ids reduce attribution cues without guaranteeing anonymity. Provider schema drift, actual latency, live billing and benefit remain open. A local file hash alone cannot establish provenance against wholesale replacement.

| Status | Handoff |
|---|---|
| **Completed** | Draft architecture, wire spike with bounded evidence, two proposed ADRs and four vertical slices. |
| **Remaining** | Independent review and Owner acceptance, then provider/settings, council engine and benchmark, CLI, Desktop. |
| **Best next action** | Submit the three documents to `@t3-pr42-lenses` for the Ruling 370 non-author gate before Owner acceptance. |
