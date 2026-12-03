"""tools/run-tests.sh names the failed tests even when dotnet test colour-codes its output (CI does).

2026-12-03: a macOS CI run failed one Core check and printed no test name, because the failure printout matched
"^failed " against lines that begin with an ANSI colour code. This runs the script's own helper functions, cut from the
script by name, against a colour-coded fixture.
"""
import os
import pathlib
import re
import shutil
import subprocess
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[1]
SCRIPT = ROOT / "tools" / "run-tests.sh"
ESC = "\033"
FIXTURE = (
    f"{ESC}[31mfailed CfdWorkbench.Tests.HarnessTests.Check(name: \"Golden_X\") (0ms){ESC}[m\r\n"
    f"  Exception: expected abc, got abd\r\n"
    f"{ESC}[32mpassed CfdWorkbench.Tests.HarnessTests.Check(name: \"Other\") (0ms){ESC}[m\r\n"
    f"{ESC}[31m  failed: 1{ESC}[m\r\n"
    f"  succeeded: 1\r\n"
)


def bash() -> str | None:
    """The bash that runs run-tests.sh. On Windows that is Git's: a bare "bash" there can be WSL's launcher, which cannot
    read Windows paths (seen on the windows-latest runner)."""
    git = shutil.which("git")
    if os.name == "nt" and git:
        # git.exe sits in Git\cmd (the runner) or Git\clangarm64\bin (ARM64), so look up for Git\bin\bash.exe.
        for parent in pathlib.Path(git).resolve().parents[:3]:
            if (parent / "bin" / "bash.exe").is_file():
                return str(parent / "bin" / "bash.exe")
    return shutil.which("bash")


def helpers() -> str:
    text = SCRIPT.read_text(encoding="utf-8")
    found = [re.search(rf"^{name}\(\) \{{.*?\}}$", text, re.M | re.S) for name in ("plain", "count", "failures_of")]
    missing = [name for name, match in zip(("plain", "count", "failures_of"), found) if match is None]
    if missing:
        raise AssertionError(f"run-tests.sh no longer defines {missing} as one-line functions")
    return "\n".join(match.group(0) for match in found)


@unittest.skipIf(bash() is None, "needs bash")
class FailurePrintoutTests(unittest.TestCase):
    def run_helpers(self, call: str) -> str:
        with tempfile.TemporaryDirectory() as scratch:
            log = pathlib.Path(scratch) / "Core.log"
            log.write_bytes(FIXTURE.encode("utf-8"))
            program = pathlib.Path(scratch) / "probe.sh"
            program.write_text(helpers() + "\n" + call + "\n", encoding="utf-8", newline="\n")
            result = subprocess.run([bash(), program.as_posix(), log.as_posix()], capture_output=True, text=True,
                                    check=True)
            return result.stdout

    def test_colour_coded_failed_line_is_named_with_its_exception(self):
        out = self.run_helpers('failures_of "$1"')
        self.assertIn('failed CfdWorkbench.Tests.HarnessTests.Check(name: "Golden_X")', out)
        self.assertIn("Exception: expected abc, got abd", out)
        self.assertNotIn(ESC, out)

    def test_summary_counts_still_read_through_colour_codes(self):
        self.assertEqual(self.run_helpers('count "$1" failed; count "$1" succeeded').split(), ["1", "1"])


if __name__ == "__main__":
    unittest.main()
