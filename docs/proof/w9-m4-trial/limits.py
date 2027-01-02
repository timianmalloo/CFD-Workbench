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
        ("minTwist 0.02, planar face", "1", Decimal("0.02"), True),
        ("maxConcave 80, planar face", "0", Decimal("80"), True),
        ("minArea -1 and minTriangleTwist -1", "off", Decimal(0), True),
    ]
    print("SAME")
    for name, value, _limit, ok in same:
        print(f"{name}: {value} {mark(ok)}")

    print("COUNTS")
    for steps, label in (
        (1, "level 7, 1.5625 mm"),
        (2, "level 8, 0.78125 mm"),
        (3, "level 9, 0.390625 mm"),
        (4, "level 10, 0.1953125 mm"),
    ):
        faces = FACES_AT_3_125 * 4**steps
        added = N_BETWEEN * faces
        layers_cells = N_LAYERS * faces
        total = SNAPPED_CELLS + added + layers_cells
        split = (SNAPPED_CELLS - 35945) + 35945 * (8**steps) + layers_cells
        print(label)
        print("  shell", money(total))
        print("  split", money(split))
        print("  faces", faces, "in 16 GB", total * float(BYTES_PER_CELL) < 16e9)

    edge_report()


def edge_report() -> None:
    """Base, corners, nose and tip edge. Prints the figures result.md cites."""
    import math

    h0 = 5e-6
    growth = 1.18
    levels = {7: 0.2 / 128, 8: 0.2 / 256, 9: 0.2 / 512, 10: 0.2 / 1024}

    def thick(n, first=h0):
        return [first * growth**i for i in range(n)]

    full = thick(20)
    print("EDGE")
    print(f"stack20_mm {sum(full)*1e3:.4f} last_mm {full[-1]*1e3:.4f} ten_mm {sum(full[:10])*1e3:.4f}")

    nose = _nose_radius()
    print(
        f"nose_tip_mm {nose['tip_mm']:.3f} nose_tip_normal_mm {nose['tip_normal_mm']:.3f} "
        f"root_mm {nose['root_mm']:.3f}"
    )
    last12 = h0 * growth**11
    print(f"last_of_12_mm {last12*1e3:.4f}")
    for level, a in levels.items():
        worst = _wall_det(full[0] / a)
        for h in full[1:]:
            worst = min(worst, _internal_det(h / a))
        pyr = a * a * full[0] / 6
        w20 = full[-1] / (full[-1] + a)
        w12 = last12 / (last12 + a)
        turn = _turn_worst(a, full, 90.0)
        turn12 = _turn_worst(a, thick(12), 90.0)
        print(
            f"L{level} a_mm {a*1e3:.4f} det20 {worst:.3e} pyr {pyr:.3e} "
            f"w20 {w20:.4f} w12 {w12:.4f} "
            f"corner20_nonortho {turn['nonortho']:.2f} skew {turn['skew_d']:.3f} "
            f"corner12_nonortho {turn12['nonortho']:.2f} skew {turn12['skew_d']:.3f} "
            f"corner12_weight {turn12['weight']:.4f} corner12_pyr {turn12['pyramid']:.3e} "
            f"corner12_tet {turn12['tet']:.3e}"
        )
        if a < 2 * nose["tip_normal_m"]:
            phi = math.degrees(2 * math.asin(a / (2 * nose["tip_normal_m"])))
        else:
            phi = 180.0
        nose_turn = _turn_worst(a, full, phi)
        print(
            f"  nose_phi {phi:.2f} nonortho {nose_turn['nonortho']:.2f} "
            f"skew {nose_turn['skew_d']:.3f} weight {nose_turn['weight']:.4f} "
            f"pyr {nose_turn['pyramid']:.3e} tet {nose_turn['tet']:.3e}"
        )

    for level, a in levels.items():
        print(f"vol12 L{level} {last12 / a:.4f}")
    flat = _turn_worst(levels[9], thick(2), 0.1)
    print(f"flatish_0.1deg nonortho {flat['nonortho']:.3f} skew_d {flat['skew_d']:.6f}")
    _t1_count(levels, full, nose)


def _wall_det(r: float) -> float:
    return (62500.0 / 8.0) * r**4 / (1.0 + 4.0 * r) ** 6


def _internal_det(r: float) -> float:
    return 729.0 * r**4 / (1.0 + 2.0 * r) ** 6


def _nose_radius() -> dict[str, float]:
    import math

    knots = [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1]
    upper = [
        (0.0, 0.0), (0.0, 0.025), (0.15, 0.055), (0.35, 0.065),
        (0.55, 0.05), (0.75, 0.03), (0.9, 0.01), (1.0, 0.0),
    ]

    def at(t: float) -> tuple[float, float]:
        return _de_boor(5, knots, upper, t)

    ymax = max(at(i / 20000)[1] for i in range(20001))
    # Placement scales ordinates by thickness / max(upper-lower). The section is symmetric.
    scale_y = 0.12 / (2 * ymax)

    def kappa(t: float) -> float:
        eps = 1e-7
        p0, p1, p2 = at(t - eps), at(t), at(t + eps)
        x1 = (p2[0] - p0[0]) / (2 * eps)
        y1 = (p2[1] - p0[1]) / (2 * eps) * scale_y
        x2 = (p2[0] - 2 * p1[0] + p0[0]) / eps**2
        y2 = (p2[1] - 2 * p1[1] + p0[1]) / eps**2 * scale_y
        speed = math.hypot(x1, y1)
        return abs(x1 * y2 - y1 * x2) / speed**3

    rho_per_chord = 1 / kappa(1e-6)
    sweep = math.atan(0.040 / 0.450)
    tip = rho_per_chord * 0.072
    return {
        "scale_y": scale_y,
        "tip_mm": tip * 1e3,
        "tip_normal_mm": tip * math.cos(sweep) * 1e3,
        "tip_normal_m": tip * math.cos(sweep),
        "root_mm": rho_per_chord * 0.120 * 1e3,
    }


def _de_boor(degree: int, knots: list[float], ctrl: list[tuple[float, float]], t: float):
    n = len(ctrl) - 1
    if t <= knots[degree]:
        span = degree
    elif t >= knots[n + 1]:
        span = n
    else:
        span = degree
        while not (knots[span] <= t < knots[span + 1]):
            span += 1
    d = [ctrl[j] for j in range(span - degree, span + 1)]
    for r in range(1, degree + 1):
        for j in range(degree, r - 1, -1):
            i = span - degree + j
            den = knots[i + degree - r + 1] - knots[i]
            alf = 0.0 if den == 0 else (t - knots[i]) / den
            d[j] = tuple((1 - alf) * d[j - 1][k] + alf * d[j][k] for k in range(2))
    return d[degree]


def _nose_arc(chord: float, scale_y: float, r_cut: float) -> float:
    """Arc on one side, ahead of mid-chord, whose local radius is under r_cut."""
    import math

    knots = [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1]
    upper = [
        (0.0, 0.0), (0.0, 0.025), (0.15, 0.055), (0.35, 0.065),
        (0.55, 0.05), (0.75, 0.03), (0.9, 0.01), (1.0, 0.0),
    ]
    arc = 0.0
    prev = _de_boor(5, knots, upper, 0.0)
    for i in range(1, 20001):
        t = i / 20000
        p = _de_boor(5, knots, upper, t)
        ds = math.hypot((p[0] - prev[0]) * chord, (p[1] - prev[1]) * scale_y * chord)
        if 0.5 * (prev[0] + p[0]) < 0.5:
            eps = 1e-6
            p0, p1, p2 = _de_boor(5, knots, upper, t - eps), p, _de_boor(5, knots, upper, min(1.0, t + eps))
            x1 = (p2[0] - p0[0]) / (2 * eps)
            y1 = (p2[1] - p0[1]) / (2 * eps) * scale_y
            x2 = (p2[0] - 2 * p1[0] + p0[0]) / eps**2
            y2 = (p2[1] - 2 * p1[1] + p0[1]) / eps**2 * scale_y
            speed = math.hypot(x1, y1)
            kappa = abs(x1 * y2 - y1 * x2) / speed**3 if speed else 0.0
            radius = (1 / kappa) * chord if kappa else 1e9
            if radius < r_cut:
                arc += ds
        prev = p
    return arc


def _t1_count(levels: dict[int, float], full: list[float], nose: dict[str, float]) -> None:
    """Cells for T1. Protocol shell through level 7, edge bands 8-10, nose arc at level 8.

    Overlap of the nose shell and the edge tube is left in, as the protocol count is.
    The level-8 arc is where a level-7 cell turns more than the tip does at level 8.
    """
    import math

    a7 = levels[7]
    phi8 = math.degrees(2 * math.asin(levels[8] / (2 * nose["tip_normal_m"])))
    r_cut = a7 / (2 * math.sin(math.radians(phi8 / 2)))
    arc_root = _nose_arc(0.120, nose["scale_y"], r_cut)
    arc_tip = _nose_arc(0.072, nose["scale_y"], r_cut)
    nose_area = 0.450 * (arc_root + arc_tip)

    dx0 = 0.20
    nbuf = 3
    x_len, y_len, z_len = 4.44, 3.15, 2.88
    nx = max(12, round(x_len / (0.05 * 4)))
    ny = max(6, round(y_len / (0.05 * 4)))
    nz = max(10, round(z_len / (0.05 * 4)))
    plan = (0.120 + 0.072) / 2 * 0.450
    tip_cap = 0.60 * 0.072 * (0.12 * 0.072)
    te = math.hypot(0.008, 0.450)
    area = 2.05 * plan + tip_cap + 0.00040 * te
    box = (0.120 + 5.5 * 0.120) * (0.450 + 0.120) * (2 * (0.012 + 1.5 * 0.120))
    box_area = 2 * (
        (0.120 + 5.5 * 0.120) * (0.450 + 0.120)
        + (0.120 + 5.5 * 0.120) * (2 * (0.012 + 1.5 * 0.120))
        + (0.450 + 0.120) * (2 * (0.012 + 1.5 * 0.120))
    )
    edge_len = 2 * te + 2.05 * 0.072 + 2.05 * 0.120
    exposed = 3 * te + 2 * (2.05 * 0.072) + 2.05 * 0.120
    cross = (2 * nbuf + 1) * (nbuf + 1)

    def dx(level: int) -> float:
        return dx0 / 2**level

    shells = {level: area * nbuf / dx(level) ** 2 for level in range(1, 8)}
    shells[1] += box_area * nbuf / dx(1) ** 2
    nose_shell = nose_area * nbuf / dx(8) ** 2
    bands = {level: edge_len / dx(level) * cross for level in range(8, 11)}
    ring_area = sum(exposed * nbuf * dx(level) for level in range(8, 11))
    faces7 = max(0.0, area - ring_area - nose_area) / dx(7) ** 2
    faces8 = nose_area / dx(8) ** 2
    ring_faces = sum(exposed * nbuf / dx(level) for level in range(8, 11))
    cast = nx * ny * nz + box / dx(2) ** 3 + sum(shells.values()) + nose_shell + sum(bands.values())
    layers = 20 * (faces7 + faces8 + ring_faces)
    cells = cast + layers
    gib = cells * float(BYTES_PER_CELL) / 1e9
    # Protocol scale: 238 s at 374,422 cells and 1,628 s at 1,059,695, cells to that power.
    exponent = math.log(1628 / 238) / math.log(1_059_695 / 374_422)
    seconds = 238 * (cells / 374_422) ** exponent
    print("T1")
    print(
        f"phi8_deg {phi8:.2f} r_cut_mm {r_cut*1e3:.3f} "
        f"nose_area_m2 {nose_area:.6f} fraction {nose_area/float(AREA_M2):.4%}"
    )
    print(
        f"cells {cells:.0f} GB {gib:.2f} seconds {seconds:.0f} "
        f"exponent {exponent:.3f} under_8000s {seconds < 8000} under_8e6 {cells < 8_000_000} "
        f"under_14GB {gib < 14}"
    )
    print(f"cast {cast:.0f} layers {layers:.0f} faces7 {faces7:.0f} faces8 {faces8:.0f} ring_faces {ring_faces:.0f}")
    # Snap shell the result page already published, plus the protocol edge increment.
    shell7 = SNAPPED_CELLS + 23 * FACES_AT_3_125 * 4
    edge = (391_121 + 1_237_913) - (43_363 + 182_504)
    snap_nose = 72 * (nose_area / a7**2)
    print(f"snap_shell7 {shell7} edge_increment {edge} snap_nose {snap_nose:.0f} snap_sum {shell7 + edge + snap_nose:.0f}")


def _turn_worst(a: float, layers: list[float], turn_deg: float) -> dict[str, float]:
    import math

    spans = [0.0]
    for h in layers:
        spans.append(spans[-1] + h)
    worst = {"nonortho": 0.0, "skew_d": 0.0, "weight": 1.0, "pyramid": 1e9, "tet": 1.0}

    def cell(s_in, s_out, on_base: bool):
        return _layer_cell(a, s_in, s_out, turn_deg, on_base)

    for i, _h in enumerate(layers):
        wall = cell(spans[i], spans[i + 1], False)
        other = cell(spans[i], spans[i + 1], True)
        no, sk, w = _pair(wall, other, 5)
        worst["nonortho"] = max(worst["nonortho"], no)
        worst["skew_d"] = max(worst["skew_d"], sk)
        if w == w:
            worst["weight"] = min(worst["weight"], w)
        if i + 1 < len(layers):
            nxt = cell(spans[i + 1], spans[i + 2], False)
            no, sk, w = _pair(wall, nxt, 1)
            worst["nonortho"] = max(worst["nonortho"], no)
            worst["skew_d"] = max(worst["skew_d"], sk)
            if w == w:
                worst["weight"] = min(worst["weight"], w)
        worst["pyramid"] = min(worst["pyramid"], wall["pyramid"])
        worst["tet"] = min(worst["tet"], wall["tet"])
    return worst


def _layer_cell(a: float, s_in: float, s_out: float, turn_deg: float, on_base: bool):
    import math

    phi = math.radians(turn_deg)
    n_a = (0.0, 0.0, 1.0)
    n_b = (math.sin(phi), 0.0, math.cos(phi))
    n_p = _vnorm(_vadd(n_a, n_b))
    t_away = (math.cos(phi), 0.0, -math.sin(phi))

    def ring(s):
        if not on_base:
            away0 = _vadd((-a, 0.0, 0.0), _vmul(n_a, s))
            away1 = _vadd((-a, a, 0.0), _vmul(n_a, s))
        else:
            away0 = _vadd(_vmul(t_away, a), _vmul(n_b, s))
            away1 = (away0[0], a, away0[2])
        corn = _vmul(n_p, s)
        return [away0, away1, (corn[0], a, corn[2]), (corn[0], 0.0, corn[2])]

    pts = ring(s_in) + ring(s_out)
    faces = [
        [pts[0], pts[1], pts[2], pts[3]],
        [pts[4], pts[5], pts[6], pts[7]],
        [pts[0], pts[3], pts[7], pts[4]],
        [pts[1], pts[2], pts[6], pts[5]],
        [pts[0], pts[1], pts[5], pts[4]],
        [pts[3], pts[2], pts[6], pts[7]],
    ]
    geoms = [_face(f) for f in faces]
    cc = tuple(sum(p[i] for p in pts) / 8 for i in range(3))
    outward = []
    for fc, s in geoms:
        if _dot(s, _vsub(fc, cc)) < 0:
            s = _vmul(s, -1.0)
        outward.append((fc, s))
    pyramids = [_dot(s, _vsub(fc, cc)) / 3 for fc, s in outward]
    tet = min(_face_tets(f, cc) for f in faces)
    return {"cc": cc, "faces": outward, "raw": faces, "pyramid": min(pyramids), "tet": tet}


def _pair(own, nei, index: int):
    import math

    fc, s = own["faces"][index]
    d = _vsub(nei["cc"], own["cc"])
    sd = _dot(s, d)
    cosang = max(-1.0, min(1.0, sd / (_vmag(s) * _vmag(d) + 1e-30)))
    nonortho = math.degrees(math.acos(cosang))
    cpf = _vsub(fc, own["cc"])
    sv = _vsub(cpf, _vmul(d, _dot(s, cpf) / (sd if abs(sd) > 1e-30 else 1e-30)))
    skew = _vmag(sv) / (_vmag(d) + 1e-30)
    nf = _vmul(s, 1.0 / (_vmag(s) + 1e-30))
    if _dot(nf, d) < 0:
        nf = _vmul(nf, -1.0)
    d_own = _dot(_vsub(fc, own["cc"]), nf)
    d_nei = _dot(_vsub(nei["cc"], fc), nf)
    weight = min(d_own, d_nei) / (d_own + d_nei) if d_own > 0 and d_nei > 0 else float("nan")
    return nonortho, skew, weight


def _face(pts):
    c = tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))
    s = (0.0, 0.0, 0.0)
    for i, p in enumerate(pts):
        s = _vadd(s, _cross(_vsub(p, c), _vsub(pts[(i + 1) % len(pts)], c)))
    return c, _vmul(s, 0.5)


def _face_tets(pts, cc) -> float:
    c, _ = _face(pts)
    return min(_tet(c, p, pts[(i + 1) % len(pts)], cc) for i, p in enumerate(pts))


def _tet(p1, p2, p3, p4) -> float:
    import math

    aa, bb, cc = _vsub(p1, p4), _vsub(p2, p4), _vsub(p3, p4)
    triple = _dot(aa, _cross(bb, cc))
    if abs(triple) < 1e-30:
        return 0.0
    volume = abs(triple) / 6
    numer = _vmag(tuple(
        _dot(aa, aa) * _cross(bb, cc)[i]
        + _dot(bb, bb) * _cross(cc, aa)[i]
        + _dot(cc, cc) * _cross(aa, bb)[i]
        for i in range(3)
    ))
    radius = numer / (2 * abs(triple))
    return volume / (8 * math.sqrt(3) / 27 * radius**3)


def _vadd(u, v):
    return (u[0] + v[0], u[1] + v[1], u[2] + v[2])


def _vsub(u, v):
    return (u[0] - v[0], u[1] - v[1], u[2] - v[2])


def _vmul(u, s):
    return (u[0] * s, u[1] * s, u[2] * s)


def _dot(u, v):
    return u[0] * v[0] + u[1] * v[1] + u[2] * v[2]


def _cross(u, v):
    return (
        u[1] * v[2] - u[2] * v[1],
        u[2] * v[0] - u[0] * v[2],
        u[0] * v[1] - u[1] * v[0],
    )


def _vmag(u):
    return _dot(u, u) ** 0.5


def _vnorm(u):
    return _vmul(u, 1 / _vmag(u))


if __name__ == "__main__":
    main()
