"""FS r1. Run python docs/proof/section-family-r1/study.py [--xfoil BINARY].
OURS throughout except the brief, catalog, ITTC record and XS r8 measurements.
Geometry and load screens only. Optional XFOIL pilot cannot award a win.
"""
import argparse
import csv
import hashlib
import math
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[3]
XS = ROOT / "docs/proof/xs-r8-measured-sections"
CAT = ROOT / "src/CfdWorkbench.Core/CatalogData"
WATER = ROOT / "src/CfdWorkbench.Analysis/IttcWater.csv"
PIN = "a8753b948992d46d37cde3afa77a423bf4f7904fe2dea882d522f456e9cf5f7c"
SPAN, EDGE, SKIN = .900, .40, .20  # m, mm, mm per face
# Name, eta, chord mm, relative loading, t/c, camber change, fullness, net spar floor mm
ZONES = (("surf-118", 0, 115, 1.12, .120, .003, .12, 12),
         ("surf-105", .55, 100, 1, .102, -.002, 0, 8),
         ("tip-ramp-084", 1, 20, .55, .090, -.004, .18, .8))


def loads():
    with WATER.open() as f:
        rho, nu, pv = next(map(float, r[2:]) for r in csv.reader(f) if r[:2] == ["22", "35.16504"])
    # Exact integrals of piecewise linear chord and chord times linear loading.
    area = weighted = 0
    for a, b in zip(ZONES, ZONES[1:]):
        width = SPAN * (b[1] - a[1]) / 1000
        area += width * (a[2] + b[2]) / 2
        weighted += width * (a[2]*(2*a[3]+b[3]) + b[2]*(a[3]+2*b[3])) / 6
    weight = 98 * 9.80665
    print(f"OURS S={area*1e4:.3f} cm² AR={SPAN**2/area:.3f} W={weight:.2f} N mean factor={weighted/area:.6f}")
    cases = {}
    for kn in (10, 15, 20):
        speed = kn * 1852 / 3600
        q = rho * speed**2 / 2
        cl = weight / (q * area)
        print(f"{kn} kn q={q:.1f} Pa CL={cl:.4f} wave=±{math.degrees(math.atan(.4/speed)):.2f}° "
              f"sigma(h=0)={(101325-pv)/q:.3f}")
        for name, _, chord, factor, *_ in ZONES:
            local = cl * factor * area / weighted
            re = round(speed * chord / 1000 / nu)
            turn = local * (1/math.cos(math.radians(30))-1) / .10
            print(f"  {name:13} cl={local:.4f} Re={re} turn=+{turn:.2f}°",
                  "" if 50000 <= re <= 1000000 else "OUTSIDE")
            cases[name, kn] = re, local
        # Independent integration by Simpson's rule on each linear segment.
        force = 0
        for a, b in zip(ZONES, ZONES[1:]):
            u, v = cases[a[0], kn][1], cases[b[0], kn][1]
            force += q*SPAN*(b[1]-a[1])*(a[2]*u+(a[2]+b[2])*(u+v)+b[2]*v)/6000
        if not math.isclose(force, weight):
            raise ValueError("strip loads do not close")
    return cases


def contour(zone):
    name, _, chord, _, tc, delta, k, floor = zone
    lines = (CAT / f"cfdw-{name}.dat").read_text().splitlines()[1:]
    old = [tuple(map(float, row.split())) for row in lines]
    i = old.index((0., 0.))
    stations = []
    for (x, u), (xx, l) in zip(old[i::-1], old[i:], strict=True):
        if abs(x-xx) > 1e-12 or (0 < x < 1 and u <= l):
            raise ValueError("unexpected catalog grid")
        camber = (u+l)/2 + delta*6.75*x*(1-x)**2
        stations.append((x, camber, (u-l)*(1+k*(.3-x))))
    # Keep max thickness on this grid while opening the physical edge.
    gap = EDGE / chord
    scale = min((tc-gap*x)/t for x, _, t in stations if t > 0)
    shape = [(x, m, scale*t+x*gap) for x, m, t in stations]
    depth = min(t*chord for x, _, t in shape if .30 <= x <= .35) - 2*SKIN
    edge = chord*shape[-1][2]
    if (depth < floor or not math.isclose(edge, EDGE) or
            not math.isclose(max(t for _, _, t in shape), tc) or
            any(t <= 0 for _, _, t in shape[1:])):
        raise ValueError(f"{name} fails geometry screen")
    print(f"{name} catalog edge={(old[0][1]-old[-1][1])*chord:.3f} mm "
          f"trial edge={edge:.3f} mm ({100*gap:.3f}%) sampled net depth={depth:.3f} mm")
    trial = [(x, m+t/2) for x, m, t in reversed(shape)] + [(x, m-t/2) for x, m, t in shape[1:]]
    return old, trial, [(x, t/tc) for x, _, t in shape]


def blend_screen(shapes):
    # Placement.cs:101-107 on sampled thicknesses. Linear t/c here is a study
    # input, not the seeder's fitted channel. Recheck the emitted surface later.
    for i, (a, b) in enumerate(zip(ZONES, ZONES[1:])):
        gaps = []
        for j in range(1, 20):
            w = j/20
            chord = (1-w)*a[2] + w*b[2]
            height = chord*((1-w)*a[4] + w*b[4])
            grid = [(x, (1-w)*u + w*v) for (x, u), (xx, v) in
                    zip(shapes[i][2], shapes[i+1][2], strict=True) if x == xx]
            if len(grid) != len(shapes[i][2]):
                raise ValueError("different chord grids")
            scale = height / max(t for _, t in grid)
            gaps.append(scale*grid[-1][1])
            depth = scale*min(t for x, t in grid if .30 <= x <= .35) - 2*SKIN
            if depth < (1-w)*a[-1]+w*b[-1] or gaps[-1] < EDGE-1e-10:
                raise ValueError(f"blend {i} at {w} fails geometry screen")
        print(f"{a[0]} to {b[0]}: interior edge {min(gaps):.3f}–{max(gaps):.3f} mm")


def measured():
    with (XS / "measured.csv").open() as f:
        points = {float(r["alpha"]): (float(r["cl"]), float(r["cd"]))
                  for r in csv.DictReader(f) if r["set"] == "A1" and r["re"] == "200000"}
    slope = (points[.97][0]-points[-1.09][0])/2.06
    print(f"Verified A1 air Re 200000 near -0.05°: cl={points[-.05][0]} Cd={points[-.05][1]} "
          f"secant={slope:.4f}/deg relative={slope/points[-.05][0]:.4f}/deg")
    with (XS / "contours.csv").open() as f:
        return [(float(r["x"]), float(r["y"])) for r in csv.DictReader(f) if r["contour"] == "A1"]


def point(binary, coords, re, n, cl):
    # XS r8 run_xfoil.py, with prescribed viscous lift for the drag comparison.
    deck = ["PLOP", "G", "", "LOAD s.dat", "PANE", "OPER", f"VISC {re}", "VPAR", f"N {n}",
            "", "ITER 200", "PACC", "", "", f"CL {cl:.7f}", "PACC", "PWRT", "p.txt", "", "QUIT", ""]
    with tempfile.TemporaryDirectory() as work:
        Path(work, "s.dat").write_text("section\n" + "".join(f"{x:.10f} {y:.10f}\n" for x, y in coords))
        try:
            subprocess.run([str(binary)], input="\n".join(deck), text=True, capture_output=True,
                           cwd=work, timeout=4, check=True)
            lines = Path(work, "p.txt").read_text().splitlines()
        except (subprocess.SubprocessError, FileNotFoundError):
            return None
        for line in reversed(lines):
            fields = line.split()
            if len(fields) < 7:
                continue
            try:
                alpha, lift, drag, _, cm = map(float, fields[:5])
            except ValueError:
                continue
            if abs(lift-cl) <= .0002 and abs(alpha) <= 6 and 0 < drag < math.inf and math.isfinite(cm):
                return alpha, drag, cm
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--xfoil", type=Path)
    binary = parser.parse_args().xfoil
    cases = loads()
    shapes = [contour(z) for z in ZONES]
    old, trial, _ = shapes[0]
    blend_screen(shapes)
    scaled = EDGE * ZONES[-1][2] / ZONES[0][2]
    print(f"Shared root gap at tip={scaled:.3f} mm", "REJECT" if scaled < EDGE else "meets floor")
    a1 = measured()
    if not binary:
        print("Product and XFOIL comparisons absent. No ranking.")
        return
    if not binary.is_file() or hashlib.sha256(binary.read_bytes()).hexdigest() != PIN:
        raise SystemExit("Missing or unpinned FR-091 executable")
    failed = False
    for kn in (10, 15):
        re, cl = cases[ZONES[0][0], kn]
        for n in (2, 4):
            rows = [point(binary.resolve(), c, re, n, cl) for c in (old, a1, trial)]
            print(f"root {kn} kn Re={re} Ncrit={n} target={cl:.5f} (alpha,Cd,Cm) catalog,A1,trial:", rows)
            if None in rows or rows[2][1] >= min(rows[0][1], rows[1][1]):
                failed = True
    if failed:
        raise SystemExit("Root pilot blocked: missing, outside bracket or no strict drag gain")
    print("Root pilot only. Product and disagreement tests still required.")


if __name__ == "__main__":
    main()
