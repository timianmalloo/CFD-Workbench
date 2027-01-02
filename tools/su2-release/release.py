#!/usr/bin/env python3
"""Make the file set of an SU2 release. Publishes nothing.

  python release.py gate [--variant omp]
  python release.py source --source SU2_CHECKOUT --out DIR [--words LIST] [--variant omp]
  python release.py make --archives DIR --source SU2_CHECKOUT --out DIR [--words LIST] [--variant omp]
  python release.py preview --source SU2_CHECKOUT --out DIR --words LIST --receipt FILE [--variant omp]
  python release.py check --archives DIR [--variant omp]
  python release.py scan --out DIR [--words LIST [--words-only] [--receipt FILE]]

--variant omp reads pins-omp.json: the build without MPI and CGNS. A part with "not_in" that names the variant
is left out of the notices; source_exclude of the pins is left out of the source archive, with a note in the set.
make refuses while a hash of an archive or of its SU2_CFD is not pinned: the hashes never come from the files
that it judges. source writes the set without the binary archives and SHA256SUMS, and scans it.

The source archive holds, in each submodule folder, an empty file with the name of the commit. SU2's own
preconfigure (meson_scripts/init.py) takes that as "already here" and downloads nothing.

Every file is scanned, also inside tar, zip and compressed members, for mail addresses, home paths and the user
and host name of the machine that runs the scan; these are findings unless the source archive of the same folder
holds the same text (then it is the SU2 project's, not ours).

The person's own words never leave their computer. --words LIST adds them; LIST is a file outside the repository: one private word on each line (3 characters or more, matched as a whole
word, case ignored), "# " notes, and "allow: TEXT" for a text that may hold a word. No word is ever printed.
With --words a finding is told only as a count for each file, never a member or a line. --words-only looks for the
words of LIST alone (for run logs, which hold the runner's paths). Subfolders of DIR are scanned too.

check is for a build, before its upload: each archive in DIR must equal its pin (a trial without pins passes), and every
file in it must have a component in components.json ("files": a path under bin, or a folder with "/" at its end).
A file with the mark of borrowed code (BORROWED) needs a component that is marked "borrowed" and names that file.
make does the same, and requires both processors by name.

--receipt FILE writes, after a scan with words and no finding, the date and the hash list of the scanned folder.
No release is published without it (docs/proof/su2-build-omp/before-publishing.md).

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
BORROWED = re.compile(rb"stackoverflow\.com|activestate\.com|pypi\.python\.org|/Cookbook/|original source", re.I)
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


def write_source(target, files, blobs, top, markers):
    with open(target, "wb") as raw, gzip.GzipFile(filename="", mode="wb", fileobj=raw, mtime=0) as packed, \
            tarfile.open(fileobj=packed, mode="w:", format=tarfile.GNU_FORMAT) as tar:
        for path in sorted([*files, *markers]):
            mode, repo, oid = files.get(path, ("100644", None, None))
            data = blobs.read(repo, oid) if repo else b""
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


def without_component(archive, components):
    """Findings: an installed file without a component, borrowed code without its own, a named file that is not there."""
    claims = [(entry, part) for part in components for entry in part.get("files", [])]
    used, found, tops = set(), [], set()
    with tarfile.open(archive) as tar:
        for member in tar:
            if member.isdir():
                continue
            top, folder, inner = member.name.partition("/bin/")
            tops.add(top)
            path = folder.lstrip("/") + inner if folder else member.name
            owners = [(e, p) for e, p in claims if inner == e or (e.endswith("/") and inner.startswith(e))]
            used.update(e for e, _ in owners)
            if not owners or len(tops) > 1 or not member.isfile():
                found.append(f"no component: {path}")
            elif BORROWED.search(tar.extractfile(member).read()) and not any(p.get("borrowed") and e == inner for e, p in owners):
                found.append(f"borrowed code without its own component: {path}")
    return found + [f"named but not installed: {e}" for e in sorted({e for e, _ in claims} - used)]


def require_components(archive, components):
    found = without_component(archive, components)
    if found:
        raise Refusal(f"{Path(archive).name}: " + "; ".join(found[:20]))


def check_built(archives, pins, components):
    """The archives of a build job, before anything is uploaded."""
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


def source_files(source, pins):
    """The files and the empty marker files of the source archive."""
    seen = {}
    files = {path: (mode, repo, oid) for path, mode, repo, oid in
             walk(source, pins["commit"], pins.get("source_exclude", []), seen)}
    for prefix in pins.get("source_exclude", []):
        if (None, prefix) not in seen:
            raise Refusal(f"nothing to leave out at {prefix}")
    markers = [f"{path}/{oid}" for path, oid in seen.items() if isinstance(path, str)]
    return files, markers


def gate(components, approval):
    """True when a blocked component passes on its written approval. Raises when it may not pass."""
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
    top = f"su2-{pins['version']}-source"
    lines = ["# SU2 source and texts: scan with the private words, before any upload",
             f"# date: {datetime.date.today().isoformat()}", f"# commit: {commit}", "# findings: 0",
             f"{pins['source_tar_sha256']}  {top}.tar (unpacked)",
             *(f"{sha256(out / n)}  {n}" for n in sorted(names) if n != f"{top}.tar.gz")]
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
        files, markers = source_files(source, pins)
        if "COPYING" not in files:
            raise Refusal("licence missing: COPYING is not in the source")
        _, repo, oid = files["COPYING"]
        made = {
            "LICENSE-SU2.txt": blobs.read(repo, oid),
            "THIRD-PARTY-LICENSES.txt": licences(components, files, blobs, root),
            "build.sh": script,
            "packages.txt": "".join(f"{p}\n" for p in packages.group(1).decode().split()).encode(),
            "RELEASE.md": text_bytes(template),
        }
        if pins.get("source_exclude"):
            made["SOURCE-LEFT-OUT.txt"] = ("These folders of the SU2 source tree are not in the source archive (a submodule folder holds only the empty "
                                           "file named after its commit). Nothing of them is compiled into the programs.\n"
                                           + "".join(f"{p}\n" for p in pins["source_exclude"])).encode()
        if approval:
            made["parmetis-approval.txt"] = text_bytes(approval)
        out.mkdir(parents=True, exist_ok=True)
        for name, data in made.items():
            (out / name).write_bytes(data)
        write_source(out / f"{top}.tar.gz", files, blobs, top, markers)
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
    parser.add_argument("command", choices=["gate", "source", "make", "preview", "check", "scan"])
    parser.add_argument("--archives", type=Path)
    parser.add_argument("--source", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--variant", choices=["omp"])
    parser.add_argument("--words", type=Path)
    parser.add_argument("--receipt", type=Path)
    parser.add_argument("--words-only", action="store_true")
    args = parser.parse_args(argv)
    suffix = f"-{args.variant}" if args.variant else ""
    pins = json.loads((HERE / f"pins{suffix}.json").read_text(encoding="utf-8"))
    components = in_variant(json.loads((HERE / "components.json").read_text(encoding="utf-8")), args.variant)
    approval = HERE / "parmetis-approval.txt"
    needed = {"gate": [], "source": ["source", "out"], "make": ["archives", "source", "out"], "scan": ["out"],
              "check": ["archives"],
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
