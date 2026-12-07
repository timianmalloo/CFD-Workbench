"""Prototype of the SETTLE-BEFORE-OFF-THREAD-COMMIT source scan: an input (ClickEvent or Key ... Enter) followed by
only a settle before an assertion. Prints each flagged site and a per-file count."""
import re
import sys
from pathlib import Path

INPUT = re.compile(r"Button\.ClickEvent|Key\.Enter\b")
WAIT = re.compile(r"\bPump\(|\bWaitIdle\(|PumpToCompletion|\bawait\b|WaitFor\w*\(|\bClick\(")
SETTLE = re.compile(r"\bSettle\(|RunJobs\(|UpdateLayout\(")
ASSERT = re.compile(r"\bRequire\(|throw new|\bAssert\.|\bTrue\(|\bEqual\(")

root = Path(sys.argv[1])
total = 0
for path in sorted(root.glob("*.cs")):
    lines = path.read_text(encoding="utf-8").splitlines()
    flagged = []
    for i, line in enumerate(lines):
        if not INPUT.search(line) or line.strip().startswith("//"):
            continue
        settled = "rig.Key(" in line or "Settle(" in line[line.find("Enter"):] if "Enter" in line else False
        verdict = None
        for j in range(i + 1, min(i + 12, len(lines))):
            nxt = lines[j]
            if WAIT.search(nxt):
                verdict = "waits"
                break
            if INPUT.search(nxt):
                verdict = "next-input"
                break
            if SETTLE.search(nxt):
                settled = True
                continue
            if ASSERT.search(nxt):
                verdict = "settle-only" if settled else "no-wait"
                break
        if verdict in ("settle-only", "no-wait"):
            flagged.append((i + 1, verdict, line.strip()[:110]))
    if flagged:
        print(f"== {path.name}: {len(flagged)}")
        for n, v, text in flagged:
            print(f"  {n:5} {v:12} {text}")
        total += len(flagged)
print("TOTAL", total)
