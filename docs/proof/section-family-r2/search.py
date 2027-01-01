"""FS r2: the search in the fast method (README, section 3). Standard library only. Each call works for at most a minute and goes on
from its state at the next one; exit 3 while work is left. Through heavy.sh, from the repository root:

    py -3.15 docs/proof/section-family-r2/search.py seeds|rejudge|plants
    py -3.15 docs/proof/section-family-r2/search.py run <zone 0-2> <drag|lift|thick|calm> [shapes]
"""
import json
import math
import random
import sys
import time

sys.dont_write_bytecode = True
import rule  # noqa: E402
import shapes as s  # noqa: E402

TRIED = s.OUT / "tried.jsonl"
LAMBDA, SECONDS = 24, 60


def points(zone, grid=None):
    grid = grid or [k for k in rule.GRID if k[1] == 1.]
    out = [dict(re=s.reynolds(zone, kn, f), n=n, target=s.CL[zone][kn] + d) for kn, f, n, d in grid]
    return out + [dict(re=s.reynolds(zone, 10), n=n, angle=a) for n in rule.NCRITS for a in range(6, 21)]


def job(zone, name, placed, grid=None, pressure=()):
    trim = s.CL[zone][20]
    suction = [dict(cl=c, add=0) for c in (0, -.05, -.10)] + [dict(cl=trim, add=-2), dict(cl=trim, add=4.4)]
    suction += [dict(cl=s.BANKS[zone] or trim, add=0), dict(cl=trim, add=0)]
    return dict(name=name, chord=s.CHORD[zone], x=s.X, u=placed["u"], l=placed["l"], points=points(zone, grid),
                suction=suction, pressure=list(pressure))


def record(zone, placed, row, grid=None):
    """The fast half of the record that rule.py reads."""
    grid = grid or [k for k in rule.GRID if k[1] == 1.]
    if "error" in row:
        return dict(error=row["error"])
    pts, tail = row["points"][:len(grid)], row["points"][len(grid):]
    peaks = {}
    for i, n in enumerate(rule.NCRITS):
        cl = [p["cl"] for p in tail[15 * i:15 * i + 15]]
        # The first maximum of the rising branch: what comes after the break is not trusted.
        k = next((k for k in range(14) if cl[k + 1] < cl[k]), 14)
        peaks[n, "fast"] = (cl[k], cl[min(k + 1, 14)])
    return dict(points={k: {"fast": p["cd"]} for k, p in zip(grid, pts)}, peaks=peaks, conf=row["conf"], fit=row["fit"],
                cm=[p["cm"] for p in pts], suction=dict(zip(rule.SUCTION, row["suction"])), tc=placed["tc"], ixx=row["ixx"],
                t90mm=placed["t90mm"], gap_mm=placed["gap_mm"], xtr=[(p["top"], p["bottom"]) for p in pts])


def scales(zone):
    up, lo, *_ = s.known(zone, 0)
    return [max(.06 * (a - b) / 2, 4e-4) for a, b in zip(up, lo)]


def vector(up, lo, extra=0.):
    return [(a + b) / 2 for a, b in zip(up, lo)] + [(a - b) / 2 for a, b in zip(up, lo)] + [extra]


def unvector(v):
    return [c + h for c, h in zip(v[:9], v[9:18])], [c - h for c, h in zip(v[:9], v[9:18])]


def shape(zone, v, thick=False):
    up, lo = unvector(v)
    tc = s.TC[zone] * (1 + max(0., v[18])) if thick else s.TC[zone]
    return s.place(up, lo, tc, s.CHORD[zone])


def value(zone, aim, today, r):
    """The number that the search makes small: the aim, and what the rule would refuse as a penalty."""
    if r is None or "error" in r:
        return 9., {}
    ratio = rule.worst_ratio(today, r, ("fast",), list(r["points"]))
    if ratio is None:
        return 8., {}
    peak = min(r["peaks"][n, "fast"][0] - today["peaks"][n, "fast"][0] for n in rule.NCRITS)
    steady, short = rule.margins(r["suction"])
    over = [max(0, .92 - r["conf"]) * 5, max(0, r["fit"] - rule.FIT) * 2000, max(0, max(map(abs, r["cm"])) - .078) * 20,
            max(0, 1 - r["ixx"] / today["ixx"]) * 5]
    if zone != 2:
        over += [max(0, rule.STEADY[1] - steady) * 2, max(0, rule.SHORT[1] - short) * 2, max(0, .8 - r["t90mm"])]
    pay = sum(over)
    if aim == "drag":
        f = ratio + pay + max(0, -.05 - peak) * 2
    elif aim == "lift":
        f = 1 - peak + pay + (max(0, ratio - 1.04) * 3 if zone != 2 else 0)
    elif aim == "calm":
        f = 2 - short + pay + max(0, -.05 - peak) * 2 + max(0, ratio - 1.04) * 5
    else:
        f = 1 - (r["tc"] / today["tc"] - 1) + pay + max(0, -.05 - peak) * 2 + (max(0, ratio - 1.) * 5 if zone != 2 else 0)
    return f, dict(ratio=ratio, peak=peak, steady=steady, short=short, pay=pay, tc=r["tc"], conf=r["conf"], cm=max(map(abs, r["cm"])))


def score(zone, placed, name="x", bonus=None):
    live = [(i, p) for i, p in enumerate(placed) if p]
    rows = s.probe("score", [job(zone, f"{name}-{i}", p) for i, p in live])
    out = [None] * len(placed)
    for (i, p), row in zip(live, rows, strict=True):
        out[i] = record(zone, p, row)
        if bonus and "error" not in out[i]:
            for q in out[i]["points"].values():
                q["fast"] = q["fast"] and q["fast"] * bonus[i]
    return out


def today_of(zone):
    up, lo, tc, _ = s.known(zone, 0)
    return score(zone, [s.place(up, lo, tc, s.CHORD[zone])], "today")[0]


def note(zone, aim, name, f, info, v):
    with TRIED.open("a", newline="\n") as log:
        print(json.dumps(dict(zone=zone, aim=aim, name=name, f=round(f, 5), **{k: round(q, 5) for k, q in info.items()},
                              v=[round(q, 7) for q in v])), file=log)


def tried(zone=None, aim=None):
    if not TRIED.exists():
        return []
    rows = [json.loads(t) for t in TRIED.read_text().splitlines()]
    return [r for r in rows if zone in (None, r["zone"]) and aim in (None, r["aim"])]


def cholesky(a):
    n = len(a)
    q = [[0.] * n for _ in range(n)]
    for i in range(n):
        for k in range(i + 1):
            t = a[i][k] - sum(q[i][m] * q[k][m] for m in range(k))
            q[i][k] = math.sqrt(max(t, 1e-14)) if i == k else t / q[k][k]
    return q


class Strategy:
    """The covariance strategy of Hansen, with a Cholesky factor in place of the eigenvectors."""

    def __init__(self, mean, sigma=1.):
        n = self.n = len(mean)
        self.mean, self.sigma, self.gen = list(mean), sigma, 0
        self.c = [[float(i == k) for k in range(n)] for i in range(n)]
        self.ps, self.pc = [0.] * n, [0.] * n

    def ask(self, seed):
        rng = random.Random(f"{seed}-{self.gen}")
        self.root = cholesky(self.c)
        self.z = [[rng.gauss(0, 1) for _ in range(self.n)] for _ in range(LAMBDA)]
        self.y = [[sum(self.root[i][k] * z[k] for k in range(i + 1)) for i in range(self.n)] for z in self.z]
        return [[m + self.sigma * y for m, y in zip(self.mean, ys)] for ys in self.y]

    def tell(self, f):
        n, mu = self.n, LAMBDA // 2
        w = [math.log(mu + .5) - math.log(i + 1) for i in range(mu)]
        w = [v / sum(w) for v in w]
        eff = 1 / sum(v * v for v in w)
        cs, ds = (eff + 2) / (n + eff + 5), 1 + (eff + 2) / (n + eff + 5)
        cc, c1 = (4 + eff / n) / (n + 4 + 2 * eff / n), 2 / ((n + 1.3) ** 2 + eff)
        cmu = min(1 - c1, 2 * (eff - 2 + 1 / eff) / ((n + 2) ** 2 + eff))
        best = sorted(range(LAMBDA), key=f.__getitem__)[:mu]
        y = [sum(v * self.y[b][i] for v, b in zip(w, best)) for i in range(n)]
        z = [sum(v * self.z[b][i] for v, b in zip(w, best)) for i in range(n)]
        self.mean = [m + self.sigma * v for m, v in zip(self.mean, y)]
        self.ps = [(1 - cs) * p + math.sqrt(cs * (2 - cs) * eff) * v for p, v in zip(self.ps, z)]
        self.pc = [(1 - cc) * p + math.sqrt(cc * (2 - cc) * eff) * v for p, v in zip(self.pc, y)]
        for i in range(n):
            for k in range(n):
                self.c[i][k] = (1 - c1 - cmu) * self.c[i][k] + c1 * self.pc[i] * self.pc[k] + \
                    cmu * sum(v * self.y[b][i] * self.y[b][k] for v, b in zip(w, best))
        length = math.sqrt(sum(p * p for p in self.ps))
        self.sigma *= math.exp(min(1, cs / ds * (length / math.sqrt(n) - 1)))
        self.gen += 1

    def save(self, path):
        path.write_text(json.dumps({k: getattr(self, k) for k in ("n", "mean", "sigma", "gen", "c", "ps", "pc")}))

    @staticmethod
    def load(path):
        me = Strategy([0.])
        me.__dict__.update(json.loads(path.read_text()))
        return me


def seeds():
    """48 prescribed recoveries a zone, by the inverse of the probe."""
    start = time.monotonic()
    for zone in range(3):
        if tried(zone, "seed"):
            continue
        up, lo, tc, _ = s.known(zone, 0)
        plan = [(onset, power, aft, kn) for onset in (.3, .4, .5, .6) for power in (1., 1.6, 2.4) for aft in (0, 1) for kn in (10, 15)]
        jobs = [dict(x=s.X, b=[r[1:10] for r in s.B], u0=up, l0=lo, onset=onset, power=power, lowerOnset=(.45, .65)[aft],
                     lowerPower=(1., 1.8)[aft], edge=.90, cl=s.CL[zone][kn], thickness=tc) for onset, power, aft, kn in plan]
        rows = s.probe("inverse", jobs)
        names = [f"onset {o:.0%} power {p:g} aft {a} at {kn} kn" for o, p, a, kn in plan]
        vectors = [vector(r["u"], r["l"]) if "error" not in r else None for r in rows]
        today = today_of(zone)
        known = [("today", vector(*s.known(zone, 0)[:2])), ("half", vector(*s.known(zone, .5)[:2])), ("trial", vector(*s.known(zone, 1)[:2]))]
        every = known + [(n, v) for n, v in zip(names, vectors) if v]
        records = score(zone, [shape(zone, v) for _, v in every])
        for (name, v), r in zip(every, records):
            f, info = value(zone, "drag", today, r)
            note(zone, "seed", name, f, info, v)
        got = [r["rms"] for r in rows if "error" not in r]
        print(f"zone {zone}: {len(got)} of 48 prescribed shapes solved, speed squared off by {min(got):.3f} to {max(got):.3f} rms;"
              f" {time.monotonic() - start:.0f} s", flush=True)
        for r in sorted(tried(zone, "seed"), key=lambda r: r["f"])[:6]:
            print("  ", {k: r.get(k) for k in ("name", "f", "ratio", "peak", "steady", "short", "pay", "conf")})


def ranked(zone, aim):
    """The seeds of a zone in the order from which an aim starts."""
    rows = [r for r in tried(zone, "seed") if "ratio" in r]
    return sorted(rows, key=(lambda r: r["pay"] - r["peak"]) if aim == "lift" else (lambda r: r["f"]))


def run(zone, aim, total, hidden=None, label=None, origin=None):
    label = label or aim
    state = s.OUT / f"z{zone}-{label}.json"
    today, wide = today_of(zone), scales(zone)
    wide = wide + wide + [.03]
    if state.exists():
        es = Strategy.load(state)
    else:
        rows = ranked(zone, aim)
        named = origin or ("today" if hidden else None)
        first = next(r for r in tried(zone, "seed") if r["name"] == named) if named else rows[0]
        print("starts from", first["name"], flush=True)
        es = Strategy([v / w for v, w in zip(first["v"], wide)])
    start = time.monotonic()
    while es.gen * LAMBDA < total and time.monotonic() - start < SECONDS:
        vectors = [[q * w for q, w in zip(v, wide)] for v in es.ask(f"{zone}-{label}")]
        bonus = None
        if hidden:
            bonus = [1 - .07 * math.exp(-sum(((a - b) / w) ** 2 for a, b, w in zip(v[:18], hidden, wide)) / 18) for v in vectors]
        records = score(zone, [shape(zone, v, aim == "thick") for v in vectors], bonus=bonus)
        values = [value(zone, aim, today, r) for r in records]
        for i, (v, (f, info)) in enumerate(zip(vectors, values)):
            note(zone, label, f"{label}-{es.gen}-{i}", f, info, v)
        es.tell([f for f, _ in values])
        es.save(state)
        if es.gen % 5 == 0:
            best = min(tried(zone, label), key=lambda r: r["f"])
            print(f"zone {zone} {label}: {es.gen * LAMBDA} shapes, step {es.sigma:.2f}, best",
                  {k: best.get(k) for k in ("name", "f", "ratio", "peak", "steady", "short", "tc", "conf", "cm")}, flush=True)
    return es.gen * LAMBDA >= total


def rejudge():
    """The first shapes by the margin of the first rule and of the changed one, side by side. Both read the same pressures."""
    old = s.OUT / "tried-first-rule.jsonl"
    rows = [json.loads(t) for t in old.read_text().splitlines()]
    TRIED.unlink(missing_ok=True)
    for zone in range(3):
        mine, today = [r for r in rows if r["zone"] == zone], today_of(zone)
        passed = {"both": 0, "neither": 0, "new only": [], "old only": [], "cannot tell": []}
        for r, q in zip(mine, score(zone, [shape(zone, r["v"]) for r in mine])):
            f, info = value(zone, "drag", today, q)
            note(zone, "seed", r["name"], f, info, r["v"])
            if not info:  # no drag ratio: neither a pass nor a fail of the margin
                miss = [k for k, p in ((q or {}).get("points") or {}).items() if p["fast"] is None]
                why = f"{len(miss)} fast cd missing, first {miss[0]}" if miss else (q or {}).get("error", "no shape, or today has no answer")
                passed["cannot tell"].append(f"{r['name']}: cannot tell, {why}")
                continue
            first = min(rule.SURFACE / max(-v, 1e-9) for k, v in q["suction"].items() if k != "trim") >= 1.15
            now = info["steady"] >= rule.STEADY[1] and info["short"] >= rule.SHORT[1]
            if first != now:
                passed["new only" if now else "old only"].append(
                    f"{r['name']}: ratio {info['ratio']:.3f}, lift {info['peak']:+.2f}, steady {info['steady']:.2f}, short {info['short']:.2f}")
            else:
                passed["both" if now else "neither"] += 1
        better = [r["name"] for r in tried(zone, "seed") if "ratio" in r and (r["ratio"] < 1 - rule.TIE or r["peak"] > rule.LIFT)]
        print(f"zone {zone}, {len(mine)} shapes: margin passes in both rules {passed['both']}, in neither {passed['neither']},"
              f" only the first {len(passed['old only'])}, only the changed {len(passed['new only'])},"
              f" cannot tell {len(passed['cannot tell'])};"
              f" shapes over 6 % less drag or 0.10 more lift in the fast method, by any margin: {better or 'none'}")
        for t in passed["cannot tell"] + passed["new only"] + passed["old only"]:
            print("   ", t)


def plants():
    """The plants of README section 4 that belong to the fast method."""
    today = today_of(0)
    up, lo, tc, _ = s.known(0, 0)
    # The nose is made thinner and the load aft stronger, step by step, until the fast method is no longer sure of itself.
    for hard in (1., 1.25, 1.5, 1.75, 2.):
        nose = [max(.05, 1 - (1 - f) * hard) for f in (.25, .35, .6, .9, 1, 1, 1, 1, 1)]
        exploit_up = [u * f for u, f in zip(up, nose)]
        exploit_lo = [v * f for v, f in zip(lo, nose)]
        for i, add in ((5, .01), (6, .03), (7, .035), (8, .02)):
            exploit_up[i] += add * hard
            exploit_lo[i] += add * hard
        placed = s.place(exploit_up, exploit_lo, tc, s.CHORD[0])
        r = score(0, [placed])[0] if placed else {"error": "no shape"}
        if "error" in r:
            print("exploiting shape", hard, r["error"])
            continue
        no, _ = rule.gates(0, today, dict(r, reversed=False, held=True, peaks={**r["peaks"], (2, "clean"): (1.6, 1.5), (4, "clean"): (1.6, 1.5)}))
        ok = any(t.startswith("confidence") for t in no)
        print("PASS" if ok else "FAIL", f"the exploiting shape at {hard}, confidence {r['conf']:.3f}, is refused: {no}")
        if ok:
            break
    rng = random.Random("hidden")
    wide = scales(0) * 2
    target = [v + 1.0 * w * rng.gauss(0, 1) for v, w in zip(vector(up, lo), wide)]
    done = run(0, "drag", 600, target, "plant")
    if not done:
        raise SystemExit(3)
    rows = tried(0, "plant")
    near = max(1 - .07 * 0 - (1 - .07 * math.exp(-sum(((a - b) / w) ** 2 for a, b, w in zip(q["v"][:18], target, wide)) / 18)) for q in rows)
    print("the hidden bonus that was reached:", f"{near:.1%} of 7 %; best f", min(q["f"] for q in rows))


if __name__ == "__main__":
    s.OUT.mkdir(parents=True, exist_ok=True)
    if sys.argv[1] == "seeds":
        seeds()
    elif sys.argv[1] == "rejudge":
        rejudge()
    elif sys.argv[1] == "plants":
        plants()
    else:
        zone, aim = int(sys.argv[2]), sys.argv[3]
        raise SystemExit(0 if run(zone, aim, int(sys.argv[4]) if len(sys.argv) > 4 else {"drag": 600}.get(aim, 300)) else 3)
