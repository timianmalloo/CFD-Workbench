"""Fast ring (<1 s). Live 75,078-cell runs are manual qualification, several minutes each."""
import unittest

from tools.solver_time import root_section as rs


class ProductSectionTests(unittest.TestCase):
    def test_native_gate_is_more_than_a_success_exit(self):
        row = dict(runKey=rs.KEY, caseKind="2D section case", state="Completed", convergedLabel="Converged",
                   meshGate=dict(passed=True, isScreenOnly=False), meshObserved=dict(cells=75078),
                   section=dict(datBlake3=rs.DAT, stagedDatBlake3=rs.DAT, ribbonBlake3=rs.RIBBON,
                                stagedRibbonBlake3=rs.RIBBON),
                   residualSummary=dict(criterionMet=True, ranToIterationLimit=False))
        rs.verify_entry(row)
        for field, value in (("meshGate", {"passed": True, "isScreenOnly": True}),
                             ("runKey", "0"*64), ("convergedLabel", None),
                             ("section", dict(row["section"], stagedDatBlake3="wrong")),
                             ("residualSummary", dict(row["residualSummary"], ranToIterationLimit=True))):
            with self.subTest(field=field), self.assertRaises(ValueError):
                rs.verify_entry(dict(row, **{field: value}))

    def test_comparison_uses_actual_windows_not_the_caps(self):
        native = {"cl": .32, "cd": .012, "clBand": .00002, "cdBand": .0000003}
        self.assertTrue(rs.agrees(dict(native, cl=.32001), native))
        self.assertFalse(rs.agrees(dict(native, cd=.012001), native))
        self.assertFalse(rs.agrees(dict(native, cl=.3201), native))
        self.assertFalse(rs.agrees(dict(native, cl=float("nan")), native))

    def test_preconditioner_pair_has_one_device_difference(self):
        a = rs.pressure("foam-petsc-cpu", False)
        b = rs.pressure("foam-gpu", False)
        self.assertEqual(a, b.replace("aijcusparse", "aij"))
        for required in ("pc_type gamg", "ksp_type cg", "mg_levels_ksp_type chebyshev",
                         "mg_coarse_pc_type lu", "ksp_error_if_not_converged true"):
            self.assertIn(required, a)
        self.assertNotIn("ksp_view", b)
        self.assertIn("ksp_view", rs.pressure("foam-gpu", True))
        # petscSolver.C reads options via get<string>. Integer dictionary tokens fail before KSP.
        for trace in (True, False):
            self.assertIn('pc_gamg_agg_nsmooths "1";', rs.pressure("foam-petsc-cpu", trace))
            self.assertIn('mg_levels_ksp_max_it "2";', rs.pressure("foam-gpu", trace))

    def test_every_pressure_correction_must_meet_the_actual_tolerance(self):
        p = "PETSc-cg:  Solving for p, Initial residual = 1, Final residual = 0.009, No Iterations 100\n"
        velocity = "".join(f"smoothSolver: Solving for {field}, Initial residual = 1, Final residual = 0.08, No Iterations 2\n"
                           for field in ("Ux", "Uz", "nuTilda"))
        log = "Time = 1\n" + velocity + p * 3
        self.assertEqual(100, rs.linear_checks(log, "foam-gpu", 1))
        banner = "trapFpe: Floating point exception trapping enabled (FOAM_SIGFPE).\n"
        self.assertEqual(100, rs.linear_checks(banner + log, "foam-gpu", 1))
        for bad in (log.replace("100", "5000", 1), log.replace("0.009", "0.02", 1),
                    log.replace("PETSc-cg", "GAMG", 1), log * 2, log + "PETSC ERROR: diverged",
                    banner + log + "Floating point exception (core dumped)", log.replace("0.08", "0.11", 1),
                    log.replace("nuTilda", "Uz"), log.replace("No Iterations 2", "No Iterations 1000")):
            with self.assertRaises(ValueError):
                rs.linear_checks(bad, "foam-gpu", 1)
        with self.assertRaises(ValueError):
            rs.linear_checks("Time = 1\n" + velocity + p * 2 + "Time = 2\n" + velocity + p * 4,
                             "foam-gpu", 2)

    def test_section_budget_applies_to_only_the_memory_classes_used(self):
        self.assertTrue(rs.fits({"freeRamMiB": 4096, "gpu": None}, "foam-cpu"))
        self.assertFalse(rs.fits({"freeRamMiB": 4095, "gpu": None}, "foam-cpu"))
        self.assertFalse(rs.fits({"freeRamMiB": 8192, "gpu": {"freeVramMiB": 4095}}, "foam-gpu"))

    def test_exact_paired_terminal_write_is_not_an_extra_solve(self):
        rows = [{"Time": str(i), "value": str(i * .5)} for i in (1, 2, 3)]
        end = "Time = 3\n    Stopping calculation\n    Writing fields\n\nEnd\n"
        doubled = rows + [dict(rows[-1])]
        self.assertFalse(rs.check_history([1, 2, 3], rows, rows, end))
        self.assertTrue(rs.check_history([1, 2, 3], doubled, doubled, end))
        for trailer in ("\nFinalizing PETSc\n", "\n\tCommand being timed: simpleFoam\n"):
            self.assertTrue(rs.check_history([1, 2, 3], doubled, doubled, end + trailer))
        self.assertEqual(4, len(doubled))
        for x, y, log in ((rows, doubled, end), (doubled, rows, end),
                          (doubled, rows + [dict(rows[-1], value="changed")], end),
                          (rows[:2] + rows[1:], doubled, end),
                          (doubled + rows[-1:], doubled + rows[-1:], end),
                          (doubled, doubled, end.replace("Writing fields", "")),
                          (doubled, doubled, "Stopping calculation\nWriting fields\nTime = 3\nEnd\n")):
            with self.assertRaises(ValueError):
                rs.check_history([1, 2, 3], x, y, log)
