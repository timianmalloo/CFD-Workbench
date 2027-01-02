"""Runs one share of the Desktop harness on a hosted Windows runner (GV r3j, Ruling 436). The laptop runs it whole instead.

  ci_desktop.py run <out> <share> <count>   every count-th suite, one at a time, then this share of the serial tail; share 1
                                            first runs the checks before the suites, and the theme matrix
  ci_desktop.py --self-test

First it sets the largest screen that the runner has, and Windows animations on, as on a person's machine. The timed checks
print SKIP there (CFD_HOSTED_RUN, tests/laptop-checks.txt). A suite over CHILD_LIMIT_S is stopped and red. The limit ends
a hang and judges no speed: a hosted machine can be 70 % slower than the one before it, so it has twice the limit of the laptop here. The last
lines name the longest suite with what it left of the limit, and each suite that the laptop's own limit would have stopped.
Each mode writes its whole output to <out>/<mode>.log; <out>/checks.json is what tools/ci_whole_run.py reads.
"""
import ctypes
import json
import math
import os
from pathlib import Path
import platform
import re
import struct
import subprocess
import sys
import tempfile
import time

import ci_whole_run

ROOT = Path(__file__).resolve().parents[1]
EXE = ROOT / "tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
SOURCE = ROOT / "tests/CfdWorkbench.Desktop.Tests/WorkbenchTests.cs"
BEFORE = "--theme-evidence"
LAPTOP_LIMIT_S = 120   # DesktopChecks.ChildLimitSeconds
CHILD_LIMIT_S = 240    # on a hosted machine, ours: run 53318417749 stopped three sound suites at 120 s


def mode_list(text, name):
    body = re.search(rf"static readonly string\[\] {name} =\s*\[(.*?)\];", text, re.S)[1]
    return [value.strip('"') if value.startswith('"') else re.search(rf'const string {value} = "([^"]+)"', text)[1]
            for value in re.findall(r'"--[^"]+"|\b[A-Z]\w+Mode\b', body)]


def all_modes():
    """(the parallel suites, the serial tail) of the harness."""
    text = SOURCE.read_text(encoding="utf-8-sig")
    return mode_list(text, "SuiteModes"), mode_list(text, "TailModes")


def scale_modes():
    """The modes that open windows: each prints its scale line, or the harness is red (WorkbenchTests.cs)."""
    return mode_list(SOURCE.read_text(encoding="utf-8-sig"), "ScaleModes")


def share_of(suites, tail, share, count):
    return ([BEFORE] if share == 1 else []) + suites[share - 1::count] + tail[share - 1::count]


def prepare_screen():
    from ctypes import wintypes

    user = ctypes.windll.user32
    user.SetProcessDPIAware()
    # DEVMODEW, 220 bytes: dmSize at 68, dmFields at 72, dmBitsPerPel at 168, dmPelsWidth at 172, dmPelsHeight at 176.
    def mode(index):
        data = (ctypes.c_ubyte * 220)()
        wintypes.WORD.from_buffer(data, 68).value = 220
        return data if user.EnumDisplaySettingsW(None, index, data) else None

    def field(data, offset):
        return wintypes.DWORD.from_buffer(data, offset)

    sizes, index = {}, 0
    while (data := mode(index)) is not None:
        if field(data, 168).value == 32:
            sizes[field(data, 172).value, field(data, 176).value] = data
        index += 1
    if sizes:
        data = sizes[max(sizes, key=lambda size: size[0] * size[1])]
        field(data, 72).value = 0x80000 | 0x100000   # the width and the height
        user.ChangeDisplaySettingsW(data, 0)
        time.sleep(3)
    user.SystemParametersInfoW(0x1043, 0, ctypes.c_void_p(1), 3)   # SPI_SETCLIENTAREAANIMATION
    on = wintypes.BOOL()
    user.SystemParametersInfoW(0x1042, 0, ctypes.byref(on), 0)
    size = (user.GetSystemMetrics(0), user.GetSystemMetrics(1))
    print(f"SCREEN {size[0]}x{size[1]} dpi {user.GetDpiForSystem()} animations {bool(on.value)}", flush=True)
    return size


def exe_processor(data):
    """The processor that a Windows program is built for, from its PE header: the process runs as that."""
    at = struct.unpack_from("<I", data, 0x3C)[0]
    return {0x8664: "x64", 0xAA64: "arm64"}.get(struct.unpack_from("<H", data, at + 4)[0]) if data[at:at + 4] == b"PE\0\0" else None


def read_log(text):
    names = {verdict: [] for verdict in ("PASS", "FAIL", "SKIP")}
    left, partition = [], None
    for line in text.splitlines():
        found = re.match(r"(PASS|FAIL|SKIP) (\S+)(.*)", line)
        if found:
            names[found[1]].append(found[2])
            if found[1] == "SKIP" and found[3].strip() == "laptop-only":
                left.append(found[2])
        elif found := re.match(r"PARTITION (\d+)/(\d+) of (\d+) checks", line):
            partition = [int(found[1]), int(found[2]), int(found[3])]
    return names, left, partition


def judged(mode, text, code, scaled):
    """What the log of a mode says. `scaled` are the modes that must print their scale line."""
    names, left, partition = read_log(text)
    base = mode.split(" ")[0]
    scale = re.search(rf"^SCALE_CONTEXT mode={re.escape(base[2:])} ", text, re.M) is not None
    return {"mode": mode, "names": names["PASS"] + names["FAIL"] + names["SKIP"], "left": left, "partition": partition, "scale": scale,
            "red": bool(code or names["FAIL"] or not names["PASS"] or (base in scaled and not scale))}, names


def run_bounded(command, log, environment, limit):
    """(exit status, was it stopped at the limit). Its whole process tree ends with it."""
    with log.open("wb") as stream:
        child = subprocess.Popen(command, cwd=ROOT, env=environment, stdout=stream, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL)
        try:
            return child.wait(limit), False
        except subprocess.TimeoutExpired:
            if os.name == "nt":
                subprocess.run(["taskkill", "/T", "/F", "/PID", str(child.pid)], capture_output=True, check=False)
            else:
                child.kill()   # the self-test on Linux; the harness runs on Windows alone
            return child.wait(), True


def tenths_up(seconds):
    """Never down: 120.04 s is over 120 s, and it is named so."""
    return math.ceil(round(seconds * 10, 6)) / 10


def times(results):
    """The closing lines about time."""
    longest = max(results, key=lambda result: result["seconds"])
    lines = [f"LONGEST {longest['mode']} {longest['seconds']} s of {CHILD_LIMIT_S} s, {CHILD_LIMIT_S - longest['seconds']:.1f} s left"]
    return lines + [f"SLOW {result['mode']} {result['seconds']} s: over the {LAPTOP_LIMIT_S} s of the laptop" for result in results if result["seconds"] > LAPTOP_LIMIT_S]


def run_mode(mode, out):
    log = out / (re.sub(r"[^A-Za-z0-9]+", "-", mode).strip("-") + ".log")
    environment = {key: value for key, value in os.environ.items() if not key.startswith("CFD_")} | {"CFD_HOSTED_RUN": "1"}
    began = time.monotonic()
    code, stopped = run_bounded([EXE, "--harness", *mode.split(" ")], log, environment, CHILD_LIMIT_S)
    text = log.read_text(encoding="utf-8", errors="replace")
    result, names = judged(mode, text, code or stopped, scale_modes())
    seconds = tenths_up(time.monotonic() - began)
    print(f"MODE {mode} exit {code} {seconds} s pass={len(names['PASS'])} fail={len(names['FAIL'])} skip={len(names['SKIP'])}"
          + (f" STOPPED at {CHILD_LIMIT_S} s" if stopped else "") + (" RED" if result["red"] else "")
          + ("" if result["scale"] else " no SCALE_CONTEXT line"), flush=True)
    if names["FAIL"]:
        print("\n".join(line[:400] for line in text.splitlines() if line.startswith("FAIL ")), flush=True)
    return result | {"seconds": seconds}


def self_test():
    suites, tail = all_modes()
    problems = []
    if len(suites) < 50 or len(tail) < 10 or len(set(suites + tail)) != len(suites + tail):
        problems.append(f"the mode lists were not read: {len(suites)} and {len(tail)}")
    if sorted(mode for share in range(1, 9) for mode in share_of(suites, tail, share, 8)) != sorted([BEFORE] + suites + tail):
        problems.append("the shares are not each mode once")
    names, left, partition = read_log("PASS A\nCOST A 1\nSKIP B laptop-only\nSKIP C live only\nFAIL D x\nPARTITION 2/3 of 9 checks\n")
    if (names, left, partition) != ({"PASS": ["A"], "FAIL": ["D"], "SKIP": ["B", "C"]}, ["B"], [2, 3, 9]):
        problems.append(f"a log was misread: {names} {left} {partition}")
    said = "SCALE_CONTEXT mode=a scale=1.5\nPASS A\n"
    for mode, text, code, wanted in (("--a --part=1/2", said, 0, False), ("--a", "PASS A\n", 0, True), ("--b", "PASS A\n", 0, False),
                                     ("--a", said.replace("mode=a ", "mode=ab "), 0, True), ("--b", "PASS A\n", 1, True), ("--b", "SKIP A x\n", 0, True)):
        if judged(mode, text, code, ["--a"])[0]["red"] != wanted:
            problems.append(f"mode {mode} with exit {code} and {text!r} is not red={wanted}")
    unknown = sorted(set(scale_modes()) - {mode.split(" ")[0] for mode in suites + tail})
    if len(scale_modes()) < 20 or unknown:
        problems.append(f"ScaleModes was not read, or names modes that no list has: {unknown}")
    for machine, wanted in ((0x8664, "x64"), (0xAA64, "arm64"), (0x14C, None)):
        made = b"MZ".ljust(0x3C, b"\0") + struct.pack("<I", 0x40) + b"PE\0\0" + struct.pack("<H", machine)
        if exe_processor(made) != wanted:
            problems.append(f"machine {machine:#x} was read as {exe_processor(made)}")
    # A planted hang: every check it printed is green, and it still ends, stopped and red. One that ends by itself is not stopped.
    with tempfile.TemporaryDirectory() as scratch:
        for label, code_text, limit, wanted in (("a hang", "import time; print('PASS A', flush=True); time.sleep(600)", 3, True), ("a run that ends", "print('PASS A')", 60, False)):
            log, began = Path(scratch) / "log", time.monotonic()
            code, stopped = run_bounded([sys.executable, "-c", code_text], log, dict(os.environ), limit)
            text = log.read_text(encoding="utf-8")
            if stopped != wanted or "PASS A" not in text or judged("--b", text, code or stopped, [])[0]["red"] != wanted or time.monotonic() - began > 60:
                problems.append(f"{label}: exit {code}, stopped={stopped}, {text!r}, {time.monotonic() - began:.0f} s")
    if [tenths_up(seconds) for seconds in (120, 120.04, 119.96)] != [120, 120.1, 120]:
        problems.append("a time over the limit is told as the limit")
    said = times([{"mode": "--a", "seconds": 200.5}, {"mode": "--b", "seconds": 119.0}, {"mode": "--c", "seconds": 121.0}])
    if said != ["LONGEST --a 200.5 s of 240 s, 39.5 s left", "SLOW --a 200.5 s: over the 120 s of the laptop", "SLOW --c 121.0 s: over the 120 s of the laptop"]:
        problems.append(f"the times are told as {said}")
    for line in problems:
        print("ci_desktop self-test: " + line)
    print(f"ci_desktop self-test: {len(suites)} suites, {len(tail)} of the tail, {len(problems)} problems")
    return 1 if problems else 0


def main(arguments):
    if arguments == ["--self-test"]:
        return self_test()
    if len(arguments) != 4 or arguments[0] != "run":
        print(__doc__)
        return 2
    out, began = Path(arguments[1]), time.monotonic()
    out.mkdir(parents=True, exist_ok=True)
    if prepare_screen()[0] < 1920:
        print("the screen is under 1920 pixels wide")
        return 1
    modes = share_of(*all_modes(), int(arguments[2]), int(arguments[3]))
    results = [run_mode(mode, out) for mode in modes]
    red = [result["mode"] for result in results if result["red"]]
    (out / "checks.json").write_text(json.dumps({"seconds": round(time.monotonic() - began), "source": ci_whole_run.this_run(), "arch": {"machine": ci_whole_run.processor(platform.machine()), "Desktop": exe_processor(EXE.read_bytes())}, "projects": {}, "python": 0, "desktop": results}), encoding="utf-8", newline="\n")
    print("\n".join(times(results)))
    print(f"DESKTOP-SHARE {len(results)} modes, red: {red or 'none'}")
    return 1 if red or not results else 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main(sys.argv[1:]))
