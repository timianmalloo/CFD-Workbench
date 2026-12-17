"""Conditional proof for the one sealed Workbench root section. Never reads executable commands from JSON."""
import argparse
import hashlib
import json
import math
import os
import re
import signal
import subprocess
import sys
import threading
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

from . import campaign, cases, machine, metrics, runner, windows

KEY = "e6fe402c75538b22554da129d50ace3917d3676f53d66b3608d064790a927c70"
DAT = "a2dfc739d5da025575fe4e42e1ef881b871f3cfd3b1f44ac57e3a5094cf6a7b3"
RIBBON = "ffd18cf63876329e942b2da6f16a5a2a4992a7945da3ba7aacb0e5e6ad3cf784"
STAGED = "016be3d9142cef10383ecf8e1269be0033738f6cc09b363d352843c6062b934f"
ROUTES = ("foam-cpu", "foam-petsc-cpu", "foam-gpu")
N = 75078
FLOOR = 4096
DISTRO = "cfdw-openfoam2512"
BIN = Path(__file__).parent / "RootSection/bin/Release/net10.0"
REQUIRE = metrics.require


def verify_entry(entry):
    REQUIRE(entry["runKey"] == KEY and entry["caseKind"] == "2D section case" and
            entry["state"] == "Completed" and entry["convergedLabel"], "native product entry")
    gate, section, result = entry["meshGate"], entry["section"], entry["residualSummary"]
    REQUIRE(gate["passed"] and not gate["isScreenOnly"] and entry["meshObserved"]["cells"] == N,
            "stationary mesh gate")
    REQUIRE(section["datBlake3"] == section["stagedDatBlake3"] == DAT and
            section["ribbonBlake3"] == section["stagedRibbonBlake3"] == RIBBON, "geometry identity")
    REQUIRE(result["criterionMet"] and not result["ranToIterationLimit"], "initial convergence gate")


def fits(device, route):
    return (device["freeRamMiB"] >= FLOOR and
            (route != "foam-gpu" or (device.get("gpu") or {}).get("freeVramMiB", 0) >= FLOOR))


def agrees(sample, native):
    return all(abs(sample[x] - native[x]) <= max(sample[x+"Band"], native[x+"Band"]) for x in ("cl", "cd"))


def pressure(route, trace):
    mat = {"foam-gpu": "aijcusparse", "foam-petsc-cpu": "aij"}[route]
    view = 'ksp_view "::ascii_info";' if trace else ""
    return f"""solver          petsc;
        maxIter         5000;
        petsc
        {{
            use_petsc_residual_norm false;
            options
            {{
                ksp_type cg; ksp_error_if_not_converged true; mat_type {mat};
                pc_type gamg; pc_gamg_type agg; pc_gamg_agg_nsmooths "1";
                pc_gamg_reuse_interpolation true;
                mg_levels_ksp_type chebyshev; mg_levels_ksp_max_it "2";
                mg_levels_pc_type jacobi; mg_coarse_ksp_type preonly; mg_coarse_pc_type lu;
                {view}
            }}
            caching {{ matrix always; preconditioner auto; }}
        }}"""


def linear_checks(log, route, steps):
    log = log.replace("trapFpe: Floating point exception trapping enabled (FOAM_SIGFPE).", "")
    REQUIRE(not re.search(r"PETSC ERROR|FOAM FATAL|DIVERGED|floating point exception", log, re.I),
            "solver failure")
    blocks = re.split(r"^Time = (\d+)$", log, flags=re.M)
    REQUIRE(blocks[1::2] == [str(i + 1) for i in range(steps)], "out-of-order steps")
    count_max = 0
    for block in blocks[2::2]:
        solves = re.findall(r"^(\S+):\s+Solving for (\w+), Initial residual = (\S+), Final residual = (\S+), "
                            r"No Iterations (\d+)\s*$", block, re.M)
        REQUIRE(sorted(row[1] for row in solves) == ["Ux", "Uz", "nuTilda", "p", "p", "p"],
                "missing or shifted corrections")
        for solver, field, initial, final, count in solves:
            a, b = float(initial), float(final)
            expected = "GAMG" if route == "foam-cpu" else "PETSc-cg"
            REQUIRE(solver == (expected if field == "p" else "smoothSolver"), "wrong solver arm")
            relative = .01 if field == "p" else .1
            # Eight-digit log precision. Allow only the last printed digit to straddle the threshold.
            REQUIRE(math.isfinite(a) and a >= 0 and 0 <= b <= max(1e-7, relative * a) * 1.0000001
                    and int(count) < (5000 if solver == "PETSc-cg" else 1000), "linear solve failed")
            if field == "p":
                count_max = max(count_max, int(count))
    return count_max


def check_history(times, forces, residuals, log):
    """v2512 runTimeControl can write both tables again when it stops. Never edit the raw data."""
    REQUIRE(len(forces) == len(residuals) and len(forces) in (len(times), len(times) + 1),
            "history length")
    repeated = len(forces) > len(times)
    if repeated:
        terminal = re.split(r"^Time = \d+$", log, flags=re.M)[-1]
        # The End record closes OpenFOAM. PETSc finalization and GNU time can follow that line.
        REQUIRE(re.search(r"^\s*Stopping calculation\s+Writing fields.*?^End$", terminal, re.S | re.M),
                "missing final write")
    for rows in (forces, residuals):
        REQUIRE([int(r["Time"]) for r in rows[:len(times)]] == times, "unaligned history")
        if repeated:
            REQUIRE(rows[-1] == rows[-2], "conflicting last record")
    return repeated


def fingerprint(case):
    # Bound to the verified emitter, app HOME, .dat, ribbon, initial fields and every polyMesh input.
    digest = hashlib.sha256()
    for path in sorted(case.rglob("*"), key=lambda x: x.relative_to(case).as_posix()):
        REQUIRE(not path.is_symlink(), "case link")
        if path.is_file() and path.name not in {"log.blockMesh", "log.checkMesh"}:
            digest.update(path.relative_to(case).as_posix().encode() + b"\0")
            digest.update(hashlib.sha256(path.read_bytes()).digest())
    return digest.hexdigest()


def guest(route, phase, token):
    REQUIRE(os.environ.get("WSL_DISTRO_NAME") == DISTRO and re.fullmatch("[a-f0-9]{32}", token)
            and route in ROUTES and phase in {"trace", "full"}, "invalid section request")
    root = Path.cwd() / ".tmp-cfd" / ("section-" + token) / "runs" / KEY
    REQUIRE(root.resolve() == root and fingerprint(root) == STAGED, "unexpected section inputs")
    REQUIRE(not runner.active_solvers(), "guest in use")
    trace = phase == "trace"
    config, control = root / "system/fvSolution", root / "system/controlDict"
    if route != "foam-cpu":
        old = "solver          GAMG;\n        smoother        GaussSeidel;"
        REQUIRE(config.read_text().count(old) == 1, "unknown native pressure settings")
        cases.write(config, config.read_text().replace(old, pressure(route, trace)))
        cases.write(control, control.read_text() + '\nlibs ("libpetscFoam.so");\n')
    if trace:
        body = control.read_text()
        REQUIRE(body.count("endTime         6000;") == 1, "unexpected section cap")
        cases.write(control, body.replace("endTime         6000;", "endTime         8;")
                    .replace("writeInterval   1500;", "writeInterval   8;"))
    env = runner.environment(root, route)
    env["HOME"] = str(root / ".home")
    cmd = runner.foam_command(root, "simpleFoam")
    report = dict(route=route, key=KEY, stagedSha256=STAGED, solveInputSha256=fingerprint(root))
    try:
        log = (runner.profile(cmd, root, env) if trace and route == "foam-gpu" else
               runner.execute(cmd, root, env, "solve", 7000, report))
        REQUIRE("allowSystemOperations : Disallowing" in log and "_bd2b6720-20260127" in log and
                "\nEnd\n" in log, "execution policy, version or termination")
        times = [int(x) for x in re.findall(r"^Time = (\d+)$", log, re.M)]
        REQUIRE(times and times == list(range(1, len(times)+1)), "time sequence")
        steps = len(times)
        REQUIRE(steps == 8 if trace else 800 <= steps < 6000 and "Stopping calculation" in log,
                "wrong terminal condition")
        report["iterations"] = steps
        report["maxPressureIterations"] = linear_checks(log, route, steps)
        if route != "foam-cpu":
            events = [s.split() for s in log.splitlines() if re.match(r"^(KSPSolve|MatMult)\s", s)]
            REQUIRE("GPU %F: percent flops" in log and events and all(len(row) == 27 for row in events),
                    "missing PETSc activity")
            for name in ("KSPSolve", "MatMult"):
                rows = [row for row in events if row[0] == name and int(row[1]) > 0]
                REQUIRE(rows, "missing PETSc event")
                share = max(int(row[-1]) for row in rows)
                REQUIRE(0 < share <= 100 if route == "foam-gpu" else share == 0, "wrong device")
                report[name + "MaxGpuPercent"] = share
            if trace:
                kind = "seqaijcusparse" if route == "foam-gpu" else "seqaij"
                for expected in ("cg", "gamg", kind):
                    REQUIRE(re.search(rf"^\s*type: {expected}(?:\s|$)", log, re.M), "missing KSP, PC or matrix")
                report.update(ksp="cg", preconditioner="gamg", matrix=kind)
                if route == "foam-gpu":
                    stats = runner.execute([str(machine.NSYS), "stats", "--report", "cuda_gpu_kern_sum",
                                            "--format", "csv", "kernels.nsys-rep"], root, env, "trace", 120)
                    report["matrixKernels"] = metrics.kernel_count(stats, route)
        if not trace:
            outputs = root / "postProcessing"
            report["pairedTerminalWrite"] = check_history(
                times, metrics.data_table(outputs / "forceCoeffs/0/coefficient.dat"),
                metrics.data_table(outputs / "solverInfo/0/solverInfo.dat"), log)
            for path in (f"{steps}/wallShearStress", f"{steps}/yPlus", f"{steps}/p", f"{steps}/U",
                         f"{steps}/nuTilda", f"postProcessing/wingYPlus/{steps}/yPlus_wing.raw",
                         f"postProcessing/wingSurface/{steps}/p_wing.raw",
                         f"postProcessing/wingSurface/{steps}/wallShearStress_wing.raw"):
                REQUIRE((root / path).stat().st_size > 0, "missing field")
    finally:
        if runner.active_solvers():
            raise RuntimeError("Section solver survived teardown")
    print(json.dumps(report, allow_nan=False))


def machine_now():
    return json.loads(subprocess.check_output([sys.executable, "-m", "tools.solver_time", "probe",
                                               "--distro", DISTRO], timeout=40))


def recipe():
    h = hashlib.sha256((KEY + STAGED).encode())
    for filename in ("CfdWorkbench.Core.dll", "CfdWorkbench.Analysis.dll", "CfdWorkbench.Cli.dll", "RootSection.dll"):
        h.update(hashlib.sha256((BIN / filename).read_bytes()).digest())
    for filename in (__file__, runner.__file__, metrics.__file__):
        h.update(hashlib.sha256(Path(filename).read_bytes().replace(b"\r\n", b"\n")).digest())
    return h.hexdigest()


def run_step(folder, route, phase, number, baseline, monitor):
    token = uuid.uuid4().hex
    name = f"{number}-{route}"
    start = campaign.stamp()
    print(start, name, token, flush=True)
    tick = time.perf_counter_ns()
    with (folder / (name + ".log")).open("xb") as log:
        result = subprocess.run([BIN / "RootSection.exe", route, phase, token], stderr=log,
                                stdout=subprocess.PIPE, check=False)
    if result.returncode:
        campaign.publish(folder / (name+".json"), dict(status="failed", route=route, token=token,
                         wallMs=(time.perf_counter_ns() - tick) / 1e6, exit=result.returncode,
                         started=start, finished=campaign.stamp(), power=monitor.sample()))
        raise RuntimeError("Section rejected. Inspect the retained local log and case for " + name)
    data = json.loads(result.stdout)
    if phase == "full":
        REQUIRE(data["cells"] == N and data["proof"]["route"] == route, "wrong case")
    agreement = baseline is None or agrees(data, baseline)
    elapsed = (time.perf_counter_ns() - tick) / 1e6
    data.update(started=start, finished=campaign.stamp(), wallMs=elapsed, route=route, token=token,
                power=monitor.sample())
    if not agreement:
        data["status"] = "disagreed"
        data["deltas"] = {q: data[q] - baseline[q] for q in ("cl", "cd")}
    if data["power"] != monitor.original:
        data["status"] = "interrupted"
    campaign.publish(folder / (name+".json"), data)
    REQUIRE(agreement, "section agreement outside observed bands")
    REQUIRE(monitor.sample() == monitor.original, "power changed")
    print(data["finished"], name, round(elapsed / 1000, 3), "seconds", flush=True)
    return data


def run(args):
    verify_entry(json.loads(args.entry.read_bytes()))
    args.out.mkdir(mode=0o700, parents=True)
    with runner.lease(args.lease_dir):
        device, identity = machine_now(), recipe()
        monitor = windows.PowerMonitor()
        REQUIRE(device["power"] == monitor.original and monitor.original.startswith("ac-"), "AC required")
        REQUIRE(all(fits(device, r) and r in device["builds"] for r in ROUTES), "devices or capacity")
        campaign.publish(args.out / "machine.json", device)
        stop = threading.Event()
        ticker = threading.Thread(target=monitor.watch, args=(stop,), daemon=True)
        ticker.start()
        try:
            for route in ROUTES[1:]:
                run_step(args.out, route, "trace", "trace", None, monitor)
            groups = {r: dict(task="section", recipe=identity, cells=N, threads=1, route=r, ramMiB=FLOOR,
                              vramMiB=FLOOR if r == "foam-gpu" else 0, attempts=[]) for r in ROUTES}
            reference = None
            for index in range(6):
                shift = index % len(ROUTES)
                for route in ROUTES[shift:] + ROUTES[:shift]:
                    now = machine_now()
                    REQUIRE(campaign.stable(device, now, ROUTES) and fits(now, route) and recipe() == identity,
                            "environment or build changed")
                    data = run_step(args.out, route, "full", index, reference, monitor)
                    if reference is None:
                        reference = data
                    witness = {"foam-cpu": "native", "foam-petsc-cpu": "petsc-cpu", "foam-gpu": "petsc-cuda"}[route]
                    groups[route]["attempts"].append(dict(round=index, wallMs=data["wallMs"], status="pass",
                                                          witness=witness))
                if index == 0:
                    estimate = 5 * sum(s["attempts"][0]["wallMs"] for s in groups.values()) / 1000 + 3600
                    left = (args.deadline - datetime.now(timezone.utc)).total_seconds()
                    REQUIRE(estimate <= left, "insufficient time for a complete comparison")
            REQUIRE(campaign.stable(device, machine_now(), ROUTES) and recipe() == identity
                    and monitor.sample() == monitor.original,
                    "changed end state")
            campaign.publish(args.out / "campaign.json", dict(schema="cfdw.solver-time/1", machine=device,
                                                              series=list(groups.values())))
        finally:
            stop.set()
            ticker.join()
            print("Power readings", monitor.samples, monitor.value, flush=True)


def main():
    if sys.platform.startswith("linux") and len(sys.argv) == 5 and sys.argv[1] == "--guest":
        def interrupt(_sig, _frame):
            raise KeyboardInterrupt
        signal.signal(signal.SIGTERM, interrupt)
        signal.signal(signal.SIGHUP, interrupt)
        guest(*sys.argv[2:])
        return
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--entry", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--lease-dir", type=Path, default=Path(".tmp-cfd"))
    parser.add_argument("--deadline", type=datetime.fromisoformat, required=True)
    args = parser.parse_args()
    if os.name != "nt" or args.deadline.tzinfo is None:
        parser.error("Use a Windows host and an ISO deadline including its UTC offset")
    run(args)


if __name__ == "__main__":
    main()
