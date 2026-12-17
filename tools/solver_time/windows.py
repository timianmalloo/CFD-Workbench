"""Windows front end for the WSL calibration tool. Observe AC power without guest interop."""
import argparse
import ctypes
import os
import subprocess
import sys
import threading
import uuid
from pathlib import Path

REQUEST = "CFDW_POWER_SAMPLE"
DISTROS = ("cfdw-openfoam2512", "cfdw-openfoam2512-arm64")


def read_power():
    """Read SYSTEM_POWER_STATUS and the active Windows scheme. Neither includes machine identity."""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    status = (ctypes.c_ubyte * 12)()  # four BYTE fields followed by two DWORD fields
    if not kernel.GetSystemPowerStatus(ctypes.byref(status)) or status[0] not in (0, 1):
        return "unknown"
    pointer = ctypes.c_void_p()
    if ctypes.WinDLL("PowrProf").PowerGetActiveScheme(None, ctypes.byref(pointer)) or not pointer.value:
        return "unknown"
    try:
        scheme = uuid.UUID(bytes_le=ctypes.string_at(pointer, 16))
    finally:
        kernel.LocalFree(pointer)
    return ("ac-" if status[0] else "battery-") + str(scheme)


class PowerMonitor:
    """Once a change or failed read is seen, the campaign can never become comparable again."""

    def __init__(self):
        self.lock = threading.Lock()
        self.original = self.value = read_power()
        self.samples = 1

    def sample(self):
        with self.lock:
            self.samples += 1
            if self.value == self.original:
                try:
                    self.value = read_power()
                except OSError:
                    self.value = "unknown"
            return self.value

    def watch(self, stop):
        while not stop.wait(2):
            self.sample()


def forward():
    parser = argparse.ArgumentParser(add_help=False, allow_abbrev=False)
    parser.add_argument("--distro", choices=DISTROS,
                        default="cfdw-openfoam2512")
    opts, args = parser.parse_known_args()
    # No shell evaluation. The guest's own option parser validates all remaining arguments.
    wsl = Path(os.environ["SystemRoot"]) / "System32/wsl.exe"
    command = [str(wsl), "-d", opts.distro, "--exec", "/usr/bin/env", "CFDW_POWER_PIPE=1",
               "/usr/bin/python3", "-u", "-m", "tools.solver_time", *args]
    monitor = PowerMonitor()
    stop = threading.Event()
    thread = threading.Thread(target=monitor.watch, args=(stop,), daemon=True)
    with subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding="utf-8") as child:
        thread.start()
        try:
            for line in child.stdout:
                if line.strip() == REQUEST:
                    child.stdin.write(monitor.sample() + "\n")
                    child.stdin.flush()
                else:
                    print(line, end="", flush=True)
        finally:
            # An interrupted observer closes the signal pipe. The guest retains responsibility
            # for terminating and verifying all its solver children before lease release.
            stop.set()
            thread.join()
            child.stdin.close()
            child.wait()
            print(f"Windows power samples: {monitor.samples}, last state: {monitor.value}", file=sys.stderr)
    return child.returncode
