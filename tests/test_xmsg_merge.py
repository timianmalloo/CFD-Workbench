"""FR-139 & UNION-DRIVER-TEMPNAME: union merge of id-less xmsg read marks under the registered git driver."""
import importlib.util
import json
import os
import shlex
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
COORD_CORE = ROOT / "docs" / "ai-forward-pack" / "scripts" / "coord-core.py"
sys.path.insert(0, str(ROOT / "tools"))
import xmsg  # noqa: E402


def _load_coord_core():
    spec = importlib.util.spec_from_file_location("coord_core_under_test", COORD_CORE)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def _configured_driver_parts():
    res = subprocess.run(
        ["git", "-C", str(ROOT), "config", "--get", "merge.coord-register.driver"],
        capture_output=True, text=True, encoding="utf-8", errors="replace",
    )
    if res.returncode == 0 and res.stdout.strip():
        tokens = shlex.split(res.stdout.strip(), posix=(os.name != "nt"))
        tokens = [tok.strip('"').strip("'") for tok in tokens]
        if tokens:
            return tokens[0], True
    return sys.executable, False


def _git(repo, *args):
    return subprocess.run(
        ["git", "-C", str(repo), *args],
        capture_output=True, text=True, encoding="utf-8", errors="replace",
    )


class XmsgMergeTests(unittest.TestCase):
    def setUp(self):
        self.dir = Path(tempfile.mkdtemp(prefix="xmsg-merge-test-"))
        self.addCleanup(shutil.rmtree, self.dir, ignore_errors=True)

    def test_union_merge_conserves_idless_read_marks_without_synthetic_id(self):
        core = _load_coord_core()
        m1 = {"id": "20261217T010000Z-arm64-aaaa1111", "at": "2026-12-17T01:00:00Z",
              "from": "arm64", "to": "x64-gpu", "kind": "handoff", "text": "one"}
        m2 = {"id": "20261217T020000Z-x64-gpu-bbbb2222", "at": "2026-12-17T02:00:00Z",
              "from": "x64-gpu", "to": "arm64", "kind": "ready", "text": "two"}
        m3 = {"id": "20261217T030000Z-arm64-cccc3333", "at": "2026-12-17T03:00:00Z",
              "from": "arm64", "to": "x64-gpu", "kind": "note", "text": "three"}
        m4 = {"id": "20261217T040000Z-x64-gpu-dddd4444", "at": "2026-12-17T04:00:00Z",
              "from": "x64-gpu", "to": "arm64", "kind": "note", "text": "four"}
        r_shared = {"read": m1["id"], "by": "x64-gpu", "at": "2026-12-17T01:05:00Z"}
        r_ours = {"read": m2["id"], "by": "arm64", "at": "2026-12-17T02:05:00Z"}
        r_theirs = {"read": m3["id"], "by": "x64-gpu", "at": "2026-12-17T03:05:00Z"}

        base = [m1, m2]
        ours = [m1, m2, m3, r_shared, r_ours]
        theirs = [m1, m2, m4, r_shared, r_theirs]

        merged, lost = core.merge_register(ours, theirs, base=base)
        self.assertEqual(lost, [])
        reads = [row for row in merged if "read" in row]
        self.assertEqual(len(reads), 3)
        for row in reads:
            self.assertNotIn("id", row, f"id-less read mark gained synthetic id: {row}")
            self.assertNotIn("renumbered_from", row, f"id-less read mark gained renumbered_from: {row}")

        reg = self.dir / "xmsg.jsonl"
        reg.write_text("".join(json.dumps(r, sort_keys=True) + "\n" for r in merged),
                       encoding="utf-8", newline="\n")
        self.assertEqual(xmsg.check(reg), 0)

        # Non-empty colliding ids introduced after base still renumber with provenance.
        c_ours = [{"id": "al-0001", "text": "ours"}]
        c_theirs = [{"id": "al-0001", "text": "theirs"}]
        c_merged, c_lost = core.merge_register(c_ours, c_theirs, base=[])
        self.assertEqual(c_lost, [])
        self.assertEqual(len(c_merged), 2)
        self.assertEqual(c_merged[1]["renumbered_from"], "al-0001")
        self.assertNotEqual(c_merged[1]["id"], "al-0001")

    def test_union_driver_tempname_with_configured_interpreter(self):
        interp, from_git = _configured_driver_parts()
        self.assertTrue(Path(interp).is_file(), f"configured interpreter missing: {interp}")
        if from_git:
            # Confirm the interpreter executes coord-core on git's .merge_file_OHNMPC name directly.
            base_f = self.dir / ".merge_file_base00"
            ours_f = self.dir / ".merge_file_OHNMPC"
            theirs_f = self.dir / ".merge_file_theirs"
            m1 = {"id": "20261217T010000Z-arm64-aaaa1111", "at": "2026-12-17T01:00:00Z",
                  "from": "arm64", "to": "x64-gpu", "kind": "handoff", "text": "one"}
            m2 = {"id": "20261217T020000Z-x64-gpu-bbbb2222", "at": "2026-12-17T02:00:00Z",
                  "from": "x64-gpu", "to": "arm64", "kind": "ready", "text": "two"}
            r1 = {"read": m1["id"], "by": "x64-gpu", "at": "2026-12-17T01:05:00Z"}
            r2 = {"read": m2["id"], "by": "arm64", "at": "2026-12-17T02:05:00Z"}
            base_f.write_text(json.dumps(m1) + "\n" + json.dumps(m2) + "\n", encoding="utf-8", newline="\n")
            ours_f.write_text(json.dumps(m1) + "\n" + json.dumps(m2) + "\n" + json.dumps(r1) + "\n",
                              encoding="utf-8", newline="\n")
            theirs_f.write_text(json.dumps(m1) + "\n" + json.dumps(m2) + "\n" + json.dumps(r2) + "\n",
                                encoding="utf-8", newline="\n")
            direct = subprocess.run(
                [interp, str(COORD_CORE), "merge-register", str(ours_f), str(base_f), str(theirs_f), "docs/coordination/xmsg.jsonl"],
                cwd=str(self.dir), capture_output=True, text=True, encoding="utf-8", errors="replace",
            )
            self.assertEqual(direct.returncode, 0, direct.stdout + direct.stderr)
            self.assertEqual(xmsg.check(ours_f), 0)

        # Real git merge in a temp repo invoking merge.coord-register.driver with git's .merge_file_* temp names.
        repo = self.dir / "repo"
        repo.mkdir()
        self.assertEqual(_git(repo, "init", "-b", "main").returncode, 0)
        self.assertEqual(_git(repo, "config", "user.name", "Merge Test").returncode, 0)
        self.assertEqual(_git(repo, "config", "user.email", "merge-test@example.invalid").returncode, 0)
        driver_cmd = f'"{interp}" "{COORD_CORE.as_posix()}" merge-register %A %O %B %P'
        self.assertEqual(_git(repo, "config", "merge.coord-register.name", "coord register union").returncode, 0)
        self.assertEqual(_git(repo, "config", "merge.coord-register.driver", driver_cmd).returncode, 0)

        (repo / ".gitattributes").write_text("docs/coordination/xmsg.jsonl merge=coord-register\n",
                                             encoding="utf-8", newline="\n")
        reg = repo / "docs" / "coordination" / "xmsg.jsonl"
        reg.parent.mkdir(parents=True)
        m1 = {"id": "20261217T010000Z-arm64-aaaa1111", "at": "2026-12-17T01:00:00Z",
              "from": "arm64", "to": "x64-gpu", "kind": "handoff", "text": "base-1"}
        m2 = {"id": "20261217T020000Z-x64-gpu-bbbb2222", "at": "2026-12-17T02:00:00Z",
              "from": "x64-gpu", "to": "arm64", "kind": "ready", "text": "base-2"}
        reg.write_text(json.dumps(m1) + "\n" + json.dumps(m2) + "\n", encoding="utf-8", newline="\n")
        self.assertEqual(_git(repo, "add", ".gitattributes", "docs/coordination/xmsg.jsonl").returncode, 0)
        self.assertEqual(_git(repo, "commit", "-m", "base").returncode, 0)

        self.assertEqual(_git(repo, "checkout", "-b", "theirs").returncode, 0)
        r_theirs = {"read": m1["id"], "by": "x64-gpu", "at": "2026-12-17T01:05:00Z"}
        m_theirs = {"id": "20261217T030000Z-x64-gpu-cccc3333", "at": "2026-12-17T03:00:00Z",
                    "from": "x64-gpu", "to": "arm64", "kind": "note", "text": "from-theirs"}
        reg.write_text(reg.read_text(encoding="utf-8") + json.dumps(r_theirs) + "\n" + json.dumps(m_theirs) + "\n",
                       encoding="utf-8", newline="\n")
        self.assertEqual(_git(repo, "commit", "-am", "theirs").returncode, 0)

        self.assertEqual(_git(repo, "checkout", "main").returncode, 0)
        r_ours = {"read": m2["id"], "by": "arm64", "at": "2026-12-17T02:05:00Z"}
        m_ours = {"id": "20261217T040000Z-arm64-dddd4444", "at": "2026-12-17T04:00:00Z",
                  "from": "arm64", "to": "x64-gpu", "kind": "note", "text": "from-ours"}
        reg.write_text(reg.read_text(encoding="utf-8") + json.dumps(r_ours) + "\n" + json.dumps(m_ours) + "\n",
                       encoding="utf-8", newline="\n")
        self.assertEqual(_git(repo, "commit", "-am", "ours").returncode, 0)

        merged = _git(repo, "merge", "--no-edit", "theirs")
        self.assertEqual(merged.returncode, 0, merged.stdout + merged.stderr)

        rows, problems = xmsg.parse(reg)
        self.assertEqual(problems, [])
        reads = [r for r in rows if "read" in r]
        self.assertEqual(len(reads), 2)
        for row in reads:
            self.assertNotIn("id", row)
            self.assertNotIn("renumbered_from", row)
        self.assertEqual(xmsg.check(reg), 0)


if __name__ == "__main__":
    unittest.main()
