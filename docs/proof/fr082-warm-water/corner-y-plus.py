"""Read-only: split the corner region's y+ of a finished structured wing run into cap faces and wing faces (FR-082 option B's open
point). Same file, faces and corner test as docs/proof/fr077-speed-range/y-plus.py. Usage: corner-y-plus.py <case-folder> ... (the folder holding runs/runs/<run id>)"""
import glob
import math
import sys

for run in sys.argv[1:]:
    files = glob.glob(run + "/runs/runs/*/postProcessing/wingYPlus/*/yPlus_wing.raw")
    last = max(files, key=lambda p: float(p.replace("\\", "/").split("/")[-2]))
    with open(last, encoding="ascii") as f:
        faces = [[float(v) for v in x.split()] for x in f if x.strip() and not x.startswith("#")]
    tip = max(r[1] for r in faces)
    le = min((r for r in faces if tip - r[1] < 1e-9), key=lambda r: r[0])
    corner = [r for r in faces if math.dist(r[:3], le[:3]) < 1.5e-3]
    cap = [r[3] for r in corner if tip - r[1] < 1e-9]
    wing = [r[3] for r in corner if tip - r[1] >= 1e-9]
    capall = [r[3] for r in faces if tip - r[1] < 1e-9]
    print(f"{run}: corner faces {len(corner)}; corner on the cap {len(cap)}, max {max(cap):.3f}; corner on the wing {len(wing)}, max {max(wing):.3f}; whole cap max {max(capall):.3f}")
    top = sorted(corner, key=lambda r: -r[3])[:5]
    print("  top corner faces (on cap?, mm from the tip plane, y+): " + ", ".join(f"({tip - r[1] < 1e-9}, {(tip - r[1]) * 1e3:.3f}, {r[3]:.3f})" for r in top))
