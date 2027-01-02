#!/usr/bin/env python3
"""The NACA0012 case of ../su2-build/smoke.sh with 1, 2, 4 and 8 threads. Usage:

  python3 smoke.py WORKDIR
  python3 smoke.py WORKDIR --converged [--mpi MPI_WORKDIR]

--converged runs the same mesh until the density residual is -10, with 1 and 8 threads, and writes
WORKDIR/converged.json; with --mpi it runs the proven MPI build of ../su2-build on eight ranks instead and compares
it with the one-thread lift of that file. Lifts more than 1e-5 apart are a fault (the numerics lens's limit).

Without --converged it writes WORKDIR/smoke.json: lift at iteration 20, wall seconds, processor seconds, peak memory and peak thread
count of each run. Exit 1 when a run fails, starts fewer threads than asked or leaves the tolerance.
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
RESIDUAL, LIMIT = -10, 1e-5


def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def case_config(original, converge=False):
    names = "ITER|WRT_PERFORMANCE|HISTORY_OUTPUT" + ("|CONV_FIELD|CONV_RESIDUAL_MINVAL|CONV_STARTITER" if converge else "")
    kept = [line for line in original.splitlines() if not re.match(rf"\s*({names})\s*=", line)]
    wanted = ("ITER= 100000\nCONV_FIELD= RMS_DENSITY\nCONV_RESIDUAL_MINVAL= -10\nCONV_STARTITER= 10\n" if converge
              else "ITER= 21\n") + "WRT_PERFORMANCE= YES\nHISTORY_OUTPUT= (INNER_ITER, LIFT" + (", RMS_RES" if converge else "") + ")\n"
    return "\n".join(kept) + "\n\n" + wanted


def converged_lift(history):
    """(last iteration, CL, density residual) of the last row, only of a run that converged."""
    rows = [[cell.strip(' "\r') for cell in line.split(",")] for line in history.splitlines() if line.strip()]
    last = dict(zip(rows[0], rows[-1]))
    iteration, lift, residual = int(last["Inner_Iter"]), float(last["CL"]), float(last["rms[Rho]"])
    if not (math.isfinite(lift) and residual <= RESIDUAL):
        raise ValueError(f"not converged: iteration {iteration}, CL {lift}, residual {residual}")
    return iteration, lift, residual


def apart(lifts):
    return max(lifts.values()) - min(lifts.values()) > LIMIT


def run_converged(binary, command, case, home, threads=None):
    env = {"HOME": str(home), "PATH": "/usr/bin:/bin", "LC_ALL": "C", "TZ": "UTC", "OMP_NUM_THREADS": "1"}
    options = []
    if threads:
        del env["OMP_NUM_THREADS"]
        options = ["-t", str(threads)]
    done = subprocess.run([*command, str(binary), *options, "smoke.cfg"], cwd=case, env=env,
                          capture_output=True, text=True, timeout=1800)
    if done.returncode != 0 or done.stdout.count("Exit Success (SU2_CFD)") != 1:
        print(done.stdout[-6000:], done.stderr[-3000:])
        raise RuntimeError(f"{binary.name}: exit {done.returncode}")
    return converged_lift((case / "history.csv").read_text())


def converged(work, mpi):
    config = work / "source/TestCases/euler/naca0012/inv_NACA0012_Roe.cfg"
    mesh = work / "testcases/euler/naca0012/mesh_NACA0012_inv.su2"
    if sha256(config) != CONFIG_SHA or sha256(mesh) != MESH_SHA:
        raise SystemExit("FAIL: SHA-256 of the case differs")
    program = "stage/opt/cfdw/su2-8.5.0/bin/SU2_CFD"
    note = work / "converged.json"
    lifts = {"1 thread": json.loads(note.read_text())["lifts"]["1 thread"]} if mpi else {}
    if mpi:
        runs = [("MPI, 8 ranks", mpi / program, ["/usr/bin/mpirun", "--oversubscribe", "-n", "8"])]
    else:
        runs = [(f"{n} thread" + ("s" if n > 1 else ""), work / program, [], n) for n in (1, 8)]
    with tempfile.TemporaryDirectory(dir=work) as scratch:
        for index, (name, binary, command, *threads) in enumerate(runs):
            case, home = Path(scratch) / f"case-{index}", Path(scratch) / f"home-{index}"
            case.mkdir()
            home.mkdir(mode=0o700)
            (case / "smoke.cfg").write_text(case_config(config.read_text(), True))
            (case / mesh.name).write_bytes(mesh.read_bytes())
            iteration, lift, residual = run_converged(binary, command, case, home, *threads)
            lifts[name] = lift
            print("CONVERGED:", json.dumps({"run": name, "iteration": iteration, "lift": lift, "residual": residual}))
    if not mpi:
        note.write_text(json.dumps({"lifts": lifts}, indent=2) + "\n")
    spread = max(lifts.values()) - min(lifts.values())
    print(f"CONVERGED: lifts {json.dumps(lifts)}; spread {spread:.2e}; limit {LIMIT}")
    if apart(lifts):
        raise SystemExit("FAIL: converged lifts differ by more than the limit")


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
    bad = [r["threads"] for r in runs if not r["within_tolerance"] or r["peak_threads"] < r["threads"]]
    if bad:
        raise SystemExit(f"FAIL: outside the tolerance or too few threads at {bad}")


if __name__ == "__main__":
    args = sys.argv[1:]
    if args[1:2] == ["--converged"]:
        converged(Path(args[0]), Path(args[3]) if args[2:3] == ["--mpi"] else None)
    else:
        main(args[0])
