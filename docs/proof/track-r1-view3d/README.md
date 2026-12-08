---
id: proof-track-r1-view3d
title: "Proof - track R1: 3D readiness budgets (orbit 33 ms, camera step 8 ms, WindowRenderPlan3d)"
type: proof-pack
status: draft
owner: "@claude-followups2-owner"
tags: [proof, performance, desktop, readiness, view3d]
links:
  - { to: coordination-readiness-and-frame-followups, rel: implements }
  - { to: proof-track-n2-load-source, rel: relates-to }
  - { to: proof-track-q-moving-frame, rel: relates-to }
review-by: "2026-12-21"
summary: >-
  Track R1's evidence: the decision rule written before any run, the camera-step clearance runs, the orbit frame
  attribution, the fix or the floor, the WindowRenderPlan3d margin, the cube-click flake rate, rings and gates.
---

# Proof - track R1

Branch `perf/view3d-readiness-budgets`, base main `d38bc931`. One ARM64 Windows laptop at 200 %, Release builds, one
agent alone on the machine. Logs and uncommitted probes live in the session scratchpad, folder `track-r1/`, outside git.

## 1. Decision rule (written before any run)
- **Load.** A run counts as quiet when its `READINESS-LOAD` line reads a load below 3.0 (Ruling 298, Windows
  other-busy-CPUs). A run at or above 3.0 is recorded and does not count, for or against.
- **Alone run.** `CfdWorkbench.Desktop.Tests.exe --harness --readiness` (Release) with `CFD_TEST_ONLY=<check>`.
- **Orbit fixed** when (a) 3 of 3 consecutive quiet alone runs print `PASS Readiness_OrbitFrameP95Under33Ms`
  (p95 <= 33 ms), and (b) 3 rings of `bash tools/readiness-ring.sh` exit 0 with that check PASS in each quiet ring.
  Only then is its known-failures line removed. One quiet FAIL in the 3 alone runs means not fixed.
- **CameraStep cleared** when n >= 10 consecutive quiet alone runs all print PASS (every step's p95 <= 8 ms), with
  each run's load recorded, and the 3 end-state rings show it PASS. One quiet FAIL means not cleared; the line stays.
- **Attribution** is accepted when the parts of the orbit frame (pointer move and camera, layout, scene/mesh build,
  draw) sum to within 10 % of the timed frame, mean of the warm frames, over 3 quiet alone runs.
- **The measurement is fixed (TA C9).** The timed region, the 48 frames, the 8-frame warm-up and the p95 index stay
  unchanged in the diff; probes that add timers are scratch only and never committed.
- **WindowRenderPlan3d** (Ruling 299): its value and margin (33 - value) are reported from every run that prints it.
- **Cube flake.** `View3d_CubeFaceClick_PresetOrthographicAndAnnounced` alone, >= 10 runs. A failure in any run is a
  reproduction; zero failures is recorded as 0 of n with the earlier 1 of 23 full runs.

## 2. Baseline (b9d86cbb = main d38bc931's code, 3 alone runs of all three checks)
| run | orbit p95 (load) | CameraStep | WindowRenderPlan3d median (load) |
|---|---|---|---|
| 1 | 37.49 ms FAIL (0.58) | FAIL `side_arrow_pan` 14.46 ms (0.41), event p95 14.44 | 29.47 ms (0.41) |
| 2 | 39.68 ms FAIL (0.57) | PASS (worst 1.28) | 28.30 ms (0.49) |
| 3 | 40.46 ms FAIL (0.52) | PASS (worst 2.06) | 27.51 ms (0.49) |

The orbit's red with N2's load source: `FAIL Readiness_OrbitFrameP95Under33Ms Exception:
Readiness_OrbitFrameP95Under33Ms 37.49 ms is over 33 ms at load 0.58 (gate 3)`. CameraStep was listed `LISTED-STALE`
in N2's rings by chance: it still failed alone at quiet load on main's code (run 1), so Q's read reduction did not clear
it (Verified by that run).

## 3. Orbit attribution (before the fix, uncommitted probe, 3 quiet runs at 0.48, 0.52, 0.46; 40 warm frames each)
Timestamps split the timed region; `bitmap.Render` is split inside `SurfaceRenderer.Render` (the mesh build, then the
custom draw that `RenderTargetBitmap` runs synchronously). The build is split again around the edge map and the sort.

| part | mean ms | share |
|---|---|---|
| pointer move (live camera, cube, title) | 0.38 | 1.9 % |
| `Window.UpdateLayout` | 0.42 | 2.1 % |
| mesh build: projection and triangle classification | 2.96 | 14.7 % |
| mesh build: per-frame edge dictionary (`Edges`) | 4.72 | 23.4 % |
| mesh build: painter's sort | 2.94 | 14.6 % |
| mesh build: layers and batches | 4.19 | 20.8 % |
| Skia draw into the bitmap (custom operation) | 4.43 | 21.9 % |
| other (render bookkeeping) | 0.15 | 0.7 % |
| **sum of parts** | **20.19** | against the timer 20.19 (0.0 %) |

**The p95 is the tail, not the mean.** The p95 is the 3rd-slowest of 40 frames. Those frames (31-47 ms) differ from the
median frame only in the mesh build (23-41 ms against ~13); move, layout and draw are unchanged. Every frame allocated
8.8 MB on the UI thread (`alloc_kb` 8755-8817), most of it large-object arrays from the edge dictionary (48 200 edges,
re-hashed as it grew, plus a 3-tuple array per triangle for 32 000 triangles); gen2 collections ran every one or two
frames (`gc=1/1/1`), and process CPU in a slow frame was 60-170 ms (background GC beside the UI thread). The paused
time was small (0.2-2.3 ms), so the cost is allocation under a background collection (Inferred mechanism; the
measured part is the allocation, the gen2 rate and where the slow frames spend their time).

**Lever.** The edges of a mesh do not change between orbit frames, only which faces are front. The cached `Topology`
now holds each edge once, its id and each triangle's three edge ids; a frame counts faces into three flat arrays.

## 4. Orbit fix, red first
| commit | change | red (quoted) | green |
|---|---|---|---|
| `d501d1f6` test, `08f34fa8` fix | the mesh's edge topology is built once; a frame counts faces into arrays | `FAIL View3d_MeshBuild_OrbitRedrawAllocatesUnder4MB Exception: one orbit redraw's mesh build allocated 8954720 bytes, limit 4000000` | PASS; orbit p95 20.17, 16.93, 22.51 ms alone (loads 0.47, 0.40, 0.67) |

The 4 MB limit was set before the fix, from the main number (8.95 MB) and the arrays a frame still needs. **Output
unchanged:** an uncommitted probe hashed every batch (points, colours, stroke colour and width) of 424 builds (49 orbit
cameras and 4 presets, shaded and wireframe, with and without a selected station and dimming): SHA-256
`3D0BBD5F…BB54` before and after.

## 5. CameraStep: attribution and fix
An uncommitted per-step probe (GC counts, pause, allocation, JIT time) placed every over-budget sample in
`side_arrow_pan`'s key event (8-13 ms against a 0.46 ms median), with no GC on the UI thread and no JIT in most of them.
Every key on an elevation allocated ~960 KB, a plain unhandled `Q` as much as `Alt+Left`, while `PanBy` alone allocated
320 bytes: `ElevationView.OnKeyDown` read `controller.Planform` for a null check, and that getter parses the source and
builds a `PlanformView` on every read. `Planform` is null exactly when `Inspection` is (`Planform.View` returns a view or
throws), so the guard reads `Inspection`.

| commit | change | red (quoted) | green |
|---|---|---|---|
| `6208d5c5` test, `1a10d616` fix | the key guard reads `Inspection`, not `Planform` | `FAIL View3d_SideArrowPan_AllocatesUnder100KB Exception: one Alt+arrow pan on the Side elevation allocated 968440 bytes, limit 100000` | PASS; `side_arrow_pan` p95 0.13-0.29 ms in 6 alone runs |

After `08f34fa8` and before `1a10d616` CameraStep still failed once in 5 alone runs (`side_arrow_pan` 8.89 ms at load
0.39), so the mesh fix alone did not clear it. **Clearance (the rule in 1):** after `1a10d616`, 10 of 10 consecutive
alone runs of all three checks PASS. CameraStep's worst step p95 was 0.60 ms. It prints no load line when it passes, so
each run's load is the orbit's line in the same process: 0.45-0.69. `pane_refreshes` stayed 0. The line was removed in
`f4a4eedb` (pin 3 -> 2). The sibling read in `OnPointerPressed` is left as it is: its later code needs the non-null
`Planform` flow, and it is outside the timed step (register entry).

## 6. Clearance runs, orbit and WindowRenderPlan3d (after `1a10d616`, 10 alone runs)
| run | orbit p95 ms (load) | WindowRenderPlan3d median ms (load) | margin to 33 ms |
|---|---|---|---|
| 1 | 19.22 (0.62) | 22.48 (0.63) | 10.52 |
| 2 | 19.86 (0.64) | 21.19 (0.59) | 11.81 |
| 3 | 19.86 (0.57) | 22.07 (0.50) | 10.93 |
| 4 | 21.40 (0.69) | 21.19 (0.63) | 11.81 |
| 5 | 18.56 (0.59) | 21.68 (0.45) | 11.32 |
| 6 | 16.66 (0.60) | 20.03 (0.64) | 12.97 |
| 7 | 16.40 (0.51) | 20.53 (0.44) | 12.47 |
| 8 | 18.73 (0.51) | 20.18 (0.42) | 12.82 |
| 9 | 17.28 (0.59) | 26.63 (0.42) | 6.37 |
| 10 | 16.47 (0.45) | 22.46 (0.49) | 10.54 |

**WindowRenderPlan3d (Ruling 299).** Before: 27.51-29.47 ms (margin 3.5-5.5 ms, 83-89 % of budget). After the mesh
fix: 20.03-26.63 ms (margin 6.4-13.0 ms). The orbit fix moved it by about -7 ms median, because the window's 3D pane
runs the same mesh build.

## 7. Rings (`bash tools/readiness-ring.sh`, both lines removed from the known-failures file, pin 1)
| ring | exit | FAIL lines | orbit p95 (load) | CameraStep | WindowRenderPlan3d median (load) |
|---|---|---|---|---|---|
| 1 | 0 | `SectionReleaseFreeze` only (listed, R2) | 8.28 ms (0.63) | PASS | 20.04 ms (0.53), margin 12.96 |
| 2 | 0 | `SectionReleaseFreeze` only | 8.51 ms (0.66) | PASS | 19.48 ms (0.55), margin 13.52 |
| 3 | 0 | `SectionReleaseFreeze` only | 9.11 ms (0.94) | PASS | 19.04 ms (0.50), margin 13.96 |

Each ring: 103 PASS, 1 listed FAIL, 0 MISS, about 125 s. The orbit reads lower in the ring than alone (8-9 against
16-22 ms) because earlier readiness checks warm the process; the measurement itself is unchanged.
`bash tools/readiness-ring.sh --self-test`: 23/23 at pin 2 and at pin 1. The orbit line was removed in `aad5fe2c`.

## 8. The measurement is fixed (TA C9)
The diff of `Readiness_OrbitFrameP95Under33Ms`, `Readiness_CameraStep_NoPaneRefresh_Under8Ms` and
`Readiness_WindowRenderPlan3d_Under33Ms` against `d38bc931` is empty: timed region, 48 / 32 samples, 8-frame warm-up,
p95 index and budgets unchanged. The two new checks are allocation checks beside them. The probes (timers in
`SurfaceRenderer`, the per-step GC probe, the mesh digest) were never committed.

## 9. Cube-face click flake (characterized, not reproduced)
`View3d_CubeFaceClick_PresetOrthographicAndAnnounced`: 0 of 12 alone, 0 of 18 at 6-way co-load (`cube-loaded.sh 3 6`),
PASS in this track's full gate. With track P's 1 in 23 full runs that is about 1 in 54 recorded runs. Registered as an
instance in `docs/lessons/defect-classes.md` with its lead (the failing line does not print the actual camera).

## 10. Gates
`bash tools/run-tests.sh`: **TESTS-GREEN 429 s** (Desktop 1052 passed, 1 skipped, 0 failed; Core, Analysis, Cli and
Python green), with the perf ceilings suite (`--perf-ceilings`, held 20.9 and free 142.8) exit 0, and the two new checks
PASS. `python tools/check-docs.py` green at the closing commit.

## Reproduce
`alone.sh <tag> <runs> <checks> [flag]`, `rings.sh <tag> <count>` and `cube-loaded.sh <rounds> <width>` in this folder;
logs go to `$R1_OUT` (default `$TMPDIR/track-r1`), never under `.tmp-tests/`. Build Release first
(`dotnet build tests/CfdWorkbench.Desktop.Tests -c Release`).
