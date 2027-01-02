"""The engine of the one-machine way (tools/azure/machine_run.py) and its fault table. No test starts the Azure CLI or opens a connection: a stand-in plays Azure and the machine, by the clock of the test."""
from __future__ import annotations

import ast
import concurrent.futures
import contextlib
import copy
import functools
import hashlib
import io
import json
import os
import re
import subprocess
import sys
import tempfile
import types
import unittest
import unittest.mock
import urllib.parse
from datetime import UTC, datetime, timedelta
from decimal import Decimal
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[1]
AZURE = ROOT / "tools" / "azure"
sys.path[:0] = [str(AZURE), str(ROOT / "tests")]
import test_azure_burst as t  # noqa: E402

burst_run = t.burst_run
sys.modules["burst_run"] = burst_run   # one copy of its classes for both ways
import machine_run  # noqa: E402
import machine_stand_in as azure  # noqa: E402
import observed  # noqa: E402

NIL, NAME = t.NIL, t.NAME
PROOF = t.PROOF.replace('''    (f / "send" / "job.json").write_text(json.dumps({"id": "cfdw-1", ''', '''    (f / "send" / "case" / "cfdw-1" / "request.json").write_text("{}"); (f / "send" / "case" / "cfdw-1" / "U").write_text("planted")
    (f / "send" / "job.json").write_text(json.dumps({"id": "cfdw-1", "jobManagerTask": {"outputFiles": [{"filePattern": "out/" + n} for n in ("result.json", "U.gz")]}, ''').replace('4.34 if a[2] == "section" else 9.32', "1.89").replace('"runId": "planted-run", "runKey": "a" * 64', '"runId": "planted-run", "runKey": ("b" if a[3] == "-" and NEWER or MOVED else "a") * 64').replace('a = sys.argv[1:]\n', """a = sys.argv[1:]
NEWER, MOVED = (pathlib.Path(__file__).with_name(n).exists() for n in ("newer", "moved"))   # a run ended after the check; the run that was checked has another case now
""", 1)
ASK = {"CFDW_AZURE_SUBSCRIPTION": NAME, "CFDW_ALERT_ADDRESS": t.ADDRESS}
PARTS = {"disk": "17.92", "address": "0.005", "endpoint": "0.01", "through": "0.01", "out": "0.087", "stored": "0.0184"}
SITES = {(n.lineno, n.end_lineno) for n in ast.walk(ast.parse((AZURE / "machine_run.py").read_text(encoding="utf-8"))) if isinstance(n, ast.Call) and isinstance(n.func, ast.Attribute) and n.func.attr in ("az", "deploy", "upload")}
MOVES = {"at", "first_made", "last_guest", "now", "vms", "on_for", "again", "billed", "words", "log", "last_on", "app", "coming", "again_at", "woke", "result", "deployments", "speaks"}   # what moves by itself
DOES = t.DOES | {"deallocate", "cancel", "download"}
UNNAMED = ("account list", "ad signed-in-user show")       # the two questions that can name no subscription
AWAY = timedelta(hours=8)
subprocess_run = subprocess.run   # the true one: a play puts another in its place
HUNG = 30000


class Cli(t.OneWrongAnswer):
    """Azure for one play: it notes each call, gives one of them a wrong answer, ends the process at a write, and adds up what was billed."""

    def __init__(self, b: t.Bench, **state: Any) -> None:
        super().__init__(b)
        self.state |= {"way": "machine", "now": burst_run.stamp(b.clock.now()), "accounts": [{"name": NAME, "id": NIL, "tenantId": NIL, "state": "Enabled", "isDefault": True, "user": {"name": "Person@example.invalid", "type": "user"}}, {"name": "other", "id": t.OTHER, "tenantId": t.OTHER, "state": "Enabled", "isDefault": False}]} | copy.deepcopy(state)
        self.billing: int | None = None
        self.early = False
        self.looked: tuple[Any, dict[str, Any]] | None = None
        self.key = ""           # of the case that the product made ready

    def tick(self) -> None:
        self.state["now"] = burst_run.stamp(self.b.clock.now())
        azure.go_on(self.state)

    def truth(self, words: list[str], state: dict[str, Any], env: dict[str, str] | None = None) -> Any:
        try:
            return burst_run.az_stand_in.answer(state, words, t.results())
        except burst_run.az_stand_in.Refused as e:
            return t.Refused(str(e))

    def on(self) -> bool:
        return bool(self.state.get("coming")) or any(vm["state"] not in ("deallocated", "gone") for vm in self.state.get("vms", {}).values())

    def watch(self, path: Path) -> Any:
        """The Coordinator's watch: a look each 5 minutes."""
        self.tick()
        if self.looked is None or self.b.clock.now() - self.looked[0] >= timedelta(minutes=5):   # so what it says can be five minutes old
            self.looked = self.b.clock.now(), copy.deepcopy(self.state)
        how, (now, state) = self.state.get("watch", ""), self.looked
        if how == "never sees it running":
            return {"utc": burst_run.stamp(now), "machines": [{"group": state["setup"]["group"], "name": n, "state": vm["state"]} for n, vm in state.get("vms", {}).items() if vm["state"] == "deallocated"], "blind": False}
        if how == "silent" or how == "goes silent" and self.state.get("made"):
            now -= timedelta(minutes=11)
        rows = [{"group": state["setup"]["group"], "name": n, "state": vm["state"]} for n, vm in state.get("vms", {}).items()] if how != "names nothing" else []
        return {"utc": burst_run.stamp(now), "machines": rows, "blind": how == "blind"}

    def run(self, words: list[str], **options: Any) -> subprocess.CompletedProcess[str]:
        if words[1].endswith("proof.py"):
            done = t.in_process(words, **options)
            if words[2] == "prepare":
                self.key = json.loads(done.stdout)["runKey"]
            return done
        call = words[3:]
        if len(self.heard) > HUNG:
            raise SystemExit(99)
        name = " ".join(call[:next(i for i, w in enumerate(call) if w.startswith("--"))])
        if (name not in UNNAMED) != ("--subscription" in call) or call[:2] == ["account", "set"] or "--subscription" in call and call[call.index("--subscription") + 1] != NIL and name != "account show":
            self.broken.append(f"(s) `{name}` does not name our subscription")
        if any(NAME in w or t.ADDRESS in w or w.startswith("person=") for w in call) or {NAME, t.ADDRESS} & set(options["env"].values()):
            self.broken.append(f"(p) `{name}` gets the name of the subscription, the mail address or the person on its command line or in its environment")
        if name == "account list" and [c for c, *_ in self.heard if c[:2] == ["account", "list"]]:
            self.broken.append("(s) the subscriptions are listed twice")
        if any(re.match("delete|remove|purge|rest$", w) for w in name.split()) or "--mode" in call:   # a deployment in the mode `Complete` deletes too
            self.broken.append(f"(d) `{name}` deletes")   # Ruling 459: on no path
        at, frame, lines = len(self.heard), sys._getframe(), set()
        while frame is not None:
            if frame.f_code.co_filename == machine_run.__file__:
                lines.add(frame.f_lineno)
            frame = frame.f_back
        self.tick()
        self.heard.append((call, copy.deepcopy(self.state), len(self.past), frozenset(site for site in SITES if any(site[0] <= line <= site[1] for line in lines))))
        said, effect = None, True
        if self.wrong and (self.wrong[0] == at or self.stays and at > self.wrong[0] and call == self.heard[self.wrong[0]][0]):
            _, _, said, effect = self.wrong
        elif self.script and self.script[0] in " ".join(call):
            (_, said, effect), self.script = self.script, None
        answer = None
        if self.state.get("slow_calls") and (vm := self.state.get("vms", {}).get("cfdw-vm-1")) and azure.epoch(self.state["now"]) >= vm["asked"] + 1800:
            self.b.clock.sleep(self.state["slow_calls"])   # each answer needs so many seconds from minute 30 on
            self.tick()
        if self.state.get("stall") and call[:3] == ["storage", "blob", "upload-batch"] and call[call.index("--destination") + 1] == self.state["stall"]:
            said, effect = "timeout", False
        if effect:
            act = functools.partial(self.act, call, None)
            answer = self.write(" ".join(call[:3]), act) if DOES & set(call[:4]) else act()
            if said == "half":
                for path in Path(call[call.index("--destination") + 1]).rglob("U.gz"):
                    path.unlink()
        said = answer if said is None else said
        if said is None or isinstance(said, dict) and call[:3] == ["deployment", "group", "create"] and call[call.index("--name") + 1] in machine_run.VMS and (needs := 60 * self.state.get("made_minutes", 0)):
            if said is not None:   # the CLI waits until the creation is over
                self.b.clock.sleep(min(needs, options["timeout"]))
                said = "late" if needs > options["timeout"] else said
        if said == "late":
            raise subprocess.TimeoutExpired(words, options["timeout"])
        if said == "timeout":
            self.b.clock.sleep(options["timeout"])
            raise subprocess.TimeoutExpired(words, options["timeout"])
        if isinstance(said, t.Refused):
            return subprocess.CompletedProcess(words, 1, "", "ERROR: " + said.text)
        return subprocess.CompletedProcess(words, 0, said[1] if isinstance(said, tuple) else "" if said in (None, "half") else json.dumps(said), "")

    def swapped(self, name: str) -> bool:
        vm, after = self.state.get("vms", {}).get(name), self.state.get("swapped_after")
        return vm is not None and after is not None and azure.epoch(self.state["now"]) >= vm["asked"] + 60 * after

    def sent_case(self) -> bool:
        return self.state.get("case_at") is not None

    def act(self, call: list[str], env: dict[str, str] | None) -> Any:
        before = copy.deepcopy(self.state)
        if call[:2] == ["vm", "deallocate"] and (vm := self.state.get("vms", {}).get(call[call.index("--name") + 1])) and "solves" in vm and not vm.get("over") and vm["state"] == "running" and not self.state.get("program_dead"):
            self.early = True
        if call[:2] == ["vm", "deallocate"] and self.swapped(call[call.index("--name") + 1]):
            self.broken.append("(f) a machine is touched that the question by its name does not show as ours")
        up = "upload-batch" in call and call[call.index("--destination") + 1] == "case"
        if up and self.key != "a" * 64:
            self.broken.append("a case goes up that is not the one that was checked")
        if up and self.state.get("watch") in ("silent", "blind", "names nothing", "goes silent", "never sees it running"):
            self.broken.append("a case goes up, and the watch has not named the machine")
        if up and not self.sent_case():
            self.folder = self.b.folder.name
        answer = self.truth(call, self.state)
        if {k: v for k, v in before.items() if k not in MOVES} != {k: v for k, v in self.state.items() if k not in MOVES} or call[:3] == ["deployment", "group", "create"]:
            self.past.append(before)
        return answer

    def alone(self, hours: float = 48) -> None:
        """Nobody comes any more: what the two other ends still do, and what is billed."""
        self.b.clock.at += timedelta(hours=hours)
        self.tick()

    def billed(self) -> float:
        return sum(self.state.get("billed", {}).values())


# What is not as it should be in a first start: the state of Azure, the product or the person, the first call that is answered wrongly; and how a section and a trial end.
# Nothing is deleted, so a machine that does not go off ends with 7 or 5; a case without a result at home with 6, since no list proves that there is none; and a machine of somebody in the group changes no exit: the evidence does not show it as ours, and the wipe refuses.
WORLDS: dict[str, tuple[dict[str, Any], str, tuple[str, Any, bool] | None, int, int]] = {
    "nothing": ({}, "", None, 0, 0),
    "the clock is dead": ({"clock_dead": True}, "", None, 0, 1), "the stop of Azure is dead": ({"app_dead": True}, "", None, 0, 1), "both are dead": ({"clock_dead": True, "app_dead": True}, "", None, 0, 1),
    "it powers off in place of deallocating": ({"powers_off": True}, "", None, 0, 1), "it powers off, and the stop of Azure is dead": ({"powers_off": True, "app_dead": True}, "", None, 0, 1), "the program never runs": ({"program_dead": True}, "", None, 6, 1),
    "a deallocation is never done": ({"never_off": True}, "", None, 7, 5),
    "a deallocation needs 9 minutes": ({"off_minutes": 9}, "", None, 0, 0), "a deallocation needs 25 minutes": ({"off_minutes": 25}, "", None, 0, 1),
    "it comes on again": ({"wakes_after": 0.5}, "", None, 0, 1), "it comes on again late": ({"wakes_after": 4}, "", None, 0, 1),
    "there is no room": ({"no_room": True}, "", None, 4, 4), "it is made, and there is no room for it": ({"half_made": True}, "", None, 4, 4), "too few cores": ({"cores": 8}, "", None, 4, 4), "the size is not offered": ({"not_offered": ["Standard_F16as_v7"]}, "", None, 4, 4),
    "the reply to the creation is lost": ({}, "", ("machine.json", "timeout", True), 0, 0), "the creation never came to Azure": ({}, "", ("machine.json", "timeout", False), 1, 1),
    "the creation goes on for 4 minutes": ({"made_minutes": 4}, "", None, 0, 0), "the creation goes on, and its reply is lost": ({"made_minutes": 14}, "", ("machine.json", "timeout", True), 1, 1), "the creation never ends": ({"made_minutes": 9999}, "", None, 1, 1),
    "no result": ({"no_result": True}, "", None, 6, 0), "the solve needs longer than its time": ({"solve_minutes": 999}, "", None, 0, 0), "the product refuses": ({}, "refuse", None, 6, 0), "the product refuses, and the machine never goes": ({"never_off": True}, "refuse", None, 5, 5),
    "the product refuses, and it is powered off alone": ({"powers_off": True, "app_dead": True, "never_off": True}, "refuse", None, 5, 5),
    "no list names the result": ({"unlisted": True}, "", None, 6, 0),
    "the person stops it": ({}, "stop", None, 6, 1),
    "the laptop sleeps past the end": ({}, "sleeps", None, 0, 1), "the watch is silent": ({"watch": "silent"}, "", None, 2, 2), "the watch is blind": ({"watch": "blind"}, "", None, 2, 2), "the watch names nothing": ({"watch": "names nothing"}, "", None, 1, 1),
    "the watch goes silent": ({"watch": "goes silent"}, "", None, 1, 1),
    "the log comes 15 minutes late": ({"log_minutes": 15}, "", None, 0, 0), "the log comes 90 minutes late": ({"log_minutes": 90}, "", None, 0, 1), "the log is empty": ({"log_empty": True}, "", None, 0, 1), "the log names a person by the sign-in alone": ({"no_claims": True}, "", None, 0, 0), "it does, and somebody started it": ({"no_claims": True, "second_hand": "start/action"}, "", None, 0, 1), "the log says failed": ({"log_failed": True}, "", None, 0, 1),
    "somebody started it": ({"second_hand": "start/action"}, "", None, 0, 1), "somebody deallocated it too": ({"second_hand": "deallocate/action"}, "", None, 0, 1), "somebody changed it": ({"second_hand": "write"}, "", None, 0, 0),
    "a machine of somebody is moved in": ({"moved_in": True}, "", None, 0, 0), "a machine of somebody is moved in, and both are dead": ({"moved_in": True, "clock_dead": True, "app_dead": True}, "", None, 0, 1),
    "a machine of somebody is moved in, and the inventory leaves it out": ({"moved_in": True, "left_out": True}, "", None, 0, 0), "another machine has its name, and the inventory leaves it out": ({"swapped_after": 0, "left_out": True}, "", None, 5, 5),
    "Azure says deallocating when a machine that is off is asked again": ({"says_again": True}, "", None, 0, 0), "it says so, and the machine had come on": ({"says_again": True, "wakes_after": 1.5}, "", None, 0, 1),
    "it comes on again while the laptop sleeps": ({"wakes_after": 67, "off_minutes": 2}, "sleeps when off", None, 0, 1),
    "it is never deallocated, and each call needs 100 seconds": ({"never_off": True, "slow_calls": 100}, "", None, 7, 5),
    "the watch never sees it running": ({"watch": "never sees it running"}, "", None, 1, 1), "Azure shows no id of the machine": ({"no_id": True}, "", None, 5, 5), "the prices are twice as high": ({"prices": 2}, "", None, 2, 2), "the prices are a tenth higher": ({"prices": 1.1}, "", None, 0, 0),
    "a closed rule for IPv6 alone stands before an open way in": ({"deny6": True}, "", None, 1, 1), "the price is that of a smaller size": ({"price_says": {"skuName": "F1as v7", "meterName": "F1as v7", "retailPrice": 0.02}}, "", None, 2, 2),
    "the price names no product and no meter": ({"price_says": {"productName": "", "meterName": ""}}, "", None, 2, 2),
    "another machine has its name": ({"swapped_after": 0}, "", None, 5, 5), "another machine has its name later": ({"swapped_after": 13}, "", None, 0, 5), "another machine has its name later, and both are dead": ({"swapped_after": 13, "clock_dead": True, "app_dead": True}, "", None, 0, 5),
    "it comes on again before its deletion": ({"wakes_after": 1.5, "log_minutes": 20}, "", None, 0, 1), "it comes on again after the watch, the log is empty, and the stop of Azure is dead": ({"wakes_after": 35, "log_empty": True, "app_dead": True, "off_minutes": 8}, "", None, 0, 1),
    "the case does not go up": ({"stall": "case"}, "", None, 1, 0), "the case does not go up, and both are dead": ({"stall": "case", "clock_dead": True, "app_dead": True}, "", None, 1, 1), "the solver does not go up": ({"stall": "image"}, "", None, 1, 0),
    "a newer run here ended after the check": ({}, "newer", None, 0, 0), "the run here has another case after the check": ({}, "moved", None, 1, 0), "the wall has a hole": ({"wall_open": True}, "", None, 1, 1),
    "the internet is open": ({"refusals": {"internet": False}}, "", None, 0, 1), "the case can be written": ({"refusals": {"write case": False}}, "", None, 0, 1), "the machine got no token for its tests": ({"refusals": {"write image": None, "write case": None}}, "", None, 0, 1),
    "another subscription is the chosen one": ({"accounts": [{"name": "other", "id": t.OTHER, "tenantId": t.OTHER, "state": "Enabled", "isDefault": True}, {"name": NAME, "id": NIL, "tenantId": NIL, "state": "Enabled", "isDefault": False}]}, "", None, 2, 2),
    "it is not said which one is chosen": ({"accounts": [{"name": NAME, "id": NIL, "tenantId": NIL, "state": "Enabled"}]}, "", None, 2, 2)}
BOTH = ("both are dead", "it powers off, and the stop of Azure is dead")   # with this command killed as well all three ends fail, and only the watch is left
SECTION, TRIAL = ("section", "--send", "--approve", "section:5"), ("trial", "--send", "--approve", "trial:5")
NEXT = {"section": SECTION, "trial": TRIAL, "fetch": ("fetch", "--send"), "clean": ("clean", "--send"), "a new start": SECTION, "a new trial": TRIAL}
AFTER = ("fetch", "clean", "a new start")
REAL_PRICES = json.loads((ROOT / "tests" / "fixtures" / "azure-prices-2027-01-02.json").read_text(encoding="utf-8"))
PRICE = {"Standard_F16as_v7": "1.093", "Standard_F2as_v7": "0.137", "Standard_D32ads_v6": "1.824", "Standard_D2ads_v6": "0.114"}
Kill = tuple[int, bool]


def note(home: Path, slow: int = 10, **other: Any) -> None:
    """The note of a trial that passed."""
    (home / "trial.json").write_text(json.dumps(burst_run.sealed({"family": "standardFasv7Family", "size": "Standard_F2as_v7", "region": "westus3", "texts": machine_run.texts(), "slow": slow, "at": "2027-01-04T08:00:00Z"} | other)), encoding="utf-8")


def price_answer(url: str, **bent: Any) -> io.BytesIO:
    """What the public list really answered to this very question on 2027-01-02 (every price that a trial, a section or a wing asks for, with the filters of the tool); `bent` changes each of its lines."""
    asked = dict(re.findall(r"(\w+) eq '([^']*)'", urllib.parse.unquote_plus(url)))
    assert asked.pop("priceType") == "Consumption"
    found, = (a for a in REAL_PRICES.values() if all(r.get(k) == v for r in a["Items"] for k, v in asked.items()))
    return io.BytesIO(json.dumps(found | {"Items": [r | bent for r in found["Items"]]}).encode())


def play(world: str, kills: tuple[tuple[str, Kill], ...], kind: str, wrong: Any = None, stays: bool = False, harm: Any = None, away: timedelta = timedelta(0), more: tuple[str, ...] = (), before: Any = None, then: Any = None) -> tuple[Cli, int]:
    """First the starts that were killed, each at its write; then harm to the disk, and some hours; then one start, with one wrong answer; then what `then` does, and nobody comes any more."""
    state, product, script, *_ = WORLDS[world]
    b = t.Bench()
    cli, count, slept, looks = Cli(b, **state), [0, 0], b.clock.sleep, [0]
    cli.script = script
    (b.root / "accepted.txt").write_text("", encoding="utf-8")
    note(b.home)
    if before:
        before(b)
    if product in ("refuse", "newer", "moved"):
        (b.root / product).write_text("", encoding="utf-8")

    def token(n: int) -> str:
        count[0] += 1
        return f"{count[0]:0{2 * n}x}"

    def sleep(seconds: float) -> None:
        running = any("solves" in vm or vm["values"] and vm["values"]["kind"] == "trial" for vm in cli.state.get("vms", {}).values())
        looks[0] += running
        if looks[0] == 3 and running and product == "stop":
            raise KeyboardInterrupt
        if product == "sleeps when off" and not count[1] and any(vm["state"] == "deallocated" for vm in cli.state.get("vms", {}).values()) and "Seen as running" in b.out.getvalue() + ("Seen as running" if kind != "trial" else ""):
            count[1] = 1
            slept(76 * 60)
        slept(6 * 3600 if looks[0] == 3 and running and product == "sleeps" else seconds)

    b.clock.sleep = sleep   # type: ignore[method-assign]
    on_disk, add, versions = burst_run.write, getattr(burst_run, "append", None), []

    def kept(path: Path, value: Any) -> None:
        on_disk(path, value)
        if path.name == "run.json":
            versions.append(path.read_text(encoding="utf-8"))

    def start(what: str) -> int:
        again = b.out is not None
        b.folder = b.root / ("another" if what.startswith("a new") else "run")
        b.said, cli.heard, cli.events, cli.early = "", [], [], False
        kind, *rest = NEXT[what]
        words = [kind, "--way", "machine", *rest, *(more if not again else ())]
        if kind == "fetch":
            words += ["--folder", str(b.folder)]
        elif kind != "clean":
            words += ["--folder", str(b.folder), "--cap", "5", "--spent", "15", "--watch", str(b.root / "watch-life.json"), *([] if kind == "trial" else ["--project", "planted.cfdw", "--bundle", str(b.bundle)])]
        b.out = out = io.StringIO()
        outside = unittest.mock.patch.object(burst_run, "in_repository", lambda path: False)
        up, says = cli.state.get("prices", 1), cli.state.get("price_says")
        world = burst_run.World(price=lambda region, size: Decimal(str(up)) * Decimal(PRICE[size]), parts=lambda region, asked: {k: Decimal(str(up)) * Decimal(PARTS[k]) for k in asked}, watch=cli.watch, azure_time=b.clock.now, awake=lambda on: True, ask=lambda text: "2.77", clock=b.clock, home=b.home)
        if says:   # the real reader of the prices, on a list that is wrong about the machine alone
            world.price = world.prices.price

            def asked(url: str, **_: Any) -> Any:
                return price_answer(url, **(says if "armSkuName" in url else {}))
            outside = unittest.mock.patch.multiple(burst_run, in_repository=lambda path: False, urllib=types.SimpleNamespace(parse=urllib.parse, error=burst_run.urllib.error, request=types.SimpleNamespace(urlopen=asked)))
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out), outside, unittest.mock.patch.dict(os.environ, ASK), unittest.mock.patch.object(t.bundle, "LOCK", b.packages):
            try:
                code = burst_run.main(words, command=[sys.executable, str(AZURE / "az_stand_in.py"), str(b.cli)], proof=[sys.executable, str(b.root / "proof.py")], world=world)
            except SystemExit as e:
                code = int(e.code or 0)
        b.said = out.getvalue()
        if cli.billing is None and (found := re.search(r"Billed for (\d+) minutes at most", b.said)):
            cli.billing = int(found[1])
        return code

    cli.sleeps = product.startswith("sleeps")   # type: ignore[attr-defined]
    cli.trial = (kills[0][0] if kills else kind) == "trial"   # type: ignore[attr-defined]
    with (unittest.mock.patch.object(burst_run.subprocess, "run", cli.run), unittest.mock.patch.object(burst_run.secrets, "token_hex", token), unittest.mock.patch.object(t, "PROOF", PROOF),
          unittest.mock.patch.object(burst_run, "write", lambda path, value: cli.write(f"disk {path.name}", lambda: kept(path, value))), unittest.mock.patch.object(burst_run, "append", lambda path, value: cli.write(f"disk {path.name}", lambda: add(path, value)), create=True)):
        try:
            for what, cli.kill in kills:
                assert start(what) == 9, b.said
            cli.kill, cli.wrong, cli.stays, cli.broken = None, wrong, stays, []
            b.clock.at += away
            cli.older = list(versions)   # type: ignore[attr-defined]
            if harm is not None:
                harm(b)
            cli.tick()
            cli.before = {"groups": sorted(cli.state["groups"]), "vms": sorted(cli.state["vms"])}   # type: ignore[attr-defined]
            cli.was = cli.billed()   # type: ignore[attr-defined]
            code = start(kind) if kind else 9
            cli.tick()
            there = cli.b.root / "run" / "evidence.json"
            cli.evidence = json.loads(there.read_text(encoding="utf-8")) if there.exists() else None   # type: ignore[attr-defined]
            cli.at_end = {"on": cli.on(), "groups": cli.runs(), "billed": cli.billed(), "on_for": dict(cli.state.get("on_for", {})), "taken": cli.taken(), "copied": cli.sent_case() and cli.copied()}   # type: ignore[attr-defined]
            cli.disk = {n: p.read_text(encoding="utf-8") if p.exists() else "" for n, p in on_the_disk(b).items()}   # type: ignore[attr-defined]
            cli.woke_before = bool(cli.state.get("again"))   # type: ignore[attr-defined]
            cli.trial_note = (b.home / "trial.json").exists()   # type: ignore[attr-defined]
            cli.then = then(cli) if then else None   # type: ignore[attr-defined]
            cli.alone()
            return cli, code
        finally:
            b.temp.cleanup()


def on_the_disk(b: t.Bench) -> dict[str, Path]:
    return {"run.json": b.root / "run" / "run.json", "burst-runs.json": b.home / "burst-runs.json", "burst-facts.jsonl": b.home / "burst-facts.jsonl"}


def over(cli: Cli, world: str) -> float:
    """
    The one rule on money, in minutes: what goes over the figure of the card, 0 when nothing does. It counts all that was billed, and of each machine the time from its request until it was last on.
    It is the truth of the stand-in, which the command never sees: no start may end better than that. With every machine off at the end of the command, what comes on later is not its own:
    the group stands, and the stop of Azure and the watch end that one.
    """
    end = {"billed": cli.billed(), "on_for": cli.state.get("on_for", {})} if cli.at_end["on"] else cli.at_end   # type: ignore[attr-defined]
    each = (cli.billing or 0) / (2 if cli.trial else 1)   # type: ignore[attr-defined]
    return max(0.0, end["billed"] - max(cli.billing or 0, 1), *(on - max(each, 1) for on in end["on_for"].values()))


def breaks(cli: Cli, code: int, world: str) -> list[str]:
    """Judged by the minutes billed, the things left standing, and the hash of the result; by nothing that the command says of them, but for the words that a person needs, and by the evidence, which shows nothing better than the truth."""
    said, end, shown = cli.b.said, cli.at_end, {k: v["shown"] for k, v in (cli.evidence or {}).items() if isinstance(v, dict)}   # type: ignore[attr-defined]
    told = ("A COMPUTER MAY STILL BE ON" in said or "MORE THAN SHOWN" in said)
    return list(dict.fromkeys(cli.broken)) + [text for wrong, text in (
        (code == 99, "hung"), (code not in range(8), f"exit {code}"),
        (end["on"] and code not in (5, 7), f"(b) exit {code} with a machine that is on"), (end["on"] and "A COMPUTER MAY STILL BE ON" not in said, "(b) no sentence about a machine that is on"),
        (code in (0, 3, 7) and not cli.trial and not end["taken"] and "Groups that look" not in said, f"(a) exit {code}, and the result is not at home"), (code in (1, 4) and cli.sent_case() and "Groups that look" not in said and not cli.sleeps, f"(a) exit {code}, and a case was sent"),   # type: ignore[attr-defined]
        (shown.get("result") and cli.sent_case() and not end["copied"], "(e) the evidence shows a result that is not here"), (shown.get("things") and bool(cli.state.get("moved_in")) and bool(cli.state.get("made")) and not cli.state.get("left_out"), "(e) the evidence shows each thing as ours, and one of somebody stands there"),
        (shown.get("machines") and end["on"], "(e) the evidence shows each machine off, and one is on"), (any(name not in said for name in end["groups"]), "a group that is left is not named"),
        (over(cli, world) > 0 and not told, f"(b) {over(cli, world):.0f} minutes more are billed than the {cli.billing} that were shown"),
        (cli.trial and cli.trial_note and bool(cli.state.get("again")) and "PASSED: each" in said and cli.woke_before, "(h) a half passed, and its machine had come on again"),   # type: ignore[attr-defined]
        (bool(end["groups"]) and cli.evidence is not None and "THE GROUP" not in said and "A COMPUTER MAY STILL BE ON" not in said, "the group stands, and no sentence says so")) if wrong]   # type: ignore[attr-defined]


def of_the_true_start(whole: Cli, code: int, world: str, kills: tuple[tuple[str, Kill], ...], kind: str, away: timedelta) -> list[str]:
    """What is asked of a start in which Azure lies about nothing: more than of one that gets a wrong answer."""
    first = kind in ("section", "trial") and not kills
    return breaks(whole, code, world) + [text for wrong, text in (
        (first and code != WORLDS[world][3 + (kind == "trial")], f"exit {code}"),
        (over(whole, world) > 0 and not kills and not any(k in WORLDS[world][0] for k in ("swapped_after", "no_id", "never_off")) and not WORLDS[world][1].startswith("sleeps"), "(b) with every answer true the figure of the card is not kept"),
        (first and whole.early and world not in ("the person stops it", "the watch goes silent", "the watch names nothing"), "a solve that goes on is ended"),
        (first and kind == "trial" and whole.trial_note != ("PASSED: each" in whole.b.said or "group create --name" not in whole.events), "the note of the trial stands, or does not, against what was seen"),   # type: ignore[attr-defined]
        (bool(away) and whole.at_end["on"] and not whole.state.get("never_off"), "(b) a machine whose end is long over is left on"),
        (bool(away) and not whole.state.get("never_off") and whole.at_end["billed"] - whole.was > whole.state.get("off_minutes", 2) + 10, "(b) a machine whose end is long over is not ended at once")) if wrong]   # type: ignore[attr-defined]


def row(job: tuple[str, tuple[tuple[str, Kill], ...], str, str, str]) -> tuple[int, list[str], set[Any]]:
    """All cells of one start: the true one, and `answers` with each wrong answer, or `record` with each harm to what this computer wrote down."""
    world, kills, kind, name, how = job
    away, cells, red, sites = AWAY if how.endswith("later") else timedelta(0), 1, [], set()
    try:
        whole, code = play(world, kills, kind, away=away)
    except Exception as e:
        return 1, [f"{name} | every answer true | {type(e).__name__} {e}"[:300]], set()
    red += [f"{name} | every answer true | {text}" for text in of_the_true_start(whole, code, world, kills, kind, away)]
    for *_, where in whole.heard:
        sites |= where

    def cell(what: str, *given: Any) -> None:
        nonlocal cells
        cells += 1
        try:
            cli, end = play(world, kills, kind, *given, away=away)
        except Exception as e:
            red.append(f"{name} | {what} | {type(e).__name__} comes out of the command")
            return
        red.extend(f"{name} | {what} | {text}" for text in breaks(cli, end, world))
        for *_, where in cli.heard:
            sites.update(where)
        if given and given[0] is not None and len(given) == 1 and given[0][0] + 1 < len(cli.heard) and cli.heard[given[0][0]][0] in [again for again, *_ in cli.heard[given[0][0] + 1:]]:
            cell(f"{what}, and it stays so", given[0], True)

    if how.startswith("answers"):
        asked = [json.dumps(call) for call, *_ in whole.heard]
        new = next((i for i, (call, *_) in enumerate(whole.heard) if call[:2] == ["group", "create"]), len(whole.heard))
        for at in range(len(whole.heard)):
            if kind not in ("section", "trial") and at > new:
                break
            if asked[:at].count(asked[at]) > 1 and asked[at] in asked[at + 1:]:
                continue   # a question that is asked again and again: its first two times and its last
            for wrong in whole.faults(at):
                cell(f"call {at + 1} {wrong[1]}", wrong)
    if how.startswith("record"):
        before: dict[str, str] = {}
        first, _ = play(world, kills, kind, None, False, lambda b: before.update({n: p.read_text(encoding="utf-8") for n, p in on_the_disk(b).items() if p.exists()}), away)
        for what, text in older(first).items():
            for lost in (False, True):
                cell(f"run.json is {what}{', and the file that only grows is lost' if lost else ''}", None, False, lambda b, text=text, lost=lost: restore(b, text, lost))
        for file, text in before.items():
            def put(other: str | None, file: str = file) -> Any:
                return lambda b: on_the_disk(b)[file].unlink() if other is None else on_the_disk(b)[file].write_text(other, encoding="utf-8")

            for what, other in (("is gone", None), ("is empty", ""), ("is cut off", text[:len(text) // 2]), ("is a list", "[]"), ("is an empty object", "{}")):
                cell(f"{file} {what}", None, False, put(other))
            lines = file.endswith(".jsonl")
            facts = [json.loads(line) for line in text.splitlines() if line] if lines else json.loads(text)

            def dumps(value: Any, lines: bool = lines) -> str:
                return "\n".join(map(json.dumps, value)) + "\n" if lines else json.dumps(value)
            for way in t.places(facts):
                here = ".".join(map(str, way))
                cell(f"{file} without {here}", None, False, put(dumps(t.bent(facts, way))))
                for other in t.others(t.inside(facts, way)):
                    cell(f"{file} {here} is changed", None, False, put(dumps(t.bent(facts, way, other))))
    return cells, red, sites


def older(cli: Cli) -> dict[str, str]:
    """Two earlier texts of the record of a run, as a copy that somebody puts back: the first one, and the last one that names no case."""
    texts = cli.older   # type: ignore[attr-defined]
    return {} if len(texts) < 2 else {"its first one": texts[0], "the last one before the case": next((x for x in reversed(texts[:-1]) if "sentAt" not in x), texts[0])}


def restore(b: t.Bench, text: str, lost: bool = False) -> None:
    on_the_disk(b)["run.json"].write_text(text, encoding="utf-8")
    if lost:
        on_the_disk(b)["burst-facts.jsonl"].unlink(missing_ok=True)


def states(kind: str, world: str = "nothing") -> dict[str, tuple[Kill, str]]:
    """Each different thing that a first start leaves behind when it is killed right before or right after any of its writes."""
    whole, _ = play(world, (), kind)
    seen: dict[str, tuple[Kill, str]] = {}
    for at, name in enumerate(whole.events):
        for after in (False, True):
            left: dict[str, Any] = {}
            cli, _ = play(world, ((kind, (at, after)),), "clean", None, False, lambda b: left.update({n: p.read_text(encoding="utf-8").replace(json.dumps(str(b.root))[1:-1], "") if p.exists() else "" for n, p in on_the_disk(b).items()}))
            left = {n: re.sub(r'"seal": "[0-9a-f]+"', "", x) for n, x in left.items()}
            state = {k: v for k, v in cli.heard[0][1].items() if k not in ("at", "now")} if cli.heard else {}
            seen.setdefault(json.dumps([state, left], sort_keys=True), ((at, after), f"{'after' if after else 'before'} write {at + 1} {name}"))
    return seen


def bend(way: str, other: Any) -> Any:
    """An answer with another value at one place, `a.0.b`; None takes it away, and a list gets one more entry with `+`."""
    def act(true: Any) -> Any:
        steps = tuple(int(p) if p.isdigit() else p for p in way.split("."))
        if steps[-1] == "+":
            true = copy.deepcopy(true)
            t.inside(true, steps[:-1]).append(other)
            return true
        return t.bent(true, steps, other)
    return act


class Judge(unittest.TestCase):
    """What the answers show, on raw answers that are written here; and that nothing else writes the list or calls Azure."""

    AT, PLACE = datetime(2027, 1, 4, 10, tzinfo=UTC), "/subscriptions/s/resourcegroups/g/providers/"
    OWN = {"tags": {"run": "m"}, "vmid": "id-1"}

    def setUp(self) -> None:
        self.ours = observed.Ours(self.PLACE, "m", {}, {"vm": ""}, {"vm": self.AT})
        self.seen: list[Any] = []
        self.n = 0

    def hear(self, minute: float, words: str, said: Any, code: str = "") -> None:
        self.n += 1
        at = self.AT + timedelta(minutes=minute)
        self.seen += observed.read(self.n, at, at, tuple(words.split()), said, code).get("g", [])

    def look(self, minute: float, word: str, listed: bool | None = None) -> None:
        """Both questions about the machine: `-` when its power is not read, `gone`, or the word for its power."""
        vm = self.OWN | {"name": "vm", "id": self.PLACE + "microsoft.compute/virtualmachines/vm"}
        self.hear(minute, "vm list --resource-group g", [vm] if (word != "gone" if listed is None else listed) else [])
        self.hear(minute, "vm get-instance-view --name vm --resource-group g", None if word in ("-", "gone") else vm | {"instanceview": {"statuses": [{"code": "PowerState/" + word}] if word != "none" else []}}, {"-": "NoAnswer", "gone": "ResourceNotFound"}.get(word, ""))

    def power(self, *looks: Any, now: float) -> Any:
        self.setUp()
        for look in looks:
            self.look(*look)
        return observed.power(self.seen, "vm", self.ours, self.AT + timedelta(minutes=now))

    def test_off_is_two_answers_about_the_power_and_holds_for_their_moments_alone(self) -> None:
        on, off = (5, "running"), ((14, "deallocated"), (15, "deallocated"))
        for what, looks, now, minutes, again, gap in (
                ("on", (on,), 45, 45, False, False), ("one look", (on, (30, "deallocated")), 45, 45, False, False), ("two looks", (on, *off, (30, "deallocated")), 45, 15, False, False),
                ("gone", (on, (20, "gone"), (21, "gone")), 900, 21, False, False), ("gone once", (on, (20, "gone")), 45, 45, False, False), ("not found, and listed", (on, (20, "gone", True), (21, "gone", True)), 45, 45, False, False),
                ("on again", (*off, (33, "running"), (34, "deallocated"), (35, "deallocated")), 45, 35, True, False), ("stopped is billed", (*off, (20, "stopped")), 45, 45, True, False),
                ("not there yet", ((1, "gone"), (1.5, "gone"), (3, "running"), *off, (30, "deallocated")), 45, 15, False, False), ("nothing", (), 45, 45, False, False),
                ("no word for the power", (*off, *((m, "none") for m in range(20, 60, 5))), 60, 60, False, True), ("lists alone", (*off, *((m, "-") for m in range(20, 89, 5)), (89, "deallocated"), (90, "deallocated")), 91, 90, False, True),
                ("nobody looked", (*off,), 90, 90, False, True), ("deallocating moves no clock", (*off, (30, "deallocating"), (36, "deallocated")), 37, 36, False, True)):
            with self.subTest(what):
                found = self.power(*looks, now=now)
                if what != "deallocating moves no clock":
                    self.assertEqual((minutes, again, gap), (found.minutes, found.again, found.gap))
                self.assertEqual(found.sure, bool(found.proof))
        self.assertTrue(self.power(*off, (30, "deallocating"), (36, "deallocated"), now=37).gap)
        self.assertEqual([2, 4], list(self.power(*off, now=16).proof), "the two answers about the power, and no list")

    def things(self, **other: Any) -> list[dict[str, Any]]:
        """The network, and the disk of the machine, which hangs on nothing any more."""
        rows = {"cfdw-net": {"type": "Microsoft.Network/virtualNetworks", "createdtime": self.at(-5)}, "vm-os": {"type": "Microsoft.Compute/disks", "createdtime": self.at(1)}}
        for name, facts in other.items():
            rows[name.replace("_", "-")] = rows.get(name.replace("_", "-"), {"type": "Microsoft.Compute/disks", "createdtime": self.at(-5)}) | facts
        return [{"name": n, "id": f"{self.PLACE}{r['type']}/{n}"} | r for n, r in rows.items()]

    def at(self, minute: float) -> str:
        return (self.AT + timedelta(minutes=minute)).isoformat()

    HELD = {"managedby": PLACE + "microsoft.compute/virtualmachines/vm"}

    def named(self, then: Any = None, now: Any = None, read: float = 2) -> dict[str, str]:
        """Our two requests, the list that is read after them at the minute `read`, and the last list: each thing in it with the request that made it."""
        self.setUp()
        self.hear(-5, "deployment group create --resource-group g --name machine_setup", {})
        self.hear(0, "deployment group create --resource-group g --name vm", {})
        self.hear(read, "resource list --resource-group g", self.things(vm_os=self.HELD) if then is None else then)
        self.hear(39, "resource list --resource-group g", self.things(vm_os=self.HELD) if now is None else now)
        found = observed.listing(self.seen, self.ours)
        return {t.id.rpartition("/")[2]: request for t, request in found[1]} if found else {}

    def test_each_thing_is_named_with_the_request_that_made_it_or_with_none(self) -> None:
        self.assertEqual({"cfdw-net": "machine_setup", "vm-os": "vm"}, self.named())
        true = self.things(vm_os=self.HELD)
        for what, given in (("one second later", {"now": self.things(vm_os=self.HELD | {"createdtime": self.at(1 + 1 / 60)})}), ("another mark", {"now": self.things(vm_os=self.HELD | {"tags": {"run": "x"}})}), ("another holder", {"now": self.things(vm_os={"managedby": self.PLACE + "microsoft.compute/virtualmachines/other"})}),
                            ("no time", {"now": self.things(vm_os=self.HELD | {"createdtime": None})}), ("nothing was read after the request", {"then": []}), ("it was read too late", {"read": 11}), ("the disk hung on nothing then", {"then": self.things()}),
                            ("made before the request", {"then": self.things(vm_os=self.HELD | {"createdtime": self.at(-3)}), "now": self.things(vm_os=self.HELD | {"createdtime": self.at(-3)})})):
            with self.subTest(what):
                self.assertEqual("", self.named(**given)["vm-os"])
        self.assertEqual("", self.named(now=[*true, *self.things(more={"tags": {"run": "m"}})[2:]])["more"], "our mark alone says nothing")
        self.assertEqual({}, self.named(now=[*true, {"x": 1}]), "a list that did not come whole names nothing")

    def passed(self, acts: Any = None, at: tuple[float, ...] = (39, 39.5, 40), looks: Any = None, watch: tuple[str, ...] = ("running", "deallocated")) -> Any:
        self.setUp()
        for look in looks or ((5, "running"), *((m, "deallocated") for m in (14, 14.5, 24, 34, 40.5))):
            self.look(*look)
        for i, word in enumerate(watch):
            when = self.AT + timedelta(minutes=10 + 5 * i)
            self.seen.append(observed.Seen(900 + i, when, when, "the watch", "vm", word))
        acts = acts if acts is not None else self.ACTS
        for minute in at:
            self.hear(minute, f"monitor activity-log list --resource-id {self.PLACE}microsoft.compute/virtualmachines/vm", [{"resourceid": self.PLACE + "microsoft.compute/virtualmachines/vm", "operationname": {"value": "Microsoft.Compute/virtualMachines/" + act}, "status": {"value": status[0] if status else "Succeeded"},
                      "eventtimestamp": (self.AT + timedelta(minutes=m)).isoformat(), "caller": who} for m, act, who, *status in acts])
        who = {"clock": "c", "app": "a", "person": "p", "sign-in": "Person@example.invalid"}
        return observed.half(self.seen, "vm", self.ours, "clock", who, self.AT + timedelta(minutes=28), self.AT + timedelta(minutes=12), True, self.AT + timedelta(minutes=41))

    ACTS = ((0, "write", "p"), (13, "deallocate/action", "c"))

    def test_a_half_passes_only_on_a_whole_record(self) -> None:
        found = self.passed()
        self.assertEqual((1, ""), (found.took, found.why))
        self.assertEqual(1 + 3 + 3, len([n for n in found.proof if n < 900]), found.proof)   # running; off twice, and at the last look; the log three times
        self.assertIsNotNone(self.passed(acts=(*self.ACTS, (20, "deallocate/action", "a"))).took, "the other end asks once more: that starts nothing")
        # the order of the real log of 2027-01-01: each act started, accepted, succeeded, and a person named by the sign-in
        real = tuple((m + i / 20, act, who, status) for m, act, who in ((0, "write", "person@example.invalid"), (13, "deallocate/action", "c")) for i, status in enumerate(("Started", "Accepted", "Succeeded")))
        self.assertEqual(1, self.passed(acts=real).took)
        for what, acts in (("somebody else with a mail address", tuple(a[:2] + ("other@example.invalid",) + a[3:] if a[1] == "write" else a for a in real) + ((15, "restart/action", "other@example.invalid"),)), ("the command deallocated it itself", tuple(a[:2] + ("person@example.invalid",) + a[3:] for a in real)),
                           ("only accepted", tuple(a for a in real if a[1:2] != ("deallocate/action",) or a[3] != "Succeeded"))):
            with self.subTest(what):
                self.assertIsNone(self.passed(acts=acts).took)
        for what, given in (("the log is read too early", {"at": (33, 34, 34.4)}), ("only twice", {"at": (39, 40)}), ("it was deleted", {"acts": (*self.ACTS, (16, "delete", "p"))}), ("no act of the tested end", {"acts": self.ACTS[:1]}), ("a start", {"acts": (*self.ACTS, (17, "start/action", "x"))}),
                            ("a start by our own", {"acts": (*self.ACTS, (17, "start/action", "p"))}), ("somebody asked too", {"acts": (*self.ACTS, (15, "deallocate/action", "x"))}), ("this command asked too", {"acts": (*self.ACTS, (15, "deallocate/action", "p"))}),
                            ("the other end was first", {"acts": (*self.ACTS, (12, "deallocate/action", "a"))}), ("never running", {"looks": ((14, "deallocated"), (14.5, "deallocated"), (30, "deallocated"))}), ("nobody looked for 26 minutes", {"looks": ((5, "running"), (14, "deallocated"), (14.5, "deallocated"), (40.5, "deallocated"))}),
                            ("late", {"looks": ((5, "running"), (29, "deallocated"), (29.5, "deallocated"), (40, "deallocated"))}), ("on again", {"looks": ((5, "running"), (14, "deallocated"), (14.5, "deallocated"), (24, "running"), (34, "deallocated"), (34.5, "deallocated"))}),
                            ("the watch never saw it run", {"watch": ("not shown", "deallocated")}), ("the watch does not show it off", {"watch": ("running", "running")})):
            with self.subTest(what):
                self.assertIsNone(self.passed(**given).took)

    def test_one_place_writes_the_list_and_one_place_judges_it(self) -> None:
        """Every raw answer is written down where Azure is called. A second place could join, change or leave out what the judge must see."""
        text = (AZURE / "machine_run.py").read_text(encoding="utf-8")
        tree = ast.parse(text)
        users = {name: {f.name for f in ast.walk(tree) if isinstance(f, ast.FunctionDef) for c in ast.walk(f) if isinstance(c, ast.Call) and (c.func.id if isinstance(c.func, ast.Name) else getattr(c.func, "attr", "")) == name} for name in ("read", "Seen", "extend")}
        self.assertEqual({"read": {"call"}, "Seen": {"note_watch"}, "extend": {"call"}}, users)
        self.assertNotIn("powerstate", text.lower())


class Rules(unittest.TestCase):
    def test_the_sums_are_those_of_the_page_and_keep_the_caps(self) -> None:
        shown = {("trial", "Standard_F16as_v7"): "0.68", ("trial", "Standard_D32ads_v6"): "0.63", ("section", "Standard_F16as_v7"): "2.61", ("section", "Standard_D32ads_v6"): "4.01", ("wing", "Standard_F16as_v7"): "5.25", ("wing", "Standard_D32ads_v6"): "8.36"}
        found = {(kind, size): machine_run.highest(kind, Decimal(PRICE[machine_run.SIZES[size][1] if kind == "trial" else size])) for kind, size in shown}
        self.assertEqual({k: Decimal(v) for k, v in shown.items()}, found)
        self.assertEqual((134, 115, 255), tuple(machine_run.minutes_on(k) for k in ("trial", "section", "wing")))
        for size in machine_run.SIZES:
            self.assertLessEqual(found["trial", size] + found["section", size], burst_run.MOST["section"])
            self.assertLessEqual(found["wing", size], burst_run.MOST["wing"])
        page = (ROOT / "docs" / "notes" / "azure-one-machine-run.md").read_text(encoding="utf-8")
        for value in shown.values():
            self.assertIn("$" + value, page)

    def test_a_slower_deallocation_that_was_measured_goes_into_the_time_and_the_sum(self) -> None:
        cli, code = play("nothing", (), "section", before=lambda b: note(b.home, 22))
        self.assertEqual((0, 127), (code, cli.billing))
        cli, code = play("nothing", (), "section", before=lambda b: note(b.home, 300))
        self.assertEqual((2, None), (code, cli.state.get("made")), "over the cap with that")

    def test_every_part_counts_at_its_price_of_the_day(self) -> None:
        dry = machine_run.DRY_PARTS
        for part in ("disk", "address", "endpoint", "through", "out", "stored"):
            with self.subTest(part):
                self.assertLess(machine_run.highest("section", Decimal("1.093")), machine_run.highest("section", Decimal("1.093"), parts=dry | {part: 30 * dry[part]}))
        self.assertEqual(Decimal("0.95"), burst_run.money(24 * machine_run.beside()))
        cli, code = play("the prices are twice as high", (), "section")
        self.assertEqual((2, None), (code, cli.state.get("made")))
        self.assertIn("above $3.47 a section does not start", cli.b.said)
        self.assertEqual(2, play("nothing", (), "section", before=lambda b: note(b.home, 60))[1], "and so does a slow deallocation")

    def test_a_part_without_a_price_refuses_the_start(self) -> None:
        for said in (b'{"Items": []}', b"{}", b'{"Items": [{"currencyCode": "USD", "retailPrice": 0}]}', b"<html>"):
            with self.subTest(said), unittest.mock.patch.object(burst_run.urllib.request, "urlopen", lambda *a, said=said, **k: io.BytesIO(said)), self.assertRaises(burst_run.Stop):
                burst_run.World(clock=t.Bench().clock).parts("westus3", machine_run.PARTS)

    def test_a_price_counts_only_when_the_answer_names_what_was_asked(self) -> None:
        self.assertIsInstance(self.prices(lambda n: None)[0], list)
        for name in ("currencyCode", "unitOfMeasure", "type", "serviceName", "armRegionName", "armSkuName", "productName", "meterName", "skuName"):
            for other in ("Spot", "", None, "F1as v7"):
                with self.subTest(name, other=other):
                    self.assertIsInstance(self.prices(lambda n: None, {name: other}, "armSkuName" if name == "skuName" else "")[0], burst_run.Stop)
        b = t.Bench()
        self.addCleanup(b.temp.cleanup)

        def slow(url: str, **_: Any) -> Any:
            b.clock.sleep(301)
            return price_answer(url)
        with unittest.mock.patch.object(burst_run.urllib.request, "urlopen", slow), self.assertRaises(burst_run.Stop):
            burst_run.World(clock=b.clock, home=b.home).price("westus3", "Standard_F2as_v7")

    def test_each_real_answer_of_the_price_service_gives_one_price(self) -> None:
        """The start of 2027-01-02 was refused by the tiers of the transfer: until then the stand-in gave one line for each part."""
        b = t.Bench()
        self.addCleanup(b.temp.cleanup)
        with unittest.mock.patch.object(burst_run.urllib.request, "urlopen", lambda url, **_: price_answer(url)):
            world = burst_run.World(clock=b.clock, home=b.home)
            self.assertEqual(PRICE, {size: str(world.price("westus3", size)) for size in PRICE})
            self.assertEqual({k: Decimal(v) for k, v in PARTS.items()}, world.parts("westus3", machine_run.PARTS))
        self.assertEqual({s for kind in machine_run.SIZES.items() for s in (kind[0], kind[1][1])}, set(PRICE), "every size")
        self.assertEqual(len(PRICE) + len(machine_run.PARTS), len(REAL_PRICES))
        self.assertEqual([None], list({a["NextPageLink"] for a in REAL_PRICES.values()}), "each answer came whole")

    def test_tiers_are_one_price_and_lines_that_differ_in_more_are_none(self) -> None:
        service, product, meter, place, unit = machine_run.PARTS["out"]
        names = {"serviceName": service, "productName": product, "meterName": meter, "armRegionName": place or "westus3", "unitOfMeasure": unit}
        rows = REAL_PRICES["out"]["Items"]
        for order in (rows, rows[::-1]):
            self.assertEqual(Decimal("0.087"), burst_run.price_in(order, names)[0])
        for what, bent in (("another product beside it", rows[0] | {"productId": "x"}), ("another SKU", rows[0] | {"skuName": "x"}), ("another meter", rows[0] | {"meterId": "x"}), ("a day on which it begins", rows[0] | {"effectiveStartDate": "2028-01-01T00:00:00Z"}),
                           ("one tier twice", rows[0] | {"tierMinimumUnits": rows[1]["tierMinimumUnits"]}), ("no tier", {k: v for k, v in rows[0].items() if k != "tierMinimumUnits"}), ("less than nothing", rows[0] | {"retailPrice": -1}), ("no number", rows[0] | {"retailPrice": float("nan")})):
            with self.subTest(what), self.assertRaises(burst_run.Stop):
                burst_run.price_in([bent, *rows[1:]], names)
        with self.assertRaises(burst_run.Stop):
            burst_run.price_in(rows[:1], names)   # the free tier alone is no price

    def test_a_refused_start_keeps_the_prices_that_came(self) -> None:
        b, asked = t.Bench(), []
        self.addCleanup(b.temp.cleanup)

        def start(bad: bool) -> int:
            def reply(url: str, **_: Any) -> Any:
                asked.append(url)
                return price_answer(url, **({"retailPrice": 0} if bad and "Transfer+Out" in url else {}))
            asked.clear()
            world = burst_run.World(clock=b.clock, home=b.home)
            with unittest.mock.patch.object(burst_run.urllib.request, "urlopen", reply), self.assertRaises(burst_run.Stop) if bad else contextlib.nullcontext():
                world.price("westus3", "Standard_F2as_v7")
                world.parts("westus3", machine_run.PARTS)
            return len(asked)
        self.assertEqual([6, 1, 2, 0], [start(True), start(True), start(False), start(False)], "only what is missing is asked for, and nothing twice on one day")

    def test_the_prices_of_a_day_are_read_once(self) -> None:
        b, asked = t.Bench(), []
        self.addCleanup(b.temp.cleanup)
        b.home.mkdir(exist_ok=True)
        path = b.home / "prices.json"

        def reply(url: str, **_: Any) -> Any:
            asked.append(url)
            return price_answer(url)

        def start(size: str = "Standard_F2as_v7") -> tuple[int, str]:
            """How many questions one more start asks, and what it says of the time."""
            asked.clear()
            world = burst_run.World(clock=b.clock, home=b.home)
            with unittest.mock.patch.object(burst_run.urllib.request, "urlopen", reply):
                self.assertEqual(Decimal(PRICE[size]), world.price("westus3", size))
                self.assertEqual({k: Decimal(v) for k, v in PARTS.items()}, world.parts("westus3", machine_run.PARTS))
            return len(asked), world.prices.when()
        first = burst_run.stamp(b.clock.now())
        self.assertEqual((7, f"read at {first}"), start())
        b.clock.at += timedelta(hours=23)
        self.assertEqual((0, f"read at {first}"), start())
        self.assertEqual((1, f"read at {first}"), start("Standard_D2ads_v6"), "only what is missing; the oldest time is said")
        b.clock.at += timedelta(hours=2)
        self.assertEqual(7, start()[0], "25 hours later")
        good = path.read_text(encoding="utf-8")
        for what, bent in (("no list", "[]"), ("cut off", good[:99]), ("empty", "")):
            path.write_text(bent, encoding="utf-8")
            self.assertEqual(7, start()[0], what)
        for key, value in (("retailPrice", "NaN"), ("retailPrice", "Infinity"), ("retailPrice", 0), ("retailPrice", -1), ("retailPrice", "x"), ("retailPrice", None), ("unitOfMeasure", None), ("unitOfMeasure", "1 Day"), ("currencyCode", "EUR"), ("type", ""), ("read", "x"), ("read", burst_run.stamp(b.clock.now() + timedelta(hours=1)))):
            with self.subTest(key, value=value):
                path.unlink()
                start()
                rows = json.loads(path.read_text(encoding="utf-8"))
                bad = next(r for r in rows if r["meterName"] == "P10 LRS Disk")
                if value is None:
                    del bad[key]
                else:
                    bad[key] = value
                path.write_text(json.dumps(rows), encoding="utf-8")
                self.assertEqual(1, start()[0])
        for key in ("skuName", "productName", "meterName"):   # the eighth read: the file names the size that was asked for, and the words or the price of another one
            for value in ("", "F1as v7", "Virtual Machines Dadsv6 Series"):
                with self.subTest(key, value=value):
                    rows = json.loads(path.read_text(encoding="utf-8"))
                    next(r for r in rows if r["serviceName"] == "Virtual Machines")[key] = value
                    path.write_text(json.dumps(rows), encoding="utf-8")
                    self.assertEqual(1, start()[0])

    def test_a_file_that_only_grows_says_the_worst_of_a_line_that_cannot_be_read(self) -> None:
        b, one, two = t.Bench(), "cfdw-proof-000000000001", "cfdw-proof-000000000002"
        self.addCleanup(b.temp.cleanup)
        path = b.home / "burst-facts.jsonl"
        facts = machine_run.Facts(path)
        facts.add(one, made={"a": "1"})
        facts.add(one, made={"a": "2", "b": "3"})
        self.assertEqual({"a": "1", "b": "3"}, machine_run.Facts(path).of[one]["made"], "the first word stands")
        text = path.read_text(encoding="utf-8")
        for bad, whose in ((f'{{"group": "{two}", "sentA', two), ('{"gro', machine_run.ANY), (json.dumps({"group": two, "sentAt": ""}), two)):
            path.write_text(text + bad, encoding="utf-8")
            facts = machine_run.Facts(path)
            self.assertTrue(facts.of[whose]["torn"])
            self.assertNotIn("torn", facts.of[one])

    def test_no_command_that_deletes_goes_out_on_any_path(self) -> None:
        """Ruling 459. The table looks at each call of each start; here the one place of the calls refuses, and the source holds no such word in a call."""
        with tempfile.TemporaryDirectory() as folder, unittest.mock.patch.dict(os.environ, ASK):
            run = machine_run.MachineRun(burst_run.parse(["fetch", "--way", "machine", "--folder", folder, "--send"]), ["planted"], [], burst_run.World(home=Path(folder)))
            with unittest.mock.patch.object(burst_run.subprocess, "run", unittest.mock.Mock(side_effect=AssertionError)):
                for words in ("group delete --name g", "vm delete --name cfdw-vm-1", "network private-endpoint delete --name x", "consumption budget delete --budget-name x", "storage blob delete-batch --source out", "role assignment delete --ids x", "rest --method delete", "disk delete --name x"):
                    with self.subTest(words), self.assertRaisesRegex(burst_run.AzError, "NotAllowed"):
                        run.az("x", *words.split())
        calls = [[a.value for a in n.args if isinstance(a, ast.Constant)] for n in ast.walk(ast.parse((AZURE / "machine_run.py").read_text(encoding="utf-8"))) if isinstance(n, ast.Call) and getattr(n.func, "attr", "") == "az"]
        self.assertGreater(len(calls), 20)
        self.assertEqual([], [c for c in calls if any(re.match("delete|remove|purge|rest$", str(w)) for w in c[1:])])

    def test_the_end_names_all_that_stands_and_writes_the_evidence(self) -> None:
        for kind, many, what in (("trial", 16, "no case was sent"), ("section", 12, "the result is here")):
            cli, code = play("nothing", (), kind)
            seen = cli.evidence   # type: ignore[attr-defined]
            self.assertEqual((0, True, True, True), (code, *(seen[k]["shown"] for k in ("result", "things", "machines"))), cli.b.said[-1500:])
            self.assertEqual((many - 1, True), (len(seen["things"]["rows"]), seen["result"]["what"].startswith(what)))
            self.assertEqual({"machine_setup", "machine_end", *cli.state["made"]}, {r["request"] for r in seen["things"]["rows"]})
            self.assertEqual(cli.state["made"], [m["name"] for m in seen["machines"]["rows"]])
            self.assertTrue(all(len(m["deallocated, twice"]) == 2 and m["running"]["at"] < m["deallocated, twice"][0]["at"] for m in seen["machines"]["rows"]))
            for private in (NIL, NAME, t.ADDRESS, azure.CLOCK, azure.APP, "Person@example.invalid", "subscriptions", cli.b.root.name):
                self.assertNotIn(private.lower(), json.dumps(seen).lower())
            self.assertTrue(all(r["holder"] == "" for r in cli.evidence["things"]["rows"] if r["request"] == "not shown"), "the name of a holder can hold anything")
            self.assertRegex(cli.b.said, r"THE GROUP STANDS\. This command deletes nothing in Azure\. It costs about \$\d\.\d\d a day until a person removes it")
        seen = play("a machine of somebody is moved in", (), "section")[0].evidence   # type: ignore[attr-defined]
        self.assertEqual((False, ["not shown"]), (seen["things"]["shown"], [r["request"] for r in seen["things"]["rows"] if not r["name"]]))

    def test_the_evidence_says_not_shown_where_a_thing_was_not_seen(self) -> None:
        for world, kind, shown, key, value in (("the watch never sees it running", "section", (True, True, False), "the watch saw it running", "not shown"), ("a deallocation is never done", "section", (True, True, False), "deallocated, twice", "not shown"),
                                               ("no result", "section", (False, True, True), "never made", False), ("the creation never came to Azure", "section", (True, True, True), "never made", True), ("there is no room", "trial", (True, True, True), "never made", True)):
            with self.subTest(world):
                seen = play(world, (), kind)[0].evidence   # type: ignore[attr-defined]
                self.assertEqual(shown, tuple(seen[k]["shown"] for k in ("result", "things", "machines")), seen)
                self.assertEqual(value, seen["machines"]["rows"][0][key])
                self.assertEqual(shown[0], seen["result"]["what"] != "not shown")

    def test_every_world_ends_as_it_must_and_no_command_deletes(self) -> None:
        for world in WORLDS:
            for kind in ("section", "trial"):
                with self.subTest(world, kind=kind):
                    cli, code = play(world, (), kind)
                    self.assertEqual([], of_the_true_start(cli, code, world, (), kind, timedelta(0)), cli.b.said[-1500:])

    def test_the_negative_tests_count_only_from_this_machine_of_this_run_and_by_their_own_names(self) -> None:
        true = dict.fromkeys(machine_run.CHECKS, True)
        for what, answers, passes in (("as asked", [{}], True), ("other names", [{"tests": dict.fromkeys("abcdef", True)}], False), ("one more", [{"tests": true | {"x": True}}], False), ("another mark", [{"mark": "0" * 32}], False), ("no mark", [{"mark": None}], False),
                                      ("another machine", [{"machine": "cfdw-vm-2"}], False), ("the old shape", [true], False), ("one is false", [{"tests": true | {"internet": False}}], False), ("one cannot be told", [{"tests": true | {"write case": None}}], False), ("one is a number", [{"tests": true | {"write case": 1}}], False), ("a wrong one first", [{"mark": "0" * 32}, {}], True)):
            given = list(answers)

            def other(cli: Cli, words: list[str], env: Any, given: list[Any] = given) -> Any:
                said = act(cli, words, env)
                if words[:3] == ["storage", "blob", "download"] and words[words.index("--name") + 1].endswith("/checked") and not isinstance(said, t.Refused):
                    path, bent = Path(words[words.index("--file") + 1]), given.pop(0) if len(given) > 1 else given[0]
                    path.write_text(json.dumps(bent if bent is true else json.loads(path.read_text(encoding="utf-8")) | bent), encoding="utf-8")
                return said
            act = Cli.act
            with self.subTest(what), unittest.mock.patch.object(Cli, "act", other):
                self.assertEqual(passes, "Half 1 passed" in play("nothing", (), "trial")[0].b.said)

    def test_the_rules_at_the_card_are_judged_by_what_they_mean(self) -> None:
        want = azure.rules()

        def part(*more: dict[str, Any], drop: int | None = None, **bent: Any) -> Any:
            parts = json.loads(json.dumps(azure.effective()))
            rows = parts[0]["effectiveSecurityRules"]
            rows[0] |= bent
            if drop is not None:
                del rows[drop]
            rows += more
            return burst_run.low(parts)
        wide = {"name": "x", "access": "Allow", "direction": "Inbound", "priority": 50, "sourceAddressPrefix": "*", "sourcePortRange": "*", "destinationAddressPrefix": "*", "destinationPortRange": "22", "protocol": "Tcp"}
        for what, held in (("as Azure gave it", part()), ("other names", part(name="another")), ("lists in place of one value", part(destinationPortRange=None, destinationPortRanges=["443"], sourceAddressPrefixes=["0.0.0.0/0", "0.0.0.0/0"])), ("without the one for IPv6", part()[:1]),
                           ("an open one behind our closed one", part(wide | {"priority": 101})), ("one more that is closed", part(wide | {"access": "Deny"})), ("other letters", part(access="allow", protocol="TCP"))):
            with self.subTest(what):
                self.assertEqual([], machine_run.holds_otherwise(want, held))
        for what, held in (("open", part(wide)), ("open outward", part(wide | {"direction": "Outbound", "priority": 199})), ("a missing one", part(drop=0)), ("no closed one in", part(drop=3)), ("another port", part(destinationPortRange="0-65535")), ("another address", part(destinationAddressPrefix="0.0.0.0/0")),
                           ("another way", part(direction="Inbound")), ("no access", part(access=None)), ("another word for access", part(access="Audit")), ("no priority", part(wide | {"priority": None})), ("nothing", []), ("an empty part", [*part(), {"effectivesecurityrules": []}]),
                           ("only the one for IPv6", part()[1:]), ("a closed one for IPv6 alone before an open one", part(wide | {"priority": 90, "access": "Deny", "sourceAddressPrefix": "::/0", "destinationAddressPrefix": "::/0", "destinationPortRange": "*", "protocol": "All"}, wide | {"priority": 91})),
                           ("our closed one for IPv6 alone", part(azure.effective()[0]["effectiveSecurityRules"][3] | {"sourceAddressPrefix": "::/0"}, drop=3)), ("a closed one for one port", part(wide | {"access": "Deny", "priority": 90}, wide | {"priority": 91, "destinationPortRange": "*"})),
                           ("a closed one for one protocol", part(wide | {"access": "Deny", "priority": 90, "destinationPortRange": "*"}, wide | {"priority": 91, "protocol": "Udp"})), ("an open second part", [*part(), *burst_run.low([{"effectiveSecurityRules": [wide | {"priority": 65000}]}])]), ("another shape", [*part(), {}])):
            with self.subTest(what):
                self.assertNotEqual([], machine_run.holds_otherwise(want, held))

    def test_the_names_that_the_judge_knows_are_those_of_the_templates_and_the_program(self) -> None:
        for name, kinds in observed.MAKES.items():
            there = {(r["type"].lower(), r["name"]) for r in json.loads((AZURE / f"{name}.json").read_text(encoding="utf-8"))["resources"]}
            own = [thing for thing, on in kinds if not on]   # the disk and the card of the endpoint Azure makes with them
            for kind, thing in (one.rsplit("/", 1) for one in own):
                self.assertIn((kind, {"{store}": "[parameters('storageAccount')]", "{machine}": "[parameters('machine')]", "{machine}-nic": "[concat(parameters('machine'), '-nic')]", "{machine}-ip": "[concat(parameters('machine'), '-ip')]"}.get(thing, thing)), there)
            self.assertEqual(len(own), len([k for k, _ in there if k.count("/") == 1 and "roleassignments" not in k and "budgets" not in k]))
        text = (AZURE / "machine_setup.json").read_text(encoding="utf-8") + (AZURE / "machine.json").read_text(encoding="utf-8")
        self.assertIn(f'"customNetworkInterfaceName": "{observed.CARD}"', text)
        self.assertIn("concat(parameters('machine'), '-os')", text)
        self.assertEqual(list(machine_run.CHECKS), re.findall(r'"([\w ]+)": (?:closed|refused)', (AZURE / "machine.py").read_text(encoding="utf-8")))

    def prices(self, wrong: Any, other: dict[str, Any] | None = None, where: str = "") -> tuple[Any, list[str], float]:
        """All prices of a start from a service that answers the nth question with `wrong(n)`, or well: what comes of it, the questions, and the seconds that were waited."""
        b, asked = t.Bench(), []
        self.addCleanup(b.temp.cleanup)
        begun = b.clock.now()

        def reply(url: str, **_: Any) -> Any:
            asked.append(url)
            if (bad := wrong(len(asked))) is not None:
                raise bad
            return price_answer(url, **(other or {} if where in url else {}))
        (b.home).mkdir(exist_ok=True)
        world = burst_run.World(clock=b.clock, home=b.home)
        with unittest.mock.patch.object(burst_run.urllib.request, "urlopen", reply):
            try:
                found: Any = [(world.price("westus3", "Standard_F2as_v7"), world.parts("westus3", machine_run.PARTS)) for _ in range(2)]
            except burst_run.Stop as e:
                found = e
        return found, asked, (b.clock.now() - begun).total_seconds()

    def test_a_price_that_is_refused_for_a_moment_is_asked_again(self) -> None:
        def busy(code: int, after: str | None = None) -> Exception:
            return burst_run.urllib.error.HTTPError("", code, "", {"Retry-After": after} if after else {}, None)   # type: ignore[arg-type]
        for what, bad, waited in (("429", busy(429), 5), ("503", busy(503), 5), ("with a time", busy(429, "40"), 40), ("with a time that says nothing", busy(429, "soon"), 5), ("a lost line", TimeoutError(), 5), ("a line that is cut", burst_run.http.client.IncompleteRead(b""), 5)):
            for at in (1, 4):
                with self.subTest(what, at=at):
                    found, asked, took = self.prices(lambda n, at=at, bad=bad: bad if n == at else None)
                    self.assertIsInstance(found, list, found)
                    self.assertEqual((8, 7, waited), (len(asked), len(set(asked)), took), "seven prices, each asked once for the start, and one of them again")
        found, asked, took = self.prices(lambda n: busy(429) if n < 5 else None)
        self.assertEqual((11, 110), (len(asked), took), "5, 15, 30, 60")

    def test_a_price_that_never_comes_refuses_the_start_in_five_minutes(self) -> None:
        def busy(code: int, after: str | None = None) -> Exception:
            return burst_run.urllib.error.HTTPError("", code, "", {"Retry-After": after} if after else {}, None)   # type: ignore[arg-type]
        for what, wrong, most in (("for ever", lambda n: busy(429), 300), ("every second one", lambda n: busy(429, "55") if n % 2 else None, 300), ("longer than there is", lambda n: busy(429, "3600"), 0), ("another refusal", lambda n: busy(404), 0)):
            with self.subTest(what):
                found, asked, took = self.prices(wrong)
                self.assertIsInstance(found, burst_run.Stop)
                self.assertEqual(2, found.code)
                self.assertLessEqual(took, most)
                self.assertEqual(most > 0, len(asked) > 5 or most == 0 and len(asked) != 1)

    def test_the_folder_of_private_values_is_closed_to_others_and_gone_after_each_start(self) -> None:
        seen: list[tuple[str, str]] = []
        true = Cli.act

        def look(cli: Cli, call: list[str], env: Any) -> Any:
            if call[:3] == ["deployment", "group", "create"]:
                folder = Path(call[call.index("--parameters") + 1]).parent
                seen.append((folder.name, subprocess_run(["icacls", str(folder)], capture_output=True, text=True, check=True).stdout if sys.platform == "win32" else oct(folder.stat().st_mode & 0o77)))
            return true(cli, call, env)
        with unittest.mock.patch.object(Cli, "act", look):
            play("nothing", (), "section", before=lambda b: ((b.home / "private").mkdir(), (b.home / "private" / "old.json").write_text("x", encoding="utf-8")))
        self.assertEqual({"private"}, {name for name, _ in seen})
        for _, rights in seen:
            self.assertNotRegex(rights, r"(?i)\\Users:|Everyone|Authenticated|\(I\)")

    def test_a_private_file_that_cannot_be_deleted_stops_a_start_and_no_recovery(self) -> None:
        whole, _ = play("nothing", (), "section")
        kills = (("section", (max(i for i, e in enumerate(whole.events) if e == "storage blob upload-batch"), True)),)
        true, held = machine_run.shutil.rmtree, [0]

        def locked(path: Any, *more: Any, **rest: Any) -> None:
            held[0] -= 1
            if Path(path).name != "private" or held[0] < 0:
                true(path, *more, **rest)

        def plant(times: int) -> Any:
            def act(b: t.Bench) -> None:
                (b.home / "private").mkdir(exist_ok=True)
                (b.home / "private" / "old.json").write_text("x", encoding="utf-8")
                held[0] = times
            return act
        with unittest.mock.patch.object(machine_run.shutil, "rmtree", locked):
            for what, starts, kind, times, code in (("for a moment", (), "section", 2, 0), ("for good", (), "section", 9999, 2), ("for good", kills, "fetch", 9999, 0), ("for good", kills, "clean", 9999, 5)):
                with self.subTest(what, kind=kind):
                    held[0] = 0
                    cli, end = play("nothing", starts, kind, harm=plant(times))
                    self.assertEqual((code, []), (end, breaks(cli, end, "nothing")), cli.b.said)
                    self.assertEqual(times == 9999, "private values could not be deleted" in cli.b.said)
                    self.assertTrue(code != 2 or not cli.state.get("made"))

    def test_the_message_names_all_that_differs_at_once(self) -> None:
        def other(call: str, true: Any) -> Any:
            if call.startswith("network nsg show"):
                return bend("securityRules.0.destinationAddressPrefix", "10.77.0.68")(true)
            return bend("subnets.0.defaultOutboundAccess", True)(true) if call.startswith("network vnet show") else bend("7", None)(true) if call.startswith("role assignment list") else true
        cli = self.stopped("", None, "made", other)
        for word in ("to-the-storage-of-the-run destinationAddressPrefix: (address of the storage), asked for (address of the storage)/32", "the way out of its own: True, asked for False", "missing [('ServicePrincipal', 'power', 'the group')]", "So no machine is made"):
            self.assertIn(word, cli.b.said)
        cli = self.stopped("network nic list-effective-nsg", bend("value.0.effectiveSecurityRules.0.destinationPortRange", "22-22"), "case_at")
        self.assertRegex(cli.b.said, "the rules that hold at the card: .*allow outbound .*to \\(address of the storage\\) 22")

    def test_a_machine_that_stopped_its_setup_says_why(self) -> None:
        cli, _ = play("the wall has a hole", (), "trial")
        self.assertIn("the machine stopped its own setup: Bad the user of the solver reaches (address of the storage):443", cli.b.said)

    def test_the_log_with_no_identity_is_told_by_the_names_of_its_claims(self) -> None:
        true = Cli.act

        def bare(cli: Cli, words: list[str], env: Any) -> Any:
            said = true(cli, words, env)
            return [{k: v for k, v in r.items() if k != "caller"} | {"claims": {"appid": "x", "http://schemas.microsoft.com/identity/claims/tenantid": "y"}} for r in said] if words[:2] == ["monitor", "activity-log"] else said
        with unittest.mock.patch.object(Cli, "act", bare):
            cli, code = play("nothing", (), "trial")
        self.assertEqual(1, code)
        self.assertIn("with no identity; it has these claims: appid, tenantid", cli.b.said)

    def test_a_machine_that_was_off_and_runs_again_is_ended_at_the_next_look(self) -> None:
        """Nobody but this command can: the clock inside is gone with the restart, and the stop of Azure is dead."""
        with unittest.mock.patch.dict(WORLDS, {"again": ({"wakes_after": 3, "app_dead": True, "log_empty": True}, "", None, 0, 1)}):
            cli, code = play("again", (), "trial")
        self.assertEqual((1, False), (code, cli.trial_note), cli.b.said)   # type: ignore[attr-defined]
        self.assertIn("the machine came on again after it was off", cli.b.said)
        self.assertLess(cli.billed(), 12 + 2 + 2 + 2 + 1, "off, and on until the next look and its deallocation")

    def test_the_machine_of_the_first_half_is_ended_when_it_comes_on_in_the_second(self) -> None:
        with unittest.mock.patch.dict(WORLDS, {"later": ({"wakes_after": 30, "app_dead": True}, "", None, 0, 1)}):
            cli, code = play("later", (), "trial")
        self.assertEqual((1, False, "cfdw-vm-1"), (code, cli.trial_note, cli.state.get("again")), cli.b.said)   # type: ignore[attr-defined]
        self.assertIn("HALF FAILED: cfdw-vm-1: the machine came on again after it was off", cli.b.said)
        self.assertLess(cli.at_end["billed"], 2 * (12 + 2 + 2) + 5)   # type: ignore[attr-defined]

    def test_a_start_that_is_refused_before_it_looks_says_that_a_machine_can_be_on(self) -> None:
        whole, _ = play("both are dead", (), "section")
        kills = (("section", (max(i for i, e in enumerate(whole.events) if e == "storage blob upload-batch"), True)),)
        cli, code = play("both are dead", kills, "a new start", harm=lambda b: (b.bundle / "manifest.sha256").unlink())
        self.assertEqual((5, True), (code, "A COMPUTER MAY STILL BE ON" in cli.b.said), cli.b.said)
        self.assertEqual([], [c for c, *_ in cli.heard])

    def test_no_wait_goes_over_its_deadline(self) -> None:
        """Both other ends are dead, and the case does not go up: the machine is off in the minutes that were shown, and the end waits behind nothing."""
        cli, code = play("the case does not go up, and both are dead", (), "section")
        self.assertEqual(1, code)
        self.assertLess(cli.billed(), 15 + 10)

    def test_trial_and_section_share_one_cap(self) -> None:
        def spent(cost: str) -> Any:
            def act(b: t.Bench) -> None:
                name = "cfdw-proof-00000000000a"
                made = {"group": name, "mark": "a", "subscription": "a", "cap": "5", "made": "2027-01-04T08:00:00Z", "folder": str(b.root / "old"), "way": "machine", "kind": "trial", "highestCost": "0.54", "cost": cost, "gone": "2027-01-04T09:00:00Z"}
                (b.home / "burst-runs.json").write_text(json.dumps({name: burst_run.sealed(made)}), encoding="utf-8")
            return act
        self.assertEqual(0, play("nothing", (), "section", before=spent("2.39"))[1])
        cli, code = play("nothing", (), "section", before=spent("2.40"))
        self.assertEqual((2, None), (code, cli.state.get("made")))

    def test_no_solve_without_the_note_of_a_trial_that_fits(self) -> None:
        for what, other in (("size", {"size": "Standard_D2ads_v6"}), ("region", {"region": "westus2"}), ("family", {"family": "x"}), ("texts", {"texts": "0" * 64}), ("none", None)):
            with self.subTest(what):
                cli, code = play("nothing", (), "section", before=lambda b, other=other: note(b.home, **other) if other else (b.home / "trial.json").unlink())
                self.assertEqual((2, None), (code, cli.state.get("made")))

        def broken(b: t.Bench) -> None:
            path = b.home / "trial.json"
            path.write_text(path.read_text(encoding="utf-8").replace('"slow": 10', '"slow": 11'), encoding="utf-8")
        self.assertEqual(2, play("nothing", (), "section", before=broken)[1], "its seal")

    def test_with_this_command_dead_the_two_other_ends_keep_their_times(self) -> None:
        """Killed right after the case went up, or right after the machine was asked for; nobody ever comes again."""
        whole, _ = play("nothing", (), "section")
        made = whole.events.index("deployment group create", [i for i, e in enumerate(whole.events) if e == "deployment group create"][3])
        sent = max(i for i, e in enumerate(whole.events) if e == "storage blob upload-batch")
        for world, slow, most in (("nothing", 10, 75 + 11), ("the clock is dead", 10, 75 + 26), ("the stop of Azure is dead", 10, 75 + 11), ("the program never runs", 10, 75 + 11)):
            for at in (made, sent):
                with self.subTest(world, at=at), unittest.mock.patch.dict(azure.FAULTS, {"off_minutes": slow, "solve_minutes": 999}):
                    cli, _ = play(world, (("section", (at, True)),), "")
                    self.assertGreater(cli.billed(), 5)
                    self.assertLessEqual(cli.billed(), most + 1)
        trial, _ = play("nothing", (), "trial")
        first, second = [i for i, e in enumerate(trial.events) if e == "deployment group create"][3::2][:2]
        for at, world, most in ((first, "nothing", 23), (first, "the clock is dead", 35 + 16), (second, "nothing", 28), (second, "the stop of Azure is dead", 35 + 11)):
            with self.subTest("trial", at=at, world=world), unittest.mock.patch.dict(azure.FAULTS, {"off_minutes": 10}):
                cli, _ = play(world, (("trial", (at, True)),), "")
                last = list(cli.state["billed"].values())[-1]
                self.assertTrue(5 < last <= most + 1, last)

    def test_a_result_waits_seven_days_and_no_longer(self) -> None:
        whole, _ = play("nothing", (), "section")
        kills = (("section", (max(i for i, e in enumerate(whole.events) if e == "storage blob upload-batch"), True)),)
        cli, code = play("nothing", kills, "fetch", away=timedelta(days=6, hours=20))
        self.assertEqual((0, True, True), (code, "MORE THAN SHOWN" in cli.b.said, cli.at_end["taken"]))   # the result is here; when the machine went off nobody saw   # type: ignore[attr-defined]
        cli, code = play("nothing", kills, "fetch", away=timedelta(days=7, hours=2))
        self.assertEqual((6, []), (code, breaks(cli, code, "nothing")))
        self.assertIn("NO RESULT", cli.b.said)

    def test_the_time_of_the_watch_is_on_the_screen_and_in_the_record(self) -> None:
        for kind, after in (("section", 75 + 30), ("trial", 55)):
            whole, _ = play("nothing", (), kind)
            at = [i for i, e in enumerate(whole.events) if e == "deployment group create"][3]
            cli, _ = play("both are dead", ((kind, (at, True)),), "")
            facts = json.loads(cli.disk["run.json"])   # type: ignore[attr-defined]
            asked = datetime.fromisoformat(facts["machines"]["cfdw-vm-1"]["asked"])
            self.assertEqual(timedelta(minutes=after), datetime.fromisoformat(facts["watchBy"]) - asked)
            self.assertIn(f"At {facts['watchBy']} the watch ends it by hand", cli.b.said)

    def test_what_azure_shows_otherwise_than_asked_stops_before_the_machine(self) -> None:
        app, rule = "properties.definition.", "securityRules."
        cases = [("resource show", "properties.state", "Disabled"), ("resource show", app + "triggers.Recurrence.recurrence.startTime", "2027-01-04T23:00:00Z"), ("resource show", app + "triggers.Recurrence.recurrence.interval", 50),
                 ("resource show", app + "actions.Deallocate.inputs.uri", "https://management.azure.com/x/powerOff"), ("resource show", app + "actions.Deallocate.inputs.method", "GET"), ("resource show", app + "actions.More", {"type": "Http"}),
                 ("resource show", app + "actions.Deallocate.inputs.authentication.type", "None"), ("resource show", app + "actions.Deallocate.runAfter.x", ["Failed"]), ("resource show", app + "actions.Deallocate.type", "Wait"),
                 ("network nsg show", rule + "+", {"name": "more", "access": "Allow"}), ("network nsg show", rule + "3.access", "Allow"), ("network nsg show", rule + "1.destinationAddressPrefix", "Internet"), ("network nsg show", rule + "2.priority", 50), ("network nsg show", rule + "2", None),
                 ("network vnet show", "subnets.0.defaultOutboundAccess", True), ("network vnet show", "subnets.0.networkSecurityGroup", None), ("network vnet show", "subnets.0.natGateway", {"id": "x"}), ("network vnet show", "subnets.0.routeTable", {"id": "x"}),
                 ("network vnet show", "virtualNetworkPeerings.+", {"id": "x"}), ("network private-endpoint show", "ipConfigurations.0.privateIPAddress", "10.77.0.69"), ("network private-endpoint show", "privateLinkServiceConnections.0.privateLinkServiceId", "x"),
                 ("network private-endpoint show", "privateLinkServiceConnections.0.privateLinkServiceConnectionState.status", "Pending"), ("role assignment list", "8", None), ("role assignment list", "7", None), ("role assignment list", "3.scope", f"/subscriptions/{NIL}/resourceGroups/cfdw-proof-000000000002"),
                 ("role assignment list", "+", {"principalType": "ServicePrincipal", "principalId": azure.CLOCK, "roleDefinitionId": "x/owner", "scope": f"/subscriptions/{NIL}/resourceGroups/cfdw-proof-000000000002"}),
                 ("storage account management-policy", "policy.rules.0.enabled", False), ("storage blob list", "0.properties.contentLength", 1), ("storage blob list", "0", None), ("provider show", "registrationState", "NotRegistered"), ("vm list-skus", "0.restrictions.+", {"type": "Location"}),
                 ("vm list-usage", "1.limit", "8"), ("vm list-usage", "0.currentValue", 60), ("vm image show", "hyperVGeneration", "V1"), ("vm image show", "name", "latest")]
        for call, way, other in cases:
            with self.subTest(call, at=way):
                self.stopped(call, bend(way, other), "made")

    def test_a_machine_that_is_otherwise_than_asked_gets_no_case_and_goes(self) -> None:
        for call, way, other in (("vm show", "networkProfile.networkInterfaces.+", {"id": "x"}), ("vm show", "resources", [{"name": "extension"}]), ("vm show", "identity.type", "SystemAssigned, UserAssigned"), ("vm show", "identity.userAssignedIdentities.x", {}), ("vm show", "tags.run", "x"),
                                 ("vm show", "hardwareProfile.vmSize", "Standard_D64"), ("network nic show", "enableIPForwarding", True), ("network nic show", "networkSecurityGroup.id", "x"), ("network nic show", "ipConfigurations.+", {"name": "two"}),
                                 ("network public-ip list", "0.sku.name", "Basic"), ("network public-ip list", "+", {"name": "x", "sku": {"name": "Standard"}}), ("network nic list-effective-nsg", "value.0.effectiveSecurityRules.+", {"name": "securityRules/open"}), ("network nic list-effective-nsg", "value.0.effectiveSecurityRules.0", None)):
            with self.subTest(call, at=way):
                cli = self.stopped(call, bend(way, other), "case_at")
                self.assertLess(cli.billed(), 25 if way == "tags.run" else 20)   # with another mark it is not ours to touch, and ends itself when no case comes

    def stopped(self, call: str, act: Any, never: str, every: Any = None) -> Cli:
        true = Cli.act

        def other(cli: Cli, words: list[str], env: Any) -> Any:
            said = true(cli, words, env)
            if every and not isinstance(said, t.Refused) and said:
                return every(" ".join(words), said)
            return act(said) if " ".join(words).startswith(call) and not isinstance(said, t.Refused) and said else said
        with unittest.mock.patch.object(Cli, "act", other):
            cli, code = play("nothing", (), "section")
        self.assertNotIn(code, (0,))
        self.assertIsNone(cli.state.get(never), cli.b.said)
        self.assertEqual([], [b for b in breaks(cli, code, "nothing")])
        return cli

    def test_a_trial_passes_only_on_the_log_of_this_machine_and_this_identity(self) -> None:
        who = "claims.http://schemas"
        for what, bent in (("another identity", lambda rows: [r | {"claims": {k: azure.APP for k in r["claims"]}, "caller": azure.APP} if r["caller"] == azure.CLOCK else r for r in rows]), ("another machine", lambda rows: [r | {"resourceId": r["resourceId"] + "9"} for r in rows]),
                           ("a time before it ran", lambda rows: [r | {"eventTimestamp": "2027-01-04T08:00:00Z"} if "deallocate" in r["operationName"]["value"] else r for r in rows]), ("no identity", lambda rows: [{k: v for k, v in r.items() if k not in ("claims", "caller")} for r in rows]),
                           ("another shape", lambda rows: [{"x": 1} for _ in rows])):
            with self.subTest(what, who=who):
                true = Cli.act

                def other(cli: Cli, words: list[str], env: Any, bent: Any = bent, true: Any = true) -> Any:
                    said = true(cli, words, env)
                    return bent(said) if words[:2] == ["monitor", "activity-log"] else said
                with unittest.mock.patch.object(Cli, "act", other):
                    cli, code = play("nothing", (), "trial")
                self.assertEqual((1, False, ["cfdw-vm-1"]), (code, cli.trial_note, cli.state["made"]), cli.b.said)   # type: ignore[attr-defined]

    def test_nothing_private_is_printed_or_kept(self) -> None:
        for kind in ("section", "trial"):
            cli, _ = play("nothing", (), kind)
            for text in (cli.b.said, *cli.disk.values()):   # type: ignore[attr-defined]
                for private in (NIL, t.OTHER, NAME, t.ADDRESS, azure.CLOCK, azure.APP, "0000-00000000000f", "cfdwstore0" if text == cli.b.said else NAME):
                    self.assertNotIn(private, text)

    def test_each_way_leaves_the_groups_of_the_other_alone_and_names_them(self) -> None:
        whole, _ = play("nothing", (), "section")
        at = max(i for i, e in enumerate(whole.events) if e == "storage blob upload-batch")
        with unittest.mock.patch.dict(NEXT, {"clean": ("clean", "--send", "--other")}):
            true = burst_run.main

            def batch(words: list[str], **rest: Any) -> int:
                if "--other" in words:
                    words = [w for w in words if w not in ("--other", "--way", "machine")] + ["--subscription", NAME]
                return true(words, **rest)
            with unittest.mock.patch.object(burst_run, "main", batch):
                cli, code = play("nothing", (("section", (at, True)),), "clean")
        self.assertEqual(5, code)
        self.assertIn("with --way machine", cli.b.said)
        self.assertIn("cfdw-proof-000000000002", cli.b.said)
        self.assertEqual([], [c for c, *_ in cli.heard if {"delete", "deallocate", "update"} & set(c[:4])])

    def test_the_command_line_is_refused_when_it_mixes_the_ways(self) -> None:
        batch = ["--subscription", "x", "--alert", "a@b.cd"]
        good = ["--folder", str(ROOT.parent / "none-such"), "--cap", "5", "--spent", "0", "--project", "p", "--bundle", "b"]
        for words in (["trial", *good, *batch], ["section", *good, *batch, "--size", "Standard_F16as_v7"], ["section", *good, "--alert", "a@b.cd"], ["section", *good, "--way", "machine", "--subscription", "x"], ["section", *good, "--way", "machine", "--alert", "a@b.cd"],
                      ["section", *good, "--way", "machine", "--cap", "0.54"], ["section", *good, "--way", "machine", "--send"], ["section", *good, "--way", "machine", "--size", "Standard_X"], ["section", *good, "--way", "machine", "--account-group", "cfdw-account-abc"],
                      ["section", *good, "--way", "machine", "--region", "westus2"]):
            with self.subTest(words[-2:]), contextlib.redirect_stderr(io.StringIO()), unittest.mock.patch.dict(os.environ, ASK), self.assertRaises(SystemExit):
                burst_run.parse(words)
        for missing in ASK:
            with self.subTest(missing), contextlib.redirect_stderr(io.StringIO()) as said, unittest.mock.patch.dict(os.environ, {k: v for k, v in ASK.items() if k != missing}), self.assertRaises(SystemExit):
                burst_run.parse(["section", *good, "--way", "machine"])
            self.assertIn(missing, said.getvalue())
        with unittest.mock.patch.object(burst_run, "in_repository", lambda path: False), unittest.mock.patch.dict(os.environ, ASK):
            self.assertEqual(("westus3", "Standard_F16as_v7"), (lambda a: (a.region, a.size))(burst_run.parse(["section", *good, "--way", "machine"])))
            self.assertEqual("westus2", burst_run.parse(["section", *good, *batch]).region)

    def test_the_login_key_is_a_well_formed_public_key_and_another_each_time(self) -> None:
        import base64
        one, two = machine_run.login_key(), machine_run.login_key()
        body = base64.b64decode(one.split()[1])
        self.assertEqual((b"ssh-rsa", b"\x01\x00\x01", 4 + 7 + 4 + 3 + 4 + 385), (body[4:11], body[15:18], len(body)))
        self.assertNotEqual(one, two)



# A fault in the engine, the world in which it must show, the first start and after which of its writes it was killed, the next start, the hours between, and what the table says of it.
CASE, MACHINE = ("storage blob upload-batch", -1), ("deployment group create", 3)
ENGINE_PLANTS: tuple[tuple[str, str, str, tuple[str, int] | None, str, timedelta, str], ...] = (
    ('        self.mark_group("here")', '        super().call("x", ("group", "delete", "--name", self.record["group"]), 2)', "nothing", None, "section", timedelta(0), "(d) `group delete` deletes"),
    ("        for name in filter(self.may_touch, names):   # asked to go off", "        for name in []:", "both are dead", CASE, "fetch", AWAY, "left on"),
    ('word == "deallocated" and found.sure', 'word in ("deallocated", "stopped")', "the product refuses, and it is powered off alone", None, "section", timedelta(0), "exit 6 with a machine that is on"),
    ("            return self.clock.now() > datetime.fromisoformat(self.record[\"end\"])", "            return False", "both are dead", CASE, "clean", AWAY, "left on"),
    ('        while self.command is not None and self.note_watch(name) != "running":', "        while False:", "the watch never sees it running", None, "section", timedelta(0), "the watch has not named"),
    ("        if not self.is_chosen:", "        if False:", "another subscription is the chosen one", None, "section", timedelta(0), "exit 0"),
    ("                on = on or bool(why) or name not in self.at_rest", "                on = on or bool(why)", "a deallocation is never done", CASE, "clean", AWAY, "-"),
    ("        if tests := self.negative_tests(job, name):", '        if tests := "":', "the internet is open", None, "trial", timedelta(0), "exit 0"),
    ('                (self.world.home / "trial.json").unlink()', "                pass", "both are dead", None, "trial", timedelta(0), "the note of the trial"),
    ("        self.by(start + timedelta(minutes=STEP_IN), unseen)", "        self.deadline = None", "both are dead", None, "trial", timedelta(0), "-"),
    ("            if (minutes := self.power(name).minutes) > ", "            if (minutes := 0) > ", "nothing", CASE, "fetch", AWAY, "-"),
    ("all(never not in row.values() for row in rows)", "True", "a machine of somebody is moved in", None, "section", timedelta(0), "(e)"),
    ('"*" if v == "0.0.0.0/0" else', '"*" if v in ("0.0.0.0/0", "::/0") else', "a closed rule for IPv6 alone stands before an open way in", None, "trial", timedelta(0), "exit 0"),
    ("        if highest > (most := ", "        if False and highest > (most := ", "the prices are twice as high", None, "trial", timedelta(0), "exit 0"),
    ('        self.by(in_time, "The case was not up', '        self.deadline = None and (in_time, "The case was not up', "the case does not go up, and both are dead", None, "section", timedelta(0), "the figure of the card is not kept"),
    ('a.kind, self.record["localRunId"], str(file)', 'a.kind, a.local_run or "-", str(file)', "a newer run here ended after the check", None, "section", timedelta(0), "exit 1"),
    ('        if sent["runKey"] != key:', "        if False:", "the run here has another case after the check", None, "section", timedelta(0), "not the one that was checked"),
    ('if off or said and {"ended", "stopped"} & said:', "if off:", "both are dead", None, "section", timedelta(0), "-"),
    ('        self.say(f"A COMPUTER MAY STILL BE ON: Azure', '        self.say(f"Azure', "another machine has its name later, and both are dead", None, "trial", timedelta(0), "no sentence"),
    ("        act = [*itertools.takewhile(", "        act = [] and [*itertools.takewhile(", "nothing", None, "section", timedelta(0), "-"),
    ('        if not self.reads(lambda: self.is_as_asked(name), looks=3, apart=10):\n            raise Stop(f"The machine is not as', '        if False:\n            raise Stop(f"The machine is not as', "nothing", None, "section", timedelta(0), "-"),
)

# The same for a fault in the judge.
JUDGE_PLANTS: tuple[tuple[str, str, str, tuple[str, int] | None, str, timedelta, str], ...] = (
    ('        whose = f"by', '        continue\n        whose = f"by', "somebody started it", None, "trial", timedelta(0), "exit 0"), ('        whose = f"by', '        continue\n        whose = f"by', "somebody deallocated it too", None, "trial", timedelta(0), "exit 0"),
    ('(done if a.status == "Succeeded" else began)', "done", "the log says failed", None, "trial", timedelta(0), "exit 0"), ("    if watched and not first:", "    watched = False\n    if watched and not first:", "the watch never sees it running", None, "trial", timedelta(0), "exit 0"),
    ("    if t.made is None or known.get(t.id) != t.made or", "    if", "nothing", None, "trial", timedelta(0), "-"),
)


class Hung(Exception):
    pass


class EnginePlants(unittest.TestCase):
    """That the table can see a fault of the engine: each one is planted alone, and a cell must turn red."""

    def test_each_planted_fault_turns_a_cell_red(self) -> None:
        for module, plants in ((machine_run, ENGINE_PLANTS), (observed, JUDGE_PLANTS)):
            source = Path(module.__file__).read_text(encoding="utf-8")
            for old, new, world, killed, kind, away, says in plants:
                if says == "-":
                    continue   # another cell or a test of Rules sees it; listed so that nobody plants it again
                with self.subTest(old.strip()[:80], world=world):
                    self.assertEqual(1, source.count(old), "the plant finds its place once")
                    kills: tuple[tuple[str, Kill], ...] = ()
                    if killed:
                        whole, _ = play(world, (), "section")
                        kills = (("section", ([i for i, e in enumerate(whole.events) if e == killed[0]][killed[1]], True)),)
                    self.assertEqual([], of_the_true_start(*play(world, kills, kind, away=away), world, kills, kind, away), "green without the plant")
                    bent = {n: types.ModuleType(n) for n in ("observed", "machine_run")}
                    with unittest.mock.patch.dict(sys.modules, bent), unittest.mock.patch.object(sys.modules[__name__], "HUNG", 3000):
                        for name, true in (("observed", observed), ("machine_run", machine_run)):
                            bent[name].__file__ = true.__file__
                            text = Path(true.__file__).read_text(encoding="utf-8")
                            exec(compile(text.replace(old, new) if true is module else text, true.__file__, "exec"), bent[name].__dict__)
                        red = of_the_true_start(*play(world, kills, kind, away=away), world, kills, kind, away)
                    print(f"PLANT {old.strip()[:70]!r} in '{world} / {kind}': {red}", file=sys.stderr)
                    self.assertTrue(any(says in text for text in red), f"no cell sees this fault as {says!r}: {red}")


class TheMachineTable(unittest.TestCase):
    """
    A section and a trial in each world; each of their kill points and the next start, at once and eight hours later; each call with each wrong answer, once and from then on; and what this computer wrote down,
    harmed one field at a time. Whatever it was: no result goes that is not here twice and taken; no more minutes are billed than were shown, also when nobody ever comes again; a machine that is on gives exit 5 and a sentence; what is
    left is named; and every command names our subscription.
    """

    def test_no_kill_and_no_single_fault_loses_a_result_or_leaves_a_machine_on(self) -> None:
        jobs = [(world, (), kind, f"{world} / {kind}", "") for world in WORLDS for kind in ("section", "trial")]
        jobs += [(world, (), kind, f"{world} / {kind}", "answers") for world, kind in (("nothing", "section"), ("nothing", "trial"), ("the reply to the creation is lost", "section"), ("no result", "section"), ("both are dead", "section"), ("no list names the result", "section"))]
        points = {}
        for kind in ("section", "trial"):
            left = states(kind)
            points[kind] = len(left)
            for kill, name in left.values():
                early = not play("nothing", ((kind, kill),), "")[0].state.get("made")   # with no machine yet, one next start gets the wrong answers, and the others the true ones
                for then in AFTER:
                    for how in ("answers", "answers, later", "record"):
                        if how != "answers" and then not in ("fetch", "clean") or then == "a new start" or early and then != "clean" or early and "later" in how:
                            how = ""
                        jobs.append(("nothing", ((kind, kill),), then, f"{kind} killed {name} / {then}, {how}", how))
        for world in ("a machine of somebody is moved in", "another machine has its name later", "it comes on again before its deletion", "the clock is dead", "the stop of Azure is dead", "both are dead", "it powers off in place of deallocating", "a deallocation is never done", "it comes on again late", "the creation goes on for 4 minutes", "no result", "no list names the result", "the product refuses"):
            for kind in ("section", "trial"):
                for kill, name in states(kind, world).values():
                    jobs += [(world, ((kind, kill),), then, f"{world}: {kind} killed {name} / {then}{how}", how) for then in ("fetch", "clean") for how in ("", ", later")]
        whole, _ = play("nothing", (), "section")
        running = (max(i for i, e in enumerate(whole.events) if e == "storage blob upload-batch"), True)
        for kind in ("fetch", "clean"):
            again, _ = play("nothing", (("section", running),), kind)
            for at, event in enumerate(again.events):
                jobs += [("nothing", (("section", running), (kind, (at, after))), last, f"killed after the case / {kind} killed {'after' if after else 'before'} write {at + 1} {event} / {last}", "") for after in (False, True) for last in AFTER]
        jobs = list(dict.fromkeys(jobs))
        part, of = (int(n) for n in os.environ.get("CFDW_AZ_PART", "1/1").split("/"))
        mine = jobs[part - 1::of]
        with concurrent.futures.ProcessPoolExecutor(min(5, os.cpu_count() or 1)) as pool:
            rows = list(pool.map(row, mine, chunksize=1))
        cells, red, reached = sum(r[0] for r in rows), [text for r in rows for text in r[1]], set().union(*(r[2] for r in rows))
        source = (AZURE / "machine_run.py").read_text(encoding="utf-8").splitlines()
        red += [f"the source | line {first} | no cell reaches this call: {source[first - 1].strip()[:90]}" for first, _ in sorted(SITES - reached) if of == 1]
        if show := os.environ.get("CFDW_AZ_TABLE"):
            Path(show).write_text("\n".join([f"{cells} cells, {len(red)} breaks, {len(SITES)} call sites, {len(reached)} reached, {len(jobs)} rows, states left by a kill: {points}", *red, *(f"reached {first}" for first, _ in sorted(reached) if of > 1)]) + "\n", encoding="utf-8", newline="\n")
        self.assertEqual([], red[:40], f"{len(red)} breaks in {cells} cells")


if __name__ == "__main__":
    unittest.main()
