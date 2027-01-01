"""Half-wing r3. 'inspect' reads an r2 mesh without touching the solver."""
import argparse
import getpass
import hashlib
import json
import math
import os
import platform
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time
from array import array
from collections import Counter, deque
from contextlib import ExitStack, contextmanager
from datetime import datetime, timezone
from pathlib import Path

import stop

HERE = Path(__file__).resolve().parent
STAGE = Path('/var/tmp/cfdw-xs-r1')
SOLVER = STAGE / 'su2-install/bin/SU2_CFD'
PIN = '12eb826f049ef7f67df974dfcb44cf36ee07c0f8'
SHARED = Path('/mnt/d/Projects/CFD-Workbench/.tmp-cfd')
PROC = Path('/proc')
TYPES = {10: ('tet', 4), 12: ('hex', 8), 13: ('prism', 6), 14: ('pyramid', 5)}
FLAGS = {'JOIN-HOLD', 'JOIN-PENDING', 'SOLVER-BUSY'}
SAMPLES = 50
TAIL = 20
FOLDERS = re.compile(r'''(?:(?<=[\s"'(=:,\[])|^)(?:[A-Za-z]:[\\/]|/(?!/))(?:[^\s"'),:\]\\/]*[\\/])*''')


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def census(f):
    """Stream the r2 format. Topology and positive volumes are r2's responsibility."""
    def field(key):
        name, _, value = f.readline().partition(b'=')
        require(name.strip() == key and value.strip(), 'bad mesh field ' + key.decode())
        return value.strip()

    require(field(b'NDIME') == b'3', 'need a 3D mesh')
    cells = int(field(b'NELEM'))
    counts = Counter()
    for _ in range(cells):
        row = f.readline().split()
        require(row and int(row[0]) in TYPES, 'bad element')
        name, size = TYPES[int(row[0])]
        require(len(row) == size + 1, 'expected r2 connectivity')
        counts[name] += 1
    nodes = int(field(b'NPOIN'))
    require(cells > 0 and nodes > 0, 'empty mesh')
    y = array('d')
    for i in range(nodes):
        row = f.readline().split()
        require(len(row) == 4 and int(row[3]) == i, 'wrong r2 node id')
        y.append(float(row[1]))
    require(int(field(b'NMARK')) == 3, 'need three markers')
    markers = {}
    span = 0
    for _ in range(3):
        name = field(b'MARKER_TAG').decode('ascii')
        n = int(field(b'MARKER_ELEMS'))
        require(name in ('wing', 'symmetry', 'farfield') and name not in markers and n > 0,
                'bad marker set')
        markers[name] = n
        for _ in range(n):
            face = list(map(int, f.readline().split()))
            require(face and len(face) == {5: 4, 9: 5}.get(face[0]), 'bad boundary face')
            for i in face[1:]:
                require(0 <= i < nodes and y[i] >= -1e-10, 'bad half-domain boundary')
                if name == 'symmetry':
                    require(abs(y[i]) <= 1e-10, 'root off y=0')
                if name == 'wing':
                    span = max(span, y[i])
    require(span > 0 and not f.readline(), 'bad wing or trailing data')
    return dict(cells=cells, nodes=nodes, cell_types=dict(counts), markers=markers,
                wing_span_y_m=span)


def inspect(path):
    with path.open('rb') as f:
        return dict(sha256=sha(path), **census(f))


def prepare(source, target):
    if not source.is_dir():
        shutil.copyfile(source, target)
        return None
    converter = HERE.parent/'su2-wing-mesh'/'wing.py'
    start = time.monotonic()
    out = subprocess.check_output([sys.executable, '-B', converter, source, target],
                                  stderr=subprocess.STDOUT)
    elapsed = time.monotonic()-start
    require(b'PASS conversion' in out.splitlines(), 'r2 conversion incomplete')
    return elapsed


def check_example(mesh):
    require(abs(mesh['wing_span_y_m']-.45) < 1e-7, 'example half-span mismatch')


def render(sref, cref, count):
    require(all(math.isfinite(x) and x > 0 for x in (sref/2, cref)), 'invalid reference')
    text = (HERE / 'wing.cfg.in').read_text(encoding='ascii')
    for key, value in dict(AREA=sref/2, CHORD=cref, COUNT=count, AFTER=count+1).items():
        text = text.replace('@'+key+'@', str(value))
    require('@' not in text, 'unfilled setting')
    return text


def plan(mode, window, ranks):
    if mode == 'measure':
        require(ranks is None, 'measure uses 6 then 8 ranks')
        return [(6, SAMPLES), (8, SAMPLES)]
    require(mode == 'solve' and window, 'solve requires --window')
    require(ranks is None or ranks > 0, 'invalid ranks')
    return [(ranks or 6, stop.CAP)]


def command(ranks):
    osc = ['--mca', 'osc', 'pt2pt'] if ranks == 1 else []
    return ['mpirun', '-n', str(ranks), *osc, str(SOLVER), 'wing.cfg']


def clear(flags, processes):
    blocked = FLAGS.intersection(flags)
    require(not blocked, 'busy ' + ','.join(sorted(blocked)))
    for name in processes:
        require(not (name.startswith('SU2_CFD') or name.endswith('Foam') or
                     name in {'foamRun', 'foamMultiRun', 'mpiexec', 'mpirun', 'orterun', 'prterun'}),
                'solver or MPI launcher active')


def processes():
    for p in PROC.iterdir():
        if p.name.isdecimal():
            try:
                yield (p/'comm').read_text().strip()
                argv = (p/'cmdline').read_bytes().split(b'\0')
                yield os.path.basename(os.fsdecode(argv[0]))
            except (FileNotFoundError, ProcessLookupError):
                continue


def check(folders, owned=False):
    for folder in folders:
        flags = {p.name for p in folder.iterdir()}
        if owned:
            flags.discard('SOLVER-BUSY')
        clear(flags, [])
    clear([], processes())


@contextmanager
def lease(folders):
    check(folders)
    token = 'su2-r3 ' + os.urandom(12).hex()
    with ExitStack() as stack:
        for folder in folders:
            lock = folder / 'SOLVER-BUSY'
            with lock.open('x') as f:
                f.write(token)
            stack.callback(release, lock, token)

        def guard():
            for folder in folders:
                require((folder/'SOLVER-BUSY').read_text() == token, 'solver lease lost')
            check(folders, owned=True)

        guard()
        yield guard


def release(lock, token):
    if lock.exists() and lock.read_text() == token:
        lock.unlink()


def cpu_times():
    times = list(map(int, (PROC/'stat').read_text().splitlines()[0].split()[1:9]))
    return sum(times), times[3]


def machine():
    model = re.search(r'^model name\s*:\s*(.+)$', (PROC/'cpuinfo').read_text(), re.M)
    name = model[1].strip() if model else None
    if not name:
        # Same registry value as tools/solver_time/machine.py:45-47 on ARM64.
        reg = Path('/mnt/c/Windows/System32/reg.exe')
        if reg.exists():
            try:
                data = subprocess.check_output([str(reg), 'query',
                    r'HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0',
                    '/v', 'ProcessorNameString'], stderr=subprocess.DEVNULL, timeout=5)
                name = data.partition(b'REG_SZ')[2].decode(errors='replace').strip() or None
            except (OSError, subprocess.SubprocessError):
                pass
    mem = re.search(r'^MemTotal:\s*(\d+) kB', (PROC/'meminfo').read_text(), re.M)
    total, free = cpu_times()
    time.sleep(2)
    t, f = cpu_times()
    fraction = (f-free)/(t-total) if t > total else None
    return dict(processor=name, architecture=platform.machine(), memory_kib=int(mem[1]) if mem else None,
                idle=fraction >= .95 if fraction is not None else None, idle_fraction=fraction)


def peak(previous, rss, ranks):
    if len(rss) != ranks or min(rss) <= 0:
        return previous
    return max(previous or 0, sum(rss))


def sample_rss(done, ranks, record):
    # Open MPI may put ranks in separate process groups. Count one synchronous
    # snapshot only if all ranks are visible and executing the pinned binary.
    while not done.is_set():
        rss = []
        for p in PROC.iterdir():
            if not p.name.isdecimal():
                continue
            try:
                if (p/'comm').read_text().strip() == 'SU2_CFD' and (p/'exe').samefile(SOLVER):
                    m = re.search(r'^VmRSS:\s*(\d+) kB', (p/'status').read_text(), re.M)
                    if m:
                        rss.append(int(m[1]))
            except OSError:
                continue
        record['peak_rss_kib'] = peak(record['peak_rss_kib'], rss, ranks)
        done.wait(.25)


def diagnostic(line, record):
    if 'Release 8.5.0 "Harrier"' in line:
        record['version'] = '8.5.0'
    if 'Turbulence model:' in line:
        record['sa_noft2'] = line.split('Turbulence model:')[-1].strip() == 'Spalart-Allmaras-noft2'
    for label, key in [('Angle of attack (deg)', 'angle_deg'), ('Preproc. Time (s)', 'preprocess_s'),
                       ('Compute Time (s)', 'solve_s')]:
        match = re.search(re.escape(label) + r':\s*([-+0-9.eE]+)', line)
        if match:
            v = float(match[1])
            if math.isfinite(v) and (key == 'angle_deg' or v > 0):
                record[key] = v


def clean(line):
    """The line without folders, computer name and user name. File names stay."""
    line = FOLDERS.sub('<folder>/', line)
    line = re.sub(r'\[[^\]\s:]+:(\d+)\]', r'[<computer>:\1]', line)
    names = [(platform.node(), '<computer>'), (getpass.getuser(), '<user>')]
    for name, word in names:
        if name and name != 'root':
            line = re.sub(rf'\b{re.escape(name)}\b', word, line)
    return line


def follow(stream, record, out):
    """Read the solver's output to its end: the known lines into the record, every line, cleaned, into the log."""
    tail = deque(maxlen=TAIL)
    for raw in stream:
        line = raw.decode(errors='replace')
        diagnostic(line, record)
        kept = clean(line.rstrip())
        out.write(kept + '\n')
        tail.append(kept)
    record['last_output'] = list(tail)


def execute(folder, ranks, record):
    done = threading.Event()
    monitor = threading.Thread(target=sample_rss, args=(done, ranks, record))
    start = time.monotonic()
    with subprocess.Popen(command(ranks), cwd=folder, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                          start_new_session=True) as child:
        monitor.start()
        try:
            with (folder/'solver.log').open('w', encoding='utf-8', buffering=1) as out:
                follow(child.stdout, record, out)
            record['exit_code'] = child.wait()
        finally:
            if child.poll() is None:
                os.killpg(child.pid, signal.SIGTERM)
                try:
                    child.wait(timeout=15)
                except subprocess.TimeoutExpired:
                    os.killpg(child.pid, signal.SIGKILL)
                    child.wait()
            record['wall_s'] = time.monotonic()-start
            done.set()
            monitor.join()


def timing(idle, host_load):
    """The runner sees Linux alone, so it can refuse a time and never vouch for one: null is unknown."""
    reason = host_load or ('the Linux system was not idle at the start' if idle is False else None)
    return dict(timing_valid=False if reason else None, timing_invalid_reason=reason)


def trial(root, mesh, build, sref, cref, ranks, count, guard, conversion_s=None, host_load=None):
    folder = root / f'ranks-{ranks}'
    folder.mkdir()
    (folder/'wing.su2').symlink_to(root/'wing.su2')
    (folder/'wing.cfg').write_text(render(sref, cref, count), encoding='ascii')
    record = dict(solver='SU2_CFD', version=None, build=build, mesh=mesh, ranks=ranks,
                  sref_m2=sref, reference_area_m2=sref/2, reference_length_m=cref, angle_deg=None,
                  start='cold', conversion_s=conversion_s, partition_s=None, preprocess_s=None, solve_s=None,
                  sa_noft2=None, mode='measure' if count == SAMPLES else 'solve',
                  wall_s=None, iterations_requested=count, iterations=None, median_iteration_s=None,
                  peak_rss_kib=None, exit_code=None, stop_rule=stop.RULE, result='forces not settled',
                  status='failed', **machine())
    record.update(timing(record['idle'], host_load))
    guard()
    record['utc'] = datetime.now(timezone.utc).isoformat()
    print(f'Starting {ranks} ranks, {count} iterations', flush=True)
    try:
        execute(folder, ranks, record)
        history = folder/'history.csv'
        if history.is_file():
            with history.open(encoding='utf-8-sig', newline='') as stream:
                record.update(stop.analyze(stream))
        require(record['exit_code'] == 0 and record['version'] and record['angle_deg'] == 3
                and record['sa_noft2'], 'solver, version, SA or angle check failed')
        require(record['iterations'] == count, 'incomplete history')
        require(count < stop.WINDOW or record.get('CMy') is not None, 'missing pitch')
        require(record['median_iteration_s'] and record['peak_rss_kib'], 'missing timing or RSS')
        record['status'] = 'complete'
        record.pop('last_output', None)
    finally:
        if record['status'] != 'complete':
            record.update(result='forces not settled', reason='incomplete run')
        data = json.dumps(record, indent=2, allow_nan=False)
        (folder/'run.json').write_text(data+'\n', encoding='utf8')
        print(data, flush=True)
    return count == SAMPLES or record['result'] == 'forces settled'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=['inspect', 'measure', 'solve'])
    parser.add_argument('mesh', type=Path)
    parser.add_argument('--example', action='store_true')
    parser.add_argument('--sref', type=float, help='full product area in m2')
    parser.add_argument('--cref', type=float, help='product mean chord in m')
    parser.add_argument('--ranks', type=int)
    parser.add_argument('--window', action='store_true', help='Coordinator allocated the solve window')
    parser.add_argument('--host-load', metavar='REASON', help='other work runs on the host: no time counts')
    args = parser.parse_args()
    if args.mode == 'inspect':
        print(json.dumps(inspect(args.mesh), indent=2))
        return 0
    runs = plan(args.mode, args.window, args.ranks)
    if args.example:
        require(args.sref is None and args.cref is None, 'choose one reference source')
        sref, cref = .108, .12
    else:
        require(args.sref and args.cref, 'supply --example or both --sref and --cref')
        sref, cref = args.sref, args.cref
    render(sref, cref, runs[0][1])
    require(os.getenv('WSL_DISTRO_NAME') == 'cfdw-openfoam2512-arm64', 'wrong WSL distribution')
    require(SHARED.is_dir() and os.access(SOLVER, os.X_OK), 'need shared locks and stage 0')
    pin = subprocess.check_output(['git', '-C', STAGE/'SU2', 'rev-parse', 'HEAD'],
                                  stderr=subprocess.DEVNULL, text=True).strip()
    require(pin == PIN, 'stage 0 source pin differs')
    build = dict(source_pin=pin, binary_sha256=sha(SOLVER))
    local = HERE.parents[2] / '.tmp-cfd'
    local.mkdir(exist_ok=True)
    folders = [SHARED] if SHARED.samefile(local) else [SHARED, local]
    with lease(folders) as guard:
        root = Path(tempfile.mkdtemp(prefix='wing-', dir=STAGE))
        print('Scratch:', root.name, flush=True)
        conversion_s = prepare(args.mesh, root/'wing.su2')
        mesh = inspect(root/'wing.su2')
        if args.example:
            check_example(mesh)
        for ranks, count in runs:
            if not trial(root, mesh, build, sref, cref, ranks, count, guard, conversion_s, args.host_load):
                return 1
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (ValueError, OSError, subprocess.SubprocessError) as error:
        sys.exit(str(error) if isinstance(error, ValueError) else type(error).__name__)
