"""Check that the quoted words of each evidence row stand on the cited lines, and count verdicts."""
import collections
import pathlib
import re
import sys

root = pathlib.Path(sys.argv[1])
text = (root / "docs/proof/foildsl-expressiveness/README.md").read_text(encoding="utf-8")
bad = 0
ids = []
for line in text.splitlines():
    if not re.match(r"\| E\d+ \|", line):
        continue
    cells = [c.strip().replace("\\|", "|") for c in re.split(r"(?<!\\)\|", line)[1:-1]]
    ids.append(cells[0])
    path, span = re.fullmatch(r"`(.+):([\d-]+)`", cells[2]).groups()
    first, _, last = span.partition("-")
    lines = (root / path).read_text(encoding="utf-8").splitlines()[int(first) - 1:int(last or first)]
    if cells[3][1:-1] not in "\n".join(lines):
        bad += 1
        print("MISS", cells[0], cells[2], cells[3])
used = set(re.findall(r"\bE\d+\b", text.split("## Evidence register")[0]))
print("rows", len(ids), "misses", bad, "undefined", sorted(used - set(ids)), "unused", sorted(set(ids) - used))
table = text.split("## The table")[1].split("## Extensions that would hold it\n")[0]
verdicts = collections.Counter()
for line in table.splitlines():
    if re.match(r"\| \d", line):
        cells = re.split(r"(?<!\\)\|", line)[1:-1]
        assert len(cells) == 8, cells[0]
        verdicts[re.search(r"\*\*(.+?)\*\*", cells[5]).group(1)] += 1
print(dict(verdicts), sum(verdicts.values()))
sys.exit(1 if bad else 0)
