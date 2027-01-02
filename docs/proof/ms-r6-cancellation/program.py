"""Was the command line in <root> built from the pinned commit, and from the sources that stand there now? (stdlib only)

    py -3.15 program.py <root> <full commit>     exit 0: yes; exit 2: refused, with a name

A clean source tree says nothing of an older program that still lies in bin/. So each product assembly beside the program is asked:
its build stamp names the commit, its symbol file belongs to it, the symbol file holds the SHA-256 of every source file of the project
as it stands in the tree, and the files that are embedded are in it byte for byte. Not covered: the packages of others.
"""

from hashlib import sha256
from pathlib import Path
import re
import struct
import subprocess
import sys

PROJECTS = ("Core", "Persistence", "Analysis", "Cli")
BIN = "src/CfdWorkbench.Cli/bin/Release/net10.0"


class Refused(Exception):
    """A named refusal: its first argument is the name."""

    def __str__(self):
        return f"{self.args[0]}: {self.args[1]}"


def git(root, *words):
    done = subprocess.run(["git", "-C", str(root), *words], capture_output=True, text=True, encoding="utf-8")
    if done.returncode:
        raise Refused("PROGRAM-NO-TREE", "git does not know this folder")
    return done.stdout


def symbol_id(pdb):
    """The id of a portable symbol file (ECMA-335 II.24.2, stream #Pdb): its first 16 bytes stand in the assembly that it belongs to."""
    if pdb[:4] != b"BSJB":
        raise Refused("PROGRAM-SYMBOLS", "no portable symbol file")
    at = 16 + struct.unpack_from("<I", pdb, 12)[0]
    count, at = struct.unpack_from("<H", pdb, at + 2)[0], at + 4
    for _ in range(count):
        offset, _size = struct.unpack_from("<II", pdb, at)
        end = pdb.index(b"\0", at + 8)
        if pdb[at + 8:end] == b"#Pdb":
            return pdb[offset:offset + 16]
        at += 8 + (end - at - 8) // 4 * 4 + 4
    raise Refused("PROGRAM-SYMBOLS", "the symbol file has no id")


def assembly(name, dll, pdb, commit, sources):
    """`sources`: {path: bytes} of the tracked files of the project."""
    stamps = {m.decode() for m in re.findall(rb"\d+\.\d+\.\d+\+([0-9a-f]{40})", dll)}
    if stamps != {commit}:
        raise Refused("PROGRAM-OTHER-COMMIT", f"{name} was built from {', '.join(sorted(s[:8] for s in stamps)) or 'no stated commit'}, not from {commit[:8]}")
    if symbol_id(pdb) not in dll:
        raise Refused("PROGRAM-SYMBOLS", f"the symbol file is not that of {name}")
    for path, data in sources.items():
        if sha256(data).digest() not in pdb if path.endswith(".cs") else data not in dll:
            raise Refused("PROGRAM-OTHER-SOURCE", f"{name} was not built from {path} as it stands")


def check(root, commit):
    root = Path(root)
    if git(root, "rev-parse", "HEAD").strip() != commit:
        raise Refused("PROGRAM-OTHER-TREE", f"the tree does not stand on {commit[:8]}")
    if git(root, "status", "--porcelain", "--", "src"):
        raise Refused("PROGRAM-OTHER-TREE", "its sources are changed")
    for project in PROJECTS:
        name, home = f"CfdWorkbench.{project}", f"src/CfdWorkbench.{project}"
        tracked = [p for p in git(root, "ls-files", "-z", "--", home).split("\0") if p and not p.endswith(".csproj")]
        try:
            sources = {p: (root / p).read_bytes() for p in tracked}
            dll, pdb = ((root / BIN / (name + end)).read_bytes() for end in (".dll", ".pdb"))
        except OSError as e:
            raise Refused("PROGRAM-MISSING", f"{name}: {Path(e.filename).name} cannot be read") from e
        if not any(p.endswith(".cs") for p in sources):
            raise Refused("PROGRAM-MISSING", f"{name} has no sources")
        assembly(name, dll, pdb, commit, sources)
    return f"program: {len(PROJECTS)} assemblies built from {commit[:8]} and from the sources as they stand"


if __name__ == "__main__":
    try:
        print(check(*sys.argv[1:3]))
    except Refused as e:
        print(f"REFUSED {e}")
        sys.exit(2)
