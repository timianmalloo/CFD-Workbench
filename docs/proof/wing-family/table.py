"""The wing family's table: what a change of the mesher did to each wing, and the counts by group.

table.py compare <before.tsv> <after.tsv>   one line for each wing and first cell that got better or worse; exit 1 when one got worse
table.py groups <table.tsv>                 the counts by group, as a Markdown table
table.py why <table.tsv>                    the failures by group: which limit, how many, and the place of the worst value
table.py processor <table.tsv> <Arm64|X64>   exit 1 when a row was measured on another processor than the one named
table.py self-test                          the comparison sees each kind of change, and no change where there is none
"""
import collections
import sys

FAITHFUL_MM = 0.3  # Ruling 436: above it a run is flagged; Ruling 439 D5: only meshes within it count.

# Column, the direction that is better, and the smallest change that is told: absolute, or a share of the value where it ends in %.
MEASURES = [
    ("margin", +1, "0.005"), ("nonorth_deg", -1, "0.25"), ("skewness", -1, "0.05"), ("aspect", -1, "10"), ("weight", +1, "0.001"),
    ("bad_faces", -1, "0"), ("bad_volumes", -1, "0"), ("layers20_share", +1, "0.002"), ("layers_min", +1, "0"),
    ("growth_p95", -1, "0.002"), ("growth_max", -1, "0.05"),
    ("ratio_layers", -1, "5%"), ("ratio_core_seam", -1, "5%"), ("ratio_tip_plane", -1, "5%"), ("ratio_span", -1, "5%"), ("ratio_other", -1, "5%"),
    ("h_nose_um", -1, "3%"), ("h_trailing_um", -1, "3%"), ("h_surface_um", -1, "3%"), ("h_tip_um", -1, "3%"), ("h_cap_um", -1, "3%"),
    ("h_max_um", -1, "3%"), ("tilt_outer_deg", -1, "1"), ("tilt_corner_deg", -1, "1"), ("deviation_mm", -1, "0.02"), ("cells", -1, "5%"),
]


def read(path):
    with open(path, encoding="utf-8") as file:
        lines = [line.rstrip("\r\n").split("\t") for line in file if line.strip()]
    rows = {}
    for line in lines[1:]:
        row = dict(zip(lines[0], line, strict=True))
        key = (row["wing"], row["cell_um"])
        if key in rows:
            raise SystemExit(f"{path}: {key} stands twice")
        rows[key] = row
    return rows


def number(row, column):
    try:
        return float(row[column])
    except ValueError:
        return None


def off(row):
    """The larger of the outline's distance and the height of a cap that the mesh leaves out, in mm; None when nothing was measured."""
    parts = [number(row, "deviation_mm"), number(row, "cap_mm")]
    return None if None in parts else max(parts)


def faithful(row):
    return row["result"] == "pass" and off(row) is not None and off(row) <= FAITHFUL_MM


def rank(row):
    return 0 if row["result"] == "refused" else 1 if row["result"] == "fail" else 2 if not faithful(row) else 3


NAMES = ["refused by the mesher", "over a limit", "passes, not the drawn shape", "passes within 0.3 mm"]


def compare(before, after):
    """The lines to print, and how many wings got worse."""
    lines, worse, better, same = [], 0, 0, 0
    for key in sorted(before.keys() | after.keys()):
        name = f"{key[0]} at {key[1]} um"
        if key not in before or key not in after:
            lines.append(f"{'NEW  ' if key not in before else 'GONE '} {name}: {NAMES[rank(after.get(key) or before[key])]}")
            worse += key not in after
            continue
        old, new = before[key], after[key]
        down, up = [], []
        if old["deviation_kind"] != new["deviation_kind"] and "refused" not in (old["result"], new["result"]):
            raise SystemExit(f"{name}: the deviation is '{old['deviation_kind']}' in one table and '{new['deviation_kind']}' in the other; measure both alike")
        if rank(old) != rank(new):
            (up if rank(new) > rank(old) else down).append(f"{NAMES[rank(old)]} -> {NAMES[rank(new)]} ({new['failed']})")
        for column, direction, least in MEASURES:
            a, b = number(old, column), number(new, column)
            if a is None or b is None:
                continue
            step = abs(a) * float(least[:-1]) / 100 if least.endswith("%") else float(least)
            if abs(b - a) > step + 1e-12:
                (up if (b - a) * direction > 0 else down).append(f"{column} {old[column]} -> {new[column]}")
        # A lost verdict, or a margin, a shape or a cell that got worse without one, is worse: gains elsewhere do not cancel it.
        if down:
            worse += 1
        elif up:
            better += 1
        else:
            same += 1
            continue
        lines.append(f"{'WORSE' if down else 'BETTER'} {name}: " + "; ".join(down + ([f"better: {', '.join(up)}"] if down and up else up)))
    lines.append(f"{worse} worse, {better} better, {same} the same; within {FAITHFUL_MM} mm and passing: "
                 f"{sum(map(faithful, before.values()))} -> {sum(map(faithful, after.values()))}")
    return lines, worse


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
            if off(row) is not None and off(row) > FAITHFUL_MM:
                parts.append(f"{off(row):.1f} mm off the drawing" + (" (the cap)" if number(row, "cap_mm") > number(row, "deviation_mm") else ""))
            lines.append(f"{name}\t{row['wing']}\t{row['cell_um']}\t{row['result']}\t" + "; ".join(parts))
    return lines


def self_test():
    base = {column: "1" for column, _, _ in MEASURES} | {"wing": "a", "cell_um": "1.40", "group": "g", "result": "pass", "failed": "-",
                                                         "deviation_kind": "plan", "deviation_mm": "0.1", "cap_mm": "0"}
    def told(**change):
        return compare({("a", "1.40"): base}, {("a", "1.40"): base | change})
    assert told()[1] == 0 and told()[0][-1].startswith("0 worse, 0 better, 1 the same")
    assert told(result="fail", failed="weight")[1] == 1
    assert told(deviation_mm="0.4")[1] == 1 and "not the drawn shape" in told(deviation_mm="0.4")[0][0]
    assert told(margin="0.9")[1] == 1 and told(margin="1.1")[0][0].startswith("BETTER")
    assert told(margin="0.9", weight="2")[0][0].startswith("WORSE") and "better: weight" in told(margin="0.9", weight="2")[0][0]
    assert told(h_tip_um="1.02")[1] == 0 and told(h_tip_um="1.05")[1] == 1
    assert compare({("a", "1.40"): base}, {})[1] == 1
    try:
        told(deviation_kind="surface")
    except SystemExit:
        return ["self-test: all rows as expected"]
    raise AssertionError("two kinds of deviation were compared")


def main(arguments):
    if arguments[:1] == ["compare"] and len(arguments) == 3:
        lines, worse = compare(read(arguments[1]), read(arguments[2]))
    elif arguments[:1] == ["groups"] and len(arguments) == 2:
        lines, worse = groups(read(arguments[1])), 0
    elif arguments[:1] == ["why"] and len(arguments) == 2:
        lines, worse = why(read(arguments[1])), 0
    elif arguments[:1] == ["processor"] and len(arguments) == 3:
        others = [key for key, row in read(arguments[1]).items() if row["processor"] != arguments[2]]
        lines, worse = [f"{len(others)} rows were not measured on {arguments[2]}"], len(others)
    elif arguments == ["self-test"]:
        lines, worse = self_test(), 0
    else:
        raise SystemExit(__doc__)
    print("\n".join(lines))
    return 1 if worse else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
