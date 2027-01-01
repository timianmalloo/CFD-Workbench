"""Offline FR-075 force statistic. No SU2 residual or mesh verdict."""
import csv
import json
import math
import statistics
import sys

WINDOW = 200
CAP = 4000
BANDS = {'CL': 6e-5, 'CD': 1.2e-5}
RULE = dict(window=WINDOW, bands=BANDS, margin=3, ratio_limit=.9, cap=CAP,
            test='FR-075 forces only, final four windows, also before cap at limit')


def rest(a, b, c, band):
    step = c - b
    ratio = step / (b - a) if b != a else 0
    if abs(step) <= .001 * band or ratio <= 0:
        return 3 * abs(step)
    return 3 * abs(step) * ratio / (1 - ratio) if ratio < .9 else None


def window_mean(values):
    # Preserve the product's forward binary64 accumulation at band edges.
    total = 0.
    for value in values:
        total += value
    if not math.isfinite(total):
        raise ValueError('nonfinite sum')
    return total / WINDOW


def stats(values, band):
    if len(values) < WINDOW:
        return None
    last = values[-WINDOW:]
    half = (max(last) - min(last)) / 2
    means = [window_mean(values[end-WINDOW:end])
             for end in range(len(values), max(WINDOW-1, len(values)-4*WINDOW), -WINDOW)]
    drift = None
    if band and len(means) == 4:
        d, c, b, a = means
        now, before = rest(b, c, d, band), rest(a, b, c, band)
        if now is not None and before is not None:
            drift = max(now, before)
    if not all(math.isfinite(v) for v in [means[0], half, drift or 0]):
        raise ValueError('nonfinite statistic')
    return dict(mean=means[0], half_band=half, drift=drift)


def settled(s, band):
    return (s is not None and s['drift'] is not None and
            max(s['half_band'], s['drift']) <= band)


def analyze(stream):
    report = dict(result='forces not settled', reason='invalid history', residuals='not judged',
                  grid_uncertainty='not quantified', iterations=None,
                  CL=None, CD=None, CMy=None, median_iteration_s=None, iteration_sum_s=None)
    try:
        rows = csv.reader(stream, skipinitialspace=True)
        keys = [k.strip() for k in next(rows)]
        if len(keys) != len(set(keys)) or not {'Inner_Iter', 'CL', 'CD'} <= set(keys):
            return report
        series = {k: [] for k in ('CL', 'CD', 'CMy', 'Time(sec)') if k in keys}
        for i, row in enumerate(rows):
            if len(row) != len(keys) or i >= CAP:
                return report
            values = dict(zip(keys, map(float, row)))
            if values['Inner_Iter'] != i or not all(map(math.isfinite, values.values())):
                return report
            for k in series:
                series[k].append(values[k])
        n = len(series['CL'])
        report['iterations'] = n or None
        times = series.pop('Time(sec)', [])
        if times and min(times) > 0:
            report['iteration_sum_s'] = math.fsum(times)
            report['median_iteration_s'] = statistics.median(times)
        for k, v in series.items():
            report[k] = stats(v, BANDS.get(k))
        report['reason'] = 'too short' if n < 4*WINDOW else 'band or drift'
        if all(settled(report[k], b) for k, b in BANDS.items()):
            if n == CAP and not all(settled(stats(series[k][:-1], b), b) for k, b in BANDS.items()):
                report['reason'] = 'first pass at limit refused'
            else:
                report.update(result='forces settled', reason='force statistic only')
    except (ValueError, StopIteration, csv.Error, OverflowError):
        pass
    return report


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit('usage: python stop.py history.csv')
    try:
        with open(sys.argv[1], encoding='utf-8-sig', newline='') as stream:
            result = analyze(stream)
    except OSError:
        sys.exit('forces not settled (history unavailable)')
    print(json.dumps(dict(stop_rule=RULE, **result), indent=2, allow_nan=False))
    sys.exit(0 if result['result'] == 'forces settled' else 1)
