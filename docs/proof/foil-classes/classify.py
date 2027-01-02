"""The class of each of the 88 family wings, by the rules of docs/design/foil-classes.md. No mesh: it reads two tables.

classify.py write    writes classes.tsv and prints the limits, the counts and the wings on which two rules met
classify.py check    the same without writing; exit 1 when classes.tsv is not what the rules give

Every limit is read off a measured wing (geometry.tsv here, the results in ../wing-family/table.tsv) or is the mesher's own constant.
Exit 1 when a wing has no class, when a wing kept as drawn today is in a class that does not keep today's mesher, or when a count is wrong.
"""
import collections
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "wing-family"))
import table  # noqa: E402  the family's own reader, and its own word for "passes within 0.3 mm"

# The two places where today's mesher changes its method: SteepTipSlopeThreshold and NarrowTipChordMeters of StructuredWingMesh.cs.
SLOPE, NARROW_MM = 0.55, 48.0
# In this order; the first one that holds is the class. The mesher is today's ("structured"), M2's ("closing-tip") or none.
CLASSES = [("front-corner", None), ("closing-tip", "closing-tip"), ("cornered-tip", None), ("rounded-cap", None), ("steep-winglet", None),
           ("thin-section", None), ("thick-section", None), ("winglet", "structured"), ("plain-tip", "structured")]


def number(row, column):
    value = float(row[column])
    if value != value or value in (float("inf"), float("-inf")):
        raise SystemExit(f"{row['wing']}: {column} is {row[column]!r}")
    return value


def read():
    lines = [line.split("\t") for line in (HERE / "geometry.tsv").read_text(encoding="utf-8").splitlines()]
    rows = [dict(zip(lines[0], line, strict=True)) for line in lines[1:]]
    for row in rows:
        if row["set"] == "refused":
            print(f"REFUSED BY THE PRODUCT {row['wing']}: {row['certified']}")
    rows = [row for row in rows if row["set"] != "refused"]
    for row in rows:
        row["slope"] = max(number(row, "slope_le"), number(row, "slope_te"))
        row["face_share"] = number(row, "tip_chord_mm") / number(row, "largest_chord_mm")
        row["turn"] = float("inf") if row["tightest_turn_mm"] == "-" else number(row, "tightest_turn_mm")
        row["corner"] = number(row, "front_corner_deg")
    return rows


def limits(family, kept):
    """Each limit with the wing that sets it: the last one that was meshed as drawn."""
    def last(pick, column, rows):
        row = pick(rows, key=lambda r: r[column] if column in ("face_share", "turn", "corner") else number(r, column))
        return (row[column] if column in ("face_share", "turn", "corner") else number(row, column)), row["wing"]
    today = [row for row in family if row["wing"] in kept]
    closing = [row for row in family if row["group"] == "closing"]
    return {
        "front corner, deg": last(max, "corner", family),
        "closing: tip face over largest chord": last(max, "face_share", closing),
        "closing: shortest 45-degree turn, mm": last(min, "turn", closing),
        "front angle without a winglet, deg": last(max, "front_angle_deg", [r for r in today if r["group"] != "winglet"]),
        "front angle of a winglet, deg": last(max, "front_angle_deg", [r for r in today if r["group"] == "winglet"]),
        "least thickness": last(min, "tc_min", today),
        "greatest thickness": last(max, "tc_max", today),
        "least tip thickness of a narrow tip, mm": last(min, "tip_thickness_mm", [r for r in today if number(r, "tip_chord_mm") < NARROW_MM]),
    }


def rules(row, limit):
    """Every rule that holds, in the order of CLASSES. The measures are printed to 4 or 6 places, and the limits are read from the same print."""
    at = {name: value for name, (value, _) in limit.items()}
    steep = row["slope"] > SLOPE
    closes = row["face_share"] <= at["closing: tip face over largest chord"] and row["turn"] >= at["closing: shortest 45-degree turn, mm"]
    angle = number(row, "front_angle_deg")
    holds = {
        "front-corner": row["corner"] > at["front corner, deg"],
        "closing-tip": steep and closes,
        "cornered-tip": steep and not closes,
        "rounded-cap": row["cap_ratio"] != "-",
        "steep-winglet": angle > at["front angle of a winglet, deg"],
        "thin-section": number(row, "tc_min") < at["least thickness"]
        or number(row, "tip_chord_mm") < NARROW_MM and number(row, "tip_thickness_mm") < at["least tip thickness of a narrow tip, mm"],
        "thick-section": number(row, "tc_max") > at["greatest thickness"],
        "winglet": at["front angle without a winglet, deg"] < angle <= at["front angle of a winglet, deg"],
        "plain-tip": True,
    }
    return [name for name, _ in CLASSES if holds[name]]


def main(arguments):
    if arguments not in (["write"], ["check"]):
        raise SystemExit(__doc__)
    results = {wing: row for (wing, cell), row in table.read(HERE.parent / "wing-family" / "table.tsv").items() if cell == "1.40"}
    rows = read()
    family = [row for row in rows if row["set"] == "family"]
    if {row["wing"] for row in family} != set(results) or len(family) != 88:
        raise SystemExit("geometry.tsv and the family's table do not hold the same 88 wings")
    for row in family:
        row["group"] = results[row["wing"]]["group"]
    kept = {wing for wing, row in results.items() if table.faithful(row)}
    limit = limits(family, kept)
    print("LIMITS")
    for name, (value, wing) in limit.items():
        print(f"  {name}: {value:g} ({wing})")

    lines, faults, mesher = ["set\twing\tclass\talso\ttoday\tslope\tface_share\ttightest_turn_mm\ttc_min\ttc_max\ttip_chord_mm\tfront_angle_deg\tfront_corner_deg"], [], dict(CLASSES)
    counts, kept_in, passed_in, met = collections.Counter(), collections.Counter(), collections.Counter(), []
    for row in rows:
        fitting = rules(row, limit)
        if not fitting:
            raise SystemExit(f"{row['wing']} has no class")
        named, *also = fitting
        also = [name for name in also if name != "plain-tip"]
        today = "-"
        if row["set"] == "family":
            result = results[row["wing"]]
            today = "as drawn" if row["wing"] in kept else result["result"]
            counts[named] += 1
            kept_in[named] += row["wing"] in kept
            passed_in[named] += result["result"] == "pass"
            if row["wing"] in kept and mesher[named] != "structured":
                faults.append(f"{row['wing']} is kept as drawn today and would lose its mesher: {named}")
            if also:
                met.append(f"  {row['wing']}: {named} before {', '.join(also)}")
        lines.append("\t".join([row["set"], row["wing"], named, ",".join(also) or "-", today, f"{row['slope']:.3f}", f"{row['face_share']:.4f}", row["tightest_turn_mm"],
                                row["tc_min"], row["tc_max"], row["tip_chord_mm"], row["front_angle_deg"], row["front_corner_deg"]]))
    print("CLASSES (wings, pass the gate at 1.40 um, of these kept as drawn)")
    for name, _ in CLASSES:
        print(f"  {name}: {counts[name]}, {passed_in[name]}, {kept_in[name]}")
    print(f"  sum: {sum(counts.values())}, {sum(passed_in.values())}, {sum(kept_in.values())}")
    print("TWO RULES MET", *met, sep="\n")
    print("EDITS AND PROBES")
    for line in lines[1:]:
        cells = line.split("\t")
        if cells[0] == "edit":
            print(f"  {cells[1]}: {cells[2]}" + (f" (also {cells[3]})" if cells[3] != "-" else ""))
    if sum(counts.values()) != 88 or sum(kept_in.values()) != 57:
        faults.append(f"{sum(counts.values())} wings and {sum(kept_in.values())} kept ones; it must be 88 and 57")
    text, path = "\n".join(lines) + "\n", HERE / "classes.tsv"
    if arguments == ["write"]:
        path.write_text(text, encoding="utf-8", newline="\n")
    elif path.read_text(encoding="utf-8") != text:
        faults.append("classes.tsv is not what the rules give: classify.py write")
    for fault in faults:
        print("FAULT", fault)
    return 1 if faults else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
