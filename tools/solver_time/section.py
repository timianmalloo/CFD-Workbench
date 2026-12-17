"""Non-ranking NACA 0012 L6 diagnostic. Reuses the archived meshes, never production run records."""
import argparse
import csv
import hashlib
import json
import math
import os
import signal
import sys
import time
from pathlib import Path
from statistics import fmean

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

from . import campaign, cases, machine, metrics, runner

SOURCE = Path(__file__).resolve().parents[2] / "docs/proof/win-naca"
STEPS = 200
CELLS = 14336
MANIFEST = "0aacab97b92972e4f1d10a8fded1df043cabb93d54715f4832c71e85e40c23e4"
SU2_MESH = "a4709ce352e5aff94395e28f62b1c91fdad957d2330fd8166cf23b0d655ba827"
GEOMETRY = {
    "constant/polyMesh/faces": "33bbb418a46677404ff2cd94184f7cd6405d4ac8640fa0e49afa039ee66b3b79",
    "constant/polyMesh/neighbour": "f28e6ea677e4b66e1979cbb03fd998a89af8ef2b2c73603ff90842b379c5709f",
    "constant/polyMesh/owner": "604c4bcb1fa24bc02bc6b7bf1cfa94220be875745d330c09d267ba06244514f7",
    "constant/polyMesh/points": "0b72ca5e41a218a5287e99d7e01fe880d7bf094c92e83f22a3380b2a036f4965",
}


def verified(path, digest):
    data = path.read_bytes().replace(b"\r\n", b"\n")
    metrics.require(hashlib.sha256(data).hexdigest() == digest, "L6 source hash mismatch")
    return data


def openfoam_case(root):
    cases.product_home(root)
    inputs = SOURCE / "l6-inputs"
    manifest = json.loads(verified(inputs / "cfdw-manifest.json", MANIFEST))
    for name, digest in (manifest | GEOMETRY).items():
        data = verified(inputs / name, digest)
        if name == "system/controlDict":
            data = data.replace(b"40000;", f"{STEPS};".encode())
        target = root / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)


def su2_config(transition):
    # Unit density, speed, span and chord. Same Re, incidence and force reference as the archived L6 case.
    models = """KIND_TURB_MODEL= SST
KIND_TRANS_MODEL= LM
LM_OPTIONS= MENTER_LANGTRY
FREESTREAM_TURBULENCEINTENSITY= 0.005
FREESTREAM_TURB2LAMVISCRATIO= 10.0""" if transition else """KIND_TURB_MODEL= SA
SA_OPTIONS= NONE
FREESTREAM_NU_FACTOR= 3.0"""
    return f"""SOLVER= INC_RANS
MATH_PROBLEM= DIRECT
{models}
RESTART_SOL= NO
INC_DENSITY_MODEL= CONSTANT
INC_DENSITY_INIT= 1
INC_VELOCITY_INIT= (0.984807753012, 0.173648177667, 0.0)
VISCOSITY_MODEL= CONSTANT_VISCOSITY
MU_CONSTANT= 1.66666666667e-07
REF_ORIGIN_MOMENT_X= 0.25
REF_ORIGIN_MOMENT_Y= 0.0
REF_ORIGIN_MOMENT_Z= 0.0
REF_LENGTH= 1.0
REF_AREA= 1.0
MARKER_HEATFLUX= (airfoil,0.0)
MARKER_FAR= (farfield)
MARKER_PLOTTING= (airfoil)
MARKER_MONITORING= (airfoil)
NUM_METHOD_GRAD= WEIGHTED_LEAST_SQUARES
CFL_NUMBER= 10.0
CFL_ADAPT= NO
ITER= {STEPS}
CONV_STARTITER= {STEPS}
LINEAR_SOLVER= FGMRES
LINEAR_SOLVER_PREC= ILU
LINEAR_SOLVER_ITER= 30
CONV_NUM_METHOD_FLOW= FDS
MUSCL_FLOW= YES
TIME_DISCRE_FLOW= EULER_IMPLICIT
CONV_NUM_METHOD_TURB= SCALAR_UPWIND
MUSCL_TURB= NO
TIME_DISCRE_TURB= EULER_IMPLICIT
MESH_FILENAME= section.su2
MESH_FORMAT= SU2
TABULAR_FORMAT= CSV
CONV_FILENAME= history
HISTORY_OUTPUT= (ITER, RMS_RES, AERO_COEFF, LINSOL)
VOLUME_OUTPUT= (COORDINATES, SOLUTION, PRIMITIVE)
WRT_RESTART_COMPACT= NO
SURFACE_FILENAME= surface
OUTPUT_WRT_FREQ= {STEPS}
OUTPUT_FILES= (SURFACE_CSV, RESTART)
"""


def window(values):
    metrics.require(len(values) >= 30 and all(map(math.isfinite, values)), "invalid section window")
    last = values[-30:]
    return {"mean": fmean(last), "halfRange": (max(last) - min(last)) / 2}


def read_csv(path):
    with path.open(newline="") as file:
        reader = csv.DictReader(file, skipinitialspace=True)
        reader.fieldnames = [field.strip() for field in reader.fieldnames]
        return list(reader)


def observe(root, name):
    root.mkdir(mode=0o700)
    start = time.perf_counter()
    usage = {}
    foam = name == "foam-sa"
    transition = name == "su2-sst-lm"
    env = runner.environment(root, "foam-cpu" if foam else "su2-cpu")
    if foam:
        openfoam_case(root)
        mesh_log = runner.execute(runner.foam_command(root, "checkMesh"), root, env, "checkMesh")
        metrics.require("allowSystemOperations : Disallowing" in mesh_log, "checkMesh policy mismatch")
        metrics.require_foam_grid(mesh_log, CELLS)
        # This exact historical high-aspect-ratio mesh is diagnostic only, even on exit 0.
        metrics.require("Failed 1 mesh checks" in mesh_log and "aspect ratio" in mesh_log.lower(),
                        "unexpected mesh condition")
        command = runner.foam_command(root, "simpleFoam")
    else:
        (root / "home").mkdir()
        (root / "section.su2").write_bytes(verified(SOURCE / "su2-inputs/tmr-familyII-L6.su2", SU2_MESH))
        cases.write(root / "section.cfg", su2_config(transition))
        command = [str(machine.SU2), "section.cfg"]
    log = runner.execute(command, root, env, "solve", 1200, usage)
    if foam:
        metrics.require("allowSystemOperations : Disallowing" in log and log.rstrip().endswith("End"),
                        "bad solver or execution policy")
        post = root / "postProcessing"
        forces = metrics.data_table(post / "forceCoeffs1/0/coefficient.dat")
        res = metrics.data_table(post / "solverInfo1/0/solverInfo.dat")
        ys = metrics.data_table(post / "yPlus1/0/yPlus.dat")[-1]
        metrics.require(len(res) == STEPS and int(ys["Time"]) == STEPS, "incomplete solver information")
        yplus = [float(ys[k]) for k in ("min", "average", "max")]
        keys = ("Ux_initial", "Uy_initial", "p_initial", "nuTilda_initial")
        metrics.require(all(int(r["Time"]) == i for i, r in enumerate(forces, 1)), "shifted forces")
        cl, cd = "Cl", "Cd"
    else:
        metrics.require("Exit Success (SU2_CFD)" in log, "unexpected SU2 result")
        metrics.require_su2_grid(log, CELLS)
        res = forces = read_csv(root / "history.csv")
        metrics.require(all(int(r["Inner_Iter"]) == i for i, r in enumerate(res)), "shifted history")
        if transition:
            metrics.require("Langtry" in log and "SST" in log, "transition activation missing")
        keys = ["rms[P]", "rms[U]", "rms[V]"]
        keys += ["rms[k]", "rms[w]", "rms[LM_1]", "rms[LM_2]"] if transition else ["rms[nu]"]
        surface = read_csv(root / "surface.csv")
        walls = [float(r["Y_Plus"]) for r in surface]
        metrics.require(len(walls) >= 128 and all(math.isfinite(v) and v >= 0 for v in walls),
                        "invalid wall values")
        yplus = [min(walls), fmean(walls), max(walls)]
        cl, cd = "CL", "CD"
    metrics.require(len(forces) == STEPS and all(math.isfinite(x) for x in yplus), "incomplete diagnostic")
    residuals = {key: window([float(r[key]) for r in res]) for key in keys}
    return dict(route=name, status="diagnostic-only", iterations=STEPS, window=30,
                cl=window([float(row[cl]) for row in forces]), cd=window([float(row[cd]) for row in forces]),
                residuals=residuals, yPlusMinMeanMax=yplus, wallSeconds=time.perf_counter() - start, **usage)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    parser.add_argument("--lease-dir", type=Path, default=Path(os.getenv("CFDW_LEASE_DIR", ".tmp-cfd")))
    args = parser.parse_args()
    root = args.out
    if os.environ.get("WSL_DISTRO_NAME") not in machine.DISTROS or not root.is_absolute():
        parser.error("Use the dedicated solver guest and a fresh absolute Linux directory")
    if not all(c.isalnum() or c in "/-._" for c in str(root)) or str(root.resolve()).startswith("/mnt/"):
        parser.error("Use a simple path on Linux storage")

    def stop(_sig, _frame):
        raise KeyboardInterrupt

    signal.signal(signal.SIGTERM, stop)
    sighup = getattr(signal, "SIGHUP", None)
    if sighup is not None:
        signal.signal(sighup, stop)
    with runner.lease(args.lease_dir):
        root.mkdir(mode=0o700, parents=True)
        campaign.publish(root / "machine.json", machine.probe())
        for name in ("foam-sa", "su2-sa", "su2-sst-lm"):
            if runner.active_solvers():
                raise RuntimeError("Guest already in use")
            try:
                result = observe(root / name, name)
            finally:
                if runner.active_solvers():
                    raise RuntimeError("Check active solver after diagnostic")
            campaign.publish(root / (name + ".json"), result)
            print(json.dumps(result), flush=True)


if __name__ == "__main__":
    main()
