---
id: proof-xs-r13-lattice-floor
title: "XS r13: why the induced drag of the lattice is about 1 % low, and why it stays so for now"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: eight waves, XS r13 (Rulings 438 D3 and 441 D7)
tags: [vortex-lattice, induced-drag, trefftz, convergence]
links:
  - { to: proof-xs-r11-tip-strips, rel: depends-on }
  - { to: rulings, rel: implements }
review-by: "2027-06-30"
summary: >-
  The drag from lift is about 1 % low on every wing that was run, because the sum reads the wash at the middle of the width of each strip. No order between wings moves by more than the tie band. It is pinned by a check (F-22) and not mended; the mend and its cost are in FR-354.
---

# The floor of the lattice at 64 strips

**Size and direction:** the drag from lift (the induced drag) is about **1 % low on every wing**, up to 0.3 N of 42 N at 10 knots. **No order between two wings moves by an amount that counts.** No word and no factor goes on any surface (Ruling 438).

## 1. The cause: where the sum reads the wash

The product cuts the span into strips by equal steps of an angle, so the strips grow narrow at the tips. It reads the wash of the wake in the middle of each strip's *width*. The vortices at the two edges of a strip are of unequal strength there, and the middle of the width is not the place where their effect balances; the middle of the *angle* is.

`closed.py` puts an exact load into the product's sum, so nothing is left but the sum (Verified):

| Exact load, 64 strips | Wash at the middle of the width, as today | At the middle angle |
|---|---|---|
| Ellipse, drag known as π/8 | **-0.95 %** | **+0.02 %** |
| With a third sine of +10 % / -10 % | -1.13 / -0.77 % | +0.03 / 0.00 % |
| With a third and a fifth | -0.86 % | +0.01 % |

It halves with each doubling of the strips: -1.87, -0.95, -0.48, -0.24 % at 32, 64, 128 and 256. So:
- **It is discretisation, order 1,** in the sum and not in the solve: on the product's own solved loads the same change of place takes most of it away (section 2).
- **Not the wake:** its length does not enter this sum.
- **Not the width of the tip strip alone:** the wash is read too weak over the whole outer third, by 0.7 % at 0.64 of the half span, 2.3 % at 0.84 and 6 % at 0.93 (ellipse, 64 strips).

The middle of the width was chosen in October for another reason (`docs/notes/area3-fixture-arithmetic.md`, F-15): with the middle angle the outermost strip's *angle* reads +48 degrees, and the span efficiency no longer converges in one direction, so its order is undefined. That holds. It speaks for keeping the angle as it is, and not against another place for the drag.

## 2. The size on our wings

Fourteen wings with the product's own solve, 98 kg, salt water of 22 °C: the eight recipe outlines at 800 cm² (`*-today.foil` of the tip round), the tip wings C, C3, B and R, and the two wings of the CFD studies. `loads.tsv` holds the loads, `floor.py` makes both sums from them and first gives back the product's own.

| Wing, 10 knots | Induced drag at 64, 128 and 256 strips, N | 64 strips off the limit | The same with the middle angle |
|---|---|---|---|
| Bell | 30.12, 30.27, 30.35 | -1.0 % | -0.2 % |
| Elliptical | 27.97, 28.12 | -1.1 % | -0.1 % |
| Low Sweep High Camber | 27.97, 28.12 | -1.1 % | 0.0 % |
| Moustache | 29.63, 29.78 | -1.0 % | -0.2 % |
| Reflex High Aspect | 28.02, 28.17 | -1.1 % | -0.1 % |
| Straight Median | 28.15, 28.30 | -1.1 % | -0.1 % |
| Swept Inflected | 28.27, 28.43 | -1.1 % | -0.2 % |
| Tapered | 29.10, 29.25 | -1.0 % | -0.2 % |
| C, C3, B, R | 28.1 to 28.3, then 28.3 to 28.4 and 28.4 to 28.5 | -1.1 to -1.2 % | -0.2 % |
| `example`, `tapered` (square tips) | 27.00, 27.12; 26.80, 26.93 | -0.9, -1.0 % | +0.3, +0.1 % |

At 15 knots the floor is -0.9 to -1.0 %. The limit is taken from the two finest lattices of a wing at order 1; with only 64 and 128 strips it is a little too near, so the floor of those rows is probably larger by about 0.1 point (Inferred from the five wings that have all three).

## 3. Does it move an order?

**No.** All 91 pairs of the fourteen wings were ordered by induced and profile drag, at 10 and 15 knots, with both sums (order by calculation only: at 10 knots no drag enters an order, Ruling 438):

- One pair turns round, C and B at 10 knots and Ncrit 4, from 0.002 N one way to 0.006 N the other. That is no difference.
- The difference of two wings moves by at most **0.19 % of the drag** at 10 knots and 0.09 % at 15. The tie band is 6 %.

## 4. The check, and the mend that waits

**F-22** in `LatticeFixtureTests.cs` pins the floor: -0.95 % on the exact ellipse at 64 strips, half of it at 128; -1.0 % on the solved ellipse of F-6 and half of it at 128; and +0.02 % for the middle angle, so that the mend stays proven. A change of the place, the spacing or the solve that moves the floor turns it red.
**Shown red, on the second try.** The middle angle was planted into `VortexLattice.cs`. The first run stayed green: with that fault the order of the efficiency is undefined, its limit was "not a number", and the helper `InRange` let that pass. It now asks if a value is inside, and with the same plant F-22 fails (`NaN outside [-1.05, -0.95]`) and so does F-6 (`p(e) NaN outside [0.8, 1.2]`), which had passed as well. Without the plant both are green; F-6 reads 1.013. The class is TEST-NAN in the register, and the other helpers of its kind are FR-355.
The whole Analysis harness on this change: 879 checks pass, none fails, 9 are skipped. A run before it had two failures, `GeminiTransport_SettingsAndCredentials` and `OpenAiEvalInvestigation_Quota429FastFail_ResponsesApi_FiveReceiptStoreAndNonDestructiveEval`: only the Analysis tests had been built, and both need the whole solution.

**The mend (FR-354), to be taken with the next change of the method's version, and not alone.** The drag sum alone reads the wash at the middle angle; the angle of each strip stays where it is. It takes -0.95 % to +0.02 % on the exact load, and leaves -0.2 to +0.3 % on our wings. Its cost:
- a new method version, so no stored result compares with a new one, and every ranking starts anew;
- a second wash for each strip in the stored run, since today one number serves the drag and the angle (`RunRecord.cs`, `SectionDisplay.cs:483`);
- F-17 needs a new vector, F-5 a new reading, and F-6 another way to show the order of the efficiency, which no longer converges from one side.

128 strips would halve the floor too, but a solve with twice the unknowns costs four to eight times as much (Inferred), at every trim and every candidate.
