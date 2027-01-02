"""Each thing that a join takes from its hosted run passes on Linux, where the job `docs` runs it (Ruling 480).

On Windows nothing of this runs: the join and the daily run have the same commands there, and they take ten minutes.
"""
import json
from pathlib import Path
import subprocess
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]


@unittest.skipUnless(sys.platform == "linux", "the job `docs` is on Linux")
class JoinHostedOnLinuxTests(unittest.TestCase):
    pass


def check_of(command):
    def check(self):
        words = [sys.executable, *command[1:]] if command[0] == "python3" else ["bash", *command]
        done = subprocess.run(words, cwd=ROOT, stdin=subprocess.DEVNULL, capture_output=True, encoding="utf-8", errors="replace", timeout=900, check=False)
        self.assertEqual(done.returncode, 0, (done.stdout + done.stderr)[-3000:])
    return check


for number, row in enumerate(json.loads((ROOT / "docs/coordination/join-hosted.json").read_text(encoding="utf-8"))["rows"], 1):
    setattr(JoinHostedOnLinuxTests, f"test_{number:02}_{Path(row['command'][-1] if len(row['command']) == 1 else row['command'][0 if row['command'][0] != 'python3' else 1]).stem.replace('-', '_')}",
            check_of(row["command"]))


if __name__ == "__main__":
    unittest.main()
