"""The one-machine way of a proof run in Azure (docs/notes/azure-one-machine-run.md): its templates, and the program that its machine runs. Nothing here opens a connection or needs root."""
from __future__ import annotations

import contextlib
import copy
import hashlib
import json
import re
import shlex
import sys
import tempfile
import types
import unittest
import unittest.mock
import urllib.error
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[1]
AZURE = ROOT / "tools" / "azure"
sys.path.insert(0, str(AZURE))
import machine  # noqa: E402

NAMES = ("machine_setup", "machine_end", "machine")
POWER, READER, WRITER = "40c5ff49-9181-41f8-ae61-143b0e78555e", "2a2b9908-6ea1-4ae2-8e65-a410df84e7d1", "ba92f5b4-2d11-453d-a403-e96b0029c9fe"
TYPES = {"Microsoft.ManagedIdentity/userAssignedIdentities", "Microsoft.Network/networkSecurityGroups", "Microsoft.Network/virtualNetworks", "Microsoft.Network/privateEndpoints", "Microsoft.Network/publicIPAddresses",
         "Microsoft.Network/networkInterfaces", "Microsoft.Storage/storageAccounts", "Microsoft.Storage/storageAccounts/blobServices", "Microsoft.Storage/storageAccounts/blobServices/containers",
         "Microsoft.Storage/storageAccounts/managementPolicies", "Microsoft.Authorization/roleAssignments", "Microsoft.Consumption/budgets", "Microsoft.Logic/workflows", "Microsoft.Compute/virtualMachines"}


def templates() -> dict[str, Any]:
    return {name: json.loads((AZURE / f"{name}.json").read_text(encoding="utf-8")) for name in NAMES}


def problems(t: dict[str, Any]) -> list[str]:
    """What breaks a rule of the design in the three templates."""
    every = [r for name in NAMES for r in t[name]["resources"]]

    def one(kind: str) -> dict[str, Any]:
        return next(r for r in every if r["type"] == kind)["properties"]

    vm, app, card = one("Microsoft.Compute/virtualMachines"), one("Microsoft.Logic/workflows"), one("Microsoft.Network/networkInterfaces")
    rules = [r["properties"] for r in one("Microsoft.Network/networkSecurityGroups")["securityRules"]]
    allowed = {(r["direction"], r["destinationAddressPrefix"], r["destinationPortRange"]) for r in rules if r["access"] == "Allow"}
    closed = {(r["direction"], r["protocol"], r["sourceAddressPrefix"], r["destinationAddressPrefix"], r["destinationPortRange"]) for r in rules if r["access"] == "Deny"}
    nodes = one("Microsoft.Network/virtualNetworks")["subnets"][0]["properties"]
    endpoint, address = one("Microsoft.Network/privateEndpoints"), one("Microsoft.Network/publicIPAddresses")
    trigger, call = app["definition"]["triggers"]["Recurrence"]["recurrence"], app["definition"]["actions"]["Deallocate"]["inputs"]
    roles = {(re.findall(r"'(\w+)', '(\w+)'\)\]$", r["name"])[0], next(v for k, v in t[name]["variables"].items() if f"'{k}'" in r["properties"]["roleDefinitionId"])[-39:-3], r.get("scope", "the group").rpartition("/")[2].strip("')]"))
             for name in NAMES for r in t[name]["resources"] if r["type"].endswith("roleAssignments")}
    wanted = {(("node", "image"), READER, "image"), (("node", "case"), READER, "case"), (("node", "out"), WRITER, "out"), (("person", "image"), WRITER, "image"), (("person", "case"), WRITER, "case"), (("person", "out"), READER, "out"),
              (("node", "power"), POWER, "the group"), (("end", "power"), POWER, "the group")}
    disk, linux, nic = vm["storageProfile"]["osDisk"], vm["osProfile"]["linuxConfiguration"], vm["networkProfile"]["networkInterfaces"]
    return [what for wrong, what in (
        ({r["type"] for r in every} != TYPES, "another kind of thing is made"),
        (allowed != {("Outbound", "10.77.0.68/32", "443"), ("Outbound", "AzureResourceManager", "443")}, "the network lets something else in or out"),
        (closed != {("Outbound", "*", "*", "*", "*"), ("Inbound", "*", "*", "*", "*")} or max(r["priority"] for r in rules if r["access"] == "Allow") >= 200, "the network is not closed"),
        (nodes["defaultOutboundAccess"] is not False or "networkSecurityGroup" not in nodes, "the subnet has a way out of its own, or no rules"),
        ("networkSecurityGroup" not in card or card["enableIPForwarding"] is not False, "the card has no rules, or passes things on"),
        ([c["properties"]["privateIPAddress"] for c in endpoint["ipConfigurations"]] != ["10.77.0.68"], "the storage is not at its fixed address"),
        (address["publicIPAllocationMethod"] != "Static" or next(r for r in every if r["type"].endswith("publicIPAddresses"))["sku"]["name"] != "Standard", "the address is not closed by itself"),
        (any(x != "Delete" for x in (disk["deleteOption"], nic[0]["properties"]["deleteOption"], card["ipConfigurations"][0]["properties"]["publicIPAddress"]["properties"]["deleteOption"])), "disk, card or address outlives the machine"),
        (vm["securityProfile"] != {"securityType": "TrustedLaunch", "uefiSettings": {"secureBootEnabled": True, "vTpmEnabled": True}}, "no trusted launch"),
        (vm["osProfile"]["allowExtensionOperations"] is not False or vm["diagnosticsProfile"]["bootDiagnostics"]["enabled"] is not False, "extensions or boot diagnostics are on"),
        (linux["disablePasswordAuthentication"] is not True or "adminPassword" in vm["osProfile"], "a password"),
        (vm["storageProfile"]["imageReference"]["version"] != "[parameters('image')]" or vm["storageProfile"]["dataDisks"] != [], "the image is not pinned, or there is another disk"),
        ((trigger["frequency"], trigger["interval"], trigger["startTime"]) != ("Minute", 5, "[parameters('from')]") or app["state"] != "Enabled", "the stop of Azure does not repeat from its time on"),
        (call["method"] != "POST" or not call["uri"].endswith("parameters('machine')), '/deallocate?api-version=2025-04-01')]") or call["authentication"]["type"] != "ManagedServiceIdentity", "the stop of Azure asks for something else"),
        (len(app["definition"]["actions"]) != 1, "the stop of Azure does more than one thing"),
        (roles != wanted, "the rights are not the eight of the design")) if wrong]


class Templates(unittest.TestCase):
    def test_the_templates_keep_every_rule(self) -> None:
        self.assertEqual([], problems(templates()))

    def test_each_rule_is_red_on_its_planted_fault(self) -> None:
        def at(t: dict[str, Any], name: str, kind: str) -> dict[str, Any]:
            return next(r for r in t[name]["resources"] if r["type"].endswith(kind))["properties"]

        def rule(**bent: Any) -> Any:
            return lambda t: at(t, "machine_setup", "networkSecurityGroups")["securityRules"][1]["properties"].update(bent)

        def vm(*way: Any, to: Any) -> Any:
            def bend(t: dict[str, Any]) -> None:
                place = at(t, "machine", "virtualMachines")
                for step in way[:-1]:
                    place = place[step]
                place[way[-1]] = to
            return bend

        faults: list[tuple[str, Any]] = [
            ("another kind of thing is made", lambda t: t["machine"]["resources"].append({"type": "Microsoft.Network/natGateways", "name": "x", "properties": {}})),
            ("the network lets something else in or out", rule(destinationAddressPrefix="Storage.WestUS3")), ("the network lets something else in or out", rule(direction="Inbound")),
            ("the network is not closed", lambda t: at(t, "machine_setup", "networkSecurityGroups")["securityRules"].pop()), ("the network is not closed", rule(priority=300)),
            ("the subnet has a way out of its own, or no rules", lambda t: at(t, "machine_setup", "virtualNetworks")["subnets"][0]["properties"].update(defaultOutboundAccess=True)),
            ("the card has no rules, or passes things on", lambda t: at(t, "machine", "networkInterfaces").update(enableIPForwarding=True)),
            ("the storage is not at its fixed address", lambda t: at(t, "machine_setup", "privateEndpoints")["ipConfigurations"][0]["properties"].update(privateIPAddress="10.77.0.69")),
            ("the address is not closed by itself", lambda t: at(t, "machine", "publicIPAddresses").update(publicIPAllocationMethod="Dynamic")),
            ("disk, card or address outlives the machine", vm("storageProfile", "osDisk", "deleteOption", to="Detach")), ("no trusted launch", vm("securityProfile", "uefiSettings", "secureBootEnabled", to=False)),
            ("extensions or boot diagnostics are on", vm("osProfile", "allowExtensionOperations", to=True)), ("a password", vm("osProfile", "adminPassword", to="x")),
            ("the image is not pinned, or there is another disk", vm("storageProfile", "imageReference", "version", to="latest")),
            ("the stop of Azure does not repeat from its time on", lambda t: at(t, "machine_end", "workflows").update(state="Disabled")),
            ("the stop of Azure asks for something else", lambda t: at(t, "machine_end", "workflows")["definition"]["actions"]["Deallocate"]["inputs"].update(uri="[concat('x', '/powerOff?api-version=2025-04-01')]")),
            ("the stop of Azure does more than one thing", lambda t: at(t, "machine_end", "workflows")["definition"]["actions"].update(Start={})),
            ("the rights are not the eight of the design", lambda t: t["machine_setup"]["resources"].remove(next(r for r in t["machine_setup"]["resources"] if "'person', 'out'" in r["name"])))]
        for expected, bend in faults:
            bent = copy.deepcopy(templates())
            bend(bent)
            self.assertEqual([expected], problems(bent), expected)

    def test_no_template_holds_an_id_or_a_secret(self) -> None:
        for name, t in templates().items():
            text = re.sub("|".join((POWER, READER, WRITER)), "", json.dumps(t))
            self.assertNotRegex(text, r"[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}|listKeys|AccountKey|sig=|BEGIN|@\w+\.", name)


# -- the program of the machine ---------------------------------------------------------------------------------------------------------------------------------

AT = datetime(2027, 1, 4, 10, 0, tzinfo=UTC).timestamp()
CASE = b"planted field of the case"
REQUEST = json.dumps({"files": [{"name": "0/U", "bytes": len(CASE), "sha256": hashlib.sha256(CASE).hexdigest()}]}).encode()
NODE = b"planted program"
MANIFEST = f"{hashlib.sha256(NODE).hexdigest()}  node/cfdw-node\n".encode()
SOLVE = {"kind": "solve", "store": "cfdwstore0123456789ab", "address": "10.77.0.68", "job": "cfdw-1", "mark": "0123456789abcdef0123456789abcdef", "bundle": hashlib.sha256(MANIFEST).hexdigest(), "request": hashlib.sha256(REQUEST).hexdigest(), "end": "2027-01-04T11:15:00Z", "caseBy": "2027-01-04T10:20:00Z"}
TRIAL = {k: SOLVE[k] for k in ("store", "address", "job", "mark")} | {"kind": "trial", "end": "2027-01-04T10:12:00Z"}
END = datetime(2027, 1, 4, 11, 15, tzinfo=UTC).timestamp()


class Over(BaseException):
    """The test has seen enough."""


class Planted(machine.Machine):
    """The machine with a clock, a storage and programs of the test."""

    def __init__(self, values: dict[str, str] = SOLVE, results: tuple[str, ...] = ("U.gz", "result.json")) -> None:
        super().__init__(values, results)
        self.at, self.sent, self.ran, self.asked, self.open = AT, [], [], [], {(machine.METADATA, 80, "")}   # type: ignore[var-annotated]
        self.files = {("image", "bundle/manifest.sha256"): MANIFEST, ("image", "bundle/node/cfdw-node"): NODE, ("case", "cfdw-1/request.json"): REQUEST, ("case", "cfdw-1/0/U"): CASE}
        self.comes, self.slow, self.works = {"cfdw-1/request.json": AT + 300}, 0.0, True   # works: a question as the solver's user can be asked at all

    def now(self) -> float:
        return self.at

    def sleep(self, seconds: float) -> None:
        self.at += seconds
        if self.at > AT + 6 * 3600:
            raise Over

    def run(self, *words: str, timeout: float = 120, **options: Any) -> int:
        self.ran.append((words, timeout))
        return 0

    def reaches(self, host: str, port: int, user: str = "") -> bool:
        return host == "127.0.0.1" and self.works or (host, port, user) in self.open

    def name(self) -> str:
        return "cfdw-vm-1"

    def deallocate(self) -> None:
        self.asked.append(self.at)
        if len(self.asked) < 3:
            raise urllib.error.URLError("planted")
        raise Over

    def blob(self, method: str, container: str, name: str, body: Any = None, size: int = 0, timeout: float = 60) -> bytes:
        if method == "GET":
            if self.at < self.comes.get(name, 0) or (container, name) not in self.files:
                raise urllib.error.HTTPError("", 404, "", None, None)   # type: ignore[arg-type]
            return self.files[container, name]
        self.at += self.slow
        self.sent.append((container, name, body if isinstance(body, bytes) else body.read()))
        return b""


class Program(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        for name, path in (("HOME", self.root / "home"), ("ETC", self.root / "etc"), ("NOW", self.root / "now")):
            patch = unittest.mock.patch.object(machine, name, path)
            patch.start()
            self.addCleanup(patch.stop)

    def results(self) -> Path:
        out = self.root / "home" / "out"
        out.mkdir(parents=True)
        (out / "U.gz").write_bytes(b"field")
        (out / "result.json").write_bytes(b"{}")
        (out / "somebody.txt").write_bytes(b"no name of the list")
        return out

    def test_it_runs_the_command_of_the_product_and_sends_the_files_that_it_names(self) -> None:
        job = json.loads((AZURE / "sample-section" / "job.json").read_text(encoding="utf-8"))["jobManagerTask"]
        self.assertEqual(["/bin/sh", "-c", machine.COMMAND], shlex.split(job["commandLine"]))

    def test_the_processes_of_the_solver_end_before_root_takes_its_files_and_no_link_is_followed(self) -> None:
        self.assertEqual(1, machine.COMMAND.count(machine.COPY), "the one place of the product's command that differs")
        self.assertEqual(machine.COMMAND.replace(machine.COPY, machine.TAKE), machine.OURS)
        kill, none_left, copied = (machine.TAKE.find(w) for w in ("pkill -KILL -u cfdw", "! pgrep -u cfdw", "cp -P -t out"))
        self.assertTrue(0 < kill < none_left < copied, machine.TAKE)

    def test_its_text_holds_the_values_of_one_run_and_nothing_else_can_come_in(self) -> None:
        text = machine.machine_text(SOLVE, ["U.gz", "result.json"])
        self.assertLess(len(text.encode()), 64 << 10)
        there: dict[str, Any] = {"__name__": "planted"}
        exec(compile(text, "machine", "exec"), there)
        self.assertEqual((SOLVE, ("U.gz", "result.json")), (there["VALUES"], there["RESULTS"]))
        machine.machine_text(TRIAL, [])
        for values, results in ((SOLVE | {"end": "2027-01-04T11:15:00Z\n"}, ["result.json"]), (SOLVE | {"store": "other"}, ["result.json"]), (SOLVE | {"more": "x"}, ["result.json"]), (SOLVE | {"mark": "x"}, ["result.json"]), ({k: v for k, v in TRIAL.items() if k != "mark"}, []), (TRIAL, ["result.json"]),
                                (SOLVE, ["result.json", "U.gz"]), (SOLVE, ["../x", "result.json"]), (TRIAL | {"caseBy": SOLVE["caseBy"]}, [])):
            with self.assertRaises(ValueError):
                machine.machine_text(values, results)

    def test_the_clock_waits_for_the_end_and_asks_again_each_minute(self) -> None:
        m = Planted()
        with self.assertRaises(Over):
            m.clock()
        self.assertEqual([END, END + 60, END + 120], m.asked)
        early = Planted()
        machine.NOW.touch()
        with self.assertRaises(Over):
            early.clock()
        self.assertEqual(AT, early.asked[0], "right after the upload")

    def test_a_good_run_proves_each_file_and_sends_the_list_of_the_result_last(self) -> None:
        self.results()
        m = Planted()
        m.work()
        self.assertEqual([("out", "words/cfdw-1/began"), ("out", "words/cfdw-1/installed"), ("out", "words/cfdw-1/solved"), ("out", "cfdw-1/U.gz"), ("out", "cfdw-1/result.json")], [s[:2] for s in m.sent])
        (words, limit), = [r for r in m.ran if machine.OURS in r[0]]
        self.assertLessEqual(m.at + limit, END - machine.STOP_WORK + 1, "the solver and its packing leave time to publish")
        self.assertEqual(CASE, (machine.HOME / "cfdw-1" / "0" / "U").read_bytes())

    def test_a_file_that_is_not_the_named_one_runs_nothing(self) -> None:
        link = REQUEST.replace(b"0/U", b"../U")
        for what, place, body, values in (("the manifest", ("image", "bundle/manifest.sha256"), MANIFEST + b" ", SOLVE), ("a file of the bundle", ("image", "bundle/node/cfdw-node"), b"other", SOLVE),
                                          ("the request", ("case", "cfdw-1/request.json"), REQUEST + b" ", SOLVE), ("a file of the case", ("case", "cfdw-1/0/U"), b"other", SOLVE),
                                          ("a name that leads away", ("case", "cfdw-1/request.json"), link, SOLVE | {"request": hashlib.sha256(link).hexdigest()})):
            m = Planted(values)
            m.files[place] = body
            m.files["case", "cfdw-1/../U"] = CASE
            with self.assertRaises(machine.Bad, msg=what):
                m.work()
            self.assertFalse([r for r in m.ran if "/bin/sh" in r[0]], what)

    def test_no_case_ends_the_solve_at_its_time_and_never_the_trial(self) -> None:
        m = Planted()
        m.comes["cfdw-1/request.json"] = END
        with self.assertRaises(machine.Bad):
            m.work()
        self.assertLessEqual(m.at, AT + 20 * 60 + 15)
        trial = Planted(TRIAL, ())
        with unittest.mock.patch.object(trial, "refusals", lambda: {"internet": True}):
            trial.work()
        self.assertEqual(["words/cfdw-1/began", "words/cfdw-1/checked"], [s[1] for s in trial.sent])
        self.assertEqual({"mark": TRIAL["mark"], "machine": "cfdw-vm-1", "tests": {"internet": True}}, json.loads(trial.sent[1][2]))
        self.assertEqual(([], False), (trial.asked, machine.NOW.exists()), "nothing but the two clocks ends the machine of a trial")

    def test_an_upload_that_is_too_slow_leaves_no_list_and_ends_before_the_machine(self) -> None:
        out = self.results()
        m = Planted()
        m.at, m.slow = END - machine.STOP_WORK, 8 * 60
        with self.assertRaises(machine.Bad):
            m.publish(out)
        self.assertNotIn("cfdw-1/result.json", [s[1] for s in m.sent])
        self.assertLessEqual(m.at, END + 5, "it gives up at once, and not after hours")
        late = machine.Timed(Planted(), (out / "U.gz").open("rb"), AT - 1)
        self.addCleanup(late.file.close)
        with self.assertRaises(TimeoutError):   # one that trickles is stopped as well: the limit of a connection counts each step alone
            late.read(1)

    def test_only_plain_files_of_the_list_are_sent(self) -> None:
        out = self.results()
        with unittest.mock.patch.object(machine, "FILE_MOST", 4), self.assertRaises(machine.Bad):
            Planted().publish(out)
        with unittest.mock.patch.object(machine.stat, "S_ISREG", lambda mode: False), self.assertRaises(machine.Bad):
            Planted().publish(out)
        (out / "U.gz").unlink()
        try:
            (out / "U.gz").symlink_to(self.root / "secret")
        except OSError:
            self.skipTest("this computer makes no links")
        (self.root / "secret").write_bytes(b"secret")
        if hasattr(machine.os, "O_NOFOLLOW"):
            with self.assertRaises(OSError):
                Planted().publish(out)

    def test_a_wall_with_a_hole_is_found(self) -> None:
        Planted().prove_wall()
        for hole in ((machine.METADATA, 80, "cfdw"), (machine.PLATFORM, 53, "cfdw"), ("10.77.0.68", 443, "cfdw")):
            m = Planted()
            m.open.add(hole)
            with self.assertRaisesRegex(machine.Bad, re.escape(f"{hole[0]}:{hole[1]}"), msg="it says which one"):
                m.prove_wall()
        broken = Planted()
        broken.works = False
        with self.assertRaises(machine.Bad, msg="a setpriv that does not work is no closed wall"):
            broken.prove_wall()
        deaf = Planted()
        deaf.open.clear()
        with self.assertRaises(machine.Bad, msg="a question that never works proves nothing"):
            deaf.prove_wall()

    def test_the_wall_lets_the_solver_reach_nothing(self) -> None:
        m = Planted()
        with unittest.mock.patch.object(m, "run", lambda *w, **o: m.ran.append(w) or int("-C" in w)):
            m.wall()
        rules = [" ".join(w) for w in m.ran if "-A" in w]
        for needle in ("iptables -w 10 -A OUTPUT -d 169.254.169.254 -m owner ! --uid-owner 0 -j REJECT", "iptables -w 10 -A OUTPUT -d 168.63.129.16 -m owner ! --uid-owner 0 -j REJECT",
                       "iptables -w 10 -A OUTPUT ! -o lo -m owner --uid-owner cfdw -j REJECT", "ip6tables -w 10 -A OUTPUT ! -o lo -m owner --uid-owner cfdw -j REJECT"):
            self.assertIn(needle, rules)
        with unittest.mock.patch.object(m, "run", lambda *w, **o: 1), self.assertRaises(machine.Bad):
            m.wall()


    def test_what_fails_first_finds_the_clock_running_already(self) -> None:
        m, did = Planted(), []
        with unittest.mock.patch.object(m, "put", lambda *a, **o: None), unittest.mock.patch.object(m, "service", lambda word, *a: did.append(word)), unittest.mock.patch.object(m, "run", lambda *w, **o: 1), self.assertRaises(machine.Bad):
            m.set_up()
        self.assertEqual(["clock"], did)

    def test_a_fault_ends_a_solve_at_once_and_leaves_a_trial_to_its_clocks(self) -> None:
        for values, words, touched in ((SOLVE, ["stopped", "ended"], True), (TRIAL, ["stopped"], False)):
            m = Planted(values, ())
            with (unittest.mock.patch.object(machine, "VALUES", values), unittest.mock.patch.object(machine, "Machine", lambda *_, m=m: m), unittest.mock.patch.object(m, "set_up", unittest.mock.Mock(side_effect=OSError)),
                  unittest.mock.patch.object(machine, "print", lambda *a, **o: None, create=True), self.assertRaises(Over) if touched else contextlib.nullcontext()):
                machine.main([])
            self.assertEqual((["words/cfdw-1/" + w for w in words], touched, touched), ([x[1] for x in m.sent], machine.NOW.exists(), bool(m.asked)))
            machine.NOW.unlink(missing_ok=True)

    def test_only_a_refusal_counts_as_refused(self) -> None:
        def no(code: int) -> Any:
            return urllib.error.HTTPError("", code, "", None, None)   # type: ignore[arg-type]
        for answer, good in ((no(403), True), (no(404), None), (no(401), None), (OSError(), None), (None, False)):
            m = Planted(TRIAL, ())
            with unittest.mock.patch.object(m, "public_address", lambda: "192.0.2.1"), unittest.mock.patch.object(m, "token", lambda of: "planted"), unittest.mock.patch.object(m, "blob", unittest.mock.Mock(side_effect=answer)):
                said = m.refusals()
            self.assertEqual((6, good, good), (len(said), said["write image"], said["write case"]))
            self.assertTrue(said["internet"] and said["public storage"] and said["metadata as the solver"] and said["platform as the solver"])
        for answer in (no(403), OSError(), ValueError(), KeyError(), [""] * 2):   # the eighth read: the token was refused, and no writing went out
            m = Planted(TRIAL, ())
            with unittest.mock.patch.object(m, "public_address", lambda: "192.0.2.1"), unittest.mock.patch.object(m, "token", unittest.mock.Mock(side_effect=answer)), unittest.mock.patch.object(m, "ask", unittest.mock.Mock(side_effect=no(403))) as sent:
                said = m.refusals()
            self.assertEqual((None, None, 0), (said["write image"], said["write case"], sent.call_count))
        for place, name in ((("192.0.2.1", 443, ""), "public storage"), (("1.1.1.1", 443, ""), "internet"), ((machine.METADATA, 80, "cfdw"), "metadata as the solver"), ((machine.PLATFORM, 53, "cfdw"), "platform as the solver")):
            m = Planted(TRIAL, ())
            m.open.add(place)
            with unittest.mock.patch.object(m, "public_address", lambda: "192.0.2.1"), unittest.mock.patch.object(m, "token", lambda of: "planted"), unittest.mock.patch.object(m, "blob", unittest.mock.Mock(side_effect=no(403))):
                self.assertEqual([name], [k for k, v in m.refusals().items() if not v])

    def test_a_question_that_did_not_run_is_no_refusal(self) -> None:
        """The ninth read of Astra: a question that timed out, or that never started, tells nothing. So the half fails, and the setup takes it for no closed wall."""
        def ends(end: Any) -> Any:
            return unittest.mock.Mock(side_effect=end) if isinstance(end, Exception) else lambda *w, **o: end
        for end, opens in ((0, True), (7, False), (124, None), (1, None), (127, None), (-9, None), (OSError(), None)):
            m = machine.Machine(TRIAL, ())
            with unittest.mock.patch.object(m, "run", ends(end)), unittest.mock.patch.object(m, "public_address", lambda: "192.0.2.1"), unittest.mock.patch.object(m, "token", lambda of: ""):
                self.assertIs(opens, m.reaches("192.0.2.1", 443, "cfdw"), str(end))
                self.assertEqual([None if opens is None else not opens] * 4, [v for k, v in m.refusals().items() if not k.startswith("write")], str(end))
        for place in ((machine.METADATA, 80, "cfdw"), (machine.PLATFORM, 53, "cfdw")):
            m = Planted()
            with unittest.mock.patch.object(m, "reaches", lambda *at, place=place: None if at == place else at == (machine.METADATA, 80) or at[0] == "127.0.0.1"), self.assertRaisesRegex(machine.Bad, re.escape(f"{place[0]}:{place[1]}")):
                m.prove_wall()

    def test_its_name_is_the_one_that_the_metadata_gives_and_a_solve_goes_on_without_it(self) -> None:
        for said, name in ((b'{"name": "cfdw-vm-2"}', "cfdw-vm-2"), (b"{}", ""), (b"<html>", ""), (OSError(), "")):
            m = machine.Machine(SOLVE, ())
            with unittest.mock.patch.object(m, "ask", unittest.mock.Mock(side_effect=[said] * 3)), unittest.mock.patch.object(m, "sleep", lambda s: None):
                self.assertEqual({"mark": SOLVE["mark"], "machine": name, "exit": 0}, json.loads(m.spoken(exit=0)))

    def test_it_asks_for_the_deallocation_of_itself_and_of_nothing_else(self) -> None:
        m, asked = machine.Machine(SOLVE, ()), []

        def ask(method: str, url: str, headers: dict[str, str], *rest: Any) -> bytes:
            asked.append((method, url, headers.get("Authorization")))
            return json.dumps({"resourceId": "/subscriptions/x/me", "access_token": "planted"}).encode()
        with unittest.mock.patch.object(m, "ask", ask):
            m.deallocate()
        self.assertEqual([("POST", "https://management.azure.com/subscriptions/x/me/deallocate?api-version=2025-04-01", "Bearer planted")], [a for a in asked if a[0] != "GET"])


# A fault in the program, and the test that must see it. What needs a real Linux (the refusal of a link, the services, the rules of the firewall at work, a real upload) is in tools/azure/machine_trial.py.
PLANTS = (("exit $rc", "exit 0", "it_runs_the_command_of_the_product_and_sends_the_files_that_it_names"),
          ("not re.fullmatch(v, values[k])", "not re.match(v, values[k])", "its_text_holds_the_values_of_one_run_and_nothing_else_can_come_in"), ('(results[-1:] == ["result.json"])', "bool(results)", "its_text_holds_the_values_of_one_run_and_nothing_else_can_come_in"),
          ("values.keys() != shapes.keys() or ", "", "its_text_holds_the_values_of_one_run_and_nothing_else_can_come_in"),
          ("            self.sleep(60)", "            self.sleep(600)", "the_clock_waits_for_the_end_and_asks_again_each_minute"), ("if left > 0 and not NOW.exists():", "if left > 0:", "the_clock_waits_for_the_end_and_asks_again_each_minute"),
          ("if left > 0 and not NOW.exists():", "if False:", "the_clock_waits_for_the_end_and_asks_again_each_minute"), ("max(1.0, self.end - STOP_WORK - self.now())", "max(1.0, self.end - self.now())", "a_good_run_proves_each_file_and_sends_the_list_of_the_result_last"),
          ("for name in self.results:", "for name in reversed(self.results):", "a_good_run_proves_each_file_and_sends_the_list_of_the_result_last"), (" or hashlib.sha256(body).hexdigest() != digest", "", "a_file_that_is_not_the_named_one_runs_nothing"),
          ('if not re.fullmatch(r"(?:[', 'if False and not re.fullmatch(r"(?:[', "a_file_that_is_not_the_named_one_runs_nothing"), ("if self.now() >= until:", "if self.now() >= until + 3600:", "no_case_ends_the_solve_at_its_time_and_never_the_trial"),
          ('if self.values["kind"] == "trial":', 'if self.values["kind"] == "x":', "no_case_ends_the_solve_at_its_time_and_never_the_trial"), ("if left <= 0:", "if left <= -9999:", "an_upload_that_is_too_slow_leaves_no_list_and_ends_before_the_machine"),
          ("if self.machine.now() > self.until:", "if False:", "an_upload_that_is_too_slow_leaves_no_list_and_ends_before_the_machine"), ("facts.st_size > FILE_MOST or ", "", "only_plain_files_of_the_list_are_sent"), ("not stat.S_ISREG(facts.st_mode) or ", "", "only_plain_files_of_the_list_are_sent"),
          ("((METADATA, 80), (PLATFORM, 53),", "((PLATFORM, 53),", "a_wall_with_a_hole_is_found"), ("(PLATFORM, 53), (PLATFORM, 80)", "(PLATFORM, 80)", "a_wall_with_a_hole_is_found"), (', (self.values["address"], 443))', ")", "a_wall_with_a_hole_is_found"),
          ("if not self.reaches(METADATA, 80):", "if False:", "a_wall_with_a_hole_is_found"), ('if not self.reaches("127.0.0.1", own.getsockname()[1], USER):', "if False:", "a_wall_with_a_hole_is_found"),
          ("cp -P -t", "cp -t", "the_processes_of_the_solver_end_before_root_takes_its_files_and_no_link_is_followed"), ('"-c", OURS,', '"-c", COMMAND,', "a_good_run_proves_each_file_and_sends_the_list_of_the_result_last"), ("for place in (METADATA, PLATFORM)", "for place in (METADATA,)", "the_wall_lets_the_solver_reach_nothing"), ('for tool in ("iptables", "ip6tables")', 'for tool in ("iptables",)', "the_wall_lets_the_solver_reach_nothing"),
          ('raise Bad("a rule of the firewall was not taken")', "pass", "the_wall_lets_the_solver_reach_nothing"),
          ('        self.service("clock", "simple", "", "Restart=always\\nRestartSec=5", "multi-user.target", "yes")\n', "", "what_fails_first_finds_the_clock_running_already"), ("        NOW.touch()", "        pass", "a_fault_ends_a_solve_at_once_and_leaves_a_trial_to_its_clocks"),
          ('if VALUES["kind"] == "solve":', "if True:", "a_fault_ends_a_solve_at_once_and_leaves_a_trial_to_its_clocks"), ("        machine.clock()   #", "        pass   #", "a_fault_ends_a_solve_at_once_and_leaves_a_trial_to_its_clocks"),
          ("return True if e.code == 403 else None", "return True", "only_a_refusal_counts_as_refused"), ("return None   # no answer is no refusal", "return True", "only_a_refusal_counts_as_refused"), ("KeyError, TypeError):\n                return None", "KeyError, TypeError):\n                return True", "only_a_refusal_counts_as_refused"), ('"internet": closed("1.1.1.1", 443)', '"internet": True', "only_a_refusal_counts_as_refused"),
          ("return {0: True, CLOSED: False}.get(code)", "return code == 0", "a_question_that_did_not_run_is_no_refusal"), ("self.reaches(host, port, USER) is not False]", "self.reaches(host, port, USER)]", "a_question_that_did_not_run_is_no_refusal"),
          ("return None if opens is None else not opens", "return not opens", "a_question_that_did_not_run_is_no_refusal"),
          ("{me}/deallocate?", "{me}/powerOff?", "it_asks_for_the_deallocation_of_itself_and_of_nothing_else"))


class Plants(unittest.TestCase):
    def test_each_check_of_the_program_is_red_on_its_plant(self) -> None:
        source = (AZURE / "machine.py").read_text(encoding="utf-8")
        for old, new, name in PLANTS:
            with self.subTest(old[:60], test=name):
                self.assertEqual(1, source.count(old), "the plant finds its place once")
                bent = types.ModuleType("machine")
                bent.__file__ = str(AZURE / "machine.py")
                with unittest.mock.patch.dict(sys.modules, {"machine": bent}):
                    exec(compile(source.replace(old, new), "machine.py", "exec"), bent.__dict__)
                    again = types.ModuleType("again")
                    again.__file__ = __file__
                    sys.modules["again"] = again   # patch.dict takes it out again
                    exec(compile(Path(__file__).read_text(encoding="utf-8"), __file__, "exec"), again.__dict__)
                    result = unittest.TestResult()
                    again.Program("test_" + name).run(result)
                self.assertEqual((1, True), (result.testsRun, bool(result.failures or result.errors)), "the test stays green on this fault")


if __name__ == "__main__":
    unittest.main()
