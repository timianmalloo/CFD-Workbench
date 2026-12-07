"""Track K3: classify every site the widened SETTLE-BEFORE-OFF-THREAD-COMMIT scan flags, by rule.
Usage: classify.py <tests dir> <table.md> [--apply]
--apply appends `// settle-only: <reason>` to each ruled-out input line. Exit 1 if any site is unclassified."""
import re
import sys
from pathlib import Path

INPUT = re.compile(r"Button\.ClickEvent|Key\.(Enter|Return)\b|(?<![\w.])Click\((?!rig\b)")
WAIT = re.compile(r"\b(Pump|WaitIdle|U2WaitIdle|TypeInto|WaitFor|WaitUntil|PumpUntil|PumpToCompletion|StationWait|Await|SpinUntil)\(|\bClick\(rig\b|// settle-only: \S")
ASSERT = re.compile(r"\bRequire\(|\bNeed\(|\bEqual\(|\bthrow new\b")
BOUNDARY = re.compile(r"^\s*(private|internal|public|protected)\b|DesktopChecks\.Check\(|^\s*(static\s+)?void\s+\w+\(")
DECL = re.compile(r"^\s*(private|internal|public|protected)?\s*(static\s+)?\w+\s+\w+\([^)]*\)\s*(=>|$)")
LOOP = re.compile(r"\bwhile\s*\(|MainLoop\(")

OUTSIDE = "outside the direct-command surfaces (entrypoints.py)"
# File-wide rules: the input's target is not on a surface that can call a direct-command entry point.
FILE_RULE = {
    "ControllerViewTests.cs": "a view-layout control (plate label, picker, Try again) changes layout on the UI thread",
    "View3dTests.cs": "a 3D camera control sets the camera on the UI thread",
    "ShellModelTests.cs": "a native View menu item (layout, display, camera, pan, fit) runs on the UI thread",
    "PlanCombTests.cs": "a comb plate control (density, scale, summary) is a view preference on the UI thread",
    "PlanCombViewPrefsTests.cs": "a comb plate control (density, scale) is a view preference on the UI thread",
    "UnitsSwitchTests.cs": "the units switch is view state on the UI thread",
    "Wave10UiTests.cs": "a rail, run, results or assist control, " + OUTSIDE,
    "Wave11AiUiTests.cs": "an AI settings or assistant control, " + OUTSIDE,
    "NotebookDesktopTests.cs": "a Notebook control, " + OUTSIDE,
    "SolverSetupViewTests.cs": "a Solver setup control, " + OUTSIDE,
    "OptimizationDesktopTests.cs": "an Optimization chart toggle, " + OUTSIDE,
    "FolderRefusalDialogTests.cs": "the folder-refusal dialog answers and closes on the UI thread",
    "DxSectionPanelTests.cs": "the find-alpha dialog's Cancel sets its answer on the UI thread",
    "UiW7ShellTests.cs": "Enter on the Recent list raises RecentRequested to the check's own handler",
    "SetupViewTests.cs": "Apply calls SetupController.UpdateConstraintBound on the UI thread (no direct command)",
}
SITE_RULE = {
    "AnalysisToggleTests.cs:274": "palette Enter toggles Analysis on the UI thread (no direct command)",
    "CatalogDialogTests.cs:128": "Enter while the row's fit is pending arms the apply and returns before any await (CatalogDialog.ApplyAsync)",
    "CatalogDialogTests.cs:148": "Enter while the row's fit is pending arms the apply and returns before any await (CatalogDialog.ApplyAsync)",
    "CatalogDialogTests.cs:159": "Enter while the row's fit is pending arms the apply and returns before any await (CatalogDialog.ApplyAsync)",
    "PlanCanvasTests.cs:991": "Try again re-renders Plan on the UI thread",
    "PlanCanvasTests.cs:1226": "the Rebuild link opens the popover; it starts no command",
    "PointsPaneTests.cs:207": "a row click selects the point on the UI thread",
    "PointsPaneTests.cs:285": "Show selects and frames the point on the UI thread",
    "PropertiesCellsTests.cs:815": "the definitions link expands a section of the pane",
    "SaveBlockedDialogTests.cs:82": "the dialog moves to its confirm page on the UI thread",
    "SaveBlockedDialogTests.cs:147": "the check asserts the in-progress state the click sets before its first await",
    "SaveBlockedDialogTests.cs:199": "Cancel returns the dialog to its first page on the UI thread",
    "SectionEditorTests.cs:78": "EnterSectionAsync sets Section on the UI thread before it returns; the check reads Section and Mode",
    "SectionEditorTests.cs:447": "a dirty station switch is refused before any await (EnterSectionAsync throws DSL-DRAFT-OWNED)",
    "SectionEditorTests.cs:595": "Finish is blocked, so the shortcut focuses the reason on the UI thread and starts no step",
    "SectionEditorTests.cs:626": "Return on a section point moves focus to its x field; it starts no commit",
    "SectionMainAreaTests.cs:106": "the action opens the Section document on the UI thread",
    "ShellWindowTests.cs:1457": "palette Enter runs the check's stub command on the UI thread",
    "ShellWindowTests.cs:2173": "Enter on a station row selects the station on the UI thread",
    "ShellWindowTests.cs:2585": "nothing is pending, so AcceptCandidateAsync throws DSL-IDS-REQUIRED before any await",
    "ShellWindowTests.cs:3266": "Return on the canvas moves focus to the span field; it starts no commit",
    "StatusStripTests.cs:263": "the Solver button activates the Solver document on the UI thread",
    "UiP0HardeningTests.cs:320": "palette Enter sets the text scale on the UI thread (no direct command)",
    "UiP0HardeningTests.cs:331": "palette Enter toggles the comb on the UI thread (no direct command)",
    "UiP0HardeningTests.cs:343": "palette Enter zooms the Plan camera on the UI thread (no direct command)",
    "UiP0HardeningTests.cs:1218": "the group toggle expands or collapses a Points group on the UI thread",
    "UiW7CadTests.cs:127": "Return on a single point moves focus to Properties; it starts no commit",
    "UiW7CadTests.cs:143": "Return on a single point moves focus to Properties; it starts no commit",
    "UiW7CadTests.cs:583": "the comb summary button opens its disclosure on the UI thread",
}


def sites(root):
    for path in sorted(root.glob("*.cs")):
        lines = path.read_text(encoding="utf-8").splitlines()
        for i, line in enumerate(lines):
            if not INPUT.search(line) or line.lstrip().startswith("//") or WAIT.search(line) or DECL.search(line):
                continue
            n = i + 1
            while n < len(lines) and not WAIT.search(lines[n]) and not INPUT.search(lines[n]) and not ASSERT.search(lines[n]) and not BOUNDARY.search(lines[n]):
                n += 1
            if n < len(lines) and ASSERT.search(lines[n]) and not WAIT.search(lines[n]) and not BOUNDARY.search(lines[n]):
                yield path, lines, i, n


def classify(path, lines, i, n):
    key = f"{path.name}:{i + 1}"
    if key in SITE_RULE:
        return SITE_RULE[key]
    if any('.Text = "abc"' in lines[k] for k in range(max(0, i - 6), i)):
        return '"abc" does not parse, so Enter refuses on the UI thread and starts no commit'
    if lines[i].lstrip().startswith("foreach"):
        return "a key table; the press is in the loop body, and it changes view state on the UI thread"
    if any(LOOP.search(lines[k]) for k in range(i + 1, n)):
        return "waits in a bounded loop on the result; the assertion re-reads it"
    return FILE_RULE.get(path.name)


def main():
    root, table, apply = Path(sys.argv[1]), Path(sys.argv[2]), "--apply" in sys.argv
    rows, unclassified, edits = [], [], {}
    for path, lines, i, n in sites(root):
        reason = classify(path, lines, i, n)
        if reason is None:
            unclassified.append(f"{path.name}:{i + 1} {lines[i].strip()}")
            continue
        rows.append(f"| `{path.name}` | {i + 1} | ruled out | {reason} |")
        edits.setdefault(path, []).append((i, reason))
    table.write_text("| file | line | verdict | reason |\n|---|---|---|---|\n" + "\n".join(rows) + "\n", encoding="utf-8")
    print(f"RULED-OUT {len(rows)} FILES {len(edits)} UNCLASSIFIED {len(unclassified)}")
    for item in unclassified:
        print("  UNCLASSIFIED", item)
    if apply and not unclassified:
        for path, items in edits.items():
            text = path.read_text(encoding="utf-8")
            newline = "\r\n" if "\r\n" in text else "\n"
            lines = text.split(newline)
            for i, reason in items:
                lines[i] = lines[i].rstrip() + "   // settle-only: " + reason
            path.write_text(newline.join(lines), encoding="utf-8")
    return 1 if unclassified else 0


sys.exit(main())
