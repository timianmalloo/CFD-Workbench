"""The ruling register in volumes (FR-291, docs/design/rulings-register-rotation.md section 11).

Every tree here is planted in a scratch folder. The real register is never read for a result and never written.
"""
import importlib.util
import json
import os
import re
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
        self.prepare()

    def prepare(self):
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

    def test_a_number_of_a_closed_volume_is_defined(self):
        self.split(1, 2)
        code, out, _ = self.rule(number="1")
        self.assertEqual(2, code, out)
        self.assertIn("COORD-RULING-DEFINED", out)

    def test_an_empty_newest_volume_gives_no_number(self):
        rulings.fixture(self.root, rulings.fixture_volume(1, 1, 2), rulings.fixture_volume(2))
        code, out, record = self.rule()
        self.assertEqual(4, code, out)
        self.assertIn("RULINGS-VOLUME-EMPTY", out)
        self.assertEqual({}, record)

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


class OneWriter(Scratch):
    """One exclusive lock from the reading to the publication; no release by age."""

    decide, request = NextNumber.decide, NextNumber.request
    rule, split, text = NextNumber.rule, NextNumber.split, NextNumber.text

    def setUp(self):
        Scratch.setUp(self)
        NextNumber.prepare(self)

    def test_a_held_lock_refuses_by_name_and_writes_nothing(self):
        self.split(1, 2)
        request = self.request()
        lock = self.root / ".git" / "rulings-register.lock"
        lock.write_text("session other-writer pid 1\n", encoding="utf-8")
        os.utime(lock, (0, 0))
        before = self.text(2)
        code, out, record = self.rule(request)
        self.assertEqual(4, code, out)
        self.assertIn("COORD-RULING-LOCKED", out)
        self.assertIn("other-writer", out)
        self.assertEqual(before, self.text(2))
        self.assertTrue(lock.is_file())
        with self.assertRaises(rulings.RegisterError):
            rulings.rejoin(self.root)
        lock.unlink()
        code, out, record = self.rule(request)
        self.assertEqual(0, code, out)
        self.assertFalse(lock.exists())

    def test_a_committed_ruling_rewritten_gives_no_number(self):
        self.split(1, 2)
        git(self.root, "add", "-A")
        git(self.root, "commit", "-qm", "register")
        second = self.root / rulings.volume_rel(2)
        second.write_bytes(second.read_bytes().replace(b"text of 3", b"text of E"))
        before = self.text(2)
        code, out, _ = self.rule()
        self.assertEqual(4, code, out)
        self.assertIn("RULINGS-CHANGED", out)
        self.assertEqual(before, self.text(2))

    def test_list_of_a_volume_validates_first(self):
        self.split(1, 2)
        (self.root / rulings.volume_rel(1)).unlink()
        code, out = self.decide("--register", rulings.volume_rel(2), "list")
        self.assertIn("RULINGS-VOLUME-MISSING", out)
        self.assertNotIn("ruling(s) in", out)


class OnePlace(Scratch):
    """A ruling is written in the primary checkout on main, and nowhere else: each checkout has its own register."""

    decide, request, rule = NextNumber.decide, NextNumber.request, NextNumber.rule

    def setUp(self):
        super().setUp()
        self.primary = self.root / "primary"
        self.primary.mkdir()
        git(self.primary, "init", "-q", "-b", "main")
        register = self.primary / rulings.REGISTER_REL
        register.parent.mkdir(parents=True)
        register.write_text("### Ruling 1 — one\n\ntext\n", encoding="utf-8", newline="\n")
        git(self.primary, "add", "-A")
        git(self.primary, "commit", "-qm", "register")
        self.env = dict(os.environ, AGENT_SESSION="owner-1", PYTHONIOENCODING="utf-8")
        self.env.pop("COORD_ROOT", None)
        self.trees = [self.root / "one", self.root / "two"]
        for tree in self.trees:
            git(self.primary, "worktree", "add", "-q", "-b", "track/" + tree.name, str(tree))

    def rule_in(self, place, request):
        self.root, holder = place, self.root
        try:
            return self.rule(request)
        finally:
            self.root = holder

    def test_only_the_primary_on_main_writes(self):
        register = rulings.REGISTER_REL
        before = (self.primary / register).read_bytes()
        holder, self.root = self.root, self.primary
        requests = [self.request(), self.request()]
        self.root = holder
        for tree, request in zip(self.trees, requests):
            code, out, record = self.rule_in(tree, request)
            self.assertEqual(2, code, out)
            self.assertIn("COORD-RULING-PLACE", out)
            self.assertEqual(before, (tree / register).read_bytes())
        git(self.primary, "checkout", "-q", "-b", "side")
        code, out, _ = self.rule_in(self.primary, requests[0])
        self.assertEqual(2, code, out)
        self.assertIn("COORD-RULING-PLACE", out)
        git(self.primary, "checkout", "-q", "main")
        for request, number in zip(requests, (2, 3)):
            code, out, record = self.rule_in(self.primary, request)
            self.assertEqual(0, code, out)
            self.assertEqual(number, record["ruling"])


class Unterminated(NextNumber.__base__):
    """An append keeps the bytes before it."""

    decide, request, rule, prepare = NextNumber.decide, NextNumber.request, NextNumber.rule, NextNumber.prepare

    def setUp(self):
        super().setUp()
        self.prepare()

    def test_an_append_adds_nothing_to_the_ruling_before_it(self):
        register = self.root / rulings.REGISTER_REL
        register.write_bytes(b"### Ruling 1 - one\n\nno newline at the end")
        git(self.root, "add", "-A")
        git(self.root, "commit", "-qm", "register")
        before = register.read_bytes()
        code, out, _ = self.rule()
        self.assertEqual(0, code, out)
        self.assertTrue(register.read_bytes().startswith(before + b"\n### Ruling 2 "), register.read_bytes()[:200])
        self.assertEqual([], rulings.check_recorded(self.root))


class InlineFlag(Scratch):
    """A review flag moves no line of a document that keeps `review-suggested` on one line, so none of the register."""

    def heading_lines(self, register):
        text = register.read_text(encoding="utf-8")
        return {int(m.group(1)): text.count("\n", 0, m.start()) + 1
                for m in re.finditer(r"^### Ruling (\d+) ", text, re.M)}

    def graph(self, *args):
        code, out = run(sys.executable, SCRIPTS / "docs-graph.py", "--root", "docs", *args, cwd=self.root)
        self.assertEqual(0, code, out)

    def test_flag_and_clear_move_no_heading_of_the_register(self):
        # A copy of the real register, with the two frontmatter lines that the rotation puts in place of `links`.
        register = self.root / rulings.REGISTER_REL
        register.parent.mkdir(parents=True)
        data = (ROOT / rulings.REGISTER_REL).read_bytes()
        block = b"links:\n  - { to: coordination-application-build, rel: relates-to }\n"
        inline = b"links: [{ to: coordination-application-build, rel: relates-to }]\nreview-suggested: []\n"
        start = self.heading_lines(ROOT / rulings.REGISTER_REL)
        if block in data:  # before the rotation; afterwards the register holds the two lines itself
            data = data.replace(block, inline, 1)
        self.assertIn(inline, data)
        register.write_bytes(data)
        self.assertEqual(start, self.heading_lines(register))
        for name in ("coordination-application-build", "another-change"):
            (self.root / "docs" / (name + ".md")).write_text(
                "---\nid: {}\ntitle: t\ntype: doc\nstatus: accepted\nsummary: s\n---\n".format(name), encoding="utf-8", newline="\n")
        reason = 'two words, a comma, "quotes" and {braces}'
        self.graph("flag", "--changed", "coordination-application-build", "--reason", reason)
        self.assertIn("review-suggested: [{ by: coordination-application-build,", register.read_text(encoding="utf-8"))
        self.assertEqual(start, self.heading_lines(register))
        # A second flag joins the first on the same line, and each is cleared by itself.
        register.write_bytes(register.read_bytes().replace(
            b"relates-to }]", b"relates-to }, { to: another-change, rel: relates-to }]", 1))
        self.graph("flag", "--changed", "another-change", "--reason", "second")
        self.assertEqual(start, self.heading_lines(register))
        self.graph("clear-flag", "--id", "rulings", "--by", "coordination-application-build")
        self.assertIn("review-suggested: [{ by: another-change,", register.read_text(encoding="utf-8"))
        self.assertEqual(start, self.heading_lines(register))
        self.graph("clear-flag", "--id", "rulings", "--by", "another-change")
        self.assertIn("review-suggested: []\n", register.read_text(encoding="utf-8"))
        self.assertEqual(start, self.heading_lines(register))


class DrillAndSelfRead(Scratch):
    """The resume drill reports the newest ruling over all volumes, and never the older one of a broken register."""

    def latest(self):
        drill = load("resume_drill_under_test", ROOT / "tools" / "coord-owner" / "resume_drill.py")
        return drill.latest_ruling(str(self.root))

    def test_newest_ruling_over_all_volumes_and_invalid_when_one_is_missing(self):
        rulings.fixture(self.root, rulings.fixture_volume(1, 1, 2), rulings.fixture_volume(2, 3))
        self.assertEqual({"state": "ok", "number": 3, "title": "title 3"}, self.latest())
        for removed in (2, 1):
            (self.root / rulings.volume_rel(removed)).unlink()
            state = self.latest()
            self.assertEqual("invalid", state["state"], state)
            self.assertEqual("RULINGS-VOLUME-MISSING", state["code"], state)
            self.assertNotIn("number", state)

    def test_show_names_the_file_and_line(self):
        rulings.fixture(self.root, rulings.fixture_volume(1, 1, 2), rulings.fixture_volume(2, 3))
        code, out = run(sys.executable, SCRIPTS / "coord_rulings.py", "--root", self.root, "show", "3")
        self.assertEqual(0, code, out)
        self.assertIn("docs/notes/rulings-2.md:8", out)
        self.assertIn("text of 3", out)


class Rejoin(Scratch):
    """RULINGS-REJOIN: split, three rulings, line citations into volume 2, rejoin; the bytes are those of a register
    that was never split and each citation shows the same text."""

    BEFORE = ("---\nid: rulings\ntitle: \"Rulings\"\nsummary: >-\n  The ruling register.\n  A second line of it.\n"
              "---\n\n# Rulings\n")

    def setUp(self):
        super().setUp()
        self.decide = load("coord_decide_under_test", SCRIPTS / "coord-decide.py")
        self.register = self.root / rulings.REGISTER_REL
        self.register.parent.mkdir(parents=True)

    def commit(self, message):
        git(self.root, "add", "-A")
        git(self.root, "commit", "-qm", message)

    def split(self, filler="x" * 1048576):
        """A register, the rotation of commit 5 as design section 9 describes it, and three rulings."""
        git(self.root, "init", "-q", "-b", "main")
        start = self.BEFORE + "\n### Ruling 1 — one\n\n" + filler + "\n"
        self.register.write_bytes(start.encode("utf-8"))
        unsplit = self.root / "unsplit.md"
        unsplit.write_bytes(start.encode("utf-8"))
        self.commit("register")
        self.register.write_bytes(start.replace("id: rulings\n", "id: rulings-1\n").replace(
            "  A second line of it.\n", "review-suggested: []\n").encode("utf-8"))
        rulings.write_page(self.root, [rulings.Row(1, rulings.volume_rel(1), 1, None, "open", None, "")])
        self.commit("rotate")
        self.decide.open_next_volume(self.root, 2, "two", "text of two", "req-2", "owner", 0)
        second = self.root / rulings.volume_rel(2)
        self.decide.append_ruling(second, 3, "three", "text of three", "req-3", "owner", 0)
        self.decide.append_ruling(second, 4, "four", "text of four\nand its next line", "req-4", "owner", 0)
        for number, title, body in ((2, "two", "text of two"), (3, "three", "text of three"),
                                    (4, "four", "text of four\nand its next line")):
            self.decide.append_ruling(unsplit, number, title, body, "req-{}".format(number), "owner", 0)
        self.expected = unsplit.read_bytes()
        unsplit.unlink()
        lines = second.read_text(encoding="utf-8").split("\n")
        three, four = lines.index("text of three") + 1, lines.index("text of four") + 1
        self.cited = [(three, three), (four, four + 1), (three, three), (four, four)]
        self.plan = self.root / "docs" / "plan.md"
        self.plan.write_text("See docs/notes/rulings-2.md:{0}, rulings-2.md:{1}-{2} and [it](notes/rulings-2.md:{0}, {1}).\n"
                             "Volume 1 is at rulings.md:11; rulings-2.md:999 never resolved and is left.\n".format(
                                 three, four, four + 1), encoding="utf-8", newline="\n")
        self.commit("three rulings")

    def test_rejoin_gives_the_unsplit_bytes_and_the_citations_show_the_same_text(self):
        self.split()
        old = (self.root / rulings.volume_rel(2)).read_text(encoding="utf-8").split("\n")
        code, out = run(sys.executable, SCRIPTS / "coord_rulings.py", "--root", self.root, "rejoin")
        self.assertEqual(0, code, out)
        self.assertEqual(self.expected, self.register.read_bytes())
        self.assertFalse((self.root / rulings.volume_rel(2)).exists())
        self.assertFalse((self.root / rulings.PAGE_REL).exists())
        self.assertIn("citations found 5, moved 4, left 1", out)
        plan = self.plan.read_text(encoding="utf-8")
        self.assertIn("rulings.md:11;", plan)
        self.assertIn("rulings-2.md:999 never", plan)
        new = self.register.read_text(encoding="utf-8").split("\n")
        found = rulings.re.findall(r"rulings\.md:(\d+(?:-\d+)?(?:, \d+)*)", plan.split("\n")[0])
        places = [item.split("-") for match in found for item in match.split(", ")]
        self.assertEqual([old[a - 1:b] for a, b in self.cited], [new[int(p[0]) - 1:int(p[-1])] for p in places])
        code, out = run(sys.executable, SCRIPTS / "verify-ruling-citations.py", "--root", self.root)
        self.assertEqual(0, code, out)
        self.commit("rejoin")
        git(self.root, "revert", "--no-edit", "HEAD")
        self.assertEqual([1, 2, 3, 4], [r.number for r in rulings.rulings(self.root)])
        self.assertTrue((self.root / rulings.volume_rel(2)).is_file())

    def assert_refused_and_nothing_written(self, code):
        with self.assertRaises(rulings.RegisterError) as caught:
            rulings.rejoin(self.root)
        self.assertEqual(code, caught.exception.code, caught.exception)
        self.assertEqual("", git(self.root, "status", "--porcelain").strip())

    def test_a_constant_off_by_one_stops_with_nothing_written(self):
        self.split()
        real = rulings.moved_by
        rulings.moved_by = lambda *args: real(*args) + 1
        try:
            self.assert_refused_and_nothing_written("RULINGS-REJOIN")
        finally:
            rulings.moved_by = real

    def assert_stays_unresolved(self, name, content):
        self.split()
        (self.root / "docs" / name).write_bytes(content)
        self.commit("a reference")
        self.assert_refused_and_nothing_written("RULINGS-REJOIN")

    def test_rejoin_refuses_a_live_citation_that_cannot_move(self):
        self.assert_stays_unresolved("live.md", b"The frontmatter is at rulings-2.md:2.\n")

    def test_rejoin_refuses_a_link_to_a_file_it_removes(self):
        self.assert_stays_unresolved("link.md", b"See [volume 2](notes/rulings-2.md).\n")

    def test_rejoin_refuses_a_ruling_that_cites_its_own_volume(self):
        self.split()
        second = self.root / rulings.volume_rel(2)
        second.write_bytes(second.read_bytes().replace(b"its next line", b"its next line, see rulings-2.md:2"))
        self.commit("a ruling of volume 2 that cites volume 2")
        self.assert_refused_and_nothing_written("RULINGS-REJOIN")

    def test_rejoin_refuses_a_reference_in_a_script(self):
        (self.root / "tools").mkdir()
        self.split()
        (self.root / "tools" / "reader.py").write_bytes(b"# the rule is at docs/notes/rulings-2.md:2\n")
        self.commit("a script that cites a line")
        self.assert_refused_and_nothing_written("RULINGS-REJOIN")

    def test_rejoin_leaves_out_the_named_records(self):
        self.split()
        (self.root / "docs" / "audit").mkdir()
        record = self.root / "docs" / "audit" / "log.jsonl"
        record.write_bytes(b"said rulings-2.md:2\n")
        self.commit("a record")
        rulings.rejoin(self.root)
        self.assertEqual(b"said rulings-2.md:2\n", record.read_bytes())

    def test_rejoin_refuses_a_view_that_the_renderer_did_not_write(self):
        self.assert_stays_unresolved("notes/rulings-2.html", b"<html>made by hand</html>\n")

    def test_a_join_that_loses_a_byte_writes_nothing(self):
        self.split()
        real = rulings._join

        def lossy(*args):
            joined, offsets = real(*args)
            return joined.replace(b"text of two", b"text of twp"), offsets

        rulings._join = lossy
        try:
            self.assert_refused_and_nothing_written("RULINGS-REJOIN")
        finally:
            rulings._join = real

    def test_rejoin_refuses_at_nine_tenths_of_the_limit(self):
        self.split("x" * 3775000)
        self.assert_refused_and_nothing_written("RULINGS-REJOIN-LIMIT")


def files_naming_the_register(root):
    """The scripts and tests that name the path of the register."""
    found = set()
    for top in ("tools", "docs/ai-forward-pack/scripts", "tests"):
        for file in (Path(root) / top).rglob("*"):
            if file.suffix in (".py", ".sh", ".ps1") and file.is_file():
                if re.search(r"rulings\.md|\brulings-", file.read_text(encoding="utf-8", errors="replace")):
                    found.add(file.relative_to(root).as_posix())
    return found


# Each reader of the register goes through coord_rulings and has its own missing-volume check above (the ring: in
# readiness-ring.sh --self-test). Every other file that names the path needs a reason here.
READERS = {
    "docs/ai-forward-pack/scripts/coord-decide.py", "docs/ai-forward-pack/scripts/verify-ruling-citations.py",
    "tools/check-adr-status.py", "tools/check-process-honesty-cadence.py", "tools/check-reader-sharing.py",
    "tools/readiness-ring.sh", "tools/coord-owner/resume_drill.py",
}
NOT_READERS = {
    "docs/ai-forward-pack/scripts/coord_rulings.py": "the one definition",
    "docs/ai-forward-pack/scripts/docs-graph.py": "a comment on a limit; each volume is an ordinary source",
    "tools/check-docs.py": "the graph headroom walk; each volume is an ordinary source",
    "tools/check-push-range.py": "names the files that may be large; reads no ruling",
    "tests/test_fr051_coord_resume.py": "writes a fixture register",
    "tests/test_wave3_repo_gates.py": "writes a fixture register",
    "tests/test_rulings_register.py": "these checks; the flag check copies the register and reads it for no result",
}


class ReaderList(Scratch):
    def test_no_script_names_the_register_without_being_listed(self):
        self.assertEqual(set(), files_naming_the_register(ROOT) - READERS - set(NOT_READERS))
        for reader in sorted(READERS):  # a listed reader that stopped using the function reads volume 1 alone
            self.assertIn("coord_rulings", (ROOT / reader).read_text(encoding="utf-8"), reader)

    def test_a_new_reader_of_volume_one_is_found(self):
        planted = self.root / "tools" / "new_reader.py"
        planted.parent.mkdir(parents=True)
        planted.write_text('open("docs/notes/rulings.md")\n', encoding="utf-8")
        self.assertEqual({"tools/new_reader.py"}, files_naming_the_register(self.root) - READERS - set(NOT_READERS))


if __name__ == "__main__":
    unittest.main()
