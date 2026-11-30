---
id: proof-notebook-schema-refusal
title: "Proof: Notebook requirement-decomp refusal — validator contract never sent to the model"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: investigate
tags: [assistant, notebook, byok, validator, prompt-contract]
links:
  - { to: investigation-notebook-schema-refusal, rel: relates-to }
review-by: "2026-12-30"
summary: >-
  One probe reproduces the refusal and shows its cause. E1 runs the real requirement-decomp validator on a valid
  fixture with and without a root "schema" key. E2 builds the exact Notebook decomp payload and shows it names none
  of the fields the validator requires.
---

# Proof: notebook-schema-refusal

Run from the repo root (needs the .NET 10 SDK; no API key, no network):

```
dotnet run docs/proof/notebook-schema-refusal/probe.cs
```

`probe.cs` references `src/CfdWorkbench.Analysis`. It calls the production validator (`AssistantValidators.ValidateResponse`)
and the production payload builder (`PromptRedactor.RedactPayload`, `KnowledgeRetriever.LoadEmbedded`). It reads the
private `NotebookOrchestrator.TrustedDecompDirective` constant by reflection, so the directive text is the shipped text.

Observed 2026-11-30 (Windows 11 ARM64):

```
E1 valid          verdict=Shown reason=ok message=FoilReq 1.0 requirement decomposition validated.
E1 valid+schema   verdict=Refused reason=extra-field:schema message=Proposal refused: unknown field 'schema' is not allowed in requirement-decomp.
E2 knowledge available=True
E2 payload bytes=2300
E2 contains "foilReq"        = False
E2 contains foilReq          = False
E2 contains "provenance"     = False
E2 contains fieldName        = False
E2 contains valueDisplay     = False
E2 contains "summary"        = False
E2 contains foilreq "1.0"    = False
E2 contains allowed fields   = False
E2 contains schema           = True
```

E1 shows the root key `schema` is necessary and sufficient for the operator's exact message. E2 shows that the
only shape word the model gets is "schema" ("return strict JSON matching the requested schema"), and that no schema
is ever sent.
