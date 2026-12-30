#!/usr/bin/env python3
"""PARALLEL-BUILD-LOAD control: the Coordinator runs this before each build-track dispatch.

Prints `GO load=<n>` (exit 0) or `WAIT load=<n> <reason>` (exit 1). Count rule (docs/plans/test-cost.md): at most
2 build tracks at once. POSIX load rule: wait while the 1-minute load average is over 24 (the Ruling 81/84/87 gate).
Windows load rule (Ruling 380 D1, provisional): reads a 1-second busy-processor sample (busy_share * cpu_count); with
`--running 0`, wait when busy > cpu_count / 2; with `--running 1`, the load half is inactive and the line carries
`load-gate=inactive`. On either platform, a load that cannot be read prints `WAIT load=not-recorded`: never a guess.
`--running <n>` is the count of build tracks now running (default 0). `--self-test` checks the decision function
and the arguments. A wrong argument (an unknown flag; a missing, negative or non-numeric count) exits 2 with a message.
"""

import argparse
import contextlib
import ctypes
import io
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


def decide(is_windows, load, cpu_count, running):
    """(go, text) from platform, load or 1-second busy-processor sample (None when unreadable), cpu count, and running tracks."""
    shown = "not-recorded" if load is None else f"{load:.2f}"
    if running >= MAX_BUILD_TRACKS:
        return False, f"WAIT load={shown} {running} build tracks running (cap {MAX_BUILD_TRACKS})"
    if load is None:
        return False, "WAIT load=not-recorded"
    if is_windows:
        if running == 1:
            return True, f"GO load={shown} load-gate=inactive"
        if cpu_count is None or cpu_count <= 0:
            return False, "WAIT load=not-recorded"
        half = cpu_count / 2.0
        if load > half:
            return False, f"WAIT load={shown} over {half:.2f} (half of {cpu_count})"
        return True, f"GO load={shown}"
    if load > LOAD_GATE:
        return False, f"WAIT load={shown} over {LOAD_GATE:.0f}"
    return True, f"GO load={shown}"


def verdict(load, running):
    """(go, text) for the POSIX 1-minute load average (None when unreadable) and the build tracks now running."""
    return decide(False, load, None, running)


def self_test():
    failures = []

    def check(holds, message):
        if not holds:
            failures.append(message)

    check(verdict(12.0, 0) == (True, "GO load=12.00"), "POSIX 12.0 running=0 goes")
    check(verdict(24.0, 1)[0] is True, "load at the gate dispatches")
    check(verdict(47.0, 1) == (False, "WAIT load=47.00 over 24"), "POSIX 47.0 running=1 waits")
    check(verdict(5.0, 2)[0] is False and "cap 2" in verdict(5.0, 2)[1], "POSIX 5.0 running=2 waits on the cap")
    check(verdict(None, 0) == (False, "WAIT load=not-recorded"), "POSIX with no load waits")
    win_wait = decide(True, 12.0, 20, 0)
    if win_wait[0] is not False or not win_wait[1].startswith("WAIT"):
        failures.append(f"12/20 running=0 expected WAIT, got {win_wait}")
    win_go = decide(True, 9.0, 20, 0)
    if win_go[0] is not True or not win_go[1].startswith("GO"):
        failures.append(f"9/20 running=0 expected GO, got {win_go}")
    win_half = decide(True, 10.0, 20, 0)
    if win_half[0] is not True or not win_half[1].startswith("GO"):
        failures.append(f"10/20 running=0 expected GO, got {win_half}")
    win_inactive = decide(True, 12.0, 20, 1)
    if win_inactive[0] is not True or "load-gate=inactive" not in win_inactive[1]:
        failures.append(f"12/20 running=1 expected GO with load-gate=inactive, got {win_inactive}")
    win_none = decide(True, None, 20, 0)
    if win_none != (False, "WAIT load=not-recorded"):
        failures.append(f"None/20 running=0 expected WAIT load=not-recorded, got {win_none}")
    win_cap = decide(True, 9.0, 20, 2)
    if win_cap[0] is not False or "cap 2" not in win_cap[1]:
        failures.append(f"9/20 running=2 expected WAIT cap 2, got {win_cap}")
    win_nocpu = decide(True, 9.0, 0, 0)
    if win_nocpu != (False, "WAIT load=not-recorded"):
        failures.append(f"9/0 running=0 expected WAIT load=not-recorded, got {win_nocpu}")
    posix_ok = decide(False, 24.0, 20, 0)
    if posix_ok[0] is not True:
        failures.append(f"POSIX 24.0 running=0 expected GO, got {posix_ok}")
    posix_wait = decide(False, 25.0, 20, 1)
    if posix_wait[0] is not False:
        failures.append(f"POSIX 25.0 running=1 expected WAIT, got {posix_wait}")
    check(load_from_system_times((100, 200, 100), (150, 270, 130), 16) == 8.0, "half busy of 16")
    check(load_from_system_times((100, 200, 100), (200, 300, 100), 12) == 0.0, "idle")
    check(load_from_system_times((100, 200, 100), (100, 240, 160), 20) == 20.0, "all busy of 20")
    check(load_from_system_times((100, 200, 100), (100, 200, 100), 16) is None, "zero interval")
    check(load_from_system_times((200, 300, 100), (100, 200, 100), 16) is None, "negative interval")
    check(load_from_system_times((100, 200, 100), (250, 250, 100), 16) is None, "idle exceeds total")
    check(load_from_system_times((0, 0, 0), (50, 70, 30), None) is None, "no processor count")
    check(load_from_system_times((0, 0, 0), (50, 70, 30), 0) is None, "zero processors")
    check(read_windows_load(sample_fn=lambda: None, interval=0.0, cpu_count=16) is None, "no sample")
    samples = iter([(100, 200, 100), (150, 270, 130)])
    check(read_windows_load(sample_fn=lambda: next(samples), interval=0.0, cpu_count=16) == 8.0, "a sampled load")
    for arguments, code, shown in (
        (["--running", "0"], 0, "GO load=1.00"),
        ([], 0, "GO load=1.00"),
        (["--running", "2"], 1, "WAIT load=1.00 2 build tracks running (cap 2)"),
        (["--running=2"], 1, "WAIT load=1.00 2 build tracks running (cap 2)"),
        (["--runing", "2"], 2, "unrecognized arguments: --runing 2"),
        (["--run", "2"], 2, "unrecognized arguments: --run 2"),
        (["2"], 2, "unrecognized arguments: 2"),
        (["--running"], 2, "expected one argument"),
        (["--running", "two"], 2, "'two' is not a count of build tracks"),
        (["--running", "-1"], 2, "'-1' is not a count of build tracks"),
        (["--running=-1"], 2, "'-1' is not a count of build tracks"),
    ):
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed), contextlib.redirect_stderr(printed):
            try:
                got = main(arguments, lambda: 1.0)
            except SystemExit as stopped:
                got = stopped.code
            except (IndexError, ValueError) as crashed:
                got = type(crashed).__name__
        check(got == code and shown in printed.getvalue(), f"main {arguments}: expected exit {code}, got {got}")
    if failures:
        for line in failures:
            print("FAIL:", line, flush=True)
        raise SystemExit(1)
    print("dispatch-gate self-test OK", flush=True)


def track_count(value):
    if not (value.isascii() and value.isdigit()):
        raise argparse.ArgumentTypeError(f"{value!r} is not a count of build tracks")
    return int(value)


def main(arguments, read=read_load):
    parser = argparse.ArgumentParser(description="Print GO or WAIT for one more build track.", allow_abbrev=False)
    parser.add_argument("--running", type=track_count, default=0, metavar="N", help="build tracks now running (default 0)")
    parser.add_argument("--self-test", action="store_true", help="check the decision and the arguments, then stop")
    options = parser.parse_args(arguments)
    if options.self_test:
        self_test()
        return 0
    load = read()
    go, text = decide(os.name == "nt", load, os.cpu_count(), options.running)
    print(text, flush=True)
    return 0 if go else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
