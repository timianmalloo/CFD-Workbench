"""The values behind the verdicts, in one file, and what follows from them. From the repository root:

    py -3.15 docs/proof/section-family-r2/verdicts.py          # reads verdicts.json alone: counts, the table of 6.5, the plants
    py -3.15 docs/proof/section-family-r2/verdicts.py pack     # writes verdicts.json from the records under .tmp-cfd/fs-r2

verdicts.json holds, for each shape judged by the whole rule and for today's and the refit of each list, every value that rule.py
reads (the moment as its least and greatest), what each plant reached, and the count of the points that the walk-down rule removed.
"""
import json
import math
import random
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import rule  # noqa: E402

FILE = Path(__file__).with_name("verdicts.json")
LISTS = {"root": 0, "mid": 1, "tip": 2, "noticed": 0, "fair": 1}     # list -> zone
SOURCE = {"root": "0", "mid": "1", "tip": "2", "noticed": "noticed", "fair": "fair"}
PEAKS = [(n, m) for n in rule.NCRITS for m in rule.METHODS]
PLAIN = ("conf", "fit", "reversed", "tc", "ixx", "t90mm", "gap_mm", "held")
DRAG_SHAPES = {"root": ("drag-20-7", "drag-21-15", "drag-16-18"), "mid": ("drag-24-17", "drag-15-1", "drag-22-6")}


def finite(v):
    return v if v is None or isinstance(v, bool) or math.isfinite(v) else None


def small(r):
    cm = r.get("cm") or [None]
    return dict(points=[[finite(r["points"].get(k, {}).get(m)) for m in rule.METHODS] for k in rule.GRID],
                peaks=[[finite(v) for v in (r["peaks"].get(k) or (None, None))] for k in PEAKS],
                cm=[min(cm), max(cm)] if all(rule.number(v) for v in cm) else [None],
                suction=[finite(r["suction"].get(n)) for n in rule.SUCTION], **{k: finite(r.get(k)) for k in PLAIN})


def record(s):
    return dict(points={k: dict(zip(rule.METHODS, v)) for k, v in zip(rule.GRID, s["points"])},
                peaks=dict(zip(PEAKS, s["peaks"])), cm=s["cm"], suction=dict(zip(rule.SUCTION, s["suction"])),
                **{k: s[k] for k in PLAIN})


def pack():
    import search  # noqa: PLC0415
    import shapes as s  # noqa: PLC0415
    import tiers  # noqa: PLC0415

    out = dict(lists={}, before={}, walk=dict(removed=0, changed=0, values=0), plants={})
    for name, tag in SOURCE.items():
        old_path, new_path = (s.OUT / f"full-{tag}-{x}.jsonl" for x in ("x", "x2"))
        old = {r["name"]: r for r in map(json.loads, old_path.read_text().splitlines())}
        new = {r["name"]: r for r in map(json.loads, new_path.read_text().splitlines())}
        assert old.keys() == new.keys(), name
        for shape, r in new.items():
            for a, b in zip(old[shape]["pointsX"], r["pointsX"], strict=True):
                assert a[:4] == b[:4]
                for x, y in zip(a[4:], b[4:]):
                    out["walk"]["values"] += x is not None
                    out["walk"]["removed"] += x is not None and y is None
                    out["walk"]["changed"] += x != y and not (x is not None and y is None)
        out["lists"][name] = {shape: small(r) for shape, r in tiers.load(new_path).items()}
        judged = s.OUT / f"judged-{tag}.json"
        if judged.exists():
            out["before"][name] = {shape: j["word"] for shape, j in json.loads(judged.read_text()).items()}

    def reached(folder, rows_of, target, zone):
        wide = search.scales(zone) * 2
        got = []
        for path in sorted(folder.glob("tried*.jsonl")):
            rows = [r for r in map(json.loads, path.read_text().splitlines()) if r["aim"].startswith("plant")]
            best = [.07 * math.exp(-sum(((a - b) / w) ** 2 for a, b, w in zip(r["v"][:18], target, wide)) / 18) for r in rows]
            got.append(best[:rows_of] if rows_of else best)
        return got

    up, lo, *_ = s.known(0, 0)
    rng, wide = random.Random("hidden"), search.scales(0) * 2
    hidden = [v + 1.0 * w * rng.gauss(0, 1) for v, w in zip(search.vector(up, lo), wide)]
    first = reached(s.OUT, 600, hidden, 0)
    out["plants"]["first, root, 1 start x 600"] = [max(next(g for g in first if g))]
    large = reached(s.OUT / "plant", 0, hidden, 0)
    out["plants"]["first, root, 5 starts x 2400"] = [max(g[:2400]) for g in large[:5]]
    out["plants"]["first, root, 10 starts x 4800"] = [max(g[:4800]) for g in large[:10]]
    target = json.loads((s.OUT / "plant-fair" / "target.json").read_text())
    out["plants"]["fair, mid, 5 starts x 2400"] = [max(g[:2400]) for g in reached(s.OUT / "plant-fair", 0, target, 1)]
    text = json.dumps(out, separators=(",", ":"), allow_nan=False)
    FILE.write_text(text + "\n", newline="\n")
    print(FILE.name, len(text), "bytes")


def span(today, r, methods, kn):
    got = [v for m in methods for k, v in rule.gains(today, r, (m,)).items() if k[0] == kn and v is not None]
    return f"{min(got):+.1%} to {max(got):+.1%}" if got else "-"


def show():
    data = json.loads(FILE.read_text())
    counts, tripped, noticed = {}, [], {}
    for name, shapes in data["lists"].items():
        zone = LISTS[name]
        every = {k: record(v) for k, v in shapes.items()}
        today = every["today"]
        null = rule.null_word(today, every["null"])
        print(f"{name}: null refit {null}")
        for shape, r in every.items():
            if name == "fair":
                continue
            j = rule.judge(zone, today, r, null)
            was = data["before"].get(name, {}).get(shape)
            changed = f"  (was {was})" if was and was != j["word"] else ""
            print(f"  {shape}: {j['word']} | {j['reason'][:150]}{changed}")
            if shape in ("today", "null"):
                continue
            into = noticed if name == "noticed" else counts
            into[j["word"]] = into.get(j["word"], 0) + 1
            if name in ("root", "mid"):
                tripped += [v for v in rule.gains(today, r, ("trip",)).values() if v is not None]
        for shape in DRAG_SHAPES.get(name, ()):
            r = every[shape]
            w = rule.worst_ratio(today, r)
            print(f"  | {name} `{shape}` | {rule.judge(zone, today, r, null)['word']} | {'-' if w is None else f'{w:.3f}'} | "
                  f"{span(today, r, ('fast', 'clean'), 10)} | {span(today, r, ('fast', 'clean'), 15)} | "
                  f"{span(today, r, ('trip',), 10)}; {span(today, r, ('trip',), 15)} |")
        if name == "tip":
            print("  today's tip, suction margins:", {n: round(rule.PLACES[n][0] / -v, 2) for n, v in today["suction"].items() if v})
        if name == "fair":
            r = every["fair-1"]
            for p in r["points"].values():
                for m in p:
                    p[m] = p[m] and p[m] * .93
            r["held"] = True
            print("  fair-1 with 7 % off its drag:", rule.judge(zone, today, r, null)["word"])
    print("the search's shapes:", sum(counts.values()), counts)
    print("noticed in the plant runs:", noticed)
    print(f"most tripped drag saved by a root or mid shape of the search: {max(tripped):+.1%}")
    print("XFOIL values of the whole rule:", data["walk"])
    for label, got in data["plants"].items():
        print(f"plant {label}: reached {max(got):.2%} of 7 %")


if __name__ == "__main__":
    pack() if sys.argv[1:] == ["pack"] else show()
