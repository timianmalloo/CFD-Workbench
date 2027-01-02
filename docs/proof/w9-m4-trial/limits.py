"""Smooth-face limits for the W9 M4 layer stack, as OpenFOAM computes them.

Square face of side a, 20 layers, first thickness 5 um, growth 1.18.
The cell determinant is ADR-0012's formula, mag(det(sum (S/Smean)^2))/8
over internal faces: 729 r^4 / (1+2r)^6 for six faces, and the same sum
on the five internal faces of a wall cell. Face weight is
min(t, T)/(t+T). Volume ratio is min/max. A cube returns determinant 1.
"""

from __future__ import annotations

import math
from decimal import Decimal

H0 = Decimal("0.000005")
GROWTH = Decimal("1.18")
N_LAYERS = 20
# 0.20 m background. Level 5..9. 0.78 mm and 0.39 mm are these exact sizes.
SIZES_MM = (Decimal("6.25"), Decimal("3.125"), Decimal("1.5625"),
            Decimal("0.78125"), Decimal("0.390625"))
# Tip, 12% thick, 72 mm chord: half-thickness is the smooth-face medial distance.
MEDIAL_M = Decimal("0.00432")
MEDIAL_RATIO = Decimal("0.3")
MIN_THICKNESS = Decimal("5e-7")
MIN_DET = Decimal("0.001")
MIN_WEIGHT = Decimal("0.05")
MIN_VOL_RATIO = Decimal("0.01")
MIN_VOL = Decimal("1e-13")
MIN_PYRAMID = Decimal("1e-13")
MIN_TET = Decimal("1e-15")
MAX_NONORTHO = Decimal("65")
MAX_NONORTHO_RELAXED = Decimal("75")
MAX_SKEW_INTERNAL = Decimal("4")
MAX_SKEW_BOUNDARY = Decimal("15")
GATE_NONORTHO = Decimal("70")
GATE_SKEW_INTERNAL = Decimal("4")
GATE_SKEW_BOUNDARY = Decimal("20")
GATE_EXPANSION = Decimal("1.2")
N_BETWEEN = 3
# Measured S1 snap, before the 151 layer cells (log.snappyHexMesh).
SNAPPED_CELLS = 59470
FACES_AT_3_125 = 9152
BYTES_PER_CELL = Decimal("1.43e9") / Decimal(374422)  # protocol scale, 3.82 kB
AREA_M2 = Decimal("0.08893503074110302")


def layers() -> list[Decimal]:
    return [H0 * GROWTH**i for i in range(N_LAYERS)]


def det_internal(r: Decimal) -> Decimal:
    return Decimal(729) * r**4 / (1 + 2 * r) ** 6


def det_wall(r: Decimal) -> Decimal:
    # |det|/8 of the five-face sum. 62500/8 = 7812.5.
    return (Decimal(62500) / Decimal(8)) * r**4 / (1 + 4 * r) ** 6


def face_weight(t_a: Decimal, t_b: Decimal) -> Decimal:
    return min(t_a, t_b) / (t_a + t_b)


def vol_ratio(t_a: Decimal, t_b: Decimal) -> Decimal:
    return min(t_a, t_b) / max(t_a, t_b)


def _one_tet(p1, p2, p3, p4) -> Decimal:
    """tetPointRef::quality. Regular tet returns 1."""

    def sub(u, v):
        return tuple(u[i] - v[i] for i in range(3))

    def cross(u, v):
        return (
            u[1] * v[2] - u[2] * v[1],
            u[2] * v[0] - u[0] * v[2],
            u[0] * v[1] - u[1] * v[0],
        )

    def dot(u, v):
        return u[0] * v[0] + u[1] * v[1] + u[2] * v[2]

    def mag(u):
        return dot(u, u).sqrt()

    aa, bb, cc = sub(p1, p4), sub(p2, p4), sub(p3, p4)
    triple = dot(aa, cross(bb, cc))
    volume = abs(triple) / 6
    numer = mag(
        tuple(
            dot(aa, aa) * cross(bb, cc)[i]
            + dot(bb, bb) * cross(cc, aa)[i]
            + dot(cc, cc) * cross(aa, bb)[i]
            for i in range(3)
        )
    )
    radius = numer / (2 * abs(triple))
    equilateral = Decimal(8) * Decimal(3).sqrt() / Decimal(27) * radius**3
    return volume / equilateral


def tet_quality(a: Decimal) -> Decimal:
    """Lowest face-centre-fan tet quality on the first layer of an a x a x h hex.

    OpenFOAM fans each face from its centre and joins that triangle to the cell
    centre. The wall-parallel face is the flat one.
    """
    h = H0
    wall = _one_tet(
        (a / 2, a / 2, Decimal(0)),
        (Decimal(0), Decimal(0), Decimal(0)),
        (a, Decimal(0), Decimal(0)),
        (a / 2, a / 2, h / 2),
    )
    side = _one_tet(
        (a / 2, Decimal(0), h / 2),
        (Decimal(0), Decimal(0), Decimal(0)),
        (a, Decimal(0), Decimal(0)),
        (a / 2, a / 2, h / 2),
    )
    return min(wall, side)


def next_level_angles() -> tuple[Decimal, Decimal]:
    """Skewness and non-orthogonality where a 2:1 cell meets a fine cell."""
    # Fine centre (0.5, 0.5, 0.5), coarse centre (1, 1, 2), face centre (0.5, 0.5, 1).
    # sv = (-1/6, -1/6, 0), |sv| = sqrt(2)/6. Face reaches its corner at 1/sqrt(2).
    skew = (Decimal(2).sqrt() / 6) / (Decimal(1) / Decimal(2).sqrt())
    cosang = Decimal("1.5") / Decimal("2.75").sqrt()
    nonortho = Decimal(str(math.degrees(math.acos(float(cosang)))))
    return skew, nonortho


def mark(ok: bool) -> str:
    return "met" if ok else "EXCLUDES"


def money(cells: int) -> str:
    gib = Decimal(cells) * BYTES_PER_CELL / Decimal("1e9")
    return f"{cells:,} cells, {gib:.2f} GB"


def main() -> None:
    thick = layers()
    stack = sum(thick)
    last = thick[-1]
    skew21, nonortho21 = next_level_angles()
    assert abs(det_internal(Decimal(1)) - 1) < Decimal("1e-12")
    r600 = H0 / Decimal("0.003")
    print(f"stack_mm {stack * 1000:.6f}")
    print(f"last_mm {last * 1000:.6f}")
    print(f"ten_mm {sum(thick[:10]) * 1000:.6f}")
    print(f"reader_internal_r600 {det_internal(r600):.6e}")
    print(f"reader_wall_r600 {det_wall(r600):.6e}")
    print(f"layer_weight {face_weight(thick[0], thick[1]):.6f}")
    print(f"layer_vol {vol_ratio(thick[0], thick[1]):.6f}")
    print(f"skew21 {skew21:.6f} nonortho21 {nonortho21:.4f}")
    print(f"bytes_per_cell {BYTES_PER_CELL:.2f}")
    print(f"medial_allow_mm {MEDIAL_RATIO * MEDIAL_M * 1000:.4f}")

    print("| Limit | " + " | ".join(str(s) for s in SIZES_MM) + " |")
    print("|---| " + " | ".join("---:" for _ in SIZES_MM) + " |")

    rows: dict[str, list[str]] = {}

    def add(name: str, values: list[str]) -> None:
        rows[name] = values
        print("| " + name + " | " + " | ".join(values) + " |")

    dets, det_marks = [], []
    weights, weight_marks = [], []
    vols, vol_marks = [], []
    pyrs, pyr_marks = [], []
    cellvols, volm_marks = [], []
    tets, tet_marks = [], []
    meets, meet_w, meet_v = [], [], []
    for size_mm in SIZES_MM:
        a = size_mm / Decimal(1000)
        worst = det_wall(thick[0] / a)
        for h in thick[1:]:
            worst = min(worst, det_internal(h / a))
        dets.append(f"{worst:.3e}")
        det_marks.append(mark(worst >= MIN_DET))
        w = face_weight(last, a)
        weights.append(f"{w:.4f}")
        weight_marks.append(mark(w >= MIN_WEIGHT))
        vr = vol_ratio(last, a)
        vols.append(f"{vr:.4f}")
        vol_marks.append(mark(vr >= MIN_VOL_RATIO))
        volume = a * a * thick[0]
        pyramid = volume / 6
        pyrs.append(f"{pyramid:.3e}")
        pyr_marks.append(mark(pyramid >= MIN_PYRAMID))
        cellvols.append(f"{volume:.3e}")
        volm_marks.append(mark(volume >= MIN_VOL))
        tq = tet_quality(a)
        tets.append(f"{tq:.3e}")
        tet_marks.append(mark(tq >= MIN_TET))
        gap = N_BETWEEN * a
        meets.append("meets" if stack > gap else f"no, 3a={gap * 1000:.3f} mm")
        w2 = face_weight(last, 2 * a)
        meet_w.append(f"{w2:.4f} {mark(w2 >= MIN_WEIGHT)}")
        v2 = vol_ratio(last, 2 * a)
        meet_v.append(f"{v2:.4f} {mark(v2 >= MIN_VOL_RATIO)}")

    add("worst layer determinant", dets)
    add("dictionary minDeterminant 0.001", det_marks)
    add("face weight, last layer to cell a", weights)
    add("dictionary and gate face weight 0.05", weight_marks)
    add("volume ratio, last layer to cell a", vols)
    add("dictionary minVolRatio 0.01", vol_marks)
    add("first-layer pyramid volume", pyrs)
    add("dictionary pyramid 1e-13", pyr_marks)
    add("first-layer cell volume", cellvols)
    add("dictionary minVol 1e-13", volm_marks)
    add("first-layer tet quality", tets)
    add("dictionary minTetQuality 1e-15", tet_marks)
    add("next level (3 cells out) vs the stack", meets)
    add("weight if that 2a cell met the stack", meet_w)
    add("volume ratio if that 2a cell met the stack", meet_v)

    same = [
        ("non-orthogonality on the stack, deg", "0", MAX_NONORTHO, True),
        ("relaxed maxNonOrtho 75, same angle", "0", MAX_NONORTHO_RELAXED, True),
        ("gate non-orthogonality 70", "0", GATE_NONORTHO, True),
        ("internal skewness on the stack", "0", MAX_SKEW_INTERNAL, True),
        ("boundary skewness on the stack", "0", MAX_SKEW_BOUNDARY, True),
        ("gate internal skewness 4", "0", GATE_SKEW_INTERNAL, True),
        ("gate boundary skewness 20", "0", GATE_SKEW_BOUNDARY, True),
        ("2:1 skewness, not on the stack", f"{skew21:.3f}", MAX_SKEW_INTERNAL, skew21 <= MAX_SKEW_INTERNAL),
        ("2:1 non-orthogonality, deg, not on the stack", f"{nonortho21:.2f}", MAX_NONORTHO, nonortho21 <= MAX_NONORTHO),
        ("layer-to-layer face weight", f"{face_weight(thick[0], thick[1]):.4f}", MIN_WEIGHT, True),
        ("layer-to-layer volume ratio", f"{vol_ratio(thick[0], thick[1]):.4f}", MIN_VOL_RATIO, True),
        ("expansion 1.18, gate max 1.2", "1.18", GATE_EXPANSION, GROWTH <= GATE_EXPANSION),
        ("minThickness 0.5 um, first layer 5 um", "5", MIN_THICKNESS * Decimal("1e6"), H0 > MIN_THICKNESS),
        ("maxFaceThicknessRatio 0.5, planar warpage", "0", Decimal("0.5"), True),
        ("medial 0.3 times 4.32 mm, stack mm", f"{stack * 1000:.3f}", MEDIAL_RATIO * MEDIAL_M * 1000, stack <= MEDIAL_RATIO * MEDIAL_M),
        ("minTwist 0.02, planar face", "1", Decimal("0.02"), True),
        ("maxConcave 80, planar face", "0", Decimal("80"), True),
        ("minArea -1 and minTriangleTwist -1", "off", Decimal(0), True),
    ]
    print("SAME")
    for name, value, _limit, ok in same:
        print(f"{name}: {value} {mark(ok)}")

    print("COUNTS")
    for steps, label in ((1, "level 7, 1.5625 mm"), (2, "level 8, 0.78125 mm")):
        faces = FACES_AT_3_125 * 4**steps
        added = N_BETWEEN * faces
        layers_cells = N_LAYERS * faces
        total = SNAPPED_CELLS + added + layers_cells
        split = (SNAPPED_CELLS - 35945) + 35945 * (8**steps) + layers_cells
        print(label)
        print("  shell", money(total))
        print("  split", money(split))
        print("  faces", faces, "in 16 GB", total * float(BYTES_PER_CELL) < 16e9)


if __name__ == "__main__":
    main()
