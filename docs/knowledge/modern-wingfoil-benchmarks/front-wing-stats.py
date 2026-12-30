#!/usr/bin/env python3
"""Statistics of the sourced front-wing table, and the test of the AI estimates against it.

    py -3.15 front-wing-stats.py              counts, medians and quartiles by class; stated values that disagree
    py -3.15 front-wing-stats.py --near       root over mean chord by class and brand, and where 115 mm at 800 cm2 stands
    py -3.15 front-wing-stats.py --claims     the web summary's ranges against the sourced wings
    py -3.15 front-wing-stats.py --estimates  how far the AI estimates are from the sourced values
    py -3.15 front-wing-stats.py --self-test  the refusals fire

The class is an aspect-ratio band and is computed here; the maker's words stay in the column class_of_use.
Only rows with in_statistics = yes are counted, so a second source of one wing is not a second wing.
"""
import csv
from pathlib import Path
import statistics
import sys

HERE = Path(__file__).resolve().parent
MEASURED = HERE / "front-wing-measurements.csv"
ESTIMATES = HERE / "front-wing-ai-estimates.csv"
CLASSES = (("AR 11 and more", 11.0, 99.0), ("AR 7.5 to 11", 7.5, 11.0), ("AR under 7.5", 0.0, 7.5))
FEWEST_FOR_QUARTILES = 5
FEWEST_FOR_A_VERDICT = 8
TOLERANCE = 0.03
# The web summary's classes: least and most of aspect ratio, root chord mm, thickness %, thickness mm.
CLAIMS = (("ultra-high aspect, race", (11, 99), (80, 115), (8.5, 10.5), (9, 12)),
          ("mid to high aspect", (7.5, 10.5), (115, 155), (10.5, 13), (12, 18)),
          ("low aspect", (4.5, 7), (165, 250), (13, 16), (19, 32)))
# Series of the AI table that also have sourced root chords: least and most span in mm, from the AI table's own size text.
SERIES_SPANS = {"Fireball": (880, 1750), "ART V2": (819, 1099), "Surge": (740, 1240), "Spitfire": (620, 1180)}


class Refused(ValueError):
    """A row that must not enter the table."""


def number(row, column):
    return float(row[column]) if row[column] else None


def check(rows):
    seen = set()
    for line, row in enumerate(rows, 2):
        if not row["url"].startswith("https://") or not row["date_opened"]:
            raise Refused(f"line {line}: no URL or no date opened")
        if row["in_statistics"] == "yes":
            key = (row["brand"], row["model"], row["size"])
            if key in seen:
                raise Refused(f"line {line}: {key} is counted twice")
            seen.add(key)
    return rows


def load(path=MEASURED):
    with path.open(encoding="utf-8", newline="") as stream:
        return check(list(csv.DictReader(stream)))


def derive(row):
    """Aspect ratio and mean chord come from area and span; without an area, from the stated aspect ratio."""
    area, span, stated = number(row, "area_cm2"), number(row, "span_mm"), number(row, "ar_stated")
    ar = span**2 / (area * 100) if area else stated
    mean = span / ar
    root, thickness = number(row, "root_chord_mm"), number(row, "max_thickness_mm")
    return {"name": f"{row['brand']} {row['model']} {row['size']}", "brand": row["brand"], "ar": ar, "area": area, "span": span,
            "root chord mm": root, "mean chord mm": mean, "thickness mm": thickness,
            "thickness % of root chord": 100 * thickness / root if thickness and root else None,
            "root over mean chord": root / mean if root else None, "chord is inferred": row["note"].startswith("Inferred")}


def counted(rows):
    return [derive(row) for row in rows if row["in_statistics"] == "yes"]


def summary(values):
    values = sorted(values)
    if len(values) < FEWEST_FOR_QUARTILES:
        return f"n {len(values):3}  values " + ", ".join(f"{v:.4g}" for v in values)
    low, middle, high = statistics.quantiles(values, n=4, method="inclusive")
    return f"n {len(values):3}  median {middle:6.4g}  quartiles {low:6.4g} to {high:6.4g}  least {values[0]:6.4g}  most {values[-1]:6.4g}"


def report(rows):
    wings = counted(rows)
    print(f"{len(rows)} rows, {len(wings)} wings counted, {len({w['brand'] for w in wings})} brands")
    for title, low, high in (*CLASSES, ("all", 0.0, 99.0)):
        members = [w for w in wings if low <= w["ar"] < high]
        print(f"\n{title}: {len(members)} wings of {', '.join(sorted({w['brand'] for w in members}))}")
        for measure in ("root chord mm", "mean chord mm", "thickness mm", "thickness % of root chord", "root over mean chord"):
            having = [w for w in members if w[measure] is not None]
            brands = {}
            for wing in having:
                brands[wing["brand"]] = brands.get(wing["brand"], 0) + 1
            print(f"  {measure:26} {summary([w[measure] for w in having])}")
            if measure.startswith("thickness %"):
                print(f"  {'':26} by brand: {', '.join(f'{b} {n}' for b, n in sorted(brands.items()))}")
    print(f"\nStated values that differ from area and span by more than {TOLERANCE:.0%}:")
    for row in rows:
        if not row["area_cm2"]:
            continue
        wing = derive(row)
        for column, computed in (("ar_stated", wing["ar"]), ("mean_chord_mm", wing["mean chord mm"])):
            stated = number(row, column)
            if stated and abs(stated / computed - 1) > TOLERANCE:
                print(f"  {wing['name']}: {column} {stated:g}, computed {computed:.4g} ({stated / computed - 1:+.1%})")


def near(rows):
    """Root over mean chord takes size and aspect ratio out; first show whether the ratio moves, then compare."""
    wings = [w for w in counted(rows) if w["root over mean chord"]]
    ratio = [w["root over mean chord"] for w in wings]
    print("Root over mean chord, by class")
    for title, low, high in CLASSES:
        print(f"  {title:16} {summary([w['root over mean chord'] for w in wings if low <= w['ar'] < high])}")
    print("by brand")
    for brand in sorted({w["brand"] for w in wings}):
        print(f"  {brand:16} {summary([w['root over mean chord'] for w in wings if w['brand'] == brand])}")
    print(f"all\n  {'':16} {summary(ratio)}")
    print(f"without the rows whose root chord is an inferred reading\n  {'':16} "
          f"{summary([w['root over mean chord'] for w in wings if not w['chord is inferred']])}")
    print(f"rank correlation of the ratio with aspect ratio: {statistics.correlation([w['ar'] for w in wings], ratio, method='ranked'):+.2f}")
    print("\nA root chord of 115 mm with 800 cm2")
    for span in (950, 900, 850):
        value = 115 * span / 80000
        print(f"  span {span} mm: AR {span**2 / 80000:.1f}, mean chord {80000 / span:.1f} mm, root over mean {value:.2f}; "
              f"{sum(r < value for r in ratio)} of {len(ratio)} wings are lower")
    share = [(w["thickness % of root chord"], w["brand"]) for w in wings if w["thickness % of root chord"]]
    over = [brand for value, brand in share if value > 12]
    others = [value for value, brand in share if brand != "Sabfoil"]
    print(f"\nThickness over 12 % of root chord: {len(over)} of {len(share)}, of which Sabfoil {over.count('Sabfoil')}; "
          f"other brands {min(others):.2f} to {max(others):.2f} % (n {len(others)}); least of all {min(share)[0]:.2f} %")


def claims(rows):
    wings = counted(rows)
    for title, band, *ranges in CLAIMS:
        members = [w for w in wings if band[0] <= w["ar"] <= band[1]]
        print(f"\n{title}, AR {band[0]} to {band[1]}: {len(members)} wings")
        for measure, (least, most) in zip(("root chord mm", "thickness % of root chord", "thickness mm"), ranges):
            values = [w[measure] for w in members if w[measure] is not None]
            print(f"  {measure:26} claimed {least:g} to {most:g}: {sum(v < least for v in values)} under, "
                  f"{sum(least <= v <= most for v in values)} inside, {sum(v > most for v in values)} over")
    for measure, claimed in (("root chord mm", 145), ("thickness % of root chord", 12), ("thickness mm", 16)):
        values = [w[measure] for w in wings if w[measure] is not None]
        print(f"\nmean of all, {measure}: claimed about {claimed}, sourced {statistics.mean(values):.4g} (n {len(values)})")
    print("\nthickness % by brand, median: " + ", ".join(
        f"{brand} {statistics.median(v):.1f} (n {len(v)})" for brand in sorted({w['brand'] for w in wings})
        if (v := [w["thickness % of root chord"] for w in wings
                  if w["brand"] == brand and w["thickness % of root chord"] is not None])))


def estimates(rows):
    with ESTIMATES.open(encoding="utf-8", newline="") as stream:
        table = {row["series"]: row for row in csv.DictReader(stream)}
    groups = {"marked as estimated in the table": [], "said to rest on a source in the table": []}
    for row in rows:
        series = {"ART v2": "ART V2"}.get(row["model"], row["model"])
        if row["brand"] != "AXIS" or series not in SERIES_SPANS or row["in_statistics"] != "yes":
            continue
        guess, (small, large) = table[series], SERIES_SPANS[series]
        least, most = float(guess["root_least_mm"]), float(guess["root_most_mm"])
        # The table gives a range for a series, not a value for a size: a straight line in span joins its two ends.
        value = least + (most - least) * (number(row, "span_mm") - small) / (large - small)
        root = number(row, "root_chord_mm")
        group = "marked as estimated in the table" if guess["claim_in_the_table"].startswith("Est") else "said to rest on a source in the table"
        groups[group].append((f"{series} {row['size']}", value, root, value / root - 1, least <= root <= most))
    for title, items in groups.items():
        print(f"\nRoot chord, series {title}: {len(items)} wings")
        for name, value, root, error, inside in items:
            print(f"  {name:14} table {value:6.1f}  sourced {root:6.1f}  {error:+6.1%}  {'' if inside else 'outside the range of the table'}")
        if len(items) < FEWEST_FOR_A_VERDICT:
            print("  too few to tell")
            continue
        errors = [abs(item[3]) for item in items]
        print(f"  median error {statistics.median(errors):.1%}, largest {max(errors):.1%}, "
              f"mean signed {statistics.mean(item[3] for item in items):+.1%}, outside the range {sum(not item[4] for item in items)}")
    print("\nThickness: no wing of the AI table has a sourced thickness that the table did not itself repeat; it cannot be told")


def self_test():
    good = load()
    for title, broken in (("a row with no URL", {**good[0], "url": ""}), ("a wing counted twice", good[0])):
        try:
            check([*good, broken])
        except Refused as error:
            print(f"PASS refuses {title}: {error}")
        else:
            print(f"FAIL accepts {title}")
            return 1
    ok = "quartiles" not in summary([1, 2, 3, 4]) and "quartiles" in summary([1, 2, 3, 4, 5])
    print("PASS no quartile under five wings" if ok else "FAIL quartile rule")
    return 0 if ok else 1


def main(arguments):
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if arguments == ["--self-test"]:
        return self_test()
    views = {(): report, ("--near",): near, ("--claims",): claims, ("--estimates",): estimates}
    view = views.get(tuple(arguments))
    if view is None:
        print(__doc__)
        return 2
    try:
        view(load())
    except Refused as error:
        print(f"refused: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
