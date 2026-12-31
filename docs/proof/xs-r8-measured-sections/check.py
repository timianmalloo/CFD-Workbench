"""XS r8, the rule of README section 3 (stdlib only). From the repo root:

    py -3.15 docs/proof/xs-r8-measured-sections/check.py tables              the tunnels alone: their difference and U; and the planted faults
    py -3.15 docs/proof/xs-r8-measured-sections/check.py judge <estimate> <drag|lift>    the estimate of the probe against the tables

Exit 0 when the planted faults are refused. A point outside is a result and not an error.
"""

from csv import DictReader
from collections import defaultdict
import math
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
COUNTED, WATER = (200000, 300000), (1090000, 1310000)
LIFTS, ANGLES = [round(0.2 + 0.1 * i, 1) for i in range(9)], list(range(-2, 7))
WIDE_DRAG, WIDE_LIFT = 0.05, 0.02
CATALOG_TURN = 0.174  # the catalog keeps NACA 4412 on its own chord, 0.174 degrees from the NACA axis of the tunnel (catalog.tsv; README, section 6)
LANGLEY_CD = {200000: 0.00026, 300000: 0.00022}  # NASA TM-4062, table A1, at 4 degrees


def measured():
    out = defaultdict(list)
    with open(HERE / "measured.csv", newline="") as stream:
        for r in DictReader(stream):
            out[r["set"], int(r["re"])].append((float(r["alpha"]), float(r["cl"]), float(r["cd"] or "nan")))
    return out


def line(points, x):
    """Straight between the two neighbours of x, never beyond the points. Repeats of one x are averaged."""
    groups = defaultdict(list)
    for px, py in points:
        groups[px].append(py)
    xs = sorted(groups)
    for a, b in zip(xs, xs[1:]):
        if a <= x <= b:
            ya, yb = (sum(groups[q]) / len(groups[q]) for q in (a, b))
            return ya + (yb - ya) * (x - a) / (b - a)
    return None


def lift(rows, alpha):
    return line([(a, cl) for a, cl, _ in rows], alpha)


def drag(rows, cl):
    """Drag at a lift, from the rows up to the angle of the largest lift, in order of lift."""
    top = max(rows, key=lambda r: r[1])[0]
    return line([(c, d) for a, c, d in rows if a <= top], cl)


def drag_uncertainty(cd1, cd2, re):
    delta = math.log(cd1 / cd2)
    mean = math.sqrt(cd1 * cd2)
    return delta, math.sqrt((0.023 ** 2 + (LANGLEY_CD[re] / cd2) ** 2) / 4 + (delta / 2) ** 2 + (0.00005 / mean) ** 2)


def lift_uncertainty(cl1, cl2, repeat):
    """`repeat`: the lift run of A1 less its drag run, at the same angle."""
    delta = cl1 - cl2
    own = (0.015 * cl1) ** 2 + (0.08 * 0.11) ** 2
    return delta, math.sqrt((own + 0.001 ** 2) / 4 + (delta / 2) ** 2 + (repeat / 2) ** 2)


def tunnels(data, re):
    """The tunnels alone: (quantity, x, value of A1, value of A2, their difference, U, undecided)."""
    one, two = data["A1", re], data["A2", re]
    for cl in LIFTS:
        a, b = drag(one, cl), drag(two, cl)
        if a and b:
            delta, u = drag_uncertainty(a, b, re)
            yield "drag", cl, a, b, delta, u, abs(delta) > WIDE_DRAG
    for alpha in ANGLES:
        a, b = lift(one, alpha), lift(two, alpha)
        if a is not None and b is not None:
            repeat = lift(data["A1-lift", re], alpha) - a
            delta, u = lift_uncertainty(a, b, repeat)
            yield "lift", alpha, a, b, delta, u, abs(delta) > WIDE_LIFT or abs(repeat) > WIDE_LIFT


def errors(data, re, estimate1, estimate2):
    """(quantity, x, e1, e2, E, U, verdict) with the estimate on each tunnel's own contour, as rows (alpha, cl, cd)."""
    for quantity, x, a, b, _, u, wide in tunnels(data, re):
        if quantity == "drag":
            p, q = drag(estimate1, x), drag(estimate2, x)
            e = None if p is None or q is None else (math.log(p / a), math.log(q / b))
        else:
            p, q = lift(estimate1, x), lift(estimate2, x)
            e = None if p is None or q is None else (p - a, q - b)
        mean = None if e is None else sum(e) / 2
        yield quantity, x, e, mean, u, "undecided" if wide else "no estimate" if e is None else "pass" if abs(mean) <= u else "outside"


def planted(data):
    """A tunnel in the place of the estimate; each fault must be refused at every point that is decided for drag or for lift."""
    ok = True
    for re in COUNTED:
        same = [data["A1", re], data["A2", re]]
        for name, quantity, change in (
                ("unchanged", None, lambda rows: rows),
                ("drag 10 % off", "drag", lambda rows: [(a, c, d * 1.1) for a, c, d in rows]),
                ("angle 0.5 degrees off", "lift", lambda rows: [(a - 0.5, c, d) for a, c, d in rows])):
            found = [r[5] for r in errors(data, re, *map(change, same)) if (quantity is None or r[0] == quantity) and r[5] in ("pass", "outside")]
            if not found:
                print(f"NOT TESTABLE at Re {re}: {name}: no decided point, so no verdict can be wrong")
                continue
            good = all(v == ("pass" if quantity is None else "outside") for v in found)
            ok &= good
            print(f"{'PASS' if good else 'FAIL'} planted at Re {re}: {name}: {len(found)} decided points, {found.count('outside')} outside")
    other = [data["A1", 300000], data["A2", 300000]]
    found = [r[5] for r in errors(data, 200000, *other) if r[0] == "drag" and r[5] in ("pass", "outside")]
    good = bool(found) and "pass" not in found
    print(f"{'PASS' if good else 'FAIL'} planted: the drag of Re 3e5 judged as 2e5: {len(found)} decided points, {found.count('outside')} outside")
    ok &= good
    for re in WATER:
        shifted = [(a - 0.5, c, d) for a, c, d in data["B", re]]
        found = [abs(lift(shifted, a) - m) <= water_uncertainty(m) for a in ANGLES if (m := lift(data["B", re], a)) is not None and lift(shifted, a) is not None]
        good = bool(found) and not any(found)
        ok &= good
        print(f"{'PASS' if good else 'FAIL'} planted in water at Re {re}: angle 0.5 degrees off: {len(found)} points, {found.count(False)} outside")
    return ok


def water_uncertainty(cl):
    return math.hypot(0.025 * cl, 0.013)


def tables(data):
    print("Re | quantity | at | A1 | A2 | difference | U | state")
    for re in COUNTED:
        rows = list(tunnels(data, re))
        for quantity, x, a, b, delta, u, wide in rows:
            digits = 4 if quantity == "drag" else 3
            print(f"{re} | {quantity} | {x} | {a:.{digits}f} | {b:.{digits}f} | {delta:+.3f} | {u:.3f} | {'undecided' if wide else 'decided'}")
        for quantity in ("drag", "lift"):
            wide = [r[6] for r in rows if r[0] == quantity]
            print(f"{re} | {quantity}: {wide.count(False)} of {len(wide)} decided{'; no verdict' if wide.count(True) > len(wide) / 2 else ''}")
    return planted(data)


def judge(data, path, asked):
    estimate = defaultdict(list)
    with open(path, newline="") as stream:
        for r in DictReader(stream):
            estimate[r["contour"], int(r["re"]), float(r["ncrit"]), r["source"]].append((float(r["alpha"]), float(r["cl"]), float(r["cd"])))
    ok = planted(data)
    for source in ("product", "xfoil"):
        for ncrit in (9.0, 7.0, 11.0, 2.0, 4.0):
            for re in COUNTED:
                one, two = estimate["A1", re, ncrit, source], estimate["A2", re, ncrit, source]
                if not one or not two:
                    continue
                rows = list(errors(data, re, one, two))
                counts = "COUNTED" if source == "product" and ncrit == 9 else "shown"
                for quantity in (asked,):
                    mine = [r for r in rows if r[0] == quantity]
                    means = [r[3] for r in mine if r[5] in ("pass", "outside")]
                    print(f"\n{counts} {source} Ncrit {ncrit:g} Re {re} {quantity}: {len([r for r in mine if r[5] == 'pass'])} pass, {len([r for r in mine if r[5] == 'outside'])} outside, "
                          f"{len([r for r in mine if r[5] == 'undecided'])} undecided; mean of the decided {sum(means) / len(means) if means else math.nan:+.3f}")
                    if counts == "COUNTED" or source == "xfoil" and ncrit == 9 or quantity == "lift" and ncrit in (2, 4):
                        for _, x, e, mean, u, verdict in mine:
                            print(f"  {x} | {'-' if e is None else f'{e[0]:+.3f} / {e[1]:+.3f} | {mean:+.3f}'} | U {u:.3f} | {verdict}")
    for re in (*WATER, 800000) if asked == "lift" else ():
        for ncrit in (2.0, 4.0, 9.0):
            rows, line_ = estimate["B", re, ncrit, "product"], []
            for alpha in ANGLES:
                m, p = lift(data["B", re], alpha), lift(rows, alpha + CATALOG_TURN)
                if m is not None and p is not None:
                    u = water_uncertainty(m)
                    line_.append(f"{alpha}: {p - m:+.3f} (U {u:.3f}) {'pass' if abs(p - m) <= u else 'OUTSIDE'}")
            print(f"\n{'COUNTED' if re in WATER else 'shown'} B lift Re {re} Ncrit {ncrit:g}: " + "; ".join(line_))
    return ok


if __name__ == "__main__":
    sys.exit(0 if {"tables": tables, "judge": judge}[sys.argv[1]](measured(), *sys.argv[2:]) else 1)
