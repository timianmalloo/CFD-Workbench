---
id: kb-mwb-front-wing-ai-estimates
title: "Front-wing estimates made by an AI assistant: kept as leads, and tested against sourced values"
type: knowledge
status: draft
owner: "@timianmalloo"
phase: knowledge
tags: [hydrofoil, front-wing, estimates, unsourced, leads]
links:
  - { to: kb-mwb-front-wing-measurements, rel: relates-to }
  - { to: kb-modern-wingfoil-benchmarks, rel: relates-to }
review-by: "2027-06-30"
summary: >-
  Estimates and not measurements. 23 series of AXIS, KT, F-One and F4, one line for a series. Good as a list of
  questions and links. Not good as numbers: on the ten wings that could be compared the root chord is a median 7.7 percent off,
  almost always short. Its thicknesses could not be tested at all.
---

# Front-wing estimates made by an AI assistant

**These are estimates. An AI assistant made them for the human on 2026-12-30. Nothing here was measured.**

- **Good for:** a list of series to look up, links to open, and questions to ask a maker.
- **Not good for:** a dimension, a statistic, the editor, the council, or any comparison with a design.

**Data:** [`front-wing-ai-estimates.csv`](front-wing-ai-estimates.csv). Every row carries the label. The sourced table is
[front-wing-measurements.md](front-wing-measurements.md), and the two are never mixed.

## How far off is it?

The table gives a range for a series, not a value for a size. To compare one size, a straight line in span joins the two ends of the range. That line is ours
(`Inferred`), so part of the error is the line's. Run `front-wing-stats.py --estimates`.

| Root chord | Wings | Median error | Largest error | Direction |
|---|---:|---:|---:|---|
| Series that the table marks as estimated (Fireball, ART V2) | 10 | 7.7 % | 12.9 % | 9 of 10 too short |
| Series that the table says rest on a source (Surge, Spitfire) | 16 | 2.6 % | 10.1 % | mostly too short |

- Two of the ten lie outside the table's own range: ART V2 999 (135 mm, range ends at 132) and Fireball 880 (93 mm, range starts at 95).
- **All ten are AXIS.** For KT, F-One and F4 no sourced root chord was found, so for them it cannot be told.
- **Thickness: no comparison is possible.** No wing of the table has an independent sourced thickness. In all 23 series the three thicknesses in mm are only chord times percent,
  within 0.15 mm. They carry no information beyond the percent, which names no source.

**Verdict:** a median error of 8 % is about 9 mm on a 115 mm chord. That is as large as the step between two sizes. Do not show these estimates anywhere in the product, also not for a series with no source.

## The values that claim a source

| Claim in the table | Checked |
|---|---|
| AXIS Surge 128.6 mm (109 to 142) | **Mostly holds.** A retailer's table gives 109 mm for the 780. Its eight sizes average 127.0 mm. With 142 mm for the 1240, which that table lacks, the average is 128.7 mm. |
| AXIS Spitfire 1100 = 160 mm | **Holds**, in two sources. |
| AXIS Spitfire 620 = 127 mm | **Not found.** No page opened gives the 620. |
| AXIS Tempo 1090 = 118 mm | **Not verified.** A search excerpt gave 117.5 mm. The page itself was not opened. |
| F4 GP Manta 134.5 mm (116 to 151) | **Not verified.** F4's site refused automated reading. |
| F4 GP Manta 750 = 16.8 mm | **The number exists, its meaning is not known.** A third party prints it as "Front Wing Front section". |

## Its extra columns: which are worth a source

- **Purpose: yes, and easy.** Makers state it in words. The sourced table has a short field for it.
- **Camber: worth asking for, as the maker's word.** KT prints one for each size ("Reflex", "Medium Camber Back", "MC mid bias"). The table's KT wording agrees with those sheets where they were opened
  (Solus, Instinct). For the other brands the camber text names no source, and no page gives a percentage.
- **Position of maximum thickness: useful, and not published.** It matters for the pressure on the nose and for the spar. No page that was opened states it. It would need a scan or a maker's answer.
