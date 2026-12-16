"""Fast ring (<1 s). The actual fixed-work section diagnostic runs only by explicit invocation."""
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from tools.solver_time import section


class SectionTests(unittest.TestCase):
    def test_diagnostic_rejects_counts_from_suffixes_or_unrelated_fields(self):
        foam = ("allowSystemOperations : Disallowing\n    points: 14336\n    cells: 114336\n"
                "Failed 1 mesh checks\naspect ratio\n")
        su2 = "114336 volume elements.\n114336 quadrilaterals.\nExit Success (SU2_CFD)\n"
        for name, log, reason in (("foam-sa", foam, "OpenFOAM grid"), ("su2-sa", su2, "SU2 grid"),
                                  ("su2-sst-lm", su2, "SU2 grid")):
            with self.subTest(name=name), tempfile.TemporaryDirectory() as tmp, \
                    patch.object(section.runner, "execute", return_value=log), \
                    self.assertRaisesRegex(ValueError, reason):
                section.observe(Path(tmp) / name, name)

    def test_only_trusted_case_inputs(self):
        with tempfile.TemporaryDirectory() as tmp:
            staged = Path(tmp)
            section.openfoam_case(staged)
            text = (staged / "system/controlDict").read_text()
            self.assertIn("endTime 200;", text)
            self.assertNotIn("40000", text)
            with self.assertRaises(ValueError):
                section.verified(staged / "system/controlDict", "0" * 64)

    def test_direct_transition_is_distinct_from_sa_and_discrete_adjoint(self):
        sa = section.su2_config(False)
        transition = section.su2_config(True)
        for config in (sa, transition):
            self.assertIn("SOLVER= INC_RANS", config)
            self.assertIn("MATH_PROBLEM= DIRECT", config)
            self.assertIn("WRT_RESTART_COMPACT= NO", config)
            self.assertNotIn("DISCRETE_ADJOINT", config)
        self.assertIn("KIND_TURB_MODEL= SA", sa)
        self.assertNotIn("KIND_TRANS_MODEL= LM", sa)
        self.assertIn("KIND_TRANS_MODEL= LM", transition)
        self.assertIn("KIND_TURB_MODEL= SST", transition)

    def test_no_completion_claim_from_fixed_iterations_or_invalid_fields(self):
        stats = section.window([1.] * 30)
        self.assertEqual(1, stats["mean"])
        self.assertEqual(0, stats["halfRange"])
        for rows in ([1.] * 29, [1.] * 29 + [float("nan")]):
            with self.assertRaises(ValueError):
                section.window(rows)
