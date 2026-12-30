"""cells.py <folder>: OpenFOAM's measures at the cells under 0.15, from the fields that checkMesh wrote (cells.sh).

nonOrthoAngle and skewness are checkMesh's own cell fields: the largest over the cell's faces. Its cell field faceWeight is not used: it takes
the smallest owner-side weight of the internal faces and then the largest with the boundary's 1, so every cell on a wall reads 1 and a weight
near 1 is not seen as low. The face field (face_faceWeight) is read instead, at the cell's internal faces, as min(w, 1 - w), which is the
weight that checkMesh judges (limit 0.05). Every mesh's extremes are compared with the ones in checkMesh's log.
The distance to the wing is the shortest one from the cell's centre to the wing's faces, each face cut into triangles from its first node.
"""
import array
import math
import pathlib
import re
import statistics
import sys

from nodes import rows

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


class Wing:
    """The wing's faces as triangles, in runs of 64 with a ball round each, so that a far run is not looked at."""

    def __init__(self, mesh: pathlib.Path) -> None:
        patch = re.search(r"wing\s*\{.*?nFaces\s+(\d+);\s*startFace\s+(\d+);", (mesh / "boundary").read_text(encoding="ascii"), re.S)
        count, start = int(patch[1]), int(patch[2])
        faces = [[int(v) for v in row[row.index("(") + 1:row.index(")")].split()] for i, row in enumerate(rows(mesh / "faces")) if start <= i < start + count]
        wall = {node for face in faces for node in face}
        at = {i: tuple(float(v) for v in row.strip("()\n").split()) for i, row in enumerate(rows(mesh / "points")) if i in wall}
        triangles = [(at[face[0]], at[b], at[c]) for face in faces for b, c in zip(face[1:], face[2:])]
        self.runs = []
        for i in range(0, len(triangles), 64):
            run = triangles[i:i + 64]
            nodes = [node for triangle in run for node in triangle]
            middle = tuple((min(c) + max(c)) / 2 for c in zip(*nodes))
            self.runs.append((middle, max(math.dist(middle, node) for node in nodes), run))

    def distance(self, p: tuple[float, float, float]) -> float:
        best = math.inf
        for least, run in sorted(((math.dist(p, middle) - radius, run) for middle, radius, run in self.runs), key=lambda entry: entry[0]):
            if least >= best:
                break
            best = min(best, min(to_triangle(p, *triangle) for triangle in run))
        return best


def to_triangle(p, a, b, c) -> float:
    def minus(u, v):
        return u[0] - v[0], u[1] - v[1], u[2] - v[2]

    def dot(u, v):
        return u[0] * v[0] + u[1] * v[1] + u[2] * v[2]

    def to_edge(u, v) -> float:
        along, off = minus(v, u), minus(p, u)
        length = dot(along, along)
        t = min(1.0, max(0.0, dot(off, along) / length)) if length > 0 else 0.0
        return math.dist(off, tuple(t * k for k in along))

    e, f, g = minus(b, a), minus(c, a), minus(p, a)
    ee, ef, ff, ge, gf = dot(e, e), dot(e, f), dot(f, f), dot(g, e), dot(g, f)
    area = ee * ff - ef * ef
    if area > 0:
        s, t = (ff * ge - ef * gf) / area, (ee * gf - ef * ge) / area
        if s >= 0 and t >= 0 and s + t <= 1:   # the foot of the perpendicular is inside the triangle
            return math.dist(g, tuple(s * x + t * y for x, y in zip(e, f)))
    return min(to_edge(a, b), to_edge(b, c), to_edge(c, a))


def by_wall(mesh: str, place: str, cells: list[tuple[float, int, float, float, float, float]]) -> None:
    line = f"WALL | {mesh} | {place} | {len(cells)} | {sum(1 for cell in cells if cell[1])}"
    for reach in (2e-4, 1e-3, 1e-2):
        near = [cell for cell in cells if cell[5] <= reach]
        line += f" | {len(near)}" + (f", {max(cell[2] for cell in near):.3g}, {max(cell[3] for cell in near):.3g}" if near else "")
    poor = [cell for cell in cells if cell[2] > 50 or cell[3] > 1]
    print(line + f" | {1e3 * min(cell[5] for cell in cells):.3g} to {1e3 * max(cell[5] for cell in cells):.4g}"
          f" | {sum(cell[2] > 50 for cell in cells)}, {sum(cell[3] > 1 for cell in cells)}" + (f", {1e3 * min(cell[5] for cell in poor):.4g}" if poor else "") + " |")


def by_place(meshes: str, rows: list[tuple[str, tuple[float, int, float, float, float, float]]]) -> None:
    places: dict[str, list[tuple[float, int, float, float, float, float]]] = {}
    for place, cell in rows:
        places.setdefault(place, []).append(cell)
    for place, cells in sorted(places.items(), key=lambda entry: -len(entry[1])):
        a, s, w = ([cell[k] for cell in cells] for k in (2, 3, 4))
        print(f"PLACES | {meshes} | {place} | {len(cells)} | {sum(1 for cell in cells if cell[1])} | {spread(a)} | {spread(s)} | {spread(w, True)} |")


def main(folder: str) -> None:
    print("CELLS | mesh | cells under 0.15 | on the wing | non-orthogonality: median | worst | over 70 | the mesh's worst"
          " | skewness: median | worst | over 4 | the mesh's worst | face weight: median | worst | under 0.05 | the mesh's worst |")
    every: dict[str, list[tuple[str, tuple[float, int, float, float, float, float]]]] = {}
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
        cells, wing_faces = [], Wing(case / "constant" / "polyMesh")
        for row in low.read_text(encoding="utf-8").splitlines()[1:]:
            cell, d, _, wing, x, y, z, place, faces = row.split("|")
            if float(d) >= 0.15:
                continue
            c = int(cell)
            w = min(min(weight[int(f)], 1 - weight[int(f)]) for f in faces.split())
            cells.append((float(d), int(wing), angle[c], skew[c], w, wing_faces.distance((float(x), float(y), float(z)))))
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
    print("WALL | mesh | place | cells under 0.15 | on the wing | within 0.2 mm of it: cells, worst non-orthogonality, worst skewness | within 1 mm"
          " | within 10 mm | distance (mm) | over 50 degrees, over skewness 1, the nearest of these (mm) |")
    for mesh, found in every.items():
        by_wall(mesh, "all", [cell for _, cell in found])
    for place in sorted({place for place, _ in every.get(FINE, [])}):
        by_wall(FINE, place, [cell for at, cell in every[FINE] if at == place])


if __name__ == "__main__":
    main(sys.argv[1])
