"""FS r2: at what size does the free search find the hidden 7 % to 6 %? The plant of README section 4, run larger: the same
method, the same target, the same seeding of the random numbers, more starts and more generations. From the repository root:

    py -3.15 docs/proof/section-family-r2/plant_size.py <starts> <shapes a start> [fair]     # exit 3 while work is left

With fair: the mid zone, and the target that fair_plant.py proved a gain by the full rule (rows under plant-fair).

The starts are today (the start of the first plant) and then the best seeds, as the search orders them. State and rows are kept
under .tmp-cfd/fs-r2/plant, so a larger call goes on from a smaller one. The table of the study is not written.
"""
import json
import math
import random
import sys
import time

sys.dont_write_bytecode = True
import search  # noqa: E402
import shapes as s  # noqa: E402

OUT = s.OUT / "plant"


def main(starts, total, fair=False):
    global OUT
    if fair:
        OUT = s.OUT / "plant-fair"
    z = 1 if fair else 0
    seeds = [r for r in search.tried(z, "seed") if "ratio" in r]
    names = (["today"] + [r["name"] for r in sorted(seeds, key=lambda r: r["f"]) if r["name"] != "today"])[:starts]
    up, lo, *_ = s.known(z, 0)
    rng, wide = random.Random("hidden"), search.scales(z) * 2
    target = [v + 1.0 * w * rng.gauss(0, 1) for v, w in zip(search.vector(up, lo), wide)]
    OUT.mkdir(exist_ok=True)
    if fair:
        target = json.loads((OUT / "target.json").read_text())
    s.OUT, began = OUT, time.monotonic()
    for k, name in enumerate(names):
        search.TRIED = OUT / f"tried-{k}.jsonl"
        if not search.TRIED.exists():
            search.TRIED.write_text("".join(json.dumps(r) + "\n" for r in seeds), newline="\n")
        label = "plant" if k == 0 else f"plant-start{k}"
        state = OUT / f"z{z}-{label}.json"
        if state.exists() and json.loads(state.read_text())["gen"] * search.LAMBDA >= total:
            continue
        if time.monotonic() - began > 30 or not search.run(z, "drag", total, target, label, name):
            return 3
    best = []
    for k, name in enumerate(names):
        rows = [json.loads(t) for t in (OUT / f"tried-{k}.jsonl").read_text().splitlines()]
        rows = [r for r in rows if r["aim"] != "seed"][:math.ceil(total / search.LAMBDA) * search.LAMBDA]
        reached = max(.07 * math.exp(-sum(((a - b) / w) ** 2 for a, b, w in zip(r["v"][:18], target, wide)) / 18) for r in rows)
        best.append(reached)
        print(f"start {k} ({name}): {len(rows)} shapes, reached {reached:.2%} of 7 %, best f {min(r['f'] for r in rows)}")
    print("PASS" if max(best) >= .06 else "FAIL", f"{starts} starts of {total} shapes: reached {max(best):.2%} of the hidden 7 %")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(int(sys.argv[1]), int(sys.argv[2]), sys.argv[3:] == ["fair"]))
