"""Read solver-owned histories. A clean exit or requested device alone never qualifies a run."""
import csv
import math
import re
from statistics import fmean

from .cases import LIMIT


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def require_su2_grid(log, cells):
    # These single-zone cases have only quads. Both SU2 counts must appear exactly once.
    reports = [line.strip() for line in log.splitlines()
               if line.rstrip().endswith((" volume elements.", " quadrilaterals."))]
    require(reports == [f"{cells} volume elements.", f"{cells} quadrilaterals."], "wrong SU2 grid")


def require_foam_grid(log, cells):
    counts = [line.split() for line in log.splitlines() if line.lstrip().startswith("cells:")]
    require(counts == [["cells:", str(cells)]], "wrong OpenFOAM grid")


def assess(rows, route):
    require(len(rows) >= 30, "short force history")
    for i, (step, cd, cl, residuals) in enumerate(rows, 1):
        require(step == i, "nonconsecutive history")
        require(len(residuals) == 3 and all(map(math.isfinite, (cd, cl, *residuals)))
                and min(residuals) >= 0, "invalid residual or coefficient")
    worst = max(max(row[3]) for row in rows[-2:])
    limit = 1e-8 if route.startswith("su2") else 1e-6
    require(worst <= limit, "terminal residuals")
    drag = [r[1] for r in rows[-30:]]
    lift = [r[2] for r in rows[-30:]]
    cd, cl = fmean(drag), fmean(lift)
    require(cd > 0 and abs(cl) <= 1e-3, "force symmetry or sign")
    cd_band, cl_band = (max(drag) - min(drag)) / 2, (max(lift) - min(lift)) / 2
    require(cd_band <= cd * .001 and cl_band <= .001, "unstable force window")
    return dict(cd=cd, cl=cl, iterations=len(rows), cdHalfRange=cd_band, clHalfRange=cl_band,
                worstTerminalResidual=worst)


def agrees(route, result, native):
    if native is None or native["cd"] <= 0:
        return False
    tolerance = .05 if route.startswith("su2") else .001
    return (abs(result["cd"] - native["cd"]) <= tolerance * native["cd"] and
            abs(result["cl"] - native["cl"]) <= .001)


def kernel_count(report, route):
    """Only count device matrix work in this fresh trace, never the profiler's own API calls."""
    start = report.find("Time (%),Total Time (ns),Instances,")
    require(start >= 0, "missing CUDA kernel summary")
    # Observed in Nsight Systems 2025.6.3, SU2 8.6.0 and CUDA 13.2 cuSPARSE.
    target = {"su2-gpu": "blockldu_spmv_kernel", "foam-gpu": "cusparse::csrmv_v3_kernel"}[route]
    count = 0
    for row in csv.DictReader(report[start:].splitlines()):
        name = (row.get("Name") or "").lower()
        if target in name:
            require(int(row["Total Time (ns)"]) > 0 and int(row["Instances"]) > 0, "empty kernel")
            count += int(row["Instances"])
    require(count > 0, "no matching CUDA matrix kernels")
    return count


def data_table(path):
    lines = path.read_text().splitlines()
    columns = next((s.split()[1:] for s in lines if s.startswith("# Time ")), [])
    require(columns and len(set(columns)) == len(columns), "invalid table header")
    return [dict(zip(columns, line.split(), strict=True))
            for line in lines if line.strip() and not line.startswith("#")]


def petsc_percent(log, route):
    """PETSc 3.26 -log_view emits GPU %F even without GPU event timing."""
    require("GPU %F: percent flops on GPU in this event" in log, "missing GPU work column")
    rows = [line.split() for line in log.splitlines() if re.match(r"^(MatMult|KSPSolve)\s+", line)]
    require({row[0] for row in rows} == {"MatMult", "KSPSolve"}, "missing PETSc event")
    expected = 100 if route == "foam-gpu" else 0
    for row in rows:
        require(len(row) == 27 and int(row[1]) > 0 and int(row[-1]) == expected, "wrong PETSc device work")
    return expected


def foam_result(root, log, route):
    convergence = re.findall(r"SIMPLE solution converged in (\d+) iterations", log)
    require(len(convergence) == 1 and log.rstrip().find("\nEnd") != -1, "no SIMPLE convergence")
    require("allowSystemOperations : Disallowing" in log and "OPENFOAM=2512" in log,
            "OpenFOAM control or build")
    require("PETSC ERROR" not in log and "FOAM FATAL" not in log and "DIVERGED" not in log,
            "solver error")
    base = root / "postProcessing"
    coeff = data_table(base / "coefficients/0/coefficient.dat")
    residuals = data_table(base / "residuals/0/solverInfo.dat")
    require(len(coeff) == len(residuals) == int(convergence[0]) < LIMIT, "stale or capped history")
    native = route == "foam-cpu"
    rows = []
    for forces, info in zip(coeff, residuals, strict=True):
        require(forces["Time"] == info["Time"], "unaligned residuals")
        require(info["p_solver"] == ("GAMG" if native else "PETSc-cg")
                and info["U_solver"] == "smoothSolver", "wrong pressure or velocity solver")
        # v2512 fvMatrixSolve.C:234 and SolverPerformance.C:131-133 copy the component
        # residuals and counts but not the vector convergence flag. Check each equation directly.
        initial = []
        for field, relative in (("Ux", .1), ("Uy", .1), ("p", .05)):
            first, last = float(info[field + "_initial"]), float(info[field + "_final"])
            count = int(info[field + "_iters"])
            require(0 <= count < (5000 if field == "p" and not native else 1000)
                    and 0 <= last <= max(1e-14, relative * first) * (1 + 1e-9),
                    "failed linear solve " + field)
            initial.append(first)
        require(info["p_converged"] == "true", "pressure not converged")
        rows.append((int(forces["Time"]), float(forces["Cd"]), float(forces["Cl"]), initial))
    return assess(rows, route)


def su2_result(root, log, route, cells):
    require("Exit Success (SU2_CFD)" in log and "All convergence criteria satisfied." in log
            and "before convergence" not in log, "no SU2 convergence")
    require_su2_grid(log, cells)
    require(("GPU ILU scheduling" in log) == (route == "su2-gpu"), "wrong SU2 device")
    iterations = re.findall(r"^\|\s*(\d+)\s*\|\s*[-+.\d]", log, re.M)
    rows = []
    with (root / "history.csv").open(newline="") as stream:
        data = csv.DictReader(stream, skipinitialspace=True)
        columns = [x.strip() for x in data.fieldnames or []]
        require(columns and len(set(columns)) == len(columns), "invalid SU2 header")
        data.fieldnames = columns
        for row in data:
            require(0 < int(row["LinSolIter"]) < 100 and math.isfinite(float(row["LinSolRes"]))
                    and float(row["LinSolRes"]) <= -5.99999, "failed SU2 linear solve")
            powers = [float(row[f"rms[{f}]"]) for f in ("P", "U", "V")]
            require(all(math.isfinite(x) and x <= 100 for x in powers), "invalid log residual")
            rows.append((int(row["Inner_Iter"]) + 1, float(row["CD"]), float(row["CL"]),
                         [10 ** x for x in powers]))
    require(iterations and len(rows) == int(iterations[-1]) + 1 < LIMIT, "stale or capped history")
    return assess(rows, route)
