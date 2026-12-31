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
  * a range that holds a commit of REPLACED_ROOTS (history that a rewrite replaced); a tag on a file or a folder.

A false red (an account name that is a common word) and a decided case get a line in tools/push-range-allow.txt of the pushed tip:
  line <id> <reason>       one line of text; `--allow-id <file> <line number>` gives the id
  blob <id> <reason>       a file that a person read: a picture of before this gate, a planted name. Its size is still judged
  author <id> <reason>     an author address that its owner decided to publish; `--allow-id --author` gives the id of your own

usage: check-push-range.py --hook <remote> <url>  lines of git's pre-push on stdin
       check-push-range.py --range <base>..<tip>  an empty base means: all of tip
       check-push-range.py --ci                   the event of GitHub Actions (push, tag, pull request, comment, review)
       check-push-range.py --check-active         exit 1 unless this clone runs tools/hooks/pre-push before a push
       check-push-range.py --allow-id <file> <line number> | --author
       check-push-range.py --self-test
Exit 0 clean, 1 refused, 2 not checked. What the remote does not surely have is judged; a range that cannot be known is never a pass.
Ring: before each push (hook), each push to main and of a tag and each pull request (range.yml), the readiness ring (--check-active).
Known gap: `git push --no-verify` skips the hook and leaves no trace. CI then finds it on main, on a tag and in a pull request, after
the publication; on any other branch nobody does.
"""
from __future__ import annotations

import bz2
import collections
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
import urllib.parse
import zipfile
import zlib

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


def git(repo, *args, data=None, check=True, timeout=None) -> bytes:
    done = subprocess.run(["git", "-c", "core.quotepath=off", "-C", str(repo), *args], capture_output=True, input=data, timeout=timeout,
                          env={**os.environ, "GIT_NO_REPLACE_OBJECTS": "1"})
    if check and done.returncode:
        raise NotChecked(f"git {args[0]} failed with exit {done.returncode}")
    return done.stdout


# ---------------------------------------------------------------- output

class Out:
    """The names that this run knows. say() is the only place of this file that prints."""
    patterns: list = []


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


def live_names(repo) -> tuple[list[str], list[str]]:
    """(accounts and listed names, hosts) of the running machine and of this clone. Nothing of it is ever printed."""
    accounts = {os.environ.get("USERNAME", ""), os.environ.get("USER", ""), Path.home().name}
    try:
        accounts.add(getpass.getuser())
    except (OSError, KeyError, ImportError):
        pass
    accounts = {a.lower() for a in accounts if len(a) >= 3 and a.lower() not in GENERIC_ACCOUNTS}
    listed = set(GATE.env_hostnames())
    file = Path(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").decode("utf-8").strip()) / "cfd-private-names"
    if file.is_file():
        text = decode(file.read_bytes())
        if text is None:
            raise NotChecked("the list cfd-private-names of this clone is no text")
        listed |= {line.strip() for line in text.lstrip("\ufeff").splitlines()}
    return sorted(accounts | {n.lower() for n in listed if len(n) >= 2 and not n.startswith("#")}), sorted(short_hosts())


def name_patterns(names):
    """A whole word: beside it stands no letter and no digit of any script. A hyphen, an underscore and a dot are borders."""
    return [re.compile(r"(?<![^\W_])" + re.escape(n) + r"(?![^\W_])", re.IGNORECASE) for n in names]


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
    return "\n".join(runs)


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
        yield strings(body, 2)
        # zTXt, iTXt and iCCP hold a zlib stream after a name of unknown length: it starts with 0x78.
        for start in (m.start() for m in re.finditer(b"\x78", body)):
            try:
                yield strings(unpack_zlib(body[start:]), 2)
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


def line_id(line: str) -> str:
    return hashlib.sha256(line.strip().encode("utf-8", "surrogatepass")).hexdigest()[:20]


def author_id(address: str) -> str:
    return hashlib.sha256(address.strip().lower().encode("utf-8")).hexdigest()[:20]


class Judge:
    def __init__(self, names, hosts):
        self.own, self.hosts, self.seen, self.refusals = name_patterns(names), name_patterns(hosts), set(), []
        self.identities = {}   # class -> the commits: one address stands on many, and one line says so
        self.allowed = {"line": set(), "blob": set(), "author": set()}
        Out.patterns = [*self.own, *self.hosts]

    def allow(self, listed: str):
        """The list of the pushed tip. A line with no reason is an error, not an allowance."""
        for number, line in enumerate(listed.splitlines(), 1):
            if not line.strip() or line.startswith("#"):
                continue
            kind, ident, reason = (line.split(None, 2) + ["", ""])[:3]
            if kind not in self.allowed or not ident or not reason:
                raise NotChecked(f"{ALLOW}, line {number}: expected `line|blob|author <id> <reason>`")
            self.allowed[kind].add(ident)

    def classes(self, text: str) -> collections.Counter:
        return classes_of(text, self.own, self.hosts)

    def refuse(self, where: str, found):
        self.refusals += [f"{where}: {name}, {count}" for name, count in sorted(found.items())]

    def known(self, text: str):
        self.seen.update(hash(line) for line in text.split("\n"))

    def text(self, where: str, text: str):
        """Judge each line once: an append-only log repeats its lines in every commit."""
        fresh = []
        for number, line in enumerate(text.split("\n"), 1):
            key = hash(line)
            if key not in self.seen:
                self.seen.add(key)
                fresh.append((number, line))
        if not fresh or not self.classes("\n".join(line for _, line in fresh)):
            return
        hits = [(number, line) for number, line in fresh if self.classes(line)]
        kept = [(number, line) for number, line in hits if line_id(line) not in self.allowed["line"]]
        if hits and not kept:
            return
        places = f", line {', '.join(str(n) for n, _ in kept[:4])}{' and more' if len(kept) > 4 else ''}" if kept else ""
        self.refuse(where + places, self.classes("\n".join(line for _, line in kept or fresh)))

    def identity(self, where: str, text: str):
        """An address that its owner decided to publish is exempt as a whole; everything else on the line is judged."""
        found = self.classes(ADDRESS.sub(lambda m: "<decided>" if author_id(m.group(0)) in self.allowed["author"] else m.group(0), text))
        for name in found:
            self.identities.setdefault(name, []).append(where)

    def settle(self) -> list[str]:
        self.refusals += [f"author or committer of {at[0]}{f' and {len(at) - 1} more' if len(at) > 1 else ''}: {name}" for name, at in sorted(self.identities.items())]
        self.identities = {}
        return self.refusals

    def place(self, path: str) -> str:
        """A path that is itself private is not printed."""
        return "<a path that holds a private name>" if self.classes(path) else path


# ---------------------------------------------------------------- the range

def holds(repo, root: str, tip: str) -> bool:
    """Is `root` an ancestor of `tip`? An unknown root (exit 128) is no ancestor: this clone does not have the old history."""
    return subprocess.run(["git", "-C", str(repo), "merge-base", "--is-ancestor", root, tip], capture_output=True).returncode == 0


def large_allowed(repo, tip: str) -> set[str]:
    listed = git(repo, "show", f"{tip}:tools/proof-size-allowlist.txt", check=False).decode("utf-8", "replace")
    return set(LARGE_OK) | {line.rpartition("\t")[0] for line in listed.splitlines() if "\t" in line and not line.startswith("#")}


def check_range(repo, bases: list[str], tip: str, judge: Judge, replaced=REPLACED_ROOTS) -> int:
    """Judge every commit that `tip` holds and no base holds. Returns the number of commits."""
    if git(repo, "rev-parse", "--is-shallow-repository").strip() != b"false":
        raise NotChecked("this clone is shallow, so the start of the range is not known (remedy: git fetch --unshallow)")
    if (Path(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").decode("utf-8").strip()) / "info" / "grafts").exists():
        raise NotChecked("info/grafts changes what git shows of the history")
    judge.allow(git(repo, "show", f"{tip}:{ALLOW}", check=False).decode("utf-8", "replace"))
    span = [tip, *("^" + b for b in bases)]
    commits = git(repo, "rev-list", "--reverse", *span).decode("ascii").split()
    for root in replaced:
        if root in commits or holds(repo, root, tip):
            judge.refusals.append(f"commit {root[:9]}: this range holds the history that was replaced; never push it, never merge it")
            return len(commits)
    if not commits:
        return 0
    messages = {}
    for commit in commits:
        head, _, message = git(repo, "cat-file", "commit", commit).decode("utf-8", "replace").partition("\n\n")
        messages[commit] = message
        judge.text(f"commit {commit[:9]}, message", message)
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
    # The size of every blob at every path that is new there, an old blob at a new path too.
    asked = sorted({blob for _, blob, _ in blobs})
    sizes = dict(line.split() for line in git(repo, "cat-file", "--batch-check=%(objectname) %(objectsize)",
                                              data="\n".join(asked).encode("ascii") + b"\n").decode("ascii", "replace").splitlines()) if asked else {}
    with subprocess.Popen(["git", "-C", str(repo), "cat-file", "--batch"], stdin=subprocess.PIPE, stdout=subprocess.PIPE) as store:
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
                if shown != path:
                    judge.refusals.append(f"commit {commit[:9]}: {shown}")
            if (blob, path) not in placed:
                placed.add((blob, path))
                if not sizes.get(blob, "").isdigit():
                    raise NotChecked(f"blob {blob[:9]} is not here")
                if int(sizes[blob]) > LIMIT and path not in allowed and not path.startswith(".agents/log/") and not any(
                        git(repo, "rev-parse", "-q", "--verify", f"{base}:{path}", check=False).decode("ascii").strip() == blob for base in bases):
                    judge.refusals.append(f"commit {commit[:9]}, {judge.place(path)}: {sizes[blob]} bytes, over {LIMIT}")
            if blob in done or blob not in new:
                continue
            done.add(blob)
            data = read(blob)
            if data is None:
                raise NotChecked(f"blob {blob[:9]} cannot be read")
            if blob in judge.allowed["blob"]:
                for text in readers(data):   # the lines that were read are known in the next version of the file too
                    judge.known(text)
                continue
            if PICTURE.search(path) and not SEEN.search(messages.get(commit, "")):
                unseen[commit] += 1
            if path not in published:
                published[path] = True
                for base in bases:
                    before = read(f"{base}:{path}")
                    if before is not None:
                        for text in readers(before):
                            judge.known(text)
            for text in readers(data):
                judge.text(f"commit {commit[:9]}, {judge.place(path)}", text)
    judge.refusals += [f"commit {c[:9]}: {n} new picture(s) and no line `Pictures-seen: <who>` in its message: look at them first"
                       for c, n in unseen.items()]
    return len(commits)


def finish(judge: Judge, commits: int, what: str) -> int:
    judge.settle()
    for line in judge.refusals[:60]:
        say("PUSH-RANGE: " + line)
    if len(judge.refusals) > 60:
        say(f"PUSH-RANGE: and {len(judge.refusals) - 60} more")
    if judge.refusals:
        say(f"PUSH-RANGE FAIL: {len(judge.refusals)} finding(s) in {commits} new commit(s) of {what}. Nothing is printed of the text itself.")
        say("  remedy: change the commit that adds it (a later commit does not take it out of the range), then push again")
        say(f"  a false red: give the line an entry with its reason in {ALLOW} (its head says how)")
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
        judge.text("the text of a pushed tag", text)
        judge.text("the name of a pushed tag", "\n".join(line for line in head.split("\n") if line.startswith("tag ")))
        sha = head.split("\n")[0].split(" ")[1]
        if git(repo, "cat-file", "-t", sha).strip() == b"commit":
            judge.allow(git(repo, "show", f"{sha}:{ALLOW}", check=False).decode("utf-8", "replace"))
        judge.identity("a pushed tag", "\n".join(line for line in head.split("\n") if line.startswith("tagger ")))
    raise NotChecked("a tag of a tag of a tag, more than ten deep")


def hook(repo, url: str, lines: list[str]) -> int:
    judge, total, there = new_judge(repo), 0, None
    for line in lines:
        _, local, name, old = line.split(" ")
        if ZERO.match(local):
            continue   # a deletion publishes nothing
        if there is None:
            there = surely_there(repo, url)
        judge.text("the name of a pushed ref", name)
        total += pushed(repo, judge, local, there | ({old} if exists(repo, old) else set()))
    return finish(judge, total, "this push")


def ci(repo) -> int:
    event_path, kind = os.environ.get("GITHUB_EVENT_PATH", ""), os.environ.get("GITHUB_EVENT_NAME", "")
    if not event_path:
        raise NotChecked("GITHUB_EVENT_PATH is not set: this is not a run of GitHub Actions")
    event = json.loads(Path(event_path).read_text(encoding="utf-8"))
    judge, total, repository = new_judge(repo), 0, event.get("repository") or {}
    if not GATE.env_hostnames():
        # GitHub gives no secret to a run for a fork. Anywhere else its absence means that half of the gate is off.
        head = ((event.get("pull_request") or {}).get("head") or {}).get("repo") or {}
        if not (repository.get("fork") or (kind == "pull_request" and head.get("full_name") != repository.get("full_name"))):
            raise NotChecked("the secret CFD_PII_NAMES is not set in this repository, so no private name can be found")
        say("PUSH-RANGE WARNING: names not checked. This run is for a fork, and GitHub gives it no secret; the shapes are checked")
    for part in ("pull_request", "issue", "comment", "review"):
        for field in ("title", "body"):
            judge.text(f"the {field} of the {part.replace('_', ' ')}", (event.get(part) or {}).get(field) or "")
    if kind == "push":
        base, tip = event["before"], event["after"]
        if ZERO.match(tip):
            return finish(judge, 0, "the deletion of a ref")
        judge.text("the name of the pushed ref", event["ref"])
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
        judge.text("the branch name of the pull request", pull["head"]["ref"])
        if not exists(repo, pull["base"]["sha"]) or not exists(repo, pull["head"]["sha"]):
            raise NotChecked("the commits of the pull request are not here: check out with fetch-depth 0")
        total = pushed(repo, judge, pull["head"]["sha"], {pull["base"]["sha"]})
    return finish(judge, total, f"the event {kind}")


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

def self_test() -> int:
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
        ("an address at another provider", "a.txt", ("zork.an@" "fastmail.com").encode(), "m", "personal mail address"),
    ]
    clean = [
        ("placeholders", "a.txt", f"/Us" f"ers/<name>/x C:{bs}Us" f"ers{bs}Public{bs}x /ho" f"me/runner/x {{user}}".encode(), "m"),
        ("a name inside of a word", "a.txt", f"pre{who}post".encode(), "m"),
        ("a planted key", "a.txt", ("sk-ant-" "test-canary-" + "a1" * 40).encode(), "m"),
        ("a picture that was looked at", "a.png", png(b"tEXt", b"a\0b"), "m" + seen),
        ("a version with four numbers", "a.txt", ("libx (>= 10." "4.2.66), version 10." "4.4.72").encode(), "m"),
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
        # Three commits a case, in one stream: a clean one, the planted one, and one that takes it out again.
        stream, who_when = [], b"committer t <t@example.invalid> 1700000000 +0000\n"
        for number, (_, path, data, message, *_) in enumerate([*cases, *clean]):
            for step, (text, change) in enumerate((("one", b"M 100644 inline one.txt\ndata 1\n1\n"),
                                                   (message, b"M 100644 inline " + path.encode() + b"\ndata %d\n" % len(data) + data + b"\n"),
                                                   ("takes it out again", b"D " + path.encode() + b"\n"))):
                stream.append(b"commit refs/cases/%d\n" % number + who_when + b"data %d\n" % len(text.encode()) + text.encode() + b"\n"
                              + (b"from " + base.encode() + b"\n" if not step else b"") + change + b"\n")
        git(repo, "fast-import", "--quiet", data=b"".join(stream))
        for number, (label, path, data, message, *want) in enumerate([*cases, *clean]):
            judge = Judge([who, "qzx", "zo\xeb\xebrk"], [box])
            count = check_range(repo, [base], f"refs/cases/{number}", judge)
            text = "\n".join(judge.refusals)
            if want and want[0] not in text:
                say(f"SELF-TEST FAIL: not caught in a middle commit: {label}")
                bad += 1
            if not want and judge.refusals:
                say(f"SELF-TEST FAIL: clean but refused: {label}: {text}")
                bad += 1
            if count != 3 or who in text.lower() or box in text.lower() or sid in text:
                say(f"SELF-TEST FAIL: {label}: {count} commits, or the output holds the text")
                bad += 1
        # A line that is public already is not new; the same file with one more private line is refused.
        run("checkout", "-q", "--detach", base)
        for data, red in ((f"published {home_mac}\nmore\n", False), (f"published {home_mac}\nagain {home_mac}\n", True)):
            judge = Judge(own, [])
            check_range(repo, [base], commit("old.txt", data.encode(), "grow"), judge)
            if bool(judge.refusals) != red:
                say(f"SELF-TEST FAIL: a published line and a new one: expected refused={red}")
                bad += 1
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
        commit("prose.txt", f"it {who} be so\n".encode(), "prose")
        for label, entry, left in (("an allowed file and line", f"blob {blob} planted\nline {line_id(f'it {who} be so')} a common word\n", 0),
                                   ("an allowed line alone", f"line {line_id(f'it {who} be so')} a common word\n", 2)):
            judge = Judge(own, [])
            check_range(repo, [base], commit(ALLOW, entry.encode(), "read"), judge)
            if len(judge.refusals) != left:   # the planted file has a home and a name
                say(f"SELF-TEST FAIL: {label}: {len(judge.refusals)} findings, expected {left}")
                bad += 1
        try:
            Judge(own, []).allow("line 0123")
            say("SELF-TEST FAIL: an entry with no reason passed")
            bad += 1
        except NotChecked:
            pass
        # An author address: refused, exempt by its entry, and the name inside of another address still found.
        address = "zork.an@" "gmail.com"
        for label, email, entry, red in (("no entry", address, "", True), ("the entry", address, f"author {author_id(address)} decided\n", False),
                                         ("the entry of another", who + "@gmail.com", f"author {author_id(address)} decided\n", True)):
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
    if args == ["--author"]:
        say(f"author {author_id(git(repo, 'config', 'user.email').decode('utf-8'))} <reason>")
        return 0
    if len(args) == 2 and args[1].isdigit():
        lines = (decode((repo / args[0]).read_bytes()) or "").split("\n")
        if 0 < int(args[1]) <= len(lines):
            say(f"line {line_id(lines[int(args[1]) - 1])} <reason>")
            return 0
    raise NotChecked("--allow-id takes a text file and a line number in it, or --author")


def main(argv: list[str]) -> int:
    repo = Path.cwd()
    if "--root" in argv:
        at = argv.index("--root")
        repo = Path(argv[at + 1])
        argv = argv[:at] + argv[at + 2:]
    try:
        if argv == ["--self-test"]:
            return self_test()
        if argv == ["--check-active"]:
            return check_active(repo)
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
            return finish(judge, pushed(repo, judge, tip, {base} if base else set()), "the given range")
    except NotChecked as problem:
        say(f"PUSH-RANGE NOT CHECKED: {problem}. Nothing was judged to the end, so this is no pass.")
        return 2
    except Exception as problem:   # a traceback shows paths and values: name the kind and the lines of this file only
        lines = [str(frame.lineno) for frame in traceback.extract_tb(problem.__traceback__) if frame.filename == __file__]
        say(f"PUSH-RANGE NOT CHECKED: {type(problem).__name__} at line {' > '.join(lines)} of the gate. This is no pass.")
        return 2
    say(__doc__.split("usage: ")[1].split("Exit 0")[0])
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
