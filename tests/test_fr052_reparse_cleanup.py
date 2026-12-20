"""FR-052: unlink junction fixtures without walking their targets."""

from contextlib import redirect_stdout
import importlib.util
import io
import os
from pathlib import Path
import subprocess
import tempfile
import time
import unittest


SCRIPTS = Path(__file__).resolve().parents[1] / "docs" / "ai-forward-pack" / "scripts"
SPEC = importlib.util.spec_from_file_location("coord_core", SCRIPTS / "coord-core.py")
COORD = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(COORD)


@unittest.skipUnless(os.name == "nt", "NTFS directory junction fixture")
class ReparseCleanupTests(unittest.TestCase):
    def setUp(self):
        self.sandbox = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        self.root = self.sandbox / "worktree"
        self.root.mkdir()

    def junction(self, link, target):
        subprocess.run(["cmd.exe", "/d", "/c", "mklink", "/J", str(link), str(target)],
                       check=True, capture_output=True)
        self.assertTrue(link.is_junction())

    def test_unlinks_inward_and_dangling_junctions_but_preserves_targets(self):
        scratch = self.root / ".tmp-tests" / "tmp"
        target = scratch / "real"
        target.mkdir(parents=True)
        sentinel = target / "keep"
        sentinel.write_text("target data", encoding="utf-8")
        inward = scratch / "nested" / "inward"
        inward.parent.mkdir()
        self.junction(inward, target)
        dangling = scratch / "dangling"
        self.junction(dangling, scratch / "missing")
        back_to_root = scratch / "back-to-root"
        self.junction(back_to_root, self.root)

        outside = self.sandbox / "worktree-other"
        outside.mkdir()
        outward = scratch / "outward"
        self.junction(outward, outside)
        hidden = outside / "must-not-visit"
        self.junction(hidden, target)

        self.assertEqual(3, COORD.unlink_inward_junctions(self.root))
        self.assertFalse(os.path.lexists(inward))
        self.assertFalse(os.path.lexists(dangling))
        self.assertFalse(os.path.lexists(back_to_root))
        self.assertEqual("target data", sentinel.read_text(encoding="utf-8"))
        self.assertTrue(outward.is_junction())
        self.assertTrue(hidden.is_junction())
        self.assertEqual(0, COORD.unlink_inward_junctions(self.root))

    def test_refuses_a_junction_as_cleanup_root(self):
        alias = self.sandbox / "alias"
        self.junction(alias, self.root)
        with self.assertRaises(OSError):
            COORD.unlink_inward_junctions(alias)
        self.assertTrue(alias.is_junction())
        self.assertTrue(self.root.is_dir())

    def test_worktree_cleanup_unlinks_only_after_explicit_clean_removal(self):
        def git(*args):
            return subprocess.run(["git", "-C", str(self.root), *args], check=True,
                                  capture_output=True, text=True).stdout

        git("init", "--initial-branch=main")
        git("config", "core.hooksPath", str(self.sandbox / "no-hooks"))
        (self.root / ".gitignore").write_text(".tmp-tests/\n", encoding="utf-8")
        git("add", ".gitignore")
        git("-c", "user.name=FR-052 Test", "-c", "user.email=test@example.invalid",
            "commit", "-m", "fixture")
        linked = self.sandbox / "linked"
        git("worktree", "add", "-b", "fixture", str(linked))
        scratch = linked / ".tmp-tests" / "tmp"
        target = scratch / "real"
        target.mkdir(parents=True)
        link = scratch / "junction"
        self.junction(link, target)

        def cleanup(remove):
            log = io.StringIO()
            with redirect_stdout(log):
                result = COORD.cmd_worktree(self.sandbox / "ledger", self.root, "cleanup",
                                            self.root, time.time(), remove=remove, only=linked)
            self.assertEqual(0, result, log.getvalue())
            return log.getvalue()

        self.assertIn("WOULD", cleanup(remove=False))
        self.assertTrue(link.is_junction())
        untracked = linked / "untracked.txt"
        untracked.write_text("work to keep", encoding="utf-8")
        self.assertIn("uncommitted or untracked", cleanup(remove=True))
        self.assertTrue(link.is_junction())
        self.assertEqual("work to keep", untracked.read_text(encoding="utf-8"))
        untracked.unlink()

        self.assertIn("UNLINKED 1 inward junction(s)", cleanup(remove=True))
        self.assertFalse(linked.exists())
        inventory, error = COORD.worktree_inventory(self.root)
        self.assertIsNone(error)
        self.assertEqual(1, len(inventory))


if __name__ == "__main__":
    unittest.main()
