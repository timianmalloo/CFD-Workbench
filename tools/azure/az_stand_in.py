"""Answers the calls of burst_run.py as the Azure CLI would, from memory alone. It opens no connection and starts no program.

burst_run.py uses it for a dry run. The tests start it as a process in the place of the CLI: `py az_stand_in.py <state folder> <words of az>`; it then notes each call in
calls.jsonl and plays the faults of its state. A command or an option that the vendor's pages do not name (az_options.json) is refused. The shapes of the answers come from the vendor's pages, and nobody has compared them with a real answer (Inferred).
"""
from __future__ import annotations

import json
import re
import shutil
import sys
from pathlib import Path
from typing import Any

OPTIONS: dict[str, Any] = json.loads((Path(__file__).resolve().parent / "az_options.json").read_text(encoding="utf-8"))
# How the real CLI says that it does not take a command line. Its exit 2 is no sign of that: a connection that fails while it looks at the arguments gives 2 as well.
USAGE = re.compile(r"unrecognized arguments|arguments are required|misspelled or not recognized|invalid choice|expected (?:one|at least one|\d+) argument|ambiguous option|is not in the '.*' command group|usage error", re.IGNORECASE)
NIL = "00000000-0000-0000-0000-000000000000"
READ, WRITE, SUBMIT = "2a2b9908-6ea1-4ae2-8e65-a410df84e7d1", "ba92f5b4-2d11-453d-a403-e96b0029c9fe", "48e5e92e-a480-4e71-aa9c-2778f4c13781"   # the vendor's own roles, as setup.json names them
EMPTY: dict[str, Any] = {"groups": {}, "job": None, "polls": 0, "pool": False, "faults": []}


class Refused(Exception):
    """The CLI ended with an error; its text goes to the error output."""


class UnknownOption(BaseException):
    """The script asks for something that the CLI does not have. It ends the check that found it, whatever the script does with an error."""


def option(words: list[str], *names: str) -> str:
    for name in names:
        if name in words:
            return words[words.index(name) + 1]
    raise Refused(f"(StandInError) the call lacks {names[0]}: {' '.join(words[:4])}")


def go_on(state: dict[str, Any]) -> None:
    """One look later. The look right after the send sees a job whose time has not begun."""
    if state.get("fresh", True):
        state["fresh"] = False
        return
    state["polls"] += 1
    if state["polls"] >= state.get("ends_after", 3):
        if state["job"] == "active":
            state["result"] = not state.get("no_result")
        state["job"] = "completed"


def computers(state: dict[str, Any]) -> int:
    return int(bool(state["job"]) and state["polls"] >= 1 and not state.get("no_node"))


def setup_roles(setup: dict[str, str]) -> list[dict[str, str]]:
    """How the role assignments of setup.json read, after one of the person's own that stands above the group."""
    def row(kind: str, who: str, role: str, scope: str) -> dict[str, str]:
        return {"principalType": kind, "principalId": who, "roleDefinitionId": f"/subscriptions/{NIL}/providers/Microsoft.Authorization/roleDefinitions/{role}", "scope": scope}

    above = row("User", NIL, "owner", f"/subscriptions/{NIL}")
    if not setup:
        return [above]
    place = f"/subscriptions/{NIL}/resourceGroups/{setup['group']}/providers/"
    store = f"{place}Microsoft.Storage/storageAccounts/{setup['storageAccount']}"
    return [above, *(row("ServicePrincipal", "node", role, f"{store}/blobServices/default/containers/{name}") for name, role in (("image", READ), ("case", READ), ("out", WRITE))),
            row("User", setup["person"], WRITE, store), row("User", setup["person"], SUBMIT, f"/subscriptions/{NIL}/resourceGroups/{setup.get('accountGroup', setup['group'])}/providers/Microsoft.Batch/batchAccounts/{setup['batchAccount']}")]


def answer(state: dict[str, Any], words: list[str], results: Path | None = None) -> Any:
    """The answer to one call, and its effect on `state`."""
    named = [w for w in words if w.startswith("--")]
    name = " ".join(words[:words.index(named[0])])
    unknown = set(named) - set(OPTIONS["global"]) - set(OPTIONS["commands"].get(name, [])) | ({"--subscription"} & set(named) if name in OPTIONS["without_subscription"] else set())
    if name not in OPTIONS["commands"] or unknown:
        raise UnknownOption(f"unrecognized arguments: {name} {' '.join(sorted(unknown))}")
    for fault in state["faults"]:
        if fault["call"] in " ".join(words) and fault.get("times", 1) > 0:
            if fault.get("skip", 0) > 0:   # so many of these calls are answered well before it begins
                fault["skip"] -= 1
                continue
            fault["times"] = fault.get("times", 1) - 1
            if words[:3] == ["batch", "job", "show"] and state["job"]:
                go_on(state)   # the job goes on in Azure, whoever hears of it
            if "answer" in fault:
                return fault["answer"]
            if fault.get("blank"):
                return None   # the CLI ends well and says nothing
            if fault.get("after"):
                kept, state["faults"] = state["faults"], []
                answer(state, words, results)   # the effect took place, and the answer was lost
                state["faults"] = kept
            raise Refused(fault["text"])
    asked = option(words, "--subscription") if "--subscription" in words else ""
    home = state.get("home")   # the subscription in which the groups of this state stand; another one is truthfully empty
    if home and asked and asked != home and words[0] != "account":
        state = json.loads(json.dumps(EMPTY)) | {k: state[k] for k in ("way", "now") if k in state}
    if state.get("way") == "machine":
        import machine_stand_in
        if (said := machine_stand_in.answer(state, words)) is not machine_stand_in.NOTHING:
            return said
        said = shared(state, words, asked, results)
        machine_stand_in.after(state)
        return said
    return shared(state, words, asked, results)


def shared(state: dict[str, Any], words: list[str], asked: str, results: Path | None) -> Any:
    """What both ways ask, and what Batch alone does."""
    group = state["groups"]
    match words[:3]:
        case ["account", "list", *_]:
            return state.get("accounts", [{"name": "planted subscription", "id": NIL, "tenantId": NIL, "state": "Enabled"}])
        case ["account", "show", *_]:
            fits = [a for a in state.get("accounts", [{"name": "planted subscription", "id": NIL, "tenantId": NIL, "state": "Enabled"}]) if not asked or asked in (a.get("name"), a.get("id"))]   # with none named, the active one: the first
            if not fits:
                raise Refused("(SubscriptionNotFound) The subscription was not found.")
            return fits[0]
        case ["ad", "signed-in-user", "show"]:
            return {"id": NIL}
        case ["provider", "show", *_]:
            return {"registrationState": state.get("registered", "Registered")}
        case ["batch", "location", "list-skus"]:
            return [{"name": "Standard_D32d_v5", "familyName": "standardDDv5Family", "capabilities": [{"name": "vCPUs", "value": "32"}]}]
        case ["group", "list", *_]:
            key, value = option(words, "--tag").split("=", 1) if "--tag" in words else ("", None)
            return [{"id": f"/subscriptions/{asked}/resourceGroups/{n}", "name": n, "tags": t} for n, t in group.items() if t.get(key) == value]
        case ["group", "exists", *_]:
            return option(words, "--name") in group
        case ["group", "create", *_]:
            state["home"] = asked
            tags = words[words.index("--tags") + 1:]
            tags = tags[:next(i for i, w in enumerate(tags) if w.startswith("--"))]
            group.setdefault(option(words, "--name"), {}).update(t.split("=", 1) for t in tags)   # as Azure: a group that is there is changed, with no error
            return {}
        case ["group", "show", *_]:
            if option(words, "--name") not in group:
                raise Refused("(ResourceGroupNotFound) Resource group could not be found.")
            return {"id": f"/subscriptions/{asked}/resourceGroups/{option(words, '--name')}", "name": option(words, "--name"), "tags": group[option(words, "--name")]}
        case ["group", "update", *_]:
            if option(words, "--name") not in group:
                raise Refused("(ResourceGroupNotFound) Resource group could not be found.")
            key, value = option(words, "--set").removeprefix("tags.").split("=", 1)
            group[option(words, "--name")][key] = value
            return {}
        case ["group", "delete", *_]:
            lasting = state.get("lasting")
            if state.get("stays") or lasting and state["pool"] and option(words, "--name") == (state.get("setup") or {}).get("group"):
                return None   # accepted, and not done: a network that a pool stands in cannot be deleted
            if group.pop(option(words, "--name"), None) is not None:
                state |= {"account": False, "setup": {}, "result": False} | ({} if lasting else {"pool": False, "job": None, "polls": 0, "fresh": True})   # all that was in it
            return None
        case ["deployment", "group", "create"]:
            given = dict(w.split("=", 1) for w in words[words.index("--parameters") + 1:] if not w.startswith("--") and "=" in w)
            if option(words, "--name") == "pool":
                state |= {"pool": True, "pool_id": given.get("poolName", "cfdw"), "lasting": option(words, "--resource-group") if "runGroup" in given else ""}
            state["account"] = state.get("account") or option(words, "--name") == "account"
            state["setup"] = given | {"group": option(words, "--resource-group")} if option(words, "--name") == "setup" else state.get("setup", {})
            state["end"] = next((w.split("=", 1)[1] for w in words if w.startswith("poolEnd=")), state.get("end", ""))
            return {}
        case ["role", "assignment", "list"]:
            return state.get("roles", setup_roles(state.get("setup") or {}))
        case ["storage", "account", "management-policy"]:
            if not state.get("setup"):
                raise Refused("(ManagementPolicyNotFound) No ManagementPolicy found for the account.")
            return state.get("policy", {"name": "DefaultManagementPolicy", "policy": {"rules": [{"name": "seven-days", "enabled": True, "type": "Lifecycle", "definition": {
                "filters": {"blobTypes": ["blockBlob"], "prefixMatch": ["case/", "out/"]}, "actions": {"baseBlob": {"delete": {"daysAfterModificationGreaterThan": 7.0}}}}}]}})
        case ["batch", "account", "show"]:
            if not state.get("account") and "burst-account" not in group.get(option(words, "--resource-group"), {}).values():
                raise Refused("(ResourceNotFound) The account was not found.")
            quota = state.get("quota", 64)
            return {"accountEndpoint": option(words, "--name") + ".westus2.batch.azure.com", "dedicatedCoreQuota": quota, "poolQuota": state.get("pool_quota", 10), "dedicatedCoreQuotaPerVmFamilyEnforced": True,
                    "dedicatedCoreQuotaPerVmFamily": [{"name": "standardDDv5Family", "coreQuota": quota}]}
        case ["batch", "pool", "supported-images"]:
            return state.get("images", [{"nodeAgentSkuId": "batch.node.ubuntu 24.04", "osType": "linux", "verificationType": "verified",
                                         "imageReference": {"publisher": "canonical", "offer": "ubuntu-24_04-lts", "sku": "server"}}])
        case ["batch", "pool", "list"]:
            return [{"id": p} for p in [*([state.get("pool_id", "cfdw")] if state["pool"] else []), *state.get("others", [])]]
        case ["batch", "pool" | "node", _] if "--pool-id" in words and option(words, "--pool-id") != state.get("pool_id", "cfdw"):
            raise Refused("(PoolNotFound) The specified pool does not exist.")
        case ["batch", "job", "list"]:
            return [{"id": state["job_id"], "state": state["job"], "poolInfo": {"poolId": state.get("pool_id", "cfdw")}}] if state["job"] else []
        case ["batch", "job", "delete"]:
            if not state["job"] or option(words, "--job-id") != state["job_id"]:
                raise Refused("(JobNotFound) The specified job does not exist.")
            state |= {"job": None, "polls": 0, "fresh": True}
            return None
        case ["batch", "pool", "show"]:
            if not state["pool"]:
                raise Refused("(PoolNotFound) The specified pool does not exist.")
            formula = f'over = time() > time("{state.get("end")}"); $TargetDedicatedNodes = over ? 0 : min(1, tasks); $TargetLowPriorityNodes = 0;'
            return {"currentDedicatedNodes": computers(state), "allocationState": "steady", "enableAutoScale": state.get("autoscale", True), "autoScaleFormula": state.get("formula", formula), "resizeErrors": state.get("resize")}
        case ["batch", "pool", "delete"]:
            if not state["pool"]:
                raise Refused("(PoolNotFound) The specified pool does not exist.")
            state["pool"] = bool(state.get("pool_stays"))   # the delete is accepted, and the pool with its computer is there all the same
            return None
        case ["batch", "node", "list"]:
            if not state["pool"]:
                raise Refused("(PoolNotFound) The specified pool does not exist.")
            return [] if not computers(state) else [{"state": state.get("node_state", "running"), "virtualMachineInfo": {"imageReference": {"exactVersion": "24.04.202612010"}}}]
        case ["batch", "job", "create"]:
            if state["job"]:
                raise Refused("(JobExists) The specified job already exists.")
            state["job"] = "active"
            body = json.loads(Path(option(words, "--json-file")).read_text(encoding="utf-8"))
            state["job_id"], state["constraints"] = body["id"], state.get("constraints", body.get("constraints"))
            return None
        case ["batch", "job", "show"]:
            if not state["job"]:
                raise Refused("(JobNotFound) The specified job does not exist.")
            go_on(state)
            return {"state": state["job"], "constraints": state.get("constraints")}
        case ["batch", "job", "stop"]:
            if not state["job"]:
                raise Refused("(JobNotFound) The specified job does not exist.")
            state["job"] = "completed"
            return None
        case ["batch", "task", "show"]:
            return {"executionInfo": state.get("execution", {"exitCode": 0, "startTime": "2027-01-04T10:10:00Z", "endTime": "2027-01-04T10:30:00Z"})}
        case ["batch", "task", "file"]:
            Path(option(words, "--destination")).write_text("planted output\ndpkg: error processing archive x.deb\n", encoding="utf-8", newline="\n")
            return None
        case ["storage", "blob", "upload-batch"]:
            return []
        case ["storage", "blob", "list"]:
            if (state.get("setup") or {}).get("storageAccount", option(words, "--account-name")) != option(words, "--account-name"):
                return []   # somebody else's storage, and it is truly empty
            there = results is not None and results.is_dir() and state.get("result")
            return [{"name": f"{state['job_id']}/{p.name}"} for p in results.iterdir()] if there else []   # type: ignore[union-attr]
        case ["network", "private-endpoint", "delete"]:
            state["endpoints"] = [e for e in state.get("endpoints", ["cfdw-blob", "cfdw-batch"]) if e != option(words, "--name")]
            return None
        case ["network", "private-endpoint", "list"]:
            return [{"name": e} for e in state.get("endpoints", ["cfdw-blob", "cfdw-batch"])]
        case ["storage", "blob", "download-batch"]:
            if results is not None and results.is_dir() and state.get("result"):
                shutil.copytree(results, Path(option(words, "--destination")) / option(words, "--pattern").split("/")[0], dirs_exist_ok=True)
            return []
        case ["consumption", "budget", "delete"]:
            return None
    raise Refused("(StandInError) nobody taught the stand-in this call: " + " ".join(words[:4]))


def main(argv: list[str]) -> int:
    folder, words = Path(argv[0]), argv[1:]
    with (folder / "calls.jsonl").open("a", encoding="utf-8", newline="\n") as calls:
        calls.write(json.dumps(words) + "\n")
    store = folder / "state.json"
    state = dict(EMPTY) | (json.loads(store.read_text(encoding="utf-8")) if store.exists() else {})
    try:
        said = answer(state, words, folder / "results")
        code = 0
    except Refused as e:
        print("ERROR: " + str(e), file=sys.stderr)
        said, code = None, 1
    store.write_text(json.dumps(state), encoding="utf-8", newline="\n")
    if said is not None:
        print(json.dumps(said))
    return code


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")   # type: ignore[union-attr]
    sys.exit(main(sys.argv[1:]))
