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

## Third pass, 2026-12-31

The wing CLI assigns each temperature to a nearby name before conversion or
range checks. A name such as “Glider Pro” stops the search, as does a clause
boundary. Bare C, F and K need water, sea, lake or river beside the value.
“Water at 72 F” is a direct statement. Lowercase letters alone supply no unit.
The Kelvin conversion check now uses “water at 295 K”. The separate “295 K”
check expects default water and a notice, superseding the second pass.

With the brief flags below, the compiled baseline at `281a62ec7` failed all
eight regression checks. The same checks read the CLI JSON after the change.

| Prompt | Baseline | After |
| --- | --- | --- |
| front wing 80 F | 26.666666666666668 C, defaulted=False | Exit 0, default 15 C |
| water 0.45 m deep | Exit 2 | Exit 0, default 15 C |
| lifts out of the water at 10 kn | Exit 2 | Exit 0, default 15 C |
| rider 90 k | Exit 2 | Exit 0, default 15 C |
| a 1100 F front wing | Exit 2 | Exit 0, default 15 C |
| mast 85 C | Exit 2 | Exit 0, default 15 C |
| air 25 C | Exit 2 | Exit 0, default 15 C |
| 20 C air, 16 C water | Exit 2 | Exit 0, stated 16 C |

“22 degree Celsius sea water (maui)” gave 22 C on both builds.
“22 degrees” alone kept the default. The CLI printed this line, on stderr
when asked for JSON.

```text
I read a temperature '22 degrees' but it was not used for water. Write 'water at 18 C' to state it.
```

`WingCouncilCli_Water_OwnerTable` sends 792 sentences through `wing brief`.
Ten other owners × eleven unit forms × two word orders × three contexts
give 660 rows. The expected water is default 15 C alone and stated 16 C with
a separate water statement on either side. Six water names × eleven forms
× two orders give 132 rows with stated 20 C. Those expectations are constants
in the test. Each row checks the default flag as well as the temperature.

All three Release test projects built with zero warnings and errors using
`dotnet build` with `-c Release --no-restore -m:1 -p:UseSharedCompilation=false`.
The harnesses ran with `--harness`. The join markers were absent.

| Run | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Core, full run before the final prompt conflict wording | 1,325 | 30 | 5 |
| Cli, full run | 160 | 20 | 2 |
| Analysis, water selection including the FR-199 proof checks | 25 | 0 | 9 |

The final Core rebuild passed all six selected checks, the five from
`check.py` plus `Studio_SolveWaterFlags`. The full Core failures were in
Windows storage, preferences, recent files and layouts. Of 42 CLI checks
under `WingCouncilCli_Water_`, 41 passed. `Preview` failed in `SeedAsync`
with `ASSISTANT-IO` before the replay reached the brief. The other CLI
failures included assistant settings, HTTP listeners and audit output.
The nine Analysis skips were opt-in measurements or required live fixtures.

| Next round | Recommendation |
| --- | --- |
| Should the two readers become one? | Share one owner and unit reader in Core. On main, `src/CfdWorkbench.Core/WingDesign/WingRequestReader.cs` already uses the names on either side of each value. Give both callers the same source span, owner and unit. Keep Studio’s follow-up question and the CLI’s immediate notice or refusal separate. Run the ownership table against both before retiring the separate CLI rules. |

## Second pass, 2026-12-31

**Builds and updated C# checks were not run.** The join still held
`JOIN-HOLD` at 08:25 Pacific, at the end of the 45-minute wait. A first-pass
executable reproduced the failures below. The second-pass evidence consists
of source checks, two documentation checks and independent arithmetic.
No new application output or compiled mutation result is claimed.

### First-pass executable

These are excerpts of actual CLI output. Each prompt used `wing brief`
with `--discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5`.
All five returned 0. The saved input for `wing strategize` had both origin
flags removed to reproduce a brief written before the flags existed.

| Input | Observed before the fix |
|---|---|
| water at 72 F, salt | `ITTC salt water at 15 C (default temperature)` |
| 295 K | `ITTC salt water at 15 C (default)` |
| brackish water at 18 C | `ITTC salt water at 15 C (default)` |
| water at 18 C, water at 22 C | `ITTC salt water at 15 C (default)` |
| a fresh take on a downwind wing for the open sea | `ITTC fresh water at 15 C (default temperature)` |
| Saved brief, no prompt | `ITTC salt water at 15 C` with no origin label |
| Saved brief with the “fresh take” prompt | Exit 2, `The prompt and saved water disagree. Compile a new brief with the stated water.` |
| Default seed, optimize preview | `'waterSource': {'temperature': 'project', 'salinity': 'project'}` |
| Default seed, cfd-run emit | `'salinitySource': 'project', 'temperatureSource': 'project'` |
| Fresh 22 °C seed, sweep preview at 7 m/s | `25137.5145` Pa |
| Same seed and speed, analyse | `'temperatureC': 15, 'salinityGPerKg': 35.16504, 'rho': 1026.021` |

### Changes and C# checks awaiting a build

Each name below follows `WingCouncilCli_Water_` in the Cli harness.
The independent numbers use the CSV row for 22 °C fresh water.

| Item | Change and expected result | Checks |
|---|---|---|
| 1 | The plan, minimum tip chord and revised warning use the same water viscosity. A 350 cm² wing with 1.6 m span and 0.14 taper at 10.5 kn gives 30341.04 instead of 27640.11. | Tip |
| 2 | Check the pumped release coefficient against 997.7735 kg/m³ at 12 kn. Supply a cavitation finding so the diagnosis prints sigma. At 22 kn and 0.45 m the correct pressure gives 1.61310. Substituting 2338 Pa gives 1.61791. The two displayed results differ at two decimal places. | SizingDensity, Vapour |
| 3 | Convert Fahrenheit and Kelvin before validating the Celsius input. Keep the conversion on the brief and in the heading. The examples give 22.22222222222222 °C and 21.85 °C. Refuse brackish water and conflicting temperatures with replacement wording. | Fahrenheit, Kelvin, Brackish, Contradiction, MixedUnits |
| 4 | Missing flags mean “not recorded whether you stated it”. New seeds distinguish missing kind and temperature in goal provenance, even for explicit salt and 15 °C. Older seeds that recorded “User selection” for both cases cannot be distinguished by their numbers. | Legacy, CaseSources, OptimizeSources |
| 5 | The saved ITTC row governs reopening. Validate new input against it and keep refusing inconsistent table records. “Fresh take” alone supplies no kind. The open sea supplies salt. | FreshTake, LegacyPrompt, StoredWords, Stored |
| 6 | For sweep and analyse, use each explicit field, then the project, then the default. A fresh 22 °C project at 7 m/s gives 24445.45075 Pa. | Sweep, Analyse |
| 7 | Two sessions hand off the default salt 15 °C and stated fresh 22 °C fixtures independently. | NotebookDefault, Notebook |
| 8 | The console records the fallback assumption. The first handoff identifies both clamps. | `check.py --notes-only` |

### Source and documentation output

The source probes inspected the three Reynolds expressions, the water inputs
of the two formulas, parser and receipt wiring, project water resolution and
the two fixture strings. These are structural checks only. The first group
ran on `ad10335ef`. I then changed each formula in isolation, ran its source
probe and restored the exact bytes before the next plant. The last group
ran on the edited files.

```text
SOURCE FAIL reTipTakeoff reads nu from the water
SOURCE FAIL minTipChordM reads nu from the water
SOURCE FAIL reTip reads nu from the water
SOURCE FAIL converted units reach the receipt
SOURCE FAIL brackish and multiple temperatures named
SOURCE FAIL legacy absence represented
SOURCE FAIL seed records water provenance
SOURCE FAIL no bare fresh alternative
SOURCE FAIL saved prompt stays historical
SOURCE FAIL SweepVerb resolves project water
SOURCE FAIL Program resolves project water
SOURCE FAIL both notebook inputs
FAIL Console default assumption
FAIL Verdict temperature clamp

SizingDensity (water ?? DisciplinePresets.DefaultSaltWater15C).Rho => DisciplinePresets.DefaultSaltWater15C.Rho
SOURCE FAIL SizingDensity
Removed and verified SizingDensity
SOURCE PASS SizingDensity
Vapour depthM - water.Pv => depthM - 2338.0
SOURCE FAIL Vapour
Removed and verified Vapour
SOURCE PASS Vapour

SOURCE PASS reTipTakeoff reads nu from the water
SOURCE PASS minTipChordM reads nu from the water
SOURCE PASS reTip reads nu from the water
SOURCE PASS SizingDensity
SOURCE PASS Vapour
SOURCE PASS converted units reach the receipt
SOURCE PASS brackish and multiple temperatures named
SOURCE PASS legacy absence represented
SOURCE PASS seed records water provenance
SOURCE PASS no bare fresh alternative
SOURCE PASS saved prompt stays historical
SOURCE PASS SweepVerb resolves project water
SOURCE PASS Program resolves project water
SOURCE PASS both notebook inputs
PASS Console default assumption
PASS Verdict temperature clamp
```

Run `python docs/proof/fr199-stated-water/check.py --notes-only` for the two
documentation checks. After a permitted Release build, run the same script
without that option. It requires the new CLI result lines so a stale harness
cannot pass on the old subset. For the two outstanding runtime mutations,
make just one substitution shown above, rebuild Cli.Tests, run the named
check and restore the expression. Repeat for the other substitution, then
rebuild cleanly and run both. The repository documentation gate stopped in
the temporary-directory self-test with `PermissionError: [WinError 5]` in
both system and workspace scratch directories.

## Water constants at ad10335ef

I searched Core, Analysis, Cli and Desktop, plus Persistence. I checked
water-record constructors, property names, scientific and decimal notation,
grouped digits, and bare numeric literals. The table lists physical water
properties in kg/m³, m²/s and Pa. It excludes numerical tolerances, mesh
heights, dimensionless lattice density and atmospheric pressure.

| Classification | Source and line | Value and role |
|---|---|---|
| Used | Core/Explain/InfeasibleParameterGriller.cs 108, 286, 432, 878 | 1.05e-6 for the displayed tip Reynolds number, minimum chord and adjustment warning. This is the defect under test. |
| Used | Core/DisciplinePresets.cs 75–82 | Salt 15 °C fallback, 1026.0210, 1.1892e-6, 1670.9. Also identifies the historical default in WingBriefCompiler.cs 257. |
| Reference | Core/DisciplinePresets.cs 85–92 | Fresh 15 °C row, 999.1026, 1.1386e-6, 1705.8. No other source project reads this field. |
| Reference | Core/CfdRun/StructuredWingMesh.cs 157, 170–171 | 1.1892e-6 anchors the 30 kn limit and documents the 25 kn calibration. The mesh selection compares the case speed divided by case viscosity with these limits. |
| Reference | Core/Explain/EngineeringExplainCatalog.cs 353 | Approximate 22 °C comparison in help text, 1024 and 998. |
| Used | Analysis/Studio/LocalFlowBundleSynthesizer.cs 351–352 | A missing or invalid flow property falls back to 1025 or 2000. |
| Reference | Analysis/Studio/StudioOrchestrator.cs 273, 730 and StudioFlowCharts.cs 146 | 1010 separates fresh and salt when inferring salinity from density. It is a threshold. |
| Used | Desktop/Studio/StudioWorkspaceView.axaml.cs 3193, 3247, 3292 | 1026.02 enters the verdict and overwrites the lookup in StudioOrchestrator.cs 275. |
| Used | Desktop/Notebook/NotebookWorkspaceView.axaml.cs 2647 | 999.1 or 1025 enters the lift table. |

No further physical literals turned up in Cli or Persistence, or as test
fixtures inside the source projects. The reference data itself is
`Analysis/IttcWater.csv`. Separate fixed **lookup inputs** are 18 °C and
35 g/kg at LiveGpuLbmSimulator.cs 117, 275 and LocalFlowBundleSynthesizer.cs
73 (used as fallbacks), and 24.5 °C fresh at RunSetupRefusals.cs 103
(reference limit). The two protected Desktop paths are in the handoffs below.

## Water used on each path

Line numbers below refer to the first pass at `ad10335ef`. File names are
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

## First pass checks and limits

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
  Remove the silent 0–50 °C clamp on both the request and the brief at
  `StudioOrchestrator.cs:263,265`. Refuse an out-of-table temperature by name
  before looking up water. Check both sources just outside each end of the table.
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

## First pass observed output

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
