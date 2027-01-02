#!/usr/bin/env python3
"""A join takes by name what the hosted run of its exact tree has shown (Ruling 480 D1). docs/coordination/join-hosted.json names it.

  join_hosted.py <command...>   stands before each command of that list in `checks` of docs/coordination/join.json
  join_hosted.py --daily <dir>  runs each command of the list in this checkout and adds a line for each to <dir>/join-hosted-daily.tsv
                                (tools/desktop-daily.sh calls it, in its worktree of main, after the whole Desktop harness)
  join_hosted.py --text <commit>             exit 1 when the workflow of that merge does not fit its list (before a join moves main)
  join_hosted.py --remind <repo> [<today>]   says what the daily records of the last day with joins hold
  join_hosted.py --desktop-owed <repo>       exit 3 when the last daily Desktop run was red: the join runs that harness here
  join_hosted.py --self-test

Without CFDW_HOSTED_RUN the command runs here, and its exit status is the one of this tool. With CFDW_HOSTED_RUN=<run id>:
- it runs here all the same, with the reason in a line, when
  - the checkout has a change outside .agents/log/, so that it is not the tree that ran;
  - the last day with joins has no record of this command, or none of the whole Desktop harness, that holds its last join;
  - the last record of this command is red. Its green run here is then what lets the join go on;
  - one of the command's `programs`, or one of EVERY, is not as it was when the command last ran here (Ruling 480, the veto of the Test
    Architect): Linux can stay green on what is broken on Windows alone. What a command only reads as text (documents, C#, XAML) is no
    program: it has the same bytes on both (.gitattributes);
  - this is not the pinned Python.
  Such a run is a record too when the checkout is the commit: the next join compares with it.
- else it is taken, when all of this holds; if not, the join stops with the reason (exit 1). Nothing is run in the place of a refused run.
  - tools/check-hosted-run.py says yes to the run for HEAD: the same tree and parents, tests.yml, every job there and green;
  - the job `docs` in the workflow of the merge is, as a whole, docs_job(rows): the text that this tool holds. A step that may fail
    (`continue-on-error`), may be left out (`if`) or does something else has another text;
  - the step of this command is in that job once, and ended with success;
  - the one part that Windows has for itself passes here, for the two self-tests that have such a part (HERE): a .sh that fails stops
    the join, and a hung harness is ended with its children.
Each thing that was taken is named in the audit entry of the join (.tmp-readiness/hosted-took.txt, read by tools/join-ring.sh).
The records are files of the primary checkout, not in git, as desktop-daily.tsv is: a guard against forgetting, not against forging.
"""
from contextlib import redirect_stdout
from datetime import date, datetime
from fnmatch import fnmatchcase
from functools import lru_cache
import importlib.util
import io
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
LIST, CONTRACT = "docs/coordination/join-hosted.json", "docs/coordination/join.json"
WRAPPER = ["python3", "tools/join_hosted.py"]
TOOK, DAILY, DESKTOP_DAILY = "hosted-took.txt", "join-hosted-daily.tsv", "desktop-daily.tsv"
READINESS = "tools/readiness-ring.sh"
JOIN_TOOL = "docs/ai-forward-pack/scripts/conductor-join.py"
EVERY = (".gitattributes", ".python-version", "tools/ensure-python.sh")   # a program of every command
LIMIT_S = 1800   # one command of the daily run; the longest took 270 s
DOCS_HEAD = """  docs:   # each step is a row of docs/coordination/join-hosted.json; tools/join_hosted.py holds this text
    runs-on: ubuntu-latest
    timeout-minutes: 10
    steps:
      - uses: actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683 # v4.2.2
        with:
          persist-credentials: false
          fetch-depth: 0
      - uses: actions/setup-python@v5
        with:
          python-version-file: .python-version
      - name: Python packages the cases validator needs
        run: python3 -m pip install --quiet jsonschema pyyaml
"""


def load(path):
    spec = importlib.util.spec_from_file_location(Path(path).stem.replace("-", "_"), ROOT / path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


hosted = load("tools/check-hosted-run.py")
No = hosted.No


def git(root, *words):
    done = subprocess.run(["git", "-C", str(root), *words], capture_output=True, encoding="utf-8", errors="replace", timeout=60, check=False)
    return done.returncode, done.stdout


def read_rows(text):
    return json.loads(text)["rows"]


def docs_job(rows, head=DOCS_HEAD):
    return head + "".join(f"      - name: {row['step']}\n        run: {'bash ' if row['command'][0].endswith('.sh') else ''}{' '.join(row['command'])}\n" for row in rows)


def workflow_problem(text, rows, head=DOCS_HEAD):
    jobs = re.findall(r"^  docs:.*?(?=^ {0,2}[^ \n#]|\Z)", text, re.M | re.S)
    if [job.rstrip() for job in jobs] != [docs_job(rows, head).rstrip()]:
        return f"tests.yml has no job `docs` that is docs_job of {LIST} and nothing more, once"
    keys = [key for key in re.findall(r"^([^\s#][^:\n]*):", text, re.M)]
    if sorted(keys) != ["jobs", "name", "on", "permissions"]:
        return f"tests.yml has other keys than name, on, permissions and jobs, once each: {keys}; `env` or `defaults` can change what a step runs"
    return None


def shown(command, rows, jobs, workflow):
    """Raises No unless the run with these jobs, of this workflow text, has run the command with success."""
    mine = [row for row in rows if row["command"] == command]
    if len(mine) != 1:
        raise No(f"{LIST} of the merge has {len(mine)} rows for `{' '.join(command)}`")
    problem = workflow_problem(workflow, rows)
    if problem:
        raise No(problem)
    docs = [job for job in jobs if job.get("name") == "docs"]
    if len(docs) != 1:
        raise No(f"the run has {len(docs)} jobs `docs`")
    ended = [(step.get("status"), step.get("conclusion")) for step in docs[0].get("steps") or [] if step.get("name") == mine[0]["step"]]
    if ended != [("completed", "success")]:
        raise No(f"the step `{mine[0]['step']}` of the job `docs` ended {ended}, not once with success")
    return mine[0]["step"]


@lru_cache
def primary_of(root):
    code, common = git(root, "rev-parse", "--path-format=absolute", "--git-common-dir")
    if code:
        raise No(f"git cannot name the primary checkout of {root}")
    return Path(common.strip()).parent


@lru_cache
def last_join(root, today):
    """(commit, day) of the last join on main before today, or None."""
    code, text = git(root, "log", "--first-parent", "--grep=^chore(join):", "--date=format-local:%Y-%m-%d", "--format=%H %cd", "main")
    joins = [line.split() for line in text.splitlines()] if code == 0 else []
    return next(((commit, day) for commit, day in joins if day < today), None)


@lru_cache
def holds(root, later, commit):
    return git(root, "merge-base", "--is-ancestor", commit, later)[0] == 0


def records(root, name):
    """The lines of a daily record, by what they are about: {command: [(commit, green), ...]}, the oldest first. A line that cannot
    be read is a red of everything: what it would have said is not known."""
    path, found = primary_of(root) / ".tmp-readiness" / name, {}
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines() if path.is_file() else []:
        part = line.split("\t")
        if name == DESKTOP_DAILY:
            key, commit, green = "Desktop", part[1] if len(part) == 5 else "", part[2:3] == ["0"] and part[4:] == ["0"] and part[3].isdigit() and int(part[3]) > 0
        else:
            key, commit, green = part[2] if len(part) == 5 else "", part[1] if len(part) == 5 else "", part[3:4] == ["0"]
        found.setdefault(key, []).append((commit, green and len(part) == 5))
    return found


def daily_state(root, name, key, join):
    """green, red or missing. Red: the last record is red, of whatever commit. Missing: it does not hold the last join of that day."""
    lines = records(root, name)
    mine = lines.get(key, []) or []
    if "" in lines:
        return "red"
    if mine and not mine[-1][1]:
        return "red"
    if not mine or join is None or not holds(root, mine[-1][0], join[0]):
        return "missing"
    return "green"


def other_changes(root):
    code, text = git(root, "status", "--porcelain", "--untracked-files=all")
    return ["what git cannot say"] if code else [line[3:] for line in text.splitlines() if not line[3:].startswith(".agents/log/")]


def is_the_commit(root):
    return not other_changes(root)


@lru_cache
def differing(root, commit, head):
    code, text = git(root, "diff", "--name-only", "--no-renames", commit, head)
    if code:
        raise No(f"git cannot compare {head[:9]} with {commit[:9]}")
    return text.splitlines()


def programs_in(row, names):
    """Those of these files that are a program of the row; a `*` stands for folders too."""
    return [name for name in names if any(fnmatchcase(name, entry) or name.startswith(entry + "/") for entry in (*row["programs"], *EVERY))]


def must_run_here(root, command, today):
    """Why the command runs on the laptop although there is a hosted run, or None."""
    other = other_changes(root)
    if other:
        return f"the checkout is not the tree that ran, it changes {', '.join(other[:3])}"
    join = last_join(root, today)
    if join is None:
        return "no day with a join before today is known"
    if daily_state(root, DESKTOP_DAILY, "Desktop", join) == "missing":
        return f"no daily Desktop run holds the last join of {join[1]} ({join[0][:9]})"
    state = daily_state(root, DAILY, " ".join(command), join)
    if state == "missing":
        return f"no daily run of it holds the last join of {join[1]} ({join[0][:9]})"
    if state == "red":
        return "its last run on the laptop was red, so it must be green here"
    pin = (root / ".python-version").read_text(encoding="utf-8").strip()
    if pin != "%d.%d.%d" % sys.version_info[:3]:
        return f"this is not the pinned Python {pin}"
    ran = records(root, DAILY)[" ".join(command)][-1][0]
    mine = next(row for row in read_rows((root / LIST).read_text(encoding="utf-8")) if row["command"] == command)
    changed = programs_in(mine, differing(root, ran, git_words(root, "rev-parse", "HEAD")[0]))
    return f"since its last run on the laptop ({ran[:9]}) {', '.join(changed[:3])}{' and more' if len(changed) > 3 else ''} changed" if changed else None


def red_shell_stops(conductor=None):
    """Raises No unless a .sh of a join that ends with 7 stops the join tool of this checkout, on this machine, and one that ends with 0 does not."""
    conductor = conductor or load(JOIN_TOOL)
    with tempfile.TemporaryDirectory() as folder:
        for code, wanted in ((7, 4), (0, None)):
            script, got = Path(folder) / f"ends-{code}.sh", None
            script.write_text(f"#!/usr/bin/env bash\nexit {code}\n", encoding="utf-8", newline="\n")
            script.chmod(0o755)
            try:
                conductor.Join(Path(folder), dict(os.environ), log=lambda _: None).run(4, "probe", [str(script)])
            except SystemExit as stop:
                got = stop.code
            if got != wanted:
                raise No(f"on this machine a .sh that ends with {code} gives the join {got}, not {wanted}")


def hung_tree_ends():
    done = subprocess.run(resolved([READINESS, "--kill-part"]), cwd=ROOT, stdin=subprocess.DEVNULL, capture_output=True, encoding="utf-8", errors="replace", timeout=120, check=False)
    if done.returncode:
        raise No(f"`{READINESS} --kill-part` ends with {done.returncode} on this machine: {(done.stdout + done.stderr).strip()[-300:]}")


HERE = {JOIN_TOOL: red_shell_stops, READINESS: hung_tree_ends}


def record(folder, commit, command, code, seconds):
    line = "\t".join([datetime.now().astimezone().isoformat(timespec="seconds"), commit, " ".join(command), str(code), str(round(seconds))])
    with (folder / DAILY).open("a", encoding="utf-8", newline="\n") as file:
        file.write(line + "\n")
    return line


def take(root, command, run_id, api=None, show=None, reader=""):
    """The line of what was taken; raises No."""
    ask = (lambda *words: hosted.git(*words)) if root == ROOT else (lambda *words: git_words(root, *words))
    show = show or hosted.show
    head = ask("rev-parse", "HEAD")[0]
    kept = []
    line = hosted.judge(run_id, head, ask, api or hosted.api, show, reader, kept)
    for program in command:
        HERE.get(program, lambda: None)()
    step = shown(command, read_rows(show(f"{head}:{LIST}")), kept, show(f"{head}:{hosted.WORKFLOW}"))
    return head, f"HOSTED-TOOK {' '.join(command)} | docs / {step} | {line}"


def git_words(root, *words):
    code, text = git(root, *words)
    if code:
        raise No(f"git {' '.join(words)} failed")
    return text.split()


def resolved(command):
    conductor = load("docs/ai-forward-pack/scripts/conductor-join.py")   # the one place that finds bash on Windows
    return conductor._resolve_command(conductor._interp(command))


def check(root, command):
    if command not in [row["command"] for row in read_rows((root / LIST).read_text(encoding="utf-8"))]:
        print(f"HOSTED-REFUSED {LIST} has no row `{' '.join(command)}`")
        return 2
    run_id = os.environ.get("CFDW_HOSTED_RUN", "")
    if run_id:
        try:
            here = must_run_here(root, command, date.today().isoformat())
            if here is None:
                head, line = take(root, command, run_id, reader=os.environ.get("CFDW_HOSTED_PROOF_READ", ""))
                kept = root / ".tmp-readiness" / TOOK
                kept.parent.mkdir(exist_ok=True)
                with kept.open("a", encoding="utf-8", newline="\n") as file:
                    file.write(f"{head} {run_id} {' '.join(command)}\n")
                print(line)
                return 0
        except No as reason:
            print(f"HOSTED-REFUSED {' '.join(command)}: {reason}")
            return 1
        print(f"HOSTED-NOT-TAKEN {' '.join(command)}: {here}; it runs here", flush=True)
    began = time.monotonic()
    code = subprocess.run(resolved(command), cwd=root, check=False).returncode
    if run_id and is_the_commit(root):
        folder = primary_of(root) / ".tmp-readiness"
        folder.mkdir(exist_ok=True)
        record(folder, git_words(root, "rev-parse", "HEAD")[0], command, code, time.monotonic() - began)
    return code


def daily(root, folder, run=None, rows=None):
    rows = rows or read_rows((root / LIST).read_text(encoding="utf-8"))
    commit, red = git_words(root, "rev-parse", "HEAD")[0], 0
    env = {name: value for name, value in os.environ.items() if not name.startswith(("CFDW_", "CFD_"))}
    for number, row in enumerate(rows, 1):
        began = time.monotonic()
        with (folder / f"join-hosted-daily-{number}.log").open("w", encoding="utf-8") as log:
            try:
                code = (run or subprocess.run)(resolved(row["command"]), cwd=root, env=env, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT,
                                               timeout=LIMIT_S, check=False).returncode
            except subprocess.TimeoutExpired:
                code = 124
        line = record(folder, commit, row["command"], code, time.monotonic() - began)
        print(("DAILY-GREEN " if code == 0 else "DAILY-RED ") + line.replace("\t", " "), flush=True)
        red += code != 0
    print(f"DAILY-HOSTED {len(rows) - red} of {len(rows)} green at {commit[:12]}")
    return 1 if red else 0


def remind(root, today):
    join = last_join(root, today)
    if join is None:
        return f"DAILY-DESKTOP no join before {today}"
    words = {"green": f"{join[1]} has its whole Desktop run on the laptop",
             "red": "RED: the last daily Desktop run was red; the next join runs that harness here, and it must be green",
             "missing": f"MISSING: {join[1]} had joins (the last is {join[0][:12]}), and no whole Desktop run on this machine holds them: "
                        "joins take nothing from a hosted run until tools/desktop-daily.sh has run"}
    lines = ["DAILY-DESKTOP " + words[daily_state(root, DESKTOP_DAILY, "Desktop", join)]]
    path = root / LIST
    for row in read_rows(path.read_text(encoding="utf-8")) if path.is_file() else []:
        state = daily_state(root, DAILY, " ".join(row["command"]), join)
        if state != "green":
            lines.append(f"DAILY-HOSTED {state.upper()}: {' '.join(row['command'])}; the next join runs it here")
    return "\n".join(lines)


def programs_fit(row):
    """Its own script is a program of it, and each entry names something that is there."""
    own = next(word for word in row["command"] if word.endswith((".py", ".sh")))
    entries = row.get("programs") or []
    return all(any(ROOT.glob(entry)) for entry in entries) and own in programs_in({"programs": entries}, [own])


def text_problem(commit, show=None):
    """Does the workflow of this merge fit its own list and its own text of the job `docs`? The join asks before main moves."""
    show = show or hosted.show
    rows, head = read_rows(show(f"{commit}:{LIST}")), re.search(r'^DOCS_HEAD = """(.*?)^"""$', show(f"{commit}:tools/join_hosted.py"), re.M | re.S)
    return workflow_problem(show(f"{commit}:{hosted.WORKFLOW}"), rows, head[1]) if head else "tools/join_hosted.py of the merge has no DOCS_HEAD"


def live_problems(rows, contract, workflow):
    """What does not fit between the list, the contract of the join and the workflow, as they are in this checkout."""
    found = []
    wrapped = [command[len(WRAPPER):] for command in contract["checks"] if command[:len(WRAPPER)] == WRAPPER]
    commands = [row["command"] for row in rows]
    if sorted(wrapped) != sorted(commands):
        found.append(f"{CONTRACT} has join_hosted.py before {wrapped}, and {LIST} names {commands}")
    found += [f"{CONTRACT} runs `{' '.join(command)}` a second time without join_hosted.py" for command in commands if command in contract["checks"]]
    if len({row["step"] for row in rows}) != len(rows):
        found.append(f"{LIST} names a step twice")
    found += [f"{LIST}: `{' '.join(row['command'])}` has no `programs` with a file in each, or not its own script" for row in rows if not programs_fit(row)]
    found += [f"the gate `{' '.join(gate)}` has no row in {LIST}" for gate in contract["gates"] if gate not in commands]
    problem = workflow_problem(workflow, rows)
    return found + ([problem] if problem else [])


def self_test():
    for name in [name for name in os.environ if name.startswith(("CFDW_", "GIT_"))]:
        del os.environ[name]   # a join runs this in its own environment
    results = []

    def row(label, got, wanted):
        results.append((label, str(got), wanted, str(got).startswith(wanted)))

    def said(call, *words, **more):
        try:
            return call(*words, **more)
        except No as reason:
            return "NO " + str(reason)

    texts = {name: (ROOT / name).read_text(encoding="utf-8") for name in (LIST, CONTRACT, hosted.WORKFLOW, ".python-version", "tools/join_hosted.py")}
    rows, contract, workflow = read_rows(texts[LIST]), json.loads(texts[CONTRACT]), texts[hosted.WORKFLOW]
    row("the list, the contract and the workflow of this checkout fit", "; ".join(live_problems(rows, contract, workflow)) or "they fit", "they fit")
    row("a row that the join does not ask for", "; ".join(live_problems(rows, contract | {"checks": [one for one in contract["checks"] if one != [*WRAPPER, *rows[-1]["command"]]]}, workflow)), f"{CONTRACT} has join_hosted.py before")
    row("a command that also runs unwrapped", "; ".join(live_problems(rows, contract | {"checks": [*contract["checks"], rows[0]["command"]]}, workflow)), f"{CONTRACT} runs `")
    for fault, entries in (("without programs", []), ("without its own script", ["tools/check-docs.py"]), ("with a program that is not there", [*rows[-1]["programs"], "tools/gone.py"])):
        row(f"a row {fault}", "; ".join(live_problems([*rows[:-1], rows[-1] | {"programs": entries}], contract, workflow)), f"{LIST}: `{' '.join(rows[-1]['command'])}` has no `programs`")

    class Deaf:
        """The join tool, broken on this machine alone: a red .sh does not stop the join."""
        def __init__(self, *_, **__):
            pass

        def run(self, *_):
            pass

    row("here a red .sh stops the join, and a green one does not", said(red_shell_stops), "None")
    row("a join tool that a red .sh does not stop", said(red_shell_stops, type("Broken", (), {"Join": Deaf})), "NO on this machine a .sh that ends with 7 gives the join None, not 4")
    row("a gate that has no row", "; ".join(live_problems(rows, contract | {"gates": [["python3", "x.py"]]}, workflow)), "the gate `python3 x.py` has no row")

    def jobs():
        return [{"name": "docs", "steps": [{"name": "Set up job", "status": "completed", "conclusion": "success"},
                                           *({"name": one["step"], "status": "completed", "conclusion": "success"} for one in rows)]}, {"name": "whole", "steps": []}]

    # Each row, with each fault planted in its own step: a fault of another step does not hide that one.
    for number, one in enumerate(rows, 1):
        command, step, at = one["command"], one["step"], f"{rows.index(one) + 1}"
        text = docs_job([one])[len(DOCS_HEAD):]
        row(f"row {at}: shown", said(shown, command, rows, jobs(), workflow), step)
        for fault, change in (
            ("missing", lambda steps: steps.pop(number)), ("twice", lambda steps: steps.append(dict(steps[number]))),
            ("skipped", lambda steps: steps[number].update(conclusion="skipped")), ("red", lambda steps: steps[number].update(conclusion="failure")),
            ("cancelled", lambda steps: steps[number].update(conclusion="cancelled")), ("without an end", lambda steps: steps[number].update(status="in_progress", conclusion=None)),
        ):
            planted = jobs()
            change(planted[0]["steps"])
            row(f"row {at}: its step {fault}", said(shown, command, rows, planted, workflow), f"NO the step `{step}` of the job `docs` ended")
        for fault, changed in (("may fail", text + "        continue-on-error: true\n"), ("may be left out", text + "        if: false\n"), ("has a word more", text[:-1] + " --light\n"),
                               ("always ends well", text[:-1] + " || true\n"), ("is gone from the text", "")):
            row(f"row {at}: its step {fault}", said(shown, command, rows, jobs(), workflow.replace(text, changed)), "NO tests.yml has no job `docs` that is docs_job")
        row(f"row {at}: a command with one word more", said(shown, [*command, "-x"], rows, jobs(), workflow), f"NO {LIST} of the merge has 0 rows")
    first = rows[0]["command"]
    row("a row that is there twice", said(shown, first, [rows[0], *rows], jobs(), workflow), f"NO {LIST} of the merge has 2 rows")
    row("no job `docs`", said(shown, first, rows, jobs()[1:], workflow), "NO the run has 0 jobs `docs`")
    row("two jobs `docs`", said(shown, first, rows, [*jobs(), *jobs()], workflow), "NO the run has 2 jobs `docs`")
    row("a job `docs` that may fail", said(shown, first, rows, jobs(), workflow.replace("  docs:   #", "  docs:\n    continue-on-error: true   #")), "NO tests.yml has no job `docs`")
    row("an env for all jobs", said(shown, first, rows, jobs(), workflow.replace("\njobs:\n", "\nenv:\n  PYTHONPATH: x\njobs:\n")), "NO tests.yml has other keys")
    row("defaults for all jobs", said(shown, first, rows, jobs(), "defaults: {run: {shell: 'true {0}'}}\n" + workflow), "NO tests.yml has other keys")

    with tempfile.TemporaryDirectory() as scratch:
        root = Path(scratch) / "repo"
        root.mkdir()

        def do(*words, day="2030-01-03"):
            stamp = f"{day}T12:00:00"
            return subprocess.run(["git", "-C", str(root), "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "-c", "core.hooksPath=none", *words],
                                  capture_output=True, encoding="utf-8", check=True, env=os.environ | {"GIT_COMMITTER_DATE": stamp, "GIT_AUTHOR_DATE": stamp}).stdout.strip()

        def write(name, text):
            (root / name).parent.mkdir(parents=True, exist_ok=True)
            (root / name).write_text(text, encoding="utf-8", newline="\n")

        do("init", "-q", "-b", "main")
        do("remote", "add", "origin", "https://github.com/o/r.git")
        do("config", "core.autocrlf", "false")
        write(".gitignore", ".tmp-*\n")
        for name, text in texts.items():
            write(name, text)
        do("add", "-A")
        do("commit", "-qm", "base", day="2030-01-01")
        do("commit", "-q", "--allow-empty", "-m", "chore(join): early", day="2030-01-01")
        early = do("rev-parse", "HEAD")
        do("commit", "-q", "--allow-empty", "-m", "chore(join): one", day="2030-01-02")
        joined = do("rev-parse", "HEAD")
        do("checkout", "-qb", "side")
        write("src/A.cs", "x\n")
        do("add", "-A")
        do("commit", "-qm", "side")
        do("checkout", "-q", "main")
        do("merge", "-q", "--no-ff", "-m", "merge", "side")
        tree, parents = do("rev-parse", "HEAD^{tree}"), do("rev-list", "--parents", "-n", "1", "HEAD").split()[1:]
        ran = do("commit-tree", tree, "-p", parents[0], "-p", parents[1], "-m", "hosted")
        other_tree = do("commit-tree", joined + "^{tree}", "-p", parents[0], "-p", parents[1], "-m", "another tree")
        other_parents = do("commit-tree", tree, "-p", early, "-p", parents[1], "-m", "other parents")
        names = hosted.expected_jobs(workflow)

        def world(change=lambda run, jobs: None, commit=ran):
            run = {"path": hosted.WORKFLOW, "event": "workflow_dispatch", "status": "completed", "conclusion": "success", "head_sha": commit,
                   "repository": {"full_name": "o/r"}, "head_repository": {"full_name": "o/r"}}
            steps = {"docs": jobs()[0]["steps"]}
            listed = [{"name": name, "status": "completed", "conclusion": "success", "head_sha": commit, "run_id": 1234567, "steps": steps.get(name, [{"name": "s", "conclusion": "success"}]),
                       "labels": re.findall(r"\((windows-[\w-]+), ", name)} for name in names]
            change(run, listed)
            return lambda path: {"total_count": len(listed), "jobs": listed} if "/jobs?" in path else run

        shows = lru_cache(lambda name: git(root, "show", name)[1])

        def ask(api, command=first):
            got = said(take, root, command, "1234567", api, shows)
            return got if isinstance(got, str) else got[1]

        def docs(listed):
            return next(job for job in listed if job["name"] == "docs")

        row("the exact tree", ask(world()), f"HOSTED-TOOK {' '.join(first)} | docs / {rows[0]['step']} | HOSTED-RUN 1234567 attempt 1 of {ran[:12]}, tree {tree[:12]}")
        row("another tree with the same parents", ask(world(commit=other_tree)), f"NO run 1234567 is of {other_tree[:8]}, which has another tree")
        row("the same tree with other parents", ask(world(commit=other_parents)), f"NO {other_parents[:8]} and the merge")
        row("another workflow file", ask(world(lambda run, _: run.update(path=".github/workflows/focus.yml"))), "NO run 1234567 has path")
        row("the job `docs` missing", ask(world(lambda _, listed: listed.remove(docs(listed)))), "NO the workflow of the merge has jobs that run 1234567 lacks: ['docs']")
        for conclusion in ("skipped", "cancelled", "failure"):
            row(f"the job `docs` {conclusion}", ask(world(lambda _, listed, conclusion=conclusion: docs(listed).update(conclusion=conclusion))), f"NO job docs is completed, {conclusion}")
        row("another job red", ask(world(lambda _, listed: listed[0].update(conclusion="failure"))), "NO job harnesses")

        for part in HERE:
            mine, probe = next(one["command"] for one in rows if part in one["command"]), HERE[part]

            def deaf():
                raise No("the part of Windows is red here")

            row(f"the part that Windows has of {part}", ask(world(), mine), "HOSTED-TOOK")
            HERE[part] = deaf
            row("the same when it is red here", ask(world(), mine), "NO the part of Windows is red here")
            row("which another row does not ask", ask(world()), "HOSTED-TOOK")
            HERE[part] = probe
        row("the text of the job `docs` of the merge", said(text_problem, "HEAD", shows), "None")
        bent = {f"HEAD:{hosted.WORKFLOW}": workflow.replace("      - name: Event subscribers\n", "      - name: Event subscribers\n        continue-on-error: true\n")}
        row("a step of it that may fail", said(text_problem, "HEAD", lambda name: bent.get(name) or shows(name)), "tests.yml has no job `docs` that is docs_job")

        # The daily records, read by the join.
        def desktop(commit, result="0\t9\t0"):
            return f"t\t{commit}\t{result}\n"

        def line(commit, code=0, command=first):
            return f"t\t{commit}\t{' '.join(command)}\t{code}\t5\n"

        def here(rows_text, desktop_text, today="2030-01-03"):
            write(".tmp-readiness/" + DAILY, rows_text)
            write(".tmp-readiness/" + DESKTOP_DAILY, desktop_text)
            return must_run_here(root, first, today)

        row("no daily record at all", must_run_here(root, first, "2030-01-03"), "no daily Desktop run holds the last join of 2030-01-02")

        # Each row, with a change in each of its programs: Linux has shown it green, and it runs here all the same.
        good = desktop(joined)
        write(".tmp-readiness/" + DESKTOP_DAILY, good)
        write(".tmp-readiness/" + DAILY, "".join(line(joined, command=one["command"]) for one in rows))
        merged, now = do("rev-parse", "HEAD"), "2030-01-03"
        for one in rows:
            row(f"no program of {' '.join(one['command'][:2])} changed", must_run_here(root, one["command"], now), "None")
        for one in rows:
            for entry in (*one["programs"], *EVERY):
                name = entry.replace("*", "zz") if Path(entry).suffix or entry in EVERY else entry + "/deep/zz.txt"
                row(f"{name} is a program of {' '.join(one['command'][:2])}", programs_in(one, ["docs/a.md", name, "src/A.cs"]), str([name]))
            row(f"documents and source are no program of {' '.join(one['command'][:2])}", programs_in(one, ["docs/a.md", "src/A.cs", "toolsx/a.sh"]), "[]")
        own = {" ".join(one["command"]): next(word for word in one["command"] if word.endswith((".py", ".sh"))) for one in rows}
        for name in own.values():
            write(name, texts.get(name, "") + "# changed\n")
        do("add", "-A")
        do("commit", "-qm", "each of them changed")
        for one in rows:
            got = must_run_here(root, one["command"], now)
            row(f"the merge changes {own[' '.join(one['command'])]}", str(got).startswith(f"since its last run on the laptop ({joined[:9]}) ") and own[" ".join(one["command"])] in programs_in(one, differing(root, joined, do("rev-parse", "HEAD"))), "True")
        do("reset", "-q", "--hard", merged)
        write(".python-version", "3.1.4\n")
        do("commit", "-qam", "another pin")
        row("another Python than the pin", must_run_here(root, first, now), "this is not the pinned Python 3.1.4")
        do("reset", "-q", "--hard", merged)
        row("both records hold the last join", here(line(joined), good), "None")
        row("no daily Desktop run", here(line(joined), ""), "no daily Desktop run holds")
        row("no daily run of this command", here(line(joined, command=rows[1]["command"]), good), "no daily run of it holds the last join of 2030-01-02")
        row("a daily run before the last join of the day", here(line(early), good), "no daily run of it holds")
        row("a Desktop run before the last join of the day", here(line(joined), desktop(early)), "no daily Desktop run holds")
        row("a red daily run", here(line(joined, 1), good), "its last run on the laptop was red")
        row("a red one after a green one", here(line(joined) + line(joined, 1), good), "its last run on the laptop was red")
        row("a green one after a red one", here(line(joined, 1) + line(joined), good), "None")
        row("a red one of an older day stays red", here(line(early, 1), good), "its last run on the laptop was red")
        row("a line that cannot be read", here(line(joined) + "broken\n", good), "its last run on the laptop was red")
        row("no day with a join", here(line(joined), good, "2030-01-01"), "no day with a join before today")
        here(line(joined), desktop(joined, "1\t9\t1"))
        row("a red Desktop run does not hold back the rows: the join runs Desktop itself", must_run_here(root, first, "2030-01-03"), "None")
        row("and the reminder says so", remind(root, "2030-01-03"), "DAILY-DESKTOP RED")
        here(line(joined), good)
        write(".agents/log/x.jsonl", "{}\n")
        row("a session log is no change", must_run_here(root, first, "2030-01-03"), "None")
        write("src/B.cs", "x\n")
        row("a new file is", must_run_here(root, first, "2030-01-03"), "the checkout is not the tree that ran, it changes src/B.cs")
        (root / "src/B.cs").unlink()
        write("src/A.cs", "y\n")
        row("a changed file is", must_run_here(root, first, "2030-01-03"), "the checkout is not the tree that ran, it changes src/A.cs")
        do("commit", "-qam", "a mend on the merge")
        row("a commit after the merge", ask(world()), f"NO run 1234567 is of {ran[:8]}, which has another tree")

        # A run in a join is a record too, when the checkout is the commit.
        fine, bad_one = ["git", "diff", "--quiet", "HEAD", "HEAD"], ["git", "diff", "--quiet", "HEAD^1", "HEAD"]
        write(LIST, json.dumps({"rows": [{"command": one, "step": "s", "programs": ["src"]} for one in (fine, bad_one)]}))
        do("commit", "-qam", "a list of two")
        os.environ["CFDW_HOSTED_RUN"] = "1234567"
        for label, command, dirty, wanted in (("green", fine, False, [(do("rev-parse", "HEAD"), True)]), ("red", bad_one, False, [(do("rev-parse", "HEAD"), False)]), ("of a changed checkout", fine, True, [])):
            here("", good)
            if dirty:
                write("src/A.cs", "z\n")
            with redirect_stdout(io.StringIO()):
                ended = check(root, command)
            row(f"a run in a join that was {label}", (ended == 0, records(root, DAILY).get(" ".join(command), [])), str((command == fine, wanted)))
        del os.environ["CFDW_HOSTED_RUN"]
        do("checkout", "-q", "--", "src/A.cs")

        # The daily run writes what the join reads.
        folder = root / ".tmp-readiness"
        (folder / DAILY).unlink()

        def fake(words, **_):
            return subprocess.CompletedProcess(words, 3 if "--skip" in words else 0)

        with redirect_stdout(io.StringIO()):
            code = daily(root, folder, fake, rows)
        row("a daily run with one red command is red", code, "1")
        states = [daily_state(root, DAILY, " ".join(one["command"]), (joined, "")) for one in rows]
        row("and each command has its own line", states, str(["green", "red", *["green"] * (len(rows) - 2)]))

    bad = [result for result in results if not result[3]]
    for label, got, wanted, _ in bad:
        print(f"join-hosted self-test: {label}: wanted {wanted!r}, got {got[:400]!r}")
    print(f"join-hosted self-test: {len(results)} rows, {len(bad)} red")
    return 1 if bad else 0


def main(words):
    if words == ["--self-test"]:
        return self_test()
    if len(words) == 2 and words[0] == "--daily":
        return daily(ROOT, Path(words[1]).resolve())
    if len(words) == 2 and words[0] == "--text":
        try:
            problem = text_problem(words[1])
        except No as reason:
            problem = str(reason)
        print(f"HOSTED-REFUSED {problem}" if problem else "HOSTED-TEXT the job `docs` of the merge is the text of its list")
        return 1 if problem else 0
    if words[:1] == ["--remind"] and len(words) in (2, 3):
        print(remind(Path(words[1]), words[2] if len(words) == 3 else date.today().isoformat()))
        return 0
    if len(words) == 2 and words[0] == "--desktop-owed":
        owed = daily_state(Path(words[1]), DESKTOP_DAILY, "Desktop", None) == "red"
        print("DESKTOP-OWED the last daily Desktop run was red, so that harness must be green here" if owed else "DESKTOP-OWED nothing")
        return 3 if owed else 0
    if not words or words[0].startswith("-"):
        print(__doc__)
        return 64
    return check(ROOT, words)


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main(sys.argv[1:]))
