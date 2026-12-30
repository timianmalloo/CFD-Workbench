---
id: kb-mwb-front-wing-measurements
title: "What production front wings measure: root chord and thickness, one sourced row for each size"
type: knowledge
status: draft
owner: "@timianmalloo"
phase: knowledge
tags: [hydrofoil, front-wing, root-chord, thickness, aspect-ratio, benchmarks, product-specs]
links:
  - { to: kb-modern-wingfoil-benchmarks, rel: refines }
  - { to: kb-mwb-benchmarks-outlines-and-sizing, rel: relates-to }
  - { to: kb-hw-hydrofoil-disciplines-and-design-data, rel: relates-to }
review-by: "2027-06-30"
summary: >-
  116 rows from pages opened on 2026-12-30, 102 wings of six brands counted. Median root chord is 112 mm at AR 11 and
  more, 135 mm at AR 7.5 to 11, and 170 mm under AR 7.5. Thickness is known for 44 wings, and 35 of them are Sabfoil.
  Says what is not published, what a designer can learn, and what the table must not be used for.
---

# What production front wings measure

**Data:** [`front-wing-measurements.csv`](front-wing-measurements.csv), one row for one size of one model from one source.
**Script:** [`front-wing-stats.py`](front-wing-stats.py) prints every number below. **Pages opened:** 2026-12-30.
A second table, made by an AI assistant, is kept apart in [front-wing-ai-estimates.md](front-wing-ai-estimates.md). No number here comes from it.

## Result

The class is an aspect-ratio band, computed from area and span. Values are medians, with the quartiles in brackets.

| Class | Wings | Root chord, mm | Mean chord, mm | Root over mean chord | Thickness, mm | Thickness, % of root chord |
|---|---:|---|---|---|---|---|
| AR 11 and more | 29 | 112 (100 to 132) | 87 (77 to 97) | 1.32 (1.26 to 1.36) | 14.9 (14 to 17), n 9 | 12.1 (11.7 to 12.4), n 9 |
| AR 7.5 to 11 | 53 | 135 (118 to 157) | 98 (88 to 113) | 1.32 (1.26 to 1.41) | 16.7 (14.7 to 18.2), n 29 | 12.4 (10.6 to 13.7), n 29 |
| AR under 7.5 | 20 | 170 (153 to 187) | 123 (113 to 145) | 1.32 (1.27 to 1.35) | 18.4 (15.3 to 21.8), n 6 | 11.1 (10.4 to 13.1), n 6 |
| All | 102 | 136 (113 to 163) | 99 (87 to 119) | 1.32 (1.26 to 1.39) | 16.7 (14.3 to 18.3), n 44 | 12.1 (10.6 to 13.5), n 44 |

**Read these limits with the table.**

- **It is a sample of the brands that publish, not of the market.** Wings counted: Sabfoil 35, AXIS 36, Fliteboard 14, Cabrinha 8, AK 5, GONG 4.
- **Thickness is mostly one brand.** 35 of 44 values are Sabfoil. The brand medians are 12.4 % (Sabfoil), 11.8 % (GONG, 4 wings) and 10.4 % (AK, 5 wings).
- **The percentage is computed** as maximum thickness over root chord. No page states a percentage. It assumes that the thickest place is at the
  root (`Inferred`). If a maker measures over the raised centre where the fuselage joins, the section itself is thinner than the number says.
- **Some Sabfoil wings are sold twice** under two names with nearly the same numbers (the Balz Mueller and Blackbird lines). They count as two.
- **Fliteboard wings are for e-foils.** They carry a motor and a heavier board, and they are 11 of the 20 wings in the lowest class.
- **Areas are of two kinds.** Of the AXIS wings, 18 have an actual area and 18 a projected one, which is about 2 % smaller. The other makers do not say which they give.
- **"Chord" is read as root chord for 13 wings** (`Inferred`): AK Tracer, Cabrinha Prestige and Cabrinha Domani print only "Chord". Without them the ratio's quartiles are 1.26 to 1.37 (89 wings).
- **The eight AXIS Surge rows are counted, and no second reader has opened them.** They come from one retailer.
- Sources: 53 rows are a maker's own page; 28 are AXIS's own table, shown as an image by a retailer; the rest are retailers and one third party.

## A root chord of 115 mm, area 800 cm², span under 950 mm

Compare the ratio of root chord to mean chord. The mean chord is area over span, so the ratio takes size and aspect ratio out.

| Span | AR | Mean chord | Root over mean chord | Wings with a lower ratio |
|---:|---:|---:|---:|---:|
| 950 mm | 11.3 | 84.2 mm | 1.37 | 72 of 102 |
| 900 mm | 10.1 | 88.9 mm | 1.29 | 40 of 102 |
| 850 mm | 9.0 | 94.1 mm | 1.22 | 2 of 102 |

**It is ordinary.** Half of the 102 wings lie between 1.26 and 1.39. Under a span of about 880 mm the ratio falls below that range.

- **The 102 may be pooled over aspect ratio.** The median is 1.32 in all three classes, and the rank correlation with AR is -0.02.
- **The ratio does differ by brand:** the medians run from 1.25 (Sabfoil) to 1.41 (Cabrinha). No page gives a taper, so the ratio cannot be tested against taper. It is itself a measure of how the outline tapers.
- **Withdrawn:** an earlier version called 115 mm "short for its size". It compared this wing with wings of like area but AR 5.7 to 10, and so it compared aspect ratios.

## What a designer can learn

1. **Root chord follows area and span through one steady ratio.** The root is about 1.32 times the mean chord in every class. Half of the wings lie between 1.26 and 1.39.
   Choose area and span, and the usual root chord is nearly fixed. A ratio far from this is a choice of taper, not a mistake.
2. **Thickness: one maker's habit, and a floor.** Sabfoil's maximum thickness is a median 12.4 % of its root chord (35 wings). No published value is under 9.8 %.
   A market figure, a trend with aspect ratio, or the t/c of a section cannot be taken from this table.
3. **One maker held thickness while it grew span.** Sabfoil Leviathan Pro 1060, 1160 and 1260 are all 14 mm, on root chords of 110, 115 and 120 mm.

## What this must not be used for

- Not a limit, a score, a warning or a gate. A wing outside the range is not wrong.
- Not evidence of performance, strength or stiffness. The table holds no load, layup or test.
- Not a target. The median is what is sold by the makers who publish.
- Not matched to a rider, a speed or a material. A band mixes e-foil, surf and race wings. The table holds no rider mass, speed or carbon grade, and these set the area, the chord
  Reynolds number and the needed thickness.
- Not a section. Maximum thickness says nothing of its position, the camber or the nose.

## What is not published

| Brand | What was opened | Found |
|---|---|---|
| KT | Specification sheets for Solus, Halo and Instinct | Area, span, AR, a word for the camber, a word for the sweep. No chord, no thickness. |
| F-One | SK8 and Seven Seas pages | Area, span, AR, weight. No chord, no thickness. |
| F4, AXIS's own site, Cabrinha's own site, RRD's shop | Refused automated reading (HTTP 429) | Not read. AXIS and Cabrinha values come from retailers. Whether F4 publishes a chord is unknown. |
| AXIS | Retailers' copies of its tables | Chord, mean chord, areas, volume. No thickness. |
| Formula Kite class sheets | Found by search; the pages are gone, and that address now serves an unrelated site | They held chord and thickness with tolerances. Not used. |
| World Sailing scan reports | Two reports of 2024 | Only deviations from the mean in mm, not the thickness itself. |

No page that was opened gives the position of maximum thickness or a camber in percent.
**The one third-party list is not usable yet.** It gives "Front Wing Front section" in mm for six wings (12 to 16.8 mm) with no place or method. It is in the file and out of the statistics.
The same page prints a "Mast Chord" and a "Mast Thickness". Those are the mast, and they are easy to mistake for the wing.

## The web summary of 2026-12-30, claim by claim

| Claim | Finding |
|---|---|
| Mean root chord about 145 mm | **Near.** The mean here is 139 mm (102 wings). |
| Mean thickness about 12 % and 16 mm | **Could not be told for the market.** Sabfoil 12.4 % (35); two other brands 10.4 to 12.1 % (9). |
| AR 11 and more: root 80 to 115 mm | **Partly.** 16 of 29 are inside; 13 are longer, up to 173 mm. |
| AR 11 and more: 8.5 to 10.5 % and 9 to 12 mm | **Could not be told for the market.** 7 of 9 are thicker in percent and 8 of 9 in mm, but 8 of the 9 are Sabfoil. |
| AR 7.5 to 10.5: root 115 to 155 mm | **Partly.** 24 of 50 inside, 11 under, 15 over. |
| AR 7.5 to 10.5: 10.5 to 13 % and 12 to 18 mm | **Partly.** Percent: 12 of 27 inside. Mm: 18 of 27 inside. |
| AR 4.5 to 7: root 165 to 250 mm | **Mostly.** 9 of 13 inside, 4 under. |
| AR 4.5 to 7: 13 to 16 % and 19 to 32 mm | **Could not be told.** Only 3 wings have a thickness. |
| AXIS publishes maximum and mean chord | **Held**, through retailers' copies of its tables. |
| KT and F-One publish no root chord or thickness | **Held** for the five pages opened. |
| F4 publishes none | **Could not be checked.** |
| A measured 16.8 mm on the F4 Manta 750 | **The number is there; its meaning is not.** The page does not say where it was taken. |

## Values that disagree

- Where a page states an aspect ratio or a mean chord, it was compared with area and span. Four wings differ by more than 3 %: AXIS Spitfire 900, Sabfoil Leviathan 950,
  Sabfoil Blackbird 965 (states 8.3, computes 7.7), and F4 Manta 750. The Spitfire 900 differs in its mean chord too. The stated values are kept.
- Fliteboard Wave 850 C prints a root chord of 166 mm, 1.75 times its mean chord. It is the largest ratio, and it may be a misprint.
- AXIS Surge 740 prints 112 mm, more than the larger 780 (109 mm). It is kept as printed.
- Two sources of the AXIS Spitfire agree on every root chord. The second is kept and not counted.
- **Corrected in this repository:** the ART Pro 901 and 801 were listed with 93 and 86 mm. AXIS's table gives 95 and 91 mm; 93 and 86 belong to the 851 and the 751.
