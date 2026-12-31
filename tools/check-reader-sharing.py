#!/usr/bin/env python3
"""READER-SHARE guard: a product reader opens a user file with delete sharing.

On Windows a reader opened with FileShare.Read (or by File.ReadAll*, File.OpenRead, File.OpenText, which share
Read only) blocks a concurrent POSIX-style replace of the file (NativeFailure Win32 32, NTSTATUS 0xC0000043,
Ruling 145 (1)). A FILE_SHARE_READ|FILE_SHARE_DELETE reader keeps its old bytes while the replace succeeds.

Fails any src/**/*.cs line that
  * names `FileShare.Read` not followed by `| FileShare.Delete` (FileShare.ReadWrite and
    FileShare.ReadWrite|Delete are different tokens and never match), or
  * calls File.ReadAllBytes / ReadAllText / ReadAllLines / ReadLines (and the Async forms), File.OpenRead or File.OpenText.
The fix is one shared opener, CfdWorkbench.Persistence.UserFile.OpenRead.

Readers vs writers: a FileShare.Read hit is skipped when its statement (the line through the first line ending in
`;`, at most 6 lines) opens for writing -- it names FileAccess.Write or FileMode.Append/Create/CreateNew/Truncate and
does not name FileAccess.Read. A File.Read* / OpenRead / OpenText call is always a reader. Comment lines are skipped.

Ring: fast (every push), run from tools/check-docs.py. Cost: one pass over src/**/*.cs, 0.3 s wall measured
(docs/proof/wsf/red-first.md); the PowerShell pass is in docs/proof/rsx/red-first.md.

PowerShell (Ruling 229, sibling of the same class): docs/proof/**/*.ps1 and tools/**/*.ps1 are scanned too.
Rule chosen: the writer is not decidable statically, so a default-share read is flagged when its path is "live".
Read shapes: [IO.File]::ReadAllText/ReadAllLines/ReadAllBytes/OpenRead/OpenText, [IO.File]::Open(...) without a
FileShare token, and Get-Content. A read is "live" when its line, or the line that assigns a variable it uses,
names a live directory (word "live", any case) or a *.jsonl file. FileStream readers are never flagged (they
choose sharing explicitly). Allow-marker on the same or the previous line: `# reader-share: reviewed <ruling>`.
Enforced now, with hash-pinned grandfathering (Ruling 229): the 7 frozen B1/B2 hits that remain are listed in
PS_GRANDFATHERED by path plus SHA-256 of the exact line text. A listed line is exempt only while byte-identical and
prints `READER-SHARE grandfathered <path>:<line> (Ruling 229)`; a new hit or a changed listed line fails at once.
Chosen over a date or markers because the B1/B2 scripts are delivered proofs that are never edited (a date would turn
main red over frozen evidence; a marker would edit frozen bytes). The F1 repair changes its lines, so they leave the list.

Usage: check-reader-sharing.py [--self-test] [--root DIR] [--no-grandfather]  (--no-grandfather: audit, fail every PowerShell hit)
"""
from __future__ import annotations

import hashlib
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "docs" / "ai-forward-pack" / "scripts"))
import coord_rulings  # noqa: E402  (the one definition of the register)

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

SHARE_READ = re.compile(r"\bFileShare\.Read\b(?!\s*\|\s*FileShare\.Delete\b)")
READ_CALL = re.compile(r"\bFile\.(?:ReadAll(?:Bytes|Text|Lines)(?:Async)?|ReadLines|OpenRead|OpenText)\b")
WRITE_MODE = re.compile(r"\bFileAccess\.Write\b|\bFileMode\.(?:Append|Create|CreateNew|Truncate)\b")
READ_ACCESS = re.compile(r"\bFileAccess\.Read\b")
STATEMENT_LINES = 6

# Ruling 229 grandfathering: (path, SHA-256 of the exact line text, EOL excluded). A pinned line is exempt only while
# byte-identical; a changed line or a new hit fails. Delivered B1/B2 proofs are never edited, so their seven
# entries stay. The repaired F1 Invoke-Preflight.ps1 reads now pass with explicit ReadWrite|Delete sharing.
PS_GRANDFATHERED = {
    ("docs/proof/win-gpu-b1/capture.ps1", "5b4659c6aa84064f8b892ef62cee1fa3737c33101e1080a809933ae6873c41a7"),  # :75
    ("docs/proof/win-gpu-b1/capture.ps1", "2a1bea9cbfffb5913042cf0078fb77991e1f09b23165b24b6b3efa242e862b67"),  # :92
    ("docs/proof/win-gpu-b1/wait-observer.ps1", "5b4659c6aa84064f8b892ef62cee1fa3737c33101e1080a809933ae6873c41a7"),  # :24
    ("docs/proof/win-gpu-b1/wait-observer.ps1", "50b2a5df19a08af56e91006f03dcc89c663d228895f5f2335cf54828d4303a3d"),  # :41
    ("docs/proof/win-gpu-b2/capture-completed-install.ps1", "5b4659c6aa84064f8b892ef62cee1fa3737c33101e1080a809933ae6873c41a7"),  # :83
    ("docs/proof/win-gpu-b2/capture-install.ps1", "5b4659c6aa84064f8b892ef62cee1fa3737c33101e1080a809933ae6873c41a7"),  # :75
    ("docs/proof/win-gpu-b2/capture-install.ps1", "2a1bea9cbfffb5913042cf0078fb77991e1f09b23165b24b6b3efa242e862b67"),  # :131
}
PS_READ = re.compile(
    r"\[(?:System\.)?IO\.File\]::(?:ReadAll(?:Text|Lines|Bytes)|OpenRead|OpenText)\b"
    r"|\[(?:System\.)?IO\.File\]::Open\((?![^)]*FileShare)"
    r"|\bGet-Content\b", re.IGNORECASE)
PS_LIVE = re.compile(r"\blive\b|\.jsonl\b", re.IGNORECASE)
PS_ASSIGN = re.compile(r"^\s*(\$[\w:]+)\s*=(.*)$")
PS_VAR = re.compile(r"\$[\w:]+")
PS_MARKER = re.compile(r"#\s*reader-share:\s*reviewed\s+\S+", re.IGNORECASE)
# C# (T9, coordinator grant 2026-12-16): `// reader-share: reviewed Ruling <n>` on the hit's line or the line before, where
# Ruling <n> is a heading in the ruling register and (file, n) is in CS_MARKER_ALLOWED. One line carries it: SetupExecutor.HoldAgainstWrites (Ruling 340), which
# refuses writes and deletes to the checked WSL image through the import on purpose.
CS_MARKER = re.compile(r"//\s*reader-share:\s*reviewed\s+Ruling\s+(\d+)\b")
# The reviewed (file, ruling) pairs, each allowed exactly one marker. A marker elsewhere, or a second one, fails until reviewed.
CS_MARKER_ALLOWED = {("src/CfdWorkbench.Analysis/SolverSetup/SetupExecutor.cs", 340)}


def cs_marker_failures(markers: dict[str, list[tuple[int, int]]],
                       allowed: set[tuple[str, int]] | None = None) -> list[tuple[str, int, str]]:
    """Markers (file -> [(line, ruling)]) outside the allowlist, or more than one for an allowed pair."""
    allowed = CS_MARKER_ALLOWED if allowed is None else allowed
    failures = []
    for rel, found in markers.items():
        for number, ruling in found:
            if (rel, ruling) not in allowed:
                failures.append((rel, number, f"marker: Ruling {ruling} is not a reviewed (file, ruling) pair"))
        for ruling in {r for _, r in found}:
            lines = [n for n, r in found if r == ruling]
            if (rel, ruling) in allowed and len(lines) > 1:
                failures.append((rel, lines[1], f"marker: {len(lines)} markers for Ruling {ruling}; one is reviewed"))
    return failures


def cs_markers(text: str) -> list[tuple[int, int]]:
    """(1-based line, ruling) of every C# marker in the text."""
    return [(i + 1, int(m.group(1))) for i, line in enumerate(text.splitlines()) if (m := CS_MARKER.search(line))]


def known_rulings(root: Path) -> set[int]:
    """The ruling numbers over every volume; empty when there is no register (every marker then fails)."""
    return {entry.number for entry in coord_rulings.rulings(root)}


def _cs_marked(lines: list[str], i: int, rulings: set[int], rel: str, allowed: set[tuple[str, int]]) -> bool:
    for line in (lines[i], lines[i - 1] if i > 0 else ""):
        m = CS_MARKER.search(line)
        if m and int(m.group(1)) in rulings and (rel, int(m.group(1))) in allowed:
            return True
    return False


def _statement(lines: list[str], i: int) -> str:
    chunk = []
    for line in lines[i:i + STATEMENT_LINES]:
        chunk.append(line)
        if line.rstrip().endswith(";"):
            break
    return " ".join(chunk)


def scan_text(text: str, rulings: set[int] | None = None, rel: str = "",
              allowed: set[tuple[str, int]] | None = None) -> list[tuple[int, str]]:
    """Return (1-based line, source line) for each offending line not marked with a known ruling."""
    lines = text.splitlines()
    rulings = rulings or set()
    allowed = CS_MARKER_ALLOWED if allowed is None else allowed
    hits = []
    for i, line in enumerate(lines):
        if line.lstrip().startswith("//"):
            continue
        code = line.split("//", 1)[0]
        if READ_CALL.search(code):
            hits.append((i + 1, line.strip()))
        elif SHARE_READ.search(code):
            stmt = _statement(lines, i)
            if WRITE_MODE.search(stmt) and not READ_ACCESS.search(stmt):
                continue
            if _cs_marked(lines, i, rulings, rel, allowed):
                continue
            hits.append((i + 1, line.strip()))
    return hits


def scan_ps_text(text: str) -> list[tuple[int, str]]:
    """Return (1-based line, source line) for each live default-share PowerShell read."""
    lines = text.splitlines()
    live_vars: set[str] = set()
    hits = []
    for i, line in enumerate(lines):
        if line.lstrip().startswith("#"):
            continue
        m = PS_ASSIGN.match(line)
        if m and PS_LIVE.search(m.group(2)):
            live_vars.add(m.group(1).lower())
        if not PS_READ.search(line):
            continue
        if PS_MARKER.search(line) or (i > 0 and PS_MARKER.search(lines[i - 1])):
            continue
        used = {v.lower() for v in PS_VAR.findall(line)}
        if PS_LIVE.search(line) or used & live_vars:
            hits.append((i + 1, line.rstrip("\r\n")))
    return hits


def scan_ps_tree(root: Path) -> dict[str, list[tuple[int, str]]]:
    found = {}
    for sub in ("docs/proof", "tools"):
        for path in sorted((root / sub).rglob("*.ps1")):
            hits = scan_ps_text(path.read_text(encoding="utf-8", errors="replace"))
            if hits:
                found[path.relative_to(root).as_posix()] = hits
    return found


def ps_split(found: dict[str, list[tuple[int, str]]], pinned: set[tuple[str, str]] | None = None,
             audit: bool = False) -> tuple[list[tuple[str, int, str]], list[tuple[str, int, str]]]:
    """(grandfathered, failing) hits. A hit is grandfathered only while its line text hashes to a pinned entry."""
    pinned = PS_GRANDFATHERED if pinned is None else pinned
    grandfathered, failing = [], []
    for rel, hits in found.items():
        for number, line in hits:
            key = (rel, hashlib.sha256(line.encode("utf-8")).hexdigest())
            (grandfathered if key in pinned and not audit else failing).append((rel, number, line))
    return grandfathered, failing


def scan_tree(root: Path) -> dict[str, list[tuple[int, str]]]:
    found = {}
    markers = {}
    rulings = known_rulings(root)
    for path in sorted((root / "src").rglob("*.cs")):
        if any(part in ("bin", "obj") for part in path.parts):
            continue
        rel = path.relative_to(root).as_posix()
        text = path.read_text(encoding="utf-8", errors="replace")
        hits = scan_text(text, rulings, rel)
        if hits:
            found[rel] = hits
        if marks := cs_markers(text):
            markers[rel] = marks
    for rel, number, why in cs_marker_failures(markers):
        found.setdefault(rel, []).append((number, why))
    return found


def self_test() -> int:
    offenders = {
        "share-read": "using var s = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read);",
        "share-read-multiline": "await using var s = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read,\n    bufferSize: 8192);",
        "share-read-then-other": "new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Write);",
        "read-all-bytes": "var b = File.ReadAllBytes(p);",
        "read-all-bytes-async": "var b = await File.ReadAllBytesAsync(p);",
        "read-all-text": "var t = File.ReadAllText(p);",
        "read-all-lines": "var t = File.ReadAllLines(p);",
        "open-read": "using var s = File.OpenRead(p);",
        "open-text": "using var s = File.OpenText(p);",
    }
    clean = {
        "read-delete": "new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);",
        "read-delete-spaced": "new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read|FileShare.Delete)",
        "readwrite-append-writer": "new FileStream(p, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);",
        "share-read-writer": "using var s = new FileStream(p, FileMode.Create, FileAccess.Write, FileShare.Read);",
        "share-read-writer-multiline": "using var s = new FileStream(p, FileMode.Append,\n    FileAccess.Write, FileShare.Read);",
        "comment": "// File.ReadAllBytes(p) shares Read only; FileShare.Read",
        "write-all": "File.WriteAllBytes(p, b);",
        "trailing-comment": "var x = 1; // File.ReadAllText(p)",
    }
    ps_offenders = {
        "ps-readalltext-var": "$events = Join-Path $Live 'x-events.jsonl'\n$raw = [IO.File]::ReadAllText($events)",
        "ps-get-content-live": "$s = Get-Content -LiteralPath (Join-Path $Live 'state.json') -Raw",
        "ps-open-default": "$f = [System.IO.File]::Open('C:\\a\\events.jsonl', 'Open')",
    }
    ps_clean = {
        "ps-filestream-share": "$f = New-Object IO.FileStream($p, 'Open', 'Read', 'ReadWrite,Delete') # events.jsonl live",
        "ps-open-share": "$f = [IO.File]::Open($p, 'Open', 'Read', [IO.FileShare]'ReadWrite,Delete') # live",
        "ps-marked-same-line": "$r = [IO.File]::ReadAllText($live)  # reader-share: reviewed Ruling 229",
        "ps-marked-prev-line": "# reader-share: reviewed Ruling 229\n$r = Get-Content $env:LIVE\\events.jsonl",
        "ps-not-live": "$r = [IO.File]::ReadAllText($config)",
        "ps-comment": "# $r = [IO.File]::ReadAllText($live\\events.jsonl)",
    }
    bad = 0
    line = "$raw = [IO.File]::ReadAllText($events)"
    pinned = {("a.ps1", hashlib.sha256(line.encode()).hexdigest())}
    cases = {
        "grandfathered line passes": ({"a.ps1": [(3, line)]}, 1, 0),
        "same path, one character changed fails": ({"a.ps1": [(3, line + " ")]}, 0, 1),
        "new offender in another file fails": ({"b.ps1": [(3, line)]}, 0, 1),
    }
    for label, (hits, want_g, want_f) in cases.items():
        g, f = ps_split(hits, pinned=pinned)
        if (len(g), len(f)) != (want_g, want_f):
            print(f"SELF-TEST FAIL: grandfathering: {label}: got {len(g)} grandfathered, {len(f)} failing")
            bad += 1
    if ps_split({"a.ps1": [(3, line)]}, pinned=pinned, audit=True)[1] == []:
        print("SELF-TEST FAIL: --no-grandfather did not fail a pinned line")
        bad += 1
    for label, text in ps_offenders.items():
        if not scan_ps_text(text):
            print(f"SELF-TEST FAIL: PowerShell offender not caught: {label}")
            bad += 1
    for label, text in ps_clean.items():
        if scan_ps_text(text):
            print(f"SELF-TEST FAIL: PowerShell clean text flagged: {label}: {scan_ps_text(text)}")
            bad += 1
    hold = "using var held = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read);"
    held_in = "src/CfdWorkbench.Analysis/SolverSetup/SetupExecutor.cs"
    marked = {
        "cs-unmarked-offender-fails": (hold, True),
        "cs-marked-same-line-passes": (hold + " // reader-share: reviewed Ruling 340", False),
        "cs-marked-prev-line-passes": ("// reader-share: reviewed Ruling 340\n" + hold, False),
        "cs-marker-without-ruling-fails": (hold + " // reader-share: reviewed", True),
        "cs-marker-with-other-word-fails": (hold + " // reader-share: reviewed by me", True),
        "cs-marker-unknown-ruling-fails": (hold + " // reader-share: reviewed Ruling 99999", True),
        "cs-marker-two-lines-up-fails": ("// reader-share: reviewed Ruling 340\nvar x = 1;\n" + hold, True),
    }
    for label, (text, want_hit) in marked.items():
        if bool(scan_text(text, rulings={340}, rel=held_in)) != want_hit:
            print(f"SELF-TEST FAIL: C# marker: {label}: {scan_text(text, rulings={340}, rel=held_in)}")
            bad += 1
    marked_text = hold + " // reader-share: reviewed Ruling 340"
    if not scan_text(marked_text, rulings={340}, rel="src/Other.cs"):
        print("SELF-TEST FAIL: C# marker: cs-marker-in-a-file-not-allowed-fails: it passed")
        bad += 1
    allowlist_cases = {
        "cs-one-marker-in-the-allowed-file-passes": ({held_in: [(916, 340)]}, False),
        "cs-second-marker-in-the-allowed-file-fails": ({held_in: [(916, 340), (950, 340)]}, True),
        "cs-marker-in-another-file-fails": ({held_in: [(916, 340)], "src/Other.cs": [(3, 340)]}, True),
        "cs-allowed-file-other-ruling-fails": ({held_in: [(916, 229)]}, True),
    }
    for label, (markers, want_fail) in allowlist_cases.items():
        if bool(cs_marker_failures(markers)) != want_fail:
            print(f"SELF-TEST FAIL: C# marker allowlist: {label}: {cs_marker_failures(markers)}")
            bad += 1
    for label, text in offenders.items():
        if not scan_text(text):
            print(f"SELF-TEST FAIL: offender not caught: {label}")
            bad += 1
    for label, text in clean.items():
        if scan_text(text):
            print(f"SELF-TEST FAIL: clean text flagged: {label}: {scan_text(text)}")
            bad += 1
    if not bad:
        print(f"READER-SHARE self-test ok: {len(offenders)}+{len(ps_offenders)}ps offenders caught, "
              f"{len(clean)}+{len(ps_clean)}ps clean passed")
    return 1 if bad else 0


def main(argv: list[str]) -> int:
    if "--self-test" in argv:
        return self_test()
    root = Path(argv[argv.index("--root") + 1]) if "--root" in argv else Path(__file__).resolve().parent.parent
    try:
        found = scan_tree(root)
    except coord_rulings.RegisterError as exc:
        print(f"READER-SHARE {exc}")
        return 1
    for rel, hits in found.items():
        for number, line in hits:
            print(f"READER-SHARE: {rel}:{number}: {line}")
    grandfathered, failing = ps_split(scan_ps_tree(root), audit="--no-grandfather" in argv)
    for rel, number, _ in grandfathered:
        print(f"READER-SHARE grandfathered {rel}:{number} (Ruling 229)")
    for rel, number, line in failing:
        print(f"READER-SHARE-PS FAIL: {rel}:{number}: {line.strip()}")
    if failing:
        print("READER-SHARE-PS FAIL: open live files with FileStream(..., FileShare.ReadWrite|Delete), "
              "or mark a reviewed read with `# reader-share: reviewed <ruling>`")
    if found:
        print("READER-SHARE FAIL: open user files with CfdWorkbench.Persistence.UserFile.OpenRead "
              "(FileShare.Read | FileShare.Delete)")
        return 1
    if failing:
        return 1
    print("READER-SHARE ok: 0 readers without delete sharing")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
