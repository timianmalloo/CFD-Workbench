"""The way of burst_run.py with one plain virtual machine in place of Batch (docs/notes/azure-one-machine-run.md; `--way machine`).

Three ends leave the machine deallocated: its own clock (machine.py), a Logic App that is made before it (machine_end.json), and this command. `stopped` is no end: such a machine is billed.
This command deletes nothing in Azure, on no path (Ruling 459). At its end it names all that stands in the group and writes evidence.json beside the result; a person removes the group, with another program.
Whether a machine is off, a half passed and what stands there is judged in observed.py alone, on the list of all raw answers.

Exits. The result is at home (or the trial passed): 0; 3 outside a band; 7 and a machine may still be on. It is not: 1 no case was sent; 6 one stands in Azure, or can; 5 and a machine may still be on. 2 refused, 4 no room.

`trial` shows the first two ends, each alone, on two small machines, with no solve. Without its sealed note no solve starts. Everything that the two ways have in common is in burst_run.py.
"""
from __future__ import annotations

import base64
import contextlib
import functools
import hashlib
import itertools
import json
import math
import os
import re
import secrets
import shutil
from collections.abc import Callable, Iterator
from datetime import datetime, timedelta
from decimal import ROUND_CEILING, Decimal
from pathlib import Path
from typing import Any

import burst_run
import machine
import observed
from burst_run import AzError, Stop, Unknown, money, opened, sealed, stamp
from observed import Ours, Power, Seen

HERE = Path(__file__).resolve().parent
# The machine of the solve: its cores, the smallest one of its family for the trial, and the price of an hour of each in West US 3, read on 2027-01-01. Only a dry run uses these prices.
SIZES = {"Standard_F16as_v7": (16, "Standard_F2as_v7"), "Standard_D32ads_v6": (32, "Standard_D2ads_v6")}
DRY = {"Standard_F16as_v7": Decimal("1.093"), "Standard_F2as_v7": Decimal("0.137"), "Standard_D32ads_v6": Decimal("1.824"), "Standard_D2ads_v6": Decimal("0.114")}
# What stands beside the machine: service, product, meter, the place where the list names it (empty: the region), and its unit. The prices of 2027-01-01 are for a dry run, and for a run whose folder is lost.
PARTS = {"disk": ("Storage", "Premium SSD Managed Disks", "P10 LRS Disk", "", "1/Month"), "address": ("Virtual Network", "IP Addresses", "Standard IPv4 Static Public IP", "", "1 Hour"), "endpoint": ("Virtual Network", "Virtual Network Private Link", "Standard Private Endpoint", "Global", "1 Hour"),
         "through": ("Virtual Network", "Virtual Network Private Link", "Standard Data Processed - Ingress", "Global", "1 GB"), "out": ("Bandwidth", "Rtn Preference: MGN", "Standard Data Transfer Out", "", "1 GB"), "stored": ("Storage", "General Block Blob v2", "Hot LRS Data Stored", "", "1 GB/Month")}
DRY_PARTS = {"disk": Decimal("17.92"), "address": Decimal("0.005"), "endpoint": Decimal("0.01"), "through": Decimal("0.01"), "out": Decimal("0.087"), "stored": Decimal("0.0184")}
OTHER = {"trial": Decimal("0.05"), "section": Decimal("0.25"), "wing": Decimal("0.25")}   # storage and transfer, the least that is counted
# A wing's time limit follows from its case. Measured on 2027-01-02, run 4b71cb31 on Standard_F16as_v7: 48.2 s for a mesh of 4,826,688 cells, and 5,483.5 s for 900 steps, its parts cut and put together in it.
# The first hundred steps took 16.8 s each and the last ones 1.7 s: a wing that does not settle stays at the early rate, so the limit is counted with that one. assume: a step costs
# by its cells alone, and the same on Standard_D32ads_v6, where 16 processes solve too; the next runs measure both. Added is the time that the product keeps for the upload. Never above LONGEST, the longest whose highest
# cost is under our own ten dollars a wing (burst_run.MOST; the human's limit is 500 for M5, Ruling 479) on the first size, and never under SHORTEST, since the product starts no wing with less than an hour.
MESH_S, STEP_S, EARLY_S, RESERVE, SHORTEST, LONGEST = 48.2 / 4_826_688, 5483.5 / 900 / 4_826_688, 1683.51 / 100 / 4_826_688, 15, 90, 440
# Our own numbers, a quarter over what the card showed on 2027-01-01: above them a start is refused, whatever the shared cap leaves. A wing's is our cap of ten, since its time limit and with it its sum follow from the case.
OWN_CAP = {"Standard_F2as_v7": {"trial": Decimal("0.75")}, "Standard_F16as_v7": {"section": Decimal("3.47"), "wing": burst_run.MOST["wing"]}, "Standard_D2ads_v6": {"trial": Decimal("0.68")}, "Standard_D32ads_v6": {"section": Decimal("5.45"), "wing": burst_run.MOST["wing"]}}
SOLVE_GB = Decimal("2.5")                                    # bundle, case and the largest result
# Where the person puts what must stand on no command line, in no history of a shell and in no log.
LOCKED = "A folder with private values could not be deleted: another program holds it. Delete the folder `private` beside burst-runs.json by hand, or start this command again later."
ENV = {"subscription": "CFDW_AZURE_SUBSCRIPTION", "alert": "CFDW_ALERT_ADDRESS"}
SHARED = ("trial", "section")                                # both out of the one cap of the section
# Minutes. START: until the case is there. OFF: assume, the longest deallocation; the longer one that a trial measured takes its place. REPEAT: the answer, and one repeat. CALLS: of this command, each at its time limit.
START, OFF, REPEAT, CALLS = 15, 10, 10, 10
ROUNDS = 17                                                  # two rounds of this command at the two machines of a trial, each call at its time limit of 2 minutes: three looks and a deallocation; then the same once more, because the first was lost
WIPE = {"trial": 60, "section": 180, "wing": 180}            # ours: so long after the end of this command the group is counted as standing. By then a person has removed it
AGAIN, WATCH, CASE_BY, BEGAN_BY = 10, 30, 20, 35             # the Logic App and this command come so many minutes after the end, the watch so many; no case, no first word by then
TESTED, OTHER_END, STEP_IN, TRIAL_WATCH, MUST_BE_OFF, LOG = 12, 35, 30, 55, 28, 30   # of one half of the trial, counted from its t0; LOG is with the machine off: 20 minutes until the log must be whole, and ten to read it
ARM, RIGHTS, NO_DEPLOYMENT = 4, 10, 15                       # to arm the Logic App; until a new right holds (S4); assume: after that a deployment that is not found never was
SETUP, ARMING = 60, 20                                       # all that comes before the first machine, and all tries to arm the Logic App for one machine, are broken off then: disk, address and endpoint may bill
LIFE = timedelta(minutes=10)                                 # of the sign of life of the watch
PROVIDERS = ("Microsoft.Compute", "Microsoft.Logic", "Microsoft.Storage", "Microsoft.Network", "Microsoft.ManagedIdentity", "Microsoft.Consumption")
IMAGE, ADDRESS, APP = "Canonical:ubuntu-24_04-lts:server:latest", "10.77.0.68", "cfdw-end"
VMS = ("cfdw-vm-1", "cfdw-vm-2")
AT_REST = ("off", "gone")
NO_ROOM = ("SkuNotAvailable", "AllocationFailed", "ZonalAllocationFailed", "OverconstrainedAllocationRequest", "QuotaExceeded", "OperationNotAllowed")
CHECKS = ("public storage", "internet", "metadata as the solver", "platform as the solver", "write image", "write case")   # what machine.py tries in a trial, by its own names
NOTE = ("family", "size", "region", "texts", "slow", "at")
QUESTIONS = {"its power": "vm get-instance-view", "the watch": "watch-life.json"}   # where an answer came from, in the words of the evidence
PLACE = ("group", "mark", "subscription", "region", "way", "store", "kind", "minutes", "size", "slow", "started", "rate", "highestCost", "cap", "spent")
SENT = ("jobId", "runId", "sentAt")
ANY = "(not known)"                                            # the run of a line that names none


def check(a: Any, error: Callable[[str], None]) -> None:
    """What the command line must hold for this way."""
    for name, variable in ENV.items():   # taken out of the environment, so that no program that this command starts gets it
        if getattr(a, name) is not None:
            error(f"--{name} would stand in the list of processes and in the history of the shell. With --way machine it is read from the environment variable {variable}")
        setattr(a, name, os.environ.pop(variable, "").strip() or None)
        if getattr(a, name) is None and (name == "subscription" or a.kind not in ("fetch", "clean")):
            error(f"the environment variable {variable} is not set")
    if a.account_group is not None:
        error("--account-group belongs to Batch, and --way machine uses none")
    if a.even_unfetched or a.delete_leftovers:
        error("with --way machine nothing in Azure is deleted, so --even-unfetched and --delete-leftovers have no meaning. A person removes a group, with the program of the watch")
    if a.kind in ("fetch", "clean"):
        return
    if a.kind == "trial" and (a.foil or a.point):
        error("a trial solves nothing, so it takes no --foil and no --point")
    if a.foil and a.project or a.foil and not a.point or a.point and a.local_run:
        error("--foil stands in the place of --project and needs --point, and --point goes with no --local-run")
    if a.region not in (None, "westus3"):
        error("--way machine is designed and priced for westus3")
    a.size = a.size or next(iter(SIZES))
    if a.size not in SIZES:
        error("--size is one of " + ", ".join(SIZES))
    if a.cap is not None and a.cap.is_finite() and a.cap != a.cap.to_integral_value():
        error("--cap is a whole number of dollars with --way machine: the budget alert of Azure gets the same number")
    if a.send and not a.watch:
        error("--watch must be the file watch-life.json of the watch: no machine is made while nobody looks from outside")


def time_limit(cells: int, steps: int) -> tuple[int, int, int]:
    """Minutes for the solve of a wing with so many cells and at most so many steps, and how many steps fit in them: at the average rate that was measured, and at the early rate, which a wing that does not settle keeps."""
    asked = math.ceil((cells * (MESH_S + steps * EARLY_S) / 60 + RESERVE) / 10) * 10
    minutes = min(max(asked, SHORTEST), LONGEST)
    fits, slow = (min(steps, int(((minutes - RESERVE) * 60 / cells - MESH_S) / rate)) for rate in (STEP_S, EARLY_S))
    return minutes, fits, slow


def minutes_on(kind: str, slow: int = OFF, minutes: int | None = None) -> int:
    """How long machines can be on when two of the three ends fail: their own time, and until this command has ended them."""
    return 2 * (STEP_IN + AGAIN + slow + ROUNDS) if kind == "trial" else START + (minutes or burst_run.MINUTES[kind]) + AGAIN + REPEAT + slow + CALLS


def another(parts: dict[str, Decimal] = DRY_PARTS) -> Decimal:
    """An hour of the disk and the address of one machine. They stay when it is off."""
    return (parts["disk"] / 730 + parts["address"]).quantize(Decimal("0.00001"), ROUND_CEILING)


def beside(parts: dict[str, Decimal] = DRY_PARTS) -> Decimal:
    """An hour of disk, address and private endpoint."""
    return another(parts) + parts["endpoint"]


def other(kind: str, parts: dict[str, Decimal] = DRY_PARTS) -> Decimal:
    """Storage and transfer: all of it goes out, through the endpoint, and lies there until Azure deletes it."""
    return OTHER[kind] if kind == "trial" else max(OTHER[kind], money(SOLVE_GB * (parts["out"] + parts["through"] + parts["stored"] * burst_run.FILES_LIVE_DAYS / 30)))


def highest(kind: str, rate: Decimal, slow: int = OFF, parts: dict[str, Decimal] = DRY_PARTS, minutes: int | None = None) -> Decimal:
    """Every part at its price of the day, and for as long as it can stand. It is rounded up at the very end, and never down."""
    on = minutes_on(kind, slow, minutes)
    stands = on + SETUP + (2 * (ARMING + LOG) if kind == "trial" else ARMING) + WIPE[kind]
    second = on / 2 + ARMING + LOG + WIPE[kind] if kind == "trial" else 0   # minutes of the disk and the address of the second machine
    return money(rate * on / 60 + beside(parts) * stands / 60 + another(parts) * Decimal(second) / 60 + other(kind, parts))


def texts() -> str:
    """Of all that the trial proves, in one hash: the program of the machine and the three templates."""
    return hashlib.sha256("".join(burst_run.sha256(HERE / n) for n in ("machine.py", "machine.json", "machine_end.json", "machine_setup.json")).encode()).hexdigest()


def login_key() -> str:
    """A public key whose private half never was: a number of the right length that nobody has the factors of. Azure asks for a key when there is no password."""
    def part(body: bytes) -> bytes:
        return len(body).to_bytes(4) + body
    number = secrets.randbits(3072) | 1 << 3071 | 1
    return "ssh-rsa " + base64.b64encode(part(b"ssh-rsa") + part(b"\x01\x00\x01") + part(b"\x00" + number.to_bytes(384))).decode()


def flat(part: dict[str, Any]) -> dict[str, Any]:
    """A part of an answer with its `properties` lifted up: some commands of the CLI do it, and some do not."""
    return part | (part.get("properties") or {})


def short(value: Any) -> str:
    """A value as a person reads it: without the long way to a thing in Azure, and with our three fixed addresses in words, since every other address is hidden on the screen."""
    text = re.sub(r"/subscriptions/[^\s'\"]*/", "", str(sorted(value, key=str) if isinstance(value, (set, frozenset)) else value), flags=re.IGNORECASE)
    for place, words in ((ADDRESS, "(address of the storage)"), (machine.METADATA, "(metadata)"), (machine.PLATFORM, "(platform)")):
        text = re.sub(rf"(?<![\d.]){re.escape(place)}(?!\d)", words, text)
    return text[:400]


def differences(want: Any, have: Any, at: str = "") -> list[str]:
    """What an answer does not hold of all that a part of a template asks for, each in words. Names and words count in any size of letters, and the CLI lifts `properties` up. Things in a list are found by their name."""
    if isinstance(want, dict):
        if not isinstance(have, dict):
            return [f"{at}: not there"]
        have = have | (have.get("properties") or {})
        return [d for k, v in ({k: v for k, v in want.items() if k != "properties"} | want.get("properties", {})).items() for d in differences(v, have.get(k.lower()), f"{at} {k}".strip())]
    if isinstance(want, list):
        if not isinstance(have, list):
            return [f"{at}: not there"]
        named = {str(h.get("name")).lower(): h for h in have if isinstance(h, dict)}
        return [d for w in want for d in differences(w, named.get(w["name"].lower()), f"{at} {w['name']}".strip())] + ([f"{at or 'the list'}: {len(have)} things, asked for {len(want)}"] if len(have) != len(want) else [])
    same = want.lower() == have.lower() if isinstance(want, str) and isinstance(have, str) else want == have and type(want) is type(have)
    return [] if same else [f"{at}: {short(have)}, asked for {short(want)}"]


def meaning(rule: dict[str, Any]) -> tuple[Any, ...]:
    """What a rule of the network does, in the words of the template or of the rules that hold at a card, which write the same thing otherwise: `*` is `0.0.0.0/0`, `0-65535` or `All`, and `443` is `443-443`. `::/0` is no `*`: it says nothing of IPv4.
    That `0.0.0.0/0` covers all there is rests on a card that has IPv4 alone, which `is_as_asked` reads beside it."""
    facts = {k.lower(): v for k, v in rule.items()}

    def values(name: str) -> tuple[str, ...]:
        every = {str(v).lower() for v in [facts.get(name), *(facts.get(name + ("es" if name.endswith("prefix") else "s")) or [])] if v}
        if name.endswith("portrange"):
            every = {"*" if v == "0-65535" else v.partition("-")[0] if len(set(v.split("-"))) == 1 else v for v in every}
        else:
            every = {"*" if v == "0.0.0.0/0" else v.removesuffix("/32") for v in every}
        return ("*",) if "*" in every else tuple(sorted(every))
    protocol = str(facts.get("protocol")).lower()
    return str(facts.get("access")).lower(), str(facts.get("direction")).lower(), "*" if protocol == "all" else protocol, *(values(n) for n in ("sourceaddressprefix", "sourceportrange", "destinationaddressprefix", "destinationportrange"))


def holds_otherwise(want: list[dict[str, Any]], held: Any) -> list[str]:
    """What the rules that hold at a card let through that ours do not, in words; empty when they are as asked for. Azure gives them in parts (seen 2027-01-01: ours, and one with a closed rule for IPv6). One part at least holds all of
    ours; a rule more in it is closed, or stands behind our rule that closes that direction. Each other part holds closed rules alone."""
    ours, found, whole = {meaning(r) for r in want}, [], False
    closed = {d: ("deny", d, "*", *[("*",)] * 4) for d in ("inbound", "outbound")}

    def told(rule: tuple[Any, ...]) -> str:
        return f"{rule[0]} {rule[1]} {rule[2]} from {short(','.join(rule[3]))} {','.join(rule[4])} to {short(','.join(rule[5]))} {','.join(rule[6])}"
    for part in held if isinstance(held, list) else []:
        rows = part.get("effectivesecurityrules") if isinstance(part, dict) else None
        if not isinstance(rows, list) or not rows or not all(isinstance(r, dict) for r in rows):
            found.append("a part that shows no rule")
            continue
        there = [(meaning(r), r.get("priority")) for r in rows]
        if all(m[0] == "deny" for m, _ in there):
            continue
        ends = {d: min((p for m, p in there if m == rule and isinstance(p, int)), default=0) for d, rule in closed.items()}
        whole = whole or ours <= {m for m, _ in there}
        found += ["missing: " + told(r) for r in sorted(ours - {m for m, _ in there})]
        found += ["not asked for: " + told(m) for m, p in there if m not in ours and m[0] != "deny" and not (m[0] == "allow" and isinstance(p, int) and 0 < ends.get(m[1], 0) < p)]
    return found or ([] if whole else ["no part holds our rules"])


class Facts:
    """What nothing takes back: that a case was sent, what this run asked for and when, and what each request made. One sealed line for each, in a file beside the list of the runs that only grows:
    an older copy of a record undoes none of it. A line that cannot be read says that a case can have been sent: of each run that it names, or of every run when it names none."""

    def __init__(self, path: Path | None) -> None:
        self.path = path   # a dry run has none
        self.of: dict[str, dict[str, Any]] = {}
        try:
            text = path.read_text(encoding="utf-8", errors="replace") if path else ""
        except FileNotFoundError:
            text = ""
        except OSError:
            text = "not read"
        for line in filter(str.strip, text.splitlines()):
            try:
                self.take(opened(json.loads(line), ("group",)))
            except (ValueError, TypeError, AttributeError, Unknown):
                for group in re.findall(burst_run.PREFIX + "[0-9a-f]{12}", line) or [ANY]:
                    self.take({"group": group, "torn": True})

    def take(self, line: dict[str, Any]) -> None:
        mine = self.of.setdefault(line["group"], {})
        for key, value in line.items():
            mine[key] = value | mine.get(key, {}) if key in ("made", "machines", "requests") else value   # of a thing and of a machine the first word stands

    def add(self, group: str, **facts: Any) -> None:
        """On the disk before the act that rests on it, or that act does not take place."""
        line = {"group": group} | facts
        if self.path:
            burst_run.append(self.path, sealed(line))
        self.take(line)


class Late(Stop):
    """The one deadline of this part of a run is over. Nothing of the part is tried again, and the end of the machine follows at once."""


def read_record(folder: Path, made: dict[str, Any] | None) -> dict[str, Any]:
    """As burst_run.read_record, for a run of this way."""
    try:
        facts = opened(json.loads((folder / "run.json").read_text(encoding="utf-8")), PLACE)
        machines = facts.get("machines", {})
        if facts["way"] != "machine" or facts["store"] != "cfdwstore" + facts["group"].removeprefix(burst_run.PREFIX) or set(machines) - set(VMS) or machines and not (facts.get("end") and facts.get("watchBy")):
            raise Unknown
        if facts.get("jobId") or facts.get("sentAt"):
            opened(facts, SENT)
        if made and any(facts[k] != made[k] for k in ("group", "mark", "subscription")):
            raise Unknown
        for at in (*(facts.get(n) for n in ("started", "setupAt", "sentAt", "end", "watchBy")), *(m[k] for m in machines.values() for k in ("asked", "off"))):
            if at:
                datetime.fromisoformat(at)
        return facts
    except FileNotFoundError:
        raise
    except (OSError, ValueError, TypeError, AttributeError, KeyError):
        raise Unknown from None


class MachineRun(burst_run.Run):
    WAY = "machine"

    def __init__(self, args: Any, command: list[str] | None, proof: list[str], world: Any) -> None:
        super().__init__(args, command, proof, world)
        self.dry_state |= {"way": "machine", "accounts": [self.dry_state["accounts"][0] | {"isDefault": True}]}
        self.slow = OFF                         # minutes of a deallocation: the assumed ones, or the measured ones when they are more
        self.family = self.image = ""
        self.sign_in = ""
        self.who: dict[str, str] = {}           # the identity of each end, by its object id; on no disk
        self.seen_in: dict[str, list[Seen]] = {}   # of each group all that Azure said in this start
        self.ours_in: dict[str, Ours] = {}      # of each group what this run knows of its own
        self.answers = 0
        self.differs: list[str] = []            # what the last look found otherwise than it was asked for
        self.deadline: tuple[datetime, str] | None = None
        self.parts = DRY_PARTS
        self.is_chosen = False
        self.minutes = burst_run.MINUTES.get(args.kind, 0)   # of the solve; a wing's follows from its case
        self.ending: datetime | None = None     # since when this start ends the machines
        self.over_twice: dict[str, int] = {}    # how often in a row it was read that its creation is over and it is not there
        self.at_rest: set[str] = set()          # groups whose every machine this start read as off or gone
        self.named: set[str] = set()            # groups of which this start has said what stands in them
        self.passed = False

    @functools.cached_property
    def facts(self) -> Facts:
        return Facts(None if self.command is None else self.world.home / "burst-facts.jsonl")

    @property
    def machines(self) -> dict[str, dict[str, Any]]:
        return self.record.get("machines", {})

    def by(self, at: datetime, words: str) -> None:
        """From now on every wait and every call of this part of the run ends at this time, whatever is tried again in it. `words` say then what was not done."""
        self.deadline = at, words

    def left(self) -> float:
        """Seconds until the deadline."""
        if self.deadline is None:
            return math.inf
        at, words = self.deadline
        if (seconds := (at - self.clock.now()).total_seconds()) <= 0:
            raise Late(words)
        return seconds

    def call(self, step: str, words: tuple[str, ...], minutes: float) -> Any:
        """The one place where Azure is asked. Nothing that deletes goes out. A machine is deallocated only when the judge, on all that was heard until now, shows it to be ours; and each raw answer is written down before anybody reads it."""
        now = self.clock.now()
        self.dry_state["now"] = stamp(now)
        act = [*itertools.takewhile(lambda w: not w.startswith("-"), words)]
        if any(re.match("delete|remove|purge|rest$", w) for w in act):
            raise AzError(step, "NotAllowed", "")
        if words[:2] == ("vm", "deallocate") and not self.may_touch(words[words.index("--name") + 1]):
            raise AzError(step, "NotShownAsOurs", "")
        said, code = None, "NoAnswer"
        try:
            said = super().call(step, words, min(minutes, self.left() / 60))
            code = ""
            return said
        except AzError as e:
            code = e.code
            raise
        finally:
            self.answers += 1
            for group, found in observed.read(self.answers, now, self.clock.now(), words, said, code).items():
                self.seen_in.setdefault(group, []).extend(found)

    def pause(self, seconds: float) -> None:
        super().pause(min(seconds, self.left()))
        self.left()

    def all_as_asked(self, facts: dict[str, Callable[[], tuple[Any, Any]]]) -> bool:
        """Each fact alone, what Azure shows and what was asked for, so that one look names all that differs."""
        self.differs = []
        for what, pair in facts.items():
            try:
                have, want = pair()
                if have != want:
                    self.differs.append(f"{what}: {short(have)}, asked for {short(want)}")
            except (KeyError, TypeError, ValueError, AttributeError):
                self.differs.append(f"{what}: not there, or in another shape than the one that is known")
        return not self.differs

    def why(self) -> str:
        return " What differs: " + "; ".join(self.differs) + "." if self.differs else " It could not be read."

    @contextlib.contextmanager
    def given(self, name: str, facts: dict[str, Any]) -> Iterator[Path]:
        """A file of values for one command, in a folder that Windows opens to this person and to the administrators alone. It is deleted when the command is over; what a kill left, the next start deletes first."""
        folder = self.private_folder()
        if folder.exists():
            raise Stop(f"{LOCKED} So no new values are written, and nothing more is made.", 2)
        folder.mkdir(0o700, parents=True)
        try:
            path = folder / name
            path.write_text(json.dumps(facts), encoding="utf-8", newline="\n")
            yield path
        finally:
            self.private_folder()

    def private_folder(self) -> Path:
        """Its place, with nothing there. Another program can hold a file for a moment, so it is tried again; what stays is said, and it stops no recovery."""
        folder = self.world.home / ("private" if self.command is not None else "private-dry")
        for _ in range(5):
            shutil.rmtree(folder, ignore_errors=True)
            if not folder.exists():
                return folder
            self.clock.sleep(1)
        self.say("WARNING: " + LOCKED)
        return folder

    def note_machine(self, name: str, must: bool = False, **facts: Any) -> None:
        self.keep(must, machines=self.machines | {name: {"asked": None, "off": None, "creation": "asked"} | self.machines.get(name, {}) | facts})

    # -- what was seen, and what is judged of it in observed.py ------------------------------------------------------------------------------------------------

    def know(self) -> None:
        """What the record of this run says of its own, for all that is judged of its group from here on."""
        group, r = self.record["group"], self.record
        place = self.id_of("", "").removesuffix("/")
        self.ours_in[group] = Ours(place, r["mark"], {place + thing: datetime.fromisoformat(at) for thing, at in self.facts.of.get(group, {}).get("made", {}).items()}, {n: m.get("id", "") for n, m in self.machines.items()}, {n: datetime.fromisoformat(m["asked"]) for n, m in self.machines.items()}, r["store"])

    @property
    def heard(self) -> list[Seen]:
        return self.seen_in.setdefault(self.record["group"], [])

    @property
    def ours(self) -> Ours:
        self.know()
        return self.ours_in[self.record["group"]]

    def power(self, name: str) -> Power:
        return observed.power(self.heard, name, self.ours, self.clock.now())

    def may_touch(self, name: str) -> bool:
        return name in self.machines and observed.may_touch(self.heard, self.ours, name, self.clock.now())

    def note_watch(self, name: str) -> str:
        """What the watch shows of this machine now, beside what Azure says. That it saw it running stays in the record."""
        state, now = self.watch_says().get((self.record["group"], name), "not shown"), self.clock.now()
        self.answers += 1
        self.heard.append(Seen(self.answers, now, now, "the watch", name, state))
        if state == "running" and not self.machines[name].get("watchRan"):
            self.note_machine(name, watchRan=stamp(now))
        return state

    def settle(self, name: str) -> None:
        """The group is not in Azure any more: a person removed it. What nobody saw of its machines is said now, since nobody looks at it again."""
        if self.command is not None and (made := (self.fetched | self.marks()).get(name)):
            try:
                machines = self.read_record(Path(made["folder"]), made).get("machines", {})
            except (Unknown, FileNotFoundError):
                machines = {"": {"off": None}}
            if not all(m["off"] for m in machines.values()):
                self.say("MORE THAN SHOWN can have been billed: nobody saw every machine of this group go off. Look at the bill. Its group: ", name)
        super().settle(name)

    # -- before anything exists ----------------------------------------------------------------------------------------------------------------------------

    def find_subscription(self) -> None:
        """One question for the list, and of it one row is used; and one for that row alone, by its id, which must say the same. The name goes to no command: each later one has the id."""
        if self.private_folder().exists() and self.args.kind not in ("fetch", "clean"):
            raise Stop(LOCKED + " Nothing was made.", 2)
        rows = [a for a in self.az("Read the subscriptions", "account", "list", want=list) if a.get("name") == self.args.subscription and a.get("state") == "Enabled"]
        if len(rows) != 1:
            raise Stop(f"The sign-in on this computer shows {len(rows)} enabled subscriptions with the given name. There must be exactly one.", 2)
        if not all(isinstance(rows[0].get(k), str) and burst_run.GUID.fullmatch(rows[0][k]) for k in ("id", "tenantid")):
            raise Stop("The answer about the subscription holds no id.", 2)
        self.hide(rows[0]["id"], "(subscription)")
        again = self.az("Read the subscription once more", "account", "show", "--subscription", rows[0]["id"], want=dict)
        if any(again.get(k) != rows[0][k] for k in ("id", "tenantid", "name")):
            raise Stop("Two answers about the subscription differ.", 2)
        self.subscription, self.tenant, self.is_chosen = rows[0]["id"], self.hide(rows[0]["tenantid"], "(tenant)"), rows[0].get("isdefault") is True
        self.sign_in = str((again.get("user") or {}).get("name") or "")   # the log names a person so; it goes nowhere else
        if self.sign_in:
            self.hide(self.sign_in, "(sign-in)")
        self.say("Subscription: the one that you named.")

    def nothing_left(self) -> None:
        """No group of an earlier run stands. Nothing is deleted here, so one that stands refuses the start."""
        if left := self.still_there():
            marks = self.fetched | self.marks()
            for name in sorted(left.keys() - marks.keys()):
                self.not_known(name)
            raise Stop(f"{len(left)} group(s) of an earlier run stand in Azure, so nothing new was started. A person removes them first, with the program of the watch. A result that is not here yet comes with `fetch`.", 5)
        self.record, self.folder, self.bills = {}, Path(self.args.folder).absolute(), False   # what was recalled of earlier runs ends here
        self.times()

    def chosen(self) -> None:
        """Who is signed in is answered for the chosen subscription, and that question can name none. So it is asked only when the named one is the chosen one."""
        if not self.is_chosen:
            raise Stop("The subscription that you named is not the one that the Azure CLI has chosen, or it does not say so. This command changes no choice and asks no other subscription. Nothing was made.", 2)

    def ready(self) -> tuple[str, str]:
        a = self.args
        self.nothing_left()
        self.watch_looks("No machine is made while nobody looks from outside, so nothing was made.")
        for name in PROVIDERS:
            if self.az(f"Read whether {name} is on", "provider", "show", "--namespace", name, want=dict).get("registrationstate") != "Registered":
                raise Stop(f"{name} is not switched on in this subscription. Nothing was made. This command never switches one on: the Owner decides it (Ruling 446).", 2)
        self.chosen()
        person = self.hide(self.az("Read who is signed in", "ad", "signed-in-user", "show", want=dict)["id"], "(person)")
        cores = SIZES[a.size][0]
        for size in dict.fromkeys((a.size, self.size)):   # a trial for a machine that is not to be had would be money for nothing
            found = [s for s in self.az("Read the machines of the region", "vm", "list-skus", "--location", a.region, "--size", size, "--resource-type", "virtualMachines", want=list, minutes=5) if str(s.get("name")).lower() == size.lower()]
            if len(found) != 1 or found[0].get("restrictions"):
                raise Stop(f"Azure does not offer {size} here, or not to this subscription. Nothing was made. Try the other --size.", 4)
            if self.family not in ("", found[0]["family"]):
                raise Stop("The machine of the trial is of another family than the one of the solve. Nothing was made.", 2)
            self.family = found[0]["family"]
        free = {str(u["name"]["value"]).lower(): int(u["limit"]) - int(u["currentvalue"]) for u in self.az("Read the cores that are granted", "vm", "list-usage", "--location", a.region, want=list, minutes=5)}
        for name, what in ((self.family.lower(), "of this kind"), ("cores", "of all kinds")):
            if free.get(name, 0) < cores:
                raise Stop(f"Azure grants {max(0, free.get(name, 0))} free cores {what} here, and the solve needs {cores}. Nothing was made. Ask for more in the portal (Quotas, Compute), or try the other --size.", 4)
        image = self.az("Read the image", "vm", "image", "show", "--location", a.region, "--urn", IMAGE, want=dict, has="name")
        if not re.fullmatch(r"\d+\.\d+\.\d+", image["name"]) or str(image.get("hypervgeneration")).upper() != "V2" or str(image.get("architecture", "x64")).lower() != "x64":
            raise Stop("The image of Ubuntu 24.04 is not one of generation 2 with an exact version. Nothing was made.", 2)
        self.image = image["name"]
        if a.kind != "trial":
            self.slow = self.note_of_the_trial()
        return person, self.family

    @property
    def size(self) -> str:
        """The machine of this run: a trial takes the small one."""
        return SIZES[self.args.size][1] if self.args.kind == "trial" else self.args.size

    def note_of_the_trial(self) -> int:
        """Minutes of a deallocation by the trial that passed for this family, this region and these very texts."""
        if self.command is None:
            return OFF
        try:
            note = opened(json.loads((self.world.home / "trial.json").read_text(encoding="utf-8")), NOTE)
            fits = (note["family"], note["size"], note["region"], note["texts"]) == (self.family, SIZES[self.args.size][1], self.args.region, texts())
            slow = max(OFF, int(note["slow"]))
        except (OSError, ValueError, TypeError, Unknown):
            fits = False
        if not fits:
            raise Stop("There is no note of a passed trial for this kind of machine, this region and these very texts. Nothing was made. Run `trial` first.", 2)
        return slow

    def watch_says(self) -> dict[str, Any]:
        """What the watch saw last; empty when that is blind, older than 10 minutes, or cannot be read."""
        try:
            said = self.world.watch(Path(self.args.watch))
            age = self.clock.now() - datetime.fromisoformat(said["utc"])
            if said["blind"] is False and isinstance(said["machines"], list) and -burst_run.CLOCKS_APART <= age < LIFE:
                return {(m["group"], m["name"]): m["state"] for m in said["machines"]}  | {"": ""}
        except (OSError, ValueError, KeyError, TypeError):
            pass
        return {}

    def watch_looks(self, text: str) -> None:
        if self.command is not None and not self.watch_says():
            raise Stop("The watch gives no sign of life younger than 10 minutes, or it is blind. " + text, 2)

    def first_look(self) -> None:
        """`fetch` too looks at every machine of this computer first."""
        folder = self.folder
        self.still_there()
        self.record, self.folder, self.cleaning = self.read_record(folder), folder, False   # read again: that look can have found a machine that the record did not name

    def still_there(self) -> dict[str, dict[str, str]]:
        """And of each group its machines, before anything is waited for. One whose end is over, or cannot be read, is asked to go off at once."""
        left = super().still_there()
        marks = self.fetched | self.marks()
        for name in left:
            if not (made := marks.get(name)) or self.trouble(made):
                continue
            self.recall(made)
            sights = self.states()
            on = [n for n, state in sights.items() if state not in AT_REST]
            if not on and not any(m["creation"] == "asked" and sights[n] == "gone" for n, m in self.machines.items()):
                self.at_rest.add(name)
            elif on and self.is_over():
                self.say("The end of a machine is over, or cannot be read, and Azure does not show it as off. So it is ended now: ", name)
                self.ask_off(on)
        return left

    def never_sent(self) -> int:
        """Without a case there is no result, but a machine can be on all the same."""
        self.made = self.bills = True
        self.times()
        self.say("The record of this run names no case, or it was a trial. So there is no result to bring.")
        return self.leave(1, "none")

    def is_over(self) -> bool:
        try:
            return self.clock.now() > datetime.fromisoformat(self.record["end"])
        except (KeyError, ValueError, TypeError):
            return True

    def read_record(self, folder: Path, made: dict[str, Any] | None = None) -> dict[str, Any]:
        """And from the file that only grows what an older copy of the record does not know: its machines, their end, and the case."""
        facts = read_record(folder, made)
        more = self.facts.of.get(facts["group"], {})
        machines = {n: {"asked": at, "off": None, "creation": "asked"} for n, at in more.get("machines", {}).items()} | facts.get("machines", {})
        return {k: more[k] for k in ("end", "watchBy", *SENT) if k in more} | facts | ({"machines": machines} if machines else {})

    def times(self) -> None:
        self.ending, self.over_twice, self.node_on, self.node_off, self.deadline = None, {}, None, None, None
        self.slow = int(self.record.get("slow", self.slow))
        if self.machines:
            self.know()

    def recall(self, made: dict[str, Any]) -> None:
        """When the folder is gone, both machines that a run can have count as on since the group was made, at the highest price, and their end is over."""
        self.folder = Path(made["folder"])
        try:
            self.record = self.read_record(self.folder, made)
        except FileNotFoundError:
            self.record = {"group": made["group"], "mark": made["mark"], "subscription": made["subscription"], "store": "cfdwstore" + made["group"].removeprefix(burst_run.PREFIX), "kind": made.get("kind", "section"), "rate": str(max(DRY.values())),
                           "cap": made["cap"], "highestCost": made["cap"], "spent": "0", "setupAt": made["made"], "machines": {n: {"asked": made["made"], "off": None, "creation": "asked"} for n in VMS}}
            self.record |= {k: v for k, v in self.facts.of.get(made["group"], {}).items() if k in SENT}
        self.bills = True
        self.times()

    # -- what it can cost ------------------------------------------------------------------------------------------------------------------------------------

    def cost(self, rate: Decimal, last_way: bool = True) -> Decimal:
        return highest(self.args.kind, rate, self.slow, self.parts, self.minutes)

    @property
    def beside(self) -> Decimal:
        """An hour of disk, address and endpoint at the prices of this run."""
        return Decimal(self.record.get("beside") or beside(self.parts))

    @property
    def a_day(self) -> Decimal:
        """A day of all that stands once the machines are off."""
        return money(24 * (self.beside + max(0, len(self.machines) - 1) * Decimal(self.record.get("another") or another(self.parts))))

    def shared(self) -> Decimal:
        """What the trials and sections of this way have taken of the one cap that they share: what was counted at their end, or the highest cost."""
        return sum((Decimal(m.get("cost") or m["highestCost"]) for m in self.marks().values() if m.get("way") == self.WAY and m.get("kind") in SHARED), Decimal(0))

    def counted_before(self) -> Decimal:
        """What every run of this way took that this computer wrote down: what was counted at its end, or its highest cost."""
        return sum((Decimal(m.get("cost") or m["highestCost"]) for m in self.marks().values() if m.get("way") == self.WAY and m.get("highestCost")), Decimal(0))

    def consent(self, rate: Decimal, highest: Decimal) -> None:
        a, on = self.args, minutes_on(self.args.kind, self.slow, self.minutes)
        self.say(f"Run: {'a trial of two machines, one after the other, with no solve' if a.kind == 'trial' else 'one ' + a.kind}. Region: {a.region}. Machine: {self.size}, at ${rate} an hour" + (" (the price of 2027-01-01; a dry run reads none)." if self.command is None else f", {self.world.prices.when()}."))
        self.say((f"Each machine ends {TESTED} minutes after its start, by one end that is tested alone; the other end comes at minute {OTHER_END}, this command at {STEP_IN}. In a trial a machine that gets no case does not end itself for that." if a.kind == "trial" else
                  f"Time limit of the solve: {self.minutes} minutes, and {START} for the start. Then the machine deallocates itself; {AGAIN} minutes later the stop of Azure and this command ask for it."))
        self.say(f"Billed for {on} minutes at most, when any two of the three ends fail and Azure needs at most {self.slow} minutes to deallocate. Nobody promises that, and with Azure's sign-in or Resource Manager down there is no bound.")
        self.say(f"HIGHEST COST: ${highest}. Our cap for this run: ${a.cap}. Spent before, estimated: ${a.spent}. Every part is counted at its price of today" + (" (a dry run: of 2027-01-01)" if self.command is None else "") + f"; disk, address and endpoint together ${self.beside} an hour.")
        self.say(f"This command deletes nothing in Azure. When it is over the group stands, with its machine off, at about ${self.a_day + (money(24 * another(self.parts)) if a.kind == 'trial' else 0)} a day, until a person removes it; {WIPE[a.kind]} minutes of that are in the highest cost. A result is deleted by Azure {burst_run.FILES_LIVE_DAYS} days after it was written.")
        self.say(f"If the clock inside, the stop of Azure and this command all fail, the machine goes on and costs ${money(rate * 24)} a day more, without end. Then only the watch or a person ends it: in the portal, Stop the machine, or delete its group.")
        self.say("What Azure keeps of you: the mail address in the budget alert and your object id in three rights, until the group is gone; the name and address of your sign-in in its Activity Log, for 90 days. Nothing here can take that back.")
        if highest > (most := OWN_CAP[self.size][a.kind]):
            raise Stop(f"This could cost ${highest}, and above ${most} a {a.kind} does not start, whatever the cap is. Nothing was made.", 2)
        if a.spent < (known := self.counted_before()):
            raise Stop(f"--spent says ${a.spent}, and the runs that this computer wrote down took ${known}. Give the sum of the ledger, which is never less. Nothing was made.", 2)
        taken = self.shared() if a.kind in SHARED else Decimal(0)
        if taken + highest > burst_run.MOST["section"] and a.kind in SHARED:
            raise Stop(f"Trial and section share ${burst_run.MOST['section']}. ${taken} of it is taken, and this could cost ${highest}. Nothing was made.", 2)
        if highest > a.cap:
            raise Stop("The highest cost is over the cap. Nothing was made.", 2)
        if a.spent >= burst_run.STOP_AT or a.spent + highest > burst_run.ALL_RUNS:
            raise Stop(f"The sum of all runs would pass its limit (nothing new at ${burst_run.STOP_AT}, ${burst_run.ALL_RUNS} in all). Nothing was made.", 2)
        if self.command is None:
            return
        if a.approve is not None:
            if a.approve != f"{a.kind}:{a.cap}":
                raise Stop("--approve does not name this run and this cap. Nothing was made.", 2)
            self.say(f"Approved on the command line: {a.kind}, cap ${a.cap}.")
        elif self.world.ask(f"To start it, type the highest cost ({highest}): ").strip() != str(highest):
            raise Stop("The amount was not typed. Nothing was made.", 2)

    # -- the run -------------------------------------------------------------------------------------------------------------------------------------------

    def go(self) -> int:
        a = self.args
        digest, found = "", {"localRunId": "none", "runKey": ""}
        if a.kind != "trial":
            digest = burst_run.check_bundle(Path(a.bundle))
            found = self.product("check", a.foil or a.project, a.kind, "none" if a.point else a.local_run or "-", *(a.point or []))
            self.say(f"Case: {'a drawing, whose result is COMPARED WITH NOTHING' if a.point else f'the {a.kind} run of this computer'} at {found['speedMs']:g} m/s and {found['angleDeg']:g} deg; {found['files']} files, {found['bytes']} bytes to send.")
            if a.kind == "wing" and found.get("cells"):
                self.minutes, fits, slow = time_limit(found["cells"], found["maxSteps"])
                self.say(f"Mesh: {found['cells']} cells, made here to count them. {found.get('foilClass') or 'class not known'}; its cells lean by {found.get('outerLeanDeg') or 0:.1f} degrees at the outer edge and {found.get('cornerLeanDeg') or 0:.1f} at the corner of the tip.")
                self.say(f"The solve has {self.minutes} minutes: that holds about {slow} of at most {found['maxSteps']} steps at the rate of the first steps, which a wing that does not settle keeps, and {fits} at the average rate of the proof wing (both measured on 2027-01-02)." + ("" if slow == found["maxSteps"] else " A solve that has not converged by then is ended, and its last written fields come home."))
        self.find_subscription()
        person, _ = self.ready()
        rate = DRY[self.size] if self.command is None else self.world.price(a.region, self.size)
        self.parts = DRY_PARTS if self.command is None else self.world.parts(a.region, PARTS)
        most = self.cost(rate)
        self.check_clock()
        self.consent(rate, most)
        mark, short = secrets.token_hex(16), secrets.token_hex(6)
        group = burst_run.PREFIX + short
        if self.az("Look whether the name is free", "group", "exists", "--name", group, want=bool):
            raise Stop("A group with the new name exists already. Nothing was made. Start again.", 2)
        Path(a.folder).mkdir(parents=True, exist_ok=True)
        self.keep(group=group, mark=mark, subscription=self.here(mark), region=a.region, way=self.WAY, store="cfdwstore" + short, kind=a.kind, minutes=self.minutes, size=self.size, slow=self.slow, another=str(another(self.parts)),
                  started=stamp(self.clock.now()), rate=str(rate), beside=str(beside(self.parts)), other=str(other(a.kind, self.parts)), highestCost=str(most), cap=str(a.cap), spent=str(a.spent), localRunId=found["localRunId"],
                  point=a.point, runKey=found["runKey"], cells=found.get("cells"), maxSteps=found.get("maxSteps"))
        self.write_mark(way=self.WAY, kind=a.kind, highestCost=str(most))
        self.hide_names()
        code, stopped = 1, False
        self.made = True
        try:
            self.by(self.clock.now() + timedelta(minutes=SETUP), f"The setup was not ready in {SETUP} minutes, so no machine is made.")
            self.set_up(person, "", digest)
            if a.kind == "trial":
                self.trial()
            else:
                self.solve(digest, most, found["runKey"])
        except Stop as e:
            code = 4 if e.code == 4 else 1
            self.say("STOPPED: " + str(e))
        except KeyboardInterrupt:
            stopped = True
            self.say("STOPPED by you.")
        except Exception as e:
            self.fault(e)
        return self.end(0 if self.passed else code, stopped)

    def end(self, code: int, stopped: bool) -> int:
        self.deadline = None   # what ends the machine has times of its own, and waits behind nothing that is tried again
        return super().end(code, stopped)

    def hide_names(self) -> None:
        self.hide(self.record["group"], "(group)")
        self.hide(self.record["store"], "(storage account)")

    def set_up(self, person: str, family: str, digest: str) -> None:
        group, store = self.record["group"], self.record["store"]
        self.say("1. The group, and in it all but the machine: network, storage, two identities, the stop of Azure, and the budget alert. About 10 minutes.")
        self.az("Make the group", "group", "create", "--name", group, "--location", self.args.region, "--tags", burst_run.TAG, "run=" + self.record["mark"], "result=none", "way=" + self.WAY)
        if not self.reads(lambda: self.is_ours(group, self.record["mark"]) and self.tags_of(group).get("result") == "none"):
            raise Stop("The group does not say that it carries the mark of this run, so nothing is put into it. An empty group costs nothing.")
        self.bills = True
        self.keep(setupAt=stamp(self.clock.now()))
        self.deploy("machine_setup", {"storageAccount": store, "person": person, "alertAddress": self.args.alert, "budget": int(self.args.cap), "budgetStart": self.clock.now().strftime("%Y-%m-01")})
        self.set_stop(VMS[0], self.clock.now() + timedelta(days=1))   # a time that will be changed: made now, so that its right is old enough when it counts
        rights = self.clock.now()
        wrong = []   # all of them are looked at, so that one start teaches all that differs
        for true, what in ((lambda: self.rights_are_as_asked(person), "exactly the eight rights that the setup asks for"), (self.files_expire, f"the rule that deletes the files after {burst_run.FILES_LIVE_DAYS} days"),
                           (self.network_is_closed, "exactly the rules of the network, and the one way to the storage")):
            self.differs = []
            if not self.reads(true, **burst_run.SLOW):
                wrong.append(f"Azure does not show {what}.{self.why()}")
        if wrong:
            raise Stop(" ".join(wrong) + " So no machine is made.")
        if digest:
            self.say("2. The solver goes up. New roles can take some minutes to hold, so a refusal is tried again for a while.")
            self.upload("image", self.args.bundle, "bundle")
            if not self.reads(self.bundle_is_there):
                raise Stop("The storage does not show every file of the solver in its size, so no machine is made.")
        wait = rights + timedelta(minutes=RIGHTS) - self.clock.now()
        if wait > timedelta(0):
            self.say(f"The rights of the two identities can need {RIGHTS} minutes until they hold. So it waits; no machine is on yet.")
            self.pause(wait.total_seconds())

    def deploy(self, name: str, values: dict[str, Any], template: str = "", minutes: float = 45) -> None:
        """No value of a run stands on the command line. The request is written down before it goes out. What it made is written down right after it, also when its answer was lost: later nothing becomes ours any more."""
        self.facts.add(self.record["group"], requests={name: stamp(self.clock.now())})
        try:
            self.ask_for(name, values, template or name, minutes)
        except AzError:
            self.note_made(name, 2)
            raise
        self.note_made(name, 5)

    def ask_for(self, name: str, values: dict[str, Any], template: str, minutes: float) -> None:
        with self.given(f"{name}.json", {"$schema": "https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#", "contentVersion": "1.0.0.0", "parameters": {k: {"value": v} for k, v in values.items()}}) as file:
            self.az(f"Make the {template}", "deployment", "group", "create", "--resource-group", self.record["group"], "--name", name, "--template-file", str(HERE / f"{template}.json"), "--parameters", str(file), minutes=minutes)

    def note_made(self, name: str, looks: int) -> None:
        """What this request made, each thing by its id and by the time at which Azure made it, into the file that only grows. What these looks do not show is later named as a thing with no recorded request."""
        def shown() -> bool:
            self.az("List all that stands in the group", "resource", "list", "--resource-group", self.record["group"], want=list)
            return its <= observed.things(self.heard, self.ours).keys()
        its = observed.makes(self.ours, name).keys()
        if not its <= self.ours.things.keys():
            self.reads(shown, looks=looks, apart=10)
        ours = self.ours
        if new := {thing.removeprefix(ours.place): at.isoformat() for thing, at in observed.things(self.heard, ours).items() if thing not in ours.things}:
            self.facts.add(self.record["group"], made=new)

    def set_stop(self, name: str, at: datetime) -> bool:
        """The stop of Azure, for this machine and from this time on. True when Azure shows it so."""
        self.deploy("machine_end", {"machine": name, "from": stamp(at)})
        return self.reads(lambda: self.stop_is_set(name, at))

    def stop_is_set(self, name: str, at: datetime) -> bool:
        said = self.az("Read the stop of Azure", "resource", "show", "--resource-group", self.record["group"], "--resource-type", "Microsoft.Logic/workflows", "--name", APP, "--api-version", "2019-05-01", want=dict)["properties"]
        works = said["definition"]
        trigger, action = lambda: works["triggers"]["recurrence"]["recurrence"], lambda: works["actions"]["deallocate"]
        return self.all_as_asked({"its state": lambda: (said["state"], "Enabled"), "its triggers and actions": lambda: ([*works["triggers"], *works["actions"]], ["recurrence", "deallocate"]), "the kind of its action": lambda: (action()["type"], "Http"),
                             "what its action waits for": lambda: (action().get("runafter") or {}, {}), "how often it comes": lambda: ((trigger()["frequency"], trigger()["interval"]), ("Minute", 5)),
                             "its first time": lambda: (stamp(datetime.fromisoformat(trigger()["starttime"])), stamp(at)), "its method": lambda: (action()["inputs"]["method"], "POST"),
                             "its sign-in": lambda: (action()["inputs"]["authentication"]["type"], "ManagedServiceIdentity"), "its address": lambda: (action()["inputs"]["uri"].lower(), f"https://management.azure.com{self.id_of(name)}/deallocate?api-version=2025-04-01")})

    def id_of(self, name: str, kind: str = "Microsoft.Compute/virtualMachines") -> str:
        return f"/subscriptions/{self.subscription}/resourceGroups/{self.record['group']}/providers/{kind}/{name}".lower()

    def rights_are_as_asked(self, person: str) -> bool:
        """Eight and no more. What each identity may do also says which of the two it is."""
        named = {k: burst_run.GUID.findall(v)[0] for k, v in json.loads((HERE / "machine_setup.json").read_text(encoding="utf-8"))["variables"].items()}
        group, store = f"/subscriptions/{self.subscription}/resourcegroups/{self.record['group']}".lower(), self.id_of(self.record["store"], "Microsoft.Storage/storageAccounts") + "/blobservices/default/containers/"
        found = [(r["principaltype"], r["principalid"], r["roledefinitionid"].lower().rpartition("/")[2], r["scope"].lower()) for r in self.az("Read the rights in the group", "role", "assignment", "list", "--all", "--fill-principal-name", "false", want=list, minutes=5)
                 if (r["scope"].lower() + "/").startswith(group + "/")]
        node = {who for kind, who, _, at in found if kind == "ServicePrincipal" and at.startswith(store)}
        app = {who for kind, who, _, _ in found if kind == "ServicePrincipal"} - node
        if len(node) != 1 or len(app) != 1 or not all(node | app):
            self.differs = [f"{len(found)} rights in the group; of {len(node)} identities at the storage and of {len(app)} at the group alone, asked for 1 and 1"]
            return False
        self.who = {"clock": self.hide(min(node), "(identity of the machine)"), "app": self.hide(min(app), "(identity of the stop)"), "person": person, "sign-in": self.sign_in}
        reader, writer, power = named["blobReader"], named["blobContributor"], named["power"]
        want = sorted([*(("ServicePrincipal", self.who["clock"], role, store + at) for at, role in (("image", reader), ("case", reader), ("out", writer))), *(("User", person, role, store + at) for at, role in (("image", writer), ("case", writer), ("out", reader))),
                        *(("ServicePrincipal", who, power, group) for who in (self.who["clock"], self.who["app"]))])
        called = {role: name for name, role in named.items()}
        said = [f"{word} {short([(kind, called.get(role, 'another role'), at.rpartition('/')[2] if at.startswith(store) else 'another place' if at != group else 'the group') for kind, _, role, at in rows])}"
                for word, rows in (("missing", [w for w in want if w not in found]), ("not asked for", [f for f in found if f not in want])) if rows]
        self.differs = said or ([] if sorted(found) == want else ["a right stands there twice"])
        return not self.differs

    def network_is_closed(self) -> bool:
        """The rules both ways are those of the template and no others; the subnet has them, and no way out of its own; the storage of this run is at its one address."""
        group, want = self.record["group"], json.loads((HERE / "machine_setup.json").read_text(encoding="utf-8"))["resources"]
        rules = next(r for r in want if r["type"].endswith("/networkSecurityGroups"))["properties"]["securityRules"]
        held = self.az("Read the rules of the network", "network", "nsg", "show", "--name", "cfdw-nodes", "--resource-group", group, want=dict)
        net = self.az("Read the network", "network", "vnet", "show", "--name", "cfdw-net", "--resource-group", group, want=dict)
        way = self.az("Read the way to the storage", "network", "private-endpoint", "show", "--name", "cfdw-blob", "--resource-group", group, want=dict)
        nodes = flat(next((s for s in net.get("subnets") or [] if s["name"] == "nodes"), {}))

        def only(part: str) -> dict[str, Any]:
            (one,) = way[part]
            return flat(one)
        return self.all_as_asked({"the rules": lambda: (differences(rules, held["securityrules"]), []), "the subnets": lambda: (len(net["subnets"]), 2), "peerings": lambda: (len(net.get("virtualnetworkpeerings") or []), 0), "the way out of its own": lambda: (nodes["defaultoutboundaccess"], False),
                             "a gateway and a route table": lambda: ((bool(nodes.get("natgateway")), bool(nodes.get("routetable"))), (False, False)), "the rules of the subnet": lambda: (nodes["networksecuritygroup"]["id"].lower(), self.id_of("cfdw-nodes", "Microsoft.Network/networkSecurityGroups")),
                             "the address of the storage": lambda: (only("ipconfigurations")["privateipaddress"], ADDRESS), "the storage at that address": lambda: (only("privatelinkserviceconnections")["privatelinkserviceid"].lower(), self.id_of(self.record["store"], "Microsoft.Storage/storageAccounts")),
                             "the state of that link": lambda: (only("privatelinkserviceconnections")["privatelinkserviceconnectionstate"]["status"], "Approved")})

    def bundle_is_there(self) -> bool:
        """Every file by its name and its size. Its hash the machine checks itself."""
        root = Path(self.args.bundle)
        there = {str(f["name"]): int(f["properties"]["contentlength"]) for f in self.az("List the files of the solver", "storage", "blob", "list", "--auth-mode", "login", "--account-name", self.record["store"], "--container-name", "image", "--num-results", "*", want=list)} if self.command is not None else None
        return there is None or there == {"bundle/" + p.relative_to(root).as_posix(): p.stat().st_size for p in root.rglob("*") if p.is_file()}

    def arm(self, name: str, clock: int, app: int) -> tuple[datetime, datetime]:
        """The stop of Azure is set for `app` minutes after t0 and shows it; then t0 comes, and not sooner. Gives t0 and the end by the clock of the machine, `clock` minutes after it."""
        self.by(self.clock.now() + timedelta(minutes=ARMING), f"The stop of Azure was not set for the machine in {ARMING} minutes, so no machine is made.")
        for _ in range(3):
            self.check_clock()
            start = self.clock.now().replace(microsecond=0) + timedelta(minutes=ARM)
            ready = self.set_stop(name, start + timedelta(minutes=app))
            if ready and self.clock.now() <= start:
                self.watch_looks("No machine is made.")
                self.pause((start - self.clock.now()).total_seconds())
                return start, start + timedelta(minutes=clock)
        raise Stop(f"Azure does not show the stop of the machine as it was asked for, or not in time.{self.why() if self.differs else ''} So no machine is made.")

    def create(self, name: str, start: datetime, over: datetime, watch: datetime, values: dict[str, str], results: list[str]) -> None:
        """One request makes the machine. All that a later start needs to end it stands on the disk before."""
        text = machine.machine_text(values, results)
        given = {"machine": name, "size": self.size, "image": self.image, "text": base64.b64encode(text.encode()).decode(), "loginKey": login_key(), "mark": self.record["mark"]}
        self.keep(end=stamp(over), watchBy=stamp(watch), image=self.image, machines=self.machines | {name: {"asked": stamp(start), "off": None, "creation": "asked"}})
        self.facts.add(self.record["group"], machines={name: stamp(start)}, end=stamp(over), watchBy=stamp(watch))
        self.ending, self.node_off = None, None
        self.say(f"The machine is asked for now. It ends by itself at {values['end']}. At {stamp(watch)} the watch ends it by hand, if nothing else did.")
        failed = ""
        try:
            self.deploy(name, given, "machine", 10)
        except AzError as e:
            failed = next((c for c in NO_ROOM if f"code {c}" in self.told(e.text)), e.code)   # the code that says why stands behind a general one
            self.say(f"{e}. It is looked for by its name, and not asked for again.")
        if failed in NO_ROOM:   # part of it can be there all the same, and the end looks for it
            raise Stop(f"Azure has no room or no cores for the machine now ({failed}). Try the other --size, or later.", 4)
        while True:   # until the deadline of this part
            self.sights()
            if self.may_touch(name):
                self.note_machine(name, creation="there")
                return
            if observed.is_another(self.heard, self.ours, name):
                raise Stop("Another machine has the name of ours. It is not touched, and no case is sent.")
            if self.power(name).gone and self.settled(name):
                raise Stop("Azure did not make the machine" + (f" ({failed})" if failed else "") + ". Its creation is over, and it is not there.")
            self.pause(burst_run.POLL_S)

    def settled(self, name: str) -> bool:
        """Of a machine that is not there: whether none can come any more. Its creation is over, or never was, in two looks."""
        facts = self.machines.get(name)
        if not facts or facts["creation"] != "asked":
            return True
        over = False
        try:
            state = self.az("Look at the creation of the machine", "deployment", "group", "show", "--resource-group", self.record["group"], "--name", name, want=dict)["properties"]["provisioningstate"]
            over = state in ("Succeeded", "Failed", "Canceled")
            if not over:
                self.say("The creation of the machine still goes on. It is broken off.")
                self.az("Break off the creation", "deployment", "group", "cancel", "--resource-group", self.record["group"], "--name", name)
        except AzError as e:
            over = e.code in ("DeploymentNotFound", "ResourceGroupNotFound") and self.clock.now() - datetime.fromisoformat(facts["asked"]) > timedelta(minutes=NO_DEPLOYMENT)
        except (KeyError, TypeError):
            pass
        self.over_twice[name] = self.over_twice.get(name, 0) + 1 if over else 0
        if self.over_twice[name] < 2:
            return False
        self.note_machine(name, creation="none")
        return True

    def is_as_asked(self, name: str) -> bool:
        """One card, one Standard address, one identity, no extension, and on the card no rules but ours. Anything else is not what was asked for, and the machine is ended."""
        group, net = self.record["group"], "Microsoft.Network/"
        self.differs = []
        vm = self.az("Look at what was made", "vm", "show", "--name", name, "--resource-group", group, want=dict)
        nic = self.az("Look at its card", "network", "nic", "show", "--name", name + "-nic", "--resource-group", group, want=dict)
        addresses = {a["name"]: a["sku"]["name"] for a in self.az("Look at the addresses", "network", "public-ip", "list", "--resource-group", group, want=list)}
        want = [r["properties"] for t in json.loads((HERE / "machine_setup.json").read_text(encoding="utf-8"))["resources"] if t["type"].endswith("/networkSecurityGroups") for r in t["properties"]["securityRules"]]
        held = self.az("Read the rules that hold at the card", "network", "nic", "list-effective-nsg", "--name", name + "-nic", "--resource-group", group)
        held = held.get("value") if isinstance(held, dict) else held
        return self.all_as_asked({
            "the mark and the id in both answers": lambda: (self.may_touch(name), True), "the mark": lambda: (vm["tags"].get("run") == self.record["mark"], True), "the size": lambda: (vm["hardwareprofile"]["vmsize"].lower(), self.size.lower()), "extensions": lambda: (len(vm.get("resources") or []), 0),
            "the cards": lambda: ([c["id"].lower() for c in vm["networkprofile"]["networkinterfaces"]], [self.id_of(name + "-nic", net + "networkInterfaces")]), "the kind of its identity": lambda: (vm["identity"]["type"], "UserAssigned"),
            "its identities": lambda: ([k.lower() for k in vm["identity"]["userassignedidentities"]], [self.id_of("cfdw-node", "Microsoft.ManagedIdentity/userAssignedIdentities")]), "forwarding": lambda: (nic["enableipforwarding"], False),
            "the rules of the card": lambda: (nic["networksecuritygroup"]["id"].lower(), self.id_of("cfdw-nodes", net + "networkSecurityGroups")), "the addresses of the card": lambda: ([flat(p)["publicipaddress"]["id"].lower() for p in nic["ipconfigurations"]], [self.id_of(name + "-ip", net + "publicIPAddresses")]),
            "the version of its addresses": lambda: ({flat(p)["privateipaddressversion"] for p in nic["ipconfigurations"]}, {"IPv4"}),
            "the kind of its address": lambda: (addresses.get(name + "-ip"), "Standard"), "other addresses": lambda: (set(addresses) - {n + "-ip" for n in self.machines}, set()),
            "the rules that hold at the card": lambda: (holds_otherwise(want, held), [])})

    def sights(self) -> dict[str, str]:
        """Asks the two questions about the machines of this run once. Gives the word of Azure for the power of each that showed itself as ours, `gone` when it is not found by its name, and nothing when that was not read."""
        since, words = self.answers, {}
        with contextlib.suppress(AzError):
            self.az("List the machines", "vm", "list", "--resource-group", self.record["group"])
        for s in [s for s in self.heard if s.n > since and s.what in VMS and s.what not in self.machines and s.run == self.record["mark"]]:   # the record is older than its machine: it counts from the start of the run, and its end is over
            at = self.record.get("started") or self.record["setupAt"]
            self.keep(False, **{"end": at, "watchBy": at} | {k: self.record[k] for k in ("end", "watchBy") if self.record.get(k)})
            self.note_machine(s.what, asked=at)
        for name in self.machines:
            with contextlib.suppress(AzError):
                self.az("Look at the machine", "vm", "get-instance-view", "--name", name, "--resource-group", self.record["group"])
        for name, m in self.machines.items():
            last, off = observed.last(self.heard, "its power", name), self.power(name)
            words[name] = last.state if last and last.n > since and (last.state == "gone" or self.may_touch(name)) else ""
            facts = {"id": own} if (own := observed.own_ids(self.heard, self.ours).get(name)) and not m.get("id") and self.record.get("way") else {}   # with its folder lost there is no record that could take it, and it holds for this start alone
            if bool(off.since) != bool(m["off"]) or bool(off.gone) != bool(m.get("gone")):
                facts |= {"off": stamp(off.since) if off.since else None, "gone": bool(off.gone)}
            if off.ran and not m.get("ran"):
                facts |= {"ran": stamp(off.ran.at)}
            if facts:
                self.note_machine(name, **facts)
        return words

    def states(self) -> dict[str, str]:
        """Each machine now: `gone` and `off` when that is proven, `on` when Azure shows it otherwise, and `silent` when its power was not read, or is not that of ours. One look that shows it off is no proof, so there is a second one."""
        words = self.sights()
        if any(w in ("deallocated", "gone") and not self.is_proven(n, w) for n, w in words.items()):
            self.pause(10)
            words = self.sights()
        return {n: ("gone" if w == "gone" else "off") if self.is_proven(n, w) else "on" if w and w not in ("gone", "no power") else "silent" for n, w in words.items()}

    def is_proven(self, name: str, word: str) -> bool:
        found = self.power(name)
        return bool(found.gone) if word == "gone" else word == "deallocated" and found.sure

    # -- the solve -----------------------------------------------------------------------------------------------------------------------------------------

    def solve(self, digest: str, most: Decimal, key: str) -> None:
        a, folder, name = self.args, self.folder, VMS[0]
        terms = {"subscriptionId": self.subscription, "region": a.region, "resourceGroup": self.record["group"], "batchAccount": "cfdwbatch" + self.record["store"].removeprefix("cfdwstore"), "storageAccount": self.record["store"], "poolId": "cfdw",
                                                "vmSize": self.size, "vmFamily": self.family, "cores": SIZES[a.size][0], "timeLimitMinutes": self.record["minutes"], "hourlyRate": float(self.record["rate"]), "otherCosts": float(self.record["other"]), "limit": float(a.cap)}
        with self.given("terms.json", terms) as file:
            sent = self.product("prepare", a.foil or a.project, a.kind, self.record["localRunId"], str(file), str(folder), *(a.point or []))   # the very run that was checked, and not the last one of now
        if sent["runKey"] != key:
            raise Stop("The run of this computer that the result would be compared with is not the one that was checked: its case is another one now. So no machine is made.")
        if Decimal(str(sent["highestCost"])) > most:
            raise Stop("The product counts a higher cost than the one that was approved, so no machine is made.")
        job, case = sent["jobId"], folder / "send" / "case"
        names = [Path(f["filePattern"]).name for f in json.loads((folder / "send" / "job.json").read_text(encoding="utf-8"))["jobManagerTask"]["outputFiles"]]
        (folder / "send" / "job.json").unlink()   # it holds ids, and nothing reads it any more
        last = folder / "send" / "last" / job   # the list of the case goes up after all its files: the machine takes it as the sign that the case is whole
        last.mkdir(parents=True)
        (case / job / "request.json").replace(last / "request.json")
        self.keep(job=job)
        self.say("3. The machine.")
        start, over = self.arm(name, START + self.record["minutes"], START + self.record["minutes"] + AGAIN)
        in_time = start + timedelta(minutes=START)   # every wait from here to the last file of the case, all in one
        self.by(in_time, "The machine was not ready in time, or it is not known whether Azure makes it. It gets no case, and it is ended.")
        self.create(name, start, over, over + timedelta(minutes=WATCH), {"kind": "solve", "mark": self.record["mark"], "store": self.record["store"], "address": ADDRESS, "job": job, "bundle": digest, "request": burst_run.sha256(last / "request.json"), "end": stamp(over),
                                                                        "caseBy": stamp(start + timedelta(minutes=CASE_BY))}, [*(n for n in names if n != "result.json"), "result.json"])
        if not self.reads(lambda: self.is_as_asked(name), looks=3, apart=10):
            raise Stop(f"The machine is not as it was asked for, or that could not be read.{self.why()} So it gets no case, and it is ended.")
        self.say("4. The case goes up as soon as the watch has seen the machine running.")
        self.by(in_time, "The watch did not see the machine running in time, so it gets no case, and it is ended.")
        while self.command is not None and self.note_watch(name) != "running":
            self.pause(30)
        self.by(in_time, "The case was not up in time: the time limit of the solve would end after the machine. It gets no whole case, and it is ended.")
        # From here on a result may stand in Azure that is nowhere else. The group says so to a person; what counts is the word on the disk, before the case is whole.
        self.mark_group("pending")
        self.upload("case", str(case), None)
        self.left()
        facts = {"jobId": job, "runId": sent["runId"], "sentAt": stamp(self.clock.now())}   # before the case is whole, or it does not go
        self.facts.add(self.record["group"], **facts)
        self.keep(**facts)
        self.upload("case", str(folder / "send" / "last"), None)

    def mark_group(self, word: str) -> None:
        with contextlib.suppress(AzError):
            self.az("Mark the group", "group", "update", "--name", self.record["group"], "--set", "tags.result=" + word)

    def say_it_is_here(self) -> None:
        self.mark_group("here")

    def words(self, job: str) -> set[str]:
        """How far the machine was, by its own words."""
        return {str(f.get("name")).rpartition("/")[2] for f in self.az("Read how far the machine is", "storage", "blob", "list", "--auth-mode", "login", "--account-name", self.record["store"], "--container-name", "out", "--prefix", f"words/{job}/", want=list)}

    def wait(self) -> str:
        """As `watch_it`, and no answer that hangs makes it longer."""
        try:
            return self.watch_it()
        except Late as e:
            return str(e)
        finally:
            self.deadline = None

    def watch_it(self) -> str:
        """Until the machine is off, or says that it has ended. Then the answer is empty; else why it is not waited for any more. `stopped` is billed, so that ends the wait too."""
        job, name, over = self.record["jobId"], VMS[0], datetime.fromisoformat(self.record["end"])
        last, asked, until = "", datetime.fromisoformat(self.machines[name]["asked"]), over + timedelta(minutes=AGAIN)
        self.by(until, "The end of the machine is over.")
        self.left()
        self.say(f"5. It is waited for until {stamp(until)} at most. Then this command ends the machine itself.")
        while True:
            state, said = self.sights().get(name, ""), None
            off = self.is_proven(name, state)
            with contextlib.suppress(AzError):
                said = self.words(job)
            line = f"machine {state or 'not read'}; {', '.join(sorted(said)) or 'no word yet' if said is not None else 'its words were not read'}"
            if line != last:
                self.say(line)
                last = line
            if off or said and {"ended", "stopped"} & said:
                return ""
            if state == "stopped":
                return "The machine is stopped and not deallocated, so it bills."
            if said is not None and "began" not in said and self.clock.now() > asked + timedelta(minutes=BEGAN_BY):
                return f"The machine gave no first word in {BEGAN_BY} minutes."
            self.pause(10 if state in ("deallocated", "gone") else burst_run.POLL_S)

    # -- the trial -----------------------------------------------------------------------------------------------------------------------------------------

    def trial(self) -> None:
        """Two machines, one after the other. Of each the one end is tested at minute 12, and the other one comes at minute 35, so that it ends the machine also when this command is gone."""
        with contextlib.suppress(FileNotFoundError):
            if self.command is not None:
                (self.world.home / "trial.json").unlink()   # a trial that began makes the note of an earlier one void
        took = [self.half(VMS[0], "clock", TESTED, OTHER_END), self.half(VMS[1], "app", OTHER_END, TESTED)]
        if set(self.states().values()) != {"off"} or self.came_on():
            raise Stop("A machine came on again after its half, or it is not shown that both are off. So the trial has not passed.")
        slow = max(OFF, *took)
        self.passed = True
        if self.command is not None:
            burst_run.write(self.world.home / "trial.json", sealed({"family": self.family, "size": self.size, "region": self.args.region, "texts": texts(), "slow": slow, "at": stamp(self.clock.now())}))
        self.say(f"PASSED: each of the two ends deallocated its machine alone, in {took[0]} and {took[1]} minutes. The sums count with {slow}. The note is sealed for {self.args.size} in {self.args.region}.")

    def came_on(self) -> bool:
        return any(self.power(n).again for n in self.machines)

    def half(self, name: str, tested: str, clock: int, app: int) -> int:
        """Gives the minutes of the deallocation. Whatever is not seen as the page asks for fails the trial for good."""
        what = {"clock": "the clock inside the machine", "app": "the stop of Azure"}[tested]
        self.say(f"{'2' if tested == 'clock' else '3'}. Half {1 if tested == 'clock' else 2}: {what}, alone.")
        job = "cfdw-trial" + name[-1]
        start, end = self.arm(name, clock, app)
        unseen = f"HALF FAILED: the machine was not seen as running, with an id of its own, and then as deallocated until {stamp(start + timedelta(minutes=STEP_IN))}. So this command ends it, and the trial has shown nothing."
        self.by(start + timedelta(minutes=STEP_IN), unseen)
        self.create(name, start, start + timedelta(minutes=STEP_IN), start + timedelta(minutes=TRIAL_WATCH), {"kind": "trial", "mark": self.record["mark"], "store": self.record["store"], "address": ADDRESS, "job": job, "end": stamp(end)}, [])
        if not self.reads(lambda: self.is_as_asked(name), looks=3, apart=10):
            raise Stop(f"HALF FAILED: the machine is not as it was asked for, or that could not be read.{self.why()} It is ended.")
        off_by, due = start + timedelta(minutes=MUST_BE_OFF), end if tested == "clock" else start + timedelta(minutes=app)

        def judged() -> observed.Half:
            found = observed.half(self.heard, name, self.ours, tested, self.who, off_by, due, self.command is not None, self.clock.now())
            if on := [n for n in self.machines if self.power(n).again]:   # the one of the first half stays there, off, and can come on in the second
                self.ask_off(on)
                raise Stop(f"HALF FAILED: {', '.join(on)}: the machine came on again after it was off.")
            if found.final:
                raise Stop(f"HALF FAILED: {found.why}.")
            return found
        while not self.power(name).sure:
            state = self.sights().get(name, "")
            self.note_watch(name)
            if state == "gone" and self.power(name).gone:
                raise Stop(unseen)
            judged()
            if not self.power(name).sure:
                self.pause(10 if state == "deallocated" else 30)
        self.say(f"Seen as running, and then twice as deallocated ({stamp(self.power(name).since or start)}).")
        self.by(start + timedelta(minutes=STEP_IN + AGAIN + self.slow), "HALF FAILED: what the machine tried, or the word of the watch, did not come in time. The machine is off.")
        if tests := self.negative_tests(job, name):
            raise Stop("HALF FAILED: " + tests)
        while self.command is not None and "the watch" in judged().why:
            self.pause(30)
            self.sights()
            self.note_watch(name)
        judged()
        self.deadline = None
        whole = (self.power(name).since or self.clock.now()) + observed.LATE
        self.say(f"The machine stays there, off. The log of Azure must say who did it. It comes up to {observed.LATE.seconds // 60} minutes late, so it is read from {stamp(whole)} on.")
        until = self.clock.now() + timedelta(minutes=LOG)
        while True:
            self.sights()
            self.note_watch(name)
            if (early := (whole - self.clock.now()).total_seconds()) < 0:
                with contextlib.suppress(AzError):
                    self.az("Read the log of Azure", "monitor", "activity-log", "list", "--resource-id", self.id_of(name), "--start-time", stamp(start - timedelta(hours=1)), "--max-events", "500", minutes=2)
            found = judged()
            if found.took is not None:
                break
            if self.clock.now() + timedelta(minutes=1) > until:
                raise Stop(f"HALF FAILED: {found.why}.")
            self.pause(min(120, early + 1) if early >= 0 else 10 if not found.why or "late enough" in found.why else 60)
        self.say(f"{what[0].upper()}{what[1:]} did it, and no other hand. Shown by: {observed.told(self.heard, found.proof)}.")
        self.say(f"Half {1 if tested == 'clock' else 2} passed.")
        return found.took

    def negative_tests(self, job: str, name: str) -> str:
        """Empty when this machine of this run said of every one that it was refused. An answer that does not carry the mark and the name, and exactly the tests that were asked for, proves nothing."""
        file, stopped = self.folder / "checked.raw", ""
        for look in range(10):
            word = ("checked", "stopped")[look % 2]   # the second one is there when its setup failed, and says why
            with contextlib.suppress(AzError, OSError, ValueError):
                self.az("Bring what the machine tried", "storage", "blob", "download", "--auth-mode", "login", "--account-name", self.record["store"], "--container-name", "out", "--name", f"words/{job}/{word}", "--file", str(file), "--overwrite", "true", "--no-progress", minutes=2)
                text = file.read_text(encoding="utf-8")
                if word == "stopped":
                    stopped = short(re.sub(r"[^\w .,:-]", "?", text))
                else:
                    tests = self.from_machine(text, name).get("tests")
                    if isinstance(tests, dict) and tests.keys() == set(CHECKS):
                        open_ones, unknown = [k for k, v in tests.items() if v is False], [k for k, v in tests.items() if not isinstance(v, bool)]
                        return " ".join(f"{words}: {', '.join(found)}." for words, found in (("what must be refused was not refused", open_ones), ("it cannot be told whether it was refused", unknown)) if found)
            file.unlink(missing_ok=True)
            if stopped:
                break
            self.pause(15)
        if stopped:
            return f"the machine stopped its own setup: {stopped}."
        return "the machine did not say what came of its six negative tests, with the mark of this run, its name and theirs."

    def from_machine(self, text: str, name: str) -> dict[str, Any]:
        """The word of this machine of this run; nothing when it does not carry both."""
        said = json.loads(text)
        return said if isinstance(said, dict) and (said.get("mark"), said.get("machine")) == (self.record["mark"], name) else {}

    # -- the end -------------------------------------------------------------------------------------------------------------------------------------------

    def whole_end(self) -> timedelta:
        return timedelta(minutes=REPEAT + self.slow + CALLS)

    def verify(self) -> None:
        """`wait` begins with the end that stands in the record, and a later start goes through first_look: there is no more to read."""

    def stop_work(self) -> None:
        """The machine is ended in `fetch`, and that ends its work."""

    def ask_off(self, names: list[str]) -> None:
        """Only machines that showed the mark of this run and its id in the last two answers. The group is not asked as well: that costs minutes while the machine bills, and proves less."""
        for name in filter(self.may_touch, names):   # asked to go off
            with contextlib.suppress(AzError):
                self.az("Deallocate the machine", "vm", "deallocate", "--name", name, "--resource-group", self.record["group"], "--no-wait", minutes=2)

    def push(self) -> str:
        """One round: looks, and asks for what is still to be done. `gone`, or `off` when one still stands there; `on`: Azure shows one that is neither; `silent`: that was not read."""
        states = self.states()
        self.ending = self.ending or self.clock.now()
        on = [n for n, s in states.items() if s not in AT_REST]
        if all([self.settled(n) for n, s in states.items() if s == "gone"]) and not on:
            self.note_off(states)
            return "off" if "off" in states.values() else "gone"
        self.ask_off([n for n in on if not ((said := observed.last(self.heard, "its power", n)) and said.state == "deallocating")])   # that one goes off already, and one more request would stand in its log
        self.node_off = None
        self.at_rest.discard(self.record["group"])
        return "on" if "on" in states.values() else "silent"

    def note_off(self, states: dict[str, str]) -> None:
        self.at_rest.add(self.record["group"])
        if self.node_off is None:
            self.node_off = self.clock.now()
            self.say("No machine of this run is on: " + ("it is not found by its name, twice, and the list does not name it." if set(states.values()) <= {"gone"} else "Azure says twice that it is deallocated."))

    def end_computer(self, total: timedelta) -> str:
        """`gone` or `off` when that was read, else `on` or `silent` once `total` is over. It deallocates, and nothing more."""
        if not self.machines:
            since = self.answers
            self.sights()   # it can find one that the record does not know
            if not self.machines:
                none = any(s.n > since and (s.state == "no group" or s.by == "vm list" and not s.what and s.state == "whole") for s in self.heard)
                if none:
                    self.at_rest.add(self.record["group"])
                return "gone" if none else "silent"
        end, how = self.clock.now() + total, "silent"
        self.by(end, "")
        try:
            if (how := self.push()) not in AT_REST:
                self.say(f"The machine is ended. It is tried until {stamp(end)}.")
            while how not in AT_REST:
                self.pause(burst_run.POLL_S)
                how = self.push()
        except Late:
            pass
        finally:
            self.deadline = None
        return how

    def fetch(self) -> str:
        """As in burst_run, but a machine that does not go off keeps no result from coming: it is asked again and again, and the result is brought beside that."""
        until = self.clock.now() + timedelta(hours=burst_run.KEEP_HOURS)
        if self.end_computer(self.whole_end()) not in AT_REST:
            self.may_be_on()
        self.say(f"6. The result comes back. With no answer it is tried again until {stamp(until)}.")
        empty, bad, tries, last = 0, 0, 0, ""
        while self.clock.now() <= until:
            try:
                off = self.push() in AT_REST
                tries += off
                problem = self.bring(everything=empty > 0, minutes=min(60, 15 * tries) if off else 5)   # a file that stalls does not keep this command from a machine that may be on, or come on again
                if problem is None:
                    empty = empty + 1 if off else 0
                    if self.command is None:
                        return "none"
                    if empty == 2:
                        self.say("NO RESULT: the machine is off, and twice after that the lists of Azure named no file of this run.")
                        return "kept"
                elif not problem:
                    return self.take()
                else:
                    bad += off
                    if bad == 3:
                        self.say(f"NO GOOD RESULT: Azure was read three times, and {problem}.")
                        return "kept"
            except AzError as e:
                if last != e.code:
                    self.say(f"The result does not come now ({e.code}). It is tried again.")
                    last = e.code
            except OSError as e:
                self.say(f"This computer could not store the result ({type(e).__name__}).")
                return "kept"
            self.pause(burst_run.POLL_S)
        self.say(f"The result did not come in {burst_run.KEEP_HOURS} hours.")
        return "kept"

    def is_foreign(self, group: str, mark: str) -> bool:
        """Another mark on a group of ours ends nothing and settles nothing: it stays open, and a person looks at it."""
        return False

    def may_be_on(self) -> None:
        rate = Decimal(self.record["rate"])
        self.say(f"A COMPUTER MAY STILL BE ON: Azure was not read as saying that it is off. It costs ${rate} an hour, ${money(rate * 24)} a day. Let the watch deallocate it by hand now (`watch_vm.py off`), and run `clean` or `fetch` again. Its group: ", self.record["group"])

    def close(self, code: int, result: str) -> int:
        return self.leave(code, result)

    def stay(self) -> int:
        self.say(f"KEPT: a result of this run stands, or can stand, in Azure. It was not taken here. Azure deletes its files {burst_run.FILES_LIVE_DAYS} days after they were written. To bring it: `fetch --way machine` with the same --folder.")
        return self.leave(6, "kept")

    def compare(self) -> int:
        return 3 if super().compare() else 0

    def leave(self, code: int, result: str) -> int:
        """The end of every start that looked at this group: its machines are off, all that stands there is named, and the evidence is written. Nothing is deleted. Gives the exit."""
        self.cleaning = True
        group, tried = self.record["group"], self.clock.now() - self.ending if self.ending else timedelta(0)
        how = self.end_computer(max(self.whole_end() - tried, timedelta(minutes=5)))   # what was tried already in this start is not tried again for as long
        if self.args.folder:
            self.sweep()
        if self.command is None:
            self.say("DRY RUN: nothing was sent, nothing was made, and nothing was spent.")
            return 0
        self.named.add(group)
        absent = False
        with contextlib.suppress(AzError):
            absent = self.is_absent(group)
        if absent:
            self.gone = self.clock.now()
            self.settle(group)
            self.say("No group of this run stands in Azure.")
        else:
            case = self.case_there()
            found = self.name_things()
            how = self.end_computer(timedelta(minutes=5))   # once more after the last list: a slow one let time pass, and a machine can have come on
            self.write_evidence(case, found)
            if case["files"] and code == 1 and result == "none" and not self.record.get("sentAt"):
                code = 6
                self.say("A case stands in the storage, and the record of this run names none. So a result can stand there too.")
        if self.passed and self.came_on():
            self.passed, code = False, 1
            (self.world.home / "trial.json").unlink(missing_ok=True)
            self.say("NOT PASSED: a machine came on again after its half.")
        if self.args.kind != "clean":
            self.count()
        if result == "here":
            for name in ("azure-places.dat", "azure-places.lock"):   # the store holds the ids of the setup, encrypted, and the row stands in the project now
                with contextlib.suppress(OSError):
                    (self.folder / name).unlink(missing_ok=True)
            code = self.compare()
        for name in self.machines:
            if (minutes := self.power(name).minutes) > (shown := minutes_on(self.record["kind"], self.slow, self.record.get("minutes")) / (2 if self.record["kind"] == "trial" else 1)):
                self.say(f"MORE THAN SHOWN: a machine was not proven off for {minutes:.0f} minutes after its request, and {shown:.0f} were shown. It can have billed for as long as that: look at the bill.")
        if how not in AT_REST:
            self.may_be_on()
            return 7 if code in (0, 3) else 5
        return code

    def case_there(self) -> dict[str, Any]:
        """Whether files of a case stand in the storage, as Azure answers it: `files` is None when that was not read."""
        files, answer = None, "storage blob list"
        with contextlib.suppress(AzError):
            files = len(self.az("Look whether a case stands there", "storage", "blob", "list", "--auth-mode", "login", "--account-name", self.record["store"], "--container-name", "case", want=list))
        return {"files": files, "at": stamp(self.clock.now()), "answer": answer}

    def name_things(self) -> tuple[Seen, list[tuple[observed.Thing, str]]] | None:
        """Says all that stands in the group, each thing with the recorded request that made it, and what it costs. Of a thing that no request of this run made only the kind is said: its name can hold anything."""
        def read() -> bool:
            self.az("List all that stands in the group", "resource", "list", "--resource-group", self.record["group"], want=list)
            return observed.listing(self.heard, self.ours) is not None
        found = observed.listing(self.heard, self.ours) if self.reads(read) else None
        if not found:
            self.say("What stands in the group could not be read.")
        else:
            self.say(f"What stands in the group, {len(found[1])} things:")
            for t, request in found[1]:
                kind, name = t.id.rpartition("/")[0].rpartition("providers/")[2], t.id.rpartition("/")[2]
                self.say(f"   {name} ({kind}), made {stamp(t.made)} by our request {request}" if t.made and request else f"   NOT BY A RECORDED REQUEST OF THIS RUN: a {t.kind}")
        by = self.clock.now() + timedelta(minutes=WIPE[self.record["kind"]])
        self.say(f"THE GROUP STANDS. This command deletes nothing in Azure. It costs about ${self.a_day} a day until a person removes it: the watch of the Coordinator, on evidence.json in the folder of the run. Until {stamp(by)} that is counted in the cost. Its group: ", self.record["group"])
        return found

    def write_evidence(self, case: dict[str, Any], found: tuple[Seen, list[tuple[observed.Thing, str]]] | None) -> None:
        """What a person needs to see before the group is removed (Ruling 459), each with the time and the answer that it came from, and `not shown` where it was not seen. No id of a subscription or of a person is in it. Nothing here decides anything."""
        r, requests, never = self.record, self.facts.of.get(self.record["group"], {}).get("requests", {}), "not shown"
        torn = any(self.facts.of.get(g, {}).get("torn") for g in (r["group"], ANY))
        back = self.folder / "back"
        if r.get("sentAt") or torn:
            here = bool(r.get("runId")) and not burst_run.whole(back, r["runId"])
            result = {"shown": here, "what": "the result is here, and each file fits its size and its hash in result.json" if here else never, "at": stamp(self.clock.now()), "answer": "storage blob download-batch, and the files on this disk",
                      "files": [{"name": p.name, "bytes": p.stat().st_size, "sha256": burst_run.sha256(p)} for p in sorted(back.iterdir())] if here else []}
        else:
            stores = [t for t, _ in found[1] if t.kind == "microsoft.storage/storageaccounts"] if found else None
            none = case["files"] == 0 or stores == []   # with no storage there is no case
            result = {"shown": none, "what": "no case was sent" if none else never, "at": case["at"], "answer": case["answer"] if case["files"] == 0 else "resource list", "files": []}
        rows = [{"kind": t.kind, "name": t.id.rpartition("/")[2] if request else "", "made": t.made.isoformat() if t.made else never, "holder": t.holder.rpartition("/")[2] if request else "", "request": request or never, "asked": requests.get(request, never)} for t, request in (found[1] if found else [])]
        machines = []
        for name, m in self.machines.items():
            looks = [s for s in self.heard if s.by == "its power" and s.what == name][-2:]
            off = self.power(name).sure and len(looks) == 2 and all(s.state == "deallocated" for s in looks)
            machines.append({"name": name, "never made": m["creation"] == "none", "running": {"at": m["ran"], "answer": QUESTIONS["its power"]} if m.get("ran") else never, "the watch saw it running": {"at": m["watchRan"], "answer": QUESTIONS["the watch"]} if m.get("watchRan") else never,
                             "deallocated, twice": [{"at": stamp(s.at), "answer": QUESTIONS[s.by]} for s in looks] if off else never})
        facts = {"group": r["group"], "mark": r["mark"], "kind": r["kind"], "written": stamp(self.clock.now()), "result": result,
                 "things": {"shown": bool(rows) and all(never not in row.values() for row in rows), "at": stamp(found[0].at) if found else never, "answer": "resource list", "rows": rows},
                 "machines": {"shown": all(m["never made"] or never not in m.values() for m in machines), "rows": machines}}
        try:
            burst_run.write(self.folder / "evidence.json", facts)
        except OSError as e:
            self.say(f"The evidence could not be written ({type(e).__name__}). Run `clean` again.")
            return
        lacks = [word for word, key in (("the result, or that no case was sent", "result"), ("the request of each thing", "things"), ("each machine running, and then deallocated twice", "machines")) if not facts[key]["shown"]]
        self.say("The evidence is in evidence.json. " + ("Not shown in it: " + "; ".join(lacks) + ". So the group comes to a person, who decides." if lacks else "All three conditions are shown."))

    def last_word(self, code: int) -> int:
        """Each group that this computer made, and that was not read as gone, is named with what it costs. 5, or 7 with a result at home, unless every machine of it was read as off in this start."""
        if not self.alone:
            return code
        self.cleaning, on = True, code == 2 and self.args.kind == "clean"
        try:
            for name, made in self.open_marks().items():
                if why := self.trouble(made):
                    self.unknown(name, why)
                elif name not in self.named:
                    self.recall(made)
                    self.say(f"THE GROUP of an earlier start stands, at about ${self.a_day} a day with its machines off. Its group: ", name)
                    if name not in self.at_rest:
                        self.may_be_on()
                on = on or bool(why) or name not in self.at_rest
        except Exception as e:   # the last line of this command must not be a fault
            self.say(f"What this computer wrote down of its earlier runs cannot be read ({type(e).__name__}). A COMPUTER MAY STILL BE ON. Look in the portal for groups that begin with {burst_run.PREFIX}.", self.looks_like())
            on = True
        return code if not on else 7 if code in (0, 3, 7) and self.args.kind != "clean" else 5

    def tidy(self) -> int:
        """`clean`: every machine whose end is over, or that never got a case, goes off, and what stands is named. 0 when no result waits there."""
        self.find_subscription()
        left, marks, codes = self.still_there(), self.fetched | self.marks(), {0}
        self.say(f"Groups that look like ours and are still there: {len(left)}.")
        for name in left:
            if name not in marks:
                self.not_known(name)
                codes.add(5)
            elif self.trouble(marks[name]):
                codes.add(5)   # the last word says why
            else:
                self.recall(marks[name])
                sent = bool(self.record.get("sentAt"))
                if sent and not self.is_over():
                    self.say(f"Its solve goes on until {self.record['end']} at most, so nothing of it is touched. `fetch` waits for it: ", name)
                    codes.add(5)
                    continue
                code = self.leave(6 if sent and not (self.record.get("runId") and not burst_run.whole(self.folder / "back", self.record["runId"])) else 1, "none")
                codes.add(0 if code == 1 else code)
        return max(codes - {0, 6}, default=max(codes))

    # -- figures -----------------------------------------------------------------------------------------------------------------------------------------

    def waited(self, until: datetime) -> Decimal:
        if not self.record.get("setupAt"):
            return Decimal(0)
        def hours(since: str) -> Decimal:
            return Decimal(str(max(0.0, (until - datetime.fromisoformat(since)).total_seconds()))) / 3600
        second = sum((hours(m["asked"]) for m in [*self.machines.values()][1:]), Decimal(0)) * Decimal(self.record.get("another") or another(self.parts))
        return Decimal(self.record.get("other") or OTHER[self.record["kind"]]) + hours(self.record["setupAt"]) * self.beside + second

    def estimate(self, now: datetime) -> tuple[Decimal, bool]:
        """Each machine from its request until it was read as off, and what stands beside it until the hour at which a person has removed it. A machine whose end nobody saw counts as the highest cost, and as more once that time is over."""
        end = self.gone or now + timedelta(minutes=WIPE[self.record["kind"]])
        spans = [(datetime.fromisoformat(m["asked"]), datetime.fromisoformat(m["off"]) if m["off"] else None) for m in self.machines.values()]
        cost = money(self.waited(end) + sum((Decimal(str(max(0.0, ((off or end) - asked).total_seconds()))) / 3600 * Decimal(self.record["rate"]) for asked, off in spans), Decimal(0)))
        return (cost, True) if all(off for _, off in spans) else (max(cost, Decimal(self.record["highestCost"])), False)

    def minutes_seen(self, end: datetime | None) -> float | None:
        return round(sum((datetime.fromisoformat(m["off"]) - datetime.fromisoformat(m["asked"])).total_seconds() for m in self.machines.values()) / 60, 1)

    def count(self) -> None:
        super().count()
        with contextlib.suppress(OSError, ValueError, KeyError, Unknown):   # what the run took of the cap that it shares
            if self.command is not None and (made := self.marks().get(self.record["group"])):
                path = self.world.home / "burst-runs.json"
                burst_run.write(path, json.loads(path.read_text(encoding="utf-8")) | {self.record["group"]: sealed(made | {"cost": self.record["counted"]})})
