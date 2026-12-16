"""Local solver execution only. Commands and generated cases never come from an evidence file."""
import os
import re
import select
import signal
import subprocess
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
    try:
        os.killpg(pgid, 0)
        return True
    except ProcessLookupError:
        return False


def stop_group(child):
    for sig in (signal.SIGTERM, signal.SIGKILL):
        try:
            os.killpg(child.pid, sig)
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
                if not select.select([handle], [], [], timeout)[0]:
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


def environment(root, route, diagnostic):
    env = dict(HOME=str(root / "home"), PATH="/usr/local/bin:/usr/bin:/bin", LC_ALL="C",
               OMP_NUM_THREADS="1", OPENBLAS_NUM_THREADS="1", MKL_NUM_THREADS="1")
    if route in ("foam-petsc-cpu", "foam-gpu"):
        env["LD_LIBRARY_PATH"] = ":".join(map(str, (machine.ADAPTER, machine.PETSC, machine.CUDA)))
        env["PETSC_OPTIONS"] = "-use_gpu_aware_mpi 0" + (" -log_view" if diagnostic else "")
    return env


def foam_command(root, app):
    return [str(machine.WRAPPER), app, "-case", str(root)]


def solve(root, route, cells, diagnostic):
    """Measure materialization through parsing and validation. Trace GPU on the excluded warm-up only."""
    began = time.perf_counter_ns()
    cases.emit(root, route, cells, diagnostic)
    env = environment(root, route, diagnostic)
    foam = route.startswith("foam")
    if foam:
        mesh = execute(foam_command(root, "checkMesh"), root, env, "checkMesh")
        metrics.require("Mesh OK." in mesh and "allowSystemOperations : Disallowing" in mesh
                        and re.search(rf"(?m)^\s*cells:\s+{cells}\s*$", mesh), "mesh gate")
        command = foam_command(root, "simpleFoam")
    else:
        command = [str(machine.SU2_CUDA if route == "su2-gpu" else machine.SU2), "case.cfg"]
    trace = diagnostic and route.endswith("-gpu")
    if trace:
        command = [str(machine.NSYS), "profile", "-s", "none", "--cpuctxsw=none", "--trace=cuda",
                   "-o", "kernels", *command]
    started = time.perf_counter_ns()
    usage = {}
    log = execute(command, root, env, "solve", usage=usage)
    reaped = time.perf_counter_ns()
    result = (metrics.foam_result(root, log, route) if foam else
              metrics.su2_result(root, log, route, cells))
    if diagnostic and route in ("foam-gpu", "foam-petsc-cpu"):
        kind = "seqaijcusparse" if route == "foam-gpu" else "seqaij"
        metrics.require(re.search(rf"(?m)^\s*type: {kind}\s*$", log), "PETSc matrix type")
        result["matrix"] = kind
    if trace:
        report = execute([str(machine.NSYS), "stats", "--report", "cuda_gpu_kern_sum",
                          "--format", "csv", "kernels.nsys-rep"], root, env, "trace", 120)
        result["matrixKernels"] = metrics.kernel_count(report, route)
    result.update(usage, setupMs=(started - began) / 1e6, solveMs=(reaped - started) / 1e6)
    return result


def attempt(root, route, cells, round_no, reference, witnessed):
    if active_solvers():
        raise RuntimeError("A solver was already active in the guest")
    result = {}
    status, witness = "failed", "none"
    start = time.perf_counter_ns()
    try:
        result = solve(root, route, cells, round_no == 0)
        if (route != "foam-cpu" or round_no != 0) and not metrics.agrees(route, result, reference):
            status = "disagreed"
        elif route.endswith("-gpu") and not (result.get("matrixKernels") or witnessed):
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
