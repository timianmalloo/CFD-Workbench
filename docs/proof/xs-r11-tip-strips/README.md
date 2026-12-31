---
id: proof-xs-r11-tip-strips
title: "XS r11: do the tip strips beyond 30 degrees of sweep spoil the drag of the wing?"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r11 (findings batch 42, AU-04)
tags: [vortex-lattice, sweep, wing-tip, envelope, induced-drag]
links:
  - { to: rulings, rel: relates-to }
review-by: "2027-06-30"
summary: >-
  Three tests of the lift method on wings whose last strips sweep past its limit of 30 degrees, by rules committed first. The sheared ellipse C fails the 1 % bound (3.2 % of the profile drag) and the cut test. C3 and R are just over (1.15 and 1.46 %), and under
  it only if the strips count that the product judges. B holds. The span efficiency holds for all. At equal local lift (test 4) every wing misses 1 %, half to four fifths of it in the last strip before the square end of the cut. At equal lift of the whole inboard part (test 5) three of five new wings miss 1 % and one has no value, so 10 knots stays out of every order. The drag of the lattice at 64 strips is 1.0 to 1.2 % under its limit on the four wings and on the plain ellipse.
---

# XS r11: tip strips beyond 30 degrees of sweep

The method record ends the lift method at 30 degrees of quarter-chord sweep (`MethodRecord.cs:22`; Inferred there, with no source). A wing whose leading edge curves round to a straight trailing edge passes that at its last strips, so it has no drag at any speed.
The CFD lens proposes: strips past the limit that are the outermost and contiguous to the tip count up to **1 % of the profile drag**, and the card names them; above that the drag is flagged. It asks for three tests first. This rule is written before any run; nothing was computed by the author.

## 1. What is run

The lattice of the product, `cfdw.vlm-strip` 1.4.0, 4 panels along the chord, both spacings cosine; the profile drag is the section estimate of the product at the angle and Reynolds number of each strip, Ncrit 2 and 4. Salt water of 22 °C, 10 and 15 knots.
**The load is 98 kg** (90 and 8 kg), as in XS r7; each wing is trimmed to it by the lift of its strip forces, as the product does.

| Wing | File of the tip round | SHA-256 |
|---|---|---|
| **C**, the sheared ellipse, the wing of the question | `sheared-ellipse-C.foil` | `5eb51abd5cd58d35c649dc5e2b997ed25d92f0253b876a76f8a6d3ce0a0ff9b3` |
| B | `SweptInflectedSurf-B.foil` | `7634183e93ab0539265fbedd254cd09e7de9e7b329f255b336a56313e199fd34` |
| R, the reference shares | `SweptInflectedSurf-R.foil` | `52c7a47e4436031467e693f3370401484a7e38d9b158ab88dd591b4f7cc3e9d6` |

**For scale: a plain ellipse** of the area and span of C, flat, straight quarter-chord line, no camber and no twist, trimmed to the same lift. No strip of it is swept. A strip is *past the limit* when its own quarter-chord sweep, as the lattice reads it, is above 30 degrees.

## 2. The rules

**Test 0, the controls.** (a) The elliptic wing of the product's fixture F-2 (aspect ratio 8, 5 degrees) gives its known lift: CL by Richardson from 32, 64 and 128 strips in 0.4156 to 0.4198. (b) At 64 strips the path of this study gives the lift, the induced and the profile drag of the product's own run for wing R within 1e-9 of each, wherever the product gives them. If either fails, nothing below counts.

**Test 1, the wing cut at 30 degrees.** The cut is the station outboard of which the quarter-chord line of the drawing stays above 30 degrees. The cut wing has the same sections and frames up to there, a square end, and 64 strips of its own; every strip of it lies inside the limit. Both carry the same load. Printed: the angle, the induced and the profile drag, and their differences.
A shorter wing has more induced drag: that is physics and no fault. So the test asks if anything *else* changes.
- *Induced:* the span efficiency of the two wings, each on its own span, differs by at most **0.02**.
- *Profile:* the profile drag of the cut wing differs from that of the inboard strips of the full wing by at most **1 %** of the profile drag of the full wing. That is what the tip strips do to the others.
- *Lift:* the lift per degree of the two differs by at most **1 %** more than the change of the aspect ratio explains, by a/(1 + a/(π A)) with a = 6.262 per radian.

It passes when all three hold at both speeds and both Ncrit.

**Test 2, span refinement** with 32, 64, 128 and 256 strips on the half span.
- *The Trefftz drag converges:* the steps between the lattices shrink, the observed order over 64, 128 and 256 is 1.0 ± 0.3 (the method states 1), and the value at 256 is within 0.5 % of its Richardson value. The same for the drag at 64 strips, which the product uses: within 1 %.
- *The share of the strips past the limit*, in area, lift and profile drag. The lens asks that it falls. The author's objection, before the run: the sweep belongs to the outline, so the share must go to a fixed value that is not zero, and it can rise or fall by where the edge of a strip lands. Both readings are printed: **(as the lens words it)** each share at 256 is below that at 32 and no step rises; **(as the author expects)** the last step is below 0.1 percentage points. A share that grows without end would refuse the wing under both.

**Test 3, the span efficiency.** e = L² / (½ ρ V² π b² D), with lift and drag of the Trefftz plane and the span of the lattice. It passes when e is at most 1 + 0.01 at every lattice from 64 strips. The 0.01 is the reconciliation tolerance of the product. The plain ellipse must have e = 1 within the same 0.01 at 64, 128 and 256; if not, its own error is the tolerance and is named.

**The 1 % of the lens**, for C, B and R: the share of the strips past the limit in the profile drag at 64 strips, both speeds, both Ncrit. It *holds* when the largest is at most 1 %. The strips must be the outermost on each side with none inboard of them past the limit. The largest share over the four lattices is printed beside it.

**What this cannot show:** whether the lift method is right on a strongly swept tip. It has no measured or higher-tier value. It shows how much of the result rests on those strips, and whether they disturb the others.

## 3. Result (2026-12-31, after 8e8ce092; one run of each case)

`results.tsv` holds the tables, `judge.py` judges them, `run.sh` runs the cases. The controls hold: the elliptic wing gives its known lift (0.4170), and this path gives the product's own run to 1e-10. At 10 knots the product has no profile drag for R, so that value has no partner.
**C3** (`sheared-ellipse-C3.foil`, a smoother C) came after the rule was committed. It is judged by the same rule and shown.

| Wing | Test 1, cut | Test 2, converges | Share falls (the lens) / settles (the author) | Test 3, efficiency | 1 % holds |
|---|---|---|---|---|---|
| **C** | **no** | no | no / yes | yes | **no: 3.22 %** |
| B | yes | no | no / yes | yes | yes: 0.39 % |
| R | no | no | no / yes | yes | no: 1.46 % |
| C3 (shown) | no | no | yes / yes | yes | no: 1.15 % |

### 3.1 The 1 % bound

| Wing | Strips past 30 degrees, from eta | Area | Lift, 10 / 15 kn | Profile drag, largest | The same for the strips that the product judges |
|---|---|---|---|---|---|
| **C** | 15, 0.937 | 2.09 % | 1.90 / 1.58 % | **3.22 %** (0.42 N) | 9 strips, 2.90 % |
| C3 | 10, 0.973 | 0.66 % | 0.58 / 0.48 % | 1.15 % (0.15 N) | 5 strips, 0.93 % |
| R | 11, 0.967 | 0.93 % | 0.77 / 0.63 % | 1.46 % (0.19 N) | 4 strips, 0.995 % |
| B | 6, 0.991 | 0.23 % | 0.13 / 0.11 % | 0.39 % (0.05 N) | none |

The largest share is always at 10 knots and Ncrit 4. The strips are the outermost on every wing, with no gap.
**The product already leaves the strips on the rounded corner unjudged** (`ANA-TIP-BLEND`, `ANA-TIP-PROVISIONAL`), whatever their sweep. The rule of this study counts all strips past 30 degrees. The last column was looked at after the result, so it decides nothing here. It matters for the wording of the bound: C is over it both ways, C3 and R only one way, and R by a hair.

### 3.2 Test 1, the wing cut at 30 degrees

| Wing, cut at eta | 10 kn: angle, induced, profile (Ncrit 2 / 4) | 15 kn: the same |
|---|---|---|
| **C**, 0.937 | 7.95 to 8.40 degrees; 28.14 to 31.94 N; 13.99 to 13.93 / 13.00 to 13.12 N | 2.20 to 2.36; 12.62 to 14.10; 19.83 to 19.44 / 18.10 to 17.71 |
| C3, 0.971 | 7.94 to 8.11; 28.14 to 29.75; 13.97 to 13.94 / 12.97 to 13.00 | 2.20 to 2.26; 12.63 to 13.24; 19.83 to 19.69 / 18.10 to 17.95 |
| R, 0.962 | 7.94 to 8.18; 28.26 to 30.37; 13.99 to 13.93 / 12.96 to 13.00 | 2.19 to 2.28; 12.73 to 13.53; 19.82 to 19.61 / 18.09 to 17.87 |
| B, 0.989 | 7.89 to 7.96; 28.25 to 28.84; 13.94 to 13.93 / 12.89 to 12.90 | 2.18 to 2.20; 12.74 to 12.96; 19.86 to 19.81 / 18.14 to 18.07 |

- **The induced drag holds on all four:** it changes as the shorter span says, and the efficiencies differ by at most 0.019.
- **C, R and C3 fail on the profile drag at 10 knots:** the inboard strips take 1.4 to 4.2 % more, where 1 % was allowed. C also misses on the lift per degree, by 1.21 against 1 %. At 15 knots every wing holds every part.
- *How I read the failure* (Inferred, after the result): the cut wing carries the same load, so its inboard strips lift 0.6 to 2.0 % more, near a lift coefficient of 0.93, where the drag of a section rises fast. The rule left no room for that. It is then the price of losing the tip, and no sign that the tip strips spoil the others. The verdict stands as it is; a better test would hold the lift of the inboard part equal.

### 3.3 Test 2, refinement (32, 64, 128, 256 strips)

| Induced drag, N | 10 kn | Order | 64 strips against the limit |
|---|---|---|---|
| C | 27.85, 28.14, 28.29, 28.38 | 0.83 | -1.24 % |
| C3 | 27.85, 28.14, 28.30, 28.38 | 0.83 | -1.24 % |
| R | 27.97, 28.26, 28.41, 28.50 | 0.83 | -1.22 % |
| B | 27.96, 28.25, 28.40, 28.49 | 0.84 | -1.23 % |
| Plain ellipse | 27.55, 27.83, 27.97, 28.04 | 1.00 | -1.0045 % (15 kn: -0.9957 %) |

- The steps shrink, the order is within 1.0 ± 0.3, and 256 strips are within 0.4 %. **All four fail one part, the 1 % at 64 strips,** by 0.05 to 0.24 points. B fails as much as C. The plain ellipse, without any sweep, stands on the line itself: it misses by 1.0045 % at 10 knots and passes with 0.9957 % at 15. **So most of the miss is the lattice of the product at 64 strips and not the tip**, on the five wings that were run; on others it was not tested. The induced drag of these wings is 1.0 to 1.2 % too low by the lattice's own refinement. The CFD lens reads it so: test 2 missed its 1 % by the floor of the lattice itself.
- **The share does not fall; it settles.** For C the area share is 1.71, 2.09, 1.89, 1.89 %. It moves with where the edge of a strip lands, by up to 0.4 points at the coarse lattices. Only C3 falls at each step.

### 3.4 Test 3 and the plain ellipse

The span efficiency holds on all wings: at 10 knots 1.005, 1.000 and 0.997 for C at 64, 128 and 256 strips, and lower at 15 knots (0.983 to 0.977). The value above 1 is the error of the lattice, since it goes under 1 with refinement. The plain ellipse of the same area and span has 1.009, 1.004 and 1.001 against the theory of 1; its induced drag at 10 knots is 27.83 N against 28.08.
At 10 knots C has 28.14 N, so the sheared ellipse costs about 1 % more induced drag than the plain one.

### 3.5 What follows, for the lenses

**The CFD lens has answered** (2026-12-31): all strips past 30 degrees count, at their settled share; there is no hard 1 %; a wing with such strips enters an order only where the difference between two wings is larger than their whole drag plus the tie band. The points below are those that it answered.

1. **C stays flagged** by the bound of the lens. C3 and R are flagged if all strips past 30 degrees count, and pass if only the judged ones do. The lens must say which it means, before a card uses it. B passes either way.
2. A bound of 1 % on the edge of what a lattice of 64 strips resolves will flip with small changes of the outline: R moves between 1.46 and 1.89 % from one lattice to another.
3. Still unknown: whether the lift method is right on those strips. A higher tier would have to say that.

## 4. Test 4, the cut wing at equal local lift: the rule (written before the run)

The CFD lens asks whether my reading of test 1 is right: that the inboard strips take more drag because they lift more, and not because the tip strips disturb them. So the two wings are compared where each section lifts the same.

**How.** 10 knots, 64 strips. The full wing carries its 98 kg. The cut wing is solved at two angles, and that gives for each of its strips the angle of the section as a straight line of its lift. For each inboard strip of the full wing that line is taken at the same station (straight between the strips of the cut wing; beyond its last one, that one) and at the lift of the full wing. The section estimate gives the drag at that angle, with the same section, chord, width and Reynolds number.

**It holds** for a wing when the profile drag of all inboard strips together differs by at most **1 %** of the profile drag of the full wing, at Ncrit 2 and at 4. Counted: C, C3 and R; B is shown.
**Refused first:** the same comparison with the angle of the cut wing put 0.5 degrees up must fail on all of them.

**Shown beside it, and deciding nothing:** the cut wing trimmed so that it carries as a whole what the inboard strips of the full wing carry, and its profile drag. There the lift may still be spread in another way.

**What a pass is worth, said before the run.** In a lattice the lift of a strip and the angle of its section hang together almost by themselves, as in thin-wing theory. So a pass is likely. It can fail only where the end of the wing changes that relation. It does show if the drag of test 1 is that of more lift, and nothing about whether the method is right on a swept tip.

## 5. Test 4: the result (after ac3cca9e; one run)

**It fails on every wing, B too.** The planted 0.5 degrees is refused on all of them (8 to 15 %).

| Wing | At equal local lift, Ncrit 2 / 4 (limit 1 %) | Of this, the last strip before the cut | Without the last two strips | Shown: equal lift of the inboard part as a whole |
|---|---|---|---|---|
| C | **+1.95 / +2.70 %** | 1.02 / 1.45 | 0.62 / 0.83 % | +0.65 / +1.16 % |
| C3 | **+2.19 / +2.71 %** | 1.62 / 1.92 | 0.36 / 0.49 % | +0.21 / +0.46 % |
| R | **+5.57 / +6.30 %** | 4.64 / 5.01 | 0.51 / 0.71 % | +0.17 / +0.57 % |
| B (shown) | +2.10 / +2.48 % | 1.57 / 1.73 | 0.36 / 0.51 % | +0.12 / +0.29 % |

**So by the rule my reading of test 1 is not confirmed**, and the condition of the lens for an order at 10 knots is not met.

**Where the miss sits** (looked at after the result; it changes no verdict). The last strip before the cut carries a lift coefficient of 0.6 to 0.8 in the full wing. In the cut wing the same place is a free, square end, where the lift goes to nothing: the last strips have 0.4 to 0.1. To bring them to 0.8, the comparison turns that section up by 5.5 to 14.5 degrees and charges the drag of that angle. No real wing flies so. The last strip holds 0.2 to 0.5 % of the drag of the wing and makes half to four fifths of the miss.
**The fault is in the test and not in a tip strip:** B misses too, and its cut takes off only the rounded corner. I should have seen it before the run: section 4 names the end of the wing as the one place where the test can fail, and does not say that the cut itself makes such an end.

**What is left standing.** The last column asks the same question without that end: the cut wing carries as a whole what the inboard strips carry. There C3 and R stand within 0.6 %, and C is over 1 % at Ncrit 4. So for C3 and R most of the 1.4 to 1.8 % of test 1 is indeed the drag of more lift; for C about 3 of its 4.2 points. The rule named this column "deciding nothing", so it decides nothing here.

## 6. Test 5, equal lift of the whole inboard part: the rule (written before the run)

The CFD lens takes the fault of test 4 on itself: a cut makes a free end, and full lift forced there is not the wing. Test 5 asks what the last column of section 5 asked, on wings that nobody has looked at.

**How.** 10 knots, 64 strips, 98 kg on the full wing. The cut wing is trimmed so that it carries as a whole the lift that the full wing carries inboard of the cut. Compared is the profile drag of the cut wing with that of the full wing inboard of the cut, as a part of the profile drag of the full wing.
**The strip that holds the cut counts by the part of its width that lies inboard**, for lift and for drag. In tests 1 and 4 a strip counted whole or not at all, so the two parts differed by up to half a strip. No strip is dropped.
**The cut** is the station from which on the quarter-chord line stays above 30 degrees, as before. A wing without such a station is cut at 0.95 of the half span.

| Counted wing | Outline |
|---|---|
| **1. Plain ellipse** | 800 cm² and 883.4 mm; straight quarter-chord line; s = 0 |
| **2. Shear S1** | 800 cm² and 883.4 mm; s = 0.60 |
| **3. Shear S2** | 900 cm² and 1000 mm; s = 0.90 |
| **4. Recipe Elliptical** | `Elliptical-today.foil` of the tip spike, `737021982c03067c81cc34f9eebb15e3d9afaf490cdd257d689537440f420e53` |
| **5. Recipe Low Sweep High Camber** | `LowSweepHighCamber-today.foil`, `0f08b725c6e58ca6d4411b0ac5a7f113fffe301a06f5d7a90dce36e19ac98233` |

For 1 to 3 the chord is c₀ √(1 - η²) with c₀ = 4 S / (π b), and the quarter-chord line stands s × c₀ × (1 - √(1 - η²)) behind that of the root. So s = 0.75 would be a straight trailing edge; S1 closes a little forward of it and S2 a little behind. Sections, twist and front view are those of C, the front view scaled with the span.

**It holds** when the difference is at most **1 %** at Ncrit 2 and at 4 on **all five**. **One miss on one of them, and 10 knots stays out of every order.** C, C3, R and B are shown and decide nothing: their numbers are known from section 5, with the whole strips.
**Refused first:** the cut wing turned up by 0.5 degrees must miss on all five.

## 7. Test 5: the result (after 8e67e266; one run)

**It fails: 10 knots stays out of every order.** Of the five counted wings one holds, three miss and one has no value. The planted 0.5 degrees is refused on each wing that has a value (6 to 10 %).

| Counted wing | Cut at | Inboard lift | Ncrit 2 / 4 (limit 1 %) | |
|---|---|---|---|---|
| Plain ellipse | 0.950, no 30 degrees | 98.9 % | +0.92 / **+1.63 %** | misses |
| Shear S1 | 0.965 | 99.3 % | +0.31 / +0.65 % | holds |
| Shear S2 | 0.942 | 98.5 % | none | **no value** |
| Recipe Elliptical | 0.950, no 30 degrees | 98.7 % | **+1.32 / +2.20 %** | misses |
| Recipe Low Sweep High Camber | 0.950, no 30 degrees | 98.6 % | **+1.45 / +2.37 %** | misses |
| *Shown:* C, C3, R, B | 0.937, 0.971, 0.962, 0.989 | 98.3 to 99.9 % | at Ncrit 4: +1.17, +0.46, +0.57, +0.30 % | |

- **S2 has no value because its outermost strip gives no sense:** at 0.99985 of the half span, swept by 87 degrees, the lattice puts the section at 279 degrees, and the section estimate refuses that. The product marks the outermost strip as not judged, but its drag is still needed for a sum. So on such a tip the wing drag has a hole, whatever its share.
- **The three that miss have no strip past 30 degrees at all.** What they show is the price of a square end at 0.95 of the span, and not a fault of swept strips. The size goes with how much is cut off: the wings that lose 0.1 to 0.8 % of their lift stay under 0.7 %, those that lose 1.1 to 1.7 % come to 1.2 to 2.4 %.
- *How I read it* (Inferred, after the result): taking a tip off changes the load of the strips beside the cut and with it their drag, near a lift coefficient of 0.9, on any wing. A test by cutting cannot tell this from a disturbance by the tip strips at 10 knots. The rule stands as written and decides.

The run of S2 first ended with an error at that strip. The probe was then changed to name such a strip and to give no sum; the ellipse run again gave the same row to the last digit. The rule calls for a value on all five, so no value is no pass.

