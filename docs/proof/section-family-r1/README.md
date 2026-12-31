---
id: proof-section-family-r1
title: "Three tests for the wave sections"
type: proof-pack
status: active
owner: "@timianmalloo"
phase: FS r1b
tags: [section, wave, load, recovery]
links:
  - { to: design-section-family-three-phase, rel: documents }
  - { to: proof-xs-r8-measured-sections, rel: depends-on }
review-by: 2027-06-29
summary: >-
  The product screen finds no consistent drag saving. The twisted lattice sets the zone loads.
  The paired XFOIL and product test needs the pinned solver in WSL.
---

# Three tests for the wave sections

**Verified · Keep the current sections for now.** Neither root nor mid trial reduces drag across the product grid. **OURS** covers every number outside the [brief](../../../tests/fixtures/wing-brief/human-prompt-2026-12-30.txt). Apply the [design rule](../../design/section-family-three-phase.md) to the results. No run selects a wing.

## Run from the repository root

Use WSL for A and C with the [pinned FR-091 build](../fr091-section-range/xfoil/build.sh) already in `.tmp-cfd/xfoil/Xfoil/bin/xfoil`. The script builds the probe with the .NET 10 SDK using `dotnet` or `dotnet.exe` on PATH. Use Python 3.15.3. On Windows alone use `python` for B or add `--product-only` to A and C. Use the same checkout throughout.

**A · Reject a poor fit, excessive moment or an angle outside the usable range.** One fresh process per XFOIL point. No drag ranking.

```sh
python3 docs/proof/section-family-r1/study.py a
```

**B · Reject a load assumption.** The product lattice solves the twisted wing level and banked at all three speeds. Check that the two halves sum to the trim lift. For another outline append `--foil path/to/wing.foil` to all commands. The file supplies plan, twist and lattice camber. The section candidates stay fixed.

```sh
python3 docs/proof/section-family-r1/study.py b
```

**C · Reject a false saving or a loss of lift reserve.** Recompute B, pair every candidate with equal-edge stock, and sweep past peak lift. First check planted outcomes and compare a refit of unchanged stock. A false change of 2% in either direction or a missing control blocks that zone. Inspect the drop before considering any drag result.

```sh
python3 docs/proof/section-family-r1/study.py c
```

## What to read

Each run writes under `.tmp-cfd/section-family-r1/` in `a`, `b` or `c` (suffix `-product` for partial runs). Reruns replace those files. Keep the output with its revision. Check the wing hash in `wing.json`. Speeds are knots, angles degrees, chords in the header mm, strip lengths metres and forces N. Each strip is one half-wing sample. The console doubles its side’s zone forces. Wind-axis lift closes against 98 × 9.80665 N divided by the cosine of bank. Local cl is the lattice circulation coefficient. Zone means weight it by strip area, with boundaries halfway between the 0/55/100% stations.

`product.json` holds each contour, its hash, fit, outline measures and requested points. `results.jsonl` adds XFOIL, one line per contour. Expect 12 lines for either complete run. Each point identifies speed, Re, Ncrit, angle or target cl and test. Read `product.p`, `natural` and `trip` for cl, Cd and Cm. Missing matches, bracket flags and solver errors stay visible. A completed process alone says nothing about coverage.

**A.** Zones 0/1/2 mean root/mid/tip. Native catalog shapes are diagnostics only. Stock uses the specified thickness and equal edge. Half uses halfway design inputs between stock and trial. A samples −4/0/4/6/7/10° at Ncrit 2 and 4. Keep the 7° and 10° rows even though the product flags them. Fit is the maximum CST error on the input grid.

**B.** The default is the [Surf Gull Carve recipe](../../../src/CfdWorkbench.Analysis/WingDesign/OfflineWingStrategist.cs#L363-L369) with the study dimensions. The [probe](probe/Program.cs) mirrors and trims like [XS r11](../xs-r11-tip-strips/probe/Program.cs) with 64 strips per side. Use strip extrema as well as the means. The end strip alone cannot represent the outer zone.

**C.** At each station cross the three local lift targets with the three Re values for each speed and Ncrit. Match cl separately in each solver. `gains` gives 1 − candidate Cd / stock Cd in order of product, XFOIL natural and XFOIL tripped. The [product](../../../src/CfdWorkbench.Analysis/NeuralFoil/NeuralFoilNetwork.cs#L93) fixes transition inputs at 1. The trip is a separate XFOIL veto. Check both transition locations. The null repeats the stock CST fit after reinstating peak thickness and physical edge. The drag summary uses the worst ratio per speed. It cannot clear the other gates.

- `sweep` runs −4° to 20° by 1°. A gap through peak or a peak at the end leaves the peak open. Compare the next degree and convert to wing incidence using strip twist and induced angle. All stall figures are **by XFOIL, not checked**.
- `drop` requests cl −0.10, −0.05 and 0 at 20 kn. Inspect both branches of the boundary-layer dump for reversed flow (skin friction in column 7) and the pressure records on both sides. Missing traces leave attachment and suction open. Refine excursions and nose panels before acceptance.
- `xs` applies the [XS r7 judge](../xs-r7-cambered-sections/judge.py) at 1.0 and 1.5 million. Compare the study contour and its CST fit at −4° through 10°, Ncrit 2/4/9, fresh and continued. Require |Δcl| ≤ 0.02 and |ln(Cd ratio)| ≤ 0.03. Conflicting starts count as absent. Read `heldAngles` for common runs of at least three whole angles. Repeat on the final placed curves. This screen uses catalog samples, not a saved trial wing.
- `python3 docs/proof/section-family-r1/check.py` tests planted data, including a 7% gain, a 2% tie, a reversed trip, missing drag, failure of the high-Re check and an angle above 6°.

## Local results

**Verified · A and C product only, B complete.** The 432 A points and 2,916 C points returned predictions. The null changed product Cd by less than 0.000001%. The worst fit error was 0.00000335 chord. No new XFOIL run here. The Coordinator’s pilot used different edges and loads.

The [study](study.py) adds δ·6.75x(1−x)² to camber and multiplies thickness by 1+k(0.3−x). Trial thickness percentages are 12/10.2/9, δ is 0.003/−0.002/−0.004 and k is 0.12/0/0.18. Blend the closed profiles before opening the edge. All 41 sampled gaps per family were 0.40 mm. The stock, half and trial values below use the same local chord. The ratio uses product drag alone.

| Zone | Chord mm | Enclosed area mm² | Outline Ixx mm⁴ | Weighted drag ratio |
|---|---:|---|---|---|
| Root | 115 | 950.7 / 951.9 / 952.7 | 10146 / 10351 / 10559 | 1 / 1.012 / 1.031 |
| Mid | 92.26 | 530.1 / 530.1 / 530.1 | 2732 / 2718 / 2705 | 1 / 1.013 / 1.025 |
| Tip | 20 | 22.83 / 23.41 / 23.98 | 3.66 / 3.94 / 4.25 | Tip drag not judged |

**Structure: not assessed.** The [solid polygon integral](../../../src/CfdWorkbench.Core/Studio/StiffnessSizingEngine.cs#L75-L111) gives bending inertia of the outline (relative). The inputs contain no laminate or internal structure.
