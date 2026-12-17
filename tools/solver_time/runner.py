"""Local solver execution only. Commands and generated cases never come from an evidence file."""
import os
import re
import select
import signal
import subprocess
import sys
import time
import uuid
from contextlib import contextmanager
from pathlib import Path

from . import cases, machine, metrics


@contextmanager
def lease(folder):
    folder.mkdir(parents=True, exist_ok=True)
    busy = folder / "SOLVER-BUSY"
    hold = folder / "JOIN-HOLD"
    token = "solver-time " + uuid.uuid4().hex
    try:
        with busy.open("x", encoding="ascii") as stream:
            stream.write(token)
    except FileExistsError as error:
        raise RuntimeError("Another solver holds this machine") from error
    try:
        if hold.exists():
            raise RuntimeError("A join holds this machine")
        yield
    finally:
        if busy.exists() and busy.read_text(encoding="ascii") == token:
            busy.unlink()


def group_alive(pgid):
    killpg = getattr(os, "killpg", None)
    if killpg is None:
        return False
    try:
        killpg(pgid, 0)
        return True
    except ProcessLookupError:
        return False


def stop_group(child):
    killpg = getattr(os, "killpg", None)
    sigkill = getattr(signal, "SIGKILL", None)
    if killpg is None or sigkill is None:
        child.kill()
        child.wait(timeout=2)
        return
    for sig in (signal.SIGTERM, sigkill):
        try:
            killpg(child.pid, sig)
        except ProcessLookupError:
            break
        deadline = time.monotonic() + 3
        while time.monotonic() < deadline:
            child.poll()
            if not group_alive(child.pid):
                break
            time.sleep(.04)
    child.wait(timeout=2)
    if group_alive(child.pid):
        raise RuntimeError("Solver group did not stop; inspect the guest before restarting")


def execute(argv, directory, environment, name, timeout=1800, usage=None):
    """Use one owned session, with a file-backed log so a full pipe cannot stall the solver."""
    log = directory / (name + ".log")
    with log.open("xb") as output:
        child = subprocess.Popen(argv, cwd=directory, env=environment, stdin=subprocess.DEVNULL,
                                 stdout=output, stderr=subprocess.STDOUT, start_new_session=True)
        try:
            # Popen.wait(timeout=...) in guest Python 3.12 polls at up to 50 ms.
            # Wait for kernel exit notification so a short run isn't rounded up by that poll.
            with os.fdopen(os.pidfd_open(child.pid), "rb", buffering=0) as handle:
                watch = [handle]
                if os.environ.get("CFDW_POWER_PIPE") == "1":
                    watch.append(sys.stdin)
                ready = select.select(watch, [], [], timeout)[0]
                if sys.stdin in ready:
                    raise RuntimeError("Windows observer disconnected")
                if not ready:
                    raise TimeoutError(name + " timeout")
            # Reap exactly once. Popen observes the cached status in poll() and in cleanup.
            _, status, ru = os.wait4(child.pid, 0)
            code = child.returncode = os.waitstatus_to_exitcode(status)
            if usage is not None:
                usage.update(peakRssKiB=ru.ru_maxrss, cpuSeconds=ru.ru_utime + ru.ru_stime)
            if group_alive(child.pid):
                raise RuntimeError("Unexpected child left in solver group")
        finally:
            if child.poll() is None or group_alive(child.pid):
                stop_group(child)
    if code:
        raise ValueError(f"{name} exit {code}")
    if log.stat().st_size > 64 * 1024 * 1024:
        raise ValueError("Oversize solver output")
    return log.read_text(errors="replace")


def active_solvers():
    """Check exact Linux argv and /proc/exe, including launchers, before and after the owned child."""
    names = {"simpleFoam", "icoFoam", "interIsoFoam", "SU2_CFD", "SU2_CFD_AD", "SU2_CFD_CUDA"}
    result = []
    for p in Path("/proc").glob("[0-9]*"):
        try:
            words = (p / "cmdline").read_bytes().split(b"\0")
            base = os.path.basename(os.fsdecode(words[0]))
            if (base in names or os.path.basename(os.readlink(p / "exe")) in names or
                    ("openfoam2512" in (os.path.basename(os.fsdecode(w)) for w in words[:3]) and
                     any(os.fsdecode(w) in names for w in words[:6]))):
                result.append(int(p.name))
        except (FileNotFoundError, ProcessLookupError, PermissionError):
            continue
    return result


def environment(root, route):
    env = dict(HOME=str(root / "home"), PATH="/usr/local/bin:/usr/bin:/bin", LC_ALL="C",
               OMP_NUM_THREADS="1", OPENBLAS_NUM_THREADS="1", MKL_NUM_THREADS="1")
    if route in ("foam-petsc-cpu", "foam-gpu"):
        env["LD_LIBRARY_PATH"] = ":".join(map(str, (machine.ADAPTER, machine.PETSC, machine.CUDA)))
        env["PETSC_OPTIONS"] = "-use_gpu_aware_mpi 0 -log_view"
    return env


def foam_command(root, app):
    return [str(machine.WRAPPER), app, "-case", str(root)]


def close_profile(session, root, env):
    """The profiler spawns a separate session. Closing only the launcher would leave its agent."""
    def present():
        state = subprocess.check_output([str(machine.NSYS), "sessions", "list"], cwd=root, env=env,
                                        timeout=15, stderr=subprocess.STDOUT, text=True,
                                        encoding="utf-8", errors="replace")
        if "STATE" not in state:
            raise RuntimeError("Cannot verify capture session state")
        return session in state.split()

    if present():
        subprocess.run([str(machine.NSYS), "shutdown", "--session=" + session, "--kill=sigkill"],
                       cwd=root, env=env, timeout=20, check=False, stdout=subprocess.DEVNULL)
    deadline = time.monotonic() + 10
    while present():
        if time.monotonic() >= deadline:
            raise RuntimeError("Capture session remained after shutdown")
        time.sleep(.1)
    if active_solvers():
        raise RuntimeError("Solver left after capture shutdown")


def profile(command, root, env):
    session = "cfdw" + uuid.uuid4().hex
    try:
        return execute([str(machine.NSYS), "profile", "--session-new=" + session,
                        "-s", "none", "--cpuctxsw=none", "--trace=cuda",
                        "-o", "kernels", *command], root, env, "solve", 180)
    finally:
        close_profile(session, root, env)


def check_foam_mesh(root, env, cells):
    mesh = execute(foam_command(root, "checkMesh"), root, env, "checkMesh")
    metrics.require("Mesh OK." in mesh and "allowSystemOperations : Disallowing" in mesh, "mesh gate")
    metrics.require_foam_grid(mesh, cells)


def device_check(root, route, cells):
    """Eight iterations witness matrix work. The separate fresh runs below must fully converge."""
    if route not in ("foam-gpu", "su2-gpu") or active_solvers():
        raise RuntimeError("Invalid or busy GPU diagnostic")
    cases.emit(root, route, cells, True)
    env = environment(root, route)
    if route == "foam-gpu":
        check_foam_mesh(root, env, cells)
        log = profile(foam_command(root, "simpleFoam"), root, env)
        metrics.require("allowSystemOperations : Disallowing" in log and "type: seqaijcusparse" in log
                        and re.findall(r"^Time = (\d+)$", log, re.M) == [str(i + 1) for i in range(cases.TRACE_STEPS)]
                        and "\nEnd\n" in log, "missing OpenFOAM device diagnostic")
        metrics.petsc_percent(log, route)
    else:
        log = profile([str(machine.SU2_CUDA), "case.cfg"], root, env)
        metrics.require_su2_grid(log, cells)
        steps = re.findall(r"^\|\s*(\d+)\s*\|\s*[-+.\d]", log, re.M)
        metrics.require("Exit Success (SU2_CFD)" in log and "GPU ILU scheduling" in log
                        and steps == [str(i) for i in range(cases.TRACE_STEPS)], "missing SU2 device diagnostic")
    report = execute([str(machine.NSYS), "stats", "--report", "cuda_gpu_kern_sum",
                      "--format", "csv", "kernels.nsys-rep"], root, env, "trace", 120)
    return metrics.kernel_count(report, route)


def solve(root, route, cells):
    """Measure materialization through parsing and validation, without Nsight profiling."""
    began = time.perf_counter_ns()
    cases.emit(root, route, cells)
    env = environment(root, route)
    foam = route.startswith("foam")
    if foam:
        check_foam_mesh(root, env, cells)
        command = foam_command(root, "simpleFoam")
    else:
        command = [str(machine.SU2_CUDA if route == "su2-gpu" else machine.SU2), "case.cfg"]
    started = time.perf_counter_ns()
    usage = {}
    log = execute(command, root, env, "solve", usage=usage)
    reaped = time.perf_counter_ns()
    result = (metrics.foam_result(root, log, route) if foam else
              metrics.su2_result(root, log, route, cells))
    if route in ("foam-gpu", "foam-petsc-cpu"):
        result["gpuFlopPercent"] = metrics.petsc_percent(log, route)
    result.update(usage, setupMs=(started - began) / 1e6, solveMs=(reaped - started) / 1e6)
    return result


def attempt(root, route, cells, round_no, reference, witnessed):
    if active_solvers():
        raise RuntimeError("A solver was already active in the guest")
    result = {}
    status, witness = "failed", "none"
    start = time.perf_counter_ns()
    try:
        result = solve(root, route, cells)
        if (route != "foam-cpu" or round_no != 0) and not metrics.agrees(route, result, reference):
            status = "disagreed"
        elif route.endswith("-gpu") and not witnessed:
            status = "unverified"
        else:
            status = "pass"
        witness = {"foam-cpu": "native", "foam-petsc-cpu": "petsc-cpu", "foam-gpu": "petsc-cuda",
                   "su2-cpu": "su2-cpu", "su2-gpu": "su2-cuda"}[route]
    except TimeoutError:
        status = "timeout"
    except OSError as error:
        result["reason"] = f"{type(error).__name__} errno {error.errno}"
    except (ValueError, KeyError, OverflowError) as error:
        result["reason"] = type(error).__name__ + ": " + str(error)[:180]
    finally:
        elapsed = (time.perf_counter_ns() - start) / 1e6
        if active_solvers():
            raise RuntimeError("Solver process remained after child teardown")
    return dict(round=round_no, wallMs=elapsed, status=status, witness=witness), result
