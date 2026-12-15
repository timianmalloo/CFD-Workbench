#!/usr/bin/env python3
"""Samples a solved wing case's velocity U on two regular boxes near the wing, for the Studio's streamlines and tip-vortex core.

The Studio does not read the solver's 3D mesh. It reads a reduced field: U at the points of two uniform boxes, interpolated by
OpenFOAM itself (cellPoint), and it traces the streamlines and finds the Q core in that field (FlowArtifactExtractor, Ruling 333 D5).
The two boxes are set from the wing's own wall sample (postProcessing/wingSurface/<time>/*.raw), so no geometry is assumed:

  near  covers the wing and its wake for the streamlines: from half a root chord ahead of the wing to two half spans behind it,
        from the symmetry plane to 1.25 half spans, and two root chords high; spacing root chord / 16.
  tip   covers the tip vortex: from a quarter tip chord ahead of the tip's trailing edge to three tip chords behind it, from one tip
        chord inboard of the tip to half a tip chord outboard, one tip chord high; spacing tip chord / 40.

Each box is capped at MAX_POINTS points (the spacing grows if needed). Points inside the wing are not in the mesh, so OpenFOAM leaves
them out; the reader treats them as solid. The output is postProcessing/flowField/<time>/near_U.xy and tip_U.xy (raw: x y z Ux Uy Uz).

usage (inside the OpenFOAM distro):  flow-field-sample.py <case-dir> <time> [--write-only]
  --write-only  writes system/flowFieldSample and stops; otherwise it also runs postProcess on that one time.
"""
import glob
import os
import subprocess
import sys

MAX_POINTS = 400_000
OPENFOAM = "/usr/bin/openfoam2512"


def wing_points(case, time):
    files = sorted(glob.glob(os.path.join(case, "postProcessing", "wingSurface", time, "*.raw")))
    if not files:
        raise SystemExit("flow-field-sample: no wing surface sample at time " + time)
    points = []
    with open(files[0]) as f:
        for line in f:
            if line.startswith("#") or not line.strip():
                continue
            x, y, z = (float(v) for v in line.split()[:3])
            points.append((x, y, z))
    if not points:
        raise SystemExit("flow-field-sample: the wing surface sample has no rows")
    return points


def box(origin, span, spacing):
    """pointsDensity for arraySet: n points per axis, spaced span / (n + 1); the spacing grows until the box fits MAX_POINTS."""
    while True:
        n = [max(2, int(round(s / spacing)) - 1) for s in span]
        if n[0] * n[1] * n[2] <= MAX_POINTS:
            return origin, span, n
        spacing *= 1.1


def boxes(points):
    xs = [p[0] for p in points]
    ys = [abs(p[1]) for p in points]
    zs = [p[2] for p in points]
    s = max(ys)
    root = [p[0] for p in points if abs(p[1]) <= 0.05 * s]
    tip = [p[0] for p in points if abs(p[1]) >= 0.95 * s]
    c_root = max(root) - min(root)
    c_tip = max(tip) - min(tip)
    z_mid = sum(zs) / len(zs)
    x_min, x_max = min(xs), max(xs)
    near = box((x_min - 0.5 * c_root, 0.0, z_mid - 0.75 * c_root),
               (x_max - x_min + 0.5 * c_root + 2.0 * s, 1.25 * s, 2.0 * c_root), c_root / 16)
    tip_te = max(tip)
    tip_box = box((tip_te - 0.25 * c_tip, s - c_tip, z_mid - 0.4 * c_tip), (3.25 * c_tip, 1.5 * c_tip, c_tip), c_tip / 40)
    return {"near": near, "tip": tip_box}


def vec(v, fmt="%.9g"):
    return "(" + " ".join(fmt % x for x in v) + ")"


def dictionary(sets):
    body = []
    for name, (origin, span, n) in sets.items():
        body.append(
            "            %s\n            {\n                type array;\n                axis xyz;\n                pointsDensity (%d %d %d);\n"
            "                spanBox %s;\n                origin %s;\n                rotation { type axes; e1 (1 0 0); e2 (0 1 0); }\n"
            "            }\n" % (name, n[0], n[1], n[2], vec(span), vec(origin)))
    return (
        "FoamFile\n{\n    version 2.0;\n    format ascii;\n    class dictionary;\n    object flowFieldSample;\n}\n\n"
        "functions\n{\n    flowField\n    {\n        type sets;\n        libs (sampling);\n        writeControl writeTime;\n"
        "        setFormat raw;\n        interpolationScheme cellPoint;\n        fields (U);\n        sets\n        {\n"
        + "".join(body) + "        }\n    }\n}\n")


def main(argv):
    if len(argv) < 3:
        raise SystemExit(__doc__)
    case, time = argv[1], argv[2]
    sets = boxes(wing_points(case, time))
    path = os.path.join(case, "system", "flowFieldSample")
    with open(path, "w") as f:
        f.write(dictionary(sets))
    for name, (origin, span, n) in sets.items():
        print("flow-field-sample: %s origin %s span %s points %d x %d x %d" % (name, vec(origin, "%.4f"), vec(span, "%.4f"), *n))
    if "--write-only" in argv:
        return 0
    return subprocess.run([OPENFOAM, "postProcess", "-case", case, "-time", time, "-fields", "(U)", "-dict", "system/flowFieldSample"], check=False).returncode


if __name__ == "__main__":
    sys.exit(main(sys.argv))
