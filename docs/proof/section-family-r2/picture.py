"""The picture for the person who asked: today's root section and the best new one, their pressure curves and three bars.
From the repository root, after the full runs:  py -3.15 docs/proof/section-family-r2/picture.py
Writes picture.svg beside this file. "Best" is the root shape with the least weighted drag of those judged by the whole rule.
"""
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import rule  # noqa: E402
import search  # noqa: E402
import shapes as s  # noqa: E402
import tiers  # noqa: E402

NEW = "drag-16-18"
OLD_C, NEW_C = "#555555", "#d9541e"


def main():
    every = tiers.load(s.OUT / "full-0-x.jsonl")
    pair = [("today", every["today"], OLD_C), ("new", every[NEW], NEW_C)]
    lifts = [s.CL[0][10], s.CL[0][15]]
    rows = s.probe("score", [search.job(0, n, dict(u=r["u"], l=r["l"]), pressure=lifts) for n, r, _ in pair])
    out = ['<svg xmlns="http://www.w3.org/2000/svg" width="1000" height="1090" font-family="Arial, sans-serif" fill="#111">',
           '<rect width="1000" height="1090" fill="#fff"/>']

    def text(x, y, t, size=16, anchor="start", weight="normal", fill="#111"):
        out.append(f'<text x="{x}" y="{y}" font-size="{size}" text-anchor="{anchor}" font-weight="{weight}" fill="{fill}">{t}</text>')

    def path(points, colour, dash=""):
        d = " ".join(f"{'M' if i == 0 else 'L'}{x:.1f},{y:.1f}" for i, (x, y) in enumerate(points))
        out.append(f'<path d="{d}" fill="none" stroke="{colour}" stroke-width="2"{dash}/>')

    text(40, 42, "Root section: no proven gain. The rule says: cannot tell.", 26, weight="bold")
    text(40, 70, "By calculation, not validated. No water or tunnel test. The drag at 20 kn is outside the checked range.", 16)
    text(40, 100, "Grey: today's root.  Orange, dashed: the best new shape found (drag-16-18).", 16)
    text(40, 135, "The two outlines (height drawn one and a half times as large)", 18, weight="bold")
    for (_, r, colour), dash in zip(pair, ("", ' stroke-dasharray="7 4"')):
        for face in ("u", "l"):
            path([(60 + 880 * x, 255 - 880 * 1.5 * y) for x, y in zip(r.get("x", s.X), r[face])], colour, dash)
    for k, (kn, left) in enumerate(((10, 60), (15, 540))):
        text(left, 360, f"Pressure on the section at the lift of {kn} kn", 18, weight="bold")
        text(left, 382, "higher on the page = stronger suction", 13)
        top = max(-c for row in rows for face in ("upper", "lower") for _, c in row["pressure"][k][face])
        scale = 260 / (top + 1.0)
        zero = 660 - 1.0 * scale
        path([(left, zero), (left + 400, zero)], "#cccccc")
        for (_, _, colour), row, dash in zip(pair, rows, ("", ' stroke-dasharray="7 4"')):
            for face in ("upper", "lower"):
                path([(left + 400 * x, zero + c * scale) for x, c in sorted(row["pressure"][k][face])], colour, dash)
        text(left, 682, "nose", 13)
        text(left + 400, 682, "tail", 13, "end")

    def peak(r):
        return r["peaks"][2, "clean"][0]

    def drag(r, m):
        return r["points"][15, 1.0, 2, 0.0][m]

    bars = (("Greatest lift at 10 kn speed", "more is better", [peak(r) for _, r, _ in pair], "{:.2f}"),
            ("Drag at 15 kn, smooth surface", "less is better", [drag(r, "clean") for _, r, _ in pair], "{:.5f}"),
            ("Drag at 15 kn, rough nose", "less is better", [drag(r, "trip") for _, r, _ in pair], "{:.5f}"),
            ("Thickness, % of the width", "more is stiffer", [100 * r["tc"] for _, r, _ in pair], "{:.1f}"))
    text(40, 730, "Side by side", 18, weight="bold")
    for i, (name, sense, values, form) in enumerate(bars):
        y = 765 + 62 * i
        text(40, y + 8, name, 15)
        text(40, y + 27, sense, 12)
        for j, (value, colour) in enumerate(zip(values, (OLD_C, NEW_C))):
            width = 520 * value / max(values)
            out.append(f'<rect x="330" y="{y - 8 + 22 * j}" width="{width:.1f}" height="18" fill="{colour}"/>')
            text(330 + width + 8, y + 6 + 22 * j, form.format(value), 14)
    saved = rule.gains(every["today"], every[NEW])
    text(40, 1040, f"Over all {len(saved)} conditions and methods the new shape saves {min(saved.values()):+.1%} to {max(saved.values()):+.1%} drag.", 15)
    text(40, 1064, "A gain needs more than 6 % at every one of them. It is not reached.", 15)
    out.append("</svg>")
    target = Path(__file__).with_name("picture.svg")
    target.write_text("\n".join(out) + "\n", encoding="utf-8", newline="\n")
    print("wrote", target.name)


if __name__ == "__main__":
    main()
