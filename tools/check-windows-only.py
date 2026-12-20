#!/usr/bin/env python3
"""check-windows-only.py - the macOS scan (Ruling 310 D1: Windows x64 and ARM64 are the only targets).

    python tools/check-windows-only.py            # exit 1 on unlisted hits or unused entries
    python tools/check-windows-only.py --self-test
    python tools/check-windows-only.py --all      # also print the allowlisted hits with their reasons

Roots: src, tests, tools (every file) and .github/workflows, recursive. tools/spikes is history and is skipped; build output
(bin, obj) and this script's own files are skipped. Tokens (case-insensitive): IsMacOS, OSPlatform.OSX, osx-, macos, darwin,
OnPlatform ... macOS; the whole words Mac and Cmd, case-sensitive; and the command-key glyph. `KeyModifiers.Meta` is not a token: it is also the Windows key.

The allowlist (tools/windows-only-allowlist.txt) is one `path-prefix | reason` per line. A hit is allowed when its path starts with
a listed prefix (`prefix@token` allows only lines that contain that literal token). A line whose reason is "owned by <track>" names another track's path; the owner removes the hit at its own join.
"""
import re
import sys
import tempfile
from pathlib import Path

ROOTS = ("src", "tests", "tools", ".github/workflows")
SKIP_DIRS = {"bin", "obj", "spikes", ".tmp-tests", "node_modules", "packages"}
SKIP_FILES = {"check-windows-only.py", "windows-only-allowlist.txt"}
TOKENS = re.compile(r"(?i:IsMacOS|OSPlatform\.OSX|osx-|macos|darwin|OnPlatform.*macOS)|(?-i:\bMac\b|\bCmd\b)|⌘")


def allowlist(root: Path):
    entries = []
    for line in (root / "tools" / "windows-only-allowlist.txt").read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        prefix, _, reason = line.partition("|")
        prefix, _, only = prefix.strip().partition("@")  # `path@token`: allowed only for lines holding that literal token
        if not reason.strip():
            sys.exit("allowlist line without a reason: " + line)
        entries.append((prefix.strip(), reason.strip(), only.strip()))
    return entries


def files(root: Path):
    for top in ROOTS:
        base = root / top
        if not base.exists():
            continue
        for path in base.rglob("*"):
            if path.is_file() and not (set(path.relative_to(root).parts) & SKIP_DIRS) and path.name not in SKIP_FILES:
                yield path


def scan(root: Path, show_all: bool = False) -> int:
    entries = allowlist(root)
    unused = set(range(len(entries)))
    unlisted, listed = [], []
    for path in files(root):
        rel = path.relative_to(root).as_posix()
        try:
            text = path.read_text(encoding="utf-8")
        except (UnicodeDecodeError, OSError):
            continue
        for number, line in enumerate(text.splitlines(), 1):
            if TOKENS.search(line):
                reason = None
                for index, (prefix, why, only) in enumerate(entries):
                    if rel.startswith(prefix) and only in line:
                        unused.discard(index)  # A hit can satisfy more than one prefix.
                        reason = reason or why
                (listed if reason else unlisted).append((rel, number, line.strip()[:160], reason))
    for rel, number, line, _ in unlisted:
        print(f"MACOS {rel}:{number}: {line}")
    for index in sorted(unused):
        prefix, why, only = entries[index]
        key = f"{prefix}@{only}" if only else prefix
        print(f"UNUSED allowlist entry: {key} | {why}")
    if show_all:
        for rel, number, line, reason in listed:
            print(f"ALLOWED {rel}:{number} [{reason}]: {line}")
    print(f"windows-only scan: {len(unlisted)} unlisted, {len(listed)} allowlisted, {len(unused)} unused")
    return 1 if unlisted or unused else 0


def self_test() -> int:
    with tempfile.TemporaryDirectory() as directory:
        root = Path(directory)
        tools = root / "tools"
        tools.mkdir()
        (tools / "fixture").write_text("Mac\n", encoding="utf-8", newline="\n")
        rules = tools / "windows-only-allowlist.txt"
        matched = "tools/fixture@Mac | fixture\n"
        for text, expected in ((matched, 0), (matched + "tools/unused | stale\n", 1), ("", 1)):
            rules.write_text(text, encoding="utf-8", newline="\n")
            if scan(root) != expected:
                print(f"windows-only self-test failed for {text!r}")
                return 1
    print("windows-only self-test: matched, unused and unlisted cases passed")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    if sys.argv[1:] == ["--self-test"]:
        sys.exit(self_test())
    sys.exit(scan(Path(__file__).resolve().parent.parent, "--all" in sys.argv))
