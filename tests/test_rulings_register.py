"""The ruling register in volumes (FR-291, docs/design/rulings-register-rotation.md section 11).

Every tree here is planted in a scratch folder. The real register is never read for a result and never written.
"""
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = ROOT / "docs" / "ai-forward-pack" / "scripts"


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


rulings = load("coord_rulings_under_test", SCRIPTS / "coord_rulings.py")


def run(*args, cwd=None, env=None):
    done = subprocess.run([str(a) for a in args], cwd=cwd, env=env, capture_output=True, text=True,
                          encoding="utf-8", errors="replace")
    return done.returncode, done.stdout + done.stderr


def git(repo, *args):
    code, out = run("git", "-c", "user.email=t@example.invalid", "-c", "user.name=t", "-c", "commit.gpgsign=false",
                    "-c", "core.autocrlf=false", *args, cwd=repo)
    assert code == 0, out
    return out


class Scratch(unittest.TestCase):
    def setUp(self):
        holder = tempfile.TemporaryDirectory(prefix="rulings-", ignore_cleanup_errors=True)
        self.addCleanup(holder.cleanup)
        self.root = Path(holder.name)


class ReadersClosed(Scratch):
    """RULINGS-READERS-CLOSED: each reader fails on a missing volume and names it."""

    def plant(self, removed):
        rulings.fixture(self.root, rulings.fixture_volume(1, 1, 2), rulings.fixture_volume(2, 3))
        (self.root / "docs" / "adr").mkdir(parents=True)
        design = self.root / "docs" / "design" / "process-honesty-ci-cadence.md"
        design.parent.mkdir(parents=True)
        design.write_text("process-honesty-cadence:begin\nruling: 3\nprocess-honesty-cadence:end\n", encoding="utf-8")
        (self.root / rulings.volume_rel(removed)).unlink()

    def assert_refuses(self, *command):
        for removed in (1, 2):
            with self.subTest(removed=removed):
                self.setUp()
                self.plant(removed)
                code, out = run(sys.executable, *command, cwd=self.root)
                self.assertNotEqual(0, code, out)
                self.assertIn("RULINGS-VOLUME-MISSING", out)
                self.assertIn(rulings.volume_rel(removed), out)

    def test_citation_verifier(self):
        self.assert_refuses(SCRIPTS / "verify-ruling-citations.py", "--root", ".")

    def test_status_gate(self):
        self.assert_refuses(ROOT / "tools" / "check-adr-status.py", ".")

    def test_process_honesty(self):
        self.assert_refuses(ROOT / "tools" / "check-process-honesty-cadence.py", "--root", ".")

    def test_reader_sharing(self):
        self.assert_refuses(ROOT / "tools" / "check-reader-sharing.py", "--root", ".")


class NextNumber(Scratch):
    """RULINGS-NEXT: `decide rule` counts over all volumes and writes to the open one."""

    def setUp(self):
        super().setUp()
        git(self.root, "init", "-q", "-b", "main")
        (self.root / "docs" / "notes").mkdir(parents=True)
        self.env = dict(os.environ, AGENT_SESSION="owner-1", PYTHONIOENCODING="utf-8")
        self.env.pop("COORD_ROOT", None)

    def decide(self, *args, session="owner-1"):
        return run(sys.executable, SCRIPTS / "coord-decide.py", *args, cwd=self.root,
                   env=dict(self.env, AGENT_SESSION=session))

    def request(self):
        code, out = self.decide("request", "--to", "owner-1", "--options", "a or b", "--evidence", "e",
                                "--recommendation", "a", "--reversibility", "r", "--blast-radius", "b",
                                "--deadline", "3600", "--fallback", "a", "which one?", session="asker-1")
        self.assertEqual(0, code, out)
        return json.loads([line for line in out.splitlines() if line.startswith("{")][-1])["id"]

    def rule(self, request=None, number="next", *extra):
        code, out = self.decide(*extra, "rule", number, "--title", "t", "--text", "the text",
                                "--request", request or self.request())
        records = [line for line in out.splitlines() if line.startswith('{"')]
        return code, out, json.loads(records[-1]) if records else {}

    def split(self, *first, second=(3,)):
        rulings.fixture(self.root, rulings.fixture_volume(1, *first), rulings.fixture_volume(2, *second))

    def text(self, number):
        return (self.root / rulings.volume_rel(number)).read_text(encoding="utf-8")

    def test_next_number_is_over_all_volumes_and_goes_to_the_open_one(self):
        self.split(1, 2)
        before = self.text(1)
        code, out, record = self.rule()
        self.assertEqual(0, code, out)
        self.assertEqual(4, record["ruling"])
        self.assertIn("### Ruling 4 ", self.text(2))
        self.assertEqual(before, self.text(1))
        self.assertTrue(record["register"].endswith("rulings-2.md"), record["register"])

    def test_a_full_open_volume_is_closed_and_the_next_one_opened(self):
        big = rulings.fixture_volume(1, 1, 2).replace("text of 2", "x" * 1048576)
        rulings.fixture(self.root, big)
        code, out, record = self.rule()
        self.assertEqual(0, code, out)
        self.assertEqual(3, record["ruling"])
        self.assertIn("### Ruling 3 ", self.text(2))
        self.assertIn("id: rulings-2\n", self.text(2))
        self.assertIn("review-suggested: []\n", self.text(2))
        self.assertEqual([(1, 1, 2, "closed"), (2, 3, None, "open")], [
            (r.volume, r.first, r.last, r.state)
            for r in rulings.parse_page((self.root / rulings.PAGE_REL).read_text(encoding="utf-8"))])
        self.assertIn("{ to: rulings-2, rel: relates-to }", (self.root / rulings.PAGE_REL).read_text(encoding="utf-8"))
        self.assertEqual([1, 2, 3], [r.number for r in rulings.rulings(self.root)])
        self.assertEqual({rulings.volume_rel(1), rulings.volume_rel(2), rulings.PAGE_REL.as_posix()},
                         set(record["commit"]) - {".agents/requests.jsonl"})

    def test_without_a_page_a_large_register_is_not_rotated(self):
        big = rulings.fixture_volume(1, 1).replace("id: rulings-1", "id: rulings").replace("text of 1", "x" * 1048576)
        (self.root / rulings.REGISTER_REL).write_text(big, encoding="utf-8", newline="\n")
        code, out, record = self.rule()
        self.assertEqual(0, code, out)
        self.assertIn("### Ruling 2 ", self.text(1))
        self.assertFalse((self.root / rulings.volume_rel(2)).exists())
        self.assertNotIn("commit", record)

    def test_after_999_comes_1000_once(self):
        register = self.root / rulings.REGISTER_REL
        register.write_text("### Ruling 999 — t\n", encoding="utf-8", newline="\n")
        got = [self.rule()[2].get("ruling") for _ in range(2)]
        self.assertEqual([1000, 1001], got)

    def test_a_cited_number_above_the_register_refuses(self):
        # The newest volume and its row are both gone; the page is consistent and one text cites Ruling 3.
        rulings.fixture(self.root, rulings.fixture_volume(1, 1, 2))
        (self.root / "docs" / "plan.md").write_text("As Ruling 3 says.\n", encoding="utf-8")
        before = self.text(1)
        code, out, record = self.rule()
        self.assertEqual(4, code, out)
        self.assertIn("COORD-RULING-NOT-CHECKED", out)
        self.assertEqual({}, record)
        self.assertEqual(before, self.text(1))

    def test_a_broken_register_refuses_and_writes_nothing(self):
        self.split(1, 2)
        (self.root / rulings.volume_rel(1)).unlink()
        before = self.text(2)
        code, out, record = self.rule()
        self.assertEqual(4, code, out)
        self.assertIn("COORD-RULING-NOT-CHECKED", out)
        self.assertIn("RULINGS-VOLUME-MISSING", out)
        self.assertEqual(before, self.text(2))
        code, out = self.decide("list")
        self.assertIn("NOT CHECKED", out)
        self.assertIn("RULINGS-VOLUME-MISSING", out)

    def test_register_argument_naming_a_volume_is_refused(self):
        self.split(1, 2)
        request = self.request()
        for number in (1, 2):
            code, out, _ = self.rule(request, "next", "--register", rulings.volume_rel(number))
            self.assertEqual(2, code, out)
            self.assertIn("COORD-RULING-REGISTER", out)


if __name__ == "__main__":
    unittest.main()
