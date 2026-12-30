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
  23 % low near +3 degrees. With -1.5, +1.5 and +3.5 added it reads at most 3.5 % low on four wings, at every quarter degree, and no more too safe than before.
---

# Live GPU screen: the anchor angles

The screen solves the panels of seven stations at a few angles once for a geometry. Between them it blends the Cp at each panel node and takes
the lowest. The Cp of a node is concave in the angle, so the blend reads the critical speed low, never high. How low depends on how far apart
the angles are, and on the wing: a thin section moves its peak fast.

## Reproduce

```
dotnet run -c Release docs/proof/live-gpu-screen-anchors/measure.cs
```

It prints everything below. It calls the panel method and the lattice with the settings of the screen (200 panels, 12 strips a side), not the
simulator; `LiveGpu_MinimumCpHoldsThePanelsPeak_AndNeverReadsSaferThanTheDirectSolve` checks the simulator itself on the same four wings,
at every quarter degree.
Every figure is the critical speed shown over that of a panel solved at the point itself. Above 1 the screen reads too safe.

## The choice

Points: four wings, spans 0, 0.38, 0.85 and 0.96, eleven angles from -4 to +6 degrees. Candidates: every half degree between the old anchors.
The best set of each size is the one whose lowest reading is highest.

| added anchors | anchors (deg) | lowest | lowest, -1 to +5 | highest, 200 panels | highest, 400 panels | lowest at every quarter degree | the same, -1 to +5 |
|---|---|---|---|---|---|---|---|
| 0 | -4, 0, 6 | 0.772 | 0.772 | 1.000 | 1.029 | 0.770 | 0.770 |
| 1 | -4, 0, 2, 6 | 0.902 | 0.908 | 1.000 | 1.029 | 0.897 | 0.908 |
| 2 | -4, -2.5, 0, 3, 6 | 0.941 | 0.941 | 1.000 | 1.029 | 0.941 | 0.941 |
| 3 | -4, -1.5, 0, 1.5, 3.5, 6 | 0.968 | 0.972 | 1.000 | 1.029 | 0.965 | 0.967 |
| 4 | -4, -3.5, -1.5, 0, 1.5, 3.5, 6 | 0.972 | 0.972 | 1.000 | 1.029 | 0.967 | 0.967 |

- **Built: -4, -1.5, 0, +1.5, +3.5, +6.** The aim was at most 5 % low from -1 to +5 degrees, where a wing cruises. Six anchors give 2.8 %.
- Five miss the aim, with 5.9 %. Seven gain nothing there.
- The unsafe side does not move with the choice: 1.000 against 200 panels, and 1.029 against 400, which is the panel count and not the blend.

The time of a geometry change is in the receipt of the round, and is not part of this page.

## One added anchor is not enough

One added anchor, by its angle: the lowest reading, and the lowest from -1 to +5 degrees.

| added (deg) | lowest | lowest, -1 to +5 |
|---|---|---|
| -3.5 | 0.772 | 0.772 |
| -3 | 0.772 | 0.772 |
| -2.5 | 0.772 | 0.772 |
| -2 | 0.772 | 0.772 |
| -1.5 | 0.772 | 0.772 |
| -1 | 0.772 | 0.772 |
| -0.5 | 0.772 | 0.772 |
| 0.5 | 0.813 | 0.813 |
| 1 | 0.851 | 0.851 |
| 1.5 | 0.893 | 0.893 |
| 2 | 0.902 | 0.908 |
| 2.5 | 0.902 | 0.908 |
| 3 | 0.902 | 0.908 |
| 3.5 | 0.902 | 0.908 |
| 4 | 0.897 | 0.897 |
| 4.5 | 0.876 | 0.876 |
| 5 | 0.851 | 0.851 |
| 5.5 | 0.813 | 0.813 |

Anchors -4, 0, 6: lowest to highest over the four spans, against 200 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.968 to 0.975 | 0.956 to 0.965 | 0.963 to 0.978 | 1.000 to 1.000 | 0.968 to 0.996 | 0.963 to 0.995 | 0.927 to 0.980 | 0.928 to 0.946 | 0.953 to 0.966 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.992 to 0.996 | 0.991 to 0.998 | 0.997 to 0.999 | 1.000 to 1.000 | 0.998 to 0.998 | 0.997 to 0.997 | 0.996 to 0.996 | 0.991 to 0.995 | 0.991 to 0.994 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.940 to 0.955 | 0.902 to 0.936 | 0.908 to 0.924 | 1.000 to 1.000 | 0.878 to 0.990 | 0.818 to 0.946 | 0.772 to 0.839 | 0.831 to 0.880 | 0.915 to 0.939 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.965 to 0.980 | 0.938 to 0.966 | 0.943 to 0.973 | 1.000 to 1.000 | 0.868 to 0.999 | 0.807 to 0.998 | 0.997 to 0.998 | 0.997 to 0.998 | 0.984 to 0.998 | 1.000 to 1.000 |

Anchors -4, 0, 2, 6: lowest to highest over the four spans, against 200 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.968 to 0.975 | 0.956 to 0.965 | 0.963 to 0.978 | 1.000 to 1.000 | 0.994 to 0.999 | 1.000 to 1.000 | 0.978 to 0.997 | 0.965 to 0.975 | 0.972 to 0.979 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.992 to 0.996 | 0.991 to 0.998 | 0.997 to 0.999 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.996 to 0.998 | 0.994 to 0.996 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.940 to 0.955 | 0.902 to 0.936 | 0.908 to 0.924 | 1.000 to 1.000 | 0.983 to 0.999 | 1.000 to 1.000 | 0.929 to 0.948 | 0.918 to 0.941 | 0.946 to 0.962 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.965 to 0.980 | 0.938 to 0.966 | 0.943 to 0.973 | 1.000 to 1.000 | 0.969 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.998 to 0.999 | 0.991 to 0.999 | 1.000 to 1.000 |

Anchors -4, -2.5, 0, 3, 6: lowest to highest over the four spans, against 200 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.994 to 0.996 | 0.989 to 0.991 | 0.981 to 0.989 | 1.000 to 1.000 | 0.988 to 0.998 | 0.992 to 0.999 | 1.000 to 1.000 | 0.982 to 0.988 | 0.982 to 0.986 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.999 to 0.999 | 0.998 to 0.999 | 0.998 to 0.999 | 1.000 to 1.000 | 0.999 to 0.999 | 0.999 to 0.999 | 1.000 to 1.000 | 0.998 to 0.999 | 0.996 to 0.998 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.989 to 0.992 | 0.973 to 0.983 | 0.953 to 0.962 | 1.000 to 1.000 | 0.962 to 0.997 | 0.962 to 0.997 | 1.000 to 1.000 | 0.956 to 0.971 | 0.963 to 0.974 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.994 to 0.997 | 0.983 to 0.991 | 0.970 to 0.986 | 1.000 to 1.000 | 0.941 to 0.999 | 0.944 to 0.999 | 1.000 to 1.000 | 0.999 to 0.999 | 0.994 to 0.999 | 1.000 to 1.000 |

Anchors -4, -1.5, 0, 1.5, 3.5, 6: lowest to highest over the four spans, against 200 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.984 to 0.988 | 0.989 to 0.991 | 0.993 to 0.996 | 1.000 to 1.000 | 0.997 to 1.000 | 0.997 to 1.000 | 0.994 to 0.999 | 0.991 to 0.994 | 0.987 to 0.989 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.996 to 0.998 | 0.998 to 0.999 | 0.999 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.997 to 0.998 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.968 to 0.977 | 0.973 to 0.983 | 0.983 to 0.990 | 1.000 to 1.000 | 0.992 to 0.999 | 0.986 to 0.999 | 0.983 to 0.987 | 0.978 to 0.985 | 0.972 to 0.981 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.982 to 0.990 | 0.984 to 0.991 | 0.990 to 0.995 | 1.000 to 1.000 | 0.984 to 1.000 | 0.978 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.996 to 1.000 | 1.000 to 1.000 |

Anchors -4, -3.5, -1.5, 0, 1.5, 3.5, 6: lowest to highest over the four spans, against 200 panels.

| wing | -4 | -3 | -2 | -1 | 0 | +1 | +2 | +3 | +4 | +5 | +6 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| fixture | 1.000 to 1.000 | 0.992 to 0.994 | 0.992 to 0.993 | 0.993 to 0.996 | 1.000 to 1.000 | 0.997 to 1.000 | 0.997 to 1.000 | 0.994 to 0.999 | 0.991 to 0.994 | 0.987 to 0.989 | 1.000 to 1.000 |
| thick, low aspect | 1.000 to 1.000 | 0.998 to 0.999 | 0.998 to 1.000 | 0.999 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.999 to 0.999 | 0.997 to 0.998 | 1.000 to 1.000 |
| thin, high aspect | 1.000 to 1.000 | 0.984 to 0.988 | 0.980 to 0.987 | 0.983 to 0.990 | 1.000 to 1.000 | 0.992 to 0.999 | 0.986 to 0.999 | 0.983 to 0.987 | 0.978 to 0.985 | 0.972 to 0.981 | 1.000 to 1.000 |
| cambered | 1.000 to 1.000 | 0.991 to 0.995 | 0.988 to 0.993 | 0.990 to 0.995 | 1.000 to 1.000 | 0.984 to 1.000 | 0.978 to 1.000 | 1.000 to 1.000 | 1.000 to 1.000 | 0.996 to 1.000 | 1.000 to 1.000 |
