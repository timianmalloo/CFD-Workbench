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
