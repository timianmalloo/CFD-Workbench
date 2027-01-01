"""FS r2: at what size does the free search find the hidden 7 % to 6 %? The plant of README section 4, run larger: the same
method, the same target, the same seeding of the random numbers, more starts and more generations. From the repository root:

    py -3.15 docs/proof/section-family-r2/plant_size.py <starts> <shapes a start> [fair]     # exit 3 while work is left

The first target had more drag than today even with its bonus, so it was never a gain. The fair one is the first draw, in the
order of the seed 'hidden-fair', that keeps every limit, costs nothing more than today without the bonus (value <= 1.000)
and lies at a mean square of 0.5 to 1.5 of the search's scale from today: with its bonus it beats today by 7 % or more.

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


def fair_target(up, lo):
    """The first draw that is a gain of 7 % or more once the bonus is on it. Kept, so every part sees the same one."""
    path = OUT / "target.json"
    if path.exists():
        return json.loads(path.read_text())
    rng, wide = random.Random("hidden-fair"), search.scales(0) * 2
    now, today = search.vector(up, lo)[:18], search.today_of(0)
    for batch in range(1000):
        draws = []
        while len(draws) < 48:
            v = [a + w * rng.gauss(0, 1) for a, w in zip(now, wide)]
            if .5 <= sum(((a - b) / w) ** 2 for a, b, w in zip(v, now, wide)) / 18 <= 1.5:
                draws.append(v)
        records = search.score(0, [search.shape(0, v) for v in draws])
        for i, (v, r) in enumerate(zip(draws, records)):
            f, info = search.value(0, "drag", today, r)
            if info and info["pay"] == 0 and f <= 1.:
                path.write_text(json.dumps(v))
                print(f"fair target: draw {48 * batch + i + 1}, value {f:.4f} without the bonus, {f * .93:.4f} with it; today 1.0000")
                return v
    raise SystemExit("no fair target in 48000 draws")


def main(starts, total, fair=False):
    global OUT
    if fair:
        OUT = s.OUT / "plant-fair"
    seeds = [r for r in search.tried(0, "seed") if "ratio" in r]
    names = (["today"] + [r["name"] for r in sorted(seeds, key=lambda r: r["f"]) if r["name"] != "today"])[:starts]
    up, lo, *_ = s.known(0, 0)
    rng, wide = random.Random("hidden"), search.scales(0) * 2
    target = [v + 1.0 * w * rng.gauss(0, 1) for v, w in zip(search.vector(up, lo), wide)]
    OUT.mkdir(exist_ok=True)
    if fair:
        target = fair_target(up, lo)
    s.OUT, began = OUT, time.monotonic()
    for k, name in enumerate(names):
        search.TRIED = OUT / f"tried-{k}.jsonl"
        if not search.TRIED.exists():
            search.TRIED.write_text("".join(json.dumps(r) + "\n" for r in seeds), newline="\n")
        label = "plant" if k == 0 else f"plant-start{k}"
        state = OUT / f"z0-{label}.json"
        if state.exists() and json.loads(state.read_text())["gen"] * search.LAMBDA >= total:
            continue
        if time.monotonic() - began > 30 or not search.run(0, "drag", total, target, label, name):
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
