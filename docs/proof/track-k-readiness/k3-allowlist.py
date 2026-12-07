"""Track K3: print the SETTLE-BEFORE-OFF-THREAD-COMMIT allowlist as a Markdown table. The allowlist is the set of
`// settle-only: <reason>` notes in the Desktop test files; each marks a ruled-out site of the widened source scan
(`GroupDragTests.SettleOnlySites`). Usage: python k3-allowlist.py <tests dir>"""
import re
import sys
from pathlib import Path

NOTE = re.compile(r"//\s*settle-only:\s*(.+)$")
rows = []
for path in sorted(Path(sys.argv[1]).glob("*.cs")):
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        match = NOTE.search(line)
        if match and not line.lstrip().startswith("///") and '@"' not in line:   # skip the doc comment and the scan's own regex
            rows.append(f"| `{path.name}` | {number} | ruled out | {match.group(1).strip()} |")
print("| file | line | verdict | reason |\n|---|---|---|---|")
print("\n".join(rows))
print(f"\n{len(rows)} ruled-out sites in {len({row.split('`')[1] for row in rows})} files.")
