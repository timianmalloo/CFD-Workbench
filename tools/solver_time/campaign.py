"""Exclusive, restart-safe producer of cfdw.solver-time/1 packets. No packets are read or executed."""
import json
import os
import signal
import time
from datetime import datetime, timezone

from . import cases, machine, runner


def stamp():
    return datetime.now(timezone.utc).isoformat(timespec="milliseconds")


def publish(path, value):
    # Never replace a previous receipt, including a partial from a failed invocation.
    temp = path.with_suffix(".partial")
    with temp.open("x", encoding="utf-8", newline="\n") as f:
        json.dump(value, f, indent=2, allow_nan=False)
        f.write("\n")
        f.flush()
        os.fsync(f.fileno())
    os.link(temp, path)
    temp.unlink()


def stable(before, now, routes):
    fields = ("arch", "cpu", "threads", "ramMiB", "power")
    if any(before.get(k) != now.get(k) for k in fields):
        return False
    if any(before["builds"].get(r) != now["builds"].get(r) for r in routes):
        return False
    if any(r.endswith("-gpu") for r in routes):
        for k in ("name", "driver", "compute", "vramMiB"):
            if (before.get("gpu") or {}).get(k) != (now.get("gpu") or {}).get(k):
                return False
    return set(routes) <= set(machine.available(now))


def measure(root, device, sizes, routes, pilot):
    if "foam-cpu" not in routes or not set(routes) <= set(machine.available(device)):
        raise ValueError("Native OpenFOAM and sufficient resources are required for the requested routes")
    if len(set(routes)) != len(routes) or len(set(sizes)) != len(sizes):
        raise ValueError("Duplicate route or size")
    if not device["power"].startswith("ac-"):
        raise ValueError("Plug in and verify the Windows power scheme before calibration")
    packet = dict(schema="cfdw.solver-time/1", machine=device, series=[])
    for cells in sizes:
        series = {}
        for route in routes:
            item = dict(task="cylinder", recipe="re10-v1", cells=cells, threads=1, route=route,
                        ramMiB=machine.FLOOR, vramMiB=machine.FLOOR if route.endswith("-gpu") else 0,
                        attempts=[])
            series[route] = item
            packet["series"].append(item)
        # Bind the separate device diagnostic to this build and grid, never its elapsed time.
        reference = None
        witnessed = set()
        for route in routes:
            if not route.endswith("-gpu"):
                continue
            key = f"{cells}-trace-{route}"
            print(stamp(), "trace", key, flush=True)
            proof = dict(route=route, cells=cells, build=device["builds"][route], steps=cases.TRACE_STEPS)
            try:
                proof["matrixKernels"] = runner.device_check(root / key, route, cells)
                witnessed.add(route)
            except (ValueError, OSError, TimeoutError) as error:
                proof["failure"] = type(error).__name__
                print(key, "unverified", type(error).__name__, flush=True)
            publish(root / (key + ".json"), proof)
        # Round 0 establishes the reference. Rotate subsequent starts.
        for number in range(1 if pilot else 6):
            if not stable(device, machine.probe(), routes):
                raise RuntimeError("Environment changed before round")
            offset = number % len(routes)
            for route in routes[offset:] + routes[:offset]:
                before = machine.power()
                if before != device["power"]:
                    raise RuntimeError(f"Power changed before attempt ({before})")
                name = f"{cells}-{number}-{route}"
                started = stamp()
                print(started, "start", name, flush=True)
                case = root / name
                attempt, evidence = runner.attempt(case, route, cells, number, reference, route in witnessed)
                after = machine.power()
                if after != device["power"]:
                    attempt["status"] = "interrupted"
                if number == 0 and attempt["status"] == "pass":
                    if route == "foam-cpu":
                        reference = evidence
                series[route]["attempts"].append(attempt)
                fact = dict(started=started, finished=stamp(), cells=cells, route=route,
                            powerBefore=before, powerAfter=after,
                            attempt=attempt, evidence=evidence)
                publish(root / (name + ".json"), fact)
                print(fact["finished"], name, attempt["status"], round(attempt["wallMs"] / 1000, 3),
                      "s", evidence.get("iterations", "-"), evidence.get("reason", ""), flush=True)
                if attempt["status"] == "interrupted":
                    raise RuntimeError(f"Power changed during attempt ({before} to {after})")
            if not stable(device, machine.probe(), routes):
                raise RuntimeError("Environment changed during round")
    return packet


def run(folder, lock, sizes, routes, pilot):
    def interrupt(_signal, _frame):
        raise KeyboardInterrupt

    if not hasattr(os, "pidfd_open"):
        raise RuntimeError("Use Python 3.11+ in a current Linux WSL2 guest")
    if os.environ.get("WSL_DISTRO_NAME") not in machine.DISTROS:
        raise RuntimeError("Use the dedicated cfdw-openfoam2512 WSL distribution")
    if not folder.is_absolute() or not all(c.isalnum() or c in "/-._" for c in str(folder)):
        raise ValueError("Use an absolute Linux output directory without spaces or shell syntax")
    if str(folder.resolve()).startswith("/mnt/"):
        raise ValueError("Run on Linux storage for stable timings. Copy the small JSON files out later.")
    if not sizes or not set(sizes) <= set(machine.SIZES):
        raise ValueError("Invalid resolution")
    signal.signal(signal.SIGTERM, interrupt)
    signal.signal(signal.SIGHUP, interrupt)
    with runner.lease(lock):
        device = machine.probe()
        if not routes:
            routes = machine.available(device)
        elif "foam-cpu" not in routes:
            routes = ["foam-cpu", *routes]
        routes = ["foam-cpu", *(r for r in routes if r != "foam-cpu")] if "foam-cpu" in routes else routes
        folder.mkdir(mode=0o700, parents=True)
        publish(folder / "machine.json", device)
        begin = time.perf_counter()
        try:
            packet = measure(folder, device, sizes, routes, pilot)
        except (Exception, KeyboardInterrupt):
            publish(folder / "aborted.json", {"at": stamp(), "status": "interrupted",
                                             "remainingProcesses": runner.active_solvers()})
            raise
        publish(folder / ("pilot.json" if pilot else "campaign.json"), packet)
        print(f"Completed in {time.perf_counter() - begin:.3f} s. See {folder}.")
        return all(a["status"] == "pass" for series in packet["series"] for a in series["attempts"])
