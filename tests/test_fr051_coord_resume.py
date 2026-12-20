"""FR-051 resume drill: a fresh session rebuilds fleet state and spend from a repository alone.

Builds an isolated temp git repository with a linked worktree, a planted refs/coord/leader, a
held .tmp-cfd/SOLVER-BUSY, an xmsg register with one unread message, a rulings file, xharness
telemetry fixtures, and a simulated pending reboot (CFD_REBOOT_PENDING). The drill and the spend
aggregator run as subprocesses against that repository with no scratchpad and no session state.
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OWNER = ROOT / "tools" / "coord-owner"
SCRIPTS = ROOT / "docs" / "ai-forward-pack" / "scripts"
sys.path.insert(0, str(OWNER))
import resume_drill  # noqa: E402  (tools/coord-owner is not a package: its name has a hyphen)


def git(cwd, *args, stdin=None):
    done = subprocess.run(["git", *args], cwd=str(cwd), input=stdin, capture_output=True, text=True,
                          encoding="utf-8", check=True)
    return done.stdout.strip()


def write(path, text):
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)


class ResumeDrillTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="fr051-"))
        cls.repo = cls.tmp / "repo"
        cls.repo.mkdir()
        git(cls.repo, "init", "-q", "-b", "main")
        git(cls.repo, "config", "user.email", "drill@example.invalid")
        git(cls.repo, "config", "user.name", "drill")
        git(cls.repo, "config", "core.autocrlf", "false")
        for rel in resume_drill.REQUIRED_SCRIPTS:
            target = cls.repo / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / rel, target)
        for helper in SCRIPTS.glob("*.py"):  # coord-core.py imports sibling modules (coord_*, repo_identity, ...)
            shutil.copyfile(helper, cls.repo / "docs" / "ai-forward-pack" / "scripts" / helper.name)
        write(cls.repo / "docs" / "notes" / "rulings.md",
              "# Rulings\n\n### Ruling 7 \u2014 old\n\n### Ruling 12 \u2014 drill ruling\n\n### Ruling 9 \u2014 middle\n")
        message = {"at": "2026-12-20T10:00:00Z", "from": "x64-gpu", "to": "arm64", "id": "20261220T100000Z-x64-gpu-0000beef",
                   "kind": "note", "text": "drill message"}
        write(cls.repo / "docs" / "coordination" / "xmsg.jsonl", json.dumps(message) + "\n")
        write(cls.repo / ".gitignore", ".tmp-cfd/\n__pycache__/\n")
        git(cls.repo, "add", "-A")
        git(cls.repo, "commit", "-q", "-m", "drill base")
        cls.tree = cls.tmp / "track"
        git(cls.repo, "worktree", "add", "-q", "-b", "wave/t1", str(cls.tree))
        write(cls.tree / "wip.txt", "committed checkpoint\n")
        git(cls.tree, "add", "wip.txt")
        git(cls.tree, "commit", "-q", "-m", "WIP checkpoint")
        write(cls.tree / "uncommitted.txt", "not yet checkpointed\n")
        now = time.time()
        record = {"epoch": 3, "leader": "drill-coord", "pinned_at": now, "expires_at": now + 900,
                  "ttl": 900.0, "host": "unknown", "tree": "primary"}
        oid = git(cls.repo, "hash-object", "-w", "--stdin", stdin=json.dumps(record))
        git(cls.repo, "update-ref", "refs/coord/leader", oid)
        write(cls.repo / ".tmp-cfd" / "SOLVER-BUSY", "t5-cfd-validation run 3\n")
        cls.spend = cls.tmp / "xharness"
        cls.spend.mkdir()
        rows = [{"type": "assistant", "message": {"id": "m1", "model": "claude-opus-5-5",
                                                  "usage": {"input_tokens": 3, "output_tokens": 2},
                                                  "content": [{"type": "tool_use", "id": "u1"},
                                                              {"type": "tool_use", "id": "u2"}]}},
                {"type": "result", "usage": {"input_tokens": 30, "output_tokens": 20,
                                             "cache_read_input_tokens": 5, "cache_creation_input_tokens": 1}}]
        write(cls.spend / "t1.claude-cli.jsonl", "\n".join(json.dumps(r) for r in rows) + "\n")
        write(cls.spend / "t1.meta.json", json.dumps({"track": "t1", "harness": "claude-cli", "model": "claude-opus-5-5",
                                                       "stdout_file": "t1.claude-cli.jsonl", "status": "ok"}))
        cls.agy = cls.tmp / "agy"
        write(cls.agy / "monitor.jsonl", json.dumps({"model": "gemini-4-neon-low", "usage": {"prompt_tokens": 11,
                                                     "completion_tokens": 4}, "tool_calls": [{}, {}, {}]}) + "\n")

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def run_tool(self, name, *args, env=None):
        environ = dict(os.environ, **(env or {}))
        return subprocess.run([sys.executable, str(OWNER / name), *args], cwd=str(self.tmp), capture_output=True,
                              text=True, encoding="utf-8", timeout=120, env=environ)

    def drill(self, *args, pending="0"):
        done = self.run_tool("resume_drill.py", "--repo", str(self.tree), "--json", "--check-reboot", *args,
                             env={"CFD_REBOOT_PENDING": pending})
        return done.returncode, json.loads(done.stdout)

    def test_cold_session_rebuilds_fleet_state_from_the_repo(self):
        code, report = self.drill()
        self.assertEqual(code, 0, report)
        self.assertTrue(report["scratchpad_free"])
        self.assertEqual(report["leader"].get("leader"), "drill-coord", report["leader"])
        self.assertEqual(report["leader"]["state"], "live")
        self.assertEqual(report["leader"]["source"], "repo", "the repo's own coord-core read the ref")
        trees = {Path(t["path"]).name: t for t in report["worktrees"]["trees"]}
        self.assertEqual(trees["track"]["branch"], "wave/t1")
        self.assertEqual((trees["track"]["ahead"], trees["track"]["behind"]), (1, 0))
        self.assertEqual(trees["track"]["dirty"], 1)
        self.assertEqual(trees["track"]["state"], "dirty")
        self.assertEqual(trees["repo"]["state"], "clean")
        self.assertTrue(report["locks"]["SOLVER-BUSY"]["held"], "the primary's lock is seen from the worktree")
        self.assertFalse(report["locks"]["JOIN-HOLD"]["held"])
        self.assertEqual(report["xmsg"]["unread"], {"arm64": 1, "x64-gpu": 0})
        self.assertEqual(report["latest_ruling"]["number"], 12)
        self.assertEqual(report["scripts"]["missing"], [])
        self.assertEqual(report["dispatch"], "restricted")

    def test_pending_reboot_pauses_dispatch(self):
        code, report = self.drill(pending="1")
        self.assertEqual(code, 3)
        self.assertEqual(report["dispatch"], "paused")
        self.assertTrue(report["reboot"]["pending"])

    def test_join_hold_pauses_dispatch(self):
        hold = self.repo / ".tmp-cfd" / "JOIN-HOLD"
        write(hold, "join window\n")
        try:
            code, report = self.drill()
        finally:
            hold.unlink()
        self.assertEqual((code, report["dispatch"]), (3, "paused"))

    def test_missing_script_fails_the_drill(self):
        gone = self.tree / "tools" / "dispatch-gate.py"
        kept = gone.read_bytes()
        gone.unlink()
        try:
            code, report = self.drill()
        finally:
            gone.write_bytes(kept)
        self.assertEqual(code, 1)
        self.assertEqual(report["scripts"]["missing"], ["tools/dispatch-gate.py"])

    def test_drill_does_not_mark_messages_read(self):
        register = self.repo / "docs" / "coordination" / "xmsg.jsonl"
        before = register.read_bytes()
        self.drill()
        self.assertEqual(register.read_bytes(), before)

    def test_spend_rebuilt_from_telemetry_on_disk(self):
        done = self.run_tool("measure_fleet_spend.py", "--xharness-dir", str(self.spend),
                             "--transcripts-dir", str(self.agy), "--json")
        self.assertEqual(done.returncode, 0, done.stderr)
        report = json.loads(done.stdout)
        agents = {row["agent"]: row for row in report["by_agent"]}
        self.assertEqual(agents["t1"]["tokens"], {"input": 30, "output": 20, "cache_read": 5, "cache_write": 1})
        self.assertEqual(agents["t1"]["tool_calls"], 2)
        self.assertEqual(agents["monitor"]["tokens"]["input"], 11)
        self.assertEqual(agents["monitor"]["tool_calls"], 3)
        self.assertEqual({row["model"] for row in report["by_model"]}, {"claude-opus-5-5", "gemini-4-neon-low"})

    def test_runner_dry_run_records_caps(self):
        brief = self.tmp / "brief.md"
        write(brief, "brief\n")
        out = self.tmp / "runner-out"
        done = self.run_tool("xharness_runner.py", "--track", "t9", "--harness", "grok-cli", "--model", "grok-4.7",
                             "--worktree", str(self.tree), "--brief-file", str(brief), "--out-dir", str(out), "--dry-run")
        self.assertEqual(done.returncode, 0, done.stderr)
        meta = json.loads((out / "t9.meta.json").read_text(encoding="utf-8"))
        self.assertEqual(meta["status"], "dry-run")
        self.assertEqual(meta["env_caps"]["DOTNET_PROCESSOR_COUNT"], "2")

    def test_self_tests(self):
        for name in ("resume_drill.py", "xharness_runner.py", "measure_fleet_spend.py"):
            with self.subTest(script=name):
                done = self.run_tool(name, "--self-test")
                self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
                self.assertIn("self-test OK", done.stdout)


if __name__ == "__main__":
    unittest.main()
