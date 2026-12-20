#!/usr/bin/env python3
"""FR-050: check the latest tests.yml run on main before a join.

Run live only before joining. The workflow itself may run --self-test only
(Ruling 364). Exit 0 for success or a documented exception, 1 for a blocking
run, 2 when the result cannot be determined.
"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

COMMAND = ["gh", "run", "list", "--branch", "main", "--workflow", "tests.yml",
           "--limit", "1", "--json", "databaseId,headSha,status,conclusion,url"]


def read_runs(path):
    if path is not None:
        return path.read_text(encoding="utf-8")
    return subprocess.run(COMMAND, capture_output=True, encoding="utf-8",
                          check=True, timeout=30).stdout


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
    if status == "completed" and conclusion == "success":
        return 0
    if args.allow_ci_run == str(run_id) and args.reason.strip():
        print(f"Exception for run {run_id}: {args.reason}")
        return 0
    print(f"Join blocked. An exception requires --allow-ci-run {run_id} --reason WHY "
          f"or CFDW_ALLOW_CI_RUN={run_id} and CFDW_ALLOW_CI_REASON=WHY.")
    return 1


def self_test():
    from contextlib import redirect_stdout
    from io import StringIO
    from unittest.mock import patch

    green = dict(databaseId=9876, headSha="abc123", status="completed", conclusion="success")
    red = green | {"conclusion": "failure"}
    pending = green | {"status": "in_progress", "conclusion": None}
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
    for number, (runs, argv, env, expected) in enumerate(cases, 1):
        output = StringIO()
        error = subprocess.CalledProcessError(1, COMMAND) if runs is None else None
        with (patch.dict(os.environ, env, clear=True), redirect_stdout(output),
              patch.object(subprocess, "run", side_effect=error) as gh):
            gh.return_value.stdout = json.dumps(runs)
            actual = main(argv)
        if actual != expected or (expected == 1 and "9876" not in output.getvalue()):
            print(f"main CI self-test case {number} expected {expected}, got {actual}: {output.getvalue()}")
            return 1
    print(f"main CI self-test: {len(cases)} offline cases passed")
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
