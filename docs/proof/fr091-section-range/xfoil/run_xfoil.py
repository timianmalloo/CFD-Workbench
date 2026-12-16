"""Run the 21 NACA 0012 polars README section 6 item 1 names, with the XFOIL 6.99 that build.sh made.

Inputs are SPIKE-ANA-1's (docs/proof/spike-ana-1/run_xfoil.py): built-in NACA 0012, PANE (160 nodes), Mach 0, ITER 200,
alpha -6 to 6 by 1, with one change (FR-110, README R7, committed before its run): each alpha is solved from a freshly
initialised boundary layer (INIT before every ALFA after the first), not continued from the previous alpha (ASEQ). The
deck R6 used is at ff9aba5b. Run from the repo root, inside WSL Ubuntu-24.04:
    wsl -d Ubuntu-24.04 -- python3 docs/proof/fr091-section-range/xfoil/run_xfoil.py
Each run's input deck is written beside this script (run-*.in, committed); the reduced polar (XFOIL's own PWRT file with
trailing blanks removed) goes to ../xfoil-polars/. The raw logs stay in .tmp-cfd/xfoil (git-ignored).
"""

import hashlib
from pathlib import Path
import subprocess

HERE = Path(__file__).resolve().parent
WORK = Path.cwd() / ".tmp-cfd" / "xfoil"
EXECUTABLE = WORK / "Xfoil" / "bin" / "xfoil"
OUT = HERE.parent / "xfoil-polars"
REYNOLDS = (50000, 70000, 100000, 150000, 1500000, 2000000, 3000000)
# A toolchain check, not a reference: SPIKE-ANA-1 built the same XFOIL with another compiler on another computer; this
# build must reproduce its six polars (docs/proof/spike-ana-1/data) before its 21 new ones are used.
CHECK_REYNOLDS = (200000, 1000000)
NCRIT = (2, 4, 9)
ALPHAS = range(-6, 7)

assert EXECUTABLE.is_file(), "Build XFOIL first with xfoil/build.sh"
OUT.mkdir(exist_ok=True)

for reynolds in REYNOLDS + CHECK_REYNOLDS:
    for ncrit in NCRIT:
        stem = f"re{reynolds}-n{ncrit}"
        polar = WORK / f"polar-{stem}.txt"
        polar.unlink(missing_ok=True)
        # The first alpha starts from a fresh boundary layer already (VISC leaves none); INIT toggles XFOIL's
        # "BLs initialised" flag off again before every later alpha (xoper.f:394), so no alpha continues from another.
        sequence = [f"ALFA {ALPHAS[0]}"] + [command for alpha in ALPHAS[1:] for command in ("INIT", f"ALFA {alpha}")]
        commands = [
            "PLOP", "G", "", "NACA 0012", "PANE", "OPER",
            f"VISC {reynolds}", "VPAR", f"N {ncrit}", "",
            "ITER 200", "PACC", "", "", *sequence, "PACC",
            "PWRT", polar.name, "", "QUIT", "",
        ]
        deck = "\n".join(commands)
        (HERE / f"run-{stem}.in").write_text(deck)
        completed = subprocess.run(
            [str(EXECUTABLE)], input=deck, text=True, capture_output=True,
            cwd=WORK, timeout=300, check=False,
        )
        (WORK / f"run-{stem}.log").write_text(completed.stdout + completed.stderr)
        if completed.returncode or not polar.exists():
            raise RuntimeError(f"XFOIL failed for {stem}; read {WORK / f'run-{stem}.log'}")
        # The deck must have done what it says: one boundary-layer initialisation per alpha, and no INIT that toggled the
        # flag the wrong way ("assumed to be initialized" would mean an alpha ran on a stale or empty boundary layer).
        initialised = completed.stdout.count("Initializing BL")
        if initialised != len(ALPHAS) or "BLs are assumed to be initialized" in completed.stdout:
            raise RuntimeError(f"{stem}: {initialised} boundary-layer initialisations for {len(ALPHAS)} alphas")
        (OUT / polar.name).write_text("\n".join(line.rstrip() for line in polar.read_text().splitlines()) + "\n")
        unconverged = completed.stdout.count("VISCAL:  Convergence failed")
        print(stem, "exit", completed.returncode, "unconverged_messages", unconverged)

print("xfoil_bin_sha256", hashlib.sha256(EXECUTABLE.read_bytes()).hexdigest())
