"""tests/laptop-checks.txt holds each check that a hosted runner cannot judge: wall-clock budgets and the real GPU.

A check with a budget of a time is in the list, or in EXEMPT with the reason. Limits: it is found by its name (TIMED), by a call of
LaptopChecks.Budget, or by a comparison of a time with a number (BUDGET), in its own text or in the method that its line names; a
budget that stands in a constant or in a method further down is not seen.
"""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]
TIMED = re.compile(r"Under\d+Ms|Within\d+Ms|WithinBudget|FrameBudget|_Perf_|StaysResponsive")
CHECK = re.compile(r'\bCheck\(\s*"(\w+)",\s*(?:\(\) => (?:\w+\()*)?(\w+)?')

BUDGET = re.compile(r"(?:Elapsed(?:Milliseconds|\.TotalMilliseconds|\.TotalSeconds)?|[Mm]s|MS|Milliseconds)\s*(?:<=?|>=?)\s*"
                    r"(?:TimeSpan\.From\w+\(\s*)?(?!0(?:\.0+)?\b)[\d._]+")
PROJECTS = ("Core", "Analysis", "Cli", "Desktop")
# A budget that a hosted run judges too, on both platforms and unchanged: such a check is left out nowhere, so the laptop's list
# does not need it.
HOSTED = "generous budget of a cancel, a wait or a search; judged on both hosted machines and in the whole ring"
EXEMPT = {
    "LaptopChecks_NaNTimeFailsEvenWithTwoFastSamples": "its times are made up; it measures nothing",
    "RunLog_AShortForeignHold_IsWaitedFor_AtEveryOpen": HOSTED,
    "CfdSubstrate_MeshStep_Structured_CancelWhileBuilding_IsACancelledStep": HOSTED,
    "MultiModelRigorCouncil_Cancel_MidStageWithinTwoSecondsKeepsFacts": HOSTED,
    "CouncilPrivacy_PathsLeaveNothingBehindAndEatNoWords": HOSTED,
    "CouncilDraft_StopDuringTheCheck": HOSTED,
    "SolverSetup_WindowsLiveSurvey_ReadOnlyUnderFiveSeconds": HOSTED,
    "SweepService_LocalRun12Cases_ReusesRunKeyAndPreservesCancel": HOSTED,
    "WingDesign_MultiFidelityGoalSeeker_19_5Kn_DeterministicAbsolutePareto": HOSTED,
    "StudioDesktop_WingCouncil_DegradedQuorum_LeanSkip_AllVetoed_CancelUnder2s_AndDataETamperRefusal": HOSTED,
    "T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged": HOSTED,
    "RunFromProduct_LiveWing_CancelThenConverge": "hours of a live solver, run by hand alone (CFDW_LIVE_WSL_WING=1)",
    "SolverTime_GpuThreshold_RequiresBothCpuComparisons": "a made-up time is its input; it measures none",
    "LaptopChecks_KnownMiss_IsPrintedAndMustNotGrow": "the check of the budget functions themselves, on made-up times",
    "LaptopChecks_MedianOfThree_OneSlowSamplePassesTwoFail": "the check of the budget functions themselves, on made-up times",
}


def has_budget(body):
    return any(BUDGET.search(line) and re.search(r"Require|Equal\(|True\(|throw|Expect", line) for line in body.splitlines())


OWN = re.compile(r"LaptopChecks\.(?:(?:Median)?Budget|KnownMiss)\(")


def budgeted(body):
    return has_budget(body) or OWN.search(body) is not None


def bare_skips(texts):
    """The names that a line prints as SKIP without the guard FirstPartOrWhole. On Windows, where the suites run in parts, a line for
    another system is never printed; the measurement of the cap runs in no suite."""
    found = []
    for text in texts:
        lines = text.splitlines()
        for n, line in enumerate(lines):
            skip = re.search(r'Console\.WriteLine\(\$?"SKIP (\w+)', line)
            if skip and not re.search(r"windows-only|Windows-only|non-Windows", line) and not any("FirstPartOrWhole" in one for one in lines[max(0, n - 3):n + 1]):
                found.append(skip[1])
    return found


def takes_gpu(body):
    """The hardware adapter is the default of the options, so each simulator whose options do not refuse it may take it."""
    options = re.findall(r"new (?:LiveGpuSimulatorOptions)\(((?:[^()]|\([^()]*\))*)\)", body)
    return any("AllowHardwareGpu: false" not in one for one in options) or re.search(r"(?:LiveGpuSimulatorFactory\.Create|new LiveGpuLbmSimulator)\(\)", body) is not None


def rows():
    lines = (ROOT / "tests/laptop-checks.txt").read_text(encoding="utf-8").splitlines()
    return [[field.strip() for field in line.split("|")] for line in lines if line.strip() and not line.startswith("#")]


def sources(project):
    return [path.read_text(encoding="utf-8-sig") for path in (ROOT / f"tests/CfdWorkbench.{project}.Tests").rglob("*.cs")
            if not {"bin", "obj"} & set(path.parts)]


def without_readiness(text):
    """The text without the RunReadiness methods: the readiness ring runs those on the laptop."""
    return re.sub(r"\n    (?:public|internal) static void RunReadiness\(\)\n    \{.*?\n    \}", "", text, flags=re.S)


def unlisted(texts, listed, holds):
    """The checks for whose own text, or whose method's text in the same file, `holds` is true, and that are not listed."""
    found = set()
    for text in map(without_readiness, texts):
        marks = list(CHECK.finditer(text))
        for index, mark in enumerate(marks):
            method = re.search(rf"\n    [\w ]*static [\w<>\[\] ]+ {mark[2]}\((?:.*?)\n    \}}", text, re.S) if mark[2] else None
            inline = text[mark.start():marks[index + 1].start() if index + 1 < len(marks) else len(text)].split("\n        });")[0].split("\n    }")[0]
            if holds(inline) or (method and holds(method[0])):
                found.add(mark[1])
    return sorted(found - listed)


class LaptopCheckTests(unittest.TestCase):
    def test_each_row_names_a_check_of_its_project(self):
        for project, mode, name, kind in rows():
            with self.subTest(name):
                self.assertIn(kind, ("timed", "drag", "gpu", "readiness"))
                self.assertTrue(any(f'"{name}"' in text for text in sources(project)))
                self.assertTrue(mode == "-" or any(f'"{mode}"' in text for text in sources(project)))

    def test_each_timed_check_is_listed(self):
        listed = {name for project, _, name, kind in rows() if project == "Desktop" and kind != "gpu"} | {name for name in EXEMPT if name.startswith("LaptopChecks_")}
        texts = sources("Desktop")
        named = {mark[1] for text in map(without_readiness, texts) for mark in CHECK.finditer(text) if TIMED.search(mark[1])}
        self.assertEqual(sorted(named - listed), [])
        self.assertEqual(unlisted(texts, listed, OWN.search), [])

    def test_each_check_of_the_real_gpu_is_listed(self):
        listed = {name for _, _, name, kind in rows() if kind == "gpu"}
        for project in ("Analysis", "Desktop", "Cli"):
            self.assertEqual(unlisted(sources(project), listed, takes_gpu), [], project)

    def test_each_budget_of_a_time_is_listed_or_exempt(self):
        listed = {name for _, _, name, kind in rows() if kind != "gpu"}
        found = {name for project in PROJECTS for name in unlisted(sources(project), listed, budgeted)}
        self.assertEqual(sorted(found - set(EXEMPT)), [])
        self.assertEqual(sorted(set(EXEMPT) - found), [], "an exemption without its check")

    def test_a_budget_is_found_in_each_project(self):
        for body in ('LaptopChecks.Budget("a", ms, 250);', 'LaptopChecks.MedianBudget("a", all, 33);', 'LaptopChecks.KnownMiss("a", ms, 50, 3000, "x");',
                     'Require(watch.ElapsedMilliseconds < 250, "slow");'):
            with self.subTest(body):
                self.assertTrue(budgeted(body))

    def test_a_skip_outside_a_check_is_printed_once_across_the_parts(self):
        """Each part of a cut suite runs the registration code, so a bare SKIP line stands in each part, and a name twice is a red run."""
        self.assertEqual(bare_skips(["if (x)\n    Console.WriteLine(\"SKIP Live set it\");"]), ["Live"])
        self.assertEqual(bare_skips(["if (DesktopChecks.FirstPartOrWhole)\n    Console.WriteLine(\"SKIP Live set it\");"]), [])
        self.assertEqual(bare_skips(sources("Desktop")), [])

    def test_desktop_has_no_plain_xunit_test(self):
        """The hosted jobs start the Desktop harness by its modes and not through dotnet test, so a plain test would run on no runner."""
        self.assertEqual([text[:80] for text in sources("Desktop") if re.search(r"\[(?:Xunit\.)?(?:Fact|Theory)\b", text)], [])

    def test_the_default_options_take_the_gpu(self):
        for body, wanted in (("new LiveGpuSimulatorOptions(GridPreset: Compact)", True), ("new LiveGpuSimulatorOptions(\n A: F(1),\n AllowHardwareGpu: false)", False),
                             ("LiveGpuSimulatorFactory.Create()", True), ("new LiveGpuLbmSimulator()", True), ("LiveGpuSimulatorFactory.Create(options)", False)):
            with self.subTest(body):
                self.assertEqual(takes_gpu(body), wanted)

    def test_a_planted_check_is_found(self):
        text = ('class A\n{\n    static void Run()\n    {\n        Check("Plain", Slow);\n        Check("Inline", () =>\n        {\n'
                '            throw new BudgetException("x");\n        });\n        Check("Clean", Other);\n    }\n'
                '    private static void Slow()\n    {\n        throw new BudgetException("y");\n    }\n    private static void Other()\n    {\n    }\n}\n')
        self.assertEqual(unlisted([text], set(), lambda body: "new BudgetException(" in body), ["Inline", "Plain"])
        self.assertEqual(unlisted([text], {"Inline"}, lambda body: "new BudgetException(" in body), ["Plain"])


if __name__ == "__main__":
    unittest.main()
