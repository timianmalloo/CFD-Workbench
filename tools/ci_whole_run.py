"""The jobs of tests.yml are together the whole run, by what they ran and not by what they were asked to run (GV r3i).

  collect <folder> <seconds>   in each harness job: writes checks.json from the harness logs under .tmp-tests
  verify <folder>              in the job `whole`: reads the checks.json of every job, one folder for each, named checks-<os>-<index>
  workflow                     tests.yml still has the job `whole` as WHOLE_JOB holds it (check-docs runs this in another job)
  --self-test

On each platform verify wants Core, Cli and the Python tests once, each part k/n of Analysis once, at least one check in each
Analysis group, and no check name twice in one project. Of Desktop it wants each mode of the harness once and green, each part
of a suite with one count of checks, and exactly the timed checks of tests/laptop-checks.txt left to the laptop. It prints the time of each job. The job limit is 45 minutes, so a job
that creeps from 20 to 40 minutes stays green: over SLOW_S it prints a warning, and only a person acts on it. A harness that
hangs is seen only at the limit.

Each checks.json names its run, attempt and commit, and verify takes only those of its own run and commit. Allowed is an earlier
attempt of the same run: when only the failed jobs are started again, the good jobs keep what they said. That is safe, because
one run has one commit, and a job that ran in two attempts replaces its file (overwrite in tests.yml).

A plain xunit test stands in no harness log. So a job also says how many tests dotnet test counted beside the harness, and verify wants
the same number on both platforms. A plain test that is lost on both is not seen. The hosted Desktop jobs start the harness itself, so
the Desktop project may have no plain test (tests/test_laptop_checks.py).

Each checks.json also names the processor of the machine and of each test process, as they say it themselves. The name of the
platform comes from the matrix, and `runs-on` can be something else.

Only a reader sees these: a change of WHOLE_JOB and of tests.yml together, an `env:` for the whole workflow, and a second
workflow with the same name.
"""
from collections import Counter
import json
import os
from pathlib import Path
import platform as host
import re
import sys
import tempfile

import ci_desktop

ROOT = Path(__file__).resolve().parents[1]
PLATFORMS = {"windows-latest": "x64", "windows-11-arm": "arm64"}
SLOW_S = 30 * 60
SLOW_MODE_S = 85   # one hosted machine took up to 1.8 times as long as another for the same checks; run 52970238483 lost a suite so
WHOLE_JOB = """  whole:   # the harness jobs are together the whole run; tools/ci_whole_run.py checks this text too
    needs: [harnesses, desktop]
    if: always()
    runs-on: ubuntu-latest
    timeout-minutes: 5
    steps:
      - uses: actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683 # v4.2.2
        with:
          persist-credentials: false
      - uses: actions/download-artifact@d3f86a106a0bac45b974a628896c90dbdf5c8093 # v4.3.0
        with:
          pattern: checks-*
          path: checks
      - name: Every check of the whole run ran once on each platform
        run: test "${{ needs.harnesses.result }} ${{ needs.desktop.result }}" = "success success" && python3 tools/ci_whole_run.py verify checks
"""


def read_harness(text):
    """The names, the part and the groups without a check of one harness log."""
    names, failed, part, empty, since = [], [], None, [], 0
    for line in text.splitlines():
        found = re.match(r"(PASS|FAIL|SKIP) (\S+)", line)
        if found:
            names.append(found[2])
            if found[1] == "FAIL":
                failed.append(found[2])
            since += 1
        elif line.startswith("GROUP "):
            if since == 0:
                empty.append(line.split(" ")[1])
            since = 0
        elif found := re.match(r"PARTITION (\d+)/(\d+) of ", line):
            part = [int(found[1]), int(found[2])]
    return {"names": names, "failed": failed, "part": part, "empty": empty}


def plain_tests(harness, text):
    """How many tests `dotnet test` counted beside the harness: each name of its log is one test, and its exit status is one more."""
    plain = re.sub(r"\x1b\[[0-9;]*[A-Za-z]", "", text)
    total = re.findall(r"^\s*(?:Test summary: )?total: *(\d+)", plain, re.M)
    return int(total[-1]) - len(set(harness["names"])) - 1 if total else None


def processor(name):
    return {"amd64": "x64", "x86_64": "x64", "x64": "x64", "arm64": "arm64", "aarch64": "arm64"}.get((name or "").lower())


def collect(logs, out, seconds, this):
    result = {"seconds": seconds, "source": this, "arch": {"machine": processor(host.machine())}, "projects": {}, "python": 0}
    for project in ("Core", "Analysis", "Cli"):
        log = logs / f"{project}-harness.log"
        if log.is_file():
            result["projects"][project] = read_harness(log.read_text(encoding="utf-8", errors="replace"))
            # dotnet test names the processor of the test process: "Running tests from ....dll (net10.0|arm64)".
            said = logs / f"{project}.log"
            text = said.read_text(encoding="utf-8", errors="replace") if said.is_file() else ""
            result["projects"][project]["plain"] = plain_tests(result["projects"][project], text)
            ran = re.search(r"\(net[\d.]+\|(\w+)\)", text)
            result["arch"][project] = processor(ran[1]) if ran else None
    log = logs / "python-unittest.log"
    if log.is_file():
        ran = re.search(r"^Ran (\d+) tests? in", log.read_text(encoding="utf-8", errors="replace"), re.M)
        result["python"] = int(ran[1]) if ran else 0
    out.mkdir(parents=True, exist_ok=True)
    (out / "checks.json").write_text(json.dumps(result), encoding="utf-8", newline="\n")


def this_run():
    return {"run": os.environ.get("GITHUB_RUN_ID"), "attempt": int(os.environ.get("GITHUB_RUN_ATTEMPT", 0)), "commit": os.environ.get("GITHUB_SHA")}


def left_to_the_laptop():
    rows = [[field.strip() for field in line.split("|")] for line in (ROOT / "tests/laptop-checks.txt").read_text(encoding="utf-8").splitlines()
            if line.strip() and not line.startswith("#")]
    return sorted(name for project, _, name, kind in rows if project == "Desktop" and kind in ("timed", "drag"))


def desktop_problems(platform, ran, modes, left, scale):
    """The list of modes is read from the tree that ran, so it can lack what the run lacks. The parts and the scale lines are
    asked for beside it, as the parent process of the harness does on the laptop (WorkbenchTests.cs)."""
    found = []
    count = Counter(one["mode"] for one in ran)
    wrong = sorted(set(modes) ^ set(count)) + [mode for mode, times in count.items() if times > 1]
    if wrong:
        found.append(f"{platform}: Desktop modes not run once: {', '.join(wrong[:10])}")
    red = [one["mode"] for one in ran if one["red"]]
    if red:
        found.append(f"{platform}: red Desktop modes: {', '.join(red)}")
    parts, counts = {}, {}
    for one in ran:
        asked = re.search(r"^(\S+) --part=(\d+)/(\d+)$", one["mode"])
        if asked:
            parts.setdefault(asked[1], []).append((int(asked[2]), int(asked[3])))
            counts.setdefault(asked[1], set()).add(one["partition"][2] if one["partition"] and one["partition"][:2] == [int(asked[2]), int(asked[3])] else None)
    lost = sorted(suite for suite, seen in parts.items() if sorted(seen) != [(k, len(seen)) for k in range(1, len(seen) + 1)])
    if lost:
        found.append(f"{platform}: these Desktop suites do not have each part of n once: {', '.join(lost)}")
    unscaled = sorted(base for base in scale if {one["scale"] for one in ran if one["mode"].split(" ")[0] == base} != {True})
    if unscaled:
        found.append(f"{platform}: Desktop modes that did not run, or printed no scale line: {', '.join(unscaled)}")
    split = sorted(suite for suite, seen in counts.items() if len(seen) != 1 or None in seen)
    if split:
        found.append(f"{platform}: the parts of these Desktop suites do not agree: {', '.join(split)}")
    skipped = sorted(name for one in ran for name in one["left"])
    if skipped != left:
        found.append(f"{platform}: left to the laptop: {skipped}, and the list has {left}")
    twice = sorted(name for name, times in Counter(name for one in ran for name in one["names"]).items() if times > 1)
    if twice:
        found.append(f"{platform}: Desktop has a check name twice: {', '.join(twice[:10])}")
    return found


def problems(jobs, this, modes, left, scale):
    """jobs: (platform, result of collect). What is missing from the whole run, or stands in it twice."""
    found = []
    for platform, job in jobs:
        source = job.get("source") or {}
        if not this["run"] or not this["commit"] or source.get("run") != this["run"] or source.get("commit") != this["commit"] \
                or not 1 <= source.get("attempt", 0) <= this["attempt"]:
            found.append(f"{platform}: a job of run {source.get('run')}, attempt {source.get('attempt')}, commit {source.get('commit')}; "
                         f"this is run {this['run']}, attempt {this['attempt']}, commit {this['commit']}")
    for platform, wanted in PLATFORMS.items():
        mine = [job for where, job in jobs if where == platform]
        for job in mine:
            seen = {name: job.get("arch", {}).get(name) for name in ("machine", *job["projects"], *(["Desktop"] if job.get("desktop") else []))}
            if set(seen.values()) != {wanted}:
                found.append(f"{platform}: a job ran on {' and '.join(sorted(map(str, set(seen.values()) - {None}))) or 'nothing that it names'}, not {wanted}")
        for project in ("Core", "Cli"):
            ran = [job["projects"][project] for job in mine if project in job["projects"]]
            if len(ran) != 1 or not ran[0]["names"]:
                found.append(f"{platform}: {project} ran in {len(ran)} jobs, or without a check")
        python = [job["python"] for job in mine if job["python"]]
        if len(python) != 1:
            found.append(f"{platform}: the Python tests ran in {len(python)} jobs")
        parts = sorted(tuple(job["projects"]["Analysis"]["part"] or (1, 1)) for job in mine if "Analysis" in job["projects"])
        if not parts or parts != [(k, len(parts)) for k in range(1, len(parts) + 1)]:
            found.append(f"{platform}: the parts of Analysis are {parts}, not each of n once")
        for one in (job["projects"]["Analysis"] for job in mine if "Analysis" in job["projects"]):
            if not one["names"]:
                found.append(f"{platform}: Analysis {'/'.join(map(str, one['part'] or ['whole']))} ran without a check")
        for project in ("Core", "Analysis", "Cli"):
            ran = [job["projects"][project] for job in mine if project in job["projects"]]
            twice = sorted(name for name, count in Counter(name for one in ran for name in one["names"]).items() if count > 1)
            if twice:
                found.append(f"{platform}: {project} has a check name twice: {', '.join(twice[:10])}")
            for one in ran:
                if one["failed"]:
                    found.append(f"{platform}: {project} has failed checks: {', '.join(one['failed'][:10])}")
                if one["empty"]:
                    found.append(f"{platform}: {project} groups without a check: {', '.join(one['empty'])}")
            if any(one.get("plain") is None or one["plain"] < 0 for one in ran):
                found.append(f"{platform}: {project} does not say how many plain xunit tests ran")
        found += desktop_problems(platform, [one for job in mine for one in job.get("desktop", [])], modes, left, scale)
    for project in ("Core", "Analysis", "Cli"):
        plain = {platform: sorted(job["projects"][project].get("plain") or 0 for where, job in jobs if where == platform and project in job["projects"]) for platform in PLATFORMS}
        if len(set(map(tuple, plain.values()))) != 1:
            found.append(f"{project} ran another number of plain xunit tests on each platform: {plain}")
    return found


def slow_modes(platform, ran):
    return [f"::warning::{platform}: {one['mode']} took {one['seconds']} s; at {ci_desktop.CHILD_LIMIT_S} s it is stopped. Cut the suite in more parts, or its longest check"
            for one in ran if one["seconds"] > SLOW_MODE_S]


def slow_line(ran):
    """One warning, first of all, because GitHub keeps ten of a step: tools/check-hosted-run.py hands it to the audit entry of the join."""
    slow = [f"{one['mode']} {one['seconds']} s on {platform}" for platform, one in ran if one["seconds"] > ci_desktop.LAPTOP_LIMIT_S]
    return [f"::warning::SLOW {', '.join(slow)}: over the {ci_desktop.LAPTOP_LIMIT_S} s of the laptop"] if slow else []


def verify(folder):
    jobs = []
    for path in sorted(folder.glob("checks-*/checks.json")):
        platform = re.fullmatch(r"checks-(.+)-\d+", path.parent.name)
        jobs.append((platform[1] if platform else "?", json.loads(path.read_text(encoding="utf-8"))))
    for line in slow_line([(platform, one) for platform, job in jobs for one in job.get("desktop", [])]):
        print(line)
    for platform, job in jobs:
        what = [f"{project}{' %d/%d' % tuple(one['part']) if one['part'] else ''} {len(one['names'])} checks" for project, one in job["projects"].items()]
        what += [f"Desktop {len(job['desktop'])} modes, {sum(len(one['names']) for one in job['desktop'])} checks"] if job.get("desktop") else []
        print(f"JOB-TIME {platform} {job['seconds']} s: {', '.join(what)}{', Python ' + str(job['python']) if job['python'] else ''}")
        if job["seconds"] > SLOW_S:
            print(f"::warning::{platform}: a harness job took {job['seconds']} s, over {SLOW_S} s")
        for line in slow_modes(platform, job.get("desktop", [])):
            print(line)
    suites, tail = ci_desktop.all_modes()
    found = problems(jobs, this_run(), [ci_desktop.BEFORE, *suites, *tail], left_to_the_laptop(), ci_desktop.scale_modes())
    for line in found:
        print("WHOLE-RUN " + line)
    print(f"whole run: {len(jobs)} jobs, {len(found)} problems")
    return 1 if found else 0


def workflow_problem(text):
    """The complete job, from its name to the next job, is WHOLE_JOB: a line added at its end counts too."""
    jobs = re.findall(r"^  whole:.*?(?=^ {0,2}[^ \n#]|\Z)", text, re.M | re.S)
    if [job.rstrip() for job in jobs] != [WHOLE_JOB.rstrip()] or len(re.findall(r"^jobs:", text, re.M)) != 1:
        return "tests.yml has no job `whole` that is WHOLE_JOB and nothing more, once"
    if re.search(r"^(?:defaults|\"defaults\"|'defaults')\s*:", text, re.M):
        return "tests.yml sets `defaults` for all jobs, which can change what `whole` runs"
    return None


def self_test():
    def harness(names, part=None, empty=()):
        return {"names": list(names), "failed": [], "part": part, "empty": list(empty), "plain": 2}

    def mode(name, names, partition=None, skipped=()):
        return {"mode": name, "names": [*names, *skipped], "left": list(skipped), "partition": partition, "scale": True, "seconds": 1, "red": False}

    def run():
        jobs = []
        for platform in PLATFORMS:
            jobs += [(platform, {"seconds": 1, "projects": {"Core": harness("ab"), "Cli": harness("a")}, "python": 3}),
                     (platform, {"seconds": 1, "projects": {"Analysis": harness("xy", [1, 2])}, "python": 0}),
                     (platform, {"seconds": 1, "projects": {"Analysis": harness("z", [2, 2])}, "python": 0}),
                     (platform, {"seconds": 1, "projects": {}, "python": 0, "desktop": [mode("--a --part=1/2", "p", [1, 2, 5]), mode("--b", "q", None, ["Slow"])]}),
                     (platform, {"seconds": 1, "projects": {}, "python": 0, "desktop": [mode("--a --part=2/2", "r", [2, 2, 5])]})]
        for _, job in jobs:
            job["source"] = {"run": "7", "attempt": 2, "commit": "abc"}
        for platform, job in jobs:
            job["arch"] = dict.fromkeys(["machine", *job["projects"], "Desktop"], "x64" if platform == "windows-latest" else "arm64")
        return jobs

    this = {"run": "7", "attempt": 3, "commit": "abc"}
    modes, left, scale = ["--a --part=1/2", "--a --part=2/2", "--b"], ["Slow"], ["--a"]

    def planted(change, modes=modes):
        jobs = run()
        change(jobs)
        return problems(jobs, this, modes, left, scale)

    def without_share_2(jobs):   # and the list of modes is as short: both read the same source
        del jobs[9], jobs[4]

    def second_rest(jobs):
        jobs[2] = jobs[0]

    rows = [
        ("the whole run", problems(run(), this, modes, left, scale), None),
        ("no `rest` on one platform", planted(lambda jobs: jobs.pop(0)), "Core ran in 0 jobs"),
        ("an excluded part", planted(lambda jobs: jobs.pop(2)), "the parts of Analysis are [(1, 2)]"),
        ("one part twice", planted(lambda jobs: jobs[2][1]["projects"]["Analysis"].update(part=[1, 2])), "[(1, 2), (1, 2)]"),
        ("`rest` in place of a part", planted(second_rest), "Core ran in 2 jobs"),
        ("a job that ran nothing", planted(lambda jobs: jobs[1][1].update(projects={})), "the parts of Analysis"),
        ("no platform ARM64", planted(lambda jobs: jobs.__delitem__(slice(5, 10))), "windows-11-arm: Core ran in 0 jobs"),
        ("no job at all", problems([], this, modes, left, scale), "Core ran in 0 jobs"),
        ("an x64 Desktop on ARM64", planted(lambda jobs: jobs[8][1]["arch"].update(Desktop="x64")), "windows-11-arm: a job ran on arm64 and x64, not arm64"),
        ("a Desktop share that did not run", planted(lambda jobs: jobs.pop(4)), "Desktop modes not run once: --a --part=2/2"),
        ("a part that the list of modes lost too", planted(without_share_2, ["--a --part=1/2", "--b"]), "Desktop suites do not have each part of n once: --a"),
        ("a suite that the list of modes lost too", planted(lambda jobs: (without_share_2(jobs), jobs[3][1]["desktop"].pop(0), jobs[7][1]["desktop"].pop(0)), ["--b"]), "no scale line: --a"),
        ("a window mode without its scale line", planted(lambda jobs: jobs[4][1]["desktop"][0].update(scale=False)), "no scale line: --a"),
        ("a Desktop share twice", planted(lambda jobs: jobs.insert(4, jobs[4])), "Desktop modes not run once: --a --part=2/2"),
        ("a red Desktop mode", planted(lambda jobs: jobs[4][1]["desktop"][0].update(red=True)), "red Desktop modes: --a --part=2/2"),
        ("parts with other counts", planted(lambda jobs: jobs[4][1]["desktop"][0].update(partition=[2, 2, 6])), "do not agree: --a"),
        ("a part without its count", planted(lambda jobs: jobs[4][1]["desktop"][0].update(partition=None)), "do not agree: --a"),
        ("a timed check that ran there", planted(lambda jobs: jobs[3][1]["desktop"][1].update(left=[])), "left to the laptop: []"),
        ("a check left out that is not listed", planted(lambda jobs: jobs[4][1]["desktop"][0].update(left=["r"])), "left to the laptop: ['Slow', 'r']"),
        ("one Desktop name twice", planted(lambda jobs: jobs[4][1]["desktop"][0].update(names=["p"])), "Desktop has a check name twice: p"),
        ("a plain test lost on one platform", planted(lambda jobs: jobs[5][1]["projects"]["Core"].update(plain=1)), "Core ran another number of plain xunit tests"),
        ("a job that does not count them", planted(lambda jobs: jobs[0][1]["projects"]["Core"].pop("plain")), "windows-latest: Core does not say how many plain xunit tests ran"),
        ("fewer tests than names", planted(lambda jobs: jobs[0][1]["projects"]["Core"].update(plain=-1)), "windows-latest: Core does not say how many plain"),
        ("one name in both parts", planted(lambda jobs: jobs[2][1]["projects"]["Analysis"]["names"].append("x")), "a check name twice: x"),
        ("a part without a check", planted(lambda jobs: jobs[2][1]["projects"]["Analysis"].update(names=[])), "Analysis 2/2 ran without a check"),
        ("a job of another run", planted(lambda jobs: jobs[1][1]["source"].update(run="6")), "a job of run 6, attempt 2, commit abc"),
        ("a job of another commit", planted(lambda jobs: jobs[1][1]["source"].update(commit="old")), "a job of run 7, attempt 2, commit old"),
        ("a job of a later attempt", planted(lambda jobs: jobs[1][1]["source"].update(attempt=4)), "a job of run 7, attempt 4, commit abc"),
        ("a job that does not say its run", planted(lambda jobs: jobs[1][1].pop("source")), "a job of run None"),
        ("a job of an earlier attempt of the same run", planted(lambda jobs: jobs[1][1]["source"].update(attempt=1)), None),
        ("x64 results under the name of ARM64", planted(lambda jobs: [job["arch"].update(dict.fromkeys(job["arch"], "x64")) for _, job in jobs[5:]]),
         "windows-11-arm: a job ran on x64, not arm64"),
        ("an x64 test process on an ARM64 machine", planted(lambda jobs: jobs[6][1]["arch"].update(Analysis="x64")), "windows-11-arm: a job ran on arm64 and x64, not arm64"),
        ("a job that does not say its processor", planted(lambda jobs: jobs[0][1].pop("arch")), "windows-latest: a job ran on nothing that it names, not x64"),
        ("a failed check in a kept result", planted(lambda jobs: jobs[0][1]["projects"]["Core"]["failed"].append("b")), "Core has failed checks: b"),
        ("no Python tests", planted(lambda jobs: jobs[0][1].update(python=0)), "the Python tests ran in 0 jobs"),
        ("a group without a check", planted(lambda jobs: jobs[1][1]["projects"]["Analysis"]["empty"].append("Labels")), "without a check: Labels"),
    ]
    log = "PASS A\nCOST A 1\nGROUP One 5\nGROUP Two 6\nSKIP B why\nFAIL C x\nGROUP Three 7\nPARTITION 2/3 of 9 groups\nRESULT failures=1\n"
    rows.append(("a log", [] if read_harness(log) | {"plain": 2} == harness("ABC", [2, 3], ["Two"]) | {"failed": ["C"]} else ["misread"], None))
    with tempfile.TemporaryDirectory() as scratch:
        scratch = Path(scratch)
        (scratch / "logs").mkdir()
        (scratch / "logs/Core-harness.log").write_text("PASS A\n", encoding="utf-8", newline="\n")
        (scratch / "logs/Core.log").write_text("Running tests from x.dll (net10.0|arm64)\n  \x1b[32mtotal: 4\x1b[0m\n  failed: 0\n", encoding="utf-8", newline="\n")
        (scratch / "logs/python-unittest.log").write_text("Ran 91 tests in 20 s\n", encoding="utf-8", newline="\n")
        collect(scratch / "logs", scratch / "out", 7, this)
        got = json.loads((scratch / "out/checks.json").read_text(encoding="utf-8"))
        machine = got.get("arch", {}).pop("machine", None)
        rows.append(("the machine of a job", [] if machine in ("x64", "arm64") else [str(machine)], None))
        rows.append(("what a job collects", [] if got == {"seconds": 7, "source": this, "arch": {"Core": "arm64"}, "projects": {"Core": harness("A")}, "python": 91} else [str(got)], None))
    rows += [("a slow Desktop suite", slow_modes("x", [{"mode": "--a", "seconds": SLOW_MODE_S + 1}]), "::warning::x: --a took"),
             ("the suites over the laptop's limit", slow_line([("x", {"mode": "--a", "seconds": ci_desktop.LAPTOP_LIMIT_S}), ("y", {"mode": "--b", "seconds": ci_desktop.LAPTOP_LIMIT_S + 1})]), f"::warning::SLOW --b {ci_desktop.LAPTOP_LIMIT_S + 1} s on y: over the {ci_desktop.LAPTOP_LIMIT_S} s of the laptop"),
             ("a Desktop suite with room", slow_modes("x", [{"mode": "--a", "seconds": SLOW_MODE_S}]), None)]
    text = "jobs:\n" + WHOLE_JOB
    rows += [("the job in the workflow", [workflow_problem(text) or ""], ""),
             ("no job in the workflow", [workflow_problem("jobs:\n") or ""], "no job `whole`"),
             ("a step added to the job", [workflow_problem(text + "        if: false\n") or ""], "no job `whole`"),
             ("a key added to the job", [workflow_problem(text + "    continue-on-error: true\n  docs:\n    runs-on: x\n") or ""], "no job `whole`"),
             ("another job behind it", [workflow_problem(text + "  docs:\n    runs-on: x\n") or ""], ""),
             ("a shell for all jobs", [workflow_problem("defaults:\n  run:\n    shell: echo {0}\n" + text) or ""], "defaults"),
             ("a shell for all jobs, with a space", [workflow_problem("defaults :\n  run:\n    shell: echo {0}\n" + text) or ""], "defaults"),
             ("a job that always passes", [workflow_problem(text.replace("&& python3", "|| python3")) or ""], "no job `whole`")]
    bad = 0
    for label, got, wanted in rows:
        if (wanted is None and got) or (wanted is not None and not any(wanted in line for line in got)) or (wanted == "" and got != [""]):
            print(f"ci_whole_run self-test: {label}: wanted {wanted!r}, got {got}")
            bad += 1
    print(f"ci_whole_run self-test: {len(rows)} rows, {bad} red")
    return 1 if bad else 0


def main(arguments):
    if arguments == ["--self-test"]:
        return self_test()
    if arguments == ["workflow"]:
        problem = workflow_problem((ROOT / ".github/workflows/tests.yml").read_text(encoding="utf-8"))
        print(problem or "tests.yml has the job `whole`")
        return 1 if problem else 0
    if len(arguments) == 3 and arguments[0] == "collect":
        collect(ROOT / ".tmp-tests", Path(arguments[1]), int(arguments[2]), this_run())
        return 0
    if len(arguments) == 2 and arguments[0] == "verify":
        return verify(Path(arguments[1]))
    print(__doc__)
    return 2


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main(sys.argv[1:]))
