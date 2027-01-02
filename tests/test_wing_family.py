"""The wing family's table: the tests of its comparison, and that the stored table is the parent's or says what its replacement cost.

The second needs git's history. A shallow clone has none, so there it is skipped by name (CI checks out one commit); at a join it runs.
A Core test holds the table to the hash in its log in both places. See docs/proof/wing-family/README.md.
"""
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "docs/proof/wing-family"))
import table  # noqa: E402
from test_table import Boundary, Compare, Head, NewMeasure, Replacement  # noqa: E402,F401  (unittest finds them here)


def check(root, branch="origin/main"):
    try:
        return table.baseline(root, branch)[1]
    except table.NoHistory as reason:
        raise unittest.SkipTest(f"WING-FAMILY-TABLE not checked against its parent: {reason}") from reason


class StoredTable(unittest.TestCase):
    def test_the_stored_table_is_the_parents_or_says_what_it_cost(self):
        self.assertRegex(check(ROOT), r"^(the table of the parent [0-9a-f]{9}|first table: sha256 [0-9a-f]{64}|table replaced: \d+ better, \d+ worse, reason \S+; )")


class History(unittest.TestCase):
    """Only a shallow clone is a reason to skip. A full one that has no parent is red."""

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.full, self.shallow = Path(folder.name) / "full", Path(folder.name) / "shallow"
        self.git("init", "-q", "-b", "main", str(self.full))
        for text in ("1", "2"):
            (self.full / "a").write_text(text, encoding="utf-8")
            self.git("-C", str(self.full), "add", "-A")
            self.git("-C", str(self.full), "commit", "-q", "--no-gpg-sign", "-m", text)

    def git(self, *arguments):
        subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.invalid", *arguments], check=True, capture_output=True)

    def test_a_shallow_clone_is_skipped_and_says_so(self):
        self.git("clone", "-q", "--depth", "1", self.full.as_uri(), str(self.shallow))
        for branch in ("origin/main", "origin/not-fetched"):
            with self.subTest(branch=branch), self.assertRaises(unittest.SkipTest) as skipped:
                check(self.shallow, branch)
            self.assertIn("WING-FAMILY-TABLE not checked against its parent: a shallow clone", str(skipped.exception))

    def test_a_full_clone_without_the_branch_is_red(self):
        with self.assertRaises(SystemExit) as red:
            check(self.full, "origin/main")
        self.assertIn("no parent of HEAD on origin/main", str(red.exception))


if __name__ == "__main__":
    unittest.main()
