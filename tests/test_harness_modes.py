"""Every mode of the four test harnesses is started by a ring, or stands here with the reason why none starts it.

The readiness checks of Core and Analysis ran in no ring from 2026-10-21 (Ruling 247 removed the runner) to 2026-12-30,
because Ruling 297 brought back the Desktop ones only, and one of them was red for a month. So the modes are read from the
harness sources, never from a list that somebody keeps.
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
}
# Modes whose suites must also be called outside the block of a mode that no ring starts.
BY_HAND_SUITES = ("--section-canvas", "--catalog-dialog", "--theme-matrix")

FLAG = r'"(--[a-z0-9][a-z0-9-]*)"'
# The forms in which a harness reads its arguments, and a constant that holds a mode.
READS = (rf'\bargs\.Contains\({FLAG}', rf'\bargs is \[(?:"--harness", )?{FLAG}', rf'\bIndexOf\(args, {FLAG}',
         rf'\bconst string \w*Mode = {FLAG}')


def sources(project):
    folder = ROOT / f"tests/CfdWorkbench.{project}.Tests"
    return {path.relative_to(folder).as_posix(): path.read_text(encoding="utf-8-sig") for path in folder.rglob("*.cs")
            if not {"bin", "obj"} & set(path.relative_to(folder).parts)}


def modes(texts):
    return {flag for text in texts for form in READS for flag in re.findall(form, text)}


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
        cls.modes = {project: modes(texts.values()) for project, texts in cls.sources.items()}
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

    def test_the_suites_of_a_mode_started_by_hand_run_in_a_ring_too(self):
        blocks = {mode: mode_block(self.desktop, mode) for mode in BY_HAND_SUITES}
        rest = self.desktop
        for block in blocks.values():
            rest = rest.replace(block, "")
        rest += "".join(text for name, text in self.sources["Desktop"].items() if name != "WorkbenchTests.cs")
        for mode, block in blocks.items():
            suites = re.findall(r"\b(\w+Tests)\.(Run\w*)\(\)", block)
            self.assertTrue(suites, f"{mode}: no suite found in its block")
            for suite, method in suites:
                own = re.search(rf"(?<!void )\b{method}\(\);", self.sources["Desktop"].get(suite + ".cs", ""))
                self.assertTrue(f"{suite}.{method}()" in rest or own, f"{mode} is the only mode that runs {suite}.{method}, and no ring starts it")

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
