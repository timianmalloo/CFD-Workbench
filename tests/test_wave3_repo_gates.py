"""Offline CLI regressions for the Wave 3 repository gates."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[1] / "tools"


class RepoGateTests(unittest.TestCase):
    def run_gate(self, script, *args, expected=0, allow_run=""):
        result = subprocess.run(
            [sys.executable, str(TOOLS / script), *args],
            capture_output=True, encoding="utf-8", timeout=30,
            env=dict(os.environ, CFDW_ALLOW_CI_RUN=allow_run),
        )
        output = result.stdout + result.stderr
        self.assertEqual(result.returncode, expected, output)
        return output

    def test_self_tests(self):
        for script in ("check-windows-only.py", "check-main-ci.py",
                       "verify-xmsg-register.py", "check-adr-status.py"):
            with self.subTest(script=script):
                self.assertIn("self-test", self.run_gate(script, "--self-test"))

    def test_windows_only_overlapping_and_unused_entries(self):
        with tempfile.TemporaryDirectory() as directory:
            tools = Path(directory) / "tools"
            tools.mkdir()
            gate = tools / "check-windows-only.py"
            shutil.copyfile(TOOLS / gate.name, gate)
            glyph = chr(0x2318)
            (tools / "fixture").write_text(glyph, encoding="utf-8", newline="\n")
            rules = tools / "windows-only-allowlist.txt"
            active = f"tools/ | broad\ntools/fixture@{glyph} | specific\n"
            rules.write_text(active, encoding="utf-8", newline="\n")
            self.run_gate(gate)
            rules.write_text(active + "tools/fixture@absent | stale\n", encoding="utf-8", newline="\n")
            self.assertIn("tools/fixture@absent", self.run_gate(gate, expected=1))

    def test_ci_override_is_run_specific_and_needs_a_reason(self):
        with tempfile.TemporaryDirectory() as directory:
            data = Path(directory) / "runs.json"
            run = dict(databaseId=42, headSha="abc123", status="completed", conclusion="cancelled")
            data.write_text(json.dumps([run]), encoding="utf-8", newline="\n")
            command = ("check-main-ci.py", "--runs-json", str(data))
            output = self.run_gate(*command, "--offline-reason", "no network", expected=1)
            for value in run.values():
                self.assertIn(str(value), output)
            self.run_gate(*command, "--reason", "  ", allow_run="42", expected=1)
            self.run_gate(*command, "--reason", "repair", allow_run="41", expected=1)
            self.run_gate(*command, "--reason", "repair", allow_run="42")

    def test_offline_exception_applies_to_absent_results_only(self):
        with tempfile.TemporaryDirectory() as directory:
            data = Path(directory) / "runs.json"
            command = ("check-main-ci.py", "--runs-json", str(data))
            for payload in ("", "[]", "{", "{}", "[{}]"):
                with self.subTest(payload=payload):
                    data.write_text(payload, encoding="utf-8", newline="\n")
                    self.run_gate(*command, expected=2)
                    self.run_gate(*command, "--offline-reason", "disconnected",
                                  expected=0 if payload in ("", "[]") else 2)

    def test_verify_runner_discovers_and_rejects_renumbered_read(self):
        runner = TOOLS.parent / "docs" / "ai-forward-pack" / "scripts" / "run-verify-gates.py"
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            tools = root / "tools"
            tools.mkdir()
            for name in ("xmsg.py", "verify-xmsg-register.py"):
                shutil.copyfile(TOOLS / name, tools / name)
            register = root / "docs" / "coordination" / "xmsg.jsonl"
            register.parent.mkdir(parents=True)
            post = {"at": "t1", "id": "m1", "from": "arm64", "to": "both", "kind": "note", "text": "ok"}
            read = {"at": "t2", "read": "m1", "by": "x64-gpu"}
            for extra, code in (({}, 0), ({"renumbered_from": "m0"}, 1), ({"read": "unknown"}, 1)):
                with self.subTest(extra=extra):
                    rows = [post, read | extra]
                    register.write_text("".join(json.dumps(row) + "\n" for row in rows),
                                        encoding="utf-8", newline="\n")
                    output = self.run_gate(runner, "--root", str(root), expected=code)
                    self.assertIn("verify-xmsg-register.py", output)

    def test_accepted_backend_rejects_wrapped_claims(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            adrs = root / "docs" / "adr"
            adrs.mkdir(parents=True)
            notes = root / "docs" / "notes"
            notes.mkdir()
            (notes / "rulings.md").touch()
            (adrs / "0014-solver.md").write_text("---\nstatus: accepted\n---\n", encoding="utf-8", newline="\n")
            for path in (root / "AGENTS.md", adrs / "overview.md"):
                with self.subTest(path=path.name):
                    path.write_text("The simulation backend remains\nunselected.", encoding="utf-8", newline="\n")
                    output = self.run_gate("check-adr-status.py", str(root), expected=1)
                    self.assertIn(path.name, output)
                    path.unlink()
