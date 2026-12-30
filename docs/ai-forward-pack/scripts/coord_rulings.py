#!/usr/bin/env python3
# repo-local deviation: a new file, the one definition of the ruling register and its volumes (FR-291), Ruling 409
"""coord_rulings.py - the ruling register: its volumes in order, its rulings, and the refusals.

Design: docs/design/rulings-register-rotation.md (FR-291). With no register page there is one volume,
docs/notes/rulings.md, and nothing is judged here: each reader keeps its own checks. With a page
(docs/notes/rulings-register.md, one row for each volume) every fault raises RegisterError.

  coord_rulings.py [--root <repo>] has <n>     exit 0 n is a heading, 1 it is not, 4 the register cannot be read
  coord_rulings.py [--root <repo>] show <n>    the ruling, with its file and line (same exit statuses)
  coord_rulings.py [--root <repo>] rejoin      one register again: the undo of the split after a new ruling (then
                                               one commit). Exit 4, nothing written, when it cannot be exact.
  coord_rulings.py --self-test                 one planted tree for each refusal code
"""
from __future__ import annotations

import argparse
import hashlib
import importlib.util
import re
import subprocess
import sys
import tempfile
from pathlib import Path
from typing import Dict, List, NamedTuple, Optional

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

NOTES = Path("docs") / "notes"
REGISTER_REL = NOTES / "rulings.md"
PAGE_REL = NOTES / "rulings-register.md"
VOLUME_NAME = re.compile(r"^rulings-(\d+)\.md$")
# `## Ruling n` or `## R-n`, where R-n ends the id (not R-2.3, R-3-4, R-12a). Four digits: the ruling after 999 is 1000.
SHORT = r"R-(\d{1,4})(?!\w|[.-]\d)"
HEADING = re.compile(r"^#{2,3}[ \t]+(?:Ruling[ \t]+(\d{1,4})\b|" + SHORT + r")(.*)$", re.M)
HEADING_BYTES = re.compile(HEADING.pattern.encode("ascii"), re.M)
CITATION = re.compile(r"\bRulings?\s+(\d{1,4})\b|(?<![\w-])" + SHORT)
ROW = re.compile(r"^\|[ \t]*\d+[ \t]*\|.*\|[ \t]*$", re.M)


class RegisterError(Exception):
    def __init__(self, code: str, detail: str):
        super().__init__("{}  {}".format(code, detail))
        self.code, self.detail = code, detail


class Row(NamedTuple):
    volume: int
    file: str
    first: Optional[int]
    last: Optional[int]
    state: str
    line: Optional[int]
    seal: str


class Volume(NamedTuple):
    number: int
    path: Path
    rel: str
    text: str


class Ruling(NamedTuple):
    number: int
    title: str
    block: str
    path: str
    line: int


def number_of(match: "re.Match[str]") -> int:
    return int(match.group(1) or match.group(2))


def volume_rel(number: int) -> str:
    return (REGISTER_REL if number == 1 else NOTES / "rulings-{}.md".format(number)).as_posix()


def seal_of(data: bytes) -> str:
    """SHA-256 from the first ruling heading to the end; the frontmatter is outside (the graph may flag it)."""
    match = HEADING_BYTES.search(data)
    return hashlib.sha256(data[match.start():] if match else b"").hexdigest()


def first_line_of(data: bytes) -> int:
    match = HEADING_BYTES.search(data)
    return data.count(b"\n", 0, match.start()) + 1 if match else 0


def render_row(row: Row) -> str:
    cells = [row.volume, "`{}`".format(row.file), row.first, row.last, row.state, row.line, row.seal]
    return "|" + "|".join(" {} ".format("" if c is None else c) for c in cells) + "|"


def parse_page(text: str) -> List[Row]:
    rows = []
    for match in ROW.finditer(text):
        cells = [c.strip().strip("`") for c in match.group(0).strip().strip("|").split("|")]
        try:
            volume, file, first, last, state, line, seal = cells
            rows.append(Row(int(volume), file, int(first) if first else None, int(last) if last else None,
                            state, int(line) if line else None, seal))
        except ValueError:
            raise RegisterError("RULINGS-PAGE", "{}: a row does not have the seven cells: {}".format(
                PAGE_REL.as_posix(), match.group(0)))
    return rows


def check_rows(rows: List[Row]) -> None:
    where = PAGE_REL.as_posix()
    if [r.volume for r in rows] != list(range(1, len(rows) + 1)) or not rows:
        raise RegisterError("RULINGS-PAGE", "{}: the volumes are not 1, 2, 3 and so on: {}".format(
            where, [r.volume for r in rows]))
    for row in rows:
        if row.file != volume_rel(row.volume):
            raise RegisterError("RULINGS-PAGE", "{}: volume {} is the file {}, not {}".format(
                where, row.volume, volume_rel(row.volume), row.file))
        if row.state != ("open" if row is rows[-1] else "closed"):
            raise RegisterError("RULINGS-PAGE", "{}: volume {} is {!r}; only the last row is open".format(
                where, row.volume, row.state))
        if row.state == "closed" and None in (row.first, row.last, row.line) or row.state == "closed" and not row.seal:
            raise RegisterError("RULINGS-PAGE", "{}: the closed row of volume {} has an empty cell".format(where, row.volume))


def _frontmatter_id(path: Path) -> str:
    match = re.match(r"---\n(.*?)\n---", path.read_text(encoding="utf-8", errors="replace"), re.S)
    found = re.search(r"^id:[ \t]*(\S+)", match.group(1), re.M) if match else None
    return found.group(1) if found else ""


def volumes(root: Path) -> List[Volume]:
    """The volumes in order. Without a page: the one register, or nothing when it does not exist."""
    root = Path(root)
    page, first = root / PAGE_REL, root / REGISTER_REL
    others = sorted(p.name for p in (root / NOTES).glob("rulings-*.md") if VOLUME_NAME.match(p.name))
    if not page.is_file():
        if others or (first.is_file() and _frontmatter_id(first) == "rulings-1"):
            raise RegisterError("RULINGS-PAGE-MISSING", "{} is missing and the register is split ({})".format(
                PAGE_REL.as_posix(), ", ".join(others) or "rulings.md has the id rulings-1"))
        if not first.is_file():
            return []
        return [Volume(1, first, REGISTER_REL.as_posix(), first.read_text(encoding="utf-8", errors="replace"))]
    rows = parse_page(page.read_text(encoding="utf-8", errors="replace"))
    check_rows(rows)
    found = []
    for row in rows:
        path = root / row.file
        if not path.is_file():
            raise RegisterError("RULINGS-VOLUME-MISSING", "{} is on the page and does not exist".format(row.file))
        found.append(Volume(row.volume, path, row.file, path.read_text(encoding="utf-8", errors="replace")))
    unlisted = sorted(set(others) - {v.path.name for v in found})
    if unlisted:
        raise RegisterError("RULINGS-UNLISTED", "not on the page: {} - delete the file (its ruling was not given to"
                            " anybody) and rule again".format(", ".join(unlisted)))
    _check_numbers(found, rows)
    for row in rows:
        if row.state != "closed":
            continue
        data = (root / row.file).read_bytes()
        if seal_of(data) != row.seal or first_line_of(data) != row.line:
            raise RegisterError("RULINGS-SEAL", "{} is closed: its first ruling is on line {} (the page: {}), seal {}"
                                " (the page: {})".format(row.file, first_line_of(data), row.line,
                                                         seal_of(data)[:12], row.seal[:12]))
    return found


def _check_numbers(found: List[Volume], rows: List[Row]) -> None:
    seen: Dict[int, str] = {}
    previous = None
    for volume, row in zip(found, rows):
        heads = _rulings_of(volume)
        if not heads:
            raise RegisterError("RULINGS-VOLUME-EMPTY", "{} has no ruling".format(volume.rel))
        for ruling in heads:
            place = "{}:{}".format(ruling.path, ruling.line)
            if ruling.number in seen:
                raise RegisterError("RULINGS-DUPLICATE", "Ruling {} is defined at {} and at {}".format(
                    ruling.number, seen[ruling.number], place))
            if previous is not None and ruling.number != previous + 1:
                raise RegisterError("RULINGS-ORDER", "Ruling {} at {} comes after Ruling {}".format(
                    ruling.number, place, previous))
            seen[ruling.number], previous = place, ruling.number
        if heads[0].number != row.first or (row.state == "closed" and heads[-1].number != row.last):
            raise RegisterError("RULINGS-PAGE", "{} holds Rulings {} to {}; its row says {} to {}".format(
                volume.rel, heads[0].number, heads[-1].number, row.first, row.last))


def _rulings_of(volume: Volume) -> List[Ruling]:
    matches = list(HEADING.finditer(volume.text))
    ends = [m.start() for m in matches[1:]] + [len(volume.text)]
    return [Ruling(number_of(m), m.group(3).strip(" \t—·:-"), volume.text[m.start():end].rstrip("\n"), volume.rel,
                   volume.text.count("\n", 0, m.start()) + 1) for m, end in zip(matches, ends)]


def rulings(root: Path) -> List[Ruling]:
    return [r for volume in volumes(root) for r in _rulings_of(volume)]


# --- the closed rows against the branch's base ------------------------------------------------

def _git(root: Path, *args: str) -> Optional[bytes]:
    done = subprocess.run(["git", "-C", str(root), *args], capture_output=True)
    return done.stdout if done.returncode == 0 else None


def _bases(root: Path) -> List[str]:
    """HEAD (an edit not yet committed), its parents (the main side of a join) and the fork point from main."""
    # Ruling 420 accepts these as the base of the design. Not seen: a change committed two or more commits back
    # directly on main (FR-353 adds the last pushed head of main as a base).
    line = _git(root, "rev-list", "--parents", "-n", "1", "HEAD")
    if line is None:
        return []
    fork = _git(root, "merge-base", "HEAD", "main")
    return list(dict.fromkeys(line.decode("ascii").split() + ([fork.decode("ascii").strip()] if fork else [])))


def _blocks(files: List[bytes]) -> List[bytes]:
    out = []
    for data in files:
        starts = [m.start() for m in HEADING_BYTES.finditer(data)]
        out += [data[s:e].rstrip(b"\n") for s, e in zip(starts, starts[1:] + [len(data)])]
    return out


def changed_closed_rows(root: Path) -> List[str]:
    """One line for each base where a closed row changed and it is no `rejoin` or cut: those remove the row or change
    its last ruling number, and keep the ruling blocks of the base, in order, as the first blocks of this tree. Known by
    content, never by a commit message. Not seen: a change two or more commits back directly on main."""
    root = Path(root)
    page = root / PAGE_REL
    now = parse_page(page.read_text(encoding="utf-8", errors="replace")) if page.is_file() else []
    defects = []
    for base in _bases(root):
        old = _git(root, "show", "{}:{}".format(base, PAGE_REL.as_posix()))
        if old is None:
            continue
        rows = parse_page(old.decode("utf-8", errors="replace").replace("\r\n", "\n"))
        changed = [r for r in rows if r.state == "closed" and r not in now]
        if not changed:
            continue
        before = [_git(root, "show", "{}:{}".format(base, r.file)) for r in rows]
        after = _blocks([v.path.read_bytes() for v in volumes(root)])
        kept = None not in before and after[:len(_blocks(before))] == _blocks(before)
        lasts = {r.volume: r.last for r in now}
        same_last = [r.volume for r in changed if r.volume in lasts and lasts[r.volume] == r.last]
        if not kept or same_last:
            defects.append("RULINGS-SEAL  the closed row of volume {} differs from the base {} and this is no rejoin or cut:"
                           " {}".format((same_last or [changed[0].volume])[0], base[:8],
                                        "the rulings of that base are not the first rulings of this tree" if not kept
                                        else "the row stays with the same last ruling"))
    return defects


# --- rejoin: the undo of the split (design section 10) ------------------------------------------

ITEM = r"\d+(?:-\d+)?"
LINE_CITATION = re.compile(r"(?<![\w-])((?:[\w./-]*/)?)rulings-(\d+)\.md:(" + ITEM + r"(?:(?:, ?| and )" + ITEM + r")*)")
RECORDS = ("docs/audit/", ".agents/")  # records keep what they said; views (.html) and the index are derived


def moved_by(lines_before: int, first_line: int) -> int:
    """The constant of a volume: the blank line before its first ruling (line first_line - 1) lands after
    lines_before lines."""
    return lines_before - (first_line - 2)


def _byte_limit() -> int:
    spec = importlib.util.spec_from_file_location("docs_graph_for_rejoin", Path(__file__).with_name("docs-graph.py"))
    graph = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = graph
    spec.loader.exec_module(graph)
    return graph.CONTEXT_LIMITS["fileBytes"]


def _refuse(detail: str) -> "RegisterError":
    return RegisterError("RULINGS-REJOIN", detail + " - nothing was written")


def rejoin(root: Path) -> str:
    """Puts the rulings of the later volumes behind volume 1, gives rulings.md the frontmatter it had before the
    split, moves the line citations of the later volumes, and removes those files and the page."""
    root = Path(root)
    found = volumes(root)
    if not (root / PAGE_REL).is_file():
        raise _refuse("there is no register page, so there is nothing to join")
    added = (_git(root, "log", "--diff-filter=A", "--format=%H", "-1", "--", PAGE_REL.as_posix()) or b"").strip()
    before = _git(root, "show", "{}^:{}".format(added.decode("ascii"), REGISTER_REL.as_posix())) if added else None
    if before is None or not HEADING_BYTES.search(before):
        raise _refuse("git does not give the register from before the commit that added the page")
    sources = [v.path.read_bytes() for v in found]
    body_at = HEADING_BYTES.search(sources[0]).start()
    head = before[:HEADING_BYTES.search(before).start()]
    if head.count(b"\n") != sources[0][:body_at].count(b"\n"):
        raise _refuse("the frontmatter from before the split has another number of lines: the citations of volume 1"
                      " would move")
    joined, offsets = head + sources[0][body_at:], {}
    for volume, data in zip(found[1:], sources[1:]):
        first = first_line_of(data)
        offsets[volume.number] = (first - 1, moved_by(joined.count(b"\n"), first), data.split(b"\n"))
        joined += data[HEADING_BYTES.search(data).start() - 1:]
    if len(joined) * 10 >= _byte_limit() * 9:
        raise RegisterError("RULINGS-REJOIN-LIMIT", "one register would have {} bytes, nine tenths of the limit or"
                            " more - nothing was written".format(len(joined)))
    if _blocks(sources) != _blocks([joined]):
        raise _refuse("the joined register does not hold the same ruling blocks")
    rewrites, counts = _moved_citations(root, {v.rel for v in found}, offsets, joined.split(b"\n"))
    for path, data in rewrites.items():
        path.write_bytes(data)
    (root / REGISTER_REL).write_bytes(joined)
    for gone in [v.path for v in found[1:]] + [root / PAGE_REL]:
        gone.unlink()
        gone.with_suffix(".html").unlink(missing_ok=True)
    return ("rejoined {} volumes; citations found {}, moved {}, left {}\nNow: docs-graph.py derive, render-markdown.py"
            " for each file that changed, verify-ruling-citations.py, check-docs.py, then one commit.".format(
                len(found), *counts))


def _moved_citations(root: Path, register: set, offsets: dict, new: List[bytes]):
    """(path -> new bytes, [found, moved, left]). A cited place moves when every number of it is in the moved block;
    the old text and the new text must then be equal. The text of a ruling is never edited."""
    listed = _git(root, "ls-files", "-z")
    if listed is None:
        raise _refuse("git does not list the files that may cite a line")
    rewrites, counts = {}, [0, 0, 0]
    for rel in listed.decode("utf-8").split("\0"):
        path = root / rel
        if (not rel or rel.startswith(RECORDS) or rel.endswith((".html", "docs-index.js")) or not path.is_file()):
            continue
        data = path.read_bytes()
        if b"rulings-" not in data:
            continue
        try:
            text = data.decode("utf-8")
        except UnicodeDecodeError:
            continue

        def move(match: "re.Match[str]") -> str:
            places = [[int(n) for n in item.split("-")] for item in re.findall(ITEM, match.group(3))]
            counts[0] += len(places)
            start, offset, old = offsets.get(int(match.group(2)), (None, 0, []))
            if rel in register or start is None or not all(start <= p[0] <= p[-1] <= len(old) for p in places):
                counts[2] += len(places)
                return match.group(0)
            for place in places:
                if old[place[0] - 1:place[-1]] != new[place[0] + offset - 1:place[-1] + offset]:
                    raise _refuse("{} cites {}: the text at the new place differs".format(rel, match.group(0)))
            counts[1] += len(places)
            return "{}rulings.md:{}".format(match.group(1), re.sub(r"\d+", lambda n: str(int(n.group(0)) + offset),
                                                                   match.group(3)))

        changed = LINE_CITATION.sub(move, text)
        if changed != text:
            rewrites[path] = changed.encode("utf-8")
    return rewrites, counts


# --- the command line -------------------------------------------------------------------------

def cmd_find(root: Path, number: int, show: bool) -> int:
    try:
        if not volumes(root):
            raise RegisterError("RULINGS-VOLUME-MISSING", "{} does not exist".format(REGISTER_REL.as_posix()))
        found = [r for r in rulings(root) if r.number == number]
    except (RegisterError, OSError) as exc:
        print(exc, file=sys.stderr)
        return 4
    if not found:
        return 1
    if show:
        for ruling in found:
            print("{}:{}\n\n{}".format(ruling.path, ruling.line, ruling.block))
    return 0


# --- self-test --------------------------------------------------------------------------------

def fixture_volume(number: int, *numbers: int) -> str:
    """A volume of a planted tree: frontmatter, then one ruling for each number."""
    head = "---\nid: rulings-{}\nreview-suggested: []\n---\n\n# Rulings\n".format(number)
    return head + "".join("\n### Ruling {0} — title {0}\n\ntext of {0}\n".format(n) for n in numbers)


def fixture(root: Path, *contents: str) -> None:
    """A split register: the texts as volumes 1..n and a page with their rows, the last one open."""
    (root / NOTES).mkdir(parents=True, exist_ok=True)
    rows = []
    for index, text in enumerate(contents, start=1):
        data = text.encode("utf-8")
        (root / volume_rel(index)).write_bytes(data)
        numbers = [number_of(m) for m in HEADING.finditer(text)] or [0]
        closed = index < len(contents)
        rows.append(Row(index, volume_rel(index), numbers[0], numbers[-1] if closed else None,
                        "closed" if closed else "open", first_line_of(data) if closed else None,
                        seal_of(data) if closed else ""))
    write_page(root, rows)


def write_page(root: Path, rows: List[Row]) -> None:
    links = "".join("  - {{ to: rulings-{}, rel: relates-to }}\n".format(r.volume) for r in rows)
    (root / PAGE_REL).write_bytes(("---\nid: rulings\nlinks:\n" + links + "---\n\n# The volumes\n\n"
                                   "| volume | file | first | last | state | line | seal |\n|---|---|---|---|---|---|---|\n"
                                   + "".join(render_row(r) + "\n" for r in rows)).encode("utf-8"))


def _edit(root: Path, rel: str, old: str, new: str) -> None:
    path = root / rel
    text = path.read_bytes().decode("utf-8")
    if old not in text:
        raise AssertionError("the plant {!r} does not apply to {}".format(old, rel))
    path.write_bytes(text.replace(old, new, 1).encode("utf-8"))


def self_test() -> int:
    v1, v2, page = REGISTER_REL.as_posix(), volume_rel(2), PAGE_REL.as_posix()

    def both(root: Path) -> None:
        fixture(root, fixture_volume(1, 1, 2), fixture_volume(2, 3))

    cases = [
        ("the good split tree", lambda r: None, None),
        ("a listed volume is missing", lambda r: (r / v2).unlink(), "RULINGS-VOLUME-MISSING"),
        ("a volume with no ruling", lambda r: _edit(r, v2, "### Ruling 3", "### Note 3"), "RULINGS-VOLUME-EMPTY"),
        ("a gap between the volumes", lambda r: _edit(r, v2, "### Ruling 3", "### Ruling 4"), "RULINGS-ORDER"),
        ("a number in two volumes", lambda r: _edit(r, v2, "### Ruling 3", "### Ruling 2"), "RULINGS-DUPLICATE"),
        ("an unlisted volume", lambda r: (r / volume_rel(3)).write_text(fixture_volume(3, 4), encoding="utf-8", newline="\n"),
         "RULINGS-UNLISTED"),
        ("the page is gone and a second volume is there", lambda r: (r / page).unlink(), "RULINGS-PAGE-MISSING"),
        ("the page is gone and volume 1 has the id of a volume",
         lambda r: ((r / page).unlink(), (r / v2).unlink()), "RULINGS-PAGE-MISSING"),
        ("two open rows", lambda r: _edit(r, page, "| closed |", "| open |"), "RULINGS-PAGE"),
        ("a gap in the volumes", lambda r: _edit(r, page, "| 2 |", "| 3 |"), "RULINGS-PAGE"),
        ("a row with other numbers", lambda r: _edit(r, page, "| 1 | 2 | closed", "| 1 | 9 | closed"), "RULINGS-PAGE"),
    ]
    seals = [
        ("one character of a closed volume changed", lambda r: _edit(r, v1, "text of 1", "text of l"), "RULINGS-SEAL"),
        ("a line added to the frontmatter of a closed volume",
         lambda r: _edit(r, v1, "review-suggested: []", "review-suggested:\n  - x"), "RULINGS-SEAL"),
    ]
    failures = []
    for name, plant, code in cases + seals:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            both(root)
            plant(root)
            try:
                got, numbers = None, [r.number for r in rulings(root)]
                if code is None and numbers != [1, 2, 3]:
                    got = numbers
            except RegisterError as exc:
                got = exc.code
            if got != code:
                failures.append("{}: expected {}, got {}".format(name, code, got))
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        both(root)
        for args in (("init", "-q"), ("add", "-A"), ("-c", "user.email=t@t", "-c", "user.name=t", "-c",
                     "commit.gpgsign=false", "commit", "-qm", "base")):
            subprocess.run(["git", "-C", tmp, *args], check=True, capture_output=True)
        clean = changed_closed_rows(root)
        fixture(root, fixture_volume(1, 1, 2).replace("text of 1", "text of l"), fixture_volume(2, 3))
        together = changed_closed_rows(root)
        if clean or not any(d.startswith("RULINGS-SEAL") for d in together):
            failures.append("a closed volume and its row changed together, against the base: got {} then {}".format(
                clean, together))
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        both(root)
        for args in (("init", "-q"), ("add", "-A"), ("-c", "user.email=t@t", "-c", "user.name=t", "-c",
                     "commit.gpgsign=false", "commit", "-qm", "base")):
            subprocess.run(["git", "-C", tmp, *args], check=True, capture_output=True)
        # A cut moves Ruling 2 into volume 2: the last number of the closed row changes.
        fixture(root, fixture_volume(1, 1), fixture_volume(2, 2, 3))
        cut = changed_closed_rows(root)
        # The blocks stay; only the line of the first ruling moves, in the frontmatter and in the row.
        fixture(root, fixture_volume(1, 1, 2).replace("review-suggested: []", "review-suggested:\n  - x"),
                fixture_volume(2, 3))
        moved = changed_closed_rows(root)
        if cut or not any(d.startswith("RULINGS-SEAL") for d in moved):
            failures.append("only the line of a closed row changed, against the base: got {} then {}".format(cut, moved))
    total = len(cases) + len(seals) + 2
    for failure in failures:
        print("SELF-TEST FAIL " + failure)
    print("rulings register self-test: {} of {} cases as expected".format(total - len(failures), total))
    return 1 if failures else 0


def main(argv: Optional[List[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--root", default=".", help="the repository (default: the current folder)")
    parser.add_argument("--self-test", action="store_true")
    sub = parser.add_subparsers(dest="cmd")
    for name in ("has", "show"):
        sub.add_parser(name).add_argument("number", type=int)
    sub.add_parser("rejoin")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.cmd:
        parser.error("a command is required")
    if args.cmd == "rejoin":
        try:
            print(rejoin(Path(args.root)))
        except (RegisterError, OSError) as exc:
            print(exc, file=sys.stderr)
            return 4
        return 0
    return cmd_find(Path(args.root), args.number, args.cmd == "show")


if __name__ == "__main__":
    sys.exit(main())
