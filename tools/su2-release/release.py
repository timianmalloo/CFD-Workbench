#!/usr/bin/env python3
"""Make the file set of an SU2 release. Publishes nothing.

  python release.py gate [--variant omp]
  python release.py make --archives DIR --source SU2_CHECKOUT --out DIR [--variant omp --hashes SHA256_LIST]

--variant omp reads pins-omp.json: the build without MPI. A part with "not_in" that names the variant is left
out of the notices; source_exclude of the pins is left out of the source archive, with a note in the set.
--hashes gives the archive hashes only where pins hold none (a trial build).

DIR of --archives holds exactly the two archives of pins.json. --out must not exist or be empty.
A component marked "blocked" in components.json stops both commands, unless the written approval of its
owner is in parmetis-approval.txt beside this script; that file then goes into the release.
The same input gives the same bytes on the same Python and zlib.
"""

import argparse
import gzip
import hashlib
import io
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
MTIME = 946684800  # the fixed time of build.sh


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


def walk(repo, commit, prefix=""):
    """Every file of the commit and of its submodules: (path, mode, repository, object id)."""
    for entry in git(repo, "ls-tree", "-r", "-z", "--full-tree", commit).split(b"\0"):
        if not entry:
            continue
        meta, raw = entry.split(b"\t", 1)
        mode, _, oid = meta.decode().split()
        path = raw.decode()
        if mode == "160000":
            sub = Path(repo) / path
            if not (sub / ".git").exists():
                raise Refusal(f"submodule {prefix}{path} is not checked out")
            yield from walk(sub, oid, f"{prefix}{path}/")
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


def write_source(target, files, blobs, top):
    with open(target, "wb") as raw, gzip.GzipFile(filename="", mode="wb", fileobj=raw, mtime=0) as packed, \
            tarfile.open(fileobj=packed, mode="w:", format=tarfile.GNU_FORMAT) as tar:
        for path in sorted(files):
            mode, repo, oid = files[path]
            data = blobs.read(repo, oid)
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


def filled(pins, hashes):
    """A pin that is there always holds; a list of hashes only fills empty ones."""
    given = dict(line.split()[::-1] for line in hashes.splitlines() if line.strip())
    archives = {name: digest or given.get(name) for name, digest in pins["archives"].items()}
    missing = sorted(name for name, digest in archives.items() if not digest)
    if missing:
        raise Refusal(f"no SHA-256 for {missing}")
    return {**pins, "archives": archives}


def gate(components, approval):
    """True when a blocked component passes on its written approval. Raises when it may not pass."""
    blocked = [f"{p['name']}: {p['blocked']}" for p in components if "blocked" in p]
    if blocked and not (approval and approval.is_file() and approval.read_bytes().strip()):
        raise Refusal("may not be passed on (no written approval): " + "; ".join(blocked))
    return bool(blocked)


def make(archives, source, out, pins, components, root=ROOT, template=HERE / "RELEASE.md", approval=None):
    needs_approval = gate(components, approval)
    found = sorted(p.name for p in archives.iterdir())
    if found != sorted(pins["archives"]):
        raise Refusal(f"the archive folder must hold exactly {sorted(pins['archives'])}, it holds {found}")
    for name, digest in pins["archives"].items():
        if sha256(archives / name) != digest:
            raise Refusal(f"SHA-256 differs: {name}")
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
        files = {path: (mode, repo, oid) for path, mode, repo, oid in walk(source, pins["commit"])}
        for prefix in pins.get("source_exclude", []):
            dropped = [p for p in files if p.startswith(prefix + "/")]
            if not dropped:
                raise Refusal(f"nothing to leave out at {prefix}")
            for path in dropped:
                del files[path]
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
            made["SOURCE-LEFT-OUT.txt"] = ("These folders of the SU2 source tree are not in the source archive. Nothing of them is compiled into the programs.\n"
                                           + "".join(f"{p}\n" for p in pins["source_exclude"])).encode()
        if needs_approval:
            made["parmetis-approval.txt"] = text_bytes(approval)
        out.mkdir(parents=True, exist_ok=True)
        for name, data in made.items():
            (out / name).write_bytes(data)
        write_source(out / f"{top}.tar.gz", files, blobs, top)
    finally:
        blobs.close()
    for name in pins["archives"]:
        shutil.copyfile(archives / name, out / name)

    named = sorted([*made, f"{top}.tar.gz", *pins["archives"]])
    found = sorted(p.name for p in out.iterdir())
    if found != named:
        raise Refusal(f"files that nobody named: {sorted(set(found) ^ set(named))}")
    (out / "SHA256SUMS").write_bytes("".join(f"{sha256(out / n)}  {n}\n" for n in named).encode())
    return [*named, "SHA256SUMS"]


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=["gate", "make"])
    parser.add_argument("--archives", type=Path)
    parser.add_argument("--source", type=Path)
    parser.add_argument("--out", type=Path)
    parser.add_argument("--variant", choices=["omp"])
    parser.add_argument("--hashes", type=Path)
    args = parser.parse_args(argv)
    suffix = f"-{args.variant}" if args.variant else ""
    pins = json.loads((HERE / f"pins{suffix}.json").read_text(encoding="utf-8"))
    components = in_variant(json.loads((HERE / "components.json").read_text(encoding="utf-8")), args.variant)
    approval = HERE / "parmetis-approval.txt"
    try:
        if args.command == "gate":
            gate(components, approval)
            print("gate: passed")
        else:
            if not (args.archives and args.source and args.out):
                parser.error("make needs --archives, --source and --out")
            pins = filled(pins, args.hashes.read_text() if args.hashes else "")
            for name in make(args.archives, args.source, args.out, pins, components,
                             template=HERE / f"RELEASE{suffix}.md", approval=approval):
                print(name)
    except (Refusal, OSError) as error:
        print(f"REFUSED: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
