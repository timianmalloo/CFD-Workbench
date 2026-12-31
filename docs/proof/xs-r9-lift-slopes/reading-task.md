---
id: proof-xs-r9-reading-task
title: "XS r9: what to read from figure 17(a) of NACA TN 1945, for two readers who do not see each other's values"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r9
tags: [lift-slope, digitising, wind-tunnel]
links:
  - { to: proof-xs-r9-lift-slopes, rel: relates-to }
review-by: "2027-06-30"
summary: >-
  The list of curves, Reynolds numbers and columns that both readers of figure 17(a) of NACA TN 1945 fill in. It holds no reading. The rule of the study names a few values by eye, so a second reader does not open it first.
---

# XS r9: what to read from figure 17(a) of NACA TN 1945

**This page holds no reading. Second reader: do not open `README.md` of this folder, which names a few values by eye, nor any file of readings.**

**The figure.** NACA TN 1945 (Loftin and Smith, 1949), figure 17, part **(a), smooth surfaces**; printed page 68, page 70 of the PDF. `https://archive.org/download/NASA_NTRS_Archive_19930082618/NASA_NTRS_Archive_19930082618.pdf`. Four panels, one below the other. Upright: section lift-curve slope per degree, from 0.08 to 0.12, with a line at every
0.01. Along: Reynolds number in millions, logarithmic, from 0.5 to 10. Part (b), rough surfaces, on the next page, is not read.

**The Reynolds numbers:** 0.7, 1.0, 1.5, 2.0 and 3.0 million. Two symbols of a panel at 3.0 may stand a little to the right to stay apart; they count as 3.0. NACA 23015 has a symbol between 2.0 and 3.0: read it, and write its own Reynolds number.

**The curves, all 17** (two sections stand in two panels, and are read in both, as a test of the reading):

| Panel | Symbol and section |
|---|---|
| 1 (top) | circle 64-409; square 64₁-412; diamond 64₂-415; triangle 64₃-418 |
| 2 | circle 64₁-012; square 64₁A212; diamond 64₁-412; triangle 64₁-612 |
| 3 | circle 63₂-415; square 64₂-415; diamond 65₂-415; triangle 66₂-415 |
| 4 (bottom) | circle 0012; square 4412; diamond 4415; triangle 23012; triangle on its point 23015 |

**Two values for each curve and Reynolds number:** the centre of the **symbol**, and the height of the **line** that the report drew through that section's symbols.

**How.** Make a picture of the page at 4,000 pixels of width or more. Measure pixels, not by eye: for each panel take the heights of the grid lines at 0.08, 0.09, 0.10, 0.11 and 0.12, and scale between the two nearest, since the scan is slightly bent. Give the slope to 0.0001; aim at 0.0005.

**When it is not clear.** A symbol hidden by another: write `hidden` and, if a corner of it is visible, the value and `part`. A symbol or a line that cannot be told from its neighbour: leave the value empty and write `cannot tell`. Never fill in a value from the line, from a neighbour or from memory.

**The file:** CSV, one row for each curve and Reynolds number (85 rows, and the odd one of 23015), with the heading

```
panel,section,re_million,symbol_slope,line_slope,remark
```

Sections are written as `64-409`, `641-412`, `642-415`, `643-418`, `641-012`, `641A212`, `641-612`, `632-415`, `652-415`, `662-415`, `0012`, `4412`, `4415`, `23012`, `23015`. The second reader's file goes to `D:/Projects/CFD-Workbench-handoff/findings/xs-r9-figure-second.csv`; the first reader commits his own before he opens it.

**A second table, if there is time:** NREL/TP-442-7815 (Ohio State, NACA 4415, `https://www.osti.gov/servlets/purl/266691`), tables B2, B3 and B5 with the repeats of B4 and B6, clean, rows from -10 to 10 degrees: `table,run,alpha,cl,re_million`. File: `xs-r9-ohio-second.csv` in the same folder.
