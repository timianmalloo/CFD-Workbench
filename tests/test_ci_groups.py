"""The groups of the CI jobs are together the whole run: `rest`, and each part of the Analysis harness once.

A part that no job names would drop its checks without a red.
"""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]


def problem(workflow):
    """What is missing from the groups of the workflow text, or None."""
    listed = re.search(r"^\s+group: \[([^\]]+)\]", workflow, re.M)
    if listed is None or "tools/run-tests.sh --group=${{ matrix.group }}" not in workflow:
        return "no job runs tools/run-tests.sh by group"
    groups = [group.strip() for group in listed[1].split(",")]
    parts = [re.fullmatch(r"analysis-(\d)/(\d)", group) for group in groups if group != "rest"]
    if groups.count("rest") != 1 or None in parts or not parts:
        return f"not one `rest` and the parts of Analysis: {groups}"
    if sorted((int(part[1]), int(part[2])) for part in parts) != [(k, len(parts)) for k in range(1, len(parts) + 1)]:
        return f"the parts of Analysis are not each of n once: {groups}"
    return None


class CiGroupTests(unittest.TestCase):
    def test_the_groups_of_the_workflow_are_the_whole_run(self):
        self.assertIsNone(problem((ROOT / ".github/workflows/tests.yml").read_text(encoding="utf-8")))

    def test_a_missing_or_doubled_group_is_found(self):
        run = "        group: [%s]\n      run: bash tools/run-tests.sh --group=${{ matrix.group }}\n"
        self.assertIsNone(problem(run % "rest, analysis-1/2, analysis-2/2"))
        for groups in ("analysis-1/2, analysis-2/2", "rest", "rest, analysis-1/2", "rest, analysis-1/2, analysis-1/2",
                       "rest, analysis-1/3, analysis-2/3", "rest, rest, analysis-1/1", "rest, analysis"):
            with self.subTest(groups):
                self.assertIsNotNone(problem(run % groups))
        self.assertIsNotNone(problem("run: bash tools/run-tests.sh --no-desktop\n"))


if __name__ == "__main__":
    unittest.main()
