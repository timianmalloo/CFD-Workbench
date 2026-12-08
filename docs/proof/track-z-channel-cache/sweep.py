#!/usr/bin/env python3
"""F7 sweep (track Z): one row per line under src/CfdWorkbench.Desktop/**/*.cs that carries a token of the set.

Run from the repo root: python docs/proof/track-z-channel-cache/sweep.py [--fields]
Every row gets a class. A line that declares a field holding a stored value (a cache, memo or key field) is a
"store" row and needs a verdict in VERDICTS (file:line-free key: the file name and the field name), or the run
exits 1. Every other line reads or passes a value and stores nothing keyed on a mirror: "read" rows.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path("src/CfdWorkbench.Desktop")
TOKENS = ["Dictionary<", "Key;", "memo", "cache", "SourceKey(", ".SourceHash", "Inspection"]
FIELD = re.compile(r"^\s*(private|internal|protected|public)\s+(static\s+)?(readonly\s+)?[\w<>\[\],.?() ]+?\s+(\w+)\s*(=|;)")

# Verdicts for every store row: (file name, field) -> verdict. See README section 6.
WIDGETS = "ruled out: maps controls or view state; no value derived from the document"
STATIC = "ruled out: a static table or resource; no key"
FIX = "fixed (track Z, red 93d9b646, green 70f1931b): was keyed on Inspection (a lagging mirror), filled from the live session"
VERDICTS: dict[tuple[str, str], str] = {
    ("LayersPane.axaml.cs", "rows"): WIDGETS,
    ("PlanLoadLayer.cs", "ramps"): STATIC + " (keyed by theme)",
    ("SectionTabView.cs", "buttons"): WIDGETS,
    ("App.axaml.cs", "CachedIcon"): STATIC,
    ("App.axaml.cs", "AppIcon"): STATIC,
    ("AssistantCopy.cs", "keys"): "ruled out: provider keys typed by the user; no document value",
    ("ElevationView.cs", "laneRanges"): "ruled out: a lane range held only while a gesture runs (:402), recomputed when idle; not keyed",
    ("FrameReads.cs", "values"): "ruled out: one frame's read scope, cleared at open and close (FrameReads.cs:18, :39); not keyed on a mirror",
    ("NotebookWorkspaceView.axaml.cs", "surfaceCache"): "ruled out: keyed by the surface's content hash",
    ("NotebookWorkspaceView.axaml.cs", "panelCache"): "ruled out: keyed by the surface's content hash, the op and eta",
    ("NotebookWorkspaceView.axaml.cs", "loadingCache"): "ruled out: keyed by the surface's content hash and the op",
    ("BrowserPane.axaml.cs", "lastSectionSourceKey"): "ruled out: a pane-rebuild gate (:71) beside Inspection's accepted id; it stores no value, and its rows read CurveFor (fixed here)",
    ("PointsPane.axaml.cs", "errors"): WIDGETS + " (typed text and its refusal)",
    ("PropertiesPane.axaml.cs", "pooledInputs"): WIDGETS,
    ("PropertiesPane.axaml.cs", "rows"): WIDGETS,
    ("PropertiesPane.axaml.cs", "subheads"): WIDGETS,
    ("PropertiesPane.axaml.cs", "groupViews"): WIDGETS,
    ("PropertiesPane.axaml.cs", "sectionViews"): WIDGETS,
    ("PropertiesPane.axaml.cs", "noteViews"): WIDGETS,
    ("PropertiesPane.axaml.cs", "collapsed"): WIDGETS,
    ("PropertiesPane.axaml.cs", "inputOwners"): WIDGETS,
    ("PropertiesPane.axaml.cs", "shown"): WIDGETS,
    ("PropertiesPane.axaml.cs", "cues"): WIDGETS,
    ("PropertiesPane.axaml.cs", "messages"): WIDGETS,
    ("PropertiesPane.axaml.cs", "errors"): WIDGETS + " (typed text and its refusal)",
    ("PropertiesPane.axaml.cs", "useValues"): WIDGETS,
    ("PropertiesPane.axaml.cs", "enumFields"): WIDGETS,
    ("PropertiesPane.axaml.cs", "longestWordCache"): "ruled out: text measurement keyed by its text and font",
    ("PropertiesPane.axaml.cs", "Shapes"): STATIC,
    ("PlanCanvas.cs", "dottedCache"): "ruled out: keyed by the PlanformView instance it was computed from",
    ("PropertiesView.cs", "Templates"): STATIC,
    ("PropertiesView.cs", "ReferenceNames"): STATIC,
    ("PropertiesView.cs", "Curves"): STATIC,
    ("PropertiesView.cs", "FieldScale"): STATIC,
    ("RunWorkspaceView.axaml.cs", "statePills"): WIDGETS,
    ("CommandTable.cs", "Cameras"): STATIC,
    ("CommandTable.cs", "Pans"): STATIC,
    ("SurfaceRenderer.cs", "Cache"): "ruled out: a weak table keyed by the SurfaceView instance",
    ("View3d.cs", "faceButtons"): WIDGETS,
    ("View3d.cs", "placements"): WIDGETS,
    ("WorkbenchController.cs", "replaceNames"): "ruled out: a profile's display name recorded by the replace verb (:2424); cleared on open (:5066)",
    ("WorkbenchController.cs", "sectionViews"): "to fix, Z2: keyed on Inspection (a lagging mirror), filled from the live session; SectionViewKey (:5301) names Inspection's accepted id and hash, the value is session.ProfileAt (:4715)",
    ("WorkbenchController.cs", "surfaceKey"): "ruled out: a request gate (:2123), not a stored value; the request reads the live session (:2127) and a lagging key only delays it until Inspection follows. F5: SourceKey keeps this reader",
    ("WorkbenchController.cs", "elevationCameras"): WIDGETS,
    ("WorkbenchController.cs", "displayModes"): WIDGETS,
    ("WorkbenchController.cs", "channelViews"): FIX + ": the track's subject (section 1)",
    ("WorkbenchController.cs", "channelViewsKey"): FIX + ": the track's subject (section 1)",
    ("WorkbenchController.cs", "analysisProjectionKey"): "ruled out: keyed by Freshness.CurrentKey of the live snapshot (:429-434), not a mirror",
    ("WorkbenchController.cs", "projectionFeedKey"): "ruled out: keyed by the fed run's id (:443); a run is immutable",
    ("WorkbenchController.cs", "envelopeVerdicts"): "ruled out: keyed by run id (:736); a run is immutable",
    ("WorkbenchController.cs", "planformMemoKey"): "ruled out: fixed by track W (Ruling 305), the key holds CurrentAcceptedId (:1719)",
    ("WorkbenchController.cs", "planformMemo"): "ruled out: fixed by track W (Ruling 305)",
    ("WorkbenchController.cs", "memoThread"): "ruled out: the UI thread's id, set once",
    ("WorkbenchController.cs", "lastSelectKey"): "ruled out: keyed by the catalog choice (:2697), not the document",
}


def rows():
    for path in sorted(ROOT.rglob("*.cs")):
        if "obj" in path.parts or "bin" in path.parts:
            continue
        for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            low = line.lower()
            hits = [t for t in TOKENS if (t.lower() in low if t in ("memo", "cache") else t in line)]
            if not hits:
                continue
            field = FIELD.match(line)
            store = field is not None and any(t in hits for t in ("Dictionary<", "Key;", "memo", "cache"))
            yield path, number, line.strip(), hits, (field.group(4) if store else None)


def main() -> int:
    only_fields = "--fields" in sys.argv
    missing = 0
    counts = {"store": 0, "read": 0}
    for path, number, text, hits, field in rows():
        kind = "store" if field else "read"
        counts[kind] += 1
        if only_fields and not field:
            continue
        where = f"{path.as_posix()}:{number}"
        if field:
            verdict = VERDICTS.get((path.name, field))
            if verdict is None:
                missing += 1
                verdict = "MISSING VERDICT"
        else:
            verdict = "ruled out: reads or passes the value; stores nothing keyed on it"
        print(f"| {where} | {' '.join(hits)} | {kind} | {verdict} |" + (f" {text}" if only_fields else ""))
    print(f"SWEEP rows {counts['store'] + counts['read']}: store {counts['store']}, read {counts['read']}, missing verdicts {missing}")
    return 1 if missing else 0


if __name__ == "__main__":
    sys.exit(main())
