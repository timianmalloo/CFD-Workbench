"""Self-test for tools/check-event-subscribers.py (FR-121): comment text is not an event declaration."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).resolve().parent.parent / "tools" / "check-event-subscribers.py"


def run_tool(source, name="A.cs"):
    with tempfile.TemporaryDirectory() as root:
        src = Path(root) / "src"
        src.mkdir()
        (src / name).write_text(source, encoding="utf-8")
        done = subprocess.run([sys.executable, str(TOOL), root], capture_output=True, text=True)
        # the fixture has none of the allow-listed events, so their stale-entry lines are expected noise
        lines = [l for l in done.stdout.splitlines() if l.startswith("TEST-UNWIRED-EVENT") and "allow-list entry" not in l]
        return len(lines), "\n".join(lines)


class CheckEventSubscribers(unittest.TestCase):
    def test_doc_comment_with_event_and_cref_passes(self):
        code, out = run_tool(
            "/// <summary>The first event records about how it was started (<see cref=\"X\"/>).</summary>\n"
            "// a line comment: event Foo Bar;\n"
            "/* a block event Foo Baz; */\n"
            "class A { }\n")
        self.assertEqual(code, 0, out)

    def test_real_unwired_event_fails(self):
        code, out = run_tool("class A { public event System.Action Unwired; }\n")
        self.assertEqual(code, 1, out)
        self.assertIn("Unwired", out)

    def test_a_file_name_with_capitals_is_read_on_each_system(self):
        code, out = run_tool("class A { public event System.Action Unwired; }\n", "Signal.CS")
        self.assertEqual(code, 1, out)

    def test_wired_event_passes_and_string_slashes_survive(self):
        code, out = run_tool(
            "class A { public event System.Action Wired; string u = \"http://x\"; void M() { Wired += () => { }; } }\n")
        self.assertEqual(code, 0, out)


if __name__ == "__main__":
    unittest.main()
