"""Track M: byte-compare two pane captures. The one wall-clock text (a slice status "in N ms") is masked and counted; nothing else is."""
import re
import sys

MASK = re.compile(r"(display points in )\d+( ms)")
a, b = (open(p, encoding="utf-8").read().split("\n") for p in sys.argv[1:3])
masked = sum(1 for line in a if MASK.search(line))
na, nb = ([MASK.sub(r"\1<ms>\2", l) for l in x] for x in (a, b))
diffs = [(i + 1, x, y) for i, (x, y) in enumerate(zip(na, nb)) if x != y]
estimates = sum(1 for l in a if l.startswith("estimate "))
frames = sum(1 for l in a if l.startswith("== "))
print(f"lines {len(a)} vs {len(b)}; frames {frames}; estimate-bit lines {estimates}; masked timing lines {masked}; differing lines {len(diffs)}")
for d in diffs[:10]:
    print(d)
sys.exit(0 if not diffs and len(a) == len(b) else 1)
