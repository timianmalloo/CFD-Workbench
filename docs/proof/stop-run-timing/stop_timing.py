#!/usr/bin/env python3
"""Stop timing (Ruling 383, G-01): one live run at a time, under the solver lease, and the figures read from it.

Usage, from the repo root (Windows, the qualified WSL2 distro):
  py -3.15 docs/proof/stop-run-timing/stop_timing.py build
  py -3.15 docs/proof/stop-run-timing/stop_timing.py run <name> <wing|section> <iterations> <none|early|launch|between|write> --running <n>
  py -3.15 docs/proof/stop-run-timing/stop_timing.py read <name>
  py -3.15 docs/proof/stop-run-timing/stop_timing.py excerpt <name> <out file>

`run` takes SOLVER-BUSY in the lock folder (CFDW_LOCKS, default .tmp-cfd), then checks JOIN-HOLD, and releases the lock and waits while
the hold is there. Runs, logs and results go to .tmp-cfd/stop-timing/<name>, which git ignores.
"""
import argparse
import datetime
import hashlib
import json
import os
import re
import shutil
import statistics
import subprocess
import sys
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
WORK = REPO / ".tmp-cfd" / "stop-timing"
DRIVER = WORK / "driver" / "stop-timing.exe"
LOCKS = Path(os.environ.get("CFDW_LOCKS", REPO / ".tmp-cfd"))
TIMES = re.compile(r"^ExecutionTime = ([\d.]+) s\s+ClockTime = (\d+) s", re.M)


def wait_for_hold():
    while (LOCKS / "JOIN-HOLD").exists():
        time.sleep(60)


class Lease:
    def __enter__(self):
        path = LOCKS / "SOLVER-BUSY"
        while True:
            try:
                with open(path, "x", encoding="utf-8") as f:
                    f.write(f"{os.environ.get('AGENT_SESSION', 'stop-timing')} {datetime.datetime.now(datetime.UTC):%FT%TZ}\n")
            except FileExistsError:
                time.sleep(20)
                continue
            if not (LOCKS / "JOIN-HOLD").exists():
                return self
            path.unlink()
            wait_for_hold()

    def __exit__(self, *_):
        (LOCKS / "SOLVER-BUSY").unlink()


def distro_text(distro, *argv):
    return subprocess.run(["wsl.exe", "-d", distro, "-u", "root", "-e", *argv], capture_output=True, text=True, encoding="utf-8", check=True).stdout


def fingerprint(distro):
    rows = sorted(distro_text(distro, "/usr/bin/dpkg-query", "-W").splitlines())
    history = distro_text(distro, "/bin/sh", "-c", "grep -h '^Start-Date' /var/log/apt/history.log | tail -1").strip()
    return {"at": f"{datetime.datetime.now(datetime.UTC):%FT%TZ}", "sha256": hashlib.sha256(("\n".join(rows) + "\n").encode()).hexdigest(),
            "packages": len(rows), "lastAptAction": history or "none in the current apt history"}


def time_directories(case):
    """Per folder that holds solution times: is the newest time complete against the one before it?"""
    folders = sorted(case.glob("processor*")) or [case]
    result = []
    for folder in folders:
        times = sorted((d for d in folder.iterdir() if d.is_dir() and re.fullmatch(r"\d+", d.name)), key=lambda d: int(d.name))
        if len(times) < 2 or times[-1].name == "0":
            result.append({"folder": folder.name, "newest": times[-1].name if times else None, "complete": None})
            continue
        newest, before = times[-1], times[-2]
        names = {str(p.relative_to(newest)) for p in newest.rglob("*") if p.is_file()}
        # The first write has only the initial fields before it: every one of them must be there again.
        wanted = {str(p.relative_to(before)) for p in before.rglob("*") if p.is_file()} - {"cellDeterminant"}
        missing = sorted(wanted - names)
        cut = sorted(n for n in names if "// ***" not in (newest / n).read_bytes()[-200:].decode("ascii", "replace"))
        result.append({"folder": folder.name, "newest": newest.name, "before": before.name, "complete": not missing and not cut, "missing": missing, "cut": cut})
    return result


def run(name, kind, iterations, stop, running):
    out = WORK / name
    if out.exists():
        sys.exit(f"{out} exists; every run takes a fresh name")
    out.mkdir(parents=True)
    with Lease():
        gate = subprocess.run([sys.executable, str(REPO / "tools" / "dispatch-gate.py"), "--running", str(running)], capture_output=True, text=True).stdout.strip()
        print("dispatch gate:", gate, flush=True)
        listed = subprocess.run(["wsl.exe", "-l", "-q"], capture_output=True).stdout.decode("utf-16-le", "replace").split()
        distro = next(d for d in ("cfdw-openfoam2512", "cfdw-openfoam2512-arm64") if d in listed)
        start = fingerprint(distro)
        began = f"{datetime.datetime.now(datetime.UTC):%FT%TZ}"
        done = subprocess.run([str(DRIVER), kind, str(iterations), str(out / "root"), stop], capture_output=True, text=True, encoding="utf-8")
        end = fingerprint(distro)
    if done.returncode:
        sys.exit(f"driver exit {done.returncode}: {done.stderr[-2000:]}")
    result = json.loads(done.stdout.strip().splitlines()[-1])
    case = Path(result["caseDirectory"])
    result |= {"gate": gate, "began": began, "finished": end["at"], "packagesStart": start, "packagesEnd": end, "times": time_directories(case)}
    (out / "result.json").write_text(json.dumps(result, indent=1), encoding="utf-8")
    for log in case.glob("log.*"):
        shutil.copy(log, out / log.name)
    shutil.rmtree(out / "root")
    read(name)


def spread(values):
    ordered = sorted(values)
    return {"n": len(ordered), "median": statistics.median(ordered), "p95": ordered[max(0, -(-len(ordered) * 95 // 100) - 1)],
            "max": ordered[-1], "mean": round(statistics.fmean(ordered), 4)}


def read(name):
    out = WORK / name
    r = json.loads((out / "result.json").read_text(encoding="utf-8"))
    show = {k: r[k] for k in ("kind", "stop", "state", "reason", "cells", "ranks", "maxIterations", "writeInterval", "gate", "began", "finished", "meshBanner", "holders")}
    show["packages"] = {"start": r["packagesStart"], "end": r["packagesEnd"], "same": r["packagesStart"]["sha256"] == r["packagesEnd"]["sha256"]}
    log = next((out / n for n in ("log.mpirun", "log.simpleFoam") if (out / n).exists()), None)
    if log:
        steps = [(float(e), int(c)) for e, c in TIMES.findall(log.read_text(encoding="utf-8", errors="replace"))]
        show["iterationsInLog"] = len(steps)
        if len(steps) > 70 and r["stop"] == "none":
            every = r["writeInterval"]
            clock = {i + 1: steps[i][1] - steps[i - 1][1] for i in range(1, len(steps))}
            cpu = {i + 1: round(steps[i][0] - steps[i - 1][0], 3) for i in range(1, len(steps))}
            span = range(21, len(steps) + 1)
            plain = [i for i in span if i % every and i % every != 1]
            show["span"] = {"first": 21, "last": len(steps), "writeIterationsInside": [i for i in span if i % every == 0]}
            show["clockSteps_s"] = spread([clock[i] for i in span])
            show["clockSteps_withoutWrites_s"] = spread([clock[i] for i in plain])
            show["clockMean_s"] = {"mean": round((steps[-1][1] - steps[19][1]) / len(span), 4), "error": round(1 / len(span), 4)}
            show["processorSteps_s"] = spread([cpu[i] for i in span])
            median = show["clockSteps_withoutWrites_s"]["median"]
            show["writes"] = [{"iteration": i, "clockStep_s": clock[i], "nextClockStep_s": clock.get(i + 1),
                               "lessMedian_s": clock[i] - median, "withNextLessMedians_s": clock[i] + clock[i + 1] - 2 * median if i + 1 in clock else None}
                              for i in span if i % every == 0]
    if r["requestedMs"] is not None:
        t0 = r["requestedMs"]
        after = [c for c in r["calls"] if c["StartMs"] >= t0 or "pkill" in c["Command"]]
        term = next((c for c in after if "pkill -TERM" in c["Command"]), None)
        scans = [c for c in after if "/usr/bin/ps " in c["Command"]]
        show["stopTimes_ms"] = {"requestToTermSent": round(term["StartMs"] - t0) if term else None,
                                "requestToTermReturned": round(term["EndMs"] - t0) if term else None,
                                "requestToCleanScan": round(scans[-1]["EndMs"] - t0) if scans and r["cancel"]["Clean"] else None,
                                "requestToOutcome": round(r["endedMs"] - t0),
                                "killNeeded": any("pkill -KILL" in c["Command"] for c in after), "scans": len(scans)}
        show["cancel"], show["recordedCancelMs"] = r["cancel"], round(r["recordedCancelMs"] or 0) or None
        show["lastIterationSeen"], show["filesInFirstWriteAtRequest"] = r["lastIterationSeen"], r["filesInFirstWriteAtRequest"]
        show["commandsAfterRequest"] = [{"at": round(c["StartMs"] - t0), "end": round(c["EndMs"] - t0) if c["EndMs"] else None, "exit": c["ExitCode"],
                                         "command": c["Command"][:260]} for c in after]
        show["times"] = r["times"]
    print(json.dumps(show, indent=1))


def excerpt(name, target):
    """Head and tail of the solver log with the lines that name the host, the folders and the clock removed."""
    out = WORK / name
    log = next(out / n for n in ("log.mpirun", "log.simpleFoam") if (out / n).exists())
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
    first = next(i for i, l in enumerate(lines) if l.startswith("Time = "))
    third = [i for i, l in enumerate(lines) if l.startswith("Time = ")]
    head, tail = lines[:third[2]], lines[third[-2]:]
    skipping, kept = False, []
    for i, line in enumerate(head):
        if i < first and (re.match(r"^(Host|PID|Case|Exec|Date|Time|Hosts|Roots|I/O|Arch)\s*:", line) or "/mnt/" in line):
            skipping = line.rstrip().endswith(":") or line.startswith("Hosts")
            continue
        if skipping:
            skipping = not line.startswith(")")
            continue
        kept.append(line)
    Path(target).write_text("\n".join([*kept, f"... ({len(lines)} lines in all; iterations 3 to {len(third) - 2} left out) ...", *[l for l in tail if "/mnt/" not in l]]) + "\n",
                            encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest="do", required=True)
    sub.add_parser("build")
    p = sub.add_parser("run")
    p.add_argument("name"), p.add_argument("kind"), p.add_argument("iterations", type=int), p.add_argument("stop"), p.add_argument("--running", type=int, required=True)
    sub.add_parser("read").add_argument("name")
    p = sub.add_parser("excerpt")
    p.add_argument("name"), p.add_argument("target")
    a = parser.parse_args()
    if a.do == "build":
        wait_for_hold()
        sys.exit(subprocess.run(["dotnet", "build", str(Path(__file__).with_name("stop-timing.cs")), "-c", "Release", "-nologo", "-v", "q", "-o", str(DRIVER.parent)]).returncode)
    if a.do == "run":
        run(a.name, a.kind, a.iterations, a.stop, a.running)
    elif a.do == "read":
        read(a.name)
    else:
        excerpt(a.name, a.target)


if __name__ == "__main__":
    main()
