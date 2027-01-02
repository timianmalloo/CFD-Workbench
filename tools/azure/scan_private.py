r"""Looks for the private values of a run in folders and files, and prints counts alone: no value, and no line that holds one (Ruling 451).

    py -3.15 tools/azure/scan_private.py FOLDER_OR_FILE ...

The four values stand in the environment (NAMES) and are typed into no command. The address is there from the run. The three ids come from these lines, in the Git Bash window that holds the name of the
subscription; that name is compared by the shell itself, and stands on the command line of no program:

    if [ "$(az account show --query name -o tsv | tr -d '\r')" = "$CFDW_AZURE_SUBSCRIPTION" ]; then
      export CFDW_SCAN_SUBSCRIPTION="$(az account show --query id -o tsv | tr -d '\r')"
      export CFDW_SCAN_TENANT="$(az account show --query tenantId -o tsv | tr -d '\r')"
      export CFDW_SCAN_PERSON="$(az ad signed-in-user show --query id -o tsv | tr -d '\r')"
    else echo "NOT SET: another subscription is the chosen one"; fi

Each is looked for in any size of letters, as UTF-8 and as UTF-16, and an id without its lines too.
For a folder that is a git worktree the commits that origin/main does not have are read as well, with their messages and changes.

Exit: 0 nothing was found and all was read. 1 something was found. 2 a value is not set or has another shape, a place is not there, or a file could not be read: then nothing is proved.
"""
from __future__ import annotations

import os
import re
import subprocess
import sys
from pathlib import Path

ID = r"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}"
NAMES = {"CFDW_SCAN_SUBSCRIPTION": ID, "CFDW_SCAN_TENANT": ID, "CFDW_SCAN_PERSON": ID, "CFDW_ALERT_ADDRESS": r"[^@\s]+@[^@\s]+"}
PIECE, LAP = 8 << 20, 1 << 10


def forms(value: str) -> list[bytes]:
    words = {value.lower(), value.lower().replace("-", "")} if re.fullmatch(ID, value) else {value.lower()}
    return [w.encode(code) for w in words for code in ("utf-8", "utf-16-le")]


def holds(path: Path, wanted: dict[str, list[bytes]]) -> set[str]:
    """Which of the values stand in a file. It is read in pieces that lap over, so that none is cut in two."""
    found, before = set(), b""
    with path.open("rb") as file:
        while piece := file.read(PIECE):
            text = (before + piece).lower()
            found |= {name for name, all_forms in wanted.items() if any(f in text for f in all_forms)}
            before = piece[-LAP:]
    return found


def main(places: list[str]) -> int:
    values = {name: os.environ.get(name, "") for name in NAMES}
    wrong = [name for name, shape in NAMES.items() if not re.fullmatch(shape, values[name])]
    if wrong or not places:
        print("NOT LOOKED: " + (", ".join(wrong) + " is not set, or has another shape" if wrong else "no place was named"))
        return 2
    wanted, hits, unread = {name: forms(v) for name, v in values.items()}, 0, 0
    for place in map(Path, places):
        if not place.exists():
            print("NOT THERE: a place that was named")
            unread += 1
            continue
        files, counts = 0, dict.fromkeys(NAMES, 0)
        for path in [place] if place.is_file() else place.rglob("*"):
            try:
                if path.is_symlink() or not path.is_file():
                    continue
                files += 1
                for name in holds(path, wanted) | {n for n, all_forms in wanted.items() if any(f in str(path).lower().encode() for f in all_forms)}:
                    counts[name] += 1
            except OSError:
                unread += 1
        if (place / ".git").exists():
            log = subprocess.run(["git", "log", "-p", "--format=fuller", "origin/main..HEAD"], cwd=place, capture_output=True, check=False)
            unread += log.returncode != 0
            for name, all_forms in wanted.items():
                counts[name] += any(f in log.stdout.lower() for f in all_forms)
        hits += sum(counts.values())
        print(f"{files} files: " + ", ".join(f"{name} in {n}" for name, n in counts.items()))
    print(f"{hits} found, {unread} not read")
    return 1 if hits else 2 if unread else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
