#!/usr/bin/env python3
"""FR-050: check the latest tests.yml run on main before a join.

Run live only before joining. The workflow itself may run --self-test only
(Ruling 364). Exit 0 for success or a documented exception, 1 for a blocking
run, 2 when the result cannot be determined: no run, a newest run of another
commit than the head of origin/main (both are printed), or a head that cannot be
read. An offline reason passes the first two, unless that other run is completed
and did not succeed (Ruling 408); an allowed run ID passes neither.
The head is the local tracking ref: the join runs git fetch first, and an offline
reason does not excuse a fetch that fails (Rulings 406 and 408).
"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

COMMAND = ["gh", "run", "list", "--branch", "main", "--workflow", "tests.yml",
           "--limit", "1", "--json", "databaseId,headSha,status,conclusion,url"]
HEAD_COMMAND = ["git", "rev-parse", "--verify", "refs/remotes/origin/main^{commit}"]


def read_runs(path):
    if path is not None:
        return path.read_text(encoding="utf-8")
    return subprocess.run(COMMAND, capture_output=True, encoding="utf-8",
                          check=True, timeout=30).stdout


def read_head():
    """The commit of origin/main in this checkout, or None when it cannot be read."""
    try:
        head = subprocess.run(HEAD_COMMAND, capture_output=True, encoding="utf-8", check=True, timeout=30).stdout.strip()
    except (OSError, subprocess.SubprocessError):
        return None
    return head or None


def check(args):
    try:
        raw = read_runs(args.runs_json)
        runs = json.loads(raw) if raw.strip() else []
    except (OSError, subprocess.SubprocessError) as error:
        return unavailable(type(error).__name__, args.offline_reason)
    except ValueError:
        print("main CI: invalid JSON")
        return 2
    if runs == []:
        return unavailable("no runs", args.offline_reason)
    if not isinstance(runs, list) or not isinstance(runs[0], dict):
        print("main CI: invalid run list")
        return 2
    return check_run(runs[0], args)


def unavailable(problem, reason):
    print(f"main CI unavailable ({problem})")
    if reason.strip():
        print(f"Offline exception: {reason}")
        return 0
    print("Retry or explain the outage with --offline-reason or CFDW_OFFLINE_CI_REASON.")
    return 2


def check_run(run, args):
    run_id = run.get("databaseId")
    sha = run.get("headSha")
    status = run.get("status")
    conclusion = run.get("conclusion")
    if (type(run_id) is not int or run_id <= 0 or not isinstance(sha, str) or not sha.strip()
            or not isinstance(status, str) or not status.strip()
            or (conclusion is not None and not isinstance(conclusion, str))):
        print("main CI: invalid run data")
        return 2
    print(f"main CI databaseId={run_id} status={status} conclusion={conclusion} headSha={sha}")
    head = read_head()
    if head is None:
        print("main CI: the head of origin/main cannot be read, so the run is tied to no commit")
        return 2
    if sha != head:
        problem = f"the newest run is of {sha}, and origin/main is at {head}"
        if status == "completed" and conclusion != "success":
            print(f"main CI: {problem}; that run did not succeed, and an offline reason does not excuse it")
            return 2
        return unavailable(problem, args.offline_reason)
    if status == "completed" and conclusion == "success":
        return 0
    if args.allow_ci_run == str(run_id) and args.reason.strip():
        print(f"Exception for run {run_id}: {args.reason}")
        return 0
    print(f"Join blocked. An exception requires --allow-ci-run {run_id} --reason WHY "
          f"or CFDW_ALLOW_CI_RUN={run_id} and CFDW_ALLOW_CI_REASON=WHY.")
    return 1


def fetch_problem():
    """What is wrong with the fetch that the join runs before this tool, or None: with an offline reason set, it must be
    red for an origin that is not there, and green for one that is. The reason belongs to this tool alone."""
    import tempfile

    contract = Path(__file__).resolve().parents[1] / "docs" / "coordination" / "join.json"
    fetch = next((command for command in json.loads(contract.read_text(encoding="utf-8"))["checks"]
                  if command[:2] == ["git", "fetch"]), None)
    if fetch is None:
        return "join.json holds no git fetch"
    env = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
    env["CFDW_OFFLINE_CI_REASON"] = "disconnected"
    with tempfile.TemporaryDirectory() as directory:
        def git(*command, check=True):
            return subprocess.run(["git", *command], cwd=directory, env=env, capture_output=True, check=check, timeout=30).returncode

        git("init", "-q", "-b", "main")
        git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false",
            "commit", "-q", "--allow-empty", "--no-verify", "-m", "head of main")
        git("remote", "add", "origin", ".")
        if git(*fetch[1:], check=False) != 0:
            return "the fetch of the join fails with an origin that is there"
        git("remote", "set-url", "origin", "./absent")
        if git(*fetch[1:], check=False) == 0:
            return "the fetch of the join passes with no origin when an offline reason is set"
    return None


def self_test():
    from contextlib import redirect_stdout
    from io import StringIO
    from unittest.mock import patch

    head, other = "a" * 40, "b" * 40
    green = dict(databaseId=9876, headSha=head, status="completed", conclusion="success")
    red = green | {"conclusion": "failure"}
    allowed = ["--allow-ci-run", "9876", "--reason", "repair"]
    pending = green | {"status": "in_progress", "conclusion": None}
    offline = ["--offline-reason", "disconnected"]
    cases = [
        ([green], [], {}, 0),
        ([red], [], {}, 1),
        ([pending], [], {}, 1),
        ([red], ["--allow-ci-run", "9876", "--reason", "repair"], {}, 0),
        ([red], ["--allow-ci-run", "9875", "--reason", "repair"], {}, 1),
        ([pending], ["--allow-ci-run", "9876"], {}, 1),
        ([pending], ["--offline-reason", "unavailable"], {}, 1),
        ([], [], {}, 2),
        ([], ["--offline-reason", "first run"], {}, 0),
        ([{}], [], {}, 2),
        (None, [], {}, 2),
        (None, ["--offline-reason", "disconnected"], {}, 0),
        ([red], [], {"CFDW_ALLOW_CI_RUN": "9876", "CFDW_ALLOW_CI_REASON": "repair"}, 0),
        ([red], [], {"CFDW_ALLOW_CI_RUN": "9876", "CFDW_ALLOW_CI_REASON": ""}, 1),
        (None, [], {"CFDW_OFFLINE_CI_REASON": "disconnected"}, 0),
    ]
    # CI-RESULT-OF-ANOTHER-COMMIT: the newest run against the head of origin/main (the last value; None: it cannot be read).
    tied = [(*case, head) for case in cases] + [
        ([green], [], {}, 2, other),
        ([red], allowed, {}, 2, other),
        ([red], [], {"CFDW_ALLOW_CI_RUN": "9876", "CFDW_ALLOW_CI_REASON": "repair"}, 2, other),
        ([red], offline, {}, 2, other),
        ([green], [], {}, 2, None),
        ([green], [*allowed, *offline], {}, 2, None),
        ([green], [], {}, 2, ""),
        ([green], offline, {}, 0, other),
        ([pending], offline, {}, 0, other),
        ([red | {"conclusion": "cancelled"}], offline, {}, 2, other),
    ]
    failed = 0
    for number, (runs, argv, env, expected, main_head) in enumerate(tied, 1):
        def answer(command, **_):
            stdout = json.dumps(runs) if command[0] == "gh" else main_head
            if runs is None and command[0] == "gh" or stdout is None:
                raise subprocess.CalledProcessError(1, command)
            return subprocess.CompletedProcess(command, 0, stdout=stdout)

        output = StringIO()
        with (patch.dict(os.environ, env, clear=True), redirect_stdout(output),
              patch.object(subprocess, "run", side_effect=answer)):
            actual = main(argv)
        named = {1: ["9876"], 2: [head, other] if main_head == other else []}.get(expected, [])
        if actual != expected or any(word not in output.getvalue() for word in named):
            print(f"main CI self-test case {number} expected {expected}, got {actual}: {output.getvalue()}")
            failed = 1
    problem = fetch_problem()
    if problem:
        print(f"main CI self-test: {problem}")
        failed = 1
    if failed:
        return 1
    print(f"main CI self-test: {len(tied)} offline cases passed")
    return 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--runs-json", type=Path, help="read gh run list JSON from a file")
    parser.add_argument("--allow-ci-run", default=os.getenv("CFDW_ALLOW_CI_RUN"), help="exact run ID")
    parser.add_argument("--reason", default=os.getenv("CFDW_ALLOW_CI_REASON", ""),
                        help="why this specific run may be bypassed")
    parser.add_argument("--offline-reason", default=os.getenv("CFDW_OFFLINE_CI_REASON", ""),
                        help="why joining without a CI result is necessary")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    return self_test() if args.self_test else check(args)


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main())
