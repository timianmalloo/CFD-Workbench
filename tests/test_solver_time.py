"""Fast ring (stdlib unittest, target <2 s). Live WSL trials are separate qualification runs."""
import json
import math
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from tools.solver_time import cases, machine, metrics, runner


def history(count=32):
    return [(i, 2.9, 0.0, (1e-8, 1e-8, 1e-8)) for i in range(1, count + 1)]


class EvidenceTests(unittest.TestCase):
    def test_terminal_window_and_residuals_are_joint(self):
        self.assertAlmostEqual(2.9, metrics.assess(history(), "foam-cpu")["cd"])
        for column, value in [(0, 2), (1, 3.2), (1, -1.), (1, math.nan), (2, .12),
                              (3, (1e-8, 1e-4, 1e-8)), (3, (1e-9, math.inf, 1e-9))]:
            rows = history()
            row = list(rows[-2])
            row[column] = value
            rows[-2] = tuple(row)
            with self.subTest(column=column, value=value), self.assertRaises(ValueError):
                metrics.assess(rows, "foam-cpu")
        with self.assertRaises(ValueError):
            metrics.assess(history(29), "foam-cpu")
        rows = history()
        rows[-1] = (32, 2.9, 0.0, (1e-7, 1e-8, 1e-9))
        with self.assertRaises(ValueError):
            metrics.assess(rows, "su2-cpu")

    def test_no_native_or_disagreement_never_qualifies(self):
        base = {"cd": 3., "cl": 0.}
        self.assertTrue(metrics.agrees("su2-cpu", {"cd": 3.1, "cl": 0.}, base))
        self.assertFalse(metrics.agrees("foam-gpu", {"cd": 3.1, "cl": 0.}, base))
        self.assertFalse(metrics.agrees("su2-cpu", {"cd": 3.2, "cl": 0.}, base))
        self.assertFalse(metrics.agrees("su2-cpu", base, None))
        self.assertFalse(metrics.agrees("su2-cpu", {"cd": 3., "cl": -.002}, base))

    @patch.object(runner, "active_solvers", return_value=[])
    @patch.object(runner, "solve", return_value={"cd": 2.9, "cl": .0})
    def test_native_timed_result_must_agree_with_its_own_warmup(self, _solve, _active):
        sample = (Path("unused"), "foam-cpu", 2048)
        warmup, _ = runner.attempt(*sample, 0, None, False)
        self.assertEqual("pass", warmup["status"])
        for ref in (None, {"cd": 3.0, "cl": .0}):
            row, _ = runner.attempt(*sample, 1, ref, True)
            self.assertEqual("disagreed", row["status"])

    @unittest.skipUnless(sys.platform.startswith("linux"), "wait4 is used in the Linux guest")
    def test_cpu_and_rss_are_measured(self):
        with tempfile.TemporaryDirectory() as tmp:
            usage = {}
            runner.execute(["/bin/echo", "ready"], Path(tmp), {}, "child", usage=usage)
            self.assertGreater(usage["peakRssKiB"], 0)
            self.assertGreaterEqual(usage["cpuSeconds"], 0)

    @patch.object(runner, "active_solvers", return_value=[])
    @patch.object(runner, "solve", side_effect=FileNotFoundError(2, "missing", "/private/user/solver"))
    def test_public_reason_contains_no_filename(self, _solve, _active):
        row, result = runner.attempt(Path("unused"), "foam-cpu", 2048, 0, None, False)
        self.assertEqual("failed", row["status"])
        self.assertNotIn("private", result["reason"])

    def test_build_invalidation_includes_runtime_libraries_and_tools(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(machine, "FOAM", Path(tmp)):
            root = Path(tmp) / "platforms/test"
            for d in ("bin", "lib"):
                (root / d).mkdir(parents=True)
            exe = root / "bin/simpleFoam"
            check = exe.with_name("checkMesh")
            for p in (exe, check):
                p.write_bytes(b"fixture")
            for lib in machine.FOAM_LIBS:
                (root / "lib" / f"lib{lib}.so").write_bytes(b"fixture")
            with patch.object(machine, "WRAPPER", exe), patch.object(machine.os, "access", return_value=True):
                before = machine.builds()["foam-cpu"]
                (root / "lib/libfiniteVolume.so").write_bytes(b"new build")
                self.assertNotEqual(before, machine.builds()["foam-cpu"])
                with patch.object(machine.os, "access", side_effect=lambda path, mode: path != check):
                    self.assertNotIn("foam-cpu", machine.builds())

    def test_gpu_requires_computation(self):
        for log in ("ENABLE_CUDA= YES", "GPU ILU scheduling", "type: seqaijcusparse\nMatMult 0 0 100"):
            with self.assertRaises(ValueError):
                metrics.kernel_count(log, "su2-gpu")
        report = ("Time (%),Total Time (ns),Instances,Avg (ns),Name\n"
                  '90,1807,620,2.91,"void <unnamed>::BlockLDU_SpMV_kernel<double>(x, y)"\n')
        self.assertEqual(620, metrics.kernel_count(report, "su2-gpu"))
        csr = report.replace("<unnamed>::BlockLDU_SpMV_kernel", "cusparse::csrmv_v3_kernel")
        self.assertEqual(620, metrics.kernel_count(csr, "foam-gpu"))
        with self.assertRaises(ValueError):
            metrics.kernel_count(csr.replace("csrmv_v3_kernel", "vector_scalar_multiply_kernel"), "foam-gpu")
        for text in (report, report.replace("620", "0"), report.replace("1807", "0")):
            with self.assertRaises(ValueError):
                metrics.kernel_count(text, "foam-gpu")
        with self.assertRaises(ValueError):
            metrics.kernel_count(report.replace("620", "0"), "su2-gpu")

    def test_fresh_inputs_and_matched_grids(self):
        with tempfile.TemporaryDirectory() as root:
            root = Path(root)
            self.assertRaises(ValueError, cases.emit, root / "bad", "foam-cpu", 4096)
            for route in machine.ROUTES:
                path = root / route
                cases.emit(path, route, 2048)
                with self.assertRaises(FileExistsError):
                    cases.emit(path, route, 2048)
                if route.startswith("foam"):
                    points = (path / "constant/polyMesh/points").read_text()
                    self.assertIn("4224\n(", points)
                    solution = (path / "system/fvSolution").read_text()
                    self.assertEqual("aijcusparse" in solution, route == "foam-gpu")
                    self.assertNotIn("preconditioner always", solution)
                else:
                    mesh = (path / "case.su2").read_text()
                    self.assertIn("NELEM= 2048", mesh)
                    self.assertIn("NPOIN= 2112", mesh)
                    self.assertEqual("ENABLE_CUDA= YES" in (path / "case.cfg").read_text(), route == "su2-gpu")

    def test_absent_gpu_and_understated_resources(self):
        with patch.object(machine, "gpu_info", return_value=None), \
             patch.object(machine, "builds", return_value={"foam-cpu": "a" * 64}), \
             patch.object(machine, "cpu_info", return_value=("arm64", "fixture", 8, 8192, 2048)), \
             patch.object(machine, "power", return_value="ac-balanced"):
            device = machine.probe()
        self.assertIsNone(device["gpu"])
        self.assertEqual("cfdw.machine/1", device["schema"])
        self.assertEqual(["foam-cpu"], machine.available(device))
        self.assertEqual([], machine.available(dict(device, freeRamMiB=2047)))
        self.assertNotIn("hostname", json.dumps(device))

    def test_lease_cannot_overwrite_or_release_another_owner(self):
        with tempfile.TemporaryDirectory() as root:
            root = Path(root)
            flag = root / "SOLVER-BUSY"
            with runner.lease(root):
                with self.assertRaises(RuntimeError), runner.lease(root):
                    self.fail("lease collision")
                flag.write_text("different owner")
            self.assertEqual("different owner", flag.read_text())
            flag.unlink()
            (root / "JOIN-HOLD").touch()
            with self.assertRaises(RuntimeError), runner.lease(root):
                self.fail("join lock ignored")
            self.assertFalse(flag.exists())

    def test_driver_records_failed_or_noisy_measurements_without_retry(self):
        from tools.solver_time import campaign
        device = dict(builds={"foam-cpu": "a" * 64}, freeRamMiB=4096, power="ac-test", gpu=None)
        with tempfile.TemporaryDirectory() as tmp, patch.object(machine, "probe", return_value=device), \
             patch.object(runner, "attempt") as attempt, patch.object(machine, "power", return_value="ac-test"):
            def sample(root, route, size, number, reference, witnessed):
                return (dict(round=number, wallMs=number + 1, status="timeout" if number == 2 else "pass",
                             witness="none" if number == 2 else "native"), {"cd": 2.9, "cl": .0})
            attempt.side_effect = sample
            packet = campaign.measure(Path(tmp), device, [2048], ["foam-cpu"], False)
            rows = packet["series"][0]["attempts"]
            self.assertEqual(list(range(6)), [a["round"] for a in rows])
            self.assertEqual("timeout", rows[2]["status"])
            self.assertEqual(6, attempt.call_count)

    def test_replayable_control_example(self):
        doc = (Path(__file__).resolve().parents[1] / "docs/design/solver-time.md").read_text(encoding="utf8")
        samples = [json.loads(chunk.split("```")[0]) for chunk in doc.split("```json")[1:]]
        self.assertEqual(2, len(samples))
        self.assertEqual(samples[0], samples[1]["machine"])
        self.assertEqual("cfdw.solver-time/1", samples[1]["schema"])
        self.assertEqual(6, len(samples[1]["series"][0]["attempts"]))
        self.assertEqual(machine.FLOOR, samples[1]["series"][0]["ramMiB"])

    @unittest.skipUnless(sys.platform.startswith("linux"), "live process-group contract runs in WSL")
    def test_process_timeout_reaps_group(self):
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(TimeoutError):
                runner.execute(["/bin/sh", "-c", "sleep 10 & wait"], Path(tmp), {}, "timeout", .15)
            self.assertTrue((Path(tmp) / "timeout.log").exists())
