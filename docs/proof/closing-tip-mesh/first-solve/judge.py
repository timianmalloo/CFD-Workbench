"""What makes the first solve on the closing-tip mesh worthless, and what it says when nothing does.

  py -3.15 judge.py <case folder>

WORTHLESS (exit 2) for any of: a mesh other than the checked one; a reference that squares the tip; y+ over its limit anywhere but at a named
edge; a residual that stalled. Anything that cannot be read is a reason too, never a pass. Otherwise USABLE (exit 0), with the numbers. It is no
verdict on the wing: one grid, one edge radius, no control wing on both meshers.
"""
from __future__ import annotations

import hashlib
import json
import math
import re
import struct
import sys
from pathlib import Path

NAMED_EDGE = 0.4e-3      # metres from a rounded edge's drawn line: ten radii; its faces are reported by name and do not decide
STALL_WINDOW = 200       # iterations


class Unreadable(Exception):
    pass


def sha(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as f:
        while block := f.read(1 << 20):
            digest.update(block)
    return digest.hexdigest()


def mesh_reasons(case: Path, record: dict) -> list[str]:
    return [f"the mesh is not the checked one: {name} differs"
            for name, want in record["polyMeshSha256"].items()
            if not (case / "constant/polyMesh" / name).is_file() or sha(case / "constant/polyMesh" / name) != want]


def chord_near_tip(stl: bytes, half_mm: float) -> float:
    """The STL's extent in x where its triangles cross the plane 5 mm inboard of the tip (mm)."""
    count, = struct.unpack_from("<I", stl, 80)
    if len(stl) != 84 + 50 * count:
        raise Unreadable("the STL is cut short")
    plane, low, high = half_mm - 5, math.inf, -math.inf
    for k in range(count):
        v = struct.unpack_from("<9f", stl, 84 + 50 * k + 12)
        ys = v[1::3]
        if min(ys) > plane or max(ys) < plane:
            continue
        for a, b in ((0, 1), (1, 2), (2, 0)):
            ya, yb = ys[a], ys[b]
            if (ya - plane) * (yb - plane) <= 0 and ya != yb:
                x = v[3 * a] + (plane - ya) / (yb - ya) * (v[3 * b] - v[3 * a])
                low, high = min(low, x), max(high, x)
    if high < low:
        raise Unreadable("the STL does not reach the tip")
    return high - low


def reference_reasons(case: Path, record: dict) -> list[str]:
    path = case / "constant/triSurface/wing.stl"
    data = path.read_bytes()
    reasons = [] if hashlib.sha256(data).hexdigest() == record["stlSha256"] else ["the reference STL is not the one that was prepared"]
    chord, drawn = chord_near_tip(data, 1e3 * record["halfSpan"]), 1e3 * record["drawnChord5mmInboard"]
    print(f"reference: chord 5 mm inboard {chord:.2f} mm, drawn {drawn:.2f}")
    if abs(chord - drawn) > 0.3:
        reasons.append(f"the reference squares the tip: {chord:.1f} mm of chord 5 mm inboard for {drawn:.1f} drawn")
    return reasons


def segments(record: dict) -> dict[str, list[tuple[list[float], list[float]]]]:
    lines = {"trailing edge": record["trailingEdge"], "tip face, upper edge": record["tipUpperEdge"], "tip face, lower edge": record["tipLowerEdge"]}
    return {name: list(zip(line, line[1:])) for name, line in lines.items()}


def edge_of(p: tuple[float, float, float], named: dict) -> str | None:
    for name, line in named.items():
        for a, b in line:
            if abs(p[1] - a[1]) > NAMED_EDGE + abs(b[1] - a[1]) or abs(p[0] - a[0]) > NAMED_EDGE + abs(b[0] - a[0]):
                continue
            d = [b[i] - a[i] for i in range(3)]
            length = sum(v * v for v in d)
            t = min(1.0, max(0.0, sum((p[i] - a[i]) * d[i] for i in range(3)) / length)) if length else 0.0
            if math.dist(p, [a[i] + t * d[i] for i in range(3)]) <= NAMED_EDGE:
                return name
    return None


def latest(folder: Path, name: str) -> Path:
    found = [p for p in folder.glob(f"*/{name}") if re.fullmatch(r"[\d.]+", p.parent.name)]
    if not found:
        raise Unreadable(f"{folder.name} wrote no {name}")
    return max(found, key=lambda p: float(p.parent.name))


def yplus_reasons(case: Path, record: dict) -> list[str]:
    path = latest(case / "postProcessing/wingYPlus", "yPlus_wing.raw") if list((case / "postProcessing/wingYPlus").glob("*/yPlus_wing.raw")) \
        else latest(case / "postProcessing/wingYPlus", "wing.raw")
    columns: list[str] = []
    faces = []
    for line in path.read_text(encoding="ascii").splitlines():
        if line.startswith("#"):
            names = line[1:].split()
            columns = names if "x" in names else columns
        elif line.strip():
            values = dict(zip(columns, map(float, line.split()), strict=True))
            area = math.hypot(values["area_x"], values["area_y"], values["area_z"])
            faces.append(((values["x"], values["y"], values["z"]), values["yPlus"], area))
    if not faces or any(not math.isfinite(y) for _, y, _ in faces):
        raise Unreadable("the y+ of the wall is missing or no number")
    named, limit = segments(record), record["yPlusMaxLimit"]
    print(f"y+: {len(faces)} faces, largest {max(y for _, y, _ in faces):.3f}")
    if limit <= 0:
        raise Unreadable("the record has no y+ limit")
    elsewhere = []
    at_edges: dict[str, list[float]] = {}
    for p, y, _ in faces:
        if y > limit:
            name = edge_of(p, named)
            if name:
                at_edges.setdefault(name, []).append(y)
            else:
                elsewhere.append((y, p))
    for name, values in at_edges.items():
        print(f"  over {limit} at a named edge, {name}: {len(values)} faces, up to {max(values):.2f}")
    faces.sort(key=lambda f: f[1])
    total, so_far, p95 = sum(a for _, _, a in faces), 0.0, faces[-1][1]
    for _, y, a in faces:
        so_far += a
        if so_far >= 0.95 * total:
            p95 = y
            break
    print(f"  y+ p95 by area {p95:.3f} (limit {record['yPlusP95Limit']})")
    reasons = []
    if elsewhere:
        y, p = max(elsewhere)
        reasons.append(f"y+ over {limit} on {len(elsewhere)} faces away from the named edges, up to {y:.2f} at x {1e3 * p[0]:.1f} y {1e3 * p[1]:.1f} z {1e3 * p[2]:.1f} mm")
    if p95 > record["yPlusP95Limit"]:
        reasons.append(f"y+ p95 {p95:.3f} over {record['yPlusP95Limit']}")
    return reasons


def residual_reasons(case: Path, record: dict) -> list[str]:
    log = case / "log.simpleFoam"
    history: dict[str, list[float]] = {}
    iterations, ended, seen = 0, False, set()
    with log.open(encoding="utf-8", errors="replace") as f:
        for line in f:
            if line.startswith("Time = "):
                iterations, seen = int(float(line.split("=")[1].split()[0])), set()
            elif (m := re.search(r"Solving for (\w+), Initial residual = ([^,]+),", line)) and m[1] not in seen:
                seen.add(m[1])
                history.setdefault(m[1], []).append(float(m[2]))
            ended = ended or line.startswith("Finalising parallel run") or line.strip() == "End"
    if not history or not ended:
        raise Unreadable("the solver's log has no residuals or no end")
    reasons = []
    for field, values in history.items():
        if any(not math.isfinite(v) for v in values):
            reasons.append(f"the residual of {field} is no number")
            continue
        now, before = values[-STALL_WINDOW:], values[-2 * STALL_WINDOW:-STALL_WINDOW]
        last = max(now[-10:])
        print(f"residual {field}: {last:.2e} (stop {record['stopResidual']:.0e})")
        if last > record["stopResidual"]:
            falling = before and sum(now) / len(now) < 0.9 * sum(before) / len(before)
            reasons.append(f"the residual of {field} {'did not get there' if falling else 'stalled'} at {last:.1e} after {iterations} iterations")
    if iterations >= record["maxIterations"]:
        reasons.append(f"the solve ran to its cap of {iterations} iterations; its stop rule never held")
    print(f"iterations {iterations} of at most {record['maxIterations']}")
    return reasons


def forces(case: Path) -> None:
    rows = [line.split() for line in latest(case / "postProcessing/forceCoeffs", "coefficient.dat").read_text(encoding="ascii").splitlines()]
    names = next(r[1:] for r in rows if r and r[0] == "#" and "Cl" in r)
    values = [dict(zip(names, map(float, r))) for r in rows if r and not r[0].startswith("#")][-STALL_WINDOW:]
    for name in ("Cl", "Cd"):
        series = [v[name] for v in values]
        print(f"{name} {sum(series) / len(series):.6f} (mean of the last {len(series)}, spread {max(series) - min(series):.1e})")


def main(case: Path) -> int:
    record = json.loads((case / "mesh-record.json").read_text(encoding="utf-8"))
    print(f"{record['mesher']} r{record['mesherRevision']}, {record['cells']} cells; {record['edges']}; {record['surfaceDistanceMm']} mm from the drawing")
    reasons: list[str] = []
    for ask in (mesh_reasons, reference_reasons, yplus_reasons, residual_reasons):
        try:
            reasons += ask(case, record)
        except (OSError, ValueError, KeyError, Unreadable) as e:
            reasons.append(f"{ask.__name__.removesuffix('_reasons')} could not be judged: {type(e).__name__} {e}")
    if reasons:
        print("WORTHLESS")
        for r in reasons:
            print(f"  - {r}")
        return 2
    forces(case)
    print("USABLE as a first look. Not compared with another mesher; the influence of the rounded edges is not measured.")
    return 0


if __name__ == "__main__":
    sys.exit(main(Path(sys.argv[1])))
