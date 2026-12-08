"""Track P: machine CPU load over a run, from Windows GetSystemTimes (stdlib ctypes).

usage: load.py            prints a snapshot "idle kernel user" (100 ns ticks; kernel includes idle)
       load.py <s0> <s1>  prints the busy percentage between two snapshots
"""
import ctypes
import sys


def snapshot() -> tuple[int, int, int]:
    idle, kernel, user = (ctypes.c_ulonglong() for _ in range(3))
    if not ctypes.windll.kernel32.GetSystemTimes(ctypes.byref(idle), ctypes.byref(kernel), ctypes.byref(user)):
        raise OSError("GetSystemTimes failed")
    return idle.value, kernel.value, user.value


if len(sys.argv) == 3:
    i0, k0, u0 = (int(v) for v in sys.argv[1].split())
    i1, k1, u1 = (int(v) for v in sys.argv[2].split())
    total = (k1 - k0) + (u1 - u0)
    print(f"{100.0 * (total - (i1 - i0)) / total:.1f}" if total > 0 else "not-recorded")
else:
    print(*snapshot())
