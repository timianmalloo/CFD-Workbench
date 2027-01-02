"""tools/focus.py: what may be asked, what is published, and when an answer is green. No network: a folder stands in for GitHub."""
import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("focus", ROOT / "tools/focus.py")
focus = importlib.util.module_from_spec(spec)
spec.loader.exec_module(focus)


def git(*words):
    return subprocess.run(["git", *words], check=True, capture_output=True, text=True, encoding="utf-8").stdout.strip()


class WhatMayBeAsked(unittest.TestCase):
    def test_the_allow_list(self):
        for item in ("build", "Core", "Cli:Cli_WingPrompt_,Cli_WingWords_", "Desktop:--studio-desktop", "Desktop:--studio-desktop:Fr359_", "py:test_xmsg"):
            self.assertEqual(focus.checked([item]), [item])
        for item in ("", "Desktop", "Desktop:Fr359_", "Core:--readiness", "Core:A_;whoami", "Core:$(id)", "Core:A_ B_", "py:test_x/../../y", "py:os", "Core\n",
                     "build --help", "Solver", "Core:", "Core:Ab,,Cd", "Desktop:--x=1"):
            with self.assertRaises(focus.Refused, msg=item):
                focus.checked([item])
        for items in ([], ["build"] * 13, "build", [1]):
            with self.assertRaises(focus.Refused):
                focus.checked(items)

    def test_the_command_line_refuses(self):
        for words in (["send", "--on", "mac", "build"], ["send", "--on", "x64,x64", "build"], ["send", "--on", "linux", "Desktop:--studio-desktop"], ["send"], ["send", "--force", "build"]):
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(focus.main(words), 2, words)


class WhenAnItemIsGreen(unittest.TestCase):
    def test_an_exit_of_zero_proves_nothing(self):
        rows = (("Core:A_", "PASS A_1\n", 0, True), ("Core:A_", "PASS A_1\n", 1, False), ("Core:A_", "PASS A_1\nFAIL A_2 x\n", 0, False),
                ("Core:A_,B_", "PASS A_1\n", 0, False), ("Core:A_,B_", "PASS A_1\nSKIP B_1 laptop-only\n", 0, False), ("Core", "", 0, False),
                ("Core", "PASS A\nSKIP B x\n", 0, True), ("build", "", 0, True), ("build", "x.cs(1,2): error CS1002: ; expected", 1, False),
                ("py:test_x", "Ran 3 tests in 1s\n\nOK", 0, True), ("py:test_x", "Ran 0 tests in 0s", 0, False), ("py:test_x", "Ran 3 tests in 1s", 1, False))
        for item, text, code, green in rows:
            said, lines = focus.judge(item, text, code)
            self.assertEqual(said, green, (item, text, code))
            self.assertEqual(any(line.startswith("FAIL ") for line in lines), not green, (item, text, code))

    def test_an_answer_of_another_request_is_red(self):
        with tempfile.TemporaryDirectory() as folder:
            result = {"commit": "c", "asked": ["Core"], "results": [{"item": "Core", "green": True, "lines": ["PASS A"]}]}
            at = Path(folder) / "result.json"
            self.assertFalse(focus.answer(Path(folder), "c", ["Core"])[0])
            at.write_text(json.dumps(result))
            self.assertEqual(focus.answer(Path(folder), "c", ["Core"]), (True, ["PASS A"]))
            self.assertFalse(focus.answer(Path(folder), "d", ["Core"])[0])
            self.assertFalse(focus.answer(Path(folder), "c", ["Cli"])[0])
            at.write_text(json.dumps(result | {"results": []}))
            self.assertFalse(focus.answer(Path(folder), "c", ["Core"])[0])


class TheRunner(unittest.TestCase):
    def test_a_program_past_its_time_is_stopped(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(focus.child([sys.executable, "-c", "import time; time.sleep(60)"], Path(folder) / "log", dict(os.environ), 1), 124)

    def test_a_python_item_runs_and_is_written_down(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "tests").mkdir()
            (root / ".github").mkdir()
            (root / "tests/test_one.py").write_text("import os, unittest\nclass T(unittest.TestCase):\n def test_a(self): self.assertNotIn('CFD_X', os.environ)\n")
            (root / focus.REQUEST).write_text('{"items": ["py:test_one"]}')
            here = os.getcwd()
            try:
                os.chdir(root)   # the runner starts in the repository
                with mock.patch.dict(os.environ, {"CFD_X": "1", "GITHUB_SHA": "c"}), contextlib.redirect_stdout(io.StringIO()):
                    self.assertEqual(focus.run(root / "out", root), 0)
            finally:
                os.chdir(here)
            self.assertEqual(focus.answer(root / "out", "c", ["py:test_one"])[0], True)


class WhatIsPublished(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.here = os.getcwd()
        self.addCleanup(self.folder.cleanup)
        self.addCleanup(lambda: os.chdir(self.here))
        keep = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")} | {"GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_NOSYSTEM": "1"}
        patch = mock.patch.dict(os.environ, keep, clear=True)
        patch.start()
        self.addCleanup(patch.stop)
        os.chdir(self.folder.name)
        git("init", "-q", "-b", "main")
        git("config", "user.name", "t")
        git("config", "user.email", "t@example.invalid")
        self.base = self.commit({"src/a.cs": "1", ".agents/log/old.jsonl": "old"}, "base")
        git("remote", "add", "origin", "https://github.com/some/thing.git")
        git("update-ref", "refs/remotes/origin/main", self.base)

    def commit(self, files, message):
        for name, text in files.items():
            Path(name).parent.mkdir(parents=True, exist_ok=True)
            Path(name).write_text(text)
        git("add", "-A")
        git("commit", "-q", "-m", message)
        return git("rev-parse", "HEAD")

    def test_one_commit_without_the_history_and_the_session_logs(self):
        self.commit({"src/a.cs": "an older version", ".agents/log/old.jsonl": "new", ".agents/log/mine.jsonl": "x"}, "private words\n\nPictures-seen: me")
        self.commit({"src/a.cs": "2"}, "more")
        made = focus.one_commit(["Core:A_"], False)
        self.assertEqual(git("rev-list", f"{self.base}..{made}"), made)
        self.assertEqual(git("show", f"{made}:src/a.cs"), "2")
        self.assertEqual(git("show", f"{made}:.agents/log/old.jsonl"), "old")
        self.assertEqual(git("ls-tree", "-r", "--name-only", made, ".agents"), ".agents/log/old.jsonl")
        self.assertEqual(json.loads(git("show", f"{made}:{focus.REQUEST}")), {"items": ["Core:A_"]})
        self.assertEqual(git("show", f"{made}:{focus.TOOL}"), (ROOT / focus.TOOL).read_text(encoding="utf-8").strip())
        self.assertIn("rehearsal/focus-*", git("show", f"{made}:{focus.WORKFLOW}"))
        message = git("show", "-s", "--format=%B", made)
        self.assertIn("Pictures-seen: me", message)
        self.assertNotIn("private words", message)
        self.assertEqual(git("status", "--porcelain"), "")   # the author's own index and files are as they were

    def test_open_changes_are_said(self):
        Path("src/a.cs").write_text("open")
        with self.assertRaises(focus.Refused):
            focus.one_commit(["Core"], False)
        self.assertEqual(git("show", focus.one_commit(["Core"], True) + ":src/a.cs"), "1")

    def test_a_private_history_never_leaves(self):
        root = self.commit({"src/b.cs": "1"}, "the root of the private history")
        self.commit({"src/b.cs": "2"}, "later")
        with mock.patch.object(focus, "PRIVATE_ROOTS", (root[:12],)):
            with self.assertRaises(focus.Refused):
                focus.one_commit(["Core"], False)
            git("checkout", "-q", "-b", "other", self.base)
            focus.one_commit(["Core"], False)

    def whole(self, green=True, push_fails=False, lost=False):
        """send() against a stand-in for git push and gh."""
        calls, real = [], focus.tell
        sent = []

        def stand_in(*words, **options):
            calls.append(words)
            if words[:2] == ("git", "push"):
                if push_fails:
                    raise RuntimeError("git push: PUSH-RANGE refused")
                sent.append(words[4].split(":")[0])
                return ""
            if words[:3] == ("gh", "run", "list"):
                return json.dumps([{"databaseId": 7, "status": "completed"}])
            if words[:3] == ("gh", "run", "download"):
                if lost:
                    raise RuntimeError("gh run download: exit 1")
                Path(words[-1]).mkdir(parents=True)
                line = "PASS A_1" if green else "FAIL A_1 x"
                (Path(words[-1]) / "result.json").write_text(json.dumps({"commit": sent[0], "asked": ["Core:A_"], "results": [{"item": "Core:A_", "green": green, "lines": [line]}]}))
                return ""
            return "" if words[0] == "gh" else real(*words, **options)

        with mock.patch.object(focus, "tell", stand_in), mock.patch.object(focus, "POLL_S", 0), contextlib.redirect_stdout(io.StringIO()) as said:
            code = focus.main(["send", "Core:A_"])
        return code, said.getvalue(), calls

    def test_the_way_there_and_back(self):
        code, said, calls = self.whole()
        self.assertEqual(code, 0, said)
        self.assertEqual(said.count("PASS A_1"), 2)
        self.assertEqual(sum("DELETE" in words for words in calls), 2)   # a branch for each machine, and each is deleted
        self.assertNotIn("--no-verify", [word for words in calls for word in words])
        self.assertEqual(len(Path(".tmp-cfd/heavy/focus.tsv").read_text().splitlines()), 1)

    def test_a_red_a_lost_and_a_refused_one_are_not_green(self):
        self.assertEqual(self.whole(green=False)[0], 1)
        self.assertEqual(self.whole(lost=True)[0], 1)
        code, said, calls = self.whole(push_fails=True)
        self.assertEqual(code, 3)
        self.assertIn("PUSH-RANGE refused", said)


if __name__ == "__main__":
    unittest.main()
