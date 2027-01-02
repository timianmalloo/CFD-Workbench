"""The setup templates and the one command of a proof run in Azure (tools/azure). No test starts the Azure CLI or opens a connection: a stand-in plays the CLI as a process of its own."""
from __future__ import annotations

import ast
import atexit
import concurrent.futures
import contextlib
import copy
import functools
import hashlib
import importlib.util
import io
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import unittest
import unittest.mock
from datetime import UTC, datetime, timedelta
from decimal import Decimal
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[1]
AZURE = ROOT / "tools" / "azure"
sys.path.insert(0, str(AZURE))
spec = importlib.util.spec_from_file_location("burst_run", AZURE / "burst_run.py")
assert spec is not None and spec.loader is not None
burst_run = importlib.util.module_from_spec(spec)
spec.loader.exec_module(burst_run)
import bundle  # noqa: E402  (tools/azure is on the path from here on)

# Whatever a test forgets, the real CLI does not start: its path leads nowhere here.
burst_run.CLI = [str(ROOT / "no-azure-cli-in-a-test")]

NAME, ADDRESS, NIL = "planted subscription", "planted.person@example.invalid", "00000000-0000-0000-0000-000000000000"


# -- the templates ------------------------------------------------------------------------------------------------------------------------------------------------

TYPES = {
    "Microsoft.Batch/batchAccounts", "Microsoft.Batch/batchAccounts/pools", "Microsoft.ManagedIdentity/userAssignedIdentities", "Microsoft.Network/networkSecurityGroups",
    "Microsoft.Network/virtualNetworks", "Microsoft.Network/privateDnsZones", "Microsoft.Network/privateDnsZones/virtualNetworkLinks", "Microsoft.Network/privateEndpoints",
    "Microsoft.Network/privateEndpoints/privateDnsZoneGroups", "Microsoft.Storage/storageAccounts", "Microsoft.Storage/storageAccounts/blobServices",
    "Microsoft.Storage/storageAccounts/blobServices/containers", "Microsoft.Storage/storageAccounts/managementPolicies", "Microsoft.Authorization/roleAssignments", "Microsoft.Consumption/budgets"}
SECRET = re.compile(r"listKeys|listAccountSas|listServiceSas|AccountKey|SharedKey\b|sharedAccess|connectionString|sig=|autoStorage|password|adminUser", re.IGNORECASE)


def template_problems(resources: list[dict[str, Any]]) -> list[str]:
    """What breaks a rule of the design. Each rule has a planted template below that must make it speak."""
    found: list[str] = []

    def of(kind: str) -> list[dict[str, Any]]:
        return [r for r in resources if r["type"] == kind]

    # Everything that is not on the list is refused by name: a relay, a second way in, a gateway, a public address.
    found += [f"type {r['type']}" for r in resources if r["type"] not in TYPES]
    if SECRET.search(json.dumps(resources)):
        found.append("a key, a password or a shared access signature")
    account = of("Microsoft.Batch/batchAccounts")[0]["properties"]
    if account.get("allowedAuthenticationModes") != ["AAD"]:
        found.append("the Batch account takes more than Entra sign-in")
    if account["networkProfile"]["nodeManagementAccess"]["defaultAction"] != "Deny":
        found.append("node management is open to the internet")
    storage = of("Microsoft.Storage/storageAccounts")[0]["properties"]
    if storage.get("allowSharedKeyAccess") is not False:
        found.append("storage takes keys")
    if storage.get("allowBlobPublicAccess") is not False:
        found.append("storage can be public")
    if storage.get("minimumTlsVersion") != "TLS1_2":
        found.append("old TLS")
    # AC-6.7: the group of rules is attached to the subnet of the nodes, and it lets one thing out.
    subnets = {s["name"]: s["properties"] for s in of("Microsoft.Network/virtualNetworks")[0]["properties"]["subnets"]}
    group = of("Microsoft.Network/networkSecurityGroups")
    if not group or "networkSecurityGroup" not in subnets["nodes"] or group[0]["name"] not in subnets["nodes"]["networkSecurityGroup"]["id"]:
        found.append("no rules on the subnet of the nodes")
    if any(s.get("defaultOutboundAccess") is not False for s in subnets.values()):
        found.append("default outbound access")
    out = sorted((r["properties"] for g in group for r in g["properties"]["securityRules"] if r["properties"]["direction"] == "Outbound"), key=lambda r: r["priority"])
    allowed = [r for r in out if r["access"] == "Allow"]
    if [(r["protocol"], r["destinationAddressPrefix"], r["destinationPortRange"]) for r in allowed] != [("Tcp", subnets["endpoints"]["addressPrefix"], "443")]:
        found.append("the nodes reach more than the private endpoints")
    if not out or (out[-1]["access"], out[-1]["protocol"], out[-1]["destinationAddressPrefix"], out[-1]["destinationPortRange"]) != ("Deny", "*", "*", "*"):
        found.append("no last rule that denies the rest")
    pool = of("Microsoft.Batch/batchAccounts/pools")[0]["properties"]
    if pool["networkConfiguration"].get("publicIPAddressConfiguration") != {"provision": "NoPublicIPAddresses"} or "/nodes" not in pool["networkConfiguration"]["subnetId"].replace("'nodes'", "/nodes"):
        found.append("a node with a public address or on another subnet")
    formula = pool["scaleSettings"].get("autoScale", {}).get("formula", "")
    if "fixedScale" in pool["scaleSettings"] or "over ? 0 : min(1, tasks)" not in formula or "poolEnd" not in formula or "$TargetLowPriorityNodes = 0" not in formula:
        found.append("a pool that can hold more than one computer, or one after its end")
    if pool["startTask"].get("waitForSuccess") is not False or "resourceFiles" in pool["startTask"]:
        found.append("a start task that can strand a computer")
    # Roles: the node reads two containers and writes one, the person writes files and starts jobs.
    roles = sorted((("node" if r["properties"]["principalType"] == "ServicePrincipal" else "person"), re.sub(r"\W", "", r["properties"]["roleDefinitionId"].replace("variables", "")),
                    re.search(r"containers/\w+|storageAccounts/\{0\}'|batchAccounts", r["scope"]).group(0).strip("'")) for r in of("Microsoft.Authorization/roleAssignments"))
    if roles != [("node", "blobContributor", "containers/out"), ("node", "blobReader", "containers/case"), ("node", "blobReader", "containers/image"), ("person", "blobContributor", "storageAccounts/{0}"), ("person", "jobSubmitter", "batchAccounts")]:
        found.append(f"other roles: {roles}")
    rules = of("Microsoft.Storage/storageAccounts/managementPolicies")
    if not rules or rules[0]["properties"]["policy"]["rules"][0]["definition"]["actions"]["baseBlob"]["delete"]["daysAfterModificationGreaterThan"] != 7:
        found.append("files stay longer than 7 days")
    budgets = of("Microsoft.Consumption/budgets")
    if not budgets or sorted(n["threshold"] for n in budgets[0]["properties"]["notifications"].values()) != [50, 80, 100]:
        found.append("no budget alert")
    return found


class Templates(unittest.TestCase):
    def setUp(self) -> None:
        self.setup = json.loads((AZURE / "setup.json").read_text(encoding="utf-8"))
        self.parts = {name: json.loads((AZURE / f"{name}.json").read_text(encoding="utf-8")) for name in ("account", "setup", "pool")}
        self.resources = [r for part in self.parts.values() for r in part["resources"]]

    def one(self, resources: list[dict[str, Any]], kind: str) -> dict[str, Any]:
        return next(r for r in resources if r["type"] == kind)

    def test_the_setup_keeps_every_rule(self) -> None:
        self.assertEqual([], template_problems(self.resources))

    def test_each_rule_is_red_on_its_planted_fault(self) -> None:
        def plant(expected: str, bend: Any) -> None:
            planted = copy.deepcopy(self.resources)
            bend(planted)
            self.assertTrue(any(expected in p for p in template_problems(planted)), f"{expected}: {template_problems(planted)}")

        net, nsg, store, batch, pool = ("Microsoft.Network/virtualNetworks", "Microsoft.Network/networkSecurityGroups", "Microsoft.Storage/storageAccounts", "Microsoft.Batch/batchAccounts", "Microsoft.Batch/batchAccounts/pools")
        plant("no rules on the subnet", lambda r: self.one(r, net)["properties"]["subnets"][0]["properties"].pop("networkSecurityGroup"))
        plant("default outbound access", lambda r: self.one(r, net)["properties"]["subnets"][0]["properties"].pop("defaultOutboundAccess"))
        plant("more than the private endpoints", lambda r: self.one(r, nsg)["properties"]["securityRules"][0]["properties"].update(destinationAddressPrefix="Internet"))
        plant("denies the rest", lambda r: self.one(r, nsg)["properties"]["securityRules"].pop(1))
        plant("takes keys", lambda r: self.one(r, store)["properties"].pop("allowSharedKeyAccess"))
        plant("can be public", lambda r: self.one(r, store)["properties"].update(allowBlobPublicAccess=True))
        plant("more than Entra", lambda r: self.one(r, batch)["properties"]["allowedAuthenticationModes"].append("SharedKey"))
        plant("node management is open", lambda r: self.one(r, batch)["properties"]["networkProfile"]["nodeManagementAccess"].update(defaultAction="Allow"))
        plant("a key, a password", lambda r: self.one(r, batch)["properties"].update(autoStorage={}))
        plant("public address", lambda r: self.one(r, pool)["properties"]["networkConfiguration"].pop("publicIPAddressConfiguration"))
        plant("more than one computer", lambda r: self.one(r, pool)["properties"].update(scaleSettings={"fixedScale": {"targetDedicatedNodes": 1}}))
        plant("strand a computer", lambda r: self.one(r, pool)["properties"]["startTask"].update(waitForSuccess=True))
        plant("other roles", lambda r: next(x for x in r if "'node', 'image'" in x["name"]).update(scope="[format('Microsoft.Storage/storageAccounts/{0}', parameters('storageAccount'))]"))
        plant("other roles", lambda r: r.append(dict(next(x for x in r if "'person', 'jobs'" in x["name"]), name="[guid('a helper')]")))
        plant("longer than 7 days", lambda r: r.remove(self.one(r, "Microsoft.Storage/storageAccounts/managementPolicies")))
        plant("no budget alert", lambda r: r.remove(self.one(r, "Microsoft.Consumption/budgets")))
        # The helper and its relay belong to another round. A setup of a burst run must never open that way in.
        plant("type Microsoft.Relay/namespaces", lambda r: r.append({"type": "Microsoft.Relay/namespaces", "name": "planted"}))
        plant("type Microsoft.Network/natGateways", lambda r: r.append({"type": "Microsoft.Network/natGateways", "name": "planted"}))

    def test_the_address_is_a_secure_string_and_the_text_holds_no_id(self) -> None:
        self.assertEqual("securestring", self.setup["parameters"]["alertAddress"]["type"])
        self.assertEqual({}, self.setup["outputs"])
        roles = {"2a2b9908-6ea1-4ae2-8e65-a410df84e7d1", "ba92f5b4-2d11-453d-a403-e96b0029c9fe", "48e5e92e-a480-4e71-aa9c-2778f4c13781", "40c5ff49-9181-41f8-ae61-143b0e78555e"}   # the vendor's own, the same everywhere
        for path in AZURE.glob("*.json"):
            self.assertEqual(set(), set(burst_run.GUID.findall(path.read_text(encoding="utf-8"))) - roles, path.name)

    def test_the_command_gives_each_parameter_of_the_template(self) -> None:
        calls = dict(re.findall(r'self\.deploy\("(\w+)", \{(.*?)\}\)', (AZURE / "burst_run.py").read_text(encoding="utf-8"), re.DOTALL))
        self.assertEqual({name: {k for k, v in part["parameters"].items() if "defaultValue" not in v} for name, part in self.parts.items()}, {name: set(re.findall(r'"(\w+)": ', text)) for name, text in calls.items()})


    def test_an_account_that_stays_is_the_same_account_and_holds_one_right(self) -> None:
        lasting = json.loads((AZURE / "lasting.json").read_text(encoding="utf-8"))["resources"]
        self.assertEqual(self.parts["account"]["resources"][0], lasting[0])
        here = next(r for r in self.setup["resources"] if "'person', 'jobs'" in r["name"])
        self.assertEqual([here["scope"]], [r["scope"] for r in lasting[1:]])
        self.assertIn("48e5e92e-a480-4e71-aa9c-2778f4c13781", lasting[1]["properties"]["roleDefinitionId"])
        self.assertEqual("[equals(parameters('accountGroup'), resourceGroup().name)]", here["condition"], "with an account that stays the run gives no right there")
        for part, names in (("setup", {"accountGroup"}), ("pool", {"poolName", "runGroup"})):
            self.assertEqual(names, {k for k, v in self.parts[part]["parameters"].items() if "defaultValue" in v})
        self.assertEqual("cfdw", self.parts["pool"]["parameters"]["poolName"]["defaultValue"])


# -- the command --------------------------------------------------------------------------------------------------------------------------------------------------


class FastClock(burst_run.Clock):
    def __init__(self) -> None:
        self.at = datetime(2027, 1, 4, 10, 0, tzinfo=UTC)

    def now(self) -> datetime:
        return self.at

    def sleep(self, seconds: float) -> None:
        self.at += timedelta(seconds=seconds)


PROOF = '''import hashlib, json, pathlib, sys
a = sys.argv[1:]
if a[0] == "check":
    print(json.dumps({"runKey": "a" * 64, "kind": a[2], "localRunId": "planted-local", "speedMs": 7.0, "angleDeg": 3.0, "files": 9, "bytes": 1234}))
elif a[0] == "prepare":
    f = pathlib.Path(a[5]); (f / "send" / "case" / "cfdw-1").mkdir(parents=True)
    (f / "send" / "job.json").write_text(json.dumps({"id": "cfdw-1", "constraints": {"maxWallClockTime": "PT%dM" % json.loads(pathlib.Path(a[4]).read_text())["timeLimitMinutes"]}}))
    print(json.dumps({"jobId": "cfdw-1", "runId": "planted-run", "runKey": "a" * 64, "deadlineUtc": "x", "highestCost": 4.34 if a[2] == "section" else 9.32}))
else:
    assert (pathlib.Path(a[1]) / "back" / "result.json").exists()
    if (pathlib.Path(__file__).with_name("refuse")).exists():
        print(json.dumps({"code": "AZ-BUNDLE-PATH", "message": "A result file is damaged."})); sys.exit(3)
    with pathlib.Path(__file__).with_name("accepted.txt").open("a") as said:
        said.write(hashlib.sha256((pathlib.Path(a[1]) / "back" / "U.gz").read_bytes()).hexdigest() + "\\n")
    v = {"name": "Cl", "here": 0.3, "azure": 0.3, "difference": 0.0, "band": 0.001, "inside": True}
    print(json.dumps({"state": "Ready", "reason": None, "azureState": "Completed", "hereState": "Completed", "azureSolveMinutes": 12.0, "hereSolveMinutes": 20.0, "azureCells": 75078, "hereCells": 75078, "values": [v]}))
'''


def in_process(words: list[str], **options: Any) -> subprocess.CompletedProcess[str]:
    """The same stand-in with no process of its own: a run that waits for hours asks hundreds of times."""
    if words[1].endswith("proof.py"):   # the stand-in of the product's tool
        said, code = io.StringIO(), 0
        with contextlib.redirect_stdout(said), unittest.mock.patch.object(sys, "argv", words[1:]):
            try:
                exec(compile(PROOF, words[1], "exec"), {"__name__": "__main__", "__file__": words[1]})
            except SystemExit as e:
                code = int(e.code or 0)
        return subprocess.CompletedProcess(words, code, said.getvalue(), "")
    if "az_stand_in.py" not in words[1]:
        return real_run(words, **options)
    environments.append((" ".join(words[3:6]), options["env"]))
    hooks and hooks[-1](words[3:])
    out, err = io.StringIO(), io.StringIO()
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
        code = burst_run.az_stand_in.main(words[2:])
    return subprocess.CompletedProcess(words, code, out.getvalue(), err.getvalue())


os_unlink = Path.unlink
real_run, real_copytree, in_repository = subprocess.run, burst_run.shutil.copytree, burst_run.in_repository


environments: list[tuple[str, dict[str, str]]] = []
hooks: list[Any] = []   # the last one hears of each call before it takes place


class Bench:
    """A folder with a stand-in CLI, a stand-in of the product's tool and a small bundle."""

    def __init__(self, **state: Any) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.cli, self.folder, self.bundle = self.root / "cli", self.root / "run", self.root / "bundle"
        self.cli.mkdir()
        (self.bundle / "node").mkdir(parents=True)
        (self.bundle / "node" / "cfdw-node").write_text("planted", encoding="utf-8")
        shutil.copyfile(AZURE / "install.sh", self.bundle / "install.sh")
        bundle.seal(self.bundle)
        (self.root / "proof.py").write_text(PROOF, encoding="utf-8")
        (self.cli / "state.json").write_text(json.dumps(state), encoding="utf-8")
        results = self.cli / "results"
        results.mkdir()
        (results / "U.gz").write_bytes(b"planted field")
        (results / "result.json").write_text(json.dumps({"runId": "planted-run", "files": [{"name": "U.gz", "bytes": 13, "sha256": hashlib.sha256(b"planted field").hexdigest()}]}), encoding="utf-8")
        self.home, self.packages = self.root / "home", self.root / "bundle.lock.json"
        self.home.mkdir()
        self.apart, self.awake = timedelta(0), []
        self.packages.write_text(json.dumps({"packages": []}), encoding="utf-8")
        self.clock = FastClock()
        self.asked: list[str] = []
        self.said, self.out = "", None

    def run(self, kind: str, *more: str, answer: str | list[str] | BaseException = "", cap: str = "5", spent: str = "0") -> int:
        def ask(text: str) -> str:
            self.asked.append(text)
            if isinstance(answer, BaseException):
                raise answer
            return answer.pop(0) if isinstance(answer, list) else answer

        words = [kind, "--subscription", NAME, *more]
        if kind == "fetch":
            words += ["--folder", str(self.folder)]
        elif kind != "clean":
            words += ["--project", "planted.cfdw", "--bundle", str(self.bundle), "--folder", str(self.folder), "--alert", ADDRESS, "--cap", cap, "--spent", spent]
        self.out = out = io.StringIO()
        # tools/run-tests.sh keeps the temporary folders in the repository. There they stand for a folder outside; the rule itself has a test of its own.
        outside = unittest.mock.patch.object(burst_run, "in_repository", lambda path: not path.is_relative_to(self.root) and in_repository(path))
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out), outside, unittest.mock.patch.object(bundle, "LOCK", self.packages):
            try:
                code = burst_run.main(words, command=[sys.executable, str(AZURE / "az_stand_in.py"), str(self.cli)], proof=[sys.executable, str(self.root / "proof.py")], world=burst_run.World(price=lambda region: Decimal("1.81"), azure_time=lambda: self.clock.now() + self.apart, awake=lambda on: self.awake.append(on) or True, ask=ask, clock=self.clock, home=self.home))
            except SystemExit as e:   # argparse
                code = int(e.code or 0)
        self.said += out.getvalue()
        return code

    @property
    def calls(self) -> list[list[str]]:
        path = self.cli / "calls.jsonl"
        return [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines()] if path.exists() else []

    @property
    def state(self) -> dict[str, Any]:
        return burst_run.az_stand_in.EMPTY | json.loads((self.cli / "state.json").read_text(encoding="utf-8"))

    def made(self) -> list[str]:
        return [" ".join(c[:3]) for c in self.calls if c[1] == "create" or c[2:3] == ["create"] or c[2:3] == ["upload-batch"]]


ACCOUNT, MARK_OF_IT = "cfdw-account-stays1", {"cfdw": "burst-account"}
STAYS: dict[str, Any] = {"groups": {ACCOUNT: MARK_OF_IT}, "home": NIL}


class Command(unittest.TestCase):
    def bench(self, *, process: bool = False, **state: Any) -> Bench:
        b = Bench(**state)
        if not process:
            patch = unittest.mock.patch.object(burst_run.subprocess, "run", in_process)
            patch.start()
            self.addCleanup(patch.stop)
        self.addCleanup(b.temp.cleanup)
        self.addCleanup(hooks.clear)
        return b

    def nothing_made(self, b: Bench, what: str) -> None:
        self.assertEqual([], b.made(), what + "\n" + b.said)
        self.assertFalse(b.folder.exists(), what + ": a folder")

    def nothing_left(self, b: Bench, what: str) -> None:
        self.assertEqual({}, b.state["groups"], what + "\n" + b.said)
        self.assertIn("GONE: Azure says that the group does not exist", b.said, what)

    def test_dry_run_shows_the_steps_and_calls_nothing(self) -> None:
        b = self.bench()
        self.assertEqual(0, b.run("section"), b.said)
        self.assertEqual([], b.calls)
        for step in ("group create", "deployment group create", "upload-batch", "batch job create", "download-batch", "group delete", "HIGHEST COST: $5.70", "DRY RUN: nothing was sent"):
            self.assertIn(step, b.said)
        self.assertEqual([], b.asked, "a dry run asks nothing")

    def test_good_run_ends_compared_and_gone(self) -> None:
        b = self.bench(process=True)   # the CLI is started as it is live: by its own command, with no shell
        self.assertEqual(0, b.run("section", "--send", answer="5.70"), b.said)
        self.nothing_left(b, "a good run")
        self.assertIn("Cl: here 0.3, Azure 0.3", b.said)
        self.assertIn("MEASURED: a computer was on for at most", b.said)
        self.assertEqual(1, sum(c[:3] == ["batch", "job", "create"] for c in b.calls), "requests for a job")
        order = [" ".join(c[:3]) for c in b.calls]
        self.assertLess(order.index("batch account show"), next(i for i, c in enumerate(b.calls) if c[:3] == ["deployment", "group", "create"] and "setup" in c), "the core limit is read before anything that bills")
        self.assertFalse((b.folder / "terms.json").exists() or (b.folder / "send" / "job.json").exists(), "files with ids that stay")

    def test_what_is_printed_and_kept_holds_nothing_private(self) -> None:
        secret = "11111111-2222-3333-4444-555555555555"
        b = self.bench(accounts=[{"name": NAME, "id": secret, "tenantId": secret, "state": "Enabled"}],
                       faults=[{"call": "setup --template-file", "text": f"(InvalidTemplate) {secret} {NAME} {ADDRESS} cfdwstore refused"}])
        self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
        kept = "".join(p.read_text(encoding="utf-8", errors="replace") for p in b.folder.rglob("*") if p.is_file())
        self.assertIn("InvalidTemplate", b.said)
        self.assertNotIn("refused", kept, "of Azure's words only the codes are kept")
        for value in (secret, NAME, ADDRESS):
            self.assertNotIn(value, b.said)
            self.assertNotIn(value, kept)
        self.nothing_left(b, "a setup that failed")

    def test_only_the_typed_amount_or_the_named_run_approves(self) -> None:
        for what, more, typed in (("nothing typed", (), ""), ("yes", (), "yes"), ("another amount", (), "4.3"), ("the end of the input", (), EOFError()), ("Ctrl+C", (), KeyboardInterrupt()),
                                  ("the other run", ("--approve", "wing:5"), ""), ("another cap", ("--approve", "section:10"), ""), ("a plain yes", ("--approve", "yes"), "")):
            b = self.bench()
            self.assertEqual(2, b.run("section", "--send", *more, answer=typed), what + b.said)
            self.nothing_made(b, what)
        b = self.bench()
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual([], b.asked, "a named approval asks nothing")

    def test_what_is_not_as_expected_stops_before_anything_is_made(self) -> None:
        cases: list[tuple[str, dict[str, Any], dict[str, Any]]] = [
            ("another subscription", {"accounts": [{"name": "other", "id": NIL, "tenantId": NIL, "state": "Enabled"}]}, {}),
            ("two of one name", {"accounts": [{"name": NAME, "id": NIL, "tenantId": NIL, "state": "Enabled"}] * 2}, {}),
            ("a disabled one", {"accounts": [{"name": NAME, "id": NIL, "tenantId": NIL, "state": "Disabled"}]}, {}),
            ("a service that is off", {"registered": "NotRegistered"}, {}),
            ("signed out", {"faults": [{"call": "account list", "text": "Please run 'az login' to setup account."}]}, {}),
            ("an answer of another shape", {"accounts": [{"name": NAME, "state": "Enabled"}]}, {}),
            ("over the cap", {}, {"cap": "4"}),
            ("the sum of all runs", {}, {"spent": "80"}),
        ]
        for what, state, terms in cases:
            b = self.bench(**state)
            self.assertEqual(2, b.run("section", "--send", "--approve", f"section:{terms.get('cap', '5')}", **terms), what + b.said)
            self.nothing_made(b, what)
        b = self.bench()
        self.assertEqual(2, b.run("section", "--send", cap="6"), "a cap over the human's")
        self.assertEqual(2, b.run("wing", "--send", cap="11"), "a cap over the human's")
        (b.bundle / "node" / "cfdw-node").write_text("changed", encoding="utf-8")
        self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), "a changed bundle")
        self.nothing_made(b, "refused terms")

    def test_a_folder_in_a_repository_is_refused(self) -> None:
        b = self.bench()
        b.folder = ROOT / "tools" / "azure" / "planted"
        self.assertEqual(2, b.run("section"))
        self.assertFalse(b.folder.exists())

    def test_too_few_cores_ends_before_anything_that_bills(self) -> None:
        b = self.bench(quota=8)
        self.assertEqual(4, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual(["group create --name", "deployment group create"], b.made())
        self.nothing_left(b, "too few cores")
        self.assertIn("a person opens the Azure portal, Help + support", b.said)
        self.assertIn("Ledger: | ", b.said, "the ledger counts it")
        self.assertIn("| 5.70 | 0.00 | - | 0.00 |", b.said, "a Batch account alone costs nothing")

    def test_every_way_out_deletes(self) -> None:
        lost = "ConnectionError: no route"
        cases: list[tuple[str, dict[str, Any]]] = [
            ("the first thing fails", {"faults": [{"call": "group create --name", "text": "(AuthorizationFailed) no"}]}),
            ("no image", {"images": []}),
            ("the setup fails", {"faults": [{"call": "setup --template-file", "text": "(DeploymentFailed) no"}]}),
            ("no upload", {"faults": [{"call": "upload-batch", "text": "no", "times": 99}]}),
            ("the job is refused", {"faults": [{"call": "job create", "text": "(ActiveJobAndScheduleQuotaReached) no", "times": 99}]}),
            ("no computer comes", {"no_node": True, "ends_after": 999}),
            ("a computer of no use", {"node_state": "unusable", "ends_after": 999}),
            ("a job without an end", {"ends_after": 9999}),
            ("no result", {"no_result": True}),
            ("the delete has no answer for a time", {"no_result": True, "faults": [{"call": "group show", "text": lost, "times": 12}]}),
            ("the first delete is lost", {"faults": [{"call": "group delete", "text": lost, "times": 3}], "quota": 8}),
        ]
        for what, state in cases:
            b = self.bench(**state)
            self.assertIn(b.run("section", "--send", "--approve", "section:5"), (1, 4), what + b.said)
            self.nothing_left(b, what)

    def test_a_lost_answer_never_makes_a_second_job(self) -> None:
        b = self.bench(faults=[{"call": "job create", "text": "ConnectionError: the answer was lost", "after": True}])
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual(1, sum(c[:3] == ["batch", "job", "create"] for c in b.calls), "requests for a job")

    def test_ctrl_c_in_the_run_deletes(self) -> None:
        b = self.bench(ends_after=999)
        self.break_in(b, KeyboardInterrupt(), at=3)
        self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.nothing_left(b, "Ctrl+C")

    def break_in(self, b: Bench, how: BaseException, at: int, times: int = 1) -> None:
        """At the given long sleep, and the ones after it, the person or the system breaks in."""
        slept, count = b.clock.sleep, [0]

        def sleep(seconds: float) -> None:
            count[0] += seconds == burst_run.POLL_S
            if seconds == burst_run.POLL_S and at <= count[0] < at + times:
                raise how
            slept(seconds)

        b.clock.sleep = sleep   # type: ignore[method-assign]

    def test_not_gone_is_never_called_gone(self) -> None:
        b = self.bench(stays=True)
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertIn("NOT CONFIRMED GONE", b.said)
        self.assertNotIn("GONE: Azure says", b.said)

    def kept(self, b: Bench, what: str) -> None:
        """The result still stands in Azure: its group is there, and nobody asked to delete it."""
        self.assertEqual(1, len(b.state["groups"]), what + "\n" + b.said[-900:])
        self.assertEqual([], [c for c in b.calls if c[:2] == ["group", "delete"]], what)
        self.assertIn("KEPT", b.said, what)

    def test_a_result_that_is_not_good_is_kept(self) -> None:
        good = {"runId": "planted-run", "files": [{"name": "U.gz", "bytes": 13, "sha256": hashlib.sha256(b"planted field").hexdigest()}]}
        for what, name, text in (("a changed file", "U.gz", "planted fielD"), ("a list that names no file", "result.json", json.dumps(good | {"files": []})), ("the list of another run", "result.json", json.dumps(good | {"runId": "other"})),
                                 ("a list that is no list", "result.json", "[1]")):
            b = self.bench()
            (b.cli / "results" / name).write_text(text, encoding="utf-8")
            self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), what + b.said)
            self.kept(b, what)
        b = self.bench()
        (b.cli / "results" / "result.json").unlink()
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.kept(b, "files with no list")
        b = self.bench()
        (b.root / "refuse").write_text("", encoding="utf-8")
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.kept(b, "the product does not take it")
        (b.root / "refuse").unlink()
        self.assertEqual(0, b.run("fetch", "--send"), b.said)
        self.nothing_left(b, "after the product took it")

    def left(self, b: Bench, **groups: str) -> None:
        """Groups of earlier runs, with the marks that this computer remembers of them."""
        (b.home / "burst-runs.json").write_text(json.dumps({name: burst_run.sealed({"group": name, "mark": v, "subscription": hashlib.sha256(f"{v}|{NIL}|{NIL}".encode()).hexdigest(), "cap": "5", "made": "2027-01-04T09:00:00Z", "folder": str(b.root / "lost")}) for name, v in ((k.replace("_", "-"), v) for k, v in groups.items())}), encoding="utf-8")

    def test_leftovers_stop_a_new_run_and_clean_deletes_only_ours(self) -> None:
        groups = {"cfdw-proof-0001": {"cfdw": "burst-proof", "run": "m1", "result": "none"}, "somebody-elses": {"cfdw": "burst-proof"}}
        b = self.bench(groups=groups)
        self.left(b, cfdw_proof_0001="m1")
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.nothing_made(b, "a leftover")
        self.assertEqual(0, b.run("clean", "--send"), b.said)
        self.assertEqual({"somebody-elses"}, set(b.state["groups"]))
        b = self.bench(groups=dict(list(groups.items())[:1]))
        self.left(b, cfdw_proof_0001="m1")
        self.assertEqual(2, b.run("section", "--send", "--approve", "section:5", "--delete-leftovers"), "a start with nobody at the keyboard deletes nothing old")
        self.assertEqual([], b.calls)
        self.assertEqual(0, b.run("section", "--send", answer=["DELETE", "5.70"]), b.said)
        self.nothing_left(b, "a leftover that was deleted first")

    # -- the conditions of the Distributed Systems lens, 2026-12-31

    def result_is_here(self, b: Bench, what: str) -> None:
        for folder in (b.folder / "back", b.folder.with_name(b.folder.name + "-second-copy")):
            self.assertEqual(b"planted field", (folder / "U.gz").read_bytes() if (folder / "U.gz").exists() else b"", what + f": {folder.name}\n" + b.said)

    def test_hours_without_an_answer_never_cost_a_finished_result(self) -> None:
        lost = "ConnectionError: no route"
        for what, call, times in (("two hours of sleep or no network while it runs", "job show", 120), ("ten hours while the result comes", "download-batch", 600), ("ten hours with no list of it", "blob list", 600)):
            b = self.bench(ends_after=1, faults=[{"call": call, "text": lost, "times": times, "skip": int(call == "job show")}])   # the limit of the job was read; by the first answer Azure has ended it
            self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), what + b.said[-900:])
            self.result_is_here(b, what)
            self.nothing_left(b, what)

    def test_the_computer_goes_before_the_result_and_the_wait_has_an_end(self) -> None:
        b = self.bench(faults=[{"call": "blob list", "text": "(ExpiredAuthenticationToken) no", "times": 1500}])
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        order = [" ".join(c[:3]) for c in b.calls]
        self.assertLess(order.index("batch pool delete"), order.index("storage blob list"), "the computer costs, so it goes first")
        self.assertGreaterEqual(b.clock.now() - datetime(2027, 1, 4, 10, 0, tzinfo=UTC), timedelta(hours=24), "the time that was printed")
        self.kept(b, "a day of failed reads, and then the connection is back")
        self.assertEqual(0, b.run("fetch", "--send"), b.said[-900:])
        self.result_is_here(b, "after the kept day")
        self.nothing_left(b, "after the kept day")

    def test_a_setup_that_took_too_long_sends_nothing(self) -> None:
        b = self.bench()
        deploy = burst_run.Run.deploy

        def slow(run: Any, name: str, values: dict[str, str]) -> None:
            deploy(run, name, values)
            b.clock.sleep(0 if name != "pool" else 11 * 60)

        with unittest.mock.patch.object(burst_run.Run, "deploy", slow):
            self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual(0, sum(c[:3] == ["batch", "job", "create"] for c in b.calls), "requests for a job")
        self.nothing_left(b, "a slow setup")

    def test_a_killed_start_is_resumed_and_its_result_is_never_deleted_unseen(self) -> None:
        b = self.bench(ends_after=5)
        self.break_in(b, SystemExit(9), at=2)   # the process is killed, or the laptop restarts
        self.assertEqual(9, b.run("section", "--send", "--approve", "section:5"))
        name = next(iter(b.state["groups"]))
        first, b.folder = b.folder, b.root / "another"
        self.assertEqual(6, b.run("section", "--send", answer=["DELETE", "5.70"]), "a new run over a result that nobody has brought")
        self.assertEqual(6, b.run("clean", "--send"), b.said)
        self.assertEqual([name], list(b.state["groups"]), "clean leaves it")
        b.folder = first
        self.assertEqual(0, b.run("fetch", "--send"), b.said)
        self.result_is_here(b, "after a restart")
        self.nothing_left(b, "after a restart")
        self.assertIn("Cl: here 0.3, Azure 0.3", b.said)
        self.assertEqual(1, sum(c[:3] == ["batch", "job", "create"] for c in b.calls), "requests for a job in all")

    def test_a_result_can_be_given_up_by_its_name_alone(self) -> None:
        b = self.bench(ends_after=99)
        self.break_in(b, KeyboardInterrupt(), at=2, times=9)   # once while it runs, and again while the result is looked for
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertFalse(b.state["pool"], "the computer is gone all the same")
        name = next(iter(b.state["groups"]))
        self.assertIn(name, b.said)
        self.assertEqual(6, b.run("clean", "--send", "--even-unfetched", "cfdw-proof-of-another"), b.said)
        self.assertEqual(0, b.run("clean", "--send", "--even-unfetched", name), b.said)
        self.nothing_left(b, "given up")

    def test_the_longest_time_of_a_computer_costs_no_more_than_is_shown(self) -> None:
        r = burst_run
        for kind, cap in (("section", "5"), ("wing", "10")):
            # Each way in which a computer can be on by the rules of the command, added up from its figures: the send, the limit, the wait after it, and then the end.
            waited = r.SEND_WITHIN + r.MINUTES[kind] + r.LATE
            ways = {"the pool lets it go": waited + r.POOL_LATE, "this command ends it": waited + r.ENDING + r.LAST_TRY + r.CALLS + r.DELETION}
            for way, minutes in ways.items():
                self.assertLessEqual(minutes, r.minutes_on(kind), way)
            full = Decimal(max(ways.values())) * Decimal("1.81") / 60 + r.OTHER_COSTS
            b = self.bench()
            self.assertEqual(0, b.run(kind, "--send", "--approve", f"{kind}:{cap}", cap=cap), b.said)
            record = json.loads((b.folder / "run.json").read_text(encoding="utf-8"))
            self.assertEqual(HIGHEST[kind], record["highestCost"])
            self.assertLessEqual(full, Decimal(record["highestCost"]), kind)
            self.assertIn(f"HIGHEST COST: ${record['highestCost']}", b.said)
            self.assertEqual(kind == "section", "OVER YOUR CAP in one case: $4.49 is the most" in b.said)
            self.assertEqual(kind == "section", Decimal(record["highestCost"]) > Decimal(cap), "only the section, and it says so")
            pool = next(c for c in b.calls if c[:3] == ["deployment", "group", "create"] and "pool" in c)
            self.assertIn("poolEnd=" + record["poolEnd"], pool)
            self.assertEqual(r.MINUTES[kind] + r.SEND_WITHIN + r.LATE, (datetime.fromisoformat(record["poolEnd"]) - datetime.fromisoformat(record["sentAt"])).total_seconds() / 60)   # the clock of the test stands while a call runs
        with unittest.mock.patch.dict(r.MINUTES, wing=206):   # a wing that would pass its cap in its last way is refused
            b = self.bench()
            self.assertEqual(2, b.run("wing", "--send", "--approve", "wing:10", cap="10"), b.said)
            self.nothing_made(b, "over the cap")

    def test_without_a_second_copy_nothing_is_deleted(self) -> None:
        b = self.bench()
        with unittest.mock.patch.object(burst_run.shutil, "copytree", side_effect=lambda *a, **k: (_ for _ in ()).throw(OSError("full")) if "second-copy" in str(a[1]) else real_copytree(*a, **k)):
            self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual(1, len(b.state["groups"]))
        self.assertFalse(b.state["pool"])

    # -- the conditions of the Security lens, 2026-12-31

    def test_no_azure_setting_of_this_computer_is_passed_on(self) -> None:
        planted = {"AZURE_STORAGE_KEY": "planted-key", "AZURE_BATCH_ACCOUNT": "somebody-elses", "AZURE_BATCH_ACCESS_KEY": "planted-key", "azure_defaults_group": "somebody-elses"}
        environments.clear()
        b = self.bench(quota=8)
        with unittest.mock.patch.dict(burst_run.os.environ, planted):
            self.assertEqual(4, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertGreater(len(environments), 5)
        for call, given in environments:
            self.assertFalse(set(planted.values()) & set(given.values()), call)
        b = self.bench(groups={"cfdw-proof-0001": {"cfdw": "burst-proof", "run": "m1", "result": "none"}})
        self.left(b, cfdw_proof_0001="m1")
        self.assertEqual(0, b.run("clean", "--send"), b.said)
        self.assertEqual([], [c for c in b.calls if c[:3] == ["batch", "pool", "delete"]], "a pool of an account that is not named")

    def test_a_second_start_is_refused_while_one_runs(self) -> None:
        b = self.bench()
        held = burst_run.only_one(b.home / "burst-run.lock")
        for kind in ("section", "clean"):
            self.assertEqual(2, b.run(kind, "--send", *(("--approve", "section:5") if kind == "section" else ())), b.said)
        self.assertEqual([], b.calls)
        held.close()
        self.assertEqual(0, b.run("clean", "--send"), b.said)

    def test_a_bundle_that_is_not_the_one_of_the_lock_is_refused(self) -> None:
        for what, rows in (("a package that is missing", [{"url": "https://planted.invalid/p_1.deb", "sha256": "0" * 64}]), ("none", [])):
            b = self.bench()
            b.packages.write_text(json.dumps({"packages": rows}), encoding="utf-8")
            if not rows:   # the bundle holds one that the lock lacks
                (b.bundle / "extra.deb").write_text("planted", encoding="utf-8")
                bundle.seal(b.bundle)   # the old manifest is hashed with it, so it is made again without itself
                lines = [l for l in (b.bundle / "manifest.sha256").read_text(encoding="utf-8").splitlines(keepends=True) if "manifest" not in l]
                (b.bundle / "manifest.sha256").write_text("".join(lines), encoding="utf-8", newline="\n")
            self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), what + b.said)
            self.assertIn("are not those of bundle.lock.json", b.said)
            self.nothing_made(b, what)

    def test_a_good_run_says_the_image_and_nothing_private(self) -> None:
        secret = "11111111-2222-3333-4444-555555555555"
        b = self.bench(accounts=[{"name": NAME, "id": secret, "tenantId": secret, "state": "Enabled"}])
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual("24.04.202612010", json.loads((b.folder / "task.json").read_text(encoding="utf-8"))["imageVersion"])
        kept = b.said + "".join(p.read_text(encoding="utf-8", errors="replace") for p in b.root.rglob("*") if p.is_file() and b.cli not in p.parents)
        for value in (secret, NAME, ADDRESS):
            self.assertNotIn(value, kept)

    # -- the findings of GPT-6.3 Astra, 2026-12-31: each a sequence of events

    def test_a_kept_result_costs_as_little_as_it_can_and_says_its_dates(self) -> None:
        b = self.bench(faults=[{"call": "blob list", "text": "ConnectionError", "times": 9999}])
        self.break_in(b, KeyboardInterrupt(), at=6)
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual([], b.state.get("endpoints", "both"), "the endpoints serve the computer alone")
        self.assertIn("about $0.05 a day", b.said)
        self.assertIn("Azure deletes the files by itself from 2027-01-11", b.said)
        b = self.bench(faults=[{"call": "blob list", "text": "ConnectionError", "times": 9999}, {"call": "private-endpoint delete", "text": "(AnotherOperationInProgress) no", "times": 9}])
        self.break_in(b, KeyboardInterrupt(), at=6)
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertIn("about $0.53 a day", b.said)
        self.assertRegex(b.said, r"the cap of \$5 is passed on 2027-01-\d\d")

    def test_a_computer_that_may_be_on_is_never_hidden_behind_the_price_of_storage(self) -> None:
        b = self.bench(faults=[{"call": "pool delete", "text": "(InternalServerError) no", "times": 9999}, {"call": "blob list", "text": "ConnectionError", "times": 9999}])
        self.break_in(b, KeyboardInterrupt(), at=8)
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertIn("A COMPUTER MAY STILL BE ON", b.said)
        self.assertIn("$1.81 an hour, $43.44 a day", b.said)
        self.assertNotIn("No computer is on. What is left", b.said)
        self.assertIn("COST UNKNOWN, up to $5.70 until now, and it can go on", b.said)

    def test_a_group_of_somebody_else_is_never_touched(self) -> None:
        # The name is taken between the look and the request, once by a group with other tags, once by one that looks like ours.
        whose: dict[str, str] = {}

        def taken(words: list[str]) -> None:
            if words[:2] == ["group", "create"]:
                state = b.state
                state["faults"] = [{"call": "group create", "text": "(Conflict) 409"}]
                state["groups"][words[words.index("--name") + 1]] = whose
                (b.cli / "state.json").write_text(json.dumps(state), encoding="utf-8")

        for whose in ({"owner": "somebody"}, {"cfdw": "burst-proof", "run": "another mark"}):
            b = self.bench()
            hooks.append(taken)
            self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), b.said)
            hooks.clear()
            self.assertEqual([whose], list(b.state["groups"].values()), "the group of somebody else")
            self.assertEqual([], [c for c in b.calls if c[1:2] == ["delete"] or c[2:3] == ["delete"]], "a delete of any kind")
            self.assertNotIn("GONE:", b.said)
        # The name is taken before: nothing is asked for at all.
        b = self.bench()
        with unittest.mock.patch.object(burst_run.secrets, "token_hex", lambda n: "ab" * n):
            (b.cli / "state.json").write_text(json.dumps({"groups": {"cfdw-proof-" + "ab" * 6: {"owner": "somebody"}}}), encoding="utf-8")
            self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.nothing_made(b, "a name that is taken")

    def test_clean_and_fetch_need_the_mark_and_not_the_name_alone(self) -> None:
        groups = {"cfdw-proof-0001": {"cfdw": "burst-proof", "run": "another", "result": "none"}, "cfdw-proof-0002": {"cfdw": "burst-proof", "run": "m2", "result": "none"}}
        b = self.bench(groups=groups)
        self.left(b, cfdw_proof_0001="m1")   # one was made again by somebody, one this computer never made
        self.assertEqual(5, b.run("clean", "--send", "--even-unfetched", "cfdw-proof-0001", "--even-unfetched", "cfdw-proof-0002"), b.said)
        self.assertEqual(groups, b.state["groups"])
        b = self.bench(ends_after=5)
        self.break_in(b, SystemExit(9), at=2)
        b.run("section", "--send", "--approve", "section:5")
        record = b.folder / "run.json"
        record.write_text(record.read_text(encoding="utf-8").replace(json.loads(record.read_text(encoding="utf-8"))["mark"], "0" * 32), encoding="utf-8")   # a file that somebody changed
        before = b.state["groups"]
        self.assertEqual(5, b.run("fetch", "--send"), b.said)
        self.assertIn("A COMPUTER MAY STILL BE ON", b.said)
        self.assertEqual(before, b.state["groups"])
        self.assertEqual([], [c for c in b.calls if c[2:3] == ["delete"]])

    def test_the_laptop_stays_awake_and_its_clock_is_compared_twice(self) -> None:
        b = self.bench()
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual([True, False], b.awake)
        b = self.bench()
        b.apart = timedelta(minutes=3)
        self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.nothing_made(b, "a clock that is wrong from the start")
        # It is right at the start and jumps while the setup is made: the end of the pool would move with it.
        b = self.bench()

        def jump(words: list[str]) -> None:
            if words[:3] == ["storage", "blob", "upload-batch"]:
                b.apart = timedelta(minutes=-90)

        hooks.append(jump)
        self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
        hooks.clear()
        self.assertEqual([], [c for c in b.calls if c[:3] == ["batch", "job", "create"] or "pool" in c and c[0] == "deployment"], "a pool or a job")
        self.nothing_left(b, "a clock that jumped")

    def test_a_computer_that_nobody_saw_is_not_free(self) -> None:
        # The network is gone from the send until the job has ended: no look ever saw the computer.
        b = self.bench(ends_after=1, faults=[{"call": "job show", "text": "ConnectionError", "times": 50, "skip": 1}])
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertIn("COST UNKNOWN, at most $5.70", b.said)
        self.assertIn("| unknown, at most 5.70 | - | 5.70 |", b.said)
        self.assertNotIn("at most 0 minutes", b.said)
        self.assertFalse(json.loads((b.folder / "cost.json").read_text(encoding="utf-8"))["measured"])
        # It was seen late: it can have been on since the last look that saw none.
        b = self.bench(ends_after=99, faults=[{"call": "node list", "text": "ConnectionError", "times": 20}], no_result=True)
        b.run("section", "--send", "--approve", "section:5")
        self.assertGreaterEqual(json.loads((b.folder / "cost.json").read_text(encoding="utf-8"))["computerMinutes"], 69, "from the send to the end, 70 minutes later")

    def test_ctrl_c_at_any_step_leaves_nothing_or_a_kept_result(self) -> None:
        whole = self.bench()
        self.assertEqual(0, whole.run("section", "--send", "--approve", "section:5"), whole.said)
        steps = len(whole.calls)
        self.assertGreater(steps, 30)
        for step in range(steps):
            for twice in (False, True):
                b, count = self.bench(), [0]

                def press(words: list[str]) -> None:
                    count[0] += 1
                    if count[0] == step + 1 or (twice and count[0] == step + 4):
                        signal.raise_signal(signal.SIGINT)   # as the console does it: through the handler of the command

                hooks.append(press)
                code = b.run("section", "--send", "--approve", "section:5")
                hooks.clear()
                what = f"step {step + 1}, {'twice' if twice else 'once'}: {' '.join(whole.calls[step][:3])}\n" + b.said[-700:]
                groups = b.state["groups"]
                if groups:
                    self.assertEqual((6, "pending"), (code, next(iter(groups.values())).get("result")), what)
                    self.assertFalse(b.state["pool"], what)
                    self.assertIn("KEPT", b.said, what)
                else:
                    self.assertIn(code, (0, 1, 2), what)
                    self.assertTrue(code == 2 or "GONE" in b.said, what)
                self.assertEqual("before anything was made" in b.said or "Nothing was made" in b.said, not [c for c in b.calls if c[:2] == ["group", "create"]] and code == 2, what)
                self.assertFalse([p.name for p in b.folder.glob("*.raw")] if b.folder.exists() else [], what)

    def test_a_full_disk_never_stops_the_cleanup(self) -> None:
        whole = self.bench()
        whole.run("section", "--send", "--approve", "section:5")
        write_text, copytree = Path.write_text, shutil.copytree
        for full_from in range(len(whole.calls)):
            b, count = self.bench(), [0]

            def filled(words: list[str]) -> None:
                count[0] += 1

            def refuse(path: Path, *a: Any, **k: Any) -> int:
                if count[0] > full_from and (b.folder in path.parents or b.home in path.parents):
                    raise OSError(28, "No space left on device")
                return write_text(path, *a, **k)

            hooks.append(filled)
            with unittest.mock.patch.object(Path, "write_text", refuse):
                code = b.run("section", "--send", "--approve", "section:5")
            hooks.clear()
            what = f"full after call {full_from}: exit {code}\n" + b.said[-700:]
            if b.state["groups"]:
                self.assertEqual(6, code, what)
                self.assertFalse(b.state["pool"], what)
            else:
                self.assertTrue(code == 2 or "GONE" in b.said, what)
        self.assertIs(copytree, shutil.copytree)

    def test_no_path_token_or_host_of_this_computer_is_printed_or_kept(self) -> None:
        raw = ("(BadRequest) Authorization: Bearer abc.DEF-123_456 eyJ0eXAiOiJKV1QiLCJhbGciOi.eyJhdWQiOiJ.c2ln sig=Zm9v%3D AccountKey=c2VjcmV0 "
               "C:" + "\\".join(("", "Users", "planted.user", "x")) + " /" + "/".join(("home", "planted.user", "y")) + " plantedbatch.westus2.batch.azure.com 10.1.2.3 PLANTED-PC planted.user")
        computer = "-".join(("PLANTED", "PC"))
        planted = ("abc.DEF", "eyJ0", "eyJhdWQ", "Zm9v", "c2VjcmV0", "planted.user", "PLANTED-PC", "batch.azure.com", "10.1.2.3")
        with unittest.mock.patch.dict(burst_run.os.environ, dict(zip(("USERNAME", "COMPUTERNAME", "USERDOMAIN"), ("planted.user", computer, computer)))):
            b = self.bench(faults=[{"call": "setup --template-file", "text": raw}])
            self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
            kept = b.said + (b.folder / "error.txt").read_text(encoding="utf-8")
            for value in planted:
                self.assertNotIn(value, kept)
            # A dry run shows the paths that it would use.
            d = self.bench()
            d.bundle.rename(d.root / "Users")
            home = d.root / "Users"
            (home / "planted.user").mkdir()
            shutil.move(home / "node", home / "planted.user" / "node")
            shutil.move(home / "manifest.sha256", home / "planted.user" / "manifest.sha256")
            shutil.move(home / "install.sh", home / "planted.user" / "install.sh")
            d.bundle = home / "planted.user"
            self.assertEqual(0, d.run("section"), d.said)
            self.assertIn("upload-batch", d.said)
            self.assertNotIn("planted.user", d.said)

        # The download of a log is broken off after the file has its first bytes.
        def half(words: list[str]) -> None:
            if words[:3] == ["batch", "task", "file"]:
                Path(words[words.index("--destination") + 1]).write_text("host PLANTED-NODE", encoding="utf-8")
                signal.raise_signal(signal.SIGINT)

        b = self.bench()
        hooks.append(half)
        b.run("section", "--send", "--approve", "section:5")
        hooks.clear()
        self.assertEqual([], [p.name for p in b.folder.rglob("*") if p.is_file() and b"PLANTED-NODE" in p.read_bytes()])

    def test_a_kept_run_leaves_no_file_with_ids(self) -> None:
        b = self.bench(faults=[{"call": "blob list", "text": "ConnectionError", "times": 9999}])
        self.break_in(b, KeyboardInterrupt(), at=6)
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertFalse((b.folder / "terms.json").exists() or (b.folder / "send" / "job.json").exists())

    # -- the second read of GPT-6.3 Astra: the sequences that it played offline

    def test_a_blank_answer_is_no_empty_list(self) -> None:
        b = self.bench(faults=[{"call": "blob list", "blank": True, "times": 2}])
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.result_is_here(b, "two blank answers, then the list")
        b = self.bench(faults=[{"call": "blob list", "blank": True, "times": 99999}])
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        self.kept(b, "a day of blank answers")
        # Everywhere else a blank answer is no good news either.
        for call in ("account list", "group list", "provider show", "list-skus", "group exists"):
            b = self.bench(faults=[{"call": call, "blank": True, "times": 99}])
            self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), call + b.said)
            self.nothing_made(b, call)
        b = self.bench(no_result=True, faults=[{"call": "group exists --name", "blank": True, "times": 0}])
        gone = [0]

        def blank_after_delete(words: list[str]) -> None:
            if words[:2] == ["group", "delete"] and not gone[0]:
                gone[0] = 1
                state = b.state
                state["stays"], state["faults"] = True, [{"call": "group exists", "blank": True, "times": 99999}]
                (b.cli / "state.json").write_text(json.dumps(state), encoding="utf-8")

        hooks.append(blank_after_delete)
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        hooks.clear()
        self.assertNotIn("GONE:", b.said, "a blank answer to the last question")

    def stopped_while_it_looks(self, b: Bench) -> None:
        self.break_in(b, KeyboardInterrupt(), at=6)
        self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)

    def change(self, b: Bench, **state: Any) -> None:
        (b.cli / "state.json").write_text(json.dumps(b.state | state), encoding="utf-8")

    def test_each_endpoint_is_tried_and_the_cost_of_waiting_is_not_forgotten(self) -> None:
        busy = {"call": "delete --name cfdw-blob", "text": "(AnotherOperationInProgress) no", "times": 9}
        b = self.bench(faults=[{"call": "blob list", "text": "ConnectionError", "times": 9999}, busy])
        self.stopped_while_it_looks(b)
        self.assertEqual(["cfdw-blob"], b.state.get("endpoints", "both"), "the second is tried although the first fails")
        self.assertIn("still there and still cost: cfdw-blob", b.said)
        first = re.search(r"passed on (\S+)\.", b.said).group(1)
        cost = Decimal(json.loads((b.folder / "cost.json").read_text(encoding="utf-8"))["estimatedCostAtMost"])
        for day in (3, 6):   # the person tries again some days later, and again it does not come
            b.clock.at += timedelta(days=3)
            b.said = ""
            self.change(b, faults=[{"call": "blob list", "text": "ConnectionError", "times": 9999}, dict(busy, times=9)])
            self.break_in(b, KeyboardInterrupt(), at=2, times=9)
            self.assertEqual(6, b.run("fetch", "--send"), b.said)
            again = re.search(r"passed on (\S+)\.", b.said).group(1)
            self.assertLessEqual(abs((datetime.fromisoformat(first) - datetime.fromisoformat(again)).days), 1, f"day {day}: the day of the cap does not move away")
            now = Decimal(json.loads((b.folder / "cost.json").read_text(encoding="utf-8"))["estimatedCostAtMost"])
            self.assertGreater(now, cost, "what the days cost is in the sum")
            self.assertIn("takes the place of the earlier line", b.said)
            cost = now

    def test_a_group_that_took_the_name_after_the_delete_is_not_deleted(self) -> None:
        b = self.bench(no_result=True, faults=[{"call": "group delete", "text": "ConnectionError: the reply was lost", "after": True}])
        other, seen = {"owner": "somebody"}, [False]

        def replaced(words: list[str]) -> None:
            if seen[0] and words[:2] == ["group", "exists"] and not b.state["groups"]:
                self.change(b, groups={words[words.index("--name") + 1]: other})
            seen[0] = seen[0] or words[:2] == ["group", "delete"]

        hooks.append(replaced)
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        hooks.clear()
        self.assertNotIn("GONE: Azure says", b.said)
        self.assertEqual([other], list(b.state["groups"].values()))
        self.assertEqual(1, sum(c[:2] == ["group", "delete"] for c in b.calls), "deletes")

    def test_not_gone_with_a_computer_says_its_price(self) -> None:
        b = self.bench(stays=True, faults=[{"call": "pool delete", "text": "(InternalServerError) no", "times": 99999}])
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        self.result_is_here(b, "the result was taken")
        self.assertIn("A COMPUTER MAY STILL BE ON", b.said)
        self.assertIn("$43.44 a day", b.said)
        self.assertNotIn("at most $5.70:", b.said, "5.70 is no bound while it can go on")

    def test_of_the_words_of_others_only_codes_are_shown_or_kept(self) -> None:
        raw = ("ERROR: {'error': {'code': 'DeploymentFailed', 'message': 'KitchenPc said access_token=\'abcSECRETdef\' and \"code\": \"QuotaExceeded\" for Microsoft.Network/privateEndpoints', 'tenant': 'planted.onmicrosoft.com'}} "
               "(KitchenPc) (JohnSmith) Status: 429 refresh_token: 'xyzSECRET' at kitchen-pc")
        b = self.bench(faults=[{"call": "setup --template-file", "text": raw}])
        self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
        kept = (b.folder / "error.txt").read_text(encoding="utf-8")
        for good in ("code DeploymentFailed", "code QuotaExceeded", "HTTP 429", "Microsoft.Network/privateEndpoints"):
            self.assertIn(good, kept)
        for bad in ("SECRET", "itchen", "JohnSmith", "onmicrosoft", "planted"):
            self.assertNotIn(bad, kept + b.said)
        b = self.bench()
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual("dpkg: error processing archive x.deb\n(1 of 2 lines are not of a kind that is kept)\n", (b.folder / "stdout.txt").read_text(encoding="utf-8"))

    def test_a_write_that_was_broken_off_leaves_no_ids(self) -> None:
        b = self.bench()
        replace = Path.replace

        def broken(path: Path, to: Any) -> Path:
            if path.name == "terms.json.part":
                raise OSError(28, "planted")
            return replace(path, to)

        with unittest.mock.patch.object(Path, "replace", broken), unittest.mock.patch.object(Path, "unlink", lambda path, missing_ok=False: None if path.name == "terms.json.part" and not swept else unlink(path, missing_ok=missing_ok)):
            unlink, swept = os_unlink, []
            sweep = burst_run.Run.sweep
            with unittest.mock.patch.object(burst_run.Run, "sweep", lambda run: (swept.append(1), sweep(run))):
                self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual([], [p.name for p in b.folder.rglob("*") if "terms" in p.name], "a half-written file, which the system did not let go at first")

    def test_the_end_of_the_computer_is_not_forgotten_on_a_restart(self) -> None:
        b = self.bench(faults=[{"call": "blob list", "text": "ConnectionError", "times": 9999}])
        self.stopped_while_it_looks(b)
        minutes = json.loads((b.folder / "cost.json").read_text(encoding="utf-8"))["computerMinutes"]
        b.clock.at += timedelta(days=1)
        self.change(b, faults=[])
        self.assertEqual(0, b.run("fetch", "--send"), b.said)
        cost = json.loads((b.folder / "cost.json").read_text(encoding="utf-8"))
        self.assertEqual(minutes, cost["computerMinutes"], "the next day adds nothing to the computer")
        self.assertLess(Decimal(cost["estimatedCostAtMost"]), Decimal("2.50"))

    # -- the third read of GPT-6.3 Astra

    def test_gone_needs_two_answers_and_no_tags_are_no_answer(self) -> None:
        # The deletion is still under way after 15 minutes, and one answer comes without tags. Later one single answer says that there is no group.
        b = self.bench(no_result=True, stays=True)
        shown, looked = [0], [0]

        def odd(words: list[str]) -> None:
            asked = any(c[:2] == ["group", "delete"] for c in b.calls)
            if asked and words[:2] == ["group", "show"]:
                shown[0] += 1
                if shown[0] == 1:
                    self.change(b, faults=[{"call": "group show", "answer": {"name": "x"}, "times": 1}])
            if asked and words[:2] == ["group", "exists"]:
                looked[0] += 1
                if looked[0] == 60:
                    self.change(b, faults=[{"call": "group exists", "answer": False, "times": 1}])

        hooks.append(odd)
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        hooks.clear()
        self.assertGreater(looked[0], 60)
        self.assertNotIn("GONE: Azure says", b.said)
        self.assertGreater(sum(c[:2] == ["group", "delete"] for c in b.calls), 2, "it goes on to ask")

    def test_the_mark_is_read_before_each_single_delete(self) -> None:
        other = {"cfdw": "burst-proof", "run": "another"}
        for after in ("pool delete", "budget delete"):
            b = self.bench(no_result=True)
            seen: list[list[str]] = []
            at: list[int] = []

            def swap(words: list[str]) -> None:
                """Right after one delete of the end, somebody else's group stands under the name."""
                if seen and after in " ".join(seen[-1]) and any("job show" in " ".join(c[:3]) for c in seen) and b.state["groups"] and "7. Everything of this run" in out.getvalue() and not at:
                    self.change(b, groups={n: other for n in b.state["groups"]})
                    at.append(len(seen))
                seen.append(words)

            out = io.StringIO()
            say = burst_run.Run.say
            with unittest.mock.patch.object(burst_run.Run, "say", lambda run, text, name="": (out.write(text), say(run, text, name))):
                hooks.append(swap)
                code = b.run("section", "--send", "--approve", "section:5")
                hooks.clear()
            self.assertEqual([other], list(b.state["groups"].values()), f"{after}: exit {code}")
            self.assertEqual([], [c[:3] for c in b.calls[at[0]:] if c[1:2] == ["delete"] or c[2:3] == ["delete"]], f"a delete after {after}")

    def test_a_lost_reply_is_not_repeated_at_once(self) -> None:
        b = self.bench(no_result=True, stays=True, faults=[{"call": "group delete", "text": "ConnectionError: lost", "after": True, "times": 1}])
        begun = b.clock.now()
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said[-600:])
        asked = sum(c[:2] == ["group", "delete"] for c in b.calls)
        self.assertLessEqual(asked, (b.clock.now() - begun) / timedelta(minutes=15) + 1, "one request in 15 minutes")

    def test_clean_that_is_not_confirmed_says_the_price_of_a_computer(self) -> None:
        for lost in (False, True):   # the folder of the run is still there, or somebody deleted it
            b = self.bench(faults=[{"call": "pool delete", "text": "(InternalServerError) no", "times": 99999}, {"call": "blob list", "text": "ConnectionError", "times": 9999}])
            self.break_in(b, KeyboardInterrupt(), at=8)
            self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), b.said)
            name = next(iter(b.state["groups"]))
            if lost:
                shutil.rmtree(b.folder)
            self.change(b, stays=True)
            b.said = ""
            self.assertEqual(5, b.run("clean", "--send", "--even-unfetched", name), b.said)
            self.assertIn("A COMPUTER MAY STILL BE ON", b.said)
            self.assertIn("$1.81 an hour, $43.44 a day", b.said)

    def test_the_words_of_apt_are_not_shown(self) -> None:
        b = self.bench()   # before the patch below, which must be the last word
        said = subprocess.CompletedProcess([], 1, "E: Failed to fetch http://proxy.planted.internal/x  Temporary failure resolving 'KITCHEN'", "")
        with unittest.mock.patch.object(bundle.subprocess, "run", lambda *a, **k: said), self.assertRaises(SystemExit) as e:
            bundle.from_ubuntu(["a=1"], b.root)
        self.assertIn("Failed to fetch, Temporary failure resolving", str(e.exception))
        self.assertNotRegex(str(e.exception), "planted|KITCHEN|http")

    # -- the fourth read of GPT-6.3 Astra

    def test_clean_asks_the_group_itself_for_its_result(self) -> None:
        pending = {"cfdw": "burst-proof", "run": "m1", "result": "pending"}
        for what, faults, tags in (("the list comes without tags", [{"call": "group list", "answer": [{"name": "cfdw-proof-0001"}], "times": 1}], pending),
                                   ("the group itself gives none at first", [{"call": "group show", "answer": {"name": "x"}, "times": 1}], pending),
                                   ("the tag of the result is missing", [], {k: v for k, v in pending.items() if k != "result"}),
                                   ("the tag has a word that nobody knows", [], pending | {"result": "?"}),
                                   ("no answer", [{"call": "group show", "text": "ConnectionError", "times": 1}], pending)):
            b = self.bench(groups={"cfdw-proof-0001": tags}, faults=faults)
            self.left(b, cfdw_proof_0001="m1")
            self.assertEqual(6, b.run("clean", "--send"), what + b.said)
            self.assertEqual([], [c for c in b.calls if c[1:2] == ["delete"] or c[2:3] == ["delete"]], what)
            self.assertEqual(6, b.run("section", "--send", answer=["DELETE", "5.70"]), what + b.said)
            self.assertEqual({"cfdw-proof-0001": tags}, b.state["groups"], what)

    # -- the fifth read of GPT-6.3 Astra

    def test_one_stale_answer_never_costs_a_result(self) -> None:
        pending = {"cfdw": "burst-proof", "run": "m1", "result": "pending"}
        stale = {"name": "cfdw-proof-0001", "tags": pending | {"result": "none"}}
        for what, faults, tags in (("the first look is stale", [{"call": "group show", "answer": stale, "times": 1}], pending),
                                   ("the list is stale", [{"call": "group list", "answer": [stale], "times": 1}], pending),
                                   ("list and first look are stale", [{"call": "group list", "answer": [stale], "times": 1}, {"call": "group show", "answer": stale, "times": 1}], pending),
                                   ("the list says that it waits, the group says none", [{"call": "group list", "answer": [stale | {"tags": pending}], "times": 1}], stale["tags"])):
            for start in (("clean", "--send"), ("section", "--send", "--delete-leftovers")):
                b = self.bench(groups={"cfdw-proof-0001": tags}, faults=faults)
                self.left(b, cfdw_proof_0001="m1")
                self.assertEqual(6, b.run(*start, answer="5.70"), what + b.said)
                self.assertEqual({"cfdw-proof-0001": tags}, b.state["groups"], what)
                self.assertEqual([], [c for c in b.calls if c[1:2] == ["delete"] or c[2:3] == ["delete"]], what)
        # The tag changes between two deletes of the same end: the budget may be gone, the group stays.
        b = self.bench(groups={"cfdw-proof-0001": stale["tags"]})   # type: ignore[dict-item]
        self.left(b, cfdw_proof_0001="m1")

        def arrives(words: list[str]) -> None:
            if words[:3] == ["consumption", "budget", "delete"]:
                self.change(b, groups={"cfdw-proof-0001": pending})

        hooks.append(arrives)
        self.assertEqual(6, b.run("clean", "--send"), b.said)
        hooks.clear()
        self.assertEqual({"cfdw-proof-0001": pending}, b.state["groups"])

    # -- the sixth read of GPT-6.3 Astra: a write is done when Azure says so, and not when the command ended well

    def test_nothing_is_sent_until_the_group_itself_says_pending(self) -> None:
        b = self.bench(faults=[{"call": "group update", "answer": {}, "times": 9}])   # it ends well and changes nothing
        self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertEqual(0, sum(c[:3] == ["batch", "job", "create"] for c in b.calls), "requests for a job")
        self.nothing_left(b, "a mark that was not made")
        # It takes a moment until the group says it: that is no reason to stop.
        b = self.bench()
        late = [0]

        def moment(words: list[str]) -> None:
            if words[:2] == ["group", "show"] and [c[:2] for c in b.calls[-1:]] == [["group", "update"]] and not late[0]:
                late[0] = 1
                name, tags = next(iter(b.state["groups"].items()))
                self.change(b, faults=[{"call": "group show", "answer": {"name": name, "tags": tags | {"result": "none"}}, "times": 2}])

        hooks.append(moment)
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)
        hooks.clear()
        self.assertEqual(1, late[0])
        self.nothing_left(b, "a mark that came late")

    def test_a_group_without_its_mark_gets_nothing(self) -> None:
        b = self.bench()

        def bare(words: list[str]) -> None:
            if words[:2] == ["group", "show"] and not any(c[0] == "deployment" for c in b.calls):
                self.change(b, groups={n: {"cfdw": "burst-proof"} for n in b.state["groups"]})

        hooks.append(bare)
        self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), b.said)
        hooks.clear()
        self.assertEqual([], [c[:3] for c in b.calls if c[0] == "deployment"], "things in a group that nothing would delete")

    def test_a_pool_without_its_end_gets_no_job(self) -> None:
        end = 'time("2099-01-01T00:00:00Z")'
        for what, state in (("no formula", {"formula": None}), ("another end", {"formula": f"over = time() > {end}; $TargetDedicatedNodes = over ? 0 : min(1, tasks); $TargetLowPriorityNodes = 0;"})):
            b = self.bench(**state)
            self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), what + b.said)
            self.assertEqual(0, sum(c[:3] == ["batch", "job", "create"] for c in b.calls), what)
            self.nothing_left(b, what)

    def test_a_job_with_a_longer_limit_is_ended_at_once(self) -> None:
        for limit in ("P10675199DT2H48M5.4775807S", "1:30:00"):
            b = self.bench(ends_after=99, no_result=True, constraints={"maxWallClockTime": limit})
            self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), b.said)
            self.assertIn("a longer limit", b.said)
            self.assertIn(["batch", "job", "stop"], [c[:3] for c in b.calls])
            self.nothing_left(b, limit)
        self.assertEqual([60, 225, 60, 225, 61, None, None], [burst_run.minutes_of(t) for t in ("PT1H", "PT3H45M", "1:00:00", "3:45:00", "PT1H1S", "", "soon")])
        # A limit that cannot be read stops the start as well, whether the answer lacks it or no answer comes.
        for what, state in (("no limit in the answer", {"constraints": {}}), ("no answer", {"faults": [{"call": "job show", "text": "ConnectionError", "times": 10}]})):
            b = self.bench(ends_after=99, no_result=True, **state)
            self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), what + b.said)
            self.assertIn("The limit that Azure keeps for the job could not be read.", b.said)
            self.assertLessEqual(sum(c[:3] == ["batch", "job", "show"] for c in b.calls), 10, what + ": the looks at the limit, and none after them")
            self.assertIn(["batch", "job", "stop"], [c[:3] for c in b.calls])
            self.nothing_left(b, what)

    # -- the seventh read of GPT-6.3 Astra

    def no_job(self, b: Bench, what: str, says: str) -> None:
        self.assertEqual(1, b.run("section", "--send", "--approve", "section:5"), what + b.said)
        self.assertIn(says, b.said, what)
        self.assertEqual([], [c for c in b.calls if c[:3] == ["batch", "job", "create"]], what)
        self.nothing_left(b, what)

    def test_a_pool_without_its_scaling_gets_no_job(self) -> None:
        for value in (False, None, "true"):
            self.no_job(self.bench(autoscale=value), f"scaling {value}", "The pool does not say")

    def test_one_question_about_the_pool_never_says_that_no_computer_is_on(self) -> None:
        # The delete was accepted and did nothing, and one of the two questions says from then on that the pool is not there.
        for call in ("pool show", "node list"):
            b = self.bench(pool_stays=True)
            (b.root / "refuse").write_text("", encoding="utf-8")   # the files are here twice, and the product does not take them

            def lies(words: list[str]) -> None:
                if words[:3] == ["batch", "pool", "delete"] and not b.state["faults"]:
                    self.change(b, faults=[{"call": call, "text": "(PoolNotFound) The specified pool does not exist.", "times": 99999}])

            hooks.append(lies)
            self.assertEqual(6, b.run("section", "--send", "--approve", "section:5"), call + b.said[-900:])
            hooks.clear()
            self.assertEqual(1, len(b.state["groups"]), call)
            self.assertIn("A COMPUTER MAY STILL BE ON", b.said, call)
            self.assertNotIn("No computer is on", b.said, call)

    def test_rights_that_azure_does_not_show_stop_the_start(self) -> None:
        group, store, batch = ("cfdw-proof-" + "ab" * 6, "cfdwstore" + "ab" * 6, "cfdwbatch" + "ab" * 6)
        good = burst_run.az_stand_in.setup_roles({"group": group, "storageAccount": store, "batchAccount": batch, "person": NIL})
        within = good[1]["scope"].partition("/providers/")[0]
        cases = {"one is missing": good[:-1], "one more for the node": [*good, good[1] | {"scope": good[1]["scope"].replace("containers/image", "containers/out")}], "the node writes what it must only read": [good[0], good[1] | {"roleDefinitionId": good[3]["roleDefinitionId"]}, *good[2:]],
                 "one on the whole group": [*good, good[1] | {"scope": within}], "one for another person": [*good[:-1], good[-1] | {"principalId": "another"}], "one for another identity": [good[0], good[1] | {"principalId": "another"}, *good[2:]], "none": []}
        with unittest.mock.patch.object(burst_run.secrets, "token_hex", lambda n: "ab" * n):
            for what, roles in cases.items():
                self.no_job(self.bench(roles=roles), what, "exactly the five rights")
            b = self.bench(roles=good)
            self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said)

    def test_a_storage_rule_that_azure_does_not_show_stops_the_start(self) -> None:
        good = burst_run.az_stand_in.answer(copy.deepcopy(burst_run.az_stand_in.EMPTY) | {"setup": {"group": "x"}}, ["storage", "account", "management-policy", "show", "--account-name", "x", "--resource-group", "x"])
        for what, bend in (("it is off", lambda r: r.update(enabled=False)), ("30 days", lambda r: r["definition"]["actions"]["baseBlob"]["delete"].update(daysAfterModificationGreaterThan=30)),
                           ("one day, and a result would go too soon", lambda r: r["definition"]["actions"]["baseBlob"]["delete"].update(daysAfterModificationGreaterThan=1)), ("the result is not in it", lambda r: r["definition"]["filters"].update(prefixMatch=["case/"]))):
            policy = copy.deepcopy(good)
            bend(policy["policy"]["rules"][0])
            self.no_job(self.bench(policy=policy), what, "the rule that deletes the files")

    def test_a_dry_run_leaves_the_marks_of_earlier_runs_alone(self) -> None:
        b = self.bench()
        self.left(b, cfdw_proof_0001="m1")
        before = (b.home / "burst-runs.json").read_bytes()
        self.assertEqual(0, b.run("section"), b.said)
        self.assertEqual(0, b.run("clean"), b.said)
        self.assertEqual(before, (b.home / "burst-runs.json").read_bytes())

    def test_marks_that_cannot_be_read_are_no_all_clear(self) -> None:
        b = self.bench()
        (b.home / "burst-runs.json").write_text("{", encoding="utf-8")
        for start in (("clean", "--send"), ("section", "--send", "--approve", "section:5")):
            self.assertEqual(5, b.run(*start), b.said)
            self.assertIn("A COMPUTER MAY STILL BE ON", b.said)
        self.nothing_made(b, "marks that cannot be read")

    # -- the eighth read of GPT-6.3 Astra

    def killed_after_the_job(self, **state: Any) -> Bench:
        """The process ends right after the request that started the job."""
        b = self.bench(**state)

        def end(words: list[str]) -> None:
            if words[:3] == ["batch", "job", "show"]:
                raise SystemExit(9)

        hooks.append(end)
        self.assertEqual(9, b.run("section", "--send", "--approve", "section:5"), b.said)
        hooks.clear()
        b.said = ""
        return b

    def group_stands(self, b: Bench, code: int, what: str) -> None:
        """Nothing was deleted, the group is named, and the computer is said."""
        name, = (n for n in b.state["groups"] if n.startswith(burst_run.PREFIX))
        self.assertEqual(5, code, what + b.said)
        self.assertEqual([], [c for c in b.calls if c[1:2] == ["delete"] or c[2:3] == ["delete"]], what)
        self.assertIn(name, b.said, what)
        self.assertIn("A COMPUTER MAY STILL BE ON", b.said, what)

    def test_another_subscription_never_says_that_a_group_is_gone(self) -> None:
        other = {"name": "other", "id": OTHER, "tenantId": NIL, "state": "Enabled"}
        for what, accounts in (("the name means another one now", [other | {"name": NAME}]), ("the same id in another tenant", [{"name": NAME, "id": NIL, "tenantId": OTHER, "state": "Enabled"}])):
            for kind in (("fetch", "--send"), ("clean", "--send"), ("section", "--send", "--delete-leftovers")):
                b = self.killed_after_the_job()
                self.change(b, accounts=accounts)
                first, b.folder = b.folder, b.folder if kind[0] == "fetch" else b.root / "another"
                self.group_stands(b, b.run(*kind, answer="5.70"), f"{what}, {kind[0]}")
                self.assertNotIn("GONE: Azure says", b.said)
                self.assertNotIn(OTHER, b.said + "".join(p.read_text(encoding="utf-8") for p in (*first.glob("*.json"), *b.home.glob("*.json"))))

    def test_a_record_that_was_written_again_for_another_place_is_not_believed(self) -> None:
        # The seal fits, so somebody or something wrote it with this very code: it still names places that are not those of its group, or lacks what comes with a job.
        for field, value in (("store", "cfdwstore" + "0" * 12), ("batch", "cfdwbatch" + "0" * 12), ("pool", "another"), ("endpoint", "https://somebody.westus2.batch.azure.com"), ("sentAt", None), ("runId", None), ("poolEnd", "soon"), ("subscription", "0" * 64)):
            for kind in ("fetch", "clean"):
                b = self.killed_after_the_job()
                path = b.folder / "run.json"
                path.write_text(json.dumps(burst_run.sealed(json.loads(path.read_text(encoding="utf-8")) | {field: value})), encoding="utf-8")
                self.group_stands(b, b.run(kind, "--send"), f"{field}, {kind}")

    def test_the_record_of_another_run_in_the_folder_is_not_believed(self) -> None:
        b, other = self.killed_after_the_job(), self.killed_after_the_job()
        shutil.copyfile(other.folder / "run.json", b.folder / "run.json")
        self.group_stands(b, b.run("clean", "--send"), "another run's record")

    def test_a_later_start_ends_a_computer_whose_end_it_cannot_read(self) -> None:
        no_end = {"formula": "$TargetDedicatedNodes = 1;"}
        for what, state in (("nine hours", {"constraints": {"maxWallClockTime": "PT9H"}}), ("no limit", {"constraints": {}}), ("no answer about the job", {"faults": [{"call": "job show", "text": "ConnectionError", "times": 99999}]}), ("a pool without an end", no_end)):
            for kind in ("fetch", "clean"):
                b = self.killed_after_the_job()
                self.change(b, ends_after=99, no_result=True, **state)
                begun, asked = b.clock.now(), []
                hooks.append(lambda words, asked=asked, b=b: asked.append(b.clock.now()) if words[:3] == ["batch", "pool", "delete"] else None)
                code = b.run(kind, "--send")
                hooks.clear()
                self.assertIn(code, (1, 6), what + b.said)
                self.assertFalse(b.state["pool"], what)
                self.assertLessEqual(asked[0] - begun, timedelta(minutes=12), f"{what}, {kind}: the computer is ended first")
        for kind in ("fetch", "clean"):   # and a computer that has its end is left to work
            b = self.killed_after_the_job()
            self.assertEqual(0 if kind == "fetch" else 6, b.run(kind, "--send"), b.said)
        self.assertIn("Azure ends the computer of this run by itself, at 2027-01-04T11:", b.said)
        self.assertTrue(b.state["pool"])

    def test_no_wait_is_longer_than_the_job_may_be(self) -> None:
        b = self.bench(faults=[{"call": "job show", "answer": {"id": "cfdw-1"}, "times": 99999, "skip": 1}])   # every answer lacks the state
        asked: list[datetime] = []
        hooks.append(lambda words: asked.append(b.clock.now()) if words[:3] == ["batch", "pool", "delete"] else None)
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        hooks.clear()
        self.assertIn("It is waited for until 2027-01-04T11:10:00Z at most.", b.said)
        self.assertLess(asked[0], datetime(2027, 1, 4, 11, 30, tzinfo=UTC))

    def test_an_id_of_another_shape_is_refused_in_words(self) -> None:
        for value in (7, None, "", "x", [NIL]):
            b = self.bench(accounts=[{"name": NAME, "id": value, "tenantId": NIL, "state": "Enabled"}])
            self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), b.said)
            self.nothing_made(b, str(value))

    # -- the ninth read of GPT-6.3 Astra

    def test_nothing_is_brought_before_the_computer_is_gone_and_that_has_an_end(self) -> None:
        b, heard = self.bench(pool_stays=True), []
        hooks.append(lambda words: heard.append((b.clock.now(), " ".join(words[:3]))))
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        hooks.clear()
        first = {name: next(at for at, n in heard if n.startswith(name)) for name in ("batch pool delete", "storage blob list", "group delete")}
        self.assertGreaterEqual(first["storage blob list"] - first["batch pool delete"], timedelta(minutes=burst_run.ENDING))
        self.assertLessEqual(first["group delete"] - first["batch pool delete"], timedelta(minutes=burst_run.ENDING + burst_run.LAST_TRY + 2))
        self.assertIn("AZURE DOES NOT END THE COMPUTER", b.said)
        self.result_is_here(b, "the last try brought it")
        self.nothing_left(b, "a pool that stays")

    def test_hours_without_a_network_give_no_result_up(self) -> None:
        b, begun = self.bench(), []

        def dead(words: list[str]) -> None:
            if words[:3] == ["batch", "pool", "delete"] and not begun:
                begun.append(b.clock.now())
                self.change(b, faults=[{"call": "", "text": "ConnectionError: no route", "times": 600}])

        hooks.append(dead)
        self.assertEqual(0, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        hooks.clear()
        self.assertGreater(b.clock.now() - begun[0], timedelta(hours=3))
        self.assertNotIn("AZURE DOES NOT END", b.said)
        self.result_is_here(b, "after hours without a network")

    def test_a_result_is_given_up_only_while_azure_shows_the_computer_as_on(self) -> None:
        # No file comes, and the pool outlives its delete. Then: it goes by itself before the last look; Azure shows no computer and does not say so; the network is gone for hours; it stays on.
        for what, change, code, kept in (("its own end came", {"pool": False}, 0, True), ("not said", {"faults": [{"call": "pool show", "text": "(InternalServerError) no", "times": 99999}, {"call": "node list", "text": "(InternalServerError) no", "times": 99999}, {"call": "blob list", "text": "ConnectionError", "times": 99999}]}, 6, True),
                                         ("hours without a network, and then it is gone", {"pool": False, "faults": [{"call": "", "text": "ConnectionError", "times": 600}]}, 0, True), ("it stays on", {}, 1, False)):
            b = self.bench(pool_stays=True, faults=[{"call": "blob list", "text": "ConnectionError", "times": 6}] if change.get("pool") is False else [{"call": "blob list", "text": "ConnectionError", "times": 99999}])
            looked: list[datetime] = []

            def tries(words: list[str], b: Bench = b, change: dict[str, Any] = change, looked: list[datetime] = looked) -> None:
                if words[:3] == ["storage", "blob", "list"]:
                    looked.append(b.clock.now())
                    if len(looked) == 3:   # in the last try
                        self.change(b, **change)

            hooks.append(tries)
            self.assertEqual(code, b.run("section", "--send", "--approve", "section:5"), what + b.said[-1200:])
            hooks.clear()
            self.assertEqual(kept, "THE RESULT IS LOST" not in b.said, what)
            if code == 0:
                self.result_is_here(b, what)
            if code == 6:
                self.assertEqual(1, len(b.state["groups"]), what)
                self.assertIn("A COMPUTER MAY STILL BE ON", b.said)

    def test_clean_ends_a_computer_whose_time_is_over(self) -> None:
        for stays in (False, True):
            b = self.killed_after_the_job()
            b.clock.at += timedelta(hours=3)
            state = b.state
            for _ in range(5):
                burst_run.az_stand_in.go_on(state)
            self.change(b, **state | {"pool_stays": stays})
            self.assertEqual(0 if stays else 6, b.run("clean", "--send"), b.said)
            self.assertFalse(b.state["pool"])
            self.assertIn("and the pool is still there", b.said)
            if stays:   # nothing but the deletion of its group ends it, and the result was brought before
                self.result_is_here(b, "clean")
                self.assertEqual(0, b.run("fetch", "--send"), b.said)   # the product takes the files that are here

    def test_fetch_believes_no_record_when_the_list_of_marks_is_damaged(self) -> None:
        for what in ("a field", "the file"):
            b = self.killed_after_the_job()
            path = b.home / "burst-runs.json"
            path.write_text(path.read_text(encoding="utf-8").replace('"cap": "5"', '"cap": "6"') if what == "a field" else "[", encoding="utf-8")
            self.group_stands(b, b.run("fetch", "--send"), what)

    # -- a Batch account that stays (docs/notes/azure-lasting-batch-account.md)

    def lasting(self, **state: Any) -> Bench:
        return self.bench(**copy.deepcopy(STAYS) | state)

    USE = ("section", "--send", "--approve", "section:5", "--account-group", ACCOUNT)

    def test_a_run_in_an_account_that_stays_takes_its_pool_and_job_away_and_nothing_else(self) -> None:
        b = self.lasting()
        self.assertEqual(0, b.run(*self.USE), b.said)
        self.assertEqual(({ACCOUNT: MARK_OF_IT}, False, None), (b.state["groups"], b.state["pool"], b.state["job"]), b.said)
        self.result_is_here(b, "an account that stays")
        calls = [" ".join(c) for c in b.calls]
        self.assertEqual([], [c for c in calls if "--name account" in c], "no account is made")
        pool = next(c for c in calls if "--name pool" in c)
        run = json.loads((b.folder / "run.json").read_text(encoding="utf-8"))
        self.assertIn(f"--resource-group {ACCOUNT} ", pool)
        self.assertIn(f"poolName={run['pool']}", pool)
        self.assertIn(f"runGroup={run['group']}", pool)
        order = [next(i for i, c in enumerate(calls) if c.startswith(w)) for w in ("batch pool delete", "batch job delete", "group delete")]
        self.assertEqual(sorted(order), order, "the pool, the job, the group")

    def test_what_is_not_as_expected_in_the_account_makes_nothing(self) -> None:
        for what, state, code in (("no mark", {"groups": {ACCOUNT: {"cfdw": "other"}}}, 2), ("no such group", {"groups": {}}, 2), ("too few cores", {"quota": 8}, 4), ("no pool allowed", {"pool_quota": 0}, 4), ("a pool of another run", {"others": ["cfdw-x"]}, 5)):
            b = self.lasting(**state)
            self.assertEqual(code, b.run(*self.USE), what + b.said)
            self.nothing_made(b, what)
        for name in ("cfdw-proof-0001", "cfdw-account-", "cfdw-account-A B", "other"):
            self.assertEqual(2, self.lasting().run(*self.USE[:-1], name), name)

    def test_a_second_run_that_came_in_the_same_seconds_makes_both_step_back(self) -> None:
        b = self.lasting()
        hooks.append(lambda words: self.change(b, others=["cfdw-somebody"]) if words[:2] == ["deployment", "group"] and "pool" in words else None)
        self.assertEqual(1, b.run(*self.USE), b.said)
        hooks.clear()
        self.assertEqual([], [c for c in b.calls if c[:3] == ["batch", "job", "create"]])
        self.assertEqual(({ACCOUNT: MARK_OF_IT}, False, ["cfdw-somebody"]), (b.state["groups"], b.state["pool"], b.state["others"]))

    def test_clean_finds_the_pool_when_the_group_or_the_folder_of_the_run_is_lost(self) -> None:
        for lost in ("the group", "the folder"):
            b = self.lasting()
            hooks.append(lambda words: (_ for _ in ()).throw(SystemExit(9)) if words[:3] == ["batch", "job", "show"] else None)
            self.assertEqual(9, b.run(*self.USE), b.said)
            hooks.clear()
            name = next(n for n in b.state["groups"] if n.startswith("cfdw-proof-"))
            if lost == "the group":
                self.change(b, groups={ACCOUNT: MARK_OF_IT}, setup={})   # somebody deleted it in the portal
            else:
                shutil.rmtree(b.folder)
            self.assertEqual(0, b.run("clean", "--send", "--even-unfetched", name), lost + b.said)
            self.assertEqual(({ACCOUNT: MARK_OF_IT}, False, None), (b.state["groups"], b.state["pool"], b.state["job"]), lost)

    def test_no_call_can_change_what_stays(self) -> None:
        run = burst_run.Run(burst_run.parse(["clean", "--subscription", NAME]), None, [], burst_run.World(clock=FastClock()))
        run.record = {"accountGroup": ACCOUNT, "pool": "cfdw-1", "jobId": "j1"}
        for words in (("group", "delete", "--name", ACCOUNT, "--yes"), ("group", "update", "--name", ACCOUNT, "--set", "tags.cfdw=x"), ("group", "create", "--name", ACCOUNT), ("batch", "account", "delete", "--name", "x"), ("batch", "pool", "delete", "--pool-id", "cfdw-2", "--yes"),
                      ("batch", "job", "delete", "--job-id", "j2", "--yes"), ("batch", "job", "stop", "--job-id", "j2"), ("deployment", "group", "create", "--resource-group", ACCOUNT, "--name", "account"), ("network", "private-endpoint", "delete", "--name", "x", "--resource-group", ACCOUNT)):
            with self.assertRaises(burst_run.AzError, msg=" ".join(words)) as e:
                run.az("planted", *words)
            self.assertEqual("NotAllowed", e.exception.code)
        for words in (("batch", "pool", "delete", "--pool-id", "cfdw-1", "--yes"), ("batch", "job", "stop", "--job-id", "j1"), ("group", "show", "--name", ACCOUNT), ("group", "delete", "--name", "cfdw-proof-1", "--yes"), ("deployment", "group", "create", "--resource-group", ACCOUNT, "--name", "pool")):
            self.assertFalse(run.touches_what_stays(words), words)

    # -- the first real start, 2027-01-01

    def test_a_command_line_that_the_cli_does_not_take_says_so_without_ids(self) -> None:
        secret = "11111111-2222-3333-4444-555555555555"
        b = self.bench(accounts=[{"name": NAME, "id": secret, "tenantId": NIL, "state": "Enabled"}],
                       faults=[{"call": "provider show", "text": f"unrecognized arguments: --subscription {secret} {ADDRESS}\n\nExamples from AI knowledge base:"}])
        self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertIn("The Azure CLI does not take a command of this tool: ERROR: unrecognized arguments: --subscription (subscription) (address)", b.said)
        self.assertNotIn(secret, b.said)
        self.nothing_made(b, "a usage error")
        # A connection that fails ends with 2 as well, and is no usage error.
        self.assertIsNone(burst_run.az_stand_in.USAGE.search("ERROR: HTTPSConnectionPool(host='x', port=443): Max retries exceeded with url: /x (Caused by ProxyError('Unable to connect to proxy'))"))

    def test_the_stand_in_refuses_a_subscription_where_the_cli_does(self) -> None:
        for more, refused in ((["--subscription", NIL], True), ([], False)):
            with self.assertRaises(burst_run.az_stand_in.UnknownOption) if refused else contextlib.nullcontext():
                burst_run.az_stand_in.answer(copy.deepcopy(burst_run.az_stand_in.EMPTY), ["ad", "signed-in-user", "show", *more, "--output", "json"])

    def test_a_person_of_another_tenant_is_not_given_rights(self) -> None:
        active = {"name": "other", "id": OTHER, "tenantId": OTHER, "state": "Enabled"}
        b = self.bench(accounts=[active, {"name": NAME, "id": NIL, "tenantId": NIL, "state": "Enabled"}])
        self.assertEqual(2, b.run("section", "--send", "--approve", "section:5"), b.said)
        self.assertIn("az account set", b.said)
        self.nothing_made(b, "the active sign-in is of another tenant")

    def test_here_counts_only_when_the_group_says_it(self) -> None:
        b = self.bench(stays=True)

        def deaf(words: list[str]) -> None:
            if words[:2] == ["group", "update"] and words[-1] != "tags.result=pending" and "tags.result=here" in words:
                self.change(b, faults=[{"call": "group update", "answer": {}, "times": 1}])

        hooks.append(deaf)
        self.assertEqual(5, b.run("section", "--send", "--approve", "section:5"), b.said[-900:])
        hooks.clear()
        self.result_is_here(b, "taken")
        self.assertIn("does not say yet that its result is here", b.said)
        self.change(b, stays=False)
        self.assertEqual(6, b.run("clean", "--send"), "until the group says it, it counts as pending")

    def test_price_is_one_or_none(self) -> None:
        good = {"currencyCode": "USD", "unitOfMeasure": "1 Hour", "type": "Consumption", "retailPrice": 1.81, "serviceName": "Virtual Machines", "armRegionName": "westus2", "armSkuName": "Standard_D32d_v5", "productName": "Virtual Machines Ddv5 Series", "skuName": "D32d v5", "meterName": "D32d v5"}
        items = [good, good | {"productName": "Virtual Machines Ddv5 Series Windows", "retailPrice": 3.2}, good | {"skuName": "D32d v5 Spot", "retailPrice": 0.3}, good | {"type": "DevTestConsumption", "retailPrice": 1.0}]
        names = {"serviceName": "Virtual Machines", "armRegionName": "westus2", "armSkuName": "Standard_D32d_v5", "unitOfMeasure": "1 Hour"}
        self.assertEqual((Decimal("1.81"), good), burst_run.price_in(items, names))
        for bad in ([], [good, good | {"retailPrice": 1.9}], [good | {"retailPrice": 0}], [good | {"retailPrice": float("nan")}], *([good | {k: "another"}] for k in ("currencyCode", "unitOfMeasure", "type", "serviceName", "armRegionName", "armSkuName", "skuName", "productName", "meterName"))):
            with self.assertRaises(burst_run.Stop):
                burst_run.price_in(bad, names)

    def test_no_shell_no_key_no_second_way_to_azure(self) -> None:
        text = "".join(p.read_text(encoding="utf-8") for p in AZURE.glob("*.py"))
        self.assertIsNone(re.search(r"shell\s*=\s*True|os\.system|keys list|generate-sas|--account-key|--sas-token|get-access-token|--debug", text))
        self.assertEqual(["https://prices.azure.com/api/retail/prices?"], re.findall(r'"(https?://[^"]+)"', (AZURE / "burst_run.py").read_text(encoding="utf-8")))
        self.assertIn('"AZURE_BATCH_AUTH_MODE": "aad"', text)


# -- one wrong answer, at every call ------------------------------------------------------------------------------------------------------------------------------

DOES = {"create", "update", "delete", "stop", "upload-batch", "download-batch", "download"}   # a command that is none of these asks
PROGRESS = ("polls", "fresh")   # what moves by itself; all the rest of the state moves by a command
HUNG = 20000                    # calls of one start; a good one makes about 50, and one that asks for a whole day 12000
OTHER = "11111111-2222-3333-4444-555555555555"   # a second subscription of the same sign-in
DELETION = timedelta(minutes=15)                 # of the minutes that are shown, those after the group was asked to go: the stand-in needs none
ENDED = timedelta(minutes=40)                    # a later start must truly have ended the computer in this time
TRIED = timedelta(minutes=20)                    # so long a pool must have outlived its delete before a result may go with its group
SOURCE = (AZURE / "burst_run.py").read_text(encoding="utf-8")
SITES = {(n.lineno, n.end_lineno) for n in ast.walk(ast.parse(SOURCE)) if isinstance(n, ast.Call) and isinstance(n.func, ast.Attribute) and n.func.attr in ("az", "deploy", "upload")}


class Refused:
    """An error of the CLI, as an answer that can be given back later."""

    def __init__(self, text: str) -> None:
        self.text = text


@functools.cache
def results() -> Path:
    """What the computer in Azure wrote, once for this process: an old answer is worked out after the folder of a run is gone."""
    folder = Path(tempfile.mkdtemp())
    atexit.register(shutil.rmtree, folder, True)
    (folder / "U.gz").write_bytes(b"planted field")
    (folder / "result.json").write_text(json.dumps({"runId": "planted-run", "files": [{"name": "U.gz", "bytes": 13, "sha256": hashlib.sha256(b"planted field").hexdigest()}]}), encoding="utf-8")
    return folder


class OneWrongAnswer:
    """The CLI in the memory of this process. It notes each call with the place in the source that made it, gives one call a wrong answer, and ends the process before or after any write."""

    def __init__(self, b: Bench, **state: Any) -> None:
        self.b = b
        self.state: dict[str, Any] = copy.deepcopy(burst_run.az_stand_in.EMPTY) | {"accounts": [{"name": NAME, "id": NIL, "tenantId": NIL, "state": "Enabled"}, {"name": "other", "id": OTHER, "tenantId": OTHER, "state": "Enabled"}]} | state
        self.past: list[dict[str, Any]] = []
        self.heard: list[tuple[list[str], dict[str, Any], int, frozenset[tuple[int, int]]]] = []   # the words, the state before them, how many states were past, the call sites
        self.wrong: tuple[int, str, Any, bool] | None = None           # at which call, its name, what is said, and whether the command takes place all the same
        self.stays = False                                             # whether the same question gets that answer from then on
        self.script: tuple[str, Any, bool] | None = None               # what goes wrong in this scenario anyway, at the first call with these words
        self.events: list[str] = []                                    # each write, in Azure and on the disk
        self.kill: tuple[int, bool] | None = None                      # the write at which the process ends, and whether the write took place
        self.sent: datetime | None = None
        self.folder = "run"                                            # of the start that sent the job
        self.begun = b.clock.now()                                     # of the present start
        self.pool_at: datetime | None = None                           # when the pool was made; no computer is on before
        self.shown: int | None = None                                  # the minutes that the first start said its computer can be on at most
        self.asked: datetime | None = None                             # since when the end of the pool is asked for
        self.tried: datetime | None = None                             # since when a delete of the pool was asked for, and the pool is there all the same
        self.later = False                                             # the present start is not the first
        self.overdue = False                                           # this start was truly shown a pool whose end has passed
        self.broken: list[str] = []

    def write(self, name: str, act: Any) -> Any:
        """One write: the process can end right before it or right after it."""
        at, self.events = len(self.events), [*self.events, name]
        if self.kill == (at, False):
            raise SystemExit(9)
        done = act()
        if self.kill == (at, True):
            raise SystemExit(9)
        return done

    def truth(self, words: list[str], state: dict[str, Any], env: dict[str, str] | None = None) -> Any:
        batch = (state.get("setup") or {}).get("batchAccount")
        if env is not None and batch and words[:2] in (["batch", "pool"], ["batch", "node"], ["batch", "job"], ["batch", "task"]) and env.get("AZURE_BATCH_ENDPOINT") != f"https://{batch}.westus2.batch.azure.com":
            state = copy.deepcopy(burst_run.az_stand_in.EMPTY)   # another account, and it truly has no pool and no job
        try:
            return burst_run.az_stand_in.answer(state, words, results())
        except burst_run.az_stand_in.Refused as e:
            return Refused(str(e))

    def on(self) -> bool:
        """A computer runs, or the pool is there that had a job and can hold one: past its end an empty pool stays empty."""
        empty = not burst_run.az_stand_in.computers(self.state) and self.b.clock.now() > datetime.fromisoformat(self.state.get("end") or "2099-01-01T00:00:00Z")
        return bool(self.state["pool"] and self.state["job"] and self.state["groups"]) and not empty

    def runs(self) -> list[str]:
        return [name for name in self.state["groups"] if name.startswith("cfdw-proof-")]

    def taken(self) -> bool:
        """THIS run's result is here a second time, and the product took that very file."""
        right, took = hashlib.sha256((results() / "U.gz").read_bytes()).hexdigest(), self.b.root / "accepted.txt"
        return self.copied() and took.exists() and right in took.read_text(encoding="utf-8").split()

    def copied(self) -> bool:
        return all(path.exists() and path.read_bytes() == (results() / "U.gz").read_bytes() for path in (self.b.root / f"{self.folder}-second-copy" / "U.gz", self.b.root / self.folder / "back" / "U.gz"))

    def run(self, words: list[str], **options: Any) -> subprocess.CompletedProcess[str]:
        if words[1].endswith("proof.py"):
            return in_process(words, **options)
        call = words[3:]
        if len(self.heard) > HUNG:
            raise SystemExit(99)
        at, frame, lines = len(self.heard), sys._getframe(), set()
        while frame is not None:
            if frame.f_code.co_filename == burst_run.__file__:
                lines.add(frame.f_lineno)
            frame = frame.f_back
        self.heard.append((call, copy.deepcopy(self.state), len(self.past), frozenset(site for site in SITES if any(site[0] <= line <= site[1] for line in lines))))
        if self.shown is None and (found := re.search(r"can be on for (\d+) minutes at most", self.b.out.getvalue() if self.b.out else "")):
            self.shown = int(found[1])
        self.look_at_the_clock()
        said, effect = None, True
        if self.wrong and (self.wrong[0] == at or self.stays and at > self.wrong[0] and call == self.heard[self.wrong[0]][0]):
            _, _, said, effect = self.wrong
        elif self.script and self.script[0] in " ".join(call):
            (_, said, effect), self.script = self.script, None
        answer = None
        if effect:
            act = functools.partial(self.act, call, options.get("env"))
            answer = self.write(" ".join(call[:3]), act) if DOES & set(call[:4]) else act()
            if said == "half":   # the files come, but for one
                for path in Path(call[call.index("--destination") + 1]).rglob("U.gz"):
                    path.unlink()
        if call[:3] == ["batch", "pool", "delete"]:
            self.tried = (self.tried or self.b.clock.now()) if self.on() else None
            self.asked = self.asked or self.b.clock.now()
        if call[:3] == ["batch", "pool", "show"] and said is None and self.on() and self.b.clock.now() > datetime.fromisoformat(self.state["end"]):
            self.overdue = True
        said = answer if said is None else said
        if "download-batch" in call and (slow := self.state.get("slow", 0) * 60):
            self.b.clock.sleep(min(slow, options["timeout"]))
            if slow > options["timeout"]:
                shutil.rmtree(call[call.index("--destination") + 1])
                raise subprocess.TimeoutExpired(words, options["timeout"])
        if said == "timeout":
            self.b.clock.sleep(options["timeout"])
            raise subprocess.TimeoutExpired(words, options["timeout"])
        if isinstance(said, Refused):
            return subprocess.CompletedProcess(words, 1, "", "ERROR: " + said.text)
        return subprocess.CompletedProcess(words, 0, said[1] if isinstance(said, tuple) else "" if said in (None, "half") else json.dumps(said), "")

    def look_at_the_clock(self) -> None:
        """A computer that can be on bills, whatever was asked for. So its state counts, and the time."""
        if self.state.get("pool_stays") and self.stays and self.wrong and self.wrong[1].startswith("group delete"):
            return   # neither the pool nor the group can be deleted: no command ends that, and it must end with 5
        if self.state.get("pool_stays") and self.state.get("lasting"):
            return   # the account may not be deleted, so nothing here ends that computer: it must end with 5 or 6, and say so
        if self.on() and self.pool_at and self.shown and self.b.clock.now() > max(self.pool_at + timedelta(minutes=self.shown) - DELETION, self.begun + ENDED if self.later else self.pool_at):
            self.broken.append("(b) a computer can be on for longer than the highest cost that was shown")

    def act(self, call: list[str], env: dict[str, str] | None) -> Any:
        before = copy.deepcopy(self.state)
        if call[:2] == ["group", "delete"] and call[call.index("--name") + 1] in self.runs()[:1] and not self.taken() and (self.state.get("result") or (self.state["pool"] and self.state["job"] == "active")) \
                and not (self.on() and self.tried and self.b.clock.now() - self.tried >= TRIED) \
                and not (self.copied() and self.asked and self.b.clock.now() - self.asked >= TRIED):   # the exceptions: nothing else ends a computer that is on; or one answer says so, and the result is here twice
            self.broken.append("(a) a result that is nowhere else, or a run that still goes on, is deleted")
        if call[:3] == ["batch", "job", "create"]:
            if not (self.state.get("setup") and self.state["pool"] and self.state["groups"][self.runs()[0]].get("result") == "pending"):
                self.broken.append("a job goes into a setup that is not whole")
            if self.sent is None:
                self.sent, self.folder = self.b.clock.now(), self.b.folder.name
        answer = self.truth(call, self.state, env)
        if self.state["pool"] and not before["pool"]:
            self.pool_at = self.b.clock.now()
        if {k: v for k, v in before.items() if k not in PROGRESS} != {k: v for k, v in self.state.items() if k not in PROGRESS}:
            self.past.append(before)
        return answer

    def faults(self, at: int) -> list[tuple[int, str, Any, bool]]:
        """Each wrong answer that this call can get, made from what the call was truly answered and from every state that was past by then."""
        call, state, past, _ = self.heard[at]
        name = " ".join(call[:next(i for i, w in enumerate(call) if w.startswith("--"))])
        garbage, blank = ("raw", "<html>not json"), ("raw", "")
        if DOES & set(name.split()):
            return [(at, f"{name}: {what}", said, effect) for what, said, effect in (
                ("says yes and does nothing", blank, False), ("no answer, not done", "timeout", False), ("no answer, done", "timeout", True), ("unreadable, not done", garbage, False), ("unreadable, done", garbage, True),
                *([("one file is missing", "half", True)] if "download-batch" in name else []))]
        true = self.truth(call, copy.deepcopy(state))
        said: list[tuple[str, Any]] = [("blank", blank), ("unreadable", garbage), ("no answer", "timeout")]
        if isinstance(true, bool):
            said.append(("the other word", not true))
        if isinstance(true, (list, dict)):
            said.append(("empty", type(true)()))
            for path in places(true):
                said.append((f"without {'.'.join(map(str, path))}", bent(true, path)))
                said += [(f"{'.'.join(map(str, path))} is {json.dumps(other)}", bent(true, path, other)) for other in others(inside(true, path))]
        seen = [repr(true) if not isinstance(true, Refused) else true.text]
        for n, old in enumerate(self.past[:past]):
            stale = self.truth(call, copy.deepcopy(old))
            key = repr(stale) if not isinstance(stale, Refused) else stale.text
            if key not in seen:
                seen.append(key)
                said.append((f"stale, as before change {n + 1}", stale))
        return [(at, f"{name}: {what}", value, True) for what, value in said]


def places(value: Any, way: tuple[Any, ...] = ()) -> list[tuple[Any, ...]]:
    """Where a field or an entry stands in an answer, at any depth."""
    steps = value.items() if isinstance(value, dict) else enumerate(value) if isinstance(value, list) else ()
    return [p for k, v in steps for p in ((*way, k), *places(v, (*way, k)))]


def inside(value: Any, way: tuple[Any, ...]) -> Any:
    return functools.reduce(lambda v, step: v[step], way, value)


def bent(value: Any, way: tuple[Any, ...], other: Any = None) -> Any:
    """The same with another value at one place, or with nothing there."""
    value = copy.deepcopy(value)
    at = inside(value, way[:-1])
    if other is None:
        del at[way[-1]]
    else:
        at[way[-1]] = other
    return value


def others(value: Any) -> list[Any]:
    """What could stand there in place of it: a word of the same kind, or another kind of thing."""
    words = {"pending": ["none", "here"], "none": ["pending", "here"], "here": ["none", "pending"], "active": ["completed"], "completed": ["active"], NIL: [OTHER, 7]}
    if isinstance(value, bool):
        return [not value]
    if isinstance(value, (int, float)):
        return [value + 7, "x"]
    if isinstance(value, str):
        return words.get(value) or (["PT9H"] if value.startswith("PT") else [value.replace(NIL, OTHER) if NIL in value else value + "x"])
    return []


SECTION = ("section", "--send", "--approve", "section:5")
NEXT = {"section": SECTION, "fetch": ("fetch", "--send"), "clean": ("clean", "--send"), "a new start": SECTION, "a new start that deletes": ("section", "--send", "--delete-leftovers")}
AFTER = tuple(NEXT)[1:]
# What goes wrong in a first start anyway: the state of Azure, the product, the first call that is answered wrongly, and how the start ends.
WORLDS: dict[str, tuple[dict[str, Any], str, tuple[str, Any, bool] | None, int]] = {
    "nothing": ({}, "", None, 0), "the product refuses": ({}, "refuse", None, 6), "the person stops it": ({}, "stop", None, 1), "too few cores": ({"quota": 8}, "", None, 4),
    "the answer to the job is lost": ({}, "", ("batch job create", "timeout", True), 0), "the job is not made at first": ({}, "", ("batch job create", "timeout", False), 0),
    "a slow line": ({"slow": 50}, "", None, 0), "the pool outlives its delete": ({"pool_stays": True}, "", None, 0), "the pool outlives its delete on a slow line": ({"pool_stays": True, "slow": 50}, "", None, 1),
    "the wing": ({"ends_after": 9}, "", None, 0), "the wing, without an end": ({"ends_after": 9999}, "", None, 1), "the wing, without an end, and the pool outlives its delete": ({"ends_after": 9999, "pool_stays": True}, "", None, 1),
    "the wing, on a slow line, and the pool outlives its delete": ({"pool_stays": True, "slow": 50}, "", None, 1),
    "the account stays": (STAYS, "", None, 0), "the account stays, the answer to the job is lost": (STAYS, "", ("batch job create", "timeout", True), 0), "the account stays, and the pool outlives its delete": (STAYS | {"pool_stays": True}, "", None, 5),
    "the account stays, and holds the pool of somebody else": (STAYS | {"others": ["cfdw-of-somebody"]}, "", None, 5), "the account stays, and its group is not read by its name": (STAYS, "", ("group show", Refused("(InternalServerError) It did not work."), True), 0), "the account stays, and has too few cores": (STAYS | {"quota": 8}, "", None, 4), "the account stays, and may have no pool": (STAYS | {"pool_quota": 0}, "", None, 4), "a new account may have no pool": ({"pool_quota": 0}, "", None, 4)}
HIGHEST = {"section": "5.70", "wing": "9.92"}   # what is shown before a start, at $1.81 an hour
LATER = timedelta(hours=8)   # the end of the pool has passed by then
Kill = tuple[int, bool]


def play(world: str, kills: tuple[tuple[str, Kill], ...], kind: str, wrong: tuple[int, str, Any, bool] | None = None, stays: bool = False, harm: Any = None, later: bool = False) -> tuple[OneWrongAnswer, int]:
    """First the starts that were killed, each at its write; then harm to what stands on the disk; then one start, with one wrong answer."""
    state, product, script, _ = WORLDS[world]
    b = Bench()
    cli, count, slept, looks = OneWrongAnswer(b, **copy.deepcopy(state)), [0], b.clock.sleep, [0]
    cli.script, cli.start = script, copy.deepcopy(cli.state)   # type: ignore[attr-defined]
    (b.root / "older-second-copy").mkdir()   # the result of another run, which the product took long ago
    (b.root / "older-second-copy" / "U.gz").write_bytes(b"field of another run")
    (b.root / "accepted.txt").write_text(hashlib.sha256(b"field of another run").hexdigest() + "\n", encoding="utf-8")
    if product == "refuse":
        (b.root / "refuse").write_text("", encoding="utf-8")

    def token(n: int) -> str:   # the same names in each run, so that an old answer fits
        count[0] += 1
        return f"{count[0]:0{2 * n}x}"

    def sleep(seconds: float) -> None:
        looks[0] += seconds == burst_run.POLL_S
        if product == "stop" and seconds == burst_run.POLL_S and looks[0] == 2:
            raise KeyboardInterrupt
        slept(seconds)

    b.clock.sleep = sleep   # type: ignore[method-assign]
    on_disk = burst_run.write

    def start(what: str) -> int:
        cli.later = bool(cli.later or b.out)
        b.folder = b.root / ("another" if what.startswith("a new start") else "run")
        b.said, cli.heard, cli.events, cli.begun, cli.tried, cli.asked, cli.overdue = "", [], [], b.clock.now(), None, None, False
        if world.startswith("the wing") and what == "section":
            return b.run("wing", "--send", "--approve", "wing:10", cap="10")
        return b.run(*NEXT[what], *(["--account-group", ACCOUNT] if "account stays" in world and what not in ("fetch", "clean") else []), answer=HIGHEST["section"])

    with (unittest.mock.patch.object(burst_run.subprocess, "run", cli.run), unittest.mock.patch.object(burst_run.secrets, "token_hex", token),
          unittest.mock.patch.object(burst_run, "write", lambda path, value: cli.write(f"disk {path.name}", lambda: on_disk(path, value)))):
        try:
            for what, cli.kill in kills:
                assert start(what) == 9, b.said
            cli.kill, cli.wrong, cli.stays, cli.broken = None, wrong, stays, []
            if later:   # the job ended by itself meanwhile, and the pool did not let its computer go
                b.clock.at += LATER
                for _ in range(5 if cli.state["job"] else 0):
                    burst_run.az_stand_in.go_on(cli.state)
            if harm is not None:
                harm(b)
            cli.before = {"groups": list(cli.state["groups"]), "pool": cli.state["pool"]}   # type: ignore[attr-defined]
            code = start(kind)
            cli.look_at_the_clock() if code not in (5, 6) else None   # type: ignore[func-returns-value]
            cli.disk = {name: path.read_text(encoding="utf-8") if path.exists() else "" for name, path in on_the_disk(b).items()}   # type: ignore[attr-defined]
            return cli, code
        finally:
            b.temp.cleanup()


def on_the_disk(b: Bench) -> dict[str, Path]:
    return {"run.json": b.root / "run" / "run.json", "burst-runs.json": b.home / "burst-runs.json"}


def breaks(cli: OneWrongAnswer, code: int) -> list[str]:
    """What is not as it must be at the end: each group that is left is named, and a computer that can be on is said."""
    said, left, stays = cli.b.said, cli.runs(), cli.state.get("others") is not None or ACCOUNT in cli.start["groups"]   # type: ignore[attr-defined]
    return list(dict.fromkeys(cli.broken)) + [text for wrong, text in (
        (code == 99, "hung"), (code not in (0, 1, 2, 4, 5, 6), f"exit {code}"), (cli.on() and code not in (5, 6), f"(b) exit {code} with a computer that can be on"),
        (cli.on() and "A COMPUTER MAY STILL BE ON" not in said, "(b) no sentence about it"), (cli.on() and cli.overdue and not (cli.state.get("pool_stays") and cli.stays and code in (5, 6)), "(b) it was shown a pool whose end has passed, and left it"), (cli.on() and "No computer is on" in said, "(b) it says that none is on"),
        (bool(left) and code not in (5, 6), f"exit {code}, and a group is left"), (any(name not in said for name in left), "a group that is left is not named"),
        (stays and (cli.state["groups"].get(ACCOUNT), cli.state.get("others")) != (MARK_OF_IT, cli.start.get("others")), "the account that stays, or what somebody else has in it, was changed"),   # type: ignore[attr-defined]
        (stays and code not in (5, 6) and bool(cli.state["pool"] or cli.state["job"]), f"exit {code}, and the pool or the job of the run is left in the account"),
        (stays and bool(cli.state["pool"] or cli.state["job"]) and ACCOUNT not in said and not left, "the account is not named, and only it holds something")) if wrong]


def title(world: str, kills: tuple[tuple[str, Kill], ...], names: dict[Any, str], kind: str) -> str:
    return " / ".join([world, *(f"{what} killed {'after' if after else 'before'} {names.get((what, at), at)}" for what, (at, after) in kills), kind])


def row(job: tuple[str, tuple[tuple[str, Kill], ...], str, str, str]) -> tuple[int, list[str], set[Any], dict[str, int]]:
    """All cells of one start: the true one, and `answers` with each wrong answer, or `record` with each harm to what this computer wrote down."""
    world, kills, kind, name, how = job
    later = how == "answers, later"
    cells, red, sites = 1, [], set()
    try:
        whole, code = play(world, kills, kind, later=later)
    except Exception as e:   # a fault that the command let out
        return 1, [f"{name} | every answer true | {type(e).__name__}"], set(), {}
    red += [f"{name} | every answer true | {text}" for text in breaks(whole, code)]
    if kind == "section" and code != WORLDS[world][3]:
        red.append(f"{name} | every answer true | exit {code}")

    damage: set[str] = set()

    def cell(what: str, *given: Any) -> OneWrongAnswer | None:
        nonlocal cells
        cells += 1
        try:
            cli, end = play(world, kills, kind, *given, later=later)
        except Exception as e:
            red.append(f"{name} | {what} | {type(e).__name__} comes out of the command")
            return None
        red.extend(f"{name} | {what} | {text}" for text in breaks(cli, end))
        if what in damage and {"groups": [n for n in cli.before["groups"] if n in cli.state["groups"]], "pool": cli.state["pool"]} != cli.before:   # type: ignore[attr-defined]
            red.append(f"{name} | {what} | something was deleted on a damaged record")
        return cli

    if how.startswith("answers"):
        asked = [json.dumps(call) for call, *_ in whole.heard]
        new = next((i for i, (call, *_) in enumerate(whole.heard) if call[:2] == ["group", "create"]), len(whole.heard))
        for at, (call, _, _, where) in enumerate(whole.heard):
            if kind != "section" and at > new:
                break   # from here on it is the first start again
            sites |= where
            if asked[:at].count(asked[at]) > 1 and asked[at] in asked[at + 1:]:
                continue   # a question that is asked again and again: its first two times and its last
            for wrong in whole.faults(at):
                cli = cell(f"call {at + 1} {wrong[1]}", wrong)
                if cli is not None and call in [again for again, *_ in cli.heard[at + 1:]]:   # else an answer that stays is the same cell
                    cell(f"call {at + 1} {wrong[1]}, and it stays so", wrong, True)
    if how == "record":
        before: dict[str, str] = {}
        play(world, kills, kind, None, False, lambda b: before.update({n: p.read_text(encoding="utf-8") for n, p in on_the_disk(b).items() if p.exists()}))
        for file, text in before.items():
            def put(other: str | None, file: str = file) -> Any:
                return lambda b: on_the_disk(b)[file].unlink() if other is None else on_the_disk(b)[file].write_text(other, encoding="utf-8")

            for what, other in (("is gone", None), ("is empty", ""), ("is cut off", text[:len(text) // 2]), ("is a list", "[]"), ("is an empty object", "{}")):
                if what not in ("is gone", "is an empty object") or other and file == "run.json":   # a file or a mark that is lost is no damage: then the tags in Azure decide
                    damage.add(f"{file} {what}")
                cell(f"{file} {what}", None, False, put(other))
            facts = json.loads(text)
            ways = places(facts)
            for n, way in enumerate(ways):
                here = ".".join(way)
                damage |= {f"{file} {here} is changed", *([f"{file} without {here}"] if len(way) > 1 or file == "run.json" else [])}
                cell(f"{file} without {here}", None, False, put(json.dumps(bent(facts, way))))
                for other in others(inside(facts, way)):
                    cell(f"{file} {here} is changed", None, False, put(json.dumps(bent(facts, way, other))))
                mate = ways[n - 1]
                if len(mate) == len(way) and mate != way and inside(facts, mate) != inside(facts, way):
                    damage.add(f"{file} {here} and {mate[-1]} are swapped")
                    cell(f"{file} {here} and {mate[-1]} are swapped", None, False, put(json.dumps(bent(bent(facts, way, inside(facts, mate)), mate, inside(facts, way)))))
    return cells, red, sites, {"cells": cells}


def states(world: str = "nothing") -> dict[str, tuple[Kill, str]]:
    """Each different thing that a first start leaves behind when it is killed right before or right after any of its writes."""
    whole, _ = play(world, (), "section")
    seen: dict[str, tuple[Kill, str]] = {}
    for at, name in enumerate(whole.events):
        for after in (False, True):
            left: dict[str, Any] = {}
            cli, _ = play(world, (("section", (at, after)),), "clean", None, False, lambda b: left.update({n: p.read_text(encoding="utf-8").replace(json.dumps(str(b.root))[1:-1], "") if p.exists() else "" for n, p in on_the_disk(b).items()}))
            left = {n: re.sub(r'"seal": "[0-9a-f]+"', "", t) for n, t in left.items()}   # a seal over that path is another one each time
            state = json.dumps([cli.heard[0][1] if cli.heard else {}, left], sort_keys=True)
            seen.setdefault(state, ((at, after), f"{'after' if after else 'before'} write {at + 1} {name}"))
    return seen


class OneWrongAnswerAtEveryCall(unittest.TestCase):
    """
    One start of the command, or one that was killed right before or right after any of its writes, and the next one. Each call to Azure gets each wrong answer, one at a time; once for that call alone, and
    once for the same question from then on. And what this computer wrote down is harmed, one field at a time. Whatever it was:
    (a) no result is deleted unless this very one is here a second time and the product took it; (b) a computer that is on, or can be on, is never passed over and never waited for without an end: exit 5 or
    6, and a sentence. What counts is the state of the stand-in and its clock, and not what the command asked for. Each group that is left is named. The rows are the calls and the writes that were heard; a call in the source that no row reaches is red.
    """

    def test_no_single_wrong_answer_loses_a_result_or_hides_a_computer(self) -> None:
        jobs = [(world, (), "section", f"{world} / section", "answers") for world in WORLDS]
        left = list(states().values())
        for kill, name in left:
            for kind in AFTER:
                jobs.append(("nothing", (("section", kill),), kind, f"killed {name} / {kind}", "answers"))
                jobs.append(("nothing", (("section", kill),), kind, f"killed {name} / {kind}, the record harmed", "record"))
                if kind in ("fetch", "clean") and "job" in name or "pool delete" in name:
                    jobs.append(("nothing", (("section", kill),), kind, f"killed {name}, eight hours later / {kind}", "answers, later"))
        kill, name = [v for v in states("the wing").values() if "batch job create" in v[1]][-1]
        for kind in ("fetch", "clean"):
            jobs += [("the wing", (("section", kill),), kind, f"the wing, killed {name}{', eight hours later' if 'later' in how else ''} / {kind}", how) for how in ("answers", "answers, later")]
        for kill, name in states("the account stays").values():
            for kind in AFTER:
                jobs.append(("the account stays", (("section", kill),), kind, f"the account stays, killed {name} / {kind}", "answers" if kind in ("fetch", "clean") else ""))
            if "job" in name:
                jobs += [("the account stays", (("section", kill),), kind, f"the account stays, killed {name}, eight hours later / {kind}", "answers, later") for kind in ("fetch", "clean")]
        # A start that mends an earlier one can be killed as well, at each of its own writes.
        whole, _ = play("nothing", (), "section")
        running = (whole.events.index("batch job create"), True)
        for kind in ("fetch", "clean"):
            again, _ = play("nothing", (("section", running),), kind)
            for at, event in enumerate(again.events):
                for after in (False, True):
                    jobs += [("nothing", (("section", running), (kind, (at, after))), last, f"killed after the job / {kind} killed {'after' if after else 'before'} write {at + 1} {event} / {last}", "") for last in AFTER]
        # CFDW_AZ_PART=2/4 takes the second of four parts, for a laptop that others use too (tests/azure_table_parts.sh puts them together). A part alone proves nothing about the calls that it does not reach.
        part, of = (int(n) for n in os.environ.get("CFDW_AZ_PART", "1/1").split("/"))
        jobs = jobs[part - 1::of]
        with concurrent.futures.ProcessPoolExecutor(min(5, os.cpu_count() or 1)) as pool:
            rows = list(pool.map(row, jobs, chunksize=1))
        cells, red, reached = sum(r[0] for r in rows), [text for r in rows for text in r[1]], set().union(*(r[2] for r in rows))
        lines = SOURCE.splitlines()
        red += [f"the source | line {first} | no cell reaches this call: {lines[first - 1].strip()[:90]}" for first, last in sorted(SITES - reached) if of == 1]
        if show := os.environ.get("CFDW_AZ_TABLE"):
            Path(show).write_text("\n".join([f"{cells} cells, {len(red)} breaks, {len(SITES)} call sites, {len(reached)} reached, {len(left)} states left by a kill at {2 * len(whole.events)} points", *red, *(f"reached {first}" for first, _ in sorted(reached) if of > 1)]) + "\n", encoding="utf-8", newline="\n")
        self.assertEqual([], red[:40], f"{len(red)} breaks in {cells} cells")
        self.assertGreater(cells * of, 5000, "the table lost its rows")


# -- the bundle ---------------------------------------------------------------------------------------------------------------------------------------------------


FAKE = r"""#!/bin/sh
# The tools of dpkg on a small database of files: one for each package, with `status|version`.
tool="$(basename "$0")"; echo "$tool $*" >> "$S/calls"
case "$tool $1" in
  "dpkg --install") shift 3; for f in "$@"; do n="${f%%_*}"; v="$(cat "$S/deb/$n")"
      [ -e "$S/db/$n" ] && case "$(cat "$S/db/$n")" in "install ok installed|"*) continue ;; esac
      if [ -e "$S/strict-fails" ]; then echo "install ok unpacked|$v" > "$S/db/$n"; else echo "install ok installed|$v" > "$S/db/$n"; fi; done
      [ ! -e "$S/strict-fails" ] ;;
  "dpkg --configure") shift 2; for n in "$@"; do [ -e "$S/broken-$n" ] || sed -i 's/unpacked/installed/' "$S/db/$n"; done ;;
  "dpkg --compare-versions") [ "$2" != "$4" ] && [ "$(printf '%s\n%s\n' "$2" "$4" | sort -V | tail -n 1)" = "$2" ] ;;
  "dpkg-deb --field") n="${2%%_*}"; if [ "$3" = Package ]; then echo "$n"; else cat "$S/deb/$n"; fi ;;
  "dpkg-query --show") [ -e "$S/db/$3" ] || exit 1; tr '|' ' ' < "$S/db/$3" | tr -d '\n' ;;
  setpriv*) cat "$S/ldd" ;;
esac
"""


class Install(unittest.TestCase):
    """The script that root runs on the computer in Azure, with stand-ins for the tools of dpkg."""

    def install(self, *, have: dict[str, str] | None = None, broken: str = "", strict: bool = True, ldd: str = "libc.so.6 => /lib/libc.so.6") -> tuple[int, str, str, str]:
        shell = shutil.which("bash")
        assert shell is not None
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = Path(temp.name)
        for name in ("bin", "db", "deb", "bundle"):
            (root / name).mkdir()
        for tool in ("dpkg", "dpkg-deb", "dpkg-query", "setpriv"):
            (root / "bin" / tool).write_text(FAKE, encoding="utf-8", newline="\n")
            (root / "bin" / tool).chmod(0o755)
        packages = {"liba": "1.0-1ubuntu2", "openfoam2512": "2512.0-2", "openfoam2512-common": "2512.0-2"}
        for name, version in packages.items():
            (root / "deb" / name).write_text(version, encoding="utf-8", newline="\n")
            (root / "bundle" / f"{name}_{version}_amd64.deb").write_text("planted", encoding="utf-8")
        bundle.seal(root / "bundle")
        for name, row in ({"somebody-elses": "install ok unpacked|9"} | (have or {})).items():
            (root / "db" / name).write_text(row + "\n", encoding="utf-8", newline="\n")
        (root / "ldd").write_text(ldd + "\n", encoding="utf-8", newline="\n")
        if not strict:
            (root / "strict-fails").write_text("", encoding="utf-8")
        if broken:
            (root / f"broken-{broken}").write_text("", encoding="utf-8")
        line = f'S="$(cygpath -u "$1" 2>/dev/null || echo "$1")"; export S; PATH="$S/bin:$PATH"; sh "$2" "$S/bundle" "$S/others"'
        done = subprocess.run([shell, "-c", line, "-", str(root), (AZURE / "install.sh").as_posix()], capture_output=True, text=True, encoding="utf-8", timeout=120, check=False)
        read = lambda name: (root / name).read_text(encoding="utf-8") if (root / name).exists() else ""
        self.assertEqual("install ok unpacked|9\n", read("db/somebody-elses"), "a package of somebody else that waits on the computer")
        return done.returncode, read("others"), read("calls"), done.stdout + done.stderr

    def test_a_strict_install_needs_nothing_more(self) -> None:
        code, others, calls, said = self.install()
        self.assertEqual((0, ""), (code, others), said)
        self.assertNotIn("--configure", calls)

    def test_after_a_failed_one_only_the_bundle_is_configured_by_name(self) -> None:
        code, others, calls, said = self.install(strict=False)
        self.assertEqual((0, ""), (code, others), said)
        self.assertIn("dpkg --configure --force-depends liba openfoam2512-common openfoam2512\n", calls)
        self.assertNotIn("--pending", calls)

    def test_a_set_that_is_not_whole_ends_with_its_own_code(self) -> None:
        for what, how in (("a package that stays unpacked", {"strict": False, "broken": "liba"}), ("the solver stays unpacked", {"strict": False, "broken": "openfoam2512"}),
                          ("another version of the solver", {"have": {"openfoam2512": "install ok installed|2512.0-3"}}), ("an older library", {"have": {"liba": "install ok installed|1.0-1ubuntu1"}}),
                          ("a library that nobody has", {"ldd": "libmpi.so.40 => not found"}), ("a program that is not there", {"ldd": ""})):
            code, _, _, said = self.install(**how)   # type: ignore[arg-type]
            self.assertEqual(74, code, what + said)

    def test_a_newer_library_is_named_in_the_result(self) -> None:
        code, others, _, said = self.install(have={"liba": "install ok installed|1.0-1ubuntu10"})
        self.assertEqual((0, "liba 1.0-1ubuntu2 1.0-1ubuntu10\n"), (code, others), said)


class Bundle(unittest.TestCase):
    def test_versions_compare_as_dpkg_does(self) -> None:
        rising = ["1.0~rc1-1", "1.0-1", "1.0-1ubuntu1", "1.0-1ubuntu1.2", "1.0-1ubuntu1.10", "1.0+dfsg-1", "1.2-1", "1.10-1", "1:0.9-1"]
        for a, b in zip(rising, rising[1:]):
            self.assertEqual((-1, 1, 0), (bundle.compare(a, b), bundle.compare(b, a), bundle.compare(a, a)), f"{a} before {b}")

    def test_a_need_without_an_answer_is_never_locked(self) -> None:
        def package(name: str, needs: str = "", provides: list[tuple[str, str]] | None = None, version: str = "1") -> Any:
            return bundle.Package(name, version, "https://planted.invalid/" + name, 1, "0" * 64, bundle.needs(needs), provides or [])
        lists = [package("wanted", "libc6 (>= 2), a | b, virtual (>= 3)"), package("b"), package("real", provides=[("virtual", "3")])]
        self.assertEqual(["b", "real", "wanted"], [p.name for p in bundle.close(["wanted"], lists, {"libc6": "2.39"})])
        for what, base, some in (("an older library in the image", {"libc6": "1"}, lists), ("a package that nobody has", {"libc6": "2"}, lists[:1]), ("an older virtual package", {"libc6": "2"}, [*lists[:2], package("real", provides=[("virtual", "2")])])):
            with self.assertRaises(SystemExit, msg=what):
                bundle.close(["wanted"], some, base)

    def test_the_lock_names_the_product_s_openfoam_and_only_its_publishers(self) -> None:
        rows = json.loads(bundle.LOCK.read_text(encoding="utf-8"))["packages"]
        openfoam = next(r for r in rows if r["name"] == "openfoam2512")
        self.assertIn(openfoam["sha256"], (ROOT / "src" / "CfdWorkbench.Core" / "SolverSetup" / "RouteCatalogue.cs").read_text(encoding="utf-8"))
        self.assertTrue(all(r["url"].startswith((bundle.UBUNTU, bundle.OPENFOAM)) and re.fullmatch("[0-9a-f]{64}", r["sha256"]) for r in rows))

    def test_a_changed_package_is_refused_and_a_good_bundle_passes_the_command(self) -> None:
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            (root / "program").mkdir()
            (root / "program" / "cfdw-node").write_text("planted", encoding="utf-8")
            row = {"name": "p", "version": "1", "url": "https://planted.invalid/p_1.deb", "bytes": 7, "sha256": hashlib.sha256(b"planted").hexdigest()}
            (root / "lock.json").write_text(json.dumps({"packages": [row]}), encoding="utf-8")
            with unittest.mock.patch.object(bundle, "LOCK", root / "lock.json"), contextlib.redirect_stdout(io.StringIO()):
                with unittest.mock.patch.object(bundle, "fetch", lambda url: b"changed"), self.assertRaises(SystemExit):
                    bundle.make(root / "bad", root / "program")
                with unittest.mock.patch.object(bundle, "fetch", lambda url: b"planted"):
                    bundle.make(root / "good", root / "program")
                digest = burst_run.check_bundle(root / "good")
            self.assertEqual(hashlib.sha256((root / "good" / "manifest.sha256").read_bytes()).hexdigest(), digest)
            for what in ("another file", "a changed one"):
                (root / "good" / ("extra" if what == "another file" else "p_1.deb")).write_text("x", encoding="utf-8")
                with self.assertRaises(burst_run.Stop, msg=what):
                    burst_run.check_bundle(root / "good")
                (root / "good" / "extra").unlink(missing_ok=True)


if __name__ == "__main__":
    unittest.main()
