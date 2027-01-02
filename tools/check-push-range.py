#!/usr/bin/env python3
"""PUSH-RANGE gate: nothing private and nothing large in ANY commit that a push publishes, not only in its last tree.

A tree gate (tools/check-proof-pii.py) sees the tip. A name that one commit adds and the next removes is public all the
same. This gate reads every new blob, path, message, identity and tag text of the range, and the text of a pull request.
Readers: UTF-8, UTF-16, UTF-32, Windows-1252; gzip, xz, bzip2, zip, tar (inside of each other); the text of Word and other XML
documents without its tags; PNG text and EXIF blocks, PDF streams, the strings of any other binary file. A line with escapes (JSON,
percent, HTML) is read a second time without them. A line that the published side already holds at the same path is not new.

What it refuses (it prints the class and the place, NEVER the text: a CI log is public; every output goes through say()):
  * each rule of tools/check-proof-pii.py (Windows home, machine SID, host-name shapes);
  * a home without a drive (/Users/<x>, /home/<x>) and its folder form with dashes, unless <x> is a placeholder;
  * this machine's own account and host name, read live, never written down;
  * the names of other machines and accounts: <git common dir>/cfd-private-names, one a line (it cannot enter git), and in CI the
    secret CFD_PII_NAMES, given as CFD_PII_HOSTNAMES. A name counts as a whole word: beside it stands no letter and no digit;
  * a key of a known provider, a private-key block, an address at a mail provider for persons, a private network address;
  * a blob over 1 MiB at a new path, outside LARGE_OK and tools/proof-size-allowlist.txt;
  * a new or changed picture without a `Pictures-seen: <who>` line in the message of its commit: no tool here reads pixels;
  * a range that holds a commit of REPLACED_ROOTS (history that a rewrite replaced); a tag on a file or a folder;
  * a range that holds a commit of NEVER_COMMITS, or a file at one of NEVER_PATHS that origin/main does not hold: a squash or a cherry-pick
    hides the history, and not the path. A file may go out once it is decided: its path leaves the list by a join, or the full name of the
    ref stands on a line of <git common dir>/cfd-may-leave (it cannot enter git; only the paths are let go by it, never a commit). Each
    push that uses such a line is written to cfd-may-leave.log beside it, before it goes; when that cannot be written, nothing goes.

A false red (an account name that is a common word) and a decided case get an entry in tools/push-range-allow.txt of the pushed tip.
Six columns with a tab between: kind, uses, class, place, id, reason. An entry holds for one class at one place and no other:
  line     that exact text at that path, `uses` times in one version of the file; `--allow-id <path> <line number>` writes the entry
  blob     that class in that version of that file: a picture of before this gate, a planted name in an old version
  author   an author address that its owner decided to publish; `--allow-id --author` writes the entry of your own
An entry that the other side does not have yet is printed as `new exception`, by the hook, by CI and by the readiness ring.

A binary file is noise: a name of two or three letters counts there only when it is on the list and stands alone between other bytes.

usage: check-push-range.py --hook <remote> <url>  lines of git's pre-push on stdin
       check-push-range.py --range <base>..<tip>  an empty base means: all of tip
       check-push-range.py --history <commit>     exit 1 when its history holds a commit that never leaves (tools/focus.py)
       check-push-range.py --ci                   the event of GitHub Actions (push, tag, pull request, comment, review)
       check-push-range.py --check-active         exit 1 unless this clone runs tools/hooks/pre-push before a push
       check-push-range.py --new-exceptions       the entries of HEAD that origin/main does not have
       check-push-range.py --allow-id <path> <line number> | --author
       check-push-range.py --self-test [--light]  --light: each class once, without the ranges, refs, events and pushes
       --root <folder> with any of them; --debug on a terminal shows the detail of a crash
Exit 0 clean, 1 refused, 2 not checked. What the remote does not surely have is judged; a range that cannot be known is never a pass.
Ring: before each push (hook), each push to main and of a tag and each pull request (range.yml), the readiness ring (--check-active).
Known gap: `git push --no-verify` skips the hook and leaves no trace. CI then finds it on main, on a tag and in a pull request, after
the publication; on any other branch nobody does.
"""
from __future__ import annotations

import bz2
import collections
import datetime
import getpass
import gzip
import hashlib
import html
import importlib.util
import io
import json
import lzma
import os
from pathlib import Path
import platform
import re
import socket
import subprocess
import sys
import tarfile
import tempfile
import traceback
import unicodedata
import urllib.parse
import zipfile
import zlib



def crash(kind, problem, trace):
    """The last resort, set before anything else can fail: one line and no path. The detail only for a person at a terminal."""
    if "--debug" in sys.argv and sys.stderr.isatty():
        sys.__excepthook__(kind, problem, trace)
        return
    lines = [str(frame.lineno) for frame in traceback.extract_tb(trace) if frame.filename == __file__]
    sys.stdout.write(f"PUSH-RANGE NOT CHECKED: {kind.__name__} at line {' > '.join(lines)} of the gate. This is no pass.\n")


sys.excepthook = crash
TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        _stream.reconfigure(encoding="utf-8", errors="replace")

LIMIT = 1_048_576
UNPACK_LIMIT = 256 * 1024 * 1024
DEPTH = 4
ZERO = re.compile(r"^0+$")
# The first commit of a history that was rewritten. Filled by the repair commit of that rewrite; a range that holds one is refused.
REPLACED_ROOTS: tuple[str, ...] = ()
# Histories that never leave this computer, each by its first commit that must not (the plan of 2027-01-01; Ruling 480 D2; Security, 2027-01-02).
NEVER_COMMITS = {
    "0dc2507267e4375b3c0be1157451c41e993ccdd4": "the Azure tool",
    "5c0606e31ee5334e38ffa91a5797ae4e61520495": "the first Azure and foil import specs",
    "21245cf907210457f6e69967fa70dc7e2c0281c5": "the measuring code of FR-037",
}
NEVER_PATHS = re.compile(r"""(?x)(?:^|/)(?:tools/azure/ | src/CfdWorkbench\.(?:Azure|Node)/ | (?:src|tests)/(?:.*/)?[^/]*[Aa]zure[^/]*$ |
    docs/notes/azure- | \.github/workflows/azure- | docs/proof/fr037-pause/ | tests/(?:.*/)?Fr037Probe\.cs$)""")
MAY_LEAVE = "cfd-may-leave"
# Product data, and the append-only records and derived views that are over the limit today.
LARGE_OK = frozenset({
    "src/CfdWorkbench.Analysis/NeuralFoil/weights.bin", "docs/audit/audit-log.jsonl", "docs/audit/audit-data.js",
    "docs/docs-index.js", "docs/notes/rulings.md", "docs/notes/rulings.html",
})
ALLOW = "tools/push-range-allow.txt"
PLACEHOLDERS = frozenset("""public shared default name user username you me someone somebody account example runner runneradmin
    ubuntu root vscode codespace alice bob jane jdoe john doe host x xx xxx foo linuxbrew cfdw all""".split())
GENERIC_ACCOUNTS = PLACEHOLDERS | {"admin", "administrator", "system", "build", "agent", "actions", "test", "git"}
HOME = re.compile(r"(?<![\w.<>}])(?:[\\/]+Users|/home)[\\/]+([A-Za-z0-9_][\w.-]*)")
HOME_DASH = re.compile(r"(?:^|[^A-Za-z0-9])-?-(?:Users|home)-([A-Za-z0-9_.]+)-")
MAIL = re.compile(r"""(?ix)[\w.+-]{2,64}@(?:gmail|googlemail|hotmail|outlook|live|msn|yahoo|ymail|rocketmail|aol|icloud|me|mac|gmx|web|mail|email
    |t-online|freenet|posteo|mailbox|proton|protonmail|pm|tuta|tutanota|fastmail|hey|zoho|yandex|qq|163|126|sina|naver|daum|comcast|verizon|att|sbcglobal
    |bellsouth|cox|charter|btinternet|sky|virginmedia|ntlworld|orange|wanadoo|free|laposte|sfr|libero|tiscali|bluewin|telenet|ziggo|xs4all|shaw|rogers|bigpond|optusnet)
    \.(?:com|net|org|de|at|ch|fr|it|nl|be|uk|ca|au|us|eu|cn|jp|kr|ru|in|br|es|me|io|email|(?:co|com)\.[a-z]{2})\b""")
ADDRESS = re.compile(r"[\w.+-]{1,64}@[\w-]+(?:\.[\w-]+)+")
OCTET = r"(?:25[0-5]|2[0-4]\d|1?\d?\d)"
# A dotted number after a comparison or the word version, or glued to a word, is a version (libcurand >= 10.4.2.66).
VERSION_BEFORE = re.compile(r"(?i)(?:[<>~^]=?\s*|\(=\s*|\bversion\W{0,3}|\bv)$")
NETWORK = re.compile(r"(?<![\w.+-])(?:10\." + OCTET + r"|192\.168|172\.(?:1[6-9]|2\d|3[01]))\." + OCTET + r"\." + OCTET + r"(?![\w.-]*\w)"
                     r"|(?i:(?<![\w:.])(?:f[cd][0-9a-f]{2}|fe80):(?:[0-9a-f]{0,4}:){1,6}[0-9a-f]{0,4}(?![\w:]))")
PLANTED = re.compile(r"(?i)test|fake|canary|synthetic|dummy|example|not-a|never|planted|secret|placeholder")
KEYS = tuple((name, re.compile(rx)) for name, rx in (
    ("github", r"\b(?:gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{60,})"),
    ("anthropic", r"\bsk-ant-[A-Za-z0-9_-]{60,}"),
    ("openai", r"\bsk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{44,}"),
    ("xai", r"\bxai-[A-Za-z0-9]{40,}"),
    ("aws", r"\b(?:AKIA|ASIA)[A-Z0-9]{16}\b"),
    ("google", r"\bAIza[A-Za-z0-9_-]{35}"),
    ("slack", r"\bxox[abprs]-[A-Za-z0-9-]{20,}"),
    ("azure-storage", r"AccountKey=[A-Za-z0-9+/=]{60,}"),
    ("azure-sas", r"[?&]sig=[A-Za-z0-9%+/=]{40,}"),
    ("private-key", r"^\s*-----BEGIN [A-Z ]*PRIVATE KEY-----\s*$"),
))
PICTURE = re.compile(r"(?i)\.(?:png|jpe?g|gif|webp|bmp|tiff?|heic|mp4|mov|webm|avi)$")
SEEN = re.compile(r"(?mi)^Pictures-seen:[ \t]*\S")


def load_gate():
    spec = importlib.util.spec_from_file_location("check_proof_pii", TOOLS / "check-proof-pii.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


GATE = load_gate()


class NotChecked(Exception):
    """The range cannot be known or read: exit 2, never a pass."""


def git_env() -> dict[str, str]:
    """No replaced objects, and no trace: GIT_TRACE and its kin write paths to stderr."""
    return {**{k: v for k, v in os.environ.items() if not k.startswith(("GIT_TRACE", "GIT_CURL_VERBOSE"))}, "GIT_NO_REPLACE_OBJECTS": "1"}


def git(repo, *args, data=None, check=True, timeout=None) -> bytes:
    done = subprocess.run(["git", "-c", "core.quotepath=off", "-C", str(repo), *args], capture_output=True, input=data, timeout=timeout,
                          env=git_env())
    if check and done.returncode:
        raise NotChecked(f"git {args[0]} failed with exit {done.returncode}")
    return done.stdout


# ---------------------------------------------------------------- output

class Out:
    """The names that this run knows. say() is the only place of this file that prints."""
    patterns: list = []
    words: list = []   # the names themselves, for the readers of binary files


def say(text: str):
    """Print, but never a private text: a known name, or anything that a rule of this gate would refuse, is withheld."""
    for line in str(text).split("\n"):
        for rx in Out.patterns:
            line = rx.sub("<private>", line)
        print("<a line that holds a private text is withheld>" if classes_of(line, [], []) else line)


# ---------------------------------------------------------------- names

def short_hosts() -> set[str]:
    """This machine's names, three letters and more; the PII gate leaves out those under four."""
    names = {n.strip().lower() for n in (socket.gethostname(), platform.node(), os.environ.get("COMPUTERNAME", ""))}
    return {n for n in names | {n.split(".")[0] for n in names} if len(n) >= 3 and n not in GATE.GENERIC_HOSTS}


def secret_names() -> list[str]:
    """The secret of CI, with commas or line breaks. Whoever pastes it from a file may paste a byte order mark with it."""
    text = os.environ.get("CFD_PII_HOSTNAMES", "").replace("\u00ef\u00bb\u00bf", "")
    return [n for n in (part.strip(" \t\r\"'\ufeff\u200b") for part in re.split(r"[,;\n]", text)) if n]


def live_names(repo) -> tuple[list[str], list[str]]:
    """(accounts and listed names, hosts) of the running machine and of this clone. Nothing of it is ever printed."""
    accounts = {os.environ.get("USERNAME", ""), os.environ.get("USER", ""), Path.home().name}
    try:
        accounts.add(getpass.getuser())
    except (OSError, KeyError, ImportError):
        pass
    accounts = {a.lower() for a in accounts if len(a) >= 3 and a.lower() not in GENERIC_ACCOUNTS}
    listed = set(secret_names())
    file = Path(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").decode("utf-8").strip()) / "cfd-private-names"
    if file.is_file():
        text = decode(file.read_bytes())
        if text is None:
            raise NotChecked("the list cfd-private-names of this clone is no text")
        listed |= {line.strip(" \t\r\ufeff\u200b") for line in text.splitlines()}
    return sorted(accounts | {n.lower() for n in listed if len(n) >= 2 and not n.startswith("#")}), sorted(short_hosts())


def name_patterns(names):
    """A whole word: beside it stands no letter and no digit of any script. A hyphen, an underscore and a dot are borders."""
    return [re.compile(r"(?<![^\W_])" + re.escape(unicodedata.normalize("NFC", n)) + r"(?![^\W_])", re.IGNORECASE) for n in names]


# ---------------------------------------------------------------- readers

def decode(data: bytes) -> str | None:
    """The text of a file, or None for a binary one. UTF-32 comes first: its mark begins like that of UTF-16."""
    head = data[:4096]
    if head[:4] in (b"\xff\xfe\0\0", b"\0\0\xfe\xff"):
        return data.decode("utf-32", "replace")
    if len(head) >= 8 and b"\0" in head:
        cells = len(head) // 4
        for name, zero in (("utf-32-le", (2, 3)), ("utf-32-be", (0, 1))):
            if all(sum(head[4 * i + z] == 0 for i in range(cells)) >= 0.95 * cells for z in zero):
                return data.decode(name, "replace")
    text = GATE.decode_text(data)
    if text is not None and "\ufffd" in text and b"\0" not in head:
        return text + "\n" + data.decode("cp1252", "replace")   # no UTF-8: read it as Windows wrote it too
    return text


def strings(data: bytes, least: int = 4) -> str:
    """The readable runs of a binary file, one byte and two bytes a letter."""
    size = str(least).encode()
    runs = [m.group(0).decode("latin-1") for m in re.finditer(rb"[\x20-\x7e]{" + size + rb",}", data)]
    runs += [m.group(0).decode("utf-16-le", "replace") for m in re.finditer(rb"(?:[\x20-\x7e]\0){" + size + rb",}", data)]
    # A short name that is on the list, alone between other bytes; a name with an accent, which is no run of ASCII.
    low = data.lower()
    for word in Out.words:
        for code in ("utf-8", "cp1252", "utf-16-le"):
            raw = word.encode(code, "replace")
            if len(word) < least and re.search(rb"(?<![\x20-\x7e])" + re.escape(raw) + rb"(?![\x20-\x7e])", low) or not word.isascii() and raw in low:
                runs.append(word)
                break
    return "\n".join(runs)


def words_of(data: bytes) -> str:
    """The text of a picture: Latin-1 by the standard, UTF-8 by many programs."""
    return strings(data, 2) + "\n" + data.decode("latin-1") + "\n" + data.decode("utf-8", "replace")


def without_tags(data: bytes) -> str:
    """Word splits a word over runs: the text of a paragraph, with the tags taken out."""
    text = decode(data) or ""
    return html.unescape(re.sub(r"<[^<>]*>", "", re.sub(r"</(?:\w+:)?(?:p|si|row|tr|div|title|creator|lastModifiedBy)>", "\n", text)))


def png_texts(data: bytes):
    at = 8
    while at + 8 <= len(data):
        size, kind = int.from_bytes(data[at:at + 4], "big"), data[at + 4:at + 8]
        body = data[at + 8:at + 8 + size]
        at += 12 + size
        if kind == b"IEND":
            break
        if kind == b"IDAT":
            continue
        yield words_of(body)
        # zTXt, iTXt and iCCP hold a zlib stream after a name of unknown length: it starts with 0x78.
        for start in (m.start() for m in re.finditer(b"\x78", body)):
            try:
                yield words_of(unpack_zlib(body[start:]))
                break
            except zlib.error:
                continue
    yield strings(data[at:])


def unpack_zlib(data: bytes) -> bytes:
    return zlib.decompressobj().decompress(data, UNPACK_LIMIT)


def bounded(stream) -> bytes:
    data = stream.read(UNPACK_LIMIT + 1)
    if len(data) > UNPACK_LIMIT:
        raise NotChecked("an archive unpacks to more than 256 MiB")
    return data


def readers(data: bytes, depth: int = 0):
    """Every text of a file, archives opened. An archive that does not open is read as a binary file."""
    if depth > DEPTH:
        raise NotChecked("archives inside of archives, more than four deep")
    try:
        for magic, opener in ((b"\x1f\x8b", gzip.open), (b"\xfd7zXZ\0", lzma.open), (b"BZh", bz2.open)):
            if data.startswith(magic):
                yield strings(data[:300], 2)   # gzip keeps the name of the file in its header
                yield from readers(bounded(opener(io.BytesIO(data))), depth + 1)
                return
        if data.startswith(b"PK\x03\x04"):
            with zipfile.ZipFile(io.BytesIO(data)) as archive:
                yield decode(archive.comment) or strings(archive.comment, 2)
                for item in archive.infolist():
                    yield item.filename + "\n" + item.comment.decode("utf-8", "replace")
                    with archive.open(item) as member:
                        body = bounded(member)
                    yield from readers(body, depth + 1)
                    if item.filename.lower().endswith((".xml", ".rels", ".xhtml", ".html")):
                        yield without_tags(body)
            return
        if data[257:262] == b"ustar":
            with tarfile.open(fileobj=io.BytesIO(data)) as archive:
                for item in archive:
                    yield f"{item.name}\n{item.linkname}\n{item.uname}\n{item.gname}"
                    if item.isfile():
                        yield from readers(bounded(archive.extractfile(item)), depth + 1)
            return
    except (OSError, EOFError, lzma.LZMAError, zlib.error, zipfile.BadZipFile, tarfile.TarError, RuntimeError, ValueError):
        yield strings(data)
        return
    if data.startswith(b"\x89PNG\r\n\x1a\n"):
        yield from png_texts(data)
        return
    if data.startswith(b"%PDF-"):
        yield strings(data)
        for stream in re.finditer(rb"stream\r?\n(.*?)endstream", data, re.DOTALL):
            try:
                yield strings(unpack_zlib(stream.group(1)))
            except zlib.error:
                continue
        return
    text = decode(data)
    yield text if text is not None else strings(data)


# ---------------------------------------------------------------- rules

def is_placeholder(name: str) -> bool:
    return name.lower().rstrip(".") in PLACEHOLDERS or name.startswith("&lt")   # <name>, as HTML writes it


def unescaped(text: str) -> str:
    """The lines that hold escapes, without them: JSON, percent and HTML, twice, because one can lie inside of the other."""
    lines = [line for line in text.split("\n") if ESCAPED.search(line)]
    if not lines:
        return ""
    plain = "\n".join(lines)
    for _ in range(2):
        plain = re.sub(r"\\+(?:u([0-9a-fA-F]{4})|x([0-9a-fA-F]{2}))", lambda m: chr(int(m.group(1) or m.group(2), 16)), plain)
        plain = html.unescape(urllib.parse.unquote(plain))
    return plain.encode("utf-8", "replace").decode("utf-8")


ESCAPED = re.compile(r"\\u[0-9a-fA-F]{4}|\\x[0-9a-fA-F]{2}|%[0-9a-fA-F]{2}|&#\w+;")


def classes_of(text: str, own: list, hosts: list) -> collections.Counter:
    """Class -> count. The matched text does not leave this function."""
    if not text.isascii():
        text = unicodedata.normalize("NFC", text)   # some systems write an accent as a sign of its own
    found = plain_classes(text, own, hosts)
    second = unescaped(text)
    if second:
        found |= plain_classes(second, own, hosts)   # the larger count of the two readings
    return found


def plain_classes(text: str, own: list, hosts: list) -> collections.Counter:
    found = collections.Counter()
    for hit in GATE.scan_text(text, [], []):
        kind = hit.split(":")[0]
        if kind == "windows-user-path" and is_placeholder(re.split(r"[\\/]+", hit)[-1]):
            continue
        found["host name" if kind == "hostname" else "machine SID" if kind == "machine-sid" else "home folder"] += 1
    low = text.lower()
    if "users" in low or "home" in low:
        found["home folder"] += sum(1 for rx in (HOME, HOME_DASH) for m in rx.finditer(text) if not is_placeholder(m.group(1)))
    for kind, patterns in (("private name", own), ("host name", hosts)):
        found[kind] += sum(len(rx.findall(text)) for rx in patterns)
    if "@" in text:
        found["personal mail address"] += len(MAIL.findall(text))
    found["private network address"] += sum(1 for m in NETWORK.finditer(text) if not VERSION_BEFORE.search(text[max(0, m.start() - 14):m.start()]))
    for name, rx in KEYS:
        found["key: " + name] += sum(1 for line in text.split("\n") for m in rx.finditer(line) if not PLANTED.search(m.group(0)))
    return +found


def entry_id(place: str, name: str, text: str) -> str:
    """The exact text, bound to its place and its class. A hash, so the list tells nobody the text."""
    return hashlib.sha256("\0".join((place, name, text.rstrip("\r"))).encode("utf-8", "surrogatepass")).hexdigest()[:20]


AUTHOR, ADDRESS_CLASS, UNSEEN = "author or committer", "personal mail address", "picture not looked at"


def entries(listed: str) -> list[tuple[str, ...]]:
    """(kind, uses, class, place, id, reason) of each entry. A broken entry is an error, not an allowance."""
    found = []
    for number, line in enumerate(listed.splitlines(), 1):
        if line.strip() and not line.startswith("#"):
            cells = tuple(cell.strip() for cell in line.split("\t"))
            if len(cells) != 6 or not all(cells) or cells[0] not in ("line", "blob", "author") or not cells[1].isdigit():
                raise NotChecked(f"{ALLOW}, line {number}: expected kind, uses, class, place, id and reason, with a tab between")
            found.append(cells)
    return found


class Judge:
    """One pushed ref. Nothing that one ref allows or has seen counts for another."""

    def __init__(self, names, hosts):
        self.own, self.hosts, self.seen, self.refusals = name_patterns(names), name_patterns(hosts), set(), []
        self.identities = {}   # class -> the commits: one address stands on many, and one line says so
        self.released = False   # may_leave() of the pushed ref
        self.uses, self.fresh_entries = {}, []   # (kind, place, class, id) -> how often in one version
        Out.patterns, Out.words = [*self.own, *self.hosts], [n.lower() for n in (*names, *hosts)]

    def allow(self, listed: str, published: list[str] = ()):
        """The list of the pushed tip; an entry that no published list has is shown."""
        there = {entry for text in published for entry in text.splitlines()}
        for entry in entries(listed):
            kind, uses, name, place, ident, _ = entry
            self.uses[kind, place, name, ident] = int(uses)
            if "\t".join(entry) not in there and entry not in self.fresh_entries:
                self.fresh_entries.append(entry)

    def classes(self, text: str) -> collections.Counter:
        return classes_of(text, self.own, self.hosts)

    def lines(self, place: str, text: str):
        """(number, how many times so far in this version, line): the second copy of a line is a use of its own."""
        copies = collections.Counter()
        for number, line in enumerate(text.split("\n"), 1):
            copies[line] += 1
            yield number, copies[line], line

    def known(self, place: str, text: str):
        self.seen.update(hash((place, copy, line)) for _, copy, line in self.lines(place, text))

    def text(self, place: str, where: str, text: str, blob: str = ""):
        """Judge each line of a place once: an append-only log repeats its lines in every commit."""
        fresh = []
        for number, copy, line in self.lines(place, text):
            key = hash((place, copy, line))
            if key not in self.seen:
                self.seen.add(key)
                fresh.append((number, copy, line))
        whole = self.classes("\n".join(line for _, _, line in fresh)) if fresh else {}
        if not whole:
            return
        found, at = collections.Counter(), []
        for number, copy, line in fresh:
            here = self.classes(line)
            left = {name: count for name, count in here.items()
                    if copy > self.uses.get(("line", place, name, entry_id(place, name, line)), 0) and not self.uses.get(("blob", place, name, blob))}
            whole = whole - here
            if left:
                found.update(left)
                at.append(number)
        found.update({name: count for name, count in whole.items() if not self.uses.get(("blob", place, name, blob))})   # found over a line break only
        places = f", line {', '.join(str(n) for n in at[:4])}{' and more' if len(at) > 4 else ''}" if at else ""
        self.refusals += [f"{where}{places}: {name}, {count}" for name, count in sorted(found.items())]

    def identity(self, where: str, text: str):
        """An address with an entry is exempt from the class of its entry. A private name inside of it is another class."""
        for name in self.classes(text):
            left = ADDRESS.sub(lambda m: "<decided>" if self.uses.get(("author", AUTHOR, name, entry_id(AUTHOR, name, m.group(0).lower()))) else m.group(0), text)
            if self.classes(left)[name]:
                self.identities.setdefault(name, []).append(where)

    def settle(self) -> list[str]:
        self.refusals += [f"{AUTHOR} of {at[0]}{f' and {len(at) - 1} more' if len(at) > 1 else ''}: {name}" for name, at in sorted(self.identities.items())]
        self.identities = {}
        return self.refusals

    def place(self, path: str) -> str:
        """A path that is itself private is not printed."""
        return "<a path that holds a private name>" if self.classes(path) else path


def show_exceptions(fresh: list[tuple[str, ...]]):
    """For the reader of a push: each new exception with its place, its class and its reason."""
    groups = collections.defaultdict(list)
    for kind, uses, name, place, _, reason in fresh:
        groups[(name, reason) if kind == "blob" else (name, reason, place)].append((place, uses))
    for (name, reason, *_), at in groups.items():
        more = f" and {len(at) - 1} more" if len(at) > 1 else ""
        say(f"PUSH-RANGE new exception: {at[0][0]}{more}, {name}, {at[0][1]} use(s), {reason}")


# ---------------------------------------------------------------- the range

def holds(repo, root: str, tip: str) -> bool:
    """Is `root` an ancestor of `tip`? An unknown root (exit 128) is no ancestor: this clone does not have the old history."""
    return subprocess.run(["git", "-C", str(repo), "merge-base", "--is-ancestor", root, tip], capture_output=True,
                          env=git_env()).returncode == 0


def large_allowed(repo, tip: str) -> set[str]:
    listed = git(repo, "show", f"{tip}:tools/proof-size-allowlist.txt", check=False).decode("utf-8", "replace")
    return set(LARGE_OK) | {line.rpartition("\t")[0] for line in listed.splitlines() if "\t" in line and not line.startswith("#")}


def allow_list(repo, commit: str) -> str:
    return git(repo, "show", f"{commit}:{ALLOW}", check=False).decode("utf-8", "replace")


def may_leave(repo, ref: str) -> bool:
    """Was it decided that this ref may publish files at NEVER_PATHS? The decision is a line on this computer, and never one in the pushed tree."""
    listed = Path(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").decode("utf-8").strip()) / MAY_LEAVE
    return listed.is_file() and ref in listed.read_text(encoding="utf-8").splitlines()


def log_release(repo, ref: str, sha: str) -> None:
    """One line for each use of the release: when, which ref, which commit. Without its trace there is no release."""
    log = Path(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").decode("utf-8").strip()) / (MAY_LEAVE + ".log")
    try:
        with log.open("a", encoding="utf-8", newline="\n") as stream:
            stream.write(f"{datetime.datetime.now(datetime.UTC):%Y-%m-%dT%H:%M:%SZ}\t{ref}\t{sha}\n")
    except OSError as error:
        raise NotChecked(f"the use of {MAY_LEAVE} cannot be logged ({type(error).__name__})") from None


def history(repo, tip: str, never=None) -> int:
    """For a tool that publishes the files of `tip` without its history: the history is looked at all the same."""
    if git(repo, "rev-parse", "--is-shallow-repository").strip() != b"false":
        raise NotChecked("this clone is shallow, so the history is not known")
    tip = git(repo, "rev-parse", "--verify", tip + "^{commit}").decode("ascii").strip()
    for root, what in (NEVER_COMMITS if never is None else never).items():
        if holds(repo, root, tip):
            say(f"PUSH-RANGE FAIL: commit {root[:9]} ({what}) is in this history, and that never leaves this computer")
            return 1
    say("PUSH-RANGE ok: no history that never leaves")
    return 0


def check_range(repo, bases: list[str], tip: str, judge: Judge, replaced=REPLACED_ROOTS, never=tuple(NEVER_COMMITS)) -> int:
    """Judge every commit that `tip` holds and no base holds. Returns the number of commits."""
    shallow, common = git(repo, "rev-parse", "--path-format=absolute", "--is-shallow-repository", "--git-common-dir").decode("utf-8").splitlines()
    if shallow != "false":
        raise NotChecked("this clone is shallow, so the start of the range is not known (remedy: git fetch --unshallow)")
    if (Path(common) / "info" / "grafts").exists():
        raise NotChecked("info/grafts changes what git shows of the history")
    judge.allow(allow_list(repo, tip), [allow_list(repo, base) for base in bases])
    span = [tip, *("^" + b for b in bases)]
    commits = git(repo, "rev-list", "--reverse", *span).decode("ascii").split()
    for root in replaced:
        if root in commits or holds(repo, root, tip):
            judge.refusals.append(f"commit {root[:9]}: this range holds the history that was replaced; never push it, never merge it")
            return len(commits)
    for root in never:
        if root in commits or holds(repo, root, tip):
            judge.refusals.append(f"commit {root[:9]}: this history never leaves this computer")
            return len(commits)
    if not commits:
        return 0
    messages, stored, at = {}, git(repo, "cat-file", "--batch", data="\n".join(commits).encode("ascii") + b"\n"), 0
    for commit in commits:
        end = stored.index(b"\n", at)
        size = int(stored[at:end].split()[2])
        head, _, message = stored[end + 1:end + 1 + size].decode("utf-8", "replace").partition("\n\n")
        at = end + size + 2
        messages[commit] = message
        judge.text("commit message", f"commit {commit[:9]}, message", message)
        judge.identity(f"commit {commit[:9]}", "\n".join(
            line for line in head.split("\n") if line.startswith(("author ", "committer "))))
    allowed, published, blobs = large_allowed(repo, tip), {}, []
    log = git(repo, "log", "--format=%x01%H", "--raw", "--no-abbrev", "--no-renames", "-m", "--root", "-z", *span)
    commit, fields = "", log.decode("utf-8", "surrogateescape").split("\0")
    at = 0
    while at < len(fields):
        field = fields[at].strip("\n")
        at += 1
        if field.startswith("\x01"):
            commit, _, field = field[1:].partition("\n")
            field = field.strip("\n")
        if not field.startswith(":"):
            continue
        path = fields[at]
        at += 1
        _, mode, _, blob, status = field.split(" ")
        if status[0] != "D" and mode != "160000":
            blobs.append((commit, blob, path))
    new = {line.split(" ")[0] for line in git(repo, "rev-list", "--objects", *span).decode("utf-8", "replace").split("\n")}
    done, paths, placed, unseen = set(), set(), set(), collections.Counter()
    on_main = None
    # The size of every blob at every path that is new there, an old blob at a new path too.
    asked = sorted({blob for _, blob, _ in blobs})
    sizes = dict(line.split() for line in git(repo, "cat-file", "--batch-check=%(objectname) %(objectsize)",
                                              data="\n".join(asked).encode("ascii") + b"\n").decode("ascii", "replace").splitlines()) if asked else {}
    with subprocess.Popen(["git", "-C", str(repo), "cat-file", "--batch"], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.DEVNULL, env=git_env()) as store:
        def read(name: str) -> bytes | None:
            if "\n" in name:
                raise NotChecked("a path with a line break")
            store.stdin.write(name.encode("utf-8", "surrogateescape") + b"\n")
            store.stdin.flush()
            head = store.stdout.readline().split()
            if head[-1] == b"missing" or len(head) != 3 or head[1] != b"blob":
                if len(head) == 3 and head[1] != b"blob":
                    store.stdout.read(int(head[2]) + 1)
                return None
            data = store.stdout.read(int(head[2]))
            store.stdout.read(1)
            return data

        for commit, blob, path in blobs:
            if path not in paths:
                paths.add(path)
                shown = judge.place(path)
                if not judge.released and NEVER_PATHS.search(path):
                    if on_main is None:
                        on_main = set(git(repo, "ls-tree", "-r", "-z", "--name-only", "refs/remotes/origin/main", check=False).decode("utf-8", "surrogateescape").split("\0"))
                    if path not in on_main:
                        judge.refusals.append(f"commit {commit[:9]}, {shown}: a path that never leaves this computer (NEVER_PATHS), and origin/main does not hold it")
                if shown != path:
                    judge.refusals.append(f"commit {commit[:9]}: {shown}")
            if (blob, path) not in placed:
                placed.add((blob, path))
                if not sizes.get(blob, "").isdigit():
                    raise NotChecked(f"blob {blob[:9]} is not here")
                if int(sizes[blob]) > LIMIT and path not in allowed and not path.startswith(".agents/log/") and not any(
                        git(repo, "rev-parse", "-q", "--verify", f"{base}:{path}", check=False).decode("ascii").strip() == blob for base in bases):
                    judge.refusals.append(f"commit {commit[:9]}, {judge.place(path)}: {sizes[blob]} bytes, over {LIMIT}")
            if (blob, path) in done or blob not in new:
                continue
            done.add((blob, path))
            data = read(blob)
            if data is None:
                raise NotChecked(f"blob {blob[:9]} cannot be read")
            if PICTURE.search(path) and not SEEN.search(messages.get(commit, "")) and not judge.uses.get(("blob", path, UNSEEN, blob)):
                unseen[commit] += 1
            if path not in published:
                published[path] = True
                for base in bases:
                    before = read(f"{base}:{path}")
                    if before is not None:
                        for text in readers(before):
                            judge.known(path, text)
            for text in readers(data):
                judge.text(path, f"commit {commit[:9]}, {judge.place(path)}", text, blob)
    judge.refusals += [f"commit {c[:9]}: {n} new picture(s) and no line `Pictures-seen: <who>` in its message: look at them first"
                       for c, n in unseen.items()]
    return len(commits)


def finish(judges: list[Judge], commits: int, what: str) -> int:
    refusals = list(dict.fromkeys(line for judge in judges for line in judge.settle()))
    show_exceptions(list(dict.fromkeys(entry for judge in judges for entry in judge.fresh_entries)))
    for line in refusals[:60]:
        say("PUSH-RANGE: " + line)
    if len(refusals) > 60:
        say(f"PUSH-RANGE: and {len(refusals) - 60} more")
    if refusals:
        say(f"PUSH-RANGE FAIL: {len(refusals)} finding(s) in {commits} new commit(s) of {what}. Nothing is printed of the text itself.")
        say("  remedy: change the commit that adds it (a later commit does not take it out of the range), then push again")
        say(f"  a false red: give it an entry with its reason in {ALLOW} (`--allow-id <path> <line number>` writes it)")
        say("  --no-verify is no way out: CI judges main, tags and pull requests again and will be red, after the text is public")
        return 1
    say(f"PUSH-RANGE ok: {commits} new commit(s) of {what}" + ("" if commits else "; the other side surely has them all"))
    return 0


def new_judge(repo) -> Judge:
    return Judge(*live_names(repo))


def exists(repo, commit: str) -> bool:
    return bool(commit) and not ZERO.match(commit) and bool(git(repo, "rev-parse", "-q", "--verify", commit + "^{commit}", check=False))


def surely_there(repo, url: str) -> set[str]:
    """The commits that the remote names at this moment. A remote-tracking ref is a memory and no proof, so it does not count."""
    try:
        listed = git(repo, "-c", "http.lowSpeedLimit=1000", "-c", "http.lowSpeedTime=20", "ls-remote", url, timeout=60).decode("utf-8", "replace")
    except (NotChecked, subprocess.TimeoutExpired):
        say("PUSH-RANGE: the remote does not answer, so every commit counts as new")
        return set()
    asked = "".join(f"{line.split()[0]}^{{commit}}\n" for line in listed.splitlines() if line.strip())
    answers = git(repo, "cat-file", "--batch-check=%(objectname) %(objecttype)", data=asked.encode("ascii")).decode("utf-8", "replace")
    return {line.split()[0] for line in answers.splitlines() if line.endswith(" commit")}


def pushed(repo, judge: Judge, sha: str, bases: set[str]) -> int:
    """One pushed object: a commit, or a tag with its text and what it points to."""
    for _ in range(10):
        kind = git(repo, "cat-file", "-t", sha).decode("ascii").strip()
        if kind == "commit":
            return check_range(repo, sorted(bases), sha, judge)
        if kind != "tag":
            judge.refusals.append(f"a pushed ref points to a {kind}, not to a commit: its content belongs to no range")
            return 0
        body = git(repo, "cat-file", "tag", sha).decode("utf-8", "replace")
        head, _, text = body.partition("\n\n")
        judge.text("tag text", "the text of a pushed tag", text)
        judge.text("tag name", "the name of a pushed tag", "\n".join(line for line in head.split("\n") if line.startswith("tag ")))
        sha = head.split("\n")[0].split(" ")[1]
        if git(repo, "cat-file", "-t", sha).strip() == b"commit":
            judge.allow(allow_list(repo, sha), [allow_list(repo, base) for base in bases])
        judge.identity("a pushed tag", "\n".join(line for line in head.split("\n") if line.startswith("tagger ")))
    raise NotChecked("a tag of a tag of a tag, more than ten deep")


def hook(repo, url: str, lines: list[str], judge_for=None) -> int:
    judges, total, there = [], 0, None
    for line in lines:
        _, local, name, old = line.split(" ")
        if ZERO.match(local):
            continue   # a deletion publishes nothing
        if there is None:
            there = surely_there(repo, url)
        judge = (judge_for or new_judge)(repo)   # one for each ref: what one tip allows, another tip does not
        judges.append(judge)
        judge.text("ref name", "the name of a pushed ref", name)
        judge.released = may_leave(repo, name)
        if judge.released:
            log_release(repo, name, local)
            say(f"PUSH-RANGE: the paths that never leave were let go for this ref by a line of {MAY_LEAVE}")
        total += pushed(repo, judge, local, there | ({old} if exists(repo, old) else set()))
    return finish(judges, total, "this push")


def ci(repo) -> int:
    event_path, kind = os.environ.get("GITHUB_EVENT_PATH", ""), os.environ.get("GITHUB_EVENT_NAME", "")
    if not event_path:
        raise NotChecked("GITHUB_EVENT_PATH is not set: this is not a run of GitHub Actions")
    event = json.loads(Path(event_path).read_text(encoding="utf-8"))
    judge, total, repository = new_judge(repo), 0, event.get("repository") or {}
    if not secret_names():
        # GitHub gives no secret to a run for a fork. Anywhere else its absence means that half of the gate is off.
        head = ((event.get("pull_request") or {}).get("head") or {}).get("repo") or {}
        if not (repository.get("fork") or (kind == "pull_request" and head.get("full_name") != repository.get("full_name"))):
            raise NotChecked("the secret CFD_PII_NAMES is not set in this repository, so no private name can be found")
        say("PUSH-RANGE WARNING: names not checked. This run is for a fork, and GitHub gives it no secret; the shapes are checked")
    for part in ("pull_request", "issue", "comment", "review"):
        for field in ("title", "body"):
            judge.text(f"{part} {field}", f"the {field} of the {part.replace('_', ' ')}", (event.get(part) or {}).get(field) or "")
    if kind == "push":
        base, tip = event["before"], event["after"]
        if ZERO.match(tip):
            return finish([judge], 0, "the deletion of a ref")
        judge.text("ref name", "the name of the pushed ref", event["ref"])
        if event["ref"].startswith("refs/tags/"):
            # main has its own run; the checkout fetched it just now. The workflow fetches the tag itself.
            bases = {git(repo, "rev-parse", "refs/remotes/origin/main").decode("ascii").strip()}
            total = pushed(repo, judge, git(repo, "rev-parse", event["ref"]).decode("ascii").strip(), bases)
        else:
            if not exists(repo, base) and not ZERO.match(base):
                say("PUSH-RANGE: the commit before this push is not here (a forced push): every commit is read")
            total = pushed(repo, judge, tip, {base} if exists(repo, base) else set())
    elif kind == "pull_request":
        pull = event["pull_request"]
        judge.text("ref name", "the branch name of the pull request", pull["head"]["ref"])
        if not exists(repo, pull["base"]["sha"]) or not exists(repo, pull["head"]["sha"]):
            raise NotChecked("the commits of the pull request are not here: check out with fetch-depth 0")
        total = pushed(repo, judge, pull["head"]["sha"], {pull["base"]["sha"]})
    return finish([judge], total, f"the event {kind}")


# ---------------------------------------------------------------- is the hook on

def check_active(repo) -> int:
    """Does git run tools/hooks/pre-push in this clone, and is it the committed one?"""
    folder = Path(git(repo, "rev-parse", "--path-format=absolute", "--git-path", "hooks").decode("utf-8").strip())
    running, ours = folder / "pre-push", TOOLS / "hooks" / "pre-push"
    problem = ""
    if not running.is_file():
        problem = "git runs no pre-push hook here"
    elif running.read_bytes().replace(b"\r\n", b"\n") != ours.read_bytes().replace(b"\r\n", b"\n"):
        problem = "the pre-push hook that git runs is not tools/hooks/pre-push of this tree"
    elif os.name != "nt" and not os.access(running, os.X_OK):
        problem = "the pre-push hook is not executable, so git skips it"
    elif not (running.parent.parent / "check-push-range.py").is_file():
        problem = "the pre-push hook stands alone: its tool is not beside it"
    if problem:
        say(f"PUSH-RANGE-INACTIVE: {problem}\n  remedy: bash tools/setup-clone.sh")
        return 1
    say("PUSH-RANGE hook is active")
    return 0


# ---------------------------------------------------------------- self-test

def self_test(light: bool = False) -> int:
    """Each class is planted in a MIDDLE commit that the next commit takes out again. Fixtures are assembled from parts."""
    bs, who, box = "\\", "zor" + "kan", "qx" + "fake" + "box9"
    home_mac, home_win = f"/Us" + f"ers/{who}/work", f"C:{bs}Us" + f"ers{bs}{who}{bs}work"
    sid = "S-1-5-" + "21-1234567890-2345678901-3456789012"
    tar = io.BytesIO()
    with tarfile.TarFile(fileobj=tar, mode="w") as archive:
        item = tarfile.TarInfo("a.txt")
        body = home_mac.encode()
        item.size = len(body)
        archive.addfile(item, io.BytesIO(body))
    packed = io.BytesIO()
    with zipfile.ZipFile(packed, mode="w") as archive:
        archive.writestr("inner.gz", gzip.compress(home_mac.encode()))
    noted, word = io.BytesIO(), io.BytesIO()
    with zipfile.ZipFile(noted, mode="w") as archive:
        archive.comment = home_mac.encode()
    with zipfile.ZipFile(word, mode="w") as archive:
        archive.writestr("word/document.xml", f"<w:p><w:r><w:t>{who[:3]}</w:t></w:r><w:r><w:t>{who[3:]}</w:t></w:r></w:p>")
    escaped = json.dumps(home_mac).replace("/", "\\u002f").replace("U", "\\u0055")

    def png(kind: bytes, body: bytes) -> bytes:
        return b"".join([b"\x89PNG\r\n\x1a\n", *(len(b).to_bytes(4, "big") + k + b + zlib.crc32(k + b).to_bytes(4, "big")
                                                for k, b in ((b"IHDR", bytes(13)), (kind, body), (b"IEND", b"")))])

    seen = "\n\nPictures-seen: self-test\n"
    cases = [  # label, path, content, message, class that must be named
        ("the Azure tool", "tools/azure/a.py", b"x", "m", "never leaves"),
        ("a test of it", "tests/X.Tests/AzureAbcTests.cs", b"x", "m", "never leaves"),
        ("the measuring code of FR-037", "docs/proof/fr037-pause/run.sh", b"x", "m", "never leaves"),
        ("a home with a drive", "a.txt", home_win.encode(), "m", "home folder"),
        ("a home without a drive", "a.txt", home_mac.encode(), "m", "home folder"),
        ("a Linux home", "a.txt", f"/ho" f"me/{who}/x".encode(), "m", "home folder"),
        ("a home as a folder name", "a.txt", f"x/-Us" f"ers-{who}-work/y".encode(), "m", "home folder"),
        ("this machine's account alone", "a.txt", f"-rw-r--r-- 1 {who} staff".encode(), "m", "private name"),
        ("this machine's host name", "a.txt", f"seen on {box.upper()} today".encode(), "m", "host name"),
        ("a machine SID", "a.txt", sid.encode(), "m", "machine SID"),
        ("a solver banner", "a.log", f"Host   : {'zo' 'rkpc'}".encode(), "m", "host name"),
        ("UTF-16 without a mark", "a.txt", home_win.encode("utf-16-le"), "m", "home folder"),
        ("gzip", "a.gz", gzip.compress(home_mac.encode()), "m", "home folder"),
        ("tar in xz", "a.tar.xz", lzma.compress(tar.getvalue()), "m", "home folder"),
        ("gzip in zip", "a.zip", packed.getvalue(), "m", "home folder"),
        ("a binary file, two bytes a letter", "a.dll", b"\0\1\2\xff" + home_win.encode("utf-16-le") + b"\xff\0", "m", "home folder"),
        ("compressed text in a picture", "a.png", png(b"zTXt", b"Comment\0\0" + zlib.compress(home_mac.encode())), "m" + seen, "home folder"),
        ("EXIF of a picture", "a.png", png(b"eXIf", b"MM\0*" + home_mac.encode()), "m" + seen, "home folder"),
        ("a stream of a PDF", "a.pdf", b"%PDF-1.7\nstream\n" + zlib.compress(home_mac.encode()) + b"\nendstream", "m", "home folder"),
        ("a picture that nobody looked at", "a.png", png(b"tEXt", b"a\0b"), "m", "Pictures-seen"),
        ("a key", "a.txt", ("gh" "p_" + "A1b2" * 10).encode(), "m", "key: github"),
        ("a private key", "a.pem", ("-----BEGIN " "PRIVATE KEY-----\nAAAA\n").encode(), "m", "key: private-key"),
        ("a personal address", "a.txt", ("zork.an@" "gmail.com").encode(), "m", "personal mail address"),
        ("a large file", "docs/big.bin", bytes(LIMIT + 1), "m", "bytes, over"),
        ("a private path", f"x/{who}/a.txt", b"clean", "m", "a path that holds a private name"),
        ("a commit message", "a.txt", b"clean", f"fix {home_mac}", "message, line 1: home folder"),
        ("a name between a hyphen and a dot", f"logs/run-{who}.log", b"clean", "m", "a path that holds a private name"),
        ("a name between underscores", "a.txt", f"run_{who}_1".encode(), "m", "private name"),
        ("a name of three letters", "a.txt", b"by qzx.", "m", "private name"),
        ("UTF-32", "a.txt", home_mac.encode("utf-32"), "m", "home folder"),
        ("UTF-32 without a mark", "a.txt", home_mac.encode("utf-32-be"), "m", "home folder"),
        ("a name with an accent in Windows-1252", "a.txt", "by zo\xeb\xebrk.".encode("cp1252"), "m", "private name"),
        ("JSON escapes", "a.json", escaped.encode(), "m", "home folder"),
        ("percent encoding", "a.txt", home_mac.replace("/", "%2F").replace("U", "%55").encode(), "m", "home folder"),
        ("the comment of a zip", "a.zip", noted.getvalue(), "m", "home folder"),
        ("a name over two runs of Word", "a.docx", word.getvalue(), "m", "private name"),
        ("a short name in compressed text of a picture", "a.png", png(b"zTXt", b"Author\0\0" + zlib.compress(b"qzx")), "m" + seen, "private name"),
        *((f"a private network address {n}", "a.txt", f"at {n} now".encode(), "m", "private network address")
          for n in ("10." "1.2.3", "172." "20.1.9", "192." "168.1.20", "fd00:" ":42")),
        ("an author with an accent in a picture", "a.png", png(b"tEXt", "Author\0zo\xeb\xebrk".encode("latin-1")), "m" + seen, "private name"),
        ("an accent as a sign of its own", "a.txt", "by zoe\u0308e\u0308rk.".encode(), "m", "private name"),
        ("a listed name of three letters in a binary file", "a.dll", b"\0\1\2qzx\0\3" + bytes(50), "m", "private name"),
        ("an address at another provider", "a.txt", ("zork.an@" "fastmail.com").encode(), "m", "personal mail address"),
    ]
    clean = [
        ("a public page about it", "docs/specs/azure-cloud-burst.md", b"x", "m"),
        ("placeholders", "a.txt", f"/Us" f"ers/<name>/x C:{bs}Us" f"ers{bs}Public{bs}x /ho" f"me/runner/x {{user}}".encode(), "m"),
        ("a name inside of a word", "a.txt", f"pre{who}post".encode(), "m"),
        ("a planted key", "a.txt", ("sk-ant-" "test-canary-" + "a1" * 40).encode(), "m"),
        ("a picture that was looked at", "a.png", png(b"tEXt", b"a\0b"), "m" + seen),
        ("a version with four numbers", "a.txt", ("libx (>= 10." "4.2.66), version 10." "4.4.72").encode(), "m"),
        ("three letters in a binary file that are on no list", "a.dll", b"\0\1\2abc\0\3" + bytes(50), "m"),
        ("a short name inside of a word", "a.txt", b"xqzxy", "m"),
        ("a large file of the product", "docs/docs-index.js", b"x\n" * LIMIT, "m"),
    ]
    bad, own = 0, [who]
    env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
    env.update({f"GIT_{r}_{f}": v for r in ("AUTHOR", "COMMITTER") for f, v in (("NAME", "t"), ("EMAIL", "t@example.invalid"))})
    with tempfile.TemporaryDirectory(prefix="push-range-") as tmp:
        repo = Path(tmp)

        def run(*args):
            subprocess.run(["git", "-c", "core.autocrlf=false", "-c", "core.hooksPath=/dev/null", "-c", "commit.gpgsign=false", *args],
                           cwd=repo, check=True, capture_output=True, env=env)

        def commit(path, data, message):
            (repo / path).parent.mkdir(parents=True, exist_ok=True)
            (repo / path).write_bytes(data)
            run("add", "-A")
            run("commit", "-q", "--allow-empty", "-m", message)
            return git(repo, "rev-parse", "HEAD").decode().strip()

        run("init", "-q", "-b", "main")
        base = commit("old.txt", f"published {home_mac}\n".encode(), "base")
        # Three commits a group, in one stream: a clean one, the planted ones, and one that takes them out again. The cases of a group
        # lie in folders of their own; a case whose finding names no folder stands alone.
        groups = collections.defaultdict(list)
        for number, (label, path, data, message, *want) in enumerate([*cases, *clean]):
            alone = message not in ("m", "m" + seen) or path in LARGE_OK or who in path or want == ["Pictures-seen"]
            groups[message, number if alone else -1].append((label, path if alone else f"c{number}/{path}", data, "" if alone else f" c{number}/", want))
        stream, who_when = [], b"committer t <t@example.invalid> 1700000000 +0000\n"
        for group, ((message, _), members) in enumerate(groups.items()):
            for step, (text, change) in enumerate((
                    ("one", b"M 100644 inline one.txt\ndata 1\n1\n"),
                    (message, b"".join(b"M 100644 inline " + path.encode() + b"\ndata %d\n" % len(data) + data + b"\n" for _, path, data, *_ in members)),
                    ("takes it out again", b"".join(b"D " + path.encode() + b"\n" for _, path, *_ in members)))):
                stream.append(b"commit refs/cases/%d\n" % group + who_when + b"data %d\n" % len(text.encode()) + text.encode() + b"\n"
                              + (b"from " + base.encode() + b"\n" if not step else b"") + change + b"\n")
        git(repo, "fast-import", "--quiet", data=b"".join(stream))
        for group, members in enumerate(groups.values()):
            judge = Judge([who, "qzx", "zo\xeb\xebrk"], [box])
            count = check_range(repo, [base], f"refs/cases/{group}", judge)
            text = "\n".join(judge.refusals)
            if count != 3 or who in text.lower() or box in text.lower() or sid in text:
                say(f"SELF-TEST FAIL: group {group}: {count} commits, or the output holds the text")
                bad += 1
            for label, _, _, folder, want in members:
                found = "\n".join(line for line in judge.refusals if folder in line)
                if want and want[0] not in found:
                    say(f"SELF-TEST FAIL: not caught in a middle commit: {label}")
                    bad += 1
                if not want and found:
                    say(f"SELF-TEST FAIL: clean but refused: {label}: {found}")
                    bad += 1
        if light:
            if not bad:
                say(f"PUSH-RANGE light self-test ok: {len(cases)} classes refused in a middle commit, {len(clean)} clean ones passed")
            return 1 if bad else 0
        # A line that is public already is not new; the same file with one more private line is refused.
        run("checkout", "-q", "--detach", base)
        for data, red in ((f"published {home_mac}\nmore\n", False), (f"published {home_mac}\nagain {home_mac}\n", True)):
            judge = Judge(own, [])
            check_range(repo, [base], commit("old.txt", data.encode(), "grow"), judge)
            if bool(judge.refusals) != red:
                say(f"SELF-TEST FAIL: a published line and a new one: expected refused={red}")
                bad += 1
            run("checkout", "-q", "--detach", base)
        for label, bases in (("the private root in the range", []), ("the private root behind the base", [base])):
            tip, judge = commit("x.txt", label.encode(), "x"), Judge(own, [])
            check_range(repo, bases, tip, judge, never=(base,))
            if not any("never leaves" in r for r in judge.refusals):
                say(f"SELF-TEST FAIL: {label}")
                bad += 1
            run("checkout", "-q", "--detach", base)
        # A squash of private files: refused, let go by the line for that ref alone, and no news once main holds them.
        tip = commit("tools/azure/x.py", b"x", "one commit of all")
        for label, listed, ref, main_at, red in (("no line", "", "refs/heads/x", base, True), ("the line of another ref", "refs/heads/y\n", "refs/heads/x", base, True),
                                                 ("its line", "refs/heads/x\n", "refs/heads/x", base, False), ("main holds it", "", "refs/heads/x", tip, False)):
            (repo / ".git" / MAY_LEAVE).write_text(listed, encoding="utf-8", newline="\n")
            run("update-ref", "refs/remotes/origin/main", main_at)
            judge = Judge(own, [])
            judge.released = may_leave(repo, ref)
            check_range(repo, [base], tip, judge)
            if bool(judge.refusals) != red:
                say(f"SELF-TEST FAIL: a private path, {label}: expected refused={red}")
                bad += 1
        (repo / ".git" / MAY_LEAVE).unlink()
        run("update-ref", "-d", "refs/remotes/origin/main")
        run("checkout", "-q", "--detach", base)
        for label, bases in (("the replaced root in the range", []), ("the replaced root behind the base", [base])):
            tip = commit("x.txt", b"x", "x")
            judge = Judge(own, [])
            check_range(repo, bases, tip, judge, replaced=(base,))
            if not any("was replaced" in r for r in judge.refusals):
                say(f"SELF-TEST FAIL: {label}")
                bad += 1
        try:
            check_range(repo, [], "0123456789", Judge(own, []))
            say("SELF-TEST FAIL: a range that cannot be read passed")
            bad += 1
        except NotChecked:
            pass
        # A file that a person read: its id in the list of the tip ends the matter.
        commit("planted.txt", home_mac.encode(), "plant")
        blob = git(repo, "rev-parse", "HEAD:planted.txt").decode().strip()
        start = commit("prose.txt", f"it {who} be so\n".encode(), "prose")
        word = f"it {who} be so"
        row = lambda *cells: "\t".join(map(str, cells)) + "\n"
        spoken = row("line", 1, "private name", "prose.txt", entry_id("prose.txt", "private name", word), "a common word")
        planted = "".join(row("blob", 1, name, "planted.txt", blob, "planted") for name in ("home folder", "private name"))
        for label, entry, path, data, left in (
                ("an allowed file and line", planted + spoken, "x.txt", "x", 0), ("an allowed line alone", spoken, "x.txt", "x", 2),
                ("the allowed line in another file", planted + spoken, "x.txt", word, 1), ("the allowed line twice", planted + spoken, "prose.txt", f"{word}\n{word}\n", 1),
                ("a copy of the allowed file", planted + spoken, "x.txt", home_mac, 2), ("one class of the two", planted.split("\n")[0] + "\n" + spoken, "x.txt", "x", 1)):
            run("checkout", "-q", "--detach", start)
            judge = Judge(own, [])
            commit(path, data.encode(), "more")
            check_range(repo, [base], commit(ALLOW, entry.encode(), "read"), judge)
            if len(judge.fresh_entries) != entry.count("\n"):
                say(f"SELF-TEST FAIL: {label}: a new exception is not shown")
                bad += 1
            if len(judge.refusals) != left:   # the planted file has a home and a name
                say(f"SELF-TEST FAIL: {label}: {len(judge.refusals)} findings, expected {left}")
                bad += 1
        try:
            Judge(own, []).allow("line\t1\tprivate name\ta.txt\t0123\t")
            say("SELF-TEST FAIL: an entry with no reason passed")
            bad += 1
        except NotChecked:
            pass
        # An author address: refused, exempt by its entry, and the name inside of another address still found.
        address = "zork.an@" "gmail.com"
        for label, email, entry, red in (("no entry", address, "", True), ("the entry", address, row("author", 1, ADDRESS_CLASS, AUTHOR, entry_id(AUTHOR, ADDRESS_CLASS, address), "decided"), False),
                                         ("the entry of another", who + "@gmail.com", row("author", 1, ADDRESS_CLASS, AUTHOR, entry_id(AUTHOR, ADDRESS_CLASS, address), "decided"), True)):
            run("checkout", "-q", "--detach", base)
            env["GIT_AUTHOR_EMAIL"] = email
            judge = Judge(own, [])
            check_range(repo, [base], commit(ALLOW, entry.encode() + b"# list\n", "m"), judge)
            env["GIT_AUTHOR_EMAIL"] = "t@example.invalid"
            if bool(judge.settle()) != red:
                say(f"SELF-TEST FAIL: an author address, {label}: expected refused={red}")
                bad += 1
        # An old large file at a new path; a file below a tag; a clone that does not know its start.
        run("checkout", "-q", "--detach", base)
        before = commit("b.bin", bytes(LIMIT + 1), "large")
        judge = Judge(own, [])
        check_range(repo, [before], commit("c.bin", bytes(LIMIT + 1), "again"), judge)
        if len(judge.refusals) != 1:
            say("SELF-TEST FAIL: an old large file at a new path is not refused")
            bad += 1
        run("tag", "-a", "onblob", "-m", "t", "HEAD:c.bin")
        judge = Judge(own, [])
        pushed(repo, judge, git(repo, "rev-parse", "onblob").decode().strip(), {before})
        if not judge.refusals:
            say("SELF-TEST FAIL: a tag on a file passed")
            bad += 1
        run("clone", "-q", "--depth", "1", repo.as_uri(), "shallow")
        try:
            check_range(repo / "shallow", [], "HEAD", Judge(own, []))
            say("SELF-TEST FAIL: a shallow clone passed")
            bad += 1
        except NotChecked:
            pass
        # The events of CI: the text of a pull request counts; no secret is red here and a warning for a fork.
        event, here = repo / "event.json", {"full_name": "o/r", "fork": False}

        def ci_run(body, full_name, names):
            pull = {"title": "t", "body": body, "base": {"sha": base}, "head": {"sha": base, "ref": "b", "repo": {"full_name": full_name}}}
            event.write_text(json.dumps({"pull_request": pull, "repository": here}), encoding="utf-8", newline="\n")
            return subprocess.run([sys.executable, str(Path(__file__).resolve()), "--ci"], cwd=repo, capture_output=True, text=True, encoding="utf-8",
                                  env={**env, "GITHUB_EVENT_PATH": str(event), "GITHUB_EVENT_NAME": "pull_request", "CFD_PII_HOSTNAMES": names})

        for label, body, full_name, names, code, words in (
                ("the text of a pull request", home_mac, "o/r", "qzxqzx", 1, "the body of the pull request, line 1: home folder"),
                ("no secret here", "b", "o/r", "", 2, "CFD_PII_NAMES"), ("no secret for a fork", "b", "x/r", "", 0, "WARNING")):
            result = ci_run(body, full_name, names)
            if result.returncode != code or words not in result.stdout or who in result.stdout + result.stderr:
                say(f"SELF-TEST FAIL: CI, {label}: exit {result.returncode}, expected {code}")
                bad += 1
        # The tip with an exception and its parent without: each ref is judged by its own list, in both orders.
        run("checkout", "-q", "--detach", base)
        parent = commit("prose.txt", (word + "\n").encode(), "prose")
        tip, held = commit(ALLOW, spoken.encode(), "allow"), sys.stdout
        run("init", "-q", "--bare", "refs.git")
        run("push", "-q", str(repo / "refs.git"), f"{base}:refs/heads/main")
        for label, refs, wanted in (("the tip alone", (tip,), 0), ("the tip, then its parent", (tip, parent), 1), ("the parent, then the tip", (parent, tip), 1)):
            sys.stdout = io.StringIO()
            try:
                code = hook(repo, str(repo / "refs.git"), [f"x {sha} refs/heads/{number} {'0' * 40}" for number, sha in enumerate(refs)], lambda _: Judge(own, []))
            finally:
                sys.stdout = held
            if code != wanted:
                say(f"SELF-TEST FAIL: exceptions of two refs, {label}: {code}, expected {wanted}")
                bad += 1
        # Nothing prints but say(), and a crash names no path.
        source = Path(__file__).read_text(encoding="utf-8")
        if len(re.findall(r"(?<![\w.\"])print\(", source)) != 1:
            say("SELF-TEST FAIL: a print stands outside of say()")
            bad += 1
        result = subprocess.run([sys.executable, str(Path(__file__).resolve()), "--ci"], cwd=repo, capture_output=True,
                                env={**env, "GITHUB_EVENT_PATH": str(repo / who), "GITHUB_EVENT_NAME": "push"})
        if result.returncode != 2 or who.encode() in result.stdout + result.stderr or result.stderr:
            say(f"SELF-TEST FAIL: a crash: exit {result.returncode}, or it prints where")
            bad += 1
        for args, code in ((["--root"], 2), (["--range", f"{base}..{base}"], 0)):
            result = subprocess.run([sys.executable, str(Path(__file__).resolve()), *args], cwd=repo, capture_output=True, env={**env, "GIT_TRACE_SETUP": "1"})
            if result.returncode != code or result.stderr or repo.name.encode() in result.stdout:
                say(f"SELF-TEST FAIL: {args[0]}: exit {result.returncode}, or it prints a path or a trace")
                bad += 1
        # The hook on a real push, and the check that it is on.
        run("init", "-q", "--bare", "there.git")
        run("remote", "add", "origin", str(repo / "there.git"))
        if check_active(repo) != 1:
            say("SELF-TEST FAIL: a clone without the hook counts as active")
            bad += 1
        run("config", "core.hooksPath", str(TOOLS / "hooks"))
        if check_active(repo) != 0:
            say("SELF-TEST FAIL: a clone with the hook counts as inactive")
            bad += 1
        run("checkout", "-q", "--detach", base)
        commit("m.txt", home_mac.encode(), "adds")
        (repo / "m.txt").unlink()
        commit("n.txt", b"n", "takes out")
        run("update-ref", "refs/remotes/origin/memory", "HEAD")   # a cached tip that the remote does not have proves nothing
        line = f"HEAD {git(repo, 'rev-parse', 'HEAD').decode().strip()} refs/heads/x {'0' * 40}"
        held, sys.stdout = sys.stdout, io.StringIO()   # its findings are not those of this self-test
        try:
            code = hook(repo, str(repo / "there.git"), [line])
        finally:
            sys.stdout = held
        if code != 1:
            say(f"SELF-TEST FAIL: the hook on a private middle commit: {code}")
            bad += 1
        push = subprocess.run(["git", "push", "-q", "origin", "HEAD:refs/heads/x"], cwd=repo, capture_output=True, env=env)
        there = subprocess.run(["git", "--git-dir", str(repo / "there.git"), "for-each-ref"], capture_output=True).stdout
        if push.returncode == 0 or there or b"PUSH-RANGE FAIL" not in push.stdout + push.stderr:
            say(f"SELF-TEST FAIL: a push with a private middle commit: exit {push.returncode}, published: {bool(there)}")
            bad += 1
    if not bad:
        say(f"PUSH-RANGE self-test ok: {len(cases)} classes refused in a middle commit, {len(clean)} clean ones passed, "
              "a real push stopped, ranges that are not known refused")
    return 1 if bad else 0


def allow_id(repo, args: list[str]) -> int:
    judge = new_judge(repo)
    if args == ["--author"]:
        address = git(repo, "config", "user.email").decode("utf-8").strip().lower()
        for name in judge.classes(address):
            say("\t".join(("author", "1", name, AUTHOR, entry_id(AUTHOR, name, address), "<reason>")))
        return 0
    if len(args) == 2 and args[1].isdigit():
        path = args[0].replace("\\", "/")
        lines = (decode((repo / path).read_bytes()) or "").split("\n")
        if 0 < int(args[1]) <= len(lines):
            for name in judge.classes(lines[int(args[1]) - 1]):
                say("\t".join(("line", "1", name, path, entry_id(path, name, lines[int(args[1]) - 1]), "<reason>")))
            return 0
    raise NotChecked("--allow-id takes the path of a text file in the repository and a line number in it, or --author")


def new_exceptions(repo) -> int:
    judge = new_judge(repo)
    judge.allow(allow_list(repo, "HEAD"), [allow_list(repo, "refs/remotes/origin/main")])
    show_exceptions(judge.fresh_entries)
    return 0


def main(argv: list[str]) -> int:
    argv = [a for a in argv if a != "--debug"]
    repo = Path.cwd()
    try:
        if "--root" in argv:
            at = argv.index("--root")
            if at + 1 == len(argv):
                raise NotChecked("--root needs a folder")
            repo, argv = Path(argv[at + 1]), argv[:at] + argv[at + 2:]
        if argv in (["--self-test"], ["--self-test", "--light"]):
            return self_test(light="--light" in argv)
        if argv == ["--check-active"]:
            return check_active(repo)
        if len(argv) == 2 and argv[0] == "--history":
            return history(repo, argv[1])
        if argv == ["--new-exceptions"]:
            return new_exceptions(repo)
        if argv == ["--ci"]:
            return ci(repo)
        if argv[:1] == ["--allow-id"]:
            return allow_id(repo, argv[1:])
        if len(argv) == 3 and argv[0] == "--hook":
            return hook(repo, argv[2], sys.stdin.read().splitlines())
        if len(argv) == 2 and argv[0] == "--range" and ".." in argv[1]:
            base, _, tip = argv[1].partition("..")
            judge = new_judge(repo)
            tip = git(repo, "rev-parse", "--verify", tip).decode("ascii").strip()
            base = git(repo, "rev-parse", "--verify", base + "^{commit}").decode("ascii").strip() if base else ""
            return finish([judge], pushed(repo, judge, tip, {base} if base else set()), "the given range")
    except NotChecked as problem:
        say(f"PUSH-RANGE NOT CHECKED: {problem}. Nothing was judged to the end, so this is no pass.")
        return 2
    except BaseException as problem:   # also a break by the keyboard: a hook that ends in any other way must not pass
        if isinstance(problem, SystemExit):
            raise
        crash(type(problem), problem, problem.__traceback__)
        return 2
    say(__doc__.split("usage: ")[1].split("Exit 0")[0])
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
