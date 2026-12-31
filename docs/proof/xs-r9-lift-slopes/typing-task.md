---
id: proof-xs-r9-typing-task
title: "XS r9: the ordinates of 15 sections to type from NACA TN 1945, for two typists who do not see each other's values"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r9
tags: [ordinates, typing, wind-tunnel]
links:
  - { to: proof-xs-r9-lift-slopes, rel: relates-to }
review-by: "2027-06-30"
summary: >-
  The pages, tables and form for typing the printed ordinates of the 15 sections of NACA TN 1945 twice. It holds no value. It is used only if the CFD lens lets the study take the tunnel's own sections.
---

# XS r9: the ordinates to type from NACA TN 1945

**This page holds no value. Second typist: do not open any other file of this folder; `sections.py` holds some of these numbers.** Wait for the word of the coordinator: the CFD lens has not yet said that the study takes these sections.

**The source.** `https://archive.org/download/NASA_NTRS_Archive_19930082618/NASA_NTRS_Archive_19930082618.pdf`, tables I to XV:

| Printed page | Page of the PDF | Tables and sections |
|---|---|---|
| 18 | 20 | I 64-409; II 64₁-412; III 64₂-415; IV 64₃-418 |
| 19 | 21 | V 64₁-012; VI 64₁A212; VII 64₁-612 |
| 20 | 22 | VIII 63₂-415; IX 65₂-415; X 66₂-415 |
| 21 | 23 | XI 0012; XII 4412; XIII 4415; XIV 23012; XV 23015 |

**Order, if time is short:** the 13 cambered sections first, XII, XIII, II, XIV, XV, then I, III, IV, VI, VII, VIII, IX, X; the two symmetric ones, V and XI, last.

**How.** Type from a picture of the page at 2,500 pixels of width or more. Do not use the text layer of the PDF: it is wrong in many places. Type each number as it is printed, in percent of the chord, with its sign and all its decimals. Never correct a number that looks wrong; write what is printed and a remark.

- The upper and the lower side have stations of their own. Both are typed.
- In tables XII to XV the last station, 100, stands twice: once with an ordinate in brackets, once with 0 or a dash. Type both rows; the remark is `brackets` for the first and `second 100` for the second. An ordinate printed as a dash stays empty, with the remark `dash`.
- The radius of the leading edge, the slope of the radius and, in table VI, the radius of the trailing edge are typed too, one row each, with the side `le_radius`, `le_slope` or `te_radius` and an empty station.
- A digit that cannot be read with certainty: give the likely one and write `unsure` with the other one.

**The form:** CSV, with the heading

```
table,section,side,station,ordinate,remark
```

`side` is `upper` or `lower`. Sections are written as in `reading-task.md`: `64-409`, `641-412`, `642-415`, `643-418`, `641-012`, `641A212`, `641-612`, `632-415`, `652-415`, `662-415`, `0012`, `4412`, `4415`, `23012`, `23015`. Rows stand in the order of the table, the upper side first.

**A check on the own typing, before handing over:** along each side, the second differences of the ordinate should change smoothly behind 5 % of the chord. A jump is looked up in the picture again. It is a help to find slips, and no reason to change what is printed.

**The file of the second typist:** `D:/Projects/CFD-Workbench-handoff/findings/xs-r9-ordinates-second.csv`. The first typist commits `ordinates-first.csv` in this folder before he opens it. The two are compared by script, and each difference is settled in the picture.
