---
id: proof-setup-executor
title: "The guided setup runs its steps: one executor below the window and the console"
type: proof-pack
summary: "Ruling 340 (FR-113): one setup executor, with no UI, runs the catalogue's typed steps through the setup adapters; the window's primary button and `solver-setup run` both drive it. Stub checks cover success, resume after a stop at each step, cleanup of only what a run made, a taken name, low disk and WSL 2 not enabled. Not verified on x64 or on a computer without WSL."
status: active
owner: "@t9-setup-executor"
phase: implementation
tags: [wsl, arm64, openfoam, solver-setup, executor]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-distro-name, rel: depends-on }
---

# The guided setup runs its steps (Ruling 340, FR-113)

**Question.** Before this change the window's primary button only recorded consent. No code ran a setup step for the user. Does
the setup now run, and is it safe to run on a computer that already has other Linux distros?

**Answer.** Yes, on this ARM64 laptop with WSL 2 already on. `SetupExecutor` (src/CfdWorkbench.Analysis/SolverSetup) runs the
catalogue's steps. It has no UI. The window's primary button and the console's `solver-setup run` both drive it, and both show the
same line for each step. Not verified on x64 or on a computer without WSL.

## The steps

Each step first checks its own result. If the work is done, the step records `Skipped` and runs nothing. This is how resume
works: a stopped run is followed by a new run, and the new run skips what is done. Every step records one fact with its time,
its bytes and its outcome on the normal path.

| Step | Self-check (skip when) | Runs | Cleanup on a failed or stopped run | Measures |
|---|---|---|---|---|
| `survey.win` | never skips (read-only) | the read-only survey | none | time |
| `wsl.enable` | WSL is on with default version 2, or this step already asked Windows and a restart is pending | `wsl.exe --install --no-distribution`, elevated, once | none | time, elevation used |
| `os.restart` | WSL 2 is ready and no restart is pending | nothing; it stops the run and asks the user to restart | none | time |
| `wsl.base.download` | a hand-installed solver qualifies; the target distro exists and setup made it; the cached image matches the pin (size and SHA-256) | refuses a target name setup did not make, and refuses when free disk is under 4 GiB or unreadable, before any byte is fetched; then the pinned HTTPS download | the verified image stays in the cache for the next try | time, bytes |
| `wsl.base.import` | hand-installed; target exists and setup made it | a second survey just before; the checked image is held open against writes and deletes from its hash check through `wsl.exe --import <name> <folder> <image> --version 2`; WSL's already-exists failure is refused as `wsl.name-taken` and makes nothing removable; a half-made import of setup's own is removed first | removes the distro this run imported, and only it | time |
| `of.repo` | hand-installed; the source list equals the pinned line and the index offers `openfoam2512=2512.0-2` | fetch the key over HTTPS; refuse unless it holds exactly one public key (with its user id and signatures), its OpenPGP v4 fingerprint matches the pin and the dearmored keyring's SHA-256 matches `OpenFoamKeyringSha256`; place keyring and list with `install -D -m 0644`, `apt-get update` | as import | time, bytes (key plus apt's own count) |
| `of.install` | both packages installed at `2512.0-2`, the openfoam2512 index entry's SHA-256 matches the processor's pin and openfoam2512-common's matches `OpenFoamCommonSha256`; a hand-installed distro is checked read-only | `apt-get install -y --no-install-recommends openfoam2512=2512.0-2 openfoam2512-common=2512.0-2` | as import | time, bytes (apt's count) |
| `of.identify` | the latest identify check passed for this distro and install identity | blockMesh banner on the cavity case | as import | time |
| `smoke.openfoam` | the latest smoke passed for this distro and identity, and setup is Ready | the smoke case; Courant mean 0.222158 within 1e-3 | as import; on a pass the cached image is deleted | time |
| `wsl.unregister` (Remove) | the distro is absent, or setup did not make it: the facts must say so and WSL's BasePath (HKCU Lxss) must be setup's import folder (else it refuses and says so) | `wsl.exe --unregister <name>` | none | time |
| `cache.clear` (Remove) | nothing cached | deletes only the pinned image files in the cache | none | time, bytes freed |

Every command is a typed argument list in `SetupCommands` (src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs). No command is
built from text, and the text shown under Technical details names the same words (checked). Setup makes only its own name or a
`cfdw-setupproof-*` scratch name. `WindowsSetupActions` refuses to unregister any other name, or its own name when WSL keeps that
distro's disk outside setup's import folder. In a distro setup did not make it runs only the read-only root commands
(`SetupCommands.ReadOnlyRootCommands`). Facts and reports name the pinned file, never a local path. The one elevated program is
`<System32>\wsl.exe` by its full path, started from System32.

## WSL 2 not enabled

The plan: `wsl.enable` runs one elevated step (Windows asks for permission once). Its outcome is `NeedsRestart`. The next step,
`os.restart`, stops the run and says: "Restart Windows, then open CFD Workbench and continue setup." Setup never restarts Windows
itself, registers nothing to run at the next sign-in (Ruling 346: no RunOnce), and never asks for elevation a second time while
the restart is pending. After the restart the user opens CFD Workbench and continues setup; the survey finds WSL 2, both steps
skip, and the run continues with the download. Choosing No in the Windows prompt records `Declined`
(`win.uac-declined`) and nothing else runs.

**Not proven on this laptop.** WSL 2 is already on here, and the brief forbids enabling a Windows feature or restarting. The plan
is proven only over stub actions (`SetupExecutor_Stub_WslNotEnabled_OneElevatedStep_RestartThenResume`). Whether Windows returns
a readable exit code from the elevated `wsl.exe` is an `assume:` in `WindowsSetupAdapters.RunElevatedWslEnableAsync`.

## Stub checks

All run over stub actions or a stub computer; none can reach WSL, the network or a real download.

- Analysis: `SetupExecutor_Stub_*` (success, stop at each step then resume, failed or cancelled run removes only what it made,
  taken name refused, hand-installed distro used read-only, low disk refused before the download, WSL 2 not enabled),
  `SetupExecutor_EveryCatalogueStep_HasAnExecutorPath_AndEveryAdapterACaller` (UNCALLED-WRITER control),
  `SetupExecutor_TypedCommands_ShownEqualsRun_SigningKeyFingerprint`, `SetupExecutor_ServiceForACheck_HasNoRealActions`.
- Core: `SolverSetup_StepCard_DownloadSizeFromTheProcessorsPin_Arm64Shows62MB` (FR-116),
  `SolverSetup_Selector_SkippedIsDone_RemovalVoidsTheDistrosStepsAndChecks`.
- Analysis, Security lens fixes: `SetupExecutor_Stub_KeyFileWithASecondKey_RefusedAndNothingWritten`,
  `SetupExecutor_Stub_NameTakenAfterTheSurvey_OrReplacedByHand_NeverUnregistered`,
  `SetupExecutor_ElevatedStep_StartsSystem32WslByFullPath`, `SetupExecutor_Stub_ImageHeldAgainstWritesFromItsCheckThroughTheImport`,
  `SetupExecutor_Stub_CommonPackage_HashPinnedLikeTheMainPackage`, `SetupExecutor_Stub_FactsAndReports_HoldNoLocalPath`,
  `SetupExecutor_RealActions_OtherDistro_OnlyReadOnlyRootCommands` (over a scripted runner),
  `SetupExecutor_Stub_PackageCheck_ReadOnly_MatchesThePinsOrSaysWhich` (Ruling 346 D4).
- Desktop: `SolverSetup_PrimaryButton_DrivesTheExecutor_ProgressStopAndEachOutcome` (also the cache's size, Ruling 346 D3),
  `SolverSetup_AllSixHardStates_RenderCleanly` (no Restart now, the plain restart line),
  `SolverSetup_ProductService_InTheHarness_RefusesEveryRealAction` (Ruling 346: the Desktop harness gives the product service
  `NoRealSetupActions` unless `CFDW_LIVE_SETUP_EXECUTOR=1`).
- Cli: `Cli_SolverSetup_RunAndRemove_DriveTheExecutor_PrintEachStepsOutcome` (also `--help` lists the exit codes).

## Live run

`live-executor-proof.sh [scratch-name] [identify-distro]` reproduces it. With an identify-distro it also runs the read-only
package check against that distro (Ruling 346 D4).

**Run 2026-12-16, 10:01-10:02 UTC, this ARM64 laptop, in the coordinator's lease window** (receipt:
`2026-12-16-arm64.json`). `bash docs/proof/setup-executor/live-executor-proof.sh cfdw-setupproof-t9 cfdw-openfoam2512-arm64`;
both checks PASS. The run took 45.2 s and ended `Ready`.

| Step | Outcome | Time | Bytes |
|---|---|---|---|
| `survey.win` | Succeeded | 0.2 s | 0 |
| `wsl.enable` | Skipped (WSL 2 on) | 0 | 0 |
| `os.restart` | Skipped | 0 | 0 |
| `wsl.base.download` | Succeeded | 7.3 s | 388,300,496 |
| `wsl.base.import` | Succeeded, with the image held open (FileShare.Read) through the import | 9.4 s | 0 |
| `of.repo` | Succeeded (one key, fingerprint and keyring SHA-256 matched) | 14.7 s | 41,601,691 |
| `of.install` | Succeeded | 11.2 s | 71,700,000 |
| `of.identify` | Succeeded | 0.5 s | 0 |
| `smoke.openfoam` | Succeeded; the cached image was then deleted | 1.8 s | 0 |
| `wsl.unregister` (Remove) | Succeeded: removed `cfdw-setupproof-t9` | 1.5 s | 0 |
| `cache.clear` (Remove) | Skipped: nothing left to remove | 0 | 0 |

- The scratch distro qualified by the product's own check (`CfdSubstrateQualification.Qualify`: qualified). With it present,
  runs still picked `cfdw-openfoam2512-arm64`.
- The scratch packages match the pins (`packageCheckOfScratch`: installed, index SHA-256 `f01ec409...88a5`, common matches).
- After Remove, the distros are `Ubuntu-24.04` and `cfdw-openfoam2512-arm64`, as before; `cfdw-setupproof-t9` is gone.
- Read-only package check of the hand-installed `cfdw-openfoam2512-arm64` (Ruling 346 D4): installed `2512.0-2`, index
  Architecture `arm64`, SHA-256 `f01ec4093ac66ad6afcb61ed0144e5ee3df2425a16ffea52f45c93f7c1e588a5`; openfoam2512 and
  openfoam2512-common both match the pins. Only the three read-only root commands ran there.

Not verified on x64 or on a computer without WSL.
