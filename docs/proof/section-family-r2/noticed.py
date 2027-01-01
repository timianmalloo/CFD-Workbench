"""Shapes that were NOTICED by looking at the runs of the hidden-gain plant (plant_size.py), not found by the free search. Their
numbers there carry the plant's bonus, which scales every drag alike and is divided out. The three best distinct root shapes go
to the whole grid and are judged by rule.py as every shape is. From the repository root:

    py -3.15 docs/proof/section-family-r2/noticed.py pick     # -> .tmp-cfd/fs-r2/full-noticed.jsonl
    python3 docs/proof/section-family-r2/xfoil_tier.py full .tmp-cfd/fs-r2/full-noticed.jsonl .tmp-cfd/fs-r2/full-noticed-x.jsonl
    py -3.15 docs/proof/section-family-r2/noticed.py judge
"""
import json
import math
import random
import sys

sys.dont_write_bytecode = True
import rule  # noqa: E402
import search  # noqa: E402
import shapes as s  # noqa: E402
import tiers  # noqa: E402


def pick():
    up, lo, *_ = s.known(0, 0)
    rng, wide = random.Random("hidden"), search.scales(0) * 2
    target = [v + 1.0 * w * rng.gauss(0, 1) for v, w in zip(search.vector(up, lo), wide)]
    rows = []
    for path in sorted((s.OUT / "plant").glob("tried-*.jsonl")):
        for r in map(json.loads, path.read_text().splitlines()):
            if r["aim"] == "seed" or "ratio" not in r:
                continue
            bonus = 1 - .07 * math.exp(-sum(((a - b) / w) ** 2 for a, b, w in zip(r["v"][:18], target, wide)) / 18)
            rows.append(dict(r, ratio=r["ratio"] / bonus, f=r["f"] - r["ratio"] + r["ratio"] / bonus, file=path.name))
    chosen, items, notes = [], tiers.base_items(0), {}
    for r in sorted(rows, key=lambda r: r["f"]):
        p = search.shape(0, r["v"])
        if any(math.dist(p["u"] + p["l"], q["u"] + q["l"]) / math.sqrt(2 * len(s.X)) < tiers.FAR for q in chosen):
            continue
        chosen.append(p)
        label = f"noticed-{len(chosen)}"
        items.append((label, p))
        notes[label] = f"{r['file']} {r['name']}"
        print(label, notes[label], {k: r[k] for k in ("f", "ratio", "pay", "peak", "steady", "short", "conf", "cm")})
        if len(chosen) == 3:
            break
    packed = tiers.pack(0, items, rule.GRID, notes)
    for r in packed:
        print(f"{r['name']}: confidence {r['conf']:.4f} (floor {rule.CONFIDENCE}), fit {r['fit']:.5f} (limit {rule.FIT})")
    tiers.dump(packed, s.OUT / "full-noticed.jsonl")


def judge():
    every = tiers.load(s.OUT / "full-noticed-x.jsonl")
    today = every["today"]
    null = rule.null_word(today, every["null"])
    print("null refit:", null)
    out = {}
    for name, r in every.items():
        j = out[name] = rule.judge(0, today, r, null)
        print(f"{name}: {j['word'].upper()} | {j['reason']}")
        for k, v in j["parts"].items():
            print(f"    {k}: {v[0]} ({v[1]})")
        print("    refused:", j["refused"], "open:", j["open"])
        for m in rule.METHODS:
            g = [v for k, v in rule.gains(today, r, (m,)).items() if v is not None]
            print(f"    {m}: {len(g)} of {len(rule.GRID)} points, saves {min(g):+.1%} to {max(g):+.1%}" if g else f"    {m}: no point")
    (s.OUT / "judged-noticed.json").write_text(json.dumps(out, indent=1))


if __name__ == "__main__":
    {"pick": pick, "judge": judge}[sys.argv[1]]()
