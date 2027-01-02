#!/usr/bin/env python3
"""Runs single checks of a worktree on GitHub's free machines and brings their PASS and FAIL lines back (docs/design/remote-heavy.md).

  focus.py send [--on x64,arm64,linux] [--committed] [--dry] <item>...   started inside the worktree; waits for the answer
  focus.py tidy                 deletes the branches of calls that were killed; each send does it first
  focus.py run <out>            the other half, on the runner (.github/workflows/focus.yml)

An item, and nothing else, is one of these (the allow-list; each part is matched whole, here and on the runner again):
  build                         the whole solution
  Core | Analysis | Cli         that harness whole;  Core:Name_,Other_  only the checks that begin so
  Desktop:--mode[:Name_,...]    one mode of the Desktop harness, whole or only the checks that begin so
  py:test_name                  tests/test_name.py
The checks are those of the last commit, so commit first; --committed says that open changes are left out on purpose. What is
published is ONE commit on top of the origin/main of this moment with the files of that commit: no message and no older version of a file
goes along, and the session logs are those of origin/main. A branch behind main is checked as it is, without what main has since then.
What was published is public, also after its branch is deleted. tools/check-push-range.py reads it first, started
from here; the pre-push hook reads it again. Only the copy of the primary checkout sends: a branch is data, and cannot change what judges it.
Exit 0 every asked name has a check that passed on every machine, and nothing that begins so was skipped; 1 red: a check failed, an asked
name has no passed check, a harness did not reach its end, or the answer is not of this call; 2 refused here; 3 no answer came; 4 nothing is
red, but what stands after 'skipped here:' was not checked there (live and timed checks; a whole harness always has some).
An answer is an author's help. It never counts for a join (Ruling 477), and a timed check or the real GPU is not shown by it.
"""
from __future__ import annotations

from collections.abc import Callable
import contextlib
from datetime import UTC, datetime
import json
import os
from pathlib import Path
import platform
import re
import secrets
import shutil
import signal
import subprocess
import sys
import tempfile
import time
from typing import Any, BinaryIO

SELF = Path(__file__).resolve()
WORKFLOW, REQUEST, TOOL = ".github/workflows/focus.yml", ".github/focus-request.json", "tools/focus.py"
MACHINES = ("x64", "arm64", "linux")
PROJECTS = ("Core", "Analysis", "Cli", "Desktop")
ITEM = re.compile(r"build|py:test_[a-z0-9_]{1,80}|(?:Core|Analysis|Cli)(?::NAMES)?|Desktop:--[a-z0-9][a-z0-9-]{1,40}(?::NAMES)?"
                  .replace("NAMES", r"[A-Za-z0-9_]{2,160}(?:,[A-Za-z0-9_]{2,160}){0,59}"))
ITEMS_MOST = 12
READER, ALLOW = SELF.with_name("check-push-range.py"), "tools/push-range-allow.txt"
RUN_LIMIT_S = 38 * 60          # all items of a run together; under the 45 minutes of the job, so that the logs still come home
START_LIMIT_S, POLL_S = 180, 15
EXITS = {"green": 0, "red": 1, "none": 3, "skipped": 4}
# What a harness prints when it has come to its end. An exit of 0 without it is a harness that stopped early.
CLOSING = {"Core": r"RESULT failures=(\d+)", "Analysis": r"RESULT failures=(\d+)", "Cli": r"RESULT exit=(\d+)", "Desktop": r"SPLIT-PARTS process_start_ms=\d+ .*"}
GUARD = "SettleWait_SourceScan_"   # the Desktop harness runs it in every process, asked or not: it shows no asked check
BRANCH = re.compile(r"rehearsal/focus-(?:x64|arm64|linux)-[0-9]{8}T[0-9]{6}-[0-9a-f]{16}")
RUNNERS = {("Windows", "X64"): "x64", ("Windows", "ARM64"): "arm64", ("Linux", "X64"): "linux"}
LINUX = ("focus: Linux shows less. The store is admitted on Windows only, so whole harnesses are red there: Core 42 of 1,297 checks, Analysis 121 "
         "of 916 before its time was over (2 January 2027). Ask for single names, and read a red beside the answer of x64.")


class Refused(Exception):
    """Nothing was sent."""


def checked(items: Any) -> list[str]:
    if not isinstance(items, list) or not 1 <= len(items) <= ITEMS_MOST:
        raise Refused(f"give 1 to {ITEMS_MOST} items")
    for item in items:
        if not isinstance(item, str) or not ITEM.fullmatch(item):
            raise Refused(f"not in the allow-list: {item!r}")
    return items


def parts(item: str) -> tuple[str, str, list[str]]:
    """(project, mode, the beginnings of the names) of a harness item."""
    project, *rest = item.split(":")
    mode = rest.pop(0) if rest and rest[0].startswith("--") else ""
    return project, mode, rest[0].split(",") if rest else []


# -- on the runner ------------------------------------------------------------------------------------------------------------------


def judge(item: str, text: str, code: int) -> tuple[str, list[str]]:
    """green, skipped or red, and the lines. An exit of 0 alone proves nothing: each asked name needs a check that passed, and a harness its end."""
    lines: list[str] = []
    skipped: list[str] = []
    if item == "build":
        ended = re.search(r"^\s*(\d+) Error\(s\)\s+Time Elapsed [\d:.]+\s*\Z", text, re.M)   # the closing words of dotnet build
        errors = sorted({line.strip()[:400] for line in text.splitlines() if re.search(r"\berror [A-Z]{2,}\d+", line)})
        if code == 0 and ended and int(ended[1]) == 0 and not errors:   # a line of the compiler is red, whatever follows
            lines = ["PASS build"]
        else:
            lines = [f"FAIL build exit={code} errors={ended[1] if ended else 'no closing count'}", *errors[:40]]
    elif item.startswith("py:"):
        ended = re.search(r"^Ran (\d+) tests? in .*\n\s*\nOK(?: \((.*)\))?\s*\Z", text, re.M)   # the closing words of unittest, and nothing after them
        left = {word: int(number) for word, number in re.findall(r"(skipped|expected failures)=(\d+)", (ended[2] or "") if ended else "")}
        passed = int(ended[1]) - sum(left.values()) if ended else 0
        lines = [f"{'PASS' if code == 0 and passed > 0 else 'FAIL'} {item} passed={max(0, passed)} skipped={left.get('skipped', 0)} exit={code}{'' if ended else ' and its last line is no OK'}"]
        if left.get("skipped"):
            name = ""
            for line in text.splitlines():
                name = found[0] if (found := re.match(r"\w+ \([\w.]+\)", line)) else name   # with a docstring the verdict stands a line later
                if "... skipped " in line:
                    skipped.append(f"{name} {line.partition('... skipped ')[2]}")
            skipped = skipped or [f"{left['skipped']} test(s) of {item}"]
    else:
        lines, skipped = of_a_harness(item, text.splitlines())
        if code and not any(line.startswith("FAIL ") for line in lines):
            lines.append(f"FAIL {item} exit {code} with no red check: see the log")
    if code == 124:
        lines.append(f"FAIL {item} STOPPED its time was over")
    red = any(line.startswith("FAIL ") for line in lines)
    return "red" if red else "skipped" if skipped else "green", lines + ["skipped here: " + one[:600] for one in skipped]


def of_a_harness(item: str, printed: list[str]) -> tuple[list[str], list[str]]:
    project, _, names = parts(item)
    told = [(number, *line.split(" ", 2)[:2], line[:600]) for number, line in enumerate(printed) if re.match(r"(PASS|FAIL|SKIP|COST) \S", line)]
    lines = [line for _, word, _, line in told if word in ("PASS", "FAIL")]
    verdicts = [name for _, word, name, _ in told if word in ("PASS", "FAIL")]
    passed = [name for _, word, name, _ in told if word == "PASS" and not (name.startswith(GUARD) and not names)]

    def asked(name: str) -> bool:
        # A line such as `SKIP UiaOutOfProcess_ ...` stands for every check that begins so.
        return not names or any(name.startswith(one) or (name.endswith("_") and one.startswith(name)) for one in names)

    skipped = [line[5:] for _, word, name, line in told if word == "SKIP" and asked(name)]
    # A check that ran and gave no verdict: the Desktop harness leaves a frame time open when the machine was under load.
    skipped += [f"{name} ran and gave no verdict" for number, word, name, _ in told
                if word == "COST" and asked(name) and name not in verdicts and printed[number - 1].startswith("READINESS-MISS ")]
    lines += [f"FAIL {one} NOT-SHOWN no check that begins so passed here (not there, red, or skipped)"
              for one in names if not any(name.startswith(one) for name in passed)]
    if not passed:
        lines.append(f"FAIL {item} no check passed")
    ends = [(number, found) for number, line in enumerate(printed) if (found := re.fullmatch(CLOSING[project], line.strip()))]
    if not ends or ends[-1][0] < max([number for number, word, _, _ in told if word == "PASS"], default=0):
        lines.append(f"FAIL {item} NO-END the harness stopped before its closing line" +
                     (" (a branch without the closing line of the Cli harness has to merge main first)" if project == "Cli" else ""))
    elif ends[-1][1].groups() and ends[-1][1][1] != "0" and not any(line.startswith("FAIL ") for line in lines):
        lines.append(f"FAIL {item} its closing line says {ends[-1][1][0]}")
    if project == "Core" and names:   # this harness also counts what its filter selected
        chosen = re.findall(r"^SUBSET CFD_TEST_ONLY=(\S+) ran=(\d+) ", "\n".join(printed), re.M)
        shown = sum(any(name.startswith(one) for one in names) for name in verdicts)
        if not chosen or chosen[-1][0] != ",".join(names) or shown < int(chosen[-1][1]):
            lines.append(f"FAIL {item} NOT-ALL its filter selected {chosen[-1][1] if chosen else 'an unknown number of'} checks and {shown} gave a verdict")
    return lines, skipped


def child(command: list[str], log: Path, environment: dict[str, str], seconds: float) -> int:
    """The exit of a program, its output in a file; 124 when its time was over, and then its children end too."""
    with log.open("wb") as stream:
        process = subprocess.Popen(command, stdout=stream, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL, env=environment,
                                   start_new_session=os.name != "nt")
        try:
            return process.wait(max(1, seconds))
        except subprocess.TimeoutExpired:
            if os.name == "nt":
                subprocess.run(["taskkill", "/T", "/F", "/PID", str(process.pid)], capture_output=True, check=False)
            else:
                os.killpg(process.pid, signal.SIGKILL)
            process.wait()
            return 124


def run(out: Path, root: Path) -> int:
    request = json.loads((root / REQUEST).read_text(encoding="utf-8"))
    asked = checked(request["items"])
    out.mkdir(parents=True, exist_ok=True)
    scratch = root / ".tmp-tests/tmp"   # as tools/run-tests.sh: the store tests refuse a temp root behind a link
    scratch.mkdir(parents=True, exist_ok=True)
    clean = {k: v for k, v in os.environ.items() if not k.startswith(("CFD_", "CFDW_"))}
    clean |= {"TMP": str(scratch), "TEMP": str(scratch), "TMPDIR": str(scratch), "DOTNET_TieredPGO": "0", "DOTNET_CLI_UI_LANGUAGE": "en"}
    began, results = time.monotonic(), []
    print(f"MACHINE {platform.system()} {platform.machine()}, {os.cpu_count()} processors, {shutil.disk_usage(root).free >> 30} GB of disk free", flush=True)

    def step(name: str, command: list[str], environment: dict[str, str]) -> tuple[int, Path, float]:
        start = time.monotonic()
        log = out / (re.sub(r"[^A-Za-z0-9]+", "-", name)[:60].strip("-") + f"-{len(results)}.log")
        code = child(command, log, environment, RUN_LIMIT_S - (start - began))
        return code, log, round(time.monotonic() - start, 1)

    def note(item: str, code: int, log: Path, seconds: float) -> None:
        state, lines = judge(item, log.read_text(encoding="utf-8", errors="replace"), code)
        results.append({"item": item, "state": state, "exit": code, "seconds": seconds, "log": log.name, "lines": lines})
        print(f"== {item}: {state}, exit {code}, {seconds} s", *lines, sep="\n", flush=True)

    if "build" in asked:
        note("build", *step("build", ["dotnet", "build", "CFDWorkbench.slnx", "-c", "Release", "-nologo", "-v", "q"], clean))
    built: dict[str, bool] = {}
    for item in (one for one in asked if one != "build"):
        if item.startswith("py:"):
            note(item, *step(item, [sys.executable, "-u", "-m", "unittest", "-v", f"tests/{item[3:]}.py"], clean))
            continue
        project, mode, names = parts(item)
        folder = root / f"tests/CfdWorkbench.{project}.Tests"
        if project not in built:
            code, log, seconds = step("build " + project, ["dotnet", "build", str(folder), "-c", "Release", "-nologo", "-v", "q"], clean)
            built[project] = judge("build", log.read_text(encoding="utf-8", errors="replace"), code)[0] == "green"
            print(f"build {project}: exit {code}, {seconds} s", flush=True)
            if not built[project]:
                note("build", code, log, seconds)
            if project == "Desktop" and os.name == "nt":
                import ci_desktop
                ci_desktop.prepare_screen()
        if not built[project]:
            results.append({"item": item, "state": "red", "exit": None, "seconds": 0, "log": None, "lines": [f"FAIL {item} did not run: the build is red"]})
            continue
        environment = clean | ({"CFD_TEST_ONLY": ",".join(names)} if names else {}) | ({"CFD_HOSTED_RUN": "1"} if project == "Desktop" else {})
        program = folder / f"bin/Release/net10.0/CfdWorkbench.{project}.Tests{'.exe' if os.name == 'nt' else ''}"
        note(item, *step(item, [str(program), "--harness", *([mode] if mode else [])], environment))
    state = worst([one["state"] for one in results])
    who = os.environ.get
    (out / "result.json").write_text(json.dumps({
        "commit": who("GITHUB_SHA", ""), "mark": request.get("mark", ""), "asked": asked, "branch": who("GITHUB_REF_NAME", ""),
        "workflow": who("GITHUB_WORKFLOW_REF", "").split("@")[0].split("/", 2)[-1], "run": who("GITHUB_RUN_ID", ""), "attempt": who("GITHUB_RUN_ATTEMPT", ""),
        "machine": RUNNERS.get((who("RUNNER_OS", ""), who("RUNNER_ARCH", "")), ""), "state": state, "results": results}, indent=1),
        encoding="utf-8", newline="\n")
    return EXITS[state]


def worst(states: list[str]) -> str:
    return next((state for state in ("red", "none", "skipped") if state in states), "green")


# -- on the author's computer -------------------------------------------------------------------------------------------------------


def tell(*words: str, data: bytes | None = None, environment: dict[str, str] | None = None) -> str:
    done = subprocess.run(words, input=data, stdin=subprocess.DEVNULL if data is None else None, capture_output=True, check=False,
                          env={**os.environ, **(environment or {})})
    if done.returncode:
        said = (done.stderr or done.stdout).decode("utf-8", "replace").strip()
        raise RuntimeError(f"{' '.join(words[:3])}: exit {done.returncode}: {said[-800:]}")
    return done.stdout.decode("utf-8", "replace").strip()


def common() -> Path:
    return Path(tell("git", "rev-parse", "--path-format=absolute", "--git-common-dir"))


def from_the_primary() -> None:
    here = common().parent
    if not here.is_dir() or not os.path.samefile(SELF.parents[1], here):
        raise Refused(f"only the copy of the primary checkout sends: py -3.15 {(here / TOOL).as_posix()} send ...")


def read_first(*words: str) -> None:
    """The reader of the push range, the one that lies beside this file. Without its clear yes nothing is sent, hook or no hook."""
    try:
        done = subprocess.run([sys.executable, str(READER), *words], capture_output=True, encoding="utf-8", errors="replace", stdin=subprocess.DEVNULL, check=False, timeout=600)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise Refused(f"the reader of the push range did not run ({type(error).__name__})") from None
    if done.returncode or "PUSH-RANGE ok" not in done.stdout:
        raise Refused(f"the reader of the push range says no (exit {done.returncode}):\n{(done.stdout + done.stderr).strip()[-3000:]}")


def own_exceptions(head: str) -> None:
    """A branch cannot excuse itself: an exception counts here only when origin/main holds its line."""
    def listed(commit: str) -> set[str]:
        if not tell("git", "ls-tree", commit, "--", ":(top)" + ALLOW):
            return set()
        return {line for line in tell("git", "show", f"{commit}:{ALLOW}").splitlines() if line.strip() and not line.startswith("#")}
    if fresh := listed(head) - listed("origin/main"):
        raise Refused(f"{len(fresh)} line(s) of {ALLOW} are not on origin/main; they join first")


def committed_blob(path: str) -> str:
    """This file as the primary's HEAD holds it. An open change there, or a copy that was only laid there, is never published."""
    primary = SELF.parents[1]
    try:
        held = tell("git", "-C", str(primary), "rev-parse", "--verify", "--quiet", f"HEAD:{path}")
    except RuntimeError:
        raise Refused(f"the commit of the primary checkout does not hold {path}; it joins first") from None
    if tell("git", "-C", str(primary), "hash-object", "--path", path, str(primary / path)) != held:
        raise Refused(f"{path} in the primary checkout differs from its commit; only a committed one is published")
    return held


def one_commit(items: list[str], committed: bool, mark: str) -> str:
    """The commit that is published: the files of HEAD with the request and this tool, on top of what origin/main already shows."""
    head = tell("git", "rev-parse", "HEAD")
    read_first("--history", head)
    own_exceptions(head)
    changed = tell("git", "status", "--porcelain", "--", "src", "tests", "tools", "*.slnx", "*.props", "*.targets", "global.json")
    # tell() takes the blanks off both ends, so the first line of a status is told apart by its path alone.
    others = {line.split(maxsplit=1)[-1] for line in tell("git", "status", "--porcelain").splitlines()} - {line.split(maxsplit=1)[-1] for line in changed.splitlines()}
    if others:
        print(f"focus: left out, open changes outside the code: {', '.join(sorted(others)[:8])}{' ...' if len(others) > 8 else ''}", flush=True)
    if changed and committed:
        print("focus: left out, as asked:", *changed.splitlines()[:12], sep="\n  ", flush=True)
    if changed and not committed:
        raise Refused("open changes would not be in the answer; commit them, or say --committed:\n" + "\n".join(changed.splitlines()[:12]))
    base = tell("git", "rev-parse", "--verify", "origin/main^{commit}")
    if behind := int(tell("git", "rev-list", "--count", f"{head}..{base}")):
        print(f"focus: this branch is {behind} commit(s) behind origin/main. Its own files are checked as they are, without what main has since then; "
              "merge main first when the answer has to hold beside it.", flush=True)
    request = json.dumps({"items": items, "mark": mark}).encode() + b"\n"
    blobs = {WORKFLOW: committed_blob(WORKFLOW), TOOL: committed_blob(TOOL), REQUEST: tell("git", "hash-object", "-w", "--stdin", data=request)}
    with tempfile.TemporaryDirectory() as folder:
        index = {"GIT_INDEX_FILE": str(Path(folder) / "index")}
        tell("git", "read-tree", head, environment=index)
        # The session logs stay as they are published. A pathspec with no match is no error here.
        tell("git", "rm", "-r", "-q", "--cached", "--ignore-unmatch", "--", ":(top).agents/log", environment=index)
        if tell("git", "ls-tree", base, "--", ":(top).agents/log"):
            tell("git", "read-tree", "--prefix=.agents/log/", f"{base}:.agents/log", environment=index)
        for path, blob in blobs.items():
            tell("git", "update-index", "--add", "--cacheinfo", f"100644,{blob},{path}", environment=index)
        tree = tell("git", "write-tree", environment=index)
    # The guard of the push asks who looked at each new picture; the commits that added them said so.
    seen = sorted(set(re.findall(r"^Pictures-seen: .+$", tell("git", "log", "--format=%B", f"{base}..{head}"), re.M)))
    made = tell("git", "commit-tree", tree, "-p", base, data=("Single checks of a track; not for a join\n\n" + "\n".join(seen)).encode())
    read_first("--range", f"{base}..{made}")
    return made


def repository() -> str:
    found = re.search(r"github\.com[/:]([\w.-]+/[\w.-]+?)(?:\.git)?$", tell("git", "remote", "get-url", "origin"))
    if not found:
        raise Refused("origin is not on GitHub")
    return found[1]


def answer(folder: Path, bound: dict[str, Any], conclusion: str) -> tuple[str, list[str]]:
    """What a machine says. It is judged again here from its logs, and believed only when every part of `bound` fits."""
    try:
        said = json.loads((folder / "result.json").read_text(encoding="utf-8"))
        if other := [name for name, value in bound.items() if said.get(name) != value]:
            return "red", [f"FAIL the answer is of another request: {', '.join(other)}"]
        states, lines = [], []
        for one in said["results"]:
            if one["log"] is None or not isinstance(one["exit"], int):
                state, own = "red", one["lines"] or ["FAIL " + one["item"]]
            elif not re.fullmatch(r"[A-Za-z0-9-]+\.log", one["log"]):
                raise ValueError("a log outside the folder")
            else:
                state, own = judge(one["item"], (folder / one["log"]).read_text(encoding="utf-8", errors="replace"), one["exit"])
            if state != one["state"] or (state != "red" and any(line.startswith("FAIL ") for line in one["lines"])):
                state, own = "red", [*own, f"FAIL {one['item']} the machine says {one['state']}, and its log and its lines do not"]
            states.append(state)
            lines += [f"-- {one['item']}: {state}", *own]
        for item in bound["asked"]:
            if item not in [one["item"] for one in said["results"]]:
                states.append("red")
                lines.append(f"FAIL {item} did not run")
        state = worst(states)
        if state != said["state"] or conclusion != ("success" if state == "green" else "failure"):
            return "red", [*lines, f"FAIL the run ended as {conclusion} and says {said['state']}; its checks say {state}"]
        return state, lines
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
        return "none", [f"no result came back ({type(error).__name__}): the run stopped before its end"]


def look(repo: str, branch: str, commit: str) -> dict[str, Any] | None:
    """The run of our workflow, known by its file, for this branch at this commit."""
    found = json.loads(tell("gh", "api", f"repos/{repo}/actions/runs?branch={branch}&head_sha={commit}&event=push&per_page=50"))["workflow_runs"]
    ours = [one for one in found if (one["path"].split("@")[0], one["head_branch"], one["head_sha"], one["event"]) == (WORKFLOW, branch, commit, "push")]
    return max(ours, key=lambda one: one["id"], default=None)


def send(items: list[str], machines: list[str], committed: bool, dry: bool, sleep: Callable[[float], None] = time.sleep) -> int:
    os.chdir(tell("git", "rev-parse", "--show-toplevel"))
    from_the_primary()
    repo = repository()
    if "linux" in machines:
        print(LINUX, flush=True)
    try:
        tell("git", "fetch", "--quiet", "--no-tags", there(), "+refs/heads/main:refs/remotes/origin/main")
    except RuntimeError as error:
        raise Refused(f"the origin/main of this moment is not known: {error}") from None
    mark = datetime.now(UTC).strftime("%Y%m%dT%H%M%S") + "-" + secrets.token_hex(8)
    commit = one_commit(items, committed, mark)   # the mark is in it, so no other call ever makes the same commit
    branches = {machine: f"rehearsal/focus-{machine}-{mark}" for machine in machines}
    print(f"focus: {commit[:12]} for {', '.join(machines)}: {' '.join(items)}", flush=True)
    if dry:
        print("focus: DRY, nothing was sent")
        return 0
    tidy(repo)
    out, began = Path(".tmp-cfd/focus") / mark, time.monotonic()
    runs: dict[str, dict[str, Any]] = {}
    state = "none"
    record = write_record(mark, list(branches.values()), commit)   # before the push, so that a killed call leaves no branch that nobody knows
    try:
        # With the hook too, never --no-verify. Its refusal ends here, before anything is public. A name that is already there is refused.
        tell("git", "push", "--quiet", "--atomic", *(f"--force-with-lease=refs/heads/{branch}:" for branch in branches.values()), "origin",
             *(f"{commit}:refs/heads/{branch}" for branch in branches.values()))
        pushed = time.monotonic()
        while any(machine not in runs or runs[machine]["status"] != "completed" for machine in machines):
            sleep(POLL_S)
            for machine, branch in branches.items():
                try:
                    found = look(repo, branch, commit)
                except (RuntimeError, ValueError, KeyError) as error:
                    print(f"focus: no look at {machine}: {str(error)[:160]}", flush=True)   # a lost look is no answer; the next one asks again
                    continue
                if found and found["status"] != runs.get(machine, {}).get("status"):
                    print(f"focus: {machine} {found['status']} after {time.monotonic() - began:.0f} s, run {found['id']}", flush=True)
                if found:
                    runs[machine] = found
            if len(runs) < len(machines) and time.monotonic() - pushed > START_LIMIT_S:
                print("focus: GitHub started no run")
                return EXITS[state]
        states = []
        for machine in machines:
            folder, run_of = out / machine, runs[machine]
            bound = {"workflow": WORKFLOW, "run": str(run_of["id"]), "attempt": str(run_of["run_attempt"]), "commit": commit, "mark": mark,
                     "asked": items, "machine": machine, "branch": branches[machine]}
            try:
                tell("gh", "run", "download", bound["run"], "-R", repo, "-n", "focus", "-D", str(folder))
            except RuntimeError as error:
                print(f"focus: no logs of {machine}: {str(error)[:200]}")
            own, lines = answer(folder, bound, str(run_of["conclusion"]))
            states.append(own)
            folder.mkdir(parents=True, exist_ok=True)
            (folder / "lines.txt").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
            shown = lines if len(lines) <= 60 else [line for line in lines if not line.startswith("PASS ")]
            title = {"green": "green", "red": "RED", "none": "NO ANSWER", "skipped": "nothing red, but not all was checked"}[own]
            print(f"== {machine}: {title}, {sum(line.startswith('PASS ') for line in lines)} passed; {folder.as_posix()}", *shown, sep="\n")
        state = worst(states)
        return EXITS[state]
    finally:
        finished = [branches[machine] for machine, one in runs.items() if one["status"] == "completed"]
        if take_down(repo, list(branches.values()), commit, finished):
            drop_record(record)
        else:
            record.close()   # the next call, or `tidy`, tries again
        keep(mark, machines, items, time.monotonic() - began, EXITS[state])


# -- cleaning up: a branch goes only by its name AND its commit, and only when a call from this computer wrote both down --------------------


def there() -> str:
    return tell("git", "remote", "get-url", "--push", "origin")


def hold(stream: BinaryIO, wait: bool) -> bool:
    """The lock of a record. The system lets it go when the process ends, however it ends; so a record that can be locked has no live call."""
    try:
        if os.name == "nt":
            import msvcrt
            os.lseek(stream.fileno(), 1 << 20, os.SEEK_SET)   # behind the text, which others may read
            msvcrt.locking(stream.fileno(), msvcrt.LK_LOCK if wait else msvcrt.LK_NBLCK, 1)
            os.lseek(stream.fileno(), 0, os.SEEK_SET)
        else:
            import fcntl
            fcntl.flock(stream, fcntl.LOCK_EX | (0 if wait else fcntl.LOCK_NB))
        return True
    except OSError:
        return False


def records() -> Path:
    return common().parent / ".tmp-cfd/focus-open"


def write_record(mark: str, branches: list[str], commit: str) -> BinaryIO:
    try:
        records().mkdir(parents=True, exist_ok=True)
        stream = (records() / f"{mark}.json").open("x+b", buffering=0)
        if not hold(stream, True):
            raise OSError("its lock is not to be had")
        stream.write(json.dumps({"branches": branches, "commit": commit}).encode())
        os.fsync(stream.fileno())
        return stream
    except OSError as error:
        raise Refused(f"no record of the branches can be written ({type(error).__name__}), and without one a killed call would leave them") from None


def drop_record(stream: BinaryIO) -> None:
    stream.close()
    with contextlib.suppress(OSError):
        Path(stream.name).unlink()


def take_down(repo: str, branches: list[str], commit: str, finished: list[str]) -> bool:
    """Deletes the branches that stand at this commit. True when none of this call stands any more."""
    gone = True
    try:
        listed = tell("git", "ls-remote", there(), *("refs/heads/" + branch for branch in branches))
    except RuntimeError as error:
        print(f"focus: the branches may STAND ({str(error)[:160]}); `focus.py tidy` deletes them: {', '.join(branches)}", flush=True)
        return False
    at = {name.removeprefix("refs/heads/"): sha for sha, name in (line.split() for line in listed.splitlines())}
    for branch in branches:
        if at.get(branch, commit) != commit:
            print(f"focus: left alone, it stands at another commit than this call's: {branch}", flush=True)
        elif branch in at:
            # A cancel that fails is no harm: the job ends by itself after 45 minutes.
            with contextlib.suppress(RuntimeError, ValueError, KeyError):
                if branch not in finished and (found := look(repo, branch, commit)) and found["status"] != "completed":
                    tell("gh", "run", "cancel", str(found["id"]), "-R", repo)
            try:
                # From the primary checkout, so its hook runs. The remote compares the commit itself, in the same step as the deletion.
                tell("git", "-C", str(common().parent), "push", "--quiet", f"--force-with-lease=refs/heads/{branch}:{commit}", "origin", f":refs/heads/{branch}")
            except RuntimeError as error:
                gone = False
                print(f"focus: THE BRANCH STANDS ({str(error)[:160]}); `focus.py tidy` deletes it: {branch}", flush=True)
    return gone


def one_call(mark: str, branches: list[str], commit: str) -> bool:
    """Whether a record is whole: each name carries the mark, and so does the request in the commit, as long as git still has it here.

    A commit that git has pruned proves nothing more here; take_down() compares its id with the one that the remote names, as for every record."""
    if not re.fullmatch(r"[0-9a-f]{40}", commit) or not all(BRANCH.fullmatch(one) and one.split("-", 2)[2] == mark for one in branches):
        return False
    if subprocess.run(["git", "cat-file", "-e", commit], capture_output=True, check=False).returncode:
        return True
    try:
        return json.loads(tell("git", "show", f"{commit}:{REQUEST}"))["mark"] == mark
    except (RuntimeError, ValueError, KeyError, TypeError):
        return False


def tidy(repo: str) -> bool:
    """Takes down what killed calls from this computer left. True when nothing of them stands."""
    clean = True
    for path in sorted(records().glob("*.json")):
        try:
            stream = path.open("r+b", buffering=0)
        except OSError:
            continue   # its call ended at this moment
        if not hold(stream, False):
            stream.close()
            continue   # its call lives
        try:
            said = json.loads(stream.read())
            branches, commit = [str(one) for one in said["branches"]], str(said["commit"])
        except (ValueError, KeyError, TypeError):
            # Killed before the record was whole, so before the push; or a call that is about to write it.
            old = time.time() - path.stat().st_mtime > 3600
            drop_record(stream) if old else stream.close()
            continue
        if not one_call(path.stem, branches, commit):   # before anything is asked of GitHub
            print(f"focus: LEFT ALONE, the mark, the names and the commit of the record {path} are not of one call: {', '.join(branches)}", flush=True)
            stream.close()
            clean = False
            continue
        print(f"focus: a call was killed and left its record {path.stem}; its branches go now", flush=True)
        if take_down(repo, branches, commit, []):
            drop_record(stream)
        else:
            stream.close()
            clean = False
    return clean


def tidy_alone() -> int:
    from_the_primary()
    clean = tidy(repository())
    for line in tell("git", "ls-remote", there(), "refs/heads/rehearsal/focus-*").splitlines():
        print(f"focus: stands, of a call that runs now or of another computer: {line.split()[1].removeprefix('refs/heads/')}")
    print("focus: no killed call has a branch there" if clean else "focus: NOT all gone, ask again")
    return 0 if clean else 3


def keep(mark: str, machines: list[str], items: list[str], seconds: float, verdict: int) -> None:
    """A line beside the log of heavy.sh, so that the gain can be read and not guessed."""
    log = common().parent / ".tmp-cfd/heavy/focus.tsv"
    try:
        log.parent.mkdir(parents=True, exist_ok=True)
        with log.open("a", encoding="utf-8", newline="\n") as stream:
            stream.write("\t".join([mark, os.environ.get("AGENT_SESSION", ""), ",".join(machines), f"{seconds:.0f}", str(verdict), " ".join(items)[:300]]) + "\n")
    except OSError as error:
        print(f"focus: not logged ({type(error).__name__})")


def main(arguments: list[str]) -> int:
    if len(arguments) == 2 and arguments[0] == "run":
        return run(Path(arguments[1]), SELF.parents[1])
    if not arguments or arguments[0] not in ("send", "tidy") or (arguments[0] == "tidy" and len(arguments) > 1):
        print(__doc__)
        return 2
    command = arguments.pop(0)
    machines, flags, items = ["x64", "arm64"], set(), []
    while arguments:
        word = arguments.pop(0)
        if word == "--on" and arguments:
            machines = arguments.pop(0).split(",")
        elif word in ("--committed", "--dry"):
            flags.add(word)
        else:
            items.append(word)
    try:
        if command == "tidy":
            return tidy_alone()
        if not machines or len(set(machines)) != len(machines) or set(machines) - set(MACHINES):
            raise Refused(f"--on takes {', '.join(MACHINES)}")
        if "linux" in machines and any(item.startswith("Desktop") for item in items):
            raise Refused("the Desktop harness has no screen on the Linux machine")
        return send(checked(items), machines, "--committed" in flags, "--dry" in flags)
    except Refused as error:
        print(f"focus: REFUSED: {error}")
        return 2
    except RuntimeError as error:
        print(f"focus: {error}")
        return 3


if __name__ == "__main__":
    for output in (sys.stdout, sys.stderr):
        output.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main(sys.argv[1:]))
