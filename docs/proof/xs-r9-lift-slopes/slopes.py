"""XS r9, sections 2 and 3 of the rule (stdlib only). From the repo root:

    py -3.15 docs/proof/xs-r9-lift-slopes/slopes.py measured docs/proof/xs-r9-lift-slopes/figure-second.csv               the readings, the scatter, the second tunnel, the planted faults
    py -3.15 docs/proof/xs-r9-lift-slopes/slopes.py judge <the same> <estimate.csv>   the lattice, the estimate and XFOIL against them
"""

from collections import defaultdict
from csv import DictReader
import math
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
COUNTED = (1.0, 1.5, 2.0, 3.0)
# The design lift. NACA 44xx: the mean line NACA 64 of Report 824 has 0.76 at 6 % camber, scaled to 4 %. NACA 230xx: 0.30. The others carry it in their name.
DESIGN = {"4412": 0.76 * 4 / 6, "4415": 0.76 * 4 / 6, "641-412": 0.4, "23012": 0.3, "23015": 0.3, "64-409": 0.4, "642-415": 0.4, "641A212": 0.2, "641-612": 0.6, "632-415": 0.4, "652-415": 0.4, "662-415": 0.4}
SHOWN = {"0012": 0.3, "641-012": 0.3}  # symmetric: "a few tenths in lift coefficient above and below zero lift" (TN 1945)
READING = 0.0005
T = {2: 12.706, 3: 4.303, 4: 3.182, 5: 2.776, 6: 2.571, 7: 2.447, 8: 2.365, 9: 2.306, 10: 2.262, 11: 2.228, 12: 2.201}  # Student's t, 95 %, by the number of sections
# NREL/TP-442-7815, NACA 4415, clean: tables B2; B3 and B4; B5 and B6; without run 112, which table B4 prints at Re 0.75e6. Rows (angle, lift) from zero lift to beyond the design lift.
OHIO = {1.0: ((-4.1, .02), (-2.1, .23), (0.0, .42), (2.1, .63)), 1.25: ((-4.0, .01), (-2.1, .22), (0.0, .44), (0.0, .42), (2.1, .63), (-4.0, .03), (-2.1, .21), (0.0, .42), (2.1, .64)),
        1.5: ((-3.9, .02), (-2.1, .21), (0.0, .42), (2.1, .64), (-3.9, .03), (0.0, .44))}


def reading(path):
    with open(path, newline="", encoding="utf-8-sig") as stream:
        out = {}
        for r in DictReader(stream):
            re = float(r["re_million"])
            for kind in ("symbol_slope", "line_slope"):
                value = (r[kind] or "").strip()
                out[int(r["panel"]), r["section"], re, kind] = float(value) if value else None
        return out


def measured(second_path):
    one, two = reading(HERE / "figure-first.csv"), reading(second_path)
    values, far = defaultdict(list), []
    for key, a in sorted(one.items()):
        b = two.get(key)
        if a is None or b is None:
            if (a is None) != (b is None) and key[2] in COUNTED:
                print("read by one alone:", key, a, b)
            continue  # only what both could read
        both = [v for v in (a, b) if v is not None]
        if len(both) == 2 and abs(a - b) > 0.001:
            far.append((key, a, b))
        values[key[1], key[2], key[3]] += both
    print("readings more than 0.001 apart:", far or "none")
    mean = {k: sum(v) / len(v) for k, v in values.items() if v}
    gaps = [mean[s, re, k] - mean[s, re, "line_slope"] for s, re, k in mean if k == "symbol_slope" and re in COUNTED and (s, re, "line_slope") in mean]
    scatter = math.sqrt(sum(g * g for g in gaps) / len(gaps))
    print(f"scatter of {len(gaps)} symbols about the lines of the report: {scatter:.5f} per degree; U = {math.hypot(READING, scatter):.5f}")
    return {(s, re): v for (s, re, k), v in mean.items() if k == "symbol_slope"}, math.hypot(READING, scatter), far


def line(points):
    mx, my = (sum(p[i] for p in points) / len(points) for i in (0, 1))
    slope = sum((x - mx) * (y - my) for x, y in points) / sum((x - mx) ** 2 for x, _ in points)
    return slope, mx - my / slope


def window(points, design, low=0.0):
    """The best straight line through the points between zero lift and the design lift, with the two ends of the window put in by straight lines."""
    points = sorted(points)
    inside = [p for p in points if low <= p[1] <= design]
    for edge in (low, design):
        for (x1, y1), (x2, y2) in zip(points, points[1:]):
            if (y1 - edge) * (y2 - edge) < 0:
                inside.append((x1 + (edge - y1) * (x2 - x1) / (y2 - y1), edge))
                break
    return line(inside)


def second_tunnel(slopes):
    away = []
    for re, points in OHIO.items():
        value, _ = window(points, DESIGN["4415"])
        langley = slopes.get(("4415", re))
        print(f"second tunnel, NACA 4415, Re {re}e6: {value:.4f}" + (f", Langley {langley:.4f}, distance {value - langley:+.4f}" if langley else ""))
        if langley:
            away.append(abs(value - langley))
    print(f"half of the mean distance: {sum(away) / len(away) / 2:.4f} per degree")
    return sum(away) / len(away) / 2


def verdict(name, estimate, slopes, u, extra, quiet=False, counted=COUNTED):
    """`estimate(section, re)` gives a slope or None."""
    table, means, intervals = {}, [], []
    for re in counted:
        row = {}
        for s in DESIGN:
            value, m = estimate(s, re), slopes.get((s, re))
            if value is not None and m:
                row[s] = (value / m - 1, u / m)
        table[re] = row
        q = [v for v, _ in row.values()]
        mean = sum(q) / len(q)
        error = math.sqrt(sum((v - mean) ** 2 for v in q) / (len(q) - 1) / len(q)) * T[len(q)]
        wide = math.hypot(error, extra / (sum(slopes[s, re] for s in row) / len(row)))
        means.append(mean)
        intervals.append(wide)
    by_section = {s: [table[re][s][0] for re in counted if s in table[re]] for s in DESIGN}
    positive = sum(sum(v) / len(v) > 0 for v in by_section.values() if v)
    above = sum(m - w > 0 for m, w in zip(means, intervals))
    word = ("HIGH IN GENERAL" if above >= 3 and positive >= math.ceil(0.8 * len([v for v in by_section.values() if v])) else "WITHIN" if all(abs(m) <= w <= 0.03 for m, w in zip(means, intervals)) else "NOT SHOWN")
    if not quiet:
        print(f"\n{name}: {word}; {above} of {len(counted)} intervals above zero, {positive} of {len([v for v in by_section.values() if v])} sections positive")
        print("  Re (1e6) | mean q | 95 % interval | " + " | ".join(DESIGN))
        for re, m, w in zip(counted, means, intervals):
            cells = [f"{table[re][s][0]:+.1%} {'high' if table[re][s][0] > table[re][s][1] else 'low' if table[re][s][0] < -table[re][s][1] else 'within'}" if s in table[re] else "-" for s in DESIGN]
            print(f"  {re} | {m:+.1%} | {m - w:+.1%} to {m + w:+.1%} | " + " | ".join(cells))
    return word


def planted(slopes, u, extra):
    same = verdict("", lambda s, re: slopes.get((s, re)), slopes, u, extra, True)
    more = verdict("", lambda s, re: slopes[s, re] * 1.05 if (s, re) in slopes else None, slopes, u, extra, True)
    two = verdict("", lambda s, re: slopes[s, re] * (1.05 if s in ("4412", "23012", "64-409", "652-415") else 1) if (s, re) in slopes else None, slopes, u, extra, True)
    ok = (same, more, two == "HIGH IN GENERAL") == ("WITHIN", "HIGH IN GENERAL", False)
    print(f"{'PASS' if ok else 'FAIL'} planted: the measured slopes give {same}; 5 % more gives {more}; 5 % more on four sections alone gives {two}")
    return ok


def main():
    slopes, u, far = measured(sys.argv[2])
    extra = second_tunnel(slopes)
    ok = planted(slopes, u, extra) and not far
    if sys.argv[1] == "judge":
        rows = defaultdict(list)
        with open(sys.argv[3], newline="") as stream:
            for r in DictReader(stream):
                rows[r["source"], r["section"], int(r["re"]) / 1e6, int(r["ncrit"])].append((float(r["alpha"]), float(r["cl"])))

        with open(Path(sys.argv[3]).with_name("lattice.csv"), newline="") as stream:
            drawn = {r["section"]: (float(r["slope"]), float(r["zero_lift"]) - float(r["frame_turn"] or 0), r["counted"] == "yes") for r in DictReader(stream)}
        stays = {s for s, v in drawn.items() if v[2]}

        def of(source, ncrit, design=DESIGN, low=0.0):
            def slope(s, re):
                points = rows[source, s, re, ncrit]
                return window(points, design[s], low)[0] if len(points) > 5 else None
            return slope

        verdict("COUNTED the lattice of the product", lambda s, re: drawn[s][0] if s in stays else None, slopes, u, extra)
        verdict("COUNTED the estimate, Ncrit 9", of("product", 9), slopes, u, extra)
        verdict("XFOIL 6.99, Ncrit 9, the same sections", lambda s, re: of("xfoil", 9)(s, re) if s in stays else None, slopes, u, extra)
        verdict("shown: the lattice, all twelve sections", lambda s, re: drawn[s][0] if s in drawn else None, slopes, u, extra)
        verdict("shown: the estimate on the sections as the product brings them in, Ncrit 9", of("imported", 9), slopes, u, extra)
        verdict("shown: XFOIL 6.99, Ncrit 9, all twelve sections", of("xfoil", 9), slopes, u, extra)
        verdict("shown: the lattice at Re 0.7e6, the sections that stay (the verdict word does not apply)", lambda s, re: drawn[s][0] if s in stays else None, slopes, u, extra, counted=(0.7,))
        for name, chosen in (("the sections that stay", stays), ("all twelve", set(drawn))):
            factors = [(re, [slopes[s, re] / drawn[s][0] for s in DESIGN if s in chosen and s in drawn and (s, re) in slopes]) for re in (0.7, *COUNTED)]
            print(f"\nmeasured slope over that of the lattice, mean and range, {name}: " + "; ".join(f"Re {re}e6: {sum(f) / len(f):.3f} ({min(f):.2f} to {max(f):.2f}, {len(f)})" for re, f in factors))
        for ncrit in (4, 2):
            verdict(f"shown: the estimate, Ncrit {ncrit}", of("product", ncrit), slopes, u, extra)
        verdict("shown: the estimate, Ncrit 9, window 0 to 0.8", of("product", 9, dict.fromkeys(DESIGN, 0.8)), slopes, u, extra)
        print("\nzero-lift angle in degrees from the axis of the ordinates of TN 1945, and slope per degree at Re 1e6 and 3e6: section | lattice | estimate | XFOIL | slope measured at 1e6 / 3e6")
        for s in (*DESIGN, *SHOWN):
            low, design = (-SHOWN[s], SHOWN[s]) if s in SHOWN else (0.0, DESIGN[s])
            cells = [f"{drawn[s][1]:.2f}, {drawn[s][0]:.4f}" if s in drawn else "-"]
            for source in ("product", "xfoil"):
                pair = [window(rows[source, s, re, 9], design, low) for re in (1.0, 3.0) if len(rows[source, s, re, 9]) > 5]
                cells.append("; ".join(f"{z:.2f}, {a:.4f}" for a, z in pair))
            print(f"{s} | " + " | ".join(cells) + " | " + " / ".join(f"{slopes[s, re]:.4f}" if (s, re) in slopes else "-" for re in (1.0, 3.0)))
    return ok


if __name__ == "__main__":
    sys.exit(0 if main() else 1)
