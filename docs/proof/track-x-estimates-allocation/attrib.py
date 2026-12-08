"""Track X (README section 2): attribute WingEstimates.From's allocation on track T's free frames. Usage: est-attrib.py <log>...
Pairs each 'PROBE-FRAME held=0' line with the preview EST-PROBE line printed since the previous PROBE-FRAME line."""
import re
import sys
from pathlib import Path

KINDS = [("Values ndu triangle", 1), ("Values array", 2), ("Evaluate ndu triangle", 4), ("Evaluate jet arrays", 5),
         ("GaussLegendre tables", 7), ("Adaptive orders array", 9)]
frames = []
for log in sys.argv[1:]:
    pending = []
    for line in Path(log).read_text(encoding="utf-8", errors="replace").splitlines():
        if line.startswith("EST-PROBE basis=preview"):
            pending.append(line)
        elif line.startswith("PROBE-FRAME"):
            if line.startswith("PROBE-FRAME held=0") and pending:
                region = re.search(r"ctl\.estimates=[\d.]+/(\d+)/(\d+)", line)
                frames.append((int(region.group(1)) if region else None, int(region.group(2)) if region else 0, pending))
            pending = []
if not frames:
    print("not recorded")
    sys.exit(1)
n = len(frames)
multi = sum(1 for f in frames if len(f[2]) != 1 or f[1] != 1)
print(f"free frames {n}; frames with other than one estimate {multi}")
region_mean = sum(f[0] for f in frames if f[0] is not None) / n
parts, totals, overheads, calls = {}, 0, 0, [0] * 10
for _, _, lines in frames:
    head, _, tail = lines[-1].partition(" | ")
    totals += int(re.search(r"total=(\d+)", head).group(1))
    overheads += int(re.search(r"overhead=(\d+)", head).group(1))
    for item in filter(None, tail.split(";")):
        name, _, values = item.partition("=")
        numbers = [int(v) for v in values.split(",")]
        acc = parts.setdefault(name, [0] * 11)
        for i, v in enumerate(numbers):
            acc[i] += v
        for i in range(10):
            calls[i] += numbers[1 + i]
total, overhead = totals / n, overheads / n
print(f"ctl.estimates region mean {region_mean / 1e6:.3f} MB; From total (probe excluded) {total / 1e6:.3f} MB; probe overhead {overhead / 1e3:.1f} KB")
summed = sum(acc[0] for acc in parts.values()) / n
print(f"sum of parts {summed / 1e6:.3f} MB against total {total / 1e6:.3f} MB ({100 * (summed - total) / total:+.2f} %)")
print("| part | MB | share | " + " | ".join(k for k, _ in KINDS) + " | other (closures, lists, parse) |")
print("|---|---|---|" + "---|" * (len(KINDS) + 1))
for name, acc in parts.items():
    kinds = [acc[1 + i] / n for _, i in KINDS]
    other = acc[0] / n - sum(kinds)
    print(f"| {name} | {acc[0] / n / 1e6:.3f} | {100 * acc[0] / n / total:.1f} % | " + " | ".join(f"{k / 1e6:.3f}" for k in kinds) + f" | {other / 1e6:.3f} |")
kinds_all = {k: sum(acc[1 + i] for acc in parts.values()) / n for k, i in KINDS}
for k, v in kinds_all.items():
    print(f"  {k}: {v / 1e6:.3f} MB ({100 * v / total:.1f} %)")
print(f"  other: {(total - sum(kinds_all.values())) / 1e6:.3f} MB")
print(f"per frame: Values calls {calls[0] / n:.0f} ({(calls[1] + calls[2]) / max(calls[0], 1):.0f} B each), "
      f"Evaluate calls {calls[3] / n:.0f} ({(calls[4] + calls[5]) / max(calls[3], 1):.0f} B each), "
      f"Gauss calls {calls[6] / n:.0f}, Adaptive calls {calls[8] / n:.0f}")
