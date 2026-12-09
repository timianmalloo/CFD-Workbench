#!/usr/bin/env python3
"""GUIDED-SPEC-IDS (W4 item 7): every Given-clause id in docs/specs/guided-ai-assistant.md A7 has a story->check row that
names a Desktop check; a named Core/Analysis check exists in the test sources; a Desktop check exists in the Desktop test
sources unless its cell says "(pending E)". --self-test plants each failure and requires it to be caught."""
import pathlib
import re
import sys

# cp1252 console guard (pack-doctor.py): print never raises on a non-ASCII spec line.
for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT =pathlib.Path(__file__).resolve().parents[1]
SPEC = ROOT / "docs" / "specs" / "guided-ai-assistant.md"
ID = re.compile(r"\*\*`(GAI-\d\d[a-z])` Given\*\*")
ROW = re.compile(r"^\| (GAI-\d\d[a-z]) \| ([^|]*) \| ([^|]*) \| ([^|]*) \|$", re.M)
PENDING = "(pending E)"


def check_names(project):
    names = set()
    for path in (ROOT / "tests" / project).glob("*.cs"):
        names.update(re.findall(r'Check\("([A-Za-z0-9_]+)"', path.read_text(encoding="utf-8")))
    return names


def problems(text, core, desktop):
    found = []
    ids = ID.findall(text)
    rows = {m.group(1): (m.group(3).strip(), m.group(4).strip()) for m in ROW.finditer(text)}
    if not ids:
        found.append("no Given-clause ids in A7")
    for gid in ids:
        if gid not in rows:
            found.append(f"{gid}: no story->check row")
            continue
        unit, ui = rows[gid]
        # A cell names one check or several, comma-separated (track D2 adds the engine and service checks beside D's).
        for name in [n.strip() for n in unit.split(",")] if unit not in ("—", "") else []:
            if name not in core:
                found.append(f"{gid}: Core/Analysis check '{name}' does not exist")
        name = ui.replace(PENDING, "").strip()
        if not name:
            found.append(f"{gid}: no Desktop check named")
        elif PENDING not in ui and name not in desktop:
            found.append(f"{gid}: Desktop check '{name}' does not exist")
    for gid in rows:
        if gid not in ids:
            found.append(f"{gid}: row with no Given clause")
    return found


def self_test():
    good = ("- **`GAI-01a` Given** x\n| GAI-01a | F1 | CoreA | DeskA |\n")
    core, desk = {"CoreA"}, {"DeskA"}
    assert problems(good, core, desk) == [], problems(good, core, desk)
    planted = {
        "no row": "- **`GAI-01a` Given** x\n",
        "no desktop": "- **`GAI-01a` Given** x\n| GAI-01a | F1 | CoreA |  |\n",
        "missing core": "- **`GAI-01a` Given** x\n| GAI-01a | F1 | CoreB | DeskA |\n",
        "missing second core": "- **`GAI-01a` Given** x\n| GAI-01a | F1 | CoreA, CoreB | DeskA |\n",
        "missing desktop": "- **`GAI-01a` Given** x\n| GAI-01a | F1 | CoreA | DeskB |\n",
        "orphan row": "- **`GAI-01a` Given** x\n| GAI-01a | F1 | CoreA | DeskA |\n| GAI-02a | F1 | CoreA | DeskA |\n",
    }
    for label, text in planted.items():
        if not problems(text, core, desk):
            raise SystemExit(f"GUIDED-SPEC-IDS self-test: planted '{label}' was not caught")
    assert problems("- **`GAI-01a` Given** x\n| GAI-01a | F1 | CoreA | DeskB (pending E) |\n", core, desk) == []
    print("guided spec ids self-test ok: 6 planted shapes caught")


def main():
    if "--self-test" in sys.argv:
        self_test()
        return
    core = check_names("CfdWorkbench.Core.Tests") | check_names("CfdWorkbench.Analysis.Tests")
    found = problems(SPEC.read_text(encoding="utf-8"), core, check_names("CfdWorkbench.Desktop.Tests"))
    if found:
        raise SystemExit("GUIDED-SPEC-IDS:\n  " + "\n  ".join(found))
    print(f"guided spec ids ok: {len(ID.findall(SPEC.read_text(encoding='utf-8')))} Given clauses mapped")


if __name__ == "__main__":
    main()
