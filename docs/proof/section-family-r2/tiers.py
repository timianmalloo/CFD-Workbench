"""FS r2: chooses the shapes that go up a tier and puts the two methods together for the rule. From the repository root:

    py -3.15 docs/proof/section-family-r2/tiers.py pick <zone>            # today, null, twenty -> .tmp-cfd/fs-r2/twenty-<zone>.jsonl
    py -3.15 docs/proof/section-family-r2/tiers.py rank <zone>            # reads twenty-<zone>-x.jsonl
    py -3.15 docs/proof/section-family-r2/tiers.py full <zone> <name>...  # today, null and the named ones on the whole grid
    py -3.15 docs/proof/section-family-r2/tiers.py judge <zone>           # reads full-<zone>-x.jsonl and gives the words
"""
import json
import math
import sys

sys.dont_write_bytecode = True
import rule  # noqa: E402
import search  # noqa: E402
import shapes as s  # noqa: E402

FAR = 5e-4
FIRST = [k for k in rule.GRID if k[1] == 1.]


def null_shape(zone):
    """Today's contour straight from its coordinates, as round one places it: the other road to the same section."""
    tc, grid = s.study.seed(zone, 0)
    p = s.study.placed((tc, grid), (tc, grid), 0, s.CHORD[zone])
    x, m, t = zip(*p)
    y = [i for i, v in enumerate(x) if v >= .9][0]
    return dict(x=x, u=[a + b / 2 for a, b in zip(m, t)], l=[a - b / 2 for a, b in zip(m, t)], tc=max(t), gap_mm=t[-1] * s.CHORD[zone],
                t90mm=t[y] * s.CHORD[zone])


def fast(zone, items, grid):
    """items: (name, placed). The fast half of each, on a grid."""
    jobs = [search.job(zone, n, p, grid) for n, p in items]
    for j, (_, p) in zip(jobs, items):
        j["x"] = p.get("x", s.X)
    return [search.record(zone, p, r, grid) for (_, p), r in zip(items, s.probe("score", jobs), strict=True)]


def pack(zone, items, grid, extra=None):
    rows = []
    for (name, p), r in zip(items, fast(zone, items, grid)):
        if "error" in r:
            print("left out", name, r["error"])
            continue
        r["points"] = [[*k, v["fast"]] for k, v in r["points"].items()]
        r["peaks"] = [[n, v] for (n, _), v in r["peaks"].items()]
        rows.append(dict(name=name, zone=zone, x=list(p.get("x", s.X)), u=list(p["u"]), l=list(p["l"]), cv=[p.get("cvUpper"), p.get("cvLower")],
                         note=(extra or {}).get(name, ""), **r))
    return rows


def dump(rows, path):
    path.write_text("".join(json.dumps(r) + "\n" for r in rows), newline="\n")
    print(path.name, len(rows), "shapes")


def base_items(zone):
    up, lo, tc, _ = s.known(zone, 0)
    return [("today", s.place(up, lo, tc, s.CHORD[zone])), ("null", null_shape(zone))]


def pick(zone):
    plan = {"drag": 10, "lift": 5, "thick": 5} if zone != 2 else {"lift": 10, "thick": 10}
    chosen, items, notes = [], base_items(zone), {}
    for aim, count in plan.items():
        rows = [r for r in search.tried(zone, aim) + (search.tried(zone, "seed") if aim == "drag" else []) if "ratio" in r and
                r["name"] != "today"]
        got = 0
        for r in sorted(rows, key=lambda r: r["f"]):
            p = search.shape(zone, [*r["v"], 0.][:19], aim == "thick")
            if any(math.sqrt(sum((a - b) ** 2 for a, b in zip(p["u"] + p["l"], q["u"] + q["l"])) / len(s.X) / 2) < FAR for q in chosen):
                continue
            chosen.append(p)
            items.append((r["name"], p))
            notes[r["name"]] = aim
            got += 1
            if got == count:
                break
    dump(pack(zone, items, FIRST, notes), s.OUT / f"twenty-{zone}.jsonl")


def load(path):
    """The record that rule.py reads, both halves together."""
    out = {}
    for r in map(json.loads, path.read_text().splitlines()):
        pts = {(k[0], k[1], k[2], k[3]): {"fast": k[4]} for k in r["points"]}
        for *k, clean, trip in r["pointsX"]:
            pts[tuple(k)].update(clean=clean, trip=trip)
        peaks = {(n, "fast"): v for n, v in r["peaks"]}
        peaks.update({(n, m): v and v[:2] for n, m, v in r["peaksX"]})
        rev = r.get("reversedX")
        drop = [rev[k] for k in rule.SUCTION[:3]] if rev else [None]
        out[r["name"]] = dict(r, points=pts, peaks=peaks, cm=r["cm"] + r["cmX"], suction=r.get("suctionX", r["suction"]),
                              reversed=True if True in drop else None if None in drop else False, held=r.get("held"))
    return out


def rank(zone):
    every = load(s.OUT / f"twenty-{zone}-x.jsonl")
    today = every["today"]
    lines = []
    for name, r in every.items():
        g = rule.gains(today, r, grid=FIRST)
        by = {m: [v for k, v in g.items() if k[4] == m and v is not None] for m in rule.METHODS}
        ratio = {m: rule.worst_ratio(today, r, (m,), FIRST) for m in rule.METHODS}
        rises = [(r["peaks"][k][0] - today["peaks"][k][0]) if r["peaks"].get(k) and today["peaks"].get(k) else None
                 for k in [(n, m) for m in rule.METHODS for n in rule.NCRITS]]
        lines.append((max((v or 9) for v in ratio.values()), name, r["note"], r["tc"], ratio, by, rises))
    for worst, name, aim, tc, ratio, by, rises in sorted(lines, key=lambda q: q[0]):
        print(f"{name:34s} {aim:6s} t/c {tc:.4f} ratio " + " ".join(f"{m} {v:.3f}" if v else f"{m} -" for m, v in ratio.items()) +
              " | saves " + " ".join(f"{m} {min(v):+.1%}..{max(v):+.1%}" for m, v in by.items() if v) +
              " | lift " + " ".join("-" if v is None else f"{v:+.2f}" for v in rises))


def speeds(zone, today, r):
    """The drag at each speed by itself: Reynolds numbers and the saving against today, least to most, in each method."""
    for kn in rule.SPEEDS:
        low, high = (s.reynolds(zone, kn, f) for f in (rule.FACTORS[0], rule.FACTORS[-1]))
        parts = []
        for m in rule.METHODS:
            g = [v for k, v in rule.gains(today, r, (m,)).items() if k[0] == kn]
            got = [v for v in g if v is not None]
            parts.append(f"{m} {min(got):+.1%} to {max(got):+.1%} ({len(got)}/{len(g)})" if got else f"{m} no point")
        print(f"    {kn} kn, Re {low:,.0f} to {high:,.0f}: saves " + "; ".join(parts))
    w = rule.worst_ratio(today, r)
    print("    weighted drag ratio over the whole grid:", "-" if w is None else f"{w:.3f}")


def full(zone, names):
    rows = {r["name"]: r for r in map(json.loads, (s.OUT / f"twenty-{zone}.jsonl").read_text().splitlines())}
    items = base_items(zone)
    for n in names:
        r = rows[n]
        items.append((n, dict(u=r["u"], l=r["l"], tc=r["tc"], t90mm=r["t90mm"], gap_mm=r["gap_mm"], cvUpper=r["cv"][0], cvLower=r["cv"][1])))
    dump(pack(zone, items, rule.GRID, {n: rows[n]["note"] for n in names}), s.OUT / f"full-{zone}.jsonl")


def judge(zone):
    every = load(s.OUT / f"full-{zone}-x.jsonl")
    today = every["today"]
    null = rule.null_word(today, every["null"])
    print("null refit:", null)
    out = {}
    for name, r in every.items():
        j = rule.judge(zone, today, r, null)
        out[name] = j
        print(f"{name}: {j['word'].upper()} | {j['reason']}")
        for k, v in j["parts"].items():
            print(f"    {k}: {v[0]} ({v[1]})")
        print("    refused:", j["refused"], "open:", j["open"])
        speeds(zone, today, r)
    (s.OUT / f"judged-{zone}.json").write_text(json.dumps(out, indent=1))


if __name__ == "__main__":
    do, zone = sys.argv[1], int(sys.argv[2])
    {"pick": pick, "rank": rank, "judge": judge}.get(do, lambda z: full(z, sys.argv[3:]))(zone)
