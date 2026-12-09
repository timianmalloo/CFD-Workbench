#!/usr/bin/env python3
"""FR-028: an ADR's frontmatter status matches the ruling that accepted it.

A ruling accepts an ADR when one line of docs/notes/rulings.md names `ADR-NNNN` and says ACCEPTED or accepted
(Ruling 52: "ACCEPTED: ... ADR-0006, ADR-0007 and ADR-0009"). Such an ADR must say `status: accepted`, or
`status: superseded` when its successor is named: another ADR links to it with `rel: supersedes`, or a ruling line
names it with "supersede". An ADR no ruling accepts is not checked here (acceptance may predate the rulings file).
Non-recursive over docs/adr/*.md (GO14a). Exit 1 with one line per mismatch.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

# cp1252 console guard (pack-doctor.py): print never raises on a non-ASCII path or ruling text.
for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]
ADR_NAME = re.compile(r"^(\d{4})-.*\.md$")
ADR_REF = re.compile(r"\bADR-(\d{4})\b")
ACCEPTED = re.compile(r"\baccepted\b", re.IGNORECASE)
SUPERSEDE = re.compile(r"supersed", re.IGNORECASE)
SENTENCE = re.compile(r"(?<=[.;])\s+")


def frontmatter(path: Path) -> str:
    text = path.read_text(encoding="utf-8")
    if not text.startswith("---"):
        return ""
    end = text.find("\n---", 3)
    return text[3:end] if end > 0 else ""


def field(block: str, name: str) -> str | None:
    match = re.search(rf"^{name}:\s*(.+?)\s*$", block, re.MULTILINE)
    return match.group(1).strip().strip("\"'") if match else None


def main(root: Path = ROOT) -> int:
    adrs = {}
    for path in sorted((root / "docs" / "adr").glob("*.md")):
        match = ADR_NAME.match(path.name)
        if match:
            block = frontmatter(path)
            adrs[match.group(1)] = (path, field(block, "id"), field(block, "status"), block)

    accepted_by: dict[str, list[int]] = {}
    superseded_named: set[str] = set()
    rulings = (root / "docs" / "notes" / "rulings.md").read_text(encoding="utf-8").splitlines()
    for number, line in enumerate(rulings, start=1):
        # A ruling line is often a whole paragraph, so a word counts within its sentence; an "ACCEPTED:" line accepts
        # every ADR it names.
        sentences = [line] if line.startswith("ACCEPTED:") else SENTENCE.split(line)
        for sentence in sentences:
            refs = set(ADR_REF.findall(sentence))
            if ACCEPTED.search(sentence):
                for ref in refs:
                    accepted_by.setdefault(ref, []).append(number)
            if SUPERSEDE.search(sentence):
                superseded_named.update(refs)

    for _, adr_id, _, block in adrs.values():
        for target in re.findall(r"\{\s*to:\s*([\w-]+)\s*,\s*rel:\s*supersedes\s*\}", block):
            for key, (_, other_id, _, _) in adrs.items():
                if other_id == target:
                    superseded_named.add(key)

    failures = []
    for key, (path, _, status, _) in sorted(adrs.items()):
        lines = accepted_by.get(key)
        if not lines:
            continue
        if status == "accepted" or (status == "superseded" and key in superseded_named):
            continue
        why = "superseded but no successor names it" if status == "superseded" else f"status: {status}"
        failures.append(f"ADR-STATUS {path.relative_to(root).as_posix()}: {why}; accepted by docs/notes/rulings.md:{lines[0]}")
    for failure in failures:
        print(failure)
    print(f"ADR status: {len(adrs)} ADRs, {len(accepted_by)} accepted by a ruling, {len(failures)} mismatched", flush=True)
    return 1 if failures else 0


def self_test() -> int:
    """The GO14a guard: `superseded` passes only when a successor names the ADR; `proposed` under acceptance fails."""
    import tempfile

    def case(status: str, successor: bool) -> int:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs" / "adr").mkdir(parents=True)
            (root / "docs" / "notes").mkdir(parents=True)
            (root / "docs" / "adr" / "0001-a.md").write_text(f"---\nid: adr-a\nstatus: {status}\n---\n", encoding="utf-8", newline="\n")
            if successor:
                (root / "docs" / "adr" / "0002-b.md").write_text(
                    "---\nid: adr-b\nstatus: accepted\nlinks:\n  - {to: adr-a, rel: supersedes}\n---\n", encoding="utf-8", newline="\n")
            (root / "docs" / "notes" / "rulings.md").write_text(
                "Long paragraph. ADR-0001 is accepted. A later ADR is accepted after a spike.\n", encoding="utf-8", newline="\n")
            return main(root)

    expected = {("accepted", False): 0, ("proposed", False): 1, ("superseded", False): 1, ("superseded", True): 0}
    wrong = [key for key, code in expected.items() if case(*key) != code]
    print(f"ADR status self-test: {len(expected) - len(wrong)} of {len(expected)} cases as expected {wrong}", flush=True)
    return 1 if wrong else 0


if __name__ == "__main__":
    if sys.argv[1:] == ["--self-test"]:
        sys.exit(self_test())
    sys.exit(main(Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT))
