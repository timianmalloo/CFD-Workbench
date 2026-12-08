#!/usr/bin/env python3
"""Track N2: the three load distributions from calibrate.sh's samples.txt.

Usage: python calibration-summary.py <samples.txt>

One value per READINESS-LOAD line (a Ruling 81 frame check) and per planted spinning frame (MEASURE line), grouped by
phase (idle, loaded = beside run-tests.sh, after = straight after run-tests.sh). Prints each phase's sorted values,
min / median / max, whether the idle and loaded ranges overlap, and the midpoint of the gap between them.
"""
import re
import statistics
import sys

load = re.compile(r"^(\w+) (\d+) \| (?:READINESS-LOAD (\S+)|MEASURE (ReadinessGate_SpinningFrame)) .*?load=([\d.]+)")
phases = {}
with open(sys.argv[1], encoding="utf-8", errors="replace") as handle:
    for line in handle:
        match = load.match(line)
        if match:
            phase, _, check, spin, value = match.groups()
            phases.setdefault(phase, []).append((float(value), "spin" if spin else check.split(":")[0]))
for phase in ("idle", "loaded", "after"):
    values = sorted(value for value, _ in phases.get(phase, []))
    frames = sorted(value for value, kind in phases.get(phase, []) if kind != "spin")
    if not values:
        print(f"{phase}: no samples")
        continue
    print(f"{phase}: n={len(values)} min={values[0]:.2f} median={statistics.median(values):.2f} max={values[-1]:.2f}"
          f" | frame checks only: n={len(frames)} max={frames[-1]:.2f}")
    print("  " + " ".join(f"{value:.2f}" for value in values))
quiet = [value for phase in ("idle", "after") for value, _ in phases.get(phase, [])]
loaded = [value for value, _ in phases.get("loaded", [])]
if quiet and loaded:
    if max(quiet) >= min(loaded):
        print(f"OVERLAP: quiet max {max(quiet):.2f} >= loaded min {min(loaded):.2f}; no threshold proposed")
    else:
        print(f"GAP: quiet max {max(quiet):.2f} < loaded min {min(loaded):.2f}; midpoint {(max(quiet) + min(loaded)) / 2:.2f}")
