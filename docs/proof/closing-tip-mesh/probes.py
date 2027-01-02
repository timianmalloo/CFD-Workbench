"""Control wings for the two meshers (step 6, point 3): outlines just under the slope of 0.55 that end in a small flat face.

The present mesher keeps an outline under that slope as drawn. Each wing is the example wing (src/CfdWorkbench.Desktop/Assets/example.foil) with both
rails turned toward each other over the last 15 % of the span, as the wing family's threshold wings turn one of them. The slope is sampled as
the mesher samples it (StructuredWingMesh.MaxOuterPlanformSlope), so a corner radius under a millimetre may stay under it, too.

Run: py -3.15 docs/proof/closing-tip-mesh/probes.py <folder>
"""
from __future__ import annotations

import re
import sys
from pathlib import Path
from typing import Callable

ETAS = [0, 0.1, 0.4, 0.7, 0.8, 0.85, 0.9, 0.95, 1]
EVEN = [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1]
TURN = 0.85


def number(v: float) -> str:
    return f"{v:.4f}".rstrip("0").rstrip(".") or "0"


def curve(text: str, name: str, etas: list[float], value: Callable[[float], float]) -> str:
    pattern = re.compile(re.escape(name) + r" \{ degree 3 knots \[([^\]]*)\] points \[[^\]]*\] ids \[([^\]]*)\]")
    found = pattern.search(text)
    assert found, name
    knots, ids = found.groups()
    if etas is not EVEN:
        inner = [number(sum(etas[i + 1:i + 4]) / 3) for i in range(len(etas) - 4)]
        knots = ", ".join(["0"] * 4 + inner + ["1"] * 4)
        ids = ", ".join(f'"cv-{i}"' for i in range(len(etas)))
    points = ", ".join(f"({number(e)}, {number(value(e))})" for e in etas)
    return text[:found.start()] + f"{name} {{ degree 3 knots [{knots}] points [{points}] ids [{ids}]" + text[found.end():]


def wing(example: str, half: float, root: float, tip: float, leading: float, trailing: float, radius: float, thickness: float) -> str:
    """Lengths in mm. The chord before the turn follows from the tip's and the two slopes."""
    run = (1 - TURN) * half
    before = tip + (leading + trailing) * run
    sweep = 0.25 * max(0.0, root - before)

    def share(e: float) -> float:
        return max(0.0, (min(e, TURN) - 0.1) / (TURN - 0.1))

    def lead(e: float) -> float:
        return sweep * share(e) + leading * max(0.0, e - TURN) * half

    def trail(e: float) -> float:
        return root + (sweep + before - root) * share(e) - trailing * max(0.0, e - TURN) * half

    text = example.replace("half_span 450 mm", f"half_span {number(half)} mm")
    text = curve(text, "leading cv", ETAS, lead)
    text = curve(text, "trailing cv", ETAS, trail)
    text = curve(text, "thickness cv", EVEN, lambda _: thickness)
    if radius > 0:
        text = text.replace('foildsl "4.0"', 'foildsl "4.3"').replace("  dihedral cv", "", 0)
        close = text.index("  }\n", text.index("trailing cv"))
        text = text[:close] + f"    corners {{ leading {number(radius)} trailing {number(radius)} }}\n" + text[close:]
    return text


def main() -> None:
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    root = Path(__file__).resolve().parents[3]
    example = (root / "src/CfdWorkbench.Desktop/Assets/example.foil").read_text(encoding="utf-8")
    # name: half span, root, tip, slope of the leading edge, of the trailing edge, corner radius, thickness
    probes = {
        "both-tip12": (450, 130, 12, 0.54, 0.54, 0, 0.12),
        "both-tip20": (450, 130, 20, 0.54, 0.54, 0, 0.12),
        "both-tip30": (450, 130, 30, 0.54, 0.54, 0, 0.12),
        "both-tip46": (450, 140, 46, 0.54, 0.54, 0, 0.12),
        "both-tip50": (450, 150, 50, 0.54, 0.54, 0, 0.12),
        "lead-tip50": (450, 130, 50, 0.54, 0.10, 0, 0.12),
        "both-tip20-r03": (450, 130, 20, 0.50, 0.50, 0.3, 0.12),
        "both-tip30-r05": (450, 130, 30, 0.45, 0.45, 0.5, 0.12),
        "both-tip50-r03": (450, 150, 50, 0.50, 0.50, 0.3, 0.12),
        "both-tip50-r05": (450, 150, 50, 0.40, 0.40, 0.5, 0.12),
        "long-tip50-r05": (700, 150, 50, 0.40, 0.40, 0.5, 0.12),
        "long-tip50-r08": (700, 150, 50, 0.30, 0.30, 0.8, 0.12),
    }
    for name, lengths in probes.items():
        (out / f"{name}.foil").write_text(wing(example, *lengths), encoding="utf-8", newline="\n")
        print(name, *lengths)


if __name__ == "__main__":
    main()
