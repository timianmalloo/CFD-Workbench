"""The part of az_stand_in.py for the way with one plain machine: what Azure and the machine do from one question to the next, by the clock that the caller writes into `state["now"]`.

The machine follows the values that it was really given: its text is taken out of the request, and the stop of Azure out of its deployment. So an end that the tool sets wrongly is late here too. The minutes that a
machine bills are added up in `state["billed"]`. What goes wrong is asked for by the keys of FAULTS. The shapes of the answers come from the vendor's pages and from the files of the CLI. Seen in the real trial of 2027-01-01, and as it was there: creation times,
the card of the endpoint that hangs on it, the operations of a deployment with their start and duration, and the two parts of the rules that hold at a card. The fields of those rules are from the vendor's page (Inferred).
"""
from __future__ import annotations

import base64
import json
import re
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from az_stand_in import NIL, READ, WRITE, Refused, option

HERE = Path(__file__).resolve().parent
POWER, CLOCK, APP = "40c5ff49-9181-41f8-ae61-143b0e78555e", "22222222-2222-2222-2222-222222222222", "33333333-3333-3333-3333-333333333333"
FAMILIES = {"Standard_F16as_v7": "standardFasv7Family", "Standard_F2as_v7": "standardFasv7Family", "Standard_D32ads_v6": "standardDadsv6Family", "Standard_D2ads_v6": "standardDadsv6Family"}
NOTHING = object()
PERSON = "person@example.invalid"   # the caller in the log, for a person
STEP = 20.0   # seconds
# What a state can hold beside what the commands make of it, with what it is when nothing goes wrong.
FAULTS: dict[str, Any] = {"clock_dead": False, "powers_off": False, "app_dead": False, "never_off": False, "off_minutes": 2, "made_minutes": 0, "no_room": False, "half_made": False, "wakes_after": None,
                          "solve_minutes": 8, "no_result": False, "log_minutes": 5, "log_empty": False, "log_failed": False, "second_hand": None, "refusals": {}, "program_dead": False, "wall_open": False,
                          "moved_in": False, "no_id": False, "swapped_after": None, "left_out": False, "says_again": False, "unlisted": False, "no_claims": False, "deny6": False}


def epoch(text: str) -> float:
    return datetime.fromisoformat(text).timestamp()


def what(state: dict[str, Any], key: str) -> Any:
    return state.get(key, FAULTS[key])


def log(state: dict[str, Any], name: str, act: str, who: str, status: str, at: float) -> None:
    """An act stands there as Started, Accepted and then Succeeded or Failed (seen 2027-01-01)."""
    for one in ("Started", "Accepted") if status == "Started" else (status,):
        if len(state.get("log", [])) < 120:   # the rest would say the same again
            state.setdefault("log", []).append({"machine": name, "act": act, "who": who, "status": one, "at": at})


def ask_off(state: dict[str, Any], name: str, who: str, at: float) -> None:
    vm = state["vms"].get(name)
    if vm is None:
        return
    log(state, name, "deallocate/action", who, "Started", at)
    if what(state, "never_off"):
        log(state, name, "deallocate/action", who, "Failed", at)
    elif vm["state"] == "deallocated":
        log(state, name, "deallocate/action", who, "Succeeded", at)
        if what(state, "says_again"):   # off all the time, and the word is there for two minutes
            vm["quiet"] = at + 120
    elif vm["state"] != "deallocating":
        vm |= {"state": "deallocating", "next": at + 60 * what(state, "off_minutes"), "by": who}


def go_on(state: dict[str, Any]) -> None:
    """All that Azure and the machines did since the last question."""
    now = epoch(state["now"])
    at, vms = state.get("at", now), state.setdefault("vms", {})
    while at < now:
        if not vms and not state.get("coming"):
            at = now
            break
        step = min(STEP, now - at)
        at += step
        for name, coming in list(state.get("coming", {}).items()):
            if at >= coming["at"]:
                vms[name] = coming["vm"] | {"made": at}
                state["deployments"][name] = "Succeeded"
                del state["coming"][name]
        for name, vm in list(vms.items()):
            if vm["state"] not in ("deallocated", "gone"):
                state.setdefault("billed", {})[name] = state.get("billed", {}).get(name, 0) + step / 60
                state["last_on"] = at
                state.setdefault("on_for", {})[name] = (at - vm.get("asked", vm["made"])) / 60   # from its request until it was last on
            if vm["state"] == "deallocating" and at >= vm["next"]:
                vm["state"] = "deallocated"
                log(state, name, "deallocate/action", vm["by"], "Failed" if what(state, "log_failed") else "Succeeded", at)
                if what(state, "wakes_after") is not None and not state.get("woke"):
                    vm["wakes"] = at + 60 * what(state, "wakes_after")
            if vm["state"] == "deallocated" and at >= vm.get("wakes", float("inf")):
                del vm["wakes"]
                state["woke"] = True
                vm |= {"state": "running", "values": None}
                state |= {"again": name, "again_at": at}   # the truth, for the tests alone
                log(state, name, "start/action", "somebody", "Succeeded", at)
            if vm["state"] == "running" and vm["values"]:
                program(state, name, vm, at)
            app = state.get("app")
            if app and not what(state, "app_dead") and app["machine"] == name and at >= max(app["from"], app.get("last", 0) + 300):
                app["last"] = at
                ask_off(state, name, APP, at)
    state["at"] = max(at, now)
    if state.get("result") and state["at"] - state.setdefault("result_at", state["at"]) > 7 * 86400:   # the rule of the storage
        state |= {"result": False, "words": {}, "case_files": False}


def program(state: dict[str, Any], name: str, vm: dict[str, Any], at: float) -> None:
    """machine.py, as far as it can be seen from outside."""
    given, words = vm["values"], state.setdefault("words", {}).setdefault(vm["values"]["job"], [])
    state.setdefault("speaks", {})[given["job"]] = {"mark": given["mark"], "machine": name}

    def say(*more: str) -> None:
        words.extend(w for w in more if w not in words)
    if what(state, "wall_open") and at >= vm["made"] + 60:   # its setup fails on the proof of the wall
        say("stopped", *(["ended"] if given["kind"] == "solve" else []))
        vm["over"] = given["kind"] == "solve"
    elif at >= vm["made"] + 60 and not what(state, "program_dead"):
        say("began")
        if given["kind"] == "trial":
            say("checked")
            if (hand := what(state, "second_hand")) and not vm.get("touched") and at >= vm["made"] + 120:
                vm["touched"] = True
                log(state, name, hand, "somebody", "Succeeded", at)
        elif not vm.get("over"):
            case = state.get("case_at")
            if at >= vm["made"] + 180:
                say("installed")
            if case is not None and case <= at:
                vm.setdefault("solves", max(at, case))
            if "solves" not in vm and at >= epoch(given["caseBy"]):
                say("stopped", "ended")
                vm["over"] = True
            elif at >= min(vm.get("solves", float("inf")) + 60 * what(state, "solve_minutes"), epoch(given["end"]) - 480) and "solves" in vm:
                state |= {"result": not what(state, "no_result"), "result_at": at}
                say("solved", "ended")
                vm["over"] = True
    if (vm.get("over") or at >= epoch(given["end"])) and at >= vm.get("last", 0) + 60:
        vm["last"] = at
        if what(state, "powers_off"):
            vm["state"] = "stopped"
        elif not what(state, "clock_dead"):
            ask_off(state, name, CLOCK, at)


def resources(template: str) -> list[dict[str, Any]]:
    return json.loads((HERE / template).read_text(encoding="utf-8"))["resources"]


def effective(deny6: bool = False) -> list[dict[str, Any]]:
    """The rules that hold at a card, in two parts: ours with the ordinary ones of Azure behind them, and one of Azure for IPv6."""
    wide = {"sourceAddressPrefix": "0.0.0.0/0", "sourcePortRange": "0-65535", "destinationAddressPrefix": "0.0.0.0/0", "destinationPortRange": "0-65535", "protocol": "All"}

    def one(r: dict[str, Any]) -> dict[str, Any]:
        shown = {k: wide[k] if v == "*" else f"{v}-{v}" if k.endswith("PortRange") else v for k, v in r.items() if k in wide}
        return {"name": "securityRules/" + r["name"], "access": r["access"], "direction": r["direction"], "priority": r["priority"]} | shown

    def default(name: str, access: str, direction: str, priority: int, **more: str) -> dict[str, Any]:
        return {"name": name, "access": access, "direction": direction, "priority": priority} | wide | more
    inner = {"sourceAddressPrefix": "VirtualNetwork", "destinationAddressPrefix": "VirtualNetwork"}
    way_in = [default("x/NoIPv6In", "Deny", "Inbound", 50, sourceAddressPrefix="::/0", destinationAddressPrefix="::/0"), default("x/In", "Allow", "Inbound", 60, protocol="Tcp", destinationPortRange="22-22")] if deny6 else []
    return [{"effectiveSecurityRules": [*map(one, rules()), *way_in, default("defaultSecurityRules/AllowVnetInBound", "Allow", "Inbound", 65000, **inner), default("defaultSecurityRules/AllowAzureLoadBalancerInBound", "Allow", "Inbound", 65001, sourceAddressPrefix="AzureLoadBalancer"),
                                        default("defaultSecurityRules/DenyAllInBound", "Deny", "Inbound", 65500), default("defaultSecurityRules/AllowVnetOutBound", "Allow", "Outbound", 65000, **inner),
                                        default("defaultSecurityRules/AllowInternetOutBound", "Allow", "Outbound", 65001, destinationAddressPrefix="Internet"), default("defaultSecurityRules/DenyAllOutBound", "Deny", "Outbound", 65500)]},
            {"effectiveSecurityRules": [default("DefaultIPv6OutboundDeny", "Deny", "Outbound", 65000, sourceAddressPrefix="::/0", destinationAddressPrefix="::/0")]}]


def card() -> str:
    """The name of the card of the endpoint: the one that the template gives, else one of Azure's own (seen 2027-01-01)."""
    return next(r for r in resources("machine_setup.json") if r["type"].endswith("/privateEndpoints"))["properties"].get("customNetworkInterfaceName") or "cfdw-blob.nic.0a1b2c3d-0000-0000-0000-000000000000"


def rules() -> list[dict[str, Any]]:
    return [{"name": r["name"], **r["properties"]} for t in resources("machine_setup.json") if t["type"].endswith("/networkSecurityGroups") for r in t["properties"]["securityRules"]]


def answer(state: dict[str, Any], words: list[str]) -> Any:
    """The answer to a question of this way, or NOTHING when it is one that the two ways share."""
    go_on(state)
    now, sub = state["at"], option(words, "--subscription") if "--subscription" in words else NIL
    setup, vms = state.get("setup") or {}, state["vms"]
    there = setup.get("group") in state["groups"]
    place = f"/subscriptions/{sub}/resourceGroups/{setup.get('group')}/providers/"

    def named(kind: str, name: str) -> dict[str, str]:
        return {"id": f"{place}{kind}/{name}", "name": name}

    def shown(name: str) -> dict[str, Any]:
        """What both questions about a machine show of it."""
        return named("Microsoft.Compute/virtualMachines", name) | {"tags": {"run": vms[name]["mark"]}, "storageProfile": {"osDisk": {"managedDisk": {"id": f"{place}Microsoft.Compute/disks/{name}-os"}}}} | ({} if what(state, "no_id") else {"vmId": vms[name]["id"]})

    guest = there and what(state, "moved_in") and bool(state.get("made"))

    def group() -> None:
        if option(words, "--resource-group") not in state["groups"]:
            raise Refused("(ResourceGroupNotFound) Resource group could not be found.")

    def need(found: Any, code: str = "ResourceNotFound") -> None:
        group()
        if not found or not there:
            raise Refused(f"({code}) The thing was not found.")

    match words[:3]:
        case ["vm", "list-skus", *_]:
            size = option(words, "--size")
            return [{"name": size, "family": FAMILIES[size], "resourceType": "virtualMachines", "restrictions": []}] if size not in state.get("not_offered", []) else []
        case ["vm", "list-usage", *_]:
            return [{"name": {"value": n}, "currentValue": 0, "limit": str(state.get("cores", 64))} for n in ("cores", *dict.fromkeys(FAMILIES.values()))]
        case ["vm", "image", "show"]:
            return {"name": "24.04.202612010", "hyperVGeneration": "V2", "architecture": "x64"}
        case ["deployment", "group", "create"]:
            group()
            name, at = option(words, "--name"), words.index("--parameters") + 1
            given = {k: v["value"] for k, v in json.loads(Path(words[at]).read_text(encoding="utf-8"))["parameters"].items()} if Path(words[at]).is_absolute() else dict(w.split("=", 1) for w in words[at:] if not w.startswith("--") and "=" in w)
            state.setdefault("deployments", {})[name] = "Succeeded"
            state.setdefault("born", {}).setdefault(name, now)
            if name == "machine_setup":
                state |= {"setup": given | {"group": option(words, "--resource-group")}, "endpoints": ["cfdw-blob"]}
            elif name == "machine_end":
                state["app"] = {"machine": given["machine"], "from": epoch(given["from"]), "text": given["from"]}
            else:
                values = given
                text = base64.b64decode(values["text"]).decode()
                if what(state, "no_room"):
                    state["deployments"][name] = "Failed"
                    raise Refused("(DeploymentFailed) At least one resource deployment operation failed.\nCode: DeploymentFailed\nInner Errors:\nCode: SkuNotAvailable\nMessage: The requested size is currently not available.")
                vm = {"state": "running", "id": f"{len(state.get('made', [])) + 1:08d}-0000-0000-0000-00000000000f", "mark": values["mark"], "size": values["size"], "values": json.loads(re.findall(r"^VALUES: .*? = (\{.*\})$", text, re.MULTILINE)[0]), "made": now, "asked": now}
                state.setdefault("made", []).append(name)
                log(state, values["machine"], "write", NIL, "Started", now)
                log(state, values["machine"], "write", NIL, "Succeeded", now)
                if what(state, "half_made"):   # there, and Azure found no hardware for it
                    vms[name] = vm | {"state": "", "values": None}
                    state["deployments"][name] = "Failed"
                    raise Refused("(DeploymentFailed) Code: DeploymentFailed\nInner Errors:\nCode: AllocationFailed")
                if wait := what(state, "made_minutes"):
                    state.setdefault("coming", {})[name] = {"at": now + 60 * wait, "vm": vm}
                    state["deployments"][name] = "Running"
                else:
                    vms[name] = vm
            return {}
        case ["deployment", "group", "show"]:
            need(state.get("deployments", {}).get(option(words, "--name")), "DeploymentNotFound")
            return {"name": option(words, "--name"), "properties": {"provisioningState": state["deployments"][option(words, "--name")]}}
        case ["deployment", "group", "cancel"]:
            group()
            if state.get("coming", {}).pop(option(words, "--name"), None):
                state["deployments"][option(words, "--name")] = "Canceled"
            return None
        case ["role", "assignment", "list"]:
            def row(kind: str, who: str, role: str, scope: str) -> dict[str, str]:
                return {"principalType": kind, "principalId": who, "roleDefinitionId": f"/subscriptions/{sub}/providers/Microsoft.Authorization/roleDefinitions/{role}", "scope": scope}
            at = f"{place}Microsoft.Storage/storageAccounts/{setup.get('storageAccount')}/blobServices/default/containers/"
            return [row("User", NIL, "owner", f"/subscriptions/{sub}"), *([*(row("ServicePrincipal", CLOCK, role, at + c) for c, role in (("image", READ), ("case", READ), ("out", WRITE))),
                                                                          *(row("User", setup["person"], role, at + c) for c, role in (("image", WRITE), ("case", WRITE), ("out", READ))),
                                                                          *(row("ServicePrincipal", who, POWER, place.removesuffix("/providers/")) for who in (CLOCK, *([APP] if state.get("app") else []))),] if setup and there else [])]
        case ["resource", "list", *_]:
            group()
            net, rows = "Microsoft.Network/", []
            if setup and there:
                rows = [("Microsoft.ManagedIdentity/userAssignedIdentities", "cfdw-node"), (net + "networkSecurityGroups", "cfdw-nodes"), (net + "virtualNetworks", "cfdw-net"), ("Microsoft.Storage/storageAccounts", setup["storageAccount"]),
                        *((net + "privateEndpoints", e) for e in state.get("endpoints", [])), *([(net + "networkInterfaces", card())] if state.get("endpoints") else []), *([("Microsoft.Logic/workflows", "cfdw-end")] if state.get("app") else []),
                        *(row for n in vms for row in (("Microsoft.Compute/virtualMachines", n), ("Microsoft.Compute/disks", n + "-os"), (net + "networkInterfaces", n + "-nic"), (net + "publicIPAddresses", n + "-ip"))),
                        *([("Microsoft.Compute/virtualMachines", "somebodys")] if guest and not what(state, "left_out") else [])]
            born = state.get("born", {})

            def one(kind: str, name: str) -> dict[str, Any]:
                vm = next((n for n in vms if name in (n, n + "-os", n + "-nic", n + "-ip")), "")
                made = state["last_guest"] if name == "somebodys" else vms[vm]["made"] if vm else born.get("machine_end" if name == "cfdw-end" else "machine_setup", now)
                return named(kind, name) | {"type": kind, "createdTime": datetime.fromtimestamp(made, UTC).isoformat(), "tags": {"run": vms[name]["mark"]} if name in vms else None, "managedBy": f"{place}Microsoft.Compute/virtualMachines/{vm}" if kind.endswith("disks") else f"{place}Microsoft.Network/privateEndpoints/cfdw-blob" if name == card() else None}
            if guest:
                state.setdefault("last_guest", now)
            return [one(kind, name) for kind, name in rows]
        case ["resource", "show", *_]:
            need(state.get("app"))
            return {"properties": {"state": "Enabled", "definition": {
                "triggers": {"Recurrence": {"type": "Recurrence", "recurrence": {"frequency": "Minute", "interval": 5, "startTime": state["app"]["text"]}}},
                "actions": {"Deallocate": {"type": "Http", "runAfter": {}, "inputs": {"method": "POST", "uri": f"https://management.azure.com{place}Microsoft.Compute/virtualMachines/{state['app']['machine']}/deallocate?api-version=2025-04-01",
                                                                                     "authentication": {"type": "ManagedServiceIdentity", "audience": "https://management.azure.com/"}}}}}}}
        case ["network", "nsg", "show"]:
            need(setup)
            return named("Microsoft.Network/networkSecurityGroups", "cfdw-nodes") | {"securityRules": rules()}
        case ["network", "vnet", "show"]:
            need(setup)
            return {"subnets": [{"name": "nodes", "defaultOutboundAccess": False, "networkSecurityGroup": {"id": f"{place}Microsoft.Network/networkSecurityGroups/cfdw-nodes"}}, {"name": "endpoints", "defaultOutboundAccess": False}], "virtualNetworkPeerings": []}
        case ["network", "private-endpoint", "show"]:
            need(setup)
            return {"networkInterfaces": [{"id": f"{place}Microsoft.Network/networkInterfaces/{card()}"}], "ipConfigurations": [{"privateIPAddress": "10.77.0.68"}], "privateLinkServiceConnections": [{"privateLinkServiceId": f"{place}Microsoft.Storage/storageAccounts/{setup['storageAccount']}", "privateLinkServiceConnectionState": {"status": "Approved"}}]}
        case ["network", "nic", "show"]:
            need(vms)
            name = option(words, "--name").removesuffix("-nic")
            return {"enableIPForwarding": False, "networkSecurityGroup": {"id": f"{place}Microsoft.Network/networkSecurityGroups/cfdw-nodes"}, "ipConfigurations": [{"privateIPAddressVersion": "IPv4", "publicIPAddress": {"id": f"{place}Microsoft.Network/publicIPAddresses/{name}-ip"}}]}
        case ["network", "nic", "list-effective-nsg"]:
            need(vms)
            return {"value": effective(what(state, "deny6"))}
        case ["network", "public-ip", "list"]:
            group()
            return [{"name": f"{n}-ip", "sku": {"name": "Standard"}} for n in vms]
        case ["vm", "list", *_]:
            group()
            return [*map(shown, vms), *([named("Microsoft.Compute/virtualMachines", "somebodys") | {"tags": {}, "vmId": "99999999-0000-0000-0000-00000000000f"}] if guest else [])] if there else []
        case ["vm", "show", *_]:
            name = option(words, "--name")
            need(name in vms)
            return shown(name) | {"hardwareProfile": {"vmSize": vms[name]["size"]}, "networkProfile": {"networkInterfaces": [{"id": f"{place}Microsoft.Network/networkInterfaces/{name}-nic"}]},
                                                                       "identity": {"type": "UserAssigned", "userAssignedIdentities": {f"{place}Microsoft.ManagedIdentity/userAssignedIdentities/cfdw-node": {}}}}
        case ["vm", "get-instance-view", *_]:
            name = option(words, "--name")
            need(name in vms)
            swapped = what(state, "swapped_after") is not None and now >= vms[name]["asked"] + 60 * what(state, "swapped_after")
            return shown(name) | ({"vmId": "88888888-0000-0000-0000-00000000000f", "tags": {"run": "somebody"}} if swapped else {}) | {"instanceView": {"statuses": [{"code": "ProvisioningState/succeeded"}, *([{"code": "PowerState/" + ("deallocating" if vms[name]["state"] == "deallocated" and now < vms[name].get("quiet", 0) else vms[name]["state"])}] if vms[name]["state"] else [])]}}
        case ["vm", "deallocate", *_]:
            need(option(words, "--name") in vms)
            ask_off(state, option(words, "--name"), NIL, now)
            return None
        case ["monitor", "activity-log", "list"]:
            of = option(words, "--resource-id")
            return [] if what(state, "log_empty") else [
                {"resourceId": of, "operationName": {"value": "Microsoft.Compute/virtualMachines/" + e["act"]}, "status": {"value": e["status"]}, "eventTimestamp": datetime.fromtimestamp(e["at"], UTC).isoformat(),
                 "caller": PERSON if e["who"] == NIL else e["who"], **({} if what(state, "no_claims") else {"claims": {"http://schemas.microsoft.com/identity/claims/objectidentifier": e["who"]}})} for e in state.get("log", []) if of.endswith("/" + e["machine"]) and e["at"] + 60 * what(state, "log_minutes") <= now]
        case ["storage", "blob", "upload-batch"]:
            to, source = option(words, "--destination"), Path(option(words, "--source"))
            if not there:
                raise Refused("(AuthorizationFailure) no such storage")
            if to == "image":
                state["image"] = {"bundle/" + p.relative_to(source).as_posix(): p.stat().st_size for p in source.rglob("*") if p.is_file()}
            else:
                state["case_files"] = True
                if any(source.rglob("request.json")):
                    state.setdefault("case_at", now)
            return []
        case ["storage", "account", "management-policy"] if not there:
            raise Refused("(ResourceNotFound) The storage was not found.")
        case ["storage", "blob", "list"] if option(words, "--container-name") == "case":
            if not there or setup["storageAccount"] != option(words, "--account-name"):
                raise Refused("The connection to the storage failed: getaddrinfo failed")
            return [{"name": "cfdw-1/U"}] if state.get("case_files") else []
        case ["storage", "blob", "list"]:
            if not there or setup["storageAccount"] != option(words, "--account-name"):
                return []
            if option(words, "--container-name") == "image":
                return [{"name": n, "properties": {"contentLength": s}} for n, s in state.get("image", {}).items()]
            said = [f"words/{job}/{w}" for job, ws in state.get("words", {}).items() for w in ws]
            if state.get("result") and not what(state, "unlisted"):
                said += [f"{job}/{n}" for job in state.get("words", {}) for n in ("U.gz", "result.json")]
            begins = option(words, "--prefix") if "--prefix" in words else ""
            return [{"name": n} for n in said if n.startswith(begins)]
        case ["storage", "blob", "exists"]:
            return {"exists": there and bool(state.get("result")) and option(words, "--name") in [f"{job}/result.json" for job in state.get("words", {})]}
        case ["storage", "blob", "download"]:
            if not there or option(words, "--name").split("/")[2] not in state.get("words", {}).get(option(words, "--name").split("/")[1], []):
                raise Refused("(BlobNotFound) The specified blob does not exist.")
            if option(words, "--name").endswith("/solved"):   # the exit of the program in Azure: 0 and 1 come with a list, 2 with none
                Path(option(words, "--file")).write_text(json.dumps(state["speaks"][option(words, "--name").split("/")[1]] | {"exit": 2 if what(state, "no_result") else 0}), encoding="utf-8")
                return None
            if option(words, "--name").endswith("/stopped"):
                Path(option(words, "--file")).write_text("Bad the user of the solver reaches 10.77.0.68:443", encoding="utf-8")
                return None
            Path(option(words, "--file")).write_text(json.dumps(state["speaks"][option(words, "--name").split("/")[1]] | {"tests": dict.fromkeys(("public storage", "internet", "metadata as the solver", "platform as the solver", "write image", "write case"), True) | what(state, "refusals")}), encoding="utf-8")
            return None
    return NOTHING


def after(state: dict[str, Any]) -> None:
    """A group that is gone took all that stood in it."""
    if (state.get("setup") or {}).get("group") not in state["groups"] and (state.get("vms") or state.get("coming") or state.get("app")):
        state |= {"vms": {}, "coming": {}, "app": None, "case_files": False}
