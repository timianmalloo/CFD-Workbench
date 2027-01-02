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
    print("cases: 14")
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


def oracle_join_load_bearing() -> int:
    contract_path = ROOT / "docs/coordination/join.json"
    contract = json.loads(contract_path.read_text(encoding="utf-8"))
    patterns = contract.get("load_bearing") or []
    print("cases: 2")
    if not isinstance(patterns, list) or not patterns:
        print("FAIL: docs/coordination/join.json has no load_bearing patterns")
        return 1
    for required in ("src/**", "tools/**"):
        if required not in patterns:
            print(f"FAIL: docs/coordination/join.json load_bearing omits {required}")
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

    class _FakeJoin:
        def paths(self, *cmd: str) -> set[str]:
            if cmd[:1] == ("diff",):
                return {"src/CfdWorkbench.Core/Program.cs"}
            return {
                "src/CfdWorkbench.Core/Program.cs",
                "docs/specs/foildsl.md",
                "docs/adr/0003-application-stack.md",
                "docs/architecture/application.md",
                "tools/check-docs.py",
            }

    fake = _FakeJoin()
    # Case 1: same author and review model MUST fail with EXIT_REVIEW (15)
    same_args = types.SimpleNamespace(
        cont=False, branch="test-branch", author_model="google/gemini-4-neon", review_model="google/gemini-4-neon"
    )
    try:
        cj.review_fence(fake, same_args, contract, lambda _m: None)
    except SystemExit as stop:
        if stop.code != cj.EXIT_REVIEW:
            print(f"FAIL: same-model review exited {stop.code}, expected {cj.EXIT_REVIEW}")
            return 1
    else:
        print("FAIL: same-model review was not refused by review_fence")
        return 1

    # Case 2: distinct vendor models MUST pass
    diff_args = types.SimpleNamespace(
        cont=False, branch="test-branch", author_model="google/gemini-4-neon", review_model="openai/codex"
    )
    note = cj.review_fence(fake, diff_args, contract, lambda _m: None)
    if "google/gemini-4-neon" not in note or "openai/codex" not in note:
        print(f"FAIL: review_fence returned unexpected note: {note!r}")
        return 1
    return 0


ORACLES = {
    "hooks": oracle_hooks,
    "arch-citations": oracle_arch_citations,
    "agents-budget": oracle_agents_budget,
    "join-load-bearing": oracle_join_load_bearing,
}


def main(argv: list[str] | None = None) -> int:
    args = sys.argv[1:] if argv is None else argv
    if len(args) != 1 or args[0] not in ORACLES:
        print(f"usage: {Path(__file__).name} <{'|'.join(ORACLES)}>", file=sys.stderr)
        return 2
    return ORACLES[args[0]]()


if __name__ == "__main__":
    sys.exit(main())
