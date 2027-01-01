"""Solver-free controls for section.py. Run with section.py --self-test."""
import csv
import unittest
from uuid import uuid4

import section


def fixture(folder, layers=1):
    # Two adjacent cells. Reverse one front cap and interleave the depth IDs.
    points = [(x, 0.012 * j / layers, z)
              for z in (-0.02, 0.04) for x in (0, 0.1, 0.2) for j in range(layers + 1)]
    internal, wing, far, caps = [], [], [], []
    for j in range(layers):
        for i in range(2):
            owner = 2 * j + i
            a, b, c, d = q = tuple(k * (layers + 1) + j for k in (i, i+1, i+4, i+3))
            if j == 0:
                caps.append((owner, (a, d, c, b) if i else q))
            back = tuple(k+1 for k in reversed(q))
            if j + 1 == layers:
                caps.append((owner, back))
            else:
                internal.append((owner, back, owner+2))
            for k, (u, v) in enumerate(((a, b), (b, c), (c, d), (d, a))):
                side = (u, u+1, v+1, v)
                if k == 1 and i == 0:
                    internal.append((owner, side, owner+1))
                elif k != 3 or i != 1:
                    (wing if k == 0 else far).append((owner, side))

    def write(name, rows):
        header = f'/* test */ FoamFile {{ format ascii; object {name}; }}\n'
        (folder / name).write_text(header + f'{len(rows)}\n(\n' + '\n'.join(rows) + '\n)\n',
                                   encoding='ascii')

    faces = list(internal)
    boundary = []
    for name, kind, group in [('wing', 'wall', wing), ('farfield', 'patch', far),
                              ('frontAndBack', 'empty', caps)]:
        boundary.append(f'{name} {{ type {kind}; inGroups 1({kind}); '
                        f'nFaces {len(group)}; startFace {len(faces)}; }}')
        faces.extend(group)
    write('boundary', boundary)
    write('points', ['(%g %g %g)' % p for p in points])
    write('faces', ['4(%d %d %d %d)' % f[1] for f in faces])
    write('owner', [str(f[0]) for f in faces])
    write('neighbour', [str(f[2]) for f in internal])


class Controls(unittest.TestCase):
    def setUp(self):
        # Inherit the worktree ACL. Windows restricts mode 0700 to the account SID.
        self.folder = section.HERE / f'test-{uuid4().hex}'
        self.folder.mkdir()
        self.addCleanup(self.remove_fixture)

    def remove_fixture(self):
        for path in self.folder.iterdir():
            path.unlink()
        self.folder.rmdir()

    def test_round_trip(self):
        fixture(self.folder)
        path = self.folder / 'test.su2'
        mesh = section.project(self.folder)
        section.write_mesh(mesh, path)
        points, quads, markers = section.read_mesh(path)
        self.assertEqual(points, [(0, -.02), (.1, -.02), (.2, -.02),
                                  (0, .04), (.1, .04), (.2, .04)])
        self.assertEqual(quads, [(0, 1, 4, 3), (1, 2, 5, 4)])
        self.assertEqual(set(markers['wing']), {(0, 1), (1, 2)})
        self.assertEqual(set(markers['farfield']), {(3, 0), (2, 5), (5, 4), (4, 3)})
        wall, error, rejection = section.verify(mesh, path)
        self.assertAlmostEqual(wall, .2)
        self.assertEqual(error, 0)
        self.assertIn('point', rejection)
        print(f'Fixture only: {len(points)} nodes, {len(quads)} quads, '
              f'wall={wall:g} m, max error={error:g} m, mirror FAIL at {rejection}')
        with self.assertRaisesRegex(ValueError, 'counts'):
            section.check_root(mesh, path)
        original = path.read_text()
        path.write_text(original.replace(' -0.02 ', ' 0.02 ').replace(' 0.04 ', ' -0.04 '),
                        encoding='ascii')
        with self.assertRaisesRegex(ValueError, 'point'):
            section.verify(mesh, path)
        path.write_text(original.replace('3 0 1\n', '3 1 0\n'), encoding='ascii')
        with self.assertRaisesRegex(ValueError, 'markers'):
            section.verify(mesh, path)

    def test_two_layers(self):
        fixture(self.folder, 2)
        with self.assertRaisesRegex(ValueError, 'one cell deep'):
            section.project(self.folder)

    def test_duplicate_cap_owner(self):
        fixture(self.folder)
        path = self.folder / 'owner'
        rows = path.read_text().splitlines()
        rows[-2] = '0'
        path.write_text('\n'.join(rows))
        with self.assertRaisesRegex(ValueError, 'one cell deep'):
            section.project(self.folder)

    def test_evidence(self):
        history = self.folder / 'history.csv'
        with history.open('w', newline='') as f:
            csv.writer(f).writerows([['Outer_Iter', 'Inner_Iter']] + [[0, i] for i in range(10)])
        line = 'Angle of attack (deg): 3, computed using the initial velocity.'
        self.assertEqual(section.angle(line), 3)
        section.finished(history, 0)
        for bad in ('AOA= 3', line.replace('3,', '-3,'), line.replace('3,', '30,')):
            with self.assertRaises(ValueError):
                section.angle(bad)
        with self.assertRaises(ValueError):
            section.finished(history, 1)
        history.write_text(history.read_text().replace('0,8', '0,9'))
        with self.assertRaises(ValueError):
            section.finished(history, 0)

    def test_configuration(self):
        section.check_config()


if __name__ == '__main__':
    unittest.main()
