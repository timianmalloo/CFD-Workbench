#!/usr/bin/env python3
"""FR-020 copy lint (W4 track E item 6; Ruling 311 Q1).

Two rules, each red on its planted shape in --self-test:
1. User-visible copy carries no internal id and no jargon. The scan reads every string literal in the Desktop assembly's copy
   classes (src/CfdWorkbench.Desktop/**/*Copy.cs, comments excluded) and every user-visible XAML attribute (Text, Content,
   Watermark, ToolTip.Tip, Header, Title) in src/CfdWorkbench.Desktop/**/*.axaml. It fails on the requirement-id shape
   \\b[A-Z]{2,}-\\d (AI-04, COMMIT-01, ANA-19) and on the jargon list below. Tokens that are words a user knows (UTF-8) are
   allowed by name with a reason.
2. DESIGN.md's copy table has no duplicate COPY id: each '| COPY-<n> |' row id appears once.

usage: python tools/check-copy-ids.py [--self-test]
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DESKTOP = ROOT / "src" / "CfdWorkbench.Desktop"
DESIGN = ROOT / "DESIGN.md"

INTERNAL_ID_TOKEN = re.compile(r"\b[A-Z]{2,}-\d[A-Za-z0-9-]*")
# Jargon a user should never read (forensic review rev1, FR-020): internal process names and implementation terms.
JARGON = ("Grill-Me", "Accepted source bytes")
# Tokens of the id shape that are ordinary words for a user, each with its reason.
ALLOWED_TOKENS = {
    "UTF-8": "the text encoding a user sees in the payload size line; not an internal id",
    "SHA-256": "the payload hash a user sees in the consent preview; a standard name, not an internal id",
}
# A hit in a file another track owns, reported as PENDING (not failing) while its seam request is open. Each entry names the
# owner and the request; the owner deletes the entry at that track's join, when the line is reworded.
OWNER_PENDING = {
    ("src/CfdWorkbench.Desktop/Assistant/AssistantSettingsDialog.axaml", "AI-06"):
        "track F owns the settings dialog; seam request req-01M9CFR6K3Y9JGS0AAYA2JBTPE",
}
STRING_LITERAL = re.compile(r'\$?@?"(?:[^"\\\n]|\\.)*"')
XAML_COPY_ATTRIBUTE = re.compile(r'(?<![\w.])(Text|Content|Watermark|ToolTip\.Tip|Header|Title)="([^"]*)"')
COPY_ROW = re.compile(r"^\| (COPY-\d+) \|", re.MULTILINE)


def code_part(line):
    """The line without a // comment (a // inside a string literal is kept)."""
    stripped = line.lstrip()
    if stripped.startswith("//"):
        return ""
    out, in_string = [], False
    i = 0
    while i < len(line):
        ch = line[i]
        if ch == '"' and (i == 0 or line[i - 1] != "\\"):
            in_string = not in_string
        if not in_string and line.startswith("//", i):
            break
        out.append(ch)
        i += 1
    return "".join(out)


def offences(text):
    """The internal ids and jargon in one piece of copy, after removing the allowed tokens."""
    for token in ALLOWED_TOKENS:
        text = text.replace(token, "")
    found = [m.group(0) for m in INTERNAL_ID_TOKEN.finditer(text)]
    found += [term for term in JARGON if term.lower() in text.lower()]
    return found


def scan_copy(files):
    hits = []
    for path in files:
        lines = path.read_text(encoding="utf-8").splitlines()
        if path.suffix == ".cs":
            for number, line in enumerate(lines, 1):
                for literal in STRING_LITERAL.findall(code_part(line)):
                    for offence in offences(literal):
                        hits.append((path, number, offence, literal))
        else:
            for number, line in enumerate(lines, 1):
                for _, value in XAML_COPY_ATTRIBUTE.findall(line):
                    for offence in offences(value):
                        hits.append((path, number, offence, value))
    return hits


def duplicate_copy_ids(design_text):
    seen, duplicates = set(), []
    for copy_id in COPY_ROW.findall(design_text):
        if copy_id in seen:
            duplicates.append(copy_id)
        seen.add(copy_id)
    return duplicates


def copy_files():
    return sorted(DESKTOP.rglob("*Copy.cs")) + sorted(p for p in DESKTOP.rglob("*.axaml") if "bin" not in p.parts and "obj" not in p.parts)


def self_test():
    import tempfile
    with tempfile.TemporaryDirectory() as tmp:
        planted_cs = Path(tmp) / "PlantedCopy.cs"
        planted_cs.write_text(
            '// COPY-001 a comment id is not copy\n'
            'public const string A = "Preview redacted payload (AI-04)";\n'
            'public const string B = "Payload: 12 bytes (UTF-8)";\n'
            'public const string C = "Run the Grill-Me pass";\n', encoding="utf-8", newline="\n")
        planted_axaml = Path(tmp) / "Planted.axaml"
        planted_axaml.write_text(
            '<TextBlock x:Name="AI-07Name" Text="Candidate provenance (COMMIT-01)" />\n'
            '<TextBlock Text="Accepted source bytes" />\n'
            '<TextBlock Text="Plain words" />\n', encoding="utf-8", newline="\n")
        hits = scan_copy([planted_cs, planted_axaml])
        lines = sorted((p.name, n) for p, n, _, _ in hits)
        expected = [("Planted.axaml", 1), ("Planted.axaml", 2), ("PlantedCopy.cs", 2), ("PlantedCopy.cs", 4)]
        if lines != expected:
            raise SystemExit(f"check-copy-ids self-test: expected hits {expected}, got {lines}")
    duplicates = duplicate_copy_ids("| COPY-1 | a |\n| COPY-2 | b |\n| COPY-1 | c |\n")
    if duplicates != ["COPY-1"]:
        raise SystemExit(f"check-copy-ids self-test: expected the duplicate COPY-1, got {duplicates}")
    print("check-copy-ids self-test OK")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if "--self-test" in sys.argv[1:]:
        self_test()
        return 0
    status = 0
    hits = []
    for path, number, offence, text in scan_copy(copy_files()):
        relative = path.relative_to(ROOT).as_posix()
        if (relative, offence) in OWNER_PENDING:
            print(f"PENDING {relative}:{number}: {offence} ({OWNER_PENDING[(relative, offence)]})")
            continue
        hits.append(path)
        print(f"COPY-ID {relative}:{number}: {offence} in {text[:90]}")
    duplicates = duplicate_copy_ids(DESIGN.read_text(encoding="utf-8"))
    for copy_id in duplicates:
        print(f"COPY-DUPLICATE DESIGN.md: {copy_id} has more than one row")
    if hits or duplicates:
        status = 1
    print(f"copy ids: {len(hits)} internal id or jargon hit(s) in user copy, {len(duplicates)} duplicate COPY id(s)")
    return status


if __name__ == "__main__":
    sys.exit(main())
