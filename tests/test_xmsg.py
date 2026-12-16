"""tools/xmsg.py: posting, unread and marking, union merge of two appends, unique ids, a torn last line, secrets."""
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import xmsg  # noqa: E402


class XmsgTests(unittest.TestCase):
    def setUp(self):
        self.dir = Path(tempfile.mkdtemp(prefix="xmsg-test-"))
        self.addCleanup(shutil.rmtree, self.dir, ignore_errors=True)
        self.reg = self.dir / "xmsg.jsonl"

    def test_post_unread_and_mark(self):
        xmsg.post(self.reg, "arm64", "x64-gpu", "handoff", "one")
        xmsg.post(self.reg, "x64-gpu", "arm64", "ready", "two", "gpu/x")
        xmsg.post(self.reg, "arm64", "both", "note", "three")
        self.assertEqual([r["text"] for r in xmsg.unread(self.reg, "x64-gpu")], ["one", "three"])
        self.assertEqual([r["text"] for r in xmsg.unread(self.reg, "arm64")], ["two"])
        xmsg.mark(self.reg, "x64-gpu", xmsg.unread(self.reg, "x64-gpu"))
        self.assertEqual(xmsg.unread(self.reg, "x64-gpu"), [])
        self.assertEqual(len(xmsg.unread(self.reg, "arm64")), 1, "the other machine's marks must not hide its mail")
        self.assertEqual(xmsg.check(self.reg), 0)

    def test_ids_unique_when_posted_in_one_second(self):
        ids = {xmsg.post(self.reg, m, "both", "note", "x")["id"] for m in xmsg.MACHINES for _ in range(50)}
        self.assertEqual(len(ids), 100)

    def test_two_branches_union_merge(self):
        xmsg.post(self.reg, "arm64", "both", "note", "base")
        base = self.reg.read_text(encoding="utf-8")
        ours, theirs = self.dir / "ours", self.dir / "theirs"
        ours.write_text(base, encoding="utf-8", newline="\n")
        theirs.write_text(base, encoding="utf-8", newline="\n")
        xmsg.post(ours, "arm64", "x64-gpu", "ruling", "from arm64")
        xmsg.post(theirs, "x64-gpu", "arm64", "ready", "from x64")
        merged = self.dir / "base"
        merged.write_text(base, encoding="utf-8", newline="\n")
        result = subprocess.run(["git", "merge-file", "--union", str(ours), str(merged), str(theirs)],
                                capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        rows, problems = xmsg.parse(ours)
        self.assertEqual(problems, [])
        self.assertEqual(sorted(r["text"] for r in rows), ["base", "from arm64", "from x64"])
        self.assertEqual(xmsg.check(ours), 0)

    def test_torn_last_line_is_read_safely_and_next_post_repairs_it(self):
        xmsg.post(self.reg, "arm64", "x64-gpu", "note", "kept")
        with self.reg.open("a", encoding="utf-8", newline="\n") as handle:
            handle.write('{"id": "20261216T000000Z-arm64-dead')
        self.assertEqual([r["text"] for r in xmsg.unread(self.reg, "x64-gpu")], ["kept"])
        self.assertEqual(xmsg.check(self.reg), 1, "a torn line is reported by check")
        xmsg.post(self.reg, "arm64", "x64-gpu", "note", "after")
        self.assertEqual([r["text"] for r in xmsg.unread(self.reg, "x64-gpu")], ["kept", "after"])

    def test_refuses_secret_text(self):
        for text in ("ghp_" + "a" * 30, "token=abcdefgh12345", "-----BEGIN RSA PRIVATE KEY-----"):
            with self.assertRaises(SystemExit):
                xmsg.post(self.reg, "arm64", "both", "note", text)
        self.assertFalse(self.reg.exists())

    def test_check_flags_duplicates_unknown_kind_and_orphan_read(self):
        row = '{"id":"a","at":"t","from":"arm64","to":"both","kind":"bogus","text":"x"}\n'
        self.reg.write_text(row + row + '{"read":"zzz","by":"arm64","at":"t"}\n', encoding="utf-8", newline="\n")
        self.assertEqual(xmsg.check(self.reg), 1)

    def test_cli_runs_as_a_plain_command(self):
        cmd = [sys.executable, str(ROOT / "tools" / "xmsg.py"), "--register", str(self.reg)]
        out = subprocess.run(cmd + ["post", "--from", "arm64", "--to", "x64-gpu", "--kind", "note", "--text", "hi"],
                             capture_output=True, text=True)
        self.assertEqual(out.returncode, 0, out.stderr)
        out = subprocess.run(cmd + ["unread", "--as", "x64-gpu", "--mark"], capture_output=True, text=True)
        self.assertIn("1 unread for x64-gpu", out.stdout)
        out = subprocess.run(cmd + ["check"], capture_output=True, text=True)
        self.assertEqual(out.returncode, 0, out.stdout)


if __name__ == "__main__":
    unittest.main()
