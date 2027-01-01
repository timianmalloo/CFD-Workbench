"""The plants of the judge and of the program check (stdlib only). Solves nothing; needs no build.

    py -3.15 [-O] test_judge.py [<root of the pinned build>]      with the root: the same plants on its real assemblies too
"""

from contextlib import redirect_stdout
import io
import json
from pathlib import Path
import struct
import sys
import tempfile
from hashlib import sha256

import judge
import program
from program import Refused

PIN = "7b8f4d6256e016fbc6981400baf78d7d02c81437"
WING = "wider-root"
EXAMPLE = judge.read(judge.TABLE, judge.FIELDS)[:3]
CELLS = judge.mesh_cells()
failed = 0


def expect(name, wanted, act):
    """`wanted`: the outcome, or the name of the refusal. An exception without a name is a failure."""
    global failed
    try:
        got = act()
    except Refused as e:
        got = e.args[0]
    except Exception as e:  # noqa: BLE001 - a judge that falls over has not refused
        got = f"fell over: {type(e).__name__} {e}"
    failed += got != wanted
    print(f"{'PASS' if got == wanted else 'FAIL'} {name}: {got}" + ("" if got == wanted else f", wanted {wanted}"))


def second(steps=(1, 1), creep=1.0):
    """A second wing with 0.0005 more drag, whose distances to the fine level are `steps` times those of the example (medium, coarse)."""
    top = float(EXAMPLE[2]["cd"])
    share = {"fine": 0, "medium": steps[0], "coarse": steps[1]}
    return [{**r, "wing": WING, "run": "feed000" + str(i), "cells": str(CELLS["wider-root-140", judge.LEVELS[r["level"]]]),
             "source": judge.SOURCE[WING], "cd": repr(top + 5e-4 + share[r["level"]] * (float(r["cd"]) - top)), "cd_creep": repr(creep * float(r["cd_creep"]))} for i, r in enumerate(EXAMPLE)]


def of(two, one=EXAMPLE, said=lambda text: None):
    return judge.verdict(one + two, good(two), WING, said)[0]


def good(two, last="GO ON"):
    """The lines of series.csv that belong to these runs."""
    return [dict(wing=WING, level=r["level"], run=r["run"], utc="", outcome="GO ON" if r is not two[-1] else last, reason="") for r in two]


def put(at, **change):
    return [{**r, **change} if r["level"] == at else r for r in second()]


def judged():
    for name, two, wanted in (
            ("the same error on both wings", second(), "CANCELS"), ("an error 10 % larger", second((1.1, 1.1)), "CANCELS"),
            ("no error at all on the second wing", second((0, 0)), "DOES NOT CANCEL"), ("twice the error", second((2.2, 2.2)), "DOES NOT CANCEL"),
            ("the opposite error", second((-1, -1)), "DOES NOT CANCEL"), ("an error 60 % larger", second((1.6, 1.6)), "CANNOT TELL"),
            ("the same error, four times the creep", second(creep=4), "CANNOT TELL"),
            ("no error, seen at the medium level already", second((0, 0))[:2], "DOES NOT CANCEL"),
            ("the same error, two levels", second()[:2], "GO ON"), ("one level", second()[:1], "GO ON")):
        expect(name, wanted, lambda: of(two))
    grows = judge.verdict(EXAMPLE + second((2, 1.343), 0.1), good(second()), WING, lambda text: None)
    expect("the difference moves on the finer step only", "the difference moves more on the finer step than on the coarser one", lambda: grows[1])


def refused():
    figures = ("cl", "cd", "cl_creep", "cd_creep", "yplus_p95", "yplus_max", "iterations")
    for field in figures:
        for bad in ("nan", "inf", "-inf", "", "not recorded"):
            expect(f"{field} '{bad}' at the medium level", "NOT-FINITE", lambda: of(put("medium", **{field: bad})))
    expect("NaN drag, two levels", "NOT-FINITE", lambda: of(put("medium", cd="nan")[:2]))
    expect("NaN creep of the example", "NOT-FINITE", lambda: of(second(), [EXAMPLE[0], {**EXAMPLE[1], "cd_creep": "nan"}, EXAMPLE[2]]))
    expect("a creep under zero", "NOT-POSITIVE", lambda: of(put("fine", cd_creep="-1e-5")))
    expect("no drag", "NOT-POSITIVE", lambda: of(put("fine", cd="0")))
    expect("missing coarse", "LEVELS-INCOMPLETE", lambda: of(second()[1:]))
    expect("missing coarse, medium alone", "LEVELS-INCOMPLETE", lambda: of(second()[1:2]))
    expect("missing medium", "LEVELS-INCOMPLETE", lambda: of(second()[::2]))
    expect("no run", "LEVELS-INCOMPLETE", lambda: of([]))
    expect("the example without its fine run", "LEVELS-INCOMPLETE", lambda: of(second(), EXAMPLE[:2]))
    expect("coarse and medium in the other order", "LEVELS-UNORDERED", lambda: of([second()[k] for k in (1, 0, 2)]))
    expect("medium twice", "DUPLICATE-LEVEL", lambda: of(second() + [{**second()[1], "run": "feed0009"}]))
    expect("one run at two levels", "DUPLICATE-RUN", lambda: of(put("medium", run="feed0000")))
    expect("a run of the example as the second wing's", "DUPLICATE-RUN", lambda: of(put("medium", run=EXAMPLE[1]["run"])))
    expect("a level of another name", "UNKNOWN-LEVEL", lambda: of(put("fine", level="finest")))
    expect("another wing", "UNKNOWN-WING", lambda: judge.verdict(EXAMPLE, [], "tapered", lambda text: None))
    for bad in ("true", "True", "", "not recorded"):
        expect(f"capped '{bad}' at the medium level", "RUN-CAPPED", lambda: of(put("medium", capped=bad)))
    expect("4,000 iterations and no cap stated", "RUN-CAPPED", lambda: of(put("medium", iterations="4000")))
    expect("a refused mesh", "MESH-REFUSED", lambda: of(put("coarse", gate="failed")[:1]))
    expect("another label", "RUN-NOT-USABLE", lambda: of(put("medium", state="Completed")))
    expect("y+ over its limit", "Y-PLUS", lambda: of(put("fine", yplus_max="2.01")))
    for field, other in (("source", judge.SOURCE["example"]), ("speed", "7.5"), ("alpha", "2"), ("temperature", "20"), ("salinity", "0"), ("mesher", "gmsh"),
                         ("scheme", judge.CASE["scheme"].replace("corrected", "limited corrected 0.5", 1)), ("first_cell", "1.15e-06"), ("cl_band", "0.001"), ("cd_band", "0.0002")):
        expect(f"another {field}", "OTHER-CASE", lambda: of(put("medium", **{field: other})))
        for none in ("", "not recorded", "nan"):
            expect(f"{field} '{none}'", "OTHER-CASE", lambda: of(put("medium", **{field: none})))
    expect("the example at another speed", "OTHER-CASE", lambda: of(second(), [EXAMPLE[0], {**EXAMPLE[1], "speed": "8"}, EXAMPLE[2]]))
    three = second()
    ask = lambda lines: judge.verdict(EXAMPLE + three, lines, WING, lambda text: None)[0]
    expect("a verdict asked again", "CANCELS", lambda: ask(good(three, "CANCELS")))
    expect("a fine run that the series refused", "ENDED-BADLY", lambda: ask(good(three, "REFUSED SOLVE-FAILED")))
    expect("a medium run that the series refused", "ENDED-BADLY", lambda: ask([{**s, "outcome": "REFUSED RUN-CAPPED"} if s["level"] == "medium" else s for s in good(three)]))
    expect("a word that is no outcome", "ENDED-BADLY", lambda: ask(good(three, "CANCEL")))
    expect("a medium level where the series had ended", "ENDED-BADLY", lambda: ask([{**s, "outcome": "DOES NOT CANCEL"} if s["level"] == "medium" else s for s in good(three)]))
    expect("three runs and no line", "TABLES-DISAGREE", lambda: ask([]))
    expect("a line of another run", "TABLES-DISAGREE", lambda: ask([{**s, "run": "feed0009"} for s in good(three)]))
    expect("another end than the figures give", "TABLES-DISAGREE", lambda: ask(good(three, "CANNOT TELL")))
    expect("another mesh", "OTHER-MESH", lambda: of(put("fine", cells="11679804")))


def record(folder, level, **change):
    """A run record with the fields that summary.py reads, as the command line writes them."""
    r = {**next(x for x in second() if x["level"] == level), **change}
    case = Path(folder) / level
    force = case / "runs/runs/key/postProcessing/forceCoeffs/0"
    force.mkdir(parents=True)
    (force / "coefficient.dat").write_text(f"# Time Cd\n{r['iterations']} 0\n")
    (case / "run.json").write_text(json.dumps({
        "runId": r["run"], "state": "Completed", "convergedLabel": r["state"] + ": planted", "resources": {"cells": int(r["cells"])},
        "meshGate": {"passed": r["gate"] == "passed", "yPlusP95": float(r["yplus_p95"]), "yPlusMax": float(r["yplus_max"])},
        "residualSummary": {"clWindowMean": float(r["cl"]), "cdWindowMean": float(r["cd"]), "clDriftToCome": float(r["cl_creep"]), "cdDriftToCome": float(r["cd_creep"]),
                            "ranToIterationLimit": r["capped"] == "true", "clHalfBandCap": float(r["cl_band"]), "cdHalfBandCap": float(r["cd_band"])}}))
    (case / "case.cfdw.json").write_text(json.dumps({"accepted": [{"id": "a", "sourceId": r["source"]}], "cfd": {"runs": [{
        "runId": r["run"], "runKey": "key", "inputs": {"acceptedId": "a"}, "water": {"temperatureC": float(r["temperature"]), "salinityGPerKg": float(r["salinity"])},
        "op": {"speed": float(r["speed"]), "alphaDeg": float(r["alpha"])}}]}}))
    for name, text in {"system/structuredMeshDict": f"firstLayerHeight {r['first_cell']};\n", "constant/turbulenceProperties": "RASModel SpalartAllmaras;\n", "system/fvSchemes": SCHEMES}.items():
        path = case / "runs/runs/key" / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
    return case


SCHEMES = """divSchemes
{
    div(phi,U)          bounded Gauss linearUpwind grad(U);
    div(phi,nuTilda)    bounded Gauss upwind;
}
laplacianSchemes
{
    default             Gauss linear corrected;
}
snGradSchemes
{
    default             corrected;
}
"""


def torn():
    """A write that broke off counts as no row, and the step can be closed again."""
    with tempfile.TemporaryDirectory() as tmp, redirect_stdout(io.StringIO()):
        table, lines = Path(tmp) / "results.csv", Path(tmp) / "series.csv"
        judge.store(table, judge.FIELDS, EXAMPLE)
        lines.write_text(",".join(judge.OUTCOME) + "\n")
        case = record(tmp, "coarse")
        solve("coarse", case, "0", table, lines)
        whole, rows = lines.read_bytes(), table.read_bytes()
        head = len(",".join(judge.OUTCOME)) + 1
        seen = set()
        for cut in range(head, len(whole)):
            lines.write_bytes(whole[:cut])
            try:
                judge.may(judge.read(table, judge.FIELDS), judge.read(lines, judge.OUTCOME), WING, "medium")
                seen.add("medium may start")
            except Refused as e:
                seen.add(e.args[0])
        judge.store(lines, judge.OUTCOME, [judge.line(WING, "coarse", "none", judge.OPEN, judge.named(case))])
        try:
            judge.verdict(judge.read(table, judge.FIELDS), judge.read(lines, judge.OUTCOME), WING)
            opened = "a verdict"
        except Refused as e:
            opened = e.args[0]
        again = judge.close(WING, "coarse", case, False, table, lines)
        kept = table.read_bytes() == rows and len(judge.read(lines, judge.OUTCOME)) == 1
        left = sorted(p.name for p in Path(tmp).glob("*.part"))
    expect("a series line cut at every byte", {"LEVEL-BEFORE-MISSING"}, lambda: seen)
    expect("a verdict while a level is open", "LEVEL-OPEN", lambda: opened)
    expect("broken off between the two tables and closed again: one line, no second run", ("GO ON", True, []), lambda: (again, kept, left))


def solve(level, case, code, table, lines):
    """What run.sh does round a solve: the open line, the exit, the close."""
    judge.begin(WING, level, case, table, lines)
    case.mkdir(exist_ok=True)
    (case / "exit").write_text(code)
    return judge.close(WING, level, case, False, table, lines)


def folders():
    """Two folders of the same name outside of the checkout: the open line belongs to one of them."""
    with tempfile.TemporaryDirectory() as tmp, redirect_stdout(io.StringIO()):
        table, lines = Path(tmp) / "results.csv", Path(tmp) / "series.csv"
        judge.store(table, judge.FIELDS, EXAMPLE)
        judge.store(lines, judge.OUTCOME, [])
        mine, other = (Path(tmp) / part / "wider-root-coarse" for part in ("mine", "other"))
        for folder in (mine, other):
            folder.mkdir(parents=True)
        judge.begin(WING, "coarse", mine, table, lines)

        def ask(folder):
            try:
                judge.close(WING, "coarse", folder, True, table, lines)
                said = "closed"
            except Refused as e:
                said = e.args[0]
            return said, len(judge.read(lines, judge.OUTCOME)), tmp in lines.read_text(encoding="utf-8")

        wrong, right = ask(other), ask(mine)
    expect("--stopped with another folder of the same name: the line stays, and holds no path", ("OTHER-FOLDER", 1, False), lambda: wrong)
    expect("--stopped with its own folder", ("closed", 0, False), lambda: right)


def series():
    """A bad end is recorded and no later solve may start."""
    def play(*ends):
        with tempfile.TemporaryDirectory() as tmp, redirect_stdout(io.StringIO()):
            table, lines = Path(tmp) / "results.csv", Path(tmp) / "series.csv"
            judge.store(table, judge.FIELDS, EXAMPLE)
            lines.write_text(",".join(judge.OUTCOME) + "\n")
            for level, change, code in ends:
                case = Path(tmp) / "nothing" if change is None else record(tmp, level, **change)
                solve(level, case, code, table, lines)
            seen = [s["outcome"] for s in judge.read(lines, judge.OUTCOME)]
            after = list(judge.LEVELS)[len(ends)] if len(ends) < 3 else "fine"
            try:
                judge.may(judge.read(table, judge.FIELDS), judge.read(lines, judge.OUTCOME), WING, after)
                seen.append("the next may start")
            except Refused as e:
                seen.append(e.args[0])
            return " / ".join(seen)

    flat = {r["level"]: {"cd": r["cd"]} for r in second((0, 0))}
    expect("a usable coarse run", "GO ON / the next may start", lambda: play(("coarse", {}, "0")))
    expect("three usable runs", "GO ON / GO ON / CANCELS / SERIES-ENDED", lambda: play(("coarse", {}, "0"), ("medium", {}, "0"), ("fine", {}, "0")))
    expect("a refused mesh at the coarse level", "REFUSED SOLVE-FAILED / SERIES-ENDED", lambda: play(("coarse", {"gate": "failed", "state": "no label"}, "1")))
    expect("a refused mesh, exit 0", "REFUSED MESH-REFUSED / SERIES-ENDED", lambda: play(("coarse", {"gate": "failed"}, "0")))
    expect("a solve that left nothing", "REFUSED NO-RUN-RECORD / SERIES-ENDED", lambda: play(("coarse", None, "1")))
    expect("a capped medium run", "GO ON / REFUSED RUN-CAPPED / SERIES-ENDED", lambda: play(("coarse", {}, "0"), ("medium", {"capped": "true", "iterations": "4000"}, "0")))
    expect("NaN drag in the record", "GO ON / REFUSED NOT-FINITE / SERIES-ENDED", lambda: play(("coarse", {}, "0"), ("medium", {"cd": "nan"}, "0")))
    expect("does not cancel at the medium level", "GO ON / DOES NOT CANCEL / SERIES-ENDED", lambda: play(("coarse", flat["coarse"], "0"), ("medium", flat["medium"], "0")))
    expect("the default bands", "REFUSED OTHER-CASE / SERIES-ENDED", lambda: play(("coarse", {"cl_band": "0.001"}, "0")))
    header = [dict(wing=WING, level="coarse", run="feed0000", utc="", outcome="GO ON", reason="")]
    expect("medium before coarse", "LEVEL-BEFORE-MISSING", lambda: judge.may(EXAMPLE, [], WING, "medium"))
    expect("coarse a second time", "ALREADY-SOLVED", lambda: judge.may(EXAMPLE + second()[:1], header, WING, "coarse"))
    expect("a line of the series without its run", "TABLES-DISAGREE", lambda: judge.may(EXAMPLE, header, WING, "medium"))
    both = header + [{**header[0], "level": "medium", "run": "feed0001"}]
    expect("GO ON written over a pair that does not cancel", "TABLES-DISAGREE", lambda: judge.may(EXAMPLE + second((0, 0))[:2], both, WING, "fine"))


def programs(root):
    """Small assemblies, made here; and the real ones when their root is given."""
    source, data = {"a.cs": b"class A;", "b.csv": b"1;2"}, b"1;2"
    guid = bytes(range(1, 17))
    pdb = b"BSJB" + b"\0" * 8 + struct.pack("<I", 4) + b"v1\0\0" + struct.pack("<HH", 0, 1) + struct.pack("<II", 44, 20) + b"#Pdb\0\0\0\0"
    pdb = pdb.ljust(44, b"\0") + guid + b"\0" * 4 + sha256(source["a.cs"]).digest()
    dll = b"..1.0.0+" + PIN.encode() + b"\0" + guid + data

    def ask(d=dll, p=pdb, s=source):
        program.assembly("Small", d, p, PIN, s)
        return "taken"

    expect("a program of the pinned commit", "taken", ask)
    expect("a stale program: another commit", "PROGRAM-OTHER-COMMIT", lambda: ask(dll.replace(PIN.encode(), b"0" * 40)))
    expect("a program without a stamp", "PROGRAM-OTHER-COMMIT", lambda: ask(dll.replace(PIN.encode(), b"")))
    expect("a stale program: another source, the same commit", "PROGRAM-OTHER-SOURCE", lambda: ask(s={**source, "a.cs": b"class B;"}))
    expect("another embedded file", "PROGRAM-OTHER-SOURCE", lambda: ask(s={**source, "b.csv": b"1;3"}))
    expect("the symbol file of another build", "PROGRAM-SYMBOLS", lambda: ask(p=pdb.replace(guid, b"\xff" * 16)))
    expect("no git tree", "PROGRAM-NO-TREE", lambda: program.check(Path(tempfile.gettempdir()) / "no-such-tree", PIN))
    if root:
        home = Path(root)
        real = {"d": (home / program.BIN / "CfdWorkbench.Core.dll").read_bytes(), "p": (home / program.BIN / "CfdWorkbench.Core.pdb").read_bytes()}
        mesher = "src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs"
        text = (home / mesher).read_bytes()
        expect("the pinned program as it stands", True, lambda: program.check(home, PIN).startswith("program: 4"))
        expect("its mesher", "taken", lambda: ask(real["d"], real["p"], {mesher: text}))
        expect("its mesher with one byte more", "PROGRAM-OTHER-SOURCE", lambda: ask(real["d"], real["p"], {mesher: text + b" "}))


if __name__ == "__main__":
    judged()
    refused()
    series()
    torn()
    folders()
    programs(sys.argv[1] if len(sys.argv) > 1 else None)
    print("ALL PASS" if not failed else f"{failed} FAILED")
    sys.exit(1 if failed else 0)
