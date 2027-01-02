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

# The next step where the mesher does not help; section 2 of the page. Ruling 457 D1: no two classes may have the same mesher and the same step.
NEXT = {"front-corner": "smooth the corner, then run", "closing-tip": "one section in 2D", "cornered-tip": "one section in 2D", "rounded-cap": "open the tip, then run",
        "steep-winglet": "lower the front angle, then run", "thin-section": "make it thicker, then run", "thick-section": "make it thinner, then run",
        "winglet": "one section in 2D, held where its mesh leans", "plain-tip": "one section in 2D"}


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
        row["face_share"] = number(row, "face_share")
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
    """Every rule that holds, in the order of CLASSES. Slope and narrow tip are compared unrounded, as the mesher does; every other
    measure to the places it is printed with (thickness and tip face share 6, the rest 4), and its limit is read from the same print."""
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


def recommended(named, also, row, closing):
    """
    The mesher that the card may recommend. Every other rule that holds must be covered by a wing that this mesher has meshed as drawn: for the
    closing-tip mesher that is a section no thinner than its own wings'. Today's mesher is recommended only where no other rule holds.
    """
    mesher = dict(CLASSES)[named]
    covered = {"thin-section"} if mesher == "closing-tip" and all(
        number(row, column) >= min(number(r, column) for r in closing) for column in ("tc_min", "tip_thickness_mm")) else set()
    return mesher if set(also) <= covered else None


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
        print(f"  {name}: {value!r} ({wing})")

    lines, faults, mesher = ["set\twing\tclass\talso\trecommended\ttoday\tslope\tface_share\ttightest_turn_mm\ttc_min\ttc_max\ttip_chord_mm\tfront_angle_deg\tfront_corner_deg"], [], dict(CLASSES)
    counts, kept_in, passed_in, met = collections.Counter(), collections.Counter(), collections.Counter(), []
    for row in rows:
        fitting = rules(row, limit)
        if not fitting:
            raise SystemExit(f"{row['wing']} has no class")
        named, *also = fitting
        also = [name for name in also if name != "plain-tip"]
        mend = recommended(named, also, row, [r for r in family if r["group"] == "closing"])
        today = "-"
        if row["set"] == "family":
            result = results[row["wing"]]
            today = "as drawn" if row["wing"] in kept else result["result"]
            counts[named] += 1
            kept_in[named] += row["wing"] in kept
            passed_in[named] += result["result"] == "pass"
            if row["wing"] in kept and mesher[named] != "structured":
                faults.append(f"{row['wing']} is kept as drawn today and would lose its mesher: {named}")
            if row["wing"] in kept and mend != "structured":
                faults.append(f"{row['wing']} is kept as drawn today and its card would not recommend today's mesher")
            if also:
                met.append(f"  {row['wing']}: {named} before {', '.join(also)}")
        lines.append("\t".join([row["set"], row["wing"], named, ",".join(also) or "-", mend or "none", today, repr(row["slope"]), f"{row['face_share']:.6f}", row["tightest_turn_mm"],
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
            print(f"  {cells[1]}: {cells[2]}" + (f" (also {cells[3]})" if cells[3] != "-" else "") + f", recommended {cells[4]}")
    alike = [(a, b) for i, (a, m) in enumerate(CLASSES) for b, n in CLASSES[i + 1:] if (m, NEXT[a]) == (n, NEXT[b])]
    faults += [f"{a} and {b} have the same mesher and the same next step: merge them" for a, b in alike]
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
