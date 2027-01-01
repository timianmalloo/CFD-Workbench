"""FS r2: the XFOIL half (README, sections 2 and 3). Inside WSL, from the repository root, with the pinned build in .tmp-cfd/xfoil:

    python3 docs/proof/section-family-r2/xfoil_tier.py twenty|full|test <in.jsonl> <out.jsonl>
    python3 docs/proof/section-family-r2/xfoil_tier.py bound <zone 0|1> <trip|worst> [shapes]

Each call works for at most a minute and goes on at the next one; exit 3 while work is left.
"""
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import math
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

sys.dont_write_bytecode = True
import rule  # noqa: E402
import shapes as s  # noqa: E402
import search  # noqa: E402
import compare  # noqa: E402  (round one)
xf = compare.xf
SECONDS = 60
SAME_CL, SAME_LN = .02, .03


def write(folder, name, x, u, l):
    path = Path(folder, name + ".dat")
    xy = list(zip(x, u))[::-1] + list(zip(x, l))[1:]
    path.write_text("section\n" + "".join(f"{a:.12f} {b:.12f}\n" for a, b in xy))
    return path


def process(contour, re, n, trip, sequence, keep=()):
    """One XFOIL process. Rows of the polar, and the kept files as tables."""
    deck = xf.deck("s.dat", round(re), n, sequence)
    if trip:
        deck = deck.replace(f"\nN {n}\n", f"\nN {n}\nXTR 0.05 0.05\n")
        assert "XTR" in deck
    with tempfile.TemporaryDirectory() as work:
        shutil.copy(contour, Path(work, "s.dat"))
        try:
            subprocess.run([xf.BINARY], cwd=work, input=deck, capture_output=True, text=True, timeout=30)
        except subprocess.TimeoutExpired:
            pass
        rows = []
        for a, cl, cd, _, cm, top, bottom in compare.data_file(Path(work, "p.txt"), 7):
            if cd > 0 and not (trip and max(top, bottom) > .0501):
                rows.append((a, cl, cd, cm, top, bottom))
        return rows, {k: list(compare.data_file(Path(work, k), c)) for k, c in keep}


def between(rows, cl):
    """(cd, cm, alpha) at a lift, between two converged angles at most half a degree apart."""
    rows = sorted(set(rows))
    for p, q in zip(rows, rows[1:]):
        if q[0] - p[0] <= .5001 and p[1] < q[1] and p[1] <= cl <= q[1]:
            w = (cl - p[1]) / (q[1] - p[1])
            return math.exp((1 - w) * math.log(p[2]) + w * math.log(q[2])), (1 - w) * p[3] + w * q[3], (1 - w) * p[0] + w * q[0]
    return None


def walks(targets, guess):
    lo, hi = round(guess(min(targets)) - 1.5, 1), round(guess(max(targets)) + 1.5, 1)
    return [f"ASEQ {lo} {hi} 0.25"], [f"ASEQ {hi} {lo} -0.25"], [f"ASEQ {lo - .3:.1f} {hi} 0.1"]


def drag(contour, re, n, trip, targets, guess, both=False):
    """{target: (cd, cm, alpha) or None}. With both, up and down must agree, else the value is missing."""
    up, down, fine = walks(targets, guess)
    first = process(contour, re, n, trip, up)[0]
    out = {t: between(first, t) for t in targets}
    if both or None in out.values():
        second = process(contour, re, n, trip, down)[0]
        other = {t: between(second, t) for t in targets}
        third = None
        for t in targets:
            a, b = out[t], other[t]
            # The finer walk goes up, so it can stand for the walk up only: no walk down, no value.
            if both and a is None and b:
                third = third if third is not None else process(contour, re, n, trip, fine)[0]
                a = between(third, t)
            if both:
                out[t] = a if a and b and abs(math.log(a[0] / b[0])) <= SAME_LN and abs(a[2] - b[2]) * .11 <= SAME_CL else None
            else:
                out[t] = a or b
        if not both and None in out.values():
            third = process(contour, re, n, trip, fine)[0]
            out = {t: v or between(third, t) for t, v in out.items()}
    return out


def peak(contour, re, n, trip):
    """(first greatest lift, lift one degree later or None, angle), from a walk through the peak without a gap over a degree."""
    for sequence in (["ASEQ 4 20 0.5"], ["ASEQ 4 20 0.25"], ["ASEQ 8 20 0.2"], ["ASEQ 6 20 0.1"]):
        rows = sorted(set(process(contour, re, n, trip, sequence)[0]))
        for i in range(1, len(rows) - 1):
            a, b, c = rows[i - 1:i + 2]
            if b[1] > a[1] and b[1] >= c[1] and b[0] - a[0] <= .51 and c[0] - b[0] <= .51 and all(
                    q[0] - p[0] <= 1.01 for p, q in zip(rows[:i], rows[1:i + 1])) and (c[1] < b[1] - 1e-4 or i + 2 < len(rows)):
                later = next(((p[1] + (q[1] - p[1]) * (b[0] + 1 - p[0]) / (q[0] - p[0])) for p, q in zip(rows[i:], rows[i + 1:])
                              if p[0] <= b[0] + 1 <= q[0] and q[0] - p[0] <= 1.01), None)
                return b[1], later, b[0]
    return None


def excursions(contour, zone, n, trip, angle):
    """{name: (lowest Cp, reversed or not, cm)} at 20 kn. angle gives the angle of attack at a lift."""
    trim = angle(s.CL[zone][20])
    want = {"cl 0": angle(0.), "cl -0.05": angle(-.05), "cl -0.10": angle(-.10), "trim -2 deg": trim - 2, "trim +4.4 deg": trim + 4.4,
            "bank 30 deg": angle(s.BANKS[zone] or s.CL[zone][20]), "trim": trim}
    out = {}
    for name, a in want.items():
        for shift, lead in ((0, 1.), (0, 0), (.05, 1.), (-.05, 1.), (.1, 0), (-.1, 0)):
            b = round(a + shift, 2)
            sequence = ([f"ASEQ {b + lead:.2f} {b:.2f} -0.25"] if lead else [f"ALFA {b}"]) + ["CPWR c.txt", "DUMP b.txt"]
            rows, files = process(contour, s.reynolds(zone, 20), n, trip, sequence, (("c.txt", 2), ("b.txt", 7)))
            hit = [r for r in rows if abs(r[0] - b) < .0011]
            layer = [r for r in files["b.txt"] if r[1] <= 1.0]
            if hit and files["c.txt"] and layer:
                out[name] = (min(r[1] for r in files["c.txt"]), any(r[6] < 0 for r in layer), hit[-1][3])
                break
        else:
            out[name] = None
    return out


def add(rec, contour, zone, pool, full):
    """Fill the XFOIL half of one record."""
    guess = lambda cl: cl * 9 - rec.get("zero", 2.8)  # noqa: E731
    grid = rule.GRID if full else [k for k in rule.GRID if k[1] == 1.]
    pts, cms, angles = {}, [], {}
    tasks = [(kn, f, n, trip) for kn, f, n in dict.fromkeys(k[:3] for k in grid) for trip in (False, True)]

    def one(t):
        kn, f, n, trip = t
        return drag(contour, s.reynolds(zone, kn, f), n, trip, [s.CL[zone][kn] + d for d in rule.OFFSETS], guess, full)
    for (kn, f, n, trip), got in zip(tasks, pool.map(one, tasks)):
        for d, v in zip(rule.OFFSETS, got.values()):
            pts.setdefault((kn, f, n, d), {})["trip" if trip else "clean"] = v and v[0]
            if v:
                cms.append(v[1])
                angles[v[2]] = s.CL[zone][kn] + d
    keys = [(n, trip) for n in rule.NCRITS for trip in (False, True)]
    peaks = dict(zip(keys, pool.map(lambda k: peak(contour, s.reynolds(zone, 10), k[0], k[1]), keys)))
    rec["peaksX"] = [[n, "trip" if t else "clean", v] for (n, t), v in peaks.items()]
    rec["pointsX"] = [[*k, v.get("clean"), v.get("trip")] for k, v in pts.items()]
    rec["cmX"] = cms
    if full:
        low = process(contour, s.reynolds(zone, 20), 2, False, ["ASEQ 0 -6 -0.25"])[0] + \
            process(contour, s.reynolds(zone, 20), 2, False, ["ASEQ 0 3 0.25"])[0]

        def angle(cl):
            v = between(low, cl)
            return v[2] if v else guess(cl)
        found = list(pool.map(lambda k: excursions(contour, zone, k[0], k[1], angle), keys))
        rec["suctionX"], rec["reversedX"] = {}, {}
        for name in rule.SUCTION:
            v = [e[name] for e in found]
            rec["suctionX"][name] = None if None in v else min(q[0] for q in v)
            rec["reversedX"][name] = None if None in v else any(q[1] for q in v)
            rec["cmX"] += [q[2] for q in v if q] + ([None] if None in v else [])
    return rec


def tier(mode, source, target):
    todo = [json.loads(t) for t in Path(source).read_text().splitlines()]
    out = Path(target)
    done = {json.loads(t)["name"] for t in out.read_text().splitlines()} if out.exists() else set()
    start = time.monotonic()
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(4) as pool, out.open("a") as log:
        setup(home)
        for rec in todo:
            if rec["name"] in done:
                continue
            if time.monotonic() - start > SECONDS:
                return 3
            contour = write(home, "c", rec["x"], rec["u"], rec["l"])
            add(rec, contour, rec["zone"], pool, mode == "full")
            missing = sum(v is None for p in rec["pointsX"] for v in p[4:])
            print(rec["name"], f"{missing} of {2 * len(rec['pointsX'])} drag values missing,", "peaks", [p[2] and round(p[2][0], 3) for p in rec["peaksX"]],
                  f"{time.monotonic() - start:.0f} s", flush=True)
            print(json.dumps(rec), file=log, flush=True)
    return 0


def setup(home):
    binary = s.ROOT / ".tmp-cfd/xfoil/Xfoil/bin/xfoil"
    if hashlib.sha256(binary.read_bytes()).hexdigest() != xf.BINARY_SHA256:
        raise SystemExit("not the pinned XFOIL")
    xf.BINARY = str(shutil.copy(binary, home))


def inertia(placed, chord):
    """Second moment about the centroid and the horizontal axis, mm4. Checked against the product in `test`."""
    p = [(x * chord, y * chord) for x, y in list(zip(s.X, placed["u"]))[::-1] + list(zip(s.X, placed["l"]))[1:]]
    a = q = i = 0.
    for (x, y), (v, w) in zip(p, p[1:] + p[:1]):
        c = x * w - v * y
        a, q, i = a + c / 2, q + c * (y + w) / 6, i + c * (y * y + y * w + w * w) / 12
    return abs(i - q * q / a)


def bound(zone, aim, total):
    """The strategy with XFOIL inside. No refusals but thickness, inertia and edge, so that what it cannot reach nobody can."""
    state = s.OUT / f"bound-{zone}-{aim}.json"
    wide = (search.scales(zone) * 2)
    start = time.monotonic()
    up, lo, tc, _ = s.known(zone, 0)
    grid = [k for k in rule.GRID if k[1] == 1. and k[2] == 2]
    use = ("trip",) if aim == "trip" else ("clean", "trip")
    base = s.place(up, lo, tc, s.CHORD[zone])
    floor = inertia(base, s.CHORD[zone])
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(4) as pool:
        setup(home)

        def values(job):
            i, placed = job
            if placed is None:
                return None
            contour = write(home, f"b{i}", s.X, placed["u"], placed["l"])
            pts = {}
            for kn in rule.SPEEDS:
                for m in use:
                    got = drag(contour, s.reynolds(zone, kn), 2, m == "trip", [s.CL[zone][kn] + d for d in rule.OFFSETS], lambda c: c * 9 - 2.8)
                    for d, v in zip(rule.OFFSETS, got.values()):
                        pts.setdefault((kn, 1., 2, d), {})[m] = v and v[0]
            return dict(points=pts)
        today = values(("today", base))
        es = search.Strategy.load(state) if state.exists() else search.Strategy(
            [v / w for v, w in zip(search.vector(up, lo)[:18], wide)])
        with (s.OUT / "tried.jsonl").open("a") as log:
            while es.gen * search.LAMBDA < total and time.monotonic() - start < SECONDS:
                vectors = [[q * w for q, w in zip(v, wide)] for v in es.ask(f"bound{zone}{aim}")]
                placed = [s.place(*search.unvector(v), tc, s.CHORD[zone]) for v in vectors]
                f = []
                for i, (v, p, r) in enumerate(zip(vectors, placed, pool.map(values, enumerate(placed)))):
                    ratio = r and rule.worst_ratio(today, r, use, grid)
                    thin = max(0, 1 - inertia(p, s.CHORD[zone]) / floor) if p else 1
                    f.append(9. if ratio is None else ratio + 5 * thin)
                    row = dict(zone=zone, aim="bound-" + aim, name=f"bound-{aim}-{es.gen}-{i}", f=round(f[-1], 5),
                               v=[round(q, 7) for q in v])
                    if ratio is not None:
                        g = rule.gains(today, r, use, grid)
                        row.update(ratio=round(ratio, 5), least=round(min(g.values()), 5), most=round(max(g.values()), 5), thin=round(thin, 5))
                    print(json.dumps(row), file=log)
                es.tell(f)
                es.save(state)
                print(f"zone {zone} bound {aim}: {es.gen * search.LAMBDA} shapes, step {es.sigma:.2f}, best of this round {min(f):.4f},"
                      f" without a value {sum(v == 9. for v in f)}", flush=True)
    return 0 if es.gen * search.LAMBDA >= total else 3


def test():
    """The inertia against the product's number for today's sections, and the walk against the fresh points of round one."""
    known = (10145.839975639616, 2731.825029291076)
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(4) as pool:
        setup(home)
        bad = 0
        for zone in (0, 1):
            up, lo, tc, _ = s.known(zone, 0)
            p = s.place(up, lo, tc, s.CHORD[zone])
            i = inertia(p, s.CHORD[zone])
            ok = abs(i / known[zone] - 1) < .002
            bad += not ok
            print("PASS" if ok else "FAIL", f"zone {zone}: inertia {i:.1f} mm4, product {known[zone]:.1f}")
            contour = write(home, "t", s.X, p["u"], p["l"])
            rec = add({}, contour, zone, pool, True)
            old = next(j for j in map(json.loads, (s.OUT / "run-c.jsonl").open()) if j["Name"] == f"{zone}-stock")
            index = {(q["Kn"], round(q["Re"] / s.reynolds(zone, q["Kn"]), 1), q["N"], round(q["Target"] - s.CL[zone][q["Kn"]], 2)): q
                     for q in old["Points"] if q["Kind"] == "pair"}
            for m, name in ((4, "natural"), (5, "trip")):
                d, none = [], 0
                for row in rec["pointsX"]:
                    q = index[(row[0], round(row[1], 1), row[2], round(row[3], 2))][name].get("cd")
                    if q and row[m]:
                        d.append(row[m] / q - 1)
                    none += row[m] is None
                ok = max(map(abs, d)) < .01
                bad += not ok
                print("PASS" if ok else "FAIL", f"zone {zone} {name}: {len(d)} drag values of round one met within {max(map(abs, d)):.2%},"
                      f" {none} of 54 missing here")
            print("  peaks", rec["peaksX"])
            print("  suction", {k: v and round(v, 3) for k, v in rec["suctionX"].items()}, "reversed", rec["reversedX"])
    return bad


if __name__ == "__main__":
    mode = sys.argv[1]
    if mode == "test":
        raise SystemExit(bool(test()))
    if mode == "bound":
        raise SystemExit(bound(int(sys.argv[2]), sys.argv[3], int(sys.argv[4]) if len(sys.argv) > 4 else 200))
    raise SystemExit(tier(mode, sys.argv[2], sys.argv[3]))
