"""The proof-table fields of finished wing cases (FR-084, FR-082, FR-086). Usage: summary.py <case-dir> ...

A case dir is run-cases.sh's <out>/<name>. Reads run.json (the command line's or warm-run.cs's output) and, for a command-line run,
the gate's y+ from the saved project (case.cfdw.json, cfd.runs[-1].meshGate), since the command line's JSON leaves it out. The stop
iteration is the last time of the forceCoeffs history. Prints one JSON object per case; every field the run did not record is null.
"""
import glob
import json
import sys
from pathlib import Path


def stop_iteration(case):
    files = glob.glob(str(case / "runs/runs/*/postProcessing/forceCoeffs/0/coefficient.dat"))
    if not files:
        return None
    rows = [x.split() for x in Path(files[0]).read_text().splitlines() if x.strip() and not x.startswith("#")]
    return int(float(rows[-1][0])) if rows else None


def gate(case, run):
    g = run.get("meshGate") or {}
    if "yPlusP95" in g:
        return g
    saved = case / "case.cfdw.json"
    if saved.exists():
        runs = json.loads(saved.read_text()).get("cfd", {}).get("runs", [])
        if runs and runs[-1].get("runId") == run.get("runId"):
            return {**g, "yPlusP95": runs[-1]["meshGate"]["yPlusP95"], "yPlusMax": runs[-1]["meshGate"]["yPlusMax"]}
    return {**g, "yPlusP95": None, "yPlusMax": None}


for arg in sys.argv[1:]:
    case = Path(arg)
    run = json.loads((case / "run.json").read_text())
    g, s, r = gate(case, run), run.get("residualSummary") or {}, run.get("resources") or {}
    print(json.dumps({
        "case": case.name, "runId": run.get("runId", "")[:8], "state": run.get("state"), "lastEvent": run.get("lastEvent"),
        "gatePassed": g.get("passed"), "yPlusP95": g.get("yPlusP95"), "yPlusMax": g.get("yPlusMax"),
        "nonOrthoDeg": g.get("maxNonOrthogonalityDeg"), "skewness": g.get("maxSkewness", g.get("maxInternalSkewness")),
        "cells": r.get("cells"), "firstLayerMedianM": (run.get("meshObserved") or {}).get("firstLayerHeightMedianM"),
        "stopIteration": stop_iteration(case), "cl": s.get("clWindowMean"), "cd": s.get("cdWindowMean"),
        "clDriftToCome": s.get("clDriftToCome"), "cdDriftToCome": s.get("cdDriftToCome"),
        "ranToLimit": s.get("ranToIterationLimit"), "label": run.get("convergedLabel"),
        "wallHours": round(r["wallMs"] / 3.6e6, 2) if r.get("wallMs") else None,
        "water": run.get("water", {"temperatureC": 15, "note": "command line: salt water at the product default"}),
    }))
