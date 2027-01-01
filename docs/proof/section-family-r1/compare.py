"""FS r1b. Keep the XS r7 process, pin, two starts and disagreement test."""
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import math
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "xs-r7-cambered-sections"))
import judge
import run_xfoil as xf

WEIGHTS = {10: .4, 15: .4, 20: .2}


def screen_points(reynolds):
    return [dict(Kind="screen", Kn=kn, Re=re, N=n, Angle=a)
            for kn, re in reynolds.items() for n in (2, 4) for a in (-4, 0, 4, 6, 7, 10)]


def paired_points(reynolds, loads, zone):
    points = []
    for kn, re in reynolds.items():
        cl = loads[zone, kn, 0]
        for n in (2, 4):
            for ratio in (.8, 1., 1.2):
                for dc in (-.1, 0, .1):
                    points.append(dict(Kind="pair", Kn=kn, Re=round(re*ratio), N=n, Target=cl+dc))
            for a in range(-4, 21):
                points.append(dict(Kind="sweep", Kn=kn, Re=re, N=n, Angle=a))
            for target in [loads[zone, kn, 30], *([-.1, -.05, 0.] if kn == 20 else [])]:
                points.append(dict(Kind="bank" if target > 0 else "drop", Kn=kn, Re=re, N=n, Target=target))
    for re in (1000000, 1500000):
        for n in judge.NCRITS:
            for a in judge.ALPHAS:
                points.append(dict(Kind="xs", Kn=20, Re=re, N=n, Angle=a))
    return points


def verdict(gains, null=False):
    if not gains or any(g is None or not math.isfinite(g) for g in gains):
        return "missing"
    if null:
        return "stop" if max(map(abs, gains)) >= .02 else "null holds"
    if min(gains) > .06:
        return "survives the cross-check with XFOIL"
    if max(gains) < -.06:
        return "loss"
    if max(map(abs, gains)) <= .06:
        return "TIE"
    return "mixed"


def controls():
    for gains, null, expected in (([0., 0.], True, "null holds"), ([0., .021], True, "stop"),
                                   ([.07]*3, False, "survives the cross-check with XFOIL"),
                                   ([.02]*3, False, "TIE"), ([.06]*3, False, "TIE"),
                                   ([.07, .07, -.01], False, "mixed"), ([.08, None], False, "missing")):
        if verdict(gains, null) != expected:
            raise ValueError("Paired control failed")
    def planted(cd):
        return dict(natural=dict(cd=cd), trip=dict(cd=cd),
                    product=dict(p=dict(cd=cd, analysisConfidence=1), matched=True))
    for ratio, expected in ((1., "null holds"), (.98, "TIE"), (.93, "survives the cross-check with XFOIL")):
        gains = [gain(b, t) for b,t in zip(drag(planted(.01)), drag(planted(.01*ratio)))]
        if verdict(gains, ratio == 1.) != expected:
            raise ValueError("Planted pair failed")


def data_file(path, count):
    if path.exists():
        for line in path.read_text().splitlines():
            try:
                values = list(map(float, line.split()[:count]))
            except ValueError:
                continue
            if len(values) == count and all(map(math.isfinite, values)):
                yield values


def fresh(task):
    contour, p, trip = task
    re_num, n = p["Re"], p["N"]
    request = f"CL {p['Target']:.7f}" if "Target" in p else f"ALFA {p['Angle']}"
    seq = [request]
    if p["Kind"] == "drop":
        seq.append("DUMP bl.txt")
    pressure = p["Kn"] == 20 and p["Kind"] in ("sweep", "drop", "bank")
    if pressure:
        seq.append("CPWR cp.txt")
    deck = xf.deck("s.dat", re_num, n, seq)
    if trip:
        deck = deck.replace(f"\nN {n}\n", f"\nN {n}\nXTR 0.05 0.05\n")
        if "XTR" not in deck:
            raise ValueError("Trip missing from deck")
    with tempfile.TemporaryDirectory() as work:
        shutil.copy(contour, Path(work, "s.dat"))
        try:
            subprocess.run([xf.BINARY], cwd=work, input=deck, capture_output=True,
                           text=True, timeout=xf.TIMEOUT, check=True)
        except subprocess.SubprocessError as exc:
            return dict(error=type(exc).__name__)
        polar = Path(work, "p.txt")
        if not polar.exists():
            return dict(error="no polar")
        head = re.search(r"Re =\s*([0-9.]+)\s+e\s+(\d+)\s+Ncrit =\s*([0-9.]+)", polar.read_text())
        # PWRT prints Re in millions to three decimals, including at a small tip.
        if not head or abs(float(head[1])*10**int(head[2])-re_num) > 500.01 or float(head[3]) != n:
            return dict(error="Re or Ncrit mismatch")
        for a, cl, cd, _, cm, top, bottom in data_file(polar, 7):
            if (abs(a-p.get("Angle", a)) > .0011 or abs(cl-p.get("Target", cl)) > .0002 or cd <= 0):
                continue
            if trip and (min(top, bottom) < 0 or max(top, bottom) > .0501):
                return dict(error="trip not observed on both sides")
            row = dict(alpha=a, cl=cl, cd=cd, cm=cm, top=top, bottom=bottom)
            if p["Kind"] == "drop":
                # Retain both sides for inspection. A converged polar cannot establish attachment.
                row["boundaryLayer"] = list(data_file(Path(work, "bl.txt"), 7))
            if pressure:
                row["pressure"] = list(data_file(Path(work, "cp.txt"), 2))
            return row
        return dict(error="no converged match")


def contours(j, folder):
    files = {}
    for tag, (u, l) in {"D": (j["U"], j["L"]), "F": (j["fit"]["upper"], j["fit"]["lower"])}.items():
        path = folder / (j["Name"] + tag + ".dat")
        xy = list(zip(j["X"], u))[::-1] + list(zip(j["X"], l))[1:]
        path.write_text("section\n" + "".join(f"{x:.12f} {y:.12f}\n" for x,y in xy))
        files[tag] = path
    return files


def cross_check(j, files, pool):
    groups = defaultdict(list)
    for p in j["Points"]:
        if p["Kind"] == "xs":
            groups[p["Re"], p["N"]].append(p)
    if not groups:
        return
    for (re_num, n), points in groups.items():
        for tag, file in files.items():
            jobs = [(file, re_num, n, ["ASEQ -5 10 0.5"], {})]
            jobs += [(file, re_num, n, [f"ALFA {p['Angle']}"], {}) for p in points]
            continued, *fresh_rows = pool.map(xf.solve, jobs)
            for p, rows in zip(points, fresh_rows):
                starts = p.setdefault("starts", {}).setdefault(tag, {})
                for label, result in (("fresh", rows), ("continued", continued)):
                    if isinstance(result, str):
                        continue
                    for a, cl, cd, *rest in result:
                        if abs(a-p["Angle"]) < .0011 and cd > 0 and math.isfinite(cd+cl):
                            starts[label] = (cl, cd, *rest)
    for points in groups.values():
        for p in points:
            prod = p["product"]["p"]
            p["state"] = judge.state((prod["cl"], prod["cd"]), p["starts"]) if prod else "absent"
    held = [a for a in judge.ALPHAS if all(points[a+4]["state"] == "inside" for points in groups.values())]
    j["held"] = judge.runs(held)


def gain(stock, trial):
    return round(1-trial/stock, 12) if stock and trial and stock > 0 and trial > 0 else None


def pairs(j):
    return {(p["Kn"], p["Re"], p["N"], p["Target"]): p for p in j["Points"] if p["Kind"] == "pair"}


def drag(p):
    result = p["product"]
    prod = result["p"]
    return (prod["cd"] if result["matched"] and prod["analysisConfidence"] >= .90 else None,
            p["natural"].get("cd"), p["trip"].get("cd"))


def clears_spread(stock, trial):
    pb, xb, _ = drag(stock)
    pt, xt, _ = drag(trial)
    return None not in (pb, xb, pt, xt) and min(pb-pt, xb-xt) > max(abs(pb-xb), abs(pt-xt))


def summary(stock, j):
    ref, test = pairs(stock), pairs(j)
    if len(ref) != 54 or ref.keys() != test.keys():
        raise ValueError("Incomplete or unmatched pair grid")
    by_speed = defaultdict(list)
    held = True
    for key, p in test.items():
        base = ref[key]
        p["gains"] = [gain(b, t) for b,t in zip(drag(base), drag(p))]
        p["clearsSpread"] = clears_spread(base, p)
        by_speed[key[0]].extend(p["gains"])
        if key[0] == 20 and not j["Name"].endswith("null"):
            for shape, point in ((stock, base), (j, p)):
                for a in (point["product"]["alpha"], point["natural"].get("alpha")):
                    if a is None or not any(lo <= a <= hi for lo,hi in shape.get("held", [])):
                        held = False
    gains = sum(by_speed.values(), [])
    if j["Name"].endswith("null"):
        return {"control": verdict(gains, True)}
    if j["Name"].startswith("2-"):
        return {"drag": "tip drag not judged"}
    result = verdict(gains)
    if result.startswith("survives") and not all(p["clearsSpread"] for p in test.values()):
        result = "undecided across methods"
    return dict(drag=result, held20=held,
                search=all(g is not None and g >= .02 for g in gains),
                worstWeightedRatio=None if None in gains else
                sum(w*(1-min(by_speed[kn])) for kn,w in WEIGHTS.items()))


def peaks(j):
    for kn in WEIGHTS:
        for n in (2, 4):
            for flow in ("natural", "trip"):
                sweep = {p["Angle"]: p[flow].get("cl") for p in j["Points"]
                         if p["Kind"] == "sweep" and p["Kn"] == kn and p["N"] == n}
                valid = {a:cl for a,cl in sweep.items() if cl is not None}
                a = max(valid, key=valid.get) if valid else None
                known = a is not None and a > 0 and all(k in valid for k in range(0, a+2))
                yield dict(kn=kn, n=n, flow=flow, peak=valid.get(a) if known else None,
                           angle=a if known else None, nextCl=valid[a+1] if known else None)


def compare(run, jobs, binary, out):
    if not binary.is_file() or hashlib.sha256(binary.read_bytes()).hexdigest() != xf.BINARY_SHA256:
        raise SystemExit("Missing or unpinned FR-091 XFOIL. No comparison.")
    stock, checks = {}, {}
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(4) as pool, \
            (out / "results.jsonl").open("w") as log:
        xf.BINARY = str(shutil.copy(binary, home))
        for j in jobs:
            name = j["Name"]
            zone, label = name.split("-")
            files = contours(j, Path(home))
            tasks = [(files["D"], p, trip) for p in j["Points"] if p["Kind"] != "xs"
                     for trip in ([False] if run == "a" else [False, True])]
            missing = 0
            for (_, p, trip), row in zip(tasks, pool.map(fresh, tasks)):
                p["trip" if trip else "natural"] = row
                missing += int("error" in row)
            info = dict(missing=missing, requested=len(tasks))
            if run == "c":
                cross_check(j, files, pool)
                if "held" in j:
                    info["heldAngles"] = j["held"]
                if label != "null":
                    j["peaksByXfoilUnchecked"] = list(peaks(j))
                if label == "stock":
                    stock[zone] = j
                else:
                    info.update(summary(stock[zone], j))
                    if label == "null":
                        checks[zone] = info["control"]
                    elif checks[zone] != "null holds" or info.get("held20") is False:
                        info["blocked"] = "null control or 20 kn coverage"
                        info.pop("search", None)
                        if zone != "2":
                            info["drag"] = "undecided"
            j["summary"] = info
            print(name, info, flush=True)
            print(json.dumps(j, allow_nan=False), file=log, flush=True)
    print("Screen only. Inspect the decision gates before selection.")
