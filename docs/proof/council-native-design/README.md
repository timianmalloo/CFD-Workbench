---
id: proof-council-native-design
title: "Proof of native delivery and source review"
type: doc
status: in-review
owner: "@timianmalloo"
tags: [council, proof, delivery, foildsl]
links:
  - { to: design-council-native-design, rel: relates-to }
  - { to: spec-council-native-design, rel: relates-to }
  - { to: decision-council-independent-review, rel: relates-to }
  - { to: proof-council-intent-rev4, rel: relates-to }
review-by: "2027-01-29"
summary: >-
  Reproduce provider message fidelity and exact source assessment offline, with fault controls and open release criteria.
review-suggested: []
---

# Native delivery and source review

**Evidence boundary** — Run `bash docs/proof/council-native-design/replay.sh` in Git Bash on the Windows development machine with its normal display. The focused tests use a fake HTTP handler behind the production serializer. They establish what was submitted at that boundary. They cannot establish provider acceptance or a model's design skill. The [original control](../council-intent-rev4/README.html) reproduces the narrow reply contract still used by the recipe strategist.

## Recorded checks

| Requirement | Negative control | Observed restored behavior | Confidence |
|---|---|---|---|
| N1–2 | Six original tests failed before separating fields. Omitting excerpts emitted two parts, the second empty. Independent Opus observation reproduced on all five wire shapes. | At f4bd033b the five decoded shapes preserved the native turn. Empty and null context emitted one part, populated context two. | Verified by local HTTP fixtures |
| N3–5 | Initial empty implementation failed five checks. An upper-only projection plant failed the sixth. | At a995bd37 Maui had a 2 mm leading outline radius. Corner and flat chord ratios were 19.6000% and 18.7768%. A twisted, cambered, independent-rail foil exercised another path. | Verified at sampled stations |
| N4–6 | Earlier sanitization stripped the final newline and retained a duplicate summary. A changed draft with its previous digest first passed the archive reader. | After correction the four stages kept the approved text and a novel prediction. The invalid draft stayed readable. A changed draft failed the reader. | Verified by the real council, synthetic model output |
| N6–7 | Before the UI change the rendered source-consent assertion failed. | At 6c26f29c the focused group passed 43 Analysis and seven Studio checks including the settle guard. One live Studio case was skipped. No live call or solver. | Verified for the named suites only |
| N4, N6–7 review states | At c6cadebe five focused checks were red: a refused closing answer and a run with no valid opening both ended as one state, the CLI text broke LAB-01, and Studio trimmed the designer's text. Three later plants (a missing challenge ignored, the stored state not verified, the recipe actions restored) each failed the check named for it. | `WingCouncilReport.ReviewOf` alone decides failed, partial or complete from the recorded facts (Ruling 413 D7). Below quorum is failed. Partial names each missing seat and stage. The engine seals it, the archive reader refuses any other claim, and Studio and the CLI read it. Every accepted answer and draft is kept. No state has a pick, a fallback or a recipe action. | Verified by fake HTTP and a fake Studio engine |
| N1, N7 mode (Ruling 413 D7) | At 11eb6ec0 four checks were red: `/wing run` ran the recipe loop on a brief with designer text after a failed review had spent the quota, no packet or report named a mode, and a restored session changed the words. Plants: the mode left out of the consent terms, the words sent under structured numbers only, a mode guessed for an older report. | The mode is chosen by the person, shown on the consent card, bound into the packet digest and stored. A changed mode is stale and sends nothing. Text without two ready seats is refused by name; `--structured-only` is the person's act. An older report reads not recorded unless its template proves the mode. | Verified by fake HTTP and a fake Studio engine |
| Reports read by main | The CLI build of main at acffa03f read four reports that this engine wrote (complete, partial, failed, structured). | Exit 0 for each. It prints the state code, such as SourcePartial, and drops the model answers and the mode without a word. Nothing is offered for promotion from a native report. | Verified by running that build |
| N1–2 privacy | On the build of 38e90d6a: an earlier message left in native mode; a path with a space left its tail; the packet showed a name and a key that the wire would have removed; the CLI and the card did not say what goes to whom. | No earlier message, repair text or blocking-issue text leaves in either mode, only counts. The card and the CLI show the exact outgoing words. One path rule serves the packet and the wire. The [privacy review](../../security/privacy-review.html) has the rows of the council. **Open: the retention, training use and region of each provider, a decision of the human before the first live run.** | Verified by fake HTTP and the CLI; provider terms not known |
| N6–7 peer evidence | On the same build a peer's answer could carry a line that looks like the local check, and a draft that the peers never saw left the review complete. A changed instruction under the old version now fails its pin. | The local check has a quoted block of its own kind. A withheld draft makes the review partial and is named. Text in a FoilDSL comment stays inside the quoted peer data of every later request. | Verified for delivery by fake HTTP. How a real model reacts to such text is not measured |
| N1, N7 the words stay (read of record, Ruling 413 D7) | Before: a number typed after the refusal dropped the words, ran the recipe and promoted a wing. `/wing strategize` did the same without the named choice, a reopened project lost words given by command or took a question for them, and a refused Apply was recorded as applied. | One rule: numbers change the numbers, only new words replace the words, and only `--structured-only` sets them aside, for that one command. A reopened project follows the same rule. Each act has its own check, and so have the account name, the delimiter and the session switch, whose plants no check had caught. | Verified by a fake Studio engine and fake HTTP |

## Record of independent challenges

The isolated Opus reader had only the change excerpts and results. Its first read identified the empty second part. Its second read accepted the bounded draft assessment and challenged the terminal disposition when every answer or the coordinator response was refused. The review itself grants no technical clearance. The challenge is reproducible at test revision ee71a4ac against the earlier implementation.

**Trust limits** — Source identity checks catch inconsistent bytes. They are not signatures. An untrusted archive cannot establish historical authorship or edit authority. Both Studio and CLI derive geometry locally for the supplied bytes. Model predictions are displayed as attributed claims. An invalid or unsupported candidate has no local performance evidence.

**Release remains distinct** — Require the canonical designer brief through the actual Studio version on main, full operating-point and manufacturing evidence, independent challenge of the exact candidate, explicit inspected promotion and undo. Current source proposals stay outside the legacy promotion ledger. The human controls separate live-provider, hardware and solve decisions.
