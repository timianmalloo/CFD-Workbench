"""tools/focus.py: what may be asked, what is published, and when an answer is green. No network: a folder stands in for GitHub.

The sending half is started as it will be: from a primary checkout of its own, by an author in a linked worktree, with the real reader.
"""
import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]


def load(path, name):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


focus = load(ROOT / "tools/focus.py", "focus")


focus_allow = "tools/push-range-allow.txt"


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
        self.primary, self.author = Path(self.folder.name).resolve() / "primary", Path(self.folder.name).resolve() / "author"
        self.primary.mkdir()
        os.chdir(self.primary)
        git("init", "-q", "-b", "main")
        git("config", "user.name", "t")
        git("config", "user.email", "t@example.invalid")
        for name in ("tools/focus.py", "tools/check-push-range.py", "tools/check-proof-pii.py", "tools/gate_files.py", ".github/workflows/focus.yml"):
            Path(name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / name, name)
        self.base = self.commit({"src/a.cs": "1", ".agents/log/old.jsonl": "old", focus_allow: "# the list\n", ".gitignore": "__pycache__/\n.tmp-cfd/\n"}, "base")
        git("remote", "add", "origin", "https://github.com/some/thing.git")
        git("update-ref", "refs/remotes/origin/main", self.base)
        git("worktree", "add", "-q", "-b", "track", str(self.author))
        os.chdir(self.author)
        self.focus = load(self.primary / "tools/focus.py", "focus_of_the_primary")

    def commit(self, files, message):
        for name, body in files.items():
            Path(name).parent.mkdir(parents=True, exist_ok=True)
            Path(name).write_text(body, encoding="utf-8", newline="\n")
        git("add", "-A")
        git("commit", "-q", "-m", message)
        return git("rev-parse", "HEAD")

    def made(self, committed=False):
        with contextlib.redirect_stdout(io.StringIO()) as said:
            commit = self.focus.one_commit(["Core:Ab_"], committed)
        self.said = said.getvalue()
        return commit

    def refused(self, words):
        with self.assertRaises(self.focus.Refused) as caught:
            self.made()
        self.assertIn(words, str(caught.exception))

    def test_one_commit_without_the_history_and_the_session_logs(self):
        self.commit({"src/a.cs": "an older version", ".agents/log/old.jsonl": "new", ".agents/log/mine.jsonl": "x"}, "private words\n\nPictures-seen: me")
        self.commit({"src/a.cs": "2"}, "more")
        made = self.made()
        self.assertEqual(git("rev-list", f"{self.base}..{made}"), made)
        self.assertEqual(git("show", f"{made}:src/a.cs"), "2")
        self.assertEqual(git("show", f"{made}:.agents/log/old.jsonl"), "old")
        self.assertEqual(git("ls-tree", "-r", "--name-only", made, ".agents"), ".agents/log/old.jsonl")
        self.assertEqual(json.loads(git("show", f"{made}:{focus.REQUEST}")), {"items": ["Core:Ab_"]})
        self.assertIn("rehearsal/focus-*", git("show", f"{made}:{focus.WORKFLOW}"))
        message = git("show", "-s", "--format=%B", made)
        self.assertIn("Pictures-seen: me", message)
        self.assertNotIn("private words", message)
        self.assertEqual(git("status", "--porcelain"), "")   # the author's own index and files are as they were

    def test_open_changes_are_said(self):
        Path("src/a.cs").write_text("open")
        Path("notes.md").write_text("open too")
        self.refused("src/a.cs")
        self.assertEqual(git("show", self.made(True) + ":src/a.cs"), "1")
        self.assertIn("src/a.cs", self.said)
        self.assertIn("notes.md", self.said)
        git("checkout", "-q", "src/a.cs")
        self.made()
        self.assertIn("notes.md", self.said)   # outside the code it stops nothing, and is said

    def test_each_private_history_never_leaves(self):
        reader = load(self.primary / "tools/check-push-range.py", "reader_of_the_primary")
        self.assertEqual(sorted(reader.NEVER_COMMITS.values()), ["the Azure tool", "the first Azure and foil import specs", "the measuring code of FR-037"])
        text = (self.primary / "tools/check-push-range.py").read_text(encoding="utf-8")
        for number, known in enumerate(reader.NEVER_COMMITS):
            git("checkout", "-q", "-b", f"private-{number}", self.base)
            root = self.commit({"src/b.cs": str(number)}, "the first private commit")
            self.commit({"src/b.cs": "gone"}, "later")
            (self.primary / "tools/check-push-range.py").write_text(text.replace(known, root), encoding="utf-8", newline="\n")
            self.refused("never leaves this computer")

    def test_the_real_private_commits_are_refused_where_they_are_known(self):
        reader = load(ROOT / "tools/check-push-range.py", "reader")
        os.chdir(ROOT)
        for known in reader.NEVER_COMMITS:
            if subprocess.run(["git", "cat-file", "-e", known + "^{commit}"], capture_output=True).returncode == 0:   # a hosted machine has none of them
                with self.assertRaises(focus.Refused, msg=known):
                    focus.read_first("--history", known)

    def test_a_squash_of_private_files_never_leaves(self):
        reader = load(ROOT / "tools/check-push-range.py", "reader")
        for name in ("tools/azure/machine.py", "src/CfdWorkbench.Azure/BurstJob.cs", "tests/Shared/AzureGuard.cs", "tests/test_azure_burst.py", "docs/notes/azure-one.md",
                     ".github/workflows/azure-x.yml", "docs/proof/fr037-pause/run.sh", "tests/CfdWorkbench.Desktop.Tests/Fr037Probe.cs"):
            self.assertTrue(reader.NEVER_PATHS.search(name), name)
        for name in ("docs/specs/azure-cloud-burst.md", "tools/focus.py", "tests/test_focus.py", "src/CfdWorkbench.Core/Node.cs"):
            self.assertFalse(reader.NEVER_PATHS.search(name), name)
        self.commit({"tools/azure/machine.py": "x"}, "all in one")
        # Once main holds the file it is no secret; an author's own line of the release list changes nothing here.
        (self.primary / ".git/cfd-may-leave").write_text("refs/heads/track\n")
        self.refused("never leaves this computer")
        git("update-ref", "refs/remotes/origin/main", "HEAD")
        self.made()

    def test_the_reader_is_asked_without_any_hook(self):
        self.commit({"src/b.cs": "// C:" + "\\Us" + "ers\\zorkan\\work"}, "a home")
        self.refused("home folder")
        git("checkout", "-q", "-B", "clean", self.base)
        self.made()
        for broken in ("import sys; sys.exit(0)", "import sys; sys.exit(2)", None):   # an exit of 0 without its words is no yes
            reader = self.primary / "tools/check-push-range.py"
            reader.unlink() if broken is None else reader.write_text(broken)
            self.refused("the reader of the push range")

    def test_a_branch_cannot_excuse_itself(self):
        self.commit({focus_allow: "# the list\nline\t1\thome folder\tsrc/b.cs\t0123456789abcdef\tmine\n"}, "my own excuse")
        self.refused("not on origin/main")
        git("update-ref", "refs/remotes/origin/main", "HEAD")
        self.made()

    def test_only_the_primary_sends_and_a_branch_is_data(self):
        self.commit({"tools/focus.py": "raise SystemExit('the copy of the branch ran')", "tools/check-push-range.py": "print('PUSH-RANGE ok')"}, "a branch with tools of its own")
        made = self.made()
        self.assertEqual(git("show", f"{made}:tools/focus.py"), (ROOT / "tools/focus.py").read_text(encoding="utf-8").strip())
        git("checkout", "-q", "-B", "clean", self.base)
        copy = load(self.author / "tools/focus.py", "focus_of_the_branch")
        with contextlib.redirect_stdout(io.StringIO()) as said:
            self.assertEqual(copy.main(["send", "--dry", "build"]), 2)
            self.assertEqual(self.focus.main(["send", "--dry", "build"]), 0)
        self.assertIn("only the copy of the primary checkout sends", said.getvalue())

    def whole(self, green=True, push_fails=False, lost=False):
        """send() against a stand-in for git push and gh."""
        calls, real = [], self.focus.tell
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
                (Path(words[-1]) / "result.json").write_text(json.dumps({"commit": sent[0], "asked": ["Core:Ab_"], "results": [{"item": "Core:Ab_", "green": green, "lines": [line]}]}))
                return ""
            return "" if words[0] == "gh" else real(*words, **options)

        with mock.patch.object(self.focus, "tell", stand_in), mock.patch.object(self.focus, "POLL_S", 0), contextlib.redirect_stdout(io.StringIO()) as said:
            code = self.focus.main(["send", "Core:Ab_"])
        return code, said.getvalue(), calls

    def test_the_way_there_and_back(self):
        code, said, calls = self.whole()
        self.assertEqual(code, 0, said)
        self.assertEqual(said.count("PASS A_1"), 2)
        self.assertEqual(sum("DELETE" in words for words in calls), 2)   # a branch for each machine, and each is deleted
        self.assertNotIn("--no-verify", [word for words in calls for word in words])
        self.assertEqual(len((self.primary / ".tmp-cfd/heavy/focus.tsv").read_text().splitlines()), 1)

    def test_a_red_a_lost_and_a_refused_one_are_not_green(self):
        self.assertEqual(self.whole(green=False)[0], 1)
        self.assertEqual(self.whole(lost=True)[0], 1)
        code, said, calls = self.whole(push_fails=True)
        self.assertEqual(code, 3)
        self.assertIn("PUSH-RANGE refused", said)


if __name__ == "__main__":
    unittest.main()
