#!/usr/bin/env python3
"""What the local app record costs the app (FR-006, slice 1).

1. In one process: the time to start a record, to queue a line and to end the record, on the calling thread
   (the harness probe `--startup-failure-probe=cost`).
2. In pairs: the product's smoke start with the record on and with the `off` file, spawn to window opened and
   spawn to exit. The order alternates, and the first pair is a warm-up that is not counted.

Usage, from the repository root after a Release build of tests/CfdWorkbench.Desktop.Tests:
    python docs/proof/local-app-record/measure.py lines
    python docs/proof/local-app-record/measure.py starts [pairs]
`starts` opens a real window for a moment. Its on and off starts alternate, so load on the machine reaches both alike.
"""
import os
from pathlib import Path
import statistics
import subprocess
import sys
import tempfile
import time

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        _stream.reconfigure(encoding="utf-8", errors="replace")

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / "tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"


def start(folder: Path) -> tuple[float, float]:
    """Milliseconds from spawn to the window-opened mark, and to a clean exit."""
    env = dict(os.environ, CFDW_STARTUP_SMOKE="1", CFDW_APP_RECORD_DIR=str(folder))
    began = time.perf_counter()
    child = subprocess.Popen(["dotnet", str(OUT / "CfdWorkbench.Desktop.dll")], env=env, stderr=subprocess.PIPE,
                             stdout=subprocess.DEVNULL, text=True, encoding="utf-8", errors="replace")
    opened = None
    for line in child.stderr:
        if opened is None and "window-opened" in line:
            opened = (time.perf_counter() - began) * 1000
    code = child.wait(60)
    if code != 0 or opened is None:
        raise SystemExit(f"smoke start failed: exit {code}, opened {opened}")
    return opened, (time.perf_counter() - began) * 1000


def main(argv: list[str]) -> int:
    if not argv or argv[0] not in ("lines", "starts"):
        print(__doc__)
        return 2
    pairs = int(argv[1]) if len(argv) > 1 else 12
    with tempfile.TemporaryDirectory(prefix="cfdw-record-cost-") as scratch:
        base = Path(scratch)
        if argv[0] == "lines":
            env = dict(os.environ, CFDW_APP_RECORD_DIR=str(base / "cost"))
            return subprocess.run([str(OUT / "CfdWorkbench.Desktop.Tests.exe"), "--harness", "--startup-failure-probe=cost"],
                                  env=env).returncode
        on, off = base / "on", base / "off"
        off.mkdir()
        (off / "off").write_text("", encoding="utf-8")
        times: dict[Path, list[tuple[float, float]]] = {on: [], off: []}
        for index in range(pairs + 1):
            for folder in ((on, off) if index % 2 else (off, on)):
                taken = start(folder)
                if index:
                    times[folder].append(taken)
        lines = (on / "app-record.jsonl").read_text(encoding="utf-8").splitlines()
        print(f"record on: {len(lines)} lines; record off: {sorted(p.name for p in off.iterdir())}")
        for position, name in enumerate(("window-opened", "exit")):
            differences = [a[position] - b[position] for a, b in zip(times[on], times[off])]
            for label, folder in (("on", on), ("off", off)):
                values = [t[position] for t in times[folder]]
                print(f"MEASURE start {name} {label} n={len(values)} median_ms={statistics.median(values):.0f} "
                      f"min_ms={min(values):.0f} max_ms={max(values):.0f}")
            quarter = statistics.quantiles(differences, n=4)
            print(f"MEASURE start {name} on-minus-off median_ms={statistics.median(differences):.1f} "
                  f"quartiles_ms={quarter[0]:.1f}..{quarter[2]:.1f}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
