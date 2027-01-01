"""The rule of README, section 2 (stdlib only). Its plants: test_judge.py.

    py -3.15 judge.py may <wing> <level>                         may this solve start? exit 0: yes; exit 3: refused, with a name
    py -3.15 judge.py close <wing> <level> <case dir> <exit>     records one ended solve of run.sh in results.csv and its outcome in series.csv
    py -3.15 judge.py <wing>                                     the verdict against the example, for the levels that are there

A verdict exists only for a complete, ordered, unique set of finite figures of usable runs. Anything else is a Refused with a name.
Only GO ON allows a next solve; every other outcome, a refusal too, ends the series of that wing.
"""

from csv import DictReader, DictWriter
import io
from datetime import datetime, timezone
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys

from program import Refused

HERE = Path(__file__).resolve().parent
TABLE, SERIES, MESHES = HERE / "results.csv", HERE / "series.csv", HERE / "meshes.tsv"
LEVELS = {"coarse": "1", "medium": "1.15", "fine": "1.3225"}  # the refinement of each, as meshes.tsv writes it
MESH_NAME = {"example": "example", "wider-root": "wider-root-140"}  # the wing's name in meshes.tsv
POSITIVE, CREEP, YPLUS = ("cl", "cd"), ("cl_creep", "cd_creep"), {"yplus_p95": 1.0, "yplus_max": 2.0}
SOURCE = {"example": "373a939f589354724f8b0a58d5c3707562831fe3fc0caf356a0990708c2bda64",  # SHA-256 of the two .foil files
          "wider-root": "16528ace6565eae3a5c3a3f4bcfc54af9dbec687f8cd388997ba87ed622d1ad9"}
CASE = {"speed": 7.0, "alpha": 3.0, "temperature": 15.0, "salinity": 35.16504, "mesher": "structured",
        "scheme": "SpalartAllmaras; bounded Gauss linearUpwind grad(U); bounded Gauss upwind; Gauss linear corrected; corrected",
        "first_cell": 1.4e-6, "cl_band": 6e-5, "cd_band": 1.2e-5}  # README, section 2; first_cell before the refinement
FIELDS = ("wing", "level", "run", "source", *CASE, "cells", "gate", *YPLUS, "iterations", "capped", "state", *POSITIVE, *CREEP)
OUTCOME = ("wing", "level", "run", "utc", "outcome", "reason")
GOOD_END = ("CANCELS", "CANNOT TELL", "DOES NOT CANCEL")
LIMIT = 4000
SHARE, SAFETY, BAR = 0.5, 3.0, 4.0  # half of the mean step of the two wings; the factor of FR-086; today's bar in per cent of drag


def read(path, fields):
    whole = path.read_bytes().decode("utf-8").replace("\r\n", "\n")
    table = DictReader(io.StringIO(whole[:whole.rfind("\n") + 1], newline=""))  # a last line without its end is a write that broke off: no row
    rows = list(table)
    if tuple(table.fieldnames or ()) != fields or any(None in r or None in r.values() for r in rows):
        raise Refused("TABLE-SHAPE", f"{path.name} has other columns, or a row that is short or long")
    return rows


def append(path, fields, row):
    """The whole table with one row more, in a file beside it that then takes its name."""
    rows, part = read(path, fields), path.with_name(path.name + ".part")
    with open(part, "w", newline="", encoding="utf-8") as stream:
        out = DictWriter(stream, fields, lineterminator="\n")
        out.writeheader()
        out.writerows([*rows, row])
        stream.flush()
        os.fsync(stream.fileno())
    os.replace(part, path)


def mesh_cells():
    lines = [line.split("\t") for line in MESHES.read_text(encoding="utf-8").splitlines()]
    return {(c[1], c[3]): int(c[4]) for c in lines if c[0] == "mesh"}


def number(row, field):
    try:
        value = float(row[field])
    except ValueError:
        value = math.nan
    if not math.isfinite(value):
        raise Refused("NOT-FINITE", f"{row['wing']} {row['level']}: {field} is '{row[field]}'")
    return value


def same(text, wanted):
    if isinstance(wanted, str):
        return text == wanted
    try:
        return math.isclose(float(text), wanted, rel_tol=1e-9)
    except ValueError:
        return False


def usable(row, cells):
    """The figures of one run, or the name of what is wrong with it."""
    who = f"{row['wing']} {row['level']}"
    for field, wanted in {"source": SOURCE[row["wing"]], **CASE}.items():
        if not same(row[field], wanted):
            raise Refused("OTHER-CASE", f"{who}: {field} is '{row[field]}', and the rule has {wanted}")
    if row["gate"] != "passed":
        raise Refused("MESH-REFUSED", f"{who}: the mesh gate says '{row['gate']}'")
    if row["capped"] != "false" or not 0 < number(row, "iterations") < LIMIT:
        raise Refused("RUN-CAPPED", f"{who}: reached the limit: '{row['capped']}', {row['iterations']} iterations of {LIMIT}")
    if row["state"] != "Converged":
        raise Refused("RUN-NOT-USABLE", f"{who}: the product's label is '{row['state']}'")
    for field, limit in YPLUS.items():
        if not 0 < number(row, field) <= limit:
            raise Refused("Y-PLUS", f"{who}: {field} {row[field]}, limit {limit:g}")
    if row["cells"] != str(cells):
        raise Refused("OTHER-MESH", f"{who}: {row['cells']} cells, and {cells} in meshes.tsv")
    out = {"cells": cells, **{f: number(row, f) for f in POSITIVE + CREEP}}
    if min(out[f] for f in POSITIVE) <= 0 or min(out[f] for f in CREEP) < 0:
        raise Refused("NOT-POSITIVE", f"{who}: a coefficient at or under zero, or a creep under zero")
    return out


def runs_of(rows, wing, whole=False):
    """The usable runs of a wing by level. `whole`: all three must be there; else the first one, two or three, with no gap."""
    if wing not in MESH_NAME:
        raise Refused("UNKNOWN-WING", f"'{wing}' has no meshes in this study")
    mine = [r for r in rows if r["wing"] == wing]
    names, order = [r["level"] for r in mine], list(LEVELS)
    if set(names) - set(order):
        raise Refused("UNKNOWN-LEVEL", f"{wing}: {', '.join(sorted(set(names) - set(order)))}")
    if len(set(names)) != len(names):
        raise Refused("DUPLICATE-LEVEL", f"{wing}: {', '.join(names)}")
    ids = [r["run"] for r in rows]
    if "" in ids or len(set(ids)) != len(ids):
        raise Refused("DUPLICATE-RUN", "a run stands twice in the table, or has no id")
    if not names or set(names) != set(order[:len(names)]) or (whole and len(names) != len(order)):
        raise Refused("LEVELS-INCOMPLETE", f"{wing}: {', '.join(names) or 'no run'}")
    if names != order[:len(names)]:
        raise Refused("LEVELS-UNORDERED", f"{wing}: {', '.join(names)}")
    cells = mesh_cells()
    return {r["level"]: usable(r, cells[MESH_NAME[wing], LEVELS[r["level"]]]) for r in mine}


def pair(one, two, low, high):
    """Between two levels: the step of each wing's drag, the step of their difference, the noise, the mean refinement ratio, the bars."""
    e1, e2 = one[low]["cd"] - one[high]["cd"], two[low]["cd"] - two[high]["cd"]
    noise = sum(w[level]["cd_creep"] for w in (one, two) for level in (low, high))
    ratio = sum((w[high]["cells"] / w[low]["cells"]) ** (1 / 3) for w in (one, two)) / 2
    drag = (one[high]["cd"] + two[high]["cd"]) / 2
    bars = [100 * SAFETY * (abs(e1 - e2) + noise) / (ratio ** p - 1) / drag for p in (1, 2)]
    return e1, e2, abs(e1 - e2), noise, ratio, bars


def agree(rows, series, wing):
    """Each run of the wing has its line in the series, and no line is a bad end or an end before the last."""
    mine = [s for s in series if s["wing"] == wing]
    for s in mine:
        if s["outcome"] != "GO ON" and not (s is mine[-1] and s["outcome"] in GOOD_END):
            raise Refused("ENDED-BADLY", f"{wing} {s['level']} stands in series.csv as {s['outcome']}")
    if [(s["level"], s["run"]) for s in mine] != [(r["level"], r["run"]) for r in rows if r["wing"] == wing]:
        raise Refused("TABLES-DISAGREE", f"results.csv and series.csv do not hold the same runs of {wing}")
    return mine[-1]["outcome"] if mine else None


def verdict(rows, series, wing, say=print):
    """The verdict of the two tables as they stand: a level that ended badly earns none, whatever its figures are."""
    runs_of(rows, wing)
    ended = agree(rows, series, wing)
    outcome, reason = weighed(rows, wing, say)
    if ended in GOOD_END and ended != outcome:
        raise Refused("TABLES-DISAGREE", f"series.csv says {ended} and the figures {outcome}")
    return outcome, reason


def weighed(rows, wing, say=print):
    """Takes the rows as they stand in the table, so that nobody can weigh figures that were not checked. Returns (outcome, reason)."""
    one, two = runs_of(rows, "example", whole=True), runs_of(rows, wing)
    if wing == "example":
        raise Refused("UNKNOWN-WING", "the example is not compared with itself")

    def weigh(low, high):
        e1, e2, s, noise, ratio, bars = values = pair(one, two, low, high)
        say(f"{low} to {high}: steps {e1:+.3e} and {e2:+.3e}, their difference {s:.3e}, noise {noise:.2e}, ratio {ratio:.3f}; "
            f"bar {bars[0]:.2f} % of the mean drag at order 1, {bars[1]:.2f} % at order 2")
        return *values, (abs(e1) + abs(e2)) / 2

    if "medium" not in two:
        return "GO ON", "the coarse run is usable: the medium solve may run"
    _, _, s1, n1, _, _, usual = weigh("coarse", "medium")
    if s1 - n1 > SHARE * usual:
        return "DOES NOT CANCEL", "from coarse to medium"
    if "fine" not in two:
        return "GO ON", "not refused at the medium level: the fine solve may run"
    _, _, s2, n2, *_ = weigh("medium", "fine")
    _, _, s, noise, _, bars, usual = weigh("coarse", "fine")
    if s - noise > SHARE * usual:
        return "DOES NOT CANCEL", "from coarse to fine"
    if s2 > s1 + n1 + n2:
        return "CANNOT TELL", "the difference moves more on the finer step than on the coarser one"
    if s + noise <= SHARE * usual and bars[0] < BAR:
        return "CANCELS", f"bar {bars[0]:.2f} % of the mean drag at order 1"
    return "CANNOT TELL", "the noise alone is over a quarter of the mean step" if noise > usual / 4 else "between the two lines, or a bar of 4 % and more"


def may(rows, series, wing, level):
    """Refuses a solve that the series does not ask for."""
    if level not in LEVELS:
        raise Refused("UNKNOWN-LEVEL", level)
    order = list(LEVELS)
    before = order[:order.index(level)]
    mine = [s for s in series if s["wing"] == wing]
    for s in mine:
        if s["outcome"] != "GO ON":
            raise Refused("SERIES-ENDED", f"{wing} ended at {s['level']}: {s['outcome']}, {s['reason']}")
    if level in [s["level"] for s in mine]:
        raise Refused("ALREADY-SOLVED", f"{wing} {level}")
    if [s["level"] for s in mine] != before:
        raise Refused("LEVEL-BEFORE-MISSING", f"{wing} {level} needs {', '.join(before) or 'nothing'} and has {', '.join(s['level'] for s in mine) or 'nothing'}")
    agree(rows, series, wing)
    if before:
        outcome, reason = verdict(rows, series, wing, lambda text: None)
        if outcome != "GO ON":
            raise Refused("TABLES-DISAGREE", f"series.csv says GO ON and the judge {outcome}, {reason}")
    else:
        runs_of(rows, "example", whole=True)


def case_of(case, run_id, recorded):
    """What was solved, as the saved project and the case folder of the run state it."""
    saved = json.loads((case / "case.cfdw.json").read_text(encoding="utf-8"))
    run = next(r for r in saved["cfd"]["runs"] if r["runId"] == run_id)
    folder = case / "runs/runs" / run["runKey"]
    mesh, schemes, model = ((folder / name).read_text(encoding="utf-8") for name in ("system/structuredMeshDict", "system/fvSchemes", "constant/turbulenceProperties"))

    def said(text, pattern):
        found = re.findall(pattern, text, re.M | re.S)
        return found[0] if len(found) == 1 else "not recorded"

    scheme = "; ".join((said(model, r"^\s*RASModel\s+(\w+);"), said(schemes, r"^\s*div\(phi,U\)\s+([^;]+);"), said(schemes, r"^\s*div\(phi,nuTilda\)\s+([^;]+);"),
                        said(schemes, r"laplacianSchemes\s*\{\s*default\s+([^;]+);\s*\}"), said(schemes, r"snGradSchemes\s*\{\s*default\s+([^;]+);\s*\}")))
    return {"source": next(a["sourceId"] for a in saved["accepted"] if a["id"] == run["inputs"]["acceptedId"]),
            "speed": run["op"]["speed"], "alpha": run["op"]["alphaDeg"], "temperature": run["water"]["temperatureC"], "salinity": run["water"]["salinityGPerKg"],
            "mesher": "structured", "scheme": scheme, "first_cell": said(mesh, r"^\s*firstLayerHeight\s+([^;]+);"),
            "cl_band": recorded.get("clHalfBandCap"), "cd_band": recorded.get("cdHalfBandCap")}


def row_of(wing, level, case):
    """One ended run as its record states it; what the record leaves out stands as 'not recorded' and is refused by the judge."""
    done = subprocess.run([sys.executable, str(HERE.parent / "fr084-angles" / "summary.py"), str(case)], capture_output=True, text=True, encoding="utf-8")
    try:
        s = json.loads(done.stdout)
        record = json.loads((Path(case) / "run.json").read_text(encoding="utf-8"))
        about = case_of(Path(case), record["runId"], record.get("residualSummary") or {})
    except (OSError, ValueError, KeyError, TypeError, StopIteration) as e:
        raise Refused("NO-RUN-RECORD", f"{wing} {level}: the run left no readable record of itself and its case") from e
    word = {True: "true", False: "false"}
    row = {"wing": wing, "level": level, "run": s["runId"], **about, "cells": s["cells"], "gate": {True: "passed", False: "failed"}.get(s["gatePassed"]),
           "yplus_p95": s["yPlusP95"], "yplus_max": s["yPlusMax"], "iterations": s["stopIteration"], "capped": word.get(s["ranToLimit"]),
           "state": (s["label"] or "no label").split(":")[0], "cl": s["cl"], "cd": s["cd"], "cl_creep": s["clDriftToCome"], "cd_creep": s["cdDriftToCome"]}
    return {k: "not recorded" if v is None else str(v) for k, v in row.items()}


def close(wing, level, case, code, table=TABLE, series=SERIES):
    """Every ended solve gets one line of series.csv, also one that left nothing. Returns the outcome."""
    row, ill = {"run": "none"}, None
    try:
        row = row_of(wing, level, case)
    except Refused as e:
        ill = e
    try:
        rows, lines = read(table, FIELDS), read(series, OUTCOME)
        known = row in rows and not any(s["run"] == row["run"] for s in lines)  # the run was written, and its line of the series broke off
        may([r for r in rows if not (known and r == row)], lines, wing, level)
    except Refused as e:
        print(f"REFUSED {e}; nothing was recorded")
        return None
    try:
        if ill:
            raise ill
        if not known:
            append(table, FIELDS, row)
        if code != "0":
            raise Refused("SOLVE-FAILED", f"{wing} {level}: the command line ended with {code}; gate {row['gate']}, label '{row['state']}'")
        outcome, reason = weighed(read(table, FIELDS), wing)
    except Refused as e:
        outcome, reason = f"REFUSED {e.args[0]}", e.args[1]
    append(series, OUTCOME, {"wing": wing, "level": level, "run": row["run"], "utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%MZ"), "outcome": outcome, "reason": reason})
    print(f"{wing} {level}: {outcome} ({reason})")
    return outcome


def main(words):
    try:
        if words[:1] == ["may"] and len(words) == 3:
            may(read(TABLE, FIELDS), read(SERIES, OUTCOME), *words[1:])
            print(f"{words[1]} {words[2]} may be solved")
        elif words[:1] == ["close"] and len(words) == 5:
            return 0 if close(*words[1:]) in ("GO ON", *GOOD_END) else 3
        elif len(words) == 1:
            outcome, reason = verdict(read(TABLE, FIELDS), read(SERIES, OUTCOME), words[0])
            print(f"VERDICT: {outcome} ({reason})")
        else:
            print(__doc__)
            return 2
    except Refused as e:
        print(f"REFUSED {e}")
        return 3
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
