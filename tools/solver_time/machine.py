"""Probe the solver guest. The exported identity excludes host names, serials, paths and accounts."""
import hashlib
import os
import platform
import re
import subprocess
import sys
import time
from pathlib import Path

from .windows import DISTROS, REQUEST

ROUTES = ("foam-cpu", "foam-petsc-cpu", "foam-gpu", "su2-cpu", "su2-gpu")
SIZES = (2048, 8192, 32768)
FLOOR = 2048
FOAM = Path("/usr/lib/openfoam/openfoam2512")
FOAM_LIBS = ("OpenFOAM", "finiteVolume", "forces", "utilityFunctionObjects", "meshTools",
             "fvOptions", "incompressibleTurbulenceModels", "incompressibleTransportModels")
WRAPPER = Path("/usr/bin/openfoam2512")
CUDA = Path("/usr/local/cuda-13.2/lib64")
PETSC = Path("/opt/cfdw-f1/petsc-3.26.0/arch-linux-cuda132-opt/lib")
ADAPTER = Path("/opt/cfdw-f1/openfoam-module/lib")
NSYS = Path("/usr/local/cuda-13.2/bin/nsys")
SU2 = Path("/usr/local/bin/SU2_CFD")
SU2_CUDA = Path("/usr/local/bin/SU2_CFD_CUDA")
CONTROL = Path(__file__).resolve().parents[2] / "docs/proof/win-routes/r133/product-controlDict"


def query(*args):
    try:
        return subprocess.check_output(args, timeout=8, stderr=subprocess.DEVNULL).decode(
            "utf-8", "replace").strip()
    except (OSError, subprocess.SubprocessError):
        return ""


def cpu_info():
    arch = {"x86_64": "x64", "aarch64": "arm64"}.get(platform.machine())
    if not arch:
        raise ValueError("Supported guests are x86_64 and aarch64")
    cpu = re.search(r"(?m)^model name\s*:\s*(.+)$", Path("/proc/cpuinfo").read_text())
    if cpu:
        model = cpu[1].strip()
    else:
        name = query("/mnt/c/Windows/System32/reg.exe", "query",
                     r"HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "/v", "ProcessorNameString")
        model = name.partition("REG_SZ")[2].strip()
    if not model or model.lower() in {"unknown", "processor"}:
        raise ValueError("Cannot identify the CPU. Check the guest processor description.")
    memory = dict(re.findall(r"^(MemTotal|MemAvailable):\s+(\d+) kB", Path("/proc/meminfo").read_text(), re.M))
    return arch, model, len(os.sched_getaffinity(0)), int(memory["MemTotal"]) // 1024, int(memory["MemAvailable"]) // 1024


def ac_state():
    sources = list(Path("/sys/class/power_supply").glob("AC*/online"))
    states = {p.read_text().strip() for p in sources}
    if not states or not states <= {"0", "1"}:
        return "unknown"
    return "ac" if "1" in states else "battery"


def power():
    if os.environ.get("CFDW_POWER_PIPE") == "1":
        print(REQUEST, flush=True)
        response = sys.stdin.readline(100).strip()
        return response if re.fullmatch(r"(?:ac|battery)-[0-9a-f-]{36}", response) else "unknown"
    source = ac_state()
    if source == "unknown":
        return "unknown"
    for attempt in range(2):
        plan = query("/mnt/c/Windows/System32/powercfg.exe", "/getactivescheme")
        guid = re.search(r"[\da-fA-F]{8}-(?:[\da-fA-F]{4}-){3}[\da-fA-F]{12}", plan)
        if guid:
            return source + "-" + guid[0].lower()
        print("Power scheme read failed", attempt + 1, file=sys.stderr, flush=True)
        if not attempt:
            time.sleep(.2)
    return "unknown"


def gpu_info():
    # One guest, one visible GPU. Multiple adapters need binding before they can be credited.
    output = query("/usr/lib/wsl/lib/nvidia-smi",
                   "--query-gpu=name,driver_version,compute_cap,memory.total,memory.free",
                   "--format=csv,noheader,nounits")
    parts = [token.strip() for token in output.split(",")]
    if len(parts) != 5 or not all(parts) or not parts[3].isdigit() or not parts[4].isdigit():
        return None
    if any("N/A" in token or "Not Supported" in token for token in parts):
        return None
    total, free = map(int, parts[3:])
    if not 0 <= free <= total or not total:
        return None
    return dict(name=parts[0], driver=parts[1], compute=parts[2], vramMiB=total, freeVramMiB=free)


def builds():
    """Digest the locked solver + method dependencies. Read every file only once per snapshot."""
    groups = {"su2-cpu": [SU2], "su2-gpu": [SU2_CUDA, CUDA / "libcudart.so.13"]}
    solvers = list(FOAM.glob("platforms/*/bin/simpleFoam"))
    if len(solvers) == 1:
        exe = solvers[0]
        native = [WRAPPER, exe, exe.with_name("checkMesh"), CONTROL]
        native.extend(exe.parent.parent / "lib" / f"lib{lib}.so" for lib in FOAM_LIBS)
        pressure = native + [ADAPTER / "libpetscFoam.so", PETSC / "libpetsc.so", CUDA / "libcudart.so.13"]
        groups.update({"foam-cpu": native, "foam-petsc-cpu": pressure,
                       "foam-gpu": pressure + [CUDA / "libcusparse.so.12"]})
    hashes, result = {}, {}
    for route, files in groups.items():
        executables = files[:3] if route.startswith("foam") else files[:1]
        if not all(os.access(p, os.X_OK) for p in executables) or not all(p.is_file() for p in files):
            continue
        digest = hashlib.sha256(route.encode("ascii"))
        for path in files:
            if path not in hashes:
                with path.open("rb") as stream:
                    hashes[path] = hashlib.file_digest(stream, "sha256").digest()
            digest.update(hashes[path])
        result[route] = digest.hexdigest()
    return result


def probe():
    arch, cpu, threads, total, free = cpu_info()
    gpu = gpu_info()
    ids = builds()
    if not gpu:
        ids = {key: value for key, value in ids.items() if not key.endswith("-gpu")}
    return dict(schema="cfdw.machine/1", arch=arch, cpu=cpu, threads=threads, ramMiB=total,
                freeRamMiB=free, power=power(), gpu=gpu, builds=ids)


def available(device):
    if device["freeRamMiB"] < FLOOR:
        return []
    gpu = device["gpu"]
    return [r for r in ROUTES if r in device["builds"] and
            (not r.endswith("-gpu") or (gpu and gpu["freeVramMiB"] >= FLOOR))]
