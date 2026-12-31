"""tests/laptop-checks.txt holds each check that a hosted runner cannot judge: wall-clock budgets and the real GPU.

Limits: a new timed check is found by its name (TIMED) or when it calls LaptopChecks.Budget in the method that its line names;
one with another name that compares a time by itself is not seen.
"""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]
TIMED = re.compile(r"Under\d+Ms|Within\d+Ms|WithinBudget|FrameBudget|_Perf_|StaysResponsive")
CHECK = re.compile(r'\bCheck\(\s*"(\w+)",\s*(?:\(\) => (?:\w+\()*)?(\w+)?')


def rows():
    lines = (ROOT / "tests/laptop-checks.txt").read_text(encoding="utf-8").splitlines()
    return [[field.strip() for field in line.split("|")] for line in lines if line.strip() and not line.startswith("#")]


def sources(project):
    return [path.read_text(encoding="utf-8-sig") for path in (ROOT / f"tests/CfdWorkbench.{project}.Tests").rglob("*.cs")
            if not {"bin", "obj"} & set(path.parts)]


def without_readiness(text):
    """The text without the RunReadiness methods: the readiness ring runs those on the laptop."""
    return re.sub(r"\n    (?:public|internal) static void RunReadiness\(\)\n    \{.*?\n    \}", "", text, flags=re.S)


def unlisted(texts, listed, needle):
    """The checks whose own text, or whose method's text in the same file, holds `needle`, and that are not listed."""
    found = set()
    for text in map(without_readiness, texts):
        marks = list(CHECK.finditer(text))
        for index, mark in enumerate(marks):
            method = re.search(rf"\n    [\w ]*static [\w<>\[\] ]+ {mark[2]}\((?:.*?)\n    \}}", text, re.S) if mark[2] else None
            inline = text[mark.start():marks[index + 1].start() if index + 1 < len(marks) else len(text)].split("\n        });")[0].split("\n    }")[0]
            if needle in inline or (method and needle in method[0]):
                found.add(mark[1])
    return sorted(found - listed)


class LaptopCheckTests(unittest.TestCase):
    def test_each_row_names_a_check_of_its_project(self):
        for project, mode, name, kind in rows():
            with self.subTest(name):
                self.assertIn(kind, ("timed", "drag", "gpu"))
                self.assertTrue(any(f'"{name}"' in text for text in sources(project)))
                self.assertTrue(mode == "-" or any(f'"{mode}"' in text for text in sources(project)))

    def test_each_timed_check_is_listed(self):
        listed = {name for project, _, name, kind in rows() if project == "Desktop" and kind != "gpu"}
        texts = sources("Desktop")
        named = {mark[1] for text in map(without_readiness, texts) for mark in CHECK.finditer(text) if TIMED.search(mark[1])}
        self.assertEqual(sorted(named - listed), [])
        self.assertEqual(unlisted(texts, listed, "LaptopChecks.Budget("), [])

    def test_each_check_of_the_real_gpu_is_listed(self):
        listed = {name for _, _, name, kind in rows() if kind == "gpu"}
        for project in ("Analysis", "Desktop", "Cli"):
            self.assertEqual(unlisted(sources(project), listed, "AllowHardwareGpu: true"), [], project)

    def test_a_planted_check_is_found(self):
        text = ('class A\n{\n    static void Run()\n    {\n        Check("Plain", Slow);\n        Check("Inline", () =>\n        {\n'
                '            throw new BudgetException("x");\n        });\n        Check("Clean", Other);\n    }\n'
                '    private static void Slow()\n    {\n        throw new BudgetException("y");\n    }\n    private static void Other()\n    {\n    }\n}\n')
        self.assertEqual(unlisted([text], set(), "new BudgetException("), ["Inline", "Plain"])
        self.assertEqual(unlisted([text], {"Inline"}, "new BudgetException("), ["Plain"])


if __name__ == "__main__":
    unittest.main()
