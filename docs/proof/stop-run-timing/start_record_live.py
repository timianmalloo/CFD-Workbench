#!/usr/bin/env python3
"""The start record and the start gate against a live solver (FR-197, FR-212). One wing that loses its program, then one 2D section.

Usage, from the repo root (Windows, the qualified WSL2 distro), with the Release build of src/CfdWorkbench.Cli:
  py -3.15 docs/proof/stop-run-timing/start_record_live.py <new work folder>

It takes SOLVER-BUSY in the lock folder (CFDW_LOCKS, default .tmp-cfd). A program is ended by its process id, a solver by its run key, and at
the end no process of either run may live. Every observation is one JSON line, on the screen and in <work folder>/observed.jsonl.
"""
import datetime
import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
CLI = REPO / "src" / "CfdWorkbench.Cli" / "bin" / "Release" / "net10.0" / "CfdWorkbench.Cli.exe"
LOCKS = Path(os.environ.get("CFDW_LOCKS", REPO / ".tmp-cfd"))
WORK = Path(sys.argv[1]).resolve()
ROOT = WORK / "runs-root"
BEGAN = time.monotonic()


def say(what, **seen):
    line = json.dumps({"at_s": round(time.monotonic() - BEGAN, 1), "what": what, **seen}, ensure_ascii=False)
    print(line, flush=True)
    with open(WORK / "observed.jsonl", "a", encoding="utf-8") as f:
        f.write(line + "\n")


def distro_call(distro, *argv, limit=90):
    done = subprocess.run(["wsl.exe", "-d", distro, "-u", "root", "-e", *argv], capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=limit)
    return done.returncode, done.stdout


def holding(distro, key):
    """The processes whose command line holds the run key, each cut to its program."""
    _, text = distro_call(distro, "/usr/bin/ps", "-ww", "-eo", "pid,args")
    return [re.sub(r"\s+", " ", row.strip())[:60] for row in text.splitlines() if key in row]


def cli(*args, limit=900):
    began = time.monotonic()
    done = subprocess.run([str(CLI), "cfd-run", *args, "--json"], capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=limit)
    try:
        answer = json.loads(done.stdout)
    except ValueError:
        answer = {"text": done.stdout[-600:]}
    return done.returncode, answer, round(time.monotonic() - began, 2)


def read(path):
    return path.read_text(encoding="utf-8", errors="replace") if path.exists() else ""


def last_iteration(case):
    """The last force row the solver itself wrote: its own count, not what its program saw."""
    rows = [r for r in read(case / "postProcessing" / "forceCoeffs" / "0" / "coefficient.dat").splitlines() if r.strip() and not r.startswith("#")]
    return int(float(rows[-1].split()[0])) if rows else 0


def events(case):
    return [json.loads(line)["event"] for line in read(case / "cfdw-run-log.jsonl").splitlines() if line.strip()]


def wing(distro):
    out = open(WORK / "wing.out", "w", encoding="utf-8")
    program = subprocess.Popen([str(CLI), "cfd-run", "run", "example", "--out", str(WORK / "wing.cfdw.json"), "--runs", str(ROOT), "--distro", distro, "--max-iterations", "200", "--json"],
                               stdout=out, stderr=subprocess.STDOUT)
    say("the wing started", program=program.pid)
    case, key = None, None
    try:
        counted = []
        while True:
            time.sleep(5)
            if program.poll() is not None:
                sys.exit(f"the program ended by itself with {program.returncode}: {read(WORK / 'wing.out')[-900:]}")
            if time.monotonic() - BEGAN > 2400:
                sys.exit("no fifth iteration in 40 minutes")
            if case is None:
                found = list(ROOT.glob("runs/*/cfdw-run-log.jsonl"))
                if not found:
                    continue
                case, key = found[0].parent, found[0].parent.name
                say("the start line is on the disk", events=events(case), solverLogThere=(case / "log.mpirun").exists())
            iteration = last_iteration(case)
            if iteration >= 1 and len(counted) < 3:
                code, text = distro_call(distro, "/usr/bin/pgrep", "-c", "orted")
                counted.append(text.strip())
                say("orted during the solve", iteration=iteration, count=text.strip(), exit=code)
            if iteration >= 5:
                break
        run_id = json.loads(read(case / "cfdw-run-log.jsonl").splitlines()[0])["runId"]
        say("before the kill", holders=len(holding(distro, key)), events=events(case))
        program.kill()
        program.wait()
        killed = time.monotonic()
        say("the program was killed", iteration=last_iteration(case), logTail=read(case / "log.mpirun").splitlines()[-1:],
            logIterations=re.findall(r"^Time = (\d+)", read(case / "log.mpirun"), re.M)[-1:])
        time.sleep(3)
        alive = holding(distro, key)
        say("three seconds later", holders=len(alive), first=alive[:3])
        code, listed, took = cli("interrupted", "--runs", str(ROOT))
        say("cfd-run interrupted", exit=code, seconds=took, runs=[{k: r[k] for k in ("state", "liveProcesses", "unconfirmedStep", "text")} for r in listed.get("runs", [])])
        code, second, took = section(distro)
        say("a second start beside it", exit=code, seconds=took, state=second.get("state"), last=second.get("lastEvent"), text=second.get("text"))
        code, answer, took = cli("interrupted", "--runs", str(ROOT), "--close", run_id)
        say("--close beside it", exit=code, seconds=took, reason=answer.get("reason"), act=answer.get("act"))
        time.sleep(max(0, 45 - (time.monotonic() - killed)))
        say("45 seconds after the kill", holders=len(holding(distro, key)), iteration=last_iteration(case),
            logIterations=re.findall(r"^Time = (\d+)", read(case / "log.mpirun"), re.M)[-1:], events=events(case))
    finally:
        if program.poll() is None:
            program.kill()
        if key:
            end_solver(distro, key)
    # The distro is stopped with nothing of a run in it, so the next look finds it cold.
    subprocess.run(["wsl.exe", "--terminate", distro], capture_output=True, check=True)
    for state in ("cold", "warm"):
        code, listed, took = cli("interrupted", "--runs", str(ROOT))
        say(f"cfd-run interrupted, a {state} distro", exit=code, seconds=took, runs=[{k: r[k] for k in ("state", "liveProcesses", "text")} for r in listed.get("runs", [])])
    code, answer, took = cli("interrupted", "--runs", str(ROOT), "--close", run_id)
    say("--close once no process lives", exit=code, seconds=took, act=answer.get("act"), reason=answer.get("reason"), events=events(case))
    return key


def end_solver(distro, key):
    sent = []
    for signal in ("TERM", "KILL"):
        if not holding(distro, key):
            break
        sent.append(signal)
        distro_call(distro, "/usr/bin/pkill", "-" + signal, "-f", "--", key)
        for _ in range(10):
            time.sleep(1)
            if not holding(distro, key):
                break
    say("no process holds the run key", signalsNeeded=sent, holders=len(holding(distro, key)))


def section(distro):
    return cli("run", "example", "--section", "root", "--out", str(WORK / "section.cfdw.json"), "--runs", str(ROOT), "--distro", distro, "--max-iterations", "600")


def main():
    if WORK.exists():
        sys.exit("name a new work folder")
    WORK.mkdir(parents=True)
    names = subprocess.run(["wsl.exe", "-l", "-q"], capture_output=True).stdout.decode("utf-16-le", "replace").split()
    distro = next(d for d in ("cfdw-openfoam2512", "cfdw-openfoam2512-arm64") if d in names)
    with open(LOCKS / "SOLVER-BUSY", "x", encoding="utf-8") as f:
        f.write(f"{os.environ.get('AGENT_SESSION', 'start-record-live')} {datetime.datetime.now(datetime.UTC):%FT%TZ}\n")
    keys = []
    try:
        keys.append(wing(distro))
        code, run, took = section(distro)
        keys.append(run.get("runKey"))
        case = ROOT / "runs" / str(run.get("runKey"))
        say("the section, once the wing is closed", exit=code, seconds=took, state=run.get("state"), last=run.get("lastEvent"), events=events(case), logEnds="\nEnd\n" in read(case / "log.simpleFoam"))
        code, listed, took = cli("interrupted", "--runs", str(ROOT))
        say("nothing is interrupted at the end", exit=code, runs=listed.get("runs"))
    finally:
        say("no process of either run lives", holders=[holding(distro, k) for k in keys if k])
        (LOCKS / "SOLVER-BUSY").unlink()


if __name__ == "__main__":
    main()
