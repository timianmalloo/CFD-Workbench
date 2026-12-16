"""Judge R7's polars by README R7a conditions 1 and 2, with the bounds fixed there before the run (stdlib only).

Run from the repo root: py -3 docs/proof/fr091-section-range/xfoil/judge_r7.py
Condition 1: at every (Re, Ncrit, alpha) where R6 (../xfoil-polars) and R7 (../xfoil-polars-r7) both converged,
|dCL| <= 1e-4, |dCD| <= 1e-5, |dCM| <= 1e-4, |dXtr| <= 1e-3 c on each side.
Condition 2: on every R7 polar, |CL(a) + CL(-a)| <= 1e-4, |CD(a) - CD(-a)| <= 1e-5, |Top_Xtr(a) - Bot_Xtr(-a)| <= 1e-3 c;
at alpha 0, |CL| <= 1e-4, |CM| <= 1e-4, |Top_Xtr - Bot_Xtr| <= 1e-3 c. Pairs with an absent point are listed, not judged.
Exits 1 if either condition has a failure. The polars are printed to 4 or 5 decimals, so a bound equal to one last digit
is met inclusively (a 1e-9 allowance absorbs binary rounding of the printed decimals).
"""

from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent.parent
R6, R7 = ROOT / "xfoil-polars", ROOT / "xfoil-polars-r7"
EPS = 1e-9
COLUMNS = ("CL", "CD", "CDp", "CM", "Top_Xtr", "Bot_Xtr")
PAIRED = {"CL": 1e-4, "CD": 1e-5, "CM": 1e-4, "Top_Xtr": 1e-3, "Bot_Xtr": 1e-3}


def polar(path):
    """XFOIL's PWRT file: one row per converged alpha; a point that did not converge has no row."""
    rows = {}
    for line in path.read_text().splitlines():
        fields = line.split()
        try:
            values = [float(f) for f in fields[:7]]
        except ValueError:
            continue
        if len(values) == 7:
            rows[round(values[0])] = dict(zip(COLUMNS, values[1:]))
    return rows


failures = []
paired = 0
worst = {key: 0.0 for key in PAIRED}
for new_path in sorted(R7.glob("polar-*.txt")):
    old, new = polar(R6 / new_path.name), polar(new_path)
    stem = new_path.stem.removeprefix("polar-")
    for alpha in range(-6, 7):
        if alpha not in old or alpha not in new:
            if (alpha in old) != (alpha in new):
                print(f"PAIR-ABSENT {stem} alpha {alpha}: R6 {'has' if alpha in old else 'lacks'} it, "
                      f"R7 {'has' if alpha in new else 'lacks'} it")
            continue
        paired += 1
        for key, bound in PAIRED.items():
            d = new[alpha][key] - old[alpha][key]
            worst[key] = max(worst[key], abs(d))
            if abs(d) > bound + EPS:
                failures.append(f"C1 {stem} alpha {alpha}: d{key} {d:+.5f} (bound {bound:g})")
    for alpha in range(1, 7):
        if alpha not in new or -alpha not in new:
            print(f"SYM-UNJUDGED {stem} alpha +/-{alpha}: a point is absent")
            continue
        p, m = new[alpha], new[-alpha]
        checks = (("CL(a)+CL(-a)", p["CL"] + m["CL"], 1e-4), ("CD(a)-CD(-a)", p["CD"] - m["CD"], 1e-5),
                  ("Top_Xtr(a)-Bot_Xtr(-a)", p["Top_Xtr"] - m["Bot_Xtr"], 1e-3),
                  ("Bot_Xtr(a)-Top_Xtr(-a)", p["Bot_Xtr"] - m["Top_Xtr"], 1e-3))
        failures += [f"C2 {stem} alpha +/-{alpha}: {name} {d:+.5f} (bound {b:g})" for name, d, b in checks if abs(d) > b + EPS]
    if 0 in new:
        z = new[0]
        checks = (("CL", z["CL"], 1e-4), ("CM", z["CM"], 1e-4), ("Top_Xtr-Bot_Xtr", z["Top_Xtr"] - z["Bot_Xtr"], 1e-3))
        failures += [f"C2 {stem} alpha 0: {name} {d:+.5f} (bound {b:g})" for name, d, b in checks if abs(d) > b + EPS]
    else:
        print(f"SYM-UNJUDGED {stem} alpha 0: absent")

print(f"C1 paired points {paired}; largest |d|: " + ", ".join(f"{k} {v:.5f}" for k, v in worst.items()))
for failure in failures:
    print("FAIL", failure)
print("R7-JUDGE", "fail" if failures else "pass", len(failures))
sys.exit(1 if failures else 0)
