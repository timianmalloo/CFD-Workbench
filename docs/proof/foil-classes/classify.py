"""The class of each of the 88 family wings, by the rules of docs/design/foil-classes.md. No mesh: it reads two tables.

classify.py write    writes classes.tsv and prints the limits, the counts and the wings on which two rules met
classify.py check    the same without writing; exit 1 when classes.tsv is not what the rules give

Every limit is read off a measured wing (geometry.tsv here, the results in ../wing-family/table.tsv) or is the mesher's own constant. The closing-tip
mesher has no limits but a list of wings that it was shown on; trials/verdicts.tsv adds a trial wing to it that holds.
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

# The three outlines on which the closing-tip mesher failed as they are drawn (volume.md of docs/proof/closing-tip-mesh, on its branch).
CLOSING_FAILED = ["recipe-Tapered", "recipe-Bell", "recipe-Elliptical"]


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


def no_harder(row, wing):
    """The outline of a row is no harder than a wing's in both of the measures that make a tip a closing one."""
    return row["face_share"] <= wing["face_share"] and row["turn"] >= wing["turn"]


def inside(row, wing):
    """A row is no harder than one wing in every measure. Two wings are never mixed: a measure of the one does not stand in for the other's."""
    return (no_harder(row, wing) and round(row["slope"], 4) <= round(wing["slope"], 4) and row["cap_ratio"] == "-"
            and all(number(row, column) >= number(wing, column) for column in ("tc_min", "tip_thickness_mm"))
            and all(number(row, column) <= number(wing, column) for column in ("tc_max", "front_angle_deg")))


def shown(rows, family):
    """
    The wings that the closing-tip mesher was shown on. A trial wing comes in when its verdict is "holds", and no wing that did not hold is easier
    than it: then the measures do not order the foils there, and it stands for nothing but itself.
    """
    lines = [line.split("\t") for line in (HERE / "trials" / "verdicts.tsv").read_text(encoding="utf-8").splitlines()]
    verdicts = {line[0]: line[1] for line in lines[1:]}
    trials = {row["wing"].replace(" ", "-"): row for row in rows if row["wing"].replace(" ", "-") in verdicts}
    if len(trials) != 3 or len(verdicts) != 3 or not set(verdicts.values()) <= {"holds", "does not hold", "not judged", "not run"}:
        raise SystemExit("trials/verdicts.tsv must hold one verdict for each of the three trial wings")
    failed = [row for row in family if row["wing"] in CLOSING_FAILED] + [trials[wing] for wing, verdict in verdicts.items() if verdict != "holds"]
    held = [row for row in family if row["group"] == "closing"] + [trials[wing] for wing, verdict in verdicts.items() if verdict == "holds"]
    return [row for row in held if not any(no_harder(other, row) for other in failed)]


def limits(family, kept):
    """Each limit with the wing that sets it: the last one that was meshed as drawn."""
    def last(pick, column, rows):
        row = pick(rows, key=lambda r: r[column] if column == "corner" else number(r, column))
        return (row[column] if column == "corner" else number(row, column)), row["wing"]
    today = [row for row in family if row["wing"] in kept]
    return {
        "front corner, deg": last(max, "corner", family),
        "front angle without a winglet, deg": last(max, "front_angle_deg", [r for r in today if r["group"] != "winglet"]),
        "front angle of a winglet, deg": last(max, "front_angle_deg", [r for r in today if r["group"] == "winglet"]),
        "least thickness": last(min, "tc_min", today),
        "greatest thickness": last(max, "tc_max", today),
        "least tip thickness of a narrow tip, mm": last(min, "tip_thickness_mm", [r for r in today if number(r, "tip_chord_mm") < NARROW_MM]),
    }


def rules(row, limit, closing):
    """Every rule that holds, in the order of CLASSES. Slope and narrow tip are compared unrounded, as the mesher does; every other
    measure to the places it is printed with (thickness and tip face share 6, the rest 4), and its limit is read from the same print."""
    at = {name: value for name, (value, _) in limit.items()}
    steep = row["slope"] > SLOPE
    closes = any(no_harder(row, wing) for wing in closing)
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
    The mesher that the card may recommend. The closing-tip mesher only for a foil that is inside ONE of its shown wings in every measure, which
    also covers every other rule that holds. Today's mesher only where no other rule holds.
    """
    mesher = dict(CLASSES)[named]
    return mesher if (any(inside(row, wing) for wing in closing) if mesher == "closing-tip" else not also) else None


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
    limit, closing = limits(family, kept), shown(rows, family)
    print("LIMITS")
    for name, (value, wing) in limit.items():
        print(f"  {name}: {value!r} ({wing})")
    print("THE CLOSING-TIP MESHER WAS SHOWN ON")
    for row in closing:
        print(f"  {row['wing']}: tip face {row['face_share']:.6f}, turn {row['turn']:.4f} mm, slope {row['slope']:.4f}, thickness {row['tc_min']} to {row['tc_max']}, "
              f"tip {row['tip_thickness_mm']} mm, front angle {row['front_angle_deg']}")

    lines, faults, mesher = ["set\twing\tclass\talso\trecommended\ttoday\tslope\tface_share\ttightest_turn_mm\ttc_min\ttc_max\ttip_chord_mm\tfront_angle_deg\tfront_corner_deg"], [], dict(CLASSES)
    counts, kept_in, passed_in, met = collections.Counter(), collections.Counter(), collections.Counter(), []
    for row in rows:
        fitting = rules(row, limit, closing)
        if not fitting:
            raise SystemExit(f"{row['wing']} has no class")
        named, *also = fitting
        also = [name for name in also if name != "plain-tip"]
        mend = recommended(named, also, row, closing)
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
