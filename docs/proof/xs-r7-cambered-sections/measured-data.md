---
id: proof-xs-r7-measured-data
title: "XS r7: measured lift and drag of cambered sections near the Reynolds numbers of a wing foil, and a proposed check"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r7 (Ruling 430)
tags: [section-drag, wind-tunnel, water-tunnel, cambered-section, turbulence, validation]
links:
  - { to: proof-xs-r7-cambered-sections, rel: relates-to }
  - { to: rulings, rel: implements }
review-by: "2027-06-30"
summary: >-
  The best measured set found is the Eppler 387, 9 % thick and cambered, in two low-turbulence tunnels with tables, a measured contour and a
  stated drag uncertainty, at Re 1e5 to 5e5. NACA 4412 in water exists at Re 0.55e6 to 1.49e6, but its drag repeats only within about 20 %.
  A check against the first is proposed, with the second for lift alone. Nothing was run.
---

# XS r7: measured lift and drag of cambered sections

**Result.** Measured data that can judge a section drag to a few per cent exist for one cambered section of the right thickness at Re 1e5
to 5e5: the Eppler 387. At Re 0.7e6 to 1.5e6 the best data are Langley plots of NACA 4412 and NACA 64-409. In water there is one table, NACA
4412; its lift can be used and its drag cannot judge 3 %. No measured drag was found for an Eppler hydrofoil section (E817 and its kin),
for NACA 63-412 or 64-210 below Re 3e6, or for any section of the product.

Every figure below was read in the document itself on 2026-12-30. Nothing was compared with the product or with XFOIL.

## The sources

| Section | Source | Re | Flow and method | Turbulence | Form | Can it be used? |
|---|---|---|---|---|---|---|
| **Eppler 387**, 9 % thick | Selig and McGranahan, NREL/SR-500-34515, 2004 | 1e5, 2e5, 3e5, 3.5e5, 4.6e5, 5e5 | Air, wake survey, clean and tripped | Measured, 0.064 to 0.196 % (Table 2.1, by filter and Re) | Tables of Cl and Cd; the contour as built is tabulated | **Yes, first choice.** Stated: lift 1.5 %; drag, instruments under 1 %, repeats 1.5 %, spanwise 3 % at Re 1e5 and about 1.5 % from 2e5; angle 0.08 degrees |
| **Eppler 387** | McGhee, Walker and Millard, NASA TM-4062, 1988 | 6e4 to 4.6e5 | Air, low-turbulence pressure tunnel, wake survey | About 0.06 to 0.16 %; some effect on drag at Re 1e5 | Tables at 6e4, 1e5, 2e5 and 3e5; 4.6e5 as plots | **Yes**, the second tunnel for the same section. Drag uncertainty at 4 degrees: 0.00026 at Re 2e5 and 0.00022 at 3e5 (table A1), about 2 %. XFOIL was first shown against this tunnel's data for this section (Drela, 1989, figure 6) |
| **NACA 4412**, 12 % | Kermeen, Caltech Hydrodynamics Laboratory report 47-5, 1956 | 0.55e6, 0.80e6, 1.09e6, 1.31e6, 1.49e6 | **Water**, 3.00 inch chord, 2.90 inch span, force balance, wall corrections of 2 to 3 % in lift and more in drag | "High", no number given | Table IA | **Lift: yes. Drag: no**, see below |
| **NACA 4412**, **NACA 64-409** and 13 others | Loftin and Smith, NACA TN 1945, 1949 | 0.7e6, 1.0e6, 1.5e6, 2.0e6 and more | Air, 24 inch wooden models, wake survey, smooth and rough | Low-turbulence tunnel; no number in this report | Plots only | **Yes after digitising.** The only set found from 0.7e6 to 1.5e6. NACA 64-409 is close in kind to the NACA 6-series sections of the recipes. The reading error of the plots must be stated first |
| **NACA 4412, 4409** | Ostowari and Naik, SERI/STR-217-2559, 1985 | 0.25e6, 0.50e6, 0.75e6, 1.0e6 | Air, wake rake every 2 degrees, 0.305 m chord | **Not stated** | Plots, drag axis to 0.14 | **No** for drag: one count cannot be read on that axis, and the flow quality is not given |
| NACA 63 and 64 series | Timmer, AIAA 2009-268 | 3e6 to 9e6 | Compares Langley data with RFOIL, a relative of XFOIL | - | - | Not in our range. It says that RFOIL gives about 9 % **less** drag than the tunnel for many sections. A warning, and not a correction |

**Why the drag in water cannot judge 3 %.** The report repeats points in one run. At Re 1.09e6 and zero degrees Table IA gives Cd 0.0086,
0.0080 and 0.0084; at Re 1.31e6, 0.0087, 0.0071 and 0.0070; at Re 0.80e6, 0.0133, 0.0119 and 0.0108. That is a spread of 7 to 24 %. The author
also trusts the two lowest speeds less, because of gaps at the ends of the model. Lift at the same points repeats within 0.013.

**What was looked for and not opened.** NREL/SR-500-34515 also holds the S822 and S834, but says that their shapes are proprietary and not
listed. The NASA report server did not answer; TN 1945 and TM-4062 were read from the copies at the Internet Archive. For the Eppler hydrofoil
sections the searches gave design papers and forum talk and no measured drag; that is a failed search, and not proof that none exists.

## The proposed check

Not run. It needs a ruling, and its rule must be committed first, as in the study beside this note. A draft of that rule is `docs/proof/xs-r8-measured-sections/README.md`.

*Corrected on 2026-12-30:* this note first said that both tunnels have tables at Re 4.6e5. Table B1 of TM-4062 was read again: no heading for 4.6e5 was found in it.

**A. Eppler 387, lift and drag.** The product's estimate on the contour *as built*, by the path of the probe, at Re 1e5, 2e5 and 3e5, where
both tunnels have tables. No solver and no purchase: two tables of about 25 rows are typed in and checked twice.

- *Ncrit.* Mack's relation (opened in `docs/design/section-reynolds-range.md`, section 3.2) holds above 0.1 % turbulence, where it gives n under
  8.15. These tunnels stand at its edge. So the rule names Ncrit 9 before the run, and shows 7 and 11 beside it.
- *What it can show.* Whether the network is within the scatter of two tunnels on a cambered section of the right thickness, at the Reynolds
  numbers of the outer half of a wing. This would be the first comparison of the product with a measurement of a cambered section.
- *What it cannot show.* Drag at Ncrit 2 and 4, which are the flows that the product reports for the sea; Re above 5e5; the product's own
  sections. The limit cannot be 3 %, because the measurement itself is good to about 3 %. The rule of XS r8 uses the combined uncertainty of the
  two tunnels instead of a fixed limit (the CFD lens).

**B. NACA 4412 in water, lift alone**, Re 0.80e6 to 1.31e6, Table IA. It judges the lift slope and the zero-lift angle in water. Its drag is shown
and judges nothing.

**Later, if A holds:** NACA TN 1945, NACA 64-409 and NACA 4412 at Re 0.7e6, 1.0e6 and 1.5e6, digitised. That would reach the root of the wing.

Measured drag of the product's own sections in turbulent water would need a test. None is proposed here.

## Where each source was read

- NREL/SR-500-34515: `https://m-selig.web.engr.illinois.edu/uiuc_lsat/vol4/NREL-SR-500-34515.pdf`, Table 2.1, section 2.5, appendices A and B.
- NASA TM-4062: `https://archive.org/details/NASA_NTRS_Archive_19890001471`, appendices A and B, and the text on turbulence.
- Kermeen 47-5: `https://authors.library.caltech.edu/6014`, Table IA read from the page image (PDF page 77), and appendix C.
- NACA TN 1945: `https://archive.org/details/NASA_NTRS_Archive_19930082618`, summary, "Apparatus and tests" and figure titles.
- SERI/STR-217-2559: `https://digital.library.unt.edu/ark:/67531/metadc1100802/`, Table 3-1, section 3.2 and figure B.3 (page image).
- Timmer, AIAA 2009-268: `https://repository.tudelft.nl/file/File_0b3aa775-98ee-4dfa-aa8b-123b412cae4e`, abstract and conclusions.
