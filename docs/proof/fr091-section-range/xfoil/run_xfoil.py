"""Run the 21 NACA 0012 polars README section 6 item 1 names, with the XFOIL 6.99 that build.sh made.

Inputs are SPIKE-ANA-1's (docs/proof/spike-ana-1/run_xfoil.py): built-in NACA 0012, PANE (160 nodes), Mach 0, ITER 200,
alpha -6 to 6 by 1, with one change (FR-110, README R7, committed before its run): each alpha is solved from a freshly
initialised boundary layer (INIT before every ALFA after the first), not continued from the previous alpha (ASEQ). The
deck R6 used, its decks (run-*.in beside this script) and its polars (../xfoil-polars/) are R6's, from ff9aba5b, and this
script no longer writes them. Run from the repo root, inside WSL Ubuntu-24.04:
    wsl -d Ubuntu-24.04 -- python3 docs/proof/fr091-section-range/xfoil/run_xfoil.py
R7's decks go to r7/run-*.in (committed); its reduced polars (XFOIL's own PWRT file with trailing blanks removed) to
../xfoil-polars-r7/, with iterations.tsv, one row per alpha (README R7 condition 6). The raw logs stay in .tmp-cfd/xfoil
(git-ignored).
"""

import hashlib
from pathlib import Path
import re
import subprocess

HERE = Path(__file__).resolve().parent
WORK = Path.cwd() / ".tmp-cfd" / "xfoil"
EXECUTABLE = WORK / "Xfoil" / "bin" / "xfoil"
DECKS = HERE / "r7"
OUT = HERE.parent / "xfoil-polars-r7"
# R6's binary (README R6). R7 is judged only with the same build: a different hash stops the run before any polar.
BINARY_SHA256 = "a8753b948992d46d37cde3afa77a423bf4f7904fe2dea882d522f456e9cf5f7c"
REYNOLDS = (50000, 70000, 100000, 150000, 1500000, 2000000, 3000000)
# SPIKE-ANA-1's six (docs/proof/spike-ana-1/data), rerun with this deck (Ruling 338 item 8, README R7 conditions 1 and 3).
CHECK_REYNOLDS = (200000, 1000000)
NCRIT = (2, 4, 9)
ALPHAS = range(-6, 7)
RMS_LINE = re.compile(r"^\s*(\d+)\s+rms:\s*(\S+)\s+max:\s*(\S+)\s+(\S)\s+at\s+(\d+)\s+(\d)", re.MULTILINE)
FROZEN_BY = 20

assert EXECUTABLE.is_file(), "Build XFOIL first with xfoil/build.sh"
binary_sha = hashlib.sha256(EXECUTABLE.read_bytes()).hexdigest()
assert binary_sha == BINARY_SHA256, f"XFOIL binary {binary_sha} is not R6's {BINARY_SHA256}"
DECKS.mkdir(exist_ok=True)
OUT.mkdir(exist_ok=True)
iterations = ["polar\talpha\titerations\tconverged\trms_at_20\trms_last\tfrozen_by_20"]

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
        (DECKS / f"run-{stem}.in").write_text(deck)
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
        # One Newton solve per alpha, each opened by "Solving BL system" (xoper.f VISCAL), in deck order.
        solves = completed.stdout.split("Solving BL system")[1:]
        if len(solves) != len(ALPHAS):
            raise RuntimeError(f"{stem}: {len(solves)} Newton solves for {len(ALPHAS)} alphas")
        for alpha, solve in zip(ALPHAS, solves):
            lines = [m.group(0).split(None, 1)[1] for m in RMS_LINE.finditer(solve)]
            converged = "VISCAL:  Convergence failed" not in solve
            at_20 = lines[FROZEN_BY - 1].split()[1] if len(lines) >= FROZEN_BY else ""
            frozen = len(lines) >= FROZEN_BY and all(line == lines[-1] for line in lines[FROZEN_BY - 1:])
            iterations.append(f"{stem}\t{alpha}\t{len(lines)}\t{'yes' if converged else 'no'}\t{at_20}\t"
                              f"{lines[-1].split()[1] if lines else ''}\t{'yes' if frozen else 'no'}")
        unconverged = completed.stdout.count("VISCAL:  Convergence failed")
        print(stem, "exit", completed.returncode, "unconverged_messages", unconverged)

(OUT / "iterations.tsv").write_text("\n".join(iterations) + "\n")
print("xfoil_bin_sha256", binary_sha)
