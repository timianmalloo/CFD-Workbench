"""tools/su2-release/release.py on small made-up inputs."""

import contextlib
import hashlib
import gzip
import importlib.util
import io
import json
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest import mock
import zipfile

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


def settled_proof():
    sys.path.insert(0, str(HERE.parents[1] / "docs" / "proof" / "su2-build-omp"))
    try:
        return proof("settled")
    finally:
        sys.path.pop(0)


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

    def test_the_settled_case(self):
        settled = settled_proof()
        config = settled.case_config("ITER= 250\nMGLEVEL= 3\nCONV_RESIDUAL_MINVAL= -8\nMACH_NUMBER= 0.8\n", 5000, {"MGLEVEL": "0"})
        for line in ("ITER= 5000", "MGLEVEL= 0", "MACH_NUMBER= 0.8"):
            self.assertIn(line, config.splitlines())
        self.assertNotIn("MGLEVEL= 3", config)
        self.assertEqual([(0, -2.0, 0.1)], settled.read_history('"Inner_Iter", "rms[Rho]", "CL"\n0, -2, 0.1\n'))
        good = [(i, -9.0, 0.3 + (i % 2) * 5e-8) for i in range(1500)]
        self.assertTrue(settled.judge(good, 1500)["settled"])
        for bad in (good[:-1], [(i, -7.9, 0.3) for i in range(1500)], [(i, -9.0, 0.3 + i * 1e-9) for i in range(1500)],
                    good[:-1] + [(1499, -9.0, float("nan"))]):
            self.assertFalse(settled.judge(bad, 1500)["settled"])
        self.assertFalse(settled.judge(good[:900], 900)["settled"])
        self.assertLessEqual(settled.spread([{"lift": 0.3}, {"lift": 0.300009}]), settled.LIMIT)
        self.assertGreater(settled.spread([{"lift": 0.3}, {"lift": 0.300011}]), settled.LIMIT)

    def compared(self, threads=lambda asked: asked, ranks=lambda asked, mpi: asked if mpi else 1, same_folder=False):
        """settled.py on a made-up SU2 that settles at once: threads and ranks tell what really ran."""
        settled = settled_proof()
        history = '"Inner_Iter", "rms[Rho]", "CL"\n' + "".join(f"{i}, -9, 0.3\n" for i in range(1000))

        def started(command, case, env):
            (Path(case) / "history.csv").write_text(history)
            mpi = command[0] == "/usr/bin/mpirun"
            cores = ranks(int(command[command.index("-n") + 1]) if mpi else 1, mpi and "mpi-folder" in command[-2])
            lines = f"{'Cores:':>25}{cores:>12} | \nExit Success (SU2_CFD)\n" * (8 if mpi and cores == 1 else 1)
            return 0, lines, "", 1 if mpi else threads(int(command[command.index("-t") + 1]))

        with tempfile.TemporaryDirectory() as top:
            work = Path(top) / "omp-folder"
            for name in ("source/TestCases/euler/naca0012/inv_NACA0012_Roe.cfg",
                         "testcases/euler/naca0012/mesh_NACA0012_inv.su2"):
                (work / name).parent.mkdir(parents=True)
                (work / name).write_bytes(b"x\n")
            digest = hashlib.sha256(b"x\n").hexdigest()
            with mock.patch.multiple(settled, CONFIG_SHA=digest, MESH_SHA=digest, run_watched=started), \
                    contextlib.redirect_stdout(io.StringIO()):
                settled.main([str(work), str(work if same_folder else Path(top) / "mpi-folder"), "--steps", "1000"])
            return json.loads((work / "settled.json").read_text())

    def test_the_settled_comparison_proves_its_threads_and_ranks(self):
        runs = self.compared()["runs"]
        self.assertEqual([1, 2, 4, 8, 1], [run["threads"] for run in runs])
        self.assertEqual([1, 1, 1, 1, 8], [run["ranks"] for run in runs])
        with self.assertRaisesRegex(SystemExit, "8 MPI ranks"):
            self.compared(same_folder=True)
        with self.assertRaisesRegex(SystemExit, "2 threads"):
            self.compared(threads=lambda asked: 1)


def tar_gz(files):
    out = io.BytesIO()
    with tarfile.open(fileobj=out, mode="w") as tar:
        for name, data in files.items():
            info = tarfile.TarInfo(name)
            info.size = len(data)
            tar.addfile(info, io.BytesIO(data))
    return gzip.compress(out.getvalue(), mtime=0)


def zipped(files):
    out = io.BytesIO()
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as pack:
        for name, data in files.items():
            pack.writestr(name, data)
    return out.getvalue()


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


ARCHIVES = ("one-x86_64.tar.gz", "one-aarch64.tar.gz")


class Su2Release(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.addCleanup(self.tmp.cleanup)
        top = self.top = Path(self.tmp.name)
        # run-tests.sh puts temporary folders inside the checkout, where a list of private words is refused
        checkout = mock.patch.object(release, "ROOT", top / "root")
        checkout.start()
        self.addCleanup(checkout.stop)
        sub = repo(top / "sub", {"LICENSE": "sub terms\n"})
        self.source = repo(top / "source", {"COPYING": "lgpl\n", "a.c": "/* x */\n/* BSD terms */\n"})
        git(self.source, "submodule", "add", "-q", sub.as_posix(), "ext")
        git(self.source, "commit", "-qm", "sub")
        self.archives = top / "archives"
        self.archives.mkdir()
        self.archive = tar_gz({"./opt/x/bin/SU2_CFD": b"program"})
        for name in ARCHIVES:
            (self.archives / name).write_bytes(self.archive)
        script = b"PACKAGES=(\n  a=1 b=2\n)\n"
        repo(top / "root", {"build.sh": script.decode()})
        (top / "RELEASE.md").write_bytes(b"page\n")
        self.pins = {"version": "1", "commit": git(self.source, "rev-parse", "HEAD"),
                     "archives": dict.fromkeys(ARCHIVES, hashlib.sha256(self.archive).hexdigest()),
                     "su2_cfd_sha256": dict.fromkeys(ARCHIVES, hashlib.sha256(b"program").hexdigest()),
                     "build_script": "build.sh", "build_script_sha256": hashlib.sha256(script).hexdigest()}
        self.parts = [{"name": "sub", "how": "static", "licence": "x", "files": ["bin/SU2_CFD"],
                       "source_files": [".gitmodules", "COPYING", "a.c", "ext/"],
                       "texts": [{"source": "ext/LICENSE"}, {"source": "a.c", "comment_with": "BSD"}]}]

    def words(self, text="zzprivatezz\n"):
        path = self.top / "words.txt"
        path.write_text(text, encoding="utf-8")
        return release.private_words(path)

    def tar_pin(self):
        """The hash of the unpacked source archive that these pins lead to."""
        blobs = release.Blobs()
        try:
            files, added = release.source_files(self.source, self.pins, (self.top / "root" / "build.sh").read_bytes())
            release.write_source(self.top / "probe.tar.gz", files, blobs, f"su2-{self.pins['version']}-source", added)
        finally:
            blobs.close()
        return hashlib.sha256(gzip.decompress((self.top / "probe.tar.gz").read_bytes())).hexdigest()

    def make(self, out="out", approval=None, words=None, repin=True):
        if repin:
            try:
                self.pins["source_tar_sha256"] = self.tar_pin()
            except release.Refusal:
                self.pins["source_tar_sha256"] = "0" * 64  # make then refuses for the same reason
        return release.make(self.archives, self.source, self.top / out, self.pins, self.parts,
                            root=self.top / "root", template=self.top / "RELEASE.md", approval=approval,
                            words=words or self.words())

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
        (self.archives / ARCHIVES[0]).write_bytes(b"other")
        self.refused("SHA-256 differs: one-x86_64.tar.gz")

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

    def without_ext(self):
        self.parts[0]["texts"] = [{"source": "a.c", "comment_with": "BSD"}]
        self.parts[0]["source_files"] = [".gitmodules", "COPYING", "a.c"]
        self.pins["source_exclude"] = ["ext"]

    def test_the_source_archive_holds_the_recipe_and_what_was_left_out(self):
        self.without_ext()
        self.make()
        with tarfile.open(self.top / "out" / "su2-1-source.tar.gz") as tar:
            inside = {n: tar.extractfile(f"su2-1-source/CFD-Workbench/{n}").read() for n in ("build.sh", "SOURCE-LEFT-OUT.txt")}
        for name, data in inside.items():
            self.assertEqual((self.top / "out" / name).read_bytes(), data)
        self.assertIn(b"\next\n", inside["SOURCE-LEFT-OUT.txt"])

    def test_every_file_of_the_source_archive_has_a_component(self):
        self.parts[0]["source_files"].remove("a.c")
        self.refused("no component: a.c")
        self.parts[0]["source_files"] += ["a.c", "gone.c"]
        self.refused("not there: gone.c")

    def test_borrowed_code_in_the_source_archive_is_named(self):
        for text in ("/* BSD terms */ // Based on http://stackoverflow.com/questions/1\n",
                     "/* BSD terms */ /* this is based\n   on https://github.com/x/y. */\n",
                     "/* BSD terms */ /* All functions are based on the\n  program X of Y. */\n",
                     "/* BSD terms */ # based on the following code:\n"):
            (self.source / "a.c").write_bytes(text.encode())
            git(self.source, "commit", "-qam", "borrowed")
            self.pins["commit"] = git(self.source, "rev-parse", "HEAD")
            self.refused("borrowed code without its own component: a.c")
        self.parts.append({**self.parts[0], "files": [], "borrowed": True, "source_files": ["a.c"]})
        self.make("named")
        self.parts.pop()
        self.parts[0]["cites"] = ["a.c"]
        self.make("cited")
        self.parts[0]["cites"] = ["a.c", "b.c"]
        self.refused("not there: b.c")

    def test_source_exclude_leaves_the_folder_out_and_says_so(self):
        self.without_ext()
        self.assertIn("SOURCE-LEFT-OUT.txt", self.make())
        with tarfile.open(self.top / "out" / "su2-1-source.tar.gz") as tar:
            self.assertNotIn("su2-1-source/ext/LICENSE", tar.getnames())

    def test_source_exclude_that_matches_nothing(self):
        self.pins["source_exclude"] = ["ex"]
        self.refused("nothing to leave out")

    def test_a_missing_pin_writes_no_release_set(self):
        for key in ("archives", "su2_cfd_sha256"):
            kept = self.pins[key]
            self.pins[key] = {**kept, ARCHIVES[1]: None}
            self.refused("not pinned")
            self.pins[key] = kept

    def test_wrong_program_hash(self):
        self.pins["su2_cfd_sha256"] = dict.fromkeys(ARCHIVES, "0" * 64)
        self.refused("SHA-256 differs: SU2_CFD")

    def test_source_holds_the_markers_that_su2_reads_offline(self):
        self.make()
        oid = git(self.source / "ext", "rev-parse", "HEAD")
        with tarfile.open(self.top / "out" / "su2-1-source.tar.gz") as tar:
            self.assertIn(f"su2-1-source/ext/{oid}", tar.getnames())
        self.without_ext()
        self.make("left")
        with tarfile.open(self.top / "left" / "su2-1-source.tar.gz") as tar:
            self.assertEqual([f"su2-1-source/ext/{oid}"], [n for n in tar.getnames() if "/ext/" in n])

    def planted(self, files):
        """The findings of a folder that holds these files, with one made-up private word."""
        folder = self.top / "planted"
        folder.mkdir(exist_ok=True)
        for old in folder.iterdir():
            old.unlink()
        for name, data in files.items():
            (folder / name).write_bytes(data)
        return release.scan(folder, self.words("# ours\nzzprivatezz\n"))

    def test_the_scan_finds_a_planted_word_in_each_container(self):
        word = b"by ZZPrivateZZ here"
        inner = zipped({"a/run.log": word})
        for files in ({"page.md": word},
                      {"b.tar.gz": tar_gz({"bin/SU2_CFD": b"\0" + word + b"\0"})},
                      {"x-source.tar.gz": tar_gz({"ext/FADO/data.zip": inner})},
                      {"b.tar.gz": tar_gz({"bin/FADO/data.zip": inner})},
                      {"b.tar.gz": tar_gz({"zzprivatezz/empty": b""})},
                      {"zzprivatezz.txt": b""}):
            found = self.planted(files)
            self.assertTrue(found, list(files))
            self.assertNotIn("zzprivatezz", " ".join(found).lower())
        self.assertFalse(self.planted({"page.md": b"nothing here, azzprivatezzb"}))

    def test_the_scan_finds_mail_and_home_paths_that_the_source_does_not_hold(self):
        mail, home = b"a.person@host.example", b"/home/somebody/x"
        for text in (mail, home, b"C:" + b"\\Users" + b"\\somebody"):
            self.assertTrue(self.planted({"b.tar.gz": tar_gz({"f": zipped({"g": text})})}), text)
        upstream = tar_gz({"AUTHORS": mail + b" " + home})
        self.assertFalse(self.planted({"x-source.tar.gz": upstream, "b.tar.gz": tar_gz({"f": mail + b"\n" + home})}))

    def test_a_container_that_cannot_be_opened_is_a_finding_unless_the_source_holds_it(self):
        broken = b"PK\x03\x04broken"
        self.assertTrue(self.planted({"b.tar.gz": tar_gz({"d.zip": broken})}))
        self.assertFalse(self.planted({"x-source.tar.gz": tar_gz({"d.zip": broken}), "b.tar.gz": tar_gz({"d.zip": broken})}))

    def test_an_allowed_text_and_an_unusable_list(self):
        words = self.words("ours\nallow: theirs and ours\n")
        folder = self.top / "allowed"
        folder.mkdir()
        (folder / "f").write_bytes(b"theirs and ours")
        self.assertFalse(release.scan(folder, words))
        for text in ("", "# only a note\n", "ab\n"):
            with self.assertRaises(release.Refusal):
                self.words(text)
        with self.assertRaisesRegex(release.Refusal, "outside the repository"):
            release.private_words(self.top / "root" / "build.sh")

    def test_without_a_list_the_general_patterns_alone(self):
        folder = self.top / "general"
        folder.mkdir()
        (folder / "f").write_bytes(b"zzprivatezz a.person@host.example /home/somebody/x")
        found = release.scan(folder, release.private_words(None), machine=("nobodyhere", "nohost"))
        self.assertEqual(2, len(found), found)
        (folder / "f").write_bytes(b"built by zzuser on ZZHOST")
        found = release.scan(folder, release.private_words(None), machine=("zzuser", "zzhost.example"))
        self.assertEqual(2, len(found), found)
        self.assertNotIn("zzuser", " ".join(found))
        (folder / "x-source.tar.gz").write_bytes(tar_gz({"a": b"zzuser zzhost"}))
        self.assertFalse(release.scan(folder, release.private_words(None), machine=("zzuser", "zzhost")))

    def test_a_receipt_only_after_a_clean_scan_with_words(self):
        folder, note = self.top / "draft", self.top / "receipt.txt"
        folder.mkdir()
        (folder / "f").write_bytes(b"clean")
        with self.assertRaisesRegex(release.Refusal, "needs the list"):
            release.receipt(folder, note, release.private_words(None))
        with self.assertRaisesRegex(release.Refusal, "outside the draft"):
            release.receipt(folder, folder / "r", self.words())
        release.receipt(folder, note, self.words())
        lines = note.read_text().splitlines()
        self.assertIn(f"{hashlib.sha256(b'clean').hexdigest()}  f", lines)
        self.assertIn("# findings: 0", lines)
        self.assertTrue([x for x in lines if x.startswith("# date: 2")])
        note.unlink()
        (folder / "f").write_bytes(b"zzprivatezz")
        with self.assertRaisesRegex(release.Refusal, "private"):
            release.receipt(folder, note, self.words())
        self.assertFalse(note.exists())

    def test_source_writes_the_set_without_archives_and_sums(self):
        self.pins["source_tar_sha256"] = self.tar_pin()
        names = release.source_only(self.source, self.top / "src", self.pins, self.parts, release.private_words(None),
                                    root=self.top / "root", template=self.top / "RELEASE.md")
        self.assertEqual(sorted(names), sorted(p.name for p in (self.top / "src").iterdir()))
        self.assertIn("su2-1-source.tar.gz", names)
        self.assertIn("THIRD-PARTY-LICENSES.txt", names)
        self.assertFalse(set(ARCHIVES) & set(names))
        self.assertNotIn("SHA256SUMS", names)

    def preview(self, words="zzprivatezz\n"):
        return release.preview(self.source, self.top / "pre", self.pins, self.parts, self.words(words),
                               self.top / "receipt.txt", root=self.top / "root", template=self.top / "RELEASE.md")

    def test_another_source_than_the_pinned_one_writes_no_set(self):
        self.pins["source_tar_sha256"] = "0" * 64
        self.refused("SHA-256 differs: the source archive", repin=False)

    def test_preview_writes_a_receipt_with_the_hashes_before_any_upload(self):
        self.pins["source_tar_sha256"] = self.tar_pin()
        self.preview()
        lines = (self.top / "receipt.txt").read_text().splitlines()
        self.assertIn(f"{self.pins['source_tar_sha256']}  source.tar (unpacked)", lines)
        self.assertIn("# findings: 0", lines)
        self.assertIn(f"# commit: {git(self.top / 'root', 'rev-parse', 'HEAD')}", lines)
        built = (self.top / "pre" / "build.sh").read_bytes()
        self.assertIn(f"{hashlib.sha256(built).hexdigest()}  build.sh", lines)

    def test_preview_scans_only_what_is_committed(self):
        self.pins["source_tar_sha256"] = self.tar_pin()
        repo(self.top / "other", {"x": "1\n"})
        (self.top / "root" / "build.sh").write_bytes(b"PACKAGES=(\n  a=1 b=2\n)\n# changed\n")
        with self.assertRaisesRegex(release.Refusal, "not committed"):
            self.preview()
        self.assertFalse((self.top / "receipt.txt").exists())

    def test_both_processors_are_required_by_name(self):
        for key in ("archives", "su2_cfd_sha256"):
            self.pins[key] = {ARCHIVES[0]: self.pins[key][ARCHIVES[0]]}
        (self.archives / ARCHIVES[1]).unlink()
        self.refused("aarch64")

    def test_every_installed_file_has_a_component(self):
        def found(files, parts=self.parts):
            path = self.top / "walk.tar.gz"
            path.write_bytes(tar_gz({f"./opt/cfdw/su2-8.5.0/{name}": data for name, data in files.items()}))
            return release.without_component(path, parts)

        program = {"bin/SU2_CFD": b"program"}
        self.assertEqual([], found(program))
        self.assertRegex(" ".join(found({**program, "bin/new.py": b""})), "no component: bin/new.py")
        self.assertRegex(" ".join(found({**program, "share/x": b""})), "no component: .*share/x")
        self.assertRegex(" ".join(found({**program, "share/bin/SU2_CFD": b""})), "no component: share/bin/SU2_CFD")
        self.assertRegex(" ".join(found({})), "not there: bin/SU2_CFD")
        part = {**self.parts[0], "files": ["bin/SU2_CFD", "bin/a.py", "bin/own/"]}
        for name in ("bin/a.py", "bin/own/b.py"):
            files = {**program, "bin/a.py": b"", "bin/own/b.py": b"", name: b"# original source: http://stackoverflow.com/x\n"}
            self.assertRegex(" ".join(found(files, [part])), f"borrowed.*{name}")
            borrowed = {"name": "x", "borrowed": True, "files": [name]}
            self.assertEqual([], found(files, [part, borrowed]))
        self.parts[0]["files"] = ["other"]
        self.refused("no component: bin/SU2_CFD")

    def test_a_built_archive_is_compared_with_its_pin_before_the_upload(self):
        (self.archives / ARCHIVES[1]).unlink()
        release.check_built(self.archives, self.pins, self.parts)
        (self.archives / ARCHIVES[0]).write_bytes(tar_gz({"./opt/x/bin/SU2_CFD": b"another"}))
        with self.assertRaisesRegex(release.Refusal, "SHA-256 differs"):
            release.check_built(self.archives, self.pins, self.parts)
        for digests in (self.pins["archives"], self.pins["su2_cfd_sha256"]):
            digests.update(dict.fromkeys(ARCHIVES))
        release.check_built(self.archives, self.pins, self.parts)  # a trial has no pins
        workflow = (HERE.parents[1] / ".github" / "workflows" / "su2-release.yml").read_text(encoding="utf-8")
        build = workflow[workflow.index("\n  build:"):workflow.index("\n  offline:")]
        self.assertLess(build.index("release.py check"), build.index("upload-artifact"))

    def test_terms_that_nobody_found_refuse_check_and_make(self):
        for terms in ("terms not found", "Not found", "unknown", ""):
            self.parts[0]["licence"] = terms
            self.refused("terms not found: sub")
            with self.assertRaisesRegex(release.Refusal, "terms not found: sub"):
                release.check_built(self.archives, self.pins, self.parts)

    def test_the_upload_is_compared_with_the_receipt_of_the_laptop(self):
        self.pins["source_tar_sha256"] = self.tar_pin()
        self.preview()
        noted = (self.top / "receipt.txt").read_text()
        commit = git(self.top / "root", "rev-parse", "HEAD")
        folder = self.top / "set"
        release.source_only(self.source, folder, self.pins, self.parts, release.private_words(None),
                            root=self.top / "root", template=self.top / "RELEASE.md")
        release.compare(folder, noted, self.pins, commit)
        for name in ("SHA256SUMS", ARCHIVES[0]):  # the draft holds these too; the pins judge them
            (folder / name).write_bytes(b"x")
        release.compare(folder, noted.replace("\n", "\r\n"), self.pins, commit)
        lines = noted.splitlines(keepends=True)
        for n, line in enumerate(lines):
            with self.assertRaises(release.Refusal, msg=line):
                release.compare(folder, "".join(lines[:n] + lines[n + 1:]), self.pins, commit)
            if line[0] != "#":
                with self.assertRaises(release.Refusal, msg=line):
                    release.compare(folder, noted.replace(line, "0" * 64 + line[64:]), self.pins, commit)
        for wrong in ("", "zzprivatezz\n" + noted, noted + "0" * 64 + "  other.txt\n", noted + lines[-1]):
            with self.assertRaises(release.Refusal) as caught:
                release.compare(folder, wrong, self.pins, commit)
            self.assertNotIn("zzprivatezz", str(caught.exception))
        with self.assertRaisesRegex(release.Refusal, "another commit"):
            release.compare(folder, noted, self.pins, "0" * 40)
        (folder / "more.txt").write_bytes(b"")
        with self.assertRaises(release.Refusal):
            release.compare(folder, noted, self.pins, commit)

    def test_the_receipt_can_hold_only_hashes_and_known_names(self):
        commit, digest = "a" * 40, "b" * 64
        good = release.receipt_lines("1", commit, digest, {"RELEASE.md": digest})
        self.assertEqual(digest, release.read_receipt("\n".join(good))[1]["RELEASE.md"])
        for name in ("zzprivatezz", "D:/folder/RELEASE.md", "RELEASE.md zzprivatezz"):
            with self.assertRaises(release.Refusal):
                release.receipt_lines("1", commit, digest, {name: digest})
        with self.assertRaises(release.Refusal):
            release.receipt_lines("zz private", commit, digest, {"RELEASE.md": digest})

    def test_the_workflow_compares_with_the_receipt_before_any_upload_and_before_the_draft(self):
        workflow = (HERE.parents[1] / ".github" / "workflows" / "su2-release.yml").read_text(encoding="utf-8")
        self.assertIn("RECEIPT: ${{ inputs.receipt }}", workflow)
        self.assertEqual(2, workflow.count("${{ inputs."))  # only in env, never inside a script
        self.assertLess(workflow.index("release.py compare"), workflow.index("upload-artifact"))
        draft = workflow[workflow.index("\n  draft:"):]
        self.assertLess(draft.index("release.py compare"), draft.index("gh release create"))

    def test_preview_tells_only_file_and_count(self):
        self.pins["source_tar_sha256"] = self.tar_pin()
        with self.assertRaises(release.Refusal) as caught:
            self.preview("sub terms\nzzprivatezz\n")
        message = str(caught.exception)
        self.assertRegex(message, r"\d+ in su2-1-source\.tar\.gz")
        for hidden in ("sub terms", "ext/LICENSE", "!"):
            self.assertNotIn(hidden, message)
        self.assertFalse((self.top / "receipt.txt").exists())

    def test_the_draft_is_written_from_main_only(self):
        workflow = (HERE.parents[1] / ".github" / "workflows" / "su2-release.yml").read_text(encoding="utf-8")
        self.assertIn("if: needs.gate.outputs.pinned == 'true' && github.ref == 'refs/heads/main'", workflow)

    def test_no_python_tool_of_su2_is_published(self):
        components = json.loads((HERE / "components.json").read_text(encoding="utf-8"))
        kept = release.in_variant(components, "omp")
        installed = [name for part in kept for name in part.get("files", [])]
        self.assertEqual(["bin/SU2_CFD", "bin/SU2_DEF", "bin/SU2_DOT", "bin/SU2_GEO", "bin/SU2_SOL"],
                         sorted(n for n in installed if n.startswith("bin/")))
        self.assertFalse([n for n in installed if n.endswith((".py", "/"))])
        left_out = json.loads((HERE / "pins-omp.json").read_text(encoding="utf-8"))["source_exclude"]
        for name in ("SU2_PY", "externals/FADO"):
            self.assertIn(name, left_out)
        named = " ".join(json.dumps(part) for part in kept)
        for name in ("filelock", "switch.py", "bunch", "ordered_dict", "which.py", "redirect", "data.py", "FADO", "terms not found"):
            self.assertNotIn(name, named)
        self.assertIn("SU2_PY", (HERE / "RELEASE-omp.md").read_text(encoding="utf-8"))

    def test_the_recipe_does_not_ask_for_what_was_left_out(self):
        recipe = (HERE.parents[1] / "docs/proof/su2-build-omp/build.sh").read_text(encoding="utf-8")
        for line in ("subdir('SU2_PY')", "subdir('UnitTests')",
                     "catch2_dep = declare_dependency(include_directories: 'externals/catch2/')"):
            self.assertEqual(1, recipe.count(f'"{line}"'), line)
            self.assertIn(line, release.LEFT_OUT)
        self.assertNotIn("FADO", recipe)
        # the notices that lie in the archive name what is compiled in
        notice = recipe[recipe.index("notice() {"):recipe.index("\npack() {")]
        for part in json.loads((HERE / "components.json").read_text(encoding="utf-8")):
            if part["how"].startswith("header code") and "omp" not in part.get("not_in", []):
                self.assertIn(part["name"], notice)
        workflow = (HERE.parents[1] / ".github" / "workflows" / "su2-release.yml").read_text(encoding="utf-8")
        self.assertNotIn("externals/FADO", workflow)

    def test_no_source_archive_without_its_pin(self):
        with self.assertRaisesRegex(release.Refusal, "not pinned: source_tar_sha256"):
            release.source_only(self.source, self.top / "src", self.pins, self.parts, release.private_words(None),
                                root=self.top / "root", template=self.top / "RELEASE.md")
        self.assertFalse((self.top / "src").exists())

    def test_a_scan_with_words_tells_only_file_and_count_in_subfolders_too(self):
        folder = self.top / "run"
        (folder / "one").mkdir(parents=True)
        (folder / "one" / "b.tar.gz").write_bytes(tar_gz({"inner/log.txt": b"zzprivatezz and /home/somebody/x"}))
        with self.assertRaises(release.Refusal) as caught:
            release.require_clean(folder, self.words())
        self.assertRegex(str(caught.exception), r"2 in one/b\.tar\.gz")
        self.assertNotIn("inner", str(caught.exception))
        with self.assertRaisesRegex(release.Refusal, r"1 in one/b\.tar\.gz"):
            release.require_clean(folder, self.words(), words_only=True)
        release.require_clean(folder, self.words("zzabsent\n"), words_only=True)
        note = self.top / "run-receipt.txt"
        release.receipt(folder, note, self.words("zzabsent\n"), words_only=True)
        self.assertIn("  one/b.tar.gz", note.read_text())

    def test_a_private_word_stops_make(self):
        self.refused("private", words=self.words("sub terms\n"))

    def test_the_omp_variant_passes_and_pins_its_build_script(self):
        components = json.loads((HERE / "components.json").read_text(encoding="utf-8"))
        kept = release.in_variant(components, "omp")
        self.assertFalse(release.gate(kept, None))
        self.assertFalse([p["name"] for p in kept if "METIS" in p["name"] or "TecIO" in p["name"]])
        pins = json.loads((HERE / "pins-omp.json").read_text(encoding="utf-8"))
        recipe = release.text_bytes(HERE.parents[1] / pins["build_script"])
        self.assertEqual(pins["build_script_sha256"], hashlib.sha256(recipe).hexdigest())
        self.assertNotIn(b"-Dwith-mpi=enabled", recipe)
        self.assertIn(b"-Denable-cgns=false", recipe)
        # SU2 8.5.0 needs an include directory three steps under the root without CGNS; relative, never $work
        self.assertIn(b'export CXXFLAGS="$CFLAGS -I../source/SU2_CFD/src/interfaces"', recipe)
        self.assertFalse([p["name"] for p in kept if "CGNS" in p["name"]])
        self.assertEqual(set(pins["archives"]), set(pins["su2_cfd_sha256"]))
        self.assertRegex(pins.get("source_tar_sha256", ""), "^[0-9a-f]{64}$")
        for digest in pins["su2_cfd_sha256"].values():
            self.assertRegex(digest, "^[0-9a-f]{64}$")
        # before its trial a recipe has no archive hashes and no proven run; make refuses then
        if pins["proven_run"] is None:
            self.assertEqual({None}, set(pins["archives"].values()))
        else:
            for digest in pins["archives"].values():
                self.assertRegex(digest or "", "^[0-9a-f]{64}$")
        check = proof("check_absent")
        for folder in pins["source_exclude"]:
            self.assertTrue(check.bad_paths(f"../source/{folder}/a.h"), folder)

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
