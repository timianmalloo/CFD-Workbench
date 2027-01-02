"""The written meshes read back by the reader of docs/proof/su2-wing-mesh/wing.py (branch 8w/su2-r1-section-mesh), in short steps.

That reader takes a mesh of seven million cells in one run of many minutes. Here each step takes part of the cells and keeps its state in a folder:
its own functions do the reading and the checking, unchanged; only the loops are cut.

  py -3.15 readers.py <wing.py> <state> load <polyMesh>
  py -3.15 readers.py <wing.py> <state> census <part> <parts>
  py -3.15 readers.py <wing.py> <state> su2 <file.su2> <part> <parts>
  py -3.15 readers.py <wing.py> <state> finish <file.su2>
"""
from __future__ import annotations

import importlib.util
import json
import math
import sys
import time
from array import array
from pathlib import Path
from types import ModuleType

ARRAYS = {"xyz": "d", "owner": "I", "neighbour": "I", "nodes": "I", "offset": "I", "start": "I", "refs": "i"}


def reader(path: str) -> ModuleType:
    spec = importlib.util.spec_from_file_location("wing_reader", path)
    assert spec and spec.loader
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def save(mesh, state: Path) -> None:
    state.mkdir(parents=True, exist_ok=True)
    for name in ARRAYS:
        with (state / name).open("wb") as f:
            getattr(mesh, name).tofile(f)
    (state / "patches.json").write_text(json.dumps({k: [v.start, v.stop] for k, v in mesh.patches.items()}), encoding="ascii")


def restore(wing: ModuleType, state: Path):
    mesh = wing.Mesh.__new__(wing.Mesh)
    for name, code in ARRAYS.items():
        values = array(code)
        with (state / name).open("rb") as f:
            values.fromfile(f, (state / name).stat().st_size // values.itemsize)
        setattr(mesh, name, values)
    mesh.patches = {k: range(*v) for k, v in json.loads((state / "patches.json").read_text(encoding="ascii")).items()}
    mesh.cells, mesh.points = range(len(mesh.start) - 1), range(len(mesh.xyz) // 3)
    return mesh


def part_of(cells: range, part: int, parts: int) -> range:
    return cells[len(cells) * part // parts:len(cells) * (part + 1) // parts]


def su2_part(wing: ModuleType, mesh, state: Path, path: Path, part: int, parts: int) -> None:
    """The elements of one part: orientation, positive volume, and the faces of the polyMesh cell, by wing.check_group."""
    cuts, quality = wing.Subdivision(), wing.Quality()
    with path.open(encoding="ascii", newline="\n") as stream:
        if part == 0:
            wing.require(wing.field(stream, "NDIME") == "3" and int(wing.field(stream, "NELEM")) == len(mesh.cells), "wrong mesh header")
        else:
            stream.seek(int((state / f"su2-at-{part}").read_text(encoding="ascii")))
        volume = math.fsum(wing.check_group(mesh, cuts, c, 1, stream, quality) for c in part_of(mesh.cells, part, parts))
        (state / f"su2-at-{part + 1}").write_text(str(stream.tell()), encoding="ascii")
    (state / f"su2-volume-{part}").write_text(repr(volume), encoding="ascii")
    quality.report()


def finish(wing: ModuleType, mesh, state: Path, path: Path) -> None:
    """Points, markers, and the sums against the polyMesh: the second half of wing.verify."""
    parts = sorted(state.glob("su2-volume-*"))
    volume = math.fsum(float(p.read_text(encoding="ascii")) for p in parts)
    cuts = wing.Subdivision()
    with path.open(encoding="ascii", newline="\n") as stream:
        stream.seek(int((state / f"su2-at-{len(parts)}").read_text(encoding="ascii")))
        wing.require(int(wing.field(stream, "NPOIN")) == len(mesh.points), "wrong point count")
        for i in mesh.points:
            x, y, z, label = stream.readline().split()
            wing.require(int(label) == i and (float(x), float(y), float(z)) == mesh.point(i), f"point {i}: coordinate or label changed")
        wing.require(int(wing.field(stream, "NMARK")) == len(mesh.patches), "wrong marker count")
        origin, source, wall, area = mesh.point(0), 0.0, 0.0, 0.0
        for name, indices in mesh.patches.items():
            wing.require(wing.field(stream, "MARKER_TAG") == name and int(wing.field(stream, "MARKER_ELEMS")) == len(indices), f"wrong marker {name}")
            for f in indices:
                q = mesh.face(f)
                source += wing.flux([mesh.point(i) for i in q], origin)
                code, *ids = map(int, stream.readline().split())
                wing.require(code == 9 and wing.parts(q, cuts, mesh.point) == [tuple(ids)], f"{name} face {f}: wrong marker connectivity")
                if name == "wing":
                    wall += math.hypot(*wing.area_vector([mesh.point(i) for i in q]))
                    area += math.hypot(*wing.area_vector([mesh.point(i) for i in ids]))
            print(f"marker={name} faces={len(indices)}")
        wing.require(not stream.readline(), "trailing data")
    for label, value, reference in (("volume", volume, source), ("wing_area", area, wall)):
        error = abs(value - reference) / reference
        print(f"{label}={value:.16g} polyMesh={reference:.16g} relative_error={error:.3g}")
        wing.require(error <= wing.TOL, f"{label} exceeds {wing.TOL:g}")
    print("PASS su2")


def main(args: list[str]) -> None:
    wing, state, step = reader(args[0]), Path(args[1]), args[2]
    if step == "load":
        save(wing.Mesh(Path(args[3])), state)
        return
    mesh = restore(wing, state)
    if step == "census":
        part, parts = int(args[3]), int(args[4])
        mesh.cells = part_of(mesh.cells, part, parts)
        print(f"cells {mesh.cells.start} to {mesh.cells.stop - 1} of {len(mesh.start) - 1}")
        wing.census(mesh)
    elif step == "su2":
        su2_part(wing, mesh, state, Path(args[3]), int(args[4]), int(args[5]))
    elif step == "finish":
        finish(wing, mesh, state, Path(args[3]))
    else:
        sys.exit(f"unknown step {step}")


if __name__ == "__main__":
    began = time.perf_counter()
    main(sys.argv[1:])
    print(f"elapsed_s={time.perf_counter() - began:.0f}")
