"""Track P: apply the C7 rule to heldab.sh rows.

usage: mw.py <tsv>... --cond Q|G --hi <name> --lo <name>
Tests whether <hi>'s held p95 values are larger than <lo>'s: the exact one-sided Mann-Whitney p (all splits enumerated),
the median difference, and the mean load of each group. Separates iff p <= 0.025 and median(hi) - median(lo) >= 1.0 ms;
in G the comparison is load-confounded when the mean loads differ by more than 5 points.
"""
import argparse
import itertools
import statistics

parser = argparse.ArgumentParser()
parser.add_argument("tsv", nargs="+")
parser.add_argument("--cond", required=True)
parser.add_argument("--hi", required=True)
parser.add_argument("--lo", required=True)
args = parser.parse_args()

rows = {}
for path in args.tsv:
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            f = line.rstrip("\n").split("\t")
            if f[1] != args.cond or f[4] == "na":
                continue
            rows.setdefault(f[2], []).append((float(f[4]), float(f[9]) if f[9] != "not-recorded" else float("nan"), float(f[8]) if f[8] != "na" else float("nan")))


def u_greater(x: list[float], y: list[float]) -> float:
    return sum(1.0 if a > b else 0.5 if a == b else 0.0 for a in x for b in y)


hi = [r[0] for r in rows.get(args.hi, [])]
lo = [r[0] for r in rows.get(args.lo, [])]
if len(hi) < 5 or len(lo) < 5:
    raise SystemExit(f"too few runs: {args.hi} {len(hi)}, {args.lo} {len(lo)} (need >= 5 each)")
observed = u_greater(hi, lo)
pooled = hi + lo
count = extreme = 0
for chosen in itertools.combinations(range(len(pooled)), len(hi)):
    pick = set(chosen)
    u = u_greater([pooled[i] for i in pick], [pooled[i] for i in range(len(pooled)) if i not in pick])
    count += 1
    extreme += u >= observed
p = extreme / count
diff = statistics.median(hi) - statistics.median(lo)
load_hi = statistics.mean(r[1] for r in rows[args.hi])
load_lo = statistics.mean(r[1] for r in rows[args.lo])
for name in (args.hi, args.lo):
    vals = rows[name]
    print(f"{args.cond} {name} n={len(vals)} held p95 {[v[0] for v in vals]} median {statistics.median(v[0] for v in vals):.2f}"
          f" | free p95 median {statistics.median(v[2] for v in vals):.2f} | load {[v[1] for v in vals]} mean {statistics.mean(v[1] for v in vals):.1f}")
confounded = args.cond == "G" and abs(load_hi - load_lo) > 5
verdict = "LOAD-CONFOUNDED" if confounded else ("SEPARATES" if p <= 0.025 and diff >= 1.0 else "DOES-NOT-SEPARATE")
print(f"RULE {args.cond} {args.hi}>{args.lo}: U={observed:g} exact one-sided p={p:.4f} median diff {diff:+.2f} ms"
      f" load diff {load_hi - load_lo:+.1f} -> {verdict}")
