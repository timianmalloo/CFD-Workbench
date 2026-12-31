"""Judge the product's section estimate against XFOIL by the rule of README, section 2 (stdlib only). From the repo root:

    py -3.15 docs/proof/xs-r7-cambered-sections/judge.py selftest
    py -3.15 docs/proof/xs-r7-cambered-sections/judge.py grid <product.tsv> <xfoil.tsv>
    py -3.15 docs/proof/xs-r7-cambered-sections/judge.py filled <product.tsv> <xfoil.tsv> <filled.tsv>
    py -3.15 docs/proof/xs-r7-cambered-sections/judge.py wing <strips.tsv> <totals.tsv> <xfoil.tsv>

Exit 0 when the controls hold, 1 when one does not. A section that fails is a result and not an error.
"""

from collections import Counter, defaultdict
from csv import DictReader
import math
from pathlib import Path
import sys

CL_LIMIT, LN_CD_LIMIT = 0.02, 0.03
SAME_CL, SAME_LN_CD = 0.002, 0.003  # two starts of XFOIL give one answer
BETWEEN = "between"  # a value filled between neighbours (absent-points.md), judged inside or outside by a margin of those two
JUDGED, ABOVE, BELOW = (200000, 500000, 1000000), 1500000, 100000
NCRITS, ALPHAS, SHORTEST_RUN = (2, 4, 9), range(-4, 11), 3
LOW_RE = ("cfdw-tip-ramp-084",)  # Re 1e5 counts for this one
SPIKE = Path("docs/proof/spike-ana-1/data")


def table(path):
    with open(path, newline="") as stream:
        return list(DictReader(stream, delimiter="\t"))


def reference(starts):
    """One XFOIL answer from the starts that converged, or None with the reason."""
    if not starts:
        return None, "absent"
    values = list(starts.values())
    if len(values) == 2 and (abs(values[0][0] - values[1][0]) > SAME_CL or abs(math.log(values[0][1] / values[1][1])) > SAME_LN_CD):
        return None, "two answers"
    return starts.get("fresh", values[0]), ""


def difference(product, xfoil):
    return product[0] - xfoil[0], math.log(product[1] / xfoil[1])


def inside(d):
    return abs(d[0]) <= CL_LIMIT and abs(d[1]) <= LN_CD_LIMIT


def state(product, xfoil_by_shape, shapes="DF"):
    """'inside', 'outside' or 'absent'. A point is inside only when it is inside for the drawn and for the fitted shape."""
    found = [reference(xfoil_by_shape.get(shape, {}))[0] for shape in shapes]
    results = []
    for shape, x in zip(shapes, found):
        if x is None:
            results.append("absent")
        elif BETWEEN in xfoil_by_shape[shape]:
            d = [abs(v) for v in difference(product, x)]
            results.append("inside" if d[0] <= CL_LIMIT - SAME_CL and d[1] <= LN_CD_LIMIT - SAME_LN_CD else "outside" if d[0] > CL_LIMIT + SAME_CL or d[1] > LN_CD_LIMIT + SAME_LN_CD else "absent")
        else:
            results.append("inside" if inside(difference(product, x)) else "outside")
    return next((r for r in ("outside", "absent") if r in results), "inside")


def runs(held):
    """The unbroken runs of whole degrees that are long enough to count."""
    out, run = [], []
    for alpha in [*ALPHAS, None]:
        if alpha in held:
            run.append(alpha)
        else:
            if len(run) >= SHORTEST_RUN:
                out.append((run[0], run[-1]))
            run = []
    return out


def judged(section):
    return (BELOW, *JUDGED) if section in LOW_RE else JUDGED


def verdict(product, xfoil, section, reynolds=None, ncrits=NCRITS, shapes="DF"):
    reynolds = reynolds or judged(section)
    held = [a for a in ALPHAS if all(state(product[section, re, n, a], xfoil[section, re, n, a], shapes) == "inside" for re in reynolds for n in ncrits)]
    if len(held) == len(ALPHAS):
        return "checked", [(ALPHAS[0], ALPHAS[-1])]
    return ("checked in part" if runs(held) else "not checked"), runs(held)


def words(answer):
    name, angles = answer
    return name + ("" if name != "checked in part" else ": " + ", ".join(f"{a} to {b}" for a, b in angles))


def read_product(rows, cl="cl", cd="cd", factor=1.0):
    return {(r["section"], int(r["re"]), int(r["ncrit"]), int(r["alpha"])): (float(r[cl]), float(r[cd]) * factor) for r in rows}


def read_xfoil(rows, kind):
    out = defaultdict(lambda: defaultdict(dict))
    for r in rows:
        if r["set"] == kind:
            out[r["section"], int(r["re"]), int(r["ncrit"]), int(float(r["alpha"]))][r["shape"]][r["start"]] = (float(r["cl"]), float(r["cd"]))
    return out


def add_filled(xfoil, path):
    """Put the filled points into the table of XFOIL values; returns their keys with the way each was filled."""
    how = {}
    for r in table(path):
        if r["kind"] == "absent" or r["section"].startswith("wing"):
            continue
        key = r["section"], int(r["re"]), int(r["ncrit"]), int(r["alpha"])
        xfoil[key][r["shape"]] = {BETWEEN if r["kind"] == BETWEEN else "fresh": (float(r["cl"]), float(r["cd"]))}
        how[key, r["shape"]] = r["kind"]
    return how


def filled(product_path, xfoil_path, filled_path):
    rows, xrows = table(product_path), table(xfoil_path)
    product, before, after = read_product(rows), read_xfoil(xrows, "grid"), read_xfoil(xrows, "grid")
    how = add_filled(after, filled_path)
    now = Counter((state(product[k], before[k]), state(product[k], after[k])) for k in product)
    print("points by state, before and after: " + "; ".join(f"{a} to {b} {n}" for (a, b), n in sorted(now.items())))
    print("section | verdict of XS r7 | with filled points | filled points that count (by start, between) | angles still not held")
    for s in dict.fromkeys(r["section"] for r in rows):
        mine = [kind for (k, _), kind in how.items() if k[0] == s and k[1] in judged(s)]
        left = []
        for a in ALPHAS:
            bad = Counter(state(product[s, re, n, a], after[s, re, n, a]) for re in judged(s) for n in NCRITS)
            if bad["inside"] < len(judged(s)) * len(NCRITS):
                left.append(f"{a} ({', '.join(f'{v} {c}' for v, c in bad.items() if v != 'inside')})")
        print(f"{s} | {words(verdict(product, before, s))} | {words(verdict(product, after, s))} | {len(mine)} ({mine.count('start')}, {mine.count(BETWEEN)}) | {', '.join(left) or 'none'}")
    return selftest()


def spike():
    """SPIKE-ANA-1's own six polars of NACA 0012."""
    out = {}
    for re in (200000, 1000000):
        for n in NCRITS:
            for line in (SPIKE / f"polar-re{re}-n{n}.txt").read_text().splitlines():
                fields = line.split()
                if len(fields) == 9 and fields[0].replace("-", "").replace(".", "").isdigit():
                    out[re, n, round(float(fields[0]))] = (float(fields[1]), float(fields[2]))
    return out


def check(ok, text):
    print(("PASS " if ok else "FAIL ") + text)
    return ok


def selftest():
    """The planted faults, on a table whose true answer is known: SPIKE-ANA-1's polars judged against themselves."""
    data = spike()
    points = [k for k in data if -6 <= k[2] <= 5]

    def count(change, shapes=lambda x: {"D": {"fresh": x}, "F": {"fresh": x}}):
        return Counter(state(change(k), shapes(data[k])) for k in points)

    n = len(points)
    ok = check(count(lambda k: data[k]) == {"inside": n}, f"unchanged: all {n} points inside")
    shifted = lambda k: tuple((data[k][i] + data[k[0], k[1], k[2] + 1][i]) / 2 for i in (0, 1))
    ok &= check(count(shifted) == {"outside": n}, "planted: the angle 0.5 degrees off, every point outside")
    ok &= check(count(lambda k: (data[k][0], data[k][1] * 1.05)) == {"outside": n}, "planted: the drag 5 % off, every point outside")
    ok &= check(count(lambda k: data[k], lambda x: {"D": {"fresh": x}, "F": {}}) == {"absent": n}, "planted: one shape without a point, every point absent")
    two = lambda x: {s: {"fresh": x, "continued": (x[0], x[1] * 1.01)} for s in "DF"}
    ok &= check(count(lambda k: data[k], two) == {"absent": n}, "planted: two answers from two starts, every point absent")
    ok &= check(runs([-2, -1, 1, 2, 3, 6]) == [(1, 3)], "a hole breaks a run, and two angles are no run")
    return ok


def grid(product_path, xfoil_path):
    rows, xrows = table(product_path), table(xfoil_path)
    product, xfoil = read_product(rows), read_xfoil(xrows, "grid")
    built_in = {(int(r["re"]), int(r["ncrit"]), int(float(r["alpha"]))): (float(r["cl"]), float(r["cd"])) for r in xrows if r["set"] == "control"}
    old = spike()
    off = [k for k in old if k not in built_in or abs(built_in[k][0] - old[k][0]) > 1e-4 + 1e-9 or abs(built_in[k][1] - old[k][1]) > 1e-5 + 1e-9]
    ok = selftest()
    ok &= check(not off, f"control 1: the built-in NACA 0012 gives SPIKE-ANA-1's polars, {len(old) - len(off)} of {len(old)} points {off or ''}")
    twelve = "naca-0012"
    states = Counter(state(product[twelve, re, n, a], xfoil[twelve, re, n, a]) for re in (200000, 1000000) for n in NCRITS for a in range(-4, 7))
    ok &= check(states["outside"] == 0 and states["inside"] > 0, f"control 2: NACA 0012 by the product's path, Re 2e5 and 1e6, -4 to 6 degrees: {dict(states)}")
    for name, planted in (("angle 0.5 degrees off", read_product(rows, "cl_shifted", "cd_shifted")), ("drag 5 % off", read_product(rows, factor=1.05))):
        got = verdict(planted, xfoil, twelve)
        ok &= check(got[0] == "not checked", f"planted on the real NACA 0012 values: {name}: {words(got)}")

    sections = list(dict.fromkeys(r["section"] for r in rows))
    print("\nVERDICT (Re 2e5, 5e5, 1e6, and 1e5 for the tip section; Ncrit 2, 4, 9; both shapes) | shown only: at Re 1.5e6 | at Re 1e5 | Ncrit 2 and 4 alone | drawn shape alone | fitted shape alone")
    for s in sections:
        print(f"{s} | {words(verdict(product, xfoil, s))} | {words(verdict(product, xfoil, s, (ABOVE,)))} | {words(verdict(product, xfoil, s, (BELOW,)))} | {words(verdict(product, xfoil, s, ncrits=(2, 4)))} | "
              f"{words(verdict(product, xfoil, s, shapes='D'))} | {words(verdict(product, xfoil, s, shapes='F'))}")

    print("\nBY REYNOLDS NUMBER\nsection | Re | inside | outside | absent (two answers) | worst dCl (Ncrit, angle, shape) | worst ln Cd ratio (Ncrit, angle, shape) | worst ln Cd ratio to 6 degrees | mean ln Cd ratio to 6 degrees")
    for s in sections:
        for re in (BELOW, *JUDGED, ABOVE):
            keys = [(s, re, n, a) for n in NCRITS for a in ALPHAS]
            if not any(xfoil[k] for k in keys):
                continue
            c = Counter(state(product[k], xfoil[k]) for k in keys)
            double = sum(any(reference(xfoil[k].get(shape, {}))[1] == "two answers" for shape in "DF") for k in keys)
            d = [(difference(product[k], x), k[2], k[3], shape) for k in keys for shape in "DF" if (x := reference(xfoil[k].get(shape, {}))[0])]
            low = [x for x in d if x[2] <= 6]
            show = lambda x, i: f"{x[0][i]:+.4f} (n{x[1]}, {x[2]}, {x[3]})"
            print(f"{s} | {re} | {c['inside']} | {c['outside']} | {c['absent']} ({double}) | {show(max(d, key=lambda x: abs(x[0][0])), 0)} | {show(max(d, key=lambda x: abs(x[0][1])), 1)} | "
                  f"{show(max(low, key=lambda x: abs(x[0][1])), 1)} | {sum(x[0][1] for x in low) / len(low):+.4f}")

    print("\nANGLES THAT ARE NOT HELD (at the Reynolds numbers that count)")
    for s in sections:
        parts = []
        for a in ALPHAS:
            bad = [(re, n, state(product[s, re, n, a], xfoil[s, re, n, a])) for re in judged(s) for n in NCRITS]
            text = ", ".join(f"{re / 1e5:g}e5/n{n} {st}" for re, n, st in bad if st != "inside")
            if text:
                parts.append(f"{a}: {text}")
        print(f"{s} | " + ("; ".join(parts) or "none"))

    print("\nPOINTS WITH ONE START ALONE (Re/Ncrit/angle/shape, the start that converged)")
    for s in sections:
        alone = [f"{re / 1e5:g}e5/n{n}/{a}/{shape} {next(iter(starts))}" for (name, re, n, a), by in sorted(xfoil.items()) if name == s
                 for shape, starts in sorted(by.items()) if len(starts) == 1]
        print(f"{s} | {len(alone)} | " + ", ".join(alone))

    print("\nSHOWN ONLY: XFOIL against XFOIL, ln Cd ratio and dCl, to 6 degrees and all angles: points, mean, largest |ln Cd ratio|, largest |dCl|")
    base = {k: reference(v.get("F", {}))[0] for k, v in xfoil.items()}
    drawn = {k: reference(v.get("D", {}))[0] for k, v in xfoil.items()}
    others = {"240 panels against 160, fitted": {k: v["F"]["fresh"] for k, v in read_xfoil(xrows, "panels240").items()},
              "trailing edge 0.5 % c open against sharp, fitted": {k: v["F"]["fresh"] for k, v in read_xfoil(xrows, "gap0.005").items()},
              "fitted shape against drawn shape": None}
    for name, other in others.items():
        for s in sections:
            for top in (6, 10):
                pairs = [difference(base[k], drawn[k]) if other is None else difference(other[k], base[k]) for k in (drawn if other is None else other)
                         if k[0] == s and k[1] != BELOW and k[3] <= top and base.get(k) and (other is not None or drawn[k])]
                if pairs:
                    print(f"{name} | {s} | to {top} | {len(pairs)} | {sum(p[1] for p in pairs) / len(pairs):+.4f} | {max(abs(p[1]) for p in pairs):.4f} | {max(abs(p[0]) for p in pairs):.4f}")
    return ok


def wing(strips_path, totals_path, xfoil_path):
    found = defaultdict(lambda: defaultdict(dict))
    for r in table(xfoil_path):
        found[r["set"][5:], r["section"], int(r["ncrit"])][r["shape"]][r["start"]] = (float(r["cl"]), float(r["cd"]))
    strips, ok = table(strips_path), True
    print("knots | Ncrit | product, wing drag N | induced N | profile N | share of profile drag with an XFOIL value | product minus XFOIL on that share, N, drawn / fitted | % of that profile drag | strips outside the limits / absent / all (half wing) | Re | alpha | largest ln Cd ratio (eta)")
    for t in table(totals_path):
        mine = [r for r in strips if r["knots"] == t["knots"]]
        if not mine:
            print(" | ".join(str(v) for v in t.values()))
            continue
        for n in (2, 4):
            total, induced = float(t[f"product_N_ncrit{n}"]), float(t["induced_N"])
            profile = sum(float(r["newton_per_cd"]) * float(r[f"cd{n}"]) for r in mine)
            ok &= math.isnan(total) or check(abs(profile + induced - total) < 1e-3 * total, f"{t['knots']} kn, Ncrit {n}: the strips add up to the product's drag")
            delta, covered, states, worst = {}, {}, Counter(), (0.0, "")
            for shape in "DF":
                delta[shape] = covered[shape] = 0.0
                for r in mine:
                    x = reference(found[t["knots"], r["strip"], n].get(shape, {}))[0]
                    if x:
                        cd, k = float(r[f"cd{n}"]), float(r["newton_per_cd"])
                        delta[shape] += k * (cd - x[1])
                        covered[shape] += k * cd
                        worst = max(worst, (math.log(cd / x[1]), r["eta"]), key=lambda w: abs(w[0]))
            for r in mine:
                states[state((float(r[f"cl{n}"]), float(r[f"cd{n}"])), found[t["knots"], r["strip"], n])] += 1
            res, al = [float(r["re"]) for r in mine], [float(r["alpha"]) for r in mine]
            part = lambda s: 100 * delta[s] / covered[s] if covered[s] else math.nan
            print(f"{t['knots']} | {n} | {total:.2f} ({t['state']}) | {induced:.2f} | {profile:.2f} | {100 * covered['D'] / profile:.0f} % / {100 * covered['F'] / profile:.0f} % | {delta['D']:+.2f} / {delta['F']:+.2f} | "
                  f"{part('D'):+.1f} / {part('F'):+.1f} | {states['outside']} / {states['absent']} / {len(mine)} | {min(res):.0f} to {max(res):.0f} | {min(al):.1f} to {max(al):.1f} | {worst[0]:+.3f} ({worst[1]})")
    return ok


if __name__ == "__main__":
    sys.exit(0 if {"selftest": selftest, "grid": grid, "filled": filled, "wing": wing}[sys.argv[1]](*sys.argv[2:]) else 1)
