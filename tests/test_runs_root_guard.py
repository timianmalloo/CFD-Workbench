"""tools/runs-root-guard.sh: a test run leaves no folder in the real runs root (item 4, FR-080, user request 2026-12-15).

Earlier test runs left 10 run folders (9.9 GB) under %LOCALAPPDATA%\\CFD Workbench\\cfd-runs because a Desktop check started
real runs. The guard lists the real root before the suite and after it, fails by name when a folder appeared or vanished, and
never deletes. These checks point the guard at a temporary root (CFDW_RUNS_ROOT_GUARD_ROOT); none touches the real one.
"""
import os
import pathlib
import shutil
import subprocess
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[1]
GUARD = ROOT / "tools" / "runs-root-guard.sh"
RUN_TESTS = ROOT / "tools" / "run-tests.sh"


def bash() -> str | None:
    git = shutil.which("git")
    if os.name == "nt" and git:
        for parent in pathlib.Path(git).resolve().parents[:3]:
            if (parent / "bin" / "bash.exe").is_file():
                return str(parent / "bin" / "bash.exe")
    return shutil.which("bash")


@unittest.skipIf(bash() is None, "needs bash")
class RunsRootGuardTests(unittest.TestCase):
    def guard(self, root: pathlib.Path, *args: str) -> subprocess.CompletedProcess:
        env = dict(os.environ, CFDW_RUNS_ROOT_GUARD_ROOT=root.as_posix())
        return subprocess.run([bash(), GUARD.as_posix(), *args], capture_output=True, text=True, env=env)

    def test_unchanged_root_passes(self):
        with tempfile.TemporaryDirectory() as scratch:
            runs = pathlib.Path(scratch, "runs")
            (runs / "20260101T000000Z-aaaaaaaa").mkdir(parents=True)
            snapshot = pathlib.Path(scratch, "before.txt")
            self.assertEqual(0, self.guard(runs, "snapshot", snapshot.as_posix()).returncode)
            result = self.guard(runs, "compare", snapshot.as_posix())
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_new_folder_fails_by_name(self):
        with tempfile.TemporaryDirectory() as scratch:
            runs = pathlib.Path(scratch, "runs")
            (runs / "20260101T000000Z-aaaaaaaa").mkdir(parents=True)
            snapshot = pathlib.Path(scratch, "before.txt")
            self.guard(runs, "snapshot", snapshot.as_posix())
            (runs / "20260102T000000Z-bbbbbbbb").mkdir()
            result = self.guard(runs, "compare", snapshot.as_posix())
            self.assertEqual(1, result.returncode)
            self.assertIn("20260102T000000Z-bbbbbbbb", result.stdout + result.stderr)
            self.assertTrue((runs / "20260102T000000Z-bbbbbbbb").is_dir(), "the guard never deletes")

    def test_vanished_folder_fails_by_name(self):
        with tempfile.TemporaryDirectory() as scratch:
            runs = pathlib.Path(scratch, "runs")
            (runs / "20260101T000000Z-aaaaaaaa").mkdir(parents=True)
            snapshot = pathlib.Path(scratch, "before.txt")
            self.guard(runs, "snapshot", snapshot.as_posix())
            (runs / "20260101T000000Z-aaaaaaaa").rmdir()
            result = self.guard(runs, "compare", snapshot.as_posix())
            self.assertEqual(1, result.returncode)
            self.assertIn("20260101T000000Z-aaaaaaaa", result.stdout + result.stderr)

    def test_missing_root_is_an_empty_listing(self):
        with tempfile.TemporaryDirectory() as scratch:
            runs = pathlib.Path(scratch, "never-made")
            snapshot = pathlib.Path(scratch, "before.txt")
            self.assertEqual(0, self.guard(runs, "snapshot", snapshot.as_posix()).returncode)
            self.assertEqual(0, self.guard(runs, "compare", snapshot.as_posix()).returncode)
            runs.mkdir()
            (runs / "20260103T000000Z-cccccccc").mkdir()
            self.assertEqual(1, self.guard(runs, "compare", snapshot.as_posix()).returncode)

    def test_run_tests_wires_the_guard_before_and_after(self):
        text = RUN_TESTS.read_text(encoding="utf-8")
        before = text.find("runs-root-guard.sh\" snapshot")
        after = text.find("runs-root-guard.sh\" compare")
        self.assertGreater(before, 0, "run-tests.sh must snapshot the real runs root")
        self.assertGreater(after, before, "run-tests.sh must compare after the suite")
        self.assertLess(before, text.find("dotnet test \"tests/"), "the snapshot is taken before any test starts")


if __name__ == "__main__":
    unittest.main()
