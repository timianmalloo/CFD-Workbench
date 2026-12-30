---
id: decision-council-independent-review
title: "Independent AI review using read-only evidence"
type: decision-note
status: accepted
owner: "@timianmalloo"
tags: [decision-note, council, coordination, evidence]
links:
  - { to: forensic-review-rev4, rel: relates-to }
  - { to: proof-council-intent-rev4, rel: relates-to }
  - { to: rulings, rel: relates-to }
  - { to: coordination-continuation-2026-12-30-codex, rel: relates-to }
  - { to: coordination-eight-waves-rev3, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  The human chose independent review from source excerpts and test results without installing a WSL reviewer. Records the first packet, its limits and the separate verification step.
review-suggested: []
---

# Independent review without a local model CLI

**Human direction, December 30.** Give the independent reviewer a read-only set of source excerpts and test results. Do not require a Grok install or sign-in inside WSL. No installation, login, uninstallation or change to the solver distro was performed as part of this review. Claude's handover reported an earlier installation.

This is the working method for a second opinion. It preserves Ruling 410 D2's Windows restriction and the existing veto holder. It does not change who can sign off a named round, reassign the LG r2 author or activate a model in the product. The application has a separate xAI provider path.

## What to send

1. State the question, exact source revision, operating conditions and what would falsify the result. Include line references, decisive excerpts, tests, failures, skips and a plausible counterexample. Remove secrets, personal paths, unrelated history and unapproved project data.
2. Give a fresh reviewer only that text. Use a channel without filesystem or tool permissions whenever available. Instructions alone cannot enforce isolation. Do not grant a writable checkout, expose keys or run a new external harness. An external disclosure still needs permission.
3. Ask the reviewer to identify the evidence behind each conclusion, the strongest counterargument, missing evidence and a check that could change the verdict. Supply a narrower follow-up excerpt when needed. A missing answer cannot pass a gate.
4. Keep the reply outside the material being reviewed. A separate verifier reproduces decisive findings locally against the pinned revision. Preserve unresolved objections. An advisory read cannot clear a required independent veto.

## First use • council response boundary

**Packet digest in plain English.** A separate GPT-6.2 Astra session received just the review task and evidence in its opening message. It used no tools. This was an observed text-only exchange, with no claim of OS-level isolation. The following is a compact record of the supplied material.

| Input at `b3f41186` | Supplied evidence |
|---|---|
| Authority | ADR-0020 limits models to typed proposals. The requested alternative allows full FoilDSL in an inert draft, while Workbench assesses evidence and the human controls promotion. |
| Source | CouncilContextPacketBuilder.cs:32 says “Honor brief targets first.” Lines 190–192 insert sanitized userPrompt. MultiModelRigorCouncil.cs:638 maps wishes onto admitted profiles and outline choices. |
| Refusal and measurement | AssistantValidators.cs:1734 checks `!allowedRoot.Contains(prop.Name)`. OfflineWingStrategist.cs:184 clamps the tip and :187–200 omits corner radii. MultiModelRigorCouncil.cs:1459–1471 takes local order. |
| Tests | Core 1,330, Analysis 679 and CLI 130 passed, 17 C# skips. Python 89 ran. No Desktop or provider call. The four-stage prompt fixture passed. |
| Counterexample | Both sanitizations matched. Soft ≤ 20%, four identical offline sources across wordings, no corners. A 2 mm leading corner certified at 19.6000% corner and 18.7768% flat ratio. First-field probes refused `tipStyle` and `foilDsl`. [Reproduction](../proof/council-intent-rev4/README.html) gives the fixed setup. |

**Outcome.** The reviewer endorsed excerpt-only review and blocked product activation pending proof of adapter fidelity, complete non-preset round trip, assessment identity, bounded parsing and refusal without authoring mutation. It called out selection bias in a shared packet. A separate test reviewer examined the proof and logs. The coordinator repeated the control with strict guards on missing candidates and both refusal reasons. No live capability or independent physical validation was inferred.
