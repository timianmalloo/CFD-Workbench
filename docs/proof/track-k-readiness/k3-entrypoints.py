"""Which Desktop source files can start an off-thread direct command? Finds the WorkbenchController members whose body
calls RunDirectCommandAsync or ApplySectionStepAsync (transitively, within the controller), then lists every other
src file that calls one of those members."""
import re
import sys
from pathlib import Path

src = Path(sys.argv[1])
ctl = (src / "WorkbenchController.cs").read_text(encoding="utf-8").splitlines()
member = re.compile(r"^    (public|private|internal|protected)[^=;]*?\b(\w+)\s*(<[^>]*>)?\(")
bodies, name = {}, None
for line in ctl:
    m = member.match(line)
    if m:
        name = m.group(2)
        bodies.setdefault(name, [])
    if name:
        bodies[name].append(line)
reach = {"RunDirectCommandAsync", "ApplySectionStepAsync"}
changed = True
while changed:
    changed = False
    for n, body in bodies.items():
        if n in reach:
            continue
        text = "\n".join(body[1:])
        if any(re.search(rf"\b{r}\(", text) for r in reach):
            reach.add(n)
            changed = True
public = sorted(n for n in reach if any(l.startswith("    public") for l in bodies.get(n, [])[:1]))
print("PUBLIC ENTRY POINTS:", " ".join(public))
for path in sorted(src.rglob("*.cs")):
    if path.name == "WorkbenchController.cs":
        continue
    text = path.read_text(encoding="utf-8")
    used = sorted(n for n in public if re.search(rf"\.{n}\(", text))
    if used:
        print(f"{path.relative_to(src)}: {' '.join(used)}")
