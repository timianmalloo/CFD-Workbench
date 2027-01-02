"""What SU2 8.5.0 computes from a .su2 mesh, again and offline: the cosines of its edges and its sub-volumes.

box FILE [--turn] [--fold]         writes a plain hexahedral box, upright or turned, or with one planted fold
cut FILE OUT LOW HIGH              writes the spanwise piece between two values of y, in metres
measure FILE [--points CSV ...]    CSV: SU2's points.csv of run.sh, with the angle and the rank of each node
part FILE K PARTS FOLDER           a large mesh in parts of a few minutes, one process each; then
together FOLDER [NAME=VOLUME,ELEMENTS ...]  adds them, and sets them against what a run on several ranks printed
"""
import argparse
from array import array
from collections import Counter, defaultdict
import csv
from fractions import Fraction
import json
import math
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent.parent/'su2-wing-mesh'))
from wing import FACES, NAMES, field, require

NAMES = NAMES | {9: 'quad'}
# Distance of an element's centre from the box around the wing, in metres.
BINS = (1e-9, .01, .1, .5, 1, math.inf)


def box(path, turn, fold):
    """A 7 x 6 x 5 box with steps that are no binary fractions. Fold: one inner node is pushed through its neighbour."""
    n = (7, 6, 5)
    a, b = (.3, .5) if turn else (0., 0.)
    ca, sa, cb, sb = math.cos(a), math.sin(a), math.cos(b), math.sin(b)

    def at(i, j, k):
        return i+(n[0]+1)*(j+(n[1]+1)*k)

    sides = defaultdict(list)
    for axis in range(3):
        u, v = [d for d in range(3) if d != axis]
        for end in (0, n[axis]):
            name = {(1, 0): 'symmetry', (2, 0): 'wing'}.get((axis, end), 'farfield')
            for p in range(n[u]):
                for q in range(n[v]):
                    quad = []
                    for s, t in ((0, 0), (1, 0), (1, 1), (0, 1)):
                        c = [0, 0, 0]
                        c[axis], c[u], c[v] = end, p+s, q+t
                        quad.append(at(*c))
                    sides[name].append(quad)
    with path.open('x', encoding='ascii', newline='\n') as out:
        out.write(f'NDIME= 3\nNELEM= {math.prod(n)}\n')
        for k in range(n[2]):
            for j in range(n[1]):
                for i in range(n[0]):
                    ring = [(i, j), (i+1, j), (i+1, j+1), (i, j+1)]
                    out.write('12 '+' '.join(str(at(*p, k+u)) for u in (0, 1) for p in ring)+'\n')
        out.write(f'NPOIN= {math.prod(v+1 for v in n)}\n')
        for k in range(n[2]+1):
            for j in range(n[1]+1):
                for i in range(n[0]+1):
                    x, y, z = .1*i+(.15 if fold and (i, j, k) == (3, 3, 2) else 0.), .07*j, .03*k
                    x, y = ca*x-sa*y, sa*x+ca*y
                    x, z = cb*x+sb*z, -sb*x+cb*z
                    out.write(f'{x} {y} {z} {at(i, j, k)}\n')
        out.write(f'NMARK= {len(sides)}\n')
        for name, quads in sides.items():
            out.write(f'MARKER_TAG= {name}\nMARKER_ELEMS= {len(quads)}\n')
            for quad in quads:
                out.write('9 '+' '.join(map(str, quad))+'\n')


class Su2:
    def __init__(self, path):
        self.code, self.start, self.ids = array('B'), array('Q', [0]), array('I')
        self.markers = {}
        with path.open(encoding='ascii') as f:
            self.dim = int(field(f, 'NDIME'))
            for _ in range(int(field(f, 'NELEM'))):
                code, *ids = map(int, f.readline().split())
                if self.dim == 2:
                    ids = ids[:4]  # in case of an element number at the end
                self.code.append(code)
                self.ids.extend(ids)
                self.start.append(len(self.ids))
            self.n = int(field(f, 'NPOIN'))
            self.x = [array('d') for _ in range(3)]
            for _ in range(self.n):
                row = f.readline().split()
                for d in range(3):
                    self.x[d].append(float(row[d]) if d < self.dim else 0.)
            for _ in range(int(field(f, 'NMARK'))):
                name, count = field(f, 'MARKER_TAG').strip(), int(field(f, 'MARKER_ELEMS'))
                self.markers[name] = [tuple(map(int, f.readline().split()[1:])) for _ in range(count)]

    def element(self, e):
        return self.ids[self.start[e]:self.start[e+1]]

    def point(self, i, number=float):
        return tuple(number(a[i]) for a in self.x)


def facelets(code, p):
    """SU2's split of one element: for each edge of each face the two corners and SetNodes_Coord's normal from a to b.
    The sub-volume at either corner is |(b - a) . normal| / 6: the same as CEdge::GetVolume, whose edge point is the middle."""
    n = len(p)
    cx, cy, cz = (sum(q[d] for q in p)/n for d in range(3))
    for face in FACES[code]:
        m = len(face)
        fx, fy, fz = (sum(p[v][d] for v in face)/m for d in range(3))
        for s, a in enumerate(face):
            b = face[(s+1) % m]
            (ax, ay, az), (bx, by, bz) = p[a], p[b]
            ex, ey, ez = (ax+bx)/2, (ay+by)/2, (az+bz)/2
            ux, uy, uz, vx, vy, vz = fx-ex, fy-ey, fz-ez, cx-ex, cy-ey, cz-ez
            nx, ny, nz = (vy*uz-vz*uy)/2, (vz*ux-vx*uz)/2, (vx*uy-vy*ux)/2
            yield a, b, nx, ny, nz, (bx-ax)*nx+(by-ay)*ny+(bz-az)*nz


def flat(code, p):
    """The same in 2D: the line from the edge's middle to the element's centre."""
    n = len(p)
    cx, cy = (sum(q[d] for q in p)/n for d in range(2))
    for a in range(n):
        b = (a+1) % n
        (ax, ay, _), (bx, by, _) = p[a], p[b]
        nx, ny = cy-(ay+by)/2, (ax+bx)/2-cx
        yield a, b, nx, ny, 0., (bx-ax)*nx+(by-ay)*ny


def boundary_volume(mesh):
    """From the boundary alone, each face as triangles about the mean of its corners. The winding is taken from the
    element behind the face, not from the marker."""
    wanted = {frozenset(q) for quads in mesh.markers.values() for q in quads}
    outward = {}
    for e, code in enumerate(mesh.code):
        ids = mesh.element(e)
        for face in FACES[code]:
            q = tuple(ids[v] for v in face)
            key = frozenset(q)
            if key in wanted:
                outward[key] = q
    require(len(outward) == len(wanted), 'a boundary face belongs to no element')
    o, total = mesh.point(0), []
    for q in outward.values():
        p = [tuple(a-b for a, b in zip(mesh.point(i), o)) for i in q]
        c = tuple(sum(v[d] for v in p)/len(p) for d in range(3))
        for a, b in zip(p, p[1:]+p[:1]):
            total.append((c[0]*(a[1]*b[2]-a[2]*b[1])+c[1]*(a[2]*b[0]-a[0]*b[2])+c[2]*(a[0]*b[1]-a[1]*b[0]))/6)
    return math.fsum(total)


def cosine(n, d):
    """ComputeMeshQualityStatistics, in its order of operations."""
    length, area = math.sqrt(sum(v*v for v in d)), math.sqrt(sum(v*v for v in n))
    total = 0.
    for a, b in zip(n, d):
        total += (a/area)*(b/length)
    return total


def exact(mesh, i, j):
    """1 - cosine of one edge from the exact values of the coordinates, with no rounding before the last step."""
    normal = [Fraction(0)]*3
    split = facelets if mesh.dim == 3 else flat
    for e, code in enumerate(mesh.code):
        ids = mesh.element(e)
        if i in ids and j in ids:
            p = [mesh.point(v, Fraction) for v in ids]
            for a, b, nx, ny, nz, _ in split(code, p):
                if {ids[a], ids[b]} == {i, j}:
                    sign = 1 if ids[a] == i else -1
                    normal = [u+sign*Fraction(v) for u, v in zip(normal, (nx, ny, nz))]
    d = [b-a for a, b in zip(mesh.point(i, Fraction), mesh.point(j, Fraction))]
    square = sum(a*b for a, b in zip(normal, d))**2/(sum(a*a for a in normal)*sum(a*a for a in d))
    return float((1-square)/2)  # for a cosine near 1


def read_points(path, n):
    """One row for each node: the nodes without a number for the angle, and the rank of each node."""
    with path.open(newline='', encoding='ascii') as f:
        rows = csv.reader(f, skipinitialspace=True)
        head = [h.strip() for h in next(rows)]
        ident, angle, rank = (head.index(k) for k in ('PointID', 'Orthogonality', 'rank'))
        bad, ranks, seen = set(), array('H', [0])*n, 0
        for row in rows:
            i = int(row[ident])
            ranks[i] = round(float(row[rank]))
            if math.isnan(float(row[angle])):
                bad.add(i)
            seen += 1
    require(seen == n, 'the point file has another number of nodes')
    return bad, ranks


def cut(path, out, low, high):
    """The elements whose centre lies between two spanwise stations, unchanged, with their own nodes. A cut face goes to
    'symmetry' on the inboard side and to 'farfield' on the other: only the geometry of this piece means anything."""
    mesh = Su2(path)
    y = mesh.x[1]
    keep = [e for e in range(len(mesh.code)) if low <= (lambda q: sum(y[i] for i in q)/len(q))(mesh.element(e)) < high]
    marked = {frozenset(q): name for name, quads in mesh.markers.items() for q in quads}
    faces = {}
    for e in keep:
        ids = mesh.element(e)
        for face in FACES[mesh.code[e]]:
            q = tuple(ids[v] for v in face)
            if faces.pop(frozenset(q), None) is None:
                faces[frozenset(q)] = q
    sides = {'wing': [], 'symmetry': [], 'farfield': []}
    for key, q in faces.items():
        side = 'symmetry' if sum(y[i] for i in q)/len(q) < (low+high)/2 else 'farfield'
        sides[marked.get(key, side)].append(q)
    nodes = sorted({i for e in keep for i in mesh.element(e)})
    new = {i: k for k, i in enumerate(nodes)}
    with out.open('x', encoding='ascii', newline='\n') as f:
        f.write(f'NDIME= 3\nNELEM= {len(keep)}\n')
        for e in keep:
            f.write(f'{mesh.code[e]} '+' '.join(str(new[i]) for i in mesh.element(e))+'\n')
        f.write(f'NPOIN= {len(nodes)}\n')
        for k, i in enumerate(nodes):
            f.write('{} {} {} {}\n'.format(*mesh.point(i), k))
        f.write(f'NMARK= {len(sides)}\n')
        for name, quads in sides.items():
            f.write(f'MARKER_TAG= {name}\nMARKER_ELEMS= {len(quads)}\n')
            for q in quads:
                f.write(f'{5 if len(q) == 3 else 9} '+' '.join(str(new[i]) for i in q)+'\n')
    print(f'nodes={len(nodes)} elements={dict(Counter(NAMES[mesh.code[e]] for e in keep))} '
          f'markers={ {k: len(v) for k, v in sides.items()} }')


def tally(mesh, k=0, parts=1):
    """Part k: the volumes of its run of elements, and every edge whose lower node lies in its run of nodes."""
    split, share = (facelets, 3) if mesh.dim == 3 else (flat, 2)
    size = len(mesh.code)
    first, last = k*size//parts, (k+1)*size//parts
    a0, a1 = k*mesh.n//parts, (k+1)*mesh.n//parts
    wing = sorted({i for q in mesh.markers['wing'] for i in q})
    low = [min(mesh.x[d][i] for i in wing) for d in range(3)]
    high = [max(mesh.x[d][i] for i in wing) for d in range(3)]
    normals, absolute, signed = {}, array('d'), array('d')
    rows = defaultdict(lambda: [0, 0, 0., 0.])
    for e, code in enumerate(mesh.code):
        ids = mesh.element(e)
        mine = first <= e < last
        if not mine and not any(a0 <= i < a1 for i in ids):
            continue
        p = [mesh.point(i) for i in ids]
        plus = minus = 0.
        for a, b, nx, ny, nz, v in split(code, p):
            if v > 0:
                plus += v
            else:
                minus -= v
            i, j = ids[a], ids[b]
            if i > j:
                i, j, nx, ny, nz = j, i, -nx, -ny, -nz
            if a0 <= i < a1:
                n = normals.get((i, j))
                if n is None:
                    n = normals[i, j] = [0., 0., 0., 0.]
                n[0] += nx
                n[1] += ny
                n[2] += nz
                n[3] += math.hypot(nx, ny, nz)
        if mine:
            plus, minus = plus/share, minus/share
            absolute.append(plus+minus)
            signed.append(plus-minus)
            centre = [sum(q[d] for q in p)/len(p) for d in range(3)]
            away = math.hypot(*(max(a-c, 0., c-b) for a, b, c in zip(low, high, centre)))
            place = next(top for top in BINS if away <= top)
            for name in ('type '+NAMES[code], f'up to {place:g} m from the box around the wing'):
                row = rows[name]
                row[0] += 1
                row[1] += minus > 1e-12*plus
                row[2] += plus-minus
                row[3] += 2*minus
    near, above = set(), []
    edge = dict(edges=len(normals), zero=0, above=0, excess=0., backward=0, shortest=math.inf, smallest_normal=math.inf,
                kept=math.inf, kept_edge=None, lowest_cosine=2., lowest_edge=None, lengths=[math.inf, 0.])
    for (i, j), n in normals.items():
        d = tuple(v-u for u, v in zip(mesh.point(i), mesh.point(j)))
        area, length = math.hypot(*n[:3]), math.hypot(*d)
        edge['shortest'], edge['smallest_normal'] = min(edge['shortest'], length), min(edge['smallest_normal'], area)
        if area == 0 or length == 0:
            edge['zero'] += 1
            continue
        if area/n[3] < edge['kept']:
            edge['kept'], edge['kept_edge'] = area/n[3], [i, j]
        c = cosine(n[:3], d)
        if c > 1:
            edge['above'] += 1
            edge['excess'] = max(edge['excess'], c-1)
            edge['lengths'] = [min(edge['lengths'][0], area/n[3]), max(edge['lengths'][1], area/n[3])]
            above.append((i, j, c, area, length))
        edge['backward'] += c <= 0
        if c < edge['lowest_cosine']:
            edge['lowest_cosine'], edge['lowest_edge'] = c, [i, j]
        if c > 1-1e-15:
            near.update((i, j))
    if above:
        i, j, c, area, length = min(above)
        edge['first'] = dict(edge=[i, j], at=mesh.point(i), cosine_minus_1=c-1, normal=area, length=length,
                             exact_1_minus_cosine=exact(mesh, i, j))
    return dict(k=k, parts=parts, nodes=mesh.n, elements=size, signed=math.fsum(signed), absolute=math.fsum(absolute),
                boundary=boundary_volume(mesh) if k == 0 and mesh.dim == 3 else None, rows=rows, edge=edge), absolute, near


def report(found):
    """Adds the parts. Every sum is printed to 12 digits, SU2 prints 6."""
    require(sorted(f['k'] for f in found) == list(range(found[0]['parts'])), 'a part is missing or double')
    signed, total = (math.fsum(f[key] for f in found) for key in ('signed', 'absolute'))
    print(f"nodes={found[0]['nodes']} elements={found[0]['elements']}")
    boundary = next((f["boundary"] for f in found if f["boundary"]), None)
    print(f"signed_sum={signed:.12g} boundary_volume={boundary}")
    print(f'absolute_sum={total:.12g} excess={total-signed:.6g} relative={(total-signed)/signed:.6g}')
    rows = defaultdict(lambda: [0, 0, 0., 0.])
    for f in found:
        for name, row in f['rows'].items():
            rows[name] = [a+b for a, b in zip(rows[name], row)]
    for name, row in rows.items():
        print(f'{name}: elements={row[0]} folded={row[1]} signed={row[2]:.9g} excess={row[3]:.6g}')
    edges = [f['edge'] for f in found]
    add = {key: sum(e[key] for e in edges) for key in ('edges', 'zero', 'above', 'backward')}
    print(f"edges={add['edges']} with a normal or a length of zero={add['zero']} with cosine 0 or below={add['backward']}")
    print(f"shortest edge={min(e['shortest'] for e in edges):.6g} smallest normal={min(e['smallest_normal'] for e in edges):.6g}")
    least = min(edges, key=lambda e: e['kept'])
    print(f"smallest |sum of the normals| / sum of their lengths={least['kept']:.6g} at edge {least['kept_edge']}")
    lowest = min(edges, key=lambda e: e['lowest_cosine'])
    print(f"lowest cosine={lowest['lowest_cosine']:.6g} at edge {lowest['lowest_edge']}")
    if add["above"]:
        print(f"cosine above 1: {add['above']} edges, by at most {max(e['excess'] for e in edges):.3g}; their |sum| / sum of lengths "
              f"from {min(e['lengths'][0] for e in edges):.6g} to {max(e['lengths'][1] for e in edges):.6g}")
    firsts = [e['first'] for e in edges if 'first' in e]
    if firsts:
        print('first such edge:', min(firsts, key=lambda f: f['edge']))
    return total


def measure(path, files):
    mesh = Su2(path)
    found, absolute, near = tally(mesh)
    report([found])
    for name in files:
        bad, ranks = read_points(name, mesh.n)
        holders = [len({ranks[i] for i in mesh.element(e)}) for e in range(len(mesh.code))]
        over = math.fsum(v*h for v, h in zip(absolute, holders))
        print(f'{name.parent.name}: ranks={len(set(ranks))} elements with copies={sum(holders)} '
              f'by number of holders={sorted(Counter(holders).items())} sum over ranks={over:.12g} to six digits {over:.6g}')
        print(f'{name.parent.name}: nodes without an angle={len(bad)}, '
              f'of these without an edge of cosine above 1-1e-15: {len(bad-near)}')


def part(path, k, parts, folder):
    found, absolute, _ = tally(Su2(path), k, parts)
    with (folder/f'{k}.volumes').open('wb') as f:
        absolute.tofile(f)
    (folder/f'{k}.json').write_text(json.dumps(found), encoding='ascii')


def together(folder, runs):
    """runs: TEXT=VALUE,COUNT of a run on several ranks: the volume it printed and its number of elements with copies."""
    found = [json.loads(p.read_text(encoding='ascii')) for p in folder.glob('*.json')]
    total = report(found)
    volumes = array('d')
    for p in folder.glob('*.volumes'):
        volumes.frombytes(p.read_bytes())
    volumes = sorted(volumes)
    require(len(volumes) == found[0]['elements'], 'volumes are missing')
    for run in runs:
        name, _, rest = run.partition('=')
        value, count = rest.split(',')
        copies = int(count)-len(volumes)
        each = (float(value)-total)/copies
        print(f'{name}: {copies} copies, {float(value)-total:.6g} above the one-rank sum, {each:.6g} each; '
              f'mean element {total/len(volumes):.6g}; the smallest {copies} elements hold {math.fsum(volumes[:copies]):.6g}, '
              f'the largest {math.fsum(volumes[-copies:]):.6g}; mean copies would print {total+copies*total/len(volumes):.6g}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest='mode', required=True)
    p = sub.add_parser('box')
    p.add_argument('file', type=Path)
    p.add_argument('--turn', action='store_true')
    p.add_argument('--fold', action='store_true')
    p = sub.add_parser('cut')
    p.add_argument('file', type=Path)
    p.add_argument('out', type=Path)
    p.add_argument('low', type=float)
    p.add_argument('high', type=float)
    p = sub.add_parser('measure')
    p.add_argument('file', type=Path)
    p.add_argument('--points', type=Path, nargs='*', default=[])
    p = sub.add_parser('part')
    p.add_argument('file', type=Path)
    p.add_argument('k', type=int)
    p.add_argument('parts', type=int)
    p.add_argument('folder', type=Path)
    p = sub.add_parser('together')
    p.add_argument('folder', type=Path)
    p.add_argument('runs', nargs='*')
    args = parser.parse_args()
    if args.mode == 'box':
        box(args.file, args.turn, args.fold)
    elif args.mode == 'cut':
        cut(args.file, args.out, args.low, args.high)
    elif args.mode == 'measure':
        measure(args.file, args.points)
    elif args.mode == 'part':
        part(args.file, args.k, args.parts, args.folder)
    else:
        together(args.folder, args.runs)
