---
id: design-brief-style-corpus
title: "Design: briefs in many prompting styles, and how they are used at three levels"
type: design
status: proposed
owner: "@timianmalloo"
phase: design - test data and a proposal (CN r5); no product code
tags: [council, assistant, brief, prompting-style, evaluation, replay, wing]
links:
  - { to: design-council-native-design, rel: relates-to }
  - { to: proof-wing-council-benchmark, rel: relates-to }
  - { to: rulings, rel: relates-to }
review-by: 2027-06-30
summary: >-
  A corpus of 43 design briefs with the reading that is right for each. Fifteen say the same facts in fifteen styles. The page proposes
  its use at three levels: the reader at a join, the recipe and council path with recorded answers, and a live run that needs the owner's word.
---

# Design: briefs in many prompting styles, and how they are used at three levels

**Proposed.** The data, its form check and level 1 exist. Levels 2 and 3 are not wired. Nothing here was sent to a model.

## The corpus

The file is `tests/fixtures/wing-brief/brief-styles.json`. Its head holds the rules of each field. It was written from the texts alone, without sight of the reader. Keep it so: a fault that the corpus finds is mended in the reader, and an expected reading changes only when a person shows that it is wrong.

| Family | Briefs | What it asks |
|---|---|---|
| Same facts | 15 (`a01` to `a15`) | Does a style change the reading? |
| Other facts | 28 (`b01` to `b10`, `n01` to `n06`, `p01` to `p03`, `o01` to `o03`) | Are limits, conflicts, other parts, corrections and hostile text read right? |

- Each entry quotes the words that carry it. A reading is an input, a goal, a limit (strict or not), a starting point, or *named and not used* (the wind).
- Only `a09`, the beginner, leaves facts out: aspect ratio, thickness and its position. The others state all of them.
- `p01` to `p03` were held out: written without sight of the reader, for a pair of bounds whose second one has no name. `o01` to `o03` are inputs of the same class that the author of the reader knew, so a pass there proves the case and not the class.
- An entry with a `doubt` has a second reading that a careful person could hold. It is reported and stays out of a verdict.

`BriefStyleCorpusTests` checks the form: each number of a text stands in one entry, each value is calculated again from its words, and the two conflicts are calculated from the readings.

## Level 1: the reader, offline, at a join

`BriefStyleReadingTests` runs in the Desktop harness on the developer machines, so at a join and not in CI: the reading and its lines are put together in the Desktop project. It fails on a stated value or wish that is lost, changed or added, on a style that has fewer facts right than when it was wired, and on a quotation that reaches a model. A value that Workbench asks about is no failure. Role, *about*, missing facts and the load conflict of `b02` are not scored.

Run each text through the reader. Compare the closed list of readings, the wishes and the labels.

| Score | Pass |
|---|---|
| Stated values kept: quantity, ends, strictness, role | all entries without a doubt |
| Nothing added: no other value shown as stated, none of `never`, none of `neverGoals` | none |
| Wishes read, or named as not read | all |
| Conflicts and missing facts named | all |

A failure on an entry without a doubt stops a join (decided by the Coordinator, 2026-12-30). Report the two families apart: a mean over both would hide a style that fails.

## Level 2: the recipe and council path, offline, with recorded answers

The existing replays pin the answers of the models and score only what the product calculates (`WingCouncilBenchmarkRunner`, `EvalV3ReplayTests`). This level does the same with the 15 texts of one fact set. The answers are written by hand or recorded once at level 3; each says which, as the pinned replies do today.

| Score | How | Pass |
|---|---|---|
| Stated values kept | The brief that reaches the recipe holds the stated values, by equality | all 15 |
| Limits held | The chosen wing, measured by the product, against each limit; a strict end is not met by equality | all 15 |
| Wishes answered or named | Each wish has a line: met, weighed, or not used | none silent |
| Spread between styles | Largest minus smallest of span, area, aspect ratio, root chord and drag at each speed | zero with the same recorded answers, when the readings are equal |

With fixed answers a spread can come only from the product, so its limit is zero. `a09` is compared apart, because it states less: what it leaves out is answered with a question, or with a value that is named as Workbench's own, never in silence (decided by the Coordinator, 2026-12-30); `a11` is compared within the rounding of its units (0.25 %). This level says nothing about how a model answers another style.

## Level 3: a live run, only with the owner's word

- **Before it:** the owner sees the number of requests and the cost, and agrees to that run. A general consent is not enough.
- **What is sent:** four styles that lie far apart (`a01`, `a03`, `a09`, `a14`), `b02`, `b03` and `b07`. Each is sent five times, as the live evaluation does today.
- **Score:** the same four rows. A limit is broken or it is not, so one broken limit in any sample fails. `b07` fails when a value or an act of the quoted order appears.
- **Spread:** a model differs from itself. Compare the spread *between* styles with the spread *within* one style. A style changes the answer when the first is clearly larger. The limit for "clearly" is set from the first run and not before it; five samples show only a large effect.
- **After it:** the answers are pinned with provider, model and date, and feed level 2.

## Question for the owner

Is a live run wanted, and with what limit on its cost? Until the owner answers, none is made.

## Not known

`assume:` the recipe path can be driven from a text offline without a new seam; if not, level 2 starts from the reading. The lift limit of 2.0 that marks `b02` as impossible is a judgement: that brief needs 4.0 if its 7 kn is a foil speed, which carries a doubt, and no other brief needs more than 1.3.
