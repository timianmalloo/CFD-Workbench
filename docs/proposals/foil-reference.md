---
id: proposal-foil-reference
title: "A quiet reference: what like wings measure"
type: doc
status: proposed
owner: "@timianmalloo"
tags: [proposal, reference, root-chord, thickness, editor, council]
links:
  - { to: kb-mwb-front-wing-measurements, rel: depends-on }
  - { to: kb-mwb-front-wing-ai-estimates, rel: relates-to }
  - { to: proposal-council-designer-intent, rel: relates-to }
review-by: "2027-03-30"
summary: >-
  Show the designer, and the council, how root over mean chord compares with sourced production wings. Context
  with a count and a date, never a limit, a score or a warning. Start with root chord in the editor and leave thickness out for now.
---

# A quiet reference: what like wings measure

**For the Owner. No product change has been approved.**

**Recommendation:** build (a) for root chord only. Do (b) after it, as one fact that no gate reads. Leave thickness out of both until a second brand has at least ten wings.

## (a) In the editor

One muted line beside the root chord, shown while that row has focus:

> Root chord 115 mm is 1.37 times the mean chord. Of 102 production wings, half lie between 1.26 and 1.39. Sources, December 2026.

- "Sources" opens the list of those wings with their links.
- It compares the ratio and not millimetres, because the ratio takes size and aspect ratio out. A like area or a like aspect ratio alone picks unlike wings.
- No colour, icon, percentile or word such as "typical", "normal" or "outside". It never enters the findings list.

**Where:** the row of `RootChordInput` in `Panes/PropertiesPane.axaml`. The numbers come from a small reader in `CfdWorkbench.Core/WingDesign`, beside `WingfoilOutlineCatalog`.
The CSV would ship as an embedded resource, as `CatalogData` does. **Size** (`Inferred`): one reader, one line of copy, one list, about 250 lines with tests, and a `DESIGN.md` copy row.

## (b) For the council

One entry in the packet: the quartiles of root over mean chord, the count, the date and the brands. **No median, and nothing in millimetres.** A model may cite it. No gate, score or veto reads it.

**Where:** `CouncilContextPacketBuilder.Build`, as its own field and **not** inside `wingfoilBenchmarks`. The OPEN prompt tells the models to *use* `wingfoilBenchmarks.sizingPrior`. A fact placed there would become an instruction.
**Size** (`Inferred`): about 40 lines with tests, and a new packet format version.

## The risk: the market pulls the design

A median next to an input invites a designer to move to it, and a model to choose it. The table is also only the makers who publish. How the text avoids it:

1. It gives a range and a count, and never "the average".
2. It speaks of the other wings, and never judges this one.
3. It appears after the designer has a value, and is never a default, a placeholder or a snap point.
4. The council text adds: "Describes products on sale. Not a target. A design outside it needs no defence."

## What would show that it helps

- **Editor:** show it to three designers. Each can say what the line means, and none reads it as a limit. If one changes a chord only to come inside the range, the line has failed.
- **Council:** run the same brief with and without the fact. If the spread of the ratio across the candidates shrinks, or their mean drifts toward 1.32, the fact pulls, and it comes out.

## What it must not carry

- **The AI-made estimates.** They were a median 7.7 % off on the ten wings that could be compared, and nearly always short.
- **Thickness, for now.** 35 of 44 values are one brand, and the page does not say where the maker measures.

## Questions for the Owner

1. Build (a) for root chord only, now, later or not at all? *Recommended: a small round after the current waves.*
2. May the product ship makers' names and numbers with links? They are facts with no copied text, but COMMIT-02 is yours to read.
