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


def proof(name):
    path = HERE.parents[1] / "docs" / "proof" / "su2-build-omp" / f"{name}.py"
    loaded = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(loaded)
    loaded.loader.exec_module(module)
    return module


class Su2OmpProof(unittest.TestCase):
    def test_symbols_and_libraries(self):
        check = proof("check_absent")
        clean = "0 T main\n0 T _ZN15CBaseMPIWrapper4InitEv\n U GOMP_parallel\n"
        self.assertEqual([], check.bad_symbols(clean))
        self.assertEqual(["ParMETIS_V3_PartKway"], check.bad_symbols(clean + "0 T ParMETIS_V3_PartKway\n"))
        self.assertTrue(check.bad_symbols(""))
        self.assertEqual([], check.bad_libraries("libgomp.so.1 => /x\n"))
        self.assertTrue(check.bad_libraries("libgomp.so.1\nlibmpi.so.40 => /x\n"))
        self.assertTrue(check.bad_libraries(""))

    def test_link_lines_and_paths(self):
        check = proof("check_absent")
        links = "".join(f"g++ -o SU2_{n}/src/SU2_{n} a.o\n" for n in ("CFD", "DEF", "DOT", "GEO", "SOL"))
        self.assertEqual([], check.bad_links(links)[1])
        self.assertTrue(check.bad_links(links.replace("a.o", "a.o externals/metis/libmetis.a"))[1])
        self.assertTrue(check.bad_links("")[1])
        self.assertEqual(["externals/tecio/"], check.bad_paths("../source/externals/tecio/a.h"))

    def test_history_and_case(self):
        smoke = proof("smoke")
        rows = '"Inner_Iter", "CL"\n' + "".join(f"{i}, {i / 100}\n" for i in range(21))
        self.assertEqual(0.2, smoke.last_lift(rows))
        with self.assertRaises(ValueError):
            smoke.last_lift(rows.replace("20, 0.2\n", ""))
        config = smoke.case_config("ITER= 999\nMACH_NUMBER= 0.8\n")
        self.assertNotIn("999", config)
        self.assertIn("MACH_NUMBER= 0.8", config)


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

    def test_source_exclude_leaves_the_folder_out_and_says_so(self):
        self.parts[0]["texts"] = [{"source": "a.c", "comment_with": "BSD"}]
        self.pins["source_exclude"] = ["ext"]
        self.assertIn("SOURCE-LEFT-OUT.txt", self.make())
        with tarfile.open(self.top / "out" / "su2-1-source.tar.gz") as tar:
            self.assertNotIn("su2-1-source/ext/LICENSE", tar.getnames())

    def test_source_exclude_that_matches_nothing(self):
        self.pins["source_exclude"] = ["ex"]
        self.refused("nothing to leave out")

    def test_hashes_fill_empty_pins_and_never_replace_one(self):
        pins = {"archives": {"a": None, "b": "1"}}
        self.assertEqual({"a": "2", "b": "1"}, release.filled(pins, "2  a\n3  b\n")["archives"])
        with self.assertRaisesRegex(release.Refusal, "no SHA-256"):
            release.filled(pins, "")

    def test_the_omp_variant_passes_and_pins_its_build_script(self):
        components = json.loads((HERE / "components.json").read_text(encoding="utf-8"))
        kept = release.in_variant(components, "omp")
        self.assertFalse(release.gate(kept, None))
        self.assertFalse([p["name"] for p in kept if "METIS" in p["name"] or "TecIO" in p["name"]])
        pins = json.loads((HERE / "pins-omp.json").read_text(encoding="utf-8"))
        recipe = release.text_bytes(HERE.parents[1] / pins["build_script"])
        self.assertEqual(pins["build_script_sha256"], hashlib.sha256(recipe).hexdigest())
        self.assertNotIn(b"-Dwith-mpi=enabled", recipe)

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
