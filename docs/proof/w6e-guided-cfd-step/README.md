---
id: proof-w6e-guided-cfd-step
title: "W6 track R2: FR-038's guided loop runs a CFD check through the Run area's path"
type: proof-pack
status: active
owner: "@w6-openfoam"
phase: W6 round 3 (Ruling 311 Q9 and Q10, Ruling 317)
tags: [w6, fr-038, guided-assistant, openfoam, 2d-section, desktop]
links:
  - { to: proof-w6d-run-from-product, rel: depends-on }
  - { to: proof-w6d-run-from-product-handoff, rel: depends-on }
  - { to: rulings, rel: depends-on }
review-by: "2027-01-08"
summary: >-
  The guided sidebar's "Run a CFD check" ran the root 2D-section case of the open revision through the Run area's factory,
  builder and pipeline. Live run 1fae71cd, launched by the sidebar's real button, passed R1-R5 and converged; window mean Cl
  0.320809 (-0.09 % against XFOIL 6.99) and Cd 0.01232117 (+1.33 %), inside the bands. A 2D section case, one mesh; never the
  wing. Ruling 311 Q9 is lifted for this step only.
---

# W6 track R2: the guided loop's CFD check

**Result first.** Live run `1fae71cd-cb90-424c-a082-7b02fb8298be` was started by the guided sidebar's real **Run a CFD check**
button (Guide tab), with the production `LocalCfdRunSubstrateFactory` the Run area uses, in the distro
`cfdw-openfoam2512-arm64`. It sent no model request. The run is Completed, sealed, R1-R5 passed, and it converged before its
iteration limit. **It is a 2D section case at the root station, on one mesh. It is not the wing.**

| | Run 1fae71cd (this track, the sidebar) | Run 694fec06 (track R, the Run area) |
|---|---|---|
| Launched by | the sidebar's Run a CFD check, production factory | the Run area's Run button, production factory |
| Run key | `25eaa1da619d041c...1f20` | `25eaa1da...1f20` |
| State | Completed, record sealed | Completed, record sealed |
| Mesh gate R1-R5 | passed; 75,078 cells | passed; 75,078 cells |
| Max initial-residual ratio (window) | 9.941e-06 | 9.941e-06 |
| Ran to the iteration limit | no | no |
| Cl, 200-iteration window mean | 0.320809 (-0.09 % against 0.3211) | 0.320809 |
| Cd, same window | 0.01232117 (+1.33 % against 0.01216) | 0.01232117 |
| Solve wall time | 307.4 s (one rank; the Core, Analysis and Cli harnesses ran beside it) | 265.7 s |

The same run key means the same case inputs (section bytes, conditions, case model, build) as the Run area's run of record. The
sidebar read, out of the check's log:

- `CFD check 25eaa1da619d finished: Completed`
- `2D section case - root station, one cell deep, one mesh. Not the wing.`
- `Converged: residuals <= 9.9e-06 · outputs complete · grid uncertainty not quantified (single mesh)`
- `Cl 0.32081 · reference 0.3211 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · -0.09 % · inside the ±5 % band`
- `Cd 0.0123212 · reference 0.01216 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · +1.33 % · inside the ±10 % band`

The mesh-gate line (`Mesh quality gate: Passed (...)`) was added after this run, for the CFD lens's M1. The live check prints no
iteration count; the count is not compared here.

## Reproduce

```
bash docs/proof/w6e-guided-cfd-step/run-live.sh
```

Without `CFDW_LIVE_WSL_SMOKE=1` the check prints `SKIP GuidedCfdCheck_LiveWsl_SidebarStep_SectionCaseConverges live-wsl-only`.

## What changed

- **One path.** `CfdCaseRun` (Analysis; `CfdSectionCaseRun` until 2026-12-13) holds the builder call and the pipeline call. The Run area's Run and Retry and the
  guided check both use it. The workbench holds one `ICfdRunSubstrateFactory`; the Run area's `SubstrateFactory` forwards to it.
- **One readout.** `RunCopy.SectionReadout` (lens label, Cl and Cd lines) and `CfdRunProjection.ConvergedLabel` and
  `MeshGateLabel` are read by both surfaces. A record that fails its hash shows no coefficient line (CFD lens M2).
- **The step's states.** Idle (the button, with help text; off without a foil). Running (Cancel shown and focused). Refused
  (`RunCopy.Refusal`, no run recorded). Done (the state line, lens label, converged label, mesh gate, reference lines only when
  `CfdSectionReferences.Compare` returns one). Cancelled and failed (COPY-1054, COPY-1056). A result of another revision is
  withdrawn with COPY-1057.
- **No LiveSetting.** The states reach a screen reader by focus, proved out of process (Ruling 318). Focus moves at the end only
  when it is still on the step, so a user who moved on keeps their focus. Note for the E5/E7 lint after E7 joins: this step's
  live texts (`CfdCheckStatusText`) use focus, not `AutomationProperties.LiveSetting`, so the lint has no row to demand; when the
  shell announcer joins, the silent case (focus elsewhere at the end) should route through it.
- **Ruling 311 Q9, lifted for this step only.** `tier: cfd` is admitted when `AssistantValidationInput.GuidedSectionCfdCheck`
  is set and the sweep is one speed by one angle; every other cfd reply keeps `AI-TIER-CFD-W6`. The eval case
  `c15-loop-cfd-check` scores that reply's form. The sidebar's button sends no model request and runs at the Analysis conditions;
  no product path sets the flag yet (owner request req-01M9E749J0TBKMH2EQWKH7JSEG, fallback (a)).

## Checks

| Check | Red (5591708e) | Green |
|---|---|---|
| GuidedInventory_TierCfd_GuidedSectionCheckOnePointAccepted_OtherCfdRefused | FAIL: Expected Shown; actual Refused | PASS (934c0631) |
| EvalV3_SuiteIsV3_GuidedCasesOn43_OneCasePerLoopStep_EveryFixtureScoresItsExpectation | FAIL: c15-loop-cfd-check missing | PASS (934c0631) |
| GuidedCfdCheck_Refused_ShowsRunRefusal_NoRunRecorded | FAIL: the Run area and the guided step share the workbench's one factory | PASS (934c0631) |
| GuidedCfdCheck_Qualified_RunAreaFactoryBuilderPipeline_SealedSectionRecord | FAIL: missing CfdCheckButton | PASS (934c0631) |
| GuidedCfdCheck_Result_LensLabelConvergedState_ReferenceOnlyWhenCompared | FAIL: missing CfdCheckCaseLabelText | PASS (934c0631) |
| GuidedCfdCheck_Running_CancelFocused_CancelEndsIdle | added with the lens fixes | PASS |
| GuidedCfdCheck_FactoryThrows_ShowsFailed_StepIdle | added with the lens fixes | PASS |
| GuidedCfdCheck_FocusMovedAway_KeptOnFinish | added with the lens fixes | PASS |
| GuidedCfdCheck_OtherRevisionOpened_ResultWithdrawnAsStale | added with the lens fixes | PASS |
| UiaOutOfProcess_GuidedCfdCheck_RunningAndDone_ReachScreenReaderByFocus | FAIL with the finish focus removed: keyboard focus is on [], not CfdCheckStatusText | PASS |
| GuidedCfdCheck_LiveWsl_SidebarStep_SectionCaseConverges | n/a (live) | PASS (run 1fae71cd) |

## Lenses (Adversary, no edits)

- **cfd-numerical-verification-expert: PASS-WITH-CONDITIONS**, no Blocker. Fixed: M1 (mesh-gate line), M2 (no coefficient line
  on a record that fails its hash, both surfaces), M3 (stale result withdrawn), M4 in part (the cfd reply's display text names
  the 2D section case; the eval scope says the reply's point is not read yet), M5 (this note). Open: m1 (COPY-1032 names one
  reason for several states), m2 (the sidebar does not print U, alpha and Re), the cfd reply is form-only until a product path
  reads it.
- **ux-accessibility: BLOCK** on one Blocker: the focus claim had no out-of-process reading. Fixed by the UIA check above, shown
  red first. Majors fixed: F2 (focus kept when the user moved on), F3 (cancel and failure checks), F4 (stale result), F5 (help
  text shown on the disabled button). Open: the silent end when focus is elsewhere (until the announcer joins), the refusal copy
  says "press Run again" in the sidebar, five focusable result lines, the running state shows no elapsed time. The lens was not
  re-run after the fixes.
