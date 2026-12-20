---
id: proof-t21-harness-hygiene
title: "Wave 3c junction cleanup and pointer-rest proof"
type: proof-pack
status: active
owner: "@t21-harness-junction-and-ambient-pointer"
phase: verification
tags: [proof-pack, wave3c, fr-052, fr-101]
links:
  - { to: rulings, rel: depends-on }
  - { to: decision-coord-core-reparse-cleanup, rel: relates-to }
  - { to: forensic-review-rev2-backlog, rel: relates-to }
review-by: "2027-06-20"
summary: >-
  Records Windows x64 evidence for junction unlinking through the harness and worktree
  cleanup, and for resetting a simulated pointer over a rendered warning toast.
---

# Wave 3c junction cleanup and pointer-rest proof

Verified on Windows x64 with Python 3.15.3 and the solver coexistence limits in Ruling 367. The changed surfaces are fixture creation and teardown, Git worktree cleanup, and the rendered Desktop input state. Product data and durable schemas are outside the change.

| Surface | Oracle and result |
| --- | --- |
| Coordinator cleanup | `python -m unittest tests/test_fr052_reparse_cleanup.py` passed three tests. Ordinary, dangling and outward NTFS junctions distinguish unlinking from target deletion. An actual linked worktree remains intact on dry run and on dirty refusal and is absent after approved removal. |
| Desktop scratch | `CFD_TEST_ONLY=TextSize_SaveNotKept_RecordedAndAnnouncedOnce` with `--harness --properties-cells` passed. A no-follow scan of `.tmp-tests/tmp` found five entries and zero reparse points. |
| Toast hover | `CFD_TEST_ONLY=StatusStrip_PointerRest_ReleasesHoveredToast` with `--harness --status-strip` observed the intended failure with an empty reset. The real warning toast stayed open for one hold while simulated hover was active. It cleared hover and closed after the reset. The green check reported 2,698 ms. |
| Elevation hover | `CFD_TEST_ONLY=Elevation_HoverProbe_AllChannelsAtEta` with `--harness --views` passed the rendered Front and Side assertions. |
| Core junction scenario | `CFD_TEST_ONLY=WindowsStore_ReparseAndHardLink_RefusedNothingWrittenThrough` with `--harness` passed in 2.63 seconds wall time. Its isolated scratch contained its junction and file symlink after exit. The coordinator helper removed one inward junction and preserved the target bytes. The contract reserves in-harness cleanup for the Core owner. |

Both Debug builds used `-m:2 /nr:false` with `DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1` and `DOTNET_PROCESSOR_COUNT=2`. The elevation and Desktop fixture checks reported 6,433 ms and 5,009 ms under load. Neither was repeated. The full harness, CLI harness and independent join review are unassessed in this run. Windows ARM64 execution is unassessed.

The initial Windows junction implementation compared an extended-length spelling against a regular drive path. The real junction test failed even for an inward link. Resolving from the directory entry produced the same path form as the root and passed both existing and dangling cases. The Desktop spike also exposed that the available Avalonia reference assemblies withhold the raw-input constructors. The shared helper uses the existing routed enter and exit events, which the toast consumes on its normal input path.
