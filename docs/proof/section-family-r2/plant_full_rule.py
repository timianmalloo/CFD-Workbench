"""Can a fair 7 % plant be a gain by the FULL rule? Reads the recorded full records of today and of the null refit; runs no
solver. held is set for this question alone, as Ruling 449 says for the plant. From the repository root, after the full runs:
    py -3.15 docs/proof/section-family-r2/plant_full_rule.py"""
import copy
import sys

sys.dont_write_bytecode = True
import rule  # noqa: E402
import shapes as s  # noqa: E402
import tiers  # noqa: E402

for zone in (0, 1):
    every = tiers.load(s.OUT / f"full-{zone}-x.jsonl")
    today = every["today"]
    null = rule.null_word(today, every["null"])
    gap = max((abs(p["fast"] - p["clean"]) / p["fast"], k) for k, p in today["points"].items())
    over = sum(abs(p["fast"] - p["clean"]) / p["fast"] > .07 for p in today["points"].values())
    print(f"zone {zone}: null refit {null}; fast against XFOIL clean for today: up to {gap[0]:.1%} at {gap[1]}, over 7 % at {over} of {len(today['points'])}")
    for bonus in (.07, .10, .15, .20, .30):
        new = copy.deepcopy(today)
        for p in new["points"].values():
            for m in p:
                p[m] *= 1 - bonus
        new["held"] = True
        j = rule.judge(zone, today, new, null)
        print(f"    today with {bonus:.0%} less drag in every method: {j['word']} | {j['reason'][:150]}")
