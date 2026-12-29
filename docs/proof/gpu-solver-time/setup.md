---
id: proof-gpu-solver-time-setup
title: "Run the solver comparison on this laptop or the Surface"
type: doc
status: active
owner: "@astra-ttc"
phase: qualification
tags: [gpu, wsl2, arm64, openfoam, su2, setup]
links:
  - { to: coordination-second-machine-gpu, rel: depends-on }
  - { to: adr-0014-openfoam-wsl2-windows-nvidia, rel: depends-on }
  - { to: design-solver-time, rel: documents }
  - { to: proof-gpu-solver-time-decisions, rel: relates-to }
review-by: "2027-01-15"
summary: >-
  Reproduce a CPU-only comparison on Windows ARM64 or a five-route comparison on the x64 workstation.
  The second half records the exact installed versions and provenance of the x64 environment.
review-suggested:
  - { by: adr-0014-openfoam-wsl2-windows-nvidia, on: 2026-12-29, reason: "Amendment 1: the structured C-grid is the 3D wing mesh route of record and the distro name comes from RouteCatalogue." }
---

# Run the comparison

Run from the checkout root in **Git Bash on Windows**. The product's dedicated WSL2 guest needs Python
3.11 or newer and OpenFOAM ESI v2512. No Python package installation is needed for timing. The Windows
interpreter and .NET SDK follow `.python-version` and `global.json`. A process in another distro,
a Windows SU2 executable or the x64 receipt is not a substitute for a local calibration.

**This x64 installation.** The pinned Windows x64 SDK was installed in an isolated directory after
checking Microsoft's release-manifest SHA-512. If the shell sees only an older SDK, set the following
inside this Git Bash session before building. The path is local to this PC. On a Surface with its own
pinned SDK, use that SDK instead.

```bash
sdk="$(cygpath -u "$LOCALAPPDATA")/CFDWorkbenchSDK/10.0.402"
if test -x "$sdk/dotnet.exe"; then
    export DOTNET_ROOT="$(cygpath -w "$sdk")"
    export PATH="$sdk:$PATH"
fi
dotnet --version
```

## Quick start on the Surface

Use the distribution actually listed by WSL. The current product name is `cfdw-openfoam2512`.
A pre-existing hand-installed ARM64 guest can be named `cfdw-openfoam2512-arm64`.
Stay on AC. Do not run another solve, installation or build during a benchmark.
Choose an unused local output name each time. Run the quick start in the primary checkout.
With multiple worktrees, use the shared lease directory described below. Check that
`dotnet --version` resolves the SDK in `global.json` before building. The repository
Python helper selects the pinned interpreter and can install it if missing.

```bash
set -euo pipefail
. tools/py-resolve.sh
py --version
dotnet --version
export MSYS2_ARG_CONV_EXCL='*'
wsl.exe --list --verbose
distro=cfdw-openfoam2512
run=surface-cpu-01
mkdir -p .tmp-cfd
dotnet build src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj -c Release
cli=src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe
py -m tools.solver_time --distro "$distro" probe --out ".tmp-cfd/$run-machine.json"
"$cli" solver-time select --machine ".tmp-cfd/$run-machine.json" --task cylinder --recipe re10-v1 --cells 2048 --threads 1
py -m tools.solver_time --distro "$distro" calibrate --out "/var/tmp/$run" --cells 2048 --routes foam-cpu
wsl.exe -d "$distro" --exec /usr/bin/cp "/var/tmp/$run/campaign.json" ".tmp-cfd/$run.json"
py -m tools.solver_time --distro "$distro" probe --out ".tmp-cfd/$run-current.json"
"$cli" solver-time select --machine ".tmp-cfd/$run-current.json" --profile ".tmp-cfd/$run.json" --task cylinder --recipe re10-v1 --cells 2048 --threads 1 --json
```

With only native CPU, expect a native measurement and no comparative speed claim. If SU2 is installed
in the guest, use a fresh run name and `--routes foam-cpu su2-cpu`. Omit both `--cells` and `--routes` to
run all three sizes on every detected route. Select each size separately. The large case can take hours.
Use `pilot` in place of `calibrate` for one untimed qualification pass. A pilot has no five-round distribution.

**Multiple worktrees.** Pass the same `--lease-dir /mnt/<drive>/<primary-checkout>/.tmp-cfd` to each runner
when more than one checkout shares a laptop. The default is `.tmp-cfd` relative to the current checkout.
A busy solver or join causes a refusal. If a process was interrupted, inspect Linux processes, any named
Nsight session, the owner token and the local partial receipt before restarting. Never remove another
owner's lock. The guard and captured facts are local to one computer.

**Reading the decision.** Check task, recipe, build, threads, status, median seconds, range and reasons.
An absent profile only permits a supported CPU fallback for a known bounded calibration. A failed local
calculation cannot qualify by fallback. A foreign machine's failure cannot veto a local CPU. An inconclusive
result indicates noise or overlap. A valid action is to investigate the noise and repeat the entire comparison
under a new name, retaining both records. Do not splice favorable trials together. If the request is for
a wing, section or assembly, supply a case-specific campaign from a separately verified producer.
The built-in generator is a calibration family. It cannot issue a 3D wing estimate.

**Required output.** Omit `--solver` or use `--solver any` for a comparison across solvers.
Use `--solver su2` or `--solver openfoam` only when the output must come from that family.
The required solver does not change the campaign. It restricts the candidates after admission.
For SU2 the native reference is still required to qualify the results. It does not compete on time.
Only the paired SU2 CPU measurement can establish whether its CUDA route is worth using.

**Negative control on ARM.** Use the x64 campaign as `--profile` with a *fresh ARM* `--machine` for
the same cylinder request. It must not return a measured winner. Verify ARM local native support separately.
Per [the Surface handoff](../../coordination/second-machine-gpu.md), keep x64 and ARM results separate
until the cross-processor equivalence check has been measured.

## Machine preparation and security

On this x64 workstation the dedicated distro already exists. **Do not import over it.** Windows WSL
2.7.10.0 and the NVIDIA Windows driver were already present. The pre-existing default Ubuntu and Docker
distributions were not used for solver installation. The imported Ubuntu 24.04.5 image was the x64 pin in
[RouteCatalogue](../../../src/CfdWorkbench.Core/SolverSetup/RouteCatalogue.cs), 388,975,696 bytes,
SHA-256 `bb415d824822c4b878125729af451a5d18fb13d1cf5cbed9a7393ad64ac6039e`.
It was imported through [WSL](https://learn.microsoft.com/en-us/windows/wsl/basic-commands) as
`cfdw-openfoam2512` with version 2. The guest inherited the existing 18 GiB WSL memory cap, 24 CPUs and
zero swap. The benchmark uses guest capacity. Windows physical memory is much larger.

The signed OpenCFD and NVIDIA repository keys matched the reviewed hashes in
[the build script](../../../tools/wsl-build-openfoam-cuda.sh). The signatures reported
`DC93C096174122E256DA24063386DD74948D208F` and `EB693B3035CD5710E231E123A4B469963BF863CC`.
On a **fresh dedicated** x64 guest only, stage the [NVIDIA archive key](https://developer.download.nvidia.com/compute/cuda/repos/ubuntu2404/x86_64/cuda-archive-keyring.gpg)
as `cuda-archive-keyring.gpg` and dearmor [the OpenCFD key](https://dl.openfoam.com/pubkey.gpg) as
`openfoam-archive-keyring.gpg` in `/root/reviewed`. The build script replaces the guest's package sources,
checks the digests and signed indexes, simulates package transactions and refuses Linux GPU driver installs
or package removals. Never run it in a general-purpose guest. On ARM without NVIDIA skip the CUDA script
and use the existing CPU setup. Neither a Linux driver nor the full CUDA package is needed on the Windows host.
See [NVIDIA's WSL guide](https://docs.nvidia.com/cuda/wsl-user-guide/index.html).

The exact x64 build invocation in the dedicated guest from this checkout was

```bash
bash tools/wsl-build-openfoam-cuda.sh --mode full --keyrings /root/reviewed --cuda-arch 120 --make-np 8
```

The explicit architecture was taken from `nvidia-smi --query-gpu=compute_cap --format=csv,noheader`.
The toolchain's list of supported targets is **not** the device. The Windows driver advertises CUDA 13.1.
The guest toolkit is 13.2.2-1 with nvcc 13.2.86. The PETSc 3.26.0 CUDA build, its CUDA check and actual matrix
kernels ran here. This observation makes no compatibility promise about other drivers.

| Item | Verified on this x64 machine |
|---|---|
| OpenFOAM | 2512.0-2 for main and common, _bd2b6720-20260127, linux64GccDPInt32Opt |
| Signed main package SHA-256 | `c59e65ffd99c9143fd7c2594dc9776e9d7190124965efdb667e28677d93f3fed` |
| Signed common package SHA-256 | `f438ecbfaff0248b9273502f3b43a6cb1b4f81c07224dbda811f1b48d989026f` |
| PETSc | Configuration 56 s, build 111 s, check 6 s. ex19 passed on 1 and 2 ranks and CUDA, ex5f passed. |
| petsc4Foam | Commit `cb1badc4978306e7001a4654dcdf53f284a92365`, load verified by foamHasLibrary |
| Native cavity | checkMesh reported Mesh OK, icoFoam reached 0.5 under Disallowing and ended normally |
| SU2 | 8.6.0 Harrier. The vendor CPU executable and locally compiled CUDA forward and CPU AD binaries are separate. |
| Nsight Systems | 2025.6.3.541, per-size matrix kernel check, no profiler in measured trials |

## SU2 installation record

The x64 CPU route uses [the SU2 8.6.0 Linux OpenMP release](https://github.com/su2code/SU2/releases/tag/v8.6.0).
The 31,553,370-byte archive was checked against the published SHA-256
`b306dcb7e76caec54e376542916aae14a32abd6c2f6fa8b871ec10ffe80b41ac`.
Its executable is `/opt/su2-8.6.0/bin/SU2_CFD`, linked as `/usr/local/bin/SU2_CFD`.
The source build uses [the matching immutable release](https://github.com/su2code/SU2/tree/7048fd35f56d4bf52e586429d6746a36a10255f8)
with GCC 13 and Ninja 1.11.1. The following commands document the clean-source method.
Run in the dedicated Linux guest with an unused prefix and signed system dependencies already installed.
Use the CPU branch of the recipe for a native ARM64 trial. Its build and solver results require verification
on that machine. Do not install the x64 archive on ARM64.

```bash
set -euo pipefail
git clone --depth 1 --branch v8.6.0 https://github.com/su2code/SU2.git su2-8.6.0-src
cd su2-8.6.0-src
test "$(git rev-parse HEAD)" = 7048fd35f56d4bf52e586429d6746a36a10255f8
git submodule update --init --depth 1 --jobs 3 -- externals/{meson,eigen,medi,codi,mel,FADO,opdi} subprojects/MLPCpp
python3 preconfigure.py --no-mpp --no-coolprop
export CC=gcc-13 CXX=g++-13
prefix=/opt/su2-8.6.0-cpu
flags=(-Dwith-mpi=disabled -Dwith-omp=false -Dbuildtype=release)
if test "${BUILD_CUDA:-0}" = 1; then
    test "$(nvidia-smi --query-gpu=compute_cap --format=csv,noheader)" = 12.0
    prefix=/opt/su2-8.6.0-accel
    export CUDA_HOME=/usr/local/cuda-13.2
    export PATH="$CUDA_HOME/bin:$PATH" LIBRARY_PATH="$CUDA_HOME/lib64" LD_LIBRARY_PATH="$CUDA_HOME/lib64" CPATH="$CUDA_HOME/include"
    flags+=(-Denable-autodiff=true -Denable-cuda=true -Dcuda-arch=sm_120)
fi
python3 externals/meson/meson.py setup build --prefix="$prefix" "${flags[@]}"
ninja -C build -j 5 install
"$prefix/bin/SU2_CFD" --help
```

For the x64 acceleration build only, set `BUILD_CUDA=1` before the block. A CPU-only build uses
the default flags. The probe looks for a CPU executable at `/usr/local/bin/SU2_CFD` and a CUDA forward
executable at `/usr/local/bin/SU2_CFD_CUDA`. Link only a verified binary into an unused slot.
The x64 forward build points to `/opt/su2-8.6.0-accel/bin/SU2_CFD`. The same prefix contains
`SU2_CFD_AD`, `SU2_DEF`, `SU2_DOT_AD` and FADO sources. An installed AD executable is not proof
of a transition derivative. See [the workflow limits](../../proposals/gpu-accelerated-simulation.md).

The Windows runner uses [GetSystemPowerStatus](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getsystempowerstatus)
and [PowerGetActiveScheme](https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powergetactivescheme).
The guest runs solvers in private directories with clean environments. Keep logs and traces local.
A changed software build, probe, methodology or included work needs a fresh qualification.
