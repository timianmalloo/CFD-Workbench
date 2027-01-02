"""Runs the exact command of a burst task on this Linux computer, as Batch would, on the sample case. Needs root: the command installs the packages of the bundle.

    sudo python3 tools/azure/node_trial.py BUNDLE_FOLDER RESULT_FOLDER

It is for a computer that is thrown away afterwards (a hosted runner). It reaches no Azure: the two downloads and the upload of Batch are copies here.
"""
from __future__ import annotations

import hashlib
import json
import os
import shlex
import shutil
import subprocess
import sys
from datetime import UTC, datetime, timedelta
from pathlib import Path

SAMPLE = Path(__file__).resolve().parent / "sample-section"


def main(bundle: Path, result: Path) -> int:
    job = json.loads((SAMPLE / "job.json").read_text(encoding="utf-8"))
    work = Path("/tmp/cfdw-trial/wd")
    work.mkdir(parents=True)
    os.chmod(work.parent, 0o700)   # the user of the node program cannot reach the folder of the task, as it may be in Batch
    shutil.copytree(bundle, work / "bundle", copy_function=shutil.copyfile)   # a download has no mode of its own
    shutil.copytree(SAMPLE / "case", work / job["id"], copy_function=shutil.copyfile)
    request = work / job["id"] / "request.json"   # the stored case has no end of its own; a real one ends within the hour
    said = json.loads(request.read_text(encoding="utf-8")) | {"deadlineUtc": (datetime.now(UTC) + timedelta(minutes=45)).strftime("%Y-%m-%dT%H:%M:%SZ")}
    request.write_text(json.dumps(said), encoding="utf-8", newline="\n")
    Path("/etc/cfdw").mkdir(exist_ok=True)
    Path("/etc/cfdw/bundle.sha256").write_text(hashlib.sha256((bundle / "manifest.sha256").read_bytes()).hexdigest() + "\n", encoding="utf-8", newline="\n")
    words = shlex.split(job["jobManagerTask"]["commandLine"])
    code = subprocess.run(words, env={"PATH": "/usr/sbin:/usr/bin:/sbin:/bin", "AZ_BATCH_TASK_WORKING_DIR": str(work), "AZ_BATCH_JOB_ID": job["id"]}, check=False).returncode
    result.mkdir(parents=True, exist_ok=True)
    for output in job["jobManagerTask"]["outputFiles"]:
        path = work / output["filePattern"]
        if path.is_file():
            shutil.copyfile(path, result / path.name)
    print(f"exit {code}; {len(list(result.iterdir()))} files")
    print((result / "result.json").read_text(encoding="utf-8")[:900] if (result / "result.json").exists() else "no result")
    return code


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")   # type: ignore[union-attr]
    if len(sys.argv) != 3:
        print(__doc__)
        sys.exit(2)
    sys.exit(main(Path(sys.argv[1]), Path(sys.argv[2])))
