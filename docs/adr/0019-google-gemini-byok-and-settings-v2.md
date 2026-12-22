---
id: adr-0019-google-gemini-byok-and-settings-v2
title: "ADR-0019: Google Gemini BYOK and assistant settings v2"
type: adr
status: accepted
owner: "@t28b-arch-multi-model-council"
phase: "architecture — /define-architecture (Wave 4, Ruling 370)"
tags: [adr, assistant, byok, gemini, credentials, persistence, migration, eval]
links:
  - { to: architecture-multi-model-rigor-council, rel: documents }
  - { to: spec-multi-model-rigor-council, rel: implements }
  - { to: adr-0018-hybrid-multi-section-wing-strategy-and-goal-seeking, rel: refines }
  - { to: design-byok-assistants, rel: depends-on }
  - { to: spec-guided-ai-assistant, rel: relates-to }
  - { to: rulings, rel: depends-on }
review-by: "2027-06-20"
summary: >-
  Add Gemini through the existing HTTP transport. Store one secret-free profile per provider,
  migrate v1 without losing its original bytes and require a typed frontier model for foil work.
---

# ADR-0019 · Google Gemini BYOK and assistant settings v2

**Accepted (Ruling 371) · 20 December 2026.** Owner decision pending independent review under [Ruling 370](../notes/rulings.md). Covers [MRC-01 through MRC-07](../specs/multi-model-rigor-council.md). The [architecture](../architecture/multi-model-rigor-council.md) records the dispatch audit and REST spike in §4.

## Context

At `bf148800`, `AssistantContracts.cs:97–101,125–168` defines two providers and one active endpoint/model tuple. `AssistantSettingsStore.cs:122–124` stores settings and the local audit separately. `OsCredentialStore.cs:23,103–111` derives Windows credential targets by provider. The current transport treats the second branch as OpenAI-compatible. Adding an enum value alone could send a Google key with the wrong authentication scheme.

The designer needs multiple evaluated profiles available together. All non-council features keep AI-04's single active endpoint, one consent and one audit record per call. AI-01 preserves offline operation on Windows x64 and ARM64. A notebook fast-model override must never become a foil-design model.

## Decision

### Transport and key boundary

Add `AssistantProviderKind.GoogleGemini` to the existing .NET 10 `ByokLlmTransport` using `SocketsHttpHandler` with no third-party SDK. Dispatch explicitly on all three kinds for target, authentication, request body, schema choice and response. Reject unknown kinds with `ASSISTANT-PROVIDER-UNKNOWN` before I/O, including settings, credential, CLI, Desktop and eval paths.

Use the validated HTTPS origin (default `https://generativelanguage.googleapis.com`), `POST /v1beta/models/{modelId}:generateContent` and only the `x-goog-api-key` request header. Validate the whole model id as 1–128 ASCII letters, digits, dots, underscores or hyphens before segment escaping. Never put a key in a URI. Retain redirect refusal, OS TLS validation, timeout and 1 MiB response ceiling. Carry system and user text separately. Apply JSON MIME, zero temperature, the configured output cap and `responseJsonSchema` when the writer provides a single shape. Validate every reply locally. Keep Gemini projection isolated from Anthropic and OpenAI-compatible serialization.

[Google's structured output guide](https://ai.google.dev/gemini-api/docs/generate-content/structured-output) describes object closure. The [discovery schema](https://generativelanguage.googleapis.com/$discovery/rest?version=v1beta) lacks `additionalProperties` on the OpenAPI `Schema` type. **Verified** with a synthetic invalid key, HTTP 400 can mean `API_KEY_INVALID`. **assume:** a live selected model accepts the emitted JSON subset. Confirm with the authenticated fixtures in architecture §4 before enabling it. Failure blocks that projection and requires a new spike.

Store, replace and delete the key only at `CfdWorkbench/BYOK/google-gemini` in the current user's Windows Credential Manager (DPAPI). Resolve it per attempt. Removal prevents new sends without restart. Refuse a changed destination until the user authorizes it. Scrub `HeaderSecretRegex` matches including Google headers and the active key's literal, URL-encoded and Base64 representations on all diagnostic surfaces. Never persist a secret in a profile, backup, receipt or report.

### ProviderProfileSet and model eligibility

The root protects **seat resolution**. The `cfdw-assistant` version 2 document has one `providers[]` entry per configured kind, with `providerKind`, `enabled`, `endpointUrl`, `frontierModelId`, optional `optionalFastModelId` and `dailyRequestCap`. Keep `perRequestMaxTokens`, `timeoutSeconds`, `showContextualTooltips` and `evalReceipts` at the root. `activeProvider` selects exactly one enabled profile when any are enabled. `councilRoster` is empty or contains 2–3 distinct enabled kinds in order. `coordinatorProvider` belongs to the roster or is absent with an empty roster. Derive its model from its profile. Allow a completely disabled offline state.

Persist the selected model spelling even while unevaluated. Only a validated factory can produce `FrontierModelId`. Both `WingStrategy` and all council requests require it through preparation and send. Provide no conversion from `OptionalFastModelId` and reject raw override bypasses. Check against every profile's fast selection and known fast-tier families, returning `WING-COUNCIL-NONFRONTIER`. Keep `Notebook/NotebookOrchestrator.cs:436–443` fast selection scoped to eligible non-foil requests on the active provider.

Ruling 370 names `claude-fable-5-2` (default), `claude-opus-5-5`, `gpt-6.3-astra` and `gemini-4-carbon` as curated choices. Availability requires provider confirmation. Custom ids require a passing live eval v3.0 for the exact tuple and the council contract checks when used there. Even curated council seats and the coordinator require a current passing live v3.0 receipt at consent and each attempt. Preserve existing single-provider feature gates. Never treat offline fixtures or an older v2 entitlement as council eligibility.

### History, cost and migration

Use one operational file set with current profile dimensions and immutable `EvalReceipts` keyed by receipt id, provider, canonical origin, exact model, suite version and evaluation date. Keep historical attributes frozen in the consent that used them. Derive eligibility from the latest integrity-checked matching live result. A later failure blocks that tuple. This dimensional choice (DM13) preserves the meaning of earlier calls at the cost of a latest-per-key lookup. A rebuildable index can accelerate it.

One physical proposal request consumes one unit of that provider's UTC daily cap, including council retries and missing usage. Count legacy consented rows by their recorded kind. Keep live eval's separate explicit billed consent and retry disclosure. `CountDailyRequestsUtcAsync` (`AssistantSettingsStore.cs:313–348`) currently counts all providers together and can return zero on I/O failure. Replace this admission path with provider/day accounting and serialized reservation across hosts. Unknown usage is “Not recorded”. Unknown quota state blocks sends. Do not infer spend from a token limit.

1. **Expand.** Retain strict v1 and v2 allowlists, secret rejection, ownership and reparse guards. Inspect version before mapping. For version >2, show safe readable fields and a read-only notice. Enforce Ruling 206's `never-write` on every save including eval persistence, even if save precedes load or another process replaced the file. Reject malformed or ambiguous input without guessing.
2. **Migrate.** Load v1 `assistant.json` in memory only. Map its kind, endpoint, model, fast id and cap to one enabled active profile, preserving limits, tooltips and every receipt. Start with empty roster and no coordinator. On first explicit save lock the store, recheck version and original bytes, create and flush a byte-identical sibling `assistant.v1.bak`, verify it, then atomically replace `assistant.json` from a validated, flushed sibling temporary file. Reuse only an identical backup. A collision, concurrent change or failed backup leaves the original intact. Never dual-write divergent current configurations.
3. **Contract.** Retire v1 reading only after one complete release with measured zero v1 loads via `assistant.settings.load{version}`. Missing telemetry cannot establish zero. For rollback preserve v2 separately and restore the verified original while writers are stopped. The backup cannot include later changes. Credential slots remain independent.

## Rejected options

| Alternative | Reason |
|---|---|
| `Google.GenAI` NuGet SDK | Adds a provider-specific dependency and another place to coordinate retries, exact bytes, errors and credential handling. The existing handler already owns these policies. |
| `?key=` authentication | Exposes secrets to URI logging and violates `ValidateEndpointUri`. |
| Overwrite the v1 provider slot on every selection | Loses concurrent seat resolution and races with single-provider calls. It cannot preserve an approved roster. |

## Consequences

The product owns beta API compatibility and migration recovery. Profiles can be disabled without deleting evidence. Multiple profiles increase possible expenditure, with a separate visible daily limit per provider. LOA-T0 resolves identity, validates and accounts for requests. LOA-T3 inference remains explicitly consented. The transport and audit boundaries implement P8–P11 and C2, C3, C5, C6, C10 and C11.

## Verification controls

- In slice 1, round-trip all providers through actual settings, credential isolation and loopback eval v3.0. Keep 15 items and 75 baseline live requests. Verify no wrong header, route or schema on any arm and zero sends for invalid ids or unknown enums.
- Test changed origins, removed keys, CR/LF, redaction of encoded errors, blocked/truncated replies, over-limit streams and missing usage. Require opted-in live evidence before claiming model compatibility.
- Exercise v1 → v2 twice, compare original bytes, inject backup collision and write failure, and race a future-version replacement against save. Verify no secret fields and no future-file mutation.
- Check every foil entry against fast overrides, revoked receipts and unavailable quota. Prove one active destination for non-council features with all configured profiles enabled.

## Amendment · 22 December 2026 (`XaiGrok` BYOK & 2–4 Seat Council Roster)

Extend `AssistantProviderKind` with a fourth explicit arm, `XaiGrok` (default origin `https://api.x.ai`, curated frontier default `grok-4.7`, DPAPI credential slot `CfdWorkbench/BYOK/xai-grok`). `ByokLlmTransport` dispatches `XaiGrok` explicitly to `POST /v1/chat/completions` with `Authorization: Bearer`, `temperature: 0`, `response_format: { "type": "json_object" }`, and `max_completion_tokens` (so visible output caps do not starve Grok-4 internal reasoning tokens, which are recorded via `usage.completion_tokens_details.reasoning_tokens` -> `UsageThoughtsTokens`). **Verified** via live HTTPS spike against `https://api.x.ai/v1/chat/completions` that an invalid xAI key returns HTTP 400 (`{"code":"invalid-argument","error":"Incorrect API key provided..."}`), which `ByokLlmTransport` classifies as `ASSISTANT-AUTH-FAILED`. For official OpenAI (`https://api.openai.com`, routed to `POST /v1/responses`), **Verified** via live HTTPS spike that `text.format: { "type": "json_object" }` validates `param="input"` (ignoring top-level `"instructions"`), so `ByokLlmTransport` serializes structured `[{"role":"developer",...},{"role":"user",...}]` messages inside `"input"` and enforces a transport-level `"json"` keyword guard across all `json_object` builders (`OpenAiCompatible` `/v1/responses` & `/v1/chat/completions`, `XaiGrok` `/v1/chat/completions`). `PromptRedactor` scrubs `xai-[A-Za-z0-9_-]{20,}` tokens, `FrontierModelId` refuses `grok-*-fast` / `mini` non-frontier models on foil paths, and `councilRoster` / `MultiModelRigorCouncil` admit `2..4` distinct evaluated frontier seats (`BlindCandidateId` extended with `δ` / `δ-r1`, preserving byte-identical 2- and 3-seat shuffles).
