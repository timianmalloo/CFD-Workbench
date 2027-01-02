"""A fault in what each row of docs/coordination/join-hosted.json checks (Ruling 480 D1, condition 2): is the row red on it?

  plants.py              plants each fault alone, runs the row's command, puts the file back. Exit 0 when each row was red by the
                         words that belong to its fault, and when the last plant did what its line says.
  plants.py <n>...       these alone
  plants.py named        runs each row while every program that the row does not name in `programs` only says so and fails: exit 0 when
                         each row is green, so no row starts a program that it does not name

It works on HEAD, in a worktree of its own in the folder for temporary files, and takes that away. Open changes are not seen and not touched.
The last plant is a join tool that is broken on Windows alone: its row is green on Linux, and red on Windows.
"""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

HOME = Path(__file__).resolve().parents[3]
TREE = Path()   # a worktree of its own, made for one run; nothing is ever written or put back in an author's checkout
JOIN_TOOL = "docs/ai-forward-pack/scripts/conductor-join.py"
# word of the row's command, file, old text ("" = added at the end), new text, words of the red
PLANTS = [
    ("check-docs.py", "docs/backlog/forensic-review-rev5.md", "", "| FR-9999 | done today | P1 | planted | x |\n", "BACKLOG-KIND-STATUS FAIL"),
    ("run-verify-gates.py", "docs/backlog/forensic-review-rev5.md", "", "<" * 7 + " ours\na\n" + "=" * 7 + "\nb\n" + ">" * 7 + " theirs\n", "FAIL   verify-no-conflict-markers.py"),
    ("readiness-ring.sh", "tools/readiness-ring.sh", 'else echo "READINESS-NEW-FAIL $line"; bad=1', 'else echo "READINESS-NEW-FAIL $line"', "SELFTEST FAIL"),
    ("conductor-join.py", JOIN_TOOL, "        if completed.returncode not in allow:\n            self.log(\"\\nconductor-join: step {0} ({1}) exited {2} - the join stops here.", "        if False:\n            self.log(\"\\nconductor-join: step {0} ({1}) exited {2} - the join stops here.", "a nonzero command was allowed through the join runner"),
    ("join-ring.sh", "tools/join-ring.sh", 'does not stand for this merge"; return 1; fi', 'does not stand for this merge"; fi', "SELFTEST FAIL a refused hosted run is a red, and nothing runs"),
    ("laptop-checks.sh", "tools/laptop-checks.sh", 'else echo "LAPTOP-FAIL $name did not pass"; bad=1; fi', 'else echo "LAPTOP-FAIL $name did not pass"; fi', "SELFTEST FAIL a check that does not run is a red"),
    ("desktop-daily.sh", "tools/desktop-daily.sh", '  daily_quiet "$primary" || return 1\n', "", "SELFTEST FAIL a loaded laptop: no build, no run, no record"),
    ("join_repeat.py", "tools/join_repeat.py", '        if self.attempts and self.attempts[-1]["contract"] != contract:', "        if False:", "contract"),
    ("xaml-token-lint.py", "src/CfdWorkbench.Desktop/ActivityRail.axaml", "", '<!-- planted --><Border Background="#123456" />\n', "ActivityRail.axaml"),
    ("check-event-subscribers.py", "src/CfdWorkbench.Core/PlantedEvent.cs", "", "internal sealed class PlantedEvent { internal event System.Action? NobodyListens; }\n", "TEST-UNWIRED-EVENT  NobodyListens"),
    ("conductor-join.py", JOIN_TOOL, "        self.last = completed\n", '        if os.name == "nt" and command[-1].endswith(".sh"):\n            completed.returncode = 0\n        self.last = completed\n', "a Windows shell script's nonzero exit was allowed"),
]


def apply(plant):
    _, name, old, new, _ = plant
    path = TREE / name
    text = path.read_text(encoding="utf-8") if path.is_file() else ""
    assert not old or text.count(old) == 1, f"{name} holds the place of the fault {text.count(old)} times"
    path.write_text(text.replace(old, new) if old else text + new, encoding="utf-8", newline="\n")


def git(*words):
    return subprocess.run(["git", "-C", str(TREE), *words], capture_output=True, encoding="utf-8", check=True).stdout


def named(rows):
    sys.path.insert(0, str(TREE / "tools"))
    import join_hosted
    files, wrong = git("ls-files", "-z", "--", "*.py", "*.sh", "tools/hooks").split(chr(0))[:-1], 0
    for row in rows:
        mine, began = set(join_hosted.programs_in(row, files)), time.monotonic()
        for name in files:
            if name not in mine and not name.startswith("docs/proof/"):
                said = f"a program that is not named was started: {name}"
                shell = name.endswith(".sh") or "python" not in (TREE / name).read_text(encoding="utf-8").partition(chr(10))[0] and not name.endswith(".py")
                (TREE / name).write_text(f"#!/usr/bin/env bash{chr(10)}echo {said!r}; exit 99{chr(10)}" if shell else f"#!/usr/bin/env python3{chr(10)}raise SystemExit({said!r}){chr(10)}", encoding="utf-8", newline=chr(10))
        command = [sys.executable if part == "python3" else part for part in row["command"]]
        try:
            done = subprocess.run(["bash", *command] if command[0].endswith(".sh") else command, cwd=TREE, stdin=subprocess.DEVNULL, capture_output=True, encoding="utf-8", errors="replace", check=False)
        finally:
            git("checkout", "-q", "--", ".")
        text = (done.stdout + done.stderr).splitlines()
        lines = [line for line in text if "not named" in line] or [line for line in text if "FAIL" in line or "Error" in line] or text[-1:]
        wrong += done.returncode != 0
        print(f"{'GREEN' if done.returncode == 0 else 'RED  '} exit {done.returncode} {time.monotonic() - began:4.0f} s | {len(mine)} programs named | {' '.join(row['command'])[:70]} | {lines[0].strip()[:400]}", flush=True)
    print(f"NAMED {len(rows)} rows, {wrong} red")
    return 1 if wrong else 0


def main(words):
    global TREE
    with tempfile.TemporaryDirectory(prefix="plants-", ignore_cleanup_errors=True) as folder:
        TREE = Path(folder) / "tree"
        subprocess.run(["git", "-C", str(HOME), "worktree", "add", "-q", "--detach", str(TREE), "HEAD"], check=True)
        try:
            return prove(words)
        finally:
            subprocess.run(["git", "-C", str(HOME), "worktree", "remove", "--force", str(TREE)], check=True)


def prove(words):
    rows, wrong = json.loads((TREE / "docs/coordination/join-hosted.json").read_text(encoding="utf-8"))["rows"], 0
    if words == ["named"]:
        return named(rows)
    chosen = [int(word) for word in words] or range(1, len(PLANTS) + 1)
    for number in chosen:
        plant = PLANTS[number - 1]
        word, name, _, _, said = plant
        mine = [row["command"] for row in rows if any(part.endswith("/" + word) for part in row["command"])]
        assert len(mine) == 1, (word, mine)
        command = [sys.executable if part == "python3" else part for part in mine[0]]
        command = ["bash", *command] if command[0].endswith(".sh") else command
        began = time.monotonic()
        apply(plant)
        try:
            done = subprocess.run(command, cwd=TREE, stdin=subprocess.DEVNULL, capture_output=True, encoding="utf-8", errors="replace", check=False)
        finally:
            git("checkout", "-q", "--", ".")
            git("clean", "-fdq", "--", "src", "docs/notes")
        lines = [line for line in (done.stdout + done.stderr).splitlines() if said in line]
        red = done.returncode != 0 and bool(lines)
        wanted = number < len(PLANTS) or os.name == "nt"
        wrong += red != wanted if red or done.returncode == 0 else 1
        print(f"{'RED  ' if red else 'GREEN' if done.returncode == 0 else 'OTHER'} {number:2} exit {done.returncode} {time.monotonic() - began:4.0f} s | {word} | {name} | {(lines or (done.stdout + done.stderr).splitlines()[-1:] or [''])[0].strip()[:230]}", flush=True)
    print(f"PLANTS {len(chosen)}, {wrong} not as expected, on {sys.platform}")
    return 1 if wrong else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main(sys.argv[1:]))
