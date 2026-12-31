"""Exercise the comparison without XFOIL. All polars here are planted, never evidence."""
import sys
sys.dont_write_bytecode = True

from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import compare as c


def check(condition):
    if not condition:
        raise ValueError("FS r1b planted case failed")


def fixture(cmd, *, cwd, input, **kwargs):
    check("XTR 0.05 0.05" in input and "CL -0.1000000" in input)
    Path(cwd, "p.txt").write_text("Re = 0.103 e 6 Ncrit = 2.000\n"
                                  "-3.0 -0.100 0.0090 0.0003 -0.06 0.05 0.05\n")
    Path(cwd, "bl.txt").write_text("# s x y ue dstar theta Cf\n0 1 0 1 .01 .01 -.01\n")
    Path(cwd, "cp.txt").write_text("# x Cp\n.1 -1.5\n")


def test():
    c.controls()
    with TemporaryDirectory() as tmp:
        path = Path(tmp, "s.dat")
        path.write_text("fixture")
        p = dict(Kind="drop", Kn=20, Target=-.1, N=2, Re=102612)
        with patch.object(c.subprocess, "run", fixture), patch.object(c.xf, "BINARY", "", create=True):
            row = c.fresh((path, p, True))
            check(row["boundaryLayer"][0][-1] == -.01 and row["pressure"] == [[.1, -1.5]])
            check("error" in c.fresh((path, dict(p, Re=200000), True)))

    def planted(name, cd):
        points = c.paired_points({10: 590018, 15: 885027, 20: 1180036},
                                 {(0,k,b): .5 for k in c.WEIGHTS for b in (0,30)}, 0)
        for point in points:
            point.update(product=dict(p=dict(cd=cd, cl=.5, analysisConfidence=.95), alpha=7, matched=True),
                         natural=dict(cd=cd, alpha=7), trip=dict(cd=cd))
        return dict(Name=name, Points=points)

    def solve(job):
        return [(a, .5, .01, -.05, .1, .1) for a in c.judge.ALPHAS]

    stock = planted("0-stock", .01)
    trial = planted("0-trial", .0093)
    with c.ThreadPoolExecutor(1) as pool, patch.object(c.xf, "solve", solve):
        for j in (stock, trial):
            c.cross_check(j, dict(D="drawn", F="fitted"), pool)
        check(stock["held"] == [(-4, 10)] and trial["held"] == [])
    check(not c.summary(stock, trial)["held20"])
    trial["held"] = stock["held"]
    result = c.summary(stock, trial)
    check(result["held20"] and abs(result["worstWeightedRatio"]-.93) < 1e-12)
    check(result["drag"].startswith("survives"))
    pair = next(iter(c.pairs(trial).values()))
    pair["natural"]["cd"] = .008
    check(c.summary(stock, trial)["drag"] == "undecided across methods")
    pair["natural"]["cd"] = .0093
    pair["trip"]["cd"] = .0101
    check(c.summary(stock, trial)["drag"] == "mixed")
    del pair["trip"]["cd"]
    check(c.summary(stock, trial)["drag"] == "missing")
    check(c.summary(stock, planted("0-null", .01))["control"] == "null holds")
    check(c.summary(stock, planted("0-half", .0098))["drag"] == "TIE")
    check(c.summary(stock, planted("2-trial", .009))["drag"] == "tip drag not judged")
    print("PASS planted polar, trip, drop, XS anchors, null, gain, tie, missing row and tip")


if __name__ == "__main__":
    test()
