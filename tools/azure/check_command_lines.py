"""Asks the parser of the installed Azure CLI whether it takes every command line of burst_run.py. It is a guard, and no isolation.

    py -3.15 tools/azure/check_command_lines.py            the way with Batch
    py -3.15 tools/azure/check_command_lines.py machine    the way with one machine (machine_run.py)

Each call has a proxy that is a dead local port, for every address, and a folder of settings of its own with a made-up sign-in: the one of the person is not there. The proxy is a setting that the CLI
follows, and no wall: a library that did not follow it could open a connection of its own, without a sign-in that is worth anything. First it is shown that `az group list` fails on that very port; else nothing
more is asked. The command lines are those that the tool gives to its stand-in, in first starts, in recovery and in `clean`
(tests/test_azure_burst.py), so a call in the source that none of them reaches is red too. Green is exit 0, or an error that names the dead proxy: then the words were taken as far as the sign-in. What the CLI looks at later, and what Azure itself refuses, is not seen. Everything else is red.

Exit: 0 each line is taken. 1 a line is not, or a call was not reached. 75 nothing was asked: no CLI, or the block does not hold. It is no part of the normal tests.
"""
from __future__ import annotations

import concurrent.futures
import importlib.util
import json
import os
import re
import socket
import subprocess
import sys
import tempfile
from pathlib import Path
from typing import Any

from az_stand_in import USAGE

ROOT = Path(__file__).resolve().parents[2]
DEAD = "http://127.0.0.1:9"
MADE_UP, NAME = "00000000-0000-0000-0000-000000000000", "planted subscription"   # as the stand-in has them
REFUSED = re.compile(r"ProxyError\('(?:Unable|Cannot) to connect to proxy", re.IGNORECASE)


def environment(home: Path) -> dict[str, str]:
    """The environment of each call: no way out but the dead port, and no setting of the person."""
    dropped = ("AZURE_", "ARM_", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "MSI_", "IDENTITY_")
    return {k: v for k, v in os.environ.items() if not k.upper().startswith(dropped)} | {
        "HTTP_PROXY": DEAD, "HTTPS_PROXY": DEAD, "ALL_PROXY": DEAD, "NO_PROXY": "", "AZURE_CONFIG_DIR": str(home), "AZURE_CORE_ENCRYPT_TOKEN_CACHE": "false", "AZURE_CORE_COLLECT_TELEMETRY": "false",
        "AZURE_LOGGING_ENABLE_LOG_FILE": "false", "AZURE_EXTENSION_USE_DYNAMIC_INSTALL": "no", "AZURE_BATCH_AUTH_MODE": "aad", "AZURE_BATCH_ACCOUNT": "cfdwbatchmadeup", "AZURE_BATCH_ENDPOINT": "https://cfdwbatchmadeup.westus2.batch.azure.com"}


def blocked(env: dict[str, str]) -> bool:
    """Whether the block is set as it must be, and nothing listens at its end."""
    if any(env.get(k) != DEAD for k in ("HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY")) or env.get("NO_PROXY") != "":
        return False
    with socket.socket() as s:
        s.settimeout(3)
        return s.connect_ex(("127.0.0.1", 9)) != 0


def ask(cli: list[str], words: list[str], env: dict[str, str]) -> tuple[int, str]:
    if not blocked(env):
        raise SystemExit(75)
    try:
        done = subprocess.run([*cli, *words], capture_output=True, text=True, encoding="utf-8", errors="replace", env=env, stdin=subprocess.DEVNULL, timeout=300, check=False)
    except subprocess.TimeoutExpired:
        return -1, "no end in 5 minutes"
    return done.returncode, done.stderr


def lines_of_the_machine(scratch: Path) -> tuple[list[list[str]], list[int]]:
    """The same for the way with one machine: every world of its table, and each kill point with the two ways to go on."""
    sys.path.insert(0, str(ROOT / "tests"))
    import test_azure_machine_run as m
    starts: list[tuple[Any, ...]] = [(world, (), kind) for world in m.WORLDS for kind in ("section", "trial")] + [("nothing", ((kind, kill),), then) for kind in ("section", "trial") for kill, _ in m.states(kind).values() for then in m.AFTER]
    found: dict[tuple[str, ...], list[str]] = {}
    reached: set[tuple[int, int]] = set()
    for start in starts:
        for call, _, _, sites in m.play(*start)[0].heard:
            reached |= sites
            found.setdefault(tuple(re.sub(r"\d{4}-\d\d-\d\dT[\d:]+Z", "(time)", Path(w).name if Path(w).is_absolute() else w) for w in call), call)
    return places(list(found.values()), scratch), [first for first, _ in sorted(m.SITES - reached)]


def places(calls: list[list[str]], scratch: Path) -> list[list[str]]:
    """The command lines with files and folders that are there."""
    (scratch / "job.json").write_text('{"id": "made-up"}', encoding="utf-8", newline="\n")
    for template in ("machine", "machine_end", "machine_setup"):   # a file with a value for each thing that the template asks for
        asked = json.loads((ROOT / "tools" / "azure" / f"{template}.json").read_text(encoding="utf-8"))["parameters"]
        (scratch / f"{template}.json").write_text(json.dumps({"$schema": "https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#", "contentVersion": "1.0.0.0",
                                                              "parameters": {n: {"value": 1 if p["type"] == "int" else "x"} for n, p in asked.items()}}), encoding="utf-8", newline="\n")
    (scratch / "files").mkdir()
    (scratch / "files" / "a.txt").write_text("made up", encoding="utf-8", newline="\n")
    there = {"--json-file": str(scratch / "job.json"), "--source": str(scratch / "files"), "--destination": str(scratch / "files"), "--file": str(scratch / "brought.json")}
    return sorted([str(scratch / Path(call[call.index("--template-file") + 1]).name) if i and call[i - 1] == "--parameters" and Path(w).is_absolute() else there[call[i - 1]] if i and call[i - 1] in there and Path(w).is_absolute() else w for i, w in enumerate(call)] for call in calls)


def lines_of_the_tool(scratch: Path) -> tuple[list[list[str]], list[int], list[str]]:
    """Each command line that differs in more than a time or an id of its own run; the calls in the source that none of them comes from; and how the tool starts the CLI."""
    spec = importlib.util.spec_from_file_location("test_azure_burst", ROOT / "tests" / "test_azure_burst.py")
    assert spec is not None and spec.loader is not None
    path = ROOT / "tools" / "azure" / "burst_run.py"
    t = importlib.util.module_from_spec(spec)
    sys.modules["test_azure_burst"] = t
    spec.loader.exec_module(t)
    cli = re.search(r"^CLI = (\[.*\])$", path.read_text(encoding="utf-8"), re.MULTILINE)
    assert cli is not None
    starts: list[tuple[Any, ...]] = [(world, (), "section") for world in t.WORLDS] + [("nothing", (("section", kill),), kind) for kill, _ in t.states().values() for kind in t.AFTER]
    found: dict[tuple[str, ...], list[str]] = {}
    reached: set[tuple[int, int]] = set()
    for start in starts:
        for call, _, _, sites in t.play(*start)[0].heard:
            reached |= sites
            found.setdefault(tuple(re.sub(r"\d{4}-\d\d-\d\dT[\d:]+Z", "(time)", Path(w).name if Path(w).is_absolute() else w) for w in call), call)
    return places(list(found.values()), scratch), [first for first, _ in sorted(t.SITES - reached)], [*eval(cli.group(1), {"__builtins__": {}})]   # a list of words in our own source


def main(argv: list[str]) -> int:
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as name:
        home, scratch = Path(name) / "settings", Path(name) / "scratch"
        home.mkdir()
        scratch.mkdir()
        (home / "azureProfile.json").write_text(json.dumps({"installationId": MADE_UP, "subscriptions": [{"id": MADE_UP, "name": NAME, "state": "Enabled", "user": {"name": MADE_UP, "type": "servicePrincipal"}, "isDefault": True,
                                                            "tenantId": MADE_UP, "homeTenantId": MADE_UP, "managedByTenants": [], "environmentName": "AzureCloud"}]}), encoding="utf-8", newline="\n")
        (home / "service_principal_entries.json").write_text(json.dumps([{"client_id": MADE_UP, "tenant": MADE_UP, "client_secret": "made-up"}]), encoding="utf-8", newline="\n")
        env = environment(home)
        source = "machine_run.py" if argv == ["machine"] else "burst_run.py"
        if argv == ["machine"]:
            cli = json.loads(re.findall(r"^CLI = (\[.*\])$", (ROOT / "tools" / "azure" / "burst_run.py").read_text(encoding="utf-8"), re.MULTILINE)[0].replace('r"', '"').replace("\\", "\\\\"))
            lines, missed = lines_of_the_machine(scratch)
        else:
            lines, missed, cli = lines_of_the_tool(scratch)
        if not Path(cli[0]).is_file():
            print("NOT ASKED: the Azure CLI is not on this computer.")
            return 75
        code, said = ask(cli, ["group", "list", "--only-show-errors", "--output", "json"], env)
        if code == 0 or not REFUSED.search(said):
            print(f"NOT ASKED: the block is not proved. `az group list` ended with {code} and named no refused connection: {said.strip()[:300]}")
            return 75
        print("The block holds: `az group list` failed on the connection to the dead port.", flush=True)
        # The sign-in of Batch and of Storage fails while the CLI still looks at the arguments. So it is shown that a wrong option is found before that.
        for words in {line[0]: line for line in lines}.values():
            if not USAGE.search(ask(cli, [*words, "--no-such-option", "x"], env)[1]):
                print(f"NOT ASKED: a planted wrong option of `az {words[0]}` is not found behind the block, so a green would say nothing.")
                return 75
        print("A planted wrong option is found in each family of commands.", flush=True)
        red = len(missed)
        for first in missed:
            print(f"RED    {source}:{first} no start of the tool reaches this call")
        with concurrent.futures.ThreadPoolExecutor(4) as pool:
            for words, (code, said) in zip(lines, pool.map(lambda w: ask(cli, w, env), lines)):
                how = "usage" if USAGE.search(said) else "answered here" if code == 0 else "no connection" if REFUSED.search(said) else "not known"
                red += how in ("usage", "not known")
                head = next((line for line in said.splitlines() if line.strip()), "")
                print(f"{'RED   ' if how in ('usage', 'not known') else 'green '} {how:14} {code:3} {' '.join(w for i, w in enumerate(words) if w.startswith('--') or not any(v.startswith('--') for v in words[:i]))}"
                      + (f"\n         {head[:260]}" if how in ("usage", "not known") else ""), flush=True)
        print(f"{len(lines)} command lines, {red} red")
        return 1 if red else 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")   # type: ignore[union-attr]
    sys.exit(main(sys.argv[1:]))
