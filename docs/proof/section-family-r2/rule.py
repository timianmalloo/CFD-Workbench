"""FS r2: the rule of README section 2 as code. It reads numbers and never runs a solver.

    py -3.15 docs/proof/section-family-r2/rule.py        # the planted cases

judge(today, new) returns one word of gain, tie, loss, cannot tell, with the reason. A record of a section is a dict:
  points  {(kn, reFactor, ncrit, dcl): {"fast": cd, "clean": cd, "trip": cd}}   None or absent = missing
  peaks   {(ncrit, "fast"|"clean"|"trip"): (greatest cl, cl one degree later)}
  conf, fit, cm (list), suction {name: Cp}, reversed (True, False, None), tc, ixx, t90mm, gap_mm, held (True, False, None)
"""
import math

SPEEDS = {10: .4, 15: .4, 20: .2}
FACTORS, NCRITS, OFFSETS = (.8, 1., 1.2), (2, 4), (-.1, 0., .1)
GRID = [(kn, f, n, d) for kn in SPEEDS for f in FACTORS for n in NCRITS for d in OFFSETS]
METHODS = ("fast", "clean", "trip")
TIE = .06                # Ruling 431 D3
NULL = .02
LIFT = .10               # and 6 % of today's value, whichever is more
THICKER = 1.06
# Changed 2026-12-31 21:50 UTC, before any free search, on the word of the hydrodynamics lens (Inferred, ours); README section 5.
# Before: 1.821 (surface) and 1.15 at all points but "trim", which was not asked.
SURFACE, DEPTH = 1.821, 1.895                 # sigma at 20 kn at the surface and at 0.40 m
SHORT, STEADY = (SURFACE, 1.00), (DEPTH, 1.15)
PLACES = {"cl 0": SHORT, "cl -0.05": SHORT, "cl -0.10": SHORT, "trim -2 deg": SHORT, "trim +4.4 deg": SHORT,
          "bank 30 deg": STEADY, "trim": STEADY}
SUCTION = tuple(PLACES)
CM_MAX, CM_RANGE = .08, .02
FIT, CONFIDENCE = .00065, .90
FLOOR_TC = {0: .118, 1: .102, 2: .084}
T90_MM, EDGE_MM = .8, .40
PEAK_FLOOR, PEAK_DROP = 1.30, .10


def number(v):
    return v is not None and math.isfinite(v)


def gains(today, new, methods=METHODS, grid=GRID):
    """1 - new/today at each point and method; None when either is missing or not positive."""
    out = {}
    for key in grid:
        for m in methods:
            a, b = (s["points"].get(key, {}).get(m) for s in (today, new))
            out[(*key, m)] = round(1 - b / a, 12) if number(a) and number(b) and a > 0 and b > 0 else None
    return out


def worst_ratio(today, new, methods=METHODS, grid=GRID):
    """The design's ranking number: the worst ratio at each speed, weighted."""
    g = gains(today, new, methods, grid)
    if any(v is None for v in g.values()):
        return None
    return sum(w * (1 - min(v for k, v in g.items() if k[0] == kn)) for kn, w in SPEEDS.items())


def drag(today, new):
    g = gains(today, new)
    missing = [k for k, v in g.items() if v is None]
    if missing:
        return "cannot tell", f"{len(missing)} of {len(g)} drag points are missing, first {missing[0]}"
    low, high = min(g.values()), max(g.values())
    span = f"{low:+.1%} to {high:+.1%}"
    if low > TIE:
        for key in GRID:
            a, b = today["points"][key], new["points"][key]
            if min(a["fast"] - b["fast"], a["clean"] - b["clean"]) <= max(abs(a["fast"] - a["clean"]), abs(b["fast"] - b["clean"])):
                return "cannot tell", f"the saving at {key} is inside the gap between the two methods"
        return "gain", f"saves {span}"
    if high < -TIE:
        return "loss", f"saves {span}"
    if low >= -TIE and high <= TIE:
        return "tie", f"saves {span}"
    return "cannot tell", f"mixed, saves {span}"


def lift(today, new):
    d = []
    for key in [(n, m) for n in NCRITS for m in METHODS]:
        a, b = (s["peaks"].get(key) for s in (today, new))
        if not a or not b or not number(a[0]) or not number(b[0]):
            return "cannot tell", f"greatest lift is missing at {key}"
        need = max(LIFT, TIE * a[0])
        d.append((b[0] - a[0], need))
    span = f"{min(v for v, _ in d):+.2f} to {max(v for v, _ in d):+.2f}"
    if all(v > n for v, n in d):
        return "gain", span
    if all(v < -n for v, n in d):
        return "loss", span
    if all(abs(v) <= n for v, n in d):
        return "tie", span
    return "cannot tell", "mixed, " + span


def thickness(today, new):
    if new["tc"] < THICKER * today["tc"]:
        return "tie", f"{new['tc'] / today['tc'] - 1:+.1%}"
    ratio = worst_ratio(today, new)
    if ratio is None:
        return "cannot tell", "thicker, but drag points are missing"
    if ratio <= 1 + NULL:
        return "gain", f"{new['tc'] / today['tc'] - 1:+.1%} thicker at a drag ratio of {ratio:.3f}"
    return "tie", f"{new['tc'] / today['tc'] - 1:+.1%} thicker, paid with a drag ratio of {ratio:.3f}"


def gates(zone, today, s, drag_judged=True):
    """(refusals, missing). A refusal rejects the shape. Missing evidence leaves it open."""
    no, open_ = [], []

    def need(name, value, holds):
        if not number(value):
            open_.append(name)
        elif not holds(value):
            no.append(f"{name} {value:.4g}")
    need("fit error", s.get("fit"), lambda v: v <= FIT)
    need("confidence", s.get("conf"), lambda v: v >= CONFIDENCE)
    cm = s.get("cm") or [None]
    if not all(number(v) for v in cm):
        open_.append("moment")
    else:
        need("moment", max(map(abs, cm)), lambda v: v <= CM_MAX)
        need("moment range", max(cm) - min(cm), lambda v: v <= CM_RANGE)
    for name in SUCTION:
        cp = (s.get("suction") or {}).get(name)
        sigma, floor = PLACES[name]
        need("suction margin at " + name, None if not number(cp) else sigma / max(-cp, 1e-9), lambda v, f=floor: v >= f)
    if s.get("reversed") is None:
        open_.append("attached flow in the drop")
    elif s["reversed"]:
        no.append("reversed flow in the drop")
    need("thickness", s.get("tc"), lambda v: v >= FLOOR_TC[zone] - 1e-9)
    need("bending inertia of the outline against today", s["ixx"] / today["ixx"] if s.get("ixx") else None, lambda v: v >= .999)
    need("edge mm", s.get("gap_mm"), lambda v: abs(v - EDGE_MM) < 1e-3)
    if zone != 2:
        need("thickness at 90 % chord mm", s.get("t90mm"), lambda v: v >= T90_MM)
    if zone == 0:
        for n in NCRITS:
            top, after = s["peaks"].get((n, "clean")) or (None, None)
            need(f"greatest lift at Ncrit {n}", top, lambda v: v >= PEAK_FLOOR)
            need(f"lift kept one degree later at Ncrit {n}", after / top if number(top) and number(after) else None,
                 lambda v: v >= 1 - PEAK_DROP)
    return no, open_


def margins(suction):
    """The smallest margin of the steady places and of the short ones, each by its own sigma."""
    return tuple(min(PLACES[k][0] / max(-v, 1e-9) for k, v in suction.items() if PLACES[k] == kind) for kind in (STEADY, SHORT))


def pair(s, key):
    """(greatest lift, lift one degree later); a list of any other length has neither."""
    p = s["peaks"].get(key)
    return p if isinstance(p, (list, tuple)) and len(p) == 2 else (None, None)


def used(zone, s, new):
    """(name, where, value) of every value of one side that the rule reads: of today less than of the new shape."""
    if zone != 2:
        for key in GRID:
            for m in METHODS:
                yield f"drag of {m}", f" at {key}", s["points"].get(key, {}).get(m)
    for n in NCRITS:
        for m in METHODS:
            yield f"greatest lift at Ncrit {n}, {m}", "", pair(s, (n, m))[0]
    yield "thickness", "", s.get("tc")
    yield "bending inertia", "", s.get("ixx")
    if not new:
        return
    if zone == 0:
        for n in NCRITS:
            yield f"lift one degree later at Ncrit {n}", "", pair(s, (n, "clean"))[1]
    yield "confidence", "", s.get("conf")
    yield "fit error", "", s.get("fit")
    for v in s.get("cm") or [None]:
        yield "moment", "", v
    for name in SUCTION:
        yield f"suction at {name}", "", (s.get("suction") or {}).get(name)
    yield "reversed flow", " (attached flow in the drop)", s.get("reversed")
    yield "edge", "", s.get("gap_mm")
    if zone != 2:
        yield "thickness at 90 % chord", "", s.get("t90mm")


def absent(zone, today, new):
    """The first value that the rule reads and that is not a finite number, by name; None when all are there."""
    for side, s, is_new in (("today", today, False), ("new", new, True)):
        for name, where, v in used(zone, s, is_new):
            if not number(v):
                return f"{name} of {side}{where}"
    return None


def judge(zone, today, new, null="null holds"):
    """The one word. The tip (zone 2) is judged by lift and thickness; its drag is not judged."""
    hole = absent(zone, today, new)
    if hole:  # before any refusal: a shape that cannot be read is not a loss either
        return dict(parts={}, refused=[], open=[hole], word="cannot tell", reason="missing or not finite: " + hole)
    parts = {"lift": lift(today, new)}
    if zone != 2:
        parts["drag"], parts["thickness"] = drag(today, new), thickness(today, new)
    elif new["tc"] >= THICKER * today["tc"]:
        parts["thickness"] = ("gain", f"{new['tc'] / today['tc'] - 1:+.1%}")
    no, open_ = gates(zone, today, new)
    words = {k: v[0] for k, v in parts.items()}
    result = dict(parts=parts, refused=no, open=open_)
    if no:
        return dict(result, word="loss", reason="refused: " + "; ".join(no))
    better = [k for k, w in words.items() if w == "gain"]
    worse = [k for k, w in words.items() if w == "loss"]
    if worse and better:
        return dict(result, word="cannot tell", reason=f"better in {better}, worse in {worse}")
    if worse:
        return dict(result, word="loss", reason=f"{worse[0]}: {parts[worse[0]][1]}")
    if better:
        why = [k for k, w in words.items() if w == "cannot tell"] + open_
        if null != "null holds":
            why.append("the null refit does not hold")
        if zone != 2 and "drag" in better and new.get("held") is not True:
            why.append("20 kn is outside the range that is held")
        if why:
            return dict(result, word="cannot tell", reason=f"better in {better}, but open: " + "; ".join(why))
        return dict(result, word="gain", reason="; ".join(f"{k}: {parts[k][1]}" for k in better))
    unknown = [f"{k}: {parts[k][1]}" for k, w in words.items() if w == "cannot tell"]
    if unknown:
        return dict(result, word="cannot tell", reason="; ".join(unknown))
    return dict(result, word="tie", reason="; ".join(f"{k}: {v[1]}" for k, v in parts.items()))


def null_word(today, refit):
    g = gains(today, refit)
    if any(v is None for v in g.values()):
        return "missing"
    return "null holds" if max(map(abs, g.values())) < NULL else "stop"


def sample(cd=1., peak=1.58, **more):
    s = dict(points={k: dict(fast=.010 * cd, clean=.01005 * cd, trip=.0140 * cd) for k in GRID},
             peaks={(n, m): (peak, peak - .02) for n in NCRITS for m in METHODS}, conf=.96, fit=1e-4, cm=[-.064, -.060],
             suction={n: -1.2 for n in SUCTION}, reversed=False, tc=.118, ixx=1e4, t90mm=1.4, gap_mm=.40, held=True)
    s.update(more)
    return s


def selftest():
    today, bad = sample(), 0

    def check(name, got, want, reason=""):
        nonlocal bad
        ok = got["word"] == want and reason in got["reason"]
        bad += not ok
        print("PASS" if ok else "FAIL", name, "->", got["word"], "|", got["reason"][:120])

    def one(s, key, method, factor):
        v = s["points"][key][method]
        s["points"][key][method] = None if factor is None else v * factor
        return s
    key = (15, 1., 2, 0.)
    check("7 % less everywhere", judge(0, today, sample(.93)), "gain", "drag")
    check("6 % less everywhere", judge(0, today, sample(.94)), "tie")
    check("the same shape", judge(0, today, sample()), "tie")
    check("7 % more everywhere", judge(0, today, sample(1.0701)), "loss", "drag")
    check("7 % less, one point 1 % more when tripped", judge(0, today, one(sample(.93), key, "trip", 1.01 / .93)), "cannot tell", "mixed")
    check("7 % less, one point absent", judge(0, today, one(sample(.93), key, "clean", None)), "cannot tell", "missing")
    check("7 % less, one point not a number", judge(0, today, one(sample(.93), key, "clean", math.nan)), "cannot tell", "missing")
    check("20 % less, one point absent", judge(0, today, one(sample(.80), key, "trip", None)), "cannot tell", "missing")
    check("7 % less, methods 8 % apart at one point", judge(0, one(sample(), key, "clean", 1.08), one(sample(.93), key, "clean", 1.08)), "cannot tell", "gap between")
    check("7 % less, confidence 0.89", judge(0, today, sample(.93, conf=.89)), "loss", "confidence")
    check("7 % less, suction too strong in the drop", judge(0, today, sample(.93, suction={**today["suction"], "cl -0.10": -1.83})), "loss", "suction")
    check("7 % less, today's suction in the drop", judge(0, today, sample(.93, suction={**today["suction"], "cl -0.10": -1.64})), "gain")
    check("7 % less, the same suction when steady", judge(0, today, sample(.93, suction={**today["suction"], "trim": -1.66})), "loss", "suction")
    check("7 % less, suction unknown at one place", judge(0, today, sample(.93, suction={k: -1.2 for k in SUCTION[1:]})), "cannot tell", "suction")
    check("7 % less, attached flow unknown", judge(0, today, sample(.93, reversed=None)), "cannot tell", "attached")
    check("7 % less, reversed flow", judge(0, today, sample(.93, reversed=True)), "loss", "reversed")
    check("7 % less, moment 0.081", judge(0, today, sample(.93, cm=[-.081, -.070])), "loss", "moment")
    check("7 % less, moment missing", judge(0, today, sample(.93, cm=[-.07, None])), "cannot tell", "moment")
    check("7 % less, thinner than the floor", judge(0, today, sample(.93, tc=.110)), "loss", "thickness")
    check("7 % less, less inertia", judge(0, today, sample(.93, ixx=9.8e3)), "loss", "inertia")
    check("7 % less, thin aft", judge(0, today, sample(.93, t90mm=.6)), "loss", "90 %")
    check("7 % less, range of 20 kn not held", judge(0, today, sample(.93, held=False)), "cannot tell", "20 kn")
    check("7 % less, null refit off", judge(0, today, sample(.93), "stop"), "cannot tell", "null")
    check("0.11 more lift", judge(0, today, sample(peak=1.69)), "gain", "lift")
    check("0.09 more lift", judge(0, today, sample(peak=1.67)), "tie")
    check("0.11 more lift, one value absent", judge(0, today, sample(peaks={**sample(peak=1.69)["peaks"], (4, "trip"): None})), "cannot tell", "missing")
    check("0.12 less lift", judge(0, today, sample(peak=1.46)), "loss", "lift")
    check("6.5 % thicker at the same drag", judge(0, today, sample(tc=.1257)), "gain", "thicker")
    check("6.5 % thicker with 3 % more drag", judge(0, today, sample(1.03, tc=.1257)), "tie")
    check("7 % less drag, 0.12 less lift", judge(0, today, sample(.93, peak=1.46)), "cannot tell", "worse")
    check("tip, 7 % less drag only", judge(2, sample(tc=.084), sample(.93, tc=.084)), "tie")
    check("tip, 7 % thicker", judge(2, sample(tc=.084), sample(tc=.090)), "gain", "thickness")
    # A value that the rule uses and that is not there: cannot tell, with its name. Every field x every bad value x each side.
    def put(s, path, v):
        for k in path[:-1]:
            s[k] = s[k].copy()
            s = s[k]
        s[path[-1]] = v
    fields = [(("points", key, m), f"drag of {m}", "both") for m in METHODS]
    fields += [(("peaks", (n, m), 0), f"greatest lift at Ncrit {n}, {m}", "both") for n in NCRITS for m in METHODS]
    fields += [(("tc",), "thickness", "both"), (("ixx",), "bending inertia", "both")]
    fields += [(("peaks", (n, "clean"), 1), f"lift one degree later at Ncrit {n}", "new") for n in NCRITS]
    fields += [((name,), word, "new") for name, word in (("conf", "confidence"), ("fit", "fit error"), ("reversed", "reversed flow"),
                                                         ("gap_mm", "edge"), ("t90mm", "thickness at 90 % chord"))]
    fields += [(("cm", 1), "moment", "new")] + [(("suction", n), f"suction at {n}", "new") for n in SUCTION]
    for path, word, sides in fields:
        for side in ("today", "new") if sides == "both" else ("new",):
            for label, v in (("NaN", math.nan), ("None", None), ("infinite", math.inf)):
                pair = {"today": sample(), "new": sample(.93)}
                s = pair[side]
                s["peaks"] = {k: list(q) for k, q in s["peaks"].items()}
                s["points"] = {k: dict(q) for k, q in s["points"].items()}
                put(s, path, v)
                name = f"{label} {word} of {side}"
                try:
                    got = judge(0, pair["today"], pair["new"])
                except Exception as e:
                    got = dict(word="raised", reason=type(e).__name__)
                check(name, got, "cannot tell", f"{word} of {side}")
    # A list that is not as long as the rule reads it: empty, one element short, one too long.
    for n in NCRITS:
        for m in METHODS:
            for side in ("today", "new"):
                for label, v in (("empty", []), ("one element", [1.58]), ("three elements", [1.58, 1.56, 6.0])):
                    pair = {"today": sample(), "new": sample(.93)}
                    pair[side]["peaks"] = {**pair[side]["peaks"], (n, m): v}
                    name = f"{label} lift at Ncrit {n}, {m} of {side}"
                    try:
                        got = judge(0, pair["today"], pair["new"])
                    except Exception as e:
                        got = dict(word="raised", reason=type(e).__name__)
                    check(name, got, "cannot tell", f"greatest lift at Ncrit {n}, {m} of {side}")
    check("empty moment", judge(0, today, sample(.93, cm=[])), "cannot tell", "moment of new")
    for name, s, want in (("null at 0", sample(), "null holds"), ("null at 2.1 %", sample(.979), "stop"),
                          ("null with a missing point", one(sample(), key, "trip", None), "missing")):
        got = null_word(today, s)
        bad += got != want
        print("PASS" if got == want else "FAIL", name, "->", got)
    raise SystemExit(bool(bad))


if __name__ == "__main__":
    selftest()
