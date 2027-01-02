#!/usr/bin/env python3
"""The NACA0012 case of ../su2-build/smoke.sh with 1, 2, 4 and 8 threads. Usage:

  python3 smoke.py WORKDIR

It writes WORKDIR/smoke.json: lift at iteration 20, wall seconds, processor seconds, peak memory and peak thread
count of each run. Exit 1 when a run fails, shows another number of threads than asked or leaves the tolerance.
"""

import hashlib
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys
import tarfile
import tempfile
import time

CONFIG_SHA = "32082811641ce65ef7d359061c84d24de915810f516e258fc657535481953a44"
MESH_SHA = "9094b51c2628d3bb4c865d774b2308dbb59a213ad19c007cfcd7d57e7aaeebeb"
PROVEN_MPI_LIFT = 0.2997009949  # run 53244405770, 8 ranks, both processors
UPSTREAM_LIFT = 0.307738  # SU2's regression, 2 ranks
TOLERANCE = 0.01  # the tolerance of ../su2-build/smoke.sh
THREADS = (1, 2, 4, 8)


def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def case_config(original):
    kept = [line for line in original.splitlines() if not re.match(r"\s*(ITER|WRT_PERFORMANCE|HISTORY_OUTPUT)\s*=", line)]
    return "\n".join(kept) + "\n\nITER= 21\nWRT_PERFORMANCE= YES\nHISTORY_OUTPUT= (INNER_ITER, LIFT)\n"


def last_lift(history):
    """CL of the last row. The rows must be Inner_Iter 0..20 and every CL finite."""
    rows = [[cell.strip(' "\r') for cell in line.split(",")] for line in history.splitlines() if line.strip()]
    iteration, lift = rows[0].index("Inner_Iter"), rows[0].index("CL")
    if [int(row[iteration]) for row in rows[1:]] != list(range(21)):
        raise ValueError("history is not Inner_Iter 0..20")
    values = [float(row[lift]) for row in rows[1:]]
    if not all(map(math.isfinite, values)):
        raise ValueError("a CL is not finite")
    return values[-1]


def solve(binary, case, home, threads):
    """One run with its own wall time, processor time, peak memory and peak thread count."""
    env = {"HOME": str(home), "PATH": "/usr/bin:/bin", "LC_ALL": "C", "TZ": "UTC"}
    log = case / "solver.log"
    with open(log, "wb") as out:
        start = time.monotonic()
        process = subprocess.Popen([str(binary), "-t", str(threads), "smoke.cfg"], cwd=case, env=env,
                                   stdout=out, stderr=subprocess.STDOUT)
        peak_threads = 0
        while True:
            pid, status, usage = os.wait4(process.pid, os.WNOHANG)
            if pid:
                break
            if time.monotonic() - start > 900:
                process.kill()
            found = re.search(r"^Threads:\s*(\d+)", Path(f"/proc/{process.pid}/status").read_text(), re.M)
            peak_threads = max(peak_threads, int(found.group(1)) if found else 0)
            time.sleep(0.02)
        seconds = time.monotonic() - start
        process.returncode = os.waitstatus_to_exitcode(status)
    text = log.read_text(errors="replace")
    if process.returncode != 0 or text.count("Exit Success (SU2_CFD)") != 1:
        print(text[-6000:])
        raise RuntimeError(f"{threads} threads: exit {process.returncode}")
    print(text[-2500:])
    lift = last_lift((case / "history.csv").read_text())
    return {"threads": threads, "lift": lift, "difference_to_proven_mpi": round(lift - PROVEN_MPI_LIFT, 10),
            "difference_to_upstream": round(lift - UPSTREAM_LIFT, 10),
            "within_tolerance": abs(lift - PROVEN_MPI_LIFT) <= TOLERANCE,
            "wall_seconds": round(seconds, 2), "processor_seconds": round(usage.ru_utime + usage.ru_stime, 2),
            "peak_memory_kib": usage.ru_maxrss, "peak_threads": peak_threads}


def main(work):
    if os.geteuid() == 0:
        raise SystemExit("FAIL: run as an ordinary user")
    work = Path(work)
    record = json.loads((work / "build.json").read_text())
    archive = work / record["archive"]
    config = work / "source/TestCases/euler/naca0012/inv_NACA0012_Roe.cfg"
    mesh = work / "testcases/euler/naca0012/mesh_NACA0012_inv.su2"
    for path, digest in ((archive, record["archive_sha256"]), (config, CONFIG_SHA), (mesh, MESH_SHA)):
        if sha256(path) != digest:
            raise SystemExit(f"FAIL: SHA-256 differs: {path.name}")
    runs = []
    with tempfile.TemporaryDirectory(dir=work) as scratch:
        scratch = Path(scratch)
        with tarfile.open(archive) as tar:
            tar.extractall(scratch / "install", filter="data")
        binary = scratch / "install/opt/cfdw/su2-8.5.0/bin/SU2_CFD"
        if sha256(binary) != record["su2_cfd_sha256"]:
            raise SystemExit("FAIL: SHA-256 differs: SU2_CFD")
        for threads in THREADS:
            case, home = scratch / f"case-{threads}", scratch / f"home-{threads}"
            case.mkdir()
            home.mkdir(mode=0o700)
            (case / "smoke.cfg").write_text(case_config(config.read_text()))
            (case / mesh.name).write_bytes(mesh.read_bytes())
            runs.append(solve(binary, case, home, threads))
            print("RUN:", json.dumps(runs[-1]))
    result = {"processor": record["processor"], "processors_of_machine": os.cpu_count(),
              "proven_mpi_lift": PROVEN_MPI_LIFT, "upstream_lift": UPSTREAM_LIFT, "tolerance": TOLERANCE,
              "archive_sha256": record["archive_sha256"], "runs": runs}
    (work / "smoke.json").write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps(result, indent=2))
    bad = [r["threads"] for r in runs if not r["within_tolerance"] or r["peak_threads"] != r["threads"]]
    if bad:
        raise SystemExit(f"FAIL: outside the tolerance or another number of threads at {bad}")


if __name__ == "__main__":
    main(sys.argv[1])
