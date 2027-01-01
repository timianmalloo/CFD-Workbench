"""Census and checked conversion of StructuredWingMesh.Write ASCII polyMesh."""
import argparse
from array import array
from collections import Counter, defaultdict
from contextlib import contextmanager
from itertools import chain
import math
from pathlib import Path
import re
import sys
from tempfile import NamedTemporaryFile
import time

PATCHES = {'wing': 'wall', 'symmetry': 'symmetryPlane', 'farfield': 'patch'}
TOL = 1e-6
NAMES = {12: 'hex', 13: 'prism', 14: 'pyramid', 10: 'tet', 0: 'other'}
# CPhysicalGeometry::Check_IntElem_Orientation, SU2 v8.5.0.
PROBES = {10: [(0, 1, 2, 3)], 14: [(0, 1, 2, 4), (2, 3, 0, 4)],
          13: [(0, 2, 1, 3), (3, 4, 5, 2)],
          12: [(0, 1, 2, 5), (0, 2, 3, 7), (4, 6, 5, 1), (4, 7, 6, 3)]}
# Outward local cycles. The first triangle of SU2's prism points OUT.
FACES = {
    10: ((0, 2, 1), (0, 1, 3), (1, 2, 3), (2, 0, 3)),
    14: ((0, 3, 2, 1), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)),
    13: ((0, 1, 2), (3, 5, 4), (1, 0, 3, 4), (2, 1, 4, 5), (0, 2, 5, 3)),
    12: ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5),
         (2, 3, 7, 6), (3, 0, 4, 7)),
}
SIZE = {10: 4, 14: 5, 13: 6, 12: 8}
EDGES = {code: sorted({tuple(sorted((a, b))) for q in faces
                       for a, b in zip(q, q[1:] + q[:1])})
         for code, faces in FACES.items()}


def require(ok, message):
    if not ok:
        raise ValueError(message)


@contextmanager
def foam(folder, name):
    """The writer emits one record per line and a small header."""
    with (folder / name).open('rb', buffering=1 << 20) as stream:
        header = bytearray()
        for line in stream:
            if line.strip().isdigit():
                break
            header.extend(line)
            require(len(header) < 65536, f'{name}: long header')
        else:
            raise ValueError(f'{name}: missing list')
        require(re.search(rb'\bformat\s+ascii\s*;', header) and stream.readline().strip() == b'(',
                f'{name}: expected ASCII list')
        yield int(line), stream
        require(next((s.strip() for s in stream if s.strip()), None) == b')' and
                all(not row.strip() or row.lstrip().startswith(b'//') for row in stream),
                f'{name}: list length mismatch')


def labels(folder, name):
    with foam(folder, name) as (n, stream):
        return array('I', (int(stream.readline()) for _ in range(n)))


class Mesh:
    def __init__(self, folder):
        self.xyz = array('d')
        with foam(folder, 'points') as (np, stream):
            for i in range(np):
                row = stream.readline().strip()
                p = tuple(map(float, row[1:-1].split()))
                if not (row.startswith(b'(') and row.endswith(b')') and len(p) == 3
                        and all(map(math.isfinite, p))):
                    raise ValueError(f'point {i}: invalid coordinate')
                self.xyz.extend(p)
        self.owner = labels(folder, 'owner')
        self.neighbour = labels(folder, 'neighbour')
        nf, ni = len(self.owner), len(self.neighbour)
        nc = max(max(self.owner), max(self.neighbour, default=-1)) + 1
        require(0 < ni + nf < 2**31 and 4*nc <= nf + ni and ni < nf, 'invalid cell count')
        self.patches = {}
        with foam(folder, 'boundary') as (count, stream):
            first = ni
            for _ in range(count):
                name = stream.readline().strip().decode('ascii')
                require(stream.readline().strip() == b'{', f'bad patch {name}')
                props = {}
                for line in stream:
                    if line.strip() == b'}':
                        break
                    key, value = line.decode('ascii').strip().rstrip(';').split(None, 1)
                    props[key] = value
                require(name in PATCHES and name not in self.patches and
                        props.get('type') == PATCHES[name] and int(props['startFace']) == first
                        and int(props['nFaces']) > 0, f'invalid patch {name}')
                end = first + int(props['nFaces'])
                self.patches[name] = range(first, end)
                first = end
            require(self.patches.keys() == PATCHES.keys() and first == nf, 'incomplete patches')

        self.nodes, self.offset = array('I'), array('I', [0])
        with foam(folder, 'faces') as (count, stream):
            require(count == nf, 'owner length mismatch')
            for f in range(nf):
                size, _, row = stream.readline().rstrip().partition(b'(')
                q = tuple(map(int, row[:-1].split()))
                if not row.endswith(b')') or len(q) != int(size) or len(q) < 3 or min(q) < 0 or max(q) >= np:
                    raise ValueError(f'face {f}: invalid polygon')
                if len(set(q)) != len(q):
                    raise ValueError(f'face {f}: repeated node')
                self.nodes.extend(q)
                self.offset.append(len(self.nodes))

        # Packed CSR. Count into the ends, then decrement each end into a start.
        start = self.start = array('I', [0]) * (nc+1)
        for c in chain(self.owner, self.neighbour):
            start[c] += 1
        total = 0
        for c in range(nc):
            total += start[c]
            start[c] = total
        start[nc] = total
        refs = self.refs = array('i', [0]) * total
        for f, c in enumerate(self.owner):
            start[c] -= 1
            refs[start[c]] = f
        for f, c in enumerate(self.neighbour):
            if self.owner[f] == c:
                raise ValueError(f'face {f}: self-neighbour')
            start[c] -= 1
            refs[start[c]] = ~f
        self.cells = range(nc)
        self.points = range(np)
        packed = sum(v.itemsize*len(v) for v in vars(self).values() if isinstance(v, array))
        print(f'points={np} faces={nf} internal={ni} cells={nc} packed_bytes={packed}', flush=True)

    def point(self, i):
        j = 3*i
        return self.xyz[j], self.xyz[j+1], self.xyz[j+2]

    def face(self, f):
        return tuple(self.nodes[self.offset[f]:self.offset[f+1]])

    def cell(self, c):
        return [self.face(f) if f >= 0 else self.face(~f)[::-1]
                for f in self.refs[self.start[c]:self.start[c+1]]]

    def across(self, c):
        return [self.owner[~f] if f < 0 else self.neighbour[f] if f < len(self.neighbour) else None
                for f in self.refs[self.start[c]:self.start[c+1]]]


def cycle(q):
    i = q.index(min(q))
    return q[i:] + q[:i]


def edges(q):
    return zip(q, q[1:] + q[:1])


def surface(code, ids):
    return [tuple(ids[i] for i in face) for face in FACES[code]]


def native(faces):
    """Return connectivity only for an exact oriented face match."""
    sizes = sorted(map(len, faces))
    if sizes == [4]*6:
        code, base = 12, faces[0][::-1]
    elif sizes == [3, 3, 4, 4, 4]:
        code, base = 13, next(f for f in faces if len(f) == 3)
    elif sizes == [3]*4:
        code, base = 10, faces[0][::-1]
    elif sizes == [3, 3, 3, 3, 4]:
        code, base = 14, next(f for f in faces if len(f) == 4)[::-1]
    else:
        return None
    other = set(chain.from_iterable(faces)).difference(base)
    if len(base) + len(other) != SIZE[code]:
        return None
    if len(other) == 1:
        ids = base + tuple(other)
    else:
        # Each lateral edge occurs in both directions on the closed shell.
        above = {a: b for f in faces for a, b in edges(f) if a in base and b in other}
        if len(above) != len(base) or set(above.values()) != other:
            return None
        ids = base + tuple(map(above.__getitem__, base))
    if set(map(cycle, faces)) == set(map(cycle, surface(code, ids))):
        return code, ids
    return None


def sub(a, b):
    return a[0]-b[0], a[1]-b[1], a[2]-b[2]


def cross(a, b):
    return a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0]


def dot(a, b):
    return a[0]*b[0] + a[1]*b[1] + a[2]*b[2]


def det(a, b, c, d):
    return dot(cross(sub(b, a), sub(c, a)), sub(d, a))


def area_vector(p):
    v = [cross(sub(b, p[0]), sub(c, p[0])) for b, c in zip(p[1:], p[2:])]
    return tuple(math.fsum(t)/2 for t in zip(*v))


def flux(p, origin):
    # Signed volume of face pyramid, triangulated about the vertex mean.
    centre = tuple(math.fsum(t)/len(p) for t in zip(*p))
    return math.fsum(det(origin, centre, a, b) for a, b in edges(p))/6


def oriented(code, p):
    return all(det(p[a], p[b], p[c], p[d]) > 0 for a, b, c, d in PROBES[code])


def check_shell(faces, c):
    directed = {(a, b): i for i, f in enumerate(faces) for a, b in edges(f)}
    vertices = {a for a, b in directed}
    require(len(directed) == sum(map(len, faces)) and
            all((b, a) in directed for a, b in directed) and
            len(vertices) - len(directed)//2 + len(faces) == 2,
            f'cell {c}: open or non-manifold shell (check hanging nodes)')
    return directed


def split_sides(faces, across, directed, point):
    """Trace longitudinal edges between caps, even when a rail bends.
    A transverse edge between rails joins two pieces of one logical side.
    """
    adj = defaultdict(list)
    for a, b in directed:
        adj[a].append(b)
    best, groups, paths = .5, [], []
    for base in faces:
        if len(base) not in (3, 4):
            continue
        for top in faces:
            if len(top) != len(base) or not set(base).isdisjoint(top):
                continue
            seen, rails, score = set(base), [], 1.
            for a in base:
                rail = [a]
                while rail[-1] not in top:
                    u = rail[-1]
                    options = [v for v in adj[u] if v not in seen]
                    if not options or (len(rail) == 1 and len(options) != 1):
                        break
                    if len(rail) == 1:
                        v = options[0]
                    else:
                        d = sub(point(u), point(rail[-2]))
                        def cosine(v):
                            e = sub(point(v), point(u))
                            norm = math.hypot(*d)*math.hypot(*e)
                            return dot(d, e)/norm if norm else -1.
                        v = max(options, key=cosine)
                        score = min(score, cosine(v))
                    rail.append(v)
                    seen.add(v)
                if rail[-1] not in top:
                    break
                rails.append(rail)
            if len(rails) != len(base) or len(seen) != len(adj) or score <= best:
                continue
            sides = []
            top_index = faces.index(top)
            for left, right in edges(rails):
                strip = [directed[b, a] for a in left for b in right if (b, a) in directed]
                # With base outward, (right,left) belongs to the first side piece.
                if not strip or (left[-1], right[-1]) not in directed:
                    break
                sides.append(set(strip) - {top_index})
            if (len(sides) == len(base) and sum(map(len, sides)) == len(faces)-2
                    and len(set.union(*sides)) == len(faces)-2):
                best, paths = score, rails
                groups = [len(s) for s in sides if len(s) > 1 and
                          None not in {across[i] for i in s} and len({across[i] for i in s}) == len(s)]
    return groups, paths


def census(mesh):
    kinds, others, splits = Counter(), Counter(), Counter()
    exceptional = array('I')
    unresolved = 0
    for c in mesh.cells:
        faces = mesh.cell(c)
        element = native(faces)
        if element:
            kinds[element[0]] += 1
            continue
        directed = check_shell(faces, c)
        exceptional.append(c)
        kinds[0] += 1
        others[tuple(sorted(map(len, faces)))] += 1
        groups, rails = split_sides(faces, mesh.across(c), directed, mesh.point)
        # A polygonal extrusion has two n-gons and n quads. It has no
        # intermediate rail vertices. Report all other unresolved shells.
        sizes = sorted(map(len, faces))
        sides = len(faces)-2
        if not rails and sizes != [4]*sides + [sides]*2:
            unresolved += 1
        splits.update(groups)
    print(' '.join(f'{name}={kinds[k]}' for k, name in NAMES.items()))
    for sizes, n in sorted(others.items()):
        print(f'other faces={len(sizes)} sizes={dict(Counter(sizes))} cells={n}')
    pieces = sum(k*n for k, n in splits.items())
    count = sum(splits.values())
    print(f'hanging_sides={count} two_way={splits[2]} pieces={pieces} excess={pieces-count} '
          f'by_neighbours={dict(sorted(splits.items()))} unresolved={unresolved}', flush=True)
    return exceptional


def fan(q, root):
    i = q.index(root)
    q = q[i:] + q[:i]
    return [(root, b, c) for b, c in zip(q[1:], q[2:])]


def visible(root, faces, point, *, balanced=True):
    """Conservative star test. Check both possible diagonals on opposite quads."""
    origin = point(root)
    for q in faces:
        p = [point(i) for i in q]
        if root in q:
            normal = area_vector(p)
            # A slightly bent rail can form an outward but almost collinear
            # triangle. Prefer fans with >= 1% of mean projected triangle area.
            floor = (.02 * dot(normal, normal) / (len(q)-2)
                     if balanced and len(q) > 4 else 0.)
            for _, b, c in fan(q, root):
                if dot(normal, cross(sub(point(b), origin), sub(point(c), origin))) <= floor:
                    return False
        elif len(q) <= 4:
            for i in range(len(q)):
                if det(origin, p[i-2], p[i-1], p[i]) <= 0:
                    return False
        elif flux(p, origin) <= 0:
            return False
    return True


class Subdivision:
    def __init__(self, balanced=True):
        self.balanced = balanced
        self.ranks = {}
        self.layers = {}
        self.walls = {}

    def stack(self, mesh, c):
        """Opposing cuts can leave no visible vertex but supply complete
        intermediate rings. Only subdivide remaining long faces on patches.
        """
        faces = mesh.cell(c)
        across = mesh.across(c)
        _, rails = split_sides(faces, across, check_shell(faces, c), mesh.point)
        if (len(rails) != 4 or len(set(map(len, rails))) != 1 or len(rails[0]) < 3
                or any(i in self.ranks for i in chain.from_iterable(rails))):
            return False
        walls = {}
        cycles = set(map(cycle, faces))
        for left, right in edges(rails):
            strip = [(right[i], left[i], left[i+1], right[i+1]) for i in range(len(left)-1)]
            long_face = cycle(tuple(left + right[::-1]))
            if all(cycle(q) in cycles for q in strip):
                continue
            if not any(neighbour is None and cycle(q) == long_face for q, neighbour in zip(faces, across)):
                return False
            walls[long_face] = strip
        rings = list(zip(*rails[::-1]))
        self.layers[c] = [(12, a + b) for a, b in zip(rings, rings[1:])]
        self.walls.update(walls)
        return True


def plan(mesh, exceptional, *, balanced=True):
    """The first selected vertex on a face controls both sides, including
    incident native cells. No recursive propagation across the mesh.
    """
    stars = defaultdict(list)
    for c in exceptional:
        for i in set(chain.from_iterable(mesh.cell(c))):
            stars[i].append(c)
    cuts, covered = Subdivision(balanced), set()
    ranks = cuts.ranks
    blocked = []
    for c in exceptional:
        if c in covered:
            continue
        faces = mesh.cell(c)
        # Prefer a vertex on many large faces, then the writer's point order.
        weight = Counter(i for f in faces if len(f) > 4 for i in f)
        for i in sorted(set(chain.from_iterable(faces)), key=lambda i: (-weight[i], i)):
            if all(visible(i, mesh.cell(k), mesh.point, balanced=balanced)
                   for k in stars[i] if k not in covered):
                ranks[i] = len(ranks)
                covered.update(stars[i])
                break
        else:
            blocked.append(c)
    blocked = [c for c in blocked if c not in covered and not cuts.stack(mesh, c)]
    if blocked:
        first = blocked[0]
        sizes = sorted(map(len, mesh.cell(first)))
        raise ValueError(f'no conformal vertex fan: blocked_cells={len(blocked)} '
                         f'first_cell={first} face_sizes={sizes}')
    return cuts


def priority(q, ranks):
    return min((i for i in q if i in ranks), key=ranks.get, default=None)


def parts(q, cuts, point):
    if len(q) > 4 and cycle(q) in cuts.walls:
        return cuts.walls[cycle(q)]
    root = priority(q, cuts.ranks)
    if len(q) == 3 or (root is None and len(q) == 4):
        return [q]
    if root is None:
        # The smallest ID may lie at the end of a subdivided straight rail.
        # Choose in canonical order, independent of the observing cell.
        canonical = min(cycle(q), cycle(q[::-1]))
        for i in sorted(q):
            if visible(i, [canonical], point, balanced=cuts.balanced):
                root = i
                break
        require(root is not None, f'no conformal face fan: nodes={canonical}')
    return fan(q, root)


def elements(faces, cuts, point, c):
    if c in cuts.layers:
        yield from cuts.layers[c]
        return
    root = priority(chain.from_iterable(faces), cuts.ranks)
    if root is None:
        item = native(faces)
        require(item is not None, f'cell {c}: unsupported topology')
        code, ids = item
        if code in (12, 14, 13):
            # Warped bases can prefer the other diagonal. Rotate both rings together.
            n = 3 if code == 13 else 4
            for _ in range(n):
                if oriented(code, [point(i) for i in ids]):
                    break
                a, b = ids[:n], ids[n:]
                ids = a[1:] + a[:1] + b[1:] + b[:1]
        yield code, ids
        return
    for q in faces:
        if root not in q:
            for base in parts(q, cuts, point):
                yield (10 if len(base) == 3 else 14), base[::-1] + (root,)


def record(code, ids):
    return str(code) + ' ' + ' '.join(map(str, ids)) + '\n'


def write(mesh, cuts, out):
    out.write('NDIME= 3\nNELEM= ')
    offset = out.tell()
    out.write(' '*16 + '\n')
    counts = array('I')
    for c in mesh.cells:
        n = 0
        for code, ids in elements(mesh.cell(c), cuts, mesh.point, c):
            out.write(record(code, ids))
            n += 1
        require(n > 0, f'cell {c}: empty split')
        counts.append(n)
    out.write(f'NPOIN= {len(mesh.points)}\n')
    for i in mesh.points:
        x, y, z = mesh.point(i)
        out.write(f'{x} {y} {z} {i}\n')
    out.write(f'NMARK= {len(mesh.patches)}\n')
    for name, indices in mesh.patches.items():
        n = sum(len(parts(mesh.face(f), cuts, mesh.point)) for f in indices)
        out.write(f'MARKER_TAG= {name}\nMARKER_ELEMS= {n}\n')
        for f in indices:
            for q in parts(mesh.face(f), cuts, mesh.point):
                out.write(record(5 if len(q) == 3 else 9, q))
    out.seek(offset)
    out.write(f'{sum(counts):<16d}')
    return counts


def field(stream, name):
    key, sep, value = stream.readline().partition('=')
    require(sep and key == name, f'expected {name}')
    return value.strip()


class Quality:
    """Measure the serialized elements using actual edges, excluding diagonals."""
    def __init__(self):
        self.counts = Counter()
        self.minimum = {}
        self.small_tets = 0

    def add(self, code, p, v, c):
        length = max(math.dist(p[i], p[j]) for i, j in EDGES[code])
        ratio = v / length**3
        self.counts[code] += 1
        if code not in self.minimum or ratio < self.minimum[code][0]:
            self.minimum[code] = ratio, c
        if code == 10 and ratio < 1e-6:
            self.small_tets += 1

    def report(self):
        print(f'checked={sum(self.counts.values())} by_type={dict(self.counts)}')
        for code, (ratio, cell) in sorted(self.minimum.items()):
            print(f'type={code} min_V_over_Lmax3={ratio:.12g} parent={cell}')
        print(f'tets_below_1e-6={self.small_tets}')


def check_group(mesh, cuts, c, n, stream, quality):
    """Cancel opposite internal faces. Each surviving cycle must match its
    original outward face or one of its globally prescribed pieces.
    """
    shell = set()
    paired = set()
    volume = 0.
    for _ in range(n):
        code, *ids = map(int, stream.readline().split())
        if (code not in SIZE or len(ids) != SIZE[code] or len(set(ids)) != len(ids)
                or min(ids) < 0 or max(ids) >= len(mesh.points)):
            raise ValueError(f'cell {c}: invalid element or repeated node')
        p = [mesh.point(i) for i in ids]
        if not oriented(code, p):
            raise ValueError(f'cell {c}: SU2 type {code} orientation failed, nodes={ids}')
        # Each quad contributes the mean of its two diagonal triangulations.
        v = 0.
        for local in FACES[code]:
            q = cycle(tuple(ids[i] for i in local))
            back = (q[0],) + q[:0:-1]
            if q in shell or q in paired:
                raise ValueError(f'cell {c}: non-manifold split')
            if back in shell:
                shell.remove(back)
                paired.update((q, back))
            else:
                shell.add(q)
            if 0 not in local:
                a, b, d, *last = (p[j] for j in local)
                if last:
                    e = last[0]
                    v += (det(p[0], a, b, d) + det(p[0], a, d, e)
                          + det(p[0], a, b, e) + det(p[0], b, d, e))/12
                else:
                    v += det(p[0], a, b, d)/6
            elif len(local) == 4:
                # A warped incident quad need not pass through the origin
                # on the diagonal which excludes node zero.
                i = local.index(0)
                a, b, d = (p[j] for j in local[i+1:] + local[:i])
                v += det(p[0], a, b, d)/12
        if not (v > 0 and math.isfinite(v)):
            raise ValueError(f'cell {c}: nonpositive volume {v} for type {code}')
        volume += v
        quality.add(code, p, v, c)
    expected = [cycle(part) for q in mesh.cell(c) for part in parts(q, cuts, mesh.point)]
    require(len(shell) == len(expected) and shell == set(expected),
            f'cell {c}: nonconformal split or wrong node order')
    return volume


def verify(mesh, cuts, counts, path):
    quality = Quality()
    with path.open(encoding='ascii') as stream:
        require(field(stream, 'NDIME') == '3' and int(field(stream, 'NELEM')) == sum(counts),
                'wrong mesh header')
        volume = math.fsum(check_group(mesh, cuts, c, n, stream, quality)
                           for c, n in enumerate(counts))
        require(int(field(stream, 'NPOIN')) == len(mesh.points), 'wrong point count')
        for i in mesh.points:
            x, y, z, label = stream.readline().split()
            if int(label) != i or (float(x), float(y), float(z)) != mesh.point(i):
                raise ValueError(f'point {i}: coordinate or label changed')
        require(int(field(stream, 'NMARK')) == len(mesh.patches), 'wrong marker count')
        origin = mesh.point(0)
        source = wall = area = 0.
        for name, indices in mesh.patches.items():
            require(field(stream, 'MARKER_TAG') == name, f'wrong marker {name}')
            count = int(field(stream, 'MARKER_ELEMS'))
            actual = 0
            for f in indices:
                q = mesh.face(f)
                p = [mesh.point(i) for i in q]
                source += flux(p, origin)
                if name == 'wing':
                    wall += math.hypot(*area_vector(p))
                for part in parts(q, cuts, mesh.point):
                    code, *ids = map(int, stream.readline().split())
                    require(code == (5 if len(part) == 3 else 9) and tuple(ids) == part,
                            f'{name} face {f}: wrong marker connectivity')
                    if name == 'wing':
                        area += math.hypot(*area_vector([mesh.point(i) for i in ids]))
                    actual += 1
            require(count == actual, f'{name}: wrong marker count')
            print(f'marker={name} input={len(indices)} output={actual}')
        require(not stream.readline(), 'trailing data')
    for label, value, ref in [('volume', volume, source), ('wing_area', area, wall)]:
        require(ref > 0 and math.isfinite(ref), f'invalid reference {label}={ref}')
        error = abs(value-ref)/ref
        print(f'{label}={value:.16g} polyMesh={ref:.16g} relative_error={error:.6g}')
        require(error <= TOL, f'{label} exceeds {TOL:g} relative tolerance')
    quality.report()


def run(folder, output=None):
    mesh = Mesh(folder)
    exceptional = census(mesh)
    if output is None:
        return
    require(output.suffix == '.su2' and not output.exists(), 'need a new .su2 output path')
    cuts = plan(mesh, exceptional)
    print(f'split_vertices={len(cuts.ranks)} stacked_cells={len(cuts.layers)}', flush=True)
    stream = NamedTemporaryFile(mode='w', encoding='ascii', newline='\n', dir=output.parent,
                                delete=False)
    path = Path(stream.name)
    try:
        with stream:
            counts = write(mesh, cuts, stream)
        verify(mesh, cuts, counts, path)
        path.rename(output)
        print(f'output_bytes={output.stat().st_size}')
        print('PASS conversion')
    finally:
        path.unlink(missing_ok=True)


def resources(start):
    print(f'elapsed_s={time.perf_counter()-start:.3f}')
    if sys.platform == 'linux':
        import resource
        print(f'peak_RSS_KiB={resource.getrusage(resource.RUSAGE_SELF).ru_maxrss}')
    elif sys.platform == 'win32':
        import ctypes
        from ctypes import wintypes

        class Counters(ctypes.Structure):
            _fields_ = [('cb', wintypes.DWORD), ('PageFaultCount', wintypes.DWORD),
                        ('PeakWorkingSetSize', ctypes.c_size_t),
                        ('remaining', ctypes.c_size_t * 7)]

        data = Counters()
        data.cb = ctypes.sizeof(data)
        if ctypes.windll.psapi.GetProcessMemoryInfo(wintypes.HANDLE(-1), ctypes.byref(data), data.cb):
            print(f'peak_working_set_bytes={data.PeakWorkingSetSize}')
        else:
            print('peak_working_set_bytes=unavailable')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('polyMesh', type=Path)
    parser.add_argument('output', type=Path, nargs='?', help='new .su2 file, omit for census only')
    args = parser.parse_args()
    start = time.perf_counter()
    try:
        run(args.polyMesh, args.output)
    except (OSError, ValueError, KeyError, OverflowError, MemoryError) as exc:
        sys.exit(f'REFUSE {type(exc).__name__} {exc}')
    finally:
        resources(start)
