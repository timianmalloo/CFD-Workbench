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
  Three tests of the lift method on a sheared ellipse whose last strips sweep past its limit of 30 degrees: the same wing cut there, a span refinement, and the span efficiency. The rules are committed before any run.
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
