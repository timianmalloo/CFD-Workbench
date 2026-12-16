---
id: proof-runs-folder-choice
title: "A runs folder chosen in the app, and setup's one action that runs every step still to do"
type: proof-pack
summary: "FR-117 (Ruling 344 item 5): Studio's setup card and the Run area show the runs folder, check it when shown, and let the person choose another; a folder OpenFOAM cannot name is refused when chosen; the remembered folder is the product's runs root, so the factory stages there and Ruling 333 D6's retention applies there. FR-119 (Ruling 346 item 2): the setup window lists every step first and one action runs every step still to do, stopping only at a licence, the Windows administrator prompt, a restart or a failure."
status: active
owner: "@w2r2-setup-folder"
phase: implementation
tags: [runs-folder, retention, openfoam, solver-setup, consent]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-setup-refusals, rel: depends-on }
  - { to: proof-setup-executor, rel: depends-on }
---

# A runs folder chosen in the app (FR-117), and setup's one action (FR-119)

## FR-117: the runs folder

**Question.** A person whose Windows user folder holds a character OpenFOAM refuses (a quote, as in O'Brien) could run only from the
command line with `cfd-run run --runs`. Can they now choose another folder in the app, and does a run then stage there?

**Answer.** Yes. The folder is chosen in the app and remembered; every product surface that starts a run reads it.

- **Where it is kept.** `RunsFolderSetting` (src/CfdWorkbench.Analysis/RunsFolderSetting.cs): one file, `runs-folder.json`, in the
  app's folder (`%LOCALAPPDATA%\CFD Workbench`). One record is the person's current choice; a new choice replaces it. With no choice
  the root is the default it has always been, `cfd-runs` in that folder. Runs already made stay where they are and are not moved.
- **Who reads it.** `LocalCfdRunSubstrateFactory` reads it at each run's start (`RunsRoot`), so the Run area, Studio `/solve confirm`
  in the window and on the command line, and the guided check stage in the chosen folder. Ruling 333 D6's retention runs on that root
  (Ruling 344 item 5). `WorkbenchController.FlowRunsRoot` reads it at each use, so Studio finds a reopened foil's flow where its runs
  now stage. A `--runs` folder named for one `cfd-run run` command is unchanged (Ruling 338 item 4: no retention there).
- **Where it is chosen.** One control, `RunsFolderPanel`, in the Run area's header and in Studio's simulation setup card. It shows the
  folder and reads it again each time it is shown, so a folder OpenFOAM cannot name is refused before the person confirms a setup that
  cannot start (Ruling 345 item 4's finding). Change runs folder… opens the system folder picker; Use the default folder forgets the
  choice.
- **Checked when chosen.** A chosen folder goes through T8's rule (`RunSetupRefusals.RunsFolderRefusal`, `RunsFolderChoice.Chosen`):
  a refused folder is named with its character and is not remembered. The factory still checks the root at each start, so a record
  edited by hand is refused there by name (COPY-1202).
- **Only a folder on this computer's own drives** (Security lens C1). The WSL path rule (`SolverLauncherPolicy.ToWslPath`: a drive
  letter, no `..`) used to refuse a network share, a device path (`\\?\`, `\\.\`) or a `\\wsl$` path only at staging, after retention
  had run and the run folder was made. `RunSetupRefusals.IsOnALocalDrive` now applies that rule, and refuses a network drive, in three
  places: when chosen, when the remembered record is read (it falls back to the default and says why) and at the run's start before
  retention (COPY-1309). Read returns the full, normalised path.
- **COPY-1202** no longer says the app cannot change the folder. It says where the choice is made in the app, and keeps the command
  line's flag for `cfd-workbench studio` on the console.
- **Checks never change the real remembered folder.** The Desktop harness points the product setting at a scratch folder at its entry
  (as it swaps in a factory with no real solver). The Analysis and Cli harnesses arm `RealSolverGuard`, and under it a write to the real
  folder is refused (`CFD-TEST-REAL-RUNS-FOLDER`).

Known limits: a folder that disappears after it is chosen (a removed drive) fails at staging, not when shown. Flows of runs made in an
earlier folder are not found by Studio's reopen after the folder changes (it scans the current root only).

### Live start (pass rule written before the run)

`run-live.sh` runs one Desktop check in a solver lease window: the Run area's panel chooses `<scratch>/chosen runs`, the product
factory reads the choice (the real Solver setup facts, the qualified distro), the root 2D section starts from the Run button, and the
check presses Cancel at the fifth iteration. Pass: one run folder under the chosen folder, simpleFoam's log there with at least five
iterations, and no default folder made beside the choice.

**Result, 2026-12-16 17:10 UTC (ARM64 laptop, the coordinator's window; the script took and released SOLVER-BUSY): pass.**

- `PASS RunsFolder_LiveWsl_ChosenInTheRunArea_SectionStagesAndIteratesThere`, harness exit 0, script exit 0, 43 s wall (16.6 s of
  it the build; the check itself 21 s).
- The run folder landed under the chosen folder:
  `.tmp-cfd/runs-folder proof 20261216T171016Z/chosen runs/20261216T171021Z-767a06f0/runs/e6fe402c…/`, with `log.blockMesh`,
  `log.checkMesh` and `log.simpleFoam` there. simpleFoam iterated 13 times before Cancel (the check's line:
  `LIVE-RUNSFOLDER run=d2371d9d… key=e6fe402c7553 state=Cancelled iterations=13 default-folder-exists=False wall=21s`).
- No default folder was made beside the choice, no run of that minute is in the real `%LOCALAPPDATA%\CFD Workbench\cfd-runs`, and
  no `runs-folder.json` was written there.

## FR-119: one action runs every step still to do

**Question.** The setup window ran one step per click, so setup could not finish unattended. Does it now run to Ready from one action,
and what does that one action consent to?

**Answer.** The window shows the whole list first: each step's title, what it does, its time, its download size for this computer's
processor, whether Windows asks for administrator approval or a restart, and its licence (OpenFOAM's GPL-3.0 at Install OpenFOAM).
Run all remaining steps runs every step still to do, in order; each step first checks whether its work is done (T9's executor, unchanged).
Start this step stays for one step at a time.

**What one click consents to** (`RunAllConsent`, for the Security lens):

1. Every step still to do that has no licence. Each is recorded as its own consent fact with the exact technical command, at the
   moment it is about to run (a step whose check finds it done is skipped and records none), as the console's `solver-setup run` does.
2. No licence. A step with a licence is never run by a click on another card: the run stops before it and says so (COPY-1305). The
   card then shows the licence text and the action reads "I accept — run all remaining steps" (COPY-1304); that click accepts that
   one licence (recorded with `TermsAccepted` and the copy id COPY-1304) and runs the rest.
3. The administrator step runs, but Windows itself asks for permission: the person's Yes in Windows' prompt is the consent to elevate.
   Choosing No records Declined and stops the run.
4. The restart: setup never restarts Windows. The run stops and asks the person to restart, then continue.
5. A failure stops the run; what that run made is removed (T9's rule).

The Security lens accepted combined consent (PASS WITH CONDITIONS, 2026-12-16): the licence acceptance is bound to one step id,
recorded on its own, and can be declined (COPY-782). Its conditions C1 (the place rule above) and C2 (a unit check that accepting one
licence never accepts another) are met.

## Checks

- Analysis: `SetupRefusal_RunsFolder_OpenFoamFileNameRule_NamesCharacterAndFolder` (COPY-1202's new text, COPY-1295),
  `RunsFolder_Chosen_IsTheFactoryRoot_RetentionThere_RefusedNeverRemembered`, `RunsFolder_ArmedHarness_NeverChangesTheRealRememberedFolder`,
  and for C1 `RunsFolder_PlaceRule_UncDeviceWslNetworkAndDotDot_RefusedByName`,
  `RunsFolder_PlaceRule_WhenChosenOrRead_NeverRemembered_FallsBackToDefault`, `RunsFolder_PlaceRule_AtTheStart_BeforeRetentionOrARunFolder`.
- Desktop, C2: `SolverSetup_RunAllConsent_TwoLicences_AcceptingOneNeverAcceptsTheOther` (an accepted licence is bound to its one step id;
  the run-all view check alone stayed green when any accepted licence accepted them all).
- Cli: `SetupRefusalCli_StudioSolve_ProductRootWithAQuote_RefusedByName_SaysWhereItIsSet`,
  `SetupRefusalCli_ArmedHarness_NeverChangesTheRealRememberedRunsFolder`.
- Desktop: `RunsFolder_Harness_ProductSettingIsAScratchFolder`,
  `RunsFolder_RunArea_ShownAndChecked_QuotedRefusedWhenChosen_ChosenIsTheFactoryRoot` (`--wave10-ui`),
  `RunsFolder_StudioSetupCard_ShowsTheFolder_RefusesAQuotedOneWhenShown` (`--studio-desktop`),
  `SolverSetup_RunAll_ListFirst_OneActionToReady_StopsOnlyAtLicenceElevationRestartFailure` (`--solver-setup`, over T9's stub
  computer `SetupStubWorld`; it never reaches WSL, the network or a real download).
- Live: `RunsFolder_LiveWsl_ChosenInTheRunArea_SectionStagesAndIteratesThere` (`CFDW_LIVE_WSL_RUNSFOLDER=1`, via `run-live.sh`): passed 2026-12-16.

Not verified on x64 or on a computer without WSL.
