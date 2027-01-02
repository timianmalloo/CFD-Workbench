"""tools/su2-release/release.py on small made-up inputs."""

import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import tarfile
import tempfile
import unittest

HERE = Path(__file__).resolve().parents[1] / "tools" / "su2-release"
spec = importlib.util.spec_from_file_location("su2_release", HERE / "release.py")
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


def git(repo, *args):
    return subprocess.run(["git", "-C", str(repo), "-c", "user.name=t", "-c", "user.email=t@t.invalid",
                           "-c", "protocol.file.allow=always", "-c", "core.autocrlf=false",
                           "-c", "core.hooksPath=no-hooks", *args],
                          check=True, capture_output=True, text=True).stdout.strip()


def repo(path, files):
    path.mkdir()
    git(path, "init", "-q")
    for name, text in files.items():
        (path / name).write_bytes(text.encode())
    git(path, "add", ".")
    git(path, "commit", "-qm", "x")
    return path


class Su2Release(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.addCleanup(self.tmp.cleanup)
        top = self.top = Path(self.tmp.name)
        sub = repo(top / "sub", {"LICENSE": "sub terms\n"})
        self.source = repo(top / "source", {"COPYING": "lgpl\n", "a.c": "/* x */\n/* BSD terms */\n"})
        git(self.source, "submodule", "add", "-q", sub.as_posix(), "ext")
        git(self.source, "commit", "-qm", "sub")
        self.archives = top / "archives"
        self.archives.mkdir()
        (self.archives / "one.tar.gz").write_bytes(b"archive")
        (top / "root").mkdir()
        script = b"PACKAGES=(\n  a=1 b=2\n)\n"
        (top / "root" / "build.sh").write_bytes(script)
        (top / "RELEASE.md").write_bytes(b"page\n")
        self.pins = {"version": "1", "commit": git(self.source, "rev-parse", "HEAD"),
                     "archives": {"one.tar.gz": hashlib.sha256(b"archive").hexdigest()},
                     "build_script": "build.sh", "build_script_sha256": hashlib.sha256(script).hexdigest()}
        self.parts = [{"name": "sub", "how": "static", "licence": "x",
                       "texts": [{"source": "ext/LICENSE"}, {"source": "a.c", "comment_with": "BSD"}]}]

    def make(self, out="out", approval=None):
        return release.make(self.archives, self.source, self.top / out, self.pins, self.parts,
                            root=self.top / "root", template=self.top / "RELEASE.md", approval=approval)

    def refused(self, message, **kwargs):
        with self.assertRaisesRegex(release.Refusal, message):
            self.make(**kwargs)
        self.assertFalse((self.top / "out" / "SHA256SUMS").exists())

    def test_set_holds_the_named_files_and_the_submodule_source(self):
        names = self.make()
        self.assertEqual(sorted(names), sorted(p.name for p in (self.top / "out").iterdir()))
        with tarfile.open(self.top / "out" / "su2-1-source.tar.gz") as tar:
            self.assertIn("su2-1-source/ext/LICENSE", tar.getnames())
        notices = (self.top / "out" / "THIRD-PARTY-LICENSES.txt").read_text()
        self.assertIn("sub terms", notices)
        self.assertIn("BSD terms", notices)
        self.assertEqual("a=1\nb=2\n", (self.top / "out" / "packages.txt").read_text())

    def test_same_input_same_bytes(self):
        self.make("first")
        self.make("second")
        for path in (self.top / "first").iterdir():
            self.assertEqual(path.read_bytes(), (self.top / "second" / path.name).read_bytes(), path.name)

    def test_wrong_archive_hash(self):
        (self.archives / "one.tar.gz").write_bytes(b"other")
        self.refused("SHA-256 differs: one.tar.gz")

    def test_wrong_build_script_hash(self):
        self.pins["build_script_sha256"] = "0" * 64
        self.refused("build script")

    def test_missing_licence_file(self):
        self.parts[0]["texts"] = [{"source": "ext/COPYING"}]
        self.refused("licence missing")

    def test_missing_licence_comment(self):
        self.parts[0]["texts"] = [{"source": "a.c", "comment_with": "Apache"}]
        self.refused("licence missing")

    def test_component_without_a_text(self):
        self.parts[0]["texts"] = []
        self.refused("licence missing")

    def test_extra_file_among_the_archives(self):
        (self.archives / "extra").write_bytes(b"x")
        self.refused("exactly")

    def test_extra_file_in_the_output_folder(self):
        (self.top / "out").mkdir()
        (self.top / "out" / "extra").write_bytes(b"x")
        self.refused("not empty")

    def test_blocked_component_needs_the_written_approval(self):
        self.parts[0]["blocked"] = "no redistribution"
        self.refused("may not be passed on")
        empty = self.top / "empty.txt"
        empty.write_bytes(b"\n")
        self.refused("may not be passed on", approval=empty)
        approval = self.top / "approval.txt"
        approval.write_bytes(b"granted\n")
        self.assertIn("parmetis-approval.txt", self.make(approval=approval))

    def test_the_committed_list_blocks_parmetis_and_has_its_texts(self):
        components = json.loads((HERE / "components.json").read_text(encoding="utf-8"))
        with self.assertRaisesRegex(release.Refusal, "ParMETIS"):
            release.gate(components, None)
        for part in components:
            for text in part["texts"]:
                if "repo" in text:
                    self.assertTrue((HERE.parents[1] / text["repo"]).is_file(), text["repo"])


if __name__ == "__main__":
    unittest.main()
