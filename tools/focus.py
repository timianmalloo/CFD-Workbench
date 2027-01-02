#!/usr/bin/env python3
"""Runs single checks of a worktree on GitHub's free machines and brings their PASS and FAIL lines back (docs/design/remote-heavy.md).

  focus.py send [--on x64,arm64,linux] [--committed] [--dry] <item>...   started inside the worktree; waits for the answer
  focus.py run <out>                                                     the other half, on the runner (.github/workflows/focus.yml)

An item, and nothing else, is one of these (the allow-list; each part is matched whole, here and on the runner again):
  build                         the whole solution
  Core | Analysis | Cli         that harness whole;  Core:Name_,Other_  only the checks that begin so
  Desktop:--mode[:Name_,...]    one mode of the Desktop harness, whole or only the checks that begin so
  py:test_name                  tests/test_name.py
The checks are those of the last commit, so commit first; --committed says that open changes are left out on purpose. What is
published is ONE commit on top of origin/main with the files of that commit: no message and no older version of a file goes along, and the
session logs stay as origin/main has them. It is public, also after its branch is deleted. tools/check-push-range.py reads it first, started
from here; the pre-push hook reads it again. Only the copy of the primary checkout sends: a branch is data, and cannot change what judges it.
Exit 0 every asked check passed on every machine; 1 a check is red, was skipped, or did not run; 2 refused here; 3 no answer came.
An answer is an author's help. It never counts for a join (Ruling 477), and a timed check or the real GPU is not shown by it.
"""
from __future__ import annotations

from collections.abc import Callable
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
from typing import Any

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


def judge(item: str, text: str, code: int) -> tuple[bool, list[str]]:
    """Whether an item is green, and its lines. An exit of 0 alone proves nothing: each asked name needs a check that passed."""
    if item == "build":
        errors = sorted({line.strip()[:400] for line in text.splitlines() if re.search(r"\berror [A-Z]{2,}\d+", line)})
        return code == 0, [f"{'PASS' if code == 0 else 'FAIL'} build", *errors[:40]]
    if item.startswith("py:"):
        ran = re.findall(r"^Ran (\d+) tests?", text, re.M)
        green = code == 0 and bool(ran) and int(ran[-1]) > 0
        return green, [f"{'PASS' if green else 'FAIL'} {item} ran={ran[-1] if ran else 0} exit={code}"]
    lines = [line[:600] for line in text.splitlines() if re.match(r"(PASS|FAIL|SKIP) \S", line)]
    passed = [line.split(" ", 2)[1] for line in lines if line.startswith("PASS ")]
    missing = [name for name in parts(item)[2] if not any(one.startswith(name) for one in passed)]
    lines += [f"FAIL {name} NOT-SHOWN no check that begins so passed here (not there, red, or skipped)" for name in missing]
    red = any(line.startswith("FAIL ") for line in lines)
    if code and not red:
        lines.append(f"FAIL {item} exit {code} with no red check: see the log")
    if not passed:
        lines.append(f"FAIL {item} no check passed")
    return code == 0 and bool(passed) and not red and not missing, lines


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
    asked = checked(json.loads((root / REQUEST).read_text(encoding="utf-8"))["items"])
    out.mkdir(parents=True, exist_ok=True)
    scratch = root / ".tmp-tests/tmp"   # as tools/run-tests.sh: the store tests refuse a temp root behind a link
    scratch.mkdir(parents=True, exist_ok=True)
    clean = {k: v for k, v in os.environ.items() if not k.startswith(("CFD_", "CFDW_"))}
    clean |= {"TMP": str(scratch), "TEMP": str(scratch), "TMPDIR": str(scratch), "DOTNET_TieredPGO": "0"}
    began, results = time.monotonic(), []
    print(f"MACHINE {platform.system()} {platform.machine()}, {os.cpu_count()} processors, {shutil.disk_usage(root).free >> 30} GB of disk free", flush=True)

    def step(name: str, command: list[str], environment: dict[str, str]) -> tuple[int, str, float]:
        start = time.monotonic()
        log = out / (re.sub(r"[^A-Za-z0-9]+", "-", name)[:60].strip("-") + f"-{len(results)}.log")
        code = child(command, log, environment, RUN_LIMIT_S - (start - began))
        return code, log.read_text(encoding="utf-8", errors="replace"), round(time.monotonic() - start, 1)

    def note(item: str, code: int, text: str, seconds: float) -> bool:
        green, lines = judge(item, text, code)
        if code == 124:
            lines.append(f"FAIL {item} STOPPED its time was over")
        results.append({"item": item, "green": green, "exit": code, "seconds": seconds, "lines": lines})
        print(f"== {item}: {'green' if green else 'RED'}, exit {code}, {seconds} s", *lines, sep="\n", flush=True)
        return green

    if "build" in asked:
        note("build", *step("build", ["dotnet", "build", "CFDWorkbench.slnx", "-c", "Release", "-nologo", "-v", "q"], clean))
    built: dict[str, bool] = {}
    for item in (one for one in asked if one != "build"):
        if item.startswith("py:"):
            note(item, *step(item, [sys.executable, "-m", "unittest", f"tests/{item[3:]}.py"], clean))
            continue
        project, mode, names = parts(item)
        folder = root / f"tests/CfdWorkbench.{project}.Tests"
        if project not in built:
            code, text, seconds = step("build " + project, ["dotnet", "build", str(folder), "-c", "Release", "-nologo", "-v", "q"], clean)
            built[project] = code == 0
            print(f"build {project}: exit {code}, {seconds} s", flush=True)
            if code:
                note("build", code, text, seconds)
            if project == "Desktop" and os.name == "nt":
                import ci_desktop
                ci_desktop.prepare_screen()
        if not built[project]:
            results.append({"item": item, "green": False, "exit": None, "seconds": 0, "lines": [f"FAIL {item} did not run: the build is red"]})
            continue
        environment = clean | ({"CFD_TEST_ONLY": ",".join(names)} if names else {}) | ({"CFD_HOSTED_RUN": "1"} if project == "Desktop" else {})
        program = folder / f"bin/Release/net10.0/CfdWorkbench.{project}.Tests{'.exe' if os.name == 'nt' else ''}"
        note(item, *step(item, [str(program), "--harness", *([mode] if mode else [])], environment))
    (out / "result.json").write_text(json.dumps({"commit": os.environ.get("GITHUB_SHA", ""), "asked": asked, "results": results}, indent=1),
                                     encoding="utf-8", newline="\n")
    return 0 if all(r["green"] for r in results) and {r["item"] for r in results} >= set(asked) else 1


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


def one_commit(items: list[str], committed: bool) -> str:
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
    base = tell("git", "merge-base", head, "origin/main")
    files = {WORKFLOW: (SELF.parents[1] / WORKFLOW).read_bytes(), TOOL: SELF.read_bytes(),
             REQUEST: json.dumps({"items": items}).encode() + b"\n"}
    with tempfile.TemporaryDirectory() as folder:
        index = {"GIT_INDEX_FILE": str(Path(folder) / "index")}
        tell("git", "read-tree", head, environment=index)
        # The session logs stay as they are published. A pathspec with no match is no error here.
        tell("git", "rm", "-r", "-q", "--cached", "--ignore-unmatch", "--", ":(top).agents/log", environment=index)
        if tell("git", "ls-tree", base, "--", ":(top).agents/log"):
            tell("git", "read-tree", "--prefix=.agents/log/", f"{base}:.agents/log", environment=index)
        for path, data in files.items():
            blob = tell("git", "hash-object", "-w", "--stdin", data=data.replace(b"\r\n", b"\n"))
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


def answer(folder: Path, commit: str, items: list[str]) -> tuple[bool, list[str]]:
    """What a machine says, believed only for this commit and this request."""
    try:
        said = json.loads((folder / "result.json").read_text(encoding="utf-8"))
        if said["commit"] != commit or said["asked"] != items:
            return False, ["FAIL the answer is of another request"]
        lines = [line for one in said["results"] for line in one["lines"]]
        return {one["item"] for one in said["results"] if one["green"]} >= set(items) and all(one["green"] for one in said["results"]), lines
    except (OSError, ValueError, KeyError, TypeError) as error:
        return False, [f"FAIL no result came back ({type(error).__name__}): the run stopped before its end"]


def send(items: list[str], machines: list[str], committed: bool, dry: bool, sleep: Callable[[float], None] = time.sleep) -> int:
    os.chdir(tell("git", "rev-parse", "--show-toplevel"))
    from_the_primary()
    repo, commit = repository(), one_commit(items, committed)
    mark = datetime.now(UTC).strftime("%Y%m%dT%H%M%S") + "-" + secrets.token_hex(2)
    branches = {machine: f"rehearsal/focus-{machine}-{mark}" for machine in machines}
    print(f"focus: {commit[:12]} for {', '.join(machines)}: {' '.join(items)}", flush=True)
    if dry:
        print("focus: DRY, nothing was sent")
        return 0
    out, began = Path(".tmp-cfd/focus") / mark, time.monotonic()
    runs: dict[str, str] = {}
    state: dict[str, str] = {}
    verdict = 3
    try:
        # With the hook too, never --no-verify. Its refusal ends here, before anything is public.
        tell("git", "push", "--quiet", "origin", *(f"{commit}:refs/heads/{branch}" for branch in branches.values()))
        pushed = time.monotonic()
        while any(state.get(machine) != "completed" for machine in machines):
            sleep(POLL_S)
            for machine, branch in branches.items():
                try:
                    found = json.loads(tell("gh", "run", "list", "-R", repo, "--branch", branch, "--commit", commit, "--limit", "1", "--json", "databaseId,status"))
                except RuntimeError as error:
                    print(f"focus: no look at {machine}: {str(error)[:160]}", flush=True)   # a lost look is no answer; the next one asks again
                    continue
                if found and found[0]["status"] != state.get(machine):
                    runs[machine], state[machine] = str(found[0]["databaseId"]), found[0]["status"]
                    print(f"focus: {machine} {state[machine]} after {time.monotonic() - began:.0f} s, run {runs[machine]}", flush=True)
            if len(runs) < len(machines) and time.monotonic() - pushed > START_LIMIT_S:
                print("focus: GitHub started no run")
                return verdict
        green = []
        for machine in machines:
            folder = out / machine
            try:
                tell("gh", "run", "download", runs[machine], "-R", repo, "-n", "focus", "-D", str(folder))
            except RuntimeError as error:
                print(f"focus: no logs of {machine}: {str(error)[:200]}")
            good, lines = answer(folder, commit, items)
            green.append(good)
            folder.mkdir(parents=True, exist_ok=True)
            (folder / "lines.txt").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
            shown = lines if len(lines) <= 60 else [line for line in lines if not line.startswith("PASS ")]
            print(f"== {machine}: {'green' if good else 'RED'}, {sum(line.startswith('PASS ') for line in lines)} passed; {folder.as_posix()}", *shown, sep="\n")
        verdict = 0 if all(green) else 1
        return verdict
    finally:
        tidy(repo, branches, runs, state)
        keep(mark, machines, items, time.monotonic() - began, verdict)


def tidy(repo: str, branches: dict[str, str], runs: dict[str, str], state: dict[str, str]) -> None:
    for machine, run_id in runs.items():
        if state.get(machine) != "completed":
            subprocess.run(["gh", "run", "cancel", run_id, "-R", repo], capture_output=True, check=False)
    for branch in branches.values():
        try:
            tell("gh", "api", "-X", "DELETE", f"repos/{repo}/git/refs/heads/{branch}")
        except RuntimeError as error:
            if "Reference does not exist" not in str(error):
                print(f"focus: THE BRANCH STANDS, delete it by hand: {branch}", flush=True)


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
    if not arguments or arguments.pop(0) != "send":
        print(__doc__)
        return 2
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
