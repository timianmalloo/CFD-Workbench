"""Reproduces the table of README.md: py -3.15 docs/proof/optimizer-frozen-stiffness/measure.py [--reprint] [budget ...]

--reprint prints the table again from the two .jsonl files of the last run, with no build.

Copies Core and Analysis to .tmp-cfd/optimizer-frozen-stiffness twice (no file of the repository is changed): "plain" is the
product as it is; "gated" has the FR-204 gate triggered by a free leading or trailing edge too, with the gate's own slack
(floating-point rounding only). Builds Measure.cs against each, runs both and prints the table.
"""
import json
import pathlib
import shutil
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[3]
WORK = ROOT / ".tmp-cfd" / "optimizer-frozen-stiffness"
GATE = 'v.Channel == "thickness"))'
WIDENED = 'v.Channel is "thickness" or "trailing" or "leading"))'
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><ProjectReference Include="../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj" /></ItemGroup>
</Project>
"""
SOFTER = 1.0 + 1e-9


def run(variant: str, budgets: list[str]) -> list[dict]:
    base = WORK / variant
    shutil.rmtree(base, ignore_errors=True)
    for project in ("CfdWorkbench.Core", "CfdWorkbench.Analysis"):
        shutil.copytree(ROOT / "src" / project, base / "src" / project, ignore=shutil.ignore_patterns("bin", "obj"))
    if variant == "gated":
        engine = base / "src" / "CfdWorkbench.Analysis" / "Optimization" / "OptimizationEngine.cs"
        text = engine.read_text(encoding="utf-8")
        if text.count(GATE) != 1:
            sys.exit(f"the gate line was not found once in {engine.name}: the plant would measure nothing")
        engine.write_text(text.replace(GATE, WIDENED), encoding="utf-8")
    program = base / "measure"
    program.mkdir()
    (program / "Measure.csproj").write_text(PROJECT, encoding="utf-8")
    shutil.copy(pathlib.Path(__file__).with_name("Measure.cs"), program / "Measure.cs")
    subprocess.run(["dotnet", "build", str(program / "Measure.csproj"), "-c", "Release", "-v", "q", "-nologo"], check=True)
    out = subprocess.run(["dotnet", str(program / "bin" / "Release" / "net10.0" / "Measure.dll"), str(ROOT), *budgets],
                         check=True, capture_output=True, text=True, encoding="utf-8").stdout
    (WORK / f"{variant}.jsonl").write_text(out, encoding="utf-8")
    return [json.loads(line) for line in out.splitlines() if line.startswith("{")]


def change(value: float | None, start: float) -> float | None:
    return None if value is None else 100.0 * (value / start - 1.0)


def span(values: list[float]) -> str:
    return "none" if not values else f"+{min(values):.3g} to +{max(values):.3g} %"


def main() -> None:
    budgets = [a for a in sys.argv[1:] if a != "--reprint"] or ["12"]
    read = (lambda variant, _: [json.loads(line) for line in (WORK / f"{variant}.jsonl").read_text(encoding="utf-8").splitlines()
                                if line.startswith("{")]) if "--reprint" in sys.argv else run
    plain, gated = read("plain", budgets), read("gated", budgets)
    print("| Fixture | Tier | Budget | Candidates softer / returned | Softer by | Evaluations softer / sized | of which feasible | Those feasible ones softer by |"
          " Gated: candidates (softer) | Gated: starting wing alone | Best J, as is / gated | Wall s |")
    print("|---|---|---|---|---|---|---|---|---|---|---|---|")
    totals = dict(candidates=0, soft=0, sized=0, evaluations_soft=0, feasible=0, feasible_soft=0, runs=0, alone=0, largest=0.0)
    for before, after in zip(plain, gated, strict=True):
        head = f"| {before['fixture']} | {before['tier']} | {before['budget']} |"
        start = before.get("startDeflection")
        if "refused" in before or start is None or not before["candidates"]:
            why = before.get("refused") or before.get("startSizing") or before.get("startCode")
            print(f"{head} Not recorded ({why}) |" + " Not recorded |" * 8)
            continue
        candidates = [change(c["deflection"], start) for c in before["candidates"]]
        soft = [change(c["deflection"], start) for c in before["candidates"] if c["deflection"] > start * SOFTER]
        sized = [e for e in before["evaluations"] if e["deflection"] is not None and e["index"] > 0]
        softer = [e for e in sized if e["deflection"] > start * SOFTER]
        feasible = [e for e in sized if e["feasible"]]
        feasible_soft = [e for e in softer if e["feasible"]]
        kept = after["candidates"]
        kept_soft = sum(c["deflection"] > start * SOFTER for c in kept)
        alone = len(kept) == 1 and kept[0]["index"] == 0
        best = lambda rows: min(c["objective"] for c in rows)
        print(f"{head} {len(soft)} / {len(candidates)} | {span(soft)} | {len(softer)} / {len(sized)} | {len(feasible_soft)} / {len(feasible)} |"
              f" {span([change(e['deflection'], start) for e in feasible_soft])} |"
              f" {len(kept)} ({kept_soft}) | {'yes' if alone else 'no'} | {best(before['candidates']):.4f} / {best(kept):.4f} |"
              f" {before['wallS']} |")
        totals["runs"] += 1
        totals["alone"] += alone
        totals["candidates"] += len(candidates)
        totals["soft"] += len(soft)
        totals["sized"] += len(sized)
        totals["evaluations_soft"] += len(softer)
        totals["feasible"] += len(feasible)
        totals["feasible_soft"] += len(feasible_soft)
        totals["largest"] = max([totals["largest"], *soft])
    print(f"\nTotals over {totals['runs']} runs with a figure: {totals['soft']} of {totals['candidates']} candidates softer, the largest"
          f" +{totals['largest']:.3g} %; a gate with no slack refuses {totals['evaluations_soft']} of {totals['sized']} sized evaluations"
          f" ({totals['feasible_soft']} of {totals['feasible']} feasible ones); {totals['alone']} gated runs end with the starting wing alone.")
    for row in plain:
        if "free" in row:
            print(f"free variables, {row['fixture']} {row['tier']} {row['budget']}: {row['free']}; ended {row['termination']}")


if __name__ == "__main__":
    main()
