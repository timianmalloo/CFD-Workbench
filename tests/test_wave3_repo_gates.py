"""Offline CLI regressions for the Wave 3 repository gates."""
from contextlib import redirect_stdout
from io import StringIO
import json
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

TOOLS = Path(__file__).resolve().parents[1] / "tools"
REGEN = ["python3", "docs/ai-forward-pack/scripts/coord-core.py", "regen"]
RINGS = (["tools/join-ring.sh"], ["tools/readiness-ring.sh"])
HOSTED = ["python3", "tools/join_hosted.py"]   # stands before a check that the join may take from its hosted run (Ruling 480)


def checks_of(contract):
    """The checks of the join without the tool that stands before some of them: each still stands at its place."""
    return [command[len(HOSTED):] if command[:len(HOSTED)] == HOSTED else command for command in contract["checks"]]


def gates_not_before_ring(contract):
    """One line for each command of `gates` that does not also stand in `checks` between the regen entry and the first ring."""
    checks = checks_of(contract)
    rings = [index for index, command in enumerate(checks) if command in RINGS]
    if REGEN not in checks or not rings or not contract["gates"]:
        return ["the contract has no regen entry, no ring or no gate"]
    window = checks[checks.index(REGEN) + 1:rings[0]]
    return [f"{'misplaced' if gate in checks else 'absent'}: {' '.join(gate)}" for gate in contract["gates"] if gate not in window]


class RepoGateTests(unittest.TestCase):
    def run_gate(self, script, *args, expected=0, allow_run="", cwd=None):
        result = subprocess.run(
            [sys.executable, str(TOOLS / script), *args],
            capture_output=True, encoding="utf-8", timeout=30, cwd=cwd,
            env=dict(os.environ, CFDW_ALLOW_CI_RUN=allow_run, CFDW_ALLOW_CI_REASON="",
                     CFDW_OFFLINE_CI_REASON=""),
        )
        output = result.stdout + result.stderr
        self.assertEqual(result.returncode, expected, output)
        return output

    def test_self_tests(self):
        for script in ("check-windows-only.py", "check-main-ci.py",
                       "verify-xmsg-register.py", "check-adr-status.py"):
            with self.subTest(script=script):
                self.assertIn("self-test", self.run_gate(script, "--self-test"))

    def test_live_ci_runs_at_join_only(self):
        contract = TOOLS.parent / "docs" / "coordination" / "join.json"
        checks = checks_of(json.loads(contract.read_text(encoding="utf-8")))
        with self.subTest(runner="join"):
            self.assertIn(["python3", "tools/check-main-ci.py"], checks)
        for ring in RINGS:  # FR-350: nothing else runs the self-test of join-ring.sh
            with self.subTest(runner="join", self_test=ring):
                self.assertIn([*ring, "--self-test"], checks)

        with (patch.object(sys, "path", sys.path.copy()), patch.object(subprocess, "run") as run,
              redirect_stdout(StringIO())):
            run.return_value = subprocess.CompletedProcess([], 0, stdout="")
            runpy.run_path(str(TOOLS / "check-docs.py"))["main"]()
        commands = [(Path(call.args[0][1]).name, *call.args[0][2:]) for call in run.call_args_list]
        with self.subTest(runner="docs"):
            self.assertEqual([cmd for cmd in commands if cmd[0] == "check-main-ci.py"],
                             [("check-main-ci.py", "--self-test")])
            for script in ("check-windows-only.py", "verify-xmsg-register.py"):
                self.assertIn((script, "--self-test"), commands)
                self.assertIn((script,), commands)

    def test_each_gate_also_runs_before_the_first_ring(self):
        """GATE-AFTER-FREEZE (Ruling 402 D1): a red gate stops the join at step 4, before the ring and the join commit."""
        gate, ring, late_ring = ["python3", "gate.py"], *RINGS
        for case, checks, expected in (
            ("right", [REGEN, gate, ring, late_ring], []),
            ("right, behind join_hosted.py", [REGEN, [*HOSTED, *gate], ring, late_ring], []),
            ("behind join_hosted.py, too late", [REGEN, ring, [*HOSTED, *gate]], ["misplaced: python3 gate.py"]),
            ("right, and once more after the ring", [REGEN, gate, ring, gate], []),
            ("absent", [REGEN, ring], ["absent: python3 gate.py"]),
            ("other arguments", [REGEN, gate + ["--skip", "x"], ring], ["absent: python3 gate.py"]),
            ("too early", [gate, REGEN, ring], ["misplaced: python3 gate.py"]),
            ("too late", [REGEN, ring, gate], ["misplaced: python3 gate.py"]),
            ("between the two rings", [REGEN, late_ring, gate, ring], ["misplaced: python3 gate.py"]),
            ("no ring", [REGEN, gate], ["the contract has no regen entry, no ring or no gate"]),
        ):
            with self.subTest(case=case):
                self.assertEqual(gates_not_before_ring({"checks": checks, "gates": [gate]}), expected)
        contract = TOOLS.parent / "docs" / "coordination" / "join.json"
        with self.subTest(case="live contract"):
            self.assertEqual(gates_not_before_ring(json.loads(contract.read_text(encoding="utf-8"))), [])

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
            def git(*args):
                return subprocess.run(["git", "-C", directory, "-c", "user.name=t", "-c", "user.email=t@example.invalid", *args],
                                      capture_output=True, encoding="utf-8", check=True, timeout=30).stdout.strip()

            git("init", "-q")
            git("commit", "-q", "--allow-empty", "--no-verify", "-m", "head of main")
            head = git("rev-parse", "HEAD")
            data = Path(directory) / "runs.json"
            run = dict(databaseId=42, headSha=head, status="completed", conclusion="cancelled")
            data.write_text(json.dumps([run]), encoding="utf-8", newline="\n")
            command = ("check-main-ci.py", "--runs-json", str(data))
            self.run_gate(*command, "--reason", "repair", allow_run="42", cwd=directory, expected=2)  # no origin/main
            git("update-ref", "refs/remotes/origin/main", head)
            output = self.run_gate(*command, "--offline-reason", "no network", cwd=directory, expected=1)
            for value in run.values():
                self.assertIn(str(value), output)
            self.run_gate(*command, "--reason", "  ", allow_run="42", cwd=directory, expected=1)
            self.run_gate(*command, "--reason", "repair", allow_run="41", cwd=directory, expected=1)
            self.run_gate(*command, "--reason", "repair", allow_run="42", cwd=directory)
            git("commit", "-q", "--allow-empty", "--no-verify", "-m", "a later head")
            git("update-ref", "refs/remotes/origin/main", "HEAD")
            output = self.run_gate(*command, "--reason", "repair", allow_run="42", cwd=directory, expected=2)
            for value in (head, git("rev-parse", "HEAD")):
                self.assertIn(value, output)
            self.run_gate(*command, "--offline-reason", "no network", cwd=directory, expected=2)  # red, so no excuse (Ruling 408)

        main = runpy.run_path(str(TOOLS / "check-main-ci.py"))["main"]
        for runs, env, code, message in (
            ([run], {"CFDW_ALLOW_CI_RUN": "42", "CFDW_ALLOW_CI_REASON": "repair"}, 0, "repair"),
            ([run], {"CFDW_ALLOW_CI_RUN": "42", "CFDW_ALLOW_CI_REASON": ""}, 1, "CFDW_ALLOW_CI_REASON"),
            ([], {"CFDW_OFFLINE_CI_REASON": "disconnected"}, 0, "disconnected"),
            ([], {}, 2, "CFDW_OFFLINE_CI_REASON"),
        ):
            with (self.subTest(env=env), patch.dict(os.environ, env, clear=True),
                  patch.object(subprocess, "run") as tool, redirect_stdout(StringIO()) as output):
                tool.side_effect = lambda command, **_: subprocess.CompletedProcess(
                    command, 0, stdout=json.dumps(runs) if command[0] == "gh"
                    else "git version 2.47.0" if command == ["git", "version"] else head)
                self.assertEqual(main([]), code)
                self.assertIn(message, output.getvalue())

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
