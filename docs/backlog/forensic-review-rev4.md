---
id: forensic-review-rev4-backlog
title: "Rev4 backlog • preserving what the designer asked for"
type: doc
status: proposed
owner: "@timianmalloo"
tags: [council, forensic-review, foildsl, backlog]
links:
  - { to: forensic-review-rev4, rel: relates-to }
  - { to: architecture-entry, rel: relates-to }
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: proof-council-intent-rev4, rel: relates-to }
  - { to: coordination-eight-waves-rev3, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  Four proposed rows follow FR-316. They isolate loss at the response boundary, the ranking risk, the exact-request label and the missing comparison with unrestricted FoilDSL.
review-suggested: []
---

# Rev4 backlog

[Evidence and checks](../reviews/forensic-review-rev4.html) · [Local replay](../proof/council-intent-rev4/README.html) · [Existing work](forensic-review-rev3.html)

**Human triage required.** All rows are proposed. The active work on taper and corners, operating range, candidate repairs and solver reliability retains its existing identifiers. Priorities describe impact on the intended experience. No new P0 was substantiated. These rows start after FR-316. The next free number after this review is FR-321.

| ID | Kind | Priority | Scope and consequence | Evidence | Status |
|---|---|---|---|---|---|
| FR-317 | issue | P1 | Council proposal and compilation. A designer can request a wing the application can certify, yet a seat cannot submit that design through the available fields. | Replay.cs, AssistantValidators.cs:165–183 and 1729–1735, CouncilComputeBarrier.cs:311–319 | proposed |
| FR-318 | risk | P2 | Selection. A designer may read the local pick as endorsement of priorities that never entered the objective. | MultiModelRigorCouncil.cs:649–651 and 1459–1471, CouncilComputeBarrier.cs:269–280, CouncilConvergenceCard.cs:665–667 | proposed |
| FR-319 | issue | P3 | Consent copy. A tooltip promises the exact request when the view holds the shared packet. | CouncilConsentCard.cs:287–292 and 430, MultiModelRigorCouncil.cs:656–708, council spec A9.1 | proposed |
| FR-320 | todo | P2 | Evaluation. A prompt-preservation test alone can pass even when a more capable model cannot return an original shape. | MultiModelRigorCouncilTests.cs:97–221, proof-council-intent-rev4, FR-208 | proposed |

## 1. Contain loss of design intent

**FR-317 · Council and Core geometry · /define-architecture.** Depends on a human choice about ADR-0020 and COMMIT-04. Coordinate with CN r3b and FR-310. Show a named unsupported outcome for any requested feature with no reader. Evaluate a source-based candidate contract using the existing parser. Preserve consent, local thresholds and explicit promotion. The original and revised prompt must retain distinct wording. With a deterministic reply fixture, carry the certified non-preset counterexample from response to preview and re-open the same surface. Reject the 20.0% boundary for a strict limit. Do not let absent evidence or a hidden substitution result in a compliant pick. Validate with the [two measurements](../proof/council-intent-rev4/README.html), a non-template rail shape and a malformed source, through Studio and CLI. An extra three recipe fields alone cannot close this item.

## 2. Restore proof and explain selection

**FR-320 · Test Architect and AI Systems · /design-slice.** Depends on FR-317's candidate decision. Extend FR-208 with an input and output fidelity comparison. Replay the same clean, redacted, multi-turn and conflicting briefs across each adapter and the old and proposed response paths. Record every candidate admitted, rejected and transformed, all claims assessed or left open, calls, time and tokens. A dropped clause, changed accepted source, invented trusted number or replacement with a nearest preset must turn the test red. Include a previously unseen legal design. Keep a live, opt-in comparison distinct from transport fixtures.

**FR-318 · Studio, CLI and Council · /design-slice.** Depends on identifying measurable obligations and the agreed local selection rule. Display what determined the pick and which preferences remain untested. Compare two eligible, equally admissible fixtures whose local order differs from the model's preferred design. Both readers must show the actual winning criterion and the unmeasured preference. Reversing model prose alone must leave the local order intact. Tie the evidence to the assessed revision. CN r3e handles a specific override, not every design preference.

## 3. Clarify the consent surface

**FR-319 · Studio · /implement after copy approval.** No dependency on the design expansion. Match the tooltip to the batch-consent rule. Use a captured multi-stage fixture to show the exact shared packet, distinguish fixed instructions and later additions, and verify the displayed byte count against that packet. Inspect both mouse and keyboard discovery. Fail if the packet alone is described as the complete provider request. Retain cause, size and provider on refusal under CN r2b.

**Carry forward** — FR-091, FR-208, FR-229, FR-310 and FR-313 keep their original work and history. The eight-wave plan remains the authority for its assigned rounds. No remote issues, new joins or approvals follow from this list.
