"""The comparison of the wing family: each way in which a loss could read as no change, or as a gain, and the table's own record.

py -3.15 docs/proof/wing-family/test_table.py
"""
import hashlib
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import table  # noqa: E402

STORED = table.parse((HERE / "table.tsv").read_text(encoding="utf-8"), "table.tsv")
BASE, TAPERED = STORED["base", "1.40"], STORED["recipe-Tapered", "1.40"]


def told(row, **change):
    key = (row["wing"], row["cell_um"])
    return table.compare({key: row}, {key: row | change})


class Compare(unittest.TestCase):
    def worse(self, answer, *words):
        lines, worse = answer
        self.assertEqual(1, worse, lines)
        self.assertTrue(lines[0].startswith("WORSE"), lines[0])
        for word in words:
            self.assertIn(word, lines[0])

    def test_the_same_row_is_the_same(self):
        self.assertEqual((["0 worse, 0 better, 1 the same; within 0.3 mm and passing: 1 -> 1"], 0), told(BASE))

    def test_a_measure_that_is_no_finite_number_is_worse_by_name(self):
        for column, _, _ in table.MEASURES:
            for value in ("NaN", "Infinity", "-Infinity", "-", "", "much"):
                with self.subTest(column=column, value=value):
                    self.worse(told(BASE, **{column: value}), column)

    def test_a_measure_that_was_no_number_before_either_is_still_worse(self):
        broken = BASE | {"weight": "NaN"}
        self.worse(told(broken), "weight")

    def test_the_height_of_a_cap_that_is_no_number_is_not_faithful(self):
        self.worse(told(BASE, cap_mm="NaN"), "cap_mm")
        self.assertFalse(table.faithful(BASE | {"cap_mm": "NaN"}))
        self.assertFalse(table.faithful(BASE | {"deviation_mm": "NaN"}))

    def test_an_unknown_result_is_worse_whatever_stood_there(self):
        for row in (BASE, TAPERED, BASE | {"result": "refused"}, BASE | {"result": "crash"}):
            for result in ("crash", "", "PASS", "skipped"):
                with self.subTest(before=row["result"], result=result):
                    self.worse(told(row, result=result, failed="NullReferenceException"), repr(result))

    def test_a_refused_wing_has_no_measure_and_is_worse_than_a_failed_one(self):
        nothing = {column: "-" for column, _, _ in table.MEASURES}
        self.worse(told(TAPERED, result="refused", failed="CFD-MESH-TIP", **nothing), "refused by the mesher", "CFD-MESH-TIP")
        refused = TAPERED | {"result": "refused"} | nothing
        self.assertEqual(0, told(refused)[1])

    def test_a_lost_verdict_a_lost_shape_and_a_lost_wing(self):
        self.worse(told(BASE, result="fail", failed="weight"), "over a limit")
        self.worse(told(BASE, deviation_mm="0.4"), "not the drawn shape")
        self.assertEqual(1, table.compare({("base", "1.40"): BASE}, {})[1])

    def test_a_gain_does_not_cover_a_loss(self):
        self.worse(told(BASE, margin="0.01", weight="0.09"), "margin", "better: weight")
        lines, worse = told(BASE, margin="0.2")
        self.assertEqual((0, True), (worse, lines[0].startswith("BETTER")))

    def test_two_kinds_of_deviation_are_not_compared(self):
        with self.assertRaises(SystemExit):
            told(BASE, deviation_kind="surface")


class Replacement(unittest.TestCase):
    """The stored table changes only with a line in table-log.txt that says what it cost, held against the parent's table."""

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.place = self.root / table.PLACE
        self.place.mkdir(parents=True)
        self.git("init", "-q", "-b", "main")
        self.write({("base", "1.40"): BASE})
        (self.place / "table-log.txt").write_text(f"first table: sha256 {self.sha()}\n", encoding="utf-8", newline="\n")
        self.commit()
        self.git("switch", "-q", "-c", "work")
        (self.place / "why.md").write_text("The margin is given up for the nose pole.\n", encoding="utf-8", newline="\n")
        self.commit()

    def git(self, *arguments):
        subprocess.run(["git", "-C", str(self.root), "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "core.autocrlf=false", *arguments],
                       check=True, capture_output=True)

    def commit(self):
        self.git("add", "-A")
        self.git("commit", "-q", "--no-gpg-sign", "-m", "x")

    def write(self, rows):
        lines = ["\t".join(BASE)] + ["\t".join(row.values()) for row in rows.values()]
        (self.place / "table.tsv").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")

    def sha(self):
        return hashlib.sha256((self.place / "table.tsv").read_bytes()).hexdigest()

    def refused(self, *words):
        with self.assertRaises(SystemExit) as caught:
            table.baseline(self.root, "main")
        for word in words:
            self.assertIn(word, str(caught.exception))

    def test_an_unchanged_table_is_the_parents(self):
        self.assertEqual(BASE, table.baseline(self.root, "main")[0]["base", "1.40"])

    def test_a_table_that_moved_with_the_code_and_says_nothing_is_refused(self):
        self.write({("base", "1.40"): BASE | {"margin": "0.0100"}})
        self.commit()
        self.refused("table.tsv is not the one of main", "table-log.txt")

    def test_a_replacement_is_told_in_one_line_with_its_cost_and_reason(self):
        new = self.root / "new.tsv"
        self.write({("base", "1.40"): BASE | {"margin": "0.0100"}})
        (self.place / "table.tsv").replace(new)
        self.git("checkout", "-q", "--", ".")
        line = table.replace(self.root, "main", new, f"{table.PLACE}/why.md")
        self.commit()
        self.assertTrue(line.startswith(f"table replaced: 0 better, 1 worse, reason {table.PLACE}/why.md; "), line)
        rows, said = table.baseline(self.root, "main")
        self.assertEqual(("0.0100", line), (rows["base", "1.40"]["margin"], said))
        log = self.place / "table-log.txt"
        log.write_text(log.read_text(encoding="utf-8").replace("1 worse", "0 worse"), encoding="utf-8", newline="\n")
        self.refused("1 worse")

    def test_a_reason_that_is_missing_or_empty_is_refused(self):
        new = self.root / "new.tsv"
        new.write_bytes((self.place / "table.tsv").read_bytes().replace(b"base", b"BASE", 1))
        (self.place / "why.md").write_text(" \n", encoding="utf-8")
        for reason in (f"{table.PLACE}/none.md", f"{table.PLACE}/why.md", "../outside.md"):
            with self.subTest(reason=reason), self.assertRaises(SystemExit) as caught:
                table.replace(self.root, "main", new, reason)
            self.assertIn("reason", str(caught.exception))

    def test_a_log_whose_history_was_edited_is_refused(self):
        (self.place / "table-log.txt").write_text(f"first table: sha256 {'0' * 64}\n", encoding="utf-8")
        self.refused("table-log.txt")


def without(row):
    return {column: value for column, value in row.items() if column not in ("surface_mm", "surface_at")}


class NewMeasure(unittest.TestCase):
    """The parent's table has no surface_mm: the one change of measure that a replacement may make, and the log says so."""

    setUp_repository = Replacement.setUp
    git, commit, sha, refused = Replacement.git, Replacement.commit, Replacement.sha, Replacement.refused

    def setUp(self):
        self.setUp_repository()
        self.git("switch", "-q", "main")
        self.write({("base", "1.40"): without(BASE)})
        (self.place / "table-log.txt").write_text(f"first table: sha256 {self.sha()}\n", encoding="utf-8", newline="\n")
        self.commit()
        self.git("switch", "-q", "-C", "work")
        (self.place / "why.md").write_text("The surface is measured now.\n", encoding="utf-8", newline="\n")
        self.commit()

    def write(self, rows):
        lines = ["\t".join(next(iter(rows.values())))] + ["\t".join(row.values()) for row in rows.values()]
        (self.place / "table.tsv").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")

    def replaced(self, row):
        new = self.root / "new.tsv"
        self.write({("base", "1.40"): row})
        (self.place / "table.tsv").replace(new)
        self.git("checkout", "-q", "--", ".")
        return table.replace(self.root, "main", new, f"{table.PLACE}/why.md")

    def test_the_line_says_that_the_measure_was_added_and_that_no_verdict_changed(self):
        line = self.replaced(BASE)
        self.commit()
        start = f"table replaced: 0 better, 0 worse, reason {table.PLACE}/why.md; the measure surface_mm was added, verdicts changed by it: none; sha256 "
        self.assertTrue(line.startswith(start), line)
        self.assertEqual(line, table.baseline(self.root, "main")[1])

    def test_a_wing_whose_verdict_the_measure_changes_is_named_and_counted(self):
        line = self.replaced(BASE | {"surface_mm": "0.400"})
        self.commit()
        self.assertIn("0 better, 1 worse", line)
        self.assertIn("verdicts changed by it: base at 1.40 um;", line)
        log = self.place / "table-log.txt"
        log.write_text(log.read_text(encoding="utf-8").replace("by it: base at 1.40 um", "by it: none"), encoding="utf-8", newline="\n")
        self.refused("base at 1.40 um")

    def test_another_measure_that_got_worse_beside_it_is_still_counted(self):
        self.assertIn("0 better, 1 worse", self.replaced(BASE | {"margin": "0.0100"}))

    def test_the_new_measure_must_be_a_number_on_every_measured_wing(self):
        for value in ("-", "NaN", ""):
            with self.subTest(value=value), self.assertRaises(SystemExit) as caught:
                self.replaced(BASE | {"result": "fail", "surface_mm": value})
            self.assertIn("surface_mm", str(caught.exception))

    def test_the_measure_is_not_taken_out_again(self):
        self.assertRaises(SystemExit, table.compare, {("base", "1.40"): BASE}, {("base", "1.40"): without(BASE)})
        self.assertRaises(SystemExit, table.compare, {("base", "1.40"): without(BASE)}, {("base", "1.40"): BASE})


class Boundary(unittest.TestCase):
    """A surface distance that the product would flag (WingShapeRule.Flagged) is not a faithful wing here either."""

    def test_the_surface_counts_as_far_where_the_product_flags_it(self):
        for value, held in (("0.249", True), ("0.250", False), ("0.270", False), ("0.300", False)):
            with self.subTest(surface_mm=value):
                self.assertEqual(held, table.faithful(BASE | {"surface_mm": value}))
        self.assertTrue(table.faithful(BASE | {"deviation_mm": "0.270"}), "the plan outline and the cap keep 0.3 mm")

    def test_the_boundary_is_made_of_the_products_two_numbers(self):
        core = HERE.parents[2] / "src" / "CfdWorkbench.Core" / "CfdRun"

        def millimetres(file, name):
            found = re.search(rf"\b{name} = ([0-9.]+e-[0-9]+)\b", (core / file).read_text(encoding="utf-8"))
            self.assertIsNotNone(found, f"{name} is not in {file}")
            return float(found[1]) * 1000

        flag = millimetres("WingShapeRule.cs", "FlagMeters")
        margin = millimetres("WingShapeDeviation.cs", "SamplingMarginMeters")
        self.assertAlmostEqual(flag - margin, table.SURFACE_FLAG_MM, places=9)


class Head(unittest.TestCase):
    def test_a_column_that_stands_twice_is_refused(self):
        head = "\t".join([*BASE, "surface_mm"])
        row = "\t".join([*(BASE | {"surface_mm": "1.268"}).values(), BASE["surface_mm"]])
        with self.assertRaises(SystemExit) as caught:
            table.parse(head + "\n" + row + "\n", "new.tsv")
        self.assertIn("surface_mm", str(caught.exception))


if __name__ == "__main__":
    unittest.main()
