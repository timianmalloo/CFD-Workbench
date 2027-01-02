"""The queue of the mesh campaign, and a case that comes straight from a drawing. Azure is a stand-in, as in test_azure_machine_run.py."""
from __future__ import annotations

import contextlib
import gzip
import io
import json
import sys
import tempfile
import unittest
import unittest.mock
from decimal import Decimal
from pathlib import Path
from typing import Any

sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_azure_machine_run as m  # noqa: E402

burst_run, machine_run = m.burst_run, m.machine_run
import campaign  # noqa: E402

LINE: dict[str, Any] = {"name": "planted-a", "foil": "planted/a.foil", "point": ["speed=7", "alpha=3"], "why": "planted.", "cells": 4876808, "maxSteps": 2000, "likelySteps": 900, "state": "ready"}
SOLVED: dict[str, Any] = {"azureState": "Completed", "reason": None, "converged": True, "steps": 900, "yPlusPassed": True, "howItEnded": "Converged: planted"}


class TheLimit(unittest.TestCase):
    def test_it_follows_from_the_cells_and_the_steps_and_the_sum_follows_from_it(self) -> None:
        for cells in (4_876_808, 4_932_362, 4_894_464):   # the first three wings: one that does not settle stays at the rate of the first steps
            minutes, fits, slow = machine_run.time_limit(cells, 2000)
            self.assertEqual((440, 2000, True), (minutes, fits, 1470 < slow < 1510), (cells, slow))
        minutes, fits, slow = machine_run.time_limit(4_826_688, 900)
        self.assertEqual((900, 900), (fits, slow))
        self.assertGreater((minutes - machine_run.RESERVE) * 60, 1683.51 * 9, "900 steps at the rate of the first hundred")
        self.assertEqual(machine_run.SHORTEST, machine_run.time_limit(1_000_000, 100)[0])
        self.assertGreater(machine_run.highest("wing", Decimal("1.093"), minutes=280), machine_run.highest("wing", Decimal("1.093")))

    def test_it_never_passes_the_longest_which_is_under_the_cap_and_says_how_many_steps_fit(self) -> None:
        minutes, fits, slow = machine_run.time_limit(11_679_803, 4000)
        self.assertEqual((machine_run.LONGEST, 1721, 623), (minutes, fits, slow))
        self.assertLessEqual(machine_run.highest("wing", Decimal("1.093"), minutes=machine_run.LONGEST), burst_run.MOST["wing"])
        self.assertIn(f"LongestTime = TimeSpan.FromMinutes({machine_run.LONGEST})", (m.ROOT / "tools/azure/BurstProof/Proof.cs").read_text(encoding="utf-8"))


ALONE = m.PROOF.replace('"localRunId": "planted-local"', '"localRunId": a[3], "cells": 4876808, "maxSteps": 2000, "foilClass": "Winglet", "outerLeanDeg": 46.9, "cornerLeanDeg": 62.8').replace('"here": 0.3, "azure": 0.3, "difference": 0.0, "band": 0.001, "inside": True', '"here": None, "azure": 0.3, "difference": None, "band": 0.001, "inside": None').replace(
    '"hereState": "Completed"', '"howItEnded": "planted end", "converged": STALLS, "steps": 900, "yPlusPassed": True, "hereState": None').replace('"hereSolveMinutes": 20.0', '"hereSolveMinutes": None').replace('"hereCells": 75078', '"hereCells": None').replace('a = sys.argv[1:]\n', '''a = sys.argv[1:]
if a[0] != "collect":
    assert a[1] == "planted.cfdw" and a[3] == "none" and a[-2:] == ["speed=7", "alpha=3"], a
''', 1)


class ADrawing(unittest.TestCase):
    def test_it_goes_there_and_back_and_is_compared_with_nothing(self) -> None:
        m.NEXT["a wing from a drawing"] = ("wing", "--send", "--approve", "wing:5", "--point", "speed=7", "alpha=3")
        m.WORLDS["two fifths of the price"] = ({**m.WORLDS["nothing"][0], "prices": 0.4}, *m.WORLDS["nothing"][1:])
        with unittest.mock.patch.object(m, "PROOF", ALONE.replace("STALLS", "True")):
            cli, code = m.play("two fifths of the price", (), "a wing from a drawing", then=lambda cli: json.loads((cli.b.root / "run" / "run.json").read_text(encoding="utf-8")))
        said = cli.b.said
        self.assertEqual(0, code, said)
        self.assertIn("COMPARED WITH NOTHING", said)
        self.assertNotIn("(provisional)", said)
        self.assertIn("HIGHEST COST: $4.06.", said, "of 440 minutes, at two fifths of the price")
        self.assertIn("Time limit of the solve: 440 minutes", said)
        self.assertIn("about 1496 of at most 2000 steps at the rate of the first steps", said)
        self.assertIn("2000 at the average rate", said)
        record = cli.then
        self.assertEqual((440, 4876808, 2000, ["speed=7", "alpha=3"], "none"), tuple(record[k] for k in ("minutes", "cells", "maxSteps", "point", "localRunId")))

    def test_a_run_that_completed_and_did_not_converge_is_a_stall(self) -> None:
        m.NEXT["a wing from a drawing"] = ("wing", "--send", "--approve", "wing:5", "--point", "speed=7", "alpha=3")
        m.WORLDS["two fifths of the price"] = ({**m.WORLDS["nothing"][0], "prices": 0.4}, *m.WORLDS["nothing"][1:])
        with unittest.mock.patch.object(m, "PROOF", ALONE.replace("STALLS", "False")):
            cli, code = m.play("two fifths of the price", (), "a wing from a drawing")
        self.assertEqual(3, code, cli.b.said)
        self.assertIn("NOT SOLVED, A STALL: it is not Converged", cli.b.said)

    def test_what_does_not_go_together_is_refused(self) -> None:
        for words in (["--foil", "a.foil"], ["--foil", "a.foil", "--project", "b.cfdw", "--point", "speed=7"], ["--project", "b.cfdw", "--local-run", "x", "--point", "speed=7"]):
            out = io.StringIO()
            with contextlib.redirect_stderr(out), unittest.mock.patch.dict(m.os.environ, m.ASK), self.assertRaises(SystemExit):
                burst_run.parse(["wing", "--way", "machine", *words, "--bundle", "x", "--folder", "C:/planted", "--cap", "10", "--spent", "0"])
            self.assertIn("--point", out.getvalue())
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            burst_run.parse(["wing", "--subscription", "x", "--foil", "a.foil", "--point", "speed=7"])


class TheQueue(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.home = Path(folder.name)
        self.path = self.home / "campaign.jsonl"
        self.started: list[list[str]] = []
        self.states: list[str] = []
        campaign.write(self.path, [LINE | {"name": "planted-w", "state": "waits", "waitsFor": "planted"}, LINE, LINE | {"name": "planted-b"}])

    def go(self, *words: str, code: int = 0, brings: dict[str, Any] | None = None) -> tuple[int, str]:
        def start(argv: list[str]) -> int:
            self.started.append(argv)
            self.states.append(self.state("planted-a"))
            if brings is not None:
                (self.home / "run").mkdir(exist_ok=True)
                (self.home / "run" / "comparison.json").write_text(json.dumps(brings), encoding="utf-8")
            return code
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            return campaign.main([*words], self.path, start, self.home), out.getvalue()

    def refused(self, *words: str) -> str:
        said = io.StringIO()
        with contextlib.redirect_stderr(said), self.assertRaises(SystemExit) as e:
            self.go(*words)
        return said.getvalue() + str(e.exception)

    def row(self, name: str) -> dict[str, Any]:
        return next(r for r in campaign.read(self.path) if r["name"] == name)

    def state(self, name: str) -> str:
        return str(self.row(name)["state"])

    @property
    def next(self) -> tuple[str, ...]:
        return ("next", "--bundle", "x", "--folder", str(self.home / "run"), "--spent", "3.11")

    def test_the_next_one_is_dry_and_changes_nothing(self) -> None:
        before = self.path.read_bytes()
        code, said = self.go(*self.next)
        self.assertEqual(0, code)
        self.assertIn("planted-w, which waits for: planted", said)
        self.assertNotIn("--send", self.started[0])
        self.assertEqual(["speed=7", "alpha=3"], self.started[0][6:8])
        self.assertEqual(before, self.path.read_bytes())

    def test_it_starts_one_case_by_its_own_name_and_no_other_beside_it(self) -> None:
        for word in ((), ("--approve", "wing:10"), ("--approve", "planted-b:10"), ("--approve", "planted-a:9")):
            self.assertEqual(2, self.go(*self.next, "--send", *word)[0])
        self.assertEqual([], self.started)
        self.assertEqual(6, self.go(*self.next, "--send", "--approve", "planted-a:10", code=6)[0])
        self.assertEqual((1, ["started"], "look"), (len(self.started), self.states, self.state("planted-a")))
        self.assertEqual(["--send", "--approve", "wing:10"], self.started[0][-3:])
        self.assertEqual(2, self.go(*self.next)[0], "one that is not ended stops the next one")
        self.assertIn("no result", self.refused("ended", "planted-a", "--folder", str(self.home / "none")))
        (self.home / "late").mkdir()
        (self.home / "late" / "comparison.json").write_text(json.dumps(SOLVED), encoding="utf-8")
        self.go("ended", "planted-a", "--folder", str(self.home / "late"))
        self.assertEqual("home", self.state("planted-a"), "a result that a fetch brought is judged by the same rule")
        self.assertIn("nobody has read", self.go(*self.next)[1])
        self.go("read", "planted-a")
        self.assertEqual(0, self.go(*self.next, "--send", "--approve", "planted-b:10", brings=SOLVED)[0])
        self.assertEqual(("home", 2), (self.state("planted-b"), len(self.started)))

    def test_every_exit_has_its_state(self) -> None:
        for code, state in ((0, "look"), (3, "look"), (1, "stopped"), (2, "ready"), (4, "ready"), (5, "look"), (6, "look"), (7, "look")):   # 0 and 3 with no result that can be read
            campaign.mark(self.path, "planted-a", "ready")
            self.go(*self.next, "--send", "--approve", "planted-a:10", code=code)
            self.assertEqual(state, self.state("planted-a"), code)

    def test_only_a_converged_run_whose_wall_gate_passed_comes_home(self) -> None:
        """The rule of Ruling 469, whatever the exit says: 0 with a fault is a stall, and a stall is kept as one."""
        for what, brings, words in (("solved", SOLVED, ""), ("its last step", SOLVED | {"steps": 2000}, "2000 of 2000"), ("not converged", SOLVED | {"converged": False, "howItEnded": None}, "not Converged"), ("the wall", SOLVED | {"yPlusPassed": False}, "y+ gate did not pass"),
                                    ("the wall was not judged", SOLVED | {"yPlusPassed": None}, "was not judged"), ("its deadline", SOLVED | {"azureState": "Failed", "converged": False, "reason": "Its deadline ended the solve."}, "deadline"), ("no step", SOLVED | {"steps": None}, "None of 2000")):
            for code in (0, 3):
                with self.subTest(what, code=code):
                    campaign.mark(self.path, "planted-a", "ready")
                    self.go(*self.next, "--send", "--approve", "planted-a:10", code=code, brings=brings)
                    self.assertEqual("home" if not words else "stalled", self.state("planted-a"))
                    self.assertIn(words or "Converged: planted", self.row("planted-a")["ended"])
        for state in ("ready", "stopped"):
            self.assertIn("keeps its state", self.refused("set", "planted-a", state))
        self.assertIn("invalid choice", self.refused("set", "planted-a", "home"))
        self.assertIn("2000", campaign.__doc__ or "")

    def test_a_run_that_the_clock_ended_is_out_of_time_and_no_stall(self) -> None:
        campaign.write(self.path, [LINE, LINE | {"name": "planted-b", "after": ["planted-a"]}])
        back = self.home / "run" / "back"
        back.mkdir(parents=True)
        (back / "result.json").write_text(json.dumps({"finalTime": 1000, "solve": {"exitCode": -1, "timedOut": True}}), encoding="utf-8")
        line = "GAMG:  Solving for {}, Initial residual = {}, Final residual = 1e-09, No Iterations 2\n"
        (back / "log-solve.gz").write_bytes(gzip.compress(("Time = 1322\n\n" + line.format("p", "0.5") + "ExecutionTime = 1 s\nTime = 1323\n\n" + line.format("Ux", "2.5e-04") + line.format("p", "1.5e-03") + line.format("p", "1e-04") + "ExecutionTime = 2 s\nTime = 1324\n\n" + line.format("Ux", "0.9")).encode()))
        ended = SOLVED | {"azureState": "Failed", "converged": False, "yPlusPassed": None, "steps": 1000, "reason": "Its deadline ended the solve."}
        self.go(*self.next, "--send", "--approve", "planted-a:10", code=3, brings=ended)
        self.assertEqual("out-of-time", self.state("planted-a"))
        self.assertEqual("OUT OF TIME at step 1323 of 2000, largest initial residual 0.0015; the last fields are of step 1000", self.row("planted-a")["ended"])
        self.assertEqual(2, self.go(*self.next)[0], "nobody has read it")
        self.go("read", "planted-a")
        self.assertEqual(2, self.go(*self.next, "--send", "--approve", "planted-b:10")[0], "it holds what names it, as a stall does")
        self.assertIn("keeps its state", self.refused("set", "planted-a", "ready"))
        said = self.go("list")[1]
        self.assertTrue("OUT OF TIME at step 1323" in said and "out of time" in said.splitlines()[0] and "stall" in said.splitlines()[0], said)
        self.assertIn("OUT OF TIME", campaign.__doc__ or "")
        (back / "log-solve.gz").write_bytes(b"planted")
        self.assertEqual("OUT OF TIME, and its last step was not read; the last fields are of step 1000", burst_run.out_of_time(self.home / "run", 2000))
        (back / "result.json").write_text(json.dumps({"finalTime": 1000, "solve": {"exitCode": 0, "timedOut": False}}), encoding="utf-8")
        self.assertEqual("", burst_run.out_of_time(self.home / "run", 2000))

    def test_a_stall_holds_what_comes_after_it_also_when_it_was_read(self) -> None:
        campaign.write(self.path, [LINE, LINE | {"name": "planted-b", "after": ["planted-a"]}, LINE | {"name": "planted-c"}])
        self.assertIn("planted-a", self.go(*self.next)[1])
        self.go(*self.next, "--send", "--approve", "planted-a:10", code=3, brings=SOLVED | {"converged": False})
        self.assertEqual(2, self.go(*self.next)[0], "nobody has read it")
        self.go("read", "planted-a")
        self.assertEqual("stalled", self.state("planted-a"))
        self.assertIn("The next case: planted-c", self.go(*self.next)[1])
        self.go("set", "planted-c", "waits", "--waits-for", "planted")
        self.assertEqual(2, self.go(*self.next, "--send", "--approve", "planted-b:10")[0])
        self.assertIn("after planted-a", self.go("list")[1])

    def test_no_word_of_a_line_becomes_an_order(self) -> None:
        good = self.path.read_text(encoding="utf-8")
        for bad in (["speed=7", "alpha=3", "--send", "--approve", "wing:10"], ["speed=7", "alpha=3", "--send"], ["speed=7", "alpha=3", "-x=1"], ["speed=7", "alpha=3", "planted=1"], ["speed=7", "alpha=3", "refine=--send"], ["speed=7", "alpha=3", "refine=1 --send"],
                    ["speed=7", "alpha=3\n"], ["speed=7", "speed=8", "alpha=3"], ["speed=7"], "speed=7", ["speed=7", "alpha=3", 1], ["speed=7", "alpha=3", "max-iterations=4000"]):
            with self.subTest(bad):
                campaign.write(self.path, [LINE | {"point": bad}])
                self.refused(*self.next)
        for other in ({"foil": "../planted.foil"}, {"foil": "C:/planted.foil"}, {"foil": "--send"}, {"foil": ""}, {"name": "--send"}, {"name": "a b"}, {"after": ["planted-z"]}, {"after": ["planted-a"]}):
            with self.subTest(other):
                campaign.write(self.path, [LINE | other])
                self.refused(*self.next)
        self.assertEqual([], self.started)
        self.path.write_text(good, encoding="utf-8")
        self.assertEqual(0, self.go(*self.next)[0])

    def test_a_second_caller_cannot_touch_the_line_of_the_first(self) -> None:
        seen: list[Any] = []

        def start(argv: list[str]) -> int:
            self.started.append(argv)
            for words in ((*self.next, "--send", "--approve", "planted-a:10"), ("set", "planted-a", "stopped"), ("read", "planted-a")):
                seen.append((self.refused(*words), self.state("planted-a")))
            return 6
        with contextlib.redirect_stdout(io.StringIO()):
            campaign.main([*self.next, "--send", "--approve", "planted-a:10"], self.path, start, self.home)
        self.assertEqual((1, ["started"] * 3, "look"), (len(self.started), [s for _, s in seen], self.state("planted-a")))
        self.assertIn("another command of the campaign", seen[0][0])

    def test_the_committed_queue_is_whole_and_holds_the_cases_of_ruling_469_in_order(self) -> None:
        rows = campaign.read(campaign.QUEUE)
        by = {r["name"]: r for r in rows}
        grids = [f"{w}-{g}" for w in ("wider-root", "slope-le0.545") for g in ("coarse", "medium", "fine")]
        surveys = {f"survey-w{n}" for n in (11, 12, 14, 21, 22, 25, 26, 29)}
        self.assertEqual(["winglet-45", "closing-tip-coarse", "slope-le0.545", "slope-te0.545"], [r["name"] for r in rows[:4]])
        self.assertEqual({*grids, *surveys}, {r["name"] for r in rows[4:]})
        self.assertEqual(["slope-le0.545", "slope-te0.545"], [r["name"] for r in rows if r["state"] == "ready" and r["name"] != "winglet-45"], "nothing else may start")
        for n in surveys:
            self.assertEqual(("waits", ["slope-le0.545", "slope-te0.545"]), (by[n]["state"], by[n]["after"]), n)
        for n in [*grids, "closing-tip-coarse"]:
            self.assertEqual(("waits", 4000, True), (by[n]["state"], by[n]["maxSteps"], {"cl-band=6e-5", "cd-band=1.2e-5", "max-iterations=4000"} <= set(by[n]["point"])), n)
        self.assertEqual([1951, 2349, 2875], [by[n]["likelySteps"] for n in grids[:3]], "the steps that FR-086 took")
        for row in rows:
            if row["state"] != "waits":
                self.assertTrue((m.ROOT / row["foil"]).is_file(), row["name"])
                self.assertLessEqual(campaign.costs(row)[1], burst_run.MOST["wing"], row["name"])   # type: ignore[index]


class TheSum(unittest.TestCase):
    def test_what_was_typed_is_not_less_than_what_is_written_down(self) -> None:
        def spent(b: Any) -> None:
            made = {"group": "cfdw-proof-00000000000a", "mark": "a", "subscription": "a", "cap": "5", "made": "2027-01-04T08:00:00Z", "folder": str(b.root / "old"), "way": "machine", "kind": "wing", "highestCost": "20.00", "cost": "15.01", "gone": "2027-01-04T09:00:00Z"}
            (b.home / "burst-runs.json").write_text(json.dumps({made["group"]: burst_run.sealed(made)}), encoding="utf-8")
        cli, code = m.play("nothing", (), "section", before=spent)
        self.assertEqual((2, None), (code, cli.state.get("made")))
        self.assertIn("took $15.01", cli.b.said)
        self.assertNotIn("Your cap", cli.b.said)


if __name__ == "__main__":
    unittest.main()
