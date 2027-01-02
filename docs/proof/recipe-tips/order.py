"""The order of the recipe wings under each rule for tip strips that are not judged.

usage: order.py <strips.tsv>     (strips.tsv: `measure strips <prompt.txt> <strips.tsv>`)
"""
import csv
import sys
from collections import defaultdict

AREA = LIFT = 0.005


def num(r, k):
    return float(r[k]) if r.get(k) not in (None, "", "-") else None


def load(path):
    cases = defaultdict(lambda: defaultdict(dict))
    with open(path, encoding="utf-8") as f:
        for r in csv.DictReader(f, delimiter="\t"):
            if r["slug"].startswith("refused") or r.get("slug") is None or r["drag_note"] is None:
                continue
            cases[r["brief"], r["discipline"]][r["slug"]][float(r["speed_kn"])] = r
    return cases


def usable(r, borne):
    """A drag that may be compared: the product has it, or the strips under the section data are borne."""
    if r["drag_note"] == "ok":
        return True
    return borne and r["drag_note"] == "re-below-range" and num(r, "d2_N") is not None


def drag(wing, speeds, kind):
    a, b = (("d2_N", "d4_N"), ("worse_d2_N", "worse_d4_N"))[kind]
    mean = [sum(num(wing[v], k) for v in speeds) / len(speeds) for k in (a, b)]
    return max(mean) + num(next(iter(wing.values())), "trim_N")


def share(wing, speeds):
    return max(num(wing[v], "all_area") for v in speeds), max(num(wing[v], "all_lift") for v in speeds)


def order(case, rule):
    first = {n: next(iter(w.values())) for n, w in case.items()}
    borne = rule == "lens"
    if borne:
        inside = []
        for n, w in case.items():
            a, l = share(w, [v for v in w if num(w[v], "all_area") is not None])
            if first[n]["in_order"] == "1" or (a <= AREA and l <= LIFT):
                inside.append(n)
    else:
        inside = [n for n in case if first[n]["in_order"] == "1"]
    if not inside:
        return [], {}, [], []
    speeds = sorted(set.intersection(*[{v for v, r in case[n].items() if usable(r, borne)} for n in inside]))
    if not speeds:
        return inside, {}, [], []
    d = {n: (drag(case[n], speeds, 0), drag(case[n], speeds, 1)) for n in inside}
    key = {n: (int(first[n]["misses"]), d[n][0]) for n in inside}
    v = {n: num(first[n], "vcrit_kn") for n in inside}
    front = [a for a in inside if not any(b != a and key[b][0] <= key[a][0] and d[b][0] <= d[a][0] + 1e-9 and v[b] >= v[a] - 1e-9 and (d[b][0] < d[a][0] - 1e-9 or v[b] > v[a] + 1e-9) for b in inside)]
    ranked = sorted(front, key=lambda n: (key[n], -v[n]))
    ties = []
    for i, a in enumerate(inside):
        for b in inside[i + 1:]:
            lo, hi = sorted((a, b), key=lambda n: d[n][0])
            # The order of two holds when the better one, made worse, still has less drag; only strips that the order bears today are as they are.
            if d[lo][1] >= d[hi][0]:
                ties.append((lo, hi))
    return ranked, d, ties, speeds


if __name__ == "__main__":
    cases = load(sys.argv[1])
    for (brief, disc), case in cases.items():
        now, lens = order(case, "now"), order(case, "lens")
        print(f"## {brief} | {disc} | speeds now {now[3]} lens {lens[3]}")
        for n, w in case.items():
            r0 = next(iter(w.values()))
            vs = [v for v in w if num(w[v], "all_area") is not None]
            print("  %-28s now %-4s lens %-4s %-3s area %.3f%% lift %.3f%% moment %.3f%% drag %.3f%% worst %.1f%%+ misses %s | n: %s | %s" % (
                n, r0["rank"], (lens[0].index(n) + 1) if n in lens[0] else ("in" if n in lens[1] else "-"), "ord" if r0["in_order"] == "1" else "NOT",
                *(100 * max(num(w[v], k) for v in vs) for k in ("all_area", "all_lift", "all_moment")),
                100 * max((num(w[v], "all_d2_N") or 0) / (num(w[v], "d2_N") or 1e9) for v in vs),
                100 * max((num(w[v], "worse_d2_N") or 0) / (num(w[v], "d2_N") or 1e9) - 1 for v in vs), r0["misses"],
                " ".join("%g:%s+%s+%s%s" % (v, w[v]["already_n"], w[v]["swept_n"], w[v]["slow_n"], "" if w[v]["drag_note"] == "ok" else "!" + w[v]["drag_note"][:9]) for v in vs),
                "now %.3f lens %.3f/%.3f" % (now[1].get(n, (0, 0))[0], *lens[1].get(n, (0, 0)))))
        print("  ties under the lens:", lens[2])

