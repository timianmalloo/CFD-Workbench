"""Why the plant stops at 3.86 %: the planted shape and the best rows of plant_size.py, scored through the function that the
search makes small. No search. After plant_size.py 10 4800, from the repository root: py -3.15 docs/proof/section-family-r2/plant_wall.py"""
import json, math, random, sys
sys.dont_write_bytecode = True
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import rule, search, shapes as s
up, lo, *_ = s.known(0, 0)
rng, wide = random.Random("hidden"), search.scales(0) * 2
today_v = search.vector(up, lo)
target = [v + 1.0 * w * rng.gauss(0, 1) for v, w in zip(today_v, wide)]
dist = lambda v: sum(((a - b) / w) ** 2 for a, b, w in zip(v[:18], target, wide)) / 18
rows = [r for k in range(10) for r in map(json.loads, (s.OUT / "plant" / f"tried-{k}.jsonl").read_text().splitlines()) if r["aim"] != "seed"]
near, low = min(rows, key=lambda r: dist(r["v"])), min(rows, key=lambda r: r["f"])
items = [("planted", target), ("nearest tried", near["v"]), ("lowest f tried", low["v"]), ("today", today_v)]
items += [(f"today to planted {t:.2f}", [a + t * (b - a) for a, b in zip(today_v, target)]) for t in (.25, .5, .75, .9)]
today = search.today_of(0)
placed = [search.shape(0, v) for _, v in items]
for (label, v), p, r in zip(items, placed, search.score(0, placed)):
    if not p or not r or "error" in r:
        print(label, "NOT PLACED OR NOT SCORED", r and r.get("error")); continue
    bonus = 1 - .07 * math.exp(-dist(v))
    plain = search.value(0, "drag", today, r)
    for q in r["points"].values():
        q["fast"] = q["fast"] and q["fast"] * bonus
    f, info = search.value(0, "drag", today, r)
    print(f"{label:24s} bonus {1 - bonus:.2%} f {f:.4f} (without bonus {plain[0]:.4f}) " + " ".join(f"{k} {info[k]:.4f}" for k in ("ratio", "pay", "peak", "steady", "short", "conf", "cm") if k in info)
          + f" fit {r['fit']:.5f} t/c {r['tc']:.4f} ixx/today {r['ixx'] / today['ixx']:.4f} t90 {r['t90mm']:.2f}")
print("rows", len(rows), "lowest f in the rows", low["f"], "with bonus", f"{.07 * math.exp(-dist(low['v'])):.2%}")
