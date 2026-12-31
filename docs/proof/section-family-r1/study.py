"""FS r1b, OURS. From the repo root: python docs/proof/section-family-r1/study.py a|b|c."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import shutil
import subprocess
import sys
import time

sys.dont_write_bytecode = True
from compare import compare, controls, screen_points, paired_points

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
PROBE = HERE.relative_to(ROOT) / "probe"
CAT = ROOT / "src/CfdWorkbench.Core/CatalogData"
DOTNET = shutil.which("dotnet") or shutil.which("dotnet.exe")
EDGE = .40  # mm, applied only to the final local outline
# Catalog, floor, trial thickness, camber increment, forward fullness
ZONES = (("surf-118", .118, .120, .003, .12),
         ("surf-105", .102, .102, -.002, 0),
         ("tip-ramp-084", .084, .090, -.004, .18))
SPEEDS = (10, 15, 20)


def probe(mode, jobs=(), foil=None):
    cmd = [DOTNET, str(PROBE / "bin/Release/net10.0/probe.dll"), mode]
    if foil:
        cmd.append(foil)
    result = subprocess.run(cmd, cwd=ROOT, text=True, check=True, stdout=subprocess.PIPE,
                            input="".join(json.dumps(j) + "\n" for j in jobs))
    return [json.loads(line) for line in result.stdout.splitlines()]


def loads(cases):
    targets = {}
    for case in cases:
        kn, bank = case["kn"], case["bank"]
        strips = case["strips"]
        if not math.isclose(2*sum(s["force"] for s in strips), case["lift"], rel_tol=1e-6):
            raise ValueError("Strip lift does not sum to trim")
        for z, (left, right) in enumerate(zip((0, .275, .775), (.275, .775, 1))):
            rows = [s for s in strips if left < s["eta"] <= right]
            area = sum(s["area"] for s in rows)
            cl = sum(s["clLocal"]*s["area"] for s in rows)/area
            force = 2*sum(s["force"] for s in rows)
            targets[z, kn, bank] = cl
            print(f"{kn} kn bank={bank} {ZONES[z][0]} cl={cl:.4f} lift={force:.2f} N "
                  f"twist={rows[0]['twistDeg']:.3f}..{rows[-1]['twistDeg']:.3f} deg")
    return targets


def seed(z, fraction):
    name, floor, tc, delta, k = ZONES[z]
    rows = (CAT / f"cfdw-{name}.dat").read_text().splitlines()[1:]
    points = [tuple(map(float, r.split())) for r in rows]
    nose = points.index((0., 0.))
    grid = []
    for (x, u), (xx, l) in zip(points[nose::-1], points[nose:], strict=True):
        if x != xx or (0 < x < 1 and u <= l):
            raise ValueError("Bad catalog grid")
        m = (u+l)/2 + fraction*delta*6.75*x*(1-x)**2
        grid.append((x, m, (u-l)*(1+fraction*k*(.3-x))))
    peak = max(t for _, _, t in grid)
    return floor + fraction*(tc-floor), [(x, m, t/peak) for x, m, t in grid]


def placed(a, b, w, chord):
    tc = (1-w)*a[0] + w*b[0]
    grid = []
    for (x, m, t), (xx, n, h) in zip(a[1], b[1], strict=True):
        if x != xx:
            raise ValueError("Incompatible grids")
        grid.append((x, m+w*(n-m), t+w*(h-t)))
    gap = EDGE/chord
    scale = min((tc-gap*x)/t for x, _, t in grid if t > 0)
    shape = [(x, m, scale*t+x*gap) for x, m, t in grid]
    if (not math.isclose(chord*shape[-1][2], EDGE) or
            not math.isclose(max(t for _, _, t in shape), tc) or
            any(t <= 0 for _, _, t in shape[1:]) or
            min(t*chord for x, _, t in shape if .30 <= x <= .35) < .8):
        raise ValueError("Edge, thickness or handling floor")
    return shape


def job(name, chord, shape, points):
    x, m, t = zip(*shape)
    digest = hashlib.sha256(json.dumps(shape).encode()).hexdigest()
    return dict(Name=name, Hash=digest, Chord=chord, X=x, U=[v+h/2 for v,h in zip(m,t)],
                L=[v-h/2 for v,h in zip(m,t)], Points=points)


def sections(plan, targets, run):
    jobs = []
    for label, fraction in (("stock", 0), ("half", .5), ("trial", 1)):
        seeds = [seed(z, fraction) for z in range(3)]
        for i, chord in enumerate(plan["chords"]):
            j = min(i//20, 1)
            shape = placed(seeds[j], seeds[j+1], i/20-j, chord)
            if i % 20:
                continue
            z = i//20
            name = f"{z}-{label}"
            reynolds = {kn: round(kn*1852/3600*chord/1000/plan["nu"]) for kn in SPEEDS}
            points = screen_points(reynolds) if run == "a" else paired_points(reynolds, targets, z)
            jobs.append(job(name, chord, shape, points))
            if run == "a" and label == "stock":
                rows = (CAT / f"cfdw-{ZONES[z][0]}.dat").read_text().splitlines()[1:]
                native = [tuple(map(float, r.split())) for r in rows]
                k = native.index((0., 0.))
                sharp = [(x, (u+l)/2, u-l) for (x,u), (_,l) in zip(native[k::-1], native[k:])]
                jobs.append(job(f"{z}-native", chord, sharp, screen_points(reynolds)))
    return jobs


def evaluate(jobs):
    rows = iter(probe("polar", jobs))
    for j in jobs:
        fit = next(rows)
        if fit["name"] != j["Name"]:
            raise ValueError("Wrong contour")
        j["fit"] = fit
        for p in j["Points"]:
            p["product"] = next(rows)
        print(f"{j['Name']} residual={fit['maxResidual']:.6g} c area={fit['areaMm2']:.3f} mm2 "
              f"Ixx={fit['ixxMm4']:.4f} mm4")
    if next(rows, None) is not None:
        raise ValueError("Unexpected product rows")


def null_refit(j):
    # Reconstruct stock from its product fit, remove the fitted opening, then
    # apply the same physical edge and peak as the original stock.
    fit = j["fit"]
    gap = fit["upper"][-1]-fit["lower"][-1]
    grid = [(x, (u+l)/2, u-l-x*gap) for x,u,l in zip(j["X"], fit["upper"], fit["lower"])]
    z = int(j["Name"][0])
    base = ZONES[z][1], grid
    return job(f"{z}-null", j["Chord"], placed(base, base, 0, j["Chord"]),
               [{k:v for k,v in p.items() if k != "product"} for p in j["Points"] if p["Kind"] == "pair"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", choices="abc")
    parser.add_argument("--foil", help="FoilDSL file relative to the repository root")
    parser.add_argument("--product-only", action="store_true")
    parser.add_argument("--xfoil", type=Path, default=ROOT / ".tmp-cfd/xfoil/Xfoil/bin/xfoil")
    args = parser.parse_args()
    start = time.monotonic()
    controls()
    if not DOTNET:
        raise SystemExit(".NET 10 SDK required")
    subprocess.run([DOTNET, "build", str(PROBE), "-c", "Release", "-m:1", "-v:q"], cwd=ROOT, check=True)
    run = args.run
    plan, *cases = probe("plan" if run == "a" else "wing", foil=args.foil)
    print("OURS", plan["hash"], "chord mm", plan["chords"][::20])
    targets = loads(cases)
    out = ROOT / ".tmp-cfd/section-family-r1" / (run + ("-product" if args.product_only else ""))
    out.mkdir(parents=True, exist_ok=True)
    (out / "wing.json").write_text(json.dumps([plan, *cases], indent=2))
    if run != "b":
        jobs = sections(plan, targets, run)
        evaluate(jobs)
        if run == "c":
            nulls = [null_refit(j) for j in jobs if j["Name"].endswith("stock")]
            evaluate(nulls)
            jobs = jobs[:3] + nulls + jobs[3:]
        (out / "product.json").write_text(json.dumps(jobs, indent=1))
        if args.product_only:
            print("Product only. No comparison.")
        else:
            compare(run, jobs, args.xfoil.resolve(), out)
    print(f"{out} in {time.monotonic()-start:.1f} s")


if __name__ == "__main__":
    main()
