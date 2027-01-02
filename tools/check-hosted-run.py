#!/usr/bin/env python3
"""May this join rest on a hosted run of tests.yml? (Rulings 433 D4 and 436; tools/join-ring.sh asks with CFDW_HOSTED_RUN=<id>.)

  check-hosted-run.py --run <id> [--merge <commit>]   exit 0: yes. Anything else is no, with the reason; there is no exception.
  check-hosted-run.py --self-test

Yes needs all of this:
- the run is of this repository and of tests.yml, started by request, completed, with success;
- the commit that ran has the tree of the merge, and the same two parents: the tip of main and the tip of the branch. The tree
  is compared because the two merge commits differ in their time;
- the jobs are those that the workflow of the merge names, each once (expected_jobs);
- each job is completed with success, a skipped one is a no, and the job `whole` is among them: it proves that the jobs were
  the whole run (tools/ci_whole_run.py). Each step of `whole` succeeded, and in the merge its text is the one that the tool holds:
  a step that is skipped leaves its job green;
- each job is of this run; of an earlier attempt of it when only the failed jobs were started again;
- the branch does not change what proves it (PROOF), unless CFDW_HOSTED_PROOF_READ names who read that change and the commit that was
  read ("<who>, <commit>"): what it changes there must be in the merge as it was at that commit, so a conflict that was resolved counts.
"""
import argparse
from collections import Counter
from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time

import ci_whole_run

ROOT = Path(__file__).resolve().parents[1]
WORKFLOW = ".github/workflows/tests.yml"
PROOF = (WORKFLOW, "tools/ci_whole_run.py", "tools/ci_desktop.py", "tools/check-hosted-run.py", "tools/run-tests.sh",
         "tools/join-ring.sh", "tools/laptop-checks.sh", "tests/laptop-checks.txt", "tests/HarnessTests.cs",
         "tests/Shared/LaptopChecks.cs", "tests/test_laptop_checks.py", "tests/CfdWorkbench.Desktop.Tests/WorkbenchTests.cs",   # which checks run, and where
         "docs/ai-forward-pack/scripts/conductor-join.py", "docs/coordination/join.json", "tools/join_repeat.py",
         "tools/join_hosted.py", "docs/coordination/join-hosted.json", "tools/desktop-daily.sh")   # what a join takes, and its daily run


SAMPLE = json.loads((ROOT / "tests/hosted-run-sample.json").read_text(encoding="utf-8"))


SAMPLE = json.loads((ROOT / "tests/hosted-run-sample.json").read_text(encoding="utf-8"))


class No(Exception):
    pass


def git(*words):
    done = subprocess.run(["git", "-C", str(ROOT), *words], capture_output=True, encoding="utf-8", timeout=60, check=False)
    if done.returncode:
        raise No(f"git {' '.join(words)}: {done.stderr.strip()[:200]}")
    return done.stdout.split()


def show(name):
    done = subprocess.run(["git", "-C", str(ROOT), "show", name], capture_output=True, encoding="utf-8", timeout=60, check=False)
    if done.returncode:
        raise No(f"git show {name}: {done.stderr.strip()[:200]}")
    return done.stdout


def api(path):
    for last in (False, True):   # a join asks about a dozen times, so one lost answer is asked for again
        try:
            said = subprocess.run(["gh", "api", path], capture_output=True, encoding="utf-8", timeout=60, check=True, cwd=ROOT).stdout
            return json.loads(said)
        except (OSError, subprocess.SubprocessError, ValueError) as error:
            if last:
                raise No(f"GitHub gave no answer for {path} ({type(error).__name__}), asked twice") from error
            time.sleep(5)


def expected_jobs(text):
    """The names of all jobs of the workflow, as GitHub writes them: `job`, or `job (value, value)` for each cell of its matrix.
    It reads the plain form that tests.yml has. Another form of a matrix, or a job with a name of its own, is refused."""
    names = []
    for job, body in re.findall(r"^  ([\w-]+):[^\n]*\n(.*?)(?=^  [\w-]+:|\Z)", text.partition("\njobs:\n")[2] or text.partition("jobs:\n")[2], re.M | re.S):
        cells, matrix = [()], re.search(r"^      matrix:.*\n((?: {8}.*\n)*)", body, re.M)
        for line in matrix[1].splitlines() if matrix else []:
            row = re.fullmatch(r" {8}[\w-]+: \[([^\]]+)\]\s*(?:#.*)?", line)
            if not row or re.match(r" {8}(?:include|exclude):", line):
                raise No(f"the jobs of {Path(WORKFLOW).name} cannot be named: {line.strip()!r}")
            cells = [(*cell, value.strip().strip("'\"")) for cell in cells for value in row[1].split(",")]
        if re.search(r"^    name:", body, re.M) or (re.search(r"^    strategy:", body, re.M) and cells == [()]):
            raise No(f"the jobs of {Path(WORKFLOW).name} cannot be named: job {job}")
        names += [job + (f" ({', '.join(cell)})" if cell else "") for cell in cells]
    return names


def judge(run_id, merge, git, api, show, reader="", kept=None):
    """The line for the audit entry; raises No with the reason. `kept` gets the jobs of a run that stands (tools/join_hosted.py)."""
    if not re.fullmatch(r"[1-9]\d{5,}", run_id):
        raise No(f"{run_id!r} is no run id")
    repo = re.sub(r"^.*github\.com[:/]|\.git$", "", git("remote", "get-url", "origin")[0])
    run = api(f"repos/{repo}/actions/runs/{run_id}")
    for key, wanted in (("path", WORKFLOW), ("event", "workflow_dispatch"), ("status", "completed"), ("conclusion", "success")):
        if run.get(key) != wanted:
            raise No(f"run {run_id} has {key} {run.get(key)}, not {wanted}")
    if (run.get("repository") or {}).get("full_name") != repo or (run.get("head_repository") or {}).get("full_name") != repo:
        raise No(f"run {run_id} is not of {repo} alone")
    ran = run["head_sha"]
    if git("rev-parse", ran + "^{tree}") != git("rev-parse", merge + "^{tree}"):
        raise No(f"run {run_id} is of {ran[:8]}, which has another tree than the merge {merge}")
    parents = git("rev-list", "--parents", "-n", "1", merge)[1:]
    if len(parents) != 2 or git("rev-list", "--parents", "-n", "1", ran)[1:] != parents:
        raise No(f"{ran[:8]} and the merge {merge} do not have the same two parents")
    jobs = api(f"repos/{repo}/actions/runs/{run_id}/jobs?filter=latest&per_page=100")
    listed = jobs.get("jobs") or []
    if jobs.get("total_count") != len(listed) or not listed:
        raise No(f"run {run_id} has {jobs.get('total_count')} jobs, and {len(listed)} were read")
    for job in listed:
        if job.get("status") != "completed" or job.get("conclusion") != "success" or job.get("head_sha") != ran or str(job.get("run_id")) != run_id:
            raise No(f"job {job.get('name')} is {job.get('status')}, {job.get('conclusion')}, of run {job.get('run_id')} and commit {str(job.get('head_sha'))[:8]}")
        # The name holds what the matrix says, the label is the machine that was asked for. The processor itself is judged by `whole`.
        named = re.search(r"\((windows-[\w-]+), ", job["name"])
        if named and job.get("labels") != [named[1]]:
            raise No(f"job {job['name']} ran on {job.get('labels')}")
    ran_jobs, named_jobs = Counter(job["name"] for job in listed), Counter(expected_jobs(show(f"{merge}:{WORKFLOW}")))
    if named_jobs - ran_jobs:
        raise No(f"the workflow of the merge has jobs that run {run_id} lacks: {sorted(named_jobs - ran_jobs)}")
    if ran_jobs - named_jobs:
        raise No(f"run {run_id} has jobs that the workflow of the merge lacks: {sorted(ran_jobs - named_jobs)}")
    whole = next(job for job in listed if job["name"] == "whole")
    steps = [step.get("conclusion") for step in whole.get("steps") or []]
    if not steps or set(steps) != {"success"}:
        raise No(f"the steps of `whole` ended {steps}, not each with success")
    problem = ci_whole_run.workflow_problem(show(f"{merge}:{WORKFLOW}"))
    if problem:
        raise No(problem)
    changed = [path for path in git("diff", "--name-only", parents[0], merge) if path in PROOF]
    if changed:
        how = "Run the ring on the laptop, or set CFDW_HOSTED_PROOF_READ to \"<who>, <commit that was read>\""
        if not reader.strip():
            raise No(f"the branch changes what proves it: {', '.join(changed)}. {how}")
        read = re.findall(r"\b[0-9a-f]{7,40}\b", reader)
        if len(read) != 1 or not re.sub(r"[0-9a-f]{7,40}|\W", "", reader):
            raise No(f"CFDW_HOSTED_PROOF_READ is {reader!r}. {how}")
        since = git("diff", "--name-only", read[0], merge, "--", *changed)
        if since:
            raise No(f"{', '.join(since)} is not in the merge as it was at {read[0]}, the commit that was read. {how}")
    if kept is not None:
        kept += listed
    attempt = run.get("run_attempt", 1)
    return (f"HOSTED-RUN {run_id} attempt {attempt} of {ran[:12]}, tree {git('rev-parse', merge + '^{tree}')[0][:12]}, {len(listed)} jobs green"
            + (f"; its proof was read by {reader.strip()}" if changed else ""))


def notes(run_id, attempt, jobs, git, api):
    """What a green run does not say by itself, for the audit entry: what an earlier attempt of it had red, and the suites that `whole`
    named SLOW. An answer that does not come is said, and stops nothing."""
    repo, said = re.sub(r"^.*github\.com[:/]|\.git$", "", git("remote", "get-url", "origin")[0]), []

    def slow(listed):
        whole = next((job for job in listed if job.get("name") == "whole" and job.get("id")), None)
        lines = api(f"repos/{repo}/check-runs/{whole['id']}/annotations?per_page=100") if whole else []
        return [line for line in (str(one.get("message")) for one in lines) if line.startswith("SLOW ")]

    for number in range(1, attempt):
        try:
            listed = api(f"repos/{repo}/actions/runs/{run_id}/attempts/{number}/jobs?per_page=100").get("jobs") or []
            red = [f"{job.get('name')} {job.get('conclusion')}" for job in listed if job.get("conclusion") != "success"]
            said.append(f"attempt {number} was not green: {', '.join(red)}" if red else f"attempt {number}: {len(listed)} jobs, none red")
            said += [f"attempt {number}: {line}" for line in slow(listed)]
        except No:
            said.append(f"attempt {number} was not read, or not its slow suites")
    try:
        said += slow(jobs)
    except No:
        said.append("its slow suites were not read")
    return said


def command_problems():
    """The command as a join calls it, on a green run that GitHub really gave (tests/hosted-run-sample.json), and on that run with a fault."""
    found = []
    for label, change, wanted in (
        ("the run as it was", lambda s: None, (0, f"HOSTED-RUN {SAMPLE['jobs'][0]['run_id']} attempt 1 of {SAMPLE['run']['head_sha'][:12]}", 0)),
        ("a second attempt with a slow suite", lambda s: (s["run"].update(run_attempt=2), s["annotations"].append({"message": "SLOW --a 130 s on x"})), (0, "HOSTED-RUN", 3)),
        ("a red job", lambda s: s["jobs"][0].update(conclusion="failure"), (1, "HOSTED-REFUSED job ", 0)),
        ("a red run", lambda s: s["run"].update(conclusion="failure"), (1, "HOSTED-REFUSED run ", 0)),
    ):
        sample = json.loads(json.dumps(SAMPLE))
        change(sample)

        def stored_git(*words, sample=sample):
            merge = "d" * 40   # the join's own merge has the tree and the parents of the commit that ran
            if words[:2] == ("rev-parse", "--verify"):
                return [merge]
            return {"remote": ["https://github.com/o/r.git"], "rev-parse": [sample["tree"]], "rev-list": [words[-1], *sample["parents"]], "diff": ["src/A.cs"]}[words[0]]

        def stored_api(path, sample=sample):
            if "/annotations" in path:
                return sample["annotations"]
            return {"total_count": len(sample["jobs"]), "jobs": sample["jobs"]} if "/jobs?" in path else sample["run"]

        said = io.StringIO()
        try:
            with redirect_stdout(said):
                code = main(["--run", str(sample["jobs"][0]["run_id"]), "--merge", "HEAD"], stored_git, stored_api, lambda name, sample=sample: sample["workflow"])
        except Exception as error:   # the self-test names it: a crash here is a refused join
            code = f"{type(error).__name__}: {error}"
        lines = said.getvalue().splitlines() or [""]
        if (code, lines[-1][:len(wanted[1])], sum(line.startswith("HOSTED-NOTE ") for line in lines)) != wanted:
            found.append((f"the command, {label}", f"exit {code}, {lines}", str(wanted)))
    for label, got, wanted in found:
        print(f"hosted run self-test: {label}: wanted {wanted}, got {got}")
    return found


def self_test():
    tree, other, main_tip, branch_tip, ran, merge = "1" * 40, "2" * 40, "a" * 40, "b" * 40, "c" * 40, "d" * 40

    def world():
        return {"trees": {ran: tree, merge: tree}, "parents": {ran: [main_tip, branch_tip], merge: [main_tip, branch_tip]}, "changed": ["src/A.cs"], "since": [],
                "run": {"path": WORKFLOW, "event": "workflow_dispatch", "status": "completed", "conclusion": "success", "head_sha": ran, "run_attempt": 1,
                        "repository": {"full_name": "o/r"}, "head_repository": {"full_name": "o/r"}},
                "jobs": [{"name": name, "status": "completed", "conclusion": "success", "head_sha": ran, "run_id": 1234567,
                          "labels": ["windows-11-arm"], "steps": [{"name": "s", "conclusion": "success"}]} for name in ("harnesses (windows-11-arm, a)", "whole", "docs")],
                "workflow": "jobs:\n  harnesses:\n    strategy:\n      matrix:\n        os: [windows-11-arm]\n        group: [a]   # one\n  docs:\n    steps: []\n"
                + ci_whole_run.WHOLE_JOB, "count": None}

    def ask(change, run_id="1234567", reader=""):
        w = world()
        change(w)

        def fake_git(*words):
            if words[0] == "remote":
                return ["https://github.com/o/r.git"]
            if words[0] == "rev-parse":
                return [w["trees"][words[1].removesuffix("^{tree}")]]
            if words[0] == "rev-list":
                return [words[-1], *w["parents"][words[-1]]]
            if words[2] == main_tip:
                return w["changed"]
            return w["since"] if words[3] == merge else []

        def fake_api(path):
            if w["run"] is None:
                raise No("GitHub gave no answer")
            return {"total_count": w["count"] or len(w["jobs"]), "jobs": w["jobs"]} if "/jobs?" in path else w["run"]

        try:
            return judge(run_id, merge, fake_git, fake_api, lambda name: w["workflow"], reader)
        except No as reason:
            return "NO " + str(reason)

    def put(*keys, value):
        def change(w):
            for key in keys[:-1]:
                w = w[key]
            w[keys[-1]] = value
        return change

    rows = [
        ("the exact merge", ask(lambda w: None), "HOSTED-RUN 1234567 attempt 1 of cccccccccccc"),
        ("another tree", ask(put("trees", ran, value=other)), "NO run 1234567 is of cccccccc, which has another tree"),
        ("main has moved", ask(put("parents", ran, value=[other, branch_tip])), "NO cccccccc and the merge"),
        ("no merge commit", ask(put("parents", merge, value=[main_tip])), "NO cccccccc and the merge"),
        ("a pending run", ask(put("run", "status", value="in_progress")), "NO run 1234567 has status in_progress"),
        ("a red run", ask(put("run", "conclusion", value="failure")), "NO run 1234567 has conclusion failure"),
        ("a cancelled run", ask(put("run", "conclusion", value="cancelled")), "NO run 1234567 has conclusion cancelled"),
        ("another workflow", ask(put("run", "path", value=".github/workflows/x.yml")), "NO run 1234567 has path"),
        ("a pull request", ask(put("run", "event", value="pull_request")), "NO run 1234567 has event pull_request"),
        ("a fork", ask(put("run", "head_repository", "full_name", value="x/r")), "NO run 1234567 is not of o/r alone"),
        ("a skipped job", ask(put("jobs", 0, "conclusion", value="skipped")), "NO job harnesses (windows-11-arm, a) is completed, skipped"),
        ("a job of another commit", ask(put("jobs", 0, "head_sha", value=other)), "NO job harnesses (windows-11-arm, a)"),
        ("a job of another run", ask(put("jobs", 0, "run_id", value=7654321)), "NO job harnesses (windows-11-arm, a) is completed, success, of run 7654321"),
        ("a job on another machine than its name", ask(put("jobs", 0, "labels", value=["windows-latest"])), "NO job harnesses (windows-11-arm, a) ran on ['windows-latest']"),
        ("a skipped step of `whole`", ask(put("jobs", 1, "steps", 0, "conclusion", value="skipped")), "NO the steps of `whole` ended ['skipped']"),
        ("a `whole` without steps", ask(put("jobs", 1, "steps", value=[])), "NO the steps of `whole` ended []"),
        ("a `whole` with a line more", ask(lambda w: w.update(workflow=w["workflow"] + "        if: false\n")), "NO tests.yml has no job `whole` that is WHOLE_JOB"),
        ("no job `whole`", ask(lambda w: w["jobs"].pop(1)), "NO the workflow of the merge has jobs that run 1234567 lacks: ['whole']"),
        ("only the job `whole`", ask(lambda w: w.update(jobs=w["jobs"][1:2])), "NO the workflow of the merge has jobs that run 1234567 lacks: ['docs', 'harnesses (windows-11-arm, a)']"),
        ("a job that the workflow does not have", ask(lambda w: w["jobs"].append({**w["jobs"][2], "name": "more"})), "NO run 1234567 has jobs that the workflow of the merge lacks: ['more']"),
        ("a job twice", ask(lambda w: w["jobs"].append(w["jobs"][2])), "NO run 1234567 has jobs that the workflow of the merge lacks: ['docs']"),
        ("a matrix that cannot be read", ask(lambda w: w.update(workflow=w["workflow"].replace("        group: [a]", "        include:\n          - group: a"))),
         "NO the jobs of tests.yml cannot be named"),
        ("no job at all", ask(put("jobs", value=[])), "NO run 1234567 has 0 jobs"),
        ("more jobs than were read", ask(put("count", value=120)), "NO run 1234567 has 120 jobs, and 3 were read"),
        ("GitHub does not answer", ask(put("run", value=None)), "NO GitHub gave no answer"),
        ("no id", ask(lambda w: None, run_id="latest"), "NO 'latest' is no run id"),
        ("a branch that changes its proof", ask(put("changed", value=[WORKFLOW])), "NO the branch changes what proves it"),
        ("a branch that changes the selector of the laptop's checks", ask(put("changed", value=["tests/Shared/LaptopChecks.cs"])), "NO the branch changes what proves it"),
        ("a branch that changes the join tool", ask(put("changed", value=["docs/ai-forward-pack/scripts/conductor-join.py"])), "NO the branch changes what proves it"),
        ("a branch that changes the list of modes", ask(put("changed", value=["tests/CfdWorkbench.Desktop.Tests/WorkbenchTests.cs"])), "NO the branch changes what proves it"),
        ("such a branch, read", ask(put("changed", value=[WORKFLOW]), reader="A. Reader, abcdef123"), "HOSTED-RUN 1234567"),
        ("a reader without the commit that was read", ask(put("changed", value=[WORKFLOW]), reader="A. Reader"), "NO CFDW_HOSTED_PROOF_READ is 'A. Reader'"),
        ("a commit without a reader", ask(put("changed", value=[WORKFLOW]), reader="abcdef123"), "NO CFDW_HOSTED_PROOF_READ is 'abcdef123'"),
        ("a proof that the merge holds otherwise than it was read", ask(lambda w: w.update(changed=[WORKFLOW], since=[WORKFLOW]), reader="A. Reader, abcdef123"), "NO .github/workflows/tests.yml is not in the merge as it was at abcdef123"),
    ]
    def noted(attempt, answers):
        def fake_api(path):
            key = next(key for key in answers if key in path)
            if answers[key] is None:
                raise No("GitHub gave no answer")
            return answers[key]
        return "; ".join(notes("1234567", attempt, [{"name": "whole", "id": 9}], lambda *_: ["https://github.com/o/r.git"], fake_api))

    first = {"jobs": [{"name": "a", "conclusion": "success"}, {"name": "b", "conclusion": "failure"}, {"name": "whole", "conclusion": "skipped"}]}
    slow = [{"message": "SLOW --a 130 s on x: over the 120 s of the laptop"}, {"message": "Node.js 20 is deprecated"}]
    rows += [
        ("a run that was started again names what was red before", noted(2, {"attempts/1/": first, "check-runs/9/": []}), "attempt 1 was not green: b failure, whole skipped"),
        ("the slow suites", noted(1, {"check-runs/9/": slow}) + ".", "SLOW --a 130 s on x: over the 120 s of the laptop."),
        ("each of many slow suites", noted(1, {"check-runs/9/": [{"message": "SLOW " + ", ".join(f"--suite-{n} --part={n}/48 130.0 s on windows-latest" for n in range(40)) + ": the end"}]})[-40:], "-39 --part=39/48 130.0 s on windows-latest: the end"[-40:]),
        ("the slow suites of an attempt before, too", noted(2, {"attempts/1/": {"jobs": [{"name": "whole", "id": 8, "conclusion": "success"}]}, "check-runs/8/": slow, "check-runs/9/": []}),
         "attempt 1: 1 jobs, none red; attempt 1: SLOW --a 130 s on x"),
        ("a first attempt with no slow suite has nothing to say", noted(1, {"check-runs/9/": []}) + ".", "."),
        ("no answer is said", noted(2, {"attempts/1/": None, "check-runs/9/": None}), "attempt 1 was not read, or not its slow suites; its slow suites were not read"),
    ]
    red = [(label, got, wanted) for label, got, wanted in rows if not got.startswith(wanted)]
    for label, got, wanted in red:
        print(f"hosted run self-test: {label}: wanted {wanted!r}, got {got!r}")
    real = expected_jobs((ROOT / WORKFLOW).read_text(encoding="utf-8"))
    if len(real) != 16 or "desktop (windows-11-arm, 4)" not in real or "harnesses (windows-latest, analysis-2/2)" not in real:
        print(f"hosted run self-test: the jobs of tests.yml were read as {real}")
        return 1
    red += command_problems()
    missing = [path for path in PROOF if not (ROOT / path).is_file()]
    if missing:
        print(f"hosted run self-test: PROOF names files that are not there: {missing}")
    print(f"hosted run self-test: {len(rows) + 4} rows, {len(red)} red")
    return 1 if red or missing else 0


def main(words=None, git=git, api=api, show=show):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter, allow_abbrev=False)
    parser.add_argument("--run", default="")
    parser.add_argument("--merge", default="HEAD")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(words)
    if args.self_test:
        return self_test()
    try:
        kept = []
        line = judge(args.run, git("rev-parse", "--verify", args.merge + "^{commit}")[0], git, api, show, os.environ.get("CFDW_HOSTED_PROOF_READ", ""), kept)
        for note in notes(args.run, int(line.split()[3]), kept, git, api):
            print("HOSTED-NOTE " + note)
        print(line)
    except No as reason:
        print(f"HOSTED-REFUSED {reason}")
        return 1
    return 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main())
