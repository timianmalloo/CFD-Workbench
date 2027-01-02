"""One proof run in Azure, from nothing to nothing: it makes a setup, solves one case that this computer has solved already, brings the result here, deletes everything, and compares.

    py -3.15 tools/azure/burst_run.py section --subscription NAME --project FILE.cfdw --bundle FOLDER --folder NEW_FOLDER --alert ADDRESS --cap 5 --spent 0
    ... the same with --send           asks for the amount, then does it
    ... with --send --approve section:5   for a start with nobody at the keyboard; it names the run and its cap, and nothing else approves
    py -3.15 tools/azure/burst_run.py fetch --subscription NAME --folder FOLDER --send     goes on with a run that was sent: waits, brings the result, then deletes
    py -3.15 tools/azure/burst_run.py clean --subscription NAME --send                     deletes what earlier runs left, but no result that nobody has brought

With --way machine a case can also come from a drawing, with no run of this computer: --foil FILE, or --project FILE with its accepted design, and --point speed=7 alpha=3 and more words
(BurstProof/Program.cs lists them). Its result comes home in a project of its own and is compared with nothing. tools/azure/campaign.py takes such cases from the queue of the campaign.

With --way machine the same run solves on one plain virtual machine and not in Batch (machine_run.py, docs/notes/azure-one-machine-run.md). There --subscription and --alert
are refused, and CFDW_AZURE_SUBSCRIPTION and CFDW_ALERT_ADDRESS of the environment take their place. `trial` is of that way alone: two small machines and no solve.

With --account-group cfdw-account-NAME a run makes its pool and its job in a Batch account that stays, and takes those two away at the end; it never changes that account (docs/notes/azure-lasting-batch-account.md).

Without --send it is a dry run: it shows each step and sends nothing at all. The rules it keeps are in docs/architecture/azure-cloud-burst.md. It holds no key: the calls use the sign-in
of the Azure CLI, by the CLI's own Python and with no shell. What it prints holds no id, no name of a subscription, no address and no name of this computer or its user.

A result is deleted in Azure only after it is here twice and the product has taken it, or after a person gave it up by the name of its group, or when nothing else ends a computer that Azure
shows as on: then the group goes with it, after one last try to bring it. A group is deleted only when it carries the
mark that this computer gave it.

One wrong answer of Azure decides nothing. A write counts when a read shows it. A thing is gone when two different questions say so. A group that this computer made, and that was not read as gone,
is asked for by its name at each start and named at each end, whatever a list says. Where a run stands in Azure is written down once and sealed; what is damaged, lacks a field or names another place is
UNKNOWN: nothing of it is deleted. `fetch` and `clean` first read what bounds the computer of a run, and when they cannot, they end it before they wait for anything.

Exit: 0 done, compared, and all is gone. 1 no good result, or outside a band; all of this run is gone. 2 refused, and nothing was made. 4 Azure gives too few cores, and all is gone.
5 NOT CONFIRMED GONE: a group stands in Azure, of this run or of an earlier one: run `clean` until it ends with 0. 6 KEPT: a result stands in Azure, of this run or of an earlier one: run `fetch`.
"""
from __future__ import annotations

import argparse
import contextlib
import ctypes
import email.utils
import gzip
import hashlib
import http.client
import itertools
import json
import math
import os
import re
import secrets
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import traceback
import urllib.error
import urllib.parse
import urllib.request
import zlib
from collections.abc import Callable
from dataclasses import dataclass, field
from datetime import UTC, datetime, timedelta
from decimal import ROUND_CEILING, Decimal
from pathlib import Path
from typing import IO, Any

import az_stand_in
import bundle

HERE = Path(__file__).resolve().parent
CLI = [r"C:\Program Files\Microsoft SDKs\Azure\CLI2\python.exe", "-IBm", "azure.cli"]
PROOF = [str(HERE / "BurstProof" / "bin" / "Release" / "net10.0" / "BurstProof.exe")]
PRICE_WORDS = ("currencyCode", "type", "serviceName", "productName", "skuName", "meterName", "armRegionName", "armSkuName", "unitOfMeasure", "retailPrice")
TIER_WORDS = ("tierMinimumUnits", "retailPrice", "unitPrice")   # in these alone the tiers of one price differ
PRICES = "https://prices.azure.com/api/retail/prices?"
PRICE_WAITS, PRICE_MINUTES, PRICE_HOURS = (5, 15, 30, 60), 5, 24     # seconds before a price is asked for again when the service names no time; minutes for all prices of a start; hours that a price counts

MINUTES = {"section": 60, "wing": 200}          # the limit that Azure holds on the job; `minutes_on` adds all the rest, and with it the wing stays at or under its cap
# The section does not: with a limit that keeps the whole sum under $5 (37 minutes) the node would refuse each case for want of time. So what is shown holds the whole sum, and it is said that the last way
# of ending a computer alone can pass the cap. To put that right the human raises the cap to $6, or the product asks for less than 20 minutes of work.
OVER_IN_THE_LAST_WAY = ("section",)
MOST = {"section": Decimal(5), "wing": Decimal(10), "trial": Decimal(5)}   # of one run. OURS, inside the human's 500 dollars for M5 (Ruling 479); they named these sums for the two proof runs alone. The trial of the machine way and its section share the first
ALL_RUNS, STOP_AT = Decimal(100), Decimal(80)
SEND_WITHIN, LATE = 10, 10                      # the job is sent so many minutes after the pool at the latest; so many after its limit this command stops to wait for it, and ends the computer itself
POOL_SLACK = SEND_WITHIN + LATE                 # the pool wants no computer this many minutes after the limit, counted from before it exists
POOL_LATE = 15                                  # assume: Azure looks at that every 5 minutes and a computer is gone 10 minutes later; the first run measures it
KEEP_HOURS = 24                                 # how long one start of this command looks for a result once the computer was ended; after it the result is kept, never deleted
FILES_LIVE_DAYS = 7                             # the storage rule of setup.json
# Two DNS zones for a whole month at $0.50, two private endpoints at $0.01 an hour, and storage: more than one run can cost. Read on 2026-12-31 for the design.
OTHER_COSTS = Decimal("1.62")
ZONES, ENDPOINT_A_DAY, REST_A_DAY = Decimal("1.00"), Decimal("0.24"), Decimal("0.05")   # the zones for a month, one endpoint, and what is left without both
ENDPOINTS = ("cfdw-blob", "cfdw-batch")
DRY_PRICE = Decimal("1.81")
CLOCKS_APART = timedelta(minutes=2)
VM_SIZE, CORES = "Standard_D32d_v5", 32
SLOW = {"looks": 10, "apart": 30}               # a role, a rule or a new job can take some minutes until a read shows it
READ_MINUTES = 10                               # no read-back goes on for longer, also when each look ends by its own time limit
ENDING, LAST_TRY, END_LOOKS = 20, 10, 30        # minutes: how long Azure may answer and still show the computer; the last try for the result after that; how long `clean` tries when Azure is silent
CALLS, DELETION = 10, 15                        # minutes: calls that are under way when one of these times is over; assume: Azure takes the computer away in this time after its group was deleted
# What is written down of a run. The first row is where it stands and what was agreed, and it never changes; the second comes with the job.
PLACE = ("group", "mark", "subscription", "region", "batch", "store", "pool", "kind", "minutes", "started", "rate", "highestCost", "cap", "spent", "localRunId")
SENT = ("jobId", "runId", "sentAt", "endpoint", "poolEnd")
MADE = ("group", "mark", "subscription", "cap", "made", "folder")
TAG, PREFIX, POOL, JOB_TASK = "cfdw=burst-proof", "cfdw-proof-", "cfdw", "run"
ACCOUNT_TAG, ACCOUNT_PREFIX = "cfdw=burst-account", "cfdw-account-"   # the group of a Batch account that stays
PROVIDERS = ("Microsoft.Batch", "Microsoft.Storage", "Microsoft.Network", "Microsoft.ManagedIdentity", "Microsoft.Consumption")
PRIVATE_FILES = ("terms.json", "send/job.json", "send/cfdw-vm-*.json", "*.raw", "*.part")   # they hold ids or text that nobody cleaned
POLL_S = 60
# Of the words of others only these are shown or kept: codes that look like one of Azure's, the HTTP status, and the kinds of things in our own templates.
CODE = re.compile(r"""(?:\(|["']?code["']?\s*[:=]\s*["']?)([A-Za-z]{4,60})\b""", re.IGNORECASE)
CAMEL = re.compile(r"(?=.*(?:Error|Found|Exist|Fail|Invalid|Denied|Exceed|Conflict|Allow|Mismatch|Reached|Required|Disabled|Expired|Available|InProgress|Missing|Throttl|TooMany|Support|Forbidden|Unauthorized|Deleted|BadRequest|Limit|Timeout|Busy|Registered))"
                   r"(?:[A-Z]+[a-z]*){1,9}")   # made of the words of a code, so that the name of a computer or a person is none
STATUS = re.compile(r"(?i)\b(?:http|status(?:[ _]?code)?)\W{0,4}([1-5]\d\d)\b")
KINDS = re.compile(r"\bMicrosoft\.(?:Batch|Compute|Logic|Network|Storage|ManagedIdentity|Authorization|Consumption|Resources)/[A-Za-z/]{3,80}")
LINES = re.compile(r"\s*(?:dpkg|dpkg-deb|sha256sum|setpriv|useradd|install|cp|chmod|find|cd|sh|/bin/sh)(?:\(1\))?: |Selecting previously|Preparing to unpack|Unpacking |Setting up |\s+[\w.+-]+(?::amd64)? depends on |Unhandled exception|\s+at (?:CfdWorkbench|System|Program|<)")

GUID = re.compile(r"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")
ADDRESS = re.compile(r"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")
SCRUB = [   # what a diagnostic of the CLI or a path of this computer can hold
    (re.compile(r"(?i)\bbearer\s+[\w.~+/=-]+"), "(token)"), (re.compile(r"\beyJ[\w-]{8,}(?:\.[\w-]*){0,2}"), "(token)"), (re.compile(r"(?i)\b(sig|AccountKey|SharedAccessSignature|access_token|refresh_token)(\"?\s*[=:]\s*\"?)[^\s&;\"',]+"), r"\1\2(secret)"),
    (re.compile(r"(?i)\b(access_token|refresh_token|id_token|password|secret)\b['\"\s:=]+[^\s'\",;]+"), r"\1 (secret)"), (GUID, "(id)"), (ADDRESS, "(address)"), (re.compile(r"(?i)\b[a-z]:[\\/]+users[\\/]+[^\\/\s\"'<>|]+"), "(home)"), (re.compile(r"(?i)/(?:(?:mnt/)?[a-z]/users|home|users)/[^/\s\"'<>|]+"), "(home)"),
    (re.compile(r"(?i)\b(?:[\w-]+\.)+(?:azure\.com|azure\.net|windows\.net|microsoftonline\.com|cloudapp\.net|internal|local|lan)\b"), "(host)"), (re.compile(r"\b\d{1,3}(?:\.\d{1,3}){3}\b"), "(host)")]


class Stop(Exception):
    """The run ends here. The text says why, in words that hold nothing private."""

    def __init__(self, text: str, code: int = 1) -> None:
        super().__init__(text)
        self.code = code


class AzError(Exception):
    def __init__(self, step: str, code: str, text: str) -> None:
        super().__init__(f"{step}: Azure said {code}")
        self.code, self.text = code, text


class Unfetched(Exception):
    """The group says, or does not deny, that it holds a result that nobody has brought."""


class Unknown(Exception):
    """What this computer wrote down of a run is damaged, lacks a field, or names another place."""


class Heard(KeyboardInterrupt):
    """The Ctrl+C of a person that this command listens to."""


class Clock:
    def now(self) -> datetime:
        return datetime.now(UTC)

    def sleep(self, seconds: float) -> None:
        time.sleep(seconds)


class DryClock(Clock):
    """A dry run waits for nothing."""

    def __init__(self) -> None:
        self.ahead = timedelta(0)

    def now(self) -> datetime:
        return super().now() + self.ahead

    def sleep(self, seconds: float) -> None:
        self.ahead += timedelta(seconds=seconds)


# -- what the command takes from the world around it ------------------------------------------------------------------------------------------------------------------


class Prices:
    """The public prices of Azure. No sign-in, and nothing about the person goes along. List prices do not move from day to day, so each is read once in PRICE_HOURS and then taken from `prices.json`, beside the list of the runs.
    The service refuses a question now and then (429), so one that is refused for the moment, or whose line is lost, is asked again; all questions of a start together have PRICE_MINUTES, and then it is refused.
    A line of an answer, and one of the file, is judged by `price_in` alone, and the file holds the very words that the line had."""

    def __init__(self, clock: Clock, home: Path) -> None:
        self.clock, self.path = clock, home / "prices.json"
        self.rows: list[dict[str, Any]] | None = None
        self.used: list[datetime] = []
        self.until: datetime | None = None
        self.say: Callable[[str], None] = lambda text: None

    def when(self) -> str:
        """The day and the time of the prices of this start: of the oldest one."""
        return f"read at {stamp(min(self.used))}" if self.used else "given"

    def one(self, names: dict[str, str]) -> Decimal:
        """The price of the line that names all this: one of the file that was read less than PRICE_HOURS ago, else a new answer. What is damaged is not used."""
        if self.rows is None:
            try:
                said = json.loads(self.path.read_text(encoding="utf-8"))
            except (OSError, ValueError):
                said = []
            self.rows = [r for r in said if isinstance(r, dict)] if isinstance(said, list) else []
        for row in self.rows:
            with contextlib.suppress(Stop, KeyError, TypeError, ValueError, ArithmeticError):
                price, at = price_in([row], names)[0], datetime.fromisoformat(row["read"])
                if timedelta(0) <= self.clock.now().replace(microsecond=0) - at < timedelta(hours=PRICE_HOURS):
                    self.used.append(at)
                    return price
        said = self.ask(" and ".join(f"{k} eq '{v}'" for k, v in ({"priceType": "Consumption"} | names).items() if v and k != "unitOfMeasure"))
        (price, row), at = price_in(said["Items"], names), self.clock.now().replace(microsecond=0)
        self.rows = [r for r in self.rows if any(r.get(k) != v for k, v in names.items())] + [{k: row.get(k) for k in PRICE_WORDS} | {"read": stamp(at)}]
        self.used.append(at)
        self.keep()
        return price

    def keep(self) -> None:
        """At once after each good answer: a start that another price refuses does not ask for this one again on the same day. A file that cannot be written costs only the questions of the next start."""
        with contextlib.suppress(OSError):
            self.path.parent.mkdir(parents=True, exist_ok=True)
            write(self.path, self.rows)

    def ask(self, wanted: str) -> Any:
        query = urllib.parse.urlencode({"$filter": wanted})
        self.until = self.until or self.clock.now() + timedelta(minutes=PRICE_MINUTES)
        for turn in itertools.count():
            left = (self.until - self.clock.now()).total_seconds()
            if left <= 0:
                raise TimeoutError
            try:
                with urllib.request.urlopen(PRICES + query, timeout=min(60, left)) as reply:
                    said = json.load(reply)
                if self.clock.now() > self.until:
                    raise TimeoutError   # it came too late, and is not used
                return said
            except (OSError, http.client.HTTPException) as e:
                wait, why = PRICE_WAITS[min(turn, len(PRICE_WAITS) - 1)], "the line was lost"
                if isinstance(e, urllib.error.HTTPError):
                    if e.code != 429 and e.code < 500:
                        raise
                    wait, why = self.after(e, wait), f"HTTP {e.code}"
                if self.clock.now() + timedelta(seconds=wait) >= self.until:
                    raise TimeoutError from None
                self.say(f"A price did not come ({why}). It is asked for again in {wait} seconds.")
                self.clock.sleep(wait)
        raise AssertionError

    def after(self, e: urllib.error.HTTPError, otherwise: int) -> int:
        """Seconds until the time that the service names, as a number or as a date; without one, or with one that says nothing, our own."""
        said = str((e.headers or {}).get("Retry-After") or "").strip()
        if re.fullmatch(r"[0-9]{1,9}", said):
            return max(1, int(said))
        try:
            return max(1, math.ceil((email.utils.parsedate_to_datetime(said).astimezone(UTC) - self.clock.now()).total_seconds()))
        except (ValueError, TypeError, OverflowError):
            return otherwise

    def price(self, region: str, size: str = VM_SIZE) -> Decimal:
        """One hour of the computer with Linux."""
        try:
            found = self.one({"serviceName": "Virtual Machines", "armRegionName": region, "armSkuName": size, "unitOfMeasure": "1 Hour"})
        except (OSError, ValueError, KeyError, TypeError, AttributeError, ArithmeticError):
            raise Stop("The price could not be read, so nothing was made.", 2) from None
        return found

    def parts(self, region: str, asked: dict[str, tuple[str, str, str, str, str]]) -> dict[str, Decimal]:
        """Each other part: its service, its product and its meter, whether the list names the region or `Global`, and its unit. Where the price falls with the amount, the highest one counts."""
        found = {}
        for part, (service, product, meter, place, unit) in asked.items():
            try:
                found[part] = self.one({"serviceName": service, "productName": product, "meterName": meter, "armRegionName": place or region, "unitOfMeasure": unit})
            except (OSError, ValueError, KeyError, TypeError, AttributeError, ArithmeticError):
                raise Stop(f"The price of a part ({meter}) could not be read, or is none for what was asked, so nothing was made.", 2) from None
        return found


def price_in(rows: list[dict[str, Any]], names: dict[str, str]) -> tuple[Decimal, dict[str, Any]]:
    """
    The price for exactly these names, and its line. Each word is compared, and a word that is blank or missing is no answer. The line of a machine must also have the SKU, the product and the meter of that very size, which nobody asked for by name:
    so Windows, Spot and another size fall out. Of a machine there is one price. The price of a part can fall with the amount: its lines are then the same in all but TIER_WORDS, each of another tier, and the first one can be free.
    The highest one counts for every amount. Lines that differ in anything else are two prices, and none is taken.
    """
    names = names | {"currencyCode": "USD", "type": "Consumption"}
    own = re.fullmatch(r"Standard_([A-Z]+)(\d+)([a-z]*)_(v\d+)", names.get("armSkuName", ""))
    found = []
    for row in rows:
        if any(row.get(k) != v for k, v in names.items()):
            continue
        if own and ({str(row.get(k)).replace("_", " ").removeprefix("Standard ") for k in ("skuName", "meterName")} != {f"{own[1]}{own[2]}{own[3]} {own[4]}"}
                    or str(row.get("productName")).removesuffix(" Linux") != f"Virtual Machines {own[1]}{own[3]}{own[4]} Series"):
            continue
        found.append((Decimal(str(row["retailPrice"])), row))
    if own:
        one = len({price for price, _ in found}) == 1
    else:
        tiers = [row.get("tierMinimumUnits") for _, row in found]
        one = len(found) == 1 or len(set(tiers)) == len(found) and None not in tiers and all({k: v for k, v in row.items() if k not in TIER_WORDS} == {k: v for k, v in found[0][1].items() if k not in TIER_WORDS} for _, row in found)
    if not found or not one or not all(price.is_finite() and price >= 0 for price, _ in found) or not max(price for price, _ in found):
        raise Stop(f"The price service gives {len(found)} good lines for {names.get('meterName') or 'this computer'}, and a price is expected. Nothing was made.", 2)
    return max(found, key=lambda f: f[0])


def read_azure_time() -> datetime:
    """The time by the public price service of Azure, from the Date line of its answer."""
    with urllib.request.urlopen(PRICES + "$top=1", timeout=60) as reply:
        return email.utils.parsedate_to_datetime(reply.headers["Date"]).astimezone(UTC)


def read_watch(path: Path) -> Any:
    """The sign of life of the watch that looks at Azure from outside this command."""
    return json.loads(path.read_text(encoding="utf-8"))


def stay_awake(on: bool) -> bool:
    """Asks Windows not to sleep while a run is on (SetThreadExecutionState: continuous, system required), or takes that back. False when Windows refuses."""
    return sys.platform != "win32" or ctypes.windll.kernel32.SetThreadExecutionState(0x80000001 if on else 0x80000000) != 0


@dataclass
class World:
    price: Callable[..., Decimal] | None = None                # these two are those of `prices`, when nothing else is given
    parts: Callable[..., dict[str, Decimal]] | None = None
    watch: Callable[[Path], Any] = read_watch
    azure_time: Callable[[], datetime] = read_azure_time
    awake: Callable[[bool], bool] = stay_awake
    ask: Callable[[str], str] = input
    clock: Clock = field(default_factory=Clock)
    home: Path = field(default_factory=lambda: Path(os.environ.get("LOCALAPPDATA") or tempfile.gettempdir()) / "CFD Workbench")   # the lock, and the marks of the groups that this computer made

    def __post_init__(self) -> None:
        self.prices = Prices(self.clock, self.home)
        self.price, self.parts = self.price or self.prices.price, self.parts or self.prices.parts


def minutes_on(kind: str, last_way: bool = True) -> int:
    """How long a computer can be on by the rules of this command: until the job is not waited for any more, and then either the pool lets it go or this command ends it in its last way."""
    return MINUTES[kind] + POOL_SLACK + max(POOL_LATE, ENDING + LAST_TRY + CALLS + DELETION if last_way else 0)


# -- small things ------------------------------------------------------------------------------------------------------------------------------------------------


def low(value: Any) -> Any:
    """The answer with its names in small letters: versions of the CLI write one name in more than one way (nodeAgentSkuId, nodeAgentSKUId)."""
    if isinstance(value, dict):
        return {k.lower(): low(v) for k, v in value.items()}
    return [low(v) for v in value] if isinstance(value, list) else value


def stamp(at: datetime) -> str:
    return at.strftime("%Y-%m-%dT%H:%M:%SZ")


def minutes_of(text: str) -> int | None:
    """A length of time as Azure (PT3H45M) or a version of the CLI (3:45:00) writes it, in whole minutes; None when it is neither."""
    iso = re.fullmatch(r"P(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)(?:\.\d+)?S)?)?", text)
    if iso and any(iso.groups()):
        days, hours, minutes, seconds = (int(g or 0) for g in iso.groups())
    elif plain := re.fullmatch(r"(?:(\d+) days?, )?(\d+):(\d\d):(\d\d)(?:\.\d+)?", text):
        days, hours, minutes, seconds = (int(g or 0) for g in plain.groups())
    else:
        return None
    return days * 1440 + hours * 60 + minutes + (seconds > 0)


def money(value: Decimal) -> Decimal:
    return value.quantize(Decimal("0.01"), ROUND_CEILING)


def write(path: Path, value: Any) -> None:
    """Whole or not at all: a full disk leaves the old file as it was."""
    part = path.with_name(path.name + ".part")
    try:
        part.write_text(json.dumps(value, indent=1) + "\n", encoding="utf-8", newline="\n")
        part.replace(path)
    except BaseException:
        with contextlib.suppress(OSError):   # what this misses, the sweep takes
            part.unlink(missing_ok=True)
        raise


def append(path: Path, value: Any) -> None:
    """One more line, on the disk when this returns. It begins on a line of its own, so that a line that a crash cut off spoils no other one."""
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("ab") as file:
        file.write(f"\n{json.dumps(value)}\n".encode())
        file.flush()
        os.fsync(file.fileno())


def seal(facts: dict[str, Any]) -> str:
    return hashlib.sha256(json.dumps({k: v for k, v in facts.items() if k != "seal"}, sort_keys=True).encode()).hexdigest()


def sealed(facts: dict[str, Any]) -> dict[str, Any]:
    return facts | {"seal": seal(facts)}


def opened(facts: Any, needs: tuple[str, ...]) -> dict[str, Any]:
    """The facts, when the seal fits them and none of `needs` is missing."""
    if not isinstance(facts, dict) or facts.get("seal") != seal(facts) or any(facts.get(n) in (None, "") for n in needs):
        raise Unknown
    return facts


def account_of(batch: str, endpoint: str) -> bool:
    return re.fullmatch("https://" + re.escape(batch) + r"\.[a-z0-9]+\.batch\.azure\.com", endpoint) is not None


def batch_of(account_group: str) -> str:
    """The name of the Batch account that stays follows from the name of its group."""
    if not re.fullmatch(ACCOUNT_PREFIX + "[a-z0-9]{3,12}", account_group):
        raise Unknown
    return "cfdwaccount" + account_group.removeprefix(ACCOUNT_PREFIX)


def pool_of(short: str, account_group: str) -> str:
    return f"{POOL}-{short}" if account_group else POOL


def read_record(folder: Path, made: dict[str, Any] | None = None) -> dict[str, Any]:
    """What the folder of a run says of it. FileNotFoundError when there is no such file; Unknown when it cannot be believed, or is not of the group that `made` names."""
    try:
        facts = opened(json.loads((folder / "run.json").read_text(encoding="utf-8")), PLACE)
        short, stays = facts["group"].removeprefix(PREFIX), facts.get("accountGroup", "")
        if (facts["group"], facts["batch"], facts["store"], facts["pool"]) != (PREFIX + short, batch_of(stays) if stays else "cfdwbatch" + short, "cfdwstore" + short, pool_of(short, stays)):
            raise Unknown
        if facts.get("jobId") or facts.get("sentAt"):
            opened(facts, SENT)
        if facts.get("endpoint") and not account_of(facts["batch"], facts["endpoint"]) or made and (stays != made.get("accountGroup", "") or any(facts[k] != made[k] for k in ("group", "mark", "subscription"))):
            raise Unknown
        for name in ("started", "setupAt", "poolEnd", "sentAt", "nodeOn", "nodeOff", "endpointsOff"):
            if facts.get(name):
                datetime.fromisoformat(facts[name])
        return facts
    except FileNotFoundError:
        raise
    except (OSError, ValueError, TypeError, AttributeError):
        raise Unknown from None


def sha256(path: Path) -> str:
    with path.open("rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()


def check_bundle(folder: Path) -> str:
    """The digest of the bundle's manifest, after each file was compared with it, and each package with the committed lock. A file that neither names is refused."""
    manifest = folder / "manifest.sha256"
    if not manifest.is_file():
        raise Stop("The bundle has no manifest. Make it with tools/azure/bundle.py.", 2)
    named = {line[66:]: line[:64] for line in manifest.read_text(encoding="utf-8").splitlines()}
    there = {p.relative_to(folder).as_posix() for p in folder.rglob("*") if p.is_file()} - {"manifest.sha256"}
    if there != set(named) or "node/cfdw-node" not in named or any(sha256(folder / n) != h for n, h in named.items()):
        raise Stop("The bundle is not the one of its manifest. Make it again.", 2)
    if {n: h for n, h in named.items() if not n.startswith("node/")} != bundle.locked():
        raise Stop("The packages or the install script of the bundle are not those of bundle.lock.json and of this commit. Make it again.", 2)
    return sha256(manifest)


def whole(back: Path, run_id: str) -> str:
    """Empty when the list of this run is here, names files, and each of them is here as it was written; else what is wrong."""
    try:
        said = json.loads((back / "result.json").read_text(encoding="utf-8"))
        listed = [(Path(f["name"]).name, f["bytes"], f["sha256"]) for f in said["files"]]
        if said["runId"] != run_id or not listed:
            return "the list of the result names no file, or it is of another run"
    except FileNotFoundError:
        return "the list of the result is missing"
    except (ValueError, KeyError, TypeError, AttributeError):
        return "the list of the result cannot be read"
    for name, size, digest in listed:
        path = back / name
        if not path.is_file() or path.stat().st_size != size or sha256(path) != digest:
            return "a file of the result is missing or did not arrive whole"
    return ""


def in_repository(path: Path) -> bool:
    return any((p / ".git").exists() for p in (path, *path.parents))


def only_one(path: Path) -> IO[bytes]:
    """Holds a lock file for the life of this process, so that a second start cannot take this run for a leftover. The system lets it go when the process ends, however it ends."""
    path.parent.mkdir(parents=True, exist_ok=True)
    held = path.open("a+b")
    try:
        if sys.platform == "win32":
            import msvcrt
            held.seek(0)
            msvcrt.locking(held.fileno(), msvcrt.LK_NBLCK, 1)
        else:
            import fcntl
            fcntl.flock(held, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError:
        held.close()
        raise Stop("This command runs already on this computer. Nothing was started.", 2) from None
    return held


def falls_short(result: dict[str, Any], most: int | None) -> str:
    """The rule of success of the campaign (Ruling 469), in one place: Converged before the highest count of steps, and the last y+ gate passed. Empty when the run keeps it, else why it is a stall."""
    steps, lacks = result.get("steps"), []
    if result.get("azureState") != "Completed":
        lacks.append(f"the run ended as {result.get('azureState')}: {result.get('reason') or 'no reason is written down'}")
    if result.get("converged") is not True:
        lacks.append("it is not Converged")
    if not isinstance(steps, int) or not isinstance(most, int) or steps >= most:
        lacks.append(f"it did not end before its highest count of steps ({steps} of {most})")
    if result.get("yPlusPassed") is not True:
        lacks.append("the last y+ gate " + ("did not pass" if result.get("yPlusPassed") is False else "was not judged"))
    return "; ".join(lacks)


def out_of_time(folder: Path, most: int | None) -> str:
    """Of a solve that its deadline ended: its last whole step and the largest residual there, from the files that came home. Empty for any other one. It was not shown to stall, and not to converge."""
    try:
        said = json.loads((folder / "back" / "result.json").read_text(encoding="utf-8"))
        if said["solve"]["timedOut"] is not True:
            return ""
        fields = f"the last fields are of step {int(said['finalTime'])}" if said["finalTime"] else "no fields came home"
    except (OSError, ValueError, KeyError, TypeError):
        return ""
    step, now, worst, last = 0, 0.0, 0.0, (0, 0.0)
    with contextlib.suppress(OSError, EOFError, zlib.error), gzip.open(folder / "back" / "log-solve.gz", "rt", encoding="utf-8", errors="replace") as log:
        for line in log:
            if found := re.match(r"Time = (\d{1,7})\s*$", line):
                step, now = int(found[1]), 0.0
            elif found := re.search(r"Solving for \w+, Initial residual = ([0-9.]+(?:e[-+]?\d+)?),", line):
                now = max(now, float(found[1]))
            elif line.startswith("ExecutionTime") and step:   # the step is whole
                last = (step, now)
    step, worst = last
    return (f"OUT OF TIME at step {step} of {most}, largest initial residual {worst:.2g}" if step else "OUT OF TIME, and its last step was not read") + "; " + fields


class Run:
    """One start of the command. `command` is how the CLI is started; None for a dry run."""

    WAY = ""                # what a mark says of the way in which its run was made; that of Batch says nothing
    ENDPOINTS = ENDPOINTS
    BOUND = "The pool lets its computer go by itself at its end time, if Azure's scaling works"

    def __init__(self, args: argparse.Namespace, command: list[str] | None, proof: list[str], world: World) -> None:
        self.args, self.command, self.proof, self.world, self.clock = args, command, proof, world, world.clock
        world.prices.say = self.say
        self.private: dict[str, str] = {}
        self.dry_state: dict[str, Any] = json.loads(json.dumps(az_stand_in.EMPTY)) | {"accounts": [{"name": args.subscription, "id": az_stand_in.NIL, "tenantId": az_stand_in.NIL, "state": "Enabled"}]}
        if getattr(args, "account_group", None):
            self.dry_state |= {"groups": {args.account_group: dict([ACCOUNT_TAG.split("=")])}}
        # An AZURE_ setting of this computer could name another account, another sign-in or a key, so none is passed on.
        self.environment = {k: v for k, v in os.environ.items() if not k.upper().startswith("AZURE_")} | {
            # Without it the CLI looks for the keys of the Batch account, which this setup does not have.
            "AZURE_BATCH_AUTH_MODE": "aad", "AZURE_CORE_COLLECT_TELEMETRY": "false", "AZURE_LOGGING_ENABLE_LOG_FILE": "false", "AZURE_EXTENSION_USE_DYNAMIC_INSTALL": "no"}
        self.names = [(re.compile(r"(?i)(?<![\w-])" + re.escape(os.environ[k]) + r"(?![\w-])"), word) for k, word in (("USERNAME", "(user)"), ("USERDOMAIN", "(computer)"), ("COMPUTERNAME", "(computer)")) if len(os.environ.get(k, "")) > 2]
        self.subscription = self.tenant = ""
        self.folder = Path(args.folder).absolute() if args.folder else None   # of the run that `record` tells of
        self.record: dict[str, Any] = {}
        self.node_none: datetime | None = None   # when it was last read that no computer is on
        self.node_on: datetime | None = None
        self.node_off: datetime | None = None
        self.gone: datetime | None = None
        self.result: dict[str, Any] | None = None
        self.signs: tuple[bool | None, bool | None] = None, None   # what was last said of the pool and of the computers in it
        self.counted = 0        # the computers that the pool itself said it has
        self.refused = ""       # why a run that was sent must end at once
        self.alone = False      # true from when no other start of this command runs
        self.over: set[str] = set()                # groups that were read as gone, or as somebody else's
        self.seen: set[str] = set()                # groups that the lists of this start showed
        self.emptied: set[str] = set()             # groups that are gone, and whose pool or job still stands in the Batch account that stays
        self.back: set[str] = set()                # groups that were written down as gone, and that a list shows all the same
        self.fetched: dict[str, dict[str, str]] = {}   # the group of the folder that `fetch` was given: its mark here can be lost
        self.made = False       # true from before the request for the first thing in Azure
        self.bills = False      # true from the request for the first thing that costs money
        self.cleaning = False   # true while a second Ctrl+C must not stop what goes on

    # -- words -------------------------------------------------------------------------------------------------------------------------------------------

    def say(self, text: str, name: str = "") -> bool:
        """One line, and whether it went out. `name` is the name of a group: it is a random one, and a person needs it as it is."""
        with contextlib.suppress(OSError, ValueError):   # a window that is gone must not end the cleanup
            print(f"{self.clock.now():%H:%M:%SZ} {self.clean(text)}{name}", flush=True)
            return True
        return False

    def clean(self, text: str) -> str:
        """The text with nothing in it that leads to a person, to this computer or to a place in Azure, and with no token."""
        for value, name in sorted(self.private.items(), key=lambda p: -len(p[0])):
            text = re.sub(re.escape(value), name, text, flags=re.IGNORECASE)
        for pattern, name in SCRUB + self.names:
            text = pattern.sub(name, text)
        return text

    def hide(self, value: str, name: str) -> str:
        if not isinstance(value, str):
            raise TypeError
        if value:
            self.private[value] = name
        return value

    def fault(self, e: BaseException) -> None:
        """A fault of this command: its kind, and the lines of our own files that it went through. Its text can hold anything, so it is not kept."""
        if isinstance(e, AzError):
            self.note(e)
            return
        way = [f"{Path(f.filename).name}:{f.lineno} {f.name}" for f in traceback.extract_tb(e.__traceback__) if Path(f.filename).parent == HERE]
        self.note(AzError("This command failed", type(e).__name__, ""), way)

    def told(self, text: str) -> list[str]:
        """What may be said of a diagnostic that Azure or its CLI wrote: the codes, the HTTP status, the kinds of our own things. All the rest of it is left out."""
        codes = [c for c in dict.fromkeys(CODE.findall(text)) if CAMEL.fullmatch(c) and self.clean(c) == c]
        return [f"code {c}" for c in codes[:12]] + [f"HTTP {s}" for s in dict.fromkeys(STATUS.findall(text))] + list(dict.fromkeys(KINDS.findall(text)))[:12]

    def note(self, e: AzError, way: list[str] | None = None) -> None:
        self.say(f"STOPPED: {e}")
        try:
            (Path(self.args.folder) / "error.txt").write_text("\n".join([str(e), *self.told(e.text), *(way or [])]) + "\n", encoding="utf-8", newline="\n")
            self.say("The codes that Azure gave are in error.txt in the folder of the run.")
        except OSError as failed:
            self.say(f"The codes could not be written ({type(failed).__name__}).")

    def keep(self, must: bool = True, **facts: Any) -> None:
        """What a later start needs to go on with this run. On the disk before the act that it explains, or the act does not take place (`must`)."""
        self.record = sealed(self.record | facts)
        try:
            write(self.folder / "run.json", self.record)
        except OSError:
            if must:
                raise

    # -- calls -------------------------------------------------------------------------------------------------------------------------------------------

    def interrupted(self, *_: Any) -> None:
        """Ctrl+C. The first one is heard, and until this command says that it listens again, the next ones are not."""
        if self.cleaning:
            self.say("It is stopping. Please wait for the last line.")
            return
        self.cleaning = True
        raise Heard

    def pause(self, seconds: float) -> None:
        try:
            self.clock.sleep(seconds)
        except KeyboardInterrupt as e:
            if isinstance(e, Heard) or not self.cleaning:
                raise

    def az(self, step: str, *words: str, want: type | None = None, has: str = "", minutes: float = 0) -> Any:
        """
        One call of the CLI. The answer goes back to the caller and nowhere else. `want` is the kind of answer that a read gives, and `has` the field that it cannot lack; anything else, a blank one too,
        was not read. A question has 2 minutes, and so has each call about the pool and its job: a computer can be on while it is waited for.
        """
        said = self.call(step, words, minutes or (2 if want or words[0] == "batch" else 5))
        if want is not None and not isinstance(said, want) or has and said.get(has) is None:
            raise AzError(step, "NotRead", "")
        return said

    def call(self, step: str, words: tuple[str, ...], minutes: float) -> Any:
        # `account` is asked about the sign-in itself, and a few commands take no subscription.
        named = self.subscription and words[0] != "account" and " ".join(words[:3]) not in az_stand_in.OPTIONS["without_subscription"]
        if self.touches_what_stays(words):
            raise AzError(step, "NotAllowed", "")
        call = [*words, *(["--subscription", self.subscription] if named else []), "--only-show-errors", "--output", "json"]
        if self.command is None:
            self.say("  az " + " ".join(f'"{w}"' if " " in w else w for w in call))
            try:
                return low(az_stand_in.answer(self.dry_state, call))
            except az_stand_in.Refused as e:
                raise AzError(step, self.code_of(str(e)), str(e)) from None
        try:
            done = subprocess.run([*self.command, *call], capture_output=True, text=True, encoding="utf-8", errors="replace", env=self.environment, timeout=minutes * 60, stdin=subprocess.DEVNULL, check=False)
        except subprocess.TimeoutExpired:
            raise AzError(step, "NoAnswer", "no answer in time") from None
        except OSError:
            raise AzError(step, "NoCli", "the Azure CLI did not start") from None
        except KeyboardInterrupt as e:
            if isinstance(e, Heard) or not self.cleaning:
                raise
            raise AzError(step, "NoAnswer", "the call was broken off") from None
        if done.returncode != 0 and az_stand_in.USAGE.search(done.stderr):   # a defect of this command. The words are about its own options, and what is private in them is known and taken out
            self.say("The Azure CLI does not take a command of this tool: " + self.clean(next(line for line in done.stderr.splitlines() if line.strip()))[:300])
            raise AzError(step, "UsageError", done.stderr)
        if done.returncode != 0:
            raise AzError(step, self.code_of(done.stderr), done.stderr)
        try:
            return low(json.loads(done.stdout)) if done.stdout.strip() else None
        except json.JSONDecodeError:
            raise AzError(step, "NotJson", "the answer cannot be read") from None

    @property
    def pool(self) -> str:
        return self.record.get("pool", POOL)

    @property
    def account_group(self) -> str:
        """The group of the Batch account that stays, when this run uses one."""
        return self.record.get("accountGroup", "")

    def touches_what_stays(self, words: tuple[str, ...]) -> bool:
        """The one place that holds it for every call: the Batch account that stays, its group and its tags are never made, changed or deleted, and in it only the pool and the job of this run."""
        does = {"create", "update", "delete", "stop"} & set(words[:4])
        named = any(w.startswith(ACCOUNT_PREFIX) for w in words)
        if not does or words[:2] == ("deployment", "group") and words[words.index("--name") + 1] in ("setup", "pool"):
            return False
        if named or words[:2] == ("batch", "account"):
            return True
        own = {"pool": ("--pool-id", self.pool), "job": ("--job-id", self.record.get("jobId"))}.get(words[1]) if words[0] == "batch" else None
        return bool(self.account_group and own and own[0] in words and words[words.index(own[0]) + 1] != own[1])

    def code_of(self, text: str) -> str:
        """The first code in it. An error with none, or with a word that is no code of Azure's, says only that."""
        found = [t.removeprefix("code ") for t in self.told(text) if t.startswith("code ")]
        return found[0] if found else "an error with no code"

    def product(self, *words: str) -> dict[str, Any]:
        """The product's half (tools/azure/BurstProof). It works on files only."""
        try:
            done = subprocess.run([*self.proof, *words], capture_output=True, text=True, encoding="utf-8", errors="replace", stdin=subprocess.DEVNULL, timeout=1800, check=False)
        except (OSError, subprocess.TimeoutExpired):
            raise Stop("The product's tool did not run. Build it: dotnet build tools/azure/BurstProof -c Release.", 2) from None
        try:
            said = json.loads(done.stdout)
        except json.JSONDecodeError:
            raise Stop(f"The product's tool ended with {done.returncode} and no answer.", 2) from None
        if done.returncode != 0:
            raise Stop(f"The product refused: {said.get('code')}. {said.get('message')}", 2)
        return said

    # -- before anything exists ------------------------------------------------------------------------------------------------------------------------

    def find_subscription(self) -> None:
        named = [a for a in self.az("Read the subscriptions", "account", "list", want=list) if a.get("name") == self.args.subscription and a.get("state") == "Enabled"]
        if len(named) != 1:
            raise Stop(f"The sign-in on this computer shows {len(named)} enabled subscriptions with the given name. There must be exactly one.", 2)
        again = self.az("Read the subscription once more", "account", "show", "--subscription", self.args.subscription, want=dict)
        places = {(a.get("id"), a.get("tenantid")) for a in (*named, again)}
        if len(places) != 1 or not all(isinstance(v, str) and GUID.fullmatch(v) for v in next(iter(places))):
            raise Stop("Two answers about the subscription differ, or hold no id.", 2)
        self.subscription, self.tenant = self.hide(named[0]["id"], "(subscription)"), self.hide(named[0]["tenantid"], "(tenant)")
        self.say("Subscription: the one that you named.")

    def here(self, mark: str) -> str:
        """Which subscription and tenant this start speaks to, as it is written down with a run: a hash, so that no file holds an id. The mark of the run is in it."""
        return hashlib.sha256(f"{mark}|{self.subscription}|{self.tenant}".lower().encode()).hexdigest()

    def leftovers(self) -> dict[str, dict[str, str]]:
        """The groups in the subscription that look like ours, with their tags. Two lists are read, by our tag and of all groups; where they differ the tags are empty. Only the mark of a group says that it is ours."""
        ours, every = ({str(g.get("name")): (g.get("tags") or {}) if self.is_here(g, str(g.get("name"))) else {} for g in self.az("Look for what an earlier run left", "group", "list", *tag, want=list) if str(g.get("name")).startswith(PREFIX)} for tag in (("--tag", TAG), ()))
        self.seen = {*ours, *every}
        return {name: every[name] if ours.get(name) == every.get(name) else {} for name in ours | every}

    def is_here(self, answer: dict[str, Any], group: str) -> bool:
        """Whether an answer about a group is about the one in this subscription: it carries the whole id of it."""
        return str(answer.get("id")).lower() == f"/subscriptions/{self.subscription}/resourcegroups/{group}".lower()

    def still_there(self) -> dict[str, dict[str, str]]:
        """What the lists show, and each group that this computer made and never read as gone. A list that does not name it is no proof, so it is asked for by its name."""
        left = self.leftovers()
        self.back = {name for name, made in self.marks().items() if name in left and made.get("gone") and name not in self.over}
        for name, made in self.open_marks().items():
            if name in left:
                continue
            try:
                if not self.trouble(made) and (self.is_absent(name) or self.is_foreign(name, made["mark"])):
                    if not made.get("accountGroup") or self.is_account_clear(made):
                        self.settle(name)
                        continue
                    self.emptied.add(name)
            except AzError as e:
                self.say(f"{e}. So a group of an earlier run counts as still there: ", name)
            left[name] = {}
        return left

    def marks(self) -> dict[str, dict[str, Any]]:
        """The groups that this computer made, each with its mark, its subscription, its cap and the folder of its run. One whose seal does not fit is there with no facts."""
        try:
            there = json.loads((self.world.home / "burst-runs.json").read_text(encoding="utf-8"))
        except FileNotFoundError:
            return {}
        except (OSError, ValueError):
            raise Unknown from None
        if not isinstance(there, dict):
            raise Unknown
        marks = {}
        for name, made in there.items():
            try:
                marks[name] = opened(made, MADE)
                if made["group"] != name:
                    raise Unknown
            except Unknown:
                marks[name] = {}
        return marks

    def open_marks(self) -> dict[str, dict[str, Any]]:
        """Those of them that were not read as gone. A dry run knows none."""
        return {} if self.command is None else {name: made for name, made in (self.fetched | self.marks()).items() if (not made.get("gone") or name in self.back) and name not in self.over}

    def trouble(self, made: dict[str, Any]) -> str:
        """Why nothing may be decided about a group of an earlier run; empty when what is written down of it holds together."""
        if not made:
            return "what this computer wrote down of it is damaged"
        if self.subscription and made["subscription"] != self.here(made["mark"]):
            return "it stands in another subscription than the one that this start reads"
        if made.get("way", "") != self.WAY:
            return "its run went the other way. Run `clean` " + ("without --way" if self.WAY else "with --way machine") + ", which knows what is in it"
        try:
            self.read_record(Path(made["folder"]), made)
        except FileNotFoundError:
            pass   # the folder was deleted: the mark and the subscription are enough to find the group, and its own tags say whether it holds a result
        except Unknown:
            return "the record in the folder of its run is damaged, or is of another run"
        return ""

    def read_record(self, folder: Path, made: dict[str, Any] | None = None) -> dict[str, Any]:
        return read_record(folder, made)

    def unknown(self, name: str, why: str) -> None:
        """Nothing can be said of this group but its name."""
        shown = name if re.fullmatch(PREFIX + r"[\w-]{1,40}", name) else "(its name is damaged too)"
        self.say(f"UNKNOWN: {why}. Nothing in it is deleted. A COMPUTER MAY STILL BE ON in it. Look for it in the portal, and delete it there when it holds no result that you want. "
                 "After that its entry can be taken out of burst-runs.json: ", shown)

    def settle(self, name: str) -> None:
        """The group was read as gone, or as somebody else's. When that cannot be written down, the next start asks once more."""
        self.over.add(name)
        if self.command is None:
            return
        with contextlib.suppress(OSError, ValueError, Unknown):
            path = self.world.home / "burst-runs.json"
            there = json.loads(path.read_text(encoding="utf-8"))
            if name in there and (made := self.marks().get(name) or self.fetched.get(name)):
                write(path, there | {name: sealed(made | {"gone": stamp(self.clock.now())})})

    def not_known(self, name: str) -> None:
        self.say("This computer did not make this group, or lost its mark, so it is left alone. A COMPUTER MAY STILL BE ON in it. If it is yours, delete it in the portal: ", name)

    def ready(self) -> tuple[str, str]:
        """Reads all that can be read with nothing made. Gives the person's id and the name of the family of the computer."""
        self.nothing_left()
        for name in PROVIDERS:
            if self.az(f"Read whether {name} is on", "provider", "show", "--namespace", name, want=dict).get("registrationstate") != "Registered":
                raise Stop(f"{name} is not switched on in this subscription. Nothing was made. The owner of the subscription can switch it on: az provider register --namespace {name}", 2)
        # The next question cannot name a subscription: it is answered for the active one, and a person has another id in another tenant.
        if self.az("Read the active sign-in", "account", "show", want=dict).get("tenantid") != self.tenant:
            raise Stop("The active subscription of the Azure CLI is of another tenant than the one that you named. Nothing was made. Make yours the active one first: az account set --subscription NAME", 2)
        person = self.hide(self.az("Read who is signed in", "ad", "signed-in-user", "show", want=dict)["id"], "(person)")
        sizes = [s for s in self.az("Read the computers of the region", "batch", "location", "list-skus", "--location", self.args.region, want=list, minutes=5) if s["name"].lower() == VM_SIZE.lower()]
        if len(sizes) != 1:
            raise Stop(f"Batch does not offer {VM_SIZE} in this region. Nothing was made. Try the other region.", 2)
        return person, sizes[0]["familyname"]

    def nothing_left(self) -> None:
        """No group of an earlier run stands in the way, or the person had it deleted now."""
        left = self.still_there()
        if left:
            self.say(f"An earlier run left {len(left)} group(s) in Azure. They may still bill, or belong to a run that still goes on.")
            marks = self.fetched | self.marks()
            for name in sorted(left.keys() - marks.keys()):
                self.not_known(name)
            if any(name not in marks or self.trouble(marks[name]) for name in left):
                raise Stop("Nothing new was started.", 5)
            said = {name: self.said_of_result(name, tags) for name, tags in left.items()}
            if not all(said.values()):
                raise Stop("One of them holds a result that nobody has brought, or does not say so. Nothing new was started. Run `fetch` with the folder of that run first.", 6)
            if not (self.args.delete_leftovers or (not self.args.approve and self.args.send and self.world.ask("Type DELETE to delete them first: ").strip() == "DELETE")):
                raise Stop("Nothing new was started. Run `clean` first.", 5)
            if any(self.take_away(name, marks[name], said[name]) != "gone" for name in left):
                raise Stop("Not all of it is gone, so nothing new was started.", 5)
            self.gone, self.cleaning = None, False
        self.record, self.folder, self.bills = {}, Path(self.args.folder).absolute(), False   # what was recalled of earlier runs ends here
        self.times()

    def check_clock(self) -> None:
        """The end of the pool is a time of day, so a wrong clock here would move it. With no time from Azure nothing is sent either."""
        if self.command is None:
            return
        for attempt in range(5):
            try:
                there = self.world.azure_time()
                break
            except (OSError, ValueError, TypeError, KeyError):
                self.pause(30)
        else:
            raise Stop("The time could not be read from Azure, so nothing is sent.", 2)
        if abs(there - self.clock.now()) > CLOCKS_APART:
            raise Stop("The clock of this computer and the one of Azure are more than 2 minutes apart, so nothing is sent. Set the clock, then start again.", 2)

    def cost(self, rate: Decimal, last_way: bool = True) -> Decimal:
        """From before the pool exists until its last computer is gone in the worst way, and all the rest of the setup."""
        return money(rate * Decimal(minutes_on(self.args.kind, last_way)) / 60 + OTHER_COSTS)

    def consent(self, rate: Decimal, highest: Decimal) -> None:
        a = self.args
        self.say(f"Run: one {a.kind}. Region: {a.region}. Computer: {VM_SIZE}, one, at ${rate} an hour" + (" (the price of 2026-12-31; a dry run reads none)." if self.command is None else f", {self.world.prices.when()}."))
        minutes = minutes_on(a.kind)
        self.say(f"Time limit: {MINUTES[a.kind]} minutes, held by Azure. The computer can be on for {minutes} minutes at most, with its start, its end, and {ENDING + LAST_TRY + CALLS + DELETION} minutes in case Azure does not end it at once: ${money(rate * minutes / 60)}. Network and storage: ${OTHER_COSTS} at most.")
        self.say(f"HIGHEST COST: ${highest}. Your cap: ${a.cap}. Spent before, estimated: ${a.spent}.")
        if a.account_group:
            self.say(f"The pool is made in the Batch account that stays ({a.account_group}), and the last way of ending a computer, to delete its account, does not exist there. If Azure does not end it, a person must, in the portal.")
        self.say("It is an estimate. It is no bound if Azure's own scaling fails while this computer is off, and a result that waits in Azure costs a little each day.")
        ordinary = self.cost(rate, last_way=False)
        if a.kind in OVER_IN_THE_LAST_WAY and ordinary <= a.cap < highest:
            self.say(f"OVER YOUR CAP in one case: ${ordinary} is the most when Azure ends the computer as it is asked to. Only when it does not, the cost can reach ${highest}.")
        elif highest > a.cap:
            raise Stop("The highest cost is over the cap. Nothing was made.", 2)
        if a.spent >= STOP_AT or a.spent + highest > ALL_RUNS:
            raise Stop(f"The sum of all runs would pass its limit (nothing new at ${STOP_AT}, ${ALL_RUNS} in all). Nothing was made.", 2)
        if self.command is None:
            return
        if a.approve is not None:
            if a.approve != f"{a.kind}:{a.cap}":
                raise Stop("--approve does not name this run and this cap. Nothing was made.", 2)
            self.say(f"Approved on the command line: {a.kind}, cap ${a.cap}.")
        elif self.world.ask(f"To start it, type the highest cost ({highest}): ").strip() != str(highest):
            raise Stop("The amount was not typed. Nothing was made.", 2)

    # -- the run ---------------------------------------------------------------------------------------------------------------------------------------

    def go(self) -> int:
        a = self.args
        digest = check_bundle(Path(a.bundle))
        found = self.product("check", a.project, a.kind, a.local_run or "-")
        self.say(f"Case: the {a.kind} run of this computer at {found['speedMs']:g} m/s and {found['angleDeg']:g} deg; {found['files']} files, {found['bytes']} bytes to send.")
        self.find_subscription()
        person, family = self.ready()
        stays = self.look_at_account(a.account_group, family) if a.account_group else {}
        rate = DRY_PRICE if self.command is None else self.world.price(a.region)
        highest = self.cost(rate)
        self.check_clock()
        self.consent(rate, highest)

        mark, short = secrets.token_hex(16), secrets.token_hex(6)
        group = PREFIX + short
        if self.az("Look whether the name is free", "group", "exists", "--name", group, want=bool):
            raise Stop("A group with the new name exists already. Nothing was made. Start again.", 2)
        Path(a.folder).mkdir(parents=True, exist_ok=True)
        self.keep(group=group, mark=mark, subscription=self.here(mark), region=a.region, pool=pool_of(short, a.account_group or ""), batch="cfdwbatch" + short, store="cfdwstore" + short, kind=a.kind, minutes=MINUTES[a.kind], started=stamp(self.clock.now()), rate=str(rate), highestCost=str(highest),
                  cap=str(a.cap), spent=str(a.spent), localRunId=found["localRunId"])
        if stays:
            self.keep(**stays)
        self.write_mark(**({"accountGroup": a.account_group, "region": a.region} if stays else {}))
        self.hide_names()

        code, stopped = 1, False
        self.made = True
        try:
            self.set_up(person, family, digest)
            self.send(family, rate, highest)
        except Stop as e:
            code = 4 if e.code == 4 else 1   # 2 would say that nothing was made
            self.say("STOPPED: " + str(e))
        except KeyboardInterrupt:
            stopped = True
            self.say("STOPPED by you.")
        except Exception as e:   # an answer of a shape that nobody expected, a full disk: the end must follow all the same
            self.fault(e)
        return self.end(code, stopped)

    def write_mark(self, **more: Any) -> None:
        """This computer writes down which group it makes, before it makes it: with no mark here nothing deletes it."""
        if self.command is None:
            return
        group, mark = self.record["group"], self.record["mark"]
        self.world.home.mkdir(parents=True, exist_ok=True)
        path = self.world.home / "burst-runs.json"
        there = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}
        write(path, there | {group: sealed({"group": group, "mark": mark, "subscription": self.here(mark), "cap": self.record["cap"], "made": stamp(self.clock.now()), "folder": str(Path(self.args.folder)), **more})})

    def look_at_account(self, group: str, family: str) -> dict[str, str]:
        """The Batch account that stays: marked as one, with enough cores, and empty. Nothing is made before that was read."""
        batch = self.hide(batch_of(group), "(batch account)")
        if not self.is_account(group):
            raise Stop("The group of --account-group does not say that it holds a Batch account that stays. Nothing was made.", 2)
        account = self.az("Read the core limit", "batch", "account", "show", "--name", batch, "--resource-group", group, want=dict)
        cores, pools, endpoint = *self.limits_of(account, family), "https://" + account["accountendpoint"]
        if not account_of(batch, endpoint) or f".{self.args.region}." not in endpoint:
            raise Stop("The address of the Batch account is not one of this account and this region. Nothing was made.", 2)
        if cores < CORES or pools < 1:
            raise Stop(f"The Batch account that stays may have {cores} cores of this kind and {pools} pools, and a run needs {CORES} cores and 1 pool. Nothing was made. {self.how_to_ask()}", 4)
        self.environment |= {"AZURE_BATCH_ACCOUNT": batch, "AZURE_BATCH_ENDPOINT": endpoint}
        if self.pools_there() or self.az("Look for jobs in the account", "batch", "job", "list", want=list):
            self.say("A COMPUTER MAY STILL BE ON in the Batch account that stays: ", group)
            raise Stop("It holds a pool or a job, of a run that still goes on or that was not cleaned. Nothing was made. Run `clean` on the computer that started it.", 5)
        return {"accountGroup": group, "batch": batch, "endpoint": endpoint}

    def pools_there(self) -> list[str]:
        return [str(p.get("id")) for p in self.az("Look for pools in the account", "batch", "pool", "list", want=list)]

    def is_account(self, group: str) -> bool:
        """Whether the group, or the list, shows the mark of an account that stays."""
        with contextlib.suppress(AzError):
            if "cfdw=" + str(self.tags_of(group).get("cfdw")) == ACCOUNT_TAG:
                return True
        return any(g.get("name") == group and self.is_here(g, group) for g in self.az("Look for the accounts that stay", "group", "list", "--tag", ACCOUNT_TAG, want=list))

    def how_to_ask(self) -> str:
        return (f"To ask for more, a person opens the Azure portal, Help + support, Create a support request, 'Service and subscription limits (quotas)', quota type Batch, and asks for {CORES} dedicated cores of the Ddv5 series "
                f"and for 1 pool in {self.args.region}.")

    def limits_of(self, account: dict[str, Any], family: str) -> tuple[int, int]:
        """How many cores of this kind, and how many pools, Azure gives to a Batch account. A new one can have none of either (seen in 51 regions on 2027-01-01)."""
        cores = int(account["dedicatedcorequota"])
        if account.get("dedicatedcorequotapervmfamilyenforced"):
            cores = min(cores, next((int(f["corequota"]) for f in account["dedicatedcorequotapervmfamily"] if f["name"].lower() == family.lower()), 0))
        return cores, int(account["poolquota"])

    def hide_names(self) -> None:
        for key, word in (("group", "(group)"), ("batch", "(batch account)"), ("store", "(storage account)")):
            self.hide(self.record[key], word)

    def resume(self) -> int:
        """Goes on with a run that an earlier start sent: looks that it has an end, waits if it still runs, brings the result, and only then deletes."""
        try:
            self.record = self.read_record(self.folder)
        except (Unknown, FileNotFoundError) as e:
            self.record = {}
            named = [name for name, made in self.marks().items() if made and Path(made["folder"]) == self.folder]
            if not named and isinstance(e, FileNotFoundError):
                raise Stop("--folder is not the folder of a run.", 2) from None
            if not named:   # the last word names those that are known here
                with contextlib.suppress(OSError, ValueError, AttributeError, TypeError, KeyError):
                    named = [json.loads((self.folder / "run.json").read_text(encoding="utf-8"))["group"]]
                self.unknown(named[0] if named else "", "the record in the folder of this run is damaged")
            raise Stop("What this computer wrote down of this run cannot be believed, so nothing was touched.", 5) from None
        self.hide_names()
        group, mark = self.record["group"], self.record["mark"]
        if (made := self.marks().get(group)) is not None and made.get("way", "") != self.WAY:
            raise Stop("This run went the other way. Start it " + ("without --way." if self.WAY else "with --way machine."), 5)
        if made is not None and any(made.get(k) != self.record[k] for k in ("group", "mark", "subscription")):   # a mark that is lost is no damage: the record has it too
            raise Stop("The list of the groups of this computer is damaged where it names this run, so nothing was touched.", 5)
        self.fetched = {group: {"group": group, "mark": mark, "subscription": self.record["subscription"], "cap": self.record["cap"], "made": self.record["started"], "folder": str(self.folder)}}
        self.find_subscription()
        if self.record["subscription"] != self.here(mark):
            raise Stop("This run stands in another subscription than the one that this start reads. Nothing was touched.", 5)
        self.first_look()
        if self.is_absent(group):
            self.times()
            if self.account_group and not self.leave_account():
                raise Stop("The group of this run is not in Azure any more, but its pool or its job still stands in the Batch account that stays. Run `clean`.", 5)
            self.settle(group)
            self.say("The group of this run is not in Azure any more.")
            if whole(self.folder / "back", self.record.get("runId") or ""):
                return 1
            self.collect()
            return self.compare()
        if not self.is_ours(group, mark):
            raise Stop("The group with this name does not carry the mark of this run. Nothing was touched.", 2)
        if not self.record.get("jobId"):
            return self.never_sent()
        self.made = self.bills = True
        self.times()
        self.verify()
        return self.finish(stopped=False)

    def never_sent(self) -> int:
        raise Stop("This run never sent a job, so there is no result. Run `clean`.", 2)

    def first_look(self) -> None:
        """What a `fetch` does before it looks at its own run. In Batch nothing."""

    def times(self) -> None:
        """What the record knows of the computer, and which Batch account the next calls mean."""
        self.node_on, self.node_off = (datetime.fromisoformat(self.record[k]) if self.record.get(k) else None for k in ("nodeOn", "nodeOff"))
        for key in ("AZURE_BATCH_ACCOUNT", "AZURE_BATCH_ENDPOINT"):
            self.environment.pop(key, None)
        if self.record.get("endpoint"):
            self.environment |= {"AZURE_BATCH_ACCOUNT": self.record["batch"], "AZURE_BATCH_ENDPOINT": self.record["endpoint"]}

    def verify(self) -> None:
        """An earlier start may have ended before it read what bounds the computer. So that is read first; when it cannot be, `refused` says why, and the computer is ended before anything is waited for."""
        if self.node_off is not None:
            return
        read = self.reads(lambda: self.is_off() or self.pool_ends())
        if self.node_off is not None:
            return
        if not read:
            self.refused = "The end of the pool could not be read."
        elif self.clock.now() > datetime.fromisoformat(self.record["poolEnd"]):
            self.refused = f"The end of the pool was {self.record['poolEnd']}, and the pool is still there."
        else:
            self.check_limit(self.record["jobId"], looks=3, apart=5)

    def set_up(self, person: str, family: str, digest: str) -> None:
        group, batch, store = self.record["group"], self.record["batch"], self.record["store"]
        self.say("1. The group, and the Batch account alone. It costs nothing, and its core limit can be read only once it exists.")
        self.az("Make the group", "group", "create", "--name", group, "--location", self.args.region, "--tags", TAG, "run=" + self.record["mark"], "result=none")
        if not self.reads(lambda: self.is_ours(group, self.record["mark"]) and self.tags_of(group).get("result") == "none"):
            raise Stop("The group does not say that it carries the mark of this run, so nothing is put into it. An empty group costs nothing.")
        if not self.account_group:
            self.new_account(group, batch, family)
        self.environment |= {"AZURE_BATCH_ACCOUNT": batch, "AZURE_BATCH_ENDPOINT": self.record["endpoint"]}
        images = [i for i in self.az("Read the images", "batch", "pool", "supported-images", "list", want=list)
                  if i["nodeagentskuid"] == "batch.node.ubuntu 24.04" and i.get("verificationtype") == "verified" and i["imagereference"]["sku"] == "server" and i["imagereference"]["publisher"].lower() == "canonical"]
        if len(images) != 1:
            raise Stop(f"Batch shows {len(images)} verified server images of Ubuntu 24.04, and exactly one is expected. Nothing was started.")
        image = images[0]["imagereference"]
        self.say("2. The rest of the setup: network, storage, node identity, roles and the budget alert. About 10 minutes.")
        self.bills = True
        self.keep(setupAt=stamp(self.clock.now()))
        self.deploy("setup", {"batchAccount": batch, "storageAccount": store, "person": person, "alertAddress": self.args.alert, "budget": str(int(self.args.cap)), "budgetStart": self.clock.now().strftime("%Y-%m-01")})
        if not self.reads(lambda: self.rights_are_as_asked(person), **SLOW):
            raise Stop("Azure does not show exactly the five rights that the setup asks for, so nothing is sent.")
        if not self.reads(self.files_expire, **SLOW):
            raise Stop(f"Azure does not show the rule that deletes the files after {FILES_LIVE_DAYS} days, so nothing is sent.")
        self.say("3. The solver goes up. New roles can take some minutes to hold, so a refusal is tried again for a while.")
        self.upload("image", self.args.bundle, "bundle")
        # The pool comes last, so that its end is counted from here and not from a setup of unknown length.
        self.check_clock()
        end = self.clock.now() + timedelta(minutes=self.record["minutes"] + POOL_SLACK)
        self.keep(poolEnd=stamp(end))
        self.say(f"4. The pool, with no computer in it. After {stamp(end)} it wants none, whatever happens here.")
        self.deploy("pool", {"batchAccount": batch, "poolEnd": stamp(end), "bundleSha256": digest, "vmSize": VM_SIZE, "imagePublisher": image["publisher"], "imageOffer": image["offer"], "imageSku": image["sku"],
                             "nodeAgent": images[0]["nodeagentskuid"]})
        if not self.reads(self.pool_is_bound):
            raise Stop("The pool does not say that it is empty and that it ends when it should, so nothing is sent.")
        if self.account_group and not self.reads(lambda: self.pools_there() == [self.pool]):
            raise Stop("Another run uses the Batch account that stays, or its pools could not be read. This one takes its own pool away.")

    def new_account(self, group: str, batch: str, family: str) -> None:
        self.deploy("account", {"batchAccount": batch})
        account = self.az("Read the core limit", "batch", "account", "show", "--name", batch, "--resource-group", group, want=dict)
        cores, pools = self.limits_of(account, family)
        self.say(f"Limits of a new Batch account here: {cores} cores and {pools} pools. Needed: {CORES} cores and 1 pool.")
        if cores < CORES or pools < 1:
            raise Stop(f"Azure gives a new Batch account {cores} cores of this kind and {pools} pools, and a run needs {CORES} cores and 1 pool. Nothing was started. {self.how_to_ask()}", 4)
        if not account_of(batch, "https://" + account["accountendpoint"]):
            raise Stop("The address of the Batch account is not one of this account, so nothing is put into it.")
        self.keep(endpoint="https://" + account["accountendpoint"])

    def rights_are_as_asked(self, person: str) -> bool:
        """The rights inside the group, and at the Batch account when that one stays, are those of setup.json and no more: the node reads two containers and writes one, the person writes files and starts jobs."""
        named = {k.lower(): GUID.findall(v)[0] for k, v in json.loads((HERE / "setup.json").read_text(encoding="utf-8"))["variables"].items() if GUID.search(v)}
        group, other, store = f"/resourcegroups/{self.record['group']}/".lower(), f"/resourcegroups/{self.account_group or self.record['group']}/".lower(), f"microsoft.storage/storageaccounts/{self.record['store']}"
        found = [(r["principaltype"], r["principalid"], r["roledefinitionid"].lower().rpartition("/")[2], (r["scope"].lower() + "/").partition(group if group in r["scope"].lower() else other)[2].removeprefix("providers/").strip("/"))
                 for r in self.az("Read the rights in the group", "role", "assignment", "list", "--all", "--fill-principal-name", "false", want=list, minutes=5) if group in (at := r["scope"].lower() + "/") or other in at]
        node = {who for kind, who, *_ in found if kind == "ServicePrincipal"}
        return len(node) == 1 and all(node) and sorted((kind, role, where) for kind, _, role, where in found) == sorted([
            *(("ServicePrincipal", named[role], f"{store}/blobservices/default/containers/{name}") for name, role in (("image", "blobreader"), ("case", "blobreader"), ("out", "blobcontributor"))),
            ("User", named["blobcontributor"], store), ("User", named["jobsubmitter"], f"microsoft.batch/batchaccounts/{self.record['batch']}")]) and {who for kind, who, *_ in found if kind == "User"} == {person}

    def files_expire(self) -> bool:
        """The storage has one rule, it is on, and it deletes the files of the case and of the result after seven days: not never, and not sooner."""
        rule, = self.az("Read the rule of the storage", "storage", "account", "management-policy", "show", "--account-name", self.record["store"], "--resource-group", self.record["group"], want=dict)["policy"]["rules"]
        of = rule["definition"]
        return rule["enabled"] is True and sorted(of["filters"]["prefixmatch"]) == ["case/", "out/"] and of["filters"]["blobtypes"] == ["blockBlob"] and of["actions"]["baseblob"]["delete"]["daysaftermodificationgreaterthan"] == FILES_LIVE_DAYS

    def pool_is_bound(self) -> bool:
        """The pool holds no computer now, and it has its end."""
        return self.pool_ends(empty=True)

    def pool_ends(self, empty: bool = False) -> bool:
        """The scaling of the pool is on, and the formula that Azure keeps for it names its end and lets it want one computer at most."""
        try:
            pool = self.az("Look at the pool", "batch", "pool", "show", "--pool-id", self.pool, want=dict)
        except AzError as e:
            if e.code != "PoolNotFound":
                raise
            return False
        formula = str(pool.get("autoscaleformula") or "")
        return (not empty or pool.get("currentdedicatednodes") == 0) and pool.get("enableautoscale") is True and f'time("{self.record["poolEnd"]}")' in formula and "over ? 0 : min(1, tasks)" in formula and "$TargetLowPriorityNodes = 0" in formula

    def deploy(self, name: str, values: dict[str, str]) -> None:
        where = self.record["group"]
        if self.account_group:
            values |= {"setup": {"accountGroup": self.account_group}, "pool": {"poolName": self.pool, "runGroup": where}}[name]
            where = self.account_group if name == "pool" else where
        self.az(f"Make the {name}", "deployment", "group", "create", "--resource-group", where, "--name", name, "--template-file", str(HERE / f"{name}.json"), "--parameters",
                *(f"{k}={v}" for k, v in values.items()), minutes=45)

    def upload(self, container: str, source: str, path: str | None) -> None:
        for attempt in range(1, 21):
            try:
                self.az("Send files", "storage", "blob", "upload-batch", "--auth-mode", "login", "--account-name", self.record["store"], "--destination", container, *(["--destination-path", path] if path else []),
                        "--source", source, "--overwrite", "true", "--no-progress", minutes=60)
                return
            except AzError:
                if attempt == 20:
                    raise
                self.pause(30)

    def send(self, family: str, rate: Decimal, highest: Decimal) -> None:
        a, folder, group = self.args, Path(self.args.folder), self.record["group"]
        write(folder / "terms.json", {"subscriptionId": self.subscription, "region": a.region, "resourceGroup": group, "batchAccount": self.record["batch"], "storageAccount": self.record["store"], "poolId": self.pool,
                                      "vmSize": VM_SIZE, "vmFamily": family, "cores": CORES, "timeLimitMinutes": self.record["minutes"], "hourlyRate": float(rate), "otherCosts": float(OTHER_COSTS), "limit": float(a.cap)})
        sent = self.product("prepare", a.project, a.kind, a.local_run or "-", str(folder / "terms.json"), str(folder))
        if Decimal(str(sent["highestCost"])) > highest:
            raise Stop("The product counts a higher cost than the one that was approved, so nothing was started.")
        self.say("5. The case goes up, then the one request that starts the run.")
        self.upload("case", str(folder / "send" / "case"), None)
        # From here on a result may stand in Azure that is nowhere else. The mark in Azure and the one on the disk come before the request.
        self.az("Mark the group", "group", "update", "--name", group, "--set", "tags.result=pending")
        if not self.reads(lambda: self.tags_of(group).get("result") == "pending"):
            raise Stop("The group does not say that a result is to come, so nothing is sent: a later `clean` could give the result up.")
        for attempt in range(1, 11):
            if self.clock.now() + timedelta(minutes=self.record["minutes"] + LATE) > datetime.fromisoformat(self.record["poolEnd"]):
                raise Stop("The setup took too long: the pool would end before the run could. Nothing was started. Start again.")
            self.keep(jobId=sent["jobId"], runId=sent["runId"], sentAt=stamp(self.clock.now()))
            self.note_job(sent["jobId"])
            try:
                self.az("Start the job", "batch", "job", "create", "--json-file", str(folder / "send" / "job.json"))
                break
            except AzError as failed:
                # The id is fixed, so a second request can never make a second job. It is sent only when Azure says that there is none, and its refusal can say that there is one.
                if failed.code == "JobExists":
                    break
                try:
                    self.az("Look for the job", "batch", "job", "show", "--job-id", sent["jobId"], want=dict)
                    break
                except AzError as looked:
                    if looked.code != "JobNotFound":
                        self.say("Azure does not answer, so it is not known whether the job is there. It is looked for again.")
                        break
                    self.keep(jobId=None, sentAt=None)
                    if attempt == 10:
                        raise failed from None
                self.pause(30)
        self.check_limit(sent["jobId"], **SLOW)

    def note_job(self, job: str) -> None:
        """In an account that stays the job must be found by its name also when the folder of the run is lost."""
        if self.account_group and self.command is not None:
            path = self.world.home / "burst-runs.json"
            there = json.loads(path.read_text(encoding="utf-8"))
            write(path, there | {self.record["group"]: sealed(there[self.record["group"]] | {"jobId": job})})

    def check_limit(self, job: str, looks: int, apart: float) -> None:
        """The limit that Azure keeps for the job, and not the one that was asked for."""
        kept: list[int] = []

        def read() -> bool:
            said = self.az("Read the limit of the job", "batch", "job", "show", "--job-id", job, want=dict)
            minutes = minutes_of(str((said.get("constraints") or {}).get("maxwallclocktime") or ""))
            if minutes is not None:
                kept.append(minutes)
            return minutes is not None and minutes <= self.record["minutes"]
        if self.reads(read, looks, apart):
            self.say(f"The job is there. Azure ends it by itself after {kept[-1]} minutes, with this computer on or off.")
        elif kept:
            self.refused = "Azure keeps a longer limit for the job than the one that was asked for."
        else:
            self.refused = "The limit that Azure keeps for the job could not be read."

    def wait(self) -> str:
        """
        Until Azure says twice that the job has ended: then the answer is empty. Else why it is not waited for any more. A question with no answer ends nothing before the time at which the job must be over;
        from then on the computer is ended, whatever was or was not read, and the result is looked for all the same.
        """
        job, sent, limit = self.record["jobId"], datetime.fromisoformat(self.record["sentAt"]), timedelta(minutes=self.record["minutes"])
        self.node_none = self.node_none or sent
        last, bad, without, over, until = "", 0, 0, 0, sent + limit + timedelta(minutes=LATE)
        if self.refused:
            return self.refused
        self.say(f"It is waited for until {stamp(until)} at most. Then this command ends the computer itself.")
        while True:
            now = self.clock.now()
            try:
                state = self.az("Look at the job", "batch", "job", "show", "--job-id", job, want=dict, has="state")["state"]
                without = 0
                over = over + 1 if state == "completed" else 0
                if over == 2:
                    self.ended(job)
                    return ""
                if over:   # one answer alone would end a run that still goes on
                    self.pause(5)
                    continue
                nodes, kinds, errors = self.look_at_pool()
                if nodes and self.node_on is None:
                    self.node_on = self.node_none   # it can have come right after the last look that saw none, however long ago that was
                    self.keep(must=False, nodeOn=stamp(self.node_on))
                elif not nodes:
                    self.node_none = now
                line = f"job {state}, computers {nodes}{' (' + ', '.join(kinds) + ')' if kinds else ''}" + (f", Azure could not give one: {', '.join(errors)}" if errors else "")
                if line != last:
                    self.say(line)
                    last = line
                bad = bad + 1 if any(k in ("unusable", "starttaskfailed", "unknown") for k in kinds) or (errors and not nodes) else 0
                if bad >= 10:
                    return "The computer in Azure is of no use for ten minutes now, and it may bill."
                if self.node_on is None and now - sent > timedelta(minutes=35):
                    return "No computer came in 35 minutes."
            except AzError as e:
                without = without + 1 if e.code == "JobNotFound" else 0
                if without == 2:
                    return "Azure says twice that there is no job of this run."
                if last != e.code:
                    self.say(f"No good answer now ({e.code}). It is asked again until {stamp(until)}.")
                    last = e.code
            if now > until:
                return "The job must be over by its limit, and its end was not read."
            self.pause(POLL_S)

    def look_at_pool(self) -> tuple[int, list[str], list[str]]:
        try:
            pool = self.az("Look at the pool", "batch", "pool", "show", "--pool-id", self.pool, want=dict, has="currentdedicatednodes")
        except AzError as e:
            if e.code == "PoolNotFound":
                return 0, [], []
            raise
        nodes = int(pool["currentdedicatednodes"])
        there = self.az("Look at the computer", "batch", "node", "list", "--pool-id", self.pool, want=list) if nodes else []
        for node in there:   # the setup asks for the latest image; this is the one that came
            version = ((node.get("virtualmachineinfo") or {}).get("imagereference") or {}).get("exactversion")
            if version and self.record.get("imageVersion") != version:
                self.keep(must=False, imageVersion=version)
                self.say(f"Image of the computer: version {version}.")
        return nodes, [str(n.get("state") or "not read") for n in there], [str(e.get("code")) for e in pool.get("resizeerrors") or []]

    def ended(self, job: str) -> None:
        """How the task ended, and its own words: they are on the computer, so they come before it goes. Nothing here can stop the run."""
        folder = Path(self.args.folder)
        try:
            done = self.az("Read how the task ended", "batch", "task", "show", "--job-id", job, "--task-id", JOB_TASK, want=dict)["executioninfo"]
            failure = done.get("failureinfo") or {}
            self.say(f"The task ended with {done.get('exitcode')}" + (f" ({failure.get('code')})" if failure else "") + f"; it ran from {done.get('starttime')} to {done.get('endtime')}.")
            write(folder / "task.json", {k: done.get(k.lower()) for k in ("exitCode", "startTime", "endTime", "retryCount", "requeueCount")} | {"failure": failure.get("code"), "imageVersion": self.record.get("imageVersion", "Not recorded")})
            for name in ("stdout.txt", "stderr.txt"):
                raw = folder / (name + ".raw")
                try:
                    self.az("Bring the task's own words", "batch", "task", "file", "download", "--job-id", job, "--task-id", JOB_TASK, "--file-path", name, "--destination", str(raw))
                    if raw.exists():
                        lines = raw.read_text(encoding="utf-8", errors="replace").splitlines()
                        shown = [self.clean(line) for line in lines if LINES.match(line)]
                        (folder / name).write_text("\n".join([*shown, f"({len(lines) - len(shown)} of {len(lines)} lines are not of a kind that is kept)"]) + "\n", encoding="utf-8", newline="\n")
                finally:
                    with contextlib.suppress(OSError):   # what this misses, the end sweeps
                        raw.unlink(missing_ok=True)
        except (AzError, OSError, KeyError, TypeError) as e:
            self.say(f"How the task ended could not be read or written in full ({e.code if isinstance(e, AzError) else type(e).__name__}).")

    # -- the end of a run that was sent -------------------------------------------------------------------------------------------------------------------

    def end(self, code: int, stopped: bool) -> int:
        """Every way out after the first request goes through here."""
        return self.finish(stopped) if self.record.get("jobId") else self.close(code, "none")

    def finish(self, stopped: bool) -> int:
        """The computer goes first, because it costs. The files stay until the product has taken them, or until Azure was read and has none."""
        why, result = "", "kept"
        try:
            self.cleaning = False
            why = "STOPPED by you." if stopped else self.wait()
        except KeyboardInterrupt:
            why = "STOPPED by you."
        except Exception as e:
            self.fault(e)
            why = "The wait ended by a fault."
        try:
            self.cleaning = False   # one more Ctrl+C ends the look for the result, and the result stays in Azure
            if why:
                self.say(why + " The computer in Azure goes first. The files stay until they were looked at.")
                self.stop_work()
            result = self.fetch()
        except KeyboardInterrupt:
            self.say("STOPPED by you, before the result was here.")
        except Exception as e:
            self.fault(e)
        self.cleaning = True
        return self.stay() if result == "kept" else self.close(1, result)

    def stop_work(self) -> None:
        with contextlib.suppress(AzError):   # without its pool the job does nothing
            self.az("End the job", "batch", "job", "stop", "--job-id", self.record["jobId"])

    def end_computer(self, total: timedelta) -> str:
        """
        `gone` when it was read that no computer is on. Until then nothing else is waited for or brought. When Azure answered for ENDING minutes on end and it was not read as gone: `stuck` when Azure
        shows a computer and nothing speaks against it, `unclear` when it shows none and does not say either that there is none.
        `silent` when `total` is over and no answer, or not enough of them, came: an hour without a network is no reason to give a result up.
        """
        if self.node_off is not None:
            return "gone"
        begun, first, last = self.clock.now(), None, None
        self.say(f"The computer is ended first, and nothing is waited for or brought before that. When Azure answers for {ENDING} minutes and still shows it as on, the result has {LAST_TRY} minutes more, and then {'a person must end it in the portal' if self.account_group else 'its group is deleted'}, "
                 f"with the result or without. While Azure does not answer, it is tried until {stamp(begun + total)}.")
        while True:
            look = self.drop_pool()
            now = self.clock.now()
            if look == "gone":
                return look
            if look == "silent" or last is not None and now - last > timedelta(minutes=10):   # no answer, or this computer slept: the time counts from the next answer on
                first = None
            if look != "silent":
                first, last = first or now, now
                if now - first >= timedelta(minutes=ENDING):
                    return look
            if now - begun >= total:
                return "silent"
            self.pause(POLL_S)

    def drop_pool(self) -> str:
        """Asks once for the end of the pool, and looks. `gone`, `stuck`, `unclear` (as `end_computer` says), or `silent` when Azure does not even show that the group is ours."""
        try:
            if not self.carries(self.record["group"], self.record["mark"]):
                return "silent"
        except AzError:
            return "silent"
        with contextlib.suppress(AzError):
            self.az("Delete the pool", "batch", "pool", "delete", "--pool-id", self.pool, "--yes")
        if self.is_off(asked=True):
            return "gone"
        pool, computers = self.signs
        return "stuck" if pool is not False and (computers or computers is None and self.counted > 0) else "unclear"

    def is_off(self, asked: bool = False) -> bool:
        """
        Whether two different questions say that no computer is on: the pool itself, and the computers in it. When its deletion was `asked` for, a pool that is past its end and says that it holds none counts
        as no pool. What each said stays in `signs`: there, not there, or None when it was not read.
        """
        pool = computers = None
        self.counted = 0
        try:
            said = self.az("Look at the pool", "batch", "pool", "show", "--pool-id", self.pool, want=dict)
            self.counted = int(said.get("currentdedicatednodes") or 0) if isinstance(said.get("currentdedicatednodes"), int) else 0
            over = not self.account_group and bool(self.record.get("poolEnd")) and self.clock.now() > datetime.fromisoformat(self.record["poolEnd"])
            pool = not (asked and over and said.get("currentdedicatednodes") == 0 and said.get("allocationstate") == "steady")
        except AzError as e:
            pool = False if e.code == "PoolNotFound" else None
        if asked or pool is False:
            try:
                computers = bool(self.az("Look at the computer", "batch", "node", "list", "--pool-id", self.pool, want=list)) or (False if asked else None)   # an empty list can mean: not yet
            except AzError as e:
                computers = False if e.code == "PoolNotFound" else None
        self.signs = pool, computers
        if self.signs == (False, False):
            self.node_off = self.clock.now()
            self.keep(must=False, nodeOff=stamp(self.node_off))
            self.say("No computer is on: Azure was asked for the pool and for the computers in it, and there is none.")
        return self.node_off is not None

    def bring(self, everything: bool, minutes: float) -> str | None:
        """Lists the result and brings it to `back`. None when there is no file; empty when all of it is here; else what is wrong."""
        job, store = self.record["jobId"], self.record["store"]
        there = self.az("List the result", "storage", "blob", "list", "--auth-mode", "login", "--account-name", store, "--container-name", "out",
                        *([] if everything else ["--prefix", job + "/"]), want=list)   # by the name of the job, or all that is there
        there = [f for f in there if not str(f.get("name")).startswith("words/")]   # how far a plain machine was: no part of a result
        if not there and self.command is not None:
            return None
        raw, back = self.folder / "raw", self.folder / "back"
        raw.mkdir(exist_ok=True)
        self.az("Bring the result", "storage", "blob", "download-batch", "--auth-mode", "login", "--account-name", store, "--source", "out", "--pattern", job + "/*", "--destination", str(raw),
                "--overwrite", "true", "--no-progress", minutes=minutes)
        if self.command is None:
            return None
        back.mkdir(exist_ok=True)
        for path in (raw / job).glob("*"):
            path.replace(back / path.name)
        return whole(back, self.record["runId"])

    def fetch(self) -> str:
        """
        `here`: the files are here twice and the product has taken them. `none`: Azure was read, holds no file of this run, and no computer is left to write one. `copied` and `lost`: the group must go,
        because nothing else ends its computer. Else `kept`.
        """
        until = self.clock.now() + timedelta(hours=KEEP_HOURS)
        how = self.end_computer(timedelta(hours=KEEP_HOURS))
        if how in ("stuck", "unclear"):
            how = self.last_try()
        if how != "gone":
            return "kept" if how == "silent" or how == "lost" and self.account_group else how   # the group does not take the computer along there, so it may keep the result
        self.say(f"6. The result comes back. With no answer it is tried again until {stamp(until)}. Nothing more in Azure is deleted before it is here.")
        empty, bad, last = 0, 0, ""
        while self.clock.now() <= until:
            try:
                problem = self.bring(everything=empty > 0, minutes=60)
                if problem is None:
                    empty += 1
                    if empty == 2 or self.command is None:
                        self.say("NO RESULT: Azure was read twice and holds no file of this run, and no computer is left that could write one.")
                        return "none"
                elif not problem:
                    return self.take()
                else:
                    bad += 1
                    if bad == 3:
                        self.say(f"NO GOOD RESULT: Azure was read three times, and {problem}. It is not deleted.")
                        return "kept"
            except AzError as e:
                if last != e.code:
                    self.say(f"The result does not come now ({e.code}). It is tried again.")
                    last = e.code
            except OSError as e:
                self.say(f"This computer could not store the result ({type(e).__name__}). It is not deleted in Azure.")
                return "kept"
            self.pause(POLL_S)
        self.say(f"The result did not come in {KEEP_HOURS} hours. It is not deleted.")
        return "kept"

    def last_try(self) -> str:
        """
        The computer was not read as gone. The result has LAST_TRY minutes more, and only minutes in which Azure answers count. Right before it would be given up the computer is looked for once more: `gone`,
        and the ordinary way goes on; `lost` only when Azure still shows it as on; `kept` when it shows none and does not say so either. `copied` and `here`: the result came.
        """
        begun, left, empty = self.clock.now(), timedelta(minutes=LAST_TRY), 0
        self.say(f"AZURE DOES NOT END THE COMPUTER, or does not say so. The result is tried for now, {LAST_TRY} minutes at most. " + (
            "The computer is in a Batch account that stays, and this command may not delete that. End it in the portal." if self.account_group else "If Azure shows the computer as on after that, its whole group is deleted, and what is not here is lost."))
        while self.clock.now() - begun < timedelta(hours=KEEP_HOURS):
            at, came = self.clock.now(), False
            with contextlib.suppress(AzError, OSError):
                problem = self.bring(everything=empty > 0, minutes=max(left.total_seconds() / 60, 0.1))
                came, empty = problem == "", empty + 1 if problem is None else 0
            look = self.drop_pool()
            if look == "gone":
                return look
            if came:
                return ("copied" if self.twice() else "kept") if look == "stuck" else self.take()
            if look != "silent":
                left -= self.clock.now() - at + timedelta(seconds=10)
                if left <= timedelta(0) or empty >= 2:
                    for _ in range(2):   # one answer alone does not decide it
                        if look != "unclear":
                            break
                        self.pause(10)
                        look = self.drop_pool()
                    if look == "gone":
                        return look
                    if look == "stuck":
                        self.say("The result did not come in this time, or there was none, and Azure still shows the computer as on." if self.account_group else
                                 "THE RESULT IS LOST: it did not come in this time, or there was none, and Azure still shows the computer as on.")
                        return "lost"
                    self.say("Azure shows no computer, and does not say either that there is none. So nothing more is deleted.")
                    return "kept"
            self.pause(10)
        return "kept"

    def twice(self) -> bool:
        """After the group is gone these files exist nowhere else, so a second copy is made and compared."""
        back, second = self.folder / "back", self.second()
        try:
            shutil.copytree(back, second, dirs_exist_ok=True)
            problem = whole(second, self.record["runId"])
        except OSError as e:
            problem = type(e).__name__
        if problem:
            self.say(f"The result is here once, but no good second copy could be made ({problem}).")
            return False
        self.say(f"All {len(list(back.iterdir()))} files are here twice, and each is what the computer in Azure wrote.")
        return True

    def take(self) -> str:
        """Two copies, and the product must take them, before anything more is deleted."""
        if not self.twice():
            self.say("So it stays in Azure too.")
            return "kept"
        newer = json.loads((self.folder / "back" / "result.json").read_text(encoding="utf-8")).get("newerPackages") or []
        self.say("Packages that the image had in a newer version than the bundle (name, bundle, there): " + ("; ".join(newer) or "none") + ".")
        try:
            self.collect()
        except Stop as e:
            self.say(f"The product did not take the result, so it stays in Azure too. {e}")
            return "kept"
        self.keep(must=False, taken=stamp(self.clock.now()))
        self.cleaning = True   # nothing can be lost from here on, so a Ctrl+C does not stop the deletion
        self.say_it_is_here()
        return "here"

    def say_it_is_here(self) -> None:
        with contextlib.suppress(AzError):
            self.az("Mark the group", "group", "update", "--name", self.record["group"], "--set", "tags.result=here")
        if not self.reads(lambda: self.tags_of(self.record["group"]).get("result") == "here"):
            self.say("The group does not say yet that its result is here. Should its deletion fail now, `clean` keeps it until its name is given.")

    def second(self) -> Path:
        return self.folder.with_name(self.folder.name + "-second-copy")

    def stay(self) -> int:
        """KEPT: what still costs goes, as far as the result does not need it. The rest is said with its price and its dates."""
        self.cleaning = True
        self.end_computer(timedelta(minutes=5))
        self.sweep()
        self.say("KEPT: the result of this run stands in Azure. It was not taken here.")
        if self.node_off is None:
            self.may_be_on()
            self.say("Run `fetch` as soon as you can: it tries again to end the computer.")
        else:
            self.end_endpoints()
            now, compute = self.clock.now(), self.compute(self.node_off)
            a_day = REST_A_DAY + (0 if self.record.get("endpointsOff") else ENDPOINT_A_DAY * len(ENDPOINTS))
            left = Decimal(self.record["cap"]) - compute - self.waited(now)
            self.say(f"No computer is on. What is left costs about ${a_day} a day. With that the cap of ${self.record['cap']} is passed on {(now + timedelta(days=float(max(Decimal(0), left) / a_day))).date()}.")
        self.say(f"Azure deletes the files by itself from {(datetime.fromisoformat(self.record['sentAt']) + timedelta(days=FILES_LIVE_DAYS)).date()} on, {FILES_LIVE_DAYS} days after they were written.")
        self.say("To bring the result: burst_run.py fetch, with the same --folder. To give it up: burst_run.py clean --even-unfetched ", self.record["group"])
        self.count()
        return 6

    def may_be_on(self) -> None:
        """The end of the computer was not read, so its own price is what counts, and not that of the storage."""
        now, rate = self.clock.now(), Decimal(self.record["rate"])
        left = max(Decimal(0), Decimal(self.record["cap"]) - self.estimate(now)[0])
        self.say(f"A COMPUTER MAY STILL BE ON: its end was not read. It costs ${rate} an hour, ${money(rate * 24)} a day. It should go by itself at {self.record['poolEnd']}, if Azure's scaling works. "
                 f"If it does not, the cap of ${self.record['cap']} is passed at {stamp(now + timedelta(hours=float(left / rate)))}.")
        if self.account_group:
            self.say("It is in the Batch account that stays, and only its pool may be deleted there: ", self.account_group)

    def end_endpoints(self) -> None:
        """They serve the computer alone: this one reads the files by the public address of the storage, with its sign-in. Each is tried, and then it is read which are left."""
        if self.record.get("endpointsOff"):
            return
        group = self.record["group"]
        for name in self.ENDPOINTS:
            try:
                if not self.is_ours(group, self.record["mark"]):
                    self.say("The group does not carry the mark of this run any more, so nothing in it is touched.")
                    return
                self.az(f"Delete the private endpoint {name}", "network", "private-endpoint", "delete", "--name", name, "--resource-group", group)
            except AzError as e:
                self.say(f"{e}.")
        try:
            left = [e["name"] for e in self.az("Look which private endpoints are left", "network", "private-endpoint", "list", "--resource-group", group, want=list)]
        except AzError as e:
            self.say(f"{e}. So they count as still there.")
            return
        if left:
            self.say(f"Private endpoints that are still there and still cost: {', '.join(n for n in self.ENDPOINTS if n in left) or len(left)}.")
        else:
            self.keep(must=False, endpointsOff=stamp(self.clock.now()))
            self.say("Both private endpoints are gone. Only the computer needed them." if len(self.ENDPOINTS) > 1 else "The private endpoint is gone. Only the computer needed it.")

    def sweep(self) -> None:
        for pattern in PRIVATE_FILES:
            for path in Path(self.args.folder).glob(pattern):
                with contextlib.suppress(OSError):
                    path.unlink(missing_ok=True)

    def close(self, code: int, result: str) -> int:
        self.cleaning = True
        state = self.remove(self.record["group"], self.record["mark"]) if not self.account_group or self.leave_account() else "open"
        self.sweep()
        if self.command is None:
            self.say("DRY RUN: nothing was sent, nothing was made, and nothing was spent.")
            return 0
        if state == "open":
            self.still_costs()
        self.count()
        if result == "copied":   # the product was not waited for while the computer billed
            try:
                self.collect()
                result = "here"
            except Stop as e:
                self.say(f"The product did not take the result. Its files are here twice. {e}")
        if result == "here":
            with contextlib.suppress(OSError):   # the store holds the ids of the setup, encrypted, and the row stands in the project now
                for name in ("azure-places.dat", "azure-places.lock"):
                    (Path(self.args.folder) / name).unlink(missing_ok=True)
            code = self.compare()
        return {"gone": code, "open": 5, "foreign": 2, "kept": 6}[state]

    def reads(self, true: Callable[[], bool], looks: int = 3, apart: float = 5) -> bool:
        """Whether Azure itself says that a write took place. A command that ends well is no proof of it, and a later decision rests on it. An answer of another shape is no yes."""
        until = self.clock.now() + timedelta(minutes=READ_MINUTES)
        for look in range(looks):
            if look:
                self.pause(apart)
            if self.clock.now() > until:
                break
            with contextlib.suppress(AzError, KeyError, TypeError, ValueError, AttributeError):
                if true():
                    return True
        return False

    def tags_of(self, group: str) -> dict[str, str]:
        """The group's own tags, asked by its name. An answer with no tags in it says nothing, neither yes nor no."""
        said = self.az("Read the tags of the group", "group", "show", "--name", group, want=dict)
        if not self.is_here(said, group):
            raise AzError("Read the tags of the group", "AnotherPlace", "")
        tags = said.get("tags")
        if not isinstance(tags, dict) or not tags:
            raise AzError("Read the tags of the group", "NoTags", "")
        return tags

    def said_of_result(self, group: str, listed: dict[str, str]) -> str:
        """`none` or `here`, when the group and the list both say that very word. Else empty: it may hold a result that nobody has brought."""
        try:
            word = self.tags_of(group).get("result")
        except AzError:
            return ""
        return word if word in ("none", "here") and listed.get("result") == word else ""

    def is_ours(self, group: str, mark: str, result: str | None = None) -> bool:
        """Whether the group carries the mark, read now. With `result` the same read must say that word of the result too: one that differs from an earlier one keeps the group."""
        tags = self.tags_of(group)
        ours = bool(mark) and tags.get("run") == mark and f"cfdw={tags.get('cfdw')}" == TAG
        if ours and result is not None and tags.get("result") != result:
            raise Unfetched
        return ours

    def take_away(self, name: str, made: dict[str, Any], result: str | None) -> str:
        """A group of an earlier run, and before it what that run has in a Batch account that stays."""
        if made.get("accountGroup"):
            self.recall(made)
            if not self.leave_account():
                return "open"
        return self.remove(name, made["mark"], result)

    def leave_account(self) -> bool:
        """Takes the pool and then the job of this run out of the Batch account that stays, each by its name. True when two different questions say of each that it is gone."""
        if not self.record.get("poolEnd"):
            return True   # it is written down before the pool is asked for
        self.say("The pool and the job of this run are taken out of the Batch account that stays.")
        if self.end_computer(timedelta(minutes=END_LOOKS)) != "gone":
            self.say("NOT CONFIRMED GONE: the pool of this run stands in the Batch account that stays: ", self.account_group)
            self.say("The group of the run is kept as long as that: ", self.record["group"])
            return False
        if self.is_job_gone():
            return True
        for _ in range(10):
            with contextlib.suppress(AzError):
                self.az("Delete the job", "batch", "job", "delete", "--job-id", self.record["jobId"], "--yes")
            if self.is_job_gone():
                self.say("The job of this run is gone from the account: the job itself and the list say so.")
                return True
            self.pause(30)
        self.say("NOT CONFIRMED GONE: the job of this run stands in the Batch account that stays. It costs nothing by itself: ", self.account_group)
        self.say("The group of the run is kept as long as that: ", self.record["group"])
        return False

    def is_job_gone(self) -> bool:
        """Two different questions: the list of jobs, and the job itself."""
        job = self.record.get("jobId")
        with contextlib.suppress(AzError):
            if any(j.get("id") in (job, None) or (j.get("poolinfo") or {}).get("poolid") == self.pool for j in self.az("Look for jobs in the account", "batch", "job", "list", want=list)):
                return False
            if not job:
                return True
            try:
                self.az("Look for the job", "batch", "job", "show", "--job-id", job, want=dict)
            except AzError as e:
                return e.code == "JobNotFound"
        return False

    def is_account_clear(self, made: dict[str, Any]) -> bool:
        """Whether an earlier run has nothing left in the Batch account that stays. It only asks."""
        self.recall(made)
        return not self.record.get("poolEnd") or (self.node_off is not None or self.is_off()) and self.is_job_gone()

    def carries(self, group: str, mark: str) -> bool:
        """Whether the group itself or the lists show our mark. One question that stays without a good answer must not keep a computer on."""
        if self.account_group:   # the pool stands there, and its name is the one of this run
            return self.is_account(self.account_group)
        with contextlib.suppress(AzError):
            if self.is_ours(group, mark):
                return True
        return bool(mark) and self.leftovers().get(group, {}).get("run") == mark

    def is_foreign(self, group: str, mark: str) -> bool:
        """Whether somebody else's group has the name: it carries another mark, and no list shows it with ours."""
        return not self.is_ours(group, mark) and not (mark and self.leftovers().get(group, {}).get("run") == mark)

    def is_absent(self, group: str) -> bool:
        """Two different questions, a minute apart: whether the name exists, and the group itself. One answer can come from a place in Azure that does not know yet, or not any more."""
        if self.az("Look for the group", "group", "exists", "--name", group, want=bool):
            return False
        self.pause(60)
        try:
            self.az("Read the group", "group", "show", "--name", group, want=dict)
            return False
        except AzError as e:
            if e.code != "ResourceGroupNotFound":
                raise
            return True

    def remove(self, group: str, mark: str, result: str | None = None) -> str:
        """
        Deletes a group that carries the mark, and no other. `gone` only when Azure said so twice; `open` when that was not read; `foreign` when it is not ours. With `result`
        each read right before a delete must say that word of its result, or it is `kept`; without it, the run itself or a person has decided what becomes of the result.
        """
        before, self.cleaning = self.cleaning, True
        try:
            self.say("7. Everything of this run in Azure is deleted. Wait for the line GONE.")
            begun, asked, first = self.clock.now(), None, True
            while self.clock.now() - begun < timedelta(minutes=90):
                try:
                    absent = self.is_absent(group)
                except AzError as e:   # that question alone must not keep a group that bills
                    self.say(f"{e}. So the group counts as still there.")
                    absent = False
                try:
                    if absent:
                        left = self.leftovers()
                        if group in left:
                            raise AzError("Look for the group", "StillListed", "")
                        self.gone = self.clock.now()
                        self.settle(group)
                        self.say(f"GONE: Azure says that the group does not exist ({stamp(self.gone)}). Groups that look like ours and are left: {len(left)}.")
                        return "gone"
                    if asked is None or self.clock.now() - asked > timedelta(minutes=15):
                        # The mark is read before each single delete: a name is free again as soon as our group is gone.
                        if first and not self.account_group and self.environment.get("AZURE_BATCH_ACCOUNT") and self.is_ours(group, mark, result):   # the account is set by this command alone; without it the CLI could mean one of somebody else
                            with contextlib.suppress(AzError):   # it goes with the group; this only ends the bill sooner
                                self.az("Delete the pool", "batch", "pool", "delete", "--pool-id", self.pool, "--yes")
                        if first and self.is_ours(group, mark, result):
                            with contextlib.suppress(AzError):
                                self.az("Delete the budget alert", "consumption", "budget", "delete", "--budget-name", "cfdw-burst", "--resource-group", group, minutes=2)
                        if not self.is_ours(group, mark, result):
                            if not self.is_foreign(group, mark):
                                raise AzError("Read the mark of the group", "AnswersDiffer", "")
                            if asked is None:
                                self.settle(group)
                                self.say("NOT OURS: a group of this name does not carry the mark that this computer gave. Nothing in it is deleted: ", group)
                                return "foreign"
                            self.say("NOT CONFIRMED GONE: a group with another mark has the name now, so it is left alone. That ours is gone was not said by Azure in so many words: ", group)
                            return "open"
                        first, asked = False, self.clock.now()   # before the request: its answer can be lost
                        self.az("Delete the group", "group", "delete", "--name", group, "--yes", "--no-wait")
                except Unfetched:
                    self.say("The group says now that it holds a result that nobody has brought, or two answers of Azure differ. So it is kept: ", group)
                    return "open" if asked is not None else "kept"
                except AzError as e:
                    self.say(f"The deletion is not confirmed yet ({e.code}). It is tried again.")
                self.pause(20)
            self.say("NOT CONFIRMED GONE. It may still bill. " + self.BOUND + "; the rest stays until it is deleted. Run `clean` now, and again until it ends with 0: ", group)
            return "open"
        finally:
            self.cleaning = before

    def still_costs(self) -> None:
        """What a group that is not confirmed gone can cost: the computer, unless its end was read."""
        if self.node_off is None and (self.record.get("sentAt") or self.record.get("poolEnd")):
            self.may_be_on()
        else:
            self.say(f"No computer is on. The network and the storage cost about ${REST_A_DAY + ENDPOINT_A_DAY * len(ENDPOINTS)} a day until they are gone.")

    def tidy(self) -> int:
        """`clean`: deletes what earlier runs of this computer left. A result that nobody has brought is left alone, unless a person names its group."""
        self.find_subscription()
        left, named = self.still_there(), self.args.even_unfetched or []
        self.say(f"Groups that look like ours and are still there: {len(left)}.")
        states = []
        marks = self.fetched | self.marks()
        # Of every group, before anything of the first is waited for. Only a computer that Azure still shows as on after the last try costs a result that nobody has brought.
        stuck = [name for name in left if name in marks and not self.trouble(marks[name]) and self.guard(marks[name]) == "stuck"]
        for name, tags in left.items():
            if name not in marks:
                self.not_known(name)
                states.append("foreign")
                continue
            if self.trouble(marks[name]):
                states.append("open")   # the last word says why
                continue
            self.recall(marks[name])
            if name in self.emptied:
                states.append("gone" if self.leave_account() else "open")
                if states[-1] == "gone":
                    self.settle(name)
                continue
            if name in stuck and (end := self.last_try()) in ("copied", "lost"):
                if end == "lost" and self.account_group:
                    states.append("kept")
                    continue
                states.append(self.take_away(name, marks[name], None))
                continue
            word = self.said_of_result(name, tags)
            if name not in named and not word:
                self.say("The result of this group was never brought here, or the group does not say so, so it is not deleted. Bring it with `fetch`, or give it up with --even-unfetched ", name)
                states.append("kept")
            else:
                states.append(self.take_away(name, marks[name], None if name in named else word))
        return 5 if {"open", "foreign"} & set(states) else 6 if "kept" in states else 0

    def guard(self, made: dict[str, Any]) -> str:
        """The computer of an earlier run keeps on only when Azure shows that it has an end, and that this end is still to come. Else it is ended now. The answer is the one of `end_computer`, or empty."""
        self.recall(made)
        if not self.record.get("jobId"):
            return ""
        self.refused = ""
        self.verify()
        if self.refused:
            self.say(self.refused + " So its computer is ended now: ", made["group"])
            with contextlib.suppress(AzError):
                self.az("End the job", "batch", "job", "stop", "--job-id", self.record["jobId"])
            return self.end_computer(timedelta(minutes=END_LOOKS))
        if self.node_off is None:
            self.say(f"Azure ends the computer of this run by itself, at {self.record['poolEnd']} at the latest: ", made["group"])
        return ""

    def last_word(self, code: int) -> int:
        """However this start ended: each group that this computer made, and that was not read as gone, is named with what it can cost, and the exit is 5 or 6. Else a refusal would hide a computer."""
        if not self.alone:
            return code
        self.cleaning = True
        own = self.record.get("group") if self.made and code in (5, 6) else None   # its own end has said it
        waits: list[bool] = []
        try:
            for name, made in self.open_marks().items():
                if name == own:
                    continue
                if why := self.trouble(made):
                    self.unknown(name, why)
                    waits.append(False)
                else:
                    self.say("NOT CONFIRMED GONE: a group that an earlier start made: ", name)
                    self.recall(made)
                    self.still_costs()
                    waits.append(self.only_waits(name))
        except Exception as e:   # the last line of this command must not be a fault
            self.say(f"What this computer wrote down of its earlier runs cannot be read ({type(e).__name__}). A COMPUTER MAY STILL BE ON. Look in the portal for groups that begin with {PREFIX}.", self.looks_like())
            return 5
        if code == 2 and self.args.kind == "clean" and not waits:
            self.say("NOT CONFIRMED: Azure was not read, so it is not known what is left. A COMPUTER MAY STILL BE ON.")
            return 5
        return code if code in (5, 6) or not waits else 6 if all(waits) else 5

    def only_waits(self, name: str) -> bool:
        """Whether nothing but a result stands in that group."""
        return bool(self.record.get("jobId")) and not self.record.get("taken")

    def looks_like(self) -> str:
        """The names of groups: in a list of marks that cannot be read as one, in the lists of Azure, and the one of the folder that was given."""
        text = ""
        with contextlib.suppress(OSError):
            text = (self.world.home / "burst-runs.json").read_text(encoding="utf-8", errors="replace")
        names = sorted({*re.findall(PREFIX + r"[0-9a-f]{12}", text), *self.fetched, *self.seen, *([self.record["group"]] if self.record.get("group") else [])} - self.over)
        return " These are known: " + ", ".join(names) if names else ""

    def recall(self, made: dict[str, Any]) -> None:
        """What the folder of an earlier run still knows of it. When the folder is gone, the computer counts as on since the group was made, at the price of 2026-12-31."""
        self.folder = Path(made["folder"])
        try:
            self.record = self.read_record(self.folder, made)
        except FileNotFoundError:
            self.record = {"rate": str(DRY_PRICE), "cap": made["cap"], "highestCost": made["cap"], "poolEnd": "its end time", "sentAt": made["made"]}
            if stays := made.get("accountGroup"):
                self.record |= {"group": made["group"], "mark": made["mark"], "accountGroup": stays, "batch": batch_of(stays), "pool": pool_of(made["group"].removeprefix(PREFIX), stays), "jobId": made.get("jobId"),
                                "endpoint": "https://" + f"{batch_of(stays)}.{made['region']}.batch.azure.com"}
        self.bills = True
        self.times()

    # -- figures ------------------------------------------------------------------------------------------------------------------------------------------

    def waited(self, until: datetime) -> Decimal:
        """What the setup without its computer has cost up to a time. It is worked out from times on the disk, so a later `fetch` forgets nothing."""
        if not self.record.get("setupAt"):
            return OTHER_COSTS if self.bills else Decimal(0)

        def days(to: datetime) -> Decimal:
            return Decimal(str(max(0.0, (to - datetime.fromisoformat(self.record["setupAt"])).total_seconds()))) / 86400
        endpoints = datetime.fromisoformat(self.record["endpointsOff"]) if self.record.get("endpointsOff") else until
        return ZONES + days(endpoints) * ENDPOINT_A_DAY * len(ENDPOINTS) + days(until) * REST_A_DAY

    def compute(self, end: datetime) -> Decimal:
        """The computer from its start, or from the send when nobody saw the start."""
        start = self.node_on or datetime.fromisoformat(self.record["sentAt"])
        return Decimal(str(max(0.0, (end - start).total_seconds()))) / 3600 * Decimal(self.record["rate"])

    def estimate(self, now: datetime) -> tuple[Decimal, bool]:
        """What the run has cost at most until now, and whether that is measured. A computer whose start or end nobody saw counts as the highest cost, and as more once that time is over."""
        other = max(OTHER_COSTS, self.waited(self.gone or now)) if self.bills else Decimal(0)
        if not self.record.get("sentAt"):
            return money(other), True   # with no job the pool never asks for a computer
        end = self.node_off or self.gone
        cost = money(self.compute(end or now) + other)
        if self.node_on is None or end is None:
            return max(cost, Decimal(self.record["highestCost"])), False
        return cost, True

    def minutes_seen(self, end: datetime | None) -> float | None:
        return round((end - self.node_on).total_seconds() / 60, 1) if self.node_on and end else None

    def count(self) -> None:
        now = self.clock.now()
        cost, known = self.estimate(now)
        highest, spent, end = self.record["highestCost"], Decimal(self.record["spent"]), self.node_off or self.gone
        minutes = self.minutes_seen(end) if known else None
        if known:
            self.say(f"MEASURED: a computer was on for at most {minutes or 0:g} minutes. Estimated cost at most ${cost} (highest was ${highest}). The bill itself comes about a day later.")
        elif end is None and self.record.get("sentAt"):
            self.say(f"COST UNKNOWN, up to ${cost} until now, and it can go on: the end of the computer was not read. The bill itself comes about a day later.")
        else:
            self.say(f"COST UNKNOWN, at most ${cost}: the start or the end of the computer was not seen. The bill itself comes about a day later.")
        again = " (it takes the place of the earlier line of this run)" if self.record.get("counted") else ""
        self.say(f"Ledger{again}: | {stamp(self.gone or now)} | proof run, {self.record['kind']} | {highest} | {'' if known else 'unknown, at most '}{cost} | - | {spent + cost} |")
        self.keep(must=False, counted=str(cost))
        with contextlib.suppress(OSError):
            write(Path(self.args.folder) / "cost.json", {"measured": known, "computerMinutes": minutes, "hourlyRate": self.record["rate"], "estimatedCostAtMost": str(cost), "highestCost": highest, "gone": stamp(self.gone) if self.gone else None})

    def collect(self) -> None:
        """The product takes the files into the copy of the project. Its answer holds both results."""
        result = self.product("collect", str(self.folder), self.record["runId"], self.record["localRunId"])
        if result.get("azureState") is None:
            raise Stop("The product found no run in the files.")
        self.result = result

    def compare(self) -> int:
        result = self.result or {}
        if result.get("hereState") is None:   # the case came from a drawing
            short = falls_short(result, self.record.get("maxSteps"))
            clock = out_of_time(self.folder, self.record.get("maxSteps")) if short and self.folder else ""
            self.say(f"8. {'NOT SOLVED, ' + (clock or 'A STALL: ' + short) if short else 'Solved in Azure'}. COMPARED WITH NOTHING. {result['azureState']}, {result['azureSolveMinutes'] or 0:.0f} min, {result['azureCells']} cells. " + (result.get("howItEnded") or result.get("reason") or ""))
            for v in result["values"]:
                self.say(f"   {v['name'].removesuffix(' (share)')}: {v['azure']}")
            self.say("The run stands in project.cfdw in the folder of the run. The second copy of the files stays until you delete it.")
            return 1 if short else 0
        self.say(f"8. Compared. Here: {result['hereState']}, {result['hereSolveMinutes']:.0f} min, {result['hereCells']} cells. Azure: {result['azureState']}, {result['azureSolveMinutes'] or 0:.0f} min, {result['azureCells']} cells.")
        for v in result["values"]:
            self.say(f"   {v['name']}: here {v['here']}, Azure {v['azure']}, difference {v['difference']}; band {v['band']} (provisional): " + {True: "inside", False: "OUTSIDE", None: "not comparable"}[v["inside"]])
        self.say("The second copy of the files stays until you delete it. It lies beside the folder of the run and ends with -second-copy.")
        return 0 if result["azureState"] == "Completed" and all(v["inside"] for v in result["values"]) else 1


# -- the start ----------------------------------------------------------------------------------------------------------------------------------------------------


def parse(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter, allow_abbrev=False)
    p.add_argument("kind", choices=["section", "wing", "trial", "fetch", "clean"])
    p.add_argument("--way", choices=["machine"], help="one plain virtual machine in place of Batch; also for the `fetch` and `clean` of such a run")
    p.add_argument("--subscription", help="its name; compared with the sign-in, stored nowhere. With --way machine it stands in an environment variable, and so does --alert (machine_run.py, ENV)")
    p.add_argument("--project", help="a project that holds the same run from this computer")
    p.add_argument("--foil", help="with --way machine: a drawing in the place of --project; it needs --point")
    p.add_argument("--point", nargs="+", metavar="NAME=VALUE", help="with --way machine: speed, alpha and the settings of a case that is compared with nothing")
    p.add_argument("--local-run", help="the id of that run; else the last completed one of the kind")
    p.add_argument("--bundle", help="the folder that tools/azure/bundle.py made")
    p.add_argument("--folder", help="a new folder for this run, outside every repository; for `fetch` the folder of the run")
    p.add_argument("--alert", help="where the budget alert goes; stored nowhere")
    p.add_argument("--cap", type=Decimal, help="the most that this run may cost, in dollars")
    p.add_argument("--spent", type=Decimal, help="the sum of the ledger before this run, estimated, in dollars")
    p.add_argument("--region", choices=["westus2", "westus3"], help="else westus2, and westus3 with --way machine")
    p.add_argument("--size", help="with --way machine: the machine of the solve; a trial takes the smallest of the same family")
    p.add_argument("--watch", help="with --way machine: the file watch-life.json of the watch that looks from outside; no start without it")
    p.add_argument("--account-group", metavar="GROUP", help=f"{ACCOUNT_PREFIX}NAME: the group of a Batch account that stays; the run makes its pool and job in it. Without it each run makes an account of its own")
    p.add_argument("--send", action="store_true", help="do it; without it nothing is sent")
    p.add_argument("--approve", help="RUN:CAP, for a start with nobody at the keyboard")
    p.add_argument("--delete-leftovers", action="store_true", help="delete what an earlier run left, first; not together with --approve")
    p.add_argument("--even-unfetched", action="append", metavar="GROUP", help="for `clean`: delete this group too, although nobody has brought its result")
    a = p.parse_args(argv)
    if a.way:
        import machine_run
        machine_run.check(a, p.error)
    elif a.kind == "trial" or a.size or a.watch or a.foil or a.point:
        p.error("a trial, --size, --watch, --foil and --point belong to --way machine")
    elif a.subscription is None:
        p.error("the following arguments are required: --subscription")
    a.region = a.region or ("westus3" if a.way else "westus2")
    if a.kind == "clean":
        return a
    if a.kind == "fetch":
        if a.folder is None:
            p.error("--folder must be the folder of a run")
        if not a.send:
            p.error("`fetch` reads Azure, so it needs --send")
        return a
    if a.approve is not None and a.delete_leftovers:
        p.error("a start with nobody at the keyboard deletes nothing of an earlier run: run `clean` first")
    lacks = [n for n in (*(() if a.kind == "trial" else ("foil" if a.foil else "project", "bundle")), "folder", "alert", "cap", "spent") if getattr(a, n) is None]
    if lacks:
        p.error("missing: " + ", ".join("--" + n for n in lacks))
    folder = Path(a.folder)
    if not folder.is_absolute() or in_repository(folder) or (folder.exists() and any(folder.iterdir())):
        p.error("--folder must be a new folder with a full path, outside every repository")
    if not a.cap.is_finite() or not 0 < a.cap <= MOST[a.kind]:
        p.error(f"--cap for a {a.kind} is at most {MOST[a.kind]}")
    if not a.spent.is_finite() or a.spent < 0:
        p.error("--spent is a sum in dollars")
    if a.account_group is not None:
        try:
            batch_of(a.account_group)
        except Unknown:
            p.error(f"--account-group is {ACCOUNT_PREFIX} and 3 to 12 small letters or digits")
    if not ADDRESS.fullmatch(a.alert):
        p.error("--alert is not a mail address")
    return a


def main(argv: list[str], command: list[str] | None = None, proof: list[str] | None = None, world: World | None = None) -> int:
    a = parse(argv)
    world = world or World()
    if not a.send:
        world.clock = DryClock()
    kind = Run
    if a.way:
        import machine_run
        kind = machine_run.MachineRun
    run = kind(a, (command or CLI) if a.send else None, proof or PROOF, world)
    run.hide(a.subscription, "(subscription)")
    run.hide(a.alert or "", "(address)")
    if not a.send:
        run.say("DRY RUN: each step is shown, and nothing is sent.")
    held, heard = None, signal.getsignal(signal.SIGINT)
    try:
        try:
            if a.send:
                held = only_one(world.home / "burst-run.lock")
                run.alone = True
                if not world.awake(True):
                    raise Stop("Windows does not agree to stay awake, so nothing was started.", 2)
                signal.signal(signal.SIGINT, run.interrupted)
            code = started(run)
        except Stop as e:
            run.say("REFUSED: " + str(e))
            code = e.code
        except AzError as e:
            run.say(f"REFUSED: {e}. Nothing was made.")
            code = 2
        except Unknown:
            run.say("REFUSED: what this computer wrote down of its earlier runs is damaged. Nothing was made.")
            code = 5
        except Exception as e:   # an answer of a shape that nobody expected
            run.say(f"REFUSED: something is not as this command knows it ({type(e).__name__}). Nothing was made.")
            code = 2
        except (KeyboardInterrupt, EOFError):
            run.say("Stopped before anything was made.")
            code = 2
        return run.last_word(code)
    finally:
        signal.signal(signal.SIGINT, heard)
        if held is not None:
            world.awake(False)
            held.close()


def started(run: Run) -> int:
    try:
        return {"clean": run.tidy, "fetch": run.resume}.get(run.args.kind, run.go)()
    except BaseException as e:
        if isinstance(e, SystemExit) or not run.made:
            raise
        run.fault(e)   # nothing should come here once something was made; if it does, the end is made all the same
        return run.end(1, stopped=isinstance(e, KeyboardInterrupt))


if __name__ == "__main__":
    sys.modules["burst_run"] = sys.modules["__main__"]   # machine_run.py builds on these very classes
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")   # type: ignore[union-attr]
    sys.exit(main(sys.argv[1:]))
