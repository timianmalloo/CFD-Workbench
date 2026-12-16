"""Read the retained December x64 captures in WSL. Never start a solver or rewrite a trial."""
import argparse
import csv
import hashlib
import json
import sys
from pathlib import Path

PROOF = Path(__file__).resolve().parent
sys.path.insert(0, str(PROOF.parents[2]))
from tools.solver_time import machine, metrics, section


def read_log(path, expected):
    data = path.read_bytes()
    metrics.require(hashlib.sha256(data).hexdigest() == expected, f"changed log: {path.parent.name}")
    return data.decode("utf-8")


def read_index(name, fields, expected):
    with (PROOF / name).open(newline="", encoding="utf-8") as stream:
        rows = list(csv.DictReader(stream))
    index = {tuple(row[f] for f in fields): row for row in rows}
    metrics.require(len(rows) == len(index) == expected, f"missing or duplicate record in {name}")
    return index


def replay(root, diagnostics):
    trials = read_index("trials.csv", ("cells", "route", "round"), 90)
    traces = read_index("kernels.csv", ("cells", "route"), 6)
    packet = json.loads((PROOF / "campaign.json").read_bytes())
    metrics.require(packet == json.loads((root / "campaign.json").read_bytes()), "changed campaign")
    for cells in machine.SIZES:
        for route in machine.ROUTES:
            for number in range(6):
                case = root / f"{cells}-{number}-{route}"
                row = trials.pop((str(cells), route, str(number)))
                log = read_log(case / "solve.log", row["solveLogSha256"])
                if route.startswith("su2"):
                    result = metrics.su2_result(case, log, route, cells)
                else:
                    metrics.require_foam_grid((case / "checkMesh.log").read_text(), cells)
                    result = metrics.foam_result(case, log, route)
                for field, column in (("iterations", "iterations"), ("cd", "cdMean"), ("cl", "clMean"),
                                      ("worstTerminalResidual", "worstTerminalResidual")):
                    metrics.require(result[field] == float(row[column]), f"{case.name} changed {field}")
        for route in ("su2-gpu", "foam-gpu"):
            trace = root / f"{cells}-trace-{route}"
            warmup = root / f"{cells}-0-{route}"
            row = traces.pop((str(cells), route))
            report = read_log(trace / "trace.log", row["traceLogSha256"])
            metrics.require(metrics.kernel_count(report, route) == int(row["instances"]), "changed kernel count")
            if route == "su2-gpu":
                metrics.require_su2_grid((trace / "solve.log").read_text(), cells)
                files = [Path("case.su2")]
            else:
                # The old OpenFOAM diagnostic predates its own checkMesh. Compare all five mesh files.
                files = [Path("constant/polyMesh") / f for f in ("faces", "points", "owner", "neighbour", "boundary")]
            for file in files:
                metrics.require((trace / file).read_bytes() == (warmup / file).read_bytes(), "trace mesh mismatch")
        print(f"{cells} cells: 30 solves and two GPU traces verified")
    metrics.require(not trials and not traces, "unverified rows in the published receipt")
    for name in ("su2-sa", "su2-sst-lm"):
        metrics.require_su2_grid((diagnostics / name / "solve.log").read_text(), section.CELLS)
    metrics.require_foam_grid((diagnostics / "foam-sa/checkMesh.log").read_text(), section.CELLS)
    print(f"{section.CELLS} cells: three diagnostic grids verified")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("campaign", type=Path)
    parser.add_argument("diagnostics", type=Path)
    args = parser.parse_args()
    replay(args.campaign, args.diagnostics)
