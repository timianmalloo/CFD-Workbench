"""The judge on a real earlier run's files, whole and with one fault planted at a time.

  py -3.15 test_judge.py <case folder of an ended wing run>

The run is one of the present mesher on a plain wing; its y+, forces and residuals are real, and the mesh, the record and the reference are small
stand-ins made here. It shows that the judge reads the solver's files and names each fault. It judges no wing.
"""
from __future__ import annotations

import contextlib
import hashlib
import io
import json
import shutil
import struct
import sys
import tempfile
from pathlib import Path

import judge

HALF, CHORD = 0.45, 0.12


def stl(chord_mm: float) -> bytes:
    """Two triangles from the root to the tip: enough for the chord 5 mm inboard."""
    y = 1e3 * HALF
    corners = [((0, 0, 0), (chord_mm, 0, 0), (chord_mm, y, 0)), ((0, 0, 0), (chord_mm, y, 0), (0, y, 0))]
    body = b"".join(struct.pack("<12fH", 0, 0, 1, *a, *b, *c, 0) for a, b, c in corners)
    return b"\0" * 80 + struct.pack("<I", len(corners)) + body


def make(run: Path, case: Path) -> None:
    (case / "constant/polyMesh").mkdir(parents=True)
    (case / "constant/triSurface").mkdir()
    hashes = {}
    for name in ("points", "faces", "owner", "neighbour", "boundary"):
        (case / "constant/polyMesh" / name).write_text(name, encoding="ascii")
        hashes[name] = hashlib.sha256(name.encode()).hexdigest()
    (case / "constant/triSurface/wing.stl").write_bytes(stl(1e3 * CHORD))
    for part, name in (("wingYPlus", "yPlus_wing.raw"), ("forceCoeffs", "coefficient.dat")):
        newest = judge.latest(run / "postProcessing" / part, name)
        target = case / "postProcessing" / part / newest.parent.name
        target.mkdir(parents=True)
        shutil.copy(newest, target)
    shutil.copy(run / "log.mpirun", case / "log.simpleFoam")
    span = [[CHORD, HALF * k / 100, 0.0] for k in range(101)]
    tip = [[CHORD * k / 100, HALF, 0.0] for k in range(101)]
    record = {
        "mesher": "stand-in", "mesherRevision": 0, "cells": 0, "edges": "none", "surfaceDistanceMm": 0, "polyMeshSha256": hashes,
        "stlSha256": hashlib.sha256(stl(1e3 * CHORD)).hexdigest(), "drawnChord5mmInboard": CHORD, "halfSpan": HALF, "trailingEdge": span,
        "tipUpperEdge": tip, "tipLowerEdge": tip, "maxIterations": 4000, "stopResidual": 1e-5, "yPlusP95Limit": 1.0, "yPlusMaxLimit": 2.0,
    }
    (case / "mesh-record.json").write_text(json.dumps(record), encoding="utf-8")


def record(case: Path, **changes: object) -> None:
    path = case / "mesh-record.json"
    path.write_text(json.dumps(json.loads(path.read_text(encoding="utf-8")) | changes), encoding="utf-8")


def yplus(case: Path, near_edge: bool) -> None:
    path = next((case / "postProcessing/wingYPlus").glob("*/yPlus_wing.raw"))
    lines = path.read_text(encoding="ascii").splitlines()
    place = (CHORD, 0.2, 0.0) if near_edge else (0.05, 0.2, 0.007)
    row = lines[2].split()
    lines[2] = " ".join([*map(str, place), "2.6", *row[4:]])
    path.write_text("\n".join(lines) + "\n", encoding="ascii")


def stall(case: Path) -> None:
    path = case / "log.simpleFoam"
    kept = []
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if line.startswith("GAMG:  Solving for p") or "Solving for p," in line:
            head, _, tail = line.partition("Initial residual = ")
            line = head + "Initial residual = 4e-05," + tail.partition(",")[2]
        kept.append(line)
    path.write_text("\n".join(kept) + "\n", encoding="utf-8")


def squared(case: Path) -> None:
    data = stl(1e3 * CHORD + 8.7)
    (case / "constant/triSurface/wing.stl").write_bytes(data)
    record(case, stlSha256=hashlib.sha256(data).hexdigest())      # also when the record was made from the squared one


FAULTS = {
    "nothing planted": (lambda case: None, 0, "USABLE"),
    "another mesh": (lambda case: (case / "constant/polyMesh/points").write_text("x", encoding="ascii"), 2, "points differs"),
    "a squared reference": (squared, 2, "squares the tip"),
    "y+ of 2.6 on the open surface": (lambda case: yplus(case, False), 2, "away from the named edges"),
    "y+ of 2.6 at the trailing edge": (lambda case: yplus(case, True), 0, "at a named edge, trailing edge"),
    "a pressure residual that stays at 4e-5": (stall, 2, "residual of p stalled"),
    "a solve that ran to its cap": (lambda case: record(case, maxIterations=1), 2, "ran to its cap"),
    "no y+ file": (lambda case: shutil.rmtree(case / "postProcessing/wingYPlus"), 2, "yplus could not be judged"),
}


def main(run: Path) -> int:
    failed = 0
    for name, (plant, want, words) in FAULTS.items():
        with tempfile.TemporaryDirectory() as scratch:
            case = Path(scratch) / "case"
            make(run, case)
            plant(case)
            said = io.StringIO()
            with contextlib.redirect_stdout(said):
                code = judge.main(case)
        good = code == want and words in said.getvalue()
        failed += not good
        print(f"{'PASS' if good else 'FAIL'} {name}: exit {code}")
        if not good or name == "nothing planted":
            print("    " + said.getvalue().replace("\n", "\n    ").rstrip())
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(Path(sys.argv[1])))
