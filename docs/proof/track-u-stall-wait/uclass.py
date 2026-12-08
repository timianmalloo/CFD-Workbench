"""Track U: classify PROBE stall lines by the D10 rule, and test the run rate against track P's with Fisher's exact test.

usage: uclass.py [--runs N --stalled-runs K] <log>...
Order: GC (gc_pause >= 50 % of the overrun), lock (lock_wait >= 50 %), render (runjobs >= 50 %), then the UI-thread samples
(>= 3, else "other (unsampled)"): Ready+Standby >= 50 % -> ready/starved; Wait >= 50 % -> wait(<top reason>); else other.
Fewer than 5 stalls: "not classified". With --runs/--stalled-runs, two-sided Fisher p against P's 5/10 and 2/16.
"""
import argparse
import math
import re
from collections import Counter

LINE = re.compile(r'^PROBE stall gesture="(?P<g>[^"]+)" frame=(?P<i>\d+) wall=(?P<wall>[\d.]+) entry=(?P<entry>[\d.]+) '
                  r'base_wall=(?P<bw>[\d.]+) cpu=(?P<cpu>[-\d.]+) base_cpu=(?P<bc>[-\d.]+) gc_pause=(?P<gc>[\d.]+) .*'
                  r'lock_wait=(?P<lock>[\d.]+) lock_cont=(?P<cont>\d+) runjobs=(?P<rj>[\d.]+) layout=(?P<lay>[\d.]+) '
                  r'samples=(?P<n>\d+) span=(?P<span>\S+) states=(?P<states>\S+) control=(?P<ctl>\S+)')


def classify(m: re.Match) -> tuple[str, str]:
    overrun = float(m["wall"]) - float(m["bw"])
    shares = {k: float(m[k]) / overrun for k in ("gc", "lock", "rj")}
    detail = f"gc {shares['gc']:.0%} lock {shares['lock']:.0%} runjobs {shares['rj']:.0%}"
    if shares["gc"] >= 0.5:
        return "GC", detail
    if shares["lock"] >= 0.5:
        return "lock", detail
    if shares["rj"] >= 0.5:
        return "render", detail
    states = Counter()
    if m["states"] != "none":
        for item in m["states"].split(","):
            key, count = item.rsplit(":", 1)
            states[key] = int(count)
    n = sum(states.values())
    if n < 3:
        return "other (unsampled)", detail
    ready = states["Ready"] + states["Standby"]
    waits = Counter({k: v for k, v in states.items() if k.startswith("Wait.")})
    if ready / n >= 0.5:
        return "ready/starved", detail
    if sum(waits.values()) / n >= 0.5:
        return f"wait({waits.most_common(1)[0][0][5:]})", detail
    return "other", detail


def fisher_two_sided(a: int, n1: int, c: int, n2: int) -> float:
    """Two-sided Fisher exact p for a/n1 vs c/n2 (sum of tables no more likely than the observed one)."""
    k, n = a + c, n1 + n2

    def p(x: int) -> float:
        return math.comb(n1, x) * math.comb(n2, k - x) / math.comb(n, k)

    observed = p(a)
    return min(1.0, sum(p(x) for x in range(max(0, k - n2), min(k, n1) + 1) if p(x) <= observed * (1 + 1e-9)))


ap = argparse.ArgumentParser()
ap.add_argument("logs", nargs="+")
ap.add_argument("--runs", type=int)
ap.add_argument("--stalled-runs", type=int)
args = ap.parse_args()
classes = []
for path in args.logs:
    with open(path, encoding="utf-8", errors="replace") as handle:
        for line in handle:
            m = LINE.match(line.strip())
            if not m:
                continue
            cls, detail = classify(m)
            classes.append(cls)
            print(f"{path.replace(chr(92), '/').rsplit('/', 1)[-1]} {m['g']} frame {m['i']}: wall {m['wall']} entry {m['entry']} "
                  f"base {m['bw']} overrun {float(m['wall']) - float(m['bw']):.1f} | {detail} | lock_cont {m['cont']} "
                  f"layout {m['lay']} | samples {m['n']} span {m['span']} {m['states']} | control {m['ctl']} -> {cls}")
counts = Counter(classes)
n = len(classes)
shares = ", ".join(f"{k} {v}/{n} ({v / n:.0%})" for k, v in counts.most_common()) if n else "none"
print(f"STALLS n={n}: {shares} -> {counts.most_common(1)[0][0] if n >= 5 else 'not classified'}")
if args.runs:
    k = args.stalled_runs
    for name, a, n1 in (("P probe on", 5, 10), ("P probe off", 2, 16)):
        print(f"RATE {k}/{args.runs} vs {name} {a}/{n1}: two-sided Fisher p = {fisher_two_sided(k, args.runs, a, n1):.4f}")
