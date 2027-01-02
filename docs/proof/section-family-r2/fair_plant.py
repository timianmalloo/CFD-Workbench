"""The one fair plant (Ruling 449), in the MID zone: the root cannot hold one, as its null refit fails. The target is the first of
six seeded draws that the FULL rule calls a gain once 7 % is taken off every drag, with held set for the plant alone. A draw is
taken up when it lies at a mean square of 0.5 to 1.5 of the search scale from today, costs no penalty and has a fast drag
ratio under 1.0108 everywhere, the most that a gain after 7 % off allows. Each pick call works for at most 200 s (exit 3 while
work is left). From the repository root:

    py -3.15 docs/proof/section-family-r2/fair_plant.py pick     # -> .tmp-cfd/fs-r2/full-fair.jsonl
    python3 docs/proof/section-family-r2/xfoil_tier.py full .tmp-cfd/fs-r2/full-fair.jsonl .tmp-cfd/fs-r2/full-fair-x.jsonl
    py -3.15 docs/proof/section-family-r2/fair_plant.py judge    # -> .tmp-cfd/fs-r2/plant-fair/target.json, exit 1 if none
    py -3.15 docs/proof/section-family-r2/plant_size.py 5 2400 fair
"""
import json
import random
import sys
import time

sys.dont_write_bytecode = True
import rule  # noqa: E402
import search  # noqa: E402
import shapes as s  # noqa: E402
import tiers  # noqa: E402

OUT = s.OUT / "plant-fair"


def _draws(rng, now, wide):
    draws = []
    while len(draws) < 48:
        v = [a + w * rng.gauss(0, 1) for a, w in zip(now, wide)]
        if .5 <= sum(((a - b) / w) ** 2 for a, b, w in zip(v, now, wide)) / 18 <= 1.5:
            draws.append(v)
    return draws


def pick():
    up, lo, *_ = s.known(1, 0)
    rng, wide = random.Random("hidden-fair"), search.scales(1) * 2
    now, today = search.vector(up, lo)[:18], search.today_of(1)
    OUT.mkdir(parents=True, exist_ok=True)
    state = OUT / "pick.json"
    found, drawn = json.loads(state.read_text()) if state.exists() else ([], 0)
    for _ in range(drawn // 48):
        _draws(rng, now, wide)
    start = time.monotonic()
    while len(found) < 6 and drawn < 48000:
        if time.monotonic() - start > 200:
            state.write_text(json.dumps([found, drawn]))
            print(f"{len(found)} taken up of {drawn} draws so far")
            return 3
        draws = _draws(rng, now, wide)
        for i, (v, r) in enumerate(zip(draws, search.score(1, [search.shape(1, v) for v in draws]))):
            _, info = search.value(1, "drag", today, r)
            g = rule.gains(today, r, ("fast",), list(today["points"])) if info and info["pay"] == 0 else {}
            if g and all(x is not None and x > 1 - 1.0108 for x in g.values()) and len(found) < 6:
                found.append((drawn + i + 1, v))
        drawn += 48
    print(f"{len(found)} draws taken up of {drawn}: {[n for n, _ in found]}")
    if not found:
        return 1
    (OUT / "draws.json").write_text(json.dumps({f"fair-{k}": v for k, (_, v) in enumerate(found, 1)}))
    items = tiers.base_items(1) + [(f"fair-{k}", search.shape(1, v)) for k, (_, v) in enumerate(found, 1)]
    tiers.dump(tiers.pack(1, items, rule.GRID), s.OUT / "full-fair.jsonl")
    return 0


def judge():
    every = tiers.load(s.OUT / "full-fair-x.jsonl")
    today = every["today"]
    null = rule.null_word(today, every["null"])
    for name, v in json.loads((OUT / "draws.json").read_text()).items():
        r = every[name]
        for p in r["points"].values():
            for m in p:
                p[m] = p[m] and p[m] * .93
        r["held"] = True
        j = rule.judge(1, today, r, null)
        print(f"{name} with 7 % off its drag: {j['word']} | {j['reason'][:200]}")
        if j["word"] == "gain" and j["parts"]["drag"][0] == "gain":
            (OUT / "target.json").write_text(json.dumps(v))
            print("planted:", name)
            return 0
    print("no draw is a gain by the full rule: no fair plant was built")
    return 1


if __name__ == "__main__":
    raise SystemExit({"pick": pick, "judge": judge}[sys.argv[1]]())
