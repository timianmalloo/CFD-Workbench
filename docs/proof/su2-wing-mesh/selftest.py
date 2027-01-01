"""Independent ASCII fixtures. Run with python -B selftest.py."""
from contextlib import redirect_stdout
import io
from pathlib import Path
import shutil
import subprocess
import sys
import uuid
import unittest

import wing


def column(bottom, top):
    """Both rings CCW when seen from +z."""
    return [bottom[::-1], top] + [
        (bottom[i-1], a, top[i], top[i-1]) for i, a in enumerate(bottom)]


def box(x, z, high):
    return [(i, j, k) for k in (z, high)
            for i, j in ((x, 0), (x+1, 0), (x+1, 1), (x, 1))]


def mixed():
    points = box(0, 0, 1)
    cells = [column((0, 1, 2, 3), (4, 5, 6, 7))]
    points += [(2, 0, 0), (3, 0, 0), (2, 1, 0), (2, 0, 1), (3, 0, 1), (2, 1, 1)]
    cells.append(column((8, 9, 10), (11, 12, 13)))
    points += [(4, 0, 0), (5, 0, 0), (4, 1, 0), (4, 0, 1)]
    cells.append([(14, 16, 15), (14, 15, 17), (15, 16, 17), (16, 14, 17)])
    points += box(6, 0, 1)[:4] + [(6.5, .5, 1)]
    cells.append([(18, 21, 20, 19), (18, 19, 22), (19, 20, 22),
                  (20, 21, 22), (21, 18, 22)])
    return points, cells


def hanging():
    # x=1 is shared with two half-height boxes. Mid-edge IDs 8,9 are
    # present on the two five-sided patches of the coarse box as well.
    points = box(0, 0, 1) + [(1, 0, .5), (1, 1, .5)]
    points += [(2, j, z) for z in (0, .5, 1) for j in (0, 1)]
    coarse = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 4, 7, 3),
              (0, 1, 8, 5, 4), (3, 7, 6, 9, 2), (1, 2, 9, 8), (8, 9, 6, 5)]
    return points, [coarse, column((1, 10, 11, 2), (8, 12, 13, 9)),
                    column((8, 12, 13, 9), (5, 14, 15, 6))]


def multiway(both=False):
    # Three neighbours on x=1. Optionally repeat on the opposite side,
    # leaving no cone vertex off both planes.
    ids = {}

    def ring(x, z):
        return tuple(ids.setdefault((i, j, z), len(ids))
                     for i, j in ((x, 0), (x+1, 0), (x+1, 1), (x, 1)))

    levels = [ring(0, z) for z in range(4)]
    coarse = [levels[0][::-1], levels[-1]]
    cells = [coarse]
    for i in range(4):
        j = (i+1) % 4
        if i == 1 or (both and i == 3):
            for a, b in zip(levels, levels[1:]):
                coarse.append((a[i], a[j], b[j], b[i]))
        else:
            left = levels if i in (1, 2) or both else levels[::3]
            right = levels if j in (1, 2) or both else levels[::3]
            coarse.append(tuple(r[i] for r in reversed(left)) + tuple(r[j] for r in right))
    for x in ([1, -1] if both else [1]):
        cells.extend(column(ring(x, k), ring(x, k+1)) for k in range(3))
    # Discard unused left-edge mids in the single-sided fixture.
    used = sorted({i for cell in cells for q in cell for i in q})
    points = list(ids)
    return [points[i] for i in used], [[tuple(used.index(i) for i in q) for q in cell] for cell in cells]


def fixture(path, points, cells):
    exterior, internal = {}, []
    for c, faces in enumerate(cells):
        for f in faces:
            key = tuple(sorted(f))
            if key in exterior:
                internal.append((*exterior.pop(key), c))
            else:
                exterior[key] = (f, c)
    # One wing and one symmetry face. Exercise the actual range table.
    rows = internal + list(exterior.values())

    def save(name, data):
        body = '\n'.join(data)
        (path / name).write_text('FoamFile\n{\n format ascii;\n}\n'
                                 f'{len(data)}\n(\n{body}\n)\n', encoding='ascii')

    def ring(nodes):
        return '(' + ' '.join(map(str, nodes)) + ')'

    save('points', [ring(p) for p in points])
    save('faces', [str(len(f)) + ring(f) for f, *_ in rows])
    save('owner', [str(row[1]) for row in rows])
    save('neighbour', [str(row[2]) for row in internal])
    save('boundary', [f'{name}\n{{\n type {kind};\n nFaces {n};\n startFace {len(internal)+i};\n}}'
                      for i, (name, kind, n) in enumerate([
                          ('wing', 'wall', 1), ('symmetry', 'symmetryPlane', 1),
                          ('farfield', 'patch', len(exterior)-2)])])


class Proof(unittest.TestCase):
    def setUp(self):
        self.path = Path(__file__).resolve().parent / ('test-' + uuid.uuid4().hex)
        self.path.mkdir()
        self.addCleanup(shutil.rmtree, self.path)
        self.out = self.path / 'tiny.su2'

    def convert(self, points, cells):
        fixture(self.path, points, cells)
        log = io.StringIO()
        with redirect_stdout(log):
            wing.run(self.path, self.out)
        self.assertIn('PASS', log.getvalue())
        rows = self.out.read_text(encoding='ascii').splitlines()
        count = int(rows[1].split()[1])
        self.assertEqual(rows[2+count], f'NPOIN= {len(points)}')
        self.assertEqual([s.split()[1] for s in rows if s.startswith('MARKER_TAG=')],
                         ['wing', 'symmetry', 'farfield'])
        return log.getvalue(), [list(map(int, s.split())) for s in rows[2:2+count]]

    def test_four_types(self):
        log, elements = self.convert(*mixed())
        self.assertEqual([e[0] for e in elements], [12, 13, 10, 14])
        self.assertIn('volume=2 ', log)
        self.assertIn('wing_area=1 ', log)
        self.assertIn('hanging_sides=0 ', log)
        # SU2 tests prism 0,2,1,3. The first triangle points out.
        p = mixed()[0]
        a, b, c, d = [p[i] for i in elements[1][1:5]]
        self.assertLess(((b[0]-a[0])*(c[1]-a[1]) - (b[1]-a[1])*(c[0]-a[0]))*(d[2]-a[2]), 0)

    def test_cli(self):
        fixture(self.path, *hanging())
        cmd = [sys.executable, '-B', wing.__file__, self.path]
        result = subprocess.run(cmd, check=True, text=True, capture_output=True)
        self.assertIn('hanging_sides=1 two_way=1 pieces=2', result.stdout)
        self.assertFalse(self.out.exists())
        result = subprocess.run(cmd + [self.out], check=True, text=True, capture_output=True)
        self.assertTrue(self.out.is_file())
        self.assertIn('PASS conversion', result.stdout)
        print('Tiny hanging fixture only')
        print(result.stdout.strip())
        print('End of fixture')

    def test_hanging_two_neighbours(self):
        log, elements = self.convert(*hanging())
        self.assertIn('hanging_sides=1 two_way=1 pieces=2', log)
        self.assertIn('volume=2 ', log)
        self.assertGreater(len(elements), 3)
        self.assertEqual(set(range(16)), {p for e in elements for p in e[1:]})

    def test_warped_hanging(self):
        # A bent rail makes (2,6,9) look outward in the face projection
        # while it faces away from the coarse cell's apex at 0.
        points, cells = hanging()
        points[9] = (1 + 1e-7, 1 + 2e-7, .5)
        log, elements = self.convert(points, cells)
        self.assertIn('hanging_sides=1 ', log)
        self.assertFalse(any({2, 6, 9} <= set(e[1:]) for e in elements))

    def test_shared_warped_hanging(self):
        # Repeat the three boxes along y. Now the next coarse cell can
        # select vertex 2 and impose its skinny triangle on the first.
        points, cells = hanging()
        other = {}
        for i, (x, y, z) in enumerate(points.copy()):
            if y == 0:
                other[i] = points.index((x, 1, z))
            else:
                other[i] = len(points)
                points.append((x, 2, z))
        cells += [[tuple(other[i] for i in q) for q in cell] for cell in cells]
        points[9] = (1 + 1e-7, 1 + 2e-7, .5)
        points[other[9]] = (1 + 1e-7, 2, .5)
        log, elements = self.convert(points, cells)
        self.assertIn('hanging_sides=2 ', log)
        self.assertFalse(any({2, 6, 9} <= set(e[1:]) for e in elements))

    def test_sliver(self):
        points, cells = mixed()
        points[17] = (4, 0, 1e-6)
        log, _ = self.convert(points, cells)
        self.assertIn('tets_below_1e-6=1', log)
        ratio = float(log.split('type=10 min_V_over_Lmax3=')[1].split()[0])
        self.assertAlmostEqual(ratio, 1e-6 / (6 * 2**1.5), places=17)

    def test_polygonal_fan(self):
        # M=16. Keep all the nodes on the long side of the fan.
        ring = [(0, 0)] + [(1, i/16) for i in range(-16, 17)]
        p = [(x, y, z) for z in range(3) for x, y in ring]
        caps = [tuple(range(i, i+34)) for i in (0, 34, 68)]
        log, elements = self.convert(p, [column(a, b) for a, b in zip(caps, caps[1:])])
        self.assertIn('other=2', log)
        self.assertIn('other faces=36 sizes={4: 34, 34: 2} cells=2', log)
        self.assertIn('hanging_sides=0 ', log)
        self.assertAlmostEqual(float(log.split('volume=')[1].split()[0]), 2, places=12)
        self.assertIn('wing_area=1 ', log)
        self.assertEqual({i for e in elements for i in e[1:]}, set(range(102)))

    def test_warped_quad(self):
        points, cells = mixed()
        points[6] = (1, 1, 1.5)
        log, _ = self.convert(points, cells)
        self.assertIn('volume=2.125 ', log)

    def test_edge_node_alone_is_not_a_split_side(self):
        p = box(0, 0, 1) + [(0, 0, .5)]
        faces = column((0, 1, 2, 3), (4, 5, 6, 7))
        faces[2] = (3, 0, 8, 4, 7)
        faces[3] = (0, 1, 5, 4, 8)
        log, _ = self.convert(p, [faces])
        self.assertIn('other faces=6 sizes={4: 4, 5: 2} cells=1', log)
        self.assertIn('hanging_sides=0 ', log)
        self.assertIn('unresolved=0', log)

    def test_three_neighbours(self):
        log, _ = self.convert(*multiway())
        self.assertIn('hanging_sides=1 two_way=0 pieces=3 excess=2', log)
        self.assertIn('volume=6 ', log)

    def test_opposite_splits(self):
        log, elements = self.convert(*multiway(True))
        self.assertIn('hanging_sides=2 two_way=0 pieces=6 excess=4', log)
        self.assertEqual([e[0] for e in elements], [12]*9)

    def test_no_visible_vertex(self):
        rim = [(0, 0), (3, 0), (3, 3), (2, 3), (2, 1), (1, 1), (1, 3), (0, 3)]
        p = [(x, y, z) for z in range(2) for x, y in rim]
        self.refuse((p, [column(tuple(range(8)), tuple(range(8, 16)))]),
                    'no conformal vertex fan: blocked_cells=1')

    def test_corrupted_output(self):
        self.convert(*mixed())
        lines = self.out.read_text(encoding='ascii').splitlines()
        ids = lines[2].split()
        ids[-1] = ids[1]
        lines[2] = ' '.join(ids)
        self.out.write_text('\n'.join(lines) + '\n', encoding='ascii')
        with self.assertRaisesRegex(ValueError, 'repeated node'), redirect_stdout(io.StringIO()):
            wing.verify(wing.Mesh(self.path), wing.Subdivision(), [1]*4, self.out)

    def damaged(self, error, change):
        """A finished file with one row changed, read back against its source mesh."""
        self.convert(*mixed())
        good = self.out.read_text(encoding='ascii')
        lines = good.splitlines()
        change(lines)
        self.assertNotEqual('\n'.join(lines) + '\n', good)
        self.out.write_text('\n'.join(lines) + '\n', encoding='ascii')
        with self.assertRaisesRegex(ValueError, error), redirect_stdout(io.StringIO()):
            wing.verify(wing.Mesh(self.path), wing.Subdivision(), [1]*4, self.out)

    def test_marker_row_changed(self):
        def turn(lines):
            # The same wing face, seen from its other side: all nodes and the area are right.
            i = lines.index('MARKER_TAG= wing') + 2
            code, *ids = lines[i].split()
            lines[i] = ' '.join([code] + ids[::-1])
        self.damaged('wing face .*wrong marker connectivity', turn)

    def test_coordinate_moved(self):
        def move(lines):
            i = next(k for k, line in enumerate(lines) if line.startswith('NPOIN=')) + 1
            x, *rest = lines[i].split()
            lines[i] = ' '.join([repr(float(x) + 1e-9)] + rest)
        self.damaged('point 0: coordinate or label changed', move)

    def test_element_turned_inside_out(self):
        def invert(lines):
            # The tetrahedron with two nodes exchanged: a valid row, a negative volume.
            i = next(k for k, line in enumerate(lines) if line.startswith('10 '))
            code, a, b, *rest = lines[i].split()
            lines[i] = ' '.join([code, b, a] + rest)
        self.damaged('SU2 type 10 orientation failed', invert)

    def refuse(self, data, error):
        fixture(self.path, *data)
        with self.assertRaisesRegex(ValueError, error), redirect_stdout(io.StringIO()):
            wing.run(self.path, self.out)
        self.assertFalse(self.out.exists())

    def test_mirror(self):
        points, cells = mixed()
        self.refuse(([(-x, y, z) for x, y, z in points], cells), 'orientation|volume')

    def test_repeated_node(self):
        points, cells = mixed()
        cells[0][0] = (3, 2, 1, 1)
        self.refuse((points, cells), 'repeated node')

    def test_missing_hanging_node(self):
        points, cells = hanging()
        cells[0][3] = (0, 1, 5, 4)
        self.refuse((points, cells), 'open|hanging')


if __name__ == '__main__':
    unittest.main(verbosity=2)
