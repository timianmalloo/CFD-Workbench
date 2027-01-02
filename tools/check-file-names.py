#!/usr/bin/env python3
"""check-file-names: no file whose name one system matches and the other does not (class CASE-SPLIT, Ruling 480).

A pattern such as `*.cs` or `verify-*.py` finds `Signal.CS` on Windows and misses it on Linux, so a check that reads files by pattern
is green on Linux for a fault that it shows here. About thirty checks read files so. This one refuses such a name instead:
- the end of a file name is in small letters, in each folder: scripts under docs/proof are read by a check too.
  `log.blockMesh` is no such end: it is the output of a solver step, named for its program (STEP_OUTPUT), and no check reads that end;
- a name that fits one of PATTERNS fits it letter by letter;
- no two paths differ by capitals alone: Windows holds one of them.

  check-file-names.py [--self-test]   exit 0 clean, 1 a finding
"""
from collections import defaultdict
from fnmatch import fnmatchcase
from pathlib import Path, PurePosixPath
import re
import sys

from gate_files import worktree_files

ROOT = Path(__file__).resolve().parents[1]
PATTERNS = ("*Copy.cs", "verify-*.py", "check-*.py", "test_*.py", "rulings-*.md", "receipt*.md", "forensic-review-*.md")   # names that a check looks for

STEP_OUTPUT = re.compile(r"(log|exit|time)\.(record-)?(blockMesh|checkMesh|decomposePar|icoFoam|reconstructPar|reconstructParMesh|simpleFoam|SU2_CFD|surfaceCheck|surfaceFeatureExtract|topoSet)(-\w+)?")


def problems(paths):
    found, same = [], defaultdict(list)
    for path in paths:
        name = PurePosixPath(path)
        same[path.casefold()].append(path)
        if name.suffix != name.suffix.lower() and not STEP_OUTPUT.fullmatch(name.name):
            found.append(f"{path}: the end {name.suffix} has capitals")
        found += [f"{path}: fits {pattern} on Windows alone" for pattern in PATTERNS
                  if fnmatchcase(name.name.lower(), pattern.lower()) and not fnmatchcase(name.name, pattern)]
    return found + [f"{' and '.join(paths)} are one file on Windows" for paths in same.values() if len(paths) > 1]


def self_test():
    rows = [(["src/A.cs", "src/ACopy.cs", "docs/README.md", "LICENSE"], 0), (["src/Signal.CS"], 1), (["docs/proof/example/Read.PS1"], 1), (["docs/proof/example/log.PS1"], 1), (["docs/proof/example/log.blockMesh", "docs/proof/example/time.SU2_CFD"], 0), (["src/Acopy.cs"], 1), (["tools/Verify-a.py"], 1),
            (["docs/a.md", "docs/A.md"], 1), (["docs/Notes/a.md", "docs/notes/a.md"], 1)]
    bad = [(paths, problems(paths)) for paths, wanted in rows if len(problems(paths)) != wanted]
    for paths, got in bad:
        print(f"check-file-names self-test: {paths}: {got}")
    print(f"check-file-names self-test: {len(rows)} rows, {len(bad)} red")
    return 1 if bad else 0


def main(words):
    if words == ["--self-test"]:
        return self_test()
    paths = [path if isinstance(path, str) else Path(path).as_posix() for path in worktree_files(ROOT)]
    found = problems(paths) if paths else ["git names no file"]
    for line in found:
        print("FILE-NAME " + line)
    print(f"check-file-names: {len(paths)} files, {len(found)} finding(s)")
    return 1 if found else 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main(sys.argv[1:]))
