---
id: proof-council-live-run-2
title: "Second live council run: the pass rule, written before the run"
type: proof-pack
summary: "The second live run of the design council passes when the four named models all answer in the three rounds, at least one draft is certified, and one closing answer exists. A small program applies the rule to the stored report; the first run fails it."
status: active
owner: "@cn-r7"
phase: validation
tags: [council, wing-design, live-run, evaluation]
links:
  - { to: adr-0020-compute-mediated-multi-model-rigor-council, rel: depends-on }
  - { to: rulings, rel: depends-on }
---

# Second live council run: the pass rule

Written on 2026-12-31, before the run. The Coordinator makes the run, with the brief of the first run. No result stands here yet.

## The terms of the run

| Term | Value |
|---|---|
| Models | claude-fable-5-2 (coordinator), gpt-6.3-astra, gemini-4-carbon, grok-4.7 |
| Mode | the written request, with full FoilDSL answers (`native-source`) |
| Money stop | 25 dollars (`--stop-at-dollars 25`). It is never passed, by the list prices. When the rest cannot carry another round, the council closes with what it has; this rule is then not passed. |
| Allowed for all live councils together | 50 dollars, by the word of the human (Ruling 442, part D4). The first run cost about 6. |
| Build | the commit on main: not known yet; the Coordinator names it before the run |

## The rule

The run counts only when it is a run of its own, a native review, and a council of the four models above. It passes when all
three hold:

1. Every model answers in each of the three rounds: open, collaborate, disconfirm.
2. At least one draft is certified by the local geometry check.
3. There is one closing answer, from the coordinator or from the model that took the role.

A person may drop a slow model. That is no error of the run, and the program says so with the name of the model. It is still
not a full council, so this rule is not passed (exit 2).
A run that ends at the money stop before all three rounds, or before the closing answer, does not pass either.

The rule says nothing about how good a wing is. A certified draft is valid geometry. Its performance is not assessed here.

## What is counted for each model

- Certified drafts before a mend and after, and how many mends that took. This shows whether the new instruction works,
  or only the repair.
- Changes that a mend made outside its fault, each by name.
- Cut replies, the longest reply in tokens (thinking included), the share of thinking, the longest wait, the longest wait
  for the first text, and the cost by the reported usage. The lengths replace
  the assumed ones in `CouncilModelTable` (60,000 for Claude Fable 5.2, 16,384 for Gemini 4 Carbon).

## Apply it

```
py -3.15 docs/proof/council-live-run-2/check.py <council.json>
py -3.15 docs/proof/council-live-run-2/check.py --self-test
```

Exit 0 is a pass, exit 1 is not, exit 2 is not a pass only because the person dropped a model. The self-test holds the made
records that an earlier form of this rule let through: a council of two models, one from numbers only, and the first run itself. The report of the run stays out of the repository, because it holds the words of the brief.

## The first run under this rule

It fails, as it should. Claude Fable 5.2 answered in no round and Gemini 4 Carbon only in the third, because our own limit cut
their replies. One of four drafts was certified. Nobody closed.

| Model | Drafts | Certified before a mend | Cut replies | Longest reply (tokens) |
|---|---|---|---|---|
| claude-fable-5-2 | 0 | 0 | 4 | 16,384 |
| gpt-6.3-astra | 2 | 1 | 0 | 4,780 |
| gemini-4-carbon | 0 | 0 | 2 | 8,192 |
| grok-4.7 | 2 | 0 | 0 | 81,914 |

The three failed drafts are fixtures of the check `CouncilLens_TheThreeFailedDraftsReplay`: each fault is named, and a mend by
the three rules of the instruction certifies each of them.
