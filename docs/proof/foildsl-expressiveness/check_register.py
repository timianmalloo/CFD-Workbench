"""Check the evidence register and the verdicts of README.md.

- The quoted words of each evidence row stand on the cited lines.
- The table has its 24 rows, each with a known verdict.
- A verdict that says "measured" has one row under "Measured verdicts": a case of fixtures.cs, and a distance that the
  verdict's row quotes. An "approached" verdict needs 0.010 mm or less there, at or under the cap of 16 control points.

A green run proves only that. It does not prove that the words support the claim, nor that the numbers are the script's.
Usage: py -3.15 docs/proof/foildsl-expressiveness/check_register.py <repository root> [--self-test]
"""
import collections
import pathlib
import re
import sys

FOLDER = "docs/proof/foildsl-expressiveness/"
STATIONS, POINTS = "approached with more stations", "approached with more control points"
VERDICTS = {"held", STATIONS, POINTS, "not held", "not settled"}
ROWS, POINT_CAP, LIMIT_MM = 24, 16, 0.010


def cells_of(line: str) -> list[str]:
    return [cell.strip().replace("\\|", "|") for cell in re.split(r"(?<!\\)\|", line)[1:-1]]


def section(text: str, heading: str) -> list[str]:
    return re.split(r"\n#{2,3} ", text.partition(f"{heading}\n")[2])[0].splitlines()


def check_register(root: pathlib.Path, text: str) -> tuple[list[str], int]:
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
    return errors, len(ids)


def check_verdicts(root: pathlib.Path, text: str) -> tuple[list[str], collections.Counter]:
    errors, verdicts, claimed = [], collections.Counter(), set()
    cases = set(re.findall(r'"([a-z-]+)"(?= (?:or|when|=>))', (root / FOLDER / "fixtures.cs").read_text(encoding="utf-8")))
    measured = {}
    for line in section(text, "### Measured verdicts"):
        if re.match(r"\| \d", line):
            cells = cells_of(line)
            if cells[0] in measured:
                errors.append(f"measured verdict {cells[0]}: stands twice")
            measured[cells[0]] = cells
    for line in section(text, "## The table"):
        if not re.match(r"\| \d", line):
            continue
        cells = cells_of(line)
        bold = re.search(r"\*\*(.+?)\*\*", cells[5]) if len(cells) == 8 else None
        if bold is None or bold[1] not in VERDICTS:
            errors.append(f"table row {cells[0]}: no verdict in column 6 of 8")
            continue
        verdicts[bold[1]] += 1
        if "(measured" not in cells[5] and bold[1] != POINTS:
            continue
        claimed.add(cells[0])
        proof = measured.get(cells[0], [])
        if len(proof) != 5 or not re.fullmatch(r"\d+", proof[3]) or not re.fullmatch(r"\d+\.\d+", proof[4]):
            errors.append(f"table row {cells[0]}: measured, but no row | id | case | refined by | size | d | names its proof")
            continue
        _, case, refined, size, distance = proof
        if case.strip("`") not in cases:
            errors.append(f"measured verdict {cells[0]}: fixtures.cs has no case {case}")
        if distance not in cells[6]:
            errors.append(f"table row {cells[0]}: does not quote its measured distance {distance}")
        if refined != ("control points" if bold[1] == POINTS else "sections"):
            errors.append(f"measured verdict {cells[0]}: refined by {refined}, but the verdict is {bold[1]}")
        if float(distance) > LIMIT_MM:
            errors.append(f"table row {cells[0]}: {bold[1]}, but {distance} mm is above {LIMIT_MM:.3f}")
        if refined == "control points" and int(size) > POINT_CAP:
            errors.append(f"table row {cells[0]}: {size} control points are above the cap of {POINT_CAP}")
    if set(measured) != claimed:
        errors.append(f"measured verdicts without a measured row in the table: {sorted(set(measured) - claimed)}")
    if verdicts.total() != ROWS:
        errors.append(f"the table has {verdicts.total()} rows with a verdict, not {ROWS}")
    return errors, verdicts


def self_test(root: pathlib.Path, text: str) -> list[str]:
    """Each planted fault must turn the check red, for its own reason."""
    row = next(line for line in text.splitlines() if line.startswith("| 14 |"))
    numbers = next(line for line in section(text, "### Measured verdicts") if line.startswith("| 9 |"))
    size, distance = cells_of(numbers)[3:]
    quote = next(line for line in text.splitlines() if line.startswith("| 9 | Rational"))
    faults = {
        "a table row is gone": (row + "\n", "", "23 rows"),
        "a measured row has no numbers": (quote, quote.replace(distance, "small"), "does not quote"),
        "a measured verdict has no case": (numbers + "\n", "", "names its proof"),
        "a case that does not exist": (numbers, numbers.replace("outline", "oval"), "no case"),
        "a distance that levels off above 0.010 mm": (numbers, numbers.replace(distance, "0.0343"), "is above 0.010"),
        "0.010 mm only above the cap": (numbers, numbers.replace(f"| {size} |", "| 17 |"), "above the cap"),
    }
    problems = []
    for name, (old, new, reason) in faults.items():
        planted = text.replace(old, new)
        found = planted != text and any(reason in error for error in check_verdicts(root, planted)[0])
        print("red as planted:" if found else "NOT RED:", name)
        if not found:
            problems.append(f"self-test: {name}")
    return problems


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3) or sys.argv[2:] not in ([], ["--self-test"]):
        sys.exit(__doc__)
    base = pathlib.Path(sys.argv[1])
    readme = (base / FOLDER / "README.md").read_text(encoding="utf-8")
    register_errors, count = check_register(base, readme)
    verdict_errors, tally = check_verdicts(base, readme)
    failures = register_errors + verdict_errors + (self_test(base, readme) if len(sys.argv) == 3 else [])
    for problem in failures:
        print("FAIL", problem)
    print(f"register rows {count}; table rows {tally.total()}: {dict(tally)}")
    sys.exit(1 if failures else 0)
