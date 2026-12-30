#!/usr/bin/env python3
# repo-local deviation: a new file, the one definition of the ruling register and its volumes (FR-291), Ruling 409
"""coord_rulings.py - the ruling register: its volumes in order, its rulings, and the refusals.

Design: docs/design/rulings-register-rotation.md (FR-291). With no register page there is one volume,
docs/notes/rulings.md, and nothing is judged here: each reader keeps its own checks. With a page
(docs/notes/rulings-register.md, one row for each volume) every fault raises RegisterError. A conflict marker in a
volume raises it with or without a page.

A RECORDED RULING DOES NOT CHANGE (Ruling 421). Every ruling of a base commit, heading included, is compared byte for
byte with the tree; new text is only appended. A difference is red unless a line of docs/notes/rulings-exceptions.md
allows it. One line is one allowed change of one ruling:
  | <number> | <old SHA-256> | <new SHA-256> | <Ruling n, or: human, YYYY-MM-DD: what was directed> |
The refusal prints both hashes. The file only grows. It may allow the removal of personal data or of a secret, with a
placeholder and no other change, or a change that another ruling names; never a change of what was decided (a check
cannot judge that: a correction or an addendum is a new ruling).

  coord_rulings.py [--root <repo>] has <n>     exit 0 n is a heading, 1 it is not, 4 the register cannot be read
  coord_rulings.py [--root <repo>] show <n>    the ruling, with its file and line (same exit statuses)
  coord_rulings.py [--root <repo>] check       exit 0 the volumes can be read, 4 they cannot
  coord_rulings.py [--root <repo>] rejoin      one register again: the undo of the split after a new ruling (then
                                               one commit). Exit 4, nothing written, when it cannot be exact.
  coord_rulings.py --self-test                 one planted tree for each refusal code
"""
from __future__ import annotations

import argparse
import hashlib
import importlib.util
import os
import re
import subprocess
import sys
import tempfile
from contextlib import contextmanager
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
EXCEPTIONS_REL = NOTES / "rulings-exceptions.md"
CONFLICT = re.compile(r"^(?:<<<<<<< |>>>>>>> |\|\|\|\|\|\|\| |=======$)", re.M)
HUMAN = re.compile(r"^human, \d{4}-\d{2}-\d{2}\b.+")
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
        return _unmarked([Volume(1, first, REGISTER_REL.as_posix(), first.read_text(encoding="utf-8", errors="replace"))])
    rows = parse_page(page.read_text(encoding="utf-8", errors="replace"))
    check_rows(rows)
    found = []
    for row in rows:
        path = root / row.file
        if not path.is_file():
            raise RegisterError("RULINGS-VOLUME-MISSING", "{} is on the page and does not exist".format(row.file))
        found.append(Volume(row.volume, path, row.file, path.read_text(encoding="utf-8", errors="replace")))
    _unmarked(found)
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


def _unmarked(found: List[Volume]) -> List[Volume]:
    for volume in found:
        match = CONFLICT.search(volume.text)
        if match:
            raise RegisterError("RULINGS-CONFLICT", "{}:{} is a conflict marker".format(
                volume.rel, volume.text.count("\n", 0, match.start()) + 1))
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


def rulings(root: Path, found: Optional[List[Volume]] = None) -> List[Ruling]:
    return [r for volume in (volumes(root) if found is None else found) for r in _rulings_of(volume)]


# --- the closed rows against the branch's base ------------------------------------------------

def _git(root: Path, *args: str) -> Optional[bytes]:
    done = subprocess.run(["git", "-C", str(root), *args], capture_output=True)
    return done.stdout if done.returncode == 0 else None


def _bases(root: Path) -> List[str]:
    """HEAD (an edit not yet committed), its parents (the main side of a join), the fork point from main and the last
    pushed head of main as this clone has it (no fetch; its fork point, so a branch behind it is not red)."""
    # Ruling 420 accepts these as the base. Not seen: a change committed two or more commits back on main and pushed.
    line = _git(root, "rev-list", "--parents", "-n", "1", "HEAD")
    if line is None:
        return []
    bases = line.decode("ascii").split()
    for ref in ("main", "refs/remotes/origin/main"):
        fork = _git(root, "merge-base", "HEAD", ref)
        if fork:
            bases.append(fork.decode("ascii").strip())
    return list(dict.fromkeys(bases))


class Recorded(NamedTuple):
    number: int
    rel: str
    line: int
    block: bytes  # exact, from the heading to the newline before the next heading


def recorded(files: List[tuple]) -> List[Recorded]:
    """The rulings of [(rel, bytes)] in order. In a file, the one newline before the next heading separates the two;
    every other byte, a trailing newline too, belongs to the ruling before it."""
    out = []
    for rel, data in files:
        matches = list(HEADING_BYTES.finditer(data))
        for index, match in enumerate(matches):
            last = index + 1 == len(matches)
            block = data[match.start():] if last else data[match.start():matches[index + 1].start()][:-1]
            out.append(Recorded(number_of(match), rel, data.count(b"\n", 0, match.start()) + 1, block))
    return out


class Exception_(NamedTuple):
    number: int
    old: str
    new: str
    by: str
    line: str


def parse_exceptions(data: Optional[bytes]) -> List[Exception_]:
    out = []
    for match in ROW.finditer((data or b"").decode("utf-8", errors="replace").replace("\r\n", "\n")):
        cells = [c.strip() for c in match.group(0).strip().strip("|").split("|", 3)]
        cells += [""] * (4 - len(cells))
        out.append(Exception_(int(cells[0]), cells[1], cells[2], cells[3], match.group(0).strip()))
    return out


def _hash(block: bytes) -> str:
    return hashlib.sha256(block).hexdigest()


def excepted(lines: List[Exception_], number: int, old: str, new: str) -> bool:
    """The one lookup: do the lines of this ruling lead from the old hash to the new one?"""
    reached, frontier = {old}, [old]
    while frontier:
        at = frontier.pop()
        for line in lines:
            if line.number == number and line.old == at and line.new not in reached:
                reached.add(line.new)
                frontier.append(line.new)
    return new in reached


def _exception_defects(lines: List[Exception_], now: List[Recorded]) -> List[str]:
    hashes = {entry.number: _hash(entry.block) for entry in now}
    defects = []
    for line in lines:
        cited = re.match(r"Ruling (\d{1,4})\b", line.by)
        why = None
        if line.number not in hashes or (cited and int(cited.group(1)) not in hashes):
            why = "names a ruling with no heading"
        elif not cited and not HUMAN.match(line.by):
            why = "is allowed by neither a ruling nor a dated direction of the human"
        elif line.new != hashes[line.number] and not any(
                other.number == line.number and other.old == line.new for other in lines):
            why = "does not fit: Ruling {} has the hash {}".format(line.number, hashes[line.number])
        if why:
            defects.append("RULINGS-EXCEPTION  {}: the line of Ruling {} {}".format(
                EXCEPTIONS_REL.as_posix(), line.number, why))
    return defects


def check_recorded(root: Path, found: Optional[List[Volume]] = None) -> List[str]:
    """One line for each fault against the recorded text: a ruling of a base that changed, moved or went with nothing
    to allow it, an exception line that does not hold, and a closed row that changed and is no `rejoin`, cut or allowed
    edit. Known by content, never by a commit message."""
    root = Path(root)
    found = volumes(root) if found is None else found
    page, exceptions = root / PAGE_REL, root / EXCEPTIONS_REL
    rows = parse_page(page.read_text(encoding="utf-8", errors="replace")) if page.is_file() else []
    now = recorded([(v.rel, v.path.read_bytes()) for v in found])
    lines = parse_exceptions(exceptions.read_bytes() if exceptions.is_file() else None)
    by_number: Dict[int, Recorded] = {}
    for entry in now:
        by_number.setdefault(entry.number, entry)
    defects = _exception_defects(lines, now)
    for base in _bases(root):
        def at(rel: str) -> Optional[bytes]:
            return _git(root, "show", "{}:{}".format(base, rel))

        where = "the base {}".format(base[:8])
        kept = {line.line for line in lines}
        defects += ["RULINGS-EXCEPTION  {}: a line of {} was changed or removed: {}".format(
            EXCEPTIONS_REL.as_posix(), where, line.line[:60])
            for line in parse_exceptions(at(EXCEPTIONS_REL.as_posix())) if line.line not in kept]
        old_page = at(PAGE_REL.as_posix())
        old_rows = parse_page(old_page.decode("utf-8", errors="replace").replace("\r\n", "\n")) if old_page else []
        rels = [r.file for r in old_rows] or [REGISTER_REL.as_posix()]
        files = [(rel, at(rel)) for rel in rels]
        if not old_rows and files[0][1] is None:
            continue
        missing = [rel for rel, data in files if data is None]
        if missing:
            defects.append("RULINGS-CHANGED  {} lists {} and does not hold it".format(where, ", ".join(missing)))
            continue
        before = recorded(files)
        allowed = set()
        arrived: Dict[str, int] = {}  # file -> the first line of a ruling that a cut or a rejoin brought into it
        for entry in before:
            new = by_number.get(entry.number)
            if new is not None and new.rel != entry.rel:
                arrived[new.rel] = min(new.line, arrived.get(new.rel, new.line))
        for entry in before:
            new = by_number.get(entry.number)
            if new is None:
                defects.append("RULINGS-CHANGED  Ruling {} of {} is gone".format(entry.number, where))
                continue
            if new.block != entry.block:
                old_hash, new_hash = _hash(entry.block), _hash(new.block)
                if excepted(lines, entry.number, old_hash, new_hash):
                    allowed.add(entry.rel)
                else:
                    defects.append("RULINGS-CHANGED  Ruling {} at {}:{} differs from {}. A correction is a new ruling; a"
                                   " removal of personal data needs the line | {} | {} | {} | <what allows it> |".format(
                                       entry.number, new.rel, new.line, where, entry.number, old_hash, new_hash))
            # Line citations point into every volume, the open one too. Only a cut or a rejoin moves a ruling, and it
            # moves it into another file. A frontmatter edit that shifts lines has no line of exception.
            behind_arrivals = new.rel in arrived and arrived[new.rel] < new.line
            if new.rel == entry.rel and new.line != entry.line and not behind_arrivals:
                defects.append("RULINGS-MOVED  Ruling {} of {} moved from line {} to {} since {}; restore the number of"
                               " lines above it".format(entry.number, entry.rel, entry.line, new.line, where))
        numbers = [entry.number for entry in before]
        if set(numbers) <= set(by_number) and [e.number for e in now][:len(numbers)] != numbers:
            defects.append("RULINGS-CHANGED  the rulings of {} are not the first rulings of this tree: new text is only"
                           " appended".format(where))
        present = {r.volume: r for r in rows}
        for row in old_rows:
            current = present.get(row.volume)
            if row.state != "closed" or current is None or current == row or current.last != row.last:
                continue
            if row.file not in allowed or current != row._replace(seal=current.seal):
                defects.append("RULINGS-SEAL  the closed row of volume {} differs from {} and this is no rejoin, cut or"
                               " allowed edit".format(row.volume, where))
    return list(dict.fromkeys(defects))


@contextmanager
def register_lock(root: Path, holder: str):
    """One writer at a time, from its first read to its last write. The lock is shared by every worktree of the clone
    and is never released by age."""
    common = _git(Path(root), "rev-parse", "--git-common-dir")
    path = ((Path(root) / common.decode("utf-8").strip()) / "rulings-register.lock" if common
            else Path(root) / NOTES / ".rulings-register.lock")
    try:
        handle = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
    except FileExistsError:
        raise RegisterError("RULINGS-LOCKED", "{} is held by {} - nothing was written. It is not released by age: when"
                            " that process has ended, delete the file".format(
                                path, path.read_text(encoding="utf-8", errors="replace").strip() or "a writer"))
    try:
        os.write(handle, "{} pid {}\n".format(holder, os.getpid()).encode("utf-8"))
        os.close(handle)
        yield
    finally:
        path.unlink(missing_ok=True)


# --- rejoin: the undo of the split (design section 10) ------------------------------------------

ITEM = r"\d+(?:-\d+)?"
LINE_CITATION = re.compile(r"(?<![\w-])((?:[\w./-]*/)?)rulings-(\d+)\.md:(" + ITEM + r"(?:(?:, ?| and )" + ITEM + r")*)")
# Every tracked text file is read for a reference to a file that `rejoin` removes, except these:
LEFT_OUT = {
    "docs/audit/": "the audit and change records and their view: they keep what was said",
    ".agents/": "session and request records",
    "docs/coordination/xmsg.jsonl": "messages between the machines: a record",
    "docs/docs-index.js": "derived from the documents, and derived again after the rejoin",
    "tests/test_rulings_register.py": "the planted references of the checks of `rejoin`",
}  # and a view that the renderer wrote (its mark): it is rendered again from its Markdown


def moved_by(lines_before: int, first_line: int) -> int:
    """The constant of a volume: the blank line before its first ruling (line first_line - 1) lands after
    lines_before lines."""
    return lines_before - (first_line - 2)


def _sibling(name: str):
    spec = importlib.util.spec_from_file_location(name.replace("-", "_") + "_for_rejoin",
                                                  Path(__file__).with_name(name + ".py"))
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def _join(head: bytes, sources: List[bytes], numbers: List[int]):
    """(the one register, volume -> (first moved line, the constant, its old lines))."""
    joined, offsets = head + sources[0][HEADING_BYTES.search(sources[0]).start():], {}
    for number, data in zip(numbers, sources[1:]):
        first = first_line_of(data)
        offsets[number] = (first - 1, moved_by(joined.count(b"\n"), first), data.split(b"\n"))
        joined += data[HEADING_BYTES.search(data).start() - 1:]
    return joined, offsets


def _refuse(detail: str) -> "RegisterError":
    return RegisterError("RULINGS-REJOIN", detail + " - nothing was written")


def rejoin(root: Path) -> str:
    """Puts the rulings of the later volumes behind volume 1, gives rulings.md the frontmatter it had before the
    split, moves the line citations of the later volumes, and removes those files and the page."""
    root = Path(root)
    with register_lock(root, "rejoin"):
        return _rejoin(root)


def _rejoin(root: Path) -> str:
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
    joined, offsets = _join(head, sources, [v.number for v in found[1:]])
    if len(joined) * 10 >= _sibling("docs-graph").CONTEXT_LIMITS["fileBytes"] * 9:
        raise RegisterError("RULINGS-REJOIN-LIMIT", "one register would have {} bytes, nine tenths of the limit or"
                            " more - nothing was written".format(len(joined)))
    split = recorded(list(zip((v.rel for v in found), sources)))
    if [(e.number, e.block) for e in split] != [(e.number, e.block) for e in recorded([("", joined)])]:
        raise _refuse("the joined register does not hold the same ruling blocks")
    gone = [v.path for v in found[1:]] + [root / PAGE_REL]
    marker = _sibling("render-markdown").RENDERED_MARKER
    for path in gone:
        view = path.with_suffix(".html")
        if view.is_file() and marker not in view.read_text(encoding="utf-8", errors="replace"):
            raise _refuse("{} was not written by the renderer: move it first".format(view.name))
    rewrites, counts = _moved_citations(root, found, offsets, joined.split(b"\n"))  # a volume is never rewritten
    for path, data in rewrites.items():
        path.write_bytes(data)
    (root / REGISTER_REL).write_bytes(joined)
    for path in gone:
        path.unlink()
        path.with_suffix(".html").unlink(missing_ok=True)
    return ("rejoined {} volumes; citations found {}, moved {}, left {}\nNow: docs-graph.py derive, render-markdown.py"
            " for each file that changed, verify-ruling-citations.py, check-docs.py, then one commit.".format(
                len(found), *counts))


def _moved_citations(root: Path, found: List[Volume], offsets: dict, new: List[bytes]):
    """(path -> new bytes, [found, moved, left]) over every tracked text file that LEFT_OUT does not name. A cited place moves when every number of
    it is in the moved block; the old text and the new text must then be equal. The text of a ruling is never edited.
    A reference that resolves today and would not afterwards stops the rejoin: a live line citation that cannot move,
    a link or a graph link to a file that goes. A citation that resolves nowhere today is left."""
    listed = _git(root, "ls-files", "-z")
    if listed is None:
        raise _refuse("git does not list the files that may cite a line")
    register = {v.rel for v in found}
    removed = {v.path.name for v in found[1:]} | {PAGE_REL.name}
    link = re.compile(r"\]\([^)\s]*?(?:" + "|".join(re.escape(n) for n in removed) + r")(?=[)#\s])"
                      r"|\bto:[ \t]*rulings-\d+\b")
    marker = _sibling("render-markdown").RENDERED_MARKER
    rewrites, counts, stays = {}, [0, 0, 0], []
    for rel in listed.decode("utf-8").split("\0"):
        path = root / rel
        left_out = any(rel == name or name.endswith("/") and rel.startswith(name) for name in LEFT_OUT)
        if not rel or left_out or rel == PAGE_REL.as_posix() or not path.is_file():
            continue  # the page goes whole
        data = path.read_bytes()
        text = data.decode("utf-8", errors="surrogateescape")
        if b"\0" in data or (rel.endswith(".html") and marker in text):
            continue
        if rel in register:  # the rulings of every volume survive the rejoin; their frontmatter does not
            text = text[HEADING.search(text).start():]
        stays += ["{} links {}".format(rel, match.group(0)) for match in link.finditer(text)]

        def move(match: "re.Match[str]") -> str:
            places = [[int(n) for n in item.split("-")] for item in re.findall(ITEM, match.group(3))]
            counts[0] += len(places)
            start, offset, old = offsets.get(int(match.group(2)), (None, 0, []))
            movable = (rel not in register and start is not None
                       and all(start <= p[0] <= p[-1] <= len(old) for p in places))
            if not movable:
                if any(p[0] <= len(old) for p in places):
                    stays.append("{} cites {}".format(rel, match.group(0)))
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
            rewrites[path] = changed.encode("utf-8", errors="surrogateescape")
    if stays:
        raise _refuse("these references would no longer resolve: {}".format("; ".join(stays[:8])))
    return rewrites, counts


# --- the command line -------------------------------------------------------------------------

def cmd_find(root: Path, number: Optional[int], show: bool) -> int:
    try:
        if not volumes(root):
            raise RegisterError("RULINGS-VOLUME-MISSING", "{} does not exist".format(REGISTER_REL.as_posix()))
        found = [r for r in rulings(root) if r.number == number]
        if number is None:
            return 0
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


BASE_CASES = 19


def _commit(root: Path, message: str) -> None:
    for args in (("add", "-A"), ("-c", "user.email=t@t", "-c", "user.name=t", "-c", "commit.gpgsign=false",
                                 "commit", "-qm", message)):
        subprocess.run(["git", "-C", str(root), *args], check=True, capture_output=True)


def _base_cases() -> List[str]:
    """Each plant against a committed split register (Rulings 420 and 421). The volumes are 1-2 and 3."""
    v1, v2 = REGISTER_REL.as_posix(), volume_rel(2)

    def digest(number: int, body: str = "") -> str:
        block = "### Ruling {0} — title {0}\n\n{1}\n".format(number, body or "text of {}".format(number))
        return hashlib.sha256(block.encode("utf-8")).hexdigest()

    def lines(root: Path, *rows: tuple) -> None:
        (root / NOTES / "rulings-exceptions.md").write_bytes(
            "".join("| {} | {} | {} | {} |\n".format(*row) for row in rows).encode("utf-8"))

    def byte(root: Path) -> None:
        _edit(root, v2, "text of 3", "text of E")

    good = (3, digest(3), digest(3, "text of E"), "Ruling 1")

    def with_line(root: Path, row: tuple = good) -> None:
        byte(root)
        lines(root, row)

    def scrub_closed(root: Path) -> None:
        fixture(root, fixture_volume(1, 1, 2).replace("text of 2", "text of X"), fixture_volume(2, 3))
        lines(root, (2, digest(2), digest(2, "text of X"), "human, 2026-12-30: a name is removed"))

    def line_removed(root: Path) -> None:
        with_line(root)
        _commit(root, "an allowed change")
        (root / NOTES / "rulings-exceptions.md").write_bytes(b"")
        _edit(root, v2, "text of E", "text of 3")

    def two_back(root: Path) -> None:
        subprocess.run(["git", "-C", str(root), "update-ref", "refs/remotes/origin/main", "HEAD"], check=True)
        byte(root)
        _commit(root, "changed")
        (root / "other.txt").write_text("x", encoding="utf-8", newline="\n")
        _commit(root, "one more")

    def unterminated(root: Path, after: str) -> None:
        """A committed register with no newline at its end, then `after` written behind it."""
        second = root / v2
        second.write_bytes(second.read_bytes().rstrip(b"\n"))
        for args in (("add", "-A"), ("-c", "user.email=t@t", "-c", "user.name=t", "-c", "commit.gpgsign=false",
                                     "commit", "-q", "--amend", "--no-edit")):  # the only base has none
            subprocess.run(["git", "-C", str(root), *args], check=True, capture_output=True)
        second.write_bytes(second.read_bytes() + after.encode("utf-8"))

    cases = [
        ("the committed tree", lambda r: None, None),
        ("a newline added to a register that had none at its end", lambda r: unterminated(r, "\n"), "RULINGS-CHANGED"),
        ("a ruling appended behind a register with no newline at its end",
         lambda r: unterminated(r, "\n### Ruling 4 — t\n\ntext of 4\n"), None),
        ("the lines of the open volume shift", lambda r: _edit(r, v2, "review-suggested: []",
                                                               "review-suggested:\n  - x"), "RULINGS-MOVED"),
        ("a cut: Ruling 2 moves into volume 2",
         lambda r: fixture(r, fixture_volume(1, 1), fixture_volume(2, 2, 3)), None),
        ("a closed volume and its row changed together",
         lambda r: fixture(r, fixture_volume(1, 1, 2).replace("text of 1", "text of l"), fixture_volume(2, 3)),
         "RULINGS-SEAL"),
        ("only the line of a closed row changed", lambda r: fixture(r, fixture_volume(1, 1, 2).replace(
            "review-suggested: []", "review-suggested:\n  - x"), fixture_volume(2, 3)), "RULINGS-SEAL"),
        ("one byte changed with no line", byte, "RULINGS-CHANGED"),
        ("one byte changed with its line", with_line, None),
        ("a line whose old hash does not fit", lambda r: with_line(r, (3, "0" * 64, good[2], good[3])),
         "RULINGS-CHANGED"),
        ("a line whose new hash does not fit", lambda r: with_line(r, (3, good[1], "0" * 64, good[3])),
         "RULINGS-EXCEPTION"),
        ("a committed line removed", line_removed, "RULINGS-EXCEPTION"),
        ("a line that names a ruling with no heading", lambda r: with_line(r, good[:3] + ("Ruling 9",)),
         "RULINGS-EXCEPTION"),
        ("the last ruling removed", lambda r: fixture(r, fixture_volume(1, 1, 2), fixture_volume(2)), "RULINGS-"),
        ("text added to the last ruling", lambda r: _edit(r, v2, "text of 3\n", "text of 3\nan addendum\n"),
         "RULINGS-CHANGED"),
        ("one newline added at the end", lambda r: _edit(r, v2, "text of 3\n", "text of 3\n\n"), "RULINGS-CHANGED"),
        ("a new ruling appended", lambda r: _edit(r, v2, "text of 3\n",
                                                   "text of 3\n\n### Ruling 4 — t\n\ntext of 4\n"), None),
        ("a change two commits back, the pushed head holds the old text", two_back, "RULINGS-CHANGED"),
        ("a name removed from a closed volume, with its line and its seal", scrub_closed, None),
    ]
    assert len(cases) == BASE_CASES
    failures = []
    for name, plant, code in cases:
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
            root = Path(tmp)
            fixture(root, fixture_volume(1, 1, 2), fixture_volume(2, 3))
            subprocess.run(["git", "init", "-q", "-b", "main", tmp], check=True, capture_output=True)
            _commit(root, "base")
            plant(root)
            try:
                found = check_recorded(root)
            except RegisterError as exc:
                found = [str(exc)]
            if (code is None and found) or (code and not any(d.startswith(code) for d in found)):
                failures.append("{}: expected {}, got {}".format(name, code, [d[:90] for d in found]))
    return failures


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
        ("a conflict marker in a volume", lambda r: _edit(r, v2, "text of 3", "text of 3\n=======\n"),
         "RULINGS-CONFLICT"),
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
    failures += _base_cases()
    total = len(cases) + len(seals) + BASE_CASES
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
    sub.add_parser("check")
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
    return cmd_find(Path(args.root), getattr(args, "number", None), args.cmd == "show")


if __name__ == "__main__":
    sys.exit(main())
