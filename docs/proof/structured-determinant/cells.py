"""cells.py <folder>: OpenFOAM's measures at the cells under 0.15, from the fields that checkMesh wrote (cells.sh).

nonOrthoAngle and skewness are checkMesh's own cell fields: the largest over the cell's faces. Its cell field faceWeight is not used: it takes
the smallest owner-side weight of the internal faces and then the largest with the boundary's 1, so every cell on a wall reads 1 and a weight
near 1 is not seen as low. The face field (face_faceWeight) is read instead, at the cell's internal faces, as min(w, 1 - w), which is the
weight that checkMesh judges (limit 0.05). Every mesh's extremes are compared with the ones in checkMesh's log.
"""
import array
import pathlib
import re
import statistics
import sys

FINE = "example-refined-1.3225"   # the fine level of FR-086
# These three have the numbers of long root, long root thin and long root thinner (README.md, section 3), so they are not counted again.
SAME = ("tapered.foil-1.40-um", "tapered.foil-1.25-um", "tapered.foil-1.15-um")


def field(path: pathlib.Path) -> array.array:
    raw = path.read_bytes()
    at = re.search(rb"internalField\s+nonuniform\s+List<scalar>\s*(\d+)\s*\(", raw)
    if at is None or b"format      binary" not in raw[:1200] or b"LSB" not in raw[:1200] or b"scalar=64" not in raw[:1200]:
        raise SystemExit(f"{path}: not a binary little-endian field of doubles")
    values = array.array("d")
    values.frombytes(raw[at.end():at.end() + 8 * int(at[1])])
    return values


def logged(log: str, pattern: str) -> float:
    found = re.search(pattern + r"\s*([-+0-9.eE]+)", log)
    if found is None:
        raise SystemExit(f"checkMesh's log has no '{pattern}'")
    return float(found[1])


def spread(values: list[float], low: bool = False) -> str:
    worst = min(values) if low else max(values)
    return f"{statistics.median(values):.3g} | {worst:.3g}"


def by_place(meshes: str, rows: list[tuple[str, tuple[float, int, float, float, float]]]) -> None:
    places: dict[str, list[tuple[float, int, float, float, float]]] = {}
    for place, cell in rows:
        places.setdefault(place, []).append(cell)
    for place, cells in sorted(places.items(), key=lambda entry: -len(entry[1])):
        a, s, w = ([cell[k] for cell in cells] for k in (2, 3, 4))
        print(f"PLACES | {meshes} | {place} | {len(cells)} | {sum(1 for cell in cells if cell[1])} | {spread(a)} | {spread(s)} | {spread(w, True)} |")


def main(folder: str) -> None:
    print("CELLS | mesh | cells under 0.15 | on the wing | non-orthogonality: median | worst | over 70 | the mesh's worst"
          " | skewness: median | worst | over 4 | the mesh's worst | face weight: median | worst | under 0.05 | the mesh's worst |")
    every: dict[str, list[tuple[str, tuple[float, int, float, float, float]]]] = {}
    for low in sorted(pathlib.Path(folder).glob("*/low-cells.txt")):
        case = low.parent
        if case.name in SAME:
            continue
        log = (case / "log.checkMesh").read_text(encoding="utf-8", errors="replace")
        angle, skew, weight = (field(case / "constant" / name) for name in ("nonOrthoAngle", "skewness", "face_faceWeight"))
        worst = max(angle), max(skew), min(min(w, 1 - w) for w in weight)
        stated = logged(log, "non-orthogonality Max:"), logged(log, "Max skewness ="), logged(log, "Face interpolation weight : minimum:")
        for what, ours, theirs in zip(("non-orthogonality", "skewness", "weight"), worst, stated):
            if abs(ours - theirs) > 2e-5 * abs(theirs):
                raise SystemExit(f"{case.name}: the field's worst {what} is {ours}, checkMesh's log says {theirs}")
        cells = []
        for row in low.read_text(encoding="utf-8").splitlines()[1:]:
            cell, d, _, wing, _, _, _, place, faces = row.split("|")
            if float(d) >= 0.15:
                continue
            c = int(cell)
            w = min(min(weight[int(f)], 1 - weight[int(f)]) for f in faces.split())
            cells.append((float(d), int(wing), angle[c], skew[c], w))
            every.setdefault(case.name, []).append((place, cells[-1]))
        a, s, w = ([cell[k] for cell in cells] for k in (2, 3, 4))
        print(f"CELLS | {case.name} | {len(cells)} | {sum(1 for cell in cells if cell[1])} | {spread(a)} | {sum(v > 70 for v in a)} | {worst[0]:.3g}"
              f" | {spread(s)} | {sum(v > 4 for v in s)} | {worst[1]:.3g} | {spread(w, True)} | {sum(v < 0.05 for v in w)} | {worst[2]:.3g} |")
        median = statistics.median(a), statistics.median(s)
        print(f"RANK | {case.name} | cells of the whole mesh at or over the low cells' median: non-orthogonality "
              f"{100 * sum(v >= median[0] for v in angle) / len(angle):.2f} % | skewness {100 * sum(v >= median[1] for v in skew) / len(skew):.2f} % |")
    print("PLACES | mesh | place | cells under 0.15 | on the wing | non-orthogonality: median | worst | skewness: median | worst"
          " | face weight: median | worst |")
    by_place("all", [row for rows in every.values() for row in rows])
    if FINE in every:
        by_place(FINE, every[FINE])


if __name__ == "__main__":
    main(sys.argv[1])
