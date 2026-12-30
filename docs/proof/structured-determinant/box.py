"""box.py <folder of nodes.sh> <folder of cells.sh>: how much of the drag can the tip-corner box carry on the fine mesh of FR-086?

The box is the mesher's: 0.06 tip chords round the leading-edge corner in the section's plane, 0.5 mm either side of the tip
(TipCornerExtentChords, TipCornerSpanMeters). It prints the area of the wing inside the box, the Cd of a shear coefficient of 1 on all of it
and of a pressure coefficient of 1 on all of it that faces along the drag, and how many of the cells under 0.15 and under 0.30 are inside.
"""
import math
import pathlib
import re
import sys

from nodes import rows

CHORDS, SPAN = 0.06, 5.0e-4
FINE_CD = 0.0132233   # docs/proof/fr086-grid-study/README.md


def main(nodes: str, cells: str) -> None:
    mesh = pathlib.Path(nodes) / "today" / "polyMesh"
    control = (pathlib.Path(nodes) / "today" / "case" / "system" / "controlDict").read_text(encoding="utf-8")
    reference = float(re.search(r"\bAref\s+([-+0-9.eE]+);", control)[1])
    count, start = (int(v) for v in re.search(r"wing\s*\{.*?nFaces\s+(\d+);\s*startFace\s+(\d+);", (mesh / "boundary").read_text(encoding="ascii"), re.S).groups())
    points = [tuple(float(v) for v in row.strip("()\n").split()) for row in rows(mesh / "points")]
    wing = [[int(v) for v in row[row.index("(") + 1:row.index(")")].split()] for i, row in enumerate(rows(mesh / "faces")) if start <= i < start + count]

    wall = {node for face in wing for node in face}
    tip = max(points[n][1] for n in wall)
    cap = [points[n] for n in wall if points[n][1] == tip]
    corner = min(cap)
    chord = max(p[0] for p in cap) - corner[0]

    def inside(p: tuple[float, float, float]) -> bool:
        return abs(p[1] - tip) <= SPAN and math.hypot(p[0] - corner[0], p[2] - corner[2]) <= CHORDS * chord

    drag = [float(v) for v in re.search(r"\bdragDir\s+\(([^)]*)\);", control)[1].split()]
    whole = box = facing = 0.0
    boxed = 0
    for face in wing:
        ring = [points[n] for n in face]
        a = [0.0, 0.0, 0.0]
        for p, q in zip(ring[1:], ring[2:]):
            u, v = ([s - r for s, r in zip(end, ring[0])] for end in (p, q))
            a = [a[0] + u[1] * v[2] - u[2] * v[1], a[1] + u[2] * v[0] - u[0] * v[2], a[2] + u[0] * v[1] - u[1] * v[0]]
        area = 0.5 * math.hypot(*a)
        whole += area
        if inside(tuple(sum(c) / len(ring) for c in zip(*ring))):
            box, boxed, facing = box + area, boxed + 1, facing + 0.5 * abs(sum(x * d for x, d in zip(a, drag)))
    print(f"BOX corner {corner}, tip chord {chord:.5g} m, reference area {reference:.6g} m2")
    print(f"BOX wing: {count} faces, {whole:.6g} m2; inside the box {boxed} faces, {box:.4g} m2, {100 * box / whole:.3g} % of the wing's area")
    for what, over in (("a shear coefficient of 1 on all of the area", box), ("a pressure coefficient of 1 on all that faces along the drag", facing)):
        share = over / reference
        print(f"BOX {what} in the box is a Cd of {share:.3g}, {100 * share / FINE_CD:.3g} % of the fine level's {FINE_CD}")
    low = [row.split("|") for row in (pathlib.Path(cells) / "example-refined-1.3225" / "low-cells.txt").read_text(encoding="utf-8").splitlines()[1:]]
    for limit in (0.15, 0.30):
        under = [row for row in low if float(row[1]) < limit]
        here = [row for row in under if inside((float(row[4]), float(row[5]), float(row[6])))]
        print(f"BOX cells under {limit:.2f}: {len(under)}, inside the box {len(here)}, of them on the wing {sum(1 for row in here if row[3] != '0')}")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
