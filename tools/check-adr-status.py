#!/usr/bin/env python3
"""FR-028: an ADR's frontmatter status matches the ruling that accepted it.

A sentence of the ruling register (every volume, in order) that names `ADR-NNNN` and says accepted is a decision on that ADR: it withholds
when it says "not accepted", else it accepts. The last such sentence in register order decides (Ruling 387). A line
that starts with "ACCEPTED:" accepts every ADR it names (Ruling 52: "ACCEPTED: ... ADR-0006, ADR-0007 and ADR-0009").
An accepted ADR must say `status: accepted`, or `status: superseded` when its successor is named: another ADR links to
it with `rel: supersedes`, or a ruling sentence names it with "supersede". A withheld ADR must not say
`status: accepted`: only a ruling whose commit also changes the status takes an acceptance back (Ruling 388). An ADR
that no ruling names so is not checked here (acceptance may predate the rulings file).
`--text <file>` reads the text of a ruling (its title line too) as if it stood at the end of the register, and prints
how the gate will read each ADR; it exits 1 when the text accepts an ADR that the tree does not show as accepted,
withholds one that the tree shows as accepted, or decides on an ADR with no file.
FR-055: once ADR-0014 is accepted, AGENTS.md and docs/adr/*.md must not call the backend unselected.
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
sys.path.insert(0, str(ROOT / "docs" / "ai-forward-pack" / "scripts"))
import coord_rulings  # noqa: E402  (the one definition of the register)
ADR_NAME = re.compile(r"^(\d{4})-.*\.md$")
ADR_REF = re.compile(r"\bADR-(\d{4})\b")
ACCEPTED = re.compile(r"\baccepted\b", re.IGNORECASE)
WITHHELD = re.compile(r"\bnot\s+accepted\b", re.IGNORECASE)
SUPERSEDE = re.compile(r"supersed", re.IGNORECASE)
SENTENCE = re.compile(r"(?<=[.;])\s+")
UNSELECTED_BACKEND = re.compile(
    r"\bbackend\s+(?:(?:remains|is)\s+)?unselected\b"
    r"|\bno\s+simulation\s+backend(?:\s+or\s+export\s+geometry\s+kernel)?\s+is\s+selected\b",
    re.IGNORECASE,
)


def frontmatter(path: Path) -> str:
    text = path.read_text(encoding="utf-8")
    if not text.startswith("---"):
        return ""
    end = text.find("\n---", 3)
    return text[3:end] if end > 0 else ""


def field(block: str, name: str) -> str | None:
    match = re.search(rf"^{name}:\s*(.+?)\s*$", block, re.MULTILINE)
    return match.group(1).strip().strip("\"'") if match else None


def read_sentences(text: str) -> tuple[dict[str, tuple[int, bool]], set[str]]:
    """Per ADR, the line of the last sentence that decides on it and whether it accepts; and the ADRs named superseded."""
    decided: dict[str, tuple[int, bool]] = {}
    superseded: set[str] = set()
    for number, line in enumerate(text.splitlines(), start=1):
        # A ruling line is often a whole paragraph, so a word counts within its sentence; an "ACCEPTED:" line accepts
        # every ADR it names.
        whole = line.startswith("ACCEPTED:")
        for sentence in [line] if whole else SENTENCE.split(line):
            refs = set(ADR_REF.findall(sentence))
            if ACCEPTED.search(sentence):
                accepts = whole or not WITHHELD.search(sentence)
                decided.update(dict.fromkeys(refs, (number, accepts)))
            if SUPERSEDE.search(sentence):
                superseded.update(refs)
    return decided, superseded


def read_tree(root: Path) -> tuple[dict[str, tuple[Path, str | None]], dict[str, tuple[str, int, bool]], set[str]]:
    """The ADRs by number with their status, the register's decisions, and the ADRs whose successor is named."""
    adrs, ids, targets = {}, {}, set()
    for path in sorted((root / "docs" / "adr").glob("*.md")):
        match = ADR_NAME.match(path.name)
        if match:
            block = frontmatter(path)
            adrs[match.group(1)] = (path, field(block, "status"))
            ids[match.group(1)] = field(block, "id")
            targets.update(re.findall(r"\{\s*to:\s*([\w-]+)\s*,\s*rel:\s*supersedes\s*\}", block))
    volumes = coord_rulings.volumes(root)
    if not volumes:
        raise coord_rulings.RegisterError("RULINGS-VOLUME-MISSING",
                                          f"{coord_rulings.REGISTER_REL.as_posix()} does not exist")
    decided, superseded = {}, set()
    for volume in volumes:  # the order of the volumes is the order of the register: the last sentence decides
        sentences, named = read_sentences(volume.text)
        decided.update({key: (volume.rel, *decision) for key, decision in sentences.items()})
        superseded |= named
    superseded.update(key for key, adr_id in ids.items() if adr_id in targets)
    return adrs, decided, superseded


def status_error(status: str | None, successor_named: bool, accepts: bool) -> str | None:
    """Why the status of an ADR contradicts the sentence that accepts or withholds it, or None when it does not."""
    if not accepts:
        return "status: accepted" if status == "accepted" else None
    if status == "accepted" or (status == "superseded" and successor_named):
        return None
    return "superseded but no successor names it" if status == "superseded" else f"status: {status}"


def main(root: Path = ROOT) -> int:
    adrs, decided, superseded = read_tree(root)
    failures = []
    if "0014" in adrs and adrs["0014"][1] == "accepted":
        for path in [root / "AGENTS.md", *sorted((root / "docs" / "adr").glob("*.md"))]:
            if not path.is_file():
                continue
            text = path.read_text(encoding="utf-8")
            for match in UNSELECTED_BACKEND.finditer(text):
                number = text.count("\n", 0, match.start()) + 1
                failures.append(f"ADR-STATUS {path.relative_to(root).as_posix()}:{number}: "
                                "backend unselected claim contradicts accepted ADR-0014")
    for key, (path, status) in sorted(adrs.items()):
        if key not in decided:
            continue
        rel, line, accepts = decided[key]
        why = status_error(status, key in superseded, accepts)
        if why:
            failures.append(f"ADR-STATUS {path.relative_to(root).as_posix()}: {why}; "
                            f"{'accepted' if accepts else 'withheld'} by {rel}:{line}")
    for failure in failures:
        print(failure)
    accepted = sum(accepts for *_, accepts in decided.values())
    print(f"ADR status: {len(adrs)} ADRs, {accepted} accepted by a ruling, {len(decided) - accepted} withheld, "
          f"{len(failures)} mismatched", flush=True)
    return 1 if failures else 0


def check_text(ruling: str, root: Path = ROOT) -> int:
    """Read a ruling text as if it stood at the end of the register, before it is written there."""
    adrs, _, superseded = read_tree(root)
    decided, superseded_by_text = read_sentences(ruling)
    superseded |= superseded_by_text
    mismatched = 0
    for key, (line, accepts) in sorted(decided.items()):
        reading = f"ADR-TEXT line {line}: ADR-{key} {'accepts' if accepts else 'withholds'}"
        if key not in adrs:
            why = "no file in docs/adr"
        else:
            reading += f"; the tree shows status: {adrs[key][1]}"
            why = status_error(adrs[key][1], key in superseded, accepts)
        mismatched += why is not None
        print(f"{reading}; {'MISMATCH, ' + why if why else 'ok'}")
    print(f"ADR text: {len(decided)} ADRs decided, {mismatched} mismatched", flush=True)
    return 1 if mismatched else 0


def self_test() -> int:
    """The GO14a guard: `superseded` passes only when a successor names the ADR; `proposed` under acceptance fails."""
    import contextlib
    import io
    import tempfile

    paragraph = "Long paragraph. ADR-0001 is accepted. A later ADR is accepted after a spike.\n"

    def case(status: str, successor: bool, rulings: str = paragraph, ruling: str | None = None) -> int:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs" / "adr").mkdir(parents=True)
            (root / "docs" / "notes").mkdir(parents=True)
            (root / "docs" / "adr" / "0001-a.md").write_text(f"---\nid: adr-a\nstatus: {status}\n---\n", encoding="utf-8", newline="\n")
            if successor:
                (root / "docs" / "adr" / "0002-b.md").write_text(
                    "---\nid: adr-b\nstatus: accepted\nlinks:\n  - {to: adr-a, rel: supersedes}\n---\n", encoding="utf-8", newline="\n")
            (root / "docs" / "notes" / "rulings.md").write_text(rulings, encoding="utf-8", newline="\n")
            return main(root) if ruling is None else check_text(ruling, root)

    expected = {("accepted", False): 0, ("proposed", False): 1, ("superseded", False): 1, ("superseded", True): 0}
    wrong = [key for key, code in expected.items() if case(*key) != code]
    # The last sentence decides, and a mismatch names its line (0: no mismatch).
    accepts, withholds = "Ruled. ADR-0001 is accepted.\n", "Ruled. ADR-0001 is not accepted.\n"
    order = {
        "accepted, then withheld": ("proposed", accepts + withholds, 0),
        "accepted, then withheld in capitals": ("proposed", accepts + "ADR-0001 is NOT ACCEPTED.\n", 0),
        "accepted, withheld, accepted again": ("proposed", accepts + withholds + accepts, 3),
        "withheld, then an ACCEPTED: line": ("proposed", withholds + "ACCEPTED: a document not accepted before. ADR-0001.\n", 2),
        "withheld, the file accepted": ("accepted", accepts + withholds, 2),
        "no ruling names it, the file accepted": ("accepted", "Ruled. ADR-0002 is not accepted.\n", 0),
    }
    for name, (status, rulings, line) in order.items():
        with contextlib.redirect_stdout(io.StringIO()) as output:
            code = case(status, False, rulings)
        if code != (1 if line else 0) or (line and f"rulings.md:{line}\n" not in output.getvalue()):
            wrong.append(name)
    texts = {
        "text accepts a proposed ADR": ("proposed", accepts, 1),
        "text withholds": ("proposed", withholds, 0),
        "text names no ADR": ("proposed", "The plan is accepted.\n", 0),
        "text accepts an accepted ADR": ("accepted", accepts, 0),
        "text withholds an accepted ADR": ("accepted", withholds, 1),
        "text accepts an ADR and names its successor": ("superseded", accepts + "ADR-0002 supersedes ADR-0001.\n", 0),
        "text names an ADR with no file": ("proposed", "ADR-0009 is not accepted.\n", 1),
    }
    # The register already accepts ADR-0001 here, so only the text can decide each result.
    wrong += [name for name, (status, ruling, code) in texts.items() if case(status, False, accepts, ruling) != code]
    claims = [
        ("accepted", "AGENTS.md", "Simulation backend remains\nunselected.", 1),
        ("accepted", "docs/adr/0003-stack.md", "Backend remains unselected.", 1),
        ("accepted", "docs/adr/0003-stack.md", "No simulation backend or export geometry kernel is selected.", 1),
        ("accepted", "AGENTS.md", "The backend is OpenFOAM.", 0),
        ("proposed", "AGENTS.md", "Backend remains unselected.", 0),
    ]
    for status, name, claim, code in claims:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs" / "adr").mkdir(parents=True)
            (root / "docs" / "notes").mkdir()
            (root / "docs" / "notes" / "rulings.md").touch()
            (root / "docs" / "adr" / "0014-solver.md").write_text(
                f"---\nstatus: {status}\n---\n", encoding="utf-8", newline="\n")
            (root / name).write_text(claim, encoding="utf-8", newline="\n")
            if main(root) != code:
                wrong.append((status, claim))
    # ADR-STATUS-VOLUMES: the order of the volumes is the order of the register.
    def split(status: str, *sentences: str) -> tuple[int, str]:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "docs" / "adr").mkdir(parents=True)
            (root / "docs" / "adr" / "0001-a.md").write_text(f"---\nid: adr-a\nstatus: {status}\n---\n",
                                                             encoding="utf-8", newline="\n")
            coord_rulings.fixture(root, *(coord_rulings.fixture_volume(n, n).replace(f"text of {n}", sentence.strip())
                                          for n, sentence in enumerate(sentences, start=1)))
            with contextlib.redirect_stdout(io.StringIO()) as output:
                code = main(root)
        return code, output.getvalue()

    volumes = {
        "accepted in volume 1, withheld in volume 2, the file proposed": (split("proposed", accepts, withholds), 0, ""),
        "accepted in volume 1, withheld in volume 2, the file accepted": (split("accepted", accepts, withholds), 1,
                                                                          "withheld by docs/notes/rulings-2.md:"),
        "accepted in volume 1, volume 2 silent, the file proposed": (split("proposed", accepts, "Nothing.\n"), 1,
                                                                     "accepted by docs/notes/rulings.md:"),
        "withheld in volume 1, accepted in volume 2, the file proposed": (split("proposed", withholds, accepts), 1,
                                                                          "accepted by docs/notes/rulings-2.md:"),
    }
    wrong += [name for name, ((code, output), want, line) in volumes.items() if code != want or line not in output]
    total = len(expected) + len(order) + len(texts) + len(claims) + len(volumes)
    print(f"ADR status self-test: {total - len(wrong)} of {total} cases as expected {wrong}", flush=True)
    return 1 if wrong else 0


def cli() -> int:
    if sys.argv[1:] == ["--self-test"]:
        return self_test()
    if sys.argv[1:2] == ["--text"]:
        if len(sys.argv) != 3:
            sys.exit("usage: check-adr-status.py --text <file>")
        return check_text(Path(sys.argv[2]).read_text(encoding="utf-8-sig"))
    return main(Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT)


if __name__ == "__main__":
    try:
        sys.exit(cli())
    except coord_rulings.RegisterError as error:
        print(f"ADR-STATUS {error}")
        sys.exit(1)
