"""The wipe of tools/azure/machine_watch.py against the stand-in of Azure: a whole run of the tool is played, and the watch reads its evidence. Nothing here starts the Azure CLI."""
import base64
import copy
import datetime
import hashlib
import json
import pathlib
import shutil
import sys
import tempfile
import unittest
import unittest.mock

sys.path[:0] = [str(pathlib.Path(__file__).resolve().parent)]
import test_azure_machine_run as m  # noqa: E402

import machine_watch as watch  # noqa: E402

UNREAD = object()


def played(kind, world="nothing"):
    """The state of Azure and the folder of the run, as the tool left them."""
    kept, real = {}, m.Cli.taken
    folder = pathlib.Path(tempfile.mkdtemp())

    def taken(cli):   # the play asks this once, right after the start ended
        if "state" not in kept:
            kept["state"] = copy.deepcopy(cli.state)
            shutil.copytree(cli.b.root / "run", folder / "run")
        return real(cli)
    with unittest.mock.patch.object(m.Cli, "taken", taken):
        m.play(world, (), kind)
    return kept["state"], folder


class Wipe(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.runs = {kind: played(kind) for kind in ("trial", "section")} | {"no case": played("section", "the creation never came to Azure")}
        cls.addClassCleanup(lambda: [shutil.rmtree(f, ignore_errors=True) for _, f in cls.runs.values()])

    def wipe(self, kind="section", azure=None, evidence=None, disk=None, answer=None, given=()):
        """Gives the exit, the words, and the calls that change something."""
        state, source = self.runs[kind]
        state, self.words, self.acts = copy.deepcopy(state), [], []
        group = next(g for g in state["groups"] if g.startswith("cfdw-proof-"))
        if azure:
            azure(state)
        with tempfile.TemporaryDirectory() as temp:
            run = pathlib.Path(temp) / "run"
            shutil.copytree(source / "run", run)
            path = run / "evidence.json"
            if evidence:
                said = json.loads(path.read_text(encoding="utf-8"))
                evidence(said)
                path.write_text(json.dumps(said), encoding="utf-8")
            if disk:
                disk(run)

            def az(*words):
                if answer and (said := answer(words, state)) is not None:
                    if said is UNREAD:
                        raise watch.NoAnswer("planted")
                    return said
                if words[:2] == ("account", "list"):
                    return [{"name": m.NAME, "id": m.NIL, "state": "Enabled"}, {"name": "another", "id": m.t.OTHER, "state": "Enabled"}]
                if words[0] == "rest":
                    self.assertNotIn("--method delete", " ".join(words))
                    if words[2] == "post":
                        self.acts.append("deallocate")
                        return None
                    url = words[words.index("--url") + 1]
                    if "/instanceView" in url:
                        vm = url.split("/virtualMachines/")[1].split("/")[0]
                        if vm not in state["vms"]:   # the one of somebody is off too, so only its name tells it
                            return {"statuses": [{"code": "PowerState/deallocated"}]}
                        return stand("vm", "get-instance-view", "--name", vm, "--resource-group", group)["instanceView"]
                    return {"value": stand("vm", "list", "--resource-group", group)}
                self.assertIn(m.NIL, words, "each call names our subscription")
                if words[:2] == ("group", "delete"):
                    self.acts.append(words[words.index("--name") + 1])
                    return None
                return stand(*(w for w in words if w not in ("--subscription", m.NIL)))

            def stand(*words):
                return m.burst_run.az_stand_in.answer(state, [*words, "--subscription", m.NIL], m.t.results())
            with unittest.mock.patch.multiple(watch, OURS=m.NAME, az=az, say=self.words.append, LIFE=pathlib.Path(temp) / "life.json", LOG=pathlib.Path(temp) / "log"), unittest.mock.patch.object(watch.time, "sleep", lambda s: None):
                return watch.wipe(path, *(w.replace("GROUP", group) for w in given)), group

    def test_it_deletes_the_one_group_when_all_is_shown_and_seen(self):
        for kind in self.runs:
            code, group = self.wipe(kind)
            self.assertEqual((0, [group]), (code, self.acts), self.words)

    def refuses(self, needle, kind="section", **given):
        code, _ = self.wipe(kind, **given)
        self.assertEqual((1, []), (code, self.acts), self.words)
        self.assertRegex(" ".join(self.words), needle)

    def test_it_refuses_what_azure_shows_otherwise(self):
        def one(**facts):
            return lambda s: s["vms"]["cfdw-vm-1"].update(facts)

        def stranger(words, state):
            if words[:2] == ("resource", "list"):
                return m.burst_run.az_stand_in.answer(state, [*words]) + [{"type": "Microsoft.Compute/disks", "name": "other", "createdTime": "2027-01-04T10:00:00+00:00", "managedBy": None}]

        def without(words, state):
            if words[:2] == ("resource", "list"):
                return m.burst_run.az_stand_in.answer(state, [*words])[1:]

        def later(words, state):
            if words[:2] == ("resource", "list"):
                rows = m.burst_run.az_stand_in.answer(state, [*words])
                at = datetime.datetime.fromisoformat(rows[0]["createdTime"]) + datetime.timedelta(seconds=1)
                return [rows[0] | {"createdTime": at.isoformat()}, *rows[1:]]
        for kind in ("trial", "section"):
            self.refuses("does not name: microsoft.compute/disks", kind, answer=stranger)
            self.refuses("not deallocated: running", kind, azure=one(state="running", values=None))
        self.refuses("not deallocated: stopped", azure=one(state="stopped", values=None))
        self.refuses("not deallocated: unknown", azure=one(state="", values=None))
        self.refuses("not those of the evidence", azure=lambda s: s["vms"].clear())
        self.refuses("not those of the evidence", azure=lambda s: s.update(moved_in=True))
        self.refuses("does not stand there any more", answer=without)
        self.refuses("does not name", answer=later)
        self.refuses("mark of this run", azure=lambda s: next(t for g, t in s["groups"].items() if g.startswith("cfdw-proof-")).update(run="somebody"))
        self.refuses("mark of this run", azure=lambda s: next(t for g, t in s["groups"].items() if g.startswith("cfdw-proof-")).update(cfdw="x"))
        self.refuses("does not stand in our subscription", azure=lambda s: s["groups"].clear())
        for call in ("group list", "rest --method", "resource list"):
            self.refuses("planted", answer=lambda w, s, call=call: UNREAD if " ".join(w).startswith(call) else None)

    def test_a_machine_that_comes_on_between_the_two_looks_is_seen(self):
        looks = []

        def answer(words, state):
            if "/instanceView" in " ".join(words):
                looks.append(1)
                if len(looks) == 2:
                    return {"statuses": [{"code": "PowerState/running"}]}
        self.refuses("not deallocated: running", answer=answer)

    def test_it_refuses_a_result_that_is_not_right_on_this_disk(self):
        self.refuses("result.json of the result is not on this disk", disk=lambda run: (run / "back" / "result.json").unlink())
        self.refuses("U.gz of the result is not on this disk", disk=lambda run: (run / "back" / "U.gz").unlink())
        self.refuses("U.gz of the result is not the one", disk=lambda run: (run / "back" / "U.gz").write_bytes(b"x"))
        self.refuses("result.json names a file", evidence=lambda e: e["result"].update(files=[f for f in e["result"]["files"] if f["name"] == "result.json"]))
        self.refuses("no case was sent, and names files", "trial", evidence=lambda e: e["result"].update(files=[{"name": "U.gz", "bytes": 1, "sha256": "x"}]))
        self.refuses("list of all things was not read", answer=lambda w, s: {} if w[:2] == ("resource", "list") else None)
        self.refuses("names no result.json", evidence=lambda e: e["result"].update(files=[]))

    def test_that_no_case_was_sent_is_read_in_azure_too(self):
        def says(what):
            return lambda w, s: what if w[:3] == ("storage", "blob", "list") else None

        def tag(word):
            return lambda s: next(t for g, t in s["groups"].items() if g.startswith("cfdw-proof-")).update(result=word)
        for bad in ([{"name": "cfdw-1/U"}], {}, UNREAD):
            self.refuses("planted" if bad is UNREAD else "a case stands in the storage, or that was not read", "no case", answer=says(bad))
        self.refuses("a case stands in the storage", "no case", azure=lambda s: s.update(case_files=True))
        for kind in ("no case", "trial"):
            for word in ("pending", "here", ""):
                self.refuses("does not say that it holds no result", kind, azure=tag(word))
        self.refuses("names no storage", "no case", evidence=lambda e: e["things"].update(rows=[r for r in e["things"]["rows"] if r["kind"] != "microsoft.storage/storageaccounts"]))

    JOB = "cfdw-" + "a" * 32
    WROTE = {f"{JOB}/result.json": b"{}", f"words/{JOB}/began": b"", f"words/{JOB}/installed": b"", f"words/{JOB}/ended": b"0", f"words/{JOB}/solved": b'{"exit": 1}'}
    REGISTER = "# Rulings\n\n### Ruling 490 \u2014 planted, the group is given up\n\nRuling 777 stands in a sentence alone.\n\n### Ruling 4911 \u2014 another\n"

    def given_up(self, given=("490", "GROUP"), listed=None, home=None, evidence=None, register=REGISTER, **more):
        """A solve that failed before it began: no result counts, and what the machine wrote stands in `out`."""
        rows = [{"name": n, "properties": {"contentLength": len(b), "contentSettings": {"contentMd5": base64.b64encode(hashlib.md5(b, usedforsecurity=False).digest()).decode()}}} for n, b in self.WROTE.items()]
        if listed:
            rows = listed(rows)
        self.asked = []

        def answer(words, state):
            if words[:3] == ("storage", "blob", "list"):
                self.asked.append(words)
                return rows

        def disk(run):
            shutil.rmtree(run / "back", ignore_errors=True)
            for name, body in self.WROTE.items():
                path = run / "back" / "result.json" if name.endswith("result.json") else run / "words" / (name.rpartition("/")[2] + ".txt")
                if body:
                    path.parent.mkdir(exist_ok=True)
                    path.write_bytes(body)
            if home:
                home(run)

        def failed(said):
            said["result"].update(shown=False, what="not shown", files=[])
            if evidence:
                evidence(said)
        with tempfile.TemporaryDirectory() as temp:
            path = pathlib.Path(temp) / "rulings.md"
            path.write_text(register, encoding="utf-8")
            with unittest.mock.patch.object(watch, "register", lambda: path, create=True):
                return self.wipe(answer=more.pop("answer", answer), disk=disk, evidence=failed, given=given, **more)

    def keeps(self, needle, **given):
        code, _ = self.given_up(**given)
        self.assertEqual((1, []), (code, self.acts), self.words)
        self.assertRegex(" ".join(self.words), needle)

    def test_a_result_that_a_ruling_gives_up_goes_when_all_that_was_written_is_home(self):
        code, group = self.given_up()
        self.assertEqual((0, [group]), (code, self.acts), self.words)
        said = " ".join(self.words)
        for word in ("Ruling 490", group, "result.json", "began", "installed", "ended", "solved"):
            self.assertIn(word, said)
        self.assertEqual("out", self.asked[0][self.asked[0].index("--container-name") + 1])

    def test_nothing_is_given_up_without_the_ruling_and_the_name(self):
        self.keeps("does not show that the result is here", given=())
        for number in ("491", "49", "777", "0490", "", "490 ", "Ruling 490", "4\u0669\u0660", ".*"):   # not in the register, a part of a number, in a sentence alone, and no plain number
            self.keeps("no heading in the register", given=(number, "GROUP"))
        self.keeps("no heading in the register", register="")
        for name in ("", "cfdw-proof-", "cfdw-proof-" + "f" * 12, "GROUP ", "GROU"):
            self.keeps("full name of the group", given=("490", name))
        self.keeps("is not given up by a ruling", evidence=lambda e: e["result"].update(shown=True, what="the result is here"))
        self.keeps("is not given up by a ruling", evidence=lambda e: e["result"].update(shown=True, what="no case was sent"))

    def test_nothing_is_given_up_that_is_not_home(self):
        job = self.JOB
        self.keeps("result.json is not on this disk", home=lambda run: (run / "back" / "result.json").unlink())
        self.keeps("solved is not on this disk", home=lambda run: (run / "words" / "solved.txt").unlink())
        self.keeps("ended is not the one", home=lambda run: (run / "words" / "ended.txt").write_bytes(b"1"))
        self.keeps("result.json is not the one", home=lambda run: (run / "back" / "result.json").write_bytes(b"{ }"))
        extra = {"properties": {"contentLength": 1, "contentSettings": {"contentMd5": "AA=="}}}
        self.keeps("U.gz is not on this disk", listed=lambda rows: [*rows, extra | {"name": f"{job}/U.gz"}])
        for name in ("U.gz", "other/U.gz", f"{job}/sub/U.gz", f"{job}/../U.gz", "cfdw-" + "b" * 32 + "/U.gz", f"words/{job}/../../evidence.json", ""):
            self.keeps("is not known|of more than one run", listed=lambda rows, name=name: [*rows, extra | {"name": name}])
        for bad in ({}, []):
            self.keeps("was not read, or it names nothing", listed=lambda rows, bad=bad: bad)
        self.keeps("planted", answer=lambda w, s: UNREAD if w[:3] == ("storage", "blob", "list") else None)
        self.keeps("no sum of ended", listed=lambda rows: [r if not r["name"].endswith("ended") else r | {"properties": {"contentLength": 1, "contentSettings": {"contentMd5": None}}} for r in rows])
        self.keeps("names no storage", evidence=lambda e: e["things"].update(rows=[r for r in e["things"]["rows"] if r["kind"] != "microsoft.storage/storageaccounts"]))

    def test_a_ruling_takes_the_place_of_the_result_and_of_nothing_else(self):
        self.keeps("which request", evidence=lambda e: e["things"].update(shown=False))
        self.keeps("deallocated twice", evidence=lambda e: e["machines"].update(shown=False))
        self.keeps("not deallocated: running", azure=lambda s: s["vms"]["cfdw-vm-1"].update(state="running", values=None))
        self.keeps("mark of this run", azure=lambda s: next(t for g, t in s["groups"].items() if g.startswith("cfdw-proof-")).update(run="somebody"))
        self.keeps("does not stand there any more", evidence=lambda e: e["things"]["rows"].append(e["things"]["rows"][0] | {"name": "other"}))

    def test_the_command_takes_both_words_or_none(self):
        asked = []
        with tempfile.TemporaryDirectory() as temp, unittest.mock.patch.object(watch, "wipe", lambda *words: asked.append(words) or 0), unittest.mock.patch.multiple(watch, OURS=watch.OURS, LOG=watch.LOG, LIFE=watch.LIFE), unittest.mock.patch("builtins.print"):
            places = (pathlib.Path(temp) / "log", pathlib.Path(temp) / "life.json")
            self.assertEqual([0, 2, 0, 2, 2], [watch.main(w, m.NAME, *places) for w in (["wipe", "e"], ["wipe", "e", "490"], ["wipe", "e", "490", "g"], ["wipe", "e", "490", "g", "h"], ["off", "e", "490", "g"])])
        self.assertEqual([(pathlib.Path("e"),), (pathlib.Path("e"), "490", "g")], asked)

    def test_the_register_is_the_one_of_the_primary_checkout(self):
        path = watch.register()
        self.assertEqual(("rulings.md", "notes", "docs"), (path.name, path.parent.name, path.parent.parent.name))
        self.assertTrue((path.parents[2] / ".git").is_dir(), "a folder is there in the primary checkout alone; a worktree has a file")

    def test_the_things_are_read_twice(self):
        for kind in self.runs:
            for second in ("more", "less", "unread"):
                lists = []

                def answer(words, state):
                    if words[:2] == ("resource", "list"):
                        lists.append(1)
                        if len(lists) == 2:
                            rows = m.burst_run.az_stand_in.answer(state, [*words])
                            return UNREAD if second == "unread" else rows[1:] if second == "less" else [*rows, {"type": "Microsoft.Compute/disks", "name": "other", "createdTime": "2027-01-04T10:00:00+00:00", "managedBy": None}]
                self.refuses({"more": "does not name", "less": "does not stand there any more", "unread": "planted"}[second], kind, answer=answer)
                self.assertEqual(2, len(lists))

    def test_it_refuses_evidence_that_does_not_show_all_three(self):
        for key, what in (("result", "result is here"), ("things", "which request"), ("machines", "deallocated twice")):
            self.refuses(what, evidence=lambda e, key=key: e[key].update(shown=False))
            self.refuses("not as it is known", evidence=lambda e, key=key: e.pop(key))
        once = lambda e: e["machines"]["rows"][0]["deallocated, twice"].pop()
        self.refuses("not seen running, and then deallocated twice", evidence=once)
        for key in ("running", "the watch saw it running", "deallocated, twice"):
            self.refuses("not as it is known", evidence=lambda e, key=key: e["machines"]["rows"][0].update({key: "not shown"}))
        self.refuses("not those of the evidence", evidence=lambda e: e["machines"]["rows"].clear())
        self.refuses("no recorded request", evidence=lambda e: e["things"]["rows"][0].update(request="not shown"))
        self.refuses("no group of ours", evidence=lambda e: e.update(group="somebodys"))
        self.refuses("not as it is known", disk=lambda run: (run / "evidence.json").unlink())
        self.refuses("not as it is known", disk=lambda run: (run / "evidence.json").write_text("{", encoding="utf-8"))

    def test_it_refuses_the_evidence_of_another_run_and_another_subscription(self):
        self.refuses("does not stand in our subscription", evidence=lambda e: e.update(group="cfdw-proof-" + "f" * 12))
        self.refuses("mark of this run", evidence=lambda e: e.update(mark="f" * 32))
        other = {"name": "another", "id": m.t.OTHER, "state": "Enabled"}
        mine = {"name": m.NAME, "id": m.NIL, "state": "Enabled"}
        for rows in ([other], [mine, mine | {"id": m.t.OTHER}], [mine | {"state": "Disabled"}], []):
            self.refuses("our subscription is not there exactly once", answer=lambda w, s, rows=rows: rows if w[:2] == ("account", "list") else None)
        trial = json.loads((self.runs["trial"][1] / "run" / "evidence.json").read_text(encoding="utf-8"))
        self.refuses("not those of the evidence|does not name|mark of this run|not stand", evidence=lambda e: (e.clear(), e.update(trial)))

    def test_what_was_seen_once_is_not_gone_because_a_list_leaves_it_out(self):
        group, rows, there = {"name": "cfdw-proof-000000000001", "tags": {}, "properties": {"provisioningState": "Succeeded"}}, [("cfdw-vm-1", "", "deallocated", None)], [True]
        listed, said = [group], []

        def az(*words):
            return [{"name": m.NAME, "id": m.NIL, "state": "Enabled"}] if words[0] == "account" else listed if words[:2] == ("group", "list") else there[0] if words[:2] == ("group", "exists") else self.fail(words)
        with tempfile.TemporaryDirectory() as temp, unittest.mock.patch.multiple(watch, OURS=m.NAME, az=az, say=said.append, LIFE=pathlib.Path(temp) / "life.json", machines=lambda sub, name: iter(rows)):
            self.assertEqual((1, 0, False), watch.look())
            rows.clear()
            self.assertEqual((1, 1, False), watch.look(), "a machine that is not in the list may bill")
            listed.clear()
            self.assertEqual((1, 1, False), watch.look(), "a group that is there by its name")
            there[0] = False
            self.assertEqual([(0, 0, False)] * 2, [watch.look(), watch.look()])
            self.assertEqual({}, json.loads(watch.LIFE.read_text(encoding="utf-8"))["known"], "gone by two looks, and not asked for any more")
            listed.append(group | {"properties": {"provisioningState": "Deleting"}})
            watch.LIFE.write_text(json.dumps({"machines": [{"group": group["name"], "name": "cfdw-vm-1"}]}), encoding="utf-8")
            self.assertEqual((1, 0, False), watch.look(), "a deletion that goes on takes the machine first")

    def test_answers_that_took_too_long_delete_nothing(self):
        at = [0.0]

        def slow(words, state):
            at[0] += 20
        with unittest.mock.patch.object(watch.time, "monotonic", lambda: at[0]):
            self.refuses("took more than 60 seconds", answer=slow)

    def test_off_touches_only_a_group_with_our_name_and_our_mark(self):
        words = []
        with unittest.mock.patch.multiple(watch, say=words.append, az=unittest.mock.Mock(side_effect=AssertionError)):
            for group in ({"name": "cfdw-proof-000000000001", "tags": {}}, {"name": "other", "tags": {"cfdw": "burst-proof", "run": "x"}}):
                watch.off("x", group)
        self.assertEqual(2, sum("NOT TOUCHED" in w for w in words))


if __name__ == "__main__":
    unittest.main()
