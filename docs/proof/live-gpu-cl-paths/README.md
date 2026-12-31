---
id: proof-live-gpu-cl-paths
title: "Live GPU lift coefficient: the hardware path against the managed paths, before a choice of decimals"
type: proof-pack
status: draft
owner: "@track-st-r1c"
phase: implementation
tags: [live-gpu, lift-coefficient, precision, fallback]
links:
  - { to: rulings, rel: depends-on }
review-by: "2027-01-31"
summary: >-
  The wing lift coefficient of the Live GPU headline on each path that can produce it, on ten wings from -4 to +6 degrees. The three
  lattice paths give the same number, because it comes from a vortex lattice on the processor. The preview fallback differs by up to 0.0023.
---

# Live GPU lift coefficient on each path

FR-329 (Ruling 409 D5, item j): the headline shows two decimals, and nobody had compared the paths. The measurement was made
before anything changed, at commit 9b336620.

**Decided on it, by the CFD lens, 2026-12-30.** The tier shows one number with two decimals, from the calculation on the processor that
hardware, warp and managed share. The preview fallback shows none, so at a later commit `reproduce.sh` prints NaN on that path. The words
of the number say that it does not come from the GPU flow.

## Reproduce

```
bash docs/proof/live-gpu-cl-paths/reproduce.sh <folder for the output>
```

`measure.cs` runs one process for each path and stops when the path that ran is not the one that was asked for.

## The paths, and how each was forced

| path | what it is | how it was forced |
|---|---|---|
| hardware | `LiveGpuLbmSimulator`, compute shaders on the GPU | `AllowHardwareGpu: true` |
| warp | the same, on the software renderer of Windows | `AllowHardwareGpu: false` |
| managed | the same, with its C# lattice: no Direct3D | the process refuses to load `d3d11.dll` |
| preview | `FallbackPreviewLiveSimulator`: no lattice at all | the registered provider is cleared by reflection; the factory then returns it |
| direct12, direct64 | **not paths of the tier**: a vortex lattice solved at the angle itself, as references | called directly |

As each run reported itself, on the ARM64 laptop, 2026-12-30:

- path hardware: adapter "NVIDIA RTX Spark N1X (6144-core Blackwell RTX GPU)"; source "gpu-d3d11-d3q19/1: d3d11-hardware 128x96x64"; grid 128 x 96 x 64; hardware True
- path warp: adapter "Microsoft Basic Render Driver (WARP)"; source "gpu-d3d11-d3q19/1: d3d11-warp 64x48x32"; grid 64 x 48 x 32; hardware False
- path managed: adapter "Managed C# D3Q19 CPU Fallback"; source "gpu-d3d11-d3q19/1: cpu-d3q19 64x48x32"; grid 64 x 48 x 32; hardware False
- path preview: adapter "Managed Preview Fallback"; source "gpu-d3d11-d3q19/1: fallback"; grid 64 x 48 x 32; hardware False
- path direct12: 12 strips a side, 2 chordwise, cosine/cosine, wake 20 spans
- path direct64: 64 strips a side, 4 chordwise, cosine/cosine, wake 20 spans

## Settings

- Point: 16 kn, no yaw, no pitch, sea water at 18 degrees C, reference depth 0.45 m, angles -4 to +6 in steps of 1. Two sub-steps a frame.
- Lattice Boltzmann, on hardware, warp and managed: D3Q19, inflow 0.085 in lattice units, omega 1.93, Smagorinsky constant 0.14. The
  grid differs between hardware and the other two. **None of this enters the number**: the lift coefficient of these three paths comes
  from a vortex lattice solved on the processor.
- Vortex lattice of hardware, warp and managed: 12 strips a side, 2 chordwise, solved at -4, 0 and +6 degrees; the coefficient between
  these angles is a straight line.
- Vortex lattice of preview: 16 strips a side, 2 chordwise, solved at the angle itself.
- Wings: the eight of `LiveGpuLbmSimulatorTests.cs`, `docs/examples/foildsl/foil-basic.foil` and
  `docs/proof/fr077-speed-range/tapered.foil`.

## Result

110 points. The last three columns count the points where the two texts differ.

| pair | largest difference | where | one decimal | two decimals | three decimals |
|---|---|---|---|---|---|
| hardware against warp | 0.00000 | live twist 0.0 sweep 0, -4 deg | 0 | 0 | 0 |
| hardware against managed | 0.00000 | live twist 0.0 sweep 0, -4 deg | 0 | 0 | 0 |
| hardware against preview | +0.00226 | foil-basic, 6 deg | 2 | 6 | 70 |
| managed against preview | +0.00226 | foil-basic, 6 deg | 2 | 6 | 70 |
| hardware against direct12 | -0.00078 | live twist 0.0 sweep 0, 3 deg | 0 | 3 | 23 |
| preview against direct64 | +0.00661 | live twist 0.0 sweep 0, 6 deg | 3 | 27 | 96 |
| hardware against direct64 | +0.00883 | live twist 0.0 sweep 0, 6 deg | 5 | 33 | 100 |

- Hardware, warp and managed agree at every point, to the five decimals printed below. **Verified** here. The cause is in the source: all
  three read `aero.ClSteady` (`LiveGpuLbmSimulator.cs`). So this comparison says nothing about the accuracy of the lattice Boltzmann field.
- Hardware and preview differ by up to 0.0023. Two causes: 12 strips against 16, and the straight line between three angles. The line alone
  costs up to 0.0008 (hardware against direct12).
- Two texts can differ at one decimal although the numbers differ by 0.002: a value near a rounding edge falls on either side. No number
  of decimals makes two different numbers read the same at every point.
- Against 64 strips a side the number of the tier is up to 0.0088 away. That is a difference between two grids of one method, not an error
  against a measurement or a 3D run.

## Every point

| wing | surface hash | angle (deg) | hardware | warp | managed | preview | direct12 | direct64 | hardware - preview |
|---|---|---|---|---|---|---|---|---|---|
| live twist 0.0 sweep 0 | 9bb08529be9e | -4 | -0.31260 | -0.31260 | -0.31260 | -0.31134 | -0.31260 | -0.31008 | -0.00126 |
| live twist 0.0 sweep 0 | 9bb08529be9e | -3 | -0.22531 | -0.22531 | -0.22531 | -0.22455 | -0.22546 | -0.22409 | -0.00076 |
| live twist 0.0 sweep 0 | 9bb08529be9e | -2 | -0.13802 | -0.13802 | -0.13802 | -0.13762 | -0.13819 | -0.13795 | -0.00039 |
| live twist 0.0 sweep 0 | 9bb08529be9e | -1 | -0.05073 | -0.05073 | -0.05073 | -0.05061 | -0.05083 | -0.05173 | -0.00011 |
| live twist 0.0 sweep 0 | 9bb08529be9e | 0 | 0.03656 | 0.03656 | 0.03656 | 0.03643 | 0.03656 | 0.03453 | +0.00013 |
| live twist 0.0 sweep 0 | 9bb08529be9e | 1 | 0.12359 | 0.12359 | 0.12359 | 0.12346 | 0.12394 | 0.12077 | +0.00013 |
| live twist 0.0 sweep 0 | 9bb08529be9e | 2 | 0.21062 | 0.21062 | 0.21062 | 0.21041 | 0.21124 | 0.20694 | +0.00020 |
| live twist 0.0 sweep 0 | 9bb08529be9e | 3 | 0.29764 | 0.29764 | 0.29764 | 0.29725 | 0.29843 | 0.29298 | +0.00040 |
| live twist 0.0 sweep 0 | 9bb08529be9e | 4 | 0.38467 | 0.38467 | 0.38467 | 0.38391 | 0.38543 | 0.37886 | +0.00076 |
| live twist 0.0 sweep 0 | 9bb08529be9e | 5 | 0.47170 | 0.47170 | 0.47170 | 0.47034 | 0.47222 | 0.46451 | +0.00136 |
| live twist 0.0 sweep 0 | 9bb08529be9e | 6 | 0.55872 | 0.55872 | 0.55872 | 0.55650 | 0.55872 | 0.54989 | +0.00222 |
| live twist 0.0 sweep 10 | b85646ee074d | -4 | -0.31255 | -0.31255 | -0.31255 | -0.31139 | -0.31255 | -0.31025 | -0.00116 |
| live twist 0.0 sweep 10 | b85646ee074d | -3 | -0.22527 | -0.22527 | -0.22527 | -0.22459 | -0.22543 | -0.22420 | -0.00069 |
| live twist 0.0 sweep 10 | b85646ee074d | -2 | -0.13800 | -0.13800 | -0.13800 | -0.13765 | -0.13817 | -0.13802 | -0.00035 |
| live twist 0.0 sweep 10 | b85646ee074d | -1 | -0.05072 | -0.05072 | -0.05072 | -0.05062 | -0.05082 | -0.05175 | -0.00010 |
| live twist 0.0 sweep 10 | b85646ee074d | 0 | 0.03655 | 0.03655 | 0.03655 | 0.03644 | 0.03655 | 0.03455 | +0.00012 |
| live twist 0.0 sweep 10 | b85646ee074d | 1 | 0.12357 | 0.12357 | 0.12357 | 0.12348 | 0.12391 | 0.12084 | +0.00009 |
| live twist 0.0 sweep 10 | b85646ee074d | 2 | 0.21058 | 0.21058 | 0.21058 | 0.21045 | 0.21121 | 0.20706 | +0.00013 |
| live twist 0.0 sweep 10 | b85646ee074d | 3 | 0.29759 | 0.29759 | 0.29759 | 0.29730 | 0.29837 | 0.29315 | +0.00029 |
| live twist 0.0 sweep 10 | b85646ee074d | 4 | 0.38461 | 0.38461 | 0.38461 | 0.38398 | 0.38537 | 0.37907 | +0.00063 |
| live twist 0.0 sweep 10 | b85646ee074d | 5 | 0.47162 | 0.47162 | 0.47162 | 0.47043 | 0.47214 | 0.46477 | +0.00119 |
| live twist 0.0 sweep 10 | b85646ee074d | 6 | 0.55863 | 0.55863 | 0.55863 | 0.55660 | 0.55863 | 0.55020 | +0.00203 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | -4 | -0.35041 | -0.35041 | -0.35041 | -0.34916 | -0.35041 | -0.34773 | -0.00124 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | -3 | -0.26320 | -0.26320 | -0.26320 | -0.26244 | -0.26339 | -0.26174 | -0.00077 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | -2 | -0.17600 | -0.17600 | -0.17600 | -0.17555 | -0.17621 | -0.17559 | -0.00045 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | -1 | -0.08880 | -0.08880 | -0.08880 | -0.08857 | -0.08893 | -0.08933 | -0.00023 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | 0 | -0.00159 | -0.00159 | -0.00159 | -0.00153 | -0.00159 | -0.00302 | -0.00007 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | 1 | 0.08545 | 0.08545 | 0.08545 | 0.08552 | 0.08575 | 0.08329 | -0.00007 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | 2 | 0.17249 | 0.17249 | 0.17249 | 0.17251 | 0.17303 | 0.16955 | -0.00002 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | 3 | 0.25952 | 0.25952 | 0.25952 | 0.25940 | 0.26021 | 0.25571 | +0.00013 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | 4 | 0.34656 | 0.34656 | 0.34656 | 0.34613 | 0.34724 | 0.34172 | +0.00043 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | 5 | 0.43360 | 0.43360 | 0.43360 | 0.43266 | 0.43407 | 0.42752 | +0.00094 |
| live twist -1.0 sweep 18 | cde1bdaaf68a | 6 | 0.52064 | 0.52064 | 0.52064 | 0.51893 | 0.52064 | 0.51307 | +0.00171 |
| live twist -1.0 sweep 20 | b715c47812cb | -4 | -0.35035 | -0.35035 | -0.35035 | -0.34913 | -0.35035 | -0.34772 | -0.00122 |
| live twist -1.0 sweep 20 | b715c47812cb | -3 | -0.26316 | -0.26316 | -0.26316 | -0.26241 | -0.26334 | -0.26172 | -0.00075 |
| live twist -1.0 sweep 20 | b715c47812cb | -2 | -0.17596 | -0.17596 | -0.17596 | -0.17553 | -0.17617 | -0.17557 | -0.00044 |
| live twist -1.0 sweep 20 | b715c47812cb | -1 | -0.08877 | -0.08877 | -0.08877 | -0.08855 | -0.08890 | -0.08932 | -0.00022 |
| live twist -1.0 sweep 20 | b715c47812cb | 0 | -0.00158 | -0.00158 | -0.00158 | -0.00151 | -0.00158 | -0.00300 | -0.00007 |
| live twist -1.0 sweep 20 | b715c47812cb | 1 | 0.08545 | 0.08545 | 0.08545 | 0.08552 | 0.08575 | 0.08331 | -0.00008 |
| live twist -1.0 sweep 20 | b715c47812cb | 2 | 0.17248 | 0.17248 | 0.17248 | 0.17251 | 0.17302 | 0.16957 | -0.00003 |
| live twist -1.0 sweep 20 | b715c47812cb | 3 | 0.25950 | 0.25950 | 0.25950 | 0.25939 | 0.26019 | 0.25573 | +0.00011 |
| live twist -1.0 sweep 20 | b715c47812cb | 4 | 0.34653 | 0.34653 | 0.34653 | 0.34612 | 0.34721 | 0.34174 | +0.00041 |
| live twist -1.0 sweep 20 | b715c47812cb | 5 | 0.43356 | 0.43356 | 0.43356 | 0.43265 | 0.43403 | 0.42754 | +0.00091 |
| live twist -1.0 sweep 20 | b715c47812cb | 6 | 0.52058 | 0.52058 | 0.52058 | 0.51892 | 0.52058 | 0.51309 | +0.00167 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | -4 | -0.35787 | -0.35787 | -0.35787 | -0.35664 | -0.35787 | -0.35518 | -0.00123 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | -3 | -0.27070 | -0.27070 | -0.27070 | -0.26994 | -0.27089 | -0.26920 | -0.00076 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | -2 | -0.18353 | -0.18353 | -0.18353 | -0.18308 | -0.18374 | -0.18306 | -0.00045 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | -1 | -0.09636 | -0.09636 | -0.09636 | -0.09611 | -0.09649 | -0.09681 | -0.00025 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | 0 | -0.00918 | -0.00918 | -0.00918 | -0.00908 | -0.00918 | -0.01050 | -0.00010 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | 1 | 0.07784 | 0.07784 | 0.07784 | 0.07795 | 0.07813 | 0.07581 | -0.00011 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | 2 | 0.16487 | 0.16487 | 0.16487 | 0.16493 | 0.16540 | 0.16208 | -0.00006 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | 3 | 0.25189 | 0.25189 | 0.25189 | 0.25182 | 0.25257 | 0.24825 | +0.00008 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | 4 | 0.33892 | 0.33892 | 0.33892 | 0.33855 | 0.33958 | 0.33427 | +0.00037 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | 5 | 0.42594 | 0.42594 | 0.42594 | 0.42509 | 0.42640 | 0.42009 | +0.00086 |
| live twist -1.2 sweep 22 | c91cdb40dc2d | 6 | 0.51297 | 0.51297 | 0.51297 | 0.51137 | 0.51297 | 0.50566 | +0.00160 |
| live twist -1.5 sweep 36 | 80fce5342d8f | -4 | -0.36859 | -0.36859 | -0.36859 | -0.36748 | -0.36859 | -0.36610 | -0.00111 |
| live twist -1.5 sweep 36 | 80fce5342d8f | -3 | -0.28155 | -0.28155 | -0.28155 | -0.28088 | -0.28175 | -0.28017 | -0.00067 |
| live twist -1.5 sweep 36 | 80fce5342d8f | -2 | -0.19451 | -0.19451 | -0.19451 | -0.19411 | -0.19474 | -0.19408 | -0.00040 |
| live twist -1.5 sweep 36 | 80fce5342d8f | -1 | -0.10748 | -0.10748 | -0.10748 | -0.10723 | -0.10762 | -0.10787 | -0.00024 |
| live twist -1.5 sweep 36 | 80fce5342d8f | 0 | -0.02044 | -0.02044 | -0.02044 | -0.02029 | -0.02044 | -0.02160 | -0.00015 |
| live twist -1.5 sweep 36 | 80fce5342d8f | 1 | 0.06648 | 0.06648 | 0.06648 | 0.06666 | 0.06675 | 0.06468 | -0.00018 |
| live twist -1.5 sweep 36 | 80fce5342d8f | 2 | 0.15340 | 0.15340 | 0.15340 | 0.15357 | 0.15390 | 0.15092 | -0.00017 |
| live twist -1.5 sweep 36 | 80fce5342d8f | 3 | 0.24032 | 0.24032 | 0.24032 | 0.24039 | 0.24096 | 0.23707 | -0.00007 |
| live twist -1.5 sweep 36 | 80fce5342d8f | 4 | 0.32724 | 0.32724 | 0.32724 | 0.32706 | 0.32788 | 0.32308 | +0.00017 |
| live twist -1.5 sweep 36 | 80fce5342d8f | 5 | 0.41416 | 0.41416 | 0.41416 | 0.41355 | 0.41460 | 0.40889 | +0.00061 |
| live twist -1.5 sweep 36 | 80fce5342d8f | 6 | 0.50108 | 0.50108 | 0.50108 | 0.49978 | 0.50108 | 0.49446 | +0.00129 |
| live twist -2.0 sweep 20 | eac903d46d9d | -4 | -0.38830 | -0.38830 | -0.38830 | -0.38691 | -0.38830 | -0.38513 | -0.00139 |
| live twist -2.0 sweep 20 | eac903d46d9d | -3 | -0.30115 | -0.30115 | -0.30115 | -0.30026 | -0.30136 | -0.29920 | -0.00089 |
| live twist -2.0 sweep 20 | eac903d46d9d | -2 | -0.21399 | -0.21399 | -0.21399 | -0.21343 | -0.21424 | -0.21310 | -0.00056 |
| live twist -2.0 sweep 20 | eac903d46d9d | -1 | -0.12684 | -0.12684 | -0.12684 | -0.12648 | -0.12700 | -0.12688 | -0.00036 |
| live twist -2.0 sweep 20 | eac903d46d9d | 0 | -0.03969 | -0.03969 | -0.03969 | -0.03946 | -0.03969 | -0.04058 | -0.00023 |
| live twist -2.0 sweep 20 | eac903d46d9d | 1 | 0.04739 | 0.04739 | 0.04739 | 0.04758 | 0.04764 | 0.04574 | -0.00019 |
| live twist -2.0 sweep 20 | eac903d46d9d | 2 | 0.13447 | 0.13447 | 0.13447 | 0.13459 | 0.13494 | 0.13203 | -0.00012 |
| live twist -2.0 sweep 20 | eac903d46d9d | 3 | 0.22156 | 0.22156 | 0.22156 | 0.22152 | 0.22216 | 0.21824 | +0.00003 |
| live twist -2.0 sweep 20 | eac903d46d9d | 4 | 0.30864 | 0.30864 | 0.30864 | 0.30832 | 0.30924 | 0.30431 | +0.00032 |
| live twist -2.0 sweep 20 | eac903d46d9d | 5 | 0.39572 | 0.39572 | 0.39572 | 0.39493 | 0.39614 | 0.39020 | +0.00079 |
| live twist -2.0 sweep 20 | eac903d46d9d | 6 | 0.48280 | 0.48280 | 0.48280 | 0.48130 | 0.48280 | 0.47585 | +0.00150 |
| live twist -2.5 sweep 34 | 20313c00ea7f | -4 | -0.40650 | -0.40650 | -0.40650 | -0.40522 | -0.40650 | -0.40345 | -0.00128 |
| live twist -2.5 sweep 34 | 20313c00ea7f | -3 | -0.31948 | -0.31948 | -0.31948 | -0.31867 | -0.31971 | -0.31759 | -0.00081 |
| live twist -2.5 sweep 34 | 20313c00ea7f | -2 | -0.23247 | -0.23247 | -0.23247 | -0.23194 | -0.23273 | -0.23154 | -0.00052 |
| live twist -2.5 sweep 34 | 20313c00ea7f | -1 | -0.14545 | -0.14545 | -0.14545 | -0.14508 | -0.14562 | -0.14536 | -0.00037 |
| live twist -2.5 sweep 34 | 20313c00ea7f | 0 | -0.05844 | -0.05844 | -0.05844 | -0.05814 | -0.05844 | -0.05909 | -0.00030 |
| live twist -2.5 sweep 34 | 20313c00ea7f | 1 | 0.02856 | 0.02856 | 0.02856 | 0.02883 | 0.02878 | 0.02721 | -0.00027 |
| live twist -2.5 sweep 34 | 20313c00ea7f | 2 | 0.11555 | 0.11555 | 0.11555 | 0.11578 | 0.11598 | 0.11348 | -0.00023 |
| live twist -2.5 sweep 34 | 20313c00ea7f | 3 | 0.20255 | 0.20255 | 0.20255 | 0.20266 | 0.20311 | 0.19968 | -0.00011 |
| live twist -2.5 sweep 34 | 20313c00ea7f | 4 | 0.28954 | 0.28954 | 0.28954 | 0.28942 | 0.29011 | 0.28576 | +0.00013 |
| live twist -2.5 sweep 34 | 20313c00ea7f | 5 | 0.37654 | 0.37654 | 0.37654 | 0.37600 | 0.37693 | 0.37166 | +0.00054 |
| live twist -2.5 sweep 34 | 20313c00ea7f | 6 | 0.46353 | 0.46353 | 0.46353 | 0.46235 | 0.46353 | 0.45734 | +0.00118 |
| foil-basic | f4181fe57850 | -4 | -0.36631 | -0.36631 | -0.36631 | -0.36441 | -0.36631 | -0.36032 | -0.00190 |
| foil-basic | f4181fe57850 | -3 | -0.28624 | -0.28624 | -0.28624 | -0.28498 | -0.28646 | -0.28178 | -0.00126 |
| foil-basic | f4181fe57850 | -2 | -0.20617 | -0.20617 | -0.20617 | -0.20537 | -0.20643 | -0.20306 | -0.00080 |
| foil-basic | f4181fe57850 | -1 | -0.12610 | -0.12610 | -0.12610 | -0.12562 | -0.12627 | -0.12421 | -0.00048 |
| foil-basic | f4181fe57850 | 0 | -0.04603 | -0.04603 | -0.04603 | -0.04580 | -0.04603 | -0.04528 | -0.00024 |
| foil-basic | f4181fe57850 | 1 | 0.03400 | 0.03400 | 0.03400 | 0.03406 | 0.03424 | 0.03368 | -0.00006 |
| foil-basic | f4181fe57850 | 2 | 0.11402 | 0.11402 | 0.11402 | 0.11388 | 0.11448 | 0.11261 | +0.00014 |
| foil-basic | f4181fe57850 | 3 | 0.19405 | 0.19405 | 0.19405 | 0.19363 | 0.19464 | 0.19147 | +0.00042 |
| foil-basic | f4181fe57850 | 4 | 0.27408 | 0.27408 | 0.27408 | 0.27324 | 0.27467 | 0.27019 | +0.00084 |
| foil-basic | f4181fe57850 | 5 | 0.35411 | 0.35411 | 0.35411 | 0.35268 | 0.35452 | 0.34873 | +0.00143 |
| foil-basic | f4181fe57850 | 6 | 0.43414 | 0.43414 | 0.43414 | 0.43188 | 0.43414 | 0.42704 | +0.00226 |
| tapered (fr077) | ffb1e670a87e | -4 | -0.34714 | -0.34714 | -0.34714 | -0.34531 | -0.34714 | -0.34127 | -0.00183 |
| tapered (fr077) | ffb1e670a87e | -3 | -0.27059 | -0.27059 | -0.27059 | -0.26939 | -0.27081 | -0.26624 | -0.00120 |
| tapered (fr077) | ffb1e670a87e | -2 | -0.19403 | -0.19403 | -0.19403 | -0.19328 | -0.19430 | -0.19103 | -0.00075 |
| tapered (fr077) | ffb1e670a87e | -1 | -0.11748 | -0.11748 | -0.11748 | -0.11705 | -0.11766 | -0.11569 | -0.00044 |
| tapered (fr077) | ffb1e670a87e | 0 | -0.04093 | -0.04093 | -0.04093 | -0.04073 | -0.04093 | -0.04026 | -0.00020 |
| tapered (fr077) | ffb1e670a87e | 1 | 0.03556 | 0.03556 | 0.03556 | 0.03561 | 0.03582 | 0.03518 | -0.00005 |
| tapered (fr077) | ffb1e670a87e | 2 | 0.11205 | 0.11205 | 0.11205 | 0.11192 | 0.11253 | 0.11060 | +0.00013 |
| tapered (fr077) | ffb1e670a87e | 3 | 0.18854 | 0.18854 | 0.18854 | 0.18815 | 0.18916 | 0.18593 | +0.00039 |
| tapered (fr077) | ffb1e670a87e | 4 | 0.26503 | 0.26503 | 0.26503 | 0.26423 | 0.26566 | 0.26112 | +0.00080 |
| tapered (fr077) | ffb1e670a87e | 5 | 0.34152 | 0.34152 | 0.34152 | 0.34012 | 0.34196 | 0.33612 | +0.00139 |
| tapered (fr077) | ffb1e670a87e | 6 | 0.41801 | 0.41801 | 0.41801 | 0.41577 | 0.41801 | 0.41087 | +0.00224 |
