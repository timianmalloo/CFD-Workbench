"""The wing family's table: what a change of the mesher did to each wing, and the counts by group.

table.py compare <before.tsv> <after.tsv>   one line for each wing and first cell that got better or worse; exit 1 when one got worse
table.py judge <now.tsv> [branch]           the same against the stored table of the parent on that branch (origin/main); see `baseline`
table.py check [branch]                     only that the stored table is the parent's, or that table-log.txt says what its replacement cost
table.py replace <now.tsv> <reason file> [branch]   stores a new table and writes that line
table.py groups <table.tsv>                 the counts by group, as a Markdown table
table.py why <table.tsv>                    the failures by group: which limit, how many, and the place of the worst value
table.py processor <table.tsv> <Arm64|X64>   exit 1 when a row was measured on another processor than the one named

Its tests: test_table.py.
"""
import collections
import hashlib
import math
from pathlib import Path
import subprocess
import sys

FAITHFUL_MM = 0.3  # Ruling 436: above it a run is flagged; Ruling 439 D5: only meshes within it count.
# surface_mm is judged where the product judges it: from 0.25 mm up it is flagged, which is WingShapeRule.FlagMeters (0.3 mm) less
# WingShapeDeviation.SamplingMarginMeters (0.050 mm, what the sampled measure can miss). test_table.py holds this number to those two.
SURFACE_FLAG_MM = 0.25
ROOT = Path(__file__).resolve().parents[3]
PLACE = "docs/proof/wing-family"
MEASURED = ("pass", "fail")  # The results that come with measures. "refused": the mesher said no. Every other word is a loss.
ADDED = "surface_mm"  # FR-200. The one measure that a replacement may find missing in the parent's table; it is never taken out again.

# Column, the direction that is better, and the smallest change that is told: absolute, or a share of the value where it ends in %.
MEASURES = [
    ("margin", +1, "0.005"), ("nonorth_deg", -1, "0.25"), ("skewness", -1, "0.05"), ("aspect", -1, "10"), ("weight", +1, "0.001"),
    ("bad_faces", -1, "0"), ("bad_volumes", -1, "0"), ("layers20_share", +1, "0.002"), ("layers_min", +1, "0"),
    ("growth_p95", -1, "0.002"), ("growth_max", -1, "0.05"),
    ("ratio_layers", -1, "5%"), ("ratio_core_seam", -1, "5%"), ("ratio_tip_plane", -1, "5%"), ("ratio_span", -1, "5%"), ("ratio_other", -1, "5%"),
    ("h_nose_um", -1, "3%"), ("h_trailing_um", -1, "3%"), ("h_surface_um", -1, "3%"), ("h_tip_um", -1, "3%"), ("h_cap_um", -1, "3%"),
    ("h_max_um", -1, "3%"), ("tilt_outer_deg", -1, "1"), ("tilt_corner_deg", -1, "1"), ("deviation_mm", -1, "0.02"), ("surface_mm", -1, "0.02"), ("cap_mm", -1, "0.02"), ("cells", -1, "5%"),
]


def parse(text, name):
    lines = [line.split("\t") for line in text.splitlines() if line.strip()]
    if not lines:
        raise SystemExit(f"{name}: no table")
    twice = sorted(column for column, count in collections.Counter(lines[0]).items() if count > 1)
    if twice:
        raise SystemExit(f"{name}: the head names {', '.join(twice)} twice")
    rows = {}
    for line in lines[1:]:
        if len(line) != len(lines[0]):
            raise SystemExit(f"{name}: a row of {len(line)} columns under a head of {len(lines[0])}: {line[:3]}")
        row = dict(zip(lines[0], line))
        key = (row["wing"], row["cell_um"])
        if key in rows:
            raise SystemExit(f"{name}: {key} stands twice")
        rows[key] = row
    return rows


def read(path):
    return parse(Path(path).read_text(encoding="utf-8"), path)


def number(row, column):
    """The measure, or None where it is no finite number: a NaN compares as neither more nor less, so it must never reach a comparison."""
    try:
        value = float(row[column])
    except (KeyError, ValueError):
        return None
    return value if math.isfinite(value) else None


def off(row):
    """The largest distance from the drawing, in mm.

    A row that carries surface_mm is judged by the larger of that distance, the outline's plan distance and the cap's height.
    A missing one of those is not a measurement. A table without surface_mm keeps the plan distance and the cap only.
    """
    parts = [number(row, "deviation_mm"), number(row, "cap_mm")]
    if "surface_mm" in row:
        parts.append(number(row, "surface_mm"))
    return None if None in parts else max(parts)


def far(row):
    """Whether a measured distance is over its limit: 0.3 mm for the plan outline and the cap, and for the surface where the product flags it."""
    surface = number(row, "surface_mm")
    return off(row) > FAITHFUL_MM or surface is not None and surface >= SURFACE_FLAG_MM


def faithful(row):
    return row["result"] == "pass" and off(row) is not None and not far(row)


def rank(row):
    return {"refused": 1, "fail": 2, "pass": 4 if faithful(row) else 3}.get(row["result"], 0)


NAMES = ["no result", "refused by the mesher", "over a limit", "passes, not the drawn shape", "passes within 0.3 mm"]


def changes(old, new, measures=MEASURES):
    """What got worse and what got better, each by name."""
    down, up = [], []
    if rank(new) == 0:
        return [f"the result is {new['result']!r} ({new['failed']}), and it was {old['result']!r}"], []
    if rank(old) != rank(new):
        (up if rank(new) > rank(old) else down).append(f"{NAMES[rank(old)]} -> {NAMES[rank(new)]} ({new['failed']})")
    if new["result"] not in MEASURED:
        return down, up
    for column, direction, least in measures:
        a, b = number(old, column), number(new, column)
        if b is None:
            down.append(f"{column} {old.get(column)} -> {new.get(column)!r}, no finite number")
        elif a is not None:
            step = abs(a) * float(least[:-1]) / 100 if least.endswith("%") else float(least)
            if abs(b - a) > step + 1e-12:
                (up if (b - a) * direction > 0 else down).append(f"{column} {old[column]} -> {new[column]}")
        elif old["result"] in MEASURED:
            up.append(f"{column} {old.get(column)!r} -> {new[column]}")
    return down, up


def compare(before, after, added=False):
    """
    The lines to print, and how many wings got worse. A gain elsewhere does not cancel a loss. `added`: `before` has no surface_mm and
    `after` has it, so that measure has no number to be held against; the verdicts still are, each by its own table's rule.
    """
    lines, worse, better, same = [], 0, 0, 0
    for key in sorted(before.keys() | after.keys()):
        name = f"{key[0]} at {key[1]} um"
        if key not in after:
            lines.append(f"GONE   {name}: {NAMES[rank(before[key])]}")
            worse += 1
            continue
        if key not in before:
            down, up = changes(after[key], after[key])
            lines.append(f"{'WORSE' if down else 'NEW'} {name}: {'; '.join(down) or NAMES[rank(after[key])]}")
            worse += bool(down)
            continue
        old, new = before[key], after[key]
        if not added and (ADDED in old) != (ADDED in new):
            raise SystemExit(f"{name}: only one of the two tables has the distance of the surface; measure both alike")
        if old["deviation_kind"] != new["deviation_kind"] and old["result"] in MEASURED and new["result"] in MEASURED:
            raise SystemExit(f"{name}: the deviation is '{old['deviation_kind']}' in one table and '{new['deviation_kind']}' in the other; measure both alike")
        down, up = changes(old, new, [m for m in MEASURES if not (added and m[0] == ADDED)])
        if not down and not up:
            same += 1
            continue
        worse, better = worse + bool(down), better + (not down)
        lines.append(f"{'WORSE' if down else 'BETTER'} {name}: " + "; ".join(down + ([f"better: {', '.join(up)}"] if down and up else up)))
    lines.append(f"{worse} worse, {better} better, {same} the same; within {FAITHFUL_MM} mm and passing: "
                 f"{sum(map(faithful, before.values()))} -> {sum(map(faithful, after.values()))}")
    return lines, worse


class NoHistory(SystemExit):
    """A shallow clone does not hold the parent, so nothing can be said of the table there."""


def git(root, *arguments):
    """The answer in bytes; None when git gives none."""
    done = subprocess.run(["git", "-C", str(root), *arguments], capture_output=True, timeout=60)
    return done.stdout if done.returncode == 0 else None


def parent_files(root, branch):
    """(the parent, its table, its log). The parent is where this branch left the named one; on that branch itself, the commit before."""
    commit = lambda name: (git(root, "rev-parse", "--verify", "--quiet", name + "^{commit}") or b"").decode().strip()
    base = (git(root, "merge-base", "HEAD", branch) or b"").decode().strip()
    if base == commit("HEAD"):
        base = commit("HEAD^1")
    if not base:
        if git(root, "rev-parse", "--is-shallow-repository") == b"true\n":
            raise NoHistory(f"a shallow clone, and the parent of HEAD on {branch} is not in it")
        raise SystemExit(f"no parent of HEAD on {branch}: is that branch fetched?")
    return base, git(root, "show", f"{base}:{PLACE}/table.tsv"), git(root, "show", f"{base}:{PLACE}/table-log.txt")


def sha(data):
    return hashlib.sha256(data).hexdigest()


def verdicts_by_the_new_measure(before, now):
    """The wings whose verdict surface_mm changes, where `now` adds it to `before`; None where no measure was added."""
    if any(ADDED in row for row in before.values()) or not all(ADDED in row for row in now.values()):
        return None
    for key, row in now.items():
        if row["result"] in MEASURED and number(row, ADDED) is None:
            raise SystemExit(f"{key[0]} at {key[1]} um: {ADDED} is {row[ADDED]!r}; a new measure is taken on every measured wing")
    return [f"{key[0]} at {key[1]} um" for key, row in sorted(now.items()) if rank(row) != rank({c: v for c, v in row.items() if c != ADDED})]


def line_for(root, before, now, reason):
    path = (root / reason).resolve()
    if not path.is_relative_to(root.resolve()) or not path.is_file() or not path.read_text(encoding="utf-8").strip():
        raise SystemExit(f"the reason file '{reason}' is not in the repository, or says nothing")
    old, new = parse(before.decode("utf-8"), "the parent's table"), parse(now.decode("utf-8"), "the new table")
    changed = verdicts_by_the_new_measure(old, new)
    lines, worse = compare(old, new, added=changed is not None)
    better = sum(line.startswith("BETTER") for line in lines)
    measure = "" if changed is None else f" the measure {ADDED} was added, verdicts changed by it: {', '.join(changed) or 'none'};"
    return f"table replaced: {better} better, {worse} worse, reason {reason};{measure} sha256 {sha(now)} after {sha(before)}"


def baseline(root=ROOT, branch="origin/main"):
    """
    (the rows to compare with, the line that says where they come from). A change of the mesher is judged by the parent's table. The branch's
    own table takes its place only where table-log.txt adds the one line that says what the replacement cost and why, and that line is true.
    """
    base, before, log_before = parent_files(root, branch)
    now, log = (root / PLACE / "table.tsv").read_bytes(), (root / PLACE / "table-log.txt").read_text(encoding="utf-8")
    old_lines, lines = (log_before or b"").decode("utf-8").splitlines(), log.splitlines()
    if lines[:len(old_lines)] != old_lines:
        raise SystemExit(f"{PLACE}/table-log.txt: a line that {base[:9]} has was changed or taken out")
    added = lines[len(old_lines):]
    if before is None:
        expected = f"first table: sha256 {sha(now)}"
        if added != [expected]:
            raise SystemExit(f"{PLACE}/table-log.txt: the parent {base[:9]} has no table, so the log holds one line: {expected}")
        return parse(now.decode("utf-8"), "table.tsv"), expected
    if now == before:
        if added:
            raise SystemExit(f"{PLACE}/table-log.txt: a new line, and the table is the one of {base[:9]}")
        return parse(before.decode("utf-8"), "the parent's table"), f"the table of the parent {base[:9]}"
    if len(added) != 1:
        raise SystemExit(f"{PLACE}/table.tsv is not the one of {branch} ({base[:9]}), and {PLACE}/table-log.txt does not say so in one new line: "
                         "table.py replace <now.tsv> <reason file>")
    reason = added[0].partition(", reason ")[2].partition(";")[0]
    expected = line_for(root, before, now, reason)
    if added[0] != expected:
        raise SystemExit(f"{PLACE}/table-log.txt says: {added[0]}\nand it is: {expected}")
    return parse(now.decode("utf-8"), "table.tsv"), expected


def replace(root, branch, path, reason):
    """Stores a new table, and the line in place of one that this branch had added before."""
    _, before, log_before = parent_files(root, branch)
    now = Path(path).read_bytes().replace(b"\r\n", b"\n")
    line = line_for(root, before, now, reason) if before is not None else f"first table: sha256 {sha(now)}"
    (root / PLACE / "table.tsv").write_bytes(now)
    (root / PLACE / "table-log.txt").write_bytes((log_before or b"") + line.encode("utf-8") + b"\n")
    return line


def by_group(rows):
    groups = collections.OrderedDict()
    for row in rows.values():
        groups.setdefault(row["group"], []).append(row)
    return groups


def groups(rows):
    cells = sorted({row["cell_um"] for row in rows.values()}, reverse=True)
    lines = ["| Group | Wings | " + " | ".join(f"Pass the gate at {c} um | Pass within {FAITHFUL_MM} mm" for c in cells) + " |", "|---|---|" + "---|---|" * len(cells)]
    listed = list(by_group(rows).items()) + [("**all**", list(rows.values()))]
    for name, held in listed:
        counts = []
        for cell in cells:
            at = [row for row in held if row["cell_um"] == cell]
            counts += [str(sum(row["result"] == "pass" for row in at)), str(sum(map(faithful, at)))]
        lines.append(f"| {name} | {len({row['wing'] for row in held})} | " + " | ".join(counts) + " |")
    return lines


PLACES = {"non-orthogonality": "nonorth", "skewness": "skewness", "aspect": "aspect", "weight": "weight"}


def why(rows):
    lines = []
    for name, held in by_group(rows).items():
        for row in held:
            if row["result"] == "pass" and faithful(row):
                continue
            parts = [f"{f} {row.get({'non-orthogonality': 'nonorth_deg'}.get(f, f), '')} at {row[PLACES[f] + '_at']}" if f in PLACES else f
                     for f in row["failed"].split(",") if f != "-"]
            if off(row) is None and row["result"] in MEASURED:
                parts.append("its distance from the drawing is no number")
            elif off(row) is not None and far(row):
                parts.append(f"{off(row):.1f} mm off the drawing" + (" (the cap)" if number(row, "cap_mm") > number(row, "deviation_mm") else ""))
            lines.append(f"{name}\t{row['wing']}\t{row['cell_um']}\t{row['result']}\t" + "; ".join(parts))
    return lines


def main(arguments):
    worse = 0
    match arguments:
        case ["compare", before, after]:
            lines, worse = compare(read(before), read(after))
        case ["judge", now, *rest] if len(rest) < 2:
            rows, said = baseline(ROOT, *rest)
            print(said, flush=True)
            lines, worse = compare(rows, read(now))
        case ["check", *rest] if len(rest) < 2:
            lines = [baseline(ROOT, *rest)[1]]
        case ["replace", now, reason, *rest] if len(rest) < 2:
            lines = [replace(ROOT, *(rest or ["origin/main"]), now, reason)]
        case ["groups", path]:
            lines = groups(read(path))
        case ["why", path]:
            lines = why(read(path))
        case ["processor", path, name]:
            worse = sum(row["processor"] != name for row in read(path).values())
            lines = [f"{worse} rows were not measured on {name}"]
        case _:
            raise SystemExit(__doc__)
    print("\n".join(lines))
    return 1 if worse else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
