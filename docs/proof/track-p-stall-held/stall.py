"""Track P: classify the PROBE stall lines of the instrumented fan-out check by the C6 rule.

usage: stall.py <log>...
A stall line carries the frame's wall and UI-thread CPU, the median wall and CPU of the other frames of that gesture
(base_wall, base_cpu), and the GC pause delta. overrun = wall - base_wall. GC if gc_pause >= 50 % of the overrun; else our
own work if cpu - base_cpu >= 50 % of the overrun; else the scheduler. Fewer than 5 stalls: "not classified".
"""
import re
import sys
from collections import Counter

LINE = re.compile(r'^PROBE stall gesture="(?P<g>[^"]+)" frame=(?P<i>\d+) wall=(?P<wall>[\d.]+) entry=(?P<entry>[\d.]+) '
                  r'base_wall=(?P<bw>[\d.]+) cpu=(?P<cpu>[\d.]+) base_cpu=(?P<bc>[\d.]+) gc_pause=(?P<gc>[\d.]+) '
                  r'gen0=(?P<g0>\d+) gen1=(?P<g1>\d+) gen2=(?P<g2>\d+) (?P<rest>.*)$')
stalls = []
for path in sys.argv[1:]:
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            m = LINE.match(line.strip())
            if not m:
                continue
            wall, bw, cpu, bc, gc = (float(m[k]) for k in ("wall", "bw", "cpu", "bc", "gc"))
            overrun = wall - bw
            gc_share = gc / overrun
            cpu_share = (cpu - bc) / overrun
            cls = "GC" if gc_share >= 0.5 else "own work" if cpu_share >= 0.5 else "scheduler"
            stalls.append(cls)
            print(f"{path.rsplit('/', 1)[-1]} {m['g']} frame {m['i']}: wall {wall:.1f} (entry {m['entry']}) base {bw:.1f} "
                  f"overrun {overrun:.1f} | gc {gc:.1f} ({gc_share:.0%}) gen0/1/2 +{m['g0']}/+{m['g1']}/+{m['g2']} | "
                  f"cpu {cpu:.1f} base {bc:.1f} excess {cpu - bc:.1f} ({cpu_share:.0%}) | {m['rest']} -> {cls}")
counts = Counter(stalls)
n = len(stalls)
shares = ", ".join(f"{k} {v}/{n} ({v / n:.0%})" for k, v in counts.most_common()) if n else "none"
verdict = counts.most_common(1)[0][0] if n >= 5 else "not classified"
print(f"STALLS n={n}: {shares} -> {verdict}")
