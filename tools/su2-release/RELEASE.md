# SU2 8.5.0 for Linux, built by the CFD-Workbench project

**This is not an official SU2 release.** The SU2 project did not build, test or approve these files. SU2 is the work of the SU2 contributors (https://su2code.github.io).

## What it is

SU2 is a flow solver. These are our builds of its source at commit `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`. We changed nothing in that source. The builds are for the setup step of CFD-Workbench; others may use them under the licences below.

## For which computers

- `su2-8.5.0-x86_64.tar.gz`: Intel and AMD 64-bit processors
- `su2-8.5.0-aarch64.tar.gz`: ARM 64-bit processors

Linux, Ubuntu 24.04 (also inside WSL2), with Open MPI 4.1.6 and the system libraries from Ubuntu. Those are not in the archives. Each archive unpacks to `opt/cfdw/su2-8.5.0`.

Each build passed one short run. That shows that the program runs, not that its results are right.

## Check the files

    sha256sum -c SHA256SUMS

Every line must say `OK`.

## Licences and source

SU2 is free software under the GNU Lesser General Public License, version 2.1 or later: `LICENSE-SU2.txt`. Other software is built into the programs; `THIRD-PARTY-LICENSES.txt` lists it with its terms. TecIO is under Tecplot's own agreement: by installing or using these programs you agree to it.

The exact source, with its submodules, is `su2-8.5.0-source.tar.gz`. `build.sh` is the script that built the archives; `packages.txt` lists the Ubuntu packages that it pins.

There is no warranty.
