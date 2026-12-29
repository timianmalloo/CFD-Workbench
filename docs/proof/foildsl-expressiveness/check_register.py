"""Check that the quoted words of each evidence row stand on the cited lines, and count the verdicts.

A green run proves only that. It does not prove that the words support the claim or the verdict.
Usage: py -3.15 docs/proof/foildsl-expressiveness/check_register.py <repository root>
"""
import collections
import pathlib
import re
import sys

VERDICTS = {"held", "approached with more stations", "approached with more control points", "not held", "not settled"}


def cells_of(line: str) -> list[str]:
    return [cell.strip().replace("\\|", "|") for cell in re.split(r"(?<!\\)\|", line)[1:-1]]


def check(root: pathlib.Path) -> tuple[list[str], str]:
    text = (root / "docs/proof/foildsl-expressiveness/README.md").read_text(encoding="utf-8")
    errors, ids = [], []
    for line in text.splitlines():
        if not re.match(r"\| E\d+ \|", line):
            continue
        cells = cells_of(line)
        ids.append(cells[0])
        match = re.fullmatch(r"`(.+):(\d+)(?:-(\d+))?`", cells[2]) if len(cells) == 4 else None
        if match is None or len(cells[3]) < 3:
            errors.append(f"{cells[0]}: the row does not read as id, claim, `path:line`, `words`")
            continue
        path = root / match[1]
        if not path.is_file():
            errors.append(f"{cells[0]}: no such file: {match[1]}")
            continue
        lines = path.read_text(encoding="utf-8").splitlines()[int(match[2]) - 1:int(match[3] or match[2])]
        if cells[3][1:-1] not in "\n".join(lines):
            errors.append(f"{cells[0]}: words not on {cells[2]}: {cells[3]}")
    if not ids:
        errors.append("the evidence register is empty")
    if len(ids) != len(set(ids)):
        errors.append("an evidence id is used twice")
    used = set(re.findall(r"\bE\d+\b", text.split("## Evidence register")[0]))
    if used != set(ids):
        errors.append(f"cited but not in the register: {sorted(used - set(ids))}; not cited: {sorted(set(ids) - used)}")

    verdicts = collections.Counter()
    for line in text.partition("## The table\n")[2].partition("\n## ")[0].splitlines():
        if re.match(r"\| \d", line):
            cells = cells_of(line)
            bold = re.search(r"\*\*(.+?)\*\*", cells[5]) if len(cells) == 8 else None
            if bold is None or bold[1] not in VERDICTS:
                errors.append(f"table row {cells[0]}: no verdict in column 6 of 8")
            else:
                verdicts[bold[1]] += 1
    if not verdicts:
        errors.append("the table has no rows")
    return errors, f"register rows {len(ids)}; table rows {verdicts.total()}: {dict(verdicts)}"


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    problems, summary = check(pathlib.Path(sys.argv[1]))
    for problem in problems:
        print("FAIL", problem)
    print(summary)
    sys.exit(1 if problems else 0)
