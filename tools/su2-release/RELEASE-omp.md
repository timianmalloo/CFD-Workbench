# SU2 8.5.0 for Linux, threads, built by the CFD-Workbench project

**This is not an official SU2 release.** The SU2 project did not build, test or approve these files. SU2 is the work of the SU2 contributors (https://su2code.github.io).

## What it is

SU2 is a flow solver. These are our builds of its source at commit `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`. We changed no source file of the programs; the recipe drops three lines of SU2's `meson.build` (below). This build runs one process with several threads (`SU2_CFD -t 8 case.cfg`); it has no MPI, writes no Tecplot files and neither reads nor writes CGNS files (`MESH_FORMAT= SU2` only). The builds are for the setup step of CFD-Workbench; others may use them under the licences below.

## For which computers

- `su2-8.5.0-omp-x86_64.tar.gz`: Intel and AMD 64-bit processors
- `su2-8.5.0-omp-aarch64.tar.gz`: ARM 64-bit processors

Linux, Ubuntu 24.04 (also inside WSL2), with the system libraries from Ubuntu. Those are not in the archives. Each archive unpacks to `opt/cfdw/su2-8.5.0`.

Each holds the five programs `SU2_CFD`, `SU2_DEF`, `SU2_DOT`, `SU2_GEO` and `SU2_SOL` in `bin`, and the licence texts in `share/licenses`.

**Left out: SU2's own Python tools** (`SU2_PY`, such as `shape_optimization.py` and `parallel_computation.py`, and the package FADO). They are in neither the archives nor the source archive. The programs run without them. Get them from SU2's own release: https://github.com/su2code/SU2/releases/tag/v8.5.0

Each build passed one short run. That shows that the program runs, not that its results are right.

## Check the files

    sha256sum -c SHA256SUMS

Every line must say `OK`.

## Licences and source

SU2 is free software under the GNU Lesser General Public License, version 2.1 or later: `LICENSE-SU2.txt`. Other software is built into the programs; `THIRD-PARTY-LICENSES.txt` lists it with its terms.

`su2-8.5.0-source.tar.gz` is the source of these programs, with the build tools Meson and Ninja as SU2 uses them, and with our recipe in `CFD-Workbench/build.sh`. `SOURCE-LEFT-OUT.txt` names what of SU2's source tree is not in it. Every source file in it is as SU2 published it; each submodule folder also holds an empty file named after its commit, which tells SU2's own scripts not to download it. `build.sh` built the archives; `packages.txt` lists the Ubuntu packages that it pins.

SU2's `meson.build` also asks for its Python tools, its unit tests and their library. `build.sh` takes those three lines out of its working copy before it configures the build; `SOURCE-LEFT-OUT.txt` quotes them. If you build another way, take them out too.

## A known fault of SU2 8.5.0

Without CGNS, `SU2_CFD/src/interfaces/fsi/CFlowTractionInterface.cpp` does not find one header: its include path is one folder short and was resolved by an include directory of CGNS. `build.sh` adds the include directory `SU2_CFD/src/interfaces` (in `CXXFLAGS`) and changes no source file. If you build the source another way, add it too.

## Build it again

On Ubuntu 24.04, with `build.sh` and the source archive in one folder:

    bash build.sh packages
    bash build.sh "$PWD/work" "$PWD/su2-8.5.0-source.tar.gz"

The first line needs the network, the second does not. The archive appears in `work`; its SHA-256 is the one in `SHA256SUMS`.

There is no warranty.
