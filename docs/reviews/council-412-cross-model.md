---
id: review-council-412
title: "Cross-model evidence and unresolved technical objections"
type: doc
status: in-review
owner: "@timianmalloo"
tags: [review, council, coordination, evidence]
links:
  - { to: decision-council-independent-review, rel: relates-to }
  - { to: coordination-council-412, rel: relates-to }
  - { to: rulings, rel: depends-on }
  - { to: proof-council-native-design, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  Evidence received from independent readers after the handover, with falsifiers, observed faults and the remaining acceptance boundaries.
review-suggested: []
---

# Independent review after the handover

**Scope** — Use [Ruling 412 D2](../notes/rulings.html) and the [excerpt protocol](../notes/council-independent-review.html). Each request carried selected source changes, precise questions and measured results. Claude Code 2.1.358 ran in a separate directory with restricted print mode, the tool list empty, strict MCP settings, no project settings, no slash commands and no persisted session. No model used the application's keys. No Grok runtime, installer or login was needed.

A read can raise an issue. Clearance still requires the named verifier and technical evidence. Treat a mathematical challenge to a threshold, an implementation fault and a request to waive evidence as three different things. Neither the Owner nor a model majority can convert a missing measurement into a pass.

## Findings by revision

| Round and reviewed revision | Challenge and falsifier | Evidence and disposition |
|---|---|---|
| RL r1c · c754ece9 | A different process may hold the display while the product accidentally requests the wrong power type. | The original allowed this plant. Cycle 2 on the retained handle detected it. Correct code passed both ambient states. Sonnet had repeated the previous four plants. Opus identified that the deliberately cleared cycle cannot itself demonstrate release. Other cycles still check release. |
| CN adapter · a14890ac | An empty context must not create an empty provider block. | The new tests observed two parts instead of one for absent excerpts on all five shapes. At f4bd033b the tests passed with one part for absent context and two for real context. |
| CN exchange · 6c26f29c | A wrong final challenge or no valid opening must be distinguishable from complete discussion. | Opus accepted the draft-only evidence boundary and objected to a release that reported success for both. Reproduction cases are pinned at ee71a4ac. No source promotion is cleared. |
| ST r2f · b71fff3c and 01144323 | An accepted value must survive setup. Signed negatives cannot become positive by dropping a character or word. | An independent Codex reader observed 22.1234567 become 22.123457 on the button and in the draft, after repeating the three earlier fault plants. The author reproduced this and preserved both 22.1234567 and 0.000000123456789 at 01144323. Opus raised en dash and word-minus cases. Mixed air and water belongs to ST r3c. |
| MS r2b · a43eb773 and d87c25b0 | The note called some low-determinant cells good across all measures. Can two indicators justify the claim? | No. The corrected text limits its claim to non-orthogonality and skewness and preserves two failed mesh checks. Sonnet accepted the narrower statement. The final wording at bc3236f8 uses the measured wing wall and names both thresholds. No drag calculation. Fresh reading of archived counts cannot repeat the unavailable geometry calculation. |
| OP r2a · eaa070e8 | Older records without a stored screen cannot assert enforcement. Counting all refusals would overstate stiffness refusals. | Two count plants produced 4 and 3 instead of 2. The corrected test and historical-reader checks pass. Opus found no objection to this bounded change. OP r2b still owns persistence of the rule. Verify resumed runs before generalizing to an entire history. |

## Receipt inventory

The excerpt identifiers below are SHA-256 prefixes for matching the local review receipts. Counts include input, cache creation and cache reads. Output is the harness-reported total. The full source excerpts and private session records stay outside the repository.

| Scope | Model | Packet | Input tokens | Output tokens | API duration |
|---|---|---|---:|---:|---:|
| RL and adapter | Opus 5.6 | b3ab8c53167c | 6,136 | 2,320 | 20.562 s |
| CN exchange | Opus 5.6 | 654036376a67 | 25,671 | 4,716 | 41.878 s |
| ST | Opus 5.6 | d021432e6575 | 13,636 | 3,338 | 30.568 s |
| MS | Sonnet 5.6 | 426fff1170f0 | 4,020 | 3,257 | 22.506 s |
| MS second excerpt | Sonnet 5.6 | 1e31a756505d | 6,364 | 2,204 | 16.148 s |
| OP | Opus 5.6 | ea9f297cbd70 | 4,501 | 1,597 | 14.286 s |

The CN excerpt exceeded the initial 16k planning estimate. Limit a repeat to the changed boundary and the failing oracle. Use the same fixed revision for both readers. Codex worker token counts were unavailable.

## Challenging an Owner objection

Name the exact disputed criterion and the revision. Provide a test another person can run, predicted result, observation, uncertainty and the smallest change in evidence that would reverse the conclusion. Ask a fresh verifier to repeat it. Record the decision as sustained, amended or withdrawn. An objection raised by Astra requires independent non-author technical clearance. No other veto changes. **No Astra veto was overturned in these reads.**
