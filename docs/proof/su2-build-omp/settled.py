#!/usr/bin/env python3
"""Is the settled lift of the NACA0012 smoke case the same for 1, 2, 4 and 8 threads and eight MPI ranks? Usage:

  python3 settled.py WORKDIR [MPI_WORKDIR] [--steps N]

WORKDIR is a work folder of build.sh, MPI_WORKDIR one of ../su2-build/build.sh. The rule is in README.md ("The settled
comparison"). The settings are chosen with one thread: the first of SETTINGS that settles is used for every run.
Every run ends by its number of steps, never by a clock, and its history is printed also when it did not settle.
Every run must prove what ran: SU2's own line "Cores:" (the size of its MPI world) and, without MPI, the highest
number of threads seen in /proc. Eight separate copies of a program without MPI each say "Cores: 1" and are refused.
Writes WORKDIR/settled.json. Exit 1 when no setting settles, a run does not settle, or the lifts are too far apart.
"""

import argparse
import csv
import json
import math
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

from smoke import CONFIG_SHA, MESH_SHA, sha256

PROGRAM = "stage/opt/cfdw/su2-8.5.0/bin/SU2_CFD"
THREADS, RANKS = (1, 2, 4, 8), 8
RESIDUAL, WINDOW, BAND, LIMIT = -8, 1000, 1e-7, 1e-5
SETTINGS = (
    ("as SU2 ships it", {}),
    ("no multigrid", {"MGLEVEL": "0"}),
    ("no multigrid, CFL 10", {"MGLEVEL": "0", "CFL_NUMBER": "10"}),
    ("limiter coefficient 0.05", {"VENKAT_LIMITER_COEFF": "0.05"}),
    ("no limiter", {"SLOPE_LIMITER_FLOW": "NONE"}),
)


def case_config(original, steps, settings):
    """The case with these settings. The residual that ends a run early is out of reach on purpose."""
    wanted = {"ITER": str(steps), "CONV_FIELD": "RMS_DENSITY", "CONV_RESIDUAL_MINVAL": "-30", "OUTPUT_FILES": "(RESTART)",
              "HISTORY_OUTPUT": "(INNER_ITER, RMS_RES, AERO_COEFF)", "OUTPUT_PRECISION": "12",
              "WRT_PERFORMANCE": "YES", **settings}
    kept = [line for line in original.splitlines()
            if not any(re.match(rf"\s*{name}\s*=", line) for name in wanted)]
    return "\n".join(kept) + "\n\n" + "".join(f"{name}= {value}\n" for name, value in wanted.items())


def read_history(text):
    """[(step, density residual, CL)] of a history.csv."""
    rows = csv.reader(text.splitlines())
    names = [cell.strip(' "') for cell in next(rows)]
    at = [names.index(name) for name in ("Inner_Iter", "rms[Rho]", "CL")]
    cells = [[row[i].strip(' "') for i in at] for row in rows if row]
    return [(int(step), float(residual), float(lift)) for step, residual, lift in cells]


def judge(history, steps):
    """The last WINDOW steps of a run against the rule."""
    last = history[-WINDOW:]
    lifts, residuals = [row[2] for row in last], [row[1] for row in last]
    finite = all(map(math.isfinite, lifts + residuals))
    band = max(lifts) - min(lifts) if finite else math.inf
    return {"steps": len(history), "lift": lifts[-1], "band": band, "highest_residual": max(residuals),
            "settled": finite and len(history) == steps >= WINDOW and max(residuals) <= RESIDUAL and band <= BAND}


def show(history):
    marks = {0, 10, 20, 50, 100, 200, 300, 500, 700, len(history) - 1} | set(range(1000, len(history), 1000))
    for step, residual, lift in (history[i] for i in sorted(marks) if i < len(history)):
        print(f"  step {step:>6}  residual {residual:9.4f}  lift {lift:.10f}")


def spread(runs):
    lifts = [run["lift"] for run in runs]
    return max(lifts) - min(lifts)


def run_watched(command, case, env):
    """(exit status, output, errors, highest number of threads seen in the started process)"""
    with open(case / "out.log", "w+") as out, open(case / "err.log", "w+") as err:
        process = subprocess.Popen(command, cwd=case, env=env, stdout=out, stderr=err)
        peak = 0
        while process.poll() is None:
            try:
                found = re.search(r"^Threads:\s*(\d+)", Path(f"/proc/{process.pid}/status").read_text(), re.M)
            except OSError:
                break
            peak = max(peak, int(found.group(1)) if found else 0)
            time.sleep(0.02)
        process.wait()
        out.seek(0)
        err.seek(0)
        return process.returncode, out.read(), err.read(), peak


def ranks_of(output):
    """The size of the MPI world by SU2's own performance summary, which one program prints once."""
    found = re.findall(r"^\s*Cores:\s+(\d+)\s*\|", output, re.M)
    if len(found) != 1 or output.count("Exit Success (SU2_CFD)") != 1:
        return None
    return int(found[0])


def solve(work, program, steps, settings, label, threads=1, ranks=1):
    if ranks > 1:
        name, command = f"{label}, {ranks} MPI ranks", ["/usr/bin/mpirun", "--oversubscribe", "-n", str(ranks), str(program)]
    else:
        name, command = f"{label}, {threads} thread" + ("s" if threads > 1 else ""), [str(program), "-t", str(threads)]
    config = work / "source/TestCases/euler/naca0012/inv_NACA0012_Roe.cfg"
    mesh = work / "testcases/euler/naca0012/mesh_NACA0012_inv.su2"
    if sha256(config) != CONFIG_SHA or sha256(mesh) != MESH_SHA:
        raise SystemExit("FAIL: SHA-256 of the case differs")
    with tempfile.TemporaryDirectory(dir=work) as scratch:
        case, home = Path(scratch) / "case", Path(scratch) / "home"
        case.mkdir()
        home.mkdir(mode=0o700)
        (case / "settled.cfg").write_text(case_config(config.read_text(), steps, settings))
        (case / mesh.name).write_bytes(mesh.read_bytes())
        env = {"HOME": str(home), "PATH": "/usr/bin:/bin", "LC_ALL": "C", "TZ": "UTC"}
        if ranks > 1:
            env["OMP_NUM_THREADS"] = "1"
        start = time.monotonic()
        code, output, errors, peak = run_watched([*command, "settled.cfg"], case, env)
        seconds = round(time.monotonic() - start, 1)
        written = case / "history.csv"
        history = read_history(written.read_text()) if written.exists() else []
    seen = ranks_of(output)
    print(f"RUN: {name}; exit {code}; {seconds} s; MPI size by SU2 {seen}; threads seen {peak}", flush=True)
    show(history)
    if code != 0 or not history:
        print(output[-4000:], errors[-2000:])
        return {"run": name, "settled": False, "exit": code, "lift": math.nan, "seconds": seconds}
    if seen != ranks or (ranks == 1 and peak != threads):
        raise SystemExit(f"FAIL: {name}: SU2 says MPI size {seen}, threads seen {peak}; the run is not what its name says")
    result = {"run": name, "ranks": seen, "threads": threads, **judge(history, steps), "seconds": seconds}
    print("  " + json.dumps(result), flush=True)
    return result


def main(argv=None):
    parser = argparse.ArgumentParser()
    parser.add_argument("work", type=Path)
    parser.add_argument("mpi", type=Path, nargs="?")
    parser.add_argument("--steps", type=int, default=5000)
    args = parser.parse_args(argv)

    record = {"rule": {"residual": RESIDUAL, "window": WINDOW, "band": BAND, "limit": LIMIT}, "choice": [], "runs": []}
    for label, settings in SETTINGS:
        first = solve(args.work, args.work / PROGRAM, args.steps, settings, label)
        record["choice"].append(first)
        if first["settled"]:
            break
    else:
        raise SystemExit("FAIL: no setting settles; nothing was compared")
    print(f"CHOSEN with one thread: {label}", flush=True)
    record |= {"settings": label, "runs": [first]}
    record["runs"] += [solve(args.work, args.work / PROGRAM, args.steps, settings, label, threads=count)
                       for count in THREADS[1:]]
    if args.mpi:
        record["runs"].append(solve(args.work, args.mpi / PROGRAM, args.steps, settings, label, ranks=RANKS))
    record["spread"] = spread(record["runs"])
    (args.work / "settled.json").write_text(json.dumps(record, indent=2) + "\n")
    for run in record["runs"]:
        print(f"LIFT: {run['lift']:.10f}  settled {run['settled']}  {run['run']}")
    print(f"SPREAD: {record['spread']:.2e}; limit {LIMIT}")
    if not all(run["settled"] for run in record["runs"]):
        raise SystemExit("FAIL: a run did not settle, so the lifts prove nothing")
    if not record["spread"] <= LIMIT:
        raise SystemExit("FAIL: the settled lifts are further apart than the limit")
    print("SAME: every settled lift is within the limit")


if __name__ == "__main__":
    main(sys.argv[1:])
