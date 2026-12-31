"""Reproduces the measured parts of stated-limit.md: py -3.15 docs/proof/optimizer-frozen-stiffness/stated_limit.py

Takes src of the base commit (git archive) to .tmp-cfd/stated-limit, so the tree of the round is not read. Then
1. builds Deflections.cs against it: the optimizer's and the goal seeker's tip deflection of one wing;
2. runs the base's own command line, puts each candidate form of the stored rule in the saved project by hand, and opens it again.
No file of the repository is changed.
"""
import copy
import hashlib
import io
import json
import pathlib
import shutil
import subprocess
import tarfile

ROOT = pathlib.Path(__file__).resolve().parents[3]
WORK = ROOT / ".tmp-cfd" / "stated-limit"
BASE = "925c6363"
# The assembly name is the one that Analysis lets see its internals: the engine's Size hook.
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings>
  <AssemblyName>CfdWorkbench.Analysis.Tests</AssemblyName></PropertyGroup>
  <ItemGroup><ProjectReference Include="../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj" /></ItemGroup>
</Project>
"""


def build(project: pathlib.Path) -> None:
    subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-v", "q", "-nologo"], check=True)


def cli(*arguments: str) -> tuple[int, dict]:
    program = WORK / "src" / "CfdWorkbench.Cli" / "bin" / "Release" / "net10.0" / "CfdWorkbench.Cli.dll"
    done = subprocess.run(["dotnet", str(program), *arguments], capture_output=True, text=True, encoding="utf-8")
    if not done.stdout.strip():
        raise SystemExit(f"no output from the command line (exit {done.returncode}): {done.stderr}")
    return done.returncode, json.loads(done.stdout)


def store_forms(project: dict) -> dict[str, dict]:
    """The saved project with the rule stored in each form."""
    forms = {"as the base wrote it": project}
    member = copy.deepcopy(project)
    member["optimizations"][0]["definition"]["stiffnessRule"] = {"rule": "relative-floor"}
    forms["member of the definition"] = member
    experiment = copy.deepcopy(project)
    experiment["optimizations"][0]["stiffnessRule"] = {"rule": "relative-floor"}
    forms["member of the experiment"] = experiment
    row = copy.deepcopy(project)
    row["optimizations"][0]["definition"]["constraints"].append(
        {"id": "tip-deflection", "kind": "tip-deflection", "limit": 2.0, "unit": "% of semispan", "provenance": "stated", "pointId": None})
    forms["constraint row of a new kind"] = row
    reason = copy.deepcopy(project)
    reason["optimizations"][0]["events"][0]["reason"] = "stiffness-rule: relative-floor"
    forms["text in the queued event's reason"] = reason
    return forms


def main() -> None:
    shutil.rmtree(WORK, ignore_errors=True)
    archive = subprocess.run(["git", "-C", str(ROOT), "archive", BASE, "src", "global.json"], check=True, capture_output=True).stdout
    with tarfile.open(fileobj=io.BytesIO(archive)) as tar:
        tar.extractall(WORK, filter="data")
    probe = WORK / "probe"
    probe.mkdir()
    (probe / "Probe.csproj").write_text(PROJECT, encoding="utf-8")
    shutil.copy(pathlib.Path(__file__).with_name("Deflections.cs"), probe / "Deflections.cs")
    build(probe / "Probe.csproj")
    build(WORK / "src" / "CfdWorkbench.Cli" / "CfdWorkbench.Cli.csproj")

    print("== one wing, two readers; and which channels move the deflection", flush=True)
    subprocess.run(["dotnet", str(probe / "bin" / "Release" / "net10.0" / "CfdWorkbench.Analysis.Tests.dll"), str(ROOT)], check=True)

    print("== what the base does with each stored form", flush=True)
    saved = WORK / "saved.cfdw"
    status, ran = cli("optimize", "run", "example", "--out", str(saved))
    print(f"run by the base: exit {status}, {ran.get('evaluationsRun')} evaluations, {ran.get('stiffnessRefusals')} stiffness refusals")
    for name, project in store_forms(json.loads(saved.read_text(encoding="utf-8"))).items():
        path = WORK / "form.cfdw"
        path.write_bytes(json.dumps(project, indent=2, ensure_ascii=False).encode("utf-8"))
        before = hashlib.sha256(path.read_bytes()).hexdigest()
        inspected = cli("inspect", str(path), "--optimizations")
        previewed = cli("optimize", "preview", str(path))
        kept = hashlib.sha256(path.read_bytes()).hexdigest() == before
        integrity = [o["integrity"] for o in inspected[1].get("optimizations", [])]
        print(f"{name}: inspect exit {inspected[0]} {inspected[1].get('code') or integrity}; preview of the same project exit {previewed[0]}"
              f" {previewed[1].get('code') or 'canQueue ' + str(previewed[1].get('canQueue'))}; file unchanged {kept}")


if __name__ == "__main__":
    main()
