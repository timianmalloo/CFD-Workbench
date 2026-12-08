#!/usr/bin/env python3
"""The D8 p95 rule over --perf-ceilings logs (docs/proof/track-s-planform-broadcast section 2).

Usage: python p95.py <log dir>   (reads before-perf-{1,2,3}.log and after-perf-{1,2,3}.log written by alone.sh)

For held and free: the median of the 3 per-run p95s, before and after; the spread (max - min) of the before runs; a
gain is claimed only when before-median minus after-median is larger than that spread. A missing log or line prints
"not recorded" and exits 1, never a number.
"""
import re
import statistics
import sys
from pathlib import Path

LINE = re.compile(r"MEASURE plan held-drag frame ms \(warm\): free n=\d+ p95 ([\d.]+) .*?held n=\d+ p95 ([\d.]+) ")


def p95s(folder: Path, tag: str) -> dict[str, list[float]] | None:
    found: dict[str, list[float]] = {"free": [], "held": []}
    for run in (1, 2, 3):
        path = folder / f"{tag}-perf-{run}.log"
        match = LINE.search(path.read_text(encoding="utf-8", errors="replace")) if path.exists() else None
        if match is None:
            print(f"{tag} run {run}: not recorded ({path})")
            return None
        found["free"].append(float(match.group(1)))
        found["held"].append(float(match.group(2)))
    return found


def main() -> int:
    folder = Path(sys.argv[1])
    before, after = p95s(folder, "before"), p95s(folder, "after")
    if before is None or after is None:
        return 1
    for kind in ("held", "free"):
        b, a = before[kind], after[kind]
        b_median, a_median, spread = statistics.median(b), statistics.median(a), max(b) - min(b)
        gain = b_median - a_median
        verdict = "claimed" if gain > spread else "no change shown"
        print(f"{kind}: before {b} median {b_median:.2f} spread {spread:.2f}; after {a} median {a_median:.2f}; "
              f"gain {gain:.2f} -> {verdict}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
