#!/usr/bin/env python3
"""Grid uncertainty of the FR-074 study: Celik et al. (2008, J. Fluids Eng. 130 078001) three-grid procedure, with the checks
that decide whether it may be reported at all.

Usage: gci.py <fine-run> <medium-run> <coarse-run>, each a run-structured-case.sh output folder that also holds
<folder>.strip.txt, strip-loads.sh's output for it. h = (1/N)^(1/3) from the cell counts, so the ratios are the measured
global ones, not the nominal refinement factor.

Per quantity it prints one of:
- "quantified": R = e21/e32 in (0, 1), the iterative noise of every level at most 0.1 |e21|, and an uncertainty:
  0.5 <= p < 2.1: Roache's GCI, Fs 1.25; p >= 2.1: p = 2 with Fs 3; p < 0.5: 3 times the spread of the three results.
  The last two rules are this study's own conservative choice: Celik et al. set no cap on p. The formal order is mixed
  (momentum second-order upwind, nuTilda first-order upwind), so p = 2 is an assumption: where it is used, the band at
  p = 1 is printed beside it and is part of the result.
- "not quantified: <reason>": divergent (R >= 1), oscillatory (R < 0), iterative noise, or a level that fails the gate or
  is not Converged. Exit 1 when Cl or Cd is not quantified.
The outer 5 % span band sits on the singular tip edge, so its rows are a diagnostic and never a label.

Iterative noise of a level, from postProcessing/forceCoeffs: the larger of the last window's half-band (max - min over 2)
and the creep still to come, a geometric tail fitted to the last three window means; the window is 200 iterations, as the
stop rule's. The stop rule alone does not bound it: OpenFOAM's average condition compares the current value with the
window mean, so a slow monotone creep passes (FR-074: the first fine run stopped with about 4e-5 of Cl still to come).
"""
import json
import math
import sys
from pathlib import Path

TIP_BAND = "0.95-1.0"
WINDOW = 200
NOISE_SHARE = 0.1


def history(folder):
    dat = next(Path(folder).glob("runs/runs/*/postProcessing/forceCoeffs/0/coefficient.dat"))
    lines = dat.read_text().splitlines()
    names = next(line[1:].split() for line in lines if line.startswith("# Time"))
    rows = [line.split() for line in lines if line and not line.startswith("#")]
    return {n: [float(r[names.index(n)]) for r in rows] for n in ("Cl", "Cd")}


def noise(series):
    """The last window's mean and the iterative uncertainty of it: the larger of its half-band and the creep still to come,
    a geometric tail fitted to the steps between three consecutive window means (rho = d2 / d1); infinite when the means
    do not settle (rho >= 0.9) or the history is shorter than three windows."""
    if len(series) < 3 * WINDOW:
        last = series[-WINDOW:]
        return sum(last) / len(last), math.inf
    m1, m2, m3 = (sum(series[len(series) - k * WINDOW:len(series) - (k - 1) * WINDOW]) / WINDOW for k in (3, 2, 1))
    last = series[-WINDOW:]
    d1, d2 = m2 - m1, m3 - m2
    if d2 == 0:
        tail = 0.0
    elif d1 == 0 or d2 / d1 <= 0:
        tail = abs(d2)
    elif d2 / d1 < 0.9:
        tail = abs(d2) * (d2 / d1) / (1 - d2 / d1)
    else:
        tail = math.inf
    return m3, max((max(last) - min(last)) / 2, tail)


def level(folder):
    run = json.loads((Path(folder) / "run.json").read_text())
    strip = json.loads(Path(str(folder).rstrip("/\\") + ".strip.txt").read_text())
    band = strip["bands"][TIP_BAND]
    hist = history(folder)
    lv = {"cells": run["resources"]["cells"], "label": run["convergedLabel"], "gate": run["meshGate"]["passed"],
          "tip Cl": band["cl"], "tip Cd": band["cd"]}
    for q, key in (("Cl", "clWindowMean"), ("Cd", "cdWindowMean")):
        mean, u = noise(hist[q])
        reported = run["residualSummary"][key]
        if abs(mean - reported) > 1e-9 * max(1.0, abs(reported)):
            raise SystemExit(f"{folder}: {q} window mean {mean} from the history is not the run's {reported}")
        lv[q], lv[q + " noise"] = reported, u
    return lv


def order(e21, e32, r21, r32):
    """Celik's fixed point for the observed order, monotone case (s = +1); None when it does not settle or p <= 0."""
    p = abs(math.log(abs(e32 / e21))) / math.log(r21)
    for _ in range(500):
        if p <= 0:
            return None
        q = math.log((r21 ** p - 1) / (r32 ** p - 1))
        nxt = abs(math.log(abs(e32 / e21)) + q) / math.log(r21)
        if abs(nxt - p) < 1e-10:
            return nxt
        p = nxt
    return None


def uncertainty(f, r21, r32, noises=None):
    """f = (fine, medium, coarse). Returns a dict with 'status' and, when quantified, p, the extrapolated value and U."""
    f1, f2, f3 = f
    e21, e32 = f2 - f1, f3 - f2
    out = {"e21": e21, "e32": e32}
    if e21 == 0 and e32 == 0:
        return out | {"status": "quantified", "p": None, "ext": f1, "u": 0.0, "fs": None, "asym": None}
    if e32 == 0 or e21 / e32 >= 1:
        return out | {"status": "not quantified: divergent"}
    if e21 / e32 < 0:
        return out | {"status": "not quantified: oscillatory", "spread": (max(f) - min(f)) / 2}
    if noises is not None and max(noises) > NOISE_SHARE * abs(e21):
        return out | {"status": f"not quantified: iterative noise {max(noises):.3g} > {NOISE_SHARE} x |e21|"}
    p = order(e21, e32, r21, r32)
    if p is None or p < 0.5:
        return out | {"status": "quantified", "p": p, "ext": None, "u": 3 * (max(f) - min(f)) / abs(f1), "fs": None,
                      "asym": None, "rule": "p < 0.5: 3 x spread"}
    pu, fs = (p, 1.25) if p < 2.1 else (2.0, 3.0)
    gci21 = fs * abs(e21 / f1) / (r21 ** pu - 1)
    gci32 = fs * abs(e32 / f2) / (r32 ** pu - 1)
    return out | {"status": "quantified", "p": p, "ext": (r21 ** pu * f1 - f2) / (r21 ** pu - 1), "u": gci21, "fs": fs,
                  "asym": gci32 / (r21 ** pu * gci21), "rule": f"p {pu:.2f}, Fs {fs}"}


def main(fine, medium, coarse):
    levels = [level(fine), level(medium), level(coarse)]
    h = [(1.0 / lv["cells"]) ** (1 / 3) for lv in levels]
    r21, r32 = h[1] / h[0], h[2] / h[1]
    print(f"cells {[lv['cells'] for lv in levels]}  r21 {r21:.4f}  r32 {r32:.4f} (Celik recommends > 1.3)")
    usable = all(lv["gate"] and lv["label"].startswith("Converged") for lv in levels)
    for name, lv in zip(("fine", "medium", "coarse"), levels):
        print(f"  {name}: gate {lv['gate']}  {lv['label']}  noise Cl {lv['Cl noise']:.3g}  Cd {lv['Cd noise']:.3g}")
    failed = False
    for q in ("Cl", "Cd", "tip Cl", "tip Cd"):
        f = tuple(lv[q] for lv in levels)
        noises = [lv[q + " noise"] for lv in levels] if q in ("Cl", "Cd") else None
        g = uncertainty(f, r21, r32, noises) if usable else {"status": "not quantified: a level fails the gate or is not Converged"}
        diag = "  (diagnostic: singular tip edge, never a label)" if q.startswith("tip") else ""
        print(f"{q:7} fine {f[0]:.6g}  medium {f[1]:.6g}  coarse {f[2]:.6g}  {g['status']}{diag}")
        if g["status"] == "quantified":
            p = f"{g['p']:.2f}" if g["p"] is not None else "-"
            ext = f"{g['ext']:.6g}" if g["ext"] is not None else "-"
            asym = f"{g['asym']:.3f}" if g["asym"] is not None else "-"
            print(f"        observed p {p}  {g.get('rule', '')}  extrapolated {ext}  U fine {100 * g['u']:.3f} %  "
                  f"asymptotic check GCI32/(r^p GCI21) {asym}")
            if g.get("fs") == 3.0:
                print(f"        U fine {100 * 3.0 * abs(g['e21'] / f[0]) / (r21 - 1):.3f} % if first order governs")
        elif q in ("Cl", "Cd"):
            failed = True
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(*sys.argv[1:4]))
