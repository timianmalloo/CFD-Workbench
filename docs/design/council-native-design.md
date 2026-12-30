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
