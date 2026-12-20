"""FR-056 cadence gate: clean pin, stale substrate, and a ruling authorize line."""

import importlib.util
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parents[1] / "tools" / "check-process-honesty-cadence.py"


def load_tool():
    spec = importlib.util.spec_from_file_location("check_process_honesty_cadence", TOOL)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class Fr056HonestyCadence(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tool = load_tool()

    def _errors(self, mode):
        with tempfile.TemporaryDirectory(prefix="fr056-cadence-test-") as tmp:
            root = Path(tmp)
            self.tool.build_fixture(root, mode)
            return self.tool.evaluate(root)

    def test_clean_fixture_has_no_errors(self):
        self.assertEqual(self._errors("clean"), [])

    def test_stale_substrate_is_refused(self):
        errors = self._errors("stale")
        self.assertTrue(errors, errors)
        self.assertTrue(any(item.startswith("CADENCE-SUBSTRATE-CHANGED") for item in errors), errors)
        self.assertFalse(any(item.startswith("CADENCE-PROOF-MISSING") for item in errors), errors)

    def test_ruling_authorize_line_accepts_the_new_bytes(self):
        self.assertEqual(self._errors("ruling"), [])

    def test_self_test_cli_exits_0(self):
        done = subprocess.run(
            [sys.executable, str(TOOL), "--self-test"],
            capture_output=True,
            text=True,
            encoding="utf-8",
        )
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        self.assertIn("SELF-TEST-PASS clean", done.stdout)
        self.assertIn("SELF-TEST-PASS stale", done.stdout)
        self.assertIn("SELF-TEST-PASS ruling", done.stdout)


if __name__ == "__main__":
    unittest.main()
