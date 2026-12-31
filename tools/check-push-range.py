#!/usr/bin/env python3
"""PUSH-RANGE gate: nothing private and nothing large in ANY commit that a push publishes, not only in its last tree.

A tree gate (tools/check-proof-pii.py) sees the tip. A name that one commit adds and the next removes is public all the
same. This gate reads every new blob, path, message, identity and tag text of the range, and the text of a pull request.
Readers: UTF-8, UTF-16, gzip, xz, bzip2, zip, tar (inside of each other), PNG text and EXIF blocks, PDF streams, and the
strings of any other binary file. A line that the published side already holds at the same path is not new and not judged.
A blob whose id stands in tools/blobs-read.txt of the tip was read by a person and is not judged again (its size is): the
pictures of before this gate, and a file with a planted name. A new id there is a line in a reviewed diff.

What it refuses (it prints the class and the place, NEVER the text: a CI log is public):
  * each rule of tools/check-proof-pii.py (Windows home, machine SID, host-name shapes, CFD_PII_HOSTNAMES);
  * a home without a drive (/Users/<x>, /home/<x>) and its folder form with dashes, unless <x> is a placeholder;
  * this machine's own account and host name, read live, never written down;
  * the names in <git common dir>/cfd-private-names, one a line, if that file exists (other machines; it cannot enter git);
  * a key of a known provider, a private-key block, an address at a free mail provider;
  * a blob over 1 MiB outside LARGE_OK and tools/proof-size-allowlist.txt;
  * a new or changed picture without a `Pictures-seen: <who>` line in the message of its commit: no tool here reads pixels;
  * a range that holds a commit of REPLACED_ROOTS (history that a rewrite replaced).

usage: check-push-range.py --hook <remote>        lines of git's pre-push on stdin
       check-push-range.py --range <base>..<tip>  an empty base means: all of tip
       check-push-range.py --ci                   the event of GitHub Actions (push, pull request, comment, review)
       check-push-range.py --check-active         exit 1 unless this clone runs tools/hooks/pre-push before a push
       check-push-range.py --self-test
Exit 0 clean, 1 refused, 2 not checked. A range that cannot be read is never a pass.
Ring: before each push (hook), each push to main and each pull request (range.yml), and the readiness ring (--check-active).
"""
from __future__ import annotations

import bz2
import collections
import getpass
import gzip
import importlib.util
import io
import json
import lzma
import os
from pathlib import Path
import re
import subprocess
import sys
import tarfile
import tempfile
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
PLACEHOLDERS = frozenset("""public shared default name user username you me someone somebody account example runner runneradmin
    ubuntu root vscode codespace alice bob jane jdoe john doe host x xx xxx foo linuxbrew cfdw all""".split())
GENERIC_ACCOUNTS = PLACEHOLDERS | {"admin", "administrator", "system", "build", "agent", "actions", "test", "git"}
HOME = re.compile(r"(?<![\w.<>}])(?:[\\/]+Users|/home)[\\/]+([A-Za-z0-9_][\w.-]*)")
HOME_DASH = re.compile(r"(?:^|[^A-Za-z0-9])-?-(?:Users|home)-([A-Za-z0-9_.]+)-")
MAIL = re.compile(r"(?i)[\w.+-]{2,64}@(?:gmail|googlemail|hotmail|outlook|live|yahoo|icloud|me|gmx|proton|protonmail|qq|163)\.[a-z]{2,4}\b")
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
    """The range cannot be read: exit 2, never a pass."""


def git(repo, *args, data=None, check=True) -> bytes:
    done = subprocess.run(["git", "-c", "core.quotepath=off", "-C", str(repo), *args], capture_output=True, input=data)
    if check and done.returncode:
        raise NotChecked(f"git {args[0]} failed with exit {done.returncode}")
    return done.stdout


# ---------------------------------------------------------------- names

def live_names(repo) -> tuple[list[str], list[str]]:
    """(accounts, hosts) of the running machine, and the private list of this clone. Nothing of it is ever printed."""
    accounts = {os.environ.get("USERNAME", ""), os.environ.get("USER", ""), Path.home().name}
    try:
        accounts.add(getpass.getuser())
    except (OSError, KeyError, ImportError):
        pass
    listed = Path(git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir").decode("utf-8").strip()) / "cfd-private-names"
    extra = {line.strip() for line in listed.read_text(encoding="utf-8").splitlines()} if listed.is_file() else set()
    accounts = {a.lower() for a in accounts if len(a) >= 4 and a.lower() not in GENERIC_ACCOUNTS}
    return sorted(accounts | {e.lower() for e in extra if len(e) >= 4}), GATE.own_hostnames()


def name_patterns(accounts):
    return [re.compile(r"(?<![A-Za-z0-9])" + re.escape(a) + r"(?![A-Za-z0-9])", re.IGNORECASE) for a in accounts]


# ---------------------------------------------------------------- readers

def strings(data: bytes) -> str:
    """The readable runs of a binary file, one byte and two bytes a letter."""
    runs = [m.group(0).decode("latin-1") for m in re.finditer(rb"[\x20-\x7e]{5,}", data)]
    runs += [m.group(0).decode("utf-16-le", "replace") for m in re.finditer(rb"(?:[\x20-\x7e]\0){5,}", data)]
    return "\n".join(runs)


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
        yield strings(body)
        # zTXt, iTXt and iCCP hold a zlib stream after a name of unknown length: it starts with 0x78.
        for start in (m.start() for m in re.finditer(b"\x78", body)):
            try:
                yield strings(unpack_zlib(body[start:]))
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
                yield strings(data[:300])   # gzip keeps the name of the file in its header
                yield from readers(bounded(opener(io.BytesIO(data))), depth + 1)
                return
        if data.startswith(b"PK\x03\x04"):
            with zipfile.ZipFile(io.BytesIO(data)) as archive:
                for item in archive.infolist():
                    yield item.filename + "\n" + item.comment.decode("utf-8", "replace")
                    with archive.open(item) as member:
                        yield from readers(bounded(member), depth + 1)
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
    text = GATE.decode_text(data)
    yield text if text is not None else strings(data)


# ---------------------------------------------------------------- rules

def is_placeholder(name: str) -> bool:
    return name.lower().rstrip(".") in PLACEHOLDERS or name.startswith("&lt")   # <name>, as HTML writes it


def classes_of(text: str, own: list, hosts: list[str]) -> collections.Counter:
    """Class -> count. The matched text does not leave this function."""
    found = collections.Counter()
    for hit in GATE.scan_text(text, None, hosts):
        kind = hit.split(":")[0]
        if kind == "windows-user-path" and is_placeholder(re.split(r"[\\/]+", hit)[-1]):
            continue
        found["host name" if kind == "hostname" else "machine SID" if kind == "machine-sid" else "home folder"] += 1
    low = text.lower()
    if "users" in low or "home" in low:
        found["home folder"] += sum(1 for rx in (HOME, HOME_DASH) for m in rx.finditer(text) if not is_placeholder(m.group(1)))
    for rx in own:
        found["private name"] += len(rx.findall(text))
    if "@" in text:
        found["personal mail address"] += len(MAIL.findall(text))
    for name, rx in KEYS:
        found["key: " + name] += sum(1 for line in text.split("\n") for m in rx.finditer(line) if not PLANTED.search(m.group(0)))
    return +found


class Judge:
    def __init__(self, own, hosts):
        self.own, self.hosts, self.seen, self.refusals = own, hosts, set(), []

    def known(self, text: str):
        self.seen.update(hash(line) for line in text.split("\n"))

    def text(self, where: str, text: str):
        """Judge each line once: an append-only log repeats its lines in every commit."""
        fresh = []
        for line in text.split("\n"):
            key = hash(line)
            if key not in self.seen:
                self.seen.add(key)
                fresh.append(line)
        for name, count in sorted(classes_of("\n".join(fresh), self.own, self.hosts).items()):
            self.refusals.append(f"{where}: {name}, {count}")

    def place(self, path: str) -> str:
        """A path that is itself private is not printed."""
        return "<a path that holds a private name>" if classes_of(path, self.own, self.hosts) else path


# ---------------------------------------------------------------- the range

def holds(repo, root: str, tip: str) -> bool:
    """Is `root` an ancestor of `tip`? An unknown root (exit 128) is no ancestor: this clone does not have the old history."""
    return subprocess.run(["git", "-C", str(repo), "merge-base", "--is-ancestor", root, tip], capture_output=True).returncode == 0


def large_allowed(repo, tip: str) -> set[str]:
    listed = git(repo, "show", f"{tip}:tools/proof-size-allowlist.txt", check=False).decode("utf-8", "replace")
    return set(LARGE_OK) | {line.rpartition("\t")[0] for line in listed.splitlines() if "\t" in line and not line.startswith("#")}


def check_range(repo, bases: list[str], tip: str, judge: Judge, replaced=REPLACED_ROOTS) -> int:
    """Judge every commit that `tip` holds and no base holds. Returns the number of commits."""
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
        # The owner's own address on a commit is the owner's choice; a machine or account name there is not.
        identity = "\n".join(line for line in head.split("\n") if line.startswith(("author ", "committer ")))
        found = classes_of(MAIL.sub("", identity), judge.own, judge.hosts)
        judge.refusals += [f"commit {commit[:9]}, author or committer: {name}, {count}" for name, count in sorted(found.items())]
    allowed, published, blobs = large_allowed(repo, tip), {}, []
    listed = git(repo, "show", f"{tip}:tools/blobs-read.txt", check=False).decode("utf-8", "replace").splitlines()
    looked_at = {line.split()[0] for line in listed if line.strip() and not line.startswith("#")}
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
    done, paths, unseen = set(), set(), collections.Counter()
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
            if blob in done or blob not in new:
                continue
            done.add(blob)
            data = read(blob)
            if data is None:
                raise NotChecked(f"blob {blob[:9]} cannot be read")
            if len(data) > LIMIT and path not in allowed and not path.startswith(".agents/log/"):
                judge.refusals.append(f"commit {commit[:9]}, {judge.place(path)}: {len(data)} bytes, over {LIMIT}")
            if blob in looked_at:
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
    for line in judge.refusals[:60]:
        print("PUSH-RANGE:", line)
    if len(judge.refusals) > 60:
        print(f"PUSH-RANGE: and {len(judge.refusals) - 60} more")
    if judge.refusals:
        print(f"PUSH-RANGE FAIL: {len(judge.refusals)} finding(s) in {commits} commit(s) of {what}. Nothing is printed of the text itself.")
        print("  remedy: change the commit that adds it (a later commit does not take it out of the range), then push again")
        return 1
    print(f"PUSH-RANGE ok: {commits} commit(s) of {what}")
    return 0


def new_judge(repo) -> Judge:
    accounts, hosts = live_names(repo)
    return Judge(name_patterns(accounts), hosts)


def exists(repo, commit: str) -> bool:
    return bool(commit) and not ZERO.match(commit) and bool(git(repo, "rev-parse", "-q", "--verify", commit + "^{commit}", check=False))


def hook(repo, remote: str, lines: list[str]) -> int:
    judge, total = new_judge(repo), 0
    tracked = git(repo, "for-each-ref", "--format=%(objectname)", f"refs/remotes/{remote}").decode("ascii").split()
    for line in lines:
        _, local, name, there = line.split(" ")
        if ZERO.match(local):
            continue   # a deletion publishes nothing
        judge.text("the name of a pushed ref", name)
        if git(repo, "cat-file", "-t", local).strip() == b"tag":
            judge.text("the text of a pushed tag", git(repo, "cat-file", "tag", local).decode("utf-8", "replace"))
        total += check_range(repo, sorted({c for c in [*tracked, there] if exists(repo, c)}), local, judge)
    return finish(judge, total, "this push")


def ci(repo) -> int:
    event_path, kind = os.environ.get("GITHUB_EVENT_PATH", ""), os.environ.get("GITHUB_EVENT_NAME", "")
    if not event_path:
        raise NotChecked("GITHUB_EVENT_PATH is not set: this is not a run of GitHub Actions")
    event = json.loads(Path(event_path).read_text(encoding="utf-8"))
    judge, total = new_judge(repo), 0
    if not os.environ.get("CFD_PII_HOSTNAMES"):
        print("PUSH-RANGE: the secret with the private names is not given to this run; the shapes are checked, the names are not")
    for part in ("pull_request", "issue", "comment", "review"):
        for field in ("title", "body"):
            judge.text(f"the {field} of the {part.replace('_', ' ')}", (event.get(part) or {}).get(field) or "")
    if kind == "push":
        base, tip = event["before"], event["after"]
        if not exists(repo, base) and not ZERO.match(base):
            print("PUSH-RANGE: the commit before this push is not here (a forced push): every commit is read")
        total = check_range(repo, [base] if exists(repo, base) else [], tip, judge)
    elif kind == "pull_request":
        pull = event["pull_request"]
        judge.text("the branch name of the pull request", pull["head"]["ref"])
        if not exists(repo, pull["base"]["sha"]) or not exists(repo, pull["head"]["sha"]):
            raise NotChecked("the commits of the pull request are not here: check out with fetch-depth 0")
        total = check_range(repo, [pull["base"]["sha"]], pull["head"]["sha"], judge)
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
        print(f"PUSH-RANGE-INACTIVE: {problem}\n  remedy: bash tools/setup-clone.sh")
        return 1
    print("PUSH-RANGE hook is active")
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
        ("a commit message", "a.txt", b"clean", f"fix {home_mac}", "message: home folder"),
    ]
    clean = [
        ("placeholders", "a.txt", f"/Us" f"ers/<name>/x C:{bs}Us" f"ers{bs}Public{bs}x /ho" f"me/runner/x {{user}}".encode(), "m"),
        ("a name inside of a word", "a.txt", f"pre{who}post".encode(), "m"),
        ("a planted key", "a.txt", ("sk-ant-" "test-canary-" + "a1" * 40).encode(), "m"),
        ("a picture that was looked at", "a.png", png(b"tEXt", b"a\0b"), "m" + seen),
        ("a large file of the product", "docs/docs-index.js", b"x\n" * LIMIT, "m"),
    ]
    bad, own = 0, name_patterns([who])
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
        for label, path, data, message, *want in [*cases, *clean]:
            run("checkout", "-q", "--detach", base)
            commit("one.txt", b"1", "one")
            commit(path, data, message)
            (repo / path).unlink()
            run("add", "-A")
            run("commit", "-q", "--allow-empty", "-m", "takes it out again")
            judge = Judge(own, [box])
            count = check_range(repo, [base], "HEAD", judge)
            text = "\n".join(judge.refusals)
            if want and want[0] not in text:
                print(f"SELF-TEST FAIL: not caught in a middle commit: {label}")
                bad += 1
            if not want and judge.refusals:
                print(f"SELF-TEST FAIL: clean but refused: {label}: {text}")
                bad += 1
            if count != 3 or who in text.lower() or box in text.lower() or sid in text:
                print(f"SELF-TEST FAIL: {label}: {count} commits, or the output holds the text")
                bad += 1
        # A line that is public already is not new; the same file with one more private line is refused.
        run("checkout", "-q", "--detach", base)
        for data, red in ((f"published {home_mac}\nmore\n", False), (f"published {home_mac}\nagain {home_mac}\n", True)):
            judge = Judge(own, [])
            check_range(repo, [base], commit("old.txt", data.encode(), "grow"), judge)
            if bool(judge.refusals) != red:
                print(f"SELF-TEST FAIL: a published line and a new one: expected refused={red}")
                bad += 1
            run("checkout", "-q", "--detach", base)
        for label, bases in (("the replaced root in the range", []), ("the replaced root behind the base", [base])):
            tip = commit("x.txt", b"x", "x")
            judge = Judge(own, [])
            check_range(repo, bases, tip, judge, replaced=(base,))
            if not any("was replaced" in r for r in judge.refusals):
                print(f"SELF-TEST FAIL: {label}")
                bad += 1
        try:
            check_range(repo, [], "0123456789", Judge(own, []))
            print("SELF-TEST FAIL: a range that cannot be read passed")
            bad += 1
        except NotChecked:
            pass
        # A file that a person read: its id in the list of the tip ends the matter.
        commit("planted.txt", home_mac.encode(), "plant")
        blob = git(repo, "rev-parse", "HEAD:planted.txt").decode().strip()
        judge = Judge(own, [])
        check_range(repo, [base], commit("tools/blobs-read.txt", f"{blob}  a planted name\n".encode(), "read"), judge)
        if judge.refusals:
            print("SELF-TEST FAIL: a blob of tools/blobs-read.txt is judged again")
            bad += 1
        # The event of a pull request: its text counts too.
        event = repo / "event.json"
        event.write_text(json.dumps({"pull_request": {"title": "t", "body": home_mac, "base": {"sha": base}, "head": {"sha": base, "ref": "b"}}}),
                         encoding="utf-8", newline="\n")
        result = subprocess.run([sys.executable, str(Path(__file__).resolve()), "--ci"], cwd=repo, capture_output=True, text=True, encoding="utf-8",
                                env={**env, "GITHUB_EVENT_PATH": str(event), "GITHUB_EVENT_NAME": "pull_request"})
        if result.returncode != 1 or "the body of the pull request: home folder" not in result.stdout or who in result.stdout:
            print(f"SELF-TEST FAIL: the text of a pull request: exit {result.returncode}")
            bad += 1
        # The hook on a real push, and the check that it is on.
        run("init", "-q", "--bare", "there.git")
        run("remote", "add", "origin", str(repo / "there.git"))
        if check_active(repo) != 1:
            print("SELF-TEST FAIL: a clone without the hook counts as active")
            bad += 1
        run("config", "core.hooksPath", str(TOOLS / "hooks"))
        if check_active(repo) != 0:
            print("SELF-TEST FAIL: a clone with the hook counts as inactive")
            bad += 1
        run("checkout", "-q", "--detach", base)
        commit("m.txt", home_mac.encode(), "adds")
        (repo / "m.txt").unlink()
        commit("n.txt", b"n", "takes out")
        push = subprocess.run(["git", "push", "-q", "origin", "HEAD:refs/heads/x"], cwd=repo, capture_output=True, env=env)
        there = subprocess.run(["git", "--git-dir", str(repo / "there.git"), "for-each-ref"], capture_output=True).stdout
        if push.returncode == 0 or there or b"PUSH-RANGE FAIL" not in push.stdout + push.stderr:
            print(f"SELF-TEST FAIL: a push with a private middle commit: exit {push.returncode}, published: {bool(there)}")
            bad += 1
    if not bad:
        print(f"PUSH-RANGE self-test ok: {len(cases)} classes refused in a middle commit, {len(clean)} clean ones passed, "
              "a real push stopped, the text of a pull request read")
    return 1 if bad else 0


def main(argv: list[str]) -> int:
    repo = Path.cwd()
    if argv == ["--self-test"]:
        return self_test()
    if "--root" in argv:
        at = argv.index("--root")
        repo = Path(argv[at + 1])
        argv = argv[:at] + argv[at + 2:]
    try:
        if argv == ["--check-active"]:
            return check_active(repo)
        if argv == ["--ci"]:
            return ci(repo)
        if len(argv) == 2 and argv[0] == "--hook":
            return hook(repo, argv[1], sys.stdin.read().splitlines())
        if len(argv) == 2 and argv[0] == "--range" and ".." in argv[1]:
            base, _, tip = argv[1].partition("..")
            judge = new_judge(repo)
            return finish(judge, check_range(repo, [base] if base else [], tip, judge), argv[1])
    except NotChecked as problem:
        print(f"PUSH-RANGE NOT CHECKED: {problem}. Nothing was judged, so this is no pass.")
        return 2
    print(__doc__.split("usage: ")[1].split("Exit 0")[0], file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
