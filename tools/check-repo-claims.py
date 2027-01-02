#!/usr/bin/env python3
"""Oracles for docs/proof/claims.jsonl (prove.py E1 planted-fault repo gates)."""
from __future__ import annotations

import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import types

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]


def _run_py(rel: str, *args: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        [sys.executable, str(ROOT / rel), *args],
        cwd=ROOT,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        timeout=120,
    )


def oracle_hooks() -> int:
    proc = _run_py("tools/check-pack-hooks.py")
    print("cases: 5")
    if proc.returncode != 0:
        msg = (proc.stderr or proc.stdout).strip().splitlines()[-1:] or ["check-pack-hooks failed"]
        print(f"FAIL: {msg[0]}")
        return 1
    return 0


def oracle_arch_citations() -> int:
    proc = _run_py("tools/check-architecture-docs.py", "--self-test")
    print("cases: 16")
    if proc.returncode != 0:
        msg = (proc.stderr or proc.stdout).strip().splitlines()[-1:] or ["check-architecture-docs self-test failed"]
        print(f"FAIL: {msg[0]}")
        return 1
    return 0


def oracle_agents_budget() -> int:
    proc = _run_py("docs/ai-forward-pack/scripts/context-budget.py", "prefix", "--gate")
    print("cases: 1")
    if proc.returncode != 0:
        msg = (proc.stdout + "\n" + proc.stderr).strip().splitlines()[-1:] or ["context-budget gate failed"]
        print(f"FAIL: {msg[0]}")
        return 1
    return 0


REQUIRED_LOAD_BEARING = (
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
)


def _repo_tracked_files(root: Path) -> set[str]:
    if (root / ".git").exists():
        listed = subprocess.run(
            ["git", "-C", str(root), "ls-files", "-z"],
            capture_output=True,
            timeout=60,
        )
        if listed.returncode == 0:
            files = {name for name in listed.stdout.decode("utf-8", errors="replace").split("\0") if name}
            if files:
                return files
    return {
        path.relative_to(root).as_posix()
        for path in root.rglob("*")
        if path.is_file() and ".git" not in path.parts
    }


def oracle_join_load_bearing() -> int:
    contract_path = ROOT / "docs/coordination/join.json"
    contract = json.loads(contract_path.read_text(encoding="utf-8"))
    patterns = contract.get("load_bearing") or []
    print("cases: 11")
    if not isinstance(patterns, list) or not patterns:
        print("FAIL: docs/coordination/join.json has no load_bearing patterns")
        return 1
    missing = [required for required in REQUIRED_LOAD_BEARING if required not in patterns]
    if missing:
        print(f"FAIL: docs/coordination/join.json load_bearing omits {', '.join(missing)}")
        return 1

    spec = importlib.util.spec_from_file_location(
        "cj_oracle", str(ROOT / "docs/ai-forward-pack/scripts/conductor-join.py")
    )
    if spec is None or spec.loader is None:
        print("FAIL: could not load conductor-join.py")
        return 1
    cj = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = cj
    spec.loader.exec_module(cj)

    tracked = _repo_tracked_files(ROOT)
    unmatched = [glob for glob in patterns if not any(cj._bearing_rx(glob).fullmatch(p) for p in tracked)]
    if unmatched:
        # Inherited idle globs warn everywhere rather than failing receipt renewal or unrelated joins.
        print(f"WARNING: load_bearing pattern(s) match no tracked file today [COORD-JOIN-IDLE-GLOB]: {', '.join(unmatched)}")

    for sample_changed in (
        "src/CfdWorkbench.Core/Program.cs",
        "docs/architecture.md",
        "tests/test_wave3_repo_gates.py",
        "docs/coordination/join.json",
        "Directory.Build.props",
        "DIRECTORY.BUILD.PROPS",
        "Src/Foo.CSPROJ",
        "docs/ai-forward-pack/scripts/prove.py",
        "DOCS/PROOF/CLAIMS.JSONL",
    ):
        class _FakeJoin:
            def __init__(self, changed_path: str) -> None:
                self._changed = changed_path

            def paths(self, *cmd: str) -> set[str]:
                if cmd[:1] == ("diff",):
                    return {self._changed}
                return tracked

        fake = _FakeJoin(sample_changed)
        same_args = types.SimpleNamespace(
            cont=False, branch="test-branch", author_model="google/gemini-4-neon", review_model="google/gemini-4-neon"
        )
        try:
            cj.review_fence(fake, same_args, contract, lambda _m: None)
        except SystemExit as stop:
            if stop.code != 15:
                print(f"FAIL: same-model review on {sample_changed} exited {stop.code}, expected 15")
                return 1
        else:
            print(f"FAIL: same-model review on {sample_changed} was not refused by review_fence")
            return 1

    # Idle glob warns loudly without stranding an unrelated branch
    class _UnrelatedJoin:
        def paths(self, *cmd: str) -> set[str]:
            if cmd[:1] == ("diff",):
                return {"README.md"}
            return tracked

    warned: list[str] = []
    idle_contract = dict(contract, load_bearing=[*patterns, "no/such/removed/**"])
    cj.review_fence(_UnrelatedJoin(), types.SimpleNamespace(cont=False, branch="b", author_model="", review_model=""),
                    idle_contract, warned.append)
    if not any("COORD-JOIN-IDLE-GLOB" in line and "no/such/removed/**" in line for line in warned):
        print(f"FAIL: idle glob did not emit COORD-JOIN-IDLE-GLOB warning: {warned!r}")
        return 1

    # Missing reviewer model MUST fail with literal exit 15 naming the flags
    class _JoinAll:
        def paths(self, *cmd: str) -> set[str]:
            if cmd[:1] == ("diff",):
                return {"src/CfdWorkbench.Core/Program.cs"}
            return tracked

    missing_msgs: list[str] = []
    missing_args = types.SimpleNamespace(
        cont=False, branch="test-branch", author_model="google/gemini-4-neon", review_model=""
    )
    try:
        cj.review_fence(_JoinAll(), missing_args, contract, missing_msgs.append)
    except SystemExit as stop:
        if stop.code != 15:
            print(f"FAIL: missing review_model exited {stop.code}, expected 15")
            return 1
    else:
        print("FAIL: missing review_model was not refused by review_fence")
        return 1
    joined_msg = "\n".join(missing_msgs)
    if "--author-model" not in joined_msg or "--review-model" not in joined_msg:
        print(f"FAIL: missing-model refusal does not name both flags: {joined_msg!r}")
        return 1

    # Distinct vendor models MUST pass
    diff_args = types.SimpleNamespace(
        cont=False, branch="test-branch", author_model="google/gemini-4-neon", review_model="openai/codex"
    )
    note = cj.review_fence(_JoinAll(), diff_args, contract, lambda _m: None)
    if "google/gemini-4-neon" not in note or "openai/codex" not in note:
        print(f"FAIL: review_fence returned unexpected note: {note!r}")
        return 1
    return 0


def oracle_claims_ratchet() -> int:
    spec = importlib.util.spec_from_file_location(
        "prove_ratchet_oracle", str(ROOT / "docs/ai-forward-pack/scripts/prove.py")
    )
    if spec is None or spec.loader is None:
        print("FAIL: could not load prove.py")
        return 1
    prove = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = prove
    spec.loader.exec_module(prove)
    print("cases: 5")
    base_claims = {
        "c1": {"id": "c1", "level": "E1", "fault": {"file": "a.py", "find": "x", "replace": "y"}},
        "c2": {"id": "c2", "level": "E3", "fault": {"file": "b.py", "find": "x", "replace": "y"}},
    }
    base_limits = {"kind": "limits", "known": {}, "unclaimed": 64}
    # 1. Identical register passes
    if prove.ratchet_problems(base_claims, base_limits, base_claims, base_limits, "main"):
        print("FAIL: unchanged claims/limits reported ratchet problem")
        return 1
    # 2. Dropped claim fails naming it
    dropped = prove.ratchet_problems(base_claims, base_limits, {"c1": base_claims["c1"]}, base_limits, "main")
    if not any("c2" in m and "dropped" in m for m in dropped):
        print(f"FAIL: dropped claim c2 was not caught: {dropped!r}")
        return 1
    # 3. Removed planted fault fails naming it
    no_fault = dict(base_claims, c1=dict(base_claims["c1"], fault=None))
    fault_err = prove.ratchet_problems(base_claims, base_limits, no_fault, base_limits, "main")
    if not any("c1" in m and "fault" in m for m in fault_err):
        print(f"FAIL: removed fault on c1 was not caught: {fault_err!r}")
        return 1
    # 4. Raised unclaimed limit fails naming it
    raised = prove.ratchet_problems(base_claims, base_limits, base_claims, {"kind": "limits", "known": {}, "unclaimed": 65}, "main")
    if not any("64 -> 65" in m for m in raised):
        print(f"FAIL: raised unclaimed limit was not caught: {raised!r}")
        return 1
    # 5. Added known exemption fails naming it
    exempted = prove.ratchet_problems(base_claims, base_limits, base_claims, {"kind": "limits", "known": {"refuted": ["c1"]}, "unclaimed": 64}, "main")
    if not any("c1" in m and "known[refuted]" in m for m in exempted):
        print(f"FAIL: added known exemption was not caught: {exempted!r}")
        return 1
    return 0


ORACLES = {
    "hooks": oracle_hooks,
    "arch-citations": oracle_arch_citations,
    "agents-budget": oracle_agents_budget,
    "join-load-bearing": oracle_join_load_bearing,
    "claims-ratchet": oracle_claims_ratchet,
}


def main(argv: list[str] | None = None) -> int:
    args = sys.argv[1:] if argv is None else argv
    if len(args) != 1 or args[0] not in ORACLES:
        print(f"usage: {Path(__file__).name} <{'|'.join(ORACLES)}>", file=sys.stderr)
        return 2
    return ORACLES[args[0]]()


if __name__ == "__main__":
    sys.exit(main())
