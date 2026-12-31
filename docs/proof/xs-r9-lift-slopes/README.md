---
id: proof-xs-r9-lift-slopes
title: "XS r9 (rule): is the lift slope of the section estimate too high, and by how much?"
type: proof-pack
status: draft
owner: "@timianmalloo"
phase: eight waves, XS r9 (asked by the CFD lens on XS r8; no ruling yet)
tags: [lift-slope, neuralfoil, xfoil, wind-tunnel, cambered-section]
links:
  - { to: proof-xs-r8-measured-sections, rel: depends-on }
  - { to: proof-xs-r7-measured-data, rel: relates-to }
  - { to: rulings, rel: implements }
review-by: "2027-06-30"
summary: >-
  The rule for comparing the lift slope of the product's section estimate, and of XFOIL, with slopes measured at Langley on five cambered sections at Re 1e6 to 3e6, with a second tunnel for one of them. Nothing was typed or run.
---

# XS r9, the rule: is the lift slope of the section estimate too high?

The CFD lens cleared this rule with three changes, which it holds: the distance of the second tunnel always counts, the words name the window, and the lattice is counted with its zero-lift angle. No point of the figure was read and nothing was run before that. XS r8 found the product above the water data of NACA 4412 by an amount that grows with the angle, and above two tunnels for the Eppler 387 in the same way. This asks whether that holds for cambered sections in general, in good air data at the Reynolds numbers of a wing root.

## 1. The data (opened on 2026-12-31)

- **Counted: NACA TN 1945, figure 17(a)** (Loftin and Smith, 1949; `https://archive.org/details/NASA_NTRS_Archive_19930082618`, PDF page 70): the slope of the section lift curve against Reynolds number for 15 smooth sections, two-dimensional, 24 inch chord, Langley low-turbulence tunnels. It is a
  plot with a grid of 0.01 per degree. The report defines the slope: *"the best straight line through the experimental points between zero lift and the design lift coefficient"* (page 12). It says that the points scatter below Re 3e6, and gives no uncertainty.
- **The sections: the five cambered ones that the catalog of the product also has:** NACA 4412, 4415, 64₁-412, 23012 and 23015. Shown beside them: NACA 0012 and 64₁-012, symmetric.
- **Counted: Re 1.0e6, 1.5e6, 2.0e6 and 3.0e6.** 0.7e6 is shown.
- **Second tunnel, for NACA 4415:** Ohio State, NREL/TP-442-7815, tables B2, B3 and B5, clean, Re 1.0e6, 1.25e6 and 1.5e6 (`https://www.osti.gov/biblio/266691`). Tables, lift to two decimals, angle within 0.25 degrees, 18 inch chord. Its turbulence was not found on the pages that were read.
- **Not used:** NACA Report 586 (variable-density tunnel, turbulent, finite wings corrected); Report 824 has the Langley curves at 3e6 and more, and a slope at 6e6, above our range.

**What the author has seen:** the figure. By eye NACA 4412 stands near 0.095 per degree at Re 1e6 and near 0.110 at 3e6; the water data of XS r8 give about 0.091 at Re 1.09e6 (0 to 4 degrees, calculated). So air and water may well agree, against the lens's reading of the water model. No slope of the product or of XFOIL was computed.

## 2. The measured slope and its uncertainty, before any estimate

1. Each plotted point is read from the image by two sessions, to 0.0005 per degree, with the grid lines as the scale. The two must agree within 0.001; if not, the point is read again by both. The mean is used. Hidden points (several symbols on one spot) are named; where a symbol cannot be told apart, the point is left out.
2. **Uncertainty of a point: U² = 0.0005² + s²**, where s is the scatter: the root mean square distance of the plotted points from the curves that the report drew through them, over all 15 sections, at the four counted Re. The curves are read in the same way.
3. The second tunnel: the slope of NACA 4415 by the same definition, from the typed table. Its distance from Langley at Re 1.0e6 and 1.5e6 is printed. The amount carries half of that distance as extra uncertainty, whatever its size.

All of this is committed first.

## 3. The comparison

- **Estimate:** the product on the catalog section at its own thickness, by the path of XS r7 (spline, 101 stations, fit), at the same Re, Ncrit 9, angles in steps of 0.25 degrees. The slope is the least-squares line between zero lift and the **design lift: 0.51** for NACA 44xx (the mean line NACA 64 of Report 824 has 0.76
  at 6 % camber, scaled to 4 %), **0.4** for 64₁-412 and **0.30** for 230xx (Report 824). XFOIL 6.99 the same way, with the points that converge. Above Re 1e6 the product marks its own values; they are computed here all the same.
- **Is it the same section?** The catalog ordinates are compared with the tables of TN 1945 at ten stations a side. More than 1e-3 chords ends the section, by name.
- **The tunnel's own section** (the CFD lens, 2026-12-31, in the place of the catalog section and of the five sections of section 1). "The estimate, XFOIL and the lattice take the ordinates that TN 1945 prints, typed twice, the edge as printed. Counted: every cambered section of the report no thicker than the thickest cambered section
  of the catalog; none is chosen. The fit residual is taken at the printed points; above 6.5e-4 chords a section ends, by name. 'High in general' needs a positive mean q on four fifths of the counted sections, rounded up, and Student's t for their number. The catalog shapes of NACA 4412 and 64₁-412 are shown beside. Chosen before any
  estimate." **That leaves 12 of the 13 cambered sections:** the thickest cambered one of the catalog is NACA 4415, 15.0 %, so only 64₃-418 is out. The lens had not seen the list when it wrote this. Ten of the twelve must then have a positive mean q, and t is 2.20 where all twelve have a point.
- **For each section and Re:** q = slope of the estimate / slope measured - 1, with U_q = U / slope. *High* when q > U_q, *low* when q < -U_q, else *within*.
- **In general:** at each Re the mean of q over the five sections, with the interval of Student's t for five sections (95 %, 2.78 standard errors). The sections are the sample, not the 20 points.

| Outcome | When | Words |
|---|---|---|
| **High in general** | the interval lies above zero at three or more of the four Re, and four or more of the five sections have a positive mean q | "The lift slope of the estimate, between zero lift and design lift, is a to b % above five cambered sections measured at Langley, Re 1e6 to 3e6, in air, at Ncrit 9", with the range of the four means and the widest interval |
| **Not shown** | anything else, not all within | "No general excess of the lift slope between zero lift and design lift was shown", with the table |
| **Within** | all four intervals hold zero, and none is wider than ±3 % | "The lift slope between zero lift and design lift is within the scatter of the measurement" |

XFOIL gets the same table and its own words; it tells whether the excess is the network's. **Shown only:** a window of 0 to 0.8 in lift; Ncrit 2 and 4; the symmetric sections; Re 0.7e6.

**The judge is tested first:** the measured slopes in the place of the estimate give "within"; 5 % more gives "high in general"; 5 % more on two sections alone does not.

## 4. What it means for a wing, stated now

- **The lift of a wing in the product does not come from this estimate.** The vortex lattice gives the lift (`StripCoupler.cs`: the network is asked for drag at the angle of a strip, and its lift is not read). The lattice has no viscosity, so its section slope is that of thin-wing theory, 2π per radian or 0.110 per degree (Inferred). It is
  measured before the comparison with the product's own lattice, on a wing of very high aspect ratio, with a flat section and two cambered ones; and so is the slope of a wing of aspect ratio 9.8. So the question for the lowest speed of a wing is **the lattice against the measured slopes**, and it is **counted beside the first**: the same table, the same judge and the same words, with "the lattice of the
  product" for "the estimate", and the zero-lift angle of the lattice, of the estimate and of XFOIL beside it.
- An excess of slope means a larger angle for the same load, and so a higher lowest speed, and a drag that is read at too small an angle. The size for the human's wing is then computed, not estimated: the lattice is run at the load divided by the ratio of the slopes. That step is shown only.
- No factor is put on any number of the product by this study. The result goes to the Owner.

## 5. The lattice of the product (measured before any comparison)

`probe lattice`, the product's own method and settings, straight wings without twist, span 5 m, five angles from -2 to 6 degrees:

| Section | Slope of the middle strip against its own angle, per degree | Zero lift, degrees | Whole wing at aspect ratio 250 / 125 |
|---|---|---|---|
| NACA 0012 and 64₁-012 (no camber) | 0.1095 | 0.00 | 0.1078 / 0.1064 |
| NACA 4412 | 0.1092 | -4.16 | 0.1075 / 0.1061 |
| NACA 4415 | 0.1092 | -4.09 | 0.1075 / 0.1061 |
| NACA 64₁-412 | 0.1093 | -2.95 | 0.1076 / 0.1062 |
| NACA 23012 / 23015 | 0.1095 | -0.89 / -0.78 | 0.1078 / 0.1063 |

- **So the section slope of the product's lattice is 0.109 per degree** (Verified), the 2π per radian of thin-wing theory (0.1097), for every section and at every Reynolds number. Thickness does not enter. Camber enters as an angle alone: `VortexLattice.cs:385-391` tilts the normal of a panel by the slope of the camber line at its control
  point (`CamberSlopeAt`, `:748`).
- **The human's wing** (aspect ratio 9.76, the file of XS r7): 0.0870 per degree for the whole wing, zero lift at -2.36 degrees. The middle strip has 0.1031 against its own angle.
- No viscosity is in either number.

## 6. Stopped: three of the five sections are not quite those of the tunnel

`sections.py`, ten stations a side against the tables of TN 1945, both on the NACA axis (the catalog keeps its sections turned by 0.12 to 0.39 degrees, on their own chord; that does not touch a slope):

| Section | Largest difference, chords | By the rule (1e-3) |
|---|---|---|
| NACA 4412 | 9.6e-4 | stays |
| NACA 64₁-412 | 5.4e-4 | stays |
| NACA 4415 | 1.1e-3, at 90 % | ends |
| NACA 23012 | 1.3e-3, at 1.25 % | ends |
| NACA 23015 | 2.2e-3, at 1.25 % | ends |

At the rear the reason is known: the tunnel models have an open trailing edge of 0.26 to 0.32 % of the chord, and the catalog closes it. Two sections cannot carry a statement "in general". **To loosen 1e-3 now would be the author bending his rule.** The better way out changes what is computed and not a limit: TN 1945 prints the ordinates of all its 15 sections, so the estimate, XFOIL and
the lattice can take **the tunnel's own section**, as XS r8 did for the Eppler 387. Then all thirteen cambered sections of the figure can count, instead of five. The CFD lens decides. No slope of the estimate or of XFOIL was computed.

## 7. The measured slopes and their uncertainty (committed before any estimate)

`slopes.py measured docs/proof/xs-r9-lift-slopes/figure-second.csv` gives this.

- **The two readings of figure 17(a) agree**: 167 values that both could read, root mean square difference 0.00013 per degree, largest 0.0005; the rule asks 0.001. Nothing had to be read again. One line (NACA 23012 at Re 2e6) could be told by one reader only and is left out. NACA 4412 has no symbol at Re 2.0e6, and NACA 23015 none at 2.0e6 and 3.0e6.
- **Ohio State:** both typings of the rows that are used are equal. Run 112 stands in the table of Re 1.25e6 and is printed at 0.75e6; the second typist saw it, and it is out.
- **Scatter** of 56 symbols about the lines of the report: 0.00157 per degree. **U = 0.00165 per degree**, about 1.6 % of a slope.
- **The second tunnel**, NACA 4415: 0.0971 against 0.0953 at Re 1.0e6, and 0.1043 against 0.0986 at 1.5e6. Ohio State is the higher one. Half of the mean distance, **0.0019 per degree or 1.9 %, is carried as extra uncertainty.**

| Slope per degree, mean of both readings | Re 1.0e6 | 1.5e6 | 2.0e6 | 3.0e6 |
|---|---|---|---|---|
| NACA 4412 | 0.0949 | 0.1014 | - | 0.1094 |
| NACA 4415 | 0.0953 | 0.0986 | 0.1018 | 0.1097 |
| NACA 64₁-412 | 0.1023 | 0.1039 | 0.1080 | 0.1140 |
| NACA 23012 | 0.0991 | 0.1000 | 0.0960 | 0.1038 |
| NACA 23015 | 0.0948 | 0.0980 | - | - |

**The judge finds its planted faults:** the measured slopes in the place of the estimate give "within"; 5 % more gives "high in general"; 5 % more on two sections alone does not.

The CFD lens has said which sections are computed: the tunnel's own (section 3). No estimate exists yet; the ordinates are typed twice first (`typing-task.md`).
