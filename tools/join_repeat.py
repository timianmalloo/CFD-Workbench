#!/usr/bin/env python3
"""One repeat of the ring that failed in a join (Ruling 442 D1). conductor-join.py loads this file; `join_repeat.py --self-test` proves it.

The join appends to .tmp-readiness/join-steps.jsonl: each start with the commit, its tree and the hash of the join contract, and each
check step with its exit status. Nothing in it is ever replaced, so every attempt of a join reaches its audit entry. After a red the
join may go on with
  conductor-join.py ... --continue --repeat-failed [--flake "<check>|<branch that holds the mend>|<cause>"]...
when all of this holds, else it refuses with the reason:
- the join holds the machine (JOIN-HOLD), the tree of HEAD is the one of the last attempt, by its id, and that attempt ended at a ring;
- the contract is the same file with the same content, and it has checks (this holds for each --continue);
- no ring was repeated before on this tree in this join;
- each red of that ring is explained: a check of tests/laptop-checks.txt (timed, drag, readiness) that failed by its budget, or a check
  that a --flake names, whose branch exists, is not merged, and changes a file that holds the check. A crash, a timeout, a build error, a
  failed xunit or Python test, a suite that ended red without a named check, and a line that cannot be read explain nothing.
The failed ring then runs whole, and its self-test with it. The other shell steps that were green on this tree are not run again; every
other check is. The audit entry gets each attempt with each exit status, the reds with their figures, and the cause of a flake.
Any other way out is the whole join again (--continue alone) or the merge backed out.

  join_repeat.py pushable    prints the one commit that a finished join may push, when only session logs were committed after it:
                             C=$(py -3.15 tools/join_repeat.py pushable) && git push origin "$C:refs/heads/main"

Limit (the Coordinator's ruling of 2026-12-31): this guards against mistakes, not against an operator who forges the record. Each line
carries the hash of the line before it, so a line that was changed, or taken out of the middle, shows, and nothing is repeated on such a
record. A last line that was changed, and a record that is cut at its end, restored from a copy or written anew, do not show.
"""
import hashlib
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
        named, suites = 0, {}   # named checks that failed since the last suite, and in each suite
        for line in log.read_text(encoding="utf-8", errors="replace").splitlines():
            if line.startswith("SPAWN-START "):
                named = 0
            elif ended := re.match(r"SUITE (--\S+(?: --part=\d+/\d+)?) exit ", line):
                suites[ended[1]], named = named, 0
            if not line.startswith("FAIL "):
                continue
            name, _, detail = line[5:].partition(" ")
            tokens.setdefault(log.name, set()).add(name)
            ended = re.fullmatch(r"FAIL (--\S+(?: --part=\d+/\d+)?) exited 1", line)
            if ended and suites.get(ended[1]):
                continue   # the suite of a failed check ends so; a crash has another number
            if not re.fullmatch(r"[A-Za-z]\w+:?", name) or name in ("TIMEOUT", "SELECTOR", "PARTITION", "SCALE_CONTEXT"):
                odd.append(line[:160])
            else:
                named += 1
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


def strangers(root, base, head="HEAD", own=()):
    """The commits from base to head that change more than session logs and `own`. Such a commit was not checked by the join."""
    if git(root, "merge-base", "--is-ancestor", base, head)[0]:
        return [f"{head} does not hold {base[:9]}"]
    found = []
    for commit in git(root, "rev-list", f"{base}..{head}")[1].split():
        paths = [path for path in git(root, "diff", "--name-only", "--no-renames", f"{commit}^1", commit)[1].splitlines() if not path.startswith(".agents/log/") and path not in own]
        if paths:
            found.append(f"{commit[:9]} changes {', '.join(paths[:3])}")
    return found


def held(root):
    """The join's hold is a file of the primary checkout (tools/join-ring.sh)."""
    code, common = git(root, "rev-parse", "--path-format=absolute", "--git-common-dir")
    return code == 0 and (Path(common).parent / ".tmp-cfd/JOIN-HOLD").is_file()


class Steps:
    """The record of the check steps of one join. A line of it is exactly one event: a start, a step, or the end of the join."""

    def __init__(self, root, how="join", flakes=(), contract=None, checks=()):
        self.root, self.path = Path(root), Path(root) / ".tmp-readiness/join-steps.jsonl"
        self.commit, self.tree = git(root, "rev-parse", "HEAD")[1], git(root, "rev-parse", "HEAD^{tree}")[1]
        self.repeat, self.skipped, self.broken = None, set(), None
        self.attempts = self.read()
        if not checks:
            raise Refused("the contract of the join has no checks")
        if how == "join":
            self.attempts = []
        contract = [str(Path(contract).resolve()), hashlib.sha256(Path(contract).read_bytes()).hexdigest()] if contract else None
        if self.attempts and self.attempts[-1]["contract"] != contract:
            raise Refused(f"the contract is not the one of the last attempt: {contract}, and it was {self.attempts[-1]['contract']}")
        start = {"event": "start", "how": how, "commit": self.commit, "tree": self.tree, "contract": contract}
        if how == "repeat":
            last, start["reds"] = self.allowed(flakes)
            self.repeat = start["repeat"] = last["failed"]
            self.skipped = {command for command, code in last["steps"] if code == 0 and command.split(" ")[0].endswith(".sh")}
            self.skipped -= {self.repeat, self.repeat + " --self-test"}
            start["skipped"] = sorted(self.skipped)
        elif flakes:
            raise Refused("--flake belongs to --repeat-failed")
        self.append(start)
        self.attempts.append(start | {"steps": [], "failed": None, "odd": [], "reds": start.get("reds", {})})

    def read(self):
        """The attempts of the join that is not at its end, oldest first."""
        attempts, before, lines = [], "", self.path.read_text(encoding="utf-8").splitlines() if self.path.is_file() else []
        for number, line in enumerate(lines, 1):
            try:
                event = json.loads(line)
                if event["before"] != before:
                    raise ValueError
                before = hashlib.sha256(line.encode()).hexdigest()
                if event["event"] == "start":
                    attempts = ([] if event["how"] == "join" else attempts) + [event | {"steps": [], "failed": None, "odd": [], "reds": event.get("reds", {})}]
                elif event["event"] == "step":
                    attempts[-1]["steps"].append((event["command"], event["exit"]))
                    if event["exit"]:
                        attempts[-1].update(failed=event["command"], odd=event["odd"], reds=attempts[-1]["reds"] | event["reds"])
                else:
                    attempts = []
            except (ValueError, KeyError, IndexError, TypeError):
                self.broken = self.broken or f"line {number} of {self.path.name} does not follow from the line before it"
                before = hashlib.sha256(line.encode()).hexdigest()
        return attempts

    def append(self, event):
        self.path.parent.mkdir(exist_ok=True)
        lines = self.path.read_text(encoding="utf-8").splitlines() if self.path.is_file() else []
        before = hashlib.sha256(lines[-1].encode()).hexdigest() if lines else ""
        with self.path.open("a", encoding="utf-8", newline="\n") as record:
            record.write(json.dumps(event | {"before": before}) + "\n")

    def allowed(self, flakes):
        """(the last attempt, its reds with the cause of each flake), or Refused."""
        if self.broken:
            raise Refused(self.broken)
        if not self.attempts:
            raise Refused("no record of a run of this join")
        if not held(self.root):
            raise Refused("no JOIN-HOLD: this record is not of a join that goes on")
        last = self.attempts[-1]
        if last["tree"] != self.tree:
            raise Refused(f"the last attempt was on tree {last['tree'][:12]}, and HEAD has {self.tree[:12]}")
        for one in self.attempts:
            if one.get("repeat") and one["tree"] == self.tree:
                raise Refused(f"{one['repeat']} had its one repeat on this tree")
        if not last["failed"]:
            raise Refused("the last attempt has no failed step")
        if last["failed"] not in RINGS:
            raise Refused(f"the failed step is {last['failed']}, no ring of checks")
        if last["odd"] or not last["reds"]:
            raise Refused("the red is not explained by a check: " + "; ".join(last["odd"] or ["no FAIL line was read"]))
        named, known, explained = dict(flake(self.root, text) for text in flakes), listed(self.root), {}
        for name, line in last["reds"].items():
            if name in named:
                line = f"{line} ({named[name]})"
            elif name not in known:
                raise Refused(f"{name} is no check of the wall-clock list, and no --flake names it")
            elif not BY_BUDGET.search(line.partition(" ")[2]):
                raise Refused(f"{name} is on the wall-clock list, but its budget is not what failed: {line}")
            explained[name] = line
        unused = sorted(set(named) - set(explained))
        if unused:
            raise Refused(f"--flake names {', '.join(unused)}, which did not fail")
        return last, explained

    def green_before(self, command):
        return " ".join(command) in self.skipped

    def note(self, command, code, output, began):
        command, (found, odd) = " ".join(command), reds(self.root, " ".join(command), output, began) if code else ({}, [])
        self.append({"event": "step", "command": command, "exit": code, "reds": found, "odd": odd})
        now = self.attempts[-1]
        now["steps"].append((command, code))
        if code:
            now.update(failed=command, odd=odd, reds=now["reds"] | found)

    def joined(self, commit):
        """The end of the join: `commit` is what it made last. The next --continue begins a history of its own."""
        self.append({"event": "joined", "commit": commit})

    def summary(self):
        """For the audit entry: every attempt of this join. Empty when the first one was green."""
        if len(self.attempts) == 1 and not self.broken:
            return ""
        told = []
        for number, one in enumerate(self.attempts, 1):
            how = {"join": "the join", "continue": "--continue", "repeat": f"ONE REPEAT (Ruling 442 D1) of {one.get('repeat')}"}[one["how"]]
            exits = ", ".join(f"{command} {code}" for command, code in one["steps"])
            told.append(f"{number}: {how}, commit {one['commit'][:9]}, tree {one['tree']}, {'stopped at ' + one['failed'] if one['failed'] else 'green'}; exit of each step: {exits or 'none ran'}"
                        + (f"; green before and not run again: {', '.join(one['skipped'])}" if one.get("skipped") else "")
                        + (f"; reds: {'; '.join([*one['reds'].values(), *one['odd']])}" if one["reds"] or one["odd"] else ""))
        return f" ATTEMPTS {len(told)}: " + " | ".join(told) + "." + (f" THE RECORD IS BROKEN: {self.broken}." if self.broken else "")


def pushable(root):
    path = Path(root) / ".tmp-readiness/join-steps.jsonl"
    try:
        last = json.loads(path.read_text(encoding="utf-8").splitlines()[-1])
        if last["event"] != "joined":
            raise Refused("the last join did not come to its end")
    except (OSError, ValueError, IndexError, KeyError):
        raise Refused("no record of a join") from None
    unchecked = strangers(root, last["commit"])
    if unchecked:
        raise Refused("commits after the join that it did not check: " + "; ".join(unchecked))
    return git(root, "rev-parse", "HEAD")[1]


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
        suite = "SUITE --a exit 1\nFAIL --a exited 1\n"
        budget, summary = "FAIL Slow BudgetException: 2 of 3 samples\n" + suite, "== CfdWorkbench.Desktop.Tests: 9 passed, 1 skipped, 3 failed, exit 2\nFAILED: CfdWorkbench.Desktop.Tests (exit 2)\n"

        contract = root / ".tmp-contract.json"
        contract.write_text('{"checks": [["x"]]}', encoding="utf-8", newline="\n")
        write(".tmp-cfd/JOIN-HOLD", "me\n")
        record = root / ".tmp-readiness/join-steps.jsonl"

        def begin(how="join", flakes=(), contract=contract, checks=("x",)):
            return Steps(root, how, flakes, contract, checks)

        def fail(log=budget, output=summary, command=ring, where=".tmp-tests/Desktop-harness.log", how="join"):
            for old in [*(root / ".tmp-tests").glob("*"), *(root / ".tmp-readiness").glob("*.log")]:
                old.unlink()
            write(where, log)
            steps = begin(how)
            for one, code in green:
                steps.note(one, code, "", began)
            steps.note(command, 1, output, began)

        def ask(*flakes, how="repeat", **other):
            try:
                return begin(how, flakes, **other)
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
        told = steps.summary()
        row("the audit entry has both attempts", told, f" ATTEMPTS 2: 1: the join, commit {steps.commit[:9]}, tree {steps.tree}, stopped at tools/join-ring.sh; exit of each step: git fetch 0,")
        row("the repeat, its reds and what was not run again", "| 2: ONE REPEAT (Ruling 442 D1) of tools/join-ring.sh" in told and "tools/join-ring.sh 0; green before and not run again: tools/desktop-daily.sh --self-test; reds: Slow BudgetException" in told, "True")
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
        fail("FAIL Slow InvalidOperationException: the wing is gone\n" + suite)
        row("a listed check that failed by its logic", ask(), "NO Slow is on the wall-clock list, but its budget is not what failed")
        fail("FAIL Gpu Exception: x\n" + suite)
        row("a check of the GPU", ask(), "NO Gpu is no check of the wall-clock list")
        reader = "FAIL Reader Exception: zero polls\n" + suite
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
        fail(reader + "SUITE --b exit 1\nFAIL --b exited 1\n")
        row("a flake beside a suite that ended red without a check", ask("Reader|mend|x"), "NO the red is not explained by a check: FAIL --b exited 1")
        fail(reader + "SPAWN-START --b\nSUITE --b exit 1\nFAIL --b exited 1\n")
        row("and with that suite behind the parent's own checks", ask("Reader|mend|x"), "NO the red is not explained by a check: FAIL --b exited 1")

        # Join 41: three attempts, and the first two were red. The way was --continue alone.
        fail(command=["python3", "tools/check-docs.py"])
        fail(how="continue", command=self_ring)
        steps = begin("continue")
        steps.note(ring, 0, "", began)
        told = steps.summary()
        row("three attempts, two of them red, all told", told.startswith(" ATTEMPTS 3: 1: the join") and "stopped at python3 tools/check-docs.py" in told
            and "| 2: --continue" in told and "stopped at tools/join-ring.sh --self-test" in told and "| 3: --continue" in told, "True")
        steps.joined(steps.commit)
        begin()
        row("the next join tells nothing of them", begin("join").summary() == "", "True")
        fail()
        fail(how="continue")
        row("a red after the whole ring ran again may be repeated", getattr(ask(), "repeat", "refused"), "tools/join-ring.sh")
        fail(how="continue")
        row("but not twice on one tree in one join", ask(), "NO tools/join-ring.sh had its one repeat")

        other = root / ".tmp-other.json"
        other.write_text('{"checks": [["y"]]}', encoding="utf-8", newline="\n")
        for how in ("repeat", "continue"):
            fail()
            row(f"{how} with another contract", ask(how=how, contract=other), "NO the contract is not the one of the last attempt")
            row(f"{how} with a contract without checks", ask(how=how, checks=()), "NO the contract of the join has no checks")
            contract.write_text('{"checks": []}', encoding="utf-8", newline="\n")
            row(f"{how} with the contract changed in place", ask(how=how), "NO the contract is not the one of the last attempt")
            contract.write_text('{"checks": [["x"]]}', encoding="utf-8", newline="\n")
        row("a join with a contract without checks", ask(how="join", checks=()), "NO the contract of the join has no checks")

        fail()
        lines = record.read_text(encoding="utf-8").splitlines()
        record.write_text("\n".join([*lines[:-1], lines[-1].replace('"exit": 1', '"exit": 0'), json.dumps({"event": "step", "command": "x", "exit": 0, "before": hashlib.sha256(lines[-1].encode()).hexdigest()})]) + "\n", encoding="utf-8", newline="\n")
        row("a line that was changed", ask(), "NO line ")
        row("and the next audit entry says it", "THE RECORD IS BROKEN" in begin("continue").summary(), "True")
        record.unlink()
        fail()
        (root / ".tmp-cfd/JOIN-HOLD").unlink()
        row("a record without the hold", ask(), "NO no JOIN-HOLD")
        write(".tmp-cfd/JOIN-HOLD", "me\n")

        def may_push():
            try:
                return pushable(root)
            except Refused as reason:
                return "NO " + str(reason)

        row("a join that is not at its end", may_push(), "NO the last join did not come to its end")
        steps = begin("continue")
        steps.joined(steps.commit)
        row("the commit that a join may push", may_push(), steps.commit)
        write(".agents/log/a.jsonl", "x\n")
        commit("logs")
        row("with session logs after it", may_push(), git(root, "rev-parse", "HEAD")[1])
        fail()
        write("tests/B.cs", "y\n")
        commit("moved")
        row("another tree", ask(), "NO the last attempt was on tree")
        begin("continue").joined(steps.commit)
        row("a source change after the join", may_push(), "NO commits after the join that it did not check: ")
        begin("continue").joined(git(root, "rev-parse", "HEAD")[1])
        git(root, "checkout", "-q", "other")
        row("another history", may_push(), "NO commits after the join that it did not check: HEAD does not hold")
        git(root, "checkout", "-q", "main")
        record.unlink()
        row("no record", ask(), "NO no record")
    bad = [(label, got, wanted) for label, got, wanted, right in rows if not right]
    for label, got, wanted in bad:
        print(f"join-repeat self-test: {label}: wanted {wanted!r}, got {got!r}")
    print(f"join-repeat self-test: {len(rows)} rows, {len(bad)} red")
    return 1 if bad or len(rows) != 51 else 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    if sys.argv[1:] == ["pushable"]:
        try:
            print(pushable(Path(__file__).resolve().parents[1]))
            sys.exit(0)
        except Refused as reason:
            print(f"NOT-PUSHABLE {reason}", file=sys.stderr)
            sys.exit(1)
    if sys.argv[1:] != ["--self-test"]:
        print(__doc__)
        sys.exit(2)
    sys.exit(self_test())
