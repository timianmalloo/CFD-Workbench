"""The Trefftz sum of the product on closed-form loads (stdlib only): py -3.15 docs/proof/xs-r13-lattice-floor/closed.py

The load is exact, so what is left is the error of the sum itself. Span from -1 to 1, V = rho = 1.
A load of sines, G = sum a_k sin(k t) with y = -cos(t), has the drag pi/8 * sum k a_k^2 and the lift pi/2 * a_1.
"""

import math

LOADS = {"ellipse": {1: 1.0}, "with a third sine, +10 %": {1: 1.0, 3: 0.1}, "with a third sine, -10 %": {1: 1.0, 3: -0.1}, "third and fifth": {1: 1.0, 3: -0.08, 5: 0.04}}


def edges(n):
    """The span edges of the product: cosine, n strips on each half."""
    return [-math.cos(math.pi * i / (2 * n)) for i in range(2 * n + 1)]


def load(a, y):
    t = math.acos(max(-1.0, min(1.0, -y)))
    return sum(c * math.sin(k * t) for k, c in a.items())


def downwash(y, g, e):
    return sum(v / (2 * math.pi) * (1 / (y - b) - 1 / (y - a)) for v, a, b in zip(g, e, e[1:]))


def drag(g, e, places):
    return 0.5 * sum(v * -downwash(p, g, e) * (b - a) for v, p, a, b in zip(g, places, e, e[1:]))


def sines(g, e):
    """The drag of the sine series that is fitted to the strip loads: each a_k by the sum over the strips, up to the number of strips."""
    n = len(g)
    t = [math.acos(max(-1.0, min(1.0, -(a + b) / 2))) for a, b in zip(e, e[1:])]
    mid = [math.pi * (i + 0.5) / n for i in range(n)]
    return t, mid


def main():
    for name, a in LOADS.items():
        exact, lift = math.pi / 8 * sum(k * c * c for k, c in a.items()), math.pi / 2 * a[1]
        print(name)
        for n in (32, 64, 128, 256):
            e = edges(n)
            middle = [(p + q) / 2 for p, q in zip(e, e[1:])]
            angle = [-math.cos(math.pi * (i + 0.5) / (2 * n)) for i in range(2 * n)]
            at_middle, at_angle = [load(a, y) for y in middle], [load(a, y) for y in angle]
            cells = []
            for g in (at_middle, at_angle):
                own = sum(v * (q - p) for v, p, q in zip(g, e, e[1:]))
                for places in (middle, angle):
                    cells.append(f"{100 * (drag(g, e, places) / exact - 1):+.3f} ({100 * (drag(g, e, places) / exact * (lift / own) ** 2 - 1):+.3f})")
            print(f"  {n:4d} strips: drag, and drag at equal lift, % off; load at the middle: wash at the middle {cells[0]}, at the middle angle {cells[1]}; load at the middle angle: {cells[2]}, {cells[3]}")


if __name__ == "__main__":
    main()
