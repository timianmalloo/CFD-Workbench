#!/usr/bin/env python3
"""Make the file set of an SU2 release. Publishes nothing.

  python release.py gate [--variant omp]
  python release.py source --source SU2_CHECKOUT --out DIR [--words LIST] [--variant omp]
  python release.py make --archives DIR --source SU2_CHECKOUT --out DIR [--words LIST] [--variant omp]
  python release.py preview --source SU2_CHECKOUT --out DIR --words LIST --receipt FILE [--variant omp]
  python release.py check --archives DIR [--variant omp]
  python release.py compare --out DIR --commit SHA [--variant omp]   (the text of the receipt in $RECEIPT)
  python release.py scan --out DIR [--words LIST [--words-only] [--receipt FILE]]

--variant omp reads pins-omp.json: the build without MPI and CGNS. A part with "not_in" that names the variant
is left out of the notices; source_exclude of the pins is left out of the source archive, with a note in the set.
make refuses while a hash of an archive or of its SU2_CFD is not pinned: the hashes never come from the files
that it judges. source writes the set without the binary archives and SHA256SUMS, and scans it.

The source archive holds, in each submodule folder, an empty file with the name of the commit. SU2's own
preconfigure (meson_scripts/init.py) takes that as "already here" and downloads nothing. In the folder CFD-Workbench
it holds our recipe and the list of what was left out.

Every file is scanned, also inside tar, zip and compressed members, for mail addresses, home paths and the user
and host name of the machine that runs the scan; these are findings unless the source archive of the same folder
holds the same text (then it is the SU2 project's, not ours).

The person's own words never leave their computer. --words LIST adds them; LIST is a file outside the repository: one private word on each line (3 characters or more, matched as a whole
word, case ignored), "# " notes, and "allow: TEXT" for a text that may hold a word. No word is ever printed.
With --words a finding is told only as a count for each file, never a member or a line. --words-only looks for the
words of LIST alone (for run logs, which hold the runner's paths). Subfolders of DIR are scanned too.

check is for a build, before its upload: each archive in DIR must equal its pin (a trial without pins passes), and every
file in it must have a component in components.json ("files": a path under the install folder).
source, make and preview do the same for every file of the source archive ("source_files": a path, or a folder with
"/" at its end). In both, a file with the mark of borrowed code (BORROWED) needs a component that is marked "borrowed"
and names that file; "cites" names the source files that were read and only cite a page. A name that matches nothing
is refused too, and so is a component whose terms are empty, unknown or "not found".

--receipt FILE writes, after a scan with words and no finding, the date and the hash list of the scanned folder.
No release is published without it (docs/proof/su2-build-omp/before-publishing.md).

compare is for the workflow: the files in DIR must be exactly those of the receipt of preview, and the commit too.
The receipt holds fixed words, a date, a commit, hashes and the names in SET_NAMES, and nothing else: preview cannot
write another line and compare refuses one, without showing it. compare proves that what is uploaded is what the
receipt names. That the scan really ran is the act of the person who sends the receipt.

preview is for the person's computer, BEFORE anything is uploaded: it makes the source archive and the texts of the
set from the same inputs as the workflow, checks the hash of the unpacked source archive against the pin, scans
them with the words and writes a receipt that names their hashes and the commit of this repository, which must be committed. It tells only file names and counts. It needs
Python 3.15 and git, no Linux. The pin is of the tar inside the .gz: the compressed bytes differ between zlib and
zlib-ng (Python on Windows), the tar does not. The binary archives are not made here.

DIR of --archives holds exactly the two archives of the pins. --out must not exist or be empty.
A component marked "blocked" in components.json stops gate and make, unless the written approval of its
owner is in parmetis-approval.txt beside this script; that file then goes into the release.
The same input gives the same bytes on the same Python and zlib.
"""

import argparse
import bz2
import datetime
import getpass
import gzip
import hashlib
import io
import json
import lzma
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import sys
import tarfile
import zipfile
import zlib

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
MTIME = 946684800  # the fixed time of build.sh
MAIL = re.compile(rb"[A-Za-z0-9._%+-]{1,64}@[A-Za-z0-9-]{1,63}(?:\.[A-Za-z0-9-]{1,63})*\.[A-Za-z]{2,24}")
HOME = re.compile(rb"(?:/home/|/Users/|[A-Za-z]:\\+Users\\+)[A-Za-z0-9._-]{2,64}", re.I)
BORROWED = re.compile(rb"stackoverflow\.com|activestate\.com|pypi\.python\.org|/Cookbook/|original source"
                      rb"|based\s+on\s+(?:https?://|the\s+(?:following|program)\b)|inspired by the following", re.I)
NO_TERMS = re.compile(r"\s*|.*\b(?:not found|unknown)\b.*", re.I | re.S)
SET_NAMES = ("LICENSE-SU2.txt", "RELEASE.md", "SOURCE-LEFT-OUT.txt", "THIRD-PARTY-LICENSES.txt", "build.sh",
             "packages.txt", "parmetis-approval.txt")
RECEIPT_HEAD = "# SU2 source and texts: scan with the private words, before any upload"
LEFT_OUT = """These folders and files of the SU2 source tree are not in the source archive (a submodule folder that is left out whole holds
only the empty file named after its commit). Nothing of them is compiled into the programs, and the build reads
nothing of them. SU2's Python tools (SU2_PY and externals/FADO) are at SU2's own release:
https://github.com/su2code/SU2/releases/tag/v8.5.0

SU2's meson.build asks for three of them: the Python tools, the unit tests and the test library catch2. The source
archive holds meson.build as SU2 wrote it. The recipe (CFD-Workbench/build.sh in the archive) takes these three
lines out of its working copy before it configures the build:

    catch2_dep = declare_dependency(include_directories: 'externals/catch2/')
    subdir('SU2_PY')
    subdir('UnitTests')

Left out:

"""
PROCESSORS = ("x86_64", "aarch64")
PACKED = {b"\x1f\x8b": gzip.decompress, b"\xfd7zXZ\x00": lzma.decompress, b"BZh": bz2.decompress}


class Refusal(Exception):
    pass


def sha256(path):
    with open(path, "rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def text_bytes(path):
    """A text file of this repository with LF line ends, the same on every checkout."""
    return Path(path).read_bytes().replace(b"\r\n", b"\n")


def git(repo, *args):
    run = subprocess.run(["git", "-C", str(repo), *args], capture_output=True)
    if run.returncode:
        raise Refusal(f"git {args[0]} failed in {Path(repo).name}: {run.stderr.decode(errors='replace').strip()}")
    return run.stdout


def walk(repo, commit, skip=(), modules=None, prefix=""):
    """Every file of the commit and of its submodules: (path, mode, repository, object id).

    A path under skip is not yielded, and a submodule there needs no checkout. modules gets the commit of
    every submodule of the top repository, and each prefix of skip that matched as the key (None, prefix).
    """
    for entry in git(repo, "ls-tree", "-r", "-z", "--full-tree", commit).split(b"\0"):
        if not entry:
            continue
        meta, raw = entry.split(b"\t", 1)
        mode, _, oid = meta.decode().split()
        path = raw.decode()
        if mode == "160000" and modules is not None and not prefix:
            modules[path] = oid
        left = [x for x in skip if (prefix + path) == x or (prefix + path).startswith(x + "/")]
        if left:
            if modules is not None:
                modules[(None, left[0])] = True
            continue
        if mode == "160000":
            sub = Path(repo) / path
            if not (sub / ".git").exists():
                raise Refusal(f"submodule {prefix}{path} is not checked out")
            yield from walk(sub, oid, skip, modules, f"{prefix}{path}/")
        else:
            yield prefix + path, mode, repo, oid


class Blobs:
    """One `git cat-file --batch` for each repository."""

    def __init__(self):
        self.open = {}

    def read(self, repo, oid):
        proc = self.open.get(repo)
        if proc is None:
            proc = self.open[repo] = subprocess.Popen(
                ["git", "-C", str(repo), "cat-file", "--batch"], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        proc.stdin.write(oid.encode() + b"\n")
        proc.stdin.flush()
        head = proc.stdout.readline().split()
        if len(head) != 3:
            raise Refusal(f"object {oid} is missing")
        data = proc.stdout.read(int(head[2]))
        proc.stdout.read(1)
        return data

    def close(self):
        for proc in self.open.values():
            proc.stdin.close()
            proc.stdout.close()
            proc.wait()


def write_source(target, files, blobs, top, added):
    with open(target, "wb") as raw, gzip.GzipFile(filename="", mode="wb", fileobj=raw, mtime=0) as packed, \
            tarfile.open(fileobj=packed, mode="w:", format=tarfile.GNU_FORMAT) as tar:
        for path in sorted([*files, *added]):
            mode, repo, oid = files.get(path, ("100644", None, None))
            data = blobs.read(repo, oid) if repo else added[path]
            info = tarfile.TarInfo(f"{top}/{path}")
            info.mtime = MTIME
            if mode == "120000":
                info.type, info.linkname, info.mode = tarfile.SYMTYPE, data.decode(), 0o777
                tar.addfile(info)
            else:
                info.size, info.mode = len(data), 0o755 if mode == "100755" else 0o644
                tar.addfile(info, io.BytesIO(data))


def comment_with(data, marker, path):
    for block in re.findall(rb"/\*.*?\*/", data, re.S):
        if marker.encode() in block:
            return block
    raise Refusal(f"licence missing: no comment with '{marker}' in {path}")


def licences(components, files, blobs, root):
    out = [b"Terms of the software that is linked into or shipped with these SU2 builds.\n"]
    for part in components:
        out.append(f"\n{'=' * 78}\n{part['name']}\nHow it is in the build: {part['how']}\n"
                   f"Licence: {part['licence']}\n".encode())
        if not part.get("texts"):
            raise Refusal(f"licence missing: {part['name']} names no text")
        for text in part["texts"]:
            name = text.get("source") or text["repo"]
            if "source" in text:
                if name not in files:
                    raise Refusal(f"licence missing: {name} is not in the source")
                _, repo, oid = files[name]
                data = blobs.read(repo, oid).replace(b"\r\n", b"\n")
            else:
                if not (root / name).is_file():
                    raise Refusal(f"licence missing: {name}")
                data = text_bytes(root / name)
            if "comment_with" in text:
                data = comment_with(data, text["comment_with"], name)
            if not data.strip():
                raise Refusal(f"licence missing: {name} is empty")
            out.append(f"\n--- {name} ---\n".encode() + data.rstrip(b"\n") + b"\n")
    return b"".join(out)


def in_variant(components, variant):
    return [p for p in components if variant not in p.get("not_in", [])]


def whole_word(word):
    return re.compile(rb"(?<![A-Za-z0-9])" + re.escape(word.encode()) + rb"(?![A-Za-z0-9])", re.I)


def private_words(path):
    """(patterns of the words, allowed texts) of a list that lies outside the repository; none without a list."""
    if path is None:
        return [], []
    path = Path(path).resolve()
    if path.is_relative_to(ROOT):
        raise Refusal("the list of private words must lie outside the repository")
    words, allowed = [], []
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        line = line.strip()
        if line.startswith("allow:"):
            allowed.append(line[6:].strip().encode())
        elif line and not line.startswith("#"):
            if len(line) < 3:
                raise Refusal("a private word has fewer than 3 characters")
            words.append(whole_word(line))
    if not words:
        raise Refusal("the list of private words holds no word")
    return words, [x for x in allowed if x]


def contents(label, data, depth=0):
    """(label, bytes, opened) of a file and of everything packed in it. opened is False for a broken container."""
    if depth > 8:
        yield label, data, False
        return
    try:
        for magic, unpack in PACKED.items():
            if data.startswith(magic):
                yield from contents(label, unpack(data), depth + 1)
                return
        if data[257:262] == b"ustar":
            with tarfile.open(fileobj=io.BytesIO(data)) as tar:
                for member in tar:
                    inner = f"{label}!{member.name}"
                    yield inner, " ".join([member.name, member.linkname, member.uname, member.gname]).encode(), True
                    if member.isfile():
                        yield from contents(inner, tar.extractfile(member).read(), depth + 1)
            return
        if data.startswith(b"PK\x03\x04"):
            with zipfile.ZipFile(io.BytesIO(data)) as packed:
                for member in packed.infolist():
                    inner = f"{label}!{member.filename}"
                    yield inner, member.filename.encode() + b" " + member.comment, True
                    yield from contents(inner, packed.read(member), depth + 1)
            return
    except (OSError, EOFError, ValueError, RuntimeError, NotImplementedError,
            lzma.LZMAError, tarfile.TarError, zipfile.BadZipFile, zlib.error):
        yield label, data, False
        return
    yield label, data, True


def files_in(folder):
    """Every file under the folder with its name in it; the source archive first."""
    found = [(p.relative_to(folder).as_posix(), p) for p in Path(folder).rglob("*") if p.is_file()]
    return sorted(found, key=lambda item: (not item[0].endswith("-source.tar.gz"), item[0]))


def scan(folder, private, machine=None, words_only=False):
    """Findings in every file of the folder, without the words themselves."""
    words, allowed = private
    upstream, found = set(), []
    machine = ("", "") if words_only else machine or (getpass.getuser(), socket.gethostname())
    own = [(kind, whole_word(name)) for kind, name in zip(("user name", "host name"),
                                                           (machine[0], machine[1].split(".")[0])) if len(name) >= 3]

    def shown(label):
        raw = label.encode(errors="replace")
        for word in [*words, *(pattern for _, pattern in own)]:
            raw = word.sub(b"***", raw)
        return raw.decode(errors="replace")

    # the source archive first: what it holds of mail addresses and home paths is upstream's
    for name, path in files_in(folder):
        source = name.endswith("-source.tar.gz")
        for label, data, opened in contents(name, path.read_bytes()):
            checked = data
            for text in allowed:
                checked = checked.replace(text, b" ")
            found += [f"private word {n} in {shown(label)}"
                      for n, word in enumerate(words, 1) if word.search(checked) or word.search(label.encode())]
            general = [("mail address", m) for m in (MAIL.findall(data) if b"@" in data else [])]
            general += [("home path", m) for m in HOME.findall(data)]
            general += [(kind, m.lower()) for kind, pattern in own for m in pattern.findall(data)]
            if words_only:
                continue
            if not opened:
                general.append(("container that cannot be opened", hashlib.sha256(data).digest()))
            if source:
                upstream.update(m for _, m in general)
            else:
                found += sorted({f"{kind} in {shown(label)}" for kind, m in general if m not in upstream})
    return found


def receipt(folder, target, private, words_only=False):
    """The note that the publication needs: written only after a scan with the person's words and no finding."""
    if not private[0]:
        raise Refusal("a receipt needs the list of private words")
    if Path(target).resolve().is_relative_to(Path(folder).resolve()):
        raise Refusal("the receipt must lie outside the draft folder")
    Path(target).unlink(missing_ok=True)
    require_clean(folder, private, words_only)
    lines = ["# SU2: scan with the private words", f"# date: {datetime.date.today().isoformat()}", "# findings: 0",
             *(f"{sha256(p)}  {name}" for name, p in sorted(files_in(folder)))]
    Path(target).write_bytes("".join(line + "\n" for line in lines).encode())


def counted(found):
    """How many findings each file has: no member path, no line."""
    counts = {}
    for finding in found:
        name = finding.split(" in ", 1)[1].split("!")[0]
        counts[name] = counts.get(name, 0) + 1
    return "; ".join(f"{count} in {name}" for name, count in sorted(counts.items()))


def require_clean(folder, private, words_only=False):
    found = scan(folder, private, words_only=words_only)
    if found and private[0]:
        raise Refusal(f"private things, {len(found)} findings: {counted(found)}")
    if found:
        raise Refusal(f"private things, {len(found)} findings: " + "; ".join(found[:20]))


def program_sha256(archive):
    with tarfile.open(archive) as tar:
        for member in tar:
            if member.isfile() and member.name.endswith("bin/SU2_CFD"):
                return hashlib.file_digest(tar.extractfile(member), "sha256").hexdigest()
    raise Refusal(f"no SU2_CFD in {Path(archive).name}")


def unnamed(entries, components, key):
    """Findings: a file without a component, borrowed code without its own, a named file that is not there."""
    claims = [(entry, part) for part in components for entry in part.get(key, [])]
    cited = {path for part in components for path in part.get("cites", [])} if key == "source_files" else set()
    used, found, seen = set(), [], set()
    for path, read in entries:
        seen.add(path)
        owners = [(e, p) for e, p in claims if path == e or (e.endswith("/") and path.startswith(e))]
        used.update(e for e, _ in owners)
        if not owners:
            found.append(f"no component: {path}")
        elif path not in cited and not any(p.get("borrowed") and e == path for e, p in owners) and BORROWED.search(read()):
            found.append(f"borrowed code without its own component: {path}")
    return found + [f"named but not there: {e}" for e in sorted(({e for e, _ in claims} - used) | (cited - seen))]


def without_component(archive, components):
    entries, tops, odd = [], set(), []
    with tarfile.open(archive) as tar:
        for member in tar:
            if member.isdir():
                continue
            inside = re.fullmatch(r"(?:\./)?(opt/(?:[^/]+/)*?)((?:bin|share)/.+)", member.name)
            if not inside or not member.isfile():
                odd.append(f"no component: {member.name}")
                continue
            tops.add(inside[1])
            entries.append((inside[2], lambda data=tar.extractfile(member).read(): data))
    if len(tops) > 1:
        odd.append(f"no component: more than one install folder {sorted(tops)}")
    return odd + unnamed(entries, components, "files")


def require_components(archive, components):
    found = without_component(archive, components)
    if found:
        raise Refusal(f"{Path(archive).name}: " + "; ".join(found[:20]))


def require_terms(components):
    bad = [part["name"] for part in components if NO_TERMS.fullmatch(part["licence"])]
    if bad:
        raise Refusal("terms not found: " + "; ".join(bad))


def check_built(archives, pins, components):
    """The archives of a build job, before anything is uploaded."""
    require_terms(components)
    built = sorted(archives.iterdir())
    if not built:
        raise Refusal("no archive to check")
    for path in built:
        if path.name not in pins["archives"]:
            raise Refusal(f"an archive that no pin names: {path.name}")
        for key, digest in (("archives", sha256(path)), ("su2_cfd_sha256", program_sha256(path))):
            if pins[key].get(path.name) not in (None, digest):
                raise Refusal(f"SHA-256 differs: {path.name} ({key})")
        require_components(path, components)


def commit_of(root):
    """The commit of this repository, when no tracked file differs from it."""
    if git(root, "status", "--porcelain", "--untracked-files=no").strip():
        raise Refusal("this repository holds changes that are not committed")
    return git(root, "rev-parse", "HEAD").decode().strip()


def left_out(pins):
    return (LEFT_OUT + "".join(f"{p}\n" for p in pins["source_exclude"])).encode()


def source_files(source, pins, script):
    """The files of the source archive, and the files that we add: {path: bytes}."""
    seen = {}
    files = {path: (mode, repo, oid) for path, mode, repo, oid in
             walk(source, pins["commit"], pins.get("source_exclude", []), seen)}
    for prefix in pins.get("source_exclude", []):
        if (None, prefix) not in seen:
            raise Refusal(f"nothing to leave out at {prefix}")
    added = {f"{path}/{oid}": b"" for path, oid in seen.items() if isinstance(path, str)}
    added["CFD-Workbench/build.sh"] = script
    if pins.get("source_exclude"):
        added["CFD-Workbench/SOURCE-LEFT-OUT.txt"] = left_out(pins)
    return files, added


def gate(components, approval):
    """True when a blocked component passes on its written approval. Raises when it may not pass."""
    require_terms(components)
    blocked = [f"{p['name']}: {p['blocked']}" for p in components if "blocked" in p]
    if blocked and not (approval and approval.is_file() and approval.read_bytes().strip()):
        raise Refusal("may not be passed on (no written approval): " + "; ".join(blocked))
    return bool(blocked)


def make(archives, source, out, pins, components, words, root=ROOT, template=HERE / "RELEASE.md", approval=None):
    for key in ("archives", "su2_cfd_sha256"):
        for processor in PROCESSORS:
            if sum(name.endswith(f"-{processor}.tar.gz") for name in pins.get(key, {})) != 1:
                raise Refusal(f"not pinned: {key} names no archive, or more than one, for {processor}")
        missing = sorted(name for name in pins["archives"] if not pins.get(key, {}).get(name))
        if missing:
            raise Refusal(f"not pinned: {key} of {missing}. A trial build writes no release set.")
    if not pins.get("source_tar_sha256"):
        raise Refusal("not pinned: source_tar_sha256")
    needs_approval = gate(components, approval)
    found = sorted(p.name for p in archives.iterdir())
    if found != sorted(pins["archives"]):
        raise Refusal(f"the archive folder must hold exactly {sorted(pins['archives'])}, it holds {found}")
    for name, digest in pins["archives"].items():
        if sha256(archives / name) != digest:
            raise Refusal(f"SHA-256 differs: {name}")
        if program_sha256(archives / name) != pins["su2_cfd_sha256"][name]:
            raise Refusal(f"SHA-256 differs: SU2_CFD in {name}")
        require_components(archives / name, components)
    top = f"su2-{pins['version']}-source"
    made = write_set(source, out, pins, components, root, template, approval if needs_approval else None)
    for name in pins["archives"]:
        shutil.copyfile(archives / name, out / name)

    named = sorted([*made, *pins["archives"]])
    found = sorted(p.name for p in out.iterdir())
    if found != named:
        raise Refusal(f"files that nobody named: {sorted(set(found) ^ set(named))}")
    require_clean(out, words)
    (out / "SHA256SUMS").write_bytes("".join(f"{sha256(out / n)}  {n}\n" for n in named).encode())
    return [*named, "SHA256SUMS"]


def tar_sha256(path):
    with gzip.open(path, "rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def receipt_lines(date, commit, tar_digest, digests):
    """The lines of the receipt of preview. Refuses a line that read_receipt would not take."""
    lines = [RECEIPT_HEAD, f"# date: {date}", f"# commit: {commit}", "# findings: 0", f"{tar_digest}  source.tar (unpacked)",
             *(f"{digest}  {name}" for name, digest in sorted(digests.items()))]
    read_receipt("\n".join(lines))
    return lines


def read_receipt(text):
    """(commit, {name: hash}) of a receipt of preview. Every line must have the one shape; no line is ever shown."""
    lines = text.replace("\r\n", "\n").rstrip("\n").split("\n")
    shapes = [re.escape(RECEIPT_HEAD), r"# date: [0-9-]{1,10}", r"# commit: ([0-9a-f]{40})", r"# findings: 0"]
    if len(lines) < 6 or not all(re.fullmatch(shape, line) for shape, line in zip(shapes, lines)):
        raise Refusal("the receipt has not the four lines that preview writes first, or names no hash")
    digests = {}
    for number, line in enumerate(lines[4:], 5):
        found = re.fullmatch(r"([0-9a-f]{64})  (source\.tar \(unpacked\)|[A-Za-z0-9.-]+)", line)
        if not found or found[2] in digests or found[2] not in ("source.tar (unpacked)", *SET_NAMES):
            raise Refusal(f"line {number} of the receipt is not a hash and a known name, each name once")
        digests[found[2]] = found[1]
    return lines[2].removeprefix("# commit: "), digests


def compare(folder, text, pins, commit):
    """What is about to be uploaded against the receipt. The archives and SHA256SUMS are judged by the pins in make."""
    wanted_commit, wanted = read_receipt(text)
    if wanted_commit != commit:
        raise Refusal("the receipt names another commit than the one that runs")
    found, source = {}, f"su2-{pins['version']}-source.tar.gz"
    for name, path in files_in(folder):
        if name == source:
            found["source.tar (unpacked)"] = tar_sha256(path)
        elif name != "SHA256SUMS" and name not in pins["archives"]:
            found[name] = sha256(path)
    differs = sorted(name for name in {*found, *wanted} if found.get(name) != wanted.get(name))
    if differs:
        raise Refusal("not what the receipt names: " + "; ".join(differs))


def preview(source, out, pins, components, private, target, root=ROOT, template=HERE / "RELEASE.md", approval=None):
    if not private[0]:
        raise Refusal("a receipt needs the list of private words")
    if not pins.get("source_tar_sha256"):
        raise Refusal("not pinned: source_tar_sha256")
    if Path(target).resolve().is_relative_to(Path(out).resolve()):
        raise Refusal("the receipt must lie outside the output folder")
    Path(target).unlink(missing_ok=True)
    commit = commit_of(root)
    needs_approval = gate(components, approval)
    names = write_set(source, out, pins, components, root, template, approval if needs_approval else None)
    require_clean(out, private)
    lines = receipt_lines(datetime.date.today().isoformat(), commit, pins["source_tar_sha256"],
                          {n: sha256(out / n) for n in names if not n.endswith("-source.tar.gz")})
    Path(target).write_bytes("".join(line + "\n" for line in lines).encode())
    return lines


def write_set(source, out, pins, components, root, template, approval):
    """Write the texts and the source archive; return their names."""
    script = text_bytes(root / pins["build_script"])
    if hashlib.sha256(script).hexdigest() != pins["build_script_sha256"]:
        raise Refusal("SHA-256 differs: the build script is not the one of the proven run")
    packages = re.search(rb"^PACKAGES=\(\n(.*?)^\)", script, re.S | re.M)
    if not packages:
        raise Refusal("the build script has no package list")
    if out.exists() and any(out.iterdir()):
        raise Refusal("the output folder is not empty")

    top = f"su2-{pins['version']}-source"
    blobs = Blobs()
    try:
        files, added = source_files(source, pins, script)
        if "COPYING" not in files:
            raise Refusal("licence missing: COPYING is not in the source")
        found = unnamed(((path, lambda at=(repo, oid): blobs.read(*at)) for path, (_, repo, oid) in files.items()),
                        components, "source_files")
        if found:
            raise Refusal("the source archive: " + "; ".join(found[:20]))
        _, repo, oid = files["COPYING"]
        made = {
            "LICENSE-SU2.txt": blobs.read(repo, oid),
            "THIRD-PARTY-LICENSES.txt": licences(components, files, blobs, root),
            "build.sh": script,
            "packages.txt": "".join(f"{p}\n" for p in packages.group(1).decode().split()).encode(),
            "RELEASE.md": text_bytes(template),
        }
        if pins.get("source_exclude"):
            made["SOURCE-LEFT-OUT.txt"] = left_out(pins)
        if approval:
            made["parmetis-approval.txt"] = text_bytes(approval)
        out.mkdir(parents=True, exist_ok=True)
        for name, data in made.items():
            (out / name).write_bytes(data)
        write_source(out / f"{top}.tar.gz", files, blobs, top, added)
    finally:
        blobs.close()
    if pins.get("source_tar_sha256") and tar_sha256(out / f"{top}.tar.gz") != pins["source_tar_sha256"]:
        raise Refusal("SHA-256 differs: the source archive is not the pinned one")
    return [*made, f"{top}.tar.gz"]


def source_only(source, out, pins, components, words, root=ROOT, template=HERE / "RELEASE.md", approval=None):
    if not pins.get("source_tar_sha256"):
        raise Refusal("not pinned: source_tar_sha256")
    needs_approval = gate(components, approval)
    names = write_set(source, out, pins, components, root, template, approval if needs_approval else None)
    require_clean(out, words)
    return names


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=["gate", "source", "make", "preview", "check", "compare", "scan"])
    parser.add_argument("--archives", type=Path)
    parser.add_argument("--source", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--variant", choices=["omp"])
    parser.add_argument("--words", type=Path)
    parser.add_argument("--receipt", type=Path)
    parser.add_argument("--words-only", action="store_true")
    parser.add_argument("--commit")
    args = parser.parse_args(argv)
    suffix = f"-{args.variant}" if args.variant else ""
    pins = json.loads((HERE / f"pins{suffix}.json").read_text(encoding="utf-8"))
    components = in_variant(json.loads((HERE / "components.json").read_text(encoding="utf-8")), args.variant)
    approval = HERE / "parmetis-approval.txt"
    needed = {"gate": [], "source": ["source", "out"], "make": ["archives", "source", "out"], "scan": ["out"],
              "check": ["archives"], "compare": ["out", "commit"],
              "preview": ["source", "out", "words", "receipt"]}[args.command]
    if not all(getattr(args, name) for name in needed):
        parser.error(f"{args.command} needs " + ", ".join("--" + n.replace("_", "-") for n in needed))
    try:
        if args.command == "gate":
            gate(components, approval)
            print("gate: passed")
            return 0
        if args.command == "check":
            check_built(args.archives, pins, components)
            print("check: no archive differs from a pin; every installed file has a component")
            return 0
        if args.command == "compare":
            compare(args.out, os.environ.get("RECEIPT", ""), pins, args.commit)
            print("compare: every file is the one of the receipt, at its commit")
            return 0
        words = private_words(args.words)
        if args.words_only and not words[0]:
            raise Refusal("--words-only needs the list of private words")
        if args.command == "scan":
            if args.receipt:
                receipt(args.out, args.receipt, words, args.words_only)
            else:
                require_clean(args.out, words, args.words_only)
            print("scan: no finding" + ("" if words[0] else " (general patterns only, not the private words)"))
        elif args.command == "preview":
            preview(args.source, args.out, pins, components, words, args.receipt,
                    template=HERE / f"RELEASE{suffix}.md", approval=approval)
            print("preview: no finding; receipt written")
        elif args.command == "source":
            print(*source_only(args.source, args.out, pins, components, words,
                               template=HERE / f"RELEASE{suffix}.md", approval=approval), sep="\n")
        else:
            print(*make(args.archives, args.source, args.out, pins, components, words,
                        template=HERE / f"RELEASE{suffix}.md", approval=approval), sep="\n")
    except (Refusal, OSError) as error:
        print(f"REFUSED: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
