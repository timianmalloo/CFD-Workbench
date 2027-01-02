"""Makes the small tables of this folder from the solved case, which stays out of git: forces.tsv, residuals.tsv, sha256.txt.

  py -3.15 thin.py <case folder>
"""
import hashlib
import re
import sys
from pathlib import Path

case, here = Path(sys.argv[1]), Path(__file__).parent
log = (case / "log.simpleFoam").read_text(encoding="utf-8", errors="replace").splitlines()


def kept(t: int, last: int) -> bool:
    return t in (1, 2, 5, 10, 20, 50, last) or t % 100 == 0 or (t > last - 60 and t % 10 == 0)


def write(name: str, lines: list[str]) -> None:
    (here / name).write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")


rows = [r.split() for r in (case / "postProcessing/forceCoeffs/0/coefficient.dat").read_text().splitlines()]
names = next(r[1:] for r in rows if "Cl" in r)
# The solver writes its last iteration twice; one row is kept.
values = list({r[0]: dict(zip(names, map(float, r), strict=True)) for r in rows if not r[0].startswith("#")}.values())
last = int(values[-1]["Time"])
write("forces.tsv", ["iteration\tCl\tCd\tCmPitch"] + [f"{int(v['Time'])}\t{v['Cl']:.6f}\t{v['Cd']:.7f}\t{v['CmPitch']:.6f}" for v in values if kept(int(v["Time"]), last)])

fields = ("Ux", "Uy", "Uz", "p", "nuTilda")
first: dict[tuple[int, str], str] = {}
clock: dict[int, tuple[str, str]] = {}
t = 0
for line in log:
    if line.startswith("Time = "):
        t = int(float(line.split("=")[1].split()[0]))
    elif m := re.search(r"Solving for (\w+), Initial residual = ([^,]+),", line):
        first.setdefault((t, m[1]), m[2])
    elif m := re.match(r"ExecutionTime = ([\d.]+) s  ClockTime = (\d+) s", line):
        clock[t] = (m[1], m[2])
write("residuals.tsv", ["iteration\t" + "\t".join(fields) + "\tprocess_s\tclock_s"]
      + ["\t".join([str(i), *(f"{float(first[i, f]):.2e}" for f in fields), *clock[i]]) for i in sorted(clock) if kept(i, last)])

small = [*case.glob("0/*"), *case.glob("constant/*Properties"), *case.glob("system/*"), *(case / n for n in ("mesh-record.json", "checkMesh.log", "mesher.txt", "log.simpleFoam", "wing.foil"))]
large = [*(case / "constant/polyMesh").iterdir(), *(case / "constant/triSurface").iterdir(), *case.glob(f"postProcessing/*/{last}/*.raw"), *case.glob("postProcessing/*/0/*.dat")]
write("sha256.txt", [f"{hashlib.sha256(f.read_bytes()).hexdigest()}  {f.relative_to(case).as_posix()}" for f in sorted(small + large) if f.is_file()])
