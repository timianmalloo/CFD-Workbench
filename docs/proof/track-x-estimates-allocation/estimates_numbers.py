#!/usr/bin/env python3
"""Track X numbers (README section 1): estimates p95, GC pause and bytes per free frame, before and after.

Usage: python estimates_numbers.py <log dir>
Reads {before,after}-perf-{1,2,3}.log (track S's alone.sh, probe off) for estimates_p95, and
{before,after}-gc-{1,2,3}.log (track T's probe on) for the per-run mean GC pause and allocated bytes over free frames.
Free and held p95 come from track S's p95.py over the same perf logs. A missing log or line prints "not recorded".
"""
import re
import statistics
import sys
from pathlib import Path

ESTIMATES = re.compile(r"MEASURE plan held-drag frame ms \(warm\):.*?estimates_p95 ([\d.]+)")


def per_run(folder: Path, tag: str, kind: str):
    values = []
    for run in (1, 2, 3):
        path = folder / f"{tag}-{kind}-{run}.log"
        text = path.read_text(encoding="utf-8", errors="replace") if path.exists() else ""
        if kind == "perf":
            match = ESTIMATES.search(text)
            if match is None:
                return None
            values.append({"estimates p95 ms": float(match.group(1))})
            continue
        free = [line for line in text.splitlines() if line.startswith("PROBE-FRAME held=0")]
        if not free:
            return None
        pause = [float(re.search(r"gcpause=([\d.]+)", line).group(1)) for line in free]
        alloc = [int(re.search(r"alloc=(\d+)", line).group(1)) for line in free]
        estimates = [int(m.group(1)) for line in free if (m := re.search(r"ctl\.estimates=[\d.]+/(\d+)/", line))]
        values.append({"GC pause ms per free frame": statistics.fmean(pause),
                       "MB allocated per free frame": statistics.fmean(alloc) / 1e6,
                       "estimate MB per free frame": statistics.fmean(estimates) / 1e6 if estimates else float("nan")})
    return values


folder = Path(sys.argv[1])
status = 0
for kind in ("perf", "gc"):
    before, after = per_run(folder, "before", kind), per_run(folder, "after", kind)
    if before is None or after is None:
        print(f"{kind}: not recorded")
        status = 1
        continue
    for key in before[0]:
        b, a = [run[key] for run in before], [run[key] for run in after]
        spread = max(b) - min(b)
        gain = statistics.median(b) - statistics.median(a)
        verdict = "gain claimed" if gain > spread else "no gain claimed"
        print(f"{key}: before {' / '.join(f'{v:.2f}' for v in b)} (median {statistics.median(b):.2f}, spread {spread:.2f}); "
              f"after {' / '.join(f'{v:.2f}' for v in a)} (median {statistics.median(a):.2f}); gain {gain:.2f} -> {verdict}")
sys.exit(status)
