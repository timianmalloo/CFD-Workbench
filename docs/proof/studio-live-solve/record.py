"""The console runs' records (from the saved project) and, for a co-load window, a run's iterations and whether the residual and
force histories show a disturbance there.
Usage: record.py <project.cfdw.json>                                       every run's record
       record.py <project.cfdw.json> <case-dir> <window start> <window end> the last run's record and the window check
Times are as 2026-12-16T00:08:47 in the solver's local time (log.mpirun's header). The check compares the largest second difference
of each history (log10 for residuals) inside the window with the 25 iterations before it and the 25 after it: a spike or step would
exceed both."""
import json
import re
import sys
from datetime import datetime, timedelta
from pathlib import Path

project = Path(sys.argv[1])
runs = json.loads(project.read_text())["cfd"]["runs"]
for r in runs if len(sys.argv) == 2 else runs[-1:]:
    g, s, res, w = r["meshGate"], r["residualSummary"], r["resources"], r.get("water") or {}
    print("run", r["runId"], "key", r["runKey"][:8], "state", r["events"][-1]["state"], "gate", g["passed"], "p95", g["yPlusP95"],
          "max", g["yPlusMax"], "nonOrtho", g["maxNonOrthogonalityDeg"], "skew", g["maxInternalSkewness"], "failures", g["failures"])
    print("  cells", res["cells"], "ranks", res["ranks"], "wallMs", res["wallMs"], "cl", s["clWindowMean"], "cd", s["cdWindowMean"],
          "drift", s.get("clDriftToCome"), s.get("cdDriftToCome"), "limit", s["ranToIterationLimit"])
    print("  water", w.get("temperatureC"), w.get("salinityGPerKg"), w.get("nu"))
if len(sys.argv) == 2:
    sys.exit(0)
case = Path(sys.argv[2])

log = (case / "log.mpirun").read_text(errors="replace")
m = re.search(r"^Date\s*:\s*(.+)$\s*^Time\s*:\s*(\S+)", log, re.M)
start = datetime.strptime(f"{m.group(1).strip()} {m.group(2)}", "%b %d %Y %H:%M:%S")
print("solver start (log header, machine local time)", start)
rows = re.findall(r"^Time = (\d+)\n(?:.*\n)*?ExecutionTime = [\d.]+ s\s+ClockTime = (\d+) s", log, re.M)
clock = [(int(i), start + timedelta(seconds=int(c))) for i, c in rows]
lo, hi = datetime.fromisoformat(sys.argv[3]), datetime.fromisoformat(sys.argv[4])
inside = [i for i, t in clock if lo <= t <= hi]
print("iterations ending inside the window:", inside[:1], "to", inside[-1:], "count", len(inside))
steps = [(i, (t - p).total_seconds()) for (i, t), (_, p) in zip(clock[1:], clock)]
a, b = max(1, inside[0] - 25), inside[-1] + 25
print("seconds per iteration, from", a, "to", b, ":", [(i, d) for i, d in steps if a <= i <= b])

def series(path, cols):
    lines = path.read_text().splitlines()
    head = next(x[1:].split() for x in lines if x.startswith("# Time"))
    data = [x.split() for x in lines if x.strip() and not x.startswith("#")]
    return {c: {int(float(d[0])): float(d[head.index(c)]) for d in data} for c in cols if c in head}

fc = series(next(case.glob("postProcessing/forceCoeffs/0/coefficient.dat")), ["Cl", "Cd"])
si_path = next(case.glob("postProcessing/solverInfo/0/solverInfo.dat"))
si_head = next(x[1:].split() for x in si_path.read_text().splitlines() if x.startswith("# Time"))
init = [c for c in si_head if c.endswith("_initial")]
si = series(si_path, init)

def jumps(d, name):
    import math
    xs = sorted(k for k in d if a - 1 <= k <= b + 1)
    v = [(math.log10(d[k]) if name.endswith("_initial") else d[k]) for k in xs]
    sd = {xs[j]: abs(v[j + 1] - 2 * v[j] + v[j - 1]) for j in range(1, len(xs) - 1)}
    win = [sd[k] for k in sd if inside[0] <= k <= inside[-1]]
    before = [sd[k] for k in sd if k < inside[0]]
    after = [sd[k] for k in sd if k > inside[-1]]
    print(f"{name:16} largest second difference: 25 before {max(before):.3g}, window {max(win):.3g}, 25 after {max(after):.3g}")

for c, d in {**fc, **si}.items():
    jumps(d, c)
