# May we pass the proven SU2 builds on in binary form?

**No, not as built.** ParMETIS is statically linked into the programs, and its licence forbids redistribution without prior approval. This is a reading of the licence texts by an agent, not legal advice.

## Where the facts come from

- Build log of GitHub run 53244405770: options `with-mpi=enabled`, `cpu-arch`, `prefix`; summary TecIO true, CGNS true, CoolProp false, MLPCpp false, AD false, OpenBLAS false, MKL false; static libraries `libsu2hdf5`, `libcgns`, `libmetis`, `libparmetis`, `libteciompi`; installed files include `bin/FADO`.
- SU2 source at commit `12eb826f049ef7f67df974dfcb44cf36ee07c0f8`: `meson.build` (MPI adds METIS and ParMETIS with no option to leave them out), `meson_options.txt` (`enable-mpp` off), `externals/*`.
- Not read: the two archives themselves. The proven run uploaded none, so no symbol table and no `ldd` was looked at.

## ParMETIS 4.0.3: may NOT be passed on

https://github.com/KarypisLab/ParMETIS/blob/main/LICENSE (copy: `licences/ParMETIS-LICENSE.txt`):

> "The software may not be sold or redistributed without prior approval."

Also: "Other organizations are allowed to use ParMETIS only for evaluation purposes, and any further uses will require prior approval."

- The version is read from `externals/parmetis/include/parmetis.h`. SU2's copy carries no licence file; its `README` is an old e-mail about another project, which gives us nothing. The text above is upstream's today; that it is the text of 4.0.3 is supported by Debian, which ships ParMETIS as non-free under the same words (https://sources.debian.org/src/parmetis/4.0.3-7/debian/copyright/).
- This also covers ParMETIS source in our source archive.

**Ways out**

1. Ask the University of Minnesota for written approval (public binaries and source). Then put it in `parmetis-approval.txt`; the proven archives can be used if they can be rebuilt to the same hashes.
2. Build with `-Dwith-mpi=disabled -Dwith-omp=true`. METIS and ParMETIS leave the build, and Open MPI too. SU2 loses MPI: no ranks, only threads in one process; how well that scales and whether it gives the tested results was not measured. The archives must be built again, and the eight-rank smoke, the launch contract and ADR text change with it.
3. Patch `meson.build` to drop ParMETIS and keep MPI. **Not usable as it stands:** in `CPhysicalGeometry.cpp` the whole body of the colouring step is under `HAVE_PARMETIS`, so by reading the code every point would stay on rank 0. A replacement partitioner would be a change to SU2. Not tried.

There is no meson option that only removes ParMETIS.

## METIS 5.1.0: may be passed on

Apache-2.0 (https://github.com/KarypisLab/METIS/blob/master/LICENSE; Debian gives the same for 5.1.0). SU2's copy carries no licence file, so ours adds the notice and the licence text. Section 4: "You may reproduce and distribute copies of the Work or Derivative Works thereof in any medium, with or without modifications, and in Source or Object form, provided that You meet the following conditions". Conditions: give the licence, mark changed files, keep notices. Whether SU2 changed files in its copy was not compared with upstream. Its GKlib also holds GNU regex and getopt (LGPL-2.1-or-later) and a Mersenne Twister (BSD: reproduce the notice).

## TecIO: may be passed on, on Tecplot's terms

`externals/tecio/teciompisrc/tecio_license_agreement.txt`, section 3:

> "Tecplot hereby grants Licensee a nonexclusive, royalty-free, world-wide license to reproduce, ... distribute, and otherwise use TecIO alone or in any derivative version, provided, however, that Tecplot's License Agreement and Tecplot's notice of copyright ... are retained"

Asks for more than a notice: section 4 (if **we** change TecIO: tell users what changed and send Tecplot the source within 30 days), section 9 (whoever installs or uses it agrees to the agreement; the release page says so). It is not a free-software licence. Not sure: whether SU2's copy differs from Tecplot's and what section 4 would then ask of us. To leave it out: `-Denable-tecio=false` (build again); SU2 loses Tecplot binary output (ParaView and CSV outputs stay).

## CGNS and its HDF5: may be passed on

`externals/cgns/LICENSE`: "Permission is granted to anyone to use this software for any purpose, including commercial applications, and to alter it and redistribute it freely". `externals/cgns/hdf5/COPYING`: "Redistribution and use in source and binary forms, with or without modification, are permitted for any purpose" with the notice reproduced. HDF5's text names a second file for LBNL parts that SU2 does not carry: open.

## Header code compiled in

- Eigen: MPL-2.0 mostly. Section 3.2 asks that the source be available and that recipients be told; the source archive does that.
- CLI11: BSD-3-Clause, "Redistributions in binary form must reproduce the above copyright notice".
- MEL (`externals/mel/LICENSE`, LGPL-3.0), section 3: "You may convey such object code under terms of your choice, provided that ... you do both of the following: a) Give prominent notice ... b) Accompany the object code with a copy of the GNU GPL and this license document." Both are in the notices file.

## Shipped beside the programs

Nothing but the licence texts (`share/licenses`), since 2 January 2027. SU2's Python tools and FADO were there before.

## Not in the binaries

| Part | Why not | Its licence, for the record |
|---|---|---|
| Mutation++ | `enable-mpp` off | GPL and LGPL version 3 (`subprojects/Mutationpp/COPYING`, `COPYING.LESSER`) |
| CoolProp | `enable-coolprop` off | MIT: "Permission is hereby granted, free of charge" |
| MLPCpp | `enable-mlpcpp` off | MIT |
| CoDiPack, MeDiPack, OpDiLib | AD off | GPL-3.0 / LGPL-3.0 / GPL-3.0 |
| Open MPI 4.1.6 | system package, linked at run time | BSD-style: "Redistribution and use in source and binary forms, with or without modification, are permitted" |
| glibc, libstdc++, libgcc_s, zlib | system packages, linked at run time | not ours to pass on |

"Linked at run time" is read from the build set-up (no static flag), not from `ldd`. The small parts of GCC's own libraries that the compiler puts into every program fall under the GCC Runtime Library Exception 3.1: "You have permission to propagate a work of Target Code formed by combining the Runtime Library with Independent Modules" (https://github.com/gcc-mirror/gcc/blob/releases/gcc-13.3.0/COPYING.RUNTIME).

## The source archive

This part is about the older build with MPI (`pins.json`), which is not released. It holds every submodule, as ordered, also those not built. Their licence files travel inside it. `subprojects/CoolProp/externals/multicomplex` shows no licence file of its own: not sure that it may be passed on as source (`nlohmann-json` states MIT in its file headers). SU2 publishes the same tree as links, not as one archive.

## Open before anything is public

- ParMETIS (above). It also bears on the computers of users who build or run SU2 themselves: outside what we publish, not judged here.
- The proven archives were not kept by run 53244405770. They must be built again and match the pinned hashes; whether the pinned Ubuntu packages are still served was not checked.
- The list of compiled-in code comes from the build set-up and the obvious third-party folders; it was not proven complete file by file.

## CGNS and HDF5: known flaws, and why the threaded build leaves both out

Looked up 2027-01-02. The HDF5 inside SU2's CGNS is 1.12.1 (`externals/cgns/hdf5/H5public.h`). NVD lists 64 CVE
records that match that version (9 critical, 24 high, 21 medium, 10 low):
<https://services.nvd.nist.gov/rest/json/cves/2.0?virtualMatchString=cpe:2.3:a:hdfgroup:hdf5:1.12.1>.
The HDF Group's own list is <https://github.com/HDFGroup/cve_hdf5> (not read here).

- **Reading CGNS:** a CGNS file in this build is an HDF5 file (or ADF), read by this library. Many of the records
  are in its file decoding (for example CVE-2016-4330 to 4333, CVE-2025-2308, 2309, 2310), so a crafted CGNS
  mesh can reach them. Records for tools such as `gif2h5` are not linked in. The 64 were not judged one by one.
- **Our cases:** the product's SU2 case sets `MESH_FORMAT= SU2` and writes `RESTART` and CSV
  (`Su2CaseEmitter.cs`). It never reads a CGNS file.
- **Done:** one SU2 option, `-Denable-cgns=false`, takes CGNS and HDF5 out of the programs. The recipe uses it,
  and the source archive leaves out `externals/cgns`. `MESH_FORMAT= CGNS` is then not available.
- **Proven:** trial run 53317068373 built it on both processors; no CGNS or HDF5 in the five programs.

The older MPI build (`pins.json`) still holds HDF5 1.12.1. It is not released.

## The threaded variant (chosen after this review)

`release.py --variant omp` leaves ParMETIS, METIS, GKlib, TecIO, CGNS and HDF5 out of the notices. The source archive leaves out `externals/metis`, `parmetis`, `tecio`, `cgns`, `codi`, `medi`, `opdi` and all of `subprojects/CoolProp`, `Mutationpp` and `MLPCpp`, none of which these programs compile (`SOURCE-LEFT-OUT.txt` says so; `source_exclude` in `pins-omp.json`). Is the corresponding source still whole under the LGPL? By the text ("all the source code for all modules it contains", LGPL 2.1 section 6), yes: none of these is compiled into these programs, and the proof run checks the compiled files and headers for them. SU2 built with CoolProp or another left-out part would need it from its own project. Trial run 53317068373 built from this archive with the network cut and got the same bytes.

## SU2's Python tools are left out (2 January 2027)

The product starts `SU2_CFD` only, which needs no Python. SU2's Python tools held code from nine other places. For one
passage, in `data.py`, nobody could find any terms; two files held code under CC BY-SA 3.0. So neither the archives nor the source
archive holds `SU2_PY` or FADO any more. `SOURCE-LEFT-OUT.txt` and `RELEASE.md` say so and point to SU2's own release.
Also left out of the source archive, since the build reads nothing of them: SU2's test cases, unit tests, documents, IDE and
container files, `externals/autotools`, `utils` and `catch2`, and the tests, benchmarks and documents of Eigen and Meson.

SU2's `meson.build` asks for three of these parts. `build.sh` takes the three lines out of its working copy, in both builds, and stops
when one of them is not there exactly once.

### Is the source still whole under the LGPL 2.1? (for the Security lens; an agent's reading, not legal advice)

1. Section 4 lets us give out the programs with "the complete corresponding machine-readable source code" from the same place. The source archive is in the same release.
2. Section 0: that is "all the source code for all modules it contains". Every file that the compiler reads for the five programs is in it, system headers of Ubuntu aside: the trial builds from it with the network cut and compares the bytes, and `check_absent.py` refuses a compiled file or header from a left-out folder.
3. "plus any associated interface definition files": the headers of SU2, Eigen, CLI11 and MEL are in it. The interface files of the Python wrapper (`SU2_PY/pySU2/*.i`) belong to a module that these programs do not contain (`enable-pywrapper` is off).
4. "plus the scripts used to control compilation and installation of the library": SU2's Meson files and scripts, Meson, Ninja, and our `build.sh`, which configures, installs and packs, are in it. `SU2_PY/meson.build` only installs Python files, which we do not install.
5. Section 2 asks for a notice on changed files. We pass on no changed file: `meson.build` is as SU2 wrote it, and the recipe that drops the three lines says so, as do `SOURCE-LEFT-OUT.txt` and `RELEASE.md`.

## Every file of the archives and of the source archive

`components.json` names each installed file and each file or folder of the source archive. `release.py` refuses a file without a
component, a name that matches nothing, a component whose terms are empty, unknown or "not found", and a file that says it comes from
elsewhere (Stack Overflow, ActiveState, PyPI, a cookbook, "original source", "based on" a page or program, "inspired by the following")
unless a component names that file as borrowed or lists it under `cites`. A file under `cites` was read: it gives a link or a paper for a
reason or a method. The marks find what a file says about itself; code borrowed without a word is not found.

| Borrowed part that stays | Where | Terms |
|---|---|---|
| Gauss-Jacobi quadrature, John Burkardt | compiled in | LGPL, any version: his letter stands in the file |
| Matrix product after `how-to-optimize-gemm` | compiled in, `blas_structure.cpp` | SU2 states LGPL for the file. **The page it cites carries "Copyright by Prof. Robert van de Geijn" and no licence** |
| `split` in `CLI11.hpp` | compiled in | CLI11 states BSD-3 for the file; the answer it follows ([236803](https://stackoverflow.com/a/236803), Evan Teran) is CC BY-SA |
| Reduction of large angles in Eigen | compiled in | Eigen states MPL-2.0; "inspired by" an answer ([30465751](https://stackoverflow.com/a/30465751), njuffa) under CC BY-SA |
| `MyZipFile` in `meson_scripts/init.py` | source archive only, a build script | CC BY-SA 4.0: [answer 54748564](https://stackoverflow.com/a/54748564), an0o0nym |
| getopt, emhash, rapidhash in Ninja; one file of Meson | source archive only | public domain; MIT; BSD-2-Clause; all-permissive |

**Open for the Security lens:** the second row. It is in every build of SU2, so leaving it out is not possible without a change to SU2. Compared
with `src/MMult_4x4_15.c` of that page, SU2's file shares three one-line macros, two block sizes and the way of splitting the product into
blocks, and none of the packing or vector code ([note](licences/gemm-origin.txt)).

The licences of the answers are the `content_license` in the Stack Exchange API, read on 2 January 2027. `THIRD-PARTY-LICENSES.txt` names
author, work, licence and changes, as CC BY-SA asks. We change none of these files, so nothing of ours falls under it.
