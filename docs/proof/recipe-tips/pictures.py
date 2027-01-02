"""Draws the eight recipe outlines as the product draws them before and after this step, as one SVG sheet.

usage: pictures.py <points.tsv> <sheet.svg> [name=title ...]   with names: those wings, all at one scale
          (points.tsv: `measure points <wings before> <wings after> <points.tsv>`)
"""
import csv
import pathlib
import sys

W, H = 940, 600
BLUE, GREY, INK, SOFT = "#0b5cad", "#6f6f6f", "#1a1a1a", "#555"
RECIPES = {"Tapered": "Tapered", "Elliptical": "Elliptical", "Bell": "Bell", "ReflexHighAspect": "Reflex, high aspect", "LowSweepHighCamber": "Low sweep, high camber",
           "SweptInflectedSurf": "Swept", "StraightMedian": "Straight median", "MoustacheSurf": "Moustache"}
RED = "#b3261e"


def text(x, y, s, size=13, fill=INK, anchor="start", weight="400"):
    return f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" fill="{fill}" text-anchor="{anchor}" font-weight="{weight}">{s}</text>'


def line(x1, y1, x2, y2, colour=INK, width=1.0, dash=""):
    return f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{colour}" stroke-width="{width}"{f" stroke-dasharray=\"{dash}\"" if dash else ""}/>'


def area(o):
    return sum((b[0] - a[0]) * 0.5 * (b[2] - b[1] + a[2] - a[1]) for a, b in zip(o, o[1:])) / 100


def path(o, sx, sy, most):
    """Out along the leading edge, over the tip, back along the trailing edge, for the part up to `most` mm inboard."""
    part = [p for p in o if p[0] <= most]
    after = next((p for p in o if p[0] > most), None)
    if after:
        last = part[-1]
        f = (most - last[0]) / (after[0] - last[0])
        part.append((most, last[1] + f * (after[1] - last[1]), last[2] + f * (after[2] - last[2])))
    way = [(p[0], p[1]) for p in reversed(part)] + [(p[0], p[2]) for p in part]
    return "M" + "L".join(f"{sx(y):.2f} {sy(x):.2f}" for y, x in way)


def panel(title, today, turned, most_k=5.6):
    half = today[-1][0]
    root0, root1 = today[-1][2] - today[-1][1], turned[-1][2] - turned[-1][1]
    # All chords grow by one share, so that the area stays. The turn is what is left when that share is taken out.
    share = root1 / root0
    off = [(a[0], max(abs(share * a[1] - b[1]), abs(share * a[2] - b[2]))) for a, b in zip(today, turned)]
    # Where the turn starts is read off the chord: the sweep is no chord and does not grow with them.
    changed = max((a[0] for a, b in zip(today, turned) if abs(share * (a[2] - a[1]) - (b[2] - b[1])) > 0.2), default=0)
    most = max(d for _, d in off)
    a0, a1 = area(today), area(turned)
    tip0, tip1 = today[0][2] - today[0][1], turned[0][2] - turned[0][1]
    s = [f'<rect x="0.5" y="0.5" width="{W - 1}" height="{H - 1}" fill="#fff" stroke="#d0d0d0"/>', text(24, 34, title, 21, weight="600")]

    # The whole half wing, small.
    k = 0.72
    left, top = 62, 96
    sx, sy = (lambda y: left + (half - y) * k), (lambda x: top + x * k)
    deep = max(p[2] for p in today)
    s.append(text(24, 64, "The whole half wing", 13, SOFT))
    s.append(f'<path d="{path(turned, sx, sy, half)}" fill="#eef4fb" stroke="{BLUE}" stroke-width="2.2" stroke-linejoin="round"/>')
    s.append(f'<path d="{path(today, sx, sy, half)}" fill="none" stroke="{GREY}" stroke-width="0.9"/>')
    s.append(line(sx(half), sy(0), sx(half), sy(deep), SOFT, 0.8, "3 3"))
    base = sy(deep) + 16
    s.append(line(sx(half), base, sx(0), base))
    for v in (0, 100, 200, 300, 400):
        s += [line(left + v * k, base, left + v * k, base + 5), text(left + v * k, base + 18, str(v), 11, SOFT, "middle")]
    s.append(text(sx(half / 2), base + 34, "mm from the middle of the wing", 11, SOFT, "middle"))
    s.append(line(left - 12, sy(0), left - 12, sy(100)))
    for v in (0, 50, 100):
        s += [line(left - 17, sy(v), left - 12, sy(v)), text(left - 20, sy(v) + 4, str(v), 11, SOFT, "end")]
    low, high = min(p[1] for p in today if p[0] <= 60), max(p[2] for p in today if p[0] <= 60)
    s.append(f'<rect x="{sx(60):.1f}" y="{sy(low) - 4:.1f}" width="{60 * k + 5:.1f}" height="{(high - low) * k + 8:.1f}" fill="none" stroke="{INK}" stroke-width="0.9" stroke-dasharray="4 3"/>')
    s.append(text(left, 84, "front of the wing at the top; the box is the large picture", 11, SOFT))

    # The legend.
    y = 292
    s += [line(62, y, 96, y, BLUE, 2.8), text(104, y + 4, "after"), line(62, y + 24, 96, y + 24, GREY, 1.2), text(104, y + 28, "before"),
          f'<rect x="62" y="{y + 40}" width="34" height="14" fill="#f6c9a8"/>', text(104, y + 52, "what goes or comes")]

    # The outer 60 mm, large, at one scale for both directions.
    K = most_k
    x0, y0 = 510, 92
    low5, high5 = int(low // 10) * 10, int(-(-high // 10)) * 10
    K = min(K, 352 / (high5 - low5))
    tx, ty = (lambda v: x0 + (60 - v) * K), (lambda v: y0 + (v - low5) * K)
    bottom = ty(high5)
    s.append(text(x0, 64, f"The outer 60 mm, {K / k:.1f} times larger", 13, SOFT))
    for v in range(0, 61, 10):
        s += [line(tx(v), y0, tx(v), bottom, "#ececec"), line(tx(v), bottom, tx(v), bottom + 5), text(tx(v), bottom + 18, str(v), 11, SOFT, "middle")]
    for v in range(low5, high5 + 1, 10):
        s += [line(x0, ty(v), tx(0), ty(v), "#ececec"), line(x0 - 5, ty(v), x0, ty(v)), text(x0 - 9, ty(v) + 4, str(v), 11, SOFT, "end")]
    s += [line(x0, bottom, tx(0), bottom), line(x0, y0, x0, bottom), text(tx(30), bottom + 35, "mm inward from the tip", 11, SOFT, "middle")]
    mid = (y0 + bottom) / 2
    s.append(f'<text x="{x0 - 38}" y="{mid:.1f}" font-size="11" fill="{SOFT}" text-anchor="middle" transform="rotate(-90 {x0 - 38} {mid:.1f})">mm behind the front of the root</text>')
    one, two = path(today, tx, ty, 60), path(turned, tx, ty, 60)
    s.append(f'<path d="{one}Z{two}Z" fill="#f6c9a8" fill-rule="evenodd"/>')
    s.append(f'<path d="{two}" fill="none" stroke="{BLUE}" stroke-width="3" stroke-linejoin="round"/>')
    s.append(f'<path d="{one}" fill="none" stroke="{GREY}" stroke-width="1.3" stroke-linejoin="round"/>')
    s.append(line(tx(changed), y0 - 8, tx(changed), bottom, RED, 1.4, "6 4"))
    far = changed > 20
    s.append(text(tx(changed) + (6 if far else 0), y0 - 12, f"the change starts {changed:.0f} mm in" + (" and reaches the tip" if far else ""), 12, RED, "start" if far else "end", "600"))
    # Labels inside the wing, each with a short line to its curve.
    inside = [(name_, o, c, at, leading) for name_, o, c, at, leading in (("after", turned, BLUE, 4.0, True), ("before", today, GREY, 1.0, False))]
    for label, o, colour, at, leading in inside:
        p = min(o, key=lambda q: abs(q[0] - at))
        px, py = tx(p[0]), ty(p[1] if leading else p[2])
        if label == "before":
            qx, qy = tx(0) + 12, min(py + 22, bottom - 4)
            s += [line(px, py, qx, qy - 4, colour), text(qx + 3, qy, label, 12, colour, weight="600")]
        else:
            qx, qy = tx(15), (py + ty(turned[0][2])) / 2
            s += [line(px, py, qx + 4, qy - 5, colour), text(qx, qy, label, 12, colour, "end", "600")]

    # The words.
    y = 528
    s.append(line(24, y - 22, W - 24, y - 22, "#d0d0d0"))
    rows = [
        ("Tip", f"both edges move by up to {most:.1f} mm over the outer {changed:.0f} mm; the flat end goes from {tip0:.1f} to {tip1:.1f} mm"),
        ("Inboard", f"all chords {100 * (share - 1):+.2f} %: the root chord goes from {root0:.1f} to {root1:.1f} mm".replace("-", "\u2212")),
        ("Area and span", f"{2 * a0:.1f} and {2 * a1:.1f} cm2; {2 * half:.1f} and {2 * turned[-1][0]:.1f} mm"),
    ]
    for n, (head, body) in enumerate(rows):
        s += [text(24, y + 24 * n, head, 14, weight="600"), text(136, y + 24 * n, body, 14)]
    return "\n".join(s)


def svg(width, height, body):
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" width="{width}" height="{height}" font-family="Segoe UI, Arial, sans-serif"><rect width="100%" height="100%" fill="#fff"/>\n{body}\n</svg>\n'


def main():
    outlines = {}
    named = dict(a.split("=", 1) for a in sys.argv[3:])
    with open(sys.argv[1], encoding="utf-8") as f:
        for r in csv.DictReader(f, delimiter="\t"):
            outlines.setdefault(r["recipe"], {}).setdefault(r["line"], []).append((float(r["inboard_mm"]), float(r["leading_mm"]), float(r["trailing_mm"])))
    sheet = [text(24, 44, "The eight recipe outlines, before and after", 28, weight="600"),
             text(24, 72, "New wings for one brief, seen from above, true scale within each picture. Drawn from the files that the program makes.", 16, SOFT)]
    scale = 5.6
    if named:
        sheet[:2] = [text(24, 44, "Downwind wings with a wide drawn tip, before and after", 28, weight="600"),
                     text(24, 72, "New wings seen from above, all pictures at one scale. The flat end stays wider than on the eight outlines. Drawn from the files that the program makes.", 16, SOFT)]
        spans = [[v for p in o["before"] if p[0] <= 60 for v in p[1:]] for o in outlines.values()]
        scale = min(352 / (10 * (-(-max(s) // 10)) - 10 * (min(s) // 10)) for s in spans)
    titles = named or RECIPES
    for n, name in enumerate(titles):
        sheet.append(f'<g transform="translate({20 + n % 2 * (W + 20)} {92 + n // 2 * (H + 20)})">\n{panel(titles[name], outlines[name]["before"], outlines[name]["after"], scale)}\n</g>')
    pathlib.Path(sys.argv[2]).write_text(svg(2 * W + 60, 92 + (len(titles) + 1) // 2 * (H + 20), "\n".join(sheet)), encoding="utf-8", newline="\n")


main()
