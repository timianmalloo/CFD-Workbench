#!/usr/bin/env python3
"""FR-050: check the latest tests.yml run on main before a join.

Run live only before joining. The workflow itself may run --self-test only
(Ruling 364). Exit 0 for success or a documented exception, 1 for a blocking
run, 2 when the result cannot be determined: no run, a newest run of another
commit than the head of origin/main (both are printed), or a head that cannot be
read. An offline reason passes the first two, unless that other run is completed
and did not succeed (Ruling 408); an allowed run ID passes neither. An allowed run
ID passes a completed run only, never one that still goes on (Ruling 410). A git
older than LOWEST_GIT, or one whose version cannot be read, is refused with exit 2;
--git-version checks that alone, and the join runs it before its fetch.
The head is the local tracking ref: the join runs git fetch first, and an offline
reason does not excuse a fetch that fails (Rulings 406 and 408).
"""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys

COMMAND = ["gh", "run", "list", "--branch", "main", "--workflow", "tests.yml",
           "--limit", "1", "--json", "databaseId,headSha,status,conclusion,url"]
HEAD_COMMAND = ["git", "rev-parse", "--verify", "refs/remotes/origin/main^{commit}"]
# The fetch that the join runs before this tool, defined here only: join.json holds the same words and check-docs.py reads
# them from here. Git ends it when the server sends under 1000 bytes a second for 30 s, and asks nobody for a password.
FETCH = ["git", "-c", "http.lowSpeedLimit=1000", "-c", "http.lowSpeedTime=30", "-c", "credential.interactive=false",
         "fetch", "origin", "main"]
# The join runs this before the fetch: an old git would wait for a password there, before the check of the run refuses it.
GIT_CHECK = ["python3", "tools/check-main-ci.py", "--git-version"]
# The lowest git that keeps the last promise. Git 2.46.2 ignores credential.interactive and starts the password program;
# 2.47.0 does not (both measured with the self-test). No other option of the command line stops an older git: it takes an
# environment variable, and a command of join.json has none.
LOWEST_GIT = (2, 47)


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


def git_problem():
    """Why the git on this machine cannot run FETCH within its bound, or None. A version that cannot be read is refused."""
    lowest = ".".join(map(str, LOWEST_GIT))
    try:
        said = subprocess.run(["git", "version"], capture_output=True, encoding="utf-8", check=True, timeout=30).stdout.strip()
    except (OSError, subprocess.SubprocessError) as error:
        said = type(error).__name__
    version = re.match(r"git version (\d+)\.(\d+)", said)
    if version is None:
        return f"the version of git cannot be read ({said}); this tool needs {lowest} or newer"
    if (int(version[1]), int(version[2])) >= LOWEST_GIT:
        return None
    return (f"{said} is older than {lowest}, the lowest git that this tool supports: "
            "an older one ignores credential.interactive=false, so the fetch of the join can wait for a password")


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
    if status != "completed":
        print(f"Join blocked: run {run_id} is not completed, and an exception holds for a completed run only. Wait for its end.")
        return 1
    if args.allow_ci_run == str(run_id) and args.reason.strip():
        print(f"Exception for run {run_id}: {args.reason}")
        return 0
    print(f"Join blocked. An exception requires --allow-ci-run {run_id} --reason WHY "
          f"or CFDW_ALLOW_CI_RUN={run_id} and CFDW_ALLOW_CI_REASON=WHY.")
    return 1


def fetch_from_server(directory, env, fetch, reply):
    """(exit, stderr) of `fetch` against a local server that accepts and sends `reply`, or never answers when it is None.
    The exit is None when the fetch is still alive after 15 s; the end of the server then ends the fetch."""
    import socket
    import threading

    accepted = []

    def serve():
        while True:
            try:
                connection = server.accept()[0]
            except OSError:
                return
            accepted.append(connection)
            if reply is not None:
                connection.recv(65536)
                connection.sendall(reply)
                connection.close()

    # The output goes to a file: a pipe stays open in git's transport after git itself has been ended.
    with socket.create_server(("127.0.0.1", 0)) as server, open(Path(directory) / "fetch.err", "w+b") as errors:
        threading.Thread(target=serve, daemon=True).start()
        subprocess.run(["git", "remote", "set-url", "origin", f"http://127.0.0.1:{server.getsockname()[1]}/x.git"],
                       cwd=directory, env=env, check=True, timeout=30)
        process = subprocess.Popen(fetch, cwd=directory, env=env, stdin=subprocess.DEVNULL, stdout=errors, stderr=errors)
        try:
            code = process.wait(timeout=15)
        except subprocess.TimeoutExpired:
            code = None
        server.close()
        for connection in accepted:
            connection.close()
        process.wait(timeout=15)
        errors.seek(0)
        return code, errors.read().decode("utf-8", "replace")


def fetch_problem():
    """What is wrong with the fetch that the join runs before this tool, or None. With an offline reason set, it must be red
    for an origin that is not there, for a server that never answers and for one that asks for a password, and green for an
    origin that is there. The reason belongs to this tool alone."""
    import tempfile

    contract = Path(__file__).resolve().parents[1] / "docs" / "coordination" / "join.json"
    if FETCH not in json.loads(contract.read_text(encoding="utf-8"))["checks"]:
        return f"join.json does not hold `{' '.join(FETCH)}`"
    fetch = [word.replace("lowSpeedTime=30", "lowSpeedTime=2") for word in FETCH]
    env = {name: value for name, value in os.environ.items() if not name.startswith("GIT_")}
    # The person's own configuration and proxy stay out, so the result is the same on every machine.
    env |= {"CFDW_OFFLINE_CI_REASON": "disconnected", "GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_NOSYSTEM": "1",
            "no_proxy": "127.0.0.1", "GIT_ASKPASS": "./asked.sh", "LC_ALL": "C"}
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
        code, said = fetch_from_server(directory, env, fetch, None)
        if code in (0, None) or "too slow" not in said:
            return f"the fetch of the join from a server that never answers: expected a red that names the cause, got exit {code}: {said}"
        asked = Path(directory) / "asked"
        script = Path(directory) / "asked.sh"
        script.write_text("#!/bin/sh\necho asked >> asked\necho nobody\n", encoding="utf-8", newline="\n")
        script.chmod(0o755)
        code, said = fetch_from_server(directory, env, fetch, b"HTTP/1.1 401 Unauthorized\r\n"
                                       b"WWW-Authenticate: Basic realm=\"x\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")
        if code in (0, None) or asked.exists():
            return f"the fetch of the join asks for a password (asked: {asked.exists()}, exit {code}): {said}"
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
        # An exception holds for a completed run only (Ruling 410): the exact id and a reason do not pass a run that goes on.
        ([pending], allowed, {}, 1, head),
        ([pending | {"status": "queued"}], [], {"CFDW_ALLOW_CI_RUN": "9876", "CFDW_ALLOW_CI_REASON": "repair"}, 1, head),
    ]
    versions = {"git version 2.46.2.windows.1": 2, "git version 1.99.0": 2,
                "git version 2.47.0.windows.1": 0, "git version 2.100.1": 0, "git version 3.0.0": 0,
                "git version unknown": 2, "": 2, None: 2}   # None: git does not answer
    tied = [(*case, "git version 2.47.0") for case in tied] + [([green], [], {}, code, head, text) for text, code in versions.items()]
    failed = 0
    for number, (runs, argv, env, expected, main_head, version) in enumerate(tied, 1):
        def answer(command, **_):
            stdout = json.dumps(runs) if command[0] == "gh" else version if command == ["git", "version"] else main_head
            if runs is None and command[0] == "gh" or stdout is None:
                raise subprocess.CalledProcessError(1, command)
            return subprocess.CompletedProcess(command, 0, stdout=stdout)

        output = StringIO()
        with (patch.dict(os.environ, env, clear=True), redirect_stdout(output),
              patch.object(subprocess, "run", side_effect=answer)):
            actual = main(argv)
        refused = [head, other] if main_head == other else [version, "2.47"] if versions.get(version) == 2 else []
        refused = [word for word in refused if word]
        named = {1: ["9876"], 2: refused}.get(expected, [])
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
    parser.add_argument("--git-version", action="store_true", help="check the version of git only")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    problem = git_problem()
    if problem:
        print(f"main CI: {problem}")
        return 2
    if args.git_version:
        return 0
    return self_test() if args.self_test else check(args)


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main())
