---
id: proof-fr199-stated-water
title: "FR-199 — stated water from brief to calculation"
type: proof-pack
status: active
owner: "CFD-Workbench"
phase: Forensic review revision 3
tags: [water, brief, cavitation, optimization]
links:
  - { to: forensic-review-rev3-backlog, rel: relates-to }
  - { to: proof-fr082-warm-water, rel: relates-to }
review-by: "2027-03-31"
summary: >-
  Traces the water used by wing design, optimization and run preparation.
  The local verdict and the transfer of a study to Studio still need their owners.
---

# FR-199 — stated water

The compiler and the Studio wing receipt already used the brief's water at
`d69928f8d`. The local verdict is a different calculation. It still mixes a
fixed density with the brief's other properties. The Optimize screen can also
lose the study water on its way back to Studio.

## Water used on each path

Line numbers below refer to this worktree after the changes. File names are
under `src/CfdWorkbench.*`. **Run** means a focused check or a CLI invocation.
**Read** means the stated result is from code inspection only. The last column
separates the water visible to the person from the water used in the calculation.

| Path | Water and calculation | What the person sees | Evidence |
|---|---|---|---|
| Wing compiler and screen | Already used the request, otherwise default salt at 15 °C. `Core/WingDesign/WingBriefCompiler.cs:109–126` uses density for pressure and lift, vapour pressure for sigma and kinematic viscosity for Reynolds number. `MultiFidelityGoalSeeker.cs:529,580–581,673` uses the same record. | The owning client displays the result. Default water keeps the historical hash at `WingBriefCompiler.cs:256–261`. | Run, Core and Analysis |
| CLI `wing brief` | Previously omitted water. `WingGoalSeekVerb.cs:147–156,168–188,216–219,240` resolves flags and prompt text through the table. A contradictory prompt or out-of-range temperature is refused. | Human heading shows actual kind, temperature and which field defaulted at `WingGoalSeekVerb.cs:1043–1058`. JSON includes the record and flags for defaulted fields at `WingBriefModels.cs:74,83–84`. | Run, both kinds, partial and absent values |
| CLI `wing strategize` | Flags, prompt or stored brief reach `WingGoalSeekVerb.cs:292,362,941–949`. The section choice uses the brief's viscosity at `OfflineWingStrategist.cs:180`. | Water is in the strategy, heading and explanation at `WingGoalSeekVerb.cs:1075,1108`. The provider preview also shows it at line 345. | Run, offline direct and file. Provider preview read only |
| CLI `wing goal-seek` | Direct, brief and strategy inputs meet at `WingGoalSeekVerb.cs:421–442`. A stored water record must agree with ITTC at lines 168–175. | Actual water replaces the fixed 15 °C claim at `WingGoalSeekVerb.cs:1088,1134`. The report retains the brief. | Run, direct and strategy file |
| CLI `wing council` | Preset or brief reaches preview at `WingGoalSeekVerb.cs:500–508,538`. `CouncilContextPacketBuilder.cs:139–140,160–161` uses brief density for sizing and sends the calculated sigma and lift targets. `WingSourceEvaluator.cs:222–234` uses the brief for the draft. | Preview JSON and text name water at `WingGoalSeekVerb.cs:675,682`, as does the human result at line 572. The standalone ledger holds a brief hash, not a separate water row (`WingCouncilModels.cs:112–116`). | Run, preset refusal and local council computation. Preview wiring read only, fixture blocked |
| Studio wing brief | Already connected at `StudioWorkspaceView.Wing.cs:584–587,1373,1390–1395`. `WingRequestReader.cs:1034–1035,1084` classifies the temperature. `StudioBriefExtractor.cs:82–84,197–205,259–271` also reads “22 degrees salt water”. | `StudioWorkspaceView.Wing.cs:1492` and `StudioCopy.cs:625–629` distinguish stated and default fields. Unreadable water gets a question at `StudioWorkspaceView.Wing.cs:604–611`. | Run, rendered receipt, values and defaults. Leading degrees checked through extractor |
| Requirements and seed | `FoilReqValidator.cs:94,330–331` now uses ITTC density. `FoilReq2Parser.cs:1141–1147` uses matching vapour pressure. `AuthoringSession.cs:4490` and `AssistantValidators.cs:506–514` take the whole record instead of selecting a cold row or changing only its temperature. | `SeedVerb.cs:144–146,219` shows the water and marks seed defaults. Notebook shows the brief at `NotebookWorkspaceView.axaml.cs:2455–2457`. | Run, sigma, handoff, assistant proposal and seed. Notebook display read |
| CLI and Desktop Optimize | `OperatingPoint.cs:48–59` reads the latest stated Studio fields over the saved goal. `OptimizationValidator.cs:146–161` supplies the water to `SweepController.cs:602`. `OptimizeVerb.cs:59–80` now overrides only fields present in the spec. `OptimizationEngine.cs:539,593–594,724` reads the definition. | CLI preview and run include water and sources at `OptimizeVerb.cs:111,148`. The Desktop tradeoff panel names study water at `OptimizeWorkspaceView.axaml.cs:177–185`. | Run, project preview and Studio defaults. Desktop and optimization engine read |
| Tradeoff walkthrough and return to Studio | `InfeasibleParameterGriller.cs:178,224,259–281,871,935` uses the input water and retains it on the revised request. The sizing prior uses that density at `WingfoilOutlineCatalog.cs:388–410`. The slash command still drops it. | The walkthrough names water at `InfeasibleParameterGriller.cs:640`. `StudioCopy.cs:642–645` warns that Studio uses its own brief for screening. | Run, revised request. Return path read, open |
| Local verdict | `StudioWorkspaceView.axaml.cs:3193,3247,3292–3296` supplies 1026.02 kg/m³. `StudioOrchestrator.cs:262–275` looks up the brief, then overwrites its density before solving at lines 296–300. | Temperature at `StudioOrchestrator.cs:398` does not disclose the density mismatch. | Read, open |
| Studio 3D preparation | “Use brief” carries kind and temperature at `StudioWorkspaceView.axaml.cs:6163–6178`. Setup changes are applied at lines 1354–1356. `StudioSolvePlan.cs:53–75,92–95,193–199` looks up the setup, checks viscosity, builds the wing case and passes density and vapour pressure to results. | Button and setup chip show the selected water at `StudioWorkspaceView.axaml.cs:6178,6230–6232`. | Run, warm salt and warm fresh setup, case and viscosity checks |
| Console `/solve` and `cfd-run` preparation | `StudioSolveConsole.cs:100–121` keeps an answered draft or fills missing answers from the project. `CfdRunVerb.cs:206–219,593` resolves water before mesh admission and shares it across emit, run and harvest. | Setup names inherited fields and assumptions at `StudioSolveConsole.cs:127–139`. Case receipts show water and sources at `CfdRunVerb.cs:308,445,696`. | Run, setup and emitted case identity. Run and harvest read, no solver started |

## Checks and limits

The one CSV is still `Analysis/IttcWater.csv`. Core embeds it once
(`CfdWorkbench.Core.csproj:13`). The original interpolation and hash check now
live in `IttcWater.cs:30–66`. `Analysis/WaterTable.cs:12–13` delegates to them.
At 22 °C the two rows at `IttcWater.csv:49–50` give the following independent
reference for reading a receipt.

| Kind | Vapour pressure (Pa) | Density (kg/m³) | Kinematic viscosity (m²/s) |
|---|---:|---:|---:|
| Salt | 2591.2 | 1024.2656 | 1.0027e-6 |
| Fresh | 2645.3 | 997.7735 | 9.5653e-7 |

The defect was reapplying a default after the brief had already supplied a value.
The checks vary kind and temperature independently, compare complete records with
the product lookup and check derived pressure, sigma, Reynolds number and case
identity. Before the changes the CLI rejected `--water`, the prompt test failed
on “22 degrees salt water”, and the preset returned `WING-COUNCIL-USAGE`.
Other failures included `Wrong ceiling sigma`, `Wrong seed water`,
`Notebook handoff lost fresh water at 22 C`, `Lost revised water`,
`Selected 15 C, salinity 35.16504`, `Different case for project water`,
`Explanation lost water` and a missing water field on seed. The console assumed
15 °C even with a saved 22 °C brief. A contradictory saved prompt produced a
15 °C strategy instead of a refusal.

Run `py -3.15 docs/proof/fr199-stated-water/check.py` from the repository root
after building the four test projects in Release, one at a time with `-m:2`
when both join markers are absent. The script runs only the listed subsets.
The observed results were 5 Core, 9 Analysis, 8 Desktop water checks and 13 CLI
passes. The Desktop harness also passed its input-settling source check.
`WingCouncilCli_Water_Preview` failed in `SeedAsync` with `ASSISTANT-IO`
before the replay engine received a brief. The Coordinator needs to rerun that
case with the private settings fixture available. No live council or CFD run
was attempted.

## Protected handoffs

- **Verdict owner** — supply the brief's full ITTC record at the three local
  request sites above and avoid replacing its density at `StudioOrchestrator.cs:275`.
  Include the operating conditions in the cache identity at
  `StudioWorkspaceView.axaml.cs:3254–3256,3299–3301`. Show kind and temperature
  beside the result. Compare the same wing at 22 °C fresh and 22 °C salt.
  The related Notebook table at `NotebookWorkspaceView.axaml.cs:2647–2661`
  uses 999.1 or 1025 for lift. Use the validated density there and mark the
  no-document 15 °C basis at line 2450 as a default.
- **Studio owner** — carry `RevisedRequest.Water` through
  `OptimizeWorkspaceView.axaml.cs:214–218` and
  `StudioWorkspaceView.Performance.cs:203–208` to the request at
  `StudioWorkspaceView.Wing.cs:1373`. The current command at
  `InfeasibleParameterGriller.cs:937–946` has no water field. Appending natural
  words would replace the user's brief at `StudioWorkspaceView.Wing.cs:597–599`.
  Preserve those words and name the study as the source in `StudioCopy.cs:642–645`
  once a 22 °C study beside a 15 °C brief screens at 22 °C. Keep the
  candidate screen at `WingCandidatePane.cs:315` consistent with that receipt.

## Observed output

The Release builds used `-m:2 -p:BuildInParallel=false -p:UseSharedCompilation=false -nr:false -p:NuGetAudit=false`.
Core, Analysis and CLI each reported `0 Warning(s)` and `0 Error(s)`.
Desktop's Avalonia statistics task failed with `MSB4018`. With
`-p:UsedAvaloniaProducts=` the build reported `4 Warning(s)` and
`0 Error(s)` (three AVLN3001 warnings and one CS2002).

The proof runner exited 1. These are its individual result lines, without
timings, stack traces, or unrelated live-only skip notices.

```text
PASS WingDesign_BriefCompiler_UsesTheBriefsOwnWater
PASS Wave6_InfeasibleParameterGriller_OptimizerStiffnessRefusal_IsAFindingNotAnAspectRatioConflict
PASS Wave6_InfeasibleParameterGriller_IdentifiesConflicts_UsesSuggestedBadge_AndPassesCopyGuards
PASS Wave6_InfeasibleParameterGriller_FromFoilReq2AndWingBrief_ExtractRiderAndGearMass
PASS Wave8_InfeasibleParameterGriller_NoSelfContradictory950Cm2Loop_JointSpanArAndRoundTrippedLevers
PASS Water_OutsideTable_Unavailable
PASS Provenance_WaterTableHash_Shown
PASS Studio_SolvePlan_IsTheWingRunsCase
PASS Studio_SolvePlan_WarmFreshWater_ChangesTheCase
PASS Studio_SolvePlan_SpeedOverViscosity_RefusedWithOrWithoutExperiment_AtTheSetupStep
PASS Studio_SolvePlan_SpeedOverViscosity_ReadsTheStatedAngle_Ruling351
PASS Studio_SolvePlan_SpeedOverViscosity_HeldLoadAndNegativeAngle_FR136
PASS WingGoalSeeker_Water_WarmBriefReachesTheCavitationReceipt
PASS MultiModelRigorCouncil_RealCompute_GoalSeekerFeedsReceiptsAndPacket
PASS StudioWing_Water_HumanPrompt_ReceiptNames22C
PASS StudioWing_Water_HumanPrompt_ShownReceiptNames22C
PASS StudioWing_Water_HumanPrompt_HoldsTheTableValuesAt22C
PASS StudioWing_Water_Fresh_IsComputedAtSalinityZero
PASS StudioWing_Water_OneValueStated_TheOtherIsMarkedDefault
PASS StudioWing_Water_NothingStated_KeepsTheBriefHash
PASS StudioWing_Water_SetupWarm
PASS StudioWing_Water_SetupFresh
PASS SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion--studio-desktop
PASS WingCouncilCli_Water_BriefAndFiles
PASS WingCouncilCli_Water_PromptAndDefault
FAIL WingCouncilCli_Water_Preview System.InvalidOperationException: ASSISTANT-IO
PASS WingCouncilCli_Water_Preset
PASS WingCouncilCli_Water_Notebook
PASS WingCouncilCli_Water_Validation
PASS WingCouncilCli_Water_Optimization
PASS WingCouncilCli_Water_Case
PASS WingCouncilCli_Water_Solve
PASS WingCouncilCli_Water_Studio
PASS WingCouncilCli_Water_Walkthrough
PASS WingCouncilCli_Water_Assistant
PASS WingCouncilCli_Water_Stored
PASS WingCouncilCli_Water_Seed
Incomplete or failed: Cli
```

The repository documentation check stopped during the temporary-directory
self-test in `tools/check-docs.py:238` with `PermissionError: [WinError 5] Access is denied`.
The independent proof scans reported `PROOF-PII ok: 0 Windows user paths or machine SIDs (1 allowlisted)`
and `proof size ok: 28 allowlisted file(s) over 1048576 bytes (3588 tracked under docs/proof)`.
The size scan counts tracked files. These new files are untracked.
