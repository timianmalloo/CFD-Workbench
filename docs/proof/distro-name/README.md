---
id: proof-distro-name
title: "One WSL distro name: the guided setup and runs agree, and the setup picks its image and package by processor"
type: proof-pack
summary: "Ruling 339 (OQ-3): the setup imports cfdw-openfoam2512 on every processor from the image and OpenFOAM package for that processor; a run tries the neutral name first, then the hand-installed cfdw-openfoam2512-arm64. arm64 sources opened and recorded; the live setup proof passed on arm64 under a scratch name (43 s, 2.45 GB peak); x64 not verified on x64."
status: active
owner: "@t6-distro-name"
phase: implementation
tags: [wsl, arm64, x64, openfoam, solver-setup, distro-name]
links:
  - { to: rulings, rel: depends-on }
  - { to: proof-wsl-preflight, rel: depends-on }
---

# One WSL distro name (Ruling 339)

**Question.** Does the guided Solver setup produce the solver that runs, on either processor? Before this change it did not.
Runs used `cfdw-openfoam2512-arm64`, while the setup imported `cfdw-openfoam2512` from amd64-only images and packages.

**Answer.** The name now lives in one place, `RouteCatalogue.WslDistroName` (`cfdw-openfoam2512`). The setup imports it
on every processor. `RouteCatalogue.WslDistroCandidates` lists the names a run tries, in order: the neutral name, then
`cfdw-openfoam2512-arm64`. The second is the distro installed by hand on the developer laptop, and it keeps qualifying with no
reinstall. A run uses the first candidate that the setup survey lists as WSL 2. The step card, the import step and
`cfd-run run` all read this one rule. The setup's image and OpenFOAM package come from the surveyed processor
(`RouteCatalogue.PinsFor`).

## Sources opened on 2026-12-15 (none assumed)

| Pin | Processor | URL | Bytes | SHA-256 | Where the hash was read |
|---|---|---|---|---|---|
| `ubuntu-wsl-amd64` | x64 | `https://releases.ubuntu.com/noble/ubuntu-24.04.5-wsl-amd64.wsl` | 388,975,696 | `bb415d824822c4b878125729af451a5d18fb13d1cf5cbed9a7393ad64ac6039e` | `https://releases.ubuntu.com/noble/SHA256SUMS`; size from the HTTP `Content-Length` |
| `ubuntu-wsl-arm64` | ARM64 | `https://cdimage.ubuntu.com/releases/noble/release/ubuntu-24.04.5-wsl-arm64.wsl` (301 to `/ubuntu/releases/...`) | 388,300,496 | `74478b5024d9047397ba79d17c27f73caf85ada4988f88cffc2892d65e6a806b` | `https://cdimage.ubuntu.com/releases/noble/release/SHA256SUMS`; size from `Content-Length` |
| `openfoam2512-deb` | x64 | `https://dl.openfoam.com/repos/deb/dists/noble/main/binary-amd64/Packages` | 68,264,976 | `c59e65ffd99c9143fd7c2594dc9776e9d7190124965efdb667e28677d93f3fed` | the `openfoam2512 2512.0-2 amd64` stanza of that index |
| `openfoam2512-deb-arm64` | ARM64 | `https://dl.openfoam.com/repos/deb/dists/noble/main/binary-arm64/Packages` | 61,532,936 | `f01ec4093ac66ad6afcb61ed0144e5ee3df2425a16ffea52f45c93f7c1e588a5` | the `openfoam2512 2512.0-2 arm64` stanza of that index |

- `releases.ubuntu.com/noble` publishes WSL images for amd64 only. `ubuntu-24.04.5-wsl-arm64.wsl` there returns HTTP 404.
  Canonical publishes the arm64 image on `cdimage.ubuntu.com`.
- `dl.openfoam.com` redirects (302) to SourceForge. Each fetched Packages index matches the SHA-256 in the repository's
  `dists/noble/Release` file: amd64 `a86b187a…87bf`, 285,793 bytes; arm64 `e591f8dc…fd7b`, 201,130 bytes. apt checks
  that `Release` file's signature.
- The arm64 package hash is confirmed a second way. `docs/proof/wsl-preflight/2026-10-21-arm64-download.json` downloaded
  `openfoam2512_2512.0-2_arm64.deb` on 2026-10-21 and hashed it to the same 61,532,936 bytes and `f01ec409…e588a5`.
  That proof (`docs/proof/wsl-preflight/README.md`) also reports that the five `openfoam2512*=2512.0-2` packages resolve
  for arm64 from the signed repositories.
- The laptop's hand-installed distro was read with read-only commands only: `dpkg-query` and `apt-cache policy`. It has
  `openfoam2512 2512.0-2 arm64` from `https://dl.openfoam.com/repos/deb noble/main arm64 Packages`, with the source line
  `deb [arch=arm64 signed-by=/etc/apt/keyrings/openfoam-archive-keyring.gpg] https://dl.openfoam.com/repos/deb noble main`.
  It also has `/usr/bin/openfoam2512`. So the launcher path in `SolverLauncherPolicy` applies on arm64. On x64 the same
  package name installs the same launcher; this is Inferred, not verified on x64.
- The pinned smoke build `_bd2b6720-20260127` is the build the run pipeline checks against the banner, and the pipeline
  fails closed on any other build. Runs on this arm64 laptop pass that check. Inferred: the arm64 package reports this build.
  The live proof below observes it directly.

## x64

**Not verified on x64.** There is no x64 computer in this wave. The x64 pins are the ones the route already had. Today's
indexes confirm them byte for byte, but no x64 import, install or smoke has been run. The x64 run is one human step on
the user's x64 laptop: `bash docs/proof/distro-name/live-setup-proof.sh`.

## Checks (Analysis and Cli harnesses)

- `DistroName_SetupImportName_IsTheNameRunsQualify`: the name in the import step's command is the name every later step
  uses. A run qualifies it, and the setup sees it as imported.
- `DistroName_NeutralFirst_ThenThisLaptopsArm64_FirstThatQualifiesIsUsed`: this laptop's survey (Ubuntu-24.04 plus
  `-arm64`) still runs in `-arm64`. When both distros exist, the neutral name wins. A WSL 1 neutral distro falls through to
  `-arm64`. The refusals name the real reason.
- `DistroName_SetupPins_ImageAndPackagePerProcessor_RecordedHashes`: the table above, per processor.
- `DistroName_SetupCard_Arm64SurveyShowsArm64ImageHash`: the download card of an ARM64 survey shows the arm64 image and hash.
  An x64 survey shows the amd64 ones.
- `DistroName_CliDefault_FromTheSetupSurvey_ThisLaptopResolvesArm64` and `DistroNameCli_CfdRunDefault_TakesTheSetupRule_HelpNamesBothNames`:
  `cfd-run run` with no `--distro` takes the rule's pick from the stored survey.
- `DistroName_Live_ThisLaptop_StoreAndWslListResolveArm64` (opt-in, `CFDW_LIVE_WSL_NAME=1`, read-only): the user's
  stored survey and the live `wsl.exe --list --verbose` on this laptop both resolve to `cfdw-openfoam2512-arm64`.

## Live setup proof

Reproduce with `bash docs/proof/distro-name/live-setup-proof.sh cfdw-setupproof-t6`. Only run it in a granted window,
because it downloads about 390 MB and imports a scratch distro. It runs the opt-in check
`DistroSetup_Live_ScratchName_DownloadImportInstallSmoke` (`tests/CfdWorkbench.Analysis.Tests/DistroSetupLiveProof.cs`),
in this order:

1. The survey's processor picks the pins.
2. `WindowsSetupAdapters.DownloadAndVerifyAsync` downloads the image and checks its size and SHA-256.
3. `WindowsSetupAdapters.RunWslImportStepAsync` imports it under the scratch name.
4. `of-repo.sh` writes the signed source, after checking the key fingerprint against
   `RouteCatalogue.OpenFoamGpgFingerprint`.
5. The catalogue's `apt-get update` and `of.install` commands run as argv, with only the distro name swapped.
6. The installed `.deb` is checked against this processor's pin.
7. `SolverLauncher.RunOpenFoamSmokeAsync` runs the smoke in the scratch distro.
8. The check confirms the scratch name does not change what a run picks, and unregisters the scratch distro (and only it).

The receipt is written beside this note as `<date>-<arch>.json`. The arch is the one the survey recorded.

### Result, 2026-12-16 06:45Z, arm64 (the laptop), in the coordinator's window: PASS

Receipt: `2026-12-16-arm64.json`. The run held the `SOLVER-BUSY` lease and nothing ran beside it.

| What | Observed |
|---|---|
| Processor (product survey) | `Arm64` |
| Pins the setup picked | `ubuntu-wsl-arm64` (`74478b50…806b`, 388,300,496 bytes); `openfoam2512-deb-arm64` (`f01ec409…e588a5`, 61,532,936 bytes) |
| Download (`DownloadAndVerifyAsync`) | Size and SHA-256 matched the pin; 6.5 s |
| Import (`RunWslImportStepAsync`, name `cfdw-setupproof-t6`) | Succeeded; 8.3 s |
| `of.repo` | Key fingerprint matched `DC93C096…208F`, source written for arm64; 4.4 s. The catalogue's `apt-get update` took 8.8 s |
| `of.install` (catalogue command) | `openfoam2512 2512.0-2 arm64` and `openfoam2512-common 2512.0-2 all`; 10.8 s. The cached `.deb` hashed to the arm64 pin, `f01ec409…e588a5` |
| Smoke (`RunOpenFoamSmokeAsync`) | Succeeded: banner `Disallowing`, build `_bd2b6720-20260127` (the pinned build), Courant mean 0.222158; 1.9 s |
| Run qualification of the scratch distro (`CfdSubstrateQualification.Qualify`, named) | Qualified |
| What a run with no named distro picks, before and with the scratch present | `cfdw-openfoam2512-arm64` both times: a scratch name is never a candidate |
| Time | 42.8 s in the check; 52 s for the whole script, including a 7 s incremental build |
| Disk | Peak 2.45 GB used on D: before unregistering (the scratch VHDX 2.06 GB plus the image 0.39 GB). 4 KB net after cleanup |
| Cleanup | `wsl --unregister cfdw-setupproof-t6` succeeded. Afterwards the list is `Ubuntu-24.04`, `cfdw-openfoam2512-arm64`, as before. The scratch folders were deleted and the lease released |

This proves that, on arm64, the guided setup's own pins and adapters produce a distro the run rule qualifies, with the
pinned build passing the smoke. The import used the scratch name, not the neutral one, because Ruling 339 condition 1
forbids creating `cfdw-openfoam2512` on this laptop. The name rule itself is covered by the checks above. The receipt's
first file name said `amd64`: the script read the shell's `PROCESSOR_ARCHITECTURE`, and an x64 Git Bash emulated on
ARM64 reports `AMD64`. The script now names the receipt from the survey's processor.

## Gap found on the way (a finding, not in scope)

No product code executes the guided setup's download, import, `of.repo` or `of.install` steps. The setup view's primary
button records consent only. `WindowsSetupAdapters.DownloadAndVerifyAsync` and `RunWslImportStepAsync` have no caller in
`src`. The live proof therefore drives those adapters directly. The coordinator took the step executor to the Owner.
