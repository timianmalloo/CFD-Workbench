"""Run XFOIL 6.99 on the contours that the probe wrote (README, section 3). Inside WSL Ubuntu-24.04, from the repo root:

    python3 docs/proof/xs-r7-cambered-sections/run_xfoil.py <grid|wing> <contour folder> <output .tsv> [processes]

XFOIL is the build of docs/proof/fr091-section-range/xfoil/build.sh; another binary is refused. Each point of a "fresh" start
is a process of its own, so no angle can continue from another. A "continued" start walks up in half degrees. One row is one
converged point; a point that did not converge has no row.
"""

from concurrent.futures import ThreadPoolExecutor
import hashlib
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

BINARY_SHA256 = "a8753b948992d46d37cde3afa77a423bf4f7904fe2dea882d522f456e9cf5f7c"
EXECUTABLE = Path.cwd() / ".tmp-cfd" / "xfoil" / "Xfoil" / "bin" / "xfoil"
OWNER = ("cfdw-surf-118", "cfdw-surf-105", "cfdw-tip-ramp-084")
NCRITS = (2, 4, 9)
ALPHAS = range(-2, 11)
HEADER = "set\tsection\tshape\tre\tncrit\tstart\talpha\tcl\tcd\tcm\txtr_upper\txtr_lower"


def deck(contour, reynolds, ncrit, sequence, panels=160, gap=None):
    lines = ["PLOP", "G", ""]
    lines += [contour] if contour.startswith("NACA ") else ["LOAD " + contour]
    if gap:
        lines += ["GDES", f"TGAP {gap} 0.5", "EXEC", ""]
    if panels != 160:
        lines += ["PPAR", f"N {panels}", "", ""]
    else:
        lines += ["PANE"]
    lines += ["OPER", f"VISC {reynolds}", "VPAR", f"N {ncrit}", "", "ITER 200", "PACC", "", "", *sequence, "PACC",
              "PWRT", "p.txt", "", "QUIT", ""]
    return "\n".join(lines)


def solve(job):
    """One process. Returns the converged points as (alpha, cl, cd, cm, xtr upper, xtr lower)."""
    contour, reynolds, ncrit, sequence, options = job
    with tempfile.TemporaryDirectory() as folder:
        name = contour
        if isinstance(contour, Path):
            shutil.copy(contour, Path(folder) / "s.dat")
            name = "s.dat"
        try:
            done = subprocess.run([BINARY], input=deck(name, reynolds, ncrit, sequence, **options), text=True,
                                  capture_output=True, cwd=folder, timeout=120, check=False)
        except subprocess.TimeoutExpired:
            return "timeout"
        polar = Path(folder) / "p.txt"
        if not polar.exists():
            return f"no polar, exit {done.returncode}"
        text = polar.read_text()
        head = re.search(r"Re =\s*([0-9.]+)\s+e\s+(\d+)\s+Ncrit =\s*([0-9.]+)", text)
        if not head or abs(float(head[1]) * 10 ** int(head[2]) / reynolds - 1) > 0.002 or float(head[3]) != ncrit:
            return "the polar names another Re or Ncrit"
        rows = []
        for line in text.splitlines():
            try:
                values = [float(field) for field in line.split()]
            except ValueError:
                continue
            if len(values) >= 7:
                rows.append((values[0], values[1], values[2], values[4], values[5], values[6]))
        return rows


def fresh(tags, contour, reynolds, ncrit, alpha, **options):
    return (*tags, reynolds, ncrit, "fresh"), {alpha}, (contour, reynolds, ncrit, [f"ALFA {alpha}"], options)


def continued(tags, contour, reynolds, ncrit, first, alphas, **options):
    return (*tags, reynolds, ncrit, "continued"), set(alphas), (contour, reynolds, ncrit, [f"ASEQ {first} {max(alphas)} 0.5"], options)


def grid(folder):
    sections = [line.split("\t")[0] for line in (folder / "shapes.tsv").read_text().splitlines()[1:]]
    for ncrit in NCRITS:
        for reynolds in (200000, 1000000):
            for alpha in range(-6, 7):
                yield fresh(("control", "NACA 0012", "built-in"), "NACA 0012", reynolds, ncrit, alpha)
        for section in sections:
            for reynolds in (100000, 200000, 500000, 1000000, 1500000):
                if reynolds == 100000 and section not in OWNER:
                    continue
                for shape in "DF":
                    contour = folder / f"{section}-{shape}.dat"
                    yield continued(("grid", section, shape), contour, reynolds, ncrit, -3, ALPHAS)
                    for alpha in ALPHAS:
                        yield fresh(("grid", section, shape), contour, reynolds, ncrit, alpha)
                contour = folder / f"{section}-F.dat"
                for alpha in ALPHAS:
                    yield fresh(("panels240", section, "F"), contour, reynolds, ncrit, alpha, panels=240)
                    if section in OWNER and reynolds in (500000, 1000000):
                        yield fresh(("gap0.005", section, "F"), contour, reynolds, ncrit, alpha, gap=0.005)


def wing(folder):
    for line in (folder / "strips.tsv").read_text().splitlines()[1:]:
        knots, strip, _, reynolds, alpha = line.split("\t")[:5]
        for shape in "DF":
            contour = folder / f"strip-{strip}-{shape}.dat"
            for ncrit in (2, 4):
                tags = ("wing-" + knots, strip, shape)
                yield fresh(tags, contour, int(reynolds), ncrit, float(alpha))
                yield continued(tags, contour, int(reynolds), ncrit, float(alpha) - 2, {float(alpha)})


def main():
    global BINARY
    mode, folder, out = sys.argv[1], Path(sys.argv[2]).resolve(), Path(sys.argv[3])
    processes = int(sys.argv[4]) if len(sys.argv) > 4 else 6
    found = hashlib.sha256(EXECUTABLE.read_bytes()).hexdigest()
    assert found == BINARY_SHA256, f"XFOIL {found} is not the build of FR-091"
    with tempfile.TemporaryDirectory() as home, ThreadPoolExecutor(processes) as pool:
        BINARY = str(shutil.copy(EXECUTABLE, home))
        jobs = list({"grid": grid, "wing": wing}[mode](folder))
        lines, wanted, got, broken = [HEADER], 0, 0, {}
        for (tags, alphas, _), result in zip(jobs, pool.map(solve, [job[2] for job in jobs])):
            wanted += len(alphas)
            if isinstance(result, str):
                broken[result] = broken.get(result, 0) + 1
                continue
            for alpha in sorted(alphas):
                # XFOIL prints the angle to three decimals.
                near = [row for row in result if abs(row[0] - alpha) < 0.0011]
                if near:
                    got += 1
                    lines.append("\t".join(map(str, (*tags, f"{alpha:g}", *near[-1][1:]))))
    out.write_text("\n".join(lines) + "\n")
    print(f"XFOIL {mode}: {len(jobs)} processes, {got} of {wanted} points converged; processes without a polar: {broken or 'none'}")


main()
