#!/usr/bin/env python3
"""Reject duplicate managed Claude hook targets, and a host whose write or command guard is not registered here."""
import json
from pathlib import Path
import re
import sys

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass


CONFIGS = (".claude/settings.json", ".grok/hooks/ai-forward.json", ".agents/hooks.json",
           ".github/hooks/ai-forward.json", ".codex/hooks.json")
# GUARD-PROVED-IN-A-FIXTURE-AND-NOT-WIRED-HERE: the harness evals add the write guard to their own test folder, so only
# this check says that the repository registers it. Muse has no hooks.
HOSTS = {"claude": CONFIGS[0], "grok": CONFIGS[1], "agy": CONFIGS[2], "copilot": CONFIGS[3], "codex": CONFIGS[4]}
HOOK_PATH = re.compile(r"(?:docs/ai-forward-pack|tools)/hooks/[\w-]+\.(?:py|sh)")
TOPLEVEL_SAFE = ("git rev-parse --show-toplevel", "git -c alias.aif-hook=!sh aif-hook")


def hook_target(cmd):
    """Identify the managed/project hook target script from either the rev-108 launcher or a direct path."""
    m = re.search(r"docs/ai-forward-pack/hooks/run-hook\.sh(?:\s+\"\$@\"'\s+aif-hook)?\s+(\S+)", cmd)
    if m:
        return m.group(1)
    m = HOOK_PATH.search(cmd)
    return m.group() if m else None


def command_strings(node):
    """Every string under a hook-command key, in any of the four harness shapes."""
    if isinstance(node, dict):
        for key, value in node.items():
            if key in ("command", "bash", "powershell") and isinstance(value, str):
                yield value
            else:
                yield from command_strings(value)
    elif isinstance(node, list):
        for item in node:
            yield from command_strings(item)


def bare_relative_commands(root):
    """HOOK-CWD-RELATIVE: a hook command must still find its script after the shell cwd moves
    into a subdirectory, either via the git `!` alias launcher (runs from toplevel) or an explicit
    `git rev-parse --show-toplevel` fallback."""
    bad = []
    for name in CONFIGS:
        data = json.loads((root / name).read_text(encoding="utf-8"))
        for cmd in command_strings(data):
            if HOOK_PATH.search(cmd) and not any(tok in cmd for tok in TOPLEVEL_SAFE):
                bad.append((name, cmd))
    return bad


def missing_guards(root):
    """(host, guard) for each guard that the host's event before a tool call does not run."""
    missing = []
    for host, name in HOSTS.items():
        path = root / name
        data = json.loads(path.read_text(encoding="utf-8")) if path.is_file() else {}
        event = "preToolUse" if host == "copilot" else "PreToolUse"
        sections = [s for s in data.values() if isinstance(s, dict) and s.get("enabled", True)]
        commands = [c for s in sections for c in command_strings(s.get(event, []))]
        for guard in ("coord-core.py hook --host " + host, "dispatch.py --host " + host + " --event " + event):
            if not any(c.endswith(guard) for c in commands):
                missing.append((host, guard))
    return missing


def main():
    root = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1]
    missing = missing_guards(root)
    if missing:
        raise SystemExit("Guards not registered in this repository: " + repr(missing))
    bare = bare_relative_commands(root)
    if bare:
        raise SystemExit("HOOK-CWD-RELATIVE: hook commands without the git-toplevel fallback: " + repr(bare))
    settings = json.loads((root / ".claude/settings.json").read_text(encoding="utf-8"))
    seen = set()
    duplicates = []
    for event, groups in settings.get("hooks", {}).items():
        for group in groups:
            for hook in group.get("hooks", []):
                target = hook_target(hook.get("command", ""))
                if not target:
                    continue
                key = (event, group.get("matcher", ""), target)
                if key in seen:
                    duplicates.append(key)
                seen.add(key)
    if duplicates:
        raise SystemExit("Duplicate managed hook targets: " + repr(duplicates))
    if not seen:
        raise SystemExit("No managed Claude hooks inspected")
    print(f"Managed Claude hooks: {len(seen)} unique event/matcher/target entries")


if __name__ == "__main__":
    main()
