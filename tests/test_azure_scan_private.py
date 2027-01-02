"""The scan for private values finds each of them in every form, prints none of them, and proves nothing when it could not look."""
from __future__ import annotations

import contextlib
import io
import os
import re
import sys
import tempfile
import unittest
import unittest.mock
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools" / "azure"))
import scan_private as scan  # noqa: E402

PLANTED = {"CFDW_SCAN_SUBSCRIPTION": "ABCDEF01-2345-6789-abcd-ef0123456789", "CFDW_SCAN_TENANT": "abcdef02-2345-6789-abcd-ef0123456789", "CFDW_SCAN_PERSON": "abcdef03-2345-6789-abcd-ef0123456789", "CFDW_ALERT_ADDRESS": "planted@example.invalid"}


class Scan(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        (self.root / "clean.txt").write_text("nothing private", encoding="utf-8")

    def look(self, *places: str, **bent: str) -> tuple[int, str]:
        with unittest.mock.patch.dict(os.environ, PLANTED | bent), contextlib.redirect_stdout(io.StringIO()) as said:
            code = scan.main(list(places) or [str(self.root)])
        for value in PLANTED.values():
            self.assertNotIn(value.lower(), said.getvalue().lower())
        return code, said.getvalue()

    def test_each_value_is_found_in_each_form_and_printed_in_none(self) -> None:
        self.assertEqual(0, self.look()[0])
        for name, value in PLANTED.items():
            for form in (value, value.upper(), value.replace("-", "")):
                for code in ("utf-8", "utf-16-le"):
                    (self.root / "a.log").write_bytes(b"x" * 99 + form.encode(code) + b"x")
                    found, said = self.look()
                    self.assertEqual((1, True), (found, f"{name} in 1" in said), (name, code))

    def test_a_value_over_the_edge_of_a_piece_is_found(self) -> None:
        (self.root / "a.log").write_bytes(b"x" * 50 + PLANTED["CFDW_SCAN_PERSON"].encode())
        with unittest.mock.patch.object(scan, "PIECE", 60):
            self.assertEqual(1, self.look()[0])

    def test_it_proves_nothing_when_it_could_not_look(self) -> None:
        self.assertEqual(2, self.look(CFDW_SCAN_TENANT="")[0])
        self.assertEqual(2, self.look(CFDW_SCAN_TENANT="a name")[0])
        self.assertEqual(2, self.look(str(self.root / "none"))[0])
        with unittest.mock.patch.object(scan, "holds", unittest.mock.Mock(side_effect=PermissionError)):
            self.assertEqual(2, self.look()[0])

    def test_the_lines_for_the_ids_give_no_program_a_private_value(self) -> None:
        said = scan.__doc__ or ""
        asked = re.findall(r"\$\((az [^)]*)\)", said)
        self.assertEqual((4, 4), (len(asked), said.count("$(")))
        for line in asked:
            self.assertNotIn("$", line)
            self.assertNotIn("--subscription", line)
        self.assertEqual(3, len(re.findall(r"export (CFDW_SCAN_\w+)=", said)))


if __name__ == "__main__":
    unittest.main()
