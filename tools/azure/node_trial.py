"""Runs the exact command of a burst task on this Linux computer, as Batch would, on the sample case. Needs root: the command installs the packages of the bundle.

    sudo python3 tools/azure/node_trial.py BUNDLE_FOLDER RESULT_FOLDER            the sample, solved to its end
    sudo python3 tools/azure/node_trial.py BUNDLE_FOLDER RESULT_FOLDER deadline   the sample in parts, as a wing is solved, and its deadline falls in the solve: the last written fields must come home whole.
                                                                                  The first line comes before it, with the folder above this RESULT_FOLDER: its speed sets the deadline
    sudo python3 tools/azure/node_trial.py BUNDLE_FOLDER RESULT_FOLDER wing       a wing of the campaign as it was sent (sample-wing, 4.88 million cells): our own mesher makes its mesh, it is solved in 16 parts step by step
                                                                                  until its deadline, and its last written fields come home whole. Ruling 490: a paid start of a wing needs this line green at its head

It is for a computer that is thrown away afterwards (a hosted runner). It reaches no Azure: the two downloads and the upload of Batch are copies here.
"""
from __future__ import annotations

import gzip
import hashlib
import json
import os
import re
import shlex
import shutil
import subprocess
import sys
import threading
from datetime import UTC, datetime, timedelta
from pathlib import Path
from typing import Any

SAMPLE = Path(__file__).resolve().parent / "sample-section"
WING, CELLS = SAMPLE.parent / "sample-wing", 4876808   # the files of `winglet-45` as the product wrote them on 2027-01-02, with a planted run; and the cells that campaign.jsonl says it has
# From the start of the install to the deadline, and steps between two writes. Measured on 2027-01-02 on the laptop held to 4 processors and 15 GB: 2 minutes until the solver starts, 190 to 300 seconds a step,
# 1 minute to put the parts together, 9.9 GB at most. So one or more steps are done. A write takes seconds of such a step: a deadline that falls in one is red (`no fields`), and then the run is started again.
WING_LEFT, WING_WRITES = timedelta(minutes=12), 1
WRITES = 50                # steps between two writes of the solve in parts: each write is short beside them, so the deadline does not fall in one
BEFORE, STEPS = 30, 400    # seconds for the second install, the mesh and the cut (4 s on 2027-01-02); and steps at the speed of the first solve. At a quarter of that speed 100 are done, and nothing ends the solve but its deadline
# A hosted runner has 4 cores, and OpenMPI starts no 16 processes there. The product asks for 16 and runs on 16 cores, so its command stays as it is; it also gives the solver no variable of this
# program. So the line stands in OpenMPI's own file of this throw-away computer.
OPENMPI, MORE_THAN_CORES = Path("/etc/openmpi/openmpi-mca-params.conf"), "\nrmaps_base_oversubscribe = 1\n"   # that file ends without a line break
PARTS = """FoamFile
{
    version     2.0;
    format      ascii;
    class       dictionary;
    object      decomposeParDict;
}
numberOfSubdomains 16;

method          scotch;
"""


def in_parts(case: Path) -> list[dict[str, Any]]:
    """The sample cut in 16 parts, written each WRITES steps and never converged, so that its end is its deadline alone. Its files as the request lists them."""
    (case / "system/decomposeParDict").write_text(PARTS, encoding="utf-8", newline="\n")
    control = (case / "system/controlDict").read_text(encoding="utf-8")
    changed = re.sub(r"writeInterval +1500;", f"writeInterval   {WRITES};", re.sub(r"endTime +\d+;", "endTime         100000;", control, count=1), count=1)
    changed, stops = re.subn(r"tolerance( +)[0-9.]+E-0\d;", r"tolerance\g<1>1E-30;", changed)   # the sample ends by these at step 2308
    assert changed.count(f"writeInterval   {WRITES};") == 1 and stops == 2 and "endTime         100000;" in changed, "the sample is not as this program knows it"
    (case / "system/controlDict").write_text(changed, encoding="utf-8", newline="\n")
    solution = (case / "system/fvSolution").read_text(encoding="utf-8")
    (case / "system/fvSolution").write_text(re.sub(r"residualControl\s*\{[^{}]*\}", "", solution), encoding="utf-8", newline="\n")
    return listed(case)


def listed(case: Path) -> list[dict[str, Any]]:
    """The files of a case as a request lists them."""
    files = sorted(p for p in case.rglob("*") if p.is_file() and p.name != "request.json")
    return [{"name": p.relative_to(case).as_posix(), "bytes": p.stat().st_size, "sha256": hashlib.sha256(p.read_bytes()).hexdigest()} for p in files]


def that_writes_soon(case: Path) -> list[dict[str, Any]]:
    """The wing as it was sent but for one number: it writes its fields after each step and not after 500. What the mesh is made of is not touched. Its files as the request lists them."""
    control = case / "system/controlDict"
    text, one = re.subn(r"(?m)^writeInterval +500;$", f"writeInterval   {WING_WRITES};", control.read_text(encoding="utf-8"))
    assert one == 1, "the wing is not as this program knows it"
    control.write_text(text, encoding="utf-8", newline="\n")
    return listed(case)


def lacks_of_wing(result: Path) -> list[str]:
    """What a wing must leave besides: the mesh that our own mesher made, with the cells that the campaign counted, looked at by checkMesh."""
    def log(name: str) -> str:
        return gzip.decompress((result / name).read_bytes()).decode("utf-8", "replace") if (result / name).is_file() else ""
    said = json.loads((result / "result.json").read_text(encoding="utf-8")) if (result / "result.json").is_file() else {}
    mesh, bad = said.get("mesh") or {}, []
    if mesh.get("exitCode") != 0:
        bad.append(f"the mesh step ended with {mesh.get('exitCode')}: {mesh.get('reason')}")
    if f"wing mesh: cells {CELLS} " not in log("log-mesh.gz"):
        bad.append("log-mesh.gz does not say that our own mesher made the mesh of this wing: " + log("log-mesh.gz")[:300])
    if not re.search(rf"(?m)^\s*cells:\s+{CELLS}$", log("log-checkMesh.gz")):
        bad.append("checkMesh did not see its cells")
    names = {f["name"] for f in said.get("files", [])}
    bad += [f"{n} is not in the list" for n in ("mesh-points.gz", "mesh-faces.gz", "mesh-owner.gz", "mesh-neighbour.gz", "mesh-boundary.gz", "cellDeterminant.gz") if n not in names]
    return bad


def least_memory(stop: threading.Event, seen: list[int]) -> None:
    """The least memory in MiB that this computer had left, every two seconds: whether a wing fits is measured here and not guessed."""
    while not stop.wait(2):
        seen.append(int(re.search(r"MemAvailable:\s+(\d+)", Path("/proc/meminfo").read_text(encoding="utf-8"))[1]) >> 10)   # type: ignore[index]


def lacks(result: Path, writes: int = WRITES) -> list[str]:
    """What the deadline must leave, and did not."""
    try:
        said = json.loads((result / "result.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return ["no list came back"]
    solve, bad = said.get("solve") or {}, []
    if not solve.get("timedOut") or said.get("finalTime", 0) < writes:
        bad.append(f"the deadline did not end a solve that had written: {solve}, step {said.get('finalTime')}")
    names = {f["name"] for f in said.get("files", [])}
    bad += [f"{n} is not in the list" for n in ("U.gz", "p.gz", "nuTilda.gz", "log-decompose.gz", "log-reconstruct.gz", "log-solve.gz") if n not in names]
    for name in {"U.gz", "p.gz", "nuTilda.gz"} & names:
        text = gzip.decompress((result / name).read_bytes()).decode("ascii", "replace")
        values = re.search(r"internalField\s+nonuniform\s+List<\w+>\s*(\d+)\s*\n\(\n(.*?)\n\)\n", text, re.S)
        if values is None or len(values[2].split("\n")) != int(values[1]) or not text.rstrip().endswith("* //"):
            bad.append(f"{name} is not whole")
    return bad


def main(bundle: Path, result: Path, way: str) -> int:
    job = json.loads((SAMPLE / "job.json").read_text(encoding="utf-8"))
    source, ends, wing = SAMPLE / "case", way != "", way == "wing"
    if wing:
        source = WING
        job["id"] = "cfdw-" + json.loads((WING / "request.json").read_text(encoding="utf-8"))["runId"].replace("-", "")
    work = Path(f"/tmp/cfdw-trial{'-' + way if way else ''}/wd")
    left = WING_LEFT if wing else timedelta(minutes=45)
    if way == "deadline":
        first = json.loads((result.parent / "result.json").read_text(encoding="utf-8"))
        left = timedelta(seconds=BEFORE + STEPS * first["solve"]["seconds"] / first["finalTime"])
        print(f"the first solve took {first['solve']['seconds']:.0f} s for {first['finalTime']} steps, so the deadline is {left.total_seconds():.0f} s from now")
    if ends and MORE_THAN_CORES not in OPENMPI.read_text(encoding="utf-8"):
        OPENMPI.write_text(OPENMPI.read_text(encoding="utf-8") + MORE_THAN_CORES, encoding="utf-8", newline="\n")
    work.mkdir(parents=True)
    os.chmod(work.parent, 0o700)   # the user of the node program cannot reach the folder of the task, as it may be in Batch
    shutil.copytree(bundle, work / "bundle", copy_function=shutil.copyfile)   # a download has no mode of its own
    shutil.copytree(source, work / job["id"], copy_function=shutil.copyfile)
    request = work / job["id"] / "request.json"   # the stored case has no end of its own; a real one ends within the hour
    said = json.loads(request.read_text(encoding="utf-8"))
    if ends:
        said |= {"files": (that_writes_soon if wing else in_parts)(work / job["id"]), "leastWorkMinutes": 1}
    said |= {"deadlineUtc": (datetime.now(UTC) + left).strftime("%Y-%m-%dT%H:%M:%SZ")}
    request.write_text(json.dumps(said), encoding="utf-8", newline="\n")
    Path("/etc/cfdw").mkdir(exist_ok=True)
    Path("/etc/cfdw/bundle.sha256").write_text(hashlib.sha256((bundle / "manifest.sha256").read_bytes()).hexdigest() + "\n", encoding="utf-8", newline="\n")
    words = shlex.split(job["jobManagerTask"]["commandLine"])
    stop, seen = threading.Event(), [0]
    seen.clear()
    threading.Thread(target=least_memory, args=(stop, seen), daemon=True).start()
    code = subprocess.run(words, env={"PATH": "/usr/sbin:/usr/bin:/sbin:/bin", "AZ_BATCH_TASK_WORKING_DIR": str(work), "AZ_BATCH_JOB_ID": job["id"]}, check=False).returncode
    stop.set()
    print(f"the least memory that was left: {min(seen, default=-1)} MiB")
    result.mkdir(parents=True, exist_ok=True)
    for output in job["jobManagerTask"]["outputFiles"]:
        path = work / output["filePattern"]
        if path.is_file():
            shutil.copyfile(path, result / path.name)
    print(f"exit {code}; {len(list(result.iterdir()))} files")
    print((result / "result.json").read_text(encoding="utf-8")[:900] if (result / "result.json").exists() else "no result")
    if not ends:
        return code
    bad = [] if code == 1 else [f"the exit was {code}, and a solve that its deadline ended is 1"]
    bad += lacks(result, WING_WRITES) + lacks_of_wing(result) if wing else lacks(result)
    if wing:   # what was looked at is not kept: half a gigabyte
        for big in [*result.glob("mesh-*.gz"), *(result / f"{n}.gz" for n in ("U", "p", "nuTilda", "cellDeterminant"))]:
            big.unlink(missing_ok=True)
    print("\n".join("RED: " + b for b in bad) or ("WING" if wing else "DEADLINE") + ": the solve was ended, its parts were put together, and its last fields are here, whole")
    return 1 if bad else 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")   # type: ignore[union-attr]
    if len(sys.argv) not in (3, 4) or sys.argv[3:] not in ([], ["deadline"], ["wing"]):
        print(__doc__)
        sys.exit(2)
    sys.exit(main(Path(sys.argv[1]), Path(sys.argv[2]), "".join(sys.argv[3:])))
