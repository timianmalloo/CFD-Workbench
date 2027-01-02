"""A shape whose fast drag has no answer is cannot tell: rejudge names it and goes on. An XFOIL point of the whole rule
without a walk down in angle is missing: the finer walk up does not stand in for it.

    py -3.15 docs/proof/section-family-r2/test_rejudge.py
"""
import io
import json
import sys
import tempfile
from contextlib import redirect_stdout
from pathlib import Path

sys.dont_write_bytecode = True
import rule
import search
import xfoil_tier

KEY = (10, 1.0, 2, 0.0)


def without(broken):
    """drag() with both directions asked, when the walk whose command ends with `broken` gives nothing."""
    good = [(0.0, 0.0, .01, -.05, .5, .5), (0.5, 0.4, .01, -.05, .5, .5)]
    xfoil_tier.process = lambda c, re, n, trip, sequence, keep=(): ([] if sequence[0].endswith(broken) else good, {})
    return xfoil_tier.drag(None, 1e6, 2, False, [.2], lambda cl: 0., True)[.2]


def main():
    today, bare = rule.sample(), rule.sample()
    bare["points"][KEY]["fast"] = None
    tmp = Path(tempfile.mkdtemp(prefix="fs-r2-rejudge-"))
    (tmp / "tried-first-rule.jsonl").write_text("".join(
        json.dumps({"zone": zone, "name": "bare" if zone == 0 else "filled", "v": [0.0] * 19}) + "\n" for zone in range(3)), newline="\n")
    search.TRIED, search.s.OUT = tmp / "tried.jsonl", tmp
    search.today_of = lambda zone: today
    search.score = lambda zone, placed, name="x", bonus=None: [bare if zone == 0 else rule.sample()]
    search.shape = lambda zone, v, thick=False: None
    out = io.StringIO()
    with redirect_stdout(out):
        search.rejudge()
    lines = out.getvalue().splitlines()
    zone0, zone1 = (next(t for t in lines if t.startswith(f"zone {z},")) for z in (0, 1))
    named = [t.strip() for t in lines if t.strip().startswith("bare:")]
    fails = 0
    for name, ok in (("names the shape and the point", named == [f"bare: cannot tell, 1 fast cd missing, first {KEY}"]),
                     ("counted as cannot tell only", "in both rules 0, in neither 0" in zone0 and "cannot tell 1" in zone0),
                     ("not a gain", zone0.endswith("none")),
                     ("a complete shape is still scored", "in both rules 1" in zone1 and "cannot tell 0" in zone1),
                     ("no walk down: the point is missing", without("-0.25") is None),
                     ("no first walk up: the finer one stands for it", without(" 0.25") is not None)):
        fails += not ok
        print("PASS" if ok else "FAIL", name)
    print(fails, "failed")
    raise SystemExit(bool(fails))


if __name__ == "__main__":
    main()
