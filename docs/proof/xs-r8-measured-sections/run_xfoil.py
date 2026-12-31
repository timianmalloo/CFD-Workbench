"""Shown only: XFOIL 6.99 on the two measured contours, added to the estimate file. Inside WSL Ubuntu-24.04, from the repo root:

    python3 docs/proof/xs-r8-measured-sections/run_xfoil.py <xfoil binary> <folder of the probe>

The binary is the build of docs/proof/fr091-section-range/xfoil/build.sh. One process for each point, `PANE` 160, `ITER 200`.
"""

from concurrent.futures import ThreadPoolExecutor
import hashlib
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

BINARY_SHA256 = "a8753b948992d46d37cde3afa77a423bf4f7904fe2dea882d522f456e9cf5f7c"
PRINTED = {("A1", 200000): 199879, ("A1", 300000): 300289}
binary, folder = Path(sys.argv[1]).resolve(), Path(sys.argv[2])
assert hashlib.sha256(binary.read_bytes()).hexdigest() == BINARY_SHA256, "not the XFOIL build of FR-091"


def point(job):
    contour, reynolds, ncrit, alpha = job
    with tempfile.TemporaryDirectory() as work:
        shutil.copy(folder / f"{contour}.dat", Path(work) / "s.dat")
        deck = ["PLOP", "G", "", "LOAD s.dat", "PANE", "OPER", f"VISC {PRINTED.get((contour, reynolds), reynolds)}", "VPAR", f"N {ncrit}", "", "ITER 200",
                "PACC", "", "", f"ALFA {alpha}", "PACC", "PWRT", "p.txt", "", "QUIT", ""]
        try:
            subprocess.run([str(binary)], input="\n".join(deck), text=True, capture_output=True, cwd=work, timeout=120, check=False)
        except subprocess.TimeoutExpired:
            return None
        polar = Path(work) / "p.txt"
        for line in polar.read_text().splitlines()[::-1] if polar.exists() else ():
            fields = line.split()
            if len(fields) >= 7 and fields[0][-1].isdigit() and abs(float(fields[0]) - alpha) < 0.0011:
                return f"{contour},{reynolds},{ncrit},xfoil,{alpha},{fields[1]},{fields[2]}"
    return None


jobs = [(c, re, n, half / 2) for c in ("A1", "A2") for re in (200000, 300000) for n in (7, 9, 11) for half in range(-8, 19)]
with ThreadPoolExecutor(6) as pool:
    rows = [row for row in pool.map(point, jobs) if row]
kept = [line for line in (folder / "estimate.csv").read_text().splitlines() if ",xfoil," not in line]
(folder / "estimate.csv").write_text("\n".join(kept + rows) + "\n")
print(f"XFOIL: {len(rows)} of {len(jobs)} points converged")
