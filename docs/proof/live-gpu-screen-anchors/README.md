---
id: proof-live-gpu-screen-anchors
title: "Live GPU screen: the angles where the panels are solved, chosen by measurement"
type: proof-pack
status: draft
owner: "@track-st-r1c"
phase: implementation
tags: [live-gpu, critical-speed, cavitation, panel-method, interpolation]
links:
  - { to: rulings, rel: depends-on }
review-by: "2027-01-31"
summary: >-
  The critical speed of the Live GPU screen is blended between angles where the panels are solved. With -4, 0 and +6 degrees it read up to
  24 % low near +3 degrees. With -1.5, +1.5 and +3.5 added, on 400 panels,
  it reads at most 3.4 % low and never above the direct 400-panel solve, on four wings 6.7 to 17.9 % thick. This is about the blend, not water: 200 panels read 3.4 % above 400, so 400 may read above a finer solve.
---

# Live GPU screen: the anchor angles

The screen solves the panels of seven stations at a few angles once for a geometry. Between them it blends the Cp at each panel node and takes
the lowest. The Cp of a node is concave in the angle, so the blend reads the critical speed low, never high. How low depends on how far apart
the angles are, and on the wing: a thin section moves its peak fast.

## Reproduce

```
dotnet run -c Release docs/proof/live-gpu-screen-anchors/measure.cs
```

It prints everything below. It calls the panel method and the lattice with the settings of the screen (400 panels, 12 strips a side), not the
simulator; `LiveGpu_MinimumCpHoldsThePanelsPeak_AndNeverReadsSaferThanTheDirectSolve` checks the simulator itself on the same four wings,
at every quarter degree.
Every figure is the critical speed shown over that of a panel solved at the point itself. Above 1 the screen reads too safe.

## The choice

Points: four wings, spans 0, 0.38, 0.85 and 0.96, eleven angles from -4 to +6 degrees. Candidates: every half degree between the old anchors.
The best set of each size is the one whose lowest reading is highest.

| added anchors | anchors (deg) | lowest | lowest, -1 to +5 | highest | lowest at every quarter degree | the same, -1 to +5 | highest at every quarter degree |
|---|---|---|---|---|---|---|---|
| 0 | -4, 0, 6 | 0.763 | 0.763 | 1.000 | 0.757 | 0.757 | 1.000 |
| 1 | -4, 0, 2, 6 | 0.901 | 0.904 | 1.000 | 0.892 | 0.904 | 1.000 |
| 2 | -4, -2.5, 0, 3, 6 | 0.942 | 0.942 | 1.000 | 0.942 | 0.942 | 1.000 |
| 3 | -4, -1.5, 0, 1.5, 3.5, 6 | 0.971 | 0.973 | 1.000 | 0.966 | 0.968 | 1.000 |
| 4 | -4, -3.5, -1.5, 0, 1.5, 3.5, 6 | 0.973 | 0.973 | 1.000 | 0.968 | 0.968 | 1.000 |

- **Built: -4, -1.5, 0, +1.5, +3.5, +6.** The aim was at most 5 % low from -1 to +5 degrees, where a wing cruises. Six anchors give 3.2 %.
- Five miss the aim, with 5.8 %. Seven gain nothing there.
- No choice reads above 1.000: the blend errs to the low side only.

The built anchors at every quarter degree, by wing.

| wing | lowest | where | lowest, -1 to +5 | where | highest |
|---|---|---|---|---|---|
| fixture | 0.983 | -2.75 deg, span 0.38 | 0.985 | 4.75 deg, span 0.85 | 1.000 |
| thick, low aspect | 0.996 | -2.75 deg, span 0.85 | 0.997 | 5 deg, span 0.85 | 1.000 |
| thin, high aspect | 0.966 | -2.75 deg, span 0.38 | 0.968 | 4.5 deg, span 0.85 | 1.000 |
| cambered | 0.980 | -2.5 deg, span 0 | 0.980 | 2 deg, span 0.96 | 1.000 |

The check holds 1.005 above, and 0.961 below, which is the lowest reading less half a percent.

## 400 panels, and not 200

With 200 panels at the same anchors, the screen read up to 3.4 % too safe against a panel of 400: 1.034 on the cambered wing at -1.5 degrees,
span 0.96, 1.029 on the thin one, 1.017 on the fixture and 1.006 on the thick one. That was the panel count and not the blend. The anchors
are solved on 400 panels, and 400 is the reference of every figure on this page.

## The time of a geometry change

Measured at 7f23bcab on the ARM64 laptop, hardware GPU path, alone on the machine: three program starts for each pair of wings, 46 changes for
each start, 276 in all, recorded from the first change on.

| wing | median from change 11 on (ms) | worst from change 11 on (ms) |
|---|---|---|
| fixture | 64.3 | 102.5 |
| thick, low aspect | 63.8 | 98.0 |
| thin, high aspect | 60.5 | 97.7 |
| cambered | 59.6 | 87.9 |

The first ten changes after a start, in ms. The program changes to the two wings of a pair by turns.

| start | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 |
|---|---|---|---|---|---|---|---|---|---|---|
| 1, fixture and thick | 223.2 | 154.1 | 167.4 | 198.7 | 158.2 | 148.2 | 133.0 | 82.2 | 69.4 | 72.4 |
| 1, thin and cambered | 225.3 | 150.8 | 159.7 | 203.6 | 112.4 | 95.7 | 96.1 | 108.0 | 96.3 | 95.3 |
| 2, fixture and thick | 234.6 | 153.6 | 162.2 | 207.7 | 158.6 | 146.1 | 143.5 | 114.2 | 80.9 | 76.6 |
| 2, thin and cambered | 228.5 | 151.2 | 161.3 | 166.6 | 162.1 | 198.6 | 191.9 | 101.9 | 97.2 | 90.0 |
| 3, fixture and thick | 228.0 | 158.3 | 159.7 | 207.7 | 175.9 | 101.5 | 100.4 | 97.8 | 97.5 | 99.5 |
| 3, thin and cambered | 230.1 | 154.1 | 178.3 | 213.5 | 149.0 | 97.9 | 100.4 | 93.2 | 93.1 | 99.9 |

The limits are a median of 100 ms and a worst of 200 ms, from the eleventh change on. The first ten are a named exception: 10 of these 60 were above
200 ms, the slowest 234.6 ms. An earlier timing, at 1cc28401, read up to 210.7 ms at the eighth change. The human accepted it: "the delay is ok"
(2026-12-30). The cause is not traced. It looks like start-up cost (Inferred).

## One added anchor is not enough

One added anchor, by its angle: the lowest reading, and the lowest from -1 to +5 degrees.

| added (deg) | lowest | lowest, -1 to +5 |
|---|---|---|
| -3.5 | 0.763 | 0.763 |
| -3 | 0.763 | 0.763 |
| -2.5 | 0.763 | 0.763 |
| -2 | 0.763 | 0.763 |
| -1.5 | 0.763 | 0.763 |
| -1 | 0.763 | 0.763 |
| -0.5 | 0.763 | 0.763 |
| 0.5 | 0.804 | 0.804 |
| 1 | 0.845 | 0.845 |
| 1.5 | 0.886 | 0.886 |
| 2 | 0.901 | 0.904 |
| 2.5 | 0.901 | 0.904 |
| 3 | 0.901 | 0.904 |
| 3.5 | 0.901 | 0.904 |
| 4 | 0.896 | 0.896 |
| 4.5 | 0.871 | 0.871 |
| 5 | 0.845 | 0.845 |
| 5.5 | 0.803 | 0.803 |

Anchors -4, 0, 6: lowest to highest over the four spans, against 400 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.969 to 0.974 | 0.955 to 0.962 | 0.963 to 0.977 | 1.000 to 1.000 | 0.966 to 0.996 | 0.961 to 0.995 | 0.924 to 0.977 | 0.925 to 0.943 | 0.952 to 0.964 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.992 to 0.996 | 0.991 to 0.998 | 0.996 to 0.999 | 1.000 to 1.000 | 0.998 to 0.998 | 0.997 to 0.997 | 0.996 to 0.996 | 0.991 to 0.994 | 0.991 to 0.994 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.943 to 0.959 | 0.901 to 0.927 | 0.904 to 0.926 | 1.000 to 1.000 | 0.867 to 0.988 | 0.809 to 0.937 | 0.763 to 0.832 | 0.825 to 0.878 | 0.912 to 0.936 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.966 to 0.982 | 0.943 to 0.969 | 0.940 to 0.968 | 1.000 to 1.000 | 0.861 to 0.999 | 0.804 to 0.998 | 0.997 to 0.998 | 0.997 to 0.998 | 0.983 to 0.999 | 1.000 to 1.000 |

Anchors -4, 0, 2, 6: lowest to highest over the four spans, against 400 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.969 to 0.974 | 0.955 to 0.962 | 0.963 to 0.977 | 1.000 to 1.000 | 0.994 to 0.999 | 1.000 to 1.000 | 0.977 to 0.997 | 0.965 to 0.974 | 0.972 to 0.978 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.992 to 0.996 | 0.991 to 0.998 | 0.996 to 0.999 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.996 to 0.997 | 0.994 to 0.996 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.943 to 0.959 | 0.901 to 0.927 | 0.904 to 0.926 | 1.000 to 1.000 | 0.981 to 0.999 | 1.000 to 1.000 | 0.926 to 0.945 | 0.910 to 0.937 | 0.945 to 0.960 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.966 to 0.982 | 0.943 to 0.969 | 0.940 to 0.968 | 1.000 to 1.000 | 0.972 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.998 to 0.999 | 0.990 to 0.999 | 1.000 to 1.000 |

Anchors -4, -2.5, 0, 3, 6: lowest to highest over the four spans, against 400 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.995 to 0.996 | 0.989 to 0.990 | 0.982 to 0.989 | 1.000 to 1.000 | 0.988 to 0.998 | 0.992 to 0.999 | 1.000 to 1.000 | 0.983 to 0.987 | 0.981 to 0.985 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.999 to 0.999 | 0.998 to 0.999 | 0.998 to 0.999 | 1.000 to 1.000 | 0.999 to 0.999 | 0.999 to 0.999 | 1.000 to 1.000 | 0.998 to 0.999 | 0.996 to 0.998 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.990 to 0.993 | 0.974 to 0.982 | 0.953 to 0.962 | 1.000 to 1.000 | 0.959 to 0.998 | 0.960 to 0.997 | 1.000 to 1.000 | 0.955 to 0.969 | 0.964 to 0.973 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.994 to 0.997 | 0.985 to 0.992 | 0.968 to 0.984 | 1.000 to 1.000 | 0.942 to 0.999 | 0.946 to 0.999 | 1.000 to 1.000 | 0.999 to 0.999 | 0.994 to 0.999 | 1.000 to 1.000 |

Anchors -4, -1.5, 0, 1.5, 3.5, 6: lowest to highest over the four spans, against 400 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.985 to 0.987 | 0.989 to 0.990 | 0.994 to 0.996 | 1.000 to 1.000 | 0.997 to 1.000 | 0.997 to 1.000 | 0.994 to 0.999 | 0.991 to 0.994 | 0.986 to 0.989 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.996 to 0.998 | 0.998 to 0.999 | 0.999 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.997 to 0.998 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.971 to 0.979 | 0.974 to 0.982 | 0.984 to 0.987 | 1.000 to 1.000 | 0.991 to 0.999 | 0.986 to 0.999 | 0.982 to 0.987 | 0.977 to 0.985 | 0.973 to 0.980 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.983 to 0.991 | 0.985 to 0.992 | 0.989 to 0.995 | 1.000 to 1.000 | 0.986 to 1.000 | 0.980 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.996 to 1.000 | 1.000 to 1.000 |

Anchors -4, -3.5, -1.5, 0, 1.5, 3.5, 6: lowest to highest over the four spans, against 400 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.992 to 0.993 | 0.991 to 0.993 | 0.994 to 0.996 | 1.000 to 1.000 | 0.997 to 1.000 | 0.997 to 1.000 | 0.994 to 0.999 | 0.991 to 0.994 | 0.986 to 0.989 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.998 to 0.999 | 0.998 to 1.000 | 0.999 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.997 to 0.998 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.985 to 0.989 | 0.981 to 0.986 | 0.984 to 0.987 | 1.000 to 1.000 | 0.991 to 0.999 | 0.986 to 0.999 | 0.982 to 0.987 | 0.977 to 0.985 | 0.973 to 0.980 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.991 to 0.995 | 0.989 to 0.994 | 0.989 to 0.995 | 1.000 to 1.000 | 0.986 to 1.000 | 0.980 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.996 to 1.000 | 1.000 to 1.000 |
