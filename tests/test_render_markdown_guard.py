"""Control for defect class RENDER-OVERWRITES-AUTHORED-HTML (2026-11-30): render-markdown.py wrote <name>.html
beside <name>.md and silently replaced a hand-authored mockup of the same name. The renderer must refuse to
overwrite an HTML file it did not write, and still refresh its own output."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

RENDERER = Path(__file__).resolve().parents[1] / "docs" / "ai-forward-pack" / "scripts" / "render-markdown.py"


def run(*args):
    return subprocess.run([sys.executable, str(RENDERER), *args], capture_output=True, text=True, encoding="utf-8")


class RenderMarkdownGuard(unittest.TestCase):
    def test_refuses_to_overwrite_authored_html(self):
        with tempfile.TemporaryDirectory() as tmp:
            md = Path(tmp) / "mockup.md"
            authored = Path(tmp) / "mockup.html"
            md.write_text("# Notes\n\nA note beside a mockup.\n", encoding="utf-8")
            original = "<!doctype html><html><body><script>/* hand-authored mockup */</script></body></html>\n"
            authored.write_text(original, encoding="utf-8")
            result = run(str(md))
            self.assertNotEqual(result.returncode, 0, "must refuse")
            self.assertIn("RENDER-MARKDOWN.REFUSED", result.stderr)
            self.assertEqual(authored.read_text(encoding="utf-8"), original, "authored HTML must be untouched")

    def test_refreshes_its_own_output(self):
        with tempfile.TemporaryDirectory() as tmp:
            md = Path(tmp) / "note.md"
            md.write_text("# One\n", encoding="utf-8")
            self.assertEqual(run(str(md)).returncode, 0)
            md.write_text("# Two\n", encoding="utf-8")
            self.assertEqual(run(str(md)).returncode, 0, "re-rendering its own output must succeed")
            self.assertIn("Two", (Path(tmp) / "note.html").read_text(encoding="utf-8"))

    def test_force_overwrites(self):
        with tempfile.TemporaryDirectory() as tmp:
            md = Path(tmp) / "x.md"
            md.write_text("# X\n", encoding="utf-8")
            (Path(tmp) / "x.html").write_text("<html>authored</html>", encoding="utf-8")
            self.assertEqual(run(str(md), "--force").returncode, 0)


if __name__ == "__main__":
    unittest.main()
