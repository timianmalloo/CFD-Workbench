"""Convert the ASCII SectionCase extrusion and check the serialized SU2 file."""
import argparse
import csv
from dataclasses import dataclass
import hashlib
import json
import math
from pathlib import Path
import re
import sys

HERE = Path(__file__).resolve().parent
ROOT = json.loads((HERE.parent / 'gpu-solver-time/root-entry.json').read_text(encoding='utf-8'))
EPS = 1e-12
DEPTH = ROOT['section']['depthMeters']


def require(ok, message):
    if not ok:
        raise ValueError(message)


def foam_list(folder, name):
    text = (folder / name).read_text(encoding='ascii')
    text = re.sub(r'/\*.*?\*/|//[^\n]*', '', text, flags=re.S)
    match = re.fullmatch(r'\s*FoamFile\s*\{([^}]*)\}\s*(\d+)\s*\((.*)\)\s*', text, re.S)
    require(match and re.search(r'\bformat\s+ascii\s*;', match[1]), f'{name}: expected ASCII list')
    body = match[3]
    if name == 'boundary':
        rows = re.findall(r'(\w+)\s*\{([^{}]*)\}', body)
    elif name in ('owner', 'neighbour'):
        rows = list(map(int, body.split()))
    else:
        pattern = r'4\s*\(([^()]*)\)' if name == 'faces' else r'\(([^()]*)\)'
        number = int if name == 'faces' else float
        rows = [tuple(map(number, row.split())) for row in re.findall(pattern, body)]
    require(len(rows) == int(match[2]), f'{name}: list length mismatch')
    return rows


@dataclass
class Plane:
    source: list
    ids: list
    quads: list
    markers: dict


def edges(q):
    return zip(q, q[1:] + q[:1])


def signed_area2(q, points):
    x0, _, z0 = points[q[0]]
    return math.fsum((points[a][0] - x0) * (points[b][2] - z0)
                     - (points[a][2] - z0) * (points[b][0] - x0) for a, b in edges(q))


def project(folder):
    points = foam_list(folder, 'points')
    faces = foam_list(folder, 'faces')
    owner = foam_list(folder, 'owner')
    neighbour = foam_list(folder, 'neighbour')
    require(points and all(len(p) == 3 and all(map(math.isfinite, p)) for p in points),
            'invalid point')
    require(len(owner) == len(faces) and all(len(q) == len(set(q)) == 4
            and min(q) >= 0 and max(q) < len(points) for q in faces), 'invalid quad faces or owners')
    layers = 'expected a section one cell deep'
    require(all(min(abs(y), abs(y - DEPTH)) <= EPS for _, y, _ in points), layers)
    ids = [i for i, (_, y, _) in enumerate(points) if abs(y) <= EPS]
    index = {p: i for i, p in enumerate(ids)}
    require(2 * len(ids) == len(points), layers)

    patches = {}
    types = {'wing': 'wall', 'farfield': 'patch', 'frontAndBack': 'empty'}
    start = len(neighbour)
    for name, body in foam_list(folder, 'boundary'):
        props = dict(re.findall(r'\b(type|nFaces|startFace)\s+(\w+)\s*;', body))
        require(name in types and name not in patches and props.get('type') == types[name],
                f'unexpected patch {name}')
        require(int(props['startFace']) == start and int(props['nFaces']) > 0, f'bad range {name}')
        end = start + int(props['nFaces'])
        patches[name] = range(start, end)
        start = end
    require(start == len(faces) and patches.keys() == types.keys(), 'incomplete boundary')

    # A pair of empty faces must belong to the very same cell, even across block seams.
    cells = set(owner).union(neighbour)
    caps = [{}, {}]
    for f in patches['frontAndBack']:
        q = faces[f]
        n = sum(p in index for p in q)
        require(n in (0, 4), layers)
        plane = caps[n == 0]
        require(owner[f] not in plane, layers)
        plane[owner[f]] = q
    require(cells and cells == set(range(len(cells))) == caps[0].keys() == caps[1].keys(), layers)

    quads, sides = [], {}
    for cell in range(len(cells)):
        q = caps[0][cell]
        area = signed_area2(q, points)
        require(area != 0, f'degenerate cell {cell}')
        if area < 0:
            q = (q[0], q[3], q[2], q[1])
        quads.append(tuple(index[p] for p in q))
        for a, b in edges(q):
            require((a, b) not in sides, 'overlapping oriented edges')
            sides[a, b] = cell
    require(len({p for q in quads for p in q}) == len(ids), 'unused plane point')

    # Match all side faces by ID. A CCW cell traverses its boundary with fluid on the left.
    markers = {'wing': [], 'farfield': []}
    for name in (None, *markers):
        for f in range(len(neighbour)) if name is None else patches[name]:
            front = [p for p in faces[f] if p in index]
            back = {p for p in faces[f] if p not in index}
            require(len(front) == 2 and back.issubset(caps[1][owner[f]]), layers)
            a, b = front
            if sides.get((a, b)) != owner[f]:
                a, b = b, a
            require(sides.pop((a, b), None) == owner[f], 'side does not match owner')
            if name is None:
                require(sides.pop((b, a), None) == neighbour[f]
                        and back.issubset(caps[1][neighbour[f]]), 'bad internal face')
            else:
                markers[name].append((index[a], index[b]))
    require(not sides, 'unmatched quad edges')
    return Plane(points, ids, quads, markers)


def write_mesh(mesh, path):
    with path.open('w', encoding='ascii', newline='\n') as out:
        out.write(f'NDIME= 2\nNELEM= {len(mesh.quads)}\n')
        for q in mesh.quads:
            out.write('9 %d %d %d %d\n' % q)
        out.write(f'NPOIN= {len(mesh.ids)}\n')
        for i, p in enumerate(mesh.ids):
            x, _, z = mesh.source[p]
            out.write(f'{x} {z} {i}\n')
        out.write('NMARK= 2\n')
        for name, lines in mesh.markers.items():
            out.write(f'MARKER_TAG= {name}\nMARKER_ELEMS= {len(lines)}\n')
            for edge in lines:
                out.write('3 %d %d\n' % edge)


def read_mesh(path):
    with path.open(encoding='ascii') as f:
        def field(key):
            label, sep, value = f.readline().partition('=')
            require(sep and label.strip() == key, f'expected {key}')
            return value.strip()

        def element(kind):
            code, *nodes = map(int, f.readline().split())
            require(code == kind, 'wrong SU2 element type')
            return tuple(nodes)

        require(field('NDIME') == '2', 'expected NDIME= 2')
        quads = [element(9) for _ in range(int(field('NELEM')))]
        nodes = []
        for i in range(int(field('NPOIN'))):
            x, y, label = f.readline().split()
            require(int(label) == i, 'unexpected SU2 node ID')
            nodes.append((float(x), float(y)))
        markers = {}
        require(field('NMARK') == '2', 'expected two markers')
        for _ in range(2):
            name = field('MARKER_TAG')
            markers[name] = [element(3) for _ in range(int(field('MARKER_ELEMS')))]
        require(not f.read().strip(), 'trailing SU2 data')
        return nodes, quads, markers


def coordinates(mesh, nodes):
    worst = 0.0
    for i, (x, y) in enumerate(nodes):
        p = mesh.ids[i]
        sx, _, sz = mesh.source[p]
        dx, dy = abs(x - sx), abs(y - sz)
        require(dx <= EPS and dy <= EPS, f'node {i}, point {p}: dx={dx:g} dy={dy:g} m')
        worst = max(worst, dx, dy)
    return worst


def verify(mesh, path):
    nodes, quads, markers = read_mesh(path)
    require(len(nodes) == len(mesh.ids) and quads == mesh.quads and markers == mesh.markers,
            'serialized counts, connectivity or markers differ')
    error = coordinates(mesh, nodes)
    mirrored = [(x, -y) for x, y in nodes]
    try:
        coordinates(mesh, mirrored)
    except ValueError as exc:
        rejection = str(exc)
    else:
        raise ValueError('mirror escaped the coordinate test')
    wall = math.fsum(math.dist(nodes[a], nodes[b]) for a, b in markers['wing'])
    return wall, error, rejection


def check_root(mesh, path):
    wall, error, rejection = verify(mesh, path)
    counts = (len(mesh.ids), len(mesh.quads), len(mesh.markers['wing']), len(mesh.markers['farfield']))
    observed = ROOT['meshObserved']
    require(counts == (75716, observed['cells'], observed['wingLayerFaces'], 840), f'counts {counts}')
    print('1 PASS nodes=%d quads=%d wing=%d farfield=%d' % counts)
    print(f'2 PASS max component error={error:g} m, mirror FAIL at {rejection}')
    require(abs(wall - 0.24419) <= 0.000010, f'wall length {wall} m')
    print(f'3 PASS wall={wall:.12g} m')


def check_config():
    fields = {}
    for line in (HERE / 'section.cfg').read_text(encoding='ascii').splitlines():
        if line and not line.startswith('%'):
            key, value = line.split('=', 1)
            require(key.strip() not in fields, f'duplicate {key}')
            fields[key.strip()] = value.strip()
    water, op = ROOT['water'], ROOT['op']
    chord = ROOT['section']['chordMeters']
    a = math.radians(op['alphaDeg'])
    u = [op['speed'] * math.cos(a), op['speed'] * math.sin(a), 0]
    actual = list(map(float, fields['INC_VELOCITY_INIT'].strip('()').split(',')))
    require(len(actual) == 3 and math.dist(actual, u) <= EPS, 'section velocity mismatch')
    require(float(fields['REF_AREA']) == float(fields['REF_LENGTH']) == chord, 'bad unit-depth area')
    require(float(fields['INC_DENSITY_INIT']) == water['rho'] and
            math.isclose(float(fields['MU_CONSTANT']), water['nu'] * water['rho'], rel_tol=1e-14),
            'wrong water')
    for key, value in {'SOLVER': 'INC_RANS', 'KIND_TURB_MODEL': 'SA', 'SA_OPTIONS': 'NONE',
                       'FREESTREAM_NU_FACTOR': '3', 'ITER': '10', 'MESH_FILENAME': 'section.su2',
                       'MARKER_HEATFLUX': '( wing, 0.0 )', 'MARKER_FAR': '( farfield )'}.items():
        require(fields[key] == value, f'wrong {key}')
    require({k for k in fields if k.startswith('MARKER_')} == {
        'MARKER_HEATFLUX', 'MARKER_FAR', 'MARKER_MONITORING', 'MARKER_PLOTTING'}
        and fields['MARKER_PLOTTING'] == fields['MARKER_MONITORING'] == '( wing )', 'wrong markers')


def angle(text):
    values = re.findall(r'^\s*Angle of attack \(deg\):\s*([^\s,]+)', text, re.M)
    require(values and all(abs(float(v) - 3) <= 1e-6 for v in values), f'angle readings {values}')
    return float(values[0])


def finished(history, status):
    require(status == 0, f'SU2 exit {status}')
    with history.open(encoding='ascii', newline='') as f:
        rows = csv.reader(f, skipinitialspace=True)
        col = [s.strip() for s in next(rows, [])].index('Inner_Iter')
        iterations = [int(row[col]) for row in rows]
    require(iterations == list(range(10)), f'Inner_Iter {iterations}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=['convert', 'root', 'result'])
    parser.add_argument('folder', type=Path, help='polyMesh for conversion, run folder for result')
    parser.add_argument('value', help='output .su2 path or SU2 process exit code')
    args = parser.parse_args()
    if args.mode == 'result':
        print(f"4 PASS angle={angle((args.folder / 'su2.log').read_text(encoding='utf-8')):g} deg")
        finished(args.folder / 'history.csv', int(args.value))
        print('5 PASS Inner_Iter=0..9 exit=0')
        return
    check_config()
    mesh = project(args.folder)
    path = Path(args.value)
    write_mesh(mesh, path)
    with path.open('rb') as f:
        print('section.su2 SHA-256', hashlib.file_digest(f, 'sha256').hexdigest())
    if args.mode == 'root':
        check_root(mesh, path)
    else:
        wall, error, rejection = verify(mesh, path)
        print(f'wall={wall:g} m max error={error:g} m mirror FAIL at {rejection}')


if __name__ == '__main__':
    if sys.argv[1:] == ['--self-test']:
        import unittest
        import selftest
        unittest.main(module=selftest, argv=[sys.argv[0]], verbosity=2)
    try:
        main()
    except (OSError, ValueError, KeyError, IndexError) as exc:
        sys.exit(f'FAIL {exc}')
