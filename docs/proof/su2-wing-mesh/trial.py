"""Inspect wing splits on cells touching polygonal faces, without a full conversion."""
from collections import Counter, defaultdict
from fractions import Fraction
from itertools import chain
import math
from pathlib import Path
import re
import sys
import time

import wing


class Patch:
    """Only decode coordinates and cell shells in the polygon neighbourhood."""
    def __init__(self, folder):
        owner = wing.labels(folder, 'owner')
        other = wing.labels(folder, 'neighbour')
        corner = set()
        coarse = set()
        with wing.foam(folder, 'faces') as (nf, stream):
            for f in range(nf):
                row = stream.readline()
                if not row.startswith((b'4(', b'3(')):
                    corner.update(row.partition(b'(')[2].split(b')')[0].split())
                    coarse.add(owner[f])
                    if f < len(other):
                        coarse.add(other[f])
        self.exceptional = sorted(coarse)
        print('polygon_cells', len(coarse), flush=True)
        selected = coarse.copy()
        with wing.foam(folder, 'faces') as (nf, stream):
            for f in range(nf):
                if not corner.isdisjoint(stream.readline().partition(b'(')[2].split(b')')[0].split()):
                    selected.add(owner[f])
                    if f < len(other):
                        selected.add(other[f])
        # Map boundary IDs to patch names for the location report.
        markers = {}
        for name, body in re.findall(r'(\w+)\s*\{([^{}]*)\}', (folder / 'boundary').read_text()):
            if name in wing.PATCHES:
                first = int(re.search(r'startFace\s+(\d+)', body)[1])
                count = int(re.search(r'nFaces\s+(\d+)', body)[1])
                markers[name] = range(first, first + count)
        shells = defaultdict(list)
        self.boundary = defaultdict(set)
        self.wall = set()
        wanted = set()
        with wing.foam(folder, 'faces') as (nf, stream):
            for f in range(nf):
                row = stream.readline()
                a = owner[f]
                b = other[f] if f < len(other) else None
                wall = f in markers['wing']
                if a in selected or b in selected or wall:
                    q = tuple(map(int, row.partition(b'(')[2].split(b')')[0].split()))
                    wanted.update(q)
                    if wall:
                        self.wall.update(q)
                    if b is None and a in selected:
                        self.boundary[a].add(next(k for k, ids in markers.items() if f in ids))
                    if a in selected:
                        shells[a].append((f, q, b))
                    if b in selected:
                        shells[b].append((~f, q[::-1], a))
        self.shells = {}
        self.neighbours = {}
        for c, rows in shells.items():
            rows.sort(key=lambda r: (r[0] >= 0, r[0] if r[0] < 0 else -r[0]))
            self.shells[c] = [r[1] for r in rows]
            self.neighbours[c] = [r[2] for r in rows]
        self.cells = sorted(selected)
        self.corner = set(map(int, corner))
        self.coords = {}
        with wing.foam(folder, 'points') as (np, stream):
            for i in range(np):
                row = stream.readline()
                if i in wanted:
                    self.coords[i] = tuple(map(float, row.strip()[1:-1].split()))
        print('trial_cells', len(selected), 'points', len(wanted), flush=True)

    def point(self, i):
        return self.coords[i]

    def cell(self, c):
        return self.shells[c]

    def across(self, c):
        return self.neighbours[c]


def span(values):
    return f'[{min(values):.10g},{max(values):.10g}]'


def bounds(points):
    return ' '.join(f'{axis}={span(values)}' for axis, values in zip('xyz', zip(*points)))


def mean(points):
    return tuple(math.fsum(v)/len(v) for v in zip(*points))


def diagnose(mesh, bad):
    sizes, patches, roots, bases = Counter(), Counter(), Counter(), Counter()
    exact_negative = 0
    centres, volumes, ratios, warp, relative, shares = [], [], [], [], [], []
    for c, errors in bad:
        faces = mesh.cell(c)
        sizes[tuple(sorted(map(len, faces)))] += 1
        patches[tuple(sorted(mesh.boundary[c]))] += 1
        centre = mean([mesh.point(i) for i in sorted(set(chain.from_iterable(faces)))])
        centres.append(centre)
        volume = math.fsum(wing.flux(list(map(mesh.point, q)), centre) for q in faces)
        for ids, signed, ranked in errors:
            roots[ranked] += 1
            exact = [tuple(map(Fraction, mesh.point(i))) for i in ids]
            exact_negative += wing.det(*exact) < 0
            volumes.append(signed)
            ratios.append(signed/volume)
            face = next(q for q in faces if set(ids[:3]) <= set(q))
            bases[len(face)] += 1
            p = list(map(mesh.point, face))
            normal = wing.area_vector(p)
            origin = mean(p)
            distance = max(abs(wing.dot(wing.sub(v, origin), normal)) for v in p)/math.hypot(*normal)
            warp.append(distance)
            relative.append(distance/max(math.dist(a, b) for a in p for b in p))
            triangle = wing.area_vector(list(map(mesh.point, ids[:3][::-1])))
            shares.append((len(face)-2)*wing.dot(triangle, normal)/wing.dot(normal, normal))
            if len(volumes) == 1:
                print(f'first={c} nodes={ids} signed={signed:.12g} parent={volume:.12g} '
                      f'ratio={ratios[-1]:.12g} warp_m={distance:.12g} centre={centre}')
    print(f'topologies={dict(sizes)} patches={dict(patches)} ranked_face={dict(roots)}')
    print(f'base_sizes={dict(bases)} exact_negative={exact_negative}')
    print(f'signed_m3={span(volumes)} signed_fraction={span(ratios)} '
          f'warp_m={span(warp)} warp_over_diameter={span(relative)} '
          f'projected_over_mean={span(shares)}')
    print('parent_centres_m', bounds(centres))
    print('wing_vertices_m', bounds(map(mesh.point, mesh.wall)))
    tip = max(mesh.point(i)[1] for i in mesh.wall)
    print('beyond_tip', sum(y > tip for x, y, z in centres))


def inspect(mesh, balanced):
    cuts = wing.plan(mesh, mesh.exceptional, balanced=balanced)
    wing.require(cuts.ranks.keys() <= mesh.corner, 'apex outside sampled vertex set')
    print(f'balanced={balanced} roots={len(cuts.ranks)}', flush=True)
    bad, checked = [], 0
    for c in mesh.cells:
        faces = mesh.cell(c)
        if wing.priority(chain.from_iterable(faces), cuts.ranks) is None:
            continue
        checked += 1
        errors = []
        for code, ids in wing.elements(faces, cuts, mesh.point, c):
            p = list(map(mesh.point, ids))
            if not wing.oriented(code, p):
                wing.require(code == 10, f'unexpected failure type={code} cell={c}')
                q = next(q for q in faces if set(ids[:3]) <= set(q))
                errors.append((ids, wing.det(*p)/6, wing.priority(q, cuts.ranks) is not None))
        if errors:
            bad.append((c, errors))
    print(f'cone_cells={checked} bad_cells={len(bad)} bad_tets={sum(len(e) for c, e in bad)}')
    if bad:
        diagnose(mesh, bad)
    return len(bad)


if __name__ == '__main__':
    start = time.perf_counter()
    mesh = Patch(Path(sys.argv[1]))
    inspect(mesh, False)
    failures = inspect(mesh, True)
    wing.resources(start)
    sys.exit(int(bool(failures)))
