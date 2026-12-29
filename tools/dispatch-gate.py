#!/usr/bin/env python3
"""PARALLEL-BUILD-LOAD control: the Coordinator runs this before each build-track dispatch.

Prints `GO load=<n>` (exit 0) or `WAIT load=<n> reason` (exit 1). Rule (docs/plans/test-cost.md): at most 2 build
tracks at once, and dispatch waits while the 1-minute load is over 24 (the Ruling 81/84/87 gate). A load that cannot
be read prints `WAIT load=not-recorded`: never a guess. `--running <n>` is the count of build tracks now running
(default 0). `--self-test` checks the verdict function.
"""

import ctypes
import os
import sys
import time

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

LOAD_GATE = 24.0
MAX_BUILD_TRACKS = 2


class _FILETIME(ctypes.Structure):
    _fields_ = [("dwLowDateTime", ctypes.c_uint32), ("dwHighDateTime", ctypes.c_uint32)]


def load_from_system_times(first, second, cpu_count):
    """Compute busy-processor load = busy_share * cpu_count from two Win32 (idle, kernel, user) samples.

    In Win32 GetSystemTimes, kernel time includes idle time, so total = d_kernel + d_user and busy = total - d_idle.
    Returns None on a zero/negative interval, inconsistent deltas, or missing/non-positive cpu_count.
    """
    if cpu_count is None or cpu_count <= 0:
        return None
    d_idle = second[0] - first[0]
    d_kernel = second[1] - first[1]
    d_user = second[2] - first[2]
    total = d_kernel + d_user
    if total <= 0 or d_idle < 0 or d_kernel < 0 or d_user < 0:
        return None
    busy = total - d_idle
    if busy < 0 or busy > total:
        return None
    return (busy / total) * cpu_count


def _read_windows_system_times():
    """Return (idle, kernel, user) 100-ns tick totals from Win32 GetSystemTimes, or None on failure."""
    windll = getattr(ctypes, "windll", None)
    if windll is None:
        return None
    get_times = windll.kernel32.GetSystemTimes
    get_times.argtypes = [ctypes.POINTER(_FILETIME), ctypes.POINTER(_FILETIME), ctypes.POINTER(_FILETIME)]
    get_times.restype = ctypes.c_int
    idle, kernel, user = _FILETIME(), _FILETIME(), _FILETIME()
    if not get_times(ctypes.byref(idle), ctypes.byref(kernel), ctypes.byref(user)):
        return None
    return (
        (idle.dwHighDateTime << 32) | idle.dwLowDateTime,
        (kernel.dwHighDateTime << 32) | kernel.dwLowDateTime,
        (user.dwHighDateTime << 32) | user.dwLowDateTime,
    )


def read_windows_load(sample_fn=_read_windows_system_times, interval=1.0, cpu_count=None):
    # assume: busy_share * os.cpu_count() is compared against LOAD_GATE = 24.0, which can never trigger on a Windows
    # machine with fewer than 24 logical processors because busy share is bounded by 1.0 (unlike POSIX runnable-queue
    # loadavg). Confirm via Owner ruling on whether Windows should keep LOAD_GATE = 24.0 (relying on MAX_BUILD_TRACKS = 2)
    # or adopt a machine-scaled/queue-based threshold; if false, background load on <24-core hosts will not pause dispatch.
    try:
        first = sample_fn()
        if first is None:
            return None
        if interval > 0:
            time.sleep(interval)
        second = sample_fn()
        if second is None:
            return None
    except OSError:
        return None
    return load_from_system_times(first, second, os.cpu_count() if cpu_count is None else cpu_count)


def read_load():
    """Return 1-minute load average on POSIX, or 1-second busy-processor count on Windows; None if unreadable."""
    try:
        return os.getloadavg()[0]
    except (AttributeError, OSError):
        pass
    if os.name == "nt":
        return read_windows_load()
    return None


def verdict(load, running):
    """(go, text) from the 1-minute load (None when unreadable) and the build tracks now running."""
    shown = "not-recorded" if load is None else f"{load:.2f}"
    if running >= MAX_BUILD_TRACKS:
        return False, f"WAIT load={shown} {running} build tracks running (cap {MAX_BUILD_TRACKS})"
    if load is None:
        return False, "WAIT load=not-recorded"
    if load > LOAD_GATE:
        return False, f"WAIT load={shown} over {LOAD_GATE:.0f}"
    return True, f"GO load={shown}"


def self_test():
    assert verdict(12.0, 0) == (True, "GO load=12.00")
    assert verdict(24.0, 1)[0] is True, "load at the gate dispatches"
    assert verdict(47.0, 1) == (False, "WAIT load=47.00 over 24")
    assert verdict(5.0, 2)[0] is False and "cap 2" in verdict(5.0, 2)[1]
    assert verdict(None, 0) == (False, "WAIT load=not-recorded")
    assert load_from_system_times((100, 200, 100), (150, 270, 130), 16) == 8.0
    assert load_from_system_times((100, 200, 100), (200, 300, 100), 12) == 0.0
    assert load_from_system_times((100, 200, 100), (100, 240, 160), 20) == 20.0
    assert load_from_system_times((100, 200, 100), (100, 200, 100), 16) is None, "zero interval"
    assert load_from_system_times((200, 300, 100), (100, 200, 100), 16) is None, "negative interval"
    assert load_from_system_times((100, 200, 100), (250, 250, 100), 16) is None, "idle exceeds total"
    assert load_from_system_times((0, 0, 0), (50, 70, 30), None) is None
    assert load_from_system_times((0, 0, 0), (50, 70, 30), 0) is None
    assert read_windows_load(sample_fn=lambda: None, interval=0.0, cpu_count=16) is None
    samples = iter([(100, 200, 100), (150, 270, 130)])
    assert read_windows_load(sample_fn=lambda: next(samples), interval=0.0, cpu_count=16) == 8.0
    print("dispatch-gate self-test OK", flush=True)


def main():
    arguments = sys.argv[1:]
    if "--self-test" in arguments:
        self_test()
        return 0
    running = int(arguments[arguments.index("--running") + 1]) if "--running" in arguments else 0
    load = read_load()
    go, text = verdict(load, running)
    print(text, flush=True)
    return 0 if go else 1


if __name__ == "__main__":
    sys.exit(main())
