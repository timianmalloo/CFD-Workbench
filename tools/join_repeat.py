#!/usr/bin/env python3
"""One repeat of the ring that failed in a join (Ruling 442 D1). conductor-join.py loads this file; `join_repeat.py --self-test` proves it.

The join appends to .tmp-readiness/join-steps.jsonl: each start with the commit, its tree and the hash of the join contract, and each
check step with its exit status. Nothing in it is ever replaced, so every attempt of a join reaches its audit entry. After a red the
join may go on with
  conductor-join.py ... --continue --repeat-failed
when all of this holds, else it refuses with the reason:
- the join holds the machine (JOIN-HOLD), the tree of HEAD is the one of the last attempt, by its id, and that attempt ended at a ring;
- the contract is the same file with the same content, and it has checks (this holds for each --continue);
- this join had no repeat yet. The repeat is written into the record, under a lock, before a step of it runs;
- each log of the red ring holds the last line of its harness (RESULT, or SPLIT-PARTS for Desktop), and each FAIL line in it is a check
  of tests/laptop-checks.txt (timed, drag, readiness) that failed by its budget. A crash, a timeout, a build error, a failed Python test
  and a line that cannot be read refuse it. So does a red of a whole harness run: no line of its log shows that it ended.
- the ring ended with exit 1, its own "checks are red", and its wrapper printed its last line (LAPTOP-CHECKS, READINESS-RING) with as
  many harness runs in it as it was to start, by its own count and by the list at the merge commit of the join.
The failed ring then runs whole, and its self-test with it. The other shell steps that were green on this tree are not run again; every
other check is. The audit entry gets each attempt with each exit status and the reds with their figures.
Any other red is mended, or the merge is backed out; --continue alone runs the whole join again.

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
HOSTED = "python3 tools/join_hosted.py "   # stands before a command that a hosted run may have shown; the command is the same
# The line that each wrapper prints last, with `modes=K of N`: the harness runs that ended, of those that it was to start.
CLOSING = dict(zip(RINGS, ("LAPTOP-CHECKS", "READINESS-RING")))
BY_BUDGET = re.compile(r"^(?:BudgetException|FreeDragOverCeilingException): |Ruling 291 ceilings")


class Refused(Exception):
    pass


def git(root, *words):
    done = subprocess.run(["git", "-C", str(root), *words], capture_output=True, encoding="utf-8", errors="replace", check=False)
    return done.returncode, done.stdout.strip()


def planned(root, command, merge):
    """How many harness runs the ring was to start, from its list as it is at the merge of the join, or None. The ring's own count is not
    trusted alone: a list that was cut short lowers what ran and what was to run together."""
    if command == RINGS[0]:
        status, text = git(root, "show", f"{merge}:tests/laptop-checks.txt")
        rows = [[field.strip() for field in line.split("|")] for line in text.splitlines() if line.strip() and not line.startswith("#")]
        groups = {(row[0], row[1]) for row in rows if len(row) == 4 and row[3] != "readiness"}
        return None if status or not groups else len(groups)
    status, text = git(root, "show", f"{merge}:{RINGS[1]}")
    beside = re.search(r'^READINESS_BESIDE="((?:\w+:\d+ ?)*)"', text, re.MULTILINE)
    return None if status or not beside else 1 + sum(int(entry.split(":")[1]) for entry in beside[1].split())   # and Desktop


def reds(root, command, code, output, began, merge):
    """({check: its FAIL lines}, [what does not allow a repeat]) of a failed ring. Each log of the run is of one harness run, and it
    ended: its last line of results stands in it. Each FAIL line in it is a wall-clock check that failed by its budget."""
    if command not in RINGS:
        return {}, [f"{command} is no ring of checks"]
    logs = sorted((root / ".tmp-tests").glob("*-harness.log")) if command == RINGS[0] else []
    logs += sorted((root / ".tmp-readiness").glob("laptop-*.log" if command == RINGS[0] else "readiness*.log"))
    known, found, odd, red_logs = listed(root), {}, [], set()
    if code != 1:
        odd.append(f"the ring ended with exit {code}, and its red checks end it with 1")
    closing = [line for line in output.splitlines() if line.startswith(CLOSING[command] + " ")]
    modes = re.search(r"modes=(\d+) of (\d+)$", closing[-1]) if closing else None
    if not modes:
        odd.append(f"no {CLOSING[command]} line with its modes: the wrapper did not come to its end")
    elif modes[1] != modes[2]:
        odd.append(f"{CLOSING[command]} has {modes[1]} of {modes[2]} modes")
    elif int(modes[2]) != (wanted := planned(root, command, merge)):
        odd.append(f"{CLOSING[command]} counts {modes[1]} of {modes[2]}, and the list at the merge {merge[:9]} has {wanted or 'none that can be read'}")
    for log in logs:
        if log.stat().st_mtime < began - 2:
            continue   # of an earlier run
        if log.parent.name == ".tmp-tests":
            odd.append(f"{log.name} is of a whole harness run: no line of it shows that it ended")
            continue
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
        end = "SPLIT-PARTS" if log.name == "readiness.log" or "-Desktop" in log.name else "RESULT"
        if not any(line.startswith(end + " ") for line in lines):
            odd.append(f"{log.name} has no {end} line: its harness did not end")
        for line in lines:
            if line.startswith("FAIL "):
                name, _, detail = line[5:].partition(" ")
                red_logs.add(log.name)
                if name in known and BY_BUDGET.search(detail):
                    found[name] = "; ".join(filter(None, (found.get(name), f"{name} {detail}"[:300])))
                else:
                    odd.append(line[:160])
    for line in output.splitlines():
        if (counted := re.match(r"READINESS-COUNTS .* exit=(\S+)", line)) and counted[1] not in ("0", "1"):
            odd.append(f"a readiness harness exited {counted[1]}")
        elif re.match(r"FAILED: |TESTS-RED|READINESS-FAIL |RING-REFUSED|RUN-REFUSED|RING-RED (?!a check of the laptop$)", line):
            odd.append(line[:160])
        elif line.startswith("LAPTOP-FAIL "):
            left_out = re.fullmatch(r"LAPTOP-FAIL (\w+) did not pass", line)
            mode = re.fullmatch(r"LAPTOP-FAIL (\w+) (\S+) exited 1", line)
            if not (left_out and left_out[1] in found or mode and f"laptop-{mode[1]}{mode[2]}.log" in red_logs):
                odd.append(line[:160])
    return found, odd


def listed(root):
    rows = [[field.strip() for field in line.split("|")] for line in (root / "tests/laptop-checks.txt").read_text(encoding="utf-8").splitlines()
            if line.strip() and not line.startswith("#")]
    return {name for _, _, name, kind in rows if kind in ("timed", "drag", "readiness")}


def strangers(root, base, head):
    """The commits from base to head that change more than session logs. Such a commit was not checked by the join."""
    if git(root, "merge-base", "--is-ancestor", base, head)[0]:
        return [f"{head[:9]} does not hold {base[:9]}"]
    found = []
    for commit in git(root, "rev-list", f"{base}..{head}")[1].split():
        paths = [path for path in git(root, "diff", "--name-only", "--no-renames", f"{commit}^1", commit)[1].splitlines() if not path.startswith(".agents/log/")]
        if paths:
            found.append(f"{commit[:9]} changes {', '.join(paths[:3])}")
    return found


def hold_problem(root, name, merge):
    """Why the hold of the machine (a file of the primary checkout, tools/join-ring.sh) is not the one of this join, or None. Its first
    line names the session and the join; the start of a join adds the merge, so that a hold from before a reboot shows."""
    code, common = git(root, "rev-parse", "--path-format=absolute", "--git-common-dir")
    path = Path(common).parent / ".tmp-cfd/JOIN-HOLD"
    if code or not path.is_file():
        return "no JOIN-HOLD: this record is not of a join that goes on"
    lines = path.read_text(encoding="utf-8", errors="replace").splitlines() or [""]
    if name not in lines[0].split():
        return f"the hold is {lines[0][:80]!r}, and this join is {name}"
    of = [line.removeprefix("merge ") for line in lines[1:] if line.startswith("merge ")]
    if of and of[-1] != merge:
        return f"the hold is of the merge {of[-1][:9]}, and this join is of {merge[:9]}"
    if not of:
        with path.open("a", encoding="utf-8", newline="\n") as hold:
            hold.write(f"merge {merge}\n")
    return None


def unfinished(root, attempts):
    """The last attempt when its join stands in HEAD, not pushed and not at its end; else None. A merge that was backed out is not in HEAD."""
    if not attempts or git(root, "merge-base", "--is-ancestor", attempts[-1]["commit"], "HEAD")[0]:
        return None
    for remote in ("@{upstream}", "refs/remotes/origin/main"):
        if git(root, "rev-parse", "--verify", "-q", remote)[0] == 0:
            return None if git(root, "merge-base", "--is-ancestor", attempts[-1]["commit"], remote)[0] == 0 else attempts[-1]
    return attempts[-1]


def refuse_a_new_join(root):
    """conductor-join.py asks this before it merges anything."""
    steps = Steps.__new__(Steps)
    steps.root, steps.path, steps.broken = Path(root), Path(root) / ".tmp-readiness/join-steps.jsonl", None
    last = unfinished(root, steps.read())
    if last:
        raise Refused(f"the join {last['name']} stands here at {last['commit'][:9]}, not pushed and not at its end ({Steps.state(last)}). Go on with the same command and "
                      "--continue in place of the branch, or back that merge out; a new start would drop its attempts")


class Steps:
    """The record of the check steps of one join. A line of it is exactly one event: a start, a step, or the end of the join."""

    def __init__(self, root, how="join", contract=None, checks=(), name="join"):
        self.root, self.path = Path(root), Path(root) / ".tmp-readiness/join-steps.jsonl"
        self.commit, self.tree = git(root, "rev-parse", "HEAD")[1], git(root, "rev-parse", "HEAD^{tree}")[1]
        self.repeat, self.skipped, self.broken = None, set(), None
        # Two runs of one join would both read the record before either wrote: one at a time, and a repeat is written under it.
        lock = self.root / ".tmp-readiness/join-steps.lock"
        lock.parent.mkdir(exist_ok=True)
        try:
            lock.touch(exist_ok=False)
        except FileExistsError:
            raise Refused(f"{lock.name} exists in {lock.parent.name}: another run of this join has the record now; when none runs, remove the file") from None
        try:
            self.start(how, contract, checks, name)
        finally:
            lock.unlink()

    def start(self, how, contract, checks, name):
        root = self.root
        self.name, self.merge = name, git(root, "rev-list", "--first-parent", "--merges", "-n", "1", "HEAD")[1] or self.commit
        self.attempts = self.read()
        if not checks:
            raise Refused("the contract of the join has no checks")
        if how == "join":
            if unfinished(root, self.attempts):
                raise Refused("a join that is not at its end stands here")
            self.attempts = []
        if self.attempts:
            first = self.attempts[0]   # a mend may be merged on top; the join stays the one of its first merge
            if first["name"] != name or git(root, "merge-base", "--is-ancestor", first["merge"], "HEAD")[0]:
                raise Refused(f"the last attempt was of the join {first['name']}, merge {first['merge'][:9]}, and this is {name} at {self.commit[:9]}")
            self.merge = first["merge"]
        contract = [str(Path(contract).resolve()), hashlib.sha256(Path(contract).read_bytes()).hexdigest()] if contract else None
        if self.attempts and self.attempts[-1]["contract"] != contract:
            raise Refused(f"the contract is not the one of the last attempt: {contract}, and it was {self.attempts[-1]['contract']}")
        start = {"event": "start", "how": how, "name": name, "merge": self.merge, "commit": self.commit, "tree": self.tree, "contract": contract}
        if how == "repeat":
            last, start["reds"] = self.allowed()
            self.repeat = start["repeat"] = last["failed"]
            self.skipped = {command for command, code in last["steps"] if code == 0 and command.removeprefix(HOSTED).split(" ")[0].endswith(".sh")}
            self.skipped -= {self.repeat, self.repeat + " --self-test", HOSTED + self.repeat + " --self-test"}
            start["skipped"] = sorted(self.skipped)
        else:
            hold_problem(root, name, self.merge)   # adds the merge to the hold of this join; the ring judges a hold that is another's
        self.append(start)
        self.attempts.append(self.begun(start))

    @staticmethod
    def begun(start):
        return start | {"steps": [], "failed": None, "odd": [], "reds": start.get("reds", {}), "ended": False}

    @staticmethod
    def state(attempt):
        """An attempt is green only when its end was written. A process that was killed wrote none."""
        if attempt["failed"]:
            return "stopped at " + attempt["failed"]
        return "all steps green" if attempt["ended"] and attempt["steps"] else "CUT OFF" + (f" after {attempt['steps'][-1][0]}" if attempt["steps"] else " before its first step ended")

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
                    attempts = ([] if event["how"] == "join" else attempts) + [self.begun(event)]
                elif event["event"] == "step":
                    attempts[-1]["steps"].append((event["command"], event["exit"]))
                    if event["exit"]:
                        attempts[-1].update(failed=event["command"], odd=event["odd"], reds=attempts[-1]["reds"] | event["reds"])
                elif event["event"] == "checked":
                    attempts[-1]["ended"] = True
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

    def allowed(self):
        """(the last attempt, its reds), or Refused."""
        if self.broken:
            raise Refused(self.broken)
        if not self.attempts:
            raise Refused("no record of a run of this join")
        problem = hold_problem(self.root, self.name, self.merge)
        if problem:
            raise Refused(problem)
        last = self.attempts[-1]
        if last["tree"] != self.tree:
            raise Refused(f"the last attempt was on tree {last['tree'][:12]}, and HEAD has {self.tree[:12]}")
        for one in self.attempts:
            if one.get("repeat"):
                raise Refused(f"this join had its one repeat, of {one['repeat']}")
        if not last["failed"]:
            raise Refused(f"the last attempt has no failed step: {self.state(last)}")
        if last["failed"] not in RINGS:
            raise Refused(f"the failed step is {last['failed']}, no ring of checks")
        if last["odd"] or not last["reds"]:
            raise Refused("the red may not be repeated: " + "; ".join(last["odd"] or ["no FAIL line was read"]))
        return last, last["reds"]

    def green_before(self, command):
        return " ".join(command) in self.skipped

    def note(self, command, code, output, began):
        command, (found, odd) = " ".join(command), reds(self.root, " ".join(command), code, output, began, self.merge) if code else ({}, [])
        self.append({"event": "step", "command": command, "exit": code, "reds": found, "odd": odd})
        now = self.attempts[-1]
        now["steps"].append((command, code))
        if code:
            now.update(failed=command, odd=odd, reds=now["reds"] | found)

    def checked(self):
        """Every step of this attempt ran, or was green before, and none is red."""
        self.append({"event": "checked"})
        self.attempts[-1]["ended"] = True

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
            told.append(f"{number}: {how}, commit {one['commit'][:9]}, tree {one['tree']}, {self.state(one)}; exit of each step: {exits or 'none ran'}"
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
    head = git(root, "rev-parse", "HEAD")[1]   # once: what is judged is what is printed, also when somebody commits meanwhile
    unchecked = strangers(root, last["commit"], head)
    if unchecked:
        raise Refused("commits after the join that it did not check: " + "; ".join(unchecked))
    return head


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
        write("tools/readiness-ring.sh", 'READINESS_BESIDE="Core:3 Analysis:2"\n')
        commit("base")
        git(root, "checkout", "-qb", "other")
        write("tests/B.cs", "x\n")
        commit("other")
        git(root, "checkout", "-q", "main")
        ring, self_ring = ["tools/join-ring.sh"], ["tools/join-ring.sh", "--self-test"]
        wrapped = HOSTED.split()
        green = [(["git", "fetch"], 0), (["tools/desktop-daily.sh", "--self-test"], 0), (self_ring, 0)]
        behind = [*green, ([*wrapped, "tools/laptop-checks.sh", "--self-test"], 0), ([*wrapped, *self_ring], 0), ([*wrapped, "python3", "tools/check-docs.py"], 0)]
        budget = "FAIL Slow BudgetException: 2 of 3 samples\nSPLIT-PARTS x\n"
        summary = "LAPTOP-FAIL Desktop --a exited 1\nLAPTOP-FAIL Slow did not pass\nRING-RED a check of the laptop\n"
        # the closing line of each wrapper: how many of its harness runs came to their end
        closed, ring_closed = "LAPTOP-CHECKS 0 of 1 passed, 5 s, modes=2 of 2\n", "READINESS-RING 5 s | Desktop 5 s | modes=6 of 6\n"
        summary += closed
        laptop_log = ".tmp-readiness/laptop-Desktop--a.log"

        contract = root / ".tmp-contract.json"
        contract.write_text('{"checks": [["x"]]}', encoding="utf-8", newline="\n")
        write(".tmp-cfd/JOIN-HOLD", "me a-join now\n")
        record = root / ".tmp-readiness/join-steps.jsonl"

        def begin(how="join", contract=contract, checks=("x",), name="a-join"):
            return Steps(root, how, contract, checks, name)

        def fail(log=budget, output=summary, command=ring, where=laptop_log, how="join", also=(), code=1):
            for old in [*(root / ".tmp-tests").glob("*"), *(root / ".tmp-readiness").glob("*.log")]:
                old.unlink()
            if how == "join":
                record.unlink(missing_ok=True)
                write(".tmp-cfd/JOIN-HOLD", "me a-join now\n")   # join.sh writes a new one for each join
            for name, text in ((where, log), *also):
                write(name, text)
            steps = begin(how)
            for one, green_code in green:
                steps.note(one, green_code, "", began)
            steps.note(command, code, output, began)

        def ask(how="repeat", **other):
            try:
                return begin(how, **other)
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
        steps.checked()
        told = steps.summary()
        row("the audit entry has both attempts", told, f" ATTEMPTS 2: 1: the join, commit {steps.commit[:9]}, tree {steps.tree}, stopped at tools/join-ring.sh; exit of each step: git fetch 0,")
        row("the repeat, its reds and what was not run again", "| 2: ONE REPEAT (Ruling 442 D1) of tools/join-ring.sh" in told and "tools/join-ring.sh 0; green before and not run again: tools/desktop-daily.sh --self-test; reds: Slow BudgetException" in told, "True")
        row("a second repeat after a green one", ask(), "NO this join had its one repeat")
        plain, green = green, behind
        fail()
        steps, green = ask(), plain
        row("behind join_hosted.py: a green shell step is not run again", steps.green_before([*wrapped, "tools/laptop-checks.sh", "--self-test"]), "True")
        row("the self-test of the failed ring is", steps.green_before([*wrapped, *self_ring]), "False")
        row("and so is a Python check", steps.green_before([*wrapped, "python3", "tools/check-docs.py"]), "False")
        fail()
        ask().note(ring, 1, summary, began)
        row("a second repeat after a red one", ask(), "NO this join had its one repeat")
        fail()
        ask()
        row("a repeat that was broken off counts", ask(), "NO this join had its one repeat")
        fail()
        ask().note(["tools/readiness-ring.sh"], 1, "", began)
        row("another ring after the repeat", ask(), "NO this join had its one repeat")
        gone = "FAIL Slow InvalidOperationException: the wing is gone\n"
        camera = "FAIL Frame BudgetException: 6.47 ms\nSPLIT-PARTS x\n"
        ready, ready_log = ["tools/readiness-ring.sh"], ".tmp-readiness/readiness.log"
        no = "NO the red may not be repeated: "
        for label, log, wanted in (("a listed check that failed by its logic", gone + "SPLIT-PARTS x\n", no + "FAIL Slow InvalidOperationException"),
                                   ("one check: by its logic, then by its budget", gone + budget, no + "FAIL Slow InvalidOperationException"),
                                   ("one check: by its budget, then by its logic", budget + gone, no + "FAIL Slow InvalidOperationException"),
                                   ("a check of the GPU", "FAIL Gpu BudgetException: x\nSPLIT-PARTS x\n", no + "FAIL Gpu"),
                                   ("a check that is not in the list", "FAIL Reader BudgetException: x\nSPLIT-PARTS x\n", no + "FAIL Reader"),
                                   ("a harness that crashed after a budget failure", "FAIL Slow BudgetException: 2 of 3 samples\n", no + "laptop-Desktop--a.log has no SPLIT-PARTS line"),
                                   ("a red without a line", "PASS A\nSPLIT-PARTS x\n", no + "LAPTOP-FAIL Desktop --a exited 1")):
            fail(log)
            row(label, ask(), wanted)
        fail(also=((".tmp-readiness/laptop-Desktop--b.log", "PASS A\n"),))
        row("another log of the run that did not end", ask(), no + "laptop-Desktop--b.log has no SPLIT-PARTS line")
        fail(also=((".tmp-tests/Desktop-harness.log", budget),))
        row("a red of a ring that ran a whole harness", ask(), no + "Desktop-harness.log is of a whole harness run")
        for label, output in (("a Python test beside it", summary + "FAILED: Python unittest\n"), ("a build that failed", "TESTS-RED build failed\n"),
                              ("and another mode that ended red after its passes", summary + "LAPTOP-FAIL Desktop --b exited 1\n")):
            fail(output=output)
            row(label, ask(), no)
        fail(command=["python3", "tools/check-docs.py"])
        row("a failed step that is no ring", ask(), "NO the failed step is python3 tools/check-docs.py")
        camera_red = "READINESS-NEW-FAIL FAIL Frame BudgetException: 6.47 ms\n" + ring_closed
        for label, output, code, wanted in (("a ring that was interrupted", summary, 137, no + "the ring ended with exit 137"),
                                            ("a wrapper that was killed between two modes", summary.replace(closed, ""), 1, no + "no LAPTOP-CHECKS line"),
                                            ("a mode that is missing", summary.replace("modes=2 of 2", "modes=1 of 2"), 1, no + "LAPTOP-CHECKS has 1 of 2 modes")):
            fail(output=output, code=code)
            row(label, ask(), wanted)
        for label, output, code, wanted in (("a readiness ring that was interrupted", camera_red, 137, no + "the ring ended with exit 137"),
                                            ("a readiness ring that was killed before its last line", camera_red.replace(ring_closed, ""), 1, no + "no READINESS-RING line"),
                                            ("a readiness run that is missing", camera_red.replace("modes=6 of 6", "modes=5 of 6"), 1, no + "READINESS-RING has 5 of 6 modes")):
            fail(camera, output, ready, ready_log, code=code)
            row(label, ask(), wanted)
        fail(output=summary.replace("modes=2 of 2", "modes=1 of 1"))
        row("a laptop ring whose list was cut short", ask(), no + "LAPTOP-CHECKS counts 1 of 1")
        fail(camera, camera_red.replace("modes=6 of 6", "modes=1 of 1"), ready, ready_log)
        row("a readiness ring whose launch loop was cut short", ask(), no + "READINESS-RING counts 1 of 1")
        fail(camera, camera_red, ready, ready_log)
        row("the camera step of join 39", getattr(ask(), "repeat", "refused"), "tools/readiness-ring.sh")
        fail(camera, "READINESS-FAIL timeout after 420 s\n", ready, ready_log)
        row("a readiness ring that hung", ask(), no)
        fail(camera, "READINESS-COUNTS pass=9 fail=1 miss=0 skip=0 exit=-1073740940\n" + ring_closed, ready, ready_log)
        row("a readiness harness that crashed after its last line", ask(), no + "a readiness harness exited -1073740940")
        analysis = ".tmp-readiness/readiness-Analysis-1.log"
        fail("FAIL Frame BudgetException: 6.47 ms\nRESULT failures=1\n", ring_closed, ready, analysis)
        row("another harness ends with its RESULT line", getattr(ask(), "repeat", "refused"), "tools/readiness-ring.sh")
        fail("FAIL Frame BudgetException: 6.47 ms\n", ring_closed, ready, analysis)
        row("and without it does not", ask(), no + "readiness-Analysis-1.log has no RESULT line")

        lock = root / ".tmp-readiness/join-steps.lock"
        fail()
        inner, real = [], Steps.allowed

        def meanwhile(self):
            if not inner:
                inner.append("")
                inner[0] = ask()
            return real(self)

        Steps.allowed = meanwhile
        try:
            outer = ask()
        finally:
            Steps.allowed = real
        row("two that ask at once: the first", getattr(outer, "repeat", outer), "tools/join-ring.sh")
        row("and the second", getattr(inner[0], "repeat", inner[0]), "NO join-steps.lock exists")
        row("the lock is gone after it", lock.exists(), "False")
        fail()
        write(".tmp-readiness/join-steps.lock", "")
        row("a lock that a killed run left", ask(), "NO join-steps.lock exists")
        lock.unlink()

        # Join 41: three attempts, and the first two were red. The way was --continue alone.
        fail(command=["python3", "tools/check-docs.py"])
        fail(how="continue", command=self_ring)
        steps = begin("continue")
        steps.note(ring, 0, "", began)
        steps.checked()
        told = steps.summary()
        row("three attempts, two of them red, all told", told.startswith(" ATTEMPTS 3: 1: the join") and "stopped at python3 tools/check-docs.py" in told
            and "| 2: --continue" in told and "stopped at tools/join-ring.sh --self-test" in told and "| 3: --continue" in told, "True")
        steps.joined(steps.commit)
        row("the next join tells nothing of them", begin("join").summary() == "", "True")

        def new_join():
            try:
                return str(refuse_a_new_join(root))
            except Refused as reason:
                return "NO " + str(reason)

        fail()
        row("the first command again after a red", new_join(), "NO the join a-join stands here at ")
        row("and past that question", ask(how="join"), "NO a join that is not at its end stands here")
        git(root, "update-ref", "refs/remotes/origin/main", "HEAD")
        row("a join that was pushed by hand is at its end", new_join(), "None")
        git(root, "update-ref", "-d", "refs/remotes/origin/main")
        write("tests/C.cs", "x\n")
        commit("a merge")
        fail()
        git(root, "reset", "-q", "--hard", "HEAD^")
        row("a merge that was backed out", new_join(), "None")
        fail()
        row("another join goes on with it", ask(how="continue", name="other"), "NO the last attempt was of the join a-join")
        record.unlink()
        begin()
        told = begin("continue").summary()
        row("an attempt that was killed at once", "| 2: " in told and "CUT OFF before its first step ended; exit of each step: none ran" in told and "green" not in told, "True")
        row("and it is not repeated", ask(), "NO the last attempt has no failed step: CUT OFF")
        record.unlink()
        begin().note(self_ring, 0, "", began)
        row("one that was killed later", "CUT OFF after tools/join-ring.sh --self-test" in begin("continue").summary(), "True")
        fail()
        write("tests/D.cs", "x\n")
        commit("a mend, made by hand")
        fail(how="continue")
        row("a mend on top is the same join", begin("continue").summary(), " ATTEMPTS 3: 1: the join")
        fail()
        fail(how="continue")
        row("a red after the whole ring ran again may be repeated", getattr(ask(), "repeat", "refused"), "tools/join-ring.sh")
        row("one repeat for a join: not a second one", ask(), "NO this join had its one repeat")
        write("tests/E.cs", "x\n")
        commit("a mend after the repeat")
        fail(how="continue")
        row("also not on another tree", ask(), "NO this join had its one repeat")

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
        hold = root / ".tmp-cfd/JOIN-HOLD"
        row("the start of a join adds its merge to the hold", hold.read_text(encoding="utf-8").splitlines()[-1], "merge ")
        write(".tmp-cfd/JOIN-HOLD", "me a-join now\nmerge " + "0" * 40 + "\n")
        row("a hold of another merge", ask(), "NO the hold is of the merge 000000000")
        write(".tmp-cfd/JOIN-HOLD", "me b-join now\n")
        row("a hold of another join", ask(), "NO the hold is 'me b-join now', and this join is a-join")
        hold.unlink()
        row("a record without the hold", ask(), "NO no JOIN-HOLD")
        write(".tmp-cfd/JOIN-HOLD", "me a-join now\n")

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
        row("another history", may_push(), f"NO commits after the join that it did not check: {git(root, 'rev-parse', 'other')[1][:9]} does not hold")
        git(root, "checkout", "-q", "main")
        record.unlink()
        row("no record", ask(), "NO no record")
    bad = [(label, got, wanted) for label, got, wanted, right in rows if not right]
    for label, got, wanted in bad:
        print(f"join-repeat self-test: {label}: wanted {wanted!r}, got {got!r}")
    print(f"join-repeat self-test: {len(rows)} rows, {len(bad)} red")
    return 1 if bad or len(rows) != 77 else 0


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
