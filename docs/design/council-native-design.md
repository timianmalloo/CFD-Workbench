---
id: design-council-native-design
title: "Designing with the full FoilDSL grammar"
type: design
status: proposed
owner: "@timianmalloo"
tags: [council, evidence, design, foildsl]
links:
  - { to: spec-council-native-design, rel: implements }
  - { to: architecture-council-native-design, rel: refines }
  - { to: design-wing-candidate-tip-and-taper, rel: relates-to }
  - { to: proof-council-intent-rev4, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  Trace the designer’s words through consent, provider text parts, blind review and a draft-only assessment.
review-suggested: []
---

# Designer-led council interactions

**Delivery boundary.** First make the full source and the model's answer visible, assess geometry and prevent spurious eligibility. A design with incomplete evidence remains available for inspection. Eligibility, shape comparison and promotion require their own passing proofs. Keep the historical recipe evaluator intact for runs without a designer turn.

## Surface list before implementation

| Surface | Change and executable oracle |
|---|---|
| Composer → WingBriefCompiler | Carry original text including whitespace. Keep the physical brief digest independent of phrasing. N1 |
| Packet → consent | Freeze redacted text once. Explain the shared packet and separate instructions, show redactions, versions and call ceilings. Refuse stale terms. N1–2 |
| AssistantService → PromptRedactor → ByokLlmTransport | Separate fixed system instructions, approved designer part and quoted context. Prove both OpenAI dialects, Anthropic, Gemini and xAI via captured fake HTTP. N1–3 |
| Stage → local validator | Use the versioned contract below, retain the original independent answers, validate binding and field set before use. N3–4 |
| Parser → geometry → report | Reuse FoilSource.Parse, Geometry.Assess, TipCornerState and placed upper and lower surfaces. Refuse identity mismatch and report invalid syntax without a recipe substitute. N4–6 |
| History → CLI → Studio | Read the same source and answer facts. Separate model statements and local assessments. Never substitute a hypothetical reviewer. N6–7 |
| Eligibility → authoring → compute | No source draft enters the recipe promotion path. Recheck gates at preview and commit, preserve undo and separate execution authority. N7–8 |

## Response decoration

Give each seat the entire approved user turn. Ask it to answer freely, including concerns, contrary recommendations or novel numeric predictions. Use a complete self-contained FoilDSL document for a design, or an empty source for commentary. Supply the stage, packet digest and a per-call challenge. Require one JSON object. The names below describe the envelope, never the wing.

| Field | Meaning |
|---|---|
| stage, packetBlake3, challenge | Echo the current binding exactly. A wrong or duplicate value refuses the response. |
| answer | Free model text, displayed as a quotation with seat and stage. No numerical grounding filter. |
| foilDsl | Whole declarative source in design rounds, empty for a discussion or review. A syntax error cannot invalidate an otherwise sound explanation. |

Open independently. Share blinded original contributions in collaboration. Retain the original and any new designs. Disconfirm with other seats and their actual local measurements. Converge with a single synthesis and exact, visible gaps. Do not invite an author to independently validate its own revision. A successful response alone supplies no evidence of independent clearance.

## Assessment and proof

A 20% limit stated as “less than” excludes equality. Divide corner chord and flat edge separately by root. Check both and show both values, even if rounding shortens the flat. Check the requested outline radius and upper and lower projection after placement. A thickness cap alone fails. An unnamed aspect or unconfirmed extracted preference stays unassessed. No model prediction is used to infer a force, threshold or score. Include a distinct non-preset fixture so a hard-coded Maui solution fails.

Run the pinned Release harness. Plant a changed user part, forged challenge, unsupported source, added score, stale digest and fabricated approval. Repeat decisive cases with a different model. Observe calls, requests, latency, token counts, failures and cancellation through CouncilTelemetry and per-attempt audits. No source or prompt in operational logs. Measure payload bytes on the actual adapter. A fake provider can establish outgoing text and local behavior only.

## Interaction direction

Keep Studio's existing single-column disclosure and report. Read the answers in parallel by seat and stage, then inspect a source. Give the full approved text a selectable region. Keep the assessment beside each attributed reply, with evidence gaps visible before details. Use theme brushes, keyboard scrolling and wrapping. Refusal, cancellation and draft-only are terminal states. No hidden promotion affordance. A discussion may end without a wing.

## Privacy analysis (LINDDUN-lite)

| Data flow / category | LINDDUN finding | Disposition | Control / rationale | Retention & rights path |
|---|---|---|---|---|
| The designer's written request, redacted, to two to four model providers (Anthropic, OpenAI-compatible, Google Gemini, xAI) | D / I / L: free text can hold a name, an e-mail address, a phone number or a client's project | mitigate | Basis: the person's own act for this one run, after a card or CLI preview that shows the exact outgoing words, each provider and its address. Purpose: the design review only. Secrets, saved keys, the account name, the machine name and local paths are removed. **Limit:** a path whose spaced name has no following separator or known file type can keep its tail (for example `C:\Work\Client Acme` or `/Users/jane doe/notes`); check the preview. Names of people, e-mail addresses and phone numbers are not removed, and the consent says so | The app keeps the words in the session of the project until the person deletes the project. What a provider keeps: **not known**, see the open decision |
| Structured numbers only: brief numbers, catalogue rows and baseline results | L: a load gives the mass of the rider and the kit | accept | Chosen by the person. The written request is held back. No name goes with the numbers | As above |
| Session context: turn, blocking-issue and repair counts, and one closed outcome word | D / U: earlier messages could leave without being seen | mitigate | Counts only, in both modes. No earlier message, repair text or blocking-issue text is sent. The consent says that the counts are sent | Not stored apart from the session |
| Answers and drafts of each model, passed to the other providers in later rounds | D / U: an answer can repeat the person's words to a provider | mitigate | The other providers have the same words by the same consent. Provider names, secrets and paths are scrubbed. A draft that scrubbing would change is held back and the review reads partial. The consent says that answers and drafts are passed on | As the first row, at each provider |
| Report file of the CLI (`--out`, `--json`) and the copy in the memory of Studio | D / L: answers and drafts in a file; answers can quote the request | mitigate | Written only where the person names a path. It holds the packet's hash and not the packet. Studio writes no report file today | The person deletes the file. The copy in Studio ends with the session |
| Assistant audit file and telemetry of a council run | D: words in logs | mitigate | Hash, sizes, token counts, model id, duration and codes. No prompt, answer or draft text | The private application folder of the user; telemetry ends with the process |
| Pending preview: words and packet in memory, two digests in `council-preview.sha256` | D: a declined request stays in memory | accept | Nothing is sent. The file holds digests only | Memory ends with the process; the next preview replaces the file |
