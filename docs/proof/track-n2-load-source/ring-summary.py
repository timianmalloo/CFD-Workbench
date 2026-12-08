#!/usr/bin/env python3
"""Track N2 evidence: summarize readiness ring logs (run-three.sh output) by check name.

Usage: python ring-summary.py <readiness-1.log> [<readiness-2.log> ...]

Prints, per ring: the FAIL and READINESS-MISS names and the PASS count; then every measured value that carries a budget
(`value_ms=X target_ms=Y`, or `READINESS-MEASURE <name> median X ms target Y ms`) with its worst value across the rings
and its share of the budget, marking NEAR at 85 % or more (plan track N, condition C5); then each READINESS-LOAD line.
"""
import re
import sys

value = re.compile(r"^READINESS (\S+) value_ms=([\d.]+) target_ms=([\d.]+)")
measure = re.compile(r"^READINESS-MEASURE (\S+) median ([\d.]+) ms target ([\d.]+) ms")
worst = {}
for index, path in enumerate(sys.argv[1:], start=1):
    with open(path, encoding="utf-8", errors="replace") as handle:
        lines = handle.read().splitlines()
    fails = [line.split()[1] for line in lines if line.startswith("FAIL ")]
    misses = [line.split()[1] for line in lines if line.startswith("READINESS-MISS ")]
    passes = sum(1 for line in lines if line.startswith("PASS "))
    print(f"ring {index}: PASS {passes} | FAIL {len(fails)} {' '.join(fails)} | MISS {len(misses)} {' '.join(misses)}")
    for line in lines:
        if line.startswith("READINESS-LOAD "):
            print(f"  ring {index}: {line}")
        match = value.match(line) or measure.match(line)
        if match:
            name, got, budget = match.group(1), float(match.group(2)), float(match.group(3))
            if name not in worst or got > worst[name][0]:
                worst[name] = (got, budget)
print("worst value against budget (all rings):")
for name, (got, budget) in sorted(worst.items(), key=lambda item: -item[1][0] / item[1][1]):
    share = got / budget
    print(f"  {'NEAR ' if share >= 0.85 else '     '}{name} worst={got:.2f} budget={budget:g} share={share:.0%}")
