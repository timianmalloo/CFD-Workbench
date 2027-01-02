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
        end = "RESULT failures=0\n"

        def core(body, names="A_", ran=1):
            return f"{body}{end}SUBSET CFD_TEST_ONLY={names} ran={ran} skipped=9\n"

        desktop = "SPLIT-PARTS process_start_ms=1 avalonia_ms=1 fixture_ms=1 checks_ms=1\n"
        built = "Build succeeded.\n    0 Warning(s)\n    0 Error(s)\n\nTime Elapsed 00:00:38.69\n"
        suite = "test_a (m.T.test_a) ... ok\ntest_b (m.T.test_b)\nIts words. ... skipped 'why'\n"
        rows = (("Core:A_", core("PASS A_1\n"), 0, "green"), ("Core:A_", core("PASS A_1\n"), 1, "red"), ("Core:A_", core("PASS A_1\nFAIL A_2 x\n", ran=2), 0, "red"),
                ("Core:A_,B_", core("PASS A_1\n", "A_,B_"), 0, "red"),
                # another name with the same first letter is no answer
                ("Core:Ab_", core("PASS A_1\n", "Ab_"), 0, "red"), ("Core:Ab_", core("PASS Ab_1\n", "Ab_"), 0, "green"),
                # a skipped check beside a passing one; one that was not asked for changes nothing
                ("Core:A_", core("PASS A_1\nSKIP A_2 live-only\n"), 0, "skipped"), ("Core:A_", core("PASS A_1\nSKIP B_2 live-only\n"), 0, "green"),
                ("Core:A_,B_", core("PASS A_1\nSKIP B_1 laptop-only\n", "A_,B_"), 0, "red"),
                ("Desktop:--uia-probe:Uia_Rail", "PASS Uia_Rail_1\nSKIP Uia_ windows-only\n" + desktop, 0, "skipped"),
                ("Desktop:--x-y:A_", "PASS A_1\nCOST A_1 2.0\nREADINESS-MISS frame value_ms=40\nCOST A_2 2.0\n" + desktop, 0, "skipped"),
                ("Desktop:--x-y:A_", "PASS A_1\nCOST A_1 2.0\nCOST A_layer_toggle 2.0\n" + desktop, 0, "green"),   # a measured time and no check
                # an exit of 0 before the end
                ("Core:A_", "PASS A_1\n", 0, "red"), ("Core:A_", "PASS A_1\n" + end, 0, "red"), ("Core:A_", core("PASS A_1\n", ran=2), 0, "red"),
                ("Core:A_", core("PASS A_1\n", "A_,B_"), 0, "red"), ("Core", end + "PASS A\n", 0, "red"), ("Core", "PASS A\nRESULT failures=2\n", 0, "red"),
                ("Analysis:A_", "PASS A_1\n", 0, "red"), ("Analysis:A_", "PASS A_1\n" + end, 0, "green"), ("Cli", "PASS A\n", 0, "red"), ("Cli", "PASS A\nRESULT exit=0\n", 0, "green"),
                ("Desktop:--x-y:A_", "PASS A_1\n", 0, "red"), ("Desktop:--x-y:A_", "PASS A_1\n" + desktop, 0, "green"),
                ("Desktop:--x-y", "PASS SettleWait_SourceScan_Input--x-y\n" + desktop, 0, "red"),
                ("Core", "", 0, "red"), ("Core", "PASS A\nSKIP B x\n" + end, 0, "skipped"), ("Core", "PASS A\n" + end, 124, "red"),
                # a build and a Python suite: their own closing words decide, and no word FAIL or error before them
                ("build", "", 0, "red"), ("build", "FAIL x\n", 0, "red"), ("build", built, 0, "green"), ("build", "FAIL planted\n" + built, 0, "green"), ("build", built, 1, "red"),
                ("build", built + "and more\n", 0, "red"), ("build", built.replace("0 Error", "2 Error"), 0, "red"), ("build", built.replace("0 Error", "10 Error"), 0, "red"),
                ("build", "x.cs(1,2): error CS1002: ; expected\n", 1, "red"), ("build", "x.cs(1,2): error CS1002: ; expected\n" + built, 0, "red"),
                ("py:test_x", "FAIL planted\nRan 3 tests in 1s\n\nOK\n", 0, "green"), ("py:test_x", "Ran 3 tests in 1s\n\nOK\nFAIL x\n", 0, "red"),
                ("py:test_x", "Ran 3 tests in 1s\n\nOK but\n", 0, "red"),
                ("py:test_x", "Ran 3 tests in 1s\n\nOK\n", 0, "green"), ("py:test_x", "Ran 0 tests in 0s\n\nOK\n", 0, "red"), ("py:test_x", "Ran 3 tests in 1s\n\nFAILED (errors=1)\n", 1, "red"),
                ("py:test_x", "Ran 3 tests in 1s\n", 0, "red"), ("py:test_x", "test_a (m.T.test_a) ... ok\n", 0, "red"),
                ("py:test_x", "Ran 3 tests in 1s\n\nOK (skipped=3)\n", 0, "red"), ("py:test_x", suite + "Ran 2 tests in 1s\n\nOK (skipped=1)\n", 0, "skipped"))
        for item, text, code, expected in rows:
            state, lines = focus.judge(item, text, code)
            self.assertEqual(state, expected, (item, text, code, lines))
            self.assertEqual(any(line.startswith("FAIL ") for line in lines), expected == "red", (item, text, code, lines))
            self.assertTrue(expected != "skipped" or any(line.startswith("skipped here: ") for line in lines), (item, lines))
        self.assertIn("skipped here: test_b (m.T.test_b) 'why'", lines)   # of the last row
        self.assertEqual(focus.worst(["green", "skipped", "none", "red"]), "red")
        self.assertEqual([focus.EXITS[focus.worst(states)] for states in (["green"], ["green", "skipped"], ["skipped", "none"], ["none", "red"])], [0, 4, 3, 1])

    def test_the_closing_lines_are_those_of_the_harnesses(self):
        for project, file, words in (("Core", "IdentityTests.cs", 'WriteLine($"RESULT failures={failures}")'), ("Core", "IdentityTests.cs", "SUBSET CFD_TEST_ONLY={string.Join(',', only)} ran={selected} "),
                                     ("Analysis", "AnalysisChecks.cs", 'WriteLine($"RESULT failures={failures}")'), ("Cli", "Program.cs", 'WriteLine("RESULT exit=" + exit)'),
                                     ("Desktop", "WorkbenchTests.cs", 'SPLIT-PARTS process_start_ms={mainEntryMs} ')):
            self.assertIn(words, (ROOT / f"tests/CfdWorkbench.{project}.Tests" / file).read_text(encoding="utf-8"), project)

    def test_the_answer_is_bound(self):
        bound = {"workflow": focus.WORKFLOW, "run": "7", "attempt": "1", "commit": "c", "mark": "m", "asked": ["Analysis:A_"], "machine": "x64", "branch": "b"}
        log = "PASS A_1\nRESULT failures=0\n"
        one = {"item": "Analysis:A_", "state": "green", "exit": 0, "seconds": 1, "log": "a-0.log", "lines": ["PASS A_1"]}

        def state(said=None, item=None, text=log, conclusion="success"):
            with tempfile.TemporaryDirectory() as folder:
                (Path(folder) / "a-0.log").write_text(text)
                (Path(folder) / "result.json").write_text(json.dumps(bound | {"state": "green", "results": [one | (item or {})]} | (said or {})))
                return focus.answer(Path(folder), bound, conclusion)[0]

        self.assertEqual(state(), "green")
        for name in bound:
            self.assertEqual(state({name: ["Cli"] if name == "asked" else "2"}), "red", name)
        for conclusion in ("failure", "cancelled", "timed_out", "None"):
            self.assertEqual(state(conclusion=conclusion), "red", conclusion)
        self.assertEqual(state(item={"exit": 1}), "red")
        self.assertEqual(state(item={"lines": ["PASS A_1", "FAIL A_2 x"]}), "red")
        self.assertEqual(state(text="PASS A_1\nFAIL A_2 x\nRESULT failures=0\n"), "red")
        self.assertEqual(state(text="PASS A_1\n"), "red")
        self.assertEqual(state({"results": []}), "red")
        self.assertEqual(state(item={"state": "skipped"}), "red")   # the word of the machine and its log differ
        self.assertEqual(state(item={"log": "../result.json"}), "none")
        self.assertEqual(state({"state": "skipped"}, {"state": "skipped"}, "PASS A_1\nSKIP A_2 live\nRESULT failures=0\n", "failure"), "skipped")
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(focus.answer(Path(folder), bound, "success")[0], "none")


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
            (root / focus.REQUEST).write_text('{"items": ["py:test_one"], "mark": "m"}')
            here = os.getcwd()
            try:
                os.chdir(root)   # the runner starts in the repository
                runner = {"CFD_X": "1", "GITHUB_SHA": "c", "GITHUB_REF_NAME": "b", "GITHUB_RUN_ID": "7", "GITHUB_RUN_ATTEMPT": "2", "RUNNER_OS": "Windows", "RUNNER_ARCH": "ARM64",
                          "GITHUB_WORKFLOW_REF": "some/thing/.github/workflows/focus.yml@refs/heads/b"}
                with mock.patch.dict(os.environ, runner), contextlib.redirect_stdout(io.StringIO()):
                    self.assertEqual(focus.run(root / "out", root), 0)
            finally:
                os.chdir(here)
            bound = {"workflow": focus.WORKFLOW, "run": "7", "attempt": "2", "commit": "c", "mark": "m", "asked": ["py:test_one"], "machine": "arm64", "branch": "b"}
            self.assertEqual(focus.answer(root / "out", bound, "success")[0], "green")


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
        self.github = Path(self.folder.name).resolve() / "github.git"   # what is pushed goes here; only gh is played
        git("init", "-q", "--bare", "-b", "main", str(self.github))
        git("remote", "set-url", "--push", "origin", str(self.github))
        git("push", "-q", "origin", "main")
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
            commit = self.focus.one_commit(["Core:Ab_"], committed, "m")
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
        self.assertEqual(json.loads(git("show", f"{made}:{focus.REQUEST}")), {"items": ["Core:Ab_"], "mark": "m"})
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

    def test_the_parent_is_main_of_now_for_a_branch_that_is_behind(self):
        self.commit({"src/b.cs": "mine", ".agents/log/mine.jsonl": "x"}, "the track")
        os.chdir(self.primary)
        now = self.commit({"src/c.cs": "new on main", ".agents/log/old.jsonl": "main now"}, "main goes on")
        git("push", "-q", "origin", "main")
        git("update-ref", "refs/remotes/origin/main", self.base)   # this computer has not seen it yet
        os.chdir(self.author)
        code, said, _ = self.whole()
        self.assertEqual(code, 0, said)
        self.assertIn("1 commit(s) behind origin/main", said)
        self.assertEqual(git("rev-parse", self.sent + "^"), now)
        self.assertEqual(git("show", f"{self.sent}:.agents/log/old.jsonl"), "main now")
        self.assertEqual(git("ls-tree", "-r", "--name-only", self.sent, "src", ".agents").splitlines(), [".agents/log/old.jsonl", "src/a.cs", "src/b.cs"])   # its own files, as they are

    def whole(self, item="Core:Ab_", push_fails=False, lost=(), before=None, change=None, log=None, hold=None, reader=False):
        """send() with a real push to a bare repository; only GitHub's runs are played, each machine with a run of its own.

        The reader of the push range takes seconds, and has its tests above: one whole way goes with it, the others without."""
        calls, real, self.sent = [], self.focus.tell, None
        numbers = {"x64": 70, "arm64": 71}
        text = log or "PASS Ab_1\nRESULT failures=0\nSUBSET CFD_TEST_ONLY=Ab_ ran=1 skipped=3\n"

        def stand_in(*words, **options):
            calls.append(words)
            if words[:2] == ("git", "push"):
                if push_fails:
                    raise RuntimeError("git push: PUSH-RANGE refused")
                self.sent, self.refs = words[-1].split(":")[0], [word.split(":")[1] for word in words if ":refs/heads/" in word]
                if before:
                    before(self.refs)
                real(*words, **options)
                if hold:
                    hold()
                return ""
            if words[:2] == ("gh", "api"):
                branch = words[2].split("branch=")[1].split("&")[0]
                machine = branch.split("-")[1]
                run = {"id": numbers[machine], "run_attempt": 1, "status": "completed", "conclusion": self.conclusion, "path": focus.WORKFLOW, "head_branch": branch, "head_sha": self.sent, "event": "push"}
                other = run | {"id": 99, "path": ".github/workflows/tests.yml", "conclusion": "success"}   # a newer run of another workflow
                return json.dumps({"workflow_runs": [other, run]})
            if words[:3] == ("gh", "run", "download"):
                machine = {str(number): name for name, number in numbers.items()}[words[3]]
                if machine in lost:
                    raise RuntimeError("gh run download: exit 1")
                folder = Path(words[-1])
                folder.mkdir(parents=True)
                (folder / "a-0.log").write_text(text)
                state, lines = focus.judge(item, text, 0)
                branch = next(ref for ref in self.refs if f"focus-{machine}-" in ref).removeprefix("refs/heads/")
                result = {"workflow": focus.WORKFLOW, "run": words[3], "attempt": "1", "commit": self.sent, "mark": branch.split("-", 2)[2], "asked": [item], "machine": machine, "branch": branch,
                          "state": state, "results": [{"item": item, "state": state, "exit": 0, "seconds": 1, "log": "a-0.log", "lines": lines}]}
                (folder / "result.json").write_text(json.dumps(result | (change(machine) if change else {})))
                return ""
            return "" if words[0] == "gh" else real(*words, **options)

        self.conclusion = "success" if focus.judge(item, text, 0)[0] == "green" else "failure"
        judge = self.focus.read_first if reader else lambda *words: None
        with mock.patch.object(self.focus, "read_first", judge), mock.patch.object(self.focus, "tell", stand_in), mock.patch.object(self.focus, "POLL_S", 0), contextlib.redirect_stdout(io.StringIO()) as said:
            try:
                code = self.focus.main(["send", item])
            except KeyboardInterrupt:
                code = None
        return code, said.getvalue(), calls

    def standing(self):
        return [line.split("refs/heads/")[1] for line in git("ls-remote", "--heads", str(self.github)).splitlines() if not line.endswith("/main")]

    def records(self):
        return list((self.primary / ".tmp-cfd/focus-open").glob("*.json"))

    def test_the_way_there_and_back(self):
        code, said, calls = self.whole(reader=True)
        self.assertEqual(code, 0, said)
        self.assertEqual(said.count("-- Core:Ab_: green\nPASS Ab_1"), 2)
        self.assertEqual(len(self.refs), 2)   # a branch for each machine, and each is deleted
        self.assertEqual((self.standing(), self.records()), ([], []))
        self.assertEqual({words[3] for words in calls if words[:3] == ("gh", "run", "download")}, {"70", "71"})
        self.assertNotIn("--no-verify", [word for words in calls for word in words])
        self.assertEqual(len((self.primary / ".tmp-cfd/heavy/focus.tsv").read_text().splitlines()), 1)

    def test_a_red_a_lost_and_a_refused_one_are_not_green(self):
        count = "RESULT failures=0\nSUBSET CFD_TEST_ONLY=Ab_ ran=1 skipped=3\n"
        self.assertEqual(self.whole(log="FAIL Ab_1 x\n" + count)[0], 1)
        code, said, _ = self.whole(log="PASS Ab_1\nSKIP Ab_2 live-only\n" + count)
        self.assertEqual(code, 4)
        self.assertIn("skipped here: Ab_2 live-only", said)
        self.assertEqual(self.whole(lost=("arm64",))[0], 3)
        self.assertEqual(self.whole(change=lambda machine: {"run": "71"})[0], 1)   # x64 shows the answer of the ARM64 run
        code, said, _ = self.whole(push_fails=True)
        self.assertEqual(code, 3)
        self.assertIn("PUSH-RANGE refused", said)
        self.assertEqual((self.standing(), self.records()), ([], []))

    def test_a_branch_of_another_call_is_never_deleted(self):
        def taken(refs):
            git("push", "-q", str(self.github), f"{self.base}:{refs[0]}")   # somebody else has the name already
        code, said, _ = self.whole(before=taken)
        self.assertEqual(code, 3)
        self.assertEqual(self.standing(), [self.refs[0].removeprefix("refs/heads/")])   # theirs stands, and none of ours came
        self.assertIn("left alone", said)
        made = [self.made(), self.focus.one_commit(["Core:Ab_"], True, "n")]
        self.assertNotEqual(*made)   # the mark is in the commit

    def test_a_branch_moved_by_another_hand_stands(self):
        def moved():
            git("push", "-q", "-f", str(self.github), f"{self.base}:{self.refs[0]}")
        self.whole(hold=moved)
        self.assertEqual(self.standing(), [self.refs[0].removeprefix("refs/heads/")])

    def test_the_next_call_cleans_up_after_a_killed_one(self):
        script = Path(self.folder.name) / "killed.py"
        script.write_text("import importlib.util, os, sys\n"
                          f"spec = importlib.util.spec_from_file_location('focus', {str(self.primary / 'tools/focus.py')!r})\n"
                          "focus = importlib.util.module_from_spec(spec); spec.loader.exec_module(focus)\n"
                          "focus.POLL_S = 0\n"
                          "focus.look = lambda *words: os._exit(9)\n"   # as a hard kill: nothing of the call runs any more
                          "focus.main(['send', 'Core:Ab_'])\n", encoding="utf-8")
        self.assertEqual(subprocess.run([sys.executable, str(script)], capture_output=True).returncode, 9)
        left = self.standing()
        self.assertEqual((len(left), len(self.records())), (2, 1))
        git("push", "-q", str(self.github), f"{self.base}:refs/heads/rehearsal/focus-x64-20270101T000000-{'0' * 16}")   # of another computer: no record here

        def alive():   # a call that runs at this moment keeps its branches, whoever tidies
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertTrue(self.focus.tidy("some/thing"))
            self.assertEqual(len(self.standing()), 3)
        code, said, _ = self.whole(hold=alive)
        self.assertEqual(code, 0, said)
        self.assertIn("a call was killed", said)
        self.assertEqual((self.standing(), self.records()), ([f"rehearsal/focus-x64-20270101T000000-{'0' * 16}"], []))
        with contextlib.redirect_stdout(io.StringIO()) as said:
            self.assertEqual(self.focus.main(["tidy"]), 0)
        self.assertIn("of another computer: rehearsal/focus-x64-20270101", said.getvalue())
        self.assertEqual(len(self.standing()), 1)

    def test_a_record_that_names_another_branch_deletes_nothing(self):
        git("push", "-q", str(self.github), f"{self.base}:refs/heads/theirs")
        (self.primary / ".tmp-cfd/focus-open").mkdir(parents=True)
        mark, other = "20270101T000000-" + "a" * 16, "20270101T000000-" + "b" * 16
        ours = self.focus.one_commit(["Core:Ab_"], True, mark)
        rows = ((mark, "theirs", ours), (mark, "rehearsal/focus-x64-" + other, ours), (other, "rehearsal/focus-x64-" + other, ours), (mark, "rehearsal/focus-x64-" + mark, self.base))
        for name, branch, commit in rows:   # a foreign name, the name of another call, another call's commit, a commit that is no call's
            git("push", "-q", "-f", str(self.github), f"{commit}:refs/heads/{branch}")
            record, asked, real = self.primary / f".tmp-cfd/focus-open/{name}.json", [], self.focus.tell
            record.write_text(json.dumps({"branches": [branch], "commit": commit}))

            def stand_in(*words, **options):
                asked.extend([words] if words[0] == "gh" or {"push", "ls-remote"} & set(words) else [])
                return "{}" if words[0] == "gh" else real(*words, **options)
            with mock.patch.object(self.focus, "tell", stand_in), contextlib.redirect_stdout(io.StringIO()) as said:
                self.assertFalse(self.focus.tidy("some/thing"))
            self.assertEqual(asked, [], branch)   # nothing is asked of GitHub
            self.assertIn(branch, said.getvalue())
            self.assertIn(branch, self.standing())
            record.unlink()

    def test_a_pruned_commit_does_not_keep_its_branch(self):
        elsewhere = Path(self.folder.name).resolve() / "elsewhere"   # a commit that this repository does not hold
        git("clone", "-q", str(self.github), str(elsewhere))
        gone = git("-C", str(elsewhere), "-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit-tree", self.base + "^{tree}", "-p", self.base, "-m", "x")
        mark = "20270101T000000-" + "a" * 16
        names = [f"rehearsal/focus-{machine}-{mark}" for machine in ("x64", "arm64")]
        git("-C", str(elsewhere), "push", "-q", "origin", f"{gone}:refs/heads/{names[0]}", f"{self.base}:refs/heads/{names[1]}")
        self.assertNotEqual(subprocess.run(["git", "cat-file", "-e", gone], capture_output=True).returncode, 0)
        (self.primary / ".tmp-cfd/focus-open").mkdir(parents=True)
        (self.primary / f".tmp-cfd/focus-open/{mark}.json").write_text(json.dumps({"branches": names, "commit": gone}))
        real = self.focus.tell
        with mock.patch.object(self.focus, "tell", lambda *words, **options: '{"workflow_runs": []}' if words[0] == "gh" else real(*words, **options)), \
                contextlib.redirect_stdout(io.StringIO()) as said:
            self.assertTrue(self.focus.tidy("some/thing"), said.getvalue())
        self.assertEqual(self.standing(), [names[1]])   # the one at another commit is not ours
        self.assertEqual(self.records(), [])

    def test_the_tool_that_is_published_is_a_committed_one(self):
        for name in (focus.TOOL, focus.WORKFLOW):
            at = self.primary / name
            text = at.read_bytes()
            at.write_bytes(text + b"# open\n")
            with contextlib.redirect_stdout(io.StringIO()), self.assertRaises(self.focus.Refused) as caught:
                self.focus.one_commit(["Core:Ab_"], True, "m")
            self.assertIn(name, str(caught.exception))
            at.write_bytes(text)
        os.chdir(self.primary)
        git("rm", "-q", "--cached", focus.TOOL)
        git("commit", "-q", "-m", "without it")
        os.chdir(self.author)
        self.refused(focus.TOOL)   # a copy that was only laid there

    def test_linux_says_what_it_shows_less(self):
        with contextlib.redirect_stdout(io.StringIO()) as said:
            self.assertEqual(self.focus.main(["send", "--dry", "--on", "linux", "build"]), 0)
        self.assertIn("Core 42 of 1,297 checks, Analysis 121 of 916", said.getvalue())

    def test_each_use_of_the_release_is_logged(self):
        reader = load(self.primary / "tools/check-push-range.py", "reader_of_the_primary")
        tip = self.commit({"tools/azure/machine.py": "x"}, "all in one")
        line = [f"refs/heads/track {tip} refs/heads/track {'0' * 40}"]
        log = self.primary / ".git/cfd-may-leave.log"
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(reader.hook(self.author, str(self.github), line), 1)
            self.assertFalse(log.exists())
            (self.primary / ".git/cfd-may-leave").write_text("refs/heads/track\n")
            self.assertEqual(reader.hook(self.author, str(self.github), line), 0)
            self.assertEqual([row.split("\t")[1:] for row in log.read_text().splitlines()], [["refs/heads/track", tip]])
            log.unlink()
            log.mkdir()   # no trace, no release
            with self.assertRaises(reader.NotChecked):
                reader.hook(self.author, str(self.github), line)


if __name__ == "__main__":
    unittest.main()
