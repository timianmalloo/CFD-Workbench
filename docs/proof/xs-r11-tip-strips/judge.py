"""Judge the tables of the probe by README, section 2 (stdlib only).

    py -3.15 docs/proof/xs-r11-tip-strips/judge.py [results.tsv]     the data in git by default
    py -3.15 docs/proof/xs-r11-tip-strips/judge.py selftest           planted faults
"""

from collections import defaultdict
import math
from pathlib import Path
import sys

LIMIT, LATTICES, KNOTS, A0 = 30.0, (32, 64, 128, 256), (10.0, 15.0), 6.262
WING = ("alpha", "span", "area", "lift", "induced", "p2", "p4", "e", "slope", "gap")
STRIP = ("eta", "sweep", "chord", "area", "lift", "cl", "effective", "re", "p2", "p4")


class Data:
    def __init__(self, text):
        self.wing, self.strips, self.cut, self.a, self.b, self.judged = {}, defaultdict(list), {}, {}, {}, defaultdict(set)
        self.equal, self.whole, self.five = defaultdict(list), {}, {}
        for line in text.splitlines():
            f = line.split("\t")
            if f[0] == "wing":
                self.wing[f[1], int(f[2]), float(f[3])] = dict(zip(WING, map(float, f[4:])))
            elif f[0] == "strip":
                self.strips[f[1], int(f[2]), float(f[3])].append(dict(zip(STRIP, map(float, f[4:]))))
            elif f[0] == "#cut":
                self.cut[f[1]] = float(f[3])
            elif f[0] == "equal":
                self.equal[f[1]].append([float(v) for v in f[2:]])
            elif f[0] == "whole":
                self.five[f[1]] = [float(v) for v in f[2:]]
            elif f[0] == "equal-sum":
                self.whole[f[1]] = [float(v) for v in f[2:]]
            elif f[0] == "label" and f[4] == "judged":
                self.judged[f[1]].add(float(f[2]))
            elif f[0] == "control-a":
                self.a[int(f[1])] = float(f[2])
            elif f[0] == "control-b":
                self.b[float(f[1])] = [None if v == "none" else float(v) for v in f[3:7]]


def past(strips):
    return [s for s in strips if abs(s["sweep"]) > LIMIT]


def contiguous(strips):
    """True when the strips past the limit are the outermost ones, without a gap."""
    order = [abs(s["sweep"]) > LIMIT for s in sorted(strips, key=lambda s: s["eta"])]
    return order == sorted(order)


def share(strips, field):
    return 100 * sum(s[field] for s in past(strips)) / sum(s[field] for s in strips)


def richardson(f1, f2, f3):
    """The observed order and the limit from three lattices, each twice as fine."""
    a, b = f2 - f1, f3 - f2
    if a * b <= 0:
        return math.nan, math.nan
    p = math.log2(a / b)
    return p, f3 + b / (2 ** p - 1)


def judge(d, name, say=print, failures=None):
    """The verdicts of one wing: {test: bool}. The text of each failure goes into the list, when one is given."""
    out = {}

    def put(key, ok, text):
        out[key] = out.get(key, True) and ok
        if failures is not None and not ok:
            failures.append(key)
        say(f"  {'holds' if ok else 'FAILS'}  {text}")

    if (name + "-cut", 64, KNOTS[0]) in d.wing:
        say(f"{name}: test 1, cut at eta {d.cut[name]:.4f}")
        for kn in KNOTS:
            full, cut, strips = d.wing[name, 64, kn], d.wing[name + "-cut", 64, kn], d.strips[name, 64, kn]
            assert not past(d.strips[name + "-cut", 64, kn]), "a strip of the cut wing is past the limit"
            say(f"  {kn:g} kn, full and cut: angle {full['alpha']:.3f} and {cut['alpha']:.3f} deg; induced {full['induced']:.3f} and {cut['induced']:.3f} N ({100 * (cut['induced'] / full['induced'] - 1):+.2f} %, by the span alone {100 * ((full['span'] / cut['span']) ** 2 - 1):+.2f} %); "
                + "; ".join(f"profile Ncrit {n} {full[p]:.3f} and {cut[p]:.3f} N ({100 * (cut[p] / full[p] - 1):+.2f} %), sum {full['induced'] + full[p]:.3f} and {cut['induced'] + cut[p]:.3f} N ({100 * ((cut['induced'] + cut[p]) / (full['induced'] + full[p]) - 1):+.2f} %)" for n, p in ((2, "p2"), (4, "p4"))))
            put("1", abs(cut["e"] - full["e"]) <= 0.02, f"span efficiency {full['e']:.4f} and {cut['e']:.4f}, difference {cut['e'] - full['e']:+.4f} (0.02)")
            for n, p in ((2, "p2"), (4, "p4")):
                inboard = full[p] - 2 * sum(s[p] for s in past(strips))
                change = 100 * (cut[p] - inboard) / full[p]
                put("1", abs(change) <= 1, f"profile drag of the inboard strips, Ncrit {n}: {inboard:.4f} N in the full wing, {cut[p]:.4f} N in the cut one: {change:+.2f} % of the profile drag (1 %)")
            slopes = [w["slope"] / w["area"] for w in (full, cut)]
            aspect = [w["span"] ** 2 / w["area"] for w in (full, cut)]
            told = [A0 / (1 + A0 / (math.pi * x)) for x in aspect]
            change = 100 * (slopes[1] / slopes[0] * told[0] / told[1] - 1)
            put("1", abs(change) <= 1, f"lift per degree {slopes[0]:.5f} and {slopes[1]:.5f}, beyond the change of aspect ratio ({aspect[0]:.2f}, {aspect[1]:.2f}): {change:+.2f} % (1 %)")
    say(f"{name}: test 2, refinement")
    for kn in KNOTS:
        f = [d.wing[name, n, kn]["induced"] for n in LATTICES]
        steps = [abs(b - a) for a, b in zip(f, f[1:])]
        p, limit = richardson(*f[1:])
        say(f"  {kn:g} kn: induced drag {', '.join(f'{v:.4f}' for v in f)} N; order {p:.2f}; limit {limit:.4f} N")
        put("2 converges", steps[0] > steps[1] > steps[2] and abs(p - 1) <= 0.3, "the steps shrink, and the order is 1.0 +- 0.3")
        put("2 converges", abs(f[3] / limit - 1) <= 0.005 and abs(f[1] / limit - 1) <= 0.01, f"256 strips within {100 * abs(f[3] / limit - 1):.2f} % (0.5) and 64 within {100 * abs(f[1] / limit - 1):.2f} % (1) of the limit")
        for field, title in (("area", "area"), ("lift", "lift"), ("p2", "profile drag, Ncrit 2"), ("p4", "profile drag, Ncrit 4")):
            s = [share(d.strips[name, n, kn], field) for n in LATTICES]
            say(f"  {kn:g} kn: share of the strips past the limit in {title}: {', '.join(f'{v:.3f}' for v in s)} %")
            put("2 falls, as the lens words it", s[3] < s[0] and all(b <= a for a, b in zip(s, s[1:])), "falls at each step")
            put("2 settles, as the author expects", abs(s[3] - s[2]) < 0.1, "the last step is below 0.1 points")
        say(f"  {kn:g} kn: strips past the limit: {', '.join(str(len(past(d.strips[name, n, kn]))) for n in LATTICES)}; largest sweep {', '.join(f'''{max(abs(s['sweep']) for s in d.strips[name, n, kn]):.1f}''' for n in LATTICES)} deg")
    say(f"{name}: test 3, span efficiency")
    for kn in KNOTS:
        e = [d.wing[name, n, kn]["e"] for n in LATTICES]
        put("3", all(v <= 1.01 for v in e[1:]), f"{kn:g} kn: e = {', '.join(f'{v:.4f}' for v in e)} (at most 1.01 from 64 strips)")
    worst = {n: max(share(d.strips[name, n, kn], p) for kn in KNOTS for p in ("p2", "p4")) for n in LATTICES}
    say(f"{name}: the 1 % of the lens")
    put("1 % holds", worst[64] <= 1, f"largest share in the profile drag at 64 strips {worst[64]:.3f} % (1); over the four lattices {max(worst.values()):.3f} %")
    put("outermost", all(contiguous(d.strips[name, n, kn]) for n in LATTICES for kn in KNOTS), "the strips past the limit are the outermost, without a gap")
    for kn in KNOTS:
        s = d.strips[name, 64, kn]
        say(f"  {kn:g} kn, 64 strips: past the limit {share(s, 'area'):.3f} % of area, {share(s, 'lift'):.3f} % of lift, {2 * sum(x['p2'] for x in past(s)):.4f} / {2 * sum(x['p4'] for x in past(s)):.4f} N of profile drag at Ncrit 2 / 4; largest strip lift coefficient {max(x['cl'] for x in s):.3f}")
        mine = [x for x in s if x["eta"] in d.judged[name]]
        say(f"  {kn:g} kn, shown: of these the product judges {len(mine)}, with " + " / ".join(f"{100 * sum(x[p] for x in mine) / sum(x[p] for x in s):.3f}" for p in ("p2", "p4")) + " % of the profile drag at Ncrit 2 / 4")
    return out


def controls(d, say=print):
    p, limit = richardson(d.a[32], d.a[64], d.a[128])
    ok = 0.4156 <= limit <= 0.4198
    say(f"{'holds' if ok else 'FAILS'}  control a: elliptic wing of F-2, CL {d.a[32]:.5f}, {d.a[64]:.5f}, {d.a[128]:.5f}, limit {limit:.5f} (0.4156 to 0.4198)")
    for kn, given in d.b.items():
        w = d.wing["R", 64, kn]
        pairs = [(98 * 9.80665, given[0]), (w["induced"], given[1]), (w["p2"], given[2]), (w["p4"], given[3])]
        off = max(abs(a / b - 1) for a, b in pairs if b)
        ok &= off < 1e-9
        say(f"{'holds' if off < 1e-9 else 'FAILS'}  control b at {kn:g} kn: this path against the product's own run, largest difference {off:.1e}; without a value there: {sum(v is None for v in given)}")
    for kn in KNOTS:
        e = [d.wing["ellipse", n, kn]["e"] for n in LATTICES]
        good = all(abs(v - 1) <= 0.01 for v in e[1:])
        ok &= good
        w = d.wing["ellipse", 64, kn]
        say(f"{'holds' if good else 'FAILS'}  the plain ellipse at {kn:g} kn: e = {', '.join(f'{v:.4f}' for v in e)} against 1 (0.01 from 64 strips); induced drag {w['induced']:.3f} N, theory {w['lift'] ** 2 / (0.5 * RHO(d) * (kn * 1852 / 3600) ** 2 * math.pi * w['span'] ** 2):.3f} N")
    return ok


def RHO(d):
    """The density follows from the lift, the span, the drag and e of any row; so no number is typed twice."""
    (_, _, kn), w = next((k, w) for k, w in d.wing.items() if k[0] == "ellipse")
    return w["lift"] ** 2 / (w["e"] * w["induced"] * 0.5 * (kn * 1852 / 3600) ** 2 * math.pi * w["span"] ** 2)


def equal_lift(d, say=print):
    """Test 4 (README, section 4): {wing: bool}. Raises when the planted angle is not refused."""
    out = {}
    say("test 4: the inboard strips at equal local lift, 10 kn")
    for name, rows in d.equal.items():
        assert len(rows) == sum(abs(s["sweep"]) <= LIMIT for s in d.strips[name, 64, 10.0]), "not every inboard strip is there"
        full, change, planted, summed = d.wing[name, 64, 10.0], {}, {}, {}
        for i, p in enumerate(("p2", "p4")):
            mine = 2 * sum(r[4 + i] for r in rows)
            change[p] = 100 * (2 * sum(r[6 + i] for r in rows) - mine) / full[p]
            planted[p] = 100 * (2 * sum(r[8 + i] for r in rows) - mine) / full[p]
            summed[p] = 100 * (d.whole[name][2 + i] - mine) / full[p]
        out[name] = all(abs(v) <= 1 for v in change.values())
        assert all(abs(v) > 1 for v in planted.values()), f"{name}: the planted 0.5 degrees is not refused: {planted}"
        worst = max(rows, key=lambda r: abs(r[3] - r[2]))
        say(f"  {'holds' if out[name] else 'FAILS'}  {name}: Ncrit 2 / 4 {change['p2']:+.3f} / {change['p4']:+.3f} % of the profile drag (1 %); largest difference of a section's angle {worst[3] - worst[2]:+.3f} deg at eta {worst[0]:.3f}; "
            f"planted 0.5 deg: {planted['p2']:+.2f} / {planted['p4']:+.2f} %; shown, equal lift of the whole inboard part: {summed['p2']:+.2f} / {summed['p4']:+.2f} %")
    return out


FIVE = ("ellipse", "S1", "S2", "Elliptical", "LowSweepHighCamber")


def equal_whole(d, say=print):
    """Test 5 (README, section 6): True when all five hold. Raises when a planted angle is not refused."""
    assert all(name in d.five for name in FIVE), "not all five are there"
    # A strip without a section drag gives no sum (NaN): the wing has no value, and by the rule that is no pass.
    say("test 5: equal lift of the whole inboard part, 10 kn (limit 1 % on each of the five)")
    good = []
    for name in (*FIVE, *(k for k in d.five if k not in FIVE)):
        cut, swept, share, alpha, at, f2, f4, i2, i4, c2, c4, p2, p4, area, span = d.five[name]
        change, planted = [100 * (c2 - i2) / f2, 100 * (c4 - i4) / f4], [100 * (p2 - i2) / f2, 100 * (p4 - i4) / f4]
        assert name not in FIVE or not any(abs(v) <= 1 for v in planted), f"{name}: the planted 0.5 degrees is not refused: {planted}"
        ok = all(abs(v) <= 1 for v in change)
        if name in FIVE:
            good.append(ok)
        say(f"  {('holds' if ok else 'NO VALUE' if math.isnan(change[1]) else 'FAILS') if name in FIVE else 'shown'}  {name}: {change[0]:+.3f} / {change[1]:+.3f} % at Ncrit 2 / 4; cut at {cut:.4f}{'' if swept else ' (no 30 degrees)'}, inboard lift {100 * share:.2f} %, angle {alpha:.3f} and {at:.3f} deg, area {area * 1e4:.1f} cm2, span {span * 1e3:.1f} mm; planted {planted[0]:+.2f} / {planted[1]:+.2f} %")
    say("  TEST 5: " + ("all five hold" if all(good) else f"{good.count(False)} of five do not hold; 10 kn stays out of every order"))
    return all(good)


def refinement(d, name, say=print):
    """Shown: the induced drag of any wing against its Richardson value."""
    for kn in KNOTS:
        f = [d.wing[name, n, kn]["induced"] for n in LATTICES]
        p, limit = richardson(*f[1:])
        say(f"shown: {name} at {kn:g} kn: induced drag {', '.join(f'{v:.4f}' for v in f)} N, order {p:.2f}; 64 strips are {100 * (f[1] / limit - 1):+.5f} % from the limit, 256 {100 * (f[3] / limit - 1):+.2f} %")


def selftest(text):
    """Each fault is planted in wing B, which holds the most; it must add a failure of its own test that is not there without it."""
    def failed(change=lambda d: None):
        d, found = Data(text), []
        change(d)
        judge(d, "B", lambda *_: None, found)
        return found

    def cut_induced(d):
        d.wing["B-cut", 64, 10.0]["e"] -= 0.03

    def cut_profile(d):
        d.wing["B-cut", 64, 10.0]["p2"] *= 1.03

    def no_convergence(d):
        d.wing["B", 256, 10.0]["induced"] *= 1.01

    def too_efficient(d):
        d.wing["B", 128, 15.0]["e"] = 1.02

    def heavy_tip(d):
        for s in past(d.strips["B", 64, 10.0]):
            s["p2"] *= 10

    def gap(d):
        d.strips["B", 64, 10.0][20]["sweep"] = 31.0

    base, ok = failed(), True
    for name, change, key in (("efficiency of the cut wing 0.03 lower", cut_induced, "1"), ("profile drag of the cut wing 3 % up", cut_profile, "1"), ("the drag at 256 strips 1 % up", no_convergence, "2 converges"),
                              ("a span efficiency of 1.02", too_efficient, "3"), ("the drag of the tip strips ten times", heavy_tip, "1 % holds"), ("one inboard strip past the limit", gap, "outermost")):
        more = failed(change).count(key) - base.count(key)
        ok &= more > 0
        print(("PASS " if more > 0 else "FAIL ") + f"planted: {name}: {more} further failure of '{key}'")
    return ok


if __name__ == "__main__":
    file = Path(__file__).with_name("results.tsv")
    if sys.argv[1:] == ["selftest"]:
        sys.exit(0 if selftest(file.read_text()) else 1)
    data = Data(Path(sys.argv[1]).read_text() if len(sys.argv) > 1 else file.read_text())
    good = controls(data)
    refinement(data, "ellipse")
    verdicts = {name: judge(data, name) for name in dict.fromkeys(k[0] for k in data.wing) if name != "ellipse" and not name.endswith("-cut")}
    equal_lift(data)
    if data.five:
        equal_whole(data)
    print("\nwing | " + " | ".join(next(iter(verdicts.values()))))
    for name, v in verdicts.items():
        print(name + " | " + " | ".join("yes" if x else "NO" for x in v.values()))
    sys.exit(0 if good else 1)
