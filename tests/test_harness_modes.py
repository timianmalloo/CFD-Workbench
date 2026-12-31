"""Every mode of the four test harnesses is started by a ring, or stands here with the reason why none starts it.

The readiness checks of Core and Analysis ran in no ring from 2026-10-21 (Ruling 247 removed the runner) to 2026-12-30,
because Ruling 297 brought back the Desktop ones only, and one of them was red for a month. So the modes are read from the
harness sources, never from a list that somebody keeps. The same holds for the checks: each static method that holds one
is followed back, by the names in the text, to the entry of its harness.

Limits. The test reads text, so it does not see:
- a check that only an environment variable starts (CFD_SF2_TIMING, CFD_COMPARE_ENCODE_TIMING, CFDW_MESH_SURVEY, CFDW_LIVE_*);
- a mode that is read outside an entry in a form that READS lacks, or whose name is put together at run time;
- a call that stands in dead code, or in an `if` that is never true: a name in the text counts as a call;
- how many checks a tier runs, and whether the ring reaches the line that starts it (tools/readiness-ring.sh --self-test).
"""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]
PROJECTS = ("Core", "Analysis", "Cli", "Desktop")
RING = "tools/readiness-ring.sh"

# (project, mode): why no ring starts it. A mode that a ring starts does not stand here.
NOT_IN_A_RING = {
    ("Core", "--write-stl-fixtures"): "writes files for tools/check-slicer-open.py; no check",
    ("Core", "--write-guided-fixture"): "writes a fixture; no check",
    ("Analysis", "--hold-run-log"): "the other process of a CfdRunLogTests check",
    ("Analysis", "--start-run"): "the other process of a CfdRunLogTests check",
    ("Cli", "--sweep-child"): "the other process of a StudioSweepCliTests check",
    ("Cli", "--sweep"): "one suite of the full run, by hand",
    ("Cli", "--json"): "an option of the product's command line",
    ("Desktop", "--theme-evidence"): "tools/track-ready.sh and verify-application-adapters.py; its suite runs in --readiness",
    ("Desktop", "--theme-matrix"): "the child of --theme-evidence; its suite runs in --readiness",
    ("Desktop", "--section-canvas"): "one suite of the full run, by hand",
    ("Desktop", "--catalog-dialog"): "two suites of --section-editor, by hand",
    ("Desktop", "--scale-diagnostic"): "reports the display scale; no check",
    ("Desktop", "--record-vignettes"): "records a video; no check",
    ("Desktop", "--vertices-lifetime-probe"): "a measurement, live only with CFD_VERTICES_GC_PROBE=1",
    ("Desktop", "--uia-read-probe"): "the other process of the UIA checks",
    ("Desktop", "--inflight-probe"): "the child of the time-limit check",
    ("Desktop", "--drain-probe"): "the child of the pipe-drain check",
    ("Desktop", "--drain-probe-hold"): "the grandchild of the pipe-drain check",
    ("Desktop", "--startup-failure-probe"): "the child of the startup-failure check",
    ("Desktop", "--listen"): "an option of --uia-read-probe",
    ("Desktop", "--listen-cold"): "an option of --uia-read-probe",
    ("Core", "--foil-without-json-reflection"): "the child of the single-file check",
}
# The methods that get the arguments of a harness. Each literal there that looks like a mode is one, in whatever form it is read.
ENTRIES = {"Core": (("Program", "Main"), ("IdentityTests", "Run")), "Analysis": (("Program", "Main"), ("AnalysisChecks", "Run")),
           "Cli": (("Program", "Main"),), "Desktop": (("Program", "Main"), ("DesktopHarness", "Run"))}

FLAG = r'"(--[A-Za-z0-9][A-Za-z0-9-]*)"'
# Elsewhere: the forms in which a method reads its arguments, and a constant that holds a mode.
READS = (rf'\bargs\.Contains\({FLAG}', rf'\bargs is \[(?:"--harness", )?{FLAG}', rf'\bIndexOf\(args, {FLAG}',
         rf'\bconst string \w+ = {FLAG}')

CLASS = re.compile(r"( *)(?:(?:public|internal|private|file|static|sealed|partial|abstract|unsafe) )*class (\w+)")
METHOD = re.compile(r"( *)(?:(?:public|internal|private|protected|new|unsafe) )*static (?:(?:async|unsafe) )*[\w<>\[\]?,.() ]+? (\w+)(?:<\w+>)?\(")
HOLDS_CHECKS = re.compile(r'\bCheck(?:Async)?\(|WriteLine\(\$?"PASS ')


def sources(project):
    folder = ROOT / f"tests/CfdWorkbench.{project}.Tests"
    return {path.relative_to(folder).as_posix(): path.read_text(encoding="utf-8-sig") for path in folder.rglob("*.cs")
            if not {"bin", "obj"} & set(path.relative_to(folder).parts)}


def modes(texts):
    return {flag for text in texts for form in READS for flag in re.findall(form, text)}


def entry_modes(bodies, project):
    return {flag for entry in ENTRIES[project] for flag in re.findall(FLAG, bodies.get(entry, ""))} - {"--harness"}


def methods(texts):
    """(class, static method) -> its text. The key (class, "") has the fields; a partial class is one class."""
    found = {}
    for text in texts:
        nest = []
        name = ""
        for line in text.splitlines():
            opened = CLASS.match(line)
            if opened:
                nest = [item for item in nest if item[0] < len(opened[1])] + [(len(opened[1]), opened[2])]
                name = ""
            method = METHOD.match(line)
            if method:
                owners = [item for item in nest if item[0] == len(method[1]) - 4]
                if owners:   # a local function is deeper and stays with its method
                    nest = nest[:nest.index(owners[-1]) + 1]
                    name = method[2]
            if nest:
                found.setdefault((nest[-1][1], name), []).append(re.sub(r"(^|\s)//.*", "", line))
    return {key: "\n".join(lines) for key, lines in found.items()}


def reached(bodies, entry=("Program", "Main")):
    """The methods that the entry names, directly or through another. A class named in a string counts as its Run (reflection)."""
    seen, open_ = set(), [entry]
    while open_:
        key = open_.pop()
        if key in seen or key not in bodies:
            continue
        seen.add(key)
        text = bodies[key]
        open_ += [(key[0], "")] + re.findall(r"\b(\w+)(?=\.(\w+))", text) + [(key[0], word) for word in set(re.findall(r"(?<![.\w])\w+\b", text))]
        for word in re.findall(r'"(?:[\w.]+\.)?(\w+)"', text):
            open_ += [(word, "Run")] + ([(word + "Tests", "Run")] if '}Tests"' in text else [])   # AnalysisChecks adds the suffix
    return seen


def unreached(bodies):
    """The methods that hold checks and that the entry never reaches."""
    seen = reached(bodies)
    return sorted(".".join(key) for key, text in bodies.items()
                  if key[1] and not key[1].startswith("Check") and HOLDS_CHECKS.search(text) and key not in seen)


def desktop_ring_modes(text):
    """The modes of the two lists that a full Desktop run starts."""
    lists = re.findall(r"static readonly string\[\] (?:Suite|Tail)Modes =\s*\[(.*?)\];", text, re.S)
    ceiling = re.search(rf"const string CeilingMode = {FLAG}", text)
    return {flag for body in lists for flag in re.findall(r'"(--[a-z0-9-]+)', body)} | ({ceiling[1]} if ceiling else set())


def readiness_projects(script):
    """The projects whose readiness tier the ring starts: the list that runs beside each other, and Desktop."""
    beside = re.search(r'^READINESS_BESIDE="([^"]*)"$', script, re.M)
    alone = re.findall(r'^\s*readiness_one "\$root" (\w+) ', script, re.M)
    return {entry.split(":")[0] for entry in (beside[1].split() if beside else [])} | set(alone)


def mode_block(text, mode):
    """The body of `if (args.Contains("<mode>" ...)) { ... }` of the Desktop harness."""
    found = re.search(rf'\n( +)if \(args\.Contains\("{mode}".*?\n\1\}}', text, re.S)
    return found[0] if found else ""


def unnamed(project, found, ring):
    return sorted(mode for mode in found - ring if (project, mode) not in NOT_IN_A_RING)


class HarnessModeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.sources = {project: sources(project) for project in PROJECTS}
        cls.bodies = {project: methods(texts.values()) for project, texts in cls.sources.items()}
        cls.modes = {project: modes(texts.values()) | entry_modes(cls.bodies[project], project) for project, texts in cls.sources.items()}
        cls.desktop = cls.sources["Desktop"]["WorkbenchTests.cs"]
        cls.ring = {project: set() for project in PROJECTS}
        cls.ring["Desktop"] = desktop_ring_modes(cls.desktop)
        for project in readiness_projects((ROOT / RING).read_text(encoding="utf-8")):
            cls.ring[project] = cls.ring[project] | {"--readiness"}

    def test_every_mode_is_started_by_a_ring_or_has_a_reason(self):
        for project in PROJECTS:
            with self.subTest(project):
                self.assertEqual(unnamed(project, self.modes[project], self.ring[project]), [],
                                 f"no ring starts these modes of the {project} harness: put them into a ring ({RING} for a "
                                 "readiness tier), or name the reason in NOT_IN_A_RING")

    def test_the_ring_starts_no_readiness_mode_that_does_not_exist(self):
        for project in PROJECTS:
            self.assertLessEqual(self.ring[project], self.modes[project], project)

    def test_no_reason_outlives_its_mode(self):
        gone = [key for key in NOT_IN_A_RING if key[1] not in self.modes[key[0]] - self.ring[key[0]]]
        self.assertEqual(gone, [])

    def test_every_method_that_holds_checks_is_reached_from_a_ring(self):
        for project in PROJECTS:
            with self.subTest(project):
                bodies = dict(self.bodies[project])
                if project == "Desktop":   # what only a mode started by hand calls is not reached
                    for _, mode in (key for key in NOT_IN_A_RING if key[0] == "Desktop"):
                        block = mode_block(bodies["DesktopHarness", "Run"], mode)
                        bodies["DesktopHarness", "Run"] = bodies["DesktopHarness", "Run"].replace(block, "") if block else bodies["DesktopHarness", "Run"]
                self.assertGreater(len([key for key in reached(bodies) if HOLDS_CHECKS.search(bodies[key])]), 5, "the entry reaches too little: the reader is broken")
                self.assertEqual(unreached(bodies), [], f"no ring runs the checks of these methods of the {project} harness: call them from a mode that a ring starts")

    def test_a_planted_suite_that_nothing_calls_is_found(self):
        lines = ["class Program", "{", "    static int Main(string[] args)", "    {", "        A.Run();", "    }", "}",
                 "class A", "{", "    static void Run()", "    {", '        Check("a", X);', "    }",
                 "    static void RunReadiness()", "    {", '        Check("b", X);', "    }", "}"]
        self.assertEqual(unreached(methods(["\n".join(lines)])), ["A.RunReadiness"])
        lines[4] = "        A.Run(); A.RunReadiness();"
        self.assertEqual(unreached(methods(["\n".join(lines)])), [])

    def test_a_planted_mode_is_found_in_an_entry_in_any_form(self):
        for line in ('args.Any(a => a == "--planted")', 'args[0] == "--planted"', 'args is [.., "--planted"]', 'args is ["--harness", "--readiness", "--planted"]'):
            with self.subTest(line):
                self.assertIn("--planted", entry_modes({("Program", "Main"): line}, "Cli"))

    def test_a_planted_mode_is_found_in_each_form(self):
        for line in ('if (args.Contains("--planted"))', 'if (args is ["--planted", var root])', 'if (args is ["--harness", "--planted"])',
                     'int at = Array.IndexOf(args, "--planted");', 'public const string Mode = "--planted";'):
            with self.subTest(line):
                self.assertEqual(unnamed("Core", modes([line]), set()), ["--planted"])

    def test_a_ring_without_a_project_leaves_its_readiness_mode_unnamed(self):
        script = 'READINESS_BESIDE="Core:3"\n  readiness_one "$root" Desktop "$known"\n'
        self.assertEqual(readiness_projects(script), {"Core", "Desktop"})
        self.assertEqual(unnamed("Analysis", {"--readiness"}, set()), ["--readiness"])


if __name__ == "__main__":
    unittest.main()
