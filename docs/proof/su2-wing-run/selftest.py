"""No executable or WSL required. All histories and process snapshots are synthetic."""
import io
import json
import math
import re
import unittest
from pathlib import Path
from unittest.mock import patch

import run
import stop


def history(n, cl=lambda i: .2, cd=lambda i: .01):
    return io.StringIO('"Inner_Iter",  "CL"  ,  "CD"  , "CMy" , "Time(sec)"\n' +
                       ''.join(f'{i},{cl(i)},{cd(i)},-.04,{i+1}\n' for i in range(n)))


class Forces(unittest.TestCase):
    def test_constant(self):
        r = stop.analyze(history(800))
        self.assertEqual(r['result'], 'forces settled')
        self.assertAlmostEqual(r['CL']['mean'], .2)
        self.assertAlmostEqual(r['CMy']['mean'], -.04)
        self.assertEqual(r['CD']['drift'], 0)
        self.assertEqual(r['median_iteration_s'], 400.5)

    def test_forces_alone_are_no_convergence(self):
        for stream in (history(800), history(799), history(4000)):
            r = stop.analyze(stream)
            self.assertNotIn('converged', r['result'])
            self.assertEqual(r['residuals'], 'not judged')
            self.assertEqual(r['grid_uncertainty'], 'not quantified')

    def test_misses(self):
        for stream in [history(799), history(800, lambda i: .1 + i*1e-7),
                       history(800, cd=lambda i: .01 + (-1)**i * 1.21e-5),
                       history(800, lambda i: float('nan') if i == 301 else .1),
                       history(800, cd=lambda i: float('inf')),
                       history(4001), io.StringIO('Inner_Iter,CL,CD\n1,0,0\n')]:
            r = stop.analyze(stream)
            self.assertEqual(r['result'], 'forces not settled')
            json.dumps(r, allow_nan=False)

    def test_geometric_tail_and_turn(self):
        r = stop.analyze(history(800, lambda i: [0, .00008, .00012, .00014][i//200]))
        self.assertAlmostEqual(r['CL']['drift'], .00012)
        self.assertEqual(r['CL']['half_band'], 0)
        self.assertEqual(r['result'], 'forces not settled')
        self.assertAlmostEqual(stop.rest(0, 1, .75, 6e-5), .75)
        self.assertIsNone(stop.rest(0, 10, 19, 6e-5))
        self.assertAlmostEqual(stop.rest(0, 0, 1e-8, 6e-5), 3e-8)

    def test_cap(self):
        self.assertEqual(stop.analyze(history(4000))['result'], 'forces settled')
        # Last window alone settles exactly at the limit.
        r = stop.analyze(history(4000, lambda i: .2002 if i == 3799 else .2))
        self.assertEqual(r['result'], 'forces not settled')

    def test_timing(self):
        r = stop.analyze(history(50))
        self.assertEqual((r['iterations'], r['median_iteration_s']), (50, 25.5))
        self.assertIsNone(r['CL'])
        self.assertEqual(r['result'], 'forces not settled')


class Runner(unittest.TestCase):
    def test_sources(self):
        template = (run.HERE.parent/'win-naca/sources/su2-config-template-v8.5.0.cfg')
        lines = template.read_text(encoding='utf8').splitlines()
        cfg = run.render(.108, .12, 50)
        cited = set()
        for group in re.findall(r'\bT([0-9,-]+)', cfg):
            for item in group.split(','):
                ends = list(map(int, item.split('-')))
                for i in range(ends[0], ends[-1]+1):
                    cited.add(lines[i-1].partition('=')[0].strip())
        fields = [line.split('=')[0] for line in cfg.splitlines() if line and not line.startswith('%')]
        self.assertEqual(len(fields), len(set(fields)))
        self.assertEqual(set(fields)-cited, {'FREESTREAM_NU_FACTOR'})
        self.assertIn('CConfig.cpp:1448', cfg)
        self.assertIn('CONV_STARTITER= 51\n', cfg)
        self.assertIn('ITER= 50\n', cfg)
        self.assertIn('ITER_TIME', cfg)

    def test_axes(self):
        cfg = run.render(.108, .12, 50)
        fields = dict(line.split('= ', 1) for line in cfg.splitlines() if line and not line.startswith('%'))
        area = float(fields['REF_AREA'])
        chord = float(fields['REF_LENGTH'])
        self.assertEqual((area, chord), (.054, .12))
        self.assertEqual([float(fields['REF_ORIGIN_MOMENT_'+a]) for a in 'XYZ'], [0]*3)
        u, v, w = map(float, fields['INC_VELOCITY_INIT'].strip('()').split(','))
        self.assertEqual(v, 0)
        self.assertAlmostEqual(math.hypot(u, w), 7)
        self.assertAlmostEqual(math.degrees(math.atan(w/u)), 3)
        rho = float(fields['INC_DENSITY_INIT'])
        self.assertAlmostEqual(float(fields['MU_CONSTANT'])/rho, 1.1892e-6)
        self.assertEqual(fields['FREESTREAM_NU_FACTOR'], '3')
        self.assertEqual(fields['SA_OPTIONS'], 'NONE')
        self.assertIn('AERO_COEFF', fields['HISTORY_OUTPUT'])
        # F=(2,5,11) N at (.3,.1,.2) m. Independent wind basis and cross product.
        q = .5*rho*49
        drag = (2*u+11*w)/7
        lift = (11*u-2*w)/7
        moment = .2*2-.3*11
        a = math.radians(3)
        self.assertAlmostEqual(drag/(q*area), (2*math.cos(a)+11*math.sin(a))/(q*.054))
        self.assertAlmostEqual(lift/(q*area), (-2*math.sin(a)+11*math.cos(a))/(q*.054))
        self.assertAlmostEqual(moment/(q*area*chord), -2.9/(q*.054*.12))
        self.assertIn('REF_AREA= 0.08\n', run.render(.16, .18, 4000))

    def test_modes(self):
        with self.assertRaises(ValueError):
            run.plan('solve', False, 1)
        self.assertEqual(run.plan('measure', False, None), [(6, 50), (8, 50)])
        self.assertEqual(run.plan('solve', True, 1), [(1, 4000)])
        for ranks in (1, 6, 8):
            cmd = run.command(ranks)
            self.assertEqual('--mca' in cmd, ranks == 1)
            self.assertEqual('pt2pt' in cmd, ranks == 1)

    def test_record(self):
        def simulate(folder, ranks, record):
            for line in ['Release 8.5.0 "Harrier"', 'Angle of attack (deg): 3, computed',
                         'Turbulence model: Spalart-Allmaras-noft2',
                         'Preproc. Time (s): 12.1 |', 'Compute Time (s): 33.4 |']:
                run.diagnostic(line, record)
            record.update(exit_code=0, peak_rss_kib=9876)

        for n, idle, load, valid in ((50, True, None, None), (49, None, None, None),
                                     (50, True, 'builds on the host', False), (50, False, None, False)):
            with (patch.object(run, 'machine', return_value={'idle': idle}),
                  patch.object(run, 'execute', simulate), patch('builtins.print'),
                  patch.object(Path, 'mkdir'), patch.object(Path, 'symlink_to'),
                  patch.object(Path, 'write_text') as write, patch.object(run, 'render', return_value='cfg'),
                  patch.object(Path, 'is_file', return_value=True),
                  patch.object(Path, 'open', return_value=history(n))):
                if n == 50:
                    self.assertTrue(run.trial(Path('fake'), {}, {}, .108, .12, 6, 50, lambda: None, host_load=load))
                else:
                    with self.assertRaises(ValueError):
                        run.trial(Path('fake'), {}, {}, .108, .12, 6, 50, lambda: None)
                data = json.loads(write.call_args.args[0])
                self.assertEqual(data['status'], 'complete' if n == 50 else 'failed')
                self.assertEqual(data['solve_s'], 33.4)
                self.assertEqual(data['iterations'], n)
                self.assertIsNone(data['conversion_s'])
                self.assertIsNone(data['partition_s'])
                self.assertEqual(data['result'], 'forces not settled')
                self.assertTrue(data['sa_noft2'])
                self.assertIs(data['timing_valid'], valid)
                self.assertEqual(data['timing_invalid_reason'] is None, valid is None)
                self.assertIs(data['idle'], idle)

    def test_output_is_kept_without_private_paths(self):
        lines = [b'Error in "void CConfig::SetConfig_Parsing()":\n',
                 b'cannot open /home/someone/work/wing.su2, line 7\n',
                 b'[quiet-host:4711] *** An error occurred in MPI_Win_create\n',
                 b'  Local host:   quiet-host\n',
                 b'mesh at ' + b'\\'.join([b'C:', b'Users', b'someone', b'wing.su2']) + b' and /mnt/d/Projects/x/wing.cfg\n',
                 b'see https://su2code.github.io 7 m/s\n',
                 b'Turbulence model: Spalart-Allmaras\n']
        record, out = {}, io.StringIO()
        with patch('platform.node', return_value='quiet-host'), patch('getpass.getuser', return_value='someone'):
            run.follow(lines, record, out)
        kept = out.getvalue()
        self.assertEqual(len(kept.splitlines()), len(lines))
        for private in ('someone', 'quiet-host', '/home', '/mnt', 'Users', 'Projects'):
            self.assertNotIn(private, kept)
        for needed in ('SetConfig_Parsing()', 'wing.su2, line 7', 'MPI_Win_create', 'wing.cfg',
                       'https://su2code.github.io 7 m/s', 'Turbulence model: Spalart-Allmaras\n'):
            self.assertIn(needed, kept)
        self.assertIs(record['sa_noft2'], False)
        self.assertEqual(record['last_output'], kept.splitlines()[-run.TAIL:])

    def test_tapered_refused_as_example(self):
        with self.assertRaises(ValueError):
            run.check_example({'wing_span_y_m': .44158804331639234})

    def test_peak(self):
        self.assertEqual(run.peak(None, [123, 222], 2), 345)
        self.assertEqual(run.peak(345, [300], 2), 345)
        self.assertIsNone(run.peak(None, [123, 222], 1))

    def test_exclusions(self):
        for flag in ['JOIN-HOLD', 'JOIN-PENDING', 'SOLVER-BUSY']:
            with self.assertRaises(ValueError):
                run.clear({flag}, [])
        for proc in ['SU2_CFD', 'SU2_CFD_AD', 'simpleFoam', 'mpirun', 'foamRun']:
            with self.assertRaises(ValueError):
                run.clear(set(), [proc])
        run.clear(set(), ['python3'])

    def test_recheck_before_second_launch(self):
        for block in ['JOIN-HOLD', 'JOIN-PENDING']:
            with (patch.object(Path, 'iterdir', return_value=[Path('SOLVER-BUSY'), Path(block)]),
                  patch.object(run, 'processes', return_value=[])):
                with self.assertRaisesRegex(ValueError, block):
                    run.check([Path('shared')], owned=True)

    def test_conversion_source(self):
        dest = Path('converted.su2')
        with patch('shutil.copyfile') as copy:
            self.assertIsNone(run.prepare(run.HERE/'wing.cfg.in', dest))
            copy.assert_called_once()
        with (patch('subprocess.check_output', return_value=b'PASS conversion\n'),
              patch('time.monotonic', side_effect=[1, 3.5])):
            self.assertEqual(run.prepare(run.HERE, dest), 2.5)
        with patch('subprocess.check_output', return_value=b''):
            with self.assertRaises(ValueError):
                run.prepare(run.HERE, dest)

    def test_mesh(self):
        data = (b'NDIME= 3\nNELEM= 1  \n10 0 1 2 3\nNPOIN= 4\n0 0 0 0\n'
                b'1 0 0 1\n0 0.45 0 2\n0 0 1 3\nNMARK= 3\n'
                b'MARKER_TAG= wing\nMARKER_ELEMS= 2\n5 0 1 2\n5 1 2 3\n'
                b'MARKER_TAG= symmetry\nMARKER_ELEMS= 1\n5 0 1 3\n'
                b'MARKER_TAG= farfield\nMARKER_ELEMS= 1\n5 0 2 3\n')
        m = run.census(io.BytesIO(data))
        self.assertEqual((m['nodes'], m['cells'], m['cell_types']['tet']), (4, 1, 1))
        self.assertEqual(m['wing_span_y_m'], .45)
        for bad in [data.replace(b'wing', b'tip'), data.replace(b'10 ', b'42 '),
                    data.replace(b'5 0 1 3', b'5 0 1 2'), data[:-8]]:
            with self.assertRaises(ValueError):
                run.census(io.BytesIO(bad))


if __name__ == '__main__':
    unittest.main(verbosity=2)
