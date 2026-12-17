"""Speed over viscosity and the first cell the envelope needs: 8-25 kn, 18-24.5 C, salt and fresh, -4..10 deg."""
import csv
KN = 0.514444
rows = {}
for line in open("D:/Projects/CFD-Workbench/src/CfdWorkbench.Analysis/IttcWater.csv", encoding="utf-8"):
    if line.startswith("#") or not line.strip():
        continue
    t, s, rho, nu, *_ = line.strip().split(",")
    rows[(float(t), float(s) > 0)] = float(nu)

def nu(t, salt):
    lo, hi = int(t), int(t) + (0 if t == int(t) else 1)
    a, b = rows[(lo, salt)], rows[(hi, salt)]
    return a + (b - a) * (t - lo)

LIMIT, FACTOR = 1.29909e7, 1.06
print("speed over viscosity at 25 kn (limit 1.29909e7; 3-6 deg limit 1.22556e7)")
for salt in (True, False):
    for t in (18, 20, 22, 24, 24.5):
        x = 25 * KN / nu(t, salt)
        print(f"  {'salt' if salt else 'fresh'} {t:>4} C: X = {x:.4e}  vs limit {x/LIMIT:.3f}  vs 3-6deg {x/(LIMIT/FACTOR):.3f}")

# p95 model: p95 = p0 * (h/h0) * (X/X0)^0.93 * A(alpha), anchored on R1 (8444f0fa): 1.15 um, X 1.37239e7, 3 deg, p95 0.929
p0, h0, X0 = 0.929, 1.15, 1.37239e7
xw = 25 * KN / nu(24.5, False)
print(f"\nworst point: fresh 24.5 C, 25 kn: X = {xw:.4e}")
for alpha, a in ((3, 1.0), (6, 1.0516), (10, 1.0516 ** (7 / 3))):
    for target in (1.0, 0.95):
        h = h0 * (target / p0) / ((xw / X0) ** 0.93 * a)
        print(f"  {alpha:>2} deg (angle factor {a:.3f}) p95 target {target}: first cell <= {h:.3f} um")
print("\ncells (Inferred, h^-1.45 from 1.4->1.25 um): 1.15 um 6.28 M; 1.00 um", round(6.28 * (1.15 / 1.0) ** 1.45, 2), "M; 0.95 um", round(6.28 * (1.15 / 0.95) ** 1.45, 2), "M")
