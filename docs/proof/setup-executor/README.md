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
| `wsl.base.import` | hand-installed; target exists and setup made it | `wsl.exe --import <name> <folder> <image> --version 2`; a half-made import of setup's own is removed first | removes the distro this run imported, and only it | time |
| `of.repo` | hand-installed; the source list equals the pinned line and the index offers `openfoam2512=2512.0-2` | fetch the key over HTTPS, check its OpenPGP v4 fingerprint against the pin, place keyring and list with `install -D -m 0644`, `apt-get update` | as import | time, bytes (key plus apt's own count) |
| `of.install` | both packages installed at `2512.0-2`, and the index entry's SHA-256 matches the processor's pin; a hand-installed distro is checked read-only | `apt-get install -y --no-install-recommends openfoam2512=2512.0-2 openfoam2512-common=2512.0-2` | as import | time, bytes (apt's count) |
| `of.identify` | the latest identify check passed for this distro and install identity | blockMesh banner on the cavity case | as import | time |
| `smoke.openfoam` | the latest smoke passed for this distro and identity, and setup is Ready | the smoke case; Courant mean 0.222158 within 1e-3 | as import; on a pass the cached image is deleted | time |
| `wsl.unregister` (Remove) | the distro is absent, or setup did not make it (then it refuses and says so) | `wsl.exe --unregister <name>` | none | time |
| `cache.clear` (Remove) | nothing cached | deletes only the pinned image files in the cache | none | time, bytes freed |

Every command is a typed argument list in `SetupCommands` (src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs). No command is
built from text, and the text shown under Technical details names the same words (checked). Setup makes only its own name or a
`cfdw-setupproof-*` scratch name; `WindowsSetupActions` refuses to unregister any other name.

## WSL 2 not enabled

The plan: `wsl.enable` runs one elevated step (Windows asks for permission once). Its outcome is `NeedsRestart`. The next step,
`os.restart`, stops the run and tells the user to restart Windows; setup never restarts Windows itself, and it never asks for
elevation a second time while the restart is pending. After the restart the user starts setup again, the survey finds WSL 2,
both steps skip, and the run continues with the download. Choosing No in the Windows prompt records `Declined`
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
- Desktop: `SolverSetup_PrimaryButton_DrivesTheExecutor_ProgressStopAndEachOutcome`.
- Cli: `Cli_SolverSetup_RunAndRemove_DriveTheExecutor_PrintEachStepsOutcome`.

## Live run

`live-executor-proof.sh` reproduces it. Results are filled in below after the run in the coordinator's lease window.
