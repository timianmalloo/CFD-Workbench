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


def gates_not_before_ring(contract):
    """One line for each command of `gates` that does not also stand in `checks` between the regen entry and the first ring."""
    checks = contract["checks"]
    rings = [index for index, command in enumerate(checks) if command in RINGS]
    if REGEN not in checks or not rings or not contract["gates"]:
        return ["the contract has no regen entry, no ring or no gate"]
    window = checks[checks.index(REGEN) + 1:rings[0]]
    return [f"{'misplaced' if gate in checks else 'absent'}: {' '.join(gate)}" for gate in contract["gates"] if gate not in window]


def idle_glob_verdict(patterns, base_tracked, head_tracked, bearing_rx):
    """Compare idle load_bearing globs against the merge base of origin/main.

    Returns (failed_globs, warnings):
    - Without a readable base (`base_tracked is None`): NOT CHECKED, no red.
    - Matched at base and matches none at HEAD: RED (this branch removed the last match).
    - Idle in both base and HEAD: WARNING only (inherited idle glob never stops a sound join).
    """
    if base_tracked is None:
        return [], ["NOT CHECKED: merge base with origin/main unreadable; idle-glob check skipped"]
    failed, warnings = [], []
    for glob in patterns:
        rx = bearing_rx(glob)
        in_head = any(rx.fullmatch(p) for p in head_tracked)
        if in_head:
            continue
        in_base = any(rx.fullmatch(p) for p in base_tracked)
        if in_base:
            failed.append(glob)
        else:
            warnings.append(f"WARNING [COORD-JOIN-IDLE-GLOB]: inherited idle load_bearing glob: {glob}")
    return failed, warnings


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
        checks = json.loads(contract.read_text(encoding="utf-8"))["checks"]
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

    def test_join_load_bearing_globs_each_match_tracked_files(self):
        """Every join.json load_bearing glob must match a tracked file today; idle globs warn at join without stranding."""
        import types
        repo = TOOLS.parent
        contract = json.loads((repo / "docs/coordination/join.json").read_text(encoding="utf-8"))
        patterns = contract.get("load_bearing") or []
        self.assertTrue(patterns, "join.json must define load_bearing patterns")
        for required in (
            "src/**",
            "tests/**",
            "CFDWorkbench.slnx",
            "global.json",
            ".python-version",
            "**/*.csproj",
            "**/*.props",
            ".github/workflows/**",
            "docs/specs/**",
            "docs/adr/**",
            "docs/architecture.md",
            "docs/architecture/**",
            "tools/**",
            "docs/coordination/join.json",
            "docs/ai-forward-pack/scripts/conductor-join.py",
            "docs/ai-forward-pack/scripts/prove.py",
            "docs/proof/claims.jsonl",
        ):
            self.assertIn(required, patterns)
        cj = runpy.run_path(str(repo / "docs/ai-forward-pack/scripts/conductor-join.py"))
        bearing_rx = cj["_bearing_rx"]
        # Pure verdict cases: branch removes last match -> RED; inherited idle glob -> WARNING only; no base -> NOT CHECKED.
        f_removed, w_removed = idle_glob_verdict(["src/**", "docs/x.md"], {"src/a.cs", "docs/x.md"}, {"src/a.cs"}, bearing_rx)
        self.assertEqual(f_removed, ["docs/x.md"])
        self.assertEqual(w_removed, [])
        f_inherited, w_inherited = idle_glob_verdict(["src/**", "gone/**"], {"src/a.cs"}, {"src/a.cs"}, bearing_rx)
        self.assertEqual(f_inherited, [])
        self.assertEqual(len(w_inherited), 1)
        self.assertIn("gone/**", w_inherited[0])
        f_nobase, w_nobase = idle_glob_verdict(["gone/**"], None, {"src/a.cs"}, bearing_rx)
        self.assertEqual(f_nobase, [])
        self.assertIn("NOT CHECKED", w_nobase[0])

        listed = subprocess.run(["git", "-C", str(repo), "ls-files", "-z"], capture_output=True, check=True, timeout=30)
        tracked = {name for name in listed.stdout.decode("utf-8").split("\0") if name}
        base_tracked = None
        mb = subprocess.run(["git", "-C", str(repo), "merge-base", "origin/main", "HEAD"],
                            capture_output=True, text=True, encoding="utf-8", timeout=30)
        if mb.returncode == 0 and mb.stdout.strip():
            tree_ls = subprocess.run(["git", "-C", str(repo), "ls-tree", "-r", "--name-only", "-z", mb.stdout.strip()],
                                     capture_output=True, timeout=30)
            if tree_ls.returncode == 0:
                base_tracked = {name for name in tree_ls.stdout.decode("utf-8").split("\0") if name}
        failed, warnings = idle_glob_verdict(patterns, base_tracked, tracked, bearing_rx)
        for w in warnings:
            print(w)
        self.assertEqual(failed, [], f"this branch removed the last match for load_bearing glob(s): {failed}")
        # Case-insensitive & root .props coverage
        self.assertTrue(bearing_rx("**/*.props").fullmatch("Directory.Build.props"))
        self.assertTrue(bearing_rx("**/*.props").fullmatch("DIRECTORY.BUILD.PROPS"))
        self.assertTrue(bearing_rx("**/*.csproj").fullmatch("Src/App.CSPROJ"))
        self.assertTrue(bearing_rx("docs/proof/claims.jsonl").fullmatch("DOCS/PROOF/CLAIMS.JSONL"))
        self.assertFalse(any(bearing_rx("no/such/path/**").fullmatch(p) for p in tracked))

        # Idle glob emits loud warning without exiting 15 on an unrelated branch
        class _UnrelatedJoin:
            def paths(self, *cmd):
                return {"README.md"} if cmd[:1] == ("diff",) else tracked

        logs = []
        cj["review_fence"](
            _UnrelatedJoin(),
            types.SimpleNamespace(cont=False, branch="b", author_model="", review_model=""),
            dict(contract, load_bearing=[*patterns, "removed/last/match/**"]),
            logs.append,
        )
        self.assertTrue(any("COORD-JOIN-IDLE-GLOB" in m and "removed/last/match/**" in m for m in logs), logs)

    def test_prove_unclaimed_ignores_untracked_and_fails_closed_on_git_error(self):
        """Untracked .py or untracked pack/ dirs never hijack unclaimed(); failed git ls-files raises Bad (NOT CHECKED)."""
        prove = runpy.run_path(str(TOOLS.parent / "docs/ai-forward-pack/scripts/prove.py"))
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            scripts = root / "docs/ai-forward-pack/scripts"
            scripts.mkdir(parents=True)
            (scripts / "tracked.py").write_text("x = 1\n", encoding="utf-8", newline="\n")
            subprocess.run(["git", "-C", str(root), "init", "-q"], check=True, capture_output=True, timeout=30)
            subprocess.run(["git", "-C", str(root), "add", "docs/ai-forward-pack/scripts/tracked.py"],
                           check=True, capture_output=True, timeout=30)
            (scripts / "untracked_scratch.py").write_text("x = 2\n", encoding="utf-8", newline="\n")
            # Untracked pack/scripts directory must not hijack installed-pack counting
            (root / "pack/scripts").mkdir(parents=True)
            (root / "pack/scripts/hijack.py").write_text("x = 3\n", encoding="utf-8", newline="\n")
            bare, total = prove["unclaimed"](root, {})
            self.assertEqual(bare, ["docs/ai-forward-pack/scripts/tracked.py"])
            self.assertEqual(total, 1)

            # Failed git ls-files must raise Bad (NOT CHECKED), never fall back to disk inventory
            with patch.object(subprocess, "run", side_effect=OSError("git missing")):
                with self.assertRaises(prove["Bad"]) as ctx:
                    prove["unclaimed"](root, {})
            self.assertIn("NOT CHECKED", str(ctx.exception))

    def test_prove_stale_warns_everywhere_and_ratchet_reads_commits(self):
        """Stale receipts warn and never stop prove.py gate; ratchet compares committed registers (never in-memory merges)."""
        prove_script = str(TOOLS.parent / "docs/ai-forward-pack/scripts/prove.py")
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            git_env = dict(os.environ, GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@example.invalid",
                           GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@example.invalid")

            def git(*args):
                return subprocess.run(["git", "-C", str(root), *args], env=git_env, check=True,
                                      capture_output=True, text=True, encoding="utf-8", timeout=30)

            (root / "docs/proof").mkdir(parents=True)
            (root / "docs/ai-forward-pack/scripts").mkdir(parents=True)
            (root / "docs/ai-forward-pack/scripts/s.py").write_text("def double(n):\n    return n * 2\n", encoding="utf-8", newline="\n")
            (root / "oracle.py").write_text(
                "import importlib.util, sys\n"
                "spec = importlib.util.spec_from_file_location('s', 'docs/ai-forward-pack/scripts/s.py')\n"
                "m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m)\n"
                "ok = all(m.double(n) == n + n for n in range(1, 5))\n"
                "print('cases: 4')\nprint('' if ok else 'FAIL: double')\nsys.exit(0 if ok else 1)\n",
                encoding="utf-8", newline="\n",
            )
            claim = {"kind": "claim", "id": "c-double", "statement": "double(n) == n + n", "level": "E1",
                     "subject": ["docs/ai-forward-pack/scripts/s.py"], "oracle": ["{python}", "oracle.py"],
                     "oracle_files": ["oracle.py"],
                     "fault": {"file": "docs/ai-forward-pack/scripts/s.py", "find": "n * 2", "replace": "n * 3"},
                     "assumes": []}
            limits = {"kind": "limits", "known": {}, "unclaimed": 1}
            reg = root / "docs/proof/claims.jsonl"
            reg.write_text(json.dumps(claim) + "\n" + json.dumps(limits) + "\n", encoding="utf-8", newline="\n")
            git("init", "-q", "-b", "main")
            git("add", "-A")
            git("commit", "-q", "-m", "base")

            # Initial check --record
            r0 = subprocess.run([sys.executable, prove_script, "check", "--record"], cwd=str(root),
                                capture_output=True, text=True, encoding="utf-8", timeout=60)
            self.assertEqual(r0.returncode, 0, r0.stdout + r0.stderr)
            git("add", "-A")
            git("commit", "-q", "-m", "recorded")

            # Compatible subject edit -> stale receipt WARNS in prove.py gate (exit 0), never stops hosted CI/joins
            git("checkout", "-q", "-b", "feat/compat")
            (root / "docs/ai-forward-pack/scripts/s.py").write_text(
                "# compatible comment\ndef double(n):\n    return n * 2\n", encoding="utf-8", newline="\n")
            r_gate_stale = subprocess.run([sys.executable, prove_script, "gate"], cwd=str(root),
                                          capture_output=True, text=True, encoding="utf-8", timeout=60)
            self.assertEqual(r_gate_stale.returncode, 0, r_gate_stale.stdout + r_gate_stale.stderr)
            self.assertIn("warning: c-double is stale", r_gate_stale.stdout)

            # Manual/daily check --stale --record refreshes cleanly back to proven
            r_stale = subprocess.run([sys.executable, prove_script, "check", "--stale", "--record"], cwd=str(root),
                                     capture_output=True, text=True, encoding="utf-8", timeout=60)
            self.assertEqual(r_stale.returncode, 0, r_stale.stdout + r_stale.stderr)

            # Ratchet reads COMMITTED registers: uncommitted dirty edit does not trigger false ratchet;
            # committed raised limit fails exit 1 naming the relaxation.
            reg_orig = reg.read_text(encoding="utf-8")
            reg.write_text(reg_orig + json.dumps({"kind": "limits", "known": {}, "unclaimed": 2}) + "\n",
                           encoding="utf-8", newline="\n")
            git("add", "docs/proof/claims.jsonl")
            git("commit", "-q", "-m", "relax limit")
            r_rat = subprocess.run([sys.executable, prove_script, "ratchet", "--base", "main"], cwd=str(root),
                                   capture_output=True, text=True, encoding="utf-8", timeout=60)
            self.assertEqual(r_rat.returncode, 1, r_rat.stdout + r_rat.stderr)
            self.assertIn("1 -> 2", r_rat.stdout)

            # Committed dropped claim fails exit 1 naming the claim
            reg.write_text(json.dumps(dict(claim, id="other")) + "\n" + json.dumps(limits) + "\n",
                           encoding="utf-8", newline="\n")
            git("add", "docs/proof/claims.jsonl")
            git("commit", "-q", "-m", "drop claim")
            r_drop = subprocess.run([sys.executable, prove_script, "ratchet", "--base", "main"], cwd=str(root),
                                    capture_output=True, text=True, encoding="utf-8", timeout=60)
            self.assertEqual(r_drop.returncode, 1, r_drop.stdout + r_drop.stderr)
            self.assertIn("c-double", r_drop.stdout)

            # Breaking edit + recorded run fails both check and gate (refuted -> exit 1)
            reg.write_text(reg_orig, encoding="utf-8", newline="\n")
            (root / "docs/ai-forward-pack/scripts/s.py").write_text(
                "def double(n):\n    return 0\n", encoding="utf-8", newline="\n")
            r_bad = subprocess.run([sys.executable, prove_script, "check", "--stale", "--record"], cwd=str(root),
                                   capture_output=True, text=True, encoding="utf-8", timeout=60)
            self.assertEqual(r_bad.returncode, 1, r_bad.stdout + r_bad.stderr)
            r_gate_bad = subprocess.run([sys.executable, prove_script, "gate"], cwd=str(root),
                                        capture_output=True, text=True, encoding="utf-8", timeout=60)
            self.assertEqual(r_gate_bad.returncode, 1, r_gate_bad.stdout + r_gate_bad.stderr)

            # Inherited unrun claim & inherited over-cap unclaimed count warn (exit 0); adding/raising them is RED (exit 1).
            prove_mod = runpy.run_path(prove_script)
            sample_claims = {"c-old": claim, "c-new": dict(claim, id="c-new")}
            sample_table = {
                "c-old": ("unproven", "never checked"),
                "c-new": ("proven", "ok"),
            }
            sample_limits = {"kind": "limits", "known": {}, "unclaimed": 2}
            # Inherited unrun claim c-old + inherited over-cap 3/3 -> NOT red
            self.assertEqual([], prove_mod["over_limit"](
                sample_claims, sample_table, ["a.py", "b.py", "c.py"], sample_limits,
                base_claims={"c-old": claim}, base_bare_count=3,
            ))
            # Newly added unrun claim c-new -> RED
            table_new = dict(sample_table, **{"c-new": ("unproven", "never checked")})
            worse_new = prove_mod["over_limit"](
                sample_claims, table_new, ["a.py", "b.py"], sample_limits,
                base_claims={"c-old": claim}, base_bare_count=2,
            )
            self.assertTrue(any("c-new" in line for line in worse_new), worse_new)
            # Raising unclaimed count from 3 to 4 over cap 2 -> RED
            worse_cap = prove_mod["over_limit"](
                sample_claims, sample_table, ["a.py", "b.py", "c.py", "d.py"], sample_limits,
                base_claims={"c-old": claim}, base_bare_count=3,
            )
            self.assertTrue(any("4 scripts have no claim" in line for line in worse_cap), worse_cap)
