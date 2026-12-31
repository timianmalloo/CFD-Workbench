#!/usr/bin/env python3
"""One repeat of the ring that failed in a join (Ruling 442 D1). conductor-join.py loads this file; `join_repeat.py --self-test` proves it.

The join writes each check step with its exit status and the tree of HEAD to .tmp-readiness/join-steps.json. After a red it may go on with
  conductor-join.py ... --continue --repeat-failed [--flake "<check>|<branch that holds the mend>|<cause>"]...
when all of this holds, else it refuses with the reason:
- the tree of HEAD is the one of the recorded run, by its id, and that run ended at one failed step, a ring;
- that ring was not repeated before on this tree;
- each red of that ring is explained: a check of tests/laptop-checks.txt (timed, drag, readiness) that failed by its budget, or a check
  that a --flake names, whose branch exists, is not merged, and changes a file that holds the check. A crash, a timeout, a build error, a
  failed xunit or Python test and a line that cannot be read explain nothing.
The failed ring then runs whole, and its self-test with it. The other shell steps that were green on this tree are not run again; every
other check is. The audit entry gets each exit status, both of the repeated ring, its reds with their figures, and the cause of a flake.
Any other way out is the whole join again (--continue alone, which starts a new record) or the merge backed out. The hold of the join is
not touched here: it stays until the push.
"""
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

RINGS = ("tools/join-ring.sh", "tools/readiness-ring.sh")
BY_BUDGET = re.compile(r"^(?:BudgetException|FreeDragOverCeilingException): |Ruling 291 ceilings")


class Refused(Exception):
    pass


def git(root, *words):
    done = subprocess.run(["git", "-C", str(root), *words], capture_output=True, encoding="utf-8", errors="replace", check=False)
    return done.returncode, done.stdout.strip()


def reds(root, command, output, began):
    """({check: its FAIL line}, [what the lines do not explain]) of a failed ring."""
    if command not in RINGS:
        return {}, [f"{command} is no ring of checks"]
    logs = sorted((root / ".tmp-tests").glob("*-harness.log")) if command == RINGS[0] else []
    logs += sorted((root / ".tmp-readiness").glob("laptop-*.log" if command == RINGS[0] else "readiness*.log"))
    found, odd, tokens = {}, [], {}
    for log in logs:
        if log.stat().st_mtime < began - 2:
            continue   # of an earlier run
        for line in log.read_text(encoding="utf-8", errors="replace").splitlines():
            if not line.startswith("FAIL "):
                continue
            name, _, detail = line[5:].partition(" ")
            tokens.setdefault(log.name, set()).add(name)
            if re.fullmatch(r"FAIL --\S+(?: --part=\d+/\d+)? exited 1", line):
                continue   # the suite of a failed check ends so; a crash has another number
            if not re.fullmatch(r"[A-Za-z]\w+:?", name) or name in ("TIMEOUT", "SELECTOR", "PARTITION", "SCALE_CONTEXT"):
                odd.append(line[:160])
            else:
                found[name.rstrip(":")] = f"{name.rstrip(':')} {detail}"[:300]
    for line in output.splitlines():
        failed = re.match(r"== CfdWorkbench\.(\w+)\.Tests: \d+ passed, \d+ skipped, (\d+) failed", line)
        if failed and int(failed[2]):
            # Each name of the harness is one test, and its exit status is one more. What is over that is a plain xunit test.
            wanted = len(tokens.get(f"{failed[1]}-harness.log", ())) + 1
            if int(failed[2]) != wanted or wanted == 1:
                odd.append(f"{failed[1]} has {failed[2]} failed tests, and its harness explains {wanted}")
        elif re.match(r"FAILED: (?!CfdWorkbench\.\w+\.Tests \(exit 2\)$)|TESTS-RED build|READINESS-FAIL |RING-REFUSED|RUN-REFUSED|RING-RED (?!a check of the laptop$)", line):
            odd.append(line[:160])
        elif line.startswith("LAPTOP-FAIL ") and not re.fullmatch(r"LAPTOP-FAIL \w+ \S+ exited 1", line):
            left_out = re.fullmatch(r"LAPTOP-FAIL (\w+) did not pass", line)
            if not left_out or left_out[1] not in found:
                odd.append(line[:160])
    return found, odd


def listed(root):
    rows = [[field.strip() for field in line.split("|")] for line in (root / "tests/laptop-checks.txt").read_text(encoding="utf-8").splitlines()
            if line.strip() and not line.startswith("#")]
    return {name for _, _, name, kind in rows if kind in ("timed", "drag", "readiness")}


def flake(root, text):
    """(check, "branch hash: cause") of one --flake, or Refused."""
    fields = [field.strip() for field in text.split("|")]
    if len(fields) != 3 or not all(fields):
        raise Refused(f"--flake {text!r} is not `check|branch|cause`")
    name, branch, cause = fields
    code, head = git(root, "rev-parse", "--verify", "-q", branch + "^{commit}")
    if code:
        raise Refused(f"the branch {branch} of the mend of {name} does not exist")
    if git(root, "merge-base", "--is-ancestor", head, "HEAD")[0] == 0:
        raise Refused(f"the branch {branch} is in this tree already, so it did not mend {name}")
    changed = git(root, "diff", "--name-only", f"HEAD...{head}")[1].splitlines()
    if not changed or git(root, "grep", "-qwF", name, head, "--", *changed)[0]:
        raise Refused(f"the branch {branch} changes no file that holds {name}")
    return name, f"flake, mend on {branch} {head[:9]}: {cause}"


class Steps:
    """The record of the check steps of one join."""

    def __init__(self, root, repeat=False, flakes=()):
        self.root, self.path = Path(root), Path(root) / ".tmp-readiness/join-steps.json"
        self.tree = git(root, "rev-parse", "HEAD^{tree}")[1]
        self.repeat, self.skipped = None, set()
        self.data = {"tree": self.tree, "exits": {}, "failed": None, "repeated": None, "reds": {}, "odd": []}
        if repeat:
            self.data = self.allowed(flakes)
            self.repeat = self.data["repeated"] = self.data["failed"]
            self.data["failed"] = None
            self.skipped = {command for command, exits in self.data["exits"].items() if exits[-1] == 0 and command.split(" ")[0].endswith(".sh")}
            self.skipped.discard(self.repeat + " --self-test")
        elif flakes:
            raise Refused("--flake belongs to --repeat-failed")
        self.save()

    def save(self):
        self.path.parent.mkdir(exist_ok=True)
        self.path.write_text(json.dumps(self.data, indent=1), encoding="utf-8", newline="\n")

    def allowed(self, flakes):
        try:
            data = json.loads(self.path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            raise Refused("no record of a run of this join") from None
        if data["tree"] != self.tree:
            raise Refused(f"the record is of tree {data['tree'][:12]}, and HEAD has {self.tree[:12]}")
        if data["repeated"]:
            raise Refused(f"{data['repeated']} had its one repeat on this tree")
        if not data["failed"]:
            raise Refused("the recorded run has no failed step")
        if data["failed"] not in RINGS:
            raise Refused(f"the failed step is {data['failed']}, no ring of checks")
        if data["odd"] or not data["reds"]:
            raise Refused("the red is not explained by a check: " + "; ".join(data["odd"] or ["no FAIL line was read"]))
        named, known = dict(flake(self.root, text) for text in flakes), listed(self.root)
        for name, line in data["reds"].items():
            if name in named:
                data["reds"][name] = f"{line} ({named[name]})"
            elif name not in known:
                raise Refused(f"{name} is no check of the wall-clock list, and no --flake names it")
            elif not BY_BUDGET.search(line.partition(" ")[2]):
                raise Refused(f"{name} is on the wall-clock list, but its budget is not what failed: {line}")
        unused = sorted(set(named) - set(data["reds"]))
        if unused:
            raise Refused(f"--flake names {', '.join(unused)}, which did not fail")
        return data

    def green_before(self, command):
        return " ".join(command) in self.skipped

    def note(self, command, code, output, began):
        command = " ".join(command)
        self.data["exits"].setdefault(command, []).append(code)
        if code:
            self.data["failed"] = command
            if not self.repeat:
                self.data["reds"], self.data["odd"] = reds(self.root, command, output, began)
        self.save()

    def summary(self):
        """For the audit entry; empty when nothing was repeated."""
        if not self.repeat:
            return ""
        exits = ", ".join(f"{command} {' then '.join(map(str, codes))}{' (not run again)' if command in self.skipped else ''}" for command, codes in self.data["exits"].items())
        return (f" ONE REPEAT (Ruling 442 D1) of {self.repeat} on the unchanged tree {self.tree}. Its reds: {'; '.join(self.data['reds'].values())}."
                f" Exit status of each step: {exits}.")


def self_test():
    began = time.time()
    rows = []
    with tempfile.TemporaryDirectory() as scratch:
        root = Path(scratch)

        def write(name, text):
            (root / name).parent.mkdir(parents=True, exist_ok=True)
            (root / name).write_text(text, encoding="utf-8", newline="\n")

        def commit(text):
            git(root, "add", "-A")
            git(root, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", text)

        git(root, "init", "-q", "-b", "main")
        write(".gitignore", ".tmp-*\n")
        write("tests/laptop-checks.txt", "# x\nDesktop | --a | Slow | timed\nDesktop | --readiness | Frame | readiness\nAnalysis | - | Gpu | gpu\n")
        write("tests/A.cs", 'Check("Reader")\n')
        commit("base")
        git(root, "checkout", "-qb", "mend")
        write("tests/A.cs", 'Check("Reader") mended\n')
        commit("mend")
        git(root, "checkout", "-qb", "other", "main")
        write("tests/B.cs", "x\n")
        commit("other")
        git(root, "checkout", "-q", "main")
        ring, self_ring = ["tools/join-ring.sh"], ["tools/join-ring.sh", "--self-test"]
        green = [(["git", "fetch"], 0), (["tools/desktop-daily.sh", "--self-test"], 0), (self_ring, 0)]
        budget, summary = "FAIL Slow BudgetException: 2 of 3 samples\nFAIL --a exited 1\n", "== CfdWorkbench.Desktop.Tests: 9 passed, 1 skipped, 3 failed, exit 2\nFAILED: CfdWorkbench.Desktop.Tests (exit 2)\n"

        def fail(log=budget, output=summary, command=ring, where=".tmp-tests/Desktop-harness.log"):
            for old in [*(root / ".tmp-tests").glob("*"), *(root / ".tmp-readiness").glob("*.log")]:
                old.unlink()
            write(where, log)
            steps = Steps(root)
            for one, code in green:
                steps.note(one, code, "", began)
            steps.note(command, 1, output, began)

        def ask(*flakes):
            try:
                return Steps(root, True, flakes)
            except Refused as reason:
                return "NO " + str(reason)

        def row(label, got, wanted):
            rows.append((label, str(got), wanted, str(got).startswith(wanted)))

        fail()
        steps = ask()
        row("a timed check that failed by its budget", getattr(steps, "repeat", steps), "tools/join-ring.sh")
        row("a green shell step is not run again", steps.green_before(["tools/desktop-daily.sh", "--self-test"]), "True")
        row("the self-test of the failed ring is", steps.green_before(self_ring), "False")
        row("and so is what asks the world outside", steps.green_before(["git", "fetch"]), "False")
        steps.note(ring, 0, "", began)
        row("the audit entry has both exits, the tree and the figures", steps.summary(), f" ONE REPEAT (Ruling 442 D1) of tools/join-ring.sh on the unchanged tree {steps.tree}. Its reds: Slow BudgetException: 2 of 3 samples.")
        row("each exit is in it", "tools/join-ring.sh 1 then 0" in steps.summary() and "git fetch 0" in steps.summary(), "True")
        row("a second repeat after a green one", ask(), "NO tools/join-ring.sh had its one repeat")
        fail()
        ask().note(ring, 1, summary, began)
        row("a second repeat after a red one", ask(), "NO tools/join-ring.sh had its one repeat")
        fail()
        ask()
        row("a repeat that was broken off counts", ask(), "NO tools/join-ring.sh had its one repeat")
        fail()
        ask().note(["tools/readiness-ring.sh"], 1, "", began)
        row("another ring after the repeat", ask(), "NO tools/join-ring.sh had its one repeat")
        fail("FAIL Slow InvalidOperationException: the wing is gone\nFAIL --a exited 1\n")
        row("a listed check that failed by its logic", ask(), "NO Slow is on the wall-clock list, but its budget is not what failed")
        fail("FAIL Gpu Exception: x\nFAIL --a exited 1\n")
        row("a check of the GPU", ask(), "NO Gpu is no check of the wall-clock list")
        reader = "FAIL Reader Exception: zero polls\nFAIL --a exited 1\n"
        fail(reader)
        row("a check that nobody named", ask(), "NO Reader is no check of the wall-clock list, and no --flake names it")
        row("a flake whose mend stands on a branch", getattr(ask("Reader|mend|the reader was never scheduled"), "repeat", "refused"), "tools/join-ring.sh")
        for label, text, wanted in (("a flake without a cause", "Reader|mend|", "NO --flake"), ("a flake with no branch", "Reader|gone|x", "NO the branch gone"),
                                    ("a branch that is merged", "Reader|main|x", "NO the branch main is in this tree"), ("a branch that mends something else", "Reader|other|x", "NO the branch other changes no file")):
            fail(reader)
            row(label, ask(text), wanted)
        fail()
        row("a flake that did not fail", ask("Reader|mend|x"), "NO --flake names Reader, which did not fail")
        for label, log, output in (("a crash beside it", budget + "FAIL --b exited -1073740940 (0xC0000374): native crash, not a check verdict\n", summary),
                                   ("a timeout beside it", budget + "FAIL TIMEOUT --b after 120 s\n", summary),
                                   ("a plain xunit test beside it", budget, summary.replace("3 failed", "4 failed")),
                                   ("a Python test beside it", budget, summary + "FAILED: Python unittest\n"),
                                   ("a build that failed", "", "TESTS-RED build failed\n"), ("a red without a line", "PASS A\n", summary)):
            fail(log, output)
            row(label, ask(), "NO the red is not explained by a check")
        fail(command=["python3", "tools/check-docs.py"])
        row("a failed step that is no ring", ask(), "NO the failed step is python3 tools/check-docs.py")
        fail("FAIL Frame BudgetException: 6.47 ms\n", "READINESS-NEW-FAIL FAIL Frame BudgetException: 6.47 ms\n", ["tools/readiness-ring.sh"], ".tmp-readiness/readiness.log")
        row("the camera step of join 39", getattr(ask(), "repeat", "refused"), "tools/readiness-ring.sh")
        fail("FAIL Frame BudgetException: 6.47 ms\n", "READINESS-FAIL timeout after 420 s\n", ["tools/readiness-ring.sh"], ".tmp-readiness/readiness.log")
        row("a readiness ring that hung", ask(), "NO the red is not explained")
        fail()
        write("tests/B.cs", "y\n")
        commit("moved")
        row("another tree", ask(), "NO the record is of tree")
        (root / ".tmp-readiness/join-steps.json").unlink()
        row("no record", ask(), "NO no record")
    bad = [(label, got, wanted) for label, got, wanted, right in rows if not right]
    for label, got, wanted in bad:
        print(f"join-repeat self-test: {label}: wanted {wanted!r}, got {got!r}")
    print(f"join-repeat self-test: {len(rows)} rows, {len(bad)} red")
    return 1 if bad or len(rows) != 30 else 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    if sys.argv[1:] != ["--self-test"]:
        print(__doc__)
        sys.exit(2)
    sys.exit(self_test())
