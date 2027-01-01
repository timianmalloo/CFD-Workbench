#!/usr/bin/env python3
"""REGISTER-CLASS-MISMATCH: every merge-driver binding in .gitattributes matches its file's format.

A path bound to merge=coord-register must parse as JSONL at HEAD (blank lines allowed).
A path bound to merge=defect-register must be a markdown file.
Glob patterns expand to the tracked files. Ring: fast (every push, run by check-docs.py).
Cost: one `git ls-files` per binding and one `git cat-file --batch` for all the files.
"""

import json
from pathlib import Path
import subprocess
import sys
import tempfile

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]


def git(*args):
    return subprocess.run(["git", "-C", str(ROOT), *args], capture_output=True, text=True,
                          encoding="utf-8", check=True).stdout


def bindings():
    """[(pattern, driver)] for every `merge=<driver>` line."""
    found = []
    for line in (ROOT / ".gitattributes").read_text(encoding="utf-8").splitlines():
        parts = line.split()
        if len(parts) < 2 or parts[0].startswith("#"):
            continue
        for attr in parts[1:]:
            if attr.startswith("merge="):
                found.append((parts[0], attr[len("merge="):]))
    return found


def blobs(paths):
    """{path: bytes, or None when the object is not there}: the index version (":path"), not HEAD's, because ls-files lists staged files
    and a newly staged file is not in HEAD yet. One git process for all of them: one for each file took minutes on Windows."""
    out = subprocess.run(["git", "-C", str(ROOT), "cat-file", "--batch"], input="".join(":" + path + "\n" for path in paths).encode("utf-8"),
                         capture_output=True, check=True).stdout
    found, at = {}, 0
    for path in paths:
        end = out.index(b"\n", at)
        header, at = out[at:end], end + 1
        if header.endswith(b" missing"):
            found[path] = None
            continue
        size = int(header.rsplit(b" ", 1)[1])
        found[path], at = out[at:at + size], at + size + 1
    return found


def jsonl_problem(path, blob):
    if blob is None:
        return "{}: bound to merge=coord-register but its object is missing".format(path)
    for number, line in enumerate(blob.decode("utf-8").splitlines(), start=1):
        if not line.strip():
            continue
        try:
            json.loads(line)
        except ValueError:
            return "{}: bound to merge=coord-register but line {} is not JSON".format(path, number)
    return None


def problems():
    bound = [(driver, git("ls-files", "--", ":(glob)" + pattern).splitlines()) for pattern, driver in bindings()
             if driver in ("coord-register", "defect-register")]
    content = blobs([path for driver, files in bound if driver == "coord-register" for path in files])
    found = []
    for driver, files in bound:
        for path in files:
            if driver == "coord-register":
                bad = jsonl_problem(path, content[path])
            else:
                bad = None if path.endswith(".md") else "{}: bound to merge=defect-register but is not markdown".format(path)
            if bad:
                found.append(bad)
    return found


def self_test():
    global ROOT
    keep, red = ROOT, []
    with tempfile.TemporaryDirectory() as scratch:
        ROOT = Path(scratch)
        git("init", "-q")
        (ROOT / ".gitattributes").write_text("*.jsonl merge=coord-register\n*.txt merge=defect-register\n", encoding="utf-8", newline="\n")
        files = {"good.jsonl": "{}\n\n[1]\n", "empty.jsonl": "", "bad log.jsonl": "{}\nno\n", "gone.jsonl": "[2]\n", "z.jsonl": "{}\n", "r.txt": "x\n"}
        for name, text in files.items():
            (ROOT / name).write_text(text, encoding="utf-8", newline="\n")
        git("add", "-A")
        blob = git("rev-parse", ":gone.jsonl").strip()
        stored = ROOT / ".git/objects" / blob[:2] / blob[2:]
        stored.chmod(0o644)
        stored.unlink()
        try:
            found = problems()
        except subprocess.CalledProcessError as error:
            found = ["the check died: " + str(error)]
        ROOT = keep
    wanted = ["bad log.jsonl: bound to merge=coord-register but line 2 is not JSON",
              "gone.jsonl: bound to merge=coord-register but its object is missing",
              "r.txt: bound to merge=defect-register but is not markdown"]
    for case, ok in (("a line that is not JSON", wanted[0] in found), ("a missing object", wanted[1] in found), ("a file that is not markdown", wanted[2] in found),
                     ("an empty file and a good one pass, and nothing else is found", sorted(found) == sorted(wanted))):
        if not ok:
            red.append(case)
    for case in red:
        print("merge-bindings self-test: {}: got {}".format(case, found))
    print("merge-bindings self-test: 4 rows, {} red".format(len(red)))
    return 1 if red else 0


def main():
    if sys.argv[1:] == ["--self-test"]:
        return self_test()
    found = problems()
    if found:
        print("MERGE-BINDING: " + "; ".join(found), file=sys.stderr)
        return 1
    print("merge bindings ok: every coord-register path parses as JSONL, every defect-register path is markdown", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
