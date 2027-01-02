#!/usr/bin/env python3
"""Proof that MPI, METIS, ParMETIS, TecIO, CGNS and HDF5 are not in the programs. Usage: python3 check_absent.py WORKDIR

WORKDIR is that of build.sh. Reads the programs (ldd, symbol table), the link lines of link.log, the libraries
in the build folder and the files the compiler read. Exit 1 on any finding, and when a check saw nothing to read.
"""

import json
from pathlib import Path
import re
import subprocess
import sys

PROGRAMS = ("SU2_CFD", "SU2_DEF", "SU2_DOT", "SU2_GEO", "SU2_SOL")
PINS = Path(__file__).resolve().parents[3] / "tools/su2-release/pins-omp.json"
NOT_BUILT = tuple(f"{x}/" for x in [*json.loads(PINS.read_text())["source_exclude"], "subprojects"])
LIBRARY = re.compile(r"lib(mpi\w*|open-pal|open-rte|pmix|metis|parmetis|tecio\w*|cgns|\w*hdf5)\.(so|a)", re.I)
SYMBOL = re.compile(r"^(P?MPI_|ompi_|opal_|METIS_|ParMETIS_|libmetis__|libparmetis__|cg_open|cg_close|H5Fopen|H5open|tecini|TECINI|tecFile|tecZone)")


def bad_symbols(nm_output):
    """Names of the C interfaces only: SU2's own wrapper classes carry MPI in their C++ names."""
    names = [line.split()[-1].split("@")[0] for line in nm_output.splitlines() if line.split()]
    if "main" not in names:
        return ["no symbol table: 'main' is not listed"]
    return sorted({n for n in names if SYMBOL.match(n)})


def bad_libraries(ldd_output):
    if "libgomp" not in ldd_output:
        return ["ldd does not show libgomp, so OpenMP is not in this program or ldd read nothing"]
    return [line.strip() for line in ldd_output.splitlines() if LIBRARY.search(line)]


def bad_links(log):
    """The compiler calls that write a program."""
    links = [line for line in log.splitlines() if re.search(r" -o SU2_\w+/src/SU2_\w+ ", line + " ")]
    if len(links) < len(PROGRAMS):
        return links, [f"only {len(links)} link lines in link.log"]
    return links, [m.group(0) for line in links for m in [LIBRARY.search(line), re.search(r" -lmpi\S*", line)] if m]


def bad_paths(text):
    return sorted({part for part in NOT_BUILT if f"source/{part}" in text})


def run(*args):
    return subprocess.run(args, capture_output=True, text=True, check=True).stdout


def main(work):
    work = Path(work)
    findings = []
    for name in PROGRAMS:
        binary = work / "stage/opt/cfdw/su2-8.5.0/bin" / name
        libraries = run("ldd", str(binary))
        symbols = run("nm", str(binary))
        print(f"== {name}: ldd\n{libraries}== {name}: {len(symbols.splitlines())} symbols")
        findings += [f"{name}: {x}" for x in bad_libraries(libraries) + bad_symbols(symbols)]
    links, found = bad_links((work / "link.log").read_text(errors="replace"))
    print("== link lines", *links, sep="\n")
    findings += found
    findings += [f"library built: {p.name}" for p in (work / "build").rglob("*.a") if LIBRARY.search(p.name)]
    compiled = json.dumps(json.loads(run(str(work / "source/ninja"), "-C", str(work / "build"), "-t", "compdb")))
    headers = run(str(work / "source/ninja"), "-C", str(work / "build"), "-t", "deps")
    if "SU2_CFD" not in compiled or not headers.strip():
        findings.append("the compile list or the header list is empty")
    findings += [f"compiled from a part left out of the source archive: {p}" for p in bad_paths(compiled + headers)]
    for item in findings:
        print("FOUND:", item)
    if not findings:
        print("ABSENT: no MPI, METIS, ParMETIS, TecIO, CGNS or HDF5 in", ", ".join(PROGRAMS))
    return 1 if findings else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
